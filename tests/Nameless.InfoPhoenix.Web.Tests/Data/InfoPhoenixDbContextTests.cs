using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Nameless.InfoPhoenix.Web.Collections;
using Nameless.InfoPhoenix.Web.Documents;
using Nameless.InfoPhoenix.Web.Infrastructure;

namespace Nameless.InfoPhoenix.Web.Data;

public class InfoPhoenixDbContextTests {
    private static InfoPhoenixDbContext CreateContext(InfoPhoenixWebFactory factory) {
        return factory.Services.GetRequiredService<IDbContextFactory<InfoPhoenixDbContext>>().CreateDbContext();
    }

    [Fact]
    public async Task WhenStartingOnEmptyDataDirectory_ThenCreatesDatabaseWithAllMigrationsApplied() {
        // arrange
        using var factory = new InfoPhoenixWebFactory();

        // act
        var paths = factory.Services.GetRequiredService<AppPaths>();
        await using var db = CreateContext(factory);

        // assert
        Assert.StartsWith(factory.DataDirectory, paths.DatabasePath);
        Assert.True(File.Exists(paths.DatabasePath));
        Assert.Equal(db.Database.GetMigrations(), await db.Database.GetAppliedMigrationsAsync(TestContext.Current.CancellationToken));
        Assert.Empty(await db.Collections.ToListAsync(TestContext.Current.CancellationToken));
        // EF Core sets WAL only on a database it creates, so startup must not create the file before it does.
        Assert.Equal("wal", await db.Database.SqlQueryRaw<string>("PRAGMA journal_mode").AsAsyncEnumerable()
                                    .SingleAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task WhenRestarting_ThenKeepsDataAndMigratesAgain() {
        // arrange
        var dataDirectory = Path.Combine(Path.GetTempPath(), "InfoPhoenix.Tests", Guid.NewGuid().ToString("N"));
        var collection = new Collection {
            Id = Guid.NewGuid(),
            Name = "Coleção",
            DirectoryPath = @"C:\Docs",
            Position = 3,
            LastIndexedAt = new DateTimeOffset(2026, 5, 17, 10, 30, 0, TimeSpan.Zero)
        };

        try {
            // act
            using (var hostA = new InfoPhoenixWebFactory(dataDirectory)) {
                await using var db = CreateContext(hostA);
                db.Collections.Add(collection);
                await db.SaveChangesAsync(TestContext.Current.CancellationToken);
            }

            using var hostB = new InfoPhoenixWebFactory(dataDirectory);
            await using var reread = CreateContext(hostB);
            var loaded = await reread.Collections.SingleAsync(TestContext.Current.CancellationToken);

            // assert
            Assert.Equal(collection.Id, loaded.Id);
            Assert.Equal(collection.Name, loaded.Name);
            Assert.Equal(collection.DirectoryPath, loaded.DirectoryPath);
            Assert.Equal(collection.Position, loaded.Position);
            Assert.Equal(collection.LastIndexedAt, loaded.LastIndexedAt);
        } finally {
            if (Directory.Exists(dataDirectory)) {
                Directory.Delete(dataDirectory, recursive: true);
            }
        }
    }

    [Theory]
    [InlineData(false)] // killed in the first migration
    [InlineData(true)] // lock left on a database that holds data
    public async Task WhenAKilledWebLeftTheMigrationLock_ThenStartsAndKeepsData(bool withData) {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var dataDirectory = Path.Combine(Path.GetTempPath(), "InfoPhoenix.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataDirectory);
        var options = new DbContextOptionsBuilder<InfoPhoenixDbContext>()
            .UseSqlite($"Data Source={Path.Combine(dataDirectory, "infophoenix.db")};Pooling=False")
            .Options;
        var collection = new Collection { Id = Guid.NewGuid(), Name = "Coleção", DirectoryPath = @"C:\Docs" };
        Collection[] expected = withData ? [collection] : [];

        await using (var db = new InfoPhoenixDbContext(options)) {
            if (withData) {
                await db.Database.MigrateAsync(cancellationToken);
                db.Collections.Add(collection);
                await db.SaveChangesAsync(cancellationToken);
            }

            // Not disposed on purpose: this leaves behind what a kill leaves.
            await db.GetService<IHistoryRepository>().AcquireDatabaseLockAsync(cancellationToken);
        }

        // act
        // Without the recovery the host waits for the lock forever.
        var factory = new InfoPhoenixWebFactory(dataDirectory);
        await Task.Run(() => factory.Services, cancellationToken).WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);

        // assert
        await using (var db = new InfoPhoenixDbContext(options)) {
            Assert.Empty(await db.Database.GetPendingMigrationsAsync(cancellationToken));
            Assert.Equal(expected.Select(c => (c.Id, c.Name)),
                         (await db.Collections.ToListAsync(cancellationToken)).Select(c => (c.Id, c.Name)));
        }

        // Not in a finally: a stuck host keeps the database open, and the IOException would hide the TimeoutException.
        await factory.DisposeAsync();
        Directory.Delete(dataDirectory, recursive: true);
    }

    [Fact]
    public async Task WhenUpgradingFromInitialCreate_ThenKeepsCollectionsAndAddsAnEmptyDocumentsTable() {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var dataDirectory = Path.Combine(Path.GetTempPath(), "InfoPhoenix.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataDirectory);
        var options = new DbContextOptionsBuilder<InfoPhoenixDbContext>()
            .UseSqlite($"Data Source={Path.Combine(dataDirectory, "infophoenix.db")};Pooling=False")
            .Options;
        Collection[] collections = [
            new() {
                Id = Guid.NewGuid(),
                Name = "Coleção",
                DirectoryPath = @"C:\Docs",
                Position = 0,
                LastIndexedAt = new DateTimeOffset(2026, 5, 17, 10, 30, 0, TimeSpan.Zero)
            },
            new() { Id = Guid.NewGuid(), Name = "Relatórios", DirectoryPath = @"C:\Reports", Position = 1 }
        ];

        try {
            await using (var db = new InfoPhoenixDbContext(options)) {
                await db.GetService<IMigrator>().MigrateAsync("InitialCreate", cancellationToken);
                db.Collections.AddRange(collections);
                await db.SaveChangesAsync(cancellationToken);
                Assert.NotEmpty(await db.Database.GetPendingMigrationsAsync(cancellationToken));
            }

            // act
            await using (var factory = new InfoPhoenixWebFactory(dataDirectory)) {
                _ = factory.Services;
            }

            // assert
            await using (var db = new InfoPhoenixDbContext(options)) {
                Assert.Empty(await db.Database.GetPendingMigrationsAsync(cancellationToken));
                Assert.Equal(collections.Select(c => (c.Id, c.Name, c.DirectoryPath, c.Position, c.LastIndexedAt)),
                             (await db.Collections.OrderBy(c => c.Position).ToListAsync(cancellationToken))
                             .Select(c => (c.Id, c.Name, c.DirectoryPath, c.Position, c.LastIndexedAt)));
                Assert.Empty(await db.Documents.ToListAsync(cancellationToken));
            }
        } finally {
            Directory.Delete(dataDirectory, recursive: true);
        }
    }

    [Fact]
    public async Task WhenUpgradingFromAddDocuments_ThenKeepsOnlyTheFileNamesOfTheSameDocuments() {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var dataDirectory = Path.Combine(Path.GetTempPath(), "InfoPhoenix.Tests", Guid.NewGuid().ToString("N"));
        var options = await CreateAddDocumentsDatabaseAsync(dataDirectory);
        Collection[] collections = [
            new() { Id = Guid.NewGuid(), Name = "A", DirectoryPath = @"C:\a", Position = 0 },
            new() { Id = Guid.NewGuid(), Name = "B", DirectoryPath = @"C:\b", Position = 1 }
        ];
        var date = new DateTimeOffset(2026, 5, 17, 10, 30, 0, TimeSpan.Zero).AddTicks(1234567);
        (Guid Collection, string Path, string Name, DateTimeOffset? Indexed)[] old = [
            (collections[0].Id, @"C:\raiz.txt", "raiz.txt", date.AddDays(1)),
            (collections[0].Id, @"D:\nota.txt\nota.txt", "nota.txt", null),
            (collections[0].Id, @"C:\a.b\ a.b", " a.b", date),
            (collections[0].Id, @"C:\Ações\relatório  de março 📄.docx", "relatório  de março 📄.docx", date),
            (collections[0].Id, @"\\servidor\pasta\rede.pdf", "rede.pdf", date),
            (collections[1].Id, @"C:\b\raiz.txt", "raiz.txt", date)
        ];
        var rows = old.Select(row => (Id: Guid.NewGuid(), row.Collection, row.Path, row.Name, row.Indexed)).ToList();

        try {
            await using (var db = new InfoPhoenixDbContext(options)) {
                db.Collections.AddRange(collections);
                await db.SaveChangesAsync(cancellationToken);

                foreach (var row in rows) {
                    await db.Database.ExecuteSqlAsync($"""
                        INSERT INTO Documents (Id, CollectionId, FilePath, FilePathKey, FileModifiedAt, LastIndexedAt)
                        VALUES ({row.Id}, {row.Collection}, {row.Path}, {row.Path.ToUpperInvariant()}, {date}, {row.Indexed})
                        """, cancellationToken);
                }
            }

            // act
            await using var factory = new InfoPhoenixWebFactory(dataDirectory);
            await using var upgraded = CreateContext(factory);

            // assert
            var documents = await upgraded.Documents.ToDictionaryAsync(document => document.Id, cancellationToken);
            Assert.Equal(rows.Count, documents.Count);
            Assert.All(rows, row => {
                var document = documents[row.Id];
                Assert.Equal((row.Collection, row.Name, date, row.Indexed),
                             (document.CollectionId, document.FileName, document.FileModifiedAt, document.LastIndexedAt));
            });
            // The property computes the key, so the stored one is read with SQL.
            var keys = await upgraded.Database.SqlQueryRaw<string>("SELECT FileNameKey AS Value FROM Documents")
                                     .ToListAsync(cancellationToken);
            Assert.Equal(rows.Select(row => row.Name.ToUpperInvariant()).Order(), keys.Order());
            Assert.Empty(await upgraded.RawDocuments.ToListAsync(cancellationToken));

            // A migrated document takes a copy, which goes with its collection.
            upgraded.RawDocuments.Add(new RawDocumentFile { DocumentId = rows[^1].Id, FileModifiedAt = date, Content = [1] });
            await upgraded.SaveChangesAsync(cancellationToken);
            await factory.Services.GetRequiredService<CollectionService>().DeleteAsync(collections[1].Id, cancellationToken);
            Assert.Empty(await upgraded.RawDocuments.AsNoTracking().ToListAsync(cancellationToken));
            Assert.Equal(rows.Count - 1, await upgraded.Documents.CountAsync(cancellationToken));
        } finally {
            Directory.Delete(dataDirectory, recursive: true);
        }
    }

    [Fact]
    public async Task WhenTheUpgradeFromAddDocumentsFails_ThenNothingOfItRemains() {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var dataDirectory = Path.Combine(Path.GetTempPath(), "InfoPhoenix.Tests", Guid.NewGuid().ToString("N"));
        var options = await CreateAddDocumentsDatabaseAsync(dataDirectory);
        var collection = new Collection { Id = Guid.NewGuid(), Name = "A", DirectoryPath = @"C:\a" };

        try {
            await using (var db = new InfoPhoenixDbContext(options)) {
                db.Collections.Add(collection);
                await db.SaveChangesAsync(cancellationToken);
                await db.Database.ExecuteSqlAsync($"""
                    INSERT INTO Documents (Id, CollectionId, FilePath, FilePathKey, FileModifiedAt)
                    VALUES ({Guid.NewGuid()}, {collection.Id}, 'C:\a\um.txt', 'C:\A\UM.TXT', '2026-05-17 10:30:00+00:00')
                    """, cancellationToken);
                // The last step of the migration, after the rename and the update of the names, cannot create its table.
                await db.Database.ExecuteSqlRawAsync("CREATE TABLE RawDocuments (Other TEXT)", cancellationToken);
            }

            // act
            // Not disposed: that would start the host again, and fail again.
            var factory = new InfoPhoenixWebFactory(dataDirectory);
            Assert.ThrowsAny<Exception>(() => factory.Services);

            // assert
            await using (var db = new InfoPhoenixDbContext(options)) {
                Assert.Equal([@"C:\a\um.txt"],
                             await db.Database.SqlQueryRaw<string>("SELECT FilePath AS Value FROM Documents")
                                     .ToListAsync(cancellationToken));
            }
        } finally {
            Directory.Delete(dataDirectory, recursive: true);
        }
    }

    // As the Web before the migration StoreDocumentFiles left it.
    private static async Task<DbContextOptions<InfoPhoenixDbContext>> CreateAddDocumentsDatabaseAsync(string dataDirectory) {
        Directory.CreateDirectory(dataDirectory);
        var options = new DbContextOptionsBuilder<InfoPhoenixDbContext>()
            .UseSqlite($"Data Source={Path.Combine(dataDirectory, "infophoenix.db")};Pooling=False")
            .Options;
        await using var db = new InfoPhoenixDbContext(options);
        await db.GetService<IMigrator>().MigrateAsync("AddDocuments", TestContext.Current.CancellationToken);

        return options;
    }

    [Fact]
    public void WhenDisposingFactory_ThenDeletesItsOwnDataDirectory() {
        // arrange
        var factory = new InfoPhoenixWebFactory();
        _ = factory.Services;

        // act
        factory.Dispose();

        // assert
        Assert.False(Directory.Exists(factory.DataDirectory));
    }

    [Fact]
    public void WhenCreatingTwoFactories_ThenUseDistinctDataDirectories() {
        // arrange & act
        using var first = new InfoPhoenixWebFactory();
        using var second = new InfoPhoenixWebFactory();

        // assert
        Assert.NotEqual(first.DataDirectory, second.DataDirectory);
    }

    [Fact]
    public async Task WhenModelIsCurrent_ThenHasNoPendingModelChanges() {
        // arrange
        using var factory = new InfoPhoenixWebFactory();
        await using var db = CreateContext(factory);

        // act & assert
        Assert.False(db.Database.HasPendingModelChanges());
    }
}

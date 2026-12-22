using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nameless.InfoPhoenix.Web.Collections;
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

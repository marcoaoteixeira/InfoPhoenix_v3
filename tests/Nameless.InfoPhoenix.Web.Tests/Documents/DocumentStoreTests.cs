using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nameless.InfoPhoenix.Web.Collections;

namespace Nameless.InfoPhoenix.Web.Documents;

public class DocumentStoreTests {
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DocumentStore GetStore(InfoPhoenixWebFactory factory) => factory.Services.GetRequiredService<DocumentStore>();

    private static async Task<(Collection Collection, string Folder)> CreateCollectionAsync(InfoPhoenixWebFactory factory, string name) {
        var folder = Directory.CreateDirectory(Path.Combine(factory.DataDirectory, name)).FullName;
        var result = await factory.Services.GetRequiredService<CollectionService>().CreateAsync(name, folder, Ct);

        return (result.Collection!, folder);
    }

    private static DocumentFile NewDocument(Guid collectionId, string fileName) => new() {
        Id = Guid.NewGuid(),
        CollectionId = collectionId,
        FileName = fileName,
        FileModifiedAt = new DateTimeOffset(2026, 5, 17, 10, 30, 0, TimeSpan.Zero).AddTicks(1234567)
    };

    [Fact]
    public async Task WhenAddingThenListing_ThenReturnsAllFieldsToTheTick() {
        // arrange
        using var factory = new InfoPhoenixWebFactory();
        var store = GetStore(factory);
        var (collection, _) = await CreateCollectionAsync(factory, "docs");
        var document = NewDocument(collection.Id, "note.txt");

        // act
        await store.AddAsync([document], Ct);
        var loaded = Assert.Single(await store.ListAsync(collection.Id, Ct));

        // assert
        Assert.Equal(document.Id, loaded.Id);
        Assert.Equal(document.CollectionId, loaded.CollectionId);
        Assert.Equal(document.FileName, loaded.FileName);
        Assert.Equal(document.FileModifiedAt, loaded.FileModifiedAt);
        Assert.Null(loaded.LastIndexedAt);
    }

    [Theory]
    [InlineData(@"C:\Docs", @"C:\Docs\note.txt")]
    [InlineData(@"D:\", @"D:\note.txt")] // the root of a drive keeps its backslash
    public async Task WhenFindingADocument_ThenGivesTheCollectionNameAndTheFullPath(string folder, string expected) {
        // arrange
        using var factory = new InfoPhoenixWebFactory();
        var store = GetStore(factory);
        var collection = new Collection { Id = Guid.NewGuid(), Name = "Coleção", DirectoryPath = folder };
        await factory.Services.GetRequiredService<CollectionStore>().AddAsync(collection, Ct);
        var document = NewDocument(collection.Id, "note.txt");
        await store.AddAsync([document], Ct);

        // act
        var found = await store.FindAsync(document.Id, Ct);

        // assert
        Assert.NotNull(found);
        Assert.Equal(("note.txt", "Coleção", expected), (found.Value.File.FileName, found.Value.CollectionName, found.Value.FilePath));
    }

    [Fact]
    public async Task WhenNameDiffersOnlyByCase_ThenRefusedInTheSameCollectionAndAcceptedInAnother() {
        // arrange
        using var factory = new InfoPhoenixWebFactory();
        var store = GetStore(factory);
        var (first, _) = await CreateCollectionAsync(factory, "a");
        var (second, _) = await CreateCollectionAsync(factory, "b");
        var document = NewDocument(first.Id, "AÇÃO.txt");
        await store.AddAsync([document], Ct);

        // act & assert
        await Assert.ThrowsAsync<DbUpdateException>(() => store.AddAsync([NewDocument(first.Id, "ação.txt")], Ct));
        Assert.Equal(document.Id, Assert.Single(await store.ListAsync(first.Id, Ct)).Id);

        await store.AddAsync([NewDocument(second.Id, document.FileName)], Ct);
        Assert.Single(await store.ListAsync(first.Id, Ct));
        Assert.Single(await store.ListAsync(second.Id, Ct));
    }

    [Fact]
    public async Task WhenDeletingACollection_ThenOnlyItsRowsAreGoneAndTheFileRemains() {
        // arrange
        using var factory = new InfoPhoenixWebFactory();
        var store = GetStore(factory);
        var (deleted, deletedFolder) = await CreateCollectionAsync(factory, "a");
        var (kept, _) = await CreateCollectionAsync(factory, "b");
        var file = Path.Combine(deletedFolder, "note.txt");
        await File.WriteAllTextAsync(file, "hello", Ct);
        var remaining = NewDocument(kept.Id, "note.txt");
        await store.AddAsync([NewDocument(deleted.Id, "note.txt"), remaining], Ct);

        // act
        await factory.Services.GetRequiredService<CollectionService>().DeleteAsync(deleted.Id, Ct);

        // assert
        Assert.Empty(await store.ListAsync(deleted.Id, Ct));
        Assert.Equal(remaining.Id, Assert.Single(await store.ListAsync(kept.Id, Ct)).Id);
        Assert.True(File.Exists(file));
    }

    [Fact]
    public async Task WhenUpdatingTwoAndRemovingOne_ThenOnlyTheOtherRemainsWithItsNewDates() {
        // arrange
        using var factory = new InfoPhoenixWebFactory();
        var store = GetStore(factory);
        var (collection, _) = await CreateCollectionAsync(factory, "docs");
        DocumentFile[] documents = [
            NewDocument(collection.Id, "one.txt"),
            NewDocument(collection.Id, "two.txt")
        ];
        await store.AddAsync(documents, Ct);

        foreach (var document in documents) {
            document.FileModifiedAt = document.FileModifiedAt.AddDays(1).AddTicks(1);
            document.LastIndexedAt = document.FileModifiedAt.AddMinutes(1).AddTicks(1);
        }

        // act
        await store.UpdateAsync(documents, Ct);
        var updated = (await store.ListAsync(collection.Id, Ct)).ToDictionary(document => document.Id);
        await store.RemoveAsync([documents[0].Id], Ct);

        // assert
        Assert.Equal(documents.Length, updated.Count);
        Assert.All(documents, document => {
            Assert.Equal(document.FileModifiedAt, updated[document.Id].FileModifiedAt);
            Assert.Equal(document.LastIndexedAt, updated[document.Id].LastIndexedAt);
        });
        Assert.Equal(documents[1].Id, Assert.Single(await store.ListAsync(collection.Id, Ct)).Id);
    }

    [Fact]
    public async Task WhenRemovingMoreRowsThanSqliteHasVariables_ThenOnlyTheOtherRemains() {
        // arrange
        const int sqliteVariableLimit = 32_766;
        using var factory = new InfoPhoenixWebFactory();
        var store = GetStore(factory);
        var (collection, _) = await CreateCollectionAsync(factory, "docs");
        var removed = Enumerable.Range(0, sqliteVariableLimit + 1)
                                .Select(number => NewDocument(collection.Id, $"{number}.txt"))
                                .ToList();
        var remaining = NewDocument(collection.Id, "kept.txt");
        await store.AddAsync([.. removed, remaining], Ct);

        // act
        await store.RemoveAsync(removed.Select(document => document.Id), Ct);

        // assert
        Assert.Equal(remaining.Id, Assert.Single(await store.ListAsync(collection.Id, Ct)).Id);
    }
}

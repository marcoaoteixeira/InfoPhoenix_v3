using Microsoft.Extensions.DependencyInjection;

namespace Nameless.InfoPhoenix.Web.Collections;

public class CollectionStoreTests {
    private static Collection NewCollection(string name, int position) => new() {
        Id = Guid.NewGuid(),
        Name = name,
        DirectoryPath = @"C:\Docs\" + name,
        Position = position
    };

    [Fact]
    public async Task WhenAddingCollection_ThenGetReturnsAllFields() {
        // arrange
        using var factory = new InfoPhoenixWebFactory();
        var store = factory.Services.GetRequiredService<CollectionStore>();
        var collection = NewCollection("Docs", 4);
        collection.LastIndexedAt = new DateTimeOffset(2026, 5, 17, 10, 30, 0, TimeSpan.Zero);

        // act
        await store.AddAsync(collection, TestContext.Current.CancellationToken);
        var loaded = await store.GetAsync(collection.Id, TestContext.Current.CancellationToken);

        // assert
        Assert.NotNull(loaded);
        Assert.Equal(collection.Name, loaded.Name);
        Assert.Equal(collection.DirectoryPath, loaded.DirectoryPath);
        Assert.Equal(collection.Position, loaded.Position);
        Assert.Equal(collection.LastIndexedAt, loaded.LastIndexedAt);
    }

    [Fact]
    public async Task WhenListing_ThenOrderedByPositionRegardlessOfInsertOrder() {
        // arrange
        using var factory = new InfoPhoenixWebFactory();
        var store = factory.Services.GetRequiredService<CollectionStore>();

        await store.AddAsync(NewCollection("C", 2), TestContext.Current.CancellationToken);
        await store.AddAsync(NewCollection("A", 0), TestContext.Current.CancellationToken);
        await store.AddAsync(NewCollection("B", 1), TestContext.Current.CancellationToken);

        // act
        var list = await store.ListAsync(TestContext.Current.CancellationToken);

        // assert
        Assert.Equal(["A", "B", "C"], list.Select(item => item.Name));
    }

    [Fact]
    public async Task WhenUpdating_ThenChangesArePersisted() {
        // arrange
        using var factory = new InfoPhoenixWebFactory();
        var store = factory.Services.GetRequiredService<CollectionStore>();
        var collection = NewCollection("Old", 0);
        await store.AddAsync(collection, TestContext.Current.CancellationToken);

        // act
        collection.Name = "New";
        collection.Position = 7;
        await store.UpdateAsync(collection, TestContext.Current.CancellationToken);
        var loaded = await store.GetAsync(collection.Id, TestContext.Current.CancellationToken);

        // assert
        Assert.NotNull(loaded);
        Assert.Equal("New", loaded.Name);
        Assert.Equal(7, loaded.Position);
    }

    [Fact]
    public async Task WhenGettingUnknownId_ThenReturnsNull() {
        // arrange
        using var factory = new InfoPhoenixWebFactory();
        var store = factory.Services.GetRequiredService<CollectionStore>();

        // act & assert
        Assert.Null(await store.GetAsync(Guid.NewGuid(), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task WhenDeletingExistingId_ThenReturnsTrueAndGetReturnsNull() {
        // arrange
        using var factory = new InfoPhoenixWebFactory();
        var store = factory.Services.GetRequiredService<CollectionStore>();
        var collection = NewCollection("Docs", 0);
        await store.AddAsync(collection, TestContext.Current.CancellationToken);

        // act
        var deleted = await store.DeleteAsync(collection.Id, TestContext.Current.CancellationToken);

        // assert
        Assert.True(deleted);
        Assert.Null(await store.GetAsync(collection.Id, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task WhenDeletingUnknownId_ThenReturnsFalse() {
        // arrange
        using var factory = new InfoPhoenixWebFactory();
        var store = factory.Services.GetRequiredService<CollectionStore>();

        // act & assert
        Assert.False(await store.DeleteAsync(Guid.NewGuid(), TestContext.Current.CancellationToken));
    }

    private static async Task<Collection[]> SeedAsync(CollectionStore store, params int[] positions) {
        var items = positions.Select((position, index) => NewCollection(((char)('A' + index)).ToString(), position)).ToArray();

        foreach (var item in items) {
            await store.AddAsync(item, TestContext.Current.CancellationToken);
        }

        return items;
    }

    [Fact]
    public async Task WhenReordering_ThenNewOrderIsPersistedWithContiguousPositions() {
        // arrange
        using var factory = new InfoPhoenixWebFactory();
        var store = factory.Services.GetRequiredService<CollectionStore>();
        var items = await SeedAsync(store, 0, 1, 2);
        var a = items[0];
        var b = items[1];
        var c = items[2];

        // act
        var result = await store.ReorderAsync([c.Id, a.Id, b.Id], TestContext.Current.CancellationToken);

        // assert
        var list = await store.ListAsync(TestContext.Current.CancellationToken);
        Assert.True(result);
        Assert.Equal(["C", "A", "B"], list.Select(item => item.Name));
        Assert.Equal([0, 1, 2], list.Select(item => item.Position));
    }

    [Fact]
    public async Task WhenReorderingWithMissingId_ThenReturnsFalseAndNothingChanges() {
        // arrange
        using var factory = new InfoPhoenixWebFactory();
        var store = factory.Services.GetRequiredService<CollectionStore>();
        var items = await SeedAsync(store, 0, 1, 2);
        var a = items[0];
        var c = items[2];

        // act
        var result = await store.ReorderAsync([c.Id, a.Id], TestContext.Current.CancellationToken);

        // assert
        Assert.False(result);
        await AssertUnchangedAsync(store);
    }

    [Fact]
    public async Task WhenReorderingWithUnknownId_ThenReturnsFalseAndNothingChanges() {
        // arrange
        using var factory = new InfoPhoenixWebFactory();
        var store = factory.Services.GetRequiredService<CollectionStore>();
        var items = await SeedAsync(store, 0, 1, 2);
        var a = items[0];
        var b = items[1];

        // act
        var result = await store.ReorderAsync([b.Id, a.Id, Guid.NewGuid()], TestContext.Current.CancellationToken);

        // assert
        Assert.False(result);
        await AssertUnchangedAsync(store);
    }

    [Fact]
    public async Task WhenReorderingWithDuplicateId_ThenReturnsFalseAndNothingChanges() {
        // arrange
        using var factory = new InfoPhoenixWebFactory();
        var store = factory.Services.GetRequiredService<CollectionStore>();
        var items = await SeedAsync(store, 0, 1, 2);
        var a = items[0];
        var b = items[1];

        // act
        var result = await store.ReorderAsync([b.Id, a.Id, a.Id], TestContext.Current.CancellationToken);

        // assert
        Assert.False(result);
        await AssertUnchangedAsync(store);
    }

    [Fact]
    public async Task WhenReorderingEmptyListOnEmptyDatabase_ThenReturnsTrue() {
        // arrange
        using var factory = new InfoPhoenixWebFactory();
        var store = factory.Services.GetRequiredService<CollectionStore>();

        // act & assert
        Assert.True(await store.ReorderAsync([], TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task WhenReordering_ThenOtherFieldsAreUnchanged() {
        // arrange
        using var factory = new InfoPhoenixWebFactory();
        var store = factory.Services.GetRequiredService<CollectionStore>();
        var indexed = new DateTimeOffset(2026, 5, 17, 10, 30, 0, TimeSpan.Zero);
        var a = NewCollection("A", 0);
        a.LastIndexedAt = indexed;
        var b = NewCollection("B", 1);
        await store.AddAsync(a, TestContext.Current.CancellationToken);
        await store.AddAsync(b, TestContext.Current.CancellationToken);

        // act
        await store.ReorderAsync([b.Id, a.Id], TestContext.Current.CancellationToken);

        // assert
        var loaded = await store.GetAsync(a.Id, TestContext.Current.CancellationToken);
        Assert.NotNull(loaded);
        Assert.Equal("A", loaded.Name);
        Assert.Equal(a.DirectoryPath, loaded.DirectoryPath);
        Assert.Equal(indexed, loaded.LastIndexedAt);
        Assert.Equal(1, loaded.Position);
    }

    [Fact]
    public async Task WhenDeletingMiddle_ThenRemainingPositionsAreContiguous() {
        // arrange
        using var factory = new InfoPhoenixWebFactory();
        var store = factory.Services.GetRequiredService<CollectionStore>();
        var items = await SeedAsync(store, 0, 1, 2);
        var b = items[1];

        // act
        var deleted = await store.DeleteAsync(b.Id, TestContext.Current.CancellationToken);

        // assert
        var list = await store.ListAsync(TestContext.Current.CancellationToken);
        Assert.True(deleted);
        Assert.Equal(["A", "C"], list.Select(item => item.Name));
        Assert.Equal([0, 1], list.Select(item => item.Position));
    }

    [Fact]
    public async Task WhenDeletingFirst_ThenRemainingPositionsAreContiguous() {
        // arrange
        using var factory = new InfoPhoenixWebFactory();
        var store = factory.Services.GetRequiredService<CollectionStore>();
        var items = await SeedAsync(store, 0, 1, 2);
        var a = items[0];

        // act
        await store.DeleteAsync(a.Id, TestContext.Current.CancellationToken);

        // assert
        var list = await store.ListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(["B", "C"], list.Select(item => item.Name));
        Assert.Equal([0, 1], list.Select(item => item.Position));
    }

    [Fact]
    public async Task WhenDeletingUnknownId_ThenPositionsAreUnchanged() {
        // arrange
        using var factory = new InfoPhoenixWebFactory();
        var store = factory.Services.GetRequiredService<CollectionStore>();
        await SeedAsync(store, 0, 5, 9);

        // act
        var deleted = await store.DeleteAsync(Guid.NewGuid(), TestContext.Current.CancellationToken);

        // assert
        Assert.False(deleted);
        Assert.Equal([0, 5, 9], (await store.ListAsync(TestContext.Current.CancellationToken)).Select(item => item.Position));
    }

    [Fact]
    public async Task WhenDeletingFromRowsWithGaps_ThenPositionsHeal() {
        // arrange
        using var factory = new InfoPhoenixWebFactory();
        var store = factory.Services.GetRequiredService<CollectionStore>();
        var items = await SeedAsync(store, 0, 5, 9);
        var b = items[1];

        // act
        await store.DeleteAsync(b.Id, TestContext.Current.CancellationToken);

        // assert
        var list = await store.ListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(["A", "C"], list.Select(item => item.Name));
        Assert.Equal([0, 1], list.Select(item => item.Position));
    }

    [Fact]
    public async Task WhenSettingLastIndexedAt_ThenOnlyThatColumnOfThatCollectionChanges() {
        // arrange
        using var factory = new InfoPhoenixWebFactory();
        var store = factory.Services.GetRequiredService<CollectionStore>();
        var items = await SeedAsync(store, 0, 1);
        var indexedAt = new DateTimeOffset(2026, 5, 17, 10, 30, 0, TimeSpan.Zero);

        // act
        await store.SetLastIndexedAtAsync(items[0].Id, indexedAt, TestContext.Current.CancellationToken);

        // assert
        var list = await store.ListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(
            [(items[0].Id, "A", items[0].DirectoryPath, 0, (DateTimeOffset?)indexedAt), (items[1].Id, "B", items[1].DirectoryPath, 1, null)],
            list.Select(item => (item.Id, item.Name, item.DirectoryPath, item.Position, item.LastIndexedAt)));
    }

    private static async Task AssertUnchangedAsync(CollectionStore store) {
        var list = await store.ListAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["A", "B", "C"], list.Select(item => item.Name));
        Assert.Equal([0, 1, 2], list.Select(item => item.Position));
    }
}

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
}

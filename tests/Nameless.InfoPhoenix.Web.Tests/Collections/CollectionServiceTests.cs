using Microsoft.Extensions.DependencyInjection;

namespace Nameless.InfoPhoenix.Web.Collections;

public class CollectionServiceTests {
    private static CollectionService GetService(InfoPhoenixWebFactory factory) => factory.Services.GetRequiredService<CollectionService>();

    private static string CreateFolder(InfoPhoenixWebFactory factory, string relative) {
        var path = Path.Combine(factory.DataDirectory, relative);

        Directory.CreateDirectory(path);

        return path;
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task WhenNameIsBlank_ThenNameRequiredAndNothingSaved(string? name) {
        // arrange
        using var factory = new InfoPhoenixWebFactory();
        var service = GetService(factory);

        // act
        var result = await service.CreateAsync(name, CreateFolder(factory, "docs"), Ct);

        // assert
        Assert.False(result.Succeeded);
        Assert.Equal([CollectionError.NameRequired], result.Errors);
        Assert.Empty(await service.ListAsync(Ct));
    }

    [Fact]
    public async Task WhenNameHasSurroundingSpaces_ThenStoredTrimmed() {
        // arrange
        using var factory = new InfoPhoenixWebFactory();
        var service = GetService(factory);

        // act
        var result = await service.CreateAsync("  Docs  ", CreateFolder(factory, "docs"), Ct);

        // assert
        Assert.True(result.Succeeded);
        Assert.Equal("Docs", (await service.ListAsync(Ct)).Single().Name);
    }

    [Fact]
    public async Task WhenNameDiffersOnlyByCase_ThenNameTaken() {
        // arrange
        using var factory = new InfoPhoenixWebFactory();
        var service = GetService(factory);
        await service.CreateAsync("Coleção", CreateFolder(factory, "a"), Ct);

        // act
        var result = await service.CreateAsync("COLEÇÃO", CreateFolder(factory, "b"), Ct);

        // assert
        Assert.Equal([CollectionError.NameTaken], result.Errors);
    }

    [Fact]
    public async Task WhenNameDiffersByAccent_ThenBothAccepted() {
        // arrange
        using var factory = new InfoPhoenixWebFactory();
        var service = GetService(factory);

        // act
        var first = await service.CreateAsync("Colecao", CreateFolder(factory, "a"), Ct);
        var second = await service.CreateAsync("Coleção", CreateFolder(factory, "b"), Ct);

        // assert
        Assert.True(first.Succeeded);
        Assert.True(second.Succeeded);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public async Task WhenPathIsBlank_ThenPathRequired(string? path) {
        // arrange
        using var factory = new InfoPhoenixWebFactory();

        // act
        var result = await GetService(factory).CreateAsync("Docs", path, Ct);

        // assert
        Assert.Equal([CollectionError.PathRequired], result.Errors);
    }

    [Theory]
    [InlineData(@"docs\a")]
    [InlineData("C:\\docs\0x")]
    public async Task WhenPathIsRelativeOrHasNul_ThenPathInvalid(string path) {
        // arrange
        using var factory = new InfoPhoenixWebFactory();

        // act
        var result = await GetService(factory).CreateAsync("Docs", path, Ct);

        // assert
        Assert.Equal([CollectionError.PathInvalid], result.Errors);
    }

    [Fact]
    public async Task WhenFolderDoesNotExist_ThenPathNotFoundWithoutThrowing() {
        // arrange
        using var factory = new InfoPhoenixWebFactory();
        var missing = Path.Combine(factory.DataDirectory, "missing");

        // act
        var result = await GetService(factory).CreateAsync("Docs", missing, Ct);

        // assert
        Assert.Equal([CollectionError.PathNotFound], result.Errors);
    }

    [Fact]
    public async Task WhenSameFolderTypedDifferently_ThenPathTaken() {
        // arrange
        using var factory = new InfoPhoenixWebFactory();
        var service = GetService(factory);
        var folder = CreateFolder(factory, @"X\a");
        await service.CreateAsync("One", folder + @"\", Ct);

        // act
        var result = await service.CreateAsync("Two", Path.Combine(factory.DataDirectory, "x/A").Replace('\\', '/'), Ct);

        // assert
        Assert.Equal([CollectionError.PathTaken], result.Errors);
    }

    [Fact]
    public async Task WhenSameFolderReachedWithDotDot_ThenPathTaken() {
        // arrange
        using var factory = new InfoPhoenixWebFactory();
        var service = GetService(factory);
        var folder = CreateFolder(factory, "docs");
        CreateFolder(factory, "other");
        await service.CreateAsync("One", folder, Ct);

        // act
        var result = await service.CreateAsync("Two", Path.Combine(factory.DataDirectory, "other", "..", "docs"), Ct);

        // assert
        Assert.Equal([CollectionError.PathTaken], result.Errors);
    }

    [Fact]
    public async Task WhenParentAndChildFolders_ThenBothAccepted() {
        // arrange
        using var factory = new InfoPhoenixWebFactory();
        var service = GetService(factory);
        var parent = CreateFolder(factory, "docs");
        var child = CreateFolder(factory, @"docs\child");

        // act
        var first = await service.CreateAsync("Parent", parent, Ct);
        var second = await service.CreateAsync("Child", child, Ct);

        // assert
        Assert.True(first.Succeeded);
        Assert.True(second.Succeeded);
    }

    [Fact]
    public async Task WhenSaving_ThenStoredPathIsFullWithoutTrailingSeparator() {
        // arrange
        using var factory = new InfoPhoenixWebFactory();
        var service = GetService(factory);
        var folder = CreateFolder(factory, "docs");

        // act
        await service.CreateAsync("Docs", folder + Path.DirectorySeparatorChar, Ct);

        // assert
        var stored = (await service.ListAsync(Ct)).Single().DirectoryPath;
        Assert.Equal(folder, stored);
        Assert.True(Path.IsPathFullyQualified(stored));
    }

    [Fact]
    public async Task WhenPathIsDriveRoot_ThenTrailingSeparatorKept() {
        // Relies on the temp path's drive root existing; only the temp database is written.
        // arrange
        using var factory = new InfoPhoenixWebFactory();
        var root = Path.GetPathRoot(Path.GetTempPath())!;

        // act
        var result = await GetService(factory).CreateAsync("Root", root, Ct);

        // assert
        Assert.True(result.Succeeded);
        Assert.Equal(root, result.Collection!.DirectoryPath);
    }

    [Fact]
    public async Task WhenNameBlankAndFolderMissing_ThenBothErrorsAndNothingSaved() {
        // arrange
        using var factory = new InfoPhoenixWebFactory();
        var service = GetService(factory);

        // act
        var result = await service.CreateAsync(" ", Path.Combine(factory.DataDirectory, "missing"), Ct);

        // assert
        Assert.Equal([CollectionError.NameRequired, CollectionError.PathNotFound], result.Errors);
        Assert.Empty(await service.ListAsync(Ct));
    }

    [Fact]
    public async Task WhenCreatingFirstTwo_ThenPositionsAreZeroThenOne() {
        // arrange
        using var factory = new InfoPhoenixWebFactory();
        var service = GetService(factory);

        // act
        var first = await service.CreateAsync("A", CreateFolder(factory, "a"), Ct);
        var second = await service.CreateAsync("B", CreateFolder(factory, "b"), Ct);

        // assert
        Assert.Equal(0, first.Collection!.Position);
        Assert.Equal(1, second.Collection!.Position);
    }

    [Fact]
    public async Task WhenDeletingMiddleThenAdding_ThenPositionsStayContiguous() {
        // arrange
        using var factory = new InfoPhoenixWebFactory();
        var service = GetService(factory);
        await service.CreateAsync("A", CreateFolder(factory, "a"), Ct);
        var middle = await service.CreateAsync("B", CreateFolder(factory, "b"), Ct);
        await service.CreateAsync("C", CreateFolder(factory, "c"), Ct);
        await service.DeleteAsync(middle.Collection!.Id, Ct);

        // act
        var fourth = await service.CreateAsync("D", CreateFolder(factory, "d"), Ct);

        // assert
        Assert.Equal(2, fourth.Collection!.Position);
        var list = await service.ListAsync(Ct);
        Assert.Equal([0, 1, 2], list.Select(item => item.Position));
        Assert.Equal(["A", "C", "D"], list.Select(item => item.Name));
    }

    [Fact]
    public async Task WhenUpdatingKeepingOrRecasingOwnNameAndPath_ThenSucceeds() {
        // arrange
        using var factory = new InfoPhoenixWebFactory();
        var service = GetService(factory);
        var folder = CreateFolder(factory, "docs");
        var created = await service.CreateAsync("Docs", folder, Ct);

        // act
        var same = await service.UpdateAsync(created.Collection!.Id, "Docs", folder, Ct);
        var recased = await service.UpdateAsync(created.Collection.Id, "DOCS", folder.ToUpperInvariant(), Ct);

        // assert
        Assert.True(same.Succeeded);
        Assert.True(recased.Succeeded);
        Assert.Equal("DOCS", (await service.GetAsync(created.Collection.Id, Ct))!.Name);
    }

    [Fact]
    public async Task WhenUpdatingToAnotherNameAndPath_ThenNameTakenAndPathTaken() {
        // arrange
        using var factory = new InfoPhoenixWebFactory();
        var service = GetService(factory);
        var folderA = CreateFolder(factory, "a");
        await service.CreateAsync("A", folderA, Ct);
        var b = await service.CreateAsync("B", CreateFolder(factory, "b"), Ct);

        // act
        var result = await service.UpdateAsync(b.Collection!.Id, "a", folderA, Ct);

        // assert
        Assert.Equal([CollectionError.NameTaken, CollectionError.PathTaken], result.Errors);
    }

    [Fact]
    public async Task WhenUpdatingUnknownId_ThenNotFound() {
        // arrange
        using var factory = new InfoPhoenixWebFactory();

        // act
        var result = await GetService(factory).UpdateAsync(Guid.NewGuid(), "X", CreateFolder(factory, "x"), Ct);

        // assert
        Assert.Equal([CollectionError.NotFound], result.Errors);
    }

    [Fact]
    public async Task WhenUpdating_ThenPositionAndLastIndexedAtPreserved() {
        // arrange
        using var factory = new InfoPhoenixWebFactory();
        var service = GetService(factory);
        var store = factory.Services.GetRequiredService<CollectionStore>();
        await service.CreateAsync("A", CreateFolder(factory, "a"), Ct);
        var created = (await service.CreateAsync("B", CreateFolder(factory, "b"), Ct)).Collection!;
        var indexedAt = new DateTimeOffset(2026, 5, 17, 10, 30, 0, TimeSpan.Zero);
        var path = created.DirectoryPath;
        created.LastIndexedAt = indexedAt;
        await store.UpdateAsync(created, Ct);

        // act
        await service.UpdateAsync(created.Id, "Renamed", path, Ct);
        var loaded = await service.GetAsync(created.Id, Ct);

        // assert
        Assert.Equal("Renamed", loaded!.Name);
        Assert.Equal(1, loaded.Position);
        Assert.Equal(indexedAt, loaded.LastIndexedAt);
    }

    [Fact]
    public async Task WhenDeleting_ThenRecordGoneButFolderAndFilesRemain() {
        // arrange
        using var factory = new InfoPhoenixWebFactory();
        var service = GetService(factory);
        var folder = CreateFolder(factory, "docs");
        var file = Path.Combine(folder, "note.txt");
        await File.WriteAllTextAsync(file, "hello", Ct);
        var created = await service.CreateAsync("Docs", folder, Ct);

        // act
        var deleted = await service.DeleteAsync(created.Collection!.Id, Ct);

        // assert
        Assert.True(deleted);
        Assert.Null(await service.GetAsync(created.Collection.Id, Ct));
        Assert.True(Directory.Exists(folder));
        Assert.True(File.Exists(file));
    }

    [Fact]
    public async Task WhenDeletingUnknownId_ThenReturnsFalse() {
        // arrange
        using var factory = new InfoPhoenixWebFactory();

        // act & assert
        Assert.False(await GetService(factory).DeleteAsync(Guid.NewGuid(), Ct));
    }

    [Fact]
    public async Task WhenReordering_ThenListFollowsNewOrderWithContiguousPositions() {
        // arrange
        using var factory = new InfoPhoenixWebFactory();
        var service = GetService(factory);
        var a = (await service.CreateAsync("A", CreateFolder(factory, "a"), Ct)).Collection!;
        var b = (await service.CreateAsync("B", CreateFolder(factory, "b"), Ct)).Collection!;
        var c = (await service.CreateAsync("C", CreateFolder(factory, "c"), Ct)).Collection!;

        // act
        var result = await service.ReorderAsync([c.Id, a.Id, b.Id], Ct);

        // assert
        var list = await service.ListAsync(Ct);
        Assert.True(result);
        Assert.Equal(["C", "A", "B"], list.Select(item => item.Name));
        Assert.Equal([0, 1, 2], list.Select(item => item.Position));
    }
}

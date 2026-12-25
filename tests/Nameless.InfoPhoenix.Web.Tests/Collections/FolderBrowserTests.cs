namespace Nameless.InfoPhoenix.Web.Collections;

public sealed class FolderBrowserTests : IDisposable {
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ip-folderbrowser-" + Guid.NewGuid().ToString("N"));

    public FolderBrowserTests() => Directory.CreateDirectory(_root);

    public void Dispose() {
        foreach (var directory in Directory.EnumerateDirectories(_root)) {
            File.SetAttributes(directory, FileAttributes.Directory);
        }

        Directory.Delete(_root, recursive: true);
    }

    [Theory]
    [InlineData(@"C:\a\b", "b")]
    [InlineData(@"C:\a\b\", "b")]
    [InlineData(@"D:\", "")]
    [InlineData(@"  C:\a\b  ", "b")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void WhenAskingForTheNameOfAFolder_ThenItIsTheLastPartOfThePath(string? path, string expected) {
        // arrange & act
        var actual = FolderBrowser.GetName(path);

        // assert
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void WhenListingSubfolders_ThenReturnsOnlyFoldersAsFullPathsSortedIgnoringCase() {
        // arrange
        Directory.CreateDirectory(Path.Combine(_root, "b"));
        Directory.CreateDirectory(Path.Combine(_root, "A"));
        Directory.CreateDirectory(Path.Combine(_root, "c"));
        File.WriteAllText(Path.Combine(_root, "file.txt"), "x");

        // act
        var result = FolderBrowser.GetSubfolders(_root);

        // assert
        Assert.Equal([Path.Combine(_root, "A"), Path.Combine(_root, "b"), Path.Combine(_root, "c")], result);
    }

    [Fact]
    public void WhenFoldersAreHiddenOrSystem_ThenTheyAreExcluded() {
        // arrange
        var visible = Directory.CreateDirectory(Path.Combine(_root, "visible"));
        var hidden = Directory.CreateDirectory(Path.Combine(_root, "hidden"));
        var system = Directory.CreateDirectory(Path.Combine(_root, "system"));
        File.SetAttributes(hidden.FullName, FileAttributes.Directory | FileAttributes.Hidden);
        File.SetAttributes(system.FullName, FileAttributes.Directory | FileAttributes.System);

        // act
        var result = FolderBrowser.GetSubfolders(_root);

        // assert
        Assert.Equal([visible.FullName], result);
    }

    [Fact]
    public void WhenPathIsMissingOrAFile_ThenSubfoldersAreEmpty() {
        // arrange
        var file = Path.Combine(_root, "file.txt");
        File.WriteAllText(file, "x");

        // act / assert
        Assert.Empty(FolderBrowser.GetSubfolders(Path.Combine(_root, "missing")));
        Assert.Empty(FolderBrowser.GetSubfolders(file));
    }

    [Fact]
    public void WhenFolderIsEmpty_ThenSubfoldersAreEmpty() => Assert.Empty(FolderBrowser.GetSubfolders(_root));

    [Fact]
    public void WhenResolvingExistingFolder_ThenReturnsCleanedPath() {
        // act
        var result = FolderBrowser.ResolveStart("  " + _root + Path.DirectorySeparatorChar + "  ");

        // assert
        Assert.Equal(_root, result);
    }

    [Fact]
    public void WhenResolvingDriveRoot_ThenRootIsKept() {
        // arrange
        var drive = Path.GetPathRoot(_root)!;

        // act / assert
        Assert.Equal(drive, FolderBrowser.ResolveStart(drive));
    }

    [Fact]
    public void WhenResolvingInvalidStart_ThenReturnsNull() {
        // arrange
        var file = Path.Combine(_root, "file.txt");
        File.WriteAllText(file, "x");

        // act / assert
        Assert.Null(FolderBrowser.ResolveStart(null));
        Assert.Null(FolderBrowser.ResolveStart("   "));
        Assert.Null(FolderBrowser.ResolveStart(@"relative\path"));
        Assert.Null(FolderBrowser.ResolveStart(Path.Combine(_root, "missing")));
        Assert.Null(FolderBrowser.ResolveStart(file));
    }

    [Fact]
    public void WhenGettingParent_ThenDriveRootHasNone() {
        // arrange
        var drive = Path.GetPathRoot(_root)!;

        // act / assert
        Assert.Equal(Path.Combine(drive, "a"), FolderBrowser.GetParent(Path.Combine(drive, "a", "b")));
        Assert.Equal(drive, FolderBrowser.GetParent(Path.Combine(drive, "a") + Path.DirectorySeparatorChar));
        Assert.Null(FolderBrowser.GetParent(drive));
    }

    [Fact]
    public void WhenListingDrives_ThenEntriesAreExistingRoots() {
        // act
        var drives = FolderBrowser.GetDrives();

        // assert
        Assert.NotEmpty(drives);
        Assert.All(drives, drive => {
            Assert.Equal(drive, Path.GetPathRoot(drive));
            Assert.True(Directory.Exists(drive));
        });
    }
}

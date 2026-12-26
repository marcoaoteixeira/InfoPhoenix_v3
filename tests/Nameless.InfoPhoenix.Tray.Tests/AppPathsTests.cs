namespace Nameless.InfoPhoenix.Tray;

// Compares strings only: nothing here touches the folders.
public class AppPathsTests {
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void WhenNoFolderIsConfigured_ThenUsesTheFoldersOfTheUser(string? dataDirectory) {
        // arrange
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "InfoPhoenix");

        // act
        var paths = new AppPaths(dataDirectory);

        // assert
        Assert.Equal(Path.Combine(root, "data", "infophoenix.db"), paths.DatabasePath);
        Assert.Equal(Path.Combine(root, "logs"), paths.LogsDirectory);
        Assert.Equal(Path.Combine(root, "backups"), paths.BackupsDirectory);
    }

    [Fact]
    public void WhenAFolderIsConfigured_ThenEverythingIsInsideIt() {
        // act
        var paths = new AppPaths(@"C:\somewhere\data");

        // assert
        Assert.Equal(@"C:\somewhere\data\infophoenix.db", paths.DatabasePath);
        Assert.Equal(@"C:\somewhere\data\logs", paths.LogsDirectory);
        Assert.Equal(@"C:\somewhere\data\backups", paths.BackupsDirectory);
    }
}

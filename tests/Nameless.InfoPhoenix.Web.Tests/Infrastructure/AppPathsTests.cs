using Microsoft.Extensions.Configuration;

namespace Nameless.InfoPhoenix.Web.Infrastructure;

public class AppPathsTests {
    [Fact]
    public void LogsDirectory_WhenNotOverridden_ThenIsTheLogsFolderOfTheUser() {
        // arrange
        var paths = new AppPaths(new ConfigurationBuilder().Build());

        // act & assert
        Assert.Equal(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "InfoPhoenix", "logs"),
                     paths.LogsDirectory);
    }

    [Fact]
    public void LogsDirectory_WhenTheDataDirectoryIsOverridden_ThenIsInsideIt() {
        // arrange
        var dataDirectory = Path.Combine(Path.GetTempPath(), "InfoPhoenix.Tests", "data");
        var configuration = new ConfigurationBuilder()
                            .AddInMemoryCollection([new(AppPaths.DataDirectoryKey, dataDirectory)])
                            .Build();

        // act
        var paths = new AppPaths(configuration);

        // assert
        Assert.Equal(Path.Combine(dataDirectory, "logs"), paths.LogsDirectory);
    }

    [Fact]
    public void IndexDirectory_ThenIsTheIndexFolderOfTheDataDirectory() {
        // arrange
        var paths = new AppPaths(new ConfigurationBuilder().Build());

        // act & assert
        Assert.Equal(Path.Combine(paths.DataDirectory, "index"), paths.IndexDirectory);
    }
}

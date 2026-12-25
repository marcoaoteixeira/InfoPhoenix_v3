namespace Nameless.InfoPhoenix.Tray.Logging;

public sealed class LogFilesTests : IDisposable {
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "InfoPhoenix.Tests", Guid.NewGuid().ToString("N"));

    public void Dispose() {
        if (Directory.Exists(_directory)) {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void DefaultDirectory_ThenIsTheLogsFolderOfTheUser() {
        Assert.Equal(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "InfoPhoenix", "logs"),
                     LogFiles.DefaultDirectory);
    }

    [Fact]
    public void FindLatest_ThenReturnsTheHighestNameOfThePrefix() {
        // arrange: written from the highest name down, so last write times say the opposite of the names
        string[] names = [
            "tray-20261223.log", "web-20261222_001.log", "web-20261222.log", "web-20261221.log", "infophoenix-20261224.log"
        ];
        var time = new DateTime(2026, 12, 24, 0, 0, 0, DateTimeKind.Utc);
        Directory.CreateDirectory(_directory);

        foreach (var name in names) {
            var path = Path.Combine(_directory, name);
            File.WriteAllText(path, name);
            File.SetLastWriteTimeUtc(path, time);
            time = time.AddHours(1);
        }

        // act
        var latest = LogFiles.FindLatest(_directory, "web-");

        // assert
        Assert.Equal(Path.Combine(_directory, "web-20261222_001.log"), latest);
    }

    [Fact]
    public void FindLatest_WhenTheFolderDoesNotExist_ThenReturnsNull() {
        Assert.Null(LogFiles.FindLatest(_directory, "web-"));
    }

    [Fact]
    public void FindLatest_WhenThereIsNoFileOfThePrefix_ThenReturnsNull() {
        // arrange
        Directory.CreateDirectory(_directory);
        var empty = LogFiles.FindLatest(_directory, "web-");
        File.WriteAllText(Path.Combine(_directory, "tray-20261222.log"), "other");

        // act
        var onlyOtherPrefix = LogFiles.FindLatest(_directory, "web-");

        // assert
        Assert.Null(empty);
        Assert.Null(onlyOtherPrefix);
    }

    [Fact]
    public void CreateLogger_WhileOpen_ThenTheDailyFileCanBeRead() {
        // arrange
        using var logger = LogFiles.CreateLogger(_directory);

        // act
        logger.Information("Hello from {Source}", "the test");

        // assert
        var path = LogFiles.FindLatest(_directory, "tray-");
        Assert.NotNull(path);
        Assert.Matches(@"^tray-\d{8}\.log$", Path.GetFileName(path));

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);
        Assert.Contains("[INF] Hello from the test", reader.ReadToEnd(), StringComparison.Ordinal);
    }
}

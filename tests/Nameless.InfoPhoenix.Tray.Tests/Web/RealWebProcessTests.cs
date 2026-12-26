using System.Diagnostics;
using System.Net;
using System.Reflection;
using Microsoft.Data.Sqlite;
using Nameless.InfoPhoenix.Tray.Logging;
using Serilog.Core;

namespace Nameless.InfoPhoenix.Tray.Web;

/// <summary>
///     Runs the real Web executable, built from this solution, to guard the contract between the two.
/// </summary>
public sealed class RealWebProcessTests : IDisposable {
    // The child process inherits it, so the user's data is never touched.
    private const string DataDirectoryVariable = "InfoPhoenix__DataDirectory";

    private const string ShutdownMessage = "Application is shutting down";

    private readonly string _dataDirectory = Path.Combine(Path.GetTempPath(), "InfoPhoenix.Tests", Guid.NewGuid().ToString("N"));
    private readonly WebProcess _webProcess = new(FindWebExecutable());

    private string LogsDirectory => Path.Combine(_dataDirectory, "logs");

    public RealWebProcessTests() {
        Environment.SetEnvironmentVariable(DataDirectoryVariable, _dataDirectory);
    }

    public void Dispose() {
        _webProcess.Dispose();
        Environment.SetEnvironmentVariable(DataDirectoryVariable, value: null);

        if (Directory.Exists(_dataDirectory)) {
            Directory.Delete(_dataDirectory, recursive: true);
        }
    }

    [Fact]
    public async Task GetUrlAsync_WithTheRealWeb_ThenTheReturnedUrlServesTheUi() {
        // arrange
        using var client = new HttpClient();

        // act
        var url = await _webProcess.GetUrlAsync();
        using var response = await client.GetAsync(new Uri(url), TestContext.Current.CancellationToken);

        // assert
        Assert.StartsWith("http://127.0.0.1:", url, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Dispose_WhenTheWebIsRunning_ThenItStopsAcceptingConnections() {
        // arrange
        using var client = new HttpClient();
        var url = new Uri(await _webProcess.GetUrlAsync());

        // act
        _webProcess.Dispose();
        var exception = await Assert.ThrowsAsync<HttpRequestException>(
            () => client.GetAsync(url, TestContext.Current.CancellationToken));

        // assert
        Assert.Equal(HttpRequestError.ConnectionError, exception.HttpRequestError);
    }

    [Fact]
    public async Task GetUrlAsync_WithTheRealWeb_ThenItLogsToTheFolderAndPrefixTheTrayReads() {
        // arrange
        await _webProcess.GetUrlAsync();

        // act
        var path = LogFiles.FindLatest(LogsDirectory, "web-");
        Assert.NotNull(path);
        var whileRunning = await ReadSharedAsync(path);
        _webProcess.Dispose();
        var afterKill = await ReadSharedAsync(path);

        // assert
        Assert.Matches(@"^web-\d{8}\.log$", Path.GetFileName(path));
        Assert.Contains("Now listening on", whileRunning, StringComparison.Ordinal);
        Assert.StartsWith(whileRunning, afterKill, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetUrlAsync_WhenTheRealWebCrashesAtStartup_ThenItsLogHasTheException() {
        // arrange: a folder where the database file should be makes the migration fail
        Directory.CreateDirectory(Path.Combine(_dataDirectory, "infophoenix.db"));

        // act
        await Assert.ThrowsAsync<InvalidOperationException>(_webProcess.GetUrlAsync);

        // assert
        var path = LogFiles.FindLatest(LogsDirectory, "web-");
        Assert.NotNull(path);
        var log = await ReadSharedAsync(path);
        Assert.Contains("The Web crashed.", log, StringComparison.Ordinal);
        Assert.Contains("SqliteException", log, StringComparison.Ordinal);
    }

    [Fact]
    public async Task StopAsync_WithTheRealWeb_ThenItShutsDownByItself() {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = new HttpClient();
        var url = new Uri(await _webProcess.GetUrlAsync());
        var process = (Process)typeof(WebProcess).GetField("_process", BindingFlags.Instance | BindingFlags.NonPublic)!
                                                 .GetValue(_webProcess)!;
        var key = process.StartInfo.Environment["INFOPHOENIX_CONTROL_KEY"];

        // act: a call without the key first, the Web must survive it
        using var rejected = await client.PostAsync(new Uri(url, "/api/control/shutdown"), content: null, cancellationToken);
        using var page = await client.GetAsync(url, cancellationToken);
        await _webProcess.StopAsync();

        // assert
        Assert.Equal(HttpStatusCode.Unauthorized, rejected.StatusCode);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);

        // A killed Web never writes this line.
        var log = await ReadWebLogAsync();
        Assert.Contains(ShutdownMessage, log, StringComparison.Ordinal);
        Assert.NotNull(key);
        Assert.DoesNotContain(key, log, StringComparison.OrdinalIgnoreCase);

        using var newClient = new HttpClient();
        var exception = await Assert.ThrowsAsync<HttpRequestException>(() => newClient.GetAsync(url, cancellationToken));
        Assert.Equal(HttpRequestError.ConnectionError, exception.HttpRequestError);
    }

    [Fact]
    public async Task StopAsync_WhileTheRealWebIsStarting_ThenItShutsDownAfterTheStartAndCanStartAgain() {
        // arrange
        var start = _webProcess.GetUrlAsync();

        // act
        await _webProcess.StopAsync();

        // assert
        Assert.StartsWith("http://127.0.0.1:", await start, StringComparison.Ordinal);
        Assert.Contains(ShutdownMessage, await ReadWebLogAsync(), StringComparison.Ordinal);

        using var client = new HttpClient();
        using var response = await client.GetAsync(new Uri(await _webProcess.GetUrlAsync()),
                                                   TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // Synchronous: the Tray's code after an await runs only while this thread pumps.
    [Fact]
    public void BackUp_WithTheRealWeb_ThenItIsStoppedCopiedAndStartedAgain() {
        // arrange: the Tray's folders come from the value the Web receives in the variable
        var paths = new AppPaths(_dataDirectory);
        var desktop = new FakeDesktop { ChooseFolderResult = folder => folder };
        using var context = new TrayApplicationContext(FindWebExecutable(), paths, desktop, Logger.None);
        var menu = ((NotifyIcon)typeof(TrayApplicationContext)
                                .GetField("_notifyIcon", BindingFlags.Instance | BindingFlags.NonPublic)!
                                .GetValue(context)!).ContextMenuStrip!;
        var items = menu.Items.Cast<ToolStripItem>().ToArray();
        items.Single(item => item.Text == "Abrir InfoPhoenix").PerformClick();
        TrayApplicationContextTests.PumpUntil(() => desktop.Opened.Count == 1);
        Assert.True(File.Exists(paths.DatabasePath));
        Assert.NotNull(LogFiles.FindLatest(paths.LogsDirectory, "web-"));

        // act
        items.Single(item => item.Text == "Fazer backup do banco de dados").PerformClick();
        TrayApplicationContextTests.PumpUntil(() => desktop.Opened.Count == 2);

        // assert
        using var client = new HttpClient();
        var page = client.GetAsync(new Uri(desktop.Opened[1]), TestContext.Current.CancellationToken);
        TrayApplicationContextTests.PumpUntil(() => page.IsCompleted);
        Assert.True(page.IsCompletedSuccessfully);

        using var stream = new FileStream(LogFiles.FindLatest(paths.LogsDirectory, "web-")!, FileMode.Open,
                                          FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);
        Assert.Contains(ShutdownMessage, reader.ReadToEnd(), StringComparison.Ordinal);

        using var copy = new SqliteConnection(
            $"Data Source={Assert.Single(Directory.GetFiles(paths.BackupsDirectory, "*.bkp"))};Pooling=False");
        copy.Open();
        using var command = copy.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'Collections'";
        Assert.Equal(1L, command.ExecuteScalar());
    }

    private async Task<string> ReadWebLogAsync() {
        var path = LogFiles.FindLatest(LogsDirectory, "web-");
        Assert.NotNull(path);

        return await ReadSharedAsync(path);
    }

    // As Notepad does: the Web may still have the file open for writing.
    private static async Task<string> ReadSharedAsync(string path) {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);

        return await reader.ReadToEndAsync(TestContext.Current.CancellationToken);
    }

    private static string FindWebExecutable() {
        var configuration = typeof(RealWebProcessTests).Assembly
                                                       .GetCustomAttribute<AssemblyConfigurationAttribute>()!
                                                       .Configuration;
        var root = new DirectoryInfo(AppContext.BaseDirectory);

        while (!File.Exists(Path.Combine(root.FullName, "InfoPhoenix.slnx"))) {
            root = root.Parent ?? throw new InvalidOperationException("Solution folder not found.");
        }

        return Path.Combine(root.FullName, "src", "Nameless.InfoPhoenix.Web", "bin", configuration, "net11.0", "win-x64",
                            "Nameless.InfoPhoenix.Web.exe");
    }
}

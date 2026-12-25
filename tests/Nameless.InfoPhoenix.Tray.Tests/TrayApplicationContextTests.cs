using System.Diagnostics;
using System.Reflection;
using Nameless.InfoPhoenix.Tray.Logging;
using Nameless.InfoPhoenix.Tray.Web;
using Serilog.Core;

namespace Nameless.InfoPhoenix.Tray;

public sealed class TrayApplicationContextTests : IDisposable {
    private readonly string _logsDirectory = Path.Combine(Path.GetTempPath(), "InfoPhoenix.Tests", Guid.NewGuid().ToString("N"));
    private readonly Logger _logger;

    public TrayApplicationContextTests() {
        _logger = LogFiles.CreateLogger(_logsDirectory);
    }

    public void Dispose() {
        _logger.Dispose();

        if (Directory.Exists(_logsDirectory)) {
            Directory.Delete(_logsDirectory, recursive: true);
        }
    }

    [Fact]
    public void WhenCreated_ThenLoadsEmbeddedIconWithoutThrowing() {
        // arrange & act
        var exception = Record.Exception(() => {
            using var context = CreateContext("web.exe");
        });

        // assert
        Assert.Null(exception);
    }

    [Fact]
    public void WhenCreated_ThenMenuOffersToOpenTheWebToViewTheLogsAndToExit() {
        // arrange
        using var context = CreateContext("web.exe");

        // act
        var items = MenuItems(context);

        // assert
        Assert.Collection(items,
                          item => Assert.Equal("Abrir InfoPhoenix", item.Text),
                          item => Assert.IsType<ToolStripSeparator>(item),
                          item => {
                              Assert.Equal("Ver logs da aplicação", item.Text);
                              Assert.Equal(["Web", "Tray"], SubItems(item).Select(subItem => subItem.Text));
                          },
                          item => Assert.IsType<ToolStripSeparator>(item),
                          item => Assert.Equal("Fechar", item.Text));
    }

    [Fact]
    public void Open_WhenTheWebCannotStart_ThenTheExceptionIsInTheTrayLog() {
        // arrange
        using var context = CreateContext(Path.Combine(_logsDirectory, "missing", "web.exe"));

        // act
        MenuItems(context).Single(item => item.Text == "Abrir InfoPhoenix").PerformClick();

        // assert
        Assert.Contains("Win32Exception", ReadTrayLog(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Web", "web-")]
    [InlineData("Tray", "tray-")]
    public void ViewLog_WhenThereIsNoLogFile_ThenTheTrayLogRecordsItsPrefix(string item, string prefix) {
        // arrange: an empty logs folder, so no file can be opened by a real program, whatever the prefix
        using var context = new TrayApplicationContext("web.exe", Path.Combine(_logsDirectory, "empty"), _logger);
        var logs = MenuItems(context).Single(menuItem => menuItem.Text == "Ver logs da aplicação");

        // act
        SubItems(logs).Single(subItem => subItem.Text == item).PerformClick();

        // assert
        Assert.Contains($"No log file with prefix {prefix} to open.", ReadTrayLog(), StringComparison.Ordinal);
    }

    [Fact]
    public void Close_WhenTheWebWasNeverStarted_ThenTheThreadExitsAndTheIconIsHidden() {
        // arrange
        using var context = CreateContext("web.exe");
        var exited = false;
        context.ThreadExit += (_, _) => exited = true;

        // act
        Click(context, "Fechar");

        // assert
        PumpUntil(() => exited);
        Assert.False(NotifyIconOf(context).Visible);
    }

    [Fact]
    public void Close_WhenTheWebCannotBeAskedToStop_ThenItIsKilledTheWarningLoggedAndTheThreadExits() {
        // arrange: nothing listens on port 1, so the shutdown call fails
        using var fake = new FakeWeb(FakeWeb.Serve("http://127.0.0.1:1"));
        using var context = CreateContext(fake.ExecutablePath);
        var webProcess = (WebProcess)Field("_webProcess").GetValue(context)!;
        // Not through "Abrir InfoPhoenix", which would open the browser.
        var start = webProcess.GetUrlAsync();
        PumpUntil(() => start.IsCompletedSuccessfully);
        var exited = false;
        context.ThreadExit += (_, _) => exited = true;

        // act
        Click(context, "Fechar");

        // assert
        PumpUntil(() => exited);
        Assert.False(NotifyIconOf(context).Visible);
        Assert.Contains("[WRN] Could not ask the Web to stop; it was killed.", ReadTrayLog(), StringComparison.Ordinal);
        var released = WebProcessTests.AssertReleasedAsync(Path.Combine(fake.Folder, "running"));
        PumpUntil(() => released.IsCompleted);
        Assert.True(released.IsCompletedSuccessfully);
    }

    // The test thread has no message loop: this runs what was posted to it, such as the code after an await.
    private static void PumpUntil(Func<bool> condition) {
        var elapsed = Stopwatch.StartNew();

        while (!condition()) {
            Assert.True(elapsed.Elapsed < TimeSpan.FromSeconds(20), "Timed out.");
            Application.DoEvents();
            Thread.Sleep(20);
        }
    }

    private static FieldInfo Field(string name) {
        return typeof(TrayApplicationContext).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!;
    }

    private static NotifyIcon NotifyIconOf(TrayApplicationContext context) {
        return (NotifyIcon)Field("_notifyIcon").GetValue(context)!;
    }

    private static void Click(TrayApplicationContext context, string text) {
        MenuItems(context).Single(item => item.Text == text).PerformClick();
    }

    private static ToolStripItem[] MenuItems(TrayApplicationContext context) {
        return NotifyIconOf(context).ContextMenuStrip!.Items.Cast<ToolStripItem>().ToArray();
    }

    private static IEnumerable<ToolStripItem> SubItems(ToolStripItem item) {
        return Assert.IsType<ToolStripMenuItem>(item).DropDownItems.Cast<ToolStripItem>();
    }

    private TrayApplicationContext CreateContext(string webPath) {
        return new TrayApplicationContext(webPath, _logsDirectory, _logger);
    }

    private string ReadTrayLog() {
        var path = LogFiles.FindLatest(_logsDirectory, "tray-");
        Assert.NotNull(path);

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);

        return reader.ReadToEnd();
    }
}

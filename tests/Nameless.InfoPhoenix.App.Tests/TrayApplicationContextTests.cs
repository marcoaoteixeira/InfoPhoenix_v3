using System.Reflection;
using Nameless.InfoPhoenix.App.Logging;
using Nameless.InfoPhoenix.App.Tray;
using Serilog.Core;

namespace Nameless.InfoPhoenix.App;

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
                              Assert.Equal(["Web", "Win"], SubItems(item).Select(subItem => subItem.Text));
                          },
                          item => Assert.IsType<ToolStripSeparator>(item),
                          item => Assert.Equal("Exit", item.Text));
    }

    [Fact]
    public void Open_WhenTheWebCannotStart_ThenTheExceptionIsInTheAppLog() {
        // arrange
        using var context = CreateContext(Path.Combine(_logsDirectory, "missing", "web.exe"));

        // act
        MenuItems(context).Single(item => item.Text == "Abrir InfoPhoenix").PerformClick();

        // assert
        Assert.Contains("Win32Exception", ReadAppLog(), StringComparison.Ordinal);
    }

    [Fact]
    public void ViewWebLog_WhenThereIsNoLogFile_ThenTheAppLogRecordsIt() {
        // arrange
        using var context = CreateContext("web.exe");
        var logs = MenuItems(context).Single(item => item.Text == "Ver logs da aplicação");

        // act: never click "Win" here, its file exists and would be opened by a real program
        SubItems(logs).Single(item => item.Text == "Web").PerformClick();

        // assert
        Assert.Contains("No log file with prefix web- to open.", ReadAppLog(), StringComparison.Ordinal);
    }

    private static ToolStripItem[] MenuItems(TrayApplicationContext context) {
        var notifyIcon = (NotifyIcon)typeof(TrayApplicationContext)
                                     .GetField("_notifyIcon", BindingFlags.Instance | BindingFlags.NonPublic)!
                                     .GetValue(context)!;

        return notifyIcon.ContextMenuStrip!.Items.Cast<ToolStripItem>().ToArray();
    }

    private static IEnumerable<ToolStripItem> SubItems(ToolStripItem item) {
        return Assert.IsType<ToolStripMenuItem>(item).DropDownItems.Cast<ToolStripItem>();
    }

    private TrayApplicationContext CreateContext(string webPath) {
        return new TrayApplicationContext(webPath, _logsDirectory, _logger);
    }

    private string ReadAppLog() {
        var path = LogFiles.FindLatest(_logsDirectory, "win-");
        Assert.NotNull(path);

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);

        return reader.ReadToEnd();
    }
}

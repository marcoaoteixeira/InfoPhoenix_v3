using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using Microsoft.Data.Sqlite;
using Nameless.InfoPhoenix.Tray.Logging;
using Nameless.InfoPhoenix.Tray.Web;
using Serilog.Core;

namespace Nameless.InfoPhoenix.Tray;

public sealed partial class TrayApplicationContextTests : IDisposable {
    // Never the folders of the user, and never the real desktop.
    private const string NothingListens = "echo INFOPHOENIX_URL=http://127.0.0.1:1";

    private const string SlowStart = "ping -n 3 127.0.0.1 >nul";

    private const string SuccessText =
        "Backup concluído.\n\n{0}\n\nEste arquivo contém os seus documentos, sem proteção: quem tiver acesso a ele " +
        "pode ler todos. Guarde-o em um lugar seguro.";

    private const string FailureText =
        "Não foi possível fazer o backup do banco de dados. Os seus dados não foram alterados.\n\nVerifique se há " +
        "espaço livre e se você tem permissão para gravar na pasta escolhida. Os detalhes estão em \"Ver logs da " +
        "aplicação\", \"Tray\".";

    private const string PagesReopenText =
        "\n\nAs páginas do InfoPhoenix que estavam abertas pararam de funcionar. Uma nova página será aberta ao " +
        "fechar esta mensagem.";

    private const string WebNotRestartedText =
        "\n\nO InfoPhoenix não pôde ser iniciado novamente. Use \"Abrir InfoPhoenix\" para tentar de novo.";

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "InfoPhoenix.Tests", Guid.NewGuid().ToString("N"));
    private readonly FakeDesktop _desktop = new();
    private readonly AppPaths _paths;
    private readonly Logger _logger;

    public TrayApplicationContextTests() {
        _paths = new AppPaths(_directory);
        _logger = LogFiles.CreateLogger(_paths.LogsDirectory);
    }

    public void Dispose() {
        _stub.Dispose();
        _logger.Dispose();

        if (Directory.Exists(_directory)) {
            Directory.Delete(_directory, recursive: true);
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
                          item => Assert.Equal("Fazer backup do banco de dados", item.Text),
                          item => Assert.Equal("Restaurar banco de dados", item.Text),
                          item => Assert.IsType<ToolStripSeparator>(item),
                          item => Assert.Equal("Fechar", item.Text));
    }

    [Fact]
    public void Open_WhenTheWebCannotStart_ThenTheExceptionIsInTheTrayLog() {
        // arrange
        using var context = CreateContext(Path.Combine(_directory, "missing", "web.exe"));

        // act
        MenuItems(context).Single(item => item.Text == "Abrir InfoPhoenix").PerformClick();

        // assert
        Assert.Contains("Win32Exception", ReadTrayLog(), StringComparison.Ordinal);
        Assert.Equal([("Não foi possível abrir o InfoPhoenix.", ToolTipIcon.Error)], _desktop.Balloons);
    }

    [Theory]
    [InlineData("Web", "web-")]
    [InlineData("Tray", "tray-")]
    public void ViewLog_WhenThereIsNoLogFile_ThenTheTrayLogRecordsItsPrefix(string item, string prefix) {
        // arrange: an empty logs folder, so no file can be opened by a real program, whatever the prefix
        var empty = new AppPaths(Path.Combine(_directory, "empty"));
        using var context = new TrayApplicationContext("web.exe", empty, _desktop, _logger);
        var logs = MenuItems(context).Single(menuItem => menuItem.Text == "Ver logs da aplicação");

        // act
        SubItems(logs).Single(subItem => subItem.Text == item).PerformClick();

        // assert
        Assert.Contains($"No log file with prefix {prefix} to open.", ReadTrayLog(), StringComparison.Ordinal);
        Assert.Equal([("Ainda não há arquivo de log.", ToolTipIcon.Info)], _desktop.Balloons);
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

    [Fact]
    public void ViewLog_ThenOpensTheNewestFileOfThePrefix() {
        // arrange
        using var context = CreateContext("web.exe");
        var logs = MenuItems(context).Single(menuItem => menuItem.Text == "Ver logs da aplicação");

        // act
        SubItems(logs).Single(subItem => subItem.Text == "Tray").PerformClick();
        _logger.Information("Written so that the file exists.");
        SubItems(logs).Single(subItem => subItem.Text == "Tray").PerformClick();

        // assert
        Assert.Equal(LogFiles.FindLatest(_paths.LogsDirectory, "tray-"), _desktop.Opened[^1]);
    }

    [Fact]
    public void BackUp_WhenThereIsNoDatabase_ThenSaysSoWithoutAskingForAFolder() {
        // arrange
        using var context = CreateContext("web.exe");

        // act
        Click(context, "Fazer backup do banco de dados");

        // assert
        Assert.Equal([("Ainda não há banco de dados para fazer backup.", MessageBoxIcon.Information)], _desktop.Messages);
        Assert.Empty(_desktop.FolderRequests);
        AssertIdle(context);
    }

    [Fact]
    public void BackUp_WhenTheDialogIsCancelled_ThenNothingChanges() {
        // arrange
        CreateDatabase();
        using var fake = new FakeWeb(NothingListens, FakeWeb.Wait);
        using var context = CreateContext(fake.ExecutablePath);
        var webProcess = StartWeb(context);
        var process = ProcessOf(webProcess);

        // act
        Click(context, "Fazer backup do banco de dados");

        // assert
        Assert.Same(process, ProcessOf(webProcess));
        Assert.True(webProcess.IsRunning);
        Assert.Equal(1, fake.Starts);
        Assert.Empty(_desktop.Messages);
        Assert.Empty(_desktop.Opened);
        Assert.Empty(Directory.GetFileSystemEntries(_paths.BackupsDirectory));
        AssertIdle(context);
    }

    [Fact]
    public void BackUp_ThenTheFolderIsAskedStartingInTheBackupsFolder() {
        // arrange
        CreateDatabase();
        using var context = CreateContext("web.exe");
        var existed = false;
        _desktop.ChooseFolderResult = folder => {
            existed = Directory.Exists(folder);

            return null;
        };

        // act
        Click(context, "Fazer backup do banco de dados");

        // assert
        Assert.Equal([("Escolha a pasta para o backup", _paths.BackupsDirectory)], _desktop.FolderRequests);
        Assert.True(existed);
    }

    [Fact]
    public void BackUp_WhenTheWebIsStopped_ThenSavesTheFileAndStartsNothing() {
        // arrange
        CreateDatabase();
        using var fake = new FakeWeb(NothingListens, FakeWeb.Wait);
        using var context = CreateContext(fake.ExecutablePath);
        _desktop.ChooseFolderResult = folder => folder;

        // act
        BackUp(context);

        // assert
        var path = Assert.Single(Directory.GetFiles(_paths.BackupsDirectory, "*.bkp"));
        Assert.Equal([(string.Format(CultureInfo.InvariantCulture, SuccessText, path), MessageBoxIcon.Information)],
                     _desktop.Messages);
        Assert.Equal(0, fake.Starts);
        Assert.Empty(_desktop.Opened);
        Assert.Equal([("Fazendo backup do banco de dados. Uma mensagem avisará quando terminar.", ToolTipIcon.Info)],
                     _desktop.Balloons);
        Assert.Contains($"Database backed up to {path}", ReadTrayLog(), StringComparison.Ordinal);
        AssertIdle(context);
    }

    // Nothing listens on port 1: the Web cannot be asked to stop, and the backup goes on.
    [Fact]
    public void BackUp_WhenTheWebIsRunning_ThenItRunsAgainAndThePageOpensAfterTheMessage() {
        // arrange
        CreateDatabase();
        using var fake = new FakeWeb(NothingListens, FakeWeb.Wait);
        using var context = CreateContext(fake.ExecutablePath);
        var webProcess = StartWeb(context);
        var openedBeforeTheMessage = -1;
        _desktop.ChooseFolderResult = folder => folder;
        _desktop.OnShowMessage = () => openedBeforeTheMessage = _desktop.Opened.Count;

        // act
        BackUp(context);

        // assert
        var path = Assert.Single(Directory.GetFiles(_paths.BackupsDirectory, "*.bkp"));
        Assert.Equal(string.Format(CultureInfo.InvariantCulture, SuccessText, path) + PagesReopenText,
                     Assert.Single(_desktop.Messages).Text);
        Assert.Equal(0, openedBeforeTheMessage);
        PumpUntil(() => _desktop.Opened.Count == 1); // the page opens after the menu is enabled again
        Assert.Equal(["http://127.0.0.1:1"], _desktop.Opened);
        Assert.True(webProcess.IsRunning);
        PumpUntil(() => fake.Starts == 2);
        Assert.Contains("[WRN] Could not ask the Web to stop; it was killed.", ReadTrayLog(), StringComparison.Ordinal);
    }

    [Fact]
    public void BackUp_WhenTheCopyFailsAndTheWebIsStopped_ThenSaysSoAndStartsNothing() {
        // arrange
        CreateDatabase();
        using var fake = new FakeWeb(NothingListens, FakeWeb.Wait);
        using var context = CreateContext(fake.ExecutablePath);
        _desktop.ChooseFolderResult = folder => Path.Combine(folder, "missing");

        // act
        BackUp(context);

        // assert
        Assert.Equal([(FailureText, MessageBoxIcon.Error)], _desktop.Messages);
        Assert.Equal(0, fake.Starts);
        Assert.Empty(_desktop.Opened);
        Assert.Contains("[ERR] Could not back up the database.", ReadTrayLog(), StringComparison.Ordinal);
        AssertIdle(context);
    }

    [Fact]
    public void BackUp_WhenTheCopyFailsAndTheWebIsRunning_ThenItRunsAgain() {
        // arrange
        CreateDatabase();
        using var fake = new FakeWeb(NothingListens, FakeWeb.Wait);
        using var context = CreateContext(fake.ExecutablePath);
        var webProcess = StartWeb(context);
        _desktop.ChooseFolderResult = folder => Path.Combine(folder, "missing");

        // act
        BackUp(context);

        // assert
        Assert.Equal([(FailureText + PagesReopenText, MessageBoxIcon.Error)], _desktop.Messages);
        PumpUntil(() => _desktop.Opened.Count == 1); // the page opens after the menu is enabled again
        Assert.Equal(["http://127.0.0.1:1"], _desktop.Opened);
        Assert.True(webProcess.IsRunning);
        PumpUntil(() => fake.Starts == 2);
        AssertIdle(context);
    }

    [Fact]
    public void BackUp_WhenTheWebCannotStartAgain_ThenKeepsTheFileAndSaysSo() {
        // arrange: the second start exits at once
        CreateDatabase();
        using var fake = new FakeWeb("if exist \"%~dp0second\" exit 1", "echo x>\"%~dp0second\"", NothingListens,
                                     FakeWeb.Wait);
        using var context = CreateContext(fake.ExecutablePath);
        StartWeb(context);
        _desktop.ChooseFolderResult = folder => folder;

        // act
        BackUp(context);

        // assert
        var path = Assert.Single(Directory.GetFiles(_paths.BackupsDirectory, "*.bkp"));
        Assert.Equal([(string.Format(CultureInfo.InvariantCulture, SuccessText, path) + WebNotRestartedText,
                       MessageBoxIcon.Information)],
                     _desktop.Messages);
        Assert.Empty(_desktop.Opened);
        Assert.Equal(2, fake.Starts);
        Assert.Contains("[ERR] Could not start the Web again after the backup.", ReadTrayLog(), StringComparison.Ordinal);
        AssertIdle(context);
    }

    [Fact]
    public void BackUp_WhenTheDialogFails_ThenSaysSoAndLeavesTheWebAlone() {
        // arrange
        CreateDatabase();
        using var fake = new FakeWeb(NothingListens, FakeWeb.Wait);
        using var context = CreateContext(fake.ExecutablePath);
        var webProcess = StartWeb(context);
        var process = ProcessOf(webProcess);
        _desktop.ChooseFolderResult = _ => throw new InvalidOperationException("No dialog.");

        // act
        Click(context, "Fazer backup do banco de dados");

        // assert
        Assert.Equal([(FailureText, MessageBoxIcon.Error)], _desktop.Messages);
        Assert.Same(process, ProcessOf(webProcess));
        Assert.Contains("No dialog.", ReadTrayLog(), StringComparison.Ordinal);
        AssertIdle(context);
    }

    [Fact]
    public void BackUp_WhileItRuns_ThenNothingElseCanBeDone() {
        // arrange
        CreateDatabase();
        using var fake = new FakeWeb(NothingListens, FakeWeb.Wait);
        using var context = CreateContext(fake.ExecutablePath);
        var webProcess = (WebProcess)Field("_webProcess").GetValue(context)!;
        var exited = false;
        context.ThreadExit += (_, _) => exited = true;
        var enabled = new List<bool>();

        void TryEverything() {
            enabled.Add(NotifyIconOf(context).ContextMenuStrip!.Enabled);
            Click(context, "Abrir InfoPhoenix");
            Click(context, "Fechar");
            DoubleClick(context);
        }

        _desktop.ChooseFolderResult = folder => {
            TryEverything();

            return folder;
        };
        _desktop.OnShowMessage = TryEverything;

        // act: the copy is still pending when the click returns
        Click(context, "Fazer backup do banco de dados");
        var textWhileCopying = NotifyIconOf(context).Text;
        TryEverything();
        PumpUntil(() => NotifyIconOf(context).ContextMenuStrip!.Enabled);

        // assert
        Assert.Equal([false, false, false], enabled);
        Assert.Equal("InfoPhoenix – fazendo backup", textWhileCopying);
        Assert.False(webProcess.IsRunning);
        Assert.Empty(_desktop.Opened);
        Assert.False(exited);
        Assert.True(NotifyIconOf(context).Visible);
    }

    [Fact]
    public void BackUp_WhileTheWebIsStarting_ThenOnlyTheNewPageOpens() {
        // arrange
        CreateDatabase();
        using var fake = new FakeWeb(SlowStart, NothingListens, FakeWeb.Wait);
        using var context = CreateContext(fake.ExecutablePath);
        _desktop.ChooseFolderResult = folder => folder;
        Click(context, "Abrir InfoPhoenix");

        // act
        BackUp(context);

        // assert
        PumpUntil(() => _desktop.Opened.Count == 1); // the page opens after the menu is enabled again
        Assert.Single(_desktop.Opened);
    }

    [Fact]
    public void BackUp_WhenCancelledAfterTheWebFinishedStarting_ThenItsPageOpens() {
        // arrange: the Web finishes starting while the dialog is open
        CreateDatabase();
        using var fake = new FakeWeb(SlowStart, NothingListens, FakeWeb.Wait);
        using var context = CreateContext(fake.ExecutablePath);
        _desktop.ChooseFolderResult = _ => {
            PumpUntil(() => _desktop.Opened.Count == 1);

            return null;
        };
        Click(context, "Abrir InfoPhoenix");

        // act
        Click(context, "Fazer backup do banco de dados");

        // assert
        Assert.Single(_desktop.Opened);
        Assert.Empty(_desktop.Messages);
    }

    // The test thread has no message loop: this runs what was posted to it, such as the code after an await.
    internal static void PumpUntil(Func<bool> condition) {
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

    // As the user does: NotifyIcon raises the event only from here.
    private static void DoubleClick(TrayApplicationContext context) {
        typeof(NotifyIcon).GetMethod("OnMouseDoubleClick", BindingFlags.Instance | BindingFlags.NonPublic)!
                          .Invoke(NotifyIconOf(context), [new MouseEventArgs(MouseButtons.Left, 2, 0, 0, 0)]);
    }

    private static void BackUp(TrayApplicationContext context) {
        Click(context, "Fazer backup do banco de dados");
        PumpUntil(() => NotifyIconOf(context).ContextMenuStrip!.Enabled);
    }

    // Not through "Abrir InfoPhoenix", so that only the backup opens pages.
    private static WebProcess StartWeb(TrayApplicationContext context) {
        var webProcess = (WebProcess)Field("_webProcess").GetValue(context)!;
        var start = webProcess.GetUrlAsync();
        PumpUntil(() => start.IsCompletedSuccessfully);

        return webProcess;
    }

    private static Process ProcessOf(WebProcess webProcess) {
        return (Process)typeof(WebProcess).GetField("_process", BindingFlags.Instance | BindingFlags.NonPublic)!
                                          .GetValue(webProcess)!;
    }

    private static void AssertIdle(TrayApplicationContext context) {
        Assert.True(NotifyIconOf(context).ContextMenuStrip!.Enabled);
        Assert.Equal("InfoPhoenix", NotifyIconOf(context).Text);
    }

    private void CreateDatabase() {
        Directory.CreateDirectory(_directory);

        using var connection = new SqliteConnection($"Data Source={_paths.DatabasePath};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "CREATE TABLE Items (Id INTEGER);";
        command.ExecuteNonQuery();
    }

    private TrayApplicationContext CreateContext(string webPath) {
        return new TrayApplicationContext(webPath, _paths, _desktop, _logger);
    }

    private string ReadTrayLog() {
        var path = LogFiles.FindLatest(_paths.LogsDirectory, "tray-");
        Assert.NotNull(path);

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);

        return reader.ReadToEnd();
    }
}

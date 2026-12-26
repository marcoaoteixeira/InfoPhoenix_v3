using System.Diagnostics;
using System.IO.Compression;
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

    // The names of the two lists come from the real Web, and the files from the copies in the database.
    [Fact]
    public void Restore_WithTheRealWeb_ThenTheRowsAndTheFilesAreBack() {
        // arrange
        var paths = new AppPaths(_dataDirectory);
        var chosen = Path.Combine(_dataDirectory, "chosen");
        var desktop = new FakeDesktop {
            ChooseFolderResult = _ => Directory.CreateDirectory(chosen).FullName,
            ConfirmResult = _ => true
        };
        desktop.ChooseFileResult = () => Assert.Single(Directory.GetFiles(chosen));
        using var context = new TrayApplicationContext(FindWebExecutable(), paths, desktop, Logger.None);
        Click(context, "Abrir InfoPhoenix");
        TrayApplicationContextTests.PumpUntil(() => desktop.Opened.Count == 1);

        var folder = Path.Combine(_dataDirectory, "docs", "atas");
        var blocked = Path.Combine(_dataDirectory, "blocked");
        File.WriteAllText(blocked, "a file where a folder should be");
        var date = new DateTime(2025, 3, 4, 5, 6, 7, DateTimeKind.Utc);
        AddCollection(paths, "Atas", folder, "ata.txt", "the minutes");
        AddCollection(paths, "Contratos", blocked, "contrato.txt", "the contract");
        AddCollection(paths, "Antigas", Path.Combine(_dataDirectory, "docs", "antigas"), "antiga.txt", text: null);
        Click(context, "Fazer backup do banco de dados");
        TrayApplicationContextTests.PumpUntil(() => desktop.Opened.Count == 2);
        Execute(paths.DatabasePath, """DELETE FROM "Collections";""");

        // act
        Click(context, "Restaurar banco de dados");
        TrayApplicationContextTests.PumpUntil(() => desktop.Opened.Count == 3);

        // assert
        var message = desktop.Messages[^1].Text;
        Assert.Contains("Restauração concluída.", message, StringComparison.Ordinal);
        Assert.Contains("na pasta destas coleções:\n• Contratos\n\n", message, StringComparison.Ordinal);
        Assert.Contains("não têm cópia no backup:\n• Antigas\n\n", message, StringComparison.Ordinal);
        Assert.Equal("Antigas,Atas,Contratos", Names(paths));
        Assert.Equal("the minutes", File.ReadAllText(Path.Combine(folder, "ata.txt")));
        Assert.Equal(date, File.GetLastWriteTimeUtc(Path.Combine(folder, "ata.txt")));
        Assert.False(File.Exists(paths.DatabasePath + ".previous"));
        AssertServes(desktop.Opened[2]);
    }

    [Theory]
    [InlineData("""CREATE TABLE "Documents" (Id TEXT);""", "o InfoPhoenix não funcionou com ele")]
    [InlineData("""INSERT INTO "__EFMigrationsHistory" VALUES ('99990101000000_Later', '99');""",
                "uma versão mais nova do InfoPhoenix")]
    public void Restore_WhenTheRealWebDoesNotAcceptTheBackup_ThenThePreviousDatabaseIsBack(string problem, string text) {
        // arrange
        var paths = new AppPaths(_dataDirectory);
        var backup = CreateOldBackup(problem);
        var desktop = new FakeDesktop { ChooseFileResult = () => backup, ConfirmResult = _ => true };
        using var context = new TrayApplicationContext(FindWebExecutable(), paths, desktop, Logger.None);
        Click(context, "Abrir InfoPhoenix");
        TrayApplicationContextTests.PumpUntil(() => desktop.Opened.Count == 1);
        AddCollection(paths, "Atual", Path.Combine(_dataDirectory, "docs"), "a.txt", text: null);

        // act
        Click(context, "Restaurar banco de dados");
        TrayApplicationContextTests.PumpUntil(() => desktop.Opened.Count == 2);

        // assert
        Assert.Contains(text, desktop.Messages[^1].Text, StringComparison.Ordinal);
        Assert.Equal("Atual", Names(paths));
        Assert.False(File.Exists(paths.DatabasePath + ".previous"));
        AssertServes(desktop.Opened[1]);
    }

    [Fact]
    public void Restore_WithABackupOfAnOlderVersion_ThenTheRealWebMigratesIt() {
        // arrange: a new computer
        var paths = new AppPaths(_dataDirectory);
        var backup = CreateOldBackup("");
        var desktop = new FakeDesktop { ChooseFileResult = () => backup, ConfirmResult = _ => true };
        using var context = new TrayApplicationContext(FindWebExecutable(), paths, desktop, Logger.None);

        // act
        Click(context, "Restaurar banco de dados");
        TrayApplicationContextTests.PumpUntil(() => desktop.Opened.Count == 1);

        // assert
        Assert.StartsWith("Restauração concluída.", Assert.Single(desktop.Messages).Text, StringComparison.Ordinal);
        Assert.Equal("Antiga", Names(paths));
        Assert.Equal(1L, Scalar(paths.DatabasePath, "SELECT COUNT(*) FROM sqlite_master WHERE name = 'RawDocuments'"));
        AssertServes(desktop.Opened[0]);
    }

    // A database as the first version left it, with one collection, and then whatever else the test asks for.
    private string CreateOldBackup(string then) {
        var path = Path.Combine(_dataDirectory, "old.bkp");
        Directory.CreateDirectory(_dataDirectory);
        Execute(path, $"""
            CREATE TABLE "Collections" ("Id" TEXT NOT NULL CONSTRAINT "PK_Collections" PRIMARY KEY, "Name" TEXT NOT NULL,
                "DirectoryPath" TEXT NOT NULL, "Position" INTEGER NOT NULL, "LastIndexedAt" TEXT NULL);
            INSERT INTO "Collections" VALUES ('{NewId()}', 'Antiga', '{Path.Combine(_dataDirectory, "docs")}', 0, NULL);
            CREATE TABLE "__EFMigrationsHistory" ("MigrationId" TEXT NOT NULL CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY,
                "ProductVersion" TEXT NOT NULL);
            INSERT INTO "__EFMigrationsHistory" VALUES ('20261222123547_InitialCreate', '11');
            {then}
            """);

        return path;
    }

    // With one document, and a copy of its text when there is one.
    private static void AddCollection(AppPaths paths, string name, string folder, string fileName, string? text) {
        const string Date = "2025-03-04 05:06:07+00:00";
        var collection = NewId();
        var document = NewId();
        var sql = $"""
            INSERT INTO "Collections" VALUES ('{collection}', '{name}', '{folder}', 0, NULL);
            INSERT INTO "Documents" ("Id", "CollectionId", "FileName", "FileNameKey", "FileModifiedAt")
            VALUES ('{document}', '{collection}', '{fileName}', '{fileName.ToUpperInvariant()}', '{Date}');
            """;

        if (text is not null) {
            using var content = new MemoryStream();

            using (var compressed = new GZipStream(content, CompressionMode.Compress, leaveOpen: true)) {
                compressed.Write(System.Text.Encoding.UTF8.GetBytes(text));
            }

            sql += $"""
                INSERT INTO "RawDocuments" ("DocumentId", "FileModifiedAt", "Content")
                VALUES ('{document}', '{Date}', X'{Convert.ToHexString(content.ToArray())}');
                """;
        }

        Execute(paths.DatabasePath, sql);
    }

    // As the Web writes it.
    private static string NewId() => Guid.NewGuid().ToString().ToUpperInvariant();

    private static string Names(AppPaths paths) {
        return (string)Scalar(paths.DatabasePath,
                              """SELECT group_concat("Name") FROM (SELECT "Name" FROM "Collections" ORDER BY "Name")""")!;
    }

    private static void Execute(string path, string sql) {
        Scalar(path, sql);
    }

    private static object? Scalar(string path, string sql) {
        using var connection = new SqliteConnection($"Data Source={path};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;

        return command.ExecuteScalar();
    }

    private static void Click(TrayApplicationContext context, string text) {
        var icon = (NotifyIcon)typeof(TrayApplicationContext)
                               .GetField("_notifyIcon", BindingFlags.Instance | BindingFlags.NonPublic)!
                               .GetValue(context)!;
        icon.ContextMenuStrip!.Items.Cast<ToolStripItem>().Single(item => item.Text == text).PerformClick();
    }

    private static void AssertServes(string url) {
        using var client = new HttpClient();
        var page = client.GetAsync(new Uri(url), TestContext.Current.CancellationToken);
        TrayApplicationContextTests.PumpUntil(() => page.IsCompleted);
        Assert.Equal(HttpStatusCode.OK, page.Result.StatusCode);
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

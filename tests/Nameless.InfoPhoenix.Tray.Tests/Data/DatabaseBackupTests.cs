using System.Globalization;
using Microsoft.Data.Sqlite;

namespace Nameless.InfoPhoenix.Tray.Data;

public sealed class DatabaseBackupTests : IDisposable {
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "InfoPhoenix.Tests", Guid.NewGuid().ToString("N"));

    private string DatabasePath => Path.Combine(_directory, "infophoenix.db");

    private string Folder => Path.Combine(_directory, "backups");

    public DatabaseBackupTests() {
        Directory.CreateDirectory(Folder);
    }

    public void Dispose() {
        Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public void Create_WhenRowsAreOnlyInTheWal_ThenTheCopyHasThemAll() {
        // arrange: the writer stays open, so nothing moves the rows out of the -wal
        using var writer = Open(DatabasePath);
        Execute(writer, "PRAGMA journal_mode = wal; PRAGMA wal_autocheckpoint = 0;");
        Execute(writer, "CREATE TABLE Items (Id INTEGER); PRAGMA wal_checkpoint(TRUNCATE);");
        Execute(writer, "INSERT INTO Items VALUES (1), (2), (3);");
        var alone = Path.Combine(_directory, "alone.db");
        File.Copy(DatabasePath, alone);
        using (var withoutWal = Open(alone)) {
            Assert.Equal(0L, Scalar(withoutWal, "SELECT COUNT(*) FROM Items"));
        }

        // act
        var path = DatabaseBackup.Create(DatabasePath, Folder);

        // assert: before opening the copy, which creates its -wal
        Assert.Equal([path], Directory.GetFileSystemEntries(Folder));
        using var copy = Open(path);
        Assert.Equal(3L, Scalar(copy, "SELECT COUNT(*) FROM Items"));
        Assert.Equal("wal", Scalar(copy, "PRAGMA journal_mode"));
    }

    [Fact]
    public void Create_ThenTheNameHasTheLocalDateAndTimeIn24Hours() {
        // arrange
        CreateDatabase("CREATE TABLE Items (Id INTEGER);");
        var before = DateTime.Now;
        before = before.AddTicks(-(before.Ticks % TimeSpan.TicksPerSecond));

        // act
        var path = DatabaseBackup.Create(DatabasePath, Folder);

        // assert
        var name = Path.GetFileName(path);
        Assert.Matches(@"^infophoenix_\d{8}_\d{6}\.bkp$", name);
        var time = DateTime.ParseExact(name[12..^4], "yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
        Assert.InRange(time, before, DateTime.Now);
    }

    // A Tray killed in the middle must not leave something that looks like a backup.
    [Fact]
    public async Task Create_ThenTheBkpOnlyAppearsWhenItIsComplete() {
        // arrange
        CreateDatabase("CREATE TABLE Items (Id INTEGER);");
        var created = new List<string?>();
        var renamed = new TaskCompletionSource<string?>();
        using var watcher = new FileSystemWatcher(Folder);
        watcher.Created += (_, e) => created.Add(e.Name);
        watcher.Renamed += (_, e) => renamed.TrySetResult(e.Name);
        watcher.EnableRaisingEvents = true;

        // act
        var path = DatabaseBackup.Create(DatabasePath, Folder);

        // assert: events arrive in order, so every creation is already in the list
        Assert.Equal(Path.GetFileName(path),
                     await renamed.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        Assert.DoesNotContain(created, name => name!.EndsWith(".bkp", StringComparison.Ordinal));
    }

    // Stands for a full disk: an error in the middle of the copy.
    [Fact]
    public void Create_WhenTheCopyFailsInTheMiddle_ThenNothingIsLeftInTheFolder() {
        // arrange: closing the writer puts the rows in the main file, where half way is then locked
        CreateDatabase("""
            PRAGMA journal_mode = wal;
            CREATE TABLE Items (Content BLOB);
            INSERT INTO Items VALUES (randomblob(1048576));
            """);
        using var stream = new FileStream(DatabasePath, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
        stream.Lock(stream.Length / 2, 4096);

        // act
        var exception = Record.Exception(() => DatabaseBackup.Create(DatabasePath, Folder));

        // assert
        Assert.IsType<SqliteException>(exception);
        Assert.Empty(Directory.GetFileSystemEntries(Folder));
    }

    [Fact]
    public void Create_WhenThereIsNoDatabase_ThenThrowsAndDoesNotCreateIt() {
        // act & assert
        Assert.Throws<SqliteException>(() => DatabaseBackup.Create(DatabasePath, Folder));
        Assert.False(File.Exists(DatabasePath));
        Assert.Empty(Directory.GetFileSystemEntries(Folder));
    }

    private void CreateDatabase(string sql) {
        using var connection = Open(DatabasePath);
        Execute(connection, sql);
    }

    // Not pooled: a pooled connection keeps the file open, and the folder could not be deleted.
    private static SqliteConnection Open(string path) {
        var connection = new SqliteConnection($"Data Source={path};Pooling=False");
        connection.Open();

        return connection;
    }

    private static void Execute(SqliteConnection connection, string sql) {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static object? Scalar(SqliteConnection connection, string sql) {
        using var command = connection.CreateCommand();
        command.CommandText = sql;

        return command.ExecuteScalar();
    }
}

using Microsoft.Data.Sqlite;

namespace Nameless.InfoPhoenix.Tray.Data;

public sealed class DatabaseRestoreTests : IDisposable {
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "InfoPhoenix.Tests", Guid.NewGuid().ToString("N"));

    private string DataDirectory => Path.Combine(_directory, "data");

    private string DatabasePath => Path.Combine(DataDirectory, "infophoenix.db");

    private string BackupPath => Path.Combine(_directory, "backups", "chosen.bkp");

    public DatabaseRestoreTests() {
        Directory.CreateDirectory(DataDirectory);
        Directory.CreateDirectory(Path.GetDirectoryName(BackupPath)!);
        CreateDatabase(BackupPath, "backup");
    }

    public void Dispose() {
        foreach (var file in Directory.GetFiles(_directory, "*", SearchOption.AllDirectories)) {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public void PrepareReplaceAndComplete_ThenTheDatabaseIsTheOneOfTheBackupWhichIsOnlyRead() {
        // arrange: a read-only backup, and the rows of the previous database only in a -wal, as a killed Web leaves them
        LeaveWalOfAKilledWriter("previous");
        File.SetAttributes(BackupPath, FileAttributes.ReadOnly);
        var bytes = File.ReadAllBytes(BackupPath);

        // act
        DatabaseRestore.Prepare(BackupPath, DatabasePath);
        var prepared = Directory.GetFiles(DataDirectory, "*.restore*");
        DatabaseBackup.Create(DatabasePath, Path.GetDirectoryName(BackupPath)!); // moves the -wal into the database
        DatabaseRestore.Replace(DatabasePath);
        var previous = Marker(DatabasePath + ".previous");
        DatabaseRestore.Complete(DatabasePath);

        // assert
        Assert.Equal([DatabasePath + ".restore"], prepared);
        Assert.Equal("previous", previous);
        Assert.Equal([DatabasePath], Directory.GetFiles(DataDirectory));
        Assert.Equal("backup", Marker(DatabasePath));
        Assert.Equal(bytes, File.ReadAllBytes(BackupPath));
        Assert.Equal(2, Directory.GetFiles(Path.GetDirectoryName(BackupPath)!).Length); // nothing beside the backup
    }

    // A Tray can be killed after any step, and the Web with it.
    [Theory]
    [InlineData(true, "prepared")]
    [InlineData(true, "half replaced")]
    [InlineData(true, "replaced")]
    [InlineData(true, "used")]
    [InlineData(true, "half undone")]
    [InlineData(false, "prepared")]
    [InlineData(false, "half replaced")]
    [InlineData(false, "replaced")]
    [InlineData(false, "used")]
    [InlineData(false, "half undone")]
    public void Undo_WhenTheRestoreStoppedInTheMiddle_ThenThePreviousStateIsBack(bool hasDatabase, string stoppedAt) {
        // arrange
        if (hasDatabase) {
            CreateDatabase(DatabasePath, "previous");
        }

        DatabaseRestore.Prepare(BackupPath, DatabasePath);

        if (stoppedAt == "half replaced") {
            // The copy is held open, so the second rename of Replace fails.
            using var held = new FileStream(DatabasePath + ".restore", FileMode.Open, FileAccess.Read, FileShare.None);
            Assert.ThrowsAny<IOException>(() => DatabaseRestore.Replace(DatabasePath));
        }
        else if (stoppedAt != "prepared") {
            DatabaseRestore.Replace(DatabasePath);
        }

        if (stoppedAt == "used") {
            LeaveWalOfAKilledWriter("new");
        }

        if (stoppedAt == "half undone" && !hasDatabase) {
            File.Delete(DatabasePath);
        }

        // act
        var undone = DatabaseRestore.Undo(DatabasePath);

        // assert
        Assert.Equal(stoppedAt != "prepared", undone);
        Assert.Equal(hasDatabase ? [DatabasePath] : [], Directory.GetFiles(DataDirectory));

        if (hasDatabase) {
            Assert.Equal("previous", Marker(DatabasePath));
        }
    }

    // Undo runs before every "Abrir", backup and restore.
    [Fact]
    public void Undo_WhenNoRestoreIsUnfinished_ThenOnlyTheCopyOfAPreparationIsDeleted() {
        // arrange
        LeaveWalOfAKilledWriter("previous");
        File.WriteAllText(DatabasePath + ".restore", "half a copy");
        File.SetAttributes(DatabasePath + ".restore", FileAttributes.ReadOnly);
        var before = Directory.GetFiles(DataDirectory).Where(file => !file.EndsWith(".restore", StringComparison.Ordinal))
                              .ToArray();

        // act
        var undone = DatabaseRestore.Undo(DatabasePath);

        // assert
        Assert.False(undone);
        Assert.Equal(before, Directory.GetFiles(DataDirectory));
        Assert.Contains(DatabasePath + "-wal", before);
        Assert.Equal("previous", Marker(DatabasePath));
    }

    [Theory]
    [InlineData("-wal")]
    [InlineData("-shm")]
    [InlineData("-journal")]
    public void Replace_WhenASideFileHasNoDatabase_ThenNothingIsRenamedOrDeleted(string suffix) {
        // arrange
        DatabaseRestore.Prepare(BackupPath, DatabasePath);
        File.WriteAllText(DatabasePath + suffix, "of a database renamed by hand");

        // act
        var exception = Assert.Throws<IOException>(() => DatabaseRestore.Replace(DatabasePath));
        var files = Directory.GetFiles(DataDirectory).Order();
        DatabaseRestore.Undo(DatabasePath);

        // assert
        Assert.Contains(DatabasePath + suffix, exception.Message, StringComparison.Ordinal);
        Assert.Equal(new[] { DatabasePath + suffix, DatabasePath + ".restore" }.Order(), files);
        Assert.Equal([DatabasePath + suffix], Directory.GetFiles(DataDirectory));
        Assert.Equal("of a database renamed by hand", File.ReadAllText(DatabasePath + suffix));
    }

    [Theory]
    [InlineData("text")]
    [InlineData("empty")]
    [InlineData("cut in half")]
    [InlineData("zeroed page")]
    [InlineData("another database")]
    [InlineData("another program")]
    public void Prepare_WhenTheFileIsNotUsable_ThenThrowsAndLeavesNoCopy(string kind) {
        // arrange
        switch (kind) {
            case "text":
                File.WriteAllText(BackupPath, "not a database, only some text that is longer than the header of one");

                break;
            case "empty":
                File.WriteAllBytes(BackupPath, []);

                break;
            case "cut in half":
                using (var stream = File.OpenWrite(BackupPath)) {
                    stream.SetLength(stream.Length / 2);
                }

                break;
            case "zeroed page":
                using (var stream = File.OpenWrite(BackupPath)) {
                    stream.Position = stream.Length / 4096 / 2 * 4096;
                    stream.Write(new byte[4096]);
                }

                break;
            case "another database":
                File.Delete(BackupPath);
                Execute(BackupPath, "CREATE TABLE Items (Id INTEGER);");

                break;
            default:
                Execute(BackupPath, """UPDATE "__EFMigrationsHistory" SET "MigrationId" = '1_Other';""");

                break;
        }

        CreateDatabase(DatabasePath, "previous");

        // act & assert
        Assert.Throws<InvalidDataException>(() => DatabaseRestore.Prepare(BackupPath, DatabasePath));
        Assert.Equal([DatabasePath], Directory.GetFiles(DataDirectory));
        Assert.Equal("previous", Marker(DatabasePath));
    }

    [Fact]
    public void Prepare_OnANewComputer_ThenCreatesTheDataFolder() {
        // arrange
        Directory.Delete(DataDirectory);

        // act
        DatabaseRestore.Prepare(BackupPath, DatabasePath);

        // assert
        Assert.Equal("backup", Marker(DatabasePath + ".restore"));
    }

    // With rows enough for several pages, so that a part of the file can be damaged.
    private static void CreateDatabase(string path, string marker) {
        Execute(path, $"""
            PRAGMA journal_mode = wal;
            CREATE TABLE "__EFMigrationsHistory" ("MigrationId" TEXT, "ProductVersion" TEXT);
            INSERT INTO "__EFMigrationsHistory" VALUES ('20261222123547_InitialCreate', '11');
            CREATE TABLE Marker (Value TEXT);
            INSERT INTO Marker VALUES ('{marker}');
            CREATE TABLE Items (Content BLOB);
            WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 100)
            INSERT INTO Items SELECT randomblob(2000) FROM n;
            """);
    }

    // The database and its -wal as they are while the writer is open: closing it would delete the -wal.
    private void LeaveWalOfAKilledWriter(string marker) {
        var source = Path.Combine(_directory, "writer.db");
        File.Delete(source);

        using (var writer = Open(source)) {
            using var command = writer.CreateCommand();
            command.CommandText = $"""
                PRAGMA journal_mode = wal; PRAGMA wal_autocheckpoint = 0;
                CREATE TABLE Marker (Value TEXT); PRAGMA wal_checkpoint(TRUNCATE);
                INSERT INTO Marker VALUES ('{marker}');
                """;
            command.ExecuteNonQuery();
            File.Copy(source, DatabasePath, overwrite: true);
            File.Copy(source + "-wal", DatabasePath + "-wal", overwrite: true);
        }

        Assert.True(new FileInfo(DatabasePath + "-wal").Length > 0);
    }

    // Of a copy, so that reading changes nothing in the folder under test.
    private string Marker(string path) {
        var copy = Path.Combine(_directory, "read.db");

        foreach (var suffix in new[] { "", "-wal" }) {
            File.Delete(copy + suffix);

            if (File.Exists(path + suffix)) {
                File.Copy(path + suffix, copy + suffix);
            }
        }

        File.SetAttributes(copy, FileAttributes.Normal);

        using var connection = Open(copy);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Value FROM Marker";

        return (string)command.ExecuteScalar()!;
    }

    private static SqliteConnection Open(string path) {
        var connection = new SqliteConnection($"Data Source={path};Pooling=False");
        connection.Open();

        return connection;
    }

    private static void Execute(string path, string sql) {
        using var connection = Open(path);
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}

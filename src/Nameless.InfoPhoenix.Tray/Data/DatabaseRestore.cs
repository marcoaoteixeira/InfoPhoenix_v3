using Microsoft.Data.Sqlite;
using Serilog;

namespace Nameless.InfoPhoenix.Tray.Data;

/// <summary>
///     The files of a restore of the database of the Web. No UI and no Web: the caller decides when.
/// </summary>
/// <remarks>
///     The previous database stays beside the new one, as <c>.previous</c>, until <see cref="Complete" />. While that
///     file exists the restore did not finish, and the Web must not start before <see cref="Undo" />.
/// </remarks>
internal static class DatabaseRestore {
    // The files that SQLite keeps beside a database. They belong to the database they are beside, and to no other.
    private static readonly string[] SideFiles = ["-wal", "-shm", "-journal"];

    /// <summary>
    ///     Copies the backup beside the database and checks the copy; the backup is only read. It throws
    ///     <see cref="InvalidDataException" /> when the file is not a usable database of InfoPhoenix, and leaves no
    ///     copy when it throws.
    /// </summary>
    public static void Prepare(string backupPath, string databasePath) {
        var copy = databasePath + ".restore";
        Directory.CreateDirectory(Path.GetDirectoryName(databasePath)!);
        DeleteDatabase(copy);

        try {
            File.Copy(backupPath, copy);
            // A read-only copy would keep its -wal and -shm after the check, and could not be written by the Web.
            File.SetAttributes(copy, FileAttributes.Normal);
            Check(copy);
        }
        catch {
            DeleteDatabase(copy);

            throw;
        }
    }

    /// <summary>
    ///     Puts the prepared copy in the place of the database.
    /// </summary>
    public static void Replace(string databasePath) {
        // Never applied to the new database, and never deleted: they can hold data of one that was renamed by hand.
        var left = SideFiles.Select(suffix => databasePath + suffix).Where(File.Exists).ToArray();

        if (left.Length > 0) {
            throw new IOException($"The database cannot be replaced while these files exist: {string.Join(", ", left)}");
        }

        var previous = databasePath + ".previous";

        if (File.Exists(databasePath)) {
            File.Move(databasePath, previous);
        }
        else {
            // Empty: there was no database, and Undo leaves none.
            File.Create(previous).Dispose();
        }

        File.Move(databasePath + ".restore", databasePath);
    }

    /// <summary>
    ///     Keeps the new database: the previous one is deleted.
    /// </summary>
    public static void Complete(string databasePath) {
        Delete(databasePath + ".previous");
    }

    /// <summary>
    ///     Puts the previous database back when a restore did not finish, and returns whether it did. It only renames
    ///     and deletes, so it needs no disk space. It also deletes a copy that <see cref="Prepare" /> left.
    /// </summary>
    public static bool Undo(string databasePath, ILogger? logger = null) {
        try {
            DeleteDatabase(databasePath + ".restore");
        }
        // Held by another program: it stands in the way of nothing, and the next Prepare deletes it first.
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) {
            logger?.Warning(exception, "Could not delete the prepared copy {Path}.", databasePath + ".restore");
        }

        var previous = databasePath + ".previous";

        if (!File.Exists(previous)) {
            return false;
        }

        // Before the rename, or those of the new database would be applied to the previous one.
        foreach (var suffix in SideFiles) {
            Delete(databasePath + suffix);
        }

        if (new FileInfo(previous).Length == 0) {
            Delete(databasePath);
            Delete(previous);
        }
        else {
            File.Move(previous, databasePath, overwrite: true);
        }

        return true;
    }

    private static void Check(string path) {
        var connectionString = new SqliteConnectionStringBuilder {
            DataSource = path, Mode = SqliteOpenMode.ReadWrite, Pooling = false
        };

        try {
            using var connection = new SqliteConnection(connectionString.ConnectionString);
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA quick_check(1)";

            if (command.ExecuteScalar() is not "ok") {
                throw new InvalidDataException("The database is damaged.");
            }

            command.CommandText = """SELECT COUNT(*) FROM "__EFMigrationsHistory" WHERE "MigrationId" LIKE '%InitialCreate'""";

            if (command.ExecuteScalar() is not > 0L) {
                throw new InvalidDataException("The database is not of InfoPhoenix.");
            }
        }
        catch (SqliteException exception) {
            throw new InvalidDataException("The file is not a usable database of InfoPhoenix.", exception);
        }
    }

    private static void DeleteDatabase(string path) {
        Delete(path);

        foreach (var suffix in SideFiles) {
            Delete(path + suffix);
        }
    }

    // Also a read-only file, which a Tray killed in the middle of a copy can leave.
    private static void Delete(string path) {
        if (File.Exists(path)) {
            File.SetAttributes(path, FileAttributes.Normal);
            File.Delete(path);
        }
    }
}

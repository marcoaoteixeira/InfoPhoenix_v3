using System.Globalization;
using Microsoft.Data.Sqlite;

namespace Nameless.InfoPhoenix.Tray.Data;

/// <summary>
///     Backup of the SQLite database of the Web. No UI and no Web: the caller decides when.
/// </summary>
internal static class DatabaseBackup {
    /// <summary>
    ///     Copies the database, the <c>-wal</c> included, to <c>infophoenix_&lt;yyyyMMdd_HHmmss&gt;.bkp</c> in
    ///     <paramref name="folder"/> and returns its full path. On failure it throws and leaves no file.
    /// </summary>
    public static string Create(string databasePath, string folder) {
        var path = Path.Combine(folder,
                                string.Create(CultureInfo.InvariantCulture, $"infophoenix_{DateTime.Now:yyyyMMdd_HHmmss}.bkp"));
        // Renamed only when complete, so a Tray killed in the middle leaves nothing that looks like a backup.
        var temporary = path + ".tmp";

        try {
            // Both closed before the rename. ReadWrite: never creates a missing database.
            using (var source = Open(databasePath, SqliteOpenMode.ReadWrite))
            using (var target = Open(temporary, SqliteOpenMode.ReadWriteCreate)) {
                source.BackupDatabase(target);
            }

            File.Move(temporary, path);
        }
        catch {
            // File.Delete throws when the folder is gone, and would hide the real error.
            if (File.Exists(temporary)) {
                File.Delete(temporary);
            }

            throw;
        }

        return path;
    }

    private static SqliteConnection Open(string path, SqliteOpenMode mode) {
        // Not pooled: a pooled connection keeps the file open, and the rename would fail.
        var connectionString = new SqliteConnectionStringBuilder { DataSource = path, Mode = mode, Pooling = false };
        var connection = new SqliteConnection(connectionString.ConnectionString);
        connection.Open();

        return connection;
    }
}

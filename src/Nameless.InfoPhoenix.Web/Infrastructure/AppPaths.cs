namespace Nameless.InfoPhoenix.Web.Infrastructure;

/// <summary>
///     Well-known locations of user data. Everything lives under <c>%LOCALAPPDATA%\InfoPhoenix\</c>
///     unless overridden by the <c>InfoPhoenix:DataDirectory</c> configuration key (used by tests), which also
///     moves the logs inside that directory.
/// </summary>
public sealed class AppPaths {
    public const string DataDirectoryKey = "InfoPhoenix:DataDirectory";

    public AppPaths(IConfiguration configuration) {
        var configured = configuration[DataDirectoryKey];

        if (string.IsNullOrWhiteSpace(configured)) {
            var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "InfoPhoenix");

            DataDirectory = Path.Combine(root, "data");
            // Contract with the tray App, which opens the Web logs from there.
            LogsDirectory = Path.Combine(root, "logs");
        }
        else {
            DataDirectory = Path.GetFullPath(configured);
            LogsDirectory = Path.Combine(DataDirectory, "logs");
        }
    }

    /// <summary>
    ///     Directory for the database, search index and other user data.
    /// </summary>
    public string DataDirectory { get; }

    /// <summary>
    ///     Directory for the log files.
    /// </summary>
    public string LogsDirectory { get; }

    /// <summary>
    ///     Directory of the search index.
    /// </summary>
    public string IndexDirectory => Path.Combine(DataDirectory, "index");

    /// <summary>
    ///     SQLite database file.
    /// </summary>
    public string DatabasePath => Path.Combine(DataDirectory, "infophoenix.db");
}

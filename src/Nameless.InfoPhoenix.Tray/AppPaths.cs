namespace Nameless.InfoPhoenix.Tray;

/// <summary>
///     Locations of the user data as the Tray sees them: under <c>%LOCALAPPDATA%\InfoPhoenix\</c>, or all inside
///     <paramref name="dataDirectory"/> when one is configured. Same rule as the Web, which must agree with it.
/// </summary>
internal sealed class AppPaths(string? dataDirectory) {
    private readonly string? _dataDirectory =
        string.IsNullOrWhiteSpace(dataDirectory) ? null : Path.GetFullPath(dataDirectory);

    /// <summary>
    ///     SQLite database file of the Web.
    /// </summary>
    public string DatabasePath => Path.Combine(_dataDirectory ?? Path.Combine(UserRoot, "data"), "infophoenix.db");

    /// <summary>
    ///     Logs folder; the Web writes there too.
    /// </summary>
    public string LogsDirectory => Path.Combine(_dataDirectory ?? UserRoot, "logs");

    /// <summary>
    ///     Folder suggested for the database backups.
    /// </summary>
    public string BackupsDirectory => Path.Combine(_dataDirectory ?? UserRoot, "backups");

    private static string UserRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "InfoPhoenix");
}

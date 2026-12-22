namespace Nameless.InfoPhoenix.Web.Infrastructure;

/// <summary>
///     Well-known locations of user data. Everything lives under <c>%LOCALAPPDATA%\InfoPhoenix\</c>
///     unless overridden by the <c>InfoPhoenix:DataDirectory</c> configuration key (used by tests).
/// </summary>
public sealed class AppPaths {
    public const string DataDirectoryKey = "InfoPhoenix:DataDirectory";

    public AppPaths(IConfiguration configuration) {
        var configured = configuration[DataDirectoryKey];

        DataDirectory = string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "InfoPhoenix", "data")
            : Path.GetFullPath(configured);
    }

    /// <summary>
    ///     Directory for the database, search index and other user data.
    /// </summary>
    public string DataDirectory { get; }

    /// <summary>
    ///     SQLite database file.
    /// </summary>
    public string DatabasePath => Path.Combine(DataDirectory, "infophoenix.db");
}

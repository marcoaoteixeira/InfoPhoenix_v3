using System.Text.Json;
using Nameless.InfoPhoenix.Web.Infrastructure;

namespace Nameless.InfoPhoenix.Web.Theming;

/// <summary>
///     Persists <see cref="UiPreferences" /> as JSON in the data directory. Stored server-side (not in the
///     browser) because the Web listens on a random port, so browser storage would be lost on every restart.
/// </summary>
/// <remarks>
///     Preferences are non-critical: read and write failures are logged and defaults are used.
/// </remarks>
public sealed partial class UiPreferencesStore(AppPaths paths, ILogger<UiPreferencesStore> logger) {
    public const string FileName = "ui-preferences.json";

    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private string FilePath => Path.Combine(paths.DataDirectory, FileName);

    /// <summary>
    ///     Reads the stored preferences, or defaults when there are none or they cannot be read.
    /// </summary>
    public UiPreferences Read() {
        if (!File.Exists(FilePath)) {
            return new UiPreferences();
        }

        try {
            using var stream = File.OpenRead(FilePath);

            return JsonSerializer.Deserialize<UiPreferences>(stream, SerializerOptions) ?? new UiPreferences();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) {
            LogReadFailure(logger, FilePath, ex);

            return new UiPreferences();
        }
    }

    /// <summary>
    ///     Reads the stored preferences, applies <paramref name="update" /> and saves the result.
    /// </summary>
    public void Update(Action<UiPreferences> update) {
        ArgumentNullException.ThrowIfNull(update);

        var preferences = Read();

        update(preferences);

        Save(preferences);
    }

    private void Save(UiPreferences preferences) {
        try {
            Directory.CreateDirectory(paths.DataDirectory);

            // Write to a temporary file first so a crash never leaves a half-written file behind.
            var tempPath = FilePath + ".tmp";

            using (var stream = File.Create(tempPath)) {
                JsonSerializer.Serialize(stream, preferences, SerializerOptions);
            }

            File.Move(tempPath, FilePath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            LogWriteFailure(logger, FilePath, ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not read UI preferences from '{Path}'. Using defaults.")]
    private static partial void LogReadFailure(ILogger logger, string path, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not save UI preferences to '{Path}'.")]
    private static partial void LogWriteFailure(ILogger logger, string path, Exception exception);
}

using System.Text.Json;
using Nameless.InfoPhoenix.Web.Infrastructure;

namespace Nameless.InfoPhoenix.Web.Theming;

/// <summary>
///     Persists <see cref="UiPreferences" /> as JSON in the data directory. Stored server-side (not in the
///     browser) because the Web listens on a random port, so browser storage would be lost on every restart.
/// </summary>
/// <remarks>
///     The file is tiny and local, so access is synchronous: components can apply the stored theme
///     before their first render. The in-memory copy is the single source of truth for every browser tab;
///     <see cref="Update" /> changes it under a lock so concurrent changes to different fields never overwrite
///     each other. Preferences are non-critical: I/O failures are logged and defaults are used.
/// </remarks>
public sealed partial class UiPreferencesStore(AppPaths paths, ILogger<UiPreferencesStore> logger) {
    public const string FileName = "ui-preferences.json";

    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private readonly Lock _lock = new();
    private UiPreferences? _current;

    private string FilePath => Path.Combine(paths.DataDirectory, FileName);

    /// <summary>
    ///     Gets the current preferences.
    /// </summary>
    public UiPreferences Get() {
        lock (_lock) {
            return _current ??= Load();
        }
    }

    /// <summary>
    ///     Applies <paramref name="change" /> to the current preferences and saves the result.
    /// </summary>
    /// <returns>The updated preferences.</returns>
    public UiPreferences Update(Func<UiPreferences, UiPreferences> change) {
        ArgumentNullException.ThrowIfNull(change);

        lock (_lock) {
            var updated = change(_current ??= Load());

            Save(updated);

            return _current = updated;
        }
    }

    private UiPreferences Load() {
        try {
            if (!File.Exists(FilePath)) {
                return new UiPreferences();
            }

            using var stream = File.OpenRead(FilePath);

            return JsonSerializer.Deserialize<UiPreferences>(stream, SerializerOptions) ?? new UiPreferences();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) {
            LogReadFailure(logger, FilePath, ex);

            return new UiPreferences();
        }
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
            // Keep the in-memory value: the choice still applies until the app restarts.
            LogWriteFailure(logger, FilePath, ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not read UI preferences from '{Path}'. Using defaults.")]
    private static partial void LogReadFailure(ILogger logger, string path, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not save UI preferences to '{Path}'.")]
    private static partial void LogWriteFailure(ILogger logger, string path, Exception exception);
}

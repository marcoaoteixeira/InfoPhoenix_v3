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
            return _current ?? TryLoad() ?? new UiPreferences();
        }
    }

    /// <summary>
    ///     Applies <paramref name="change" /> to the current preferences and saves the result.
    ///     When the stored file cannot be read right now (e.g. locked by another process), the change applies to
    ///     defaults for this call only and is not saved, so it never overwrites the stored preferences.
    /// </summary>
    /// <returns>The updated preferences.</returns>
    public UiPreferences Update(Func<UiPreferences, UiPreferences> change) {
        ArgumentNullException.ThrowIfNull(change);

        lock (_lock) {
            var current = _current ?? TryLoad();

            if (current is null) {
                return change(new UiPreferences());
            }

            var updated = change(current);

            Save(updated);

            return _current = updated;
        }
    }

    /// <summary>
    ///     Loads and caches the stored preferences. Returns <see langword="null" /> (nothing cached) when the file
    ///     exists but cannot be read right now, so the next call retries. A missing or corrupt file yields defaults.
    /// </summary>
    private UiPreferences? TryLoad() {
        try {
            if (!File.Exists(FilePath)) {
                return _current = new UiPreferences();
            }

            using var stream = File.OpenRead(FilePath);

            return _current = JsonSerializer.Deserialize<UiPreferences>(stream, SerializerOptions) ?? new UiPreferences();
        }
        catch (JsonException ex) {
            // Corrupt content will not fix itself: use defaults; the next update rewrites the file.
            LogReadFailure(logger, FilePath, ex);

            return _current = new UiPreferences();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            // Possibly transient (antivirus, sync client): do not cache, retry on the next call.
            LogReadFailure(logger, FilePath, ex);

            return null;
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

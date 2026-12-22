using System.Text.Json;
using Nameless.InfoPhoenix.Web.Infrastructure;

namespace Nameless.InfoPhoenix.Web.Theming;

/// <summary>
///     Persists <see cref="UiPreferences" /> as JSON in the data directory. Stored server-side (not in the
///     browser) because the Web listens on a random port, so browser storage would be lost on every restart.
///     Preferences are non-critical: I/O failures are logged and the defaults are used.
/// </summary>
public sealed partial class UiPreferencesStore(AppPaths paths, ILogger<UiPreferencesStore> logger) : IDisposable {
    public const string FileName = "ui-preferences.json";

    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private readonly SemaphoreSlim _gate = new(initialCount: 1, maxCount: 1);

    private string FilePath => Path.Combine(paths.DataDirectory, FileName);

    public async Task<UiPreferences> GetAsync(CancellationToken cancellationToken = default) {
        await _gate.WaitAsync(cancellationToken);

        try {
            if (!File.Exists(FilePath)) {
                return new UiPreferences();
            }

            await using var stream = File.OpenRead(FilePath);

            return await JsonSerializer.DeserializeAsync<UiPreferences>(stream, SerializerOptions, cancellationToken)
                   ?? new UiPreferences();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) {
            LogReadFailure(logger, FilePath, ex);

            return new UiPreferences();
        }
        finally {
            _gate.Release();
        }
    }

    public async Task SaveAsync(UiPreferences preferences, CancellationToken cancellationToken = default) {
        await _gate.WaitAsync(cancellationToken);

        try {
            Directory.CreateDirectory(paths.DataDirectory);

            // Write to a temporary file first so a crash never leaves a half-written file behind.
            var tempPath = FilePath + ".tmp";

            await using (var stream = File.Create(tempPath)) {
                await JsonSerializer.SerializeAsync(stream, preferences, SerializerOptions, cancellationToken);
            }

            File.Move(tempPath, FilePath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            LogWriteFailure(logger, FilePath, ex);
        }
        finally {
            _gate.Release();
        }
    }

    public void Dispose() {
        _gate.Dispose();
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not read UI preferences from '{Path}'. Using defaults.")]
    private static partial void LogReadFailure(ILogger logger, string path, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not save UI preferences to '{Path}'.")]
    private static partial void LogWriteFailure(ILogger logger, string path, Exception exception);
}

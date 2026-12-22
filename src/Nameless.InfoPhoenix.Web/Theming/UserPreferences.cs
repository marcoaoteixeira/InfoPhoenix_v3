using Microsoft.JSInterop;

namespace Nameless.InfoPhoenix.Web.Theming;

/// <summary>
///     UI preferences (theme and dark mode) stored in the browser's <c>localStorage</c>.
///     Must only be used after the first interactive render (JS interop is unavailable before).
///     Preferences are non-critical: storage failures are logged and otherwise ignored.
/// </summary>
public sealed partial class UserPreferences(IJSRuntime js, ILogger<UserPreferences> logger) {
    private const string ThemeKey = "infophoenix.theme";
    private const string DarkModeKey = "infophoenix.darkMode";

    /// <summary>
    ///     Gets the stored theme key, or <see langword="null" /> when not set or unavailable.
    /// </summary>
    public Task<string?> GetThemeKeyAsync() {
        return GetItemAsync(ThemeKey);
    }

    public Task SetThemeKeyAsync(string key) {
        return SetItemAsync(ThemeKey, key);
    }

    /// <summary>
    ///     Gets the stored dark mode flag, or <see langword="null" /> when the user never chose one.
    /// </summary>
    public async Task<bool?> GetDarkModeAsync() {
        var value = await GetItemAsync(DarkModeKey);

        return bool.TryParse(value, out var isDarkMode) ? isDarkMode : null;
    }

    public Task SetDarkModeAsync(bool isDarkMode) {
        return SetItemAsync(DarkModeKey, isDarkMode ? "true" : "false");
    }

    private async Task<string?> GetItemAsync(string key) {
        try {
            return await js.InvokeAsync<string?>("localStorage.getItem", key);
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or TaskCanceledException) {
            LogStorageFailure(logger, key, ex);

            return null;
        }
    }

    private async Task SetItemAsync(string key, string value) {
        try {
            await js.InvokeVoidAsync("localStorage.setItem", key, value);
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or TaskCanceledException) {
            LogStorageFailure(logger, key, ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not access user preference '{Key}' in browser storage.")]
    private static partial void LogStorageFailure(ILogger logger, string key, Exception exception);
}

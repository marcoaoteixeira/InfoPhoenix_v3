namespace Nameless.InfoPhoenix.Web.Theming;

/// <summary>
///     User interface preferences.
/// </summary>
public sealed class UiPreferences {
    /// <summary>
    ///     Selected theme key; <see langword="null" /> means the default theme.
    /// </summary>
    public string? ThemeKey { get; set; }

    /// <summary>
    ///     Dark mode choice; <see langword="null" /> means "follow the operating system".
    /// </summary>
    public bool? IsDarkMode { get; set; }
}

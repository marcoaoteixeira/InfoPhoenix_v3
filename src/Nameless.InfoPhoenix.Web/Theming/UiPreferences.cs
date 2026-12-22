namespace Nameless.InfoPhoenix.Web.Theming;

/// <summary>
///     User interface preferences.
/// </summary>
/// <param name="ThemeKey">Selected theme key; <see langword="null" /> means the default theme.</param>
/// <param name="IsDarkMode">Dark mode choice; <see langword="null" /> means "follow the operating system".</param>
public sealed record UiPreferences(string? ThemeKey = null, bool? IsDarkMode = null);

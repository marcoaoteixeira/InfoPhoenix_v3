namespace Nameless.InfoPhoenix.Web.Theming;

/// <summary>
///     User interface preferences.
/// </summary>
public sealed class UiPreferences {
    /// <summary>
    ///     Highest number of latest searches that can be kept.
    /// </summary>
    public const int LatestSearchesLimit = 50;

    /// <summary>
    ///     Smallest zoom of the document sheet, as a percentage.
    /// </summary>
    public const int MinZoom = 50;

    /// <summary>
    ///     Largest zoom of the document sheet, as a percentage.
    /// </summary>
    public const int MaxZoom = 150;

    /// <summary>
    ///     Difference between two neighbouring zoom values.
    /// </summary>
    public const int ZoomStep = 10;

    /// <summary>
    ///     Zoom of the document sheet until the user changes it, as a percentage.
    /// </summary>
    public const int DefaultZoom = 100;

    /// <summary>
    ///     Selected theme key; <see langword="null" /> means the default theme.
    /// </summary>
    public string? ThemeKey { get; set; }

    /// <summary>
    ///     Dark mode choice; <see langword="null" /> means "follow the operating system".
    /// </summary>
    public bool? IsDarkMode { get; set; }

    /// <summary>
    ///     Whether the search results are grouped by collection instead of shown as one list.
    /// </summary>
    public bool GroupResults { get; set; }

    /// <summary>
    ///     Whether the user collapsed the side menu, which then shows only icons.
    /// </summary>
    public bool IsMenuCollapsed { get; set; }

    /// <summary>
    ///     Zoom of the document sheet, as a percentage.
    /// </summary>
    public int Zoom { get; set; } = DefaultZoom;

    /// <summary>
    ///     How many latest searches are kept; 0 keeps none.
    /// </summary>
    public int MaxLatestSearches { get; set; } = 10;

    /// <summary>
    ///     Latest searches that had results, newest first.
    /// </summary>
    public IReadOnlyList<string> LatestSearches { get; set; } = [];

    /// <summary>
    ///     Puts <paramref name="text" />, trimmed, first in <see cref="LatestSearches" />, without repetition (case is
    ///     ignored), and keeps at most <see cref="MaxLatestSearches" />.
    /// </summary>
    public void AddLatestSearch(string text) {
        var trimmed = text.Trim();

        var others = LatestSearches.Where(search => !string.Equals(search, trimmed, StringComparison.OrdinalIgnoreCase));

        LatestSearches = [.. others.Prepend(trimmed).Take(MaxLatestSearches)];
    }

    /// <summary>
    ///     Sets <see cref="MaxLatestSearches" /> and keeps only the newest searches.
    /// </summary>
    public void SetMaxLatestSearches(int max) {
        MaxLatestSearches = max;
        LatestSearches = [.. LatestSearches.Take(max)];
    }
}

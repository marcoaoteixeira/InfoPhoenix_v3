using MudBlazor;

namespace Nameless.InfoPhoenix.Web.Theming;

/// <summary>
///     The available UI themes. Palettes come from Sanzo Wada's
///     "A Dictionary of Color Combinations" (https://www.dictionaryofcolorcombinations.com/).
/// </summary>
public static class ThemeCatalog {
    private static readonly string[] FontFamily = ["DM Sans", "Segoe UI", "Helvetica", "Arial", "sans-serif"];

    // Shared dark-mode neutrals, derived from Slate Color (#34454c).
    private const string DarkBackground = "#1b2427";
    private const string DarkSurface = "#243034";
    private const string DarkDrawer = "#202b2f";
    private const string DarkText = "#eceae4";
    private const string DarkTextSecondary = "#b4bcbf";

    /// <summary>
    ///     Combination #243 – Raw Sienna, Ivory Buff, Olive Green, Slate Color. The default theme.
    /// </summary>
    public static AppTheme RawSienna { get; } = new(
        Key: "raw-sienna",
        DisplayName: "Raw Sienna",
        Swatch: "#bb7125",
        Theme: Create(
            light: new PaletteLight {
                Primary = "#9c5b18", // Raw Sienna (#bb7125) darkened for text contrast
                PrimaryContrastText = "#ffffff",
                Secondary = "#6b7140", // Olive Green
                SecondaryContrastText = "#ffffff",
                Tertiary = "#34454c", // Slate Color
                TertiaryContrastText = "#ffffff",
                AppbarBackground = "#34454c",
                AppbarText = "#ebd3a2", // Ivory Buff
                Background = "#fbf7ef",
                Surface = "#ffffff",
                DrawerBackground = "#f3e6cb", // Ivory Buff, lightened
                DrawerText = "#34454c",
                DrawerIcon = "#9c5b18",
                TextPrimary = "#2a373c",
                TextSecondary = "#5a666b"
            },
            dark: new PaletteDark {
                Primary = "#e0a35f", // Raw Sienna, lightened
                PrimaryContrastText = "#1b2427",
                Secondary = "#b3b87e", // Olive Green, lightened
                SecondaryContrastText = "#1b2427",
                Tertiary = "#ebd3a2", // Ivory Buff
                TertiaryContrastText = "#1b2427",
                AppbarBackground = "#34454c",
                AppbarText = "#ebd3a2",
                Background = DarkBackground,
                Surface = DarkSurface,
                DrawerBackground = DarkDrawer,
                DrawerText = DarkText,
                DrawerIcon = "#e0a35f",
                TextPrimary = DarkText,
                TextSecondary = DarkTextSecondary
            })
    );

    /// <summary>
    ///     Combination #263 – Burnt Sienna, Pinkish Cinnamon, Turquoise Green, Slate Color.
    /// </summary>
    public static AppTheme BurntSienna { get; } = new(
        Key: "burnt-sienna",
        DisplayName: "Burnt Sienna",
        Swatch: "#ae5224",
        Theme: Create(
            light: new PaletteLight {
                Primary = "#ae5224", // Burnt Sienna
                PrimaryContrastText = "#ffffff",
                Secondary = "#34454c", // Slate Color
                SecondaryContrastText = "#ffffff",
                Tertiary = "#3d7a64", // Turquoise Green (#b5decc), darkened for contrast
                TertiaryContrastText = "#ffffff",
                AppbarBackground = "#34454c",
                AppbarText = "#eeb480", // Pinkish Cinnamon
                Background = "#fdf7f1",
                Surface = "#ffffff",
                DrawerBackground = "#e4f2ec", // Turquoise Green, lightened
                DrawerText = "#34454c",
                DrawerIcon = "#ae5224",
                TextPrimary = "#2a373c",
                TextSecondary = "#5a666b"
            },
            dark: new PaletteDark {
                Primary = "#eeb480", // Pinkish Cinnamon
                PrimaryContrastText = "#1b2427",
                Secondary = "#b5decc", // Turquoise Green
                SecondaryContrastText = "#1b2427",
                Tertiary = "#d9895c", // Burnt Sienna, lightened
                TertiaryContrastText = "#1b2427",
                AppbarBackground = "#34454c",
                AppbarText = "#eeb480",
                Background = DarkBackground,
                Surface = DarkSurface,
                DrawerBackground = DarkDrawer,
                DrawerText = DarkText,
                DrawerIcon = "#eeb480",
                TextPrimary = DarkText,
                TextSecondary = DarkTextSecondary
            })
    );

    /// <summary>
    ///     Combination #281 – Pale Lemon Yellow, Benzol Green, Cobalt Green, Antwarp Blue.
    /// </summary>
    public static AppTheme AntwarpBlue { get; } = new(
        Key: "antwarp-blue",
        DisplayName: "Antwarp Blue",
        Swatch: "#007190",
        Theme: Create(
            light: new PaletteLight {
                Primary = "#007190", // Antwarp Blue
                PrimaryContrastText = "#ffffff",
                Secondary = "#007a72", // Benzol Green (#00978d), darkened for contrast
                SecondaryContrastText = "#ffffff",
                Tertiary = "#2f7a4b", // Cobalt Green (#96d1aa), darkened for contrast
                TertiaryContrastText = "#ffffff",
                AppbarBackground = "#007190",
                AppbarText = "#ffefae", // Pale Lemon Yellow
                Background = "#fffcf0",
                Surface = "#ffffff",
                DrawerBackground = "#fff5cf", // Pale Lemon Yellow, lightened
                DrawerText = "#0d3b47",
                DrawerIcon = "#007190",
                TextPrimary = "#0d2f38",
                TextSecondary = "#4a6168"
            },
            dark: new PaletteDark {
                Primary = "#96d1aa", // Cobalt Green
                PrimaryContrastText = "#0f2a33",
                Secondary = "#ffefae", // Pale Lemon Yellow
                SecondaryContrastText = "#0f2a33",
                Tertiary = "#3fc2b8", // Benzol Green, lightened
                TertiaryContrastText = "#0f2a33",
                AppbarBackground = "#005a73", // Antwarp Blue, darkened
                AppbarText = "#ffefae",
                Background = "#0f2a33",
                Surface = "#163a45",
                DrawerBackground = "#12323c",
                DrawerText = "#e8f1ee",
                DrawerIcon = "#96d1aa",
                TextPrimary = "#e8f1ee",
                TextSecondary = "#a9c2c5"
            })
    );

    /// <summary>
    ///     Theme used when the user has not chosen one (or the stored key is unknown).
    /// </summary>
    public static AppTheme Default => RawSienna;

    /// <summary>
    ///     All themes, in picker order.
    /// </summary>
    public static IReadOnlyList<AppTheme> All { get; } = [RawSienna, BurntSienna, AntwarpBlue];

    /// <summary>
    ///     Gets the theme with the given key, or <see cref="Default" /> when not found.
    /// </summary>
    public static AppTheme GetOrDefault(string? key) {
        return All.FirstOrDefault(theme => string.Equals(theme.Key, key, StringComparison.Ordinal)) ?? Default;
    }

    private static MudTheme Create(PaletteLight light, PaletteDark dark) {
        return new MudTheme {
            PaletteLight = light,
            PaletteDark = dark,
            Typography = new Typography {
                Default = new DefaultTypography { FontFamily = FontFamily }
            }
        };
    }
}

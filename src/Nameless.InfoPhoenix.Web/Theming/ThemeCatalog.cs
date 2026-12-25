using MudBlazor;

namespace Nameless.InfoPhoenix.Web.Theming;

/// <summary>
///     The available UI themes. The first three palettes come from Sanzo Wada's
///     "A Dictionary of Color Combinations" (https://www.dictionaryofcolorcombinations.com/).
/// </summary>
public static class ThemeCatalog {
    private static readonly string[] FontFamily = ["DM Sans", "Segoe UI", "Helvetica", "Arial", "sans-serif"];

    // Shared dark-mode neutrals, derived from Slate Color (#34454c).
    private const string DarkBackground = "#1b2427";
    private const string DarkSurface = "#243034";
    private const string DarkText = "#eceae4";
    private const string DarkTextSecondary = "#b4bcbf";

    // Before the themes: static members are initialized in order.
    // Sizes are the px of the design in rem (16 px). Typo is only the look: HtmlTag gives the heading level.
    private static readonly Typography Typography = new() {
        Default = new DefaultTypography { FontFamily = FontFamily, FontSize = ".9375rem", LineHeight = "1.5", LetterSpacing = "0" },
        H3 = Font<H3Typography>("2rem", "1.2", "600", "-.01em"),
        H4 = Font<H4Typography>("1.75rem", "1.25", "600", "-.01em"),
        H5 = Font<H5Typography>("1.25rem", "1.3", "600"),
        H6 = Font<H6Typography>("1.0625rem", "1.3", "600"),
        Subtitle1 = Font<Subtitle1Typography>("1rem"),
        Subtitle2 = Font<Subtitle2Typography>(".875rem", weight: "600"),
        Body1 = Font<Body1Typography>(".9375rem"),
        Body2 = Font<Body2Typography>(".875rem"),
        Button = Font<ButtonTypography>(".9375rem", "1.75", "600"),
        Caption = Font<CaptionTypography>(".8125rem")
    };

    /// <summary>
    ///     Combination #243 – Raw Sienna, Ivory Buff, Olive Green, Slate Color. The default theme.
    /// </summary>
    public static AppTheme RawSienna { get; } = new(
        Key: "raw-sienna",
        Swatch: "#bb7125",
        Theme: Create(
            light: new PaletteLight {
                Primary = "#9c5b18", // Raw Sienna (#bb7125) darkened for text contrast
                PrimaryContrastText = "#ffffff",
                AppbarBackground = "#34454c",
                AppbarText = "#ebd3a2", // Ivory Buff
                Background = "#fbf7ef",
                Surface = "#ffffff",
                TextPrimary = "#2a373c",
                TextSecondary = "#5a666b",
                PrimaryDarken = "#7d4913",
                PrimaryLighten = "#f8efe2",
                LinesDefault = "#dee0e1",
                LinesInputs = "#879093"
            },
            dark: new PaletteDark {
                Primary = "#e0a35f", // Raw Sienna, lightened
                PrimaryContrastText = "#1b2427",
                AppbarBackground = "#34454c",
                AppbarText = "#ebd3a2",
                Background = DarkBackground,
                Surface = DarkSurface,
                TextPrimary = DarkText,
                TextSecondary = DarkTextSecondary,
                PrimaryDarken = "#e9bf8f",
                PrimaryLighten = "#42382b",
                LinesDefault = "#414c50",
                LinesInputs = "#7d878a"
            })
    );

    /// <summary>
    ///     Combination #263 – Burnt Sienna, Pinkish Cinnamon, Turquoise Green, Slate Color.
    /// </summary>
    public static AppTheme BurntSienna { get; } = new(
        Key: "burnt-sienna",
        Swatch: "#ae5224",
        Theme: Create(
            light: new PaletteLight {
                Primary = "#ae5224", // Burnt Sienna
                PrimaryContrastText = "#ffffff",
                AppbarBackground = "#34454c",
                AppbarText = "#eeb480", // Pinkish Cinnamon
                Background = "#fdf7f1",
                Surface = "#ffffff",
                TextPrimary = "#2a373c",
                TextSecondary = "#5a666b",
                PrimaryDarken = "#8b421d",
                PrimaryLighten = "#fbefe8",
                LinesDefault = "#dee0e1",
                LinesInputs = "#879093"
            },
            dark: new PaletteDark {
                Primary = "#eeb480", // Pinkish Cinnamon
                PrimaryContrastText = "#1b2427",
                AppbarBackground = "#34454c",
                AppbarText = "#eeb480",
                Background = DarkBackground,
                Surface = DarkSurface,
                TextPrimary = DarkText,
                TextSecondary = DarkTextSecondary,
                PrimaryDarken = "#f3cba6",
                PrimaryLighten = "#46382e",
                LinesDefault = "#414c50",
                LinesInputs = "#7d878a"
            })
    );

    /// <summary>
    ///     Combination #281 – Pale Lemon Yellow, Benzol Green, Cobalt Green, Antwarp Blue.
    /// </summary>
    public static AppTheme AntwarpBlue { get; } = new(
        Key: "antwarp-blue",
        Swatch: "#007190",
        Theme: Create(
            light: new PaletteLight {
                Primary = "#007190", // Antwarp Blue
                PrimaryContrastText = "#ffffff",
                AppbarBackground = "#007190",
                AppbarText = "#ffefae", // Pale Lemon Yellow
                Background = "#fffcf0",
                Surface = "#ffffff",
                TextPrimary = "#0d2f38",
                TextSecondary = "#4a6168",
                PrimaryDarken = "#005a73",
                PrimaryLighten = "#e3f1f5",
                LinesDefault = "#dbdfe1",
                LinesInputs = "#7d8d92"
            },
            dark: new PaletteDark {
                Primary = "#96d1aa", // Cobalt Green
                PrimaryContrastText = "#0f2a33",
                AppbarBackground = "#005a73", // Antwarp Blue, darkened
                AppbarText = "#ffefae",
                Background = "#0f2a33",
                Surface = "#163a45",
                TextPrimary = "#e8f1ee",
                TextSecondary = "#a9c2c5",
                PrimaryDarken = "#b6dfc4",
                PrimaryLighten = "#254d50",
                LinesDefault = "#33555f",
                LinesInputs = "#718e94"
            })
    );

    /// <summary>
    ///     Quiet Sage – Fog (#f1f3ef), Sage Mist (#d5dbd2), Eucalyptus (#929f91), Forest Slate (#414c43).
    /// </summary>
    public static AppTheme QuietSage { get; } = new(
        Key: "quiet-sage",
        Swatch: "#929f91",
        Theme: Create(
            light: new PaletteLight {
                Primary = "#5a6b59", // Eucalyptus, darkened
                PrimaryContrastText = "#ffffff",
                AppbarBackground = "#414c43", // Forest Slate
                AppbarText = "#f1f3ef", // Fog
                Background = "#f1f3ef", // Fog
                Surface = "#ffffff",
                TextPrimary = "#2b332d", // Forest Slate, darkened
                TextSecondary = "#566157", // Forest Slate, lightened
                PrimaryDarken = "#485647",
                PrimaryLighten = "#e6ece4",
                LinesDefault = "#dddfdd",
                LinesInputs = "#828a83"
            },
            dark: new PaletteDark {
                Primary = "#a5b5a3", // Eucalyptus, lightened
                PrimaryContrastText = "#1a201b",
                AppbarBackground = "#414c43", // Forest Slate
                AppbarText = "#f1f3ef", // Fog
                Background = "#1a201b", // Forest Slate, darkened
                Surface = "#242c26", // Forest Slate, darkened
                TextPrimary = "#f1f3ef", // Fog
                TextSecondary = "#b3bcb1", // Sage Mist, darkened
                PrimaryDarken = "#c0cbbf",
                PrimaryLighten = "#354037",
                LinesDefault = "#414942",
                LinesInputs = "#7d857c"
            })
    );

    /// <summary>
    ///     Warm Concrete – Linen (#f5f2ed), Pebble (#ded9d1), Taupe (#a69e93), Charcoal (#514b45).
    /// </summary>
    public static AppTheme WarmConcrete { get; } = new(
        Key: "warm-concrete",
        Swatch: "#a69e93",
        Theme: Create(
            light: new PaletteLight {
                Primary = "#716456", // Taupe, darkened
                PrimaryContrastText = "#ffffff",
                AppbarBackground = "#514b45", // Charcoal
                AppbarText = "#f5f2ed", // Linen
                Background = "#f5f2ed", // Linen
                Surface = "#ffffff",
                TextPrimary = "#35302b", // Charcoal, darkened
                TextSecondary = "#655e56", // Charcoal, lightened
                PrimaryDarken = "#5a5045",
                PrimaryLighten = "#f0ebe4",
                LinesDefault = "#e0dfdd",
                LinesInputs = "#8d8882"
            },
            dark: new PaletteDark {
                Primary = "#bdb09f", // Taupe, lightened
                PrimaryContrastText = "#211e1b",
                AppbarBackground = "#514b45", // Charcoal
                AppbarText = "#f5f2ed", // Linen
                Background = "#211e1b", // Charcoal, darkened
                Surface = "#2d2925", // Charcoal, darkened
                TextPrimary = "#f5f2ed", // Linen
                TextSecondary = "#beb7ad", // Pebble, darkened
                PrimaryDarken = "#d1c8bc",
                PrimaryLighten = "#433c34",
                LinesDefault = "#4a4540",
                LinesInputs = "#878179"
            })
    );

    /// <summary>
    ///     Theme used when the user has not chosen one (or the stored key is unknown).
    /// </summary>
    public static AppTheme Default => RawSienna;

    /// <summary>
    ///     All themes, in picker order.
    /// </summary>
    public static IReadOnlyList<AppTheme> All { get; } = [RawSienna, BurntSienna, AntwarpBlue, QuietSage, WarmConcrete];

    /// <summary>
    ///     Gets the theme with the given key, or <see cref="Default" /> when not found.
    /// </summary>
    public static AppTheme GetOrDefault(string? key) {
        return All.FirstOrDefault(theme => string.Equals(theme.Key, key, StringComparison.Ordinal)) ?? Default;
    }

    private static MudTheme Create(PaletteLight light, PaletteDark dark) {
        SetSharedRoles(light, highlight: "#ffe2ad", highlightText: "#1f2a2e", error: "#b3261e", errorText: "#ffffff");
        SetSharedRoles(dark, highlight: "#6d4713", highlightText: "#fff3df", error: "#ff9c93", errorText: "#1b1b1b");

        return new MudTheme { PaletteLight = light, PaletteDark = dark, Typography = Typography };
    }

    // Sets the roles that are the same in every theme, or that repeat another role. The highlight of the words found
    // goes in Tertiary, which the application does not use otherwise (see the aliases in app.css).
    private static void SetSharedRoles(Palette palette, string highlight, string highlightText, string error, string errorText) {
        palette.Secondary = palette.TextSecondary; // Color.Secondary is the secondary text
        palette.SecondaryContrastText = palette.Surface;
        palette.Tertiary = highlight;
        palette.TertiaryContrastText = highlightText;
        palette.Error = error;
        palette.ErrorContrastText = errorText;
        palette.DrawerBackground = palette.Surface;
        palette.DrawerText = palette.TextPrimary;
        palette.DrawerIcon = palette.Primary;
        palette.Divider = palette.LinesDefault;
        palette.TableLines = palette.LinesDefault;
    }

    private static T Font<T>(string size, string lineHeight = "1.5", string weight = "400", string letterSpacing = "0")
        where T : BaseTypography, new() {
        return new T {
            FontSize = size, LineHeight = lineHeight, FontWeight = weight, LetterSpacing = letterSpacing, TextTransform = "none"
        };
    }
}

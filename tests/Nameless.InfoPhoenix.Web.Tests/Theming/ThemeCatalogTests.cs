using MudBlazor;
using MudBlazor.Utilities;

namespace Nameless.InfoPhoenix.Web.Theming;

public class ThemeCatalogTests {
    // WCAG 2.1 AA minimum contrast ratio for normal text.
    private const double MinimumContrast = 4.5;

    // WCAG 2.1 AA minimum contrast ratio for borders and outlines (1.4.11).
    private const double MinimumNonTextContrast = 3;

    public static TheoryData<string> ThemeKeys => [.. ThemeCatalog.All.Select(theme => theme.Key)];

    [Fact]
    public void WhenListingThemes_ThenKeysAreInPickerOrder() {
        // arrange & act
        var keys = ThemeCatalog.All.Select(theme => theme.Key).ToArray();

        // assert
        Assert.Equal(["raw-sienna", "burnt-sienna", "antwarp-blue", "quiet-sage", "warm-concrete"], keys);
    }

    [Fact]
    public void WhenGettingDefault_ThenItIsRawSienna() {
        // arrange & act
        var theme = ThemeCatalog.Default;

        // assert
        Assert.Equal("raw-sienna", theme.Key);
    }

    [Fact]
    public void WhenGettingDefault_ThenItIsPartOfTheCatalog() {
        // arrange & act
        var theme = ThemeCatalog.Default;

        // assert
        Assert.Contains(theme, ThemeCatalog.All);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("unknown-theme")]
    public void WhenGettingUnknownKey_ThenReturnsDefault(string? key) {
        // arrange & act
        var theme = ThemeCatalog.GetOrDefault(key);

        // assert
        Assert.Same(ThemeCatalog.Default, theme);
    }

    [Theory]
    [MemberData(nameof(ThemeKeys))]
    public void WhenGettingKnownKey_ThenReturnsThatTheme(string key) {
        // arrange & act
        var theme = ThemeCatalog.GetOrDefault(key);

        // assert
        Assert.Equal(key, theme.Key);
    }

    [Theory]
    [MemberData(nameof(ThemeKeys))]
    public void WhenUsingLightPalette_ThenTextMeetsContrastMinimum(string key) {
        // arrange
        var palette = ThemeCatalog.GetOrDefault(key).Theme.PaletteLight;

        // act & assert
        AssertReadable(palette);
    }

    [Theory]
    [MemberData(nameof(ThemeKeys))]
    public void WhenUsingDarkPalette_ThenTextMeetsContrastMinimum(string key) {
        // arrange
        var palette = ThemeCatalog.GetOrDefault(key).Theme.PaletteDark;

        // act & assert
        AssertReadable(palette);
    }

    [Theory]
    [MemberData(nameof(ThemeKeys))]
    public void WhenUsingATheme_ThenRolesThatAreTheSameInEveryThemeAreSet(string key) {
        // arrange
        var theme = ThemeCatalog.GetOrDefault(key).Theme;

        // act & assert
        AssertSharedRoles(theme.PaletteLight, "#ffe2ad", "#1f2a2e", "#b3261e", "#ffffff");
        AssertSharedRoles(theme.PaletteDark, "#6d4713", "#fff3df", "#ff9c93", "#1b1b1b");
    }

    [Theory]
    [MemberData(nameof(ThemeKeys))]
    public void WhenUsingATheme_ThenTypographyFollowsTheDesign(string key) {
        // arrange & act
        var typography = ThemeCatalog.GetOrDefault(key).Theme.Typography;

        // assert
        Assert.Equal("DM Sans", typography.Default.FontFamily![0]);
        Assert.Equal(".9375rem", typography.Default.FontSize);
        AssertFont(typography.H4, "1.75rem", "600");
        AssertFont(typography.H6, "1.0625rem", "600");
        AssertFont(typography.Subtitle1, "1rem", "400");
        AssertFont(typography.Body1, ".9375rem", "400");
        AssertFont(typography.Body2, ".875rem", "400");
        AssertFont(typography.Caption, ".8125rem", "400");
        AssertFont(typography.Button, ".9375rem", "600");
        Assert.Equal("none", typography.Button.TextTransform);
    }

    private static void AssertFont(BaseTypography typography, string size, string weight) {
        Assert.Equal(size, typography.FontSize);
        Assert.Equal(weight, typography.FontWeight);
    }

    private static void AssertSharedRoles(Palette palette, string highlight, string highlightText, string error, string errorText) {
        Assert.Equal(new MudColor(highlight), palette.Tertiary);
        Assert.Equal(new MudColor(highlightText), palette.TertiaryContrastText);
        Assert.Equal(new MudColor(error), palette.Error);
        Assert.Equal(new MudColor(errorText), palette.ErrorContrastText);
        Assert.Equal(palette.Surface, palette.DrawerBackground);
        Assert.Equal(palette.TextSecondary, palette.Secondary);
    }

    private static void AssertReadable(Palette palette) {
        AssertContrast(palette.TextPrimary, palette.Background, "TextPrimary on Background");
        AssertContrast(palette.TextPrimary, palette.Surface, "TextPrimary on Surface");
        AssertContrast(palette.TextSecondary, palette.Background, "TextSecondary on Background");
        AssertContrast(palette.DrawerText, palette.DrawerBackground, "DrawerText on DrawerBackground");
        AssertContrast(palette.AppbarText, palette.AppbarBackground, "AppbarText on AppbarBackground");
        AssertContrast(palette.PrimaryContrastText, palette.Primary, "PrimaryContrastText on Primary");
        AssertContrast(palette.SecondaryContrastText, palette.Secondary, "SecondaryContrastText on Secondary");
        AssertContrast(palette.TertiaryContrastText, palette.Tertiary, "TertiaryContrastText on Tertiary");
        AssertContrast(palette.Primary, palette.Background, "Primary on Background");
        AssertContrast(palette.TextSecondary, palette.Surface, "TextSecondary on Surface");
        AssertContrast(palette.Primary, palette.Surface, "Primary on Surface");

        // PrimaryLighten is the soft accent, the background of the selected item.
        var softAccent = new MudColor(palette.PrimaryLighten);
        AssertContrast(palette.Primary, softAccent, "Primary on PrimaryLighten");
        AssertContrast(palette.TextPrimary, softAccent, "TextPrimary on PrimaryLighten");
        AssertContrast(palette.TextSecondary, softAccent, "TextSecondary on PrimaryLighten");
        AssertContrast(palette.PrimaryContrastText, new MudColor(palette.PrimaryDarken), "PrimaryContrastText on PrimaryDarken");

        AssertContrast(palette.Error, palette.Surface, "Error on Surface");
        AssertContrast(palette.Error, palette.Background, "Error on Background");
        AssertContrast(palette.ErrorContrastText, palette.Error, "ErrorContrastText on Error");

        AssertContrast(palette.LinesInputs, palette.Surface, "LinesInputs on Surface", MinimumNonTextContrast);
        AssertContrast(palette.LinesInputs, palette.Background, "LinesInputs on Background", MinimumNonTextContrast);
        // Tertiary is the highlight: the outline of the current match is drawn on it.
        AssertContrast(palette.Primary, palette.Tertiary, "Primary on Tertiary", MinimumNonTextContrast);
    }

    private static void AssertContrast(MudColor foreground, MudColor background, string pair, double minimum = MinimumContrast) {
        var ratio = ContrastRatio(foreground, background);

        Assert.True(ratio >= minimum, $"{pair}: contrast {ratio:F2} is below {minimum}.");
    }

    private static double ContrastRatio(MudColor a, MudColor b) {
        var la = RelativeLuminance(a);
        var lb = RelativeLuminance(b);

        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static double RelativeLuminance(MudColor color) {
        return (0.2126 * Channel(color.R)) + (0.7152 * Channel(color.G)) + (0.0722 * Channel(color.B));

        static double Channel(byte value) {
            var c = value / 255d;

            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
    }
}

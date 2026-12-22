using MudBlazor;
using MudBlazor.Utilities;

namespace Nameless.InfoPhoenix.Web.Theming;

public class ThemeCatalogTests {
    // WCAG 2.1 AA minimum contrast ratio for normal text.
    private const double MinimumContrast = 4.5;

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
    }

    private static void AssertContrast(MudColor foreground, MudColor background, string pair) {
        var ratio = ContrastRatio(foreground, background);

        Assert.True(ratio >= MinimumContrast, $"{pair}: contrast {ratio:F2} is below {MinimumContrast}.");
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

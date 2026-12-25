using System.Text.RegularExpressions;
using System.Xml.Linq;
using Nameless.InfoPhoenix.Web.Collections;
using Nameless.InfoPhoenix.Web.Indexing;
using Nameless.InfoPhoenix.Web.Theming;

namespace Nameless.InfoPhoenix.Web.Resources;

public partial class StringsTests {
    private static readonly string WebProjectDirectory = Path.Combine(FindRepositoryRoot(), "src", "Nameless.InfoPhoenix.Web");

    [Fact]
    public void WhenReadingResources_ThenKeysAreUniqueAndValuesNotEmpty() {
        // arrange & act
        var entries = ReadResources();

        // assert
        var duplicates = entries.GroupBy(entry => entry.Key).Where(group => group.Count() > 1).Select(group => group.Key).ToArray();
        var empty = entries.Where(entry => string.IsNullOrWhiteSpace(entry.Value)).Select(entry => entry.Key).ToArray();

        Assert.True(duplicates.Length == 0, $"Duplicate keys: {string.Join(", ", duplicates)}");
        Assert.True(empty.Length == 0, $"Empty values: {string.Join(", ", empty)}");
    }

    [Fact]
    public void WhenRenderingVersionCaption_ThenFormatPlaceholderExists() {
        // arrange & act
        var value = ReadResources().Single(entry => entry.Key == "Settings_Version").Value;

        // assert
        Assert.Contains("{0}", value, StringComparison.Ordinal);
    }

    [Fact]
    public void WhenUsingLiteralKeysInRazor_ThenEachKeyExistsInResources() {
        // arrange
        var defined = ReadResources().Select(entry => entry.Key).ToHashSet(StringComparer.Ordinal);
        var used = Directory.EnumerateFiles(WebProjectDirectory, "*.razor", SearchOption.AllDirectories)
                            .Where(path => !IsBuildOutput(path))
                            .SelectMany(path => LiteralKeyRegex().Matches(File.ReadAllText(path)).Select(match => match.Groups[1].Value))
                            .Distinct(StringComparer.Ordinal);

        // act
        var missing = used.Where(key => !defined.Contains(key)).ToArray();

        // assert
        Assert.True(missing.Length == 0, $"Keys used in Razor but missing from Strings.resx: {string.Join(", ", missing)}");
    }

    [Fact]
    public void WhenListingThemes_ThenEachHasATranslatedName() {
        // arrange
        var defined = ReadResources().Select(entry => entry.Key).ToHashSet(StringComparer.Ordinal);

        // act
        var missing = ThemeCatalog.All.Select(theme => $"Theme_{theme.Key}").Where(key => !defined.Contains(key)).ToArray();

        // assert
        Assert.True(missing.Length == 0, $"Theme keys missing from Strings.resx: {string.Join(", ", missing)}");
    }

    [Fact]
    public void WhenListingCollectionErrors_ThenEachHasATranslatedMessage() {
        // arrange
        var defined = ReadResources().Select(entry => entry.Key).ToHashSet(StringComparer.Ordinal);

        // act
        var missing = Enum.GetValues<CollectionError>().Select(error => $"Collections_Error_{error}").Where(key => !defined.Contains(key)).ToArray();

        // assert
        Assert.True(missing.Length == 0, $"Collection error keys missing from Strings.resx: {string.Join(", ", missing)}");
    }

    [Fact]
    public void WhenListingIndexingErrors_ThenEachHasATranslatedMessage() {
        // arrange
        var defined = ReadResources().Select(entry => entry.Key).ToHashSet(StringComparer.Ordinal);

        // act
        var missing = Enum.GetValues<IndexingError>().Select(error => $"Collections_Index_Error_{error}").Where(key => !defined.Contains(key)).ToArray();

        // assert
        Assert.True(missing.Length == 0, $"Indexing error keys missing from Strings.resx: {string.Join(", ", missing)}");
    }

    [GeneratedRegex(@"\bL\[""([^""]+)""")]
    private static partial Regex LiteralKeyRegex();

    private static bool IsBuildOutput(string path) {
        var separators = new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar };

        return path.Split(separators).Any(part => part is "obj" or "bin");
    }

    private static List<KeyValuePair<string, string>> ReadResources() {
        var document = XDocument.Load(Path.Combine(WebProjectDirectory, "Resources", "Strings.resx"));

        return [.. document.Root!.Elements("data").Select(data => KeyValuePair.Create(
            (string)data.Attribute("name")!,
            (string?)data.Element("value") ?? string.Empty))];
    }

    private static string FindRepositoryRoot() {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "InfoPhoenix_v3.slnx"))) {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("InfoPhoenix_v3.slnx not found above the test output directory.");
    }
}

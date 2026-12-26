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

    [Fact]
    public void WhenListingRecreationErrors_ThenEachHasATranslatedMessage() {
        // arrange
        var defined = ReadResources().Select(entry => entry.Key).ToHashSet(StringComparer.Ordinal);

        // act
        var missing = Enum.GetValues<RecreationError>().Select(error => $"Collections_Recreate_Error_{error}").Where(key => !defined.Contains(key)).ToArray();

        // assert
        Assert.True(missing.Length == 0, $"Recreation error keys missing from Strings.resx: {string.Join(", ", missing)}");
    }

    [Theory]
    [InlineData("Search_Advanced", "Pesquisa avançada")]
    [InlineData("Search_Expression", "Expressão exata")]
    [InlineData("Search_ExpressionHelp", "Palavras juntas e nesta ordem. Ex.: casa de praia")]
    [InlineData("Search_Part", "Contém parte da palavra")]
    [InlineData("Search_PartHelp", "Encontra a parte em qualquer lugar da palavra. Ex.: contrat encontra subcontratado")]
    [InlineData("Search_Exclude", "Deixar de fora")]
    [InlineData("Search_ExcludeHelp", "Documentos com qualquer um destes termos não aparecem. Ex.: garagem \"casa de praia\"")]
    [InlineData("Search_TooLong", "Não cabe na pesquisa, que tem no máximo {0} caracteres.")]
    [InlineData("Search_Help", "Use aspas para uma expressão (\"casa de praia\"), % no lugar de qualquer parte de uma palavra (contrat%, %ilha) e -\u2060\u00a0antes de um termo para deixá-lo de fora (-\u2060garagem).")]
    [InlineData("Sentence_Documents", "Documentos {0}.")]
    [InlineData("Sentence_AllDocuments", "Todos os documentos {0}.")]
    [InlineData("Sentence_With", "com {0}")]
    [InlineData("Sentence_Without", "sem {0}")]
    [InlineData("Sentence_Or", " ou ")]
    [InlineData("Sentence_And", " e ")]
    [InlineData("Sentence_Term", "\"{0}\"")]
    [InlineData("Sentence_Contains", "palavras que contêm \"{0}\"")]
    [InlineData("Sentence_Starts", "palavras que começam com \"{0}\"")]
    [InlineData("Sentence_Ends", "palavras que terminam com \"{0}\"")]
    [InlineData("Sentence_StartsAndEnds", "palavras que começam com \"{0}\" e terminam com \"{1}\"")]
    [InlineData("Sentence_Pattern", "palavras na forma \"{0}\"")]
    public void WhenReadingSearchTexts_ThenEachIsTheAgreedOne(string key, string expected) {
        // arrange & act
        var value = ReadResources().Single(entry => entry.Key == key).Value;

        // assert
        Assert.Equal(expected, value);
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

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "InfoPhoenix.slnx"))) {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("InfoPhoenix.slnx not found above the test output directory.");
    }
}

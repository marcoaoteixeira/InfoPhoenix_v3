using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Nameless.InfoPhoenix.Web.Infrastructure;

namespace Nameless.InfoPhoenix.Web.Theming;

public sealed class UiPreferencesStoreTests : IDisposable {
    private readonly string _dataDirectory = Path.Combine(Path.GetTempPath(), "InfoPhoenix.Tests", Guid.NewGuid().ToString("N"));

    public void Dispose() {
        if (Directory.Exists(_dataDirectory)) {
            Directory.Delete(_dataDirectory, recursive: true);
        }
    }

    [Fact]
    public void WhenNothingWasSaved_ThenReturnsDefaults() {
        // arrange
        var sut = CreateStore();

        // act
        var preferences = sut.Read();

        // assert
        Assert.Null(preferences.ThemeKey);
        Assert.Null(preferences.IsDarkMode);
        Assert.False(preferences.GroupResults);
    }

    [Theory]
    [InlineData("antwarp-blue", true)]
    [InlineData("burnt-sienna", false)]
    [InlineData("raw-sienna", null)]
    public void WhenUpdated_ThenANewStoreReadsBackTheSameValues(string themeKey, bool? isDarkMode) {
        // act
        CreateStore().Update(preferences => {
            preferences.ThemeKey = themeKey;
            preferences.IsDarkMode = isDarkMode;
        });
        var actual = CreateStore().Read();

        // assert
        Assert.Equal(themeKey, actual.ThemeKey);
        Assert.Equal(isDarkMode, actual.IsDarkMode);
    }

    [Fact]
    public void WhenUpdatingOneField_ThenKeepsTheOtherFields() {
        // arrange
        var sut = CreateStore();
        sut.Update(preferences => {
            preferences.IsDarkMode = true;
            preferences.GroupResults = true;
        });

        // act
        sut.Update(preferences => preferences.ThemeKey = "antwarp-blue");
        var actual = CreateStore().Read();

        // assert
        Assert.Equal("antwarp-blue", actual.ThemeKey);
        Assert.True(actual.IsDarkMode);
        Assert.True(actual.GroupResults);
    }

    [Fact]
    public void WhenFileIsCorrupt_ThenReturnsDefaults() {
        // arrange
        WriteRawFile("{ not json");

        // act
        var preferences = CreateStore().Read();

        // assert
        Assert.Null(preferences.ThemeKey);
        Assert.Null(preferences.IsDarkMode);
    }

    [Fact]
    public void WhenFileIsCorrupt_ThenNextUpdateRewritesIt() {
        // arrange
        WriteRawFile("{ not json");

        // act
        CreateStore().Update(preferences => preferences.ThemeKey = "burnt-sienna");

        // assert
        Assert.Equal("burnt-sienna", CreateStore().Read().ThemeKey);
    }

    [Fact]
    public void WhenUpdated_ThenLeavesNoTemporaryFile() {
        // act
        CreateStore().Update(preferences => preferences.ThemeKey = "raw-sienna");

        // assert
        Assert.Equal([UiPreferencesStore.FileName], Directory.GetFiles(_dataDirectory).Select(Path.GetFileName));
    }

    [Fact]
    public void WhenSearchesAreAdded_ThenTheyComeNewestFirst() {
        // act
        AddSearches("contrato", "aluguel", "recibo");

        // assert
        Assert.Equal(["recibo", "aluguel", "contrato"], CreateStore().Read().LatestSearches);
    }

    [Theory]
    [InlineData("contrato", "contrato")]
    [InlineData("CONTRATO", "CONTRATO")]
    [InlineData("  contrato ", "contrato")]
    public void WhenASearchIsRepeated_ThenItMovesToTheTopWithTheNewSpelling(string repeated, string expected) {
        // act
        AddSearches("contrato", "aluguel", repeated);

        // assert
        Assert.Equal([expected, "aluguel"], CreateStore().Read().LatestSearches);
    }

    [Fact]
    public void WhenAnotherFieldIsUpdated_ThenKeepsTheSearchesAsTyped() {
        // arrange
        AddSearches("locação", "+(a;b)");

        // act
        CreateStore().Update(preferences => preferences.ThemeKey = "antwarp-blue");

        // assert
        Assert.Equal(["+(a;b)", "locação"], CreateStore().Read().LatestSearches);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("""{ "themeKey": "antwarp-blue" }""")]
    public void WhenTheNumberWasNeverChanged_ThenKeepsTenSearches(string? storedFile) {
        // arrange
        if (storedFile is not null) {
            WriteRawFile(storedFile);
        }

        // act
        AddSearches(Numbered(11));
        var actual = CreateStore().Read();

        // assert
        Assert.Equal(10, actual.MaxLatestSearches);
        Assert.Equal(Numbered(11).Skip(1).Reverse(), actual.LatestSearches);
    }

    [Fact]
    public void WhenTheNumberIsRaised_ThenKeepsThatMany() {
        // arrange
        CreateStore().Update(preferences => preferences.SetMaxLatestSearches(20));

        // act
        AddSearches(Numbered(11));
        var actual = CreateStore().Read();

        // assert
        Assert.Equal(20, actual.MaxLatestSearches);
        Assert.Equal(11, actual.LatestSearches.Count);
    }

    [Fact]
    public void WhenTheNumberIsLowered_ThenKeepsOnlyTheNewestSearches() {
        // arrange
        AddSearches(Numbered(5));

        // act
        CreateStore().Update(preferences => preferences.SetMaxLatestSearches(2));
        CreateStore().Update(preferences => preferences.SetMaxLatestSearches(10));

        // assert
        Assert.Equal(["search5", "search4"], CreateStore().Read().LatestSearches);
    }

    [Fact]
    public void WhenTheNumberIsZero_ThenErasesTheSearchesAndStoresNone() {
        // arrange
        // ASCII: the serializer escapes accents and "+", so their absence would prove nothing.
        var file = Path.Combine(_dataDirectory, UiPreferencesStore.FileName);
        AddSearches("segredo123");
        Assert.Contains("segredo123", File.ReadAllText(file), StringComparison.Ordinal);

        // act
        CreateStore().Update(preferences => preferences.SetMaxLatestSearches(0));
        var erased = File.ReadAllText(file);
        AddSearches("segredo456");

        // assert
        Assert.DoesNotContain("segredo123", erased, StringComparison.Ordinal);
        Assert.DoesNotContain("segredo456", File.ReadAllText(file), StringComparison.Ordinal);
        Assert.Empty(CreateStore().Read().LatestSearches);
    }

    private static string[] Numbered(int count) => [.. Enumerable.Range(1, count).Select(number => $"search{number}")];

    private void AddSearches(params string[] searches) {
        foreach (var search in searches) {
            CreateStore().Update(preferences => preferences.AddLatestSearch(search));
        }
    }

    private void WriteRawFile(string content) {
        Directory.CreateDirectory(_dataDirectory);
        File.WriteAllText(Path.Combine(_dataDirectory, UiPreferencesStore.FileName), content);
    }

    private UiPreferencesStore CreateStore() {
        var configuration = new ConfigurationBuilder()
                           .AddInMemoryCollection(new Dictionary<string, string?> { [AppPaths.DataDirectoryKey] = _dataDirectory })
                           .Build();

        return new UiPreferencesStore(new AppPaths(configuration), NullLogger<UiPreferencesStore>.Instance);
    }
}

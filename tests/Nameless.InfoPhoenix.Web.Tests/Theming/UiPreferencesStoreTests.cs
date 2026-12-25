using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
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
        Assert.False(preferences.IsMenuCollapsed);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("""{ "themeKey": "antwarp-blue" }""")]
    public void WhenTheMenuWasNeverCollapsed_ThenItIsOpen(string? storedFile) {
        // arrange
        if (storedFile is not null) {
            WriteRawFile(storedFile);
        }

        // act
        var preferences = CreateStore().Read();

        // assert
        Assert.False(preferences.IsMenuCollapsed);
    }

    [Fact]
    public void WhenTheMenuIsCollapsed_ThenANewStoreReadsItBack() {
        // act
        CreateStore().Update(preferences => preferences.IsMenuCollapsed = true);

        // assert
        Assert.True(CreateStore().Read().IsMenuCollapsed);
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
            preferences.IsMenuCollapsed = true;
        });

        // act
        sut.Update(preferences => preferences.ThemeKey = "antwarp-blue");
        var actual = CreateStore().Read();

        // assert
        Assert.Equal("antwarp-blue", actual.ThemeKey);
        Assert.True(actual.IsDarkMode);
        Assert.True(actual.GroupResults);
        Assert.True(actual.IsMenuCollapsed);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("""{ "themeKey": "antwarp-blue" }""")]
    public void WhenTheZoomWasNeverChanged_ThenItIs100(string? storedFile) {
        // arrange
        if (storedFile is not null) {
            WriteRawFile(storedFile);
        }

        // act
        var preferences = CreateStore().Read();

        // assert
        Assert.Equal(100, preferences.Zoom);
    }

    [Fact]
    public void WhenTheThemeIsChanged_ThenKeepsTheZoom() {
        // arrange
        CreateStore().Update(preferences => preferences.Zoom = 120);

        // act
        CreateStore().Update(preferences => preferences.ThemeKey = "antwarp-blue");

        // assert
        Assert.Equal(120, CreateStore().Read().Zoom);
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
        AddSearches("locação", "\"a b\" -c%");

        // act
        CreateStore().Update(preferences => preferences.ThemeKey = "antwarp-blue");

        // assert
        Assert.Equal(["\"a b\" -c%", "locação"], CreateStore().Read().LatestSearches);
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

    [Fact]
    public void WhenADamagedFileIsRead_ThenTheWarningDoesNotHaveTheSearches() {
        // arrange
        WriteRawFile("""{ "latestSearches": ["segredo123"], oops""");
        var logger = new CollectingLogger();

        // act
        CreateStore(logger).Read();

        // assert
        AssertWarnsWithoutTheSearch(logger);
    }

    [Fact]
    public void WhenSavingFails_ThenTheWarningDoesNotHaveTheSearches() {
        // arrange
        // A folder where the temporary file goes makes the save fail.
        Directory.CreateDirectory(Path.Combine(_dataDirectory, UiPreferencesStore.FileName + ".tmp"));
        var logger = new CollectingLogger();

        // act
        CreateStore(logger).Update(preferences => preferences.AddLatestSearch("segredo123"));

        // assert
        AssertWarnsWithoutTheSearch(logger);
    }

    private static void AssertWarnsWithoutTheSearch(CollectingLogger logger) {
        var (level, message, exception) = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Warning, level);
        Assert.DoesNotContain("segredo123", message, StringComparison.Ordinal);
        Assert.NotNull(exception);
        Assert.DoesNotContain("segredo123", exception.ToString(), StringComparison.Ordinal);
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

    private UiPreferencesStore CreateStore(ILogger<UiPreferencesStore>? logger = null) {
        var configuration = new ConfigurationBuilder()
                           .AddInMemoryCollection(new Dictionary<string, string?> { [AppPaths.DataDirectoryKey] = _dataDirectory })
                           .Build();

        return new UiPreferencesStore(new AppPaths(configuration), logger ?? NullLogger<UiPreferencesStore>.Instance);
    }

    private sealed class CollectingLogger : ILogger<UiPreferencesStore> {
        public List<(LogLevel Level, string Message, Exception? Exception)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                                Func<TState, Exception?, string> formatter) {
            Entries.Add((logLevel, formatter(state, exception), exception));
        }
    }
}

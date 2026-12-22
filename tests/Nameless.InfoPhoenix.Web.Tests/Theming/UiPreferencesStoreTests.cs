using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Nameless.InfoPhoenix.Web.Infrastructure;

namespace Nameless.InfoPhoenix.Web.Theming;

public sealed class UiPreferencesStoreTests : IDisposable {
    private readonly string _dataDirectory = Path.Combine(Path.GetTempPath(), "InfoPhoenix.Tests", Guid.NewGuid().ToString("N"));
    private readonly UiPreferencesStore _sut;

    public UiPreferencesStoreTests() {
        var configuration = new ConfigurationBuilder()
                           .AddInMemoryCollection(new Dictionary<string, string?> { [AppPaths.DataDirectoryKey] = _dataDirectory })
                           .Build();

        _sut = new UiPreferencesStore(new AppPaths(configuration), NullLogger<UiPreferencesStore>.Instance);
    }

    public void Dispose() {
        _sut.Dispose();

        if (Directory.Exists(_dataDirectory)) {
            Directory.Delete(_dataDirectory, recursive: true);
        }
    }

    [Fact]
    public async Task WhenNothingWasSaved_ThenReturnsDefaults() {
        // arrange & act
        var preferences = await _sut.GetAsync(TestContext.Current.CancellationToken);

        // assert
        Assert.Equal(new UiPreferences(), preferences);
    }

    [Theory]
    [InlineData("antwarp-blue", true)]
    [InlineData("burnt-sienna", false)]
    [InlineData("raw-sienna", null)]
    public async Task WhenSaved_ThenReadsBackTheSameValues(string themeKey, bool? isDarkMode) {
        // arrange
        var expected = new UiPreferences(themeKey, isDarkMode);

        // act
        await _sut.SaveAsync(expected, TestContext.Current.CancellationToken);
        var actual = await _sut.GetAsync(TestContext.Current.CancellationToken);

        // assert
        Assert.Equal(expected, actual);
    }

    [Fact]
    public async Task WhenFileIsCorrupt_ThenReturnsDefaults() {
        // arrange
        Directory.CreateDirectory(_dataDirectory);
        await File.WriteAllTextAsync(Path.Combine(_dataDirectory, UiPreferencesStore.FileName), "{ not json", TestContext.Current.CancellationToken);

        // act
        var preferences = await _sut.GetAsync(TestContext.Current.CancellationToken);

        // assert
        Assert.Equal(new UiPreferences(), preferences);
    }

    [Fact]
    public async Task WhenSaved_ThenLeavesNoTemporaryFile() {
        // arrange & act
        await _sut.SaveAsync(new UiPreferences("raw-sienna", IsDarkMode: true), TestContext.Current.CancellationToken);

        // assert
        Assert.Equal([UiPreferencesStore.FileName], Directory.GetFiles(_dataDirectory).Select(Path.GetFileName));
    }
}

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
        var preferences = sut.Get();

        // assert
        Assert.Equal(new UiPreferences(), preferences);
    }

    [Theory]
    [InlineData("antwarp-blue", true)]
    [InlineData("burnt-sienna", false)]
    [InlineData("raw-sienna", null)]
    public void WhenUpdated_ThenANewStoreReadsBackTheSameValues(string themeKey, bool? isDarkMode) {
        // arrange
        var expected = new UiPreferences(themeKey, isDarkMode);

        // act
        CreateStore().Update(_ => expected);
        var actual = CreateStore().Get();

        // assert
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void WhenUpdatingOneField_ThenKeepsTheOtherField() {
        // arrange
        var sut = CreateStore();
        sut.Update(preferences => preferences with { IsDarkMode = true });

        // act
        sut.Update(preferences => preferences with { ThemeKey = "antwarp-blue" });

        // assert
        Assert.Equal(new UiPreferences("antwarp-blue", IsDarkMode: true), CreateStore().Get());
    }

    [Fact]
    public void WhenFileIsCorrupt_ThenReturnsDefaults() {
        // arrange
        Directory.CreateDirectory(_dataDirectory);
        File.WriteAllText(Path.Combine(_dataDirectory, UiPreferencesStore.FileName), "{ not json");

        // act
        var preferences = CreateStore().Get();

        // assert
        Assert.Equal(new UiPreferences(), preferences);
    }

    [Fact]
    public void WhenFileIsCorrupt_ThenNextUpdateRewritesIt() {
        // arrange
        Directory.CreateDirectory(_dataDirectory);
        File.WriteAllText(Path.Combine(_dataDirectory, UiPreferencesStore.FileName), "{ not json");

        // act
        CreateStore().Update(preferences => preferences with { ThemeKey = "burnt-sienna" });

        // assert
        Assert.Equal(new UiPreferences("burnt-sienna"), CreateStore().Get());
    }

    [Fact]
    public void WhenFileIsLocked_ThenChangeIsAppliedOnTopOfStoredValuesOnceReadable() {
        // arrange
        CreateStore().Update(_ => new UiPreferences("burnt-sienna", IsDarkMode: true));
        var sut = CreateStore();

        // act
        UiPreferences whileLocked;
        UiPreferences updatedWhileLocked;
        using (File.Open(Path.Combine(_dataDirectory, UiPreferencesStore.FileName), FileMode.Open, FileAccess.ReadWrite, FileShare.None)) {
            whileLocked = sut.Get();
            updatedWhileLocked = sut.Update(preferences => preferences with { IsDarkMode = false });
        }

        var afterUnlock = sut.Get();

        // assert
        Assert.Equal(new UiPreferences(), whileLocked);
        Assert.Equal(new UiPreferences(IsDarkMode: false), updatedWhileLocked);
        Assert.Equal(new UiPreferences("burnt-sienna", IsDarkMode: false), afterUnlock);
        Assert.Equal(new UiPreferences("burnt-sienna", IsDarkMode: false), CreateStore().Get());
    }

    [Fact]
    public void WhenUpdated_ThenLeavesNoTemporaryFile() {
        // arrange & act
        CreateStore().Update(_ => new UiPreferences("raw-sienna", IsDarkMode: true));

        // assert
        Assert.Equal([UiPreferencesStore.FileName], Directory.GetFiles(_dataDirectory).Select(Path.GetFileName));
    }

    [Fact]
    public async Task WhenUpdatedConcurrently_ThenNoChangeIsLost() {
        // arrange
        var sut = CreateStore();

        // act
        await Task.WhenAll(
            Task.Run(() => sut.Update(preferences => preferences with { ThemeKey = "burnt-sienna" }), TestContext.Current.CancellationToken),
            Task.Run(() => sut.Update(preferences => preferences with { IsDarkMode = false }), TestContext.Current.CancellationToken));

        // assert
        Assert.Equal(new UiPreferences("burnt-sienna", IsDarkMode: false), CreateStore().Get());
    }

    private UiPreferencesStore CreateStore() {
        var configuration = new ConfigurationBuilder()
                           .AddInMemoryCollection(new Dictionary<string, string?> { [AppPaths.DataDirectoryKey] = _dataDirectory })
                           .Build();

        return new UiPreferencesStore(new AppPaths(configuration), NullLogger<UiPreferencesStore>.Instance);
    }
}

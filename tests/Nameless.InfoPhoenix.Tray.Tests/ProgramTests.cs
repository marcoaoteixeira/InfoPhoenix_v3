namespace Nameless.InfoPhoenix.Tray;

public class ProgramTests {
    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public void ResolveWebPath_WhenNotConfigured_ThenUsesTheWebFolderNextToTheApp(string? configuredPath) {
        Assert.Equal(Path.Combine(AppContext.BaseDirectory, "web", "Nameless.InfoPhoenix.Web.exe"),
                     Program.ResolveWebPath(configuredPath));
    }

    [Fact]
    public void ResolveWebPath_WhenRelative_ThenResolvesAgainstTheAppFolder() {
        Assert.Equal(Path.Combine(AppContext.BaseDirectory, "other", "web.exe"),
                     Program.ResolveWebPath(@"other\web.exe"));
    }

    [Fact]
    public void ResolveWebPath_WhenAbsolute_ThenKeepsIt() {
        Assert.Equal(@"C:\somewhere\web.exe", Program.ResolveWebPath(@"C:\somewhere\web.exe"));
    }
}

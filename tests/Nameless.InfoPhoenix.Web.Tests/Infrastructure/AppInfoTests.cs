namespace Nameless.InfoPhoenix.Web.Infrastructure;

public class AppInfoTests {
    [Theory]
    [InlineData("1.0.0", "1.0.0")]
    [InlineData("1.0.0+2c93ff5a1b", "1.0.0")]
    [InlineData("2.1.0-beta.1+abc", "2.1.0-beta.1")]
    public void WhenStrippingSourceRevision_ThenReturnsVersionWithoutBuildMetadata(string input, string expected) {
        // arrange & act
        var version = AppInfo.StripSourceRevision(input);

        // assert
        Assert.Equal(expected, version);
    }

    [Fact]
    public void WhenGettingVersion_ThenHasNoBuildMetadata() {
        // arrange & act
        var version = AppInfo.Version;

        // assert
        Assert.False(string.IsNullOrWhiteSpace(version));
        Assert.DoesNotContain('+', version);
    }
}

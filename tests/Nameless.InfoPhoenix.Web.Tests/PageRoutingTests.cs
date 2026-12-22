using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Nameless.InfoPhoenix.Web;

public class PageRoutingTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>> {
    [Theory]
    [InlineData("/")]
    [InlineData("/collections")]
    [InlineData("/settings")]
    public async Task WhenRequestingPage_ThenReturnsOk(string path) {
        // arrange
        using var client = factory.CreateClient();

        // act
        using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);

        // assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("/fonts/dm-sans/dm-sans-latin-wght-normal.woff2")]
    [InlineData("/img/logo.png")]
    [InlineData("/favicon.ico")]
    public async Task WhenRequestingStaticAsset_ThenReturnsOk(string path) {
        // arrange
        using var client = factory.CreateClient();

        // act
        using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);

        // assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}

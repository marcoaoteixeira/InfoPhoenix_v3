using System.Net;

namespace Nameless.InfoPhoenix.Web;

public class PageRoutingTests(InfoPhoenixWebFactory factory) : IClassFixture<InfoPhoenixWebFactory> {
    [Theory]
    [InlineData("/")]
    [InlineData("/collections")]
    [InlineData("/settings")]
    [InlineData("/documents/0b6f0f0e-5d0c-4a53-9a43-8f1f0a6f2b11?q=a")]
    public async Task WhenRequestingPage_ThenReturnsOk(string path) {
        // arrange
        using var client = factory.CreateClient();

        // act
        using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);

        // assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task WhenTheDocumentIdIsNotAnId_ThenReturnsNotFound() {
        // arrange
        using var client = factory.CreateClient();

        // act
        using var response = await client.GetAsync("/documents/abc", TestContext.Current.CancellationToken);

        // assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("/fonts/dm-sans/dm-sans-latin-wght-normal.woff2")]
    [InlineData("/fonts/dm-mono/dm-mono-latin-400-normal.woff2")]
    [InlineData("/fonts/dm-mono/dm-mono-latin-500-normal.woff2")]
    [InlineData("/fonts/dm-mono/dm-mono-latin-ext-400-normal.woff2")]
    [InlineData("/fonts/dm-mono/dm-mono-latin-ext-500-normal.woff2")]
    [InlineData("/fonts/dm-mono/OFL.txt")]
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

    [Fact]
    public async Task WhenRequestingErrorPage_ThenItIsRenderedOnTheServer() {
        // arrange
        using var client = factory.CreateClient();

        // act
        var html = await client.GetStringAsync("/Error", TestContext.Current.CancellationToken);

        // assert
        Assert.Contains("Algo deu errado", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Something went wrong", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WhenBrowserAsksForEnglish_ThenErrorPageIsStillPtBr() {
        // arrange
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en-US");

        // act
        var html = await client.GetStringAsync("/Error", TestContext.Current.CancellationToken);

        // assert
        Assert.Contains("lang=\"pt-BR\"", html, StringComparison.Ordinal);
        Assert.Contains("Algo deu errado", html, StringComparison.Ordinal);
        Assert.Contains("Reconectando ao servidor...", html, StringComparison.Ordinal);
        Assert.Contains("Tentar novamente", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Something went wrong", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Rejoining the server", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WhenRequestingInteractivePage_ThenItIsNotPrerendered() {
        // arrange
        using var client = factory.CreateClient();

        // act
        var html = await client.GetStringAsync("/settings", TestContext.Current.CancellationToken);

        // assert
        Assert.DoesNotContain("Pesquisas recentes guardadas", html, StringComparison.Ordinal);
    }
}

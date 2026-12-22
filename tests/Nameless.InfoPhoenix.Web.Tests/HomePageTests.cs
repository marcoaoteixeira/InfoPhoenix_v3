using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Nameless.InfoPhoenix.Web;

public class HomePageTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>> {
    [Fact]
    public async Task WhenRequestingRoot_ThenReturnsOk() {
        // arrange
        using var client = factory.CreateClient();

        // act
        using var response = await client.GetAsync("/", TestContext.Current.CancellationToken);

        // assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}

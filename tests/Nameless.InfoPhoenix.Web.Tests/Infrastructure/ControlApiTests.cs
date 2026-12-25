using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Nameless.InfoPhoenix.Web.Infrastructure;

// Only rejected calls: the test server does not finish a request that stops the host.
// The accepted one is tested with the real Web, in the Tray tests.
public class ControlApiTests(InfoPhoenixWebFactory factory) : IClassFixture<InfoPhoenixWebFactory> {
    private const string Key = "0123456789ABCDEF";

    [Theory]
    [InlineData(Key, null)]
    [InlineData(Key, "Bearer FEDCBA9876543210")]
    [InlineData(Key, "Bearer 0123456789ABCDE")]
    [InlineData(Key, "Bearer 0123456789ABCDEF0")]
    [InlineData(Key, "Basic 0123456789ABCDEF")]
    [InlineData(null, null)]
    [InlineData(null, "Bearer ")]
    public async Task Shutdown_WithoutTheKey_ThenReturnsUnauthorizedAndTheWebKeepsRunning(string? configuredKey, string? authorization) {
        // arrange
        await using var configured = factory.WithWebHostBuilder(builder => builder.UseSetting("INFOPHOENIX_CONTROL_KEY", configuredKey));
        using var client = configured.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/control/shutdown");

        if (authorization is not null) {
            request.Headers.TryAddWithoutValidation("Authorization", authorization);
        }

        // act
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        // assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.False(configured.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping.IsCancellationRequested);
    }
}

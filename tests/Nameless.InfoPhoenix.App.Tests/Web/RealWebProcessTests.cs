using System.Net;
using System.Reflection;

namespace Nameless.InfoPhoenix.App.Web;

/// <summary>
///     Runs the real Web executable, built from this solution, to guard the contract between the two.
/// </summary>
public sealed class RealWebProcessTests : IDisposable {
    // The child process inherits it, so the user's data is never touched.
    private const string DataDirectoryVariable = "InfoPhoenix__DataDirectory";

    private readonly string _dataDirectory = Path.Combine(Path.GetTempPath(), "InfoPhoenix.Tests", Guid.NewGuid().ToString("N"));
    private readonly WebProcess _webProcess = new(FindWebExecutable());

    public RealWebProcessTests() {
        Environment.SetEnvironmentVariable(DataDirectoryVariable, _dataDirectory);
    }

    public void Dispose() {
        _webProcess.Dispose();
        Environment.SetEnvironmentVariable(DataDirectoryVariable, value: null);

        if (Directory.Exists(_dataDirectory)) {
            Directory.Delete(_dataDirectory, recursive: true);
        }
    }

    [Fact]
    public async Task GetUrlAsync_WithTheRealWeb_ThenTheReturnedUrlServesTheUi() {
        // arrange
        using var client = new HttpClient();

        // act
        var url = await _webProcess.GetUrlAsync();
        using var response = await client.GetAsync(new Uri(url), TestContext.Current.CancellationToken);

        // assert
        Assert.StartsWith("http://127.0.0.1:", url, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Dispose_WhenTheWebIsRunning_ThenItStopsAcceptingConnections() {
        // arrange
        using var client = new HttpClient();
        var url = new Uri(await _webProcess.GetUrlAsync());

        // act
        _webProcess.Dispose();
        var exception = await Assert.ThrowsAsync<HttpRequestException>(
            () => client.GetAsync(url, TestContext.Current.CancellationToken));

        // assert
        Assert.Equal(HttpRequestError.ConnectionError, exception.HttpRequestError);
    }

    private static string FindWebExecutable() {
        var configuration = typeof(RealWebProcessTests).Assembly
                                                       .GetCustomAttribute<AssemblyConfigurationAttribute>()!
                                                       .Configuration;
        var root = new DirectoryInfo(AppContext.BaseDirectory);

        while (!File.Exists(Path.Combine(root.FullName, "InfoPhoenix_v3.slnx"))) {
            root = root.Parent ?? throw new InvalidOperationException("Solution folder not found.");
        }

        return Path.Combine(root.FullName, "src", "Nameless.InfoPhoenix.Web", "bin", configuration, "net11.0", "win-x64",
                            "Nameless.InfoPhoenix.Web.exe");
    }
}

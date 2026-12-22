using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Nameless.InfoPhoenix.Web.Infrastructure;

namespace Nameless.InfoPhoenix.Web;

/// <summary>
///     Hosts the Web app in-process with an isolated, temporary data directory.
/// </summary>
public sealed class InfoPhoenixWebFactory : WebApplicationFactory<Program> {
    public string DataDirectory { get; } = Path.Combine(Path.GetTempPath(), "InfoPhoenix.Tests", Guid.NewGuid().ToString("N"));

    protected override void ConfigureWebHost(IWebHostBuilder builder) {
        builder.UseSetting(AppPaths.DataDirectoryKey, DataDirectory);
    }

    protected override void Dispose(bool disposing) {
        base.Dispose(disposing);

        if (disposing && Directory.Exists(DataDirectory)) {
            Directory.Delete(DataDirectory, recursive: true);
        }
    }
}

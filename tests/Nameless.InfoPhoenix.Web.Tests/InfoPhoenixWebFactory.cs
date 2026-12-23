using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Nameless.InfoPhoenix.Web.Indexing;
using Nameless.InfoPhoenix.Web.Infrastructure;

namespace Nameless.InfoPhoenix.Web;

/// <summary>
///     Hosts the Web app in-process with an isolated, temporary data directory.
/// </summary>
public sealed class InfoPhoenixWebFactory : WebApplicationFactory<Program> {
    private readonly bool _ownsDataDirectory;

    /// <summary>
    ///     Creates a factory over a new temporary data directory, deleted on dispose.
    /// </summary>
    public InfoPhoenixWebFactory() {
        _ownsDataDirectory = true;
        DataDirectory = Path.Combine(Path.GetTempPath(), "InfoPhoenix.Tests", Guid.NewGuid().ToString("N"));
    }

    /// <summary>
    ///     Creates a factory over an existing data directory, which is left to its owner on dispose.
    /// </summary>
    internal InfoPhoenixWebFactory(string dataDirectory) {
        DataDirectory = dataDirectory;
    }

    public string DataDirectory { get; }

    protected override void ConfigureWebHost(IWebHostBuilder builder) {
        builder.UseSetting(AppPaths.DataDirectoryKey, DataDirectory);
        // The host closes the log file after this factory has deleted its folder; tests need no logs.
        builder.ConfigureLogging(logging => logging.ClearProviders());
    }

    public override async ValueTask DisposeAsync() {
        // The host may still be closing the index after this returns, and its folder is about to be deleted.
        Services.GetRequiredService<DocumentIndex>().Dispose();

        await base.DisposeAsync();
    }

    protected override void Dispose(bool disposing) {
        base.Dispose(disposing);

        if (disposing && _ownsDataDirectory && Directory.Exists(DataDirectory)) {
            Directory.Delete(DataDirectory, recursive: true);
        }
    }
}

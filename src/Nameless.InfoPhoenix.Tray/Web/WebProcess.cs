using System.Diagnostics;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;

namespace Nameless.InfoPhoenix.Tray.Web;

/// <summary>
///     The answer of "restore-files": the names of the collections whose files could not all be created, and of those
///     with missing documents that have no copy.
/// </summary>
internal sealed record RestoredFiles(IReadOnlyList<string> NotRecreated, IReadOnlyList<string> WithoutCopy);

/// <summary>
///     Owns the Web child process: starts it on demand, reads the URL it is listening on and stops it.
///     Not thread-safe; the Tray calls it from the UI thread only.
/// </summary>
internal sealed class WebProcess(string executablePath, TimeSpan? startupTimeout = null, TimeSpan? stopTimeout = null)
    : IDisposable {
    // Contract with the Web: an older Tray may drive a newer Web, so this must not change.
    private const string UrlPrefix = "INFOPHOENIX_URL=";

    private readonly TimeSpan _startupTimeout = startupTimeout ?? TimeSpan.FromSeconds(30);
    // Long enough for the Web to finish starting Word: killed before that, it would leave a hidden Word behind.
    private readonly TimeSpan _stopTimeout = stopTimeout ?? TimeSpan.FromSeconds(15);

    private string? _controlKey;
    private Process? _process;
    private Task<string>? _url;

    /// <summary>
    ///     Whether the Web is starting or running; not after it exited by itself.
    /// </summary>
    public bool IsRunning => _process is { HasExited: false };

    /// <summary>
    ///     Returns the URL of the running Web, starting it first if it is neither starting nor running.
    /// </summary>
    public Task<string> GetUrlAsync() {
        if (_url is null || (_url.IsCompleted && _process?.HasExited != false)) {
            _url = StartAsync();
        }

        return _url;
    }

    /// <summary>
    ///     Asks the Web to stop and waits for it to exit, after any pending start. The Web is gone when this ends;
    ///     it throws if the Web had to be killed.
    /// </summary>
    public async Task StopAsync() {
        if (_process is null or { HasExited: true }) {
            return;
        }

        try {
            // Killing the Web while it migrates the database would leave the migration lock behind.
            var url = await _url!;

            using var timeout = new CancellationTokenSource(_stopTimeout);
            using var client = CreateControlClient();

            using var response = await client.PostAsync(new Uri($"{url}/api/control/shutdown"), content: null, timeout.Token);
            response.EnsureSuccessStatusCode();

            await _process.WaitForExitAsync(timeout.Token);
        }
        finally {
            Stop();
        }
    }

    /// <summary>
    ///     Asks the Web to create the missing files of the restored database. It throws
    ///     <see cref="HttpRequestException" />, with the status, when the Web does not do it.
    /// </summary>
    public async Task<RestoredFiles> RestoreFilesAsync() {
        var url = await GetUrlAsync();

        using var client = CreateControlClient();
        // It answers only when every file is written, which can take minutes with a large backup.
        client.Timeout = Timeout.InfiniteTimeSpan;

        using var response = await client.PostAsync(new Uri($"{url}/api/control/restore-files"), content: null);
        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync<RestoredFiles>()
               ?? throw new InvalidOperationException("The Web answered without a body.");
    }

    public void Dispose() {
        Stop();
    }

    private HttpClient CreateControlClient() {
        // No proxy: the call never leaves the machine.
        var client = new HttpClient(new SocketsHttpHandler { UseProxy = false });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _controlKey);

        return client;
    }

    private async Task<string> StartAsync() {
        Stop();

        // null: the output ended without the URL.
        var url = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        // The Tray has no console, so its own input and error handles may be invalid, and the Web would not start with them.
        using var noHandle = File.OpenNullHandle();
        var process = new Process {
            StartInfo = new ProcessStartInfo(executablePath, "--urls http://127.0.0.1:0") {
                // The Web finds its static assets relative to the working directory.
                WorkingDirectory = Path.GetDirectoryName(executablePath),
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                StandardInputHandle = noHandle,
                StandardErrorHandle = noHandle,
                // Dispose does not run when the Tray is killed or crashes; without this the Web would be orphaned.
                KillOnParentExit = true
            }
        };

        // Contract with the Web. Set on the child only, never on the Tray's own environment.
        _controlKey = RandomNumberGenerator.GetHexString(64);
        process.StartInfo.Environment["INFOPHOENIX_CONTROL_KEY"] = _controlKey;

        process.OutputDataReceived += (_, e) => {
            if (e.Data is null) {
                url.TrySetResult(result: null);
            }
            else if (e.Data.StartsWith(UrlPrefix, StringComparison.Ordinal)) {
                url.TrySetResult(e.Data[UrlPrefix.Length..]);
            }
        };

        process.Start();
        _process = process;

        // Keeps reading for the life of the process, so the Web never blocks on a full pipe.
        process.BeginOutputReadLine();

        try {
            var reported = await url.Task.WaitAsync(_startupTimeout);

            if (reported is not null) {
                return reported;
            }

            await process.WaitForExitAsync().WaitAsync(_startupTimeout);

            // In hexadecimal: 0xE0434352 is an unhandled .NET exception.
            throw new InvalidOperationException(
                $"The Web process ended without reporting its URL (exit code 0x{process.ExitCode:X8}).");
        }
        catch {
            Stop();

            throw;
        }
    }

    private void Stop() {
        if (_process is null) {
            return;
        }

        _process.Kill(entireProcessTree: true);
        // Kill is asynchronous: wait so the port and the binaries are released when this returns.
        _process.WaitForExit(TimeSpan.FromSeconds(5));
        _process.Dispose();
        _process = null;
    }
}

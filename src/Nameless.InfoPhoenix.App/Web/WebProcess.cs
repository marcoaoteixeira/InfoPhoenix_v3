using System.Diagnostics;

namespace Nameless.InfoPhoenix.App.Web;

/// <summary>
///     Owns the Web child process: starts it on demand and reads the URL it is listening on.
///     Not thread-safe; the tray calls it from the UI thread only.
/// </summary>
internal sealed class WebProcess(string executablePath, TimeSpan? startupTimeout = null) : IDisposable {
    // Contract with the Web: an older App may drive a newer Web, so this must not change.
    private const string UrlPrefix = "INFOPHOENIX_URL=";

    private readonly TimeSpan _startupTimeout = startupTimeout ?? TimeSpan.FromSeconds(30);

    private Process? _process;
    private Task<string>? _url;

    /// <summary>
    ///     Returns the URL of the running Web, starting it first if it is neither starting nor running.
    /// </summary>
    public Task<string> GetUrlAsync() {
        if (_url is null || (_url.IsCompleted && _process?.HasExited != false)) {
            _url = StartAsync();
        }

        return _url;
    }

    public void Dispose() {
        Stop();
    }

    private async Task<string> StartAsync() {
        Stop();

        // null: the output ended without the URL.
        var url = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var process = new Process {
            StartInfo = new ProcessStartInfo(executablePath, "--urls http://127.0.0.1:0") {
                // The Web finds its static assets relative to the working directory.
                WorkingDirectory = Path.GetDirectoryName(executablePath),
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                // Dispose does not run when the App is killed or crashes; without this the Web would be orphaned.
                KillOnParentExit = true
            }
        };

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

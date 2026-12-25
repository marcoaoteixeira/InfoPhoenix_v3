using System.Diagnostics;

namespace Nameless.InfoPhoenix.Tray.Web;

/// <summary>
///     Stand-in for the Web executable: a batch file in its own temporary folder that logs each start and then
///     runs the given commands.
/// </summary>
internal sealed class FakeWeb : IDisposable {
    /// <summary>
    ///     Keeps the fake alive until it is killed.
    /// </summary>
    public const string Wait = "ping -n 60 127.0.0.1 >nul";

    /// <summary>
    ///     Reports <paramref name="url"/> and stays alive, holding the file <c>running</c> open until it is killed.
    /// </summary>
    public static string Serve(string url) {
        return $"(echo INFOPHOENIX_URL={url}& {Wait}) 9>\"%~dp0running\"";
    }

    public FakeWeb(params string[] commands) {
        Directory.CreateDirectory(Folder);

        File.WriteAllLines(ExecutablePath, ["@echo off", "echo started>>\"%~dp0starts.log\"", .. commands]);
    }

    public string Folder { get; } = Path.Combine(Path.GetTempPath(), "InfoPhoenix.Tests", Guid.NewGuid().ToString("N"));

    public string ExecutablePath => Path.Combine(Folder, "web.cmd");

    public int Starts => File.Exists(Path.Combine(Folder, "starts.log"))
        ? File.ReadAllLines(Path.Combine(Folder, "starts.log")).Length
        : 0;

    public void Dispose() {
        var elapsed = Stopwatch.StartNew();

        // Child processes of a killed fake may take a moment to die, and the folder is their working directory.
        while (true) {
            try {
                Directory.Delete(Folder, recursive: true);

                return;
            }
            catch (IOException) when (elapsed.Elapsed < TimeSpan.FromSeconds(10)) {
                Thread.Sleep(50);
            }
        }
    }
}

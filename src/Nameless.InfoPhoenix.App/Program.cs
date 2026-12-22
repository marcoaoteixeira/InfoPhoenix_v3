using Nameless.InfoPhoenix.App.Resources;
using Nameless.InfoPhoenix.App.Tray;

namespace Nameless.InfoPhoenix.App;

internal static class Program {
    // One per Windows session.
    private const string SingleInstanceMutexName = @"Local\Nameless.InfoPhoenix.App";

    /// <summary>
    ///     The main entry point for the application.
    /// </summary>
    [STAThread]
    private static void Main() {
        ApplicationConfiguration.Initialize();

        using var mutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out var isFirstInstance);

        if (!isFirstInstance) {
            MessageBox.Show(Strings.AppAlreadyRunning, "InfoPhoenix", MessageBoxButtons.OK, MessageBoxIcon.Information);

            return;
        }

        using var context = new TrayApplicationContext(
            ResolveWebPath(Environment.GetEnvironmentVariable("INFOPHOENIX_WEB_PATH")));

        Application.Run(context);
    }

    /// <summary>
    ///     Path of the Web executable: the configured one (relative to the App folder) or the installed one.
    /// </summary>
    internal static string ResolveWebPath(string? configuredPath) {
        return string.IsNullOrWhiteSpace(configuredPath)
            ? Path.Combine(AppContext.BaseDirectory, "web", "Nameless.InfoPhoenix.Web.exe")
            : Path.GetFullPath(configuredPath, AppContext.BaseDirectory);
    }
}

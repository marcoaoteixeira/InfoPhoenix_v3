using Nameless.InfoPhoenix.Tray.Logging;
using Nameless.InfoPhoenix.Tray.Resources;
using Velopack;

namespace Nameless.InfoPhoenix.Tray;

internal static class Program {
    // One per Windows session.
    private const string SingleInstanceMutexName = @"Local\Nameless.InfoPhoenix.Tray";

    /// <summary>
    ///     The main entry point for the application.
    /// </summary>
    [STAThread]
    private static void Main() {
        // First: the installer also runs the Tray with "--veloapp-*" arguments, and then this call ends the process.
        VelopackApp.Build().Run();

        ApplicationConfiguration.Initialize();

        using var mutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out var isFirstInstance);

        if (!isFirstInstance) {
            MessageBox.Show(Strings.AppAlreadyRunning, "InfoPhoenix", MessageBoxButtons.OK, MessageBoxIcon.Information);

            return;
        }

        // The Web started by the Tray inherits the variable, so one value moves both.
        var paths = new AppPaths(Environment.GetEnvironmentVariable("InfoPhoenix__DataDirectory"));
        using var logger = LogFiles.CreateLogger(paths.LogsDirectory);
        logger.Information("InfoPhoenix Tray {Version} started.", Application.ProductVersion);

        // An exception on the UI thread is logged instead of shown in the WinForms dialog; the Tray keeps running.
        Application.ThreadException += (_, e) => logger.Error(e.Exception, "Unhandled exception on the UI thread.");
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            logger.Fatal(e.ExceptionObject as Exception, "The Tray crashed.");

        using var context = new TrayApplicationContext(
            ResolveWebPath(Environment.GetEnvironmentVariable("INFOPHOENIX_WEB_PATH")), paths, new Desktop(), logger);

        Application.Run(context);
    }

    /// <summary>
    ///     Path of the Web executable: the configured one (relative to the Tray folder) or the installed one.
    /// </summary>
    internal static string ResolveWebPath(string? configuredPath) {
        return string.IsNullOrWhiteSpace(configuredPath)
            ? Path.Combine(AppContext.BaseDirectory, "web", "Nameless.InfoPhoenix.Web.exe")
            : Path.GetFullPath(configuredPath, AppContext.BaseDirectory);
    }
}

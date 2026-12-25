using System.Diagnostics;
using System.Drawing;
using Nameless.InfoPhoenix.Tray.Logging;
using Nameless.InfoPhoenix.Tray.Resources;
using Nameless.InfoPhoenix.Tray.Web;
using Serilog;

namespace Nameless.InfoPhoenix.Tray;

/// <summary>
///     Windowless application context that owns the system tray icon and the Web process.
/// </summary>
internal sealed class TrayApplicationContext : ApplicationContext {
    private const string IconResourceName = "Nameless.InfoPhoenix.Tray.application.ico";

    private readonly ILogger _logger;
    private readonly string _logsDirectory;
    private readonly NotifyIcon _notifyIcon;
    private readonly WebProcess _webProcess;

    public TrayApplicationContext(string webPath, string logsDirectory, ILogger logger) {
        _logger = logger;
        _logsDirectory = logsDirectory;
        _webProcess = new WebProcess(webPath);

        var logs = new ToolStripMenuItem(Strings.TrayViewLogs);
        logs.DropDownItems.Add(Strings.TrayViewLogsWeb, image: null, (_, _) => OpenLog("web-"));
        logs.DropDownItems.Add(Strings.TrayViewLogsTray, image: null, (_, _) => OpenLog("tray-"));

        var menu = new ContextMenuStrip();
        menu.Items.Add(Strings.TrayOpen, image: null, (_, _) => OpenWeb());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(logs);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Strings.TrayClose, image: null, (_, _) => Close());

        _notifyIcon = new NotifyIcon {
            Icon = LoadIcon(),
            Text = "InfoPhoenix",
            ContextMenuStrip = menu,
            Visible = true
        };

        _notifyIcon.MouseDoubleClick += (_, e) => {
            if (e.Button == MouseButtons.Left) {
                OpenWeb();
            }
        };
    }

    protected override void ExitThreadCore() {
        _notifyIcon.Visible = false;

        base.ExitThreadCore();
    }

    protected override void Dispose(bool disposing) {
        if (disposing) {
            _notifyIcon.ContextMenuStrip?.Dispose();
            _notifyIcon.Dispose();
            _webProcess.Dispose();
        }

        base.Dispose(disposing);
    }

    private static Icon LoadIcon() {
        using var stream = typeof(TrayApplicationContext).Assembly.GetManifestResourceStream(IconResourceName)
                           ?? throw new InvalidOperationException($"Embedded resource '{IconResourceName}' not found.");

        return new Icon(stream);
    }

    // Event handler: nothing awaits it, and the Tray must end whatever happens to the Web.
    private async void Close() {
        // The menu goes with the icon, so nothing else can be clicked while the Web stops.
        _notifyIcon.Visible = false;

        try {
            await _webProcess.StopAsync();
        }
        catch (Exception exception) {
            _logger.Warning(exception, "Could not ask the Web to stop; it was killed.");
        }

        ExitThread();
    }

    // Event handler: nothing awaits it, so every failure ends here and is shown to the user.
    private async void OpenWeb() {
        try {
            var url = await _webProcess.GetUrlAsync();

            // "Fechar" was clicked while the Web was starting: it is about to stop.
            if (!_notifyIcon.Visible) {
                return;
            }

            using var browser = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception exception) {
            _logger.Error(exception, "Could not open InfoPhoenix.");
            Notify(Strings.TrayOpenFailed, ToolTipIcon.Error);
        }
    }

    private void OpenLog(string prefix) {
        try {
            var path = LogFiles.FindLatest(_logsDirectory, prefix);

            if (path is null) {
                _logger.Information("No log file with prefix {Prefix} to open.", prefix);
                Notify(Strings.TrayLogNotFound, ToolTipIcon.Info);

                return;
            }

            using var program = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception exception) {
            _logger.Error(exception, "Could not open the latest {Prefix} log file.", prefix);
            Notify(Strings.TrayLogOpenFailed, ToolTipIcon.Error);
        }
    }

    private void Notify(string text, ToolTipIcon icon) {
        _notifyIcon.ShowBalloonTip(timeout: 5000, "InfoPhoenix", text, icon);
    }
}

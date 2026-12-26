using System.Drawing;
using System.Globalization;
using Nameless.InfoPhoenix.Tray.Data;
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

    // The text of the icon when no operation is running on the database.
    private const string IdleText = "InfoPhoenix";

    private readonly IDesktop _desktop;
    private readonly ILogger _logger;
    private readonly NotifyIcon _notifyIcon;
    private readonly AppPaths _paths;
    private readonly WebProcess _webProcess;

    public TrayApplicationContext(string webPath, AppPaths paths, IDesktop desktop, ILogger logger) {
        _desktop = desktop;
        _logger = logger;
        _paths = paths;
        _webProcess = new WebProcess(webPath);

        var logs = new ToolStripMenuItem(Strings.TrayViewLogs);
        logs.DropDownItems.Add(Strings.TrayViewLogsWeb, image: null, (_, _) => OpenLog("web-"));
        logs.DropDownItems.Add(Strings.TrayViewLogsTray, image: null, (_, _) => OpenLog("tray-"));

        var menu = new ContextMenuStrip();
        menu.Items.Add(Strings.TrayOpen, image: null, (_, _) => OpenWeb());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(logs);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Strings.TrayBackup, image: null, (_, _) => BackUpDatabase());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Strings.TrayClose, image: null, (_, _) => Close());

        _notifyIcon = new NotifyIcon {
            Icon = LoadIcon(),
            Text = IdleText,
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

        await StopWebAsync();

        ExitThread();
    }

    private async Task StopWebAsync() {
        try {
            await _webProcess.StopAsync();
        }
        catch (Exception exception) {
            _logger.Warning(exception, "Could not ask the Web to stop; it was killed.");
        }
    }

    // Event handler: nothing awaits it, so every failure ends here and is shown to the user.
    private async void BackUpDatabase() {
        // Disables every item. It is also how the double click knows that a backup is running.
        var menu = _notifyIcon.ContextMenuStrip!;
        menu.Enabled = false;
        var restarted = false;

        try {
            if (!File.Exists(_paths.DatabasePath)) {
                _desktop.ShowMessage(Strings.BackupNothingToBackUp, MessageBoxIcon.Information);

                return;
            }

            // The dialog opens in "Documentos" when its initial folder does not exist.
            Directory.CreateDirectory(_paths.BackupsDirectory);
            var folder = _desktop.ChooseFolder(Strings.BackupChooseFolder, _paths.BackupsDirectory);

            if (folder is null) {
                return;
            }

            var wasRunning = _webProcess.IsRunning;
            _notifyIcon.Text = Strings.BackupInProgressIcon;
            Notify(Strings.BackupInProgress, ToolTipIcon.Info);
            await StopWebAsync();

            string text;
            var icon = MessageBoxIcon.Information;

            try {
                var path = await Task.Run(() => DatabaseBackup.Create(_paths.DatabasePath, folder));
                _logger.Information("Database backed up to {Path}.", path);
                text = string.Format(CultureInfo.CurrentCulture, Strings.BackupSucceeded, path);
            }
            catch (Exception exception) {
                _logger.Error(exception, "Could not back up the database.");
                text = Strings.BackupFailed;
                icon = MessageBoxIcon.Error;
            }

            if (wasRunning) {
                try {
                    await _webProcess.GetUrlAsync();
                    restarted = true;
                    text += "\n\n" + Strings.BackupPagesReopen;
                }
                catch (Exception exception) {
                    _logger.Error(exception, "Could not start the Web again after the backup.");
                    text += "\n\n" + Strings.BackupWebNotRestarted;
                }
            }

            _desktop.ShowMessage(text, icon);
        }
        catch (Exception exception) {
            _logger.Error(exception, "Could not back up the database.");
            _desktop.ShowMessage(Strings.BackupFailed, MessageBoxIcon.Error);
        }
        finally {
            menu.Enabled = true;
            _notifyIcon.Text = IdleText;
        }

        // The pages that were open point to the port of the Web that was stopped.
        if (restarted) {
            OpenWeb();
        }
    }

    // Event handler: nothing awaits it, so every failure ends here and is shown to the user.
    private async void OpenWeb() {
        // A backup is running: a double click still arrives, and the Web must stay stopped.
        if (!_notifyIcon.ContextMenuStrip!.Enabled) {
            return;
        }

        try {
            var url = await _webProcess.GetUrlAsync();

            // "Fechar" or a backup was chosen while the Web was starting: it is about to stop. The text of the icon, not
            // the menu: the menu is also disabled while the folder is asked, and after "Cancelar" the page must open.
            if (!_notifyIcon.Visible || _notifyIcon.Text != IdleText) {
                return;
            }

            _desktop.Open(url);
        }
        catch (Exception exception) {
            _logger.Error(exception, "Could not open InfoPhoenix.");
            Notify(Strings.TrayOpenFailed, ToolTipIcon.Error);
        }
    }

    private void OpenLog(string prefix) {
        try {
            var path = LogFiles.FindLatest(_paths.LogsDirectory, prefix);

            if (path is null) {
                _logger.Information("No log file with prefix {Prefix} to open.", prefix);
                Notify(Strings.TrayLogNotFound, ToolTipIcon.Info);

                return;
            }

            _desktop.Open(path);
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

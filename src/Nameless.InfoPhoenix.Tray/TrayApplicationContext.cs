using System.Drawing;
using System.Globalization;
using System.Net;
using Microsoft.Win32;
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
        menu.Items.Add(Strings.TrayBackup, image: null,
                       (_, _) => RunAlone(BackUpDatabaseAsync, Strings.BackupFailed, "Could not back up the database."));
        menu.Items.Add(Strings.TrayRestore, image: null,
                       (_, _) => RunAlone(RestoreDatabaseAsync, Strings.RestoreFailed, "Could not restore the database."));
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

        SystemEvents.SessionEnding += OnSessionEnding;
    }

    protected override void ExitThreadCore() {
        _notifyIcon.Visible = false;

        base.ExitThreadCore();
    }

    protected override void Dispose(bool disposing) {
        if (disposing) {
            // The event is static: without this, it would keep the context alive.
            SystemEvents.SessionEnding -= OnSessionEnding;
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

    // Also raised when the installer asks the Tray to close: without it, Windows waits 30 seconds for the Tray.
    private void OnSessionEnding(object sender, SessionEndingEventArgs e) {
        // Not when already closing, with the icon hidden: a second Close() could kill the Web during its clean exit.
        if (_notifyIcon.Visible) {
            Close();
        }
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

    // Event handler: nothing awaits it, so every failure ends here and is shown to the user. An operation returns
    // null when the user gave it up.
    private async void RunAlone(Func<Task<Outcome?>> operation, string failedText, string failedLog) {
        // Disables every item. It is also how the double click knows that an operation is running.
        var menu = _notifyIcon.ContextMenuStrip!;
        menu.Enabled = false;
        var openPage = false;

        try {
            if (UndoUnfinishedRestore() && await operation() is { } outcome) {
                _desktop.ShowMessage(outcome.Text, outcome.Icon);
                openPage = outcome.OpenPage;
            }
        }
        catch (Exception exception) {
            _logger.Error(exception, failedLog);
            _desktop.ShowMessage(failedText, MessageBoxIcon.Error);
        }
        finally {
            menu.Enabled = true;
            _notifyIcon.Text = IdleText;
        }

        if (openPage) {
            OpenWeb();
        }
    }

    // False: the previous database is not back yet, and the Web must not start on the new one.
    private bool UndoUnfinishedRestore() {
        try {
            if (DatabaseRestore.Undo(_paths.DatabasePath, _logger)) {
                _logger.Warning("An unfinished restore was undone.");
                _desktop.ShowMessage(Strings.RestoreUndone, MessageBoxIcon.Information);
            }

            return true;
        }
        catch (Exception exception) {
            _logger.Error(exception, "Could not undo the unfinished restore of {Path}.", _paths.DatabasePath);
            _desktop.ShowMessage(Strings.RestoreUndoFailed, MessageBoxIcon.Error);

            return false;
        }
    }

    // Starts the Web again if it was running, and says in the message what became of its pages.
    private async Task<Outcome> RestartWebAsync(bool wasRunning, string text, MessageBoxIcon icon, string operation) {
        if (!wasRunning) {
            return new Outcome(text, icon, OpenPage: false);
        }

        try {
            await _webProcess.GetUrlAsync();

            // The pages that were open point to the port of the Web that was stopped.
            return new Outcome(text + "\n\n" + Strings.BackupPagesReopen, icon, OpenPage: true);
        }
        catch (Exception exception) {
            _logger.Error(exception, "Could not start the Web again after the {Operation:l}.", operation);

            return new Outcome(text + "\n\n" + Strings.BackupWebNotRestarted, icon, OpenPage: false);
        }
    }

    private async Task<Outcome?> BackUpDatabaseAsync() {
        if (!File.Exists(_paths.DatabasePath)) {
            return new Outcome(Strings.BackupNothingToBackUp, MessageBoxIcon.Information, OpenPage: false);
        }

        // The dialog opens in "Documentos" when its initial folder does not exist.
        Directory.CreateDirectory(_paths.BackupsDirectory);
        var folder = _desktop.ChooseFolder(Strings.BackupChooseFolder, _paths.BackupsDirectory);

        if (folder is null) {
            return null;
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

        return await RestartWebAsync(wasRunning, text, icon, "backup");
    }

    // The order of the steps is what keeps the previous database: see docs/plans/66-tray-restore.md.
    private async Task<Outcome?> RestoreDatabaseAsync() {
        Directory.CreateDirectory(_paths.BackupsDirectory);
        var backup = _desktop.ChooseFile(Strings.RestoreChooseFile, Strings.RestoreFileFilter, _paths.BackupsDirectory);

        if (backup is null
            || !_desktop.Confirm(string.Format(CultureInfo.CurrentCulture, Strings.RestoreConfirm, backup))) {
            return null;
        }

        var wasRunning = _webProcess.IsRunning;
        var database = _paths.DatabasePath;
        _notifyIcon.Text = Strings.RestoreInProgressIcon;
        Notify(Strings.RestoreInProgress, ToolTipIcon.Info);
        _logger.Information("Restoring the database from {Path}.", backup);

        // With the Web still running: a file that cannot be used changes nothing.
        try {
            await Task.Run(() => DatabaseRestore.Prepare(backup, database));
        }
        catch (Exception exception) {
            _logger.Error(exception, "Could not use the backup {Path}.", backup);
            var reason = exception is InvalidDataException ? Strings.RestoreNotUsable : Strings.RestoreNotCopied;

            return new Outcome(reason, MessageBoxIcon.Error, OpenPage: false);
        }

        await StopWebAsync();

        try {
            if (File.Exists(database)) {
                Directory.CreateDirectory(_paths.BackupsDirectory);
                var saved = await Task.Run(() => DatabaseBackup.Create(database, _paths.BackupsDirectory));
                _logger.Information("Database saved to {Path} before the restore.", saved);
            }
        }
        catch (Exception exception) {
            _logger.Error(exception, "Could not save the database before the restore.");
            // Only the prepared copy: nothing was replaced.
            DatabaseRestore.Undo(database, _logger);

            return await RestartWebAsync(wasRunning, Strings.RestoreNotSaved, MessageBoxIcon.Error, "restore");
        }

        RestoredFiles? files = null;

        try {
            DatabaseRestore.Replace(database);
            await _webProcess.GetUrlAsync();
            files = await _webProcess.RestoreFilesAsync();
            DatabaseRestore.Complete(database);
        }
        catch (Exception exception) {
            _logger.Error(exception, "Could not restore the database from {Path}.", backup);
            await StopWebAsync();

            try {
                DatabaseRestore.Undo(database, _logger);
            }
            catch (Exception undoException) {
                _logger.Error(undoException, "Could not undo the unfinished restore of {Path}.", database);

                return new Outcome(Strings.RestoreUndoFailed, MessageBoxIcon.Error, OpenPage: false);
            }

            var reason = exception is HttpRequestException { StatusCode: HttpStatusCode.Conflict }
                ? Strings.RestoreNewerVersion
                : Strings.RestoreFailed;

            // The Web answered, so it had cleared the search index, which is not one of the files that come back.
            if (files is not null) {
                reason += "\n\n" + Strings.RestoreIndexAgain;
            }

            return await RestartWebAsync(wasRunning, reason, MessageBoxIcon.Error, "restore");
        }

        return Restored(files, wasRunning);
    }

    private Outcome Restored(RestoredFiles files, bool wasRunning) {
        _logger.Information("Database restored. Not recreated: {NotRecreated}. Without a copy: {WithoutCopy}.",
                            files.NotRecreated, files.WithoutCopy);
        var parts = new List<string> { Strings.RestoreSucceeded };
        var icon = MessageBoxIcon.Information;

        if (files.NotRecreated.Count > 0) {
            parts.Add(string.Format(CultureInfo.CurrentCulture, Strings.RestoreNotRecreated, Listed(files.NotRecreated)));
            icon = MessageBoxIcon.Warning;
        }

        if (files.WithoutCopy.Count > 0) {
            parts.Add(string.Format(CultureInfo.CurrentCulture, Strings.RestoreWithoutCopy, Listed(files.WithoutCopy)));
            icon = MessageBoxIcon.Warning;
        }

        if (wasRunning) {
            parts.Add(Strings.BackupPagesReopen);
        }

        return new Outcome(string.Join("\n\n", parts), icon, OpenPage: true);
    }

    // The first names only: a message box does not scroll.
    private static string Listed(IReadOnlyList<string> names) {
        const int Limit = 10;
        var lines = names.Take(Limit).Select(name => "• " + name).ToList();

        if (names.Count > Limit) {
            lines.Add(string.Format(CultureInfo.CurrentCulture, Strings.RestoreMore, names.Count - Limit));
        }

        return string.Join('\n', lines);
    }

    // Event handler: nothing awaits it, so every failure ends here and is shown to the user.
    private async void OpenWeb() {
        // An operation is running: a double click still arrives, and the Web must stay stopped.
        var menu = _notifyIcon.ContextMenuStrip!;

        if (!menu.Enabled) {
            return;
        }

        try {
            // Nothing else may start while a message of the undo is open.
            menu.Enabled = false;
            bool canStart;

            try {
                canStart = UndoUnfinishedRestore();
            }
            finally {
                menu.Enabled = true;
            }

            if (!canStart) {
                return;
            }

            var url = await _webProcess.GetUrlAsync();

            // "Fechar", a backup or a restore was chosen while the Web was starting: it is about to stop. The text of the icon, not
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
        _desktop.Notify(_notifyIcon, text, icon);
    }

    // What the user is told at the end of an operation, and whether a page opens after that.
    private sealed record Outcome(string Text, MessageBoxIcon Icon, bool OpenPage);
}

using System.Diagnostics;
using System.Drawing;
using Nameless.InfoPhoenix.App.Resources;
using Nameless.InfoPhoenix.App.Web;

namespace Nameless.InfoPhoenix.App.Tray;

/// <summary>
///     Windowless application context that owns the system tray icon and the Web process.
/// </summary>
internal sealed class TrayApplicationContext : ApplicationContext {
    private const string IconResourceName = "Nameless.InfoPhoenix.App.application.ico";

    private readonly NotifyIcon _notifyIcon;
    private readonly WebProcess _webProcess;

    public TrayApplicationContext(string webPath) {
        _webProcess = new WebProcess(webPath);

        var menu = new ContextMenuStrip();
        menu.Items.Add(Strings.TrayOpen, image: null, (_, _) => OpenWeb());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", image: null, (_, _) => ExitThread());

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

    // Event handler: nothing awaits it, so every failure ends here and is shown to the user.
    private async void OpenWeb() {
        try {
            var url = await _webProcess.GetUrlAsync();

            using var browser = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception) {
            _notifyIcon.ShowBalloonTip(timeout: 5000, "InfoPhoenix", Strings.TrayOpenFailed, ToolTipIcon.Error);
        }
    }
}

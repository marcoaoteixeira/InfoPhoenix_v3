using System.Drawing;

namespace Nameless.InfoPhoenix.App.Tray;

/// <summary>
///     Windowless application context that owns the system tray icon.
/// </summary>
internal sealed class TrayApplicationContext : ApplicationContext {
    private const string IconResourceName = "Nameless.InfoPhoenix.App.application.ico";

    private readonly NotifyIcon _notifyIcon;

    public TrayApplicationContext() {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Exit", image: null, (_, _) => ExitThread());

        _notifyIcon = new NotifyIcon {
            Icon = LoadIcon(),
            Text = "InfoPhoenix",
            ContextMenuStrip = menu,
            Visible = true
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
        }

        base.Dispose(disposing);
    }

    private static Icon LoadIcon() {
        using var stream = typeof(TrayApplicationContext).Assembly.GetManifestResourceStream(IconResourceName)
                           ?? throw new InvalidOperationException($"Embedded resource '{IconResourceName}' not found.");

        return new Icon(stream);
    }
}

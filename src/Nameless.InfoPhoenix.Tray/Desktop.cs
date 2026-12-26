using System.Diagnostics;

namespace Nameless.InfoPhoenix.Tray;

/// <inheritdoc />
internal sealed class Desktop : IDesktop {
    /// <inheritdoc />
    public string? ChooseFolder(string title, string initialFolder) {
        // InitialDirectory, not SelectedPath, which opens the folder above.
        using var dialog = new FolderBrowserDialog {
            Description = title,
            UseDescriptionForTitle = true,
            InitialDirectory = initialFolder
        };

        return dialog.ShowDialog() == DialogResult.OK ? dialog.SelectedPath : null;
    }

    /// <inheritdoc />
    public string? ChooseFile(string title, string filter, string initialFolder) {
        using var dialog = new OpenFileDialog {
            Title = title,
            Filter = filter,
            InitialDirectory = initialFolder,
            RestoreDirectory = true
        };

        return dialog.ShowDialog() == DialogResult.OK ? dialog.FileName : null;
    }

    /// <inheritdoc />
    public bool Confirm(string text) {
        // Topmost, as ShowMessage. "Cancelar" is the default button: Enter changes nothing.
        using var owner = new Form { TopMost = true };

        return MessageBox.Show(owner, text, "InfoPhoenix", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning,
                               MessageBoxDefaultButton.Button2) == DialogResult.OK;
    }

    /// <inheritdoc />
    public void ShowMessage(string text, MessageBoxIcon icon) {
        // Without a topmost owner it can open behind other windows: the click was long ago.
        using var owner = new Form { TopMost = true };

        MessageBox.Show(owner, text, "InfoPhoenix", MessageBoxButtons.OK, icon);
    }

    /// <inheritdoc />
    public void Notify(NotifyIcon icon, string text, ToolTipIcon kind) {
        icon.ShowBalloonTip(timeout: 5000, "InfoPhoenix", text, kind);
    }

    /// <inheritdoc />
    public void Open(string target) {
        using var program = Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
    }
}

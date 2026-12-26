namespace Nameless.InfoPhoenix.Tray;

/// <summary>
///     What the Tray shows to the user or opens on the desktop. A seam, so tests show no dialog and start no program.
/// </summary>
internal interface IDesktop {
    /// <summary>
    ///     Asks for a folder; <c>null</c> when the user cancels.
    /// </summary>
    string? ChooseFolder(string title, string initialFolder);

    /// <summary>
    ///     Shows a message in front of the other windows and waits until it is closed.
    /// </summary>
    void ShowMessage(string text, MessageBoxIcon icon);

    /// <summary>
    ///     Shows a balloon of the tray icon.
    /// </summary>
    void Notify(NotifyIcon icon, string text, ToolTipIcon kind);

    /// <summary>
    ///     Opens a URL or a file with the program the user chose for it.
    /// </summary>
    void Open(string target);
}

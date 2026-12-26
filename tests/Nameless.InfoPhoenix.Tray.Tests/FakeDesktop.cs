namespace Nameless.InfoPhoenix.Tray;

/// <summary>
///     Records what the Tray asks of the desktop; nothing is shown or started.
/// </summary>
internal sealed class FakeDesktop : IDesktop {
    public Func<string, string?> ChooseFolderResult { get; set; } = _ => null;

    public Func<string?> ChooseFileResult { get; set; } = () => null;

    public Func<string, bool> ConfirmResult { get; set; } = _ => false;

    public List<(string Title, string Filter, string InitialFolder)> FileRequests { get; } = [];

    public Action OnShowMessage { get; set; } = () => { };

    public List<(string Title, string InitialFolder)> FolderRequests { get; } = [];

    public List<(string Text, MessageBoxIcon Icon)> Messages { get; } = [];

    public List<string> Opened { get; } = [];

    public List<(string Text, ToolTipIcon Kind)> Balloons { get; } = [];

    public string? ChooseFolder(string title, string initialFolder) {
        FolderRequests.Add((title, initialFolder));

        return ChooseFolderResult(initialFolder);
    }

    public string? ChooseFile(string title, string filter, string initialFolder) {
        FileRequests.Add((title, filter, initialFolder));

        return ChooseFileResult();
    }

    public bool Confirm(string text) {
        return ConfirmResult(text.ReplaceLineEndings("\n"));
    }

    public void ShowMessage(string text, MessageBoxIcon icon) {
        // The resx keeps the line breaks of the checkout.
        Messages.Add((text.ReplaceLineEndings("\n"), icon));
        OnShowMessage();
    }

    public void Notify(NotifyIcon icon, string text, ToolTipIcon kind) {
        Balloons.Add((text, kind));
    }

    public void Open(string target) {
        Opened.Add(target);
    }
}

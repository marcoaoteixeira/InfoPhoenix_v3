using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Office.Core;
using Microsoft.Office.Interop.Word;

namespace Nameless.InfoPhoenix.Web.Documents;

/// <summary>
///     The hidden Microsoft Word of InfoPhoenix. It starts with the first document, there is never more than one, and it
///     ends with <see cref="Close" /> or, at the latest, with this process.
/// </summary>
/// <remarks>
///     Windows may open a document that the user double-clicks in this same Word. From then on that Word belongs to the
///     user: it is let go, never closed, and the next document starts another one.
/// </remarks>
public sealed class WordApplication : IDisposable {
    private const string WrongPassword = "InfoPhoenix";
    private static readonly TimeSpan QuitLimit = TimeSpan.FromSeconds(10);

    private Instance? _instance;

    /// <summary>
    ///     The id of the Word process in use; for tests.
    /// </summary>
    internal int? ProcessId => _instance?.Process.Id;

    /// <summary>
    ///     What ends Word when this process dies; for tests.
    /// </summary>
    internal KillOnCloseJob? Job => _instance?.Job;

    /// <summary>
    ///     Opens a document as read-only, returns its text, also of headers, footers and notes, and closes it. Throws
    ///     when Word is not installed or cannot read the file.
    /// </summary>
    public string Read(string path) {
        if (_instance is not null && (_instance.Process.HasExited || IsUsedByTheUser(_instance))) {
            LetGo(_instance);
        }

        _instance ??= Start();

        // With a wrong password a protected document fails, instead of waiting for an answer in a hidden window.
        var document = _instance.Word.Documents.Open(path, ConfirmConversions: false, ReadOnly: true, AddToRecentFiles: false,
                                                     PasswordDocument: WrongPassword, Visible: false, NoEncodingDialog: true);

        try {
            // Word opens anything it does not know as plain text: a corrupt file would be indexed as garbage.
            if ((WdSaveFormat)document.SaveFormat is WdSaveFormat.wdFormatText or WdSaveFormat.wdFormatUnicodeText) {
                throw new InvalidDataException("The file is not a Word or RTF document.");
            }

            var text = new List<string>();

            foreach (Microsoft.Office.Interop.Word.Range story in document.StoryRanges) {
                for (var range = story; range is not null; range = range.NextStoryRange) {
                    text.Add(range.Text);
                }
            }

            return string.Join('\n', text);
        }
        finally {
            document.Close(SaveChanges: false);
        }
    }

    /// <summary>
    ///     Closes Word, if it is open. Never throws because of Word.
    /// </summary>
    public void Close() {
        if (_instance is not { } instance) {
            return;
        }

        if (IsUsedByTheUser(instance)) {
            LetGo(instance);

            return;
        }

        _instance = null;

        try {
            instance.Word.Quit(SaveChanges: false);
            instance.Process.WaitForExit(QuitLimit);
        }
        catch (Exception) {
            // Word is gone or does not answer; the job ends it.
        }

        instance.Job.Dispose();
        instance.Process.Dispose();
    }

    public void Dispose() {
        Close();
    }

    private static Instance Start() {
        var word = new Application();

        try {
            // Word does not tell its process id, so find its window by a unique title.
            var title = $"InfoPhoenix {Guid.NewGuid()}";
            word.Caption = title;
            _ = GetWindowThreadProcessId(FindWindow(className: null, title), out var processId);
            word.Caption = string.Empty;

            word.DisplayAlerts = WdAlertLevel.wdAlertsNone;
            word.AutomationSecurity = MsoAutomationSecurity.msoAutomationSecurityForceDisable; // no macros

            var process = Process.GetProcessById(processId);

            return new Instance(word, process, new KillOnCloseJob(process));
        }
        catch {
            word.Quit(SaveChanges: false);

            throw;
        }
    }

    // Our Word has no visible window, so a visible one has a document of the user.
    private static bool IsUsedByTheUser(Instance instance) {
        instance.Process.Refresh();

        return !instance.Process.HasExited && instance.Process.MainWindowHandle != IntPtr.Zero;
    }

    private void LetGo(Instance instance) {
        _instance = null;
        instance.Job.LetGo();
        instance.Job.Dispose();
        instance.Process.Dispose();

        try {
            instance.Word.DisplayAlerts = WdAlertLevel.wdAlertsAll;
            instance.Word.AutomationSecurity = MsoAutomationSecurity.msoAutomationSecurityByUI;
        }
        catch (Exception) {
            // Already closed, or busy with the user.
        }

        if (OperatingSystem.IsWindows()) { // always; the analyzer wants to know
            Marshal.FinalReleaseComObject(instance.Word);
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string? className, string title);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out int processId);

    private sealed record Instance(Application Word, Process Process, KillOnCloseJob Job);
}

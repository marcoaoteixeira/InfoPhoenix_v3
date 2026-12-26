using System.Diagnostics;

namespace Nameless.InfoPhoenix.Web.Documents;

/// <summary>
///     The file behind an indexed document.
/// </summary>
public static class OriginalFile {
    /// <summary>
    ///     Compares the file on disk with the modified date it had when it was indexed.
    /// </summary>
    public static OriginalFileStatus GetStatus(string path, DateTimeOffset indexedModifiedAt) {
        var file = new FileInfo(path);

        if (!file.Exists) {
            return OriginalFileStatus.Missing;
        }

        return indexedModifiedAt == file.LastWriteTimeUtc ? OriginalFileStatus.Unchanged : OriginalFileStatus.Changed;
    }

    /// <summary>
    ///     Opens the file in the program Windows uses for it.
    /// </summary>
    /// <remarks>
    ///     Through Explorer, so that the program is not a child of this process: the Tray ends the children of the
    ///     Web when it stops, and the user would lose what was not saved.
    /// </remarks>
    public static void Open(string path) {
        using var explorer = Process.Start("explorer.exe", $"\"{path}\"");
    }
}

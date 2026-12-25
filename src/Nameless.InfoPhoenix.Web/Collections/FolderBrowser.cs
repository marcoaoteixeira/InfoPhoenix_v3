namespace Nameless.InfoPhoenix.Web.Collections;

/// <summary>
///     File system lookups behind the folder picker. The Web process runs on the user's own machine, so it browses the local disks directly.
/// </summary>
public static class FolderBrowser {
    private static readonly EnumerationOptions VisibleOnly = new() {
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.Hidden | FileAttributes.System
    };

    /// <summary>
    ///     Lists the root folders of the drives that are ready, sorted.
    /// </summary>
    public static IReadOnlyList<string> GetDrives() => DriveInfo.GetDrives()
        .Where(drive => drive.IsReady)
        .Select(drive => drive.RootDirectory.FullName)
        .Order(StringComparer.OrdinalIgnoreCase)
        .ToList();

    /// <summary>
    ///     Lists the visible subfolders of <paramref name="path" /> as full paths, sorted by name.
    ///     Returns an empty list when the path is missing, is a file or cannot be read.
    /// </summary>
    public static IReadOnlyList<string> GetSubfolders(string path) {
        try {
            return Directory.EnumerateDirectories(path, "*", VisibleOnly)
                .Order(StringComparer.OrdinalIgnoreCase)
                .ToList();
        } catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or ArgumentException) {
            return [];
        }
    }

    /// <summary>
    ///     Gets the parent of <paramref name="path" />, or <see langword="null" /> when it is a drive root.
    /// </summary>
    public static string? GetParent(string path) => Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(path));

    /// <summary>
    ///     Gets the last part of <paramref name="path" />: empty for a drive root or no path.
    /// </summary>
    public static string GetName(string? path) => Path.GetFileName(Path.TrimEndingDirectorySeparator(path?.Trim() ?? string.Empty));

    /// <summary>
    ///     Normalizes <paramref name="value" /> when it is a fully qualified, existing folder; otherwise returns <see langword="null" />.
    /// </summary>
    public static string? ResolveStart(string? value) {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed)) {
            return null;
        }

        try {
            if (!Path.IsPathFullyQualified(trimmed) || !Directory.Exists(trimmed)) {
                return null;
            }

            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(trimmed));
        } catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException) {
            return null;
        }
    }
}

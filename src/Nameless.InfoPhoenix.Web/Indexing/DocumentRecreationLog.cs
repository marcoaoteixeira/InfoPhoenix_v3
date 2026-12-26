namespace Nameless.InfoPhoenix.Web.Indexing;

/// <summary>
///     Source-generated log messages of <see cref="DocumentRecreation" />. Paths are logged, document content never.
/// </summary>
internal static partial class DocumentRecreationLog {
    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not recreate {FilePath}.")]
    public static partial void LogNotRecreated(this ILogger<DocumentRecreation> logger, Exception exception, string filePath);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not delete {FilePath}.")]
    public static partial void LogNotDeleted(this ILogger<DocumentRecreation> logger, Exception exception, string filePath);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The folder {DirectoryPath} is not a full path.")]
    public static partial void LogFolderNotFullPath(this ILogger<DocumentRecreation> logger, string directoryPath);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not delete the temporary file {FilePath}.")]
    public static partial void LogTemporaryFileLeft(this ILogger<DocumentRecreation> logger, Exception exception, string filePath);
}

namespace Nameless.InfoPhoenix.Web.Indexing;

/// <summary>
///     Source-generated log messages of <see cref="IndexingService" />. Paths are logged, document text never.
/// </summary>
internal static partial class IndexingLog {
    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not read the text of {FilePath}.")]
    public static partial void LogUnreadableFile(this ILogger logger, Exception exception, string filePath);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not store a copy of {FilePath}.")]
    public static partial void LogUncopiedFile(this ILogger logger, Exception exception, string filePath);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not list the folder {DirectoryPath}.")]
    public static partial void LogFolderUnavailable(this ILogger logger, Exception exception, string directoryPath);

    [LoggerMessage(Level = LogLevel.Error, Message = "Indexing of collection {CollectionId} failed.")]
    public static partial void LogRunFailed(this ILogger logger, Exception exception, Guid collectionId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Could not remove collection {CollectionId} from the index.")]
    public static partial void LogRemovalFailed(this ILogger logger, Exception exception, Guid collectionId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Indexing ended: {Result}")]
    public static partial void LogRunEnded(this ILogger logger, IndexingResult result);
}

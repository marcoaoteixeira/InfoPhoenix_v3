namespace Nameless.InfoPhoenix.Web.Components.Pages;

/// <summary>
///     Source-generated log messages for the Document page. The search text is never logged.
/// </summary>
internal static partial class DocumentLog {
    [LoggerMessage(Level = LogLevel.Error, Message = "Could not open the document {DocumentId}.")]
    public static partial void LogDocumentFailure(this ILogger logger, Exception exception, Guid documentId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Could not open the original file of the document {DocumentId}.")]
    public static partial void LogOpenFileFailure(this ILogger logger, Exception exception, Guid documentId);

    [LoggerMessage(Level = LogLevel.Error, Message = "The script of the page failed for the document {DocumentId}.")]
    public static partial void LogDocumentScriptFailure(this ILogger logger, Exception exception, Guid documentId);
}

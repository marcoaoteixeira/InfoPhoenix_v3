namespace Nameless.InfoPhoenix.Web.Components.Pages;

/// <summary>
///     Source-generated log messages for the Collections page (kept outside the Razor file, which has no code-behind).
/// </summary>
internal static partial class CollectionsLog {
    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to save the collection order.")]
    public static partial void LogReorderFailure(this ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to read the last indexing date.")]
    public static partial void LogDateRefreshFailure(this ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to look at the folder of collection {CollectionId}.")]
    public static partial void LogPreviewFailure(this ILogger logger, Exception exception, Guid collectionId);
}

namespace Nameless.InfoPhoenix.Web.Indexing;

/// <summary>
///     Why a run did not start, or did not finish.
/// </summary>
public enum IndexingError {
    AlreadyRunning,
    CollectionNotFound,
    FolderUnavailable,
    Unexpected
}

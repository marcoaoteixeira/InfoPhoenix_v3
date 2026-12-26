namespace Nameless.InfoPhoenix.Web.Indexing;

/// <summary>
///     The run in progress. <see cref="Total" /> is 0 while the folder is being compared; after that, it is the number
///     of files to index. A recreation counts the documents replaced, after it prepared all of them.
/// </summary>
public sealed record IndexingProgress(Guid CollectionId, int Done, int Total, bool IsRecreation = false);

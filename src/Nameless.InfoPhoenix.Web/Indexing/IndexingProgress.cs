namespace Nameless.InfoPhoenix.Web.Indexing;

/// <summary>
///     The run in progress. <see cref="Total" /> is 0 while the folder is being compared; after that, it is the number
///     of files to index.
/// </summary>
public sealed record IndexingProgress(Guid CollectionId, int Done, int Total);

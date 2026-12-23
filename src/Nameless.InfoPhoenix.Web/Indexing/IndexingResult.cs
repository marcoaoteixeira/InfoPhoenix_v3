namespace Nameless.InfoPhoenix.Web.Indexing;

/// <summary>
///     The summary of a run. The counts are zero when there is an <see cref="Error" />.
/// </summary>
public sealed record IndexingResult(Guid CollectionId) {
    public IndexingError? Error { get; init; }

    public bool Cancelled { get; init; }

    public int Indexed { get; init; }

    /// <summary>
    ///     Documents whose file is no longer in the folder.
    /// </summary>
    public int Removed { get; init; }

    public int Skipped { get; init; }

    public int Failed { get; init; }

    /// <summary>
    ///     Files of types that have no reader.
    /// </summary>
    public int Unsupported { get; init; }
}

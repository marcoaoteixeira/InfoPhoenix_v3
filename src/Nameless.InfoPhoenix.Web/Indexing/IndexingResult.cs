namespace Nameless.InfoPhoenix.Web.Indexing;

/// <summary>
///     The summary of a run. The counts are zero when there is an <see cref="Error" />.
/// </summary>
public sealed record IndexingResult(Guid CollectionId) {
    public IndexingError? Error { get; init; }

    public bool Cancelled { get; init; }

    /// <summary>
    ///     Set when the run was "Recriar documentos"; the rest is then empty.
    /// </summary>
    public RecreationResult? Recreation { get; init; }

    /// <summary>
    ///     Files whose text was read and copy stored.
    /// </summary>
    public int Indexed { get; init; }

    /// <summary>
    ///     Documents whose file is no longer in the folder.
    /// </summary>
    public int Removed { get; init; }

    /// <summary>
    ///     Files with no new text to read; the run may have stored their copy.
    /// </summary>
    public int Skipped { get; init; }

    /// <summary>
    ///     Files whose text could not be read, or whose copy could not be stored.
    /// </summary>
    public int Failed { get; init; }

    /// <summary>
    ///     Files of types that have no reader.
    /// </summary>
    public int Unsupported { get; init; }
}

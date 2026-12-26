namespace Nameless.InfoPhoenix.Web.Documents;

/// <summary>
///     A file of a collection and when it was indexed.
/// </summary>
public sealed class DocumentFile {
    public Guid Id { get; set; }

    public Guid CollectionId { get; set; }

    /// <summary>
    ///     Name of the file in the folder of the collection, without the path.
    /// </summary>
    public required string FileName { get; set; }

    /// <summary>
    ///     <see cref="FileName" /> in upper case, so that the database can refuse the same file twice. SQLite itself
    ///     ignores case only in unaccented letters.
    /// </summary>
    public string FileNameKey {
        get => FileName.ToUpperInvariant();
        private set { } // EF Core maps only properties with a setter.
    }

    /// <summary>
    ///     When the file was last modified (UTC).
    /// </summary>
    public DateTimeOffset FileModifiedAt { get; set; }

    /// <summary>
    ///     When the file was last indexed (UTC); <see langword="null" /> until indexed.
    /// </summary>
    public DateTimeOffset? LastIndexedAt { get; set; }
}

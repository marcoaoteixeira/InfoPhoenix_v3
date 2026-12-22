namespace Nameless.InfoPhoenix.Web.Collections;

/// <summary>
///     A folder of documents the user wants indexed and searched.
/// </summary>
public sealed class Collection {
    public Guid Id { get; set; }

    public required string Name { get; set; }

    public required string DirectoryPath { get; set; }

    /// <summary>
    ///     Display order among collections.
    /// </summary>
    public int Position { get; set; }

    /// <summary>
    ///     When the collection was last indexed (UTC); <see langword="null"/> if never.
    /// </summary>
    public DateTimeOffset? LastIndexedAt { get; set; }
}

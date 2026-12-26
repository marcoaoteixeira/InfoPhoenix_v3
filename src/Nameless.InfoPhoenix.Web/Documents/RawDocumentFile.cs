using System.IO.Compression;

namespace Nameless.InfoPhoenix.Web.Documents;

/// <summary>
///     The stored copy of the file of a document.
/// </summary>
public sealed class RawDocumentFile {
    public Guid DocumentId { get; set; }

    /// <summary>
    ///     When the file that was copied was last modified (UTC).
    /// </summary>
    public DateTimeOffset FileModifiedAt { get; set; }

    /// <summary>
    ///     The file, compressed with GZip. Keep it the last property, and so the last column: SQLite reads through the
    ///     content to reach a column after it.
    /// </summary>
    public required byte[] Content { get; set; }

    /// <summary>
    ///     Makes a copy of a file, also of one that another program holds open to write. The date is the one
    ///     <paramref name="file" /> already has, so a file that changes meanwhile is copied again.
    /// </summary>
    public static async Task<RawDocumentFile> ReadAsync(Guid documentId, FileInfo file, CancellationToken cancellationToken) {
        ArgumentNullException.ThrowIfNull(file);

        var modifiedAt = file.LastWriteTimeUtc;
        using var content = new MemoryStream();

        await using (var source = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        await using (var compressed = new GZipStream(content, CompressionLevel.Optimal, leaveOpen: true)) {
            await source.CopyToAsync(compressed, cancellationToken);
        }

        return new RawDocumentFile { DocumentId = documentId, FileModifiedAt = modifiedAt, Content = content.ToArray() };
    }

    /// <summary>
    ///     Writes the file back, with the bytes and the modified date that were copied. Replaces a file that is there.
    /// </summary>
    public async Task WriteToAsync(string path, CancellationToken cancellationToken) {
        await using (var target = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
        await using (var compressed = new GZipStream(new MemoryStream(Content), CompressionMode.Decompress)) {
            await compressed.CopyToAsync(target, cancellationToken);
        }

        // After the close, or the write would set the date of now.
        File.SetLastWriteTimeUtc(path, FileModifiedAt.UtcDateTime);
    }
}

using Microsoft.EntityFrameworkCore;
using Nameless.InfoPhoenix.Web.Data;

namespace Nameless.InfoPhoenix.Web.Documents;

/// <summary>
///     Reads and writes the document rows. Each call uses its own short-lived <see cref="InfoPhoenixDbContext" />.
/// </summary>
public sealed class DocumentStore(IDbContextFactory<InfoPhoenixDbContext> dbFactory) {
    /// <summary>
    ///     Lists the documents of a collection, in no particular order.
    /// </summary>
    public async Task<IReadOnlyList<DocumentFile>> ListAsync(Guid collectionId, CancellationToken cancellationToken = default) {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);

        return await db.Documents.AsNoTracking().Where(document => document.CollectionId == collectionId).ToListAsync(cancellationToken);
    }

    /// <summary>
    ///     The document with this id, the name of its collection and the full path of its file; <see langword="null" />
    ///     when there is no row.
    /// </summary>
    public async Task<(DocumentFile File, string CollectionName, string FilePath)?> FindAsync(Guid id, CancellationToken cancellationToken = default) {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);

        var row = await db.Documents.AsNoTracking().Where(document => document.Id == id)
                          .Join(db.Collections, document => document.CollectionId, collection => collection.Id,
                                (document, collection) => new { File = document, collection.Name, collection.DirectoryPath })
                          .SingleOrDefaultAsync(cancellationToken);

        return row is null ? null : (row.File, row.Name, Path.Combine(row.DirectoryPath, row.File.FileName));
    }

    /// <summary>
    ///     For each document of a collection that has a copy, the modified date of the copied file.
    /// </summary>
    public async Task<IReadOnlyDictionary<Guid, DateTimeOffset>> ListCopyDatesAsync(Guid collectionId,
                                                                                  CancellationToken cancellationToken = default) {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);

        return await db.Documents.Where(document => document.CollectionId == collectionId)
                       .Join(db.RawDocuments, document => document.Id, copy => copy.DocumentId,
                             (_, copy) => new { copy.DocumentId, copy.FileModifiedAt })
                       .ToDictionaryAsync(row => row.DocumentId, row => row.FileModifiedAt, cancellationToken);
    }

    /// <summary>
    ///     The stored copy of a document; <see langword="null" /> when there is none.
    /// </summary>
    public async Task<RawDocumentFile?> FindCopyAsync(Guid documentId, CancellationToken cancellationToken = default) {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);

        return await db.RawDocuments.AsNoTracking().SingleOrDefaultAsync(copy => copy.DocumentId == documentId, cancellationToken);
    }

    /// <summary>
    ///     Adds the copy of a document, or replaces the one there.
    /// </summary>
    public async Task SaveCopyAsync(RawDocumentFile copy, CancellationToken cancellationToken = default) {
        ArgumentNullException.ThrowIfNull(copy);

        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);

        var exists = await db.RawDocuments.AnyAsync(other => other.DocumentId == copy.DocumentId, cancellationToken);
        db.Entry(copy).State = exists ? EntityState.Modified : EntityState.Added;
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    ///     The collection name of each of these documents; ids without a row are left out.
    /// </summary>
    public async Task<IReadOnlyDictionary<Guid, string>> ListCollectionNamesAsync(IEnumerable<Guid> ids,
                                                                                 CancellationToken cancellationToken = default) {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);

        return await db.Documents.Where(document => ids.Contains(document.Id))
                       .Join(db.Collections, document => document.CollectionId, collection => collection.Id,
                             (document, collection) => new { document.Id, collection.Name })
                       .ToDictionaryAsync(row => row.Id, row => row.Name, cancellationToken);
    }

    /// <summary>
    ///     Adds all the documents, or none of them.
    /// </summary>
    public async Task AddAsync(IEnumerable<DocumentFile> documents, CancellationToken cancellationToken = default) {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);

        db.Documents.AddRange(documents);
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    ///     Updates all the documents, or none of them.
    /// </summary>
    public async Task UpdateAsync(IEnumerable<DocumentFile> documents, CancellationToken cancellationToken = default) {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);

        db.Documents.UpdateRange(documents);
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    ///     Removes the rows with these ids; the files are never touched.
    /// </summary>
    public async Task RemoveAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default) {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);

        // One parameter for all the ids: one each would exceed the SQLite limit of 32,766.
        await db.Documents.Where(document => EF.Parameter(ids).Contains(document.Id)).ExecuteDeleteAsync(cancellationToken);
    }
}

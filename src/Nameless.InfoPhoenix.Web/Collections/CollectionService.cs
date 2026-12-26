using Nameless.InfoPhoenix.Web.Indexing;

namespace Nameless.InfoPhoenix.Web.Collections;

/// <summary>
///     Collection rules: validation, normalization and positioning. Expected failures are returned as
///     <see cref="CollectionError" /> codes, never thrown.
/// </summary>
public sealed class CollectionService(CollectionStore store, IndexingService indexing) {
    public Task<IReadOnlyList<Collection>> ListAsync(CancellationToken cancellationToken = default) {
        return store.ListAsync(cancellationToken);
    }

    public Task<Collection?> GetAsync(Guid id, CancellationToken cancellationToken = default) {
        return store.GetAsync(id, cancellationToken);
    }

    public async Task<CollectionResult> CreateAsync(string? name, string? directoryPath, CancellationToken cancellationToken = default) {
        var existing = await store.ListAsync(cancellationToken);
        var (errors, cleanName, fullPath) = Validate(name, directoryPath, existing, ignoreId: null);

        if (errors.Count > 0) {
            return CollectionResult.Failure([.. errors]);
        }

        var collection = new Collection {
            Id = Guid.NewGuid(),
            Name = cleanName,
            DirectoryPath = fullPath,
            Position = existing.Count == 0 ? 0 : existing.Max(item => item.Position) + 1
        };

        await store.AddAsync(collection, cancellationToken);

        return CollectionResult.Success(collection);
    }

    public async Task<CollectionResult> UpdateAsync(Guid id, string? name, string? directoryPath, CancellationToken cancellationToken = default) {
        var existing = await store.ListAsync(cancellationToken);
        var current = existing.FirstOrDefault(item => item.Id == id);

        if (current is null) {
            return CollectionResult.Failure(CollectionError.NotFound);
        }

        var (errors, cleanName, fullPath) = Validate(name, directoryPath, existing, ignoreId: id);

        if (errors.Count > 0) {
            return CollectionResult.Failure([.. errors]);
        }

        // Another folder has other documents. Windows paths ignore case, so a change only in case is the same folder.
        if (!string.Equals(current.DirectoryPath, fullPath, StringComparison.OrdinalIgnoreCase)) {
            // The documents stay until the next run, which matches them to the new folder. Only the run and its
            // message are about the old one.
            await indexing.StopAsync(id);
            indexing.Dismiss(id);
            // A run that ended while being stopped has just saved it.
            current.LastIndexedAt = (await store.GetAsync(id, cancellationToken))?.LastIndexedAt;
        }

        // Position is kept as loaded.
        current.Name = cleanName;
        current.DirectoryPath = fullPath;

        await store.UpdateAsync(current, cancellationToken);

        return CollectionResult.Success(current);
    }

    /// <summary>
    ///     Removes the collection, its documents and their index entries, stopping its indexing first; the folder and
    ///     its files are never touched.
    /// </summary>
    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default) {
        await indexing.RemoveCollectionAsync(id);

        return await store.DeleteAsync(id, cancellationToken);
    }

    /// <summary>
    ///     Saves a new order. <see langword="false" /> when <paramref name="orderedIds" /> is not exactly the stored set.
    /// </summary>
    public Task<bool> ReorderAsync(IReadOnlyList<Guid> orderedIds, CancellationToken cancellationToken = default) {
        return store.ReorderAsync(orderedIds, cancellationToken);
    }

    private static (List<CollectionError> Errors, string Name, string Path) Validate(
        string? name, string? directoryPath, IReadOnlyList<Collection> existing, Guid? ignoreId) {
        var others = existing.Where(item => item.Id != ignoreId).ToList();
        var errors = new List<CollectionError>();

        var cleanName = name?.Trim() ?? string.Empty;

        if (cleanName.Length == 0) {
            errors.Add(CollectionError.NameRequired);
        } else if (others.Any(item => string.Equals(item.Name, cleanName, StringComparison.OrdinalIgnoreCase))) {
            errors.Add(CollectionError.NameTaken);
        }

        var fullPath = string.Empty;
        var rawPath = directoryPath?.Trim() ?? string.Empty;

        if (rawPath.Length == 0) {
            errors.Add(CollectionError.PathRequired);
        } else if (rawPath.Contains('\0') || !Path.IsPathFullyQualified(rawPath)) {
            errors.Add(CollectionError.PathInvalid);
        } else {
            fullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(rawPath));

            if (!Directory.Exists(fullPath)) {
                errors.Add(CollectionError.PathNotFound);
            } else if (others.Any(item => string.Equals(item.DirectoryPath, fullPath, StringComparison.OrdinalIgnoreCase))) {
                errors.Add(CollectionError.PathTaken);
            }
        }

        return (errors, cleanName, fullPath);
    }
}

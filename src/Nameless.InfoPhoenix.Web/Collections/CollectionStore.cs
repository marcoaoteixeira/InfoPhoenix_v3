using Microsoft.EntityFrameworkCore;
using Nameless.InfoPhoenix.Web.Data;

namespace Nameless.InfoPhoenix.Web.Collections;

/// <summary>
///     Reads and writes collections. Each call uses its own short-lived <see cref="InfoPhoenixDbContext" />.
/// </summary>
public sealed class CollectionStore(IDbContextFactory<InfoPhoenixDbContext> dbFactory) {
    /// <summary>
    ///     Lists all collections ordered by <see cref="Collection.Position" />.
    /// </summary>
    public async Task<IReadOnlyList<Collection>> ListAsync(CancellationToken cancellationToken = default) {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);

        return await db.Collections.AsNoTracking().OrderBy(collection => collection.Position).ToListAsync(cancellationToken);
    }

    /// <summary>
    ///     Gets a collection by id, or <see langword="null" /> when it does not exist.
    /// </summary>
    public async Task<Collection?> GetAsync(Guid id, CancellationToken cancellationToken = default) {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);

        return await db.Collections.AsNoTracking().SingleOrDefaultAsync(collection => collection.Id == id, cancellationToken);
    }

    public async Task AddAsync(Collection collection, CancellationToken cancellationToken = default) {
        ArgumentNullException.ThrowIfNull(collection);

        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);

        db.Collections.Add(collection);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(Collection collection, CancellationToken cancellationToken = default) {
        ArgumentNullException.ThrowIfNull(collection);

        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);

        db.Collections.Update(collection);
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    ///     Deletes a collection row. Returns <see langword="false" /> when it does not exist.
    /// </summary>
    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default) {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);

        return await db.Collections.Where(collection => collection.Id == id).ExecuteDeleteAsync(cancellationToken) > 0;
    }
}

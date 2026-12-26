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
    ///     Changes only <see cref="Collection.LastIndexedAt" />, so that a rename made meanwhile is kept.
    /// </summary>
    public async Task SetLastIndexedAtAsync(Guid id, DateTimeOffset value, CancellationToken cancellationToken = default) {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);

        await db.Collections.Where(collection => collection.Id == id)
                .ExecuteUpdateAsync(update => update.SetProperty(collection => collection.LastIndexedAt, value), cancellationToken);
    }

    /// <summary>
    ///     Makes every collection one that was never indexed.
    /// </summary>
    public async Task ClearLastIndexedAtAsync(CancellationToken cancellationToken = default) {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);

        await db.Collections.ExecuteUpdateAsync(
            update => update.SetProperty(collection => collection.LastIndexedAt, (DateTimeOffset?)null), cancellationToken);
    }

    /// <summary>
    ///     Deletes a collection row and renumbers the remaining ones <c>0..n-1</c> in the same transaction.
    ///     Returns <see langword="false" /> when it does not exist.
    /// </summary>
    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default) {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);

        var all = await db.Collections.OrderBy(collection => collection.Position).ToListAsync(cancellationToken);
        var target = all.Find(collection => collection.Id == id);

        if (target is null) {
            return false;
        }

        db.Collections.Remove(target);
        all.Remove(target);

        for (var index = 0; index < all.Count; index++) {
            all[index].Position = index;
        }

        await db.SaveChangesAsync(cancellationToken);

        return true;
    }

    /// <summary>
    ///     Sets <see cref="Collection.Position" /> to the index of each id in <paramref name="orderedIds" />.
    ///     Returns <see langword="false" /> and changes nothing unless the ids are exactly the stored set.
    /// </summary>
    public async Task<bool> ReorderAsync(IReadOnlyList<Guid> orderedIds, CancellationToken cancellationToken = default) {
        ArgumentNullException.ThrowIfNull(orderedIds);

        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);

        var all = await db.Collections.ToListAsync(cancellationToken);

        if (all.Count != orderedIds.Count || orderedIds.Distinct().Count() != orderedIds.Count) {
            return false;
        }

        var byId = all.ToDictionary(collection => collection.Id);

        if (!orderedIds.All(byId.ContainsKey)) {
            return false;
        }

        for (var index = 0; index < orderedIds.Count; index++) {
            byId[orderedIds[index]].Position = index;
        }

        await db.SaveChangesAsync(cancellationToken);

        return true;
    }
}

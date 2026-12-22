# #26 – Documents table – plan

Ticket: [#26](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/26) (epic #24 "Document indexing with Lucene") ·
Stack: .NET 11 (`Nameless.InfoPhoenix.Web`) · Split: **BACKEND-ONLY** (one .NET developer) · UX spec: not needed (no UI) · ADR: none.

## Goal

A `Documents` table that records the files of each collection and when they were indexed, and the store #28 needs.
Out of scope: comparing folders, indexing, and reacting to a changed collection path (#28); looking up search results (#30).

## Public API

In the existing `Documents/` folder:

```csharp
// Documents/DocumentFile.cs
public sealed class DocumentFile {
    public Guid Id { get; set; }                        // set by the caller, as in Collection
    public Guid CollectionId { get; set; }
    public required string FilePath { get; set; }       // full path
    public string FilePathKey {                         // see "Same file twice"
        get => FilePath.ToUpperInvariant();
        private set { }                                 // EF Core maps only properties with a setter
    }
    public DateTimeOffset FileModifiedAt { get; set; }  // UTC
    public DateTimeOffset? LastIndexedAt { get; set; }  // UTC; null until indexed
}

// Documents/DocumentStore.cs – singleton, one short-lived context per call, like CollectionStore
public sealed class DocumentStore(IDbContextFactory<InfoPhoenixDbContext> dbFactory) {
    Task<IReadOnlyList<DocumentFile>> ListAsync(Guid collectionId, CancellationToken cancellationToken = default);
    Task AddAsync(IEnumerable<DocumentFile> documents, CancellationToken cancellationToken = default);
    Task UpdateAsync(IEnumerable<DocumentFile> documents, CancellationToken cancellationToken = default);
    Task RemoveAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default);
}
```

## Decisions

"Verified" means tried with EF Core 11.0.1 in a copy of this solution.

| Topic | Decision | Alternative (rejected) |
|---|---|---|
| Name | `DocumentFile`; the table is `Documents`, from the `DbSet` name. | `Document`: clashes with Lucene's class as soon as #28 or #30 uses both namespaces. |
| Same file twice | A `FilePathKey` column with the path in upper case, and a **unique index on `CollectionId` + `FilePathKey`**. `ToUpperInvariant` folds accents, so "AÇÃO.txt" and "ação.txt" are refused as duplicates (verified). The same path in two collections is allowed. | `NOCASE`: folds only unaccented letters. Own SQLite collation: must be registered on every connection, and other SQLite tools could not use the index. Check in C# only, as collections do: the store would have to load the collection's rows on each save. |
| Dates | `DateTimeOffset`, like `Collection.LastIndexedAt`. Stored as text with 7 decimal places, so a file's `LastWriteTimeUtc` comes back **equal to the tick** (verified with real files). `==` is safe in C#; do not compare or sort these dates in SQL. | `DateTime`: also exact, but loses the UTC mark when read. |
| Cascade | Required foreign key, which EF Core maps to `ON DELETE CASCADE`. `CollectionStore.DeleteAsync` **does not change**: SQLite deletes the rows, although EF Core never loaded them (verified, with foreign keys on by default). | Delete the rows in `CollectionStore`: repeats what the database does. |
| Several rows per call | `AddAsync` and `UpdateAsync` save everything in one transaction. 5000 rows: 0.7 s to add and 1.0 s to update. One call per row costs about 16 ms, or 16 s for 1000 files (verified). | One row per call: slow for the folders in the epic. |
| Remove | `ExecuteDeleteAsync` by id. 3000 ids in one call: 0.13 s (verified). | Load, then remove: more work for the same result. |
| Path of a collection changes | No extra method: #28 uses `ListAsync` and `RemoveAsync`. | `RemoveCollectionAsync`: a second way to do the same. |

### Migration

The generated `Up` has one `CREATE TABLE` and one `CREATE UNIQUE INDEX`, in a single transaction (checked in the generated SQL).
It rebuilds no table, so the risk in the [#22 plan](22-migration-lock-recovery.md) does not apply. A database at `InitialCreate`
with a collection was upgraded by the normal startup and kept it (verified).

## Developer tasks (build order)

1. **`Documents/DocumentFile.cs`**, as above. Its comment says why the key exists. (AC2)
2. **`Data/InfoPhoenixDbContext.cs`** (AC2, AC3): `public DbSet<DocumentFile> Documents => Set<DocumentFile>();` and

   ```csharp
   modelBuilder.Entity<DocumentFile>(document => {
       document.Property(d => d.Id).ValueGeneratedNever();
       document.HasIndex(d => new { d.CollectionId, d.FilePathKey }).IsUnique();
       document.HasOne<Collection>().WithMany().HasForeignKey(d => d.CollectionId);
   });
   ```

3. **Migration** (AC1), generated and not edited by hand:
   `dotnet tool restore`, `dotnet restore`, then
   `dotnet ef migrations add AddDocuments --project src/Nameless.InfoPhoenix.Web --output-dir Data/Migrations`.
4. **`Documents/DocumentStore.cs`**: `AsNoTracking` + `Where`, `AddRange`, `UpdateRange` and `ExecuteDeleteAsync`. Register it in
   `Program.cs` with `AddSingleton<DocumentStore>()` after `DocumentIndex`.
5. **`CollectionService.DeleteAsync`**: only its comment changes, since it now also removes the document rows.
6. **Tests**, below, written along with each step.

With this code in the copy, the build has no warnings and all existing Web tests pass.

## Test strategy

Integration tests through `InfoPhoenixWebFactory`: `Documents/DocumentStoreTests.cs`, and the upgrade in `InfoPhoenixDbContextTests`.

| AC | Test |
|---|---|
| AC1 | Migrate a temporary database only to `InitialCreate` (`db.GetService<IMigrator>().MigrateAsync("InitialCreate")`) and add a collection with SQL or the context. Start the Web on it: the collection is there and no migration is pending. |
| AC2 | Add "AÇÃO.txt", then "ação.txt" in the same collection: `DbUpdateException`, and one row remains. |
| AC2 | The same path in another collection is accepted. |
| AC3 | Two collections with documents, delete one through `CollectionService`: only its rows are gone, and a real file in its folder still exists. |
| – | Add, then list: all fields are equal, with a `FileModifiedAt` whose last tick digit is not zero, and `LastIndexedAt` is null. |
| – | Update two documents, remove one of them: the list shows the new dates and only the other document. |

The existing `WhenModelIsCurrent_ThenHasNoPendingModelChanges` covers a forgotten migration.

## Rules for #28

- **New files**: `AddAsync` them before indexing, with `LastIndexedAt` null. In the other order, a kill leaves the file in the index
  under an id that no row knows.
- **After each batch**: index the files, `DocumentIndex.Commit()`, then one `UpdateAsync` with `FileModifiedAt` and `LastIndexedAt`.
  A **changed file keeps its old row until then**, so a kill or a read error makes the next run try it again.
- Take the modified date **before** reading the text, so a change during the read is noticed next time.
- Skip a file only when its row has a `LastIndexedAt`, the modified date is equal, **and** its id is in `ListDocumentIds`.
- Match rows and files by path with `StringComparer.OrdinalIgnoreCase`.
- **Removing** files or a collection: first the index and its `Commit`, then the rows. A kill in between is repaired by the next run.
- If the collection is deleted during a run, `AddAsync` and `UpdateAsync` throw. #28 decides how to stop the run first.

## Security

No new entry point. File paths are stored unencrypted in the user's profile, like the collections' folders. All SQL is
parameterized by EF Core. Nothing here opens, changes or deletes a file.

## Risks

- **Going back to an older Web version** after the upgrade: it ignores the new table, and its collection deletes still cascade.
- **Folder with case-sensitive names** (an option for Linux tools): two files that differ only in case are refused as duplicates.
  Accepted.

No ADR needed: the ticket and the epic already decided the table, and it only adds to the existing EF Core + SQLite setup.

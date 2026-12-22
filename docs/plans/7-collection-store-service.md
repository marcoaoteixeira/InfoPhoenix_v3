# #7 – Collection store and service – plan

Ticket: [#7](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/7) (epic #5 "Document collections") · Stack: .NET 11,
ASP.NET Core + Blazor Server (`src/Nameless.InfoPhoenix.Web`) · Split: **BACKEND-ONLY** (one .NET developer) ·
UX spec: not needed (no UI; #8 builds the page) · ADR: none (no schema change, no new framework or external API).

## Goal

`CollectionStore` (persistence/reading) and `CollectionService` (rules, validation) in `Collections/`, so #8 can build the
page on top of them. No UI, no endpoints. Single-user local app: no locking, no concurrency control, no generic repository.

## Public API

```csharp
// Collections/CollectionStore.cs – one short-lived context per call via IDbContextFactory<InfoPhoenixDbContext>
public sealed class CollectionStore(IDbContextFactory<InfoPhoenixDbContext> dbFactory) {
    Task<IReadOnlyList<Collection>> ListAsync(CancellationToken ct = default);   // AsNoTracking, OrderBy(Position)
    Task<Collection?> GetAsync(Guid id, CancellationToken ct = default);         // AsNoTracking, null when missing
    Task AddAsync(Collection collection, CancellationToken ct = default);
    Task UpdateAsync(Collection collection, CancellationToken ct = default);     // context.Update(entity) + SaveChanges
    Task<bool> DeleteAsync(Guid id, CancellationToken ct = default);             // ExecuteDeleteAsync; false when missing
}

// Collections/CollectionService.cs
public sealed class CollectionService(CollectionStore store) {
    Task<IReadOnlyList<Collection>> ListAsync(CancellationToken ct = default);   // pass-through
    Task<Collection?> GetAsync(Guid id, CancellationToken ct = default);         // pass-through (edit dialog)
    Task<CollectionResult> CreateAsync(string? name, string? directoryPath, CancellationToken ct = default);
    Task<CollectionResult> UpdateAsync(Guid id, string? name, string? directoryPath, CancellationToken ct = default);
    Task<bool> DeleteAsync(Guid id, CancellationToken ct = default);             // false = not found
}

// Collections/CollectionError.cs
public enum CollectionError { NameRequired, NameTaken, PathRequired, PathInvalid, PathNotFound, PathTaken, NotFound }

// Collections/CollectionResult.cs
public sealed record CollectionResult(Collection? Collection, IReadOnlyList<CollectionError> Errors) {
    public bool Succeeded => Errors.Count == 0;
    // static helpers Success(Collection) / Failure(params CollectionError[]) – developer's choice
}
```

## Decisions

| Topic | Decision | Alternative (rejected) |
|---|---|---|
| Async | EF async throughout, `CancellationToken` last with default. | Sync – blocks the Blazor circuit thread. |
| DI | Both `AddSingleton` in `Program.cs` (stateless; the context factory is a singleton; same as `UiPreferencesStore`). | Scoped – a Blazor scope is the whole circuit anyway, no gain. |
| Error reporting | Service returns **codes** (`CollectionError`), never text and never exceptions for expected cases. The pt-BR text lives in `Strings.resx` under `Collections_Error_<Code>` (e.g. `Collections_Error_NameTaken` = "Já existe uma coleção com este nome."); #8 does `L[$"Collections_Error_{error}"]` and shows `Name*` codes under the name field, `Path*` under the path field, `NotFound` as a snackbar. Add the 7 resx entries **in this ticket** so the fitness test below holds. | Service uses `IStringLocalizer` – mixes UI text into rules, tests assert on Portuguese strings. Exceptions – AC forbids them for expected cases. |
| Errors per call | Validate both fields and return all errors together, **at most one per field** (first failing rule wins), so the form shows everything at once. | Stop at first error – user fixes one field at a time. |
| Name | `Trim()`; empty/whitespace/null → `NameRequired`. Stored trimmed. No length limit (not in AC; #8 may set `MaxLength` on the field). | – |
| Name uniqueness | `string.Equals(a, b, StringComparison.OrdinalIgnoreCase)` against `store.ListAsync()` (tens of rows, in memory). OrdinalIgnoreCase folds non-ASCII ("Coleção" = "COLEÇÃO") and is culture-independent. Accents are significant ("Colecao" ≠ "Coleção"). | `CurrentCultureIgnoreCase` – result depends on thread culture. SQL `NOCASE` – ASCII only (see #6). |
| Path rules (in order) | `Trim()`; empty → `PathRequired`. Not `Path.IsPathFullyQualified` → `PathInvalid` (a relative path would resolve against the Web process's working directory – meaningless to the user). `!Directory.Exists` → `PathNotFound` (never throws; false for malformed paths too). | Accept relative paths – surprising results. |
| Path normalization | `Path.TrimEndingDirectorySeparator(Path.GetFullPath(path))` – resolves `.`/`..`, turns `/` into `\`, drops a trailing `\` but keeps roots (`C:\`). Store the **normalized** path (what the user sees afterwards). Casing kept as typed. | Read real casing from disk – extra I/O for no AC. |
| Path uniqueness | Normalized paths compared with `StringComparison.OrdinalIgnoreCase` (Windows file system semantics). Exact match only – parent/child paths are allowed. | – |
| Position | New collection = `max(Position) + 1`, or `0` when empty. **Delete does not re-compact**; gaps are harmless because the list is ordered by `Position`. Contiguity after delete is #9's AC and #9 needs a "save positions" store method anyway – compaction reuses it there. | Re-compact here – needs a bulk-position store method #9 will design. |
| Edit | `UpdateAsync` loads by id (missing → `[NotFound]`, no validation run). Uniqueness checks **exclude the collection's own id**, so it may keep (or re-case) its own name/path. Only `Name` and `DirectoryPath` change; `Position` and `LastIndexedAt` are preserved. | – |
| Delete | `DeleteAsync` removes the row only; files on disk are never touched (nothing in the code path does I/O on the folder). Unknown id → `false`. | – |
| Unexpected failures | `DbUpdateException`, I/O etc. propagate (Blazor error boundary shows them). | Catch-all in the service – hides real bugs. |

## Developer tasks (build order)

1. `CollectionStore` + registration. (all AC – persistence)
2. `CollectionError`, `CollectionResult`, `CollectionService` (create/update/delete/list/get) + registration. (rules)
3. Seven `Collections_Error_*` entries in `Strings.resx` (pt-BR, short, polite). (clear errors)
4. Tests (below). (AC "each rule covered by tests")

## Test strategy

Integration tests with the real SQLite DB: resolve `CollectionStore` / `CollectionService` from `InfoPhoenixWebFactory.Services`
(one factory per test, temp data dir). Test folders are real directories created under `factory.DataDirectory` (e.g.
`<data>/docs/a`), so they are deleted with the factory. Naming `When…_Then…`, arrange/act/assert, `TestContext.Current.CancellationToken`.

| Area | Tests |
|---|---|
| Store | Add → Get returns all fields; List ordered by `Position` regardless of insert order; Update persists; Delete → `true` and row gone; Delete/Get unknown id → `false`/`null`. |
| Name | null / `""` / `"   "` → `NameRequired`; `"  Docs  "` stored as `"Docs"`; `"Coleção"` then `"COLEÇÃO"` → `NameTaken`. |
| Path | null / blank → `PathRequired`; `"docs\\a"` (relative) → `PathInvalid`; missing folder → `PathNotFound`; `X\a\` vs `x/A` (same folder) → `PathTaken`; parent and child folders both accepted; stored path has no trailing separator and is full. |
| Both | Blank name + missing folder → both errors in one result, nothing saved. |
| Position | First = 0, second = 1; after deleting the last-but-one, a new one gets `max+1`. |
| Edit | Keeps own name/path → succeeds; takes another's name/path → `NameTaken`/`PathTaken`; unknown id → `NotFound`; `Position` unchanged. |
| Delete | Record gone, folder (and a file inside it) still exists on disk; unknown id → `false`. |
| Fitness | Every `CollectionError` value has a `Collections_Error_<value>` key in `Strings.resx` (add to `StringsTests`, same as the theme check). |

## Risks

- `Directory.Exists` is only checked at save time; a folder deleted later is the indexing epic's concern, not this one.
- Changing a collection's path will make its index stale – the Lucene epic must reset `LastIndexedAt`/re-index on path change.
- Unicode normalization (NFC vs NFD names that look equal) is not handled – unlikely for typed input; not worth code now.
- Network/UNC paths: `Directory.Exists` can be slow when the share is unreachable; acceptable for a save action.

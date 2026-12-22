# #22 – Start again after being killed during a migration – plan

Ticket: [#22](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/22) · Stack: .NET 11 (`Nameless.InfoPhoenix.Web`) ·
Split: **BACKEND-ONLY** (one .NET developer) · UX spec: not needed · ADR: none.

## Goal

A Web killed during a migration finishes it on the next start, without losing data.
Out of scope: the App, the 30 s startup limit, backup and restore.

## What happens today

"Verified" means tried with EF Core 11.0.1, in a prototype or in a copy of this solution. The rest comes from the EF Core v11.0.1
source.

- The lock is row `Id = 1` in `__EFMigrationsLock`, inserted and committed **before** the migration's transaction, so a kill leaves
  it behind. EF Core retries the insert after 1, 2, 4 s and so on, with no limit. It never reads the `Timestamp`, so an old lock
  never expires (verified with a row from 2020).
- The migrations run in a transaction that takes SQLite's write lock at its start. The list of applied migrations is read inside
  it. A kill rolls everything back, and SQLite's own lock ends with the process.
- The prototype was killed before each SQL command of a create-table migration and of an add-column + index migration. With the lock
  table removed, the next start completed the migration every time, with all rows kept (verified).

So the row is the only problem, and SQLite already protects the data.

## Decisions

| Topic | Decision | Alternative (rejected) |
|---|---|---|
| Recovery | Before `MigrateAsync`, always run `DROP TABLE IF EXISTS "__EFMigrationsLock"`. EF Core creates the table again. | `DELETE` the row: fails when the table does not exist yet, so it needs one more check. |
| Stale lock or live process | **Do not try to tell them apart.** If another Web is migrating, the `DROP` waits for its transaction, and then there is nothing left to apply. Verified with a second Web started during a 4 s migration: both ended well and no row was lost. | Age of the `Timestamp`: a guess, and it delays the recovery. Lock file or mutex: repeats what SQLite already does. |
| New database | Only when the file exists. Otherwise the `DROP` would create the file, and EF Core would skip the WAL mode it sets on databases it creates (verified). | No check: silently changes the journal mode. |
| Avoiding the lock | Keep EF Core's normal flow. | Own transaction around `MigrateAsync`, which skips the lock table: EF Core refuses to rebuild a table inside it (verified). |
| 30 s startup limit | **No change.** The only migration creates one empty table, and the search index is not in SQLite. A kill at 30 s is now recoverable, but the next start begins that migration again. | Longer limit or progress messages: solves a problem that does not exist yet. |

## Developer tasks (build order)

1. **Test first** (AC3), in `InfoPhoenixDbContextTests`; see below. Check that it fails with `TimeoutException`.
2. **`Program.cs`**, just before `MigrateAsync` (AC1, AC2):

   ```csharp
   // A Web killed while migrating leaves EF Core's lock behind, and every later start would wait for it forever.
   // Safe if another Web is migrating: SQLite makes this wait for its transaction.
   if (File.Exists(app.Services.GetRequiredService<AppPaths>().DatabasePath)) {
       await db.Database.ExecuteSqlRawAsync("DROP TABLE IF EXISTS \"__EFMigrationsLock\"");
   }
   ```

No other production code changes.

## Test strategy

One theory with two cases, both on a temp folder owned by the test:

| AC | Case | Expected |
|---|---|---|
| AC1, AC3 | Killed in the first migration: lock taken on an empty database. | The Web starts, and no migration is pending. |
| AC2, AC3 | Database with one collection, then the lock taken. | The Web starts, and the collection is still there. |

- To reproduce the leftover lock, create an `InfoPhoenixDbContext` on the file (`Pooling=False`) and call
  `db.GetService<IHistoryRepository>().AcquireDatabaseLockAsync()` **without disposing the result**. This leaves what the kill
  leaves, and the test also fails if a later EF Core renames the table.
- Start the host with `Task.Run(() => factory.Services).WaitAsync(10 s)`; without the fix it would hang forever.
- Without the fix, the stuck host keeps the database open. Deleting the folder in a `finally` would then hide the
  `TimeoutException` behind an `IOException`; delete it after the assertions.

Tried in a copy of this solution: both cases fail without the fix, and all 110 Web tests pass with it, these two included.

Manual (QA): with InfoPhoenix closed, run
`CREATE TABLE IF NOT EXISTS "__EFMigrationsLock" ("Id" INTEGER PRIMARY KEY, "Timestamp" TEXT NOT NULL); INSERT INTO "__EFMigrationsLock" VALUES (1, '2020-01-01');`
on a **copy** of the database, start the Web on that copy (`InfoPhoenix:DataDirectory`), and check that it opens.

## Security

No new entry point or input. The SQL is a constant.

## Risks

- **Migrations that rebuild a table** (for example, changing a column) do not run in a single transaction in SQLite. A kill in the
  middle can leave an `ef_temp_<table>` table, and the next start then fails with "already exists". The original data is intact
  (verified). No such migration exists today. The first one must be alone in its migration and start with
  `migrationBuilder.Sql("DROP TABLE IF EXISTS \"ef_temp_<table>\";")`; with that line, every kill point recovers (verified).
- **Another Web migrating for more than 30 s**: the `DROP` gives up and this Web fails to start. No data is touched; starting again
  later works.
- **Another Web finishing its migration**: if the `DROP` runs between its commit and its lock release, that Web can fail with
  "no such table". Its migration is already saved; starting it again works.

No ADR needed: a bug fix inside the existing startup.

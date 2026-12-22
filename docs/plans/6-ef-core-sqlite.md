# #6 – Database foundation with EF Core and SQLite – plan

Ticket: [#6](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/6) (epic #5 "Document collections") · Stack: .NET 11,
ASP.NET Core + Blazor Server (`src/Nameless.InfoPhoenix.Web`) · Split: **BACKEND-ONLY** (one .NET developer) ·
UX spec: not needed · ADR: none (EF Core + SQLite was already chosen in CLAUDE.md / epic #5; add "EF Core" to the CLAUDE.md
Stack line instead).

## Goal

The Web app owns a SQLite database in the data directory, created and migrated at startup, with a `Collections` table.
No store, service or UI here (those are #7, #8, #9).

## Decisions

| Topic | Decision | Alternative (rejected) |
|---|---|---|
| Packages | `Microsoft.EntityFrameworkCore.Sqlite` **11.0.1** and `Microsoft.EntityFrameworkCore.Design` **11.0.1** (net11.0; Design is a `developmentDependency`, so it is not shipped) in `Directory.Packages.props` under a new `<!-- Data -->` group; both referenced from the Web csproj. | – |
| Migration tooling | `dotnet-ef` **11.0.1** as a **local tool** (`dotnet new tool-manifest` → `.config/dotnet-tools.json`, committed). Create with `dotnet tool restore` then `dotnet ef migrations add InitialCreate --project src/Nameless.InfoPhoenix.Web --output-dir Data/Migrations`. The design-time host comes from `Program.Main` (stops at `Build()`, so the startup migration does not run); no `IDesignTimeDbContextFactory`. | Global tool – not reproducible; hand-written migration – error-prone. |
| Folders | `Data/InfoPhoenixDbContext.cs` (model config in `OnModelCreating`, `DbSet<Collection> Collections`), `Data/Migrations/` (generated). Entity in feature folder `Collections/Collection.cs` (where #7's store/service will live, like `Theming/`). | Separate configuration classes – one entity, not worth it. |
| DB file | `<DataDirectory>/infophoenix.db`, path built from `AppPaths` (add `AppPaths.DatabasePath`). Connection string built in code: `Data Source=<path>;Pooling=False`. Not in `appsettings.json`. | Connection string in config – the path is computed anyway. |
| Pooling off | `Pooling=False` so file handles close as soon as a context is disposed: tests can delete the temp folder, and nothing lingers on the file. Cost is negligible for one local user. | Pooling + `SqliteConnection.ClearAllPools()` in tests – global state, easy to forget. |
| Registration | `builder.Services.AddDbContextFactory<InfoPhoenixDbContext>(o => o.UseSqlite(...))` (also registers the scoped context). Blazor Server circuits are long-lived; #7's store should create a short-lived context per operation via `IDbContextFactory`. | `AddDbContext` only – a scoped context lives for the whole circuit. |
| Startup migration | In `Program.Main`, right after `builder.Build()` and before the pipeline: `Directory.CreateDirectory(paths.DataDirectory)` (SQLite creates the file, not the folder), then create a context from the factory and `await db.Database.MigrateAsync()`. A failure crashes startup – correct: the App sees the process exit (and can roll back an update). Keep it inline or in one small static helper (`Data/DatabaseMigrator.cs`); developer's choice. | `EnsureCreated()` – cannot evolve the schema later. Hosted service – runs concurrently with first requests. |
| `Collection` columns | `Id` `Guid` PK (EF stores as TEXT; client-generated). `Name` `string` required. `DirectoryPath` `string` required. `Position` `int` required. `LastIndexedAt` `DateTimeOffset?`. No `HasMaxLength`: SQLite does not enforce lengths, limits belong to #7's validation. | – |
| Date type | `DateTimeOffset?`, always written as UTC. Stored as ISO TEXT; keeps the offset, no `DateTimeKind` surprises. Known limit: the SQLite provider cannot ORDER BY / compare `DateTimeOffset` in SQL – not needed (list is ordered by `Position`; the date is display-only). | `DateTime` – `Kind` is lost on read (comes back `Unspecified`). Ticks converter – unneeded. |
| Indexes | **None beyond the PK.** Name/path uniqueness is case-insensitive and enforced in #7's service; SQLite `NOCASE` only folds ASCII (would disagree with the service on "Coleção"/"COLEÇÃO"). Unique `Position` would break reorder swaps. Table holds tens of rows. | Unique NOCASE index – inconsistent safety net. |
| Logging | Add `"Microsoft.EntityFrameworkCore.Database.Command": "Warning"` to `appsettings.json` so SQL is not logged at Information on every query. | – |
| Backup/restore (App, later) | Default journal mode (rollback journal, no WAL) – do **not** enable WAL; with the Web stopped the database is the single `infophoenix.db` file to copy/restore. | – |

## Developer tasks (build order)

1. Packages in `Directory.Packages.props` + Web csproj; `.config/dotnet-tools.json` with `dotnet-ef` 11.0.1. (AC1)
2. `AppPaths.DatabasePath`; `Collections/Collection.cs`; `Data/InfoPhoenixDbContext.cs`; `AddDbContextFactory` in `Program.cs`. (AC1)
3. Generate `InitialCreate` into `Data/Migrations/`; startup migration (create folder + `MigrateAsync`) after `Build()`. (AC1, AC2)
4. Logging override in `appsettings.json`; add "EF Core" to the CLAUDE.md Stack line.
5. Tests (below); `InfoPhoenixWebFactory` gets an optional data-directory constructor argument and deletes the folder on
   dispose only when it created it. (AC2, AC3)

## Test strategy

All integration tests via `InfoPhoenixWebFactory` (temp data directory). Starting the host (`factory.Services` or
`CreateClient()`) runs the migration.

| AC | Test |
|---|---|
| AC1 | Start factory → `infophoenix.db` exists in `factory.DataDirectory`; `GetAppliedMigrations()` equals `GetMigrations()`; `Collections` is queryable and empty. |
| AC2 | Temp folder owned by the test; factory A adds a `Collection` (with `LastIndexedAt` set) and is disposed; factory B on the same folder reads it back with all fields equal (proves Guid and `DateTimeOffset` round-trip). Test deletes the folder in `finally`. |
| AC3 | `AppPaths.DatabasePath` from the factory is under `factory.DataDirectory` (never `%LOCALAPPDATA%`); existing factory cleanup still deletes the folder (proves `Pooling=False` releases the file). |
| Fitness | `db.Database.HasPendingModelChanges()` is `false` – fails when the model changes without a migration. |

## Risks

- Folder deletion in tests failing with a locked file → caused by pooling or an undisposed context; `Pooling=False` + `await using`.
- Generated migrations vs `TreatWarningsAsErrors`: they carry `// <auto-generated />`, so analyzers skip them; if a rule still fires, report it rather than hand-editing generated code.
- Every existing test now creates a database on start-up – small time cost, no behavior change.
- Startup migration failure (corrupt/locked file) stops the Web; the App's process-exit handling covers it – no extra handling here.

# #8 – Collections page: list, create, edit, delete – plan

Ticket: [#8](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/8) (epic #5 "Document collections") · Stack: .NET 11,
Blazor Server + MudBlazor 9.16.0 (`src/Nameless.InfoPhoenix.Web`) · Split: **BACKEND-ONLY** (one .NET developer builds the UI) ·
UX spec: not needed (interaction notes below) · ADR: none.

## Goal

Replace the `Collections.razor` placeholder with a page that lists collections and lets the user create, edit and delete them,
on top of `CollectionService` (#7). No new service methods, no endpoints, no new packages.

## Decisions

| Topic | Decision | Alternative (rejected) |
|---|---|---|
| Components | `Components/Pages/Collections.razor` (list + actions) and `Components/Pages/CollectionDialog.razor` (create/edit form). Both inject `CollectionService` directly. All code stays in `.razor` files (`@code`), so the `StringsTests` key scan sees every `L["…"]`. | Code-behind `.cs` – the key-coverage test only scans `.razor`. |
| List | Rows rendered with `@foreach` over `MudPaper` rows (flex: name, path, last indexing, edit/delete icon buttons), with the row markup in one `RenderFragment<Collection>` in the page. **#9 impact:** #9 wraps the same fragment in `MudDropContainer`/`MudDropZone` (`ItemRenderer`) – no rewrite. | `MudTable`/`MudDataGrid` – no row drag-and-drop (DataGrid only reorders columns); #9 would rewrite the list. `MudList` – selection-oriented, no gain. |
| Order | `ListAsync()` already returns by `Position`; the page shows it as-is. Reload the list after every successful create/edit/delete (tens of rows – no local patching). | Patch the in-memory list – more code, drift risk. |
| Dialog | `IDialogService.ShowAsync<CollectionDialog>(title, parameters, options)` with parameter `Collection? Collection` (null = create). Options: `MaxWidth.Small`, `FullWidth = true`, `BackdropClick = false` (no accidental loss of typed text). Dialog calls `CreateAsync`/`UpdateAsync` itself and closes with `DialogResult.Ok(true)` on success; page then reloads and shows the snackbar. `MudDialogProvider`/`MudSnackbarProvider` already in `MainLayout`. | Page does the save – dialog must stay open on errors, so the save belongs in the dialog. |
| Form | `MudForm` with two `MudTextField<string>` (`Immediate="true"`). | `EditForm` + DataAnnotations – would duplicate rules in attributes. |
| Validation – no duplicated rules | **Client side only "required"**: `Required="true"` with `RequiredError = L["Collections_Error_NameRequired"]` / `L["Collections_Error_PathRequired"]` (reuse #7 texts). **Everything else comes from the service**: on a failed result, map each `CollectionError` with an explicit `switch` – `NameRequired`/`NameTaken` → name field, `PathRequired`/`PathInvalid`/`PathNotFound`/`PathTaken` → path field (via the field's `Error`/`ErrorText` parameters, text `L[$"Collections_Error_{error}"]`), `NotFound` → close dialog, error snackbar, page reloads. A field's server error is cleared when that field's value changes. | Re-implement uniqueness/path checks in the UI – duplicated rules that drift from #7. |
| Path input | Plain text field, `Placeholder` = example `C:\Documentos`, helper text "Caminho completo da pasta". No folder picker (not possible in a browser). After save the list shows the service's normalized path. | – |
| Save button | Disabled while the save is running (`_saving`), so a double click cannot create the same collection twice (the in-memory uniqueness check in #7 is not atomic across interleaved awaits). | – |
| Delete | `IDialogService.ShowMessageBoxAsync(title, message, yesText, cancelText)`; `true` → `DeleteAsync`; `false` from the service → `NotFound` snackbar. Reload either way. | Custom confirm dialog component – the built-in message box is enough. |
| Last indexing | `LastIndexedAt?.ToLocalTime().ToString("g")` (circuit culture is pt-BR → `22/12/2026 14:30`); null → `L["Collections_NeverIndexed"]` ("Nunca"). | Relative time ("há 2 dias") – more code, no AC. |
| Feedback | Snackbar `Severity.Success` after create/edit/delete; `Severity.Error` for `NotFound`. | Silent – user can't tell delete happened. |
| Loading | List field is `null` until the first load; render nothing (no empty-state flash). | Spinner – load is a local SQLite read. |
| Unexpected exceptions | Not caught – the Blazor error UI shows them (same as #7). | – |

## Interaction notes (pt-BR copy; new `Strings.resx` keys)

| Key | Value |
|---|---|
| `Collections_Description` (change) | `Pastas de documentos que o InfoPhoenix indexa e pesquisa.` |
| `Collections_Add` | `Nova coleção` (button, top right of the header) |
| `Collections_Empty` | `Nenhuma coleção cadastrada. Clique em "Nova coleção" para começar.` (`MudAlert Severity.Info`) |
| `Collections_Column_Name` / `_Path` / `_LastIndexed` | `Nome` / `Pasta` / `Última indexação` (caption labels in each row, or a header row) |
| `Collections_NeverIndexed` | `Nunca` |
| `Collections_Edit` / `Collections_Delete` | `Editar` / `Excluir` (icon button `aria-label` + tooltip) |
| `Collections_Dialog_CreateTitle` / `_EditTitle` | `Nova coleção` / `Editar coleção` |
| `Collections_Field_Name` / `_Path` | `Nome` / `Pasta` |
| `Collections_Field_PathHelp` | `Caminho completo da pasta, por exemplo C:\Documentos.` |
| `Common_Save` / `Common_Cancel` | `Salvar` / `Cancelar` |
| `Collections_Delete_Title` | `Excluir coleção` |
| `Collections_Delete_Message` | `Excluir a coleção "{0}"? Os arquivos da pasta não serão apagados nem alterados.` |
| `Collections_Created` / `_Updated` / `_Deleted` | `Coleção criada.` / `Coleção atualizada.` / `Coleção excluída.` |

Focus: name field `AutoFocus`. Enter in the form submits (or the Save button is the default action). Esc / Cancel closes without saving.
Long paths: wrap or ellipsize with the full path in a tooltip – developer's choice.

## Developer tasks (build order)

1. `Strings.resx` entries above. (AC2)
2. `CollectionDialog.razor`: form, required checks, save via service, error mapping, busy state. (AC1, AC2)
3. `Collections.razor`: load/list with row fragment, empty state, add/edit/delete actions, confirm box, snackbars, reload. (AC1)
4. Tests (below) + manual pass.

## Test strategy

No bUnit: the rules are already covered by #7's service tests, the page/dialog only wire them, and MudBlazor dialogs/popovers in
bUnit need JS-interop and provider setup that costs more than it proves here.

| AC | Check | Type |
|---|---|---|
| AC2 | `StringsTests` key coverage (existing) catches every new literal `L["…"]`; `Collections_Error_*` coverage per enum value (#7). | Unit (existing) |
| AC1 | `PageRoutingTests` `/collections` still returns 200 (existing). | Integration (existing) |
| AC1/AC2 | Manual: empty state shown; create valid → appears in list + snackbar; blank fields → required messages; relative path, missing folder, duplicate name, duplicate path → pt-BR message under the right field, dialog stays open; edit keeps own name → saves; edit to another's name → error; delete → message mentions files are not affected, cancel keeps row, confirm removes row and the folder is still on disk; "Nunca" for never-indexed; double-click Save creates one row. | Manual (QA) |

## Risks

- **Double submit** creating duplicates – mitigated by disabling Save while saving; QA should probe it.
- **Stale server error** left on a field after the user edits it – clear it on value change.
- **#9 rework** if the list is built as a table – avoided by the row fragment; #9 also owns contiguous positions after delete.
- **Dialog default focus/Enter** behavior in MudBlazor dialogs can differ from expectation – verify in the manual pass.

No ADR needed: routine UI on an existing service; no framework, external API or data-model change.

## Addendum: folder picker

Scope added to #8 by the user: a way to pick the folder for the path field instead of typing it. Supersedes "No folder picker"
in the *Path input* row above; everything else in that row stays (the text field remains editable for typing/pasting).

**Chosen approach (user decision):** an in-app folder browser. A browser's native picker cannot return absolute paths, and
native Windows dialogs from the Web process were rejected. The Web runs on the user's own machine under the user's account,
so the server lists drives and subfolders and a MudBlazor dialog lets the user navigate and select one.

| Topic | Decision | Alternative (rejected) |
|---|---|---|
| UI shape | `Components/Pages/FolderPickerDialog.razor`: a header line with an "up" icon button and the current location (full path, or "Unidades" at the top), then a `MudList<string>` of subfolders (folder icon + name; click = navigate into it). Actions: Cancelar / Selecionar. | `MudTreeView` with lazy `ServerData` – more state (expanded/selected/loading per node), harder to keep simple; `MudBreadcrumbs` – link/`href`-based, awkward for callback navigation. |
| Opening | Adornment icon button on the path field in `CollectionDialog`: `Adornment="Adornment.End"`, `AdornmentIcon="@Icons.Material.Filled.FolderOpen"`, `OnAdornmentClick`, `AdornmentAriaLabel = L["Collections_Browse"]`. Not usable while `_saving`. Opens with `MaxWidth.Small`, `FullWidth`, `CloseOnEscapeKey = true`, `BackdropClick = false`. | Separate button next to the field – more layout, same effect. |
| Start location | `FolderBrowser.ResolveStart(_path)`: the field's current value if it is a fully qualified, existing folder (normalized); otherwise `null` → drives list. | Always start at drives – edit flow would force re-navigation. |
| Navigation | Click folder → `current = folder`. Up → `FolderBrowser.GetParent(current)`; `null` at a drive root → drives list. Up disabled on the drives list. | – |
| Selecting | "Selecionar" selects the **current** folder (the one being shown), disabled on the drives list. Drive roots (`C:\`) are selectable – the service accepts them. Closes with `DialogResult.Ok(path)`; `CollectionDialog` then calls `OnPathChanged(path)` (sets the field, clears the server error). Cancel/Esc → field unchanged. | Select-by-highlighting a list item – extra selection state. |
| Validation | None in the picker. All `CollectionService` checks still run on Save (taken path, vanished folder, …). | – |
| Server helper | `Collections/FolderBrowser.cs`, **static** class, no DI (pure BCL file system calls, tested against real temp folders): `GetDrives()` – `DriveInfo.GetDrives()` where `IsReady`, `RootDirectory.FullName`, sorted; `GetSubfolders(string path)` – `Directory.EnumerateDirectories(path, "*", new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden \| FileAttributes.System })`, sorted by name `OrdinalIgnoreCase`, returns full paths; `UnauthorizedAccessException`/`IOException` (incl. not found, path is a file) → empty list; `GetParent(string path)` – `Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(path))`-style, `null` at a root; `ResolveStart(string? value)` – trim, `Path.IsPathFullyQualified` + `Directory.Exists` → `Path.TrimEndingDirectorySeparator(Path.GetFullPath(value))` (root stays `C:\`), else `null`. | Injectable `IFolderBrowser` – an interface with one implementation, only useful for mocking that we don't need. |
| Hidden/system folders | Skipped (`$Recycle.Bin`, `System Volume Information`, `AppData`, legacy junctions). Such folders can still be typed/pasted. | Show them – noise and access-denied junctions. |
| Unreadable/empty folder | Same empty state "Nenhuma subpasta." – no separate access-denied message. | Distinct error text – more code for a rare case. |
| Display name | Subfolder: `Path.GetFileName(path)`; drive: full root (`C:\`). | – |

New `Strings.resx` keys (pt-BR):

| Key | Value |
|---|---|
| `Collections_Browse` | `Procurar pasta` (adornment aria-label) |
| `Collections_Picker_Title` | `Selecionar pasta` |
| `Collections_Picker_Drives` | `Unidades` |
| `Collections_Picker_Up` | `Pasta acima` (aria-label + tooltip) |
| `Collections_Picker_Empty` | `Nenhuma subpasta.` |
| `Collections_Picker_Select` | `Selecionar` |

`Common_Cancel` is reused. All literals stay in `.razor` (`@code`) so `StringsTests` sees them.

### Tasks (build order)

1. `Collections/FolderBrowser.cs` + `tests/Nameless.InfoPhoenix.Web.Tests/Collections/FolderBrowserTests.cs`.
2. `Strings.resx` keys above.
3. `FolderPickerDialog.razor` (parameter `string? InitialPath`).
4. `CollectionDialog.razor`: adornment button → open picker → apply result via `OnPathChanged`.
5. Manual pass (below).

### Tests – `FolderBrowserTests` (real temp folders, deleted in `Dispose`)

Must:
- `GetSubfolders` returns only directories (files ignored), as full paths, sorted case-insensitively (`b`, `A`, `c` → `A`, `b`, `c`).
- Hidden folder and system folder (`File.SetAttributes`) are not returned.
- Non-existent path → empty, no exception; path that is a file → empty, no exception.
- `ResolveStart`: existing folder → normalized full path (trailing separator removed, surrounding spaces trimmed); `null`, blank,
  relative path, non-existent folder, file path → `null`; drive root (`C:\`) → `C:\`.
- `GetParent`: `C:\a\b` → `C:\a`; `C:\a\` → `C:\`; `C:\` → `null`.
- `GetDrives` is non-empty and every entry is a root (`Path.GetPathRoot(x) == x`) that exists.

Should:
- Empty folder → empty list.
- (Access-denied folders are not unit-tested – ACL setup is brittle; covered by the catch and the manual pass.)

### Manual checklist additions

- Folder icon on the path field opens "Selecionar pasta"; new collection → drives list; edit → starts in the collection's folder.
- Typed valid existing path → picker starts there; typed garbage → drives list.
- Navigate into folders, up to the root, up again to "Unidades"; Up disabled on drives; Selecionar disabled on drives.
- Hidden/system folders (e.g. `C:\$Recycle.Bin`, `%USERPROFILE%\AppData`) not listed.
- Access-denied folder (e.g. `C:\System Volume Information` typed as start, or another user's profile) → "Nenhuma subpasta.", no error UI.
- Selecionar fills the field and clears a previous path error; Cancelar and Esc leave the field unchanged and keep the collection dialog open (Esc must not close both dialogs).
- Selecting a path already used by another collection → "already used" error on Save (service validation still applies).
- Disconnected mapped network drive does not appear or hang the list.

### Risks

- **Nested-dialog Esc**: Esc in the picker could also close `CollectionDialog`; verify, and if so the picker is the one to fix.
- **Slow drives**: `DriveInfo.IsReady` / enumeration on a disconnected network or optical drive can block the circuit for seconds. Accepted
  for a single-user local app; if it shows up in the manual pass, wrap the calls in `Task.Run` – no further design.
- **Large folders** (thousands of subfolders) render a long list – acceptable; no paging.

No ADR needed: UI addition inside an existing feature; no framework, external API or data-model change. No new packages, no DI registration, no endpoints.

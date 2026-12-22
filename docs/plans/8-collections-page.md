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

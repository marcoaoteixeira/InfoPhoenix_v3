# #29 – "Indexar" button on the collection card – plan

Ticket: [#29](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/29) (epic #24 "Document indexing with Lucene") ·
Stack: .NET 11, Blazor Server + MudBlazor 9.16.0 (`Nameless.InfoPhoenix.Web`) · Split: **BACKEND-ONLY** (one .NET developer, UI included) ·
UX spec: not needed (one button on an existing card, described below) · ADR: none.

## Goal

The user indexes a collection from its card, follows the progress, can cancel, and reads the result. Everything runs on
`IndexingService` (#28).
Out of scope: "Indexar todas", search (#30, which owns `Home.razor`), other file types.

AC1: index, and index again · AC2: page usable, no second run · AC3: leave and come back · AC4: failed files mentioned · AC5: pt-BR resources.

## The card

| State | Last-indexed column | "Indexar" button | Below the row |
|---|---|---|---|
| Idle | Date, or "Nunca" (as today) | Enabled | The result, if the last run was of this collection |
| This collection runs | "Verificando a pasta…" with a moving bar, then "Indexando 12 de 345" with a bar, and a cancel icon | Disabled, with a tooltip | – |
| Cancel clicked | "Cancelando…", cancel icon disabled, until the current file ends | Disabled | – |
| Another collection runs | Date | Disabled, tooltip "Já há uma indexação em andamento." | Unchanged |
| Being deleted | Unchanged | Disabled; edit and delete too | – |

## Decisions

"Verified" means tried in a prototype in a copy of this solution, with a real browser and 1500 files.

| Topic | Decision | Alternative (rejected) |
|---|---|---|
| Button | Outlined `MudButton`, icon `Sync`, visible text "Indexar", before the edit icon. The text is also its accessible name. | Icon only, like edit and delete: this is the main action of the card. |
| Cancel | A small icon button next to the bar, **not** in the place of "Indexar": a double click on "Indexar" would cancel the run it started. | One button that changes. |
| Where the result is shown | A `MudAlert` **inside the card**, read from `LastResult`. Every open tab shows it, and so does a page opened after the run ended. It moves only the cards below. | Snackbar: disappears, and is never seen by a user who left the page. Alert at the top of the page: moves the whole list under the mouse. |
| How long it stays | Until the user closes it, another run ends, or the Web restarts. Closing calls the new `IndexingService.DismissLastResult()`, so it does not come back with the page. | Dismissed per page: it would return on every visit. |
| Names of the failed files | The message gives the number and points to the log, where #28 already writes each path. | List of names: a larger result object and UI for a rare case. |
| Unsupported files | Mentioned. While only `.txt` is supported, a folder of PDFs would otherwise look like a broken feature. | Hidden. |
| Updating the page | On `Changed`, call `_container.Refresh()`. **`StateHasChanged` alone does not update the cards**: the drop zone does not render again when only the page does (MudBlazor source). | One component per card, each with its own subscription. |
| Date after a run | Set `LastIndexedAt` on the **existing** `Collection` object. The drop zone uses the object as its key, so reloading the list recreates every card. That would drop the keyboard focus, and break a drag in progress. | `LoadAsync()`, as #28 suggested. |
| `Start` returns `AlreadyRunning` | Ignored: the page already shows the other run. A double click would otherwise show a message about the run it started. | Snackbar. |
| Save in progress | Nothing to add: the edit dialog is modal and covers the button. | A shared "busy" flag. |
| Delete, or change of folder, of the collection that ran | `RemoveCollectionAsync` also forgets its `LastResult`, after stopping the run. The message would describe documents that are gone. | Hide it in the page. |
| Delete and edit texts | The delete question says that the documents leave the search. In the edit dialog, the help of the folder field says that changing it requires indexing again. Neither mentions a run in progress. | A second confirmation. |

**Verified:** during a run, a drag started before a progress update keeps its placeholder and saves the right order, also when the run
ends in the middle of the drag. The tooltip, the keyboard focus on another card and an open edit dialog are kept. Leaving the page and
coming back shows the run. A second tab shows the same progress and result.

### Defect found: long names and paths cover the buttons

The card uses the class `text-truncate`, which does not exist in MudBlazor. A long path is therefore written over the date, the new
button and the icons, and the page scrolls sideways. Fix it here, because the new button is what gets covered: `Truncate="true"` on both
`MudText`, and `Inline="false"` on the tooltip of the path. Verified.

## Texts

New keys go in `Strings.resx` **right after `Collections_Deleted`**, away from the `Search_*` keys of #30.

| Key | Value |
|---|---|
| `Collections_Index` | `Indexar` |
| `Collections_Index_Preparing` | `Verificando a pasta…` |
| `Collections_Index_Progress` | `Indexando {0} de {1}` |
| `Collections_Index_ProgressLabel` | `Progresso da indexação` (`aria-label` of the bar) |
| `Collections_Index_Cancel` | `Cancelar indexação` (tooltip and `aria-label`) |
| `Collections_Index_Cancelling` | `Cancelando…` |
| `Collections_Index_Done` | `Indexação concluída` |
| `Collections_Index_Cancelled` | `Indexação cancelada` |
| `Collections_Index_CancelledHint` | `Indexe de novo para continuar.` |
| `Collections_Index_EmptyFolder` | `Não há arquivos nesta pasta. As subpastas não são indexadas.` |
| `Collections_Index_Indexed_One` / `_Many` | `{0} arquivo indexado` / `{0} arquivos indexados` |
| `Collections_Index_Removed_One` / `_Many` | `{0} arquivo removido da pesquisa` / `{0} arquivos removidos da pesquisa` |
| `Collections_Index_Skipped_One` / `_Many` | `{0} arquivo sem alterações` / `{0} arquivos sem alterações` |
| `Collections_Index_Failed_One` | `{0} arquivo não pôde ser lido e será tentado de novo na próxima indexação. O nome está no log da aplicação (Web).` |
| `Collections_Index_Failed_Many` | `{0} arquivos não puderam ser lidos e serão tentados de novo na próxima indexação. Os nomes estão no log da aplicação (Web).` |
| `Collections_Index_Unsupported_One` | `{0} arquivo de tipo ainda não aceito foi ignorado.` |
| `Collections_Index_Unsupported_Many` | `{0} arquivos de tipos ainda não aceitos foram ignorados.` |
| `Collections_Index_Error_AlreadyRunning` | `Já há uma indexação em andamento.` (also the tooltip of the disabled button) |
| `Collections_Index_Error_CollectionNotFound` | `A coleção não foi encontrada. Ela pode ter sido removida.` |
| `Collections_Index_Error_FolderUnavailable` | `Não foi possível abrir a pasta. Verifique se ela existe, se a unidade está conectada e se você tem acesso. Nada foi removido da pesquisa.` |
| `Collections_Index_Error_Unexpected` | `A indexação falhou. Tente de novo. Se o erro continuar, feche e abra o InfoPhoenix; os detalhes estão no log da aplicação (Web).` |
| `Collections_Field_PathEditHelp` | `Se a pasta mudar, os documentos da pasta atual saem da pesquisa e será preciso indexar de novo.` |
| `Collections_Delete_Message` (changed) | `Excluir a coleção "{0}"? Os documentos dela sairão da pesquisa. Os arquivos da pasta não serão apagados nem alterados.` |

### Result message

Title, then the counts that are not zero, then one sentence each for failed files, unsupported files and the hint.

| Case | Text | Color |
|---|---|---|
| Success | `Indexação concluída: 12 arquivos indexados, 1 arquivo removido da pesquisa, 300 arquivos sem alterações.` | Success |
| Nothing changed | `Indexação concluída: 300 arquivos sem alterações.` | Success |
| Failures | `Indexação concluída: 3 arquivos indexados. 1 arquivo não pôde ser lido e …` | Warning |
| Only unsupported files | `Indexação concluída. 4 arquivos de tipos ainda não aceitos foram ignorados.` | Success |
| All counts zero | `Indexação concluída. Não há arquivos nesta pasta. As subpastas não são indexadas.` | Success |
| Cancelled | `Indexação cancelada: 10 arquivos indexados. Indexe de novo para continuar.` | Info (Warning with failures) |
| Error | The text of the `IndexingError` | Error |

## Developer tasks (build order)

1. **`IndexingService`** (AC2, AC4):
   - `DismissLastResult()`: sets `LastResult` to null.
   - `RemoveCollectionAsync`: after waiting for the run, `if (LastResult?.CollectionId == collectionId) LastResult = null;`.
2. **`Strings.resx`**: the texts above. (AC5)
3. **`Components/Pages/IndexingMessage.cs`** (AC4, AC5): internal static class with `GetSeverity(IndexingResult)` and
   `Format(IndexingResult, IStringLocalizer<Strings>)`. A C# class, not Razor code, so that it can be tested. A small local function
   chooses `_One` or `_Many` and returns nothing for zero.
4. **`Collections.razor`** (AC1 to AC5):
   - `@implements IDisposable`; subscribe in `OnInitializedAsync` **before** the first load, unsubscribe in `Dispose`.
   - The handler:

   ```csharp
   // Raised on a background thread.
   private void OnIndexingChanged() => _ = InvokeAsync(async () => {
       if (Indexing.Current is null) {
           _cancelling = false;
           await RefreshLastIndexedAtAsync(); // the collection of LastResult: Service.GetAsync, then copy only the date
       }

       _container?.Refresh();
   });
   ```

   - The row: `MudPaper` now holds the existing flex row in an inner `div`, and below it the result. Read `Indexing.Current` once per
     use (`is { } run`), because it changes on another thread.
   - Progress: `MudProgressLinear` with `Indeterminate="run.Total == 0"`, `Max="Math.Max(run.Total, 1)"`, `Value="run.Done"`,
     the `aria-label` and **`aria-live="off"`** (see Accessibility).
   - Result: `<div role="status">` always present, with the `MudAlert` inside when `LastResult` is of this collection and this
     collection is not running. `Dense`, `ShowCloseIcon`, and `Style="color: var(--mud-palette-text-primary);"`.
   - `_deletingId` is set, followed by `Refresh()`, before `Service.DeleteAsync`. Cancel and dismiss also call `Refresh()`.
   - The truncation fix above.
5. **`CollectionDialog.razor`**: when editing, the folder field uses `Collections_Field_PathEditHelp`. (AC5)
6. **Tests**, below.

With the prototype, the Web project builds without warnings. Only the two cases of
`WhenDeletingOrMovingTheCollectionBeingIndexed_ThenItsRunStopsAndItsDocumentsGo` fail, because they expect the old `LastResult`:
change that line to expect null.

## Accessibility

- MudBlazor gives a bar with a value `aria-live="polite"`, which would announce every update. `aria-live="off"` overrides it (verified in the HTML).
- Only the result is announced, once, by `role="status"`.
- The default text of a `MudAlert` has a contrast of 2.9 to 4.8 in our five themes, mostly below the 4.5 of WCAG AA. With the normal text color it is
  9.6 or more in all of them, light and dark (measured). The icon keeps the color of the severity.

## Test strategy

No bUnit, as decided in #8. The logic is in two classes that can be tested without a browser.

| AC | Test | Type |
|---|---|---|
| AC4, AC5 | `Components/Pages/IndexingMessageTests`, with the `IStringLocalizer<Strings>` of the factory: the **exact text** and the severity of each row of the result table, with 1 and with 2 of every count. A missing key returns its own name, so the exact text also proves that the keys exist. | Unit |
| AC5 | `StringsTests`: one text per `IndexingError`, like the one for `CollectionError`. The literal keys in Razor are already covered. | Unit |
| AC4 | `IndexingServiceTests`: `DismissLastResult` clears it; deleting or moving the collection that ran clears it; deleting **another** collection keeps it. | Integration |
| AC1, AC2, AC3 | The service side is covered by #28; the page by the manual check. `PageRoutingTests` still opens `/collections`. | Integration (existing), manual |

## Manual check (owner)

### Preparation

Use a **normal PowerShell window, not "Run as administrator"**: an administrator can list a denied folder, and check 8 would prove nothing
(verified both ways). Close the installed InfoPhoenix first (tray icon > "Fechar"), because only one App can run.

```powershell
$t = 'C:\Temp\ip29'
New-Item -ItemType Directory -Force "$t\data", "$t\grande", "$t\pequena", "$t\negada" | Out-Null
$text = 'contrato documento pesquisa ' * 1500
1..1500 | ForEach-Object { [IO.File]::WriteAllText("$t\grande\$_.txt", "$_ $text") }
1..3 | ForEach-Object { [IO.File]::WriteAllText("$t\pequena\$_.txt", "texto $_"); [IO.File]::WriteAllText("$t\negada\$_.txt", "texto $_") }
Set-Content "$t\pequena\a.pdf" 'x'

cd C:\Workspace\InfoPhoenix_v3\.claude\worktrees\29
dotnet build InfoPhoenix_v3.slnx
$env:InfoPhoenix__DataDirectory = "$t\data"      # only for this window; the App passes it on to the Web
dotnet run --project src/Nameless.InfoPhoenix.App
```

Open InfoPhoenix from the tray icon. **"Coleções" must be empty. If your own collections are there, stop:** the variable was not set.
The database, the index and the Web log are in `C:\Temp\ip29\data`. Your real data is not opened. Only the App itself still writes a few lines
to its usual log (`win-*.log`), so the tray item "Ver logs da aplicação" does not show the Web log of this check; open it in
`C:\Temp\ip29\data\logs`.

Create the collections Grande, Pequena and Negada, one for each folder.

### Checks

1. **Index** (AC1): "Indexar" on Pequena shows 3 files indexed and 1 ignored, and the date. Again: 3 without changes. Add a `.txt`
   and index: 1 indexed, 3 without changes. Close the message, go to "Pesquisa" and back: it stays closed.
2. **During a run** (AC2): "Indexar" on Grande. The numbers grow and all "Indexar" buttons are disabled, with a tooltip on the others.
   Drag Pequena to another place, rename it, and create and delete a collection. Everything works.
3. **Leave and come back** (AC3): go to "Pesquisa" and back during the run, then close the tab and open it again. The run is still there. A
   second tab shows it too.
4. **Cancel**: the message says how many files were indexed. "Indexar" again: the next run does only the rest.
5. **Failed file** (AC4): change `pequena\1.txt`, then hold it open and index. The message mentions 1 file that could not be read, and
   its path is in the Web log. In another window:
   `$f = [IO.File]::Open('C:\Temp\ip29\pequena\1.txt', 'Open', 'Read', 'None')`; to release it, `$f.Dispose()`. Index again: 1 indexed.
6. **Close the App during a run** (pending from #28): prepare the files again with the block below, start Grande, and at about 200 files use
   tray > "Fechar". Within a few seconds `Get-Process Nameless.InfoPhoenix.Web` finds nothing. Start the App again from the first window and
   index Grande: the files indexed plus the files without changes are 1500, and the second number is not zero. Index once more: 1500 without changes.

   ```powershell
   Get-ChildItem C:\Temp\ip29\grande | ForEach-Object { $_.LastWriteTime = Get-Date }
   ```

7. **Kill the Web during a run** (pending from #28): prepare the files again, start Grande, and at about 200 files run
   `Stop-Process -Name Nameless.InfoPhoenix.Web -Force` in another window (the installed App is closed, so this is the test one). The page says that it
   lost the connection. Open InfoPhoenix from the tray again and index Grande: same numbers as in check 6.
8. **Denied folder** (pending from #28): index Negada (3 files). Then deny, index, allow and index again:

   ```powershell
   icacls C:\Temp\ip29\negada /deny "${env:USERNAME}:(RD)"
   # "Indexar" on Negada: "Não foi possível abrir a pasta…", and the date does not change
   icacls C:\Temp\ip29\negada /remove:d "$env:USERNAME"
   # "Indexar" on Negada: 3 files without changes, so nothing was removed
   ```

9. **Edit and delete during a run**: prepare the files again and start Grande. Edit it and choose another folder: the run stops, the date
   is "Nunca" and there is no message. Set the first folder back, start again and delete it during the run: the card disappears, and the files are still on disk.
10. **Look**: the running card and a result with a failed file, in two themes, light and dark. A long path ends in "…" and covers nothing.

### Cleanup

Tray > "Fechar", close the PowerShell windows, then `Remove-Item C:\Temp\ip29 -Recurse -Force`. The installed InfoPhoenix opens with its own data.

## Security

No new entry point and no new input: the page sends only the id of a card it shows. Texts are rendered as text, not as HTML. The messages show
counts only; paths stay in the log, as in #28.

## Accepted behaviour

- **Only the last result is kept.** Indexing a second collection replaces the message of the first. The log keeps all of them.
- **A cancelled run of a new collection still shows "Nunca"**, although its first files can already be found. The message says to index again.
- **Page opened again while a cancel waits** for a file: the cancel button is enabled again. Clicking it does no harm.
- **Another tab** is not blocked while this one saves or deletes, and does not learn of a deleted collection until it is reloaded. Its "Indexar"
  then shows that the collection was not found (verified).
- **Esc while the edit dialog saves** closes it and frees the button before the save ends. A run started then can index the old folder, and
  the next one repairs it (#28). The save normally takes milliseconds.
- **Database error while reading the new date**: the card keeps the old date until the page is reloaded.

No ADR needed: a routine UI feature on an existing service, with no new package, schema change or external API.

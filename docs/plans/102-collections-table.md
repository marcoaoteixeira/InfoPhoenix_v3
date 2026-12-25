# #102 – Collections as a table, with "Indexar todas" – plan

Ticket: [#102](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/102) (epic #93 "UI redesign") ·
Stack: .NET 11, Blazor Server + MudBlazor 9.16 (`Nameless.InfoPhoenix.Web`) · Split: **BACKEND-ONLY** (one .NET developer builds the UI) ·
UX spec: not needed (the design is the spec, and the texts are below) · ADR: none.

"Verified" means tried in headless Edge with a prototype of this plan, in a copy of the solution. The unit tests were not run against it.

## Who uses the indexing today

Only the collections page starts a run, and only `CollectionService` (delete, change of folder) waits for one. The Tray knows nothing about it: "Fechar"
calls the control API, the host stops, and `IndexingService.StopAsync` ends the run before the index closes. Nothing starts at startup, and there is no
backup or restore yet; it will stop the Web in the same way. The control API does not change.

## Decisions

| Topic | Decision | Alternative (rejected) |
|---|---|---|
| Queue | A list of ids in `IndexingService`. Each run is one task, and the end of a run starts the next one inside the same lock. Whoever deletes a collection waits only for the run of that collection. | One task for the whole queue: a delete would wait for all of it, or need a second signal. |
| Threads | One lock for the changes. `Waiting` and `Results` are immutable collections, so the page reads them without a lock. A cancel is called outside the lock. | Locks in every reader. |
| News to the page | `Changed` now carries the result of the run that ended, or `null`. The page refreshes the date of that collection and announces it. | Comparing the state before and after: a short run can start and end between two renderings. |
| Same collection twice | Ignored while it waits or runs. | An error, as today: nobody would read it. |
| Result | One for each collection, in memory. It stays when the user leaves the page, and goes away when closed, when the collection enters the queue again, when it is deleted or gets another folder, and when the Web restarts. | |
| Order of the queue | The order of the page at the click. Moving a row later does not change it. | |
| Table | Native `<table>`, one `<tbody>` for each collection: the row, and a second row for its result. | `MudTable`: no place for the second row or the drag, and it brings nothing that is needed. |
| Drag | Native drag events of the browser, from the handle. `MudDropContainer` renders `div`s, which cannot be inside a table. As the rows have a `@key`, a run in progress no longer disturbs a drag, and the `Refresh` calls go away. | Keep it and imitate a table with `div`s: worse for a screen reader. |
| Narrow window | The table has a minimum of 780 px and scrolls inside its border. No scroll from 900 px up (verified, and still true with one more button). | Cards below some width: a second layout. |
| Double click | The second click is ignored (`args.Detail > 1`): "Indexar" becomes "Parar" in the same place, so it would stop what the first one started. | |
| Delete dialog | A small component. `ShowMessageBoxAsync` cannot color the button. | An inline `MudMessageBox`: it opened with the title of the previous rendering, "Excluir a coleção “”?" (verified). |
| Snackbar | `BottomCenter`, for the whole application. "Coleção criada." covers "Indexar todas" and "Nova coleção" for some seconds, and takes the click of who creates several collections (verified). | No message. |

## `IndexingService`

`Start` returns nothing now, and `IndexingError.AlreadyRunning`, `LastResult`, `Cancel` and `DismissLastResult` go away.

```csharp
public IndexingProgress? Current { get; private set; }
public bool IsStopping => _cancellation.IsCancellationRequested; // of the current run
public ImmutableList<Guid> Waiting { get; private set; } = [];
public ImmutableDictionary<Guid, IndexingResult> Results { get; private set; } = ImmutableDictionary<Guid, IndexingResult>.Empty;
public event Action<IndexingResult?>? Changed; // the run that ended, or null
internal Task Running { get; private set; } = Task.CompletedTask; // the last run started

public void Start(params IEnumerable<Guid> collectionIds) {
    lock (_lock) {
        foreach (var id in collectionIds) {
            if (Current?.CollectionId != id && !Waiting.Contains(id)) {
                Waiting = Waiting.Add(id);
                Results = Results.Remove(id);
            }
        }

        if (Current is null) {
            StartNext();
        }
    }
}

// Takes it out of the queue, or stops its run and waits for the end.
public async Task StopAsync(Guid collectionId) {
    lock (_lock) {
        Waiting = Waiting.Remove(collectionId);
        if (Current?.CollectionId != collectionId) { return; }
        (cancellation, running) = (_cancellation, Running);
    }

    await cancellation.CancelAsync();
    await running;
}

public void Dismiss(Guid collectionId); // Results.Remove, inside the lock

// Inside the lock. Empty queue: Current = null. Otherwise takes the first, with a new CancellationTokenSource, Current and Running.
private void StartNext();
```

- End of `RunAsync`: `lock { Results = Results.SetItem(collectionId, result); StartNext(); }`, then `Changed?.Invoke(result)`. Every failure is already
  caught there, so the queue goes on.
- `RemoveCollectionAsync`: `await StopAsync(id); Dismiss(id);`, and the rest as today.
- `IHostedService.StopAsync`: inside the lock `Waiting = []` and take `_cancellation` and `Running`; outside, cancel and wait as today. The run in
  progress saves what it read, and no other starts. The Tray still waits 15 s at most for the file being read.
- `IndexAsync` does not change. The readers are still closed after each run, so Word starts again for each collection that needs it.

## `Collections.razor`

Title (`Typo.h4`, `HtmlTag="h1"`) and buttons in a flex row that wraps. "Indexar todas" (outlined) is there when there is a collection, and is disabled
only when all of them wait, run or are being deleted. During a run it adds the missing ones. It has no "stop all" (not in the ticket).

```razor
<div role="status" class="mud-sr-only">@_announcement</div>

@* The arrows on a handle must not scroll the page; Tab must work, so @onkeydown:preventDefault does not serve. *@
<div class="table" onkeydown="if (event.target.draggable && event.key.startsWith('Arrow')) event.preventDefault()"
     ondragover="event.preventDefault()" ondragstart="event.dataTransfer.setData('text/plain', '')">
    <table> thead with 4 <th scope="col">
        <tbody @key="collection.Id" class="@DropClass(collection)" @ondragenter="() => _over = collection"
               @ondrop="() => DropAsync(collection)" @ondrop:preventDefault="true">
            <tr>
                <th scope="row">
                    <span class="handle" @ref="_handles[collection.Id]" role="button" tabindex="0" draggable="true" title aria-label
                          @ondragstart="() => _dragged = collection" @ondragend="() => _dragged = _over = null" @onkeydown=…> icon </span>
                    <span>@collection.Name</span>
                </th>
                <td><div class="folder mono" title="@collection.DirectoryPath"><span>start</span><span>last part</span></div></td>
                <td> progress, "Na fila", or the date </td>
                <td> Indexar or Parar, Editar, Excluir </td>
            </tr>
            @if (result is not null) { <tr><td colspan="4"> the MudAlert of today </td></tr> }
        </tbody>
```

- The three plain `on…` attributes are JavaScript of the browser. Without the one for `dragover` nothing can be dropped: `@ondragover:preventDefault`
  alone does nothing (verified). `setData` and a `span` instead of a `button` are for Firefox (not tried).
- **Row**: progress and texts as today. The button is one `MudButton` that changes text, so the focus stays on it: "Indexar", or "Parar" while it waits or
  runs. It stays enabled while stopping, or the focus would be lost: a second "Parar" does nothing. Its click uses the state that was rendered, not the current one: a "Parar" that comes too late must not start a run.
- **Move**: the row takes the position of the target. `drop-before` or `drop-after` draws a line on that side. `MoveAsync(collection, position)` serves
  drag and arrows, saves with `ReorderAsync` and loads the list as today. In the first and last position the arrow does nothing.
- **Focus**: the browser takes it from the moved row, and Blazor does not give it back (verified). `_focused = collection.Id`, and `OnAfterRenderAsync` calls
  `_handles[id].FocusAsync()`. Four presses in a row work (verified).
- **`Changed`**: with a result, read the date of that collection, set `_announcement`, and `StateHasChanged()`. Nothing is announced for one being deleted. Each `Start` of the page clears the text first: the same result twice would not be read again.
- `_deleting` becomes a `HashSet<Guid>`; "Indexar todas" leaves these out. `_cancelling` and `_container` go away.
- The last part of the folder is `FolderBrowser.GetName(path)` (new), or the whole path when it is empty (`D:\`):
  `Path.GetFileName(Path.TrimEndingDirectorySeparator(path.Trim()))`.

**`Collections.razor.css`**: `.table` has `overflow-x: auto`, border, radius and the surface color. `table { min-width: 780px; table-layout: fixed; }`; name
28%, last indexing 184 px, actions 220 px, folder the rest. For #65, one more `MudIconButton` (48 px) and 268 px. Names wrap (`overflow-wrap: anywhere`).
`.folder` is flex and both parts are cut with "…"; the last one has `flex: none; max-width: 100%`, so the start is cut first. The handle is 44 px and has
its own `:focus-visible`.

## Dialogs

**`CollectionDialog.razor`**

- Folder first, with an outlined button "Procurar…" beside it instead of the icon. The width of the field is set on
  a `div` around it: `flex-basis` in the `Style` of `MudTextField` made the field 280 px tall. `DefaultFocus="DefaultFocus.FirstChild"` on `MudDialog`: with `AutoFocus`
  alone the focus was not in the field (verified).
- `_nameTyped` is true for an existing collection, and after the user leaves something in the name field. An empty name takes the suggestion again.
  While it is false, each change of the folder sets the name to `GetName(folder)` and clears its error. `D:\` suggests nothing. A name already in use is
  suggested too, and the save shows the message of today. An emptied name stays empty until the folder changes.
  Its help text, "Sugerido pelo nome da pasta…", is there only for a new collection.
- The checkbox is there only for a new collection. After a successful `CreateAsync`: `if (_indexNow) Indexing.Start(result.Collection!.Id)`, then close.
- Button "Criar coleção", or "Salvar". Validation, messages and the warning about the folder stay.

**`DeleteCollectionDialog.razor`** (new): no parameters, the message, "Cancelar" and "Excluir coleção" (`Variant.Filled`, `Color.Error`).
`DefaultFocus.FirstChild` gives the focus to "Cancelar". The name is in the title, given to `ShowAsync`; `CloseOnEscapeKey = true`.

**Color of danger**: nothing to change. MudBlazor derives `ErrorDarken` from our `Error`: the hover is `#941f19` in light (8.5:1 with its text) and `#ff7c70` in
dark (6.9:1), the same in all themes (verified).

## Texts (`Strings.resx`)

| Key | Text |
|---|---|
| `Collections_Column_Actions` (new) | Ações |
| `Collections_IndexAll` (new) | Indexar todas |
| `Collections_Index_Label` (new) | Indexar {0} |
| `Collections_Index_Waiting` (new) | Na fila |
| `Collections_Index_Stop` (new) | Parar |
| `Collections_Index_StopLabel` (new) | Parar a indexação de {0} |
| `Collections_Index_Stopping` (new) | Parando… |
| `Collections_EditLabel` (new) | Editar {0} |
| `Collections_DeleteLabel` (new) | Excluir {0} |
| `Collections_Move` (new) | Mover {0} |
| `Collections_Moved` (new) | {0}: posição {1} de {2} |
| `Collections_Announcement` (new) | {0}: {1} |
| `Collections_Field_NameHelp` (new) | Sugerido pelo nome da pasta. Você pode trocar. |
| `Collections_Field_IndexNow` (new) | Indexar assim que a coleção for criada |
| `Collections_Create` (new) | Criar coleção |
| `Collections_Delete_Confirm` (new) | Excluir coleção |
| `Collections_Delete_Title` (changed) | Excluir a coleção “{0}”? |
| `Collections_Delete_Message` (changed) | Os documentos dela saem da pesquisa. Os arquivos continuam na pasta. |
| `Collections_DragHandle` (changed) | Arraste, ou use as setas ↑ e ↓, para mudar a ordem |
| `Collections_Index_Cancelled` (changed) | Indexação interrompida |
| `Collections_Field_Path` (changed) | Pasta dos documentos |
| `Collections_Field_Name` (changed) | Nome da coleção |
| `Collections_Browse` (changed) | Procurar… |

Go away: `Collections_Index_Error_AlreadyRunning`, `Collections_Index_Cancel`, `Collections_Index_Cancelling`. All the others stay.

## Developer tasks (three commits, the application works after each)

1. **Service**: `IndexingService`, `IndexingError`, the tests, and only what today's page needs to compile and work: the new names, the result of its own
   collection, and "Indexar" that queues, with "Na fila" and "Parar". (AC: Index all, except the button)
2. **Table**: page, CSS, `GetName`, texts, snackbar. (AC: Table, "Indexar todas")
3. **Dialogs**, texts, and the shared browser harness: `addCollection` (folder first, then replace the suggested name, "Criar coleção") and `indexAll`. (AC: Dialogs)

## Test strategy

`IndexingServiceTests`. `BlockingReader` also records the paths it reads: that is the order of the runs (two `Changed` calls can cross). A helper waits while
`Current` is not null. New or changed:

- Three started at once run in that order, also with one added during the run; `Waiting` shows them. The same one twice, waiting or running, runs once.
- Stop the running one: it keeps its files and the next one runs. Stop a waiting one: it never runs, has no result, and the run goes on. Stop an idle one: nothing.
- A missing folder in the middle: the others run, and each has its own result. `Start` again removes only the result of that collection.
- Delete or change the folder of a waiting one, and of the running one with another waiting (theory of today, extended): no entries, rows, result or place
  in the queue, and the call returns before the next run ends.
- `StopAsync` of the host with two waiting: the run ends as cancelled, and neither starts.
- Several threads start different collections at once: each runs once and ends with its own documents (replaces the test of "only one is accepted").

`FolderBrowserTests`: `GetName` with `C:\a\b`, `C:\a\b\`, `D:\`, spaces around, empty. `IndexingMessageTests`: "interrompida".

**In a browser** (`architect-ui.js` and `architect-drag.js` in `.claude/state/work/102/` do part of it; they expect to be in the root of the solution):

1. "Indexar todas" with Word documents among them: progress, "Na fila", "Parar" on both, "Parando…", results closed one by one, another page and back.
2. A drag with a real mouse during a run, upwards and downwards, and dropped outside. Arrows during a run, held down: focus, order after F5.
3. 1280, 1180, 1179, 900, 700 and 400 px, with a long name, a long folder and `D:\`.
4. Dialogs: suggestion while typing and from the picker, a name typed and then another folder, name in use, checkbox off, Enter, Escape.
5. "Fechar" in the Tray during a queue, then start again: no error in the log, and the next indexing completes the work.
6. A theme in light and dark. A screen reader: new position and result.

## What the prototype showed (verified)

- Three collections created one after the other: the first runs, the others wait, and each ends with its result, which is still there after another page.
- Drag, arrows with focus and announcement, no scroll of the page, and Tab leaves the handle. No build warnings and no errors in the log.
- Width of the table inside its border: 998 px at 1280, 898 at 1180, 782 at 900. At 700 and 400 px only the table scrolls.

## Accepted behaviour

- Below 900 px the actions may need a sideways scroll.
- While dragging, only the handle follows the pointer; the line shows the place.
- "Indexar todas" while a collection is stopping does not put that one back in the queue.
- A changed folder is not indexed again on its own, as the warning says.

No ADR needed: no new library, no database change, and the same structure as today.

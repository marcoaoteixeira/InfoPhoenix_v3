# #99 – Filter the results by collection – plan

Ticket: [#99](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/99) (epic #93 "UI redesign") ·
Stack: .NET 11, Blazor Server + MudBlazor 9.16 (`Nameless.InfoPhoenix.Web`) · Split: **BACKEND-ONLY** (one .NET developer builds the UI) ·
UX spec: not needed (the design is the spec, and the texts are below) · ADR: none.

## Goal

One menu above the results chooses the collections shown and the grouping, in place of "Lista" and "Por coleção". It works on the results
already on the page. Out of scope: filter or count in the index.

"Verified" means tried in headless Edge with a prototype of this plan, in a copy of the solution.

## Decisions

| Topic | Decision | Alternative (rejected) |
|---|---|---|
| Menu | A native `popover` opened by a `MudButton` with `popovertarget`, with native checkboxes inside. The browser does the rest, without script: Esc and a click outside close it, a click on a checkbox does not, focus goes back to the button, it is above everything, and a screen reader hears "expandido", the group and each "marcado" (verified in the accessibility tree). | `MudMenu`: `AutoClose="false"` keeps it open and Esc works, but its items have the role `menuitem`, which never says whether they are checked, and Tab closes it (verified). |
| Place | Under the whole row (CSS anchor), so the count and the note stay in view and the menu does not move when the text of the button changes. Taller than the window: it scrolls. | Under the button. |
| List of collections | `CollectionService.ListAsync` right after each search, already in the order of the page. It stays until the next search, like the results: a collection created, renamed or deleted meanwhile (in another tab) shows then. | Read when the menu opens: names and numbers could disagree with the results. |
| Filter by name | `CollectionService` refuses two equal names, also in another case, and the groups already use the name. `SearchResult` stays as it is. | By id: one more field, for a case that cannot happen. |
| State | `_hidden` (names) is emptied by each search and not saved. `_shown` is `_results` without them. | – |
| Selected document | Still shown: it stays, with its place in the text. Gone: the first one opens. Nothing shown: `_selected` and `_document` are cleared. Below 900 px it is only cleared, and a wider window opens the first one. While a document loads, the check in `OpenAsync` ignores the late answer, as today. | – |
| Start of the list | `@key="_list"`, a new object for each answer and **each time the first result opens**: the list goes to its top with its groups open, so the opened item is in view. Otherwise the list, its scroll and its closed groups stay. `@key` on each `li` lets the browser keep the place when items above come or go. | Key with the filter: each click would lose the place. |
| Nothing shown | The row says "0 documentos" and the message takes the place of the list. The list keeps its width and the right side is empty, so the button does not move. | The message in the row: it wraps, and the menu moves under the mouse. |
| More than 200 | The row has the count, as always, and a note of its own under it, which stays with any filter. | The note instead of the count, as today: no place for the number of the filter. |

## Code

The whole prototype is in `.claude/state/work/99/architect-prototype.patch`; it can be the starting point.

**`Home.razor`** (`@inject CollectionService CollectionService`): in `.top`, after the status, in place of the two buttons.

```razor
@if (_results.Count > 0) {
    <MudButton Size="Size.Small" Color="Color.Primary" EndIcon="@Icons.Material.Filled.ExpandMore"
               popovertarget="results-menu">@FilterText</MudButton>
    <div id="results-menu" class="menu" popover>
        <fieldset>
            <legend>@L["Search_ShowFrom"]</legend>
            @* for each of _collections, with @key *@
            <label><input type="checkbox" checked="…" @onchange="() => ToggleAsync(collection)" /> name, and its number in _results </label>
        </fieldset>
        <label class="grouping"><input type="checkbox" checked="@_grouped" @onchange="() => SetGrouped(!_grouped)" /> @L["Search_Group"]</label>
    </div>
}
<div class="note" role="status"> Search_CountMax (Typo.caption), when _hasMore </div>
```

```csharp
private async Task ToggleAsync(string collection) {
    if (!_hidden.Remove(collection)) {
        _hidden.Add(collection);
    }

    _shown = [.. _results.Where(result => !_hidden.Contains(result.CollectionName))];
    _message = CountText(_shown.Count);

    if (_selected is null || !_shown.Contains(_selected)) {
        await OpenFirstAsync();
    }
}

private Task OpenFirstAsync() {
    if (_hasPanel && _shown.Count > 0) {
        _list = new object();

        return OpenAsync(_shown[0]);
    }

    _selected = null;
    _document = null;

    return Task.CompletedTask;
}
```

- List and groups use `_shown`; the menu, its numbers and `with-panel` use `_results`.
- `Show` also sets `_shown`, `_hasMore` and `_list`, and empties `_hidden`. `SearchAsync` reads the collections inside its `try`.
- `SetGrouped` and `UiPreferences.GroupResults` do not change, so the choice of #52 stays valid.

**`Home.razor.css`**: `.top` gets `anchor-name`, `gap: 0 4px` (no row gap, or the empty note makes the row taller) and 8 px at the right, so that "200 documentos" and "Todas as coleções" fit in one line
of 300 px. `.menu` has `position-anchor`, `position-area: bottom span-left`, `max-height: calc(100% - 8px)` (with `100%`,
the 4 px margins pushed its bottom out of a 300 px high window) and 260 px. Rows of 44 px. An unchecked box has
`appearance: none` and a border, because the browser paints it white in dark mode.

## Texts (`Strings.resx`)

| Key | Text |
|---|---|
| `Search_AllCollections` (new) | Todas as coleções |
| `Search_SomeCollections` (new) | {0} de {1} coleções |
| `Search_NoCollections` (new) | Nenhuma coleção |
| `Search_ShowFrom` (new) | Mostrar resultados de |
| `Search_Group` (new) | Agrupar por coleção |
| `Search_NothingShown` (new) | Nenhum documento nas coleções marcadas. Marque outra coleção no menu acima. |
| `Search_CountMax` (changed) | Há mais de {0} documentos. Só os {0} primeiros são mostrados e contados. |

Go away: `Search_View`, `Search_ViewList`, `Search_ViewGroups`. With a filter the count uses `Search_Count` and `Search_CountOne`, as without one.

## Developer tasks (build order)

1. **Texts.** (AC: pt-BR)
2. **`Home.razor`**: collections, `_shown`, `_list`, menu, note and message. (AC: all)
3. **`Home.razor.css`.** (AC: menu, more than 200)
4. **Check by hand**, below.

## Test strategy

No new unit test: the filter lives in the page, and nothing changes in the search, the store or the preferences. The existing tests must pass.

**In a browser** (`architect-ui.js` and `architect-two.js` in `.claude/state/work/99/` do most of it):

1. Button and count with all, some, one and no collection. A collection with 0 documents is listed. Order as on the collections page.
2. Keyboard only: open with Enter and Space, Tab through the boxes, Space, Esc: focus is back on the button. A mouse click on a box keeps it open.
3. Hide the collection of the selected document, and another one, at the top and in the middle of the list. Hide all, then show one.
4. The same while a document of several MB loads: list and panel end on the same document, or the panel is empty.
5. Groups: closed ones stay closed until the first result opens. The choice is the same after a restart, and with a preferences file of #52.
6. A new search after a filter: all collections. After a collection is renamed, moved, created and deleted: the new list.
7. More than 200, with and without filter. 1280, 1000, 899 and 500 px; 1000 x 300 px. 14 collections, a long name. Light and dark.
8. Below 900 px: hide the collection of the document that was open, then widen the window.

**`..\98\check.js`** must pass with these changes only (verified: 0 failed; the harness does not change):

- S11: the Tab order is "Pesquisar, Todas as coleções, item, …", with 8 steps instead of 9.
- S10: "Por coleção" and "Lista" become a click on `.menu .grouping input`.
- S12: the message is "200 documentos", and `.note` has the text of `Search_CountMax`.

## What the prototype showed (verified)

- Items 1 to 5, 7 and 8, except the restart (only the saved file was read) and the preferences file of #52. No build warnings.
- 200 results: 15 to 28 ms from a click on a box to the new list.
- In the middle of 200 results, the selected item stays in view when the 87 around it go away and come back.

## Accepted behaviour

- Tab past the last box goes to the list and leaves the menu open over it; Esc closes it from there too, and the focus stays in the list (the browser
  gives it back to the button only from inside the menu).
- With the list at its very top, showing a collection again can put its items above the selected one, out of view. The panel keeps the document.
- The menu needs a browser with CSS anchors, as current Edge and Chrome (only Edge was tried). Without them it opens in a corner of the window and still works.
- Not tried with a screen reader yet.

No ADR needed: no new library, no database change, and the same structure as today.

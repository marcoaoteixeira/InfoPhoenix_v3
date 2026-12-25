# #98 – Results with a reading panel – plan

Ticket: [#98](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/98) (epic #93 "UI redesign") ·
Stack: .NET 11, Blazor Server + MudBlazor 9.16 (`Nameless.InfoPhoenix.Web`) · Split: **BACKEND-ONLY** (one .NET developer builds the UI) ·
UX spec: not needed (the design is the spec, and the texts are below) · ADR: none.

## Goal

After a search the page fills the window: search box on top, results on the left, the selected document on the right. Out of scope: the
collection filter (#99) and the page before the first search (#100), which stays as it is.

"Verified" means tried in headless Edge with a prototype of this plan, in a copy of the solution.

## Decisions

| Topic | Decision | Alternative (rejected) |
|---|---|---|
| When it changes | `_searched` turns on with the first answer, also "no results" or a failure, and stays on. Title, description and help text go away; the box is the same element, so it keeps text and focus. | Only when there are results: the box would jump between two places. |
| Item | A native radio button over the whole item. It is one Tab stop, ↑ and ↓ select and open, it marks the item, and a screen reader says "marcado, 2 de 6". No script, no key handling. | Links or buttons: up to 200 Tab stops between the box and the text. A listbox: needs a script for the keys. |
| Below 900 px | `IBrowserViewportService` of MudBlazor tells the server when the window crosses 900 px. `_hasPanel` then decides everything: radio or link (`target="_blank"`), and whether a document is read. The 900 is in one place. | Both elements in each item, shown by CSS: the server would still read a document that nobody sees. |
| Crossing 900 px | Narrower: the panel is hidden with `visibility`, not removed and still laid out, so match and place in the text are still there on the way back (scroll anchoring of the browser). Wider with nothing selected: the first result opens. | Remove it: the reader loses the place. |
| Last click wins | `_selected` is set before `await ReadAsync`, and the answer is ignored when it is another one by then. A new search clears `_selected`. The previous document stays until the new one is ready (no empty panel in between). | Cancellation tokens. |
| File status | `OpenFileButton` checks the file when it is shown and again on a click, and gives the status with `@bind-Status`. `DocumentViewer` shows the notice. Page and panel only hold the field. The text no longer waits for a slow network folder. | A second copy in the panel. |
| Zoom | The script finds the character in the middle of the view (`caretPositionFromPoint`, then a range over that character, because a caret on a blank line has no rectangle) and brings it back to the same height. One code for sheet and panel, in place of the formula with the scale. | Nothing: one step in a long text moved the reader many pages (verified). |
| Large document | The browser lays out the whole text at each zoom step, 0.7 s for 4.6 MB. Accepted, see the numbers. | Blocks with `content-visibility`: 7 ms, but the text must be cut at line breaks in C#, and the scroll height becomes an estimate. |
| Snippet | `SnippetPart` already has the words apart, and `<mark>` replaces `<strong>`: nothing is rendered as HTML. Two lines with `-webkit-line-clamp`. `LengthBeforeMatch` goes from 60 to 30, so the first word found is within two lines of 300 px. `Length` stays: below 900 px two lines take all of it. | Another snippet for the panel. |
| Relevance | On the line of the collection, `.75rem`. Already `null` in a search with only exclusions. | On the line of the name: "Relevância: 100%" cuts long names. |

## Code

**`Home.razor`** (`@implements IAsyncDisposable`, `@inject IBrowserViewportService Viewport`)

```razor
<div class="@(_searched ? "search searched" : "search")">
    @if (!_searched) { title and description }
    <form> as today, HelperText only before the first search </form>
    <datalist> as today </datalist>
    <div class="@(_hasPanel && _results.Count > 0 ? "body with-panel" : "body")">
        <div class="results">
            <div class="top"> role="status" with the message (Typo.subtitle2), and the two view buttons as today </div>
            @if (_results.Count > 0) {
                <div class="list" role="group" aria-label="@L["Search_Results"]" @key="_results"> groups or items </div>
            }
        </div>
        @if (_selected is not null) {
            <section class="panel" aria-label="@L["Search_Reading"]">
                <div role="status"> @_panelMessage </div>
                @if (_document is not null) {
                    <ReadingPanel Document="_document" Address="@Address(_document.File.Id)" @key="_document" />
                }
            </section>
        }
    </div>
</div>

<li>
    <div class="name">
        @if (_hasPanel) {
            <input type="radio" name="result" aria-label="@($"{result.FileName}, {result.CollectionName}")"
                   checked="@(result == _selected)" @onchange="() => OpenAsync(result)" />
            <span>@result.FileName</span>
        } else {
            <a href="@Address(result.DocumentId)" target="_blank">@result.FileName</a>
        }
    </div>
    <div class="collection"> name, and the relevance when there is one </div>
    <div class="snippet"> parts, with <mark> </div>
</li>
```

```csharp
private const int PanelMinWidth = 900;

// OnAfterRenderAsync, firstRender. DisposeAsync unsubscribes.
await Viewport.SubscribeAsync(_viewportId, OnWindowChangedAsync, new ResizeOptions {
    BreakpointDefinitions = new() { [Breakpoint.Xs] = 0, [Breakpoint.Sm] = PanelMinWidth }
});

// The width, and not the breakpoint: the first event comes with the breakpoints of MudBlazor (verified).
private Task OnWindowChangedAsync(BrowserViewportEventArgs window) => InvokeAsync(async () => {
    _hasPanel = window.BrowserWindowSize.Width >= PanelMinWidth;

    if (_selected is null) {
        await OpenFirstAsync();
    }

    StateHasChanged();
});

private Task OpenFirstAsync() => _hasPanel && _results.Count > 0 ? OpenAsync(_results[0]) : Task.CompletedTask;

private async Task OpenAsync(SearchResult result) {
    _selected = result;
    _panelMessage = null;
    StateHasChanged(); // the list and the mark, before the document is read
    // ReadAsync(result.DocumentId, _searchedText); null → Document_NotFound; exception → LogDocumentFailure and Document_Failed
    if (_selected == result) { /* set _document and _panelMessage */ }
}

// Every answer of a search: also the word required, no results and a failure.
private void Show(string? message, IReadOnlyList<SearchResult> results); // sets both, _searched = true, _selected = _document = null
```

- `SearchAsync` calls `OpenFirstAsync` last, after `_searching = false`: another search can start while a document is loading.
- `IndexedDocument.IndexedAt` has the date of the panel and of the document page, and now when the row has none yet.
- The group headings become `h2`, as the document name in the panel. The key of a group is only its name, because `.list` has the results.

**`ReadingPanel.razor`** (new, with `.css`): name (`Typo.h6`, `HtmlTag="h2"`, cut with "…", whole in `title`), `Document_Details`, `OpenFileButton`,
"Expandir" (`MudButton` with `Href`, `Target="_blank"`, icon `OpenInNew`), and `<DocumentViewer InPanel="true" … />`.

**`OpenFileButton.razor`** (new): parameters `File`, `Status`, `StatusChanged`. `OpenFileAsync` and `UpdateFileStatusAsync` move from
`Document.razor`, with the same log and message.

**`DocumentViewer`**: parameters `FileStatus` (the notice, moved from `Document.razor`, is its first row) and `InPanel` (class `in-panel`, and no
`focusContent`). In the script, `setZoom` becomes:

```js
const caret = document.caretPositionFromPoint(x, y); // the middle of the view, as today
const character = document.createRange(); // the character after the caret, when it is in a text
const before = character.getBoundingClientRect();
// --zoom and setHeight, as today
const after = character.getBoundingClientRect();

content.scrollBy(after.x - before.x, after.y - before.y);
```

```css
.in-panel :is(.desk, .page, .sheet) { width: auto; }
.in-panel .page { height: auto !important; } /* the script sets it for the sheet */
.in-panel .sheet { padding: 0; border: 0; font-size: calc(1rem * var(--zoom) / 100); transform: none; background-color: transparent; }
```

**`Home.razor.css`**: `.searched { display: flex; flex-direction: column; height: 100dvh; min-height: 420px; }`; `.body` and `.with-panel .panel` are flex with
`min-height: 0` and `min-width: 0`; `.panel` without `.with-panel` is `visibility: hidden` and `position: absolute` over `.body` (`position: relative`), and not `display: none`, which would lose the place in the text. `.results` is 360 px, 300 px below 1180 px, and the whole width
without panel. `.list` has `overflow-y: auto`. The radio and the `a::after` cover the `li` (`inset: 0`), the radio with `opacity: 0`.
`li:has(:checked)` gets `--app-accent-soft`, `li:has(:focus-visible)` an outline inside the item. Surface color behind box and list.

**`app.css`**: `.mud-main-content:has(.searched) > .mud-container { max-width: none; padding: 0 !important; }`.

**The date leaves the list**, so it goes away with its tests: `SearchResult.IndexedAt`, and `ListSearchInfoAsync` becomes
`ListCollectionNamesAsync` (`IReadOnlyDictionary<Guid, string>`). The panel has the date in `Document.File`.

## Keyboard and screen reader

Tab: box, Pesquisar, Lista, Por coleção, **list**, Abrir arquivo, Expandir, **text**, matches, zoom (verified). Focus stays in the box after a search, and in
the list after a selection. The status says the number of documents, the radio says name, collection, "marcado" and position. The panel
announces only a failure: a new document is already said by the item. Not tried with a screen reader yet. Below 900 px the items are links, as today.

## Texts (`Strings.resx`)

| Key | Text |
|---|---|
| `Search_Results` (new) | Resultados |
| `Search_Reading` (new) | Leitura do documento |
| `Search_Expand` (new) | Expandir |
| `Search_ExpandTitle` (new) | Abrir o texto em uma nova aba |
| `Search_CountOne` (changed) | 1 documento |
| `Search_Count` (changed) | {0} documentos |

Goes away: `Search_IndexedOn`. All the others stay.

## Developer tasks (build order)

1. **Search**: `LengthBeforeMatch`, and the date out of `SearchResult` and `DocumentStore`, with the tests. (AC: item)
2. **`OpenFileButton`**, notice and `InPanel` in `DocumentViewer`, `setZoom`; `Document.razor` uses them. (AC: notices, zoom)
3. **`ReadingPanel`** and the texts. (AC: panel)
4. **`Home.razor`**, its CSS and `app.css`. (AC: the others)
5. **Check by hand**, below.

## Test strategy

`SnippetTests`: 6 cases expect 30 characters before the match instead of 60 (`Words(14)` becomes shorter, and the text after it longer).
`SearchServiceTests`: the two tests of the date go away; collection name, relevance and exclusions are already covered.

**In a browser** (`architect-ui.js`, `-perf.js`, `-zoom.js`, `-files.js` and `-cross.js` in `.claude/state/work/98/` do most of it):

1. Search: focus still in the box, first result open at its first match, number above the list. List and text scroll on their own.
2. ↓ held down, and fast clicks: item and panel end on the same document. A closed group is skipped.
3. A new search while a large document is loading: only the new results and their first document.
4. No results, nothing indexed, a word required, more than 200, only exclusions (no relevance).
5. 1280, 1180 (menu open and collapsed), 1179, 900, 899 and 500 px; 1000 x 300 px. Across 900 px in both directions, with and without a document.
6. Below 900 px: a click opens a new tab, and the server reads no document after a search.
7. Changed and missing file, in the panel and on the document page. A document removed from the index, then selected.
8. Zoom in the panel at the middle of a long text, 50% to 150%: same place, no sideways scroll. The same on the document page, which now uses the new `setZoom`.
9. Zoom in the panel, then "Expandir": same zoom. Latest searches are still offered. Groups as saved after F5.
10. A theme in light and dark. A screen reader: number of documents, selected item.

## What the prototype showed (verified)

- Items 1 to 8, except nothing indexed, more than 200, a document removed from the index, and the menu collapsed by the user. No build warnings.
  Of the 459 tests, only the 6 cases of the snippet fail.
- 200 results: 0.2 s from Enter to the list, as on `main`, and the first document right after. Another document: about 20 ms.
- 4.6 MB with 20,000 matches: 1.2 s from Enter to the document, 1.0 to 1.1 s to change to it, 21 to 27 ms for a match, 0.64 to 0.76 s for a zoom step.
  A drag from 50% to 150% took 1.8 to 2.7 s, because the browser skips steps. With 0.5 MB, about 0.1 s for a step.
- Zoom in a text half verses, half prose: the match moved 0 px from 100% to 150%, to 50% and back. On the sheet, up to 5 px.

## For #99 and #100

- #99: its menu takes the place of the two buttons in `.top`. The filter applies to `_results`; when `_selected` is not among the shown ones, call
  `OpenAsync` with the first, or clear `_selected` and `_document`.
- #100: `_searched` separates its page from the results. "Pesquisa" in the menu is the same address, so Blazor does not create the page again:
  it must be reset. `FocusOnNavigate` in `Routes.razor` focuses the first `h1`, which would take the focus from the box.

## Accepted behaviour

- Below 420 px of height the whole page scrolls, so that the text keeps some lines.
- Close to 900 px the bar has two rows.
- A middle click on an item does nothing while there is a panel; "Expandir" opens the tab.
- A document of several MB takes about a second to open or to zoom.

No ADR needed: no new library, no database change, and the same structure as today.

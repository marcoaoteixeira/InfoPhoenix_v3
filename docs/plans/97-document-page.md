# #97 – Document page and shared viewer – plan

Ticket: [#97](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/97) (epic #93 "UI redesign") ·
Stack: .NET 11, Blazor Server + MudBlazor 9.16 (`Nameless.InfoPhoenix.Web`) · Split: **BACKEND-ONLY** (one .NET developer builds the UI) ·
UX spec: not needed (the design is the spec, and the texts are below) · ADR: none.

## Goal

The document page gets the header and the bottom bar of the design, without the menu. The text, matches and zoom become `DocumentViewer`,
which the panel of #98 reuses. Out of scope: the panel, its plain text, and new links to this page.

"Verified" means tried in headless Edge with a prototype of this plan, in a copy of the solution. The decisions of
[#68](68-document-sheet-zoom.md) about the sheet, the transform and the script stay, except where the table says otherwise.

## Decisions

| Topic | Decision | Alternative (rejected) |
|---|---|---|
| Layout | `BaseLayout` has the popover, dialog and snackbar providers and the error bar. The page uses it, and `MainLayout` is nested in it (`@layout BaseLayout`). Theme and mode already come from `AppearanceProvider`. | A second layout with copies of the four. |
| Full path | In the header, beside "proverbs, indexado em …", or on its own line when both do not fit. Cut with "…", whole in `title`, with a copy button. | A strip of its own: it always takes height. Only a copy button: the path is not visible. |
| Notices | A strip between header and text, only when there is one. It does not scroll away. | At the start of the text: the page opens at the first match, so nobody would see it. |
| Long texts | Name, path and search stay on one line, cut with "…", whole in `title`. The header wraps by itself (flex), without breakpoints. | Wrapping: 200 characters of each made a header of 285 px at 700 px. |
| Matches | As today: `_current` in the viewer, which renders again. 15 to 30 ms for a step in a text of 4.6 MB with 20,000 matches. | The script marks the match, and the text renders once. Tried: the same time, for one more component. |
| Announcement | The counter is `role="status"`. It is announced when its text changes, not on each render: three zoom steps changed nothing in it (verified). | An extra hidden live region. |
| Another document (#98) | The parent gives `@key`. A new document is a new component: first match, top of the text, saved zoom. | Reset the fields in `OnParametersSet`, and the scroll in the script. |
| Focus | `.content` is the Tab stop (`tabindex="0"`), named "Texto do documento". The header is no longer inside it, so the reasons of #68 for the stop on the sheet are gone, with `scroll-margin-top`, `role="document"` and the sticky rules. | Keep both elements. |
| Collection name | `FindAsync` joins the collection. Only `ReadAsync` calls it. | A second query with `ListSearchInfoAsync`. |

**DM Mono must load before the text (verified).** When the first mono text appears together with a document of 4.6 MB, the font arrives after it
and the browser lays out everything again: 1.9 s to open instead of 1.3 s. Preloading the font did not help. So the header shows the search from
the first render, before the document is read, and it is 1.3 s again, as today.

## Code

```csharp
// DocumentStore: Join as in ListSearchInfoAsync, with the whole row
public async Task<(DocumentFile File, string CollectionName)?> FindAsync(Guid id, CancellationToken cancellationToken = default)

// SearchService
public sealed record IndexedDocument(DocumentFile File, string CollectionName, IReadOnlyList<SnippetPart> Text);

// UiPreferences: also the initial value of Zoom
public const int DefaultZoom = 100;
```

**`Components/Layout/BaseLayout.razor`** (new): the three providers, `@Body` and `#blazor-error-ui`, moved from `MainLayout`.

**`Components/Pages/DocumentViewer.razor`** (new, with `.css`; `Document.razor.js` becomes `DocumentViewer.razor.js`, with the same functions):

```razor
<div class="viewer">
    <div class="content" tabindex="0" role="region" aria-label="@L["Document_Text"]" @ref="_content">
        <div class="desk">
            <div class="page" style="--zoom: @_zoom" @ref="_page">
                @* .sheet with the text on one line, as today, without tabindex, role and aria-label *@
            </div>
        </div>
    </div>
    <div class="bar">
        <div class="matches">
            <MudText HtmlTag="span" Color="Color.Secondary" role="status" Class="position">@Position</MudText>
            @* Two MudIconButton, KeyboardArrowUp and KeyboardArrowDown, with aria-label and title. Disabled="_matchCount == 0" *@
        </div>
        <ZoomBar Zoom="_zoom" OnZoom="SetZoomAsync" />
    </div>
</div>
```

- `[Parameter, EditorRequired] public required IndexedDocument Document`. Zoom, match count and `_scroll` are set in `OnInitialized`; `Move`,
  `CallScriptAsync` and the script calls come from the page. `firstRender` replaces `_ready`. The log of the script failure uses `Document.File.Id`.
- `Position => _matchCount == 0 ? L["Document_NoMatches"] : L["Document_Position", _current + 1, _matchCount]`. With one match the buttons stay
  enabled: they bring the reader back to it.
- CSS: `.viewer { display: flex; flex: 1; flex-direction: column; min-height: 0; }`; `.content` scrolls with `overflow: auto`, and its 2px
  border gets the accent on `:focus-visible`; `.desk { width: max-content; min-width: 100%; padding: 24px; }` replaces `.canvas` and the
  darker background; `.sheet` has a line and a radius of 4px instead of the shadow; `.bar { display: flex; flex-wrap: wrap;
  justify-content: space-between; }` on the surface color; `.position` has `min-width: 136px` and `tabular-nums`.

**`ZoomBar.razor`**: the slider is 140px wide, and the percentage is a `MudButton` with `title="@L["Zoom_Reset"]"` that calls
`ChangeAsync(UiPreferences.DefaultZoom)`. Border and background go to `.bar` of the viewer.

**`Document.razor`**: `@layout BaseLayout`; loads the document, and has the header, the notice and `<DocumentViewer Document="_document" />`.

```
| [logo] proverbs.doc                                   Destaques da pesquisa *(prove)  [Abrir arquivo] |
|        proverbs, indexado em 24/12/2026  C:\…\proverbs.doc [copy]                                     |
| (!) O arquivo foi alterado …                                              only when there is a notice |
```

- The logo links to the start page, with `alt="InfoPhoenix"` and class `brand` (focus outline of #96). The name is `Typo.h6` with
  `HtmlTag="h1"`, and is the `PageTitle`; until the document is read, and without one, both are "Documento".
- The search is in the header from the first render, when `q` is not blank. Path, copy and "Abrir arquivo" (outlined) need the document.
- The messages "not found" and "failed" are a `role="status"` below the header.
- `.header` wraps; the name block is `flex: 1 1 400px`, the search has `max-width: 440px`, the two details are in a flex row that wraps. All
  flex children between them and the text have `min-width: 0`. `.header ::deep .cut` has the three rules of the ellipsis, because MudBlazor has
  no class for it. `.document` is `height: 100dvh`.

**`app.css`**: the two rules with `.mud-main-content:has(.document)` go away. #98 writes them again with its own class.

## Texts (`Strings.resx`)

| Key | Text |
|---|---|
| `Document_Details` (new) | {0}, indexado em {1} |
| `Document_Search` (new) | Destaques da pesquisa |
| `Document_Position` (new) | Ocorrência {0:N0} de {1:N0} |
| `Document_NoMatches` (new) | Nenhuma ocorrência |
| `Zoom_Reset` (new) | Voltar a 100% |
| `Document_Previous` | Ocorrência anterior |
| `Document_Next` | Próxima ocorrência |
| `Document_OpenFile` | Abrir arquivo |

Goes away: `Document_Matches`. The other `Document_*` and `Zoom_*` stay. The date is `dd/MM/yyyy` in local time, as in the results.

## Developer tasks (build order)

1. **Collection name** in `FindAsync`, `IndexedDocument` and `ReadAsync`, with the tests. (AC: collection)
2. **`BaseLayout`** and `MainLayout`. (AC: no menu, theme and mode)
3. **`DocumentViewer`**, `ZoomBar`, `DefaultZoom` and texts. (AC: bar, zoom, sheet, highlights, large document)
4. **`Document.razor`** with the header and notices, and `app.css`. (AC: address, header, path, notices, not indexed)
5. **Check by hand**, below.

## Test strategy

`SearchServiceTests.ReadAsync_WhenTheRowAndTheEntryExist_…` also expects the collection name, with two collections in the database. The missing
row and entry are already covered. `StringsTests` covers the keys.

**In a browser**, with a separate data directory (`architect-check.js` and `architect-perf.js` in `.claude/state/work/97/` do most of it):

1. From a result: new tab, name in the title, no menu. F5 shows the same. Without `q`: no search in the header, "Nenhuma ocorrência", buttons disabled.
2. "Próxima ocorrência" from the last match goes to the first, and back. The same with one match. A screen reader says the new position.
3. Zoom to 130%: the match stays in place. Click on the percentage: 100%, also after F5.
4. Name, path and search of 200 characters at 1280, 900, 700 and 400 px: nothing outside the window, and the text has most of the height.
5. Changed file, missing file ("Abrir arquivo" disabled), and a document no longer indexed.
6. Tab: text, matches, zoom. Shift+Tab goes back to the header. Page Down scrolls right after opening.
7. 5 MB with 20,000 matches: opening, moving and zooming as on `main`.
8. A theme in light and dark. Copy the path: the message appears. The other pages still have menu, messages and dialogs.

## What the prototype showed (verified)

- Items 1 to 5, except F5, the voice of a screen reader and the zoom after F5. Item 7: open 1.3 s, move 15 to 30 ms, zoom 70 to 90 ms, as on `main`.
- The header has 86 px at 1280 px, with a path that needs its own line, and 132 px from 900 to 400 px, with texts of about 100 to 200 characters.
- No build warnings, and the 459 tests of the Web pass.

## For #98

- `@key="_document"` on the viewer. The last click wins in the page, not in the viewer: after `await ReadAsync`, ignore the document when
  the selected id is already another one.
- One `bool` parameter for the panel: a class on `.viewer`, and no `focusContent`, which would take the focus from the list.
- Plain text is only CSS (verified at 560 px): `.desk`, `.page` and `.sheet` with `width: auto`, `.page { height: auto !important; }`, and `.sheet`
  without transform, padding and line, with `font-size: calc(1rem * var(--zoom) / 100)`. From 100% to 150% the match moved 49 px.
- "Abrir arquivo", the file status and the notice stay in the page. #98 moves them to a component when the panel needs them too.

## Accepted behaviour

- A cut path or search is whole only with the mouse over it, or after copying the path. Screen readers get it whole.
- A very large document opened **without** `q` may take 0.6 s more, because of DM Mono (not measured). The application always sends `q`.

No ADR needed: no new library, no database change, and the same structure as today.

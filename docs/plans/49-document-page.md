# #49 – Document page – plan

Ticket: [#49](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/49) (epic #48 "Search the index") ·
Stack: .NET 11, Blazor Server + MudBlazor (`Nameless.InfoPhoenix.Web`) · Split: **BACKEND-ONLY** (one .NET developer builds the UI) ·
UX spec: not needed (notes below) · ADR: none.

## Goal

A click on a result opens the document in a new tab: name, full path, all the indexed text with the words searched in yellow, and buttons
to move between them. Out of scope: original layout (#56), open button and file notice (#50), search patterns (#53, #54).

## Public API

```csharp
// Indexing/DocumentIndex.cs – null = the document is not in the index
IReadOnlyList<SnippetPart>? Read(Guid documentId, string searchText);

// Indexing/Snippet.cs – taken out of Create, which now uses it too
static List<SnippetPart> Split(string text, IReadOnlyList<(int Start, int End)> matches, int start, int end);

// Indexing/SearchService.cs – null = no row or not in the index
Task<IndexedDocument?> ReadAsync(Guid documentId, string searchText);
public sealed record IndexedDocument(DocumentFile File, IReadOnlyList<SnippetPart> Text);
public sealed record SearchResult(Guid DocumentId, string FileName, …);   // new first member, for the link

// Documents/DocumentStore.cs
Task<DocumentFile?> FindAsync(Guid id, CancellationToken cancellationToken = default);
```

## Decisions

"Verified" means tried in Edge with a prototype in a copy of this solution.

| Topic | Decision | Alternative (rejected) |
|---|---|---|
| Address | `/documents/{Id:guid}?q=<search text>`. F5 loads the same page again and goes to the first match. | – |
| Search text | Sent as typed. `Read` finds the words with the code of `Search` (`GetTerms` + `FindMatches`), so #53 and #54 change it in one place and the link stays the same. | Positions in the address: long, and wrong after a new indexing. |
| Link | A real `<a target="_blank">` on the file name, stretched over the card with CSS. Click anywhere, middle click and Enter work, the search tab keeps its results, and screen readers read only the name (verified). | The whole card inside `<a>`: the link name is the whole snippet. `OnClick`: no middle click. |
| Path and name | From SQLite, the text from the index. The index has no path. | – |
| Whole text | All of it at once, in the normal Blazor page. Ctrl+F of the browser works too. See "Time". | `Virtualize`: Ctrl+F and going to a match stop working. |
| JavaScript | **None of our own:** MudBlazor's `IScrollManager.ScrollIntoViewAsync` and the browser's `navigator.clipboard.writeText`, called by `IJSRuntime` (verified). | A `.razor.js` file. |
| Current match | Kept in the page. A click sends about 600 bytes and takes less than 0.1 s, even with 18,000 matches (verified). | – |
| PDF | `ContentOrderTextExtractor.GetText(page, addDoubleNewline: true)`. | – |

### Line breaks

The matches are positions in the original text, so breaks are changed **after** the text is split, and only in the pieces that are
not matches. In `Snippet.Split`:

```csharp
// Word ends paragraphs with \r and table cells with \r\a; \v is a manual line break and \f a page break.
[GeneratedRegex(@"\r\n|\r\a?|\v|\f")]   // each becomes "\n"
private static partial Regex LineBreak();
```

- `white-space: pre-wrap` on the page does the rest, blank lines included. No re-indexing is needed for this.
- `Snippet.Create` uses `Split`, so the result cards improve too: today they show `\a`, `\v` and `\f` as small boxes (verified).
- `SnippetTests` has a case with `\r` as separator that expects it back. It now expects `\n`; the other cases pass unchanged (verified).

### PDF paragraphs

The option adds a blank line where the space between two lines is large. The words are exactly the same with and without it, in
order, in all 12 PDFs tried, so the search does not change. In `proverbs.pdf` the paragraphs come out right. The limits (verified):

- Paragraphs marked only by an indented first line are not separated.
- **In a PDF with wide line spacing (about 1.75 times the font size or more), nearly every line gets a blank line after it.** Word's
  "1.5 lines" is close to that. The text is complete and readable, only stretched.

### Time (verified, debug build, from opening the address to the text on the page)

| Text | Matches | All in one element | In groups of 200 |
|---|---|---|---|
| 1 MB | 3,600 | 0.8 s | 0.3 s |
| 1 MB | 45,000 | **63 s** | 1.0 s |
| 5 MB | 18,000 | 11 s | 1.1 s |

- Blazor's JavaScript gets much slower with many siblings in one element. `Chunk(200)` with a `<span>` for each group solves it, and
  nothing changes on the screen.
- The largest message had 6.6 MB. SignalR's 32 KB limit is only for messages **from** the browser, so no setting changes.
- Prerendering is already off (`App.razor`), so the text is read and sent once.

## Pages

### Search (`Home.razor`)

```razor
<a href="@($"documents/{result.DocumentId}?q={Uri.EscapeDataString(_searchedText)}")" target="_blank">@result.FileName</a>
```

`_searchedText` is the text of the results on the page, saved when the search ends. The box may already hold another text.

New `Home.razor.css`:

```css
/* The link covers the whole card. */
li { position: relative; }
a::after { content: ""; position: absolute; inset: 0; }
a:focus-visible::after { outline: 2px solid var(--mud-palette-primary); }
```

### Document (`Document.razor`)

```
Contrato_Aluguel.docx                              Typo.h4, like the other pages
C:\Docs\Contratos\Contrato_Aluguel.docx [copy]     MudButton, a click copies
[^ Anterior] [v Próxima]                           stays at the top while scrolling

All the text …
```

```razor
<div class="text mud-typography-body1">@{ var match = 0; }@foreach (var group in _document.Text.Chunk(200)) {<span>@foreach (var part in group) {if (part.IsMatch) {<mark aria-current="@(match++ == _current ? "true" : null)">@part.Text</mark>} else {@part.Text}}</span>}</div>
```

- **One line on purpose:** with `pre-wrap`, any space or line break between the tags could show up in the text.
- **Loading:** in `OnInitializedAsync`, inside a `try` like in `Home.razor`. A missing `q` is an empty text: no matches.
- **Tab title:** only the file name. Before it is known, and in the messages, `Document_Title`.
- **Moving:** `_current = (_current + step + _matchCount) % _matchCount`. Then, in `OnAfterRenderAsync` and only when a flag asks for it,
  `ScrollIntoViewAsync("mark[aria-current]", ScrollBehavior.Auto)`. The first render with text does the same, so the page opens at the
  first match. The match goes to the middle of the window, never under the buttons.
- **Buttons:** `Disabled="_matchCount == 0"`, in a `<div role="group">` with `aria-label`. The focus stays on the button, so Enter can be
  pressed again and again (verified).
- **Path:** a `MudButton` with the path as text, a copy icon and `title`; `text-transform: none`, `text-align: start` and
  `overflow-wrap: anywhere`. A snackbar confirms, as on "Coleções", and MudBlazor announces it.
- **Clipboard:** works on `127.0.0.1` and `localhost`, which browsers treat as secure (`127.0.0.1` verified). A `catch (JSException)` with
  an error snackbar is needed: without it the analyzer stops the build (BL0016).

`Document.razor.css`:

```css
.toolbar { position: sticky; top: var(--mud-appbar-height); background-color: var(--mud-palette-background); }
.text { white-space: pre-wrap; overflow-wrap: anywhere; }

/* The same in every theme and mode. */
mark { background-color: #ffeb3b; color: #1b1b1b; }
mark[aria-current] { background-color: #ff9800; outline: 2px solid var(--mud-palette-text-primary); }
```

Contrast in the five themes, light and dark (verified): text on yellow 14:1, on the orange of the current match 8:1, outline against the
page at least 11:1. The outline means the current match does not depend on color alone.

### When there is no document

| Case | What the user sees |
|---|---|
| Id without a row or not in the index | `Document_NotFound`, status 200 |
| Address that is not an id (`/documents/abc`) | the existing "Não encontrado" page, 404, from the `:guid` in the route |
| Index that cannot be opened | `Document_Failed`; the error goes to the log with the id, never the search text |

The two messages go in an element with `role="status"`.

### Texts

After the `Search_*` keys in `Strings.resx`:

| Key | Text |
|---|---|
| `Document_Title` | `Documento` |
| `Document_CopyPath` | `Copiar o caminho` |
| `Document_PathCopied` | `Caminho copiado.` |
| `Document_CopyFailed` | `Não foi possível copiar o caminho.` |
| `Document_Matches` (label of the buttons' group) | `Palavras encontradas` |
| `Document_Previous` | `Anterior` |
| `Document_Next` | `Próxima` |
| `Document_NotFound` | `Este documento não está mais na pesquisa. Indexe a coleção e pesquise de novo.` |
| `Document_Failed` | `Não foi possível abrir o documento. Feche e abra o InfoPhoenix e tente novamente.` |

## Developer tasks (build order)

1. **`Snippet.Split`** with the line breaks, used by `Create`. (AC4)
2. **`DocumentIndex.Read`**: find the document by `DocumentIdField`, then `FindMatches` and `Split`. (AC4, AC5, AC6)
3. **`DocumentStore.FindAsync`** and **`SearchService.ReadAsync`** (the index inside `Task.Run`, as in `SearchAsync`); `DocumentId` in
   `SearchResult`. (AC1, AC9)
4. **`PdfDocumentReader`**: the double newline. (AC4)
5. **`Strings.resx`**, **`Document.razor`** with its CSS and `DocumentLog.cs` (like `HomeLog`). (AC2, AC3, AC5–AC11)
6. **`Home.razor`**: the link and its CSS. (AC1)
7. **Tests**, below, written along with each step.

## Test strategy

| AC | Test |
|---|---|
| AC4 | `SnippetTests`, theory for `Split`: `\r\n`, `\r`, `\r\a`, `\v` and `\f` become one `\n`; a blank line stays; a match right after `\r\a` is still the right word. |
| AC4 | `PdfDocumentReaderTests`: two lines close together and a third far below give a blank line only before the third. The existing comparison of `proverbs.pdf` with `proverbs.txt` keeps the words safe. |
| AC4, AC5 | `DocumentIndexTests`, `Read`: "contratos" marks "contrato" and "Contratos" anywhere in a text longer than a snippet, and the parts joined give the whole text. |
| AC6 | `Read` with the word only in the file name, and with an empty search: the whole text, no match. |
| AC9 | `Read` gives null for an unknown id, an empty index and a removed document. `SearchServiceTests`: `ReadAsync` gives null without a row and without an index entry, and the path and text when both exist. |
| AC10 | `Read` keeps `<b>` and `<script>` as text. The encoding is Razor's. |
| AC8, AC9 | `PageRoutingTests`: `/documents/<guid>?q=a` is 200, `/documents/abc` is 404. |
| AC11 | The existing `StringsTests`. |

`.doc` and `.rtf` need no new test with Word: the breaks are covered in `SnippetTests`. The page has no automated test, as in #30.

### Manual check (owner)

**Never use the real data directory**, and close InfoPhoenix first.

1. Copy the folder `resources/sample_docs/proverbs` to `C:\Temp\ip49\proverbs`, and in the root folder of the repository run
   `dotnet run --project src/Nameless.InfoPhoenix.Web -- --InfoPhoenix:DataDirectory=C:\Temp\ip49\data`. Open the address it prints.
2. Create a collection for `C:\Temp\ip49\proverbs`, click "Indexar" and search `time`.
3. Open each of the six results (click, middle click, and Tab with Enter): new tab, the name as title and heading, separate paragraphs,
   "time" in yellow and the first one in orange. The search tab still has its results.
4. "Próxima" to the last match and once more: back to the first. "Anterior": the last. Then F5: the same page.
5. Click the path and paste it somewhere: the full path, after "Caminho copiado.".
6. Search `pdf`, which is only in a file name: in the opened document nothing is yellow and the buttons are disabled.
7. Switch light and dark, and another theme: the words stay readable.
8. Change one digit of the id in the address: "Este documento não está mais na pesquisa. …".
9. In `C:\Temp\ip49\data\logs`, the words searched must not appear.
10. Press Ctrl+C, then run `Remove-Item -Recurse -Force C:\Temp\ip49`.

## Security

- **Document text never becomes HTML:** plain strings that Razor encodes, no `MarkupString`. `<script>` and `<b>` were shown as text (verified).
- **The search text is in the address** and so in the browser history (D31), but **not in the logs**: requests are logged as `Information`,
  and `appsettings*.json` keep `Microsoft.AspNetCore` at `Warning`. A search in the address was in neither the file nor the console, also when
  the page failed (verified). Do not lower that level.
- The id only selects a row. No path comes from the address, and no file is opened.

## For the pull request

An index made before this ticket still works, but its PDFs have no blank lines between paragraphs. To get them: close InfoPhoenix,
delete `data\index` and index the collections again.

## Accepted behaviour

- `.docx` files can have wide gaps, and lines of PDF and XPS files stay as in the file (F2).
- A scanned PDF has no text, so its page has only the name, the path and the disabled buttons.
- Screen readers are not told which match is the current one after a click; there is no counter either (F3).
- #53 and #54 can find the same word twice, once per pattern or field. `Split` expects matches in order and without overlaps, so those
  tickets must remove the repeated ones.

No ADR needed: no new package, no database change, and the existing pattern for pages.

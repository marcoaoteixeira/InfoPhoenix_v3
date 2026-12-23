# #30 – Basic search – plan

Ticket: [#30](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/30) (epic #24 "Document indexing with Lucene") ·
Stack: .NET 11, Blazor Server + MudBlazor (`Nameless.InfoPhoenix.Web`) · Split: **BACKEND-ONLY** (one .NET developer builds the UI) ·
UX spec: not needed (interaction notes below) · ADR: none.

## Goal

A text box on the Search page that finds documents of all collections: the 50 most relevant, each with file name, collection name and
a snippet. Out of scope: preview, filters, paging, advanced syntax, and search while typing.

## Public API

In the existing `Indexing/` folder:

```csharp
// Indexing/SearchService.cs – singleton, used by the page
public sealed class SearchService(DocumentIndex index, DocumentStore documents) {
    public const int MaxResults = 50;
    Task<IReadOnlyList<SearchResult>?> SearchAsync(string text);   // null = nothing is indexed; empty = nothing found
}

public sealed record SearchResult(string FileName, string CollectionName, IReadOnlyList<SnippetPart> Snippet);
public sealed record SnippetPart(string Text, bool IsMatch);       // plain text, exactly as in the document

// Indexing/DocumentIndex.cs
IReadOnlyList<SearchHit>? Search(string text, int limit);          // by relevance; null = the index is empty
public sealed record SearchHit(Guid DocumentId, string FileName, IReadOnlyList<SnippetPart> Snippet);

// Documents/DocumentStore.cs – ids without a row are left out
Task<IReadOnlyDictionary<Guid, string>> ListCollectionNamesAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default);
```

## Decisions

"Verified" means tried in a prototype in a copy of this solution, with Lucene.NET 4.8.0-beta00018 and MudBlazor 9.16.0. The page was
checked in Edge.

| Topic | Decision | Alternative (rejected) |
|---|---|---|
| Query | Built **directly from the terms** that the index's own analyzer (`IndexWriter.Analyzer`) gives. There is no syntax, so no text can be invalid. `"`, `(`, `*`, `\`, `a:b`, `[a TO` cause no error (verified). | `QueryParser` with `Escape`: "contrato AND", "OR" and an empty text still throw, and "NOT contrato" excludes the word (verified). |
| Words | **All words are required**, each in the text or in the file name. A second word narrows the search, as in Explorer and web search. | Any word: "contrato aluguel" fills the 50 results with documents about only one of them. |
| Text without terms | "de", "não" or "?!" find nothing and show the normal message. | An own message: one more case for little gain. |
| File name | **Searchable**, see below. | Content only: a user looking for a document often remembers its name, and adding it later means rebuilding the index. |
| Reading | A new reader for each search, from the open writer, as `ListDocumentIds` does. It always sees the latest changes, including those of a run in progress, and needs no refresh or lifetime rules. | `SearcherManager`: has to be refreshed and disposed, to save a few milliseconds. |
| Snippet | From the **word positions stored in the index**, see below. | Analyzing the text again: 1.1 s for 50 documents of 5000 words, against 0.02 s (verified). |
| Nothing indexed | `NumDocs == 0` of the reader that `Search` opens, so the answer and the results come from the same state. After a collection is removed and committed it is 0 again (verified). | `LastIndexedAt` in SQLite: wrong after the `index` folder is deleted. |
| Missing row | Skipped, so there can be fewer than 50 results. Accepted: such entries are rare, and indexing their collection again removes them. | Search again for more. |
| Start | Enter or the button, with a `<form>`. | While typing: more searches, and results that move under the user. |
| Query in the URL | **No.** Nothing on this page leads to another page, so there is no result to come back to. | `?q=`: worth it when there is a preview. |
| Index that cannot be opened | The page catches any exception, logs it and shows a message. The circuit stays alive (verified with a locked index). | – |

### File name

The analyzer keeps "relatorio_2024" and "ata.txt" as one word. The name is therefore indexed in three forms, in one line:

```csharp
new StoredField(FileNameField, fileName), // as today
new TextField(FileNameField,
              $"{fileName} {Path.GetFileNameWithoutExtension(fileName)} {fileName.Replace('_', ' ').Replace('.', ' ')}", Field.Store.NO),
```

The file `Contrato_Aluguel.txt` is found by "contrato", "contrato aluguel", "Contrato_Aluguel" and its full name (verified). The analyzer of #25
does not change.

### Snippet

`TextField` becomes a field that also stores the character positions of each word:

```csharp
private static readonly FieldType TextWithPositions = new(Lucene.Net.Documents.TextField.TYPE_STORED) {
    IndexOptions = IndexOptions.DOCS_AND_FREQS_AND_POSITIONS_AND_OFFSETS
};
```

- About 240 characters, starting up to 60 before the first match, cut at any whitespace, with "…" where text is missing.
- No part is empty, so an empty text gives an empty list.
- The text is copied from the original, so case and accents are kept. Every match inside the snippet is bold.
- When only the file name matches, the snippet is the beginning of the text, with nothing in bold.

### An index that already exists

Both changes apply only to documents saved after this ticket. **A search that finds an older entry by its text fails**, because it has no
positions (verified). No version before #29 can index from the UI, so only a developer or the owner can have one, after using #29 without
this ticket. In that case: close InfoPhoenix, delete the `index` folder in the data directory, and index the collections again. The
pull request must say this. No code handles it.

### Time (verified, debug build)

| Documents | Search with 50 results |
|---|---|
| 1000 of 500 words | 0.01 s |
| 1000 of 5000 words | 0.02 s |
| 50 of 100,000 words | 0.3 s |
| 1000 to 1500 of 5000 words, during a run | 0.1 s on average, 0.4 s at most |

The first search after a start took 0.05 s with 1000 documents of 5000 words. No progress indicator is needed: the button is disabled while searching.

## Page

```razor
<form role="search" class="d-flex align-center gap-4 mb-4" @onsubmit="SearchAsync">
    <MudTextField T="string" Label="@L["Search_Field"]" @bind-Value="_text" Variant="Variant.Outlined" Margin="Margin.Dense"
                  InputType="InputType.Search" MaxLength="200" AutoFocus="true" />
    <MudButton ButtonType="ButtonType.Submit" Variant="Variant.Filled" Color="Color.Primary"
               StartIcon="@Icons.Material.Filled.Search" Disabled="_searching">@L["Search_Submit"]</MudButton>
</form>

<div role="status" class="mb-2" style="min-height: 1.5rem;">
    <MudText Typo="Typo.body2">@_message</MudText>
</div>
```

- **Before a search:** title, description and the box, which has the focus. An empty box does nothing and keeps the results on the page.
- **Messages:** all of them, also errors, go in the `role="status"` element, which is always on the page so that screen readers announce it.
  `_message` is cleared when a search starts, so a repeated message is announced again.
- **Results:** a `<ul>` without bullets, with one outlined `MudPaper` per result: file name (`Typo.subtitle1`, `HtmlTag="h5"`, below the
  page's `h4`), collection name (`Typo.caption`, `Color.Secondary`) and snippet (`Typo.body2`). Use `overflow-wrap: anywhere` in all three.
- **Match:** `<strong>@part.Text</strong>`, the other parts `@part.Text`. It uses the theme's text color, so it works in every theme and mode.
- **`MaxLength="200"`** also keeps the query far below Lucene's limit of 1024 words, above which it throws (verified).

New keys in `Strings.resx`, **right after `Search_Description`**, because #29 adds its own keys next to the collection ones:

| Key | Text |
|---|---|
| `Search_Description` (change) | `Pesquise em todas as coleções de documentos.` |
| `Search_Field` | `Texto da pesquisa` |
| `Search_Submit` | `Pesquisar` |
| `Search_CountOne` | `1 documento encontrado.` |
| `Search_Count` | `{0} documentos encontrados.` |
| `Search_CountMax` (exactly 50 results) | `Mostrando os {0} documentos mais relevantes.` |
| `Search_NothingFound` | `Nenhum documento encontrado. Tente outras palavras ou menos palavras.` |
| `Search_NothingIndexed` | `Nenhum documento foi indexado ainda. Indexe uma coleção na página Coleções.` |
| `Search_Failed` | `Não foi possível pesquisar. Feche e abra o InfoPhoenix e tente novamente.` |

## Developer tasks (build order)

1. **`DocumentIndex.Save`**: the searchable file name and the word positions, as above. (AC1)
2. **`PortugueseText.GetTerms(Analyzer analyzer, string text)`**: the distinct terms of a text, as an `IReadOnlySet<string>`. (AC2, AC3)
3. **`Indexing/Snippet.cs`**: `SnippetPart` and `internal static IReadOnlyList<SnippetPart> Create(string text, IReadOnlyList<(int Start, int End)> matches)`.
4. **`DocumentIndex.Search`** (AC1, AC2, AC3):

   ```csharp
   var terms = PortugueseText.GetTerms(writer.Analyzer, text);
   var query = new BooleanQuery(); // without terms it finds nothing

   foreach (var term in terms) {
       query.Add(new BooleanQuery {
           { new TermQuery(new Term(TextField, term)), Occur.SHOULD },
           { new TermQuery(new Term(FileNameField, term)), Occur.SHOULD }
       }, Occur.MUST);
   }
   ```

   Then open the reader as in `ListDocumentIds`, search, and for each hit read the matches of each term:

   ```csharp
   var positions = MultiFields.GetTermPositionsEnum(reader, liveDocs: null, TextField, new BytesRef(term));

   if (positions?.Advance(document) != document) {
       continue; // the term is only in the file name
   }

   for (var i = 0; i < positions.Freq; i++) {
       positions.NextPosition();
       matches.Add((positions.StartOffset, positions.EndOffset));
   }
   ```

   Sort the matches before creating the snippet.
5. **`DocumentStore.ListCollectionNamesAsync`**: one query that joins documents and collections.
6. **`SearchService`**, registered in `Program.cs` after `DocumentStore`. It calls `index.Search` inside `Task.Run`, because Lucene is
   synchronous and would block the page, and then skips the hits without a name. (AC1, AC4)
7. **`Strings.resx`**, then **`Home.razor`** and `Components/Pages/HomeLog.cs` (like `CollectionsLog`). (AC4, AC5)
8. **Tests**, below, written along with each step.

With the prototype of all this, the solution builds without warnings and the 178 existing Web tests pass.

## Test strategy

`SearchServiceTests` can use the index, stores and service of an `InfoPhoenixWebFactory`, one factory per test with `await using`. Add
collections and rows with the stores, and entries with `DocumentIndex.Save`.

| AC | Test |
|---|---|
| AC1 | `SearchServiceTests`: collections A and B, three texts of 3 words with "contrato" 3 times (A), twice (B) and once (A), saved in another order. The results come in that order, with the names A, B, A. |
| AC1 | `DocumentIndexTests`: "contrato aluguel" finds the document with both words in the text, and the one with "contrato" in the text and "aluguel" in the name, not those with only one of the words. |
| AC1 | `DocumentIndexTests`, theory, with the text "banana" so only the name matches: `Contrato_Aluguel.txt` by "contrato", "contrato aluguel", "Contrato_Aluguel" and "contrato_aluguel.txt"; `Contrato_Aluguel_2024.txt` by its full name with and without the extension; `ata.txt` by "ata". The snippet is the start of the text, with nothing in bold. |
| AC1 | `SearchServiceTests`: 51 matching documents, all with rows, give exactly 50. Of two matching entries, only the one with a row is given. |
| AC2 | `DocumentIndexTests`, theory: "colecao" and "COLEÇÃO" mark exactly "Coleções" in a longer text, and "colecao" finds `Coleção.txt`. |
| AC2 | `DocumentIndexTests`: "aluguel contrato" on "contrato de aluguel" marks both, in text order. |
| AC3 | `DocumentIndexTests`, theory: `"`, `(`, `*`, `\`, `a:b`, `[a TO`, `OR`, `de`, `?!` give an empty list. `contrato*`, `"contrato`, `(contrato` find the document. |
| AC4 | `DocumentIndexTests`: null with no index folder, empty when nothing matches, null again after the only collection is removed and committed. |
| AC4 | `SearchServiceTests`: null before anything is saved, empty (not null) for a query without a match afterwards. |
| – | `DocumentIndexTests`: a document saved and not committed is found; a replaced one only by its new text. An index held by another `DocumentIndex` throws, it never gives null. |
| – | `SnippetTests`, with exact parts: match at the start, at the end and in the middle (cut at any whitespace); two matches; a match that straddles or follows the end; no match; empty text; a long text without spaces, with and without a match. |
| AC5 | The existing `StringsTests` checks every key used in the page, so each is written as a literal `L["Key"]`. |

The page has no automated test, as in #8. Its logic is one `switch`, and everything below it is tested.

### Manual check (owner)

**Never use the real data directory**, and close InfoPhoenix first. The check needs the "Indexar" button of #29, so it runs after both
tickets are together.

1. Create the files (PowerShell):

   ```powershell
   New-Item -ItemType Directory -Force C:\Temp\ip30\contratos, C:\Temp\ip30\diversos | Out-Null
   Set-Content C:\Temp\ip30\contratos\Contrato_Aluguel.txt 'Contrato de aluguel do apartamento.'
   Set-Content C:\Temp\ip30\contratos\html.txt 'Um contrato <b>assinado</b> <img src=x onerror="document.title=''erro''">'
   Set-Content C:\Temp\ip30\diversos\notas.txt 'Notas sobre o contrato de limpeza.'
   ```

2. In the root folder of the repository, with this branch (or `main` after the merge) checked out, run
   `dotnet run --project src/Nameless.InfoPhoenix.Web -- --InfoPhoenix:DataDirectory=C:\Temp\ip30\data`. Wait for the line
   `INFOPHOENIX_URL=http://localhost:5188` and open that address (`dotnet run` does not open the browser). In a second window,
   `Test-Path C:\Temp\ip30\data\infophoenix.db` must print `True`; if it prints `False`, stop with Ctrl+C and do not go on.
3. On "Pesquisa", search `contrato`: "Nenhum documento foi indexado ainda. Indexe uma coleção na página Coleções."
4. On "Coleções", create one collection for each folder and click "Indexar" on each: 2 files indexed and 1 file indexed.
5. Search `contrato` with Enter, then with the button: "3 documentos encontrados.", both collection names, the word in bold, the HTML
   shown as plain text, the tab title unchanged.
6. Search each of these:

   | Search | Expected result |
   |---|---|
   | `CONTRATOS` | the same 3 documents |
   | `aluguel` | "1 documento encontrado." |
   | `"(*` | "Nenhum documento encontrado. Tente outras palavras ou menos palavras." |
   | `abacaxi` | "Nenhum documento encontrado. Tente outras palavras ou menos palavras." |
   | empty box, then Enter | nothing changes |

7. Switch light and dark, then another theme with the palette icon: text and bold words stay readable. Without the mouse: type a word and
   Enter, then Tab to "Pesquisar" and Enter.
8. Press Ctrl+C in the first window, then run `Remove-Item -Recurse -Force C:\Temp\ip30`.

## Security

- **Document text never becomes HTML.** The snippet is a list of plain strings that Razor encodes. Never use `MarkupString` or
  `MudHighlighter` with `Markup`. A document with `<img onerror>` and `<script>` was shown as text (verified).
- The search text and the document text are never logged. The search text is not in the URL, so it is not in the browser history.
- No new endpoint. As with the rest of the UI, any program on this machine that can open the page can search.

## Accepted behaviour

- **Only whole words**, in the forms the analyzer knows: "contr" does not find "contrato".
- **Part of a name typed with underscores** is not found: "contrato_aluguel" does not find `Contrato_Aluguel_2024.txt`.
  A pasted full name, with or without the extension, is found, and so is "contrato aluguel".
- **"txt" finds every `.txt` file**, because the extension is part of the name.
- **A run in progress** makes its documents appear little by little. While the first run starts, the message is still that nothing is indexed.
- **A restored database backup** can hide results until the collections are indexed again, because the ids no longer match.
- **Index that failed to open**: every search shows the error until the Web restarts, as in #25.

No ADR needed: no new package or external API, and no database change. The index and its analyzer were decided in #25, which left the
file name for this ticket.

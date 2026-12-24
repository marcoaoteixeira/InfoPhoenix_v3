# #51 – Richer result cards, up to 200 results – plan

Ticket: [#51](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/51) (epic #48 "Search the index") ·
Stack: .NET 11, Blazor Server + MudBlazor (`Nameless.InfoPhoenix.Web`) · Split: **BACKEND-ONLY** (one .NET developer builds the UI) ·
UX spec: not needed (the card is drawn in the epic) · ADR: none.

## Goal

Each result card also shows the last indexed date and the relevance as a percentage, and up to 200 results are shown instead of 50.
Out of scope: virtual paging, groups (#52).

## API

```csharp
// Indexing/DocumentIndex.cs – Score is new
public sealed record SearchHit(Guid DocumentId, string FileName, float Score, IReadOnlyList<SnippetPart> Snippet);

// Indexing/SearchService.cs
public const int MaxResults = 200;
public sealed record SearchResult(Guid DocumentId, string FileName, string CollectionName, DateTimeOffset IndexedAt,
                                  int Relevance, IReadOnlyList<SnippetPart> Snippet);
public sealed record SearchResults(IReadOnlyList<SearchResult> Items, bool HasMore);
Task<SearchResults?> SearchAsync(string text);   // null = nothing is indexed, as today

// Documents/DocumentStore.cs – replaces ListCollectionNamesAsync, same query with one more column
Task<IReadOnlyDictionary<Guid, (string CollectionName, DateTimeOffset? LastIndexedAt)>> ListSearchInfoAsync(IEnumerable<Guid> ids, …);
```

## Decisions

| Topic | Decision | Alternative (rejected) |
|---|---|---|
| More than 200 | Ask the index for `MaxResults + 1`, drop the entries without a row, show the first 200. `HasMore` = more than 200 were left. | Lucene's `TotalHits`: also counts entries without a row, so exactly 200 documents could get the message. |
| Percentage | `Math.Max(1, (int)Math.Round(100 * hit.Score / best))`, in `SearchService`, where `best` is the score of the first hit **that has a row**. So the first card always has 100%. | In `DocumentIndex`: the best hit may be dropped later. |
| Rounding | To the nearest. A result almost as good as the best can also show 100%, and the order still tells them apart. | Always down: 99.9% would show as 99%, no more useful. |
| Date | `DocumentFile.LastIndexedAt`, the document's own date, not the collection's. Stored in UTC; the page shows `ToLocalTime().ToString("dd/MM/yyyy")`. The Web runs on the user's computer, so local time is the user's. | `"g"`, as on "Coleções": also shows the time. |
| Date is null | While a document is being indexed for the first time (it enters the index at once, and its row gets the date with its batch of 50), or after a run that was killed or failed between the index commit and the row update. The service uses `?? DateTimeOffset.UtcNow`. **Accepted:** in the second case the card shows today's date until the collection is indexed again. | A card without a date, or one more text. |
| Accessibility | Both are plain visible text with their meaning in words ("Indexado em …", "Relevância: …"), so no `aria` is needed. The link is still named only by the file name. | "100%" alone with a `title`: the link covers the card, so the tooltip never appears. |

## Page (`Home.razor`)

```
Contrato_Aluguel.docx                         Relevância: 100%
Contratos · Indexado em 23/12/2026
… do contrato de aluguel …
```

- **First line:** a `d-flex justify-space-between gap-4` `div` with the existing `h5` and, outside it, a `MudText` (`Typo.caption`,
  `Color.Secondary`, `white-space: nowrap`). A long name wraps; the percentage does not.
- **Second line:** the existing caption, with ` · ` and the date after the collection.
- **Snippet, link and CSS:** unchanged.
- **Message:** `{ HasMore: true }` replaces the case `{ Count: SearchService.MaxResults }`. The others read `Items.Count`.

`Strings.resx`:

| Key | Text |
|---|---|
| `Search_CountMax` (changed) | `Há mais de {0} documentos. Mostrando só os {0} mais relevantes.` |
| `Search_IndexedOn` (new) | `Indexado em {0}` |
| `Search_Relevance` (new) | `Relevância: {0}%` |

With exactly 200, the existing `Search_Count` says `200 documentos encontrados.`.

## Developer tasks (build order)

1. **`DocumentIndex`**: `Score` in `SearchHit`. (AC2)
2. **`DocumentStore.ListSearchInfoAsync`**. (AC1)
3. **`SearchService`**: limit, `HasMore`, percentage and date. (AC1, AC2, AC4, AC5)
4. **`Strings.resx`** and **`Home.razor`**. (AC1–AC5, AC7)
5. **Tests**, written along with each step.
6. **Measure the time** and write it in the PR. (AC6)

## Test strategy

All in `SearchServiceTests`; the existing tests change only to read `Items`.

| AC | Test |
|---|---|
| AC1 | A row with `LastIndexedAt` 2026-01-15 01:30 +00:00 gives that instant. A row without one gives a date between the times taken before and after the search. |
| AC2 | The three documents of the existing order test give exactly 100, 82 and 58. |
| AC2 | The best entry has no row (and scores higher than the document that has one): the only result is 100. |
| AC2 | A document with just "contrato" and another with it once among 200,000 other words give 100 and 1. |
| AC4, AC5 | Theory, replacing the test of 51 documents: 200 matching documents give 200 and `HasMore` false; 201 give 200 and `HasMore` true. |
| AC3 | The existing `SnippetTests` and `DocumentIndexTests`. |
| AC7 | The existing `StringsTests`. |

The page has no automated test, as in #30 and #49. The local date and the look of the card are checked by hand, in the steps below.

## Measuring the time (AC6)

About a minute, plus the build. **Never use the real data directory**, and close InfoPhoenix first.

1. Create 250 `.txt` files of about 5,000 words, all with "contrato":

   ```powershell
   $docs = 'C:\Temp\ip51\docs'
   New-Item -ItemType Directory -Force $docs | Out-Null
   1..250 | ForEach-Object { Set-Content "$docs\$_.txt" (('contrato ' * $_) + ('banana caqui manga ' * 1600)) }
   ```

2. For the time of the service, put a temporary `Stopwatch` around `Search.SearchAsync(text)` in `Home.razor`, written with
   `Console.WriteLine`. **Remove it before the commit.**
3. In the root folder of the worktree, run
   `dotnet run -c Release --project src/Nameless.InfoPhoenix.Web -- --InfoPhoenix:DataDirectory=C:\Temp\ip51\data` and open the address it
   prints. Create a collection for `C:\Temp\ip51\docs` and click "Indexar".
4. On the search page, type `contrato`, press Tab (not Enter) and run this in the browser's console (F12). It counts from the click
   until the 200 cards are painted:

   ```js
   const start = performance.now();
   new MutationObserver((_, observer) => {
       if (document.querySelectorAll('form[role=search] ~ ul > li').length === 200) {
           observer.disconnect();
           requestAnimationFrame(() => requestAnimationFrame(() => console.log(Math.round(performance.now() - start), 'ms')));
       }
   }).observe(document.body, { childList: true, subtree: true });
   document.querySelector('form[role=search] button[type=submit]').click();
   ```

5. Repeat step 4 five times, with F5 before each: with cards already on the page, the script does not measure. In the PR, write the first
   time and the median of both measures, the size of the documents and the computer.
6. On the same page, check the message, `Relevância: 100%` on the first card, today's date, a narrow window, and light and dark modes.
7. Press Ctrl+C, then run `Remove-Item -Recurse -Force C:\Temp\ip51`.

**Above 2 seconds until the cards are painted, stop and ask the owner** about virtual paging (F6). Do not build it here.

## Risks

- **Very large documents:** each hit loads its whole text to cut the snippet. #30 measured 0.3 s for 50 documents of 100,000 words, so 200
  of them should take a little over 1 s (estimate). With 5,000 words, 50 took 0.02 s.
- **Time in the browser** was not measured for this plan. 200 cards are far from the tens of thousands of elements that were slow in #49.

## Accepted behaviour

- When entries without a row are among the first 201, fewer than 200 cards can be shown, and the message can be missing. They are rare, and
  indexing their collection again removes them (as in #30).
- When an indexing run is killed or fails between the index commit and the row update, a new document's card shows today's date
  until its collection is indexed again.
- A percentage compares results of the same search only. The same document can have another one in another search.

## Later tickets

#52 can use `Items` as it is. #53 changes the order, so it must also decide how the percentage is calculated: here the first result is
always the one with the highest score.

No ADR needed: no new package, no database change, and the same structure as today.

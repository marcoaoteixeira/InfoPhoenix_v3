# #53 – Search patterns: emphasis and exclusion – plan

Ticket: [#53](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/53) (epic #48 "Search the index") ·
Stack: .NET 11, Lucene.NET 4.8, Blazor Server + MudBlazor (`Nameless.InfoPhoenix.Web`) · Split: **BACKEND-ONLY** (one .NET developer
builds the UI) · UX spec: not needed (one help text and one message) · ADR: none.

## Goal

`+(a;b)` puts documents first and `-(a;b)` leaves them out, together with words outside parentheses.
Out of scope: `*(a;b)` (#54).

**Indexing again: not needed.** Both fields already have the positions of the words. Only the search changes.

"Verified" means tried in a copy of the solution.

## Reading the search (new `Indexing/SearchQuery.cs`)

```csharp
using Phrase = System.Collections.Generic.IReadOnlyList<(string Term, int Position)>;

internal sealed partial record SearchQuery(IReadOnlyList<Phrase> Words, IReadOnlyList<Phrase> Emphasized, IReadOnlyList<Phrase> Excluded) {
    public static SearchQuery Parse(Analyzer analyzer, string text);

    [GeneratedRegex(@"(?<sign>[+-])\((?<terms>[^()]*)\)")]
    private static partial Regex Pattern();
}
```

1. Each match of the regex is a pattern. Its terms are split at `;`, analyzed, and dropped when nothing is left.
2. The patterns are replaced by a space, and the rest is analyzed as words, as today (each distinct word is a phrase of one).

`PortugueseText.GetTerms` now gives a list of `(Term, Position)` in order, with the first at 0, using `IPositionIncrementAttribute`.
These two rules decide every case (verified):

| Typed | Read as |
|---|---|
| `alvo -(praia) -(casa)`, `alvo -(;praia; ;casa;)` | the same as `alvo -(praia;casa)` |
| `alvo -(praia`, `alvo - (praia)`, `alvo -(praia (casa))` | only words: all are required |
| `alvo -(praia +(casa)` | words `alvo praia`, emphasis `casa` |
| `alvo +()`, `alvo -(;)`, `alvo -(de)` | the word `alvo` |
| `alvo-(praia)`, `-(praia)alvo` | the same as `alvo -(praia)`. Forgetting the space must not make "praia" required. |
| `-(casa de praia)` | "casa", any stop word, "praia": also "casas da praia", but not "casa praia", "praia casa" or only "casa" |

## Searching (`Indexing/DocumentIndex.cs`)

```csharp
var query = new BooleanQuery { { words, Occur.MUST } };   // words: the query of today; empty, it finds nothing

if (search.Excluded.Count > 0) {
    query.Add(AnyOf(search.Excluded), Occur.MUST_NOT);
}

if (search.Emphasized.Count > 0) {
    // As much as the best document scores without it, so that the emphasized ones always come first.
    var best = searcher.Search(query, 1).MaxScore;
    query.Add(new ConstantScoreQuery(AnyOf(search.Emphasized)) { Boost = best }, Occur.SHOULD);
}
```

`AnyOf` is a `BooleanQuery` with a `PhraseQuery` for each phrase and field (text and file name), all `SHOULD`. A `PhraseQuery` of one
word works like a `TermQuery`, so words use it too.

An emphasized document scores `best` plus its own words, so more than any other, whatever the number of words and terms.
`SearchService` still divides by the first score, so the percentages need no change.

Percentages, with 1,500 documents of up to 3,000 words, half of them emphasized (verified; lowest / median / highest):

| Search | Emphasized | Others |
|---|---|---|
| 1 word, without / with emphasis | 0.2 / 48 / 100 and **50 / 74 / 100** | 24 / 48 / 100 and **12 / 24 / 50** |
| 4 words, without / with emphasis | 0.2 / 47 / 100 and **50 / 74 / 100** | 33 / 47 / 100 and **17 / 24 / 50** |

## Marking (`DocumentIndex.FindMatches`, `Snippet.Split`)

- `FindMatches` receives the `SearchQuery` and marks `Words` and `Emphasized`, never `Excluded`. `Read` uses the same code, so the document
  page gets the marks from the search in its address, and `Document.razor` **does not change**.
- **A phrase is one mark**, "casa de praia", and "casa" elsewhere is not marked. "Próxima" stops once at each phrase.
  For each place of the first word, the others must be at their positions; the mark goes from the start of the first to the end of the last.
- Marks that overlap become one (`casa +(casa de praia)`), because `Split` does not accept overlaps.
- A phrase can cross a line break, so `Split` also changes the line breaks **inside** the matches to `\n`.

## Page (`Home.razor`)

- Help: `HelperText="@L["Search_Help"]"` in the search box. MudBlazor links it with `aria-describedby` (verified).
  The form changes from `align-center` to `align-start`, and the button gets `Class="mt-2 flex-shrink-0"`: without it the long text
  cuts the button (verified, at 1,000 and 420 pixels).
- Message: new `public static bool SearchService.HasWords(string text)`, which is `SearchQuery.Parse(…).Words.Count > 0`. Before the
  search, when it is false, the page clears the results, shows `Search_WordRequired` in the existing `role="status"` and stops.
  It empties the message, awaits `Task.Yield()` and then sets it, so a repeated message changes the status again; no other
  search starts in between.

| Key | Text |
|---|---|
| `Search_Help` | `Junto com outras palavras, +(aluguel; casa de praia) mostra primeiro os documentos com qualquer um dos termos, e -(garagem) deixa de fora os documentos com o termo.` |
| `Search_WordRequired` | `Digite também uma palavra para pesquisar, fora de +() e -(). Palavras como "de" e "para" não contam.` |

## Decisions

| Topic | Decision | Alternative (rejected) |
|---|---|---|
| Weight of the emphasis | The best score without it. One more small search. | A fixed 4.4 for each word also keeps the order, but words rarely score that much: in a small example the others showed 19% and 16% instead of 50% and 44%. |
| Several `+()` terms in one document | Count once. The words decide the order among the emphasized. | Adding them up: more rules, and not asked. |
| Mark of a phrase | The words together. | Each word: "casa" would be yellow where it did not count. |
| Search without words | One rule: no word left after the analysis. A search for only "de" also gets the new message instead of "Nenhum documento encontrado". | A separate case for each. |
| Reading | A regex and the existing analyzer. | The parser of Lucene: another syntax, and errors to handle. |

## Developer tasks (build order)

1. **`PortugueseText.GetTerms`** with positions, and **`SearchQuery`**. (AC5, AC6, AC7)
2. **`DocumentIndex.Search`**: exclusion and emphasis. (AC1–AC5)
3. **`FindMatches`** and **`Snippet.Split`**. (AC9)
4. **`SearchService.HasWords`**, **`Strings.resx`** and **`Home.razor`**. (AC8, AC10, AC11)
5. **Tests**, written along with each step.

## Test strategy

| AC | Test |
|---|---|
| AC1, AC2 | `SearchServiceTests`: an emphasized document with the word once in a long text comes before one with the word in its name and many times in its text. All are there, the first is 100 and the percentages never increase. With one and with four words. |
| AC3–AC7 | `DocumentIndexTests`, theory with the table above, over documents with the phrase in the text, in the name (`Casa_de_Praia.txt`), in another order, with only "casa" and with neither. Include `-(CASAS da Práia)`. |
| AC8 | `SearchServiceTests`, theory for `HasWords`: false for `-(casa)`, `+(casa) -(praia)`, `+()`, `de +(casa)`; true for `-(garagem`. `DocumentIndex.Search` finds nothing for `+(casa)`. |
| AC9 | `DocumentIndexTests`, `Read` and `Search`: the phrase in one mark, also across `\r\n`; "casa" alone not marked; overlaps in one mark; `-()` not marked. |
| AC10, AC11 | The existing `StringsTests`. By hand: help, message, narrow window, light and dark. |

## Risks

- **Common words in this ticket use a new query class.** The existing order and percentage tests did not change and passed (verified).
- **`GetTerms` no longer removes repeated words.** `Parse` does it for the words; without it, repeated words would count twice.

## Accepted behaviour

- **A phrase that is the last and the first word of a file name, in this order, also matches:** `-(praia casa)` leaves out
  `casa praia.txt` (verified), because the name is indexed three times in a row. #54 indexes everything again and can put a gap between them.
- A phrase ignores punctuation: "na praia. Casa nova" has "praia casa".
- With emphasis, the percentages of the other documents drop by about half. That is the emphasis.
- The snippet starts at the first match, so a `+()` term far from it is marked only on the document page, as with two words today.

## Later tickets

#54 adds `*` to the regex and one more list to `SearchQuery`. The weight of the emphasis does not depend on how the words score, so it still
works there. `HasWords` must then accept a search with only `*()`.

No ADR needed: no new package, no change to the index or the database, and the same structure as today.

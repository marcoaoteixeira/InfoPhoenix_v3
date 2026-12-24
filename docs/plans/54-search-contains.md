# #54 – Search pattern: contains – plan

Ticket: [#54](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/54) (epic #48 "Search the index") ·
Stack: .NET 11, Lucene.NET 4.8, Blazor Server + MudBlazor (`Nameless.InfoPhoenix.Web`) · Split: **BACKEND-ONLY** (one .NET developer
builds the UI) · UX spec: not needed (two texts) · ADR: none.

## Goal

`*(a;b)` finds documents with a word that contains one of the terms, alone or with words, `+()` and `-()`.

**Indexing again: needed**, see "For the pull request".

"Verified" means tried in a copy of the solution. All 348 existing tests passed there without changes.

## The index (`PortugueseText.cs`, `DocumentIndex.Save`)

Two new fields, `wholeText` and `wholeFileName`: `TextField`, not stored, with whole words instead of stems. The existing fields keep
their names and their analysis.

- **One analyzer for all fields.** `CreateAnalyzer` returns a small private class, because `Analyzer.NewAnonymous` cannot set the gap:

  ```csharp
  private sealed class PortugueseAnalyzer() : Analyzer(PER_FIELD_REUSE_STRATEGY) {
      // CreateComponents: the filters of today. For the two new fields, it returns after the StopFilter.

      // So that a phrase does not cross two values of a field.
      public override int GetPositionIncrementGap(string fieldName) => 10;
  }
  ```

  `PER_FIELD_REUSE_STRATEGY` is required: the default one reuses the filters of the first field for all the
  others, so the new fields get stems (verified). The examples of the ticket still pass then, but `*(coes)` no longer finds "Coleções".
- **File name:** its three forms become three values of the field instead of one text, so the gap goes between them. `wholeFileName` takes
  only the whole name: a part found in the other forms is inside one of its words, and the name scores a constant. The gap fixes the
  defect left by #53: `-(praia casa)` keeps `casa praia.txt`, and `-(casa praia)` still leaves it out (verified).
- **Stop words** are left out of the new fields and of the terms, as in the rest of the search. See "Decisions".

| 1,500 documents of 3,000 words, 45 MB (verified) | Today | With the new fields |
|---|---|---|
| Index, 50,000 different words | 48.7 MB | 60.4 MB (+24%) |
| Index, 270,000 different words | 57.4 MB | 80.6 MB (+40%) |
| Time in the index, without reading the files | 21 to 24 s | 23 to 26 s (about +10%) |

## Reading the search (`SearchQuery.cs`)

- The sign in the regex becomes `[+*-]`, and the record gets `IReadOnlyList<string> Parts`.
- For `*`, the text inside the parentheses is analyzed as `wholeText`, and each distinct word is a part. `;` and spaces both separate.
- `PortugueseText.GetTerms` gets the field as a parameter.

| Typed | Read as (verified) |
|---|---|
| `*(ratante;colec)`, `*(ratante colec)` | the parts `ratante` and `colec` |
| `*()`, `*(;)`, `*(*)`, `*(.)`, `*(de)` | nothing. Alone, the page asks for a word; `contrato *()` is `contrato`. |
| `*(contrat` | the word `contrat` |
| `*(contr*)` | the part `contr` |
| `*(c?ntrat)` | the parts `c` and `ntrat`: `?` separates words, as everywhere in the search |
| `*(1.234)`, `*(relatorio.final)` | one part. The dot is a common character. |

No escaping is needed: the analyzer never gives a term with `*`, `?` or `\` (verified with every character up to U+FFFF).

## Searching (`DocumentIndex.Search`)

The parts together count as one more required word, with the same clauses as a word:

```csharp
if (search.Parts.Count > 0) {
    words.Add(new BooleanQuery {
        { Containing(WholeTextField, search.Parts), Occur.SHOULD },
        { new ConstantScoreQuery(Containing(WholeFileNameField, search.Parts)) { Boost = FileNameScore }, Occur.SHOULD }
    }, Occur.MUST);
}

// The words that contain one of the parts. As spans, they score together like one word and have no limit in number.
private static SpanOrQuery Containing(string field, IEnumerable<string> parts) {
    return new SpanOrQuery([.. parts.Select(part =>
        new SpanMultiTermQueryWrapper<WildcardQuery>(new WildcardQuery(new Term(field, $"*{part}*"))))]);
}

// WordSimilarity: by default, the weights of all the words found would add up, and each place would count half.
public override Explanation IdfExplain(CollectionStatistics collectionStats, TermStatistics[] termStats) => new(1, "");
protected override float SloppyFreq(int distance) => 1;
```

- **More matches score more**, from 0 to 2.2, exactly like a word: in the sample documents `contrato` and `*(contrat)` give the same
  percentages (100, 98, 22, 22). `*(trat)` gives 100, 98, 25, 25, 22, 22, 22, 22 (verified).
- Nothing else changes: the emphasis and its bonus, the exclusion and the percentages work as they are (verified).
- **Without the two overrides** the score grows with the number of different words in the whole index: with `*(energ;solar)` a document
  with a match in its name fell from 56% to 24%, behind texts with a single match (verified).

Time of a search with 201 results, marks included (verified, release build, 1,500 documents of 3,000 words):

| Search | 50,000 different words | 270,000 different words |
|---|---|---|
| a common word, as today | 0.13 s | 0.2 s |
| `*()` with 3 or more letters | 0.2 to 0.3 s | 0.3 to 0.5 s |
| 2 letters | 0.4 to 0.8 s | 0.4 to 2.1 s |
| `*(b)` | 1.5 s | 4.1 s |

## Marking (`DocumentIndex.FindMatches`)

- With parts, the text of the document, which is already loaded, goes through the analyzer again as `wholeText`. Each word that contains a
  part (`StringComparison.Ordinal`) is added to `found`, with its start and end. `FindMatches` gets the analyzer and the text.
- The existing sort and merge do the rest: a word found by a word and by `*()` is one mark (verified).
- The snippet and the document page use the same code. **`Snippet.cs` and `Document.razor` do not change.**
- Cost: about 0.03 s for a text of 1 MB, whatever the number of matches. 200 results of 1 MB each take 6 s instead of the 2 s of a common
  word (verified); with documents of normal size it is not noticed.

## Page (`Home.razor`, `SearchService.HasWords`, `Strings.resx`)

`HasWords` is also true when there are parts. `Home.razor` does not change.

| Key | Text |
|---|---|
| `Search_Help` | `*(contrat; alug) encontra os documentos com qualquer uma dessas partes de palavra, como em "subcontratado" ou "aluguel". Junto com palavras ou com *(), +(aluguel; casa de praia) mostra primeiro os documentos com qualquer um dos termos, e -(garagem) deixa de fora os documentos com o termo.` |
| `Search_WordRequired` | `Digite também uma palavra para pesquisar, fora de +() e -(), ou uma parte de palavra em *(). Palavras como "de" e "com" não contam.` |

The message of today says that "para" does not count. It does: it is not in the list of stop words (verified). "com" is.

## Decisions

| Topic | Decision | Alternative (rejected) |
|---|---|---|
| Stop words in `*()` | Left out, so `*(casa de praia)` looks for "casa" and "praia", and the rule is the same everywhere. The price: `*(de)`, `*(com)` and `*(sem)` do not find "cidade", "comprar" and "semana". | Keeping them: `*(casa de praia)` finds and marks almost every document, because of "de". |
| Finding the words | Lucene's wildcard query. | A regex query: the dot needs escaping. Our own list of words: more code for the same result. |
| Scoring | Spans, which add up the matches before scoring. | A `BooleanQuery` with a clause for each word: fails above 1,024 words, and gives more points to different words than to repeated ones. |
| Marks | Analyze the text again. | Positions in the index, as for words: a larger index, and one lookup for each word found and each result, so thousands times 200 for a short part. |

## Developer tasks (build order)

1. **`PortugueseText`**: the analyzer class with the gap; the field in `GetTerms`. (AC3)
2. **`DocumentIndex.Save`**: the two fields, and the three values of the name in `fileName`. (AC1, AC4, AC9)
3. **`SearchQuery`**: the parts. (AC2, AC5)
4. **`DocumentIndex.Search`** and **`WordSimilarity`**. (AC1–AC6)
5. **`FindMatches`**. (AC7)
6. **`HasWords`** and **`Strings.resx`**. (AC4, AC8, AC10)
7. **Tests**, written along with each step.

## Test strategy

| AC | Test |
|---|---|
| AC1–AC3, AC5 | `DocumentIndexTests`, theory: search and documents found, with the examples of the ticket, `*(ratante;colec)`, `*(ratante colec)` and `*(coes)` for "Coleções". A word without the part is not found. |
| AC4 | `DocumentIndexTests`: `*()` with a word, with `+()`, with `-()`, and with a match only in the file name (`Meu_Contratinho.pdf`). |
| AC4 | The table of "Reading the search": add the rows to the existing theory of equivalent searches, and to the one of `HasWords`. |
| AC6 | `SearchServiceTests`: texts of the same length with 3, 2 and 1 different words that contain the part come in this order, with falling percentages. A fourth document, with it only in its name, comes first: this fails without the overrides (verified). |
| AC7 | Rows in the existing theory of `Read`: `*(ratan)` marks "contratante"; `contrato *(contrat)` marks "contrato" once. The same mark in the snippet of `Search`. |
| AC9 | Already covered by `WhenTheIndexFolderIsGone_ThenEachCollectionIsIndexedAgain`. By hand, as in the pull request. |
| Defect of #53 | `DocumentIndexTests`: `alvo -(praia casa)` keeps `casa praia.txt`; `alvo -(casa praia)` leaves it out. |
| AC8, AC10 | The existing `StringsTests`. By hand: help and message, narrow window. |

## For the pull request

> `*()` only finds documents indexed with this version. Close InfoPhoenix, delete `data\index` and index the collections again.

Until then, an index made before works as before: words, `+()` and `-()` give the same results, `*()` finds nothing in the old documents,
and nothing fails. A changed file that is indexed again is found by `*()` at once (verified, all of them).

## Accepted behaviour

- A word that contains two of the parts counts twice in the score: "contratante" for `*(contrat;ratante)`. It is marked once.
- `*(txt)` finds every `.txt` file, because the extension is part of the name.
- **Many single letters in one search are slow:** `*(b;c;d;f;g;l;m;n;p;r;s;t;v)` took 23 s and 1.1 GB of memory with 50,000 different
  words, and 45 s and 3.5 GB with 270,000. A limit is not worth the code.

No ADR needed: the index can be rebuilt from the files, there is no new package, and the epic already decided on this field.

# #78 – Simpler search syntax: any term, quotes, `%` and `-` – plan

Ticket: [#78](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/78) (epic #48 "Search the index") ·
Stack: .NET 11, Lucene.NET 4.8 beta 18, Blazor Server + MudBlazor (`Nameless.InfoPhoenix.Web`) · Split: **BACKEND-ONLY** (one .NET
developer builds the UI) · UX spec: not needed (four texts, and a percentage that is sometimes hidden) · ADR: none.

## Goal

One term is enough to find a document, and more terms put it first. Quotes make an expression, `%` stands for any characters and `-`
excludes. `+()`, `-()` and `*()` are removed, with their code. Out of scope: a way to require several terms.

**Indexing again: needed**, see "For the pull request".

"Verified" means tried in a copy of the solution, with the code below. All existing tests passed there, except those that use the old
patterns or expect all the words to be required.

## Reading the search (`SearchQuery.cs`, rewritten)

```csharp
internal sealed partial record SearchQuery(IReadOnlyList<Phrase> Terms, IReadOnlyList<Phrase> Excluded) {
    public static SearchQuery Parse(Analyzer analyzer, string text);
    public static bool HasWildcard(Phrase term) => term.Any(word => word.Term.Contains('*'));

    // An expression in quotes, or a word up to a space. Parentheses and ";" separate words too: the search once had +(a;b).
    // "-" excludes only at the start of the search or after a space.
    [GeneratedRegex("""(?<minus>(?<!\S)-)?(?:"(?<expression>[^"]*)"|(?<word>[^\s"();]+))""")]
    private static partial Regex Term();

    // Without a letter or digit next to it, % would find every word.
    [GeneratedRegex(@"(?<![\w%])%+(?![\w%])")]
    private static partial Regex LoneWildcard();

    // The dot between % and a letter.
    [GeneratedRegex(@"(?<=%)\.(?=\p{L})")]
    private static partial Regex WildcardExtensionDot();
}
```

1. Each match of `Term` is a term. In a word, `LoneWildcard` is removed first, and `WildcardExtensionDot` then becomes a space.
2. **Without `%`, and in quotes:** `GetTerms` with the `text` field, as today, gives the stems and their positions.
3. **With `%`:** `%` becomes the letter `ǀ` (U+01C0), `GetTerms` runs with the `wholeText` field, and `ǀ` becomes `*`. The analyzer keeps that
   letter inside the word and does not change it, so case, accents and punctuation need no code of their own (verified).
4. Terms with no word left are dropped, then the repeated ones (`DistinctBy` on the words, their positions and the sign).

`Phrase` stays the list of `(Term, Position)`. A term with `%` is one whose words contain `*`: the analyzer never gives a `*` otherwise.

| Typed | Read as (verified) |
|---|---|
| `contrato de aluguel` | `contrato`, `aluguel` |
| `"contrato de aluguel" finalizado` | the expression, `finalizado` |
| `-"casa de praia"`, `-contrat%`, `--casa` | excluded |
| `- casa`, `contrato-"casa"`, `"casa"-praia`, `(x)-casa` | `-` ignored: it is not right before the term, or not at the start of the search or after a space |
| `guarda-chuva`, `12/03/2024`, `contrato,aluguel` | one term: the words together, like an expression |
| `-guarda-chuva` | excludes only the words together |
| `contrato,`, `(contrato)`, `contrat%,` | `contrato`, `contrato`, `contrat%` |
| `pre-contrat%`, `12/03%` | one term: "pre" followed by a word with "contrat"; "12" followed by "03…" |
| `"casa de praia`, `-"casa de praia` | the words `casa`, `praia` |
| `+(a;b)`, `-(a;b)`, `*(a;b)` | the words `a`, `b`, also for `-(a;b)` |
| `"-casa"`, `"contrat%"` | the words `casa`, `contrat` |
| `%`, `-`, `-%`, `- %`, `""`, `de`, `-de`, `"de"` | nothing |
| `100 %`, `relatorio.%`, `%.pdf`, `12/03/%` | `100`, `relatorio`, `pdf`, `12/03`: a `%` that touches no letter or digit is ignored |
| `50%` | words that start with "50" |
| `relat%.pdf` | one term: a word that starts with "relat" followed by "pdf" |
| `con*ato%`, `a\b%` | `*`, `?` and `\` separate words, as everywhere in the search. Nothing to escape. |

**Distinct terms:** two terms are the same when the analysis gives the same words, so `contrato contratos Contrato "contrato"` is one.
`contrato contrat%` is two, and a document with "contrato" has both. `casa -casa` finds nothing.

## The index (`DocumentIndex.Save`)

- **File name:** `wholeFileName` gets the same three forms as `fileName`, in the same loop. The one with `_` and `.` as spaces makes `2024%`
  find "relatorio_2024.pdf"; the whole form keeps `relatorio_2%` working (verified). Terms and expressions without `%` need no change:
  `"relatorio 2024"` already finds it.
- **Order by name:** a new field, only for sorting:

  ```csharp
  new SortedDocValuesField(FileNameOrderField, // "fileNameOrder"
                           new BytesRef(CultureInfo.InvariantCulture.CompareInfo.GetSortKey(fileName).KeyData))
  ```

  It sorts as a person expects: `abacate`, `Ágata`, `azul`, `Zebra` (verified).
- The other fields and the analyzer do not change. In `PortugueseText`, only the comment about "parts of words" does.

## Searching (`DocumentIndex.Search`)

```csharp
// The most a term can score in the text (BM25: k1 + 1), however often it is there.
private const float FileNameScore = 2.2f;

// A little more than a term can score, in the text and the file name together.
private const float MaxTermScore = 5;

foreach (var term in search.Terms) {
    query.Add(CreateQuery(TextField, term), Occur.SHOULD);
    query.Add(new ConstantScoreQuery(CreateQuery(FileNameField, term)) { Boost = FileNameScore }, Occur.SHOULD);

    // For each term found, more than all the other terms can score: a document with more of them comes first.
    query.Add(new ConstantScoreQuery(Anywhere(term)) { Boost = MaxTermScore * (search.Terms.Count - 1) }, Occur.SHOULD);
}

foreach (var term in search.Excluded) {
    query.Add(Anywhere(term), Occur.MUST_NOT);
}
```

- `CreateQuery(field, term)` is the `PhraseQuery` of today. For a term with `%`, it is this, in the field with whole words:

  ```csharp
  // As spans, all the words found score together like one word, and have no limit in number.
  new SpanNearQuery([.. term.Select(word => new SpanMultiTermQueryWrapper<WildcardQuery>(
      new WildcardQuery(new Term(wholeField, word.Term))))], term[^1].Position - term.Count + 1, inOrder: true)
  ```
- `Anywhere(term)` is the `AnyOf` of today for one term: in the text or the file name.
- `WordSimilarity` does not change. Its overrides keep every term, also an expression, below 2.2 in the text.

### Why the order is certain

With N terms, one scores above 0 and at most 4.4 (2.2 in the text, 2.2 in the name), and each one found adds B = 5 × (N − 1).
A document with k terms scores more than k × B. One with k − 1 scores at most (k − 1) × B + (k − 1) × 4.4, and (k − 1) × 4.4 is always less
than B. The difference is at least 0.6 × (N − 1).

**Float precision:** the box takes 200 characters, so at most 100 terms and a score below 50,000, where a float has steps of 0.004.
The difference there is at least 59.

Verified with 1,200 random documents for each of 1, 2, 3, 5, 10, 36 and 60 terms, a third of them with `%`: short texts with a term up to 300
times and also in the name, against texts of 3,000 words with each term once. The order was always right.

### Percentages

`SearchService` still divides by the first score, so the best is 100% and they never increase.

- **One term:** B is 0, so the percentages are those of today. The tests of #51 and #60 passed without changes (verified).
- **Several terms:** about the share of the terms found. With two terms, once each in similar texts: 100% for both and 50% for one (verified).

### Only exclusions

When there are no terms, the query also gets `new MatchAllDocsQuery()` as `MUST`, and the search is sorted:
`searcher.Search(query, limit, new Sort(new SortField(FileNameOrderField, SortFieldType.STRING)))`.
`SearchHit.Score` becomes `float?` and is `null` here. `SearchResult.Relevance` becomes `int?`.

With nothing to search for or exclude, the query is empty and finds nothing, as today.

## Marking (`DocumentIndex.FindMatches`)

- It goes through `search.Terms`, never the excluded ones. The rules for positions, overlaps and several words stay.
- `PortugueseText.GetTerms` also gives the start and end of each word. With a `%` term, the text is analyzed once with it, as `FindParts` does
  today. All the words of such a term, also those without `*`, are whole words, so all of them are matched against those tokens:
  `FileSystemName.MatchesSimpleExpression(word.Term, token.Term, ignoreCase: false)`, from .NET (without `*` it is plain equality).
  `FindPlaces` in the `text` field, which holds stems, stays for the terms without `%`.
- So `pre-contrat%` marks "pré-contrato" as one, `casas-nov%` marks "Casas novas", and `%trat%` marks "subcontratado".
  **`FindParts` is removed.**
- `Snippet.cs`, `Document.razor` and its script do not change. Without marks, the buttons of the document page are disabled, as today.

## Page (`Home.razor`, `SearchService`, `Strings.resx`)

- `HasWords` becomes `HasTerms`: true with a term to search for or to exclude.
- The card shows the relevance only when it is not `null`.

| Key | Text |
|---|---|
| `Search_Help` | `Encontra os documentos com qualquer um dos termos; os que têm mais termos vêm primeiro. Use aspas para uma expressão ("casa de praia"), % no lugar de qualquer parte de uma palavra (contrat%, %ilha) e - antes de um termo para deixá-lo de fora (-garagem).` |
| `Search_WordRequired` | `Digite ao menos uma palavra para pesquisar ou deixar de fora. Palavras como "de" e "com" não contam.` |
| `Search_NothingFound` | `Nenhum documento encontrado. Tente outras palavras.` |
| `Search_CountMax` | `Há mais de {0} documentos. Mostrando só os {0} primeiros.` |

The last two are not in the ticket, but would be wrong: fewer words no longer find more, and only exclusions have no "mais relevantes".

## Latest searches (#55)

Nothing changes, and nothing is migrated. An old search such as `contrato -(garagem)` stays in the list until newer ones push it out. When
chosen, it is read as the words `contrato` and `garagem`. A search with only exclusions is now kept too, because it has results (D3).

## Decisions

| Topic | Decision | Alternative (rejected) |
|---|---|---|
| Order by number of terms | A constant for each term found, inside the query. | A boost chosen by trial: only usually works. Counting in our own collector or sorting in C#: more code, and all documents would have to be read. |
| Punctuation inside a term | The words together are one term. | Each word a term: `12/03/2024` would find every document with "12", and `-guarda-chuva` would hide every one with "chuva". |
| Unclosed quote | Ignored, so the rest is words. | An expression up to the end: the ticket asks for plain words. |
| `%` alone | Ignored. | As "any word": it finds everything and is very slow. |
| Order by name | A sort key in the index. | Reading all the names to sort them in C#: the names are stored with the texts, so every text would be read. |
| `%` and case, accents | The analyzer, with a letter in the place of `%`. | Folding by hand: a second set of rules, and `contrat%,` would not work. |

## Developer tasks (build order)

Each step starts with its tests. **Remove the old tests with the patterns they cover**; do not adapt what no longer exists.

1. **`PortugueseText.GetTerms`** with start and end, and **`SearchQuery`**. The callers must compile, so steps 1 and 2 are one commit.
2. **`DocumentIndex.Search`**: terms, order and exclusions. **`FindMatches`**, with `FindParts`, `Containing` and `AnyOf` removed. (AC1–AC5, AC7–AC9, AC11, AC12, AC14)
3. **`DocumentIndex.Save`**: the three forms in `wholeFileName`, and the sort key. Sorted search with only exclusions. (AC6, AC10)
4. **`SearchService`** (`HasTerms`, `Relevance`), **`Home.razor`** and **`Strings.resx`**. (AC10, AC13, AC15)
5. **Search for leftovers**: `*(`, `+(`, `-(`, "emphasized" and "parts" in the comments and tests of `Indexing`. The value `+(a;b)` in
   `UiPreferencesStoreTests` becomes `"a b" -c%`, which also tests that quotes are saved.
6. **Check by hand**, below.

The epic documents are already updated with this plan.

## Test strategy

AC numbers follow the order in the ticket.

| AC | Test |
|---|---|
| AC1 | `DocumentIndexTests`: `contrato aluguel` finds documents with one or both, in the text or the name. This replaces the test that requires both. |
| AC2 | `SearchServiceTests`: texts with 1, 2 and 3 of three terms. The one with fewer has them 50 times and in its name, the one with more has them once in 4,000 words. Also with an expression and a `%` term. The first is 100 and the percentages never increase. |
| AC3 | `DocumentIndexTests`: the house documents of today, for `"casa de praia"` and `alvo -"casa de praia"`. |
| AC4 | The existing tests of `Save`, case and accents, without changes. |
| AC5 | Theory: search, text and found or not, with the examples of the ticket, `con%ato`, `%trat%`, `CONTRAÇ%`, `%ções` and `1.234%`. |
| AC6 | Rows in the theory of the file name: `relat%`, `2024%`, `%2024`, `relatorio_2%` and `"relatorio 2024"` for `relatorio_2024.pdf`. |
| AC7 | `SearchServiceTests`: a text with three different words for `contrat%` comes after one with "contrato" and "aluguel", for `contrat% aluguel`. The two tests of `*()` with a single term stay, with `%contrat%`. |
| AC8, AC9 | `DocumentIndexTests`: `alvo -a -"b c" -d%`, where each one leaves out a document. `guarda-chuva` finds the text "guarda-chuva". |
| AC10 | `DocumentIndexTests`: `-casa` gives the others in the order `abacate`, `Ágata`, `Zebra`, without marks or score, and respects the limit. `SearchServiceTests`: no relevance, and `HasMore` with 201. |
| AC11, AC12 | The theory of equivalent searches, with the table of "Reading the search". The existing test with special characters gets `%`, `-` and `-%`. |
| AC13 | The theory of `HasTerms`: false for `de`, `-de`, `"de"`, `-`, `%`, `-%`, `""`; true for `casa`, `-casa`, `%a`, `-"casa"`. |
| AC14 | The theory of `Read`: the rows of today in the new syntax, `pre-contrat%` for "pré-contrato", and `alvo -praia` marks only "alvo". |
| AC15 | The existing `StringsTests`. By hand. |

**By hand**, with a separate data directory (`-- --InfoPhoenix:DataDirectory=…`):

1. The help and the message, in a narrow window, light and dark.
2. `-garagem`: no percentages, by name; as a list and by collection.
3. Open a card found with `"casa de praia" con%ato`: the address carries the quotes and `%`, and the marks are the same.
4. Choose a latest search with quotes. Choose an old one with `-(…)`: no error.
5. With an index made before this change: no error.

## Risks

- **Time.** With 1,500 documents of 3,000 words, and 50,000 or 270,000 different words (verified, release build, 201 results, marks included):

  | Search | 50,000 | 270,000 | Today, as `*()` |
  |---|---|---|---|
  | two common words | 0.1 s | 0.1 s | the same |
  | `comu%`, `%comu%` | 0.3 to 0.4 s | 0.2 to 0.3 s | 0.3 and 0.2 s |
  | `%ab%` | 0.5 s | 0.5 s | 0.4 and 0.3 s |
  | `a%` | 0.6 s | 2.3 s | – |
  | `%b%` | 5 s | 14 s | 1.8 and 5.9 s |
  | `%a% %b% %c%` | 15 s | 90 s, 23 GB allocated in total | – |

  Only single letters are slow, because each `%` term is looked up twice. If that ever matters, a plain `WildcardQuery` for one word in
  `Anywhere` and in the file name brings it back to the level of today (verified). It is not worth another path now.
- **An index made before the change** works, and nothing fails (verified, also with old and new documents together). Until indexed again,
  `2024%` does not find the old names, and only exclusions show the old documents first, out of order.

## For the pull request

> `%` finds each word of a file name, and a search with only exclusions is sorted by name, only for documents indexed with this version.
> Close InfoPhoenix, delete `data\index` and index the collections again.

## Accepted behaviour

- An expression ignores which stop word is between its words, as `-(casa de praia)` does today: `"casa de praia"` also finds "casa da praia" and
  "casa e praia".
- `guarda-chuva` no longer finds a document with "guarda" and "chuva" apart. It is one term.
- `%` finds whole words only as they are written, without stop words: `%om` does not find "com".
- `txt%` finds every `.txt` file, because the extension is part of the name.
- `relat%.pdf` does not find "relatorio 2024.pdf": the extension must come right after the word.
- In a term with `%`, the words without it are found only as written too: in `contratos-2024%`, "contratos" does not find "contrato".
- A term with `%` and a stop word in the middle also finds its words with nothing between them: `casa-de-pra%` finds "casa praia", without
  marking it.
- Curly quotes, pasted from Word, are not quotes: the text is read as words.

No ADR needed: no new package, the index can be rebuilt from the files, and the same structure as today.

# #60 – Balance the weight of the file name in the relevance – plan

Ticket: [#60](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/60) (epic #48 "Search the index") ·
Stack: .NET 11, Lucene.NET 4.8 (`Nameless.InfoPhoenix.Web`) · Split: **BACKEND-ONLY** · UX spec: not needed (the card is unchanged) ·
ADR: none.

## Goal

When one file name matches, documents that match only in their text keep a useful percentage.
Out of scope: emphasis and exclusion (#53), a setting for the weight.

**Target for the first criterion:** about 44%, and at least 40%, in the case of the ticket (0.06% when measured for this plan).

**Indexing again: not needed.** Only the search changes. BM25 reads the word counts and text lengths already in the index.

## The change (`Indexing/DocumentIndex.cs`)

```csharp
// The most a word can score in the text (BM25: k1 + 1), however often it is there.
private const float FileNameScore = 2.2f;

// Search(): the clause of the file name, and the searcher
{ new ConstantScoreQuery(new TermQuery(new Term(FileNameField, term))) { Boost = FileNameScore }, Occur.SHOULD }
var searcher = new IndexSearcher(reader) { Similarity = new WordSimilarity() };

// Every word weighs the same. By default, a word that most documents have scores almost nothing in the text.
private sealed class WordSimilarity : BM25Similarity {
    protected override float Idf(long docFreq, long numDocs) => 1;
}
```

How a word scores now:

- **In the text:** from 0 to just under 2.2. More occurrences score more, and so does a text shorter than the average.
- **In the file name:** always 2.2, however long the name is and however many names match.
- **In both:** the sum. With the same text, the document with the word in its name always comes first.

## Options measured

250 documents, all with the word 5 times in their text, plus one with it only in its name. Each cell: **text only / name only**, as a
percentage of the best (a document with the word in both). "1", "10" and "125" are the matching names among the 250.
Percentages are before rounding and before the minimum of 1%.

| Option | 200 words, 1 | 200 words, 10 | 200 words, 125 | 4,800 words, 1 | 4,800 words, 10 | 4,800 words, 125 |
|---|---|---|---|---|---|---|
| Today | 0.6 / 49 | 1.1 / 49 | 5.8 / 44 | 0.1 / 50 | 0.3 / 50 | 1.4 / 49 |
| Name boost 0.1 | 5.6 / 44 | 9.3 / 41 | 28 / 22 | 1.4 / 49 | 2.4 / 48 | 11 / 39 |
| Name boost 0.01 | 28 / 22 | 35 / 15 | 46 / 3.5 | 11 / 39 | 17 / 33 | 37 / 13 |
| Name boost 0.0001 | 50 / 0.4 | 50 / 0.2 | 50 / 0.04 | 48 / 1.7 | 49 / 1.0 | 50 / 0.2 |
| No coord | 1.3 / 99 | 2.2 / 98 | 12 / 88 | 0.3 / 100 | 0.5 / 100 | 2.8 / 97 |
| `DisjunctionMaxQuery`, tie 0.1 | 1.3 / 100 | 2.3 / 100 | 13 / 99 | 0.3 / 100 | 0.5 / 100 | 2.9 / 100 |
| Constant name score 0.05 | 37 / 13 | 37 / 13 | 37 / 13 | 19 / 31 | 19 / 31 | 19 / 31 |
| BM25 | 0.2 / 100 | 0.3 / 100 | 1.5 / 99 | 0.2 / 100 | 0.3 / 100 | 1.5 / 99 |
| BM25, constant name score 1 | 1.0 / 99 | 1.0 / 99 | 1.0 / 99 | 1.0 / 99 | 1.0 / 99 | 1.0 / 99 |
| BM25 without idf | 63 / 37 | 63 / 37 | 63 / 37 | 64 / 36 | 64 / 36 | 64 / 36 |
| BM25 without idf, name boost 2 | 46 / 54 | 46 / 54 | 46 / 54 | 47 / 53 | 47 / 53 | 47 / 53 |
| **BM25 without idf, constant name score 2.2 (chosen)** | **44 / 56** | **44 / 56** | **44 / 56** | **44 / 56** | **44 / 56** | **44 / 56** |

Other situations, today and with the chosen option:

| Situation | Document | Today | Chosen |
|---|---|---|---|
| The ticket: 250 documents of 4,800 words, one named `contrato.docx` | text only | 0.06 | 44 |
| Two words, 200 words of text, 10 names with one of them | name and text / text only / both words only in the name | 67 / 1.3 / 100 | 100 / 59 / 82 |
| Two words, 4,800 words of text, 10 names with one of them | name and text / text only / both words only in the name | 65 / 0.3 / 100 | 100 / 60 / 80 |
| Mixed: 1,000 documents of 200 to 10,000 words, 300 with the word 1 to 39 times, 20 names | name and text | 92–100 | 85–100 |
| | text only | 0.2–8.4 | 9.9–50 |
| | name only | 45 | 51 |
| 1,000 words of text; word 1, 2, 5, 10, 30 times | text only | 1.2, 1.6, 2.6, 3.7, 6.3 | 25, 34, 45, 49, 53 |
| | name only | 47 | 55 |

## Decisions

| Topic | Decision | Alternative (rejected) |
|---|---|---|
| Base | BM25 with the same weight for every word. The results do not depend on how many names match, and hardly on the length when the texts have similar lengths. | A boost on the default scoring: a value that works for one collection fails in another. Plain BM25: worse than today, because a word that is in all texts scores almost nothing. |
| Score of the name | Constant, 2.2. For one word, a match in the name always comes before one only in the text, so it is among the 200 shown unless more than 200 names match. | Without it or with a boost of 0.0001, the name-only document is the last of 251, so it is **not shown**. A boost of 2 gives almost the same percentages, but a long name loses its place. |
| Rare words | No longer count more than common ones. All the words are required, so this changes only the order. | Keeping it brings the problem back. |

## Developer tasks (build order)

1. **`DocumentIndex`**: the change above.
2. **`SearchServiceTests`**: one new test and two changed ones, below.

## Test strategy

All in `SearchServiceTests`. The change and these tests were tried in a copy of the solution: all 343 tests passed.

| AC | Test |
|---|---|
| AC1–AC4 | **New.** Ten documents with "contrato" 5 times and 4,800 other words, one with only the other words and named `so o nome contrato.txt`, and one with the first text and named `contrato.txt`. The last comes first, then the name-only one; the percentages are exactly 100, 56 and ten times 44. Today they are 100, 31 and 1. |
| AC4 | **Changed:** `[100, 82, 58]` becomes `[100, 86, 60]`. Same order; BM25 counts repeated words differently. |
| AC4 | **Changed:** the test for the minimum of 1% (`[100, 1]`) also indexes 400 documents with just "banana", without rows. BM25 compares the length with the average, so with only two documents the long one would show 36%. |

By hand, with the installed index and without indexing again: search for a word that is in one file name and in many texts.

## Risks

- **The order of text-only results changes** a little: repeating a word counts less after the first few times, and length counts against
  the average. This is the usual behaviour of BM25.
- **The writer keeps the default scoring.** Both write the same lengths: an index written with each one gave identical results.
  An index-time boost would break this; there is none.

## Accepted behaviour

- For one word, a match only in the file name comes before a text with the word many times, as today in most cases.
- When a file name matches, a document of about average length with the word only once in its text shows about 25%.

## Later tickets

#53 is not blocked. A word now scores at most 4.4, so putting the emphasized documents first is easier than with today's open scores.

No ADR needed: no new package, no change to the index or the database, and the same structure as today.

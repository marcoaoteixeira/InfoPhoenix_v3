# Epic: Search the index

**Type:** Epic · **Key:** [#48](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/48) · **Repo:** `marcoaoteixeira/InfoPhoenix_v3`
**Source:** brainstorming doc `Search-Index-Epic.md` (decisions D1–D40)

---

## Summary

**Goal:** from the landing page, the user finds a document by what it says, refines the search when needed, and reads it in InfoPhoenix
with the terms found highlighted.

1. **Search box and patterns** – any term, expressions, parts of words and exclusion; the latest successful searches.
2. **Results** – richer cards, as a list or grouped by collection.
3. **Document page** – the whole text in a new tab, with highlights.

## Background

- **Current state (#30):** the landing page already searches with a button and shows up to 50 cards with file name, collection and
  snippet. All words are required, in the text or in the file name; case, accents and most word endings are ignored. A result leads nowhere.
- **Existing building blocks:** the index stores the whole text of each document and the position of each word. SQLite has the full
  path and the last indexed date. `ui-preferences.json` stores user preferences.

## Model

```
contrato "casa de praia" comerc% -garagem
```

| Pattern | Meaning |
|---|---|
| `contrato aluguel` | One of the terms is enough, in any form and anywhere in the document. Documents with more of them come first. |
| `"casa de praia"` | An expression: the words together. It counts as one term. |
| `contrat%` | `%` stands for any characters, or none, anywhere in a term: `%trat%` finds "subcontratado". |
| `-garagem` | Exclusion: documents with the term are left out. Also `-"casa de praia"` and `-contrat%`. |

This syntax is from #78. It replaced `+(a;b)`, `-(a;b)` and `*(a;b)` of #53 and #54.

## Scope

### 1. Search box and patterns
- The search starts with the button (or Enter), never while typing.
- No text gives an error: what is not a pattern is read as words. A search with only exclusions shows all the other documents, by file name.
- A short help text below the box explains the patterns.
- The box offers the latest searches that had results: 10 by default, changed in Settings, 0 turns them off.

### 2. Results
- Card: document name, collection, last indexed date, relevance and snippet.
- Relevance is a percentage relative to the best result, which is always 100%. A search with only exclusions has none.
- Up to 200 results, all at once, with a message when there are more.
- List or groups by collection; the choice is remembered. Groups are ordered by their most relevant result and start expanded.
- A click on a card opens the document in a new tab.

### 3. Document page
- Title with the document name. The full path is easy to find, and a click copies it.
- All the text, in paragraphs, taken from the index.
- The terms and expressions searched are highlighted in yellow, in any form. For `contrat%`, the whole word is:
  "contratante". Excluded terms are not.
- The page opens at the first match, with previous and next buttons.
- "Abrir arquivo original" opens the file in its own program.
- When the file was changed, moved or deleted after indexing, a notice says so.

## Out of scope
- The original layout of the documents: only investigated here.
- Virtual paging, unless the page with 200 results proves slow.
- Search while typing, and a button to clear the latest searches.

## Dependencies

None.

## Indexing again

After #49, #54 and #78, close InfoPhoenix, delete the `data\index` folder and index the collections again. "Indexar" alone is not enough,
because unchanged files are skipped.

## Tickets

| Ticket | Title | Depends on |
|---|---|---|
| #49 | Document page: open a result and read it with highlights | – |
| #50 | Document page: open the original file and warn when it changed | #49 |
| #51 | Richer result cards, up to 200 results | – |
| #52 | Show results as a list or grouped by collection | #51 |
| #53 | Search patterns: emphasis and exclusion | #49 |
| #54 | Search pattern: contains | #49, #53 |
| #55 | Latest searches in the search box | – |
| #56 | Investigate showing the original layout | – |
| #60 | Balance the weight of the file name in the relevance | #51 (best before #53) |
| #78 | Simpler search syntax: any term, quotes, `%` and `-` | #53, #54 |

## References
- #30 Basic search, #24 Document indexing with Lucene

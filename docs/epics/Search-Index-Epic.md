# Epic (DRAFT): Search the index

| Field | Value |
|---|---|
| Tracker | [#48](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/48) |
| Project/Repo | GitHub `marcoaoteixeira/InfoPhoenix_v3` |
| Owner | marcoaoteixeira |
| Status | Refined into tickets #49–#56. The syntax was replaced by #78. |
| Updated | 2026-12-25 |

> This draft contains only what is confirmed by the product owner, sources, or existing tickets.
> Anything not confirmed is listed under **Open questions** rather than assumed. Work proceeds part by part.

## 1. Summary

A search page, the landing page of InfoPhoenix, searches the Lucene index for what the user types. Results are cards, as a list or
grouped by collection. A click on a card opens the whole document in a new tab, with the terms found highlighted in yellow.

Parts: 1. Search box and patterns · 2. Results · 3. Document page.

## 2. Decisions (confirmed by product owner)

D1–D12 come from the owner's request, the others from the questions named.

| # | Decision |
|---|---|
| D1 | **The search page is the landing page.** |
| D2 | **The search is not dynamic:** the user types and clicks "Pesquisar". |
| D3 | **The search box offers the last X search terms that had results (more than 0).** X is configurable. |
| ~~D4~~ | ~~Patterns: `+(a;b)` emphasis, `-(a;b)` exclusion, `*(a;b)` contains; `;` separates terms. Words outside parentheses are exact terms.~~ **Superseded by D35–D38.** |
| D5 | **Results are cards** with document name, collection, last indexed date and, if possible, relevance as a percentage. |
| ~~D6~~ | ~~Virtual paging, if possible.~~ **Superseded by D21.** |
| D7 | **Results are shown as a list or grouped by collection.** The user chooses, and the choice is remembered. |
| D8 | **A click on a card opens the document in a new tab.** |
| D9 | **The title of the document page is the document name.** |
| D10 | **The full path is easy to find,** and a click on it copies it to the clipboard. |
| D11 | **The document is shown in full** ("inteiro teor"). To investigate: a plugin, or converting to HTML or Markdown while indexing. |
| D12 | **The terms found are highlighted in yellow,** like a marker pen. |
| D13 | **A word outside parentheses must be there, in any form,** as today: `contratos` also finds "contrato". This is what "exact term" in D4 means. (Q1.1) Since D35, it need not be there. |
| ~~D14~~ | ~~Several words outside parentheses are all required, anywhere in the document, as today. (Q1.2)~~ **Superseded by D35.** |
| ~~D15~~ | ~~`*(a;b)` finds parts of words: `*(contrat)` finds "contrato", "contratante" and "subcontratado". With several terms, one is enough. (Q1.3)~~ **Superseded by D37.** |
| ~~D16~~ | ~~`+(a;b)` is optional: documents with the terms come first, and no document is removed. (Q1.4)~~ **Superseded by D35.** |
| ~~D17~~ | ~~A search with only exclusions asks for at least one term to search for. (Q1.5)~~ **Superseded by D39.** |
| D18 | **A pattern typed wrong is read as common words,** never an error. (Q1.5) |
| D19 | **10 recent searches by default,** changed in Settings; 0 turns them off. (Q1.6) |
| D20 | **No button to clear the recent searches.** (Q1.6) |
| D21 | **Up to 200 results, all on the page at once,** saying when there are more. Virtual paging only if the page proves slow. (Q2.1) |
| D22 | **Relevance is a percentage relative to the best result,** which is always 100%. (Q2.2) |
| D23 | **The card keeps the snippet** of the text, as today. (Q2.3) |
| D24 | **Groups are ordered by their most relevant result** and start expanded. (Q2.4) |
| D25 | **"In full" means all the text,** in paragraphs, without the original layout. This settles D11 for this epic. (Q3.1) |
| D26 | **A ticket investigates showing the original layout** (viewer or conversion). (Q3.1) |
| D27 | **Button "Abrir arquivo original"** opens the file in its own program. (Q3.2) |
| D28 | **File changed, moved or deleted after indexing:** the indexed text is shown with a notice. (Q3.3) |
| ~~D29~~ | ~~Highlighted: common words, `+()` and `*()` terms, in any form. (Q3.4)~~ **Superseded by D40.** |
| D30 | **The page opens at the first match,** with previous and next buttons. (Q3.5) |
| D31 | **The search may be in the address of the new tab,** and so in the browser history. (Q3.6) |
| ~~D32~~ | ~~For `*(contrat)`, the whole word is highlighted: "contratante". (Q3.4b)~~ **Superseded by D40.** |
| D33 | **A short help text below the search box** explains the patterns. (PO question) |
| ~~D34~~ | ~~A term with spaces in `+()` or `-()` is a phrase; in `*()`, each word counts as its own term. (PO question)~~ **Superseded by D36.** |
| D35 | **One term is enough to find a document,** and documents with more of the distinct terms come first. Emphasis is gone. (#78) |
| D36 | **Text in double quotes is one expression,** which counts as one term. (#78) |
| D37 | **`%` stands for any characters, or none,** anywhere in a term. (#78) |
| D38 | **`-` right before a term or an expression excludes it.** (#78) |
| D39 | **A search with only exclusions shows all the other documents,** by file name, without a percentage. (#78) |
| D40 | **Highlighted: terms, expressions and the whole word found by `%`,** never excluded terms. (#78) |

## 3. Background (what exists today)

**[#30 Basic search](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/30)** (`docs/plans/30-basic-search.md`), closed:
- The search page is at `/` and starts with Enter or the button, so D1 and D2 already work.
- All words are required, in the text or in the file name. Case, accents and most word endings are ignored: "contratos" finds "contrato".
- Only whole words are found: "contr" does not find "contrato".
- At most 50 results, as cards with file name, collection and a snippet with the matches in bold.
- There is no query syntax, and the search text is neither logged nor in the URL.

**Data already there:**
- The index stores the full plain text of each document and the position of each word.
- SQLite has the full path and the last indexed date. An unchanged file is skipped, so its date can be old and still be right.
- `ui-preferences.json` stores user preferences.

**Lucene:** a score is not a percentage. Only a value relative to the best result is possible.

**Related epics:** #24 Document indexing with Lucene, #5 Document collections – both closed.

## 4. Part 1 – Search box and patterns

**Confirmed:** D1–D3, D13, D18–D20, D35–D39. The table below has the answers of the first version of the syntax.

### Model

```
contrato "casa de praia" comerc% -garagem
    |            |          |        |
    |            |          |        never in a document found (D38)
    |            |          the start of a word (D37)
    |            the words together, one term (D36)
    one of the terms is enough, in any form (D13, D35); more of them come first
```

### Answered – Part 1

| # | Question | Answer |
|---|---|---|
| ~~Q1.1~~ | Meaning of a word outside parentheses | Must be there, in any form → D13 |
| ~~Q1.2~~ | Two words outside parentheses | Both, anywhere → D14 |
| ~~Q1.3~~ | Meaning of "contains" | Part of a word; one of the terms is enough → D15 |
| ~~Q1.4~~ | Meaning of "emphasis" | Optional, comes first → D16 |
| ~~Q1.5~~ | Only exclusions; pattern typed wrong | Ask for a term → D17; common words → D18 |
| ~~Q1.6~~ | Recent searches | 10, changed in Settings, 0 = off, no clear button → D19, D20 |

**Part 1: closed.**

## 5. Part 2 – Results

**Confirmed:** D5, D7, D8, D21–D24.

### Model

```
[ List | Groups ]  <- remembered (D7)          "Showing the 200 most relevant" (D21)

Contratos                                       <- group, expanded; best result first (D24)
  +----------------------------------------------+
  | Contrato_Aluguel.docx                  100%  |  <- name, relevance (D5, D22)
  | Contratos · indexed on 23/12/2026            |  <- collection, last indexed date (D5)
  | ... do **contrato** de **aluguel** ...       |  <- snippet (D23)
  +----------------------------------------------+  click = new tab (D8)
```

### Answered – Part 2

| # | Question | Answer |
|---|---|---|
| ~~Q2.1~~ | Number of results, virtual paging | Up to 200 at once → D21 |
| ~~Q2.2~~ | Relative relevance | Yes → D22 |
| ~~Q2.3~~ | Snippet on the card | Kept → D23 |
| ~~Q2.4~~ | Order and state of the groups | Most relevant first, expanded → D24 |

**Part 2: closed.**

## 6. Part 3 – Document page

**Confirmed:** D8–D12, D25–D28, D30, D31, D40.

### Model

```
Card -- click --> new tab: document id + search (D8, D31)

  Contrato_Aluguel.docx                         <- title (D9)
  C:\Docs\Contratos\Contrato_Aluguel.docx       <- click copies it (D10)
  [Abrir arquivo original]  [< previous] [next >]   (D27, D30)
  ! The file changed after it was indexed.      <- only when it did (D28)

  All the text, from the index (D25), with the terms in yellow (D12, D40)
```

### Answered – Part 3

| # | Question | Answer |
|---|---|---|
| ~~Q3.1~~ | Meaning of "in full" | All the text → D25; investigation of the layout → D26 |
| ~~Q3.2~~ | Button for the original file | Yes → D27 |
| ~~Q3.3~~ | File changed after indexing | Indexed text and a notice → D28 |
| ~~Q3.4~~ | What is highlighted | Words, `+()` and `*()`, any form → D29 |
| ~~Q3.4b~~ | Mark of `*(contrat)` | The whole word → D32 |
| ~~Q3.5~~ | First match, previous and next | Yes → D30 |
| ~~Q3.6~~ | Search in the address | Yes → D31 |

**Part 3: closed.**

## 7. Dependencies

None so far.

## 8. Settled at refinement

See the defaults in `Search-Index-Epic-Tickets.md`.

# Epic #48 – Search the index – ticket drafts

Status: created in GitHub as #49–#56, in this order. The issues are the current version; this file keeps the findings and defaults.

Q1 was answered with option A.

**Epic goal** (stated in the epic): from the landing page, the user finds a document by what it says, refines the search when needed, and reads it in InfoPhoenix with the terms found highlighted.

**What exists today:** #48 has no sub-issues. #30 gives the search at `/` (button and Enter, up to 50 cards with name, collection and snippet). There is no document page and there are no releases yet. No issues or files were changed.

## Findings from the code

**1. Paragraphs in the indexed text**

| Type | Stored text | What the page would show as it is | Needed |
|---|---|---|---|
| .txt | file as is | correct | nothing |
| .docx | each paragraph and table cell on its own line, with blank lines around; manual line breaks become a space | paragraphs, sometimes with wide gaps | nothing |
| .doc, .rtf | Word's `Range.Text`: paragraphs end with `\r`, table cells with `\r\a`, manual breaks `\v` (Word's documented behaviour, not run here) | one solid block, because `\r` is not a line break in HTML | the page turns these into line breaks, no re-indexing |
| .pdf | one line per visual line, no blank lines between paragraphs (verified on `resources/sample_docs/proverbs/proverbs.pdf`) | the PDF's lines, paragraphs not separated | PdfPig's "double newline" option separates them (verified on the same file); needs re-indexing |
| .xps | one line per visual line; blank lines only when the file has them, as `proverbs.xps` does (same logic run in a probe) | the file's lines | nothing |

**2. Changed file:** `Documents` stores `FileModifiedAt` (file's last write time, UTC) from when it was indexed, and the full path. A different write time means changed; no file means moved or deleted (the two cannot be told apart). No size or hash is needed. The indexer already relies on the same comparison.

**3. "Contains" needs a new field and re-indexing.** The `text` field holds stems without stop words, so `*(ratante)` would not find "contratante". It needs a second field with whole words (lower case, no accents, with positions).
- "Indexar" would not do the re-indexing, because unchanged files are skipped. The `data\index` folder has to be deleted first.
- A wildcard query in Lucene gives every hit the same score by default, so a `*()`-only search would show 100% on every card unless the ticket handles it.

## Open questions

**Q1 – A term with spaces inside a pattern:** what does `-(casa de praia)` mean?
- A) The words together, as a phrase, in any form.
- B) A document with all the words, anywhere.
- C) Each word as its own term, so `-()` leaves out any document with "casa".

**Recommendation: A** for `+()` and `-()`. In `*()`, each word is its own term, because a phrase of word parts is not worth the work. Tickets 5 and 6 are written this way (Q1).

## Defaults settled (change any you disagree with)

| # | Default | Ticket |
|---|---|---|
| F1 | "Open a result" and "Move between the matches" are one ticket. | 1 |
| F2 | The page keeps the lines of the file (no reflow of PDF or XPS lines). `.doc`/`.rtf` marks become line breaks. PDF gets blank lines between paragraphs. | 1 |
| F3 | Previous and next wrap around. No match counter. | 1 |
| F4 | Moved and deleted show the same notice. The check runs when the page opens. | 2 |
| F5 | Relevance is a whole number, at least 1%. | 3 |
| F6 | 200 cards: the time is measured and written in the PR. Above 2 seconds, the owner decides about virtual paging. | 3 |
| F7 | The list is the first view. | 4 |
| F8 | A search with only `+()` (also with `-()`) asks for a term, like only exclusions. | 5 |
| F9 | All patterns look at the text and the file name, as common words do. | 5, 6 |
| F10 | The card snippet also marks the `+()` and `*()` terms. | 5, 6 |
| F11 | Emphasized documents always come before the others. Percentages still never increase down the list, and the first is 100% (so a percentage reflects both emphasis and words). | 5 |
| F12 | Repeated patterns of one kind join their terms. | 5, 6 |
| F13 | No code to detect an old index: the PR says to close InfoPhoenix, delete `data\index` and index again, as in #30. | 1, 6 |
| F14 | 0 latest searches also erases the stored ones; a lower number keeps the newest. The range is 0 to 50. | 7 |
| F15 | Choosing a latest search fills the box; Enter or the button searches. Repetition ignores case and outer spaces. | 7 |

## Proposed tickets (suggested order)

In the acceptance criteria, `D` is an owner decision, `F` a default above, and `A` an assumption. No story points, priority or dates are set. All are sub-issues of #48.

---

### 1. #49 – Document page: open a result and read it with highlights

Order: everything about reading builds on it.
Part of the search epic (#48). No dependencies.

#### Scope
- A click on a result card opens the document in a new tab. The address holds the document and the search.
- The page shows the document name, the full path and all the indexed text, with the words searched highlighted.
- Previous and next buttons move between the matches.

#### Acceptance criteria
- [ ] A click on a card opens a new tab, and the search tab keeps its results. (D8)
- [ ] The document name is the page heading and the tab title. (D9)
- [ ] The full path is easy to find; a click copies it, and the page confirms the copy. (D10; confirmation: A)
- [ ] All the indexed text is shown, with its lines and paragraphs, for all six types. (D25, F2)
- [ ] The words searched are highlighted in yellow in any form ("contratos" also marks "contrato"), readable in light and dark mode. (D12, D29)
- [ ] When only the file name matches, nothing is highlighted and previous and next are disabled. (A)
- [ ] The page opens at the first match; previous and next go to the other matches and wrap around. (D30, F3)
- [ ] F5 shows the same page. (D31)
- [ ] A document that is no longer indexed shows a message, not an error. (A)
- [ ] HTML inside a document is shown as text. (A, as in #30)
- [ ] All text is in pt-BR, via resources.

#### Out of scope
- Original layout (ticket 8); the open button and the file notice (ticket 2).

#### Notes
- Word text (.doc, .rtf) uses `\r`, `\a` and `\v` as breaks.
- PDF paragraphs need the double newline option of `ContentOrderTextExtractor`. The PR says to delete `data\index` and index again (F13).
- Highlight positions are already stored in the index. Never build HTML from document text.
- Check by hand with the six `proverbs.*` files in `resources/sample_docs/proverbs`.

---

### 2. #50 – Document page: open the original file and warn when it changed

Order: completes the document page.
Part of the search epic (#48). Depends on ticket 1.

#### Scope
- "Abrir arquivo original" opens the file in its own program.
- A notice says when the file no longer matches the indexed text.

#### Acceptance criteria
- [ ] The button opens the file in the program Windows uses for it. (D27)
- [ ] Only indexed documents can be opened: the path comes from the database, never from the address. (A)
- [ ] A file changed after indexing shows the indexed text and a notice that says to index the collection again. (D28; wording: A)
- [ ] A moved or deleted file shows the indexed text and a "file not found" notice, and the button is disabled. (D28, F4)
- [ ] An unchanged file shows no notice. (D28)
- [ ] A file that cannot be opened shows a message, not an error. (A)
- [ ] All text is in pt-BR, via resources.

#### Notes
- Changed: the file's last write time differs from `FileModifiedAt`.
- Check by hand that the program's window comes up, since the Web has no window.

---

### 3. #51 – Richer result cards, up to 200 results

Order: independent, and needed before the two views are measured.
Part of the search epic (#48). No dependencies.

#### Scope
- Each card shows name, collection, last indexed date, relevance and snippet.
- The limit goes from 50 to 200 results.

#### Acceptance criteria
- [ ] Each card shows the last indexed date of the document (dd/MM/yyyy, local time). (D5)
- [ ] Each card shows relevance as a whole percentage of the best result: the first is 100%, none is below 1%. (D22, F5)
- [ ] The snippet stays as today. (D23)
- [ ] Up to 200 results are shown at once. (D21)
- [ ] With more than 200, a message says only the most relevant are shown; with exactly 200, it does not. (D21; exact case: A)
- [ ] The time of a search with 200 cards is measured and written in the PR. (F6)
- [ ] All text is in pt-BR, via resources.

#### Out of scope
- Virtual paging; groups (ticket 4).

---

### 4. #52 – Show results as a list or grouped by collection

Order: uses the final card.
Part of the search epic (#48). Depends on ticket 3.

#### Scope
- The user switches between a list and groups by collection.

#### Acceptance criteria
- [ ] The list is shown until the user chooses. (F7)
- [ ] Switching keeps the current results, without typing or searching again. (D7; A)
- [ ] The choice is the same after InfoPhoenix restarts. (D7)
- [ ] Groups are named by collection and ordered by their most relevant result; results inside a group are ordered by relevance. (D24; inside: A)
- [ ] Groups start expanded and can be collapsed. (D24; collapse: A)
- [ ] All text is in pt-BR, via resources.

#### Notes
- The choice goes in `ui-preferences.json`.

---

### 5. #53 – Search patterns: emphasis and exclusion

Order: simpler patterns first, with the help text and pattern reading that ticket 6 reuses.
Part of the search epic (#48). Depends on ticket 1.

#### Scope
- `+(a;b)` emphasis and `-(a;b)` exclusion, together with words outside parentheses.
- A short help text below the search box.

#### Acceptance criteria
- [ ] `+(a;b)` puts documents with any of the terms first and removes none. (D16)
- [ ] With emphasis, percentages still never increase down the list, and the first is 100%. (D22, F11)
- [ ] `-(a;b)` leaves out documents with any of the terms. (D4)
- [ ] Both work in any form, without case and accents, on the text and the file name. (D13, F9)
- [ ] A term with spaces matches the words together: `-(casa de praia)` keeps a document that only has "casa". (Q1)
- [ ] `-(a) -(b)` works like `-(a;b)`, and the same for `+()`. (F12)
- [ ] A pattern typed wrong (such as `-(garagem` or `+()`) is read as common words, with no error. (D18)
- [ ] A search with only exclusions or emphasis asks for a term to search for. (D17, F8)
- [ ] The card snippet and the document page highlight the `+()` terms; `-()` terms are not highlighted. (D29, F10)
- [ ] The help text explains `+()` and `-()`. (D33)
- [ ] All text is in pt-BR, via resources.

---

### 6. #54 – Search pattern: contains

Order: needs a new index field and re-indexing.
Part of the search epic (#48). Depends on tickets 1 and 5.

#### Scope
- `*(a;b)` finds terms also as part of a word.

#### Acceptance criteria
- [ ] `*(contrat)` finds "contrato", "contratante" and "subcontratado"; `*(ratante)` finds "contratante". (D15)
- [ ] With several terms, one is enough. (D15)
- [ ] Case and accents are ignored: `*(colec)` finds "Coleções". (A, as in #30)
- [ ] It works alone and with common words, `+()` and `-()`, on the text and the file name. (D4, F9)
- [ ] With several words in one term, each word counts as its own term. (Q1)
- [ ] A search with only `*()` shows documents with more matches as more relevant, not all at 100%. (D22; A)
- [ ] The card snippet and the document page highlight the whole word: "contratante". (D32, F10)
- [ ] The help text includes `*()`. (D33)
- [ ] After the index is deleted and the collections indexed again, existing documents are found. (F13)
- [ ] All text is in pt-BR, via resources.

#### Notes
- The current field holds stems, so a second field with whole words and positions is needed.
- "Indexar" skips unchanged files: the PR says to close InfoPhoenix, delete `data\index` and index again.
- Lucene wildcard queries give a constant score by default.

---

### 7. #55 – Latest searches in the search box

Order: convenience, after the patterns it has to remember.
Part of the search epic (#48). No dependencies.

#### Scope
- The box offers the latest searches that had results.
- The number is changed in Settings.

#### Acceptance criteria
- [ ] Only searches with at least one result are kept. (D3)
- [ ] They are offered newest first, without repetition; a repeated search moves to the top. (A, F15)
- [ ] Choosing one fills the box; Enter or the button searches. (D2, F15)
- [ ] They are kept after InfoPhoenix restarts. (A)
- [ ] The number is 10 by default and can be changed in Settings, from 0 to 50. (D19, F14)
- [ ] A lower number keeps only the newest; 0 offers none, stores none and erases the stored ones. (D19, F14)
- [ ] Search text is not written to the logs. (A, as in #30)
- [ ] All text is in pt-BR, via resources.

#### Out of scope
- A button to clear the list. (D20)

---

### 8. #56 – Investigate showing the original layout

Order: last, because nothing in this epic depends on it.
Part of the search epic (#48). No dependencies. Type: investigation.

#### Scope
- Compare ways to show a document with its original layout: a viewer, or conversion to HTML or Markdown while indexing.

#### Acceptance criteria
- [ ] A document in `docs/` compares the options for the six file types. (D11, D26)
- [ ] For each option it says whether the highlights still work, what it adds (packages, programs, index or disk size) and whether it needs re-indexing. (A)
- [ ] It ends with a recommendation, which may be to keep the text only. (D26)

#### Out of scope
- Building the chosen option.

## Changes to existing issues

After approval, update #48:
- Replace "Candidate tickets" with these eight.
- Remove "To settle at refinement", with Q1's answer added to the patterns table.
- State that existing indexes must be deleted and rebuilt after tickets 1 and 6.

## Risks

- **Re-indexing is manual.** If the step is forgotten after ticket 6, `*()` finds nothing in old documents and no message says why. This is acceptable only while the owner is the sole user. Releasing before then would call for code that detects an old index.
- **Ticket 5 is the riskiest for effort.** Phrases in `+()` and `-()` (Q1 option A) also mean highlighting phrases. Option B would be cheaper.

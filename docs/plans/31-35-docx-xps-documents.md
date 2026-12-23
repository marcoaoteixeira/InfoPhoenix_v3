# #31 and #35 – .docx and .xps documents – plan

Tickets: [#31](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/31) and
[#35](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/35) (epic #24 "Document indexing with Lucene") · Stack: .NET 11
(`src/Nameless.InfoPhoenix.Web`) · UX spec: not needed · ADR: none.

## Goal

Index the text of `.docx` and `.xps` files. Both are ZIP files with XML inside, so they are read with what .NET already has: no
Microsoft Word, no WPF and no new package (owner's decision). Two readers and two registration lines, as planned in
[#27](27-document-readers.md).

## Decisions

Both readers:

- Elements are found by their local name, whatever the namespace, so the "strict" variant of `.docx` is read too.
- The file is opened with the same sharing as `.txt`.
- A file that is not a ZIP (also a password-protected `.docx`), is damaged, or has no document or page part throws: the run counts it
  as failed and goes on.
- They share no base class: only the opening of the file is the same.

`.docx`:

- Read parts: document, headers, footers, footnotes, endnotes and comments, the same text that Word gives for `.doc`.
- Runs are joined with nothing between them, because Word splits words over runs. A paragraph has a line break before and after it
  (a text box is a paragraph inside another). Tabs and line breaks become a space, and a non-breaking hyphen becomes `-`.
- Only `t` elements have text, so deleted text and field codes are left out. `Fallback` is skipped: it repeats the text boxes.

`.xps`:

- The text is the `UnicodeString` of each `Glyphs`. The same `OriginY` as the one before joins them, another one starts a line. Word
  writes its own spaces, so no distance is measured. The words of the sample and of a longer accented document came out equal to
  their `.txt`.
- Pages are ordered by the number in their name, because the ZIP is not in page order. A leading `{}` is an escape and is removed.

## Accepted limits

- `.xps`: a word with a raised or lowered part, such as a footnote number in its middle, is split. A word hyphenated at the end of a
  line stays in two.
- `.xps`: checked with files made by Word and one 12-page file made by WPF, where two table cells on one line came out joined. A
  program that writes no spaces between columns, or places lines by a transform instead of `OriginY`, has words joined. Scanned
  pages have no text and are found by their file name.
- `.docx`: text inside charts, SmartArt and embedded files is not read. Text moved with tracked changes appears twice.

## Tasks

1. `DocxDocumentReader`, `XpsDocumentReader` and their registration in `Program.cs`.
2. The tests below.

## Tests

The small files are built by the tests as ZIPs; no new sample is needed.

- `.docx`: a word over several runs is joined; paragraphs, cells, tabs and line breaks separate; a text box appears once and apart from
  the text around it; deleted text and field codes are left out; headers, footers and notes are read.
- `.xps`: `Glyphs` of a line are joined and lines are apart; page 2 comes before page 10; `{}` is removed.
- Both: truncated file, and ZIP without the expected part, throw; file open in another program is read.
- Registration: `.docx` and `.xps` have their reader.
- Indexing: a corrupt file of each type fails and the run goes on; the samples `proverbs.docx` and `proverbs.xps` have the words of
  `proverbs.txt`. The counts of the sample test change: `lorem_ipsum` (1, 0), `poems` (4, 0), `proverbs` (4, 2), 16 entries in all.

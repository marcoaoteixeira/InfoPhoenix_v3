# #34 – PDF documents – plan

Ticket: [#34](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/34) (epic #24 "Document indexing with Lucene") · Stack:
.NET 11 (`src/Nameless.InfoPhoenix.Web`) · UX spec: not needed · ADR: none.

## Goal

Index the text of `.pdf` files. One new reader and one registration line, as planned in [#27](27-document-readers.md).

## Decisions

- **PdfPig** (Apache-2.0, no dependencies), requested by the owner. Its default options are kept: slightly damaged files are recovered.
- The text comes from `ContentOrderTextExtractor`, which keeps lines apart. `page.Text` joins the last word of a line to the first
  of the next, and neither would be found.
- The file is opened with the same sharing as `.txt`, so another program can save it meanwhile.
- A corrupt or password-protected file throws: the run counts it as failed and goes on.
- A scanned PDF has only images. It is indexed with no text and found by its file name.
- PDF files already in a collection are picked up by its next indexing, because unsupported files are never recorded.

## Tests

- Reader: accents, lines and pages; page without text; truncated file; file open in another program; cancel.
- Indexing: a corrupt PDF fails and the run goes on; the text of the sample `proverbs.pdf` has the words of `proverbs.txt`.

# #50 – Document page: open the original file and warn when it changed – plan

Ticket: [#50](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/50) (epic #48 "Search the index").

## Goal

"Abrir arquivo original" on the document page opens the file in its own program, and a notice says when the file no longer matches
the indexed text.

## Decisions

| Topic | Decision | Alternative (rejected) |
|---|---|---|
| How to open | `explorer.exe "<path>"`. The program does not become a child of the Web. | `Process.Start` with `UseShellExecute`: the program joins the Web's job and process tree, so closing InfoPhoenix kills it and unsaved work is lost. Measured, also with a graceful stop. |
| Which file | The path of the row found by the id in the address. The page is interactive, so no new endpoint is needed. | An endpoint that opens files. |
| Changed | The last write time differs from `FileModifiedAt`, newer or older, as in the indexing. | Comparing the content. |
| When to check | When the page opens and again at the click. | Watching the file. |
| No program for the file type | Windows asks which one to use. The page shows a message only when Explorer itself cannot start. | – |

## Tests

- `OriginalFileTests`: unchanged, changed (newer and older), missing file and missing folder.
- By hand: the program comes up in front of the browser, and stays open after "Fechar" in the tray.

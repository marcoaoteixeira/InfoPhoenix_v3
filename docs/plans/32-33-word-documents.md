# #32 and #33 – .doc and .rtf documents – plan

Tickets: [#32](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/32) and
[#33](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/33) (epic #24 "Document indexing with Lucene") · Stack: .NET 11
(`src/Nameless.InfoPhoenix.Web`) · UX spec: not needed · ADR: none.

## Goal

Index the text of `.doc` and `.rtf` files with the installed Microsoft Word, through the interop DLLs in `resources/libs`. Both
tickets share the same code: one `WordDocumentReader` for each extension, over one `WordApplication`.

## Owner's criteria

| Criterion | How |
|---|---|
| Only one Word for InfoPhoenix | `WordApplication` is a singleton and there is one indexing run at a time. Word starts with the first document. |
| Each document is opened, read and closed | Opened read-only, closed without saving in a `finally`, also when the read fails. The file is then free. |
| No Word left when InfoPhoenix ends | `IDocumentReader.Close` closes Word at the end of each run, and stopping the Web ends the run. If the Web is killed, Windows closes Word: `KillOnCloseJob` ties the two processes. |

## Decisions

- Word is also closed after each run, not only at the end of InfoPhoenix: it would use memory while idle. Starting it takes 1 to 2 s.
- **A document of the user is never closed.** Windows may open a double-clicked document in our hidden Word, which then becomes
  visible. That Word is let go, and the next document starts another one.
- Word is never searched for or closed by window title. Its process is found once, at the start, by a unique title.
- Alerts and macros are off. A wrong password is always given, so a protected file fails instead of waiting for an answer.
- Word opens unknown content as plain text. That is refused, so a corrupt file counts as failed instead of being indexed as garbage.
- The hidden `~$` files that Office keeps beside an open document are ignored.
- The App waits 15 s, not 5 s, for the Web to stop. The two processes are tied only after Word has started, so a Web killed during a
  slow start could leave it behind.
- The interop types are embedded: no extra DLL is shipped.
- Without Word installed, `.doc` and `.rtf` files count as failed and are tried again by the next run.

## Tests

The tests that need Word are skipped where it is not installed.

- `.doc` and `.rtf` samples have the words of `proverbs.txt`; the accents of `Horror.rtf` are kept.
- Truncated, garbage and locked files fail, the next file is read by the same Word, and no file stays in use.
- `Close` ends the process and the next read starts another; a Word with a visible window is left to the user.
- The job ends a process when disposed, and not after it was let go.
- Through the app's services, both types share one Word, and closing the readers ends it. Word also ends when its job does.
- The readers are closed when a run ends, is cancelled or fails.

Checked by hand with the same classes: a password-protected file, a document opened by the user during the reads, and the process
killed with Word open (no Word was left).

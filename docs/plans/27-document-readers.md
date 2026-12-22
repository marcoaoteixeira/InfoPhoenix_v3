# #27 – Document readers and .txt support – plan

Ticket: [#27](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/27) (epic #24 "Document indexing with Lucene") · Stack:
.NET 11 (`src/Nameless.InfoPhoenix.Web`) · Split: **BACKEND-ONLY** (one .NET developer) · UX spec: not needed · ADR: none.

## Goal

Return the text of a document, with the reader chosen by file extension. Only `.txt` now; a new file type is one new class and one
registration line. No UI, endpoints, packages, schema or Lucene.

## API

New folder `src/Nameless.InfoPhoenix.Web/Documents/`:

```csharp
public interface IDocumentReader {
    string Extension { get; }   // with the dot: ".txt"
    Task<string> ReadAsync(string path, CancellationToken ct = default);   // throws when the file cannot be read
}

public sealed class DocumentReaders(IEnumerable<IDocumentReader> readers) {
    // null: no reader supports this extension. Does not touch the disk.
    public IDocumentReader? Find(string path);
}

public sealed class TxtDocumentReader : IDocumentReader;
```

`Program.cs`: two lines right after `AddSingleton<UiPreferencesStore>()`, plus the `using`. Keeping them away from the end of
the service list avoids a conflict with #25, which will probably add its lines there.

```csharp
builder.Services.AddSingleton<IDocumentReader, TxtDocumentReader>();
builder.Services.AddSingleton<DocumentReaders>();
```

How a caller (#28) tells the outcomes apart:

| Outcome | What the caller sees |
|---|---|
| Unsupported extension | `Find` returns `null` |
| Unreadable (in use, missing, no permission, corrupt) | `ReadAsync` throws |
| Empty file | `ReadAsync` returns `""` |

## Decisions

| Topic | Decision | Alternative (rejected) |
|---|---|---|
| Input | A file **path**. Each reader opens the file the way it needs. | A `Stream` – Word Interop (#32) needs a path; readers that need a stream can open one from the path. |
| Async | `Task<string>`. Readers over synchronous libraries return `Task.FromResult(...)`; #28 runs them in the background anyway. | Sync only – `.txt` has real async reads and cancellation. |
| Choice | `Find` compares `Path.GetExtension(path)` with `Extension`, `OrdinalIgnoreCase`. One extension per reader: every planned format has exactly one. | Keyed services – keys are case-sensitive. List of extensions – nothing needs it yet. |
| Errors | Readers do not catch, log or wrap: libraries throw different exception types, and #28 needs only "it failed" plus the exception to log. | A result type with an error enum – more code, and #28 must still catch unexpected exceptions. |
| Encoding | Read with strict UTF-8 (`throwOnInvalidBytes: true`); on `DecoderFallbackException`, rewind and read again as Windows-1252, which never fails. | Charset detection library – a new package for a guess. |
| Windows-1252 | `CodePagesEncodingProvider.Instance.GetEncoding(1252)!` in a static field of `TxtDocumentReader`. **No global registration and no package**: it is part of .NET 11. | `Encoding.RegisterProvider` in `Program.cs` – global state, and unit tests would need it too. |
| UTF-16 | Files **with BOM** come for free (`StreamReader` detects it). Without BOM: not supported. | – |
| Sharing | Open with `FileShare.ReadWrite \| FileShare.Delete`: reads files open in another program and does not block its save. Only a file locked against reading throws `IOException`. | `File.ReadAllText`/`ReadAllBytes` – fail whenever another program has the file open for writing. |

Core of `TxtDocumentReader`:

```csharp
await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
try {
    using var reader = new StreamReader(stream, StrictUtf8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
    return await reader.ReadToEndAsync(ct);
} catch (DecoderFallbackException) {
    stream.Position = 0;
    using var reader = new StreamReader(stream, Windows1252, detectEncodingFromByteOrderMarks: false);
    return await reader.ReadToEndAsync(ct);
}
```

The encoding, sharing and exception behaviour above was confirmed with a prototype on SDK 11.0.101 without any package.

## Developer tasks (build order)

1. `IDocumentReader`, `TxtDocumentReader` and its tests. (AC1)
2. `DocumentReaders`, registration in `Program.cs` and its tests. (AC2, AC3)

## Test strategy

Unit tests in `tests/Nameless.InfoPhoenix.Web.Tests/Documents/`, on temp files written as **bytes** (the sample files are plain ASCII).

`TxtDocumentReader`:
- `ação “x” €` as UTF-8 without BOM, UTF-8 with BOM, Windows-1252 and UTF-16 LE with BOM → same text, no BOM character. (AC1)
- Windows-1252 with the first accent after 100,000 ASCII characters → full text, nothing lost or repeated. (AC1, rewind)
- Empty file → `""`.
- File open for writing in another handle that shares reading → text is read.
- File open with `FileShare.None` → `IOException`.

`DocumentReaders`:
- `a.txt` and `A.TXT` → the `.txt` reader; `a.xyz` and a name without extension → `null`. (AC2)
- With a second, fake reader in the list → each extension finds its own reader. (AC3)
- Resolved from `InfoPhoenixWebFactory` → finds the `.txt` reader. (registration)

## Risks

- A UTF-8 file **with BOM** and an invalid byte does not fall back: the byte becomes `�` and the rest is read. Accepted.
- A Windows-1252 file whose accents happen to form valid UTF-8 (e.g. `Ã§`) is read as UTF-8. Very rare in real text.
- The whole text is held in memory; #28 reads one file at a time.

Notes for #28: catch any exception from `ReadAsync` except the run's own cancellation, log it and count it as failed. Do not record
unsupported files as indexed, so they are picked up when their reader arrives.

Security: read-only access, never writes. Do not log document text. No new entry point.

No ADR needed: a small internal abstraction; no framework, external API or schema change.

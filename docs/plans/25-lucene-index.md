# #25 – Lucene index foundation – plan

Ticket: [#25](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/25) (epic #24 "Document indexing with Lucene") ·
Stack: .NET 11 (`Nameless.InfoPhoenix.Web`) · Split: **BACKEND-ONLY** (one .NET developer) · UX spec: not needed (no UI) · ADR: none.

## Goal

One class that writes the search index, and one analyzer that indexing (#28) and search (#30) share.
Out of scope: reading files (#27), the `Documents` table (#26), indexing runs (#28), and searching (#30).

## Public API

```csharp
// Indexing/DocumentIndex.cs – singleton
public sealed class DocumentIndex(AppPaths paths) : IDisposable {
    void Save(Guid documentId, Guid collectionId, string fileName, string text);   // adds or replaces
    void Remove(Guid documentId);
    void RemoveCollection(Guid collectionId);
    void Commit();                                                                 // writes the changes above to disk
    IReadOnlySet<Guid> ListDocumentIds(Guid collectionId);                         // includes changes not yet committed
}

// Indexing/PortugueseText.cs
internal static class PortugueseText {
    static Analyzer CreateAnalyzer();
}
```

The methods are synchronous, like Lucene, and safe to call from several threads. An unknown id is not an error.

## Decisions

"Verified" means tried on .NET 11 with Lucene.NET 4.8.0-beta00018, in a prototype or in a copy of this solution.

| Topic | Decision | Alternative (rejected) |
|---|---|---|
| Analyzer | Own chain, see below. | `BrazilianAnalyzer`: see below. |
| Commit | **The caller commits.** A commit takes about 50 ms, because it waits for the disk. 1000 documents of 500 words: 54 s with one commit each, 1.9 s with one every 50 (verified). | Commit inside `Save`: simpler, but almost a minute more for 1000 files. |
| Missing index | **`ListDocumentIds`.** #28 skips a file only if its row is up to date **and** its id is in this set. A missing index is created empty, so every collection is indexed again, whichever runs first. | A "was just created" flag: the first collection's run would clear it for all the others. |
| Opening | At first use, with `Lazy<IndexWriter>`. A problem with the index does not stop the Web from starting. | At startup: a broken or locked index would block the whole application. |
| Lifetime | One `IndexWriter` in the singleton. The container disposes it on shutdown, which also commits what is pending. | One writer per run: search and "delete collection" would need their own. |
| Killed Web | **Nothing to do.** `write.lock` stays on disk, but the lock itself is held by Windows and ends with the process (verified, see below). | Delete `write.lock` at startup: not needed, and it hides a second running Web. |
| Damaged index | **No automatic repair.** The error reaches the caller, which logs it. To recover: close InfoPhoenix, delete the `index` folder, and index again. No kill damaged it in the tests. | Recreate it on error: damage shows up as at least four exception types, so it would mean catching almost everything and deleting the index. |
| Search | **Not in this ticket.** Tests read the index directly. #30 adds its method to this class. | A search method now: #30 would change it. |
| File name | Stored, not searchable. | Searchable: "Relatório.txt" becomes the single word `relatorio.txt`, so "relatorio" would not find it (verified). #30 decides whether it is wanted. |

### Analyzer

Order: `StandardTokenizer` → lower case → remove accents → stop words → plural rules → `BrazilianStemFilter`.

Why not `BrazilianAnalyzer` as it is:

- Its stemmer already ignores accents, so "colecao" finds "coleção". Its stop words do not: the list has "nao" but not "não".
  A search for "nao" is dropped as a stop word, although "não" is in the index. **Removing accents before the stop words** fixes
  this, because the list is written without accents.
- It does not match many plurals: "coleção" gives `coleca` and "coleções" gives `coleco`. The same happens with imagem/imagens,
  jornal/jornais and papel/papéis. Three `PatternReplaceFilter` rules fix them:

| Analyzer | Related words matched (91 pairs: plurals, verbs, derived words) | Accents ignored |
|---|---|---|
| `BrazilianAnalyzer` | 49 | all but the stop words |
| **Chosen chain** | **80** | all |
| Same chain with `PortugueseStemFilter`, only the `oes` rule | 78 | all |
| `PortugueseAnalyzer` | fewer (24 of the first 55) | no: "coleções" ≠ "colecoes" |

Still not matched: fácil/fáceis, útil/úteis, pão/pães, pagar/pagamento, criar/criação. As with any stemmer, some different words
match: conta/conto, porta/porto. Both are accepted.

### Kill tests

| Test | Result |
|---|---|
| Process killed while writing, 25 times (15 with a commit per document, 10 with a commit every 10) | The next start opened the index in less than 0.2 s every time. Every committed document was there, with no duplicates, and Lucene's `CheckIndex` found no damage. |
| Published Web killed with 20 documents committed and 5 not | The next start worked and had the 20. |
| Published Web stopped through the control API with 5 not committed | It exited in about 60 ms, and the 5 were kept. |
| Second process on the same index | `LockObtainFailedException` after 1 s. The first one is not affected. |

## Developer tasks (build order)

1. **Package**: `Lucene.Net.QueryParser` `4.8.0-beta00018` in `Directory.Packages.props` (new "Search" group), and the
   `PackageReference` in the Web project.
2. **`AppPaths.IndexDirectory`** = `Path.Combine(DataDirectory, "index")`. (AC4)
3. **`Indexing/PortugueseText.cs`** (AC1):

   ```csharp
   public static Analyzer CreateAnalyzer() => Analyzer.NewAnonymous((_, reader) => {
       var tokenizer = new StandardTokenizer(LuceneVersion.LUCENE_48, reader);
       TokenStream stream = new LowerCaseFilter(LuceneVersion.LUCENE_48, tokenizer);

       // Before the stop words, which are listed without accents.
       stream = new ASCIIFoldingFilter(stream);
       stream = new StopFilter(LuceneVersion.LUCENE_48, stream, BrazilianAnalyzer.DefaultStopSet);
       // Plurals the stemmer misses: coleções, imagens, and jornais or papéis (but not país or leis).
       stream = new PatternReplaceFilter(stream, new Regex("(oes|aos)$"), "ao", all: false);
       stream = new PatternReplaceFilter(stream, new Regex("ns$"), "m", all: false);
       stream = new PatternReplaceFilter(stream, new Regex("(?<=..[ae])is$"), "l", all: false);
       stream = new BrazilianStemFilter(stream);

       return new TokenStreamComponents(tokenizer, stream);
   });
   ```

4. **`Indexing/DocumentIndex.cs`** (AC2, AC3, AC4):
   - Writer: `new IndexWriter(FSDirectory.Open(paths.IndexDirectory), new IndexWriterConfig(LuceneVersion.LUCENE_48, PortugueseText.CreateAnalyzer()))`
     inside the `Lazy`. It creates the folder.
   - Fields, with their names as `internal const`: `documentId` and `collectionId` as `StringField`, `fileName` as `StoredField`,
     `text` as `TextField`. All are stored.
   - `Save` uses `UpdateDocument` with the document id term. The two removals use `DeleteDocuments`.
   - `ListDocumentIds` opens `DirectoryReader.Open(writer, applyAllDeletes: true)`, searches the collection id, and loads only the
     `documentId` field. It took about 0.1 s for 500 documents of 5000 words.
   - `Dispose` does nothing if the writer was never opened. Otherwise it disposes the writer, then its directory.
5. **`Program.cs`**: one line, `builder.Services.AddSingleton<DocumentIndex>();`, after `CollectionService`, and its `using`.
   #27 edits the same area, so change nothing else there.
6. **Tests**, below, written along with each step.

With this code in a copy of the solution, the build has no warnings, all existing Web tests and a draft of the tests below pass, and the self-contained publish
works and grows by about 8 MB (136 to 144 MB).

## Test strategy

Tests in `Indexing/DocumentIndexTests.cs`, on a real index in a temporary folder. After `Commit`, they open the folder with
`DirectoryReader` and search with `QueryParser` and `PortugueseText.CreateAnalyzer()`.

**Create `DocumentIndex` directly**, with an `AppPaths` on the temporary folder. **Do not use `InfoPhoenixWebFactory`**: its `Dispose`
returns while the host is still closing the index, so deleting the folder fails with "write.lock is being used" (seen in 5 of 6
runs). A direct `Dispose` closes everything before it returns. #28 will need the host: see "Rules for the next tickets".

| AC | Tests |
|---|---|
| AC1 | Theory with text and search: coleção/colecao, colecao/coleção, COLEÇÃO/colecao, coleções/colecao, coleção/colecoes, imagens/imagem, jornais/jornal, comprou/comprar. One negative case: contrato/coleção finds nothing. |
| AC1 | The analyzer gives no terms for "não" and for "nao". |
| AC2 | Save the same id twice with different text: one document, only the new text is found, and file name and text are stored as given. |
| AC3 | Two collections, remove one: its ids are gone and the other's remain. Also remove a single document. |
| AC4 | Save, commit and dispose, then open a second `DocumentIndex` on the same folder: the id is listed. |
| AC4 | Same, with nothing committed before the dispose: the id is still listed. |
| – | An empty `write.lock` already in the folder: `Save` works. |
| – | No index folder: `ListDocumentIds` returns an empty set. |

The real kill is not automated: it needs a second process, and the result comes from Windows and Lucene, not from this code.

## Rules for the next tickets

- **#28**: save the files of a batch (about 50), call `Commit`, and only then set their last indexed dates. In the other order, a
  kill leaves a changed file marked as indexed with its old text. Also call `Commit` after removals.
- **#28**: use `ListDocumentIds` as described in "Missing index".
- **#28**: tests that use the index through `InfoPhoenixWebFactory` must dispose the `DocumentIndex` before the factory deletes its
  folder. Disposing it twice is harmless.
- **#30**: a search made only of stop words ("não", "de") gives an empty query and no results.
- **#30**: skip a result whose document is no longer in SQLite. A kill between the two removals can leave one behind.

## Security

No new entry point. The index holds the full text of the documents, unencrypted, in the user's own profile, like the database.
Never log document text.

## Risks

- **Changing the analyzer or the fields later** needs a new index: delete the folder and index again.
- **Accents stored as separate characters** (some PDFs and files from macOS) are not matched (verified). If a reader produces them,
  it should call `text.Normalize()`.
- **Lucene.NET 4.8 is a beta**; the version stays pinned.

No ADR needed: Lucene.NET, the single index and its location are already decided in `CLAUDE.md` and the epic.

using Nameless.InfoPhoenix.Web.Collections;
using Nameless.InfoPhoenix.Web.Documents;

namespace Nameless.InfoPhoenix.Web.Indexing;

/// <summary>
///     Why "Recriar documentos" did not start, or did not finish.
/// </summary>
public enum RecreationError {
    CollectionNotFound,
    NotIndexed,
    FolderUnavailable,
    Outdated,
    CopyUnusable,
    NotWritten,
    FileInUse,
    Unfinished,
    NotDeleted,
    DeletedForGood,
    Unexpected
}

/// <summary>
///     What a recreation of a collection would do, shown to the user before it starts.
/// </summary>
/// <param name="DirectoryPath">The folder of the collection.</param>
/// <param name="ToDelete">Document files in the folder.</param>
/// <param name="WithoutCopy">Those of them that are not a document of the collection, and so do not come back.</param>
/// <param name="Changed">Documents whose file is not the one that was copied.</param>
/// <param name="UsesRecycleBin">Whether the deleted files go to the Recycle Bin.</param>
public sealed record RecreationPreview(string DirectoryPath, int ToDelete, int WithoutCopy, int Changed, bool UsesRecycleBin) {
    public RecreationError? Error { get; init; }
}

/// <summary>
///     The summary of a recreation.
/// </summary>
/// <param name="Recreated">Documents written back to the folder; zero when the run stopped before the end of them.</param>
public sealed record RecreationResult(int Recreated) {
    public RecreationError? Error { get; init; }

    /// <summary>
    ///     The file that the error is about.
    /// </summary>
    public string? FileName { get; init; }
}

/// <summary>
///     Replaces the document files in the folder of a collection with the copies in the database.
/// </summary>
/// <remarks>
///     First every copy is written as a temporary file, then each old file is deleted and a temporary file takes its
///     name. A temporary file that is left marks an unfinished run: until another one ends, the collection must not be
///     indexed, or the copies of the missing files would be removed.
/// </remarks>
public sealed class DocumentRecreation(
    CollectionStore collections, DocumentStore documents, DocumentReaders readers, RecycleBin recycleBin,
    ILogger<DocumentRecreation> logger) {
    /// <summary>
    ///     Whether the folder has a temporary file of one of these documents.
    /// </summary>
    public static bool IsUnfinished(string directoryPath, IEnumerable<Guid> documentIds) {
        ArgumentNullException.ThrowIfNull(documentIds);

        var names = documentIds.Select(TemporaryName).ToHashSet(StringComparer.OrdinalIgnoreCase);

        return Directory.EnumerateFiles(directoryPath, TemporaryName("*")).Any(path => names.Contains(Path.GetFileName(path)));
    }

    /// <summary>
    ///     Creates the files of the documents that are missing in the folder, after a restore. A file that is there is
    ///     never changed, and the folder is created only when there is something to write.
    /// </summary>
    /// <returns>
    ///     Whether a file or the folder could not be created, and whether a missing document has no usable copy. When
    ///     something could not be created, also a document whose file is there counts.
    /// </returns>
    public async Task<(bool IsFailed, bool HasMissingCopy)> CreateMissingAsync(Collection collection) {
        ArgumentNullException.ThrowIfNull(collection);

        var folder = collection.DirectoryPath;
        var rows = (await documents.ListAsync(collection.Id))
                  .OrderBy(row => row.FileName, StringComparer.OrdinalIgnoreCase)
                  .ToList();
        var present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var isFailed = false;

        // A relative path would be of the folder of the Web.
        if (!Path.IsPathFullyQualified(folder)) {
            logger.LogFolderNotFullPath(folder);
            isFailed = rows.Count > 0;
        }
        else {
            try {
                present.UnionWith(new DirectoryInfo(folder).EnumerateFiles().Select(file => file.Name));
            }
            catch (DirectoryNotFoundException) {
                // It is created below.
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                logger.LogFolderUnavailable(ex, folder);
                isFailed = rows.Count > 0;
            }
        }

        var copyDates = await documents.ListCopyDatesAsync(collection.Id);
        var missing = rows.Where(row => !present.Contains(row.FileName)).ToList();
        var usable = missing.Where(HasUsableCopy).ToList();
        // Known before anything is written: the user is told also when the writing stops early.
        var hasMissingCopy = usable.Count < missing.Count;

        foreach (var row in isFailed ? [] : usable) {
            var target = Path.Combine(folder, row.FileName);
            // Not the name of "Recriar documentos": one that is left does not stop "Indexar".
            var temporary = Path.Combine(folder, TemporaryName($"restore-{row.Id}"));

            try {
                var copy = (await documents.FindCopyAsync(row.Id))!;
                Directory.CreateDirectory(folder);
                await copy.WriteToAsync(temporary, CancellationToken.None);
                // Never over a file that is there.
                File.Move(temporary, target);
            }
            catch (InvalidDataException ex) {
                logger.LogNotRecreated(ex, target);
                hasMissingCopy = true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                logger.LogNotRecreated(ex, target);
                isFailed = true;
            }
            finally {
                try {
                    if (File.Exists(temporary)) {
                        File.Delete(temporary);
                    }
                }
                // Held for a moment by an antivirus or a sync program. What is left has not the name that stops
                // "Indexar".
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                    logger.LogTemporaryFileLeft(ex, temporary);
                    isFailed = true;
                }
            }

            // The others would fail too, and on a full disk each one only after filling it again.
            if (isFailed) {
                break;
            }
        }

        // "Recriar documentos" refuses a collection with any document without a copy, also with its file there.
        if (isFailed) {
            hasMissingCopy |= !rows.All(HasUsableCopy);
        }

        return (isFailed, hasMissingCopy);

        // A name can come from a restored database.
        bool HasUsableCopy(DocumentFile row) => copyDates.ContainsKey(row.Id) && readers.IsDocumentName(row.FileName);
    }

    /// <summary>
    ///     Changes nothing.
    /// </summary>
    public async Task<RecreationPreview> PreviewAsync(Guid collectionId, CancellationToken cancellationToken = default) {
        return (await LookAsync(collectionId, cancellationToken)).Preview;
    }

    /// <summary>
    ///     Does what <paramref name="confirmed" /> says, or nothing when that is no longer true.
    /// </summary>
    /// <param name="report">Called with the number of documents replaced and of all of them.</param>
    /// <param name="cancellationToken">Stops between two files.</param>
    public async Task<RecreationResult> RunAsync(Guid collectionId, RecreationPreview confirmed, Action<int, int> report,
                                                 CancellationToken cancellationToken) {
        ArgumentNullException.ThrowIfNull(confirmed);
        ArgumentNullException.ThrowIfNull(report);

        var (preview, rows, files) = await LookAsync(collectionId, CancellationToken.None);

        if (preview.Error is { } error) {
            return Failed(error);
        }

        if (preview != confirmed) {
            return Failed(RecreationError.Outdated);
        }

        // A name can come from a restored database.
        if (rows.FirstOrDefault(row => !readers.IsDocumentName(row.FileName)) is { } unsafeRow) {
            return Failed(RecreationError.CopyUnusable, unsafeRow.FileName);
        }

        var folder = preview.DirectoryPath;

        try {
            Directory.CreateDirectory(folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            logger.LogFolderUnavailable(ex, folder);

            return Failed(RecreationError.FolderUnavailable);
        }

        if (await PrepareAsync(folder, rows, files, cancellationToken) is { } notPrepared) {
            return notPrepared;
        }

        var allowForGood = !preview.UsesRecycleBin;
        var listed = files.ToDictionary(file => file.Name, file => file.FullName, StringComparer.OrdinalIgnoreCase);
        var done = 0;
        report(done, rows.Count);

        foreach (var row in rows) {
            if (cancellationToken.IsCancellationRequested) {
                return Failed(RecreationError.Unfinished, row.FileName);
            }

            var target = Path.Combine(folder, row.FileName);

            try {
                // Only a file that was there when the run started: any other one is not overwritten either.
                if (listed.TryGetValue(row.FileName, out var old)) {
                    recycleBin.Delete(old, allowForGood);
                }

                File.Move(Path.Combine(folder, TemporaryName(row.Id)), target);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                logger.LogNotRecreated(ex, target);

                return Failed(RecreationError.Unfinished, row.FileName);
            }

            report(++done, rows.Count);
        }

        var names = rows.Select(row => row.FileName).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var file in files.Where(file => !names.Contains(file.Name))) {
            if (cancellationToken.IsCancellationRequested) {
                return new RecreationResult(done) { Error = RecreationError.NotDeleted, FileName = file.Name };
            }

            try {
                recycleBin.Delete(file.FullName, allowForGood);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                logger.LogNotDeleted(ex, file.FullName);

                // Gone all the same: Windows deleted it for good, and "could not delete it" would not be true.
                var problem = File.Exists(file.FullName) ? RecreationError.NotDeleted : RecreationError.DeletedForGood;

                return new RecreationResult(done) { Error = problem, FileName = file.Name };
            }
        }

        return new RecreationResult(done);
    }

    private static string TemporaryName(Guid documentId) => TemporaryName(documentId.ToString());

    // "~$" and ".tmp": "Indexar" never reads it.
    private static string TemporaryName(string id) => $"~$InfoPhoenix-{id}.tmp";

    private static RecreationResult Failed(RecreationError error, string? fileName = null) {
        return new RecreationResult(0) { Error = error, FileName = fileName };
    }

    // The documents in the order of their names, the document files of the folder, and the numbers about both.
    private async Task<(RecreationPreview Preview, List<DocumentFile> Documents, List<FileInfo> Files)> LookAsync(
        Guid collectionId, CancellationToken cancellationToken) {
        var collection = await collections.GetAsync(collectionId, cancellationToken);

        if (collection is null) {
            return (Empty(string.Empty, RecreationError.CollectionNotFound), [], []);
        }

        var folder = collection.DirectoryPath;
        var rows = (await documents.ListAsync(collectionId, cancellationToken))
                  .OrderBy(row => row.FileName, StringComparer.OrdinalIgnoreCase)
                  .ToList();
        var copyDates = await documents.ListCopyDatesAsync(collectionId, cancellationToken);

        // Without a document, the run would empty the folder and write nothing.
        if (rows.Count == 0 || rows.Any(row => !copyDates.ContainsKey(row.Id))) {
            return (Empty(folder, RecreationError.NotIndexed), [], []);
        }

        List<FileInfo> files;

        try {
            files = new DirectoryInfo(folder).GetFiles()
                                             .Where(file => !file.Name.StartsWith("~$", StringComparison.Ordinal)
                                                            && readers.Find(file.Name) is not null)
                                             .ToList();
        }
        catch (DirectoryNotFoundException) {
            files = [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            logger.LogFolderUnavailable(ex, folder);

            return (Empty(folder, RecreationError.FolderUnavailable), [], []);
        }

        var byName = rows.ToDictionary(row => row.FileName, StringComparer.OrdinalIgnoreCase);
        var changed = files.Count(file => byName.TryGetValue(file.Name, out var row) && copyDates[row.Id] != file.LastWriteTimeUtc);
        // The two files that the Recycle Bin is most likely to refuse.
        var usesRecycleBin = files.Count == 0
                             || (recycleBin.Accepts(files.MaxBy(file => file.Length)!.FullName)
                                 && recycleBin.Accepts(files.MaxBy(file => file.FullName.Length)!.FullName));
        var preview = new RecreationPreview(folder, files.Count, files.Count(file => !byName.ContainsKey(file.Name)),
                                            changed, usesRecycleBin);

        return (preview, rows, files);

        static RecreationPreview Empty(string folder, RecreationError error) {
            return new RecreationPreview(folder, 0, 0, 0, UsesRecycleBin: true) { Error = error };
        }
    }

    // Writes every temporary file and checks every file to delete: nothing is deleted before all of it works.
    private async Task<RecreationResult?> PrepareAsync(string folder, List<DocumentFile> rows, List<FileInfo> files,
                                                       CancellationToken cancellationToken) {
        // Temporary files of an earlier run must stay when this one fails: they are its mark.
        var wasUnfinished = IsUnfinished(folder, rows.Select(row => row.Id));
        var written = new List<string>();
        var isPrepared = false;

        try {
            foreach (var row in rows) {
                if (cancellationToken.IsCancellationRequested) {
                    return Failed(RecreationError.Outdated);
                }

                var temporary = Path.Combine(folder, TemporaryName(row.Id));
                written.Add(temporary);

                try {
                    var copy = await documents.FindCopyAsync(row.Id, CancellationToken.None)
                               ?? throw new InvalidDataException("There is no copy.");
                    await copy.WriteToAsync(temporary, CancellationToken.None);
                }
                catch (InvalidDataException ex) {
                    logger.LogNotRecreated(ex, temporary);

                    return Failed(RecreationError.CopyUnusable, row.FileName);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                    logger.LogNotRecreated(ex, temporary);

                    return Failed(RecreationError.NotWritten, row.FileName);
                }
            }

            foreach (var file in files) {
                if (cancellationToken.IsCancellationRequested) {
                    return Failed(RecreationError.Outdated);
                }

                try {
                    // Fails when another program has the file open, as Word does, even only to read.
                    using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.None);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                    logger.LogNotDeleted(ex, file.FullName);

                    return Failed(RecreationError.FileInUse, file.Name);
                }
            }

            isPrepared = true;

            return null;
        }
        finally {
            if (!isPrepared && !wasUnfinished) {
                // False for a folder that has the name of a temporary file.
                foreach (var temporary in written.Where(File.Exists)) {
                    File.Delete(temporary);
                }
            }
        }
    }
}

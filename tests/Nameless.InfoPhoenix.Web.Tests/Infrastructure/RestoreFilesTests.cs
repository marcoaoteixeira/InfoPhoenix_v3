using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nameless.InfoPhoenix.Web.Collections;
using Nameless.InfoPhoenix.Web.Data;
using Nameless.InfoPhoenix.Web.Documents;
using Nameless.InfoPhoenix.Web.Indexing;

namespace Nameless.InfoPhoenix.Web.Infrastructure;

// "POST /api/control/restore-files", which the Tray calls after it replaced the database.
public sealed class RestoreFilesTests : IAsyncDisposable {
    private const string Key = "0123456789ABCDEF";

    private static readonly DateTimeOffset Date = new(2025, 3, 4, 5, 6, 7, TimeSpan.Zero);

    private readonly InfoPhoenixWebFactory _factory = new();
    private readonly WebApplicationFactory<Program> _web;
    private readonly HttpClient _client;
    private readonly CollectionStore _collections;
    private readonly DocumentStore _documents;
    private readonly DocumentIndex _index;

    public RestoreFilesTests() {
        _web = _factory.WithWebHostBuilder(builder => builder.UseSetting("INFOPHOENIX_CONTROL_KEY", Key));
        _client = _web.CreateClient();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Key);
        _collections = _web.Services.GetRequiredService<CollectionStore>();
        _documents = _web.Services.GetRequiredService<DocumentStore>();
        _index = _web.Services.GetRequiredService<DocumentIndex>();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync() {
        _index.Dispose();
        _client.Dispose();
        await _web.DisposeAsync();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task WithoutTheKey_ThenNothingIsDone() {
        // arrange
        var (_, folder) = await AddCollectionAsync("a");
        await AddDocumentAsync("a", "um.txt", "abacaxi");
        _client.DefaultRequestHeaders.Authorization = null;

        // act
        using var response = await _client.PostAsync("/api/control/restore-files", content: null, Ct);

        // assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.False(Directory.Exists(folder));
    }

    [Fact]
    public async Task ThenOnlyTheMissingFilesAreCreatedWithTheStoredBytesAndDate() {
        // arrange
        var (_, folder) = await AddCollectionAsync("a");
        await AddDocumentAsync("a", "um.txt", "abacaxi");
        await AddDocumentAsync("a", "ata.txt", "banana");
        await AddDocumentAsync("a", "presente.txt", text: null); // no copy, but its file is there
        var damaged = await AddDocumentAsync("a", "estragado.txt", "caqui");
        await AddDocumentAsync("a", "sem-copia.txt", text: null);
        await AddDocumentAsync("a", @"..\evil.txt", "damasco");
        await AddCollectionAsync("vazia");
        var copy = (await _documents.FindCopyAsync(damaged, Ct))!;
        copy.Content = "not GZip"u8.ToArray();
        await _documents.SaveCopyAsync(copy, Ct);
        Directory.CreateDirectory(folder);
        var changed = Path.Combine(folder, "ATA.TXT");
        File.WriteAllText(changed, "changed after the backup");
        var changedAt = File.GetLastWriteTimeUtc(changed);
        File.WriteAllText(Path.Combine(folder, "presente.txt"), "figo");
        // Left by a Web that was killed in the middle of a restore.
        var id = (await _documents.ListAsync((await _collections.ListAsync(Ct))[0].Id, Ct))
                 .Single(row => row.FileName == "um.txt").Id;
        File.WriteAllText(Path.Combine(folder, $"~$InfoPhoenix-restore-{id}.tmp"), "half");

        // act
        var first = await RestoreAsync();
        var second = await RestoreAsync();

        // assert
        Assert.Equal(("", "a"), first);
        Assert.Equal(first, second);
        Assert.Equal("abacaxi", File.ReadAllText(Path.Combine(folder, "um.txt")));
        Assert.Equal(Date.UtcDateTime, File.GetLastWriteTimeUtc(Path.Combine(folder, "um.txt")));
        Assert.Equal("changed after the backup", File.ReadAllText(changed));
        Assert.Equal(changedAt, File.GetLastWriteTimeUtc(changed));
        Assert.Equal(["ATA.TXT", "presente.txt", "um.txt"],
                     Directory.GetFileSystemEntries(folder).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.False(File.Exists(Path.Combine(folder, @"..\evil.txt")));
    }

    [Fact]
    public async Task WhenTheFolderIsMissing_ThenItIsCreatedOnlyWithSomethingToWrite() {
        // arrange
        var (_, folder) = await AddCollectionAsync("a", Path.Combine("deep", "a"));
        await AddDocumentAsync("a", "um.txt", "abacaxi");
        var (_, empty) = await AddCollectionAsync("b");
        await AddDocumentAsync("b", "um.txt", text: null);

        // act
        var result = await RestoreAsync();

        // assert
        Assert.Equal(("", "b"), result);
        Assert.Equal("abacaxi", File.ReadAllText(Path.Combine(folder, "um.txt")));
        Assert.False(Directory.Exists(empty));
    }

    [Fact]
    public async Task WhenAFolderCannotBeUsed_ThenTheOtherCollectionsGoOn() {
        // arrange
        Assert.False(Directory.Exists(@"Q:\"), "This test needs a drive that does not exist.");
        var file = Path.Combine(_factory.DataDirectory, "a-file");
        File.WriteAllText(file, "");
        await AddCollectionAsync("sem unidade", @"Q:\InfoPhoenix.Tests");
        await AddCollectionAsync("arquivo", file);
        await AddCollectionAsync("relativa", "relative-folder");
        // Its first file cannot take its name: a folder has it.
        var (_, blocked) = await AddCollectionAsync("bloqueada");
        Directory.CreateDirectory(Path.Combine(blocked, "a.txt"));
        var (_, good) = await AddCollectionAsync("boa");

        foreach (var name in new[] { "sem unidade", "arquivo", "relativa", "bloqueada", "boa" }) {
            await AddDocumentAsync(name, "a.txt", "abacaxi");
            await AddDocumentAsync(name, "b.txt", "banana");
        }

        // After the file that fails: it is reported all the same.
        await AddDocumentAsync("bloqueada", "c.txt", text: null);

        // act
        var result = await RestoreAsync();

        // assert
        Assert.Equal(("sem unidade, arquivo, relativa, bloqueada", "bloqueada"), result);
        Assert.Equal(["a.txt", "b.txt"], Directory.GetFiles(good).Select(Path.GetFileName).Order());
        Assert.Empty(Directory.GetFiles(blocked));
        Assert.False(Directory.Exists("relative-folder"));
        Assert.Equal(5, (await _collections.ListAsync(Ct)).Count);

        foreach (var collection in await _collections.ListAsync(Ct)) {
            Assert.Equal(collection.Name == "bloqueada" ? 3 : 2, (await _documents.ListAsync(collection.Id, Ct)).Count);
        }
    }

    [Fact]
    public async Task WhenACollectionFails_ThenADocumentWithItsFileThereIsNotListedAsWithoutACopy() {
        // arrange
        var (_, folder) = await AddCollectionAsync("a");
        Directory.CreateDirectory(Path.Combine(folder, "um.txt")); // a folder has the name of the file
        File.WriteAllText(Path.Combine(folder, "presente.txt"), "figo");
        await AddDocumentAsync("a", "um.txt", "abacaxi");
        await AddDocumentAsync("a", "presente.txt", text: null);

        // act
        var result = await RestoreAsync();

        // assert
        Assert.Equal(("a", ""), result);
    }

    [Fact]
    public async Task WhenTheOnlyProblemIsADamagedCopy_ThenTheCollectionIsListedAsWithoutACopy() {
        // arrange
        var (_, folder) = await AddCollectionAsync("a");
        var document = await AddDocumentAsync("a", "um.txt", "abacaxi");
        var copy = (await _documents.FindCopyAsync(document, Ct))!;
        copy.Content = "not GZip"u8.ToArray();
        await _documents.SaveCopyAsync(copy, Ct);

        // act
        var result = await RestoreAsync();

        // assert
        Assert.Equal(("", "a"), result);
        Assert.Empty(Directory.GetFiles(folder));
    }

    // As an antivirus or a sync program does for a moment: the file can then be neither renamed nor deleted.
    [Fact]
    public async Task WhenATemporaryFileIsHeld_ThenItsCollectionFailsAndTheRestoreGoesOn() {
        // arrange
        var (id, folder) = await AddCollectionAsync("a");
        var document = await AddDocumentAsync("a", "um.txt", "abacaxi");
        var (_, good) = await AddCollectionAsync("b");
        await AddDocumentAsync("b", "um.txt", "banana");
        Directory.CreateDirectory(folder);
        var temporary = Path.Combine(folder, $"~$InfoPhoenix-restore-{document}.tmp");
        File.WriteAllText(temporary, "half");
        var indexing = _web.Services.GetRequiredService<IndexingService>();
        (string, string) result;

        // act
        using (new FileStream(temporary, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) {
            result = await RestoreAsync();
        }

        indexing.Start(id);

        while (!indexing.Results.ContainsKey(id)) {
            await Task.Delay(20, Ct);
        }

        // assert: what is left does not stop "Indexar"
        Assert.Equal(("a", ""), result);
        Assert.Equal("banana", File.ReadAllText(Path.Combine(good, "um.txt")));
        Assert.True(File.Exists(temporary));
        Assert.Null(indexing.Results[id].Error);
    }

    // What the message says for a folder that this computer cannot have, such as one on a drive that is not there.
    [Fact]
    public async Task WhenTheFolderCannotBeUsedAgain_ThenAnEmptyOneAndRecriarDocumentosBringEverythingBack() {
        // arrange
        Assert.False(Directory.Exists(@"Q:\"), "This test needs a drive that does not exist.");
        var (id, _) = await AddCollectionAsync("a", @"Q:\InfoPhoenix.Tests");
        var documents = new[] { await AddDocumentAsync("a", "um.txt", "abacaxi"), await AddDocumentAsync("a", "dois.txt", "banana") };
        var restored = await RestoreAsync();
        var folder = Directory.CreateDirectory(Path.Combine(_factory.DataDirectory, "new")).FullName;
        var indexing = _web.Services.GetRequiredService<IndexingService>();

        // act: as the dialog of the collection and the page do
        Assert.True((await _web.Services.GetRequiredService<CollectionService>().UpdateAsync(id, "a", folder, Ct)).Succeeded);
        var preview = await _web.Services.GetRequiredService<DocumentRecreation>().PreviewAsync(id, Ct);
        Assert.True(indexing.Recreate(id, preview));
        var recreated = (await WaitForAsync(indexing, id)).Recreation;
        indexing.Start(id);
        var indexed = await WaitForAsync(indexing, id);

        // assert
        Assert.Equal(("a", ""), restored);
        Assert.Equal(0, preview.ToDelete);
        Assert.Equal(new RecreationResult(2), recreated);
        Assert.Null(indexed.Error);
        Assert.Equal(documents.Order(), (await _documents.ListAsync(id, Ct)).Select(row => row.Id).Order());
        Assert.Equal("abacaxi", File.ReadAllText(Path.Combine(folder, "um.txt")));
    }

    [Fact]
    public async Task ThenTheSearchIsEmptyUntilTheCollectionsAreIndexedAgain() {
        // arrange
        var (id, folder) = await AddCollectionAsync("a");
        var document = await AddDocumentAsync("a", "um.txt", "abacaxi");
        _index.Save(document, id, "um.txt", "abacaxi");
        _index.Commit();
        await _collections.SetLastIndexedAtAsync(id, Date, Ct);

        // act
        await RestoreAsync();
        var found = _index.Search("abacaxi", 10);
        var lastIndexedAt = (await _collections.GetAsync(id, Ct))!.LastIndexedAt;
        _index.Dispose();

        using var reopened = new DocumentIndex(_web.Services.GetRequiredService<AppPaths>());
        var onDisk = reopened.Search("abacaxi", 10);

        // assert
        Assert.Null(found);
        Assert.Null(onDisk);
        Assert.Null(lastIndexedAt);
        Assert.True(File.Exists(Path.Combine(folder, "um.txt")));
    }

    [Fact]
    public async Task ThenIndexingGivesNewEntriesWithTheSameIds() {
        // arrange
        var (id, _) = await AddCollectionAsync("a");
        var document = await AddDocumentAsync("a", "um.txt", "abacaxi");
        await RestoreAsync();
        var indexing = _web.Services.GetRequiredService<IndexingService>();

        // act
        indexing.Start(id);

        while (!indexing.Results.ContainsKey(id)) {
            await Task.Delay(20, Ct);
        }

        // assert
        Assert.Equal(document, Assert.Single(_index.Search("abacaxi", 10)!).DocumentId);
        Assert.Equal(document, Assert.Single(await _documents.ListAsync(id, Ct)).Id);
    }

    [Fact]
    public async Task WhenTheDatabaseIsFromANewerVersion_ThenConflictAndNothingChanges() {
        // arrange
        var (id, folder) = await AddCollectionAsync("a");
        var document = await AddDocumentAsync("a", "um.txt", "abacaxi");
        _index.Save(document, id, "um.txt", "abacaxi");
        _index.Commit();
        await _collections.SetLastIndexedAtAsync(id, Date, Ct);
        var factory = _web.Services.GetRequiredService<IDbContextFactory<InfoPhoenixDbContext>>();

        await using (var db = await factory.CreateDbContextAsync(Ct)) {
            await db.Database.ExecuteSqlRawAsync("INSERT INTO __EFMigrationsHistory VALUES ('99990101000000_Later', '99')", Ct);
        }

        // act
        using var response = await _client.PostAsync("/api/control/restore-files", content: null, Ct);

        // assert
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.False(Directory.Exists(folder));
        Assert.Single(_index.Search("abacaxi", 10)!);
        Assert.Equal(Date, (await _collections.GetAsync(id, Ct))!.LastIndexedAt);
    }

    private static async Task<IndexingResult> WaitForAsync(IndexingService indexing, Guid id) {
        IndexingResult? result;

        while (!indexing.Results.TryGetValue(id, out result) || indexing.Current is not null) {
            await Task.Delay(20, Ct);
        }

        return result;
    }

    private async Task<(string NotRecreated, string WithoutCopy)> RestoreAsync() {
        using var response = await _client.PostAsync("/api/control/restore-files", content: null, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<Dictionary<string, string[]>>(Ct);

        return (string.Join(", ", body!["notRecreated"]), string.Join(", ", body["withoutCopy"]));
    }

    // The folder is inside the temporary folder of the test, or does not exist.
    private async Task<(Guid Id, string Folder)> AddCollectionAsync(string name, string? path = null) {
        var folder = path == "relative-folder" ? path : Path.Combine(_factory.DataDirectory, path ?? name);
        var collection = new Collection {
            Id = Guid.NewGuid(),
            Name = name,
            DirectoryPath = folder,
            Position = (await _collections.ListAsync(Ct)).Count
        };
        await _collections.AddAsync(collection, Ct);

        return (collection.Id, folder);
    }

    // With a copy of the text, or without a copy.
    private async Task<Guid> AddDocumentAsync(string collection, string fileName, string? text) {
        var collectionId = (await _collections.ListAsync(Ct)).Single(item => item.Name == collection).Id;
        var document = new DocumentFile { Id = Guid.NewGuid(), CollectionId = collectionId, FileName = fileName, FileModifiedAt = Date };
        await _documents.AddAsync([document], Ct);

        if (text is not null) {
            using var content = new MemoryStream();

            using (var compressed = new GZipStream(content, CompressionMode.Compress, leaveOpen: true)) {
                compressed.Write(System.Text.Encoding.UTF8.GetBytes(text));
            }

            await _documents.SaveCopyAsync(
                new RawDocumentFile { DocumentId = document.Id, FileModifiedAt = Date, Content = content.ToArray() }, Ct);
        }

        return document.Id;
    }
}

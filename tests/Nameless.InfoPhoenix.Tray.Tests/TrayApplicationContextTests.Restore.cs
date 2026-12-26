using System.Globalization;
using Microsoft.Data.Sqlite;
using Nameless.InfoPhoenix.Tray.Web;

namespace Nameless.InfoPhoenix.Tray;

// "Restaurar banco de dados", with a fake Web that leaves the database alone and a stub that answers for it.
public sealed partial class TrayApplicationContextTests {
    private const string SucceededText =
        "Restauração concluída. As coleções e os documentos são os do backup.\n\nIndexe as coleções de novo: até lá, " +
        "a pesquisa não encontra os documentos.";

    private const string NotRecreatedText =
        "\n\nNão foi possível criar todos os documentos na pasta destas coleções:\n{0}\n\nAntes de indexar cada uma " +
        "delas, corrija a pasta e restaure este backup outra vez: só os arquivos que faltam serão criados. Se essa " +
        "pasta não puder mais ser usada neste computador, mude a pasta da coleção para uma pasta vazia e clique em " +
        "\"Recriar documentos\" (isso não vale para as coleções que também estão na lista de documentos sem cópia). " +
        "Indexar antes remove do banco de dados os documentos que faltam na pasta.";

    private const string WithoutCopyText =
        "\n\nEstas coleções têm documentos que faltam na pasta e não têm cópia no backup:\n{0}\n\nSe você ainda tiver " +
        "esses arquivos, coloque-os na pasta logo antes de clicar em \"Indexar\".";

    private const string NotUsableText =
        "O arquivo escolhido não é um banco de dados do InfoPhoenix ou está danificado. Nada foi alterado.";

    private const string NotCopiedText =
        "Não foi possível copiar o backup escolhido. Nada foi alterado.\n\nVerifique se há espaço livre e se você tem " +
        "acesso ao arquivo. Os detalhes estão em \"Ver logs da aplicação\", \"Tray\".";

    private const string NotSavedText =
        "O backup não foi restaurado, porque não foi possível salvar antes uma cópia dos dados atuais na pasta " +
        "\"backups\". Nada foi alterado.\n\nVerifique se há espaço livre. Os detalhes estão em \"Ver logs da " +
        "aplicação\", \"Tray\".";

    private const string NewerVersionText =
        "Este backup foi feito por uma versão mais nova do InfoPhoenix. Atualize o InfoPhoenix e tente de novo." +
        "\n\nO InfoPhoenix voltou ao estado de antes da restauração.";

    private const string RestoreFailedText =
        "Não foi possível restaurar o backup: o InfoPhoenix não funcionou com ele.\n\nO InfoPhoenix voltou ao estado " +
        "de antes da restauração. Os detalhes estão em \"Ver logs da aplicação\".";

    private const string UndoneText =
        "A última restauração foi interrompida e desfeita: o InfoPhoenix voltou ao estado de antes dela. Os documentos " +
        "que ela já tinha criado nas pastas continuam lá.\n\nPara restaurar, use \"Restaurar banco de dados\" outra " +
        "vez. Se a pesquisa não encontrar documentos, indexe as coleções de novo.";

    private const string UndoFailedText =
        "A restauração falhou, e ainda não foi possível voltar aos dados de antes dela. O InfoPhoenix tentará de novo " +
        "quando você clicar em \"Abrir InfoPhoenix\".\n\nOs detalhes estão em \"Ver logs da aplicação\", \"Tray\".";

    private const string NothingMissing = """{"notRecreated":[],"withoutCopy":[]}""";

    private readonly HttpStub _stub = new();

    // Outside the backups folder, so that the only file there is the one that the restore saves.
    private string ChosenBackup => Path.Combine(_directory, "chosen", "old.bkp");

    private string Previous => _paths.DatabasePath + ".previous";

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Restore_WhenItSucceeds_ThenTheDatabaseIsTheChosenOneAndTheWebRuns(bool wasRunning) {
        // arrange
        using var fake = CreateRestoreWeb();
        using var context = CreateContext(fake.ExecutablePath);
        var webProcess = wasRunning ? StartWeb(context) : (WebProcess)Field("_webProcess").GetValue(context)!;
        var requests = Answer("200 OK", NothingMissing);
        var bytes = File.ReadAllBytes(ChosenBackup);
        var question = "";
        _desktop.ConfirmResult = text => {
            question = text;

            return true;
        };

        // act
        Restore(context);

        // assert
        Assert.Equal([("Escolha o backup para restaurar", "Backup do InfoPhoenix (*.bkp)|*.bkp", _paths.BackupsDirectory)],
                     _desktop.FileRequests);
        Assert.Equal($"Restaurar este backup?\n\n{ChosenBackup}\n\nAs coleções e os documentos atuais do InfoPhoenix " +
                     "serão substituídos pelos do backup. Antes disso, uma cópia dos dados atuais será salva na pasta " +
                     "\"backups\".\n\nOs documentos que faltarem nas pastas das coleções serão criados. Arquivos que " +
                     "já existem não mudam.", question);
        Assert.Equal([(SucceededText + (wasRunning ? PagesReopenText : ""), MessageBoxIcon.Information)], _desktop.Messages);
        Assert.Equal("backup", Marker(_paths.DatabasePath));
        Assert.Equal("previous", Marker(Assert.Single(Directory.GetFiles(_paths.BackupsDirectory, "*.bkp"))));
        Assert.Equal(bytes, File.ReadAllBytes(ChosenBackup));
        AssertNoLeftovers();
        Assert.True(webProcess.IsRunning);
        Assert.Contains(requests, line => line.StartsWith("POST /api/control/restore-files", StringComparison.Ordinal));
        PumpUntil(() => _desktop.Opened.Count == 1);
        Assert.Equal([("Restaurando o banco de dados. Isto pode levar alguns minutos. Uma mensagem avisará quando terminar.",
                       ToolTipIcon.Info)], _desktop.Balloons);
        AssertIdle(context);
    }

    [Fact]
    public void Restore_OnANewComputer_ThenThereIsNothingToSave() {
        // arrange
        using var fake = CreateRestoreWeb();
        File.Delete(_paths.DatabasePath);
        using var context = CreateContext(fake.ExecutablePath);
        Answer("200 OK", NothingMissing);
        _desktop.ConfirmResult = _ => true;

        // act
        Restore(context);

        // assert
        Assert.Equal([(SucceededText, MessageBoxIcon.Information)], _desktop.Messages);
        Assert.Equal("backup", Marker(_paths.DatabasePath));
        Assert.Empty(Directory.GetFiles(_paths.BackupsDirectory));
        AssertNoLeftovers();
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(10, 0)]
    [InlineData(11, 1)]
    public void Restore_WhenDocumentsCouldNotBeCreated_ThenTheCollectionsAreListed(int count, int more) {
        // arrange
        using var fake = CreateRestoreWeb();
        using var context = CreateContext(fake.ExecutablePath);
        var names = Enumerable.Range(1, count).Select(index => $"c{index}").ToArray();
        Answer("200 OK", $$"""{"notRecreated":["{{string.Join("\",\"", names)}}"],"withoutCopy":[]}""");
        _desktop.ConfirmResult = _ => true;

        // act
        Restore(context);

        // assert
        var list = string.Join('\n', names.Take(10).Select(name => "• " + name)) + (more > 0 ? $"\ne mais {more}" : "");
        Assert.Equal([(SucceededText + string.Format(CultureInfo.InvariantCulture, NotRecreatedText, list),
                       MessageBoxIcon.Warning)], _desktop.Messages);
        Assert.Contains($"\"c{count}\"", ReadTrayLog(), StringComparison.Ordinal);
    }

    // Nothing else is added for a collection that is in both lists: what the two parts say works for it too.
    [Theory]
    [InlineData("Atas")]
    [InlineData("Contratos")]
    public void Restore_WhenDocumentsHaveNoCopy_ThenTheyAreListedApart(string withoutCopy) {
        // arrange
        using var fake = CreateRestoreWeb();
        using var context = CreateContext(fake.ExecutablePath);
        Answer("200 OK", $$"""{"notRecreated":["Contratos"],"withoutCopy":["{{withoutCopy}}"]}""");
        _desktop.ConfirmResult = _ => true;

        // act
        Restore(context);

        // assert
        Assert.Equal(SucceededText + string.Format(CultureInfo.InvariantCulture, NotRecreatedText, "• Contratos") +
                     string.Format(CultureInfo.InvariantCulture, WithoutCopyText, "• " + withoutCopy),
                     Assert.Single(_desktop.Messages).Text);
    }

    [Theory]
    [InlineData("409 Conflict", NewerVersionText, true)]
    [InlineData("409 Conflict", NewerVersionText, false)]
    [InlineData("400 Bad Request", RestoreFailedText, false)] // an older Web
    [InlineData("500 Internal Server Error", RestoreFailedText, true)]
    [InlineData("500 Internal Server Error", RestoreFailedText, false)]
    public void Restore_WhenTheWebDoesNotAcceptTheDatabase_ThenThePreviousOneIsBack(string status, string text,
                                                                                   bool wasRunning) {
        // arrange
        using var fake = CreateRestoreWeb();
        using var context = CreateContext(fake.ExecutablePath);
        var webProcess = wasRunning ? StartWeb(context) : (WebProcess)Field("_webProcess").GetValue(context)!;
        Answer(status, "{}");
        _desktop.ConfirmResult = _ => true;

        // act
        Restore(context);

        // assert
        AssertPreviousIsBack(webProcess, wasRunning, text);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Restore_WhenTheWebDoesNotStartWithTheDatabase_ThenThePreviousOneIsBack(bool wasRunning) {
        // arrange: the fake ends at once while the restore is unfinished
        using var fake = CreateRestoreWeb($"if exist \"{Previous}\" exit 1");
        using var context = CreateContext(fake.ExecutablePath);
        var webProcess = wasRunning ? StartWeb(context) : (WebProcess)Field("_webProcess").GetValue(context)!;
        Answer("200 OK", NothingMissing);
        _desktop.ConfirmResult = _ => true;

        // act
        Restore(context);

        // assert
        AssertPreviousIsBack(webProcess, wasRunning, RestoreFailedText);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Restore_WhenADialogIsCancelled_ThenNothingChanges(bool fileWasChosen) {
        // arrange
        using var fake = CreateRestoreWeb();
        using var context = CreateContext(fake.ExecutablePath);
        var webProcess = StartWeb(context);
        var process = ProcessOf(webProcess);
        var questions = 0;
        _desktop.ChooseFileResult = () => fileWasChosen ? ChosenBackup : null;
        _desktop.ConfirmResult = _ => {
            questions++;

            return false;
        };

        // act
        Click(context, "Restaurar banco de dados");

        // assert
        Assert.Equal(fileWasChosen ? 1 : 0, questions);
        Assert.Same(process, ProcessOf(webProcess));
        Assert.Empty(_desktop.Messages);
        Assert.Empty(_desktop.Opened);
        Assert.Empty(_desktop.Balloons);
        Assert.Empty(Directory.GetFiles(_paths.BackupsDirectory));
        Assert.Equal("previous", Marker(_paths.DatabasePath));
        AssertNoLeftovers();
        AssertIdle(context);
    }

    [Theory]
    [InlineData("text", NotUsableText)]
    [InlineData("missing", NotCopiedText)]
    [InlineData("locked", NotCopiedText)]
    public void Restore_WhenTheChosenFileCannotBeUsed_ThenTheWebIsNotTouched(string problem, string text) {
        // arrange
        using var fake = CreateRestoreWeb();
        using var context = CreateContext(fake.ExecutablePath);
        var webProcess = StartWeb(context);
        var process = ProcessOf(webProcess);
        _desktop.ConfirmResult = _ => true;
        FileStream? locked = null;

        if (problem == "text") {
            File.WriteAllText(ChosenBackup, "not a database");
        }
        else if (problem == "missing") {
            File.Delete(ChosenBackup);
        }
        else {
            locked = new FileStream(ChosenBackup, FileMode.Open, FileAccess.Read, FileShare.None);
        }

        // act
        Restore(context);
        locked?.Dispose();

        // assert
        Assert.Equal([(text, MessageBoxIcon.Error)], _desktop.Messages);
        Assert.Same(process, ProcessOf(webProcess));
        Assert.Empty(_desktop.Opened);
        Assert.Empty(Directory.GetFiles(_paths.BackupsDirectory));
        Assert.Equal("previous", Marker(_paths.DatabasePath));
        AssertNoLeftovers();
        AssertIdle(context);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Restore_WhenTheCurrentDatabaseCannotBeSaved_ThenNothingIsReplaced(bool wasRunning) {
        // arrange
        using var fake = CreateRestoreWeb();
        using var context = CreateContext(fake.ExecutablePath);
        var webProcess = wasRunning ? StartWeb(context) : (WebProcess)Field("_webProcess").GetValue(context)!;
        Answer("200 OK", NothingMissing);
        _desktop.ConfirmResult = _ => {
            // Only now: before it, the dialog could not be prepared.
            Directory.Delete(_paths.BackupsDirectory);
            File.WriteAllText(_paths.BackupsDirectory, "");

            return true;
        };

        // act
        Restore(context);

        // assert
        Assert.Equal([(NotSavedText + (wasRunning ? PagesReopenText : ""), MessageBoxIcon.Error)], _desktop.Messages);
        Assert.Equal("previous", Marker(_paths.DatabasePath));
        Assert.Equal(wasRunning, webProcess.IsRunning);
        AssertNoLeftovers();
        AssertIdle(context);
    }

    // A Tray killed in the middle of a restore leaves the new database, and the previous one beside it.
    [Theory]
    [InlineData("Abrir InfoPhoenix")]
    [InlineData("Fazer backup do banco de dados")]
    [InlineData("Restaurar banco de dados")]
    public void WhenARestoreWasNotFinished_ThenItIsUndoneBeforeAnythingElse(string item) {
        // arrange: the fake records what is there when it starts
        using var fake = CreateRestoreWeb($"if exist \"{Previous}\" echo x>\"%~dp0unfinished\"");
        File.Move(_paths.DatabasePath, Previous);
        CreateMarkedDatabase(_paths.DatabasePath, "new");
        using var context = CreateContext(fake.ExecutablePath);
        var opened = new List<string>();
        _desktop.ChooseFolderResult = folder => {
            opened.Add(Marker(_paths.DatabasePath));

            return folder;
        };
        _desktop.ChooseFileResult = () => {
            opened.Add(Marker(_paths.DatabasePath));

            return null;
        };

        // act
        Click(context, item);
        PumpUntil(() => NotifyIconOf(context).ContextMenuStrip!.Enabled &&
                        (item != "Abrir InfoPhoenix" || _desktop.Opened.Count == 1));

        // assert
        Assert.Equal((UndoneText, MessageBoxIcon.Information), _desktop.Messages[0]);
        Assert.Single(_desktop.Messages, message => message.Text == UndoneText);
        Assert.Equal("previous", Marker(_paths.DatabasePath));
        Assert.All(opened, marker => Assert.Equal("previous", marker));
        Assert.False(File.Exists(Path.Combine(fake.Folder, "unfinished")));
        AssertNoLeftovers();
    }

    [Fact]
    public void Open_WhenACopyThatWasLeftCannotBeDeleted_ThenTheWebOpensAllTheSame() {
        // arrange
        using var fake = CreateRestoreWeb();
        using var context = CreateContext(fake.ExecutablePath);
        var copy = _paths.DatabasePath + ".restore";
        File.WriteAllText(copy, "half a copy");

        using (new FileStream(copy, FileMode.Open, FileAccess.Read, FileShare.Read)) {
            // act
            Click(context, "Abrir InfoPhoenix");
            PumpUntil(() => _desktop.Opened.Count == 1 || _desktop.Messages.Count > 0);
        }

        // assert
        Assert.Empty(_desktop.Messages);
        Assert.Single(_desktop.Opened);
        Assert.Contains("[WRN] Could not delete the prepared copy", ReadTrayLog(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Abrir InfoPhoenix")]
    [InlineData("Fazer backup do banco de dados")]
    [InlineData("Restaurar banco de dados")]
    public void WhenAnUnfinishedRestoreCannotBeUndone_ThenNothingElseIsDone(string item) {
        // arrange
        using var fake = CreateRestoreWeb();
        File.Move(_paths.DatabasePath, Previous);
        CreateMarkedDatabase(_paths.DatabasePath, "new");
        var bytes = File.ReadAllBytes(Previous);
        using var context = CreateContext(fake.ExecutablePath);

        using (new FileStream(Previous, FileMode.Open, FileAccess.Read, FileShare.Read)) {
            // act
            Click(context, item);
        }

        // assert
        Assert.Equal([(UndoFailedText, MessageBoxIcon.Error)], _desktop.Messages);
        Assert.Equal(0, fake.Starts);
        Assert.Empty(_desktop.FolderRequests);
        Assert.Empty(_desktop.FileRequests);
        Assert.Empty(_desktop.Opened);
        Assert.False(Directory.Exists(_paths.BackupsDirectory));
        Assert.Equal(bytes, File.ReadAllBytes(Previous));
        AssertIdle(context);
    }

    [Fact]
    public void Restore_WhenItFailsAndCannotBeUndone_ThenTheWebStaysStopped() {
        // arrange
        using var fake = CreateRestoreWeb();
        using var context = CreateContext(fake.ExecutablePath);
        var webProcess = StartWeb(context);
        FileStream? held = null;
        _ = Task.Run(() => _stub.ServeAsync(line => {
            if (line.Contains("restore-files", StringComparison.Ordinal)) {
                held = new FileStream(Previous, FileMode.Open, FileAccess.Read, FileShare.Read);
            }

            return Task.FromResult(("500 Internal Server Error", "{}"));
        }), TestContext.Current.CancellationToken);
        _desktop.ConfirmResult = _ => true;

        // act
        Restore(context);
        held!.Dispose();

        // assert
        Assert.Equal([(UndoFailedText, MessageBoxIcon.Error)], _desktop.Messages);
        Assert.False(webProcess.IsRunning);
        Assert.Empty(_desktop.Opened);
        Assert.Equal("previous", Marker(Previous));
    }

    [Fact]
    public void Restore_WhenNeitherTheSaveNorTheDeletionOfTheCopyWorks_ThenTheWebStillRunsAgain() {
        // arrange
        using var fake = CreateRestoreWeb();
        using var context = CreateContext(fake.ExecutablePath);
        var webProcess = StartWeb(context);
        FileStream? held = null;
        _ = Task.Run(() => _stub.ServeAsync(_ => {
            // The stop of the Web: the copy is prepared, and the save comes next.
            held ??= new FileStream(_paths.DatabasePath + ".restore", FileMode.Open, FileAccess.Read, FileShare.Read);

            return Task.FromResult(("500 Internal Server Error", "{}"));
        }), TestContext.Current.CancellationToken);
        _desktop.ConfirmResult = _ => {
            Directory.Delete(_paths.BackupsDirectory);
            File.WriteAllText(_paths.BackupsDirectory, "");

            return true;
        };
        _desktop.OnShowMessage = () => held!.Dispose();

        // act
        Restore(context);

        // assert
        Assert.Equal([(NotSavedText + PagesReopenText, MessageBoxIcon.Error)], _desktop.Messages);
        Assert.True(webProcess.IsRunning);
        PumpUntil(() => _desktop.Opened.Count == 1);
        Assert.Equal("previous", Marker(_paths.DatabasePath));
    }

    // The Web already cleared the search index of the database that comes back.
    [Fact]
    public void Restore_WhenItCannotBeCompleted_ThenTheMessageAlsoSaysToIndexAgain() {
        // arrange
        using var fake = CreateRestoreWeb();
        using var context = CreateContext(fake.ExecutablePath);
        FileStream? held = null;
        _ = Task.Run(() => _stub.ServeAsync(line => {
            if (line.Contains("restore-files", StringComparison.Ordinal)) {
                held = new FileStream(Previous, FileMode.Open, FileAccess.Read, FileShare.Read);

                return Task.FromResult(("200 OK", NothingMissing));
            }

            // The stop of the Web, between the failure and the undo.
            held?.Dispose();

            return Task.FromResult(("500 Internal Server Error", "{}"));
        }), TestContext.Current.CancellationToken);
        _desktop.ConfirmResult = _ => true;

        // act
        Restore(context);

        // assert
        Assert.Equal([(RestoreFailedText + "\n\nSe a pesquisa não encontrar documentos, indexe as coleções de novo.",
                       MessageBoxIcon.Error)], _desktop.Messages);
        Assert.Equal("previous", Marker(_paths.DatabasePath));
        AssertNoLeftovers();
    }

    [Fact]
    public void Restore_WhileItRuns_ThenNothingElseCanBeDone() {
        // arrange
        using var fake = CreateRestoreWeb();
        using var context = CreateContext(fake.ExecutablePath);
        var webProcess = (WebProcess)Field("_webProcess").GetValue(context)!;
        var exited = false;
        context.ThreadExit += (_, _) => exited = true;
        var asked = new TaskCompletionSource();
        var answer = new TaskCompletionSource<(string, string)>();
        _ = Task.Run(() => _stub.ServeAsync(line => {
            if (!line.Contains("restore-files", StringComparison.Ordinal)) {
                return Task.FromResult(("500 Internal Server Error", "{}"));
            }

            asked.TrySetResult();

            return answer.Task;
        }), TestContext.Current.CancellationToken);
        var enabled = new List<bool>();

        void TryEverything() {
            enabled.Add(NotifyIconOf(context).ContextMenuStrip!.Enabled);
            Click(context, "Abrir InfoPhoenix");
            Click(context, "Fazer backup do banco de dados");
            Click(context, "Restaurar banco de dados");
            Click(context, "Fechar");
            DoubleClick(context);
        }

        _desktop.ChooseFileResult = () => {
            TryEverything();

            return ChosenBackup;
        };
        _desktop.ConfirmResult = _ => {
            TryEverything();

            return true;
        };
        _desktop.OnShowMessage = TryEverything;

        // act: the longest step is the call to the Web
        Click(context, "Restaurar banco de dados");
        PumpUntil(() => asked.Task.IsCompleted);
        var textWhileRestoring = NotifyIconOf(context).Text;
        TryEverything();
        var process = ProcessOf(webProcess);
        _desktop.ChooseFileResult = () => null;
        answer.SetResult(("200 OK", NothingMissing));
        PumpUntil(() => _desktop.Opened.Count == 1);

        // assert
        Assert.Equal([false, false, false, false], enabled);
        Assert.Equal("InfoPhoenix – restaurando backup", textWhileRestoring);
        Assert.Single(_desktop.FileRequests);
        Assert.Empty(_desktop.FolderRequests);
        Assert.Same(process, ProcessOf(webProcess));
        Assert.Equal(1, fake.Starts);
        Assert.False(exited);
        AssertIdle(context);
    }

    [Fact]
    public void Open_WhileTheMessageOfAnUndoIsOpen_ThenNothingElseCanBeDone() {
        // arrange
        using var fake = CreateRestoreWeb();
        File.Move(_paths.DatabasePath, Previous);
        CreateMarkedDatabase(_paths.DatabasePath, "new");
        using var context = CreateContext(fake.ExecutablePath);
        _desktop.OnShowMessage = () => Click(context, "Restaurar banco de dados");

        // act
        Click(context, "Abrir InfoPhoenix");

        // assert
        Assert.Equal(UndoneText, Assert.Single(_desktop.Messages).Text);
        Assert.Empty(_desktop.FileRequests);
        PumpUntil(() => _desktop.Opened.Count == 1);
        AssertIdle(context);
    }

    // The previous database, a file to restore, and a Web that reports the address of the stub.
    private FakeWeb CreateRestoreWeb(params string[] atStart) {
        Directory.CreateDirectory(Path.GetDirectoryName(ChosenBackup)!);
        CreateMarkedDatabase(_paths.DatabasePath, "previous");
        CreateMarkedDatabase(ChosenBackup, "backup");
        _desktop.ChooseFileResult = () => ChosenBackup;

        return new FakeWeb([.. atStart, $"echo INFOPHOENIX_URL={_stub.Url}", FakeWeb.Wait]);
    }

    // Answers "restore-files"; returns the request lines. The stop is refused, so the Tray kills the fake at once.
    private List<string> Answer(string status, string body) {
        var requests = new List<string>();
        _ = Task.Run(() => _stub.ServeAsync(line => {
            requests.Add(line);

            return Task.FromResult(line.Contains("restore-files", StringComparison.Ordinal)
                                       ? (status, body)
                                       : ("500 Internal Server Error", "{}"));
        }));

        return requests;
    }

    private static void Restore(TrayApplicationContext context) {
        Click(context, "Restaurar banco de dados");
        PumpUntil(() => NotifyIconOf(context).ContextMenuStrip!.Enabled);
    }

    private void AssertPreviousIsBack(WebProcess webProcess, bool wasRunning, string text) {
        Assert.Equal([(text + (wasRunning ? PagesReopenText : ""), MessageBoxIcon.Error)], _desktop.Messages);
        Assert.Equal("previous", Marker(_paths.DatabasePath));
        Assert.Equal(wasRunning, webProcess.IsRunning);
        AssertNoLeftovers();
        Assert.Contains("[ERR] Could not restore the database from", ReadTrayLog(), StringComparison.Ordinal);

        if (wasRunning) {
            PumpUntil(() => _desktop.Opened.Count == 1);
        }
        else {
            Assert.Empty(_desktop.Opened);
        }
    }

    private void AssertNoLeftovers() {
        Assert.False(File.Exists(Previous));
        Assert.False(File.Exists(_paths.DatabasePath + ".restore"));
    }

    private static void CreateMarkedDatabase(string path, string marker) {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        using var connection = new SqliteConnection($"Data Source={path};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"""
            CREATE TABLE "__EFMigrationsHistory" ("MigrationId" TEXT, "ProductVersion" TEXT);
            INSERT INTO "__EFMigrationsHistory" VALUES ('20261222123547_InitialCreate', '11');
            CREATE TABLE Marker (Value TEXT);
            INSERT INTO Marker VALUES ('{marker}');
            """;
        command.ExecuteNonQuery();
    }

    private static string Marker(string path) {
        using var connection = new SqliteConnection($"Data Source={path};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Value FROM Marker";

        return (string)command.ExecuteScalar()!;
    }
}

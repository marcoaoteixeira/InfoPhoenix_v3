using Lucene.Net.Documents;
using Lucene.Net.Index;
using Lucene.Net.QueryParsers.Classic;
using Lucene.Net.Search;
using Lucene.Net.Store;
using Lucene.Net.Util;
using Microsoft.Extensions.Configuration;
using Nameless.InfoPhoenix.Web.Infrastructure;

namespace Nameless.InfoPhoenix.Web.Indexing;

// DocumentIndex is created directly: InfoPhoenixWebFactory returns from Dispose while the host still holds the index.
public sealed class DocumentIndexTests : IDisposable {
    private readonly AppPaths _paths = new(new ConfigurationBuilder()
        .AddInMemoryCollection([new(AppPaths.DataDirectoryKey,
                                    Path.Combine(Path.GetTempPath(), "InfoPhoenix.Tests", Guid.NewGuid().ToString("N")))])
        .Build());

    public void Dispose() {
        if (System.IO.Directory.Exists(_paths.DataDirectory)) {
            System.IO.Directory.Delete(_paths.DataDirectory, recursive: true);
        }
    }

    [Theory]
    [InlineData("coleção", "colecao")]
    [InlineData("colecao", "coleção")]
    [InlineData("COLEÇÃO", "colecao")]
    [InlineData("coleções", "colecao")]
    [InlineData("imagens", "imagem")]
    [InlineData("jornais", "jornal")]
    [InlineData("comprou", "comprar")]
    public void Save_WhenSearchingAnotherFormOfTheWord_ThenFindsTheDocument(string text, string search) {
        // arrange
        using var index = new DocumentIndex(_paths);

        // act
        index.Save(Guid.NewGuid(), Guid.NewGuid(), "a.txt", text);
        index.Commit();

        // assert
        Assert.Single(Search(search));
    }

    [Fact]
    public void Save_WhenSearchingAnotherWord_ThenFindsNothing() {
        // arrange
        using var index = new DocumentIndex(_paths);

        // act
        index.Save(Guid.NewGuid(), Guid.NewGuid(), "a.txt", "contrato");
        index.Commit();

        // assert
        Assert.Empty(Search("coleção"));
    }

    [Theory]
    [InlineData("não")]
    [InlineData("nao")]
    public void Analyzer_WhenTheTextIsAStopWord_ThenGivesNoTerms(string text) {
        // arrange
        using var analyzer = PortugueseText.CreateAnalyzer();
        using var stream = analyzer.GetTokenStream(DocumentIndex.TextField, text);

        // act
        stream.Reset();
        var hasTerm = stream.IncrementToken();
        stream.End();

        // assert
        Assert.False(hasTerm);
    }

    [Fact]
    public void Save_WhenTheIdIsAlreadyThere_ThenReplacesTheDocument() {
        // arrange
        using var index = new DocumentIndex(_paths);
        var documentId = Guid.NewGuid();
        var collectionId = Guid.NewGuid();
        index.Save(documentId, collectionId, "antigo.txt", "contrato");

        // act
        index.Save(documentId, collectionId, "novo.txt", "jornal");
        index.Commit();

        // assert
        var document = Assert.Single(Search("*:*"));
        Assert.Empty(Search("contrato"));
        Assert.Single(Search("jornal"));
        Assert.Equal("novo.txt", document.Get(DocumentIndex.FileNameField));
        Assert.Equal("jornal", document.Get(DocumentIndex.TextField));
    }

    [Fact]
    public void RemoveCollection_ThenKeepsOnlyTheOtherCollections() {
        // arrange
        using var index = new DocumentIndex(_paths);
        var removed = Guid.NewGuid();
        var kept = Guid.NewGuid();
        var keptDocument = Guid.NewGuid();
        index.Save(Guid.NewGuid(), removed, "a.txt", "jornal");
        index.Save(Guid.NewGuid(), removed, "b.txt", "jornal");
        index.Save(keptDocument, kept, "c.txt", "jornal");

        // act
        index.RemoveCollection(removed);
        index.Commit();

        // assert
        Assert.Equal([keptDocument.ToString()], Search("*:*").Select(document => document.Get(DocumentIndex.DocumentIdField)));
        Assert.Single(Search("jornal"));
    }

    [Fact]
    public void Remove_ThenKeepsTheOtherDocumentsOfTheCollection() {
        // arrange
        using var index = new DocumentIndex(_paths);
        var collectionId = Guid.NewGuid();
        var removed = Guid.NewGuid();
        var kept = Guid.NewGuid();
        index.Save(removed, collectionId, "a.txt", "jornal");
        index.Save(kept, collectionId, "b.txt", "jornal");
        index.Commit();

        // act
        index.Remove(removed);
        index.Remove(Guid.NewGuid());

        // assert
        Assert.Equal([kept], index.ListDocumentIds(collectionId));
    }

    [Fact]
    public void Dispose_AfterACommit_ThenTheDocumentIsStillThere() {
        // arrange
        var documentId = Guid.NewGuid();
        var collectionId = Guid.NewGuid();

        using (var index = new DocumentIndex(_paths)) {
            index.Save(documentId, collectionId, "a.txt", "jornal");

            // act
            index.Commit();
        }

        // assert
        using var reopened = new DocumentIndex(_paths);
        Assert.Equal([documentId], reopened.ListDocumentIds(collectionId));
    }

    [Fact]
    public void Dispose_WithoutACommit_ThenTheDocumentIsStillThere() {
        // arrange
        var documentId = Guid.NewGuid();
        var collectionId = Guid.NewGuid();

        // act
        using (var index = new DocumentIndex(_paths)) {
            index.Save(documentId, collectionId, "a.txt", "jornal");
        }

        // assert
        using var reopened = new DocumentIndex(_paths);
        Assert.Equal([documentId], reopened.ListDocumentIds(collectionId));
    }

    [Fact]
    public void ListDocumentIds_WhenThereIsNoIndexFolder_ThenIsEmpty() {
        // arrange
        using var index = new DocumentIndex(_paths);

        // act & assert
        Assert.Empty(index.ListDocumentIds(Guid.NewGuid()));
    }

    [Fact]
    public void Search_WhenThereAreTwoTerms_ThenOneIsEnough() {
        // arrange
        using var index = new DocumentIndex(_paths);
        Guid[] expected = [
            Add(index, "a.txt", "contrato de aluguel"),
            Add(index, "b.txt", "contrato"),
            Add(index, "c.txt", "aluguel"),
            Add(index, "aluguel.txt", "banana")
        ];
        Add(index, "d.txt", "banana");

        // act
        var hits = index.Search("contrato aluguel", 10);

        // assert
        Assert.Equal(expected.Order(), hits!.Select(hit => hit.DocumentId).Order());
    }

    [Theory]
    [InlineData("Contrato_Aluguel.txt", "contrato")]
    [InlineData("Contrato_Aluguel.txt", "contrato aluguel")]
    [InlineData("Contrato_Aluguel.txt", "Contrato_Aluguel")]
    [InlineData("Contrato_Aluguel.txt", "contrato_aluguel.txt")]
    [InlineData("Contrato_Aluguel_2024.txt", "Contrato_Aluguel_2024")]
    [InlineData("Contrato_Aluguel_2024.txt", "Contrato_Aluguel_2024.txt")]
    [InlineData("ata.txt", "ata")]
    [InlineData("Coleção.txt", "colecao")]
    [InlineData("Meu_Contratinho.pdf", "%contrat%")]
    [InlineData("Coleção.txt", "colec%")]
    [InlineData("relatorio_2024.pdf", "relat%")]
    [InlineData("relatorio_2024.pdf", "2024%")]
    [InlineData("relatorio_2024.pdf", "%2024")]
    [InlineData("relatorio_2024.pdf", "relatorio_2%")]
    [InlineData("relatorio_2024.pdf", "\"relatorio 2024\"")]
    [InlineData("relatorio.pdf", "relat%.pdf")]
    [InlineData("relatorio_2024.pdf", "relat%.pdf")]
    [InlineData("relatorio_2024.pdf", "2024%.pdf")]
    [InlineData("relatorio 2024.pdf", "2024%.pdf")]
    [InlineData("casa_de_praia.pdf", "casa-de-pra%")]
    public void Search_WhenOnlyTheFileNameMatches_ThenGivesTheBeginningOfTheText(string fileName, string search) {
        // arrange
        using var index = new DocumentIndex(_paths);
        var documentId = Add(index, fileName, "banana");

        // act
        var hits = index.Search(search, 10);

        // assert
        var hit = Assert.Single(hits!);
        Assert.Equal((documentId, fileName), (hit.DocumentId, hit.FileName));
        Assert.Equal([new SnippetPart("banana", IsMatch: false)], hit.Snippet);
    }

    [Theory]
    [InlineData("colecao")]
    [InlineData("COLEÇÃO")]
    public void Search_WhenCaseOrAccentsDiffer_ThenMarksTheWordAsWritten(string search) {
        // arrange
        using var index = new DocumentIndex(_paths);
        Add(index, "a.txt", "As Coleções de documentos ficam nesta pasta.");

        // act
        var hits = index.Search(search, 10);

        // assert
        Assert.Equal(["Coleções"], Assert.Single(hits!).Snippet.Where(part => part.IsMatch).Select(part => part.Text));
    }

    [Fact]
    public void Search_WhenTheWordsAreInAnotherOrder_ThenMarksThemInTextOrder() {
        // arrange
        using var index = new DocumentIndex(_paths);
        Add(index, "a.txt", "contrato de aluguel");

        // act
        var hits = index.Search("aluguel contrato", 10);

        // assert
        Assert.Equal([
            new SnippetPart("contrato", IsMatch: true),
            new SnippetPart(" de ", IsMatch: false),
            new SnippetPart("aluguel", IsMatch: true)
        ], Assert.Single(hits!).Snippet);
    }

    [Theory]
    [InlineData("\"")]
    [InlineData("(")]
    [InlineData("*")]
    [InlineData("\\")]
    [InlineData("a:b")]
    [InlineData("[a TO")]
    [InlineData("OR")]
    [InlineData("de")]
    [InlineData("?!")]
    [InlineData("%")]
    [InlineData("%%%")]
    [InlineData("-")]
    [InlineData("-%")]
    [InlineData("-\"")]
    [InlineData("\"\"")]
    public void Search_WhenTheTextHasNoWordOfTheDocument_ThenIsEmpty(string search) {
        // arrange
        using var index = new DocumentIndex(_paths);
        Add(index, "a.txt", "contrato");

        // act
        var hits = index.Search(search, 10);

        // assert
        Assert.NotNull(hits);
        Assert.Empty(hits);
    }

    [Theory]
    [InlineData("contrato*")]
    [InlineData("contrato%")]
    [InlineData("contrato -")]
    [InlineData("\"contrato")]
    [InlineData("(contrato")]
    public void Search_WhenTheWordHasSpecialCharacters_ThenFindsTheDocument(string search) {
        // arrange
        using var index = new DocumentIndex(_paths);
        Add(index, "a.txt", "contrato");

        // act
        var hits = index.Search(search, 10);

        // assert
        Assert.Single(hits!);
    }

    [Fact]
    public void Search_WhenNothingIsIndexed_ThenIsNull() {
        // arrange
        using var index = new DocumentIndex(_paths);
        var collectionId = Guid.NewGuid();

        // act
        var withoutFolder = index.Search("jornal", 10);
        index.Save(Guid.NewGuid(), collectionId, "a.txt", "contrato");
        index.Commit();
        var withoutMatch = index.Search("jornal", 10);
        index.RemoveCollection(collectionId);
        index.Commit();
        var afterRemoval = index.Search("contrato", 10);

        // assert
        Assert.Null(withoutFolder);
        Assert.NotNull(withoutMatch);
        Assert.Empty(withoutMatch);
        Assert.Null(afterRemoval);
    }

    [Fact]
    public void Search_BeforeACommit_ThenSeesTheLatestText() {
        // arrange
        using var index = new DocumentIndex(_paths);
        var documentId = Add(index, "a.txt", "contrato");

        // act
        var saved = index.Search("contrato", 10);
        index.Save(documentId, Guid.NewGuid(), "a.txt", "jornal");

        // assert
        Assert.Single(saved!);
        Assert.Empty(index.Search("contrato", 10)!);
        Assert.Single(index.Search("jornal", 10)!);
    }

    [Fact]
    public void Read_WhenTheWordIsAnywhereInALongText_ThenMarksEveryFormOfIt() {
        // arrange
        using var index = new DocumentIndex(_paths);
        var documentId = Guid.NewGuid();
        var text = "Um contrato. " + string.Concat(Enumerable.Repeat("abacaxi ", 100)) + "Contratos.";
        index.Save(documentId, Guid.NewGuid(), "a.txt", text);

        // act
        var parts = index.Read(documentId, "contratos");

        // assert
        Assert.NotNull(parts);
        Assert.Equal(["contrato", "Contratos"], parts.Where(part => part.IsMatch).Select(part => part.Text));
        Assert.Equal(text, string.Concat(parts.Select(part => part.Text)));
    }

    [Theory]
    [InlineData("relatorio")]
    [InlineData("")]
    public void Read_WhenNoWordOfTheSearchIsInTheText_ThenGivesTheWholeTextWithoutMatches(string search) {
        // arrange
        using var index = new DocumentIndex(_paths);
        var documentId = Guid.NewGuid();
        index.Save(documentId, Guid.NewGuid(), "relatorio.txt", "um contrato");

        // act
        var parts = index.Read(documentId, search);

        // assert
        Assert.Equal([new SnippetPart("um contrato", IsMatch: false)], parts);
    }

    [Fact]
    public void Read_WhenTheTextIsEmpty_ThenIsEmpty() {
        // arrange
        using var index = new DocumentIndex(_paths);
        var documentId = Guid.NewGuid();
        index.Save(documentId, Guid.NewGuid(), "a.pdf", string.Empty);

        // act
        var parts = index.Read(documentId, "contrato");

        // assert
        Assert.NotNull(parts);
        Assert.Empty(parts);
    }

    [Fact]
    public void Read_WhenTheTextHasHtml_ThenKeepsItAsWritten() {
        // arrange
        using var index = new DocumentIndex(_paths);
        var documentId = Guid.NewGuid();
        index.Save(documentId, Guid.NewGuid(), "a.txt", "<b>um</b> <script>alert(1)</script>");

        // act
        var parts = index.Read(documentId, string.Empty);

        // assert
        Assert.Equal([new SnippetPart("<b>um</b> <script>alert(1)</script>", IsMatch: false)], parts);
    }

    [Fact]
    public void Read_WhenTheDocumentIsNotInTheIndex_ThenIsNull() {
        // arrange
        using var index = new DocumentIndex(_paths);
        var removed = Guid.NewGuid();

        // act
        var fromEmptyIndex = index.Read(Guid.NewGuid(), "contrato");
        index.Save(Guid.NewGuid(), Guid.NewGuid(), "a.txt", "contrato");
        index.Save(removed, Guid.NewGuid(), "b.txt", "contrato");
        index.Remove(removed);
        var unknown = index.Read(Guid.NewGuid(), "contrato");
        var afterRemoval = index.Read(removed, "contrato");

        // assert
        Assert.Null(fromEmptyIndex);
        Assert.Null(unknown);
        Assert.Null(afterRemoval);
    }

    [Fact]
    public void Search_WhenTheIndexCannotBeOpened_ThenThrows() {
        // arrange
        using var owner = new DocumentIndex(_paths);
        Add(owner, "a.txt", "contrato");
        using var other = new DocumentIndex(_paths);

        // act & assert
        Assert.Throws<LockObtainFailedException>(() => other.Search("contrato", 10));
    }

    [Theory]
    [InlineData("alvo -\"casa de praia\"")]
    [InlineData("alvo -\"CASAS da Práia\"")]
    [InlineData("alvo -barco -\"casa de praia\"")]
    public void Search_WhenAnExpressionIsExcluded_ThenLeavesOutTheDocumentsWithItsWordsTogether(string search) {
        // arrange
        using var index = new DocumentIndex(_paths);
        var names = AddHouseDocuments(index);

        // act
        var hits = index.Search(search, 10);

        // assert
        Assert.Equal(["only casa", "other order", "reversed pair", "without"],
                     hits!.Select(hit => names[hit.DocumentId]).Order());
    }

    [Fact]
    public void Search_WhenAnExpressionIsSearched_ThenItsWordsApartAreNotEnough() {
        // arrange
        using var index = new DocumentIndex(_paths);
        var names = AddHouseDocuments(index);

        // act
        var hits = index.Search("\"casa de praia\"", 10);

        // assert
        Assert.Equal(["another form", "name", "text"], hits!.Select(hit => names[hit.DocumentId]).Order());
    }

    [Fact]
    public void Search_WhenSeveralTermsAreExcluded_ThenOneIsEnoughToLeaveADocumentOut() {
        // arrange
        using var index = new DocumentIndex(_paths);
        var kept = Add(index, "a.txt", "alvo praia");
        Add(index, "b.txt", "alvo barco");
        Add(index, "c.txt", "alvo casa de campo");
        Add(index, "d.txt", "alvo garagem");
        Add(index, "contrato.txt", "alvo");

        // act
        var hits = index.Search("alvo -barco -\"casa de campo\" -gara% -contrat%", 10);

        // assert
        Assert.Equal(kept, Assert.Single(hits!).DocumentId);
    }

    [Theory]
    [InlineData("guarda-chuva", "um guarda-chuva", true)]
    [InlineData("guarda-chuva", "chuva no guarda", false)]
    [InlineData("alvo -guarda-chuva", "alvo guarda-chuva", false)]
    [InlineData("alvo -guarda-chuva", "alvo chuva", true)]
    public void Search_WhenATermHasAHyphen_ThenItsWordsAreOneTerm(string search, string text, bool found) {
        // arrange
        using var index = new DocumentIndex(_paths);
        Add(index, "a.txt", text);

        // act
        var hits = index.Search(search, 10);

        // assert
        Assert.Equal(found, hits!.Count == 1);
    }

    [Fact]
    public void Search_WhenAnExcludedExpressionHasAStopWordInTheMiddle_ThenKeepsItsPlace() {
        // arrange
        using var index = new DocumentIndex(_paths);
        Add(index, "a.txt", "alvo dia a dia");
        var kept = Add(index, "b.txt", "alvo um dia");

        // act
        var hits = index.Search("alvo -\"dia a dia\"", 10);

        // assert
        Assert.Equal(kept, Assert.Single(hits!).DocumentId);
    }

    [Theory]
    [InlineData("alvo de praia", "alvo praia")]
    [InlineData("alvo contrato \"contratos\" Contrato", "alvo contrato")]
    [InlineData("--praia alvo", "alvo -praia")]
    [InlineData("alvo - praia", "alvo praia")]
    [InlineData("alvo-\"praia\"", "alvo praia")]
    [InlineData("\"casa\"-praia", "casa praia")]
    [InlineData("(barco)-casa", "barco casa")]
    [InlineData("alvo, (praia)", "alvo praia")]
    [InlineData("\"casa de praia", "casa praia")]
    [InlineData("-\"casa de praia", "casa praia")]
    [InlineData("+(praia;casa)", "praia casa")]
    [InlineData("-(praia;casa)", "praia casa")]
    [InlineData("*(praia;casa)", "praia casa")]
    [InlineData("\"-praia\"", "praia")]
    [InlineData("\"praia%\"", "praia")]
    [InlineData("alvo %", "alvo")]
    [InlineData("alvo -%", "alvo")]
    [InlineData("alvo - %", "alvo")]
    [InlineData("alvo -de", "alvo")]
    [InlineData("alvo \"\"", "alvo")]
    [InlineData("alvo.%", "alvo")]
    [InlineData("alvo pra%,", "alvo pra%")]
    [InlineData("alvo*pra%", "alvo-pra%")]
    [InlineData("alvo\\pra%", "alvo-pra%")]
    public void Search_WhenTheSearchIsTypedInAnotherWay_ThenItIsTheSameAs(string typed, string equivalent) {
        // arrange
        using var index = new DocumentIndex(_paths);
        Add(index, "a.txt", "alvo");
        Add(index, "b.txt", "alvo praia");
        Add(index, "c.txt", "alvo casa");
        Add(index, "d.txt", "alvo praia e casa");
        Add(index, "e.txt", "alvo barco");

        // act
        var hits = index.Search(typed, 10);

        // assert
        Assert.NotEmpty(hits!);
        Assert.Equal(index.Search(equivalent, 10)!.Select(hit => (hit.DocumentId, hit.Score)),
                     hits!.Select(hit => (hit.DocumentId, hit.Score)));
    }

    [Theory]
    [InlineData("-casa")]
    [InlineData("-contrat%")]
    public void Search_WhenTheSearchOnlyExcludes_ThenGivesTheOtherDocumentsByFileName(string search) {
        // arrange
        using var index = new DocumentIndex(_paths);
        Add(index, "Zebra.txt", "banana");
        Add(index, "azul.txt", "casa contrato");
        Add(index, "Ágata.txt", "banana");
        Add(index, "abacate.txt", "banana");

        // act
        var hits = index.Search(search, 10)!;
        var limited = index.Search(search, 2)!;

        // assert
        Assert.Equal(["abacate.txt", "Ágata.txt", "Zebra.txt"], hits.Select(hit => hit.FileName));
        Assert.All(hits, hit => Assert.Null(hit.Score));
        Assert.All(hits, hit => Assert.Equal([new SnippetPart("banana", IsMatch: false)], hit.Snippet));
        Assert.Equal(["abacate.txt", "Ágata.txt"], limited.Select(hit => hit.FileName));
    }

    [Fact]
    public void Search_WhenAWordIsRepeated_ThenCountsItOnce() {
        // arrange
        using var index = new DocumentIndex(_paths);
        Add(index, "a.txt", "praia");
        Add(index, "b.txt", "praia alvo barco casa");

        // act
        var once = index.Search("praia", 10)!;
        var repeated = index.Search("praia Praia praias \"praia\"", 10)!;

        // assert
        Assert.Equal(once.Select(hit => (hit.DocumentId, hit.Score)), repeated.Select(hit => (hit.DocumentId, hit.Score)));
        Assert.All(repeated, hit => Assert.Single(hit.Snippet, part => part.IsMatch));
    }

    [Theory]
    [InlineData("casa e casa de praia", "alvo \"casa de praia\"", new[] { "casa de praia" })]
    [InlineData("casa\r\nde praia", "\"casa de praia\"", new[] { "casa\nde praia" })]
    [InlineData("casa de praia", "casa \"casa de praia\"", new[] { "casa de praia" })]
    [InlineData("casa de praia nova", "\"casa de praia\" \"praia nova\"", new[] { "casa de praia nova" })]
    [InlineData("casa de praia nova", "praia \"casa de praia nova\"", new[] { "casa de praia nova" })]
    [InlineData("casa", "casa \"casa\"", new[] { "casa" })]
    [InlineData("a praia", "\"de praia\"", new[] { "praia" })]
    [InlineData("alvo praia", "alvo -praia", new[] { "alvo" })]
    [InlineData("um contratante", "%ratan%", new[] { "contratante" })]
    [InlineData("um subcontratado", "%trat%", new[] { "subcontratado" })]
    [InlineData("As Coleções", "COLEÇ%", new[] { "Coleções" })]
    [InlineData("contrato e contratante", "contrato contrat%", new[] { "contrato", "contratante" })]
    [InlineData("o pré-contrato", "pre-contrat%", new[] { "pré-contrato" })]
    [InlineData("Casas novas", "casas-nov%", new[] { "Casas novas" })]
    public void Read_ThenMarksTheTermsAndNotTheExcludedOnes(string text, string search, string[] marked) {
        // arrange
        using var index = new DocumentIndex(_paths);
        var documentId = Add(index, "a.txt", text);

        // act
        var parts = index.Read(documentId, search)!;

        // assert
        Assert.Equal(marked, parts.Where(part => part.IsMatch).Select(part => part.Text));
        Assert.Equal(text.Replace("\r\n", "\n"), string.Concat(parts.Select(part => part.Text)));
    }

    [Fact]
    public void Search_WhenAnExpressionCrossesALineBreak_ThenTheSnippetMarksItAsOnePart() {
        // arrange
        using var index = new DocumentIndex(_paths);
        Add(index, "a.txt", string.Concat(Enumerable.Repeat("banana ", 20)) + "alvo e casa\r\nde praia");

        // act
        var hits = index.Search("alvo \"casa de praia\"", 10);

        // assert
        Assert.Equal(["alvo", "casa\nde praia"], Assert.Single(hits!).Snippet.Where(part => part.IsMatch).Select(part => part.Text));
    }

    [Theory]
    [InlineData("alvo -\"praia casa\"", true)]
    [InlineData("alvo -\"casa praia\"", false)]
    public void Search_WhenAnExcludedExpressionIsInTheFileName_ThenDoesNotJoinTwoFormsOfTheName(string search, bool found) {
        // arrange
        using var index = new DocumentIndex(_paths);
        Add(index, "casa praia.txt", "alvo");

        // act
        var hits = index.Search(search, 10);

        // assert
        Assert.Equal(found, hits!.Count == 1);
    }

    [Theory]
    [InlineData("um contrato", "contra%", true)]
    [InlineData("o contratante", "contra%", true)]
    [InlineData("o subcontratado", "contra%", false)]
    [InlineData("o subcontratado", "%trat%", true)]
    [InlineData("a planilha", "%ilha", true)]
    [InlineData("a manilha", "%ilha", true)]
    [InlineData("o ilhado", "%ilha", false)]
    [InlineData("um contrato", "con%ato", true)]
    [InlineData("um contratante", "con%ato", false)]
    [InlineData("a contração", "CONTRAÇ%", true)]
    [InlineData("As Coleções", "%ções", true)]
    [InlineData("As Coleções", "colec%", true)]
    [InlineData("o contratante", "%ratante% %colec%", true)]
    [InlineData("As Coleções", "%ratante% %colec%", true)]
    [InlineData("um contrato", "%ratante%", false)]
    [InlineData("valor 1.234,56", "1.234%", true)]
    [InlineData("valor 1234", "1.234%", false)]
    [InlineData("com ele", "%om", false)]
    [InlineData("uma planilha", "\"plan%\"", false)]
    public void Search_WhenATermHasAWildcard_ThenFindsTheWordsThatMatchIt(string text, string search, bool found) {
        // arrange
        using var index = new DocumentIndex(_paths);
        Add(index, "a.txt", text);

        // act
        var hits = index.Search(search, 10);

        // assert
        Assert.Equal(found, hits!.Count == 1);
    }

    [Fact]
    public void Search_WhenAWildcardIsFarIntoTheText_ThenTheSnippetMarksTheWholeWord() {
        // arrange
        using var index = new DocumentIndex(_paths);
        Add(index, "a.txt", string.Concat(Enumerable.Repeat("banana ", 100)) + "subcontratado");

        // act
        var hits = index.Search("%contrat%", 10);

        // assert
        var snippet = Assert.Single(hits!).Snippet;
        Assert.StartsWith("… ", snippet[0].Text, StringComparison.Ordinal);
        Assert.Equal(["subcontratado"], snippet.Where(part => part.IsMatch).Select(part => part.Text));
    }

    // Documents with and without "casa de praia", all with "alvo", by the name the tests give each one.
    private static Dictionary<Guid, string> AddHouseDocuments(DocumentIndex index) => new() {
        [Add(index, "a.txt", "alvo casa de praia")] = "text",
        [Add(index, "b.txt", "alvo CASAS da Práia")] = "another form",
        [Add(index, "Casa_de_Praia.txt", "alvo")] = "name",
        [Add(index, "c.txt", "alvo praia casa")] = "other order",
        [Add(index, "d.txt", "alvo casa praia")] = "reversed pair",
        [Add(index, "e.txt", "alvo casa")] = "only casa",
        [Add(index, "f.txt", "alvo")] = "without"
    };

    private static Guid Add(DocumentIndex index, string fileName, string text) {
        var documentId = Guid.NewGuid();
        index.Save(documentId, Guid.NewGuid(), fileName, text);

        return documentId;
    }

    // Reads what is on disk, so only committed changes are seen.
    private List<Document> Search(string search) {
        using var directory = FSDirectory.Open(_paths.IndexDirectory);
        using var reader = DirectoryReader.Open(directory);
        using var analyzer = PortugueseText.CreateAnalyzer();
        var query = new QueryParser(LuceneVersion.LUCENE_48, DocumentIndex.TextField, analyzer).Parse(search);
        var searcher = new IndexSearcher(reader);

        return searcher.Search(query, 10).ScoreDocs.Select(hit => searcher.Doc(hit.Doc)).ToList();
    }
}

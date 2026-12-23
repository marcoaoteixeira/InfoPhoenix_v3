using System.Text;

namespace Nameless.InfoPhoenix.Web.Documents;

public sealed class DocxDocumentReaderTests : IDisposable {
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "InfoPhoenix.Tests", Guid.NewGuid().ToString("N"));
    private readonly DocxDocumentReader _sut = new();

    public DocxDocumentReaderTests() {
        Directory.CreateDirectory(_directory);
    }

    public void Dispose() {
        Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public async Task WhenWordsAreSplitOverRunsAndSeparatedByParagraphsCellsTabsAndBreaks_ThenReturnsEachWord() {
        // arrange
        var path = WriteFile(CreateDocx(
            Paragraph(Run("A") + Run("ção")) +
            Paragraph(Run("José")) +
            "<w:tbl><w:tr><w:tc>" + Paragraph(Run("um")) + "</w:tc><w:tc>" + Paragraph(Run("dois")) + "</w:tc></w:tr></w:tbl>" +
            Paragraph(Run("três") + "<w:r><w:tab/></w:r>" + Run("quatro") + "<w:r><w:br/></w:r>" + Run("cinco")) +
            Paragraph(Run("fim") + "<w:r><w:noBreakHyphen/></w:r>" + Run("de"))));

        // act
        var actual = await _sut.ReadAsync(path, TestContext.Current.CancellationToken);

        // assert
        Assert.Equal(["Ação", "José", "um", "dois", "três", "quatro", "cinco", "fim-de"], Words(actual));
    }

    [Fact]
    public async Task WhenThereIsATextBox_ThenItsTextAppearsOnceAndApartFromTheTextAround() {
        // arrange
        var box = "<w:txbxContent>" + Paragraph(Run("caixa")) + "</w:txbxContent>";
        var path = WriteFile(CreateDocx(Paragraph(
            Run("antes") +
            "<w:r><mc:AlternateContent><mc:Choice Requires=\"wps\">" + box + "</mc:Choice>" +
            "<mc:Fallback>" + box + "</mc:Fallback></mc:AlternateContent></w:r>" +
            Run("depois"))));

        // act
        var actual = await _sut.ReadAsync(path, TestContext.Current.CancellationToken);

        // assert
        Assert.Equal(["antes", "caixa", "depois"], Words(actual));
    }

    [Fact]
    public async Task WhenThereAreHeadersFootersNotesAndComments_ThenReadsThemToo() {
        // arrange
        var path = WriteFile(ZipFiles.Create(Encoding.UTF8,
            ("word/document.xml", Part(Paragraph(Run("corpo")))),
            ("word/header1.xml", Part(Paragraph(Run("cabeçalho")))),
            ("word/footer2.xml", Part(Paragraph(Run("rodapé")))),
            ("word/footnotes.xml", Part(Paragraph(Run("nota")))),
            ("word/endnotes.xml", Part(Paragraph(Run("fim")))),
            ("word/comments.xml", Part(Paragraph(Run("comentário")))),
            ("word/styles.xml", Part(Paragraph(Run("estilo"))))));

        // act
        var actual = await _sut.ReadAsync(path, TestContext.Current.CancellationToken);

        // assert
        Assert.Equal(["cabeçalho", "comentário", "corpo", "fim", "nota", "rodapé"], Words(actual).Order());
    }

    [Fact]
    public async Task WhenThereAreDeletedTextAndFieldCodes_ThenTheyAreLeftOut() {
        // arrange
        var path = WriteFile(CreateDocx(Paragraph(
            "<w:del><w:r><w:delText>apagado</w:delText></w:r></w:del>" +
            "<w:r><w:instrText xml:space=\"preserve\"> PAGE </w:instrText></w:r>" +
            Run("fica"))));

        // act
        var actual = await _sut.ReadAsync(path, TestContext.Current.CancellationToken);

        // assert
        Assert.Equal(["fica"], Words(actual));
    }

    [Fact]
    public async Task WhenFileIsCorrupt_ThenThrows() {
        // arrange
        var docx = CreateDocx(Paragraph(Run("abacaxi")));
        var path = WriteFile(docx[..(docx.Length / 2)]);

        // act & assert
        await Assert.ThrowsAsync<InvalidDataException>(() => _sut.ReadAsync(path, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task WhenThereIsNoDocumentPart_ThenThrows() {
        // arrange
        var path = WriteFile(ZipFiles.Create(Encoding.UTF8, ("word/header1.xml", Part(Paragraph(Run("abacaxi"))))));

        // act & assert
        await Assert.ThrowsAsync<InvalidDataException>(() => _sut.ReadAsync(path, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task WhenFileIsOpenForWritingByAnother_ThenReturnsTheText() {
        // arrange
        var path = WriteFile(CreateDocx(Paragraph(Run("abacaxi"))));
        await using var writer = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.Read);

        // act
        var actual = await _sut.ReadAsync(path, TestContext.Current.CancellationToken);

        // assert
        Assert.Equal(["abacaxi"], Words(actual));
    }

    [Fact]
    public async Task WhenCancelled_ThenStops() {
        // arrange
        var path = WriteFile(CreateDocx(Paragraph(Run("abacaxi"))));

        // act & assert
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _sut.ReadAsync(path, new CancellationToken(canceled: true)));
    }

    private static string Run(string text) => $"<w:r><w:t xml:space=\"preserve\">{text}</w:t></w:r>";

    private static string Paragraph(string content) => $"<w:p>{content}</w:p>";

    private static string Part(string content) {
        return "<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\" " +
               $"xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\"><w:body>{content}</w:body></w:document>";
    }

    private static byte[] CreateDocx(string body) => ZipFiles.Create(Encoding.UTF8, ("word/document.xml", Part(body)));

    private static string[] Words(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    private string WriteFile(byte[] content) {
        var path = Path.Combine(_directory, "document.docx");

        File.WriteAllBytes(path, content);

        return path;
    }
}
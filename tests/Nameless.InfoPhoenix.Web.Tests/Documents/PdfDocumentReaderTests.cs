using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Writer;

namespace Nameless.InfoPhoenix.Web.Documents;

public sealed class PdfDocumentReaderTests : IDisposable {
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "InfoPhoenix.Tests", Guid.NewGuid().ToString("N"));
    private readonly PdfDocumentReader _sut = new();

    public PdfDocumentReaderTests() {
        Directory.CreateDirectory(_directory);
    }

    public void Dispose() {
        Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public async Task WhenTextHasAccentsAndSeveralLinesAndPages_ThenReturnsEachLine() {
        // arrange
        var path = WriteFile(CreatePdf("Ação de José\nabacaxi", "Coleções"));

        // act
        var actual = await _sut.ReadAsync(path, TestContext.Current.CancellationToken);

        // assert
        Assert.Equal(["Ação de José", "abacaxi", "Coleções"], actual.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
    }

    [Fact]
    public async Task WhenALineIsFarBelow_ThenABlankLineSeparatesIt() {
        // arrange
        var path = WriteFile(CreatePdfAt(("um", 700), ("dois", 686), ("três", 600)));

        // act
        var actual = await _sut.ReadAsync(path, TestContext.Current.CancellationToken);

        // assert
        Assert.Equal(["um", "dois", "", "três"], actual.Trim().ReplaceLineEndings("\n").Split('\n').Select(line => line.Trim()));
    }

    [Fact]
    public async Task WhenThePageHasNoText_ThenReturnsNoWords() {
        // arrange
        var path = WriteFile(CreatePdf(string.Empty));

        // act
        var actual = await _sut.ReadAsync(path, TestContext.Current.CancellationToken);

        // assert
        Assert.Empty(actual.Trim());
    }

    [Fact]
    public async Task WhenFileIsCorrupt_ThenThrows() {
        // arrange
        var pdf = CreatePdf("abacaxi");
        var path = WriteFile(pdf[..(pdf.Length / 2)]);

        // act & assert
        await Assert.ThrowsAnyAsync<Exception>(() => _sut.ReadAsync(path, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task WhenFileIsOpenForWritingByAnother_ThenReturnsTheText() {
        // arrange
        var path = WriteFile(CreatePdf("abacaxi"));
        await using var writer = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.Read);

        // act
        var actual = await _sut.ReadAsync(path, TestContext.Current.CancellationToken);

        // assert
        Assert.Equal("abacaxi", actual.Trim());
    }

    [Fact]
    public async Task WhenCancelled_ThenStops() {
        // arrange
        var path = WriteFile(CreatePdf("abacaxi"));

        // act & assert
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _sut.ReadAsync(path, new CancellationToken(canceled: true)));
    }

    private static byte[] CreatePdf(params string[] pages) {
        using var builder = new PdfDocumentBuilder();
        var font = AddFont(builder);

        foreach (var text in pages) {
            var page = builder.AddPage(PageSize.A4);

            foreach (var (index, line) in text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Index()) {
                page.AddText(line, 12, new PdfPoint(25, 700 - (20 * index)), font);
            }
        }

        return builder.Build();
    }

    // One page with each line at its height.
    private static byte[] CreatePdfAt(params (string Text, int Y)[] lines) {
        using var builder = new PdfDocumentBuilder();
        var font = AddFont(builder);
        var page = builder.AddPage(PageSize.A4);

        foreach (var (text, y) in lines) {
            page.AddText(text, 12, new PdfPoint(25, y), font);
        }

        return builder.Build();
    }

    // The builder writes accents only with a TrueType font.
    private static PdfDocumentBuilder.AddedFont AddFont(PdfDocumentBuilder builder) {
        return builder.AddTrueTypeFont(File.ReadAllBytes(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "arial.ttf")));
    }

    private string WriteFile(byte[] content) {
        var path = Path.Combine(_directory, "document.pdf");

        File.WriteAllBytes(path, content);

        return path;
    }
}

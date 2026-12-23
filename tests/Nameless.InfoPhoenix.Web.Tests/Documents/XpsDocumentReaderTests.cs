using System.Text;

namespace Nameless.InfoPhoenix.Web.Documents;

public sealed class XpsDocumentReaderTests : IDisposable {
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "InfoPhoenix.Tests", Guid.NewGuid().ToString("N"));
    private readonly XpsDocumentReader _sut = new();

    public XpsDocumentReaderTests() {
        Directory.CreateDirectory(_directory);
    }

    public void Dispose() {
        Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public async Task WhenGlyphsShareTheOriginY_ThenTheyAreJoinedAndAnotherOneStartsALine() {
        // arrange
        var path = WriteFile(CreateXps(("1.fpage", Glyphs("10", "Cole") + Glyphs("10", "ções de ") + Glyphs("10", "José") + Glyphs("30", "abacaxi"))));

        // act
        var actual = await _sut.ReadAsync(path, TestContext.Current.CancellationToken);

        // assert
        Assert.Equal(["Coleções de José", "abacaxi"], Lines(actual));
    }

    [Fact]
    public async Task WhenPagesAreStoredOutOfOrder_ThenTheyComeInTheOrderOfTheirNumbers() {
        // arrange
        var path = WriteFile(CreateXps(("10.fpage", Glyphs("10", "dez")), ("2.fpage", Glyphs("10", "dois")), ("1.fpage", Glyphs("10", "um"))));

        // act
        var actual = await _sut.ReadAsync(path, TestContext.Current.CancellationToken);

        // assert
        Assert.Equal(["um", "dois", "dez"], Lines(actual));
    }

    [Fact]
    public async Task WhenTheTextStartsWithTheEscape_ThenItIsRemoved() {
        // arrange
        var path = WriteFile(CreateXps(("1.fpage", Glyphs("10", "{}{chaves}"))));

        // act
        var actual = await _sut.ReadAsync(path, TestContext.Current.CancellationToken);

        // assert
        Assert.Equal(["{chaves}"], Lines(actual));
    }

    [Fact]
    public async Task WhenFileIsCorrupt_ThenThrows() {
        // arrange
        var xps = CreateXps(("1.fpage", Glyphs("10", "abacaxi")));
        var path = WriteFile(xps[..(xps.Length / 2)]);

        // act & assert
        await Assert.ThrowsAsync<InvalidDataException>(() => _sut.ReadAsync(path, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task WhenThereIsNoPage_ThenThrows() {
        // arrange
        var path = WriteFile(ZipFiles.Create(Encoding.UTF8, ("FixedDocumentSequence.fdseq", "<FixedDocumentSequence />")));

        // act & assert
        await Assert.ThrowsAsync<InvalidDataException>(() => _sut.ReadAsync(path, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task WhenFileIsOpenForWritingByAnother_ThenReturnsTheText() {
        // arrange
        var path = WriteFile(CreateXps(("1.fpage", Glyphs("10", "abacaxi"))));
        await using var writer = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.Read);

        // act
        var actual = await _sut.ReadAsync(path, TestContext.Current.CancellationToken);

        // assert
        Assert.Equal(["abacaxi"], Lines(actual));
    }

    [Fact]
    public async Task WhenCancelled_ThenStops() {
        // arrange
        var path = WriteFile(CreateXps(("1.fpage", Glyphs("10", "abacaxi"))));

        // act & assert
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _sut.ReadAsync(path, new CancellationToken(canceled: true)));
    }

    private static string Glyphs(string originY, string text) => $"<Glyphs OriginX=\"10\" OriginY=\"{originY}\" UnicodeString=\"{text}\" />";

    // Word writes the pages as UTF-16 with a BOM.
    private static byte[] CreateXps(params (string Name, string Glyphs)[] pages) {
        return ZipFiles.Create(Encoding.Unicode, [.. pages.Select(page => (
            $"Documents/1/Pages/{page.Name}",
            $"<FixedPage xmlns=\"http://schemas.microsoft.com/xps/2005/06\"><Canvas>{page.Glyphs}</Canvas></FixedPage>"))]);
    }

    private static string[] Lines(string text) => text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    private string WriteFile(byte[] content) {
        var path = Path.Combine(_directory, "document.xps");

        File.WriteAllBytes(path, content);

        return path;
    }
}

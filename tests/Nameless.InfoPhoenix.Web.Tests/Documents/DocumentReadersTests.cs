using Microsoft.Extensions.DependencyInjection;

namespace Nameless.InfoPhoenix.Web.Documents;

public sealed class DocumentReadersTests {
    [Theory]
    [InlineData("a.txt")]
    [InlineData("A.TXT")]
    public void WhenExtensionIsSupported_ThenReturnsItsReader(string fileName) {
        // arrange
        var reader = new TxtDocumentReader();
        var sut = new DocumentReaders([reader]);

        // act
        var actual = sut.Find(Path.Combine("missing", fileName));

        // assert
        Assert.Same(reader, actual);
    }

    [Theory]
    [InlineData("a.xyz")]
    [InlineData("noextension")]
    public void WhenExtensionIsNotSupported_ThenReturnsNull(string fileName) {
        // arrange
        var sut = new DocumentReaders([new TxtDocumentReader()]);

        // act
        var actual = sut.Find(Path.Combine("missing", fileName));

        // assert
        Assert.Null(actual);
    }

    // A name from a restored database must not reach outside the folder.
    [Theory]
    [InlineData("a.txt", true)]
    [InlineData("Relatório 2.TXT", true)]
    [InlineData("a.exe", false)]
    [InlineData("..\\a.txt", false)]
    [InlineData("sub/a.txt", false)]
    [InlineData("a.txt:b", false)]
    [InlineData("C:a.txt", false)]
    public void IsDocumentName_ThenOnlyAPlainNameOfAKnownTypeIsOne(string fileName, bool expected) {
        // arrange
        var sut = new DocumentReaders([new TxtDocumentReader()]);

        // act & assert
        Assert.Equal(expected, sut.IsDocumentName(fileName));
    }

    [Fact]
    public void WhenThereAreSeveralReaders_ThenEachExtensionFindsItsOwn() {
        // arrange
        var txt = new TxtDocumentReader();
        var fake = new FakeDocumentReader();
        var sut = new DocumentReaders([txt, fake]);

        // act & assert
        Assert.Same(txt, sut.Find("a.txt"));
        Assert.Same(fake, sut.Find("a.fake"));
    }

    [Theory]
    [InlineData("a.txt", typeof(TxtDocumentReader))]
    [InlineData("a.pdf", typeof(PdfDocumentReader))]
    [InlineData("a.docx", typeof(DocxDocumentReader))]
    [InlineData("a.xps", typeof(XpsDocumentReader))]
    [InlineData("a.doc", typeof(WordDocumentReader))]
    [InlineData("a.RTF", typeof(WordDocumentReader))]
    public async Task WhenResolvedFromTheApp_ThenSupportsTheFileType(string fileName, Type expected) {
        // arrange
        await using var factory = new InfoPhoenixWebFactory();
        var sut = factory.Services.GetRequiredService<DocumentReaders>();

        // act
        var actual = sut.Find(fileName);

        // assert
        Assert.IsType(expected, actual);
    }

    private sealed class FakeDocumentReader : IDocumentReader {
        public string Extension => ".fake";

        public Task<string> ReadAsync(string path, CancellationToken ct = default) {
            return Task.FromResult(string.Empty);
        }
    }
}
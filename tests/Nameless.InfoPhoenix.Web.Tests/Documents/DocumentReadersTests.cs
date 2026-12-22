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

    [Fact]
    public async Task WhenResolvedFromTheApp_ThenSupportsTxt() {
        // arrange
        await using var factory = new InfoPhoenixWebFactory();
        var sut = factory.Services.GetRequiredService<DocumentReaders>();

        // act
        var actual = sut.Find("a.txt");

        // assert
        Assert.IsType<TxtDocumentReader>(actual);
    }

    private sealed class FakeDocumentReader : IDocumentReader {
        public string Extension => ".fake";

        public Task<string> ReadAsync(string path, CancellationToken ct = default) {
            return Task.FromResult(string.Empty);
        }
    }
}
using System.Text;

namespace Nameless.InfoPhoenix.Web.Documents;

public sealed class TxtDocumentReaderTests : IDisposable {
    private const string AccentedText = "ação “x” € José";

    private static readonly Encoding Windows1252 = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "InfoPhoenix.Tests", Guid.NewGuid().ToString("N"));
    private readonly TxtDocumentReader _sut = new();

    public static TheoryData<Encoding> Encodings => new() {
        new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
        new UTF8Encoding(encoderShouldEmitUTF8Identifier: true),
        Windows1252,
        Encoding.Unicode
    };

    public TxtDocumentReaderTests() {
        Directory.CreateDirectory(_directory);
    }

    public void Dispose() {
        Directory.Delete(_directory, recursive: true);
    }

    [Theory]
    [MemberData(nameof(Encodings))]
    public async Task WhenTextHasAccents_ThenReturnsTheSameText(Encoding encoding) {
        // arrange
        var path = WriteFile(AccentedText, encoding);

        // act
        var actual = await _sut.ReadAsync(path, TestContext.Current.CancellationToken);

        // assert
        Assert.Equal(AccentedText, actual);
    }

    [Fact]
    public async Task WhenWindows1252AccentComesLate_ThenReturnsTheWholeText() {
        // arrange
        var text = new string('a', 100_000) + "ação" + new string('b', 100);
        var path = WriteFile(text, Windows1252);

        // act
        var actual = await _sut.ReadAsync(path, TestContext.Current.CancellationToken);

        // assert
        Assert.Equal(text, actual);
    }

    [Fact]
    public async Task WhenFileIsEmpty_ThenReturnsEmptyText() {
        // arrange
        var path = WriteFile(string.Empty, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        // act
        var actual = await _sut.ReadAsync(path, TestContext.Current.CancellationToken);

        // assert
        Assert.Empty(actual);
    }

    [Fact]
    public async Task WhenFileIsOpenForWritingByAnother_ThenReturnsTheText() {
        // arrange
        var path = WriteFile(AccentedText, Encoding.UTF8);
        await using var writer = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.Read);

        // act
        var actual = await _sut.ReadAsync(path, TestContext.Current.CancellationToken);

        // assert
        Assert.Equal(AccentedText, actual);
    }

    [Fact]
    public async Task WhenFileIsLockedByAnother_ThenThrows() {
        // arrange
        var path = WriteFile(AccentedText, Encoding.UTF8);
        await using var owner = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);

        // act & assert
        await Assert.ThrowsAsync<IOException>(() => _sut.ReadAsync(path, TestContext.Current.CancellationToken));
    }

    private string WriteFile(string text, Encoding encoding) {
        var path = Path.Combine(_directory, "document.txt");

        File.WriteAllBytes(path, [.. encoding.Preamble, .. encoding.GetBytes(text)]);

        return path;
    }
}
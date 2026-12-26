namespace Nameless.InfoPhoenix.Web.Documents;

public sealed class RawDocumentFileTests : IDisposable {
    private readonly string _path = Path.GetTempFileName();

    public void Dispose() => File.Delete(_path);

    [Fact]
    public async Task ReadAsync_WhenTheFileChangedAfterItsDateWasRead_ThenTheCopyKeepsThatDate() {
        // arrange
        var listed = new DateTime(2001, 2, 3, 4, 5, 6, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(_path, listed);
        var file = new FileInfo(_path);
        _ = file.LastWriteTimeUtc; // as a listing of the folder does
        await File.WriteAllTextAsync(_path, "abacaxi", TestContext.Current.CancellationToken);

        // act
        var copy = await RawDocumentFile.ReadAsync(Guid.NewGuid(), file, TestContext.Current.CancellationToken);

        // assert
        Assert.Equal(listed, copy.FileModifiedAt);
    }

    [Theory]
    [InlineData("abacaxi")]
    [InlineData("")]
    public async Task WriteToAsync_ThenTheFileHasTheBytesAndTheDateOfTheCopy(string text) {
        // arrange
        var date = new DateTime(2001, 2, 3, 4, 5, 6, DateTimeKind.Utc);
        await File.WriteAllTextAsync(_path, text, TestContext.Current.CancellationToken);
        File.SetLastWriteTimeUtc(_path, date);
        var copy = await RawDocumentFile.ReadAsync(Guid.NewGuid(), new FileInfo(_path), TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(_path, "a longer text that must not remain", TestContext.Current.CancellationToken);

        // act
        await copy.WriteToAsync(_path, TestContext.Current.CancellationToken);

        // assert
        Assert.Equal(text, await File.ReadAllTextAsync(_path, TestContext.Current.CancellationToken));
        Assert.Equal(date, File.GetLastWriteTimeUtc(_path));
    }
}

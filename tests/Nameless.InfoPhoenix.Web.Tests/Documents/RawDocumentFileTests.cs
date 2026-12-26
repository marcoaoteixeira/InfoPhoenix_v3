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
}

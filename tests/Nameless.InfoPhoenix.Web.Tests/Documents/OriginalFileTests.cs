namespace Nameless.InfoPhoenix.Web.Documents;

public sealed class OriginalFileTests : IDisposable {
    private readonly string _path = Path.GetTempFileName();

    public void Dispose() => File.Delete(_path);

    [Fact]
    public void GetStatus_WhenTheFileIsAsIndexed_ThenUnchanged() {
        // arrange
        var document = IndexedNow();

        // act & assert
        Assert.Equal(OriginalFileStatus.Unchanged, OriginalFile.GetStatus(document));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)] // replaced by an older copy
    public void GetStatus_WhenTheWriteTimeDiffers_ThenChanged(int minutes) {
        // arrange
        var document = IndexedNow();
        File.SetLastWriteTimeUtc(_path, File.GetLastWriteTimeUtc(_path).AddMinutes(minutes));

        // act & assert
        Assert.Equal(OriginalFileStatus.Changed, OriginalFile.GetStatus(document));
    }

    [Fact]
    public void GetStatus_WhenTheFileIsGone_ThenMissing() {
        // arrange
        var document = IndexedNow();
        File.Delete(_path);

        // act & assert
        Assert.Equal(OriginalFileStatus.Missing, OriginalFile.GetStatus(document));
    }

    [Fact]
    public void GetStatus_WhenTheFolderIsGone_ThenMissing() {
        // arrange
        var document = IndexedNow();
        document.FilePath = Path.Combine(_path + "-gone", "note.txt");

        // act & assert
        Assert.Equal(OriginalFileStatus.Missing, OriginalFile.GetStatus(document));
    }

    private DocumentFile IndexedNow() => new() { FilePath = _path, FileModifiedAt = File.GetLastWriteTimeUtc(_path) };
}

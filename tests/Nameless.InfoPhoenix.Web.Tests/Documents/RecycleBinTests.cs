namespace Nameless.InfoPhoenix.Web.Documents;

// The only test that uses the real Recycle Bin: each run leaves one small file there. It never allows a deletion
// for good, so a file that Windows would not keep must stay.
public sealed class RecycleBinTests : IDisposable {
    private readonly string _folder = Directory.CreateTempSubdirectory("infophoenix-teste-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void WhenAFileWouldBeLostForGood_ThenItStays() {
        // arrange
        var sut = new RecycleBin();
        var normal = Write(_folder, "infophoenix-teste-lixeira.txt");
        var locked = Write(_folder, "infophoenix-teste-em-uso.txt");
        // Above 260 characters Windows has no Recycle Bin, and deletes for good without a word.
        var deep = Directory.CreateDirectory(Path.Combine(_folder, new string('a', 130), new string('b', 130))).FullName;
        var tooLong = Write(deep, "infophoenix-teste-caminho-longo.txt");

        // act & assert
        Assert.True(sut.Accepts(normal));
        Assert.True(File.Exists(normal));
        Assert.False(sut.Accepts(tooLong));
        Assert.Throws<IOException>(() => sut.Delete(tooLong, allowForGood: false));
        Assert.True(File.Exists(tooLong));

        using (new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None)) {
            Assert.True(sut.Accepts(locked)); // the preview must not take an open file for one without Recycle Bin
            Assert.Throws<IOException>(() => sut.Delete(locked, allowForGood: false));
        }

        Assert.True(File.Exists(locked));
        sut.Delete(normal, allowForGood: false);
        Assert.False(File.Exists(normal));
    }

    private static string Write(string folder, string name) {
        var path = Path.Combine(folder, name);
        File.WriteAllText(path, "InfoPhoenix: arquivo de teste.");

        return path;
    }
}

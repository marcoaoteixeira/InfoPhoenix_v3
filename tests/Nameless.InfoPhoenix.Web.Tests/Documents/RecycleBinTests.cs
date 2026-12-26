using System.Runtime.Versioning;
using System.Security.Principal;

namespace Nameless.InfoPhoenix.Web.Documents;

// The only test that uses the real Recycle Bin: each run leaves one small file there, two where Windows also takes the
// long path. It never allows a deletion for good, so a file that Windows would not keep must stay.
[SupportedOSPlatform("windows")]
public sealed class RecycleBinTests : IDisposable {
    private readonly RecycleBin _sut = new();
    private readonly string _folder = Directory.CreateTempSubdirectory("infophoenix-teste-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void WhenDeletingWithoutForGood_ThenTheFileStaysOrIsInTheRecycleBin() {
        // arrange
        var normal = Write(_folder, "infophoenix-teste-lixeira.infophoenix-teste");
        var locked = Write(_folder, "infophoenix-teste-em-uso.infophoenix-teste");
        // Above 260 characters some versions of Windows have no Recycle Bin, and delete for good without a word.
        var deep = Directory.CreateDirectory(Path.Combine(_folder, new string('a', 130), new string('b', 130))).FullName;
        var tooLong = Write(deep, "infophoenix-teste-caminho-longo.infophoenix-teste");

        // act & assert
        using (new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None)) {
            Assert.True(_sut.Accepts(locked)); // the preview must not take an open file for one without Recycle Bin
            Assert.Throws<IOException>(() => _sut.Delete(locked, allowForGood: false));
        }

        Assert.True(File.Exists(locked));

        // Windows decides about the long path; either way it must not be lost.
        if (_sut.Accepts(tooLong)) {
            AssertDeletedToTheRecycleBin(tooLong);
        } else {
            Assert.Throws<IOException>(() => _sut.Delete(tooLong, allowForGood: false));
            Assert.True(File.Exists(tooLong));
        }

        Assert.True(_sut.Accepts(normal));
        Assert.True(File.Exists(normal));
        AssertDeletedToTheRecycleBin(normal);
    }

    // Looks in the Recycle Bin itself: a deleted file is there as "$R..." with the extension it had.
    private void AssertDeletedToTheRecycleBin(string path) {
        var text = File.ReadAllText(path);
        var recycleBin = Path.Combine(Path.GetPathRoot(path)!, "$Recycle.Bin", WindowsIdentity.GetCurrent().User!.Value);

        _sut.Delete(path, allowForGood: false);

        Assert.False(File.Exists(path));
        Assert.True(Directory.GetFiles(recycleBin, "$R*.infophoenix-teste").Any(file => File.ReadAllText(file) == text),
                    $"'{path}' is not in the Recycle Bin, though Delete did not say so.");
    }

    // With a text of its own, to be found again.
    private static string Write(string folder, string name) {
        var path = Path.Combine(folder, name);
        File.WriteAllText(path, $"InfoPhoenix: arquivo de teste {Guid.NewGuid()}.");

        return path;
    }
}

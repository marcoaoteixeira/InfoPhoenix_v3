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

    // Looks in the Recycle Bin itself. A deleted file is a "$R..." there, whose name and extension Windows chooses (it can
    // be the short one), so it is found by its size and text.
    private void AssertDeletedToTheRecycleBin(string path) {
        var text = File.ReadAllText(path);
        var length = new FileInfo(path).Length;
        var recycleBin = new DirectoryInfo(Path.Combine(Path.GetPathRoot(path)!, "$Recycle.Bin", WindowsIdentity.GetCurrent().User!.Value));

        _sut.Delete(path, allowForGood: false);

        Assert.False(File.Exists(path));
        // Only a file of exactly this size is read: any other is not the one.
        var isThere = recycleBin.GetFiles("$R*").Any(file => file.Length == length && File.ReadAllText(file.FullName) == text);
        // Names and sizes only: the Recycle Bin is the user's.
        var lately = recycleBin.GetFiles("$*")
                               .Where(file => file.LastWriteTimeUtc > DateTime.UtcNow.AddMinutes(-1))
                               .Select(file => $"{file.Name} ({file.Length} bytes)");

        Assert.True(isThere, $"'{path}' ({length} bytes) is not in the Recycle Bin, though Delete returned, so PostDeleteItem "
                             + $"gave an item. Made there in the last minute: {string.Join(", ", lately)}");
    }

    // With a text of its own, to be found again.
    private static string Write(string folder, string name) {
        var path = Path.Combine(folder, name);
        File.WriteAllText(path, $"InfoPhoenix: arquivo de teste {Guid.NewGuid()}.");

        return path;
    }
}

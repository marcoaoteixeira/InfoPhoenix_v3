using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;

namespace Nameless.InfoPhoenix.Web.Documents;

public sealed partial class WordApplicationTests : IDisposable {
    private const int ShowMinimizedWithoutFocus = 7;

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "InfoPhoenix.Tests", Guid.NewGuid().ToString("N"));
    private readonly WordApplication _sut = new();

    public WordApplicationTests() {
        Assert.SkipUnless(OperatingSystem.IsWindows() && Type.GetTypeFromProgID("Word.Application") is not null, "Microsoft Word is not installed.");
        Directory.CreateDirectory(_directory);
    }

    public void Dispose() {
        _sut.Dispose();

        if (Directory.Exists(_directory)) {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Theory]
    [InlineData("proverbs.doc")]
    [InlineData("proverbs.rtf")]
    public void WhenReadingASample_ThenHasTheWordsOfItsTextVersion(string fileName) {
        // act
        var actual = _sut.Read(CopySample("proverbs", fileName));

        // assert
        Assert.Equal(Words(File.ReadAllText(SamplePath("proverbs", "proverbs.txt"))), Words(actual));
    }

    [Fact]
    public void WhenTheTextHasAccents_ThenTheyAreKept() {
        // act
        var actual = _sut.Read(CopySample("stories", "Horror.rtf"));

        // assert
        Assert.Contains("No coração da floresta proibida", actual, StringComparison.Ordinal);
    }

    [Fact]
    public void WhenAFileCannotBeRead_ThenThrowsAndTheNextOneIsReadByTheSameWord() {
        // arrange
        var good = CopySample("proverbs", "proverbs.doc");
        var truncated = Path.Combine(_directory, "truncated.doc");
        File.WriteAllBytes(truncated, File.ReadAllBytes(good)[..12_000]);
        var garbage = Path.Combine(_directory, "garbage.rtf");
        var bytes = new byte[20_000];
        new Random(1).NextBytes(bytes);
        File.WriteAllBytes(garbage, bytes);
        _sut.Read(good);
        var processId = _sut.ProcessId;

        // act & assert
        Assert.ThrowsAny<Exception>(() => _sut.Read(truncated));
        Assert.ThrowsAny<Exception>(() => _sut.Read(garbage));

        using (new FileStream(good, FileMode.Open, FileAccess.Read, FileShare.None)) {
            Assert.ThrowsAny<Exception>(() => _sut.Read(good));
        }

        Assert.NotEmpty(_sut.Read(good));
        Assert.Equal(processId, _sut.ProcessId);

        // No file is still in use, not even the ones that failed.
        Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public void WhenClosed_ThenItsProcessEndsAndTheNextReadStartsAnother() {
        // arrange
        var path = CopySample("proverbs", "proverbs.rtf");
        _sut.Read(path);
        using var first = Process.GetProcessById(_sut.ProcessId!.Value);

        // act
        _sut.Close();

        // assert
        Assert.True(first.HasExited);
        Assert.Null(_sut.ProcessId);
        Assert.NotEmpty(_sut.Read(path));
    }

    [Fact]
    public async Task WhenUsedByTheApp_ThenBothTypesShareOneWordAndClosingTheReadersEndsIt() {
        // arrange
        await using var factory = new InfoPhoenixWebFactory();
        var readers = factory.Services.GetRequiredService<DocumentReaders>();
        var word = factory.Services.GetRequiredService<WordApplication>();
        var doc = CopySample("proverbs", "proverbs.doc");
        var rtf = CopySample("proverbs", "proverbs.rtf");

        // act
        await readers.Find(doc)!.ReadAsync(doc, TestContext.Current.CancellationToken);
        var first = word.ProcessId;
        await readers.Find(rtf)!.ReadAsync(rtf, TestContext.Current.CancellationToken);
        var second = word.ProcessId;

        // assert
        Assert.NotNull(first);
        Assert.Equal(first, second);
        using var process = Process.GetProcessById(first.Value);
        readers.Close();
        Assert.True(process.HasExited);
    }

    [Fact]
    public void WhenTheWebDies_ThenWordEndsToo() {
        // arrange
        _sut.Read(CopySample("proverbs", "proverbs.rtf"));
        using var process = Process.GetProcessById(_sut.ProcessId!.Value);

        // act: what Windows does with the handles of a dead process
        _sut.Job!.Dispose();

        // assert
        Assert.True(process.WaitForExit(TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public void WhenTheUserOpensADocumentInIt_ThenThatWordIsLeftToTheUser() {
        // arrange
        var path = CopySample("proverbs", "proverbs.rtf");
        _sut.Read(path);
        using var users = Process.GetProcessById(_sut.ProcessId!.Value);

        try {
            ShowWindowOf(users);

            // act
            _sut.Read(path);
            var next = _sut.ProcessId;
            _sut.Close();

            // assert
            Assert.NotEqual(users.Id, next);
            Assert.False(users.WaitForExit(TimeSpan.FromSeconds(1)));
        }
        finally {
            users.Kill();
        }
    }

    // As Word does when Windows opens a document in it.
    private static void ShowWindowOf(Process word) {
        EnumWindows((window, parameter) => {
            var name = new char[16];
            var length = GetClassName(window, name, name.Length);
            _ = GetWindowThreadProcessId(window, out var processId);

            if (processId == word.Id && new string(name, 0, length) == "OpusApp") {
                ShowWindow(window, ShowMinimizedWithoutFocus);
            }

            return true;
        }, IntPtr.Zero);

        Assert.True(SpinWait.SpinUntil(() => {
            word.Refresh();

            return word.MainWindowHandle != IntPtr.Zero;
        }, TimeSpan.FromSeconds(5)));
    }

    private static HashSet<string> Words(string text) {
        return [.. Word().Matches(text).Select(match => match.Value)];
    }

    private string CopySample(string folder, string fileName) {
        var path = Path.Combine(_directory, fileName);
        File.Copy(SamplePath(folder, fileName), path);

        return path;
    }

    private static string SamplePath(string folder, string fileName) {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (!File.Exists(Path.Combine(directory!.FullName, "InfoPhoenix_v3.slnx"))) {
            directory = directory.Parent;
        }

        return Path.Combine(directory.FullName, "resources", "sample_docs", folder, fileName);
    }

    [GeneratedRegex(@"\w+")]
    private static partial Regex Word();

    private delegate bool WindowCallback(IntPtr window, IntPtr parameter);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(WindowCallback callback, IntPtr parameter);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr window, [Out] char[] name, int size);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out int processId);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr window, int command);
}

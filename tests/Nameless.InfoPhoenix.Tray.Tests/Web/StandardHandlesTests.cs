using System.Runtime.InteropServices;

namespace Nameless.InfoPhoenix.Tray.Web;

/// <summary>
///     Not in parallel with other tests: the standard handles belong to the whole process.
/// </summary>
[CollectionDefinition(nameof(StandardHandlesTests), DisableParallelization = true)]
[Collection(nameof(StandardHandlesTests))]
public class StandardHandlesTests {
    private const int StandardInput = -10;
    private const int StandardError = -12;
    private const int ErrorNotSupported = 50;
    private const uint SameAccess = 2;

    private static readonly IntPtr CurrentProcess = new(-1);

    [Theory]
    [InlineData(StandardInput)]
    [InlineData(StandardError)]
    public async Task GetUrlAsync_WhenAStandardHandleOfTheTrayIsUnusable_ThenStartsTheWeb(int standardHandle) {
        // arrange
        using var fake = new FakeWeb("echo INFOPHOENIX_URL=http://127.0.0.1:1234", FakeWeb.Wait);
        using var webProcess = new WebProcess(fake.ExecutablePath);
        var original = GetStdHandle(standardHandle);
        SetStdHandle(standardHandle, FindUnusableHandle());

        try {
            // act
            var url = await webProcess.GetUrlAsync();

            // assert
            Assert.Equal("http://127.0.0.1:1234", url);
        }
        finally {
            SetStdHandle(standardHandle, original);
        }
    }

    // Every process has some handles that Windows refuses to duplicate.
    private static IntPtr FindUnusableHandle() {
        for (var handle = 4; handle < 0x10000; handle += 4) {
            if (DuplicateHandle(CurrentProcess, handle, CurrentProcess, out var copy, 0, inherit: false, SameAccess)) {
                CloseHandle(copy);
            }
            else if (Marshal.GetLastPInvokeError() == ErrorNotSupported) {
                return handle;
            }
        }

        throw new InvalidOperationException("No handle that cannot be duplicated was found.");
    }

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetStdHandle(int type);

    [DllImport("kernel32.dll")]
    private static extern bool SetStdHandle(int type, IntPtr handle);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DuplicateHandle(IntPtr sourceProcess, IntPtr source, IntPtr targetProcess, out IntPtr target,
                                               uint access, bool inherit, uint options);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);
}

using System.ComponentModel;
using System.Diagnostics;

namespace Nameless.InfoPhoenix.App.Web;

public class WebProcessTests {
    private const string PrintUrl = "echo INFOPHOENIX_URL=http://127.0.0.1:1234";

    [Fact]
    public async Task GetUrlAsync_WhenWebReportsItsUrl_ThenReturnsItAndIgnoresOtherLines() {
        // arrange
        using var fake = new FakeWeb("echo noise", "echo INFOPHOENIX_URL=%CD%^|%*", FakeWeb.Wait);
        using var webProcess = new WebProcess(fake.ExecutablePath);

        // act
        var url = await webProcess.GetUrlAsync();

        // assert: the echoed value shows the working directory and the arguments the fake received
        Assert.Equal($"{fake.Folder}|--urls http://127.0.0.1:0", url);
    }

    [Fact]
    public async Task GetUrlAsync_WhenWebIsStartingOrRunning_ThenStartsItOnlyOnce() {
        // arrange
        using var fake = new FakeWeb(PrintUrl, FakeWeb.Wait);
        using var webProcess = new WebProcess(fake.ExecutablePath);

        // act
        var first = webProcess.GetUrlAsync();
        var second = webProcess.GetUrlAsync();
        var urls = await Task.WhenAll(first, second);
        var third = await webProcess.GetUrlAsync();

        // assert
        Assert.Equal(["http://127.0.0.1:1234", "http://127.0.0.1:1234"], urls);
        Assert.Equal("http://127.0.0.1:1234", third);
        Assert.Equal(1, fake.Starts);
    }

    [Fact]
    public async Task GetUrlAsync_WhenWebHasExited_ThenStartsItAgain() {
        // arrange
        using var fake = new FakeWeb(PrintUrl);
        using var webProcess = new WebProcess(fake.ExecutablePath);
        await webProcess.GetUrlAsync();

        // act: the fake may take a moment to exit
        var elapsed = Stopwatch.StartNew();

        do {
            await webProcess.GetUrlAsync();
        } while (fake.Starts < 2 && elapsed.Elapsed < TimeSpan.FromSeconds(10));

        // assert
        Assert.Equal(2, fake.Starts);
    }

    [Fact]
    public async Task GetUrlAsync_WhenWebExitsWithoutUrl_ThenFailsAndTheNextCallStartsItAgain() {
        // arrange
        using var fake = new FakeWeb("exit /b 1");
        using var webProcess = new WebProcess(fake.ExecutablePath);

        // act & assert
        await Assert.ThrowsAsync<InvalidOperationException>(webProcess.GetUrlAsync);
        await Assert.ThrowsAsync<InvalidOperationException>(webProcess.GetUrlAsync);
        Assert.Equal(2, fake.Starts);
    }

    [Fact]
    public async Task GetUrlAsync_WhenExecutableDoesNotExist_ThenFails() {
        // arrange
        using var webProcess = new WebProcess(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "web.exe"));

        // act & assert
        await Assert.ThrowsAsync<Win32Exception>(webProcess.GetUrlAsync);
        await Assert.ThrowsAsync<Win32Exception>(webProcess.GetUrlAsync);
    }

    [Fact]
    public async Task GetUrlAsync_WhenUrlDoesNotArriveInTime_ThenKillsTheWebAndTheNextCallStartsItAgain() {
        // arrange: the fake leaves a marker behind if it is still alive after about three seconds
        using var fake = new FakeWeb("ping -n 4 127.0.0.1 >nul", "echo alive>\"%~dp0alive\"", FakeWeb.Wait);
        using var webProcess = new WebProcess(fake.ExecutablePath, TimeSpan.FromSeconds(1));

        // act & assert
        await Assert.ThrowsAsync<TimeoutException>(webProcess.GetUrlAsync);
        await Task.Delay(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);
        Assert.False(File.Exists(Path.Combine(fake.Folder, "alive")));

        await Assert.ThrowsAsync<TimeoutException>(webProcess.GetUrlAsync);
        Assert.Equal(2, fake.Starts);
    }

    [Fact]
    public async Task GetUrlAsync_WhenWebKeepsWritingAfterTheUrl_ThenItIsNeverBlocked() {
        // arrange: far more output than a pipe buffers
        using var fake = new FakeWeb(PrintUrl,
                                     "for /L %%i in (1,1,3000) do echo log line %%i",
                                     "echo done>\"%~dp0done\"",
                                     FakeWeb.Wait);
        using var webProcess = new WebProcess(fake.ExecutablePath);

        // act
        await webProcess.GetUrlAsync();

        var done = Path.Combine(fake.Folder, "done");
        var elapsed = Stopwatch.StartNew();

        while (!File.Exists(done) && elapsed.Elapsed < TimeSpan.FromSeconds(10)) {
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }

        // assert
        Assert.True(File.Exists(done));
    }
}

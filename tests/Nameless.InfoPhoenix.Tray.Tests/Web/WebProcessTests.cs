using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;

namespace Nameless.InfoPhoenix.Tray.Web;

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
    public async Task GetUrlAsync_WhenWebExitsWithoutUrl_ThenTheMessageHasTheExitCode() {
        // arrange
        using var fake = new FakeWeb("exit /b 3");
        using var webProcess = new WebProcess(fake.ExecutablePath);

        // act
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(webProcess.GetUrlAsync);

        // assert
        Assert.Contains("0x00000003", exception.Message, StringComparison.Ordinal);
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
        // arrange: the fake holds a file open for as long as it is alive
        using var fake = new FakeWeb($"{FakeWeb.Wait} 9>\"%~dp0running\"");
        using var webProcess = new WebProcess(fake.ExecutablePath, TimeSpan.FromSeconds(1));

        // act & assert
        await Assert.ThrowsAsync<TimeoutException>(webProcess.GetUrlAsync);
        await AssertReleasedAsync(Path.Combine(fake.Folder, "running"));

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

    [Fact]
    public async Task StopAsync_WhenTheWebAccepts_ThenSendsTheKeyAndWaitsForItToExit() {
        // arrange
        using var stub = new HttpStub();
        using var fake = new FakeWeb($"echo INFOPHOENIX_URL={stub.Url}",
                                     "ping -n 3 127.0.0.1 >nul",
                                     "echo done>\"%~dp0exited\"");
        using var webProcess = new WebProcess(fake.ExecutablePath);
        await webProcess.GetUrlAsync();
        var request = stub.RespondAsync("202 Accepted");

        // act
        await webProcess.StopAsync();

        // assert: the file is only there if the fake was not killed
        Assert.True(File.Exists(Path.Combine(fake.Folder, "exited")));
        Assert.StartsWith("POST /api/control/shutdown HTTP/1.1\n", await request, StringComparison.Ordinal);
        Assert.Matches("\nAuthorization: Bearer [0-9A-F]{64}(\n|$)", await request);
    }

    [Fact]
    public async Task StopAsync_WhenTheWebDoesNotAnswerInTime_ThenKillsIt() {
        // arrange
        using var stub = new HttpStub();
        using var fake = new FakeWeb(FakeWeb.Serve(stub.Url));
        using var webProcess = new WebProcess(fake.ExecutablePath, stopTimeout: TimeSpan.FromSeconds(1));
        await webProcess.GetUrlAsync();

        // act & assert
        await Assert.ThrowsAnyAsync<OperationCanceledException>(webProcess.StopAsync);
        await AssertReleasedAsync(Path.Combine(fake.Folder, "running"));
    }

    [Fact]
    public async Task StopAsync_WhenTheWebRejectsTheCall_ThenKillsIt() {
        // arrange: an older Web has no control endpoint
        using var stub = new HttpStub();
        using var fake = new FakeWeb(FakeWeb.Serve(stub.Url));
        using var webProcess = new WebProcess(fake.ExecutablePath);
        await webProcess.GetUrlAsync();
        var request = stub.RespondAsync("404 Not Found");

        // act & assert
        await Assert.ThrowsAsync<HttpRequestException>(webProcess.StopAsync);
        await AssertReleasedAsync(Path.Combine(fake.Folder, "running"));
        await request;
    }

    [Fact]
    public async Task StopAsync_WhenTheWebHasAlreadyExited_ThenDoesNothing() {
        // arrange
        using var fake = new FakeWeb(PrintUrl);
        using var webProcess = new WebProcess(fake.ExecutablePath);
        await webProcess.GetUrlAsync();
        var process = (Process)typeof(WebProcess).GetField("_process", BindingFlags.Instance | BindingFlags.NonPublic)!
                                                 .GetValue(webProcess)!;
        await process.WaitForExitAsync(TestContext.Current.CancellationToken)
                     .WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // act
        var exception = await Record.ExceptionAsync(webProcess.StopAsync);

        // assert
        Assert.Null(exception);
    }

    [Fact]
    public async Task IsRunning_FromTheStartUntilTheStop() {
        // arrange: nothing listens on port 1, so the stop kills the fake
        using var fake = new FakeWeb("echo INFOPHOENIX_URL=http://127.0.0.1:1", FakeWeb.Wait);
        using var webProcess = new WebProcess(fake.ExecutablePath);
        var neverStarted = webProcess.IsRunning;

        // act
        var start = webProcess.GetUrlAsync();
        var starting = webProcess.IsRunning;
        await start;
        var running = webProcess.IsRunning;
        await Assert.ThrowsAsync<HttpRequestException>(webProcess.StopAsync);

        // assert
        Assert.False(neverStarted);
        Assert.True(starting);
        Assert.True(running);
        Assert.False(webProcess.IsRunning);
    }

    [Fact]
    public async Task IsRunning_WhenTheWebExitedByItself_ThenIsFalse() {
        // arrange
        using var fake = new FakeWeb(PrintUrl);
        using var webProcess = new WebProcess(fake.ExecutablePath);
        await webProcess.GetUrlAsync();

        // act: the fake may take a moment to exit
        var elapsed = Stopwatch.StartNew();

        while (webProcess.IsRunning && elapsed.Elapsed < TimeSpan.FromSeconds(10)) {
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        // assert
        Assert.False(webProcess.IsRunning);
    }

    // Waits for the file to be closed: child processes of a killed fake may take a moment to die.
    internal static async Task AssertReleasedAsync(string path) {
        Assert.True(File.Exists(path), "The fake never opened the file.");

        var elapsed = Stopwatch.StartNew();

        while (true) {
            try {
                await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);

                return;
            }
            catch (IOException) when (elapsed.Elapsed < TimeSpan.FromSeconds(10)) {
                await Task.Delay(50, TestContext.Current.CancellationToken);
            }
        }
    }
}

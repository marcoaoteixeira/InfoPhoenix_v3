using System.Diagnostics;

namespace Nameless.InfoPhoenix.Web.Documents;

public sealed class KillOnCloseJobTests : IDisposable {
    private readonly Process _process = Process.Start(new ProcessStartInfo("ping", "-n 60 127.0.0.1") { CreateNoWindow = true })!;

    public void Dispose() {
        _process.Kill();
        _process.Dispose();
    }

    [Fact]
    public void WhenDisposed_ThenTheProcessEnds() {
        // arrange
        var sut = new KillOnCloseJob(_process);

        // act
        sut.Dispose();

        // assert
        Assert.True(_process.WaitForExit(TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public void WhenLetGo_ThenTheProcessLivesOn() {
        // arrange
        var sut = new KillOnCloseJob(_process);

        // act
        sut.LetGo();
        sut.Dispose();

        // assert
        Assert.False(_process.WaitForExit(TimeSpan.FromSeconds(1)));
    }
}

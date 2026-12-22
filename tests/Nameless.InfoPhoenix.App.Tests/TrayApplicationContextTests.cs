using Nameless.InfoPhoenix.App.Tray;

namespace Nameless.InfoPhoenix.App;

public class TrayApplicationContextTests {
    [Fact]
    public void WhenCreated_ThenLoadsEmbeddedIconWithoutThrowing() {
        // arrange & act
        var exception = Record.Exception(() => {
            using var context = new TrayApplicationContext();
        });

        // assert
        Assert.Null(exception);
    }
}

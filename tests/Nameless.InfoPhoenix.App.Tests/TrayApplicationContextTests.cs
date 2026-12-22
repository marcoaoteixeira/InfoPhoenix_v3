using System.Reflection;
using Nameless.InfoPhoenix.App.Tray;

namespace Nameless.InfoPhoenix.App;

public class TrayApplicationContextTests {
    [Fact]
    public void WhenCreated_ThenLoadsEmbeddedIconWithoutThrowing() {
        // arrange & act
        var exception = Record.Exception(() => {
            using var context = new TrayApplicationContext("web.exe");
        });

        // assert
        Assert.Null(exception);
    }

    [Fact]
    public void WhenCreated_ThenMenuOffersToOpenTheWebAndToExit() {
        // arrange
        using var context = new TrayApplicationContext("web.exe");

        // act
        var notifyIcon = (NotifyIcon)typeof(TrayApplicationContext)
                                     .GetField("_notifyIcon", BindingFlags.Instance | BindingFlags.NonPublic)!
                                     .GetValue(context)!;
        var items = notifyIcon.ContextMenuStrip!.Items.Cast<ToolStripItem>().ToArray();

        // assert
        Assert.Collection(items,
                          item => Assert.Equal("Abrir InfoPhoenix", item.Text),
                          item => Assert.IsType<ToolStripSeparator>(item),
                          item => Assert.Equal("Exit", item.Text));
    }
}

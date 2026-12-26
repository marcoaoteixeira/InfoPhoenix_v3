using System.Text.Json;
using System.Xml.Linq;

namespace Nameless.InfoPhoenix.Tray;

public class ToolVersionTests {
    // vpk only logs a warning when its version is not the one of the package in the Tray.
    [Fact]
    public void Vpk_ThenHasTheVersionOfTheVelopackPackage() {
        // arrange
        var root = new DirectoryInfo(AppContext.BaseDirectory);

        while (!File.Exists(Path.Combine(root.FullName, "InfoPhoenix.slnx"))) {
            root = root.Parent ?? throw new InvalidOperationException("Solution folder not found.");
        }

        using var tools = JsonDocument.Parse(
            File.ReadAllText(Path.Combine(root.FullName, ".config", "dotnet-tools.json")));
        var packages = XDocument.Load(Path.Combine(root.FullName, "Directory.Packages.props"));

        // act: both lookups throw when the entry is missing.
        var tool = tools.RootElement.GetProperty("tools").GetProperty("vpk").GetProperty("version").GetString();
        var package = packages.Descendants("PackageVersion")
                              .Single(element => (string?)element.Attribute("Include") == "Velopack")
                              .Attribute("Version")?.Value;

        // assert
        Assert.NotNull(package);
        Assert.Equal(package, tool);
    }
}

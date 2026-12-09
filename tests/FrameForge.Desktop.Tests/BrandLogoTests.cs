using System.Xml.Linq;

namespace FrameForge.Desktop.Tests;

public sealed class BrandLogoTests
{
    [Theory]
    [InlineData("FrameForgeLogoDark.svg")]
    [InlineData("FrameForgeLogoLight.svg")]
    [InlineData("FrameForgeMark.svg")]
    public void BrandAssetSources_AreValidFrameForgeSvgs(string fileName)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "brand-assets", fileName);
        using var stream = File.OpenRead(path);
        var document = XDocument.Load(stream);

        Assert.Equal("svg", document.Root?.Name.LocalName);
        Assert.Equal(
            "FrameForge",
            document.Root?.Element(XName.Get("title", "http://www.w3.org/2000/svg"))?.Value);
    }

    [Fact]
    public void HeaderUsesTheThemeSelectedSvgLogoResource()
    {
        var directory = Path.Combine(AppContext.BaseDirectory, "brand-assets");
        var window = File.ReadAllText(Path.Combine(directory, "MainWindow.axaml"));
        var theme = File.ReadAllText(Path.Combine(directory, "FrameForgeTheme.axaml"));

        Assert.Contains("Path=\"{DynamicResource FrameForgeLogoPath}\"", window, StringComparison.Ordinal);
        Assert.Contains("/Assets/FrameForgeLogoDark.svg", theme, StringComparison.Ordinal);
        Assert.Contains("/Assets/FrameForgeLogoLight.svg", theme, StringComparison.Ordinal);
    }
}

using System.Buffers.Binary;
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

    [Fact]
    public void HeaderSearchOpensThePaletteInsteadOfSearchingTheCatalogDirectly()
    {
        var window = File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory, "brand-assets", "MainWindow.axaml"));

        Assert.Contains("Command=\"{Binding OpenPaletteCommand}\"", window, StringComparison.Ordinal);
        Assert.Contains("Rechercher un framework, une action…", window, StringComparison.Ordinal);
        Assert.DoesNotContain("CatalogScreen.SearchQuery", window, StringComparison.Ordinal);
        Assert.DoesNotContain("HandleGlobalSearchKeyDown", window, StringComparison.Ordinal);
    }

    [Fact]
    public void MainContentScrollsToTheTopWhenTheCurrentPageChanges()
    {
        var directory = Path.Combine(AppContext.BaseDirectory, "brand-assets");
        var window = File.ReadAllText(Path.Combine(directory, "MainWindow.axaml"));
        var codeBehind = File.ReadAllText(Path.Combine(directory, "MainWindow.axaml.cs"));

        Assert.Contains("x:Name=\"ContentScrollViewer\"", window, StringComparison.Ordinal);
        Assert.Contains("nameof(MainWindowViewModel.CurrentPage)", codeBehind, StringComparison.Ordinal);
        Assert.Contains("ContentScrollViewer.Offset = new Vector(0, 0)", codeBehind, StringComparison.Ordinal);
    }

    [Fact]
    public void MainWindowLoadsAnAppIconRenderedFromTheBrandMark()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "brand-assets", "FrameForgeAppIcon.png");
        var bytes = File.ReadAllBytes(path);
        var mainWindow = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "brand-assets", "MainWindow.axaml.cs"));

        Assert.Equal(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, bytes[..8]);
        Assert.Equal(256, BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16, 4)));
        Assert.Equal(256, BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20, 4)));
        Assert.Contains("Assets/FrameForgeAppIcon.png", mainWindow, StringComparison.Ordinal);
    }

    [Fact]
    public void MainWindowComposesEveryExistingScreenAsASeparateView()
    {
        var directory = Path.Combine(AppContext.BaseDirectory, "brand-assets");
        var window = File.ReadAllText(Path.Combine(directory, "MainWindow.axaml"));
        var screens = new[]
        {
            "Home",
            "Projects",
            "Description",
            "Catalog",
            "FrameworkDetail",
            "Compare",
            "NewProject"
        };

        foreach (var screen in screens)
        {
            Assert.Contains($"<views:{screen}View", window, StringComparison.Ordinal);
            Assert.True(File.Exists(Path.Combine(directory, "views", $"{screen}View.axaml")));
        }
    }
}

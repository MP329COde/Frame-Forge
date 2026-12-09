using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using FrameForge.Desktop.Design;

namespace FrameForge.Desktop.Tests;

public sealed class FrameForgeThemeTests
{
    [Theory]
    [InlineData("Dark", "#FF646B79", "#FF6C7384", "#FF0F1115", "#FF5AA9FF", "#FFFFFFFF")]
    [InlineData("Light", "#FF9A9FA9", "#FF868B97", "#FF0F1115", "#FF1F6FD1", "#FF15171C")]
    [InlineData("HighContrast", "#FF8B93A1", "#FFB4BBC8", "#FF000000", "#FF5AA9FF", "#FFFFFFFF")]
    public void ThemeResourcesResolveForEachVariant(
        string variantName, string disabled, string border, string onBrand, string info, string hover)
    {
        var app = new App();
        app.Initialize();
        var variant = variantName switch
        {
            "Dark" => ThemeVariant.Dark,
            "Light" => ThemeVariant.Light,
            _ => FrameForgeThemeVariants.HighContrast
        };

        AssertBrush(app, variant, "DisabledTextBrush", disabled);
        AssertBrush(app, variant, "StrongBorderBrush", border);
        AssertBrush(app, variant, "AccentTextBrush", onBrand);
        AssertBrush(app, variant, "InfoBrush", info);
        AssertBrush(app, variant, "FocusRingBrush", info);
        AssertBrush(app, variant, "StateHoverBrush", hover);
        Assert.True(app.Resources.TryGetResource("StateHoverBrush", variant, out var hoverBrush));
        Assert.Equal(0.05, Assert.IsType<SolidColorBrush>(hoverBrush).Opacity);
        Assert.True(app.Resources.TryGetResource("DangerBackgroundBrush", variant, out var dangerBackground));
        Assert.IsType<SolidColorBrush>(dangerBackground);
        Assert.True(app.Resources.TryGetResource("SyntaxCommentBrush", variant, out var syntaxComment));
        Assert.IsType<SolidColorBrush>(syntaxComment);
    }

    [Fact]
    public void NavigationAndPrimaryTextColorsMeetAaOnTheirBackgrounds()
    {
        var app = new App();
        app.Initialize();
        foreach (var variant in new[] { ThemeVariant.Dark, ThemeVariant.Light, FrameForgeThemeVariants.HighContrast })
        {
            AssertContrast(app, variant, "BrandTextBrush", "RaisedSurfaceBrush");
            AssertContrast(app, variant, "AccentTextBrush", "AccentBrush");
            AssertContrast(app, variant, "TextBrush", "BackgroundBrush");
            AssertContrast(app, variant, "MutedTextBrush", "RaisedSurfaceBrush");
            AssertContrast(app, variant, "InfoBrush", "RaisedSurfaceBrush");
            AssertContrast(app, variant, "StrongBorderBrush", "RaisedSurfaceBrush", 3);
            AssertContrast(app, variant, "FocusRingBrush", "RaisedSurfaceBrush", 3);
        }
    }

    private static void AssertContrast(App app, ThemeVariant variant, string foreground, string background,
        double minimum = 4.5)
    {
        Assert.True(app.Resources.TryGetResource(foreground, variant, out var foregroundValue));
        Assert.True(app.Resources.TryGetResource(background, variant, out var backgroundValue));
        var first = Luminance(Assert.IsType<SolidColorBrush>(foregroundValue).Color);
        var second = Luminance(Assert.IsType<SolidColorBrush>(backgroundValue).Color);
        Assert.True((Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05) >= minimum,
            $"{foreground} sur {background} ({variant})");
    }

    private static double Luminance(Color color)
    {
        static double Linear(byte channel)
        {
            var value = channel / 255d;
            return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Linear(color.R)) + (0.7152 * Linear(color.G)) + (0.0722 * Linear(color.B));
    }

    [Fact]
    public void DimensionAndTypographyResourcesResolve()
    {
        var app = new App();
        app.Initialize();

        Assert.True(app.Resources.TryGetResource("HeaderHeight", ThemeVariant.Dark, out var headerHeight));
        Assert.Equal(48d, headerHeight);
        Assert.True(app.Resources.TryGetResource("StatusBarHeight", ThemeVariant.Dark, out var statusBarHeight));
        Assert.Equal(28d, statusBarHeight);
        Assert.True(app.Resources.TryGetResource("GridHeaderRow", ThemeVariant.Dark, out var headerRow));
        Assert.Equal(new GridLength(48), Assert.IsType<GridLength>(headerRow));
        Assert.True(app.Resources.TryGetResource("GridStatusRow", ThemeVariant.Dark, out var statusRow));
        Assert.Equal(new GridLength(28), Assert.IsType<GridLength>(statusRow));

        Assert.True(app.Resources.TryGetResource("Space64", ThemeVariant.Dark, out var spacing));
        Assert.Equal(new Thickness(64), spacing);
        Assert.True(app.Resources.TryGetResource("SidebarWidthCollapsed", ThemeVariant.Dark, out var width));
        Assert.Equal(48d, width);
        Assert.True(app.Resources.TryGetResource("ControlMedium", ThemeVariant.Dark, out var height));
        Assert.Equal(32d, height);
        Assert.True(app.Resources.TryGetResource("RadiusLarge", ThemeVariant.Dark, out var radius));
        Assert.Equal(new CornerRadius(14), radius);
        Assert.True(app.Resources.TryGetResource("CodeFontFamily", ThemeVariant.Dark, out var font));
        Assert.Contains("JetBrains Mono", Assert.IsType<FontFamily>(font).Name);
    }

    private static void AssertBrush(App app, ThemeVariant variant, string key, string expected)
    {
        Assert.True(app.Resources.TryGetResource(key, variant, out var value), key);
        Assert.Equal(Color.Parse(expected), Assert.IsType<SolidColorBrush>(value).Color);
    }
}

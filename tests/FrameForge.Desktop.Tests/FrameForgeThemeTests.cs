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

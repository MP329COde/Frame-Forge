using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using FrameForge.Core;
using FrameForge.Desktop.Design;
using FrameForge.Desktop.ViewModels;

namespace FrameForge.Desktop.Tests;

[Collection("Avalonia UI")]
public sealed class FrameForgeThemeTests
{
    [Theory]
    [InlineData("Dark", "#FF7C7769", "#FF8B867B", "#FF141311", "#FF86B6EE", "#FF9CC7FF", "#FFFFFFFF")]
    [InlineData("Light", "#FF7C7567", "#FF7C7567", "#FFFFFFFF", "#FF1C5DA6", "#FF1C5DA6", "#FF15171C")]
    [InlineData("HighContrast", "#FF9A968C", "#FFC9C5BB", "#FF000000", "#FF9CC7FF", "#FFFFFFFF", "#FFFFFFFF")]
    public void ThemeResourcesResolveForEachVariant(
        string variantName, string disabled, string border, string onBrand, string info, string focus, string hover)
    {
        UiTestApplication.OnUiThread(app =>
        {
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
            AssertBrush(app, variant, "FocusRingBrush", focus);
            AssertBrush(app, variant, "StateHoverBrush", hover);
            Assert.True(app.Resources.TryGetResource("StateHoverBrush", variant, out var hoverBrush));
            Assert.Equal(0.05, Assert.IsType<SolidColorBrush>(hoverBrush).Opacity);
            Assert.True(app.Resources.TryGetResource("DangerBackgroundBrush", variant, out var dangerBackground));
            Assert.IsType<SolidColorBrush>(dangerBackground);
            Assert.True(app.Resources.TryGetResource("SyntaxCommentBrush", variant, out var syntaxComment));
            Assert.IsType<SolidColorBrush>(syntaxComment);
        });
    }

    [Fact]
    public void FrameworkMarksAreReadableOnActualCatalogColorsInEveryTheme()
    {
        UiTestApplication.OnUiThread(app =>
        {
            var cards = FrameworkCatalog.LoadEmbedded().Frameworks.Select(FrameworkCardViewModel.From).ToArray();
            Assert.NotEmpty(cards);
            foreach (var variant in new[] { ThemeVariant.Dark, ThemeVariant.Light, FrameForgeThemeVariants.HighContrast })
            {
                Assert.True(app.Resources.TryGetResource("OnFrameworkBrush", variant, out var value));
                var text = Luminance(Assert.IsType<SolidColorBrush>(value).Color);
                foreach (var card in cards)
                {
                    var background = Luminance(card.AccentColor);
                    var contrast = (Math.Max(text, background) + 0.05) / (Math.Min(text, background) + 0.05);
                    Assert.True(contrast >= 4.5, $"{card.Framework.Name} ({variant}) : {contrast:F2}:1");
                }
            }
        });
    }

    [Fact]
    public void NavigationAndPrimaryTextColorsMeetAaOnTheirBackgrounds()
    {
        UiTestApplication.OnUiThread(app =>
        {
            foreach (var variant in new[] { ThemeVariant.Dark, ThemeVariant.Light, FrameForgeThemeVariants.HighContrast })
            {
                AssertContrast(app, variant, "BrandTextBrush", "RaisedSurfaceBrush");
                AssertContrast(app, variant, "AccentTextBrush", "AccentBrush");
                AssertContrast(app, variant, "TextBrush", "BackgroundBrush");
                AssertContrast(app, variant, "MutedTextBrush", "RaisedSurfaceBrush");
                AssertContrast(app, variant, "InfoBrush", "RaisedSurfaceBrush");
                AssertContrast(app, variant, "StrongBorderBrush", "RaisedSurfaceBrush", 3);
                AssertContrast(app, variant, "FocusRingBrush", "RaisedSurfaceBrush", 3);
                foreach (var background in new[] { "BackgroundBrush", "SurfaceBrush", "RaisedSurfaceBrush" })
                {
                    AssertContrast(app, variant, "TextBrush", background);
                    AssertContrast(app, variant, "MutedTextBrush", background);
                    AssertContrast(app, variant, "FocusRingBrush", background, 3);
                }

                foreach (var background in new[]
                {
                "SuccessBackgroundBrush", "InfoBackgroundBrush", "WarningBackgroundBrush", "DangerBackgroundBrush"
            })
                {
                    AssertContrast(app, variant, "TextBrush", background);
                    AssertContrast(app, variant, "MutedTextBrush", background);
                }

                AssertContrast(app, variant, "AccentTextBrush", "AccentHoverBrush");
                AssertContrast(app, variant, "AccentTextBrush", "AccentActiveBrush");
                AssertContrast(app, variant, "OnDangerBrush", "DangerBrush");
                AssertContrast(app, variant, "OnDangerBrush", "DangerTextBrush");
            }
        });
    }

    private static void AssertContrast(App app, ThemeVariant variant, string foreground, string background,
        double minimum = 4.5)
    {
        Assert.True(app.Resources.TryGetResource(foreground, variant, out var foregroundValue));
        Assert.True(app.Resources.TryGetResource(background, variant, out var backgroundValue));
        var foregroundBrush = Assert.IsType<SolidColorBrush>(foregroundValue);
        var backgroundBrush = Assert.IsType<SolidColorBrush>(backgroundValue);
        Assert.Equal(1, foregroundBrush.Opacity);
        Assert.Equal(1, backgroundBrush.Opacity);
        var first = Luminance(foregroundBrush.Color);
        var second = Luminance(backgroundBrush.Color);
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
        UiTestApplication.OnUiThread(app =>
        {

            Assert.True(app.Resources.TryGetResource("HeaderHeight", ThemeVariant.Dark, out var headerHeight));
            Assert.Equal(44d, headerHeight);
            Assert.True(app.Resources.TryGetResource("StatusBarHeight", ThemeVariant.Dark, out var statusBarHeight));
            Assert.Equal(28d, statusBarHeight);
            Assert.True(app.Resources.TryGetResource("GridHeaderRow", ThemeVariant.Dark, out var headerRow));
            Assert.Equal(new GridLength(44), Assert.IsType<GridLength>(headerRow));
            Assert.True(app.Resources.TryGetResource("GridStatusRow", ThemeVariant.Dark, out var statusRow));
            Assert.Equal(new GridLength(28), Assert.IsType<GridLength>(statusRow));

            Assert.True(app.Resources.TryGetResource("Space64", ThemeVariant.Dark, out var spacing));
            Assert.Equal(new Thickness(64), spacing);
            Assert.True(app.Resources.TryGetResource("SidebarWidthCollapsed", ThemeVariant.Dark, out var width));
            Assert.Equal(56d, width);
            Assert.True(app.Resources.TryGetResource("ControlMedium", ThemeVariant.Dark, out var height));
            Assert.Equal(32d, height);
            Assert.True(app.Resources.TryGetResource("RadiusLarge", ThemeVariant.Dark, out var radius));
            Assert.Equal(new CornerRadius(12), radius);
            Assert.True(app.Resources.TryGetResource("CodeFontFamily", ThemeVariant.Dark, out var font));
            Assert.Contains("JetBrains Mono", Assert.IsType<FontFamily>(font).Name);
        });
    }

    private static void AssertBrush(App app, ThemeVariant variant, string key, string expected)
    {
        Assert.True(app.Resources.TryGetResource(key, variant, out var value), key);
        Assert.Equal(Color.Parse(expected), Assert.IsType<SolidColorBrush>(value).Color);
    }
}

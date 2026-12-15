using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using FrameForge.Desktop.Design;

namespace FrameForge.Desktop.Tests;

[Collection("Avalonia UI")]
public sealed class DesignTokenGenerationTests
{
    [Fact]
    public void EmbeddedTokensMatchTheSourceFile()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "design", "tokens.json")))
        {
            directory = directory.Parent;
        }
        Assert.NotNull(directory);
        var source = File.ReadAllBytes(Path.Combine(directory.FullName, "design", "tokens.json"));
        using var embedded = typeof(TokenResources).Assembly.GetManifestResourceStream("FrameForge.Desktop.Design.tokens.json");
        Assert.NotNull(embedded);
        using var copy = new MemoryStream();
        embedded.CopyTo(copy);
        Assert.Equal(source, copy.ToArray());
    }

    [Fact]
    public void DesktopViewsUseResourcesForColorsAndTokenizedDimensions()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "design", "tokens.json")))
        {
            directory = directory.Parent;
        }
        Assert.NotNull(directory);

        var resources = new TokenResources();
        foreach (var key in new[]
        {
            "AccentTextBrush", "ScrimBrush", "ControlSmall", "ControlMedium", "ControlLarge",
            "IconLarge", "ToolbarIcon", "BrandLogoWidth", "SearchMinWidth", "FrameworkPresetMark",
            "FrameworkPreviewWidth", "ConfirmationWindowWidth", "ConfirmationWindowMinWidth",
            "ConfirmationWindowMaxWidth", "DescriptionInputHeight", "ScriptOutputHeight",
            "PaletteMaxHeight", "ContentListMaxHeight", "RepositoryListMaxHeight",
            "GenerationLogMaxHeight", "DividerHeight", "DialogWidth", "PaletteWidth",
            "BorderThickness1", "BorderTop1", "BorderBottom1", "RadiusSmall", "RadiusMedium",
            "RadiusFull", "RadiusSmallCard", "RadiusFrameworkMark", "RadiusPresetMark", "FontSize11",
            "FontSize12", "FontSize24", "FontWeightSemiBold", "Space2", "Space3", "Space4",
            "Space6", "Space8", "Space10", "Space12", "Space16", "Space24", "SpaceBelow8",
            "Padding12x4", "Gap2", "Gap3", "Gap4", "Gap6", "Gap8", "Gap10", "Gap12",
            "Gap14", "Gap16", "Gap20", "InsetSidebarStack", "InsetSidebarSection",
            "InsetSidebarTheme", "InsetPageContent", "InsetPageHeadingBottom",
            "InsetToastOffset", "InsetPaletteOffset", "InsetCompactRow",
            "InsetProjectSection", "InsetGridRow", "InsetScriptRow", "InsetOptionRow",
            "InsetCaptionRow", "InsetCardLeading", "InsetCardCenter",
            "InsetCardTrailing", "InsetDependencyRow", "InsetStatusCount", "InsetPaletteEmptyHint",
            "InsetCompactButton", "InsetSupportBadge", "InsetSmallBadge",
            "InsetCompactButtonTight", "GridAccentStripeRow", "GridHeaderRow", "GridStatusRow",
            "GridCatalogFilterColumn", "GridPanelPrimaryColumn", "GridPanelSecondaryColumn",
            "GridToolsWideColumn", "GridActionColumn"
        })
        {
            Assert.True(resources.TryGetResource(key, ThemeVariant.Dark, out _), key);
        }

        var desktop = Path.Combine(directory.FullName, "src", "FrameForge.Desktop");
        var views = Directory.GetFiles(Path.Combine(desktop, "Views"), "*.axaml")
            .Append(Path.Combine(desktop, "MainWindow.axaml"));
        var markup = string.Join(Environment.NewLine, views.Select(File.ReadAllText));
        var mainWindow = File.ReadAllText(Path.Combine(desktop, "MainWindow.axaml"));

        Assert.DoesNotMatch(new Regex("#[0-9A-Fa-f]{3,8}\\b"), markup);
        Assert.DoesNotMatch(
            new Regex("\\b(?:Color|Background|Foreground|BorderBrush|Fill|Stroke)=\"(?!\\{)[^\"]+\""),
            markup);
        Assert.Contains("Height=\"{StaticResource GridHeaderRow}\"", mainWindow, StringComparison.Ordinal);
        Assert.Contains("Height=\"{StaticResource GridStatusRow}\"", mainWindow, StringComparison.Ordinal);
        Assert.DoesNotContain("Height=\"{StaticResource HeaderHeight}\"", mainWindow, StringComparison.Ordinal);
        Assert.DoesNotContain("Height=\"{StaticResource StatusBarHeight}\"", mainWindow, StringComparison.Ordinal);
        Assert.DoesNotMatch(
            new Regex("\\b(?:Width|Height|MinWidth|MaxWidth|MinHeight|MaxHeight|CornerRadius|FontSize|FontWeight|LineHeight|StrokeThickness|BorderThickness|Margin|Padding|Spacing|ColumnSpacing|RowSpacing|ItemSpacing|LineSpacing|ColumnDefinitions|RowDefinitions)=\"(?!\\{)[^\"]*\\d[^\"]*\""),
            markup);
    }

    [Fact]
    public void DesktopMotionIsDeclaredOnlyInTheMotionStylesheetFromTokensAndNeverLoops()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "design", "tokens.json")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        var desktop = Path.Combine(directory.FullName, "src", "FrameForge.Desktop");
        var files = Directory.GetFiles(desktop, "*.axaml", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal));
        foreach (var file in files)
        {
            var isMotionSheet = Path.GetFileName(file) == "FrameForgeMotion.axaml";
            var document = XDocument.Load(file);
            foreach (var element in document.Descendants())
            {
                var name = element.Name.LocalName;
                var declaresMotion = name.Contains("Animation", StringComparison.Ordinal)
                    || name.Contains("Transition", StringComparison.Ordinal)
                    || element.Attributes().Any(attribute => attribute.Name.LocalName == "Transitions")
                    || (name == "Setter" && element.Attribute("Property")?.Value.EndsWith("Transitions", StringComparison.Ordinal) == true
                        && element.Attribute("Value")?.Value != "{x:Null}");
                if (declaresMotion)
                {
                    Assert.True(isMotionSheet || file.EndsWith("FrameForgeStyles.axaml", StringComparison.Ordinal),
                        $"Mouvement déclaré hors de FrameForgeMotion.axaml : {file}");
                }

                // Jamais de boucle, de progression indéterminée dans le markup ni de durée en dur.
                Assert.Null(element.Attribute("IterationCount"));
                Assert.False(name == "ProgressBar"
                    && element.Attribute("IsIndeterminate") is { Value: not "False" and not "false" }, file);
                if (name.EndsWith("Transition", StringComparison.Ordinal) || name == "Animation")
                {
                    Assert.StartsWith("{StaticResource Duration", element.Attribute("Duration")?.Value, StringComparison.Ordinal);
                    Assert.StartsWith("{StaticResource Ease", element.Attribute("Easing")?.Value, StringComparison.Ordinal);
                }
            }

            if (isMotionSheet)
            {
                foreach (var style in document.Descendants().Where(e => e.Name.LocalName == "Style"
                    && e.Attribute("Selector") is not null
                    && e.Descendants().Any(d => d.Name.LocalName.Contains("Transition", StringComparison.Ordinal)
                        || d.Name.LocalName.Contains("Animation", StringComparison.Ordinal))))
                {
                    Assert.All(style.Attribute("Selector")!.Value.Split(','), selector =>
                        Assert.StartsWith("Window:not(.reduce-motion)", selector.Trim(), StringComparison.Ordinal));
                }
            }
        }
    }

    [Fact]
    public void EveryTokenProducesAResourceWithItsSourceValue()
    {
        using var stream = typeof(TokenResources).Assembly.GetManifestResourceStream("FrameForge.Desktop.Design.tokens.json")!;
        using var document = JsonDocument.Parse(stream);
        var root = document.RootElement;
        Assert.Equal(
            new[] { "color", "duration", "easing", "fontsize", "gradient", "grid", "inset", "layer", "lineheight", "opacity", "radius", "shadow", "size", "spacing", "stroke", "type", "weight" },
            root.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.Object).Select(p => p.Name).Order(StringComparer.Ordinal));
        UiTestApplication.OnUiThread(app =>
        {
            var variants = new Dictionary<string, ThemeVariant>
            {
                ["dark"] = ThemeVariant.Dark,
                ["light"] = ThemeVariant.Light,
                ["contrast"] = FrameForgeThemeVariants.HighContrast
            };
            var colors = root.GetProperty("color").GetProperty("tokens").EnumerateArray()
                .ToDictionary(t => t.GetProperty("name").GetString()!, t => t.GetProperty("value"));
            foreach (var (name, values) in colors)
            {
                foreach (var (theme, variant) in variants)
                {
                    var text = values.GetProperty(theme).GetString()!;
                    if (text.StartsWith('{'))
                    {
                        text = colors[text[1..^1]].GetProperty(theme).GetString()!;
                    }
                    Assert.True(app.Resources.TryGetResource("TokenColor" + Pascal(name), variant, out var resource));
                    var brush = Assert.IsType<SolidColorBrush>(resource);
                    if (text.StartsWith("rgba(", StringComparison.Ordinal))
                    {
                        var parts = text[5..^1].Split(',', StringSplitOptions.TrimEntries);
                        Assert.Equal(Color.FromRgb(byte.Parse(parts[0]), byte.Parse(parts[1]), byte.Parse(parts[2])), brush.Color);
                        Assert.Equal(double.Parse(parts[3], CultureInfo.InvariantCulture), brush.Opacity);
                    }
                    else
                    {
                        Assert.Equal(Color.Parse(text), brush.Color);
                        Assert.Equal(1, brush.Opacity);
                    }
                }
            }

            foreach (var category in new[] { "spacing", "inset", "grid", "radius", "size", "stroke", "fontsize", "lineheight", "weight", "duration", "easing", "opacity", "layer", "gradient", "shadow" })
            {
                foreach (var token in root.GetProperty(category).GetProperty("tokens").EnumerateArray())
                {
                    var key = "Token" + Pascal(category) + Pascal(token.GetProperty("name").GetString()!);
                    foreach (var (theme, variant) in category == "shadow" ? variants : variants.Take(1))
                    {
                        Assert.True(app.Resources.TryGetResource(key, variant, out var resource), key);
                        var value = token.GetProperty("value");
                        var text = (category == "shadow" ? value.GetProperty(theme) : value).GetString()!;
                        switch (category)
                        {
                            case "spacing":
                                var spacing = Pixels(text);
                                Assert.Equal(new Thickness(spacing), Assert.IsType<Thickness>(resource));
                                Assert.True(app.Resources.TryGetResource("Gap" + ResourceNumber(spacing), variant, out var gap));
                                Assert.Equal(spacing, Assert.IsType<double>(gap));
                                break;
                            case "inset":
                                Assert.Equal(ParseThickness(text), Assert.IsType<Thickness>(resource));
                                break;
                            case "grid":
                                Assert.Equal(ParseGridLength(text), Assert.IsType<GridLength>(resource));
                                break;
                            case "radius":
                                Assert.Equal(new CornerRadius(Pixels(text)), Assert.IsType<CornerRadius>(resource));
                                break;
                            case "size" or "stroke" or "fontsize" or "lineheight":
                                Assert.Equal(Pixels(text), Assert.IsType<double>(resource));
                                break;
                            case "weight":
                                Assert.Equal((FontWeight)int.Parse(text, CultureInfo.InvariantCulture), Assert.IsType<FontWeight>(resource));
                                break;
                            case "duration":
                                Assert.Equal(TimeSpan.FromMilliseconds(Number(text[..^2])), Assert.IsType<TimeSpan>(resource));
                                break;
                            case "opacity":
                                Assert.Equal(Number(text), Assert.IsType<double>(resource));
                                break;
                            case "layer":
                                Assert.Equal(int.Parse(text, CultureInfo.InvariantCulture), Assert.IsType<int>(resource));
                                break;
                            case "easing":
                                var easing = Assert.IsType<SplineEasing>(resource);
                                var points = text["cubic-bezier(".Length..^1].Split(',').Select(Number).ToArray();
                                Assert.Equal(points, new[] { easing.X1, easing.Y1, easing.X2, easing.Y2 });
                                break;
                            case "shadow":
                                var shadow = Assert.IsType<BoxShadows>(resource)[0];
                                var match = Regex.Match(text, @"^(\S+) (\S+) (\S+) (\S+) rgba\((\d+), (\d+), (\d+), ([\d.]+)\)$");
                                Assert.True(match.Success);
                                Assert.Equal(Length(match.Groups[1].Value), shadow.OffsetX);
                                Assert.Equal(Length(match.Groups[2].Value), shadow.OffsetY);
                                Assert.Equal(Length(match.Groups[3].Value), shadow.Blur);
                                Assert.Equal(Length(match.Groups[4].Value), shadow.Spread);
                                Assert.Equal(Color.FromArgb((byte)Math.Round(Number(match.Groups[8].Value) * 255),
                                    byte.Parse(match.Groups[5].Value), byte.Parse(match.Groups[6].Value), byte.Parse(match.Groups[7].Value)), shadow.Color);
                                break;
                            case "gradient":
                                var gradientToken = Assert.IsType<GradientToken>(resource);
                                var gradient = gradientToken.CreateBrush(new Size(300, 100));
                                var degrees = Number(text["linear-gradient(".Length..text.IndexOf("deg", StringComparison.Ordinal)]);
                                var radians = degrees * Math.PI / 180;
                                var dx = Math.Sin(radians);
                                var dy = -Math.Cos(radians);
                                var length = Math.Abs(300 * dx) + Math.Abs(100 * dy);
                                Assert.Equal(dx * length, gradient.EndPoint.Point.X - gradient.StartPoint.Point.X, 8);
                                Assert.Equal(dy * length, gradient.EndPoint.Point.Y - gradient.StartPoint.Point.Y, 8);
                                var stops = text[(text.IndexOf(", ", StringComparison.Ordinal) + 2)..^1].Split(", ");
                                Assert.Equal(stops.Length, gradient.GradientStops.Count);
                                for (var index = 0; index < stops.Length; index++)
                                {
                                    var parts = stops[index].Split(' ');
                                    Assert.Equal(Color.Parse(parts[0]), gradient.GradientStops[index].Color);
                                    Assert.Equal(Number(parts[1][..^1]) / 100, gradient.GradientStops[index].Offset);
                                }
                                break;
                        }
                    }
                }
            }

            foreach (var family in root.GetProperty("type").GetProperty("families").EnumerateObject())
            {
                Assert.True(app.Resources.TryGetResource("TokenFontFamily" + Pascal(family.Name), ThemeVariant.Dark, out var resource));
                Assert.Equal(
                    family.Value.GetString()!.Replace("\"", "", StringComparison.Ordinal).Split(',', StringSplitOptions.TrimEntries),
                    Assert.IsType<FontFamily>(resource).FamilyNames);
            }
            foreach (var group in root.GetProperty("type").GetProperty("groups").EnumerateArray())
            {
                foreach (var style in group.GetProperty("styles").EnumerateArray())
                {
                    var prefix = "TokenType" + Pascal(group.GetProperty("name").GetString()!) + Pascal(style.GetProperty("name").GetString()!);
                    Assert.True(app.Resources.TryGetResource(prefix + "FontSize", ThemeVariant.Dark, out var size));
                    Assert.Equal(Pixels(style.GetProperty("fontSize").GetString()!), size);
                    Assert.True(app.Resources.TryGetResource(prefix + "LineHeight", ThemeVariant.Dark, out var lineHeight));
                    Assert.Equal(Pixels(style.GetProperty("lineHeight").GetString()!), lineHeight);
                    Assert.True(app.Resources.TryGetResource(prefix + "FontWeight", ThemeVariant.Dark, out var weight));
                    Assert.Equal((FontWeight)style.GetProperty("fontWeight").GetInt32(), weight);
                    Assert.True(app.Resources.TryGetResource(prefix + "FontFamily", ThemeVariant.Dark, out var font));
                    Assert.True(app.Resources.TryGetResource("TokenFontFamily" + Pascal(group.GetProperty("family").GetString()!), ThemeVariant.Dark, out var expectedFont));
                    Assert.Equal(expectedFont, font);
                }
            }
        });
    }

    [Fact]
    public void ChangedSourceValuesAndColorReferencesFlowIntoLegacyResources()
    {
        using var stream = typeof(TokenResources).Assembly.GetManifestResourceStream("FrameForge.Desktop.Design.tokens.json")!;
        var root = JsonNode.Parse(stream)!;
        var colors = root["color"]!["tokens"]!.AsArray();
        colors.First(t => t!["name"]!.GetValue<string>() == "info")!["value"]!["dark"] = "#123456";
        var spacing = root["spacing"]!["tokens"]!.AsArray();
        spacing.First(t => t!["name"]!.GetValue<string>() == "space-2")!["value"] = "9px";
        using var document = JsonDocument.Parse(root.ToJsonString());
        var resources = new TokenResources(document.RootElement);
        Assert.True(resources.TryGetResource("FocusRingBrush", ThemeVariant.Dark, out var brush));
        Assert.Equal(Color.Parse("#123456"), Assert.IsType<SolidColorBrush>(brush).Color);
        Assert.Equal(new Thickness(9), resources["Space8"]);
        Assert.Equal(new Thickness(0, 0, 0, 9), resources["SpaceBelow8"]);
    }

    [Fact]
    public void CyclicColorReferencesAreRejected()
    {
        using var stream = typeof(TokenResources).Assembly.GetManifestResourceStream("FrameForge.Desktop.Design.tokens.json")!;
        var root = JsonNode.Parse(stream)!;
        var colors = root["color"]!["tokens"]!.AsArray();
        colors.First(t => t!["name"]!.GetValue<string>() == "info")!["value"]!["dark"] = "{focus-ring}";
        using var document = JsonDocument.Parse(root.ToJsonString());
        Assert.Throws<FormatException>(() => new TokenResources(document.RootElement));
    }

    private static string Pascal(string name) =>
        string.Concat(name.Split('-').Select(part => char.ToUpperInvariant(part[0]) + part[1..]));

    private static double Number(string value) => double.Parse(value, CultureInfo.InvariantCulture);

    private static double Pixels(string value) => Number(value[..^2]);

    private static string ResourceNumber(double value) =>
        value.ToString("0.##", CultureInfo.InvariantCulture).Replace(".", "p", StringComparison.Ordinal);

    private static Thickness ParseThickness(string value)
    {
        var parts = value.Split(',', StringSplitOptions.TrimEntries).Select(Pixels).ToArray();
        return parts.Length switch
        {
            1 => new Thickness(parts[0]),
            2 => new Thickness(parts[0], parts[1]),
            4 => new Thickness(parts[0], parts[1], parts[2], parts[3]),
            _ => throw new FormatException($"Invalid thickness: {value}")
        };
    }

    private static GridLength ParseGridLength(string value) =>
        value.EndsWith("px", StringComparison.Ordinal)
            ? new GridLength(Pixels(value), GridUnitType.Pixel)
            : value == "*"
                ? new GridLength(1, GridUnitType.Star)
                : value.EndsWith('*')
                    ? new GridLength(Number(value[..^1]), GridUnitType.Star)
                    : throw new FormatException($"Invalid grid length: {value}");

    private static double Length(string value) => value == "0" ? 0 : Pixels(value);
}

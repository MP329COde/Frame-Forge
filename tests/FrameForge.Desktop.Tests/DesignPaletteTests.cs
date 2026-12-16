using System.Globalization;
using System.Text.Json;
using Xunit;

namespace FrameForge.Desktop.Tests;

public sealed class DesignPaletteTests
{
    private static readonly string[] Themes = ["dark", "light", "contrast"];

    [Fact]
    public void EveryDeclaredContrastPairMeetsItsMinimumInEveryTheme()
    {
        using var document = LoadTokens();
        var color = document.RootElement.GetProperty("color");
        var palette = Palette(color);
        var checks = color.GetProperty("contrastChecks").EnumerateArray().ToArray();
        Assert.Equal(117, checks.Length);
        Assert.Equal(39, checks.Count(check => check.GetProperty("theme").GetString() == "dark"));
        foreach (var check in checks)
        {
            var theme = check.GetProperty("theme").GetString()!;
            var foreground = check.GetProperty("foreground").GetString()!;
            var background = check.GetProperty("background").GetString()!;
            var ratio = Contrast(palette[theme][foreground], palette[theme][background]);
            var minimum = check.GetProperty("minimum").GetDouble();
            Assert.True(ratio >= minimum,
                $"{theme} : {foreground} sur {background} = {ratio:0.00} < {minimum}");
            Assert.True(Math.Abs(ratio - check.GetProperty("ratio").GetDouble()) < 0.06,
                $"{theme} : {foreground} sur {background} documenté {check.GetProperty("ratio").GetDouble()} mesuré {ratio:0.00}");
        }
    }

    [Fact]
    public void LegacyAliasesKeepTheValueOfTheirTarget()
    {
        using var document = LoadTokens();
        var palette = Palette(document.RootElement.GetProperty("color"));
        var aliases = new Dictionary<string, string>
        {
            ["surface-raised"] = "raised",
            ["text-disabled"] = "text-faint",
            ["brand-bg"] = "brand-wash",
            ["info-bg"] = "info-wash",
            ["success-bg"] = "success-wash",
            ["warning-bg"] = "warning-wash",
            ["danger-bg"] = "danger-wash",
            ["info-text"] = "info",
            ["success-text"] = "success",
            ["warning-text"] = "warning",
            ["danger-text"] = "danger"
        };
        foreach (var theme in Themes)
        {
            foreach (var (alias, target) in aliases)
            {
                Assert.Equal(palette[theme][target], palette[theme][alias]);
            }
        }
    }

    [Fact]
    public void LegacyAccentColorsStayReadableOnTheWarmSurfaces()
    {
        using var document = LoadTokens();
        var palette = Palette(document.RootElement.GetProperty("color"));
        foreach (var theme in Themes)
        {
            foreach (var foreground in new[] { "violet-text", "cyan-text", "pink-text", "lime-text", "syntax-comment", "syntax-keyword", "syntax-string", "syntax-number", "syntax-function", "syntax-type", "syntax-variable", "syntax-operator" })
            {
                foreach (var background in new[] { "bg", "surface", "raised" })
                {
                    var ratio = Contrast(palette[theme][foreground], palette[theme][background]);
                    Assert.True(ratio >= 4.5, $"{theme} : {foreground} sur {background} = {ratio:0.00}");
                }
            }
        }
    }

    [Fact]
    public void DecorativeGradientsAreGone()
    {
        using var document = LoadTokens();
        Assert.False(document.RootElement.TryGetProperty("gradient", out _));
        Assert.DoesNotContain("linear-gradient", document.RootElement.GetRawText(), StringComparison.Ordinal);
    }

    private static JsonDocument LoadTokens()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "design", "tokens.json")))
        {
            directory = directory.Parent;
        }
        Assert.NotNull(directory);
        return JsonDocument.Parse(File.ReadAllBytes(Path.Combine(directory.FullName, "design", "tokens.json")));
    }

    private static Dictionary<string, Dictionary<string, (double R, double G, double B)>> Palette(JsonElement color)
    {
        var result = Themes.ToDictionary(theme => theme, _ => new Dictionary<string, (double, double, double)>());
        foreach (var token in color.GetProperty("tokens").EnumerateArray())
        {
            foreach (var theme in Themes)
            {
                var text = token.GetProperty("value").GetProperty(theme).GetString()!;
                if (text.StartsWith('#') && text.Length == 7)
                {
                    result[theme][token.GetProperty("name").GetString()!] = (
                        int.Parse(text[1..3], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
                        int.Parse(text[3..5], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
                        int.Parse(text[5..7], NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                }
            }
        }
        return result;
    }

    private static double Contrast((double R, double G, double B) first, (double R, double G, double B) second)
    {
        var a = Luminance(first);
        var b = Luminance(second);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    private static double Luminance((double R, double G, double B) color)
    {
        static double Channel(double value)
        {
            var normalized = value / 255;
            return normalized <= 0.03928 ? normalized / 12.92 : Math.Pow((normalized + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(color.R) + 0.7152 * Channel(color.G) + 0.0722 * Channel(color.B);
    }
}

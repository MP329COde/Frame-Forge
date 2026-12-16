using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Styling;

namespace FrameForge.Desktop.Design;

public sealed class TokenResources : ResourceDictionary
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private static readonly IReadOnlyDictionary<string, string> ColorAliases = new Dictionary<string, string>
    {
        ["bg"] = "Background",
        ["surface-raised"] = "RaisedSurface",
        ["text-muted"] = "MutedText",
        ["text-disabled"] = "DisabledText",
        ["border-strong"] = "StrongBorder",
        ["brand"] = "Accent",
        ["brand-hover"] = "AccentHover",
        ["brand-active"] = "AccentActive",
        ["on-brand"] = "AccentText",
        ["brand-bg"] = "AccentBackground"
    };

    public TokenResources()
    {
        using var stream = typeof(TokenResources).Assembly.GetManifestResourceStream("FrameForge.Desktop.Design.tokens.json")
            ?? throw new InvalidOperationException("Embedded design tokens are missing.");
        using var document = JsonDocument.Parse(stream);
        Load(document.RootElement);
    }

    public TokenResources(JsonElement root)
    {
        Load(root);
    }

    private static readonly string[] AccentTokens =
        ["brand", "brand-hover", "brand-active", "on-brand", "brand-text", "brand-wash", "brand-bg"];

    private readonly Dictionary<ThemeVariant, ResourceDictionary> accentThemes = [];
    private readonly Dictionary<SolidColorBrush, Color> defaultAccentColors = [];
    private readonly Dictionary<string, double> defaultRadii = [];

    /// <summary>
    /// Change la couleur des pinceaux d'accent existants : tout ce qui les référence se redessine aussitôt.
    /// </summary>
    public void ApplyAccent(string name)
    {
        var palette = AccentPalette.Find(name);
        foreach (var (variant, resources) in accentThemes)
        {
            var shades = variant == ThemeVariant.Dark ? palette?.Dark : palette?.Light;
            foreach (var token in AccentTokens)
            {
                if (!resources.TryGetValue("TokenColor" + Pascal(token), out var value) || value is not SolidColorBrush brush)
                {
                    continue;
                }

                brush.Color = shades is null
                    ? defaultAccentColors[brush]
                    : Color.Parse(token switch
                    {
                        "brand" => shades.Brand,
                        "brand-hover" => shades.Hover,
                        "brand-active" => shades.Active,
                        "on-brand" => shades.OnBrand,
                        "brand-text" => shades.Text,
                        _ => shades.Wash
                    });
            }

            resources["SystemAccentColor"] = ((SolidColorBrush)resources["TokenColorBrand"]!).Color;
        }
    }

    /// <summary>Arrondis : « Nets », « Ronds », ou les valeurs des jetons pour tout autre nom.</summary>
    public void ApplyCorners(string style)
    {
        foreach (var (key, radius) in defaultRadii)
        {
            var value = style switch
            {
                "Nets" => 0d,
                "Ronds" => radius * 2,
                _ => radius
            };
            this[key] = new CornerRadius(value);
        }

        this["ControlCornerRadius"] = this["RadiusSmall"];
        this["OverlayCornerRadius"] = this["RadiusMedium"];
    }

    private void Load(JsonElement root)
    {
        var variants = new Dictionary<string, ThemeVariant>
        {
            ["dark"] = ThemeVariant.Dark,
            ["light"] = ThemeVariant.Light,
            ["contrast"] = FrameForgeThemeVariants.HighContrast
        };
        var themes = new Dictionary<string, ResourceDictionary>();
        foreach (var theme in root.GetProperty("color").GetProperty("themes").EnumerateArray())
        {
            var id = RequiredString(theme, "id");
            var dictionary = new ResourceDictionary();
            ThemeDictionaries.Add(variants[id], dictionary);
            themes.Add(id, dictionary);
        }

        var colors = root.GetProperty("color").GetProperty("tokens").EnumerateArray()
            .ToDictionary(token => RequiredString(token, "name"), token => token.GetProperty("value"));
        foreach (var (name, values) in colors)
        {
            foreach (var (theme, resources) in themes)
            {
                var (color, opacity) = ParseColor(ResolveColor(colors, name, theme, new HashSet<string>()));
                var brush = new SolidColorBrush(color, opacity);
                resources.Add("TokenColor" + Pascal(name), brush);
                var alias = ColorAliases.TryGetValue(name, out var custom)
                    ? custom : Pascal(name.Replace("-bg", "-background", StringComparison.Ordinal));
                resources.Add(alias + "Brush", brush);
            }
        }

        AddFluentBrandOverrides(themes);
        foreach (var (id, resources) in themes.Where(theme => theme.Key is "dark" or "light"))
        {
            accentThemes.Add(variants[id], resources);
            foreach (var token in AccentTokens)
            {
                if (resources.TryGetValue("TokenColor" + Pascal(token), out var value) && value is SolidColorBrush brush)
                {
                    defaultAccentColors[brush] = brush.Color;
                }
            }
        }

        foreach (var token in Tokens(root, "spacing"))
        {
            var name = RequiredString(token, "name");
            var value = Pixels(RequiredString(token, "value"));
            var thickness = new Thickness(value);
            var suffix = ResourceNumber(value);
            Add("TokenSpacing" + Pascal(name), thickness);
            Add("Gap" + suffix, value);
        }
        foreach (var (alias, name) in new Dictionary<string, string>
        {
            ["Space4"] = "space-1",
            ["Space8"] = "space-2",
            ["Space12"] = "space-3",
            ["Space16"] = "space-4",
            ["Space20"] = "space-5",
            ["Space24"] = "space-6",
            ["Space32"] = "space-8",
            ["Space40"] = "space-10",
            ["Space48"] = "space-12",
            ["Space64"] = "space-16"
        })
        {
            Add(alias, this["TokenSpacing" + Pascal(name)]);
        }
        foreach (var (alias, name) in new Dictionary<string, string>
        {
            ["Space2"] = "space-2px",
            ["Space3"] = "space-3px",
            ["Space6"] = "space-6px",
            ["Space10"] = "space-10px",
            ["Space14"] = "space-14px"
        })
        {
            Add(alias, this["TokenSpacing" + Pascal(name)]);
        }
        foreach (var token in Tokens(root, "inset"))
        {
            var name = RequiredString(token, "name");
            var thickness = ParseThickness(RequiredString(token, "value"));
            Add("TokenInset" + Pascal(name), thickness);
            Add("Inset" + Pascal(name), thickness);
        }
        foreach (var token in Tokens(root, "grid"))
        {
            var name = RequiredString(token, "name");
            var length = ParseGridLength(RequiredString(token, "value"));
            Add("TokenGrid" + Pascal(name), length);
            Add("Grid" + Pascal(name), length);
        }

        var space1 = ((Thickness)this["Space4"]!).Left;
        var space2 = ((Thickness)this["Space8"]!).Left;
        var space3 = ((Thickness)this["Space12"]!).Left;
        var space4 = ((Thickness)this["Space16"]!).Left;
        Add("SpaceBelow8", new Thickness(0, 0, 0, space2));
        Add("SpaceBelow16", new Thickness(0, 0, 0, space4));
        Add("Padding12x4", new Thickness(space3, space1));
        Add("Padding12x8", new Thickness(space3, space2));

        foreach (var category in new[] { "radius", "size", "stroke", "fontsize", "lineheight", "weight", "duration", "easing", "opacity", "layer" })
        {
            foreach (var token in Tokens(root, category))
            {
                var name = RequiredString(token, "name");
                var value = RequiredString(token, "value");
                object resource = category switch
                {
                    "radius" => new CornerRadius(Pixels(value)),
                    "size" or "stroke" or "fontsize" or "lineheight" => Pixels(value),
                    "weight" => (FontWeight)int.Parse(value, Invariant),
                    "duration" => TimeSpan.FromMilliseconds(Number(value, "ms")),
                    "easing" => ParseEasing(value),
                    "opacity" => double.Parse(value, Invariant),
                    "layer" => int.Parse(value, Invariant),
                    _ => throw new InvalidOperationException(category)
                };
                Add("Token" + Pascal(category) + Pascal(name), resource);
                var alias = category switch
                {
                    "radius" => name switch { "radius-sm" => "RadiusSmall", "radius-md" => "RadiusMedium", "radius-lg" => "RadiusLarge", "radius-full" => "RadiusFull", _ => Pascal(name) },
                    "size" => Pascal(name.Replace("-sm", "-small", StringComparison.Ordinal).Replace("-md", "-medium", StringComparison.Ordinal).Replace("-lg", "-large", StringComparison.Ordinal)),
                    "stroke" => name.StartsWith("border-", StringComparison.Ordinal) ? "BorderWidth" + name["border-".Length..] : Pascal(name),
                    "fontsize" => "FontSize" + name["fs-".Length..],
                    "lineheight" => "LineHeight" + name["lh-".Length..],
                    "weight" => "FontWeight" + Pascal(name["fw-".Length..]).Replace("Semibold", "SemiBold", StringComparison.Ordinal),
                    "opacity" => Pascal(name["opacity-".Length..]) + "Opacity",
                    "duration" or "easing" => Pascal(name),
                    _ => null
                };
                if (alias is not null)
                {
                    Add(alias, resource);
                }
            }
        }
        foreach (var key in new[] { "RadiusSmall", "RadiusMedium", "RadiusLarge" })
        {
            defaultRadii[key] = ((CornerRadius)this[key]!).TopLeft;
        }

        var border1 = (double)this["BorderWidth1"]!;
        var border2 = (double)this["BorderWidth2"]!;
        Add("BorderThickness1", new Thickness(border1));
        Add("BorderBottom1", new Thickness(0, 0, 0, border1));
        Add("BorderTop1", new Thickness(0, border1, 0, 0));
        Add("BorderRight1", new Thickness(0, 0, border1, 0));
        Add("BorderLeft1", new Thickness(border1, 0, 0, 0));
        Add("BorderLeft2", new Thickness(border2, 0, 0, 0));

        foreach (var token in Tokens(root, "shadow"))
        {
            var name = RequiredString(token, "name");
            foreach (var (theme, resources) in themes)
            {
                resources.Add("TokenShadow" + Pascal(name), ParseShadow(RequiredString(token.GetProperty("value"), theme)));
            }
        }

        var type = root.GetProperty("type");
        foreach (var family in type.GetProperty("families").EnumerateObject())
        {
            var source = family.Name switch
            {
                "sans" => "avares://FrameForge.Desktop/Assets/Fonts#",
                "mono" => "avares://FrameForge.Desktop/Assets/Fonts#",
                _ => string.Empty
            };
            var font = new FontFamily(source + family.Value.GetString()!.Replace("\"", "", StringComparison.Ordinal));
            Add("TokenFontFamily" + Pascal(family.Name), font);
            if (family.Name is "sans" or "mono")
            {
                Add(family.Name == "sans" ? "SansFontFamily" : "CodeFontFamily", font);
            }
        }
        foreach (var group in type.GetProperty("groups").EnumerateArray())
        {
            foreach (var style in group.GetProperty("styles").EnumerateArray())
            {
                var prefix = "TokenType" + Pascal(RequiredString(group, "name")) + Pascal(RequiredString(style, "name"));
                Add(prefix + "FontFamily", this["TokenFontFamily" + Pascal(RequiredString(group, "family"))]);
                Add(prefix + "FontSize", Pixels(RequiredString(style, "fontSize")));
                Add(prefix + "LineHeight", Pixels(RequiredString(style, "lineHeight")));
                Add(prefix + "FontWeight", (FontWeight)style.GetProperty("fontWeight").GetInt32());
            }
        }
    }

    /// <summary>
    /// Redirige les ressources d'accent du thème Fluent vers la braise de la marque, pour que cases, interrupteurs,
    /// boutons radio, sélections de texte et barres de progression n'affichent jamais le bleu système.
    /// </summary>
    private static void AddFluentBrandOverrides(IReadOnlyDictionary<string, ResourceDictionary> themes)
    {
        foreach (var resources in themes.Values)
        {
            static SolidColorBrush Brush(ResourceDictionary resources, string token) =>
                (SolidColorBrush)resources["TokenColor" + Pascal(token)]!;
            var brandBrush = Brush(resources, "brand");
            var overrides = new Dictionary<string, string>
            {
                ["AccentFillColorDefaultBrush"] = "brand",
                ["AccentFillColorSecondaryBrush"] = "brand-hover",
                ["AccentFillColorTertiaryBrush"] = "brand-active",
                ["TextOnAccentFillColorPrimaryBrush"] = "on-brand",
                ["TextOnAccentFillColorSecondaryBrush"] = "on-brand",
                ["SystemControlHighlightAccentBrush"] = "brand",
                ["SystemControlForegroundAccentBrush"] = "brand-text",
                ["ControlStrongStrokeColorDefaultBrush"] = "border-strong",
                ["ControlStrongStrokeColorDisabledBrush"] = "border",
                ["FocusStrokeColorOuterBrush"] = "focus-ring"
            };
            foreach (var control in new[] { "CheckBoxCheckBackground{0}Checked", "CheckBoxCheckBackground{0}Indeterminate", "ToggleSwitchFillOn", "RadioButtonOuterEllipseChecked{0}" })
            {
                foreach (var (state, token) in new[] { ("", "brand"), ("PointerOver", "brand-hover"), ("Pressed", "brand-active") })
                {
                    if (!control.Contains("{0}", StringComparison.Ordinal))
                    {
                        overrides[control + state] = token;
                        continue;
                    }
                    foreach (var part in new[] { "Fill", "Stroke" })
                    {
                        overrides[string.Format(Invariant, control, part) + state] = token;
                    }
                }
            }
            foreach (var (key, token) in overrides)
            {
                resources[key] = Brush(resources, token);
            }
            resources["SystemAccentColor"] = brandBrush.Color;
            resources["SystemAccentColorLight1"] = Brush(resources, "brand-hover").Color;
            resources["SystemAccentColorLight2"] = Brush(resources, "brand-hover").Color;
            resources["SystemAccentColorLight3"] = Brush(resources, "brand-hover").Color;
            resources["SystemAccentColorDark1"] = Brush(resources, "brand-active").Color;
            resources["SystemAccentColorDark2"] = Brush(resources, "brand-active").Color;
            resources["SystemAccentColorDark3"] = Brush(resources, "brand-active").Color;
        }
    }

    private static IEnumerable<JsonElement> Tokens(JsonElement root, string category) =>
        root.GetProperty(category).GetProperty("tokens").EnumerateArray();

    private static string RequiredString(JsonElement element, string property) =>
        element.GetProperty(property).GetString() ?? throw new FormatException($"Missing {property}.");

    private static string Pascal(string name) =>
        string.Concat(name.Split('-').Select(part => char.ToUpperInvariant(part[0]) + part[1..]));

    private static double Number(string value, string suffix) =>
        value.EndsWith(suffix, StringComparison.Ordinal)
            ? double.Parse(value[..^suffix.Length], Invariant)
            : throw new FormatException($"Invalid value: {value}");

    private static double Pixels(string value) => Number(value, "px");

    private static string ResourceNumber(double value) =>
        value.ToString("0.##", Invariant).Replace(".", "p", StringComparison.Ordinal);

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

    private static GridLength ParseGridLength(string value)
    {
        if (value.EndsWith("px", StringComparison.Ordinal))
        {
            return new GridLength(Pixels(value), GridUnitType.Pixel);
        }
        if (value == "*")
        {
            return new GridLength(1, GridUnitType.Star);
        }
        if (value.EndsWith('*'))
        {
            return new GridLength(double.Parse(value[..^1], Invariant), GridUnitType.Star);
        }
        throw new FormatException($"Invalid grid length: {value}");
    }

    private static string ResolveColor(Dictionary<string, JsonElement> colors, string name, string theme, HashSet<string> path)
    {
        if (!path.Add(name))
        {
            throw new FormatException($"Cyclic color reference: {name}");
        }
        var value = RequiredString(colors[name], theme);
        return value.StartsWith('{') && value.EndsWith('}')
            ? ResolveColor(colors, value[1..^1], theme, path) : value;
    }

    private static (Color Color, double Opacity) ParseColor(string value)
    {
        if (!value.StartsWith("rgba(", StringComparison.Ordinal))
        {
            return (Color.Parse(value), 1);
        }
        var parts = value[5..^1].Split(',', StringSplitOptions.TrimEntries);
        if (parts.Length != 4 || !value.EndsWith(')'))
        {
            throw new FormatException($"Invalid color: {value}");
        }
        return (Color.FromRgb(byte.Parse(parts[0], Invariant), byte.Parse(parts[1], Invariant), byte.Parse(parts[2], Invariant)),
            double.Parse(parts[3], Invariant));
    }

    private static SplineEasing ParseEasing(string value)
    {
        const string prefix = "cubic-bezier(";
        if (!value.StartsWith(prefix, StringComparison.Ordinal) || !value.EndsWith(')'))
        {
            throw new FormatException($"Invalid easing: {value}");
        }
        var parts = value[prefix.Length..^1].Split(',', StringSplitOptions.TrimEntries).Select(part => double.Parse(part, Invariant)).ToArray();
        if (parts.Length != 4)
        {
            throw new FormatException($"Invalid easing: {value}");
        }
        return new SplineEasing { X1 = parts[0], Y1 = parts[1], X2 = parts[2], Y2 = parts[3] };
    }

    private static BoxShadows ParseShadow(string value)
    {
        var match = Regex.Match(value, @"^(\S+) (\S+) (\S+) (\S+) (rgba\(.*\))$");
        if (!match.Success)
        {
            throw new FormatException($"Invalid shadow: {value}");
        }
        static double Length(string value) => value == "0" ? 0 : Pixels(value);
        var (color, opacity) = ParseColor(match.Groups[5].Value);
        return new BoxShadows(new BoxShadow
        {
            OffsetX = Length(match.Groups[1].Value),
            OffsetY = Length(match.Groups[2].Value),
            Blur = Length(match.Groups[3].Value),
            Spread = Length(match.Groups[4].Value),
            Color = Color.FromArgb((byte)Math.Round(opacity * byte.MaxValue), color.R, color.G, color.B)
        });
    }
}

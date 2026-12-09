using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace FrameForge.Site;

internal static partial class DesignTokens
{
    private static readonly string[] Themes = ["dark", "light", "contrast"];

    public static string CreateStyles()
    {
        using var stream = typeof(DesignTokens).Assembly.GetManifestResourceStream("FrameForge.Site.tokens.json")
            ?? throw new InvalidDataException("La ressource de jetons de design est introuvable.");
        using var document = JsonDocument.Parse(stream);
        var root = document.RootElement;
        var declaredThemes = root.GetProperty("color").GetProperty("themes")
            .EnumerateArray().Select(theme => theme.GetProperty("id").GetString()).ToArray();
        if (!declaredThemes.SequenceEqual(Themes))
        {
            throw new InvalidDataException("Les thèmes de jetons ne correspondent pas aux thèmes pris en charge.");
        }

        var common = new Dictionary<string, string>(StringComparer.Ordinal);
        var themed = Themes.ToDictionary(theme => theme, _ => new Dictionary<string, string>(StringComparer.Ordinal), StringComparer.Ordinal);
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var category in root.EnumerateObject())
        {
            if (category.Name is "name" or "version" or "type")
            {
                continue;
            }

            foreach (var token in category.Value.GetProperty("tokens").EnumerateArray())
            {
                var name = token.GetProperty("name").GetString() ?? throw new InvalidDataException("Nom de jeton absent.");
                if (!TokenName().IsMatch(name) || !names.Add(name))
                {
                    throw new InvalidDataException($"Nom de jeton invalide ou dupliqué : {name}");
                }

                var value = token.GetProperty("value");
                if (value.ValueKind == JsonValueKind.Object)
                {
                    if (value.EnumerateObject().Count() != Themes.Length)
                    {
                        throw new InvalidDataException($"Thèmes incomplets pour {name}.");
                    }

                    foreach (var theme in Themes)
                    {
                        themed[theme].Add(name, CssValue(value.GetProperty(theme)));
                    }
                }
                else
                {
                    common.Add(name, CssValue(value));
                }
            }
        }

        var type = root.GetProperty("type");
        foreach (var family in type.GetProperty("families").EnumerateObject())
        {
            AddCommon(common, names, $"font-family-{family.Name}", CssValue(family.Value));
        }

        foreach (var group in type.GetProperty("groups").EnumerateArray())
        {
            var family = group.GetProperty("family").GetString();
            if (family is null || !common.ContainsKey($"font-family-{family}"))
            {
                throw new InvalidDataException("Famille typographique inconnue.");
            }

            foreach (var style in group.GetProperty("styles").EnumerateArray())
            {
                var prefix = $"type-{style.GetProperty("name").GetString()}";
                AddCommon(common, names, $"{prefix}-family", $"var(--font-family-{family})");
                foreach (var property in style.EnumerateObject())
                {
                    if (property.Name is "name" or "usage" or "sample")
                    {
                        continue;
                    }

                    var suffix = UppercaseLetter().Replace(property.Name, match => "-" + match.Value.ToLowerInvariant());
                    AddCommon(common, names, $"{prefix}-{suffix}", CssValue(property.Value));
                }
            }
        }

        foreach (var value in common.Values.Concat(themed.Values.SelectMany(values => values.Values)))
        {
            var reference = CssReference().Match(value);
            if (reference.Success && !names.Contains(reference.Groups[1].Value))
            {
                throw new InvalidDataException($"Référence de jeton inconnue : {value}");
            }
        }

        var css = new StringBuilder();
        AppendBlock(css, ":root", "dark", common.Concat(themed["dark"]));
        AppendBlock(css, ":root[data-theme=\"dark\"]", "dark", common.Concat(themed["dark"]));
        AppendBlock(css, ":root[data-theme=\"light\"]", "light", common.Concat(themed["light"]));
        css.AppendLine("@media (prefers-color-scheme: light) {");
        AppendBlock(css, "  :root", "light", themed["light"]);
        css.AppendLine("}");
        css.AppendLine("@media (prefers-contrast: more) {");
        AppendBlock(css, "  :root", "dark", themed["contrast"]);
        AppendBlock(
            css,
            "  :root[data-theme=\"dark\"], :root[data-theme=\"light\"]",
            "dark",
            common.Concat(themed["contrast"]));
        css.AppendLine("}");
        return css.ToString();
    }

    private static void AddCommon(Dictionary<string, string> common, HashSet<string> names, string name, string value)
    {
        if (!TokenName().IsMatch(name) || !names.Add(name))
        {
            throw new InvalidDataException($"Nom de jeton invalide ou dupliqué : {name}");
        }

        common.Add(name, value);
    }

    private static string CssValue(JsonElement value)
    {
        var text = value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            _ => null
        };
        if (string.IsNullOrWhiteSpace(text) || text.IndexOfAny([';', '{', '}', '\r', '\n']) >= 0)
        {
            var alias = text is null ? Match.Empty : TokenAlias().Match(text);
            if (alias.Success)
            {
                return $"var(--{alias.Groups[1].Value})";
            }

            throw new InvalidDataException($"Valeur de jeton CSS invalide : {text}");
        }

        return text;
    }

    private static void AppendBlock(StringBuilder css, string selector, string colorScheme, IEnumerable<KeyValuePair<string, string>> values)
    {
        css.Append(selector).AppendLine(" {");
        css.Append("  color-scheme: ").Append(colorScheme).AppendLine(";");
        foreach (var (name, value) in values)
        {
            css.Append("  --").Append(name).Append(": ").Append(value).AppendLine(";");
        }

        css.AppendLine("}");
    }

    [GeneratedRegex("^[a-z][a-z0-9-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex TokenName();

    [GeneratedRegex("^\\{([a-z][a-z0-9-]*)\\}$", RegexOptions.CultureInvariant)]
    private static partial Regex TokenAlias();

    [GeneratedRegex("^var\\(--([a-z][a-z0-9-]*)\\)$", RegexOptions.CultureInvariant)]
    private static partial Regex CssReference();

    [GeneratedRegex("[A-Z]", RegexOptions.CultureInvariant)]
    private static partial Regex UppercaseLetter();
}

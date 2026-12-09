using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace FrameForge.Desktop.Services;

public sealed record DocumentationSection(string Title, int Level, string Content);

public sealed record DocumentationDocument(
    string Path,
    string Title,
    string Content,
    IReadOnlyList<DocumentationSection> Sections);

public static partial class OfflineDocumentation
{
    private const string ResourcePrefix = "FrameForge.Desktop.Documentation.";

    public static IReadOnlyList<DocumentationDocument> LoadEmbedded()
    {
        var assembly = typeof(OfflineDocumentation).Assembly;
        var documents = new List<DocumentationDocument>();
        foreach (var resource in assembly.GetManifestResourceNames()
                     .Where(name => name.StartsWith(ResourcePrefix, StringComparison.Ordinal))
                     .Order(StringComparer.Ordinal))
        {
            using var stream = assembly.GetManifestResourceStream(resource)
                ?? throw new InvalidDataException("Un document embarqué est introuvable.");
            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            documents.Add(Parse(resource[ResourcePrefix.Length..].Replace('\\', '/'), reader.ReadToEnd()));
        }

        return documents.AsReadOnly();
    }

    public static DocumentationDocument Parse(string path, string content)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(content);
        var sections = new List<DocumentationSection>();
        var title = path;
        string? heading = null;
        var level = 0;
        var text = new StringBuilder();
        char? fence = null;
        var fenceLength = 0;

        foreach (var line in content.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            var trimmed = line.TrimStart(' ');
            var indentation = line.Length - trimmed.Length;
            if (indentation <= 3 && trimmed.Length > 0 && trimmed[0] is '`' or '~')
            {
                var length = trimmed.TakeWhile(character => character == trimmed[0]).Count();
                if (fence is null && length >= 3)
                {
                    fence = trimmed[0];
                    fenceLength = length;
                }
                else if (fence == trimmed[0] && length >= fenceLength
                         && string.IsNullOrWhiteSpace(trimmed[length..]))
                {
                    fence = null;
                }
            }

            var match = fence is null ? HeadingPattern().Match(line) : Match.Empty;
            if (match.Success)
            {
                if (text.Length > 0)
                {
                    sections.Add(new DocumentationSection(heading ?? "Introduction", level, text.ToString().TrimEnd()));
                }

                heading = match.Groups[2].Value.Trim();
                level = match.Groups[1].Length;
                if (title == path)
                {
                    title = heading;
                }

                text.Clear();
            }

            text.AppendLine(line);
        }

        if (text.Length > 0)
        {
            sections.Add(new DocumentationSection(heading ?? "Introduction", level, text.ToString().TrimEnd()));
        }

        return new DocumentationDocument(path, title, content, sections.AsReadOnly());
    }

    public static bool Contains(string text, string query) =>
        CultureInfo.GetCultureInfo("fr-FR").CompareInfo.IndexOf(
            text, query, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;

    [GeneratedRegex(@"^ {0,3}(#{1,6})[ \t]+(.+?)(?:[ \t]+#+)?[ \t]*$", RegexOptions.CultureInvariant)]
    private static partial Regex HeadingPattern();
}

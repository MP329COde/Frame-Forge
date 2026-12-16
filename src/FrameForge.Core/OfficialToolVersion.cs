using System.Text.RegularExpressions;

namespace FrameForge.Core;

public enum OfficialTool
{
    DotnetSdk,
    Node,
    Npm
}

public enum OfficialVersionStatus
{
    Published,
    Unknown,
    Error
}

public enum OfficialVersionComparison
{
    Unknown,
    Older,
    Equal,
    Newer
}

public sealed record OfficialToolVersion(
    OfficialTool Tool,
    OfficialVersionStatus Status,
    string? PublishedVersion,
    string Source,
    string Scope);

public static partial class OfficialToolVersionPolicy
{
    [GeneratedRegex(@"^(?:v)?(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$", RegexOptions.CultureInvariant)]
    private static partial Regex StableVersionPattern();

    public static bool TryParseStable(string text, out Version? version)
    {
        version = null;
        var match = StableVersionPattern().Match(text);
        return match.Success && Version.TryParse(text.TrimStart('v'), out version);
    }

    public static OfficialVersionComparison Compare(OfficialToolVersion published, IReadOnlyList<string> localVersions)
    {
        if (published.Status != OfficialVersionStatus.Published
            || published.PublishedVersion is null
            || !TryParseStable(published.PublishedVersion, out var latest)
            || localVersions.Count == 0)
        {
            return OfficialVersionComparison.Unknown;
        }

        var parsed = new List<Version>();
        foreach (var local in localVersions)
        {
            if (!TryParseStable(local, out var version) || version is null)
            {
                return OfficialVersionComparison.Unknown;
            }
            parsed.Add(version);
        }

        var comparison = parsed.Max()!.CompareTo(latest);
        return comparison < 0 ? OfficialVersionComparison.Older
            : comparison > 0 ? OfficialVersionComparison.Newer
            : OfficialVersionComparison.Equal;
    }
}

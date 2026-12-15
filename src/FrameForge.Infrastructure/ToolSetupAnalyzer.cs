using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using FrameForge.Core;

namespace FrameForge.Infrastructure;

public enum ToolSetupState
{
    /// <summary>L'outil est détecté par le diagnostic local.</summary>
    Present,

    /// <summary>Aucun contrôle du diagnostic ne détecte l'outil.</summary>
    Missing,

    /// <summary>L'outil est détecté mais sa version est inférieure au minimum de la matrice.</summary>
    TooOld
}

/// <summary>État réel d'un outil et méthodes d'installation proposées sur le système courant.</summary>
public sealed record ToolSetupStatus(
    ToolchainTool Tool,
    ToolSetupState State,
    string? Version,
    string Details,
    bool Skipped,
    IReadOnlyList<ToolchainMethod> Methods)
{
    public bool NeedsAttention => State != ToolSetupState.Present;

    /// <summary>Première méthode automatisée recommandée dont les prérequis ne sont pas évalués ici.</summary>
    public ToolchainMethod? RecommendedMethod =>
        Methods.FirstOrDefault(method => method.Rank == ToolchainMethodRank.Recommended)
        ?? Methods.FirstOrDefault(method => method.IsAutomated);

    public bool HasAutomatedMethod => Methods.Any(method => method.IsAutomated);
}

public sealed record ToolSetupReport(ToolchainOs Os, string Architecture, IReadOnlyList<ToolSetupStatus> Tools)
{
    public IReadOnlyList<ToolSetupStatus> Missing => Tools.Where(tool => tool.NeedsAttention).ToArray();
}

public static class ToolSetupAnalyzer
{
    private static readonly Regex VersionPattern = new(@"\d+(?:\.\d+){1,2}", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    public static string CurrentArchitecture() =>
        RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "arm64" : "x64";

    public static ToolSetupReport Analyze(
        ToolchainCatalog catalog,
        LocalEnvironmentDiagnostic diagnostic,
        ToolchainOs os,
        string architecture,
        IReadOnlySet<string>? skippedToolIds = null)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(diagnostic);
        var statuses = new List<ToolSetupStatus>();
        foreach (var tool in catalog.Tools)
        {
            var checks = tool.CheckNames
                .Select(name => diagnostic.Checks.FirstOrDefault(check => string.Equals(check.Name, name, StringComparison.Ordinal)))
                .ToArray();
            var methods = tool.Methods
                .Where(method => method.Os == os && (method.Architectures.Count == 0 || method.Architectures.Contains(architecture)))
                .ToArray();
            var skipped = skippedToolIds?.Contains(tool.Id) == true;
            if (checks.Any(check => check is null || !check.Available))
            {
                var detail = checks.FirstOrDefault(check => check is { Available: false })?.Details ?? "Non détecté par le diagnostic local.";
                statuses.Add(new ToolSetupStatus(tool, ToolSetupState.Missing, null, detail, skipped, methods));
                continue;
            }

            var version = ExtractVersion(checks[0]!);
            var tooOld = tool.MinimumVersion is not null && version is not null && Compare(version, tool.MinimumVersion) < 0;
            statuses.Add(new ToolSetupStatus(
                tool,
                tooOld ? ToolSetupState.TooOld : ToolSetupState.Present,
                version,
                tooOld ? $"Version {version} détectée ; {tool.MinimumVersion} ou plus récente est attendue." : checks[0]!.Details,
                skipped,
                methods));
        }

        return new ToolSetupReport(os, architecture, statuses);
    }

    internal static string? ExtractVersion(LocalEnvironmentCheck check)
    {
        if (check.DetectedVersions.Count > 0)
        {
            return check.DetectedVersions[0];
        }

        var match = VersionPattern.Match(check.Details);
        return match.Success ? match.Value : null;
    }

    internal static int Compare(string left, string right)
    {
        static Version Parse(string value)
        {
            var parts = value.Split('-', '+')[0].Split('.');
            var numbers = parts.Take(3).Select(part => int.TryParse(part, out var n) ? n : 0).ToList();
            while (numbers.Count < 3)
            {
                numbers.Add(0);
            }

            return new Version(numbers[0], numbers[1], numbers[2]);
        }

        return Parse(left).CompareTo(Parse(right));
    }
}

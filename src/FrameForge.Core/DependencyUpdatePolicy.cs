using System.Globalization;
using System.Text.RegularExpressions;

namespace FrameForge.Core;

public enum PackageEcosystem
{
    NuGet,
    Npm,
    Python,
    Cargo
}

public enum DependencyUpdateStatus
{
    UpdateAvailable,
    UpToDate,
    Unverified
}

public sealed record DependencyUpdateDecision(
    DependencyUpdateStatus Status,
    string? CurrentVersion,
    string? RecommendedVersion,
    string Message,
    string? HigherMajorVersion = null);

public static partial class DependencyUpdatePolicy
{
    private static readonly Regex VersionPattern = StableVersionPattern();

    public static DependencyUpdateDecision Recommend(string? currentVersion, IEnumerable<string> registryVersions)
    {
        ArgumentNullException.ThrowIfNull(registryVersions);
        if (!TryParseExactVersion(currentVersion, out var current))
        {
            return new(DependencyUpdateStatus.Unverified, currentVersion, null,
                "La version locale n’est pas une version stable reconnue ; aucune mise à jour n’est proposée.");
        }

        var candidates = new List<(string Text, ParsedVersion Version)>();
        var higherMajors = new List<(string Text, ParsedVersion Version)>();
        foreach (var value in registryVersions)
        {
            if (!TryParseExactVersion(value, out var candidate))
            {
                continue;
            }

            if (candidate.Major == current.Major && Compare(candidate, current) > 0)
            {
                candidates.Add((value, candidate));
            }
            else if (candidate.Major > current.Major)
            {
                higherMajors.Add((value, candidate));
            }
        }

        var recommended = candidates
            .OrderByDescending(candidate => candidate.Version, ParsedVersionComparer.Instance)
            .FirstOrDefault();
        var higherMajor = higherMajors
            .OrderByDescending(candidate => candidate.Version, ParsedVersionComparer.Instance)
            .FirstOrDefault().Text;
        var majorNotice = higherMajor is null
            ? ""
            : $" Une version majeure supérieure ({higherMajor}) est disponible mais ne sera pas sélectionnée automatiquement.";
        return recommended.Text is null
            ? new(DependencyUpdateStatus.UpToDate, currentVersion, null,
                "Aucune version stable plus récente de la même version majeure n’est disponible." + majorNotice,
                higherMajor)
            : new(DependencyUpdateStatus.UpdateAvailable, currentVersion, recommended.Text,
                "Mise à jour stable proposée dans la même version majeure ; compatibilité non garantie, notamment en 0.x."
                + majorNotice, higherMajor);
    }

    public static bool TryParseStableVersion(string? value, out string normalizedVersion)
    {
        if (TryParseVersion(value, out var parsed))
        {
            normalizedVersion = parsed.ToString();
            return true;
        }

        normalizedVersion = "";
        return false;
    }

    private static bool TryParseExactVersion(string? value, out ParsedVersion parsed)
    {
        parsed = default;
        if (value is null)
        {
            return false;
        }

        var exact = value.Trim();
        if (exact.StartsWith('[') && exact.EndsWith(']'))
        {
            exact = exact[1..^1];
        }

        if (!TryParseVersion(exact, out parsed))
        {
            return false;
        }

        return exact == parsed.ToString();
    }

    private static bool TryParseVersion(string? value, out ParsedVersion parsed)
    {
        parsed = default;
        if (string.IsNullOrWhiteSpace(value) || value.Length > 256)
        {
            return false;
        }

        var candidate = value.Trim();
        if (candidate.Length >= 2 && (candidate[0] is '[' or '(')
            && (candidate[^1] is ']' or ')'))
        {
            candidate = candidate[1..^1].Trim();
        }

        var match = VersionPattern.Match(candidate);
        if (!match.Success)
        {
            return false;
        }

        var digits = match.Groups["version"].Value.Split('.');
        if (digits.Length is < 1 or > 4
            || !int.TryParse(digits[0], NumberStyles.None, CultureInfo.InvariantCulture, out var major)
            || digits.Any(part => part.Length > 1 && part[0] == '0'))
        {
            return false;
        }

        var numbers = new int[4];
        numbers[0] = major;
        for (var index = 1; index < digits.Length; index++)
        {
            if (!int.TryParse(digits[index], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[index]))
            {
                return false;
            }
        }

        parsed = new(major, numbers[1], numbers[2], numbers[3], digits.Length);
        return true;
    }

    private static int Compare(ParsedVersion left, ParsedVersion right)
    {
        for (var index = 0; index < 4; index++)
        {
            var comparison = left[index].CompareTo(right[index]);
            if (comparison != 0)
            {
                return comparison;
            }
        }

        return 0;
    }

    [GeneratedRegex(@"^(?:(?:\^|~|>=|<=|>|<|===|==|=|~=)\s*)?v?(?<version>(?:0|[1-9][0-9]*)(?:\.(?:0|[1-9][0-9]*)){0,3})$",
        RegexOptions.CultureInvariant)]
    private static partial Regex StableVersionPattern();

    private readonly record struct ParsedVersion(int Major, int Minor, int Patch, int Revision, int Components)
    {
        public int this[int index] => index switch
        {
            0 => Major,
            1 => Minor,
            2 => Patch,
            _ => Revision
        };

        public override string ToString() => Components switch
        {
            1 => Major.ToString(CultureInfo.InvariantCulture),
            2 => $"{Major}.{Minor}",
            3 => $"{Major}.{Minor}.{Patch}",
            _ => $"{Major}.{Minor}.{Patch}.{Revision}"
        };
    }

    private sealed class ParsedVersionComparer : IComparer<ParsedVersion>
    {
        public static ParsedVersionComparer Instance { get; } = new();

        public int Compare(ParsedVersion left, ParsedVersion right) => DependencyUpdatePolicy.Compare(left, right);
    }
}

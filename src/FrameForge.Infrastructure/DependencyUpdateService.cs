using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Tomlyn;
using Tomlyn.Model;
using FrameForge.Core;

namespace FrameForge.Infrastructure;

public enum PackageDeclarationStyle
{
    NuGetReference,
    NuGetCentral,
    NuGetOverride,
    NpmManifest,
    PythonRequirements,
    PythonProject,
    CargoToml
}

public enum DependencyUpdatePlanStatus
{
    Ready,
    Unsupported,
    Unavailable
}

public sealed record PackageUpdateInput(
    string Name,
    PackageEcosystem Ecosystem,
    string DeclaredVersion,
    string? ResolvedVersion,
    string DeclarationFile,
    PackageDeclarationStyle DeclarationStyle,
    string? DeclarationName = null,
    int? LineNumber = null,
    bool IsConditional = false,
    bool ResolutionAmbiguous = false,
    bool PublicRegistryEligible = true)
{
    public string? CurrentVersion => ResolutionAmbiguous
        ? null
        : ResolvedVersion ?? (Ecosystem == PackageEcosystem.Python ? PythonPinnedVersion(DeclaredVersion) : DeclaredVersion);

    public string? AdvisoryVersion => ResolutionAmbiguous ? null : ResolvedVersion;

    private static string? PythonPinnedVersion(string requirement)
    {
        var match = Regex.Match(requirement,
            @"^[A-Za-z0-9._-]+(?:\[[A-Za-z0-9._,-]+\])?(?:===|==)(?<version>[0-9][A-Za-z0-9.+-]*)$",
            RegexOptions.CultureInvariant);
        return match.Success ? match.Groups["version"].Value : null;
    }
}

public sealed record DependencyUpdateAssessment(
    PackageUpdateInput Package,
    PackageRegistryCheck Check);

public sealed record DependencyUpdateProjectInventory(
    IReadOnlyList<PackageUpdateInput> Packages,
    IReadOnlyList<string> Notices);

public sealed record DependencyUpdatePlan(
    DependencyUpdatePlanStatus Status,
    string ProjectRoot,
    string FilePath,
    string RelativePath,
    string? ExpectedFingerprint,
    string? TargetVersion,
    string Diff,
    string? Notice,
    string? OriginalContent,
    string? UpdatedContent)
{
    public bool CanApply => Status == DependencyUpdatePlanStatus.Ready;
}

public sealed class DependencyUpdateService(PackageRegistryClient registryClient)
{
    private const int MaximumManifestBytes = 1_048_576;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public DependencyUpdateProjectInventory AnalyzeProject(string projectPath)
    {
        var packages = new List<PackageUpdateInput>();
        var notices = new List<string>();
        var nuget = LocalNuGetDependencyAnalyzer.Analyze(projectPath);
        AddStatus("NuGet", nuget.Status.ToString(), nuget.Notices, notices);
        foreach (var package in nuget.Dependencies)
        {
            var versions = nuget.Dependencies
                .Where(item => string.Equals(item.Id, package.Id, StringComparison.OrdinalIgnoreCase))
                .SelectMany(item => item.ResolvedVersions).Select(item => item.Version).Distinct(StringComparer.Ordinal)
                .Take(2).ToArray();
            packages.Add(new(package.Id, PackageEcosystem.NuGet, package.DeclaredVersion,
                versions.Length == 1 ? versions[0] : null,
                package.DeclarationFile,
                package.VersionSource switch
                {
                    NuGetVersionSource.CentralPackageVersion => PackageDeclarationStyle.NuGetCentral,
                    NuGetVersionSource.VersionOverride => PackageDeclarationStyle.NuGetOverride,
                    _ => PackageDeclarationStyle.NuGetReference
                }, IsConditional: package.Condition is not null, ResolutionAmbiguous: versions.Length > 1));
        }

        var npm = LocalNpmDependencyAnalyzer.Analyze(projectPath);
        AddStatus("npm", npm.Status.ToString(), npm.Notices, notices);
        foreach (var package in npm.Dependencies)
        {
            packages.Add(new(package.Name, PackageEcosystem.Npm, package.DeclaredVersion,
                package.ResolvedVersion?.Version, package.DeclarationFile, PackageDeclarationStyle.NpmManifest,
                PublicRegistryEligible: DependencyUpdatePolicy.TryParseStableVersion(package.DeclaredVersion, out _)));
        }

        var python = LocalPythonDependencyAnalyzer.Analyze(projectPath);
        AddStatus("Python", python.Status.ToString(), python.Notices, notices);
        foreach (var package in python.Dependencies)
        {
            packages.Add(new(package.Name, PackageEcosystem.Python, package.DeclaredRequirement,
                package.ResolvedVersion?.Version, package.DeclarationFile,
                Path.GetFileName(package.DeclarationFile) == "requirements.txt"
                    ? PackageDeclarationStyle.PythonRequirements
                    : PackageDeclarationStyle.PythonProject,
                LineNumber: package.LineNumber));
        }

        var cargo = LocalCargoDependencyAnalyzer.Analyze(projectPath);
        AddStatus("Cargo", cargo.Status.ToString(), cargo.Notices, notices);
        foreach (var package in cargo.Dependencies)
        {
            packages.Add(new(package.Name, PackageEcosystem.Cargo, package.DeclaredVersion ?? "",
                package.ResolvedVersion?.Version, package.DeclarationFile, PackageDeclarationStyle.CargoToml,
                package.DeclaredName,
                PublicRegistryEligible: package.Source == CargoDependencySource.CratesIo));
        }

        return new(packages, notices);
    }

    public async Task<DependencyUpdateAssessment> CheckAsync(
        PackageUpdateInput package,
        bool explicitNetworkConsent,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(package);
        if (!package.PublicRegistryEligible)
        {
            return new(package, new(PackageRegistryStatus.Unverified, "",
                [], new(DependencyUpdateStatus.Unverified, package.CurrentVersion, null,
                    "Source non vérifiée : seule une source publique officielle prise en charge peut être consultée."),
                PackageAdvisoryStatus.Unverified, "https://api.osv.dev", [],
                "Aucune requête réseau n’a été effectuée pour une dépendance locale, Git ou un registre personnalisé."));
        }

        var check = await registryClient.CheckAsync(package.Ecosystem, package.Name, package.CurrentVersion,
            package.AdvisoryVersion, explicitNetworkConsent, cancellationToken).ConfigureAwait(false);
        return new(package, check);
    }

    public DependencyUpdatePlan CreatePlan(string projectRoot, PackageUpdateInput package, string targetVersion)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetVersion);
        if (package.IsConditional || package.ResolutionAmbiguous || !package.PublicRegistryEligible)
        {
            return FailedPlan(DependencyUpdatePlanStatus.Unsupported, projectRoot, package.DeclarationFile,
                Path.GetFileName(package.DeclarationFile),
                "La déclaration est conditionnelle, d’une source non prise en charge ou la version résolue est ambiguë.");
        }

        if (string.IsNullOrWhiteSpace(projectRoot) || string.IsNullOrWhiteSpace(package.DeclarationFile)
            || !Path.IsPathFullyQualified(projectRoot) || !Path.IsPathFullyQualified(package.DeclarationFile))
        {
            return FailedPlan(DependencyUpdatePlanStatus.Unavailable, projectRoot, package.DeclarationFile,
                Path.GetFileName(package.DeclarationFile), "Les chemins du plan doivent être absolus.");
        }

        string root;
        string file;
        try
        {
            root = Path.GetFullPath(projectRoot);
            file = Path.GetFullPath(package.DeclarationFile);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return FailedPlan(DependencyUpdatePlanStatus.Unavailable, projectRoot, package.DeclarationFile,
                Path.GetFileName(package.DeclarationFile), "Les chemins du plan sont invalides.");
        }

        var decision = DependencyUpdatePolicy.Recommend(package.CurrentVersion, [targetVersion]);
        if (decision.Status != DependencyUpdateStatus.UpdateAvailable)
        {
            return FailedPlan(DependencyUpdatePlanStatus.Unsupported, root, file, Path.GetFileName(file),
                "La cible n’est pas une version stable plus récente de la même version majeure.");
        }

        try
        {
            var relativePath = GetSafeRelativePath(root, file);
            if (!IsSupportedDestination(package, file))
            {
                return FailedPlan(DependencyUpdatePlanStatus.Unsupported, root, file, relativePath,
                    "Le type de manifeste ou de déclaration n’est pas pris en charge.");
            }

            EnsureNoLinks(root, file);
            using var stream = SafeLocalFile.OpenRead(file);
            if (!stream.CanSeek || stream.Length is < 1 or > MaximumManifestBytes)
            {
                return FailedPlan(DependencyUpdatePlanStatus.Unsupported, root, file, relativePath,
                    "Le manifeste est vide ou dépasse la limite de taille.");
            }

            var bytes = new byte[(int)stream.Length];
            stream.ReadExactly(bytes);
            var hasBom = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble);
            var text = StrictUtf8.GetString(hasBom ? bytes.AsSpan(Encoding.UTF8.Preamble.Length) : bytes);
            var replacement = BuildReplacement(text, package, targetVersion);
            if (replacement is null)
            {
                return FailedPlan(DependencyUpdatePlanStatus.Unsupported, root, file, relativePath,
                    "Cette déclaration n’est pas modifiable sans ambiguïté ; aucun fichier ne sera écrit.");
            }

            var updated = text[..replacement.Start] + replacement.Value + text[(replacement.Start + replacement.Length)..];
            if (!ValidateReplacement(text, updated, package, replacement))
            {
                return FailedPlan(DependencyUpdatePlanStatus.Unsupported, root, file, relativePath,
                    "La modification ne correspond pas à une déclaration de dépendance reconnue.");
            }

            if (updated == text)
            {
                return FailedPlan(DependencyUpdatePlanStatus.Unsupported, root, file, relativePath,
                    "La version cible ne modifie pas la déclaration.");
            }

            return new(DependencyUpdatePlanStatus.Ready, root, file, relativePath,
                Convert.ToHexString(SHA256.HashData(bytes)), targetVersion,
                CreateDiff(relativePath, text, replacement.Start, replacement.Length, replacement.Value),
                "Seul le manifeste sera modifié. Aucun verrou, restauration, installation, script ou hook ne sera exécuté.",
                text, updated);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException or System.Security.SecurityException
            or DecoderFallbackException or XmlException or JsonException or TomlException)
        {
            return FailedPlan(DependencyUpdatePlanStatus.Unavailable, root, file, Path.GetFileName(file),
                "Le manifeste n’est pas disponible dans une destination locale sûre.");
        }
    }

    public async Task ApplyAsync(
        DependencyUpdatePlan plan,
        string confirmedFingerprint,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (!plan.CanApply || plan.ExpectedFingerprint is null || plan.UpdatedContent is null)
        {
            throw new InvalidOperationException("Le plan n’est pas applicable.");
        }

        if (!FixedTimeEquals(plan.ExpectedFingerprint, confirmedFingerprint))
        {
            throw new InvalidOperationException("L’empreinte confirmée ne correspond pas au plan affiché.");
        }

        var relativePath = GetSafeRelativePath(plan.ProjectRoot, plan.FilePath);
        if (!string.Equals(relativePath, plan.RelativePath,
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
        {
            throw new IOException("La destination ne correspond plus au diff confirmé.");
        }

        EnsureNoLinks(plan.ProjectRoot, plan.FilePath);
        var originalBytes = await ReadBytesAsync(plan.FilePath, cancellationToken).ConfigureAwait(false);
        var current = Convert.ToHexString(SHA256.HashData(originalBytes));
        if (!FixedTimeEquals(plan.ExpectedFingerprint, current))
        {
            throw new IOException("Le manifeste a changé depuis la confirmation ; le plan doit être recalculé.");
        }

        var hadBom = originalBytes.AsSpan().StartsWith(Encoding.UTF8.Preamble);
        var contentBytes = StrictUtf8.GetBytes(plan.UpdatedContent);
        var output = hadBom ? Encoding.UTF8.Preamble.ToArray().Concat(contentBytes).ToArray() : contentBytes;
        UnixFileMode? originalMode = !OperatingSystem.IsWindows() ? File.GetUnixFileMode(plan.FilePath) : null;
        var temporary = Path.Combine(Path.GetDirectoryName(plan.FilePath)!,
            $".frameforge-update-{Guid.NewGuid():N}.tmp");
        try
        {
            var options = new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.Write,
                Share = FileShare.None,
                BufferSize = 8192,
                Options = FileOptions.Asynchronous | FileOptions.WriteThrough
            };
            if (!OperatingSystem.IsWindows())
            {
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            }

            await using (var stream = new FileStream(temporary, options))
            {
                await stream.WriteAsync(output, cancellationToken).ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
                stream.Flush(flushToDisk: true);
            }

            EnsureNoLinks(plan.ProjectRoot, plan.FilePath);
            current = await ReadFingerprintAsync(plan.FilePath, cancellationToken).ConfigureAwait(false);
            if (!FixedTimeEquals(plan.ExpectedFingerprint, current))
            {
                throw new IOException("Le manifeste a changé pendant la confirmation ; aucune modification n’a été appliquée.");
            }

            if (!OperatingSystem.IsWindows() && originalMode is { } mode)
            {
                if (File.GetUnixFileMode(plan.FilePath) != mode)
                {
                    throw new IOException("Les permissions du manifeste ont changé depuis le plan.");
                }

                File.SetUnixFileMode(temporary, mode);
            }

            File.Move(temporary, plan.FilePath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }
        }
    }

    private static Replacement? BuildReplacement(string text, PackageUpdateInput package, string targetVersion)
    {
        if (!DependencyUpdatePolicy.TryParseStableVersion(targetVersion, out var normalized)
            || !string.Equals(normalized, targetVersion, StringComparison.Ordinal))
        {
            return null;
        }

        var name = Regex.Escape(package.DeclarationName ?? package.Name);
        var declared = Regex.Escape(package.DeclaredVersion);
        var pattern = package.DeclarationStyle switch
        {
            PackageDeclarationStyle.NuGetReference or PackageDeclarationStyle.NuGetCentral =>
                $@"(?<prefix><(?:[A-Za-z_][\w.-]*:)?(?:PackageReference|PackageVersion)\b(?=[^>]*\bInclude\s*=\s*['""]{name}['""])[^>\r\n]*?\bVersion\s*=\s*['""]){declared}(?<suffix>['""])",
            PackageDeclarationStyle.NuGetOverride =>
                $@"(?<prefix><(?:[A-Za-z_][\w.-]*:)?PackageReference\b(?=[^>\r\n]*\bInclude\s*=\s*['""]{name}['""])[^>\r\n]*?\bVersionOverride\s*=\s*['""]){declared}(?<suffix>['""])",
            PackageDeclarationStyle.NpmManifest =>
                $@"(?<prefix>""{name}""\s*:\s*""){declared}(?<suffix>"")",
            PackageDeclarationStyle.PythonRequirements =>
                PythonRequirementPattern(package),
            PackageDeclarationStyle.CargoToml =>
                $@"(?<prefix>^[ \t]*{name}[ \t]*=[ \t]*""){declared}(?<suffix>"")",
            _ => null
        };
        if (pattern is null)
        {
            return null;
        }

        var options = RegexOptions.CultureInvariant | RegexOptions.Multiline;
        var matches = Regex.Matches(text, pattern, options);
        if (matches.Count != 1)
        {
            return null;
        }

        var match = matches[0];
        var versionPrefix = "";
        var versionSuffix = "";
        var spec = package.DeclaredVersion;
        if (package.Ecosystem == PackageEcosystem.NuGet)
        {
            var trimmed = spec.Trim();
            if (trimmed.Length >= 3 && trimmed[0] == '[' && trimmed[^1] == ']'
                && DependencyUpdatePolicy.TryParseStableVersion(trimmed[1..^1], out var pinned)
                && string.Equals(pinned, trimmed[1..^1], StringComparison.Ordinal))
            {
                versionPrefix = "[";
                versionSuffix = "]";
            }
            else if (!DependencyUpdatePolicy.TryParseStableVersion(trimmed, out var exact)
                || !string.Equals(exact, trimmed, StringComparison.Ordinal))
            {
                return null;
            }
        }
        else if (package.Ecosystem == PackageEcosystem.Npm)
        {
            versionPrefix = spec.StartsWith('^') || spec.StartsWith('~') ? spec[..1] : "";
            if (spec.Length > 0 && !char.IsAsciiDigit(spec[0]) && versionPrefix.Length == 0)
            {
                return null;
            }
        }
        else if (package.Ecosystem == PackageEcosystem.Python)
        {
            var requirement = Regex.Match(spec,
                @"^(?<name>[A-Za-z0-9._-]+)(?:\[[A-Za-z0-9._,-]+\])?(?<operator>===|==)(?<version>[0-9][A-Za-z0-9.+-]*)$",
                RegexOptions.CultureInvariant);
            if (!requirement.Success)
            {
                return null;
            }

            if (package.LineNumber is not > 0)
            {
                return null;
            }

            var lineStart = GetLineStart(text, match.Index);
            var lineEnd = GetLineEnd(text, match.Index);
            if (text[lineStart..lineEnd].TrimStart().StartsWith('#'))
            {
                return null;
            }
        }
        else if (package.Ecosystem == PackageEcosystem.Cargo)
        {
            if (spec.Length == 0 || !char.IsAsciiDigit(spec[0]))
            {
                return null;
            }
        }

        var replacement = versionPrefix + targetVersion + versionSuffix;
        var captureStart = match.Groups["prefix"].Index;
        var valueStart = captureStart + match.Groups["prefix"].Length;
        return new(valueStart, match.Groups[0].Length - match.Groups["prefix"].Length
            - match.Groups["suffix"].Length, replacement);
    }

    private static string? PythonRequirementPattern(PackageUpdateInput package)
    {
        if (package.LineNumber is not > 0)
        {
            return null;
        }

        var normalized = Regex.Match(package.DeclaredVersion,
            @"^(?<name>[A-Za-z0-9._-]+)(?:\[[A-Za-z0-9._,-]+\])?(?<operator>===|==)(?<version>[0-9][A-Za-z0-9.+-]*)$",
            RegexOptions.CultureInvariant);
        if (!normalized.Success)
        {
            return null;
        }

        var name = Regex.Escape(normalized.Groups["name"].Value);
        var comparisonOperator = Regex.Escape(normalized.Groups["operator"].Value);
        var version = Regex.Escape(normalized.Groups["version"].Value);
        return $@"(?<prefix>^[ \t]*{name}(?:\[[^\]\r\n]+\])?[ \t]*{comparisonOperator}[ \t]*){version}(?<suffix>[ \t]*(?:;[^\r\n]*)?(?:[ \t]+#.*)?[ \t]*\r?)$";
    }

    private static bool ValidateReplacement(string original, string updated, PackageUpdateInput package, Replacement replacement)
    {
        switch (package.DeclarationStyle)
        {
            case PackageDeclarationStyle.NuGetReference:
            case PackageDeclarationStyle.NuGetOverride:
            case PackageDeclarationStyle.NuGetCentral:
                using (var reader = XmlReader.Create(new StringReader(original), new XmlReaderSettings
                {
                    DtdProcessing = DtdProcessing.Prohibit,
                    XmlResolver = null,
                    MaxCharactersInDocument = MaximumManifestBytes
                }))
                {
                    var document = XDocument.Load(reader, LoadOptions.SetLineInfo);
                    var tag = package.DeclarationStyle == PackageDeclarationStyle.NuGetCentral
                        ? "PackageVersion" : "PackageReference";
                    var attribute = package.DeclarationStyle == PackageDeclarationStyle.NuGetOverride
                        ? "VersionOverride" : "Version";
                    var matches = document.Descendants().Where(element =>
                        element.Name.LocalName == tag
                        && string.Equals((string?)element.Attribute("Include"), package.Name, StringComparison.OrdinalIgnoreCase)
                        && element.Parent?.Name.LocalName == "ItemGroup"
                        && !element.AncestorsAndSelf().Any(item => item.Attribute("Condition") is not null)
                        && (string?)element.Attribute(attribute) == package.DeclaredVersion).ToArray();
                    if (matches.Length != 1 || matches[0] is not IXmlLineInfo lineInfo
                        || !lineInfo.HasLineInfo())
                    {
                        return false;
                    }

                    var start = IndexAtLine(original, lineInfo.LineNumber) + lineInfo.LinePosition - 1;
                    var end = original.IndexOf('>', start);
                    return start >= 0 && end >= replacement.Start && start <= replacement.Start;
                }

            case PackageDeclarationStyle.NpmManifest:
                using (var before = JsonDocument.Parse(original))
                using (var after = JsonDocument.Parse(updated))
                {
                    var changes = 0;
                    return JsonMatchesExceptDependency(before.RootElement, after.RootElement, [], package,
                        replacement.Value, ref changes) && changes == 1;
                }

            case PackageDeclarationStyle.CargoToml:
                if (original.Contains("\"\"\"", StringComparison.Ordinal)
                    || original.Contains("'''", StringComparison.Ordinal))
                {
                    return false;
                }

                var startOfLine = GetLineStart(original, replacement.Start);
                var preceding = original[..startOfLine].Split('\n');
                var header = preceding.Reverse().Select(line => line.Trim())
                    .FirstOrDefault(line => line.StartsWith('['));
                if (header is not ("[dependencies]" or "[dev-dependencies]" or "[build-dependencies]"))
                {
                    return false;
                }

                var section = header[1..^1];
                var beforeToml = TomlSerializer.Deserialize<TomlTable>(original);
                var afterToml = TomlSerializer.Deserialize<TomlTable>(updated);
                var name = package.DeclarationName ?? package.Name;
                return beforeToml is not null && afterToml is not null
                    && beforeToml.TryGetValue(section, out var beforeSection) && beforeSection is TomlTable beforeTable
                    && afterToml.TryGetValue(section, out var afterSection) && afterSection is TomlTable afterTable
                    && beforeTable.TryGetValue(name, out var oldValue) && oldValue is string oldText
                    && oldText == package.DeclaredVersion
                    && afterTable.TryGetValue(name, out var newValue) && newValue is string newText
                    && newText == replacement.Value;

            case PackageDeclarationStyle.PythonRequirements:
                return package.LineNumber is { } line
                    && IndexAtLine(original, line) == GetLineStart(original, replacement.Start);
            default:
                return false;
        }
    }

    private static int IndexAtLine(string text, int line)
    {
        var index = 0;
        for (var number = 1; number < line; number++)
        {
            index = text.IndexOf('\n', index);
            if (index < 0)
            {
                return -1;
            }

            index++;
        }

        return index;
    }

    private static bool JsonMatchesExceptDependency(JsonElement before, JsonElement after, List<string> path,
        PackageUpdateInput package, string replacement, ref int changes)
    {
        if (before.ValueKind != after.ValueKind)
        {
            return false;
        }

        if (before.ValueKind == JsonValueKind.Object)
        {
            var oldProperties = before.EnumerateObject().ToArray();
            var newProperties = after.EnumerateObject().ToArray();
            if (oldProperties.Length != newProperties.Length
                || oldProperties.Select(property => property.Name).Distinct(StringComparer.Ordinal).Count() != oldProperties.Length
                || newProperties.Select(property => property.Name).Distinct(StringComparer.Ordinal).Count() != newProperties.Length)
            {
                return false;
            }

            foreach (var property in oldProperties)
            {
                if (!after.TryGetProperty(property.Name, out var newValue))
                {
                    return false;
                }

                path.Add(property.Name);
                var equal = JsonMatchesExceptDependency(property.Value, newValue, path, package, replacement, ref changes);
                path.RemoveAt(path.Count - 1);
                if (!equal)
                {
                    return false;
                }
            }

            return true;
        }

        if (before.GetRawText() == after.GetRawText())
        {
            return true;
        }

        if (path.Count == 2 && (path[0] is "dependencies" or "devDependencies" or "optionalDependencies" or "peerDependencies")
            && path[1] == package.Name && before.ValueKind == JsonValueKind.String
            && before.GetString() == package.DeclaredVersion && after.GetString() == replacement)
        {
            changes++;
            return true;
        }

        return false;
    }

    private static string CreateDiff(string relativePath, string original, int start, int length, string replacement)
    {
        var lineStart = GetLineStart(original, start);
        var lineEnd = GetLineEnd(original, start);
        var originalLine = original[lineStart..lineEnd];
        var updatedLine = originalLine[..(start - lineStart)] + replacement
            + originalLine[(start - lineStart + length)..];
        var lineNumber = 1;
        for (var index = 0; index < lineStart; index++)
        {
            if (original[index] == '\n')
            {
                lineNumber++;
            }
        }

        return $"--- a/{relativePath}\n+++ b/{relativePath}\n@@ -{lineNumber},1 +{lineNumber},1 @@\n-{originalLine}\n+{updatedLine}";
    }

    private static int GetLineStart(string text, int index)
    {
        var start = text.LastIndexOf('\n', Math.Max(0, index - 1));
        return start < 0 ? 0 : start + 1;
    }

    private static int GetLineEnd(string text, int index)
    {
        var end = text.IndexOf('\n', index);
        return end < 0 ? text.Length : end > 0 && text[end - 1] == '\r' ? end - 1 : end;
    }

    private static string GetSafeRelativePath(string root, string file)
    {
        if (!Path.IsPathFullyQualified(root) || !Directory.Exists(root))
        {
            throw new DirectoryNotFoundException();
        }

        var relative = Path.GetRelativePath(root, file);
        if (Path.IsPathRooted(relative) || relative == ".."
            || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            || relative.StartsWith(".." + Path.AltDirectorySeparatorChar, StringComparison.Ordinal))
        {
            throw new IOException("La destination sort du dossier du projet.");
        }

        return relative;
    }

    private static void EnsureNoLinks(string root, string file)
    {
        _ = GetSafeRelativePath(root, file);
        for (var ancestor = new DirectoryInfo(root); ancestor is not null; ancestor = ancestor.Parent)
        {
            if (ancestor.Exists)
            {
                RequireNotLink(ancestor.FullName);
            }
        }

        var current = new DirectoryInfo(root);
        RequireNotLink(current.FullName);
        foreach (var part in Path.GetRelativePath(root, Path.GetDirectoryName(file)!).Split(Path.DirectorySeparatorChar))
        {
            if (part is "" or ".")
            {
                continue;
            }

            current = new DirectoryInfo(Path.Combine(current.FullName, part));
            RequireNotLink(current.FullName);
        }

        RequireNotLink(file);
    }

    private static void RequireNotLink(string path)
    {
        var attributes = File.GetAttributes(path);
        if ((attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory | FileAttributes.Device)) != 0
            && !Directory.Exists(path))
        {
            throw new IOException("Les liens et périphériques ne sont pas des destinations autorisées.");
        }

        if ((attributes & FileAttributes.ReparsePoint) != 0)
        {
            throw new IOException("Les liens symboliques sont interdits.");
        }
    }

    private static async Task<string> ReadFingerprintAsync(string file, CancellationToken cancellationToken)
    {
        var bytes = await ReadBytesAsync(file, cancellationToken).ConfigureAwait(false);
        return Convert.ToHexString(SHA256.HashData(bytes));
    }

    private static async Task<byte[]> ReadBytesAsync(string file, CancellationToken cancellationToken)
    {
        await using var stream = SafeLocalFile.OpenRead(file);
        if (!stream.CanSeek || stream.Length is < 1 or > MaximumManifestBytes)
        {
            throw new IOException("Le manifeste est vide ou dépasse la limite de taille.");
        }

        var buffer = new byte[(int)stream.Length];
        await stream.ReadExactlyAsync(buffer, cancellationToken).ConfigureAwait(false);
        return buffer;
    }

    private static bool FixedTimeEquals(string expected, string actual)
    {
        try
        {
            return CryptographicOperations.FixedTimeEquals(Convert.FromHexString(expected), Convert.FromHexString(actual));
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static void AddStatus(string ecosystem, string status, IReadOnlyList<string> sourceNotices, List<string> notices)
    {
        if (status is not ("Success" or "Missing"))
        {
            notices.Add($"{ecosystem} : inventaire {status.ToLowerInvariant()}, mise à jour non vérifiée.");
        }

        if (status != "Missing")
        {
            notices.AddRange(sourceNotices.Select(notice => $"{ecosystem} : {notice}"));
        }
    }

    private static bool IsSupportedDestination(PackageUpdateInput package, string file)
    {
        var fileName = Path.GetFileName(file);
        return package.DeclarationStyle switch
        {
            PackageDeclarationStyle.NuGetReference =>
                package.Ecosystem == PackageEcosystem.NuGet
                && IsDotNetProjectExtension(Path.GetExtension(file)),
            PackageDeclarationStyle.NuGetCentral =>
                package.Ecosystem == PackageEcosystem.NuGet && fileName == "Directory.Packages.props",
            PackageDeclarationStyle.NuGetOverride =>
                package.Ecosystem == PackageEcosystem.NuGet
                && IsDotNetProjectExtension(Path.GetExtension(file)),
            PackageDeclarationStyle.NpmManifest =>
                package.Ecosystem == PackageEcosystem.Npm && fileName == "package.json",
            PackageDeclarationStyle.PythonRequirements =>
                package.Ecosystem == PackageEcosystem.Python && fileName == "requirements.txt",
            PackageDeclarationStyle.PythonProject => false,
            PackageDeclarationStyle.CargoToml =>
                package.Ecosystem == PackageEcosystem.Cargo && fileName == "Cargo.toml",
            _ => false
        };
    }

    private static bool IsDotNetProjectExtension(string extension) =>
        extension.Equals(".csproj", StringComparison.OrdinalIgnoreCase)
        || extension.Equals(".fsproj", StringComparison.OrdinalIgnoreCase)
        || extension.Equals(".vbproj", StringComparison.OrdinalIgnoreCase);

    private static DependencyUpdatePlan FailedPlan(
        DependencyUpdatePlanStatus status, string root, string file, string relativePath, string notice) =>
        new(status, root, file, relativePath, null, null, "", notice, null, null);

    private sealed record Replacement(int Start, int Length, string Value);
}

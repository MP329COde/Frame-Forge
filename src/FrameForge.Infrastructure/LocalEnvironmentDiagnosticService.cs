using System.Text.RegularExpressions;
using FrameForge.Core;

namespace FrameForge.Infrastructure;

public enum LocalDiagnosticFindingKind
{
    MissingRequiredTool,
    IncompatibleToolVersion,
    DependencyInventoryIssue,
    DependencyFreshness,
    SecurityAdvisoryCoverage
}

public enum LocalDiagnosticFindingStatus
{
    Issue,
    Unverified
}

public sealed record LocalDiagnosticFinding(
    LocalDiagnosticFindingKind Kind,
    LocalDiagnosticFindingStatus Status,
    string Subject,
    string Details);

public sealed record LocalEnvironmentDiagnosticReport(
    LocalEnvironmentDiagnostic Environment,
    IReadOnlyList<LocalDiagnosticFinding> Findings)
{
    public bool HasIssues => Findings.Any(finding => finding.Status == LocalDiagnosticFindingStatus.Issue);
}

public sealed class LocalEnvironmentDiagnosticService
{
    private static readonly Regex NumericVersionPattern = new(
        @"^(?<version>\d+(?:\.\d+){1,3})(?<suffix>[-+].*)?$",
        RegexOptions.CultureInvariant,
        TimeSpan.FromMilliseconds(100));

    private readonly LocalEnvironmentDoctor doctor;
    private readonly RecipeCatalog recipes;

    public LocalEnvironmentDiagnosticService(
        LocalEnvironmentDoctor? doctor = null,
        RecipeCatalog? recipes = null)
    {
        this.doctor = doctor ?? new LocalEnvironmentDoctor();
        this.recipes = recipes ?? RecipeCatalog.LoadEmbedded();
    }

    public async Task<LocalEnvironmentDiagnosticReport> DiagnoseAsync(
        string? projectPath = null,
        CancellationToken cancellationToken = default)
    {
        if (projectPath is not null
            && (!Path.IsPathFullyQualified(projectPath)
                || projectPath.StartsWith(@"\\", StringComparison.Ordinal)
                || projectPath.StartsWith("//", StringComparison.Ordinal)))
        {
            throw new ArgumentException("Le chemin du projet doit être local et absolu.", nameof(projectPath));
        }

        var environment = await doctor.CheckAsync(cancellationToken);
        var findings = new List<LocalDiagnosticFinding>();
        AddRequiredEnvironmentChecks(environment, findings);
        AddRecipeToolFindings(environment, findings);

        if (projectPath is not null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            AddDependencyFindings(projectPath, findings);
        }

        return new LocalEnvironmentDiagnosticReport(
            environment,
            Array.AsReadOnly(findings.ToArray()));
    }

    private static void AddRequiredEnvironmentChecks(
        LocalEnvironmentDiagnostic environment,
        List<LocalDiagnosticFinding> findings)
    {
        foreach (var check in environment.Checks.Where(check => check.Required && !check.Available))
        {
            if (check.Name == ".NET SDK 10")
            {
                continue;
            }

            findings.Add(new LocalDiagnosticFinding(
                LocalDiagnosticFindingKind.MissingRequiredTool,
                LocalDiagnosticFindingStatus.Issue,
                check.Name,
                check.Details));
        }
    }

    private void AddRecipeToolFindings(
        LocalEnvironmentDiagnostic environment,
        List<LocalDiagnosticFinding> findings)
    {
        foreach (var recipe in recipes.Recipes)
        {
            var requirements = GetToolRequirements(recipe);
            foreach (var (tool, ranges) in requirements)
            {
                var checkName = GetEnvironmentCheckName(tool);
                var check = environment.Checks.FirstOrDefault(item => item.Name == checkName);
                var subject = $"{recipe.Name} — {checkName}";
                if (check is null || !check.Available)
                {
                    findings.Add(new LocalDiagnosticFinding(
                        LocalDiagnosticFindingKind.MissingRequiredTool,
                        LocalDiagnosticFindingStatus.Issue,
                        subject,
                        check?.Details ?? "Aucune vérification locale n’est disponible pour cet outil."));
                    continue;
                }

                if (ranges.Count == 0)
                {
                    continue;
                }

                var parsedVersions = check.DetectedVersions
                    .Select(TryParseVersion)
                    .ToArray();
                if (parsedVersions.Any(version => version is null)
                    && !check.DetectedVersions.All(version => TryParseVersion(version) is not null))
                {
                    findings.Add(new LocalDiagnosticFinding(
                        LocalDiagnosticFindingKind.IncompatibleToolVersion,
                        LocalDiagnosticFindingStatus.Unverified,
                        subject,
                        $"La compatibilité de la sortie locale « {string.Join(", ", check.DetectedVersions)} » ne peut pas être établie."));
                    continue;
                }

                var versions = parsedVersions
                    .Where(version => version.HasValue)
                    .Select(version => version.GetValueOrDefault())
                    .ToArray();
                if (versions.Length == 0)
                {
                    findings.Add(new LocalDiagnosticFinding(
                        LocalDiagnosticFindingKind.IncompatibleToolVersion,
                        LocalDiagnosticFindingStatus.Unverified,
                        subject,
                        "Aucune version locale structurée n’est disponible pour comparer la plage de la recette."));
                    continue;
                }

                var comparableVersions = versions.Where(version => !version.IsPrerelease).ToArray();
                if (comparableVersions.Any(version =>
                    ranges.Any(range => IsVersionInRange(version.Value, range))))
                {
                    continue;
                }

                if (comparableVersions.Length != versions.Length)
                {
                    findings.Add(new LocalDiagnosticFinding(
                        LocalDiagnosticFindingKind.IncompatibleToolVersion,
                        LocalDiagnosticFindingStatus.Unverified,
                        subject,
                        $"La recette exige une version dans ses plages déclarées ; la sortie locale comprend une préversion : {string.Join(", ", check.DetectedVersions)}."));
                    continue;
                }

                findings.Add(new LocalDiagnosticFinding(
                    LocalDiagnosticFindingKind.IncompatibleToolVersion,
                    LocalDiagnosticFindingStatus.Issue,
                    subject,
                    $"Version(s) locale(s) incompatible(s) avec la recette : {string.Join(", ", check.DetectedVersions)}."));
            }
        }
    }

    private static Dictionary<RecipeTool, List<RecipeVersionRange>> GetToolRequirements(RecipeDefinition recipe)
    {
        var requirements = new Dictionary<RecipeTool, List<RecipeVersionRange>>();
        foreach (var requirement in recipe.RequiredTools)
        {
            AddToolRequirement(requirements, requirement.Tool, requirement.VersionRanges);
        }

        if (recipe.Generator is DotnetTemplateGenerator)
        {
            AddToolRequirement(requirements, RecipeTool.Dotnet, []);
        }
        if (recipe.Generator is CreateViteGenerator)
        {
            AddToolRequirement(requirements, RecipeTool.Npm, []);
            AddToolRequirement(requirements, RecipeTool.Node, []);
        }

        foreach (var step in recipe.Steps)
        {
            switch (step)
            {
                case RunExecutableRecipeStep executable:
                    AddToolRequirement(requirements, executable.Tool, []);
                    break;
                case AddPackageReferenceRecipeStep package:
                    AddToolRequirement(
                        requirements,
                        package.Manager == RecipePackageManager.Dotnet ? RecipeTool.Dotnet : RecipeTool.Npm,
                        []);
                    break;
                case InitializeGitRecipeStep:
                    AddToolRequirement(requirements, RecipeTool.Git, []);
                    break;
            }
        }

        return requirements;
    }

    private static void AddToolRequirement(
        IDictionary<RecipeTool, List<RecipeVersionRange>> requirements,
        RecipeTool tool,
        IReadOnlyList<RecipeVersionRange> ranges)
    {
        if (!requirements.TryGetValue(tool, out var existingRanges))
        {
            existingRanges = [];
            requirements.Add(tool, existingRanges);
        }

        existingRanges.AddRange(ranges);
    }

    private static string GetEnvironmentCheckName(RecipeTool tool) => tool switch
    {
        RecipeTool.Dotnet => ".NET SDK 10",
        RecipeTool.Npm => "npm",
        RecipeTool.Git => "Git",
        RecipeTool.Node => "Node.js",
        _ => throw new ArgumentOutOfRangeException(nameof(tool), tool, "Outil de recette inconnu.")
    };

    private static (Version Value, bool IsPrerelease)? TryParseVersion(string value)
    {
        var match = NumericVersionPattern.Match(value);
        if (!match.Success
            || !Version.TryParse(match.Groups["version"].Value, out var version)
            || version is null)
        {
            return null;
        }

        return (version, match.Groups["suffix"].Success && match.Groups["suffix"].Value.StartsWith("-", StringComparison.Ordinal));
    }

    private static bool IsVersionInRange(Version version, RecipeVersionRange range)
    {
        if (range.MinimumVersion is not null
            && Version.TryParse(range.MinimumVersion, out var minimum)
            && (version < minimum || (version == minimum && !range.IncludeMinimum)))
        {
            return false;
        }

        if (range.MaximumVersion is not null
            && Version.TryParse(range.MaximumVersion, out var maximum)
            && (version > maximum || (version == maximum && !range.IncludeMaximum)))
        {
            return false;
        }

        return true;
    }

    private static void AddDependencyFindings(
        string projectPath,
        List<LocalDiagnosticFinding> findings)
    {
        AddNpmFindings(LocalNpmDependencyAnalyzer.Analyze(projectPath), findings);
        AddNuGetFindings(LocalNuGetDependencyAnalyzer.Analyze(projectPath), findings);
        AddPythonFindings(LocalPythonDependencyAnalyzer.Analyze(projectPath), findings);
        AddCargoFindings(LocalCargoDependencyAnalyzer.Analyze(projectPath), findings);

    }

    private static void AddNpmFindings(NpmAnalysisResult analysis, List<LocalDiagnosticFinding> findings)
    {
        if (analysis.Status == NpmAnalysisStatus.Missing)
        {
            return;
        }

        if (analysis.Status != NpmAnalysisStatus.Success)
        {
            AddUnavailableInventory("npm", analysis.Status.ToString(), findings);
            return;
        }

        if (analysis.Dependencies.Count > 0)
        {
            AddUnverifiedDependencyChecks(findings);
        }

        if (analysis.LockStatus == NpmLockStatus.Missing && analysis.Dependencies.Count > 0)
        {
            AddInventoryIssue("package-lock.json", "Des dépendances sont déclarées, mais aucun verrou npm local n’est présent.", findings);
        }
        else
        {
            foreach (var dependency in analysis.Dependencies)
            {
                if (dependency.ResolutionStatus == NpmResolutionStatus.Missing)
                {
                    AddInventoryIssue(dependency.Name, "La dépendance déclarée n’a pas de version résolue dans le verrou local.", findings);
                }
                else if (dependency.ResolutionStatus == NpmResolutionStatus.Unsupported)
                {
                    AddUnverifiedInventory(dependency.Name, "La forme de résolution locale n’est pas prise en charge.", findings);
                }
            }
        }
    }

    private static void AddNuGetFindings(NuGetAnalysisResult analysis, List<LocalDiagnosticFinding> findings)
    {
        if (analysis.Status == NuGetAnalysisStatus.Missing)
        {
            return;
        }

        if (analysis.Status != NuGetAnalysisStatus.Success)
        {
            AddUnavailableInventory("NuGet", analysis.Status.ToString(), findings);
            return;
        }

        if (analysis.Dependencies.Count == 0)
        {
            return;
        }

        AddUnverifiedDependencyChecks(findings);
        foreach (var dependency in analysis.Dependencies.Where(dependency => dependency.ResolvedVersions.Count == 0))
        {
            AddUnverifiedInventory(dependency.Id, "Aucune résolution locale visible dans project.assets.json ou packages.lock.json.", findings);
        }
    }

    private static void AddPythonFindings(PythonAnalysisResult analysis, List<LocalDiagnosticFinding> findings)
    {
        if (analysis.Status == PythonAnalysisStatus.Missing)
        {
            return;
        }

        if (analysis.Status != PythonAnalysisStatus.Success)
        {
            AddUnavailableInventory("Python", analysis.Status.ToString(), findings);
            return;
        }

        if (analysis.Dependencies.Count > 0)
        {
            AddUnverifiedDependencyChecks(findings);
        }

        if (analysis.LockStatus == PythonLockStatus.Missing && analysis.Dependencies.Count > 0)
        {
            AddInventoryIssue("uv.lock", "Des dépendances sont déclarées, mais aucun verrou uv local n’est présent.", findings);
        }
        else
        {
            foreach (var dependency in analysis.Dependencies)
            {
                if (dependency.ResolutionStatus == PythonResolutionStatus.Missing)
                {
                    AddInventoryIssue(dependency.Name, "La dépendance déclarée n’a pas de version résolue dans le verrou local.", findings);
                }
                else if (dependency.ResolutionStatus == PythonResolutionStatus.Unsupported)
                {
                    AddUnverifiedInventory(dependency.Name, "La forme de résolution locale n’est pas prise en charge.", findings);
                }
            }
        }
    }

    private static void AddCargoFindings(CargoAnalysisResult analysis, List<LocalDiagnosticFinding> findings)
    {
        if (analysis.Status == CargoAnalysisStatus.Missing)
        {
            return;
        }

        if (analysis.Status != CargoAnalysisStatus.Success)
        {
            AddUnavailableInventory("Cargo", analysis.Status.ToString(), findings);
            return;
        }

        if (analysis.Dependencies.Count > 0)
        {
            AddUnverifiedDependencyChecks(findings);
        }

        if (analysis.LockStatus == CargoLockStatus.Missing && analysis.Dependencies.Count > 0)
        {
            AddInventoryIssue("Cargo.lock", "Des dépendances sont déclarées, mais aucun verrou Cargo local n’est présent.", findings);
        }
        else
        {
            foreach (var dependency in analysis.Dependencies)
            {
                if (dependency.ResolutionStatus == CargoResolutionStatus.Missing)
                {
                    AddInventoryIssue(dependency.Name, "La dépendance déclarée n’a pas de version résolue dans le verrou local.", findings);
                }
                else if (dependency.ResolutionStatus == CargoResolutionStatus.Unsupported)
                {
                    AddUnverifiedInventory(dependency.Name, "La forme de résolution locale n’est pas prise en charge.", findings);
                }
            }
        }
    }

    private static void AddUnavailableInventory(string ecosystem, string status, List<LocalDiagnosticFinding> findings)
    {
        AddUnverifiedDependencyChecks(findings);
        findings.Add(new LocalDiagnosticFinding(
            LocalDiagnosticFindingKind.DependencyInventoryIssue,
            LocalDiagnosticFindingStatus.Unverified,
            "Dépendances du projet",
            $"L’inventaire {ecosystem} n’a pas pu être établi localement (état : {status})."));
    }

    private static void AddInventoryIssue(string subject, string details, List<LocalDiagnosticFinding> findings) =>
        findings.Add(new LocalDiagnosticFinding(
            LocalDiagnosticFindingKind.DependencyInventoryIssue,
            LocalDiagnosticFindingStatus.Issue,
            subject,
            details));

    private static void AddUnverifiedInventory(string subject, string details, List<LocalDiagnosticFinding> findings) =>
        findings.Add(new LocalDiagnosticFinding(
            LocalDiagnosticFindingKind.DependencyInventoryIssue,
            LocalDiagnosticFindingStatus.Unverified,
            subject,
            details));

    private static void AddUnverifiedDependencyChecks(List<LocalDiagnosticFinding> findings)
    {
        if (!findings.Any(finding => finding.Kind == LocalDiagnosticFindingKind.DependencyFreshness))
        {
            findings.Add(new LocalDiagnosticFinding(
                LocalDiagnosticFindingKind.DependencyFreshness,
                LocalDiagnosticFindingStatus.Unverified,
                "Fraîcheur des dépendances",
                "Non vérifiée par le diagnostic local. Consultez chaque paquet dans Dépendances après consentement."));
        }

        if (!findings.Any(finding => finding.Kind == LocalDiagnosticFindingKind.SecurityAdvisoryCoverage))
        {
            findings.Add(new LocalDiagnosticFinding(
                LocalDiagnosticFindingKind.SecurityAdvisoryCoverage,
                LocalDiagnosticFindingStatus.Unverified,
                "Alertes de sécurité",
                "Non vérifiées par le diagnostic local. Consultez chaque paquet dans Dépendances après consentement."));
        }
    }
}

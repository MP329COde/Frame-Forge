using System.Text.RegularExpressions;

namespace FrameForge.Core;

public sealed record PlannedModule(
    ModuleDefinition Definition,
    bool IsAutomaticallyAdded,
    IReadOnlyList<string> RequiredBy,
    string Explanation);

public enum PlannedToolStatus
{
    NotChecked,
    Available,
    Missing,
    Incompatible,
    CheckFailed
}

public sealed record RecipeToolCheckResult(
    IReadOnlyList<string> DetectedVersions,
    string? Error = null,
    bool IsMissing = false);

public sealed record PlannedTool(
    RecipeTool Tool,
    IReadOnlyList<RecipeVersionRange> RequiredVersionRanges,
    IReadOnlyList<string> DetectedVersions,
    PlannedToolStatus Status,
    string? Details);

public sealed record PlannedCommand(
    string Executable,
    IReadOnlyList<string> Arguments,
    bool RequiresNetwork,
    string Purpose);

public enum PlannedFileAction
{
    Create,
    Modify,
    CreateAndModify
}

public sealed record PlannedFile(
    string Path,
    PlannedFileAction Action,
    string Purpose,
    string? Content = null);

public sealed record PlannedPackage(
    string PackageId,
    string Version,
    RecipePackageManager? Manager,
    string Source);

public sealed record PlannedVariable(
    RecipeVariable Definition,
    string? Value,
    bool IsProvided);

public static class RecipeVariableSubstitutor
{
    public static bool CanSubstitute(string content, IReadOnlyList<PlannedVariable> variables) =>
        Regex.Matches(content, @"\{\{([A-Za-z_][A-Za-z0-9_]*)\}\}", RegexOptions.CultureInvariant)
            .All(match => variables.Any(variable => variable.Definition.Id == match.Groups[1].Value
                && variable.IsProvided && variable.Value is not null && !variable.Definition.Secret));

    public static string Substitute(string content, IReadOnlyList<PlannedVariable> variables)
    {
        var substituted = Regex.Replace(
            content,
            @"\{\{([A-Za-z_][A-Za-z0-9_]*)\}\}",
            match =>
            {
                var variableId = match.Groups[1].Value;
                var variable = variables.FirstOrDefault(item =>
                    string.Equals(item.Definition.Id, variableId, StringComparison.Ordinal));
                if (variable is null)
                {
                    throw new InvalidOperationException(
                        $"La recette référence la variable inconnue « {variableId} ».");
                }

                if (variable.Definition.Secret)
                {
                    throw new InvalidOperationException(
                        $"La recette ne peut pas substituer la variable secrète « {variableId} ».");
                }

                if (!variable.IsProvided || variable.Value is null)
                {
                    throw new InvalidOperationException(
                        $"Aucune valeur n'est fournie pour la variable « {variableId} » de la recette.");
                }

                return variable.Value;
            },
            RegexOptions.CultureInvariant);
        var remainder = Regex.Replace(content, @"\{\{([A-Za-z_][A-Za-z0-9_]*)\}\}", string.Empty, RegexOptions.CultureInvariant);
        if (remainder.Contains("{{", StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "La recette contient une variable qui ne respecte pas le format autorisé.");
        }

        if (substituted.Length > 128_000 || substituted.Contains('\0'))
        {
            throw new InvalidOperationException("Le contenu substitué dépasse les limites autorisées.");
        }

        return substituted;
    }
}

public sealed record PlannedRisk(string Message);

public sealed record ProjectPlanBlocker(string Code, string Message);

public static class ProjectPlanLabels
{
    public static string Tool(RecipeTool tool) =>
        tool switch
        {
            RecipeTool.Dotnet => ".NET",
            RecipeTool.Npm => "npm",
            RecipeTool.Git => "Git",
            RecipeTool.Node => "Node.js",
            _ => throw new ArgumentOutOfRangeException(nameof(tool))
        };

    public static string PackageManager(RecipePackageManager manager) =>
        manager switch
        {
            RecipePackageManager.Dotnet => ".NET",
            RecipePackageManager.Npm => "npm",
            _ => throw new ArgumentOutOfRangeException(nameof(manager))
        };

    public static string ToolStatus(PlannedToolStatus status) =>
        status switch
        {
            PlannedToolStatus.NotChecked => "non vérifié",
            PlannedToolStatus.Available => "disponible",
            PlannedToolStatus.Missing => "absent",
            PlannedToolStatus.Incompatible => "version incompatible",
            PlannedToolStatus.CheckFailed => "échec de vérification",
            _ => throw new ArgumentOutOfRangeException(nameof(status))
        };

    public static string FileAction(PlannedFileAction action) =>
        action switch
        {
            PlannedFileAction.Create => "création",
            PlannedFileAction.Modify => "modification",
            PlannedFileAction.CreateAndModify => "création puis modification",
            _ => throw new ArgumentOutOfRangeException(nameof(action))
        };
}

public sealed class ProjectGenerationPlan
{
    private readonly byte[] recipeJson;

    internal ProjectGenerationPlan(
        string templateId,
        string recipeVersion,
        string projectName,
        string targetPath,
        string stagingPath,
        string executable,
        IReadOnlyList<string> arguments,
        IReadOnlyList<string> expectedFiles,
        bool requiresNetwork,
        IReadOnlyList<PlannedModule> modules,
        IReadOnlyList<ModuleResolutionIssue> moduleIssues,
        IReadOnlyList<PlannedCommand> commands,
        IReadOnlyList<PlannedFile> files,
        IReadOnlyList<PlannedPackage> packages,
        IReadOnlyList<PlannedTool> tools,
        IReadOnlyList<PlannedVariable> variables,
        IReadOnlyList<string> networkAccesses,
        IReadOnlyList<PlannedRisk> risks,
        IReadOnlyList<RecipeStep> recipeSteps,
        RecipeDefinition recipe,
        ProjectGenerationOptions options)
    {
        TemplateId = templateId;
        RecipeVersion = recipeVersion;
        ProjectName = projectName;
        TargetPath = targetPath;
        StagingPath = stagingPath;
        Executable = executable;
        Arguments = arguments;
        ExpectedFiles = expectedFiles;
        RequiresNetwork = requiresNetwork;
        Modules = modules;
        ModuleIssues = moduleIssues;
        Commands = commands;
        Files = files;
        Packages = packages;
        Tools = tools;
        Variables = variables;
        NetworkAccesses = networkAccesses;
        Risks = risks;
        RecipeSteps = recipeSteps;
        Options = options;
        recipeJson = RecipeLoader.Serialize(recipe);
    }

    public string TemplateId { get; }

    public ProjectGenerationOptions Options { get; }

    public string RecipeVersion { get; }

    public string ProjectName { get; }

    public string TargetPath { get; }

    public string StagingPath { get; }

    // Empty only when the recipe has no external generator.
    public string Executable { get; }

    public IReadOnlyList<string> Arguments { get; }

    public IReadOnlyList<string> ExpectedFiles { get; }

    public bool RequiresNetwork { get; }

    public IReadOnlyList<PlannedModule> Modules { get; }

    public IReadOnlyList<ModuleResolutionIssue> ModuleIssues { get; }

    public bool ModuleResolutionSucceeded => ModuleIssues.Count == 0;

    public IReadOnlyList<PlannedCommand> Commands { get; }

    public IReadOnlyList<PlannedFile> Files { get; }

    public IReadOnlyList<PlannedPackage> Packages { get; }

    public IReadOnlyList<PlannedTool> Tools { get; }

    public IReadOnlyList<PlannedTool> MissingTools =>
        Tools.Where(tool => tool.Status is PlannedToolStatus.Missing
            or PlannedToolStatus.Incompatible
            or PlannedToolStatus.CheckFailed).ToArray();

    public IReadOnlyList<PlannedVariable> Variables { get; }

    public IReadOnlyList<string> NetworkAccesses { get; }

    public IReadOnlyList<PlannedRisk> Risks { get; }

    public IReadOnlyList<RecipeStep> RecipeSteps { get; }

    public RecipeDefinition Recipe
    {
        get
        {
            using var stream = new MemoryStream(recipeJson, writable: false);
            return RecipeLoader.Load(stream);
        }
    }

    public bool HasUnimplementedRecipeSteps =>
        RecipeSteps.Any(step => step is not CopyTemplateRecipeStep
            and not CreateFileRecipeStep
            and not AddPackageReferenceRecipeStep
            and not InitializeGitRecipeStep
            and not SetStructuredValueRecipeStep
            {
                Format: RecipeFileFormat.Json or RecipeFileFormat.Xml
                    or RecipeFileFormat.Yaml or RecipeFileFormat.Toml
            });

    public IReadOnlyList<ProjectPlanBlocker> BlockingIssues
    {
        get
        {
            var blockers = new List<ProjectPlanBlocker>();
            blockers.AddRange(ModuleIssues.Select(issue =>
                new ProjectPlanBlocker($"module-{issue.Kind}", issue.Message)));
            blockers.AddRange(Variables.Where(variable => variable.Definition.Required && !variable.IsProvided)
                .Select(variable => new ProjectPlanBlocker("variable-required",
                    $"La variable obligatoire « {variable.Definition.Id} » n’est pas renseignée.")));
            if (RecipeSteps.OfType<CreateFileRecipeStep>()
                .Any(step => !RecipeVariableSubstitutor.CanSubstitute(step.Content, Variables)))
            {
                blockers.Add(new ProjectPlanBlocker("file-variable-required",
                    "Un fichier référence une variable dont la valeur n’est pas renseignée."));
            }

            if (HasUnimplementedRecipeSteps)
            {
                blockers.Add(new ProjectPlanBlocker(
                    "recipe-steps-unavailable",
                    "La recette contient des étapes déclaratives qui ne sont pas encore prises en charge par le moteur."));
            }

            blockers.AddRange(Tools
                .Where(tool => tool.Status != PlannedToolStatus.Available)
                .Select(tool => new ProjectPlanBlocker(
                    $"tool-{tool.Tool}-{tool.Status}",
                    tool.Status == PlannedToolStatus.NotChecked
                        ? $"La disponibilité de l'outil {ProjectPlanLabels.Tool(tool.Tool)} n'a pas été vérifiée."
                        : $"Outil {ProjectPlanLabels.Tool(tool.Tool)} : {tool.Details ?? ProjectPlanLabels.ToolStatus(tool.Status)}.")));
            return Array.AsReadOnly(blockers.ToArray());
        }
    }

    public bool IsExecutable => BlockingIssues.Count == 0;

    public ProjectGenerationPlan WithToolChecks(
        IReadOnlyDictionary<RecipeTool, RecipeToolCheckResult> toolChecks)
    {
        ArgumentNullException.ThrowIfNull(toolChecks);

        var checkedTools = Tools.Select(tool =>
        {
            if (!toolChecks.TryGetValue(tool.Tool, out var check))
            {
                return tool;
            }

            if (!string.IsNullOrWhiteSpace(check.Error))
            {
                return tool with
                {
                    DetectedVersions = check.DetectedVersions,
                    Status = check.IsMissing ? PlannedToolStatus.Missing : PlannedToolStatus.CheckFailed,
                    Details = check.Error
                };
            }

            if (check.DetectedVersions.Count == 0)
            {
                return tool with
                {
                    DetectedVersions = check.DetectedVersions,
                    Status = PlannedToolStatus.Missing,
                    Details = "Aucune version détectée."
                };
            }

            if (tool.RequiredVersionRanges.Count == 0
                || check.DetectedVersions.Any(version =>
                    tool.RequiredVersionRanges.Any(range => IsVersionInRange(version, range))))
            {
                return tool with
                {
                    DetectedVersions = check.DetectedVersions,
                    Status = PlannedToolStatus.Available,
                    Details = $"Disponible : {string.Join(", ", check.DetectedVersions)}"
                };
            }

            return tool with
            {
                DetectedVersions = check.DetectedVersions,
                Status = PlannedToolStatus.Incompatible,
                Details = $"Version détectée incompatible : {string.Join(", ", check.DetectedVersions)}."
            };
        }).ToArray();

        var risks = Risks.Concat(checkedTools
            .Where(tool => tool.Status is PlannedToolStatus.Missing
                or PlannedToolStatus.Incompatible
                or PlannedToolStatus.CheckFailed)
            .Select(tool => new PlannedRisk(
                $"Outil {tool.Tool} : {tool.Details ?? "prérequis non satisfait"}")))
            .Distinct()
            .ToArray();

        return new ProjectGenerationPlan(
            TemplateId,
            RecipeVersion,
            ProjectName,
            TargetPath,
            StagingPath,
            Executable,
            Arguments,
            ExpectedFiles,
            RequiresNetwork,
            Modules,
            ModuleIssues,
            Commands,
            Files,
            Packages,
            Array.AsReadOnly(checkedTools),
            Variables,
            NetworkAccesses,
            Array.AsReadOnly(risks),
            RecipeSteps,
            Recipe,
            Options);
    }

    private static bool IsVersionInRange(string value, RecipeVersionRange range)
    {
        if (!Version.TryParse(value, out var version))
        {
            return false;
        }

        if (range.MinimumVersion is not null
            && Version.TryParse(range.MinimumVersion, out var minimum))
        {
            var comparison = version.CompareTo(minimum);
            if (comparison < 0 || (comparison == 0 && !range.IncludeMinimum))
            {
                return false;
            }
        }

        if (range.MaximumVersion is not null
            && Version.TryParse(range.MaximumVersion, out var maximum))
        {
            var comparison = version.CompareTo(maximum);
            if (comparison > 0 || (comparison == 0 && !range.IncludeMaximum))
            {
                return false;
            }
        }

        return true;
    }
}

public static class ProjectGenerationPlanner
{
    public static IReadOnlyList<PlannedFile> DotnetIsolationFiles { get; } = Array.AsReadOnly<PlannedFile>(
    [
        new("Directory.Build.props", PlannedFileAction.Create, "Isoler les propriétés MSBuild du dossier parent", "<Project />\n"),
        new("Directory.Build.targets", PlannedFileAction.Create, "Isoler les cibles MSBuild du dossier parent et gérer la compatibilité SourceLink SHA-256", SourceLinkCompatibility.DefaultBuildTargets),
        new("Directory.Packages.props", PlannedFileAction.Create, "Conserver les versions NuGet dans le projet généré",
            "<Project><PropertyGroup><ManagePackageVersionsCentrally>false</ManagePackageVersionsCentrally></PropertyGroup></Project>\n")
    ]);

    private static readonly Lazy<RecipeCatalog> EmbeddedRecipes = new(RecipeCatalog.LoadEmbedded);
    private static readonly Lazy<ModuleCatalog> EmbeddedModules = new(ModuleCatalog.LoadEmbedded);

    public static bool AllowsOptionalGit(RecipeDefinition recipe)
    {
        ArgumentNullException.ThrowIfNull(recipe);
        return recipe.Options?.AllowInitializeGit
            ?? recipe.Steps.Any(step => step is InitializeGitRecipeStep);
    }

    public static ProjectGenerationPlan CreatePlan(
        string templateId,
        string projectName,
        string outputDirectory,
        IEnumerable<string>? requestedModuleIds = null) =>
        CreatePlan(templateId, projectName, outputDirectory, EmbeddedModules.Value, requestedModuleIds);

    public static ProjectGenerationPlan CreatePlan(
        string templateId,
        string projectName,
        string outputDirectory,
        ModuleCatalog moduleCatalog,
        IEnumerable<string>? requestedModuleIds = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(templateId);
        ArgumentNullException.ThrowIfNull(moduleCatalog);
        var recipe = EmbeddedRecipes.Value.FindById(templateId)
            ?? throw new NotSupportedException(
                $"La génération du modèle « {templateId} » n'est pas disponible. Consultez son niveau de support dans le catalogue.");
        return CreatePlan(recipe, projectName, outputDirectory, moduleCatalog, requestedModuleIds);
    }

    public static ProjectGenerationPlan CreatePlan(
        RecipeDefinition recipe,
        string projectName,
        string outputDirectory,
        ModuleCatalog? moduleCatalog = null,
        IEnumerable<string>? requestedModuleIds = null,
        IReadOnlyDictionary<string, string>? variableValues = null,
        ProjectGenerationOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(recipe);
        using var stream = new MemoryStream(RecipeLoader.Serialize(recipe), writable: false);
        recipe = RecipeLoader.Load(stream);
        options ??= new ProjectGenerationOptions();
        var architectures = recipe.Options?.Architectures ?? [];
        if (options.Architecture is not null && !architectures.Contains(options.Architecture, StringComparer.Ordinal))
        {
            throw new ArgumentException("L'architecture demandée n'est pas déclarée par la recette.", nameof(options));
        }
        options = options with { Architecture = options.Architecture ?? architectures.FirstOrDefault() };
        if (options.License is not null
            && !(recipe.Options?.Licenses.Contains(options.License, StringComparer.Ordinal) ?? false))
        {
            throw new ArgumentException("La licence demandée n'est pas déclarée par la recette.", nameof(options));
        }
        if (options.License is null && (options.CopyrightHolder is not null || options.CopyrightYear is not null)
            || options.License is not null
                && (string.IsNullOrWhiteSpace(options.CopyrightHolder)
                    || options.CopyrightHolder.Length > 200
                    || options.CopyrightHolder != options.CopyrightHolder.Trim()
                    || options.CopyrightHolder.Any(char.IsControl)
                    || options.CopyrightHolder.Contains("{{", StringComparison.Ordinal)
                    || options.CopyrightYear is null
                    || options.CopyrightYear.Length != 4
                    || options.CopyrightYear.Any(character => character is < '0' or > '9')
                    || options.CopyrightYear == "0000"))
        {
            throw new ArgumentException("La licence exige un titulaire et une année explicites valides.", nameof(options));
        }
        if (options.InitializeGit && !AllowsOptionalGit(recipe))
        {
            throw new ArgumentException("La recette n'autorise pas l'initialisation Git optionnelle.", nameof(options));
        }
        var hasLegacyGitStep = recipe.Steps.Any(step => step is InitializeGitRecipeStep);
        var sourceRecipe = recipe;
        if (hasLegacyGitStep || options.InitializeGit || options.License is not null)
        {
            var steps = recipe.Steps.Where(step => step is not InitializeGitRecipeStep).ToList();
            if (options.License == "MIT")
            {
                steps.Add(new CreateFileRecipeStep("LICENSE", MitLicense.Create(options.CopyrightYear!, options.CopyrightHolder!)));
            }
            if (options.InitializeGit)
            {
                steps.Add(new InitializeGitRecipeStep());
            }
            recipe = recipe with { Steps = Array.AsReadOnly(steps.ToArray()) };
        }
        moduleCatalog ??= EmbeddedModules.Value;
        if (variableValues is not null && variableValues.Any(pair =>
                !recipe.Variables.Any(variable => variable.Id == pair.Key && !variable.Secret)
                || pair.Value is null || pair.Value.Length > 16_000 || pair.Value.Contains('\0')))
        {
            throw new ArgumentException("Les valeurs des variables sont invalides ou non déclarées.", nameof(variableValues));
        }
        ArgumentException.ThrowIfNullOrWhiteSpace(projectName);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);

        var nameError = ProjectNameValidator.GetValidationError(projectName);
        if (nameError is not null)
        {
            throw new ArgumentException(nameError, nameof(projectName));
        }

        string fullOutputDirectory;
        try
        {
            fullOutputDirectory = Path.GetFullPath(outputDirectory);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new ArgumentException("Le dossier de sortie n'est pas un chemin valide.", nameof(outputDirectory), exception);
        }

        var targetPath = Path.GetFullPath(Path.Combine(fullOutputDirectory, projectName));
        var pathComparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

        if (!string.Equals(Path.GetDirectoryName(targetPath), fullOutputDirectory, pathComparison))
        {
            throw new ArgumentException("La destination doit être un sous-dossier direct du dossier de sortie.", nameof(outputDirectory));
        }

        var selectedModuleIds = requestedModuleIds?.ToArray() ?? [];
        var resolution = ModuleDependencyResolver.Resolve(
            moduleCatalog.Modules,
            recipe.FrameworkId,
            recipe.Modules.Concat(selectedModuleIds));
        var userRequestedIds = new HashSet<string>(selectedModuleIds, StringComparer.OrdinalIgnoreCase);
        var recipeRequiredIds = new HashSet<string>(recipe.Modules, StringComparer.OrdinalIgnoreCase);
        var plannedModules = resolution.ResolvedModules
            .Select(resolvedModule =>
            {
                var definition = moduleCatalog.FindById(resolvedModule.Id)
                    ?? throw new InvalidOperationException(
                        $"Le module résolu « {resolvedModule.Id} » est absent du catalogue.");
                var isUserRequested = userRequestedIds.Contains(definition.Id);
                var isRecipeRequired = recipeRequiredIds.Contains(definition.Id);
                var explanation = isUserRequested
                    ? "Sélectionné explicitement."
                    : isRecipeRequired
                        ? $"Requis par la recette « {recipe.Name} »."
                        : $"Ajouté automatiquement comme dépendance de {string.Join(", ", resolvedModule.RequiredBy.Select(id => $"« {moduleCatalog.FindById(id)?.Name ?? id} »"))}.";

                return new PlannedModule(
                    definition,
                    !isUserRequested && !isRecipeRequired,
                    resolvedModule.RequiredBy,
                    explanation);
            })
            .ToArray();

        var stagingPath = Path.Combine(fullOutputDirectory, $".{projectName}.frameforge-{Guid.NewGuid():N}.tmp");
        var (executable, arguments, expectedFiles, generatorRequiresNetwork) = recipe.Generator switch
        {
            DotnetTemplateGenerator generator =>
                ("dotnet", new[]
                {
                    "new",
                    generator.TemplateName,
                    "--name",
                    projectName,
                    "--output",
                    stagingPath,
                    "--framework",
                    generator.TargetFramework,
                    "--no-restore"
                }, ReplaceProjectName(generator.ExpectedFiles, projectName), false),
            CreateViteGenerator generator =>
                ("npm", new[]
                {
                    "exec",
                    "--yes",
                    $"--package=create-vite@{generator.PackageVersion}",
                    "--",
                    "create-vite",
                    ".",
                    "--template",
                    generator.TemplateName
                }, Array.AsReadOnly(generator.ExpectedFiles.ToArray()), true),
            DeclarativeFilesGenerator => ("", Array.Empty<string>(), Array.Empty<string>(), false),
            _ => throw new NotSupportedException($"Le générateur de « {recipe.Id} » n'est pas pris en charge.")
        };
        if (options.Architecture == "controllers")
        {
            arguments = [.. arguments, "--use-controllers"];
            expectedFiles = Array.AsReadOnly(expectedFiles.Concat(
                ["Controllers/WeatherForecastController.cs", "WeatherForecast.cs"]).ToArray());
        }

        var modulePackageManager = recipe.Generator is DotnetTemplateGenerator
            ? RecipePackageManager.Dotnet
            : RecipePackageManager.Npm;
        if (recipe.Generator is DeclarativeFilesGenerator && plannedModules.Any(module =>
            module.Definition.Operations.Any(operation => operation.Kind is
                ModuleOperationKind.AddPackageReference or ModuleOperationKind.AddDevPackageReference
                or ModuleOperationKind.SetConfigurationValue)))
        {
            throw new NotSupportedException("Les opérations de paquet ou de configuration des modules ne sont pas prises en charge pour les recettes à fichiers déclaratifs.");
        }
        if (modulePackageManager == RecipePackageManager.Dotnet && plannedModules.Any(module =>
            module.Definition.Operations.Any(operation => operation.Kind == ModuleOperationKind.AddDevPackageReference)))
        {
            throw new NotSupportedException("Les paquets de développement de module ne concernent que les recettes npm.");
        }

        var reservedPackageIds = recipe.Steps.OfType<AddPackageReferenceRecipeStep>().Select(step => step.PackageId)
            .Concat(plannedModules.SelectMany(module => module.Definition.Operations
                .Where(IsPackageOperation)
                .Select(operation => operation.Target)));
        var userPackages = UserPackagePolicy.Validate(recipe, options.Packages, reservedPackageIds);
        options = options with { Packages = userPackages.Count == 0 ? null : userPackages };

        var plannedCommands = new List<PlannedCommand>();
        if (executable.Length > 0)
        {
            plannedCommands.Add(new(executable, Array.AsReadOnly(arguments), generatorRequiresNetwork, "Générateur de la recette"));
        }
        plannedCommands.AddRange(recipe.Steps.OfType<RunExecutableRecipeStep>().Select(step =>
            new PlannedCommand(
                GetExecutable(step.Tool),
                step.Arguments,
                step.RequiresNetwork,
                $"Étape déclarative « {step.Tool} »")));
        plannedCommands.AddRange(recipe.Steps.OfType<AddPackageReferenceRecipeStep>().Select(step =>
        {
            var command = RecipePackageManagerCommandBuilder.Build(step, projectName);
            return new PlannedCommand(
                command.Executable,
                command.Arguments,
                step.Manager == RecipePackageManager.Npm,
                $"Ajout du paquet {step.PackageId}");
        }));
        plannedCommands.AddRange(plannedModules.SelectMany(module => module.Definition.Operations
            .Where(IsPackageOperation)
            .Select(operation =>
            {
                var command = RecipePackageManagerCommandBuilder.Build(
                    new AddPackageReferenceRecipeStep(
                        modulePackageManager,
                        operation.Target,
                        operation.Value),
                    projectName,
                    operation.Kind == ModuleOperationKind.AddDevPackageReference);
                return new PlannedCommand(
                    command.Executable,
                    command.Arguments,
                    modulePackageManager == RecipePackageManager.Npm,
                    $"Ajout du paquet {operation.Target} du module {module.Definition.Name}");
            })));
        plannedCommands.AddRange((options.Packages ?? []).Select(package =>
        {
            var manager = modulePackageManager;
            var command = RecipePackageManagerCommandBuilder.Build(
                new AddPackageReferenceRecipeStep(manager, package.Id, package.Version),
                projectName,
                package.IsDevelopment);
            return new PlannedCommand(
                command.Executable,
                command.Arguments,
                manager == RecipePackageManager.Npm,
                $"Ajout du paquet {package.Id} demandé par l'utilisateur");
        }));
        plannedCommands.AddRange(recipe.Steps.OfType<InitializeGitRecipeStep>().Select(_ =>
            new PlannedCommand(
                "git",
                Array.AsReadOnly<string>(["init", "--template="]),
                RequiresNetwork: false,
                "Initialisation du dépôt Git local")));

        var toolRequirements = new Dictionary<RecipeTool, List<RecipeVersionRange>>();
        foreach (var requirement in recipe.RequiredTools)
        {
            if (hasLegacyGitStep && !options.InitializeGit && requirement.Tool == RecipeTool.Git
                && !recipe.Steps.OfType<RunExecutableRecipeStep>().Any(step => step.Tool == RecipeTool.Git))
            {
                continue;
            }
            AddToolRequirement(toolRequirements, requirement.Tool, requirement.VersionRanges);
        }

        if (recipe.Generator is DotnetTemplateGenerator)
        {
            AddToolRequirement(toolRequirements, RecipeTool.Dotnet, []);
        }
        if (recipe.Generator is CreateViteGenerator)
        {
            AddToolRequirement(toolRequirements, RecipeTool.Npm, []);
            AddToolRequirement(toolRequirements, RecipeTool.Node, []);
        }

        foreach (var step in recipe.Steps)
        {
            if (step is RunExecutableRecipeStep executableStep)
            {
                AddToolRequirement(toolRequirements, executableStep.Tool, []);
            }
            else if (step is AddPackageReferenceRecipeStep packageStep)
            {
                AddToolRequirement(toolRequirements, GetTool(packageStep.Manager), []);
            }
            else if (step is InitializeGitRecipeStep)
            {
                AddToolRequirement(toolRequirements, RecipeTool.Git, []);
            }
        }

        if (options.Packages is { Count: > 0 })
        {
            AddToolRequirement(toolRequirements, GetTool(modulePackageManager), []);
        }

        foreach (var module in plannedModules)
        {
            if (module.Definition.Operations.Any(IsPackageOperation))
            {
                AddToolRequirement(
                    toolRequirements,
                    GetTool(modulePackageManager),
                    []);
            }
        }

        var plannedTools = toolRequirements
            .OrderBy(item => item.Key)
            .Select(item => new PlannedTool(
                item.Key,
                Array.AsReadOnly(item.Value.Distinct().ToArray()),
                Array.Empty<string>(),
                PlannedToolStatus.NotChecked,
                "Disponibilité non vérifiée."))
            .ToArray();
        var plannedPackages = recipe.Steps
            .OfType<AddPackageReferenceRecipeStep>()
            .Select(step => new PlannedPackage(
                step.PackageId,
                step.Version,
                step.Manager,
                "Étape de recette"))
            .Concat(plannedModules.SelectMany(module => module.Definition.Operations
                .Where(IsPackageOperation)
                .Select(operation => new PlannedPackage(
                    operation.Target,
                    operation.Value,
                    modulePackageManager,
                    operation.Kind == ModuleOperationKind.AddDevPackageReference
                        ? $"Module {module.Definition.Name} (développement)"
                        : $"Module {module.Definition.Name}"))))
            .Concat((options.Packages ?? []).Select(package => new PlannedPackage(
                package.Id,
                package.Version,
                modulePackageManager,
                package.IsDevelopment
                    ? "Demandé par l'utilisateur (dépendance de développement)"
                    : "Demandé par l'utilisateur")))
            .ToArray();
        var plannedVariables = recipe.Variables
            .Select(variable =>
            {
                var isProjectName = string.Equals(variable.Id, "projectName", StringComparison.Ordinal);
                var hasValue = !variable.Secret && (isProjectName || variableValues?.ContainsKey(variable.Id) == true);
                return new PlannedVariable(
                    variable,
                    hasValue ? isProjectName ? projectName : variableValues![variable.Id] : null,
                    hasValue);
            })
            .ToArray();
        var plannedFiles = BuildPlannedFiles(
            recipe,
            expectedFiles,
            projectName,
            plannedModules,
            plannedVariables,
            options.Packages ?? []);
        var networkAccesses = new List<string>();
        if (generatorRequiresNetwork)
        {
            networkAccesses.Add(recipe.Generator is CreateViteGenerator vite
                ? $"npm : téléchargement de create-vite@{vite.PackageVersion}"
                : "Le générateur de la recette nécessite un accès réseau.");
        }

        networkAccesses.AddRange(recipe.Steps
            .OfType<RunExecutableRecipeStep>()
            .Where(step => step.RequiresNetwork)
            .Select(step => $"Étape {step.Tool} : accès réseau déclaré."));
        RecipePackageManager GetPackageManager(PlannedPackage package) =>
            package.Manager ?? (recipe.Generator is DotnetTemplateGenerator
                ? RecipePackageManager.Dotnet
                : RecipePackageManager.Npm);

        networkAccesses.AddRange(plannedPackages
            .Where(package => GetPackageManager(package) == RecipePackageManager.Npm)
            .Select(package =>
        {
            return $"npm : résolution du paquet {package.PackageId}@{package.Version}";
        }));
        var requiresNetwork = generatorRequiresNetwork
            || recipe.Steps.OfType<RunExecutableRecipeStep>().Any(step => step.RequiresNetwork)
            || plannedPackages.Any(package => GetPackageManager(package) == RecipePackageManager.Npm);
        if (options.Packages is { Count: > 0 } && modulePackageManager == RecipePackageManager.Dotnet)
        {
            networkAccesses.Add("NuGet : aucune requête pendant la génération (--no-restore) ; la restauration ultérieure téléchargera les paquets.");
        }
        var plannedRisks = new List<PlannedRisk>();
        if (hasLegacyGitStep)
        {
            plannedRisks.Add(new PlannedRisk("Ancienne étape Git : l'initialisation exige désormais une demande explicite. Pour migrer la recette, supprimez l'étape et déclarez l'option Git."));
        }
        if (options.InitializeGit)
        {
            plannedRisks.Add(new PlannedRisk("Git crée le dossier .git et ses fichiers internes, variables selon la version de Git."));
        }
        if (requiresNetwork)
        {
            plannedRisks.Add(new PlannedRisk("La génération nécessite un accès réseau déclaré dans le plan."));
        }
        if (options.Packages is { Count: > 0 })
        {
            plannedRisks.Add(new PlannedRisk(modulePackageManager == RecipePackageManager.Npm
                ? "Paquets choisis par l'utilisateur : FrameForge n'exécute aucun script d'installation npm (--ignore-scripts) et ne crée que package-lock.json sans installer node_modules ; les scripts des dépendances s'exécuteront lors de votre prochain « npm install » sauf si vous ajoutez --ignore-scripts. FrameForge ne vérifie ni la fiabilité ni les avis de sécurité de ces paquets."
                : "Paquets choisis par l'utilisateur : FrameForge ajoute la référence NuGet sans restauration ; les cibles MSBuild et analyseurs du paquet s'exécuteront lors de votre prochaine restauration ou compilation. FrameForge ne vérifie ni la fiabilité ni les avis de sécurité de ces paquets."));
        }

        if (recipe.SupportLevel != FrameworkSupportLevel.Verified)
        {
            plannedRisks.Add(new PlannedRisk("Cette recette n'est pas vérifiée sur toutes les plateformes."));
        }

        if (plannedVariables.Any(variable => variable.Definition.Required && !variable.IsProvided))
        {
            plannedRisks.Add(new PlannedRisk("Des variables obligatoires doivent être renseignées avant l'exécution des étapes."));
        }

        if (plannedVariables.Any(variable => variable.Definition.Secret))
        {
            plannedRisks.Add(new PlannedRisk("Les variables secrètes ne sont pas incluses dans le plan ni dans les fichiers de manifeste."));
        }

        if (recipe.Steps.Any(step => step is not CopyTemplateRecipeStep
            and not CreateFileRecipeStep
            and not AddPackageReferenceRecipeStep
            and not InitializeGitRecipeStep
            and not SetStructuredValueRecipeStep
            {
                Format: RecipeFileFormat.Json or RecipeFileFormat.Xml
                    or RecipeFileFormat.Yaml or RecipeFileFormat.Toml
            }))
        {
            plannedRisks.Add(new PlannedRisk("Les étapes déclaratives de la recette sont inventoriées, mais le moteur ne les exécute pas encore."));
        }

        return new ProjectGenerationPlan(
            recipe.Id,
            recipe.Version,
            projectName,
            targetPath,
            stagingPath,
            executable,
            Array.AsReadOnly(arguments),
            expectedFiles,
            requiresNetwork,
            Array.AsReadOnly(plannedModules),
            resolution.Issues,
            Array.AsReadOnly(plannedCommands.ToArray()),
            plannedFiles,
            Array.AsReadOnly(plannedPackages),
            Array.AsReadOnly(plannedTools),
            Array.AsReadOnly(plannedVariables),
            Array.AsReadOnly(networkAccesses.ToArray()),
            Array.AsReadOnly(plannedRisks.ToArray()),
            recipe.Steps,
            sourceRecipe,
            options);
    }

    private static IReadOnlyList<PlannedFile> BuildPlannedFiles(
        RecipeDefinition recipe,
        IReadOnlyList<string> expectedFiles,
        string projectName,
        IReadOnlyList<PlannedModule> modules,
        IReadOnlyList<PlannedVariable> variables,
        IReadOnlyList<UserPackageRequest> userPackages)
    {
        var files = new List<PlannedFile>();
        var comparison = StringComparer.OrdinalIgnoreCase;
        var positions = new Dictionary<string, int>(comparison);

        void Add(string path, PlannedFileAction action, string purpose, string? content = null)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            if (positions.TryGetValue(path, out var index))
            {
                var existing = files[index];
                if (action == PlannedFileAction.Create && existing.Action != PlannedFileAction.Modify
                    && !(purpose == "Fichier de verrouillage npm" && existing.Purpose == purpose))
                {
                    throw new InvalidOperationException(
                        $"Plusieurs opérations tentent de créer ou remplacer le fichier « {path} ».");
                }

                var combinedAction = existing.Action == action
                    ? action
                    : PlannedFileAction.CreateAndModify;
                var combinedPurpose = existing.Purpose.Contains(purpose, StringComparison.Ordinal)
                    ? existing.Purpose
                    : $"{existing.Purpose}; {purpose}";
                files[index] = existing with
                {
                    Action = combinedAction,
                    Purpose = combinedPurpose,
                    Content = content ?? existing.Content
                };
            }
            else
            {
                if (positions.Keys.Any(existing =>
                        existing.StartsWith(path + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                        || path.StartsWith(existing + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
                {
                    throw new InvalidOperationException($"Collision entre fichier et dossier : « {path} ».");
                }

                positions.Add(path, files.Count);
                files.Add(new PlannedFile(path, action, purpose, content));
            }
        }

        foreach (var path in expectedFiles)
        {
            Add(path, PlannedFileAction.Create, "Fichier attendu du générateur");
        }

        Add("frameforge.json", PlannedFileAction.Create, "Manifeste FrameForge");
        if (recipe.Generator is DotnetTemplateGenerator)
        {
            foreach (var file in DotnetIsolationFiles)
            {
                if (!modules.Any(module => module.Definition.Operations.Any(operation =>
                        operation.Kind == ModuleOperationKind.CreateFile && operation.Target == file.Path)))
                {
                    Add(file.Path, file.Action, file.Purpose, file.Content);
                }
            }
        }
        if (recipe.Generator is CreateViteGenerator)
        {
            Add("package.json", PlannedFileAction.Modify, "Nom du paquet adapté au nom du projet");
        }

        foreach (var step in recipe.Steps)
        {
            switch (step)
            {
                case CreateFileRecipeStep fileStep:
                    Add(
                        ReplaceProjectNameInPath(fileStep.FilePath, projectName),
                        PlannedFileAction.Create,
                        "Fichier déclaratif de la recette",
                        RecipeVariableSubstitutor.CanSubstitute(fileStep.Content, variables)
                            ? RecipeVariableSubstitutor.Substitute(fileStep.Content, variables)
                            : null);
                    break;
                case CopyTemplateRecipeStep copyStep:
                    var template = recipe.Templates.FirstOrDefault(item =>
                        string.Equals(item.Id, copyStep.TemplateId, StringComparison.Ordinal));
                    if (template is not null)
                    {
                        foreach (var file in template.Files)
                        {
                            var content = RecipeTemplateAssetCatalog.ReadEmbedded(
                                recipe.Id,
                                copyStep.TemplateId,
                                file.SourcePath);
                            Add(
                                ReplaceProjectNameInPath(
                                    Path.Combine(copyStep.DestinationPath, file.DestinationPath),
                                    projectName),
                                PlannedFileAction.Create,
                                $"Copie du gabarit {copyStep.TemplateId}",
                                RecipeVariableSubstitutor.Substitute(content, variables));
                        }
                    }

                    break;
                case SetStructuredValueRecipeStep valueStep:
                    Add(
                        ReplaceProjectNameInPath(valueStep.FilePath, projectName),
                        PlannedFileAction.Modify,
                        "Modification structurée déclarée");
                    break;
                case AddPackageReferenceRecipeStep packageStep:
                    Add(
                        GetPackageManifestPath(packageStep.Manager, projectName),
                        PlannedFileAction.Modify,
                        $"Référence au paquet {packageStep.PackageId}");
                    if (packageStep.Manager == RecipePackageManager.Npm)
                    {
                        Add(
                            "package-lock.json",
                            PlannedFileAction.Create,
                            "Fichier de verrouillage npm");
                    }

                    break;
            }
        }

        foreach (var module in modules)
        {
            foreach (var operation in module.Definition.Operations)
            {
                if (operation.Kind == ModuleOperationKind.SetConfigurationValue)
                {
                    Add(
                        recipe.Generator is DotnetTemplateGenerator ? "appsettings.json" : "package.json",
                        PlannedFileAction.Modify,
                        $"Configuration du module {module.Definition.Name}");
                }
                else if (IsPackageOperation(operation))
                {
                    var manager = recipe.Generator is DotnetTemplateGenerator
                        ? RecipePackageManager.Dotnet
                        : RecipePackageManager.Npm;
                    Add(
                        GetPackageManifestPath(manager, projectName),
                        PlannedFileAction.Modify,
                        $"Référence au paquet {operation.Target} du module {module.Definition.Name}");
                    if (manager == RecipePackageManager.Npm)
                    {
                        Add("package-lock.json", PlannedFileAction.Create, "Fichier de verrouillage npm");
                    }
                }
                else if (operation.Kind == ModuleOperationKind.CreateFile)
                {
                    Add(
                        ReplaceProjectNameInPath(operation.Target, projectName),
                        PlannedFileAction.Create,
                        $"Fichier du module {module.Definition.Name}",
                        RecipeVariableSubstitutor.Substitute(operation.Value, variables));
                }
            }
        }

        foreach (var package in userPackages)
        {
            var manager = recipe.Generator is DotnetTemplateGenerator
                ? RecipePackageManager.Dotnet
                : RecipePackageManager.Npm;
            Add(
                GetPackageManifestPath(manager, projectName),
                PlannedFileAction.Modify,
                $"Référence au paquet {package.Id} demandé par l'utilisateur");
            if (manager == RecipePackageManager.Npm)
            {
                Add("package-lock.json", PlannedFileAction.Create, "Fichier de verrouillage npm");
            }
        }

        if (recipe.Generator is DotnetTemplateGenerator
            && positions.TryGetValue("Directory.Build.targets", out var targetsIndex))
        {
            var targets = files[targetsIndex];
            if (targets.Content is not null && targets.Content != SourceLinkCompatibility.DefaultBuildTargets)
            {
                files[targetsIndex] = targets with
                {
                    Purpose = $"{targets.Purpose}; compatibilité SourceLink SHA-256",
                    Content = SourceLinkCompatibility.AddToBuildTargets(targets.Content)
                };
            }
        }

        return Array.AsReadOnly(files.ToArray());
    }

    public static bool IsPackageOperation(ModuleOperation operation) =>
        operation.Kind is ModuleOperationKind.AddPackageReference or ModuleOperationKind.AddDevPackageReference;

    private static string GetPackageManifestPath(RecipePackageManager manager, string projectName) =>
        manager switch
        {
            RecipePackageManager.Dotnet => $"{projectName}.csproj",
            RecipePackageManager.Npm => "package.json",
            _ => throw new ArgumentOutOfRangeException(nameof(manager))
        };

    private static RecipeTool GetTool(RecipePackageManager manager) =>
        manager switch
        {
            RecipePackageManager.Dotnet => RecipeTool.Dotnet,
            RecipePackageManager.Npm => RecipeTool.Npm,
            _ => throw new ArgumentOutOfRangeException(nameof(manager))
        };

    private static string GetExecutable(RecipeTool tool) =>
        tool switch
        {
            RecipeTool.Dotnet => "dotnet",
            RecipeTool.Npm => "npm",
            RecipeTool.Git => "git",
            RecipeTool.Node => "node",
            _ => throw new ArgumentOutOfRangeException(nameof(tool))
        };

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

    private static IReadOnlyList<string> ReplaceProjectName(IReadOnlyList<string> expectedFiles, string projectName) =>
        Array.AsReadOnly(expectedFiles
            .Select(file => ReplaceProjectNameInPath(file, projectName))
            .ToArray());

    private static string ReplaceProjectNameInPath(string path, string projectName) =>
        path.Replace("{projectName}", projectName, StringComparison.Ordinal)
            .Replace('/', Path.DirectorySeparatorChar);

}

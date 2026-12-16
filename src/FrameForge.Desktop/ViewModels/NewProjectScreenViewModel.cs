using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FrameForge.Core;
using FrameForge.Desktop.Services;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.ViewModels;

public sealed partial class NewProjectScreenViewModel : ScreenViewModel
{
    private readonly IProjectGenerationService projectGenerationService;
    private IReadOnlyList<FrameworkCardViewModel> availableTemplates;
    private readonly ModuleCatalog moduleCatalog;
    private readonly object generationLogLock = new();
    private ProjectGenerationPlan? pendingPlan;
    private CancellationTokenSource? generationCancellation;
    private string? appliedPresetRecipeId;
    private IReadOnlyList<string> selectedModuleIds = Array.Empty<string>();
    private int currentWizardStep = 1;
    private int planRevision;

    [ObservableProperty]
    private ProjectWizardArchitectureOption? selectedArchitecture;

    [ObservableProperty]
    private string newPackageName = string.Empty;

    [ObservableProperty]
    private string newPackageVersion = string.Empty;

    [ObservableProperty]
    private bool newPackageIsDevelopment;

    [ObservableProperty]
    private string packageErrorMessage = string.Empty;

    [ObservableProperty]
    private bool isResolvingPackageVersion;

    [ObservableProperty]
    private bool initializeGit;

    [ObservableProperty]
    private bool includeMitLicense;

    [ObservableProperty]
    private string copyrightHolder = string.Empty;

    [ObservableProperty]
    private string copyrightYear = string.Empty;

    [ObservableProperty]
    private FrameworkCardViewModel? selectedTemplate;

    [ObservableProperty]
    private string newProjectName = string.Empty;

    [ObservableProperty]
    private string frameworkSearchQuery = string.Empty;

    [ObservableProperty]
    private string? selectedPresetName;

    [ObservableProperty]
    private string? appliedDescriptionSummary;

    [ObservableProperty]
    private string outputDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    [ObservableProperty]
    private bool allowNetworkAccess;

    [ObservableProperty]
    private bool isPlanReviewed;

    [ObservableProperty]
    private bool isGenerating;

    [ObservableProperty]
    private string? generatedProjectPath;

    [ObservableProperty]
    private string planPreviewText = string.Empty;

    [ObservableProperty]
    private string generationMessage = string.Empty;

    [ObservableProperty]
    private string generationOutput = string.Empty;

    [ObservableProperty]
    private ObservableCollection<string> generationLog = new();

    public NewProjectScreenViewModel(
        MainWindowViewModel shell,
        IProjectGenerationService projectGenerationService,
        IReadOnlyList<FrameworkCardViewModel> availableTemplates)
        : base(shell)
    {
        this.projectGenerationService = projectGenerationService;
        this.availableTemplates = availableTemplates;
        moduleCatalog = ModuleCatalog.LoadEmbedded();
        SelectedTemplate = availableTemplates.FirstOrDefault(template =>
            template.Framework.Id == "asp-net-core")
            ?? availableTemplates.FirstOrDefault();
        Shell.SetupWizard.AvailabilityChanged += (_, _) => NotifySetupLimitation();
    }

    /// <summary>Explication (outil absent ou ignoré) pour la recette sélectionnée, ou nul si elle est utilisable.</summary>
    public string? SetupLimitationText => SelectedTemplate is null ? null : Shell.SetupWizard.LimitationForRecipe(SelectedTemplate.Framework.Id);

    public bool HasSetupLimitation => SetupLimitationText is not null;

    private void NotifySetupLimitation()
    {
        OnPropertyChanged(nameof(SetupLimitationText));
        OnPropertyChanged(nameof(HasSetupLimitation));
    }

    partial void OnGeneratedProjectPathChanged(string? value)
    {
        OnPropertyChanged(nameof(HasGeneratedProjectPath));
    }

    public override bool IsActive => Shell.IsNewProjectPage;

    public IReadOnlyList<FrameworkCardViewModel> AvailableTemplates => availableTemplates;

    public ObservableCollection<ProjectVariableViewModel> RecipeVariables { get; } = [];

    public bool HasRecipeVariables => RecipeVariables.Count > 0;

    private RecipeOptions? SelectedRecipeOptions => SelectedTemplate is null
        ? null
        : Shell.ResolveRecipe(SelectedTemplate.Framework.Id).Options;

    public IReadOnlyList<ProjectWizardArchitectureOption> ArchitectureOptions =>
        (SelectedRecipeOptions?.Architectures ?? [])
        .Select(id => new ProjectWizardArchitectureOption(id, id switch
        {
            "minimal" => "API minimale",
            "controllers" => "API avec contrôleurs",
            _ => id
        })).ToArray();

    public bool HasArchitectureOptions => ArchitectureOptions.Count > 1;

    public ObservableCollection<UserPackageItemViewModel> ExtraPackages { get; } = [];

    /// <summary>Résolution de la dernière version stable ; remplaçable pour les tests.</summary>
    public Func<PackageEcosystem, string, CancellationToken, Task<string>> PackageVersionResolver { get; set; } =
        async (ecosystem, id, token) =>
        {
            using var client = new PackageRegistryClient();
            return await new UserPackageVersionResolver(client).ResolveLatestStableAsync(ecosystem, id, token);
        };

    private PackageEcosystem? ExtraPackageEcosystem => SelectedTemplate is null
        ? null
        : UserPackagePolicy.GetEcosystem(Shell.ResolveRecipe(SelectedTemplate.Framework.Id));

    public bool SupportsExtraPackages => ExtraPackageEcosystem is not null;

    public bool DoesNotSupportExtraPackages => !SupportsExtraPackages;

    public bool CanAddDevelopmentPackage => ExtraPackageEcosystem == PackageEcosystem.Npm;

    public bool HasExtraPackages => ExtraPackages.Count > 0;

    public bool HasPackageError => !string.IsNullOrWhiteSpace(PackageErrorMessage);

    public string ExtraPackagesDescription => ExtraPackageEcosystem switch
    {
        PackageEcosystem.NuGet => "Ajoutez des paquets NuGet au projet (référence ajoutée sans restauration). Une version exacte est obligatoire, ou résolvez la dernière version stable auprès de nuget.org.",
        PackageEcosystem.Npm => "Ajoutez des paquets npm (par exemple Storybook). Une version exacte est obligatoire, ou résolvez la dernière version stable auprès de registry.npmjs.org. Aucun script d'installation n'est exécuté et un fichier package-lock.json est créé.",
        _ => "Cette recette ne prend pas en charge les paquets supplémentaires : seules les recettes .NET (NuGet) et Vite (npm) les acceptent."
    };

    public bool CanAddPackage => !IsGenerating && !IsResolvingPackageVersion && SupportsExtraPackages;

    [RelayCommand(CanExecute = nameof(CanAddPackage))]
    private async Task AddPackageAsync(CancellationToken cancellationToken)
    {
        PackageErrorMessage = string.Empty;
        if (ExtraPackageEcosystem is not { } ecosystem || SelectedTemplate is null)
        {
            PackageErrorMessage = "Cette recette ne prend pas en charge les paquets supplémentaires.";
            return;
        }

        var name = NewPackageName.Trim();
        var version = NewPackageVersion.Trim();
        var error = UserPackagePolicy.ValidateName(ecosystem, name)
            ?? UserPackagePolicy.ValidateExactVersion(ecosystem, version);
        if (error is null && NewPackageIsDevelopment && ecosystem != PackageEcosystem.Npm)
        {
            error = "NuGet n'a pas de dépendance de développement.";
        }

        if (error is null)
        {
            var candidate = ExtraPackages.Select(item => item.Request)
                .Append(new UserPackageRequest(name, version, NewPackageIsDevelopment)).ToArray();
            try
            {
                UserPackagePolicy.Validate(
                    Shell.ResolveRecipe(SelectedTemplate.Framework.Id), candidate, ReservedPackageIds());
            }
            catch (ArgumentException exception)
            {
                error = exception.Message;
            }
        }

        if (error is not null)
        {
            PackageErrorMessage = error;
            return;
        }

        ExtraPackages.Add(new UserPackageItemViewModel(
            new UserPackageRequest(name, version, NewPackageIsDevelopment), ecosystem));
        NewPackageName = string.Empty;
        NewPackageVersion = string.Empty;
        NewPackageIsDevelopment = false;
        OnExtraPackagesChanged();
        await Task.CompletedTask;
    }

    [RelayCommand(CanExecute = nameof(CanAddPackage))]
    private async Task ResolvePackageVersionAsync(CancellationToken cancellationToken)
    {
        PackageErrorMessage = string.Empty;
        if (ExtraPackageEcosystem is not { } ecosystem)
        {
            return;
        }

        var name = NewPackageName.Trim();
        var nameError = UserPackagePolicy.ValidateName(ecosystem, name);
        if (nameError is not null)
        {
            PackageErrorMessage = nameError;
            return;
        }

        IsResolvingPackageVersion = true;
        try
        {
            NewPackageVersion = await PackageVersionResolver(ecosystem, name, cancellationToken);
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException
            or HttpRequestException or IOException)
        {
            PackageErrorMessage = exception.Message;
        }
        finally
        {
            IsResolvingPackageVersion = false;
        }
    }

    [RelayCommand]
    private void RemovePackage(UserPackageItemViewModel? item)
    {
        if (item is not null && ExtraPackages.Remove(item))
        {
            PackageErrorMessage = string.Empty;
            OnExtraPackagesChanged();
        }
    }

    private IEnumerable<string> ReservedPackageIds()
    {
        if (SelectedTemplate is null)
        {
            return [];
        }

        var recipe = Shell.ResolveRecipe(SelectedTemplate.Framework.Id);
        var resolved = ModuleDependencyResolver.Resolve(
            moduleCatalog.Modules, recipe.FrameworkId, recipe.Modules.Concat(SelectedModuleIds));
        return recipe.Steps.OfType<AddPackageReferenceRecipeStep>().Select(step => step.PackageId)
            .Concat(resolved.ResolvedModules
                .Select(module => moduleCatalog.FindById(module.Id))
                .OfType<ModuleDefinition>()
                .SelectMany(module => module.Operations.Where(ProjectGenerationPlanner.IsPackageOperation))
                .Select(operation => operation.Target));
    }

    private void OnExtraPackagesChanged()
    {
        OnPropertyChanged(nameof(HasExtraPackages));
        InvalidatePendingPlan();
    }

    private void ResetExtraPackages()
    {
        ExtraPackages.Clear();
        NewPackageName = string.Empty;
        NewPackageVersion = string.Empty;
        NewPackageIsDevelopment = false;
        PackageErrorMessage = string.Empty;
        OnPropertyChanged(nameof(HasExtraPackages));
        OnPropertyChanged(nameof(SupportsExtraPackages));
        OnPropertyChanged(nameof(DoesNotSupportExtraPackages));
        OnPropertyChanged(nameof(CanAddDevelopmentPackage));
        OnPropertyChanged(nameof(ExtraPackagesDescription));
        OnPropertyChanged(nameof(CanAddPackage));
    }

    partial void OnPackageErrorMessageChanged(string value) => OnPropertyChanged(nameof(HasPackageError));

    partial void OnIsResolvingPackageVersionChanged(bool value)
    {
        OnPropertyChanged(nameof(CanAddPackage));
        AddPackageCommand.NotifyCanExecuteChanged();
        ResolvePackageVersionCommand.NotifyCanExecuteChanged();
    }

    public bool CanInitializeGit => SelectedTemplate is not null
        && ProjectGenerationPlanner.AllowsOptionalGit(Shell.ResolveRecipe(SelectedTemplate.Framework.Id));

    public bool CanIncludeMitLicense => SelectedRecipeOptions?.Licenses.Contains("MIT", StringComparer.Ordinal) == true;

    public void ReplaceTemplates(IReadOnlyList<FrameworkCardViewModel> templates)
    {
        availableTemplates = templates;
        OnPropertyChanged(nameof(AvailableTemplates));
        OnPropertyChanged(nameof(FrameworkSearchResults));
        OnPropertyChanged(nameof(HasNoFrameworkSearchResults));
        OnPropertyChanged(nameof(FrameworkListSummary));
        OnPropertyChanged(nameof(BrowseAllFrameworksLabel));
    }

    public IReadOnlyList<ProjectWizardFrameworkOptionViewModel> FrameworkSearchResults =>
        availableTemplates
            .Where(template => MatchesFrameworkSearch(template.Framework, FrameworkSearchQuery))
            .Select(template => new ProjectWizardFrameworkOptionViewModel(
                template,
                string.Equals(
                    template.Framework.Id,
                    SelectedTemplate?.Framework.Id,
                    StringComparison.Ordinal)))
            .ToArray();

    public string FrameworkListSummary
    {
        get
        {
            var shown = FrameworkSearchResults.Count;
            var generable = availableTemplates.Count;
            var total = Shell.FrameworkCount;
            return $"{shown} sur {generable} frameworks générables affichés. "
                + $"Le catalogue en compte {total} ; les autres sont des fiches de référence que FrameForge ne génère pas.";
        }
    }

    public string BrowseAllFrameworksLabel => $"Voir tous les frameworks du catalogue ({Shell.FrameworkCount})";

    public System.Windows.Input.ICommand BrowseAllFrameworksCommand => Shell.NavigateToCatalogCommand;

    public bool HasNoFrameworkSearchResults => FrameworkSearchResults.Count == 0;

    public int CurrentWizardStep => currentWizardStep;

    public ProjectWizardStepViewModel[] WizardSteps =>
    [
        new(1, "Projet", CurrentWizardStep == 1, CurrentWizardStep > 1,
            $"{NewProjectName} · {SelectedTemplate?.Framework.Name}"),
        new(2, "Modules", CurrentWizardStep == 2, CurrentWizardStep > 2,
            SelectedModuleCount == 0 ? "Aucun module" : $"{SelectedModuleCount} module(s) : {SelectedModuleSummary}"),
        new(3, "Destination", CurrentWizardStep == 3, CurrentWizardStep > 3, OutputDirectory),
        new(4, "Vérification", CurrentWizardStep == 4, false)
    ];

    public bool CanGoToPreviousWizardStep => CurrentWizardStep > 1 && !IsGenerating;

    public bool CanGoToNextWizardStep => !IsGenerating && CurrentWizardStep switch
    {
        1 => SelectedTemplate is not null && !string.IsNullOrWhiteSpace(NewProjectName),
        2 => true,
        3 => !string.IsNullOrWhiteSpace(OutputDirectory),
        _ => false
    };

    public bool IsProjectWizardStep => CurrentWizardStep == 1;

    public bool IsModulesWizardStep => CurrentWizardStep == 2;

    public bool IsDestinationWizardStep => CurrentWizardStep == 3;

    public bool IsReviewWizardStep => CurrentWizardStep == 4;

    public bool HasPlanPreview => pendingPlan is not null;

    public string EquivalentCliCommand => pendingPlan is null || HasRecipeVariables
        ? string.Empty
        : FormatEquivalentCliCommand(pendingPlan, SelectedModuleIds, AllowNetworkAccess);

    public bool HasEquivalentCliCommand => !string.IsNullOrWhiteSpace(EquivalentCliCommand);

    public bool HasSelectedPreset => !string.IsNullOrWhiteSpace(SelectedPresetName);

    public bool HasAppliedDescription => !string.IsNullOrWhiteSpace(AppliedDescriptionSummary);

    public bool HasSelectedModules => SelectedModuleIds.Count > 0;

    public IReadOnlyList<ProjectWizardModuleOptionViewModel> ModuleOptions
    {
        get
        {
            if (SelectedTemplate is null)
            {
                return Array.Empty<ProjectWizardModuleOptionViewModel>();
            }

            var frameworkId = SelectedTemplate.Framework.Id;
            var requestedIds = SelectedModuleIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var resolution = ModuleDependencyResolver.Resolve(
                moduleCatalog.Modules,
                frameworkId,
                SelectedModuleIds);
            var resolvedModules = resolution.ResolvedModules.ToDictionary(
                item => item.Id,
                StringComparer.OrdinalIgnoreCase);

            return moduleCatalog.Modules
                .Where(module => module.SupportedFrameworkIds.Contains(frameworkId, StringComparer.OrdinalIgnoreCase))
                .Select(module =>
                {
                    var isRequested = requestedIds.Contains(module.Id);
                    var isAutomaticallyAdded = !isRequested && resolvedModules.ContainsKey(module.Id);
                    var dependencyDetails = !isRequested
                        && resolvedModules.TryGetValue(module.Id, out var resolvedModule)
                            ? $"Ajouté automatiquement, requis par {string.Join(", ", resolvedModule.RequiredBy)}."
                            : string.Empty;
                    return new ProjectWizardModuleOptionViewModel(
                        module,
                        isRequested,
                        isAutomaticallyAdded,
                        dependencyDetails);
                })
                .ToArray();
        }
    }

    public bool HasNoAvailableModules => ModuleOptions.Count == 0;

    public IReadOnlyList<ModuleResolutionIssue> ModuleResolutionIssues =>
        SelectedTemplate is null
            ? Array.Empty<ModuleResolutionIssue>()
            : ModuleDependencyResolver.Resolve(
                moduleCatalog.Modules,
                SelectedTemplate.Framework.Id,
                SelectedModuleIds).Issues;

    public bool HasModuleResolutionIssues => ModuleResolutionIssues.Count > 0;

    public bool HasResolvedModules => ModuleOptions.Any(option =>
        option.IsRequested || option.IsAutomaticallyAdded);

    public IReadOnlyList<ProjectWizardModuleOptionViewModel> ResolvedModuleOptions =>
        ModuleOptions.Where(option => option.IsRequested || option.IsAutomaticallyAdded).ToArray();

    public IReadOnlyList<string> SelectedModuleIds
    {
        get => selectedModuleIds;
        private set
        {
            if (SetProperty(ref selectedModuleIds, value))
            {
                OnPropertyChanged(nameof(HasSelectedModules));
                OnPropertyChanged(nameof(SelectedModuleCount));
                OnPropertyChanged(nameof(SelectedModuleSummary));
                OnPropertyChanged(nameof(ModuleOptions));
                OnPropertyChanged(nameof(HasNoAvailableModules));
                OnPropertyChanged(nameof(ModuleResolutionIssues));
                OnPropertyChanged(nameof(HasModuleResolutionIssues));
                OnPropertyChanged(nameof(HasResolvedModules));
                OnPropertyChanged(nameof(ResolvedModuleOptions));
                InvalidatePendingPlan();
            }
        }
    }

    public bool IsNetworkTemplate => pendingPlan?.RequiresNetwork ?? SelectedTemplate?.Framework.Id == "react";

    public int SelectedModuleCount => SelectedModuleIds.Count;

    public string SelectedModuleSummary => string.Join(", ", SelectedModuleIds);

    public string SelectedTemplateManagerDescription
    {
        get
        {
            if (SelectedTemplate is null)
            {
                return "Aucune recette sélectionnée.";
            }

            var plan = Shell.CreateProjectPlan(
                SelectedTemplate.Framework.Id,
                "FrameForgeWizard",
                Path.Combine(Path.GetTempPath(), "FrameForgeWizard"));
            return $"Gestionnaire imposé par la recette : {plan.Executable}.";
        }
    }

    public bool HasGenerationMessage => !string.IsNullOrWhiteSpace(GenerationMessage);

    public bool HasGeneratedProjectPath => !string.IsNullOrWhiteSpace(GeneratedProjectPath);

    public bool HasGenerationOutput => !string.IsNullOrWhiteSpace(GenerationOutput);

    public bool HasGenerationLog => GenerationLog.Count > 0;

    public bool CanPreviewProjectPlan =>
        !IsGenerating
        && SelectedTemplate is not null
        && !string.IsNullOrWhiteSpace(NewProjectName)
        && !string.IsNullOrWhiteSpace(OutputDirectory);

    public bool CanGenerateProject =>
        !IsGenerating
        && pendingPlan is not null
        && pendingPlan.IsExecutable
        && IsPlanReviewed
        && (!pendingPlan.RequiresNetwork || AllowNetworkAccess);

    [RelayCommand(CanExecute = nameof(CanPreviewProjectPlan))]
    private async Task PreviewProjectPlanAsync(CancellationToken cancellationToken)
    {
        var revision = planRevision;
        pendingPlan = null;
        GeneratedProjectPath = null;
        IsPlanReviewed = false;
        PlanPreviewText = string.Empty;
        GenerationMessage = "Vérification des prérequis de la recette…";
        Shell.StatusText = "Vérification des outils requis.";
        OnPropertyChanged(nameof(HasPlanPreview));
        OnPropertyChanged(nameof(HasGenerationMessage));
        OnPropertyChanged(nameof(CanGenerateProject));
        GenerateProjectCommand.NotifyCanExecuteChanged();

        try
        {
            var templateId = SelectedTemplate?.Framework.Id
                ?? throw new InvalidOperationException("Sélectionnez un framework avant de préparer le plan.");
            var plan = Shell.CreateProjectPlan(
                templateId,
                NewProjectName,
                OutputDirectory,
                requestedModuleIds: SelectedModuleIds,
                variableValues: RecipeVariables.ToDictionary(variable => variable.Name, variable => variable.Value),
                options: new ProjectGenerationOptions(
                    InitializeGit, SelectedArchitecture?.Id, IncludeMitLicense ? "MIT" : null,
                    IncludeMitLicense ? CopyrightHolder : null, IncludeMitLicense ? CopyrightYear : null,
                    ExtraPackages.Count == 0 ? null : ExtraPackages.Select(item => item.Request).ToArray()));
            var toolChecks = await RecipeToolAvailabilityProbe.CheckAsync(plan.Tools, cancellationToken);
            if (revision != planRevision)
            {
                return;
            }
            plan = plan.WithToolChecks(toolChecks);
            if (!Directory.Exists(OutputDirectory))
            {
                throw new DirectoryNotFoundException($"Le dossier de sortie n'existe pas : {OutputDirectory}");
            }

            if (File.Exists(plan.TargetPath) || Directory.Exists(plan.TargetPath))
            {
                throw new IOException($"La destination existe déjà ; aucun fichier ne sera écrasé : {plan.TargetPath}");
            }

            pendingPlan = plan;
            IsPlanReviewed = false;
            GenerationOutput = string.Empty;
            GenerationLog.Clear();
            OnPropertyChanged(nameof(HasGenerationLog));
            PlanPreviewText = FormatPlan(plan);
            GenerationMessage = "Vérifiez la destination et les opérations ci-dessous avant de confirmer.";
            Shell.StatusText = "Plan prêt à vérifier.";
        }
        catch (OperationCanceledException)
        {
            pendingPlan = null;
            PlanPreviewText = string.Empty;
            GenerationMessage = "La vérification des prérequis a été annulée.";
            Shell.StatusText = "Le plan n'a pas été préparé.";
        }
        catch (Exception exception) when (
            exception is ArgumentException
                or NotSupportedException
                or IOException
                or UnauthorizedAccessException
                or InvalidOperationException)
        {
            pendingPlan = null;
            PlanPreviewText = string.Empty;
            GenerationMessage = $"Impossible de préparer le projet : {exception.Message}";
            Shell.StatusText = "Le plan n'a pas pu être préparé.";
        }

        OnPropertyChanged(nameof(HasPlanPreview));
        OnPropertyChanged(nameof(EquivalentCliCommand));
        OnPropertyChanged(nameof(HasEquivalentCliCommand));
        OnPropertyChanged(nameof(IsNetworkTemplate));
        OnPropertyChanged(nameof(HasGenerationMessage));
        OnPropertyChanged(nameof(HasGenerationOutput));
        OnPropertyChanged(nameof(CanGenerateProject));
        GenerateProjectCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanGenerateProject))]
    private async Task GenerateProjectAsync()
    {
        if (pendingPlan is null)
        {
            return;
        }

        var plan = pendingPlan;
        generationCancellation = new CancellationTokenSource();
        IsGenerating = true;
        GenerationMessage = "Génération en cours. Les dépendances du projet ne seront pas installées automatiquement.";
        GenerationOutput = string.Empty;
        GenerationLog.Clear();
        OnPropertyChanged(nameof(HasGenerationLog));
        Shell.StatusText = "Génération en cours.";
        try
        {
            var result = await projectGenerationService.GenerateAsync(
                plan,
                AllowNetworkAccess,
                generationCancellation.Token,
                new Progress<ProjectGenerationOutput>(AppendGenerationOutput));
            GeneratedProjectPath = result.ProjectPath;
            GenerationMessage = $"Projet créé : {result.ProjectPath}";
            GenerationOutput = FormatProcessOutput(result.StandardOutput, result.StandardError);
            Shell.StatusText = "Projet créé.";
            await Shell.ProjectsScreen.RecordRecentProjectAsync(new RecentProject(
                plan.ProjectName,
                plan.TemplateId,
                result.ProjectPath,
                DateTimeOffset.UtcNow));
            Shell.ShowToast("Projet créé avec succès.", ToastSeverity.Success);
            pendingPlan = null;
        }
        catch (OperationCanceledException)
        {
            GenerationMessage = "Génération annulée ; le moteur a nettoyé ses fichiers temporaires.";
            Shell.StatusText = "Génération annulée.";
            Shell.ShowToast("Génération annulée.", ToastSeverity.Warning);
        }
        catch (ProjectGenerationException exception)
        {
            GenerationMessage = $"Échec de la génération : {exception.Message}";
            GenerationOutput = FormatProcessOutput(
                exception.StandardOutput ?? string.Empty,
                exception.StandardError ?? string.Empty);
            Shell.StatusText = "Échec de la génération.";
            Shell.ShowToast("Échec de la génération. Consultez le journal pour le détail.", ToastSeverity.Error);
        }
        catch (Exception exception) when (
            exception is IOException
                or UnauthorizedAccessException
                or TimeoutException
                or Win32Exception
                or JsonException
                or InvalidOperationException)
        {
            GenerationMessage = $"Échec de la génération : {exception.Message}";
            Shell.StatusText = "Échec de la génération.";
            Shell.ShowToast("Échec de la génération. Consultez le journal pour le détail.", ToastSeverity.Error);
        }
        finally
        {
            generationCancellation.Dispose();
            generationCancellation = null;
            IsGenerating = false;
            OnPropertyChanged(nameof(HasGenerationMessage));
            OnPropertyChanged(nameof(HasGenerationOutput));
            OnPropertyChanged(nameof(HasPlanPreview));
            OnPropertyChanged(nameof(EquivalentCliCommand));
            OnPropertyChanged(nameof(HasEquivalentCliCommand));
            OnPropertyChanged(nameof(IsNetworkTemplate));
            OnPropertyChanged(nameof(CanPreviewProjectPlan));
            OnPropertyChanged(nameof(CanGenerateProject));
            PreviewProjectPlanCommand.NotifyCanExecuteChanged();
            GenerateProjectCommand.NotifyCanExecuteChanged();
            CancelGenerationCommand.NotifyCanExecuteChanged();
        }
    }

    [RelayCommand(CanExecute = nameof(CanGoToPreviousWizardStep))]
    private void GoToPreviousWizardStep() => SetWizardStep(CurrentWizardStep - 1);

    [RelayCommand]
    private void EditWizardStep(int step)
    {
        if (step < CurrentWizardStep && !IsGenerating)
        {
            SetWizardStep(step);
        }
    }

    [RelayCommand(CanExecute = nameof(CanGoToNextWizardStep))]
    private void GoToNextWizardStep() => SetWizardStep(CurrentWizardStep + 1);

    [RelayCommand]
    private void SelectFramework(ProjectWizardFrameworkOptionViewModel? option)
    {
        if (option is null
            || !availableTemplates.Any(template =>
                string.Equals(
                    template.Framework.Id,
                    option.Framework.Framework.Id,
                    StringComparison.Ordinal)))
        {
            return;
        }

        SelectedTemplate = option.Framework;
    }

    [RelayCommand]
    private void ToggleModule(ProjectWizardModuleOptionViewModel? option)
    {
        if (option is null
            || SelectedTemplate is null
            || !option.Module.SupportedFrameworkIds.Contains(
                SelectedTemplate.Framework.Id,
                StringComparer.OrdinalIgnoreCase))
        {
            return;
        }

        var updatedIds = SelectedModuleIds.ToList();
        var existingId = updatedIds.FindIndex(id =>
            string.Equals(id, option.Module.Id, StringComparison.OrdinalIgnoreCase));
        if (existingId >= 0)
        {
            updatedIds.RemoveAt(existingId);
        }
        else
        {
            updatedIds.Add(option.Module.Id);
        }

        SelectedModuleIds = Array.AsReadOnly(updatedIds.ToArray());
    }

    [RelayCommand]
    private async Task ChooseOutputDirectoryAsync()
    {
        try
        {
            var selectedPath = await Shell.RequestOutputDirectorySelectionAsync();
            if (!string.IsNullOrWhiteSpace(selectedPath))
            {
                OutputDirectory = selectedPath;
                GenerationMessage = string.Empty;
            }
        }
        catch (Exception exception) when (
            exception is IOException
                or UnauthorizedAccessException
                or InvalidOperationException
                or NotSupportedException)
        {
            GenerationMessage = $"Impossible de choisir le dossier de sortie : {exception.Message}";
            Shell.StatusText = "Le dossier de sortie n’a pas été modifié.";
        }
    }

    [RelayCommand(CanExecute = nameof(IsGenerating))]
    private void CancelGeneration()
    {
        generationCancellation?.Cancel();
    }

    internal void RestoreProjectSetup(RecentProject project, string outputDirectory, FrameworkCardViewModel template)
    {
        SelectedTemplate = template;
        NewProjectName = project.ProjectName;
        OutputDirectory = outputDirectory;
    }

    internal void ApplyPreset(ProjectTemplatePreset preset, FrameworkCardViewModel template)
    {
        if (!string.Equals(preset.RecipeId, template.Framework.Id, StringComparison.Ordinal))
        {
            throw new ArgumentException("Le modèle ne correspond pas à la recette sélectionnée.", nameof(preset));
        }

        appliedPresetRecipeId = preset.RecipeId;
        AppliedDescriptionSummary = null;
        SelectedTemplate = template;
        SelectedModuleIds = Array.AsReadOnly(preset.ModuleIds.ToArray());
        SelectedPresetName = preset.Name;
        OnPropertyChanged(nameof(HasSelectedPreset));
        NewProjectName = string.Empty;
        IsPlanReviewed = false;
        InvalidatePendingPlan();
        RefreshWizardNavigation();
    }

    internal void ApplyDescription(
        FrameworkCardViewModel template,
        IReadOnlyList<string> moduleIds,
        string description)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(moduleIds);
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        appliedPresetRecipeId = template.Framework.Id;
        SelectedTemplate = template;
        SelectedModuleIds = Array.AsReadOnly(moduleIds.Distinct(StringComparer.Ordinal).ToArray());
        SelectedPresetName = null;
        AppliedDescriptionSummary = description.Trim();
        NewProjectName = string.Empty;
        IsPlanReviewed = false;
        InvalidatePendingPlan();
        RefreshWizardNavigation();
    }

    partial void OnSelectedTemplateChanged(FrameworkCardViewModel? value)
    {
        NotifySetupLimitation();
        ResetExtraPackages();
        SelectedArchitecture = ArchitectureOptions.FirstOrDefault();
        InitializeGit = false;
        IncludeMitLicense = false;
        CopyrightHolder = string.Empty;
        CopyrightYear = string.Empty;
        OnPropertyChanged(nameof(ArchitectureOptions));
        OnPropertyChanged(nameof(HasArchitectureOptions));
        OnPropertyChanged(nameof(CanInitializeGit));
        OnPropertyChanged(nameof(CanIncludeMitLicense));
        foreach (var variable in RecipeVariables)
        {
            variable.PropertyChanged -= HandleVariableChanged;
        }
        RecipeVariables.Clear();
        if (value is not null)
        {
            foreach (var definition in Shell.ResolveRecipe(value.Framework.Id).Variables
                .Where(variable => variable.Id != "projectName" && !variable.Secret))
            {
                var variable = new ProjectVariableViewModel(definition.Id, definition.Description);
                variable.PropertyChanged += HandleVariableChanged;
                RecipeVariables.Add(variable);
            }
        }
        OnPropertyChanged(nameof(HasRecipeVariables));
        if (!string.Equals(value?.Framework.Id, appliedPresetRecipeId, StringComparison.Ordinal))
        {
            appliedPresetRecipeId = null;
            SelectedModuleIds = Array.Empty<string>();
            SelectedPresetName = null;
            AppliedDescriptionSummary = null;
            OnPropertyChanged(nameof(HasSelectedPreset));
        }

        InvalidatePendingPlan();
        RefreshWizardNavigation();
        OnPropertyChanged(nameof(FrameworkSearchResults));
        OnPropertyChanged(nameof(HasNoFrameworkSearchResults));
        OnPropertyChanged(nameof(SelectedTemplateManagerDescription));
        OnPropertyChanged(nameof(ModuleOptions));
        OnPropertyChanged(nameof(HasNoAvailableModules));
        OnPropertyChanged(nameof(ModuleResolutionIssues));
        OnPropertyChanged(nameof(HasModuleResolutionIssues));
        OnPropertyChanged(nameof(HasResolvedModules));
        OnPropertyChanged(nameof(ResolvedModuleOptions));
    }

    private void HandleVariableChanged(object? sender, PropertyChangedEventArgs eventArgs)
    {
        if (eventArgs.PropertyName == nameof(ProjectVariableViewModel.Value))
        {
            InvalidatePendingPlan();
        }
    }

    partial void OnFrameworkSearchQueryChanged(string value)
    {
        OnPropertyChanged(nameof(FrameworkListSummary));
        OnPropertyChanged(nameof(FrameworkSearchResults));
        OnPropertyChanged(nameof(HasNoFrameworkSearchResults));
    }

    partial void OnSelectedPresetNameChanged(string? value)
    {
        OnPropertyChanged(nameof(HasSelectedPreset));
    }

    partial void OnAppliedDescriptionSummaryChanged(string? value)
    {
        OnPropertyChanged(nameof(HasAppliedDescription));
    }

    partial void OnNewProjectNameChanged(string value)
    {
        InvalidatePendingPlan();
        RefreshWizardNavigation();
    }

    partial void OnOutputDirectoryChanged(string value)
    {
        InvalidatePendingPlan();
        RefreshWizardNavigation();
    }

    partial void OnSelectedArchitectureChanged(ProjectWizardArchitectureOption? value) => InvalidatePendingPlan();

    partial void OnInitializeGitChanged(bool value) => InvalidatePendingPlan();

    partial void OnIncludeMitLicenseChanged(bool value) => InvalidatePendingPlan();

    partial void OnCopyrightHolderChanged(string value) => InvalidatePendingPlan();

    partial void OnCopyrightYearChanged(string value) => InvalidatePendingPlan();

    partial void OnAllowNetworkAccessChanged(bool value)
    {
        OnPropertyChanged(nameof(CanGenerateProject));
        OnPropertyChanged(nameof(EquivalentCliCommand));
        GenerateProjectCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsPlanReviewedChanged(bool value)
    {
        OnPropertyChanged(nameof(CanGenerateProject));
        GenerateProjectCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsGeneratingChanged(bool value)
    {
        OnPropertyChanged(nameof(CanAddPackage));
        AddPackageCommand.NotifyCanExecuteChanged();
        ResolvePackageVersionCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(CanPreviewProjectPlan));
        OnPropertyChanged(nameof(CanGenerateProject));
        PreviewProjectPlanCommand.NotifyCanExecuteChanged();
        GenerateProjectCommand.NotifyCanExecuteChanged();
        CancelGenerationCommand.NotifyCanExecuteChanged();
        RefreshWizardNavigation();
    }

    partial void OnGenerationMessageChanged(string value)
    {
        OnPropertyChanged(nameof(HasGenerationMessage));
    }

    partial void OnGenerationOutputChanged(string value)
    {
        OnPropertyChanged(nameof(HasGenerationOutput));
    }

    private void AppendGenerationOutput(ProjectGenerationOutput output)
    {
        var streamLabel = output.Stream == ProjectGenerationOutputStream.StandardError ? "ERR" : "OUT";
        lock (generationLogLock)
        {
            var timestamp = DateTimeOffset.Now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture);
            GenerationLog.Add($"{timestamp} {streamLabel} · {output.Text}");
            OnPropertyChanged(nameof(HasGenerationLog));
        }
    }

    private void InvalidatePendingPlan()
    {
        planRevision++;
        pendingPlan = null;
        GeneratedProjectPath = null;
        PlanPreviewText = string.Empty;
        IsPlanReviewed = false;
        OnPropertyChanged(nameof(HasPlanPreview));
        OnPropertyChanged(nameof(EquivalentCliCommand));
        OnPropertyChanged(nameof(HasEquivalentCliCommand));
        OnPropertyChanged(nameof(IsNetworkTemplate));
        OnPropertyChanged(nameof(CanPreviewProjectPlan));
        OnPropertyChanged(nameof(CanGenerateProject));
        PreviewProjectPlanCommand.NotifyCanExecuteChanged();
        GenerateProjectCommand.NotifyCanExecuteChanged();
    }

    private void SetWizardStep(int step)
    {
        if (step is < 1 or > 4 || step == CurrentWizardStep)
        {
            return;
        }

        currentWizardStep = step;
        RefreshWizardNavigation();
    }

    private void RefreshWizardNavigation()
    {
        OnPropertyChanged(nameof(CurrentWizardStep));
        OnPropertyChanged(nameof(WizardSteps));
        OnPropertyChanged(nameof(CanGoToPreviousWizardStep));
        OnPropertyChanged(nameof(CanGoToNextWizardStep));
        OnPropertyChanged(nameof(IsProjectWizardStep));
        OnPropertyChanged(nameof(IsModulesWizardStep));
        OnPropertyChanged(nameof(IsDestinationWizardStep));
        OnPropertyChanged(nameof(IsReviewWizardStep));
        GoToPreviousWizardStepCommand.NotifyCanExecuteChanged();
        GoToNextWizardStepCommand.NotifyCanExecuteChanged();
    }

    private static bool MatchesFrameworkSearch(FrameworkDefinition framework, string query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return true;
        }

        return framework.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase)
            || framework.Language.Contains(query, StringComparison.CurrentCultureIgnoreCase)
            || framework.Category.Contains(query, StringComparison.CurrentCultureIgnoreCase)
            || framework.Description.Contains(query, StringComparison.CurrentCultureIgnoreCase);
    }

    private static string FormatPlan(ProjectGenerationPlan plan)
    {
        var lines = new List<string>
        {
            $"Modèle : {plan.TemplateId}",
            $"Destination : {plan.TargetPath}",
            $"Architecture : {plan.Options.Architecture ?? "non déclarée"}",
            $"Licence : {plan.Options.License ?? "aucune"}",
            $"Copyright : {(plan.Options.License is null ? "sans objet" : $"{plan.Options.CopyrightYear} {plan.Options.CopyrightHolder}")}",
            $"Initialisation Git : {(plan.Options.InitializeGit ? "oui" : "non")}",
            "Modules :"
        };
        if (plan.Modules.Count == 0)
        {
            lines.Add("  Aucun module supplémentaire.");
        }
        else
        {
            lines.AddRange(plan.Modules.Select(module =>
                $"  {module.Definition.Name} — {module.Explanation}"));
        }

        lines.Add("Commandes prévues :");
        foreach (var command in plan.Commands)
        {
            lines.Add($"  {command.Executable} — {command.Purpose}");
            lines.AddRange(command.Arguments.Select((argument, index) => $"    {index + 1}. {argument}"));
            if (command.RequiresNetwork)
            {
                lines.Add("    Accès réseau requis.");
            }

        }

        lines.Add("Fichiers créés ou modifiés :");
        lines.AddRange(plan.Files.Select(file =>
            $"  {ProjectPlanLabels.FileAction(file.Action)} : {file.Path} — {file.Purpose}"));
        lines.Add("Outils requis :");
        lines.AddRange(plan.Tools.Select(tool =>
            $"  {ProjectPlanLabels.Tool(tool.Tool)} — {ProjectPlanLabels.ToolStatus(tool.Status)} : {tool.Details}"));
        lines.Add("Paquets :");
        lines.AddRange(plan.Packages.Select(package =>
        {
            var manager = package.Manager is { } packageManager
                ? ProjectPlanLabels.PackageManager(packageManager)
                : "gestionnaire non déclaré";
            return $"  {package.PackageId}@{package.Version} ({manager}) — {package.Source}";
        }));
        lines.Add("Variables déclarées :");
        lines.AddRange(plan.Variables.Select(variable =>
        {
            var definition = variable.Definition;
            var value = definition.Secret
                ? "valeur secrète masquée"
                : variable.IsProvided
                    ? $"valeur : {variable.Value}"
                    : "valeur non fournie";
            return $"  {definition.Id} — {definition.Description}; {(definition.Required ? "obligatoire" : "facultative")}, {(definition.Secret ? "secrète" : "non secrète")}; {value}";
        }));
        lines.Add("Accès réseau :");
        lines.AddRange(plan.NetworkAccesses.Select(access => $"  {access}"));
        foreach (var module in plan.Modules)
        {
            lines.Add($"Module : {module.Definition.Name} — {module.Explanation}");
        }

        if (plan.BlockingIssues.Count > 0)
        {
            lines.Add("Plan bloqué :");
            lines.AddRange(plan.BlockingIssues.Select(blocker => $"  {blocker.Message}"));
        }

        lines.Add("Risques et limites :");
        lines.AddRange(plan.Risks.Select(risk => $"  {risk.Message}"));
        lines.Add("Le téléchargement des dépendances du projet n'est pas automatique.");

        return string.Join(Environment.NewLine, lines);
    }

    private static string FormatEquivalentCliCommand(
        ProjectGenerationPlan plan,
        IReadOnlyList<string> requestedModuleIds,
        bool allowNetworkAccess)
    {
        var arguments = new List<string>
        {
            "new",
            plan.ProjectName,
            "--template",
            plan.TemplateId,
            "--dir",
            Path.GetDirectoryName(plan.TargetPath)
                ?? throw new InvalidOperationException("La destination du plan ne contient pas de dossier parent.")
        };
        if (requestedModuleIds.Count > 0)
        {
            arguments.Add("--with");
            arguments.Add(string.Join(",", requestedModuleIds));
        }

        if (plan.Options.Architecture is not null)
        {
            arguments.Add("--architecture");
            arguments.Add(plan.Options.Architecture);
        }
        if (plan.Options.License is not null)
        {
            arguments.AddRange(["--license", plan.Options.License, "--copyright-holder",
                plan.Options.CopyrightHolder!, "--copyright-year", plan.Options.CopyrightYear!]);
        }
        if (plan.Options.InitializeGit)
        {
            arguments.Add("--init-git");
        }

        foreach (var package in plan.Options.Packages ?? [])
        {
            arguments.Add(package.IsDevelopment ? "--dev-package" : "--package");
            arguments.Add($"{package.Id}@{package.Version}");
        }

        if (plan.RequiresNetwork && allowNetworkAccess)
        {
            arguments.Add("--allow-network");
        }

        arguments.Add("--yes");
        return "frameforge " + string.Join(" ", arguments.Select(QuoteCommandArgument));
    }

    private static string QuoteCommandArgument(string argument)
    {
        if (argument.All(character =>
            char.IsLetterOrDigit(character) || character is '_' or '-' or '.' or '/' or '\\' or ':'))
        {
            return argument;
        }

        return OperatingSystem.IsWindows()
            ? $"'{argument.Replace("'", "''", StringComparison.Ordinal)}'"
            : $"'{argument.Replace("'", "'\\''", StringComparison.Ordinal)}'";
    }

    private static string FormatProcessOutput(string standardOutput, string standardError)
    {
        var output = new List<string>();
        if (!string.IsNullOrWhiteSpace(standardOutput))
        {
            output.Add(standardOutput.TrimEnd());
        }

        if (!string.IsNullOrWhiteSpace(standardError))
        {
            output.Add(standardError.TrimEnd());
        }

        return string.Join(Environment.NewLine, output);
    }
}

public sealed record ProjectWizardStepViewModel(
    int Number,
    string Title,
    bool IsCurrent,
    bool IsComplete,
    string Summary = "");

public sealed record ProjectWizardArchitectureOption(string Id, string Label);

public sealed record UserPackageItemViewModel(UserPackageRequest Request, PackageEcosystem Ecosystem)
{
    public string Name => Request.Id;

    public string Version => Request.Version;

    public string Summary => $"{Request.Id}@{Request.Version} ({(Ecosystem == PackageEcosystem.Npm ? "npm" : "NuGet")}"
        + (Request.IsDevelopment ? ", développement)" : ")");

    public string RemoveAutomationName => $"Retirer le paquet {Request.Id}";
}

public sealed record ProjectWizardFrameworkOptionViewModel(
    FrameworkCardViewModel Framework,
    bool IsSelected);

public sealed record ProjectWizardModuleOptionViewModel(
    ModuleDefinition Module,
    bool IsRequested,
    bool IsAutomaticallyAdded,
    string DependencyDetails)
{
    public string ActionLabel => IsAutomaticallyAdded
        ? "Dépendance"
        : IsRequested
            ? "Retirer"
            : "Ajouter";
}

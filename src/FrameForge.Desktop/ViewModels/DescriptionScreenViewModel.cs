using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FrameForge.Core;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.ViewModels;

public sealed partial class DescriptionScreenViewModel : ScreenViewModel
{
    private readonly FrameworkCatalog? catalog;

    [ObservableProperty]
    private string projectDescription = string.Empty;

    [ObservableProperty]
    private string? analysisMessage;

    [ObservableProperty]
    private bool isCheckingMachinePrerequisites;

    [ObservableProperty]
    private string machinePrerequisiteMessage = "Le diagnostic apparaît après l'analyse.";

    [ObservableProperty]
    private string? machinePrerequisiteError;

    [ObservableProperty]
    private string aiMessage = string.Empty;

    [ObservableProperty]
    private string aiPreview = string.Empty;

    [ObservableProperty]
    private bool isAiConfirmationPending;

    [ObservableProperty]
    private bool isAiBusy;

    public DescriptionScreenViewModel(MainWindowViewModel shell, FrameworkCatalog? catalog)
        : base(shell)
    {
        this.catalog = catalog;
    }

    public override bool IsActive => Shell.IsDescriptionPage;

    public ObservableCollection<DescriptionRecommendationViewModel> DescriptionRecommendations { get; } = new();

    public ObservableCollection<string> RecognizedTerms { get; } = new();

    public ObservableCollection<DescriptionServiceViewModel> ServicesToStart { get; } = new();

    public ObservableCollection<MachinePrerequisiteViewModel> MachinePrerequisites { get; } = new();

    public ProjectDescriptionAnalysis? LatestAnalysis { get; private set; }

    public IReadOnlyList<string> RequestedModuleIds =>
        LatestAnalysis?.ModuleIntents
            .Where(module => module.Intent == ResourceIntent.Requested)
            .Select(module => module.Id)
            .Distinct(StringComparer.Ordinal)
            .ToArray()
        ?? Array.Empty<string>();

    public bool HasAnalysisMessage => !string.IsNullOrWhiteSpace(AnalysisMessage);

    public bool HasDescriptionRecommendations => DescriptionRecommendations.Count > 0;

    public bool HasRecognizedTerms => RecognizedTerms.Count > 0;

    public bool HasServicesToStart => ServicesToStart.Count > 0;

    public bool HasMachinePrerequisites => MachinePrerequisites.Count > 0;

    public bool HasNoMachinePrerequisites =>
        !IsCheckingMachinePrerequisites && !HasMachinePrerequisites && !HasMachinePrerequisiteError;

    public bool HasMachinePrerequisiteError => !string.IsNullOrWhiteSpace(MachinePrerequisiteError);

    public bool CanAnalyze => catalog is not null && !string.IsNullOrWhiteSpace(ProjectDescription);

    public ObservableCollection<string> AiSuggestionLines { get; } = new();

    public bool HasAiSuggestions => AiSuggestionLines.Count > 0;

    public bool HasAiMessage => !string.IsNullOrWhiteSpace(AiMessage);

    /// <summary>The AI button is only offered once a provider has been configured.</summary>
    public bool CanRefineWithAi => Shell.SettingsScreen?.Ai.IsConfigured == true && !string.IsNullOrWhiteSpace(ProjectDescription);

    public void NotifyAiAvailabilityChanged() => OnPropertyChanged(nameof(CanRefineWithAi));

    partial void OnAiMessageChanged(string value) => OnPropertyChanged(nameof(HasAiMessage));

    [RelayCommand]
    private async Task RefineWithAiAsync(CancellationToken cancellationToken)
    {
        var ai = Shell.SettingsScreen.Ai;
        AiSuggestionLines.Clear();
        OnPropertyChanged(nameof(HasAiSuggestions));
        if (!ai.IsConfigured || catalog is null)
        {
            AiMessage = "Aucune IA n'est configurée (Paramètres, Intelligence artificielle).";
            return;
        }

        try
        {
            var modules = ModuleCatalog.LoadEmbedded();
            var state = await ai.Service.StatusAsync(cancellationToken, includeKey: false);
            if (state is { Remote: true } && !IsAiConfirmationPending)
            {
                if (!state.Consented)
                {
                    AiMessage = "Le consentement d'envoi à ce service distant est absent : reconfigurez le fournisseur dans les paramètres.";
                    return;
                }

                AiPreview = AiService.Preview(ProjectDescription, catalog, modules).ToPreview();
                IsAiConfirmationPending = true;
                AiMessage = $"Voici exactement ce qui sera envoyé à {state.ProviderName}. Confirmez pour l'envoyer.";
                return;
            }

            IsAiConfirmationPending = false;
            IsAiBusy = true;
            AiMessage = "Demande en cours…";
            var suggestion = await ai.Service.RefineAsync(ProjectDescription, catalog, modules, cancellationToken);
            foreach (var item in suggestion.Frameworks)
            {
                AiSuggestionLines.Add($"Framework : {item.Name} — {item.Reason}");
            }

            foreach (var item in suggestion.Modules)
            {
                AiSuggestionLines.Add($"Module : {item.Name} — {item.Reason}");
            }

            AiMessage = string.Join(" ", suggestion.Warnings.Append(suggestion.Notes ?? string.Empty)).Trim();
            if (AiMessage.Length == 0)
            {
                AiMessage = "Suggestions validées contre le catalogue local ; rien n'a été exécuté.";
            }
        }
        catch (Exception exception) when (exception is AiResponseException or ArgumentException or InvalidOperationException
            or InvalidDataException or IOException)
        {
            AiMessage = exception.Message;
        }
        finally
        {
            IsAiBusy = false;
            OnPropertyChanged(nameof(HasAiSuggestions));
        }
    }

    [RelayCommand]
    private void CancelAiConfirmation()
    {
        IsAiConfirmationPending = false;
        AiMessage = "Envoi annulé : rien n'a été transmis.";
    }

    [RelayCommand]
    private void UseExample(string? example)
    {
        if (!string.IsNullOrWhiteSpace(example))
        {
            ProjectDescription = example;
            Shell.NavigateToDescriptionCommand.Execute(null);
        }
    }

    [RelayCommand(CanExecute = nameof(CanAnalyze))]
    private async Task AnalyzeDescriptionAsync(CancellationToken cancellationToken)
    {
        if (catalog is null || string.IsNullOrWhiteSpace(ProjectDescription))
        {
            DescriptionRecommendations.Clear();
            RecognizedTerms.Clear();
            ServicesToStart.Clear();
            MachinePrerequisites.Clear();
            OnPropertyChanged(nameof(HasDescriptionRecommendations));
            OnPropertyChanged(nameof(HasRecognizedTerms));
            OnPropertyChanged(nameof(HasServicesToStart));
            OnPropertyChanged(nameof(HasMachinePrerequisites));
            AnalysisMessage = "Le catalogue est indisponible ou la description est vide.";
            return;
        }

        var analyzedDescription = ProjectDescription;
        var analysis = ProjectDescriptionAnalyzer.Analyze(analyzedDescription, catalog);
        LatestAnalysis = analysis;
        RecognizedTerms.Clear();
        foreach (var term in analysis.RecognizedTerms)
        {
            RecognizedTerms.Add(term);
        }

        ServicesToStart.Clear();
        foreach (var service in analysis.ServiceIntents)
        {
            ServicesToStart.Add(new DescriptionServiceViewModel(service));
        }

        var recommendations = new List<DescriptionRecommendationViewModel>();
        DescriptionRecommendations.Clear();
        foreach (var recommendation in analysis.Recommendations)
        {
            var framework = catalog.FindById(recommendation.FrameworkId);
            if (framework is not null)
            {
                var card = Shell.CreateFrameworkCard(framework);
                var recommendationViewModel = new DescriptionRecommendationViewModel(card, recommendation);
                recommendations.Add(recommendationViewModel);
                DescriptionRecommendations.Add(recommendationViewModel);
            }
        }

        OnPropertyChanged(nameof(HasDescriptionRecommendations));
        OnPropertyChanged(nameof(HasRecognizedTerms));
        OnPropertyChanged(nameof(HasServicesToStart));

        var projectTypeSummary = analysis.ProjectTypes.Count == 0
            ? "Type de projet non reconnu."
            : $"Type de projet détecté : {string.Join(", ", analysis.ProjectTypes.Select(ProjectDescriptionAnalyzer.FormatProjectType))}.";
        var languageSummary = analysis.Languages.Count == 0
            ? "Aucun langage explicitement reconnu."
            : $"Langages détectés : {string.Join(", ", analysis.Languages)}.";
        var frameworkSummary = recommendations.Count == 0
            ? "Aucun framework du catalogue ne correspond aux mots-clés reconnus."
            : $"Frameworks recommandés : {string.Join(", ", recommendations.Select(item => $"{item.Framework.Name} ({item.SupportLabel.ToLowerInvariant()})"))}.";
        var dockerSummary = analysis.DockerIntent switch
        {
            DockerIntent.NotMentioned => "Docker n'est pas mentionné.",
            DockerIntent.Requested => "Docker est demandé.",
            DockerIntent.Excluded => "Docker est explicitement exclu.",
            _ => throw new ArgumentOutOfRangeException(nameof(analysis), analysis.DockerIntent, null)
        };

        var moduleSummary = analysis.ModuleIntents.Count == 0
            ? string.Empty
            : $"Modules : {string.Join(", ", analysis.ModuleIntents.Select(module =>
                $"{module.Name} ({FormatResourceIntent(module.Intent)})"))}.";
        var serviceSummary = analysis.ServiceIntents.Count == 0
            ? string.Empty
            : $"Services : {string.Join(", ", analysis.ServiceIntents.Select(service =>
                $"{service.Name} ({FormatResourceIntent(service.Intent)})"))}.";
        var recognizedTermsSummary = analysis.RecognizedTerms.Count == 0
            ? string.Empty
            : $"Mots compris : {string.Join(", ", analysis.RecognizedTerms)}.";
        AnalysisMessage = $"{projectTypeSummary} {languageSummary} {frameworkSummary} {dockerSummary} " +
            $"{moduleSummary} {serviceSummary} {recognizedTermsSummary} " +
            "Analyse locale par mots-clés.";
        await CheckMachinePrerequisitesAsync(recommendations, analyzedDescription, cancellationToken);
        if (string.Equals(ProjectDescription, analyzedDescription, StringComparison.Ordinal))
        {
            Shell.StatusText = "Analyse locale terminée.";
        }
    }

    private async Task CheckMachinePrerequisitesAsync(
        IReadOnlyList<DescriptionRecommendationViewModel> recommendations,
        string analyzedDescription,
        CancellationToken cancellationToken)
    {
        IsCheckingMachinePrerequisites = true;
        MachinePrerequisiteError = null;
        MachinePrerequisiteMessage = "Vérification des prérequis locaux.";
        MachinePrerequisites.Clear();
        OnPropertyChanged(nameof(HasMachinePrerequisites));
        OnPropertyChanged(nameof(HasNoMachinePrerequisites));

        try
        {
            var plans = new List<(string FrameworkName, ProjectGenerationPlan Plan)>();
            foreach (var recommendation in recommendations)
            {
                if (!recommendation.CanCreate)
                {
                    AddUnverifiedPrerequisites(
                        recommendation,
                        "Aucune recette générable ne permet de vérifier ce prérequis.");
                    continue;
                }

                try
                {
                    var plan = ProjectGenerationPlanner.CreatePlan(
                            recommendation.Framework.Id,
                            "FrameForgeDiagnostic",
                            Path.Combine(Path.GetTempPath(), "FrameForgeDiagnostic"));
                    plans.Add((recommendation.Framework.Name, plan));
                    var checkedToolNames = plan.Tools
                        .Select(tool => ProjectPlanLabels.Tool(tool.Tool))
                        .ToArray();
                    AddUnverifiedPrerequisites(
                        recommendation,
                        "Ce prérequis n'est pas décrit par les outils de la recette.",
                        prerequisite => !checkedToolNames.Any(toolName =>
                            prerequisite.Contains(toolName, StringComparison.OrdinalIgnoreCase)
                            || toolName.Contains(prerequisite, StringComparison.OrdinalIgnoreCase)));
                }
                catch (NotSupportedException)
                {
                    AddUnverifiedPrerequisites(
                        recommendation,
                        "Aucune recette compatible n'est disponible pour vérifier ce prérequis.");
                }
            }

            var plannedTools = plans.SelectMany(item => item.Plan.Tools).ToArray();
            var checks = await RecipeToolAvailabilityProbe.CheckAsync(plannedTools, cancellationToken);
            if (!string.Equals(ProjectDescription, analyzedDescription, StringComparison.Ordinal))
            {
                return;
            }

            foreach (var (frameworkName, plan) in plans)
            {
                foreach (var tool in plan.WithToolChecks(checks).Tools)
                {
                    MachinePrerequisites.Add(new MachinePrerequisiteViewModel(
                        frameworkName,
                        ProjectPlanLabels.Tool(tool.Tool),
                        ProjectPlanLabels.ToolStatus(tool.Status),
                        tool.Details ?? ProjectPlanLabels.ToolStatus(tool.Status),
                        tool.Status == PlannedToolStatus.Available));
                }
            }

            var unverifiedCount = MachinePrerequisites.Count(item => item.Status == "Non vérifié");
            MachinePrerequisiteMessage = MachinePrerequisites.Count == 0
                ? "Aucun prérequis technique déclaré par les recettes recommandées."
                : $"{MachinePrerequisites.Count} prérequis recensé(s), {unverifiedCount} non vérifié(s).";
        }
        catch (OperationCanceledException)
        {
            MachinePrerequisiteMessage = "La vérification des prérequis a été annulée.";
        }
        catch (Exception exception) when (
            exception is ArgumentException
                or IOException
                or UnauthorizedAccessException
                or InvalidOperationException
                or NotSupportedException)
        {
            MachinePrerequisiteError = exception.Message;
            MachinePrerequisiteMessage = "Impossible de vérifier les prérequis locaux.";
        }
        finally
        {
            IsCheckingMachinePrerequisites = false;
            OnPropertyChanged(nameof(HasMachinePrerequisites));
            OnPropertyChanged(nameof(HasNoMachinePrerequisites));
        }
    }

    private void AddUnverifiedPrerequisites(
        DescriptionRecommendationViewModel recommendation,
        string details,
        Func<string, bool>? shouldAdd = null)
    {
        foreach (var prerequisite in recommendation.Framework.Prerequisites)
        {
            if (shouldAdd is null || shouldAdd(prerequisite))
            {
                MachinePrerequisites.Add(new MachinePrerequisiteViewModel(
                    recommendation.Framework.Name,
                    prerequisite,
                    "Non vérifié",
                    details));
            }
        }
    }

    partial void OnProjectDescriptionChanged(string value)
    {
        IsAiConfirmationPending = false;
        OnPropertyChanged(nameof(CanRefineWithAi));
        OnPropertyChanged(nameof(CanAnalyze));
        AnalyzeDescriptionCommand.NotifyCanExecuteChanged();
        LatestAnalysis = null;
        AnalysisMessage = null;
        DescriptionRecommendations.Clear();
        RecognizedTerms.Clear();
        ServicesToStart.Clear();
        MachinePrerequisites.Clear();
        MachinePrerequisiteError = null;
        MachinePrerequisiteMessage = "Le diagnostic apparaît après l'analyse.";
        OnPropertyChanged(nameof(HasDescriptionRecommendations));
        OnPropertyChanged(nameof(HasRecognizedTerms));
        OnPropertyChanged(nameof(HasServicesToStart));
        OnPropertyChanged(nameof(HasMachinePrerequisites));
        OnPropertyChanged(nameof(HasNoMachinePrerequisites));
    }

    partial void OnAnalysisMessageChanged(string? value)
    {
        OnPropertyChanged(nameof(HasAnalysisMessage));
    }

    partial void OnIsCheckingMachinePrerequisitesChanged(bool value)
    {
        OnPropertyChanged(nameof(HasNoMachinePrerequisites));
    }

    partial void OnMachinePrerequisiteErrorChanged(string? value)
    {
        OnPropertyChanged(nameof(HasMachinePrerequisiteError));
        OnPropertyChanged(nameof(HasNoMachinePrerequisites));
    }

    private static string FormatResourceIntent(ResourceIntent intent) => intent switch
    {
        ResourceIntent.Requested => "demandé",
        ResourceIntent.Excluded => "exclu",
        _ => throw new ArgumentOutOfRangeException(nameof(intent), intent, null)
    };
}

public sealed class DescriptionServiceViewModel(DetectedResource service)
{
    public string Name { get; } = service.Name;

    public string IntentLabel => service.Intent switch
    {
        ResourceIntent.Requested => "À démarrer",
        ResourceIntent.Excluded => "Exclu",
        _ => throw new ArgumentOutOfRangeException(nameof(service), service.Intent, null)
    };
}

public sealed record MachinePrerequisiteViewModel(
    string FrameworkName,
    string Name,
    string Status,
    string Details,
    bool Available = false);

public sealed partial class DescriptionRecommendationViewModel(
    FrameworkCardViewModel frameworkCard,
    FrameworkRecommendation recommendation) : ObservableObject
{
    [ObservableProperty]
    private bool isSelected = true;

    public FrameworkCardViewModel FrameworkCard { get; } = frameworkCard;

    public FrameworkDefinition Framework => FrameworkCard.Framework;

    public string SupportLabel => FrameworkCard.SupportLabel;

    public bool CanCreate => FrameworkCard.CanCreate;

    public bool CanCreateProject => CanCreate && IsSelected;

    public string CreationCommand => Framework.CreationCommand;

    public bool HasCreationCommand => !string.IsNullOrWhiteSpace(CreationCommand);

    public string Reason { get; } = recommendation.Reason;

    public IReadOnlyList<string> Alternatives { get; } = recommendation.Alternatives;

    public bool HasAlternatives => Alternatives.Count > 0;

    public string AlternativesSummary => string.Join(", ", Alternatives);

    [RelayCommand]
    private void ToggleSelection() => IsSelected = !IsSelected;

    partial void OnIsSelectedChanged(bool value)
    {
        OnPropertyChanged(nameof(CanCreateProject));
    }
}

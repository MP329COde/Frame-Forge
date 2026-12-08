using System.ComponentModel;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FrameForge.Core;
using FrameForge.Desktop.Services;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.ViewModels;

public sealed record FrameworkCardViewModel(
    FrameworkDefinition Framework,
    string SupportLabel,
    string SupportDescription)
{
    public static FrameworkCardViewModel From(FrameworkDefinition framework) => framework.SupportLevel switch
    {
        FrameworkSupportLevel.Verified => new(
            framework,
            "Vérifié",
            "Cette recette a été générée et testée sur Windows, macOS et Linux."),
        FrameworkSupportLevel.Experimental => new(
            framework,
            "Expérimental",
            "La génération fonctionne, mais n'a pas encore été vérifiée sur les trois systèmes."),
        FrameworkSupportLevel.Reference => new(
            framework,
            "Référence",
            "Cette fiche est informative ; FrameForge ne génère pas ce projet."),
        _ => throw new ArgumentOutOfRangeException(nameof(framework), framework.SupportLevel, null)
    };
}

public partial class MainWindowViewModel : ObservableObject
{
    private const string HomePage = "Accueil";
    private const string DescriptionPage = "Décrire un projet";
    private const string CatalogPage = "Catalogue";
    private const string DetailPage = "Détail";
    private const string NewProjectPage = "Nouveau projet";

    private readonly FrameworkCatalog? catalog;
    private readonly IProjectGenerationService projectGenerationService;
    private ProjectGenerationPlan? pendingPlan;
    private CancellationTokenSource? generationCancellation;

    [ObservableProperty]
    private string currentPage = HomePage;

    [ObservableProperty]
    private string searchQuery = string.Empty;

    [ObservableProperty]
    private string projectDescription = string.Empty;

    [ObservableProperty]
    private FrameworkCardViewModel? selectedFramework;

    [ObservableProperty]
    private string? analysisMessage;

    [ObservableProperty]
    private bool isSidebarExpanded = true;

    [ObservableProperty]
    private string selectedTheme = "Sombre";

    [ObservableProperty]
    private FrameworkCardViewModel? selectedTemplate;

    [ObservableProperty]
    private string newProjectName = string.Empty;

    [ObservableProperty]
    private string outputDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    [ObservableProperty]
    private bool allowNetworkAccess;

    [ObservableProperty]
    private bool isPlanReviewed;

    [ObservableProperty]
    private bool isGenerating;

    [ObservableProperty]
    private string planPreviewText = string.Empty;

    [ObservableProperty]
    private string generationMessage = string.Empty;

    [ObservableProperty]
    private string generationOutput = string.Empty;

    [ObservableProperty]
    private string statusText = "Prêt";

    public MainWindowViewModel(
        FrameworkCatalog? catalog,
        string? catalogError,
        IProjectGenerationService projectGenerationService)
    {
        this.catalog = catalog;
        this.projectGenerationService = projectGenerationService;
        CatalogError = catalogError;
        FilteredFrameworks = new ObservableCollection<FrameworkCardViewModel>();
        ThemeOptions = Array.AsReadOnly(new[] { "Sombre", "Clair", "Contraste élevé", "Système" });
        AvailableTemplates = Array.AsReadOnly(catalog?.Frameworks
            .Where(framework => framework.SupportLevel != FrameworkSupportLevel.Reference)
            .Select(FrameworkCardViewModel.From)
            .ToArray() ?? Array.Empty<FrameworkCardViewModel>());
        SelectedTemplate = AvailableTemplates.FirstOrDefault(template => template.Framework.Id == "asp-net-core")
            ?? AvailableTemplates.FirstOrDefault();
        RefreshFrameworks();
    }

    public ObservableCollection<FrameworkCardViewModel> FilteredFrameworks { get; }

    public IReadOnlyList<FrameworkCardViewModel> AvailableTemplates { get; }

    public IReadOnlyList<string> ThemeOptions { get; }

    public string? CatalogError { get; }

    public bool HasCatalog => catalog is not null;

    public bool HasCatalogError => !string.IsNullOrWhiteSpace(CatalogError);

    public bool HasCatalogCount => catalog is not null;

    public bool HasNoSearchResults =>
        catalog is not null
        && !string.IsNullOrWhiteSpace(SearchQuery)
        && FilteredFrameworks.Count == 0;

    public bool IsHomePage => CurrentPage == HomePage;

    public bool IsDescriptionPage => CurrentPage == DescriptionPage;

    public bool IsCatalogPage => CurrentPage == CatalogPage;

    public bool IsDetailPage => CurrentPage == DetailPage && SelectedFramework is not null;

    public bool IsNewProjectPage => CurrentPage == NewProjectPage;

    public bool HasAnalysisMessage => !string.IsNullOrWhiteSpace(AnalysisMessage);

    public bool HasPlanPreview => pendingPlan is not null;

    public bool IsNetworkTemplate => pendingPlan?.RequiresNetwork ?? SelectedTemplate?.Framework.Id == "react";

    public bool HasGenerationMessage => !string.IsNullOrWhiteSpace(GenerationMessage);

    public bool HasGenerationOutput => !string.IsNullOrWhiteSpace(GenerationOutput);

    public bool CanAnalyze => catalog is not null && !string.IsNullOrWhiteSpace(ProjectDescription);

    public bool CanPreviewProjectPlan =>
        !IsGenerating
        && SelectedTemplate is not null
        && !string.IsNullOrWhiteSpace(NewProjectName)
        && !string.IsNullOrWhiteSpace(OutputDirectory);

    public bool CanGenerateProject =>
        !IsGenerating
        && pendingPlan is not null
        && IsPlanReviewed
        && (!pendingPlan.RequiresNetwork || AllowNetworkAccess);

    public double SidebarWidth => IsSidebarExpanded ? 240 : 48;

    public string FrameworkCount => catalog?.Frameworks.Count.ToString(CultureInfo.InvariantCulture) ?? "—";

    public string CurrentPageTitle => CurrentPage;

    public string SelectedFrameworkName => SelectedFramework?.Framework.Name ?? string.Empty;

    public string SelectedFrameworkCategory =>
        SelectedFramework is null
            ? string.Empty
            : $"{SelectedFramework.Framework.Language} · {SelectedFramework.Framework.Category}";

    public string SelectedFrameworkDescription => SelectedFramework?.Framework.Description ?? string.Empty;

    public string SelectedFrameworkSupportLabel => SelectedFramework?.SupportLabel ?? string.Empty;

    public string SelectedFrameworkSupportDescription => SelectedFramework?.SupportDescription ?? string.Empty;

    public string SelectedFrameworkDocumentationUrl => SelectedFramework?.Framework.DocumentationUrl ?? string.Empty;

    public string SelectedFrameworkCreationCommand => SelectedFramework?.Framework.CreationCommand ?? string.Empty;

    [RelayCommand]
    private void NavigateHome()
    {
        SelectedFramework = null;
        CurrentPage = HomePage;
    }

    [RelayCommand]
    private void NavigateToDescription()
    {
        SelectedFramework = null;
        CurrentPage = DescriptionPage;
    }

    [RelayCommand]
    private void NavigateToCatalog()
    {
        SelectedFramework = null;
        CurrentPage = CatalogPage;
    }

    [RelayCommand]
    private void NavigateToNewProject()
    {
        SelectedFramework = null;
        CurrentPage = NewProjectPage;
    }

    [RelayCommand]
    private void NavigateBackToCatalog()
    {
        SelectedFramework = null;
        CurrentPage = CatalogPage;
    }

    [RelayCommand(CanExecute = nameof(CanPreviewProjectPlan))]
    private void PreviewProjectPlan()
    {
        try
        {
            var templateId = SelectedTemplate?.Framework.Id
                ?? throw new InvalidOperationException("Sélectionnez un framework avant de préparer le plan.");
            var plan = ProjectGenerationPlanner.CreatePlan(templateId, NewProjectName, OutputDirectory);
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
            PlanPreviewText = FormatPlan(plan);
            GenerationMessage = "Vérifiez la destination et les opérations ci-dessous avant de confirmer.";
            StatusText = "Plan prêt à vérifier.";
        }
        catch (Exception exception) when (
            exception is ArgumentException
                or NotSupportedException
                or IOException
                or UnauthorizedAccessException)
        {
            pendingPlan = null;
            PlanPreviewText = string.Empty;
            GenerationMessage = $"Impossible de préparer le projet : {exception.Message}";
            StatusText = "Le plan n'a pas pu être préparé.";
        }

        OnPropertyChanged(nameof(HasPlanPreview));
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

        generationCancellation = new CancellationTokenSource();
        IsGenerating = true;
        GenerationMessage = "Génération en cours. Les dépendances du projet ne seront pas installées automatiquement.";
        GenerationOutput = string.Empty;
        StatusText = "Génération en cours.";
        try
        {
            var result = await projectGenerationService.GenerateAsync(
                pendingPlan,
                AllowNetworkAccess,
                generationCancellation.Token);
            GenerationMessage = $"Projet créé : {result.ProjectPath}";
            GenerationOutput = FormatProcessOutput(result.StandardOutput, result.StandardError);
            StatusText = "Projet créé.";
            pendingPlan = null;
        }
        catch (OperationCanceledException)
        {
            GenerationMessage = "Génération annulée ; le moteur a nettoyé ses fichiers temporaires.";
            StatusText = "Génération annulée.";
        }
        catch (ProjectGenerationException exception)
        {
            GenerationMessage = $"Échec de la génération : {exception.Message}";
            GenerationOutput = FormatProcessOutput(
                exception.StandardOutput ?? string.Empty,
                exception.StandardError ?? string.Empty);
            StatusText = "Échec de la génération.";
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
            StatusText = "Échec de la génération.";
        }
        finally
        {
            generationCancellation.Dispose();
            generationCancellation = null;
            IsGenerating = false;
            OnPropertyChanged(nameof(HasGenerationMessage));
            OnPropertyChanged(nameof(HasGenerationOutput));
            OnPropertyChanged(nameof(HasPlanPreview));
            OnPropertyChanged(nameof(IsNetworkTemplate));
            OnPropertyChanged(nameof(CanPreviewProjectPlan));
            OnPropertyChanged(nameof(CanGenerateProject));
            PreviewProjectPlanCommand.NotifyCanExecuteChanged();
            GenerateProjectCommand.NotifyCanExecuteChanged();
            CancelGenerationCommand.NotifyCanExecuteChanged();
        }
    }

    [RelayCommand(CanExecute = nameof(IsGenerating))]
    private void CancelGeneration()
    {
        generationCancellation?.Cancel();
    }

    [RelayCommand]
    private void AnalyzeDescription()
    {
        if (catalog is null || string.IsNullOrWhiteSpace(ProjectDescription))
        {
            AnalysisMessage = "Le catalogue est indisponible ou la description est vide.";
            return;
        }

        var analysis = ProjectDescriptionAnalyzer.Analyze(ProjectDescription);
        var recommendations = new List<FrameworkCardViewModel>();
        foreach (var recommendation in analysis.Recommendations)
        {
            var framework = catalog.FindById(recommendation.FrameworkId);
            if (framework is not null)
            {
                recommendations.Add(FrameworkCardViewModel.From(framework));
            }
        }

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

        AnalysisMessage = $"{frameworkSummary} {dockerSummary} Analyse locale par mots-clés.";
        StatusText = "Analyse locale terminée.";
    }

    partial void OnCurrentPageChanged(string value)
    {
        OnPropertyChanged(nameof(IsHomePage));
        OnPropertyChanged(nameof(IsDescriptionPage));
        OnPropertyChanged(nameof(IsCatalogPage));
        OnPropertyChanged(nameof(IsDetailPage));
        OnPropertyChanged(nameof(IsNewProjectPage));
        OnPropertyChanged(nameof(CurrentPageTitle));
        StatusText = value;
    }

    partial void OnSearchQueryChanged(string value)
    {
        RefreshFrameworks();
    }

    partial void OnProjectDescriptionChanged(string value)
    {
        OnPropertyChanged(nameof(CanAnalyze));
    }

    partial void OnSelectedTemplateChanged(FrameworkCardViewModel? value)
    {
        InvalidatePendingPlan();
    }

    partial void OnNewProjectNameChanged(string value)
    {
        InvalidatePendingPlan();
    }

    partial void OnOutputDirectoryChanged(string value)
    {
        InvalidatePendingPlan();
    }

    partial void OnAllowNetworkAccessChanged(bool value)
    {
        OnPropertyChanged(nameof(CanGenerateProject));
        GenerateProjectCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsPlanReviewedChanged(bool value)
    {
        OnPropertyChanged(nameof(CanGenerateProject));
        GenerateProjectCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsGeneratingChanged(bool value)
    {
        OnPropertyChanged(nameof(CanPreviewProjectPlan));
        OnPropertyChanged(nameof(CanGenerateProject));
        PreviewProjectPlanCommand.NotifyCanExecuteChanged();
        GenerateProjectCommand.NotifyCanExecuteChanged();
        CancelGenerationCommand.NotifyCanExecuteChanged();
    }

    partial void OnGenerationMessageChanged(string value)
    {
        OnPropertyChanged(nameof(HasGenerationMessage));
    }

    partial void OnGenerationOutputChanged(string value)
    {
        OnPropertyChanged(nameof(HasGenerationOutput));
    }

    partial void OnSelectedFrameworkChanged(FrameworkCardViewModel? value)
    {
        OnPropertyChanged(nameof(IsDetailPage));
        OnPropertyChanged(nameof(SelectedFrameworkName));
        OnPropertyChanged(nameof(SelectedFrameworkCategory));
        OnPropertyChanged(nameof(SelectedFrameworkDescription));
        OnPropertyChanged(nameof(SelectedFrameworkSupportLabel));
        OnPropertyChanged(nameof(SelectedFrameworkSupportDescription));
        OnPropertyChanged(nameof(SelectedFrameworkDocumentationUrl));
        OnPropertyChanged(nameof(SelectedFrameworkCreationCommand));
        if (value is not null)
        {
            CurrentPage = DetailPage;
        }
    }

    partial void OnAnalysisMessageChanged(string? value)
    {
        OnPropertyChanged(nameof(HasAnalysisMessage));
    }

    partial void OnIsSidebarExpandedChanged(bool value)
    {
        OnPropertyChanged(nameof(SidebarWidth));
    }

    private void RefreshFrameworks()
    {
        FilteredFrameworks.Clear();
        if (catalog is not null)
        {
            foreach (var framework in catalog.Search(SearchQuery))
            {
                FilteredFrameworks.Add(FrameworkCardViewModel.From(framework));
            }
        }

        OnPropertyChanged(nameof(HasNoSearchResults));
    }

    private void InvalidatePendingPlan()
    {
        pendingPlan = null;
        PlanPreviewText = string.Empty;
        IsPlanReviewed = false;
        OnPropertyChanged(nameof(HasPlanPreview));
        OnPropertyChanged(nameof(IsNetworkTemplate));
        OnPropertyChanged(nameof(CanPreviewProjectPlan));
        OnPropertyChanged(nameof(CanGenerateProject));
        PreviewProjectPlanCommand.NotifyCanExecuteChanged();
        GenerateProjectCommand.NotifyCanExecuteChanged();
    }

    private static string FormatPlan(ProjectGenerationPlan plan)
    {
        var lines = new List<string>
        {
            $"Modèle : {plan.TemplateId}",
            $"Destination : {plan.TargetPath}",
            $"Exécutable autorisé : {plan.Executable}",
            "Arguments transmis séparément :"
        };
        lines.AddRange(plan.Arguments.Select((argument, index) => $"  {index + 1}. {argument}"));
        lines.Add("Fichiers attendus :");
        lines.AddRange(plan.ExpectedFiles.Select(file => $"  • {file}"));
        lines.Add("Le téléchargement de dépendances du projet n'est pas automatique.");
        if (plan.RequiresNetwork)
        {
            lines.Add("Ce modèle télécharge create-vite@9.4.0 depuis npm.");
        }

        return string.Join(Environment.NewLine, lines);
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

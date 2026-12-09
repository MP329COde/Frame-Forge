using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FrameForge.Core;

namespace FrameForge.Desktop.ViewModels;

public sealed partial class DescriptionScreenViewModel : ScreenViewModel
{
    private readonly FrameworkCatalog? catalog;

    [ObservableProperty]
    private string projectDescription = string.Empty;

    [ObservableProperty]
    private string? analysisMessage;

    public DescriptionScreenViewModel(MainWindowViewModel shell, FrameworkCatalog? catalog)
        : base(shell)
    {
        this.catalog = catalog;
    }

    public override bool IsActive => Shell.IsDescriptionPage;

    public ObservableCollection<DescriptionRecommendationViewModel> DescriptionRecommendations { get; } = new();

    public bool HasAnalysisMessage => !string.IsNullOrWhiteSpace(AnalysisMessage);

    public bool HasDescriptionRecommendations => DescriptionRecommendations.Count > 0;

    public bool CanAnalyze => catalog is not null && !string.IsNullOrWhiteSpace(ProjectDescription);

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
    private void AnalyzeDescription()
    {
        if (catalog is null || string.IsNullOrWhiteSpace(ProjectDescription))
        {
            DescriptionRecommendations.Clear();
            OnPropertyChanged(nameof(HasDescriptionRecommendations));
            AnalysisMessage = "Le catalogue est indisponible ou la description est vide.";
            return;
        }

        var analysis = ProjectDescriptionAnalyzer.Analyze(ProjectDescription, catalog);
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
        Shell.StatusText = "Analyse locale terminée.";
    }

    partial void OnProjectDescriptionChanged(string value)
    {
        OnPropertyChanged(nameof(CanAnalyze));
        AnalyzeDescriptionCommand.NotifyCanExecuteChanged();
    }

    partial void OnAnalysisMessageChanged(string? value)
    {
        OnPropertyChanged(nameof(HasAnalysisMessage));
    }

    private static string FormatResourceIntent(ResourceIntent intent) => intent switch
    {
        ResourceIntent.Requested => "demandé",
        ResourceIntent.Excluded => "exclu",
        _ => throw new ArgumentOutOfRangeException(nameof(intent), intent, null)
    };
}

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

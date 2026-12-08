using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FrameForge.Core;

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

    private readonly FrameworkCatalog? catalog;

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
    private string statusText = "Prêt";

    public MainWindowViewModel(FrameworkCatalog? catalog, string? catalogError)
    {
        this.catalog = catalog;
        CatalogError = catalogError;
        FilteredFrameworks = new ObservableCollection<FrameworkCardViewModel>();
        ThemeOptions = Array.AsReadOnly(new[] { "Sombre", "Clair", "Contraste élevé", "Système" });
        RefreshFrameworks();
    }

    public ObservableCollection<FrameworkCardViewModel> FilteredFrameworks { get; }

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

    public bool HasAnalysisMessage => !string.IsNullOrWhiteSpace(AnalysisMessage);

    public bool CanAnalyze => catalog is not null && !string.IsNullOrWhiteSpace(ProjectDescription);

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
    private void NavigateBackToCatalog()
    {
        SelectedFramework = null;
        CurrentPage = CatalogPage;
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
}

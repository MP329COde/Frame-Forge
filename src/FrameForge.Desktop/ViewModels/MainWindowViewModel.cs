using System.ComponentModel;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FrameForge.Core;
using FrameForge.Desktop.Services;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.ViewModels;

public sealed record FrameworkCardViewModel(
    FrameworkDefinition Framework,
    string SupportLabel,
    string SupportDescription,
    bool IsFavorite = false)
{
    public bool CanCreate => Framework.SupportLevel != FrameworkSupportLevel.Reference;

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

public sealed record PaletteEntryViewModel(
    string Label,
    string Kind,
    string SearchText,
    ICommand Command,
    object? Parameter = null);

public partial class MainWindowViewModel : ObservableObject
{
    private const int CatalogPageSize = 12;
    private const string HomePage = "Accueil";
    private const string ProjectsPage = "Projets";
    private const string AllProjectTemplates = "Tous les modèles";
    private const string DescriptionPage = "Décrire un projet";
    private const string CatalogPage = "Catalogue";
    private const string DetailPage = "Détail";
    private const string ComparePage = "Comparer";
    private const string NewProjectPage = "Nouveau projet";

    private readonly FrameworkCatalog? catalog;
    private readonly IProjectGenerationService projectGenerationService;
    private readonly LocalPreferencesStore? preferencesStore;
    private readonly IProjectHistoryStore? projectHistoryStore;
    private IReadOnlyList<RecentProject>? legacyProjects;
    private readonly Stack<PageState> backHistory = new();
    private readonly Stack<PageState> forwardHistory = new();
    private readonly HashSet<string> favoriteFrameworkIds = new(StringComparer.Ordinal);
    private readonly List<string> comparedFrameworkIds = [];
    private readonly List<PaletteEntryViewModel> paletteEntries = [];
    private ProjectGenerationPlan? pendingPlan;
    private CancellationTokenSource? generationCancellation;
    private readonly object generationLogLock = new();
    private bool isRestoringNavigation;
    private bool isSidebarManuallyConfigured;
    private int catalogPage = 1;

    private sealed record PageState(string Page, FrameworkCardViewModel? Framework);
    private PageState committedPageState = new(HomePage, null);

    [ObservableProperty]
    private string currentPage = HomePage;

    [ObservableProperty]
    private string searchQuery = string.Empty;

    [ObservableProperty]
    private bool isPaletteOpen;

    [ObservableProperty]
    private string paletteQuery = string.Empty;

    [ObservableProperty]
    private PaletteEntryViewModel? selectedPaletteEntry;

    [ObservableProperty]
    private string selectedCategory = "Toutes";

    [ObservableProperty]
    private string selectedLanguage = "Tous";

    [ObservableProperty]
    private bool showFavoritesOnly;

    [ObservableProperty]
    private string selectedCatalogSort = "Ordre du catalogue";

    [ObservableProperty]
    private bool isCatalogGridView = true;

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
    private ObservableCollection<string> generationLog = new();

    [ObservableProperty]
    private string statusText = "Prêt";

    [ObservableProperty]
    private string? preferencesError;

    [ObservableProperty]
    private string? projectHistoryError;

    [ObservableProperty]
    private string projectSearchQuery = string.Empty;

    [ObservableProperty]
    private string selectedProjectTemplateFilter = AllProjectTemplates;

    [ObservableProperty]
    private RecentProject? selectedProject;

    public MainWindowViewModel(
        FrameworkCatalog? catalog,
        string? catalogError,
        IProjectGenerationService projectGenerationService,
        LocalPreferencesStore? preferencesStore = null,
        LocalPreferences? preferences = null,
        string? preferencesError = null,
        IProjectHistoryStore? projectHistoryStore = null)
    {
        this.catalog = catalog;
        this.projectGenerationService = projectGenerationService;
        this.preferencesStore = preferencesStore;
        this.projectHistoryStore = projectHistoryStore;
        legacyProjects = preferencesError is null ? preferences?.RecentProjects ?? [] : null;
        CatalogError = catalogError;
        PreferencesError = preferencesError;
        FilteredFrameworks = new ObservableCollection<FrameworkCardViewModel>();
        PagedFrameworks = new ObservableCollection<FrameworkCardViewModel>();
        DescriptionRecommendations = new ObservableCollection<FrameworkCardViewModel>();
        FilteredPaletteEntries = new ObservableCollection<PaletteEntryViewModel>();
        RecentProjects = new ObservableCollection<RecentProject>();
        HomeScreen = new HomeScreenViewModel(this);
        ProjectsScreen = new ProjectsScreenViewModel(this);
        DescriptionScreen = new DescriptionScreenViewModel(this);
        CatalogScreen = new CatalogScreenViewModel(this);
        FrameworkDetailScreen = new FrameworkDetailScreenViewModel(this);
        CompareScreen = new CompareScreenViewModel(this);
        NewProjectScreen = new NewProjectScreenViewModel(this);
        ThemeOptions = Array.AsReadOnly(new[] { "Sombre", "Clair", "Contraste élevé", "Système" });
        CategoryOptions = Array.AsReadOnly(new[] { "Toutes" }.Concat(catalog?.Frameworks
            .Select(framework => framework.Category)
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(category => category, StringComparer.CurrentCultureIgnoreCase)
            .ToArray() ?? Array.Empty<string>()).ToArray());
        LanguageOptions = Array.AsReadOnly(new[] { "Tous" }.Concat(catalog?.Frameworks
            .Select(framework => framework.Language)
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(language => language, StringComparer.CurrentCultureIgnoreCase)
            .ToArray() ?? Array.Empty<string>()).ToArray());
        AvailableTemplates = Array.AsReadOnly(catalog?.Frameworks
            .Where(framework => framework.SupportLevel != FrameworkSupportLevel.Reference)
            .Select(FrameworkCardViewModel.From)
            .ToArray() ?? Array.Empty<FrameworkCardViewModel>());
        SelectedTemplate = AvailableTemplates.FirstOrDefault(template => template.Framework.Id == "asp-net-core")
            ?? AvailableTemplates.FirstOrDefault();
        if (preferences is not null)
        {
            if (ThemeOptions.Contains(preferences.Theme, StringComparer.Ordinal))
            {
                SelectedTheme = preferences.Theme;
            }
            else
            {
                PreferencesError ??= "Le thème enregistré n’est pas reconnu. Choisissez un thème valide pour le remplacer.";
            }

            favoriteFrameworkIds.UnionWith(preferences.FavoriteFrameworkIds);
        }

        RefreshFrameworks();
    }

    public ObservableCollection<FrameworkCardViewModel> FilteredFrameworks { get; }

    public HomeScreenViewModel HomeScreen { get; }

    public ProjectsScreenViewModel ProjectsScreen { get; }

    public DescriptionScreenViewModel DescriptionScreen { get; }

    public CatalogScreenViewModel CatalogScreen { get; }

    public FrameworkDetailScreenViewModel FrameworkDetailScreen { get; }

    public CompareScreenViewModel CompareScreen { get; }

    public NewProjectScreenViewModel NewProjectScreen { get; }

    public ObservableCollection<FrameworkCardViewModel> PagedFrameworks { get; }

    public int CatalogResultCount => FilteredFrameworks.Count;

    public int CatalogPageNumber => catalogPage;

    public int CatalogPageCount => (CatalogResultCount + CatalogPageSize - 1) / CatalogPageSize;

    public string CatalogPageStatus => CatalogPageCount == 0
        ? "0 résultat · Page 0 / 0"
        : $"{CatalogResultCount} résultat(s) · Page {CatalogPageNumber} / {CatalogPageCount}";

    public ObservableCollection<FrameworkCardViewModel> DescriptionRecommendations { get; }

    public ObservableCollection<PaletteEntryViewModel> FilteredPaletteEntries { get; }

    public ObservableCollection<RecentProject> RecentProjects { get; }

    public ObservableCollection<RecentProject> FilteredProjects { get; } = new();

    public ObservableCollection<string> ProjectTemplateFilters { get; } = new([AllProjectTemplates]);

    public bool HasSelectedProject => SelectedProject is not null;

    public bool HasNoProjectResults => FilteredProjects.Count == 0 && !HasProjectHistoryError;

    public string ProjectHistorySummary => $"{FilteredProjects.Count} / {RecentProjects.Count} projet(s) dans l’historique local";

    public string SelectedProjectGeneratedAt =>
        SelectedProject?.GeneratedAt.ToLocalTime().ToString("g", CultureInfo.CurrentCulture) ?? string.Empty;

    public bool CanReuseSelectedProject => SelectedProject is not null
        && AvailableTemplates.Any(template => template.Framework.Id == SelectedProject.TemplateId)
        && !string.IsNullOrWhiteSpace(Path.GetDirectoryName(SelectedProject.ProjectPath));

    public bool CanRemoveSelectedProject => SelectedProject is not null
        && !HasProjectHistoryError
        && projectHistoryStore is not null;

    public bool HasNoPaletteResults => FilteredPaletteEntries.Count == 0;

    public bool HasRecentProjects => RecentProjects.Count > 0;

    public IReadOnlyList<FrameworkCardViewModel> AvailableTemplates { get; }

    public IReadOnlyList<string> ThemeOptions { get; }

    public IReadOnlyList<string> CategoryOptions { get; }

    public IReadOnlyList<string> LanguageOptions { get; }

    public IReadOnlyList<string> CatalogSortOptions { get; } =
        Array.AsReadOnly(new[] { "Ordre du catalogue", "Nom : A à Z", "Nom : Z à A" });

    public bool IsCatalogListView => !IsCatalogGridView;

    public int CatalogColumns => IsCatalogGridView ? 3 : 1;

    public double CatalogCardMinHeight => IsCatalogGridView ? 190 : 0;

    public string? CatalogError { get; }

    public bool HasCatalog => catalog is not null;

    public bool HasCatalogError => !string.IsNullOrWhiteSpace(CatalogError);

    public bool HasPreferencesError => !string.IsNullOrWhiteSpace(PreferencesError);

    public bool HasProjectHistoryError => !string.IsNullOrWhiteSpace(ProjectHistoryError);

    public async Task LoadProjectHistoryAsync()
    {
        if (projectHistoryStore is null)
        {
            return;
        }

        try
        {
            ReplaceRecentProjects(await projectHistoryStore.LoadAsync(legacyProjects));
            legacyProjects = [];
            ProjectHistoryError = null;
        }
        catch (ProjectHistoryException exception)
        {
            ProjectHistoryError = $"Impossible de lire ou migrer l’historique local : {exception.Message}";
        }
    }

    public bool HasCatalogCount => catalog is not null;

    public bool HasNoSearchResults =>
        catalog is not null
        && (ShowFavoritesOnly || !string.IsNullOrWhiteSpace(SearchQuery)
            || SelectedCategory != "Toutes" || SelectedLanguage != "Tous")
        && FilteredFrameworks.Count == 0;

    public bool IsHomePage => CurrentPage == HomePage;

    public bool IsProjectsPage => CurrentPage == ProjectsPage;

    public bool CanStartProjectFromHeader => IsHomePage || IsProjectsPage;

    public bool IsDescriptionPage => CurrentPage == DescriptionPage;

    public bool IsCatalogPage => CurrentPage == CatalogPage;

    public bool IsDetailPage => CurrentPage == DetailPage && SelectedFramework is not null;

    public bool IsComparePage => CurrentPage == ComparePage;

    public bool IsNewProjectPage => CurrentPage == NewProjectPage;

    public bool IsCatalogNavigationActive => IsCatalogPage || IsDetailPage;

    public bool CanNavigateBack => backHistory.Count > 0;

    public bool CanNavigateForward => forwardHistory.Count > 0;

    public bool IsDarkThemeSelected => SelectedTheme == "Sombre";

    public bool IsLightThemeSelected => SelectedTheme == "Clair";

    public bool IsHighContrastThemeSelected => SelectedTheme == "Contraste élevé";

    public bool IsSystemThemeSelected => SelectedTheme == "Système";

    public bool HasAnalysisMessage => !string.IsNullOrWhiteSpace(AnalysisMessage);

    public bool HasPlanPreview => pendingPlan is not null;

    public bool IsNetworkTemplate => pendingPlan?.RequiresNetwork ?? SelectedTemplate?.Framework.Id == "react";

    public bool HasGenerationMessage => !string.IsNullOrWhiteSpace(GenerationMessage);

    public bool HasGenerationOutput => !string.IsNullOrWhiteSpace(GenerationOutput);

    public bool HasGenerationLog => GenerationLog.Count > 0;

    public bool CanAnalyze => catalog is not null && !string.IsNullOrWhiteSpace(ProjectDescription);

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

    public double SidebarWidth => IsSidebarExpanded ? 240 : 48;

    public void ApplyResponsiveSidebarState(bool isExpanded)
    {
        if (!isSidebarManuallyConfigured)
        {
            IsSidebarExpanded = isExpanded;
        }
    }

    public string FrameworkCount => catalog?.Frameworks.Count.ToString(CultureInfo.InvariantCulture) ?? "—";

    public string CurrentPageTitle => CurrentPage;

    public int GenerationTemplateCount => AvailableTemplates.Count;

    public int CompareCount => comparedFrameworkIds.Count;

    public bool HasNoComparisons => comparedFrameworkIds.Count == 0;

    public IReadOnlyList<FrameworkCardViewModel> ComparedFrameworks => catalog is null
        ? Array.Empty<FrameworkCardViewModel>()
        : comparedFrameworkIds
            .Select(catalog.FindById)
            .OfType<FrameworkDefinition>()
            .Select(framework =>
            {
                var card = FrameworkCardViewModel.From(framework);
                return card with { IsFavorite = favoriteFrameworkIds.Contains(framework.Id) };
            })
            .ToArray();

    public bool IsSelectedFrameworkFavorite => SelectedFramework?.IsFavorite ?? false;

    public bool HasDescriptionRecommendations => DescriptionRecommendations.Count > 0;

    public string CurrentPageSection => CurrentPage switch
    {
        HomePage or DescriptionPage or NewProjectPage => "CRÉER",
        CatalogPage or DetailPage or ComparePage => "EXPLORER",
        ProjectsPage => "GÉRER",
        _ => "FRAMEFORGE"
    };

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
    private void OpenPalette()
    {
        paletteEntries.Clear();
        paletteEntries.AddRange(
        [
            new("Ouvrir : Accueil", "Page", "home", NavigateHomeCommand),
            new("Ouvrir : Projets", "Page", "projects local history", NavigateToProjectsCommand),
            new("Ouvrir : Décrire un projet", "Page", "describe", NavigateToDescriptionCommand),
            new("Ouvrir : Catalogue", "Page", "catalog", NavigateToCatalogCommand),
            new("Ouvrir : Comparer", "Page", "compare", NavigateToCompareCommand),
            new("Ouvrir : Nouveau projet", "Page", "new project", NavigateToNewProjectCommand)
        ]);
        foreach (var theme in ThemeOptions)
        {
            paletteEntries.Add(new($"Thème : {theme}", "Thème", "theme", SelectThemeCommand, theme));
        }

        if (catalog is not null)
        {
            foreach (var framework in catalog.Frameworks)
            {
                var card = FrameworkCardViewModel.From(framework) with
                {
                    IsFavorite = favoriteFrameworkIds.Contains(framework.Id)
                };
                var searchText = $"{framework.Id} {framework.Language} {framework.Category}";
                paletteEntries.Add(new($"Détail : {framework.Name}", "Framework", searchText, OpenFrameworkDetailsCommand, card));
                if (card.CanCreate)
                {
                    paletteEntries.Add(new($"Créer : {framework.Name}", "Projet", searchText, UseFrameworkForProjectCommand, framework.Id));
                }
            }
        }

        PaletteQuery = string.Empty;
        RefreshPaletteEntries();
        IsPaletteOpen = true;
    }

    [RelayCommand]
    private void ClosePalette()
    {
        IsPaletteOpen = false;
    }

    [RelayCommand]
    private void ExecutePaletteEntry(PaletteEntryViewModel? entry)
    {
        if (!IsPaletteOpen || entry is null || !FilteredPaletteEntries.Contains(entry)
            || !entry.Command.CanExecute(entry.Parameter))
        {
            return;
        }

        ClosePalette();
        entry.Command.Execute(entry.Parameter);
    }

    private void RefreshPaletteEntries()
    {
        var terms = PaletteQuery.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        FilteredPaletteEntries.Clear();
        foreach (var entry in paletteEntries)
        {
            var searchable = $"{entry.Label} {entry.Kind} {entry.SearchText}";
            if (terms.All(term => CultureInfo.CurrentCulture.CompareInfo.IndexOf(
                searchable, term, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0))
            {
                FilteredPaletteEntries.Add(entry);
            }
        }

        SelectedPaletteEntry = FilteredPaletteEntries.FirstOrDefault();
        OnPropertyChanged(nameof(HasNoPaletteResults));
    }

    [RelayCommand]
    private void NavigateHome()
    {
        NavigateToPage(HomePage);
    }

    [RelayCommand]
    private void NavigateToProjects()
    {
        NavigateToPage(ProjectsPage);
    }

    [RelayCommand]
    private Task RefreshProjectHistoryAsync() => LoadProjectHistoryAsync();

    [RelayCommand(CanExecute = nameof(CanReuseSelectedProject))]
    private void ReuseSelectedProject() => UseRecentProjectSetup(SelectedProject);

    [RelayCommand(CanExecute = nameof(CanRemoveSelectedProject))]
    private async Task RemoveSelectedProjectAsync()
    {
        if (SelectedProject is null || projectHistoryStore is null)
        {
            return;
        }

        try
        {
            ReplaceRecentProjects(await projectHistoryStore.RemoveAsync(SelectedProject.ProjectPath));
            ProjectHistoryError = null;
        }
        catch (ProjectHistoryException exception)
        {
            ProjectHistoryError = $"Impossible de retirer le projet de l’historique local : {exception.Message}";
        }
    }

    [RelayCommand]
    private void NavigateToDescription()
    {
        NavigateToPage(DescriptionPage);
    }

    [RelayCommand]
    private void NavigateToCatalog()
    {
        NavigateToPage(CatalogPage);
    }

    [RelayCommand]
    private void NavigateToNewProject()
    {
        NavigateToPage(NewProjectPage);
    }

    [RelayCommand]
    private void NavigateBackToCatalog()
    {
        NavigateToPage(CatalogPage);
    }

    [RelayCommand]
    private void NavigateToCompare()
    {
        NavigateToPage(ComparePage);
    }

    [RelayCommand]
    private void OpenFrameworkDetails(FrameworkCardViewModel? framework)
    {
        if (framework is not null)
        {
            SelectedFramework = framework;
        }
    }

    [RelayCommand]
    private void ToggleComparison(FrameworkCardViewModel? framework)
    {
        if (framework is null)
        {
            return;
        }

        var id = framework.Framework.Id;
        if (!comparedFrameworkIds.Remove(id))
        {
            if (comparedFrameworkIds.Count >= 3)
            {
                StatusText = "Vous pouvez comparer jusqu’à trois frameworks.";
                return;
            }

            comparedFrameworkIds.Add(id);
        }

        OnPropertyChanged(nameof(ComparedFrameworks));
        OnPropertyChanged(nameof(CompareCount));
        OnPropertyChanged(nameof(HasNoComparisons));
        StatusText = $"{CompareCount} framework(s) sélectionné(s) pour la comparaison.";
    }

    [RelayCommand]
    private void ToggleSidebar()
    {
        isSidebarManuallyConfigured = true;
        IsSidebarExpanded = !IsSidebarExpanded;
    }

    [RelayCommand(CanExecute = nameof(CanNavigateBack))]
    private void NavigateBack()
    {
        NavigateHistory(backHistory, forwardHistory);
    }

    [RelayCommand(CanExecute = nameof(CanNavigateForward))]
    private void NavigateForward()
    {
        NavigateHistory(forwardHistory, backHistory);
    }

    [RelayCommand]
    private async Task SelectThemeAsync(string? theme)
    {
        if (theme is not null && ThemeOptions.Contains(theme, StringComparer.Ordinal))
        {
            SelectedTheme = theme;
            await SavePreferencesAsync();
        }
    }

    [RelayCommand]
    private void UseExample(string? example)
    {
        if (!string.IsNullOrWhiteSpace(example))
        {
            ProjectDescription = example;
            NavigateToPage(DescriptionPage);
        }
    }

    [RelayCommand]
    private void UseFrameworkForProject(string? frameworkId)
    {
        var template = AvailableTemplates.FirstOrDefault(item =>
            string.Equals(item.Framework.Id, frameworkId, StringComparison.Ordinal));
        if (template is null)
        {
            StatusText = "Ce framework n’est pas disponible dans l’assistant de génération.";
            return;
        }

        SelectedTemplate = template;
        NavigateToPage(NewProjectPage);
    }

    [RelayCommand]
    private async Task ToggleFavoriteAsync(FrameworkCardViewModel? framework)
    {
        if (framework is null)
        {
            return;
        }

        if (!favoriteFrameworkIds.Add(framework.Framework.Id))
        {
            favoriteFrameworkIds.Remove(framework.Framework.Id);
        }

        RefreshFrameworks();
        if (SelectedFramework?.Framework.Id == framework.Framework.Id)
        {
            SelectedFramework = SelectedFramework with
            {
                IsFavorite = favoriteFrameworkIds.Contains(framework.Framework.Id)
            };
            committedPageState = CapturePageState();
        }

        OnPropertyChanged(nameof(FavoriteCount));
        await SavePreferencesAsync();
    }

    [RelayCommand]
    private void ToggleFavoritesOnly()
    {
        ShowFavoritesOnly = !ShowFavoritesOnly;
    }

    [RelayCommand]
    private void ResetCatalogFilters()
    {
        SearchQuery = string.Empty;
        SelectedCategory = "Toutes";
        SelectedLanguage = "Tous";
        ShowFavoritesOnly = false;
    }

    [RelayCommand]
    private void ShowCatalogGrid() => IsCatalogGridView = true;

    [RelayCommand]
    private void ShowCatalogList() => IsCatalogGridView = false;

    [RelayCommand(CanExecute = nameof(CanGoToPreviousCatalogPage))]
    private void PreviousCatalogPage()
    {
        if (!CanGoToPreviousCatalogPage())
        {
            return;
        }

        catalogPage--;
        RefreshCatalogPage();
    }

    private bool CanGoToPreviousCatalogPage() => catalogPage > 1;

    [RelayCommand(CanExecute = nameof(CanGoToNextCatalogPage))]
    private void NextCatalogPage()
    {
        if (!CanGoToNextCatalogPage())
        {
            return;
        }

        catalogPage++;
        RefreshCatalogPage();
    }

    private bool CanGoToNextCatalogPage() => catalogPage < CatalogPageCount;

    [RelayCommand]
    private void OpenDocumentation()
    {
        var documentationUrl = SelectedFramework?.Framework.DocumentationUrl;
        if (!Uri.TryCreate(documentationUrl, UriKind.Absolute, out var documentationUri)
            || documentationUri.Scheme != Uri.UriSchemeHttps)
        {
            StatusText = "L’adresse de documentation n’est pas une URL HTTPS valide.";
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(documentationUri.AbsoluteUri)
            {
                UseShellExecute = true
            });
            StatusText = "Documentation ouverte dans le navigateur.";
        }
        catch (Exception exception) when (
            exception is InvalidOperationException
                or System.ComponentModel.Win32Exception
                or UnauthorizedAccessException)
        {
            StatusText = $"Impossible d’ouvrir la documentation : {exception.Message}";
        }
    }

    public int FavoriteCount => favoriteFrameworkIds.Count;

    [RelayCommand(CanExecute = nameof(CanPreviewProjectPlan))]
    private async Task PreviewProjectPlanAsync(CancellationToken cancellationToken)
    {
        pendingPlan = null;
        IsPlanReviewed = false;
        PlanPreviewText = string.Empty;
        GenerationMessage = "Vérification des prérequis de la recette…";
        StatusText = "Vérification des outils requis.";
        OnPropertyChanged(nameof(HasPlanPreview));
        OnPropertyChanged(nameof(HasGenerationMessage));
        OnPropertyChanged(nameof(CanGenerateProject));
        GenerateProjectCommand.NotifyCanExecuteChanged();

        try
        {
            var templateId = SelectedTemplate?.Framework.Id
                ?? throw new InvalidOperationException("Sélectionnez un framework avant de préparer le plan.");
            var plan = ProjectGenerationPlanner.CreatePlan(templateId, NewProjectName, OutputDirectory);
            var toolChecks = await RecipeToolAvailabilityProbe.CheckAsync(plan.Tools, cancellationToken);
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
            StatusText = "Plan prêt à vérifier.";
        }
        catch (OperationCanceledException)
        {
            pendingPlan = null;
            PlanPreviewText = string.Empty;
            GenerationMessage = "La vérification des prérequis a été annulée.";
            StatusText = "Le plan n'a pas été préparé.";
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

        var plan = pendingPlan;
        generationCancellation = new CancellationTokenSource();
        IsGenerating = true;
        GenerationMessage = "Génération en cours. Les dépendances du projet ne seront pas installées automatiquement.";
        GenerationOutput = string.Empty;
        GenerationLog.Clear();
        OnPropertyChanged(nameof(HasGenerationLog));
        StatusText = "Génération en cours.";
        try
        {
            var result = await projectGenerationService.GenerateAsync(
                plan,
                AllowNetworkAccess,
                generationCancellation.Token,
                new Progress<ProjectGenerationOutput>(AppendGenerationOutput));
            GenerationMessage = $"Projet créé : {result.ProjectPath}";
            GenerationOutput = FormatProcessOutput(result.StandardOutput, result.StandardError);
            StatusText = "Projet créé.";
            await RecordRecentProjectAsync(new RecentProject(
                plan.ProjectName,
                plan.TemplateId,
                result.ProjectPath,
                DateTimeOffset.UtcNow));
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

    private void AppendGenerationOutput(ProjectGenerationOutput output)
    {
        var streamLabel = output.Stream == ProjectGenerationOutputStream.StandardError ? "ERR" : "OUT";
        lock (generationLogLock)
        {
            GenerationLog.Add($"{streamLabel} · {output.Text}");
            OnPropertyChanged(nameof(HasGenerationLog));
        }
    }

    [RelayCommand]
    private void UseRecentProjectSetup(RecentProject? project)
    {
        if (project is null)
        {
            return;
        }

        var template = AvailableTemplates.FirstOrDefault(item =>
            string.Equals(item.Framework.Id, project.TemplateId, StringComparison.Ordinal));
        var outputDirectory = Path.GetDirectoryName(project.ProjectPath);
        if (template is null || string.IsNullOrWhiteSpace(outputDirectory))
        {
            StatusText = "La configuration de ce projet n’est plus disponible.";
            return;
        }

        SelectedTemplate = template;
        NewProjectName = project.ProjectName;
        OutputDirectory = outputDirectory;
        NavigateToPage(NewProjectPage);
        StatusText = "Configuration du projet restaurée. Vérifiez la destination avant toute génération.";
    }

    [RelayCommand]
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
        var recommendations = new List<FrameworkCardViewModel>();
        DescriptionRecommendations.Clear();
        foreach (var recommendation in analysis.Recommendations)
        {
            var framework = catalog.FindById(recommendation.FrameworkId);
            if (framework is not null)
            {
                var card = FrameworkCardViewModel.From(framework);
                var favoriteCard = card with { IsFavorite = favoriteFrameworkIds.Contains(framework.Id) };
                recommendations.Add(favoriteCard);
                DescriptionRecommendations.Add(favoriteCard);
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
        var recommendationDetails = string.Join(
            " ",
            analysis.Recommendations.Select(recommendation =>
            {
                var alternatives = recommendation.Alternatives.Count == 0
                    ? string.Empty
                    : $"Alternatives : {string.Join(", ", recommendation.Alternatives)}.";
                var prerequisites = recommendation.Prerequisites.Count == 0
                    ? string.Empty
                    : $"Prérequis : {string.Join(", ", recommendation.Prerequisites)}.";
                return $"{alternatives} {prerequisites}".Trim();
            }).Where(detail => detail.Length > 0));

        AnalysisMessage = $"{projectTypeSummary} {languageSummary} {frameworkSummary} {dockerSummary} " +
            $"{moduleSummary} {serviceSummary} {recognizedTermsSummary} {recommendationDetails} " +
            "Analyse locale par mots-clés.";
        StatusText = "Analyse locale terminée.";
    }

    private static string FormatResourceIntent(ResourceIntent intent) => intent switch
    {
        ResourceIntent.Requested => "demandé",
        ResourceIntent.Excluded => "exclu",
        _ => throw new ArgumentOutOfRangeException(nameof(intent), intent, null)
    };

    partial void OnCurrentPageChanged(string value)
    {
        OnPropertyChanged(nameof(IsHomePage));
        OnPropertyChanged(nameof(IsProjectsPage));
        OnPropertyChanged(nameof(CanStartProjectFromHeader));
        OnPropertyChanged(nameof(IsDescriptionPage));
        OnPropertyChanged(nameof(IsCatalogPage));
        OnPropertyChanged(nameof(IsDetailPage));
        OnPropertyChanged(nameof(IsComparePage));
        OnPropertyChanged(nameof(IsNewProjectPage));
        OnPropertyChanged(nameof(IsCatalogNavigationActive));
        OnPropertyChanged(nameof(CurrentPageTitle));
        OnPropertyChanged(nameof(CurrentPageSection));
        StatusText = value;
    }

    partial void OnSearchQueryChanged(string value)
    {
        RefreshFrameworks(resetPage: true);
    }

    partial void OnPaletteQueryChanged(string value)
    {
        RefreshPaletteEntries();
    }

    partial void OnSelectedCategoryChanged(string value)
    {
        RefreshFrameworks(resetPage: true);
    }

    partial void OnSelectedLanguageChanged(string value)
    {
        RefreshFrameworks(resetPage: true);
    }

    partial void OnShowFavoritesOnlyChanged(bool value)
    {
        RefreshFrameworks(resetPage: true);
    }

    partial void OnSelectedCatalogSortChanged(string value)
    {
        RefreshFrameworks(resetPage: true);
    }

    partial void OnIsCatalogGridViewChanged(bool value)
    {
        OnPropertyChanged(nameof(IsCatalogListView));
        OnPropertyChanged(nameof(CatalogColumns));
        OnPropertyChanged(nameof(CatalogCardMinHeight));
    }

    partial void OnSelectedThemeChanged(string value)
    {
        OnPropertyChanged(nameof(IsDarkThemeSelected));
        OnPropertyChanged(nameof(IsLightThemeSelected));
        OnPropertyChanged(nameof(IsHighContrastThemeSelected));
        OnPropertyChanged(nameof(IsSystemThemeSelected));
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
        OnPropertyChanged(nameof(IsSelectedFrameworkFavorite));
        if (value is not null && !isRestoringNavigation)
        {
            NavigateToPage(DetailPage, value, committedPageState);
        }
    }

    partial void OnAnalysisMessageChanged(string? value)
    {
        OnPropertyChanged(nameof(HasAnalysisMessage));
    }

    partial void OnPreferencesErrorChanged(string? value)
    {
        OnPropertyChanged(nameof(HasPreferencesError));
    }

    partial void OnProjectHistoryErrorChanged(string? value)
    {
        OnPropertyChanged(nameof(HasProjectHistoryError));
        OnPropertyChanged(nameof(HasNoProjectResults));
        RemoveSelectedProjectCommand.NotifyCanExecuteChanged();
    }

    partial void OnProjectSearchQueryChanged(string value) => RefreshFilteredProjects();

    partial void OnSelectedProjectTemplateFilterChanged(string value) => RefreshFilteredProjects();

    partial void OnSelectedProjectChanged(RecentProject? value)
    {
        OnPropertyChanged(nameof(HasSelectedProject));
        OnPropertyChanged(nameof(SelectedProjectGeneratedAt));
        OnPropertyChanged(nameof(CanReuseSelectedProject));
        ReuseSelectedProjectCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(CanRemoveSelectedProject));
        RemoveSelectedProjectCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsSidebarExpandedChanged(bool value)
    {
        OnPropertyChanged(nameof(SidebarWidth));
    }

    private void RefreshFrameworks(bool resetPage = false)
    {
        FilteredFrameworks.Clear();
        if (catalog is not null)
        {
            var matches = catalog.Search(SearchQuery)
                .Where(framework => SelectedCategory == "Toutes"
                    || string.Equals(framework.Category, SelectedCategory, StringComparison.CurrentCultureIgnoreCase))
                .Where(framework => SelectedLanguage == "Tous"
                    || string.Equals(framework.Language, SelectedLanguage, StringComparison.CurrentCultureIgnoreCase))
                .Where(framework => !ShowFavoritesOnly || favoriteFrameworkIds.Contains(framework.Id));

            matches = SelectedCatalogSort switch
            {
                "Nom : A à Z" => matches.OrderBy(framework => framework.Name, StringComparer.CurrentCultureIgnoreCase),
                "Nom : Z à A" => matches.OrderByDescending(framework => framework.Name, StringComparer.CurrentCultureIgnoreCase),
                _ => matches
            };

            foreach (var framework in matches)
            {
                var card = FrameworkCardViewModel.From(framework);
                FilteredFrameworks.Add(card with { IsFavorite = favoriteFrameworkIds.Contains(framework.Id) });
            }
        }

        catalogPage = resetPage ? 1 : Math.Min(catalogPage, Math.Max(1, CatalogPageCount));
        OnPropertyChanged(nameof(CatalogResultCount));
        OnPropertyChanged(nameof(CatalogPageCount));
        OnPropertyChanged(nameof(HasNoSearchResults));
        RefreshCatalogPage();
    }

    private void RefreshCatalogPage()
    {
        PagedFrameworks.Clear();
        foreach (var card in FilteredFrameworks.Skip((catalogPage - 1) * CatalogPageSize).Take(CatalogPageSize))
        {
            PagedFrameworks.Add(card);
        }

        OnPropertyChanged(nameof(CatalogPageNumber));
        OnPropertyChanged(nameof(CatalogPageStatus));
        PreviousCatalogPageCommand.NotifyCanExecuteChanged();
        NextCatalogPageCommand.NotifyCanExecuteChanged();
    }

    private void NavigateToPage(
        string page,
        FrameworkCardViewModel? framework = null,
        PageState? previousState = null)
    {
        var next = new PageState(page, framework);
        if (AreSamePage(CapturePageState(), next))
        {
            committedPageState = next;
            return;
        }

        backHistory.Push(previousState ?? CapturePageState());
        forwardHistory.Clear();
        RestorePageState(next);
        NotifyNavigationChanged();
    }

    private PageState CapturePageState() => new(CurrentPage, SelectedFramework);

    private static bool AreSamePage(PageState left, PageState right) =>
        string.Equals(left.Page, right.Page, StringComparison.Ordinal)
        && string.Equals(
            left.Framework?.Framework.Id,
            right.Framework?.Framework.Id,
            StringComparison.Ordinal);

    private void NavigateHistory(Stack<PageState> source, Stack<PageState> destination)
    {
        if (source.Count == 0)
        {
            return;
        }

        destination.Push(CapturePageState());
        RestorePageState(source.Pop());
        NotifyNavigationChanged();
    }

    private void RestorePageState(PageState state)
    {
        isRestoringNavigation = true;
        var framework = state.Framework;
        if (framework is not null)
        {
            framework = framework with
            {
                IsFavorite = favoriteFrameworkIds.Contains(framework.Framework.Id)
            };
        }

        SelectedFramework = framework;
        CurrentPage = state.Page;
        committedPageState = new PageState(state.Page, framework);
        isRestoringNavigation = false;
    }

    private void NotifyNavigationChanged()
    {
        OnPropertyChanged(nameof(CanNavigateBack));
        OnPropertyChanged(nameof(CanNavigateForward));
        NavigateBackCommand.NotifyCanExecuteChanged();
        NavigateForwardCommand.NotifyCanExecuteChanged();
    }

    private async Task SavePreferencesAsync()
    {
        if (preferencesStore is null)
        {
            return;
        }

        try
        {
            var preferences = new LocalPreferences(
                SelectedTheme,
                favoriteFrameworkIds.Order(StringComparer.Ordinal).ToArray(),
                legacyProjects);
            await preferencesStore.SaveAsync(preferences);
            PreferencesError = null;
        }
        catch (Exception exception) when (
            exception is IOException
                or UnauthorizedAccessException
                or JsonException
                or ArgumentException)
        {
            PreferencesError = $"Impossible d’enregistrer les préférences locales : {exception.Message}";
            StatusText = "Préférences non sauvegardées.";
        }
    }

    private async Task RecordRecentProjectAsync(RecentProject project)
    {
        if (projectHistoryStore is null)
        {
            return;
        }

        try
        {
            ReplaceRecentProjects(await projectHistoryStore.RecordAsync(project));
            ProjectHistoryError = null;
        }
        catch (ProjectHistoryException exception)
        {
            ProjectHistoryError = $"Le projet a été créé, mais impossible d’enregistrer l’historique local : {exception.Message}";
            StatusText = "Projet créé ; historique non sauvegardé.";
        }
    }

    private void ReplaceRecentProjects(IReadOnlyList<RecentProject> projects)
    {
        RecentProjects.Clear();
        foreach (var project in projects)
        {
            RecentProjects.Add(project);
        }

        ProjectTemplateFilters.Clear();
        ProjectTemplateFilters.Add(AllProjectTemplates);
        foreach (var templateId in projects.Select(project => project.TemplateId).Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal))
        {
            ProjectTemplateFilters.Add(templateId);
        }

        if (!ProjectTemplateFilters.Contains(SelectedProjectTemplateFilter))
        {
            SelectedProjectTemplateFilter = AllProjectTemplates;
        }

        RefreshFilteredProjects();
        OnPropertyChanged(nameof(HasRecentProjects));
    }

    private void RefreshFilteredProjects()
    {
        var selectedPath = SelectedProject?.ProjectPath;
        var query = ProjectSearchQuery.Trim();
        FilteredProjects.Clear();
        foreach (var project in RecentProjects.Where(project =>
            (SelectedProjectTemplateFilter == AllProjectTemplates || project.TemplateId == SelectedProjectTemplateFilter)
            && (project.ProjectName.Contains(query, StringComparison.CurrentCultureIgnoreCase)
                || project.ProjectPath.Contains(query, StringComparison.CurrentCultureIgnoreCase)
                || project.TemplateId.Contains(query, StringComparison.CurrentCultureIgnoreCase))))
        {
            FilteredProjects.Add(project);
        }

        SelectedProject = FilteredProjects.FirstOrDefault(project => project.ProjectPath == selectedPath)
            ?? FilteredProjects.FirstOrDefault();
        OnPropertyChanged(nameof(HasNoProjectResults));
        OnPropertyChanged(nameof(ProjectHistorySummary));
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
            "Commandes prévues :"
        };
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

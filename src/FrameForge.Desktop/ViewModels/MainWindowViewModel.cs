using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Windows.Input;
using Avalonia.Media;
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

    public bool HasUseCases => Framework.UseCases.Count > 0;

    public bool HasStrengths => Framework.Strengths.Count > 0;

    public bool HasLimitations => Framework.Limitations.Count > 0;

    public string IconKey => Framework.Id;

    public string VisualMark => FrameworkVisualIdentity.Mark(Framework.Name);

    public Color AccentColor => FrameworkVisualIdentity.Accent(Framework.Id);

    public IBrush AccentBrush => new SolidColorBrush(AccentColor);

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

internal static class FrameworkVisualIdentity
{
    private static readonly Color[] Palette =
    [
        Color.FromRgb(103, 80, 164),
        Color.FromRgb(0, 108, 132),
        Color.FromRgb(140, 74, 96),
        Color.FromRgb(56, 106, 32),
        Color.FromRgb(79, 95, 144),
        Color.FromRgb(0, 107, 95),
        Color.FromRgb(124, 81, 24),
        Color.FromRgb(101, 82, 45),
        Color.FromRgb(93, 79, 130),
        Color.FromRgb(0, 99, 150),
        Color.FromRgb(132, 62, 70),
        Color.FromRgb(44, 104, 87)
    ];

    public static string Mark(string frameworkName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(frameworkName);
        return string.Concat(frameworkName
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Take(2)
            .Select(word => char.ToUpperInvariant(word[0])));
    }

    public static Color Accent(string frameworkId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(frameworkId);
        var hash = 2166136261u;
        foreach (var character in frameworkId)
        {
            hash = unchecked((hash ^ character) * 16777619u);
        }

        return Palette[hash % (uint)Palette.Length];
    }
}

public sealed record PaletteEntryViewModel(
    string Label,
    string Kind,
    string SearchText,
    ICommand Command,
    object? Parameter = null);

public sealed record ConfirmationRequest(string Title, string Message, string ConfirmLabel);

public sealed record ClipboardCopyResult(bool Succeeded, string? ErrorMessage = null)
{
    public static ClipboardCopyResult Success { get; } = new(true);

    public static ClipboardCopyResult Failure(string errorMessage)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(errorMessage);
        return new ClipboardCopyResult(false, errorMessage);
    }
}

public enum ToastSeverity
{
    Info,
    Success,
    Warning,
    Error
}

public partial class MainWindowViewModel : ObservableObject
{
    private const string HomePage = "Accueil";
    private const string ProjectsPage = "Projets";
    private const string DependenciesPage = "Dépendances";
    private const string ToolsPage = "Outils";
    private const string DiagnosticsPage = "Diagnostic";
    private const string DescriptionPage = "Décrire un projet";
    private const string CatalogPage = "Catalogue";
    private const string DetailPage = "Détail";
    private const string ComparePage = "Comparer";
    private const string NewProjectPage = "Nouveau projet";
    private const string TemplatesPage = "Modèles";
    private const string FrameworkDraftPage = "Nouveau framework";
    private const string DocumentationPage = "Documentation";
    private const string TerminalPage = "Terminal";
    private const string ActivityPage = "Activité";
    private const string SettingsPage = "Paramètres";

    private readonly FrameworkCatalog? catalog;
    private readonly LocalPreferencesStore? preferencesStore;
    private readonly LocalProjectTemplateStore? projectTemplateStore;
    private readonly Dictionary<string, RecipeDefinition> personalRecipes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Stack<PageState> backHistory = new();
    private readonly Stack<PageState> forwardHistory = new();
    private readonly HashSet<string> favoriteFrameworkIds = new(StringComparer.Ordinal);
    private readonly List<PaletteEntryViewModel> paletteEntries = [];
    private readonly SemaphoreSlim preferencesSaveGate = new(1, 1);
    private bool isRestoringNavigation;
    private bool isSidebarManuallyConfigured;
    private bool isApplyingPreferences;
    private bool isSelectingThemeFromCommand;
    private bool? savedSidebarCollapsed;
    private string? preferredEditorId;
    private string? preferredTerminalId;

    [ObservableProperty]
    private string textScale = "100 %";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EffectiveReduceMotion), nameof(IsExpressiveMotion))]
    private bool reduceMotion;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EffectiveReduceMotion), nameof(IsExpressiveMotion))]
    private bool systemReducesMotion;

    /// <summary>
    /// Vrai quand le réglage « Réduire les animations » est actif ou quand le système d'exploitation
    /// demande la même chose. Seul le réglage de l'utilisateur est enregistré.
    /// </summary>
    public bool EffectiveReduceMotion => ReduceMotion || SystemReducesMotion;

    private sealed record PageState(string Page, FrameworkCardViewModel? Framework);
    private PageState committedPageState = new(HomePage, null);

    [ObservableProperty]
    private string currentPage = HomePage;

    [ObservableProperty]
    private bool isPaletteOpen;

    [ObservableProperty]
    private string paletteQuery = string.Empty;

    [ObservableProperty]
    private PaletteEntryViewModel? selectedPaletteEntry;

    [ObservableProperty]
    private FrameworkCardViewModel? selectedFramework;

    [ObservableProperty]
    private bool isSidebarExpanded = true;

    [ObservableProperty]
    private string selectedTheme = "Sombre";

    [ObservableProperty]
    private string density = "Confortable";

    [ObservableProperty]
    private bool sidebarCollapsed;

    [ObservableProperty]
    private string startPage = "Accueil";

    [ObservableProperty]
    private bool notificationsEnabled = true;

    [ObservableProperty]
    private bool systemTrayEnabled;

    [ObservableProperty]
    private string statusText = "Prêt";

    [ObservableProperty]
    private string? toastMessage;

    [ObservableProperty]
    private ToastSeverity toastSeverity = ToastSeverity.Success;

    [ObservableProperty]
    private string? preferencesError;

    [ObservableProperty]
    private string? personalRecipeError;

    public MainWindowViewModel(
        FrameworkCatalog? catalog,
        string? catalogError,
        IProjectGenerationService projectGenerationService,
        LocalPreferencesStore? preferencesStore = null,
        LocalPreferences? preferences = null,
        string? preferencesError = null,
        IProjectHistoryStore? projectHistoryStore = null,
        LocalProjectTemplateStore? projectTemplateStore = null,
        LocalEnvironmentDoctor? localEnvironmentDoctor = null,
        LocalProjectEditorLauncher? projectEditorLauncher = null,
        LocalRuntimeManager? runtimeManager = null,
        LocalFrameworkRecipeStore? frameworkRecipeStore = null,
        IActivityStore? activityStore = null,
        ISessionStartup? sessionStartup = null,
        LocalProjectTerminalLauncher? projectTerminalLauncher = null,
        IContainerServiceLifecycle? containerServiceLifecycle = null,
        SetupWizardServices? setupWizardServices = null,
        AiService? aiService = null)
    {
        this.catalog = catalog;
        this.preferencesStore = preferencesStore;
        this.projectTemplateStore = projectTemplateStore;
        CatalogError = catalogError;
        PreferencesError = preferencesError;
        if (catalog is not null && frameworkRecipeStore is not null)
        {
            try
            {
                var recipes = frameworkRecipeStore.List();
                catalog.AddPersonalRecipes(recipes);
                foreach (var recipe in recipes)
                {
                    personalRecipes.Add(recipe.Id, recipe);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                or ArgumentException or JsonException)
            {
                PersonalRecipeError = $"Impossible de lire les recettes personnelles : {exception.Message}";
            }
        }
        if (projectTemplateStore is not null)
        {
            try
            {
                foreach (var preset in projectTemplateStore.List())
                {
                    SavedProjectTemplates.Add(preset);
                }
            }
            catch (Exception exception) when (
                exception is IOException
                    or UnauthorizedAccessException
                    or InvalidDataException
                    or System.Text.Json.JsonException)
            {
                SavedProjectTemplateError =
                    $"Impossible de lire les modèles enregistrés : {exception.Message}";
            }
        }
        SavedProjectTemplates.CollectionChanged += HandleSavedProjectTemplatesChanged;

        FilteredPaletteEntries = new ObservableCollection<PaletteEntryViewModel>();
        ThemeOptions = Array.AsReadOnly(new[] { "Sombre", "Clair", "Contraste élevé", "Système" });
        DensityOptions = SettingsScreenViewModel.DensityChoices;
        StartPageOptions = SettingsScreenViewModel.StartPageChoices;
        AvailableTemplates = Array.AsReadOnly(catalog?.Frameworks
            .Where(framework => framework.SupportLevel != FrameworkSupportLevel.Reference)
            .Select(FrameworkCardViewModel.From)
            .ToArray() ?? Array.Empty<FrameworkCardViewModel>());
        ProjectsScreen = new ProjectsScreenViewModel(
            this,
            projectHistoryStore,
            preferencesError is null ? preferences?.RecentProjects ?? [] : null,
            projectEditorLauncher,
            projectTerminalLauncher);
        DependenciesScreen = new DependenciesScreenViewModel(this);
        ServicesScreen = new ServicesScreenViewModel(this, containerServiceLifecycle);
        SetupWizard = new SetupWizardViewModel(this, setupWizardServices ?? SetupWizardServices.CreateDefault(localEnvironmentDoctor));
        HomeScreen = new HomeScreenViewModel(this, localEnvironmentDoctor);
        ToolsScreen = new ToolsScreenViewModel(this, localEnvironmentDoctor, runtimeManager);
        DiagnosticsScreen = new DiagnosticsScreenViewModel(this, localEnvironmentDoctor);
        DescriptionScreen = new DescriptionScreenViewModel(this, catalog);
        CatalogScreen = new CatalogScreenViewModel(this, catalog);
        FrameworkPreviewPanel = new FrameworkPreviewPanelViewModel(this);
        FrameworkDetailScreen = new FrameworkDetailScreenViewModel(this);
        CompareScreen = new CompareScreenViewModel(this, catalog);
        NewProjectScreen = new NewProjectScreenViewModel(this, projectGenerationService, AvailableTemplates);
        TemplatesScreen = new TemplatesScreenViewModel(this, projectTemplateStore);
        FrameworkDraftScreen = new FrameworkDraftScreenViewModel(this, frameworkRecipeStore);
        DocumentationScreen = new DocumentationScreenViewModel(this);
        TerminalScreen = new TerminalScreenViewModel(this, new FrameForgeReadOnlyTerminal(
            catalog, localEnvironmentDoctor ?? new LocalEnvironmentDoctor()));
        ActivityScreen = new ActivityScreenViewModel(this, activityStore);
        SettingsScreen = new SettingsScreenViewModel(this, sessionStartup, aiService: aiService);
        SettingsScreen.Ai.PropertyChanged += (_, _) => DescriptionScreen.NotifyAiAvailabilityChanged();
        if (preferences is not null)
        {
            isApplyingPreferences = true;
            if (ThemeOptions.Contains(preferences.Theme, StringComparer.Ordinal))
            {
                SelectedTheme = preferences.Theme;
            }
            else
            {
                PreferencesError ??= "Le thème enregistré n’est pas reconnu. Choisissez un thème valide pour le remplacer.";
            }

            if (DensityOptions.Contains(preferences.Density, StringComparer.Ordinal))
            {
                Density = preferences.Density;
            }
            else
            {
                PreferencesError ??= "La densité enregistrée n’est pas reconnue. Choisissez une densité valide pour la remplacer.";
            }

            if (StartPageOptions.Contains(preferences.StartPage, StringComparer.Ordinal))
            {
                StartPage = preferences.StartPage;
            }
            else
            {
                PreferencesError ??= "La page d’ouverture enregistrée n’est pas reconnue. Choisissez une page valide pour la remplacer.";
            }

            if (SettingsScreenViewModel.TextScaleChoices.Contains(preferences.TextScale, StringComparer.Ordinal))
            {
                TextScale = preferences.TextScale;
            }
            else
            {
                PreferencesError ??= "La taille de texte enregistrée n’est pas reconnue. Choisissez une taille valide pour la remplacer.";
            }

            ReduceMotion = preferences.ReduceMotion;
            NotificationsEnabled = preferences.NotificationsEnabled;
            SystemTrayEnabled = preferences.SystemTrayEnabled;
            preferredEditorId = preferences.EditorId;
            ProjectsScreen.SelectedEditor = ProjectsScreen.AvailableEditors.FirstOrDefault(editor => editor.Id == preferredEditorId);
            preferredTerminalId = preferences.TerminalId;
            ProjectsScreen.SelectedTerminal = ProjectsScreen.AvailableTerminals.FirstOrDefault(terminal => terminal.Id == preferredTerminalId);
            if (preferences.SidebarCollapsed.HasValue)
            {
                SidebarCollapsed = preferences.SidebarCollapsed.Value;
                savedSidebarCollapsed = preferences.SidebarCollapsed.Value;
                IsSidebarExpanded = !preferences.SidebarCollapsed.Value;
                isSidebarManuallyConfigured = true;
            }

            favoriteFrameworkIds.UnionWith(preferences.FavoriteFrameworkIds);
            ApplyHiddenLayoutItems(preferences.HiddenLayoutItems);
            ApplyPersonalization(preferences);
            isApplyingPreferences = false;
        }

        ProjectsScreen.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName != nameof(ProjectsScreenViewModel.SelectedEditor))
            {
                return;
            }
            if (ProjectsScreen.SelectedEditor is { } editor)
            {
                if (preferredEditorId != editor.Id)
                {
                    preferredEditorId = editor.Id;
                    _ = SavePreferencesAsync();
                }
            }
            else
            {
                ProjectsScreen.SelectedEditor = ProjectsScreen.AvailableEditors.FirstOrDefault(candidate => candidate.Id == preferredEditorId);
            }
        };
        ProjectsScreen.AvailableEditors.CollectionChanged += (_, _) =>
        {
            if (ProjectsScreen.SelectedEditor is null)
            {
                ProjectsScreen.SelectedEditor = ProjectsScreen.AvailableEditors.FirstOrDefault(candidate => candidate.Id == preferredEditorId);
            }
        };
        ProjectsScreen.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName != nameof(ProjectsScreenViewModel.SelectedTerminal))
            {
                return;
            }
            if (ProjectsScreen.SelectedTerminal is { } terminal)
            {
                if (preferredTerminalId != terminal.Id)
                {
                    preferredTerminalId = terminal.Id;
                    _ = SavePreferencesAsync();
                }
            }
            else
            {
                ProjectsScreen.SelectedTerminal = ProjectsScreen.AvailableTerminals
                    .FirstOrDefault(candidate => candidate.Id == preferredTerminalId);
            }
        };
        ProjectsScreen.AvailableTerminals.CollectionChanged += (_, _) =>
        {
            if (ProjectsScreen.SelectedTerminal is null)
            {
                ProjectsScreen.SelectedTerminal = ProjectsScreen.AvailableTerminals
                    .FirstOrDefault(candidate => candidate.Id == preferredTerminalId);
            }
        };

        if (StartPage != HomePage)
        {
            CurrentPage = StartPage;
            committedPageState = new PageState(StartPage, null);
        }

        CatalogScreen.RefreshFrameworks();
        StartTrackingBreadcrumbs();
    }

    public HomeScreenViewModel HomeScreen { get; }

    public ProjectsScreenViewModel ProjectsScreen { get; }

    public DependenciesScreenViewModel DependenciesScreen { get; }

    public ServicesScreenViewModel ServicesScreen { get; }

    public SetupWizardViewModel SetupWizard { get; }

    public ToolsScreenViewModel ToolsScreen { get; }

    public DiagnosticsScreenViewModel DiagnosticsScreen { get; }

    public TemplatesScreenViewModel TemplatesScreen { get; }

    public FrameworkDraftScreenViewModel FrameworkDraftScreen { get; }

    public DocumentationScreenViewModel DocumentationScreen { get; }

    public TerminalScreenViewModel TerminalScreen { get; }

    public ActivityScreenViewModel ActivityScreen { get; }

    public SettingsScreenViewModel SettingsScreen { get; }

    public DescriptionScreenViewModel DescriptionScreen { get; }

    public CatalogScreenViewModel CatalogScreen { get; }

    public FrameworkPreviewPanelViewModel FrameworkPreviewPanel { get; }

    public FrameworkDetailScreenViewModel FrameworkDetailScreen { get; }

    public CompareScreenViewModel CompareScreen { get; }

    public NewProjectScreenViewModel NewProjectScreen { get; }

    public ObservableCollection<PaletteEntryViewModel> FilteredPaletteEntries { get; }

    public bool HasNoPaletteResults => FilteredPaletteEntries.Count == 0;

    public IReadOnlyList<FrameworkCardViewModel> AvailableTemplates { get; private set; }

    public FrameworkCatalog? LoadedFrameworkCatalog => catalog;

    public ObservableCollection<ProjectTemplatePreset> SavedProjectTemplates { get; } = new();

    public string? SavedProjectTemplateError { get; }

    public IReadOnlyList<string> ThemeOptions { get; }

    public IReadOnlyList<string> DensityOptions { get; }

    public IReadOnlyList<string> StartPageOptions { get; }

    public string? CatalogError { get; }

    public event Func<ConfirmationRequest, Task<bool>>? ConfirmationRequested;

    public event EventHandler? ToastShown;

    public event Func<string, Task<ClipboardCopyResult>>? ClipboardCopyRequested;

    public event Func<Task<string?>>? OutputDirectorySelectionRequested;

    public event Func<Task<string?>>? ExistingProjectFolderSelectionRequested;

    public event Func<Task<string?>>? ConfigurationExportPathSelectionRequested;

    public bool HasCatalog => catalog is not null;

    public bool HasSavedProjectTemplates => SavedProjectTemplates.Count > 0;

    public bool HasTemplateStore => projectTemplateStore is not null;

    public bool HasSavedProjectTemplateError => !string.IsNullOrWhiteSpace(SavedProjectTemplateError);

    public bool HasCatalogError => !string.IsNullOrWhiteSpace(CatalogError);

    public bool HasPreferencesError => !string.IsNullOrWhiteSpace(PreferencesError);

    public bool CanExportConfiguration => preferencesStore is not null;

    public bool HasCatalogCount => catalog is not null;

    public bool HasProjectTemplates => AvailableTemplates.Count > 0;

    public string PlatformLabel => OperatingSystem.IsWindows()
        ? "Windows"
        : OperatingSystem.IsMacOS()
            ? "macOS"
            : OperatingSystem.IsLinux()
                ? "Linux"
                : "Plateforme inconnue";

    public IReadOnlyList<string> ActiveServices
    {
        get
        {
            var services = new List<string>();
            if (HasCatalog)
            {
                services.Add("Catalogue local");
            }

            if (HasProjectTemplates)
            {
                services.Add("Génération locale");
            }

            if (ProjectsScreen.HasHistoryStore)
            {
                services.Add("Historique local");
            }

            return Array.AsReadOnly(services.ToArray());
        }
    }

    public int ActiveServiceCount => ActiveServices.Count;

    public string ActiveServicesSummary => ActiveServices.Count == 0
        ? "Aucun service local"
        : string.Join(" · ", ActiveServices);

    public string StatusSummary => $"Mode local · {PlatformLabel} · {ActiveServicesSummary}";

    public bool IsHomePage => CurrentPage == HomePage;

    public bool IsProjectsPage => CurrentPage == ProjectsPage;

    public bool IsDependenciesPage => CurrentPage == DependenciesPage;

    public bool IsServicesPage => CurrentPage == ServicesScreenViewModel.PageName;

    public bool IsSetupPage => CurrentPage == SetupWizardViewModel.PageName;

    public bool IsToolsPage => CurrentPage == ToolsPage;

    /// <summary>Préparer mon poste, Outils et Diagnostic forment une seule section à onglets.</summary>
    public bool IsSetupSection => IsSetupPage || IsToolsPage || IsDiagnosticsPage;

    public bool ShowSetupTabs => IsSetupSection || IsDependenciesPage;

    public bool IsDiagnosticsPage => CurrentPage == DiagnosticsPage;

    public bool IsTemplatesPage => CurrentPage == TemplatesPage;

    public bool IsFrameworkDraftPage => CurrentPage == FrameworkDraftPage;

    public bool IsDocumentationPage => CurrentPage == DocumentationPage;

    public bool IsTerminalPage => CurrentPage == TerminalPage;

    public bool IsActivityPage => CurrentPage == ActivityPage;

    public bool IsSettingsPage => CurrentPage == SettingsPage;

    public bool IsCompactDensity => Density == "Compacte";

    public bool CanStartProjectFromHeader => (IsHomePage || IsProjectsPage) && HasProjectTemplates;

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

    public double SidebarWidth => IsSidebarExpanded ? 232 : 56;

    public void ApplyResponsiveSidebarState(bool isExpanded)
    {
        if (!isSidebarManuallyConfigured)
        {
            IsSidebarExpanded = isExpanded;
            isApplyingPreferences = true;
            SidebarCollapsed = !isExpanded;
            isApplyingPreferences = false;
        }
    }

    public string FrameworkCount => catalog?.Frameworks.Count.ToString(CultureInfo.InvariantCulture) ?? "—";

    public string CurrentPageTitle => IsSetupSection ? SetupWizardViewModel.PageName : CurrentPage;

    public int GenerationTemplateCount => AvailableTemplates.Count;

    /// <summary>Nombre d'entrées visibles de la barre latérale (11 au plus, sous trois groupes et le pied).</summary>
    public int NavigationEntryCount => 1 + (HasCatalog ? 1 : 0) + 1 + (HasProjectTemplates ? 1 : 0) + 3 + 3 + 1
        - SidebarLayoutOptions.Count(option => !option.IsShown);

    /// <summary>Raccourcis d'en-tête vers les pages qui n'ont plus d'entrée dans la barre latérale.</summary>
    public bool ShowTemplatesShortcut => IsProjectsPage && HasTemplateStore;

    public bool ShowDescriptionShortcut => IsNewProjectPage && HasCatalog;

    /// <summary>Groupe de navigation de la page courante (Travailler, Mon poste, Avancé).</summary>
    public string CurrentPageSection => CurrentPage switch
    {
        HomePage or DescriptionPage or NewProjectPage or FrameworkDraftPage => "Travailler",
        CatalogPage or DetailPage or ComparePage or ProjectsPage or TemplatesPage => "Travailler",
        SetupWizardViewModel.PageName or ToolsPage or DiagnosticsPage or DependenciesPage or ServicesScreenViewModel.PageName => "Mon poste",
        DocumentationPage or TerminalPage or ActivityPage => "Avancé",
        SettingsPage => "Paramètres",
        _ => "FrameForge"
    };

    internal FrameworkCardViewModel CreateFrameworkCard(FrameworkDefinition framework)
    {
        var card = FrameworkCardViewModel.From(framework);
        return card with { IsFavorite = IsFrameworkFavorite(framework.Id) };
    }

    internal bool IsFrameworkFavorite(string frameworkId) => favoriteFrameworkIds.Contains(frameworkId);

    internal RecipeDefinition ResolveRecipe(string id) =>
        personalRecipes.GetValueOrDefault(id) ?? RecipeCatalog.LoadEmbedded().FindById(id)
        ?? throw new NotSupportedException($"La recette « {id} » est introuvable.");

    internal ProjectGenerationPlan CreateProjectPlan(
        string id, string projectName, string outputDirectory,
        IEnumerable<string>? requestedModuleIds = null,
        IReadOnlyDictionary<string, string>? variableValues = null,
        ProjectGenerationOptions? options = null) =>
        ProjectGenerationPlanner.CreatePlan(ResolveRecipe(id), projectName, outputDirectory,
            requestedModuleIds: requestedModuleIds, variableValues: variableValues, options: options);

    internal void AddSavedPersonalRecipe(RecipeDefinition recipe)
    {
        if (catalog is null)
        {
            return;
        }

        catalog.AddPersonalRecipes([recipe]);
        personalRecipes.Add(recipe.Id, recipe);
        AvailableTemplates = Array.AsReadOnly(catalog.Frameworks
            .Where(framework => framework.SupportLevel != FrameworkSupportLevel.Reference)
            .Select(CreateFrameworkCard).ToArray());
        CatalogScreen.RefreshCatalogOptions();
        CatalogScreen.RefreshFrameworks();
        NewProjectScreen.ReplaceTemplates(AvailableTemplates);
        OnPropertyChanged(nameof(AvailableTemplates));
        OnPropertyChanged(nameof(FrameworkCount));
        OnPropertyChanged(nameof(GenerationTemplateCount));
        OnPropertyChanged(nameof(HasProjectTemplates));
    }

    [RelayCommand]
    private void OpenPalette()
    {
        paletteEntries.Clear();
        paletteEntries.AddRange(
        [
            new("Ouvrir : Accueil", "Page", "home", NavigateHomeCommand),
            new("Ouvrir : Projets", "Page", "projects local history", NavigateToProjectsCommand),
            new("Ouvrir : Dépendances", "Page", "dependencies packages", NavigateToDependenciesCommand),
            new("Ouvrir : Services", "Page", "services conteneurs mailpit docker", NavigateToServicesCommand),
            new("Ouvrir : Outils", "Page", "tools versions runtimes", NavigateToToolsCommand),
            new("Ouvrir : Diagnostic", "Page", "diagnostics", NavigateToDiagnosticsCommand),
            new("Ouvrir : Documentation", "Page", "documentation docs aide hors ligne", NavigateToDocumentationCommand),
            new("Ouvrir : Terminal", "Page", "terminal commandes lecture seule", NavigateToTerminalCommand),
            new("Ouvrir : Préparer mon poste", "Page", "setup preparer poste installer outils assistant node yarn nvm", NavigateToSetupCommand),
            new("Ouvrir : Activité", "Page", "activity journal generations", NavigateToActivityCommand),
            new("Ouvrir : Paramètres", "Page", "settings configuration options", NavigateToSettingsCommand),
            new("Ouvrir : Nouveau framework", "Page", "create define custom framework identity", NavigateToFrameworkDraftCommand)
        ]);
        if (HasTemplateStore)
        {
            paletteEntries.Add(new("Ouvrir : Modèles", "Page", "templates saved presets", NavigateToTemplatesCommand));
        }

        if (HasCatalog)
        {
            paletteEntries.AddRange(
            [
                new("Ouvrir : Décrire un projet", "Page", "describe", NavigateToDescriptionCommand),
                new("Ouvrir : Catalogue", "Page", "catalog", NavigateToCatalogCommand),
                new("Ouvrir : Comparer", "Page", "compare", NavigateToCompareCommand)
            ]);
        }

        if (HasProjectTemplates)
        {
            paletteEntries.Add(new("Ouvrir : Nouveau projet", "Page", "new project", NavigateToNewProjectCommand));
        }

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
    private void OpenThemePalette()
    {
        OpenPalette();
        PaletteQuery = "Thème";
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
    private void NavigateToDependencies()
    {
        NavigateToPage(DependenciesPage);
    }

    [RelayCommand]
    private void NavigateToServices()
    {
        NavigateToPage(ServicesScreenViewModel.PageName);
    }

    [RelayCommand]
    private void NavigateToTools()
    {
        NavigateToPage(ToolsPage);
    }

    [RelayCommand]
    private void NavigateToDiagnostics()
    {
        NavigateToPage(DiagnosticsPage);
    }

    [RelayCommand]
    private void NavigateToTemplates()
    {
        if (HasTemplateStore)
        {
            NavigateToPage(TemplatesPage);
        }
    }

    [RelayCommand]
    private void NavigateToFrameworkDraft()
    {
        NavigateToPage(FrameworkDraftPage);
    }

    [RelayCommand]
    private void NavigateToDocumentation()
    {
        NavigateToPage(DocumentationPage);
    }

    [RelayCommand]
    private void NavigateToTerminal()
    {
        NavigateToPage(TerminalPage);
    }

    [RelayCommand]
    private void NavigateToSetup()
    {
        _ = SetupWizard.OpenAsync();
    }

    internal void OpenSetupWizardPage() => NavigateToPage(SetupWizardViewModel.PageName);

    internal void ReturnFromSetupWizard()
    {
        if (CanNavigateBack)
        {
            NavigateBack();
        }
        else
        {
            NavigateToPage(HomePage);
        }
    }

    [RelayCommand]
    private void NavigateToActivity()
    {
        NavigateToPage(ActivityPage);
    }

    [RelayCommand]
    private void NavigateToSettings()
    {
        NavigateToPage(SettingsPage);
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
    private void OpenProjectFolder(string? projectPath)
    {
        if (string.IsNullOrWhiteSpace(projectPath) || !Path.IsPathFullyQualified(projectPath))
        {
            StatusText = "Le chemin du projet est invalide.";
            ShowToast(StatusText, ToastSeverity.Error);
            return;
        }

        if (!Directory.Exists(projectPath))
        {
            StatusText = "Le dossier du projet n’existe plus.";
            ShowToast(StatusText, ToastSeverity.Error);
            return;
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = OperatingSystem.IsWindows()
                ? "explorer.exe"
                : OperatingSystem.IsMacOS()
                    ? "open"
                    : "xdg-open",
            UseShellExecute = false
        };
        startInfo.ArgumentList.Add(projectPath);

        try
        {
            using var process = Process.Start(startInfo);
            if (process is null)
            {
                StatusText = "Impossible d’ouvrir le dossier du projet.";
                ShowToast(StatusText, ToastSeverity.Error);
                return;
            }

            StatusText = "Dossier du projet ouvert.";
            ShowToast(StatusText);
        }
        catch (Exception exception) when (
            exception is System.ComponentModel.Win32Exception
                or IOException
                or UnauthorizedAccessException
                or InvalidOperationException)
        {
            StatusText = $"Impossible d’ouvrir le dossier du projet : {exception.Message}";
            ShowToast(StatusText, ToastSeverity.Error);
        }
    }

    [RelayCommand]
    private void ShowFrameworkPreview(FrameworkCardViewModel? framework)
    {
        FrameworkPreviewPanel.Show(framework);
    }

    [RelayCommand]
    private async Task CopyTextAsync(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            ShowToast("Il n’y a aucun contenu à copier.", ToastSeverity.Error);
            return;
        }

        var handler = ClipboardCopyRequested;
        if (handler is null)
        {
            ShowToast("Le presse-papiers n’est pas disponible.", ToastSeverity.Error);
            return;
        }

        var result = await handler(text);
        if (result.Succeeded)
        {
            ShowToast("Copié dans le presse-papiers.", ToastSeverity.Success);
        }
        else
        {
            ShowToast($"Impossible de copier dans le presse-papiers : {result.ErrorMessage ?? "erreur inconnue"}",
                ToastSeverity.Error);
        }
    }

    [RelayCommand]
    private void ToggleSidebar()
    {
        isSidebarManuallyConfigured = true;
        IsSidebarExpanded = !IsSidebarExpanded;
        SidebarCollapsed = !IsSidebarExpanded;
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
            isSelectingThemeFromCommand = true;
            try
            {
                SelectedTheme = theme;
            }
            finally
            {
                isSelectingThemeFromCommand = false;
            }

            await SavePreferencesAsync();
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

        NewProjectScreen.SelectedTemplate = template;
        NavigateToPage(NewProjectPage);
    }

    [RelayCommand]
    private void UseSavedProjectTemplate(ProjectTemplatePreset? preset)
    {
        if (preset is null || !SavedProjectTemplates.Contains(preset))
        {
            return;
        }

        var template = AvailableTemplates.FirstOrDefault(item =>
            string.Equals(item.Framework.Id, preset.RecipeId, StringComparison.Ordinal));
        if (template is null)
        {
            StatusText = "La recette de ce modèle n’est plus disponible.";
            ShowToast(StatusText, ToastSeverity.Error);
            return;
        }

        NewProjectScreen.ApplyPreset(preset, template);
        NavigateToPage(NewProjectPage);
        StatusText = $"Modèle enregistré « {preset.Name} » chargé.";
        ShowToast(StatusText);
    }

    internal void ReloadSavedProjectTemplates()
    {
        var store = projectTemplateStore
            ?? throw new InvalidOperationException("Le stockage local des modèles n’est pas disponible.");
        var presets = store.List();
        SavedProjectTemplates.Clear();
        foreach (var preset in presets)
        {
            SavedProjectTemplates.Add(preset);
        }
    }

    private void HandleSavedProjectTemplatesChanged(object? sender, NotifyCollectionChangedEventArgs eventArgs) =>
        OnPropertyChanged(nameof(HasSavedProjectTemplates));

    [RelayCommand]
    private void GenerateFromDescription(DescriptionRecommendationViewModel? recommendation)
    {
        if (recommendation is null
            || !recommendation.CanCreateProject
            || !DescriptionScreen.DescriptionRecommendations.Contains(recommendation))
        {
            return;
        }

        NewProjectScreen.ApplyDescription(
            recommendation.FrameworkCard,
            DescriptionScreen.RequestedModuleIds,
            DescriptionScreen.ProjectDescription);
        NavigateToPage(NewProjectPage);
        StatusText = "Assistant prérempli depuis la description analysée.";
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

        CatalogScreen.RefreshFrameworks();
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

    public IReadOnlyList<FrameworkCardViewModel> FavoriteFrameworks =>
        catalog?.Frameworks
            .Where(framework => favoriteFrameworkIds.Contains(framework.Id))
            .OrderBy(framework => framework.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(CreateFrameworkCard)
            .ToArray()
        ?? Array.Empty<FrameworkCardViewModel>();

    public bool HasToast => !string.IsNullOrWhiteSpace(ToastMessage);

    public bool IsSuccessToast => ToastSeverity == ToastSeverity.Success;

    public bool IsInfoToast => ToastSeverity == ToastSeverity.Info;

    public bool IsWarningToast => ToastSeverity == ToastSeverity.Warning;

    public bool IsErrorToast => ToastSeverity == ToastSeverity.Error;

    public void ShowToast(string message, ToastSeverity severity = ToastSeverity.Success)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        if (!NotificationsEnabled)
        {
            return;
        }

        ToastSeverity = severity;
        ToastMessage = message;
        ToastShown?.Invoke(this, EventArgs.Empty);
    }

    public void ClearToast()
    {
        ToastMessage = null;
    }

    internal Task<bool> RequestConfirmationAsync(ConfirmationRequest request)
    {
        var handler = ConfirmationRequested;
        if (handler is null)
        {
            StatusText = "Impossible d’afficher la confirmation ; aucune action n’a été effectuée.";
            return Task.FromResult(false);
        }

        return handler(request);
    }

    internal async Task<string?> RequestOutputDirectorySelectionAsync()
    {
        var handler = OutputDirectorySelectionRequested;
        if (handler is null)
        {
            throw new InvalidOperationException("Le sélecteur de dossier natif n’est pas disponible.");
        }

        return await handler();
    }

    internal async Task<bool> ExportConfigurationAsync()
    {
        if (preferencesStore is null)
        {
            throw new InvalidOperationException("L’export de configuration est indisponible tant que les préférences locales ne sont pas accessibles.");
        }

        var handler = ConfigurationExportPathSelectionRequested
            ?? throw new InvalidOperationException("Le sélecteur natif de fichiers n’est pas disponible.");
        var destinationPath = await handler();
        if (destinationPath is null)
        {
            return false;
        }

        await preferencesStore.ExportConfigurationAsync(destinationPath, CreateCurrentPreferences());
        return true;
    }

    internal async Task<string?> RequestExistingProjectFolderSelectionAsync()
    {
        var handler = ExistingProjectFolderSelectionRequested;
        if (handler is null)
        {
            throw new InvalidOperationException("Le sélecteur de dossier natif n’est pas disponible.");
        }

        return await handler();
    }

    internal void PrepareProjectFromHistory(RecentProject? project)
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

        NewProjectScreen.RestoreProjectSetup(project, outputDirectory, template);
        NavigateToPage(NewProjectPage);
        StatusText = "Configuration du projet restaurée. Vérifiez la destination avant toute génération.";
    }

    public bool IsPageStatusVisible =>
        !string.IsNullOrWhiteSpace(StatusText)
        && !string.Equals(StatusText, CurrentPageTitle, StringComparison.CurrentCultureIgnoreCase)
        && !string.Equals(StatusText, CurrentPage, StringComparison.CurrentCultureIgnoreCase);

    partial void OnStatusTextChanged(string value) => OnPropertyChanged(nameof(IsPageStatusVisible));

    partial void OnCurrentPageChanged(string value)
    {
        OnPropertyChanged(nameof(IsPageStatusVisible));
        OnPropertyChanged(nameof(IsHomePage));
        OnPropertyChanged(nameof(IsProjectsPage));
        OnPropertyChanged(nameof(IsDependenciesPage));
        OnPropertyChanged(nameof(IsServicesPage));
        OnPropertyChanged(nameof(IsSetupPage));
        OnPropertyChanged(nameof(IsSetupSection));
        OnPropertyChanged(nameof(ShowSetupTabs));
        OnPropertyChanged(nameof(IsToolsPage));
        OnPropertyChanged(nameof(IsDiagnosticsPage));
        OnPropertyChanged(nameof(IsTemplatesPage));
        OnPropertyChanged(nameof(IsFrameworkDraftPage));
        OnPropertyChanged(nameof(IsDocumentationPage));
        OnPropertyChanged(nameof(IsTerminalPage));
        OnPropertyChanged(nameof(IsActivityPage));
        OnPropertyChanged(nameof(IsSettingsPage));
        OnPropertyChanged(nameof(CanStartProjectFromHeader));
        OnPropertyChanged(nameof(IsDescriptionPage));
        OnPropertyChanged(nameof(IsCatalogPage));
        OnPropertyChanged(nameof(IsDetailPage));
        OnPropertyChanged(nameof(IsComparePage));
        OnPropertyChanged(nameof(IsNewProjectPage));
        OnPropertyChanged(nameof(IsCatalogNavigationActive));
        OnPropertyChanged(nameof(CurrentPageTitle));
        OnPropertyChanged(nameof(CurrentPageSection));
        OnPropertyChanged(nameof(ShowTemplatesShortcut));
        OnPropertyChanged(nameof(ShowDescriptionShortcut));
        RefreshBreadcrumbs();
        StatusText = value;
    }

    partial void OnPaletteQueryChanged(string value)
    {
        RefreshPaletteEntries();
    }

    partial void OnSelectedThemeChanged(string value)
    {
        OnPropertyChanged(nameof(IsDarkThemeSelected));
        OnPropertyChanged(nameof(IsLightThemeSelected));
        OnPropertyChanged(nameof(IsHighContrastThemeSelected));
        OnPropertyChanged(nameof(IsSystemThemeSelected));
        if (!isApplyingPreferences && !isSelectingThemeFromCommand)
        {
            _ = SavePreferencesAsync();
        }
    }

    public double TextScaleFactor => TextScale switch
    {
        "115 %" => 1.15,
        "130 %" => 1.3,
        "150 %" => 1.5,
        _ => 1.0
    };

    partial void OnTextScaleChanged(string value)
    {
        OnPropertyChanged(nameof(TextScaleFactor));
        if (!isApplyingPreferences)
        {
            _ = SavePreferencesAsync();
        }
    }

    partial void OnReduceMotionChanged(bool value)
    {
        if (!isApplyingPreferences)
        {
            _ = SavePreferencesAsync();
        }
    }

    partial void OnDensityChanged(string value)
    {
        OnPropertyChanged(nameof(IsCompactDensity));
        if (!isApplyingPreferences)
        {
            _ = SavePreferencesAsync();
        }
    }

    partial void OnSidebarCollapsedChanged(bool value)
    {
        if (isApplyingPreferences)
        {
            return;
        }

        isSidebarManuallyConfigured = true;
        savedSidebarCollapsed = value;
        IsSidebarExpanded = !value;
        _ = SavePreferencesAsync();
    }

    partial void OnStartPageChanged(string value)
    {
        if (!isApplyingPreferences)
        {
            _ = SavePreferencesAsync();
        }
    }

    partial void OnNotificationsEnabledChanged(bool value)
    {
        if (!value)
        {
            ClearToast();
        }

        if (!isApplyingPreferences)
        {
            _ = SavePreferencesAsync();
        }
    }

    partial void OnSystemTrayEnabledChanged(bool value)
    {
        if (!isApplyingPreferences)
        {
            _ = SavePreferencesAsync();
        }
    }

    partial void OnSelectedFrameworkChanged(FrameworkCardViewModel? value)
    {
        OnPropertyChanged(nameof(IsDetailPage));
        if (value is not null && !isRestoringNavigation)
        {
            NavigateToPage(DetailPage, value, committedPageState);
        }

        if (IsDetailPage)
        {
            RefreshBreadcrumbs();
        }
    }

    partial void OnPreferencesErrorChanged(string? value)
    {
        OnPropertyChanged(nameof(HasPreferencesError));
    }

    partial void OnToastMessageChanged(string? value)
    {
        OnPropertyChanged(nameof(HasToast));
    }

    partial void OnToastSeverityChanged(ToastSeverity value)
    {
        OnPropertyChanged(nameof(IsSuccessToast));
        OnPropertyChanged(nameof(IsInfoToast));
        OnPropertyChanged(nameof(IsWarningToast));
        OnPropertyChanged(nameof(IsErrorToast));
    }

    partial void OnIsSidebarExpandedChanged(bool value)
    {
        OnPropertyChanged(nameof(SidebarWidth));
    }

    private void NavigateToPage(
        string page,
        FrameworkCardViewModel? framework = null,
        PageState? previousState = null)
    {
        FrameworkPreviewPanel.Dismiss();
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

        FrameworkPreviewPanel.Dismiss();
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

        await preferencesSaveGate.WaitAsync();
        try
        {
            await preferencesStore.SaveAsync(CreateCurrentPreferences());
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
        finally
        {
            preferencesSaveGate.Release();
        }
    }

    private LocalPreferences CreateCurrentPreferences() => new(
        SelectedTheme,
        favoriteFrameworkIds.Order(StringComparer.Ordinal).ToArray(),
        ProjectsScreen.LegacyProjects,
        Density,
        savedSidebarCollapsed,
        StartPage,
        NotificationsEnabled,
        SystemTrayEnabled,
        preferredEditorId,
        preferredTerminalId,
        TextScale,
        ReduceMotion,
        hiddenLayoutItems.Order(StringComparer.Ordinal).ToArray(),
        AccentColor,
        CornerStyle,
        SidebarPosition,
        AnimationStyle);

}

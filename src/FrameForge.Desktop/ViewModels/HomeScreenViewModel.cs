using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FrameForge.Core;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.ViewModels;

public sealed partial class HomeScreenViewModel : ScreenViewModel
{
    private const string ToolCheckProjectName = "FrameForgeToolCheck";
    private const int HomeRecentProjectLimit = 5;

    [ObservableProperty]
    private bool isCheckingTools;

    [ObservableProperty]
    private bool hasToolReadinessReport;

    [ObservableProperty]
    private int readyToolCount;

    [ObservableProperty]
    private int totalToolCount;

    [ObservableProperty]
    private string toolReadinessMessage = "Vérification des outils à l’ouverture.";

    [ObservableProperty]
    private string? toolReadinessError;

    [ObservableProperty]
    private bool isCheckingLocalDiagnostic;

    [ObservableProperty]
    private string localDiagnosticMessage = "Diagnostic local non exécuté.";

    [ObservableProperty]
    private string? localDiagnosticError;

    private readonly LocalEnvironmentDoctor environmentDoctor;
    private int hiddenMissingProjectCount;
    private CancellationTokenSource? repositoryStatusCancellation;

    public HomeScreenViewModel(
        MainWindowViewModel shell,
        LocalEnvironmentDoctor? environmentDoctor = null)
        : base(shell)
    {
        this.environmentDoctor = environmentDoctor ?? new LocalEnvironmentDoctor();
        ProjectsScreen.RecentProjects.CollectionChanged += HandleRecentProjectsChanged;
        ProjectsScreen.PropertyChanged += HandleProjectsScreenPropertyChanged;
        Shell.DependenciesScreen.Dependencies.CollectionChanged += HandleDependenciesChanged;
        Shell.DependenciesScreen.PropertyChanged += HandleDependenciesPropertyChanged;
        Shell.ServicesScreen.PropertyChanged += HandleServicesPropertyChanged;
        Shell.SavedProjectTemplates.CollectionChanged += HandleSavedProjectTemplatesChanged;
    }

    public override bool IsActive => Shell.IsHomePage;

    public DescriptionScreenViewModel DescriptionScreen => Shell.DescriptionScreen;

    public ProjectsScreenViewModel ProjectsScreen => Shell.ProjectsScreen;

    public IReadOnlyList<FrameworkCardViewModel> AvailableTemplates => Shell.AvailableTemplates;

    public IReadOnlyList<ProjectTemplatePreset> SavedProjectTemplates => Shell.SavedProjectTemplates;

    public string? SavedProjectTemplateError => Shell.SavedProjectTemplateError;

    public bool HasSavedProjectTemplates => Shell.HasSavedProjectTemplates;

    public bool HasSavedProjectTemplateError => Shell.HasSavedProjectTemplateError;

    public bool HasNoSavedProjectTemplates =>
        Shell.HasTemplateStore && !HasSavedProjectTemplates && !HasSavedProjectTemplateError;

    public string FrameworkCount => Shell.FrameworkCount;

    public int FavoriteCount => Shell.FavoriteCount;

    public IReadOnlyList<FrameworkCardViewModel> FavoriteFrameworks => Shell.FavoriteFrameworks;

    public bool HasFavoriteFrameworks => FavoriteFrameworks.Count > 0;

    public int GenerationTemplateCount => Shell.GenerationTemplateCount;

    public ObservableCollection<RecentProjectCardViewModel> RecentProjectCards { get; } = new();

    public ObservableCollection<LocalEnvironmentCheck> LocalDiagnosticChecks { get; } = new();

    public int HiddenMissingProjectCount
    {
        get => hiddenMissingProjectCount;
        private set
        {
            if (SetProperty(ref hiddenMissingProjectCount, value))
            {
                OnPropertyChanged(nameof(HasHiddenMissingProjects));
                OnPropertyChanged(nameof(HiddenMissingProjectsMessage));
            }
        }
    }

    public bool HasHiddenMissingProjects => HiddenMissingProjectCount > 0;

    public string HiddenMissingProjectsMessage =>
        $"{HiddenMissingProjectCount} projet(s) au dossier manquant masqué(s). Gérez-les dans Projets.";

    public Task RecentProjectStatusRefresh { get; private set; } = Task.CompletedTask;

    public string ProjectCountValue => ProjectsScreen.IsProjectHistoryKnown
            ? ProjectsScreen.RecentProjects.Count.ToString(CultureInfo.CurrentCulture)
            : "—";

    public string ProjectCountDescription => ProjectsScreen.IsProjectHistoryKnown
            ? "Dans l’historique local"
            : ProjectsScreen.ProjectHistorySummary;

    public bool HasNoKnownRecentProjects => ProjectsScreen.IsProjectHistoryKnown && !ProjectsScreen.HasRecentProjects;

    public string OutdatedDependencyCount
    {
        get
        {
            var dependencies = Shell.DependenciesScreen.Dependencies;
            return Shell.DependenciesScreen.SelectedProject is not null && dependencies.Any(IsVerifiedDependency)
                ? dependencies.Count(dependency => IsVerifiedDependency(dependency)
                    && dependency.UpdateAssessment!.Check.Update.Status == DependencyUpdateStatus.UpdateAvailable)
                    .ToString(CultureInfo.CurrentCulture)
                : "—";
        }
    }

    public string DependencyDiagnosticMessage
    {
        get
        {
            var screen = Shell.DependenciesScreen;
            if (screen.SelectedProject is null)
            {
                return "Aucun projet sélectionné dans Dépendances ; registres non consultés.";
            }

            var total = screen.Dependencies.Count;
            var verified = screen.Dependencies.Count(IsVerifiedDependency);
            if (total == 0)
            {
                return $"Projet « {screen.SelectedProject.ProjectName} » : aucune dépendance vérifiée ; "
                    + "inventaire local potentiellement incomplet.";
            }

            return $"Projet « {screen.SelectedProject.ProjectName} » : {verified} / {total} vérifiée(s), "
                + $"{total - verified} inconnue(s). Inventaire local potentiellement incomplet.";
        }
    }

    public string ActiveContainerValue => !Shell.ServicesScreen.IsBusy
        && Shell.ServicesScreen.ActiveContainerCount is int count
            ? count.ToString(CultureInfo.CurrentCulture)
            : "—";

    public string ActiveContainerDescription => !Shell.ServicesScreen.IsBusy
        && Shell.ServicesScreen.ActiveContainerCount is not null
            ? "Conteneur Mailpit actif du profil local ; PostgreSQL et Redis non pilotés."
            : "État du profil local non vérifié ou indisponible.";

    public bool CanRefreshLocalDiagnostic => !IsCheckingLocalDiagnostic;

    public bool HasLocalDiagnosticChecks => LocalDiagnosticChecks.Count > 0;

    public bool HasLocalDiagnosticError => !string.IsNullOrWhiteSpace(LocalDiagnosticError);

    public bool HasCompletedLocalDiagnostic => HasLocalDiagnosticChecks && !HasLocalDiagnosticError;

    public bool HasChosenFavorite => FavoriteCount > 0;

    public bool HasProjectInHistory => ProjectsScreen.IsProjectHistoryKnown && ProjectsScreen.RecentProjects.Count > 0;

    public int CompletedGettingStartedCount =>
        (HasCompletedLocalDiagnostic ? 1 : 0)
        + (HasChosenFavorite ? 1 : 0)
        + (HasProjectInHistory ? 1 : 0);

    public string GettingStartedSummary => $"{CompletedGettingStartedCount} / 3 étapes terminées";

    public bool CanBrowseCatalog => Shell.HasCatalog;

    public bool CanStartProject => Shell.HasProjectTemplates;

    public int ActiveServiceCount => Shell.ActiveServiceCount;

    public string ActiveServicesSummary => Shell.ActiveServicesSummary;

    public string ToolsReadyValue => IsCheckingTools
        ? "…"
        : HasToolReadinessReport
            ? $"{ReadyToolCount} / {TotalToolCount}"
            : "—";

    public bool CanRefreshToolReadiness => AvailableTemplates.Count > 0 && !IsCheckingTools;

    public bool HasToolReadinessError => !string.IsNullOrWhiteSpace(ToolReadinessError);

    public bool HasCatalogError => Shell.HasCatalogError;

    public string? CatalogError => Shell.CatalogError;

    public ICommand UseFrameworkForProjectCommand => Shell.UseFrameworkForProjectCommand;

    public ICommand NavigateToDescriptionCommand => Shell.NavigateToDescriptionCommand;

    public ICommand NavigateToCatalogCommand => Shell.NavigateToCatalogCommand;

    public ICommand NavigateToNewProjectCommand => Shell.NavigateToNewProjectCommand;

    public ICommand NavigateToProjectsCommand => Shell.NavigateToProjectsCommand;

    public ICommand OpenProjectFolderCommand => Shell.OpenProjectFolderCommand;

    public ICommand UseSavedProjectTemplateCommand => Shell.UseSavedProjectTemplateCommand;

    public ICommand OpenFrameworkDetailsCommand => Shell.OpenFrameworkDetailsCommand;

    [RelayCommand(CanExecute = nameof(CanRefreshLocalDiagnostic))]
    private async Task RefreshLocalDiagnosticAsync(CancellationToken cancellationToken)
    {
        IsCheckingLocalDiagnostic = true;
        LocalDiagnosticError = null;
        LocalDiagnosticMessage = "Vérification des outils locaux.";
        try
        {
            var diagnostic = await environmentDoctor.CheckAsync(cancellationToken);
            LocalDiagnosticChecks.Clear();
            foreach (var check in diagnostic.Checks)
            {
                LocalDiagnosticChecks.Add(check);
            }

            var unavailableRequiredCount = diagnostic.Checks.Count(check =>
                check.Required && !check.Available);
            LocalDiagnosticMessage = unavailableRequiredCount == 0
                ? "Les prérequis locaux déclarés ont été vérifiés."
                : $"{unavailableRequiredCount} prérequis requis indisponible(s).";
            OnPropertyChanged(nameof(HasLocalDiagnosticChecks));
            OnPropertyChanged(nameof(HasCompletedLocalDiagnostic));
            OnPropertyChanged(nameof(CompletedGettingStartedCount));
            OnPropertyChanged(nameof(GettingStartedSummary));
        }
        catch (OperationCanceledException)
        {
            LocalDiagnosticMessage = "Le diagnostic local a été annulé.";
        }
        catch (Exception exception) when (
            exception is IOException
                or UnauthorizedAccessException
                or InvalidOperationException
                or System.ComponentModel.Win32Exception)
        {
            LocalDiagnosticError = exception.Message;
            LocalDiagnosticMessage = "Impossible d’effectuer le diagnostic local.";
        }
        finally
        {
            IsCheckingLocalDiagnostic = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanStartToolReadinessCheck))]
    private async Task RefreshToolReadinessAsync(CancellationToken cancellationToken)
    {
        IsCheckingTools = true;
        ToolReadinessError = null;
        ToolReadinessMessage = "Vérification des outils locaux.";
        try
        {
            var outputDirectory = Path.Combine(Path.GetTempPath(), "FrameForgeToolReadiness");
            var plans = AvailableTemplates.Select(template =>
                Shell.CreateProjectPlan(
                    template.Framework.Id,
                    ToolCheckProjectName,
                    outputDirectory)).ToArray();
            var plannedTools = plans.SelectMany(plan => plan.Tools).ToArray();
            var checks = await RecipeToolAvailabilityProbe.CheckAsync(plannedTools, cancellationToken);
            var checkedTools = plans
                .Select(plan => plan.WithToolChecks(checks))
                .SelectMany(plan => plan.Tools)
                .ToArray();

            ReadyToolCount = checkedTools.Count(tool => tool.Status == PlannedToolStatus.Available);
            TotalToolCount = checkedTools.Length;
            HasToolReadinessReport = true;
            ToolReadinessMessage = checkedTools.Length == 0
                ? "Aucun outil requis par les modèles."
                : ReadyToolCount == TotalToolCount
                    ? "Tous les prérequis des modèles sont disponibles."
                    : $"{TotalToolCount - ReadyToolCount} prérequis manquant(s), incompatible(s) ou non vérifié(s).";
        }
        catch (OperationCanceledException)
        {
            ToolReadinessMessage = "Vérification des outils annulée.";
        }
        catch (Exception exception) when (
            exception is ArgumentException
                or IOException
                or UnauthorizedAccessException
                or InvalidOperationException
                or NotSupportedException
                or System.Text.Json.JsonException)
        {
            HasToolReadinessReport = false;
            ToolReadinessError = exception.Message;
            ToolReadinessMessage = "Impossible de vérifier les outils locaux.";
        }
        finally
        {
            IsCheckingTools = false;
        }
    }

    private bool CanStartToolReadinessCheck() => CanRefreshToolReadiness;

    partial void OnIsCheckingToolsChanged(bool value)
    {
        OnPropertyChanged(nameof(CanRefreshToolReadiness));
        OnPropertyChanged(nameof(ToolsReadyValue));
        RefreshToolReadinessCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsCheckingLocalDiagnosticChanged(bool value)
    {
        OnPropertyChanged(nameof(CanRefreshLocalDiagnostic));
        RefreshLocalDiagnosticCommand.NotifyCanExecuteChanged();
    }

    partial void OnLocalDiagnosticErrorChanged(string? value)
    {
        OnPropertyChanged(nameof(HasLocalDiagnosticError));
    }

    partial void OnHasToolReadinessReportChanged(bool value)
    {
        OnPropertyChanged(nameof(ToolsReadyValue));
    }

    partial void OnReadyToolCountChanged(int value)
    {
        OnPropertyChanged(nameof(ToolsReadyValue));
    }

    partial void OnTotalToolCountChanged(int value)
    {
        OnPropertyChanged(nameof(ToolsReadyValue));
    }

    partial void OnToolReadinessErrorChanged(string? value)
    {
        OnPropertyChanged(nameof(HasToolReadinessError));
    }

    protected override void OnShellPropertyChanged(PropertyChangedEventArgs eventArgs)
    {
        if (eventArgs.PropertyName == nameof(MainWindowViewModel.FavoriteCount))
        {
            OnPropertyChanged(nameof(FavoriteCount));
            OnPropertyChanged(nameof(FavoriteFrameworks));
            OnPropertyChanged(nameof(HasFavoriteFrameworks));
            OnPropertyChanged(nameof(HasChosenFavorite));
            OnPropertyChanged(nameof(CompletedGettingStartedCount));
            OnPropertyChanged(nameof(GettingStartedSummary));
        }
        else if (eventArgs.PropertyName == nameof(MainWindowViewModel.ActiveServiceCount))
        {
            OnPropertyChanged(nameof(ActiveServiceCount));
            OnPropertyChanged(nameof(ActiveServicesSummary));
        }
    }

    private void HandleRecentProjectsChanged(object? sender, NotifyCollectionChangedEventArgs eventArgs)
    {
        OnPropertyChanged(nameof(ProjectCountValue));
        OnPropertyChanged(nameof(HasProjectInHistory));
        OnPropertyChanged(nameof(HasNoKnownRecentProjects));
        OnPropertyChanged(nameof(CompletedGettingStartedCount));
        OnPropertyChanged(nameof(GettingStartedSummary));
    }

    private void HandleSavedProjectTemplatesChanged(object? sender, NotifyCollectionChangedEventArgs eventArgs)
    {
        OnPropertyChanged(nameof(HasSavedProjectTemplates));
        OnPropertyChanged(nameof(HasNoSavedProjectTemplates));
    }

    private static bool IsVerifiedDependency(DependencyItem dependency) =>
        dependency.UpdateInput is { } input
        && dependency.UpdateAssessment is { } assessment
        && assessment.Package == input
        && assessment.Check.RegistryStatus == PackageRegistryStatus.Available
        && assessment.Check.Update.Status is DependencyUpdateStatus.UpToDate or DependencyUpdateStatus.UpdateAvailable;

    private void HandleDependenciesChanged(object? sender, NotifyCollectionChangedEventArgs eventArgs)
    {
        OnPropertyChanged(nameof(OutdatedDependencyCount));
        OnPropertyChanged(nameof(DependencyDiagnosticMessage));
    }

    private void HandleDependenciesPropertyChanged(object? sender, PropertyChangedEventArgs eventArgs)
    {
        if (eventArgs.PropertyName == nameof(DependenciesScreenViewModel.SelectedProject))
        {
            OnPropertyChanged(nameof(OutdatedDependencyCount));
            OnPropertyChanged(nameof(DependencyDiagnosticMessage));
        }
    }

    private void HandleServicesPropertyChanged(object? sender, PropertyChangedEventArgs eventArgs)
    {
        if (eventArgs.PropertyName is nameof(ServicesScreenViewModel.ActiveContainerCount)
            or nameof(ServicesScreenViewModel.IsBusy))
        {
            OnPropertyChanged(nameof(ActiveContainerValue));
            OnPropertyChanged(nameof(ActiveContainerDescription));
        }
    }

    private void HandleProjectsScreenPropertyChanged(object? sender, PropertyChangedEventArgs eventArgs)
    {
        if (eventArgs.PropertyName is nameof(ProjectsScreenViewModel.ProjectHistoryError)
            or nameof(ProjectsScreenViewModel.IsProjectHistoryKnown)
            or nameof(ProjectsScreenViewModel.ProjectHistorySummary))
        {
            OnPropertyChanged(nameof(ProjectCountValue));
            OnPropertyChanged(nameof(ProjectCountDescription));
            OnPropertyChanged(nameof(HasNoKnownRecentProjects));
            OnPropertyChanged(nameof(HasProjectInHistory));
            OnPropertyChanged(nameof(CompletedGettingStartedCount));
            OnPropertyChanged(nameof(GettingStartedSummary));
        }
        else if (eventArgs.PropertyName == nameof(ProjectsScreenViewModel.HasRecentProjects))
        {
            RefreshRecentProjectCards();
        }
    }

    private void RefreshRecentProjectCards()
    {
        repositoryStatusCancellation?.Cancel();
        var cancellation = new CancellationTokenSource();
        repositoryStatusCancellation = cancellation;
        var existing = ProjectsScreen.RecentProjects.Where(project => Directory.Exists(project.ProjectPath)).ToArray();
        HiddenMissingProjectCount = ProjectsScreen.RecentProjects.Count - existing.Length;
        var cards = existing.Take(HomeRecentProjectLimit).Select(project =>
        {
            var framework = Shell.AvailableTemplates.FirstOrDefault(template =>
                string.Equals(template.Framework.Id, project.TemplateId, StringComparison.Ordinal));
            return new RecentProjectCardViewModel(project, framework?.Framework);
        }).ToArray();

        RecentProjectCards.Clear();
        foreach (var card in cards)
        {
            RecentProjectCards.Add(card);
        }

        RecentProjectStatusRefresh = RefreshRepositoryStatusesAsync(cards, cancellation);
    }

    private async Task RefreshRepositoryStatusesAsync(
        IReadOnlyList<RecentProjectCardViewModel> cards,
        CancellationTokenSource cancellation)
    {
        try
        {
            await Task.WhenAll(cards.Select(card =>
                card.RefreshRepositoryStatusAsync(cancellation.Token)));
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        finally
        {
            if (ReferenceEquals(repositoryStatusCancellation, cancellation))
            {
                repositoryStatusCancellation = null;
            }

            cancellation.Dispose();
        }
    }
}

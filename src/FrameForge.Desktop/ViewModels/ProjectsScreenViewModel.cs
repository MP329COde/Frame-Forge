using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.ViewModels;

public sealed partial class ProjectsScreenViewModel : ScreenViewModel
{
    private const string AllProjectTemplates = "Tous les modèles";

    private readonly IProjectHistoryStore? projectHistoryStore;
    private IReadOnlyList<RecentProject>? legacyProjects;

    [ObservableProperty]
    private string projectSearchQuery = string.Empty;

    [ObservableProperty]
    private string selectedProjectTemplateFilter = AllProjectTemplates;

    [ObservableProperty]
    private RecentProject? selectedProject;

    [ObservableProperty]
    private string? projectHistoryError;

    public ProjectsScreenViewModel(
        MainWindowViewModel shell,
        IProjectHistoryStore? projectHistoryStore,
        IReadOnlyList<RecentProject>? legacyProjects)
        : base(shell)
    {
        this.projectHistoryStore = projectHistoryStore;
        this.legacyProjects = legacyProjects;
    }

    public override bool IsActive => Shell.IsProjectsPage;

    public ObservableCollection<RecentProject> RecentProjects { get; } = new();

    public ObservableCollection<RecentProject> FilteredProjects { get; } = new();

    public ObservableCollection<string> ProjectTemplateFilters { get; } = new([AllProjectTemplates]);

    public bool HasSelectedProject => SelectedProject is not null;

    public bool HasNoProjectResults => FilteredProjects.Count == 0 && !HasProjectHistoryError;

    public bool HasProjectHistoryError => !string.IsNullOrWhiteSpace(ProjectHistoryError);

    public bool HasHistoryStore => projectHistoryStore is not null;

    public string ProjectHistorySummary => $"{FilteredProjects.Count} / {RecentProjects.Count} projet(s) dans l’historique local";

    public string SelectedProjectGeneratedAt =>
        SelectedProject?.GeneratedAt.ToLocalTime().ToString("g", CultureInfo.CurrentCulture) ?? string.Empty;

    public bool CanReuseSelectedProject => SelectedProject is not null
        && Shell.AvailableTemplates.Any(template => template.Framework.Id == SelectedProject.TemplateId)
        && !string.IsNullOrWhiteSpace(Path.GetDirectoryName(SelectedProject.ProjectPath));

    public bool CanRemoveSelectedProject => SelectedProject is not null
        && !HasProjectHistoryError
        && projectHistoryStore is not null;

    public bool HasRecentProjects => RecentProjects.Count > 0;

    internal IReadOnlyList<RecentProject>? LegacyProjects => legacyProjects;

    [RelayCommand]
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

    [RelayCommand]
    private Task RefreshProjectHistoryAsync() => LoadProjectHistoryAsync();

    [RelayCommand(CanExecute = nameof(CanReuseSelectedProject))]
    private void ReuseSelectedProject() => Shell.PrepareProjectFromHistory(SelectedProject);

    [RelayCommand(CanExecute = nameof(CanRemoveSelectedProject))]
    private async Task RemoveSelectedProjectAsync()
    {
        var project = SelectedProject;
        if (project is null || projectHistoryStore is null)
        {
            return;
        }

        var confirmed = await Shell.RequestConfirmationAsync(new ConfirmationRequest(
            "Retirer ce projet de l’historique ?",
            $"L’entrée « {project.ProjectName} » sera retirée de l’historique local. Les fichiers du projet ne seront pas supprimés.",
            "Retirer de l’historique"));
        if (!confirmed)
        {
            return;
        }

        try
        {
            ReplaceRecentProjects(await projectHistoryStore.RemoveAsync(project.ProjectPath));
            ProjectHistoryError = null;
            Shell.ShowToast("Projet retiré de l’historique ; les fichiers sont conservés.", ToastSeverity.Success);
        }
        catch (ProjectHistoryException exception)
        {
            ProjectHistoryError = $"Impossible de retirer le projet de l’historique local : {exception.Message}";
        }
    }

    [RelayCommand]
    private void UseRecentProjectSetup(RecentProject? project) => Shell.PrepareProjectFromHistory(project);

    internal async Task RecordRecentProjectAsync(RecentProject project)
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
            Shell.StatusText = "Projet créé ; historique non sauvegardé.";
        }
    }

    partial void OnProjectSearchQueryChanged(string value) => RefreshFilteredProjects();

    partial void OnSelectedProjectTemplateFilterChanged(string value) => RefreshFilteredProjects();

    partial void OnProjectHistoryErrorChanged(string? value)
    {
        OnPropertyChanged(nameof(HasProjectHistoryError));
        OnPropertyChanged(nameof(HasNoProjectResults));
        RemoveSelectedProjectCommand.NotifyCanExecuteChanged();
    }

    partial void OnSelectedProjectChanged(RecentProject? value)
    {
        OnPropertyChanged(nameof(HasSelectedProject));
        OnPropertyChanged(nameof(SelectedProjectGeneratedAt));
        OnPropertyChanged(nameof(CanReuseSelectedProject));
        ReuseSelectedProjectCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(CanRemoveSelectedProject));
        RemoveSelectedProjectCommand.NotifyCanExecuteChanged();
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
}

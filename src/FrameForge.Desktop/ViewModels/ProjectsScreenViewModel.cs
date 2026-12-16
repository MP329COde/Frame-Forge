using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FrameForge.Core;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.ViewModels;

public sealed partial class ProjectsScreenViewModel : ScreenViewModel
{
    private const string AllProjectTemplates = "Tous les modèles";
    public const string ExistingFolderUnknownTemplateId = "Projet existant (type non identifié)";
    private const long MaximumManifestSize = 65_536;

    private readonly IProjectHistoryStore? projectHistoryStore;
    private readonly LocalProjectEditorLauncher editorLauncher;
    private readonly LocalProjectTerminalLauncher terminalLauncher;
    private IReadOnlyList<RecentProject>? legacyProjects;
    private bool historyLoaded;

    [ObservableProperty]
    private bool isHistoryLoading;

    [ObservableProperty]
    private string projectSearchQuery = string.Empty;

    [ObservableProperty]
    private string selectedProjectTemplateFilter = AllProjectTemplates;

    [ObservableProperty]
    private RecentProject? selectedProject;

    [ObservableProperty]
    private string? projectHistoryError;

    [ObservableProperty]
    private ProjectEditor? selectedEditor;

    [ObservableProperty]
    private string editorStatus = string.Empty;

    [ObservableProperty]
    private ProjectTerminal? selectedTerminal;

    [ObservableProperty]
    private string terminalStatus = string.Empty;

    public ProjectsScreenViewModel(
        MainWindowViewModel shell,
        IProjectHistoryStore? projectHistoryStore,
        IReadOnlyList<RecentProject>? legacyProjects,
        LocalProjectEditorLauncher? editorLauncher = null,
        LocalProjectTerminalLauncher? terminalLauncher = null)
        : base(shell)
    {
        this.projectHistoryStore = projectHistoryStore;
        this.legacyProjects = legacyProjects;
        this.editorLauncher = editorLauncher ?? new LocalProjectEditorLauncher();
        this.terminalLauncher = terminalLauncher ?? new LocalProjectTerminalLauncher();
        RefreshEditors();
        RefreshTerminals();
    }

    public override bool IsActive => Shell.IsProjectsPage;

    public ObservableCollection<RecentProject> RecentProjects { get; } = new();

    public ObservableCollection<RecentProject> FilteredProjects { get; } = new();

    public ObservableCollection<string> ProjectTemplateFilters { get; } = new([AllProjectTemplates]);

    public ObservableCollection<ProjectEditor> AvailableEditors { get; } = new();

    public ObservableCollection<ProjectTerminal> AvailableTerminals { get; } = new();

    public ProjectScriptsViewModel Scripts { get; } = new();

    public ProjectEnvironmentViewModel Environment { get; } = new();

    public ProjectGitViewModel Git { get; } = new();

    public bool HasSelectedProject => SelectedProject is not null;

    public bool HasNoProjectResults => historyLoaded && !IsHistoryLoading
        && FilteredProjects.Count == 0 && !HasProjectHistoryError;

    public bool HasProjectHistoryError => !string.IsNullOrWhiteSpace(ProjectHistoryError);

    public bool HasHistoryStore => projectHistoryStore is not null;

    public bool IsProjectHistoryKnown => HasHistoryStore && historyLoaded
        && !IsHistoryLoading && !HasProjectHistoryError;

    public string ProjectHistorySummary => !HasHistoryStore
        ? "Historique local indisponible."
        : IsHistoryLoading
            ? "Lecture de l’historique local…"
            : HasProjectHistoryError
                ? "Historique local indisponible."
                : !historyLoaded
                    ? "Historique local non encore chargé."
                    : $"{FilteredProjects.Count} / {RecentProjects.Count} projet(s) dans l’historique local";

    public string SelectedProjectDateLabel => "Date d’activité";

    public string SelectedProjectUnavailableMessage => IsExistingFolder(SelectedProject)
        ? "Aucun modèle FrameForge disponible n’a pu être identifié dans ce dossier."
        : "Ce modèle n’est plus disponible dans le catalogue local.";

    public string SelectedProjectGeneratedAt =>
        SelectedProject?.GeneratedAt.ToLocalTime().ToString("g", CultureInfo.CurrentCulture) ?? string.Empty;

    public bool CanReuseSelectedProject => SelectedProject is not null
        && !IsExistingFolder(SelectedProject)
        && Shell.AvailableTemplates.Any(template => template.Framework.Id == SelectedProject.TemplateId)
        && !string.IsNullOrWhiteSpace(Path.GetDirectoryName(SelectedProject.ProjectPath));

    public bool CanAddExistingFolder => projectHistoryStore is not null && historyLoaded
        && !IsHistoryLoading && !HasProjectHistoryError;

    public bool CanRemoveSelectedProject => SelectedProject is not null
        && !IsHistoryLoading && !HasProjectHistoryError
        && projectHistoryStore is not null;

    public bool HasRecentProjects => RecentProjects.Count > 0;

    internal IReadOnlyList<RecentProject>? LegacyProjects => legacyProjects;

    [RelayCommand]
    public async Task LoadProjectHistoryAsync()
    {
        if (projectHistoryStore is null || IsHistoryLoading)
        {
            return;
        }

        IsHistoryLoading = true;
        try
        {
            ReplaceRecentProjects(await projectHistoryStore.LoadAsync(legacyProjects));
            legacyProjects = [];
            ProjectHistoryError = null;
            historyLoaded = true;
        }
        catch (ProjectHistoryException exception)
        {
            ProjectHistoryError = $"Impossible de lire ou migrer l’historique local : {exception.Message}";
        }
        finally
        {
            IsHistoryLoading = false;
        }
    }

    [RelayCommand]
    private Task RefreshProjectHistoryAsync() => LoadProjectHistoryAsync();

    [RelayCommand]
    private void RefreshEditors()
    {
        var selectedId = SelectedEditor?.Id;
        AvailableEditors.Clear();
        foreach (var editor in editorLauncher.GetAvailableEditors())
        {
            AvailableEditors.Add(editor);
        }

        SelectedEditor = AvailableEditors.FirstOrDefault(editor => editor.Id == selectedId);
        NotifyEditorStateChanged();
        EditorStatus = AvailableEditors.Count == 0
            ? "Aucun éditeur pris en charge n’a été trouvé. Installez Visual Studio Code ou VSCodium dans un emplacement reconnu, puis actualisez."
            : "Choisissez un éditeur pour ouvrir le projet.";
    }

    public bool CanOpenInEditor => SelectedEditor is not null && SelectedProject is not null;

    public string OpenInEditorHint => AvailableEditors.Count == 0
        ? "Indisponible : aucun éditeur pris en charge n’a été trouvé."
        : SelectedEditor is null
            ? "Choisissez d’abord un éditeur dans la liste."
            : "Ouvre le dossier du projet dans l’éditeur choisi.";

    public int MissingFolderProjectCount => RecentProjects.Count(project => !Directory.Exists(project.ProjectPath));

    public bool CanRemoveMissingFolderProjects => MissingFolderProjectCount > 0
        && !IsHistoryLoading && !HasProjectHistoryError && projectHistoryStore is not null;

    public string RemoveMissingFolderProjectsLabel =>
        $"Retirer les entrées au dossier manquant ({MissingFolderProjectCount})";

    [RelayCommand(CanExecute = nameof(CanRemoveMissingFolderProjects))]
    private async Task RemoveMissingFolderProjectsAsync()
    {
        if (projectHistoryStore is null)
        {
            return;
        }

        var missing = RecentProjects.Where(project => !Directory.Exists(project.ProjectPath)).ToArray();
        if (missing.Length == 0)
        {
            return;
        }

        var confirmed = await Shell.RequestConfirmationAsync(new ConfirmationRequest(
            "Retirer les entrées au dossier manquant ?",
            $"{missing.Length} entrée(s) dont le dossier n’existe plus seront retirées de l’historique local. "
            + "Aucun fichier n’est supprimé du disque.",
            "Retirer de l’historique"));
        if (!confirmed)
        {
            return;
        }

        try
        {
            IReadOnlyList<RecentProject>? remaining = null;
            foreach (var project in missing)
            {
                remaining = await projectHistoryStore.RemoveAsync(project.ProjectPath);
            }

            ReplaceRecentProjects(remaining ?? RecentProjects.ToArray());
            ProjectHistoryError = null;
            Shell.ShowToast($"{missing.Length} entrée(s) retirée(s) de l’historique ; aucun fichier supprimé.", ToastSeverity.Success);
        }
        catch (ProjectHistoryException exception)
        {
            ProjectHistoryError = $"Impossible de retirer les entrées de l’historique local : {exception.Message}";
        }
    }

    [RelayCommand(CanExecute = nameof(CanOpenInEditor))]
    private void OpenInEditor()
    {
        var result = editorLauncher.Open(SelectedEditor?.Id, SelectedProject?.ProjectPath);
        EditorStatus = result.Message;
        Shell.StatusText = result.Message;
        Shell.ShowToast(result.Message, result.Succeeded ? ToastSeverity.Success : ToastSeverity.Error);
    }

    [RelayCommand]
    private void RefreshTerminals()
    {
        var selectedId = SelectedTerminal?.Id;
        AvailableTerminals.Clear();
        foreach (var terminal in terminalLauncher.GetAvailableTerminals())
        {
            AvailableTerminals.Add(terminal);
        }

        SelectedTerminal = AvailableTerminals.FirstOrDefault(terminal => terminal.Id == selectedId);
        TerminalStatus = AvailableTerminals.Count == 0
            ? "Aucun terminal pris en charge n’a été trouvé dans les emplacements reconnus."
            : SelectedTerminal is null
                ? "Choisissez un terminal dans les paramètres pour ouvrir les dossiers de projets."
                : $"Terminal sélectionné : {SelectedTerminal.Name}.";
    }

    [RelayCommand]
    private void OpenInTerminal()
    {
        var result = terminalLauncher.Open(SelectedTerminal?.Id, SelectedProject?.ProjectPath);
        TerminalStatus = result.Message;
        Shell.StatusText = result.Message;
        Shell.ShowToast(result.Message, result.Succeeded ? ToastSeverity.Success : ToastSeverity.Error);
    }

    [RelayCommand]
    private void OpenDependencies()
    {
        if (SelectedProject is null)
        {
            return;
        }

        Shell.DependenciesScreen.SelectedProject = SelectedProject;
        Shell.NavigateToDependenciesCommand.Execute(null);
    }

    [RelayCommand(CanExecute = nameof(CanAddExistingFolder))]
    private async Task AddExistingFolderAsync()
    {
        if (projectHistoryStore is null)
        {
            return;
        }

        string? selectedPath;
        try
        {
            selectedPath = await Shell.RequestExistingProjectFolderSelectionAsync();
        }
        catch (Exception exception) when (IsFolderSelectionException(exception))
        {
            Shell.ShowToast($"Impossible de choisir un dossier local : {exception.Message}", ToastSeverity.Warning);
            return;
        }

        if (selectedPath is null)
        {
            return;
        }

        try
        {
            if (!Path.IsPathFullyQualified(selectedPath))
            {
                Shell.ShowToast("Le dossier choisi ne fournit pas un chemin absolu valide.", ToastSeverity.Warning);
                return;
            }

            var fullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(selectedPath));
            if (!Directory.Exists(fullPath))
            {
                Shell.ShowToast("Le dossier choisi n’existe plus ou n’est pas accessible.", ToastSeverity.Warning);
                return;
            }

            if ((File.GetAttributes(fullPath) & FileAttributes.ReparsePoint) != 0)
            {
                Shell.ShowToast("Les dossiers symboliques ne peuvent pas être ajoutés à la bibliothèque.", ToastSeverity.Warning);
                return;
            }

            var projectName = new DirectoryInfo(fullPath).Name;
            if (string.IsNullOrWhiteSpace(projectName))
            {
                projectName = Path.GetPathRoot(fullPath) ?? fullPath;
            }

            var project = new RecentProject(
                projectName,
                ReadExistingProjectTemplateId(fullPath),
                fullPath,
                DateTimeOffset.UtcNow);
            ReplaceRecentProjects(await projectHistoryStore.RecordAsync(project));
            ProjectHistoryError = null;
            Shell.ShowToast("Dossier ajouté à la bibliothèque des projets.", ToastSeverity.Success);
        }
        catch (Exception exception) when (
            exception is ProjectHistoryException
                or IOException
                or UnauthorizedAccessException
                or ArgumentException
                or NotSupportedException
                or InvalidOperationException
                or System.Security.SecurityException)
        {
            ProjectHistoryError = $"Impossible d’ajouter ce dossier à l’historique local : {exception.Message}";
        }
    }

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
        OnPropertyChanged(nameof(IsProjectHistoryKnown));
        OnPropertyChanged(nameof(HasNoProjectResults));
        OnPropertyChanged(nameof(ProjectHistorySummary));
        OnPropertyChanged(nameof(CanAddExistingFolder));
        AddExistingFolderCommand.NotifyCanExecuteChanged();
        RemoveSelectedProjectCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsHistoryLoadingChanged(bool value)
    {
        NotifyMissingFolderStateChanged();
        OnPropertyChanged(nameof(HasNoProjectResults));
        OnPropertyChanged(nameof(ProjectHistorySummary));
        OnPropertyChanged(nameof(IsProjectHistoryKnown));
        OnPropertyChanged(nameof(CanAddExistingFolder));
        OnPropertyChanged(nameof(CanRemoveSelectedProject));
        AddExistingFolderCommand.NotifyCanExecuteChanged();
        RemoveSelectedProjectCommand.NotifyCanExecuteChanged();
    }

    partial void OnSelectedProjectChanged(RecentProject? value)
    {
        Scripts.SelectProject(value);
        Environment.SelectProject(value);
        Git.SelectProject(value);
        OnPropertyChanged(nameof(HasSelectedProject));
        OnPropertyChanged(nameof(SelectedProjectGeneratedAt));
        OnPropertyChanged(nameof(SelectedProjectDateLabel));
        OnPropertyChanged(nameof(SelectedProjectUnavailableMessage));
        OnPropertyChanged(nameof(CanReuseSelectedProject));
        ReuseSelectedProjectCommand.NotifyCanExecuteChanged();
        NotifyEditorStateChanged();
        OnPropertyChanged(nameof(CanRemoveSelectedProject));
        RemoveSelectedProjectCommand.NotifyCanExecuteChanged();
    }

    partial void OnSelectedEditorChanged(ProjectEditor? value) => NotifyEditorStateChanged();

    private void NotifyEditorStateChanged()
    {
        OnPropertyChanged(nameof(CanOpenInEditor));
        OnPropertyChanged(nameof(OpenInEditorHint));
        OpenInEditorCommand.NotifyCanExecuteChanged();
    }

    private void NotifyMissingFolderStateChanged()
    {
        OnPropertyChanged(nameof(MissingFolderProjectCount));
        OnPropertyChanged(nameof(CanRemoveMissingFolderProjects));
        OnPropertyChanged(nameof(RemoveMissingFolderProjectsLabel));
        RemoveMissingFolderProjectsCommand.NotifyCanExecuteChanged();
    }

    partial void OnSelectedTerminalChanged(ProjectTerminal? value)
    {
        TerminalStatus = value is null
            ? "Aucun terminal sélectionné."
            : $"Terminal sélectionné : {value.Name}.";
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
        NotifyMissingFolderStateChanged();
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

    private string ReadExistingProjectTemplateId(string projectPath)
    {
        var manifestPath = Path.Combine(projectPath, "frameforge.json");
        try
        {
            if (!File.Exists(manifestPath)
                || (File.GetAttributes(manifestPath) & FileAttributes.ReparsePoint) != 0)
            {
                return ExistingFolderUnknownTemplateId;
            }

            using var stream = File.OpenRead(manifestPath);
            if (stream.Length is <= 0 or > MaximumManifestSize)
            {
                return ExistingFolderUnknownTemplateId;
            }

            var manifest = JsonSerializer.Deserialize<FrameForgeProjectManifest>(
                stream,
                new JsonSerializerOptions(JsonSerializerDefaults.Web)
                {
                    MaxDepth = 16,
                    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
                });
            if (manifest is null
                || manifest.SchemaVersion != 1
                || string.IsNullOrWhiteSpace(manifest.TemplateId)
                || string.IsNullOrWhiteSpace(manifest.RecipeVersion)
                || manifest.Modules is null
                || manifest.Variables is null
                || !Shell.AvailableTemplates.Any(template =>
                    string.Equals(template.Framework.Id, manifest.TemplateId, StringComparison.Ordinal)))
            {
                return ExistingFolderUnknownTemplateId;
            }

            return manifest.TemplateId;
        }
        catch (Exception exception) when (
            exception is IOException
                or UnauthorizedAccessException
                or ArgumentException
                or NotSupportedException
                or JsonException
                or InvalidOperationException
                or System.Security.SecurityException)
        {
            return ExistingFolderUnknownTemplateId;
        }
    }

    private static bool IsExistingFolder(RecentProject? project) =>
        string.Equals(project?.TemplateId, ExistingFolderUnknownTemplateId, StringComparison.Ordinal);

    private static bool IsFolderSelectionException(Exception exception) =>
        exception is IOException
            or UnauthorizedAccessException
            or ArgumentException
            or NotSupportedException
            or InvalidOperationException
            or System.Security.SecurityException;
}

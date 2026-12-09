using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.ViewModels;

public sealed record DiagnosticFindingItem(LocalDiagnosticFinding Finding)
{
    public string Status => Finding.Status == LocalDiagnosticFindingStatus.Issue ? "Problème" : "Non vérifié";
}

public sealed partial class DiagnosticsScreenViewModel : ScreenViewModel
{
    private readonly LocalEnvironmentDoctor doctor;
    private readonly LocalEnvironmentDiagnosticService diagnosticService;
    private int selectionRevision;

    [ObservableProperty]
    private RecentProject? selectedProject;

    [ObservableProperty]
    private bool isRefreshing;

    [ObservableProperty]
    private bool hasReport;

    [ObservableProperty]
    private string status = "Diagnostic non exécuté.";

    public DiagnosticsScreenViewModel(MainWindowViewModel shell, LocalEnvironmentDoctor? doctor = null)
        : base(shell)
    {
        this.doctor = doctor ?? new LocalEnvironmentDoctor();
        diagnosticService = new LocalEnvironmentDiagnosticService(this.doctor);
        shell.ProjectsScreen.PropertyChanged += HandleProjectsChanged;
    }

    public override bool IsActive => Shell.IsDiagnosticsPage;

    public ObservableCollection<RecentProject> Projects { get; } = new();

    public ObservableCollection<DiagnosticFindingItem> Findings { get; } = new();

    public ObservableCollection<LocalEnvironmentFix> Fixes { get; } = new();

    public ObservableCollection<string> ManualActions { get; } = new();

    public bool CanSelectProject => !IsRefreshing;

    public bool HasNoFindings => HasReport && Findings.Count == 0;

    public bool HasNoFixes => HasReport && Fixes.Count == 0;

    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private async Task RefreshAsync(CancellationToken cancellationToken)
    {
        var revision = selectionRevision;
        var projectPath = SelectedProject?.ProjectPath;
        ClearReport();
        IsRefreshing = true;
        Status = "Diagnostic local en cours…";
        try
        {
            var report = await diagnosticService.DiagnoseAsync(projectPath, cancellationToken);
            if (revision != selectionRevision)
            {
                Status = "La sélection a changé ; relancez le diagnostic.";
                return;
            }

            var plan = doctor.CreateFixPlan(report.Environment);
            foreach (var finding in report.Findings)
            {
                Findings.Add(new DiagnosticFindingItem(finding));
            }

            foreach (var fix in plan.Fixes)
            {
                Fixes.Add(fix);
            }

            foreach (var action in plan.ManualActions)
            {
                ManualActions.Add(action);
            }

            HasReport = true;
            Status = projectPath is null
                ? "Diagnostic de l’environnement terminé ; aucun projet analysé."
                : "Diagnostic de l’environnement et du projet sélectionné terminé.";
        }
        catch (OperationCanceledException)
        {
            Status = "Diagnostic annulé ; aucun résultat courant.";
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or InvalidOperationException
                or ArgumentException or System.ComponentModel.Win32Exception)
        {
            Status = $"Diagnostic impossible : {exception.Message}";
        }
        finally
        {
            IsRefreshing = false;
        }
    }

    [RelayCommand]
    private void ClearProject() => SelectedProject = null;

    private bool CanRefresh() => !IsRefreshing;

    partial void OnSelectedProjectChanged(RecentProject? value)
    {
        selectionRevision++;
        ClearReport();
        Status = "Sélection modifiée ; relancez le diagnostic.";
    }

    partial void OnIsRefreshingChanged(bool value)
    {
        OnPropertyChanged(nameof(CanSelectProject));
        RefreshCommand.NotifyCanExecuteChanged();
    }

    partial void OnHasReportChanged(bool value)
    {
        OnPropertyChanged(nameof(HasNoFindings));
        OnPropertyChanged(nameof(HasNoFixes));
    }

    private void ClearReport()
    {
        HasReport = false;
        Findings.Clear();
        Fixes.Clear();
        ManualActions.Clear();
    }

    private void HandleProjectsChanged(object? sender, PropertyChangedEventArgs eventArgs)
    {
        if (eventArgs.PropertyName != nameof(ProjectsScreenViewModel.HasRecentProjects))
        {
            return;
        }

        var selectedPath = SelectedProject?.ProjectPath;
        Projects.Clear();
        foreach (var project in Shell.ProjectsScreen.RecentProjects)
        {
            Projects.Add(project);
        }

        if (selectedPath is not null)
        {
            SelectedProject = Projects.FirstOrDefault(project => project.ProjectPath == selectedPath);
        }
    }
}

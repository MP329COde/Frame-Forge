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
    private LocalEnvironmentDiagnostic? currentDiagnostic;
    private int selectionRevision;

    [ObservableProperty]
    private RecentProject? selectedProject;

    [ObservableProperty]
    private bool isRefreshing;

    [ObservableProperty]
    private bool isApplyingFix;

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

    public ObservableCollection<LocalEnvironmentFixResult> FixResults { get; } = new();

    public ObservableCollection<string> ManualActions { get; } = new();

    public bool CanSelectProject => !IsRefreshing && !IsApplyingFix;

    public bool HasNoFindings => HasReport && Findings.Count == 0;

    public bool HasNoFixes => HasReport && Fixes.Count == 0;

    public bool HasFixes => Fixes.Count > 0;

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

            currentDiagnostic = report.Environment;
            var plan = doctor.CreateFixPlan(report.Environment);
            foreach (var finding in report.Findings)
            {
                Findings.Add(new DiagnosticFindingItem(finding));
            }

            foreach (var fix in plan.Fixes)
            {
                Fixes.Add(fix);
            }
            OnPropertyChanged(nameof(HasFixes));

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

    [RelayCommand(CanExecute = nameof(CanApplyFix))]
    private async Task ApplyFixAsync(LocalEnvironmentFix fix, CancellationToken cancellationToken)
    {
        await ApplyFixesAsync([fix], applyAll: false, cancellationToken);
    }

    [RelayCommand(CanExecute = nameof(CanApplyAllFixes))]
    private async Task ApplyAllFixesAsync(CancellationToken cancellationToken)
    {
        if (currentDiagnostic is null)
        {
            return;
        }

        var fixes = Fixes
            .Where(fix => !FixResults.Any(result => result.Succeeded && result.Name == fix.Name))
            .ToArray();
        await ApplyFixesAsync(fixes, applyAll: true, cancellationToken);
    }

    [RelayCommand]
    private void ClearProject() => SelectedProject = null;

    private bool CanRefresh() => !IsRefreshing && !IsApplyingFix;

    private bool CanApplyFix(LocalEnvironmentFix fix) =>
        !IsRefreshing
            && !IsApplyingFix
            && currentDiagnostic is not null
            && Fixes.Contains(fix)
            && !FixResults.Any(result => result.Succeeded && result.Name == fix.Name);

    private bool CanApplyAllFixes() =>
        !IsRefreshing
            && !IsApplyingFix
            && currentDiagnostic is not null
            && Fixes.Any(fix => !FixResults.Any(result => result.Succeeded && result.Name == fix.Name));

    private async Task ApplyFixesAsync(
        IReadOnlyList<LocalEnvironmentFix> fixes,
        bool applyAll,
        CancellationToken cancellationToken)
    {
        var diagnostic = currentDiagnostic;
        if (diagnostic is null || fixes.Count == 0)
        {
            return;
        }

        var revision = selectionRevision;
        IsApplyingFix = true;
        try
        {
            bool confirmed;
            try
            {
                var details = string.Join(
                    Environment.NewLine + Environment.NewLine,
                    fixes.Select(DescribeFix));
                confirmed = await Shell.RequestConfirmationAsync(new ConfirmationRequest(
                    applyAll ? "Confirmer toutes les corrections" : "Confirmer la correction",
                    $"{details}{Environment.NewLine}{Environment.NewLine}Cette action exécutera uniquement les vecteurs déclarés ci-dessus. Confirmez pour continuer.",
                    "Confirmer"));
            }
            catch (Exception exception) when (
                exception is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                Status = $"Confirmation impossible : {exception.Message}";
                return;
            }

            if (!confirmed)
            {
                Status = "Correction non confirmée ; aucune commande de correction n’a été lancée.";
                return;
            }

            if (revision != selectionRevision || !ReferenceEquals(diagnostic, currentDiagnostic))
            {
                Status = "La sélection a changé ; aucune correction n’a été lancée.";
                return;
            }

            foreach (var fix in fixes)
            {
                var result = await doctor.ApplyFixAsync(diagnostic, fix, cancellationToken);
                if (revision != selectionRevision || !ReferenceEquals(diagnostic, currentDiagnostic))
                {
                    Status = "La sélection a changé ; une correction peut avoir modifié l’environnement. Relancez le diagnostic.";
                    return;
                }

                FixResults.Add(result);
            }

            var failed = fixes
                .Where(fix => FixResults.LastOrDefault(result => result.Name == fix.Name) is { Succeeded: false })
                .ToArray();
            Status = failed.Length == 0
                ? "Corrections terminées ; relancez le diagnostic pour actualiser les constats."
                : $"Échec de correction : {string.Join(", ", failed.Select(fix => fix.Name))}. Consultez les résultats ci-dessous.";
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            Status = "Correction interrompue ; l’état local peut avoir changé. Relancez le diagnostic.";
        }
        catch (Exception exception) when (
            exception is ArgumentException or InvalidOperationException or IOException
                or UnauthorizedAccessException or System.ComponentModel.Win32Exception
                or System.Text.RegularExpressions.RegexMatchTimeoutException)
        {
            Status = $"Correction impossible : {exception.Message}";
        }
        finally
        {
            IsApplyingFix = false;
        }
    }

    private static string DescribeFix(LocalEnvironmentFix fix)
    {
        var arguments = fix.Arguments.Count == 0
            ? "Aucun"
            : string.Join(Environment.NewLine, fix.Arguments.Select(argument => $"- {argument}"));
        var network = fix.RequiresNetwork ? "Accès réseau requis." : "Aucun accès réseau déclaré.";
        return $"{fix.Name}{Environment.NewLine}Exécutable : {fix.Executable}{Environment.NewLine}Arguments :{Environment.NewLine}{arguments}{Environment.NewLine}{network}{Environment.NewLine}{fix.Details}";
    }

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
        NotifyFixCommands();
    }

    partial void OnIsApplyingFixChanged(bool value)
    {
        OnPropertyChanged(nameof(CanSelectProject));
        RefreshCommand.NotifyCanExecuteChanged();
        NotifyFixCommands();
    }

    partial void OnHasReportChanged(bool value)
    {
        OnPropertyChanged(nameof(HasNoFindings));
        OnPropertyChanged(nameof(HasNoFixes));
        NotifyFixCommands();
    }

    private void ClearReport()
    {
        HasReport = false;
        currentDiagnostic = null;
        Findings.Clear();
        Fixes.Clear();
        FixResults.Clear();
        ManualActions.Clear();
        OnPropertyChanged(nameof(HasFixes));
        NotifyFixCommands();
    }

    private void NotifyFixCommands()
    {
        ApplyFixCommand.NotifyCanExecuteChanged();
        ApplyAllFixesCommand.NotifyCanExecuteChanged();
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

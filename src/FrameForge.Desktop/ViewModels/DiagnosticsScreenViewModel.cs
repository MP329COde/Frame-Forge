using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FrameForge.Core;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.ViewModels;

public sealed record DiagnosticFindingItem(LocalDiagnosticFinding Finding)
{
    public string Status => Finding.Status == LocalDiagnosticFindingStatus.Issue ? "Problème" : "Non vérifié";
}

public sealed record OfficialToolVersionItem(OfficialToolVersion Version, OfficialVersionComparison Comparison, IReadOnlyList<string> LocalVersions)
{
    public string Name => Version.Tool switch
    {
        OfficialTool.DotnetSdk => ".NET SDK",
        OfficialTool.Node => "Node.js",
        _ => "npm"
    };

    public string Result => Version.Status switch
    {
        OfficialVersionStatus.Error => "Erreur de consultation ; version inconnue.",
        OfficialVersionStatus.Unknown => "Version publiée inconnue ou non interprétable.",
        _ => $"Version publiée : {Version.PublishedVersion}. Comparaison locale : {Comparison switch
        {
            OfficialVersionComparison.Older => "plus ancienne",
            OfficialVersionComparison.Equal => "identique",
            OfficialVersionComparison.Newer => "plus récente",
            _ => "inconnue"
        }}."
    };

    public string Local => LocalVersions.Count == 0
        ? "Versions locales : inconnues."
        : $"Versions locales détectées : {string.Join(", ", LocalVersions)}.";
}

public sealed partial class DiagnosticsScreenViewModel : ScreenViewModel
{
    private readonly LocalEnvironmentDoctor doctor;
    private readonly LocalEnvironmentDiagnosticService diagnosticService;
    private readonly OfficialToolVersionService versionService;
    private LocalEnvironmentDiagnostic? currentDiagnostic;
    private int selectionRevision;
    private bool versionComparisonReady;

    [ObservableProperty]
    private RecentProject? selectedProject;

    [ObservableProperty]
    private bool isRefreshing;

    [ObservableProperty]
    private bool isApplyingFix;

    [ObservableProperty]
    private bool hasReport;

    [ObservableProperty]
    private bool isCheckingVersions;

    [ObservableProperty]
    private string versionStatus = "Versions publiées non consultées.";

    [ObservableProperty]
    private string status = "Diagnostic non exécuté.";

    [ObservableProperty]
    private bool hasDiagnosticError;

    [ObservableProperty]
    private bool isVersionLookupOffline;

    [ObservableProperty]
    private bool hasVersionLookupError;

    public DiagnosticsScreenViewModel(MainWindowViewModel shell, LocalEnvironmentDoctor? doctor = null, OfficialToolVersionService? versionService = null)
        : base(shell)
    {
        this.doctor = doctor ?? new LocalEnvironmentDoctor();
        diagnosticService = new LocalEnvironmentDiagnosticService(this.doctor);
        this.versionService = versionService ?? new OfficialToolVersionService();
        shell.ProjectsScreen.PropertyChanged += HandleProjectsChanged;
        shell.DependenciesScreen.PropertyChanged += HandleDependenciesPropertyChanged;
        shell.DependenciesScreen.Dependencies.CollectionChanged += HandleDependenciesChanged;
    }

    public override bool IsActive => Shell.IsDiagnosticsPage;

    public ObservableCollection<RecentProject> Projects { get; } = new();

    public ObservableCollection<DiagnosticFindingItem> Findings { get; } = new();

    public ObservableCollection<LocalEnvironmentFix> Fixes { get; } = new();

    public ObservableCollection<LocalEnvironmentFixResult> FixResults { get; } = new();

    public ObservableCollection<string> ManualActions { get; } = new();

    public ObservableCollection<OfficialToolVersionItem> OfficialVersions { get; } = new();

    public bool IsLocalWorkInProgress => IsRefreshing || IsApplyingFix;

    public bool CanSelectProject => !IsRefreshing && !IsApplyingFix && !IsCheckingVersions;

    public bool HasNoFindings => HasReport && Findings.Count == 0;

    public bool HasNoFixes => HasReport && Fixes.Count == 0;

    public bool HasFixes => Fixes.Count > 0;

    public string DependencySummary
    {
        get
        {
            var dependencies = Shell.DependenciesScreen;
            if (SelectedProject is null)
            {
                return "Choisissez un projet pour consulter la synthèse des vérifications existantes.";
            }
            if (dependencies.SelectedProject is null
                || !string.Equals(SelectedProject.ProjectPath, dependencies.SelectedProject.ProjectPath, StringComparison.Ordinal))
            {
                return "Aucun résultat disponible pour ce projet dans Dépendances. Ouvrez cet écran pour le sélectionner.";
            }

            var items = dependencies.Dependencies;
            var total = items.Count;
            if (total == 0)
            {
                return "Aucune dépendance dans l’inventaire courant de Dépendances ; inventaire potentiellement incomplet.";
            }

            var versionsVerified = items.Count(IsVersionVerified);
            var advisoriesVerified = items.Count(IsAdvisoryVerified);
            var updates = items.Count(item => IsVersionVerified(item)
                && item.UpdateAssessment!.Check.Update.Status == DependencyUpdateStatus.UpdateAvailable);
            var withAdvisories = items.Count(item => IsAdvisoryVerified(item)
                && item.UpdateAssessment!.Check.Advisories.Count > 0);
            var updateSummary = versionsVerified == 0
                ? "Mises à jour inconnues."
                : $"{updates} paquet(s) avec mise à jour proposée parmi les versions vérifiées.";
            var advisorySummary = advisoriesVerified == 0
                ? "Avis inconnus."
                : $"{withAdvisories} paquet(s) avec avis OSV parmi les avis vérifiés.";
            return $"Dépendances inventoriées : {total}. Versions : {versionsVerified} vérifiée(s), {total - versionsVerified} inconnue(s). "
                + $"{updateSummary} Avis : {advisoriesVerified} vérifié(s), {total - advisoriesVerified} inconnus. "
                + $"{advisorySummary} Inventaire potentiellement incomplet ; compatibilité et absence de vulnérabilité non garanties.";
        }
    }

    private static bool IsMatchingAssessment(DependencyItem item) =>
        item.UpdateInput is { } input && item.UpdateAssessment is { } assessment && assessment.Package == input;

    private static bool IsVersionVerified(DependencyItem item) =>
        IsMatchingAssessment(item)
        && item.UpdateAssessment!.Check.RegistryStatus == PackageRegistryStatus.Available
        && item.UpdateAssessment.Check.Update.Status is DependencyUpdateStatus.UpToDate or DependencyUpdateStatus.UpdateAvailable;

    private static bool IsAdvisoryVerified(DependencyItem item) =>
        IsMatchingAssessment(item)
        && item.UpdateAssessment!.Check.AdvisoryStatus == PackageAdvisoryStatus.Verified;

    [RelayCommand(CanExecute = nameof(CanCheckVersions), IncludeCancelCommand = true)]
    private async Task CheckVersionsAsync(CancellationToken cancellationToken)
    {
        var revision = selectionRevision;
        var diagnostic = currentDiagnostic;
        IsCheckingVersions = true;
        IsVersionLookupOffline = false;
        HasVersionLookupError = false;
        try
        {
            var confirmed = await Shell.RequestConfirmationAsync(new ConfirmationRequest(
                "Consulter les versions officielles",
                "Cette action contacte les sources publiques officielles de .NET, Node.js et npm. Aucun chemin, contenu de projet ni version locale ne leur est envoyé. Aucune installation ne sera effectuée.",
                "Consulter"));
            if (!confirmed || cancellationToken.IsCancellationRequested)
            {
                IsVersionLookupOffline = true;
                VersionStatus = "Consultation non confirmée ou annulée.";
                return;
            }
            if (revision != selectionRevision || !ReferenceEquals(diagnostic, currentDiagnostic))
            {
                return;
            }

            OfficialVersions.Clear();
            VersionStatus = "Consultation des sources officielles en cours…";
            var results = await versionService.CheckAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (revision != selectionRevision || !ReferenceEquals(diagnostic, currentDiagnostic))
            {
                return;
            }
            foreach (var result in results)
            {
                var name = result.Tool switch
                {
                    OfficialTool.DotnetSdk => ".NET SDK 10",
                    OfficialTool.Node => "Node.js",
                    _ => "npm"
                };
                var versions = diagnostic?.Checks.FirstOrDefault(check => check.Name == name)?.DetectedVersions ?? [];
                OfficialVersions.Add(new(result, OfficialToolVersionPolicy.Compare(result, versions), versions));
            }
            VersionStatus = "Consultation terminée. Une comparaison numérique ne garantit ni compatibilité ni support.";
        }
        catch (OperationCanceledException)
        {
            OfficialVersions.Clear();
            VersionStatus = "Consultation annulée ; aucun résultat courant.";
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            HasVersionLookupError = true;
            VersionStatus = "Confirmation impossible ; aucune consultation effectuée.";
        }
        finally
        {
            IsCheckingVersions = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanOpenDependencies))]
    private void OpenDependencies()
    {
        if (SelectedProject is null)
        {
            return;
        }
        if (Shell.DependenciesScreen.SelectedProject?.ProjectPath != SelectedProject.ProjectPath)
        {
            Shell.DependenciesScreen.SelectedProject = SelectedProject;
        }
        Shell.NavigateToDependenciesCommand.Execute(null);
    }

    private bool CanOpenDependencies() => SelectedProject is not null;

    private bool CanCheckVersions() => HasReport && versionComparisonReady && !IsRefreshing && !IsApplyingFix && !IsCheckingVersions;

    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private async Task RefreshAsync(CancellationToken cancellationToken)
    {
        var revision = selectionRevision;
        var projectPath = SelectedProject?.ProjectPath;
        ClearReport();
        IsRefreshing = true;
        HasDiagnosticError = false;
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
            versionComparisonReady = true;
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
            HasDiagnosticError = true;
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

    private bool CanRefresh() => !IsRefreshing && !IsApplyingFix && !IsCheckingVersions;

    private bool CanApplyFix(LocalEnvironmentFix fix) =>
        !IsRefreshing
            && !IsApplyingFix
            && !IsCheckingVersions
            && currentDiagnostic is not null
            && Fixes.Contains(fix)
            && !FixResults.Any(result => result.Succeeded && result.Name == fix.Name);

    private bool CanApplyAllFixes() =>
        !IsRefreshing
            && !IsApplyingFix
            && !IsCheckingVersions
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

            OfficialVersions.Clear();
            VersionStatus = "L’environnement a pu changer ; relancez le diagnostic local avant de comparer.";
            versionComparisonReady = false;
            CheckVersionsCommand.NotifyCanExecuteChanged();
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
        CheckVersionsCommand.Cancel();
        ClearReport();
        OpenDependenciesCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(DependencySummary));
        Status = "Sélection modifiée ; relancez le diagnostic.";
    }

    partial void OnIsRefreshingChanged(bool value)
    {
        OnPropertyChanged(nameof(IsLocalWorkInProgress));
        OnPropertyChanged(nameof(CanSelectProject));
        RefreshCommand.NotifyCanExecuteChanged();
        CheckVersionsCommand.NotifyCanExecuteChanged();
        NotifyFixCommands();
    }

    partial void OnIsApplyingFixChanged(bool value)
    {
        OnPropertyChanged(nameof(IsLocalWorkInProgress));
        OnPropertyChanged(nameof(CanSelectProject));
        RefreshCommand.NotifyCanExecuteChanged();
        CheckVersionsCommand.NotifyCanExecuteChanged();
        NotifyFixCommands();
    }

    partial void OnIsCheckingVersionsChanged(bool value)
    {
        OnPropertyChanged(nameof(CanSelectProject));
        RefreshCommand.NotifyCanExecuteChanged();
        CheckVersionsCommand.NotifyCanExecuteChanged();
        NotifyFixCommands();
    }

    partial void OnHasReportChanged(bool value)
    {
        OnPropertyChanged(nameof(HasNoFindings));
        OnPropertyChanged(nameof(HasNoFixes));
        CheckVersionsCommand.NotifyCanExecuteChanged();
        NotifyFixCommands();
    }

    private void ClearReport()
    {
        HasReport = false;
        currentDiagnostic = null;
        versionComparisonReady = false;
        Findings.Clear();
        Fixes.Clear();
        FixResults.Clear();
        ManualActions.Clear();
        OfficialVersions.Clear();
        VersionStatus = "Versions publiées non consultées.";
        IsVersionLookupOffline = false;
        HasVersionLookupError = false;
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

    private void HandleDependenciesChanged(object? sender, NotifyCollectionChangedEventArgs eventArgs) =>
        OnPropertyChanged(nameof(DependencySummary));

    private void HandleDependenciesPropertyChanged(object? sender, PropertyChangedEventArgs eventArgs)
    {
        if (eventArgs.PropertyName == nameof(DependenciesScreenViewModel.SelectedProject))
        {
            OnPropertyChanged(nameof(DependencySummary));
        }
    }
}

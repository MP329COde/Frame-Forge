using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FrameForge.Core;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.ViewModels;

public sealed record DependencyItem(
    string Name,
    string Ecosystem,
    string Declaration,
    string Source,
    string Resolution,
    string Details,
    PackageUpdateInput? UpdateInput = null,
    DependencyUpdateAssessment? UpdateAssessment = null)
{
    public string AdvisoryStatusText => UpdateAssessment is not { } assessment
        ? "Avis non vérifiés : aucune consultation effectuée."
        : assessment.Check.AdvisoryStatus switch
        {
            PackageAdvisoryStatus.Verified when assessment.Check.Advisories.Count == 0 =>
                "Vérifié par OSV : aucun avis renvoyé pour la version résolue.",
            PackageAdvisoryStatus.Verified => "Avis publiés par OSV pour la version résolue.",
            PackageAdvisoryStatus.ConsentRequired => "Avis non vérifiés : consentement réseau absent.",
            _ => "Avis non vérifiés : source indisponible ou version résolue inconnue."
        };
}

public sealed partial class DependenciesScreenViewModel : ScreenViewModel
{
    public const string AllFilter = "Tous";
    public const string OutdatedFilter = "En retard";
    public const string AlertsFilter = "Alertes";

    [ObservableProperty]
    private RecentProject? selectedProject;

    [ObservableProperty]
    private string selectedFilter = AllFilter;

    [ObservableProperty]
    private DependencyItem? selectedDependency;

    [ObservableProperty]
    private string inventoryStatus = "Choisissez un projet de l’historique local ou ajoutez-en un dans Projets.";

    [ObservableProperty]
    private bool networkConsentGranted;

    [ObservableProperty]
    private DependencyUpdatePlan? currentPlan;

    [ObservableProperty]
    private string updateStatusMessage = "Aucune consultation réseau ni écriture n’a été effectuée.";

    private readonly DependencyUpdateService updateService;
    private CancellationTokenSource? activeCheck;
    private long inventoryGeneration;
    private long selectionGeneration;

    public DependenciesScreenViewModel(MainWindowViewModel shell, DependencyUpdateService? updateService = null) : base(shell)
    {
        this.updateService = updateService ?? new DependencyUpdateService(new PackageRegistryClient());
        shell.ProjectsScreen.PropertyChanged += HandleProjectsChanged;
    }

    public override bool IsActive => Shell.IsDependenciesPage;

    public ObservableCollection<RecentProject> Projects { get; } = new();

    public IReadOnlyList<string> Filters { get; } = [AllFilter, OutdatedFilter, AlertsFilter];

    public ObservableCollection<DependencyItem> Dependencies { get; } = new();

    public ObservableCollection<DependencyItem> VisibleDependencies { get; } = new();

    public ObservableCollection<string> Notices { get; } = new();

    public bool IsAllFilter => SelectedFilter == AllFilter;

    public bool IsUnverifiedFilter => !IsAllFilter;

    public string UnverifiedMessage => SelectedFilter == AlertsFilter
        ? "Les avis sont non vérifiés tant que les paquets ne sont pas consultés auprès d’OSV après consentement ; une source indisponible ne signifie pas absence d’alerte."
        : "Les versions restent non vérifiées tant que les paquets ne sont pas consultés auprès d’un registre officiel après consentement ; si le registre est indisponible, aucune majeure n’est proposée automatiquement.";

    public bool HasSelectedProject => SelectedProject is not null;

    public bool HasNoSelectedProject => SelectedProject is null;

    public bool ShowInventoryStatus => HasSelectedProject && !HasNoDependencies;

    public bool HasNoDependencies => HasSelectedProject && Dependencies.Count == 0;

    public bool IsNetworkOffline => HasSelectedDependency && !NetworkConsentGranted;

    public bool HasSelectedDependency => SelectedDependency is not null;

    public bool CanCheckSelectedDependency => SelectedDependency?.UpdateInput is not null;

    public bool CanCreateUpdatePlan =>
        SelectedDependency?.UpdateAssessment?.Check.Update is { Status: DependencyUpdateStatus.UpdateAvailable, RecommendedVersion: not null };

    public bool CanApplyCurrentPlan => CurrentPlan?.CanApply == true;

    public bool HasCurrentPlan => CurrentPlan is not null;

    public string CurrentPlanNotice => CurrentPlan?.Notice ?? "";

    public string CurrentPlanExpectedFingerprint => CurrentPlan?.ExpectedFingerprint ?? "";

    public string CurrentPlanDiff => CurrentPlan?.Diff ?? "";

    partial void OnSelectedProjectChanged(RecentProject? value)
    {
        NetworkConsentGranted = false;
        CurrentPlan = null;
        Refresh();
    }

    partial void OnNetworkConsentGrantedChanged(bool value)
    {
        OnPropertyChanged(nameof(IsNetworkOffline));
        if (!value)
        {
            activeCheck?.Cancel();
            UpdateStatusMessage = "Aucune consultation réseau ni écriture n’a été effectuée.";
        }
    }

    partial void OnCurrentPlanChanged(DependencyUpdatePlan? value)
    {
        OnPropertyChanged(nameof(CanApplyCurrentPlan));
        OnPropertyChanged(nameof(HasCurrentPlan));
        OnPropertyChanged(nameof(CurrentPlanNotice));
        OnPropertyChanged(nameof(CurrentPlanExpectedFingerprint));
        OnPropertyChanged(nameof(CurrentPlanDiff));
    }

    partial void OnSelectedFilterChanged(string value)
    {
        SelectedDependency = null;
        CurrentPlan = null;
        OnPropertyChanged(nameof(IsAllFilter));
        OnPropertyChanged(nameof(IsUnverifiedFilter));
        OnPropertyChanged(nameof(UnverifiedMessage));
        RefreshVisibleDependencies();
    }

    partial void OnSelectedDependencyChanged(DependencyItem? value)
    {
        selectionGeneration++;
        activeCheck?.Cancel();
        CurrentPlan = null;
        OnPropertyChanged(nameof(HasSelectedDependency));
        OnPropertyChanged(nameof(IsNetworkOffline));
        OnPropertyChanged(nameof(CanCheckSelectedDependency));
        OnPropertyChanged(nameof(CanCreateUpdatePlan));
    }

    private void HandleProjectsChanged(object? sender, PropertyChangedEventArgs eventArgs)
    {
        if (eventArgs.PropertyName == nameof(ProjectsScreenViewModel.HasRecentProjects))
        {
            var path = SelectedProject?.ProjectPath;
            Projects.Clear();
            foreach (var project in Shell.ProjectsScreen.RecentProjects)
            {
                Projects.Add(project);
            }

            SelectedProject = Projects.FirstOrDefault(project => project.ProjectPath == path)
                ?? Projects.FirstOrDefault(project => Directory.Exists(project.ProjectPath))
                ?? Projects.FirstOrDefault();
        }
    }

    [RelayCommand]
    private void Refresh()
    {
        inventoryGeneration++;
        activeCheck?.Cancel();
        Dependencies.Clear();
        VisibleDependencies.Clear();
        Notices.Clear();
        SelectedDependency = null;
        CurrentPlan = null;
        OnPropertyChanged(nameof(HasSelectedProject));
        OnPropertyChanged(nameof(HasNoSelectedProject));
        OnPropertyChanged(nameof(HasNoDependencies));
        OnPropertyChanged(nameof(ShowInventoryStatus));
        if (SelectedProject is null)
        {
            InventoryStatus = "Choisissez un projet de l’historique local ou ajoutez-en un dans Projets.";
            return;
        }

        var path = SelectedProject.ProjectPath;
        var nuget = LocalNuGetDependencyAnalyzer.Analyze(path);
        var npm = LocalNpmDependencyAnalyzer.Analyze(path);
        var python = LocalPythonDependencyAnalyzer.Analyze(path);
        var cargo = LocalCargoDependencyAnalyzer.Analyze(path);

        AddStatus("NuGet", nuget.Status.ToString(), nuget.Notices);
        AddStatus("npm", npm.Status.ToString(), npm.Notices);
        AddStatus("Python", python.Status.ToString(), python.Notices);
        AddStatus("Cargo", cargo.Status.ToString(), cargo.Notices);

        foreach (var item in nuget.Dependencies)
        {
            var resolutions = item.ResolvedVersions.Select(version =>
                $"{version.Version} · cible : {version.Target} · source : {version.SourceFile}");
            Dependencies.Add(new(item.Id, "NuGet", item.DeclaredVersion, item.DeclarationFile,
                item.ResolvedVersions.Count == 0 ? "Version résolue locale indisponible." : string.Join("\n", resolutions),
                $"Source de version : {NuGetSource(item.VersionSource)}" +
                (item.Condition is null ? "" : $" · condition non évaluée : {item.Condition}"),
                new(item.Id, PackageEcosystem.NuGet, item.DeclaredVersion,
                    UniqueVersion(item.ResolvedVersions.Select(version => version.Version)), item.DeclarationFile,
                    item.VersionSource switch
                    {
                        NuGetVersionSource.CentralPackageVersion => PackageDeclarationStyle.NuGetCentral,
                        NuGetVersionSource.VersionOverride => PackageDeclarationStyle.NuGetOverride,
                        _ => PackageDeclarationStyle.NuGetReference
                    },
                    IsConditional: item.Condition is not null,
                    ResolutionAmbiguous: item.ResolvedVersions.Select(version => version.Version)
                        .Distinct(StringComparer.Ordinal).Skip(1).Any())));
        }

        foreach (var item in npm.Dependencies)
        {
            Dependencies.Add(new(item.Name, "npm", item.DeclaredVersion, item.DeclarationFile,
                item.ResolvedVersion is null
                    ? ResolutionMessage(item.ResolutionStatus.ToString())
                    : $"{item.ResolvedVersion.Version} · cible : {item.ResolvedVersion.Target} · source : {item.ResolvedVersion.SourceFile}",
                $"Type : {NpmType(item.Type)}",
                new(item.Name, PackageEcosystem.Npm, item.DeclaredVersion, item.ResolvedVersion?.Version,
                    item.DeclarationFile, PackageDeclarationStyle.NpmManifest,
                    PublicRegistryEligible: DependencyUpdatePolicy.TryParseStableVersion(item.DeclaredVersion, out _))));
        }

        foreach (var item in python.Dependencies)
        {
            Dependencies.Add(new(item.Name, "Python", item.DeclaredRequirement,
                item.LineNumber is null ? item.DeclarationFile : $"{item.DeclarationFile}:{item.LineNumber}",
                item.ResolvedVersion is null
                    ? ResolutionMessage(item.ResolutionStatus.ToString())
                    : $"{item.ResolvedVersion.Version} · cible : {item.ResolvedVersion.Target} · source : {item.ResolvedVersion.SourceFile}",
                $"Type : {(item.Type == PythonDependencyType.Dependency ? "dépendance" : "dépendance optionnelle")}" +
                (item.Extra is null ? "" : $" · groupe optionnel : {item.Extra}"),
                new(item.Name, PackageEcosystem.Python, item.DeclaredRequirement,
                    item.ResolvedVersion?.Version, item.DeclarationFile,
                    Path.GetFileName(item.DeclarationFile) == "requirements.txt"
                        ? PackageDeclarationStyle.PythonRequirements
                        : PackageDeclarationStyle.PythonProject,
                    LineNumber: item.LineNumber)));
        }

        foreach (var item in cargo.Dependencies)
        {
            Dependencies.Add(new(item.Name, "Cargo", item.DeclaredVersion ?? "Version non déclarée",
                item.DeclarationFile,
                item.ResolvedVersion is null
                    ? ResolutionMessage(item.ResolutionStatus.ToString())
                    : $"{item.ResolvedVersion.Version} · source : {item.ResolvedVersion.SourceFile}",
                $"Nom déclaré : {item.DeclaredName} · type : {CargoType(item.Type)} · source : {CargoSource(item.Source)}" +
                (item.Target is null ? "" : $" · cible : {item.Target}") +
                (item.Optional ? " · optionnelle" : ""),
                new(item.Name, PackageEcosystem.Cargo, item.DeclaredVersion ?? "",
                    item.ResolvedVersion?.Version, item.DeclarationFile, PackageDeclarationStyle.CargoToml,
                    item.DeclaredName,
                    PublicRegistryEligible: item.Source == CargoDependencySource.CratesIo)));
        }

        var statuses = new[] { nuget.Status.ToString(), npm.Status.ToString(), python.Status.ToString(), cargo.Status.ToString() };
        InventoryStatus = statuses.All(status => status == "Missing")
            ? "Aucun manifeste pris en charge trouvé, ou projet local introuvable."
            : $"{Dependencies.Count} dépendance(s) déclarée(s) lue(s) localement. Les analyses en erreur peuvent rendre cet inventaire incomplet.";
        RefreshVisibleDependencies();
        OnPropertyChanged(nameof(HasNoDependencies));
        OnPropertyChanged(nameof(ShowInventoryStatus));
    }

    [RelayCommand]
    private async Task CheckSelectedDependencyAsync(CancellationToken cancellationToken)
    {
        if (SelectedProject is not { } project || SelectedDependency is not { UpdateInput: { } package } item)
        {
            return;
        }

        var inventory = inventoryGeneration;
        var selection = selectionGeneration;
        activeCheck?.Cancel();
        using var check = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        activeCheck = check;
        try
        {
            var assessment = await updateService.CheckAsync(package, NetworkConsentGranted, check.Token);
            if (check.IsCancellationRequested || inventory != inventoryGeneration || selection != selectionGeneration
                || !ReferenceEquals(SelectedProject, project) || !ReferenceEquals(SelectedDependency, item))
            {
                return;
            }

            var index = -1;
            for (var i = 0; i < Dependencies.Count; i++)
            {
                if (ReferenceEquals(Dependencies[i], item))
                {
                    index = i;
                    break;
                }
            }

            if (index < 0)
            {
                return;
            }

            activeCheck = null;
            var updated = item with { UpdateAssessment = assessment };
            Dependencies[index] = updated;
            if (selection == selectionGeneration && inventory == inventoryGeneration
                && ReferenceEquals(SelectedProject, project) && ReferenceEquals(SelectedDependency, item))
            {
                SelectedDependency = updated;
                RefreshVisibleDependencies();
                UpdateStatusMessage = assessment.Check.Notice ?? assessment.Check.Update.Message;
                OnPropertyChanged(nameof(CanCreateUpdatePlan));
            }
        }
        catch (OperationCanceledException) when (check.IsCancellationRequested)
        {
        }
        finally
        {
            if (ReferenceEquals(activeCheck, check))
            {
                activeCheck = null;
            }
        }
    }

    [RelayCommand]
    private void CreateUpdatePlan()
    {
        if (SelectedProject is null || SelectedDependency?.UpdateInput is not { } package
            || SelectedDependency.UpdateAssessment?.Check.Update.RecommendedVersion is not { } targetVersion)
        {
            return;
        }

        var projectPath = SelectedProject.ProjectPath;
        var projectRoot = File.Exists(projectPath) ? Path.GetDirectoryName(projectPath)! : projectPath;
        CurrentPlan = updateService.CreatePlan(projectRoot, package, targetVersion);
        UpdateStatusMessage = CurrentPlan.Notice ?? "";
    }

    [RelayCommand]
    private async Task ApplyUpdatePlanAsync(CancellationToken cancellationToken)
    {
        if (CurrentPlan is not { CanApply: true, ExpectedFingerprint: { } fingerprint } plan)
        {
            return;
        }

        try
        {
            await updateService.ApplyAsync(plan, fingerprint, cancellationToken);
            UpdateStatusMessage = "La version déclarée a été mise à jour. Seul le manifeste a été modifié ; aucune restauration ni installation n’a été exécutée.";
            Refresh();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or InvalidOperationException or System.Security.SecurityException)
        {
            UpdateStatusMessage = exception.Message;
        }
    }

    private void RefreshVisibleDependencies()
    {
        VisibleDependencies.Clear();
        foreach (var dependency in Dependencies.Where(IsVisibleDependency))
        {
            VisibleDependencies.Add(dependency);
        }
    }

    private bool IsVisibleDependency(DependencyItem dependency) => SelectedFilter switch
    {
        OutdatedFilter => dependency.UpdateAssessment is not { } updateAssessment
            || updateAssessment.Check.Update.Status != DependencyUpdateStatus.UpToDate
            || updateAssessment.Check.Update.HigherMajorVersion is not null,
        AlertsFilter => dependency.UpdateAssessment is not { } assessment
            || assessment.Check.AdvisoryStatus != PackageAdvisoryStatus.Verified
            || assessment.Check.Advisories.Count > 0,
        _ => true
    };

    private static string? UniqueVersion(IEnumerable<string> versions)
    {
        var values = versions.Distinct(StringComparer.Ordinal).Take(2).ToArray();
        return values.Length == 1 ? values[0] : null;
    }

    private void AddStatus(string ecosystem, string status, IReadOnlyList<string> notices)
    {
        if (status is not ("Success" or "Missing"))
        {
            var message = status switch
            {
                "Invalid" => "fichier invalide ou erreur d’analyse",
                "Unsupported" => "projet ou format non pris en charge",
                "Ambiguous" => "projet ou fichiers ambigus",
                _ => "lecture locale indisponible"
            };
            Notices.Add($"{ecosystem} : {message} ; inventaire indisponible.");
        }

        if (status != "Missing")
        {
            foreach (var notice in notices)
            {
                Notices.Add($"{ecosystem} : {notice}");
            }
        }
    }

    private static string ResolutionMessage(string status) => status == "Unsupported"
        ? "Résolution locale non prise en charge."
        : "Version résolue locale indisponible.";

    private static string NuGetSource(NuGetVersionSource source) => source switch
    {
        NuGetVersionSource.CentralPackageVersion => "version centrale",
        NuGetVersionSource.VersionOverride => "version remplacée",
        _ => "référence de paquet"
    };

    private static string NpmType(NpmDependencyType type) => type switch
    {
        NpmDependencyType.DevDependency => "développement",
        NpmDependencyType.OptionalDependency => "optionnelle",
        NpmDependencyType.PeerDependency => "pair",
        _ => "dépendance"
    };

    private static string CargoType(CargoDependencyType type) => type switch
    {
        CargoDependencyType.DevDependency => "développement",
        CargoDependencyType.BuildDependency => "compilation",
        _ => "dépendance"
    };

    private static string CargoSource(CargoDependencySource source) => source switch
    {
        CargoDependencySource.Workspace => "espace de travail",
        CargoDependencySource.Path => "chemin local",
        CargoDependencySource.Git => "Git",
        CargoDependencySource.Registry => "registre",
        _ => "crates.io"
    };
}

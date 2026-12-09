using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.ViewModels;

public sealed record DependencyItem(
    string Name,
    string Ecosystem,
    string Declaration,
    string Source,
    string Resolution,
    string Details);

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

    public DependenciesScreenViewModel(MainWindowViewModel shell) : base(shell)
    {
        shell.ProjectsScreen.PropertyChanged += HandleProjectsChanged;
    }

    public override bool IsActive => Shell.IsDependenciesPage;

    public ObservableCollection<RecentProject> Projects { get; } = new();

    public IReadOnlyList<string> Filters { get; } = [AllFilter, OutdatedFilter, AlertsFilter];

    public ObservableCollection<DependencyItem> Dependencies { get; } = new();

    public ObservableCollection<string> Notices { get; } = new();

    public bool IsAllFilter => SelectedFilter == AllFilter;

    public bool IsUnverifiedFilter => !IsAllFilter;

    public string UnverifiedMessage => SelectedFilter == AlertsFilter
        ? "Alertes non vérifiées : aucune source fiable d’avis de sécurité n’est configurée. Ce filtre est indisponible."
        : "Versions en retard non vérifiées : aucun registre fiable ni politique de mise à jour n’est configuré. Ce filtre est indisponible.";

    public bool HasSelectedProject => SelectedProject is not null;

    public bool HasSelectedDependency => SelectedDependency is not null;

    partial void OnSelectedProjectChanged(RecentProject? value) => Refresh();

    partial void OnSelectedFilterChanged(string value)
    {
        SelectedDependency = null;
        OnPropertyChanged(nameof(IsAllFilter));
        OnPropertyChanged(nameof(IsUnverifiedFilter));
        OnPropertyChanged(nameof(UnverifiedMessage));
    }

    partial void OnSelectedDependencyChanged(DependencyItem? value) =>
        OnPropertyChanged(nameof(HasSelectedDependency));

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
                ?? Projects.FirstOrDefault();
        }
    }

    [RelayCommand]
    private void Refresh()
    {
        Dependencies.Clear();
        Notices.Clear();
        SelectedDependency = null;
        OnPropertyChanged(nameof(HasSelectedProject));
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
                (item.Condition is null ? "" : $" · condition non évaluée : {item.Condition}")));
        }

        foreach (var item in npm.Dependencies)
        {
            Dependencies.Add(new(item.Name, "npm", item.DeclaredVersion, item.DeclarationFile,
                item.ResolvedVersion is null
                    ? ResolutionMessage(item.ResolutionStatus.ToString())
                    : $"{item.ResolvedVersion.Version} · cible : {item.ResolvedVersion.Target} · source : {item.ResolvedVersion.SourceFile}",
                $"Type : {NpmType(item.Type)}"));
        }

        foreach (var item in python.Dependencies)
        {
            Dependencies.Add(new(item.Name, "Python", item.DeclaredRequirement,
                item.LineNumber is null ? item.DeclarationFile : $"{item.DeclarationFile}:{item.LineNumber}",
                item.ResolvedVersion is null
                    ? ResolutionMessage(item.ResolutionStatus.ToString())
                    : $"{item.ResolvedVersion.Version} · cible : {item.ResolvedVersion.Target} · source : {item.ResolvedVersion.SourceFile}",
                $"Type : {(item.Type == PythonDependencyType.Dependency ? "dépendance" : "dépendance optionnelle")}" +
                (item.Extra is null ? "" : $" · groupe optionnel : {item.Extra}")));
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
                (item.Optional ? " · optionnelle" : "")));
        }

        var statuses = new[] { nuget.Status.ToString(), npm.Status.ToString(), python.Status.ToString(), cargo.Status.ToString() };
        InventoryStatus = statuses.All(status => status == "Missing")
            ? "Aucun manifeste pris en charge trouvé, ou projet local introuvable."
            : $"{Dependencies.Count} dépendance(s) déclarée(s) lue(s) localement. Les analyses en erreur peuvent rendre cet inventaire incomplet.";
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

using System.Text;
using System.Text.Json;
using System.Diagnostics;
using FrameForge.Core;
using FrameForge.Desktop.Services;
using FrameForge.Desktop.ViewModels;
using FrameForge.Infrastructure;
using Microsoft.Data.Sqlite;

namespace FrameForge.Desktop.Tests;

public sealed class MainWindowViewModelTests
{
    [Fact]
    public void EditorActionReportsInvalidSelectionWithoutLaunching()
    {
        var viewModel = CreateViewModel();
        viewModel.ProjectsScreen.SelectedProject = new RecentProject(
            "Projet", "test", Environment.CurrentDirectory, DateTimeOffset.UtcNow);
        viewModel.ProjectsScreen.SelectedEditor = new ProjectEditor("unsupported", "Inconnu");

        viewModel.ProjectsScreen.OpenInEditorCommand.Execute(null);

        Assert.Contains("Sélectionnez", viewModel.ProjectsScreen.EditorStatus, StringComparison.Ordinal);
        Assert.Equal(ToastSeverity.Error, viewModel.ToastSeverity);
    }

    [Fact]
    public void ProjectTerminalActionOpensValidatedFolderThroughInjectedLauncher()
    {
        var directory = Path.Combine(Directory.GetCurrentDirectory(), $"project ; $(not-run) {Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            ProcessStartInfo? captured = null;
            var terminalLauncher = new LocalProjectTerminalLauncher(_ => true, info =>
            {
                captured = info;
                return true;
            });
            var viewModel = new MainWindowViewModel(
                CreateCatalog(), null, new FakeProjectGenerationService(),
                projectTerminalLauncher: terminalLauncher);
            var selectedTerminal = viewModel.ProjectsScreen.AvailableTerminals.First();
            viewModel.ProjectsScreen.SelectedTerminal = selectedTerminal;
            viewModel.ProjectsScreen.SelectedProject = new RecentProject(
                "Projet test", "test", directory, DateTimeOffset.UtcNow);

            viewModel.ProjectsScreen.OpenInTerminalCommand.Execute(null);

            Assert.NotNull(captured);
            Assert.False(captured.UseShellExecute);
            Assert.Equal(directory, captured.ArgumentList[^1]);
            Assert.Equal(directory, captured.WorkingDirectory);
            Assert.True(viewModel.ProjectsScreen.TerminalStatus.Contains("lancé", StringComparison.Ordinal));
            Assert.Equal(ToastSeverity.Success, viewModel.ToastSeverity);
        }
        finally
        {
            TestCleanup.DeleteDirectory(directory);
        }
    }

    [Fact]
    public void FrameworkDraftRequiresANameDescriptionAndLanguageWithinTheirLimits()
    {
        var draft = CreateViewModel().FrameworkDraftScreen;

        Assert.False(draft.IsIdentityValid);
        Assert.Contains("obligatoire", draft.NameError, StringComparison.Ordinal);
        Assert.Contains("obligatoire", draft.DescriptionError, StringComparison.Ordinal);
        Assert.Contains("obligatoire", draft.LanguageError, StringComparison.Ordinal);

        draft.Name = new string('n', FrameworkDraftScreenViewModel.MaximumNameLength + 1);
        draft.Description = new string('d', FrameworkDraftScreenViewModel.MaximumDescriptionLength + 1);
        draft.Language = new string('l', FrameworkDraftScreenViewModel.MaximumLanguageLength + 1);
        Assert.Contains("100", draft.NameError, StringComparison.Ordinal);
        Assert.Contains("500", draft.DescriptionError, StringComparison.Ordinal);
        Assert.Contains("64", draft.LanguageError, StringComparison.Ordinal);

        draft.Name = "Mon framework";
        draft.Description = "Une description utile.";
        draft.Language = "C#";

        Assert.True(draft.IsIdentityValid);
        Assert.Equal(
            "Identité complète — le framework reste un brouillon ; seule une recette JSON peut être enregistrée.",
            draft.IdentityStatus);
    }

    [Fact]
    public void FrameworkDraftNavigationActivatesTheScreenAndSupportsBackNavigation()
    {
        var viewModel = CreateViewModel();

        viewModel.NavigateToFrameworkDraftCommand.Execute(null);

        Assert.True(viewModel.IsFrameworkDraftPage);
        Assert.True(viewModel.FrameworkDraftScreen.IsActive);
        Assert.Equal("Travailler", viewModel.CurrentPageSection);
        Assert.Equal("Nouveau framework", viewModel.CurrentPageTitle);

        viewModel.NavigateBackCommand.Execute(null);

        Assert.True(viewModel.IsHomePage);
        Assert.False(viewModel.FrameworkDraftScreen.IsActive);
    }

    [Fact]
    public void ProjectSelectionUpdatesEnvironmentWithoutKeepingPreviousKeys()
    {
        var directory = Path.Combine(Environment.CurrentDirectory, $"env-selection-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var first = Path.Combine(directory, "first");
            var second = Path.Combine(directory, "second");
            Directory.CreateDirectory(first);
            Directory.CreateDirectory(second);
            File.WriteAllText(Path.Combine(first, ".env"), "FIRST=secret");
            File.WriteAllText(Path.Combine(second, ".env"), "SECOND=secret");
            var projects = CreateViewModel().ProjectsScreen;
            projects.SelectedProject = new RecentProject("first", "test", first, DateTimeOffset.UtcNow);
            Assert.Equal(["FIRST"], projects.Environment.Keys);
            projects.SelectedProject = new RecentProject("second", "test", second, DateTimeOffset.UtcNow);
            Assert.Equal(["SECOND"], projects.Environment.Keys);
            projects.SelectedProject = null;
            Assert.Empty(projects.Environment.Keys);
        }
        finally
        {
            TestCleanup.DeleteDirectory(directory);
        }
    }

    [Fact]
    public void PaletteSearchFiltersIndependentlyAndResetsWhenReopened()
    {
        var viewModel = CreateViewModel();
        viewModel.CatalogScreen.SearchQuery = "asp";
        viewModel.OpenPaletteCommand.Execute(null);

        viewModel.PaletteQuery = "  REACT  ";

        Assert.Equal(2, viewModel.FilteredPaletteEntries.Count);
        Assert.All(viewModel.FilteredPaletteEntries, entry => Assert.Contains("React", entry.Label));
        Assert.Equal("asp", viewModel.CatalogScreen.SearchQuery);
        Assert.Equal(viewModel.FilteredPaletteEntries[0], viewModel.SelectedPaletteEntry);

        viewModel.PaletteQuery = "theme contraste eleve";
        Assert.Contains("Contraste élevé", Assert.Single(viewModel.FilteredPaletteEntries).Label);
        viewModel.PaletteQuery = "no such command";
        Assert.Empty(viewModel.FilteredPaletteEntries);
        Assert.True(viewModel.HasNoPaletteResults);
        Assert.Null(viewModel.SelectedPaletteEntry);

        viewModel.ClosePaletteCommand.Execute(null);
        viewModel.OpenPaletteCommand.Execute(null);
        Assert.True(viewModel.IsPaletteOpen);
        Assert.Empty(viewModel.PaletteQuery);
        Assert.False(viewModel.HasNoPaletteResults);
    }

    [Fact]
    public void ResponsiveSidebarSizingPreservesManualToggle()
    {
        var viewModel = CreateViewModel();
        viewModel.ApplyResponsiveSidebarState(isExpanded: true);
        Assert.True(viewModel.IsSidebarExpanded);

        viewModel.ToggleSidebarCommand.Execute(null);
        Assert.False(viewModel.IsSidebarExpanded);

        viewModel.ApplyResponsiveSidebarState(isExpanded: true);
        viewModel.ApplyResponsiveSidebarState(isExpanded: false);

        Assert.False(viewModel.IsSidebarExpanded);
    }

    [Fact]
    public void ScreenViewModelsShareTheApplicationShellWithoutSharingScreenIdentity()
    {
        var viewModel = CreateViewModel();
        var screens = new ScreenViewModel[]
        {
            viewModel.HomeScreen,
            viewModel.ProjectsScreen,
            viewModel.DependenciesScreen,
            viewModel.ServicesScreen,
            viewModel.DiagnosticsScreen,
            viewModel.DescriptionScreen,
            viewModel.CatalogScreen,
            viewModel.FrameworkDetailScreen,
            viewModel.CompareScreen,
            viewModel.NewProjectScreen,
            viewModel.FrameworkDraftScreen,
            viewModel.SettingsScreen
        };

        Assert.All(screens, screen => Assert.Same(viewModel, screen.Shell));
        Assert.Equal(screens.Length, screens.Distinct().Count());
        Assert.True(viewModel.HomeScreen.IsActive);
        Assert.Equal(11, viewModel.NavigationEntryCount);

        viewModel.NavigateToProjectsCommand.Execute(null);

        Assert.False(viewModel.HomeScreen.IsActive);
        Assert.True(viewModel.ProjectsScreen.IsActive);
        viewModel.NavigateToDependenciesCommand.Execute(null);
        Assert.True(viewModel.DependenciesScreen.IsActive);
        viewModel.NavigateBackCommand.Execute(null);
        Assert.True(viewModel.ProjectsScreen.IsActive);
    }

    [Fact]
    public void ProjectDependencyActionSelectsProjectAndNavigatesToInventory()
    {
        var viewModel = CreateViewModel();
        var project = new RecentProject(
            "Projet", "asp-net-core", Path.Combine(Environment.CurrentDirectory, "Projet"), DateTimeOffset.UtcNow);
        viewModel.ProjectsScreen.SelectedProject = project;

        viewModel.ProjectsScreen.OpenDependenciesCommand.Execute(null);

        Assert.True(viewModel.DependenciesScreen.IsActive);
        Assert.Equal(project, viewModel.DependenciesScreen.SelectedProject);
    }

    [Fact]
    public void StatusSummaryReflectsPlatformAndAvailableLocalServices()
    {
        var viewModel = CreateViewModel();
        Assert.Contains(viewModel.PlatformLabel, viewModel.StatusSummary, StringComparison.Ordinal);
        Assert.Contains("Mode local", viewModel.StatusSummary, StringComparison.Ordinal);
        Assert.Contains("Catalogue local", viewModel.StatusSummary, StringComparison.Ordinal);
        Assert.Contains("Génération locale", viewModel.StatusSummary, StringComparison.Ordinal);
        Assert.DoesNotContain("Historique local", viewModel.StatusSummary, StringComparison.Ordinal);

        var unavailable = new MainWindowViewModel(
            null, "Catalogue absent", new FakeProjectGenerationService());
        Assert.Empty(unavailable.ActiveServices);
        Assert.Equal(0, unavailable.ActiveServiceCount);
    }

    [Fact]
    public async Task HomeCountersUseLocalHistoryAndDoNotInventDependencyDiagnostics()
    {
        var viewModel = CreateViewModel();
        Assert.Equal("—", viewModel.HomeScreen.ProjectCountValue);
        Assert.Equal("—", viewModel.HomeScreen.OutdatedDependencyCount);
        Assert.Contains("registres", viewModel.HomeScreen.DependencyDiagnosticMessage, StringComparison.Ordinal);
        Assert.Equal("—", viewModel.HomeScreen.ToolsReadyValue);
        Assert.Equal(2, viewModel.HomeScreen.ActiveServiceCount);

        var directory = CreateTemporaryDirectory();
        try
        {
            var historyPath = Path.Combine(directory, "history.db");
            var project = new RecentProject(
                "DemoApi", "asp-net-core", Path.Combine(directory, "DemoApi"), DateTimeOffset.UtcNow);
            var history = new LocalProjectHistoryStore(historyPath);
            await history.LoadAsync([]);
            await history.RecordAsync(project);
            var withHistory = new MainWindowViewModel(
                CreateCatalog(), null, new FakeProjectGenerationService(),
                projectHistoryStore: new LocalProjectHistoryStore(historyPath));

            await withHistory.ProjectsScreen.LoadProjectHistoryAsync();

            Assert.Equal("1", withHistory.HomeScreen.ProjectCountValue);
            Assert.Equal(3, withHistory.HomeScreen.ActiveServiceCount);
            Assert.Contains("Historique local", withHistory.HomeScreen.ActiveServicesSummary, StringComparison.Ordinal);
        }
        finally
        {
            TestCleanup.DeleteDirectory(directory);
        }
    }

    [Fact]
    public void HomeDependencyCountsOnlyVerifiedResultsForSelectedProject()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var shell = CreateViewModel();
            var home = shell.HomeScreen;
            var dependencies = shell.DependenciesScreen;
            var changes = new List<string?>();
            home.PropertyChanged += (_, args) => changes.Add(args.PropertyName);
            Assert.Equal("—", home.OutdatedDependencyCount);
            dependencies.SelectedProject = new RecentProject("Projet A", "react", directory, DateTimeOffset.UtcNow);
            var first = Dependency("first", DependencyUpdateStatus.UpToDate, PackageRegistryStatus.Available);
            var second = Dependency("second", DependencyUpdateStatus.UpdateAvailable, PackageRegistryStatus.Available);
            var unknown = Dependency("unknown", DependencyUpdateStatus.Unverified, PackageRegistryStatus.Unverified);
            dependencies.Dependencies.Add(first);
            dependencies.Dependencies.Add(unknown);
            Assert.Equal("0", home.OutdatedDependencyCount);
            Assert.Contains("Projet A", home.DependencyDiagnosticMessage);
            Assert.Contains("1 / 2", home.DependencyDiagnosticMessage);
            Assert.Contains("1 inconnue", home.DependencyDiagnosticMessage);
            dependencies.Dependencies.Add(second);
            Assert.Equal("1", home.OutdatedDependencyCount);
            Assert.Contains("2 / 3", home.DependencyDiagnosticMessage);
            dependencies.Dependencies[0] = first with { UpdateAssessment = second.UpdateAssessment };
            Assert.Equal("1", home.OutdatedDependencyCount);
            Assert.Contains("1 / 3", home.DependencyDiagnosticMessage);
            Assert.Contains(nameof(home.OutdatedDependencyCount), changes);
            Assert.Contains(nameof(home.DependencyDiagnosticMessage), changes);
            dependencies.SelectedProject = null;
            Assert.Equal("—", home.OutdatedDependencyCount);
            Assert.Contains("Aucun projet", home.DependencyDiagnosticMessage);
        }
        finally
        {
            TestCleanup.DeleteDirectory(directory);
        }
    }

    [Fact]
    public async Task HomeServiceCountRequiresSuccessfulRecognizedLocalInventory()
    {
        var lifecycle = new HomeServiceLifecycle();
        var shell = new MainWindowViewModel(CreateCatalog(), null, new FakeProjectGenerationService(),
            containerServiceLifecycle: lifecycle);
        var changes = new List<string?>();
        shell.HomeScreen.PropertyChanged += (_, args) => changes.Add(args.PropertyName);
        Assert.Equal(0, lifecycle.Reads);
        Assert.Equal("—", shell.HomeScreen.ActiveContainerValue);

        lifecycle.State = "absent";
        await shell.ServicesScreen.RefreshAsync();
        Assert.Equal("0", shell.HomeScreen.ActiveContainerValue);
        lifecycle.State = "actif";
        await shell.ServicesScreen.RefreshAsync();
        Assert.Equal("1", shell.HomeScreen.ActiveContainerValue);
        Assert.Contains("Mailpit", shell.HomeScreen.ActiveContainerDescription);
        lifecycle.Pending = new TaskCompletionSource<IReadOnlyList<ContainerServiceStatus>>();
        var refresh = shell.ServicesScreen.RefreshAsync();
        Assert.Equal("—", shell.HomeScreen.ActiveContainerValue);
        lifecycle.Pending.SetResult([new ContainerServiceStatus("mailpit", "Mailpit", "image", "arrêté")]);
        await refresh;
        lifecycle.Pending = null;
        Assert.Equal("0", shell.HomeScreen.ActiveContainerValue);
        lifecycle.State = "indisponible : Docker inaccessible";
        await shell.ServicesScreen.RefreshAsync();
        Assert.Equal("—", shell.HomeScreen.ActiveContainerValue);
        lifecycle.Fail = true;
        await shell.ServicesScreen.RefreshAsync();
        Assert.Equal("—", shell.HomeScreen.ActiveContainerValue);
        Assert.Contains("indisponible", shell.HomeScreen.ActiveContainerDescription);
        Assert.Contains(nameof(shell.HomeScreen.ActiveContainerValue), changes);
        Assert.Contains(nameof(shell.HomeScreen.ActiveContainerDescription), changes);
    }

    private static DependencyItem Dependency(string name, DependencyUpdateStatus status, PackageRegistryStatus registry)
    {
        var input = new PackageUpdateInput(name, PackageEcosystem.Npm, "1.0.0", "1.0.0",
            "package.json", PackageDeclarationStyle.NpmManifest);
        var check = new PackageRegistryCheck(registry, "", [],
            new DependencyUpdateDecision(status, "1.0.0", null, ""),
            PackageAdvisoryStatus.Unverified, "", [], null);
        return new DependencyItem(name, "npm", "1.0.0", "package.json", "1.0.0", "",
            input, new DependencyUpdateAssessment(input, check));
    }

    [Fact]
    public async Task HomeFavoriteTilesFollowPersistedAndChangedFavorites()
    {
        var viewModel = new MainWindowViewModel(
            CreateCatalog(),
            null,
            new FakeProjectGenerationService(),
            preferences: new LocalPreferences("Sombre", ["react"]));

        Assert.Equal("React", Assert.Single(viewModel.HomeScreen.FavoriteFrameworks).Framework.Name);

        var aspNet = viewModel.CatalogScreen.FilteredFrameworks
            .Single(framework => framework.Framework.Id == "asp-net-core");
        await viewModel.ToggleFavoriteCommand.ExecuteAsync(aspNet);

        Assert.Equal(
            ["ASP.NET Core", "React"],
            viewModel.HomeScreen.FavoriteFrameworks.Select(framework => framework.Framework.Name));
        Assert.True(viewModel.HomeScreen.HasFavoriteFrameworks);
    }

    [Fact]
    public async Task HomeLocalDiagnosticShowsRealChecksWithoutQueryingPackageRegistries()
    {
        var runner = new FakeDiagnosticCommandRunner(
            ("dotnet --list-sdks", new DiagnosticCommandResult(true, 0, "10.0.100 [/sdk]", "", "")),
            ("dotnet new list avalonia", new DiagnosticCommandResult(true, 0, "avalonia.app", "", "")),
            ("node --version", new DiagnosticCommandResult(true, 0, "v22.1.0", "", "")),
            ("npm --version", new DiagnosticCommandResult(true, 0, "10.8.0", "", "")),
            ("python3 --version", new DiagnosticCommandResult(true, 0, "Python 3.13.2", "", "")),
            ("git --version", new DiagnosticCommandResult(true, 0, "git version 2.50.1", "", "")),
            ("docker --version", new DiagnosticCommandResult(true, 0, "Docker version 28.3.3, build abc123", "", "")),
            ("podman --version", new DiagnosticCommandResult(true, 0, "podman version 5.5.2", "", "")),
            ("fnm --version", new DiagnosticCommandResult(true, 0, "fnm 1.38.1", "", "")),
            ("fnm list", new DiagnosticCommandResult(true, 0, "v22.1.0", "", "")),
            ("uv --version", new DiagnosticCommandResult(true, 0, "uv 0.11.28", "", "")),
            ("uv python list --only-installed --no-python-downloads", new DiagnosticCommandResult(true, 0, "cpython-3.13.2-macos-aarch64-none /python3.13", "", "")),
            ("rustup --version", new DiagnosticCommandResult(true, 0, "rustup 1.29.0", "", "")),
            ("rustup toolchain list", new DiagnosticCommandResult(true, 0, "stable-aarch64-apple-darwin (active, default)", "", "")));
        var viewModel = new MainWindowViewModel(
            CreateCatalog(),
            null,
            new FakeProjectGenerationService(),
            localEnvironmentDoctor: new LocalEnvironmentDoctor(runner));

        await viewModel.HomeScreen.RefreshLocalDiagnosticCommand.ExecuteAsync(null);

        Assert.Equal(26, viewModel.HomeScreen.LocalDiagnosticChecks.Count);
        Assert.All(
            viewModel.HomeScreen.LocalDiagnosticChecks.Where(check => !check.Details.Contains("introuvable", StringComparison.Ordinal)),
            check => Assert.True(check.Available));
        Assert.Contains(viewModel.HomeScreen.LocalDiagnosticChecks, check => check.Name == "Yarn" && !check.Available);
        Assert.Contains("10.0.100", viewModel.HomeScreen.LocalDiagnosticChecks[0].Details, StringComparison.Ordinal);
        Assert.Contains("3.13.2", viewModel.HomeScreen.LocalDiagnosticChecks.Single(check => check.Name == "Python").Details);
        Assert.Equal(
            "Aucun projet sélectionné dans Dépendances ; registres non consultés.",
            viewModel.HomeScreen.DependencyDiagnosticMessage);
        Assert.Equal(
            ["dotnet --list-sdks", "dotnet new list avalonia", "node --version", "npm --version",
                "python3 --version", "git --version", "docker --version", "podman --version"],
            runner.Commands.Take(8));
        Assert.Contains("yarn --version", runner.Commands);
        Assert.Contains("brew --version", runner.Commands);
        Assert.All(runner.Commands, command => Assert.DoesNotMatch(@"(^| )(install|add|remove|uninstall|update)( |$)", command));
    }

    [Fact]
    public async Task ToolsScreenShowsLocalResultsAndNeverStartsManagementCommands()
    {
        var missing = new DiagnosticCommandResult(false, null, "", "", "introuvable");
        var runner = new FakeDiagnosticCommandRunner(
            ("dotnet --list-sdks", missing),
            ("node --version", new DiagnosticCommandResult(true, 0, "v22.1.0", "", "")),
            ("npm --version", missing),
            ("python3 --version", missing),
            ("python --version", missing),
            ("git --version", missing),
            ("docker --version", missing),
            ("podman --version", missing),
            ("fnm --version", new DiagnosticCommandResult(true, 0, "fnm 1.38.1", "", "")),
            ("fnm list", new DiagnosticCommandResult(true, 0, "* v22.1.0\nv20.1.0", "", "")),
            ("uv --version", missing),
            ("rustup --version", missing));
        var viewModel = new MainWindowViewModel(
            CreateCatalog(), null, new FakeProjectGenerationService(),
            localEnvironmentDoctor: new LocalEnvironmentDoctor(runner));

        viewModel.NavigateToToolsCommand.Execute(null);
        Assert.True(viewModel.ToolsScreen.IsActive);
        Assert.Empty(runner.Commands);
        Assert.Equal("Inventaire non exécuté.", viewModel.ToolsScreen.Status);

        await viewModel.ToolsScreen.RefreshCommand.ExecuteAsync(null);

        Assert.Equal("22.1.0", viewModel.ToolsScreen.Checks.Single(check => check.Name == "Node.js").Details);
        Assert.Contains("22.1.0, 20.1.0", viewModel.ToolsScreen.Checks.Single(check => check.Name == "fnm").Details);
        Assert.Contains("introuvable", viewModel.ToolsScreen.Checks.Single(check => check.Name == "uv").Details);
        Assert.DoesNotContain(viewModel.ToolsScreen.Checks, check => check.Name == "Modèle Avalonia");
        Assert.Equal(28, runner.Commands.Count);
        Assert.DoesNotContain(runner.Commands, command => command.Contains("install", StringComparison.Ordinal));
        viewModel.NavigateBackCommand.Execute(null);
        Assert.False(viewModel.ToolsScreen.IsActive);
    }

    [Fact]
    public void SetupSectionKeepsConstantPageTitleWhileTabsChange()
    {
        var viewModel = new MainWindowViewModel(CreateCatalog(), null, new FakeProjectGenerationService());

        viewModel.NavigateToToolsCommand.Execute(null);

        Assert.True(viewModel.IsToolsPage);
        Assert.Equal("Préparer mon poste", viewModel.CurrentPageTitle);
        Assert.False(viewModel.IsPageStatusVisible && viewModel.StatusText == "Outils");
    }

    [Fact]
    public void NewProjectExplainsGenerableSubsetAndSearchFiltersIt()
    {
        var viewModel = new MainWindowViewModel(CreateCatalog(), null, new FakeProjectGenerationService());
        var screen = viewModel.NewProjectScreen;

        Assert.Contains(viewModel.FrameworkCount, screen.FrameworkListSummary, StringComparison.Ordinal);
        Assert.Contains(viewModel.FrameworkCount, screen.BrowseAllFrameworksLabel, StringComparison.Ordinal);
        screen.FrameworkSearchQuery = "zzz-inexistant";
        Assert.Empty(screen.FrameworkSearchResults);
        Assert.True(screen.HasNoFrameworkSearchResults);
    }

    [Fact]
    public async Task HomeGettingStartedProgressUsesActualDiagnosticFavoritesAndHistory()
    {
        var runner = new FakeDiagnosticCommandRunner(
            ("dotnet --list-sdks", new DiagnosticCommandResult(true, 0, "10.0.100 [/sdk]", "", "")),
            ("dotnet new list avalonia", new DiagnosticCommandResult(true, 0, "avalonia.app", "", "")),
            ("node --version", new DiagnosticCommandResult(true, 0, "v22.1.0", "", "")),
            ("npm --version", new DiagnosticCommandResult(true, 0, "10.8.0", "", "")),
            ("python3 --version", new DiagnosticCommandResult(true, 0, "Python 3.13.2", "", "")),
            ("git --version", new DiagnosticCommandResult(true, 0, "git version 2.50.1", "", "")),
            ("docker --version", new DiagnosticCommandResult(true, 0, "Docker version 28.3.3, build abc123", "", "")),
            ("podman --version", new DiagnosticCommandResult(true, 0, "podman version 5.5.2", "", "")),
            ("fnm --version", new DiagnosticCommandResult(true, 0, "fnm 1.38.1", "", "")),
            ("fnm list", new DiagnosticCommandResult(true, 0, "v22.1.0", "", "")),
            ("uv --version", new DiagnosticCommandResult(true, 0, "uv 0.11.28", "", "")),
            ("uv python list --only-installed --no-python-downloads", new DiagnosticCommandResult(true, 0, "cpython-3.13.2-macos-aarch64-none /python3.13", "", "")),
            ("rustup --version", new DiagnosticCommandResult(true, 0, "rustup 1.29.0", "", "")),
            ("rustup toolchain list", new DiagnosticCommandResult(true, 0, "stable-aarch64-apple-darwin (active, default)", "", "")));
        var viewModel = new MainWindowViewModel(
            CreateCatalog(),
            null,
            new FakeProjectGenerationService(),
            preferences: new LocalPreferences("Sombre", ["react"]),
            localEnvironmentDoctor: new LocalEnvironmentDoctor(runner));

        Assert.Equal("1 / 3 étapes terminées", viewModel.HomeScreen.GettingStartedSummary);

        await viewModel.HomeScreen.RefreshLocalDiagnosticCommand.ExecuteAsync(null);

        Assert.Equal("2 / 3 étapes terminées", viewModel.HomeScreen.GettingStartedSummary);
        Assert.False(viewModel.HomeScreen.HasProjectInHistory);
    }

    [Fact]
    public async Task AddingExistingFolderCanBeCancelledWithoutChangingHistory()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var history = new LocalProjectHistoryStore(Path.Combine(directory, "history.db"));
            var viewModel = new MainWindowViewModel(
                CreateCatalog(),
                null,
                new FakeProjectGenerationService(),
                projectHistoryStore: history);
            await viewModel.ProjectsScreen.LoadProjectHistoryAsync();
            viewModel.ExistingProjectFolderSelectionRequested += () => Task.FromResult<string?>(null);

            await viewModel.ProjectsScreen.AddExistingFolderCommand.ExecuteAsync(null);

            Assert.Empty(await history.LoadAsync(null));
            Assert.Empty(viewModel.ProjectsScreen.RecentProjects);
            Assert.Null(viewModel.ProjectsScreen.ProjectHistoryError);
        }
        finally
        {
            TestCleanup.DeleteDirectory(directory);
        }
    }

    [Fact]
    public async Task AddingExistingFolderRecordsKnownTemplateAndDeduplicatesWithoutChangingFiles()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var projectPath = Path.Combine(directory, "Existing Work");
            Directory.CreateDirectory(projectPath);
            var existingFile = Path.Combine(projectPath, "keep.txt");
            await File.WriteAllTextAsync(existingFile, "keep");
            await File.WriteAllTextAsync(Path.Combine(projectPath, "frameforge.json"), """
                {
                  "schemaVersion": 1,
                  "templateId": "react",
                  "recipeVersion": "1.0.0",
                  "modules": [],
                  "variables": {}
                }
                """);

            var history = new LocalProjectHistoryStore(Path.Combine(directory, "history.db"));
            var viewModel = new MainWindowViewModel(
                CreateCatalog(),
                null,
                new FakeProjectGenerationService(),
                projectHistoryStore: history);
            await viewModel.ProjectsScreen.LoadProjectHistoryAsync();
            viewModel.ExistingProjectFolderSelectionRequested += () => Task.FromResult<string?>(projectPath);

            await viewModel.ProjectsScreen.AddExistingFolderCommand.ExecuteAsync(null);
            await viewModel.ProjectsScreen.AddExistingFolderCommand.ExecuteAsync(null);

            var imported = Assert.Single(await history.LoadAsync(null));
            Assert.Equal("Existing Work", imported.ProjectName);
            Assert.Equal("react", imported.TemplateId);
            Assert.Equal(Path.GetFullPath(projectPath), imported.ProjectPath);
            Assert.Single(viewModel.ProjectsScreen.RecentProjects);
            Assert.Equal("keep", await File.ReadAllTextAsync(existingFile));
            Assert.Equal(
                new[] { "frameforge.json", "keep.txt" },
                Directory.GetFiles(projectPath).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        }
        finally
        {
            TestCleanup.DeleteDirectory(directory);
        }
    }

    [Fact]
    public async Task AddingFolderWithoutRecognizedManifestUsesTruthfulUnknownType()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var projectPath = Path.Combine(directory, "Unidentified");
            Directory.CreateDirectory(projectPath);
            var history = new LocalProjectHistoryStore(Path.Combine(directory, "history.db"));
            var viewModel = new MainWindowViewModel(
                CreateCatalog(),
                null,
                new FakeProjectGenerationService(),
                projectHistoryStore: history);
            await viewModel.ProjectsScreen.LoadProjectHistoryAsync();
            viewModel.ExistingProjectFolderSelectionRequested += () => Task.FromResult<string?>(projectPath);

            await viewModel.ProjectsScreen.AddExistingFolderCommand.ExecuteAsync(null);

            var imported = Assert.Single(await history.LoadAsync(null));
            Assert.Equal(ProjectsScreenViewModel.ExistingFolderUnknownTemplateId, imported.TemplateId);
            Assert.False(viewModel.ProjectsScreen.CanReuseSelectedProject);
            Assert.Contains("aucun modèle FrameForge", viewModel.ProjectsScreen.SelectedProjectUnavailableMessage,
                StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            TestCleanup.DeleteDirectory(directory);
        }
    }

    [Fact]
    public async Task HomeRecentProjectsShowStackBranchDateAndLiveRepositoryState()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var projectPath = Path.Combine(directory, "Demo project");
            Directory.CreateDirectory(projectPath);
            var gitStartInfo = new ProcessStartInfo
            {
                FileName = "git",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            gitStartInfo.ArgumentList.Add("init");
            gitStartInfo.ArgumentList.Add(projectPath);
            using (var git = Process.Start(gitStartInfo))
            {
                Assert.NotNull(git);
                await git.WaitForExitAsync();
                Assert.Equal(0, git.ExitCode);
            }

            var project = new RecentProject(
                "DemoApi", "asp-net-core", projectPath, DateTimeOffset.UtcNow);
            var historyPath = Path.Combine(directory, "history.db");
            var history = new LocalProjectHistoryStore(historyPath);
            await history.LoadAsync([]);
            await history.RecordAsync(project);
            var viewModel = new MainWindowViewModel(
                CreateCatalog(), null, new FakeProjectGenerationService(),
                projectHistoryStore: new LocalProjectHistoryStore(historyPath));

            await viewModel.ProjectsScreen.LoadProjectHistoryAsync();
            await viewModel.HomeScreen.RecentProjectStatusRefresh;

            var card = Assert.Single(viewModel.HomeScreen.RecentProjectCards);
            Assert.Equal("ASP.NET Core · C#", card.StackLabel);
            Assert.False(string.IsNullOrWhiteSpace(card.BranchLabel));
            Assert.NotEqual("Sans dépôt Git", card.BranchLabel);
            Assert.Equal("Dépôt Git présent", card.StateLabel);
            Assert.True(card.CanOpen);
            Assert.Equal(project.GeneratedAt.ToLocalTime().ToString("g"), card.GeneratedAtLabel);

            await File.WriteAllTextAsync(Path.Combine(projectPath, "modified.txt"), "state");
            await card.RefreshRepositoryStatusAsync();
            Assert.Equal("Dépôt Git présent", card.StateLabel);

            TestCleanup.DeleteDirectory(projectPath);
            await card.RefreshRepositoryStatusAsync();
            Assert.Equal("Dossier manquant", card.StateLabel);
            Assert.False(card.CanOpen);
        }
        finally
        {
            TestCleanup.DeleteDirectory(directory);
        }
    }

    [Fact]
    public async Task SavedTemplateQuickStartAppliesItsValidatedModulesToTheGenerationPlan()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var preset = new ProjectTemplatePreset(
                ProjectTemplatePreset.CurrentSchemaVersion,
                "postgres-api",
                "API avec PostgreSQL",
                "asp-net-core",
                "1.0.0",
                ["db"]);
            var templateStore = new LocalProjectTemplateStore(Path.Combine(directory, "templates"));
            templateStore.Save(preset);
            var viewModel = new MainWindowViewModel(
                CreateCatalog(),
                null,
                new FakeProjectGenerationService(),
                projectTemplateStore: templateStore);

            var savedPreset = Assert.Single(viewModel.HomeScreen.SavedProjectTemplates);
            Assert.Equal(preset.Id, savedPreset.Id);
            viewModel.UseSavedProjectTemplateCommand.Execute(savedPreset);

            Assert.True(viewModel.IsNewProjectPage);
            Assert.Equal("asp-net-core", viewModel.NewProjectScreen.SelectedTemplate?.Framework.Id);
            Assert.Equal(preset.Name, viewModel.NewProjectScreen.SelectedPresetName);
            Assert.Equal(["db"], viewModel.NewProjectScreen.SelectedModuleIds);

            var outputDirectory = Path.Combine(directory, "output");
            Directory.CreateDirectory(outputDirectory);
            viewModel.NewProjectScreen.NewProjectName = "PresetApi";
            viewModel.NewProjectScreen.OutputDirectory = outputDirectory;
            await viewModel.NewProjectScreen.PreviewProjectPlanCommand.ExecuteAsync(null);

            Assert.Contains("Modules :", viewModel.NewProjectScreen.PlanPreviewText, StringComparison.Ordinal);
            Assert.Contains("Sélectionné explicitement.", viewModel.NewProjectScreen.PlanPreviewText, StringComparison.Ordinal);

            viewModel.NewProjectScreen.SelectedTemplate = viewModel.CatalogScreen.FilteredFrameworks
                .Single(framework => framework.Framework.Id == "react");
            Assert.Empty(viewModel.NewProjectScreen.SelectedModuleIds);
            Assert.False(viewModel.NewProjectScreen.HasSelectedPreset);
        }
        finally
        {
            TestCleanup.DeleteDirectory(directory);
        }
    }

    [Theory]
    [InlineData("Accueil")]
    [InlineData("Projets")]
    [InlineData("Services")]
    [InlineData("Décrire un projet")]
    [InlineData("Catalogue")]
    [InlineData("Comparer")]
    [InlineData("Nouveau projet")]
    [InlineData("Nouveau framework")]
    public void PaletteExecutesNavigationAndCloses(string page)
    {
        var viewModel = CreateViewModel();
        viewModel.OpenPaletteCommand.Execute(null);
        var entry = viewModel.FilteredPaletteEntries.Single(item => item.Label == $"Ouvrir : {page}");

        viewModel.ExecutePaletteEntryCommand.Execute(entry);

        Assert.Equal(page, viewModel.CurrentPage);
        Assert.False(viewModel.IsPaletteOpen);
    }

    [Fact]
    public void ServicesNavigationRefreshesAndParticipatesInHistory()
    {
        var lifecycle = new UiTestApplication.IsolatedServices();
        var viewModel = new MainWindowViewModel(CreateCatalog(), null, new FakeProjectGenerationService(),
            containerServiceLifecycle: lifecycle);
        var changes = new List<string?>();
        viewModel.PropertyChanged += (_, args) => changes.Add(args.PropertyName);

        viewModel.NavigateToServicesCommand.Execute(null);

        Assert.True(viewModel.IsServicesPage);
        Assert.True(viewModel.ServicesScreen.IsActive);
        Assert.Equal("Mon poste", viewModel.CurrentPageSection);
        Assert.Contains(nameof(viewModel.IsServicesPage), changes);
        Assert.Equal(1, lifecycle.Reads);
        Assert.Equal(3, viewModel.ServicesScreen.Services.Count);
        viewModel.NavigateBackCommand.Execute(null);
        Assert.False(viewModel.ServicesScreen.IsActive);
        viewModel.NavigateForwardCommand.Execute(null);
        Assert.True(viewModel.IsServicesPage);
        Assert.Equal(2, lifecycle.Reads);
    }

    [Fact]
    public void PaletteExecutesThemeFrameworkAndProjectCommands()
    {
        var viewModel = CreateViewModel();
        viewModel.OpenPaletteCommand.Execute(null);
        viewModel.ExecutePaletteEntryCommand.Execute(
            viewModel.FilteredPaletteEntries.Single(item => item.Label == "Thème : Clair"));
        Assert.Equal("Clair", viewModel.SelectedTheme);
        Assert.False(viewModel.IsPaletteOpen);

        viewModel.OpenPaletteCommand.Execute(null);
        viewModel.ExecutePaletteEntryCommand.Execute(
            viewModel.FilteredPaletteEntries.Single(item => item.Label == "Détail : React"));
        Assert.True(viewModel.IsDetailPage);
        Assert.Equal("react", viewModel.SelectedFramework?.Framework.Id);
        Assert.Equal("Travailler", viewModel.CurrentPageSection);
        Assert.False(viewModel.IsPaletteOpen);

        viewModel.OpenPaletteCommand.Execute(null);
        viewModel.ExecutePaletteEntryCommand.Execute(
            viewModel.FilteredPaletteEntries.Single(item => item.Label == "Créer : React"));
        Assert.True(viewModel.IsNewProjectPage);
        Assert.Equal("react", viewModel.NewProjectScreen.SelectedTemplate?.Framework.Id);
        Assert.Equal("Travailler", viewModel.CurrentPageSection);
        Assert.False(viewModel.IsPaletteOpen);
        viewModel.NavigateBackCommand.Execute(null);
        Assert.True(viewModel.IsDetailPage);
    }

    [Fact]
    public void ThemePaletteCommandOpensThePaletteFilteredToThemeOptions()
    {
        var viewModel = CreateViewModel();

        viewModel.OpenThemePaletteCommand.Execute(null);

        Assert.True(viewModel.IsPaletteOpen);
        Assert.Equal("Thème", viewModel.PaletteQuery);
        Assert.Equal(viewModel.ThemeOptions.Count, viewModel.FilteredPaletteEntries.Count);
        Assert.All(viewModel.FilteredPaletteEntries, entry => Assert.Equal("Thème", entry.Kind));
    }

    [Fact]
    public void PaletteOffersReferenceDetailsButNotUnsupportedProjectCreation()
    {
        const string json = """
            [{
              "id": "reference",
              "name": "Reference Framework",
              "language": "C#",
              "category": "Web",
              "description": "Reference only",
              "documentationUrl": "https://example.com/",
              "creationCommand": "example",
              "supportLevel": "reference"
            }]
            """;
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        var viewModel = new MainWindowViewModel(
            FrameworkCatalog.Load(stream), null, new FakeProjectGenerationService());
        viewModel.OpenPaletteCommand.Execute(null);
        viewModel.PaletteQuery = "reference";

        var entry = Assert.Single(viewModel.FilteredPaletteEntries);
        Assert.Equal("Détail : Reference Framework", entry.Label);
        viewModel.ExecutePaletteEntryCommand.Execute(entry);
        Assert.True(viewModel.IsDetailPage);
        Assert.False(viewModel.IsPaletteOpen);
    }

    [Fact]
    public void PaletteWithMissingCatalogOffersOnlyAvailablePagesAndThemes()
    {
        var viewModel = new MainWindowViewModel(null, "unavailable", new FakeProjectGenerationService());
        viewModel.OpenPaletteCommand.Execute(null);
        var entry = viewModel.FilteredPaletteEntries.Single(item => item.Label == "Ouvrir : Accueil");
        Assert.Contains(viewModel.FilteredPaletteEntries, item => item.Label == "Ouvrir : Projets");
        Assert.DoesNotContain(viewModel.FilteredPaletteEntries, item =>
            item.Label is "Ouvrir : Décrire un projet"
                or "Ouvrir : Catalogue"
                or "Ouvrir : Comparer"
                or "Ouvrir : Nouveau projet");
        Assert.Equal(
            viewModel.ThemeOptions.Count,
            viewModel.FilteredPaletteEntries.Count(item => item.Kind == "Thème"));
        Assert.DoesNotContain(viewModel.FilteredPaletteEntries, item => item.Kind is "Framework" or "Projet");
        viewModel.PaletteQuery = "nothing";
        viewModel.ExecutePaletteEntryCommand.Execute(entry);
        Assert.True(viewModel.IsPaletteOpen);
        Assert.True(viewModel.IsHomePage);
        viewModel.ClosePaletteCommand.Execute(null);
        Assert.False(viewModel.IsPaletteOpen);
    }

    [Fact]
    public void SearchQuery_UpdatesFilteredFrameworksAndEmptyState()
    {
        var viewModel = CreateViewModel();

        Assert.Equal(2, viewModel.CatalogScreen.FilteredFrameworks.Count);
        Assert.False(viewModel.CatalogScreen.HasNoSearchResults);

        viewModel.CatalogScreen.SearchQuery = "unknown";

        Assert.Empty(viewModel.CatalogScreen.FilteredFrameworks);
        Assert.True(viewModel.CatalogScreen.HasNoSearchResults);

        viewModel.CatalogScreen.SearchQuery = "react";

        Assert.Single(viewModel.CatalogScreen.FilteredFrameworks);
        Assert.False(viewModel.CatalogScreen.HasNoSearchResults);
    }

    [Fact]
    public void CatalogFrameworkCardsHaveStableDistinctVisualIdentities()
    {
        var viewModel = CreateViewModel();
        var aspNet = viewModel.CatalogScreen.FilteredFrameworks
            .Single(framework => framework.Framework.Id == "asp-net-core");
        var react = viewModel.CatalogScreen.FilteredFrameworks
            .Single(framework => framework.Framework.Id == "react");

        Assert.Equal("AC", aspNet.VisualMark);
        Assert.Equal("R", react.VisualMark);
        Assert.NotEqual(aspNet.AccentColor, react.AccentColor);
        Assert.Equal(aspNet.AccentColor, FrameworkCardViewModel.From(aspNet.Framework).AccentColor);
    }

    [Fact]
    public void CategoryLanguageAndSearchFiltersCanBeCombined()
    {
        var viewModel = CreateViewModel();

        viewModel.CatalogScreen.SelectedCategory = "Web";

        Assert.Equal("Web", viewModel.CatalogScreen.SelectedCategory);
        Assert.Equal("Catégorie : Web", Assert.Single(viewModel.CatalogScreen.ActiveFilters).Label);
        Assert.Equal("React", Assert.Single(viewModel.CatalogScreen.FilteredFrameworks).Framework.Name);

        viewModel.CatalogScreen.SelectedLanguage = "C#";

        Assert.Equal(2, viewModel.CatalogScreen.ActiveFilters.Count);
        Assert.Empty(viewModel.CatalogScreen.FilteredFrameworks);
        Assert.True(viewModel.CatalogScreen.HasNoSearchResults);

        viewModel.CatalogScreen.SelectedCategory = "Toutes";
        viewModel.CatalogScreen.SearchQuery = "asp-net-core";

        Assert.Equal("ASP.NET Core", Assert.Single(viewModel.CatalogScreen.FilteredFrameworks).Framework.Name);
        Assert.False(viewModel.CatalogScreen.HasNoSearchResults);
    }

    [Fact]
    public async Task FavoritesCanBeMarkedAndUsedAsAFilter()
    {
        var viewModel = CreateViewModel();
        var react = viewModel.CatalogScreen.FilteredFrameworks.Single(framework => framework.Framework.Id == "react");

        await viewModel.ToggleFavoriteCommand.ExecuteAsync(react);

        Assert.Equal(1, viewModel.FavoriteCount);
        Assert.Equal(1, viewModel.HomeScreen.FavoriteCount);
        Assert.Contains(viewModel.CatalogScreen.FilteredFrameworks, framework =>
            framework.Framework.Id == "react" && framework.IsFavorite);

        viewModel.CatalogScreen.ToggleFavoritesOnlyCommand.Execute(null);

        Assert.True(viewModel.CatalogScreen.ShowFavoritesOnly);
        Assert.Equal("react", Assert.Single(viewModel.CatalogScreen.FilteredFrameworks).Framework.Id);

        viewModel.CatalogScreen.SelectedCategory = "Web API";

        Assert.Empty(viewModel.CatalogScreen.FilteredFrameworks);
        Assert.True(viewModel.CatalogScreen.HasNoSearchResults);
    }

    [Fact]
    public async Task SortingIsStableAndComposesWithFiltersAndFavorites()
    {
        const string json = """
            [
              {"id":"zulu","name":"Zulu","language":"C#","category":"Web","description":"web","documentationUrl":"https://example.com/","creationCommand":"example","supportLevel":"reference"},
              {"id":"alpha-first","name":"Alpha","language":"C#","category":"Web","description":"web","documentationUrl":"https://example.com/","creationCommand":"example","supportLevel":"reference"},
              {"id":"alpha-second","name":"alpha","language":"C#","category":"Web","description":"web","documentationUrl":"https://example.com/","creationCommand":"example","supportLevel":"reference"},
              {"id":"other","name":"Beta","language":"Python","category":"Data","description":"data","documentationUrl":"https://example.com/","creationCommand":"example","supportLevel":"reference"}
            ]
            """;
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        var viewModel = new MainWindowViewModel(
            FrameworkCatalog.Load(stream), null, new FakeProjectGenerationService());

        viewModel.CatalogScreen.SelectedCatalogSort = "Nom : A à Z";
        Assert.Equal(["alpha-first", "alpha-second", "other", "zulu"],
            viewModel.CatalogScreen.FilteredFrameworks.Select(card => card.Framework.Id));

        viewModel.CatalogScreen.SelectedCatalogSort = "Nom : Z à A";
        Assert.Equal(["zulu", "other", "alpha-first", "alpha-second"],
            viewModel.CatalogScreen.FilteredFrameworks.Select(card => card.Framework.Id));

        await viewModel.ToggleFavoriteCommand.ExecuteAsync(viewModel.CatalogScreen.FilteredFrameworks.Single(card => card.Framework.Id == "zulu"));
        await viewModel.ToggleFavoriteCommand.ExecuteAsync(viewModel.CatalogScreen.FilteredFrameworks.Single(card => card.Framework.Id == "alpha-first"));
        viewModel.CatalogScreen.SearchQuery = "web";
        viewModel.CatalogScreen.SelectedCategory = "Web";
        viewModel.CatalogScreen.SelectedLanguage = "C#";
        viewModel.CatalogScreen.ShowFavoritesOnly = true;
        Assert.Equal(["zulu", "alpha-first"], viewModel.CatalogScreen.FilteredFrameworks.Select(card => card.Framework.Id));

        viewModel.CatalogScreen.SelectedCatalogSort = "Nom : A à Z";
        Assert.Equal(["alpha-first", "zulu"], viewModel.CatalogScreen.FilteredFrameworks.Select(card => card.Framework.Id));
        viewModel.CatalogScreen.SelectedLanguage = "Python";
        Assert.True(viewModel.CatalogScreen.HasNoSearchResults);
        viewModel.CatalogScreen.ResetCatalogFiltersCommand.Execute(null);
        Assert.Equal("Nom : A à Z", viewModel.CatalogScreen.SelectedCatalogSort);
        Assert.Equal(["alpha-first", "alpha-second", "other", "zulu"],
            viewModel.CatalogScreen.FilteredFrameworks.Select(card => card.Framework.Id));

        viewModel.CatalogScreen.SelectedCatalogSort = "Ordre du catalogue";
        Assert.Equal(["zulu", "alpha-first", "alpha-second", "other"],
            viewModel.CatalogScreen.FilteredFrameworks.Select(card => card.Framework.Id));
    }

    [Fact]
    public void CatalogLanguageFilterSplitsCombinedLanguagesIntoUniqueOptions()
    {
        const string json = """
            [
              {"id":"a","name":"A","language":"Python, JavaScript","category":"Web","description":"a","documentationUrl":"https://example.com/","creationCommand":"example","supportLevel":"reference"},
              {"id":"b","name":"B","language":"JavaScript","category":"Web","description":"b","documentationUrl":"https://example.com/","creationCommand":"example","supportLevel":"reference"},
              {"id":"c","name":"C","language":"Rust","category":"CLI","description":"c","documentationUrl":"https://example.com/","creationCommand":"example","supportLevel":"reference"}
            ]
            """;
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        var viewModel = new MainWindowViewModel(
            FrameworkCatalog.Load(stream), null, new FakeProjectGenerationService());

        Assert.Equal(["Tous", "JavaScript", "Python", "Rust"], viewModel.CatalogScreen.LanguageOptions);
        viewModel.CatalogScreen.SelectedLanguage = "JavaScript";
        Assert.Equal(["a", "b"], viewModel.CatalogScreen.FilteredFrameworks.Select(card => card.Framework.Id));
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(12, 1, 12)]
    [InlineData(24, 2, 12)]
    [InlineData(25, 3, 1)]
    public void CatalogPaginationRespectsBoundariesAndCounts(int count, int pages, int lastPageSize)
    {
        var viewModel = CreatePaginatedViewModel(count);

        Assert.Equal(count, viewModel.CatalogScreen.CatalogResultCount);
        Assert.Equal(count, viewModel.CatalogScreen.FilteredFrameworks.Count);
        Assert.Equal(pages, viewModel.CatalogScreen.CatalogPageCount);
        Assert.Equal(Enumerable.Range(1, pages), viewModel.CatalogScreen.CatalogPages.Select(page => page.PageNumber));
        if (pages > 0)
        {
            Assert.True(viewModel.CatalogScreen.CatalogPages[0].IsCurrent);
        }
        Assert.Equal(Math.Min(12, count), viewModel.CatalogScreen.PagedFrameworks.Count);
        var seenIds = viewModel.CatalogScreen.PagedFrameworks.Select(card => card.Framework.Id).ToList();
        Assert.False(viewModel.CatalogScreen.PreviousCatalogPageCommand.CanExecute(null));
        viewModel.CatalogScreen.PreviousCatalogPageCommand.Execute(null);
        Assert.Equal(1, viewModel.CatalogScreen.CatalogPageNumber);

        while (viewModel.CatalogScreen.NextCatalogPageCommand.CanExecute(null))
        {
            viewModel.CatalogScreen.NextCatalogPageCommand.Execute(null);
            seenIds.AddRange(viewModel.CatalogScreen.PagedFrameworks.Select(card => card.Framework.Id));
        }

        Assert.Equal(viewModel.CatalogScreen.FilteredFrameworks.Select(card => card.Framework.Id), seenIds);
        Assert.Equal(Math.Max(1, pages), viewModel.CatalogScreen.CatalogPageNumber);
        Assert.Equal(lastPageSize, viewModel.CatalogScreen.PagedFrameworks.Count);
        Assert.False(viewModel.CatalogScreen.HasNoSearchResults);
        Assert.False(viewModel.CatalogScreen.NextCatalogPageCommand.CanExecute(null));
        viewModel.CatalogScreen.NextCatalogPageCommand.Execute(null);
        Assert.Equal(Math.Max(1, pages), viewModel.CatalogScreen.CatalogPageNumber);
        if (pages > 1)
        {
            viewModel.CatalogScreen.PreviousCatalogPageCommand.Execute(null);
            Assert.Equal(pages - 1, viewModel.CatalogScreen.CatalogPageNumber);
            Assert.Equal(
                pages - 1,
                viewModel.CatalogScreen.CatalogPages.Single(page => page.IsCurrent).PageNumber);
            Assert.False(viewModel.CatalogScreen.CatalogPages.Single(page => page.PageNumber == pages).IsCurrent);
            Assert.Equal(12, viewModel.CatalogScreen.PagedFrameworks.Count);
            viewModel.CatalogScreen.GoToCatalogPageCommand.Execute(viewModel.CatalogScreen.CatalogPages[^1]);
            Assert.Equal(pages, viewModel.CatalogScreen.CatalogPageNumber);
            Assert.Equal(lastPageSize, viewModel.CatalogScreen.PagedFrameworks.Count);
        }
    }

    [Fact]
    public void LargeCatalogKeepsPageControlsBoundedAndFirstAndLastReachable()
    {
        var catalog = CreatePaginatedViewModel(240).CatalogScreen;
        Assert.Equal(20, catalog.CatalogPageCount);
        Assert.Equal([1, 2, 3, 20], catalog.CatalogPages.Select(page => page.PageNumber));
        catalog.GoToCatalogPageCommand.Execute(catalog.CatalogPages[^1]);
        Assert.Equal(20, catalog.CatalogPageNumber);
        Assert.Equal([1, 18, 19, 20], catalog.CatalogPages.Select(page => page.PageNumber));
        catalog.GoToCatalogPageCommand.Execute(catalog.CatalogPages[0]);
        for (var index = 0; index < 9; index++)
        {
            catalog.NextCatalogPageCommand.Execute(null);
        }

        Assert.Equal([1, 8, 9, 10, 11, 12, 20], catalog.CatalogPages.Select(page => page.PageNumber));
    }

    [Theory]
    [InlineData("search")]
    [InlineData("category")]
    [InlineData("language")]
    [InlineData("favorites")]
    [InlineData("sort")]
    public void ChangingCatalogCriteriaResetsLaterPage(string criterion)
    {
        var viewModel = CreatePaginatedViewModel(25);
        viewModel.CatalogScreen.NextCatalogPageCommand.Execute(null);
        viewModel.CatalogScreen.NextCatalogPageCommand.Execute(null);

        switch (criterion)
        {
            case "search": viewModel.CatalogScreen.SearchQuery = "Framework 00"; break;
            case "category": viewModel.CatalogScreen.SelectedCategory = "Web"; break;
            case "language": viewModel.CatalogScreen.SelectedLanguage = "C#"; break;
            case "favorites": viewModel.CatalogScreen.ShowFavoritesOnly = true; break;
            case "sort": viewModel.CatalogScreen.SelectedCatalogSort = "Nom : Z à A"; break;
        }

        Assert.Equal(1, viewModel.CatalogScreen.CatalogPageNumber);
        Assert.Equal(Math.Min(12, viewModel.CatalogScreen.CatalogResultCount), viewModel.CatalogScreen.PagedFrameworks.Count);
        Assert.False(viewModel.CatalogScreen.PreviousCatalogPageCommand.CanExecute(null));
        Assert.Equal(viewModel.CatalogScreen.CatalogResultCount == 0, viewModel.CatalogScreen.HasNoSearchResults);
        Assert.Contains($"{viewModel.CatalogScreen.CatalogResultCount} résultat", viewModel.CatalogScreen.CatalogPageStatus);
    }

    [Fact]
    public async Task RemovingFavoriteClampsPageAndPreservesLayoutAndNavigation()
    {
        var viewModel = CreatePaginatedViewModel(25, 13);
        viewModel.CatalogScreen.ShowFavoritesOnly = true;
        viewModel.NavigateToCatalogCommand.Execute(null);
        viewModel.CatalogScreen.NextCatalogPageCommand.Execute(null);
        var lastFavorite = Assert.Single(viewModel.CatalogScreen.PagedFrameworks);
        viewModel.OpenFrameworkDetailsCommand.Execute(lastFavorite);
        viewModel.NavigateBackCommand.Execute(null);
        Assert.True(viewModel.IsCatalogPage);
        Assert.Equal(2, viewModel.CatalogScreen.CatalogPageNumber);

        await viewModel.ToggleFavoriteCommand.ExecuteAsync(lastFavorite);

        Assert.Equal(12, viewModel.CatalogScreen.CatalogResultCount);
        Assert.Equal(1, viewModel.CatalogScreen.CatalogPageCount);
        Assert.Equal(1, viewModel.CatalogScreen.CatalogPageNumber);
        Assert.Equal(12, viewModel.CatalogScreen.PagedFrameworks.Count);
        Assert.False(viewModel.CatalogScreen.HasNoSearchResults);
    }

    [Fact]
    public void CatalogPaneFollowsTheListAndComparisonBarCountsSelections()
    {
        var viewModel = CreateViewModel();
        var catalog = viewModel.CatalogScreen;
        Assert.True(catalog.HasPaneFramework);
        Assert.Equal(catalog.PagedFrameworks[0].Framework.Id, catalog.PaneFramework!.Framework.Id);

        catalog.SearchQuery = "react";
        Assert.Equal("react", catalog.PaneFramework!.Framework.Id);
        Assert.Equal("Recherche : react", Assert.Single(catalog.ActiveFilters).Label);
        catalog.ActiveFilters[0].RemoveCommand.Execute(null);
        Assert.Empty(catalog.ActiveFilters);
        Assert.False(catalog.HasActiveFilters);

        var compare = viewModel.CompareScreen;
        Assert.False(compare.HasComparisons);
        Assert.Equal("Ajouter à la comparaison", catalog.PaneComparisonLabel);
        compare.ToggleComparisonCommand.Execute(catalog.PaneFramework);
        Assert.Equal("Retirer de la comparaison", catalog.PaneComparisonLabel);
        Assert.True(compare.HasComparisons);
        Assert.False(compare.CanOpenComparison);
        compare.ToggleComparisonCommand.Execute(catalog.PagedFrameworks.First(card => card.Framework.Id != "react"));
        Assert.True(compare.CanOpenComparison);
        Assert.Contains(", ", compare.ComparisonSummary, StringComparison.Ordinal);
        compare.ClearComparisonCommand.Execute(null);
        Assert.False(compare.HasComparisons);
        Assert.Equal("Ajouter à la comparaison", catalog.PaneComparisonLabel);
    }

    [Fact]
    public void SelectingFramework_OpensDetailAndBackCommandReturnsToCatalog()
    {
        var viewModel = CreateViewModel();
        viewModel.SelectedFramework = viewModel.CatalogScreen.FilteredFrameworks[0];

        Assert.True(viewModel.IsDetailPage);

        viewModel.NavigateBackToCatalogCommand.Execute(null);

        Assert.True(viewModel.IsCatalogPage);
        Assert.Null(viewModel.SelectedFramework);
    }

    [Fact]
    public void NavigationHistoryRestoresCatalogAndDetailPages()
    {
        var viewModel = CreateViewModel();
        viewModel.NavigateToCatalogCommand.Execute(null);
        viewModel.SelectedFramework = viewModel.CatalogScreen.FilteredFrameworks
            .Single(framework => framework.Framework.Id == "react");

        Assert.True(viewModel.IsDetailPage);
        Assert.True(viewModel.CanNavigateBack);
        Assert.False(viewModel.CanNavigateForward);

        viewModel.NavigateBackCommand.Execute(null);

        Assert.True(viewModel.IsCatalogPage);
        Assert.Null(viewModel.SelectedFramework);
        Assert.True(viewModel.CanNavigateForward);

        viewModel.NavigateForwardCommand.Execute(null);

        Assert.True(viewModel.IsDetailPage);
        Assert.Equal("react", viewModel.SelectedFramework?.Framework.Id);
        Assert.True(viewModel.CanNavigateBack);
        Assert.False(viewModel.CanNavigateForward);
    }

    [Fact]
    public void FrameworkCardsCanOpenDetailsAndBeCompared()
    {
        var viewModel = CreateViewModel();
        viewModel.NavigateToCatalogCommand.Execute(null);
        var react = viewModel.CatalogScreen.FilteredFrameworks.Single(framework => framework.Framework.Id == "react");

        viewModel.CompareScreen.ToggleComparisonCommand.Execute(react);
        Assert.Equal(1, viewModel.CompareScreen.CompareCount);
        var comparedFramework = Assert.Single(viewModel.CompareScreen.ComparedFrameworks);
        Assert.Equal("react", comparedFramework.Framework.Id);
        Assert.Equal(["Applications web interactives"], comparedFramework.Framework.UseCases);
        Assert.Equal(["Interface déclarative"], comparedFramework.Framework.Strengths);
        Assert.Equal(["Nécessite une chaîne JavaScript"], comparedFramework.Framework.Limitations);

        viewModel.NavigateToCompareCommand.Execute(null);
        Assert.True(viewModel.IsComparePage);

        viewModel.CompareScreen.ToggleComparisonCommand.Execute(react);
        Assert.True(viewModel.CompareScreen.HasNoComparisons);
        Assert.Empty(viewModel.CompareScreen.ComparedFrameworks);

        viewModel.NavigateToCatalogCommand.Execute(null);
        viewModel.OpenFrameworkDetailsCommand.Execute(react);
        Assert.True(viewModel.IsDetailPage);
        Assert.Equal("React", viewModel.FrameworkDetailScreen.SelectedFrameworkName);
        Assert.Equal(["Applications web interactives"], viewModel.FrameworkDetailScreen.SelectedFrameworkUseCases);
        Assert.Equal(["Interface déclarative"], viewModel.FrameworkDetailScreen.SelectedFrameworkStrengths);
        Assert.Equal(["Nécessite une chaîne JavaScript"], viewModel.FrameworkDetailScreen.SelectedFrameworkLimitations);
        Assert.True(viewModel.FrameworkDetailScreen.HasSelectedFrameworkUseCases);
    }

    [Fact]
    public void NewProjectWizardNavigatesThroughFourValidatedSteps()
    {
        var viewModel = CreateViewModel();
        var wizard = viewModel.NewProjectScreen;

        Assert.Equal(1, wizard.CurrentWizardStep);
        Assert.Equal(4, wizard.WizardSteps.Length);
        Assert.False(wizard.CanGoToNextWizardStep);

        wizard.NewProjectName = "WizardProject";
        Assert.True(wizard.CanGoToNextWizardStep);
        wizard.GoToNextWizardStepCommand.Execute(null);
        Assert.Equal(2, wizard.CurrentWizardStep);

        wizard.GoToNextWizardStepCommand.Execute(null);
        Assert.Equal(3, wizard.CurrentWizardStep);

        wizard.OutputDirectory = Path.GetTempPath();
        Assert.True(wizard.CanGoToNextWizardStep);
        wizard.GoToNextWizardStepCommand.Execute(null);
        Assert.Equal(4, wizard.CurrentWizardStep);
        Assert.False(wizard.CanGoToNextWizardStep);

        wizard.GoToPreviousWizardStepCommand.Execute(null);
        Assert.Equal(3, wizard.CurrentWizardStep);
        Assert.Equal(2, wizard.WizardSteps.Count(step => step.IsComplete));
    }

    [Fact]
    public void NewProjectWizardSearchesAndSelectsFrameworksFromTheCatalog()
    {
        var wizard = CreateViewModel().NewProjectScreen;
        wizard.FrameworkSearchQuery = "typescript";

        var option = Assert.Single(wizard.FrameworkSearchResults);
        Assert.Equal("react", option.Framework.Framework.Id);

        wizard.SelectFrameworkCommand.Execute(option);

        Assert.Equal("react", wizard.SelectedTemplate?.Framework.Id);
        Assert.True(Assert.Single(wizard.FrameworkSearchResults).IsSelected);

        wizard.FrameworkSearchQuery = "framework-inconnu";
        Assert.Empty(wizard.FrameworkSearchResults);
        Assert.True(wizard.HasNoFrameworkSearchResults);
        Assert.Equal("react", wizard.SelectedTemplate?.Framework.Id);
    }

    [Fact]
    public void NewProjectWizardSelectsSupportedModulesAndReflectsThemInThePlan()
    {
        var wizard = CreateViewModel().NewProjectScreen;
        var databaseModule = wizard.ModuleOptions.Single(option => option.Module.Id == "db");

        wizard.ToggleModuleCommand.Execute(databaseModule);

        Assert.Equal(["db"], wizard.SelectedModuleIds);
        Assert.True(Assert.Single(wizard.ModuleOptions, option => option.Module.Id == "db").IsRequested);
        Assert.Empty(wizard.ModuleResolutionIssues);
        Assert.Contains(
            "db",
            ProjectGenerationPlanner.CreatePlan(
                "asp-net-core",
                "WizardProject",
                Path.Combine(Path.GetTempPath(), "FrameForgeWizardPlan"),
                requestedModuleIds: wizard.SelectedModuleIds).Modules
                .Select(module => module.Definition.Id));

        wizard.ToggleModuleCommand.Execute(databaseModule);

        Assert.Empty(wizard.SelectedModuleIds);
        Assert.False(wizard.HasResolvedModules);
    }

    [Fact]
    public async Task NewProjectWizardUsesSelectedLocalDirectoryAndRecipeManager()
    {
        var viewModel = CreateViewModel();
        const string outputDirectory = "/tmp/frameforge-wizard-destination";
        viewModel.OutputDirectorySelectionRequested += () => Task.FromResult<string?>(outputDirectory);

        await viewModel.NewProjectScreen.ChooseOutputDirectoryCommand.ExecuteAsync(null);

        Assert.Equal(outputDirectory, viewModel.NewProjectScreen.OutputDirectory);
        Assert.Equal(
            "Gestionnaire imposé par la recette : dotnet.",
            viewModel.NewProjectScreen.SelectedTemplateManagerDescription);
    }

    [Fact]
    public async Task NewProjectWizardFormatsAnEquivalentCliCommandWithModuleAndQuotedPath()
    {
        var directory = CreateTemporaryDirectory();
        var outputDirectory = Path.Combine(directory, "sortie avec espace");
        Directory.CreateDirectory(outputDirectory);
        try
        {
            var wizard = CreateViewModel().NewProjectScreen;
            wizard.NewProjectName = "WizardCommand";
            wizard.OutputDirectory = outputDirectory;
            wizard.ToggleModuleCommand.Execute(
                wizard.ModuleOptions.Single(option => option.Module.Id == "db"));

            await wizard.PreviewProjectPlanCommand.ExecuteAsync(null);

            Assert.True(wizard.HasEquivalentCliCommand);
            Assert.Equal(
                $"frameforge new WizardCommand --template asp-net-core --dir '{outputDirectory}' --with db --architecture minimal --yes",
                wizard.EquivalentCliCommand);

            wizard.NewProjectName = "ChangedCommand";

            Assert.False(wizard.HasEquivalentCliCommand);
        }
        finally
        {
            TestCleanup.DeleteDirectory(directory);
        }
    }

    [Fact]
    public async Task NewProjectWizardOptionsInvalidateReviewedPlanAndMatchCli()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var wizard = CreateViewModel().NewProjectScreen;
            wizard.NewProjectName = "WizardOptions";
            wizard.OutputDirectory = directory;
            wizard.SelectedArchitecture = wizard.ArchitectureOptions.Single(option => option.Id == "controllers");
            wizard.InitializeGit = true;
            wizard.IncludeMitLicense = true;
            wizard.CopyrightHolder = "Équipe Exemple";
            wizard.CopyrightYear = "2026";
            await wizard.PreviewProjectPlanCommand.ExecuteAsync(null);

            Assert.True(wizard.HasPlanPreview);
            Assert.Contains("--architecture controllers", wizard.EquivalentCliCommand, StringComparison.Ordinal);
            Assert.Contains("--license MIT", wizard.EquivalentCliCommand, StringComparison.Ordinal);
            Assert.Contains("--init-git", wizard.EquivalentCliCommand, StringComparison.Ordinal);
            wizard.IsPlanReviewed = true;
            wizard.CopyrightYear = "2027";
            Assert.False(wizard.HasPlanPreview);
            Assert.False(wizard.IsPlanReviewed);
        }
        finally
        {
            TestCleanup.DeleteDirectory(directory);
        }
    }

    [Fact]
    public async Task FrameworkDetailsExposeAndCopyOfficialAndFrameForgeCommands()
    {
        var viewModel = CreateViewModel();
        viewModel.NavigateToCatalogCommand.Execute(null);
        var react = viewModel.CatalogScreen.FilteredFrameworks
            .Single(framework => framework.Framework.Id == "react");
        viewModel.OpenFrameworkDetailsCommand.Execute(react);

        Assert.Equal("npm create vite", viewModel.FrameworkDetailScreen.SelectedFrameworkCreationCommand);
        Assert.Equal(
            "frameforge new MonProjet --template react --dir .",
            viewModel.FrameworkDetailScreen.SelectedFrameworkFrameForgeCommand);
        Assert.True(viewModel.FrameworkDetailScreen.HasSelectedFrameworkFrameForgeCommand);

        var copiedCommands = new List<string>();
        viewModel.ClipboardCopyRequested += text =>
        {
            copiedCommands.Add(text);
            return Task.FromResult(ClipboardCopyResult.Success);
        };
        await viewModel.CopyTextCommand.ExecuteAsync(
            viewModel.FrameworkDetailScreen.SelectedFrameworkCreationCommand);
        await viewModel.CopyTextCommand.ExecuteAsync(
            viewModel.FrameworkDetailScreen.SelectedFrameworkFrameForgeCommand);

        Assert.Equal(
            ["npm create vite", "frameforge new MonProjet --template react --dir ."],
            copiedCommands);
    }

    [Fact]
    public void FrameworkDetailsShowFilesDeclaredByTheGenerationRecipe()
    {
        var viewModel = CreateViewModel();
        viewModel.NavigateToCatalogCommand.Execute(null);
        var react = viewModel.CatalogScreen.FilteredFrameworks
            .Single(framework => framework.Framework.Id == "react");
        var expectedFiles = ProjectGenerationPlanner.CreatePlan(
            "react",
            "MonProjet",
            Path.Combine(Path.GetTempPath(), "FrameForgeDetail")).Files;

        viewModel.OpenFrameworkDetailsCommand.Execute(react);

        Assert.Equal(
            expectedFiles.Select(file => file.Path),
            viewModel.FrameworkDetailScreen.SelectedFrameworkStructure.Select(file => file.Path));
        Assert.Equal(
            "Structure déclarée par la recette intégrée, hors modules optionnels.",
            viewModel.FrameworkDetailScreen.SelectedFrameworkStructureMessage);
        Assert.True(viewModel.FrameworkDetailScreen.HasSelectedFrameworkStructure);
    }

    [Fact]
    public async Task FrameworkDetailsCanCheckRecipePrerequisitesOnTheDevice()
    {
        var viewModel = CreateViewModel();
        viewModel.NavigateToCatalogCommand.Execute(null);
        var react = viewModel.CatalogScreen.FilteredFrameworks
            .Single(framework => framework.Framework.Id == "react");
        viewModel.OpenFrameworkDetailsCommand.Execute(react);

        Assert.NotEmpty(viewModel.FrameworkDetailScreen.SelectedFrameworkPrerequisites);
        Assert.All(
            viewModel.FrameworkDetailScreen.SelectedFrameworkPrerequisites,
            prerequisite => Assert.Equal("non vérifié", prerequisite.Status));

        await viewModel.FrameworkDetailScreen.CheckSelectedFrameworkPrerequisitesCommand.ExecuteAsync(null);

        Assert.All(
            viewModel.FrameworkDetailScreen.SelectedFrameworkPrerequisites,
            prerequisite => Assert.NotEqual("non vérifié", prerequisite.Status));
        Assert.Contains("prérequis", viewModel.FrameworkDetailScreen.SelectedFrameworkPrerequisiteMessage);
    }

    [Fact]
    public void FrameworkDetailsShowCatalogAssociationsEvenWhenCatalogIsFiltered()
    {
        var viewModel = CreateViewModel();
        viewModel.NavigateToCatalogCommand.Execute(null);
        viewModel.CatalogScreen.SearchQuery = "react";
        var react = viewModel.CatalogScreen.FilteredFrameworks
            .Single(framework => framework.Framework.Id == "react");
        var reactWithAssociation = react with
        {
            Framework = react.Framework with { AssociatedFrameworkIds = ["asp-net-core"] }
        };
        viewModel.OpenFrameworkDetailsCommand.Execute(reactWithAssociation);

        var associatedFramework = Assert.Single(
            viewModel.FrameworkDetailScreen.SelectedFrameworkAssociatedFrameworks);
        Assert.Equal("asp-net-core", associatedFramework.Framework.Id);

        viewModel.FrameworkDetailScreen.OpenAssociatedFrameworkCommand.Execute(associatedFramework);

        Assert.Equal("asp-net-core", viewModel.SelectedFramework?.Framework.Id);
    }

    [Fact]
    public async Task FrameworkPreviewPanelIsSharedByCatalogAndDescriptionAndShowsCatalogMetadata()
    {
        var viewModel = CreateViewModel();
        var react = viewModel.CatalogScreen.FilteredFrameworks.Single(framework =>
            framework.Framework.Id == "react");

        viewModel.ShowFrameworkPreviewCommand.Execute(react);

        Assert.True(viewModel.FrameworkPreviewPanel.IsOpen);
        Assert.Equal("React", viewModel.FrameworkPreviewPanel.FrameworkName);
        Assert.Equal(["Applications web interactives"], viewModel.FrameworkPreviewPanel.UseCases);
        Assert.Equal(["Interface déclarative"], viewModel.FrameworkPreviewPanel.Strengths);
        Assert.Equal(["Nécessite une chaîne JavaScript"], viewModel.FrameworkPreviewPanel.Limitations);
        Assert.Equal(["Node.js"], viewModel.FrameworkPreviewPanel.Prerequisites);

        viewModel.FrameworkPreviewPanel.ClosePreviewCommand.Execute(null);

        Assert.False(viewModel.FrameworkPreviewPanel.IsOpen);
        viewModel.DescriptionScreen.ProjectDescription = "Créer une interface React pour le web";
        await viewModel.DescriptionScreen.AnalyzeDescriptionCommand.ExecuteAsync(null);
        var recommendation = Assert.Single(viewModel.DescriptionScreen.DescriptionRecommendations);
        Assert.False(string.IsNullOrWhiteSpace(recommendation.Reason));
        viewModel.ShowFrameworkPreviewCommand.Execute(recommendation.FrameworkCard);

        Assert.True(viewModel.FrameworkPreviewPanel.IsOpen);
        Assert.Equal("React", viewModel.FrameworkPreviewPanel.FrameworkName);
    }

    [Fact]
    public void FrameworkPreviewActionsOpenDetailsOrProjectAndNavigationDismissesPanel()
    {
        var viewModel = CreateViewModel();
        var react = viewModel.CatalogScreen.FilteredFrameworks.Single(framework =>
            framework.Framework.Id == "react");

        viewModel.ShowFrameworkPreviewCommand.Execute(react);
        viewModel.FrameworkPreviewPanel.OpenDetailsCommand.Execute(null);

        Assert.True(viewModel.IsDetailPage);
        Assert.False(viewModel.FrameworkPreviewPanel.IsOpen);

        viewModel.NavigateToCatalogCommand.Execute(null);
        viewModel.ShowFrameworkPreviewCommand.Execute(react);
        viewModel.FrameworkPreviewPanel.CreateProjectCommand.Execute(null);

        Assert.True(viewModel.IsNewProjectPage);
        Assert.Equal("react", viewModel.NewProjectScreen.SelectedTemplate?.Framework.Id);
        Assert.False(viewModel.FrameworkPreviewPanel.IsOpen);
    }

    [Fact]
    public void ToastNotificationsExposeSeverityAndCanBeDismissed()
    {
        var viewModel = CreateViewModel();
        var shownCount = 0;
        viewModel.ToastShown += (_, _) => shownCount++;

        viewModel.ShowToast("Projet créé avec succès.");

        Assert.True(viewModel.HasToast);
        Assert.Equal("Projet créé avec succès.", viewModel.ToastMessage);
        Assert.True(viewModel.IsSuccessToast);

        viewModel.ShowToast("Génération annulée.", ToastSeverity.Warning);

        Assert.Equal(2, shownCount);
        Assert.True(viewModel.IsWarningToast);
        Assert.False(viewModel.IsSuccessToast);

        viewModel.ClearToast();

        Assert.False(viewModel.HasToast);
        Assert.Null(viewModel.ToastMessage);
    }

    [Fact]
    public async Task CopyTextCommandCopiesThroughTheWindowAndReportsSuccessOrFailure()
    {
        var viewModel = CreateViewModel();
        string? copiedText = null;
        Func<string, Task<ClipboardCopyResult>> copyHandler = text =>
        {
            copiedText = text;
            return Task.FromResult(ClipboardCopyResult.Success);
        };
        viewModel.ClipboardCopyRequested += copyHandler;

        await viewModel.CopyTextCommand.ExecuteAsync("dotnet new webapi");

        Assert.Equal("dotnet new webapi", copiedText);
        Assert.Equal("Copié dans le presse-papiers.", viewModel.ToastMessage);
        Assert.True(viewModel.IsSuccessToast);

        viewModel.ClipboardCopyRequested -= copyHandler;
        viewModel.ClipboardCopyRequested += _ =>
            Task.FromResult(ClipboardCopyResult.Failure("accès refusé"));
        await viewModel.CopyTextCommand.ExecuteAsync("commande");

        Assert.Contains("accès refusé", viewModel.ToastMessage, StringComparison.Ordinal);
        Assert.True(viewModel.IsErrorToast);
    }

    [Fact]
    public async Task SelectThemeCommandOnlyAcceptsAvailableThemes()
    {
        var viewModel = CreateViewModel();

        await viewModel.SelectThemeCommand.ExecuteAsync("Clair");

        Assert.Equal("Clair", viewModel.SelectedTheme);

        await viewModel.SelectThemeCommand.ExecuteAsync("Inconnu");

        Assert.Equal("Clair", viewModel.SelectedTheme);
    }

    [Fact]
    public async Task ThemeAndFavoritesLoadAndPersistLocally()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var store = new LocalPreferencesStore(Path.Combine(directory, "preferences.json"));
            await store.SaveAsync(new LocalPreferences("Clair", ["react"]));
            var preferences = await store.LoadAsync();
            var viewModel = new MainWindowViewModel(
                CreateCatalog(),
                null,
                new FakeProjectGenerationService(),
                store,
                preferences);

            Assert.True(viewModel.IsLightThemeSelected);
            Assert.True(viewModel.CatalogScreen.FilteredFrameworks.Single(framework =>
                framework.Framework.Id == "react").IsFavorite);
            Assert.Equal(1, viewModel.FavoriteCount);

            await viewModel.SelectThemeCommand.ExecuteAsync("Contraste élevé");
            var react = viewModel.CatalogScreen.FilteredFrameworks.Single(framework => framework.Framework.Id == "react");
            await viewModel.ToggleFavoriteCommand.ExecuteAsync(react);

            var saved = await store.LoadAsync();
            Assert.Equal("Contraste élevé", saved.Theme);
            Assert.Empty(saved.FavoriteFrameworkIds);
            Assert.Null(viewModel.PreferencesError);
        }
        finally
        {
            TestCleanup.DeleteDirectory(directory);
        }
    }

    [Fact]
    public async Task PreferencesWriteFailureIsExposedToTheUser()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var parentFile = Path.Combine(directory, "not-a-directory");
            await File.WriteAllTextAsync(parentFile, "file");
            var store = new LocalPreferencesStore(Path.Combine(parentFile, "preferences.json"));
            var viewModel = new MainWindowViewModel(
                CreateCatalog(),
                null,
                new FakeProjectGenerationService(),
                store,
                new LocalPreferences("Sombre", Array.Empty<string>()));

            await viewModel.SelectThemeCommand.ExecuteAsync("Clair");

            Assert.True(viewModel.HasPreferencesError);
            Assert.Contains("Impossible d’enregistrer", viewModel.PreferencesError, StringComparison.Ordinal);
            Assert.Equal("Clair", viewModel.SelectedTheme);
        }
        finally
        {
            TestCleanup.DeleteDirectory(directory);
        }
    }

    [Fact]
    public async Task DescriptionRecommendationsCanStartProjectWithSelectedFramework()
    {
        var viewModel = CreateViewModel();
        viewModel.DescriptionScreen.ProjectDescription = "Une API ASP.NET avec une interface React";

        await viewModel.DescriptionScreen.AnalyzeDescriptionCommand.ExecuteAsync(null);

        Assert.Equal(
            ["asp-net-core", "react"],
            viewModel.DescriptionScreen.DescriptionRecommendations.Select(item => item.Framework.Id));
        Assert.Contains("Type de projet détecté : API.", viewModel.DescriptionScreen.AnalysisMessage);
        Assert.True(viewModel.DescriptionScreen.HasDescriptionRecommendations);

        viewModel.UseFrameworkForProjectCommand.Execute("react");

        Assert.True(viewModel.IsNewProjectPage);
        Assert.Equal("react", viewModel.NewProjectScreen.SelectedTemplate?.Framework.Id);
    }

    [Fact]
    public async Task DescriptionRecommendationShowsItsReasonAndCatalogAlternatives()
    {
        const string catalogJson = """
            [{
              "id": "asp-net-core",
              "name": "ASP.NET Core",
              "language": "C#",
              "category": "Web API",
              "description": "Framework web .NET",
              "documentationUrl": "https://learn.microsoft.com/aspnet/core/",
              "creationCommand": "dotnet new webapi",
              "supportLevel": "experimental"
            }, {
              "id": "minimal-api",
              "name": "Minimal API",
              "language": "C#",
              "category": "Web API",
              "description": "Alternative API",
              "documentationUrl": "https://example.com/",
              "creationCommand": "dotnet new webapi",
              "supportLevel": "reference"
            }]
            """;
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(catalogJson));
        var viewModel = new MainWindowViewModel(
            FrameworkCatalog.Load(stream), null, new FakeProjectGenerationService());
        viewModel.DescriptionScreen.ProjectDescription = "Une API en C# avec Redis";

        await viewModel.DescriptionScreen.AnalyzeDescriptionCommand.ExecuteAsync(null);

        var recommendation = Assert.Single(viewModel.DescriptionScreen.DescriptionRecommendations);
        Assert.Contains("type de projet", recommendation.Reason, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(["Minimal API"], recommendation.Alternatives);
        Assert.Equal("dotnet new webapi", recommendation.CreationCommand);
        Assert.True(recommendation.HasCreationCommand);
        Assert.Contains("API", viewModel.DescriptionScreen.RecognizedTerms, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("Redis", viewModel.DescriptionScreen.ServicesToStart.Select(service => service.Name));
        Assert.True(
            viewModel.DescriptionScreen.MachinePrerequisites.Count > 0,
            viewModel.DescriptionScreen.MachinePrerequisiteError
                ?? viewModel.DescriptionScreen.MachinePrerequisiteMessage);
    }

    [Fact]
    public async Task GenerateDescriptionRecommendationPrefillsWizardWithDetectedModules()
    {
        var viewModel = CreateViewModel();
        viewModel.DescriptionScreen.ProjectDescription = "Une API en C# avec une base de données PostgreSQL";

        await viewModel.DescriptionScreen.AnalyzeDescriptionCommand.ExecuteAsync(null);

        var recommendation = Assert.Single(viewModel.DescriptionScreen.DescriptionRecommendations);
        Assert.Equal(["db"], viewModel.DescriptionScreen.RequestedModuleIds);
        viewModel.GenerateFromDescriptionCommand.Execute(recommendation);

        Assert.True(viewModel.IsNewProjectPage);
        Assert.Equal("asp-net-core", viewModel.NewProjectScreen.SelectedTemplate?.Framework.Id);
        Assert.Equal(["db"], viewModel.NewProjectScreen.SelectedModuleIds);
        Assert.Equal(
                "Une API en C# avec une base de données PostgreSQL",
                viewModel.NewProjectScreen.AppliedDescriptionSummary);
        Assert.True(viewModel.NewProjectScreen.HasAppliedDescription);
        Assert.True(viewModel.NewProjectScreen.HasSelectedModules);
        Assert.True(recommendation.CanCreateProject);

        recommendation.ToggleSelectionCommand.Execute(null);

        Assert.False(recommendation.IsSelected);
        Assert.False(recommendation.CanCreateProject);
    }

    [Fact]
    public void MissingCatalog_ExposesErrorAndDisablesAnalysis()
    {
        var viewModel = new MainWindowViewModel(null, "Catalogue indisponible.", new FakeProjectGenerationService());

        Assert.True(viewModel.HasCatalogError);
        Assert.False(viewModel.HasProjectTemplates);
        Assert.Equal(9, viewModel.NavigationEntryCount);
        Assert.False(viewModel.DescriptionScreen.CanAnalyze);
        Assert.False(viewModel.CatalogScreen.HasNoSearchResults);
    }

    [Fact]
    public async Task GenerationRequiresPreviewAndReviewBeforeCallingService()
    {
        var outputDirectory = CreateTemporaryDirectory();
        try
        {
            var service = new FakeProjectGenerationService();
            var store = new LocalPreferencesStore(Path.Combine(outputDirectory, "preferences.json"));
            var historyPath = Path.Combine(outputDirectory, "history.db");
            var viewModel = new MainWindowViewModel(
                CreateCatalog(),
                null,
                service,
                store,
                await store.LoadAsync(),
                projectHistoryStore: new LocalProjectHistoryStore(historyPath));
            await viewModel.ProjectsScreen.LoadProjectHistoryAsync();
            var projectScreen = viewModel.NewProjectScreen;
            projectScreen.NewProjectName = "DemoApi";
            projectScreen.OutputDirectory = outputDirectory;

            await projectScreen.PreviewProjectPlanCommand.ExecuteAsync(null);

            Assert.True(projectScreen.HasPlanPreview);
            Assert.False(projectScreen.CanGenerateProject);
            Assert.Null(service.LastPlan);

            projectScreen.IsPlanReviewed = true;
            Assert.True(projectScreen.CanGenerateProject);

            await projectScreen.GenerateProjectCommand.ExecuteAsync(null);

            Assert.Equal("asp-net-core", service.LastPlan?.TemplateId);
            Assert.False(service.LastAllowNetwork);
            Assert.Contains("Projet créé", projectScreen.GenerationMessage, StringComparison.Ordinal);
            Assert.True(projectScreen.HasGeneratedProjectPath);
            Assert.Equal(Path.Combine(outputDirectory, "DemoApi"), projectScreen.GeneratedProjectPath);
            Assert.Equal("Génération terminée.", projectScreen.GenerationOutput);
            var recentProject = Assert.Single(viewModel.ProjectsScreen.RecentProjects);
            Assert.Equal("DemoApi", recentProject.ProjectName);
            Assert.Equal("asp-net-core", recentProject.TemplateId);
            Assert.Equal(Path.Combine(outputDirectory, "DemoApi"), recentProject.ProjectPath);
            Assert.Equal(recentProject, Assert.Single(await new LocalProjectHistoryStore(historyPath).LoadAsync([])));
            Assert.Empty((await store.LoadAsync()).RecentProjects);
            Assert.False(File.Exists(Path.Combine(outputDirectory, "preferences.json")));

            var reopened = new MainWindowViewModel(
                CreateCatalog(), null, service,
                projectHistoryStore: new LocalProjectHistoryStore(historyPath));
            await reopened.ProjectsScreen.LoadProjectHistoryAsync();
            Assert.Equal(recentProject, Assert.Single(reopened.ProjectsScreen.RecentProjects));
            Assert.True(reopened.ProjectsScreen.HasRecentProjects);

            viewModel.ProjectsScreen.UseRecentProjectSetupCommand.Execute(recentProject);

            Assert.True(viewModel.IsNewProjectPage);
            Assert.Equal("DemoApi", projectScreen.NewProjectName);
            Assert.Equal(outputDirectory, projectScreen.OutputDirectory);
            Assert.Equal("asp-net-core", projectScreen.SelectedTemplate?.Framework.Id);
        }
        finally
        {
            TestCleanup.DeleteDirectory(outputDirectory);
        }
    }

    [Fact]
    public async Task GenerationStreamsOutputToTheLiveLog()
    {
        var outputDirectory = CreateTemporaryDirectory();
        try
        {
            var service = new FakeProjectGenerationService { ReportOutput = true };
            var viewModel = CreateViewModel(service);
            var projectScreen = viewModel.NewProjectScreen;
            projectScreen.NewProjectName = "DemoApi";
            projectScreen.OutputDirectory = outputDirectory;
            await projectScreen.PreviewProjectPlanCommand.ExecuteAsync(null);
            projectScreen.IsPlanReviewed = true;

            var logUpdated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            projectScreen.GenerationLog.CollectionChanged += (_, _) =>
            {
                if (projectScreen.GenerationLog.Count >= 2)
                {
                    logUpdated.TrySetResult();
                }
            };

            await projectScreen.GenerateProjectCommand.ExecuteAsync(null);
            await logUpdated.Task.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.True(projectScreen.HasGenerationLog);
            var standardOutputLine = Assert.Single(
                projectScreen.GenerationLog,
                line => line.EndsWith("OUT · Sortie en cours", StringComparison.Ordinal));
            Assert.Matches(@"^\d{2}:\d{2}:\d{2}\.\d{3} ", standardOutputLine);
            Assert.Contains(
                projectScreen.GenerationLog,
                line => line.EndsWith("ERR · Avertissement de test", StringComparison.Ordinal));
        }
        finally
        {
            TestCleanup.DeleteDirectory(outputDirectory);
        }
    }

    [Fact]
    public async Task ProjectHistoryDoesNotClaimEmptyBeforeReadOrAfterFailure()
    {
        var store = new PendingHistoryStore();
        var shell = new MainWindowViewModel(CreateCatalog(), null, new FakeProjectGenerationService(),
            projectHistoryStore: store);
        var screen = shell.ProjectsScreen;
        Assert.False(screen.HasNoProjectResults);
        Assert.Equal("—", shell.HomeScreen.ProjectCountValue);
        Assert.False(shell.HomeScreen.HasNoKnownRecentProjects);
        Assert.Contains("non encore chargé", screen.ProjectHistorySummary);
        var loading = screen.LoadProjectHistoryAsync();
        Assert.True(screen.IsHistoryLoading);
        Assert.False(screen.HasNoProjectResults);
        Assert.Contains("Lecture", screen.ProjectHistorySummary);
        Assert.False(screen.CanAddExistingFolder);
        store.Completion.SetResult([]);
        await loading;
        Assert.True(screen.HasNoProjectResults);
        Assert.True(screen.CanAddExistingFolder);
        Assert.Equal("0", shell.HomeScreen.ProjectCountValue);
        Assert.True(shell.HomeScreen.HasNoKnownRecentProjects);

        store.Completion = new TaskCompletionSource<IReadOnlyList<RecentProject>>();
        loading = screen.LoadProjectHistoryAsync();
        store.Completion.SetException(new ProjectHistoryException("Erreur", new IOException()));
        await loading;
        Assert.True(screen.HasProjectHistoryError);
        Assert.False(screen.HasNoProjectResults);
        Assert.Equal("—", shell.HomeScreen.ProjectCountValue);
        Assert.False(shell.HomeScreen.HasNoKnownRecentProjects);
        Assert.Contains("indisponible", screen.ProjectHistorySummary);
    }

    [Fact]
    public async Task ProjectsViewFiltersRealHistoryAndKeepsSelectionAndActionsTruthful()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var historyPath = Path.Combine(directory, "history.db");
            var history = new LocalProjectHistoryStore(historyPath);
            await history.LoadAsync([]);
            var api = new RecentProject("DemoApi", "asp-net-core",
                Path.Combine(directory, "backend", "DemoApi"), DateTimeOffset.UtcNow);
            var web = new RecentProject("WebUi", "react",
                Path.Combine(directory, "frontend", "WebUi"), DateTimeOffset.UtcNow.AddMinutes(1));
            var unknown = new RecentProject("Archived", "removed-template",
                Path.Combine(directory, "Archived"), DateTimeOffset.UtcNow.AddMinutes(2));
            foreach (var project in new[] { api, web, unknown })
            {
                await history.RecordAsync(project);
            }

            var viewModel = new MainWindowViewModel(
                CreateCatalog(), null, new FakeProjectGenerationService(),
                projectHistoryStore: new LocalProjectHistoryStore(historyPath));
            await viewModel.ProjectsScreen.LoadProjectHistoryAsync();
            viewModel.NavigateToProjectsCommand.Execute(null);

            Assert.True(viewModel.IsProjectsPage);
            Assert.Equal("Travailler", viewModel.CurrentPageSection);
            Assert.Equal([unknown, web, api], viewModel.ProjectsScreen.FilteredProjects);
            Assert.Equal(unknown, viewModel.ProjectsScreen.SelectedProject);
            Assert.False(viewModel.ProjectsScreen.ReuseSelectedProjectCommand.CanExecute(null));

            viewModel.ProjectsScreen.ProjectSearchQuery = "  FRONTEND  ";
            Assert.Equal(web, Assert.Single(viewModel.ProjectsScreen.FilteredProjects));
            Assert.Equal(web, viewModel.ProjectsScreen.SelectedProject);
            Assert.True(viewModel.ProjectsScreen.ReuseSelectedProjectCommand.CanExecute(null));
            Assert.Equal(3, viewModel.ProjectsScreen.RecentProjects.Count);

            viewModel.ProjectsScreen.ProjectSearchQuery = string.Empty;
            Assert.Equal(web, viewModel.ProjectsScreen.SelectedProject);
            viewModel.ProjectsScreen.SelectedProjectTemplateFilter = "asp-net-core";
            Assert.Equal(api, Assert.Single(viewModel.ProjectsScreen.FilteredProjects));
            Assert.Equal(api, viewModel.ProjectsScreen.SelectedProject);

            viewModel.ProjectsScreen.ProjectSearchQuery = "no matching project";
            Assert.True(viewModel.ProjectsScreen.HasNoProjectResults);
            Assert.False(viewModel.ProjectsScreen.HasSelectedProject);
            Assert.False(viewModel.ProjectsScreen.ReuseSelectedProjectCommand.CanExecute(null));

            viewModel.ProjectsScreen.ProjectSearchQuery = "demoapi";
            viewModel.ProjectsScreen.ReuseSelectedProjectCommand.Execute(null);
            Assert.True(viewModel.IsNewProjectPage);
            Assert.Equal(api.ProjectName, viewModel.NewProjectScreen.NewProjectName);
            Assert.Equal(Path.GetDirectoryName(api.ProjectPath), viewModel.NewProjectScreen.OutputDirectory);
            viewModel.NavigateBackCommand.Execute(null);
            Assert.True(viewModel.IsProjectsPage);
        }
        finally
        {
            TestCleanup.DeleteDirectory(directory);
        }
    }

    [Fact]
    public async Task ProjectsRefreshReadsSqliteWithoutReimportingStaleJson()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var historyPath = Path.Combine(directory, "history.db");
            var legacy = new RecentProject("Legacy", "asp-net-core",
                Path.Combine(directory, "Legacy"), DateTimeOffset.UtcNow);
            var viewModel = new MainWindowViewModel(
                CreateCatalog(), null, new FakeProjectGenerationService(),
                preferences: new LocalPreferences("Sombre", [], [legacy]),
                projectHistoryStore: new LocalProjectHistoryStore(historyPath));
            await viewModel.ProjectsScreen.LoadProjectHistoryAsync();
            var added = legacy with
            {
                ProjectName = "Added",
                ProjectPath = Path.Combine(directory, "Added"),
                GeneratedAt = legacy.GeneratedAt.AddMinutes(1)
            };
            await new LocalProjectHistoryStore(historyPath).RecordAsync(added);

            await viewModel.ProjectsScreen.RefreshProjectHistoryCommand.ExecuteAsync(null);

            Assert.Equal([added, legacy], viewModel.ProjectsScreen.RecentProjects);
            Assert.Equal([added, legacy], viewModel.ProjectsScreen.FilteredProjects);
            Assert.Null(viewModel.ProjectsScreen.ProjectHistoryError);
        }
        finally
        {
            TestCleanup.DeleteDirectory(directory);
        }
    }

    [Fact]
    public async Task RemovingProjectFromProjectsViewOnlyRemovesHistoryEntry()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var historyPath = Path.Combine(directory, "history.db");
            var older = new RecentProject("Older", "asp-net-core",
                Path.Combine(directory, "Older"), DateTimeOffset.UtcNow.AddMinutes(-1));
            var newer = new RecentProject("Newer", "react",
                Path.Combine(directory, "Newer"), DateTimeOffset.UtcNow);
            Directory.CreateDirectory(older.ProjectPath);
            Directory.CreateDirectory(newer.ProjectPath);
            var history = new LocalProjectHistoryStore(historyPath);
            await history.LoadAsync([]);
            await history.RecordAsync(older);
            await history.RecordAsync(newer);
            var viewModel = new MainWindowViewModel(
                CreateCatalog(), null, new FakeProjectGenerationService(),
                projectHistoryStore: new LocalProjectHistoryStore(historyPath));
            ConfirmationRequest? requestedConfirmation = null;
            viewModel.ConfirmationRequested += request =>
            {
                requestedConfirmation = request;
                return Task.FromResult(true);
            };

            await viewModel.ProjectsScreen.LoadProjectHistoryAsync();
            Assert.Equal(newer, viewModel.ProjectsScreen.SelectedProject);

            await viewModel.ProjectsScreen.RemoveSelectedProjectCommand.ExecuteAsync(null);

            Assert.NotNull(requestedConfirmation);
            Assert.Equal("Retirer ce projet de l’historique ?", requestedConfirmation.Title);
            Assert.Contains("Newer", requestedConfirmation.Message, StringComparison.Ordinal);
            Assert.Contains("ne seront pas supprimés", requestedConfirmation.Message, StringComparison.Ordinal);
            Assert.Equal("Retirer de l’historique", requestedConfirmation.ConfirmLabel);
            Assert.Equal(older, Assert.Single(viewModel.ProjectsScreen.RecentProjects));
            Assert.Equal(older, Assert.Single(viewModel.ProjectsScreen.FilteredProjects));
            Assert.Equal(older, viewModel.ProjectsScreen.SelectedProject);
            Assert.True(Directory.Exists(older.ProjectPath));
            Assert.True(Directory.Exists(newer.ProjectPath));
        }
        finally
        {
            TestCleanup.DeleteDirectory(directory);
        }
    }

    [Fact]
    public async Task RemovingMissingFolderEntriesKeepsExistingProjectsAndHidesThemFromHome()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var present = new RecentProject("Present", "react", Path.Combine(directory, "Present"), DateTimeOffset.UtcNow);
            var gone = new RecentProject("Gone", "react", Path.Combine(directory, "Gone"), DateTimeOffset.UtcNow.AddMinutes(1));
            Directory.CreateDirectory(present.ProjectPath);
            var history = new LocalProjectHistoryStore(Path.Combine(directory, "history.db"));
            await history.LoadAsync([]);
            await history.RecordAsync(present);
            await history.RecordAsync(gone);
            var viewModel = new MainWindowViewModel(
                CreateCatalog(), null, new FakeProjectGenerationService(), projectHistoryStore: history);
            ConfirmationRequest? request = null;
            viewModel.ConfirmationRequested += r =>
            {
                request = r;
                return Task.FromResult(true);
            };

            await viewModel.ProjectsScreen.LoadProjectHistoryAsync();
            await viewModel.HomeScreen.RecentProjectStatusRefresh;
            Assert.Equal(present, Assert.Single(viewModel.HomeScreen.RecentProjectCards).Project);
            Assert.Equal(1, viewModel.HomeScreen.HiddenMissingProjectCount);
            Assert.Equal(1, viewModel.ProjectsScreen.MissingFolderProjectCount);

            await viewModel.ProjectsScreen.RemoveMissingFolderProjectsCommand.ExecuteAsync(null);

            Assert.NotNull(request);
            Assert.Contains("Aucun fichier", request.Message, StringComparison.Ordinal);
            Assert.Equal(present, Assert.Single(viewModel.ProjectsScreen.RecentProjects));
            Assert.Equal(0, viewModel.ProjectsScreen.MissingFolderProjectCount);
            Assert.True(Directory.Exists(present.ProjectPath));
        }
        finally
        {
            TestCleanup.DeleteDirectory(directory);
        }
    }

    [Fact]
    public async Task ProjectHistoryRemovalRequiresConfirmationAndCanBeCancelled()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var historyPath = Path.Combine(directory, "history.db");
            var project = new RecentProject("DemoApi", "asp-net-core",
                Path.Combine(directory, "DemoApi"), DateTimeOffset.UtcNow);
            Directory.CreateDirectory(project.ProjectPath);
            var history = new LocalProjectHistoryStore(historyPath);
            await history.LoadAsync([]);
            await history.RecordAsync(project);
            var viewModel = new MainWindowViewModel(
                CreateCatalog(), null, new FakeProjectGenerationService(),
                projectHistoryStore: new LocalProjectHistoryStore(historyPath));
            await viewModel.ProjectsScreen.LoadProjectHistoryAsync();

            await viewModel.ProjectsScreen.RemoveSelectedProjectCommand.ExecuteAsync(null);

            Assert.Equal(project, Assert.Single(viewModel.ProjectsScreen.RecentProjects));
            Assert.Equal(project, viewModel.ProjectsScreen.SelectedProject);
            Assert.True(Directory.Exists(project.ProjectPath));
            Assert.Contains("aucune action n’a été effectuée", viewModel.StatusText, StringComparison.Ordinal);

            viewModel.ConfirmationRequested += _ => Task.FromResult(false);
            await viewModel.ProjectsScreen.RemoveSelectedProjectCommand.ExecuteAsync(null);

            Assert.Equal(project, Assert.Single(viewModel.ProjectsScreen.RecentProjects));
            Assert.True(Directory.Exists(project.ProjectPath));
        }
        finally
        {
            TestCleanup.DeleteDirectory(directory);
        }
    }

    [Fact]
    public async Task HistoryReadFailureIsVisibleAndThemeWritesPreserveUnmigratedJson()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var preferencesPath = Path.Combine(directory, "preferences.json");
            var preferencesStore = new LocalPreferencesStore(preferencesPath);
            var legacy = new RecentProject("Legacy", "react",
                Path.Combine(directory, "Legacy"), DateTimeOffset.UtcNow);
            await preferencesStore.SaveAsync(new LocalPreferences("Sombre", ["react"], [legacy]));
            var historyPath = Path.Combine(directory, "history.db");
            const string corruptData = "Invalid SQLite data";
            await File.WriteAllTextAsync(historyPath, corruptData);
            var viewModel = new MainWindowViewModel(
                CreateCatalog(), null, new FakeProjectGenerationService(),
                preferencesStore, await preferencesStore.LoadAsync(),
                projectHistoryStore: new LocalProjectHistoryStore(historyPath));

            await viewModel.ProjectsScreen.LoadProjectHistoryAsync();
            await viewModel.SelectThemeCommand.ExecuteAsync("Clair");

            Assert.True(viewModel.ProjectsScreen.HasProjectHistoryError);
            Assert.Contains("Impossible de lire ou migrer", viewModel.ProjectsScreen.ProjectHistoryError, StringComparison.Ordinal);
            Assert.Empty(viewModel.ProjectsScreen.RecentProjects);
            Assert.False(viewModel.ProjectsScreen.HasNoProjectResults);
            Assert.Equal(legacy, Assert.Single((await preferencesStore.LoadAsync()).RecentProjects));
            Assert.Equal(corruptData, await File.ReadAllTextAsync(historyPath));

            File.Delete(historyPath);
            await viewModel.ProjectsScreen.RefreshProjectHistoryCommand.ExecuteAsync(null);
            Assert.False(viewModel.ProjectsScreen.HasProjectHistoryError);
            Assert.Equal(legacy, Assert.Single(viewModel.ProjectsScreen.RecentProjects));
            await viewModel.SelectThemeCommand.ExecuteAsync("Sombre");
            Assert.Empty((await preferencesStore.LoadAsync()).RecentProjects);
            Assert.DoesNotContain("recentProjects", await File.ReadAllTextAsync(preferencesPath), StringComparison.Ordinal);
            Assert.Equal("react", Assert.Single((await preferencesStore.LoadAsync()).FavoriteFrameworkIds));
        }
        finally
        {
            TestCleanup.DeleteDirectory(directory);
        }
    }

    [Fact]
    public async Task HistoryMigrationFailureIsVisibleAndDoesNotDiscardLegacyProjects()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var legacy = new RecentProject("Invalid", "react", "relative/path", DateTimeOffset.UtcNow);
            var historyPath = Path.Combine(directory, "history.db");
            var viewModel = new MainWindowViewModel(
                CreateCatalog(), null, new FakeProjectGenerationService(),
                preferences: new LocalPreferences("Sombre", [], [legacy]),
                projectHistoryStore: new LocalProjectHistoryStore(historyPath));

            await viewModel.ProjectsScreen.LoadProjectHistoryAsync();

            Assert.True(viewModel.ProjectsScreen.HasProjectHistoryError);
            Assert.Contains("migrer", viewModel.ProjectsScreen.ProjectHistoryError, StringComparison.Ordinal);
            await Assert.ThrowsAsync<ProjectHistoryException>(() =>
                new LocalProjectHistoryStore(historyPath).RecordAsync(legacy with { ProjectPath = directory }));
        }
        finally
        {
            TestCleanup.DeleteDirectory(directory);
        }
    }

    [Fact]
    public async Task HistoryWriteFailurePreservesExistingListAndReportsGenerationAsSuccessful()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var historyPath = Path.Combine(directory, "history.db");
            var legacy = new RecentProject("Legacy", "react",
                Path.Combine(directory, "Legacy"), DateTimeOffset.UtcNow.AddMinutes(-1));
            var viewModel = new MainWindowViewModel(
                CreateCatalog(), null, new FakeProjectGenerationService(),
                preferences: new LocalPreferences("Sombre", [], [legacy]),
                projectHistoryStore: new LocalProjectHistoryStore(historyPath));
            await viewModel.ProjectsScreen.LoadProjectHistoryAsync();
            var projectScreen = viewModel.NewProjectScreen;
            projectScreen.NewProjectName = "DemoApi";
            projectScreen.OutputDirectory = directory;
            await projectScreen.PreviewProjectPlanCommand.ExecuteAsync(null);
            projectScreen.IsPlanReviewed = true;
            using (var blocker = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = historyPath,
                Pooling = false
            }.ToString()))
            {
                blocker.Open();
                using var transaction = blocker.BeginTransaction();

                await projectScreen.GenerateProjectCommand.ExecuteAsync(null);

                Assert.True(viewModel.ProjectsScreen.HasProjectHistoryError);
                Assert.Contains("impossible d’enregistrer", viewModel.ProjectsScreen.ProjectHistoryError, StringComparison.Ordinal);
                Assert.Contains("Projet créé", projectScreen.GenerationMessage, StringComparison.Ordinal);
                Assert.DoesNotContain("Échec", projectScreen.GenerationMessage, StringComparison.Ordinal);
                Assert.Equal(legacy, Assert.Single(viewModel.ProjectsScreen.RecentProjects));
            }

            Assert.Equal(legacy, Assert.Single(await new LocalProjectHistoryStore(historyPath).LoadAsync([])));
        }
        finally
        {
            TestCleanup.DeleteDirectory(directory);
        }
    }

    [Fact]
    public async Task NetworkTemplateRequiresSeparateExplicitPermission()
    {
        var outputDirectory = CreateTemporaryDirectory();
        try
        {
            var viewModel = CreateViewModel();
            var projectScreen = viewModel.NewProjectScreen;
            projectScreen.NewProjectName = "WebDemo";
            projectScreen.OutputDirectory = outputDirectory;
            projectScreen.SelectedTemplate = projectScreen.AvailableTemplates
                .Single(template => template.Framework.Id == "react");

            await projectScreen.PreviewProjectPlanCommand.ExecuteAsync(null);
            projectScreen.IsPlanReviewed = true;

            Assert.True(projectScreen.IsNetworkTemplate);
            Assert.False(projectScreen.CanGenerateProject);

            projectScreen.AllowNetworkAccess = true;

            Assert.True(projectScreen.CanGenerateProject);
        }
        finally
        {
            TestCleanup.DeleteDirectory(outputDirectory);
        }
    }

    [Fact]
    public async Task ChangingProjectInputsInvalidatesTheReviewedPlan()
    {
        var outputDirectory = CreateTemporaryDirectory();
        try
        {
            var viewModel = CreateViewModel();
            var projectScreen = viewModel.NewProjectScreen;
            projectScreen.NewProjectName = "DemoApi";
            projectScreen.OutputDirectory = outputDirectory;
            await projectScreen.PreviewProjectPlanCommand.ExecuteAsync(null);
            projectScreen.IsPlanReviewed = true;

            Assert.True(projectScreen.CanGenerateProject);

            projectScreen.NewProjectName = "ChangedApi";

            Assert.False(projectScreen.HasPlanPreview);
            Assert.False(projectScreen.CanGenerateProject);
        }
        finally
        {
            TestCleanup.DeleteDirectory(outputDirectory);
        }
    }

    private static MainWindowViewModel CreateViewModel(FakeProjectGenerationService? service = null) =>
        new(CreateCatalog(), null, service ?? new FakeProjectGenerationService(),
            containerServiceLifecycle: new UiTestApplication.IsolatedServices());

    private static MainWindowViewModel CreatePaginatedViewModel(int count, int favoriteCount = 0)
    {
        var frameworks = Enumerable.Range(0, count).Select(index => new
        {
            id = $"framework-{index:00}",
            name = $"Framework {index:00}",
            language = index < 12 ? "C#" : "Python",
            category = index < 12 ? "Web" : "Data",
            description = "Example",
            documentationUrl = "https://example.com/",
            creationCommand = "example",
            supportLevel = "reference"
        });
        using var stream = new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(frameworks));
        var favorites = Enumerable.Range(0, favoriteCount).Select(index => $"framework-{index:00}").ToArray();
        return new MainWindowViewModel(
            FrameworkCatalog.Load(stream), null, new FakeProjectGenerationService(),
            preferences: new LocalPreferences("Sombre", favorites));
    }

    private static FrameworkCatalog CreateCatalog()
    {
        const string json = """
            [{
              "id": "asp-net-core",
              "name": "ASP.NET Core",
              "language": "C#",
              "category": "Web API",
              "description": "Framework web .NET",
              "documentationUrl": "https://learn.microsoft.com/aspnet/core/",
              "creationCommand": "dotnet new webapi",
              "supportLevel": "experimental"
            }, {
              "id": "react",
              "name": "React",
              "language": "TypeScript",
              "category": "Web",
              "description": "Bibliothèque d'interface web",
              "documentationUrl": "https://react.dev/",
              "creationCommand": "npm create vite",
              "supportLevel": "experimental",
              "useCases": ["Applications web interactives"],
              "strengths": ["Interface déclarative"],
              "limitations": ["Nécessite une chaîne JavaScript"],
              "prerequisites": ["Node.js"]
            }]
            """;

        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        return FrameworkCatalog.Load(stream);
    }

    private static string CreateTemporaryDirectory()
    {
        var path = Path.Combine(Directory.GetCurrentDirectory(), $"frameforge-desktop-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }

    private sealed class HomeServiceLifecycle : IContainerServiceLifecycle
    {
        public string State { get; set; } = "absent";
        public bool Fail { get; set; }
        public int Reads { get; private set; }
        public TaskCompletionSource<IReadOnlyList<ContainerServiceStatus>>? Pending { get; set; }

        public Task<IReadOnlyList<ContainerServiceStatus>> ListAsync(CancellationToken cancellationToken = default)
        {
            Reads++;
            if (Fail)
            {
                throw new IOException("Docker indisponible");
            }

            if (Pending is not null)
            {
                return Pending.Task;
            }

            return Task.FromResult<IReadOnlyList<ContainerServiceStatus>>(
                [new ContainerServiceStatus("mailpit", "Mailpit", "image", State)]);
        }

        public string Describe(string service, string action) => throw new NotSupportedException();

        public Task<ContainerServiceResult> ExecuteAsync(string service, string action, bool dryRun,
            bool confirmed, bool allowNetwork, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class PendingHistoryStore : IProjectHistoryStore
    {
        public TaskCompletionSource<IReadOnlyList<RecentProject>> Completion { get; set; } = new();

        public Task<IReadOnlyList<RecentProject>> LoadAsync(
            IReadOnlyList<RecentProject>? legacyProjects, CancellationToken cancellationToken = default) =>
            Completion.Task;

        public Task<IReadOnlyList<RecentProject>> RecordAsync(
            RecentProject project, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<RecentProject>> RemoveAsync(
            string projectPath, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class FakeDiagnosticCommandRunner(
        params (string Command, DiagnosticCommandResult Result)[] results) : ILocalDiagnosticCommandRunner
    {
        private readonly Dictionary<string, DiagnosticCommandResult> responses =
            results.ToDictionary(result => result.Command, result => result.Result, StringComparer.Ordinal);

        public List<string> Commands { get; } = [];

        public Task<DiagnosticCommandResult> RunAsync(
            string executable,
            IReadOnlyList<string> arguments,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var command = $"{executable} {string.Join(" ", arguments)}";
            Commands.Add(command);
            return Task.FromResult(responses.TryGetValue(command, out var result)
                ? result
                : new DiagnosticCommandResult(false, null, string.Empty, string.Empty, executable + " introuvable"));
        }
    }

    private sealed class FakeProjectGenerationService : IProjectGenerationService
    {
        public ProjectGenerationPlan? LastPlan { get; private set; }

        public bool LastAllowNetwork { get; private set; }

        public bool ReportOutput { get; init; }

        public Task<ProjectGenerationResult> GenerateAsync(
            ProjectGenerationPlan plan,
            bool allowNetwork,
            CancellationToken cancellationToken,
            IProgress<ProjectGenerationOutput>? progress = null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            LastPlan = plan;
            LastAllowNetwork = allowNetwork;
            if (ReportOutput)
            {
                progress?.Report(new(ProjectGenerationOutputStream.StandardOutput, "Sortie en cours"));
                progress?.Report(new(ProjectGenerationOutputStream.StandardError, "Avertissement de test"));
            }

            return Task.FromResult(new ProjectGenerationResult(plan.TargetPath, "Génération terminée.", string.Empty));
        }
    }
}

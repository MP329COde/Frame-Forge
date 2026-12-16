using System.Collections.Specialized;
using System.Net;
using System.Text;
using FrameForge.Desktop.Services;
using FrameForge.Desktop.ViewModels;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.Tests;

public sealed class DependenciesScreenViewModelTests : IDisposable
{
    private readonly string directory = Path.Combine(Environment.CurrentDirectory, $"dependencies-test-{Guid.NewGuid():N}");

    public DependenciesScreenViewModelTests() => Directory.CreateDirectory(directory);

    [Fact]
    public async Task PreselectionSkipsProjectsWhoseFolderIsMissing()
    {
        var existing = CreateDirectory("existing");
        Write(existing, "package.json", """{"dependencies":{"beta":"2"}}""");
        var history = new LocalProjectHistoryStore(Path.Combine(directory, "history.db"));
        await history.LoadAsync([]);
        await history.RecordAsync(Project("existing", existing));
        await history.RecordAsync(Project("gone", Path.Combine(directory, "gone")) with { GeneratedAt = DateTimeOffset.UtcNow.AddHours(1) });
        var shell = CreateShell(history);

        await shell.ProjectsScreen.LoadProjectHistoryAsync();

        Assert.Equal(existing, shell.DependenciesScreen.SelectedProject?.ProjectPath);
    }

    [Fact]
    public async Task SelectionInventoriesAllLocalEcosystemsAndPreservesSources()
    {
        var first = CreateDirectory("first");
        var second = CreateDirectory("second");
        Write(first, "app.csproj", """<Project><PropertyGroup><ManagePackageVersionsCentrally>false</ManagePackageVersionsCentrally></PropertyGroup><ItemGroup><PackageReference Include="First" Version="1.0" /></ItemGroup></Project>""");
        Write(first, "package.json", """{"scripts":{"install":"touch executed"},"dependencies":{"alpha":"^1"}}""");
        var npmLock = Write(first, "package-lock.json", """{"lockfileVersion":3,"packages":{"":{"name":"root"},"node_modules/alpha":{"version":"1.2.3"}}}""");
        Write(first, "requirements.txt", "requests>=2\n");
        Write(first, "uv.lock", """
            version = 1
            revision = 3
            [[package]]
            name = "requests"
            version = "2.32.3"
            source = { registry = "https://pypi.org/simple" }
            """);
        Write(first, "Cargo.toml", """
            [package]
            name = "sample"
            [dependencies]
            serde = "1"
            """);
        Write(second, "package.json", """{"dependencies":{"beta":"2"}}""");
        var history = new LocalProjectHistoryStore(Path.Combine(directory, "history.db"));
        await history.LoadAsync([]);
        await history.RecordAsync(Project("first", first));
        await history.RecordAsync(Project("second", second));
        var shell = CreateShell(history);
        await shell.ProjectsScreen.LoadProjectHistoryAsync();
        var screen = shell.DependenciesScreen;

        screen.SelectedProject = screen.Projects.Single(project => project.ProjectPath == first);
        Assert.Equal(["First", "alpha", "requests", "serde"], screen.Dependencies.Select(item => item.Name));
        var alpha = screen.Dependencies.Single(item => item.Name == "alpha");
        Assert.Equal("^1", alpha.Declaration);
        Assert.Equal(Path.Combine(first, "package.json"), alpha.Source);
        Assert.Contains("1.2.3", alpha.Resolution, StringComparison.Ordinal);
        Assert.Contains(npmLock, alpha.Resolution, StringComparison.Ordinal);
        Assert.Contains("2.32.3", screen.Dependencies.Single(item => item.Name == "requests").Resolution, StringComparison.Ordinal);
        Assert.Contains("indisponible", screen.Dependencies.Single(item => item.Name == "serde").Resolution, StringComparison.Ordinal);
        screen.SelectedDependency = alpha;
        Assert.True(screen.HasSelectedDependency);
        Assert.False(File.Exists(Path.Combine(first, "executed")));

        await shell.ProjectsScreen.LoadProjectHistoryAsync();
        Assert.Equal(first, screen.SelectedProject?.ProjectPath);
        screen.SelectedProject = screen.Projects.Single(project => project.ProjectPath == second);
        Assert.Equal("beta", Assert.Single(screen.Dependencies).Name);
        Assert.Null(screen.SelectedDependency);
        screen.SelectedProject = null;
        Assert.Empty(screen.Dependencies);
        Assert.Empty(screen.Notices);
    }

    [Fact]
    public void FiltersAreSelectableButDoNotPresentUnverifiedFindingsAsEmptySuccess()
    {
        var project = CreateDirectory("project");
        Write(project, "package.json", """{"dependencies":{"alpha":"1"}}""");
        var screen = CreateShell().DependenciesScreen;
        screen.SelectedProject = Project("project", project);
        screen.SelectedDependency = Assert.Single(screen.Dependencies);

        foreach (var filter in new[] { DependenciesScreenViewModel.OutdatedFilter, DependenciesScreenViewModel.AlertsFilter })
        {
            screen.SelectedFilter = filter;
            Assert.False(screen.IsAllFilter);
            Assert.True(screen.IsUnverifiedFilter);
            Assert.Contains("non vérifi", screen.UnverifiedMessage, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("indisponible", screen.UnverifiedMessage, StringComparison.OrdinalIgnoreCase);
            Assert.Equal("alpha", Assert.Single(screen.VisibleDependencies).Name);
            Assert.Null(screen.SelectedDependency);
        }

        screen.SelectedFilter = DependenciesScreenViewModel.AllFilter;
        Assert.True(screen.IsAllFilter);
        Assert.False(screen.IsUnverifiedFilter);
        Assert.Equal("alpha", Assert.Single(screen.Dependencies).Name);
    }

    [Fact]
    public void InvalidUnsupportedAndMissingProjectsRemainExplicitWithoutInventingPackages()
    {
        var project = CreateDirectory("invalid");
        Write(project, "package.json", "{");
        Write(project, "requirements.txt", "-r other.txt");
        Write(project, "Cargo.toml", "[workspace]");
        var screen = CreateShell().DependenciesScreen;
        screen.SelectedProject = Project("invalid", project);
        Assert.Empty(screen.Dependencies);
        Assert.Contains(screen.Notices, notice => notice.Contains("npm : fichier invalide", StringComparison.Ordinal));
        Assert.Contains(screen.Notices, notice => notice.Contains("Python : projet ou format non pris en charge", StringComparison.Ordinal));
        Assert.Contains(screen.Notices, notice => notice.Contains("Cargo :", StringComparison.Ordinal));
        Assert.Contains("incomplet", screen.InventoryStatus, StringComparison.Ordinal);

        screen.SelectedProject = Project("missing", Path.Combine(directory, "missing"));
        Assert.Empty(screen.Dependencies);
        Assert.Contains("introuvable", screen.InventoryStatus, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SelectedPackageRemainsUnverifiedUntilTheUserConsents()
    {
        var project = CreateDirectory("consent");
        Write(project, "package.json", """{"dependencies":{"alpha":"^1.0.0"}}""");
        var screen = CreateShell().DependenciesScreen;
        screen.SelectedProject = Project("consent", project);
        screen.SelectedDependency = Assert.Single(screen.Dependencies);

        Assert.False(screen.NetworkConsentGranted);
        await screen.CheckSelectedDependencyCommand.ExecuteAsync(null);

        Assert.Equal(PackageRegistryStatus.ConsentRequired,
            screen.SelectedDependency?.UpdateAssessment?.Check.RegistryStatus);
        Assert.Equal(PackageAdvisoryStatus.ConsentRequired,
            screen.SelectedDependency?.UpdateAssessment?.Check.AdvisoryStatus);
    }

    [Fact]
    public async Task SelectedPackageShowsHigherMajorWithoutSelectingIt()
    {
        var project = CreateDirectory("major");
        Write(project, "package.json", """{"dependencies":{"alpha":"1.0.0"}}""");
        using var registry = new PackageRegistryClient(new RegistryHandler());
        var screen = new DependenciesScreenViewModel(CreateShell(), new DependencyUpdateService(registry));
        screen.SelectedProject = Project("major", project);
        screen.SelectedDependency = Assert.Single(screen.Dependencies);
        screen.NetworkConsentGranted = true;
        var inventory = screen.Dependencies;
        var replacements = 0;
        inventory.CollectionChanged += (_, args) =>
        {
            if (args.Action == NotifyCollectionChangedAction.Replace)
            {
                replacements++;
            }
        };

        await screen.CheckSelectedDependencyCommand.ExecuteAsync(null);

        var update = screen.SelectedDependency!.UpdateAssessment!.Check.Update;
        Assert.Same(inventory, screen.Dependencies);
        Assert.Same(screen.SelectedDependency, Assert.Single(inventory));
        Assert.Equal(1, replacements);
        Assert.Equal("1.4.0", update.RecommendedVersion);
        Assert.Equal("2.0.0", update.HigherMajorVersion);
        Assert.Contains("2.0.0", update.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MajorOnlyUpdateRemainsVisibleInOutdatedFilter()
    {
        var project = CreateDirectory("major-only");
        Write(project, "package.json", """{"dependencies":{"alpha":"1.0.0"}}""");
        using var registry = new PackageRegistryClient(new RegistryHandler(
            """{"versions":{"1.0.0":{},"2.0.0":{}}}"""));
        var screen = new DependenciesScreenViewModel(CreateShell(), new DependencyUpdateService(registry));
        screen.SelectedProject = Project("major-only", project);
        screen.SelectedFilter = DependenciesScreenViewModel.OutdatedFilter;
        screen.SelectedDependency = Assert.Single(screen.VisibleDependencies);
        screen.NetworkConsentGranted = true;

        await screen.CheckSelectedDependencyCommand.ExecuteAsync(null);

        var item = Assert.Single(screen.VisibleDependencies);
        Assert.Null(item.UpdateAssessment!.Check.Update.RecommendedVersion);
        Assert.Equal("2.0.0", item.UpdateAssessment.Check.Update.HigherMajorVersion);
        Assert.False(screen.CanCreateUpdatePlan);
    }

    [Theory]
    [InlineData("package")]
    [InlineData("project")]
    [InlineData("null")]
    [InlineData("return")]
    [InlineData("refresh")]
    public async Task DelayedCheckCannotModifyAnObsoleteSelectionOrInventory(string change)
    {
        var first = CreateDirectory("first");
        var second = CreateDirectory("second");
        Write(first, "package.json", """{"dependencies":{"alpha":"1.0.0","beta":"1.0.0"}}""");
        Write(second, "package.json", """{"dependencies":{"alpha":"1.0.0"}}""");
        var handler = new DelayedRegistryHandler();
        using var registry = new PackageRegistryClient(handler);
        var screen = new DependenciesScreenViewModel(CreateShell(), new DependencyUpdateService(registry));
        screen.SelectedProject = Project("first", first);
        var original = screen.Dependencies.Single(item => item.Name == "alpha");
        screen.SelectedDependency = original;
        screen.NetworkConsentGranted = true;

        var pending = screen.CheckSelectedDependencyCommand.ExecuteAsync(null);
        await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));

        switch (change)
        {
            case "package":
                screen.SelectedDependency = screen.Dependencies.Single(item => item.Name == "beta");
                break;
            case "project":
                screen.SelectedProject = Project("second", second);
                screen.SelectedDependency = Assert.Single(screen.Dependencies);
                break;
            case "null":
                screen.SelectedDependency = null;
                break;
            case "return":
                screen.SelectedDependency = null;
                screen.SelectedDependency = original;
                break;
            case "refresh":
                screen.RefreshCommand.Execute(null);
                screen.SelectedDependency = screen.Dependencies.Single(item => item.Name == "alpha");
                break;
        }

        Assert.True(handler.RequestToken.IsCancellationRequested);
        var selection = screen.SelectedDependency;
        var status = screen.UpdateStatusMessage;
        var inventory = screen.Dependencies.ToArray();
        var replacements = 0;
        screen.Dependencies.CollectionChanged += (_, args) =>
        {
            if (args.Action == NotifyCollectionChangedAction.Replace)
            {
                replacements++;
            }
        };
        handler.Release.TrySetResult();
        await pending.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Same(selection, screen.SelectedDependency);
        Assert.Equal(status, screen.UpdateStatusMessage);
        Assert.Equal(inventory, screen.Dependencies);
        Assert.All(screen.Dependencies, item => Assert.Null(item.UpdateAssessment));
        Assert.Equal(0, replacements);
    }

    public void Dispose() => TestCleanup.DeleteDirectory(directory);

    private static MainWindowViewModel CreateShell(IProjectHistoryStore? history = null) =>
        new(null, null, new LocalProjectGenerationService(new LocalProjectGenerator("global.json")), projectHistoryStore: history);

    private static RecentProject Project(string name, string path) => new(name, "test", path, DateTimeOffset.UtcNow);

    private string CreateDirectory(string name) => Directory.CreateDirectory(Path.Combine(directory, name)).FullName;

    private static string Write(string path, string name, string contents)
    {
        var file = Path.Combine(path, name);
        File.WriteAllText(file, contents);
        return file;
    }

    private sealed class RegistryHandler(string response = """{"versions":{"1.0.0":{},"1.4.0":{},"2.0.0":{}}}""") : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(response, Encoding.UTF8, "application/json")
            });
    }

    private sealed class DelayedRegistryHandler : HttpMessageHandler
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public CancellationToken RequestToken { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestToken = cancellationToken;
            Started.TrySetResult();
            await Release.Task;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"versions":{"1.0.0":{},"1.4.0":{}}}""", Encoding.UTF8, "application/json")
            };
        }
    }
}

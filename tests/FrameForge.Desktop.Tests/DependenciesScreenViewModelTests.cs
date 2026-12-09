using FrameForge.Desktop.Services;
using FrameForge.Desktop.ViewModels;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.Tests;

public sealed class DependenciesScreenViewModelTests : IDisposable
{
    private readonly string directory = Path.Combine(Environment.CurrentDirectory, $"dependencies-test-{Guid.NewGuid():N}");

    public DependenciesScreenViewModelTests() => Directory.CreateDirectory(directory);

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

    public void Dispose() => Directory.Delete(directory, recursive: true);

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
}

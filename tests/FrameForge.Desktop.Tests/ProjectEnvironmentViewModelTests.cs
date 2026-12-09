using FrameForge.Desktop.ViewModels;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.Tests;

public sealed class ProjectEnvironmentViewModelTests : IDisposable
{
    private readonly string directory = Path.Combine(Environment.CurrentDirectory, $"env-ui-test-{Guid.NewGuid():N}");

    public ProjectEnvironmentViewModelTests() => Directory.CreateDirectory(directory);

    [Fact]
    public void DisplaysKeysOnlyAndClearsThemOnSelectionChangesAndErrors()
    {
        var first = Path.Combine(directory, "first");
        var second = Path.Combine(directory, "second");
        Directory.CreateDirectory(first);
        Directory.CreateDirectory(second);
        File.WriteAllText(Path.Combine(first, ".env"), "FIRST=secret-first");
        File.WriteAllText(Path.Combine(second, ".env"), "SECOND=secret-second");
        var model = new ProjectEnvironmentViewModel();

        model.SelectProject(Project(first));
        Assert.Equal(["FIRST"], model.Keys);
        Assert.Contains("masquées", model.Status, StringComparison.Ordinal);
        model.SelectProject(Project(second));
        Assert.Equal(["SECOND"], model.Keys);
        File.WriteAllText(Path.Combine(second, ".env"), "BAD=secret-second\nbroken secret-second");
        model.RefreshCommand.Execute(null);
        Assert.Empty(model.Keys);
        Assert.Contains("mal formé", model.Status, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-second", model.Status, StringComparison.Ordinal);
        model.SelectProject(null);
        Assert.Empty(model.Keys);
        Assert.Contains("Sélectionnez", model.Status, StringComparison.Ordinal);
    }

    [Fact]
    public void MissingFileIsReported()
    {
        var model = new ProjectEnvironmentViewModel();
        model.SelectProject(Project(directory));
        Assert.Empty(model.Keys);
        Assert.Contains("Aucun fichier", model.Status, StringComparison.Ordinal);
    }

    [Fact]
    public void EnvironmentTabDisplaysOnlyKeyAndFixedMask()
    {
        var view = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "brand-assets", "views", "ProjectsView.axaml"));
        Assert.Contains("Header=\"Environnement\"", view, StringComparison.Ordinal);
        Assert.Contains("ItemsSource=\"{Binding Keys}\"", view, StringComparison.Ordinal);
        Assert.Contains("Text=\"••••••••\"", view, StringComparison.Ordinal);
        Assert.DoesNotContain("Reveal", view, StringComparison.Ordinal);
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);

    private static RecentProject Project(string path) => new("Demo", "test", path, DateTimeOffset.UtcNow);
}

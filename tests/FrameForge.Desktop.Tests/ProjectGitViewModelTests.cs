using System.Diagnostics;
using FrameForge.Desktop.ViewModels;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.Tests;

public sealed class ProjectGitViewModelTests : IDisposable
{
    private readonly string directory = Path.Combine(Environment.CurrentDirectory, $"git-ui-test-{Guid.NewGuid():N}");

    public ProjectGitViewModelTests() => Directory.CreateDirectory(directory);

    [Fact]
    public async Task ReadsRealRepositoryAndClearsOldStateWhenSelectionChanges()
    {
        await GitAsync("init", "--initial-branch=ui-test");

        using var model = new ProjectGitViewModel();
        model.SelectProject(Project(directory));
        await model.LoadingTask;
        Assert.True(model.HasRepository);
        Assert.Equal("ui-test", model.Branch);
        Assert.Contains("propre", model.WorkingTree, StringComparison.Ordinal);
        Assert.Contains("Aucun commit", model.Status, StringComparison.Ordinal);

        await File.WriteAllTextAsync(Path.Combine(directory, "untracked.txt"), "changed");
        await model.RefreshCommand.ExecuteAsync(null);
        Assert.Contains("1 entrée", model.WorkingTree, StringComparison.Ordinal);
        await GitAsync("-c", "user.name=FrameForge Tests", "-c", "user.email=tests@frameforge.invalid",
            "-c", "commit.gpgsign=false", "-c", "core.hooksPath=" + directory,
            "commit", "--allow-empty", "-m", "Commit réel");
        await model.RefreshCommand.ExecuteAsync(null);
        Assert.Equal("Commit réel", Assert.Single(model.Commits).Subject);

        model.SelectProject(Project(Path.Combine(directory, "missing")));
        await model.LoadingTask;
        Assert.False(model.HasRepository);
        Assert.Empty(model.Branch);
        Assert.Empty(model.Commits);
        Assert.Empty(model.WorkingTree);
        Assert.Contains("manquant", model.Status, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SelectionChangesAndDisposalCancelProbesWithoutStaleResults()
    {
        await GitAsync("init", "--initial-branch=ui-test");
        using var model = new ProjectGitViewModel();
        model.SelectProject(Project(directory));
        var previous = model.LoadingTask;
        model.SelectProject(null);
        await previous;
        Assert.False(model.IsLoading);
        Assert.False(model.HasRepository);
        Assert.Empty(model.Commits);
        Assert.Contains("Sélectionnez", model.Status, StringComparison.Ordinal);

        model.SelectProject(Project(directory));
        previous = model.LoadingTask;
        model.Dispose();
        await previous;
        Assert.False(model.IsLoading);
        Assert.False(model.HasRepository);
        Assert.Contains("Sélectionnez", model.Status, StringComparison.Ordinal);
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);

    private static RecentProject Project(string path) => new("Demo", "test", path, DateTimeOffset.UtcNow);

    private async Task GitAsync(params string[] arguments)
    {
        var startInfo = new ProcessStartInfo("git")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var argument in new[] { "-C", directory }.Concat(arguments))
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = Process.Start(startInfo)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(15));
        await output;
        Assert.True(process.ExitCode == 0, await error);
    }
}

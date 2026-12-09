using FrameForge.Desktop.ViewModels;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.Tests;

public sealed class ProjectScriptsViewModelTests : IDisposable
{
    private readonly string directory = Path.Combine(Environment.CurrentDirectory, $"scripts-test-{Guid.NewGuid():N}");

    public ProjectScriptsViewModelTests()
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "Demo.csproj"), "<Project />");
    }

    [Fact]
    public async Task RunsOnlySelectedPredefinedCommandAndShowsLiveOutputAndCancellation()
    {
        var service = new WaitingService();
        var model = new ProjectScriptsViewModel(service);
        model.SelectProject(Project(directory));
        Assert.Equal(["build", "test", "run"], model.AvailableScripts);
        model.SelectedScript = "test";

        var execution = model.RunCommand.ExecuteAsync(null);
        await service.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal("test", service.Script);
        Assert.Equal(directory, service.Directory);
        Assert.Contains("message", model.Output, StringComparison.Ordinal);
        Assert.Contains("avertissement", model.Output, StringComparison.Ordinal);
        Assert.True(model.CanStop);
        Assert.False(model.CanRun);
        model.StopCommand.Execute(null);
        await execution.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("Commande arrêtée.", model.Status);
        Assert.True(model.CanRun);
        Assert.False(model.CanStop);

        model.SelectedScript = "build; danger";
        Assert.False(model.CanRun);
    }

    [Fact]
    public async Task SwitchingProjectCancelsRunAndDoesNotMixOutput()
    {
        var service = new WaitingService();
        var model = new ProjectScriptsViewModel(service);
        model.SelectProject(Project(directory));
        var execution = model.RunCommand.ExecuteAsync(null);
        await service.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));

        model.SelectProject(Project(Path.Combine(directory, "absent")));
        await execution.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Empty(model.Output);
        Assert.Empty(model.AvailableScripts);
        Assert.Contains("inaccessible", model.Status, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvalidChangedOrUnsupportedProjectCannotRun()
    {
        var service = new WaitingService();
        var model = new ProjectScriptsViewModel(service);
        model.SelectProject(Project(directory));
        File.WriteAllText(Path.Combine(directory, "Other.csproj"), "<Project />");
        await model.RunCommand.ExecuteAsync(null);
        Assert.Contains("Impossible", model.Status, StringComparison.Ordinal);
        Assert.Null(service.Script);

        File.Delete(Path.Combine(directory, "Demo.csproj"));
        File.Delete(Path.Combine(directory, "Other.csproj"));
        File.WriteAllText(Path.Combine(directory, "package.json"), """{"devDependencies":{"vite":"1.0.0"}}""");
        model.SelectProject(null);
        model.SelectProject(Project(directory));
        Assert.Empty(model.AvailableScripts);
        Assert.False(model.CanRun);
        Assert.Contains("Vite", model.Status, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    public async Task DisplaysActualExitCode(int exitCode)
    {
        var model = new ProjectScriptsViewModel(new CompletedService(exitCode));
        model.SelectProject(Project(directory));
        model.SelectedScript = "run";
        await model.RunCommand.ExecuteAsync(null);

        Assert.Contains($"code {exitCode}", model.Status, StringComparison.Ordinal);
        Assert.True(model.CanRun);
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);

    private static RecentProject Project(string path) => new("Demo", "test", path, DateTimeOffset.UtcNow);

    private sealed class WaitingService : IProjectScriptService
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public string? Script { get; private set; }

        public string? Directory { get; private set; }

        public async Task<int> RunAsync(string script, string projectDirectory, TextWriter output, TextWriter error, CancellationToken cancellationToken)
        {
            Script = script;
            Directory = projectDirectory;
            output.WriteLine("message");
            error.WriteLine("avertissement");
            Started.SetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return 0;
        }
    }

    private sealed class CompletedService(int exitCode) : IProjectScriptService
    {
        public Task<int> RunAsync(string script, string projectDirectory, TextWriter output, TextWriter error, CancellationToken cancellationToken) =>
            Task.FromResult(exitCode);
    }
}

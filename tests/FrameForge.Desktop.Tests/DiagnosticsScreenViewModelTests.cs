using FrameForge.Core;
using FrameForge.Desktop.Services;
using FrameForge.Desktop.ViewModels;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.Tests;

public sealed class DiagnosticsScreenViewModelTests
{
    [Fact]
    public async Task DiagnosticShowsRealFindingsAndDeclaredFixVectorWithoutExecutingIt()
    {
        var runner = new FakeRunner { DotnetAvailable = true };
        var shell = CreateShell(runner);
        shell.NavigateToDiagnosticsCommand.Execute(null);
        Assert.True(shell.DiagnosticsScreen.IsActive);
        Assert.Equal("SYSTÈME", shell.CurrentPageSection);
        await shell.DiagnosticsScreen.RefreshCommand.ExecuteAsync(null);

        var screen = shell.DiagnosticsScreen;
        Assert.Contains(screen.Findings, item => item.Finding.Subject == "Modèle Avalonia" && item.Status == "Problème");
        var fix = Assert.Single(screen.Fixes);
        Assert.Equal("dotnet", fix.Executable);
        Assert.Equal(new[] { "new", "install", "Avalonia.Templates" }, fix.Arguments);
        Assert.True(fix.RequiresNetwork);
        Assert.DoesNotContain(runner.Commands, command => command.Arguments.Contains("install"));
        Assert.Contains(screen.ManualActions, action => action.Contains("Node.js", StringComparison.Ordinal));

        var copied = new List<string>();
        shell.ClipboardCopyRequested += text =>
        {
            copied.Add(text);
            return Task.FromResult(ClipboardCopyResult.Success);
        };
        await shell.CopyTextCommand.ExecuteAsync(fix.Executable);
        foreach (var argument in fix.Arguments)
        {
            await shell.CopyTextCommand.ExecuteAsync(argument);
        }

        Assert.Equal(new[] { "dotnet", "new", "install", "Avalonia.Templates" }, copied);
        Assert.DoesNotContain(runner.Commands, command => command.Arguments.Contains("install"));
        shell.NavigateBackCommand.Execute(null);
        Assert.False(screen.IsActive);
        shell.NavigateForwardCommand.Execute(null);
        Assert.True(screen.IsActive);
    }

    [Fact]
    public async Task ProjectFindingsRemainUnverifiedAndSelectionInvalidatesReport()
    {
        var runner = new FakeRunner();
        var screen = CreateShell(runner).DiagnosticsScreen;
        var path = Path.Combine(AppContext.BaseDirectory, "fixtures", "npm-missing-lock");
        screen.SelectedProject = new RecentProject("Exemple", "test", path, DateTimeOffset.UtcNow);
        await screen.RefreshCommand.ExecuteAsync(null);

        Assert.Contains(screen.Findings, item => item.Finding.Subject == "package-lock.json" && item.Status == "Problème");
        Assert.Contains(screen.Findings, item => item.Finding.Kind == LocalDiagnosticFindingKind.DependencyFreshness && item.Status == "Non vérifié");
        Assert.Contains(screen.Findings, item => item.Finding.Kind == LocalDiagnosticFindingKind.SecurityAdvisoryCoverage && item.Status == "Non vérifié");
        Assert.Empty(screen.Fixes);
        Assert.True(screen.HasNoFixes);
        Assert.False(screen.ApplyAllFixesCommand.CanExecute(null));
        Assert.Contains(screen.ManualActions, action => action.Contains("SDK .NET", StringComparison.Ordinal));

        screen.ClearProjectCommand.Execute(null);
        Assert.False(screen.HasReport);
        Assert.Empty(screen.Findings);
        Assert.Empty(screen.ManualActions);
        await screen.RefreshCommand.ExecuteAsync(null);
        Assert.DoesNotContain(screen.Findings, item => item.Finding.Subject == "package-lock.json");
        Assert.Contains("aucun projet", screen.Status);
    }

    [Fact]
    public async Task ChangedSelectionDuringDiagnosticCannotPublishStaleResults()
    {
        var runner = new FakeRunner { Wait = true };
        var screen = CreateShell(runner).DiagnosticsScreen;
        var running = screen.RefreshCommand.ExecuteAsync(null);
        await runner.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        screen.SelectedProject = new RecentProject("Exemple", "test", AppContext.BaseDirectory, DateTimeOffset.UtcNow);
        runner.Release.SetResult();
        await running;

        Assert.False(screen.HasReport);
        Assert.Empty(screen.Fixes);
        Assert.Contains("sélection a changé", screen.Status);
    }

    [Fact]
    public async Task FixRequiresConfirmationAndBulkExecutionUsesOnlyTheDeclaredCommand()
    {
        var deniedRunner = new FakeRunner { DotnetAvailable = true };
        var deniedShell = CreateShell(deniedRunner);
        await deniedShell.DiagnosticsScreen.RefreshCommand.ExecuteAsync(null);
        ConfirmationRequest? deniedRequest = null;
        deniedShell.ConfirmationRequested += request =>
        {
            deniedRequest = request;
            return Task.FromResult(false);
        };

        var deniedFix = Assert.Single(deniedShell.DiagnosticsScreen.Fixes);
        await deniedShell.DiagnosticsScreen.ApplyFixCommand.ExecuteAsync(deniedFix);
        Assert.NotNull(deniedRequest);
        Assert.Contains("Exécutable : dotnet", deniedRequest.Message, StringComparison.Ordinal);
        Assert.Contains("- new", deniedRequest.Message, StringComparison.Ordinal);
        Assert.Contains("Accès réseau requis", deniedRequest.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(
            deniedRunner.Commands,
            command => command.Arguments.SequenceEqual(["new", "install", "Avalonia.Templates"]));
        Assert.Contains("non confirmée", deniedShell.DiagnosticsScreen.Status, StringComparison.Ordinal);

        var acceptedRunner = new FakeRunner { DotnetAvailable = true };
        var acceptedShell = CreateShell(acceptedRunner);
        await acceptedShell.DiagnosticsScreen.RefreshCommand.ExecuteAsync(null);
        acceptedShell.ConfirmationRequested += request =>
        {
            Assert.Contains("Avalonia.Templates", request.Message, StringComparison.Ordinal);
            return Task.FromResult(true);
        };

        await acceptedShell.DiagnosticsScreen.ApplyAllFixesCommand.ExecuteAsync(null);

        var executed = Assert.Single(
            acceptedRunner.Commands,
            command => command.Arguments.SequenceEqual(["new", "install", "Avalonia.Templates"]));
        Assert.Equal("dotnet", executed.Executable);
        Assert.Single(acceptedShell.DiagnosticsScreen.FixResults);
        Assert.False(acceptedShell.DiagnosticsScreen.FixResults[0].Succeeded);
        Assert.Contains("Échec de correction", acceptedShell.DiagnosticsScreen.Status, StringComparison.Ordinal);
    }

    private static MainWindowViewModel CreateShell(FakeRunner runner) =>
        new(null, null, new NoGeneration(), localEnvironmentDoctor: new LocalEnvironmentDoctor(runner));

    private sealed class FakeRunner : ILocalDiagnosticCommandRunner
    {
        public bool DotnetAvailable { get; init; }
        public bool Wait { get; init; }
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public List<(string Executable, IReadOnlyList<string> Arguments)> Commands { get; } = [];

        public async Task<DiagnosticCommandResult> RunAsync(string executable, IReadOnlyList<string> arguments, CancellationToken cancellationToken = default)
        {
            Commands.Add((executable, arguments));
            Started.TrySetResult();
            if (Wait)
            {
                await Release.Task.WaitAsync(cancellationToken);
            }

            if (DotnetAvailable && executable == "dotnet" && arguments.SequenceEqual(["--list-sdks"]))
            {
                return new DiagnosticCommandResult(true, 0, "10.0.404 [/sdk]", "", "");
            }

            return new DiagnosticCommandResult(false, null, "", "", "indisponible");
        }
    }

    private sealed class NoGeneration : IProjectGenerationService
    {
        public Task<ProjectGenerationResult> GenerateAsync(ProjectGenerationPlan plan, bool allowNetwork, CancellationToken cancellationToken, IProgress<ProjectGenerationOutput>? progress = null) =>
            throw new NotSupportedException();
    }
}

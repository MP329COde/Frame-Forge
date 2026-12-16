using FrameForge.Core;
using FrameForge.Desktop.Services;
using FrameForge.Desktop.ViewModels;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.Tests;

public sealed class TerminalScreenViewModelTests
{
    [Theory]
    [InlineData("rm -rf /")]
    [InlineData("frameforge doctor && touch /tmp/unwanted")]
    [InlineData("frameforge doctor --fix")]
    [InlineData("frameforge new demo")]
    [InlineData("frameforge describe \"citation inachevée")]
    [InlineData("frameforge doctor\nwhoami")]
    public async Task UnknownCommandsAndShellSyntaxNeverReachAProcess(string command)
    {
        var terminal = new FrameForgeReadOnlyTerminal(
            FrameworkCatalog.LoadEmbedded(), new LocalEnvironmentDoctor(new NoProcesses()));

        var result = await terminal.ExecuteAsync(command);

        Assert.False(result.Succeeded);
        Assert.NotEmpty(result.Output);
    }

    [Fact]
    public async Task CatalogueAndDescriptionUseTheRealLocalDomain()
    {
        var terminal = new FrameForgeReadOnlyTerminal(
            FrameworkCatalog.LoadEmbedded(), new LocalEnvironmentDoctor(new NoProcesses()));

        var catalogue = await terminal.ExecuteAsync("frameforge catalog search react");
        Assert.True(catalogue.Succeeded);
        Assert.Contains("React", catalogue.Output, StringComparison.Ordinal);
        var detail = await terminal.ExecuteAsync("frameforge catalog show asp-net-core");
        Assert.Contains("ASP.NET Core", detail.Output, StringComparison.Ordinal);
        var analysis = await terminal.ExecuteAsync("frameforge describe \"Une API en ASP.NET Core\"");
        Assert.True(analysis.Succeeded);
        Assert.Contains("ASP.NET Core", analysis.Output, StringComparison.Ordinal);
        var missing = await terminal.ExecuteAsync("frameforge catalog show unknown-framework");
        Assert.False(missing.Succeeded);
    }

    [Fact]
    public async Task HelpRemainsAvailableWithoutACatalogueAndCancellationIsHonored()
    {
        var terminal = new FrameForgeReadOnlyTerminal(null, new LocalEnvironmentDoctor(new NoProcesses()));
        Assert.True((await terminal.ExecuteAsync("frameforge --help")).Succeeded);
        Assert.False((await terminal.ExecuteAsync("frameforge catalog list")).Succeeded);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            terminal.ExecuteAsync("frameforge --help", cancelled.Token));
    }

    [Fact]
    public async Task SuggestionsOnlyFillTheInputUntilExplicitExecution()
    {
        var shell = new MainWindowViewModel(
            FrameworkCatalog.LoadEmbedded(), null, new NoGeneration(),
            localEnvironmentDoctor: new LocalEnvironmentDoctor(new NoProcesses()));
        var screen = shell.TerminalScreen;
        shell.NavigateToTerminalCommand.Execute(null);
        Assert.True(screen.IsActive);
        screen.CommandLine = "catalog search";
        var suggestion = Assert.Single(screen.Suggestions);
        var previousOutput = screen.Output;
        screen.UseSuggestionCommand.Execute(suggestion);
        Assert.Equal(previousOutput, screen.Output);
        await screen.RunCommand.ExecuteAsync(null);
        Assert.Contains("React", screen.Output, StringComparison.Ordinal);
        Assert.False(screen.IsRunning);
        shell.NavigateBackCommand.Execute(null);
        Assert.False(screen.IsActive);
    }

    private sealed class NoProcesses : ILocalDiagnosticCommandRunner
    {
        public Task<DiagnosticCommandResult> RunAsync(
            string executable, IReadOnlyList<string> arguments, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Aucun processus ne doit être lancé par ce test.");
    }

    private sealed class NoGeneration : IProjectGenerationService
    {
        public Task<ProjectGenerationResult> GenerateAsync(
            ProjectGenerationPlan plan, bool allowNetwork, CancellationToken cancellationToken,
            IProgress<ProjectGenerationOutput>? progress = null) =>
            throw new NotSupportedException();
    }
}

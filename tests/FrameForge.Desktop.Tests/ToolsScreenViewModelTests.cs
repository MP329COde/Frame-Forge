using FrameForge.Core;
using FrameForge.Desktop.Services;
using FrameForge.Desktop.ViewModels;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.Tests;

public sealed class ToolsScreenViewModelTests
{
    [Fact]
    public async Task EachOperationRequiresConfirmationOfTheExactSnapshot()
    {
        var executor = new FakeRunner();
        var shell = CreateShell(executor);
        var screen = shell.ToolsScreen;
        screen.Version = "22.11.0";
        var confirmations = new List<ConfirmationRequest>();
        shell.ConfirmationRequested += request =>
        {
            confirmations.Add(request);
            screen.Version = "20.1.0";
            return Task.FromResult(confirmations.Count == 2);
        };

        await screen.ManageCommand.ExecuteAsync(null);
        Assert.Empty(executor.Commands);
        Assert.Contains("non confirmée", screen.ManagementStatus);
        screen.Version = "22.11.0";
        await screen.ManageCommand.ExecuteAsync(null);

        Assert.Equal("fnm install 22.11.0", Assert.Single(executor.Commands));
        Assert.Equal(2, confirmations.Count);
        Assert.Contains("Exécutable : fnm", confirmations[1].Message);
        Assert.Contains("Arguments : install · 22.11.0", confirmations[1].Message);
        Assert.Contains("télécharger", confirmations[1].Message);
        Assert.Contains("code 0", screen.ManagementStatus);
        Assert.Contains("vraie sortie", screen.ManagementOutput);
        Assert.Contains("Inventaire périmé", screen.Status);
    }

    [Fact]
    public async Task InvalidInputAndMissingConfirmationNeverExecute()
    {
        var executor = new FakeRunner();
        var shell = CreateShell(executor);
        var screen = shell.ToolsScreen;
        screen.Version = "latest";
        await screen.ManageCommand.ExecuteAsync(null);
        Assert.Contains("non valide", screen.ManagementStatus);
        screen.Version = "22.11.0";
        await screen.ManageCommand.ExecuteAsync(null);
        Assert.Empty(executor.Commands);
        Assert.Contains("non confirmée", screen.ManagementStatus);
        screen.SelectedManager = "Python (uv)";
        Assert.DoesNotContain("Désinstaller", screen.Actions);
        screen.SelectedAction = "Désinstaller";
        Assert.Contains("indisponible", screen.OperationPreview);
    }

    [Fact]
    public async Task RustupUpdateDisplaysAndExecutesOnlyTheConfirmedInstallVector()
    {
        var executor = new FakeRunner();
        var shell = CreateShell(executor);
        var screen = shell.ToolsScreen;
        screen.SelectedManager = "Rust (rustup)";
        screen.SelectedAction = "Mettre à jour";
        screen.Version = "1.85.0-aarch64-apple-darwin";
        ConfirmationRequest? confirmation = null;
        shell.ConfirmationRequested += request =>
        {
            confirmation = request;
            return Task.FromResult(true);
        };

        await screen.ManageCommand.ExecuteAsync(null);

        Assert.Contains("install · 1.85.0-aarch64-apple-darwin · --no-self-update", confirmation!.Message);
        Assert.Equal("rustup toolchain install 1.85.0-aarch64-apple-darwin --no-self-update", Assert.Single(executor.Commands));
    }

    [Fact]
    public async Task ConfirmedUninstallStillRequiresAValidLocalInventory()
    {
        var executor = new FakeRunner();
        var shell = CreateShell(executor);
        var screen = shell.ToolsScreen;
        screen.SelectedManager = "Rust (rustup)";
        screen.SelectedAction = "Désinstaller";
        screen.Version = "1.85.0-aarch64-apple-darwin";
        var confirmationCount = 0;
        shell.ConfirmationRequested += _ =>
        {
            confirmationCount++;
            return Task.FromResult(true);
        };

        await screen.ManageCommand.ExecuteAsync(null);

        Assert.Equal(1, confirmationCount);
        Assert.Empty(executor.Commands);
        Assert.Contains("Inventaire rustup non reconnu", screen.ManagementStatus);
    }

    [Fact]
    public async Task ShowsRealFailureAndOutput()
    {
        var executor = new FakeRunner
        {
            Result = new DiagnosticCommandResult(true, 7, "sortie", "erreur réelle", "")
        };
        var shell = CreateShell(executor);
        shell.ConfirmationRequested += _ => Task.FromResult(true);
        shell.ToolsScreen.Version = "22.11.0";
        await shell.ToolsScreen.ManageCommand.ExecuteAsync(null);
        Assert.Contains("code 7", shell.ToolsScreen.ManagementStatus);
        Assert.Contains("erreur réelle", shell.ToolsScreen.ManagementStatus);
        Assert.Contains("sortie", shell.ToolsScreen.ManagementOutput);
    }

    [Fact]
    public async Task FailedConfirmationCannotLaunchTheCommand()
    {
        var executor = new FakeRunner();
        var shell = CreateShell(executor);
        shell.ConfirmationRequested += _ => throw new InvalidOperationException("dialogue indisponible");
        shell.ToolsScreen.Version = "22.11.0";
        await shell.ToolsScreen.ManageCommand.ExecuteAsync(null);
        Assert.Empty(executor.Commands);
        Assert.Contains("dialogue indisponible", shell.ToolsScreen.ManagementStatus);
    }

    [Fact]
    public async Task TimeoutKeepsActualOutputAndFailure()
    {
        var executor = new FakeRunner
        {
            Result = new DiagnosticCommandResult(false, null, "sortie partielle", "erreur partielle", "délai dépassé")
        };
        var shell = CreateShell(executor);
        shell.ConfirmationRequested += _ => Task.FromResult(true);
        shell.ToolsScreen.Version = "22.11.0";
        await shell.ToolsScreen.ManageCommand.ExecuteAsync(null);
        Assert.Contains("délai dépassé", shell.ToolsScreen.ManagementStatus);
        Assert.Contains("sortie partielle", shell.ToolsScreen.ManagementOutput);
        Assert.Contains("erreur partielle", shell.ToolsScreen.ManagementOutput);
    }

    [Fact]
    public async Task CancellationIsForwardedAndDoesNotClaimSuccess()
    {
        var executor = new FakeRunner { Wait = true };
        var shell = CreateShell(executor);
        shell.ConfirmationRequested += _ => Task.FromResult(true);
        shell.ToolsScreen.Version = "22.11.0";
        var run = shell.ToolsScreen.ManageCommand.ExecuteAsync(null);
        await executor.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(shell.ToolsScreen.CanStop);
        shell.ToolsScreen.StopCommand.Execute(null);
        await run.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Contains("interrompue", shell.ToolsScreen.ManagementStatus);
        Assert.False(shell.ToolsScreen.CanStop);
    }

    [Fact]
    public async Task CancellationShowsPartialOutputReturnedByRunner()
    {
        var executor = new FakeRunner { Wait = true, CancelAsResult = true };
        var shell = CreateShell(executor);
        shell.ConfirmationRequested += _ => Task.FromResult(true);
        shell.ToolsScreen.Version = "22.11.0";
        var run = shell.ToolsScreen.ManageCommand.ExecuteAsync(null);
        await executor.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        shell.ToolsScreen.StopCommand.Execute(null);
        await run.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Contains("interrompue", shell.ToolsScreen.ManagementStatus);
        Assert.Contains("erreur partielle", shell.ToolsScreen.ManagementOutput);
    }

    private static MainWindowViewModel CreateShell(FakeRunner executor) =>
        new(null, null, new NoGeneration(), runtimeManager: new LocalRuntimeManager(new FakeRunner(), executor));

    private sealed class FakeRunner : ILocalDiagnosticCommandRunner
    {
        public List<string> Commands { get; } = [];

        public DiagnosticCommandResult Result { get; init; } = new(true, 0, "vraie sortie", "", "");

        public bool Wait { get; init; }

        public bool CancelAsResult { get; init; }

        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<DiagnosticCommandResult> RunAsync(string executable, IReadOnlyList<string> arguments, CancellationToken cancellationToken = default)
        {
            Commands.Add($"{executable} {string.Join(" ", arguments)}");
            Started.TrySetResult();
            if (Wait)
            {
                try
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                }
                catch (OperationCanceledException) when (CancelAsResult)
                {
                    return new DiagnosticCommandResult(false, null, "", "erreur partielle", "Opération interrompue.");
                }
            }

            return Result;
        }
    }

    private sealed class NoGeneration : IProjectGenerationService
    {
        public Task<ProjectGenerationResult> GenerateAsync(ProjectGenerationPlan plan, bool allowNetwork, CancellationToken cancellationToken, IProgress<ProjectGenerationOutput>? progress = null) =>
            throw new NotSupportedException();
    }
}

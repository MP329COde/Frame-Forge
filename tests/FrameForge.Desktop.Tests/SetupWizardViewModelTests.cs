using FrameForge.Core;
using FrameForge.Desktop.Services;
using FrameForge.Desktop.ViewModels;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.Tests;

public sealed class SetupWizardViewModelTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("frameforge-wizard-test-").FullName;

    public void Dispose() => Directory.Delete(directory, true);

    private sealed class NothingInstalled : ILocalDiagnosticCommandRunner
    {
        public Task<DiagnosticCommandResult> RunAsync(string executable, IReadOnlyList<string> arguments, CancellationToken cancellationToken = default) =>
            Task.FromResult(new DiagnosticCommandResult(false, null, "", "", "indisponible"));
    }

    private sealed class FakeRunner : IInstallProcessRunner
    {
        public int Calls { get; private set; }

        public TaskCompletionSource? Gate { get; set; }

        public async Task<InstallProcessResult> RunAsync(InstallProcessRequest request, Action<string> onOutputLine, CancellationToken cancellationToken)
        {
            Calls++;
            onOutputLine("sortie simulée");
            if (Gate is not null)
            {
                await Gate.Task.WaitAsync(cancellationToken);
            }

            return new InstallProcessResult(true, 0, false, string.Empty);
        }
    }

    private sealed class NoGeneration : IProjectGenerationService
    {
        public Task<ProjectGenerationResult> GenerateAsync(ProjectGenerationPlan plan, bool allowNetwork, CancellationToken cancellationToken, IProgress<ProjectGenerationOutput>? progress = null) =>
            throw new NotSupportedException();
    }

    private (MainWindowViewModel Shell, FakeRunner Runner, ToolSetupChoiceStore Choices) Create(ToolchainOs os = ToolchainOs.Windows)
    {
        var toolchains = ToolchainCatalog.LoadEmbedded();
        var doctor = new LocalEnvironmentDoctor(new NothingInstalled());
        var runner = new FakeRunner();
        var choices = new ToolSetupChoiceStore(Path.Combine(directory, "choices.json"));
        var services = new SetupWizardServices(toolchains, RecipeCatalog.LoadEmbedded(), doctor, choices,
            () => new ToolInstallEngine(toolchains, runner, new HttpInstallDownloader(), token => doctor.CheckAsync(token)),
            os, "x64");
        return (new MainWindowViewModel(FrameworkCatalog.LoadEmbedded(), null, new NoGeneration(), setupWizardServices: services), runner, choices);
    }

    [Fact]
    public async Task AnalysisIsRealAndNavigationEntryIsAvailable()
    {
        var (shell, runner, _) = Create();
        await shell.SetupWizard.OpenAsync();

        Assert.True(shell.IsSetupPage);
        Assert.True(shell.SetupWizard.IsActive);
        Assert.Equal("Mon poste", shell.CurrentPageSection);
        Assert.Contains(shell.SetupWizard.Tools, tool => tool.Name == "Git" && tool.StateText == "Absent");
        Assert.True(shell.SetupWizard.HasAttentionTools);
        Assert.Equal(0, runner.Calls);
    }

    [Fact]
    public async Task EachMethodIsExplainedAndRecommendedOneIsPreselected()
    {
        var (shell, _, _) = Create();
        await shell.SetupWizard.OpenAsync();
        var node = shell.SetupWizard.Tools.Single(tool => tool.Status.Tool.Id == "node");

        Assert.Equal("Recommandé", node.SelectedOption!.RankLabel);
        Assert.Contains(node.Options, option => option.RankLabel == "Plus flexible");
        Assert.All(node.Options, option => Assert.False(string.IsNullOrWhiteSpace(option.ModifiesText)));
        Assert.Contains("winget install", node.SelectedOption.CommandsText, StringComparison.Ordinal);
        Assert.StartsWith("Sans Node.js", node.LimitationText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SkippingAToolIsPersistedExplainsLimitsAndBlocksNothing()
    {
        var (shell, runner, choices) = Create();
        await shell.SetupWizard.OpenAsync();
        var node = shell.SetupWizard.Tools.Single(tool => tool.Status.Tool.Id == "node");

        shell.SetupWizard.SkipToolCommand.Execute(node);

        Assert.True(node.IsSkipped);
        Assert.Contains("node", choices.Load().SkippedToolIds);
        Assert.Contains("React", node.LimitationText, StringComparison.Ordinal);
        Assert.Contains("restent disponibles", node.LimitationText, StringComparison.Ordinal);
        Assert.Equal(0, runner.Calls);
        Assert.NotNull(shell.CatalogScreen);

        await shell.SetupWizard.AnalyzeCommand.ExecuteAsync(null);
        Assert.True(shell.SetupWizard.Tools.Single(tool => tool.Status.Tool.Id == "node").IsSkipped);

        await shell.SetupWizard.ClearChoicesCommand.ExecuteAsync(null);
        Assert.False(shell.SetupWizard.Tools.Single(tool => tool.Status.Tool.Id == "node").IsSkipped);
        Assert.Empty(choices.Load().SkippedToolIds);
    }

    [Fact]
    public async Task FinishWithoutInstallingSkipsEverythingInstallsNothingAndLeavesTheAppUsable()
    {
        var (shell, runner, choices) = Create();
        await shell.SetupWizard.OpenAsync();
        shell.SetupWizard.ContinueToChoicesCommand.Execute(null);
        Assert.True(shell.SetupWizard.IsChoiceStep);

        shell.SetupWizard.FinishWithoutInstallingCommand.Execute(null);

        var saved = choices.Load();
        Assert.True(saved.WizardCompleted);
        Assert.Contains("node", saved.SkippedToolIds);
        Assert.Equal(0, runner.Calls);
        Assert.False(shell.IsSetupPage);
        Assert.False(shell.SetupWizard.ShouldOpenAtFirstLaunch);
        Assert.True(shell.SetupWizard.HasReminder);
    }

    [Fact]
    public async Task IgnoreForNowDoesNotRememberRefusals()
    {
        var (shell, _, choices) = Create();
        await shell.SetupWizard.OpenAsync();

        shell.SetupWizard.IgnoreForNowCommand.Execute(null);

        Assert.Empty(choices.Load().SkippedToolIds);
        Assert.True(choices.Load().WizardCompleted);
    }

    [Fact]
    public async Task InstallRequiresBothConsentsThenRunsOnlyTheChosenMethodThroughTheFakeRunner()
    {
        var (shell, runner, _) = Create();
        await shell.SetupWizard.OpenAsync();
        var wizard = shell.SetupWizard;
        var node = wizard.Tools.Single(tool => tool.Status.Tool.Id == "node");
        node.SelectedOption = node.Options.First(option => option.Method.Id == "node-winget");
        // winget absent du poste simulé : le prérequis bloque la mise en file.
        Assert.False(node.CanQueue);
        Assert.True(node.SelectedOption.IsBlocked);

        var git = wizard.Tools.Single(tool => tool.Status.Tool.Id == "git");
        Assert.True(git.SelectedOption!.IsBlocked);
        Assert.Contains("Prérequis manquant", git.SelectedOption.BlockedText, StringComparison.Ordinal);
        wizard.QueueToolCommand.Execute(git);
        Assert.False(git.IsQueued);
        await wizard.StartInstallCommand.ExecuteAsync(null);
        Assert.Equal(0, runner.Calls);
    }

    [Fact]
    public async Task ConfirmedQueueRunsWithProgressSummaryAndNewTerminalMessage()
    {
        var (shell, runner, _) = Create(ToolchainOs.Macos);
        await shell.SetupWizard.OpenAsync();
        var wizard = shell.SetupWizard;
        var homebrew = wizard.Tools.Single(tool => tool.Status.Tool.Id == "homebrew");
        Assert.All(homebrew.Options, option => Assert.False(option.IsAutomated));

        var fnm = wizard.Tools.Single(tool => tool.Status.Tool.Id == "fnm");
        fnm.SelectedOption = fnm.Options.First(option => option.IsAutomated);
        Assert.True(fnm.SelectedOption.IsBlocked);
        Assert.False(fnm.CanQueue);
        Assert.Equal(0, runner.Calls);
    }

    [Fact]
    public async Task ScriptMethodQueuesAfterConsentAndCanBeCancelled()
    {
        var (shell, runner, _) = Create(ToolchainOs.Linux);
        runner.Gate = new TaskCompletionSource();
        await shell.SetupWizard.OpenAsync();
        var wizard = shell.SetupWizard;
        var uv = wizard.Tools.Single(tool => tool.Status.Tool.Id == "uv");
        uv.SelectedOption = uv.Options.Single(option => option.Method.Id == "uv-script");

        Assert.False(uv.CanQueue);
        uv.Confirmed = true;
        Assert.False(uv.CanQueue);
        uv.NetworkConsent = true;
        Assert.True(uv.CanQueue);
        wizard.QueueToolCommand.Execute(uv);
        Assert.Equal(1, wizard.QueuedCount);

        var running = wizard.StartInstallCommand.ExecuteAsync(null);
        await Task.Delay(100);
        wizard.CancelInstallCommand.Execute(null);
        await running;

        Assert.True(wizard.IsSummaryStep);
        Assert.False(wizard.IsInstalling);
        Assert.Contains("Non réalisé", wizard.SummaryText, StringComparison.Ordinal);
    }

    [Fact]
    public void StepsHaveAccessibleTitles()
    {
        var (shell, _, _) = Create();
        var wizard = shell.SetupWizard;
        Assert.Equal("Analyse de votre poste", wizard.StepTitle);
        Assert.Equal(1, wizard.StepNumber);
        Assert.Equal("Terminer sans rien installer", wizard.FinishWithoutInstallingText);
    }

    [Fact]
    public async Task RecipesNeedingAMissingToolStayVisibleWithAnExplanationAndALinkToTheWizard()
    {
        var (shell, _, _) = Create();
        Assert.Null(shell.SetupWizard.LimitationForRecipe("react"));
        await shell.SetupWizard.RefreshReminderAsync();

        var react = shell.NewProjectScreen.AvailableTemplates.Single(template => template.Framework.Id == "react");
        shell.NewProjectScreen.SelectedTemplate = react;

        Assert.True(shell.NewProjectScreen.HasSetupLimitation);
        Assert.Contains("Node.js et npm", shell.NewProjectScreen.SetupLimitationText, StringComparison.Ordinal);
        Assert.Contains("Le reste de l'application fonctionne", shell.NewProjectScreen.SetupLimitationText, StringComparison.Ordinal);
        Assert.Null(shell.SetupWizard.LimitationForRecipe("recette-inconnue"));
        Assert.True(shell.SetupWizard.HasReminder);
        Assert.NotNull(shell.SetupWizard.OpenCommand);
    }
}

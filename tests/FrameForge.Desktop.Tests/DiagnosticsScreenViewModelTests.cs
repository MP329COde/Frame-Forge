using FrameForge.Core;
using FrameForge.Desktop.Services;
using FrameForge.Desktop.ViewModels;
using FrameForge.Infrastructure;
using System.Net;

namespace FrameForge.Desktop.Tests;

public sealed class DiagnosticsScreenViewModelTests
{
    [Fact]
    public void DependencySummaryUsesOnlyMatchingProjectAndUpdatesFromActualAssessments()
    {
        var shell = CreateShell(new FakeRunner());
        var screen = shell.DiagnosticsScreen;
        var dependencies = shell.DependenciesScreen;
        var project = new RecentProject("Projet A", "test",
            Path.Combine(AppContext.BaseDirectory, "fixtures", "npm-missing-lock"), DateTimeOffset.UtcNow);
        var other = new RecentProject("Projet B", "test", AppContext.BaseDirectory, DateTimeOffset.UtcNow);
        var changes = new List<string?>();
        screen.PropertyChanged += (_, args) => changes.Add(args.PropertyName);
        Assert.Contains("Choisissez un projet", screen.DependencySummary, StringComparison.Ordinal);
        screen.SelectedProject = project;
        dependencies.SelectedProject = other;
        dependencies.Dependencies.Clear();
        dependencies.Dependencies.Add(Dependency("other", PackageRegistryStatus.Available,
            DependencyUpdateStatus.UpdateAvailable, PackageAdvisoryStatus.Verified, true));
        Assert.Contains("Aucun résultat disponible", screen.DependencySummary, StringComparison.Ordinal);
        Assert.DoesNotContain("1 paquet", screen.DependencySummary, StringComparison.Ordinal);

        dependencies.SelectedProject = project;
        dependencies.Dependencies.Clear();
        Assert.Contains("Aucune dépendance", screen.DependencySummary, StringComparison.Ordinal);
        var unavailable = Dependency("indisponible", PackageRegistryStatus.Unverified,
            DependencyUpdateStatus.Unverified, PackageAdvisoryStatus.Unverified, false);
        dependencies.Dependencies.Add(unavailable with { UpdateAssessment = null });
        Assert.Contains("Mises à jour inconnues", screen.DependencySummary, StringComparison.Ordinal);
        Assert.Contains("Avis inconnus", screen.DependencySummary, StringComparison.Ordinal);
        changes.Clear();
        dependencies.Dependencies[0] = unavailable;
        Assert.Contains(nameof(screen.DependencySummary), changes);
        Assert.Contains("Versions : 0 vérifiée(s), 1 inconnue(s)", screen.DependencySummary, StringComparison.Ordinal);
        Assert.Contains("Mises à jour inconnues", screen.DependencySummary, StringComparison.Ordinal);
        Assert.Contains("Avis inconnus", screen.DependencySummary, StringComparison.Ordinal);

        var available = Dependency("disponible", PackageRegistryStatus.Available,
            DependencyUpdateStatus.UpdateAvailable, PackageAdvisoryStatus.Verified, true);
        dependencies.Dependencies.Add(available);
        Assert.Contains("Versions : 1 vérifiée(s), 1 inconnue(s)", screen.DependencySummary, StringComparison.Ordinal);
        Assert.Contains("1 paquet(s) avec mise à jour", screen.DependencySummary, StringComparison.Ordinal);
        Assert.Contains("Avis : 1 vérifié(s), 1 inconnus", screen.DependencySummary, StringComparison.Ordinal);
        Assert.Contains("1 paquet(s) avec avis OSV", screen.DependencySummary, StringComparison.Ordinal);
        Assert.Contains("inventaire potentiellement incomplet", screen.DependencySummary, StringComparison.OrdinalIgnoreCase);

        dependencies.Dependencies[1] = available with { UpdateAssessment = unavailable.UpdateAssessment };
        Assert.Contains("Versions : 0 vérifiée(s), 2 inconnue(s)", screen.DependencySummary, StringComparison.Ordinal);
        Assert.Contains("Avis inconnus", screen.DependencySummary, StringComparison.Ordinal);
        dependencies.Dependencies[0] = Dependency("avis-seul", PackageRegistryStatus.Unverified,
            DependencyUpdateStatus.Unverified, PackageAdvisoryStatus.Verified, true);
        Assert.Contains("Mises à jour inconnues", screen.DependencySummary, StringComparison.Ordinal);
        Assert.Contains("Avis : 1 vérifié(s), 1 inconnus", screen.DependencySummary, StringComparison.Ordinal);
        Assert.Contains(nameof(screen.DependencySummary), changes);
        dependencies.SelectedProject = other;
        Assert.Contains("Aucun résultat disponible", screen.DependencySummary, StringComparison.Ordinal);
        screen.ClearProjectCommand.Execute(null);
        Assert.Contains("Choisissez un projet", screen.DependencySummary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ConfirmedVersionsShowOnlyComparableToolResults()
    {
        var runner = new FakeRunner { DotnetAvailable = true };
        var shell = CreateShell(runner);
        shell.ConfirmationRequested += _ => Task.FromResult(true);
        var screen = new DiagnosticsScreenViewModel(shell, new LocalEnvironmentDoctor(runner),
            new OfficialToolVersionService(new HttpClient(new VersionHandler())));
        await screen.RefreshCommand.ExecuteAsync(null);
        await screen.CheckVersionsCommand.ExecuteAsync(null);
        Assert.Equal(3, screen.OfficialVersions.Count);
        Assert.Contains(screen.OfficialVersions, item => item.Version.Tool == OfficialTool.DotnetSdk
            && item.Comparison == OfficialVersionComparison.Older && item.Local.Contains("10.0.404", StringComparison.Ordinal));
        Assert.Contains(screen.OfficialVersions, item => item.Version.Tool == OfficialTool.Npm
            && item.Comparison == OfficialVersionComparison.Unknown);
        Assert.Contains("compatibilité", screen.VersionStatus, StringComparison.Ordinal);
    }

    [Fact]
    public async Task VersionsRequireConfirmationAndSelectionChangeRejectsPendingResults()
    {
        var runner = new FakeRunner { DotnetAvailable = true };
        var shell = CreateShell(runner);
        var handler = new WaitingHandler();
        var screen = new DiagnosticsScreenViewModel(shell, new LocalEnvironmentDoctor(runner),
            new OfficialToolVersionService(new HttpClient(handler)));
        await screen.RefreshCommand.ExecuteAsync(null);
        shell.ConfirmationRequested += _ => Task.FromResult(false);
        await screen.CheckVersionsCommand.ExecuteAsync(null);
        Assert.Equal(0, handler.Count);
        Assert.Empty(screen.OfficialVersions);

        var acceptedShell = CreateShell(runner);
        acceptedShell.ConfirmationRequested += _ => Task.FromResult(true);
        screen = new DiagnosticsScreenViewModel(acceptedShell, new LocalEnvironmentDoctor(runner),
            new OfficialToolVersionService(new HttpClient(handler)));
        await screen.RefreshCommand.ExecuteAsync(null);
        var running = screen.CheckVersionsCommand.ExecuteAsync(null);
        await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        screen.SelectedProject = new RecentProject("Exemple", "test", AppContext.BaseDirectory, DateTimeOffset.UtcNow);
        handler.Release.TrySetResult();
        await running;
        Assert.Empty(screen.OfficialVersions);
        Assert.False(screen.HasReport);
    }

    [Fact]
    public void OpenDependenciesSelectsTheSameProjectWithoutConsultingTheNetwork()
    {
        var shell = CreateShell(new FakeRunner());
        var screen = shell.DiagnosticsScreen;
        Assert.False(screen.OpenDependenciesCommand.CanExecute(null));
        var project = new RecentProject("Exemple", "test", AppContext.BaseDirectory, DateTimeOffset.UtcNow);
        screen.SelectedProject = project;
        screen.OpenDependenciesCommand.Execute(null);
        Assert.Equal(project, shell.DependenciesScreen.SelectedProject);
        Assert.True(shell.IsDependenciesPage);
    }

    [Fact]
    public async Task DiagnosticShowsRealFindingsAndDeclaredFixVectorWithoutExecutingIt()
    {
        var runner = new FakeRunner { DotnetAvailable = true };
        var shell = CreateShell(runner);
        shell.NavigateToDiagnosticsCommand.Execute(null);
        Assert.True(shell.DiagnosticsScreen.IsActive);
        Assert.Equal("Mon poste", shell.CurrentPageSection);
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

    private static DependencyItem Dependency(string name, PackageRegistryStatus registry, DependencyUpdateStatus update,
        PackageAdvisoryStatus advisory, bool hasAdvisory)
    {
        var input = new PackageUpdateInput(name, PackageEcosystem.Npm, "1.0.0", "1.0.0",
            "package.json", PackageDeclarationStyle.NpmManifest);
        var advisories = hasAdvisory
            ? new[] { new PackageAdvisory("OSV-1", "", new Uri("https://osv.dev/")) }
            : Array.Empty<PackageAdvisory>();
        var check = new PackageRegistryCheck(registry, "", [],
            new DependencyUpdateDecision(update, "1.0.0", "1.0.1", ""),
            advisory, "", advisories, null);
        return new DependencyItem(name, "npm", "1.0.0", "package.json", "1.0.0", "",
            input, new DependencyUpdateAssessment(input, check));
    }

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

    private sealed class WaitingHandler : HttpMessageHandler
    {
        public int Count { get; private set; }
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Count++;
            Started.TrySetResult();
            await Release.Task.WaitAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") };
        }
    }

    private sealed class VersionHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var json = request.RequestUri!.Host switch
            {
                "builds.dotnet.microsoft.com" => """{"releases-index":[{"latest-sdk":"10.0.500"}]}""",
                "nodejs.org" => """[{"version":"v24.0.0"}]""",
                _ => """{"version":"11.0.0"}"""
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) });
        }
    }
}

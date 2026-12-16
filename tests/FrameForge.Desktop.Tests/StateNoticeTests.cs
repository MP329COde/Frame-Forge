using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FrameForge.Desktop.Controls;
using FrameForge.Desktop.ViewModels;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.Tests;

[Collection("Avalonia UI")]
public sealed class StateNoticeTests
{
    [Theory]
    [InlineData(StateNoticeKind.Empty, false, "empty-state")]
    [InlineData(StateNoticeKind.Loading, true, "empty-state")]
    [InlineData(StateNoticeKind.Error, false, "error-card")]
    [InlineData(StateNoticeKind.Offline, false, "empty-state")]
    public async Task NoticeRendersTheStyleAndProgressBarMatchingItsKind(
        StateNoticeKind kind, bool hasProgress, string expectedClass)
    {
        using var session = HeadlessUnitTestSession.StartNew(
            typeof(UiTestApplication), AvaloniaTestIsolationLevel.PerTest);
        await session.Dispatch(() =>
        {
            var notice = new StateNotice { Kind = kind, Title = "Titre", Message = "Détail" };
            var window = new Window { Width = 600, Height = 300, Content = notice };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            try
            {
                var border = Assert.Single(notice.GetVisualDescendants().OfType<Border>(),
                    candidate => candidate.Classes.Contains(expectedClass));
                Assert.NotNull(border);
                Assert.Equal(hasProgress, notice.GetVisualDescendants().OfType<ProgressBar>().Any());
                Assert.Contains(notice.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == "Titre");
                Assert.Contains(notice.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == "Détail");
                Assert.Equal("Titre", AutomationProperties.GetName(notice));
                Assert.Equal(
                    kind == StateNoticeKind.Error ? AutomationLiveSetting.Assertive : AutomationLiveSetting.Polite,
                    AutomationProperties.GetLiveSetting(notice));
            }
            finally
            {
                window.Close();
            }
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ServicesViewShowsTheErrorNoticeOnlyWhenRefreshReallyFails()
    {
        var directory = Path.Combine(Directory.GetCurrentDirectory(), $"frameforge-ui-states-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var lifecycle = new ControllableLifecycle();
            using var session = HeadlessUnitTestSession.StartNew(
                typeof(UiTestApplication), AvaloniaTestIsolationLevel.PerTest);
            await session.Dispatch(async () =>
            {
                var window = UiTestApplication.CreateWindow(directory, serviceLifecycle: lifecycle);
                try
                {
                    window.Show();
                    var shell = Assert.IsType<MainWindowViewModel>(window.DataContext);
                    UiTestApplication.Navigate(shell, "Services");
                    await shell.ServicesScreen.RefreshCommand.ExecuteAsync(null);
                    Dispatcher.UIThread.RunJobs();
                    Assert.False(IsShown(window, "Opération sur les services impossible"));
                    Assert.False(IsShown(window, "Opération locale en cours"));

                    lifecycle.Fail = true;
                    await shell.ServicesScreen.RefreshCommand.ExecuteAsync(null);
                    Dispatcher.UIThread.RunJobs();
                    Assert.True(IsShown(window, "Opération sur les services impossible"));
                    var notice = window.GetVisualDescendants().OfType<StateNotice>()
                        .Single(candidate => candidate.Title == "Opération sur les services impossible");
                    Assert.Equal(StateNoticeKind.Error, notice.Kind);
                    Assert.Contains("Actualisation impossible", notice.Message);

                    lifecycle.Fail = false;
                    await shell.ServicesScreen.RefreshCommand.ExecuteAsync(null);
                    Dispatcher.UIThread.RunJobs();
                    Assert.False(IsShown(window, "Opération sur les services impossible"));
                }
                finally
                {
                    window.Close();
                }
            }, CancellationToken.None);
        }
        finally
        {
            TestCleanup.DeleteDirectory(directory);
        }
    }

    [Fact]
    public async Task DependenciesViewShowsEmptyStateUntilAProjectIsSelected()
    {
        var directory = Path.Combine(Directory.GetCurrentDirectory(), $"frameforge-ui-states-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            using var session = HeadlessUnitTestSession.StartNew(
                typeof(UiTestApplication), AvaloniaTestIsolationLevel.PerTest);
            await session.Dispatch(() =>
            {
                var window = UiTestApplication.CreateWindow(directory);
                try
                {
                    window.Show();
                    var shell = Assert.IsType<MainWindowViewModel>(window.DataContext);
                    UiTestApplication.Navigate(shell, "Dépendances");
                    Dispatcher.UIThread.RunJobs();
                    Assert.True(shell.DependenciesScreen.HasNoSelectedProject);
                    Assert.True(IsShown(window, "Aucun projet sélectionné"));
                    Assert.False(IsShown(window, "Hors ligne"));
                    Assert.False(IsShown(window, "Aucune dépendance lue"));
                }
                finally
                {
                    window.Close();
                }
            }, CancellationToken.None);
        }
        finally
        {
            TestCleanup.DeleteDirectory(directory);
        }
    }

    [Fact]
    public async Task EveryStatefulScreenDeclaresItsNoticesInTheView()
    {
        var expected = new Dictionary<string, string[]>
        {
            ["ActivityView.axaml"] = ["IsBusy", "HasLoadError", "HasNoStore"],
            ["ProjectsView.axaml"] = ["IsHistoryLoading", "HasProjectHistoryError"],
            ["ServicesView.axaml"] = ["IsLoading", "HasError", "IsNetworkRefused", "HasNoServices"],
            ["ToolsView.axaml"] = ["IsRefreshing", "IsManaging", "HasRefreshError", "HasNoChecks"],
            ["TerminalView.axaml"] = ["IsRunning", "HasFailed"],
            ["DiagnosticsView.axaml"] = ["IsLocalWorkInProgress", "HasDiagnosticError", "IsCheckingVersions",
                "IsVersionLookupOffline", "HasVersionLookupError"],
            ["DependenciesView.axaml"] = ["HasNoSelectedProject", "HasNoDependencies", "IsNetworkOffline"]
        };
        foreach (var (file, bindings) in expected)
        {
            var view = await File.ReadAllTextAsync(Path.Combine(
                AppContext.BaseDirectory, "brand-assets", "views", file));
            foreach (var binding in bindings)
            {
                Assert.Contains($"<controls:StateNotice IsVisible=\"{{Binding {binding}}}\"", view,
                    StringComparison.Ordinal);
            }
        }
    }

    private static bool IsShown(Window window, string title) =>
        window.GetVisualDescendants().OfType<StateNotice>()
            .Any(notice => notice.Title == title && notice.IsEffectivelyVisible);

    private sealed class ControllableLifecycle : IContainerServiceLifecycle
    {
        public bool Fail { get; set; }

        public Task<IReadOnlyList<ContainerServiceStatus>> ListAsync(CancellationToken cancellationToken = default) =>
            Fail
                ? throw new IOException("docker indisponible")
                : Task.FromResult<IReadOnlyList<ContainerServiceStatus>>(
                    [new("mailpit", "Mailpit", "image", "absent")]);

        public string Describe(string service, string action) => $"plan {service} {action}";

        public Task<ContainerServiceResult> ExecuteAsync(string service, string action, bool dryRun, bool confirmed,
            bool allowNetwork, CancellationToken cancellationToken = default) =>
            Task.FromResult(new ContainerServiceResult(true, "terminé"));
    }
}

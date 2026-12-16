using FrameForge.Core;
using FrameForge.Desktop.Services;
using FrameForge.Desktop.ViewModels;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.Tests;

public sealed class ServicesScreenTests
{
    [Fact]
    public async Task StartingShowsPlanThenRequiresSeparateNetworkConsent()
    {
        var shell = CreateShell();
        var backend = new FakeLifecycle();
        var screen = new ServicesScreenViewModel(shell, backend);
        var requests = new List<ConfirmationRequest>();
        shell.ConfirmationRequested += request =>
        {
            requests.Add(request);
            return Task.FromResult(requests.Count == 1);
        };

        await screen.StartCommand.ExecuteAsync(null);

        Assert.Equal(2, requests.Count);
        Assert.Contains("plan mailpit up", requests[0].Message);
        Assert.Contains("réseau", requests[1].Title, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(backend.Actions);
        Assert.Contains("refusé", screen.Status);
    }

    [Fact]
    public async Task ConfirmedStartRefreshesRealStateAndCancellationIsAvailable()
    {
        var shell = CreateShell();
        var backend = new FakeLifecycle();
        var screen = new ServicesScreenViewModel(shell, backend);
        shell.ConfirmationRequested += _ => Task.FromResult(true);

        await screen.StartAllCommand.ExecuteAsync(null);
        Assert.Equal(["up"], backend.Actions);
        Assert.True(backend.AllowNetwork);
        Assert.Equal("actif", Assert.Single(screen.Services).State);
        Assert.Equal(1, backend.RefreshCount);

        backend.WaitForCancellation = true;
        var pending = screen.StartCommand.ExecuteAsync(null);
        Assert.True(screen.CanCancel);
        screen.CancelCommand.Execute(null);
        await pending;
        Assert.Contains("annulée", screen.Status);
        Assert.False(screen.IsBusy);
    }

    [Fact]
    public async Task LogsRequireExplicitConfirmationAndCanBeHidden()
    {
        var shell = CreateShell();
        var backend = new FakeLifecycle();
        var screen = new ServicesScreenViewModel(shell, backend);
        shell.ConfirmationRequested += _ => Task.FromResult(false);
        await screen.ReadLogsCommand.ExecuteAsync(null);
        Assert.Empty(backend.Actions);
        Assert.False(screen.HasLogs);

        var permittedShell = CreateShell();
        permittedShell.ConfirmationRequested += _ => Task.FromResult(true);
        var permitted = new ServicesScreenViewModel(permittedShell, backend);
        await permitted.ReadLogsCommand.ExecuteAsync(null);
        Assert.Equal("journal privé", permitted.Logs);
        permitted.ClearLogsCommand.Execute(null);
        Assert.False(permitted.HasLogs);
    }

    [Fact]
    public async Task CopyUsesExistingClipboardCallbackAndRefreshSurfacesErrors()
    {
        var shell = CreateShell();
        string? copied = null;
        shell.ClipboardCopyRequested += text =>
        {
            copied = text;
            return Task.FromResult(ClipboardCopyResult.Success);
        };
        var backend = new FakeLifecycle { FailRefresh = true };
        var screen = new ServicesScreenViewModel(shell, backend);
        await screen.CopyUrlCommand.ExecuteAsync(null);
        Assert.Equal(ServicesScreenViewModel.MailpitUrl, copied);
        await screen.RefreshCommand.ExecuteAsync(null);
        Assert.Contains("impossible", screen.Status);
        Assert.False(screen.IsBusy);
    }

    [Fact]
    public async Task ActivationRefreshesAndLeavingHidesPrivateLogs()
    {
        var shell = CreateShell();
        var backend = new FakeLifecycle();
        var screen = new ServicesScreenViewModel(shell, backend);
        shell.ConfirmationRequested += _ => Task.FromResult(true);
        shell.CurrentPage = ServicesScreenViewModel.PageName;
        Assert.True(screen.IsActive);
        Assert.Equal(1, backend.RefreshCount);
        await screen.ReadLogsCommand.ExecuteAsync(null);
        Assert.True(screen.HasLogs);
        shell.CurrentPage = "Accueil";
        Assert.False(screen.IsActive);
        Assert.False(screen.HasLogs);
    }

    [Fact]
    public async Task ErrorLoadingAndNetworkRefusedStatesReflectTheRealOperation()
    {
        var shell = CreateShell();
        var backend = new FakeLifecycle { FailRefresh = true };
        var screen = new ServicesScreenViewModel(shell, backend);
        Assert.False(screen.HasNoServices);

        await screen.RefreshCommand.ExecuteAsync(null);
        Assert.True(screen.HasError);
        Assert.False(screen.IsNetworkRefused);
        Assert.False(screen.IsLoading);
        Assert.False(screen.HasNoServices);

        backend.FailRefresh = false;
        await screen.RefreshCommand.ExecuteAsync(null);
        Assert.False(screen.HasError);
        Assert.False(screen.HasNoServices);

        var requests = 0;
        shell.ConfirmationRequested += _ => Task.FromResult(++requests == 1);
        await screen.StartCommand.ExecuteAsync(null);
        Assert.True(screen.IsNetworkRefused);
        Assert.False(screen.HasError);
        Assert.Empty(backend.Actions);

        shell.ConfirmationRequested += _ => Task.FromResult(true);
        backend.WaitForCancellation = true;
        var pending = screen.StartCommand.ExecuteAsync(null);
        Assert.True(screen.IsLoading);
        Assert.False(screen.IsNetworkRefused);
        screen.CancelCommand.Execute(null);
        await pending;
        Assert.False(screen.IsLoading);
    }

    [Fact]
    public async Task EmptyInventoryShowsEmptyStateOnlyAfterARealRefresh()
    {
        var backend = new FakeLifecycle { EmptyInventory = true };
        var screen = new ServicesScreenViewModel(CreateShell(), backend);
        Assert.False(screen.HasNoServices);

        await screen.RefreshCommand.ExecuteAsync(null);

        Assert.False(screen.IsLoading);
        Assert.True(screen.HasNoServices);
    }

    private static MainWindowViewModel CreateShell() => new(null, null, new StubGenerator());

    private sealed class StubGenerator : IProjectGenerationService
    {
        public Task<ProjectGenerationResult> GenerateAsync(ProjectGenerationPlan plan, bool allowNetwork,
            CancellationToken cancellationToken, IProgress<ProjectGenerationOutput>? progress = null) =>
            throw new NotSupportedException();
    }

    private sealed class FakeLifecycle : IContainerServiceLifecycle
    {
        public List<string> Actions { get; } = [];
        public bool AllowNetwork { get; private set; }
        public bool WaitForCancellation { get; set; }
        public bool FailRefresh { get; set; }
        public bool EmptyInventory { get; set; }
        public int RefreshCount { get; private set; }

        public Task<IReadOnlyList<ContainerServiceStatus>> ListAsync(CancellationToken cancellationToken = default)
        {
            RefreshCount++;
            if (FailRefresh)
            {
                throw new IOException("test");
            }

            if (EmptyInventory)
            {
                return Task.FromResult<IReadOnlyList<ContainerServiceStatus>>([]);
            }

            return Task.FromResult<IReadOnlyList<ContainerServiceStatus>>([new("mailpit", "Mailpit", "image", "actif")]);
        }

        public string Describe(string service, string action) => $"plan {service} {action}";

        public async Task<ContainerServiceResult> ExecuteAsync(string service, string action, bool dryRun, bool confirmed,
            bool allowNetwork, CancellationToken cancellationToken = default)
        {
            Actions.Add(action);
            AllowNetwork = allowNetwork;
            if (WaitForCancellation)
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }

            return new(true, action == "logs" ? "journal privé" : "terminé");
        }
    }
}

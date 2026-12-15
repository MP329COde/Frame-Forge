using FrameForge.Core;
using FrameForge.Desktop.Services;
using FrameForge.Desktop.ViewModels;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.Tests;

public sealed class ActivityScreenTests : IDisposable
{
    private readonly string directory = Path.Combine(
        Directory.GetCurrentDirectory(), $"frameforge-activity-desktop-tests-{Guid.NewGuid():N}");

    public ActivityScreenTests() => Directory.CreateDirectory(directory);

    [Fact]
    public async Task GenerationSuccessRecordsStartedAndCompletedAndReturnsOriginalResult()
    {
        var store = CreateStore();
        var plan = CreatePlan();
        var result = new ProjectGenerationResult(plan.TargetPath, "private output", "private error output");
        var inner = new StubGenerationService((_, _, _, _) => Task.FromResult(result));
        var service = new AuditedProjectGenerationService(inner, store);

        var returned = await service.GenerateAsync(plan, false, CancellationToken.None);
        var events = await ReadAllAsync(store);

        Assert.Same(result, returned);
        Assert.Equal([ActivityEventKind.Completed, ActivityEventKind.Started],
            events.Items.Select(item => item.Kind));
        Assert.Equal(events.Items[0].OperationId, events.Items[1].OperationId);
        Assert.All(events.Items, item => Assert.True(item.OccurredAt.Offset == TimeSpan.Zero));
    }

    [Fact]
    public async Task GenerationFailureIsRethrownAndRecordedWithoutPersistingExceptionText()
    {
        var store = CreateStore();
        var failure = new InvalidOperationException("private exception text");
        var service = new AuditedProjectGenerationService(
            new StubGenerationService((_, _, _, _) => Task.FromException<ProjectGenerationResult>(failure)),
            store);

        var returnedFailure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.GenerateAsync(CreatePlan(), false, CancellationToken.None));
        var events = await ReadAllAsync(store);

        Assert.Same(failure, returnedFailure);
        Assert.Equal([ActivityEventKind.Failed, ActivityEventKind.Started],
            events.Items.Select(item => item.Kind));
        Assert.DoesNotContain("private exception text", string.Join(" ", events.Items));
    }

    [Fact]
    public async Task GenerationCancellationIsRethrownAndRecorded()
    {
        var store = CreateStore();
        var cancellation = new OperationCanceledException("private cancellation detail");
        var service = new AuditedProjectGenerationService(
            new StubGenerationService((_, _, _, _) =>
                Task.FromException<ProjectGenerationResult>(cancellation)),
            store);

        var returnedCancellation = await Assert.ThrowsAsync<OperationCanceledException>(
            () => service.GenerateAsync(CreatePlan(), false, CancellationToken.None));
        var events = await ReadAllAsync(store);

        Assert.Same(cancellation, returnedCancellation);
        Assert.Equal([ActivityEventKind.Cancelled, ActivityEventKind.Started],
            events.Items.Select(item => item.Kind));
    }

    [Fact]
    public async Task JournalWriteFailureIsExposedSeparatelyAndDoesNotDiscardGenerationResult()
    {
        var plan = CreatePlan();
        var result = new ProjectGenerationResult(plan.TargetPath, "", "");
        var store = new FailingActivityStore();
        var service = new AuditedProjectGenerationService(
            new StubGenerationService((_, _, _, _) => Task.FromResult(result)),
            store);
        var failures = new List<ActivityJournalFailureEventArgs>();
        service.JournalFailure += (_, failure) => failures.Add(failure);

        var returned = await service.GenerateAsync(plan, false, CancellationToken.None);

        Assert.Same(result, returned);
        Assert.Equal(2, failures.Count);
        Assert.Equal(ActivityEventKind.Completed, service.LastJournalFailure?.EventKind);
        Assert.Equal(nameof(InvalidOperationException), service.LastJournalFailure?.ErrorType);
    }

    [Fact]
    public async Task EmptyStateRequiresSuccessfulRead()
    {
        var shell = new MainWindowViewModel(null, null, new StubGenerationService(
            (_, _, _, _) => throw new NotSupportedException()), activityStore: CreateStore());
        var screen = shell.ActivityScreen;

        Assert.False(screen.HasNoActivities);
        await screen.RefreshActivityAsync();
        Assert.True(screen.HasNoActivities);
    }

    [Fact]
    public async Task FailedReadDoesNotShowEmptyActivityState()
    {
        var shell = new MainWindowViewModel(null, null, new StubGenerationService(
            (_, _, _, _) => throw new NotSupportedException()), activityStore: new UnreadableActivityStore());
        var screen = shell.ActivityScreen;
        await screen.RefreshActivityAsync();
        Assert.False(screen.HasNoActivities);
        Assert.StartsWith("Impossible", screen.ActivityStatus);
        Assert.True(screen.HasLoadError);
        Assert.False(screen.HasNoStore);
    }

    [Fact]
    public async Task LoadErrorIsClearedByASuccessfulRefreshAndMissingStoreIsReported()
    {
        var shell = new MainWindowViewModel(null, null, new StubGenerationService(
            (_, _, _, _) => throw new NotSupportedException()), activityStore: CreateStore());
        var screen = shell.ActivityScreen;
        await screen.RefreshActivityAsync();
        Assert.False(screen.HasLoadError);
        Assert.False(screen.HasNoStore);

        var withoutStore = new MainWindowViewModel(null, null, new StubGenerationService(
            (_, _, _, _) => throw new NotSupportedException()));
        Assert.True(withoutStore.ActivityScreen.HasNoStore);
        Assert.False(withoutStore.ActivityScreen.HasLoadError);
    }

    [Fact]
    public async Task ScreenPaginatesAndClearRequiresShellConfirmation()
    {
        var store = CreateStore();
        for (var index = 0; index < 21; index++)
        {
            await store.RecordAsync(new ActivityEvent(
                Guid.NewGuid(),
                index % 2 == 0 ? ActivityEventKind.Completed : ActivityEventKind.Failed,
                DateTimeOffset.UtcNow.AddMinutes(index)));
        }

        var shell = new MainWindowViewModel(null, null, new StubGenerationService(
            (_, _, _, _) => throw new NotSupportedException()), activityStore: store);
        shell.NavigateToActivityCommand.Execute(null);
        var screen = shell.ActivityScreen;
        await screen.RefreshActivityAsync();
        await WaitUntilIdleAsync(screen);

        Assert.True(shell.IsActivityPage);
        Assert.True(screen.IsActive);
        Assert.Equal(20, screen.Activities.Count);
        Assert.True(screen.CanGoToNextPage);
        screen.NextPageCommand.Execute(null);
        await WaitUntilIdleAsync(screen);
        Assert.Single(screen.Activities);
        Assert.Equal("Page 2 sur 2", screen.PageStatus);

        screen.SelectedFilter = ActivityScreenViewModel.CancelledFilter;
        await WaitUntilIdleAsync(screen);
        Assert.Empty(screen.Activities);
        Assert.True(screen.CanClearActivity);

        var confirmations = new List<ConfirmationRequest>();
        Func<ConfirmationRequest, Task<bool>> rejectConfirmation = request =>
        {
            confirmations.Add(request);
            return Task.FromResult(false);
        };
        shell.ConfirmationRequested += rejectConfirmation;
        await screen.ClearActivityCommand.ExecuteAsync(null);
        Assert.Equal(21, (await ReadAllAsync(store)).Items.Count);
        Assert.Contains("uniquement les événements locaux", Assert.Single(confirmations).Message);

        shell.ConfirmationRequested -= rejectConfirmation;
        shell.ConfirmationRequested += _ => Task.FromResult(true);
        await screen.ClearActivityCommand.ExecuteAsync(null);

        Assert.Empty((await ReadAllAsync(store)).Items);
        Assert.Empty(screen.Activities);
        Assert.Contains("vide", screen.ActivityStatus);
    }

    private LocalActivityStore CreateStore() =>
        new(Path.Combine(directory, $"{Guid.NewGuid():N}.db"));

    private static ProjectGenerationPlan CreatePlan() =>
        ProjectGenerationPlanner.CreatePlan(
            "asp-net-core",
            "Demo",
            Path.Combine(Directory.GetCurrentDirectory(), "frameforge-audit-output"));

    private static Task<ActivityPage> ReadAllAsync(IActivityStore store) =>
        store.LoadPageAsync(ActivityFilter.All, 0, LocalActivityStore.MaximumPageSize);

    private static async Task WaitUntilIdleAsync(ActivityScreenViewModel screen)
    {
        while (screen.IsBusy)
        {
            await Task.Yield();
        }
    }

    public void Dispose() => TestCleanup.DeleteDirectory(directory);

    private sealed class StubGenerationService(
        Func<ProjectGenerationPlan, bool, CancellationToken, IProgress<ProjectGenerationOutput>?,
            Task<ProjectGenerationResult>> generate) : IProjectGenerationService
    {
        public Task<ProjectGenerationResult> GenerateAsync(
            ProjectGenerationPlan plan,
            bool allowNetwork,
            CancellationToken cancellationToken,
            IProgress<ProjectGenerationOutput>? progress = null) =>
            generate(plan, allowNetwork, cancellationToken, progress);
    }

    private sealed class UnreadableActivityStore : IActivityStore
    {
        public Task RecordAsync(ActivityEvent activityEvent, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<ActivityPage> LoadPageAsync(
            ActivityFilter filter,
            int pageIndex,
            int pageSize,
            CancellationToken cancellationToken = default) =>
            Task.FromException<ActivityPage>(new IOException("Lecture indisponible"));

        public Task ClearAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class FailingActivityStore : IActivityStore
    {
        public Task RecordAsync(ActivityEvent activityEvent, CancellationToken cancellationToken = default) =>
            Task.FromException(new InvalidOperationException("private journal failure detail"));

        public Task<ActivityPage> LoadPageAsync(
            ActivityFilter filter,
            int pageIndex,
            int pageSize,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new ActivityPage([], 0, 0, pageSize));

        public Task ClearAsync(CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }
}

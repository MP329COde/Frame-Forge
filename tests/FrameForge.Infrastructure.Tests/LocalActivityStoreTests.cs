using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class LocalActivityStoreTests : IDisposable
{
    private readonly string directory = Path.Combine(
        Directory.GetCurrentDirectory(), $"frameforge-activity-tests-{Guid.NewGuid():N}");

    public LocalActivityStoreTests() => Directory.CreateDirectory(directory);

    [Fact]
    public async Task PersistsTypedEventsAcrossInstancesAndFiltersAndPaginates()
    {
        var path = Path.Combine(directory, "activity.db");
        var store = new LocalActivityStore(path);
        var operation = Guid.NewGuid();
        var events = new[]
        {
            new ActivityEvent(operation, ActivityEventKind.Started,
                DateTimeOffset.Parse("2026-12-09T10:00:00+02:00")),
            new ActivityEvent(operation, ActivityEventKind.Completed,
                DateTimeOffset.Parse("2026-12-09T10:01:00+02:00")),
            new ActivityEvent(Guid.NewGuid(), ActivityEventKind.Failed,
                DateTimeOffset.Parse("2026-12-09T10:02:00Z")),
            new ActivityEvent(Guid.NewGuid(), ActivityEventKind.Cancelled,
                DateTimeOffset.Parse("2026-12-09T10:03:00Z"))
        };
        foreach (var activityEvent in events)
        {
            await store.RecordAsync(activityEvent);
        }

        var reloaded = new LocalActivityStore(path);
        var firstPage = await reloaded.LoadPageAsync(ActivityFilter.All, 0, 2);
        var secondPage = await reloaded.LoadPageAsync(ActivityFilter.All, 1, 2);
        var completed = await reloaded.LoadPageAsync(ActivityFilter.Completed, 0, 20);
        var failed = await reloaded.LoadPageAsync(ActivityFilter.Failed, 0, 20);

        Assert.Equal(4, firstPage.TotalCount);
        Assert.Equal(2, firstPage.PageCount);
        Assert.Equal([events[3], events[2]], firstPage.Items);
        Assert.Equal([events[1], events[0]], secondPage.Items);
        Assert.Equal(events[1] with { OccurredAt = events[1].OccurredAt.ToUniversalTime() },
            Assert.Single(completed.Items));
        Assert.Equal(ActivityEventKind.Failed, Assert.Single(failed.Items).Kind);
    }

    [Fact]
    public async Task ClearDeletesOnlyActivityRowsAndPageReadsAreBounded()
    {
        var projectDirectory = Path.Combine(directory, "project");
        Directory.CreateDirectory(projectDirectory);
        var store = new LocalActivityStore(Path.Combine(directory, "activity.db"));
        await store.RecordAsync(new ActivityEvent(Guid.NewGuid(), ActivityEventKind.Completed, DateTimeOffset.UtcNow));
        await store.RecordAsync(new ActivityEvent(Guid.NewGuid(), ActivityEventKind.Failed, DateTimeOffset.UtcNow));

        var oversizedRead = await Assert.ThrowsAsync<ActivityStoreException>(
            () => store.LoadPageAsync(ActivityFilter.All, 0, LocalActivityStore.MaximumPageSize + 1));
        Assert.IsType<InvalidDataException>(oversizedRead.InnerException);

        await store.ClearAsync();

        var empty = await new LocalActivityStore(Path.Combine(directory, "activity.db"))
            .LoadPageAsync(ActivityFilter.All, 0, 20);
        Assert.Empty(empty.Items);
        Assert.Equal(0, empty.TotalCount);
        Assert.True(Directory.Exists(projectDirectory));
    }

    [Fact]
    public async Task RefusesSymbolicLinkDatabaseDestination()
    {
        var originalPath = Path.Combine(directory, "original.db");
        var linkPath = Path.Combine(directory, "linked.db");
        await new LocalActivityStore(originalPath).RecordAsync(
            new ActivityEvent(Guid.NewGuid(), ActivityEventKind.Completed, DateTimeOffset.UtcNow));
        File.CreateSymbolicLink(linkPath, originalPath);

        await Assert.ThrowsAsync<ActivityStoreException>(() =>
            new LocalActivityStore(linkPath).ClearAsync());

        var remaining = await new LocalActivityStore(originalPath)
            .LoadPageAsync(ActivityFilter.All, 0, 20);
        Assert.Single(remaining.Items);
    }

    [Theory]
    [InlineData("-journal")]
    [InlineData("-wal")]
    [InlineData("-shm")]
    public async Task RefusesSymbolicLinkSidecarsWithoutChangingTheirTargets(string suffix)
    {
        var originalPath = Path.Combine(directory, "preserved.txt");
        var databasePath = Path.Combine(directory, "activity.db");
        await File.WriteAllTextAsync(originalPath, "À conserver");
        File.CreateSymbolicLink(databasePath + suffix, originalPath);

        await Assert.ThrowsAsync<ActivityStoreException>(() =>
            new LocalActivityStore(databasePath).ClearAsync());

        Assert.Equal("À conserver", await File.ReadAllTextAsync(originalPath));
        Assert.False(File.Exists(databasePath));
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);
}

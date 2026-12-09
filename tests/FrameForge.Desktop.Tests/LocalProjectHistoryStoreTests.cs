using System.Text.Json;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.Tests;

public sealed class LocalProjectHistoryStoreTests : IDisposable
{
    private readonly string directory = Path.Combine(
        Directory.GetCurrentDirectory(), $"frameforge-history-tests-{Guid.NewGuid():N}");

    public LocalProjectHistoryStoreTests() => Directory.CreateDirectory(directory);

    [Fact]
    public async Task RecordsPersistAcrossStoreInstancesIncludingTimestampOffset()
    {
        var path = Path.Combine(directory, "history.db");
        var store = new LocalProjectHistoryStore(path);
        Assert.Empty(await store.LoadAsync([]));
        var project = Project(1) with
        {
            ProjectName = "Projet d'été",
            GeneratedAt = DateTimeOffset.Parse("2026-12-08T19:00:00+02:00")
        };

        await store.RecordAsync(project);
        var reloaded = await new LocalProjectHistoryStore(path).LoadAsync(null);

        Assert.Equal(project, Assert.Single(reloaded));
        Assert.Equal(project.GeneratedAt.Offset, reloaded[0].GeneratedAt.Offset);
    }

    [Fact]
    public async Task DuplicatePathsUpdateMetadataAndOrderAndHistoryHasNoArtificialLimit()
    {
        var store = new LocalProjectHistoryStore(Path.Combine(directory, "history.db"));
        await store.LoadAsync([]);
        for (var index = 0; index < 12; index++)
        {
            await store.RecordAsync(Project(index));
        }

        var projects = await store.LoadAsync([]);
        Assert.Equal(Enumerable.Range(0, 12).Reverse().Select(index => $"Project{index}"),
            projects.Select(project => project.ProjectName));

        var updated = Project(5) with
        {
            ProjectName = "Updated",
            TemplateId = "react",
            ProjectPath = Path.Combine(directory, ".", "Project5") + Path.DirectorySeparatorChar,
            GeneratedAt = Project(20).GeneratedAt
        };
        projects = await store.RecordAsync(updated);

        Assert.Equal(12, projects.Count);
        Assert.Equal(updated, projects[0]);
        Assert.Single(projects, project => project.ProjectName == "Updated");
        Assert.DoesNotContain(projects, project => project.ProjectName == "Project5");
        Assert.Equal("Project11", projects[1].ProjectName);

        var regenerated = updated with { GeneratedAt = Project(0).GeneratedAt };
        projects = await store.RecordAsync(regenerated);
        Assert.Equal(regenerated, projects[0]);
        Assert.Equal(12, projects.Count);
    }

    [Fact]
    public async Task EqualTimestampsPutLatestWriteFirst()
    {
        var store = new LocalProjectHistoryStore(Path.Combine(directory, "history.db"));
        await store.LoadAsync([]);
        var first = Project(1);
        var second = Project(2) with { GeneratedAt = first.GeneratedAt };

        await store.RecordAsync(first);
        var projects = await store.RecordAsync(second);

        Assert.Equal([second, first], projects);
    }

    [Fact]
    public async Task PathCaseUsesPlatformComparison()
    {
        var store = new LocalProjectHistoryStore(Path.Combine(directory, "history.db"));
        await store.LoadAsync([]);
        var project = Project(1);
        await store.RecordAsync(project);

        var projects = await store.RecordAsync(project with
        {
            ProjectPath = project.ProjectPath.ToUpperInvariant()
        });

        Assert.Equal(OperatingSystem.IsWindows() ? 1 : 2, projects.Count);
    }

    [Fact]
    public async Task LegacyJsonMigratesOnceWithDeduplicationAndOrderingWithoutLimit()
    {
        var preferencesPath = Path.Combine(directory, "preferences.json");
        var legacy = Enumerable.Range(0, 12).Reverse().Select(Project).ToList();
        legacy.Add(Project(5) with { ProjectName = "Stale", GeneratedAt = Project(0).GeneratedAt });
        var json = JsonSerializer.Serialize(new
        {
            theme = "Clair",
            favoriteFrameworkIds = new[] { "react" },
            recentProjects = legacy
        }, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        await File.WriteAllTextAsync(preferencesPath, json);
        var preferences = await new LocalPreferencesStore(preferencesPath).LoadAsync();
        var historyPath = Path.Combine(directory, "history.db");

        var migrated = await new LocalProjectHistoryStore(historyPath).LoadAsync(preferences.RecentProjects);

        Assert.Equal(Enumerable.Range(0, 12).Reverse().Select(Project), migrated);
        Assert.Equal(json, await File.ReadAllTextAsync(preferencesPath));

        var store = new LocalProjectHistoryStore(historyPath);
        var reloaded = await store.LoadAsync([Project(99)]);
        Assert.Equal(migrated, reloaded);
        await store.RecordAsync(Project(20));
        reloaded = await new LocalProjectHistoryStore(historyPath).LoadAsync(preferences.RecentProjects);
        Assert.Equal(Project(20), reloaded[0]);
        Assert.Contains(reloaded, project => project.ProjectPath == Project(2).ProjectPath);
    }

    [Fact]
    public async Task FailedMigrationRollsBackAndCanBeRetriedWithoutLosingLegacyData()
    {
        var historyPath = Path.Combine(directory, "history.db");
        var store = new LocalProjectHistoryStore(historyPath);
        var valid = Project(1);
        var invalid = Project(2) with { ProjectPath = "relative/path" };

        await Assert.ThrowsAsync<ProjectHistoryException>(() => store.LoadAsync([valid, invalid]));
        await Assert.ThrowsAsync<ProjectHistoryException>(() => store.RecordAsync(Project(3)));

        var reloaded = await new LocalProjectHistoryStore(historyPath).LoadAsync([valid]);
        Assert.Equal(valid, Assert.Single(reloaded));
    }

    [Fact]
    public async Task UnreadableLegacyPreferencesDoNotCompleteMigrationButExistingHistoryRemainsReadable()
    {
        var store = new LocalProjectHistoryStore(Path.Combine(directory, "history.db"));
        await Assert.ThrowsAsync<ProjectHistoryException>(() => store.LoadAsync(null));

        await store.LoadAsync([Project(1)]);

        Assert.Equal(Project(1), Assert.Single(await store.LoadAsync(null)));
    }

    [Fact]
    public async Task CorruptDatabaseIsReportedAndNotReplaced()
    {
        var historyPath = Path.Combine(directory, "history.db");
        const string corruptData = "This is not a SQLite database.";
        await File.WriteAllTextAsync(historyPath, corruptData);

        await Assert.ThrowsAsync<ProjectHistoryException>(() =>
            new LocalProjectHistoryStore(historyPath).LoadAsync([Project(1)]));

        Assert.Equal(corruptData, await File.ReadAllTextAsync(historyPath));
    }

    [Fact]
    public async Task RemoveDeletesOnlyTheHistoryEntryAndKeepsProjectFiles()
    {
        var store = new LocalProjectHistoryStore(Path.Combine(directory, "history.db"));
        var project = Project(1);
        Directory.CreateDirectory(project.ProjectPath);
        await store.LoadAsync([]);
        await store.RecordAsync(project);

        var remaining = await store.RemoveAsync(project.ProjectPath);

        Assert.Empty(remaining);
        Assert.True(Directory.Exists(project.ProjectPath));
    }

    private RecentProject Project(int index) => new(
        $"Project{index}",
        "asp-net-core",
        Path.Combine(directory, $"Project{index}"),
        DateTimeOffset.Parse("2026-12-08T17:00:00Z").AddMinutes(index));

    public void Dispose() => Directory.Delete(directory, recursive: true);
}

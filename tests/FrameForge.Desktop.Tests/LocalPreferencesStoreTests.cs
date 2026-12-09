using FrameForge.Infrastructure;

namespace FrameForge.Desktop.Tests;

public sealed class LocalPreferencesStoreTests
{
    [Fact]
    public async Task LoadAsync_WhenFileDoesNotExist_ReturnsDefaults()
    {
        var directory = CreateTestDirectory();
        try
        {
            var store = new LocalPreferencesStore(Path.Combine(directory, "preferences.json"));

            var preferences = await store.LoadAsync();

            Assert.Equal("Sombre", preferences.Theme);
            Assert.Empty(preferences.FavoriteFrameworkIds);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task SaveAsyncAndLoadAsync_RoundTripPreferencesAndReplaceExistingFile()
    {
        var directory = CreateTestDirectory();
        try
        {
            var filePath = Path.Combine(directory, "preferences.json");
            var store = new LocalPreferencesStore(filePath);
            var recentProject = new RecentProject(
                "FrameForgeDemo",
                "asp-net-core",
                Path.Combine(directory, "FrameForgeDemo"),
                DateTimeOffset.Parse("2026-12-08T17:00:00Z"));

            await store.SaveAsync(new LocalPreferences("Clair", ["react", "asp-net-core"]));
            await store.SaveAsync(new LocalPreferences("Contraste élevé", ["avalonia"], [recentProject],
                systemTrayEnabled: true, editorId: "vscode", terminalId: "konsole"));

            var loaded = await store.LoadAsync();

            Assert.Equal("Contraste élevé", loaded.Theme);
            Assert.Equal("avalonia", Assert.Single(loaded.FavoriteFrameworkIds));
            Assert.Equal(recentProject, Assert.Single(loaded.RecentProjects));
            Assert.True(loaded.SystemTrayEnabled);
            Assert.Equal("vscode", loaded.EditorId);
            Assert.Equal("konsole", loaded.TerminalId);
            Assert.Equal("preferences.json", Assert.Single(Directory.GetFiles(directory)
                .Select(Path.GetFileName)));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task SaveAsync_WithoutLegacyHistory_WritesOnlyThemeAndFavorites()
    {
        var directory = CreateTestDirectory();
        try
        {
            var filePath = Path.Combine(directory, "preferences.json");
            await new LocalPreferencesStore(filePath).SaveAsync(new LocalPreferences("Clair", ["react"]));

            using var json = System.Text.Json.JsonDocument.Parse(await File.ReadAllTextAsync(filePath));
            Assert.Equal(["theme", "favoriteFrameworkIds"],
                json.RootElement.EnumerateObject().Select(property => property.Name));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task LoadAsync_WhenRecentProjectsAreMissingFromOlderPreferences_ReturnsEmptyHistory()
    {
        var directory = CreateTestDirectory();
        try
        {
            var filePath = Path.Combine(directory, "preferences.json");
            await File.WriteAllTextAsync(filePath, """{"theme":"Clair","favoriteFrameworkIds":["react"]}""");

            var preferences = await new LocalPreferencesStore(filePath).LoadAsync();

            Assert.Equal("Clair", preferences.Theme);
            Assert.Equal("react", Assert.Single(preferences.FavoriteFrameworkIds));
            Assert.Empty(preferences.RecentProjects);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task LoadAsync_WhenJsonIsMalformed_ThrowsJsonException()
    {
        var directory = CreateTestDirectory();
        try
        {
            var filePath = Path.Combine(directory, "preferences.json");
            await File.WriteAllTextAsync(filePath, "{ not valid json");

            var store = new LocalPreferencesStore(filePath);

            await Assert.ThrowsAsync<System.Text.Json.JsonException>(() => store.LoadAsync());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task SaveAsync_WhenParentPathIsAFile_PropagatesIoError()
    {
        var directory = CreateTestDirectory();
        try
        {
            var parentFile = Path.Combine(directory, "not-a-directory");
            await File.WriteAllTextAsync(parentFile, "file");
            var store = new LocalPreferencesStore(Path.Combine(parentFile, "preferences.json"));

            await Assert.ThrowsAnyAsync<IOException>(() =>
                store.SaveAsync(new LocalPreferences("Sombre", Array.Empty<string>())));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static string CreateTestDirectory()
    {
        var directory = Path.Combine(Directory.GetCurrentDirectory(), $"frameforge-preferences-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        return directory;
    }
}

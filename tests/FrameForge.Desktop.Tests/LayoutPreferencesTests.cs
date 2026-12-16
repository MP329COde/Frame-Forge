using FrameForge.Core;
using FrameForge.Desktop.ViewModels;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.Tests;

public sealed class LayoutPreferencesTests
{
    [Fact]
    public async Task HiddenItemsArePersistedExportedAndRestoredToDefault()
    {
        var directory = Path.Combine(Directory.GetCurrentDirectory(), $"frameforge-layout-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var store = new LocalPreferencesStore(Path.Combine(directory, "preferences.json"));
            var shell = Create(store, await store.LoadAsync());
            var entries = shell.NavigationEntryCount;

            shell.SidebarLayoutOptions.Single(option => option.Key == "nav.terminal").IsShown = false;
            shell.HomeLayoutOptions.Single(option => option.Key == "home.resume").IsShown = false;

            Assert.False(shell.ShowTerminalEntry);
            Assert.False(shell.ShowHomeResume);
            Assert.True(shell.ShowHomeResumeRow);
            Assert.Equal(entries - 1, shell.NavigationEntryCount);
            var saved = await WaitFor(store, preferences => preferences.HiddenLayoutItems.Count == 2);
            Assert.Equal(["home.resume", "nav.terminal"], saved.HiddenLayoutItems);

            var exportPath = Path.Combine(directory, "export.json");
            await store.ExportConfigurationAsync(exportPath, saved);
            Assert.Contains("nav.terminal", await File.ReadAllTextAsync(exportPath), StringComparison.Ordinal);

            var restarted = Create(store, saved);
            Assert.False(restarted.ShowTerminalEntry);
            restarted.OpenPaletteCommand.Execute(null);
            Assert.Contains(restarted.FilteredPaletteEntries, entry => entry.Label == "Ouvrir : Terminal");

            restarted.ResetLayoutCommand.Execute(null);
            Assert.True(restarted.ShowTerminalEntry);
            Assert.True(restarted.ShowHomeResume);
            Assert.Empty((await WaitFor(store, preferences => preferences.HiddenLayoutItems.Count == 0))
                .HiddenLayoutItems);
        }
        finally
        {
            TestCleanup.DeleteDirectory(directory);
        }
    }

    [Theory]
    [InlineData("""{"theme":"Clair","favoriteFrameworkIds":[]}""")]
    [InlineData("""{"theme":"Clair","favoriteFrameworkIds":[],"hiddenLayoutItems":[null,"","nav.future"]}""")]
    public async Task OlderOrUnknownLayoutValuesLeaveEverythingVisible(string json)
    {
        var directory = Path.Combine(Directory.GetCurrentDirectory(), $"frameforge-layout-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "preferences.json");
            await File.WriteAllTextAsync(path, json);
            var store = new LocalPreferencesStore(path);

            var shell = Create(store, await store.LoadAsync());

            Assert.All(shell.SidebarLayoutOptions.Concat(shell.HomeLayoutOptions), option => Assert.True(option.IsShown));
            Assert.False(shell.HasPreferencesError);
        }
        finally
        {
            TestCleanup.DeleteDirectory(directory);
        }
    }

    private static MainWindowViewModel Create(LocalPreferencesStore store, LocalPreferences preferences) =>
        new(FrameworkCatalog.LoadEmbedded(), catalogError: null, new UiTestApplication.NoProjectGeneration(), store, preferences);

    private static async Task<LocalPreferences> WaitFor(
        LocalPreferencesStore store, Func<LocalPreferences, bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (true)
        {
            var preferences = await store.LoadAsync(timeout.Token);
            if (condition(preferences))
            {
                return preferences;
            }

            await Task.Delay(20, timeout.Token);
        }
    }
}

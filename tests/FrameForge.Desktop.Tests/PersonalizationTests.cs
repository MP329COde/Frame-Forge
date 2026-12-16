using Avalonia.Media;
using FrameForge.Core;
using FrameForge.Desktop.Design;
using FrameForge.Desktop.ViewModels;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.Tests;

public sealed class PersonalizationTests
{
    [Fact]
    public async Task ChoicesArePersistedExportedAndRestored()
    {
        var directory = Path.Combine(Directory.GetCurrentDirectory(), $"frameforge-personal-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var store = new LocalPreferencesStore(Path.Combine(directory, "preferences.json"));
            var shell = Create(store, await store.LoadAsync());
            Assert.True(shell.IsExpressiveMotion);

            shell.AccentColor = "Océan";
            shell.CornerStyle = "Ronds";
            shell.SidebarPosition = "Droite";
            shell.AnimationStyle = "Sobres";

            Assert.Equal(3, shell.SidebarColumn);
            Assert.False(shell.IsExpressiveMotion);
            var saved = await WaitFor(store, preferences => preferences.AnimationStyle == "Sobres");
            var restarted = Create(store, saved);
            Assert.Equal(("Océan", "Ronds", "Droite", "Sobres"),
                (restarted.AccentColor, restarted.CornerStyle, restarted.SidebarPosition, restarted.AnimationStyle));

            var exportPath = Path.Combine(directory, "export.json");
            await store.ExportConfigurationAsync(exportPath, saved);
            Assert.Contains("accentColor", await File.ReadAllTextAsync(exportPath), StringComparison.Ordinal);

            restarted.ResetLayoutCommand.Execute(null);
            Assert.Equal(0, restarted.SidebarColumn);
        }
        finally
        {
            TestCleanup.DeleteDirectory(directory);
        }
    }

    [Fact]
    public async Task UnknownValuesKeepTheDefaultsAndReducedMotionWins()
    {
        var directory = Path.Combine(Directory.GetCurrentDirectory(), $"frameforge-personal-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "preferences.json");
            await File.WriteAllTextAsync(path,
                """{"theme":"Clair","favoriteFrameworkIds":[],"accentColor":"Or","sidebarPosition":"Haut"}""");
            var store = new LocalPreferencesStore(path);

            var shell = Create(store, await store.LoadAsync());

            Assert.Equal(AccentPalette.DefaultName, shell.AccentColor);
            Assert.Equal(0, shell.SidebarColumn);
            shell.ReduceMotion = true;
            Assert.False(shell.IsExpressiveMotion);
            await WaitFor(store, preferences => preferences.ReduceMotion);
        }
        finally
        {
            TestCleanup.DeleteDirectory(directory);
        }
    }

    [Theory]
    [InlineData("Océan")]
    [InlineData("Forêt")]
    [InlineData("Prune")]
    [InlineData("Framboise")]
    public void AddedAccentsStayReadable(string name)
    {
        var palette = AccentPalette.Find(name)!.Value;
        foreach (var (shades, background, surface) in new[]
        {
            (palette.Dark, "#141311", "#25231F"),
            (palette.Light, "#F4F1EA", "#FFFFFF")
        })
        {
            Assert.True(Contrast(shades.OnBrand, shades.Brand) >= 4.5, $"{name} : texte sur l’accent");
            Assert.True(Contrast(shades.Text, background) >= 4.5, $"{name} : texte sur le fond");
            Assert.True(Contrast(shades.Text, surface) >= 4.5, $"{name} : texte sur la surface");
        }
    }

    private static double Contrast(string first, string second)
    {
        static double Luminance(string hex)
        {
            var color = Color.Parse(hex);
            static double Channel(byte value)
            {
                var unit = value / 255d;
                return unit <= 0.04045 ? unit / 12.92 : Math.Pow((unit + 0.055) / 1.055, 2.4);
            }

            return 0.2126 * Channel(color.R) + 0.7152 * Channel(color.G) + 0.0722 * Channel(color.B);
        }

        var (a, b) = (Luminance(first), Luminance(second));
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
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

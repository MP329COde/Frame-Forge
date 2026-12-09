using FrameForge.Core;
using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class LocalConfigurationServiceTests
{
    [Fact]
    public void SetThemeAcceptsDesktopThemesAndPreservesOtherPreferences()
    {
        var recentProject = new RecentProject(
            "Demo",
            "asp-net-core",
            Path.Combine(Path.GetTempPath(), "Demo"),
            DateTimeOffset.UtcNow);
        var preferences = new LocalPreferences("Sombre", ["react"], [recentProject]);

        var updated = LocalConfigurationService.SetTheme(preferences, "Contraste élevé");

        Assert.Equal("Contraste élevé", updated.Theme);
        Assert.Equal(["react"], updated.FavoriteFrameworkIds);
        Assert.Equal([recentProject], updated.RecentProjects);
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("")]
    public void SetThemeRejectsUnsupportedValues(string theme)
    {
        Assert.Throws<ArgumentException>(() =>
            LocalConfigurationService.SetTheme(new LocalPreferences("Sombre", []), theme));
    }

    [Fact]
    public void SetFavoriteFrameworksValidatesAndCanonicalizesIds()
    {
        var updated = LocalConfigurationService.SetFavoriteFrameworks(
            new LocalPreferences("Clair", []),
            "react, asp-net-core",
            FrameworkCatalog.LoadEmbedded());

        Assert.Equal(["react", "asp-net-core"], updated.FavoriteFrameworkIds);
    }

    [Fact]
    public void SetFavoriteFrameworksCanClearFavorites()
    {
        var updated = LocalConfigurationService.SetFavoriteFrameworks(
            new LocalPreferences("Clair", ["react"]),
            string.Empty,
            FrameworkCatalog.LoadEmbedded());

        Assert.Empty(updated.FavoriteFrameworkIds);
    }

    [Theory]
    [InlineData("missing-framework")]
    [InlineData("react,react")]
    [InlineData("react,,asp-net-core")]
    public void SetFavoriteFrameworksRejectsUnknownDuplicateOrEmptyIds(string value)
    {
        Assert.Throws<ArgumentException>(() =>
            LocalConfigurationService.SetFavoriteFrameworks(
                new LocalPreferences("Clair", []),
                value,
                FrameworkCatalog.LoadEmbedded()));
    }
}

namespace FrameForge.Desktop.Tests;

public sealed class HomeViewBindingTests
{
    [Fact]
    public void TemplateGridUsesTheHomeViewModelCommandInsteadOfTheWindowTypeCast()
    {
        var view = File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "brand-assets",
            "views",
            "HomeView.axaml"));
        var templateGrid = view[
            view.IndexOf("<TextBlock Text=\"Modèles disponibles\"", StringComparison.Ordinal)..];
        templateGrid = templateGrid[..templateGrid.IndexOf("</Border>", StringComparison.Ordinal)];

        Assert.Contains(
            "Command=\"{Binding $parent[UserControl].DataContext.UseFrameworkForProjectCommand}\"",
            templateGrid,
            StringComparison.Ordinal);
    }
}

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FrameForge.Desktop.ViewModels;

namespace FrameForge.Desktop.Tests;

[Collection("Avalonia UI")]
public sealed class BreadcrumbTests
{
    [Fact]
    public async Task TrailFollowsThePageAndItsParentsNavigateFromTheKeyboard()
    {
        var directory = Path.Combine(Directory.GetCurrentDirectory(), $"frameforge-ui-crumbs-{Guid.NewGuid():N}");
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
                    Assert.Equal("Accueil", Trail(shell));

                    UiTestApplication.Navigate(shell, "Fiche");
                    Assert.Equal("Travailler › Catalogue › ASP.NET Core", Trail(shell));
                    UiTestApplication.Navigate(shell, "Diagnostic");
                    Assert.Equal("Mon poste › Préparer mon poste › Diagnostic", Trail(shell));
                    UiTestApplication.Navigate(shell, "Paramètres");
                    Assert.Equal("Paramètres › Apparence", Trail(shell));
                    shell.SettingsScreen.SelectedSection = "Raccourcis";
                    Assert.Equal("Paramètres › Raccourcis", Trail(shell));

                    UiTestApplication.Navigate(shell, "Documentation");
                    Assert.True(shell.DocumentationScreen.OpenTopic("GLOSSAIRE.md", "Recette"));
                    Assert.Equal("Documentation › Glossaire › Recette", Trail(shell));

                    Dispatcher.UIThread.RunJobs();
                    var trail = window.GetVisualDescendants().OfType<ItemsControl>()
                        .Single(control => AutomationProperties.GetName(control) == "Fil d’Ariane");
                    var links = trail.GetVisualDescendants().OfType<Button>()
                        .Where(button => button.IsEffectivelyVisible).ToArray();
                    Assert.Equal(
                        ["Aller à Documentation", "Aller à Glossaire"],
                        links.Select(button => AutomationProperties.GetName(button)));
                    Assert.True(links[1].Focus(NavigationMethod.Tab));
                    window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                    window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                    Dispatcher.UIThread.RunJobs();
                    Assert.Null(shell.DocumentationScreen.SelectedSection);
                    Assert.Equal("Documentation › Glossaire", Trail(shell));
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

    private static string Trail(MainWindowViewModel shell) =>
        string.Join(" › ", shell.Breadcrumbs.Select(segment => segment.Label));
}

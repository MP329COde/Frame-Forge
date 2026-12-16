using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FrameForge.Desktop.Controls;
using FrameForge.Desktop.ViewModels;

namespace FrameForge.Desktop.Tests;

/// <summary>
/// DSGN-DA-08 : chaque écran de la matrice expose un état vide, de chargement, d'erreur ou hors ligne
/// réellement rendu, atteint par un état réel du ViewModel (aucun état simulé dans l'interface).
/// </summary>
[Collection("Avalonia UI")]
public sealed class ScreenStatesTests
{
    public static TheoryData<string> Screens =>
    [
        "Accueil", "Catalogue", "Comparer", "Fiche", "Décrire", "Assistant", "Modèles", "Brouillon",
        "Documentation", "Paramètres"
    ];

    [Theory]
    [MemberData(nameof(Screens))]
    public async Task EachScreenRendersAStateNoticeFromARealViewModelState(string screen)
    {
        var directory = Path.Combine(Directory.GetCurrentDirectory(), $"frameforge-ui-states-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            using var session = HeadlessUnitTestSession.StartNew(
                typeof(UiTestApplication), AvaloniaTestIsolationLevel.PerTest);
            await session.Dispatch(async () =>
            {
                var window = UiTestApplication.CreateWindow(directory);
                try
                {
                    window.Width = 1440;
                    window.Height = 900;
                    window.Show();
                    var shell = Assert.IsType<MainWindowViewModel>(window.DataContext);
                    await shell.ProjectsScreen.LoadProjectHistoryAsync();
                    var expected = Prepare(shell, screen);
                    UiTestApplication.Navigate(shell, screen);
                    window.InvalidateMeasure();
                    window.Measure(window.Bounds.Size);
                    window.Arrange(new Rect(window.Bounds.Size));
                    Dispatcher.UIThread.RunJobs();
                    AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);

                    var notices = window.GetVisualDescendants().OfType<StateNotice>()
                        .Where(notice => notice.IsEffectivelyVisible && notice.Bounds.Height > 0).ToArray();
                    Assert.Contains(notices, notice => notice.Kind == expected.Kind && notice.Title == expected.Title);
                    Assert.All(notices, notice => Assert.False(string.IsNullOrWhiteSpace(notice.Title)));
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

    private static (StateNoticeKind Kind, string Title) Prepare(MainWindowViewModel shell, string screen)
    {
        switch (screen)
        {
            case "Accueil":
                return (StateNoticeKind.Empty, "Aucun projet récent");
            case "Catalogue":
                shell.CatalogScreen.SearchQuery = "zzzz-introuvable";
                return (StateNoticeKind.Empty, "Aucun framework trouvé");
            case "Comparer":
                return (StateNoticeKind.Empty, "Aucun framework à comparer");
            case "Fiche":
                return (StateNoticeKind.Empty, "Prérequis non vérifiés");
            case "Décrire":
                return (StateNoticeKind.Empty, "Aucune analyse pour l’instant");
            case "Assistant":
                shell.NewProjectScreen.FrameworkSearchQuery = "zzzz-introuvable";
                return (StateNoticeKind.Empty, "Aucun framework trouvé");
            case "Modèles":
                return (StateNoticeKind.Empty, "Aucun modèle local");
            case "Brouillon":
                return (StateNoticeKind.Empty, "Aucun fichier dans ce brouillon");
            case "Documentation":
                shell.DocumentationScreen.SearchQuery = "zzzz-introuvable";
                return (StateNoticeKind.Empty, "Aucun résultat");
            case "Paramètres":
                shell.SettingsScreen.SelectedSection = "Instance";
                return (StateNoticeKind.Empty, "Aucune instance connectée");
            default:
                throw new ArgumentOutOfRangeException(nameof(screen), screen, null);
        }
    }
}

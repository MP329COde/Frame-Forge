using System.Diagnostics;
using Avalonia.Controls;
using FrameForge.Desktop.Views;

namespace FrameForge.Desktop.Services;

/// <summary>
/// Orchestre le démarrage : l'écran d'ouverture reste affiché pendant l'initialisation réelle, puis la
/// fenêtre principale est affichée et l'écran d'ouverture disparaît. Il n'y a aucune attente factice ;
/// seule une durée minimale très courte évite un clignotement quand l'initialisation est quasi immédiate.
/// </summary>
public static class StartupSequence
{
    /// <summary>Durée minimale d'affichage de l'écran d'ouverture, uniquement contre le clignotement.</summary>
    public static readonly TimeSpan MinimumVisible = TimeSpan.FromMilliseconds(150);

    /// <summary>
    /// Attend l'initialisation (<paramref name="initializeAsync"/>), affiche la fenêtre obtenue, la déclare
    /// fenêtre principale via <paramref name="activate"/>, puis ferme <paramref name="splash"/>.
    /// </summary>
    public static async Task<Window> RunAsync(
        SplashWindow splash,
        Func<Task<Window>> initializeAsync,
        Action<Window> activate,
        TimeSpan? minimumVisible = null)
    {
        var clock = Stopwatch.StartNew();
        Window main;
        try
        {
            main = await initializeAsync();
        }
        catch
        {
            splash.Close();
            throw;
        }

        var remaining = (minimumVisible ?? MinimumVisible) - clock.Elapsed;
        if (remaining > TimeSpan.Zero)
        {
            await Task.Delay(remaining);
        }

        main.Show();
        activate(main);
        await splash.DismissAsync();
        return main;
    }
}

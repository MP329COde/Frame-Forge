using Avalonia.Animation;
using Avalonia.Controls;
using FrameForge.Desktop.Design;

namespace FrameForge.Desktop.Views;

/// <summary>
/// Écran d'ouverture affiché pendant l'initialisation réelle de l'application (catalogue, configuration,
/// historique). Il n'affiche ni progression ni pourcentage : il ne fait que couvrir le chargement.
/// </summary>
public partial class SplashWindow : Window
{
    public SplashWindow()
    {
        InitializeComponent();
        Opened += (_, _) => Motion.Appear(SplashContent, durationKey: "DurationSplash",
            easingKey: "EaseEmphasized", offset: 12);
    }

    /// <summary>
    /// Masque l'écran d'ouverture : fondu court, ou fermeture immédiate quand les animations sont réduites.
    /// Le fondu est borné dans le temps et ne bloque jamais la suite.
    /// </summary>
    public async Task DismissAsync()
    {
        if (!Motion.IsReduced(this))
        {
            var duration = Motion.DurationOf("DurationSplash", TimeSpan.FromMilliseconds(240));
            var fade = new Animation
            {
                Duration = duration,
                Easing = Motion.EasingOf("EaseExit"),
                FillMode = FillMode.Forward,
                Children =
                {
                    new Avalonia.Animation.KeyFrame
                    {
                        Cue = new Cue(0),
                        Setters = { new Avalonia.Styling.Setter(OpacityProperty, 1d) }
                    },
                    new Avalonia.Animation.KeyFrame
                    {
                        Cue = new Cue(1),
                        Setters = { new Avalonia.Styling.Setter(OpacityProperty, 0d) }
                    }
                }
            };
            await Task.WhenAny(fade.RunAsync(this), Task.Delay(duration * 2));
        }

        Close();
    }
}

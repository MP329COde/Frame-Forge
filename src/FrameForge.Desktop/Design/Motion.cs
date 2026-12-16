using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;

namespace FrameForge.Desktop.Design;

/// <summary>
/// Mouvement applicatif piloté par code : durées et courbes viennent des jetons de <c>design/tokens.json</c>
/// (ressources <c>Duration*</c> et <c>Ease*</c>), et rien ne démarre quand la fenêtre porte la classe
/// <see cref="ReduceMotionClass"/>. Les transitions déclaratives sont dans <c>FrameForgeMotion.axaml</c>.
/// </summary>
public static class Motion
{
    /// <summary>Classe portée par la fenêtre quand les animations sont réduites.</summary>
    public const string ReduceMotionClass = "reduce-motion";

    /// <summary>Nombre maximal d'éléments décalés ; les suivants apparaissent avec le dernier.</summary>
    public const int MaximumStaggeredItems = 8;

    private const double EnterOffset = 8;
    private static readonly TimeSpan BatchWindow = TimeSpan.FromMilliseconds(60);
    private static readonly TimeSpan BatchCooldown = TimeSpan.FromMilliseconds(600);

    public static readonly AttachedProperty<bool> StaggerProperty =
        AvaloniaProperty.RegisterAttached<ItemsControl, ItemsControl, bool>("Stagger");

    private static readonly AttachedProperty<DateTime> BatchStartProperty =
        AvaloniaProperty.RegisterAttached<ItemsControl, ItemsControl, DateTime>("BatchStart");

    static Motion()
    {
        StaggerProperty.Changed.AddClassHandler<ItemsControl>((control, args) =>
        {
            if (args.NewValue is true)
            {
                control.ContainerPrepared += HandleContainerPrepared;
            }
            else
            {
                control.ContainerPrepared -= HandleContainerPrepared;
            }
        });
    }

    public static bool GetStagger(ItemsControl control) => control.GetValue(StaggerProperty);

    public static void SetStagger(ItemsControl control, bool value) => control.SetValue(StaggerProperty, value);

    /// <summary>Indique si les animations sont réduites pour la fenêtre qui contient le visuel.</summary>
    public static bool IsReduced(Visual visual) =>
        TopLevel.GetTopLevel(visual) is not { } top || top.Classes.Contains(ReduceMotionClass);

    /// <summary>Durée d'un jeton de mouvement (par exemple <c>DurationBase</c>).</summary>
    public static TimeSpan DurationOf(string resourceKey, TimeSpan fallback) =>
        Application.Current is { } app
        && app.TryGetResource(resourceKey, app.ActualThemeVariant, out var value)
        && value is TimeSpan duration
            ? duration
            : fallback;

    /// <summary>Courbe d'un jeton de mouvement (par exemple <c>EaseStandard</c>).</summary>
    public static Easing EasingOf(string resourceKey) =>
        Application.Current is { } app
        && app.TryGetResource(resourceKey, app.ActualThemeVariant, out var value)
        && value is Easing easing
            ? easing
            : new SplineEasing(0.2, 0, 0, 1);

    /// <summary>
    /// Fait apparaître le contrôle en fondu avec un léger glissement vertical. Sans effet quand les animations
    /// sont réduites ; n'attend jamais : l'état final est celui du contrôle, l'animation ne fait que l'habiller.
    /// </summary>
    public static void Appear(Control control, TimeSpan delay = default, string durationKey = "DurationSlow",
        string easingKey = "EaseStandard", double offset = EnterOffset)
    {
        if (IsReduced(control))
        {
            return;
        }

        var translate = new TranslateTransform();
        control.RenderTransform = translate;
        var animation = new Animation
        {
            Duration = DurationOf(durationKey, TimeSpan.FromMilliseconds(200)),
            Delay = delay,
            Easing = EasingOf(easingKey),
            FillMode = FillMode.Backward,
            Children =
            {
                new KeyFrame
                {
                    Cue = new Cue(0),
                    Setters =
                    {
                        new Setter(Visual.OpacityProperty, 0d),
                        new Setter(TranslateTransform.YProperty, offset)
                    }
                },
                new KeyFrame
                {
                    Cue = new Cue(1),
                    Setters =
                    {
                        new Setter(Visual.OpacityProperty, 1d),
                        new Setter(TranslateTransform.YProperty, 0d)
                    }
                }
            }
        };
        _ = RunAsync(animation, control);
    }

    /// <summary>
    /// Fait apparaître en cascade les blocs d'un écran : on descend jusqu'au premier panneau qui a au moins deux
    /// enfants visibles.
    /// </summary>
    public static void Cascade(Control screen)
    {
        var current = screen;
        while (current is not null)
        {
            var children = current.GetVisualChildren().OfType<Control>().Where(child => child.IsVisible).ToArray();
            if (current is Panel && children.Length > 1)
            {
                for (var index = 0; index < children.Length; index++)
                {
                    Appear(children[index], StaggerDelay(index));
                }

                return;
            }

            current = children.FirstOrDefault();
        }
    }

    /// <summary>Retard d'apparition du n-ième élément d'une liste, plafonné à <see cref="MaximumStaggeredItems"/>.</summary>
    public static TimeSpan StaggerDelay(int index) =>
        TimeSpan.FromTicks(DurationOf("DurationStagger", TimeSpan.FromMilliseconds(40)).Ticks
            * Math.Clamp(index, 0, MaximumStaggeredItems));

    private static async Task RunAsync(Animation animation, Control control)
    {
        try
        {
            await animation.RunAsync(control);
        }
        catch (OperationCanceledException)
        {
            // Le contrôle a été détaché pendant l'animation : rien à restaurer.
        }
    }

    private static void HandleContainerPrepared(object? sender, ContainerPreparedEventArgs args)
    {
        if (sender is not ItemsControl items || args.Container is not Control container || IsReduced(items))
        {
            return;
        }

        // Une salve = les conteneurs préparés dans la même fenêtre de 60 ms. Une nouvelle salve n'est
        // acceptée qu'après 600 ms, pour qu'un filtre tapé au clavier ne fasse pas clignoter la liste.
        var now = DateTime.UtcNow;
        var start = items.GetValue(BatchStartProperty);
        if (now - start > BatchWindow)
        {
            if (now - start < BatchCooldown)
            {
                return;
            }

            items.SetValue(BatchStartProperty, now);
        }

        Appear(container, StaggerDelay(args.Index), "DurationBase");
    }
}

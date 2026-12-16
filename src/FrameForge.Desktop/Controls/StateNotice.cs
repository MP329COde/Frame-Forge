using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;

namespace FrameForge.Desktop.Controls;

/// <summary>Nature de l'état affiché par <see cref="StateNotice"/>.</summary>
public enum StateNoticeKind
{
    /// <summary>Aucune donnée à afficher.</summary>
    Empty,

    /// <summary>Opération locale en cours.</summary>
    Loading,

    /// <summary>Opération terminée en échec.</summary>
    Error,

    /// <summary>Accès réseau absent, refusé ou non autorisé : seules les données locales sont utilisées.</summary>
    Offline
}

/// <summary>
/// Carte d'état réutilisable (vide, chargement, erreur, hors ligne) construite à partir des styles
/// <c>empty-state</c> et <c>error-card</c> existants. Le contrôle ne simule aucun état : sa visibilité
/// est liée à un état réel du ViewModel.
/// </summary>
public sealed class StateNotice : UserControl
{
    public static readonly StyledProperty<StateNoticeKind> KindProperty =
        AvaloniaProperty.Register<StateNotice, StateNoticeKind>(nameof(Kind));

    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<StateNotice, string?>(nameof(Title));

    public static readonly StyledProperty<string?> MessageProperty =
        AvaloniaProperty.Register<StateNotice, string?>(nameof(Message));

    public static readonly StyledProperty<Geometry?> IconProperty =
        AvaloniaProperty.Register<StateNotice, Geometry?>(nameof(Icon));

    static StateNotice()
    {
        KindProperty.Changed.AddClassHandler<StateNotice>((notice, _) => notice.Rebuild());
        TitleProperty.Changed.AddClassHandler<StateNotice>((notice, _) => notice.Rebuild());
        MessageProperty.Changed.AddClassHandler<StateNotice>((notice, _) => notice.Rebuild());
        IconProperty.Changed.AddClassHandler<StateNotice>((notice, _) => notice.Rebuild());
    }

    public StateNotice() => Rebuild();

    public StateNoticeKind Kind { get => GetValue(KindProperty); set => SetValue(KindProperty, value); }

    public string? Title { get => GetValue(TitleProperty); set => SetValue(TitleProperty, value); }

    public string? Message { get => GetValue(MessageProperty); set => SetValue(MessageProperty, value); }

    public Geometry? Icon { get => GetValue(IconProperty); set => SetValue(IconProperty, value); }

    private void Rebuild()
    {
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Bind(StackPanel.SpacingProperty, this.GetResourceObservable("Gap4"));
        var title = new TextBlock { Text = Title, TextWrapping = TextWrapping.Wrap };
        title.Classes.Add("section-title");
        text.Children.Add(title);
        if (!string.IsNullOrWhiteSpace(Message))
        {
            var message = new TextBlock { Text = Message, TextWrapping = TextWrapping.Wrap };
            message.Classes.Add("muted");
            text.Children.Add(message);
        }

        if (Kind == StateNoticeKind.Loading)
        {
            var progress = new ProgressBar { IsIndeterminate = true };
            progress.Classes.Add("state-loading");
            AutomationProperties.SetName(progress, Title);
            text.Children.Add(progress);
        }

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        grid.Bind(Grid.ColumnSpacingProperty, this.GetResourceObservable("Gap16"));
        if (Icon is { } icon)
        {
            var path = new Avalonia.Controls.Shapes.Path { Data = icon };
            path.Classes.Add("lucide-icon");
            path.Bind(Layoutable.WidthProperty, this.GetResourceObservable("PageIconGlyph"));
            path.Bind(Layoutable.HeightProperty, this.GetResourceObservable("PageIconGlyph"));
            path.Bind(Shape.StrokeProperty, this.GetResourceObservable(
                Kind == StateNoticeKind.Error ? "DangerBrush" : "MutedTextBrush"));
            grid.Children.Add(path);
        }

        Grid.SetColumn(text, 1);
        grid.Children.Add(text);

        var border = new Border { Child = grid };
        border.Classes.Add(Kind == StateNoticeKind.Error ? "error-card" : "empty-state");
        border.Classes.Add("state-notice");
        Content = border;

        AutomationProperties.SetName(this, Title);
        AutomationProperties.SetLiveSetting(this, Kind == StateNoticeKind.Error
            ? AutomationLiveSetting.Assertive
            : AutomationLiveSetting.Polite);
    }
}

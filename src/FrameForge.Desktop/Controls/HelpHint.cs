using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Styling;
using Avalonia.Layout;
using Avalonia.Media;
using FrameForge.Desktop.Services;
using FrameForge.Desktop.ViewModels;

namespace FrameForge.Desktop.Controls;

/// <summary>
/// Icône d'aide « ? » accessible au clavier : Tab pour la focaliser, Entrée ou Espace pour afficher une
/// explication courte, puis « En savoir plus » pour ouvrir la section correspondante de la documentation
/// intégrée. Le contenu vient de <see cref="HelpTopics"/> ; aucune requête réseau n'est effectuée.
/// </summary>
public sealed class HelpHint : Button
{
    public static readonly StyledProperty<string?> TopicProperty =
        AvaloniaProperty.Register<HelpHint, string?>(nameof(Topic));

    static HelpHint() => TopicProperty.Changed.AddClassHandler<HelpHint>((hint, _) => hint.Rebuild());

    // Le contour est posé par des styles (et non des valeurs locales) pour que l'anneau de focus du thème
    // s'affiche au clavier.
    private static Styles CreateStyles()
    {
        var idle = new Style(selector => selector.OfType<HelpHint>());
        idle.Setters.Add(new Setter(BorderBrushProperty, new DynamicResourceExtension("StrongBorderBrush")));
        idle.Setters.Add(new Setter(BorderThicknessProperty, new Thickness(1)));
        idle.Setters.Add(new Setter(BackgroundProperty, new DynamicResourceExtension("RaisedSurfaceBrush")));
        var focus = new Style(selector => selector.OfType<HelpHint>().Class(":focus-visible"));
        focus.Setters.Add(new Setter(BorderBrushProperty, new DynamicResourceExtension("FocusRingBrush")));
        focus.Setters.Add(new Setter(BorderThicknessProperty, new Thickness(2)));
        return [idle, focus];
    }

    public HelpHint()
    {
        Styles.AddRange(CreateStyles());
        Width = 24;
        Height = 24;
        MinHeight = 24;
        Padding = new Thickness(0);
        CornerRadius = new CornerRadius(12);
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Center;
        Content = new TextBlock
        {
            Text = "?",
            FontWeight = FontWeight.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Rebuild();
    }

    /// <summary>Clé d'une notion de <see cref="HelpTopics"/>.</summary>
    public string? Topic { get => GetValue(TopicProperty); set => SetValue(TopicProperty, value); }

    /// <summary>Notion actuellement expliquée, ou <see langword="null"/> si la clé est inconnue.</summary>
    public HelpTopic? ResolvedTopic => HelpTopics.Find(Topic);

    /// <summary>Ouvre la section de documentation de la notion. Retourne faux si elle est introuvable.</summary>
    public bool OpenDocumentation(MainWindowViewModel shell)
    {
        ArgumentNullException.ThrowIfNull(shell);
        if (ResolvedTopic is not { } topic
            || !shell.DocumentationScreen.OpenTopic(topic.DocumentPath, topic.SectionTitle))
        {
            return false;
        }

        shell.NavigateToDocumentationCommand.Execute(null);
        return true;
    }

    private void Rebuild()
    {
        var topic = ResolvedTopic;
        if (topic is null)
        {
            Flyout = null;
            AutomationProperties.SetName(this, "Aide indisponible");
            return;
        }

        var name = $"Aide : {topic.Title}";
        AutomationProperties.SetName(this, name);
        AutomationProperties.SetHelpText(this, topic.Summary);
        ToolTip.SetTip(this, name);

        var panel = new StackPanel { Spacing = 8, MaxWidth = 360 };
        panel.Children.Add(new TextBlock
        {
            Text = topic.Title,
            FontWeight = FontWeight.SemiBold,
            TextWrapping = TextWrapping.Wrap,
        });
        panel.Children.Add(new TextBlock { Text = topic.Summary, TextWrapping = TextWrapping.Wrap });
        var more = new Button { Content = "En savoir plus", HorizontalAlignment = HorizontalAlignment.Left };
        more.Classes.Add("secondary");
        AutomationProperties.SetName(more, $"En savoir plus sur {topic.Title} dans la documentation");
        more.Click += (_, _) =>
        {
            if (TopLevel.GetTopLevel(this)?.DataContext is MainWindowViewModel shell)
            {
                OpenDocumentation(shell);
            }

            (Flyout as FlyoutBase)?.Hide();
        };
        panel.Children.Add(more);
        Flyout = new Flyout { Content = panel, Placement = PlacementMode.BottomEdgeAlignedLeft };
    }
}

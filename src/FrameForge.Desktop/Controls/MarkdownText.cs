using System.Text;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;

namespace FrameForge.Desktop.Controls;

/// <summary>
/// Affichage lisible et en lecture seule d'un sous-ensemble de Markdown : titres, paragraphes, listes,
/// citations, blocs de code, tableaux, gras et code en ligne. Les liens internes (<c>.md</c> ou <c>#ancre</c>)
/// sont activables via <see cref="LinkActivated"/> ; les liens externes ne sont jamais ouverts, leur adresse
/// est affichée en toutes lettres.
/// </summary>
public sealed partial class MarkdownText : UserControl
{
    public static readonly StyledProperty<string?> MarkdownProperty =
        AvaloniaProperty.Register<MarkdownText, string?>(nameof(Markdown));

    static MarkdownText() => MarkdownProperty.Changed.AddClassHandler<MarkdownText>((view, _) => view.Rebuild());

    public MarkdownText() => Rebuild();

    /// <summary>Texte Markdown à afficher.</summary>
    public string? Markdown { get => GetValue(MarkdownProperty); set => SetValue(MarkdownProperty, value); }

    /// <summary>Levé avec la cible d'un lien interne lorsque l'utilisateur l'active.</summary>
    public event EventHandler<string>? LinkActivated;

    internal void ActivateLink(string target) => LinkActivated?.Invoke(this, target);

    private readonly List<(string Label, string Target)> pendingLinks = [];

    private void Add(StackPanel root, Control block)
    {
        root.Children.Add(block);
        if (pendingLinks.Count > 0)
        {
            var row = new WrapPanel();
            row.Children.Add(new TextBlock
            {
                Text = "Voir aussi :",
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center,
                FontSize = 13,
            });
            foreach (var (label, target) in pendingLinks.DistinctBy(link => link.Target))
            {
                row.Children.Add(LinkButton(label, target));
            }

            pendingLinks.Clear();
            root.Children.Add(row);
        }
    }

    private void Rebuild()
    {
        pendingLinks.Clear();
        var root = new StackPanel { Spacing = 8 };
        root.Bind(StackPanel.SpacingProperty, this.GetResourceObservable("Gap8"));
        var lines = (Markdown ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var index = 0;
        while (index < lines.Length)
        {
            var line = lines[index];
            var trimmed = line.TrimStart();
            if (trimmed.Length == 0)
            {
                index++;
            }
            else if (trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal))
            {
                var fence = trimmed[..3];
                var code = new List<string>();
                index++;
                while (index < lines.Length && !lines[index].TrimStart().StartsWith(fence, StringComparison.Ordinal))
                {
                    code.Add(lines[index++]);
                }

                index++;
                Add(root, CodeBlock(string.Join('\n', code)));
            }
            else if (HeadingPattern().Match(line) is { Success: true } heading)
            {
                Add(root, Heading(heading.Groups[2].Value.Trim(), heading.Groups[1].Length));
                index++;
            }
            else if (trimmed.StartsWith('|') && index + 1 < lines.Length && SeparatorPattern().IsMatch(lines[index + 1]))
            {
                var rows = new List<string[]> { Cells(line) };
                index += 2;
                while (index < lines.Length && lines[index].TrimStart().StartsWith('|'))
                {
                    rows.Add(Cells(lines[index++]));
                }

                Add(root, Table(rows));
            }
            else if (ListPattern().IsMatch(line))
            {
                var items = new StackPanel { Spacing = 4 };
                while (index < lines.Length && ListPattern().Match(lines[index]) is { Success: true } item)
                {
                    var text = new StringBuilder(item.Groups[3].Value);
                    index++;
                    while (index < lines.Length && lines[index].Length > 0
                           && lines[index].StartsWith("  ", StringComparison.Ordinal)
                           && !ListPattern().IsMatch(lines[index]))
                    {
                        text.Append(' ').Append(lines[index++].Trim());
                    }

                    items.Children.Add(ListItem(item.Groups[2].Value, text.ToString(), item.Groups[1].Length));
                }

                Add(root, items);
            }
            else if (trimmed.StartsWith('>'))
            {
                var quote = new StringBuilder();
                while (index < lines.Length && lines[index].TrimStart().StartsWith('>'))
                {
                    quote.Append(lines[index++].TrimStart().TrimStart('>').Trim()).Append(' ');
                }

                var border = new Border { BorderThickness = new Thickness(3, 0, 0, 0), Padding = new Thickness(12, 4, 0, 4) };
                border.Bind(Border.BorderBrushProperty, this.GetResourceObservable("StrongBorderBrush"));
                border.Child = Paragraph(quote.ToString().Trim());
                Add(root, border);
            }
            else
            {
                var paragraph = new StringBuilder();
                while (index < lines.Length && lines[index].Trim().Length > 0 && !StartsBlock(lines, index))
                {
                    paragraph.Append(lines[index++].Trim()).Append(' ');
                }

                Add(root, Paragraph(paragraph.ToString().Trim()));
            }
        }

        Content = root;
    }

    private static bool StartsBlock(string[] lines, int index)
    {
        var trimmed = lines[index].TrimStart();
        return trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal)
            || HeadingPattern().IsMatch(lines[index]) || ListPattern().IsMatch(lines[index])
            || trimmed.StartsWith('>') || trimmed.StartsWith('|');
    }

    private static string[] Cells(string line) =>
        line.Trim().Trim('|').Split('|').Select(cell => cell.Trim()).ToArray();

    private Control Heading(string text, int level)
    {
        var block = new TextBlock { TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold };
        block.Classes.Add(level <= 1 ? "page-title" : "section-title");
        if (level >= 3)
        {
            block.FontSize = 14;
        }

        if (level > 1)
        {
            block.Margin = new Thickness(0, level == 2 ? 12 : 6, 0, 0);
        }

        AddInlines(block, text);
        return block;
    }

    private Control Paragraph(string text)
    {
        var block = new TextBlock { TextWrapping = TextWrapping.Wrap, LineHeight = 22 };
        AddInlines(block, text);
        return block;
    }

    private Control ListItem(string marker, string text, int indent)
    {
        var grid = new Grid { Margin = new Thickness(Math.Max(0, indent) * 4 + 8, 0, 0, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        var bullet = new TextBlock { Text = char.IsDigit(marker[0]) ? marker : "•", Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Top };
        var body = new TextBlock { TextWrapping = TextWrapping.Wrap, LineHeight = 22 };
        AddInlines(body, text);
        Grid.SetColumn(body, 1);
        grid.Children.Add(bullet);
        grid.Children.Add(body);
        return grid;
    }

    private Control CodeBlock(string code)
    {
        var text = new SelectableTextBlock { Text = code, TextWrapping = TextWrapping.Wrap };
        text.Bind(TextBlock.FontFamilyProperty, this.GetResourceObservable("CodeFontFamily"));
        var border = new Border { Padding = new Thickness(12), Child = text };
        border.Bind(Border.CornerRadiusProperty, this.GetResourceObservable("RadiusSmall"));
        border.Bind(Border.BackgroundProperty, this.GetResourceObservable("RaisedSurfaceBrush"));
        AutomationProperties.SetName(border, "Exemple de code");
        return border;
    }

    private Control Table(List<string[]> rows)
    {
        var columns = rows[0].Length;
        var grid = new Grid();
        for (var column = 0; column < columns; column++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition(column == columns - 1 ? new GridLength(1, GridUnitType.Star) : new GridLength(1, GridUnitType.Auto)));
        }

        for (var row = 0; row < rows.Count; row++)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            for (var column = 0; column < columns; column++)
            {
                var cell = new TextBlock
                {
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 16, 8),
                    FontWeight = row == 0 ? FontWeight.SemiBold : FontWeight.Normal,
                };
                AddInlines(cell, column < rows[row].Length ? rows[row][column] : string.Empty);
                Grid.SetRow(cell, row);
                Grid.SetColumn(cell, column);
                grid.Children.Add(cell);
            }
        }

        AutomationProperties.SetName(grid, "Tableau");
        return grid;
    }

    private void AddInlines(TextBlock block, string text)
    {
        var position = 0;
        foreach (Match match in InlinePattern().Matches(text))
        {
            AddRun(block, text[position..match.Index]);
            position = match.Index + match.Length;
            if (match.Groups["code"].Success)
            {
                var run = new Run(match.Groups["code"].Value) { FontWeight = FontWeight.SemiBold };
                run.Bind(TextElement.FontFamilyProperty, this.GetResourceObservable("CodeFontFamily"));
                block.Inlines!.Add(run);
            }
            else if (match.Groups["bold"].Success)
            {
                block.Inlines!.Add(new Run(match.Groups["bold"].Value) { FontWeight = FontWeight.Bold });
            }
            else
            {
                var label = match.Groups["label"].Value;
                var target = match.Groups["target"].Value;
                if (target.Contains("://", StringComparison.Ordinal) || target.StartsWith("mailto:", StringComparison.Ordinal))
                {
                    AddRun(block, $"{label} ({target})");
                }
                else if (target.EndsWith(".md", StringComparison.OrdinalIgnoreCase) || target.Contains(".md#", StringComparison.OrdinalIgnoreCase)
                         || target.StartsWith('#'))
                {
                    var run = new Run(label) { TextDecorations = [new TextDecoration { Location = TextDecorationLocation.Underline }] };
                    run.Bind(TextElement.ForegroundProperty, this.GetResourceObservable("BrandTextBrush"));
                    block.Inlines!.Add(run);
                    pendingLinks.Add((label, target));
                }
                else
                {
                    // Fichier du dépôt non embarqué : le libellé reste lisible, sans faux lien.
                    AddRun(block, label);
                }
            }
        }

        AddRun(block, text[position..]);
    }

    private static void AddRun(TextBlock block, string text)
    {
        if (text.Length > 0)
        {
            block.Inlines!.Add(new Run(text));
        }
    }

    private Button LinkButton(string label, string target)
    {
        var text = new TextBlock { Text = label, TextDecorations = [new TextDecoration { Location = TextDecorationLocation.Underline }] };
        text.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BrandTextBrush"));
        var button = new Button
        {
            Content = text,
            Padding = new Thickness(0),
            MinHeight = 0,
            Background = Brushes.Transparent,
            Margin = new Thickness(0, 0, 12, 0),
        };
        AutomationProperties.SetName(button, $"Ouvrir la section : {label}");
        button.Click += (_, _) => ActivateLink(target);
        return button;
    }

    [GeneratedRegex(@"^ {0,3}(#{1,6})[ \t]+(.+?)(?:[ \t]+#+)?[ \t]*$", RegexOptions.CultureInvariant)]
    private static partial Regex HeadingPattern();

    [GeneratedRegex(@"^\s*\|?\s*:?-{3,}:?\s*(\|\s*:?-{3,}:?\s*)*\|?\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex SeparatorPattern();

    [GeneratedRegex(@"^(\s*)([-*+]|\d+\.)\s+(.*)$", RegexOptions.CultureInvariant)]
    private static partial Regex ListPattern();

    [GeneratedRegex(@"`(?<code>[^`]+)`|\*\*(?<bold>[^*]+)\*\*|\[(?<label>[^\]]+)\]\((?<target>[^)\s]+)\)", RegexOptions.CultureInvariant)]
    private static partial Regex InlinePattern();
}

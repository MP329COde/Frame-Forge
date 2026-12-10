using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using FrameForge.Desktop.Design;

namespace FrameForge.Desktop.Controls;

/// <summary>
/// Pastille d'identité d'un framework, service ou outil : logo de marque si disponible et autorisé,
/// sinon initiales. Aucun accès réseau : les glyphes sont embarqués.
/// </summary>
public sealed class BrandBadge : Border
{
    public static readonly StyledProperty<string?> IconKeyProperty =
        AvaloniaProperty.Register<BrandBadge, string?>(nameof(IconKey));

    public static readonly StyledProperty<string?> MarkProperty =
        AvaloniaProperty.Register<BrandBadge, string?>(nameof(Mark));

    public static readonly StyledProperty<IBrush?> FallbackBrushProperty =
        AvaloniaProperty.Register<BrandBadge, IBrush?>(nameof(FallbackBrush));

    public static readonly StyledProperty<double> SizeProperty =
        AvaloniaProperty.Register<BrandBadge, double>(nameof(Size), 40);

    static BrandBadge()
    {
        IconKeyProperty.Changed.AddClassHandler<BrandBadge>((badge, _) => badge.Rebuild());
        MarkProperty.Changed.AddClassHandler<BrandBadge>((badge, _) => badge.Rebuild());
        FallbackBrushProperty.Changed.AddClassHandler<BrandBadge>((badge, _) => badge.Rebuild());
        SizeProperty.Changed.AddClassHandler<BrandBadge>((badge, _) => badge.Rebuild());
    }

    public BrandBadge()
    {
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Center;
        ActualThemeVariantChanged += (_, _) => Rebuild();
        Rebuild();
    }

    public string? IconKey { get => GetValue(IconKeyProperty); set => SetValue(IconKeyProperty, value); }

    public string? Mark { get => GetValue(MarkProperty); set => SetValue(MarkProperty, value); }

    public IBrush? FallbackBrush { get => GetValue(FallbackBrushProperty); set => SetValue(FallbackBrushProperty, value); }

    public double Size { get => GetValue(SizeProperty); set => SetValue(SizeProperty, value); }

    private void Rebuild()
    {
        var size = Size;
        Width = size;
        Height = size;
        CornerRadius = new CornerRadius(Math.Max(6, size * 0.25));
        var icon = BrandIconData.Find(IconKey);
        if (icon is null)
        {
            Background = FallbackBrush ?? Brushes.SlateGray;
            BorderThickness = new Thickness(0);
            var mark = new TextBlock
            {
                Text = Mark,
                FontWeight = FontWeight.Bold,
                FontSize = Math.Max(11, size * 0.36),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            mark.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("OnFrameworkBrush"));
            Child = mark;
            return;
        }

        var dark = ActualThemeVariant == ThemeVariant.Dark;
        var brand = Color.Parse(icon.Hex);
        var luminance = (0.2126 * brand.R + 0.7152 * brand.G + 0.0722 * brand.B) / 255d;
        // Un logo noir disparaît sur fond sombre, un logo très clair sur fond clair : on bascule sur le texte du thème.
        var glyph = dark && luminance < 0.28 ? Color.Parse("#F2F4F7")
            : !dark && luminance > 0.78 ? Color.Parse("#1B1F27")
            : brand;
        Background = new SolidColorBrush(glyph, dark ? 0.18 : 0.12);
        BorderBrush = new SolidColorBrush(glyph, 0.35);
        BorderThickness = new Thickness(1);
        Child = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse(icon.PathData),
            Fill = new SolidColorBrush(glyph),
            Stretch = Stretch.Uniform,
            Width = size * 0.56,
            Height = size * 0.56,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(this, icon.Title);
    }
}

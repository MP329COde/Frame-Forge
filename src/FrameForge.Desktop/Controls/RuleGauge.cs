using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Media;

namespace FrameForge.Desktop.Controls;

/// <summary>
/// Jauge « règle » : piste fine, remplissage braise et graduations en dessous. Elle ne représente qu'une
/// progression réelle (outils prêts, avancement d'une installation) ; aucune valeur n'est simulée. Quand les animations sont actives, le remplissage rejoint la valeur réelle.
/// La valeur est exposée aux technologies d'assistance comme une valeur de plage (nom via AutomationProperties.Name).
/// </summary>
public sealed class RuleGauge : Control
{
    private const double TrackHeight = 6;
    private const double TickGap = 3;

    public static readonly StyledProperty<double> ValueProperty =
        AvaloniaProperty.Register<RuleGauge, double>(nameof(Value), coerce: (_, value) => double.IsNaN(value) ? 0 : value);

    public static readonly StyledProperty<double> MaximumProperty =
        AvaloniaProperty.Register<RuleGauge, double>(nameof(Maximum), 1);

    public static readonly StyledProperty<int> GraduationsProperty =
        AvaloniaProperty.Register<RuleGauge, int>(nameof(Graduations), 10, coerce: (_, value) => Math.Clamp(value, 1, 100));

    /// <summary>Part remplie à l'écran. Elle seule est animée : la valeur annoncée reste la valeur réelle.</summary>
    public static readonly StyledProperty<double> FillProperty =
        AvaloniaProperty.Register<RuleGauge, double>(nameof(Fill));

    static RuleGauge()
    {
        AffectsRender<RuleGauge>(FillProperty, GraduationsProperty);
        AffectsMeasure<RuleGauge>(GraduationsProperty);
    }

    public double Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    public double Maximum { get => GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }

    public int Graduations { get => GetValue(GraduationsProperty); set => SetValue(GraduationsProperty, value); }

    public double Fill { get => GetValue(FillProperty); set => SetValue(FillProperty, value); }

    /// <summary>Valeur affichée, bornée à l'intervalle de la règle.</summary>
    public double DisplayedValue => Math.Clamp(Value, 0, EffectiveMaximum);

    private double EffectiveMaximum => Maximum > 0 ? Maximum : 1;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ValueProperty || change.Property == MaximumProperty)
        {
            SetCurrentValue(FillProperty, DisplayedValue / EffectiveMaximum);
        }
    }

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 160 : availableSize.Width, TrackHeight + TickGap + 5);

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var sunken = Brush("SunkenBrush");
        var edge = Brush("BorderSubtleBrush");
        var brand = Brush("AccentBrush");
        var strong = Brush("StrongBorderBrush");
        var width = Bounds.Width;
        if (sunken is null || edge is null || brand is null || strong is null || width <= 2)
        {
            return;
        }

        var fraction = Math.Clamp(Fill, 0, 1);
        var track = new Rect(0.5, 0.5, width - 1, TrackHeight - 1);
        context.DrawRectangle(sunken, new Pen(edge, 1), track, 2, 2);
        if (fraction > 0)
        {
            var fill = new Rect(1, 1, Math.Max(2, (width - 2) * fraction), TrackHeight - 2);
            context.DrawRectangle(brand, null, fill, 1.5, 1.5);
        }

        var count = Graduations;
        var reachedTicks = Math.Round(fraction * count);
        var majorEvery = Math.Max(1, count / 2);
        for (var index = 0; index <= count; index++)
        {
            var x = Math.Round(index * (width - 1) / count) + 0.5;
            var top = TrackHeight + TickGap;
            context.DrawLine(new Pen(index <= reachedTicks ? brand : strong, 1),
                new Point(x, top), new Point(x, top + (index % majorEvery == 0 ? 5 : 3)));
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new RuleGaugePeer(this);

    private IBrush? Brush(string key) =>
        this.TryFindResource(key, ActualThemeVariant, out var value) ? value as IBrush : null;

    private sealed class RuleGaugePeer(RuleGauge owner) : ControlAutomationPeer(owner), IRangeValueProvider
    {
        public bool IsReadOnly => true;

        public double Maximum => owner.EffectiveMaximum;

        public double Minimum => 0;

        public double SmallChange => owner.EffectiveMaximum / owner.Graduations;

        public double LargeChange => SmallChange;

        public double Value => owner.DisplayedValue;

        public void SetValue(double value) => throw new InvalidOperationException("La jauge est en lecture seule.");

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.ProgressBar;
    }
}

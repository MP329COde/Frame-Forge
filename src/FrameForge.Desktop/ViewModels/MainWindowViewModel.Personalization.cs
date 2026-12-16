using CommunityToolkit.Mvvm.ComponentModel;
using FrameForge.Desktop.Design;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.ViewModels;

/// <summary>Choix d'apparence : couleur d'accent, coins, côté de la barre latérale et style des animations.</summary>
public partial class MainWindowViewModel
{
    public static IReadOnlyList<string> CornerStyleChoices { get; } = Array.AsReadOnly(new[] { "Doux", "Nets", "Ronds" });

    public static IReadOnlyList<string> SidebarPositionChoices { get; } = Array.AsReadOnly(new[] { "Gauche", "Droite" });

    public static IReadOnlyList<string> AnimationStyleChoices { get; } = Array.AsReadOnly(new[] { "Expressives", "Sobres" });

    [ObservableProperty]
    private string accentColor = AccentPalette.DefaultName;

    [ObservableProperty]
    private string cornerStyle = "Doux";

    [ObservableProperty]
    private string sidebarPosition = "Gauche";

    [ObservableProperty]
    private string animationStyle = "Expressives";

    public IReadOnlyList<string> AccentColorOptions => AccentPalette.Names;

    public IReadOnlyList<string> CornerStyleOptions => CornerStyleChoices;

    public IReadOnlyList<string> SidebarPositionOptions => SidebarPositionChoices;

    public IReadOnlyList<string> AnimationStyleOptions => AnimationStyleChoices;

    public bool IsSidebarOnRight => SidebarPosition == "Droite";

    /// <summary>La grille réserve la colonne 0 à une barre à gauche et la colonne 3 à une barre à droite.</summary>
    public int SidebarColumn => IsSidebarOnRight ? 3 : 0;

    /// <summary>Animations appuyées, jamais quand elles sont réduites par le réglage ou par le système.</summary>
    public bool IsExpressiveMotion => AnimationStyle == "Expressives" && !EffectiveReduceMotion;

    private void ApplyPersonalization(LocalPreferences preferences)
    {
        // Une valeur inconnue (version plus récente) laisse le choix par défaut.
        AccentColor = Known(AccentPalette.Names, preferences.AccentColor, AccentColor);
        CornerStyle = Known(CornerStyleChoices, preferences.CornerStyle, CornerStyle);
        SidebarPosition = Known(SidebarPositionChoices, preferences.SidebarPosition, SidebarPosition);
        AnimationStyle = Known(AnimationStyleChoices, preferences.AnimationStyle, AnimationStyle);
    }

    private static string Known(IReadOnlyList<string> choices, string value, string fallback) =>
        choices.Contains(value, StringComparer.Ordinal) ? value : fallback;

    partial void OnAccentColorChanged(string value) => SavePersonalization();

    partial void OnCornerStyleChanged(string value) => SavePersonalization();

    partial void OnSidebarPositionChanged(string value)
    {
        OnPropertyChanged(nameof(IsSidebarOnRight));
        OnPropertyChanged(nameof(SidebarColumn));
        SavePersonalization();
    }

    partial void OnAnimationStyleChanged(string value)
    {
        OnPropertyChanged(nameof(IsExpressiveMotion));
        SavePersonalization();
    }

    private void SavePersonalization()
    {
        if (!isApplyingPreferences)
        {
            _ = SavePreferencesAsync();
        }
    }
}

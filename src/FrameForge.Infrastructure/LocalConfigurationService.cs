using FrameForge.Core;

namespace FrameForge.Infrastructure;

public static class LocalConfigurationService
{
    private static readonly string[] AvailableThemes = ["Sombre", "Clair", "Contraste élevé", "Système"];

    public static bool IsSupportedKey(string key) =>
        key is "theme" or "favorite-frameworks";

    public static LocalPreferences SetTheme(LocalPreferences preferences, string theme)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        ArgumentException.ThrowIfNullOrWhiteSpace(theme);
        if (!AvailableThemes.Contains(theme, StringComparer.Ordinal))
        {
            throw new ArgumentException(
                "Thème non pris en charge. Choisissez Sombre, Clair, Contraste élevé ou Système.",
                nameof(theme));
        }

        return new LocalPreferences(theme, preferences.FavoriteFrameworkIds, preferences.RecentProjects,
            preferences.Density, preferences.SidebarCollapsed, preferences.StartPage, preferences.NotificationsEnabled,
            preferences.SystemTrayEnabled, preferences.EditorId, preferences.TerminalId,
            preferences.TextScale, preferences.ReduceMotion, preferences.HiddenLayoutItems,
            preferences.AccentColor, preferences.CornerStyle, preferences.SidebarPosition, preferences.AnimationStyle);
    }

    public static LocalPreferences SetFavoriteFrameworks(
        LocalPreferences preferences,
        string value,
        FrameworkCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(catalog);

        var ids = string.IsNullOrWhiteSpace(value)
            ? []
            : value.Split(',', StringSplitOptions.TrimEntries);
        if (ids.Any(string.IsNullOrWhiteSpace)
            || ids.Distinct(StringComparer.OrdinalIgnoreCase).Count() != ids.Length)
        {
            throw new ArgumentException("La liste des favoris contient une valeur vide ou un doublon.", nameof(value));
        }

        var canonicalIds = new List<string>(ids.Length);
        foreach (var id in ids)
        {
            var framework = catalog.FindById(id);
            if (framework is null)
            {
                throw new ArgumentException($"Framework inconnu : {id}.", nameof(value));
            }

            canonicalIds.Add(framework.Id);
        }

        return new LocalPreferences(
            preferences.Theme,
            Array.AsReadOnly(canonicalIds.ToArray()),
            preferences.RecentProjects,
            preferences.Density, preferences.SidebarCollapsed, preferences.StartPage, preferences.NotificationsEnabled,
            preferences.SystemTrayEnabled, preferences.EditorId, preferences.TerminalId,
            preferences.TextScale, preferences.ReduceMotion, preferences.HiddenLayoutItems,
            preferences.AccentColor, preferences.CornerStyle, preferences.SidebarPosition, preferences.AnimationStyle);
    }
}

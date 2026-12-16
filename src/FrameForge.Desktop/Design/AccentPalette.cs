namespace FrameForge.Desktop.Design;

/// <summary>Teintes d'accent d'une variante claire ou sombre.</summary>
public sealed record AccentShades(string Brand, string Hover, string Active, string OnBrand, string Text, string Wash);

/// <summary>
/// Couleurs d'accent proposées à l'utilisateur. « Braise » reprend les jetons de la marque ; le thème à contraste
/// élevé garde toujours ses couleurs, pour ne pas affaiblir la lisibilité.
/// </summary>
public static class AccentPalette
{
    public const string DefaultName = "Braise";

    private static readonly IReadOnlyDictionary<string, (AccentShades Dark, AccentShades Light)> Palettes =
        new Dictionary<string, (AccentShades, AccentShades)>(StringComparer.Ordinal)
        {
            ["Océan"] = (new("#5AA9FF", "#74B8FF", "#3F97F5", "#141311", "#7BBBFF", "#152535"),
                new("#1661B8", "#12549F", "#0E4685", "#FFFFFF", "#12549F", "#E1ECF8")),
            ["Forêt"] = (new("#4CC38A", "#66CF9C", "#35AD76", "#141311", "#66CF9C", "#14291F"),
                new("#1B7A4B", "#166A40", "#115935", "#FFFFFF", "#166A40", "#E1F2E8")),
            ["Prune"] = (new("#B794F6", "#C6A9FA", "#A57BEF", "#141311", "#C6A9FA", "#272038"),
                new("#6D3FC4", "#5F34AF", "#512B99", "#FFFFFF", "#5F34AF", "#EEE7FA")),
            ["Framboise"] = (new("#FF7AA8", "#FF93B9", "#F25F93", "#141311", "#FF93B9", "#331A24"),
                new("#B82A5E", "#A32252", "#8E1B46", "#FFFFFF", "#A32252", "#FBE5ED"))
        };

    public static IReadOnlyList<string> Names { get; } =
        Array.AsReadOnly(new[] { DefaultName, "Océan", "Forêt", "Prune", "Framboise" });

    /// <summary>Teintes d'une couleur ajoutée ; <c>null</c> pour « Braise », qui vient des jetons.</summary>
    public static (AccentShades Dark, AccentShades Light)? Find(string name) =>
        Palettes.TryGetValue(name, out var palette) ? palette : null;
}

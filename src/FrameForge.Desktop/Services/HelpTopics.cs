namespace FrameForge.Desktop.Services;

/// <summary>Explication courte d'une notion, avec la section de la documentation intégrée qui la détaille.</summary>
public sealed record HelpTopic(string Key, string Title, string Summary, string DocumentPath, string SectionTitle);

/// <summary>
/// Notions clés expliquées par les icônes d'aide. Chaque entrée pointe vers une section réelle de la
/// documentation embarquée ; un test vérifie que ces sections existent.
/// </summary>
public static class HelpTopics
{
    private static readonly HelpTopic[] All =
    [
        new("recipe", "Recette",
            "Description de la façon de créer un projet : outils requis, fichiers, variables, modules. C’est une donnée validée, jamais un script : une recette ne peut pas exécuter de commande arbitraire.",
            "GLOSSAIRE.md", "Recette"),
        new("module", "Module",
            "Un ajout facultatif à une recette (bibliothèque, configuration, fichier). Il n’est appliqué que si vous le choisissez, et le plan montre ce qu’il ajoute.",
            "GLOSSAIRE.md", "Module"),
        new("plan", "Plan de génération",
            "Le compte rendu, calculé avant toute écriture, de ce que FrameForge va faire : commandes, fichiers, paquets, réseau, risques. Rien n’est créé tant que vous ne l’avez pas approuvé.",
            "GLOSSAIRE.md", "Plan de génération"),
        new("network-consent", "Consentement réseau",
            "Par défaut, rien n’est envoyé ni téléchargé. Cette autorisation ne vaut que pour l’opération en cours et ne concerne que ce que le plan indique.",
            "GLOSSAIRE.md", "Consentement réseau"),
        new("local-services", "Services locaux",
            "Logiciels auxiliaires (Mailpit, PostgreSQL, Redis) lancés dans Docker sur votre machine, accessibles uniquement en local. Leurs données disparaissent à l’arrêt.",
            "GLOSSAIRE.md", "Service local"),
        new("diagnostic", "Diagnostic",
            "Contrôle local de votre environnement : outils présents, versions, corrections possibles. Rien n’est téléchargé, et une correction exige votre confirmation.",
            "GLOSSAIRE.md", "Diagnostic"),
        new("preset", "Modèle (préréglage)",
            "Une sélection enregistrée (framework et modules) pour la réutiliser en un clic. Ce n’est pas une recette : il ne contient aucun fichier.",
            "GLOSSAIRE.md", "Modèle (préréglage)"),
        new("setup", "Préparer mon poste",
            "Assistant facultatif qui détecte vos outils et propose de les installer par des méthodes officielles. Chaque installation exige votre confirmation et un accord réseau distinct ; vous pouvez tout refuser.",
            "PREPARER-MON-POSTE.md", "Préparer mon poste"),
        new("instance", "Instance",
            "Serveur FrameForge auto-hébergé, facultatif, qui partage des recettes en lecture seule. Les données reçues ne s’exécutent jamais automatiquement.",
            "GLOSSAIRE.md", "Instance"),
    ];

    public static IReadOnlyList<HelpTopic> Topics => All;

    public static HelpTopic? Find(string? key) =>
        All.FirstOrDefault(topic => string.Equals(topic.Key, key, StringComparison.Ordinal));
}

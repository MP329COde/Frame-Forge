# Consignes de développement FrameForge

## Langues et qualité

- L'interface et la documentation destinée aux utilisateurs sont en français.
- Le code, les identifiants et les noms de fichiers techniques sont en anglais.
- Ciblez .NET 10 ; le SDK est fixé dans `global.json`.
- Le nullable et les avertissements traités comme erreurs sont activés par défaut.
- Centralisez les versions NuGet dans `Directory.Packages.props`.
- N'ajoutez aucune télémétrie, commande simulée ni fonctionnalité factice.

## Architecture

- `FrameForge.Core` contient le domaine et ne dépend ni de l'interface ni du réseau.
- `FrameForge.Infrastructure` contient les adaptateurs de processus et de fichiers.
- La CLI, le bureau, le serveur et le générateur de site réutilisent les règles du Core.
- Les recettes sont des données déclaratives validées ; elles ne peuvent pas exécuter de scripts arbitraires.
- Les processus sont lancés avec un exécutable et des arguments séparés, jamais via une chaîne shell assemblée.
- Toute écriture de fichier valide la destination et évite les écrasements implicites.

## Développement

- Restaurer : `dotnet restore FrameForge.sln`
- Compiler : `dotnet build FrameForge.sln --no-restore`
- Tester : `dotnet test FrameForge.sln --no-build`
- Vérifier le format : `dotnet format FrameForge.sln --verify-no-changes`
- Documenter dans `docs/AVANCEMENT.md` les fonctions réellement disponibles et les limites restantes.
- Ne jamais publier, déployer ou intégrer une branche principale sans autorisation explicite.

# Instructions Copilot — FrameForge

FrameForge est un ensemble local-first pour créer et gérer des projets de développement. Le dépôt vise une CLI, une application Avalonia, un serveur auto-hébergé et un générateur de site statique. Le périmètre réellement implémenté est indiqué dans `docs/AVANCEMENT.md` ; ne présentez pas les produits futurs comme fonctionnels.

## Architecture et règles

- Lire `AGENTS.md` et `docs/AVANCEMENT.md` avant toute reprise.
- .NET 10 / C# ; versions NuGet centralisées dans `Directory.Packages.props`.
- Le domaine appartient à `src/FrameForge.Core` et ne dépend pas des interfaces.
- Les processus et les écritures transactionnelles appartiennent à `src/FrameForge.Infrastructure`.
- Interface utilisateur et documentation en français ; identifiants et code en anglais.
- Aucun service distant obligatoire, aucune télémétrie, aucun secret en clair.
- Recettes déclaratives seulement : pas de scripts arbitraires ni de shell construit à partir d'une entrée utilisateur.
- Maintenir une branche de travail. Ne pas pousser, fusionner, publier ou déployer.

## Commandes

- `dotnet restore FrameForge.sln`
- `dotnet build FrameForge.sln --no-restore`
- `dotnet test FrameForge.sln --no-build`
- `dotnet format FrameForge.sln --verify-no-changes`

Les étapes incomplètes, plateformes testées et prochaines tâches doivent rester explicites dans `docs/AVANCEMENT.md`.

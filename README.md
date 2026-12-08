# FrameForge

FrameForge vise à réunir une CLI, une application de bureau multiplateforme, un serveur auto-hébergé et un catalogue web statique pour créer et gérer des projets de développement.

Le dépôt est en cours de construction. Consultez [l'état d'avancement](docs/AVANCEMENT.md) pour connaître les fonctions présentes et leurs limites ; les produits non encore implémentés ne sont pas annoncés comme disponibles.

## Prérequis

- SDK .NET 10.0.404 (voir `global.json`).

## Construire et tester

```sh
dotnet restore FrameForge.sln
dotnet build FrameForge.sln --no-restore
dotnet test FrameForge.sln --no-build
dotnet format FrameForge.sln --verify-no-changes
```

## Fonctions actuellement disponibles

La CLI permet de consulter le catalogue local et d'analyser une description avec des règles locales déterministes :

```sh
dotnet run --project src/FrameForge.Cli -- catalog list
dotnet run --project src/FrameForge.Cli -- catalog search react --json
dotnet run --project src/FrameForge.Cli -- catalog show asp-net-core
dotnet run --project src/FrameForge.Cli -- describe "Application web sans Docker avec une API en ASP.NET"
dotnet run --project src/FrameForge.Cli -- doctor
dotnet run --project src/FrameForge.Cli -- doctor --json
dotnet run --project src/FrameForge.Cli -- new demo --template asp-net-core --dry-run
dotnet run --project src/FrameForge.Cli -- new desktop-demo --template avalonia --dry-run
dotnet run --project src/FrameForge.Cli -- new web-demo --template react --allow-network --dry-run
```

La génération réelle est disponible depuis la CLI pour ASP.NET Core, Avalonia et React, au niveau `experimental` : elle refuse toute destination existante, affiche son plan et n'effectue pas de restauration des dépendances du projet. React requiert `--allow-network` pour télécharger explicitement le générateur Vite épinglé à la version 9.4.0. Avalonia requiert l'installation préalable du modèle officiel :

```sh
dotnet new install Avalonia.Templates@12.2.1
```

La commande `doctor` vérifie en lecture seule le SDK .NET 10, les modèles Avalonia, Node.js et npm ; elle n'installe ni ne modifie rien. L'application desktop Avalonia propose une interface compilable pour naviguer dans le catalogue local, analyser une description et lancer un premier flux de création de projet. Le plan est affiché avant confirmation et la génération réutilise le moteur transactionnel de la CLI ; React requiert un consentement réseau explicite. L'assistant complet, les autres fonctions bureau, les autres commandes CLI, le serveur et le site restent à construire ; le rendu n'a pas encore été vérifié visuellement.

## Architecture visée

- `FrameForge.Core` : domaine indépendant des interfaces.
- `FrameForge.Infrastructure` : exécution contrôlée des processus et génération transactionnelle.
- `FrameForge.Cli` : interface en ligne de commande.
- `FrameForge.Desktop` : interface Avalonia multiplateforme.
- `catalog/` : fiches locales ASP.NET Core, Avalonia et React avec leurs liens documentaires.
- Le serveur auto-hébergé et le générateur du site restent à ajouter.

Voir [AGENTS.md](AGENTS.md), les [consignes Copilot](.github/copilot-instructions.md) et les [décisions d'architecture](docs/adr/).
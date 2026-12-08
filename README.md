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
dotnet run --project src/FrameForge.Cli -- catalog show aspnet-core
dotnet run --project src/FrameForge.Cli -- describe "Application web sans Docker avec une API en ASP.NET"
```

Les trois fiches initiales sont de niveau `reference` : elles sont informatives et ne génèrent pas de projets. Les autres commandes CLI et les produits desktop, serveur et site restent à construire.

## Architecture visée

- `FrameForge.Core` : domaine indépendant des interfaces.
- `FrameForge.Cli` : interface en ligne de commande.
- `catalog/` : fiches locales ASP.NET Core, Avalonia et React avec leurs liens documentaires.
- Les projets de bureau, serveur et génération du site seront ajoutés lorsqu'ils auront des fonctions opérationnelles.

Voir [AGENTS.md](AGENTS.md), les [consignes Copilot](.github/copilot-instructions.md) et les [décisions d'architecture](docs/adr/).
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
```

## Architecture visée

- `FrameForge.Core` : domaine indépendant des interfaces.
- `FrameForge.Cli` : interface en ligne de commande.
- Les projets de bureau, serveur et génération du site seront ajoutés lorsqu'ils auront des fonctions opérationnelles.

Voir [AGENTS.md](AGENTS.md), les [consignes Copilot](.github/copilot-instructions.md) et les [décisions d'architecture](docs/adr/).
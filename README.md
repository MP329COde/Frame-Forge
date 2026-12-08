# FrameForge

FrameForge est un projet open source en cours de création : son objectif est de
fournir des outils locaux pour créer et gérer des projets, avec un catalogue et
des recettes partageables. **Aucun produit utilisable n'est encore livré.**

## État actuel

Le dépôt contient le socle de développement .NET 10 et un modèle Core validé
pour les métadonnées de frameworks. La CLI, l'application de bureau, le serveur,
le site, le catalogue chargeable et les recettes ne sont pas encore
implémentés. Les références de
prototype et de design mentionnées dans le cahier des charges sont absentes du
dépôt.

Voir [l'avancement détaillé](docs/AVANCEMENT.md) avant de considérer une
fonctionnalité comme disponible.

## Prérequis

- .NET SDK 10.0.404 (version verrouillée par `global.json`)

## Développement

Depuis la racine du dépôt :

```bash
dotnet restore FrameForge.sln
dotnet build FrameForge.sln --configuration Release --no-restore
dotnet test FrameForge.sln --configuration Release --no-build
dotnet format FrameForge.sln --verify-no-changes
```

Le dépôt utilise des versions NuGet centralisées dans `Directory.Packages.props`,
les références nullables et les avertissements traités comme erreurs.

## Architecture prévue

La structure cible et les responsabilités prévues sont décrites dans
[`docs/architecture.md`](docs/architecture.md). Les décisions initiales sont
consignées dans [`docs/adr/`](docs/adr/). Les modules de produits ne sont pas
encore présents.

## Contribution et sécurité

Consultez [CONTRIBUTING.md](CONTRIBUTING.md) pour les commandes et les règles de
contribution, et [SECURITY.md](SECURITY.md) pour signaler un problème de
sécurité. Le projet est distribué sous licence MIT ; voir [LICENSE](LICENSE).

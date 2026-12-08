# Avancement FrameForge

Mis à jour le 8 décembre 2026.

## Étape 0 — socle

**Statut :** validé pour le socle initial, pas pour l'ensemble du produit.

### Réalisé dans cette étape

- Dépôt initialisé avec SDK .NET 10.0.404 verrouillé, solution, bibliothèque
  Core, réglages communs, gestion centralisée des versions NuGet et tests xUnit.
- Le domaine Core contient l'énumération du niveau de support ; sa valeur par
  défaut est `Reference` afin qu'une fiche ne soit pas promue par défaut.
- Licence MIT, instructions de contribution et de sécurité, documentation
  d'architecture, ADR et consignes pour les agents.
- CI de build, tests et format configurée sur Ubuntu, Windows et macOS, avec
  actions épinglées par SHA.
- Aucun dossier `reference/` ni référence de prototype/design n'existe dans le
  clone initial.

### Non réalisé

- CLI, application bureau Avalonia, serveur, générateur de site, catalogue,
  schémas de recettes et exécution de projets.
- CLI, application bureau Avalonia, serveur, générateur de site, catalogue,
  schémas de recettes, planificateur et exécution de projets.
- Workflows distincts de sécurité/dépendances, génération du site et
  préparation des releases.
- La CI ne valide pas encore de fonctionnalités métier ni de recettes.

### Vérifications et environnement

- Environnement disponible : Ubuntu 24.04, `linux-x64`, SDK .NET 10.0.404.
- `dotnet restore FrameForge.sln` : réussi.
- `dotnet build FrameForge.sln --configuration Release --no-restore` : réussi,
  zéro avertissement et zéro erreur.
- `dotnet test FrameForge.sln --configuration Release --no-build` : réussi,
  2 tests passés.
- `dotnet format FrameForge.sln --verify-no-changes` : réussi.
- Windows et macOS ne sont pas exécutés localement ; ils seront couverts par la
  matrice CI configurée, sans revendiquer leur réussite avant exécution.

### Décisions

- Garder cette première étape sans dépendances de production et limiter la
  solution aux premiers projets nécessaires à un socle testable.
- Centraliser les seules dépendances de test dans `Directory.Packages.props`.
- Conserver les fonctionnalités absentes hors de l'interface et des commandes.

### Prochaine tâche

## Étape 1 — Core, formats et planification

**Statut :** en cours.

### Réalisé

- Enumération du niveau de support avec `Reference` comme valeur par défaut.
- Création validée d'une fiche framework : champs requis, identifiant ASCII
  kebab-case, URL de documentation HTTPS et listes non vides copiées à la
  création.
- Représentation de commande en exécutable simple et arguments séparés ; aucun
  lancement de processus n'est implémenté.
- Tests couvrant niveau par défaut, copie des collections, identifiants
  invalides, URL non HTTPS, rejet de chemins d'exécutable et conservation des
  arguments séparés.

### Vérifications exécutées pour cette tranche

- `dotnet test tests/FrameForge.Core.Tests/FrameForge.Core.Tests.csproj --configuration Release` : 12 tests passés.
- `dotnet build FrameForge.sln --configuration Release --no-restore` : réussi,
  zéro avertissement et zéro erreur.
- `dotnet format FrameForge.sln --verify-no-changes` : réussi.
- Vérification locale sur Ubuntu 24.04, `linux-x64` ; pas de résultat Windows ou
  macOS pour cette tranche.

### Manquant

- Contrats JSON versionnés et schémas validés, modules et résolution transitive,
  détection des conflits, recettes et planificateur d'exécution.
- Tests de sécurité pour traversées de chemin, liens symboliques, exécution et
  recettes hostiles.

### Prochaine tâche

Définir et valider le schéma versionné des recettes, puis implémenter la
résolution des modules et le calcul du plan avant toute génération de fichiers.

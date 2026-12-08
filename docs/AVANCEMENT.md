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

Commencer l'étape 1 : définir les contrats versionnés du catalogue et des
recettes, leur validation stricte, la résolution des dépendances de modules et
les tests ciblés sur les données invalides et chemins hostiles.

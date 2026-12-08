# Avancement de FrameForge

Mis à jour le 8 décembre 2026.

## État

- Étape 0 — Initialisation : terminée localement.
- Étape 1 — Core : en cours (validation des noms de projet uniquement).
- Étapes 2 à 9 : non commencées.
- Produits réellement opérationnels : `frameforge --help`, `frameforge --version` et la validation partagée des noms de projets.

## Environnement et décisions

- SDK .NET 10.0.404 installé et disponible ; .NET 11 est également présent sur la machine, mais `global.json` sélectionne .NET 10.
- Le dépôt local utilise le format d'objets Git SHA-256 ; les requêtes SourceLink sont désactivées en développement local car le SDK .NET 10 les rejette. La CI conserve leur comportement par défaut.
- Les maquettes desktop fournies dans `FrameForge desktop-project/` et les trois logos sont des références visuelles, pas du code de production.
- Le dossier `reference/` et le catalogue JSON initial mentionnés dans le cahier des charges ne sont pas présents à la racine.
- Le dépôt doit rester local-first ; aucune télémétrie ou dépendance à un serveur distant n'est prévue.

## Vérifications

- `dotnet --list-sdks` : .NET 10.0.404 et 11.0.100 détectés sur macOS arm64.
- `dotnet restore FrameForge.sln` : réussi.
- `dotnet build FrameForge.sln --no-restore` : réussi, 0 avertissements, 0 erreurs.
- `dotnet test FrameForge.sln --no-build --no-restore` : réussi, 12 tests.
- `dotnet format FrameForge.sln --verify-no-changes` : réussi.
- `dotnet run --project src/FrameForge.Cli -- --version` et `--help` : exécutés.
- Plateforme testée : environnement de développement macOS arm64 uniquement ; CI multiplateforme non exécutée.

## Travail restant

- Ajouter les modèles métier, le catalogue local et la planification sécurisée.
- Implémenter les commandes `catalog`, `describe` et `doctor`.
- Ajouter la génération de projet sécurisée avec recettes réelles et tests.
- Construire ensuite l'application desktop, le serveur et le site dans des étapes dédiées.

## Prochaine tâche

Poursuivre l'étape 1 en ajoutant les modèles de catalogue et le planificateur ; ne commencer l'exécution des recettes qu'après avoir testé les contrôles de chemins.

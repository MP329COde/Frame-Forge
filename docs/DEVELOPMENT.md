# Guide de développement

## Premier lancement en 10 minutes

1. **Prérequis** (2 min) : le SDK .NET indiqué dans `global.json` (`dotnet --version` doit répondre). Git. Un environnement graphique pour lancer le bureau. Node.js n’est nécessaire que pour les tests du site et les recettes React.
2. **Restaurer et compiler** (3 min) : `dotnet restore FrameForge.sln` puis `dotnet build FrameForge.sln --no-restore`. Le build doit finir à 0 avertissement : ils sont traités comme des erreurs.
3. **Lancer le bureau** (1 min) : `dotnet run --no-build --project src/FrameForge.Desktop`. Ouvrez l’écran Documentation pour parcourir le produit.
4. **Essayer la CLI** (1 min) : `dotnet run --no-build --project src/FrameForge.Cli -- catalog list`, puis `new demo --template asp-net-core --dry-run` pour voir un plan sans rien écrire.
5. **Lancer les tests** (3 min) : `dotnet test FrameForge.sln --no-build`, puis `dotnet format FrameForge.sln --verify-no-changes`.

Où regarder ensuite : [l’architecture](ARCHITECTURE.md) pour les projets et le flux de génération, [l’avancement](AVANCEMENT.md) pour savoir ce qui est réellement livré, [AGENTS.md](../AGENTS.md) pour les règles de contribution.

## Documentation intégrée et aide contextuelle

Tout fichier `docs/**/*.md` est embarqué dans le bureau (voir `FrameForge.Desktop.csproj`) et apparaît dans l’écran Documentation : il n’y a rien à dupliquer. Les guides du parcours de lecture sont listés dans `DocumentationScreenViewModel.GuidePaths`. Chaque `## Titre` devient une section ; une ancre de lien est le titre en minuscules, espaces en tirets (`GLOSSAIRE.md#plan-de-génération`).

Pour ajouter une icône d’aide **?** à un écran : ajoutez la notion à `Services/HelpTopics.cs` (clé, titre, résumé court, document et titre de section existants) puis placez `<controls:HelpHint Topic="clé"/>` dans la vue. Un test vérifie que la section ciblée existe. Les captures de contrôle de lisibilité sont décrites dans [LISIBILITE.md](LISIBILITE.md).

## Préparer l’environnement

Installez le SDK .NET indiqué dans `global.json`. Les versions NuGet sont centralisées dans `Directory.Packages.props` ; les projets ne doivent pas déclarer de version de paquet individuellement. Les avertissements de compilation sont traités comme des erreurs.

```sh
dotnet restore FrameForge.sln
dotnet build FrameForge.sln --no-restore
dotnet test FrameForge.sln --no-build
dotnet format FrameForge.sln --verify-no-changes
```

Pour enchaîner toutes les vérifications de la CI en une commande (restauration, compilation, tests .NET, format, génération du site, tests JavaScript et liens du catalogue) : `scripts/verify.sh`. La vérification des liens interroge les sites de documentation et nécessite donc un accès réseau.

Les tests Avalonia.Headless écrivent leurs captures PNG dans `ui-captures/` à côté des binaires de test, ou dans le dossier donné par la variable `FRAMEFORGE_UI_CAPTURE_DIRECTORY`. La CI exécute cette étape sous Ubuntu, macOS et Windows et conserve sept jours les captures de chaque système (artefacts `ui-captures-*`) pour la revue visuelle (DSGN-11). Pour les produire en local : `FRAMEFORGE_UI_CAPTURE_DIRECTORY=/chemin/captures dotnet test tests/FrameForge.Desktop.Tests --no-build --filter FullyQualifiedName~UiSmokeTests` ; chaque taille et thème crée un sous-dossier avec une image par écran. Ce rendu Skia Headless ne remplace pas une vérification native.

Le bureau nécessite un environnement graphique. Lancer les tests de ViewModels ne vérifie pas le rendu Avalonia, le fonctionnement des sélecteurs natifs ou les autres systèmes d’exploitation.

## Lancer les produits locaux

Depuis la racine du dépôt :

```sh
dotnet run --project src/FrameForge.Desktop
dotnet run --project src/FrameForge.Cli -- --help
dotnet run --project src/FrameForge.Server -- --urls http://127.0.0.1:5000
dotnet run --project src/FrameForge.Site -- --output ./frameforge-site
```

La génération de site refuse une destination existante. Utilisez un nouveau dossier pour chaque vérification ; aucune commande de publication ou de déploiement n’est nécessaire.

Le serveur ne permet pas l’exécution de recettes. HTTP est réservé à la boucle locale ; hors de celle-ci, configurez HTTPS et les proxys de confiance explicitement. Les fonctions futures ne doivent pas être annoncées comme disponibles : consultez [l’avancement](AVANCEMENT.md).

## Vérifier le site

Les tests JavaScript consomment les fichiers réellement générés :

```sh
node tests/FrameForge.Site.Tests/catalogue.test.js frameforge-site/assets/site.js
node tests/FrameForge.Site.Tests/composer.test.js frameforge-site
```

Pour le test navigateur local :

```sh
cd tests/FrameForge.Site.Tests
npm ci
npx playwright install chromium
npm run test:browser
```

L’installation des paquets et du navigateur nécessite un accès réseau. Le test démarre un serveur sur une adresse de boucle locale et un port libre, génère son propre site temporaire, puis ferme Chromium et le serveur. Il ne valide ni Safari ni Firefox.

## Dossier de données et FRAMEFORGE_DATA_DIR

Historique, préférences, modèles, recettes, activité, choix d'installation, journal d'installation et réglages IA sont stockés dans un seul dossier. Par défaut, c'est le dossier de données du système (`~/Library/Application Support/FrameForge` sur macOS). La variable d'environnement `FRAMEFORGE_DATA_DIR`, si elle est définie avec un chemin absolu, le remplace entièrement. Sur macOS, `HOME` n'a pas d'effet sur ce dossier : utilisez cette variable pour isoler une exécution. Tous les projets de test la redirigent vers un dossier temporaire.

## Modifier le code

Lisez `AGENTS.md`, [le plan](PLAN.md) et [l’avancement](AVANCEMENT.md) avant de reprendre une tâche. Travaillez sur une branche dédiée, sans publier ni intégrer la branche principale.

Les règles de domaine et de validation appartiennent à `FrameForge.Core`. Les processus, accès aux fichiers et transactions appartiennent à `FrameForge.Infrastructure`. CLI, bureau, serveur et site réutilisent ces règles ; une interface ne doit pas introduire son propre moteur de génération.

L’interface et la documentation sont en français avec les accents ; les identifiants et noms de fichiers techniques sont en anglais. Le bureau et le site utilisent `design/tokens.json` et les logos SVG existants sous `design/`.

Une recette reste une donnée déclarative. Aucun script arbitraire, aucune chaîne shell assemblée depuis une entrée, aucun secret en clair et aucune télémétrie ne sont admis. Toute destination de fichier doit être contrôlée et les écritures doivent refuser les écrasements implicites.

## Valider un changement

Ajoutez quelques tests ciblés sur le comportement modifié, puis utilisez le projet concerné :

```sh
dotnet test tests/FrameForge.Core.Tests --filter FullyQualifiedName~RecipeLoaderTests
```

Avant de cocher une tâche du plan, exécutez les commandes de compilation, de test et de format de la solution. Conservez les limites réelles : un test simulant des chemins Windows n’est pas une exécution Windows, et un test HTML n’est pas une revue visuelle.

Mettez à jour le plan et l’avancement avec le périmètre réellement livré, les tests exécutés et les vérifications restantes. Faites des commits locaux cohérents en français ; aucun push, déploiement ou publication n’est requis.

# Avancement de FrameForge

Mis à jour le 9 décembre 2026.

## État

- Étape 0 — Initialisation : terminée localement.
- Étape 1 — Core : en cours (catalogue, validation, analyse, planification, moteur transactionnel et résolution déterministe des dépendances présents ; le planificateur résout les modules et explique les dépendances ajoutées ; les plans inventorient commandes, fichiers créés/modifiés, paquets, outils et leur état, variables, accès réseau et risques ; le moteur refuse les conflits, prérequis absents ou incompatibles, étapes non prises en charge et sorties de générateur non déclarées).
- Étape 2 — CLI et recettes : génération ASP.NET Core, Avalonia et React opérationnelle localement ; `doctor` diagnostique les prérequis sans modification ; le plan CLI affiche les opérations déclarées et détecte les versions des outils sans shell ; les autres commandes CLI restent manquantes.
- Étape 3 — Application desktop : shell reconstruit autour de la maquette, navigation précédente/suivante, barre latérale adaptative qui conserve le choix manuel après bascule, thèmes, palette de commandes clavier, logos SVG clair/sombre réels dans l'en-tête et première vue Projets ; l'aperçu du plan vérifie les outils de façon asynchrone et annulable ; icône d'application et rendu visuel multiplateforme à vérifier.
- Étape 4 — Interface et création : accueil, recommandations locales actionnables, catalogue filtrable avec tri, vues grille/liste et pagination, comparaison jusqu'à trois frameworks, favoris persistés localement, fiches et génération via le planificateur et le moteur partagés avec la CLI. La génération diffuse son journal stdout/stderr en direct, affiche une progression indéterminée et peut être annulée avec nettoyage transactionnel ; intégration des modules et assistant complet restent à construire.
- Étapes 5, 6 et 9 : non commencées.
- Étape 7 — Serveur : première API de lecture du catalogue avec santé, fiches, OpenAPI, limitation de débit et HTTPS hors boucle locale ; authentification, persistance, publication et déploiement absents.
- Étape 8 — Site statique : première version générable avec accueil, catalogue filtrable et triable, fiches, compositeur local, documentation, téléchargements et confidentialité ; tests HTML, génération et tests JavaScript de tri ajoutés ; validation navigateur non effectuée.
- Produits réellement opérationnels : CLI `catalog list|search|show`, `catalog modules list|show`, `describe`, `new` pour ASP.NET Core/Avalonia/React, `doctor`, `--help`, `--version` ; validation des noms ; analyse déterministe et génération transactionnelle. Sur Windows, `npm` est résolu en `node.exe` avec `npm-cli.js` et des arguments séparés, sans shell ; l'exécution Windows réelle n'a pas encore été vérifiée. Core résout les dépendances transitives de modules de façon déterministe, explique dans le plan les ajouts automatiques et signale modules inconnus, incompatibilités, conflits et cycles. La génération refuse explicitement les plans contenant des modules ou des erreurs de résolution tant que leurs opérations déclaratives ne sont pas exécutées. Le format de recettes v1 possède un schéma JSON strict pour les outils avec plages de versions bornées, variables, gabarits et étapes typées conservées dans l'ordre, ainsi qu'un chargeur à taille maximale qui valide les outils, les références de gabarits, les plages et les chemins ; le moteur exécute la copie de gabarit avec substitution des variables fournies non secrètes et les mises à jour de propriétés JSON, XML, YAML et TOML déclarées, et bloque les autres étapes non prises en charge. Les trois recettes expérimentales embarquées sont consommées par le planificateur pour produire les commandes et fichiers attendus. Le catalogue de modules possède aussi un schéma versionné, un chargement strict qui vérifie frameworks et références, ainsi qu’un premier module déclaratif ; la CLI permet de l’inspecter, mais il n’est pas encore relié à la sélection dans l’application. Les logos SVG clair/sombre fournis sont intégrés comme ressources Avalonia et choisis selon le thème ; l'icône d'application et le rendu visuel ne sont pas encore vérifiés. Le desktop fournit l'accueil, la navigation précédente/suivante, la palette Cmd/Ctrl+K, la recherche, la description et ses recommandations reliées au flux de création, le catalogue filtrable avec tri A–Z/Z–A, vues grille/liste et pagination par 12, la comparaison jusqu'à trois frameworks, les favoris conservés dans les préférences JSON locales, les fiches, les thèmes sombre/clair/contraste élevé/système et la génération avec plan préalable vérifiable. La barre latérale conserve son état après un choix manuel, même si la fenêtre est redimensionnée. Pendant la génération, les lignes stdout/stderr du processus alimentent un journal en direct et une progression indéterminée ; l'annulation transmet le jeton au moteur, qui arrête l'arbre de processus et nettoie le dossier temporaire. L'historique local SQLite conserve dix générations récentes ; les anciennes entrées `recentProjects` sont migrées une seule fois depuis le JSON, tandis que thèmes et favoris restent en JSON. La vue Projets permet recherche/filtre, sélection, réutilisation de configuration et retrait de l'historique sans supprimer les fichiers du disque. Les erreurs de lecture, migration et écriture sont affichées, sans écraser un historique corrompu. `FrameForge.Site` génère un site entièrement statique depuis le catalogue local et offre le tri A–Z/Z–A ; son compositeur accepte maintenant la même longueur de nom maximale que le Core (64 caractères). `FrameForge.Server` expose uniquement les routes de lecture documentées et ne traite les en-têtes transférés que depuis les IP de proxys explicitement configurés.
- Les trois recettes sont `experimental` : générées et compilées sur macOS arm64, mais pas encore validées en CI Windows/macOS/Linux.
- PLAN-02 est livré : les plans exposent commandes et arguments, fichiers prévus/modifiés, paquets, outils et versions détectées/incompatibles/absents, variables (valeurs non secrètes seulement), accès réseau et risques. Les vérifications d'outils sont limitées dans le temps ; la prévisualisation Desktop les exécute sans bloquer le thread UI et peut être annulée. Les étapes de recette et modules déclarés restent inventoriés mais ne sont pas exécutés.
- PLAN-03 est livré : les plans non vérifiés, ceux contenant un conflit/module incompatible, une étape non prise en charge ou un outil absent/incompatible ne peuvent pas être générés ; CLI, Desktop et moteur indiquent le motif. Le moteur vérifie lui-même les outils si l'appelant n'a pas fourni un résultat de pré-vérification.
- PLAN-04 est livré : les fichiers de sortie ASP.NET Core, Avalonia et React sont déclarés d'après des générations réelles ; la génération échoue et nettoie sa zone temporaire si un générateur crée un fichier non inventorié. Vérifié sur macOS avec .NET SDK 10.0.404 et create-vite 9.4.0 ; les sorties des autres SDK et plateformes restent à vérifier.
- EXEC-01 est livré : la recette ASP.NET Core copie un gabarit Markdown embarqué après substitution de `projectName`. Les chemins sont confinés au staging, les liens symboliques sont refusés, les fichiers existants ne sont jamais écrasés et l'inventaire final est comparé au plan.
- EXEC-02 est livré : la recette ASP.NET Core modifie une propriété JSON déclarée sur un fichier existant, après substitution des variables non secrètes. La racine JSON est validée, les liens symboliques sont refusés et une génération CLI réelle a confirmé la valeur écrite.
- EXEC-03 est livré : la recette ajoute ou met à jour un élément enfant XML déclaré, après substitution des variables non secrètes. Les noms sont validés, DTD et résolution externe sont désactivés, les liens symboliques sont refusés et une génération CLI réelle a confirmé le document obtenu.
- EXEC-04 est livré : la recette ajoute ou met à jour une clé YAML scalaire à la racine d'un document YAML unique, au moyen de YamlDotNet 18.1.1 référencé centralement. Une génération CLI réelle a confirmé la valeur écrite.
- EXEC-05 est livré : la recette ajoute ou met à jour une clé TOML racine à l'aide de Tomlyn 2.11.1 référencé centralement. Une génération CLI réelle a confirmé la valeur écrite et `tomllib` a validé le fichier.
- EXEC-06 est livré : les étapes NuGet ajoutent une référence avec `dotnet add package --no-restore`; les étapes npm mettent à jour le manifeste et le lock avec scripts, audit et collecte de financement désactivés. Le plan annonce les commandes, les fichiers et le réseau npm; commandes générées testées par xUnit et ajout NuGet vérifié sans restauration. L'exécution npm réelle n'a pas été vérifiée, car elle nécessite un accès réseau explicitement autorisé.
- EXEC-07 est livré : l'étape lance `git init` sans shell dans le dossier temporaire, après la génération des fichiers. Le plan montre la commande; le dépôt `.git` est vérifié sans créer de commit.
- EXEC-08 est livré : `frameforge.json` reçoit la version réelle de la recette, les IDs des modules planifiés et uniquement les valeurs non secrètes fournies.
- SEC-01 est livré : `ProcessCommandResolver` limite les lancements à `dotnet`, `npm`, `git` et `node`, avec vecteurs d'arguments autorisés, tailles bornées et rejet des caractères de contrôle. Doctor et aperçu React ont été exercés sans lancement du générateur.
- SEC-02 est livré : `GenerationPathGuard` garantit le confinement lexical des chemins attendus et refuse les liens symboliques/points de réanalyse dans l'arbre temporaire après les processus externes et avant les étapes suivantes. Le manifeste existant n'est jamais écrasé.

## Environnement et décisions

- SDK .NET 10.0.404 installé et disponible ; .NET 11 est également présent sur la machine, mais `global.json` sélectionne .NET 10.
- Avalonia.Templates 12.2.1 installé comme modèle utilisateur ; Node.js 24.21.0 et npm 11.19.0 sont disponibles. Le générateur React est `create-vite@9.4.0` (Node requis : `^20.19.0 || >=22.12.0`).
- Versions stables .NET et NuGet vérifiées via l'API officielle NuGet : System.CommandLine 3.0.0, Spectre.Console 0.57.2, xUnit 2.9.3, Microsoft.NET.Test.Sdk 18.12.0, xUnit runner 4.0.2.
- Le dépôt local utilise le format d'objets Git SHA-256 ; les requêtes SourceLink sont désactivées en développement local car le SDK .NET 10 les rejette. La CI conserve leur comportement par défaut.
- La maquette `FrameForge desktop-project/` reste locale, non suivie et non vérifiée côté licences ; `design/tokens.json` reprend ses tokens. L'ADR 0002 fixe les écarts produit prioritaires (JSON plutôt que YAML, aucune télémétrie ni instance Cloud, services spécifiés et aucune donnée fictive).
- Le dossier `reference/` et le catalogue JSON initial mentionnés dans le cahier des charges ne sont pas présents à la racine.
- Le dépôt doit rester local-first ; aucune télémétrie ou dépendance à un serveur distant n'est prévue.

## Vérifications

- `dotnet --list-sdks` : .NET 10.0.404 et 11.0.100 détectés sur macOS arm64.
- `dotnet restore FrameForge.sln` : réussi.
- `dotnet test FrameForge.sln --no-build --no-restore --verbosity minimal` : réussi, 195 tests (91 Core, 24 infrastructure, 67 desktop, 5 site, 8 serveur).
- `python3 -m json.tool catalog/schema/recipe.schema.json` et les trois fichiers `catalog/recipes/*.json` : syntaxe JSON valide ; les recettes chargées passent les validations du schéma strict.
- `python3 -m json.tool catalog/schema/module.schema.json` : schéma de module JSON syntaxiquement valide.
- `dotnet format FrameForge.sln --verify-no-changes --no-restore --verbosity minimal` : réussi.
- `dotnet build FrameForge.sln --no-restore` : réussi, 0 avertissement, 0 erreur.
- Tests desktop : les trois SVG sont valides et la vue d'en-tête référence la ressource de logo choisie par thème.
- L'application Avalonia et le flux de génération compilent avec zéro avertissement ; le shell mis à jour a été lancé et son processus vérifié, mais la comparaison visuelle pixel par pixel reste à faire.
- `dotnet run --project src/FrameForge.Cli -- --version` et `--help` : exécutés.
- `dotnet run --no-build --project src/FrameForge.Cli -- new demo --template asp-net-core --dry-run` et la variante React : outils et versions détectés, variables, fichiers et accès réseau affichés ; aucun fichier créé.
- Génération réelle des trois recettes depuis la CLI et comparaison des fichiers produits à l'inventaire déclaré : ASP.NET Core, Avalonia et React réussis sur macOS ; aucune dépendance du projet n'a été restaurée.
- `dotnet run --project src/FrameForge.Cli -- doctor` et `doctor --json` : exécutés ; SDK .NET 10, modèle Avalonia, Node.js et npm détectés localement, sans modification de l'environnement.
- `dotnet run --project src/FrameForge.Site -- --output /tmp/...` : généré ; pages attendues présentes, JavaScript validé par `node --check`, liens de fiches contrôlés et dossier temporaire nettoyé.
- `node tests/FrameForge.Site.Tests/catalogue.test.js /tmp/frameforge-site-sort-validation/assets/site.js` : 3 tests JavaScript de tri, stabilité, filtres et état vide réussis ; le dossier généré a été nettoyé.
- Tests serveur : démarrage Kestrel local, routes santé/catalogue/framework/OpenAPI, refus des méthodes d'écriture et politique HTTPS pour adresses boucle locale/distantes.
- Tests ciblés : résolution simulée de `npm` via `node.exe`/`npm-cli.js`, persistance du choix manuel de barre latérale, limite de 64 caractères du compositeur, et prise en compte des en-têtes HTTPS / IP cliente uniquement avec un proxy de confiance configuré.
- Catalogue : listes, recherche JSON, fiche, résultat vide et ID inconnu exercés.
- Analyse : description de projet française et négation Docker exercées en texte et JSON.
- `frameforge new demo --template asp-net-core --dry-run` : aucun fichier créé.
- Génération via FrameForge des projets ASP.NET Core, Avalonia et React : réussie ; restauration et compilation .NET, `npm install` et `npm run build` ont tous réussi.
- Le projet React a nécessité l'autorisation `--allow-network` pour télécharger le générateur épinglé ; l'installation de ses dépendances a été lancée séparément.
- Les tests d'intégration génèrent un vrai projet Web API sans restauration, vérifient `frameforge.json`, refusent une cible existante, testent l'annulation et bloquent les téléchargements sans consentement.
- Plateforme testée : environnement de développement macOS arm64 uniquement ; CI multiplateforme non exécutée.

## Travail restant

- Étendre `doctor` aux outils et prérequis des autres recettes ; implémenter les autres commandes CLI.
- Terminer l'assistant desktop en quatre étapes (sélection et résolution intégrée des modules, configuration), enrichir la vue Projets en véritable bibliothèque (dossiers existants, scripts, variables masquées et Git) et vérifier le rendu visuellement et sur les plateformes cibles.
- Ajouter des filtres supplémentaires au site et valider le rendu dans un navigateur.
- Ajouter au serveur clés d'accès hachées, rôles, stockage SQLite, API de publication/synchronisation sécurisée, Docker Compose et procédures de sauvegarde/restauration ; le reverse proxy et les IP de confiance configurables ne sont pas encore déployés ou validés en production.

## Prochaine tâche

Consulter le [plan détaillé](PLAN.md) : reprendre par SEC-03 ; BUG-01 attend une exécution réelle sur Windows.

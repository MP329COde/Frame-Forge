# FrameForge

FrameForge vise à réunir une CLI, une application de bureau multiplateforme, un serveur auto-hébergé et un catalogue web statique pour créer et gérer des projets de développement.

Le dépôt est en cours de construction. Consultez [l'état d'avancement](docs/AVANCEMENT.md) pour connaître les fonctions présentes et leurs limites, ainsi que le [plan détaillé](docs/PLAN.md) pour les travaux restants ; les produits non encore implémentés ne sont pas annoncés comme disponibles.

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
dotnet run --project src/FrameForge.Cli -- catalog modules list
dotnet run --project src/FrameForge.Cli -- catalog modules show console-logging
dotnet run --project src/FrameForge.Cli -- describe "Application web sans Docker avec une API en ASP.NET"
dotnet run --project src/FrameForge.Cli -- doctor
dotnet run --project src/FrameForge.Cli -- doctor --json
dotnet run --project src/FrameForge.Cli -- new demo --template asp-net-core --dry-run
dotnet run --project src/FrameForge.Cli -- new desktop-demo --template avalonia --dry-run
dotnet run --project src/FrameForge.Cli -- new web-demo --template react --allow-network --dry-run
dotnet run --project src/FrameForge.Site -- --output ./frameforge-site
dotnet run --project src/FrameForge.Server -- --urls http://127.0.0.1:5000
```

Les opérations prises en charge des modules (paquets, configuration et fichiers statiques) sont appliquées pendant la génération ; les opérations non prises en charge sont refusées avant exécution.

Dans la bibliothèque desktop, l'onglet « Scripts » propose uniquement les commandes prédéfinies `build`, `test` et `run` pour les projets .NET avec un fichier `.csproj` unique, sans restauration automatique. La sortie réelle s'affiche en direct et l'arrêt annule le processus et ses enfants. Vite et les autres types de projets ne sont pas pris en charge dans cet onglet : aucun script défini par le projet n'est proposé. Ces commandes peuvent néanmoins exécuter le code et les tâches de build du projet ; ne les utilisez que pour des projets fiables.

Dans la bibliothèque desktop, choisissez un projet puis un éditeur détecté pour le lancer. Visual Studio Code et VSCodium sont recherchés uniquement dans leurs emplacements d'installation habituels : `/Applications` ou `~/Applications` sur macOS, `LocalAppData/Programs` ou `Program Files` sur Windows, et `/usr/share/code`, `/usr/share/codium` ou `/opt/vscodium` sur Linux. Actualisez la liste après installation ; les autres emplacements ne sont pas détectés. Le lancement ne confirme pas que l'éditeur a effectivement ouvert le dossier. Les éditeurs et leurs extensions peuvent exécuter du code du projet : n'ouvrez que des projets fiables.

L'écran desktop « Dépendances » analyse le dossier d'un projet de l'historique avec les analyseurs locaux NuGet, npm, Python et Cargo. « Tous » présente les déclarations, leurs sources et les éventuelles résolutions locales ; les erreurs et formats non pris en charge sont signalés. Les filtres « En retard » et « Alertes » restent indisponibles : aucune source fiable ni politique de mise à jour n'est configurée. L'analyse ne lance aucun programme, ne modifie aucun fichier et n'accède pas au réseau ; un verrou local peut être périmé.

L'écran « Diagnostic » vérifie localement l'environnement et, si choisi, un projet de l'historique. Il présente les constats et les corrections déclarées, avec leur exécutable et leurs arguments copiables séparément. Une correction unitaire ou « Tout corriger » exige une confirmation explicite ; les commandes et leur éventuel accès réseau sont affichés avant action, puis revérifiés par le moteur. L'installation d'un outil absent tel que le SDK .NET reste manuelle. La fraîcheur et les alertes de sécurité des dépendances restent non vérifiées.

L'onglet « Environnement » lit uniquement le fichier `.env` local du projet sélectionné : seuls les noms sont affichés, toutes les valeurs restent masquées et aucune n'est appliquée à l'environnement. Les lignes vides, commentaires, affectations `NOM=valeur` et préfixes `export` sont acceptés ; le fichier UTF-8 est limité à 64 Kio et 1 000 lignes. Les liens symboliques et fichiers mal formés sont refusés ; aucune édition ni révélation n'est proposée.

L'onglet « Git » affiche la branche (ou HEAD détachée), l'état de l'arbre de travail et les dix derniers commits du projet sélectionné, y compris les dépôts sans commit et les worktrees liés. Le dossier sélectionné doit être la racine du dépôt de travail, et `git` doit être disponible dans le PATH. Aucune écriture Git ni synchronisation réseau n'est effectuée. Les lectures sont limitées à dix secondes (plus une seconde de nettoyage au besoin) et 256 K caractères par flux et commande ; une sortie trop volumineuse est refusée sans afficher d'état partiel. Changer de projet annule la lecture précédente.

L'API Infrastructure `LocalNuGetDependencyAnalyzer.Analyze` inventorie en lecture seule les `PackageReference` d'un fichier `.csproj`, `.fsproj` ou `.vbproj`, ou de l'unique projet directement présent dans un dossier (chemin absolu requis). Elle distingue versions déclarées, versions centrales du `Directory.Packages.props` le plus proche lorsque la gestion centrale est activée, `VersionOverride`, et résolutions locales par cible provenant de `obj/project.assets.json` ou `packages.lock.json`. Les références transitives ne sont pas ajoutées à l'inventaire. Les expressions et conditions MSBuild sont conservées sans évaluation ; les dépendances implicites des SDK ne sont pas inventoriées. Les imports explicites et les cas centraux conditionnels ou ambigus sont refusés explicitement. Les liens symboliques, documents invalides, XML avec DTD et fichiers surdimensionnés sont refusés (XML : 1 Mio, JSON : 8 Mio, profondeur : 64 ; découverte directe : 256 entrées). Aucun processus, accès réseau ou changement de fichier n'est effectué. Les résolutions peuvent être périmées : aucune version récente ni alerte de sécurité n'est déduite. Cette API n'est pas encore reliée à la CLI.

L'API `LocalNpmDependencyAnalyzer.Analyze` lit un `package.json` ou son dossier (chemin absolu) et conserve chaque déclaration et son type : dépendance, développement, optionnelle ou pair. Elle consulte uniquement le `package-lock.json` du même dossier, versions 1 à 3, pour relever les versions locales de premier niveau ; les paquets transitifs ne sont pas ajoutés. Les résolutions absentes et les liens ou versions non reconnues sont signalés séparément. Un `npm-shrinkwrap.json` est refusé et les verrous des espaces de travail parents ne sont pas recherchés. Les documents invalides, doublons, liens symboliques et fichiers surdimensionnés sont refusés (manifeste : 1 Mio, verrou : 8 Mio, profondeur : 64, 100 000 éléments JSON). Les résolutions peuvent être périmées et ne prouvent pas que le verrou correspond au manifeste. Aucun processus, script, accès réseau, changement de fichier, statut de mise à jour ou alerte de sécurité ; aucune intégration CLI.

La génération réelle est disponible depuis la CLI pour ASP.NET Core, Avalonia et React, au niveau `experimental` : elle refuse toute destination existante, affiche son plan et n'effectue pas de restauration des dépendances du projet. React requiert `--allow-network` pour télécharger explicitement le générateur Vite épinglé à la version 9.4.0. Avalonia requiert l'installation préalable du modèle officiel :

```sh
dotnet new install Avalonia.Templates@12.2.1
```

La commande `doctor` vérifie l'environnement local ; sans `--fix`, elle n'installe ni ne modifie rien. Le bureau Avalonia fournit la navigation précédente/suivante, la palette Cmd/Ctrl+K, les thèmes, les recommandations locales, le catalogue filtrable et triable de 65 frameworks, la comparaison et les favoris persistés. Les logos SVG existants clair/sombre sont chargés selon le thème. L'assistant en quatre étapes sélectionne le framework, résout les modules compatibles, valide la destination et affiche le plan avant confirmation. La génération montre stdout/stderr en direct et peut être annulée ; aucune destination existante n'est écrasée et React exige un consentement réseau explicite. La progression est indéterminée, sans pourcentage inventé.

Les préférences (thème et favoris) sont en JSON et l'historique des projets en SQLite, dans les données locales de l'utilisateur. La bibliothèque conserve tous les projets ; l'accueil n'en montre que les cinq plus récents. Les modèles locaux peuvent être enregistrés, réutilisés, dupliqués, réordonnés, importés et exportés ; leur suppression nécessite confirmation et ne supprime aucun projet. Les erreurs de stockage sont affichées. Consultez [l'avancement](docs/AVANCEMENT.md) pour les limites du créateur de frameworks, des autres écrans et de leur validation visuelle ou multiplateforme.

Le générateur `FrameForge.Site` crée un site statique français (accueil, catalogue filtrable et triable, fiches, compositeur, documentation, téléchargements et confidentialité) sans dépendance distante, avec logos SVG et thèmes. Des tests Chromium couvrent le clavier, une largeur mobile et l'absence de requêtes externes ; ils ne remplacent pas une revue visuelle ni les vérifications Safari/Firefox.

Le serveur dispose d'une première API de lecture : `/api/v1/health`, `/api/v1/catalog`, `/api/v1/frameworks/{id}` et `/openapi/v1.json`. Il impose HTTPS hors boucle locale, limite le débit et les tailles de requête ; aucune route d'écriture ou d'exécution n'est exposée. Derrière un reverse proxy, configurez `FrameForge__TrustedProxies` avec les adresses IP exactes des proxys de confiance, séparées par des virgules : seuls leurs en-têtes `X-Forwarded-For` et `X-Forwarded-Proto` sont pris en compte. Le proxy doit remplacer les en-têtes transmis par le client afin qu'ils ne puissent pas être falsifiés. L'authentification, les clés d'accès, le stockage, la synchronisation et le déploiement restent à implémenter.

## Architecture visée

- `FrameForge.Core` : domaine indépendant des interfaces.
- `FrameForge.Infrastructure` : exécution contrôlée des processus et génération transactionnelle.
- `FrameForge.Cli` : interface en ligne de commande.
- `FrameForge.Desktop` : interface Avalonia multiplateforme.
- `FrameForge.Server` : API ASP.NET Core de lecture du catalogue local.
- `FrameForge.Site` : génération des pages statiques à partir du catalogue local.
- `catalog/` : 65 fiches locales et trois recettes intégrées expérimentales (ASP.NET Core, Avalonia et React), ainsi que les modules déclaratifs.
- L'authentification, la persistance et le déploiement du serveur restent à construire.

Voir [AGENTS.md](AGENTS.md), les [consignes Copilot](.github/copilot-instructions.md) et les [décisions d'architecture](docs/adr/).
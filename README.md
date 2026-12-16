# FrameForge

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="design/FrameForgeLogoDark.svg">
  <img src="design/FrameForgeLogoLight.svg" alt="Logo FrameForge" width="240">
</picture>

**FrameForge crée et gère des projets de développement, en local et sans compte.** Vous décrivez ce que vous voulez construire (ou choisissez un framework dans un catalogue de 65 fiches), vous relisez un plan précis de ce qui va être écrit, puis FrameForge génère le projet. Rien n’est écrit ni téléchargé sans votre accord.

Le dépôt contient quatre produits qui partagent les mêmes règles :

- une **application de bureau** (Avalonia) avec aide intégrée en français ;
- une **CLI** `frameforge` ;
- un **serveur auto-hébergé** facultatif pour partager des recettes ;
- un **générateur de site statique** (catalogue, documentation).

Principes : aucune télémétrie, aucun compte obligatoire, aucune commande simulée, aucune installation silencieuse. Voir la [confidentialité](docs/CONFIDENTIALITE.md).

**État du projet** : en construction, sans version publiée ni signée. Six frameworks sont générables, tous au niveau « expérimental ». Les fonctions réellement disponibles et leurs limites sont dans [l’avancement](docs/AVANCEMENT.md) ; les travaux restants dans le [plan](docs/PLAN.md).

## Documentation

L’application embarque toute la documentation (écran **Documentation**, sans réseau). Index complet : [docs/README.md](docs/README.md).

- [Prise en main en 5 minutes](docs/DEMARRAGE.md)
- [Glossaire](docs/GLOSSAIRE.md) : recette, module, plan, modèle, service local, diagnostic…
- [Guide de chaque écran](docs/ECRANS.md)
- [Guide de la ligne de commande](docs/CLI.md)
- [Questions fréquentes](docs/FAQ.md) et [dépannage](docs/DEPANNAGE.md)
- [Confidentialité](docs/CONFIDENTIALITE.md)
- [Contribuer : premier lancement en 10 minutes](docs/DEVELOPMENT.md)

## Prérequis

- SDK .NET 10.0.404 (voir `global.json`).
- Pour les projets générés : outils indiqués par leur recette et `doctor` (Node/npm, Python ou Rust selon le modèle). Ces outils ne sont pas installés silencieusement.

## Démarrer en cinq minutes

Depuis la racine du dépôt, après installation du SDK :

```sh
dotnet restore FrameForge.sln
dotnet build FrameForge.sln --no-restore
dotnet run --no-build --project src/FrameForge.Desktop
```

Le bureau ouvre le catalogue local et les écrans disponibles. Pour créer une Web API depuis un second terminal, après avoir examiné son plan :

```sh
mkdir -p artifacts/examples
dotnet run --no-build --project src/FrameForge.Cli -- new mon-api --template asp-net-core --dir artifacts/examples --dry-run
dotnet run --no-build --project src/FrameForge.Cli -- new mon-api --template asp-net-core --dir artifacts/examples --yes --non-interactive
dotnet restore artifacts/examples/mon-api/mon-api.csproj
dotnet run --project artifacts/examples/mon-api --urls http://127.0.0.1:5080
```

Les téléchargements de dépendances se font lors de la restauration explicite. Le générateur refuse un dossier cible existant ; choisissez un autre nom si `mon-api` existe déjà. `mkdir -p` est une commande POSIX : sous PowerShell, créez le dossier parent avec `New-Item -ItemType Directory -Force artifacts/examples`.

Des installateurs (`.dmg` macOS, `.deb` Linux, installateur Windows) sont construits et testés par la CI ; ils ne sont pas signés (voir [la distribution](docs/DISTRIBUTION.md#installateurs)). Pour une installation locale de la CLI en outil .NET ou des binaires autonomes, consultez [la préparation de distribution](docs/DISTRIBUTION.md). Il n’existe pas encore de version publiée, signée ou notariée.

## Aperçu de l’interface

Ces captures proviennent du **rendu Skia de l’application réelle dans les tests Avalonia.Headless**, avec un profil isolé et des données de test (dont une recette personnelle). Elles ne représentent ni les outils installés sur votre poste ni une validation native Windows/macOS/Linux. Le compteur de 66 fiches inclut cette recette de test, en plus des 65 fiches intégrées.

![Accueil sombre de FrameForge, rendu isolé de test](docs/images/home-dark.png)

![Catalogue clair de FrameForge en liste dense avec volet de détail, rendu isolé de test](docs/images/catalog-light.png)

![Paramètres sombres de FrameForge à sections (Apparence, Accessibilité, Comportement…), rendu isolé de test](docs/images/settings-dark.png)

## Construire et tester

```sh
dotnet restore FrameForge.sln
dotnet build FrameForge.sln --no-restore
dotnet test FrameForge.sln --no-build
dotnet format FrameForge.sln --verify-no-changes
```

## Fonctions actuellement disponibles (référence détaillée)

Cette section est une référence exhaustive, pensée pour les contributeurs. Pour un parcours guidé, commencez par la [prise en main](docs/DEMARRAGE.md) et le [guide des écrans](docs/ECRANS.md).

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

L’écran « Dépendances » et `deps check` inventorient localement NuGet, npm, Python et Cargo, sans exécuter le projet. Un paquet sélectionné peut être vérifié auprès de son registre officiel et d’OSV après consentement à transmettre son nom/version ; inconnus et indisponibilités restent explicites. Les mises à jour stables de même majeure sont proposées, les majeures signalées séparément sans promesse de compatibilité. Un diff et une empreinte précèdent la modification confirmée du seul manifeste ; aucun verrou, script ni restauration implicite. Voir [Dépendances](docs/DEPENDENCY-UPDATES.md).

`tools list|add|update|use` réutilise les gestionnaires fnm, uv et rustup déjà installés : versions exactes, téléchargements consentis et confirmations. L’épinglage `use` ne modifie que le fichier reconnu d’un projet choisi, pas le PATH/profil/version globale. [Guide des outils](docs/TOOLS.md).

L’écran « Services » et `services list|up|down|logs` pilotent réellement Mailpit via Docker local : profil distinct, plan/consentements, ports loopback, conteneur non-root et messages éphémères. Journaux privés explicites, URL copiable et annulation sont disponibles ; PostgreSQL et Redis se démarrent, authentifiés, depuis la CLI (`frameforge services up postgresql|redis`), pas encore depuis l’écran. [Limites et validation des services](docs/SERVICES.md).

La connexion à une instance est reportée et absente de l’application de bureau. Le code CLI est conservé : `instance login|status|sync|logout` se connectent à un serveur auto-hébergé dont les lectures exigent une clé. Clé masquée/stdin et trousseau natif, HTTPS sauf loopback et cache incrémental borné ; les données synchronisées restent inertes, sans import ou exécution automatique. [Contrat et limites du client](docs/INSTANCE.md).

L’écran « Diagnostic » vérifie localement l’environnement et, si choisi, un projet de l’historique. Il présente les constats et corrections déclarées, avec exécutable/arguments copiables séparément. Une correction unitaire ou « Tout corriger » exige confirmation ; les commandes et leur éventuel réseau sont affichés puis revérifiés. L’installation d’un outil absent tel que le SDK .NET reste manuelle. Les consultations des registres/avis se font séparément dans Dépendances après consentement ; le diagnostic local ne connaît pas la dernière version publiée des outils.

L'onglet « Environnement » lit uniquement le fichier `.env` local du projet sélectionné : seuls les noms sont affichés, toutes les valeurs restent masquées et aucune n'est appliquée à l'environnement. Les lignes vides, commentaires, affectations `NOM=valeur` et préfixes `export` sont acceptés ; le fichier UTF-8 est limité à 64 Kio et 1 000 lignes. Les liens symboliques et fichiers mal formés sont refusés ; aucune édition ni révélation n'est proposée.

L'onglet « Git » affiche la branche (ou HEAD détachée), l'état de l'arbre de travail et les dix derniers commits du projet sélectionné, y compris les dépôts sans commit et les worktrees liés. Le dossier sélectionné doit être la racine du dépôt de travail, et `git` doit être disponible dans le PATH. Aucune écriture Git ni synchronisation réseau n'est effectuée. Les lectures sont limitées à dix secondes (plus une seconde de nettoyage au besoin) et 256 K caractères par flux et commande ; une sortie trop volumineuse est refusée sans afficher d'état partiel. Changer de projet annule la lecture précédente.

L'API Infrastructure `LocalNuGetDependencyAnalyzer.Analyze` inventorie en lecture seule les `PackageReference` d'un fichier `.csproj`, `.fsproj` ou `.vbproj`, ou de l'unique projet directement présent dans un dossier (chemin absolu requis). Elle distingue versions déclarées, versions centrales du `Directory.Packages.props` le plus proche lorsque la gestion centrale est activée, `VersionOverride`, et résolutions locales par cible provenant de `obj/project.assets.json` ou `packages.lock.json`. Les références transitives ne sont pas ajoutées à l'inventaire. Les expressions et conditions MSBuild sont conservées sans évaluation ; les dépendances implicites des SDK ne sont pas inventoriées. Les imports explicites et les cas centraux conditionnels ou ambigus sont refusés explicitement. Les liens symboliques, documents invalides, XML avec DTD et fichiers surdimensionnés sont refusés (XML : 1 Mio, JSON : 8 Mio, profondeur : 64 ; découverte directe : 256 entrées). Aucun processus, accès réseau ou changement de fichier n'est effectué. Les résolutions peuvent être périmées : aucune version récente ni alerte de sécurité n'est déduite. Cette API alimente également l’inventaire CLI `deps check`.

L'API `LocalNpmDependencyAnalyzer.Analyze` lit un `package.json` ou son dossier (chemin absolu) et conserve chaque déclaration et son type : dépendance, développement, optionnelle ou pair. Elle consulte uniquement le `package-lock.json` du même dossier, versions 1 à 3, pour relever les versions locales de premier niveau ; les paquets transitifs ne sont pas ajoutés. Les résolutions absentes et les liens ou versions non reconnues sont signalés séparément. Un `npm-shrinkwrap.json` est refusé et les verrous des espaces de travail parents ne sont pas recherchés. Les documents invalides, doublons, liens symboliques et fichiers surdimensionnés sont refusés (manifeste : 1 Mio, verrou : 8 Mio, profondeur : 64, 100 000 éléments JSON). Les résolutions peuvent être périmées et ne prouvent pas que le verrou correspond au manifeste. Aucun processus, script, accès réseau, changement de fichier, statut de mise à jour ou alerte de sécurité ; inventaire également consommé par `deps check`.

La génération réelle est disponible pour ASP.NET Core, Avalonia, React, FastAPI, Next.js et Tauri, au niveau `experimental` : elle refuse toute destination existante et affiche son plan. FastAPI (`fastapi`), Next.js (`nextjs`) et Tauri (`tauri`) écrivent leurs fichiers hors ligne, sans processus ; leur README décrit l’installation et l’exécution ultérieures. Aucun niveau de support multiplateforme `verified` n’est annoncé. React requiert `--allow-network` pour télécharger explicitement le générateur Vite épinglé à la version 9.4.0. Avalonia requiert l'installation préalable du modèle officiel :

```sh
dotnet new install Avalonia.Templates@12.2.1
```

La commande `doctor` vérifie l’environnement local ; sans `--fix`, elle n’installe ni ne modifie rien. `doctor versions --allow-network` consulte séparément les versions publiées .NET/Node/npm, sans envoyer les versions locales ni installer quoi que ce soit ; comparaison numérique, pas de garantie de compatibilité/support. Voir [Diagnostic](docs/DIAGNOSTIC.md).

Le bureau fournit navigation précédente/suivante, palette Cmd/Ctrl+K, thèmes, recommandations locales, catalogue filtrable et triable de 65 frameworks, comparaison et favoris persistés. **Les logos SVG existants clair/sombre sont réellement chargés selon le thème** ; l’icône de fenêtre est dérivée du symbole SVG fourni. L’assistant sélectionne framework, modules et options déclarées, valide la destination puis affiche le plan avant confirmation. Architecture ASP.NET minimale/contrôleurs, MIT explicite et Git opt-in sont décrits dans [Options des recettes](docs/OPTIONS-RECETTES.md). La génération diffuse stdout/stderr, affiche son état réel sans pourcentage inventé et peut être annulée ; aucune destination existante n’est écrasée et React exige un consentement réseau explicite.

Les préférences (thème et favoris) sont en JSON et l'historique des projets en SQLite, dans les données locales de l'utilisateur. La bibliothèque conserve tous les projets ; l'accueil n'en montre que les cinq plus récents. Les modèles locaux peuvent être enregistrés, réutilisés, dupliqués, réordonnés, importés et exportés ; leur suppression nécessite confirmation et ne supprime aucun projet. Les erreurs de stockage sont affichées. Consultez [l'avancement](docs/AVANCEMENT.md) pour les limites du créateur de frameworks, des autres écrans et de leur validation visuelle ou multiplateforme.

Le générateur `FrameForge.Site` crée un site statique français (accueil, catalogue filtrable et triable, fiches, compositeur, documentation, téléchargements et confidentialité) sans dépendance distante, avec logos SVG et thèmes. Des tests Chromium couvrent le clavier, une largeur mobile et l'absence de requêtes externes ; ils ne remplacent pas une revue visuelle ni les vérifications Safari/Firefox.

Le serveur persiste ses données dans SQLite par défaut, avec PostgreSQL optionnel. Il expose santé, catalogue, fiches, recettes, modèles partagés, versions et synchronisation incrémentale ; aucune exécution ni génération distante. Les clés Bearer sont administrées localement, stockées sous forme d’empreintes et soumises aux portées/expiration/révocation. La lecture est publique par défaut sauf configuration contraire ; **toute mutation exige une clé `write`**. HTTPS est obligatoire hors boucle locale, débit et corps sont bornés. Derrière un reverse proxy, seuls les en-têtes des IP explicitement déclarées dans `FrameForge__TrustedProxies` sont acceptés. Consultez [le contrat API](docs/SERVER-API.md) et [l’hébergement, TLS et sauvegardes](docs/HOSTING.md). Aucun déploiement ou hébergement de production n’est fourni.

## Architecture

- `FrameForge.Core` : domaine indépendant des interfaces.
- `FrameForge.Infrastructure` : exécution contrôlée des processus et génération transactionnelle.
- `FrameForge.Cli` : interface en ligne de commande.
- `FrameForge.Desktop` : interface Avalonia multiplateforme.
- `FrameForge.Server` : API ASP.NET Core de données déclaratives persistantes.
- `FrameForge.Site` : génération des pages statiques à partir du catalogue local.
- `catalog/` : 65 fiches locales, six recettes expérimentales et modules déclaratifs.

Les licences et exceptions connues sont consignées dans [l’inventaire des dépendances](docs/DEPENDENCIES.md) ; les archives locales ne constituent pas une autorisation de redistribution.

Voir [AGENTS.md](AGENTS.md), les [consignes Copilot](.github/copilot-instructions.md) et les [décisions d'architecture](docs/adr/).
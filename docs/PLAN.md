# Plan de réalisation FrameForge

Mis à jour le 9 décembre 2026. Ce fichier liste **les travaux à faire** ; `docs/AVANCEMENT.md` décrit l'état livré.

## Règles de suivi

- Une case = une tâche. Elle passe à `[x]` après intégration et validation (build, tests, format).
- Une tâche abandonnée est supprimée, avec la raison dans le message de commit. Les identifiants ne sont jamais réutilisés.
- Toute tâche découverte en cours de route est ajoutée ici.
- Priorités : **P0** socle et défauts, **P1** première version utile, **P2** reste du produit, **P3** livraison.

## Références

- `instruction.txt` : cahier des charges.
- `FrameForge desktop-project/` : maquette (`Main.dc.html` contient tous les écrans ; `canvas.json` liste 23 planches).
- La maquette utilise des données d'exemple et des actions simulées : reproduire sa hiérarchie et ses interactions avec des données réelles, jamais ses faux statuts, versions ou compteurs.

## Déjà livré

Coquille Desktop (navigation, thèmes, palette, préférences), accueil, description, catalogue (filtres, tri, grille/liste, pagination, favoris), fiche simple, comparaison simple, génération avec plan, journal et annulation, historique SQLite et vue Projets, CLI `catalog|describe|new|doctor`, résolution Core des modules, site statique, API de lecture.

Six recettes v1 strictes consommées par le planificateur ; catalogue de modules versionné et chargé strictement ; commandes CLI pour consulter les modules. Les logos SVG clair/sombre sont rangés sous `design/` et utilisés par l'en-tête Desktop. Les opérations déclaratives prises en charge (paquets, configuration et fichiers statiques) sont exécutées ; sélection et résolution des modules disponibles dans l’assistant.

---

## P0 — Défauts constatés à la lecture du code

- [x] **BUG-01** Le résolveur `node.exe` + `npm-cli.js` est exécuté sous Windows réel par la CI (windows-latest) : les recettes React et Next.js génèrent et compilent via `npm` sans shell, et `doctor` détecte Node.js et npm sur chaque système.
- [x] **BUG-02** La barre latérale est réinitialisée à chaque redimensionnement (`MainWindow.axaml.cs`) : conserver le choix manuel de l'utilisateur.
- [x] **BUG-03** Longueur du nom de projet : 50 caractères dans le compositeur du site, 64 dans le Core. Utiliser la même règle.
- [x] **BUG-04** Le message d'échec de démarrage du générateur cite toujours `dotnet`, même pour `npm`.
- [x] **BUG-05** Serveur : derrière un reverse proxy, gérer les en-têtes transmis depuis des proxys de confiance (HTTPS et limitation de débit par client réel).
- [x] **BUG-06** README : l'historique des projets y est encore décrit en JSON alors qu'il est en SQLite.
- [x] **BUG-07** Corriger la liaison XAML de l'accueil qui faisait échouer le démarrage Avalonia ; lancement local resté actif après correction.
- [x] **BUG-08** Isoler les versions NuGet et les imports MSBuild des projets générés : fichiers locaux déclarés dans le plan, isolation temporaire avant les commandes, test de non-modification des versions/cibles parentes. Préserve les fichiers explicites des modules qualité/tests après la phase de commandes.
- [x] **BUG-09** Confiner les ajouts npm au projet généré : préfixe local explicite et workspaces désactivés ; un test npm réellement exécuté hors ligne vérifie que le verrou parent reste absent.
- [x] **BUG-10** Supprimer les casts réflexifs XAML non résolus : 32 liaisons corrigées dans neuf vues ; rendu Headless sans erreur critique de liaison.
- [x] **BUG-11** Exposer un nombre scalaire de modules sélectionnés : liaison et notifications vérifiées plutôt qu’une propriété `Count` introuvable sur le tableau.
- [x] **BUG-12** Masquer les vues racines inactives : plus d’espacements fantômes accumulés avant l’écran sélectionné ; régression Headless sur les 17 écrans/états.
- [x] **BUG-13** Borner les filtres du catalogue et autoriser leur retour à la ligne ; bornes horizontales vérifiées à 900 et 1440 pixels.
- [x] **BUG-14** Accueil : appeler « Fonctions locales » les capacités du catalogue/générateur/historique, plutôt que les présenter comme des services en cours d’exécution.
- [x] **BUG-15** Next.js : déplacer le lanceur du dossier `bin/` ignoré par Git vers `launcher/`, dans les sources et le projet généré ; génération et inclusion vérifiées.
- [x] **BUG-16** Profils Compose : citer l’option `no-new-privileges:true` dans les séquences YAML pour garantir une analyse portable, sans modifier la protection du conteneur.
- [x] **BUG-17** Paramètres : corriger le texte périmé annonçant Windows non pris en charge alors que l’adaptateur de démarrage utilisateur est implémenté.
- [x] **BUG-18** Retirer `AvaloniaUI.DiagnosticsSupport`, outillage Debug sans licence déclarée, et son activation ; éviter aussi la dépendance de compilation conditionnelle qui rendait le build Debug sensible aux restaurations Release.
- [x] **BUG-19** Résoudre les installations standard macOS de .NET/Node/npm lorsque le PATH du lancement graphique ne contient pas les dossiers du terminal ; conserver la priorité d’un PATH déjà configuré et lancer npm via Node sans shell en repli.
- [x] **BUG-20** Désactiver explicitement la télémétrie du SDK .NET et ses vérifications automatiques de workloads dans les processus de génération, diagnostic et scripts prédéfinis lancés par FrameForge.
- [x] **BUG-21** Navigation : ne pas compter le sélecteur d’apparence comme une page Système ; icônes distinctes et centrées en mode réduit.
- [x] **BUG-22** Isoler les projets générés par les tests de recettes sous `bin/` pour ne pas les compiler accidentellement comme sources des tests lors d’une exécution concurrente.
- [x] **BUG-23** Épinglage des runtimes : publication atomique, empreinte revérifiée même sans changement, lectures bornées, refus des liens, préservation du mode Unix et des options/commentaires Rust pris en charge.
- [x] **BUG-24** Registres : traiter correctement OSV vide, borner aussi la durée des corps HTTP et les métadonnées npm volumineuses, exclure les releases Python sans artefact admissible et signaler les majeures sans les sélectionner.
- [x] **BUG-25** Mises à jour de manifestes : préserver BOM et permissions, vérifier sémantiquement la déclaration pour ne pas modifier un commentaire XML ou une métadonnée Cargo à sa place.
- [x] **BUG-26** Dépendances Desktop : annuler/rejeter une consultation devenue périmée après changement de paquet, projet, sélection ou inventaire ; ne jamais attribuer l’avis d’un autre paquet.
- [x] **BUG-27** Instance : verrou sûr et destination validée avant création ; opérations UI exclusives et état réel explicite si nettoyage d’une clé ou rollback échoue après écriture.
- [x] **BUG-28** Services : identité distincte par profil et validation des ancêtres avant création ; ne pas gérer un conteneur étranger ni accepter un réseau hôte à la place du loopback annoncé.
- [x] **BUG-29** Services : annoncer la demande d’annulation avant son signal pour ne pas écraser le statut final d’une opération terminant simultanément.
- [x] **BUG-30** Complétion Bash : proposer aussi les commandes quand le premier mot est déjà partiellement saisi ; nouveaux groupes réellement raccordés et testés.
- [x] **BUG-31** Premier lancement du SDK : désactiver explicitement la création automatique du certificat ASP.NET et la modification du PATH/profil par les processus enfants .NET ; politique vérifiée dans un véritable script .NET exécuté, deux tests ciblés réussis.
- [x] **BUG-32** Projets .NET sans Git local : gérer explicitement la limite SourceLink du SDK 10.0.404 avec un dépôt ancêtre SHA-256, sans désactiver les métadonnées Git ni masquer les tests par un drapeau externe.
- [x] **BUG-33** Conserver la lecture des recettes personnelles v1 contenant l’ancienne étape Git, tout en exigeant désormais un opt-in explicite et sans contourner la politique des recettes distantes.

## P0 — Dépôt et références

- [x] **REPO-01** Suivre `instruction.txt` comme cahier des charges ; exclure `FrameForge desktop-project/` tant que les licences du runtime et des polices intégrés ne sont pas vérifiées.
- [x] **REPO-02** Ranger les trois logos dans `design/` avec des noms sans espace ni « (1) ».
- [x] **REPO-03** Aligner `design/tokens.json` sur celui de la maquette (les deux fichiers diffèrent).
- [x] **REPO-04** Écrire un ADR sur les écarts maquette / cahier des charges : `frameforge.json` (et non `.yml`), pas de télémétrie, pas d'instance « Cloud », liste des services.

## P0 — Recettes et modules (Core)

Ordre : RCP-01 à 04, puis PLAN, puis EXEC.

- [x] **RCP-01** Compléter le schéma versionné v1 : plages de versions des outils, outils, variables, gabarits et étapes typées ordonnées ; le chargeur valide les références et les bornes. L'exécution des étapes reste dans les tâches EXEC.
- [x] **RCP-02** Schéma et chargeur strict des modules dans `catalog/modules/`, avec vérification des frameworks et des références.
- [x] **RCP-03** Chargeur strict de `catalog/recipes/` : refus des versions inconnues, champs invalides et chemins traversants ; catalogue sans identifiants dupliqués ni frameworks inconnus.
- [x] **RCP-04** Sortir les trois recettes codées en dur de `ProjectGenerationPlan.cs` vers des fichiers JSON intégrés et consommés par le planificateur.
- [x] **PLAN-01** Intégrer `ModuleDependencyResolver` au planificateur et expliquer chaque module ajouté ; la génération bloque explicitement les plans contenant des modules tant que leurs étapes ne sont pas exécutées.
- [x] **PLAN-02** Plan complet : commandes, fichiers créés ou modifiés, paquets, outils manquants, variables, accès réseau, risques.
- [x] **PLAN-03** Un plan avec conflit ou prérequis bloquant n'est pas exécutable et indique la cause.
- [x] **PLAN-04** Décrire exhaustivement les fichiers réellement produits par chaque générateur externe ; le moteur refuse désormais tout fichier produit mais absent du plan.
- [x] **EXEC-01** Étape « copier un gabarit » avec substitution de variables.
- [x] **EXEC-02** Étape « modifier un fichier JSON ».
- [x] **EXEC-03** Étape « modifier un fichier XML ».
- [x] **EXEC-04** Étape « modifier un fichier YAML ».
- [x] **EXEC-05** Étape « modifier un fichier TOML ».
- [x] **EXEC-06** Étape « ajouter un paquet » via un gestionnaire déclaré.
- [x] **EXEC-07** Étape « initialiser Git ».
- [x] **EXEC-08** Écrire dans `frameforge.json` la vraie version de recette, les modules et les variables non secrètes.

## P0 — Sécurité

- [x] **SEC-01** Liste centrale des exécutables autorisés et validation des arguments.
- [x] **SEC-02** Bloquer les liens symboliques dangereux et les sorties du dossier cible pour toutes les étapes.
- [x] **SEC-03** Masquer les secrets dans les journaux, exceptions, interface et sorties de processus.
- [x] **SEC-04** Stockage des secrets : Windows Credential Manager. Test aller-retour réel (écriture, lecture, remplacement, suppression, valeur Unicode) réussi sur windows-latest le 10 décembre 2026, uniquement dans la VM CI (`FRAMEFORGE_NATIVE_SECRET_TESTS=1`).
- [x] **SEC-05** Stockage des secrets : macOS Keychain. Même test aller-retour réel réussi sur macos-latest (arm64) dans la VM CI ; jamais exécuté sur le trousseau d'un poste personnel.
- [x] **SEC-06** Stockage des secrets : Linux Secret Service, avec avertissement s'il est indisponible. Test aller-retour réel sur ubuntu-latest (gnome-keyring + `secret-tool` dans une session D-Bus jetable) réussi le 10 décembre 2026 ; la suppression d'un secret absent est idempotente ; l'indisponibilité du service produit un avertissement sans stockage de repli.
- [ ] **SEC-07** Recettes distantes : plan complet, confirmation, nouvelle confirmation si l'empreinte change. **BLOQUÉ :** le schéma ne définit ni transport/intégrité des gabarits distants ni origine de confiance ; l’exécution sans ce contrat ne peut pas produire un plan complet sûr.
- [x] **SEC-08** Tests hostiles : traversées, liens symboliques, arguments, journaux, recettes malveillantes.

## P0 — Modules à fournir

Chaque module n'est proposé dans l'interface qu'une fois généré et compilé pour au moins un framework.

- [x] **MOD-01** PostgreSQL (`db`) : contexte EF Core et enregistrement DI générés, compilés avec Web API ; connexion externe non exercée.
- [x] **MOD-02** SQLite : contexte EF Core et enregistrement DI générés, compilés avec Web API ; connexion SQLite en mémoire vérifiée. Bundle natif corrigé explicite ; schéma à créer par migrations.
- [x] **MOD-03** Redis : client partagé enregistré à résolution différée, compilé avec Web API ; connexion externe non exercée.
- [x] **MOD-04** Authentification Identity avec contexte PostgreSQL, services et middleware générés ; routes `/auth` désactivées par défaut et activation explicite documentée. Compilation et stockage Identity SQLite en mémoire vérifiés ; aucune connexion PostgreSQL applicative ni inscription publique activée automatiquement.
- [x] **MOD-05** ORM et migrations : fabrique EF du contexte PostgreSQL, outils de conception et guide générés ; migrations et SQL des contextes métier/Identity produits hors ligne et compilés. Aucune migration appliquée automatiquement.
- [x] **MOD-06** Docker : images officielles .NET épinglées par versions/digests, exclusions de secrets et fichiers d’isolation respectés ; image réellement construite et démarrée localement, HTTP et UID 1654 vérifiés.
- [x] **MOD-07** Kubernetes (requiert `docker`) : fichiers déclaratifs générés et API compilée ; YAML validés localement contre l’OpenAPI officiel Kubernetes v1.34.0. Image locale explicitement nommée, aucun déploiement ni validation sur cluster.
- [x] **MOD-08** CI GitLab.
- [x] **MOD-09** GitHub Actions.
- [x] **MOD-10** Tests.
- [x] **MOD-11** Qualité du code.
- [x] **MOD-12** Documentation.
- [x] **MOD-13** Observabilité.
- [x] **MOD-14** Internationalisation : services et middleware ASP.NET Core générés ; sélection française/anglaise par `Accept-Language`, repli français et route de démonstration vérifiés par HTTP, seuls et avec Identity/ORM.
- [x] **MOD-15** Ajouter une opération déclarative `createFile` aux modules, avec validation des chemins/contenus, prévention des collisions et création sans écrasement implicite.
- [x] **MOD-16** Module `storybook` (React + Vite) : Storybook 11.0.6 épinglé (`storybook`, `@storybook/react-vite`, `@storybook/addon-docs`, `@storybook/addon-a11y`) en dépendances de développement, scripts `storybook`/`build-storybook` (télémétrie désactivée, sortie dans `dist/storybook`), `.storybook/main.ts`, `preview.ts` et une story. Projet React généré avec le module puis `npm ci`, `npm run build-storybook`, `npm run build` et `npm run lint` réellement réussis sur macOS arm64. Nouvelle opération `addDevPackageReference` (schéma, chargeur, planificateur, générateur, liste blanche de commandes). Limites : `storybook init`/addon Vitest/Chromatic non utilisés ; pas de test de composant ; `dist/storybook` est ignoré via `dist` du `.gitignore` Vite ; démarrage interactif `npm run storybook` non exécuté ; Windows/Linux non vérifiés.

## P0 — Paquets choisis par l’utilisateur

- [x] **PKG-01** Core : `ProjectGenerationOptions.Packages` et `UserPackagePolicy` (nom, version exacte, doublons, conflits avec recette/modules, 25 paquets au plus, NuGet pour les recettes .NET, npm pour `create-vite`, refus explicite des générateurs déclaratifs et du drapeau développement sous NuGet).
- [x] **PKG-02** Plan : paquets, commandes, fichiers (`package.json`/`*.csproj`, `package-lock.json`), réseau et risque « scripts npm non exécutés / exécutés à votre prochain npm install » ; exécution réelle dans `LocalProjectGenerator`, refus d’un paquet déjà déclaré par le modèle du générateur.
- [x] **PKG-03** CLI : `new --package` et `--dev-package` répétables, résolution de la dernière version stable via registre officiel seulement avec `--allow-network` ; complétions et tests. Un `@scope/nom` n’est plus lu comme fichier de réponse.
- [x] **PKG-04** Desktop : section « Paquets supplémentaires » de l’assistant (nom, version, case développement npm, Ajouter/Retirer, bouton explicite « Dernière version stable (réseau) », erreurs en français, plan et commande CLI équivalente) ; tests de modèle de vue. Rendu graphique réel de cette section non inspecté visuellement.
- [x] **PKG-05** Tests : validations, plan, liste blanche, résolveur (faux registre), génération ASP.NET Core + NuGet compilée, conflit avec le modèle ; génération React + paquets npm + Storybook avec `npm ci`/build-storybook, activée par `FRAMEFORGE_NPM_SMOKE=1` (réseau).
- [ ] **PKG-06** Avis de sécurité OSV et fiabilité des paquets choisis non vérifiés avant génération ; paquets NuGet/npm privés, registres alternatifs, plages de versions, dépôts git et paquets pour Next.js/Tauri/FastAPI non pris en charge.
- [ ] **PKG-07** Noms npm en majuscules historiques refusés ; pas de détection des conflits transitifs ni des peer dependencies (npm les signale à l’installation).

## P1 — Catalogue

La maquette présente 65 fiches ; `catalog/frameworks.json` en contient actuellement 65. Les fiches ajoutées restent `reference` ; documentation et commande officielle sont vérifiées à la source, les versions de la maquette ne sont pas recopiées.

- [x] **CAT-01** Étendre schéma et modèle : cas d'usage, points forts, limites, prérequis, associations, recettes.
- [x] **CAT-02** Compléter ces champs pour ASP.NET Core, Avalonia et React.
- [x] **CAT-03** Ajouter Next.js, Vue, Angular, Svelte, SolidJS, Astro, Qwik, Preact.
- [x] **CAT-04** Ajouter Blazor, Nuxt, SvelteKit, Remix (parcours actuel React Router v7), Django, Laravel, Ruby on Rails, Phoenix, Leptos.
- [x] **CAT-05** Ajouter FastAPI, NestJS, Express, Fastify, Hono, Flask, Litestar, Symfony.
- [x] **CAT-06** Ajouter Axum, Actix Web, Gin, Echo, Fiber, Spring Boot, Quarkus, Micronaut, Ktor, Vapor.
- [x] **CAT-07** Ajouter Tauri, Wails, Compose Multiplatform, Electron, Qt.
- [x] **CAT-08** Ajouter .NET MAUI, Jetpack Compose, SwiftUI, Flutter, React Native, Expo, Ionic.
- [x] **CAT-09** Ajouter Streamlit, Gradio, LangChain, PyTorch, Typer, Clap, Cobra.
- [x] **CAT-10** Ajouter Bevy, Godot, MonoGame, Phaser, Terraform, Ansible, Helm, Pulumi.
- [x] **CAT-11** Valider en CI les schémas et catalogues via les tests Core, les identifiants uniques, dépendances et conflits via les chargeurs/résolveurs, et la disponibilité des liens documentaires via un contrôle HTTP dédié.

## P1 — Analyse de description

- [x] **DESC-01** Reconnaître localement le type de projet (jeu, mobile, bureau, CLI, données, DevOps, API, site et full stack) et l’afficher dans l’analyse.
- [x] **DESC-02** Reconnaître le langage et le nom de tout framework du catalogue.
- [x] **DESC-03** Détecter modules et services, avec négation pour chacun (pas seulement Docker).
- [x] **DESC-04** Retourner proposition justifiée, alternatives, mots compris et prérequis.

## P1 — CLI

- [x] **CLI-01** `new --with <modules>`.
- [x] **CLI-02** `new --template <id>@<version>`.
- [x] **CLI-03** Déplacer la logique de `doctor` dans Infrastructure pour la partager avec le Desktop.
- [x] **CLI-04** `doctor --fix` et `--dry-run`, sans installation silencieuse.
- [x] **CLI-05** `template list|save|export|import`.
- [x] **CLI-06** `project list|add|remove|run <script>` ; historique SQLite partagé avec le Desktop, scripts prédéfinis et exécutés sans shell (`build|test|run` pour .NET, `build|run` pour Vite).
- [x] **CLI-07** `deps check|update --project <dossier> [--dry-run]` : projet absolu explicite, consultation publique consentie, JSON de lecture, version stable même majeure, diff et empreinte confirmés avant modification du seul manifeste ; aucun verrou/restauration implicite.
- [x] **CLI-08** `tools list|add|update|use` : inventaires réels, fnm/uv/rustup déjà installés, versions exactes, consentement réseau et confirmation ; `use` reste local au projet, sans changer PATH/profil/version globale.
- [x] **CLI-09** `services list|up|down|logs` : Docker local et Mailpit réellement vérifiés, plans/consentements, appartenance et sorties bornées ; autres services explicitement bloqués, sans processus simulé.
- [x] **CLI-10** `instance login|status|sync|logout` : protocole auto-hébergé réel, clé masquée/stdin et trousseau natif, URL validée, cache incrémental borné sans exécution ; tests contre les vraies routes du serveur. Aucun « Cloud » ajouté.
- [x] **CLI-11** `config get|set` pour le thème et les favoris validés du catalogue, sans exposer l'historique privé.
- [x] **CLI-12** Codes de sortie documentés dans [`docs/CLI.md`](CLI.md).
- [x] **CLI-13** `--json` sur toutes les commandes de lecture (liste complète dans [`docs/CLI.md`](CLI.md)).
- [x] **CLI-14** Complétion Bash/Zsh/Fish, respect de `NO_COLOR` et option `new --non-interactive` qui exige `--yes` pour générer.
- [x] **CLI-15** Créer `FrameForge.Cli.Tests` avec tests d'intégration de lancement de la CLI pour les complétions, les erreurs de saisie et la version.

## P1 — Desktop : coquille et composants communs

- [x] **SHELL-01** Découper `MainWindow.axaml` et `MainWindowViewModel.cs` en une vue et un ViewModel par écran, avant d'ajouter des écrans. Les sept vues ont un ViewModel dédié ; l'accueil expose ses données par son propre ViewModel, tandis que le catalogue, les projets, la description, la comparaison, le détail et la génération possèdent leurs états et comportements d'écran.
- [x] **SHELL-02** Groupes de navigation Créer / Gérer / Système avec compteurs ; retirer la carte « Profil ». Les compteurs reflètent les destinations disponibles, et la navigation masque les écrans qui dépendent d'un catalogue ou de modèles indisponibles.
- [x] **SHELL-03** Icônes vectorielles de style Lucide (trait 1,5 px) à la place des caractères Unicode ; les libellés, infobulles et noms accessibles des commandes sont conservés.
- [x] **SHELL-04** Logos réels dans l'en-tête (variantes claire et sombre) et icône d'application. L'icône de fenêtre est dérivée du `FrameForgeMark.svg` existant et chargée comme ressource Avalonia.
- [x] **SHELL-05** Recherche d'en-tête ouvrant la palette, comme la maquette ; les termes saisis sont traités par les commandes/fiches réelles, pas par un champ de catalogue séparé.
- [x] **SHELL-06** Palette : pages réellement disponibles et bascule de thème ; les destinations dépendant du catalogue ou de recettes absents ne sont pas proposées.
- [x] **SHELL-07** Raccourcis Cmd/Ctrl + N, P, J, B et virgule ; J ouvre le terminal limité aux commandes de lecture FrameForge réelles.
- [x] **SHELL-08** Retour en haut de page à chaque navigation ; le défilement du contenu central est remis à zéro après un changement de page.
- [x] **SHELL-09** Panneau latéral d'aperçu d'un framework réutilisé par le catalogue et les recommandations de description ; il présente les métadonnées disponibles du catalogue et permet d'ouvrir la fiche ou la création lorsque celle-ci est prise en charge.
- [x] **SHELL-10** Dialogue modal de confirmation avant de retirer un projet de l'historique ; l'annulation ou l'absence de gestionnaire de dialogue ne modifie ni l'historique ni les fichiers du projet.
- [x] **SHELL-11** Notifications temporaires accessibles en succès, information, avertissement ou erreur ; elles disparaissent après 2,6 secondes et leur délai repart lorsqu'une nouvelle notification arrive.
- [x] **SHELL-12** Barre d'état décrivant le mode local, le système détecté et la disponibilité réelle du catalogue, de la génération et de l'historique local.
- [x] **SHELL-13** Copier la commande affichée sur la fiche et le plan de génération complet via le presse-papiers natif ; afficher le succès ou l'erreur au lieu de simuler la copie.

## P1 — Desktop : écrans existants à compléter

### Accueil
- [x] **HOME-01** Compteurs réels : historique connu/inconnu, outils vérifiés, dépendances effectivement vérifiées du projet sélectionné (couverture/inconnues explicites) et conteneur Mailpit du profil après lecture locale réussie. Aucun zéro fictif ni compteur global déduit de vérifications partielles.
- [x] **HOME-02** Projets récents avec pile du catalogue, branche Git lue en lecture seule, date, présence réelle du dossier/dépôt et action « Ouvrir » qui révèle le dossier dans le gestionnaire de fichiers.
- [x] **HOME-03** Démarrage rapide depuis les modèles enregistrés ; les recettes et modules sont appliqués à l'assistant et reflétés dans le plan avant génération.
- [x] **HOME-04** Diagnostic local et aperçu réels ; les consultations consenties de Dépendances mettent à jour le compteur et la couverture de l’accueil. Aucun réseau ni scan global implicite ; résultats périmés et états inconnus écartés.
- [x] **HOME-05** Tuiles des favoris réelles, avec accès à la fiche et création lorsque le framework est générable.
- [x] **HOME-06** Liste « Prise en main » dont l'état fait / à faire est calculé depuis le diagnostic local, les favoris et l'historique réel.

### Décrire un projet
- [x] **DSC-01** Carte de proposition par framework avec justification issue de l'analyse, alternatives du catalogue et aperçu réutilisé.
- [x] **DSC-02** Propositions activables individuellement ; la justification reste visible et la création est proposée uniquement pour un élément retenu et générable.
- [x] **DSC-03** Commande de création réelle issue des métadonnées du catalogue, affichée et copiable via le presse-papiers natif.
- [x] **DSC-04** Cartes « Mots compris », « Services à démarrer » et « Prérequis sur la machine » ; les outils vérifiés viennent des recettes locales, et les prérequis sans vérification exécutable restent indiqués « Non vérifié ».
- [x] **DSC-05** « Générer ce projet » ouvre l'assistant avec le framework retenu, les modules explicitement demandés et la description originale ; nom et destination restent à compléter.

### Catalogue, fiche et comparaison
- [x] **VIEW-01** Filtres catégories et langages sous forme d'étiquettes actives, et pagination avec boutons de page numérotés.
- [x] **VIEW-02** Monogramme identifiable et couleur d'accent déterministe par framework ; action « Aperçu » sur les cartes.
- [x] **VIEW-04** Fiche : sections « Idéal pour », « Points forts » et « À savoir » alimentées par les métadonnées disponibles ; les sections absentes sont masquées.
- [x] **VIEW-05** Fiche : commandes FrameForge et officielle distinguées, affichées et copiables séparément.
- [x] **VIEW-06** Fiche : structure de base issue des fichiers déclarés par la recette intégrée, sans exécuter de commande de génération.
- [x] **VIEW-07** Fiche : prérequis déclarés par la recette, état local vérifiable sur demande.
- [x] **VIEW-09** Fiche : frameworks associés issus des relations du catalogue, accessibles même si le filtre masque leur fiche.
- [x] **VIEW-10** Comparaison : « Idéal pour », points forts, limites ; masquer les sections sans métadonnées et conserver les actions de la fiche.

> VIEW-08 a été retirée : les recettes actuelles ne déclarent aucune liste de versions de framework sélectionnables. Elles imposent chacune un générateur ou une version fixe ; proposer un choix supplémentaire reviendrait à inventer des options non validées.

### Assistant Nouveau projet
- [x] **WIZ-01** Barre des quatre étapes, navigation Retour / Continuer et conditions de passage pour nom, framework et dossier.
- [x] **WIZ-02** Étape 1 : nom et grille de frameworks avec recherche dans les métadonnées du catalogue.
- [x] **WIZ-03** Étape 2 : sélection des modules compatibles, résolution automatique des dépendances et affichage des conflits.
- [x] **WIZ-04** Étape 3 : sélecteur natif du dossier et affichage du gestionnaire imposé par la recette ; masquer les choix non déclarés.
- [x] **WIZ-05** Étape 4 : récapitulatif du plan, commande CLI équivalente copiable, journal horodaté et annulation.
- [x] **WIZ-06** Proposer « Ouvrir le projet » après succès, en réutilisant l'ouverture native du dossier et son retour d'erreur.
- [x] **WIZ-07** Les recettes déclarent `options` (`allowInitializeGit`, `architectures`, `licenses`) ; les générateurs les appliquent (architecture `minimal`/`controllers` pour ASP.NET Core, licence MIT avec titulaire et année, `git init` explicite). Voir `OPTIONS-RECETTES.md`.

## P2 — Desktop : écrans manquants

### Projets
- [x] **PRJ-01** Bibliothèque sans la limite actuelle de dix entrées.
- [x] **PRJ-02** Ajouter un dossier existant.
- [x] **PRJ-03** Onglet Scripts : lancer, arrêter, sortie en direct.
- [x] **PRJ-04** Onglet Environnement : fichier `.env`, secrets masqués.
- [x] **PRJ-05** Onglet Git : branche, état, derniers commits.
- [x] **PRJ-06** Ouvrir dans l'éditeur choisi.
- [x] **PRJ-07** Accès aux dépendances du projet.

### Dépendances
- [x] **DEP-01** Analyse NuGet.
- [x] **DEP-02** Analyse npm.
- [x] **DEP-03** Analyse pip / uv.
- [x] **DEP-04** Analyse Cargo.
- [x] **DEP-05** Écran : choix du projet, filtres Tous / En retard / Alertes, sélection. Les filtres de fraîcheur et d'alertes expliquent explicitement qu'ils ne sont pas vérifiés tant qu'aucune source/politique fiable n'est configurée.
- [x] **DEP-06** Registres officiels/OSV consultés après consentement pour un paquet sélectionné ; stables de même majeure proposées, nouvelles majeures signalées séparément, compatibilité non garantie et cas 0.x avertis. Avis/résolutions inconnus restent non vérifiés ; smokes publics React/Next réussis.
- [x] **DEP-07** Mise à jour sélective : diff exact, empreinte et confirmation avant écriture transactionnelle du seul manifeste ; formats ambigus refusés, aucune commande, installation, restauration ou modification de verrou implicite.

### Outils
- [x] **TOOL-01** Détection locale des versions de .NET, Node.js, npm, Python, Git, Docker et Podman ; commandes fixes, sorties bornées et délais limités.
- [x] **TOOL-02** Intégration locale en lecture seule de fnm, uv et rustup : versions des gestionnaires et inventaires des runtimes/toolchains installés, commandes fixes, sorties bornées, sans accès réseau ni mutation ; l'écran de gestion reste TOOL-03.
- [ ] **TOOL-03** Écran : version active, installer, mettre à jour, désinstaller avec confirmation. **BLOQUÉ :** l’écran permet les installations/mises à jour exactes confirmées pour fnm, uv et rustup, et les désinstallations fnm/rustup ; uv est volontairement exclu de la désinstallation, car son inventaire ne permet pas d’établir qu’un interpréteur n’est actif dans aucun projet ou processus.
- [x] **TOOL-04** Exclure Go, JDK, kubectl, pnpm, Flutter et Terraform : ils apparaissent dans la maquette mais pas dans la liste des outils du cahier des charges (`instruction.txt`, outils §12).

### Services
- [x] **SVC-01** Diagnostic local réel de Docker et Podman avec version ou message clair d’indisponibilité, affiché dans l’accueil et la CLI `doctor`.
- [x] **SVC-02** PostgreSQL : définition de catalogue locale avec image officielle épinglée (`postgres:19.0-bookworm` et son digest), source de licence, architectures Linux publiées et port du conteneur. Le démarrage et le stockage des identifiants relèvent de SVC-06.
- [x] **SVC-03** Définition Redis OSS 7.2.17 sous BSD-3-Clause, image officielle et index multi-architecture épinglés ; sources et support Extended jusqu’au 1 décembre 2029 documentés. Aucune image Redis tirée ni lancée ; authentification/démarrage restent SVC-09.
- [x] **SVC-04** Serveur mail de test : définition de catalogue locale Mailpit avec tag et digest épinglés, source MIT, architectures Linux publiées et ports du conteneur. Le démarrage relève de SVC-06.
- [ ] **SVC-05** MinIO. **BLOQUÉ :** le dépôt MinIO Community est archivé et non maintenu ; l'image ELS est payante et les conditions/licences d'AIStor ou ELS ne sont pas établies. Ne pas utiliser ni télécharger l'image historique.
- [x] **SVC-06** Écran Services raccordé : état réel, plans/confirmations et consentement réseau distinct, démarrer/arrêter les services disponibles (Mailpit), journaux privés explicites, URL et annulation. Docker local, profil isolé, non-root, lecture seule/tmpfs et capacités réduites ; smoke HTTP réel nettoyé. PostgreSQL/Redis restent indisponibles explicitement.
- [x] **SVC-07** PostgreSQL, Mailpit et Redis OSS 7.2 ont des versions/digests précis, architectures et sources de licences vérifiées ; Mailpit réellement lancé et nettoyé en validation. MinIO Community reste archivé/non maintenu. MongoDB/RabbitMQ ne sont pas ajoutés, car absents du cahier des charges ; notices OS distinctes avant redistribution.
- [x] **SVC-08** Démarrage authentifié de PostgreSQL depuis la CLI (`frameforge services up postgresql`). Mot de passe aléatoire de 256 bits stocké via `ISecretStore`, transmis par `POSTGRES_PASSWORD_FILE` vers un fichier 0600 monté en lecture seule depuis un dossier 0700, écrasé puis supprimé après démarrage ; absent de `docker inspect`, des arguments et de l'environnement ; SCRAM imposé y compris en loopback ; données éphémères en tmpfs. Vérifié sur Docker réel (macOS) avec l'image épinglée 19.0 ; voir `docs/SERVICES.md`. L'écran Desktop ne pilote pas encore ce service (SVC-10).
- [x] **SVC-09** Démarrage authentifié de Redis OSS 7.2.17 depuis la CLI. Même transport : fichier de configuration `requirepass` 0600 monté en lecture seule puis supprimé ; `Config.Env`, `Args` et `Cmd` ne contiennent que le chemin du fichier ; `NOAUTH` vérifié au démarrage. Vérifié sur Docker réel (macOS). L'écran Desktop ne pilote pas encore ce service (SVC-10).
- [ ] **SVC-10** Écran Services : démarrer/arrêter PostgreSQL et Redis authentifiés (aujourd'hui seule la CLI les pilote) et fournir un moyen explicite de copier le mot de passe sans l'afficher ni le journaliser.

### Diagnostic
- [x] **DIAG-01** Outils absents ou en retard, dépendances et incompatibilités : le diagnostic local relève les outils absents, les plages incompatibles et les lacunes d'inventaire ; après confirmation distincte, `doctor versions --allow-network` et l'écran Diagnostic comparent .NET SDK, Node.js et npm à leurs sources officielles fixes (vérifié en réel le 10 décembre 2026) ; les avis OSV et mises à jour de paquets viennent de l'écran Dépendances, par paquet et avec consentement. Les gestionnaires fnm, uv et rustup ne sont pas comparés.
- [x] **DIAG-02** Commandes visibles et copiables avant action : l’écran présente l’exécutable et chaque argument séparément, avec une commande de copie par valeur ; aucune correction n’est lancée.
- [x] **DIAG-03** Correction unitaire et « Tout corriger » après confirmation explicite ; chaque commande est revérifiée contre le plan déclaré, et l’absence du SDK .NET reste une action manuelle.

### Modèles
- [x] **TPL-01** Stockage local des modèles (framework et modules) via `LocalProjectTemplateStore` partagé entre CLI et Desktop ; validation stricte des recettes/modules et écritures sans écrasement.
- [x] **TPL-02** Écran Modèles : enregistrer les choix actuels de l’assistant, utiliser, dupliquer avec un nouvel identifiant et supprimer après confirmation.
- [x] **TPL-03** Monter / Descendre : réordonner les modèles avec des commandes explicites ; l’ordre est conservé localement et survit au rechargement de la liste.
- [x] **TPL-04** Importer / exporter des modèles JSON validés via les sélecteurs natifs ; refuser les collisions sans écraser un fichier.

### Nouveau framework
- [x] **BLD-01** Brouillon d’identité Desktop : nom, description et langage, avec validation locale des champs ; aucun enregistrement, fichier ou ajout au catalogue.
- [x] **BLD-02** Liste de chemins relatifs dans le brouillon en mémoire uniquement : ajout, retrait, réordonnancement et validation portable (chemins absolus, traversée, segments vides/invalides, caractères non sûrs et doublons insensibles à la casse refusés).
- [x] **BLD-03** Éditeur de contenu par fichier, variables déclaratives `{{nom_variable}}` et aperçu en mémoire du contenu sélectionné ; identifiants invalides, marqueurs mal formés, variables non définies et aperçus hors limites signalés explicitement. Aucun script n’est exécuté et aucun fichier n’est écrit.
- [x] **BLD-04** Valider strictement et enregistrer/exporter un JSON de recette sans écrasement : choix explicite d’une base Web API, Avalonia ou React, métadonnées et fichiers texte déclaratifs avec variables. Les collisions avec les fichiers du générateur sont refusées ; l’intégration au catalogue reste BLD-05.
- [x] **BLD-05** Afficher les créations dans le catalogue, catégorie « Personnel » : actualisation après enregistrement, rechargement au démarrage, filtres, fiche et génération réelle avec variables non secrètes. La CLI résout également les recettes locales ; les préréglages restent limités aux recettes intégrées.

### Terminal, activité, documentation
- [x] **TERM-01** Terminal limité aux commandes de lecture FrameForge réelles, avec suggestions ; aucune commande de mutation ni shell.
- [x] **ACT-01** Journal d'activité réel en SQLite, relié aux générations Desktop ; événements typés sans noms, chemins, messages ni sorties.
- [x] **ACT-02** Écran filtrable, paginé et effaçable après confirmation.
- [x] **DOCV-01** Lecture hors ligne des fichiers `docs/` embarqués au build, comme texte Markdown.
- [x] **DOCV-02** Sommaire et recherche sans distinction de casse ni d’accents.

### Paramètres
- [x] **SET-01** Apparence : thème, densité compacte/confortable et navigation repliée, persistés et réellement appliqués ; styles issus des jetons.
- [x] **SET-02** Général : page d'ouverture et notifications persistées ; politique affichée : les confirmations des actions destructives restent obligatoires.
- [ ] **SET-03** Général : lancement à l’ouverture de session opt-in via XDG, LaunchAgent ou registre utilisateur Windows, sans remplacer de configuration étrangère ; barre système opt-in. Adaptateurs testés sans changer la configuration réelle ; effet à la prochaine session et rendu natif Windows/Linux non vérifiés.
- [x] **SET-04** Choix d’éditeur et terminal persistés et consommés depuis Projets ; applications/emplacements explicites, chemin validé et arguments séparés, sans shell. Adaptateurs testés ; ouvertures natives non vérifiées sur les trois systèmes.
- [x] **SET-05** Politiques effectives de réseau/versions/écritures expliquées, accès réel à Dépendances ; aucun réglage d’auto-vérification sans effet ni réseau automatique.
- [x] **SET-06** Instance auto-hébergée : URL, clé masquée/trousseau, test authentifié, synchronisation/annulation et déconnexion ; actions mutuellement exclusives et échecs de nettoyage explicites. Contrat réel serveur testé avec trousseau mémoire, interops natives non vérifiées.
- [x] **SET-07** Liste des raccourcis réellement disponibles, avec modificateur de la plateforme ; Cmd/Ctrl+virgule ouvre les paramètres.
- [x] **SET-08** Données : exporter la configuration sans historique privé/secret et sans écrasement ni lien symbolique ; effacer le journal après sa confirmation existante.
- [x] **SET-09** Choix conventionnel conforme au cahier des charges : français uniquement ; aucune traduction anglaise fictive n’est proposée.

## P2 — Design et accessibilité

- [x] **DSGN-01** Générer les ressources Avalonia depuis `tokens.json`, converties au chargement en clés typées avec alias historiques et variantes sombre, claire et contraste élevé.
- [x] **DSGN-02** Générer les variables CSS du site depuis les tokens embarqués, y compris les thèmes sombre, clair, contraste et styles typographiques, avec un test anti-dérive.
- [x] **DSGN-03** Inter et JetBrains Mono embarquées et réellement résolues dans le rendu ; OFL, provenance et empreintes documentées dans `FONTS.md`, familles de repli des jetons conservées.
- [x] **DSGN-04** Supprimer couleurs et dimensions codées en dur dans les vues ; les couleurs et valeurs numériques de mise en page de `MainWindow.axaml` et `Views/*.axaml` utilisent maintenant les ressources typées générées depuis les jetons.
- [x] **DSGN-05** Barre latérale réduite et mise en page correcte de 900 × 600 à 1440 × 900 : les 18 écrans sont rendus en Headless à 900×600, 1099×700, 1100×700, 1280×800 et 1440×900 (seuil de repli à 1100 px), sans débordement mesuré. Aucun rendu natif Windows/Linux.
- [ ] **DSGN-06** États vide, chargement, erreur et hors ligne sur chaque écran. Partiel : le contrôle réutilisable `StateNotice` (vide, chargement avec barre indéterminée, erreur, hors ligne) est branché sur les états réels d'Activité, Projets, Services, Outils, Terminal, Diagnostic et Dépendances (voir `docs/AVANCEMENT.md`). Reste : Accueil, Catalogue, Comparer, Fiche, Décrire, Assistant, Modèles, Brouillon, Documentation et Paramètres gardent leurs états sous forme de texte ou de cartes ad hoc (chargement synchrone ou état inexistant dans le ViewModel) ; leur harmonisation avec `StateNotice`, un état « chargement » du catalogue/documents (chargés avant l'affichage) et un état hors ligne sur l'assistant n'ont pas été faits ; aucun rendu natif Windows/Linux.
- [ ] **DSGN-07** Navigation clavier complète et noms accessibles.
- [x] **DSGN-08** Contrastes WCAG 2.2 AA vérifiés sur les paires réellement employées dans les trois thèmes, et réduction des animations : le mouvement applicatif (jetons de durée et de courbe, écran d'ouverture) est coupé par le réglage Accessibilité > « Réduire les animations », qui supprime aussi les transitions du thème, ou par la préférence système lue sur macOS uniquement. La taille du texte (100 à 150 %) est réglable.
- [x] **DSGN-09** Avalonia.Headless avec rendu Skia : 17 écrans/états × deux thèmes × deux tailles, 68 captures, erreurs de liaison, glyphes embarqués, raccourcis et régressions de mise en page. Ne remplace pas une vérification native.
- [x] **DSGN-10** Comparaison des 23 planches aux 18 écrans/états réels, sombre et clair (72 captures Headless) consignée dans `DESIGN-REVIEW.md`, variantes absentes et écarts explicites. Ce bilan n’est ni une équivalence parfaite ni une validation native (DSGN-11).
- [x] **DSGN-11** Rendu Windows et Linux : la CI exécute les tests Avalonia.Headless/Skia sur windows-latest et ubuntu-latest (18 écrans, cinq tailles, deux thèmes) et publie les captures (`ui-captures-*`) ; elles ont été comparées à macOS le 10 décembre 2026 (mise en page, polices embarquées, thèmes identiques, système affiché correctement dans la barre d'état). Ce rendu Headless ne couvre ni la décoration native des fenêtres, ni les sélecteurs de fichiers, ni la barre système.

## P2 — Serveur

- [x] **SRV-01** EF Core et SQLite, avec migrations et import transactionnel initial du catalogue et des recettes réels.
- [x] **SRV-02** PostgreSQL optionnel via Npgsql, migrations et verrou d’initialisation adaptés ; suite serveur entière (93 tests) exécutée contre PostgreSQL 19 réel isolé. SQLite reste le défaut.
- [x] **SRV-03** Commande locale `admin keys create|list|revoke` : secret aléatoire affiché une fois, seule son empreinte SHA-256 est stockée.
- [x] **SRV-04** Portées `read` / `write`, expiration et révocation contrôlées. `FrameForge__RequireApiKey=true` protège données et OpenAPI ; lecture publique conservée par défaut, santé publique. Toute mutation exige une clé `write`, même en lecture publique.
- [x] **SRV-05** Audit SQLite des commandes d’administration et des décisions d’authentification/autorisation, sans secret, en-tête ou corps de requête.
- [x] **SRV-06** Recettes persistées : lecture/publication, versions immuables, ETag/If-Match et retrait avec tombstone ; données seulement, aucune exécution.
- [x] **SRV-07** Modèles partagés stricts : lecture/publication/versionnement, références à des recettes existantes et modules validés.
- [x] **SRV-08** Synchronisation incrémentale bornée, curseur et borne supérieure cohérente, retraits inclus ; aucun transport de projet ou secret.
- [x] **SRV-09** OpenAPI générée depuis les routes et leurs schémas de réponse, vérifiée contre les routes effectivement exposées.
- [x] **SRV-10** Tests des droits, JSON strict, tailles, préconditions, concurrence, débit et absence d’exécution ; SQLite et PostgreSQL testés.
- [x] **SRV-11** Dockerfile serveur non-root, image réellement construite et démarrée localement.
- [x] **SRV-12** Deux profils explicites `deploy/compose.local.yml` et `deploy/compose.proxy.yml` plutôt qu’un Compose ambigu : volumes, TLS et proxy local vérifiés, aucun déploiement distant.
- [x] **SRV-13** Commandes administratives de sauvegarde/restauration SQLite : copie cohérente, intégrité, appartenance FrameForge, permissions et refus des collisions/liens testés, restauration Docker vérifiée ; PostgreSQL explicitement refusé par cet adaptateur.
- [x] **SRV-14** DTO serveur et transport client minimal indépendant conservés ; frontière `/api/v1` protégée par deux tests de contrat réels, sans dépendance client vers Server/EF. Extraction de Contracts à réévaluer si des clients publient ou si le protocole évolue ; décision actualisée dans `SERVER-API.md`.

## P2 — Site statique

- [x] **SITE-01** Compositeur : choix des modules réellement compatibles issus du catalogue, résolution des dépendances/conflits et ajout de `--with` à la commande affichée.
- [ ] **SITE-02** Prérequis par framework et par système ; commandes vérifiées pour chacun. **BLOQUÉ :** le site expose les prérequis déclarés dans le catalogue et les recettes, mais le contrat Core ne les décrit pas par système ; les commandes PowerShell/POSIX sont testées comme chaînes, pas exécutées sur Windows, macOS et Linux.
- [x] **SITE-03** Retirer les identifiants `react` codés en dur dans le script : lire les données de recette. Le générateur était déjà piloté par les métadonnées des recettes ; des tests empêchent le retour de l’identifiant dans le script ou les tests JavaScript.
- [x] **SITE-04** Fiches : cas d'usage, points forts, limites ; le générateur encode les contenus issus du catalogue et les tests incluent des valeurs HTML hostiles.
- [x] **SITE-05** Filtre par langage, combinable avec la recherche et la catégorie.
- [x] **SITE-06** Bascule clair / sombre manuelle, initialisée selon la préférence système ; le contraste élevé reste prioritaire.
- [x] **SITE-07** Lien GitHub depuis une constante unique du générateur de site.
- [x] **SITE-08** Logos FrameForge clair/sombre et favicon SVG intégrés aux ressources du site ; les fichiers sont copiés à la génération.
- [x] **SITE-09** Test Playwright Chromium : mise en page mobile, navigation clavier, liens locaux, état vide et absence de requêtes externes.

## P3 — Recettes et niveaux de support

- [x] **REC-01** FastAPI : génération déclarative sans processus ni réseau, dépendances directes exactes, environnement virtuel et HTTP réellement vérifiés sur macOS ; dépendances transitives non verrouillées.
- [x] **REC-02** Next.js : génération déclarative hors ligne, lanceur désactivant la télémétrie, installation npm confinée, compilation de production et HTTP réellement vérifiés sur macOS ; verrou produit à l’installation.
- [x] **REC-03** Tauri : interface HTML/CSS locale sans Node, versions Rust directes/transitives verrouillées ; compilations debug/release et test Rust réussis sur macOS ARM64. Lancement graphique et autres plateformes non vérifiés.
- [x] **REC-04** `FrameForge.Recipes.Tests` : six recettes générées/compilées/exercées réellement sur macOS ARM64, opt-in réseau explicite, profils et gabarits isolés sous `bin/`, deux régressions du lanceur npm Windows sans shell. Huit tests réussis ; interfaces graphiques et Windows/Linux natifs non vérifiés.
- [x] **REC-05** Les six recettes (ASP.NET Core, Avalonia, React, Next.js, FastAPI, Tauri) sont passées en `verified` : la CI les génère, les restaure, les compile et les exerce sur ubuntu-latest, macos-latest (arm64) et windows-latest (x64) — 8 tests réussis sur chaque système le 10 décembre 2026. Les architectures linux-arm64, osx-x64 et win-arm64 ne sont pas exécutées.
- [x] **REC-06** `new demo --template asp-net-core --with db,docker,tests` : génération, restauration, compilation, tests puis image Docker locale non-root vérifiés ; aucune connexion PostgreSQL externe.

## DSGN-DA — Direction artistique « Nuit d'atelier / Papier »

Source : `docs/DIRECTION-ARTISTIQUE.md`, `design/tokens.next.json`, `docs/design-maquettes/`. Étapes à exécuter après fusion des branches animations, lisibilité, connexion IA, assistant d'installation et paquets. Chaque étape est mesurable, se livre seule et garde build à 0 avertissement, `dotnet format --verify-no-changes` et les tests Headless (68+ captures, contrastes, noms d'accessibilité). Aucune dépendance NuGet ajoutée.

- [x] **DSGN-DA-01** Direction validée (palette « Nuit d'atelier / Papier » à braise unique, IBM Plex Sans, navigation à 11 entrées en trois groupes) : décision de mise en œuvre prise par le commanditaire du projet le 16 décembre 2026 sur la base des cinq maquettes. Réserve : il s'agit d'une décision de mandat, pas d'un test auprès d'utilisateurs extérieurs (voir DSGN-DA-09). Noms de groupes retenus : Travailler, Mon poste, Avancé.
- [x] **DSGN-DA-02** (fait ; métriques de ligne non jugées en capture) Polices : obtenir les `.ttf` IBM Plex Sans 400/500/600 depuis les versions publiées de https://github.com/IBM/plex (licence OFL jointe), les déposer sous `design/fonts/`, les référencer dans `FrameForge.Desktop.csproj` et `Design/`, mettre à jour `docs/FONTS.md` et `docs/DEPENDENCIES.md` avec empreintes. Ne pas installer le paquet npm `@ibm/plex-sans` (script de télémétrie). Tests : glyphes embarqués réellement résolus (y compris « œ »), repli Inter. Risque : crénage et métriques de ligne différents d'Inter, à revoir en capture.
- [x] **DSGN-DA-03** (fait ; ombre `flat` = absence de jeton, `float` à ombre unique ; alias historiques conservés jusqu'à DSGN-DA-07) Jetons : fusionner `tokens.next.json` dans `tokens.json` (neutres chauds, `sunken`, `border-subtle`, `select`, `link`, rayons 3/5/8/12, `flat`/`float`, suppression de `spectrum` et `ember`). Fichiers : `design/tokens.json`, `Design/TokenResources.cs`, `FrameForgeTheme.axaml`, générateur CSS du site et test anti-dérive. Tests : les 39 paires de contraste × 3 thèmes du fichier de propositions rejouées en test unitaire ; test de non-régression des alias. Risque : alias historiques utilisés dans les vues (DSGN-04), à conserver jusqu'à l'étape 07.
- [x] **DSGN-DA-04** (fait : bouton discret, panneau, ligne de registre, étiquette, champ en creux, accent des cases/interrupteurs/radios, règle graduée `RuleGauge` ; `StateNotice` déjà unifié et restylé en creux ; non appliqué aux vues existantes avant 05 à 08) Composants communs : bouton primaire/secondaire/discret, champ, case, interrupteur et radio aux couleurs de la marque, étiquette, ligne de registre, panneau, `StateNotice` unifié, règle graduée. Fichiers : `Controls/`, `Design/FrameForgeStyles.axaml`. Mesure : plus de bleu système dans les contrôles ; test de focus 3:1.
- [x] **DSGN-DA-05** (fait ; la sélection glissante animée est conservée, en fond au lieu d'un liseré ; le sélecteur de thème n'apparaît pas dans le rail replié ; Décrire, Comparer, Modèles, Nouveau framework, Outils et Diagnostic restent atteignables par des raccourcis d'en-tête et la palette de commandes jusqu'à DSGN-DA-06/07) Coquille : barre latérale à 11 entrées en 3 groupes, Paramètres et sélecteur de thème en pied, en-tête 44 px sans surtitre redondant, suppression de la pastille d'icône et du filet spectre. Fichiers : `MainWindow.axaml`, `ViewModels` de navigation. Tests : Tab atteint toutes les pages, raccourcis, repli à 1100 px, 5 tailles. Risque : conflit avec la branche animations (même fichier), à fusionner après elle.
- [x] **DSGN-DA-06** (fait ; limites : la barre de comparaison est dans le flux de la page, au-dessus de la liste, et non flottante ; le volet de détail du catalogue affiche usages et description, les prérequis réels du poste restent sur la fiche ; les captures aux 5 tailles sont rendues et inspectées, sans comparaison pixel à pixel avec les maquettes) Accueil (saisie « Décrire », reprise de projets en registre, état du poste avec règle graduée, démarrage en trois lignes), Catalogue (barre unique de recherche et filtres déroulants, jetons de filtre retirables, liste dense de 52 px, volet de détail, barre de comparaison ; Comparer est atteint depuis cette barre), Assistant (étapes verticales avec résumé et « Modifier », récapitulatif à droite). Tests Headless : captures aux 5 tailles par le test de rendu existant ; 8 lignes de catalogue visibles à 1440 × 900 ; aucun débordement du volet.
- [x] **DSGN-DA-07** (fait ; limites : la fusion est une section à quatre onglets Installer, Outils, Diagnostic, Dépendances, qui garde les pages et leurs ViewModels distincts et conserve l'entrée Dépendances dans la barre latérale ; les méthodes d'installation comparées sont celles de l'assistant d'installation déjà présent, restylé en registre ; la section Assistant IA reprend le ViewModel IA existant ; l'état hors ligne des consultations reste porté par les `StateNotice` existants) Préparer mon poste, Services en tableau avec actions dans la ligne Mailpit, Paramètres à navigation de sections (une section affichée à la fois) et lignes libellé/contrôle. Textes de sécurité à 12 px au minimum. Tests : confirmation obligatoire et annulation (tests existants de l'assistant d'installation), onglets de la section et section affichée des paramètres (Headless).
- [x] **DSGN-DA-08** (fait ; limites : chaque écran listé est testé sur un état réel atteignable (vide pour la plupart) ; chargement, erreur et hors ligne sont câblés sur les drapeaux réels des ViewModels mais ne sont pas tous rendus en test faute de moyen déterministe de les provoquer sans réseau ni processus ; le catalogue embarqué n'a pas d'état hors ligne ; le rendu Markdown existait déjà (`MarkdownText`, testé), la Documentation passe en deux colonnes sommaire et texte) États vide, chargement, erreur et hors ligne via `StateNotice` sur Accueil, Catalogue, Comparer, Fiche, Décrire, Assistant, Modèles, Brouillon, Documentation, Paramètres. Tests : `ScreenStatesTests`, un cas par écran.
- [ ] **DSGN-DA-09** (travail de revue fait : cartes, héros et grille de puces retirés, surtitre à 12 px, textes raccourcis, captures du README et documents actualisés ; la case reste ouverte car la note d'audit n'a pas été remesurée et aucun utilisateur extérieur n'a été observé) Revue finale : relire la grille de critères de la section 1 de la direction, comparer captures Headless aux maquettes, actualiser `DESIGN-REVIEW.md`, `AVANCEMENT.md` et les captures du README. Mesure : note moyenne d'audit passée de 4,9 à au moins 7,5 sur la même grille, deux utilisateurs extérieurs au projet observés sur « créer un projet » et « préparer mon poste » sans aide.

## P3 — CI, distribution et documentation

- [x] **CI-01** Ajouter `dotnet format --verify-no-changes` à la CI ; commande locale validée.
- [x] **CI-02** Exécuter les tests JavaScript du site en CI ; génération du site et sept tests JS validés localement.
- [x] **CI-03** Configurer la matrice Windows / macOS / Linux ; exécution distante non vérifiée, aucun push.
- [x] **CI-04** Workflow d’audit des dépendances et Dependabot configurés ; aucune exécution distante annoncée.
- [x] **CI-05** Workflow de génération du site configuré, sans publication.
- [x] **CI-06** Préparation manuelle des archives et sommes, sans tag, publication ni déploiement.
- [x] **CI-07** Matrice manuelle opt-in de génération/compilation/exercice des six recettes sur les trois systèmes, Python/Rust sélectionnés et prérequis Tauri Linux ; YAML validé localement, aucune exécution distante ni statut `verified` déduit.
- [x] **REL-01** Binaires autonomes pour les six RID : `dotnet publish --self-contained` de la CLI et du Desktop réussit pour linux-x64/arm64, osx-x64/arm64 et win-x64/arm64 (publication croisée depuis macOS arm64, 82 à 223 Mo) ; le workflow `prepare-release.yml` produit les mêmes artefacts temporaires. Seuls les binaires macOS arm64 ont été exécutés ; ni signature, ni notarisation, ni publication.
- [x] **REL-02** CLI empaquetée en outil .NET `frameforge`, paquet local produit et exécution vérifiée.
- [x] **REL-03** Sommes SHA-256 produites et vérifiées pour les archives autonomes CLI préparées ; régénérer les artefacts après tout changement de source.
- [x] **REL-04** Signature et notarisation documentées, non effectuées et conditionnées aux identités/certificats externes.
- [x] **REL-06** Installateurs : `.dmg` macOS, `.deb` Linux et installateur Windows (Inno Setup) construits, installés, exécutés (CLI) et désinstallés par la CI sur macOS arm64, Ubuntu x64 et Windows x64 ; non signés ni notariés (REL-04). Voir `DISTRIBUTION.md`.
- [x] **REL-05** Application empaquetée hors terminal : sur macOS arm64, la CLI autonome lancée avec `env -i PATH=/usr/bin:/bin` retrouve .NET, Node.js, npm, Python et Git, et le Desktop autonome démarre et reste actif dans le même environnement. Non vérifié sous Windows et Linux.
- [x] **DOC-01** Architecture, flux et responsabilités, avec limites réelles de génération, stockage et accès serveur.
- [x] **DOC-02** Guide de développement avec commandes, architecture, données locales, sécurité et limites de vérification.
- [x] **DOC-03** Guide d'écriture et de validation des recettes v1, fichiers déclaratifs, variables et blocages explicites.
- [x] **DOC-04** Guide CLI confronté aux commandes réelles, avec résolution personnelle et limites de saisie.
- [x] **DOC-05** Hébergement, profils TLS locaux/proxy, limites PostgreSQL et procédures de sauvegarde/restauration réelles documentés dans `HOSTING.md`.
- [x] **DOC-06** README : installation, démarrage en cinq minutes, captures réelles.
- [x] **DOC-07** `CHANGELOG.md` mis à jour avec les fonctionnalités intégrées et limites de publication.
- [x] **DOC-08** Formulaires français de bug/demande fonctionnelle et modèle de Pull Request.
- [x] **DOC-09** Inventaire traçable des graphes NuGet, polices, SVG et ressources dans `DEPENDENCIES.md` ; dépendances des projets générés et outils distingués. Outillage Debug sans licence déclarée retiré. Notices transitives/provenance graphique et variantes de distribution restent des exceptions explicites à lever avant toute redistribution.
- [x] **AI-01** Catalogue fermé de fournisseurs d'IA (local, clé d'API) avec politique d'éditeur, source officielle et date de vérification ; voies d'abonnement refusées et expliquées (ADR 0003).
- [x] **AI-02** Adaptateurs HTTP (compatible OpenAI et Anthropic Messages), hôte épinglé, sans redirection, réponse bornée ; vérifiés sur un vrai serveur loopback et sur Ollama local.
- [x] **AI-03** Clé dans le trousseau natif, consentement par fournisseur distant, aperçu exact avant envoi, journal local sans clé.
- [x] **AI-04** Suggestions validées contre le catalogue local (hors schéma rejeté, identifiants inventés écartés).
- [x] **AI-05** CLI `ai providers|status|connect|test|disconnect|log` et `describe --ai`.
- [x] **AI-06** Paramètres « Intelligence artificielle » et bouton « Affiner avec l'IA » dans Décrire (visible seulement si configurée).
- [ ] **AI-07** Fournisseurs distants (OpenAI, Anthropic, Gemini) non éprouvés avec une vraie clé : seuls les adaptateurs simulés sont testés.
- [ ] **AI-08** Voie « abonnement » : volontairement non implémentée tant qu'aucun éditeur ne l'autorise explicitement aux applications tierces.

## Installation assistée des outils (SETUP)

Décision : [ADR 0004](adr/0004-installation-assistee-des-outils.md). Tout est facultatif et refusable.

- [x] **SETUP-01** Matrice déclarative `catalog/toolchains/toolchains.json` et schéma : 23 outils, 3 systèmes, méthodes classées (paquet officiel, gestionnaire de versions, installeur officiel, manuel), validation stricte (HTTPS, hôtes officiels, empreintes SHA-256, aucune interpolation).
- [x] **SETUP-02** Moteur d'installation : plan, confirmation, consentement réseau distinct, `--dry-run`, sortie bornée, annulation, délai, journal local, liste blanche de vecteurs, vérification après installation.
- [x] **SETUP-03** Édition de profil shell avec diff exact, sauvegarde sans écrasement et refus des liens symboliques.
- [x] **SETUP-04** CLI `frameforge setup` (analyse, `plan`, `install`, `skip`, `unskip`, `reset`).
- [x] **SETUP-05** Assistant bureau « Préparer mon poste » en quatre étapes, lancé au premier démarrage sans retarder la fenêtre principale, rejouable depuis le menu, l'Accueil et le Diagnostic.
- [x] **SETUP-06** Refus mémorisés par outil, conséquences calculées depuis les recettes réelles, recettes concernées visibles mais désactivées avec lien vers l'assistant.
- [ ] **SETUP-07** Essais réels des méthodes Homebrew, winget, Corepack, fnm, uv, rustup et dotnet-install : seul nvm (script épinglé) a été exécuté, dans un dossier temporaire ; winget n'a pas pu être essayé sur macOS.
- [ ] **SETUP-08** Renouvellement automatisé des versions et empreintes épinglées (aujourd'hui revérification manuelle documentée) ; méthodes `apt`/`dnf`/Docker uniquement documentées.
- [ ] **SETUP-09** Page de fin d'installateur (pkg/MSI/deb) qui propose l'assistant : non faite, l'application le propose au premier démarrage.

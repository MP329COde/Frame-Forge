# Plan de réalisation FrameForge

Mis à jour le 8 décembre 2026. Ce backlog complète `docs/AVANCEMENT.md` : ce dernier décrit l'état livré, ce fichier les travaux à faire. Les cases ne passent à `[x]` qu'après intégration et validation. Trois agents ont comparé le cahier des charges, le dépôt et les maquettes ; les écarts ci-dessous reflètent cet inventaire.

## Livré récemment

- Shell Desktop, navigation, thèmes, palette clavier, comparaison et préférences locales.
- Historique des projets générés, tri, vues grille/liste et pagination du catalogue Desktop.
- Journal réel stdout/stderr, progression indéterminée et annulation de génération.
- Vue Projets alimentée par un historique SQLite, migration unique de l'ancien historique JSON, recherche, filtre, réutilisation de configuration et retrait sans suppression des fichiers.
- Ressources de thème Avalonia enrichies avec les couleurs sémantiques et dimensions typographiques du design system ; tests des variantes.
- Résolution Core des dépendances de modules (fermeture transitive, conflits, cycles, compatibilité), sans exécution des opérations.
- Tri A–Z/Z–A du site statique.

## Comparaison avec la démo et la maquette

Références vérifiées : `instruction.txt` (exigences fonctionnelles), `FrameForge desktop-project/canvas.json` (23 artboards, dont clair/sombre et Windows/Linux), `Main.dc.html` (coquille interactive et accueil) et les artboards dédiés. La démo est une référence visuelle/comportementale, pas une source de données : elle affiche explicitement « Données d'exemple ». Reproduire sa hiérarchie et ses interactions avec des données réelles ; ne pas recopier ses faux statuts, compteurs ou actions.

- **Coquille :** la maquette regroupe la navigation en Créer, Gérer et Système, avec logo, recherche d'actions, palette, thèmes, barre d'état et navigation précédent/suivant. L'application a surtout Créer/Explorer et une carte « Mode local » sous Profil ; plusieurs raccourcis et visuels utilisent des caractères Unicode à la place des icônes Lucide. Reproduire la hiérarchie, les vrais liens et les éléments de marque, sans afficher de destinations inactives.
- **Accueil :** la démo présente saisie rapide, compteurs, projets récents avec branche/état/heure et ouverture, démarrage rapide, aperçu du diagnostic, favoris et checklist. L'accueil actuel a saisie/analyse, trois compteurs, modèles disponibles, prise en main et historique de génération avec réutilisation de configuration ; il ne possède ni bibliothèque de projets, ni favoris en tuiles, ni diagnostic réel sur l'accueil.
- **Projets :** l'artboard contient recherche, liste/sélection, chemin et branche, ouverture éditeur, dépendances, retrait et onglets de détail. L'application a maintenant une première page basée sur l'historique SQLite, avec recherche, filtre de modèle, sélection, date, réutilisation et retrait de l'historique sans suppression des fichiers. Restent l'ajout de dossiers existants, scripts, variables masquées, Git, éditeur/dépendances et onglets opérationnels ; aucune donnée d'exemple n'est affichée.
- **Fiche et création :** la fiche actuelle a description, commande, support et actions, mais pas toutes les forces/limites, documentation et recettes structurées. Le nouvel assistant regroupe encore nom/dossier, framework et aperçu dans une seule vue ; il ne suit pas les quatre étapes maquette (framework, modules, configuration, plan/génération).
- **Gestion/système :** les artboards Dépendances, Outils, Services, Terminal, Activité, Paramètres, Modèles, Créateur, Documentation et Diagnostic décrivent des filtres, sélections et états interactifs. Ils ne sont pas des écrans opérationnels aujourd'hui ; chaque action doit être connectée à une source locale ou rester explicitement indisponible.
- **Design system :** le prototype fournit tokens complets, Inter/JetBrains Mono et icônes vectorielles ; les ressources Avalonia couvrent désormais les couleurs sémantiques et les dimensions/typographies principales en sombre, clair et contraste. JetBrains Mono n'est pas embarquée, les ressources ne sont pas générées directement depuis le JSON et plusieurs vues codent encore couleurs/dimensions en dur. Les icônes/logo et états doivent encore être alignés ; le thème système doit rester vérifié.

**Critère de comparaison :** vérifier chaque artboard livré à 1440 × 900 et au minimum 900 × 600, sombre/clair, clavier et états vide/chargement/erreur ; comparer une capture réelle de l'application à la référence, sans échantillons statiques.

## Priorité 0 — rendre les recettes et modules exécutables de bout en bout

- [ ] **CORE-1 — Format de recette versionné** : `catalog/recipes/` et `catalog/modules/` sont absents ; le planificateur encode les trois recettes directement dans `src/FrameForge.Core/ProjectGenerationPlan.cs`. Définir schéma, données et chargeur strict pour frameworks, outils, variables, modules, gabarits et opérations autorisées ; rejeter versions inconnues, champs invalides et chemins traversants. Ajouter des tests de recettes et validation catalogue/recettes en CI.
- [ ] **CORE-2 — Plan complet** : intégrer les recettes et `ModuleDependencyResolver` au planificateur ; exposer dépendances ajoutées et raisons, commandes/arguments, fichiers, paquets, prérequis, consentements réseau et risques. Un plan invalide ne doit jamais être exécutable.
- [ ] **CORE-3 — Opérations sûres** : le modèle ne déclare actuellement que références de paquet et valeurs de configuration, et le moteur ne les exécute pas. Ajouter les opérations autorisées manquantes (copie de gabarit, fichier structuré, Git) puis les exécuter dans le staging transactionnel, sans shell arbitraire. Tester traversée, liens symboliques, écrasement, arguments hostiles, annulation et nettoyage.
- [ ] **CORE-4 — Manifestes et recettes réelles** : le manifeste actuel déclare un tableau de modules vide et une version fixe ; lier version de recette, modules et variables non secrètes à `frameforge.json`. Convertir progressivement les trois générations `experimental` en recettes sans les promouvoir sans preuves multiplateformes.
- [ ] **CORE-5 — Catalogue de frameworks complet** : compléter schéma, modèle et fiches avec cas d'usage, forces, limites, commande officielle clairement distincte de la génération et recettes associées ; vérifier les valeurs ou conserver `reference`.

**Dépendance :** CORE-1 → CORE-2 → CORE-3/CORE-4. Le bureau et la CLI ne doivent afficher une option de module comme générable qu'une fois son opération réellement planifiée et exécutée.

## Priorité 1 — terminer la première version utile

- [ ] **CLI-1 — Recettes** : `template list|save|export|import`, réutilisant le schéma et le stockage local ; import strict, export déterministe et tests de round-trip.
- [ ] **CLI-2 — Projets** : `project list|add|remove|run`, scripts autorisés issus d'un manifeste validé, aucune commande shell arbitraire. Historique local et tests sur projets temporaires.
- [ ] **CLI-3 — Diagnostic** : compléter `doctor` selon les prérequis effectivement utilisés par les recettes ; `--fix` séparé de l'inspection, `--dry-run`, confirmation explicite, aucun outil installé silencieusement.
- [ ] **CLI-4 — Contrat CLI** : codes de sortie, `--json` pour lectures, complétions shell, `NO_COLOR`, mode non interactif et validation des commandes affichées.
- [ ] **CLI-5 — Suites et commandes restantes** : créer `FrameForge.Cli.Tests`; implémenter `deps`, `tools`, `services`, `instance` et `config` seulement avec leurs services réels, puis couvrir options, codes de sortie, erreurs et `--dry-run`. Ne pas exposer de commandes simulées.
- [ ] **DESKTOP-1 — Assistant en quatre étapes** : framework, modules résolus avec leurs dépendances, configuration, plan puis génération ; l'écran doit partager le même planificateur et moteur que la CLI. Les opérations longues gardent journal réel, annulation et états erreur/succès.
- [ ] **DESKTOP-2 — Projets locaux** : l'historique SQLite des dix générations récentes est migré une fois depuis l'ancien JSON ; recherche, filtre, réutilisation et retrait sans suppression des fichiers sont livrés. Ajouter dossiers existants, scripts, variables masquées, état Git, ouverture éditeur/dépendances et activité réelle.
- [ ] **DESKTOP-3 — Écrans outils et maintenance** : diagnostic, dépendances NuGet/npm/pip/uv/Cargo, outils et services Docker/Podman ; afficher les commandes et risques avant toute action, sans faux états ni installation implicite.
- [ ] **DESKTOP-4 — Écrans de conception** : aperçu latéral de fiche, éditeur/validation/export de recettes, modèles, activité filtrable, documentation hors ligne et paramètres persistés. Ne pas ajouter d'écran sans action opérationnelle.
- [ ] **DESKTOP-5 — Navigation et accueil fidèles** : remplacer la carte Profil par la navigation Créer/Gérer/Système prévue, ajouter les vues uniquement quand leur action est prête, puis compléter l'accueil (favoris, démarrage rapide et diagnostic calculés depuis l'état réel). Remplacer les caractères décoratifs par des icônes accessibles.
- [ ] **DESKTOP-6 — États et responsive** : seules sept vues sont opérationnelles (Accueil, Décrire, Catalogue, Comparer, Fiche, Nouveau projet, Projets). Définir états vide/chargement/erreur/hors ligne pour chaque vue, retour en haut lors d'une navigation, navigation clavier et réduction de barre latérale sous 760 px ; supprimer les entrées qui suggèrent des capacités absentes.

**Dépendances :** CLI-1 et DESKTOP-1 dépendent de CORE-1 à CORE-3. DESKTOP-2 peut avancer indépendamment du moteur de recettes.

## Priorité 2 — compléter le serveur, le site et l'ergonomie

- [ ] **SERVER-1 — Persistance** : EF Core, SQLite par défaut et option PostgreSQL, migrations et tests d'intégration. Le serveur ne doit jamais exécuter une recette.
- [ ] **SERVER-2 — Accès** : commande d'administration pour clés aléatoires affichées une fois, hachage au repos, portées `read`/`write`, expiration/révocation, contrôle d'accès et audit sans secret.
- [ ] **SERVER-3 — Publication/synchronisation** : routes versionnées pour recettes/modèles, validation stricte, versions et synchronisation incrémentale ; tests droits, taille, débit et refus d'exécution.
- [ ] **SERVER-4 — Hébergement** : Dockerfile non-root, Compose, volumes, configuration sans secret intégré, proxy documenté et procédures de sauvegarde/restauration testées.
- [ ] **SITE-1 — Compositeur complet** : le compositeur actuel choisit système, framework, nom et dossier, mais pas les outils/modules ; vérifier que chaque commande affichée existe pour le système choisi, afficher les prérequis et laisser les fiches `reference` avec leur seule commande officielle. Centraliser l'URL GitHub.
- [ ] **SITE-2 — Qualité navigateur** : les tests actuels couvrent HTML et tri JavaScript, pas un navigateur réel. Vérifier responsive, clair/sombre, clavier, accessibilité, liens, état vide, confidentialité locale et absence de ressource externe obligatoire.

## Priorité 3 — qualité de livraison et projet open source

- [ ] **CI-1 — Pipelines distincts** : build/tests, format/analyse, sécurité/dépendances et génération du site ; permissions minimales et actions tierces épinglées.
- [ ] **CI-2 — Matrice multiplateforme** : Windows/macOS/Linux pour build, tests et génération des recettes ; seules les recettes validées sur les trois systèmes peuvent passer à `verified`.
- [ ] **RELEASE-1 — Préparation** : publier des artefacts autonomes pour les six RID demandés et la CLI en outil .NET ; sommes SHA-256, documentation signature/notarisation. Aucun déclenchement ou publication sans demande explicite.
- [ ] **DOCS-1 — Guides opérationnels** : les fichiers open source `CONTRIBUTING.md`, `SECURITY.md`, `CHANGELOG.md` et `CODE_OF_CONDUCT.md` existent ; compléter les guides d'architecture/flux, recettes, hébergement, sauvegarde/restauration, distribution et signature, après stabilisation des API. Vérifier les commandes et exemples.
- [ ] **STRUCTURE-1 — Projets manquants** : évaluer la nécessité de `FrameForge.Contracts`, `FrameForge.Cli.Tests` et `FrameForge.Recipes.Tests` (absents) ; n'ajouter les projets que s'ils apportent des contrats ou tests partagés réels.
- [ ] **DESIGN-1 — Fidélité et accessibilité** : générer les ressources Avalonia/CSS depuis `tokens.json`, embarquer les polices et logos fournis, utiliser les icônes vectorielles du système visuel, vérifier navigation clavier et WCAG 2.2 AA, comparer les vues aux références sur plateformes cibles et ne documenter que des captures réellement produites.

## Ordre et délégation

Les agents travaillent sur des lots bornés, un livrable par agent, avec chemins exclusifs, tests ciblés et aucun commit ni push. Les lots dépendants ne partent qu'après validation de leur prérequis. Après chaque vague, l'intégration principale vérifie les changements, exécute les tests pertinents, met à jour ce plan et `docs/AVANCEMENT.md`, puis délègue la prochaine tâche prête. La boucle s'arrête à la fin de chaque tâche et reprend au prochain lot ; aucune tâche ne tourne sans limite.

**Ordre de délégation :** la première tranche DESKTOP-2 et les ressources visuelles de thème sont intégrées. Prioriser CORE-1, puis les améliorations de bibliothèque/Activité Projets et le shell/design restant dans des lots séparés. DESKTOP-1 attend CORE-2/CORE-3, et les commandes dépendant des recettes attendent CORE-1.

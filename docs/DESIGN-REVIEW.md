# Revue comparative Desktop

## Méthode et portée

Comparaison visuelle des 23 PNG de `demo-captures`, issus des maquettes `FrameForge desktop-project/*.dc.html`, avec les 18 états réellement rendus par Avalonia Headless à 900 × 600 et 1440 × 900, en sombre et en clair (72 PNG par exécution, dans `tests/FrameForge.Desktop.Tests/bin/Debug/net10.0/ui-captures/`). Les dossiers sont nommés selon le thème et les dimensions. Les captures initiales datent du 9 décembre 2026 à 16:04 UTC ; les corrections ont également été rendues à nouveau. Les planches sont des exemples peuplés : leurs nombres, activités, versions et services ne constituent pas des données réelles.

Les planches ne fournissent pas toutes un équivalent clair et sombre ; pour les autres, la comparaison inter-thèmes porte sur les deux rendus réels, pas sur une planche inventée. Les captures ne couvrent que les premiers écrans et états préparés par le test, non tous les résultats d'interaction ni les zones sous le pli.

## Comparaison des 23 planches

| Planche | Correspondance réelle et différence observée |
|---|---|
| Main | Accueil sombre : même bandeau de description et quatre indicateurs ; diagnostic et prise en main remplacent les projets/services fictifs. |
| AccueilClair | Accueil clair : même structure générale ; historique vide et valeurs réellement connues, sans les cartes d'exemple. |
| Linux | Accueil clair Headless sur macOS : composition comparable, mais aucune validation native Linux ni de sa décoration de fenêtre. |
| Windows | Accueil sombre Headless sur macOS : composition comparable, mais aucune validation native Windows ni de sa décoration de fenêtre. |
| Activite | Activité : filtre et pagination réels, état vide au lieu des événements d'exemple ; disposition différente. |
| Catalogue | Catalogue sombre : filtres et cartes réels ; davantage de filtres et trois colonnes plutôt que quatre sur le rendu large. |
| CatalogueClair | Même constat en clair ; les filtres prennent plusieurs lignes, particulièrement à 900 px. |
| Comparer | Deux fiches réelles, avec davantage de texte ; la grille utilise désormais deux colonnes pour deux éléments au lieu de réserver une troisième colonne vide. |
| Createur | Brouillon de framework : formulaire et validation déclarative réels, disposition verticale plutôt que l'éditeur de fichiers peuplé de la planche. |
| Decrire | Champ et exemples comparables ; proposition vide avant analyse, sans résultat inventé. |
| DecrireClair | Même état initial en clair ; la présentation reste plus verticale et l'action est en dessous. |
| Dependances | Aucun projet choisi dans la capture initiale ; inventaire local explicite au lieu des mises à jour d'exemple. Une sélection peuplée est également exercée avec un nom long. |
| Diagnostic | Diagnostic non exécuté dans la capture réelle ; aucun constat ou correctif fictif. |
| Documentation | Documentation embarquée et recherche réelles ; sommaire et texte sous forme de sélecteurs plutôt que les deux panneaux de la planche. |
| Fiche | Fiche ASP.NET Core réelle : usages, points forts et limites présents ; sections et prérequis organisés différemment. |
| Modeles | Aucun modèle enregistré dans la capture initiale ; formulaire et import réels. Les actions d'un modèle réellement enregistré reviennent désormais à la ligne. |
| Nouveau | Assistant réel avec quatre étapes et choix de recette ; projet et framework côte à côte plutôt que grille de la planche. |
| Outils | Gestion et diagnostic locaux réels, initialement non exécutés ; pas de grille de versions inventées. |
| Parametres | Paramètres réels en sections verticales plutôt qu'onglets latéraux. |
| ParametresClair | Même structure réelle en clair, différente des onglets de la planche. |
| Projets | Historique réel vide : filtres et ajout de dossier visibles, pas de projets ni de scripts factices. Le chargement et l'erreur ne sont plus présentés comme une liste vide. |
| Services | Écran réel accessible depuis Gérer et la palette : trois cartes verticales PostgreSQL, Redis et Mailpit au lieu de six cartes d'exemple en grille. Seul Mailpit est pilotable ; ses actions sont sous la liste et passent sous le pli à 900 × 600. Les captures utilisent un inventaire isolé explicitement non vérifié, sans consultation de Docker. |
| Terminal | Terminal réel de commandes de lecture, avec exemples et état prêt ; pas de shell système ni sortie fictive de la planche. |

Le catalogue Personnel est un état réel supplémentaire sans planche distincte. À 900 × 600, la navigation et le contenu défilent verticalement ; les filtres du catalogue repoussent les cartes sous le pli. La comparaison visuelle ne démontre pas à elle seule l'absence de débordement dans tous les états.

## Mise à jour DSGN-DA-09

Les lignes de la comparaison ci-dessus décrivent l'état avant la refonte. Depuis DSGN-DA-06 à 09 : le Catalogue est une liste dense de 52 px avec volet de détail et barre de comparaison (plus de cartes ni de grille), l'Assistant est en étapes verticales avec récapitulatif, Paramètres a une navigation de sections, Services est un tableau, Outils, Diagnostic et Dépendances sont des onglets de « Préparer mon poste », et la Documentation affiche sommaire et texte Markdown rendu en deux colonnes. Les états vide, chargement, erreur et hors ligne passent par `StateNotice` ; `ScreenStatesTests` vérifie un état réel par écran de la matrice DSGN-06 (surtout l'état vide, les autres états étant liés aux drapeaux réels mais non provoquables en Headless sans réseau ni processus). Limites inchangées : captures Headless macOS seulement, aucune comparaison au pixel, note d'audit non remesurée, aucun essai avec des utilisateurs extérieurs.

## Corrections et statut des cases

- **DSGN-05 — partielle** : icônes repliées recentrées ; grille de comparaison répartie selon le nombre de fiches ; pagination du catalogue limitée à sept boutons avec accès aux première et dernière pages. Les actions des modèles, fichiers du brouillon et recommandations s'enroulent au lieu de comprimer leur contenu. Deux tailles extrêmes sont testées avec notamment chemins et noms longs, détails de projet et de dépendance peuplés ; les cartes et leurs actions mesurées restent dans le contenu. Grossissements, tailles intermédiaires et tous les contenus ne sont pas exhaustivement vérifiés.
- **DSGN-06 — partielle** : ni journal ni historique de projets ne prétendent être vides avant une lecture réussie ou après une erreur ; l'accueil distingue historique inconnu et zéro projet. Stockage de modèles absent ou en erreur signalé au lieu d'un faux état vide. L'accueil résume uniquement les dépendances vérifiées du projet sélectionné, indique les inconnues et l'inventaire potentiellement incomplet ; sans vérification le compteur reste inconnu. Le nombre de conteneurs du profil concerne Mailpit uniquement et reste inconnu avant une lecture locale réussie ou en cas d'erreur ; sa vérification est explicite. Tests de lecture différée, succès et erreur ; tous les états vide, chargement, erreur et hors ligne ne sont pas vérifiés sur chaque écran.
- **DSGN-07 — partielle** : les noms d'automatisation des boutons, champs, sélecteurs et cases visibles des 18 états initiaux, y compris Paramètres et Dépendances, et leur capacité à prendre le focus quand ils sont activés sont vérifiés en Headless aux deux tailles. Tab atteint les 16 pages du menu et Espace les active ; raccourcis, restitution du focus après palette et sélection d'une dépendance par Espace/flèche sont exercés. Le consentement réseau expose aussi les données transmises ; des changements de statut sont annoncés. Les autres états dynamiques, l'ordre complet de tabulation, les dialogues et les lecteurs d'écran ne sont pas audités exhaustivement.
- **DSGN-08 — partielle** : texte et icône de navigation active utilisent la couleur de texte de marque ; champs, listes déroulantes et éléments de liste au focus ont un contour explicite. Tests des paires réellement employées sur surfaces, boutons et toasts (texte ≥ 4,5:1, focus et bordure ≥ 3:1) dans les trois thèmes. Les marques de frameworks utilisent désormais un texte blanc lisible sur les couleurs réelles du catalogue dans chaque thème. Les deux indicateurs indéterminés propres aux vues ont été remplacés par des états textuels ; un test cantonne désormais les transitions et animations à `Design/FrameForgeMotion.axaml` (durées et courbes issues des jetons, aucune boucle, tous les sélecteurs sous `Window:not(.reduce-motion)`) et interdit la progression indéterminée dans le markup. La préférence système de réduction des animations est lue sur macOS seulement (voir AVANCEMENT.md) ; les animations internes du thème Avalonia sont coupées par le réglage mais leur rendu n'est pas vérifié.
- **DSGN-10 — comparaison Headless réalisée** : les 23 planches ont été confrontées aux captures réelles disponibles, en tenant compte des variantes et des états absents. Aucune équivalence visuelle complète ni rendu natif multiplateforme n'est revendiqué.

Le compteur Système indique six pages ; le sélecteur Apparence n'est pas une page. Les icônes de navigation ont été différenciées ; les logos SVG des thèmes clair et sombre sont vérifiés par un test de pixels réellement rendus. Les exemples visuels de services, dépendances et projets ne sont pas reproduits comme des faits.

## Matrice automatisable des 18 états

Chaque ligne bénéficie du rendu initial Headless, des noms des contrôles alors visibles et de la prise de focus aux deux tailles. Les résultats de logique ci-dessous sont des tests de ViewModel, sauf mention contraire ; ils ne prouvent pas le rendu de chaque variante dynamique. « N/A » indique seulement l'absence de l'opération précisée, pas l'absence générale de risques.

| État | Couvert en plus de l'état initial | N/A / non vérifié |
|---|---|---|
| Accueil | Compteurs vérifiés/inconnus et notifications ; historique et diagnostic. | Autres contenus peuplés non mesurés. |
| Projets | Lecture vide/erreur, filtres et sélection ; détail à nom long mesuré en Headless. | Sélecteurs et ouvertures natifs non vérifiés. |
| Dépendances | Inventaire local, erreur, sélection et consultation avec consentement ; détail long et clavier de liste en Headless. | Lecture d'écran réelle non vérifiée. |
| Outils | Confirmation, échec et annulation simulés au niveau ViewModel. | Tous les résultats et sorties longs non rendus. |
| Diagnostic | Constats et erreurs de sélection au niveau ViewModel. | Tous les résultats longs non rendus. |
| Décrire | Analyse réelle et recommandations ; actions mesurées en Headless. | N/A : consultation distante dans l'analyse locale. |
| Modèles | Stockage vide/erreur et opérations de modèle ; actions d'un modèle long mesurées. | Import/export par sélecteur natif non vérifié. |
| Brouillon | Validation, aperçu et erreurs ; chemin long et actions mesurés. | Tous les contenus maximaux non rendus. |
| Comparer | Deux fiches et colonnes en Headless ; sélection et navigation en ViewModel. | Trois fiches et textes extrêmes non mesurés ici. |
| Assistant | Première étape rendue ; étapes et validation exercées en ViewModel. | Autres étapes et dialogues natifs non audités en Headless. |
| Fiche | Fiche réelle rendue ; détails et actions exercés en ViewModel. | Tous les frameworks et résultats des prérequis non rendus. |
| Catalogue | Filtres et favoris réels rendus ; recherche, pagination et tri en ViewModel. | Toutes les combinaisons de filtres non rendues. |
| Personnel | Recette locale isolée rendue ; sauvegarde et erreur en ViewModel. | Tous les contenus personnels longs non rendus. |
| Documentation | Document embarqué rendu ; recherche et sommaire en ViewModel. | N/A : accès réseau pour la documentation embarquée. |
| Terminal | État prêt rendu ; commandes de lecture et erreurs en ViewModel. | Sorties longues et toutes les commandes non rendues. |
| Activité | État initial rendu ; lecture vide/erreur et pagination en ViewModel. | Journal peuplé et confirmation native non rendus. |
| Paramètres | Champs nommés, cartes mesurées ; préférences et erreurs en ViewModel. | Trousseau et sélecteur natifs non vérifiés. |
| Services | Catalogue isolé non vérifié rendu ; confirmation et erreur en ViewModel. | Inventaire réel et dialogues natifs non rendus dans cette matrice. |

Partout : captures sans zoom, état initial et contenus représentatifs seulement ; aucune vérification de lecteur d'écran, décoration de fenêtre native, Windows ou Linux. Les tests de contraste ne couvrent pas les états désactivés ni toutes les combinaisons du thème Avalonia. Le mouvement est contrôlé par structure (styles chargés, désactivation par le réglage), pas par observation : la fluidité réelle n'a pas été jugée.

## Validation et limites

- `dotnet build FrameForge.sln --no-restore` : réussi sans avertissement.
- `dotnet test tests/FrameForge.Desktop.Tests/FrameForge.Desktop.Tests.csproj --no-restore` : 249 réussis, aucun échec ni test ignoré. La validation intégrée précédente comptait 1 033 tests, dont 232 Desktop, avec recettes, PostgreSQL et Mailpit réels ; ces smokes ne sont pas répétés ici.
- `dotnet format FrameForge.sln --verify-no-changes --no-restore` et `git diff --check` : réussis.
- Course de consultation corrigée : le changement de sélection, de projet ou d'inventaire annule la requête et rend son résultat obsolète ; les tests couvrent aussi la sélection vide et le retour à l'entrée initiale. La collection observée par l'accueil reste conservée.
- Rendu Skia Headless et saisie synthétique seulement, sur macOS ; aucune capture du bureau partagé, modification TCC ou configuration native. Les sélecteurs natifs, fenêtres natives, lecteurs d'écran et plateformes Windows/Linux n'ont pas été vérifiés.

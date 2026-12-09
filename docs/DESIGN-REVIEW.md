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
| Dependances | Aucun projet choisi dans la capture réelle ; inventaire local explicite au lieu des mises à jour d'exemple. Vue hors périmètre de modification. |
| Diagnostic | Diagnostic non exécuté dans la capture réelle ; aucun constat ou correctif fictif. |
| Documentation | Documentation embarquée et recherche réelles ; sommaire et texte sous forme de sélecteurs plutôt que les deux panneaux de la planche. |
| Fiche | Fiche ASP.NET Core réelle : usages, points forts et limites présents ; sections et prérequis organisés différemment. |
| Modeles | Aucun modèle enregistré dans la capture initiale ; formulaire et import réels. Les actions d'un modèle réellement enregistré reviennent désormais à la ligne. |
| Nouveau | Assistant réel avec quatre étapes et choix de recette ; projet et framework côte à côte plutôt que grille de la planche. |
| Outils | Gestion et diagnostic locaux réels, initialement non exécutés ; pas de grille de versions inventées. |
| Parametres | Paramètres réels en sections verticales plutôt qu'onglets latéraux ; vue hors périmètre de modification. |
| ParametresClair | Même structure réelle en clair, différente des onglets de la planche ; vue hors périmètre. |
| Projets | Historique réel vide : filtres et ajout de dossier visibles, pas de projets ni de scripts factices. Le chargement et l'erreur ne sont plus présentés comme une liste vide. |
| Services | Écran réel accessible depuis Gérer et la palette : trois cartes verticales PostgreSQL, Redis et Mailpit au lieu de six cartes d'exemple en grille. Seul Mailpit est pilotable ; ses actions sont sous la liste et passent sous le pli à 900 × 600. Les captures utilisent un inventaire isolé explicitement non vérifié, sans consultation de Docker. |
| Terminal | Terminal réel de commandes de lecture, avec exemples et état prêt ; pas de shell système ni sortie fictive de la planche. |

Le catalogue Personnel est un état réel supplémentaire sans planche distincte. À 900 × 600, la navigation et le contenu défilent verticalement ; les filtres du catalogue repoussent les cartes sous le pli. La comparaison visuelle ne démontre pas à elle seule l'absence de débordement dans tous les états.

## Corrections et statut des cases

- **DSGN-05 — partielle** : icônes repliées recentrées ; grille de comparaison répartie selon le nombre de fiches ; pagination du catalogue limitée à sept boutons avec accès aux première et dernière pages. Les actions des modèles, fichiers du brouillon et recommandations s'enroulent au lieu de comprimer leur contenu. Tests Headless avec données réelles à 900 × 600 et 1440 × 900 ; grossissements, tailles intermédiaires et tous les contenus ne sont pas exhaustivement vérifiés.
- **DSGN-06 — partielle** : ni journal ni historique de projets ne prétendent être vides avant une lecture réussie ou après une erreur ; l'accueil distingue historique inconnu et zéro projet. Stockage de modèles absent ou en erreur signalé au lieu d'un faux état vide. L'accueil résume uniquement les dépendances vérifiées du projet sélectionné, indique les inconnues et l'inventaire potentiellement incomplet ; sans vérification le compteur reste inconnu. Le nombre de conteneurs du profil concerne Mailpit uniquement et reste inconnu avant une lecture locale réussie ou en cas d'erreur ; sa vérification est explicite. Tests de lecture différée, succès et erreur ; tous les états vide, chargement, erreur et hors ligne ne sont pas vérifiés sur chaque écran.
- **DSGN-07 — partielle** : noms accessibles des boutons d'en-tête, du sélecteur d'apparence, des champs de description, de catalogue et de l'assistant, favoris de catalogue, navigation Services et entrées de palette. Infobulles de navigation repliée et annonces d'état ajoutées. Test Headless des raccourcis, Tab, focus visible et restitution du focus après fermeture de palette ; champs visibles des écrans testés nommés, hors vues exclues. Parcours clavier complet, états dynamiques et lecteurs d'écran non audités.
- **DSGN-08 — partielle** : texte et icône de navigation active utilisent la couleur de texte de marque ; champs et listes déroulantes ont des bordures renforcées et un indicateur de focus clavier explicite. Tests de contraste des paires principales (texte ≥ 4,5:1, focus et bordure ≥ 3:1) dans les trois thèmes. Les deux indicateurs de progression indéterminée propres aux vues ont été remplacés par des états textuels réels, sans animation ni pourcentage fictif. Les autres combinaisons et animations éventuelles des contrôles Avalonia ne sont pas exhaustivement auditées ; préférence système de réduction des animations non vérifiée.
- **DSGN-10 — comparaison Headless réalisée** : les 23 planches ont été confrontées aux captures réelles disponibles, en tenant compte des variantes et des états absents. Aucune équivalence visuelle complète ni rendu natif multiplateforme n'est revendiqué.

Le compteur Système indique six pages ; le sélecteur Apparence n'est pas une page. Les icônes de navigation ont été différenciées ; les logos SVG des thèmes clair et sombre sont vérifiés par un test de pixels réellement rendus. Les exemples visuels de services, dépendances et projets ne sont pas reproduits comme des faits.

## Validation et limites

- `dotnet build FrameForge.sln --no-restore` : réussi sans avertissement.
- `dotnet test tests/FrameForge.Desktop.Tests/FrameForge.Desktop.Tests.csproj --no-build` : 232 réussis, aucun échec ni test ignoré ; également inclus dans la validation intégrée de 1 033 tests avec recettes, PostgreSQL et Mailpit réels.
- `dotnet format FrameForge.sln --verify-no-changes --no-restore` et `git diff --check` : réussis.
- Course de consultation corrigée : le changement de sélection, de projet ou d'inventaire annule la requête et rend son résultat obsolète ; les tests couvrent aussi la sélection vide et le retour à l'entrée initiale. La collection observée par l'accueil reste conservée.
- Rendu Skia Headless et saisie synthétique seulement, sur macOS ; aucune capture du bureau partagé, modification TCC ou configuration native. Les sélecteurs natifs, fenêtres natives, lecteurs d'écran et plateformes Windows/Linux n'ont pas été vérifiés.

# Direction artistique FrameForge : « Nuit d'atelier / Papier »

Statut : proposition (DSGN-DA), à valider avant implémentation. Elle ne modifie ni `design/tokens.json` ni le code de l'interface. Les jetons proposés sont dans [`design/tokens.next.json`](../design/tokens.next.json), les cinq maquettes dans [`docs/design-maquettes/`](design-maquettes/), le plan d'implémentation dans [`PLAN.md`](PLAN.md) (bloc DSGN-DA).

Les maquettes sont des documents de conception : leurs versions, compteurs et projets sont des exemples. Ils ne doivent jamais être reproduits comme des faits dans l'application (voir `AGENTS.md`).

## 1. Ce qui fait paraître une interface « générée par IA »

Constat commun des sources consultées : un modèle sans contrainte reproduit la moyenne de ses données d'entraînement. Le résultat est propre, cohérent, et sans auteur. Ce ne sont pas des défauts techniques, ce sont des **choix par défaut jamais remis en question**.

| Signe | Pourquoi ça se voit | Critère concret pour FrameForge |
|---|---|---|
| Dégradé indigo-violet, halo, texte en dégradé | Héritage des couleurs de démonstration de Tailwind UI (`indigo-500`), amplifié par les données d'entraînement [1][2] | Aucun dégradé décoratif. Le filet « spectre » actuel disparaît. Une couleur de marque, une seule fonction |
| Cartes arrondies identiques partout, `rounded-2xl shadow-lg p-6` | Même rayon, même ombre, même marge pour tout : aucune hiérarchie [3][4] | Un vocabulaire : filets et tons de surface. Ombre réservée à ce qui flotte. Pas de carte dans une carte |
| Typographie par défaut (Inter partout, titres gras, interligne par défaut) | « Changer la police est le premier levier » [4][5] | Famille choisie (IBM Plex Sans), échelle définie, chiffres tabulaires, chasse fixe pour les valeurs |
| Icône décorative dans une pastille colorée devant chaque titre, trois icônes en grille | Remplissage visuel sans information [3][6] | Une icône accompagne un libellé de navigation, jamais un titre. Étoiles « ✨ » bannies |
| Texte creux (« Libérez la puissance de… »), titres abstraits | Aucune information concrète [3][7] | Phrase d'intention concrète, un chiffre ou un nom réel, ton neutre |
| Tout visible à la fois, quatre tuiles de statistiques identiques | Pas de hiérarchie : tout a le même poids [4][8] | Une zone dominante par écran, divulgation progressive (deux niveaux au plus) [9] |
| Liseré coloré sur le bord gauche d'un panneau | Signe cité parmi les défauts typiques [4] | Sélection par fond, poids et icône |
| États heureux seulement | Vides, erreurs, hors ligne oubliés [4][10] | Chaque écran définit vide, chargement, erreur, hors ligne ; l'état vide propose la prochaine action [10] |
| Mouvement décoratif ou identique partout | [4][7] | Le mouvement explique un changement (section 6) |
| Interface de « chat » générique : barre latérale d'historique, boîte de saisie unique [11] | Silhouette reconnaissable | La saisie « Décrire » est un champ parmi d'autres, avec ses sorties vérifiables (arborescence, prérequis) |

Contre-modèles à retenir : Linear a retiré ce qui concourt à l'attention (icônes réduites, séparateurs adoucis, barre latérale assombrie), aligné les actions d'en-tête à des emplacements prévisibles et gardé la densité d'information [12][13]. Figma a renoncé à des commandes cachées derrière des icônes quand elles ralentissaient l'usage et a rétabli des libellés visibles [14]. Raycast garde une ligne = icône, titre, seconde ligne, raccourci aligné à droite [15]. Zed publie une liste de contrôle d'interface (clair et sombre, états de focus visibles, chemins d'erreur, hors ligne, fonctionnement au clavier) [16].

## 2. Audit de l'état actuel (captures Headless 1440 × 900, 5 tailles, 2 thèmes)

Notes sur 10 (hiérarchie, densité, alignement, cohérence, états, contraste, rythme, originalité). Les captures sont celles du 15 décembre 2026, générées avec les tests Headless (voir `docs/DEVELOPMENT.md`).

![Accueil actuel](design-maquettes/captures/actuel-accueil.png)

| Écran | Note | Principaux constats |
|---|---|---|
| Accueil | 5 | Encadré de saisie cerné d'un dégradé spectre (signe IA). Quatre tuiles identiques avec « 0 », « — » et de longues phrases d'explication : le vide domine. Le surtitre « CRÉER » est répété (en-tête et page). Le sélecteur d'apparence s'insère entre deux groupes de navigation. Cases à cocher et boutons radio bleus hors palette |
| Projets | 4 | Un grand écran presque vide ; filtres empilés et boutons en haut à droite sans lien visuel. L'état vide est bien rédigé mais n'aide pas à agir |
| Dépendances | 4 | Trois blocs de texte long avant la moindre donnée ; case de consentement noyée dans un paragraphe |
| Outils | 4 | Formulaire de gestion de versions étiré sur toute la largeur, texte légal de 11 px |
| Diagnostic | 5 | Trois panneaux sans hiérarchie ; boutons désactivés plus visibles que le contenu ; bandeau bleu bavard en tête |
| Décrire | 5 | Champ correct, aperçu vide « La proposition s'affiche ici », bouton désactivé sans explication |
| Modèles | 4 | Deux états vides superposés |
| Brouillon de framework | 4 | Page très verticale, deux actions primaires en tête, aide de 11 px |
| Comparer | 6 | Structure claire, mais chaque colonne est un mur de texte ; actions Retirer/Créer en bas |
| Fiche | 6 | Bonne hiérarchie ; trois colonnes de texte brut ; en-tête hérité de la pastille icône |
| Assistant | 5 | Étapes en quatre cases horizontales, première étape à moitié vide, grand vide en bas ; colonne framework en deux colonnes inégales |
| Catalogue | 6 | Filtres en trente puces bordées qui repoussent les cartes sous le pli ; cartes uniformes à quatre boutons chacune ; « Vérifié » en bleu sans icône |
| Documentation | 5 | Markdown brut non rendu, sommaire en liste déroulante |
| Terminal | 5 | Fonctionnel, exemples en puces ; zone de sortie sans repère |
| Activité | 5 | État vide propre mais isolé |
| Paramètres | 6 | Sections lisibles, mais cartes pleine largeur avec des libellés à gauche et des contrôles étirés ; texte légal de 11 px |
| Services | 5 | Empreintes d'image en chasse fixe lisibles, mais actions déconnectées de leur service |
| Personnel (catalogue) | 5 | Même défauts que le catalogue |
| **Moyenne** | **4,9** | |

### Problèmes priorisés

1. **Navigation** : 16 entrées en trois groupes, dont l'apparence collée entre Diagnostic et Documentation. Les groupes « Créer / Gérer / Système » ne disent pas ce que l'on y fait.
2. **Dégradé spectre** sur l'accueil et en filet de fenêtre : le signe d'IA le plus visible, sans sens fonctionnel.
3. **Cartes uniformes** (rayon, ombre, marge) pour des choses de nature différente : statistiques, actions, listes, formulaires.
4. **Accueil sans information utile** : quatre « 0 » ou « — ». Il devrait reprendre un projet, montrer l'état du poste et proposer la prochaine action.
5. **Catalogue** : filtres en puces, cartes à quatre boutons, aucun volet de détail ; création en trois clics.
6. **Typographie** : Inter par défaut, petits textes à 11 px pour des informations de sécurité importantes, pas de chiffres tabulaires.
7. **Boutons** : tous contournés de la même façon (contour), peu de distinction entre primaire, secondaire et discret ; nombreux boutons désactivés sans raison affichée.
8. **Pastille d'icône** décorative dans chaque en-tête de page, surtitre redondant.
9. **Contrôles hors palette** (cases, radios bleus), focus peu visible sur certains éléments.
10. **États** : vides sans action utile ; chargement et hors ligne harmonisés seulement sur sept écrans (DSGN-06).
11. **Documentation** affichée en Markdown brut, donc inutilisable comme documentation.
12. **Rythme vertical irrégulier** : marges entre 4 et 40 px sans échelle visible, grands vides sous le contenu.

Points forts à conserver : couleur de marque braise, thèmes sombre/clair/contraste, polices embarquées et licences, textes en français précis, actions locales explicites, accessibilité déjà testée.

## 3. La direction : « Nuit d'atelier » et « Papier »

FrameForge est un établi local : on y prépare des pièces (projets) à partir de gabarits (recettes) avec des outils (poste). L'interface doit ressembler à un instrument de travail, pas à une vitrine : calme, dense, précise, lisible au clavier. Trois idées la portent.

1. **Neutres chauds, une seule braise.** Graphite chaud en sombre, papier crème en clair, au lieu du bleu-noir et du blanc froid. La braise (`brand`) sert à une chose par écran : l'action primaire ; elle reste un repère de sélection dans la navigation, jamais un décor. Le bleu acier est réservé aux liens et au focus, pour qu'un focus ne ressemble pas à une sélection. Les couleurs de statut ne servent qu'aux statuts. Linear a lui aussi déplacé ses neutres vers un gris plus chaud en évitant qu'il devienne boueux [13].
2. **Registres, pas cartes.** Le contenu est groupé par titres, filets d'un pixel et lignes de 48 px, comme un registre d'atelier. Le panneau (rayon 8) n'est utilisé que pour une zone de travail (récapitulatif, fiche, état du poste). Les ombres n'existent que pour ce qui flotte. Les cartes de tuiles disparaissent du catalogue au profit d'une liste dense et d'un volet de détail.
3. **La règle.** Signature graphique unique : une jauge graduée (piste fine, graduations en dessous) pour toute progression réelle, comme le nombre d'outils prêts ou l'avancement d'une installation. Elle remplace le dégradé spectre. Rien d'autre n'est décoratif.

Ton rédactionnel : phrases courtes, concrètes, au présent, avec la donnée réelle ou l'action possible. Un texte de sécurité important n'est jamais en dessous de 12 px.

### 3.1 Palette (validée WCAG 2.2)

Valeurs complètes, usage et statut (inchangé / modifié / nouveau) dans `design/tokens.next.json`. Chaque paire utilisée est vérifiée par un script (liste `contrastChecks` du fichier : 39 paires par thème, aucun échec). Seuils : texte 4,5:1 (1.4.3) et 7:1 visé pour le texte principal, contrôles et focus 3:1 (1.4.11) [17][18].

| Rôle | Sombre | Clair | Contraste élevé |
|---|---|---|---|
| Fond `bg` | `#141311` | `#F4F1EA` | `#000000` |
| Surface | `#1B1A17` | `#FBF9F4` | `#0A0A09` |
| En creux (champs, code) | `#0F0E0D` | `#ECE8DF` | `#000000` |
| Surélevé (menus, dialogues) | `#25231F` | `#FFFFFF` | `#141311` |
| Sélection de navigation | `#2A2622` | `#EFE9DC` | `#1C1C1A` |
| Filet | `#2A2824` | `#E4DED2` | `#4A4843` |
| Contour de contrôle | `#8B867B` | `#7C7567` | `#C9C5BB` |
| Texte | `#ECE9E2` | `#1D1B17` | `#FFFFFF` |
| Texte secondaire | `#A8A398` | `#5E584D` | `#D6D2C8` |
| Braise (bouton) | `#FF7A3D` | `#C9480F` | `#FF9A5C` |
| Braise en texte | `#FF8F57` | `#B03D0A` | `#FFA46B` |
| Texte sur braise | `#141311` | `#FFFFFF` | `#000000` |
| Acier (lien, focus) | `#86B6EE` / `#9CC7FF` | `#1C5DA6` | `#9CC7FF` / `#FFFFFF` |

Quelques rapports mesurés : texte sur fond 15,3:1 (sombre), 15,2:1 (clair), 21:1 (contraste) ; texte secondaire sur surface 6,9 / 6,7 / 13,1 ; texte sur bouton braise 7,2 / 4,8 / 10,0 ; contour de contrôle sur surface 4,8 / 4,3 / 11,5 ; anneau de focus 10,0 / 6,3 / 19,8. Les couleurs sont dérivables dans l'espace OKLCH [19] pour les futures variantes (chaque thème garde des valeurs sRGB explicites, aucun calcul à l'exécution).

### 3.2 Typographie

| Usage | Police | Taille / interligne | Graisse |
|---|---|---|---|
| Surtitre | Plex Sans | 11 / 16, capitales, interlettrage 0,08 em | 500 |
| Légende | Plex Sans | 12 / 16 | 400 |
| Dense, métadonnées | Plex Sans | 13 / 20 | 400 / 500 |
| Corps | Plex Sans | 14 / 21 | 400 |
| Titre de section | Plex Sans | 16 / 24 | 600 |
| Titre de panneau | Plex Sans | 20 / 26 | 600 |
| Titre de page | Plex Sans | 26 / 32 | 600 |
| Chiffre clé | Plex Sans | 36 / 42 | 600 |
| Valeurs, versions, chemins, commandes | JetBrains Mono | 12,5 / 20 | 400 |

**Choix : IBM Plex Sans** (SIL OFL 1.1, © IBM Corp., nom réservé « Plex », source https://github.com/IBM/plex, fichiers woff2 « complete » du paquet npm `@ibm/plex-sans` 2.0.0, licence reproduite dans `docs/design-maquettes/fonts/IBM-Plex-OFL.txt`). Raisons : conçue par IBM pour des interfaces d'ingénierie [20], graisses 400, 500 et 600 suffisantes, chiffres tabulaires, couverture complète du français (la sous-famille « Latin1 » n'a pas « œ » : on embarque les fichiers complets). L'OFL autorise l'embarquement et la vente avec un logiciel à condition de joindre copyright et licence, sans renommer en cas de modification [21] ; aucune modification n'est faite. **JetBrains Mono** est déjà embarquée (`docs/FONTS.md`). Inter reste en repli dans la pile.

Empreintes SHA-256 des fichiers téléchargés (taille) : `IBMPlexSans-Regular.woff2` `78efbe80177406a1b80d5925e706e3366290bf0d5309d7b0bd2d7f0d607f3c4c` ; `IBMPlexSans-Medium.woff2` `0497fab52b9c10f9efbec00be509b16d449a1e277098f03af929ef1e7cbddb54` ; `IBMPlexSans-SemiBold.woff2` `0fe2655c3c88b0b4c578b0046333fde7fb60d18419b9d07b4a1e115ac893e7f6` ; `IBM-Plex-OFL.txt` `7e6b2818edbd8f6a01ae80641cc8f16a51080d08fb4e532be3a0b6f74adb07da`. Le paquet npm déclare un script `postinstall` de télémétrie IBM : il n'a pas été installé, seuls les fichiers de police ont été lus ; l'implémentation ne devra pas utiliser ce paquet. Avalonia lit les polices TrueType/OpenType : l'implémentation devra obtenir les `.ttf` depuis les versions publiées du dépôt IBM (étape DSGN-DA-02) et mettre à jour `FONTS.md` ; aucun NuGet n'est ajouté. Alternative documentée si Plex ne convenait pas : Atkinson Hyperlegible Next (OFL, conçue pour la basse vision) [22].

### 3.3 Grille, espacements, rayons, élévation

- Base de 4 px : 2, 4, 6, 8, 12, 16, 20, 24, 32, 40, 56, 80. Entre éléments liés 4 ou 8 ; entre groupes 16 ou 24 ; entre sections 32 ou 40.
- Mise en page : barre latérale 232 px (rail de 56 px sous 1100 px), contenu jusqu'à 1200 px, volet de détail 340 à 360 px. Marge de page 32 px. En-tête de page : titre, phrase d'intention, action primaire à droite, filet.
- Rayons : 3 (étiquettes), 5 (contrôles, lignes), 8 (panneaux), 12 (dialogues). Rien au-delà de 12.
- Élévation : `flat` partout, `float` (ombre et contour) pour menus, dialogues, palette, barre de comparaison.
- Contrôles : 28 / 32 / 40 px ; lignes 36 px (denses) ou 48 px (avec seconde ligne).

### 3.4 Iconographie

Lucide conservée (ISC, plus MIT pour les icônes issues de Feather ; les deux avis doivent accompagner la distribution [23]), grille 24 px, trait 1,5 px. Règles : une icône par libellé de navigation, aucune pastille autour des titres, état par pictogramme + texte (jamais la couleur seule), logos de frameworks sur fond neutre à 20 px sans carré coloré. Pas d'étincelle ni de baguette magique pour l'assistant.

### 3.5 Composants clés

- **Barre latérale.** Quatre groupes : Travailler (Accueil, Catalogue, Projets, Nouveau projet), Mon poste (Préparer mon poste, Services, Dépendances), Avancé (Terminal, Activité, Documentation), et Paramètres épinglé en bas avec le sélecteur de thème en trois icônes (plus de liste déroulante dans la navigation). Élément actif : fond de sélection, texte en gras, icône braise, sans liseré. Seuls les compteurs utiles restent, en chasse fixe ; un compteur d'alerte est en braise. 16 entrées deviennent 11 ; Comparer devient un mode du catalogue (barre de comparaison), Modèles et Nouveau framework passent dans l'assistant.
- **Catalogue.** Une barre unique (recherche, deux filtres déroulants, tri, liste/grille), jetons de filtre actifs retirables, liste dense de 52 px (logo, nom, une ligne, langage en étiquette mono, catégorie, statut avec icône), étoile en fin de ligne, volet de détail à droite avec « Créer un projet » comme seule action primaire, prérequis réels du poste, barre de comparaison flottante dès deux sélections.
- **Assistant de génération.** Étapes verticales (cercle numéroté, résumé de l'étape terminée avec « Modifier », étape courante ouverte), récapitulatif collant à droite : arborescence prévue, nombre de fichiers, absence d'écrasement, prérequis avec lien vers « Préparer mon poste ». Deux niveaux de détail au plus [9].
- **Diagnostic / Préparer mon poste.** Chiffre clé, règle graduée, un tableau (outil, trouvé, requis, état, installé via), une ligne qui se déplie pour proposer plusieurs méthodes d'installation (paquet officiel, gestionnaire de versions, mécanisme intégré type Corepack), chacune avec sa commande exacte, ses droits requis, son réseau et sa réversibilité. Les outils sous licence à accepter (Docker) restent des liens vers la page officielle. L'installation ne part jamais sans confirmation.
- **Services.** Même tableau : service, image (chasse fixe), état, actions dans la ligne ; plus d'actions séparées en bas.
- **Paramètres.** Navigation de sections à gauche, lignes « libellé et description / contrôle » séparées par filets, pas de carte par section. Section « Assistant IA » : sur cette machine (Ollama, LM Studio), clé API, ou abonnement lorsque l'éditeur et le revendeur l'autorisent pour un outil tiers ; test de connexion ; rappel que rien n'est envoyé tant qu'aucun fournisseur n'est activé et que les clés vont dans le trousseau du système. Cette section est une proposition de présentation : le fonctionnement dépend de la branche « connexion IA ».
- **États.** Chaque liste : chargement (squelette de lignes), vide (une phrase + l'action qui remplit la liste), erreur (cause + action), hors ligne (état normal de l'outil, signalé sobrement). Les trois guides NN/g : état du système, indices d'apprentissage, chemin direct vers la tâche [10].
- **Documentation.** Rendu Markdown réel (titres, tableaux, code) en deux colonnes sommaire/texte, pour tenir son rôle de documentation.

## 4. Principes de mouvement

Les durées et courbes viennent des jetons de mouvement de la branche animations ; la direction fixe seulement les principes.

1. Le mouvement explique un changement ; jamais de boucle décorative [24][25].
2. Entrées plus lentes que sorties ; petits éléments plus rapides que grands.
3. Une famille de courbes : entrée, sortie, déplacement.
4. La progression réelle est déterminée (règle graduée) ; l'indéterminé seulement si la durée est inconnue.
5. « Réduire les animations » remplace déplacements par fondus et conserve l'information ; la préférence du système est lue, ce qui n'est pas le cas aujourd'hui [26].
6. Un seul moment de plaisir, après une réussite réelle (poste prêt, projet créé), jamais bloquant [15].
7. Lancement : la marque apparaît, la barre latérale et l'accueil se posent en moins d'une demi-seconde ; l'application reste utilisable pendant l'animation.

## 5. Maquettes et comparaison avec l'existant

Cinq écrans statiques, HTML autonome (CSS intégré, polices locales, aucune ressource distante). Ouvrir le fichier dans un navigateur ; les trois icônes en bas de la barre latérale changent de thème (ou ajouter `#light` ou `#contrast` à l'adresse). Les captures sont dans [`design-maquettes/captures/`](design-maquettes/captures/).

| Maquette | Fichier | Capture |
|---|---|---|
| Accueil | [Accueil.html](design-maquettes/Accueil.html) | ![](design-maquettes/captures/Accueil-dark.png) |
| Catalogue | [Catalogue.html](design-maquettes/Catalogue.html) | ![](design-maquettes/captures/Catalogue-light.png) |
| Assistant de nouveau projet | [Assistant.html](design-maquettes/Assistant.html) | ![](design-maquettes/captures/Assistant-dark.png) |
| Préparer mon poste | [Poste.html](design-maquettes/Poste.html) | ![](design-maquettes/captures/Poste-dark.png) |
| Paramètres | [Parametres.html](design-maquettes/Parametres.html) | ![](design-maquettes/captures/Parametres-light.png) |

| Écran | Actuel (capture Headless) | Maquette | Gain attendu |
|---|---|---|---|
| Accueil | Dégradé spectre, 4 tuiles quasi vides, « Prise en main » sous le pli, surtitre redondant | Saisie « Décrire » simple, tableau « Reprendre », état du poste avec règle, trois étapes de démarrage | Une zone dominante, des données utiles dès l'ouverture, plus de dégradé |
| Catalogue | 30 puces de filtres, cartes à quatre boutons, aucun détail | Barre unique, jetons de filtre, liste de 52 px, volet de détail, barre de comparaison | Huit lignes visibles au lieu de deux cartes, création depuis le volet en un clic |
| Assistant | Quatre cases d'étapes, première étape vide, framework en deux colonnes | Étapes verticales avec résumés, modules en lignes, récapitulatif collant avec arborescence et prérequis | Le résultat est visible avant la fin ; plus de grand vide |
| Diagnostic | Trois panneaux textuels, boutons grisés, bandeau bleu | Chiffre clé, règle, tableau outil par outil, méthodes d'installation comparées avec commande exacte | Le diagnostic devient une action ; les trois méthodes demandées sont visibles |
| Paramètres | Cartes pleine largeur, contrôles étirés, texte légal à 11 px | Navigation de sections, lignes libellé/contrôle, aperçus de thème, section Assistant IA | Lecture plus rapide, thèmes visibles, connexion IA intégrée |

![Diagnostic actuel](design-maquettes/captures/actuel-diagnostic.png)

Limites : les captures de maquettes sont rendues par Chrome sous macOS ; l'application réelle est rendue par Avalonia/Skia, dont le rendu des polices et des bordures de 1 px peut différer légèrement. Les maquettes ne couvrent ni le menu déroulant ouvert, ni les dialogues, ni l'état hors ligne, ni les états de chargement ; ils sont décrits en 3.5 et planifiés dans `PLAN.md`.

## 6. Sources

Lues (page extraite) ou, quand c'est indiqué « résultat de recherche », connues par l'extrait du moteur de recherche seulement. Les pages Apple (HIG) et le billet JetBrains Toolbox 2.4 n'ont pas pu être extraits (contenu dynamique ou accès refusé) : elles n'ont pas servi de preuve.

[1] https://dev.to/alanwest/why-every-ai-built-website-looks-the-same-blame-tailwinds-indigo-500-3h2p
[2] https://uxdesign.cc/purple-6a6d1786f6c1 et https://www.youware.com/blog/how-we-escaped-the-purple-prison-of-ai-frontends (résultats de recherche)
[3] https://dev.to/alanwest/how-to-fix-the-ai-generated-look-in-your-frontend-1ahh
[4] https://world.hey.com/kostac/spot-the-slop-a-ui-designer-s-guide-to-fixing-ai-defaults-4c448c9c
[5] https://dev.to/samareshdas/why-most-ai-generated-websites-still-feel-generic-and-what-actually-makes-a-product-feel-premium-33p2 (résultat de recherche)
[6] https://androidexperto.com/why-ai-websites-look-alike-and-how-to-break-the-pattern/ (résultat de recherche)
[7] https://searchenginejournal.com/7-common-ai-website-mistakes-that-are-easy-to-avoid/574196/
[8] https://uxdesign.cc/ai-design-isnt-ugly-it-s-fluent-and-thats-the-problem-131b2f4eb78c (résultat de recherche ; page refusée)
[9] https://www.nngroup.com/articles/progressive-disclosure/
[10] https://nngroup.com/articles/empty-state-interface-design
[11] https://builtin.com/artificial-intelligence/ai-minimalist-design
[12] https://linear.app/now/behind-the-latest-design-refresh
[13] https://linear.app/now/how-we-redesigned-the-linear-ui (aussi https://linear.app/blog/a-design-reset, résultat de recherche)
[14] https://www.figma.com/blog/our-approach-to-designing-ui3/
[15] https://blakecrosley.com/guides/design/raycast (analyse tierce, non officielle ; aussi https://www.webdesignhot.com/design.md/raycast/, résultat de recherche)
[16] https://zed.dev/docs/development/ui-checklist.md (aussi https://zed.dev/blog/theme-builder, https://zed.dev/docs/appearance, résultats de recherche)
[17] https://www.w3.org/WAI/WCAG22/Understanding/contrast-minimum.html
[18] https://www.w3.org/WAI/WCAG22/Understanding/non-text-contrast.html
[19] https://evilmartians.com/chronicles/oklch-in-css-why-quit-rgb-hsl
[20] https://github.com/IBM/plex
[21] https://openfontlicense.org/ofl-faq/
[22] https://github.com/googlefonts/atkinson-hyperlegible-next
[23] https://lucide.dev/license
[24] https://m3.material.io/styles/motion/easing-and-duration/applying-easing-and-duration (extrait seulement)
[25] https://developer.apple.com/design/human-interface-guidelines/motion (non extrait)
[26] https://developer.mozilla.org/en-US/docs/Web/CSS/Reference/At-rules/@media/prefers-reduced-motion

Autres sources consultées :

- Warp : https://www.warp.dev/blog/how-we-design-warp-our-product-philosophy (sept principes dont « Keep the power, but fix the UI » et « Build for everyone ») et https://www.warp.dev/blog/how-we-designed-themes-for-the-terminal-a-peek-into-our-process (accent unique, surfaces d'interface partagées).
- Arc : https://blakecrosley.com/guides/design/arc (analyse tierce : barre latérale verticale groupée par contexte, repli en rail) ; https://www.inverse.com/input/design/the-browser-company-arc-design-interview (résultat de recherche).
- GitHub Primer : https://primer.style/foundations/color/accessibility et https://github.blog/engineering/user-experience/unlocking-inclusive-design-how-primers-color-system-is-making-github-com-more-inclusive/ (jetons accessibles par défaut, audit de plus de 100 paires, contrôle en CI) ; GitHub Desktop : https://github.com/desktop/desktop (Electron/TypeScript, MIT, aucune consigne de design publique).
- Radix Colors : https://www.radix-ui.com/colors/docs/palette-composition/understanding-the-scale (rôles des 12 pas : fonds 1-2, bordures 6-8, texte 11-12).
- Refactoring UI : https://medium.com/refactoring-ui/7-practical-tips-for-cheating-at-design-40c736799886 (gris sur fond coloré, hiérarchie par poids, bordures).
- Microsoft Fluent 2 : https://fluent2.microsoft.design/typography et https://fluent2.microsoft.design/elevation ; GNOME HIG : https://developer.gnome.org/hig (états vides, barres latérales) ; Vercel Geist : https://vercel.com/geist/introduction ; Docker Desktop : https://www.docker.com/blog/docker-desktop-4-35/ (Docker Home, portail central, pas de refonte de Desktop) ; JetBrains Toolbox : https://blog.jetbrains.com/toolbox-app/2024/07/toolbox-app-2-4-gets-a-refreshed-ui-theme-right-click-context-menu-and-other-updates/ (résumé du moteur de recherche).
- Sameness de l'IA : https://www.creativebloq.com/ai/everything-looks-the-same-now-what, https://builtin.com/articles/ai-design-slop-era, https://www.ibtimes.sg/why-so-many-ai-built-websites-are-starting-look-same-91292 (résultats de recherche) ; synthèse du NN/g relayée par https://uxcel.com/lessons/directing-taste-011 (secondaire).

Réserve : une partie du corpus sur les « signes d'IA » est du commentaire de praticiens, pas de la recherche mesurée ; les critères du tableau 1 sont des heuristiques à tester avec des utilisateurs réels avant d'être érigés en règles.

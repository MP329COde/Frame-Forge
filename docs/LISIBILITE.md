# Audit de lisibilité de l’interface

Audit réalisé le 15 décembre 2026 sur le bureau Avalonia. Objectif : que chaque écran soit lisible, complet, facile à comprendre, et serve de documentation vivante.

## Méthode et limites

- Lecture de tous les textes des vues (`src/FrameForge.Desktop/Views/*.axaml`) et de leurs ViewModels.
- Captures du rendu Skia Headless de l’application réelle : `FRAMEFORGE_UI_CAPTURE_DIRECTORY=/chemin dotnet test tests/FrameForge.Desktop.Tests --no-build --filter FullyQualifiedName~UiSmokeTests`. Elles couvrent les thèmes Sombre et Clair à cinq tailles, pas le thème Contraste élevé ni les systèmes natifs.
- Contrastes calculés (formule WCAG 2.x) à partir de `design/tokens.json`.
- **Limite** : aucun test avec lecteur d’écran réel ni utilisateur externe. Les noms accessibles sont vérifiés par test sur le nouveau contrôle uniquement.

## Contrastes des jetons de couleur

Résultat : conforme au niveau AA (4,5:1 pour le texte, 3:1 pour les contours de contrôles) dans les trois thèmes pour les paires utilisées par l’interface :

- Texte principal et texte secondaire (`text`, `text-muted`) sur fond, surface et surface surélevée : au minimum 5,71:1 (thème Clair, texte secondaire sur fond), jusqu’à 21:1.
- Texte d’état (`brand-text`, `danger-text`, `success-text`, `warning-text`, `info-text`) sur surface : au minimum 5,18:1.
- Texte sur bouton principal (`on-brand` sur `brand`) : au minimum 4,68:1 (Clair). Texte sur bouton de danger : au minimum 5,51:1.
- Contour de contrôle (`border-strong`) sur fond : au minimum 3,18:1 (Clair).

Points d’attention :

- La couleur de marque `brand` seule, utilisée comme couleur de texte sur fond clair, ne passe pas (3,76:1 sur fond, 4,04:1 sur surface). Le style de l’application emploie `brand-text` pour le texte ; ne jamais utiliser `brand` comme couleur de texte. Le nouvel affichage de la documentation utilise `brand-text` pour ses liens.
- `text-disabled` est sous les seuils (2,48:1 en Clair) : c’est admis pour un élément désactivé, mais cela rend les boutons grisés peu lisibles. Les boutons grisés doivent donc dire pourquoi (voir les corrections ci-dessous).
- Taille de texte minimale des styles : 12 px. Une exception est connue : le libellé de section de la barre supérieure (`MainWindow.axaml`, `FontSize11`, 11 px). Non corrigée ici, car ce fichier est en cours de modification par un autre chantier ; à passer à 12 px.

## Problèmes transversaux

- **Jargon non expliqué** : recette, module, plan de génération, consentement réseau, services locaux, diagnostic, modèle/préréglage et instance n’étaient définis nulle part dans l’interface. Corrigé : glossaire intégré ([GLOSSAIRE.md](GLOSSAIRE.md)) et icône d’aide **?** (« Aide : … ») accessible au clavier à côté de ces notions, avec un lien « En savoir plus » vers la section exacte.
- **Vocabulaire incohérent** : « modèle » (interface) et « préréglage » (CLI et documentation), « template » (option `--template` qui désigne une recette). Corrigé dans le glossaire (entrées Recette et Modèle). Non corrigé dans le code : renommer l’option CLI casserait la compatibilité.
- **Documentation illisible** : l’écran affichait le Markdown brut (barres verticales des tableaux, accents graves). Corrigé : rendu mis en forme (titres, listes, tableaux, code, liens internes cliquables).
- **Documentation sans point d’entrée** : l’écran s’ouvrait sur le guide CLI et le « Sommaire » était une liste déroulante vide. Corrigé : boutons « Par où commencer ? », ouverture sur la prise en main, « Tout le document » comme valeur affichée.
- **Pas de guide de chaque écran, de FAQ, de dépannage ni de confidentialité** : ajoutés.
- **Textes d’aide trop longs** : plusieurs paragraphes d’une seule phrase de plus de 200 caractères (voir plus bas). Non corrigé ici faute de pouvoir les remanier sans toucher aux vues en cours de modification ; la version détaillée vit maintenant dans la documentation et les icônes **?**.
- **Boutons dont l’effet n’était pas clair** : voir Services et Diagnostic ci-dessous.

## Écran par écran

### Accueil
- Problème : « Non vérifié » et « À faire » sans explication de ce qui les change. Correction : le guide des écrans décrit ces indicateurs, mais le texte de l’écran reste à reformuler. Statut : restant.
- Bon : chaque tuile indique d’où vient la donnée (« Dans le catalogue local », « Enregistrés sur cet appareil »).

### Décrire
- Problème : l’utilisateur peut croire à une IA. Le texte « Analyse locale par mots-clés : rien ne quitte votre machine. » le dit déjà. Correction : précisé dans le guide des écrans et la FAQ. Statut : corrigé par la documentation.

### Nouveau projet
- Problème : « recette », « modules », « plan » sans définition. Correction : icônes d’aide sur Framework (recette), 2 · Modules, 4 · Vérification (plan) et à côté de « Autoriser explicitement l’accès réseau ». Statut : corrigé.
- Problème : la case d’accès réseau n’explique pas ce qui sera téléchargé. Correction : l’aide renvoie au glossaire ; le plan affiché liste précisément le réseau. Statut : corrigé en partie.

### Nouveau framework
- Problème : « Générateur de base » et « variables déclaratives » non expliqués. Correction : icône d’aide « Recette » sur le titre ; le guide des écrans décrit le brouillon. Statut : corrigé en partie ; les termes « générateur de base » et « variables » restent à illustrer par un exemple.

### Catalogue, Détail, Comparer
- Problème : « Générables » (accueil) contre fiche non générable : l’utilisateur ne sait pas pourquoi. Correction : expliqué dans la prise en main et la FAQ. Statut : corrigé par la documentation.

### Projets
- Bon : chaque onglet précise qu’il est en lecture seule et ce qui reste masqué.
- Problème : la mise en garde sur les scripts est correcte mais seulement visible dans l’onglet. Statut : acceptable.

### Dépendances
- Problème : « registre » et « OSV » non expliqués ; message de consentement long. Correction : icône d’aide « Consentement réseau » sous la case, glossaire (Dépôt de paquets, OSV). Statut : corrigé.

### Modèles
- Problème : « modèle » ressemble à « recette ». Correction : icône d’aide « Modèle (préréglage) » sur « Modèles enregistrés ». Statut : corrigé.

### Services
- Problème : le bouton « Annuler » est grisé en permanence sans explication ; « Démarrer les services disponibles » laisse croire à plusieurs services. Correction : info-bulles qui expliquent le grisé et que seul Mailpit est pilotable ici. Icône d’aide « Services locaux ». Statut : corrigé.
- Problème : l’état « Inventaire du profil indisponible ou non vérifié. » ne dit pas quoi faire. Correction : cause et solutions dans [le dépannage](DEPANNAGE.md#docker-est-arrêté-ou-inaccessible). Statut : corrigé par la documentation ; le message lui-même reste à enrichir.
- Problème : les ports fixes (1025, 8025, 5432, 6379) n’étaient mentionnés nulle part dans l’écran. Correction : documenté dans le dépannage. Statut : corrigé par la documentation.

### Outils
- Problème : textes très denses (deux phrases de plus de 250 caractères) et mélange « Arrêter » (gestion) et « Annuler » (ailleurs). Statut : restant.

### Diagnostic
- Problème : le bouton « Sans projet » n’est pas clair. Correction : info-bulle. Icône d’aide « Diagnostic » sur « Environnement local ». Statut : corrigé.
- Problème : messages « outil absent » sans solution dans l’écran. Correction : guide de dépannage « Un outil est manquant ». Statut : corrigé par la documentation.

### Documentation
- Voir les problèmes transversaux. Statut : corrigé.

### Terminal
- Bon : le texte explique clairement ce qui est possible et l’absence de shell. Texte long mais complet. Statut : acceptable.

### Activité
- Bon : précise que seuls types et dates sont conservés.

### Paramètres
- Problème : les textes de démarrage automatique et de terminal externe dépassent 200 caractères. Icône d’aide « Instance » ajoutée sur « Instance auto-hébergée ». Statut : texte restant, aide ajoutée.

## Ce qui reste à faire

- Raccourcir les textes de plus de 200 caractères dans Outils, Paramètres, Diagnostic et Dépendances en renvoyant vers la documentation.
- Passer le libellé de section de la barre supérieure de 11 à 12 px.
- Expliquer les indicateurs « À faire » et « Non vérifié » de l’accueil dans l’écran lui-même.
- Inclure le thème Contraste élevé et un test avec lecteur d’écran réel dans la revue visuelle.
- Enrichir le message de l’écran Services lorsque Docker est indisponible.

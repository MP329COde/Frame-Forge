# Guide des écrans

En haut de chaque écran, un fil d’Ariane indique où vous êtes ; ses segments parents sont cliquables et accessibles au clavier.

Chaque écran du menu de gauche, dans l’ordre : à quoi il sert, ce que vous pouvez y faire, ce qui est local ou non, et ses limites. Les mots techniques renvoient au [glossaire](GLOSSAIRE.md). Les écrans sont regroupés comme dans le menu : Travailler, Mon poste, Avancé ; Paramètres est épinglé en bas.

## Accueil

À quoi il sert : point de départ. Il résume l’état local (nombre de projets, dépendances en retard, outils prêts, conteneurs du profil, diagnostic) et propose une liste « Prise en main ».

Actions : écrire une idée dans « Que voulez-vous construire ? » (ouvre l’analyse de description), lancer un modèle enregistré, ouvrir un favori ou un projet récent.

Local : tout. L’accueil ne montre que les cinq projets les plus récents ; la liste complète est dans Projets.

## Décrire

À quoi il sert : transformer une phrase en proposition (framework, modules, services, prérequis).

Actions : saisir une description, lire la proposition, ouvrir l’assistant prérempli.

Local : l’analyse se fait par mots-clés avec des règles locales déterministes. Ce n’est ni une IA ni un service distant : la même phrase donne toujours le même résultat, et rien ne quitte votre machine.

Limite : les mots non reconnus sont listés comme tels ; reformulez avec des termes du catalogue (langage, framework, « Docker », « base de données »).

## Nouveau projet

À quoi il sert : générer un projet en quatre étapes : Projet, Modules, Destination, Vérification.

Actions : nommer le projet, choisir un framework générable, ajouter des modules, choisir le dossier parent (et, selon la recette, architecture, licence MIT et dépôt Git), préparer le plan, l’approuver, générer. Le bouton **Copier** donne la commande CLI équivalente.

Sûreté : rien n’est écrit avant l’approbation du plan ; une destination existante est refusée ; la génération se fait dans un dossier temporaire déplacé à la fin ; l’annulation nettoie ce dossier. Voir [Plan de génération](GLOSSAIRE.md#plan-de-génération).

Réseau : la case « Autoriser explicitement l’accès réseau » n’apparaît que si la recette en a besoin (React). Voir [Consentement réseau](GLOSSAIRE.md#consentement-réseau).

Limite : les six recettes sont expérimentales ; les dépendances ne sont pas installées automatiquement.

## Nouveau framework

À quoi il sert : créer votre propre recette à partir d’un générateur de base, de fichiers et de variables.

Actions : choisir la base, nommer, décrire, ajouter des fichiers (chemins relatifs) et des variables, prévisualiser, enregistrer ou exporter.

Sûreté : le brouillon reste en mémoire ; l’enregistrement et l’export ne créent qu’une recette JSON validée, jamais de fichiers de projet. Une recette ne peut pas exécuter de script. Voir [les recettes](RECIPES.md).

## Catalogue, Détail et Comparer

À quoi ils servent : explorer les 65 fiches de frameworks.

Actions : rechercher, filtrer par catégorie et langage (jetons retirables), trier, ajouter aux favoris, choisir une ligne pour voir son volet de détail et créer un projet, ouvrir la fiche complète (idéal pour, points forts, à savoir, prérequis, structure, commandes). Jusqu’à trois frameworks se comparent depuis la barre de comparaison qui apparaît dès le premier ajout.

Local : le catalogue est embarqué. Les favoris sont enregistrés sur cet appareil.

Limite : une fiche n’est générable que si une recette existe pour elle.

## Projets

À quoi il sert : retrouver les projets générés ou ajoutés (dossiers existants), ouvrir un projet dans un éditeur ou un terminal, lire son état.

Onglets d’un projet : Environnement (noms des variables du fichier `.env`, valeurs toujours masquées, lecture seule), Git (branche, état, dix derniers commits, lecture seule), Scripts (commandes prédéfinies `build`, `test`, `run` pour un projet .NET).

Sûreté : retirer un projet de la liste ne supprime jamais son dossier. Les scripts peuvent exécuter le code du projet : réservez-les aux projets de confiance.

## Dépendances

À quoi il sert : inventorier les paquets d’un projet (NuGet, npm, Python, Cargo) et proposer des mises à jour.

Actions : choisir un projet, lire les déclarations et résolutions locales, éventuellement consulter les registres et OSV, appliquer une mise à jour après lecture du diff.

Réseau : désactivé par défaut. La consultation exige de cocher l’autorisation : le nom et la version du paquet choisi sont alors envoyés au registre officiel et à OSV. Voir la [confidentialité](CONFIDENTIALITE.md) et [Dépendances](DEPENDENCY-UPDATES.md).

Sûreté : seule la modification du manifeste est possible, après diff et empreinte et sur confirmation ; aucune restauration ni script n’est lancé.

## Modèles

À quoi il sert : enregistrer, dupliquer, réordonner, importer, exporter et supprimer vos sélections (framework et modules). Voir [Modèle (préréglage)](GLOSSAIRE.md#modèle-préréglage).

Sûreté : l’import et l’export refusent d’écraser un fichier existant ; supprimer un modèle ne supprime aucun projet et demande confirmation.

## Services

À quoi il sert : démarrer et arrêter des services de développement dans Docker. Voir [Service local](GLOSSAIRE.md#service-local) et [Services](SERVICES.md).

Actions : actualiser l’inventaire, démarrer ou arrêter Mailpit, copier son URL, afficher ses journaux (potentiellement privés).

Prérequis : Docker doit tourner. Voir le [dépannage](DEPANNAGE.md#docker-est-arrêté-ou-inaccessible).

Limite : seul Mailpit se pilote depuis l’écran ; PostgreSQL et Redis se démarrent avec `frameforge services`. Moteur Docker uniquement (ni Podman ni Windows). Les données sont éphémères.

## Outils

Onglet de **Préparer mon poste** (avec Installer, Diagnostic et Dépendances).

À quoi il sert : voir les versions de Node.js, Python, .NET, fnm, uv et rustup visibles par FrameForge, et gérer une version de runtime via un gestionnaire déjà installé (fnm, uv, rustup).

Sûreté : l’écran lit seulement ; une installation ou mise à jour montre un plan, demande confirmation et, si elle télécharge, un consentement réseau. Aucun fichier de projet, PATH ou profil n’est modifié. Voir [Outils](TOOLS.md).

## Diagnostic

Onglet de **Préparer mon poste**.

À quoi il sert : vérifier l’environnement (et un projet de l’historique, si vous en choisissez un) et proposer des corrections. Voir [Diagnostic](DIAGNOSTIC.md).

Actions : lire les constats, copier un exécutable ou ses arguments, appliquer une correction ou « Tout corriger » après confirmation, comparer avec les versions publiées de .NET, Node.js et npm (action séparée, lancée par le bouton « Consulter les versions officielles »).

Limite : l’installation d’un outil absent, comme le SDK .NET, reste manuelle.

## Documentation

À quoi elle sert : l’aide que vous lisez. Elle est embarquée dans l’application et fonctionne sans réseau.

Actions : choisir un parcours rapide (prise en main, glossaire, écrans, CLI, FAQ, dépannage, confidentialité), rechercher (sans tenir compte des accents ni de la casse), choisir un document et une section. La liste (documents et sections) et le texte défilent séparément ; choisir une section remonte au début de son texte. Les icônes **?** des autres écrans ouvrent la section concernée.

## Terminal

À quoi il sert : lancer des commandes FrameForge en lecture seule (catalogue, description, diagnostic) sans quitter l’application.

Sûreté : aucun shell système n’est exécuté ; les commandes de modification ne sont pas proposées ; entrées et sorties restent en mémoire.

## Activité

À quoi elle sert : journal local des générations, avec date et type d’événement uniquement. Aucune donnée n’est envoyée.

## Paramètres

À quoi ils servent : apparence (thème Sombre, Clair, Contraste élevé ou Système, densité, navigation repliée), accessibilité (taille du texte, réduction des animations), comportement (page d’ouverture, notifications, démarrage avec la session, icône de barre système), éditeur et terminal externes, assistant IA facultatif, raccourcis clavier, configuration (export et effacement confirmé du journal d’activité).

Disposition (section Apparence) : afficher ou masquer les entrées Services, Dépendances, Terminal et Activité de la barre latérale, et les blocs de l’Accueil (rappel « Préparer mon poste », description, reprise, état du poste). « Rétablir la disposition par défaut » réaffiche tout. Une page masquée reste accessible par la palette de commandes.

Raccourcis : Cmd/Ctrl+K ouvre la palette de commandes. La liste exacte est affichée dans Paramètres.

Sûreté : les confirmations d’actions destructives ne se désactivent pas. L’export de configuration ne contient ni l’historique des projets ni les secrets.

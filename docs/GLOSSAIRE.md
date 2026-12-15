# Glossaire

Les mots utilisés dans FrameForge, expliqués simplement. Chaque entrée indique où le mot apparaît dans l’interface.

## Framework

Une famille d’outils pour construire un type de projet (ASP.NET Core, React, FastAPI…). Le catalogue en contient 65 sous forme de fiches. Une fiche décrit le framework ; seule une fiche reliée à une recette permet de générer un projet.

Où : écrans Catalogue, Détail, Comparer.

## Recette

Description déclarative de la façon de créer un projet pour un framework : outils requis, fichiers à écrire, variables à renseigner, modules compatibles. C’est une donnée (un fichier JSON validé), pas un programme : une recette ne peut pas exécuter de script ni de commande arbitraire. Six recettes sont intégrées ; vous pouvez en créer d’autres dans Nouveau framework. Voir [les recettes](RECIPES.md).

Où : Nouveau projet, Nouveau framework. En ligne de commande, l’option `--template` désigne une recette.

## Module

Un ajout facultatif à une recette : une bibliothèque, un fichier de configuration ou un fichier statique (par exemple la journalisation console ou un accès base de données). Un module est lui aussi déclaratif. Il n’est appliqué que si vous le sélectionnez, et le plan montre précisément ce qu’il ajoute.

Où : étape 2 de Nouveau projet ; commande `frameforge catalog modules list`.

## Plan de génération

Le compte rendu, calculé avant toute écriture, de ce que FrameForge s’apprête à faire : programme et arguments lancés, fichiers créés, paquets ajoutés, outils nécessaires, accès réseau, risques et blocages éventuels. Rien n’est créé tant que vous n’avez pas approuvé le plan. Avec `--dry-run`, la CLI s’arrête après l’affichage du plan.

Où : étape 4 de Nouveau projet (« Préparer le plan »).

## Consentement réseau

Autorisation explicite que vous donnez avant qu’une opération contacte Internet. Par défaut, rien n’est envoyé ni téléchargé. Le consentement est demandé pour : télécharger le générateur React, consulter les registres de paquets et la base d’avis OSV (Dépendances), comparer les versions publiées des outils (Diagnostic, bouton « Consulter les versions officielles »), télécharger une image de service (Services), télécharger un outil (Outils). En ligne de commande, c’est l’option `--allow-network`. Le consentement ne vaut que pour l’opération en cours.

Où : case « Autoriser explicitement l’accès réseau » et cases équivalentes. Voir la [confidentialité](CONFIDENTIALITE.md).

## Modèle (préréglage)

Une sélection enregistrée : un framework et ses modules, sous un nom que vous choisissez, pour la réutiliser en un clic. Dans l’interface, on dit « modèle » ; la documentation et la CLI parlent aussi de « préréglage » (`frameforge template …`). Un modèle n’est pas une recette : il ne contient aucun fichier, il référence une recette existante. Le supprimer ne supprime aucun projet.

Où : écran Modèles ; accueil, « Démarrage rapide ».

## Service local

Un logiciel auxiliaire (aujourd’hui Mailpit, PostgreSQL, Redis) lancé dans un conteneur Docker sur votre machine pour développer : recevoir des courriels de test, disposer d’une base de données. Les services écoutent uniquement sur l’adresse locale 127.0.0.1, et leurs données sont éphémères : elles disparaissent à l’arrêt.

Où : écran Services. **Limite** : seul Mailpit se pilote depuis l’écran ; PostgreSQL et Redis se démarrent avec la commande `frameforge services`. Voir [Services](SERVICES.md).

## Diagnostic

Un contrôle de votre environnement : les outils nécessaires aux recettes sont-ils installés, quelle version, que corriger ? Il est local : il lit votre machine et ne télécharge rien (la comparaison avec les dernières versions publiées est une action séparée, soumise à consentement). Une correction n’est lancée qu’après confirmation.

Où : écran Diagnostic ; commande `frameforge doctor`. Voir [Diagnostic](DIAGNOSTIC.md).

## Instance

Un serveur FrameForge auto-hébergé, facultatif, qui partage des recettes et des modèles déclaratifs. Vous vous y connectez avec une clé d’accès, conservée dans le trousseau de votre système. Les données reçues sont mises en cache en lecture seule : elles ne s’exécutent pas et ne s’ajoutent pas automatiquement à votre catalogue. Aucune instance n’est nécessaire pour utiliser FrameForge. Voir [Instance](INSTANCE.md).

Où : Paramètres, « Instance auto-hébergée » ; commande `frameforge instance`.

## Dépendance

Une bibliothèque dont un projet a besoin (paquet NuGet, npm, Python ou Cargo). L’écran Dépendances en dresse l’inventaire à partir des fichiers du projet, sans lancer d’outil.

## Dépôt de paquets (registre)

Le site officiel qui publie les versions d’un paquet (NuGet, npm, PyPI, crates.io). Les consulter exige un consentement réseau, car le nom et la version du paquet choisi leur sont envoyés.

## OSV

Base publique d’avis de sécurité sur les paquets. Elle est interrogée uniquement avec votre consentement, pour le paquet que vous avez sélectionné.

## Boucle locale (loopback)

L’adresse 127.0.0.1 (ou `localhost`) : une connexion qui ne sort pas de votre ordinateur. Les services et le serveur de développement n’y écoutent que là, sauf configuration explicite.

## Trousseau

Le coffre de secrets de votre système (Keychain, Credential Manager, Secret Service). FrameForge y range les clés et mots de passe ; il ne les écrit jamais en clair dans un fichier.

## Épinglé (version épinglée)

Une version fixée exactement, au lieu de « la dernière ». Les images de services et certains générateurs sont épinglés pour que le résultat soit reproductible.

## Niveau de support

Indique à quel point une recette est validée : `verified`, `experimental` ou `reference`. Les six recettes intégrées sont `experimental` : elles ont été testées localement, pas sur tous les systèmes.

## Écrasement implicite

Remplacer un fichier existant sans le dire. FrameForge ne le fait jamais : une destination qui existe déjà est refusée.

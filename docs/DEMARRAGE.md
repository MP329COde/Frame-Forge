# Prise en main en 5 minutes

Ce guide vous mène de l’installation à votre premier projet généré. Il décrit uniquement ce que FrameForge fait réellement aujourd’hui ; les limites sont signalées par la mention **Limite**. Les mots techniques sont expliqués dans le [glossaire](GLOSSAIRE.md).

## Ce qu’est FrameForge

FrameForge vous aide à créer un projet de départ (une API, une application web, une application de bureau) à partir d’un catalogue local de frameworks. Tout se passe sur votre ordinateur : aucune télémétrie, aucun compte obligatoire. Rien n’est écrit sur le disque avant que vous ayez lu le plan et confirmé.

## Étape 1 : installer et lancer

Il n’existe pas encore de version publiée ni signée. Depuis les sources, avec le SDK .NET indiqué dans `global.json` :

```sh
dotnet restore FrameForge.sln
dotnet build FrameForge.sln --no-restore
dotnet run --no-build --project src/FrameForge.Desktop
```

**Limite** : des installateurs non signés sont construits par la CI ; leur installation sur un poste réel n’est pas validée partout. Voir [la distribution](DISTRIBUTION.md).

## Étape 2 : vérifier vos outils

Ouvrez **Préparer mon poste** dans le menu de gauche, puis l’onglet **Diagnostic**. L’écran liste les outils dont les recettes ont besoin (.NET, Node.js, npm, Git…) et dit lesquels sont présents. Un outil absent est une action manuelle : FrameForge ne l’installe jamais en silence. Voir le [dépannage](DEPANNAGE.md) si un outil manque.

## Étape 3 : choisir quoi construire

Deux façons de commencer :

- **Décrire** : écrivez votre idée avec vos mots (« une API en C# avec Docker »). Une analyse locale par mots-clés propose un framework et des modules. Ce n’est pas une IA distante : rien ne quitte votre machine.
- **Catalogue** : parcourez les 65 fiches, filtrez par langage ou catégorie, comparez, mettez des favoris.

**Limite** : seuls six frameworks sont générables (ASP.NET Core, Avalonia, React, FastAPI, Next.js, Tauri) et tous sont au niveau « expérimental ». Les autres fiches sont informatives.

## Étape 4 : créer le projet en quatre étapes

Ouvrez **Nouveau projet** et suivez l’assistant :

1. **Projet** : donnez un nom et choisissez le framework.
2. **Modules** : ajoutez des options prévues par la recette (journalisation, base de données…).
3. **Destination** : choisissez le dossier parent. Le dossier du projet ne doit pas déjà exister : FrameForge n’écrase jamais rien.
4. **Vérification** : cliquez sur **Préparer le plan**, lisez-le, cochez « J’ai vérifié la destination et j’approuve ce plan », puis générez.

Si la recette doit télécharger quelque chose (React télécharge le générateur Vite), une case **Autoriser explicitement l’accès réseau** apparaît. Sans elle, rien n’est téléchargé. Voir [Consentement réseau](GLOSSAIRE.md#consentement-réseau).

## Étape 5 : après la génération

FrameForge crée le projet, l’ajoute à **Projets** et affiche le journal de génération. Il ne restaure pas les dépendances : lancez vous-même `dotnet restore` ou `npm install` quand vous le souhaitez. Le README du projet généré indique la suite.

## Le même travail en ligne de commande

```sh
frameforge new mon-api --template asp-net-core --dry-run
frameforge new mon-api --template asp-net-core --yes --non-interactive
```

`--dry-run` affiche le plan sans rien créer. Toutes les commandes sont décrites dans le [guide CLI](CLI.md).

## Pour aller plus loin

- Comprendre chaque écran : [guide des écrans](ECRANS.md).
- Un mot inconnu : [glossaire](GLOSSAIRE.md).
- Une question fréquente : [FAQ](FAQ.md).
- Ce qui est envoyé ou non sur le réseau : [confidentialité](CONFIDENTIALITE.md).
- État réel des fonctions et limites : [avancement](AVANCEMENT.md).

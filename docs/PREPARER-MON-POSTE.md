# Guide : Préparer mon poste

L’assistant **Préparer mon poste** vérifie les outils dont FrameForge a besoin (SDK .NET, Node.js, Yarn, pnpm, Git, Python, Rust, Go, Java, PHP, Docker…), puis vous propose, si vous le souhaitez, de les installer. Il s’ouvre au premier lancement et reste disponible à tout moment depuis le menu **Préparer mon poste**, l’Accueil et le Diagnostic. La même chose existe en ligne de commande avec `frameforge setup`.

## Préparer mon poste

L’assistant suit quatre étapes :

1. **Analyse.** FrameForge détecte réellement chaque outil : présent (avec sa version), absent ou trop ancien. Rien n’est modifié et rien n’est téléchargé pendant l’analyse.
2. **Choix.** Pour chaque outil manquant, vous comparez les méthodes disponibles sur votre système et vous choisissez, ou vous ignorez l’outil.
3. **Installation.** Elle ne démarre qu’après vos confirmations. Une progression réelle et un journal lisible s’affichent, avec un bouton **Annuler**.
4. **Récapitulatif.** Vous voyez ce qui a réussi, ce qui n’a pas été fait et ce qu’il reste à faire (par exemple ouvrir un nouveau terminal).

Rien n’est obligatoire. **Ignorer cet outil**, **Ignorer pour l’instant** et **Terminer sans rien installer** sont toujours disponibles. Ce choix n’est pas une erreur : l’application reste pleinement utilisable.

## Les méthodes expliquées simplement

Chaque méthode porte une étiquette :

- **Recommandé** : le paquet officiel ou le gestionnaire de paquets de votre système (Homebrew, winget). Le plus simple et le plus courant.
- **Plus flexible** : un gestionnaire de versions (nvm, fnm, Volta pour Node.js ; uv pour Python ; rustup pour Rust) ou le script officiel de l’éditeur. Pratique pour garder plusieurs versions côte à côte.
- **Manuel** : FrameForge ne lance pas la méthode (droits administrateur, interface graphique ou script impossible à vérifier). La commande officielle est affichée et vous pouvez la copier.

Pour chaque méthode, le plan indique les commandes exactes, les sites contactés, ce qui est modifié sur votre machine (dossiers, PATH, profil du shell), les droits nécessaires, la durée indicative, la façon de désinstaller et le lien vers la documentation officielle avec sa date de vérification.

## Ce que FrameForge fait et ne fait pas

- Il télécharge uniquement depuis les sites officiels prévus, en HTTPS. Les scripts téléchargés (nvm, fnm, dotnet-install, uv, rustup) sont vérifiés par une empreinte SHA-256 épinglée : si l’empreinte diffère, rien n’est exécuté.
- Il demande deux accords distincts : la confirmation de la méthode et l’autorisation réseau, valables pour cette installation seulement.
- Il ne lance jamais de commande d’administration ni de `sudo` : ces méthodes restent manuelles.
- Il ne modifie votre profil shell (`.zshrc`, `.bashrc`…) que si vous acceptez, après l’affichage du diff exact ; une sauvegarde est créée et rien n’est écrasé. Sinon, il vous donne les lignes à copier.
- Il ne collecte aucune télémétrie. Le journal local `setup-journal.jsonl` reste sur votre machine.

## Si je refuse un outil

Vous pouvez refuser n’importe quel outil, nvm compris. Vous serez simplement plus limité : l’assistant indique, à partir des recettes réelles du catalogue, ce qui ne pourra pas être généré (par exemple, sans Node.js, les recettes qui l’exigent). Le catalogue, le diagnostic et les recettes qui n’en dépendent pas restent disponibles. Les refus sont mémorisés pour ne pas vous redemander à chaque lancement ; un rappel discret reste visible sur l’Accueil. **Effacer mes refus mémorisés** (ou `frameforge setup reset`) rétablit toutes les propositions.

## En ligne de commande

```text
frameforge setup                       # analyse et propositions, sans rien installer
frameforge setup --json                # même chose, pour un script
frameforge setup plan node --method node-brew
frameforge setup install node --method node-brew --dry-run
frameforge setup install node --method node-brew --allow-network --yes
frameforge setup skip node             # ignorer un outil et lire les limites
frameforge setup reset                 # effacer les refus mémorisés
```

Voir [le guide de la ligne de commande](CLI.md) et [les outils](TOOLS.md) pour le détail.

## Problèmes fréquents

- **L’outil est installé mais non détecté.** Ouvrez un nouveau terminal ou redémarrez FrameForge pour que le PATH soit relu, puis relancez l’analyse.
- **La méthode est grisée.** Un prérequis manque (par exemple Homebrew sous macOS ou winget sous Windows) : installez-le d’abord, ou choisissez une autre méthode.
- **L’empreinte ne correspond pas.** Rien n’a été exécuté. Le fichier officiel a peut-être changé : consultez la documentation officielle de l’outil.

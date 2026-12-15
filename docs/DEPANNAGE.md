# Dépannage

Pour chaque problème : ce que vous voyez, pourquoi, ce que vous pouvez faire. En cas de doute, commencez par l’écran **Diagnostic** ou par `frameforge doctor`.

## Un outil est manquant

Ce que vous voyez : le Diagnostic ou le plan indique qu’un outil est absent (par exemple `dotnet`, `node`, `npm`, `git`), ou que sa version est insuffisante.

Pourquoi : la recette choisie a besoin de cet outil et FrameForge ne le trouve pas dans son environnement. Une application lancée depuis le menu de votre système peut avoir un PATH différent de celui de votre terminal.

Que faire :
- Installez l’outil par le moyen officiel de votre système, puis cliquez sur Actualiser (ou relancez `frameforge doctor`). FrameForge n’installe jamais un outil absent en silence, et l’installation du SDK .NET reste manuelle.
- Si l’outil est installé mais non vu, relancez FrameForge depuis un terminal où la commande fonctionne.
- Pour gérer des versions de Node.js, Python ou Rust avec fnm, uv ou rustup, utilisez l’écran Outils : voir [Outils](TOOLS.md).

## Docker est arrêté ou inaccessible

Ce que vous voyez : dans Services, « Inventaire du profil indisponible ou non vérifié » ou une erreur du moteur ; aucun service ne démarre.

Pourquoi : FrameForge parle uniquement au moteur Docker local, par le socket `/var/run/docker.sock` (macOS et Linux). Docker éteint, absent ou sans accès à ce socket donne cet état. Podman et Windows ne sont pas pris en charge.

Que faire :
- Démarrez Docker Desktop (ou le service Docker), attendez qu’il soit prêt, puis cliquez sur Actualiser.
- Vérifiez dans un terminal que `docker ps` répond.
- Si le socket n’existe pas à cet emplacement, FrameForge ne peut pas l’utiliser : le moteur est limité à cet emplacement.

## Un port est occupé

Ce que vous voyez : le démarrage d’un service échoue.

Pourquoi : les services utilisent des ports fixes de la boucle locale : 1025 et 8025 pour Mailpit, 5432 pour PostgreSQL, 6379 pour Redis. Si un autre programme les occupe, Docker ne peut pas les publier.

Que faire :
- Arrêtez le programme qui occupe le port (par exemple une autre instance de PostgreSQL), puis relancez.
- FrameForge supprime lui-même le conteneur créé à moitié par le démarrage échoué, uniquement s’il lui appartient. Si un conteneur d’un autre profil traîne, gérez-le manuellement avec Docker.

## La destination existe déjà

Ce que vous voyez : le plan est bloqué par un conflit sur la destination.

Que faire : choisissez un autre nom de projet ou un autre dossier parent. FrameForge n’écrase jamais un dossier existant.

## La génération React ne démarre pas

Pourquoi : React télécharge le générateur Vite et exige un consentement réseau.

Que faire : cochez « Autoriser explicitement l’accès réseau » (ou ajoutez `--allow-network` en ligne de commande), puis régénérez. Vérifiez aussi que Node.js et npm sont installés.

## Le modèle Avalonia échoue

Pourquoi : la recette Avalonia demande que le modèle officiel soit déjà installé.

Que faire : lancez `dotnet new install Avalonia.Templates@12.2.1`, puis recommencez.

## La consultation des registres échoue ou est « hors ligne »

Pourquoi : sans consentement réseau, seules les données locales sont affichées. Avec le consentement, un registre peut aussi être indisponible ; les résultats restent alors « non vérifiés » plutôt que supposés sains.

Que faire : cochez l’autorisation, vérifiez votre connexion, réessayez. Vous pouvez travailler avec les seules données locales.

## Aucun éditeur ou terminal n’est détecté

Pourquoi : FrameForge ne cherche que dans des emplacements d’installation fixes (voir Paramètres) : un éditeur installé ailleurs n’est pas détecté.

Que faire : installez l’éditeur dans un emplacement habituel, puis actualisez la liste.

## L’interface ou un texte est trop petit

Allez dans Paramètres, section Accessibilité : réglez la taille du texte, choisissez le thème Contraste élevé, ou réduisez les animations.

## Je ne trouve pas l’information

Utilisez la recherche de l’écran Documentation (elle ignore accents et casse), ou lisez la [FAQ](FAQ.md) et le [glossaire](GLOSSAIRE.md).

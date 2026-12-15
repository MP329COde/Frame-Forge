# ADR 0004 : installation assistée des outils, toujours facultative

- Statut : accepté.
- Date : 2026-12-15 (les URL de la matrice ont été vérifiées ce jour-là).
- Remplace : la règle de [TOOLS.md](../TOOLS.md) selon laquelle « FrameForge n'installe jamais de gestionnaire de versions ».

## Contexte

Jusqu'ici, FrameForge inventoriait les outils (SDK .NET, Node.js, Yarn, Git…) et indiquait ceux qui manquaient, sans jamais en installer : l'utilisateur devait chercher lui-même la bonne commande pour son système. La demande est maintenant d'analyser le poste, de proposer l'installation de ce qui manque par plusieurs méthodes (paquet officiel, gestionnaire de versions comme nvm, installeur officiel) et de l'exécuter avec accord, tout en restant simple, documenté et honnête.

## Décision

1. **Une matrice déclarative** (`catalog/toolchains/toolchains.json`, schéma `catalog/schema/toolchains.schema.json`, validation stricte par `ToolchainCatalog`) décrit, par outil et par système (macOS, Windows, Linux), des méthodes classées : paquet officiel ou gestionnaire du système (Homebrew, winget, Corepack), gestionnaire de versions (nvm, fnm, Volta, uv, rustup), installeur officiel, ou guide manuel. Chaque méthode déclare prérequis, droits, réseau, éléments modifiés, durée, désinstallation, URL officielle et date de vérification.
2. **Un moteur d'installation** (Infrastructure) construit un plan complet avant toute action (commandes exactes, hôtes réseau, éléments modifiés), exige une confirmation de la méthode et un consentement réseau distinct, propose `--dry-run`, borne la sortie, accepte l'annulation, applique un délai maximal et tient un journal local.
3. **Un assistant « Préparer mon poste »** (bureau) et `frameforge setup` (CLI) présentent l'analyse réelle et les méthodes. L'assistant s'ouvre au premier lancement, sans retarder l'ouverture de la fenêtre, et reste rejouable depuis le menu, l'Accueil et le Diagnostic.

## Garde-fous

- **Données, pas scripts.** Une méthode est une suite d'étapes typées : `exec` (exécutable de la liste blanche `brew`, `winget`, `corepack` et arguments constants), `shell` (texte constant passé à `bash -c`, sans argument ni interpolation), `download-script` ou `download-binary`. Aucune valeur provenant de l'utilisateur n'est interpolée.
- **Vecteurs.** Les processus sont lancés avec un exécutable et des arguments séparés (`InstallVectorPolicy`). Tout autre exécutable, tout argument contenant `$`, `;`, `|`, `&`, un backtick ou une accolade, et toute variable d'environnement hors liste (`PROFILE`, `UV_NO_MODIFY_PATH`, `INSTALLER_NO_MODIFY_PATH`, `DOTNET_CLI_TELEMETRY_OPTOUT`) est refusé. Le moteur n'exécute que des étapes présentes dans la matrice embarquée.
- **Sources officielles et intégrité.** Les téléchargements sont en HTTPS, depuis une liste fermée d'hôtes officiels, à une version épinglée, avec une empreinte SHA-256 épinglée dans la matrice : si l'empreinte diffère, rien n'est exécuté. Les scripts sans version épinglable (get.volta.sh, bun.sh/install, deno.land/install.sh, get.sdkman.io, get.pnpm.io, installeur Homebrew) restent des méthodes manuelles : la commande officielle est affichée et copiable.
- **Pas d'élévation.** Une méthode qui exige les droits administrateur (apt, dnf, Docker Desktop, installeurs pkg manuels) n'est jamais exécutée : elle est présentée comme « Installation manuelle requise ».
- **nvm.** nvm est une fonction du shell, pas un exécutable. Il est installé par son script officiel v0.42.0 (empreinte vérifiée) avec `PROFILE=/dev/null`, puis l'installation de Node.js LTS utilise un script constant `bash -c` sans paramètre.
- **Profil du shell.** Il n'est modifié que sur acceptation explicite, après l'affichage du diff exact, avec une sauvegarde horodatée créée sans écrasement, un contrôle que le fichier n'a pas changé depuis l'aperçu, et le refus des liens symboliques. Sinon, les lignes sont proposées à la copie.
- **Pas de télémétrie.** Le journal (`setup-journal.jsonl`) et les choix (`setup-choices.json`) restent locaux. Les installateurs eux-mêmes (Homebrew, dotnet) reçoivent leurs variables de désactivation de télémétrie.
- **Vérification.** Après installation, le diagnostic est relancé ; si l'outil n'est pas encore visible, l'assistant indique qu'un nouveau terminal est nécessaire.

## Règle de refus

Aucune étape n'est obligatoire. L'utilisateur peut refuser n'importe quel outil (nvm compris) ou tout refuser (« Terminer sans rien installer »). Le refus est mémorisé par outil pour ne pas réafficher l'assistant à chaque lancement, et peut être effacé (bouton ou `frameforge setup reset`). Les limites sont calculées à partir des outils réellement requis par les recettes du catalogue (`ToolLimitationAdvisor`) : une recette dépendant d'un outil absent ou ignoré reste visible, désactivée avec une explication et un lien « Installer ou configurer cet outil » ; le catalogue, le diagnostic et les recettes non concernées restent disponibles.

## Conséquences

- La matrice doit être revérifiée à chaque changement des documentations officielles ; les empreintes épinglées doivent être renouvelées avec les versions (tests sur le format, vérification manuelle du contenu).
- Un outil installé par un gestionnaire de versions n'est visible dans le PATH qu'après un nouveau terminal ; l'assistant le dit.
- Les installateurs système (DMG, deb, Inno Setup) n'installent toujours aucun outil : voir [DISTRIBUTION.md](../DISTRIBUTION.md).
- Limites actuelles : les méthodes `apt`, `dnf` et Docker sont documentées mais non exécutées ; seuls Homebrew et winget (non testé sur ce poste) et les scripts épinglés sont automatisés ; l'essai réel a porté sur nvm dans un dossier temporaire.

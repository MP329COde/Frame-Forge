# Outils et versions locales

`frameforge tools` inventorie l'environnement réellement détecté et prend en charge les gestionnaires déjà présents : `fnm` pour Node.js, `uv` pour Python et `rustup` pour Rust. Les commandes `tools add|update|use` ne s'appliquent qu'à ces gestionnaires déjà installés, ne configurent ni PATH ni profil utilisateur et ne changent jamais de version par défaut.

> Évolution : depuis l'[ADR 0004](adr/0004-installation-assistee-des-outils.md), FrameForge peut aussi **proposer et exécuter l'installation des outils eux-mêmes et de leurs gestionnaires** (nvm, fnm, uv, rustup…) via l'assistant « Préparer mon poste » et `frameforge setup`, avec consentement explicite à chaque étape, sources officielles uniquement et intégrité vérifiée. L'ancienne règle « FrameForge n'installe jamais de gestionnaire de versions » est donc levée ; elle est remplacée par les garde-fous ci-dessous. Tout reste facultatif.

## Préparer mon poste : méthodes d'installation

La matrice `catalog/toolchains/toolchains.json` (schéma `catalog/schema/toolchains.schema.json`, vérifiée le 2026-12-15) classe, pour chaque outil et système, des méthodes :

| Étiquette | Signification | Exemples |
| --- | --- | --- |
| Recommandé | Paquet officiel ou gestionnaire du système | `brew install node`, `winget install OpenJS.NodeJS.LTS`, `corepack enable yarn` |
| Plus flexible | Gestionnaire de versions ou script officiel épinglé | nvm, fnm, uv, rustup-init, `dotnet-install` |
| Manuel | Non exécuté par FrameForge : droits administrateur, interface graphique ou script non vérifiable | `sudo apt-get install …`, Docker Desktop, installeur Homebrew |

Outils couverts : SDK .NET 10, Node.js et npm, Yarn, pnpm, Bun, Deno, Python, uv, pip, Rust, Go, Java, PHP, Composer, Git, Docker, Podman, Homebrew, winget, nvm, fnm, Volta, Corepack. Un outil sans méthode pour le système courant est signalé « Installation manuelle requise » avec le lien officiel.

Garde-fous : plan complet avant action ; confirmation par méthode et consentement réseau distincts ; `--dry-run` ; sortie bornée, annulation et délai maximal ; journal local ; exécutables de liste blanche (`brew`, `winget`, `corepack`, `bash`, `powershell`) avec arguments séparés ; téléchargements HTTPS depuis des hôtes officiels, version et empreinte SHA-256 épinglées ; jamais de `sudo` ; profil shell modifié seulement après accord, diff exact et sauvegarde. Les scripts d'installation officiels ne sont pas modifiés ; nvm est installé avec `PROFILE=/dev/null` pour qu'il ne touche pas au profil.

Si vous refusez un outil, l'application reste utilisable : les recettes qui en dépendent sont désactivées avec une explication, le reste fonctionne. Voir le [guide utilisateur](PREPARER-MON-POSTE.md) et [`frameforge setup`](CLI.md).

## Inventaire

```text
frameforge tools list
frameforge tools list --json
```

La liste exécute les vérifications locales du diagnostic partagé : elle affiche leur résultat réel, les versions détectées et les inventaires des trois gestionnaires. Une commande absente ou une sortie non reconnue reste indiquée comme indisponible ; aucune valeur n'est simulée.

## Installer ou mettre à jour une version exacte

```text
frameforge tools add fnm 22.11.0 --dry-run
frameforge tools add fnm 22.11.0 --allow-network --yes
frameforge tools update uv 3.13.2 --allow-network --yes
frameforge tools add rustup 1.85.0-aarch64-apple-darwin --allow-network --yes
```

`add` et `update` utilisent uniquement le vecteur de commande approuvé du gestionnaire sélectionné ; les deux installent la version exacte, et `rustup` reçoit `--no-self-update`. Les valeurs flottantes (`latest`, `stable`), versions partielles, cibles Rust non autorisées et gestionnaires absents sont refusés. `--dry-run` n'exécute rien. Une opération réelle exige à la fois `--allow-network` et une confirmation (`--yes` ou confirmation interactive). Les versions restent gérées par `fnm`, `uv` ou `rustup` ; FrameForge n'effectue aucune écriture directe dans leurs répertoires.

## Épingler une version dans un projet

```text
frameforge tools use fnm 22.11.0 --project "/chemin/absolu/vers/projet" --dry-run
frameforge tools use fnm 22.11.0 --project "/chemin/absolu/vers/projet" --yes
```

`--project` est obligatoire et doit désigner un dossier local existant, absolu et explicitement choisi. `use` ne lance aucun gestionnaire et écrit seulement un fichier de version reconnu dans ce dossier :

| Gestionnaire | Fichier créé si aucun n'existe | Fichiers reconnus |
| --- | --- | --- |
| `fnm` | `.nvmrc` | `.nvmrc`, `.node-version` |
| `uv` | `.python-version` | `.python-version` |
| `rustup` | `rust-toolchain.toml` | `rust-toolchain.toml`, `rust-toolchain` |

Si plusieurs fichiers reconnus coexistent, la commande s'arrête pour éviter un choix ambigu. Un fichier identique est laissé inchangé. Tout remplacement d'un fichier différent exige une confirmation et l'empreinte actuelle affichée par `--dry-run` :

```text
frameforge tools use fnm 22.11.0 --project "/chemin/absolu/vers/projet" --dry-run
frameforge tools use fnm 22.11.0 --project "/chemin/absolu/vers/projet" --expected-sha256 <empreinte> --yes
```

Les liens symboliques et points de réanalyse dans le chemin ciblé ou sur les fichiers reconnus sont refusés. `use` ne modifie ni PATH, ni profil, ni version globale/par défaut, ni fichier en dehors du projet choisi. Le fichier épinglé est une préférence de projet : la présence du gestionnaire ou de la version n'est pas supposée par cette commande.

Les opérations d'installation/téléchargement et l'écriture d'un nouveau fichier ne doivent être lancées qu'après vérification du plan. En mode non interactif, fournissez explicitement les consentements requis ; aucun changement n'est effectué par défaut.

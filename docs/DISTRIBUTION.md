# Préparation de distribution

Ce guide décrit une préparation locale ou des artefacts temporaires de workflow,
pas une publication. Aucune release GitHub, aucun tag, dépôt NuGet ou déploiement
Pages n'est créé. Les artefacts de workflow expirent après sept jours.

Ces sorties ne sont **pas prêtes à être redistribuées** : les licences et
notices des dépendances transitives ne sont pas toutes copiées. L'audit et le
travail restant sont décrits dans [DEPENDENCIES.md](DEPENDENCIES.md).

## Outil .NET

Avec le SDK .NET 10 du dépôt, depuis sa racine :

```sh
dotnet pack src/FrameForge.Cli/FrameForge.Cli.csproj --configuration Release \
  --artifacts-path "$PWD/artifacts/distribution-build" --output artifacts/tool
dotnet tool install FrameForge.Cli --tool-path artifacts/tool-bin --source "$PWD/artifacts/tool"
artifacts/tool-bin/frameforge --version
artifacts/tool-bin/frameforge catalog show asp-net-core
artifacts/tool-bin/frameforge catalog modules show db
```

Le répertoire `artifacts/distribution-build` isole les restaurations et les
sorties intermédiaires des `obj` et `bin` communs ; utilisez un répertoire
distinct pour chaque préparation concurrente.

Le dossier de sortie et le chemin d'installation doivent être propres : ne
réutilisez pas un ancien paquet de même version. `--source` limite l'installation
à cette source locale. Sous Windows, adaptez les chemins et invoquez
`artifacts/tool-bin/frameforge.exe`. L'outil nécessite un runtime .NET 10
compatible ; certaines opérations de génération nécessitent aussi le SDK et les
outils indiqués par `doctor`. Il inclut ses catalogues et son `global.json`.
La version provient du projet CLI ; aucune version n'est créée automatiquement.

## Installateurs

Le job **Installateur** de la CI (`.github/workflows/ci.yml`) construit, installe, exécute puis désinstalle un installateur par système, sur une machine réelle de ce système, et conserve le résultat sept jours (artefacts `installateur-*`). Rien n'est publié. Les installateurs ne sont **ni signés ni notariés** : macOS demande une confirmation au premier lancement, Windows SmartScreen affiche un avertissement.

| Système | Script | Contenu | Installation |
|---|---|---|---|
| macOS | `tools/distribution/create-macos-dmg.sh` | `FrameForge.app` (icône, version) et lien vers Applications | glisser l'application dans Applications |
| Linux | `tools/distribution/create-linux-deb.sh` | Desktop et CLI dans `/opt/frameforge`, commandes `frameforge` et `frameforge-desktop`, entrée de menu | `sudo apt install ./frameforge_0.1.0_amd64.deb` |
| Windows | `tools/distribution/windows/FrameForge.iss` (Inno Setup 6) | Desktop et CLI, raccourcis, ajout facultatif de `frameforge` au PATH utilisateur | double-clic, sans droits administrateur |

Construction locale sur macOS, après `dotnet publish src/FrameForge.Desktop -c Release -r osx-arm64 --self-contained true -o artifacts/desktop-osx` :

```sh
FRAMEFORGE_VERSION=0.1.0 bash tools/distribution/create-macos-dmg.sh artifacts/desktop-osx artifacts/FrameForge.dmg
```

La version suit `FRAMEFORGE_VERSION` (forme `X.Y.Z`). Chaque installateur est accompagné d'un fichier `.sha256`. Seules les cibles osx-arm64, linux-x64 et win-x64 sont construites en CI ; les autres architectures utilisent les mêmes scripts mais n'ont pas été exécutées. Les installateurs n'installent ni .NET, ni Node.js, ni Docker : `frameforge doctor` indique les outils manquants.

### Outils manquants : ce qui est automatisé et ce qui ne l'est pas

Les installateurs système (DMG, deb, Inno Setup) **n'installent aucun outil à l'insu de l'utilisateur** : ils ne copient que FrameForge. Aucune page d'installateur ne lance l'assistant (non fait).

- **Automatisé par l'application.** Au premier démarrage, FrameForge ouvre l'assistant « Préparer mon poste » (après l'affichage de la fenêtre principale) s'il n'a jamais été terminé ni ignoré. Il analyse réellement le poste et ne propose que des méthodes officielles, chacune exécutée après confirmation et consentement réseau. Le même assistant est rejouable depuis le menu, l'Accueil et le Diagnostic ; `frameforge setup` fait de même en CLI. Voir [Préparer mon poste](PREPARER-MON-POSTE.md).
- **Non automatisé.** Les méthodes exigeant les droits administrateur (`apt`, `dnf`, Docker Desktop…) et les scripts sans empreinte épinglable restent manuelles : la commande officielle est affichée et copiable. Aucun `sudo` n'est lancé.
- **Désinstallation.** Désinstaller FrameForge ne désinstalle aucun outil installé par l'assistant ; le plan de chaque méthode indique comment le retirer.
- **Limite.** Les installateurs ne sont pas signés ; l'assistant n'a pas été exécuté depuis un installateur sur les trois systèmes.

## Préparation manuelle

Le workflow **Préparation manuelle de distribution** ne se déclenche que par
`workflow_dispatch`, depuis le commit/branche sélectionné dans GitHub Actions.
Il crée le paquet outil et compile la CLI et Desktop autonomes pour `linux-x64`,
`linux-arm64`, `osx-x64`, `osx-arm64`, `win-x64` et `win-arm64` sur Linux.
Chaque produit et cible est fourni dans une archive `tar.gz` avec son fichier
`SHA256SUMS`, séparément du paquet outil. Les archives Desktop contiennent les
fichiers de publication bruts, pas d'installateur ni de bundle `.app`. Le
workflow ne construit pas le serveur ou le site. Une compilation croisée ne
prouve pas le fonctionnement sur l'OS et l'architecture cibles : seule la CLI
Linux x64 est exécutée par le workflow ; Desktop ne l'est pas. Le workflow n'a
pas encore été exécuté à distance.

Pour préparer une cible localement, dans un dossier de sortie inexistant :

```sh
dotnet publish src/FrameForge.Cli/FrameForge.Cli.csproj --configuration Release \
  --runtime osx-arm64 --self-contained true \
  --artifacts-path "$PWD/artifacts/distribution-build" --output artifacts/cli-osx-arm64
```

Remplacez le RID par l'une des six valeurs ci-dessus. La restauration peut
télécharger les packs runtime. L'exécutable autonome et tous les fichiers de
son dossier doivent rester ensemble ; il ne remplace pas le SDK nécessaire à
certaines opérations. Vérifiez le contenu et exécutez les tests sur chaque
plateforme avant toute distribution. La matrice ne signe aucun fichier.

Les anciennes archives CLI et le paquet outil dans `artifacts/prepared/`
précèdent le commit `f7ee7a7` : leurs sommes ne garantissent pas qu'ils
correspondent aux sources actuelles. Il faut les régénérer avant utilisation.
Un paquet CLI rafraîchi depuis l'arbre de travail est disponible dans
`artifacts/distribution-final/tool/` : somme vérifiée, installation locale,
version et lecture d'un module vérifiées sur macOS ARM64. Les anciennes
archives CLI n'ont pas été régénérées.

### Desktop autonome local

Exemple depuis la racine sur macOS, dans un répertoire **inexistant** ; la
restauration peut télécharger les packs nécessaires :

```sh
set -e
mkdir artifacts/desktop-preparation
for rid in linux-x64 linux-arm64 osx-x64 osx-arm64 win-x64 win-arm64; do
  dotnet publish src/FrameForge.Desktop/FrameForge.Desktop.csproj \
    --configuration Release --runtime "$rid" --self-contained true \
    --artifacts-path "$PWD/artifacts/distribution-build" \
    --output "artifacts/desktop-preparation/publish/$rid"
  mkdir "artifacts/desktop-preparation/$rid"
  tar -czf "artifacts/desktop-preparation/$rid/frameforge-desktop-$rid.tar.gz" \
    -C "artifacts/desktop-preparation/publish/$rid" .
  (cd "artifacts/desktop-preparation/$rid" && \
    shasum -a 256 "frameforge-desktop-$rid.tar.gz" > SHA256SUMS && \
    shasum -a 256 -c SHA256SUMS)
done
```

Arrêtez la préparation si une commande échoue ; pour reprendre, choisissez un
nouveau répertoire. Sous Linux, `sha256sum` remplace `shasum -a 256`. Sous
Windows, extrayez les archives avec un outil conservant les fichiers ensemble.
Ces archives ne comprennent pas le SDK .NET ni npm : la génération de projets
peut nécessiter des outils externes. Leurs exécutables et dépendances doivent
rester dans leur dossier ; aucune signature de distribution n'est appliquée.

Pour préparer, sur Mac, un bundle local non signé avec une publication macOS
correspondant à l'architecture de la machine :

```sh
bash tools/distribution/create-macos-bundle.sh \
  artifacts/desktop-preparation/publish/osx-arm64 \
  artifacts/desktop-preparation/FrameForge.app
plutil -lint artifacts/desktop-preparation/FrameForge.app/Contents/Info.plist
```

Le script refuse une destination existante. Il copie toute la publication
dans `Contents/MacOS`, à côté de l'exécutable, pour conserver catalogue,
ressources et bibliothèques. Ce bundle de préparation, sans icône ni signature
Developer ID ni notarisation, n'est pas un installateur prêt à distribuer.
Ses métadonnées de version sont fixes et ne constituent pas une version de
release. Les archives du workflow ne contiennent pas ce bundle.

Les six publications et archives Desktop ont été préparées localement sur
macOS ARM64 dans `artifacts/distribution-final/`, avec sommes SHA-256
vérifiées. Seule la variante macOS ARM64 a fait l'objet du lancement confiné
décrit ci-dessous ; aucune exécution native Linux, Windows ou macOS x64 n'est
revendiquée. Ces sorties locales ignorées par Git ne sont pas une release.

### Limite REL-05

Un lancement par Finder ou Launch Services peut recevoir un `PATH` différent
du terminal. Les diagnostics et la génération recherchent notamment `dotnet`
et `npm` dans l'environnement du processus ; un outil disponible uniquement
dans le profil du shell peut donc rester introuvable. Ne pas modifier le `PATH`
global ni déduire leur disponibilité de la compilation. Vérifier séparément
le démarrage, le diagnostic et une génération sur chaque environnement cible.

Sur macOS ARM64, un bundle de test local basé sur la publication Desktop a
été lancé par `open -n -g` et son processus est resté actif pendant dix
secondes, puis a été arrêté. Pour éviter l'accès aux données FrameForge réelles,
un lanceur de test utilise `sandbox-exec` : écritures autorisées uniquement
sous `artifacts/distribution-final`, lecture de
`~/Library/Application Support/FrameForge` refusée, `HOME` et `TMPDIR` de test.
La fenêtre et ses interactions n'ont pas été vérifiées, sans capture ni accès
aux autorisations d'accessibilité. Ce test n'est pas une validation Finder :
`open` a hérité du `PATH` du terminal.

Un second lancement identique avec `PATH=/usr/bin:/bin:/usr/sbin:/sbin` imposé
a également maintenu le processus actif, puis l’a arrêté. Depuis, le résolveur
macOS recherche les installations standard .NET/Node/npm sans profil shell ;
npm utilise Node absolu en repli. Les tests de résolution et deux générations
CLI autonomes réelles (Web API et React) ont réussi avec ce PATH restreint et
un profil isolé. Ce n’est ni une mesure du PATH réel de Finder ni une
vérification visuelle du diagnostic Desktop.

Un bundle autonome supplémentaire, compilé depuis le snapshot Git immuable
`b9ac332`, a démarré depuis
`artifacts/live-b9ac332/FrameForge.app` avec le même PATH restreint.
Son processus natif est resté actif, sans erreur dans le journal initial.
Son profil et toutes ses écritures sont confinés dans
`artifacts/live-b9ac332/profile` ; la lecture du profil FrameForge réel est
refusée. Il est donc volontairement distinct des données normales du poste.
Aucune interaction visuelle ni inspection du bureau partagé n’a été effectuée.
Ce snapshot ne contient pas les développements ultérieurs. REL-05 reste
ouvert : diagnostic et génération à confirmer depuis un vrai lancement Finder.

## Vérification SHA-256

Dans le dossier de l'artefact téléchargé, sous Linux :

```sh
sha256sum -c SHA256SUMS
```

Sous macOS, utilisez `shasum -a 256 -c SHA256SUMS`. La somme détecte une
altération par rapport au fichier de référence, mais ne prouve pas son origine :
vérifiez aussi l'authenticité du fichier de sommes par un canal de confiance.

## Signature et notarisation : étapes futures

Les artefacts produits ici ne sont **ni signés ni notariés**. Les sommes ne
remplacent pas une signature. Avant toute distribution, définir les identités,
la gestion et la rotation des clés, les vérifications et l'autorisation de
publication ; conserver les clés privées dans un dispositif ou trousseau
sécurisé, jamais dans le dépôt, les journaux ou les artefacts.

- **Windows** : un responsable pourra signer les exécutables avec un certificat
  de signature de code valide et un service d'horodatage fiable, puis vérifier
  la signature sur Windows avec les outils Microsoft. Aucune signature
  Authenticode n'est configurée ici.
- **macOS** : prévoir un produit et une structure de distribution adaptés,
  signer tous les composants natifs avec une identité Developer ID et les
  options requises, soumettre à Apple avec `notarytool`, contrôler le résultat,
  puis agrafer et vérifier sur un Mac propre lorsque le format le permet.
  Une archive brute n'est pas automatiquement agrafable ; ni compte Apple ni
  identifiant de trousseau ne sont configurés ici.
- **Linux et sommes** : définir une politique de signature détachée et
  distribuer la clé publique par un canal indépendant ; vérifier signature et
  empreinte avant de faire confiance aux sommes.

Ces étapes requièrent des choix et moyens externes ; ce dépôt ne fournit ni
certificat, ni secret, ni automatisation de signature ou de notarisation.

## Contrôles de dépendances et site

Le workflow sécurité restaure avec audit NuGet direct et transitif dès le
niveau faible, puis exécute `npm audit` sur le verrou des tests navigateur.
Une alerte ou une indisponibilité des sources peut faire échouer le contrôle ;
il ne garantit pas l'absence de vulnérabilités inconnues. Dependabot propose
des mises à jour NuGet, npm et GitHub Actions selon la configuration du dépôt.
Le workflow site génère et teste le site statique, puis conserve un artefact
temporaire sans le déployer. Ces workflows n'ont pas encore été exécutés à
distance.

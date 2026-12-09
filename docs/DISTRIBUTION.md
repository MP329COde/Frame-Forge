# Préparation de distribution

Ce guide décrit une préparation locale ou des artefacts temporaires de workflow,
pas une publication. Aucune release GitHub, aucun tag, dépôt NuGet ou déploiement
Pages n'est créé. Les artefacts de workflow expirent après sept jours.

## Outil .NET

Avec le SDK .NET 10 du dépôt, depuis sa racine :

```sh
dotnet pack src/FrameForge.Cli/FrameForge.Cli.csproj --configuration Release --output artifacts/tool
dotnet tool install FrameForge.Cli --tool-path artifacts/tool-bin --source "$PWD/artifacts/tool"
artifacts/tool-bin/frameforge --version
artifacts/tool-bin/frameforge catalog show asp-net-core
artifacts/tool-bin/frameforge catalog modules show db
```

Le dossier de sortie et le chemin d'installation doivent être propres : ne
réutilisez pas un ancien paquet de même version. `--source` limite l'installation
à cette source locale. Sous Windows, adaptez les chemins et invoquez
`artifacts/tool-bin/frameforge.exe`. L'outil nécessite un runtime .NET 10
compatible ; certaines opérations de génération nécessitent aussi le SDK et les
outils indiqués par `doctor`. Il inclut ses catalogues et son `global.json`.
La version provient du projet CLI ; aucune version n'est créée automatiquement.

## Préparation manuelle

Le workflow **Préparation manuelle de distribution** ne se déclenche que par
`workflow_dispatch`, depuis le commit/branche sélectionné dans GitHub Actions.
Il crée le paquet outil et compile la CLI autonome pour `linux-x64`,
`linux-arm64`, `osx-x64`, `osx-arm64`, `win-x64` et `win-arm64` sur Linux.
Chaque cible est fournie dans une archive `tar.gz` avec son fichier
`SHA256SUMS`, séparément du paquet outil. Il ne construit pas l'application
Desktop, le serveur ou le site. Une compilation croisée ne prouve pas le
fonctionnement sur l'OS et l'architecture cibles : seul Linux x64 est exécuté
par le workflow. Le workflow n'a pas encore été exécuté à distance.

Pour préparer une cible localement, dans un dossier de sortie inexistant :

```sh
dotnet publish src/FrameForge.Cli/FrameForge.Cli.csproj --configuration Release \
  --runtime osx-arm64 --self-contained true --output artifacts/cli-osx-arm64
```

Remplacez le RID par l'une des six valeurs ci-dessus. La restauration peut
télécharger les packs runtime. L'exécutable autonome et tous les fichiers de
son dossier doivent rester ensemble ; il ne remplace pas le SDK nécessaire à
certaines opérations. Vérifiez le contenu et exécutez les tests sur chaque
plateforme avant toute distribution. La matrice ne signe aucun fichier.

Les six variantes CLI ont été produites localement sur macOS ARM64 ; seule
la variante macOS ARM64 y a été exécutée. Linux, Windows et les autres
architectures restent à vérifier en conditions réelles. Ceci ne valide pas
les binaires autonomes Desktop ni REL-05. Les archives locales et le paquet
outil de cette vérification se trouvent sous `artifacts/prepared/`, avec leurs
sommes vérifiées ; ce sont des sorties non versionnées, pas une release.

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

# Validation Desktop Linux ARM64 isolée

## Résultat local — 9 décembre 2026

DSGN-11 est **réduit, pas clos**. Sur macOS ARM64, Docker Desktop 29.9.3 exécute un conteneur Linux ARM64 (`aarch64`, noyau LinuxKit). La commande suivante a réussi avec le SDK .NET 10.0.404 :

```sh
bash tools/validation/linux-desktop-smoke/run.sh
```

Le snapshot `artifacts/live-b9ac332/source` a été comparé avant et après publication aux 381 blobs du commit Git SHA-256 `b9ac3322c90542ab61ec49317ee8ead58dcfb3362cd5cfec228f42f1daf91915` : aucune différence ni fichier supplémentaire. Publication `Release`, `linux-arm64`, autonome, avec `--artifacts-path` propre à l'exécution et sortie distincte ; restauration et compilation réussies. Le SDK a néanmoins signalé un problème de vérification des workloads, sans empêcher la publication. Le cache NuGet et le profil CLI de cette dernière exécution sont isolés dans les artefacts.

Publication d’origine : `artifacts/linux-desktop-smoke/2f8de9bff3f648d380a86b3f612a003b/publish`.
Elle a été réexécutée sans modification de Xvfb/libxcb et sous UID/GID 10001 :
`artifacts/linux-desktop-smoke/43054981f0c34063b9f1abc2ac21ddb7/`.
`publication.sha256` inventorie les fichiers fournis ; `results/` contient captures,
OCR, journaux et preuves. Le conteneur avait `network=none`, aucun port,
racine en lecture seule, toutes les capacités retirées et `no-new-privileges` ;
il a été supprimé après extraction.

Le processus a chargé `/app/Avalonia.X11.dll` et `libX11.so` (preuves dans `results/`),
et possédait la fenêtre X11 `FrameForge` (PID vérifié par `xprop`).
Dans l’affichage Xvfb privé 1440 × 900, `Ctrl+P` ouvre le catalogue et `Ctrl+,`
les paramètres. Les captures `home.png`, `catalog.png` et `settings.png` sont
produites, avec vérification OCR de « Langages » et « Apparence et navigation ».
Leurs SHA-256 sont dans `results/screenshots.sha256`. Il s’agit de vraies
fenêtres Avalonia.X11, **pas d’Avalonia Headless** ; aucune capture du bureau macOS.

## Reproduction

Prérequis : snapshot ci-dessus, commit disponible dans Git, Python 3, SDK fixé par `global.json`, Docker local accessible par `unix:///var/run/docker.sock`, accès aux registres NuGet et Debian pour la construction. Depuis la racine :

```sh
bash tools/validation/linux-desktop-smoke/run.sh
```

Pour tester ultérieurement une publication autonome `linux-arm64` déjà produite, utiliser un répertoire ne contenant que ses fichiers :

```sh
bash tools/validation/linux-desktop-smoke/run.sh chemin/vers/publication
```

Dans ce second cas, le snapshot reste vérifié, mais **la provenance de la publication fournie n'est pas déduite du snapshot** : conserver et vérifier séparément ses références de build. Son contenu est copié dans une image Docker locale et ses empreintes sont enregistrées ; ne pas fournir de données personnelles ni de secrets. Chaque exécution crée un UUID, ses propres répertoires ignorés sous `artifacts/linux-desktop-smoke/`, images étiquetées et conteneur nommé/étiqueté. Le script ne supprime que le conteneur dont il connaît l'identifiant exact et vérifie l'étiquette. Les images de validation restent dans le cache ; aucun nettoyage global n'est effectué.

Le Dockerfile déclare Debian officiel `bookworm-slim` épinglé à `sha256:e67eeead736ff7bbe258ef088bff683635c561b1fcfefad0806c1df4ab49ce0e` et les paquets nécessaires. Les versions des paquets Debian ne sont pas figées : `results/packages.txt` conserve celles de chaque exécution. Le réseau est nécessaire à la construction, mais désactivé pour **tout** le conteneur d’exécution. Aucun port, socket Docker ou dossier personnel n’est monté. Le processus s’exécute en UID/GID 10001 (`results/identity.txt`), sans capacités Linux, avec `no-new-privileges`, racine en lecture seule et espaces d’écriture privés bornés ; ce n’est pas une garantie de sécurité absolue.

Xvfb et libxcb sont les binaires Debian non modifiés. Leurs sockets/verrous
utilisent un tmpfs `/tmp` privé de 128 Mio, mode 1777 : aucun accès au `/tmp`
de l’hôte. Le profil, les résultats et le cache utilisent un tmpfs distinct
`/validation` de 512 Mio, accessible uniquement à l’UID 10001.
Xvfb conserve son verrou normal et désactive l’écoute TCP.

## Tentatives et limites

- Une première tentative a échoué avant démarrage : `docker cp` vers une racine en lecture seule. La publication a été intégrée à une image dédiée.
- Une tentative utilisait à tort `-nolock` sous non-root et une racine readonly sans tmpfs X11. La relocalisation binaire initialement tentée a été supprimée : le tmpfs `/tmp` privé suffit avec les binaires Debian normaux et un UID non-root. Les répertoires XDG privés sont créés avant lancement.
- Seuls deux raccourcis et trois états à une taille et un thème sont couverts. Pas de validation exhaustive clavier, accessibilité, lecteur d'écran, Wayland, gestionnaire de fenêtres, GPU, sélecteurs natifs, intégration système, distributions Linux non modifiées ou **Windows**. La publication finale reste à tester ; ce résultat porte uniquement sur le snapshot et les fichiers identifiés.
- La validation ne certifie pas la redistribution. Avalonia, .NET, polices et dépendances natives ont leurs propres licences ; les outils Debian ajoutent leurs avis et obligations. Examiner les licences fournies par les paquets et `DEPENDENCIES.md`, notamment les notices natives transitives, avant toute redistribution. Aucune image ni publication n’a été distribuée.

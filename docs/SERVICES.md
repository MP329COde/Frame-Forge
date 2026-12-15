# Services locaux

Le socle `ContainerServiceLifecycle`, la commande `frameforge services` et l’écran Services du bureau sont disponibles. L’écran ne pilote que Mailpit ; PostgreSQL et Redis se démarrent avec la CLI.

```text
frameforge services list [--json]
frameforge services up mailpit --dry-run
frameforge services up mailpit --allow-network --yes
frameforge services logs mailpit [--dry-run]
frameforge services down mailpit [--dry-run] --yes
```

`list` consulte réellement Docker pour l'état de Mailpit et indique les erreurs du moteur ; tous les services du catalogue sont listés. `up` demande le consentement réseau même si l'image est déjà présente et une confirmation explicite (`--yes` ou réponse interactive « oui ») ; `down` demande une confirmation. Un `--dry-run` n'exécute aucune commande, ne télécharge rien et ne demande pas de confirmation. Les journaux, susceptibles de contenir des informations privées, sont explicitement demandés et limités aux 200 dernières lignes et à 16 384 caractères par flux ; ne les partagez pas sans vérification.

Le moteur actuel est exclusivement Docker sur le socket local Unix `/var/run/docker.sock` (macOS/Linux), même si un contexte distant est configuré ; Docker absent, socket inaccessible ou plateformes non testées sont signalés. Podman et Windows ne sont pas encore pris en charge. L'image provient du catalogue épinglé par digest. Avant création, le service vérifie que l'image ne déclare pas de volume. Le conteneur utilise seulement `127.0.0.1:1025` (SMTP) et `127.0.0.1:8025` (interface web), sans volume : ses messages sont éphémères. Mailpit est réservé aux messages de test, sans authentification : les autres comptes et processus locaux ainsi que des conteneurs sur le réseau bridge peuvent y accéder.

Chaque profil possède une identité aléatoire persistée dans `FrameForge/service-owner-v2` sous son répertoire de données locales ; l'inventaire et les simulations ne la créent pas, seul un premier démarrage confirmé et autorisé réseau peut le faire. Les liens symboliques dans le chemin de cette identité sont refusés. Sa suppression ou sa perte empêche de reconnaître ses anciens conteneurs, qui ne sont jamais adoptés automatiquement. Les conteneurs de l'ancien espace de noms `default` ne sont pas migrés : ils doivent être examinés et gérés manuellement par leur propriétaire.

Le nom, les labels d'appartenance, l'image, les montages et les ports sont vérifiés avant toute lecture de journaux ou mutation ; un conteneur non conforme est refusé. Mailpit utilise l'UID/GID `10001`, une racine en lecture seule, un tmpfs `/tmp` de 16 Mio, `no-new-privileges`, aucune capacité et le réseau bridge ; ces paramètres sont également vérifiés à l'inspection. L'arrêt et la suppression ciblent ensuite l'identifiant immuable inspecté, et ne suppriment aucun volume. Les labels et l'identité de profil ne constituent pas une frontière de sécurité contre une personne disposant déjà du contrôle du moteur Docker ou du profil. Les processus sont lancés sans shell, avec vecteurs autorisés, sortie bornée et délai de cinq minutes. Une interruption ou un délai dépassé ne garantit pas l'annulation d'une opération déjà acceptée par le moteur : vérifiez l'état avant de réessayer.

## Catalogue et limites

- **Mailpit** : `axllent/mailpit:v1.34.1` épinglé par digest, licence MIT ; [image](https://hub.docker.com/r/axllent/mailpit), [licence](https://github.com/axllent/mailpit/blob/develop/LICENSE). Sans authentification.
- **PostgreSQL** : `postgres:19.0-bookworm` épinglé par digest, démarrage authentifié disponible via la CLI (`frameforge services up postgresql --allow-network --yes`). Voir « Services authentifiés » ci-dessous.
- **Redis OSS** : `redis:7.2.17-bookworm` épinglé par digest, démarrage authentifié disponible via la CLI. Redis OSS 7.2 est en support Extended jusqu'au 1 décembre 2029 selon la [politique officielle](https://redis.io/docs/latest/operate/oss_and_stack/install/version-mgmt/) ; voir la [version 7.2.17](https://github.com/redis/redis/releases/tag/7.2.17), son [COPYING BSD-3-Clause](https://github.com/redis/redis/blob/83937c51afb53e1c69661c8e1533e0e19b896fe1/COPYING) et le [registre officiel](https://hub.docker.com/v2/repositories/library/redis/tags/7.2.17-bookworm). Linux : amd64, arm/v7, arm64/v8, 386 et ppc64le selon cet index. La licence Redis ne couvre pas automatiquement les composants système Debian de l'image : leurs notices et licences propres restent à vérifier avant redistribution.
- **MinIO** : aucune image historique n'est utilisée.

## Écran du bureau

L’écran « Services » est raccordé au shell (page `ServicesScreenViewModel.PageName`) ; son activation déclenche une actualisation. Il utilise les callbacks de confirmation et de presse-papiers du shell, ainsi que l’annulation des opérations en cours. Pour un guide de dépannage (Docker arrêté, port occupé), voir [Dépannage](DEPANNAGE.md).

Validation réelle réalisée sur Docker Desktop macOS avec moteur Linux : téléchargement Mailpit durci, démarrage, inspection, HTTP et journaux, puis suppression du conteneur isolé et de la référence d'image créée pour le test. Le test optionnel `FRAMEFORGE_SERVICE_SMOKE=1 dotnet test tests/FrameForge.Infrastructure.Tests/FrameForge.Infrastructure.Tests.csproj --filter FullyQualifiedName~OptionalDockerSmokeUsesAndCleansAnIsolatedInstance` télécharge l'image et utilise les ports fixes 1025 et 8025 ; il nettoie son conteneur mais conserve l'image. Il ne faut l'exécuter qu'avec consentement réseau et ports libres. Les autres plateformes et Podman n'ont pas été validés.

## Services authentifiés (PostgreSQL, Redis)

```text
frameforge services up postgresql --allow-network --yes
frameforge services up redis --allow-network --yes
frameforge services down postgresql --yes
```

Fonctionnement : un mot de passe aléatoire de 256 bits (64 caractères hexadécimaux) est généré à chaque création de conteneur et enregistré via le trousseau natif sous la clé `frameforge.service.<service>.<identité>.<instance>` (service `com.frameforge.secrets`). Il n'est jamais affiché, journalisé ni placé dans un argument de processus. Il est transmis par un fichier créé en mode 0600 dans un dossier temporaire 0700 propre à l'opération, monté en lecture seule (`--mount type=bind,...,readonly`) : `POSTGRES_PASSWORD_FILE=/run/frameforge-secret` pour PostgreSQL, `redis-server /run/frameforge-redis.conf` (`requirepass`, `save ""`, `appendonly no`) pour Redis. Dès que le service est prêt, le fichier est écrasé de zéros puis supprimé avec son dossier ; en cas d'échec, le conteneur, le secret enregistré et le fichier sont retirés. `docker inspect` ne montre que le chemin temporaire du montage et les noms de variables non secrets.

Propriétés conservées : image épinglée sans téléchargement implicite, utilisateur non-root 999:999, racine en lecture seule, `no-new-privileges`, aucune capacité, réseau bridge, publication uniquement sur `127.0.0.1:5432` (PostgreSQL) ou `127.0.0.1:6379` (Redis). Les volumes déclarés par l'image (`/var/lib/postgresql`, `/data`) sont remplacés par des tmpfs (512 Mio et 64 Mio, comptés en mémoire) : **les données sont éphémères** et perdues à l'arrêt. Un conteneur arrêté ne peut pas redémarrer, car son fichier de secret n'existe plus : `up` le supprime et en recrée un avec un nouveau mot de passe. `down` supprime le conteneur et le secret. Les vecteurs Docker autorisés sont reconstruits et comparés exactement ; le montage doit viser un dossier `ffsvc-<32 hex>/secret|redis.conf` et toute variable `POSTGRES_PASSWORD=` est refusée à l'inspection.

PostgreSQL est initialisé avec `--auth-local=scram-sha-256 --auth-host=scram-sha-256` : sans cela, l'image accepte sans mot de passe (`trust`) les connexions depuis `127.0.0.1` à l'intérieur du conteneur. Après démarrage, `pg_isready` puis un `psql` sans mot de passe (qui doit échouer avec « no password supplied ») sont exécutés dans le conteneur ; pour Redis, `redis-cli ping` doit répondre `NOAUTH`. Le mot de passe n'est lisible que via les outils du trousseau (par exemple `security find-generic-password -s com.frameforge.secrets -a <clé> -w` sous macOS) ; aucune commande FrameForge ne l'affiche (SVC-10 : copie explicite depuis l'écran).

### Essais réalisés (Docker 29.9.3, Docker Desktop macOS, 15 décembre 2026)

- **POSTGRES_PASSWORD_FILE + fichier monté en lecture seule (0600 dans un dossier 0700) : retenu.** Fonctionne avec `postgres:17-alpine` et l'image épinglée 19.0-bookworm ; mot de passe absent de `Config.Env`, `Args`, `Cmd` et de l'environnement de tous les processus du conteneur ; bon mot de passe accepté, mauvais ou absent refusés depuis l'hôte via le port publié. Après suppression du fichier hôte, le serveur continue de fonctionner, mais `docker start` d'un conteneur arrêté échoue (source du montage absente) : d'où la recréation. Les connexions `127.0.0.1` internes sont en `trust` par défaut (corrigé par `POSTGRES_INITDB_ARGS`).
- **`docker create` puis `docker cp` avant `docker start` : rejeté.** Avec une racine en lecture seule et destination en tmpfs, `docker cp` échoue (« Could not find the file /run/secrets », le tmpfs n'existe qu'au démarrage). Avec une racine inscriptible, la copie réussit, mais le secret reste dans la couche inscriptible du conteneur (visible par `docker diff`, persistant jusqu'à sa suppression) et la propriété `--read-only` est perdue.
- **Redis, fichier de configuration `requirepass` monté : retenu.** Image 7.2.17 épinglée : `Args`/`Cmd` ne contiennent que le chemin, aucun secret dans l'inspection ; `redis-cli ping` sans mot de passe répond `NOAUTH`, un mauvais mot de passe `WRONGPASS`, le bon `PONG` ; fonctionne après suppression du fichier ; redémarrage impossible pour la même raison que PostgreSQL. Non testé : configuration lue sur l'entrée standard (`redis-server -`), qui exigerait un conteneur attaché.

Limites : validé uniquement sur Docker Desktop macOS. Sous Linux natif, un fichier 0600 appartenant à l'utilisateur hôte peut ne pas être lisible par l'UID 999 du conteneur ; l'échec serait détecté (conteneur arrêté ou jamais prêt), nettoyé et signalé, mais non vérifié. Windows et Podman restent non pris en charge. Pendant quelques secondes, le fichier existe sur le disque local, protégé par les droits 0600/0700 de l'utilisateur ; un administrateur ou le moteur Docker peuvent le lire. Ni sauvegarde ni volume persistant ne sont fournis. Les ports fixes 5432 et 6379 doivent être libres. Le test optionnel `FRAMEFORGE_SERVICE_SMOKE=1 dotnet test tests/FrameForge.Infrastructure.Tests/FrameForge.Infrastructure.Tests.csproj --filter FullyQualifiedName~OptionalDockerSmokeAuthenticates` télécharge les images, authentifie réellement un client dans le conteneur et nettoie conteneurs et fichiers.

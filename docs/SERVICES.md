# Services locaux

Le socle `ContainerServiceLifecycle` et la commande `frameforge services` sont disponibles. L'écran `ServicesScreenViewModel`/`ServicesView` reste à raccorder au shell.

```text
frameforge services list [--json]
frameforge services up mailpit --dry-run
frameforge services up mailpit --allow-network --yes
frameforge services logs mailpit [--dry-run]
frameforge services down mailpit [--dry-run] --yes
```

`list` consulte réellement Docker pour l'état de Mailpit et indique les erreurs du moteur ; les services bloqués restent visibles. `up` demande le consentement réseau même si l'image est déjà présente et une confirmation explicite (`--yes` ou réponse interactive « oui ») ; `down` demande une confirmation. Un `--dry-run` n'exécute aucune commande, ne télécharge rien et ne demande pas de confirmation. Les journaux, susceptibles de contenir des informations privées, sont explicitement demandés et limités aux 200 dernières lignes et à 16 384 caractères par flux ; ne les partagez pas sans vérification.

Le moteur actuel est exclusivement Docker sur le socket local Unix `/var/run/docker.sock` (macOS/Linux), même si un contexte distant est configuré ; Docker absent, socket inaccessible ou plateformes non testées sont signalés. Podman et Windows ne sont pas encore pris en charge. L'image provient du catalogue épinglé par digest. Avant création, le service vérifie que l'image ne déclare pas de volume. Le conteneur utilise seulement `127.0.0.1:1025` (SMTP) et `127.0.0.1:8025` (interface web), sans volume : ses messages sont éphémères. Mailpit est réservé aux messages de test, sans authentification : les autres comptes et processus locaux ainsi que des conteneurs sur le réseau bridge peuvent y accéder.

Chaque profil possède une identité aléatoire persistée dans `FrameForge/service-owner-v2` sous son répertoire de données locales ; l'inventaire et les simulations ne la créent pas, seul un premier démarrage confirmé et autorisé réseau peut le faire. Les liens symboliques dans le chemin de cette identité sont refusés. Sa suppression ou sa perte empêche de reconnaître ses anciens conteneurs, qui ne sont jamais adoptés automatiquement. Les conteneurs de l'ancien espace de noms `default` ne sont pas migrés : ils doivent être examinés et gérés manuellement par leur propriétaire.

Le nom, les labels d'appartenance, l'image, les montages et les ports sont vérifiés avant toute lecture de journaux ou mutation ; un conteneur non conforme est refusé. Mailpit utilise l'UID/GID `10001`, une racine en lecture seule, un tmpfs `/tmp` de 16 Mio, `no-new-privileges`, aucune capacité et le réseau bridge ; ces paramètres sont également vérifiés à l'inspection. L'arrêt et la suppression ciblent ensuite l'identifiant immuable inspecté, et ne suppriment aucun volume. Les labels et l'identité de profil ne constituent pas une frontière de sécurité contre une personne disposant déjà du contrôle du moteur Docker ou du profil. Les processus sont lancés sans shell, avec vecteurs autorisés, sortie bornée et délai de cinq minutes. Une interruption ou un délai dépassé ne garantit pas l'annulation d'une opération déjà acceptée par le moteur : vérifiez l'état avant de réessayer.

## Catalogue et limites

- **Mailpit** : `axllent/mailpit:v1.34.1` épinglé par digest, licence MIT ; [image](https://hub.docker.com/r/axllent/mailpit), [licence](https://github.com/axllent/mailpit/blob/develop/LICENSE). Seul service dont le cycle de vie est actif.
- **PostgreSQL** : définition épinglée, mais lancement refusé : confidentialité et stockage natif des identifiants non vérifiés.
- **Redis OSS** : définition seule, `redis:7.2.17-bookworm` épinglée par digest ; lancement refusé faute de politique d'authentification sûre et de stockage natif vérifié. Redis OSS 7.2 est en support Extended jusqu'au 1 décembre 2029 selon la [politique officielle](https://redis.io/docs/latest/operate/oss_and_stack/install/version-mgmt/) ; voir la [version 7.2.17](https://github.com/redis/redis/releases/tag/7.2.17), son [COPYING BSD-3-Clause](https://github.com/redis/redis/blob/83937c51afb53e1c69661c8e1533e0e19b896fe1/COPYING) et le [registre officiel](https://hub.docker.com/v2/repositories/library/redis/tags/7.2.17-bookworm). Linux : amd64, arm/v7, arm64/v8, 386 et ppc64le selon cet index. La licence Redis ne couvre pas automatiquement les composants système Debian de l'image : leurs notices et licences propres restent à vérifier avant redistribution.
- **MinIO** : aucune image historique n'est utilisée.

## Raccordement de l'écran

Le shell peut exposer `new ServicesScreenViewModel(this)` et afficher `ServicesView` avec ce view-model comme `DataContext`. La navigation doit sélectionner `ServicesScreenViewModel.PageName` (`Services`) ; l'activation déclenche une actualisation. L'écran utilise les callbacks de confirmation et de presse-papiers existants du shell, ainsi que l'annulation des opérations en cours.

Validation réelle réalisée sur Docker Desktop macOS avec moteur Linux : téléchargement Mailpit durci, démarrage, inspection, HTTP et journaux, puis suppression du conteneur isolé et de la référence d'image créée pour le test. Le test optionnel `FRAMEFORGE_SERVICE_SMOKE=1 dotnet test tests/FrameForge.Infrastructure.Tests/FrameForge.Infrastructure.Tests.csproj --filter FullyQualifiedName~OptionalDockerSmokeUsesAndCleansAnIsolatedInstance` télécharge l'image et utilise les ports fixes 1025 et 8025 ; il nettoie son conteneur mais conserve l'image. Il ne faut l'exécuter qu'avec consentement réseau et ports libres. Les autres plateformes et Podman n'ont pas été validés.

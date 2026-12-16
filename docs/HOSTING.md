# Héberger FrameForge Server

## Périmètre et précautions

Le serveur distribue des données déclaratives, pas des projets exécutables. SQLite est
le stockage par défaut ; le stockage et les sauvegardes PostgreSQL ont une procédure
indépendante. Vérifiez la version et les migrations avant toute mise à niveau. Le volume
contient catalogue, clés **hachées**, audit, documents, versions et journal de
synchronisation : sauvegardez-le comme une donnée sensible. Les sauvegardes ne sont
pas chiffrées ; chiffrez-les au repos et pendant leur transfert, limitez leur accès et
vérifiez régulièrement leur restauration. Aucun secret n'est fourni dans les fichiers
Compose. La lecture est privée dans ces exemples (`FrameForge__RequireApiKey=true`) ;
la santé reste publique. Voir [SERVER-API.md](SERVER-API.md).

Docker Engine et Compose récents sont requis ; exécuter depuis la racine du dépôt.
L'image serveur multistage utilise l'utilisateur numérique 1654, une racine en lecture
seule et le seul volume `/data` en écriture. Les images sont épinglées par digest ;
il faut les mettre à jour et les reconstruire après vérification des correctifs. Un
volume Docker neuf reçoit les droits de `/data` ; pour un montage préexistant, régler
ses droits pour UID/GID 1654 sans le rendre accessible aux autres utilisateurs.
Ne partagez pas le volume SQLite entre hôtes ou systèmes de fichiers non fiables.

## Accès local

Préparez un répertoire privé hors dépôt contenant `cert.pem` et `key.pem`, comme indiqué
ci-dessous pour le proxy. Pour un essai local, un certificat autosigné comportant
`localhost` dans ses noms alternatifs est possible ; faites-lui confiance uniquement
pour ce test, ne le réutilisez pas en production. La connexion au proxy utilise TLS
même sur ce profil : le port publié est limité à la boucle locale.

```sh
export FRAMEFORGE_TLS_DIRECTORY=/chemin/absolu/vers/certificats
docker compose -f deploy/compose.local.yml up -d --build
curl --fail --cacert "$FRAMEFORGE_TLS_DIRECTORY/cert.pem" https://localhost:8081/api/v1/health
docker compose -f deploy/compose.local.yml exec server dotnet FrameForge.Server.dll admin keys create --name poste --scopes read,write
```

La clé est affichée **une seule fois** : transmettez-la et stockez-la dans un coffre,
pas dans un script, un historique de commandes ou un dépôt. Utilisez ensuite
`Authorization: Bearer …` sur les routes privées ; gérez les clés via `admin keys list`
et `admin keys revoke --id …`. `FRAMEFORGE_LOCAL_PORT` permet de changer le port hôte.
`docker compose -f deploy/compose.local.yml down` arrête les conteneurs **sans supprimer
le volume** ; n'ajoutez pas `-v` si vous souhaitez conserver les données.
Les deux profils partagent par défaut le nom de projet et le volume Compose : arrêtez
le premier avant de lancer l'autre. Le réseau Docker est dédié, mais l'hôte et les
administrateurs du moteur Docker peuvent y accéder ; ne le partagez pas avec des
conteneurs non fiables.

## Accès distant HTTPS avec proxy intégré

Utilisez un certificat valide pour votre nom DNS et sa clé privée dans un répertoire
existant hors dépôt : `cert.pem` (chaîne complète) et `key.pem`. Fournissez les fichiers
par un gestionnaire de secrets ou un montage protégé ; ne les enregistrez pas dans Git.
Le processus nginx UID/GID 101 doit pouvoir lire la clé : réglez propriétaire/groupe et
droits sur l'hôte (par exemple fichier 0640 et groupe 101 sous Linux), sans accès aux
utilisateurs non autorisés. Le propriétaire du répertoire peut également exiger des droits
de traversée. Protégez les sauvegardes et révoquez/renouvelez les certificats compromis.

```sh
export FRAMEFORGE_TLS_DIRECTORY=/chemin/absolu/vers/certificats
export FRAMEFORGE_BIND_ADDRESS=192.0.2.10 # remplacer par l'adresse locale de l'hôte
docker compose -f deploy/compose.proxy.yml up -d --build
curl --fail https://votre-nom.example/api/v1/health
```

Ouvrez uniquement le port TCP 443 voulu dans le pare-feu, vérifiez DNS, certificat et
pare-feu avant exposition ; prévoyez le renouvellement et redémarrez le proxy après
rotation (`docker compose -f deploy/compose.proxy.yml restart proxy`). Le port hôte
peut être changé avec `FRAMEFORGE_TLS_PORT`. Le proxy et le
serveur partagent leur espace réseau : Kestrel écoute **uniquement** sur 127.0.0.1:8080,
non publié ; nginx reçoit TLS sur 8443, seul port publié. Le réseau Docker est dédié.
N'attachez aucun autre conteneur à cet espace réseau ni au réseau privé, et ne publiez
jamais le port 8080. Ne configurez aucun proxy de confiance : les en-têtes transférés
sont supprimés et ignorés. TLS se termine dans nginx ; le dernier saut HTTP reste dans
la boucle locale de cet espace. Ne placez pas un proxy HTTP externe devant ce profil.
L'hôte et les administrateurs Docker restent de confiance. La limitation de débit voit
l'adresse de boucle locale du proxy : les clients partagent donc le même quota ; elle
ne constitue pas une protection par IP. Si vous avez besoin d'IP client ou de plusieurs
proxys, concevez et vérifiez une autre topologie de confiance explicite.

## Sauvegarde SQLite et restauration

`admin database backup --destination <nouveau-fichier>` prend un instantané cohérent
avec l'API SQLite Backup, y compris les transactions validées présentes dans le WAL,
pendant que le serveur fonctionne. N'utilisez pas `cp` sur une base active. La source
et les répertoires doivent être fiables, non modifiés par un tiers pendant l'opération ;
les liens symboliques sont refusés. La destination et ses fichiers `-wal`, `-shm` et
`-journal` ne doivent pas exister. Le fichier est créé en mode 0600 sur Unix, vérifié
(`integrity_check`, migration initiale et tables fondamentales) et supprimé en cas d'échec.
Cela ne vérifie ni la compatibilité applicative ni les sauvegardes distantes. Une erreur
ne doit pas être ignorée ; surveillez l'espace disque et testez périodiquement la reprise.

Exemple local depuis une installation hors conteneur, avec répertoires déjà créés et
privés :

```sh
export FrameForge__DataDirectory=/chemin/prive/donnees
mkdir -p /chemin/prive/sauvegardes
dotnet /chemin/vers/FrameForge.Server.dll admin database backup --destination /chemin/prive/sauvegardes/serveur-2026-12-09.db
```

Avec Compose, préparer au préalable un répertoire privé accessible en écriture à UID
1654 et sans liens, puis remplacer le chemin ci-dessous :

```sh
docker compose -f deploy/compose.local.yml run --rm --no-deps -v /chemin/prive/sauvegardes:/backups server admin database backup --destination /backups/serveur-2026-12-09.db
```

Pour restaurer, **arrêtez les serveurs et autres écrivains**, créez un répertoire de
reprise privé et vide, puis restaurez vers ce répertoire sans toucher à l'ancien :

```sh
mkdir /chemin/prive/reprise
dotnet /chemin/vers/FrameForge.Server.dll admin database restore --source /chemin/prive/sauvegardes/serveur-2026-12-09.db --destination-directory /chemin/prive/reprise
```

La commande crée exclusivement `frameforge-server.db` ; elle refuse une base ou un
fichier auxiliaire existant, ne supprime aucune base préexistante et ne lance aucune
migration. Vérifiez la reprise avec la version compatible, en pointant
`FrameForge__DataDirectory` sur le nouveau répertoire, avant de changer explicitement
le montage/volume de production. Conservez l'ancien volume et les sauvegardes jusqu'à
validation. Pour un nouveau volume Docker nommé et vierge, créer le volume, puis :

```sh
docker volume create frameforge-reprise
docker run --rm -v frameforge-reprise:/data -v /chemin/prive/sauvegardes:/backups:ro frameforge-server:local admin database restore --source /backups/serveur-2026-12-09.db --destination-directory /data
```

Adaptez ensuite explicitement le montage Compose et vérifiez les droits avant démarrage.
Ces commandes refusent `FrameForge:DatabaseProvider` autre que `Sqlite` ; elles ne
sauvegardent pas PostgreSQL. Ni réplication, chiffrement automatique, sauvegardes
planifiées, haute disponibilité, ni renouvellement automatique TLS ne sont fournis.

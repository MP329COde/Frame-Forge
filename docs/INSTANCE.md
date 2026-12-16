# Instance auto-hébergée

> Fonction reportée : non proposée dans l’application de bureau. La création de projets fonctionne uniquement en local. Ce document décrit le code CLI et serveur conservé.

L’instance est facultative : aucune offre Cloud, télémétrie ni service distant n’est requis pour utiliser FrameForge. Les données synchronisées restent déclaratives et en lecture seule : elles ne sont ni exécutées à distance, ni importées automatiquement dans le générateur ou le catalogue local. Le serveur et ses droits sont décrits dans [SERVER-API.md](SERVER-API.md).

## Connexion

Configurez le serveur avec `FrameForge__RequireApiKey=true` et créez une clé active de portée `read` par ses commandes d’administration. Les lectures publiques ignorent les clés : un succès HTTP ne prouve alors pas l’authentification. FrameForge teste d’abord une clé aléatoire invalide (qui doit être refusée), puis la clé fournie sur `/api/v1/sync`. Il refuse donc les serveurs dont les lectures sont publiques. Ces tests consomment le quota de requêtes du serveur.

```sh
frameforge instance login https://serveur.example
frameforge instance login https://serveur.example --stdin
frameforge instance status --test
frameforge instance status --json
frameforge instance sync
frameforge instance logout
```

La première commande lit la clé masquée au terminal ; `--stdin` lit une ligne depuis l’entrée standard. Ne placez jamais la clé dans les arguments ou une commande shell enregistrée dans l’historique. L’URL doit être HTTPS, sauf HTTP sur localhost ou une adresse IP de boucle locale ; identifiants, requête et fragment sont interdits. Les redirections ne sont pas suivies et aucun proxy système n’est utilisé. La clé est stockée uniquement dans le trousseau natif (Keychain macOS, Credential Manager Windows ou Secret Service Linux) ; aucune solution de repli en clair n’existe. Une erreur de trousseau interrompt l’opération. Les intégrations natives n’ont pas été validées sur un trousseau utilisateur.

Dans Paramètres, saisir l’URL et la clé masquée puis choisir **Connecter**. **Tester la connexion** vérifie l’instance enregistrée, **Synchroniser** lit les données, **Annuler la synchronisation** interrompt la lecture en conservant les pages déjà enregistrées, et **Déconnecter** retire clé et cache. Le champ de clé est effacé après la tentative de connexion. Le statut local ne prouve pas à lui seul que le serveur ou la clé sont encore valides.

## Cache et limites

Le cache `instance.json` du dossier local de données FrameForge contient l’URL, un identifiant de trousseau, le curseur et les documents courants, jamais la clé. Il peut contenir des données privées publiées sur le serveur : protégez votre profil et ne publiez pas de secrets dans les documents. Une seule instance est enregistrée ; changer d’URL remplace le cache après authentification. La déconnexion supprime le cache et la clé, sans action sur le serveur.

Chaque page est appliquée et enregistrée atomiquement avec son curseur ; les retraits suppriment le document courant. Le client conserve la borne supérieure du cycle, reprend depuis la dernière page enregistrée après interruption et ne publie rien. Limites : 100 événements et 262 144 octets par réponse, 5 000 documents et 16 Mio par cache, 1 000 pages par invocation ; relancer la synchronisation si cette dernière limite est atteinte. Un serveur remplacé par une autre base nécessite une déconnexion puis une reconnexion pour repartir de zéro. Aucun mécanisme de résolution de conflits, d’envoi ou d’intégration de recettes n’est fourni.

Les tests utilisent un transport et un trousseau injectés ; le rendu natif et les trousseaux réels restent à vérifier sur chaque plateforme. Le client est accessible depuis la CLI et les paramètres ; aucun autre écran ne consomme le cache.

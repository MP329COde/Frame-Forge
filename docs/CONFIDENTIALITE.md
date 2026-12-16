# Confidentialité

## En une phrase

FrameForge ne collecte rien, n’envoie rien sans votre accord explicite, et n’exige aucun compte.

## Ce que FrameForge ne fait pas

- Aucune télémétrie, aucune statistique d’usage, aucun rapport d’erreur automatique.
- Aucun compte distant obligatoire.
- Aucun téléchargement ni installation en silence.
- Aucun secret écrit en clair : les clés et mots de passe vont dans le trousseau de votre système.

## Ce qui reste local

- Le catalogue, les recettes, la documentation et l’analyse de description : embarqués ou calculés sur votre machine.
- Les préférences et favoris (JSON), l’historique des projets (SQLite), les modèles, le journal d’activité : stockés dans le dossier de données locales de votre profil. Le journal ne conserve que le type et la date des événements.
- Le diagnostic de l’environnement, l’inventaire des dépendances, la lecture de `.env` (noms seulement, valeurs masquées) et de Git : lecture locale.
- Le terminal FrameForge : lecture seule, sans shell système, entrées et sorties en mémoire.

## Dossier de données et FRAMEFORGE_DATA_DIR

Historique, préférences, modèles, recettes, activité, choix d'installation, journal d'installation et réglages IA sont stockés dans un seul dossier. Par défaut, c'est le dossier de données du système (`~/Library/Application Support/FrameForge` sur macOS). La variable d'environnement `FRAMEFORGE_DATA_DIR`, si elle est définie avec un chemin absolu, le remplace entièrement. Sur macOS, `HOME` n'a pas d'effet sur ce dossier : utilisez cette variable pour isoler une exécution. Tous les projets de test la redirigent vers un dossier temporaire.

## Ce qui peut utiliser le réseau, et uniquement avec votre accord

- Générer un projet React : télécharge le générateur Vite. Case « Autoriser explicitement l’accès réseau » ou `--allow-network`.
- Restaurer les dépendances d’un projet généré (`dotnet restore`, `npm install`) : action que vous lancez vous-même.
- Dépendances, consultation des registres et d’OSV : seuls le nom et la version du paquet choisi sont envoyés, après coche de l’autorisation. Voir [Dépendances](DEPENDENCY-UPDATES.md).
- Diagnostic, versions publiées : consultation de sources publiques fixes pour .NET, Node.js et npm. Aucun chemin, contenu de projet ni version locale n’est envoyé.
- Services : téléchargement de l’image de conteneur, avec consentement même si elle est déjà présente. Voir [Services](SERVICES.md).
- Outils : téléchargement d’une version par fnm, uv ou rustup, avec consentement.
- Commandes `frameforge instance` seulement (fonction reportée, absente de l’application de bureau) : si vous les utilisez, connexion à votre propre serveur, en HTTPS (HTTP uniquement en boucle locale), avec une clé que vous fournissez.

Chaque consentement ne vaut que pour l’opération en cours.

## Précautions utiles

- Les noms et versions de paquets confidentiels ne doivent pas être consultés auprès de registres publics : laissez l’autorisation décochée.
- Les journaux de services peuvent contenir des informations privées : relisez-les avant de les partager.
- Mailpit n’a pas d’authentification : les autres comptes locaux de la machine peuvent y accéder.
- Les scripts d’un projet et les éditeurs peuvent exécuter le code du projet : n’ouvrez que des projets de confiance.
- Le cache créé par `frameforge instance` peut contenir des données privées publiées sur le serveur : protégez votre profil.

## Vérifier par vous-même

Le code est ouvert. Le [guide de développement](DEVELOPMENT.md) et l’[architecture](ARCHITECTURE.md) indiquent où se trouvent les accès réseau ; la règle du projet interdit toute télémétrie. Aucune de ces affirmations ne remplace un audit de sécurité externe : voir [l’avancement](AVANCEMENT.md) pour les limites connues.

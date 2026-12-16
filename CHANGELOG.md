# Journal des modifications

Le projet n’a pas encore publié de version. Les éléments ci-dessous décrivent les
fonctions intégrées localement ; les validations et limites précises figurent
dans [`docs/AVANCEMENT.md`](docs/AVANCEMENT.md).

## Non publié

### Ajouts

- Recettes v1 et modules déclaratifs : schémas stricts, résolution des dépendances,
  plans détaillés, fichiers texte et modifications JSON/XML/YAML/TOML, génération
  transactionnelle avec annulation et refus des sorties non déclarées.
- CLI : catalogue, analyse de description, diagnostic avec corrections confirmées,
  génération ASP.NET Core/Avalonia/React/FastAPI/Next.js/Tauri, modèles locaux, historique des projets,
  scripts prédéfinis, préférences et complétions Bash/Zsh/Fish.
- Dépendances : registres officiels/OSV opt-in, propositions stables et majeures
  signalées, diff/empreinte avant modification du seul manifeste sans restauration.
- CLI de runtimes exacts via fnm/uv/rustup, épinglage atomique local au projet ;
  client d’instance auto-hébergée CLI/Desktop et synchronisation de cache inerte.
- Services Mailpit réels dans CLI/Desktop : Docker local, profil isolé,
  confirmations, journaux privés et état réel ; PostgreSQL/Redis non pilotés.
- Desktop : navigation adaptative, logos SVG fournis, thèmes, palette, catalogue et
  comparaison, assistant de création, projets locaux, inventaire des dépendances,
  outils, diagnostic, modèles, créateur de recettes personnelles, documentation
  hors ligne, terminal de lecture et journal d’activité.
- Paramètres persistants : apparence, densité, page d’ouverture, notifications,
  raccourcis, éditeur/terminal, icône système et autostart local optionnels,
  export de configuration sans historique privé ni secret.
- Polices Inter/JetBrains Mono embarquées avec licences OFL et provenance ;
  72 rendus Headless couvrant 18 écrans/états, deux tailles et deux thèmes,
  confrontés aux 23 planches ; logos SVG existants vérifiés dans le rendu.
- Catalogue Personnel partagé par le Desktop et la CLI ; génération avec variables
  non secrètes et rechargement des recettes enregistrées.
- Modules PostgreSQL, SQLite et Redis enregistrant les services réels dans les
  projets Web API ; aucune connexion externe ou migration automatique.
- Modules Identity, ORM, internationalisation, Docker et Kubernetes : fichiers
  et intégrations réelles ; endpoints d’identité désactivés par défaut, aucun
  déploiement implicite.
- Générateur de fichiers déclaratifs hors ligne : trois nouvelles recettes,
  sans téléchargement ni exécution pendant leur génération.
- Serveur auto-hébergé : stockage SQLite/PostgreSQL et migrations, import initial
  transactionnel, API de lecture et OpenAPI, clés d’accès locales à portées avec
  expiration/révocation et audit sans contenu de requête ni secret.
- Publication de recettes et modèles versionnés, ETags, retrait avec tombstones
  et synchronisation incrémentale bornée ; aucune génération distante.
- Image serveur non-root, profils Compose TLS et commandes locales de
  sauvegarde/restauration SQLite sans écrasement.
- Site statique : catalogue filtrable, fiches, compositeur avec modules compatibles,
  thèmes et logos ; tests JavaScript et navigateur locaux.
- Guides d’architecture, de développement, de recettes et de CLI.
- Guides d’hébergement, polices et distribution ; workflows de préparation
  sans publication et modèles français d’issues/Pull Requests.

### Corrections

- Démarrage Desktop : liaison XAML de l’accueil corrigée.
- Liaisons réflexives et compteur de modules corrigés ; vues inactives masquées
  pour supprimer leurs espacements, filtres du catalogue sans débordement.
- Accueil : mesures inconnues distinctes de zéro, couverture des paquets vérifiés
  et inventaire réel de Mailpit, sans confondre capacités et conteneurs actifs ;
  lanceur Next.js inclus dans Git.
- SDK et npm retrouvés depuis un lancement graphique macOS restreint, sans
  profil shell ; télémétrie .NET des processus enfants désactivée.
- Mises à jour préservant BOM/permissions et déclarations sémantiques ; résultats
  asynchrones périmés rejetés, annulation et nettoyages partiels explicités.
- Conservation du choix de barre latérale lors des redimensionnements et des
  préférences étendues lors des modifications par la CLI.
- Isolation MSBuild/NuGet des projets générés pour ne pas modifier les versions
  centralisées ni importer les cibles du dossier parent.
- Installation npm confinée au projet enfant, sans participation implicite au
  workspace parent.
- Alignement de la longueur des noms de projets entre Core et site ; résolution
  Windows de npm sans construire de commande shell.
- En-têtes de reverse proxy acceptés uniquement depuis les proxys de confiance.

### Limites de distribution

Aucune publication, signature, notarisation ou validation multiplateforme complète
n’est annoncée. Les données de démonstration ne sont pas utilisées comme des états
réels ; les tâches restantes et bloquées sont conservées dans
[`docs/PLAN.md`](docs/PLAN.md).

### Détail de l’inventaire Cargo

- DEP-04 : analyse locale Cargo en lecture seule (sans intégration CLI ou interface).
  Inventaire des dépendances normales, de développement, de compilation et par cible ;
  association par nom aux seules entrées crates.io uniques du `Cargo.lock` voisin.
  Les alias sont conservés ; les dépendances transitives ne sont pas ajoutées.
  Les sources alternatives et dépendances héritées sont signalées non prises en charge ;
  les workspaces et remplacements de sources sont refusés sans sélectionner de membre.
  Lectures bornées, TOML invalide et liens symboliques refusés. Aucun outil Rust,
  script ou accès réseau ; aucune vérification de fraîcheur ou de sécurité.
  Limites : manifeste de 1 Mio, verrou de 8 Mio, profondeur TOML de 64,
  10 000 éléments par document ; les cibles, fonctionnalités et plages de versions
  ne sont pas évaluées et les verrous parents ne sont jamais utilisés.

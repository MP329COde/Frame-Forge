# Architecture, flux et responsabilités

FrameForge est local-first : les règles de domaine et les catalogues sont locaux. Les opérations réseau ne sont déclenchées que par un flux qui les déclare et, pour la génération CLI, après consentement explicite. Les produits et leurs limites effectivement livrés sont détaillés dans [l’avancement](AVANCEMENT.md) ; le [plan](PLAN.md) décrit les travaux restants.

## Projets et dépendances

```mermaid
flowchart LR
    CLI[FrameForge.Cli] --> Core[FrameForge.Core]
    CLI --> Infra[FrameForge.Infrastructure]
    Desktop[FrameForge.Desktop] --> Core
    Desktop --> Infra
    Infra --> Core
    Server[FrameForge.Server] --> Core
    Site[FrameForge.Site] --> Core
    Catalog[(Catalogues et recettes locaux)] --> Core
```

| Projet | Responsabilité |
| --- | --- |
| [`FrameForge.Core`](../src/FrameForge.Core/FrameForge.Core.csproj) | Modèles, analyse locale de description, validation des catalogues et recettes, résolution des dépendances de modules et planification de génération. Les recettes et gabarits intégrés sont embarqués comme ressources. |
| [`FrameForge.Infrastructure`](../src/FrameForge.Infrastructure/FrameForge.Infrastructure.csproj) | Adaptateurs de fichiers et SQLite, processus, diagnostic des outils, génération transactionnelle, préréglages et préférences locales. Dépend du Core, pas l’inverse. |
| [`FrameForge.Cli`](../src/FrameForge.Cli/FrameForge.Cli.csproj) | Interface de commandes et présentation des plans. Réutilise Core et Infrastructure ; ne possède pas un moteur de recettes distinct. |
| [`FrameForge.Desktop`](../src/FrameForge.Desktop/FrameForge.Desktop.csproj) | Application Avalonia, vues et ViewModels ; utilise les mêmes règles Core et adaptateurs Infrastructure que la CLI. |
| [`FrameForge.Server`](../src/FrameForge.Server/FrameForge.Server.csproj) | API de données déclaratives (catalogue, recettes, modèles partagés, versions, synchronisation incrémentale) avec stockage SQLite ou PostgreSQL. Les clés Bearer ont des portées ; toute mutation exige une clé `write` ; `/api/v1/health` reste public. Aucune exécution ni génération distante. Voir [le contrat API](SERVER-API.md). |
| [`FrameForge.Site`](../src/FrameForge.Site/FrameForge.Site.csproj) | Génération d’un site statique à partir du catalogue local ; ce n’est ni un hébergement ni un service distant. |

Le Core ne lance pas de processus et ne réalise pas d’accès réseau. Infrastructure ne choisit pas les règles métier : elle exécute les opérations que le plan du Core a validées. Les catalogues versionnés sont sous [`catalog/`](../catalog/) ; les versions des dépendances NuGet sont centralisées dans [`Directory.Packages.props`](../Directory.Packages.props).

## Flux de génération

1. La CLI ou le bureau reçoit un identifiant de recette, un nom de projet et, selon l’interface, des modules ou valeurs de variables. Core embarque les recettes intégrées ; le bureau peut aussi enregistrer des recettes personnelles dans `LocalFrameworkRecipeStore`. Le catalogue CLI les expose et `new --template id[@version]` peut les résoudre, sans chargement depuis un chemin arbitraire.
2. Core valide la recette, le nom et les références, résout les dépendances des modules, puis produit un plan : commandes séparées en exécutable et arguments, fichiers prévus, paquets, outils, accès réseau, variables, risques et blocages. Il détecte aussi les collisions et les incompatibilités.
3. La CLI affiche ce plan avant génération. `--dry-run` s’arrête là ; les commandes prévues ne sont pas exécutées et aucun projet n’est créé. En mode normal, l’utilisateur confirme ; les accès réseau déclarés requièrent en plus `--allow-network`.
4. Infrastructure vérifie les outils et le plan, crée un dossier temporaire dans le dossier parent, puis lance le générateur et les opérations prises en charge. Les processus sont lancés sans shell, avec un exécutable et une liste d’arguments séparés. Les chemins, les liens symboliques, les sorties et les collisions sont contrôlés ; les créations refusent l’écrasement.
5. Le moteur vérifie les fichiers attendus et l’inventaire réel, écrit `frameforge.json` avec les métadonnées et variables non secrètes, puis déplace le dossier temporaire vers la destination finale. En cas d’échec ou d’annulation, il tente de supprimer le dossier temporaire.
6. Après une génération CLI réussie, l’entrée est ajoutée à l’historique local SQLite. Si cette mise à jour échoue, l’échec est signalé sans annuler ni supprimer le projet déjà généré.

Les étapes déclaratives ne constituent pas un langage de script. La génération prend actuellement en charge la copie de gabarits, `create-file`, les ajouts de paquets, l’initialisation Git et les modifications JSON, XML, YAML ou TOML déclarées. Une étape `run-executable` est reconnue et inventoriée par le planificateur, mais bloque encore l’exécution : elle n’est pas un moyen d’exécuter une commande arbitraire. Les opérations de modules sont également limitées aux paquets, valeurs de configuration et fichiers statiques. Voir le [guide des recettes](RECIPES.md).

## Données locales et interfaces

- Les recettes et gabarits de base, catalogues de frameworks et modules sont des ressources du dépôt embarquées dans Core. La CLI lit aussi les catalogues copiés à côté de son exécutable.
- Les recettes personnelles créées avec l’assistant Desktop sont conservées localement dans `LocalFrameworkRecipeStore` et apparaissent dans le catalogue CLI. Le bureau permet de saisir des valeurs de variables personnalisées non secrètes ; la CLI ne propose pas cette saisie.
- Les préréglages de projet et préférences sont stockés sous le répertoire de données locales de l’utilisateur. L’historique des projets est partagé entre CLI et bureau dans SQLite ; le retrait d’une entrée d’historique ne supprime pas le dossier du projet.
- Le serveur importe les catalogues intégrés dans sa base et expose lecture, publication de recettes et modèles versionnés, et synchronisation incrémentale ; la lecture publique est configurable (`FrameForge__RequireApiKey=true` impose une clé) et `admin keys create|list|revoke` gère les clés localement. Le secret d’une clé est affiché une seule fois à sa création ; seul son hash est conservé. Toute mutation exige une clé `write`. Le site statique est produit localement depuis le catalogue ; aucune connexion à une instance FrameForge n’est nécessaire. Voir [le contrat API](SERVER-API.md) et [l’instance](INSTANCE.md).
- Le stockage de secrets possède des adaptateurs spécifiques aux plateformes, mais leur validation native reste incomplète. Les recettes de génération ne substituent pas les variables secrètes dans des fichiers et ne les inscrivent pas dans `frameforge.json`.

Pour les commandes disponibles et leurs options réelles, consulter le [guide CLI](CLI.md). Pour les commandes de développement, les limites de vérification et les étapes non livrées, consulter le [guide de développement](DEVELOPMENT.md) et [l’avancement](AVANCEMENT.md).

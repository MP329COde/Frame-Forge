# Guide CLI

La CLI `frameforge` expose les commandes raccordées dans `src/FrameForge.Cli/Program.cs` et leurs fabriques dédiées. Depuis la racine du dépôt, le lancement de développement est `dotnet run --project src/FrameForge.Cli -- <commande>`. `frameforge --help` et `frameforge <commande> --help` affichent les formes et options reconnues.

## Commandes

Les commandes `instance` sont expérimentales et reportées : l’application de bureau ne les propose pas, et la création de projets fonctionne uniquement en local. Aucune n’est nécessaire pour utiliser FrameForge.

| Commande | Usage et comportement |
| --- | --- |
| `catalog list [--json]` | Liste les frameworks et recettes personnelles du catalogue local, ainsi que les fiches intégrées. |
| `catalog search <query> [--json]` | Recherche localement dans le catalogue intégré et personnel ; la requête vide est invalide. |
| `catalog show <id> [--json]` | Affiche une fiche intégrée ou personnelle du catalogue. |
| `catalog modules list [--json]` | Liste les modules déclaratifs du catalogue local. |
| `catalog modules show <id> [--json]` | Affiche la déclaration d’un module et ses opérations. |
| `describe <description> [--json]` | Analyse localement une description par mots-clés et présente recommandations, types, langages, intentions et termes reconnus. Ce n’est ni une génération ni un service distant. Avec `--ai <fournisseur>` (désactivé par défaut) : affine avec l’IA configurée ; pour un service distant, le texte exact est affiché sur la sortie d’erreur et rien n’est envoyé sans `--confirm-send`. Le résultat (`Ai` en JSON) est validé contre le catalogue local. |
| `setup [--json]` | « Préparer mon poste » : analyse réelle des outils (présent, version, absent, trop ancien), méthodes proposées pour votre système et conséquences d'un refus. **N'installe rien.** |
| `setup plan <outil> [--method <id>] [--json]` | Plan complet : commandes exactes, hôtes réseau, éléments modifiés, droits, durée, désinstallation, lien officiel. Sans `--method`, la méthode recommandée. |
| `setup install <outil> [--method <id>] [--dry-run] [--allow-network] [--yes] [--update-profile] [--timeout-minutes <n>]` | Exécute une méthode automatisée. Exige la confirmation (`--yes` ou question interactive) **et** le consentement réseau (`--allow-network`), sauf `--dry-run`. Les méthodes manuelles et les prérequis manquants sont refusés (code 2). `--update-profile` ajoute au profil shell le bloc proposé, avec diff et sauvegarde. |
| `setup skip <outil>` / `setup unskip <outil>` | Ignore (refuse) un outil de façon mémorisée, en affichant ce qui sera limité ; ou le repropose. |
| `setup reset` | Efface tous les refus mémorisés et rejoue l'assistant au prochain lancement du bureau. |
| `ai providers` | Liste les fournisseurs, leur politique d’éditeur, le lien officiel et la date de vérification, puis les voies d’abonnement refusées. |
| `ai status [--json]` | État local, sans accès réseau ni lecture de la clé. |
| `ai connect <fournisseur> --model <nom> [--endpoint <url>] [--stdin] [--consent]` | Enregistre un fournisseur. La clé d’API est lue sur l’entrée standard (`--stdin`) ou saisie masquée, conservée dans le trousseau natif, jamais affichée ni passée en argument. `--consent` est obligatoire pour tout service distant. |
| `ai test` | Test explicite : envoie un message fixe au fournisseur configuré. |
| `ai disconnect` | Supprime la configuration et la clé du trousseau. |
| `ai log` | Affiche le journal local de ce qui a été envoyé (sans clé). |
| `new <name> --template <id[@version]> [options]` | Prépare puis génère une recette intégrée/personnelle ou un préréglage validé. Options : `--dir <parent>`, `--with <id,id>`, `--architecture <id>`, `--license MIT`, `--copyright-holder <nom>`, `--copyright-year <année>`, `--init-git`, `--package <id[@version]>` (répétable), `--dev-package <id[@version]>` (répétable, npm), `--dry-run`, `--allow-network`, `--yes`, `--non-interactive`. Les choix non déclarés par la recette sont refusés ; aucun Git ni licence implicites. |
| `doctor [--json] [--fix [--dry-run] [--yes]]` | Vérifie les outils locaux des recettes. Sans `--fix`, lecture seule ; `--fix` affiche les corrections, `--fix --dry-run` simule, et `--fix --yes` les applique avec consentement explicite, y compris pour le réseau. |
| `doctor versions --allow-network [--json]` | Consulte les sources publiques fixes .NET SDK, Node et npm ; aucun chemin, contenu ou version locale transmis. Compare numériquement les versions détectées, sans installation ni garantie de compatibilité/support. Autres outils non couverts. |
| `template list [--json]` | Liste les recettes intégrées et les préréglages locaux enregistrés. |
| `template save <id> --template <recipe[@version]> [--name <nom>] [--with <id,id>]` | Enregistre localement un préréglage à partir d’une recette intégrée et de modules validés. |
| `template export <id> --output <fichier.json>` | Exporte un préréglage. Le fichier cible doit être nouveau. |
| `template import <fichier.json>` | Valide et importe un préréglage, sans remplacer un fichier existant. Celui-ci doit référencer une recette intégrée et une version disponibles. |
| `project list [--json]` | Liste l’historique SQLite partagé avec le bureau. |
| `project add <dossier>` | Ajoute un dossier existant à l’historique ; ne crée ni ne modifie les fichiers du projet. |
| `project remove <dossier>` | Retire uniquement l’entrée de l’historique ; le dossier reste sur le disque. |
| `project run <script> [--project <dossier>] [--dry-run]` | Résout puis lance seulement un script prédéfini. `.NET` : `build`, `test`, `run` pour un unique `.csproj`. Vite : `build`, `run` si `package.json` déclare Vite. Le dossier par défaut est le dossier courant. |
| `config get [key] [--json]` | Lit `theme`, `favorite-frameworks`, ou les deux sans exposer l’historique privé. |
| `config set <key> <value>` | Modifie `theme` ou `favorite-frameworks`. Les thèmes acceptés sont `Sombre`, `Clair`, `Contraste élevé`, `Système`. Les favoris sont des identifiants de frameworks séparés par des virgules ; une valeur vide les efface. |
| `deps check --project <dossier-absolu> [--package <nom> --ecosystem <nuget\|npm\|python\|cargo> --allow-network] [--json]` | Inventaire local ; une consultation externe exige un paquet choisi et le consentement à transmettre son nom/version aux sources publiques. Voir [Dépendances](DEPENDENCY-UPDATES.md). |
| `deps update --project <dossier-absolu> --package <nom> --ecosystem <type> --version <version> [--dry-run [--json]] [--expected-sha256 <empreinte>] [--yes]` | Diff et empreinte avant écriture du seul manifeste ; remplacement confirmé et vérifié, aucune restauration ni modification du verrou. |
| `tools list [--json]` | Inventaire réel des outils et des runtimes locaux. |
| `tools add\|update <fnm\|uv\|rustup> <version-exacte> [--dry-run] [--allow-network] [--yes]` | Utilise un gestionnaire déjà installé ; téléchargement et mutation exigent leurs consentements. Aucun installateur système implicite. |
| `tools use <fnm\|uv\|rustup> <version-exacte> --project <dossier-absolu> [--dry-run] [--expected-sha256 <empreinte>] [--yes]` | Épingle un fichier de projet reconnu, sans modifier PATH, profil, environnement courant ni version globale. Voir [Outils](TOOLS.md). |
| `services list [--json]` | État Docker local réel de Mailpit ; autres services et causes de blocage explicites. |
| `services up <id> [--dry-run] [--allow-network] [--yes]` | Plan avant téléchargement et démarrage confirmé ; seul Mailpit est actuellement pilotable. |
| `services down <id> [--dry-run] [--yes]` | Arrêt et suppression du seul conteneur dont l’appartenance et la configuration sont vérifiées ; aucun volume supprimé. |
| `services logs <id> [--dry-run]` | Journaux récents bornés, potentiellement privés. Voir [Services](SERVICES.md) pour les limites de plateforme et d’authentification. |
| `instance login <url> [--stdin]` | URL HTTPS sauf boucle locale ; clé masquée ou lue sur stdin, jamais argument ni fichier de configuration. Le serveur doit exiger les clés. |
| `instance status [--test] [--json]` | État du cache local ; `--test` vérifie réellement la connexion. |
| `instance sync [--json]` | Synchronisation incrémentale bornée vers le cache local, sans import ni exécution des recettes reçues. |
| `instance logout` | Retire le secret du trousseau natif et le cache de connexion. |
| `instance recipes plan <id> --version <version> --name <nom> [--output <parent>]` | Plan JSON complet d’une recette inline du cache de l’instance configurée, origine/empreintes et contenus finaux compris ; aucune requête réseau. |
| `instance recipes import <id> --version <version> --name <nom> [--output <parent>] [--dry-run] [--yes --expect-sha256 <empreinte>]` | Import Personnel explicitement confirmé dans un pin immuable, aucune adoption automatique après synchronisation. |
| `instance recipes generate <pin> --name <nom> [--output <parent>] [--dry-run] [--yes --expect-sha256 <empreinte>]` | Nouvelle confirmation et revérification de la provenance/cache avant génération transactionnelle sans processus/réseau. |
| `completion <bash\|zsh\|fish>` | Écrit le script de complétion sur stdout ; ne l’installe pas. |

Exemples locaux non destructifs :

```sh
frameforge --help
frameforge --version
frameforge catalog list --json
frameforge catalog modules list --json
frameforge template list --json
frameforge describe "API ASP.NET Core" --json
frameforge new DocumentationCheck --template asp-net-core --dry-run
```

Le dernier exemple affiche le plan, vérifie les outils et n’exécute pas de générateur ni ne crée de projet. Le nom de destination ne doit pas déjà exister. `new --template` accepte les six recettes intégrées `asp-net-core`, `avalonia`, `react`, `fastapi`, `nextjs` et `tauri`, les identifiants de recettes personnelles du catalogue local ou ceux de préréglages locaux validés ; une version peut être précisée sous la forme `id@version`. Les recettes personnelles sont créées dans l’assistant Desktop puis chargées depuis `LocalFrameworkRecipeStore` ; la CLI ne lit pas un fichier recette arbitraire.

L’assistant Desktop peut saisir les valeurs personnalisées non secrètes déclarées par une recette. La CLI ne possède pas d’option pour ces valeurs : si le plan d’une recette personnelle comporte une variable obligatoire non renseignée, il est bloqué et aucune génération ne démarre. `projectName` reste fourni à partir de `<name>`. Pour une recette à variables personnalisées, la commande équivalente est masquée dans le Desktop. Les variables secrètes ne sont pas des paramètres de CLI et ne peuvent pas être inscrites dans le contenu généré.

## Paquets supplémentaires

`new` accepte des paquets choisis par l’utilisateur, ajoutés après le générateur de la recette et les modules :

```sh
frameforge new Api --template asp-net-core --package Humanizer.Core@2.14.1 --dry-run
frameforge new Web --template react --with storybook --package left-pad@1.3.0 --dev-package prettier@3.3.3 --allow-network --dry-run
```

- Écosystème imposé par la recette : NuGet pour `asp-net-core` et `avalonia` (`dotnet add package … --no-restore`), npm pour `react`. `nextjs`, `fastapi` et `tauri` (générateur déclaratif sans gestionnaire de paquets) refusent explicitement `--package` ; rien n’est simulé. `--dev-package` ne concerne que npm.
- Version exacte obligatoire (`1.2.3`, `1.2.3-rc.1`). Plages (`^`, `~`, `*`), étiquettes (`latest`), URL, chemins, `file:`, `git+`, `http:`, alias `npm:` sont refusés ; les noms de scope (`@storybook/react-vite`) sont acceptés. Sans version, `--allow-network` résout la dernière version stable auprès du registre officiel (nuget.org ou registry.npmjs.org, versions stables uniquement) ; la version résolue est affichée puis figure au plan avant toute confirmation. Sans `--allow-network`, la commande échoue.
- Au plus 25 paquets ; doublons et paquets déjà imposés par la recette ou un module sont refusés ; un paquet déjà déclaré par le modèle du générateur (par exemple `Microsoft.AspNetCore.OpenApi`) fait échouer la génération sans rien remplacer.
- npm : `--package-lock-only --save-exact --ignore-scripts` ; `package.json` et `package-lock.json` sont mis à jour, `node_modules` n’est pas installé. Les scripts d’installation des dépendances ne sont **pas** exécutés par FrameForge, mais le seront lors de votre `npm install` ultérieur sauf si vous ajoutez `--ignore-scripts`. FrameForge ne vérifie ni la fiabilité ni les avis de sécurité des paquets choisis (voir `frameforge deps check`).
- Les arguments commençant par `@` ne sont pas interprétés comme fichiers de réponse par la CLI.

## Génération et consentement

La CLI affiche avant exécution l’outil et ses arguments, les fichiers, modules, paquets, outils requis, variables, accès réseau et risques. Elle n’utilise pas de shell assemblé. `--dry-run` n’écrit pas de projet, mais un plan peut être bloqué par un outil indisponible, une recette non prise en charge, une variable obligatoire absente ou un conflit.

La recette React utilise `npm` et télécharge `create-vite` ; les paquets npm déclarés peuvent aussi nécessiter le réseau. Le plan l’indique et la génération requiert `--allow-network`. Le générateur .NET n’effectue pas de restauration automatique ; après création, la CLI indique `dotnet restore` ou `npm install` selon le générateur. FastAPI (`fastapi`), Next.js (`nextjs`) et Tauri (`tauri`) écrivent leurs fichiers sans processus ni accès réseau pendant la génération ; leurs README décrivent l’installation et l’exécution ultérieures. `--non-interactive` interdit toute invite et exige `--yes` pour une vraie génération. Une annulation par Ctrl+C tente d’arrêter les processus et de nettoyer le dossier temporaire.

`doctor --fix` n’installe rien sans confirmation explicite : utilisez `--fix --dry-run` pour afficher le plan sans action, ou `--fix --yes` pour l’appliquer. Certaines corrections peuvent nécessiter le réseau. Les prérequis sont ceux des recettes disponibles ; Next.js et Tauri décrivent aussi leurs outils requis, même si leurs fichiers sont créés hors ligne.

`project run` n’exécute pas les scripts arbitraires de `package.json` ou de shell. Toutefois, les commandes de build/test/run .NET exécutent le code et les cibles du projet ; n’utilisez que des projets de confiance. Pour Vite, FrameForge appelle directement Node et le script local Vite, pas `npm run`.

Les commandes de lecture qui acceptent `--json` sont : `catalog list|search|show`, `catalog modules list|show`, `describe`, `doctor`, `doctor versions`, `template list`, `project list`, `config get`, `deps check`, `tools list`, `services list` et `instance status`. `instance sync --json` écrit néanmoins le cache local ; `deps update --dry-run --json` n’écrit pas de manifeste. `new --dry-run` et `project run --dry-run` affichent un plan lisible, pas du JSON.

`instance recipes plan` et les `--dry-run` d’import/génération affichent toujours
un plan JSON échappé ; ils n’ont pas besoin d’une option `--json`.

## Codes de sortie

| Code | Signification |
| ---: | --- |
| `0` | Commande terminée avec succès. |
| `1` | Erreur d’exécution ou de lecture (catalogue, diagnostic, stockage), ou erreur de syntaxe/commande. |
| `2` | Entrée invalide, option incompatible, modèle indisponible, plan bloqué ou génération non interactive sans `--yes`. |
| `3` | L’utilisateur a refusé la confirmation interactive de génération. |
| `130` | Interruption par Ctrl+C lorsque l’opération prend en charge l’annulation. |

`project run <script>` renvoie le code du processus lancé : il peut donc être différent des codes FrameForge ci-dessus.

## Complétion, couleur et données

`completion bash|zsh|fish` écrit le script correspondant sur la sortie standard ; son installation dans le shell reste à faire par l’utilisateur. `NO_COLOR` désactive les couleurs. L’option `--help` est aussi disponible sur les commandes.

Les préférences (thème et favoris) sont enregistrées dans `FrameForge/preferences.json` sous le répertoire de données locales de l’utilisateur. Les projets sont conservés dans le stockage SQLite local partagé avec le bureau. Les préréglages sont enregistrés dans `FrameForge/templates`. `config get` ne révèle pas les chemins privés de l’historique.

Les commandes d’administration du serveur appartiennent à son propre exécutable, pas à la CLI locale. Les services avec identifiants et la consommation exécutable de recettes distantes restent limités explicitement dans leurs guides. Pour le périmètre produit complet, voir [l’avancement](AVANCEMENT.md) ; pour l’architecture et les flux, voir [Architecture](ARCHITECTURE.md) ; pour le contrat des recettes, voir [Recettes](RECIPES.md).

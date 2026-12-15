# Écrire et valider une recette

Ce guide décrit le contrat strict des recettes JSON v1. Une recette est une déclaration de données, pas un script. Le schéma versionné se trouve dans [`catalog/schema/recipe.schema.json`](../catalog/schema/recipe.schema.json) ; le validateur effectivement utilisé est [`RecipeLoader`](../src/FrameForge.Core/RecipeLoader.cs). Le chargeur est la référence d’exécution : un fichier conforme à un éditeur de schéma n’est pas nécessairement accepté si son contenu contredit les règles du chargeur.

## Disponibilité et structure

Les recettes intégrées sont `asp-net-core`, `avalonia`, `react`, `fastapi`, `nextjs` et `tauri` (voir [`catalog/recipes/`](../catalog/recipes/)). L’assistant Desktop permet également de créer et d’enregistrer des recettes personnelles dans `LocalFrameworkRecipeStore` à partir d’une base explicite et de fichiers déclaratifs. Elles apparaissent dans le catalogue local et `new --template id[@version]` peut les résoudre ; la CLI ne charge pas de fichier recette arbitraire depuis un chemin.

Le planificateur prend en charge `.NET` (`webapi` / `avalonia.app`), `create-vite` (`react-ts`) et `declarative-files`. Ce dernier écrit uniquement les fichiers planifiés : aucun exécutable de génération, prérequis d’exécution, téléchargement ou installation de dépendances n’est lancé implicitement. FastAPI, Next.js et Tauri utilisent ce mode ; leur README décrit les outils et commandes nécessaires après création. Les modules ajoutant des paquets ou modifiant une configuration de gestionnaire ne sont pas acceptés avec ce générateur.

Les six recettes restent **expérimentales** : les générations et compilations locales ne constituent pas une validation Windows/macOS/Linux. Tauri fournit un `Cargo.lock` ; FastAPI et Next.js épinglent leurs dépendances directes mais ne verrouillent pas les transitives avant installation. Aucun service externe ni migration de base n’est lancé par la génération.

Les propriétés de premier niveau obligatoires sont `schemaVersion`, `id`, `version`, `frameworkId`, `name`, `supportLevel`, `requiredTools`, `variables`, `modules`, `generator`, `templates` et `steps`. `metadata` est facultative et, si elle existe, exige `description` et `language`. Les noms de propriétés sont sensibles à la casse. Les champs inconnus et propriétés JSON dupliquées sont refusés ; n’ajoutez donc pas de `$schema` dans un document recette.

Le chargeur impose la version de schéma `1`, une taille maximale de 1 Mio et une profondeur JSON maximale de 32. Les identifiants de recette, framework, module, outil logique ou gabarit utilisent des minuscules ASCII, chiffres et tirets selon le format propre à leur champ ; les versions sont des triplets numériques avec suffixe de préversion facultatif. Les énumérations sont des chaînes en camelCase, jamais des nombres.

Chaque `requiredTools` déclare un outil au plus une fois (`dotnet`, `npm`, `git`, `node`). Une plage doit avoir une borne minimale ou maximale au moins ; les bornes numériques sont au format `major.minor.patch`, et les indicateurs `includeMinimum` / `includeMaximum` déterminent l’inclusion. `modules` ne doit contenir ni identifiant dupliqué ni identifiant mal formé ; les références réellement disponibles et compatibles sont résolues par le catalogue et le planificateur.

## Variables

Chaque variable a un identifiant, une description, `required` et `secret` :

```json
{
  "id": "projectName",
  "description": "Nom du projet à générer.",
  "required": true,
  "secret": false
}
```

Les identifiants respectent `[A-Za-z_][A-Za-z0-9_]*`, font au plus 64 caractères et sont uniques sans distinction de casse. Une référence dans un contenu s’écrit `{{projectName}}` ; elle doit correspondre exactement à l’identifiant déclaré et à une variable non secrète. Les références inconnues, secrètes ou mal formées bloquent la validation. La substitution est littérale : elle n’échappe pas le contenu pour JSON, XML, YAML, TOML, Markdown ou un autre contexte.

`projectName` est alimentée par le nom donné au planificateur et peut aussi apparaître dans les chemins où le contrat l’autorise. L’assistant Desktop permet de saisir des valeurs personnalisées non secrètes. La CLI n’a pas d’option pour fournir ces valeurs : si une recette personnelle exige une variable qui n’est pas automatiquement renseignée, le plan reste bloqué et la génération ne démarre pas. Pour une recette à variables personnalisées, la commande équivalente est masquée dans le Desktop. Les valeurs secrètes ne sont pas substituables, ne doivent pas être placées dans les fichiers et ne sont pas écrites dans le manifeste `frameforge.json`. Ne mettez jamais de secret littéral dans une recette.

## Étape `create-file`

Voici un **fragment d’étape**, pas une recette autonome ni une recette actuellement disponible par la CLI :

```json
{
  "kind": "create-file",
  "filePath": "docs/nom-projet.md",
  "content": "# {{projectName}}\n"
}
```

Le contrat exige `kind`, `filePath` et `content`, sans propriété supplémentaire. Le chemin doit être relatif, d’au plus 260 caractères, utiliser `/` comme séparateur et ne contenir ni traversée (`.` / `..`), racine, lecteur, `.git`, caractère de contrôle ou nom de périphérique réservé. Le contenu est limité à 64 000 caractères, ne peut contenir NUL et ne peut référencer que des variables non secrètes déclarées. Le plan résout les variables, remplace `{projectName}` dans les chemins autorisés et détecte les collisions ; le moteur crée le fichier sans écrasement implicite et refuse les liens symboliques dans le dossier généré.

Un fragment d’étape valide ne suffit pas à rendre une recette générable : le document complet doit inclure un générateur pris en charge, les fichiers attendus et les métadonnées cohérents. Le plan doit aussi rester libre de collisions avec les fichiers produits par le générateur, les gabarits, les modules et le manifeste.

## Contrat et limites à connaître

- `templates` référence des ressources de gabarit intégrées au programme ; les `sourcePath` ne sont pas des chemins libres sur le poste de l’utilisateur. Chaque gabarit possède un identifiant unique et au moins un fichier ; les chemins source/destination doivent être sûrs et les destinations uniques dans le gabarit.
- Le générateur déclare tous ses `expectedFiles`. Le moteur vérifie les fichiers attendus et refuse également tout fichier réellement produit qui n’est pas inventorié par le plan.
- Le tableau `steps` est validé et conservé dans l’ordre du JSON, mais le moteur actuel exécute les familles d’opérations dans des phases dédiées, pas comme une séquence de commandes utilisateur. Les types pris en charge sont `copy-template`, `create-file`, `add-package-reference`, `initialize-git` et `set-structured-value` en JSON, XML, YAML ou TOML.
- `run-executable` est reconnu par le schéma et le chargeur, avec outil déclaré, arguments séparés et délai borné. Il reste bloquant pour la génération : ne le documentez pas comme exécutable. Aucune recette ne peut fournir un shell, une commande arbitraire ou un script.
- `supportLevel` décrit le niveau de validation annoncé (`verified`, `experimental`, `reference`) ; il ne rend pas une recette incompatible disponible. Le catalogue doit référencer un framework existant, et le plan vérifie les modules, outils, fichiers et opérations.
- Les paquets npm et le générateur Vite peuvent nécessiter le réseau. Le plan les signale ; la génération CLI exige `--allow-network` pour les exécuter. Les paquets ne sont pas restaurés automatiquement après génération.

Les modules disposent aussi de `addDevPackageReference` (dépendance de développement npm, nom npm éventuellement à portée, version exacte `x.y.z[-préversion]`, recettes `create-vite` uniquement) et `addPackageReference` accepte désormais un nom npm à portée. Le module `storybook` (React) les combine avec `setConfigurationValue` (`scripts:storybook`, `scripts:build-storybook`) et `createFile` (`.storybook/main.ts`, `.storybook/preview.ts`, une story d’exemple) sans exécuter `storybook init`.

Les opérations `createFile` des **modules** sont un autre contrat : elles se trouvent dans `catalog/modules/*.json` sous `operations`, avec `target` et `value`, et sont validées par [`ModuleLoader`](../src/FrameForge.Core/ModuleLoader.cs). Ne confondez pas cette forme avec l’étape recette `create-file`, dont les clés sont `filePath` et `content`.

## Validation locale

Depuis la racine du dépôt, exécutez les tests ciblés du chargeur :

```sh
dotnet test tests/FrameForge.Core.Tests --filter FullyQualifiedName~RecipeLoaderTests
```

Les tests du Core couvrent également les catalogues, le planificateur, les collisions et les modules ; lors d’une modification de recette intégrée, exécutez la suite complète recommandée dans [le guide de développement](DEVELOPMENT.md). `frameforge catalog list|search|show` expose aussi le catalogue personnel chargé localement. `frameforge template list` montre les recettes intégrées et les préréglages locaux pris en charge ; aucune de ces commandes ne charge un fichier recette arbitraire passé en argument.

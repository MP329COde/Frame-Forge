# Recettes de l’instance auto-hébergée (SEC-07)

## Politique volontairement limitée

Seul le **cache local de l’instance actuellement configurée** est une source.
Ces commandes ne synchronisent rien, ne font aucune requête HTTP et ne lisent
aucune clé du trousseau. Il faut d’abord utiliser le parcours `instance login`
et `instance sync` existant, avec son consentement et sa politique réseau.
Une URL, un fichier arbitraire, un préréglage `templates` ou une autre instance
ne peuvent pas être fournis comme source d’import.

Le document doit être directement une recette JSON stricte : schéma 1,
propriétés connues, obligatoires et non dupliquées, identifiant/version cohérents
avec l’enveloppe du cache. Les limites de `RecipeLoader` s’appliquent
(1 Mio, profondeur 32, au plus 100 fichiers, 64 000 caractères par contenu).
La publication serveur exige également un `frameworkId` déjà présent dans son
catalogue ; un nouvel identifiant de recette ne crée pas une fiche de framework.
La politique supplémentaire accepte uniquement :

- le générateur `declarative-files` ;
- une ou plusieurs étapes `create-file` avec contenu texte inline ;
- éventuellement la variable non secrète `projectName` ;
- aucun outil requis, module, gabarit externe, paquet, Git, processus,
  téléchargement ou autre étape ; aucune option activable Git/architecture/licence.

Les générateurs .NET/Vite, même connus localement, sont donc refusés ici.
L’entrée directe `RemoteRecipePolicy.CreatePlan` applique aussi cette politique
avant toute normalisation du planificateur partagé, notamment la migration Git v1.
Les chemins sont relatifs, portables, sans traversée, métadonnées Git, noms
réservés Windows, collisions de fichiers/dossiers ou remplacement du manifeste.
Les identifiants intégrés ne peuvent pas être masqués. Aucune liste de fichiers
supposée n’est inventée pour rendre une recette admissible.

Cela ne garantit **pas** que le contenu généré est innocent : un fichier source
peut contenir du code dangereux. Les URL présentes comme texte dans ces fichiers
ne sont jamais suivies. Aucun fichier généré n’est exécuté ; relisez-le avant
d’utiliser un compilateur, éditeur à extensions ou lanceur externe.

## Parcours CLI

Le groupe `recipes` est raccordé à `instance` dans la CLI. Le parcours suivant
est disponible ; chaque version provient du cache déjà synchronisé :

```text
frameforge instance recipes plan equipe-demo --version 1.0.0 --name Demo --output /chemin/existant
frameforge instance recipes import equipe-demo --version 1.0.0 --name Demo --output /chemin/existant --dry-run
frameforge instance recipes import equipe-demo --version 1.0.0 --name Demo --output /chemin/existant --yes --expect-sha256 <confirmationSha256-du-plan-import>
frameforge instance recipes generate <pin-retourne-par-import> --name Demo --output /chemin/existant --dry-run
frameforge instance recipes generate <pin-retourne-par-import> --name Demo --output /chemin/existant --yes --expect-sha256 <confirmationSha256-du-plan-generate>
```

Sans `--yes`, un terminal interactif demande explicitement `oui` **après**
l’affichage du plan. Une entrée redirigée ne peut pas confirmer implicitement.
Avec `--yes`, `--expect-sha256` est obligatoire. Une empreinte incorrecte est
toujours refusée, même après confirmation interactive. Refus : code de sortie 2.

Chaque plan affiche en JSON échappé :

- l’origine normalisée, l’identifiant, la version exacte, la révision ;
- le SHA-256 du texte JSON du document en cache (UTF-8, sans normalisation) ;
- le curseur et le SHA-256 des **octets du cache entier** ;
- l’identifiant immuable de l’épingle ;
- le SHA-256 de la représentation JSON locale validée ;
- le nom et la destination du projet, chaque fichier et son contenu final,
  y compris le véritable manifeste FrameForge, sans échafaudage fictif ;
- les chemins qui seront écrits par l’opération et les risques ;
- les variables et inventaires explicites de commandes, outils, modules, paquets
  et accès réseau (tous ces inventaires d’opérations sont vides avec cette politique) ;
- `confirmationSha256`, empreinte du plan, de l’opération, de la source,
  du cache et de la destination.

L’import montre le projet entièrement planifié, mais **n’écrit que l’épingle** ;
il ne crée pas le projet. La génération exige un nouveau plan et une nouvelle
confirmation liés à l’opération `generate`. L’empreinte de confirmation n’est
ni le SHA du document ni l’identifiant d’épingle.

## Épingle Personnel et absence d’adoption automatique

Le stockage Personnel existant écrit la recette validée dans
`recipes/remote-pins/<pin>/<id>.json`, accompagnée d’un reçu `provenance`.
Un dossier de préparation est renommé atomiquement ; aucune épingle existante
n’est écrasée. Les imports concurrents utilisent aussi un verrou de stockage.
Le sous-stockage distant est limité à 1 000 épingles et 16 Mio, reçus compris.
Les lecteurs refusent liens et altérations des octets de recette ou du reçu.

Le pin dépend de l’origine, de l’identifiant, de la version, de la révision et du
SHA du document. Le reçu conserve aussi le SHA de la représentation locale
validée. Il ne contient aucune clé ni identifiant de trousseau.
Une synchronisation n’écrit jamais dans ce stockage et ne choisit jamais une
nouvelle version pour l’utilisateur.

Un changement du cache, même seulement de formatage ou d’un document sans
rapport, invalide un plan en attente. Il faut l’afficher et le confirmer à
nouveau. Un changement de source, de révision, de version, d’origine, une
déconnexion ou un tombstone bloque également la génération du pin précédent.
La copie locale reste inchangée ; elle n’autorise pas un mode hors provenance.
Une nouvelle source admissible nécessite un import explicitement confirmé.

L’API de cache utilise le même verrou que login/sync/logout. Au moment
d’importer ou de générer, le service relit le cache et le pin, replanifie,
compare l’empreinte attendue et refuse les changements avant toute écriture
métier. Le verrou d’instance reste détenu pendant la transaction du générateur.
Les processus coopérants ne peuvent donc pas synchroniser/remplacer la source
entre cette vérification et la génération. Une modification manuelle avant
l’exécution est détectée par les empreintes ; ceci n’est pas une protection
contre un administrateur local hostile capable de contourner les verrous et
de modifier simultanément le système de fichiers.

## Raccords de génération et limites d’intégration

Le parcours `recipes generate` appelle réellement `RemoteRecipeService`,
`ProjectGenerationPlanner` et `LocalProjectGenerator` : création transactionnelle
sans réseau ni processus, refus de destination existante, inventaire final.
Les tests vérifient les contenus réels, manifeste compris.

Les pins sont volontairement dans un sous-dossier : `LocalFrameworkRecipeStore.List()`
et le parcours historique `new --template` ne les découvrent **pas** comme des
recettes personnelles ordinaires dépourvues de provenance. Aucun contournement
de confirmation n’est ainsi créé.

Pour les rendre sélectionnables dans une autre interface ou dans `new`, il faut :

1. conserver l’identifiant d’épingle et son origine dans la sélection, sans
   convertir le pin en simple `RecipeDefinition` ;
2. appeler `PlanGenerationAsync(pin, nom, dossier)` pour afficher le plan ;
3. obtenir confirmation et empreinte attendue de ce plan précis ;
4. passer par `RemoteRecipeService.GenerateAsync`, qui revérifie la provenance
   immédiatement avant le moteur transactionnel ;
5. afficher le refus et demander une nouvelle confirmation si la source/cache
   change, sans substitution silencieuse de version.

Appeler directement `LocalProjectGenerator` avec une recette extraite du pin
supprimerait cette garantie et n’est pas un raccord autorisé. Le manifeste
historique décrit la recette/version/options du projet, pas un certificat
d’authenticité distant. SHA-256 est une identité de contenu, pas une signature
de l’éditeur.

## Validation locale

Tests dédiés `RemoteRecipePolicyTests`, `RemoteRecipeServiceTests` et
`RemoteRecipeCommandsTests` : JSON hostile, générateurs non admissibles,
traversées/liens/collisions, confirmations absentes ou périmées, mutation entre
aperçu et confirmation, changement de cache, pin altéré, import concurrent,
persistance et génération effective. HTTP et trousseau sont remplacés par des
adaptateurs qui échouent à tout appel : aucune instance privée ni trousseau réel
n’est contacté. Validation native Windows/Linux et courses avec un administrateur
local non coopérant non revendiquées.

Validation effectuée sur macOS :

```text
dotnet test tests/FrameForge.Core.Tests/FrameForge.Core.Tests.csproj --no-restore --filter FullyQualifiedName~RemoteRecipe --verbosity quiet
dotnet test tests/FrameForge.Infrastructure.Tests/FrameForge.Infrastructure.Tests.csproj --no-restore --filter 'FullyQualifiedName~RemoteRecipe|FullyQualifiedName~LocalFrameworkRecipeStore|FullyQualifiedName~InstanceClient' --verbosity quiet
dotnet test tests/FrameForge.Cli.Tests/FrameForge.Cli.Tests.csproj --no-restore --filter FullyQualifiedName~RemoteRecipe --verbosity quiet
```

Résultats : **21 Core, 51 Infrastructure (dont 25 SEC-07), 3 CLI réussis**,
aucun ignoré. Les tests de concurrence ont aussi été réexécutés avec succès.
Format vérifié sur les neuf fichiers C# concernés et `git diff --check` réussi.
La fabrique et le groupe de l’exécutable sont également vérifiés à l’intégration.

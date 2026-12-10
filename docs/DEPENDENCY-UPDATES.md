# Vérification et mise à jour des dépendances

## Défauts sûrs

L’inventaire NuGet, npm, Python et Cargo reste local et déclaratif. Il réutilise les analyseurs de manifests et de fichiers de verrouillage existants ; aucun gestionnaire de paquets, interpréteur, script, hook, build ou commande de restauration n’est lancé.

Les consultations réseau sont désactivées par défaut. L’appelant doit fournir un consentement explicite à `PackageRegistryClient.CheckAsync` ou `DependencyUpdateService.CheckAsync`. La vue Dépendances demande une autorisation à chaque sélection de projet et ne vérifie que le paquet sélectionné. Le nom du paquet et, pour OSV, sa version résolue sont envoyés aux services publics ; ni chemin, contenu de fichier, verrou, ni code du projet ne sont transmis. Ne pas consentir pour des noms de paquets privés ou confidentiels.

Après consentement, les seules sources de versions sont les registres officiels suivants, exclusivement en HTTPS :

| Écosystème | Source |
| --- | --- |
| NuGet | `api.nuget.org/v3-flatcontainer` |
| npm | `registry.npmjs.org/<nom>` (métadonnées abrégées officielles) |
| Python | `pypi.org/pypi` |
| Cargo | `crates.io/api/v1/crates` |

Les avis proviennent de l’API publique OSV (`api.osv.dev`). Ils ne sont affichés comme vérifiés que si une requête OSV valide a répondu pour une version locale unique ; une liste vide signifie alors qu’OSV n’a renvoyé aucun avis pour cette version, pas une garantie d’absence de risque. En cas d’indisponibilité, de version locale ambiguë ou de format non pris en charge, le statut reste non vérifié. Aucun avis n’est inventé ni déduit d’une version récente.

Seules les versions stables reconnues sont considérées ; les préversions, versions invalides et versions supprimées/yankées Cargo sont écartées. La proposition choisit la plus récente version stable supérieure disponible dans les métadonnées consultées et dans la même version majeure que la version locale. Une majeure différente n’est jamais sélectionnée implicitement. Une version locale inconnue ou une plage sans version résolue unique ne donne lieu à aucune proposition. La même majeure ne garantit pas la compatibilité, notamment pour les versions `0.x` : lire les notes de version et tester reste nécessaire.

Lorsqu’une version stable de majeure supérieure est présente, elle est signalée séparément (`HigherMajorVersion` et message) sans devenir la version recommandée ni créer de plan. Le statut « à jour » signifie ici uniquement qu’aucune mise à jour dans la même majeure n’a été trouvée ; une majeure supérieure signalée peut néanmoins exister. Pour PyPI, seules les releases contenant au moins un wheel ou une archive source non retirés sont retenues ; une release vide ou dont tous les fichiers sont retirés n’est pas proposée. La compatibilité des artefacts avec la plateforme ou la version Python n’est pas évaluée.

Pour npm, FrameForge demande les métadonnées abrégées officielles (`application/vnd.npm.install-v1+json`), puis ne parcourt que les clés `versions`, sans créer un arbre complet de métadonnées. Le nombre de versions est limité à 100 000 ; un dépassement ou un document invalide reste non vérifié. Ainsi une mise à jour dans la même majeure peut être proposée même si `latest` désigne une autre majeure.

Les réponses décompressées sont limitées à 32 Mio pour npm et 1 Mio pour les autres sources, et la requête entière, lecture du corps comprise, à 12 secondes. gzip/deflate sont acceptés ; les redirections HTTP automatiques et cookies sont désactivés. Les erreurs réseau/parsing donnent un état non vérifié. Aucun identifiant ni jeton d’accès n’est configuré.

Les sources privées configurées dans `NuGet.Config`, `.npmrc` ou Cargo ne sont pas contactées ni évaluées par ce socle. Les dépendances Cargo `path`, Git, workspace et registry personnalisé, ainsi que les spécifications npm non versionnées (URL, Git, workspace, fichier ou alias), ne sont pas envoyées au registre public et restent non vérifiées. Pour NuGet/npm, l’écran affiche explicitement le nom/la version qui seraient transmis aux services publics : ne pas donner le consentement pour un identifiant privé ou confidentiel.

## Plan, confirmation et écriture

`DependencyUpdateService.AnalyzeProject` produit les entrées à partir de l’inventaire local. `CheckAsync` effectue une consultation uniquement si son argument de consentement vaut `true`. `CreatePlan` ne modifie aucun fichier : il affiche une différence uniligne exacte, l’empreinte SHA-256 du manifeste lu et le statut d’applicabilité.

L’application exige séparément le plan et l’empreinte confirmée. Elle refuse une empreinte différente, un manifeste ou chemin changé, une destination extérieure au dossier de projet, les liens symboliques, les formats ambigus et les déclarations non prises en charge. La sortie est écrite dans un fichier voisin temporaire puis remplacée atomiquement après une nouvelle vérification d’empreinte. Une modification concurrente constatée annule l’opération.

Les écritures prises en charge sont volontairement limitées aux références NuGet XML simples, aux valeurs npm uniques de `package.json`, aux exigences Python épinglées `==`/`===` dans `requirements.txt` et aux chaînes de version Cargo simples dans `Cargo.toml`. Les configurations Python `pyproject.toml`, sources personnalisées, ranges complexes, déclarations ambiguës ou fichiers centraux NuGet hors du dossier de projet ne sont pas modifiés. Le refus est explicite plutôt que de réécrire un document entier ou de deviner sa sémantique.

Le plan ne touche qu’au manifeste affiché dans le diff. Les fichiers de verrouillage ne sont pas modifiés ; aucune restauration, installation, résolution supplémentaire, commande de gestionnaire, script ou hook n’est implicite. Après confirmation, l’utilisateur peut lancer lui-même la commande de restauration ou de test adaptée à son projet.

## API d’intégration

`FrameForge.Core.DependencyUpdatePolicy` porte la règle déterministe de version majeure/stable, sans réseau. `FrameForge.Infrastructure.PackageRegistryClient` fournit les métadonnées et les avis simulables par injection d’un `HttpMessageHandler`. `DependencyUpdateService` expose l’inventaire local, la consultation, la préparation du diff et l’application vérifiée.

## CLI et paramètres

La factory `DependencyCommands.Create()` fournit la commande `deps` (alias `dependencies`) à raccorder à la CLI ; sans ce raccordement elle n’est pas accessible depuis l’exécutable. Elle exige un dossier de projet absolu explicite et ne vérifie jamais plusieurs paquets en réseau implicitement :

```text
frameforge deps check --project /chemin/du/projet --json
frameforge deps check --project /chemin/du/projet --package alpha --ecosystem npm --allow-network --json
frameforge deps update --project /chemin/du/projet --package alpha --ecosystem npm --version 1.4.0 --dry-run
frameforge deps update --project /chemin/du/projet --package alpha --ecosystem npm --version 1.4.0 --expected-sha256 EMPREINTE_DU_PLAN --yes
```

Sans `--allow-network`, `check` reste local et les versions récentes ainsi que les avis sont non vérifiés. Avec ce consentement, le nom sélectionné et sa version résolue peuvent être transmis aux sources publiques : ne pas l’utiliser pour des identifiants confidentiels. `--package` et `--ecosystem` sont obligatoires pour toute consultation réseau ; les déclarations ambiguës sont refusées. Écosystèmes acceptés : `nuget`, `npm`, `python`, `cargo`. `--json` est disponible pour les lectures (`check`, et `update --dry-run`).

`update` utilise une cible stable explicitement fournie et ne contacte aucun registre : l’utilisateur choisit cette cible après vérification éventuelle. Un `--dry-run` affiche le diff exact et l’empreinte SHA-256 sans écrire ; l’application exige cette empreinte ainsi que `--yes` ou une confirmation interactive. Une empreinte périmée ou un changement majeur est refusé. Aucune commande externe n’est lancée et seul le manifeste est modifié, jamais le verrou. Les paramètres exposent ces règles et un accès direct à l’écran Dépendances ; aucun interrupteur factice ni préférence de réseau automatique n’est ajouté.

## Tests d’intégration optionnels

Dans la validation de 934 tests réussis et 2 ignorés, le premier élément ignoré est la théorie `RecipeIntegrationTests.GeneratesBuildsAndExercisesRecipe` : elle couvre six recettes (ASP.NET Core, Avalonia, React, FastAPI, Next.js et Tauri), mais xUnit la compte comme une théorie ignorée lorsque `FRAMEFORGE_RECIPES_FULL` n’est pas égal à `1`. L’opt-in `FRAMEFORGE_RECIPES_FULL=1` autorise explicitement ses téléchargements et compilations réels ; `FRAMEFORGE_RECIPES_PYTHON` permet de choisir l’exécutable Python (défaut : `python3`). Ne pas activer cet opt-in pour un test hors ligne.

Le deuxième élément ignoré est `PostgreSqlIntegrationTests.PostgreSqlMigratesAndPersistsVersionedDocumentsKeysAuditAndSynchronization` : il ne s’exécute que si `FRAMEFORGE_TEST_POSTGRES_PORT` indique le port d’un PostgreSQL local déjà préparé sur `127.0.0.1`, avec base `frameforge_test` et utilisateur `postgres`. Il ne démarre pas PostgreSQL lui-même. Ces deux ignores ne concernent pas les tests HTTP simulés des dépendances.

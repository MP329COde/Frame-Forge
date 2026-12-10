# API du serveur auto-hébergé

## Périmètre livré — SRV-06/07/08/10

Le serveur persiste et distribue des **données déclaratives**, jamais des projets générés.
Les recettes sont validées par `RecipeLoader` du Core, sans planification, lancement de
processus, restauration de paquets, accès réseau ou génération de fichiers. Une opération
`run-executable` reconnue par le contrat reste une donnée inerte. Aucun endpoint
d’exécution ou d’import de chemin/URL n’est exposé.

SQLite est le fournisseur par défaut ; PostgreSQL est optionnel avec
`FrameForge__DatabaseProvider=PostgreSql` et
`FrameForge__PostgreSqlConnectionString` fournie hors dépôt. La migration additive
`20261209160000_AddSharedDocuments` conserve les migrations, le catalogue, les clés
et l’audit existants. Au premier démarrage après migration, les recettes déjà persistées
sont inscrites une seule fois dans l’historique et le journal (`shared-documents-v1`).
Les recettes intégrées commencent donc avec une révision `1`, sans modèle partagé initial.
Les nouvelles écritures, l’historique, le journal et l’audit de mutation sont transactionnels.
Les tables ne doivent pas être modifiées directement : une modification hors API ne crée
ni révision ni événement de synchronisation.

## Transport et droits

- Santé : `GET /api/v1/health`, publique.
- Catalogue et fiches conservés : `GET /api/v1/catalog`, `GET /api/v1/frameworks/{id}`.
  Aucune écriture du catalogue/framework n’est ajoutée.
- Lectures de données et `/openapi/v1.json` publiques par défaut ;
  `FrameForge__RequireApiKey=true` exige une clé Bearer avec portée `read`.
- **Tout POST, PUT ou DELETE métier exige toujours une clé Bearer active avec portée
  `write`, même lorsque la lecture est publique.** Une clé `write` seule ne donne pas
  `read` en mode privé. Les clés sont administrées localement avec `admin keys`.
- Clé absente/invalide/expirée/révoquée : `401`, avec `WWW-Authenticate: Bearer`.
  Clé active sans la bonne portée : `403`. Aucun corps métier n’est traité avant ce contrôle.
- Politique HTTPS inchangée : accès non local refusé sans HTTPS. Seules les IP déclarées
  dans `FrameForge__TrustedProxies` (séparées par virgules) peuvent fournir
  `X-Forwarded-For` et `X-Forwarded-Proto`. Ne pas déclarer de proxy non maîtrisé.
- Limiteur existant partagé par routes API et OpenAPI : **120 requêtes par minute par IP**,
  fenêtre fixe, aucune file d’attente, puis `429`. Les échecs d’authentification consomment
  aussi ce budget. L’adresse transmise n’est prise en compte que depuis un proxy approuvé.
- Stockage SQLite : `FrameForge__DataDirectory`, fichier `frameforge-server.db` ;
  PostgreSQL utilise la base explicitement configurée.
  Aucun secret Bearer ni contenu de document n’est ajouté à l’audit.

## Routes recettes et modèles

Dans le tableau, `{collection}` est `recipes` ou `templates`.

| Méthode et route sous `/api/v1` | Contrat |
| --- | --- |
| `GET /{collection}?offset=0&limit=20` | Tableau des documents courants non retirés. |
| `GET /{collection}/{id}` | Document courant et en-tête `ETag`, ou `404`. |
| `GET /{collection}/{id}/versions?offset=0&limit=20` | Tableau `{version, revision}`, par révision croissante ; vide si identifiant inconnu. |
| `GET /{collection}/{id}/versions/{version}` | Document historique immuable et son `ETag`, ou `404`. |
| `POST /{collection}` | Publication explicite d’un **nouvel identifiant** ; document complet en corps. `201`, `Location` et `ETag`. |
| `PUT /{collection}/{id}` | Publication explicite d’une **nouvelle version** du document existant, corps complet et `If-Match` obligatoires. `200` et nouvel `ETag`. Aucun upsert. |
| `DELETE /{collection}/{id}` | Retrait du document courant avec `If-Match`, **sans corps**. `204` et nouvel `ETag`. |

Les listes gardent leur forme tableau ; la liste recettes existante est désormais paginée.
Ordre : position du catalogue puis identifiant pour les recettes, identifiant pour les
modèles. `offset` est compris entre **0 et 100 000**, `limit` entre **1 et 100** (défaut 20).
Une page peut être vide. Ces listes ne sont pas un instantané : employer `/sync` pour un
rattrapage cohérent pendant des mutations concurrentes.

Identifiants canoniques : **1 à 64 caractères**, `[a-z0-9]+(?:-[a-z0-9]+)*`.
Les lectures acceptent les majuscules ASCII en les normalisant ; les mutations exigent
la forme canonique et l’égalité exacte identifiant route/corps.
Les deux collections ont des espaces de noms distincts. Un identifiant intégré est
déjà réservé ; il n’est pas écrasé par POST.

Versions : **1 à 64 caractères**, triplet numérique `major.minor.patch` sans zéro initial,
éventuellement suivi de `-` et de segments ASCII minuscules/chiffres séparés par `.` ou `-`.
Pas de métadonnée `+build`. La révision serveur n’est pas la version : elle est un entier
64 bits positif, croissant par document. Une mise à jour peut désigner une version
sémantiquement antérieure si elle est nouvelle : le choix du courant reste explicite.

### Collisions, concurrence et retrait

- `(collection, id, version)` est unique et immuable. POST sur un identifiant réservé
  ou PUT réutilisant une version : `409`, sans modification de données.
- GET courant retourne par exemple `ETag: "2"`. PUT/DELETE exigent exactement
  `If-Match: "2"`. Absence : `428` ; révision périmée : `412` ;
  joker, ETag faible, liste, valeur négative ou non canonique : `400`.
  POST refuse `If-Match` et `If-None-Match`. Les autres préconditions HTTP ne remplacent
  jamais `If-Match` ; aucune réponse conditionnelle `304` n’est implémentée.
- Une transaction SQLite **IMMEDIATE** ou une transaction PostgreSQL, une révision
  contrôlée comme jeton de concurrence EF et des clés/index uniques protègent aussi
  deux instances utilisant la même base.
  Un verrou non disponible après le délai SQLite existant (30 secondes) donne `503`
  avec `Retry-After: 1` sur ces routes.
- DELETE ajoute un tombstone et incrémente la révision, sans effacer l’historique.
  Le courant devient `404` et disparaît des listes ; les anciennes versions restent
  lisibles et peuvent encore être référencées par un modèle. Un nouveau retrait ou
  une mise à jour d’un document retiré donne `404`. La réutilisation de son identifiant
  par POST reste interdite (`409`) : aucune résurrection implicite.

## Corps JSON stricts et bornes

POST/PUT exigent `application/json`, encodage UTF-8 (paramètre `charset` facultatif),
sans `Content-Encoding`. Autres types/encodages : `415`.
Le corps est limité à **65 536 octets**, avec ou sans `Content-Length` (y compris chunked) :
dépassement `413`. La représentation JSON canonique persistée est elle aussi limitée
à **65 536 octets** ; un contenu dont l’échappement dépasse cette borne donne `400`.
Les en-têtes restent limités à **16 384 octets** par Kestrel.

JSON : profondeur **32**, objet conforme au contrat, propriétés sensibles à la casse,
aucun champ inconnu, propriété dupliquée même imbriquée, commentaire, virgule finale
ou document supplémentaire. Ces erreurs, les champs obligatoires absents/null invalides,
les références absentes et les limites métier donnent `400`. Les paramètres de requête
inconnus sont refusés sur les nouvelles routes ; les paramètres numériques dupliqués,
signés ou hors intervalle sont refusés. Les mutations n’acceptent aucun paramètre de requête.

### Recettes

Corps `RecipeDefinition`, schéma **1**, décrit dans [RECIPES.md](RECIPES.md).
Validation Core intégrale : générateurs déclaratifs reconnus, outils/arguments bornés,
chemins relatifs sûrs, variables non secrètes et références de gabarits cohérentes.
Les énumérations numériques et outils arbitraires (`sh`, etc.) sont refusés.
Le framework doit exister dans le catalogue persistant ; les modules sont résolus contre
le catalogue intégré réel (existence, compatibilité, dépendances et conflits).

Bornes serveur supplémentaires : **16 outils**, **50 variables**, **32 modules**,
**100 gabarits**, **100 étapes**. Les autres bornes Core restent applicables, notamment
120 caractères pour le nom, 64 000 caractères par contenu `create-file`, 128 arguments
par `run-executable`, 2 048 caractères par argument et délai déclaré de 1 à 3 600 secondes.
Ce délai ne déclenche aucun processus : il est uniquement validé comme donnée.
La validation n’atteste ni la générabilité d’un projet, ni l’absence de collisions après
substitution d’un nom de projet, ni le niveau de support annoncé par l’éditeur.
Ne jamais placer de secrets dans les documents : les lectures peuvent être publiques.

### Modèles partagés

Un modèle est un préréglage déclaratif versionné, pas une archive ni un gabarit exécutable.
Tous les champs ci-dessous sont obligatoires, `schemaVersion` vaut **1** :

```json
{
  "schemaVersion": 1,
  "id": "api-equipe",
  "version": "1.0.0",
  "name": "API de l’équipe",
  "recipeId": "asp-net-core",
  "recipeVersion": "1.0.0",
  "moduleIds": []
}
```

Le nom contient 1 à 120 caractères, n’est pas blanc et n’inclut aucun caractère de contrôle.
`recipeId` et `recipeVersion` épinglent une version réellement persistée, y compris
une ancienne version retirée du courant. `moduleIds` contient au plus **32 identifiants
canoniques distincts**. Les modules du modèle et de la recette sont résolus ensemble :
module inconnu, incompatible, dépendance introuvable ou conflit refusé. Aucun chemin
de fichier, script ou champ d’exécution n’appartient à ce contrat.

## Synchronisation incrémentale bornée — SRV-08

`GET /api/v1/sync?after=0&limit=20` retourne :

```json
{
  "nextCursor": 3,
  "upperBound": 3,
  "hasMore": false,
  "changes": [
    {
      "sequence": 3,
      "kind": "recipes",
      "id": "react",
      "version": "1.0.0",
      "revision": 1,
      "deleted": false,
      "document": {}
    }
  ]
}
```

L’extrait illustre la forme seulement : `document` contient le document complet, et
les autres événements de l’import ne sont pas reproduits.

1. Commencer avec `after=0`, ou le dernier `nextCursor` durablement appliqué.
2. Conserver le `upperBound` de la première réponse. Tant que `hasMore` vaut `true`,
   appeler `?after=<nextCursor>&until=<upperBound>&limit=<limite>`.
3. Appliquer les changements par `sequence` croissante ; `kind` distingue les collections.
   Une publication/mise à jour fournit le document **de cette révision**, pas le courant
   relu plus tard. Un retrait fournit `deleted: true`, `document: null`, l’identifiant,
   la dernière version et la nouvelle révision.
4. Persister le curseur **après** application de la page. Les événements peuvent être rejoués :
   dédupliquer par séquence/révision. À la fin, `nextCursor == upperBound`.
5. Pour le prochain cycle, omettre `until` afin de capturer les nouvelles mutations.

`after`/`until` sont des entiers 64 bits non négatifs : `0 <= after <= until <= maximum`
connu au traitement de la requête ; un curseur futur ou une borne invalide donne `400`.
Sans `until`, le serveur capture le maximum avant de sélectionner les événements.
Les écritures ultérieures n’entrent pas dans cet intervalle. Une page sans changement
est normale, ne remet pas le curseur à zéro et n’indique pas de données à effacer.
Les séquences ne sont pas promises contiguës.

Chaque réponse contient au plus **100 événements** (défaut 20, minimum 1) et
**262 144 octets JSON sérialisés**, enveloppe comprise : le nombre effectif peut être
inférieur à `limit`. Le curseur avance uniquement sur les événements effectivement livrés.
La requête matérialise au plus `limit` lignes, chaque document publié étant borné à 65 536
octets ; elle ne charge pas le journal entier. Les listes ordinaires sont bornées en nombre,
pas à 262 144 octets : jusqu’à 100 documents de 65 536 octets, plus la syntaxe du tableau.

Le journal couvre **recettes et modèles seulement**, pas le catalogue de frameworks,
les modules intégrés, les clés ou l’audit. Il n’existe ni filtre par utilisateur,
propriété privée par document, synchronisation montante automatique, résolution de conflit
côté client, purge/rétention, compactage ni quota disque global. Historique et tombstones
sont conservés sans expiration pour ne pas invalider silencieusement les anciens curseurs.
Les curseurs sont locaux à une base ; après remplacement de base, le client doit faire
une resynchronisation complète explicite. Le lot ne couvre pas PostgreSQL, déploiement
ou sauvegarde/restauration.

## Choix SRV-14 : pas de projet `FrameForge.Contracts` à ce stade

Le domaine fournit déjà `RecipeDefinition`, son schéma et son validateur strict.
Les réponses recettes réutilisent ce contrat sans le dupliquer ; le modèle partagé reprend
la sémantique de `ProjectTemplatePreset` mais ajoute sa propre version de publication.
Les quelques DTO HTTP (`SharedTemplateDefinition`, versions, changements, page de sync)
restent dans `FrameForge.Server/SharedDocumentContracts.cs`.

Le client Infrastructure partagé par CLI/Desktop consomme maintenant ces routes avec
ses DTO de transport minimaux et sa validation bornée ; il ne référence pas Server/EF.
Deux tests de contrat exécutent ce client contre les vraies routes : authentification,
publication suivie de synchronisation, tombstone, révocation, conservation du cache et
refus de confondre lecture publique et connexion authentifiée. La version HTTP `/api/v1`
reste la frontière de compatibilité ; les documents du cache sont inertes et ne deviennent
pas des recettes exécutables. Une assembly `FrameForge.Contracts` n’est pas introduite
pour ce seul transport en lecture : réévaluer l’extraction si des clients publient ou si
les contrats évoluent, sans introduire HTTP/EF dans le Core ni remplacer sa validation.

## Vérification locale

Tests d’intégration sur vrai Kestrel et SQLite : droits publics/privés, expiration/révocation,
concurrence entre deux instances, versions immuables, reprise/migration de base existante,
pagination/cursors, tombstones persistants, JSON strict, tailles avec et sans longueur,
réponse sync bornée en octets, limite de débit et opérations publiées restant inertes.
Les tests existants santé, catalogue, OpenAPI, HTTPS et proxys sont conservés.

```sh
dotnet test tests/FrameForge.Server.Tests/FrameForge.Server.Tests.csproj --no-restore
dotnet format src/FrameForge.Server/FrameForge.Server.csproj --no-restore --verify-no-changes
dotnet format tests/FrameForge.Server.Tests/FrameForge.Server.Tests.csproj --no-restore --verify-no-changes
```

Validation locale macOS/.NET 10 : **86 tests serveur réussis**, aucun ignoré,
et les deux vérifications de format ciblées réussies ; pas de validation de déploiement
ni d’exécution distante.
Les fichiers PLAN/AVANCEMENT ne sont pas modifiés dans ce lot à périmètre exclusif.

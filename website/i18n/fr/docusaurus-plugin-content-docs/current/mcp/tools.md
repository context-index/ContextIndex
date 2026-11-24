---
title: Référence des outils
description: Tous les outils MCP de ContextIndex avec leurs arguments (type, valeur par défaut, limites), leurs champs de résultat et leurs messages d'erreur, ainsi que les clés d'entité, les niveaux de certitude et les filtres de preuves communs aux outils de graphe.
---

ContextIndex enregistre **15 outils en lecture seule**. Ils sont identiques sur le serveur stdio local et sur le point de terminaison distant `/mcp`, et la
page [Intégrations et MCP](./connect-a-client.md#the-integrations-mcp-page) les répertorie sous <span class="ci-ui">Outils MCP</span>.
Cette page décrit chaque argument et chaque champ de résultat tels qu'ils sont implémentés par le serveur. Les descriptions des outils entre guillemets sont celles
que les agents reçoivent dans `tools/list`.

## Vue d'ensemble {#at-a-glance}

| Outil | Réponses | Question type |
|---|---|---|
| [`search_knowledge`](#search_knowledge) | Passages de documentation et de code, avec citations | « Où le statut de la commande est-il modifié ? » |
| [`get_document`](#get_document) | Le texte d'un document, par plages de lignes | « Affichez les lignes 40–80 de schema.sql. » |
| [`get_document_hierarchy`](#get_document_hierarchy) | L'arborescence numérotée de la documentation (1, 1.1, 1.1.2 …) | « Que contient le chapitre 1.2 ? » |
| [`get_table_details`](#get_table_details) | Colonnes, clés, index, déclencheurs et utilisations d'une table ou d'une vue | « Quelle est la structure de la table Orders et quels éléments y écrivent ? » |
| [`find_entities`](#find_entities) | Entités par nom : tables, classes, méthodes, points de terminaison, fonctionnalités … | « Existe-t-il une classe appelée PaymentService ? » |
| [`get_entity_relationships`](#get_entity_relationships) | Les définitions et les relations directes d'une entité | « Qu'appelle OrderService et quels éléments l'appellent ? » |
| [`trace_dependencies`](#trace_dependencies) | Un graphe de dépendances sur plusieurs niveaux | « De quoi dépend le passage en caisse, sur trois niveaux ? » |
| [`analyze_impact`](#analyze_impact) | Les éléments qu'une modification peut affecter, regroupés par nature | « Qu'est-ce qui cesse de fonctionner si je modifie la table Orders ? » |
| [`get_impact_diagram`](#get_impact_diagram) | Un diagramme de flux Mermaid des relations | « Représentez les éléments qui utilisent Orders. » |
| [`get_project_structure`](#get_project_structure) | Sous-projets, solutions, dépendances, points d'entrée, tests, arborescence des dossiers | « Quels projets figurent dans la solution ? » |
| [`get_project_information`](#get_project_information) | Projets, dossiers source, état Git, liens, statistiques | « Quels projets sont indexés ? » |
| [`get_indexing_status`](#get_indexing_status) | Exécutions d'indexation en cours et récentes, embeddings en attente, problèmes | « L'index est-il à jour ? » |
| [`get_architecture_map`](#get_architecture_map) | Modules, services, contrôleurs, accès aux données et leurs communications | « Affichez l'architecture du backend. » |
| [`get_file_dependencies`](#get_file_dependencies) | Les éléments dont dépend un fichier et ceux qui en dépendent | « Quels éléments utilisent Orders.cs ? » |
| [`get_cross_project_map`](#get_cross_project_map) | Relations entre projets | « Comment l'application mobile et l'API sont-elles reliées ? » |

Il n'y a ni ressources MCP ni prompts.

## Format des résultats {#result-format}

- Chaque appel renvoie **un bloc de contenu textuel** contenant un document JSON (noms en camelCase, valeurs d'énumération en minuscules). Les champs dont la valeur
  est `null` sont omis. `get_impact_diagram` fait exception : son texte est le code source Mermaid lui-même.
- Il n'y a ni `structuredContent` ni `outputSchema` ; analysez le texte JSON.
- Chaque emplacement indique le projet, le dossier source (`source`), le chemin relatif à ce dossier et les numéros de ligne à partir de 1. Les résultats de recherche
  contiennent aussi une `citation` prête à l'emploi (`project/source/path:start-end`).
- Les résultats contiennent uniquement les projets que l'appelant peut lire (tous les projets activés pour le serveur stdio local).

## Concepts communs {#common-concepts}

### Clés et noms d'entité {#entity-keys}

Les outils de graphe acceptent une valeur `entity` (ou `table`) : soit une **clé** renvoyée par d'autres outils, soit un **nom**.

| Entrée | Exemple | Résolution |
|---|---|---|
| Clé | `table:sales.orders`, `type:shop.backend.order`, `endpoint:get /api/orders/{id}`, `feature:order management`, `module:billing` | Clé exacte. Les clés SQL sont normalisées (`table:dbo.Orders` → `table:dbo.orders`). Les clés peuvent contenir des espaces. |
| Nom | `Orders`, `OrderService` | Correspondance du nom sans distinction de casse. Sans correspondance, le nom est essayé comme clé de table, de vue, de type et de fonctionnalité. |
| Nom qualifié | `dbo.Orders`, `sales.Orders` | Recherche d'une correspondance sur le dernier segment, puis comparaison avec la fin du nom qualifié. |

Les documents et les sections ne sont pas résolus par nom. Lorsqu'un nom correspond à plusieurs entités et qu'aucune ne constitue clairement la définition la plus solide,
l'appel échoue en indiquant les candidats, par exemple :
<span class="ci-msg">'Orders' matches 2 entities. Use one of the keys. Candidates: table:archive.orders (table, schema.sql:3), table:sales.orders (table, schema.sql:9)</span>
(25 candidats au maximum). Relancez l'appel avec l'une des clés, ou restreignez `projectIds`. Une clé ou un nom d'entité doit comporter de 1 à 512 caractères.

### Certitude {#certainty}

| Valeur | Signification |
|---|---|
| `verified` | Prouvé par un analyseur syntaxique ou un compilateur (contrainte DDL, symbole Roslyn résolu, manifeste de compilation) |
| `documented` | Indiqué explicitement dans la documentation (tableaux structurés, diagrammes, front matter, DDL documenté, liens) |
| `inferred` | Déduit par heuristique (correspondance de nom, mention textuelle, convention de nommage) : il s'agit uniquement d'une relation potentielle |
| `unknown` | Cible ou nature indéterminée : références non résolues ou ambiguës |

Par défaut, les outils de graphe utilisent les faits **vérifiés et documentés**. `includeInferred=true` ajoute les faits déduits ;
`minimumCertainty` (`verified`, `documented` ou `inferred`) définit explicitement le niveau de certitude minimal et **prend le pas sur** `includeInferred`.
`minimumCertainty=verified` conserve uniquement les faits prouvés à partir du code ou du DDL ; les faits exclus sont comptabilisés dans les notes d'exhaustivité. Chaque
résultat de graphe indique les niveaux utilisés dans `includedCertainty` (par exemple `verified,documented`).

Les relations comportent aussi une valeur `resolution` : `exact`, `name` (résolution par nom uniquement), `ambiguous`, `unresolved`, `external` ou `pending`.

### Filtres de preuves {#common-filters}

La plupart des outils acceptent les trois mêmes filtres. Ils s'appliquent aux **documents servant de preuves** d'un fait : les entités et les relations sont enregistrées
une fois par document dans lequel elles ont été trouvées, et un fait est retenu lorsqu'au moins un de ses documents de preuve satisfait aux critères. Une relation trouvée dans un
fichier commité et dans une copie non commitée satisfait donc au filtre `committedOnly` grâce au fichier commité, et seule cette preuve est
renvoyée.

| Argument | Type | Valeur par défaut | Effet |
|---|---|---|---|
| `branch` | chaîne | – | Uniquement les faits dont les preuves proviennent de documents indexés depuis cette branche Git. |
| `approvedOnly` | booléen | `false` | Uniquement les faits dont les preuves proviennent de dossiers source approuvés (centraux) ; les copies de travail locales sont exclues. |
| `committedOnly` | booléen | `false` | Uniquement les faits dont les preuves proviennent de contenu commité ; les modifications locales non commitées sont exclues. |

Chaque emplacement de preuve (`evidence`, `location`, `primaryLocation`) comporte `scope` (`local` ou `approved`), `branch`, `commit` et
`uncommitted`. Les résultats dont les preuves sont **uniquement** non commitées sont marqués `uncommittedOnly: true`, ceux dont les preuves sont uniquement locales sont marqués
`localOnly: true`, et les éléments d'impact atteints uniquement par de telles relations sont marqués `pathUncommitted: true`. Sans filtres, les faits locaux et
non commités sont inclus et marqués, ce qui permet à un développeur de voir l'effet de sa copie de travail ; les agents qui doivent s'appuyer sur des
connaissances révisées transmettent `approvedOnly=true` et/ou `committedOnly=true`.

### Objets de résultat communs {#shared-objects}

**Emplacement** (`primaryLocation`, `location`, `evidence`) : `documentId`, `projectId`, `source`, `path`, `startLine`, `endLine`,
`certainty`, `scope`, `branch`, `commit`, `uncommitted`.

**Résumé d'entité** (dans `find_entities`, `get_entity_relationships`, `get_table_details`) : `key`, `kind`, `name`, `qualifiedName`,
`projects`, `primaryLocation`, `definitions` (nombre de définitions), `certainty` (le niveau le plus élevé), `uncommittedOnly`, `localOnly`.

**Définition** : `location`, `signature`, `description`, `properties` (par exemple `{"schema": "sales"}`), `origin`.

**Relation** (dans `get_entity_relationships`, `get_table_details`) : `kind` (par exemple `foreign_key`, `calls`, `reads`, `writes`,
`maps_to`, `on_table`), `direction` (`outgoing` ou `incoming`), `otherKey`, `otherName`, `otherKind`, `certainty`, `resolution`,
`evidence`, `description`, `crossProject`, `uncommittedOnly`, `localOnly`.

**Nœud de graphe** (dans `trace_dependencies`, `analyze_impact`) : `key`, `kind`, `name`, `projects`, `distance` (nombre d'étapes depuis le point de départ),
`resolved`, `location`, `uncommittedOnly`, `localOnly`.

**Arête de graphe** : `from`, `to`, `kind`, `certainty`, `resolution`, `evidence`, `crossProject`, `uncommittedOnly`, `localOnly`.

**Exhaustivité** (outils de graphe) : `truncated`, `unresolvedReferences`, `ambiguousReferences`, `excludedInferredEdges`, `cyclesDetected`,
`notes` (explications en langage courant telles que <span class="ci-msg">The node limit was reached; the result is truncated.</span>) et
`isComplete` (vrai lorsqu'aucun élément n'a été tronqué, n'est non résolu ou ambigu).

**Graphe de l'explorateur** (`get_architecture_map`, `get_file_dependencies`, `get_cross_project_map`) :

| Champ | Contenu |
|---|---|
| `view` | `architecture`, `files` ou `cross-project` |
| `nodes[]` | `id` (stable au sein de la vue, par exemple `m:shop/backend` ; transmettez-le dans `expand`), `kind`, `category`, `label`, `key`, `projectId`, `parent`, `isGroup`, `collapsed`, `memberCount`, `counts` (membres par nature), `summary`, `role`, `roleCertainty`, `certainty`, `location`, `resolved`, `focus`, `distance`, `expandable`, `storage`, `status`, `uncommittedOnly`, `localOnly`, `properties` |
| `edges[]` | `id`, `source`, `target`, `kind`, `certainty`, `verified`, `inferredOnly`, `resolution`, `count` (relations agrégées dans l'arête), `aggregated`, `crossProject`, `crossBoundary` (entre modules ou projets), `inCycle`, `declared`, `uncommittedOnly`, `localOnly`, `evidence[]` (`location`, `fromKey`, `toKey`, `fromName`, `toName`, `kind`, `certainty`, `resolution`, `origin`, `description`) |
| `focusId` | Le nœud du fichier ou du projet ciblé |
| `cycles` | Listes d'identifiants de nœuds formant un cycle |
| `completeness` | `truncated`, `nodeLimit`, `edgeLimit`, `omittedNodes`, `omittedEdges`, `filteredNodes`, `depthLimitReached`, `scanLimitReached`, `unresolvedReferences`, `excludedInferred`, `cyclesDetected`, `notes`, `isComplete` |
| `includedCertainty` | Les niveaux de certitude utilisés |
| `projects`, `failedProjects`, `partial` | Les projets inclus (`id`, `name`, `storage`, `status` : `searched` ou `failed`), ceux dont la base de données a rencontré une erreur, et une indication du caractère partiel du résultat |
| `nodeKinds`, `relationKinds`, `branches` | Les natures et les branches présentes (pour le filtrage) |
| `elapsedMs`, `generation` | Durée et génération de l'index à partir de laquelle le résultat a été construit |

### Limites {#limits}

| Limite | Valeur par défaut | Maximum | Paramètre |
|---|---|---|---|
| Résultats de recherche par page | 10 | 50 | `SearchDefaultPageSize`, `SearchMaxPageSize` |
| Résultats de recherche accessibles par pagination | – | les 1000 premiers | – |
| `find_entities` par page | 25 | 100 | – |
| Profondeur du graphe (`trace_dependencies`, `analyze_impact`, `get_impact_diagram`) | 3 | 8 | `GraphDefaultDepth`, `GraphMaxDepth` |
| Nœuds du graphe (`trace_dependencies`, `analyze_impact`) | 100 | 1000 | `GraphDefaultNodeLimit`, `GraphMaxNodeLimit` |
| Nœuds de l'explorateur (`get_architecture_map`, `get_file_dependencies`, `get_cross_project_map`) | 150 | 1000 (`GraphMaxNodeLimit`) | arêtes : quatre par nœud |
| `get_entity_relationships` par direction | 50 | 500 | – |
| Lignes de `get_document` par appel | 400 | 2000 | – |
| Nœuds / profondeur de `get_document_hierarchy` | 300 / 6 | 5000 / 20 | – |
| Sous-projets et dossiers de `get_project_structure` | 200 | 1000 | – |

Les valeurs supérieures à un maximum sont ramenées à ce maximum (sans erreur) ; les valeurs inférieures à 1 sont portées à 1. Ces paramètres sont des paramètres système gérés par les
administrateurs (voir [Paramètres](../administration/settings.mdx)).

## search_knowledge {#search_knowledge}

> Recherchez dans la documentation et le code source indexés (recherche hybride par mots-clés + sémantique par défaut) dans un, plusieurs ou tous les projets accessibles, même
> lorsqu'ils utilisent des bases de données différentes. Chaque résultat indique son projet d'origine (projectId, projectName), sa source, son chemin, les numéros
> de ligne exacts et une citation ; failedProjects répertorie les projets dont la base de données n'a pas pu être interrogée (résultat partiel). Utilisez get_document pour
> obtenir le texte intégral. Les requêtes peuvent être rédigées dans toute langue prise en charge par le modèle d'embedding (par exemple l'anglais, l'allemand, le français, l'italien).

| Argument | Type | Valeur par défaut | Règles |
|---|---|---|---|
| `query` | chaîne | **obligatoire** | De 1 à 1000 caractères (après suppression des espaces en début et en fin). |
| `projectIds` | chaîne[] | tous les projets accessibles en lecture | Les identifiants inconnus, désactivés ou inaccessibles en lecture font échouer l'appel. |
| `mode` | chaîne | `hybrid` | `hybrid`, `keyword` ou `semantic`. |
| `page` | entier | `1` | Numérotation à partir de 1. |
| `pageSize` | entier | `10` | Valeur ramenée dans l'intervalle 1–50 (le maximum configuré). |
| `documentKinds` | chaîne[] | – | Par exemple `markdown`, `text`, `csharp`, `sql`, `dart`, `html`, `svg`, `mermaid`. |
| `branch` | chaîne | – | Uniquement les documents indexés depuis cette branche Git. |
| `pathPrefix` | chaîne | – | Uniquement les chemins commençant par ce préfixe (`docs/` ou `source/docs/` ; les barres obliques inverses sont acceptées). |
| `includeLinkedProjects` | booléen | `false` | Recherchez aussi dans les projets liés depuis les projets sélectionnés. |
| `approvedOnly` | booléen | `false` | Uniquement les sources approuvées (centrales). |
| `committedOnly` | booléen | `false` | Excluez les documents comportant des modifications locales non commitées. |
| `collapseDuplicates` | booléen | `false` | Fusionnez en un seul résultat les passages identiques trouvés dans plusieurs projets ; les autres emplacements sont répertoriés dans `alsoFoundIn`. |

**Résultat.** `query`, `modeRequested`, `modeUsed`, `page`, `pageSize`, `totalResults`, `hasMore`, `projectsSearched`, `results[]`,
`relatedEntities[]`, `warnings[]`, `elapsedMs`, `projects[]` (`id`, `name`, `storage`, `status` : `searched` ou `failed`, `error`),
`failedProjects[]` (`projectId`, `reason`) et `partial`.

Chaque résultat : `documentId`, `chunkId`, `projectId`, `projectName`, `storage` (`sqlite`, `postgresql`, `shared-sqlite` ou
`shared-postgresql`), `source`, `path`, `title`, `kind`, `headingPath`, `startLine`, `endLine`, `excerpt` (8 lignes au maximum),
`excerptStartLine`, `excerptEndLine`, `score`, `matchedBy` (`keyword`, `semantic` ou `hybrid` pour les deux), `branch`, `commit`,
`uncommitted`, `scope`, `otherMatchesInDocument`, `citation`, `alsoFoundIn[]` (`projectId`, `source`, `path`, `startLine`,
`documentId`). `relatedEntities[]` : `key`, `kind`, `name`, `projectId`, `documentId`, `location` (`path:line`), `relations`.

```json
{
  "query": "order status", "modeRequested": "keyword", "modeUsed": "keyword",
  "page": 1, "pageSize": 2, "totalResults": 4, "hasMore": true, "projectsSearched": ["shop"],
  "results": [{
    "documentId": 1099511627778, "chunkId": 1099511627789, "projectId": "shop", "projectName": "Shop system",
    "storage": "sqlite", "source": "database", "path": "schema.sql", "kind": "sql",
    "headingPath": "CREATE PROCEDURE sales.usp_CloseOrder", "startLine": 45, "endLine": 50,
    "excerpt": "BEGIN\n    UPDATE sales.Orders SET Status = 'Closed' WHERE Id = @OrderId;\n…",
    "excerptStartLine": 47, "excerptEndLine": 50, "matchedBy": "keyword", "scope": "local",
    "citation": "shop/database/schema.sql:45-50", "alsoFoundIn": []
  }]
}
```

`modeUsed` diffère de `modeRequested` lorsque la recherche hybride ne dispose d'aucun vecteur pour les projets sélectionnés : la recherche s'effectue uniquement par mots-clés et
`warnings` indique <span class="ci-msg">Semantic search is unavailable for the selected projects; results are keyword-only.</span> D'autres
avertissements signalent les projets sans modèle d'embedding, un modèle indisponible ou les projets dont la base de données a rencontré une erreur (leurs résultats sont absents
et `partial` vaut vrai). Sans projets accessibles en lecture, le résultat est vide et accompagné de l'avertissement <span class="ci-msg">No readable projects match
the request.</span>

## get_document {#get_document}

> Lisez un document indexé (par documentId, ou projectId + path) avec pagination par plages de lignes. Le contenu est renvoyé exactement tel qu'il a été indexé, avec son
> numéro de ligne de début à partir de 1.

| Argument | Type | Valeur par défaut | Règles |
|---|---|---|---|
| `documentId` | entier | – | Issu d'un résultat de recherche. Fournissez soit cet argument, soit `projectId` avec `path`. |
| `projectId` | chaîne | – | Avec `path`. |
| `path` | chaîne | – | Relatif au dossier source, éventuellement préfixé par le nom de la source (`docs/orders.md`). |
| `startLine` | entier | `1` | Première ligne (numérotation à partir de 1). |
| `endLine` | entier | – | Dernière ligne. |
| `maxLines` | entier | `400` | Valeur ramenée dans l'intervalle 1–2000. |
| `includeOutline` | booléen | `false` | Ajoutez le plan des titres. |

**Résultat.** `document` (`documentId`, `projectId`, `source`, `path`, `title`, `kind`, `numbering`, `language`, `lineCount`, `sizeBytes`,
`branch`, `commit`, `uncommitted`, `scope`, `indexedAt`, `modifiedAt`, `analysisStatus`), `startLine`, `endLine`, `totalLines`,
`truncated`, `nextStartLine` (en cas de troncature : la ligne à demander ensuite), `content` et, sur demande, `outline[]` (`numbering`, `title`,
`level`, `startLine`, `endLine`).

Erreurs : <span class="ci-msg">Specify a documentId, or a projectId together with a path (source/relative/path.md).</span> ·
<span class="ci-msg">Le document est introuvable ou vous n'y avez pas accès.</span>

## get_document_hierarchy {#get_document_hierarchy}

> Hiérarchie de la documentation dérivée des titres numérotés (par exemple 1.2.3) et de la structure des documents, avec détection des parents manquants ou ambigus.
> Il ne s'agit pas d'un graphe de dépendances du code.

| Argument | Type | Valeur par défaut | Règles |
|---|---|---|---|
| `projectId` | chaîne | **obligatoire** | |
| `documentId` | entier | – | Un seul document (les titres non numérotés sont alors également inclus). |
| `numberingPrefix` | chaîne | – | Uniquement le sous-arbre correspondant à cette numérotation, par exemple `1.2`. |
| `includeUnnumbered` | booléen | `false` | Incluez les titres non numérotés. |
| `maxDepth` | entier | `6` | Valeur ramenée dans l'intervalle 1–20. |
| `maxNodes` | entier | `300` | Valeur ramenée dans l'intervalle 1–5000. |

**Résultat.** `projectId`, `roots[]`, `issues[]`, `totalSections`, `returnedNodes`, `truncated` et la `note` <span class="ci-msg">Documentation
hierarchy derived from heading numbering and document structure. It is not a code dependency graph.</span> Chaque nœud : `sectionId`,
`documentId`, `path`, `numbering`, `title`, `level`, `startLine`, `endLine`, `parentResolution` (`structural` = même document,
`same-directory`, `source` = même dossier source, `none` = racine ou parent manquant), `issues` et `children[]`. Chaque problème : `type` (par
exemple `missing-parent`), `sectionId`, `path`, `numbering`, `message` (<span class="ci-msg">No section numbered 1 exists for
1.1.</span>, <span class="ci-msg">Parent 1.2 of 1.2.3 is ambiguous (2 candidates).</span>), `candidates`.

## get_table_details {#get_table_details}

> Détails consolidés d'une table ou d'une vue de base de données : colonnes, clés primaires et étrangères, index, déclencheurs, code et SQL qui y lisent ou y écrivent, et
> documentation — chaque élément étant accompagné de sa provenance (scope, branch, commit, uncommitted) et de son niveau de certitude.

| Argument | Type | Valeur par défaut | Règles |
|---|---|---|---|
| `table` | chaîne | **obligatoire** | Nom ou clé : `Orders`, `dbo.Orders`, `table:dbo.orders`. |
| `projectIds` | chaîne[] | tous les projets accessibles en lecture | |
| `includeInferred` | booléen | `false` | Incluez les utilisations potentielles telles que les mentions textuelles. |
| `minimumCertainty` | chaîne | – | Voir [Certitude](#certainty). |
| `branch`, `approvedOnly`, `committedOnly` | | | Voir [Filtres de preuves](#common-filters). |

**Résultat.** `table` (résumé d'entité), `definitions[]`, `columns[]` (`name`, `dataType`, `nullable`, `primaryKey`, `foreignKey`,
`references` – la clé de la colonne référencée, `description`, `sources` telles que `database/schema.sql:10 (verified, uncommitted)`),
`foreignKeys[]`, `referencedBy[]`, `indexes[]`, `triggers[]`, `usedBy[]` (code et SQL qui lisent ou écrivent dans la table), `documentation[]`
(tous sous forme de relations) et `notes[]` (indiquant par exemple que les utilisations déduites ont été exclues).

## find_entities {#find_entities}

> Recherchez des entités techniques (tables, colonnes, déclencheurs, procédures, classes, méthodes, points de terminaison, fonctionnalités, services, ...) par nom.
> Les emplacements comportent la portée (local/approved), la branche, le commit et l'état uncommitted ; les entités définies uniquement dans des fichiers non commités sont marquées
> uncommittedOnly.

| Argument | Type | Valeur par défaut | Règles |
|---|---|---|---|
| `name` | chaîne | **obligatoire** | Un nom ou une partie de nom (sans distinction de casse). |
| `kinds` | chaîne[] | toutes | Par exemple `table`, `view`, `trigger`, `procedure`, `class`, `interface`, `method`, `endpoint`, `feature`, `service`. |
| `projectIds` | chaîne[] | tous les projets accessibles en lecture | |
| `exact` | booléen | `false` | Correspondance exacte du nom, sans distinction de casse. |
| `page` | entier | `1` | |
| `pageSize` | entier | `25` | Valeur ramenée dans l'intervalle 1–100. |
| `branch`, `approvedOnly`, `committedOnly` | | | Voir [Filtres de preuves](#common-filters). |

**Résultat.** `page`, `pageSize`, `hasMore` et `entities[]` (résumés d'entité). Les correspondances exactes du nom apparaissent en premier, puis les résultats sont triés par nature (application,
fonctionnalité, service, module, point de terminaison, classes … tables, colonnes … documents) et par nom. L'absence de correspondance produit une liste vide, pas une erreur.

## get_entity_relationships {#get_entity_relationships}

> Les définitions d'une entité et ses relations directes entrantes/sortantes, avec leur degré de certitude (vérifié, documenté, inféré, inconnu) et
> l'emplacement des preuves (périmètre, branche, commit, modifications non commitées). Uniquement les relations vérifiées et documentées, sauf si includeInferred ou
> minimumCertainty=inferred est défini.

| Argument | Type | Valeur par défaut | Règles |
|---|---|---|---|
| `entity` | chaîne | **obligatoire** | Clé ou nom ; voir [Clés d'entité](#entity-keys). |
| `projectIds` | chaîne[] | tous les projets accessibles en lecture | |
| `includeInferred` | booléen | `false` | Avec cette option, les références non résolues sont également répertoriées. |
| `limit` | entier | `50` | Nombre de relations par direction, borné à 1–500. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Voir ci-dessus. |

**Résultat.** `entity` (résumé), `definitions[]`, `outgoing[]`, `incoming[]` (relations), `children[]` (entités contenues, telles que les
colonnes d'une table), `truncated` (nombre de relations supérieur à `limit`) et `notes[]`.

## trace_dependencies {#trace_dependencies}

> Parcours des dépendances sur plusieurs niveaux à partir d'une entité : en aval (ce dont elle dépend), en amont (ce qui dépend d'elle) ou dans les deux sens. Parcours borné,
> déterministe, avec détection des cycles et notes sur l'exhaustivité. Les arêtes étayées uniquement par des modifications locales non commitées portent l'étiquette
> uncommittedOnly.

| Argument | Type | Valeur par défaut | Règles |
|---|---|---|---|
| `entity` | chaîne | **obligatoire** | Clé ou nom. |
| `direction` | chaîne | `downstream` | `downstream` (également `outgoing`), `upstream` (également `incoming`, `reverse`) ou `both`. |
| `depth` | entier | `3` | Bornée à 1–8. |
| `relationKinds` | chaîne[] | tous | Par exemple `calls`, `reads`, `writes`, `foreign_key`, `references`, `depends_on`. |
| `includeInferred` | booléen | `false` | |
| `includeUnresolved` | booléen | `false` | Ajoute les références non résolues sous forme de nœuds. |
| `maxNodes` | entier | `100` | Borné à 1–1000. |
| `projectIds`, `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Voir ci-dessus. |

**Résultat.** `root` (nœud), `direction`, `depth` (valeur appliquée), `nodes[]`, `edges[]`, `cycles[]` (listes de clés), `unresolvedEdges[]`
(100 au maximum), `completeness` et `includedCertainty`. `trace_dependencies` sur `module:<name>` suit les relations `depends_on` entre les sous-projets.

## analyze_impact {#analyze_impact}

> Les applications, services, classes, points de terminaison, tables, déclencheurs, procédures, fonctionnalités et documents susceptibles d'être affectés par la modification d'une
> entité. Regroupés par type, avec les chemins de dépendance, le degré de certitude du maillon le plus faible, les preuves et une évaluation explicite de l'exhaustivité. Les relations inférées
> sont incluses uniquement sur demande ; les éléments atteints uniquement par des modifications locales non commitées portent l'étiquette pathUncommitted.

| Argument | Type | Valeur par défaut | Règles |
|---|---|---|---|
| `entity` | chaîne | **obligatoire** | Clé ou nom, par exemple `table:dbo.orders` ou `Orders`. |
| `projectIds` | chaîne[] | tous les projets accessibles en lecture | |
| `depth` | entier | `3` | Bornée à 1–8. |
| `includeInferred` | booléen | `false` | |
| `maxNodes` | entier | `100` | Nombre d'entités affectées, borné à 1–1000. |
| `includeDiagram` | booléen | `false` | Renvoie également un diagramme Mermaid dans `mermaid`. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Voir ci-dessus. |

Une modification d'une entité modifie également ses parties : l'analyse part de l'entité **et** de ses parties contenues (les colonnes d'une table, les
membres d'une classe), répertoriées dans `includedParts`.

**Résultat.** `target` (nœud), `includedParts[]`, `affectedProjects[]`, `groups[]` (`kind`, `count`, `items[]`), `unresolvedEdges[]`,
`cycles[]`, `completeness`, `includedCertainty`, `mermaid` (sur demande) et l'avertissement `disclaimer` <span class="ci-msg">Derived from indexed,
source-backed evidence only. Absence of a result does not prove absence of a dependency.</span> Chaque élément : `entity` (nœud), `distance`,
`pathCertainty` (le degré de certitude le plus faible sur le chemin), `pathUncommitted`, `explanation` (la chaîne de dépendance décrite en toutes lettres) et `path[]`
(arêtes).

## get_impact_diagram {#get_impact_diagram}

> Organigramme Mermaid du graphe des relations d'une entité (trait plein = vérifié/documenté, pointillé = inféré/non résolu).

| Argument | Type | Valeur par défaut | Règles |
|---|---|---|---|
| `entity` | chaîne | **obligatoire** | Clé ou nom. |
| `direction` | chaîne | `upstream` | `upstream`, `downstream` ou `both` (notez la valeur par défaut différente). |
| `depth` | entier | `3` | Bornée à 1–8. |
| `includeInferred` | booléen | `false` | |
| `projectIds`, `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Voir ci-dessus. |

**Résultat.** Texte source Mermaid (pas du JSON), par exemple :

```text
flowchart LR
    n0[("table: Orders")]
    n1(["feature: Order Management"])
    n4[["procedure: usp_CloseOrder"]]
    n1 -->|"reads"| n0
    n4 -->|"writes"| n0
    classDef root fill:#1f6feb,color:#fff,stroke:#0b3d91;
```

## get_project_structure {#get_project_structure}

> La structure d'un projet : ses sous-projets (les projets d'une solution .NET, les packages d'un espace de travail npm/pnpm/yarn, les packages Dart/Flutter,
> les modules Go, les crates Cargo, les modules Maven/Gradle, les packages Python), avec leur type (web, worker, console, desktop, app, library,
> test), leur framework cible, leur chemin et leur nombre de fichiers ; les dépendances entre projets (dependsOn/usedBy) ; les points d'entrée ; les projets de test ;
> les solutions et espaces de travail avec leurs membres et dossiers de solution ; une arborescence compacte des dossiers avec les fichiers indexés par type ; et les dossiers
> sources configurés dans ContextIndex. […] Les faits proviennent des manifestes de build indexés (.sln/.slnx, .csproj, package.json,
> pubspec.yaml, go.mod/go.work, Cargo.toml, pom.xml, settings.gradle, pyproject.toml) et sont vérifiés. Résultat borné et économe en jetons ;
> ajoutez includePackages pour obtenir les packages externes avec leurs versions.

| Argument | Type | Valeur par défaut | Règles |
|---|---|---|---|
| `projectId` | chaîne | chaque projet accessible en lecture (10 au maximum) | Identifiant ou nom. |
| `depth` | entier | `2` | Profondeur de l'arborescence des dossiers, 0–4 ; `0` l'omet. |
| `includePackages` | booléen | `false` | Répertorie les packages externes de chaque sous-projet avec leurs versions (sinon, uniquement leur nombre). |
| `maxNodes` | entier | `200` | Nombre de sous-projets et de nœuds de dossier par projet, 1–1000. |

**Résultat.** `projects[]` et `notes[]` (par exemple <span class="ci-msg">Only the first 10 of 12 readable projects are described; pass
projectId for another one.</span>). Pour chaque projet : `projectId`, `projectName`, `subProjectCount`, `solutions[]` (`key`, `name`, `kind` :
`solution` ou `workspace`, `ecosystem`, `manifest`, `members` – membres de la solution sous la forme `folder/name`), `subProjects[]`, `dependencies[]`
(`from`, `to`, `external`), `entryPoints[]` (`name`, `type`, `certainty` : vérifié à partir du manifeste ou inféré à partir d'une fonction `main` ou
d'une classe `Program`, `location`), `testProjects[]`, `folderTree[]` (`path`, `depth`, `files`, `kinds`, `subProject`), `sourceFolders[]`
(`name`, `kind`, `enabled`, `gitMode`, `gitRef`, `path` – gestionnaires uniquement, `lastIndexedAt`), `indexedFiles`, `truncated`, `notes[]`.

Chaque sous-projet : `key`, `name`, `ecosystem`, `type` (`web`, `worker`, `console`, `desktop`, `app`, `apphost`, `library`, `test`),
`frameworks`, `sdk`, `outputType`, `assemblyName`, `language`, `version`, `description`, `path`, `manifest`, `manifestLine`,
`certainty`, `files`, `filesByKind`, `dependsOn[]`, `usedBy[]`, `packageCount` et, avec `includePackages`, `packages[]` (`name`,
`version`, `scope`).

:::tip[Questions sur la structure]

« X a-t-il des sous-projets ? », « quels projets font partie de la solution ? », « quels sont les modules ? », « qu'est-ce qui dépend de Y ? » et « comment X est-il
organisé ? » trouvent leur réponse avec `get_project_structure`. `get_project_information` répertorie les **dossiers sources configurés dans
ContextIndex**, qui ne sont pas les sous-projets du projet. `get_architecture_map` affiche les mêmes sous-projets sous forme de nœuds `module` dans un
graphe, avec les services, les contrôleurs et les accès aux données.

:::

## get_project_information {#get_project_information}

> Sans projectId : répertorie les projets accessibles avec leurs statistiques. Avec projectId : dossiers sources, branche/commit Git, liens vers d'autres
> projets, statistiques sur les documents/entités/relations, modèle d'embedding et bref résumé subProjects (noms et types des
> sous-projets trouvés dans les manifestes de build). Les dossiers sources configurés ne sont pas les sous-projets du projet : pour les sous-projets,
> les solutions, les modules, leurs dépendances et la structure des dossiers, appelez get_project_structure.

| Argument | Type | Valeur par défaut | Règles |
|---|---|---|---|
| `projectId` | chaîne | – | Sans cet argument : une liste de tous les projets accessibles en lecture. |

**Résultat.** Une liste de projets, ou un seul projet, avec : `id`, `name`, `enabled`, `indexingMode`, `folders[]` (`id`, `name`, `kind`,
`enabled`, `path` – gestionnaires uniquement, `gitMode`, `gitRef`, `scope`, `lastIndexedAt`, `lastIndexedBranch`, `lastIndexedCommit`),
`linkedProjects[]`, `documents`, `chunks`, `entities`, `relations`, `unresolvedRelations`, `embeddedChunks`, `documentsByKind`,
`entitiesByKind`, `relationsByCertainty`, `lastIndexedAt`, `lastRunStatus` et `storage`. Avec `projectId`, également `embeddingModel` et
`subProjects` (`count`, `items[]` avec `name`, `type`, `ecosystem` et un `hint` invitant à appeler `get_project_structure`).

## get_indexing_status {#get_indexing_status}

> État de l'indexation : tâches en cours avec leur progression, dernières exécutions (réussies), embeddings en attente, relations non résolues et problèmes récents.

| Argument | Type | Valeur par défaut | Règles |
|---|---|---|---|
| `projectId` | chaîne | tous les projets accessibles en lecture | |

**Résultat.** `projects[]` avec `projectId`, `running`, `lastRun`, `lastSuccessfulRun`, `queuedRuns`, `documents`, `chunks`,
`embeddedChunks`, `unresolvedRelations` et `recentProblems[]` (`id`, `runId`, `stage`, `component`, `severity`, `message`, `attempts`,
`createdAt`), ainsi que `recentRuns[]` (les 10 dernières exécutions). Une exécution : `id`, `projectId`, `status`, `trigger`, `fullRebuild`, `queuedAt`, `startedAt`,
`finishedAt`, `durationSeconds`, `filesDiscovered`, `filesAdded`, `filesChanged`, `filesUnchanged`, `filesDeleted`, `filesRenamed`,
`filesFailed`, `filesSkipped`, `chunksEmbedded`, `embeddingsPending`, `entitiesExtracted`, `relationsExtracted`, `summary`, `requestedBy`
et `timings` (durées des étapes en millisecondes, octets lus, temps et pourcentage CPU, pic de mémoire résidente, fichiers et embeddings par seconde).

## get_architecture_map {#get_architecture_map}

> Carte de l'architecture d'un ou de plusieurs projets sous forme de graphe : applications, modules (dossiers de premier niveau et sous-projets issus des manifestes
> de build), services, workers, contrôleurs d'API avec leurs points de terminaison, points d'entrée, accès aux données, objets de base de données et fonctionnalités, avec
> les communications entre eux (relations agrégées avec leur nombre et leurs preuves). Les rôles portent l'étiquette verified (type de base du framework
> résolu), documented ou inferred (convention de nommage) ; crossBoundary signale les communications entre modules ou projets. Résultat borné ; les grands
> modules sont repliés (passez leurs identifiants dans expand). Pour une liste compacte des sous-projets, de leurs dépendances, points d'entrée et tests, utilisez
> get_project_structure.

| Argument | Type | Valeur par défaut | Règles |
|---|---|---|---|
| `projectIds` | chaîne[] | tous les projets accessibles en lecture | |
| `expand` | chaîne[] | – | Identifiants des nœuds de modules ou de groupes à déplier, issus d'un résultat précédent (par exemple `m:shop/backend`). |
| `maxNodes` | entier | `150` | Borné à 1–1000. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Voir ci-dessus. |

**Résultat.** Un [graphe de l'explorateur](#shared-objects) avec `view: "architecture"`. Les nœuds de module portent `role`, `roleCertainty`
(`verified`, `documented` ou `inferred`) et `properties.boundary` (`folder` pour les dossiers de premier niveau).

## get_file_dependencies {#get_file_dependencies}

> Dépendances d'un fichier au niveau des fichiers : les fichiers dont il dépend (imports, références, appels, héritage, mappings, liens de documentation),
> les objets de base de données qu'il lit ou écrit, ainsi que les fichiers et projets liés qui dépendent de lui. Chaque arête agrège les relations entre entités
> avec leur nombre et la preuve la plus solide (chemin, lignes, degré de certitude).

| Argument | Type | Valeur par défaut | Règles |
|---|---|---|---|
| `projectId` | chaîne | **obligatoire** | |
| `path` | chaîne | **obligatoire** | `source/path`, un chemin ou une clé de document. |
| `direction` | chaîne | `both` | `both`, `outgoing` (également `downstream`) ou `incoming` (également `upstream`). Sinon : <span class="ci-msg">direction doit valoir both, outgoing ou incoming.</span> |
| `maxNodes` | entier | `150` | Borné à 1–1000. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Voir ci-dessus. |

**Résultat.** Un [graphe de l'explorateur](#shared-objects) avec `view: "files"` et `focusId` (le nœud du fichier, par exemple
`f:shop/backend/Orders.cs`). Les dossiers sources apparaissent sous forme de nœuds de groupe.

## get_cross_project_map {#get_cross_project_map}

> Carte interprojets : les projets accessibles en lecture (chacun dans sa propre base de données), les liens configurés entre ces projets et les relations
> résolues par le moteur de liaison d'un projet vers un autre, agrégées par paire de projets et par type. Avec focusProjectId, les relations interprojets
> de ce projet sont répertoriées entité par entité. Les entités de projets différents ne sont jamais fusionnées ; les résolutions fondées uniquement sur le nom et les correspondances de contrats de points
> de terminaison sont inférées.

| Argument | Type | Valeur par défaut | Règles |
|---|---|---|---|
| `projectIds` | chaîne[] | tous les projets accessibles en lecture | |
| `focusProjectId` | chaîne | – | Répertorie les relations interprojets de ce projet entité par entité. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Voir ci-dessus. |

**Résultat.** Un [graphe de l'explorateur](#shared-objects) avec `view: "cross-project"` ; les nœuds de projet portent `storage`, `status` et `counts`
(`documents`, `entities`, `relations`). Avec un seul projet accessible en lecture, une note indique <span class="ci-msg">Only one project is readable
or selected: there are no cross-project relations to show.</span>

## Erreurs {#errors}

Les arguments invalides et les connaissances manquantes sont renvoyés sous forme de **résultats d'outil avec `isError: true`**, et non d'erreurs de protocole. Le texte est
`An error occurred invoking '<tool>': <message>`, par exemple
<span class="ci-msg">An error occurred invoking 'search_knowledge': Mode must be hybrid, keyword or semantic.</span>

| Message | Cause |
|---|---|
| <span class="ci-msg">Aucune entité indexée ne correspond à '…'.</span> | Aucune entité portant cette clé ou ce nom (dans les projets accessibles en lecture, après application des filtres). |
| <span class="ci-msg">'…' matches N entities. Use one of the keys. Candidates: …</span> | Nom ambigu ; voir [Clés d'entité](#entity-keys). |
| <span class="ci-msg">An entity key or name of 1-512 characters is required.</span> | `entity` vide ou trop long. |
| <span class="ci-msg">Project '…' was not found or you do not have access to it.</span> | Projet inconnu, désactivé ou inaccessible en lecture. |
| <span class="ci-msg">The query must contain 1-1000 characters.</span> | `query` vide ou trop longue. |
| <span class="ci-msg">Mode must be hybrid, keyword or semantic.</span> | `mode` invalide. |
| <span class="ci-msg">Pagination is limited to the first 1000 results; refine the query.</span> | `page` trop éloignée. |
| <span class="ci-msg">direction must be downstream, upstream or both.</span> | `direction` invalide (`trace_dependencies`, `get_impact_diagram`). |
| <span class="ci-msg">direction doit valoir both, outgoing ou incoming.</span> | `direction` invalide (`get_file_dependencies`). |
| <span class="ci-msg">minimumCertainty doit valoir verified, documented ou inferred.</span> | `minimumCertainty` invalide. |
| <span class="ci-msg">Specify a documentId, or a projectId together with a path (source/relative/path.md).</span> | `get_document` sans document. |
| <span class="ci-msg">Le document est introuvable ou vous n'y avez pas accès.</span> | Document inconnu ou inaccessible en lecture. |
| <span class="ci-msg">Authentication is required.</span> | Le compte de l'appelant est devenu inutilisable (par exemple verrouillé) alors que l'identifiant d'authentification était toujours accepté. |
| <span class="ci-msg">The request could not be completed. The error has been logged.</span> | Erreur serveur inattendue ; les détails figurent uniquement dans le journal du serveur. |

**Journalisation et comptabilisation des erreurs.** Ces erreurs sont dues à la requête (projet, document ou entité inconnu, absence d'accès,
arguments invalides ou manquants). Le serveur les journalise sur une seule ligne au niveau **Information**, sans trace de pile, afin qu'un client qui demande un
document inexistant ne remplisse pas la page [Journaux](../administration/logs), l'export des journaux, les alertes ou les compteurs d'erreurs avec des
erreurs. L'[Analyse MCP](../user-guide/mcp-analytics) les comptabilise comme des appels en échec avec le statut utilisé par HTTP API pour la même erreur
(400, 401, 403, 404 ou 409). Seules les erreurs serveur inattendues sont journalisées au niveau **Erreur** avec la trace de pile ; elles sont comptabilisées avec le statut 500, et le
client reçoit le message générique <span class="ci-msg">The request could not be completed. The error has been logged.</span>

Un appel annulé (le client envoie `notifications/cancelled` ou ferme la connexion) arrête le travail sur le serveur et est enregistré comme
annulé dans les analyses.

## Changements par rapport au prototype {#changes-from-the-prototype}

Les agents ou les prompts écrits pour le serveur stdio du prototype, écrit à la main (avant la version 1), utilisent d'autres noms :

| Prototype | Version actuelle |
|---|---|
| `trace_relations` (`entityId` ; relations candidates directes et documentées) | `get_entity_relationships` (relations directes avec degré de certitude et preuves) ou `trace_dependencies` (plusieurs niveaux) |
| `get_index_statistics` | `get_project_information` (statistiques) et `get_indexing_status` (exécutions, embeddings en attente, problèmes) |
| `allProjects=true` sur `search_knowledge` | Omettez `projectIds` : la recherche porte sur chaque projet accessible en lecture |
| `projectId` sur `search_knowledge` / `find_entities`, projets liés ajoutés automatiquement | `projectIds` (tableau) ; projets liés uniquement avec `includeLinkedProjects=true` |
| `includeCandidates` sur `analyze_impact` / `get_impact_diagram` | `includeInferred` |
| `entityId` (`<project>:table:<name>`) | `entity` : une clé (`table:sales.orders`) ou un nom ; limitez les projets avec `projectIds` |
| `limit` | `pageSize` + `page` (recherche, `find_entities`), `maxNodes` (outils de graphe), `limit` (`get_entity_relationships`) |
| `get_document` avec `id` / `full` | `documentId` ou `projectId` + `path`, avec `startLine` / `endLine` / `maxLines` |
| Erreurs sous la forme `{ "error": … }` avec `isError: false` | Erreurs sous forme de résultats d'outil avec `isError: true` |

## Pages connexes {#related-pages}

- [MCP](./index.md) et [Connecter un agent de codage](./connect-a-client.md).
- [MCP distant sur HTTP](./remote-mcp.md) : authentification, limites et erreurs HTTP.
- [Concepts](../getting-started/concepts.md) : projets, sources, entités et relations.
- [HTTP API](../http-api/index.md) : les mêmes connaissances via REST.

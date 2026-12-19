---
title: Référence des outils
description: Tous les outils MCP de ContextIndex avec leurs arguments (type, valeur par défaut, limites), leurs champs de résultat et leurs messages d'erreur, ainsi que les clés d'entité, les niveaux de certitude et les filtres de preuves communs aux outils de graphe.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

ContextIndex enregistre les **outils intégrés** répertoriés ci-dessous ; tous sont en lecture seule. Ils sont identiques sur le serveur stdio local
et sur le point de terminaison distant `/mcp`, et la page [Intégrations et MCP](./connect-a-client.md#the-integrations-mcp-page) les répertorie sous
<span class="ci-ui" data-key="McpTools">Outils MCP</span>. Les outils des plugins n'apparaissent à côté d'eux que tant qu'un administrateur a activé un
fournisseur sous licence ; voir [Outils des plugins](#plugin-tools).
Cette page décrit chaque argument et chaque champ de résultat tels qu'ils sont implémentés par le serveur. Les descriptions des outils entre guillemets sont celles
que les agents reçoivent dans `tools/list`.

Lorsqu’un analyseur désigne un projet lié, `get_entity_relationships` inclut `otherProjectId` dans la relation résolue et les arêtes du graphe incluent `targetProjectId`. Ces champs identifient le projet lorsqu’une même clé existe dans plusieurs projets. L’explorateur du graphe et `get_cross_project_map` affichent la cible résolue si vous avez accès en lecture aux deux projets.

## Vue d'ensemble {#at-a-glance}

| Outil | Réponses | Question type |
|---|---|---|
| [`search_documentation`](#search_documentation) | Des sections de la documentation de ContextIndex, avec des liens vers les pages | « Comment ajouter un projet dans le tableau de bord ? » |
| [`search_knowledge`](#search_knowledge) | Passages de documentation et de code, avec citations | « Où le statut de la commande est-il modifié ? » |
| [`get_document`](#get_document) | Le texte d'un document, par plages de lignes | « Affichez les lignes 40–80 de schema.sql. » |
| [`get_json_value`](#get_json_value) | Une valeur d'un document JSON par JSON Pointer, sans lire le fichier | « Quel est le résultat du cas 12 dans evidence.json ? » |
| [`get_document_hierarchy`](#get_document_hierarchy) | L'arborescence numérotée de la documentation (1, 1.1, 1.1.2 …) | « Que contient le chapitre 1.2 ? » |
| [`get_table_details`](#get_table_details) | Colonnes, clés, index, déclencheurs et utilisations d'une table ou d'une vue | « Quelle est la structure de la table Orders et quels éléments y écrivent ? » |
| [`find_entities`](#find_entities) | Entités par nom : tables, classes, méthodes, points de terminaison, fonctionnalités … | « Existe-t-il une classe appelée PaymentService ? » |
| [`get_entity_relationships`](#get_entity_relationships) | Les définitions et les relations directes d'une entité | « Qu'appelle OrderService et quels éléments l'appellent ? » |
| [`trace_dependencies`](#trace_dependencies) | Un graphe de dépendances sur plusieurs niveaux | « De quoi dépend le passage en caisse, sur trois niveaux ? » |
| [`analyze_impact`](#analyze_impact) | Les éléments qu'une modification peut affecter, regroupés par nature | « Qu'est-ce qui cesse de fonctionner si je modifie la table Orders ? » |
| [`get_impact_diagram`](#get_impact_diagram) | Un diagramme de flux Mermaid des relations | « Représentez les éléments qui utilisent Orders. » |
| [`get_project_structure`](#get_project_structure) | Sous-projets, solutions, dépendances, points d'entrée, tests, arborescence des dossiers | « Quels projets figurent dans la solution ? » |
| [`get_project_information`](#get_project_information) | Projets, dossiers sources, état Git, liens, statistiques | « Quels projets sont indexés ? » |
| [`get_indexing_status`](#get_indexing_status) | Si l'index est à jour, l'exécution en cours par étape et par processus avec l'estimation du temps restant, les exécutions en pause et récentes, l'état de l'index vectoriel, les problèmes | « L'index est-il à jour ? » |
| [`get_architecture_map`](#get_architecture_map) | Modules, services, contrôleurs, accès aux données et leurs communications | « Affichez l'architecture du backend. » |
| [`get_file_dependencies`](#get_file_dependencies) | Les éléments dont dépend un fichier et ceux qui en dépendent | « Quels éléments utilisent Orders.cs ? » |
| [`get_cross_project_map`](#get_cross_project_map) | Relations entre projets | « Comment l'application mobile et l'API sont-elles reliées ? » |
| [`get_token_usage_summary`](#get_token_usage_summary) | Les jetons renvoyés par l'index et les jetons qu'un client aurait lus sans lui, par jour et par canal | « Combien de jetons l'index a-t-il économisés ce mois-ci ? » |
| [`get_build_state`](#get_build_state) | Si cet hôte est un build officiel, un build de développement ou un build modifié | « S'agit-il d'un build officiel ? » |
| [`list_ui_contributions`](#list_ui_contributions) | Les pages, sections, cartes et paramètres que les plugins ajoutent à l'interface | « Quelles pages le plugin d'analyses ajoute-t-il ? » |
| [`list_plugin_data`](#list_plugin_data) | Ce que les plugins ont stocké dans leur magasin de données, par plugin ou entrée par entrée | « Quelle quantité de données chaque plugin a-t-il stockée ? » |
| [`export_plugin_data`](#export_plugin_data) | Les entrées stockées d'un plugin avec leurs valeurs | « Exportez ce que le plugin de revue a stocké pour ce projet. » |

## Prompt et ressources {#prompt-and-resources}

En plus des outils, le serveur propose un **prompt** et des **ressources** pour les passages qu'il cite. Les deux sont toujours actifs, sur le serveur
stdio et sur `/mcp` ; aucun paramètre ne les contrôle. Voir [Sources cliquables dans les assistants de programmation](./clickable-citations.md) pour la
façon dont les clients les affichent.

- **Prompt `cite_sources`** (« Answer with numbered, clickable sources. », sans arguments). `prompts/list` le répertorie et `prompts/get`
  renvoie un message qui demande à l'agent de citer des sources numérotées dans l'ordre des preuves avec les liens Markdown `file:line` cliquables
  fournis, en privilégiant le fichier local lorsqu'il est disponible, puis le tableau de bord indexé. La même phrase fait partie des
  [instructions du serveur](./index.md#what-the-server-tells-the-agent).
- **Modèle de ressource** `contextindex://project/{projectId}/file/{+path}` (nom `Indexed file`, `text/plain`), répertorié par
  `resources/templates/list`. `resources/read` accepte une telle URI avec un fragment de ligne facultatif (`#L12` ou `#L12-L40`) et renvoie le
  texte indexé de ces lignes (environ 4 Mo au maximum ; sinon <span class="ci-msg">This indexed passage is too large. Request a smaller line
  range.</span>). Les passages inconnus, inaccessibles en lecture ou modifiés renvoient l'erreur de protocole <span class="ci-msg">Indexed file not found.</span> Les
  autorisations de projet de l'appelant s'appliquent comme pour les outils. Il n'existe pas de liste fixe de ressources : les URI proviennent des citations.
- **Citations dans les résultats des outils.** Voir [Format des résultats](#result-format).

## Format des résultats {#result-format}

- Chaque appel renvoie **un bloc de contenu textuel** contenant un document JSON (noms en camelCase, valeurs d'énumération en minuscules). Les champs dont la valeur
  est `null` sont omis. `get_impact_diagram` fait exception : son texte est le code source Mermaid lui-même.
- Les outils qui renvoient des preuves (`search_knowledge`, `get_document`, `get_json_value`, `get_document_hierarchy`, `get_table_details`,
  `find_entities`, `get_entity_relationships`, `trace_dependencies`, `analyze_impact`, `get_impact_diagram`, `get_project_structure`,
  `get_architecture_map`, `get_file_dependencies`, `get_cross_project_map`) ajoutent un tableau numéroté `citations` au document JSON et
  renvoient le même document comme `structuredContent` (pour `get_impact_diagram` : `mermaid` plus `citations`). Chaque citation comporte `id`,
  `projectId`, `source`, `path`, `startLine`, `endLine`, `citation`, l'URI `resourceUri` du passage et, lorsqu'ils sont disponibles, `dashboardUrl`,
  `localUri` (une copie de travail correspondante parmi les racines de l'espace de travail du client), `freshness`, `excerpt` et un lien Markdown
  prêt à l'emploi (`markdown`). Les 20 premières citations suivent aussi le texte sous forme de blocs `resource_link`. Les liens affichés dépendent du
  choix de l'utilisateur dans son profil (fichier local, tableau de bord ou les deux) ; voir [Sources cliquables](./clickable-citations.md). Les autres
  outils renvoient uniquement le texte JSON. Il n'y a pas de `outputSchema`.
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
| `approvedOnly` | booléen | `false` | Uniquement les faits dont les preuves proviennent de dossiers sources approuvés (centraux) ; les copies de travail locales sont exclues. |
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

## search_documentation {#search_documentation}

> Search ContextIndex's own documentation (the version of this server): how ContextIndex and its dashboard work, their
> pages, settings and features, installation, MCP, API and CLI. Use it first for every question about ContextIndex
> itself and give the page url with the answer; when no result covers the question, say that the documentation does not
> cover it instead of guessing. It never searches the user's projects (use search_knowledge for those).

| Argument | Type | Valeur par défaut | Règles |
|---|---|---|---|
| `query` | chaîne | **obligatoire** | Les mots à chercher. Le nom du produit et les mots interrogatifs sont ignorés. |
| `language` | chaîne | `en` | `en`, `de`, `fr`, `es`, `it`, `pt`, `tr`, `el` ou `ar`. Un code inconnu signifie l'anglais ; une langue sans résultat reçoit les pages anglaises. |
| `limit` | entier | `5` | Limité à 1–10. |

**Résultat.** `query`, `results[]` (`title`, `url`, `text`) et, quand rien ne correspond, `note`. Les pages sont la documentation de la version du serveur, incluse dans celui-ci : aucun projet n'est lu, et ni modèle ni réseau ne sont nécessaires. `url` pointe vers le site de documentation (`ContextIndex:Documentation:BaseUrl`) et est vide quand les liens vers la documentation sont désactivés.

## search_knowledge {#search_knowledge}

> Search indexed documentation and source code (hybrid keyword + semantic by default) in one, several or all accessible projects, even
> when they use different databases. Every result names its originating project (projectId, projectName), source, path, exact line
> numbers and a citation; failedProjects lists projects whose database could not be searched (partial result); reranking (present when a
> search reranker is configured) tells whether it re-ordered the leading results (status applied, fallback or skipped; reranked results
> carry reranked and rerankScore). Use get_document for full text. Queries may be in any language supported by the embedding model (e.g.
> English, German, French, Italian).

| Argument | Type | Valeur par défaut | Règles |
|---|---|---|---|
| `query` | chaîne | **obligatoire** | De 1 à 1000 caractères (après suppression des espaces en début et en fin). |
| `projectIds` | chaîne[] | tous les projets accessibles en lecture | Les identifiants inconnus, désactivés ou inaccessibles en lecture font échouer l'appel. |
| `mode` | chaîne | `hybrid` | `hybrid`, `keyword` ou `semantic`. |
| `page` | entier | `1` | Numérotation à partir de 1. |
| `pageSize` | entier | `10` | Valeur ramenée dans l'intervalle 1–50 (le maximum configuré). |
| `documentKinds` | chaîne[] | – | Types de documents tels que `markdown`, `text`, `html`, `csharp`, `sql`, `typescript`, `yaml`, ou un groupe : `documentation` (également `docs` : Markdown, texte, HTML, SVG, Mermaid), `code` (tous les langages de programmation sauf SQL), `schema` (`sql`), `configuration` (également `config`). Sans distinction de casse. Le type dépend du fichier, pas du dossier : un fichier Markdown placé dans un dossier indexé comme code est `markdown` et appartient à `documentation`. |
| `branch` | chaîne | – | Uniquement les documents indexés depuis cette branche Git. |
| `pathPrefix` | chaîne | – | Uniquement les chemins commençant par ce préfixe (`docs/` ou `source/docs/` ; les barres obliques inverses sont acceptées). |
| `includeLinkedProjects` | booléen | `false` | Recherchez aussi dans les projets liés depuis les projets sélectionnés. |
| `approvedOnly` | booléen | `false` | Uniquement les sources approuvées (centrales). |
| `committedOnly` | booléen | `false` | Excluez les documents comportant des modifications locales non commitées. |
| `collapseDuplicates` | booléen | `false` | Fusionnez en un seul résultat les passages identiques trouvés dans plusieurs projets ; les autres emplacements sont répertoriés dans `alsoFoundIn`. |

**Résultat.** `query`, `modeRequested`, `modeUsed`, `page`, `pageSize`, `totalResults`, `hasMore`, `projectsSearched`, `results[]`,
`relatedEntities[]`, `warnings[]`, `elapsedMs`, `projects[]` (`id`, `name`, `storage`, `status` : `searched` ou `failed`, `error`),
`failedProjects[]` (`projectId`, `reason`), `partial` et, uniquement lorsqu'un réordonnanceur de recherche est sélectionné pour les projets, `reranking`
(`status` : `applied`, `fallback` ou `skipped` ; `reranker`, `name`, `candidates`, `durationMs`, `reason` ; voir
[Réordonnancement](../user-guide/search#reranking)).

Chaque résultat : `documentId`, `chunkId`, `projectId`, `projectName`, `storage` (`sqlite`, `postgresql`, `shared-sqlite` ou
`shared-postgresql`), `source`, `path`, `title`, `kind`, `headingPath`, `startLine`, `endLine`, `excerpt` (8 lignes au maximum),
`excerptStartLine`, `excerptEndLine`, `score`, `matchedBy` (`keyword`, `semantic` ou `hybrid` pour les deux), `branch`, `commit`,
`uncommitted`, `scope`, `otherMatchesInDocument`, `citation`, `alsoFoundIn[]` (`projectId`, `source`, `path`, `startLine`,
`documentId`), et, après qu'un réordonnanceur l'a réordonné, `reranked` (`true`) et `rerankScore` (le score du réordonnanceur ; `score` reste la pertinence
fusionnée). `relatedEntities[]` : `key`, `kind`, `name`, `projectId`, `documentId`, `location` (`path:line`), `relations`.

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

> Read an indexed document (by documentId, or projectId + path) with line-range paging. Content is returned exactly as indexed with its
> 1-based start line. For an attachment (PDF, Word, PowerPoint, Excel file or image) content is its extracted text (parts start with lines
> such as 'Page 3', 'Slide 4 › Title', 'Sheet Revenue'); attachment describes the file (format, size, pages or slides, image dimensions) and
> downloadLink is a short-lived link to the original file (no raw bytes are returned; the link is audited and expires after a few minutes).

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
`level`, `startLine`, `endLine`). Pour les pièces jointes, également `attachment` (`documentId`, `format`, `type`, `mediaType`, `sizeBytes`, `title`,
`parts`, `partKind`, `width`, `height`, `previewable`, `downloadUrl`, `previewUrl`) et `downloadLink` (`url`, `absoluteUrl`, `expiresAt`,
`fileName`, `mediaType`, `sizeBytes`) : voir [Pièces jointes](../user-guide/attachments.md#download-links). Chaque lien émis est audité
(`attachment.download-link-issued`). Les résultats de recherche (`search_knowledge`) contiennent `attachment` pour les passages de pièces jointes et `attachments[]`
pour les images et fichiers qu'un passage Markdown ou HTML affiche ou vers lesquels il renvoie.

Erreurs : <span class="ci-msg">Specify a documentId, or a projectId together with a path (source/relative/path.md).</span> ·
<span class="ci-msg" data-key="DocumentNotFound">Le document est introuvable ou vous n'y avez pas accès.</span>

## get_json_value {#get_json_value}

> Read one value of an indexed JSON document by JSON Pointer (RFC 6901, e.g. /cases/12/result) without reading the whole file: its JSON
> text as indexed (truncated at maxCharacters), type, line range, size, value hash and the pointers of its first members or elements to
> drill down. Search results of JSON files carry the pointer of each chunk as their heading path; JSON value entities (kind json_value)
> carry it as their qualified name.

| Argument | Type | Valeur par défaut | Règles |
|---|---|---|---|
| `pointer` | chaîne | `""` | `/cases/12/result` ; dans une clé, `~1` représente une barre oblique et `~0` un tilde ; vide : le document entier. |
| `documentId` | entier | – | Issu d'un résultat de recherche. Fournissez soit cet argument, soit `projectId` avec `path`. |
| `projectId` | chaîne | – | Avec `path`. |
| `path` | chaîne | – | Relatif au dossier source, éventuellement préfixé par le nom de la source (`docs/evidence.json`). |
| `maxCharacters` | entier | `20000` | Valeur ramenée dans l'intervalle 100–200000. |
| `maxChildren` | entier | `50` | Valeur ramenée dans l'intervalle 0–500. |

**Résultat.** `document` (comme pour `get_document`) et `value` : `pointer`, `found`, `kind` (`object`, `array`, `string`, `number`,
`boolean`, `null`), `startLine`, `endLine`, `json`, `truncated`, `sizeBytes`, `childCount`, `children[]` (pointeurs), `childrenTruncated`,
`hash` (16 chiffres hexadécimaux ; le même que le `valueHash` de l'entité) et, lorsque rien n'a été trouvé, `error` (le pointeur n'existe pas, ou le JSON
n'est pas valide avant lui). La valeur est lue dans l'index sous forme de flux : un fichier JSON de 45 Mo n'est jamais chargé d'un seul coup. Lecture seule.

Erreurs : <span class="ci-msg">A JSON Pointer is empty or starts with '/', e.g. /cases/12/result.</span> ·
<span class="ci-msg" data-key="DocumentNotFound">Le document est introuvable ou vous n'y avez pas accès.</span>

## get_document_hierarchy {#get_document_hierarchy}

> Documentation hierarchy derived from numbered headings (e.g. 1.2.3) and document structure, with missing/ambiguous parent detection.
> Not a code dependency graph.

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

> Consolidated database table/view details: columns, primary/foreign keys, indexes, triggers, code and SQL that read or write it, and
> documentation — each with source provenance (scope, branch, commit, uncommitted) and certainty.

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

> Find technical entities (tables, columns, triggers, procedures, classes, methods, endpoints, features, services, ...) by name.
> Locations carry scope (local/approved), branch, commit and uncommitted; entities defined only in uncommitted files are labelled
> uncommittedOnly.

| Argument | Type | Valeur par défaut | Règles |
|---|---|---|---|
| `name` | chaîne | **obligatoire** | Un nom ou une partie de nom (sans distinction de casse). Un nom simple (`Dictionary`, `TryInsert`) correspond aux noms d'entité ; un nom qualifié avec `.`, `:` ou `/` (`Collections.Generic.Dictionary`, `sales.orders`, `table:sales.orders`) correspond aussi aux clés d'entité, par exemple aux membres d'un type correspondant. |
| `kinds` | chaîne[] | toutes | Par exemple `table`, `view`, `trigger`, `procedure`, `class`, `interface`, `method`, `endpoint`, `feature`, `service`. |
| `projectIds` | chaîne[] | tous les projets accessibles en lecture | |
| `exact` | booléen | `false` | Correspondance exacte du nom, sans distinction de casse. |
| `page` | entier | `1` | |
| `pageSize` | entier | `25` | Valeur ramenée dans l'intervalle 1–100. |
| `branch`, `approvedOnly`, `committedOnly` | | | Voir [Filtres de preuves](#common-filters). |

**Résultat.** `page`, `pageSize`, `hasMore` et `entities[]` (résumés d'entité). L'absence de correspondance produit une liste vide, pas une erreur. L'ordre :

1. La façon dont le nom correspond : d'abord le même nom, puis les noms qui commencent par lui, puis ceux qui le contiennent (puis, pour
   les noms qualifiés, les correspondances portant uniquement sur la clé).
2. Les définitions d'éléments nommés (applications, services, modules, points de terminaison, types, tables, vues, procédures) avant les
   membres (méthodes, constructeurs, propriétés, champs, colonnes), les documents et les sections en dernier.
3. L'orthographe exacte (`Span` avant un champ `span`).
4. L'emplacement de la définition, d'après le chemin : l'implémentation avant le code généré (`*.g.cs`, `*.Designer.cs`, `*.pb.go`,
   `generated/`), les sources d'assemblys de référence (un dossier `ref/`), les exemples (`samples/`, `examples/`, `benchmarks/`) et les
   tests.
5. La visibilité (public avant internal et private), la certitude, le nom le plus court, puis la nature et le nom.

Une entité définie dans plusieurs fichiers (un type déclaré dans une source d'assembly de référence et implémenté dans `src/`, une classe
partielle) constitue une seule entrée ; son `primaryLocation` est la définition la plus forte et, à certitude égale, l'implémentation.

## get_entity_relationships {#get_entity_relationships}

> An entity's definitions and its direct incoming/outgoing relationships with certainty (verified, documented, inferred, unknown) and
> evidence locations (scope, branch, commit, uncommitted). Verified and documented only unless includeInferred or
> minimumCertainty=inferred is set.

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

> Multi-level dependency traversal from an entity: downstream (what it depends on), upstream (what depends on it) or both. Bounded,
> deterministic, with cycle detection and completeness notes. Edges backed only by uncommitted local changes are labelled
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

> Which applications, services, classes, endpoints, tables, triggers, procedures, features and documents may be affected by changing an
> entity. Grouped by kind with dependency paths, weakest-link certainty, evidence and an explicit completeness assessment. Inferred
> relationships only on request; items reached only through uncommitted local changes are labelled pathUncommitted.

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

> Mermaid flowchart of an entity's relationship graph (solid = verified/documented, dotted = inferred/unresolved).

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

> The structure of a project: its sub-projects (the projects of a .NET solution, npm/pnpm/yarn workspace packages, Dart/Flutter
> packages, Go modules, Cargo crates, Maven/Gradle modules, Python packages) with type (web, worker, console, desktop, app, library,
> test), target framework, path and file counts; project-to-project dependencies (dependsOn/usedBy); entry points; test projects;
> solutions and workspaces with their members and solution folders; a compact folder tree with indexed files per kind; and the source
> folders configured in ContextIndex. […] Facts come from the indexed build manifests (.sln/.slnx, .csproj, package.json,
> pubspec.yaml, go.mod/go.work, Cargo.toml, pom.xml, settings.gradle, pyproject.toml) and are verified. Bounded and token-efficient;
> add includePackages for the external packages with versions.

| Argument | Type | Valeur par défaut | Règles |
|---|---|---|---|
| `projectId` | chaîne | chaque projet accessible en lecture (10 au maximum) | Identifiant ou nom. |
| `depth` | entier | `2` | Profondeur de l'arborescence des dossiers, 0–4 ; `0` l'omet. |
| `includePackages` | booléen | `false` | Répertorie les paquets externes de chaque sous-projet avec leurs versions (sinon, uniquement leur nombre). |
| `maxNodes` | entier | `200` | Nombre de sous-projets et de nœuds de dossier par projet, 1–1000. |

**Résultat.** `projects[]` et `notes[]` (par exemple <span class="ci-msg">Only the first 10 of 12 readable projects are described; pass
projectId for another one.</span>). Pour chaque projet : `projectId`, `projectName`, `subProjectCount`, `solutions[]` (`key`, `name`, `kind` :
`solution` ou `workspace`, `ecosystem`, `manifest`, `members` – membres de la solution sous la forme `folder/name`), `subProjects[]`, `dependencies[]`
(`from`, `to`, `external`), `entryPoints[]` (`name`, `type`, `certainty` : vérifié à partir du manifeste ou déduit à partir d'une fonction `main` ou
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

> Without projectId: list accessible projects with statistics. With projectId: source folders, Git branch/commit, links to other
> projects, document/entity/relationship statistics, embedding model and a short subProjects summary (names and types of the
> sub-projects found in build manifests). The configured source folders are not the project's sub-projects: for sub-projects,
> solutions, modules, dependencies between them and the folder structure call get_project_structure.

| Argument | Type | Valeur par défaut | Règles |
|---|---|---|---|
| `projectId` | chaîne | – | Sans cet argument : une liste de tous les projets accessibles en lecture. |

**Résultat.** Une liste de projets, ou un seul projet, avec : `id`, `name`, `enabled`, `indexingMode`, `folders[]` (`id`, `name`, `kind`,
`enabled`, `path` – gestionnaires uniquement, `gitMode`, `gitRef`, `scope`, `lastIndexedAt`, `lastIndexedBranch`, `lastIndexedCommit`),
`linkedProjects[]`, `documents`, `chunks`, `entities`, `relations`, `unresolvedRelations`, `embeddedChunks`, `documentsByKind`,
`entitiesByKind`, `relationsByCertainty`, `lastIndexedAt`, `lastRunStatus` et `storage`. Avec `projectId`, également `embeddingModel` et
`subProjects` (`count`, `items[]` avec `name`, `type`, `ecosystem` et un `hint` invitant à appeler `get_project_structure`).

## get_indexing_status {#get_indexing_status}

> Indexing state (read-only): whether each project's index is up to date; the running run with an overall progress and ETA, its concurrent
> stages (scan, parse, write, corpus, link, embed, vector-index) each with counts, throughput, ETA and per-worker progress; paused runs;
> last (successful) runs; pending embeddings; unresolved relationships; recent problems; with projectId also the vector index state
> (PostgreSQL: deferred/building/ready, searches are exact until ready).

| Argument | Type | Valeur par défaut | Règles |
|---|---|---|---|
| `projectId` | chaîne | tous les projets accessibles en lecture | |

**Résultat.** `projects[]` avec `projectId`, `running`, `upToDate` (rien en cours, en file d'attente ou en pause, la dernière exécution est terminée et
chaque fragment a un vecteur), `progress` (l'exécution en cours : `phase`, `overallPercent`, `etaSeconds`, `filesProcessed`/`filesTotal`,
`embeddingsDone`/`embeddingsTotal` et `stages[]` avec `stage`, `state`, `done`, `total`, `perSecond`, `etaSeconds`, `queueDepth`,
`unit` et `workers[]` (`id`, `label`, `state`, `done`, `perSecond`, `current`, `device`)), `pausedRun`, `vectorIndexes[]` (uniquement avec
un `projectId` : `modelKey`, `dimensions`, `state`, `vectors`), `lastRun`, `lastSuccessfulRun`, `queuedRuns`, `documents`, `chunks`,
`embeddedChunks`, `unresolvedRelations` et `recentProblems[]` (`id`, `runId`, `stage`, `component`, `severity`, `message`, `attempts`,
`createdAt`), ainsi que `recentRuns[]` (les 10 dernières exécutions). Une exécution : `id`, `projectId`, `status`, `trigger`, `fullRebuild`, `queuedAt`, `startedAt`,
`finishedAt`, `durationSeconds`, `filesDiscovered`, `filesAdded`, `filesChanged`, `filesUnchanged`, `filesDeleted`, `filesRenamed`,
`filesFailed`, `filesSkipped`, `chunksEmbedded`, `embeddingsPending`, `entitiesExtracted`, `relationsExtracted`, `summary`, `requestedBy`,
`phase`, `filesProcessed`, `embeddingsTotal`, `progressUpdatedAt` (la progression que l'exécution a enregistrée pendant son travail) et `timings` (durées des étapes en millisecondes, octets lus, temps et pourcentage CPU, pic de mémoire résidente, fichiers et embeddings par seconde).

## get_architecture_map {#get_architecture_map}

> Architecture map of one or more projects as a graph: applications, modules (top-level folders and the sub-projects from build
> manifests), services, workers, API controllers with their endpoints, entry points, data access, database objects and features, with
> the communication between them (aggregated relations with counts and evidence). Roles are labelled verified (resolved framework base
> type), documented or inferred (naming convention); crossBoundary marks communication between modules or projects. Bounded; large
> modules are collapsed (pass their ids in expand). For a compact list of sub-projects, their dependencies, entry points and tests use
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

> File-level dependencies of one file: the files it depends on (imports, references, calls, inheritance, mappings, documentation links),
> the database objects it reads or writes, and the files and linked projects that depend on it. Every edge aggregates entity relations
> with a count and its strongest evidence (path, lines, certainty).

| Argument | Type | Valeur par défaut | Règles |
|---|---|---|---|
| `projectId` | chaîne | **obligatoire** | |
| `path` | chaîne | **obligatoire** | `source/path`, un chemin ou une clé de document. |
| `direction` | chaîne | `both` | `both`, `outgoing` (également `downstream`) ou `incoming` (également `upstream`). Sinon : <span class="ci-msg" data-key="Svc_ExplorerDirectionInvalid">direction doit valoir both, outgoing ou incoming.</span> |
| `maxNodes` | entier | `150` | Borné à 1–1000. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Voir ci-dessus. |

**Résultat.** Un [graphe de l'explorateur](#shared-objects) avec `view: "files"` et `focusId` (le nœud du fichier, par exemple
`f:shop/backend/Orders.cs`). Les dossiers sources apparaissent sous forme de nœuds de groupe.

## get_cross_project_map {#get_cross_project_map}

> Cross-project map: the readable projects (each in its own database), the project links configured between them and the relations the
> linker resolved from one project into another, aggregated per project pair and kind. With focusProjectId the cross-project relations
> of that project are listed entity by entity. Entities of different projects are never merged; name-only resolutions and endpoint
> contract matches are inferred.

| Argument | Type | Valeur par défaut | Règles |
|---|---|---|---|
| `projectIds` | chaîne[] | tous les projets accessibles en lecture | |
| `focusProjectId` | chaîne | – | Répertorie les relations inter-projets de ce projet entité par entité. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Voir ci-dessus. |

**Résultat.** Un [graphe de l'explorateur](#shared-objects) avec `view: "cross-project"` ; les nœuds de projet portent `storage`, `status` et `counts`
(`documents`, `entities`, `relations`). Avec un seul projet accessible en lecture, une note indique <span class="ci-msg">Only one project is readable
or selected: there are no cross-project relations to show.</span>

## get_token_usage_summary {#get_token_usage_summary}

> Token usage summary (read-only): for a period, how many searches, tool calls, chat answers and API reads returned context, the tokens
> they returned, the tokens a client would have read without the index (the whole files of the hits, a conservative estimate) and the
> tokens saved, per day and per channel. Your own usage; administrators see the whole installation and may filter by project. Counts
> only: no query, passage or file name is stored.

| Argument | Type | Valeur par défaut | Règles |
|---|---|---|---|
| `range` | chaîne | `30d` | `7d`, `30d`, `90d`, `365d` ou `all` (depuis le plus ancien jour avec des données) |
| `projectId` | chaîne | tous les projets | administrateurs uniquement |

**Résultat.** `range`, `from`, `to` (jours UTC), `enabled` (si la collecte est activée), `rawRetentionDays`, `oldestDay`, `ownOnly`,
`totals` (`calls`, `returnedTokens`, `naiveTokens`, `naiveCalls`, `naiveReturnedTokens`, `savedTokens`, `savedPercent`, `results`,
`durationMs`, `estimatedCalls`), `byDay[]` (`day`, `calls`, `returnedTokens`, `naiveTokens`, `savedTokens`), `byChannel[]` (`channel`,
`totals`), `estimationMethod` et `estimationVersion` ; pour les administrateurs aussi `overhead` (le coût mesuré de la collecte).
`returnedTokens` correspond aux caractères / 4 (une estimation), sauf pour les réponses du chat, comptées par le modèle de chat. Voir
[Analyse des jetons](../user-guide/token-analytics) pour le calcul des chiffres et ce qui est stocké. Les appels de cet outil ne sont pas
eux-mêmes enregistrés.

## get_build_state {#get_build_state}

> Read this ContextIndex host's build state (official, development or modified).

Aucun argument. **Résultat.** Le texte `official`, `development` ou `modified` (pas du JSON). Le même état est affiché par
`GET /api/v1/admin/diagnostics` et `contextindex diagnostics` ; des plugins peuvent exiger un build officiel, voir
[Plugins](../administration/plugins.mdx).

## list_ui_contributions {#list_ui_contributions}

> The user interface plugins add to ContextIndex (extension point ui-contributions): pages, sections and cards on existing pages, top-bar
> items, settings sections and themes, with their keys, kinds, slots and stable UI ids. Administrators also see the contributions an
> administrator hid and those that are not available now (with the reason). Read-only: hiding and showing happen in the administration,
> the API or the CLI. Empty without a selected, licensed plugin.

Aucun argument. **Résultat.** Une liste avec `key`, `point`, `pluginId`, `pluginName`, `id`, `kind`, `title`, `description`, `slot`, `audience`,
`icon`, `uiId`, `route`, `order`, `hidden`, `available` et `problem`. Voir [Pages, cartes et thèmes des plugins](../administration/plugin-ui.mdx).

## list_plugin_data {#list_plugin_data}

> List what plugins stored in their data store (plugin API 1.6), read-only. Without pluginId: per plugin the number of entries, size,
> projects and whether it may write (writable is false after its licence ended: the data stays readable). With pluginId: the entries
> (project, collection, key, kind, size, SHA-256, version, ETag, tags, times; never the values) in pages (pass next as after).
> Administrators see every entry, other callers the entries of the projects they may read. Read values with export_plugin_data.

| Argument | Type | Valeur par défaut | Règles |
|---|---|---|---|
| `pluginId` | chaîne | – | Sans lui : l'utilisation de chaque plugin. |
| `projectId` | chaîne | – | Uniquement les entrées de ce projet. |
| `collection` | chaîne | – | Uniquement cette collection. |
| `keyPrefix` | chaîne | – | Uniquement les clés qui commencent par ce texte. |
| `tag` | chaîne | – | Uniquement les entrées portant cette étiquette. |
| `limit` | entier | `50` | 500 entrées par page au maximum |
| `after` | chaîne | – | La valeur `next` de la page précédente |

Voir [Données des plugins](../administration/plugin-data.mdx).

## export_plugin_data {#export_plugin_data}

> Export a plugin's stored entries with their values (plugin API 1.6), read-only and audited: JSON values as JSON (json), binary values as
> Base64 (base64), with project, collection, key, version, ETag, tags and times. At most limit entries and about one megabyte of values per
> call (valuesTruncated: some values were left out; ask for fewer entries); pass next as after for the next page. Works after a plugin's
> licence ended. Administrators see every entry, other callers the entries of the projects they may read.

| Argument | Type | Valeur par défaut | Règles |
|---|---|---|---|
| `pluginId` | chaîne | obligatoire | L'identifiant du manifeste du plugin |
| `projectId`, `collection`, `keyPrefix`, `tag` | chaîne | – | Les mêmes filtres que `list_plugin_data` |
| `limit` | entier | `100` | 500 entrées par page au maximum |
| `after` | chaîne | – | La valeur `next` de la page précédente |

**Résultat.** `pluginId`, `entries[]` (`projectId`, `collection`, `key`, `kind`, `contentType`, `tags`, `version`, `eTag`, `size`, `sha256`,
`createdAt`, `updatedAt`, `expiresAt`, `createdBy`, `updatedBy`, et la valeur sous forme `json` ou `base64`), `next` et `valuesTruncated`.

## Outils des plugins {#plugin-tools}

Les plugins du point d'extension `mcp-tools` peuvent ajouter leurs propres outils. Ils n'apparaissent dans `tools/list` que tant qu'un administrateur a
sélectionné le fournisseur sous [Fonctionnalités](../administration/plugins.mdx#extension-points) et que sa licence le permet ; un plugin ne peut pas remplacer
un outil intégré. Les outils de plugin qui se contentent de lire sont disponibles pour tous les appelants. Les outils de plugin qui modifient des données ne sont
répertoriés et ne peuvent être appelés que sur `/mcp`, avec une clé d'API ou un jeton OAuth qui porte la portée `mcp:write`, et agissent dans les projets que
l'utilisateur peut gérer ; le serveur stdio local ne les propose jamais. Chaque appel d'un outil de plugin est audité (`plugin.mcp-tool-called`,
`plugin.mcp-tool-denied`). Voir [Qui peut l'appeler](./remote-mcp.md#authentication).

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
| <span class="ci-msg" data-key="Svc_ExplorerDirectionInvalid">direction doit valoir both, outgoing ou incoming.</span> | `direction` invalide (`get_file_dependencies`). |
| <span class="ci-msg" data-key="Svc_MinimumCertaintyInvalid">minimumCertainty doit valoir verified, documented ou inferred.</span> | `minimumCertainty` invalide. |
| <span class="ci-msg">Specify a documentId, or a projectId together with a path (source/relative/path.md).</span> | `get_document` sans document. |
| <span class="ci-msg" data-key="DocumentNotFound">Le document est introuvable ou vous n'y avez pas accès.</span> | Document inconnu ou inaccessible en lecture. |
| <span class="ci-msg">Authentication is required.</span> | Le compte de l'appelant est devenu inutilisable (par exemple verrouillé) alors que l'identifiant d'authentification était toujours accepté. |
| <span class="ci-msg">The request could not be completed. The error has been logged.</span> | Erreur serveur inattendue ; les détails figurent uniquement dans le journal du serveur. |

**Journalisation et comptabilisation des erreurs.** Ces erreurs sont dues à la requête (projet, document ou entité inconnu, absence d'accès,
arguments invalides ou manquants). Le serveur les journalise sur une seule ligne au niveau **Information**, sans trace de pile, afin qu'un client qui demande un
document inexistant ne remplisse pas la page [Journaux](../administration/logs), l'export des journaux, les alertes ou les compteurs d'erreurs avec des
erreurs. L'[Analyse MCP](../user-guide/mcp-analytics) les comptabilise comme des appels en échec avec le statut utilisé par l'API HTTP pour la même erreur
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

- [MCP](./index.md) et [Connecter un agent de programmation](./connect-a-client.md).
- [MCP distant sur HTTP](./remote-mcp.md) : authentification, limites et erreurs HTTP.
- [Concepts](../getting-started/concepts.md) : projets, sources, entités et relations.
- [API HTTP](../http-api/index.md) : les mêmes connaissances via REST.

---
title: API HTTP
description: "L'API HTTP versionnée sous /api/v1, sa référence interactive à l'adresse /api/docs, le document OpenAPI, les groupes de points de terminaison, les conventions et des exemples courants."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

ContextIndex dispose d'une API HTTP au format JSON sous **`/api/v1`**. L'interface web, les scripts, les tâches CI et les autres outils utilisent la même API : recherche,
documents, graphe de connaissances, analyse d'impact, informations sur les projets et état de l'indexation pour toute personne disposant d'un accès en lecture ; gestion
des projets, chat, supervision, notifications et administration pour les utilisateurs connectés.

Cette section explique comment utiliser l'API. La référence de chaque point de terminaison, paramètre et réponse est disponible à deux endroits : la
[référence de l'API](./http-api/reference) de ce site, générée à partir du document OpenAPI de cette version, et la référence
interactive sur **votre propre instance** à l'adresse `/api/docs`, générée à partir du code de la version exacte que vous exécutez.

| Page | Contenu |
|---|---|
| Cette page | Emplacement de la référence, groupes de points de terminaison, conventions, exemples |
| [Authentification](./authentication.md) | Session du navigateur, clés d'API, jetons d'accès OAuth, en-tête CSRF, rôle requis pour chaque point de terminaison |
| [Erreurs](./errors.md) | Format des détails des problèmes et liste des problèmes, états et codes avec leur cause et leur solution |
| [Gestion des versions et limites](./versioning.md) | Politique de gestion des versions, limites de débit, tailles des pages et limites de taille des requêtes |
| [Référence de l'API](./http-api/reference) | Chaque point de terminaison avec ses conditions d'accès, ses paramètres, ses corps de requête et de réponse, ses codes d'état et un exemple `curl` |

## La référence interactive : /api/docs {#the-interactive-reference-apidocs}

Ouvrez **`http(s)://<your host>/api/docs`** dans le navigateur, par exemple `http://127.0.0.1:5184/api/docs` sur une installation locale. Dans
l'interface web, l'entrée <span class="ci-ui" data-key="NavApiDocs">Documentation de l'API</span> du menu latéral et le bouton du même nom sur la page
<span class="ci-ui" data-key="NavDevelopers">Développeurs</span> l'ouvrent dans un nouvel onglet.

| Propriété | Comportement |
|---|---|
| Qui peut l'ouvrir | Uniquement les sessions de navigateur connectées. Une requête avec une clé d'API ou un jeton OAuth reçoit `403`. |
| Ce qu'elle affiche | Chaque opération de `/api/v1`, regroupée par tag, avec les descriptions, les valeurs par défaut, les valeurs autorisées, les limites, les réponses de problème et des exemples réalistes nommés pour les paramètres et les corps JSON (le sélecteur d'exemples remplit la requête). |
| Essai des requêtes | Les requêtes sont envoyées depuis la page elle-même. Tant que vous êtes connecté, le navigateur joint automatiquement votre cookie de session : le schéma *Cookie* ne nécessite aucune saisie. Pour essayer une requête avec une clé d'API, choisissez **Bearer** dans le panneau d'authentification (il est présélectionné) et collez `cix_…` ; si le champ Bearer reste vide, la requête utilise votre session. Rien de ce que vous saisissez n'est stocké dans le navigateur. |
| Opérations modifiant l'état | Elles indiquent l'en-tête obligatoire `X-Requested-With: ContextIndex`, prérempli (voir [l'en-tête CSRF](./authentication.md#the-csrf-header)). |
| Hors ligne | La page ne charge rien depuis l'extérieur de votre serveur : aucune télémétrie, aucun agent IA, aucune intégration MCP et aucune police web. |

### Langue de la référence {#language-of-the-reference}

La référence utilise la **langue de l'interface** que vous avez choisie dans ContextIndex (le sélecteur de langue l'enregistre dans le cookie de culture) :

- l'interface de la référence elle-même (boutons, panneaux) s'affiche dans cette langue, de droite à gauche pour l'arabe ;
- les descriptions de l'API (introduction, noms des groupes, résumés, descriptions des paramètres et des schémas, titres des exemples) sont traduites :
  la page charge le document à l'adresse `/openapi/v1.json?lang=<code>` (`de`, `fr`, `es`, `it`, `pt`, `tr`, `el`, `ar`).

Les éléments destinés aux machines ne sont jamais traduits : chemins, identifiants d'opération, noms des tags, noms des schémas, valeurs des énumérations, noms des paramètres et exemples
JSON sont identiques dans toutes les langues. Sans `lang` (ou avec `lang=en` ou un code inconnu), le document est en anglais ; les générateurs de code
reçoivent donc toujours le même fichier.

:::note[Les messages d'erreur sont en anglais]

Les messages des réponses d'erreur de l'API et du MCP sont en anglais dans toutes les langues ; ils ne dépendent pas de `Accept-Language`. L'interface web
affiche ces mêmes messages de service traduits.

:::

## Le document OpenAPI {#the-openapi-document}

| | |
|---|---|
| URL | `/openapi/v1.json` (avec éventuellement `?lang=<code>` pour traduire les descriptions) |
| Format | OpenAPI **3.1** |
| Accès | Tout appelant authentifié : session du navigateur, clé d'API ou jeton d'accès OAuth. Les requêtes anonymes reçoivent `401`. |
| Périmètre | Uniquement l'API HTTP sous `/api/v1`. Les points de terminaison des formulaires du navigateur sous `/account` et `/culture`, le point de terminaison MCP `/mcp` et les points de terminaison OAuth sous `/connect` n'en font pas partie. |

Sur la page <span class="ci-ui" data-key="NavDevelopers">Développeurs</span>, le bouton <span class="ci-ui">OpenAPI (JSON)</span> l'ouvre dans le navigateur. Téléchargez
le document pour un générateur de clients :

```bash
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" -o contextindex-openapi.json http://127.0.0.1:5184/openapi/v1.json
```

Le document déclare trois schémas de sécurité, et chaque opération indique les schémas qu'elle accepte :

| Schéma | Type | Accepté par |
|---|---|---|
| `ApiKey` | en-tête `X-Api-Key` | Points de terminaison de connaissances et de l'explorateur de graphes  points de terminaison de gestion et d'administration avec une clé ayant la portée `write` ou `admin` |
| `Bearer` | `Authorization: Bearer cix_…` (les jetons d'accès OAuth utilisent le même en-tête) | Points de terminaison de connaissances et de l'explorateur de graphes  points de terminaison de gestion et d'administration avec une clé ayant la portée `write` ou `admin` |
| `Cookie` | le cookie de session du navigateur `ContextIndex.Auth` | Chaque point de terminaison protégé ; seul schéma des points de terminaison qui exigent une session interactive |

`GET /api/v1/health` n'impose aucune exigence de sécurité. Chaque opération indique également qui peut l'appeler et sa limite de débit dans les extensions
`x-contextindex-access` et `x-contextindex-rate-limit` (voir [Accès dans le document OpenAPI](./http-api/reference#openapi-extensions)).

## Groupes de points de terminaison {#endpoint-groups}

Les groupes correspondent aux tags de la référence. « Lecture » désigne tout appelant authentifié disposant d'un accès en lecture au projet (session du navigateur, clé
d'API ou jeton OAuth) ; « Session » désigne une session de navigateur connectée ou une clé d'API ayant la portée `write`. Détails par rôle : [Authentification](./authentication.md#who-may-call-what).

| Groupe (tag) | Chemins | Accès | Utilité |
|---|---|---|---|
| [Système](./http-api/reference/system) | `GET /api/v1/health` | Anonyme | Sonde de fonctionnement : `{"status": "ok", "product": "ContextIndex", "version": "…"}` |
| [Connaissances](./http-api/reference/knowledge) | `/api/v1/search`, `/documents/{id}`, `/projects`, `/projects/{projectId}`, `/projects/{projectId}/document`, `/projects/{projectId}/documents`, `/projects/{projectId}/hierarchy`, `/entities`, `/entities/details`, `/tables/{name}`, `/graph/trace`, `/graph/impact`, `/graph/mermaid`, `/indexing/status` | Lecture | Recherche, lecture de documents, recherche d'entités, détails des tables, traces des dépendances, analyse d'impact, diagrammes Mermaid, statistiques des projets et état de l'indexation |
| [Explorateur de graphes](./http-api/reference/graph-explorer) | `/api/v1/graph/explorer/files`, `/architecture`, `/knowledge`, `/cross-project`, `/{view}/mermaid` | Lecture | Les graphes de périmètre limité de l'[Explorateur d'architecture et de graphes](../user-guide/graph-explorer.mdx) |
| [Gestion des projets](./http-api/reference/project-management) | `/api/v1/manage/projects…` | Session | Création, modification et suppression de projets, mise en file d'attente des exécutions d'indexation, état Git des dossiers |
| [Indexation](./http-api/reference/indexing) | `/api/v1/manage/runs…` | Session | Exécutions récentes, annulation d'une exécution, diagnostics d'indexation |
| [Bases de données des projets](./http-api/reference/project-databases) | `/api/v1/manage/projects/{projectId}/storage…`, `/api/v1/admin/storage…` | Session | Base de données d'un projet : état, vérification de la connexion, déplacement vers une autre base de données |
| [Clés d'API](./http-api/reference/api-keys) | `/api/v1/account/api-keys` | Session | Création, liste et révocation de vos propres clés d'API |
| [Rapports](./http-api/reference/reports) | `/api/v1/reports/statistics`, `/summary.html`, `/summary.pdf` | Session | Statistiques et rapport de synthèse |
| [Chat](./http-api/reference/chat) | `/api/v1/chat…` | Session | Conversations du chat IA (les réponses sont diffusées en `text/event-stream`), mémoire, votre propre utilisation du chat |
| [Supervision](./http-api/reference/monitoring) | `/api/v1/monitoring…` | Session | Alertes, analyse de l'indexation, qualité des connaissances, journaux des exécutions |
| [Mes notifications](./http-api/reference/my-notifications) | `/api/v1/account/notifications…` | Session | Vos propres préférences de notification, Telegram et webhook personnel |
| [Administration](./http-api/reference/administration) | `/api/v1/admin/settings`, `/users`, `/permissions`, `/audit`, `/source-policy`, `/models`, `/embedding-profiles`, `/project-embeddings`, `/plugins`, `/updates`, `/usage-statistics`, `/oauth-clients` | Session administrateur | Paramètres système, utilisateurs et autorisations, journal d'audit, modèles d'embedding, plugins, mises à jour, statistiques d'utilisation, clients OAuth |
| [Administration du chat](./http-api/reference/chat-administration) | `/api/v1/admin/chat…` | Session administrateur | Modèles de chat, téléchargements, moteur d'exécution, paramètres, analyses |
| [Administration de la supervision](./http-api/reference/monitoring-administration) | `/api/v1/admin/monitoring…` | Session administrateur | Tableau de bord, ressources, analyse des requêtes et du MCP, qualité de la recherche, paquet de diagnostic, rétention |
| [Administration des notifications](./http-api/reference/notification-administration) | `/api/v1/admin/notifications…` | Session administrateur | Canaux, webhooks, envois |
| [Connecteurs de bases de données](./http-api/reference/database-connectors) | `/api/v1/admin/database-connectors…` | Session administrateur | Connexion PostgreSQL pour les bases de données des projets |
| [Base de données de gestion](./http-api/reference/management-database) | `/api/v1/admin/database…` | Session administrateur | Base de données des utilisateurs, des paramètres et des projets |
| [Plugins](./http-api/reference/plugins) | `/api/v1/ui-contributions…` | Lecture, Session | Pages, sections, cartes, éléments de la barre supérieure, paramètres et thèmes des plugins : contenu, boutons et paramètres |

Les points de terminaison OAuth 2.1 (`/.well-known/…`, `/connect/authorize`, `/connect/token`, `/connect/revoke`, `/connect/register`) sont destinés aux clients
MCP ; ils sont décrits dans [MCP distant via HTTP](../mcp/remote-mcp.md).

## Conventions {#conventions}

- **JSON.** Les requêtes et les réponses sont au format JSON avec des noms en `camelCase` ; les énumérations sont des chaînes (`"Queued"`, `"keyword"`) ; les propriétés dont la valeur
  est `null` sont omises des réponses. Envoyez les corps avec `Content-Type: application/json` (sinon `415`).
- **Autres formats :** `/api/v1/graph/mermaid` et `/graph/explorer/{view}/mermaid` répondent en `text/plain`, `/reports/summary.html` en HTML,
  `/reports/summary.pdf` avec un PDF, les points de terminaison `*.csv` en CSV et la réponse du chat en `text/event-stream`.
- **Les erreurs** sont des détails de problème conformes à la RFC 9457 (`application/problem+json`) dans tous les environnements : voir [Erreurs](./errors.md).
- **Aucune mise en cache.** Les réponses de `/api`, `/mcp` et `/connect` contiennent `Cache-Control: no-store`.
- **Autorisation par projet.** L'autorisation est vérifiée pour chaque projet, dont les données sont lues dans sa propre base de données. Un projet que vous ne pouvez pas lire
  se comporte comme un projet inexistant (`404`), et une recherche sur plusieurs projets ne renvoie que les résultats des projets accessibles en lecture.
- **Les opérations longues** (indexation, déplacements de bases de données, téléchargements de modèles) démarrent une tâche en arrière-plan et répondent `202 Accepted` ; suivez la tâche avec
  son point de terminaison d'état.
- **Paramètres répétés.** Les paramètres tels que `project` et `kind` peuvent être répétés (`project=shop&project=erp`), avec au plus 50 valeurs chacun.

### Pagination {#pagination}

Trois modes de pagination sont utilisés. Tous font l'objet d'une validation : les valeurs inférieures au minimum entraînent un `400`, les valeurs supérieures au maximum documenté sont
**ramenées** à ce maximum (sans erreur).

| Mode | Paramètres | Utilisé par | Réponse |
|---|---|---|---|
| Pages | `page` (à partir de 1) et `pageSize` | `/search` (10 par page, au plus la valeur du paramètre système `SearchMaxPageSize`, 50 par défaut), `/entities` (25, au plus 100) | `page`, `pageSize`, `totalResults`, `hasMore` (recherche) ; `items`, `hasMore` (entités) |
| Décalage | `offset` (à partir de 0) et `limit` | `/projects/{projectId}/documents` (100, au plus 500), `/manage/runs/diagnostics` (100), les listes d'exécutions et les journaux de supervision | les éléments, avec `total` lorsque le point de terminaison le fournit |
| Lignes | `startLine`, `endLine`, `maxLines` | `/documents/{id}` et `/projects/{projectId}/document` (400 lignes, au plus 2 000) | `startLine`, `endLine`, `totalLines`, `truncated`, `nextStartLine` |

Toutes les valeurs par défaut et maximales : [Gestion des versions et limites](./versioning.md#page-sizes).

## Exemples {#examples}

Les exemples utilisent une clé d'API dans la variable d'environnement `CONTEXTINDEX_KEY` et une instance locale à l'adresse `http://127.0.0.1:5184`. Créez la
clé sous <span class="ci-ui" data-key="NavApiAccess">Accès API</span> dans l'interface web (voir [Accès API](../user-guide/api-access.mdx)) ; le secret n'est affiché
qu'une seule fois.

### Recherche {#example-search}

```bash
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" \
  "http://127.0.0.1:5184/api/v1/search?q=orders%20cancelled&project=shop-docs&pageSize=5"
```

```powershell
$headers = @{ "X-Api-Key" = $env:CONTEXTINDEX_KEY }
$r = Invoke-RestMethod -Headers $headers "http://127.0.0.1:5184/api/v1/search?q=orders%20cancelled&project=shop-docs&pageSize=5"
$r.results | Select-Object citation, excerpt
```

La réponse (abrégée) :

```json
{
  "query": "orders cancelled", "modeRequested": "hybrid", "modeUsed": "keyword", "page": 1, "pageSize": 5,
  "totalResults": 2, "hasMore": false, "projectsSearched": ["shop-docs"],
  "results": [
    { "documentId": 1099511627777, "projectId": "shop-docs", "projectName": "Shop documentation", "storage": "sqlite",
      "source": "docs", "path": "orders.md", "title": "Orders", "kind": "markdown", "headingPath": "Orders > Cancellation",
      "startLine": 5, "endLine": 7, "excerpt": "An order can be cancelled until it is shipped.", "score": 0.6811,
      "matchedBy": "keyword", "citation": "shop-docs/docs/orders.md:5-7", "alsoFoundIn": [] }
  ],
  "relatedEntities": [ { "key": "table:sales.orders", "kind": "table", "name": "orders", "projectId": "shop-docs" } ],
  "warnings": [], "projects": [ { "id": "shop-docs", "name": "Shop documentation", "storage": "sqlite", "status": "searched" } ],
  "failedProjects": [], "partial": false
}
```

- `mode` vaut `hybrid` (par défaut), `keyword` ou `semantic`. `modeUsed` indique ce qui a réellement été utilisé : sans modèle d'embedding, la recherche
  hybride se rabat sur la recherche par mots-clés.
- Sans `project`, la recherche porte sur tous les projets accessibles en lecture, chacun dans sa propre base de données. Si la base de données d'un projet est illisible, la
  recherche répond quand même : ce projet figure dans `failedProjects`, son entrée dans `projects` contient `"status": "failed"` et `partial` vaut
  `true`.
- Filtres supplémentaires : `kind` (types de documents, répétable), `branch`, `pathPrefix`, `approvedOnly`, `committedOnly`, `includeLinked`,
  `collapseDuplicates`.
- Lorsqu'un plugin de réordonnancement de la recherche est sélectionné pour les projets, `reranking` indique s'il a réordonné les premiers résultats
  (`status` `applied`, `fallback` ou `skipped`, avec `reranker`, `name`, `candidates`, `durationMs` et `reason`) ; les résultats réordonnés portent
  `reranked` et `rerankScore`. Voir [Réordonnancement](./user-guide/search#reranking).

### Lire un document {#example-document}

Par identifiant (issu d'un résultat de recherche) ou par projet et chemin :

```bash
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" "http://127.0.0.1:5184/api/v1/documents/1099511627777?startLine=1&maxLines=200"
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" "http://127.0.0.1:5184/api/v1/projects/shop-docs/document?path=docs/orders.md"
```

`path` correspond à `<source folder name>/<relative path>` ou au chemin relatif seul. La réponse contient `document` (métadonnées), `content` et les
champs de pagination ; lorsque `truncated` vaut `true`, demandez la partie suivante avec `startLine=<nextStartLine>`. `outline=true` renvoie le plan
du document.

### Analyse d'impact {#example-impact}

```bash
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" "http://127.0.0.1:5184/api/v1/graph/impact?key=table:sales.orders&diagram=true"
```

```powershell
Invoke-RestMethod -Headers $headers "http://127.0.0.1:5184/api/v1/graph/impact?key=table:sales.orders&depth=3"
```

`key` est une clé d'entité (`table:sales.orders`) ou un nom ; trouvez les clés avec `GET /api/v1/entities?name=orders`. Un nom qui correspond à plusieurs
entités entraîne un `409` avec les `candidates` parmi lesquels choisir (voir [Erreurs](./errors.md#ambiguous-entity)). Par défaut, les relations vérifiées et documentées
sont utilisées ; `minimumCertainty=inferred` (ou `includeInferred=true`) ajoute les relations déduites. `diagram=true` ajoute un diagramme
Mermaid.

### Déclencher l'indexation {#example-indexing}

La mise en file d'attente d'une exécution d'indexation est une opération de **gestion** : elle nécessite l'autorisation de gestion du projet, avec une session de navigateur connectée
et l'en-tête CSRF ou avec une clé d'API ayant la portée `write` (une clé en lecture seule reçoit `403`). Pour une indexation sans intervention, utilisez une telle clé, la planification d'indexation du projet ou la ligne de commande
([contextindex index](../cli/index-command.md)).

Un script peut se connecter comme le navigateur (avec un compte local ; impossible avec l'authentification unique) :

```powershell
$base = "http://127.0.0.1:5184"
$login = Invoke-WebRequest "$base/account/login" -SessionVariable session
$token = ($login.InputFields | Where-Object name -eq "__RequestVerificationToken").value
Invoke-WebRequest "$base/account/login" -WebSession $session -Method Post -Body @{
  "__RequestVerificationToken" = $token; userName = "admin"; password = $env:CONTEXTINDEX_PASSWORD } | Out-Null

$run = Invoke-RestMethod "$base/api/v1/manage/projects/shop-docs/index" -WebSession $session -Method Post `
  -Headers @{ "X-Requested-With" = "ContextIndex" } -ContentType "application/json" -Body '{"fullRebuild": false}'
$run.status   # Queued
```

La réponse est `202 Accepted` avec l'exécution (`id`, `status` `Queued`, `trigger` `Api`). `{"fullRebuild": true}` reconstruit l'intégralité de
l'index. Suivez l'exécution avec `GET /api/v1/indexing/status?projectId=shop-docs` (également avec une clé d'API) ou
`GET /api/v1/manage/runs?projectId=shop-docs`.

L'en-tête `Location` de la réponse pointe vers `GET /api/v1/monitoring/indexing/runs/{runId}` : l'état de l'exécution, ses durées et sa
progression en direct, avec une session de navigateur ou une clé ayant la portée `write` (comme pour *réessayer les fichiers en échec*). La création d'un projet (`POST /api/v1/manage/projects`) renvoie un
`Location` vers `GET /api/v1/manage/projects/{id}`, celle d'une requête de référence vers `GET /api/v1/admin/monitoring/reference-queries/{id}` et celle d'un
webhook système vers `GET /api/v1/admin/notifications/webhooks/{id}` ; tous ces points de terminaison répondent.

### C# {#example-csharp}

```csharp
using var http = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:5184") };
http.DefaultRequestHeaders.Add("X-Api-Key", Environment.GetEnvironmentVariable("CONTEXTINDEX_KEY"));
var search = await http.GetFromJsonAsync<JsonElement>("/api/v1/search?q=Orders&mode=hybrid&pageSize=5");
foreach (var hit in search.GetProperty("results").EnumerateArray())
    Console.WriteLine($"{hit.GetProperty("citation")}  {hit.GetProperty("excerpt")}");
```

## Pages connexes {#related-pages}

- [Authentification](./authentication.md), [Erreurs](./errors.md), [Gestion des versions et limites](./versioning.md).
- [Accès API](../user-guide/api-access.mdx) : création de clés d'API dans l'interface web.
- [MCP](../mcp/index.md) : les mêmes connaissances pour les agents de programmation via le Model Context Protocol.
- [Référence de la CLI](../cli/index.md) : indexation et recherche depuis la ligne de commande.

---
title: Erreurs
description: Le format des détails du problème (RFC 9457) pour chaque erreur de l'API HTTP, les codes de problème, les erreurs de validation, la limitation de débit, les limites de taille, ainsi que la cause et la solution de chaque erreur.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Chaque erreur de `/api/...` est un objet **détails du problème** (RFC 9457, anciennement RFC 7807) dont le type de contenu est
`application/problem+json`, dans tous les environnements, y compris Development. Les réponses ne contiennent jamais de traces de pile, de SQL, de détails
internes du système de fichiers du serveur, d'en-têtes de requête ou de cookies : les erreurs inattendues sont consignées sur le serveur et donnent lieu à un message générique.

## Le format {#the-format}

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Not found",
  "status": 404,
  "detail": "The document was not found or you do not have access to it.",
  "traceId": "00-af04fd4b3ac6e222689bbb080e2995f4-f07eb072d99f86e4-02"
}
```

| Membre | Signification |
|---|---|
| `type` | Un lien vers le statut HTTP dans la RFC 9110 (pour `429` : RFC 6585, `https://tools.ietf.org/html/rfc6585#section-4` ; `about:blank` pour un statut sans lien de ce type). Il décrit le statut, pas le problème de ContextIndex. |
| `title` | Un résumé court et fixe du type de problème, par exemple `Invalid request`, `Forbidden`, `Conflict` ; sinon, le libellé du statut. |
| `status` | Le code de statut HTTP, répété. |
| `detail` | Ce qui s'est précisément passé, en anglais. Affichez ce texte à l'utilisateur. Un problème sans message propre reçoit une phrase correspondant à son statut, par exemple <span class="ci-msg">The request conflicts with the current state of the resource.</span> |
| `traceId` | L'identifiant de trace W3C de la requête. Indiquez-le lorsque vous signalez un problème : l'entrée du journal du serveur correspondant à la requête porte le même identifiant. |
| `errors` | Uniquement pour les problèmes de validation : un objet contenant une entrée par champ en erreur, chacune étant une liste de messages. |
| `code` | Uniquement pour les problèmes qu'un client doit traiter dans son code : un identifiant stable, voir [Codes de problème](#problem-codes). |
| Autres membres | Certains problèmes ajoutent des données : `candidates`, `reasons`, `role`, `fix`, `fallbackProvider`, `projectId`, `releasesUrl`. |

Chaque problème produit par le serveur contient `type`, `title`, `status` et `detail`, ainsi que `traceId` : le serveur complète les membres
manquants avant l'envoi. Basez le code des clients sur `status` et, lorsqu'il est présent, `code`. `title` et `detail` sont destinés aux personnes : `detail` peut changer d'une version à l'autre.

:::note[Messages en anglais]

Les messages d'erreur de l'API et de MCP sont en anglais, quelle que soit la langue de l'interface ou la valeur de `Accept-Language`. L'interface web affiche les mêmes messages
des services sous forme traduite.

:::

## Erreurs de validation (400) {#validation-errors}

Les paramètres sont validés avant l'exécution du point de terminaison. Un problème de validation indique chaque champ en erreur dans `errors`, et `detail` reprend
le premier sous la forme `field: message` :

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Invalid request", "status": 400,
  "detail": "mode: 'fuzzy' is not allowed. Allowed values: hybrid, keyword, semantic.",
  "errors": { "mode": ["'fuzzy' is not allowed. Allowed values: hybrid, keyword, semantic."] },
  "traceId": "00-…"
}
```

| Message (dans `errors`) | Cause | Solution |
|---|---|---|
| Le message propre au paramètre, par exemple <span class="ci-msg">The search text is required.</span> (`q`) ; sinon <span class="ci-msg">This parameter is required.</span> | Un paramètre obligatoire est absent ou vide (`q`, `key`, `path`, `repository`, …) | Envoyez le paramètre. |
| <span class="ci-msg">'\{value}' is not allowed. Allowed values: \{list}.</span> | Une valeur hors d'un ensemble fermé (`mode`, `direction`, `minimumCertainty`, `storage`, `format`, `range`, `groupBy`, …), comparée sans tenir compte de la casse | Utilisez l'une des valeurs indiquées. |
| <span class="ci-msg">Must be at least \{n}.</span> | Un nombre inférieur à son minimum (`page=0`, `offset=-1`, `pageSize=0`) | Utilisez un nombre supérieur ou égal au minimum. Les valeurs **supérieures** à un maximum ne constituent pas une erreur : elles sont ramenées à la limite. |
| <span class="ci-msg">At most \{n} characters are allowed.</span> | Un texte plus long que sa longueur maximale (par exemple `q` dépassant 1 000 caractères) | Raccourcissez le texte. |
| <span class="ci-msg">'\{value}' is not valid here: expected \{what}.</span> | Une valeur qui ne peut pas être interprétée selon le type du paramètre : `page=abc` (<span class="ci-msg">expected a whole number</span>), `sourceId=not-a-guid` (<span class="ci-msg">expected a GUID such as 3f9c2a7e-5b1d-4c8e-9a6f-2d7b8e1c4a90</span>), une date (<span class="ci-msg">expected a date and time such as 2026-11-22T08:30:00Z</span>), `true`/`false` | Envoyez la valeur sous la forme attendue. Pour les ensembles fermés, le message indique les valeurs autorisées. |

Un autre cas de `400` sans `errors`, avec le titre `Invalid request` :

| Détail | Cause | Solution |
|---|---|---|
| <span class="ci-msg">At most 50 values are allowed for '\{name}'.</span> | Un paramètre répété (`project`, `kind`, `relationKind`, …) a été envoyé plus de 50 fois | Envoyez au maximum 50 valeurs, ou omettez le filtre pour toutes les utiliser. |

### Corps des requêtes {#request-bodies}

| Statut | Message | Cause | Solution |
|---|---|---|---|
| 400 | <span class="ci-msg">body: The request body is not valid JSON (line 1, position 14).</span> | Une erreur de syntaxe JSON ; la position indique son emplacement | Corrigez le JSON. |
| 400 | <span class="ci-msg">expiresInDays: Expected a whole number (line 1, position 32).</span> | Une valeur de type incorrect ; le champ est nommé (les champs imbriqués sous la forme `options.temperature`, les éléments de liste sous la forme `folders[0].path`). Le type attendu est l'un des suivants : un nombre entier, un nombre, true ou false, une valeur textuelle (chaîne JSON), un GUID, une date et une heure, une liste (tableau JSON), un objet ou une énumération (<span class="ci-msg">one of: …</span>). | Envoyez la valeur avec le bon type JSON. |
| 400 | <span class="ci-msg">This property is required.</span> (pour chaque propriété manquante) | Des propriétés obligatoires du corps sont manquantes | Ajoutez-les. |
| 400 | <span class="ci-msg">body: A JSON request body is required.</span> | Le point de terminaison exige un corps, mais aucun n'a été envoyé | Envoyez un corps JSON (`{}` lorsque tout est facultatif). |
| 415 | <span class="ci-msg">Send the request body as JSON with the header Content-Type: application/json.</span> (titre `Unsupported media type`) | Le corps a été envoyé avec un autre type de contenu | Définissez `Content-Type: application/json`. |

### Règles vérifiées par les services {#service-validation}

Les règles qui dépendent de plusieurs valeurs ou de données stockées (un dossier de projet en dehors des racines autorisées, un profil d'embedding inconnu,
des paramètres système invalides, un nom de clé d'API) sont vérifiées par le service. Elles produisent un `400` avec le titre `Validation failed` et des entrées dans `errors`
dont les clés correspondent aux propriétés, par exemple `Folders[docs].Path` pour un dossier d'un projet ou `SearchDefaultPageSize` pour un paramètre système. Une règle
portant sur deux valeurs est signalée sur la valeur qui l'enfreint. Comme pour les autres problèmes de validation, `detail` reprend la première erreur sous la forme
`field: message` ; `errors` les contient toutes.

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Validation failed", "status": 400,
  "detail": "Folders[docs].Path: An absolute folder path is required.",
  "errors": { "Folders[docs].Path": ["An absolute folder path is required."] },
  "traceId": "00-…"
}
```

Une règle de service qui nomme un paramètre de requête (par exemple <span class="ci-msg">'from' must be before 'to'.</span>) constitue un problème de validation
pour ce paramètre (titre `Invalid request`).

## Authentification et autorisation {#authentication-and-authorization}

| Statut | Titre | Détail | Cause | Solution |
|---|---|---|---|---|
| 401 | `Unauthorized` | <span class="ci-msg">Authentication is required: sign in to the web UI (browser session) or send an API key as 'Authorization: Bearer cix_...'.</span> | Aucun identifiant d'authentification, une clé d'API inconnue, expirée ou révoquée, le propriétaire de la clé désactivé, ou un jeton OAuth invalide | Envoyez une clé valide ; créez-en une nouvelle si elle a expiré. |
| 403 | `Forbidden` | <span class="ci-msg">You are authenticated but not allowed to do this: the endpoint needs another role or project permission, an API key with the write or admin scope (beyond knowledge reads), or a browser session.</span> | Une clé d'API sans la portée requise, ou un jeton OAuth, utilisé sur un point de terminaison de gestion, de chat, de supervision ou d'administration, ou un rôle manquant | Utilisez une clé ayant la [portée](./authentication.md#key-scopes) requise ou une session de navigateur disposant du rôle nécessaire, voir [Qui peut appeler quoi](./authentication.md#who-may-call-what). |
| 403 | `Forbidden` | <span class="ci-msg" data-key="AdministratorRequired">L'autorisation d'administrateur est requise.</span> | Un point de terminaison d'administration appelé par une personne qui n'est pas administrateur (vérification répétée dans la base de données à chaque requête) | Adressez-vous à un administrateur. |
| 403 | `Forbidden` | <span class="ci-msg" data-key="CannotManageProject">Vous ne pouvez pas gérer ce projet.</span> ou <span class="ci-msg">You cannot manage project '\{0}'.</span> | Une modification du projet, une indexation ou une annulation d'exécutions sans l'autorisation de gestion sur ce projet | Demandez l'autorisation Gérer sur le projet. |
| 403 | `Forbidden` | <span class="ci-msg" data-key="Svc_ProjectCreateAdminOnly">Seuls les administrateurs peuvent créer des projets.</span> | La création d'un projet sans le rôle d'administrateur | Adressez-vous à un administrateur. |
| 403 | `CSRF check failed` | <span class="ci-msg">Missing X-Requested-With: ContextIndex header.</span> | Une requête modifiant l'état avec le cookie de session, mais sans l'en-tête CSRF | Ajoutez `X-Requested-With: ContextIndex`, voir [l'en-tête CSRF](./authentication.md#the-csrf-header). |

D'autres messages `403` proviennent des services, par exemple les messages relatifs aux clés d'API sur la page [Authentification](./authentication.md#creating-a-key).

## Ressource introuvable et méthode non autorisée {#not-found}

| Statut | Détail | Cause | Solution |
|---|---|---|---|
| 404 | <span class="ci-msg">No API endpoint matches \{METHOD} \{path}. See /api/docs for the available endpoints.</span> | Le chemin n'existe pas (une faute de frappe, un `/v1` manquant ou un point de terminaison d'une autre version) | Vérifiez le chemin dans `/api/docs`. |
| 404 | <span class="ci-msg">The resource does not exist or is not accessible.</span>, ou un message spécifique tel que <span class="ci-msg" data-key="DocumentNotFound">Le document est introuvable ou vous n'y avez pas accès.</span>, <span class="ci-msg">Project '\{id}' was not found.</span>, <span class="ci-msg">No indexed entity matches '\{key}'.</span> | L'objet n'existe pas, **ou** vous n'êtes pas autorisé à le lire (les deux cas sont volontairement indiscernables) | Vérifiez l'identifiant ou la clé ; demandez un accès en lecture au projet. Les identifiants des documents changent lorsqu'un projet passe à une autre base de données. |
| 405 | <span class="ci-msg">\{METHOD} is not supported by \{path}. Allowed: \{methods}.</span> (titre `Method not allowed`) | Une méthode HTTP incorrecte | Utilisez l'une des méthodes autorisées. |
| 405 | <span class="ci-msg">\{METHOD} is not supported: this MCP endpoint uses Streamable HTTP without sessions (no Mcp-Session-Id), so there is no server-initiated stream to open and no session to terminate. Send JSON-RPC messages with POST.</span> (titre `Method not allowed`, en-tête `Allow: POST`) | `GET /mcp` ou `DELETE /mcp` (voir [MCP](../mcp/index.md#protocol-versions)) | Envoyez des messages JSON-RPC avec `POST`. |

## Conflits (409) {#conflicts}

Un `409` signifie que la requête est valide, mais que l'état actuel ne permet pas de l'exécuter. La plupart de ces problèmes ont le titre `Conflict` et un `detail` qui indique quoi
faire, par exemple <span class="ci-msg" data-key="RunNotPausable">L'exécution n'est ni en cours ni en file d'attente.</span>, <span class="ci-msg" data-key="Svc_UpdateDownloadRunning">Un téléchargement est déjà en cours.</span>,
<span class="ci-msg">No download is running.</span>, <span class="ci-msg" data-key="AlertsDisabledByConfiguration">Les alertes sont désactivées par la configuration.</span>, un modèle qui est
en train de répondre, un profil de connexion existant
(<span class="ci-msg">A postgresql connection profile already exists. Edit or replace it; a second profile is not allowed.</span>), ou un
serveur encore utilisé par des projets. Patientez, ou modifiez d'abord l'état, selon les indications du message.

### Entité ambiguë {#ambiguous-entity}

`title` : `Ambiguous entity`. Un nom fourni dans `key` ou `focus` (parcours du graphe, impact, détails d'une entité, explorateur) correspond à plusieurs entités.
Le problème contient `candidates`, les entités correspondantes avec leurs clés :

```json
{ "title": "Ambiguous entity", "status": 409, "detail": "…", "candidates": [ { "key": "table:sales.orders", "…": "…" }, { "key": "class:Shop.Orders", "…": "…" } ] }
```

Répétez la requête avec le `key` complet du candidat souhaité.

## Codes de problème {#problem-codes}

Les problèmes auxquels un client doit réagir dans son code contiennent un `code`. Voici la liste complète :

| Code | Statut | Titre | Où | Signification et membres supplémentaires | Solution |
|---|---|---|---|---|---|
| `storage-unavailable` | 409 | `Project database unavailable` | `POST /api/v1/manage/projects` | La base de données choisie (PostgreSQL) ne peut pas créer la base de données du nouveau projet. Rien n'a été créé. `reasons` : les raisons ; `fallbackProvider` : `"sqlite"` lorsque SQLite peut être utilisé à la place. | Corrigez la connexion PostgreSQL ([Connexions aux bases de données](../administration/database-connections.mdx)), ou répétez la requête avec `storage=sqlite&fallbackConfirmed=true&fallbackReason=…` pour créer le projet sur SQLite (opération consignée dans le journal d'audit). |
| `project-database-unavailable` | 503 | `Project database unavailable` | Tout point de terminaison qui nécessite la base de données d'un projet | La base de données du projet est actuellement injoignable. `projectId` : le projet. | Vérifiez le serveur de base de données et la base de données du projet dans [Base de données](../administration/database.mdx) ; réessayez. Une recherche fédérée n'échoue pas : elle signale le projet dans `failedProjects`. |
| `create-database-privilege-missing` | 409 | `Database creation privilege missing` | Enregistrement d'un profil de connexion PostgreSQL, définition de PostgreSQL comme base par défaut pour les nouveaux projets, sélection d'une base de données de gestion PostgreSQL | Le rôle PostgreSQL ne peut pas créer de bases de données (CREATEDB), ce qui est nécessaire pour chaque base de données de projet. `role` : le rôle ; `fix` : l'instruction à exécuter, par exemple `ALTER ROLE "contextindex" CREATEDB;` ; `reasons` : les problèmes bloquants. Le détail indique <span class="ci-msg">'\{role}' cannot create databases. Each project can get its own PostgreSQL database, so this role needs CREATEDB. Grant it with: ALTER ROLE "\{role}" CREATEDB;</span> après <span class="ci-msg">The PostgreSQL connection was not saved.</span> ou <span class="ci-msg">PostgreSQL cannot be the default for new projects.</span> | Un administrateur de base de données exécute l'instruction `fix` ; répétez ensuite l'opération. Consultez [pgvector n'est pas disponible](../troubleshooting/pgvector-not-available) pour préparer le serveur. |
| `plugin-install-unavailable` | 409 | `Plugin installation not available` | `POST /api/v1/admin/plugins/packages` | <span class="ci-msg">Installing plugin packages is turned off on this server (ContextIndex:Plugins:PackageInstallAvailable).</span> `releasesUrl` : la page des versions, sauf si les liens d'assistance sont désactivés. | Un administrateur a désactivé l'installation ; réactivez-la avec `ContextIndex:Plugins:PackageInstallAvailable = true` ([Plugins](../administration/plugins.mdx#installing-a-plugin)). |
| `usage-statistics-disabled` | 409 | `Usage statistics cannot be sent` | `POST /api/v1/admin/usage-statistics/send` | <span class="ci-msg">Usage statistics are turned off.</span> | Activez d'abord les statistiques d'utilisation, ou ne les envoyez pas. |
| `usage-statistics-no-endpoint` | 409 | `Usage statistics cannot be sent` | `POST /api/v1/admin/usage-statistics/send` | <span class="ci-msg">No usage statistics receiver is configured (ContextIndex:UsageStatistics:Endpoint).</span> | Configurez le récepteur, voir [Référence de configuration](../administration/configuration-reference.mdx). |

### Codes d'erreur dans le flux du chat {#chat-stream-codes}

La réponse du chat (`POST /api/v1/chat/conversations/{id}/messages`) est diffusée sous forme de flux `text/event-stream`. Les erreurs **avant** le début du flux
(une question vide, une conversation inconnue, un chat désactivé, un modèle indisponible, une réponse déjà en cours) sont
des réponses de problème normales (`400`, `404`, `409`). Les erreurs **pendant** la réponse arrivent sous la forme d'un événement `error` contenant un `code` :

| Code | Signification |
|---|---|
| `busy` | Trop de réponses sont en cours ou en attente. |
| `timeout` | La réponse a pris trop de temps. |
| `model-unavailable` | Le modèle de la conversation ne peut pas être utilisé. |
| `model-not-loaded` | Le modèle n'est pas chargé et le chargement automatique est désactivé. |
| `model-no-room` | Le modèle dépasse le budget mémoire ou la limite du nombre de modèles chargés. |
| `model-load-failed` | Le chargement du modèle a échoué (avec la raison). |
| `model-ejected` | Un administrateur a déchargé le modèle. |
| `failed` | Toute autre erreur (le message est générique ; les détails se trouvent dans le journal du serveur). |

Pour `model-not-loaded`, `model-no-room` et `model-load-failed`, l'événement contient également `alternatives` : les modèles qui peuvent répondre maintenant. Voir
[Chat IA](../user-guide/ai-chat.mdx).

## Taille excessive (413) {#too-large}

| Détail | Où | Solution |
|---|---|---|
| <span class="ci-msg">The request body must not exceed 16384 bytes.</span> (titre `Request too large`) | Administration des plugins (`/api/v1/admin/plugins`, corps JSON) | Envoyez un corps plus petit. |
| <span class="ci-msg">The request body must not exceed 64 KB.</span> | Fichiers de licence des plugins (`PUT /api/v1/admin/plugins/licenses/{pluginId}`) | Vérifiez que vous téléversez bien le fichier de licence. |
| <span class="ci-msg">The package must not exceed \{n} MB.</span> | Paquets de plugins (`ContextIndex:Plugins:MaxPackageSizeMegabytes`, valeur par défaut 64) | Utilisez un paquet plus petit ou augmentez la limite. |
| <span class="ci-msg">The request body is too large.</span> (titre `Payload too large`) | Tout autre point de terminaison, au-delà de la limite générale de taille des requêtes du serveur | Envoyez moins de données par requête. |

Toutes les limites : [Gestion des versions et limites](./versioning.md#request-size-limits).

## Trop de requêtes (429) {#too-many-requests}

```text
HTTP/1.1 429 Too Many Requests
Retry-After: 60
Content-Type: application/problem+json

{"type":"https://tools.ietf.org/html/rfc6585#section-4","title":"Too many requests","status":429,"detail":"Too many requests. Wait before retrying.","traceId":"00-…"}
```

L'appelant a atteint sa limite de débit. `Retry-After` indique le nombre de secondes à attendre. Patientez pendant cette durée, puis réessayez ; ne réessayez pas en boucle.
Les appelants de l'API, de MCP et d'OAuth reçoivent ce corps de problème ; un formulaire de connexion rejeté affiche la page d'erreur. Pour les limites et leur modification :
[Limites de débit](./versioning.md#rate-limits).

## Erreurs du serveur (500, 503) {#server-errors}

| Statut | Détail | Cause | Solution |
|---|---|---|---|
| 500 | <span class="ci-msg">The request could not be completed. The error has been logged.</span> (titre `Unexpected error`) | Une erreur inattendue sur le serveur. Ses détails se trouvent uniquement dans le journal du serveur. | Réessayez une fois. Si l'erreur se reproduit, recherchez le `traceId` dans le journal du serveur ou dans le paquet de [Diagnostics](../administration/diagnostics.mdx), puis signalez le problème. |
| 503 | voir `project-database-unavailable` | La base de données d'un projet est injoignable | Voir [Codes de problème](#problem-codes). |

## Erreurs hors du format de problème {#other-errors}

- **`400 Bad Request` pour un nom d'hôte inconnu.** En mode Local, le serveur répond uniquement aux requêtes adressées à `localhost`, `127.0.0.1`
  ou `[::1]` (protection contre le DNS rebinding). Une requête adressée à un autre nom (par exemple le nom de la machine) reçoit un simple `400`. Configurez
  `AllowedHosts` avec les noms que vous utilisez, ou utilisez le mode Central : voir [Modes de déploiement](../administration/deployment-modes.mdx).
- **Les points de terminaison OAuth** (`/connect/token`, `/connect/authorize`) renvoient des réponses d'erreur OAuth (`error`, `error_description`), comme
  l'exigent les spécifications OAuth.

## Pages connexes {#related-pages}

- [API HTTP](./index.md), [Authentification](./authentication.md), [Gestion des versions et limites](./versioning.md).
- [Diagnostics](../administration/diagnostics.mdx) : le paquet de diagnostic pour les signalements de problèmes.

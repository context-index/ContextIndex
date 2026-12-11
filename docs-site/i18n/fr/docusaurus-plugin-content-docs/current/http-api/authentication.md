---
title: Authentification
description: Identification de l'appelant par l'API HTTP (session du navigateur, clé d'API, jeton d'accès OAuth), en-tête CSRF, rôles requis par les points d'accès et différence entre 401 et 403.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Chaque point d'accès de `/api/v1`, à l'exception de `GET /api/v1/health`, nécessite un appelant authentifié. ContextIndex accepte trois types d'identifiants.
Les actions autorisées dépendent du type d'identifiant **et** du rôle de l'utilisateur et de ses autorisations sur les projets.

| Identifiant | Mode d'envoi | Actions autorisées |
|---|---|---|
| [Session du navigateur](#browser-session) | Le cookie `ContextIndex.Auth` obtenu en se connectant sur `/account/login` | Tout ce que le rôle de l'utilisateur et ses autorisations sur les projets permettent. Les requêtes qui modifient l'état nécessitent aussi l'[en-tête CSRF](#the-csrf-header). |
| [Clé d'API](#api-keys) | `X-Api-Key: cix_…` ou `Authorization: Bearer cix_…` | Dépend des [portées](#key-scopes) de la clé : `read` (toutes les clés) lit les points d'accès de l'explorateur de connaissances et de graphes, le document OpenAPI et `/mcp` ; `write` ajoute les points d'accès de gestion, d'indexation, de chat et de notifications du propriétaire ; `admin` ajoute l'administration (clés d'administrateurs uniquement). Jamais plus que ce que le propriétaire peut faire, pour les projets du propriétaire (avec une restriction facultative à un sous-ensemble). |
| [Jeton d'accès OAuth](#oauth-access-tokens) | `Authorization: Bearer <access token>` | **Lecture seule** : mêmes points d'accès qu'une clé d'API, pour les projets de l'utilisateur. Délivré aux clients MCP par le serveur d'autorisation intégré. |

## Sélection de l'identifiant {#how-the-credential-is-chosen}

Le serveur examine chaque requête dans cet ordre :

1. Un en-tête `X-Api-Key`, ou un en-tête `Authorization` qui commence par `Bearer cix_` : la requête est vérifiée comme utilisant une **clé d'API**.
   `X-Api-Key` est prioritaire lorsque les deux sont présents.
2. Sinon, lorsque le serveur OAuth est activé (`ContextIndex:OAuth:Enabled`, `true` par défaut) et que la requête contient
   `Authorization: Bearer <token>` avec un jeton non vide : le jeton est vérifié comme un **jeton d'accès OAuth**.
3. Sinon, le **cookie de session** est utilisé. `Authorization: Bearer` avec un jeton vide ne constitue pas un identifiant : un client dont le champ de jeton est vide
   fonctionne toujours avec la session du navigateur (c'est le mécanisme utilisé par la référence de l'API sur `/api/docs`).

Un identifiant présent mais invalide n'est pas ignoré silencieusement : la requête reçoit une réponse `401`.

## Session du navigateur {#browser-session}

La connexion à l'interface web (compte local sur `/account/login` ou authentification unique) crée le cookie de session.

| Propriété | Valeur |
|---|---|
| Nom | `ContextIndex.Auth` |
| Attributs | `HttpOnly`, `SameSite=Lax` ; `Secure` systématiquement en mode Central (sauf si `ContextIndex:AllowInsecureHttp` vaut `true`), sinon lorsque la requête utilise HTTPS |
| Durée de vie | 8 heures, avec renouvellement glissant (chaque utilisation la prolonge) ; cookie de session, non conservé après la fermeture du navigateur |
| Revalidation | Environ toutes les minutes (`ContextIndex:Security:SessionRevalidationInterval`, `00:01:00` par défaut) : un compte désactivé ou verrouillé, un changement de mot de passe ou une réinitialisation de l'empreinte de sécurité met fin à la session. Lorsqu'un utilisateur change son propre mot de passe, toutes les sessions de son compte prennent ainsi fin, y compris la session en cours, ainsi que ses jetons OAuth ; les clés d'API continuent de fonctionner. |

Les sessions du navigateur donnent accès à tous les points d'accès que leur utilisateur peut utiliser. Les clés d'API n'accèdent aux points d'accès de gestion, de chat, de supervision et de notifications
qu'avec la portée `write`, et aux points d'accès d'administration qu'avec la portée `admin` ; les jetons OAuth n'y accèdent jamais. Les identifiants propres au compte
(mot de passe, codes de récupération, méthodes de connexion) ne peuvent être modifiés que dans une session du navigateur.

Pour les appels non authentifiés à `/api`, `/mcp` et `/openapi`, le serveur ne redirige jamais vers la page de connexion. Chaque réponse `401` contient un
défi d'authentification `WWW-Authenticate: Bearer` (RFC 9110), quelle que soit la partie du serveur qui l'a produite. Sans identifiants :

```text
WWW-Authenticate: Bearer realm="ContextIndex", error="invalid_token", error_description="Use an API key (X-Api-Key or Authorization: Bearer cix_...)"
```

Avec une clé d'API (`X-Api-Key` ou `Authorization: Bearer cix_...`) inconnue, expirée ou révoquée, ou dont le propriétaire est désactivé :

```text
WWW-Authenticate: Bearer realm="ContextIndex", error="invalid_token", error_description="The API key is invalid, expired or revoked."
```

Un jeton d'accès OAuth invalide sur `/mcp` reçoit le défi d'authentification OAuth avec `resource_metadata` ([Jetons d'accès OAuth](#oauth-access-tokens)).

Un script qui a besoin d'un point d'accès de gestion peut se connecter comme le navigateur (voir l'exemple
[Déclencher une indexation](./index.md#example-indexing)). Privilégiez les clés d'API lorsque l'accès en lecture suffit.

## L'en-tête CSRF {#the-csrf-header}

Les requêtes authentifiées par cookie qui modifient des données (toutes les méthodes sauf `GET`, `HEAD` et `OPTIONS`) sur les points d'accès de gestion, de chat,
de supervision, de notification, de base de données de projet et d'administration doivent contenir :

```text
X-Requested-With: ContextIndex
```

Les navigateurs ne peuvent pas envoyer cet en-tête au serveur d'un autre site sans requête préliminaire CORS, et ContextIndex n'active pas CORS ; une
page web d'un autre site ne peut donc pas amener votre navigateur à modifier des données dans ContextIndex. Les requêtes authentifiées par une clé d'API ou un jeton OAuth sont exemptées (un
navigateur ne les joint jamais de lui-même), mais elles ne peuvent de toute façon pas accéder à ces points d'accès.

Sans cet en-tête, la réponse est `403` :

```json
{ "title": "CSRF check failed", "status": 403, "detail": "Missing X-Requested-With: ContextIndex header." }
```

La référence de l'API sur `/api/docs` préremplit cet en-tête pour les opérations qui modifient l'état.

## Clés d'API {#api-keys}

Les clés d'API sont destinées aux scripts, aux tâches CI et aux clients MCP qui accèdent uniquement aux données en lecture. Créez-les et révoquez-les dans <span class="ci-ui" data-key="NavApiAccess">Accès API</span> dans
l'interface web (voir [Accès API](../user-guide/api-access.mdx)) ou avec l'API elle-même.

### Format et stockage {#key-format}

- Une clé se compose de `cix_` suivi de 43 caractères (32 octets aléatoires, Base64url) : par exemple `cix_EXAMPLEonlyNotARealKey000000000000000000000`.
- Le **secret n'est affiché qu'une seule fois**, dans la réponse qui le crée. ContextIndex ne stocke que son empreinte SHA-256 et le **préfixe** (les
  12 premiers caractères, `cix_EXAMPLEo`), affiché dans les listes pour distinguer les clés.
- Chaque clé possède un propriétaire (l'utilisateur qui l'a créée, ou un autre utilisateur lorsqu'un administrateur la crée), un nom, une expiration facultative et une
  liste facultative de projets.

### Envoi d'une clé {#sending-a-key}

```bash
curl -H "X-Api-Key: cix_…" http://127.0.0.1:5184/api/v1/projects
curl -H "Authorization: Bearer cix_…" http://127.0.0.1:5184/api/v1/projects
```

Les deux en-têtes sont équivalents. Dans `Authorization`, écrivez `Bearer` exactement ainsi (B majuscule, une espace) avant la clé.

### Ce qu'une clé peut faire : portées {#key-scopes}

| Portée | Ajoute | Qui peut l'avoir |
|---|---|---|
| `read` | Les points d'accès de l'explorateur de connaissances et de graphes, `/openapi/v1.json` et `/mcp`. Toutes les clés l'ont ; une clé créée sans portées (toute clé créée avant l'existence des portées) est en lecture seule. | Tout le monde |
| `write` | Les actions non administratives du propriétaire via `/api/v1` : gestion et indexation des projets que le propriétaire peut gérer, exécutions, chat, supervision des projets accessibles en lecture, paramètres de notification et langue du propriétaire. | Tout le monde (elle ne dépasse jamais les droits du propriétaire) |
| `admin` | L'administration (`/api/v1/admin/…`, création et suppression de projets, création de clés pour d'autres utilisateurs). Implique `write`. | Clés d'administrateurs, sans liste de projets |

- Les portées s'appliquent **uniquement à l'API HTTP** : sur `/mcp`, toute clé lit, quelles que soient ses portées.
- Les modifications de l'infrastructure de bases de données (connexions, base de données de gestion, bases de données des projets) exigent, outre la portée `admin`, `ContextIndex:Api:AllowInfrastructureWithApiKeys=true` sur le serveur (désactivé par défaut) ; sinon elles répondent `403`.
- Une clé ne fait jamais plus que ce que son propriétaire peut faire **actuellement** : la clé `admin` d'un administrateur rétrogradé perd immédiatement l'administration, et les
  clés d'un propriétaire désactivé cessent de fonctionner.
- Les identifiants du propriétaire ne sont jamais accessibles avec une clé : changer le mot de passe, les codes de récupération et les méthodes de connexion nécessite une session
  du navigateur.
- Une requête avec une clé d'API ne nécessite pas d'en-tête CSRF (les navigateurs n'envoient jamais de clés d'eux-mêmes).

### Ce qu'une clé peut lire {#what-a-key-can-read}

- Sans la portée `write` ou `admin`, une clé est **en lecture seule** : elle donne accès aux points d'accès de l'explorateur de connaissances et de graphes,
  à `/openapi/v1.json` et à `/mcp`. Tous les autres points d'accès répondent `403`, même pour une clé d'administrateur.
- Sans liste de projets, la clé peut lire ce que son propriétaire peut lire **actuellement**. Avec une liste de projets, elle peut lire l'**intersection** de cette liste
  et des accès actuels du propriétaire : retirer une autorisation au propriétaire la retire aussi à la clé. Les changements d'autorisation prennent effet
  sous environ 20 secondes.
- Une clé appartenant à un utilisateur désactivé cesse de fonctionner.

### Création d'une clé avec l'API {#creating-a-key}

`POST /api/v1/account/api-keys` avec une session du navigateur et l'en-tête CSRF (ou avec une clé qui a la portée `admin`) :

```json
{ "name": "CI pipeline", "projectIds": ["shop-docs"], "expiresInDays": 90, "scopes": ["write"] }
```

`projectIds`, `expiresInDays` et `scopes` sont facultatifs (sans liste : accès du propriétaire ; sans expiration : valide jusqu'à révocation ; sans portées :
lecture seule). Les administrateurs peuvent ajouter `"ownerUserId"` pour émettre une clé pour un autre utilisateur. Une clé avec la portée `admin` peut aussi créer des clés,
jamais avec plus de portées qu'elle n'en a elle-même. Sur le serveur, `contextindex api-keys create --user <name> --scope write --expires-in-days 90`
émet une clé sans navigateur ([mode distant de la CLI](../cli/remote-mode.md)). La réponse contient le secret :

```json
{ "id": "dc0029b5-1898-4ca1-9d62-4a2e93e4ef55", "name": "CI pipeline", "prefix": "cix_EXAMPLEo",
  "secret": "cix_EXAMPLEonlyNotARealKey000000000000000000000", "expiresAt": "2027-02-20T21:18:44+00:00", "projectIds": ["shop-docs"] }
```

| Message | Statut | Cause | Solution |
|---|---|---|---|
| <span class="ci-msg" data-key="Svc_ApiKeyNameRequired">Un nom de 1 à 100 caractères est requis.</span> | 400 (champ `name`) | Nom vide ou de plus de 100 caractères | Donnez un nom court à la clé. |
| <span class="ci-msg" data-key="Svc_ApiKeyExpiryRange">L'expiration doit être comprise entre 1 et 3650 jours.</span> | 400 (champ `expiresInDays`) | `expiresInDays` inférieur à 1 ou supérieur à 3650 | Utilisez une valeur de 1 à 3650, ou omettez ce champ pour ne pas définir d'expiration. |
| <span class="ci-msg">Projet(s) inconnu(s) : \{0}</span> | 400 (champ `projectIds`) | Un identifiant de projet de la liste n'existe pas | Utilisez les identifiants de projet affichés dans <span class="ci-ui" data-key="DiagRptProjects">Projets</span>. |
| <span class="ci-msg" data-key="Svc_ApiKeyProjectsNotReadable">Vous ne pouvez restreindre les clés qu'aux projets que vous pouvez lire.</span> | 403 | La liste contient un projet que vous ne pouvez pas lire | Retirez-le, ou demandez un accès en lecture à un administrateur. |
| <span class="ci-msg" data-key="Svc_ApiKeySignInRequired">Les clés d'API ne peuvent être créées que par des utilisateurs connectés.</span> | 403 | La requête a été effectuée avec un jeton OAuth ou une clé d'API sans la portée `admin` | Créez les clés avec une session du navigateur ou une clé `admin`. |
| <span class="ci-msg">Unknown scope: use read, write or admin.</span> | 400 (champ `scopes`) | Une portée autre que `read`, `write`, `admin` | Utilisez l'une de ces trois portées. |
| <span class="ci-msg" data-key="Svc_ApiKeyAdminScopeNeedsAdministrator">Seules les clés des administrateurs peuvent avoir la portée admin.</span> | 400 (champ `scopes`) | Le propriétaire n'est pas administrateur | Utilisez `write`, ou émettez la clé pour un administrateur. |
| <span class="ci-msg" data-key="Svc_ApiKeyAdminScopeAllProjects">Les clés avec la portée admin ne peuvent pas être limitées à des projets.</span> | 400 (champ `projectIds`) | `admin` combiné à une liste de projets | Omettez la liste. |
| <span class="ci-msg" data-key="Svc_ApiKeyScopeExceedsCaller">Une clé d'API ne peut pas créer une clé ayant plus de portées qu'elle-même.</span> | 403 | Une clé `admin` a demandé plus de portées qu'elle n'en a | Demandez moins de portées. |
| <span class="ci-msg" data-key="Svc_ApiKeyOtherUsersAdminOnly">Seuls les administrateurs peuvent créer des clés pour d'autres utilisateurs.</span> | 403 | Création d'une clé pour un autre utilisateur sans le rôle d'administrateur | Adressez-vous à un administrateur. |

### Liste et révocation {#listing-and-revoking}

| Requête | Effet |
|---|---|
| `GET /api/v1/account/api-keys` | Vos clés : `id`, `name`, `prefix`, `ownerUserId`, `projectIds`, `createdAt`, `expiresAt`, `lastUsedAt` (mis à jour au plus toutes les 5 minutes), `revokedAt`. Jamais le secret ni son empreinte. |
| `GET /api/v1/account/api-keys?all=true` | Administrateurs : les clés de tous les utilisateurs. |
| `DELETE /api/v1/account/api-keys/{id}` | Révoque immédiatement la clé (`204`). Vos propres clés ; pour les administrateurs, n'importe quelle clé. La révocation d'une clé déjà révoquée renvoie également `204`. |

Messages de révocation : <span class="ci-msg" data-key="Svc_ApiKeyNotFound">Clé d'API introuvable.</span> (`404`), <span class="ci-msg" data-key="Svc_ApiKeyCannotRevoke">Vous ne pouvez pas révoquer cette clé.</span>
(`403`, la clé appartient à un autre utilisateur et vous n'êtes pas administrateur).

Les clés inconnues, expirées et révoquées reçoivent une réponse `401`, comme en l'absence d'identifiant. La création et la révocation des clés sont consignées dans le journal
d'audit (`apikey.created`, `apikey.revoked`).

## Jetons d'accès OAuth {#oauth-access-tokens}

Les clients MCP qui prennent en charge OAuth (par exemple Claude Code ou VS Code) obtiennent des jetons d'accès auprès du serveur d'autorisation OAuth 2.1
intégré à ContextIndex ; l'utilisateur se connecte et confirme l'accès une seule fois. Le flux, l'enregistrement des clients et les points d'accès sont décrits
dans [MCP distant via HTTP](../mcp/remote-mcp.md).

Les mêmes jetons sont acceptés par les points d'accès de l'explorateur de connaissances et de graphes de l'API HTTP :

```bash
curl -H "Authorization: Bearer <access token>" http://127.0.0.1:5184/api/v1/search?q=orders
```

Un jeton est accepté lorsque :

- sa signature, son chiffrement, sa durée de validité et son émetteur sont valides et qu'il n'a pas été révoqué ;
- son audience est la ressource MCP de ce serveur, `<base URL>/mcp` (`ContextIndex:PublicBaseUrl` si cette valeur est définie, sinon déterminée à partir de la
  requête) ;
- il possède la portée `contextindex.read` ;
- son utilisateur existe toujours, est activé, n'est pas verrouillé et n'a pas changé ses identifiants depuis l'émission du jeton.

Les jetons ne contiennent aucun rôle et sont en lecture seule, sauf que la portée `mcp:write`, si l'utilisateur y a consenti, permet aux outils MCP des plugins de modifier des données sur `/mcp` ([MCP distant](../mcp/remote-mcp.md#authentication)). Les jetons d'accès sont valides 60 minutes par défaut (`ContextIndex:OAuth:AccessTokenLifetimeMinutes`) ;
les jetons de renouvellement, 14 jours (`ContextIndex:OAuth:RefreshTokenLifetimeDays`). Un jeton rejeté reçoit une réponse `401` avec
`WWW-Authenticate: Bearer error="invalid_token", error_description="The access token is invalid, expired or revoked.", resource_metadata="<base URL>/.well-known/oauth-protected-resource/mcp"`.

## Rôles et autorisations sur les projets {#roles-and-project-permissions}

| Rôle | Signification |
|---|---|
| Administrateur | Tous les projets, toute l'administration. Ce rôle est revérifié dans la base de données à chaque requête d'administration : un administrateur rétrogradé ou désactivé perd donc immédiatement son accès. |
| Mainteneur | Lit les projets auxquels un accès lui est accordé et gère (paramètres, dossiers, indexation) ceux pour lesquels l'autorisation **Gérer** lui est accordée. |
| Lecteur | Lit les projets auxquels un accès lui est accordé. |

Les accès sont accordés par projet ou pour tous les projets, à des utilisateurs, des rôles ou des groupes du fournisseur d'identité : voir
[Utilisateurs et accès](../administration/users-and-access.mdx). Les utilisateurs non administrateurs ne voient que les projets auxquels un accès leur est accordé (refus par défaut). Le rôle
plafonne chaque autorisation accordée, quelle que soit la manière dont elle parvient à l'utilisateur : pour un Lecteur, une autorisation **Gérer**, même accordée à un groupe, équivaut à **Lire**
([Le rôle plafonne chaque autorisation accordée](../administration/users-and-access.mdx#the-role-caps-every-grant)).

## Qui peut appeler quels points d'accès {#who-may-call-what}

| Points d'accès | Session du navigateur | Clé d'API (portée) | Jeton OAuth |
|---|---|---|---|
| `GET /api/v1/health` | oui (anonyme) | oui | oui |
| Connaissances, explorateur de graphes, `/openapi/v1.json` | projets accessibles en lecture | projets accessibles en lecture, limités par la liste de projets de la clé | projets accessibles en lecture |
| `/api/docs` (la page de référence) | oui | 403 | 403 |
| `GET /api/v1/manage/projects`, `GET /api/v1/manage/projects/{id}` | projets que vous pouvez voir (chemins des dossiers uniquement pour les projets que vous pouvez gérer) | `write` | 403 |
| `POST` et `DELETE /api/v1/manage/projects…` (création, suppression) | administrateurs | `admin` | 403 |
| `PUT /api/v1/manage/projects/{id}`, `…/index`, `…/git`, `/api/v1/manage/runs…` | projets que vous pouvez gérer | `write` | 403 |
| `/api/v1/manage/projects/{projectId}/storage` (état, vérification) | projets que vous pouvez gérer | `write` | 403 |
| `…/storage/plan`, `/change`, `/revert`, `/purge-shared-copy` | administrateurs | `admin` | 403 |
| `/api/v1/account/api-keys` | vos propres clés ; pour les administrateurs, toutes les clés | `write` (liste, révocation) ; `admin` (création) | 403 |
| `/api/v1/reports…` | projets accessibles en lecture | `write` | 403 |
| `/api/v1/chat…` | vos propres conversations uniquement (les autres utilisateurs, y compris les administrateurs, reçoivent `404`) | `write` | 403 |
| `/api/v1/monitoring…` | projets accessibles en lecture ; l'acquittement des alertes de projet nécessite l'autorisation de gestion, celui des alertes système le rôle d'administrateur | `write` | 403 |
| `/api/v1/account/notifications…`, `/api/v1/account/language` | vous-même uniquement | `write` | 403 |
| `/api/v1/admin/…` | administrateurs | `admin` | 403 |

## 401 ou 403 {#401-or-403}

| Statut | Signification | Causes courantes |
|---|---|---|
| `401 Unauthorized` | Aucun identifiant valide | Aucun en-tête ni session ; clé d'API mal saisie, expirée ou révoquée ; propriétaire de la clé désactivé ; jeton OAuth expiré ou révoqué |
| `403 Forbidden` | Identifiant valide, accès non autorisé | Clé d'API sans la portée requise, ou jeton OAuth, sur un point d'accès de gestion ou d'administration ; rôle ou autorisation sur un projet manquant ; en-tête CSRF manquant |
| `404 Not Found` | Également utilisé pour les projets et documents que vous ne pouvez pas lire | Pour ne pas révéler l'existence d'autres projets |

Les détails des problèmes et leurs textes sont répertoriés sur la page [Erreurs](./errors.md#authentication-and-authorization).

## Pages connexes {#related-pages}

- [API HTTP](./index.md), [Erreurs](./errors.md), [Gestion des versions et limites](./versioning.md).
- [Accès API](../user-guide/api-access.mdx) : clés d'API dans l'interface web.
- [MCP distant via HTTP](../mcp/remote-mcp.md) : OAuth pour les clients MCP.
- [Utilisateurs et accès](../administration/users-and-access.mdx) et [Clients OAuth](../administration/oauth-clients.mdx).
- [Renforcement de la sécurité](../administration/security-hardening.md).

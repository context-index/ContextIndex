---
title: Gestion des versions et limites
description: La version de l'API et les règles de compatibilité, les limites de débit et leur configuration, les tailles de page, les limites de taille des requêtes et les opérations de longue durée.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

## Versions {#versions}

La version de l'API fait partie du chemin : **`/api/v1`**. C'est la seule version ; le document OpenAPI se trouve à l'adresse `/openapi/v1.json`.

L'API suit les mêmes versions que le produit. ContextIndex respecte la [gestion sémantique des versions](https://semver.org) : une seule version décrit
l'ensemble du produit, et l'interface web, l'API HTTP, les deux transports MCP, la CLI et l'image de conteneur d'une même compilation portent la même
version. `GET /api/v1/health` (anonyme) indique la version exécutée par un serveur :

```json
{ "status": "ok", "product": "ContextIndex", "version": "0.9.0-beta.1" }
```

| Version | Modifications possibles de l'API |
|---|---|
| **MAJOR** (`2.0.0`) | Modifications incompatibles de l'API HTTP, des outils MCP, de la configuration ou de l'API des plugins |
| **MINOR** (`1.3.0`) | Nouvelles fonctionnalités : nouveaux points de terminaison, nouveaux paramètres facultatifs, nouvelles propriétés de réponse |
| **PATCH** (`1.2.4`) | Corrections uniquement |

:::warning[Bêta publique : versions 0.x]

Tant que la version majeure est `0` (`0.9.0`, `0.10.0`, …), ContextIndex est en bêta publique : des modifications incompatibles restent possibles dans une version MINOR.
Elles sont signalées dans le CHANGELOG (dans l'application : <span class="ci-ui" data-key="ChatOriginReleaseNotes">Notes de version</span>). Les règles ci-dessus s'appliquent à partir de
`1.0.0`.

:::

ContextIndex n'envoie aucun en-tête de dépréciation ou de fin de disponibilité. Pour préserver la compatibilité :

- lisez les notes de version avant une mise à niveau et vérifiez la version avec `/api/v1/health` ;
- générez les clients à partir du document `/openapi/v1.json` de la version que vous exécutez (il est généré à partir du code de cette version) ;
- ignorez les propriétés de réponse que votre client ne connaît pas : de nouvelles propriétés peuvent apparaître dans les versions MINOR, et les propriétés dont la valeur est
  `null` sont omises des réponses.

## Limites de débit {#rate-limits}

Les limites de débit protègent le serveur contre les scripts incontrôlés et les tentatives de deviner les mots de passe et les jetons. Une requête rejetée reçoit `429` avec
`Retry-After` (en secondes) et, pour les appelants API, MCP et OAuth, une [réponse de problème](./errors.md#too-many-requests).

| Politique | S'applique à | Partition | Valeur par défaut | Configuration (`ContextIndex:RateLimiting:…`) |
|---|---|---|---|---|
| API | Tous les points de terminaison `/api/v1` sauf `/health` et l'administration des plugins ; le point de terminaison MCP `/mcp` | Clé d'API, sinon utilisateur, sinon adresse du client | Seau à jetons : contient **240** requêtes (`ApiBurst`, par défaut une minute entière), reçoit **240** jetons chaque minute (`ApiRequestsPerMinute`) sans jamais dépasser la capacité du seau ; jusqu'à **20** requêtes supplémentaires patientent dans une file d'attente (`ApiQueueLimit`) | `ApiRequestsPerMinute` (par défaut : `ContextIndex:RemoteMcp:RequestsPerMinute`, qui vaut `240`), `ApiBurst` (par défaut : la même valeur que `ApiRequestsPerMinute` ; une valeur explicite est prioritaire), `ApiQueueLimit` (`20`) |
| Administration des plugins | `/api/v1/admin/plugins…` | Clé d'API, sinon utilisateur, sinon adresse du client | **30** requêtes par minute (fenêtre fixe, sans file d'attente) | `PluginAdminRequestsPerMinute` |
| Connexion | Le formulaire de connexion, la configuration au premier démarrage, l'enregistrement dynamique des clients (`/connect/register`) | Adresse du client | **10** tentatives par période de **5 minutes** (fenêtre fixe) | `AuthPermitLimit`, `AuthWindow` (`00:05:00`) |
| OAuth | `/connect/authorize`, `/connect/token`, `/connect/revoke` | Adresse du client | **60** requêtes par minute (fenêtre fixe) | – (fixe) |

- **Partition.** Chaque clé d'API dispose de son propre quota, indépendant des autres clés de son propriétaire et de la session du navigateur de celui-ci. Les requêtes
  sans clé sont comptabilisées par utilisateur ; les requêtes anonymes, par adresse du client. En mode Central derrière un proxy inverse, l'adresse du client est
  extraite de `X-Forwarded-For` uniquement pour les proxys de confiance (`ContextIndex:TrustedProxies`, `ContextIndex:TrustedNetworks`).
- **Une minute entière en une seule fois.** Par défaut, un appelant peut envoyer les 240 requêtes d'une minute sans attendre. Les versions précédentes fixaient la capacité du seau
  à la moitié de la limite par minute : un appelant était donc rejeté après 120 requêtes ; définissez explicitement `ApiBurst` si vous souhaitez que les courtes rafales soient
  inférieures à la limite par minute.
- **Les requêtes en file d'attente patientent.** Lorsque le seau est vide, jusqu'à `ApiQueueLimit` requêtes du même appelant patientent (les plus anciennes d'abord) jusqu'au
  prochain réapprovisionnement, ce qui peut prendre jusqu'à une minute. Les clients dont les délais d'expiration sont courts les perçoivent comme des expirations de délai, et non comme des réponses `429`.
- **Sans limitation :** `GET /api/v1/health`, `/openapi/v1.json`, `/api/docs` et les pages de l'interface web. Les recherches, les analyses d'impact
  et les rapports dans l'interface web s'exécutent au sein de la connexion du navigateur et ont leur propre limite : au maximum 4 à la fois par utilisateur
  (`InteractiveConcurrency`) ; les opérations supplémentaires sont mises en file d'attente et, lorsque celle-ci est pleine, l'interface affiche
  <span class="ci-msg">Too many operations are running for your account. Please wait and try again.</span>
- **Les modifications** de ces paramètres prennent effet après un redémarrage.
- Les requêtes rejetées sont comptabilisées dans l'analyse des requêtes (`rateLimited`), voir [Analyse de l'API](../user-guide/api-analytics.mdx).

:::tip[De nombreuses requêtes provenant d'un seul script]

Attribuez à chaque script ou tâche CI sa propre clé d'API : il dispose ainsi de son propre quota, et l'analyse indique lequel l'a utilisé. Lisez `Retry-After` et patientez
pendant la durée indiquée ; ne réessayez pas immédiatement. Lorsqu'une seule tâche a réellement besoin d'un quota plus élevé, augmentez `ApiRequestsPerMinute` ; `ApiBurst` suit cette valeur sauf si vous le définissez explicitement.

:::

Exemple de configuration (variables d'environnement de l'hôte web) :

```bash
ContextIndex__RateLimiting__ApiRequestsPerMinute=600
ContextIndex__RateLimiting__ApiBurst=300      # optional: by default the bucket holds 600, a whole minute
ContextIndex__RateLimiting__ApiQueueLimit=50
```

Toutes les clés de configuration : [Référence de configuration](../administration/configuration-reference.mdx).

## Tailles de page {#page-sizes}

Les valeurs inférieures au minimum entraînent une réponse `400` ; les valeurs supérieures au maximum sont ramenées au maximum sans erreur.

| Point de terminaison | Paramètres | Valeur par défaut | Maximum |
|---|---|---|---|
| `GET /api/v1/search` | `page` (à partir de 1), `pageSize` | 10 par page (paramètre système `SearchDefaultPageSize`) | 50 (paramètre système `SearchMaxPageSize`) |
| `GET /api/v1/entities` | `page`, `pageSize` | 25 | 100 |
| `GET /api/v1/documents/{id}`, `GET /api/v1/projects/{projectId}/document` | `startLine`, `endLine`, `maxLines` | 400 lignes | 2 000 lignes |
| `GET /api/v1/projects/{projectId}/documents` | `offset`, `limit` | 100 | 500 |
| `GET /api/v1/projects/{projectId}/hierarchy` | `maxDepth`, `maxNodes` | 6 niveaux, 500 sections | – |
| `GET /api/v1/entities/details` | `limit` (relations par direction) | 50 | – |
| `GET /api/v1/graph/trace`, `/graph/impact`, `/graph/mermaid` | `depth`, `maxNodes` | 3 niveaux (`GraphDefaultDepth`), 100 nœuds (`GraphDefaultNodeLimit`) | 8 niveaux (`GraphMaxDepth`), 1 000 nœuds (`GraphMaxNodeLimit`) |
| `GET /api/v1/graph/explorer/…` | `maxNodes`, `maxEdges`, `depth`, `expand` | 1–2 niveaux ; quatre arêtes par nœud | les limites du graphe définies dans les paramètres système ; au maximum 40 valeurs `expand` |
| `GET /api/v1/indexing/status` | – | les 20 exécutions les plus récentes | – |
| `GET /api/v1/manage/runs` | `limit` | 50 | – |
| `GET /api/v1/manage/runs/diagnostics` | `offset`, `limit` | 100 | – |
| `GET /api/v1/monitoring/indexing/runs` | `offset`, `limit` | 50 | – |
| `GET /api/v1/monitoring/indexing/runs/{runId}/log` | `offset`, `limit` | 200 | – |
| `GET /api/v1/monitoring/notifications` | `limit` | 100 | – |
| `GET /api/v1/admin/audit` | `limit` | 200 | 2 000 |
| `GET /api/v1/admin/notifications/deliveries` | `limit`, `before` | 100 | – |
| `GET /api/v1/admin/storage/jobs` | `limit` | 50 | – |
| `GET /api/v1/admin/monitoring/resources/live` | `seconds` | 300 | 900 |
| `GET /api/v1/reports/statistics` et les rapports | `days` | 30 | 3 660 |

Les paramètres système se modifient dans [Paramètres](../administration/settings.mdx). Les paramètres de chaque point de terminaison, avec leurs valeurs par défaut et leurs
limites, sont également répertoriés dans `/api/docs`.

## Limites de taille des requêtes {#request-size-limits}

| Élément | Limite |
|---|---|
| Paramètres de requête répétés (`project`, `kind`, `relationKind`, …) | 50 valeurs par paramètre |
| Texte de recherche `q` | 1 000 caractères |
| Corps JSON de l'administration des plugins | 16 384 octets (16 Ko) |
| Fichiers de licence des plugins | 64 Ko |
| Paquets de plugins (`.cipkg`) | `ContextIndex:Plugins:MaxPackageSizeMegabytes`, par défaut 64 Mo (1–512) |
| Notes de mémoire du chat | 20 000 caractères |
| Tous les autres corps de requête | La limite par défaut du serveur web (30 000 000 octets, environ 28,6 Mo) |

Les requêtes plus volumineuses reçoivent une réponse `413`, voir [Erreurs](./errors.md#too-large).

## Opérations de longue durée et délais d'expiration {#long-running-operations}

L'API ne définit aucun délai d'expiration propre aux requêtes. Les opérations de longue durée ne maintiennent pas la requête ouverte : elles démarrent une tâche en arrière-plan et renvoient
`202 Accepted` avec la tâche, dont vous interrogez ensuite l'état périodiquement.

| Opération | Démarrage | Suivi |
|---|---|---|
| Exécution d'indexation | `POST /api/v1/manage/projects/{id}/index` | `GET /api/v1/indexing/status?projectId=…`, `GET /api/v1/manage/runs` |
| Déplacement d'un projet vers une autre base de données | `POST /api/v1/manage/projects/{projectId}/storage/change` | `GET /api/v1/admin/storage/jobs/{id}` (l'en-tête `Location`) |
| Téléchargement d'un modèle d'embedding | `POST /api/v1/admin/models/{id}/download` | `GET /api/v1/admin/models` |
| Téléchargement d'un modèle de chat | `POST /api/v1/admin/chat/downloads` | `GET /api/v1/admin/chat/downloads` |
| Téléchargement d'une mise à jour | `POST /api/v1/admin/updates/download` | `GET /api/v1/admin/updates/download` |

Une réponse de chat est diffusée en continu sur la requête ouverte (`text/event-stream`) ; la fermeture de la connexion arrête la génération et enregistre la réponse partielle
comme arrêtée. Les requêtes de graphe sont bornées par les limites de nœuds, d'arêtes et de profondeur ci-dessus, et non par le temps ; un résultat ayant atteint une limite l'indique dans
ses informations d'exhaustivité (`truncated`, `depthLimitReached`).

## Pages connexes {#related-pages}

- [API HTTP](./index.md), [Authentification](./authentication.md), [Erreurs](./errors.md).
- [Référence de configuration](../administration/configuration-reference.mdx) et [Paramètres](../administration/settings.mdx).
- [Analyse de l'API](../user-guide/api-analytics.mdx) : requêtes, échecs et appels soumis aux limites de débit.

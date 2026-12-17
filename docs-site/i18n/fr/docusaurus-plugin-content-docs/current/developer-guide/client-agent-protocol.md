---
title: "Protocole de synchronisation de l'agent client"
description: "Comment l'agent client synchronise des dossiers dans le stockage de contenu propre à chaque utilisateur : sessions, manifestes, contenu manquant, paquets, envois avec reprise, validation, reprise d'un dossier, quotas et contre-pression, nettoyage."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

L'agent client synchronise des dossiers de l'ordinateur d'un employé dans son projet personnel. Le serveur conserve les fichiers dans un **stockage de contenu** :
une zone par utilisateur, où chaque fichier n'est stocké qu'une fois, sous son hachage SHA-256, et où chaque validation d'un dossier écrit une nouvelle **génération** de son
manifeste (la liste des chemins avec leurs hachages). L'indexation lit la génération validée, jamais le disque de l'agent.

Le protocole se trouve sous `/api/agent/v1` (constantes dans `ClientAgentProtocol`, enregistrements dans `ContextIndex.Core.ClientAgents`). Seul un principal
d'appareil y accède : le jeton d'un appareil inscrit et non révoqué dont le propriétaire est autorisé à utiliser l'agent client. Les autres identifiants (sessions
de connexion, clés d'API, jetons OAuth) sont refusés. Les points de terminaison ne figurent pas dans le document OpenAPI public.

## Une synchronisation, étape par étape {#one-sync}

| Étape | Requête | Ce que fait le serveur |
|---|---|---|
| 1. Ouvrir une session | `POST /sources/{sourceId}/sessions` avec la génération de base et le mode (`full` ou `delta`) | Vérifie la stratégie, l'appareil et le dossier ; refuse une deuxième session ouverte sur le même dossier (`409 session-open`) et une génération de base périmée (`409 generation-conflict`). Une session dure 24 heures, durée renouvelée à chaque requête. |
| 2. Envoyer le manifeste | `PUT /sessions/{id}/manifest` (complet) ou `PUT /sessions/{id}/changes` (delta) : NDJSON compressé en Brotli | Valide chaque entrée (règles de chemin, hachage, taille maximale, exclusions comme les secrets, doublons, conflits de casse et d'Unicode, nombre maximal de fichiers) et renvoie les entrées refusées ainsi que les hachages absents de la zone du propriétaire. |
| 3. Parcourir le contenu manquant page par page | `GET /sessions/{id}/missing?page=<cursor>` | 10 000 hachages par page ; `nextPage` vaut null sur la dernière page. |
| 4. Envoyer le contenu | `POST /blobs/packs` (petits fichiers) ou un envoi avec reprise (gros fichiers) | Vérifie chaque hachage par rapport au contenu avant de le stocker ; un contenu qui ne correspond pas est signalé comme `invalid` et n'est jamais stocké. |
| 5. Valider | `POST /sessions/{id}/commit` | Refuse tant que du contenu manque (`409 missing-blobs` avec la liste), écrit la nouvelle génération et déclenche `ClientSourceCommitted`, qui lance l'indexation. |

Un delta contient des lignes `upsert`, `delete` et `rename` appliquées à la génération de base ; un manifeste complet la remplace. Seuls les hachages que la génération
de base ne référence pas sont vérifiés : un fichier inchangé n'est donc jamais retransmis. `DELETE /sessions/{id}` annule une session.

### Synchronisation consciente de Git {#git-aware}

Un dossier qui est une copie de travail Git avec un dépôt distant ajoute `gitBase=<commit>` (jusqu'à trois fois : HEAD, l'amont de sa
branche, `origin/HEAD`) à `PUT …/manifest` et `PUT …/changes`. Lorsqu'un projet de l'entreprise possède un dossier de miroir distant du
même dépôt (dépôts distants comparés sans schéma, identifiants ni `.git`) que le propriétaire du dossier peut lire, le serveur choisit le
premier de ces commits présent sur la branche indexée de ce dossier, sinon la pointe de la branche, et prend dans son miroir nu chaque
contenu manquant dont ce dossier indexe le chemin et dont le contenu à ce commit a le hachage indiqué (également avec des fins de ligne
CRLF). `seeded` dans la réponse les compte : ils ne figurent pas dans `missing`, comptent dans le quota comme un contenu téléversé, et
l'entrée d'audit du commit les mentionne. Un contenu de plus de 16 Mo, et tout lorsque Git n'est pas installé sur le serveur, est
téléversé comme d'habitude. L'utilisation est comptée sous `agent.sync.git-seeded`.

### Paquets et envois avec reprise {#packs-and-uploads}

Un paquet est un flux de trames compressé en Brotli : 32 octets de hachage, une longueur de 8 octets en big-endian, puis le contenu. Un paquet est limité à
32 Mo après décompression, si bien qu'une bombe de décompression se termine par `413 too-large`. À partir de 8 Mo, les fichiers passent par un envoi avec reprise :
`POST /blobs/uploads` avec le hachage et la taille le démarre (le même hachage retrouve le même envoi), `PUT /blobs/uploads/{id}/parts/{n}`
envoie la partie `n` (8 Mo, numérotées à partir de 0, la dernière plus courte), `GET /blobs/uploads/{id}` liste les parties déjà reçues et
`POST /blobs/uploads/{id}/complete` assemble et vérifie le fichier. Après une interruption, l'agent demande quelles parties sont présentes et envoie
les autres.

## Isolation {#isolation}

Chaque utilisateur dispose de sa propre zone, nommée d'après un HMAC de l'identifiant de l'utilisateur calculé avec un secret du stockage (`v1/owner-key`) : ni le nom
de l'utilisateur ni son identifiant n'apparaissent sur le disque. Toutes les recherches portent sur la zone de l'appelant : le serveur ne révèle jamais si un autre utilisateur
détient un contenu donné (pas d'oracle de hachage), de sorte que le même fichier de deux utilisateurs est envoyé et stocké deux fois. Une session, un envoi ou un dossier d'un
autre utilisateur renvoie `404`. Placez le stockage sur un volume chiffré : il contient le même code source que les index.

## Un seul appareil par dossier {#takeover}

Un dossier n'est synchronisé que par un appareil à la fois. Un autre appareil du même propriétaire reçoit `409 source-taken-over` jusqu'à ce qu'il appelle
`POST /sources/{sourceId}/takeover` : il synchronise alors le dossier, la session ouverte de l'appareil précédent est annulée et l'appareil précédent
reçoit désormais `409 source-taken-over`. La reprise est consignée dans le journal d'audit sous `agent.source-taken-over`.

## Dossiers {#folders}

| Requête | Ce que fait le serveur |
|---|---|
| `POST /sources` avec `rootId` (l'identifiant stable que l'agent attribue au dossier local), `displayName` et, en option, `gitRemote`, `projectName` et `existingProjectId` | Crée un projet personnel (identifiant `u-` aléatoire, sa propre base de connaissances : SQLite par défaut, également sous PostgreSQL) contenant le dossier, ou ajoute le dossier à `existingProjectId`, qui doit être un projet personnel du même propriétaire (`404` sinon). Répond `201` avec le dossier, ou `200` si l'appareil a déjà enregistré ce `rootId` (un dossier arrêté reprend sa synchronisation). Au-delà du nombre de dossiers autorisé par la stratégie, la réponse est `409 limit`. |
| `GET /sources` | Les dossiers synchronisés du propriétaire, avec leur projet, leur état, leur génération courante et leur type (code, documents ou mixte, détecté lors de la première validation). |
| `DELETE /sources/{sourceId}` | L'appareil cesse de synchroniser le dossier ; seul l'appareil qui le synchronise peut le faire (`409 source-taken-over` sinon). La copie sur le serveur est **conservée** et son propriétaire peut toujours y rechercher. Avec `?deleteProject=true`, l'index du dossier, ses manifestes et le contenu qu'il était seul à utiliser sont supprimés, ainsi que tout le projet personnel s'il s'agissait de son dernier dossier. |
| `GET /sources/{sourceId}/status` | L'état de synchronisation du dossier et sa dernière exécution d'indexation : `runState` (`queued`, `running`, `succeeded`, `failed`, …), `runFinishedAt`, `filesIndexed` et `diagnosticCount`. |

L'agent n'envoie que le nom d'affichage du dossier et une adresse de dépôt Git distant nettoyée, jamais un chemin local. Le dossier est enregistré comme
dossier source avec le mode Git `ClientSync` et sans chemin sur le serveur ; ni le tableau de bord ni l'API ne peuvent lui ajouter un chemin sur le serveur,
un lien ou un changement de stockage.

## Indexation {#indexing}

Une validation déclenche `ClientSourceCommitted`. Après un délai d'anti-rebond (les secondes de la stratégie, 60 par défaut ; plusieurs validations pendant ce délai ne
lancent qu'une exécution), le projet est mis en file d'attente avec le déclencheur `ClientSync` dans sa propre **voie personnelle** du coordinateur d'indexation : les
exécutions personnelles ne prennent jamais la place des projets de l'entreprise, au plus le nombre d'exécutions fixé par la stratégie tournent en même temps (1 par défaut),
et chacune est limitée au pourcentage de CPU de la stratégie (50 par défaut). Le connecteur `client-sync` lit la génération validée dans le stockage de contenu, jamais
sur le disque de l'agent ; la génération reste épinglée jusqu'à la fin de l'exécution, si bien que le nettoyage nocturne ne la supprime pas.

L'indexation est incrémentielle : le hachage du contenu sert de jeton de modification, si bien qu'un fichier inchangé est ignoré, qu'un fichier modifié est réindexé seul,
qu'un fichier renommé conserve ses fragments et qu'un fichier retiré du manifeste quitte l'index. Un manifeste manquant fait échouer l'exécution et conserve l'index
précédent. La recherche, les documents, le chat IA et MCP ne renvoient un projet personnel qu'à son propriétaire ([Projets
personnels](../administration/users-and-access#personal-projects)).

## Quotas et contre-pression {#quotas-and-backpressure}

| Réponse | Cas |
|---|---|
| `507 quota-exceeded` | Le contenu manquant d'une session (ou d'un envoi) dépasserait le quota du propriétaire (octets non compressés ; celui de la stratégie, 5 Go par défaut, ou une dérogation propre à l'utilisateur). La session est annulée et le dossier marqué `quota-exceeded` jusqu'à ce qu'une synchronisation tienne de nouveau dans le quota. |
| `507 insufficient-storage` | Le stockage du contenu laisserait moins de `ContextIndex:ClientAgents:MinimumFreeSpaceMb` d'espace libre sur le volume du stockage. |
| `503 server-busy` | Une nouvelle session alors que l'espace libre du volume est déjà inférieur à cette réserve (avec `Retry-After`). |
| `429 server-busy` | Plus de `ContextIndex:ClientAgents:MaxConcurrentUploads` envois simultanés (avec `Retry-After`). |
| `413 too-large` | Une requête ou un fichier qui dépasse sa limite (la taille maximale de fichier de la stratégie, 50 Mo par défaut). |

Chaque refus est une réponse de détails du problème avec un `code` (`ClientAgentErrorCodes`) et, lorsque c'est utile, `missing` et `Retry-After`.

## Inscription dans le navigateur {#browser-connect}

Outre `POST /enroll` avec un code à usage unique, un agent peut s'inscrire par l'intermédiaire du navigateur (sur le modèle de l'OAuth device authorization grant) :

| Étape | Requête | Ce que fait le serveur |
|---|---|---|
| 1. Démarrer | `POST /connect` (anonyme, limité en débit par adresse) avec le nom de l'appareil, la plateforme et la version de l'agent | Enregistre la demande avec les hachages d'un secret d'interrogation (`deviceCode`) et d'un code utilisateur court (`XXXX-XXXX`), et renvoie les deux avec la page d'approbation (`/account/agent/connect?code=…`), l'expiration et l'intervalle d'interrogation. |
| 2. Approuver | L'utilisateur ouvre la page dans une session de navigateur connectée et approuve ou refuse | Vérifie la stratégie, l'autorisation de l'utilisateur et la limite d'appareils ; une seule décision par demande. |
| 3. Interroger | `POST /connect/poll` avec le `deviceCode` | `pending`, `slow-down` (interrogation trop précoce : l'intervalle augmente de 5 secondes), `denied` ou `expired` ; après l'approbation, la première interrogation reçoit `approved` avec le jeton d'appareil, une seule fois, et chaque interrogation suivante `expired`. |

La demande vit aussi longtemps qu'un code d'inscription (minutes de la stratégie). Le jeton est créé lors de la remise, jamais enregistré dans la demande.

## Audit et utilisation {#audit-and-usage}

Chaque session est consignée dans le journal d'audit avec des totaux, jamais avec des chemins : `agent.sync-started`, `agent.sync-committed` (génération, fichiers, octets, fichiers ajoutés,
modifiés, supprimés et renommés, octets envoyés), `agent.sync-rejected` et `agent.sync-aborted`. L'ajout et le retrait d'un dossier sont consignés
dans le journal d'audit sous `agent.source-added` et `agent.source-removed`, avec des identifiants uniquement. Le transfert de contenu au sein d'une session
(manifestes, paquets, parties) n'est pas audité élément par élément. L'utilisation est comptabilisée sous `agent.sync.full`, `agent.sync.delta`, `agent.sync.conflict`,
`agent.sync.rejected.quota`, `agent.sync.rejected.policy`, `agent.source.taken-over`, `agent.source.added` et `agent.source.removed`.

## Nettoyage {#cleanup}

La maintenance nocturne fait expirer les sessions restées sans activité pendant une journée (ce qui libère leur espace réservé) et nettoie chaque zone : données de préparation
et envois inachevés de plus d'une journée, générations antérieures à la génération courante, sauf si une exécution d'indexation les lit encore, et contenu qu'aucun
manifeste n'utilise plus, une fois qu'il a plus de 48 heures. Lorsque le manifeste courant ou un contenu qu'il référence est manquant (par exemple après
la restauration d'une sauvegarde plus ancienne), le dossier est marqué `resync-required` et la prochaine synchronisation complète de l'agent envoie ce qui manque. La suppression
d'un projet personnel supprime les manifestes de ses dossiers et le contenu qu'eux seuls utilisaient. Le nettoyage est consigné dans le journal d'audit sous `agent.blobs-collected`.

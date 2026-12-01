---
title: "SQLite (base de données par défaut)"
description: "La base de données intégrée : emplacement des fichiers, croissance de leur taille, sauvegardes pendant le fonctionnement de ContextIndex et choix du moment pour transférer un projet ou toute l'installation vers PostgreSQL."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

SQLite est la base de données par défaut de ContextIndex. Elle est intégrée : rien à installer, rien à configurer, aucun mot de passe. Chaque installation
l'utilise au départ, sauf si vous choisissez PostgreSQL lors de la [configuration au premier démarrage](../getting-started/first-run-setup).

## Les fichiers {#the-files}

Tous les fichiers SQLite se trouvent dans le [répertoire de données](../administration/data-directory) :

| Fichier | Contenu |
|---|---|
| `contextindex.db` | La **base de données de gestion** : utilisateurs, rôles, autorisations, clés d'API, paramètres, projets et dossiers, exécutions d'indexation, notifications, supervision, journal d'audit |
| `contextindex.db-wal`, `contextindex.db-shm` | Le journal d'écriture anticipée de SQLite et son index. Ils font partie de la base de données : ne les supprimez jamais pendant le fonctionnement de ContextIndex. |
| `projects/<project-id>-<hash>.db` | Une **base de connaissances par projet** : documents, fragments, vecteurs, entités et relations (chacune avec ses propres fichiers `-wal` et `-shm`) |
| `projects/backups/` | Une copie de la base de données d'un projet avant la mise à niveau de son schéma |
| `backups/` | Les sauvegardes créées par `contextindex backup` et avant chaque mise à niveau de la base de données de gestion |
| `contextindex.db.schema.lock` | Présent pendant qu'un processus met à niveau le schéma |

Le dossier des bases de données des projets peut être déplacé avec `ContextIndex:Storage:SqliteDirectory` (variable d'environnement
`ContextIndex__Storage__SqliteDirectory`), par exemple vers un disque plus rapide ou de plus grande capacité.

## Utilisation de SQLite {#how-sqlite-is-used}

| Fonctionnalité | Avec SQLite |
|---|---|
| Recherche par mots-clés | Index plein texte FTS5 (BM25), prenant en compte les identifiants |
| Recherche sémantique | Recherche exacte sur tous les vecteurs du projet, en mémoire, avec des instructions SIMD |
| Accès concurrents | Mode WAL : plusieurs lecteurs, un seul processus d'écriture par fichier. Les différents projets sont indexés en parallèle, car chacun possède son propre fichier. |
| Vecteurs en mémoire | Chargés lors de la première recherche sémantique d'un projet ou par le préchargement au démarrage (`ContextIndex:Search:WarmUp`), au format int8 (environ un quart de leur taille au format float : ≈ 90 Mo pour 117 000 vecteurs de 768 dimensions). Libérés après 15 minutes sans recherche sémantique (`ContextIndex:Storage:VectorCacheIdleMinutes`), ou après une minute en cas de pression mémoire. |

La première recherche sémantique après un démarrage charge le modèle d'embedding et les vecteurs du projet : quelques secondes pour un projet volumineux ; la
page de recherche s'affiche immédiatement et indique que la recherche est en cours. L'hôte web prépare les deux en arrière-plan dès son démarrage,
lorsque la machine dispose de suffisamment de mémoire libre (`ContextIndex:Search:WarmUp`, valeur par défaut `Auto` ; `Keyword` les maintient hors de la mémoire jusqu'à la
première recherche sémantique, `Off` désactive le préchargement ; consultez la [référence de configuration](../administration/configuration-reference#search)). La première recherche sémantique après une exécution d'indexation reconstruit un cache
de filtres (environ 0,1 s sur un index volumineux).

## Croissance de la taille {#how-large-it-grows}

La taille dépend des sources et du modèle d'embedding (plus de dimensions, plus d'octets par fragment). Mesures effectuées :

| Projet | Documents | Fragments | Vecteurs | Base de données |
|---|---|---|---|---|
| dotnet/efcore | 5 530 | 72 340 | 384 dimensions (multilingual-e5-small) | 853 Mo |
| Un dépôt volumineux aux contenus variés | 16 000 | 117 000 | 768 dimensions (EmbeddingGemma) | 1,4 Go |

Prévoyez suffisamment d'espace libre pour au moins une copie supplémentaire des bases de données : la mise à niveau d'une base SQLite ne s'exécute qu'après une sauvegarde vérifiée, et
elle est refusée lorsque le disque est trop plein (le message indique l'espace nécessaire).

## Quand passer à PostgreSQL {#when-to-use-postgresql-instead}

SQLite convient à une utilisation sur une seule machine et aux projets de petite et moyenne taille. ContextIndex recommande PostgreSQL avec pgvector lorsqu'un
projet dépasse **50 000 fragments** ou que le fichier de sa base de données dépasse **1 Go** :

- la page du projet affiche <span class="ci-ui" data-key="LargeSqliteHintTitle">Projet volumineux sur SQLite</span> : <span class="ci-ui">Ce projet compte … fragments dans une base SQLite de …. Pour des projets de cette taille, PostgreSQL avec pgvector est recommandé : les vecteurs restent dans la base avec un index HNSW au lieu d'être chargés en mémoire pour la recherche sémantique.</span>
- les administrateurs reçoivent une notification unique, <span class="ci-ui">Le projet … est volumineux pour SQLite</span>.

Les seuils sont `ContextIndex:Storage:LargeSqliteProjectChunks` (valeur par défaut `50000`) et `LargeSqliteProjectSizeMb` (valeur par défaut `1024` ; `0`
désactive la recommandation).

Autres raisons de choisir PostgreSQL : un serveur d'équipe avec de nombreux utilisateurs simultanés, plusieurs hôtes web, des sauvegardes centralisées d'un serveur de bases de données.
Le débit de SQLite est limité par le processeur : le calcul exact des scores vectoriels parcourt chaque vecteur du modèle (≈ 5 ms par requête pour 72 000
vecteurs), et FTS5 classe chaque fragment correspondant à un terme courant. Mesures effectuées sur l'index efcore : environ 446 requêtes par seconde avec
20 utilisateurs simultanés (95e percentile à 103 ms).

### Transférer un projet {#move-one-project}

Sur la page du projet, le panneau <span class="ci-ui" data-key="KnowledgeDatabase">Base de connaissances</span> propose <span class="ci-ui" data-key="ChangeDatabase">Changer de base de données</span> :
<span class="ci-ui" data-key="ChangeDatabaseHint">Déplace les connaissances du projet vers une nouvelle base de données. La base de données actuelle reste utilisée jusqu'à la validation de la nouvelle, et est conservée ensuite.</span> Deux méthodes :

| Méthode | Fonctionnement |
|---|---|
| <span class="ci-ui" data-key="MethodCopy">Migrer les données existantes</span> | Copie les documents, fragments, faits, relations, l'état des analyseurs et les vecteurs ; les identifiants sont conservés dans la nouvelle base de données. |
| <span class="ci-ui" data-key="MethodReindex">Réindexer depuis les sources</span> | Reconstruit l'ensemble à partir des dossiers sources. Les connaissances que les sources actuelles ne permettent pas de reproduire ne sont pas transférées. |

Un serveur PostgreSQL doit d'abord être enregistré sous Administration → Connexions aux bases de données ([PostgreSQL avec pgvector](./postgresql)).

### Transférer la base de données de gestion {#move-the-management-database}

La base de données de gestion est choisie une seule fois, lors de la configuration au premier démarrage. Elle peut être changée ultérieurement sous Administration → Base de données, mais il
ne s'agit **pas d'une migration** : ContextIndex démarre alors avec une base de données de gestion **vide** (les utilisateurs, paramètres et projets ne sont pas copiés),
et tous les projets doivent être ajoutés et indexés à nouveau. Faites ce choix dès le début.

## Sauvegardes pendant le fonctionnement de ContextIndex {#backups-while-contextindex-runs}

Ne copiez pas les fichiers `.db` pendant le fonctionnement de ContextIndex : sans le fichier WAL, la copie peut être incomplète ou endommagée. Utilisez la sauvegarde intégrée,
qui crée une copie cohérente d'une base de données en cours d'utilisation (`VACUUM INTO`) et la vérifie :

```bash
contextindex backup
```

Elle copie la base de données de gestion, chaque base de données de projet SQLite, le trousseau de clés et `database.json`. Consultez
[Sauvegarde et restauration](./backup-and-restore).

## Problèmes {#problems}

| Message ou symptôme | Cause | Solution |
|---|---|---|
| `SQLite Error 13: 'database or disk is full'` dans un diagnostic d'indexation | Le disque contenant le répertoire de données est plein. | Libérez de l'espace ou déplacez les bases de données des projets (`Storage:SqliteDirectory`). Supprimez les anciennes sauvegardes dans `backups/` et `projects/backups/` (elles ne sont jamais supprimées automatiquement). |
| `SQLite Error 5: 'database is locked'` | Un autre programme maintient le fichier ouvert, par exemple un outil de sauvegarde, un antivirus ou un client de synchronisation (OneDrive, Dropbox) qui intervient sur le répertoire de données. | Excluez le répertoire de données des clients de synchronisation et des analyses en temps réel ; n'ouvrez pas les fichiers avec d'autres outils pendant le fonctionnement de ContextIndex. |
| Recherches lentes sur un lecteur réseau | SQLite est lent sur les systèmes de fichiers réseau et son verrouillage n'est pas fiable. | Conservez le répertoire de données sur un disque local. |
| La première recherche sémantique prend plusieurs secondes | Le modèle et les vecteurs sont chargés à la demande. | Ce délai est normal une fois par démarrage (et après la période d'inactivité). Pour les projets très volumineux, utilisez PostgreSQL. |

## Pages connexes {#related-pages}

- [PostgreSQL avec pgvector](./postgresql)
- [Sauvegarde et restauration](./backup-and-restore)
- [Le répertoire de données](../administration/data-directory)
- [Base de données](../administration/database) et [Connexions aux bases de données](../administration/database-connections)

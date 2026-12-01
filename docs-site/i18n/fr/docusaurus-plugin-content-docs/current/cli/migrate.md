---
title: "contextindex migrate"
description: "Affichez et appliquez les migrations de schéma de la base de données de gestion et des bases de données de projet : état, sauvegarde avant mise à niveau, --confirm-backup pour PostgreSQL et tous les messages."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

`contextindex migrate` est la commande explicite de mise à niveau destinée à l'administrateur. Elle met la **base de données de gestion** et chaque
**base de données de projet** active au schéma de cette version de ContextIndex. `contextindex migrate status` affiche uniquement l'état, sans rien modifier.

```text
contextindex migrate status
contextindex migrate [--confirm-backup] [--skip-backup]
```

| Option | Effet |
|---|---|
| `status` (ou `--status`) | Affiche l'état du schéma ; ne modifie rien. |
| `--confirm-backup` | PostgreSQL : vous confirmez que la base de données de gestion et chaque base de données de projet PostgreSQL ont été sauvegardées (`pg_dump -Fc`). Obligatoire pour mettre à niveau une base de données PostgreSQL existante. |
| `--skip-backup` | SQLite : met à niveau la base de données de gestion **sans** la sauvegarde vérifiée préalable à la mise à niveau. Déconseillé. |

## Qui modifie le schéma {#who-changes-the-schema}

Seuls deux processus peuvent modifier un schéma : l'**application web** (selon `ContextIndex:Database:Migrations:AutomaticUpgrade`) et
**`contextindex migrate`**.

| Processus | Nouvelle base de données vide | Base de données existante, schéma plus ancien | Base de données d'une version plus récente |
|---|---|---|---|
| Application web, `AutomaticUpgrade=Safe` (par défaut) | créée | SQLite : mise à niveau après une sauvegarde vérifiée. PostgreSQL : refusée avec des instructions | refusée |
| Application web, `AutomaticUpgrade=Always` | créée | mise à niveau ; PostgreSQL sans sauvegarde par ContextIndex (consigné dans les journaux) | refusée |
| Application web, `AutomaticUpgrade=Never` | refusée | refusée | refusée |
| `contextindex migrate` | créée | SQLite : mise à niveau après une sauvegarde vérifiée (`--skip-backup` pour l'omettre). PostgreSQL : nécessite `--confirm-backup` | refusée |
| Autres commandes CLI | créée | refusée : exécutez `contextindex migrate` | refusée |
| `contextindex mcp` | refusée | refusée | refusée |

Utilisez `migrate` lorsque l'application web ne peut pas effectuer elle-même la mise à niveau : PostgreSQL avec la valeur par défaut `Safe`, installations avec
`AutomaticUpgrade=Never` et déploiements centraux où la migration s'exécute une seule fois, dans une étape distincte, avant le démarrage des nouveaux hôtes web.

## migrate status {#migrate-status}

```text
ContextIndex 0.9.0
Management database (Sqlite): up to date
  applied migrations: 20, latest known: 20261122170304_UsageBuckets
Project databases: 1 active, knowledge schema version of this build: 1
```

| Ligne | Signification |
|---|---|
| `Management database (<provider>): …` | `up to date`, `upgrade required`, `new (not initialized)` ou `NEWER than this version`. |
| `applied migrations: n, latest known: <id>` | Nombre de migrations présentes dans la base de données et migration la plus récente connue de cette version. |
| `pending: …` | Migrations que cette version appliquerait. |
| `unknown (from a newer version): …` | Migrations appliquées par une version plus récente de ContextIndex. Cette version refuse la base de données. |
| `Project databases: n active, knowledge schema version of this build: v` | Affichée lorsque la base de données de gestion est à jour. En dessous figurent toutes les bases de données de projet dont la version enregistrée du schéma de connaissances diffère : `<project> (<provider>): recorded schema version <v>`. |

Code de sortie : `0`, ou **`2`** lorsque la base de données provient d'une version plus récente, afin qu'un script de déploiement puisse s'arrêter avant de démarrer une ancienne
version sur une nouvelle base de données.

## migrate {#migrate}

Déroulement d'une exécution :

1. **Vérifie** le schéma : migrations appliquées, en attente et inconnues. Les migrations inconnues arrêtent l'exécution : aucune rétrogradation n'est jamais tentée.
2. Acquiert le **verrou de schéma** : pour SQLite, un fichier de verrouillage exclusif `<database file>.schema.lock` ; pour PostgreSQL, un verrou consultatif de session. Si un autre
   processus modifie le schéma au même moment, la commande attend qu'il termine, pendant au plus `ContextIndex:Database:Migrations:LockTimeoutSeconds`
   (valeur par défaut : `120`) ; le schéma est alors généralement à jour et il ne reste rien à faire.
3. **SQLite : crée une sauvegarde vérifiée** de la base de données de gestion, de `keys/` et de `database.json` dans
   `<backups>/<timestamp>-pre-upgrade-<version>/`, sauf si `--skip-backup` est utilisé. Sans sauvegarde vérifiée, la mise à niveau ne s'exécute pas (y compris
   lorsque le disque est trop plein ; le message indique l'espace nécessaire). **PostgreSQL** nécessite à la place `--confirm-backup`.
4. Supprime un **verrou de migration EF Core résiduel** laissé par une mise à niveau interrompue (sans risque, car l'étape 2 garantit qu'aucune autre
   migration n'est en cours).
5. **Applique les migrations**, chacune dans sa propre transaction, et vérifie le résultat.
6. **Bases de données de projet** : vérifie chaque base de données de projet active et met à niveau celles dont le schéma de connaissances est plus ancien (fichiers SQLite
   après une copie vérifiée dans `<data>/projects/backups/`, bases de données PostgreSQL uniquement avec `--confirm-backup`). Chaque mise à niveau s'exécute dans une seule
   transaction sous verrou.

Sortie :

```text
Verified backup: /srv/contextindex/backups/20261122T211956Z-pre-upgrade-0.9.0
Applied 2 migration(s): 20261122005153_SearchQualityDays, 20261122170304_UsageBuckets
All project databases are at knowledge schema version 4.
```

ou, lorsqu'aucune migration n'est en attente, <span class="ci-msg">The management database is up to date.</span> Les avertissements sont écrits sur stderr sous la forme
`warning: …`, par exemple <span class="ci-msg">warning: The pre-upgrade backup was skipped (--skip-backup).</span>,
<span class="ci-msg">warning: ContextIndex did not back up the PostgreSQL database before upgrading it (backup confirmed by the
operator).</span> et <span class="ci-msg">warning: Removed a stale EF Core migration lock left behind by an interrupted
upgrade.</span>

Codes de sortie : `0` lorsque tout est à jour ; `1` lorsqu'une base de données de projet n'a pas pu être vérifiée ou mise à niveau ; `2` lorsque la base de données de gestion
a été refusée ou n'a pas pu être mise à niveau.

## Messages {#messages}

| Message | Cause | Solution |
|---|---|---|
| <span class="ci-msg">error: Pending migrations: &lt;list&gt;. ContextIndex cannot back up PostgreSQL databases. Back up the management database and the project databases (pg_dump -Fc), then repeat with --confirm-backup.</span> | Mise à niveau PostgreSQL sans `--confirm-backup`. | Sauvegardez chaque base de données, puis exécutez `contextindex migrate --confirm-backup`. |
| <span class="ci-msg">error: The management database was upgraded by a newer ContextIndex version: it contains migrations this version (&lt;version&gt;) does not know (&lt;list&gt;). Downgrading is not supported. Install the newer version again, or restore the backup made before the upgrade (see docs/UPGRADING.md, 'Rollback').</span> | Une version plus ancienne s'exécute sur une base de données migrée. | Utilisez la version plus récente ou restaurez la sauvegarde effectuée avant la mise à niveau ([Sauvegarde et restauration](../installation/backup-and-restore.md)). |
| <span class="ci-msg">error: The configured database contains tables but no ContextIndex migration history. Use an empty database or the database of a ContextIndex installation.</span> | La connexion pointe vers la base de données d'une autre application. | Vérifiez `ContextIndex__Database__ConnectionString`. |
| <span class="ci-msg">error: Not enough free disk space for the backup in &lt;dir&gt;: &lt;n&gt; MB needed, &lt;m&gt; MB available. Free space or set ContextIndex:Database:Migrations:BackupDirectory.</span> | L'espace disponible est insuffisant pour la sauvegarde SQLite. | Libérez de l'espace ou faites pointer `ContextIndex__Database__Migrations__BackupDirectory` vers un autre disque. |
| <span class="ci-msg">error: project '&lt;id&gt;' (&lt;provider&gt;): &lt;reason&gt;</span> et <span class="ci-msg">&lt;n&gt; project database(s) could not be checked or upgraded; the projects stay unavailable until this is fixed.</span> | Une base de données de projet est inaccessible, provient d'une version plus récente, est endommagée ou utilise PostgreSQL sans `--confirm-backup`. | Corrigez la cause (connexion, confirmation de sauvegarde) et exécutez à nouveau `migrate`. Les autres projets fonctionnent. |

## Procédures courantes {#typical-procedures}

**SQLite, installation directe.** L'application web effectue elle-même la mise à niveau à son démarrage. Pour l'effectuer au préalable, arrêtez l'application web, puis :

```bash
contextindex migrate status
contextindex migrate
```

**PostgreSQL.** Arrêtez tous les processus ContextIndex, sauvegardez la base de données de gestion et chaque base de données de projet, puis exécutez la commande migrate de la nouvelle
version :

```bash
pg_dump -Fc -f contextindex.dump contextindex
pg_dump -Fc -f ci_orders_3f2a9c1b07.dump ci_orders_3f2a9c1b07      # every project database
contextindex backup --management-only                               # keys/ and database.json
contextindex migrate --confirm-backup
```

**Docker avec PostgreSQL** (la CLI de l'image, avec la nouvelle image) :

```bash
docker compose -f compose.release.yaml -f compose.release.postgres.yaml run --rm --entrypoint contextindex contextindex migrate --confirm-backup
```

**Déploiements centraux** : exécutez `contextindex migrate --confirm-backup` une seule fois, dans une étape distincte (une tâche Kubernetes, une étape de déploiement
avec la nouvelle image), et définissez `ContextIndex__Database__Migrations__AutomaticUpgrade=Never` sur les hôtes web, afin qu'aucune instance
ne modifie le schéma pendant une mise à jour progressive.

Les procédures complètes, le retour à une version antérieure et les règles applicables aux mises à niveau interrompues figurent dans [Mise à niveau](../installation/upgrading.md).

:::warning[Le retour à une version antérieure n'annule pas les migrations]

Une version plus ancienne refuse une base de données migrée. Pour revenir en arrière, restaurez la sauvegarde effectuée avant la mise à niveau, puis démarrez l'ancienne
version.

:::

## Pages connexes {#related-pages}

- [Mise à niveau](../installation/upgrading.md) et [Sauvegarde et restauration](../installation/backup-and-restore.md).
- [contextindex backup](./backup.md).
- [Migrations de base de données](../developer-guide/database-migrations.md) : ajout d'une migration (pour les contributeurs).
- [Référence de la CLI](./index.md#schema-rules) : les règles de schéma des autres commandes.

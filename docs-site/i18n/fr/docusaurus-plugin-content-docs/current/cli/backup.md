---
title: "contextindex backup"
description: "Sauvegardes en ligne vérifiées des bases de données SQLite, du trousseau de clés et de database.json, manifeste et vérification d'une sauvegarde avec backup verify."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

`contextindex backup` crée une **copie vérifiée et cohérente** des éléments dont ContextIndex a besoin pour restaurer une installation : la base de données de gestion SQLite,
les bases de données de projet SQLite, le trousseau de clés Data Protection et `database.json`. `contextindex backup verify`
permet de vérifier cette sauvegarde ultérieurement.

```text
contextindex backup [--output <dir>] [--management-only]
contextindex backup verify <backup-directory>
```

| Option | Valeur par défaut | Effet |
|---|---|---|
| `--output <dir>` | `ContextIndex:Database:Migrations:BackupDirectory`, sinon `<data>/backups` | Le dossier dans lequel le dossier de sauvegarde est créé. |
| `--management-only` | désactivé | Exclut les bases de données de projet SQLite (`<data>/projects/*.db`). La base de données de gestion, `keys/` et `database.json` sont tout de même copiés. |

L'application web peut continuer à fonctionner : les bases de données sont copiées en ligne avec la commande `VACUUM INTO` de SQLite, qui écrit un instantané cohérent.

## Contenu d'une sauvegarde {#what-is-in-a-backup}

Un dossier `<timestamp>-manual` (par exemple `20261122T211956Z-manual` ; une deuxième sauvegarde au cours de la même seconde reçoit le suffixe `-2`) contenant :

| Chemin | Contenu |
|---|---|
| `management/contextindex.db` | La base de données de gestion SQLite (utilisateurs, autorisations, projets, paramètres, audit, …). Absente avec PostgreSQL. |
| `projects/*.db` | Les bases de données de projet SQLite (absentes avec `--management-only`). |
| `keys/` | Le trousseau de clés Data Protection. Il déchiffre `database.json`, les mots de passe des connecteurs et les clés de signature OAuth. |
| `database.json` | La sélection de base de données enregistrée, si elle existe. |
| `manifest.json` | La version du format, la date et l'heure, la version du produit, le motif (`manual`), le fournisseur, l'inclusion ou non de la base de données de gestion, les migrations appliquées et chaque fichier avec son SHA-256 et sa taille. Également les notes. |

Ne sont pas inclus : les modèles, les plugins, les miroirs Git et les rapports (qui peuvent être téléchargés à nouveau ou reproduits), les journaux (`<data>/logs`), ainsi que les **bases de données PostgreSQL**.

Création de la sauvegarde : elle est écrite dans `<name>.partial`, avec un accès limité à l'utilisateur actuel, puis renommée uniquement après vérification de chaque copie
(`PRAGMA integrity_check` et correspondance de l'historique des migrations de la copie avec celui de la base de données). Une sauvegarde interrompue ne peut donc
jamais être confondue avec une sauvegarde complète. L'espace libre est vérifié avant le démarrage.

Sortie :

```text
Backup created and verified: /srv/contextindex/backups/20261122T211956Z-manual
  3 file(s); management database included: yes; SQLite project databases: 1
The backup contains the Data Protection key ring (secrets): store it as securely as the data directory.
```

Les notes du manifeste suivent sous forme de lignes `note: …` :

| Note | Condition |
|---|---|
| <span class="ci-msg">note: The PostgreSQL management database and PostgreSQL project databases are NOT included. Back them up with pg_dump.</span> | La base de données de gestion utilise PostgreSQL. |
| <span class="ci-msg">note: No key ring (keys/) existed.</span> | Le dossier `keys/` n'existait pas encore. |

:::danger[Une sauvegarde est aussi sensible que le répertoire de données]

Le trousseau de clés déchiffre les secrets enregistrés. Protégez les sauvegardes autant que le répertoire de données lui-même et conservez-les toujours avec les copies
des bases de données : une base de données sans le dossier `keys/` correspondant ne permet pas de déchiffrer `database.json`, les mots de passe des connecteurs ou les clés OAuth. Les sauvegardes ne sont
jamais supprimées automatiquement ; supprimez vous-même les anciennes (`<data>/backups`, `<data>/projects/backups`).

:::

### Avec PostgreSQL {#with-postgresql}

ContextIndex ne peut pas sauvegarder PostgreSQL lui-même. Utilisez `pg_dump` (ou les sauvegardes et la restauration à un instant donné de votre plateforme) pour la
base de données de gestion et chaque base de données de projet, puis exécutez `contextindex backup --management-only` pour `keys/` et `database.json` :

```bash
pg_dump -Fc -f contextindex.dump contextindex
contextindex backup --management-only
```

## backup verify {#backup-verify}

Vérifie une sauvegarde par rapport à son manifeste : chaque fichier est présent et possède le SHA-256 enregistré, chaque copie SQLite passe le contrôle
d'intégrité et la copie de la base de données de gestion possède l'historique des migrations enregistré dans le manifeste. Cette commande fonctionne avec la version qui a créé la
sauvegarde et les versions ultérieures, ce qui vous permet de vérifier une sauvegarde avant de la restaurer.

```text
Backup verified: 3 file(s), created 2026-11-22 21:19:56Z by ContextIndex 0.9.0 (manual).
```

| Message | Code de sortie | Cause |
|---|---|---|
| <span class="ci-msg">error: Usage: contextindex backup verify &lt;backup-directory&gt;</span> | `2` | Aucun dossier indiqué. |
| <span class="ci-msg">error: &lt;dir&gt; is not a ContextIndex backup (no manifest.json).</span> | `2` | Mauvais dossier (indiquez le dossier de sauvegarde lui-même, et non `backups/`), ou dossier `.partial` incomplet. |
| <span class="ci-msg">error: The backup manifest is empty.</span> | `2` | Manifeste endommagé. |
| <span class="ci-msg">error: The backup is incomplete: &lt;file&gt; is missing.</span> | `2` | Un fichier a été supprimé. |
| <span class="ci-msg">error: &lt;file&gt; was modified after the backup was made.</span> | `2` | L'empreinte est différente. |
| <span class="ci-msg">error: The management database copy does not match the migration history recorded in the manifest.</span> | `2` | La copie de la base de données a été remplacée ou endommagée. |

## Erreurs de sauvegarde {#backup-errors}

| Message | Solution |
|---|---|
| <span class="ci-msg">error: Not enough free disk space for the backup in &lt;dir&gt;: &lt;n&gt; MB needed, &lt;m&gt; MB available. Free space or set ContextIndex:Database:Migrations:BackupDirectory.</span> | Libérez de l'espace ou utilisez `--output` pour choisir un autre disque. |
| <span class="ci-msg">error: The backup copy does not contain the same migration history as the database.</span> | La copie n'a pas pu être vérifiée ; rien n'a été conservé. Relancez la commande ; vérifiez le disque. |

## Exemples {#examples}

```bash
contextindex backup
contextindex backup --output /mnt/backup/contextindex
contextindex backup verify /mnt/backup/contextindex/20261122T211956Z-manual
```

PowerShell :

```powershell
contextindex backup --output E:\Backups\ContextIndex
contextindex backup verify E:\Backups\ContextIndex\20261122T211956Z-manual
```

Docker (la sauvegarde est placée dans le volume de données) :

```bash
docker compose -f compose.release.yaml exec contextindex contextindex backup
```

La restauration consiste à copier les fichiers après avoir arrêté tous les processus ; les étapes sont décrites dans [Sauvegarde et restauration](../installation/backup-and-restore.md).

## Pages connexes {#related-pages}

- [Sauvegarde et restauration](../installation/backup-and-restore.md) et [Mise à niveau](../installation/upgrading.md).
- [contextindex migrate](./migrate.md) : la sauvegarde automatique avant la mise à niveau.
- [Le répertoire de données](../administration/data-directory.md).

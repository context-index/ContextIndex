---
title: "Sauvegarde et restauration"
description: "Éléments à sauvegarder, contextindex backup et backup verify, dumps PostgreSQL, volumes Docker, sauvegardes planifiées et restauration sur la même machine ou sur une autre."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Les connaissances de ContextIndex peuvent toujours être reconstruites à partir des sources en relançant l'indexation. Ce qui ne peut pas être reconstruit, ce sont les **utilisateurs, autorisations,
clés d'API, paramètres, définitions de projets, journal d'audit** et les **clés** qui chiffrent les mots de passe. Sauvegardez-les.

## Éléments à sauvegarder {#what-to-back-up}

| Élément | Emplacement | Dans `contextindex backup` |
|---|---|---|
| Base de données de gestion (utilisateurs, autorisations, projets, paramètres, audit, …) | SQLite `<data>/contextindex.db`, ou une base de données PostgreSQL | SQLite : **oui**. PostgreSQL : **non**, utilisez `pg_dump` |
| Bases de connaissances des projets | SQLite `<data>/projects/*.db`, ou bases de données PostgreSQL `ci_<project>_<hash>` | SQLite : **oui**. PostgreSQL : **non** |
| Trousseau de clés | `<data>/keys/` | **oui**. Il déchiffre `database.json`, les mots de passe de bases de données enregistrés, les clés de signature OAuth et les cookies de connexion. |
| Sélection de la base de données | `<data>/database.json` (chaîne de connexion chiffrée) | **oui** |
| Modèles d'embedding et de chat | `<data>/models`, `<data>/chat-models` | non : ils peuvent être téléchargés à nouveau |
| Pièces jointes du chat | `<data>/chat-attachments` | non : copiez vous-même le dossier si vous devez les conserver |
| Plugins, miroirs Git, rapports | `<data>/plugins`, `git-mirrors`, `reports` | non : reproductibles |
| Données des plugins (horloge de licence et autres valeurs des plugins ; une seconde copie se trouve dans la base de données de gestion) | `<data>/plugin-data` | non |
| Journaux ([stockage des journaux](../administration/observability#local-log-store)) | `<data>/logs`, ou le dossier choisi sous Observabilité | non : copiez-les vous-même si vous devez les conserver |
| Le certificat PFX du trousseau de clés, si vous en avez configuré un (Linux, macOS) | À l'emplacement indiqué par `ContextIndex:DataProtection:CertificatePath` | non : conservez-le avec les sauvegardes |
| Votre configuration (variables d'environnement, `appsettings.json`, `.env`) | En dehors du répertoire de données | non |

:::danger[Conservez le trousseau de clés avec les bases de données]

Une sauvegarde sans le dossier `keys/` correspondant ne permet pas de déchiffrer `database.json`, les mots de passe de bases de données enregistrés ou les clés OAuth. Une sauvegarde
**avec** le trousseau de clés est aussi sensible que le répertoire de données lui-même : stockez-la sous forme chiffrée et avec un accès restreint. Les sauvegardes ne sont jamais
incluses dans les paquets de diagnostic.

:::

## `contextindex backup` {#contextindex-backup}

```bash
contextindex backup [--output <folder>] [--management-only]
```

Cette commande crée une **copie cohérente à chaud** : l'hôte web peut continuer à fonctionner. Les bases de données SQLite sont copiées avec `VACUUM INTO` (une copie propre d'une
base de données en cours d'utilisation), le trousseau de clés et `database.json` sont copiés, et chaque fichier est répertorié avec son SHA-256 et sa taille dans `manifest.json`,
ainsi que la version du produit, les migrations appliquées et des notes telles que *PostgreSQL databases are NOT included*. La sauvegarde est
écrite sous le nom `<name>.partial` et n'est renommée qu'après vérification.

```text
$ contextindex backup
Backup created and verified: /home/me/.local/share/contextindex/backups/20261122T081500Z-manual
  14 file(s); management database included: yes; SQLite project databases: 6
The backup contains the Data Protection key ring (secrets): store it as securely as the data directory.
```

| Option | Effet |
|---|---|
| `--output <folder>` | Emplacement où le dossier de sauvegarde est créé. Par défaut : `<data>/backups` (ou `ContextIndex:Database:Migrations:BackupDirectory`). |
| `--management-only` | Uniquement la base de données de gestion, le trousseau de clés et `database.json`, sans les bases de données des projets. Avec PostgreSQL : le trousseau de clés et `database.json`, avec une note indiquant que les données PostgreSQL ne sont pas incluses. |

Un dossier de sauvegarde se présente ainsi :

```text
20261122T081500Z-manual/
├── management/contextindex.db
├── projects/<project-id>-<hash>.db   (one per SQLite project database)
├── keys/
├── database.json                      (if present)
└── manifest.json
```

Les sauvegardes avant une mise à niveau sont effectuées automatiquement et portent le nom `<timestamp>-pre-upgrade-<version>`. Les sauvegardes ne sont **jamais supprimées
automatiquement** : supprimez vous-même les anciennes dans `<data>/backups` et `<data>/projects/backups`.

Exécutez la CLI avec le **même répertoire de données et le même compte** que l'hôte web (voir [Linux](./linux#3-install-as-a-server-systemd-system-service)
et [Windows](./windows#run-as-a-windows-service)) ; sinon, elle sauvegarde un autre répertoire de données, peut-être vide.

### Vérifier une sauvegarde {#verify-a-backup}

```bash
contextindex backup verify <backup-folder>
# Backup verified: 14 file(s), created 2026-11-22 08:15:00Z by ContextIndex <version> (manual).
```

Cette commande vérifie chaque empreinte, l'intégrité des fichiers SQLite et l'historique des migrations enregistré. Vérifiez les copies après les avoir déplacées vers
un autre support de stockage.

### Sauvegardes planifiées {#scheduled-backups}

**Linux (cron, sous le compte utilisateur du service) :**

```bash
# /etc/cron.d/contextindex-backup: every night at 02:30
30 2 * * * contextindex env ContextIndex__DataDirectory=/var/lib/contextindex /opt/contextindex/current/cli/contextindex backup --output /srv/backups/contextindex
```

**Windows (Planificateur de tâches, sous le compte utilisateur qui exécute ContextIndex) :**

```powershell
$cli = "$env:LOCALAPPDATA\Programs\ContextIndex\contextindex-<version>-win-x64\cli\contextindex.exe"
$action  = New-ScheduledTaskAction -Execute $cli -Argument 'backup --output C:\Backups\ContextIndex'
$trigger = New-ScheduledTaskTrigger -Daily -At 2:30am
Register-ScheduledTask -TaskName 'ContextIndex backup' -Action $action -Trigger $trigger
```

Supprimez les anciens dossiers de sauvegarde selon votre politique de rétention habituelle, et copiez-les sur une autre machine ou un autre support.

## PostgreSQL {#postgresql}

ContextIndex ne sauvegarde pas les bases de données PostgreSQL. Sauvegardez la base de données de gestion **et chaque base de données de projet** avec `pg_dump`, ou
utilisez les sauvegardes ou la restauration à un instant donné de votre plateforme :

```bash
# the databases of this installation
psql -U contextindex -d postgres -Atc "select datname from pg_database where datname = 'contextindex' or datname like 'ci_%'"
# one dump per database (custom format)
for db in $(psql -U contextindex -d postgres -Atc "select datname from pg_database where datname = 'contextindex' or datname like 'ci_%'"); do
  pg_dump -U contextindex -Fc -f "$db.dump" "$db"
done
# and the key ring and database.json of the data directory
contextindex backup --management-only
```

Les noms des bases de données des projets figurent également sous Administration → Connexions aux bases de données → Bases de données de projet.

## Docker {#docker}

**SQLite** (`compose.release.yaml`) : la sauvegarde est écrite dans le volume de données ; copiez-la à l'extérieur :

```bash
docker compose -f compose.release.yaml exec contextindex contextindex backup
docker compose -f compose.release.yaml cp contextindex:/data/backups ./contextindex-backups
```

**Surcouche PostgreSQL :** effectuez un dump des bases de données depuis le conteneur `postgres` (le superutilisateur est `postgres` sur les volumes créés avec les
fichiers actuels, `contextindex` sur les anciens), et sauvegardez le trousseau de clés du volume de données :

```bash
F="-f compose.release.yaml -f compose.release.postgres.yaml"
docker compose $F exec -T postgres pg_dump -U postgres -Fc contextindex > contextindex.dump    # and every ci_* database
docker compose $F exec contextindex contextindex backup --management-only
docker compose $F cp contextindex:/data/backups ./contextindex-backups
```

**Volumes complets** (par exemple avant une modification risquée), avec les conteneurs arrêtés :

```bash
docker compose -f compose.release.yaml stop
docker run --rm -v <project>_contextindex-data:/data -v "$PWD":/backup alpine tar -czf /backup/contextindex-data.tgz -C /data .
docker compose -f compose.release.yaml start
```

`docker volume ls` affiche les noms exacts des volumes (Compose leur ajoute comme préfixe le nom du projet, généralement le nom du dossier).

## Restauration {#restore}

### Sur la même machine (SQLite) {#on-the-same-machine-sqlite}

1. Arrêtez tous les processus ContextIndex (hôte web, CLI, serveurs MCP de vos agents de programmation).
2. Vérifiez la sauvegarde : `contextindex backup verify <backup-folder>`.
3. Recopiez les fichiers à leur emplacement d'origine et supprimez les anciens fichiers WAL :

   ```bash
   cp <backup-folder>/management/contextindex.db <data>/contextindex.db
   rm -f <data>/contextindex.db-wal <data>/contextindex.db-shm
   cp <backup-folder>/projects/*.db <data>/projects/          # remove their -wal and -shm files in <data>/projects as well
   cp -r <backup-folder>/keys/. <data>/keys/
   cp <backup-folder>/database.json <data>/                    # if present
   ```

4. Démarrez la **même version** que celle qui a créé la sauvegarde (ou une version plus récente ; une version plus ancienne refuse une base de données plus récente).

Les modifications effectuées après la sauvegarde sont perdues. Les projets qui ont changé depuis seront mis à jour lors de leur prochaine exécution d'indexation.

### PostgreSQL {#postgresql-restore}

Arrêtez tous les processus, puis restaurez chaque dump, par exemple :

```bash
pg_restore -U contextindex --clean --if-exists -d contextindex contextindex.dump
pg_restore -U contextindex --clean --if-exists -d ci_orders_3f2a9c1b07 ci_orders_3f2a9c1b07.dump
```

Pour une base de données qui n'existe plus, créez-la d'abord en attribuant sa propriété à l'utilisateur de provisionnement :
`createdb -U contextindex ci_orders_3f2a9c1b07` (pgvector provient de `template1`). Restaurez `keys/` et `database.json` depuis la
sauvegarde `--management-only` si nécessaire, puis démarrez ContextIndex.

### Sur une autre machine {#restore-on-another-machine}

1. Installez la même version de ContextIndex (ou une version plus récente).
2. Restaurez le répertoire de données comme ci-dessus, dans le répertoire de données de la nouvelle machine (ou définissez `ContextIndex__DataDirectory` sur le dossier
   restauré).
3. Restaurez votre configuration (variables d'environnement, `.env`) et, sous Linux et macOS, le certificat PFX du trousseau de clés.
4. Vérifiez les **dossiers sources** : leurs chemins sont enregistrés tels qu'ils étaient sur l'ancienne machine. Si les sources se trouvent désormais ailleurs, modifiez les
   chemins des dossiers dans les projets (administrateurs uniquement), puis lancez l'indexation.

:::warning[Windows : le trousseau de clés appartient au compte]

Sous Windows, le trousseau de clés est protégé par DPAPI pour le compte utilisateur qui exécute ContextIndex. Sur une autre machine ou sous un autre
compte, il ne peut pas être déchiffré : tous les utilisateurs doivent se reconnecter, et les mots de passe de bases de données enregistrés ainsi qu'un fichier `database.json` chiffré (une
base de données de gestion PostgreSQL choisie lors de la configuration) ne peuvent pas être lus. Saisissez alors à nouveau la connexion PostgreSQL (ou définissez-la par
configuration) et enregistrez à nouveau le mot de passe sous Connexions aux bases de données. Sous Linux et macOS, utilisez un certificat PFX
(`ContextIndex:DataProtection:CertificatePath`) pour rendre le trousseau de clés portable et chiffré.

:::

## Tester vos sauvegardes {#test-your-backups}

Restaurez de temps en temps une sauvegarde sur une machine de test (ou dans un répertoire de données temporaire avec `--data`) et connectez-vous. Une sauvegarde qui n'a
jamais été restaurée est un espoir, pas une sauvegarde.

```bash
contextindex info --data /tmp/ci-restore-test     # after copying a backup into /tmp/ci-restore-test
```

## Pages connexes {#related-pages}

- [Mise à niveau](./upgrading)
- [contextindex backup](../cli/backup)
- [Le répertoire de données](../administration/data-directory)
- [Désinstallation](./uninstall)

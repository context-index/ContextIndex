---
title: "Copia de seguridad y restauración"
description: "Qué incluir en las copias de seguridad, contextindex backup y backup verify, volcados de PostgreSQL, volúmenes de Docker, copias de seguridad programadas y restauración en el mismo equipo o en otro."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

El conocimiento de ContextIndex siempre se puede reconstruir a partir de los orígenes mediante una nueva indexación. Lo que no se puede reconstruir son los **usuarios, permisos,
claves de API, configuración, definiciones de proyectos, registro de auditoría** y las **claves** que cifran las contraseñas. Haga una copia de seguridad de estos datos.

## Qué incluir en las copias de seguridad {#what-to-back-up}

| Parte | Ubicación | En `contextindex backup` |
|---|---|---|
| Base de datos de gestión (usuarios, permisos, proyectos, configuración, auditoría, …) | SQLite `<data>/contextindex.db`, o una base de datos PostgreSQL | SQLite: **sí**. PostgreSQL: **no**, use `pg_dump` |
| Bases de datos de conocimiento de los proyectos | SQLite `<data>/projects/*.db`, o bases de datos PostgreSQL `ci_<project>_<hash>` | SQLite: **sí**. PostgreSQL: **no** |
| Anillo de claves | `<data>/keys/` | **sí**. Permite descifrar `database.json`, las contraseñas guardadas de las bases de datos, las claves de firma de OAuth y las cookies de inicio de sesión. |
| Selección de base de datos | `<data>/database.json` (cadena de conexión cifrada) | **sí** |
| Modelos de embeddings y de chat | `<data>/models`, `<data>/chat-models` | no: se pueden descargar de nuevo |
| Adjuntos del chat | `<data>/chat-attachments` | no: copie usted la carpeta si tiene que conservarlos |
| Plugins, réplicas de Git, informes | `<data>/plugins`, `git-mirrors`, `reports` | no: se pueden volver a generar |
| Datos de los plugins (reloj de licencia y otros valores de los plugins; hay una segunda copia en la base de datos de gestión) | `<data>/plugin-data` | no |
| Registros ([almacén de registros](../administration/observability#local-log-store)) | `<data>/logs`, o la carpeta elegida en Observabilidad | no: cópielos usted si debe conservarlos |
| El certificado PFX del anillo de claves, si ha configurado uno (Linux, macOS) | Donde apunte `ContextIndex:DataProtection:CertificatePath` | no: consérvelo junto con las copias de seguridad |
| Su configuración (variables de entorno, `appsettings.json`, `.env`) | Fuera del directorio de datos | no |

:::danger[Conserve el anillo de claves junto con las bases de datos]

Una copia de seguridad sin la carpeta `keys/` correspondiente no permite descifrar `database.json`, las contraseñas guardadas de las bases de datos ni las claves de OAuth. Una copia de seguridad
**con** el anillo de claves es tan sensible como el propio directorio de datos: guárdela cifrada y con acceso restringido. Las copias de seguridad nunca
forman parte de los paquetes de diagnóstico.

:::

## `contextindex backup` {#contextindex-backup}

```bash
contextindex backup [--output <folder>] [--management-only]
```

Crea una **copia coherente en línea**: el host web puede seguir ejecutándose. Las bases de datos SQLite se copian con `VACUUM INTO` (una copia limpia de una
base de datos en uso), se copian el anillo de claves y `database.json`, y se registra cada archivo con su SHA-256 y su tamaño en `manifest.json`,
junto con la versión del producto, las migraciones aplicadas y notas como *Las bases de datos PostgreSQL NO están incluidas*. La copia de seguridad se
escribe como `<name>.partial` y solo se cambia de nombre después de verificarla.

```text
$ contextindex backup
Backup created and verified: /home/me/.local/share/contextindex/backups/20261122T081500Z-manual
  14 file(s); management database included: yes; SQLite project databases: 6
The backup contains the Data Protection key ring (secrets): store it as securely as the data directory.
```

| Opción | Efecto |
|---|---|
| `--output <folder>` | Dónde se crea la carpeta de la copia de seguridad. Valor predeterminado: `<data>/backups` (o `ContextIndex:Database:Migrations:BackupDirectory`). |
| `--management-only` | Solo la base de datos de gestión, el anillo de claves y `database.json`, sin las bases de datos de los proyectos. Con PostgreSQL: el anillo de claves y `database.json`, con una nota que indica que los datos de PostgreSQL no están incluidos. |

Una carpeta de copia de seguridad tiene este aspecto:

```text
20261122T081500Z-manual/
├── management/contextindex.db
├── projects/<project-id>-<hash>.db   (one per SQLite project database)
├── keys/
├── database.json                      (if present)
└── manifest.json
```

Las copias de seguridad previas a una actualización se crean automáticamente y se llaman `<timestamp>-pre-upgrade-<version>`. Las copias de seguridad **nunca se eliminan
automáticamente**: elimine usted mismo las antiguas de `<data>/backups` y `<data>/projects/backups`.

Ejecute la CLI con el **mismo directorio de datos y la misma cuenta** que el host web (consulte [Linux](./linux#3-install-as-a-server-systemd-system-service)
y [Windows](./windows#run-as-a-windows-service)); de lo contrario, hará una copia de seguridad de otro directorio de datos, que podría estar vacío.

### Verificar una copia de seguridad {#verify-a-backup}

```bash
contextindex backup verify <backup-folder>
# Backup verified: 14 file(s), created 2026-11-22 08:15:00Z by ContextIndex <version> (manual).
```

Comprueba cada hash, la integridad de los archivos SQLite y el historial de migraciones registrado. Verifique las copias después de trasladarlas a
otro almacenamiento.

### Copias de seguridad programadas {#scheduled-backups}

**Linux (cron, como el usuario del servicio):**

```bash
# /etc/cron.d/contextindex-backup: every night at 02:30
30 2 * * * contextindex env ContextIndex__DataDirectory=/var/lib/contextindex /opt/contextindex/current/cli/contextindex backup --output /srv/backups/contextindex
```

**Windows (Programador de tareas, como el usuario que ejecuta ContextIndex):**

```powershell
$cli = "$env:LOCALAPPDATA\Programs\ContextIndex\contextindex-<version>-win-x64\cli\contextindex.exe"
$action  = New-ScheduledTaskAction -Execute $cli -Argument 'backup --output C:\Backups\ContextIndex'
$trigger = New-ScheduledTaskTrigger -Daily -At 2:30am
Register-ScheduledTask -TaskName 'ContextIndex backup' -Action $action -Trigger $trigger
```

Elimine las carpetas de copias de seguridad antiguas según su política de retención habitual y cópielas a otro equipo o soporte.

## PostgreSQL {#postgresql}

ContextIndex no hace copias de seguridad de las bases de datos PostgreSQL. Haga una copia de seguridad de la base de datos de gestión **y de todas las bases de datos de los proyectos** con `pg_dump`, o
utilice las copias de seguridad o la recuperación a un punto en el tiempo de su plataforma:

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

Los nombres de las bases de datos de los proyectos también aparecen en Administración → Conexiones de base de datos → Bases de datos de proyecto.

## Docker {#docker}

**SQLite** (`compose.release.yaml`): la copia de seguridad se escribe en el volumen de datos; cópiela fuera de él:

```bash
docker compose -f compose.release.yaml exec contextindex contextindex backup
docker compose -f compose.release.yaml cp contextindex:/data/backups ./contextindex-backups
```

**Archivo complementario de PostgreSQL:** cree volcados de las bases de datos desde el contenedor `postgres` (el superusuario es `postgres` en los volúmenes creados con los
archivos actuales y `contextindex` en los antiguos) y haga una copia de seguridad del anillo de claves del volumen de datos:

```bash
F="-f compose.release.yaml -f compose.release.postgres.yaml"
docker compose $F exec -T postgres pg_dump -U postgres -Fc contextindex > contextindex.dump    # and every ci_* database
docker compose $F exec contextindex contextindex backup --management-only
docker compose $F cp contextindex:/data/backups ./contextindex-backups
```

**Volúmenes completos** (por ejemplo, antes de un cambio arriesgado), con los contenedores detenidos:

```bash
docker compose -f compose.release.yaml stop
docker run --rm -v <project>_contextindex-data:/data -v "$PWD":/backup alpine tar -czf /backup/contextindex-data.tgz -C /data .
docker compose -f compose.release.yaml start
```

`docker volume ls` muestra los nombres exactos de los volúmenes (Compose les añade como prefijo el nombre del proyecto, que suele ser el nombre de la carpeta).

## Restauración {#restore}

### En el mismo equipo (SQLite) {#on-the-same-machine-sqlite}

1. Detenga todos los procesos de ContextIndex (host web, CLI, servidores MCP de sus agentes de programación).
2. Verifique la copia de seguridad: `contextindex backup verify <backup-folder>`.
3. Copie los archivos a su ubicación original y elimine los archivos WAL antiguos:

   ```bash
   cp <backup-folder>/management/contextindex.db <data>/contextindex.db
   rm -f <data>/contextindex.db-wal <data>/contextindex.db-shm
   cp <backup-folder>/projects/*.db <data>/projects/          # remove their -wal and -shm files in <data>/projects as well
   cp -r <backup-folder>/keys/. <data>/keys/
   cp <backup-folder>/database.json <data>/                    # if present
   ```

4. Inicie la **misma versión** con la que se creó la copia de seguridad (o una más reciente; una versión anterior rechaza una base de datos más reciente).

Los cambios realizados después de la copia de seguridad se pierden. Los proyectos que hayan cambiado desde entonces se pondrán al día en su siguiente ejecución de indexación.

### PostgreSQL {#postgresql-restore}

Detenga todos los procesos y, a continuación, restaure cada volcado, por ejemplo:

```bash
pg_restore -U contextindex --clean --if-exists -d contextindex contextindex.dump
pg_restore -U contextindex --clean --if-exists -d ci_orders_3f2a9c1b07 ci_orders_3f2a9c1b07.dump
```

Si una base de datos ya no existe, créela primero con el usuario de aprovisionamiento como propietario:
`createdb -U contextindex ci_orders_3f2a9c1b07` (pgvector procede de `template1`). Restaure `keys/` y `database.json` desde la
copia de seguridad de `--management-only` si es necesario y, a continuación, inicie ContextIndex.

### En otro equipo {#restore-on-another-machine}

1. Instale la misma versión de ContextIndex (o una más reciente).
2. Restaure el directorio de datos como se indica más arriba, en el directorio de datos del nuevo equipo (o establezca `ContextIndex__DataDirectory` en la
   carpeta restaurada).
3. Restaure su configuración (variables de entorno, `.env`) y, en Linux y macOS, el certificado PFX del anillo de claves.
4. Compruebe las **carpetas de origen**: sus rutas se almacenan tal como estaban en el equipo anterior. Si los orígenes están ahora en otra ubicación, cambie las
   rutas de las carpetas en los proyectos (solo los administradores) y, a continuación, indexe.

:::warning[Windows: el anillo de claves pertenece a la cuenta]

En Windows, el anillo de claves se protege con DPAPI para la cuenta de usuario que ejecuta ContextIndex. En otro equipo o con otra
cuenta no se puede descifrar: todos los usuarios deben iniciar sesión de nuevo, y las contraseñas guardadas de las bases de datos y un `database.json` cifrado (una
base de datos de gestión PostgreSQL elegida durante la configuración) no se pueden leer. En ese caso, vuelva a introducir la conexión PostgreSQL (o establézcala mediante
la configuración) y vuelva a guardar la contraseña en Conexiones de base de datos. En Linux y macOS, utilice un certificado PFX
(`ContextIndex:DataProtection:CertificatePath`) para que el anillo de claves sea portátil y esté cifrado.

:::

## Pruebe sus copias de seguridad {#test-your-backups}

Restaure de vez en cuando una copia de seguridad en un equipo de prueba (o en un directorio de datos temporal con `--data`) e inicie sesión. Una copia de seguridad que
nunca se ha restaurado es una esperanza, no una copia de seguridad.

```bash
contextindex info --data /tmp/ci-restore-test     # after copying a backup into /tmp/ci-restore-test
```

## Páginas relacionadas {#related-pages}

- [Actualización](./upgrading)
- [contextindex backup](../cli/backup)
- [El directorio de datos](../administration/data-directory)
- [Desinstalar](./uninstall)

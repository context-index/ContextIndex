---
title: "contextindex migrate"
description: "Muestre y aplique migraciones del esquema de la base de datos de gestión y de las bases de datos de proyecto: estado, copia de seguridad previa a la actualización, --confirm-backup para PostgreSQL y todos los mensajes."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

`contextindex migrate` es el comando explícito de actualización del administrador. Actualiza la **base de datos de gestión** y cada
**base de datos de proyecto** activa al esquema de esta versión de ContextIndex. `contextindex migrate status` solo informa y no modifica nada.

```text
contextindex migrate status
contextindex migrate [--confirm-backup] [--skip-backup]
```

| Opción | Efecto |
|---|---|
| `status` (o `--status`) | Muestra el estado del esquema; no modifica nada. |
| `--confirm-backup` | PostgreSQL: usted confirma que se ha realizado una copia de seguridad de la base de datos de gestión y de cada base de datos de proyecto PostgreSQL (`pg_dump -Fc`). Obligatorio para actualizar una base de datos PostgreSQL existente. |
| `--skip-backup` | SQLite: actualiza la base de datos de gestión **sin** la copia de seguridad verificada previa a la actualización. No se recomienda. |

## Qué procesos modifican el esquema {#who-changes-the-schema}

Solo dos procesos pueden modificar un esquema: la **aplicación web** (según `ContextIndex:Database:Migrations:AutomaticUpgrade`) y
**`contextindex migrate`**.

| Proceso | Base de datos nueva y vacía | Base de datos existente con un esquema anterior | Base de datos de una versión más reciente |
|---|---|---|---|
| Aplicación web, `AutomaticUpgrade=Safe` (predeterminado) | se crea | SQLite: se actualiza tras una copia de seguridad verificada. PostgreSQL: se rechaza con instrucciones | se rechaza |
| Aplicación web, `AutomaticUpgrade=Always` | se crea | se actualiza; PostgreSQL sin copia de seguridad realizada por ContextIndex (se deja constancia en el registro) | se rechaza |
| Aplicación web, `AutomaticUpgrade=Never` | se rechaza | se rechaza | se rechaza |
| `contextindex migrate` | se crea | SQLite: se actualiza tras una copia de seguridad verificada (`--skip-backup` para omitirla). PostgreSQL: requiere `--confirm-backup` | se rechaza |
| Otros comandos de la CLI | se crea | se rechaza: ejecute `contextindex migrate` | se rechaza |
| `contextindex mcp` | se rechaza | se rechaza | se rechaza |

Utilice `migrate` cuando la aplicación web no pueda actualizar por sí sola: PostgreSQL con el valor predeterminado `Safe`, instalaciones con
`AutomaticUpgrade=Never` y despliegues centrales donde la migración se ejecuta una sola vez, como un paso independiente, antes de que se inicien los nuevos hosts web.

## migrate status {#migrate-status}

```text
ContextIndex 0.9.0
Management database (Sqlite): up to date
  applied migrations: 20, latest known: 20261122170304_UsageBuckets
Project databases: 1 active, knowledge schema version of this build: 2
```

| Línea | Significado |
|---|---|
| `Management database (<provider>): …` | `up to date`, `upgrade required`, `new (not initialized)` o `NEWER than this version`. |
| `applied migrations: n, latest known: <id>` | Cuántas migraciones tiene la base de datos y cuál es la migración más reciente que esta versión conoce. |
| `pending: …` | Migraciones que esta versión aplicaría. |
| `unknown (from a newer version): …` | Migraciones que aplicó una versión más reciente de ContextIndex. Esta versión rechaza la base de datos. |
| `Project databases: n active, knowledge schema version of this build: v` | Se muestra cuando la base de datos de gestión está actualizada. Debajo aparecen todas las bases de datos de proyecto cuya versión registrada del esquema de conocimiento difiere: `<project> (<provider>): recorded schema version <v>`. |

Código de salida: `0`, o **`2`** cuando la base de datos es de una versión más reciente, para que un script de despliegue pueda detenerse antes de iniciar una versión
antigua con una base de datos nueva.

## migrate {#migrate}

Qué hace una ejecución:

1. **Comprueba** el esquema: migraciones aplicadas, pendientes y desconocidas. Las migraciones desconocidas detienen la ejecución: nunca se intenta volver a una versión anterior.
2. Adquiere el **bloqueo del esquema**: en SQLite, un archivo de bloqueo exclusivo `<database file>.schema.lock`; en PostgreSQL, un bloqueo consultivo de sesión. Si otro
   proceso está modificando el esquema al mismo tiempo, se espera a que termine durante un máximo de `ContextIndex:Database:Migrations:LockTimeoutSeconds`
   (valor predeterminado: `120`); después, el esquema suele estar actualizado y no queda nada por hacer.
3. **SQLite: realiza una copia de seguridad verificada** de la base de datos de gestión, `keys/` y `database.json` en
   `<backups>/<timestamp>-pre-upgrade-<version>/`, salvo que se utilice `--skip-backup`. Sin una copia de seguridad verificada, la actualización no se ejecuta (tampoco
   cuando no hay suficiente espacio en disco; el mensaje indica cuánto espacio se necesita). **PostgreSQL** requiere `--confirm-backup` en su lugar.
4. Elimina un **bloqueo de migración obsoleto de EF Core** que haya quedado tras una actualización interrumpida (es seguro, porque el paso 2 demuestra que no hay ninguna otra
   migración en ejecución).
5. **Aplica las migraciones**, cada una en su propia transacción, y comprueba el resultado.
6. **Bases de datos de proyecto**: comprueba cada base de datos de proyecto activa y actualiza las que tienen un esquema de conocimiento anterior (los archivos SQLite,
   tras una copia verificada en `<data>/projects/backups/`; las bases de datos PostgreSQL, solo con `--confirm-backup`). Cada actualización se ejecuta en una
   transacción bajo un bloqueo.

Salida:

```text
Verified backup: /srv/contextindex/backups/20261122T211956Z-pre-upgrade-0.9.0
Applied 2 migration(s): 20261122005153_SearchQualityDays, 20261122170304_UsageBuckets
All project databases are at knowledge schema version 4.
```

o, cuando no hay nada pendiente, <span class="ci-msg">The management database is up to date.</span> Las advertencias se escriben en stderr como
`warning: …`, por ejemplo <span class="ci-msg">warning: The pre-upgrade backup was skipped (--skip-backup).</span>,
<span class="ci-msg">warning: ContextIndex did not back up the PostgreSQL database before upgrading it (backup confirmed by the
operator).</span> y <span class="ci-msg">warning: Removed a stale EF Core migration lock left behind by an interrupted
upgrade.</span>

Códigos de salida: `0` cuando todo está actualizado; `1` cuando no se ha podido comprobar o actualizar una base de datos de proyecto; `2` cuando se ha rechazado
la base de datos de gestión o no se ha podido actualizar.

## Mensajes {#messages}

| Mensaje | Causa | Solución |
|---|---|---|
| <span class="ci-msg">error: Pending migrations: &lt;list&gt;. ContextIndex cannot back up PostgreSQL databases. Back up the management database and the project databases (pg_dump -Fc), then repeat with --confirm-backup.</span> | Actualización de PostgreSQL sin `--confirm-backup`. | Realice una copia de seguridad de cada base de datos y, a continuación, ejecute `contextindex migrate --confirm-backup`. |
| <span class="ci-msg">error: The management database was upgraded by a newer ContextIndex version: it contains migrations this version (&lt;version&gt;) does not know (&lt;list&gt;). Downgrading is not supported. Install the newer version again, or restore the backup made before the upgrade (see docs/UPGRADING.md, 'Rollback').</span> | Una versión anterior se ejecuta con una base de datos migrada. | Utilice la versión más reciente o restaure la copia de seguridad previa a la actualización ([Copia de seguridad y restauración](../installation/backup-and-restore.md)). |
| <span class="ci-msg">error: The configured database contains tables but no ContextIndex migration history. Use an empty database or the database of a ContextIndex installation.</span> | La conexión apunta a la base de datos de otra aplicación. | Compruebe `ContextIndex__Database__ConnectionString`. |
| <span class="ci-msg">error: Not enough free disk space for the backup in &lt;dir&gt;: &lt;n&gt; MB needed, &lt;m&gt; MB available. Free space or set ContextIndex:Database:Migrations:BackupDirectory.</span> | No hay espacio suficiente para la copia de seguridad de SQLite. | Libere espacio o haga que `ContextIndex__Database__Migrations__BackupDirectory` apunte a otro disco. |
| <span class="ci-msg">error: project '&lt;id&gt;' (&lt;provider&gt;): &lt;reason&gt;</span> y <span class="ci-msg">&lt;n&gt; project database(s) could not be checked or upgraded; the projects stay unavailable until this is fixed.</span> | Una base de datos de proyecto es inaccesible, es de una versión más reciente, está dañada o es PostgreSQL sin `--confirm-backup`. | Solucione la causa (conexión, confirmación de la copia de seguridad) y vuelva a ejecutar `migrate`. Los demás proyectos funcionan. |

## Procedimientos habituales {#typical-procedures}

**SQLite, instalación directa.** La aplicación web se actualiza por sí sola al iniciarse. Para hacerlo de antemano, detenga la aplicación web y, a continuación:

```bash
contextindex migrate status
contextindex migrate
```

**PostgreSQL.** Detenga todos los procesos de ContextIndex, realice una copia de seguridad de la base de datos de gestión y de cada base de datos de proyecto y, a continuación, ejecute
migrate de la nueva versión:

```bash
pg_dump -Fc -f contextindex.dump contextindex
pg_dump -Fc -f ci_orders_3f2a9c1b07.dump ci_orders_3f2a9c1b07      # every project database
contextindex backup --management-only                               # keys/ and database.json
contextindex migrate --confirm-backup
```

**Docker con PostgreSQL** (la CLI de la imagen, con la nueva imagen):

```bash
docker compose -f compose.release.yaml -f compose.release.postgres.yaml run --rm --entrypoint contextindex contextindex migrate --confirm-backup
```

**Despliegues centrales**: ejecute `contextindex migrate --confirm-backup` una sola vez, como un paso independiente (un Job de Kubernetes, un paso de despliegue
con la nueva imagen), y establezca `ContextIndex__Database__Migrations__AutomaticUpgrade=Never` en los hosts web para que ninguna instancia
modifique el esquema durante una actualización gradual.

Los procedimientos completos, la reversión y las reglas para las actualizaciones interrumpidas se encuentran en [Actualización](../installation/upgrading.md).

:::warning[La reversión no revierte las migraciones]

Una versión anterior rechaza una base de datos migrada. Volver a una versión anterior implica restaurar la copia de seguridad realizada antes de la actualización y, a continuación, iniciar la versión
antigua.

:::

## Páginas relacionadas {#related-pages}

- [Actualización](../installation/upgrading.md) y [Copia de seguridad y restauración](../installation/backup-and-restore.md).
- [contextindex backup](./backup.md).
- [Migraciones de bases de datos](../developer-guide/database-migrations.md): añadir una migración (para colaboradores).
- [Referencia de la CLI](./index.md#schema-rules): las reglas del esquema de los demás comandos.

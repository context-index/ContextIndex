---
title: "contextindex backup"
description: "Copias de seguridad en línea verificadas de las bases de datos SQLite, el anillo de claves y database.json, el manifiesto y la comprobación de una copia de seguridad con backup verify."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

`contextindex backup` crea una **copia verificada y coherente** de lo que ContextIndex necesita para recuperar una instalación: la base de datos de gestión
SQLite, las bases de datos de proyectos SQLite, el anillo de claves de Data Protection y `database.json`. `contextindex backup verify`
comprueba posteriormente una copia de seguridad de este tipo.

```text
contextindex backup [--output <dir>] [--management-only]
contextindex backup verify <backup-directory>
```

| Opción | Predeterminado | Efecto |
|---|---|---|
| `--output <dir>` | `ContextIndex:Database:Migrations:BackupDirectory`; en su defecto, `<data>/backups` | La carpeta en la que se crea la carpeta de la copia de seguridad. |
| `--management-only` | desactivado | Excluye las bases de datos de proyectos SQLite (`<data>/projects/*.db`). La base de datos de gestión, `keys/` y `database.json` se siguen copiando. |

La aplicación web puede seguir ejecutándose: las bases de datos se copian en línea mediante `VACUUM INTO` de SQLite, que escribe una instantánea coherente.

## Qué contiene una copia de seguridad {#what-is-in-a-backup}

Una carpeta `<timestamp>-manual` (por ejemplo, `20261122T211956Z-manual`; una segunda copia de seguridad en el mismo segundo recibe el sufijo `-2`) con:

| Ruta | Contenido |
|---|---|
| `management/contextindex.db` | La base de datos de gestión SQLite (usuarios, permisos, proyectos, configuración, auditoría, …). No se incluye con PostgreSQL. |
| `projects/*.db` | Las bases de datos de proyectos SQLite (no se incluyen con `--management-only`). |
| `keys/` | El anillo de claves de Data Protection. Descifra `database.json`, las contraseñas de los conectores y las claves de firma de OAuth. |
| `database.json` | La selección de base de datos guardada, si la hay. |
| `manifest.json` | La versión del formato, la fecha y hora, la versión del producto, el motivo (`manual`), el proveedor, si se incluye la base de datos de gestión, las migraciones aplicadas y cada archivo con su SHA-256 y su tamaño. También las notas. |

No incluido: modelos, plugins, réplicas de Git e informes (que pueden volver a descargarse o reproducirse), los registros (`<data>/logs`), y **bases de datos PostgreSQL**.

Cómo se crea: la copia de seguridad se escribe en `<name>.partial`, con acceso restringido al usuario actual, y solo se cambia su nombre después de verificar cada copia
(`PRAGMA integrity_check` y la comprobación de que el historial de migraciones de la copia coincide con el de la base de datos). Por tanto, una copia de seguridad interrumpida
nunca se confunde con una completa. Antes de empezar, se comprueba el espacio libre.

Salida:

```text
Backup created and verified: /srv/contextindex/backups/20261122T211956Z-manual
  3 file(s); management database included: yes; SQLite project databases: 1
The backup contains the Data Protection key ring (secrets): store it as securely as the data directory.
```

A continuación se muestran las notas del manifiesto como líneas `note: …`:

| Nota | Cuándo |
|---|---|
| <span class="ci-msg">note: The PostgreSQL management database and PostgreSQL project databases are NOT included. Back them up with pg_dump.</span> | La base de datos de gestión es PostgreSQL. |
| <span class="ci-msg">note: No key ring (keys/) existed.</span> | Aún no había ninguna carpeta `keys/`. |

:::danger[Una copia de seguridad es tan sensible como el directorio de datos]

El anillo de claves descifra los secretos almacenados. Mantenga las copias de seguridad tan protegidas como el propio directorio de datos y siempre junto con las copias
de las bases de datos: una base de datos sin su correspondiente `keys/` no puede descifrar `database.json`, las contraseñas de los conectores ni las claves de OAuth. Las copias de seguridad
nunca se eliminan automáticamente; elimine usted mismo las antiguas (`<data>/backups`, `<data>/projects/backups`).

:::

### Con PostgreSQL {#with-postgresql}

ContextIndex no puede crear por sí mismo copias de seguridad de PostgreSQL. Utilice `pg_dump` (o las copias de seguridad y la recuperación a un momento dado de su plataforma) para la
base de datos de gestión y cada base de datos de proyecto, y ejecute `contextindex backup --management-only` para `keys/` y `database.json`:

```bash
pg_dump -Fc -f contextindex.dump contextindex
contextindex backup --management-only
```

## backup verify {#backup-verify}

Comprueba una copia de seguridad con respecto a su manifiesto: que todos los archivos estén presentes y tengan el SHA-256 registrado, que cada copia de SQLite supere la comprobación
de integridad y que la copia de la base de datos de gestión tenga el historial de migraciones registrado en el manifiesto. Funciona con la versión que creó la
copia de seguridad y con versiones posteriores, por lo que puede comprobar una copia de seguridad antes de restaurarla.

```text
Backup verified: 3 file(s), created 2026-11-22 21:19:56Z by ContextIndex 0.9.0 (manual).
```

| Mensaje | Código de salida | Causa |
|---|---|---|
| <span class="ci-msg">error: Usage: contextindex backup verify &lt;backup-directory&gt;</span> | `2` | No se ha indicado ninguna carpeta. |
| <span class="ci-msg">error: &lt;dir&gt; is not a ContextIndex backup (no manifest.json).</span> | `2` | Carpeta incorrecta (indique la propia carpeta de la copia de seguridad, no `backups/`) o una carpeta `.partial` incompleta. |
| <span class="ci-msg">error: The backup manifest is empty.</span> | `2` | Manifiesto dañado. |
| <span class="ci-msg">error: The backup is incomplete: &lt;file&gt; is missing.</span> | `2` | Se ha eliminado un archivo. |
| <span class="ci-msg">error: &lt;file&gt; was modified after the backup was made.</span> | `2` | El hash es diferente. |
| <span class="ci-msg">error: The management database copy does not match the migration history recorded in the manifest.</span> | `2` | La copia de la base de datos se ha sustituido o dañado. |

## Errores de copia de seguridad {#backup-errors}

| Mensaje | Solución |
|---|---|
| <span class="ci-msg">error: Not enough free disk space for the backup in &lt;dir&gt;: &lt;n&gt; MB needed, &lt;m&gt; MB available. Free space or set ContextIndex:Database:Migrations:BackupDirectory.</span> | Libere espacio o utilice `--output` para indicar una ubicación en otro disco. |
| <span class="ci-msg">error: The backup copy does not contain the same migration history as the database.</span> | No se ha podido verificar la copia; no se ha conservado nada. Vuelva a ejecutar el comando y compruebe el disco. |

## Ejemplos {#examples}

```bash
contextindex backup
contextindex backup --output /mnt/backup/contextindex
contextindex backup verify /mnt/backup/contextindex/20261122T211956Z-manual
```

PowerShell:

```powershell
contextindex backup --output E:\Backups\ContextIndex
contextindex backup verify E:\Backups\ContextIndex\20261122T211956Z-manual
```

Docker (la copia de seguridad se guarda en el volumen de datos):

```bash
docker compose -f compose.release.yaml exec contextindex contextindex backup
```

La restauración consiste en copiar archivos con todos los procesos detenidos; los pasos se encuentran en [Copia de seguridad y restauración](../installation/backup-and-restore.md).

## Páginas relacionadas {#related-pages}

- [Copia de seguridad y restauración](../installation/backup-and-restore.md) y [Actualización](../installation/upgrading.md).
- [contextindex migrate](./migrate.md): la copia de seguridad automática previa a la actualización.
- [El directorio de datos](../administration/data-directory.md).

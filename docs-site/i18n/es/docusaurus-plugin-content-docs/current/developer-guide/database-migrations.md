---
title: "Migraciones de bases de datos"
description: "Los dos esquemas (de gestión y de conocimiento), las migraciones de EF Core para SQLite y PostgreSQL, el historial de migraciones registrado, los pasos de actualización del esquema de conocimiento, quién aplica las migraciones y las reglas para modificar un esquema."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

ContextIndex tiene **dos esquemas**, y ambos existen para **dos proveedores** (SQLite y PostgreSQL). Esta página está dirigida a los colaboradores que modifican
uno de ellos. El procedimiento que siguen los operadores para aplicar una actualización se describe en [Actualización](../installation/upgrading.md) y [`contextindex migrate`](../cli/migrate.md).

| Esquema | Dónde | Control de versiones | Código |
|---|---|---|---|
| **Esquema de gestión** | La base de datos de gestión (usuarios, proyectos, ejecuciones, configuración, OAuth, auditoría, …) | Migraciones de EF Core, un conjunto por proveedor | `src/ContextIndex.Infrastructure/Persistence` (`ContextIndexDbContext`), `src/ContextIndex.Infrastructure.Sqlite/Migrations`, `src/ContextIndex.Infrastructure.PostgreSql/Migrations` |
| **Esquema de conocimiento** | Cada base de datos de proyecto y las tablas `kn_*` compartidas de la base de datos de gestión | `kn_meta.schema_version` y pasos de actualización | `SqliteKnowledgeSchema`, `PostgresKnowledgeSchema`, sus respectivos `…KnowledgeSchemaManager`, `KnowledgeSchemaVersion` (`src/ContextIndex.Infrastructure/Storage/ProjectStorageProvisioner.cs`) |

La versión actual del esquema de conocimiento es la 5. Esta versión añade a las relaciones un identificador opcional de proyecto de destino en ambos proveedores. Las relaciones existentes conservan sus reglas de resolución. El paso de la versión 1 a la 2 añade a PostgreSQL el índice de palabras clave con la
tokenización y el BM25 del almacén SQLite (`kn_chunks.search_vector`); las bases de datos SQLite solo registran la nueva versión, sin copia
de seguridad, porque no cambia nada más. El paso de la versión 2 a la 3 añade dos índices de cobertura para las estadísticas de los
proyectos en ambos proveedores; un paso que solo añade índices declara `RequiresBackup: false`, por lo que SQLite no hace ninguna copia de
seguridad y PostgreSQL no necesita una copia de seguridad confirmada para él. El paso de la versión 3 a la 4 añade índices para las
búsquedas en proyectos grandes: el índice clasificado de nombres de entidad en ambos proveedores, el índice de hashes de fragmentos de
SQLite para las búsquedas semánticas filtradas y, donde se puede crear la extensión `pg_trgm`, el índice de trigramas de nombres de entidad
de PostgreSQL (sin ella, el paso se completa igualmente). El mecanismo también se comprueba mediante pruebas con un paso de prueba
(`KnowledgeSchemaUpgradeTests`).

## Quién aplica las migraciones {#who-applies-migrations}

`SchemaMigrator` (`src/ContextIndex.Infrastructure/Persistence/SchemaMigrator.cs`) se encarga del esquema de gestión. Solo dos responsables
modifican un esquema:

| Proceso | Base de datos nueva y vacía | Esquema anterior | Esquema de una versión **más reciente** |
|---|---|---|---|
| Host web (`AutomaticUpgrade=Safe`, el valor predeterminado) | se crea | SQLite: se actualiza tras verificar una copia de seguridad; PostgreSQL: se rechaza con instrucciones | se rechaza |
| Host web (`AutomaticUpgrade=Always`) | se crea | se actualiza (PostgreSQL sin una copia de seguridad de ContextIndex; se deja constancia en el registro) | se rechaza |
| Host web (`AutomaticUpgrade=Never`) | se rechaza | se rechaza | se rechaza |
| `contextindex migrate` | se crea | SQLite: tras verificar una copia de seguridad (`--skip-backup` permite omitirla); PostgreSQL: requiere `--confirm-backup` | se rechaza |
| Otros comandos de la CLI | se crea | se rechaza («ejecute `contextindex migrate`») | se rechaza |
| `contextindex mcp` (stdio) | se rechaza | se rechaza | se rechaza |

Cómo se ejecuta una actualización:

1. Se lee el estado del esquema: migraciones aplicadas, pendientes y **desconocidas**. Las migraciones desconocidas (escritas por una versión más reciente de ContextIndex) detienen
   todos los procesos con un mensaje que indica cómo proceder; nunca se intenta volver a una versión anterior.
2. Se adquiere un bloqueo entre procesos: en SQLite, un archivo de bloqueo exclusivo `<database file>.schema.lock`; en PostgreSQL, un bloqueo consultivo de sesión.
   Los demás procesos esperan (`LockTimeoutSeconds`, 120 de forma predeterminada) y después encuentran el esquema actualizado. El sistema operativo o el servidor
   libera el bloqueo cuando un proceso termina inesperadamente.
3. SQLite: se escribe una copia coherente con `VACUUM INTO`, junto con `keys/` y `database.json`, en
   `<backups>/<timestamp>-pre-upgrade-<version>/` (primero como `.partial`, que se renombra tras verificarla con `PRAGMA integrity_check` y
   comparar el historial de migraciones). **Sin una copia de seguridad verificada, la actualización no se ejecuta.**
4. Se elimina cualquier bloqueo de migración de EF Core que haya dejado una migración terminada forzosamente (`__EFMigrationsLock`); esto es seguro porque el paso 2 demuestra que
   no hay ninguna otra migración en ejecución.
5. Se aplican las migraciones de EF Core, cada una en su propia transacción, y se comprueba el resultado.

Las bases de datos de conocimiento siguen las mismas reglas al abrirse: un valor de `kn_meta.schema_version` más reciente o no válido deja únicamente ese proyecto
no disponible (las búsquedas lo incluyen en `failedProjects`; la base de datos nunca se modifica). Solo el host web o
`contextindex migrate` actualizan una versión anterior: los archivos SQLite, tras verificar una copia realizada con `VACUUM INTO` en `<data>/projects/backups/`; las bases de datos PostgreSQL, solo después de
`--confirm-backup` (o con `AutomaticUpgrade=Always`). Cada actualización del esquema de conocimiento se ejecuta en una única transacción bajo un bloqueo, por lo que una actualización interrumpida
deja intacta la versión anterior.

Las claves de configuración (`ContextIndex:Database:Migrations:AutomaticUpgrade`, `BackupDirectory`, `LockTimeoutSeconds`) se enumeran en la
[referencia de configuración](../administration/configuration-reference.mdx).

## Añadir una migración al esquema de gestión {#adding-a-migration}

Cada cambio en el modelo de EF Core necesita una migración para **ambos** proveedores. Cada proyecto de proveedor contiene su propia factoría en tiempo de diseño
(`SqliteDesignTimeFactory`, `PostgreSqlDesignTimeFactory`), por lo que el proyecto del proveedor también es el proyecto de inicio y no se necesita ninguna base de datos
para crear una migración.

1. Restaure las herramientas locales una vez: `dotnet tool restore` (instala `dotnet-ef` 11.0.0 a partir de `dotnet-tools.json`).
2. Modifique el modelo (`ContextIndexDbContext` y su configuración de entidades en `ContextIndex.Infrastructure`).
3. Añada la migración con **el mismo nombre** a ambos proveedores:

   ```bash
   dotnet ef migrations add <Name> --project src/ContextIndex.Infrastructure.Sqlite
   dotnet ef migrations add <Name> --project src/ContextIndex.Infrastructure.PostgreSql
   ```

   Los archivos se guardan en la carpeta `Migrations` del proyecto del proveedor (migración, archivo de diseño e instantánea actualizada del modelo). Los identificadores difieren
   unos segundos entre los proveedores (por ejemplo, `20261122170304_UsageBuckets` y `20261122170337_UsageBuckets`); es
   lo esperado.
4. **Añada la cabecera de licencia a los archivos generados.** `dotnet ef` escribe la migración, su archivo designer y la instantánea del modelo sin ella, y la comprobación de licencia (`LicenceHeaderTests` y CI) falla en caso contrario. Ejecute el script de cabeceras desde la raíz del repositorio; añade la cabecera a los archivos nuevos y actualiza el intervalo de años de la instantánea modificada:

   ```bash
   pwsh scripts/licence-headers.ps1
   # or: python3 tools/release/licence_headers.py
   ```

5. Compruebe que ambas instantáneas coinciden con el modelo:

   ```bash
   dotnet ef migrations has-pending-model-changes --project src/ContextIndex.Infrastructure.Sqlite
   dotnet ef migrations has-pending-model-changes --project src/ContextIndex.Infrastructure.PostgreSql
   ```

   `dotnet ef migrations list --no-connect --project <provider project>` enumera las migraciones de un proveedor sin una base de datos.
6. **Registre el historial de migraciones** (sección siguiente) e incluya el archivo `migration-history.json` en el commit junto con las migraciones.
7. Ejecute las pruebas de actualización (más abajo), también en PostgreSQL (`CONTEXTINDEX_TEST_POSTGRES`, consulte [Pruebas](./testing.md#postgresql-tests)).

### El historial de migraciones registrado {#the-recorded-migration-history}

Las bases de datos existentes se crearon exactamente con el SQL de las migraciones publicadas, por lo que ese SQL nunca debe cambiar. `MigrationHistoryTests`
(`tests/ContextIndex.IntegrationTests/Upgrades`) genera el script SQL de cada migración de ambos proveedores, calcula su hash (SHA-256,
con los finales de línea normalizados) y lo compara con `tests/ContextIndex.IntegrationTests/TestData/migration-history.json` (claves como
`sqlite/20261118075619_InitialCreate` y `postgresql/20261118085251_InitialCreate`).

Una migración nueva hace que la prueba falle hasta que se registre:

```bash
# PowerShell: $env:CONTEXTINDEX_RECORD_MIGRATION_HISTORY = "1"
CONTEXTINDEX_RECORD_MIGRATION_HISTORY=1 dotnet test --project tests/ContextIndex.IntegrationTests -- --filter-class "*MigrationHistoryTests"
```

Con la variable definida, la prueba escribe los hashes de todas las migraciones en el archivo de origen
`tests/ContextIndex.IntegrationTests/TestData/migration-history.json` y se informa de que se ha omitido con
<span class="ci-msg">Recorded N migration hashes in …</span>. Ejecútela de nuevo sin la variable: debe superarse. Revise las diferencias del
archivo JSON: solo deben aparecer las entradas nuevas.

Los mensajes de la prueba y su significado:

| Mensaje | Causa | Solución |
|---|---|---|
| <span class="ci-msg">New migrations must be recorded (run the test once with CONTEXTINDEX_RECORD_MIGRATION_HISTORY=1 and commit TestData/migration-history.json): …</span> | Una migración todavía no tiene un hash registrado. | Regístrela como se indica arriba e incluya el archivo en el commit. |
| <span class="ci-msg">The SQL of the released migration … changed. Released migrations must never change; add a new migration instead (an EF Core update that changes SQL generation needs a review, then re-record with CONTEXTINDEX_RECORD_MIGRATION_HISTORY=1).</span> | Se ha editado una migración publicada o una actualización de EF Core genera un SQL diferente. | Revierta la modificación y añada una migración nueva. Tras una actualización de EF Core, revise las diferencias del SQL antes de volver a registrar los hashes. |
| <span class="ci-msg">The released migration … no longer exists. Released migrations must never be removed.</span> | Se ha eliminado o renombrado una migración publicada. | Restáurela. |

Los registros internos de EF Core no forman parte de la comparación: el script que crea `__EFMigrationsHistory` y la versión de EF Core escrita
en la fila del historial se normalizan al formato con el que se registraron las entradas (EF Core 10.0.15), de modo que una actualización de EF Core mantiene
la validez de las entradas, mientras que cualquier cambio en el SQL propio de una migración sigue provocando un fallo. (Npgsql 11 protege la instrucción de la tabla del historial con un bloque `DO`;
las bases de datos existentes ya tienen la tabla.)

La misma clase de pruebas comprueba que el DDL fijado de la versión 1 del esquema de conocimiento (`SqliteKnowledgeSchema.V1`, `PostgresKnowledgeSchema.V1`,
`PostgresKnowledgeSchema.DropV1`) sea idéntico, byte a byte, al texto publicado, que las migraciones `KnowledgeSchemaV1` incluyan la misma
copia fijada y que ambos proveedores coincidan en `KnowledgeSchemaVersion.Current` y en el número de pasos.

## Modificar el esquema de conocimiento {#changing-the-knowledge-schema}

El esquema de conocimiento es SQL específico de cada proveedor, sin un modelo de EF Core:

1. Nunca modifique `SqliteKnowledgeSchema.V1` ni `PostgresKnowledgeSchema.V1` (fijados y comprobados mediante hashes).
2. Añada un `KnowledgeSchemaStep(FromVersion, Sql)` a `SqliteKnowledgeSchema.Steps` **y** a `PostgresKnowledgeSchema.Steps` (el paso situado en el
   índice *i* actualiza la versión *i*+1 a la *i*+2).
3. Incremente `KnowledgeSchemaVersion.Current`.

Los pasos se ejecutan en una única transacción por base de datos, después de la copia de seguridad verificada descrita arriba. Las tablas de conocimiento compartidas de la base de datos
de gestión se actualizan mediante los mismos pasos. Pruebe la actualización con `KnowledgeSchemaUpgradeTests` (ya comprueba el mecanismo con un
paso de prueba: rechazo de versiones más recientes y no válidas, los responsables, la copia de seguridad, la concurrencia y la atomicidad).

## La política de cambios en los esquemas {#policy}

- **Nunca edite, renombre, reordene ni elimine una migración publicada.** Añada una nueva.
- **Las migraciones no deben hacer referencia a código que pueda cambiar más adelante.** Copie el SQL en la migración, como hace `KnowledgeSchemaV1` con su
  constante `FrozenV1`; no llame a las clases del esquema actual ni al modelo actual de EF desde una migración.
- **Dé preferencia a los cambios aditivos y compatibles con versiones anteriores** (tablas nuevas, columnas que admitan valores nulos), para que sigan siendo posibles una actualización gradual (instancias antiguas y nuevas que utilicen una
  misma base de datos durante un breve periodo) y una reversión rápida mediante una copia de seguridad. Si la migración de una versión no es compatible con versiones anteriores, se indica en
  las notas de la versión ([CHANGELOG](https://github.com/context-index/ContextIndex/blob/main/CHANGELOG.md)).
- **Las migraciones de datos deben ser idempotentes** y no deben depender del modelo actual de EF.
- **Ambos proveedores, siempre.** Un cambio para un solo proveedor es un error; las pruebas de PostgreSQL se ejecutan en CI.
- **Reglas de versiones.** Se permiten migraciones nuevas en una versión MINOR; una versión PATCH solo puede contener una migración cuando corrija problemas de datos o
  del esquema ([Contribuciones y versiones](./contributing.md#versioning)).
- **No se permite volver a versiones anteriores.** Todos los hosts rechazan una base de datos con migraciones o una versión del esquema de conocimiento que no conozcan. Volver a una versión anterior implica
  restaurar la copia de seguridad realizada antes de la actualización ([Actualización](../installation/upgrading.md)).

## Pruebas de actualización {#testing-upgrades}

| Clase de pruebas | Qué demuestra |
|---|---|
| `MigrationHistoryTests` | El SQL de las migraciones publicadas y el DDL fijado del esquema de conocimiento nunca cambian; las migraciones nuevas se registran. |
| `ManagementSchemaUpgradeTests` | Una base de datos SQLite con datos se actualiza desde **cada** migración anterior; actualizarla dos veces no cambia nada; los responsables de aplicar la política (host web, `migrate`, otros comandos, MCP por stdio); `AutomaticUpgrade=Never`; rechazo de una base de datos más reciente; los procesos concurrentes aplican las migraciones exactamente una vez; un bloqueo retenido hace que los demás esperen y abandonen el intento; una actualización interrumpida se recupera; no se realiza ninguna actualización sin una copia de seguridad que se pueda escribir; una copia de seguridad restaura la base de datos, el conjunto de claves y `database.json`, y detecta manipulaciones. |
| `PostgresManagementUpgradeTests` | Las reglas de actualización en PostgreSQL (requiere `CONTEXTINDEX_TEST_POSTGRES`). |
| `KnowledgeSchemaUpgradeTests` | Las versiones del esquema de conocimiento de las bases de datos de los proyectos y de las tablas compartidas (con un paso de prueba). |

Cuando una tabla nueva deba conservar sus datos a través de las actualizaciones, amplíe `UpgradeTestHost.PopulateAsync`
(`tests/ContextIndex.IntegrationTests/Upgrades/UpgradeTestHost.cs`): las pruebas de actualización la rellenarán en cada migración anterior y la comprobarán
después.

## Páginas relacionadas {#related-pages}

- [`contextindex migrate`](../cli/migrate.md) y [`contextindex backup`](../cli/backup.md)
- [Actualización](../installation/upgrading.md)
- [Arquitectura: almacenamiento](./architecture.md#storage)
- [Pruebas](./testing.md)

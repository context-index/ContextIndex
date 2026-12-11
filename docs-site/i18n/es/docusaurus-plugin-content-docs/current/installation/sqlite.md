---
title: "SQLite (base de datos predeterminada)"
description: "La base de datos integrada: dónde se encuentran los archivos, cuánto crecen, cómo se crean sus copias de seguridad mientras ContextIndex está en ejecución y cuándo trasladar un proyecto o toda la instalación a PostgreSQL."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

SQLite es la base de datos predeterminada de ContextIndex. Está integrada: no hay que instalar ni configurar nada, ni se necesita contraseña. Todas las instalaciones
empiezan con ella, salvo que seleccione PostgreSQL en la [configuración inicial](../getting-started/first-run-setup).

## Los archivos {#the-files}

Todos los archivos de SQLite se encuentran en el [directorio de datos](../administration/data-directory):

| Archivo | Contenido |
|---|---|
| `contextindex.db` | La **base de datos de gestión**: usuarios, roles, permisos, claves de API, configuración, proyectos y carpetas, ejecuciones de indexación, notificaciones, supervisión, registro de auditoría |
| `contextindex.db-wal`, `contextindex.db-shm` | El registro de escritura anticipada de SQLite y su índice. Forman parte de la base de datos: nunca los elimine mientras ContextIndex esté en ejecución. |
| `projects/<project-id>-<hash>.db` | Una **base de datos de conocimiento por proyecto**: documentos, fragmentos, vectores, entidades y relaciones (cada una con sus propios archivos `-wal` y `-shm`) |
| `projects/backups/` | Una copia de la base de datos de un proyecto anterior a la actualización de su esquema |
| `backups/` | Copias de seguridad creadas con `contextindex backup` y antes de cada actualización de la base de datos de gestión |
| `contextindex.db.schema.lock` | Existe mientras un proceso actualiza el esquema |

La carpeta de las bases de datos de los proyectos se puede trasladar con `ContextIndex:Storage:SqliteDirectory` (variable de entorno
`ContextIndex__Storage__SqliteDirectory`), por ejemplo, a una unidad más rápida o de mayor capacidad.

## Cómo se utiliza SQLite {#how-sqlite-is-used}

| Funcionalidad | En SQLite |
|---|---|
| Búsqueda por palabras clave | Índice de texto completo FTS5 (BM25), con reconocimiento de identificadores |
| Búsqueda semántica | Búsqueda exacta en todos los vectores del proyecto, en memoria, con instrucciones SIMD |
| Concurrencia | Modo WAL: varios lectores, un escritor por archivo. Los distintos proyectos se indexan en paralelo porque cada uno tiene su propio archivo. |
| Vectores en memoria | Se cargan en la primera búsqueda semántica de un proyecto o durante la precarga al iniciar (`ContextIndex:Search:WarmUp`), como int8 (aproximadamente una cuarta parte de su tamaño en float: ≈ 90 MB para 117 000 vectores de 768 dimensiones). Se liberan tras 15 minutos sin búsquedas semánticas (`ContextIndex:Storage:VectorCacheIdleMinutes`) o tras un minuto si hay presión de memoria. |

La primera búsqueda semántica tras el inicio carga el modelo de embeddings y los vectores del proyecto: tarda unos segundos en un proyecto grande; la
página de búsqueda aparece de inmediato e indica que la búsqueda está en curso. El host web prepara ambos en segundo plano justo después de iniciarse,
cuando el equipo dispone de suficiente memoria libre (`ContextIndex:Search:WarmUp`, valor predeterminado `Auto`; `Keyword` los mantiene fuera de la memoria hasta la
primera búsqueda semántica, `Off` desactiva la precarga; consulte la [referencia de configuración](../administration/configuration-reference#search)). La primera búsqueda semántica tras una ejecución de indexación reconstruye una caché
de filtros (unos 0.1 s en un índice grande).

## Cuánto crece {#how-large-it-grows}

El tamaño depende de los orígenes y del modelo de embeddings (a más dimensiones, más bytes por fragmento). Mediciones:

| Proyecto | Documentos | Fragmentos | Vectores | Base de datos |
|---|---|---|---|---|
| dotnet/efcore | 5530 | 72 340 | 384 dimensiones (multilingual-e5-small) | 853 MB |
| Un repositorio grande con contenido variado | 16 000 | 117 000 | 768 dimensiones (EmbeddingGemma) | 1.4 GB |

Reserve espacio libre para al menos una copia adicional de las bases de datos: la actualización de una base de datos SQLite solo se ejecuta después de verificar una copia de seguridad, y
se rechaza cuando no hay suficiente espacio en disco (el mensaje indica cuánto espacio se necesita).

## Cuándo utilizar PostgreSQL en su lugar {#when-to-use-postgresql-instead}

SQLite es la opción adecuada para un solo equipo y para proyectos pequeños y medianos. ContextIndex recomienda PostgreSQL con pgvector cuando un
proyecto supera los **50 000 fragmentos** o el archivo de su base de datos supera **1 GB**:

- la página del proyecto muestra <span class="ci-ui" data-key="LargeSqliteHintTitle">Proyecto grande en SQLite</span>: <span class="ci-ui">Este proyecto tiene … fragmentos en una base de datos
  SQLite de …. Para proyectos de este tamaño se recomienda PostgreSQL con pgvector: los vectores permanecen en la base de datos con un índice HNSW
  en lugar de cargarse en memoria para la búsqueda semántica.</span>
- los administradores reciben una única notificación, <span class="ci-ui">El proyecto … es grande para SQLite</span>.

Los límites son `ContextIndex:Storage:LargeSqliteProjectChunks` (valor predeterminado `50000`) y `LargeSqliteProjectSizeMb` (valor predeterminado `1024`; `0`
desactiva la recomendación).

Otros motivos para utilizar PostgreSQL: un servidor de equipo con muchos usuarios simultáneos, varios hosts web, copias de seguridad centralizadas de un servidor de bases de datos.
El rendimiento en SQLite está limitado por la CPU: el cálculo exacto de las puntuaciones de los vectores recorre todos los vectores del modelo (≈ 5 ms por consulta para 72 000
vectores), y FTS5 calcula la relevancia de cada fragmento que coincide con un término frecuente. Mediciones en el índice de efcore: unas 446 solicitudes por segundo con
20 usuarios simultáneos (percentil 95 de 103 ms).

### Trasladar un proyecto {#move-one-project}

En la página del proyecto, el panel <span class="ci-ui" data-key="KnowledgeDatabase">Base de datos de conocimiento</span> incluye <span class="ci-ui" data-key="ChangeDatabase">Cambiar base de datos</span>:
<span class="ci-ui" data-key="ChangeDatabaseHint">Traslada el conocimiento del proyecto a una nueva base de datos. La base de datos actual sigue en uso hasta que se
valida la nueva y se conserva después.</span> Hay dos métodos:

| Método | Qué hace |
|---|---|
| <span class="ci-ui" data-key="MethodCopy">Migrar los datos existentes</span> | Copia documentos, fragmentos, hechos, relaciones, estado de los analizadores y vectores; los identificadores se conservan dentro de la nueva base de datos. |
| <span class="ci-ui" data-key="MethodReindex">Reindexar desde el origen</span> | Reconstruye todo a partir de las carpetas de origen. El conocimiento que los orígenes actuales no pueden reproducir no se traslada. |

Primero debe guardar un servidor PostgreSQL en Administración → Conexiones de base de datos ([PostgreSQL con pgvector](./postgresql)).

### Trasladar la base de datos de gestión {#move-the-management-database}

La base de datos de gestión se elige una vez, durante la configuración inicial. Puede cambiarse más adelante en Administración → Base de datos, pero esto
**no es una migración**: ContextIndex se inicia entonces con una base de datos de gestión **vacía** (no se copian los usuarios, la configuración ni los proyectos),
y todos los proyectos deben añadirse e indexarse de nuevo. Tome esta decisión al principio.

## Copias de seguridad mientras ContextIndex está en ejecución {#backups-while-contextindex-runs}

No copie archivos `.db` mientras ContextIndex esté en ejecución: sin el archivo WAL, la copia podría estar incompleta o dañada. Utilice la función de copia de seguridad integrada,
que crea una copia coherente de una base de datos en ejecución (`VACUUM INTO`) y la verifica:

```bash
contextindex backup
```

Copia la base de datos de gestión, todas las bases de datos de proyectos SQLite, el anillo de claves y `database.json`. Consulte
[Copia de seguridad y restauración](./backup-and-restore).

## Problemas {#problems}

| Mensaje o síntoma | Causa | Solución |
|---|---|---|
| `SQLite Error 13: 'database or disk is full'` en un diagnóstico de indexación | La unidad del directorio de datos está llena. | Libere espacio o traslade las bases de datos de los proyectos (`Storage:SqliteDirectory`). Elimine las copias de seguridad antiguas de `backups/` y `projects/backups/` (nunca se eliminan automáticamente). |
| `SQLite Error 5: 'database is locked'` | Otro programa mantiene bloqueado el archivo, por ejemplo, una herramienta de copia de seguridad, un antivirus o un cliente de sincronización (OneDrive, Dropbox) que actúa sobre el directorio de datos. | Excluya el directorio de datos de los clientes de sincronización y de los análisis en tiempo real; no abra los archivos con otras herramientas mientras ContextIndex esté en ejecución. |
| Búsquedas lentas en una unidad de red | SQLite es lento en los sistemas de archivos de red y su mecanismo de bloqueo no es fiable. | Mantenga el directorio de datos en una unidad local. |
| La primera búsqueda semántica tarda varios segundos | El modelo y los vectores se cargan bajo demanda. | Es normal una vez por inicio (y tras el periodo de inactividad). Para proyectos muy grandes, utilice PostgreSQL. |

## Páginas relacionadas {#related-pages}

- [PostgreSQL con pgvector](./postgresql)
- [Copia de seguridad y restauración](./backup-and-restore)
- [El directorio de datos](../administration/data-directory)
- [Base de datos](../administration/database) y [Conexiones de base de datos](../administration/database-connections)

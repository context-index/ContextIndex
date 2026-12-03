---
title: "Problemas de indexación"
description: "Ejecuciones de indexación que fallan, se completan con errores, se bloquean, permanecen en cola u omiten archivos: dónde consultar los motivos, qué significa cada mensaje de la directiva de origen, Git, la lectura de archivos, los embeddings y las bases de datos, y qué hacer."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Una ejecución de indexación lee las carpetas de origen de un proyecto, analiza los archivos modificados, vincula las relaciones y calcula los embeddings. Esta
página explica cómo averiguar por qué una ejecución no ha hecho lo que esperaba y qué significa cada mensaje.

## Dónde consultar {#where-to-look}

| Lugar | Qué muestra |
|---|---|
| **Supervisión → Trabajos de indexación** | <span class="ci-ui" data-key="IndexingNow">Indexando ahora</span> (progreso en tiempo real: archivos, embeddings, errores), <span class="ci-ui" data-key="ProjectStatus">Estado del proyecto</span>, <span class="ci-ui" data-key="RunHistory">Cola e historial de ejecuciones</span> (<span class="ci-ui" data-key="RunHistoryHint">Haga clic en una ejecución para mostrar su diagnóstico.</span>) y <span class="ci-ui" data-key="DiagnosticsTitle">Diagnóstico de indexación</span>. |
| La página del proyecto | <span class="ci-ui" data-key="RecentRuns">Ejecuciones recientes</span>, <span class="ci-ui" data-key="IndexNow">Indexar ahora</span>, <span class="ci-ui" data-key="FullRebuild">Reconstrucción completa</span>, advertencias sobre las carpetas. |
| El Resumen | Elementos que requieren atención, como <span class="ci-ui">La última ejecución de indexación falló · …</span>, <span class="ci-ui">… archivos con errores · …</span>, <span class="ci-ui">… aún no se ha indexado</span>, <span class="ci-ui">… fragmentos están esperando embeddings</span>, con <span class="ci-ui" data-key="OpenJobAndRetry">Abrir trabajo y reintentar</span>. |
| Notificaciones | <span class="ci-ui">Error en la indexación de …</span>, <span class="ci-ui">Han fallado … archivos de …</span>, <span class="ci-ui">El índice de … está desactualizado</span>, <span class="ci-ui">Modelo de embeddings '…' no disponible</span>. |
| El registro del servidor | Problemas de supervisión de archivos, disponibilidad de Git y todo lo demás que no esté vinculado a una ejecución concreta. |

:::tip[Los diagnósticos de información están ocultos de forma predeterminada]

La lista de diagnósticos comienza con <span class="ci-ui" data-key="MinimumSeverity">Gravedad mínima</span> = advertencia. Los archivos omitidos (binarios, generados) son diagnósticos de *información*:
seleccione una ejecución en el historial (la lista pasa entonces a mostrar los de información) o establezca la gravedad mínima en
<span class="ci-ui" data-key="SeverityInfo">Información</span>.

:::

## Estados de las ejecuciones {#run-statuses}

| Estado | Significado | Qué hacer |
|---|---|---|
| <span class="ci-ui" data-key="JobQueued">En cola</span> | En espera: hay otra ejecución del mismo proyecto, demasiadas ejecuciones simultáneas u otro proceso está indexando el proyecto. | Espere. Consulte [Permanece en cola](#stays-queued). |
| <span class="ci-ui" data-key="JobRunning">En ejecución</span> | <span class="ci-ui" data-key="DeletionRunning">En curso</span>; la fase indica en qué punto: <span class="ci-ui" data-key="Phase_scanning">Examinando</span>, <span class="ci-ui" data-key="Phase_indexing">Indexando archivos</span>, <span class="ci-ui" data-key="Phase_analyzing-corpus">Analizando código</span>, <span class="ci-ui" data-key="PhaseLinkMs">Vinculación</span>, <span class="ci-ui" data-key="LuEmbedding">Calculando vectores</span>. | – |
| <span class="ci-ui" data-key="RunStatus_Succeeded">Correcto</span> | Se ha leído todo; puede haber advertencias. | – |
| <span class="ci-ui" data-key="RunStatus_CompletedWithErrors">Completado con errores</span> | Se pueden realizar búsquedas en el proyecto, pero al menos un archivo o una carpeta ha fallado. Una carpeta rechazada por la directiva de origen o que no existe en el disco también da lugar a este estado, a menudo con *0 failed*. | Abra el diagnóstico de la ejecución; en la siguiente ejecución se vuelve a intentar procesar los archivos fallidos. |
| <span class="ci-ui" data-key="AccelerationState_failed">Error</span> | La ejecución se ha detenido con un error (se muestra como error de la ejecución y como diagnóstico de la etapa *run*). | Lea el error; corríjalo; <span class="ci-ui" data-key="IndexNow">Indexar ahora</span>. |
| <span class="ci-ui" data-key="JobCancelled">Cancelado</span> | <span class="ci-ui" data-key="CloudDownloadStatus_cancelled">Cancelada</span> por un usuario (*Cancelled.* o *Cancelled before start.* si estaba en cola) o porque se ha eliminado el proyecto. | – |
| <span class="ci-ui" data-key="ChatStatusInterrupted">Interrumpida</span> | ContextIndex se ha detenido durante la ejecución (*Interrupted by an application restart.*). | Nada: la siguiente ejecución continúa de forma incremental; con <span class="ci-ui" data-key="IndexOnStartup">Indexar al iniciar</span> se inicia automáticamente. |

El resumen de una ejecución indica, por ejemplo, `12 added, 3 changed, 0 renamed, 1 deleted, 5402 unchanged, 0 failed; 17 unresolved
relations; 340 chunks embedded` (con `, … pending` cuando aún faltan embeddings).

## Carpetas que no se indexan {#folders-that-are-not-indexed}

### La directiva de origen {#the-source-policy}

Cada ejecución comprueba que cada carpeta cumpla la directiva de origen del servidor. Si una carpeta la incumple, se omite, se conserva su índice existente y
la ejecución informa de un error:

`Folder '<name>' is not indexed: <reason>`

| Motivo | Causa | Solución |
|---|---|---|
| *the folder overlaps the ContextIndex data directory, which is never indexed.* | La carpeta es el directorio de datos, está dentro de él o es una carpeta superior. | Elija una carpeta fuera del directorio de datos. |
| *the folder overlaps a protected location of the ContextIndex installation, which is never indexed.* | La carpeta del programa, una base de datos fuera del directorio de datos, copias de seguridad o certificados. | Elija otra carpeta. |
| *central deployments index only folders under ContextIndex:AllowedSourceRoots, and no roots are configured.* | Modo central sin raíces de origen. | Un administrador debe configurar `ContextIndex:AllowedSourceRoots` y reiniciar el servidor. |
| *the folder is not inside an allowed source root (ContextIndex:AllowedSourceRoots).* | La carpeta está fuera de todas las raíces configuradas. | Añada una raíz (por ejemplo, `ContextIndex__AllowedSourceRoots__1=/srv/docs`) y reinicie, o mueva la carpeta. |
| *the folder is a link whose target is outside the allowed source roots (ContextIndex:AllowedSourceRoots).* | Un enlace simbólico o una unión apunta fuera de las raíces. | Registre el destino dentro de una raíz o añada el destino como raíz. |
| *network (UNC) paths are only accepted under an explicitly allowed UNC root (ContextIndex:AllowedSourceRoots).* | `\\server\share\…` sin una raíz coincidente. | Añada el recurso compartido como raíz (`ContextIndex__AllowedSourceRoots__2=\\fileserver\docs`). |
| *the folder is not on a local fixed drive and no source roots (ContextIndex:AllowedSourceRoots) are configured.* | Windows, modo local: una unidad de red, óptica o desconocida. | Añada la unidad o la carpeta como raíz, o copie los archivos de origen a una unidad local. |
| *the remote host is not allowed (ContextIndex:Git:AllowedRemoteHosts).* | Una réplica remota en un host que no figura en la lista. | Añada el host a `ContextIndex:Git:AllowedRemoteHosts`. |
| *device paths (\\?\…, \\.\…) are not accepted. …* | Una ruta de dispositivo de Windows. | Introduzca una ruta de unidad (`C:\…`) o una ruta UNC. |
| *the path cannot be resolved by the server: a symbolic link or junction in it is broken or not accessible. …* | Un enlace roto en la ruta. | Corrija el enlace o registre su destino directamente. |

Las raíces se leen al iniciar: reinicie después de cambiarlas. **Administración → Diagnóstico → Directiva de carpetas de origen** enumera todas las
carpetas registradas que incumplen la directiva (<span class="ci-ui">… carpetas registradas infringen la directiva de orígenes y no se
indexan</span>) junto con la entrada de configuración que permitiría indexarlas. Las ubicaciones que ninguna configuración puede permitir muestran
<span class="ci-ui" data-key="SourcePolicyNotFixable">La configuración no puede permitir esta ubicación: cambie la ruta de la carpeta o quite la carpeta.</span>

### La carpeta no existe o no se puede leer {#the-folder-is-missing-or-unreadable}

| Mensaje | Causa | Solución |
|---|---|---|
| `No source connector can read folder '<name>'.` | La carpeta ya no existe en el servidor (se ha eliminado o renombrado, una unidad o un recurso compartido no está montado, un volumen de Docker no está montado), o su modo Git requiere Git y no está instalado. | Restaure o monte la carpeta, corrija su ruta o instale Git. Se conserva el índice existente de la carpeta. |
| `Scanning '<name>' failed after <n> attempt(s): <message>` | No se ha podido enumerar el contenido de la carpeta tras los reintentos (3 de forma predeterminada). | Lea el mensaje interno (a continuación). |
| `Cannot read directory '<path>': Access to the path '…' is denied.` (advertencia) | No hay permiso de lectura para una subcarpeta. | Conceda acceso de lectura a la cuenta que ejecuta ContextIndex. Mientras el examen esté incompleto, los archivos que falten **no** se quitan del índice: `The scan was incomplete; <n> missing file(s) were kept in the index for safety.` |
| `Could not read file: …` (error, con el número de intentos) | No se ha podido leer un archivo, por ejemplo, porque otro programa lo ha bloqueado o no hay permiso. Su versión anterior sigue disponible para búsquedas. | Corrija el permiso; la siguiente ejecución volverá a intentarlo. |
| `The project has no enabled source folders.` | Todas las carpetas están deshabilitadas o no existe ninguna. | Añada o habilite una carpeta (<span class="ci-ui" data-key="NoFoldersHint">Añada al menos una carpeta de origen para indexar este proyecto.</span>). |

Al guardar una carpeta, se comprueba la ruta: <span class="ci-msg" data-key="SourcePathDoesNotExist">La carpeta no existe o el servidor no puede acceder a ella.</span>
Recuerde que la ruta está **en el servidor** (en Docker: la ruta dentro del contenedor, `/sources/...`). ContextIndex no examina la carpeta
antes de que la guarde: <span class="ci-ui" data-key="NoDryRunHint">ContextIndex no examina las carpetas antes de guardar: el número de archivos, los archivos omitidos y los errores se
notifican en la primera ejecución de indexación.</span>

### Git {#git}

| Mensaje | Causa | Solución |
|---|---|---|
| `Git is not installed or not on PATH.`, o en el registro `Git is not available; Git-aware indexing falls back to file-system enumeration.` | Falta Git. Las carpetas del árbol de trabajo se leen como carpetas normales; las carpetas con una referencia de Git o una réplica remota no se pueden leer. | Instale Git y añádalo al `PATH` de la cuenta que ejecuta ContextIndex (también para servicios y agentes de inicio). |
| No aparecen la rama, el commit ni los indicadores de cambios sin confirmar de un repositorio | Git rechaza el repositorio porque pertenece a otro usuario (*dubious ownership*); la carpeta se lee como archivos normales. | Ejecute ContextIndex como propietario o, para los repositorios de confianza, establezca `CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES=true`. |
| `Git ref '<ref>' was not found: …` | La rama, la etiqueta o el commit no existe (o Git ha rechazado el repositorio; consulte más arriba). | Corrija la referencia; obténgala en el repositorio. |
| `'<path>' is no longer a Git working tree.` | La carpeta `.git` se ha quitado o movido. | Corrija el repositorio o establezca el modo Git en <span class="ci-ui" data-key="GitModeNone">Solo sistema de archivos</span>. |
| `Cloning the remote mirror failed: …` | URL incorrecta, sin conexión de red o fallo de autenticación. ContextIndex nunca solicita credenciales (no muestra solicitudes interactivas ni utiliza un agente SSH). | Use una URL sin credenciales incorporadas, configure una clave SSH con `ContextIndex:Git:SshCommand` (por ejemplo, `ssh -i /keys/deploy -o IdentitiesOnly=yes -o BatchMode=yes`) y permita el host. |
| `Fetching the remote mirror failed; indexing the last fetched state: …` (advertencia) | No se ha podido acceder al repositorio remoto en esta ocasión. | Se indexa el último estado obtenido; corrija la conexión de red o las credenciales. |
| `git … exceeded <n> s.` | Git ha tardado más de 5 minutos (enumeración) o 30 minutos (clonación u obtención). | Compruebe el repositorio y la conexión de red; los repositorios muy grandes pueden requerir una primera clonación manual. |
| `Skipped: the project mixes worktrees or branches of one Git repository, which this server blocks.` | Dos carpetas son worktrees o ramas diferentes del mismo repositorio y la opción <span class="ci-ui" data-key="WorktreeMixingPolicy">Mezcla de worktrees/ramas de un mismo repositorio en un proyecto</span> lo bloquea (de forma predeterminada en modo central). | Coloque cada worktree en su propio proyecto, indexe la otra rama como una instantánea (modo Git <span class="ci-ui" data-key="GitModeRef">Rama / etiqueta / commit</span>) o deshabilite una carpeta. |

## Archivos que faltan en el índice {#files-that-are-missing-from-the-index}

La mayoría de las exclusiones son intencionadas y no generan mensajes. Compruébelas en este orden:

| Motivo | Detalles | Qué cambiar |
|---|---|---|
| La extensión no está incluida | Carpetas de documentación: `.md .markdown .txt .html .htm .mmd .mermaid .svg` y `.sql`. Carpetas de código: las extensiones de código y configuración de los lenguajes compatibles, además de `.md .markdown .txt`. `.xml`, `.pdf`, `.docx`, `.rst` y `.adoc` no se incluyen de forma predeterminada. La lista <span class="ci-ui" data-key="IncludeExtensions">Extensiones incluidas</span> de una carpeta sustituye por completo los valores predeterminados. | Administración → Configuración: <span class="ci-ui" data-key="DocumentationExtensions">Extensiones de archivos de documentación</span>, <span class="ci-ui" data-key="CodeExtensions">Extensiones de archivos de código</span>; o la lista de la carpeta; o el tipo de carpeta <span class="ci-ui" data-key="KindMixed">Mixto</span>. |
| Coincide un patrón de exclusión | Los <span class="ci-ui" data-key="GlobalExcludePatterns">Patrones de exclusión globales</span> excluyen `.git/ .vs/ .idea/ .vscode/ bin/ obj/ node_modules/ build/ dist/ out/ target/ coverage/ vendor/ .venv/ __pycache__/` y más, además de archivos generados y de bloqueo (`*.min.js`, `*.g.cs`, `*.Designer.cs`, `*.lock`, `package-lock.json`, `go.sum`, …). | Quite el patrón en Configuración o compruebe los <span class="ci-ui" data-key="ExcludePatterns">Patrones de exclusión</span> de la carpeta. |
| `.gitignore` | Con <span class="ci-ui" data-key="RespectGitIgnore">Respetar .gitignore</span> (activado de forma predeterminada), los archivos ignorados por Git no se indexan. Los archivos bajo seguimiento se indexan aunque coincidan con `.gitignore`. | Desactive esta opción para la carpeta si necesita los archivos ignorados. |
| Demasiado grande | Los archivos que superan el <span class="ci-ui" data-key="MaxFileSizeKb">Tamaño máximo de archivo (KB)</span> vigente (el de la carpeta; si no, el del proyecto; si no, el predeterminado del servidor de 256 MB; como máximo 4 GB) se omiten y se notifican: un diagnóstico de advertencia *Skipped: … is larger than the maximum file size of …* y una entrada en <span class="ci-ui" data-key="FileLimitsTitle">Archivos omitidos y limitados</span> en la página de la ejecución y en la pestaña de calidad del proyecto. Un archivo que crezca hasta superar el límite se quita del índice en la siguiente ejecución. | <span class="ci-ui">Subir a …</span> junto a la carpeta (un clic, auditado), o los límites de la página del proyecto y de Configuración. Consulte [Archivos grandes](../user-guide/large-files.md). |
| Un archivo con secretos | **Nunca** se indexan `.env` y `.env.*` (excepto plantillas como `.env.example`), claves y certificados (`.pem`, `.key`, `.pfx`, `.p12`, …), archivos de credenciales (`credentials.json`, `.npmrc`, `.pypirc`, `nuget.config`, `kubeconfig`, …), cualquier archivo bajo `.ssh/ .gnupg/ .aws/ .azure/ .kube/ .m2/` y archivos de configuración con *secret* en el nombre. | No es configurable, por diseño. |
| Binario o generado | *Skipped binary file.* (un byte NUL o muchos caracteres de control al principio) y *Skipped generated file.* (marcadores como `<auto-generated`, `@generated`, `Code generated by`, `DO NOT EDIT`) son diagnósticos de información y se listan con su motivo en <span class="ci-ui" data-key="FileLimitsTitle">Archivos omitidos y limitados</span>. El tipo se detecta por el contenido, nunca por el tamaño. | No es configurable. |
| Un enlace simbólico | No se siguen los enlaces ni los puntos de reanálisis dentro de una carpeta. Se omiten los submódulos de Git. | Registre el destino del enlace o el submódulo como una carpeta independiente. |
| Todavía no se ha indexado | La programación es <span class="ci-ui" data-key="IndexingModeManual">Manual</span> o aún no ha transcurrido el siguiente intervalo. | <span class="ci-ui" data-key="IndexNow">Indexar ahora</span>. |

Los archivos de texto que no son UTF-8 válido se leen como Windows-1252 y se listan con el motivo *Codificación*. Si hay demasiados patrones o alguno no es válido, se informa mediante
`Invalid pattern '<pattern>': <reason>`.

## La búsqueda semántica no encuentra nada nuevo {#semantic-search-finds-nothing-new}

Los embeddings se calculan después de indexar los archivos. Los problemas en esta fase nunca hacen que la ejecución falle; la búsqueda por palabras clave funciona y los fragmentos quedan
*pendientes*:

| Mensaje (diagnóstico o notificación) | Causa | Solución |
|---|---|---|
| `Semantic search is disabled for this project (no embedding profile).` | El proyecto no tiene un perfil de embeddings. | Elija un perfil para el proyecto. |
| `Embedding model unavailable: Model files for '<model>' are not installed. …` | El modelo nunca se ha descargado o se ha eliminado. | Descárguelo en IA → Modelos y embeddings, o mediante `contextindex models download <model>`. Los proyectos se vuelven a indexar automáticamente tras la descarga. |
| `Embedding failed: …` | El modelo ha fallado al procesar un lote (por ejemplo, por falta de memoria). | Lea el mensaje; reduzca la carga de otros procesos; vuelva a indexar. |
| `<endpoint> is not reachable or the model '<model>' is not available: …` | Un servidor externo de embeddings (Ollama o compatible con OpenAI) no está disponible. | Inícielo o cambie el perfil. |
| <span class="ci-ui">Modelo de embeddings '…' no disponible</span>: *La búsqueda semántica recurre a la búsqueda por palabras clave y no se generan embeddings para los fragmentos nuevos.* | Lo mismo, como notificación. | Igual que arriba. |

Al cambiar el modelo o el perfil de un proyecto, se vuelven a generar los embeddings de todo el proyecto en su siguiente ejecución (<span class="ci-ui" data-key="EmbeddingProfileHint">Cambiar el modelo vuelve a generar los embeddings del proyecto
en la siguiente ejecución de indexación.</span>); nunca se mezclan vectores de modelos diferentes.

## Permanece en cola {#stays-queued}

| Causa | Cómo reconocerla | Solución |
|---|---|---|
| Otro proceso está indexando el proyecto | La CLI (`contextindex index`) u otro host web con el mismo directorio de datos mantiene el bloqueo del proyecto. La ejecución espera y vuelve a intentarlo cada 15 s (registro: `Project … is being indexed by another process; run … waits`). | Espere a que termine el otro proceso o deténgalo. |
| Demasiadas ejecuciones simultáneas | Solo se indexa un número limitado de proyectos en paralelo (`ContextIndex:Monitoring:Budgets:MaxConcurrentIndexingRuns`). | Espere o aumente el límite. |
| No se puede escribir en la carpeta `locks` | La ejecución espera indefinidamente, como si otro proceso mantuviera un bloqueo. | Conceda a la cuenta acceso de escritura a `<data>/locks`. |

El bloqueo es un archivo por proyecto en `<data>/locks`. El sistema operativo lo libera cuando finaliza un proceso, por lo que un proceso que termine de forma inesperada nunca
deja un bloqueo obsoleto.

## Una ejecución tarda mucho o parece bloquearse {#a-run-takes-very-long-or-seems-to-hang}

No hay un límite de tiempo para una ejecución completa, pero sus partes sí tienen límites: un analizador se detiene tras 60 s por archivo
(`Analyzer '<id>' timed out after 60 s.`) y se pausa durante el resto de la ejecución tras 25 fallos consecutivos
(`Analyzer '<id>' is disabled for this run after repeated failures.`, se muestra como <span class="ci-ui" data-key="CircuitOpen">En pausa (errores repetidos)</span>);
los comandos de Git se detienen tras 5 o 30 minutos.

- **La primera ejecución de un repositorio grande** tarda varios minutos (medición: unos 3 minutos para 5500 archivos sin embeddings), más el tiempo de
  los embeddings. Las ejecuciones posteriores solo leen los cambios.
- **El límite de CPU**: la indexación utiliza como máximo el <span class="ci-ui" data-key="IndexingMaxCpuPercent">Límite de CPU para la indexación</span> (de forma predeterminada, el 50 % de los hilos del procesador,
  Administración → Configuración). Auméntelo para acelerar la indexación en un equipo en el que no trabaje.
- **Soluciones de C# grandes**: si el código C# es muy grande, solo se analiza su sintaxis (`C# corpus too large for semantic analysis …`), lo que es más rápido.
- **Cancele** una ejecución con <span class="ci-ui" data-key="CancelRun">Cancelar ejecución</span> en el historial de ejecuciones; se detiene al llegar al siguiente archivo.

## Faltan relaciones con un proyecto vinculado {#linked-project-relations}

Un plugin analizador puede crear relaciones hacia un proyecto vinculado. Cuando no puede, el diagnóstico de la ejecución indica el motivo
([relaciones descartadas](../developer-guide/analyzers#dropped-relations)):

| Diagnóstico | Causa | Solución |
|---|---|---|
| <span class="ci-msg" data-key="Svc_RelationTargetProjectRejected">Se omitió la relación porque el identificador «…» del proyecto de destino no es válido o el proyecto no está vinculado directamente al proyecto de origen.</span> | El analizador indicó un proyecto que no está vinculado a este. | Vincule el proyecto o corrija el analizador. |
| <span class="ci-msg" data-key="Svc_RelationsDroppedTargetMissing">Se descartaron … relación(es): la clave de destino no existe en el proyecto vinculado.</span> <span class="ci-msg" data-key="Svc_RelationsDroppedTargetMissingBy">Se descartaron … relación(es) de «…»: la clave de destino no existe en el proyecto vinculado.</span> | El proyecto vinculado no tiene la clave o todavía no está indexado. | Indexe el proyecto vinculado y después este de nuevo. |

## Bases de datos {#databases}

| Mensaje | Causa | Solución |
|---|---|---|
| `SqliteException: SQLite Error 13: 'database or disk is full'.` | La unidad del directorio de datos está llena. | Libere espacio (las copias de seguridad antiguas de `<data>/backups` nunca se eliminan automáticamente). |
| `SQLite Error 5: 'database is locked'.` | Otro programa mantiene bloqueado el archivo de la base de datos (herramienta de copia de seguridad, antivirus, cliente de sincronización). | Excluya el directorio de datos de esos programas. |
| `The PostgreSQL knowledge database of project '<id>' is unavailable. It was not replaced by another database; check the database server and the connection profile.` | No se puede acceder al servidor PostgreSQL o la conexión guardada es incorrecta. | [Fallan las comprobaciones de la conexión PostgreSQL](./postgresql-connection). |
| `The PostgreSQL database of project '<id>' cannot be opened: no PostgreSQL connection profile is configured.` | Se ha quitado la conexión de Conexiones de base de datos. | Vuelva a guardarla. |
| `Too many PostgreSQL project databases are in use at the same time; try again shortly (ContextIndex:Storage:PostgresMaxOpenDatabases).` | Todas las plazas de bases de datos han estado ocupadas durante un minuto. | Vuelva a intentarlo; aumente el límite dentro del [presupuesto de conexiones](../installation/postgresql#the-connection-budget). |
| `The knowledge database <db> has schema version <n>, written by a newer ContextIndex version; …` | Una versión más reciente ha actualizado la base de datos del proyecto. | Vuelva a usar la versión más reciente o restaure la copia de seguridad. |
| `… needs an upgrade to version <n>. This process does not upgrade databases: start the web host or run 'contextindex migrate'.` | La CLI ha encontrado una base de datos de proyecto antigua. | Inicie el host web una vez o ejecute `contextindex migrate`. |

## La CLI: `contextindex index` {#the-cli-contextindex-index}

| Salida | Código de salida | Significado |
|---|---|---|
| `Indexing <id>...` seguido de `<id>: Succeeded — …` | 0 | Listo (`CompletedWithErrors` también devuelve 0). |
| `<id>: the project is being indexed by another process (e.g. the ContextIndex web host); try again later.` | 1 | El host web está indexando el proyecto en este momento; los demás proyectos continúan. |
| `<id>: Failed — …` o `Cancelled` | 1 | Consulte el mensaje. |
| `error: No projects to index. Create one with 'contextindex projects add'.` | 2 | No hay ningún proyecto (habilitado) en este directorio de datos: compruebe `--data` / `ContextIndex__DataDirectory`. |
| `error: …` | 2 | Un error de configuración o de base de datos, por ejemplo, un esquema antiguo (ejecute `contextindex migrate`). |

Las ejecuciones de la CLI aparecen en el historial de ejecuciones de la interfaz web, pero sin progreso en tiempo real. Si el host web se inicia mientras una ejecución de la CLI
sigue en curso, la marca como Interrumpido.

## El modo de supervisión no reacciona {#watch-mode-does-not-react}

- Solo se supervisan las carpetas con el modo Git Automático, Árbol de trabajo o Solo sistema de archivos; **las referencias de Git y las réplicas remotas nunca se supervisan**
  (siguen el intervalo).
- Se ignoran los cambios bajo `.git/` y los archivos con extensiones que no están incluidas.
- Si una carpeta no se puede supervisar, se indica en la página del proyecto y se genera una notificación; consulte [a continuación](#watch-failed).
- Las unidades de red y los montajes de enlace de Docker en Windows y macOS pueden no emitir eventos de cambio. Use el modo Intervalo en esos casos.

### Error al supervisar cambios {#watch-failed}

Si una carpeta de un proyecto en modo de supervisión no se puede supervisar o su supervisor se detiene con un error, el problema ya no pasa inadvertido (las versiones
anteriores solo lo escribían en el registro y los cambios dejaban de indexarse sin aviso):

- La **página del proyecto** muestra la advertencia <span class="ci-ui" data-key="WatchProblemTitle">Los cambios no se supervisan.</span> con el motivo, por ejemplo,
  <span class="ci-msg">La carpeta '…' no se puede supervisar: se ha alcanzado el límite de supervisiones de archivos del sistema operativo (Linux: aumente
  fs.inotify.max_user_watches y fs.inotify.max_user_instances). Hasta que se supervise, los cambios se indexan con ejecuciones manuales.</span>, o
  <span class="ci-msg">La carpeta '…' no se puede supervisar: …</span> y <span class="ci-msg">Se detuvo la supervisión de cambios
  de la carpeta '…': …</span> con el error del sistema operativo.
- La **notificación** <span class="ci-ui">Error al supervisar los cambios de …</span> (tipo `indexing.watch_failed`, advertencia, dirigida a los lectores del
  proyecto): <span class="ci-ui">… El proyecto está en modo de supervisión: inicie la indexación manualmente para recoger los cambios hasta que la supervisión vuelva a
  funcionar.</span> Se resuelve automáticamente cuando la carpeta vuelve a supervisarse.
- Un supervisor que se haya detenido se vuelve a configurar en el siguiente ciclo del programador, por lo que los problemas transitorios se resuelven por sí solos.

Hasta entonces, inicie las ejecuciones manualmente (<span class="ci-ui" data-key="IndexNow">Indexar ahora</span>) o cambie el proyecto al modo *Intervalo*. En **Linux**, la
causa habitual en repositorios grandes es el límite de inotify del núcleo: cada carpeta supervisada necesita una vigilancia y cada proceso que supervisa, una
instancia. Compruebe y aumente los límites (como root):

```bash
sysctl fs.inotify.max_user_watches fs.inotify.max_user_instances      # the current values
sudo sysctl -w fs.inotify.max_user_watches=524288 fs.inotify.max_user_instances=512
printf 'fs.inotify.max_user_watches=524288\nfs.inotify.max_user_instances=512\n' | sudo tee /etc/sysctl.d/90-contextindex.conf
```

Los límites se contabilizan por usuario, por lo que el usuario del servicio y los demás programas del mismo usuario (IDE, herramientas de sincronización de archivos) los comparten. En un contenedor,
son los límites del host.

## Un índice desactualizado {#a-stale-index}

<span class="ci-ui">El índice de … está desactualizado</span>: no ha habido ninguna ejecución correcta durante más de 72 horas (configurable) en un proyecto que no está en modo
Manual. El aviso <span class="ci-ui">… puede estar desactualizado</span> significa que los archivos de origen han cambiado después del último índice correcto. Consulte las
últimas ejecuciones del proyecto para conocer el motivo.

## Páginas relacionadas {#related-pages}

- [Trabajos de indexación](../user-guide/indexing-jobs)
- [Proyectos](../user-guide/projects)
- [Configuración](../administration/settings)
- [No se utiliza la GPU](./gpu-not-used), [Fallan las comprobaciones de la conexión PostgreSQL](./postgresql-connection)

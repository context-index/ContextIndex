---
title: "Protocolo de sincronización del agente cliente"
description: "Cómo sincroniza el agente cliente las carpetas en el almacén de contenido de cada usuario: sesiones, manifiestos, contenido que falta, paquetes, subidas reanudables, confirmación, asunción por otro dispositivo, cuotas y contrapresión, limpieza."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

El agente cliente sincroniza carpetas del equipo de un empleado con su proyecto personal. El servidor guarda los archivos en un **almacén de
contenido**: un área por usuario, en la que cada archivo se almacena una sola vez según su hash SHA-256, y cada confirmación de una carpeta escribe
una nueva **generación** de su manifiesto (la lista de rutas con sus hashes). La indexación lee la generación confirmada, nunca el disco del agente.

El protocolo se encuentra bajo `/api/agent/v1` (constantes en `ClientAgentProtocol`, registros en `ContextIndex.Core.ClientAgents`). Solo accede a
él una entidad de seguridad de dispositivo: el token de un dispositivo inscrito y no revocado cuyo propietario tiene permitido usar el agente
cliente. Las demás credenciales (sesiones iniciadas, claves de API, tokens de OAuth) se rechazan. Los endpoints no forman parte del documento
OpenAPI público.

## Una sincronización, paso a paso {#one-sync}

| Paso | Solicitud | Qué hace el servidor |
|---|---|---|
| 1. Abrir una sesión | `POST /sources/{sourceId}/sessions` con la generación base y el modo (`full` o `delta`) | Comprueba la directiva, el dispositivo y la carpeta; rechaza una segunda sesión abierta de la misma carpeta (`409 session-open`) y una generación base desactualizada (`409 generation-conflict`). Una sesión dura 24 horas y cada solicitud la renueva. |
| 2. Enviar el manifiesto | `PUT /sessions/{id}/manifest` (completo) o `PUT /sessions/{id}/changes` (cambios): NDJSON comprimido con Brotli | Valida cada entrada (reglas de rutas, hash, límite de tamaño, exclusiones como los secretos, duplicados, conflictos de mayúsculas y minúsculas y de Unicode, el límite de archivos) y responde con las entradas rechazadas y los hashes que faltan en el área del propietario. |
| 3. Recorrer por páginas el contenido que falta | `GET /sessions/{id}/missing?page=<cursor>` | 10.000 hashes por página; en la última página, `nextPage` es null. |
| 4. Subir el contenido | `POST /blobs/packs` (archivos pequeños) o una subida reanudable (archivos grandes) | Verifica cada hash con el contenido antes de almacenarlo; el contenido que no coincide se notifica como `invalid` y nunca se almacena. |
| 5. Confirmar | `POST /sessions/{id}/commit` | Rechaza la solicitud mientras falte contenido (`409 missing-blobs` con la lista), escribe la nueva generación y emite `ClientSourceCommitted`, que inicia la indexación. |

Un manifiesto de cambios contiene líneas `upsert`, `delete` y `rename` respecto a la generación base; un manifiesto completo la sustituye. Solo se
comprueban los hashes a los que la generación base no hace referencia, de modo que un archivo sin cambios nunca vuelve a transferirse.
`DELETE /sessions/{id}` cancela una sesión.

### Sincronización con Git {#git-aware}

Una carpeta que es una copia de trabajo de Git con un remoto añade `gitBase=<commit>` (hasta tres veces: HEAD, el upstream de su rama,
`origin/HEAD`) a `PUT …/manifest` y `PUT …/changes`. Cuando un proyecto de la empresa tiene una carpeta de réplica remota del mismo
repositorio (los remotos se comparan sin esquema, credenciales ni `.git`) que el propietario de la carpeta puede leer, el servidor elige el
primero de esos commits que está en la rama indexada de esa carpeta, o si no la punta de la rama, y toma de su réplica bare cada contenido
que falta cuya ruta indexa esa carpeta y cuyo contenido en ese commit tiene el hash indicado (también con finales de línea CRLF). `seeded`
en la respuesta los cuenta: no aparecen en `missing`, cuentan para la cuota como el contenido subido y la entrada de auditoría del commit
los indica. El contenido de más de 16 MB, y todo cuando Git no está instalado en el servidor, se sube como de costumbre. El uso se
contabiliza como `agent.sync.git-seeded`.

### Paquetes y subidas reanudables {#packs-and-uploads}

Un paquete es un flujo de tramas comprimido con Brotli: 32 bytes de hash, una longitud de 8 bytes en orden big-endian y el contenido. Un paquete
está limitado a 32 MB tras la descompresión, por lo que una bomba de descompresión termina con `413 too-large`. Los archivos a partir de 8 MB usan
una subida reanudable: `POST /blobs/uploads` con el hash y el tamaño la inicia (el mismo hash vuelve a encontrar la misma subida),
`PUT /blobs/uploads/{id}/parts/{n}` envía la parte `n` (8 MB, numeradas desde 0; la última parte es más corta), `GET /blobs/uploads/{id}` enumera
las partes ya recibidas y `POST /blobs/uploads/{id}/complete` ensambla y verifica el archivo. Tras una interrupción, el agente pregunta qué partes
ya están y envía las restantes.

## Aislamiento {#isolation}

Cada usuario tiene su propia área, cuyo nombre es un HMAC del id del usuario con un secreto del almacén (`v1/owner-key`), de modo que ni el nombre
ni el id del usuario aparecen en el disco. Todas las búsquedas se dirigen al área del propio llamador: nunca se revela si otro usuario tiene un
determinado contenido (no hay oráculo de hashes), por lo que el mismo archivo de dos usuarios se sube y se almacena dos veces. Una sesión, una subida
o una carpeta de otro usuario responde `404`. Coloque el almacén en un volumen cifrado: contiene el mismo código fuente que los índices.

## Un dispositivo por carpeta {#takeover}

Una carpeta la sincroniza un solo dispositivo a la vez. Otro dispositivo del mismo propietario recibe `409 source-taken-over` hasta que llama a
`POST /sources/{sourceId}/takeover`: a partir de entonces es él quien sincroniza la carpeta, la sesión abierta del dispositivo anterior se cancela y
el dispositivo anterior recibe en adelante `409 source-taken-over`. La asunción se audita como `agent.source-taken-over`.

## Carpetas {#folders}

| Solicitud | Qué hace el servidor |
|---|---|
| `POST /sources` con `rootId` (el id estable que el agente asigna a la carpeta local), `displayName` y, opcionalmente, `gitRemote`, `projectName` y `existingProjectId` | Crea un proyecto personal (id `u-` aleatorio, su propia base de conocimiento: SQLite de forma predeterminada, también cuando el servidor usa PostgreSQL) con la carpeta, o añade la carpeta a `existingProjectId`, que debe ser un proyecto personal del mismo propietario (`404` en caso contrario). Responde `201` con la carpeta, o `200` si el dispositivo ya registró ese `rootId` (una carpeta detenida se reanuda). Más carpetas de las que permite la directiva responden `409 limit`. |
| `GET /sources` | Las carpetas sincronizadas del propietario, con su proyecto, su estado, su generación actual y su tipo (código, documentos o mixto, detectado en la primera confirmación). |
| `DELETE /sources/{sourceId}` | El dispositivo deja de sincronizar la carpeta; solo puede hacerlo el dispositivo que la sincroniza (`409 source-taken-over` en caso contrario). La copia en el servidor **se conserva** y su propietario puede seguir buscando en ella. Con `?deleteProject=true` se eliminan el índice de la carpeta, sus manifiestos y el contenido que solo ella usaba, y todo el proyecto personal si era su última carpeta. |
| `GET /sources/{sourceId}/status` | El estado de sincronización de la carpeta y su última ejecución de indexación: `runState` (`queued`, `running`, `succeeded`, `failed`, …), `runFinishedAt`, `filesIndexed` y `diagnosticCount`. |

El agente solo envía el nombre visible de la carpeta y un remoto de Git saneado, nunca una ruta local. La carpeta se guarda como carpeta de
origen con el modo Git `ClientSync` y sin ruta en el servidor; ni el panel ni la API pueden añadirle una ruta del servidor, un vínculo ni un
cambio de almacenamiento.

## Indexación {#indexing}

Una confirmación emite `ClientSourceCommitted`. Tras un tiempo de espera (los segundos de la directiva, 60 de forma predeterminada; varias
confirmaciones dentro de ese tiempo inician una sola ejecución), el proyecto se pone en cola con el desencadenante `ClientSync` en su propio
**carril personal** del coordinador de indexación: las ejecuciones personales nunca ocupan el lugar de los proyectos de la empresa, como máximo
se ejecutan a la vez las que indica la directiva (1 de forma predeterminada) y cada una se limita al porcentaje de CPU de la directiva (50 de
forma predeterminada). El conector `client-sync` lee la generación confirmada del almacén de contenido, nunca el disco del agente; la
generación queda fijada hasta que termina la ejecución, de modo que la limpieza nocturna no la elimina.

La indexación es incremental: el hash del contenido sirve de indicador de cambio, de modo que un archivo sin cambios se omite, un archivo
modificado se vuelve a indexar por sí solo, un archivo renombrado conserva sus fragmentos y un archivo que desaparece del manifiesto sale del
índice. Si falta el manifiesto, la ejecución falla y se conserva el índice anterior. La búsqueda, los documentos, el chat de IA y MCP solo
devuelven un proyecto personal a su propietario ([Proyectos personales](../administration/users-and-access#personal-projects)).

## Cuotas y contrapresión {#quotas-and-backpressure}

| Respuesta | Cuándo |
|---|---|
| `507 quota-exceeded` | El contenido que falta de una sesión (o una subida) superaría la cuota del propietario (bytes sin comprimir; la de la directiva, 5 GB de forma predeterminada, o una cuota propia del usuario). La sesión se cancela y la carpeta se marca como `quota-exceeded` hasta que una sincronización vuelva a caber. |
| `507 insufficient-storage` | Almacenar el contenido dejaría en el volumen del almacén menos espacio libre que `ContextIndex:ClientAgents:MinimumFreeSpaceMb`. |
| `503 server-busy` | Una sesión nueva cuando el volumen ya está por debajo de esa reserva (con `Retry-After`). |
| `429 server-busy` | Más de `ContextIndex:ClientAgents:MaxConcurrentUploads` subidas simultáneas (con `Retry-After`). |
| `413 too-large` | Una solicitud o un archivo que supera su límite (el tamaño máximo de archivo de la directiva, 50 MB de forma predeterminada). |

Cada rechazo es una respuesta de detalles del problema con un `code` (`ClientAgentErrorCodes`) y, cuando resulta útil, `missing` y `Retry-After`.

## Registro en el navegador {#browser-connect}

Además de `POST /enroll` con un código de un solo uso, un agente puede registrarse a través del navegador (según el modelo de la concesión de autorización de dispositivo de OAuth):

| Paso | Solicitud | Qué hace el servidor |
|---|---|---|
| 1. Iniciar | `POST /connect` (anónima, limitada por dirección) con el nombre del dispositivo, la plataforma y la versión del agente | Guarda la solicitud con los hashes de un secreto de consulta (`deviceCode`) y de un código de usuario corto (`XXXX-XXXX`), y responde con ambos, la página de aprobación (`/account/agent/connect?code=…`), la caducidad y el intervalo de consulta. |
| 2. Aprobar | El usuario abre la página en una sesión del navegador con sesión iniciada y la aprueba o la rechaza | Comprueba la directiva, el permiso del usuario y el límite de dispositivos; una decisión por solicitud. |
| 3. Consultar | `POST /connect/poll` con el `deviceCode` | `pending`, `slow-down` (consulta demasiado pronto: el intervalo aumenta 5 segundos), `denied` o `expired`; tras la aprobación, la primera consulta recibe `approved` con el token de dispositivo, una sola vez, y cada consulta posterior `expired`. |

La solicitud dura lo mismo que un código de registro (minutos de la directiva). El token se crea en la entrega y nunca se guarda en la solicitud.

## Auditoría y uso {#audit-and-usage}

Cada sesión se audita con totales, nunca con rutas: `agent.sync-started`, `agent.sync-committed` (generación, archivos, bytes, archivos añadidos,
cambiados, eliminados y renombrados, bytes subidos), `agent.sync-rejected` y `agent.sync-aborted`. Añadir y quitar una carpeta se audita
como `agent.source-added` y `agent.source-removed`, solo con ids. La transferencia de contenido dentro de una sesión (manifiestos, paquetes,
partes) no se audita elemento por elemento. El uso se contabiliza como `agent.sync.full`, `agent.sync.delta`, `agent.sync.conflict`,
`agent.sync.rejected.quota`, `agent.sync.rejected.policy`, `agent.source.taken-over`, `agent.source.added` y `agent.source.removed`.

## Limpieza {#cleanup}

El mantenimiento nocturno da por caducadas las sesiones sin actividad durante un día (y libera su espacio reservado) y limpia cada área: datos de
preparación y subidas sin terminar de más de un día, generaciones anteriores a la actual salvo que una ejecución de indexación aún las lea, y
contenido que ya no usa ningún manifiesto, en cuanto tiene más de 48 horas. Cuando falta el manifiesto actual o contenido al que hace referencia
(por ejemplo, tras restaurar una copia de seguridad antigua), la carpeta se marca como `resync-required` y la siguiente sincronización completa del
agente sube lo que falta. Al eliminar un proyecto personal se eliminan los manifiestos de sus carpetas y el contenido que solo ellas usaban. La
limpieza se audita como `agent.blobs-collected`.

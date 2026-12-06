---
title: Errores
description: El formato de detalles del problema (RFC 9457) de todos los errores de la API HTTP, los códigos de problema, los errores de validación, los límites de solicitudes y de tamaño, y la causa y la solución de cada uno.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Todos los errores de `/api/...` son objetos de **detalles del problema** (RFC 9457, anteriormente RFC 7807) con el tipo de contenido
`application/problem+json`, en todos los entornos, incluido Development. Las respuestas nunca contienen trazas de pila, SQL, detalles internos del sistema de archivos
del servidor, encabezados de solicitud ni cookies: los errores inesperados se registran en el servidor y se responden con un mensaje genérico.

## El formato {#the-format}

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Not found",
  "status": 404,
  "detail": "The document was not found or you do not have access to it.",
  "traceId": "00-af04fd4b3ac6e222689bbb080e2995f4-f07eb072d99f86e4-02"
}
```

| Miembro | Significado |
|---|---|
| `type` | Un enlace al estado HTTP en RFC 9110 (para `429`: RFC 6585, `https://tools.ietf.org/html/rfc6585#section-4`; `about:blank` para un estado sin dicho enlace). Describe el estado, no el problema de ContextIndex. |
| `title` | Un resumen breve y fijo del tipo de problema, por ejemplo `Invalid request`, `Forbidden`, `Conflict`; en los demás casos, la frase de motivo del estado. |
| `status` | El código de estado HTTP, repetido. |
| `detail` | Qué ha fallado exactamente, en inglés. Muéstrelo al usuario. Si un problema no tiene un mensaje propio, recibe una frase correspondiente a su estado, por ejemplo <span class="ci-msg">The request conflicts with the current state of the resource.</span> |
| `traceId` | El identificador de traza W3C de la solicitud. Inclúyalo al informar de un problema: la entrada del registro del servidor correspondiente a la solicitud contiene el mismo identificador. |
| `errors` | Solo para problemas de validación: un objeto con una entrada por cada campo que incumple la validación, cada una con una lista de mensajes. |
| `code` | Solo para problemas que un cliente debe gestionar mediante código: un identificador estable; consulte [Códigos de problema](#problem-codes). |
| Otros miembros | Algunos problemas añaden datos: `candidates`, `reasons`, `role`, `fix`, `fallbackProvider`, `projectId`, `releasesUrl`. |

Todos los problemas que genera el servidor tienen `type`, `title`, `status` y `detail`, además de `traceId`: el servidor completa los miembros que falten
antes de enviarlos. Programe los clientes basándose en `status` y, cuando esté presente, en `code`. `title` y `detail` están destinados a las personas: `detail` puede cambiar entre versiones.

:::note[Mensajes en inglés]

Los mensajes de error de la API y de MCP están en inglés para todos los idiomas de la interfaz y para cualquier valor de `Accept-Language`. La interfaz web muestra los mismos
mensajes del servicio traducidos.

:::

## Errores de validación (400) {#validation-errors}

Los parámetros se validan antes de ejecutar el endpoint. Un problema de validación identifica todos los campos que incumplen la validación en `errors`, y `detail` repite el
primero como `field: message`:

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Invalid request", "status": 400,
  "detail": "mode: 'fuzzy' is not allowed. Allowed values: hybrid, keyword, semantic.",
  "errors": { "mode": ["'fuzzy' is not allowed. Allowed values: hybrid, keyword, semantic."] },
  "traceId": "00-…"
}
```

| Mensaje (en `errors`) | Causa | Solución |
|---|---|---|
| El mensaje propio del parámetro, por ejemplo <span class="ci-msg">The search text is required.</span> (`q`); en los demás casos, <span class="ci-msg">This parameter is required.</span> | Falta un parámetro obligatorio o está en blanco (`q`, `key`, `path`, `repository`, …) | Envíe el parámetro. |
| <span class="ci-msg">'\{value}' is not allowed. Allowed values: \{list}.</span> | Un valor fuera de un conjunto cerrado (`mode`, `direction`, `minimumCertainty`, `storage`, `format`, `range`, `groupBy`, …), comparado sin distinguir entre mayúsculas y minúsculas | Use uno de los valores indicados. |
| <span class="ci-msg">Must be at least \{n}.</span> | Un número inferior a su mínimo (`page=0`, `offset=-1`, `pageSize=0`) | Use un número igual o superior al mínimo. Los valores **superiores** a un máximo no constituyen un error: se reducen al límite. |
| <span class="ci-msg">At most \{n} characters are allowed.</span> | Un texto que supera su longitud máxima (por ejemplo, `q` con más de 1000 caracteres) | Acorte el texto. |
| <span class="ci-msg">'\{value}' is not valid here: expected \{what}.</span> | Un valor que no se puede interpretar como el tipo del parámetro: `page=abc` (<span class="ci-msg">expected a whole number</span>), `sourceId=not-a-guid` (<span class="ci-msg">expected a GUID such as 3f9c2a7e-5b1d-4c8e-9a6f-2d7b8e1c4a90</span>), una fecha (<span class="ci-msg">expected a date and time such as 2026-11-22T08:30:00Z</span>), `true`/`false` | Envíe el valor con el formato esperado. Para los conjuntos cerrados, el mensaje enumera los valores permitidos. |

Otro `400` sin `errors`, con el título `Invalid request`:

| Detalle | Causa | Solución |
|---|---|---|
| <span class="ci-msg">At most 50 values are allowed for '\{name}'.</span> | Un parámetro repetido (`project`, `kind`, `relationKind`, …) se ha enviado más de 50 veces | Envíe como máximo 50 valores u omita el filtro para usarlos todos. |

### Cuerpos de las solicitudes {#request-bodies}

| Estado | Mensaje | Causa | Solución |
|---|---|---|---|
| 400 | <span class="ci-msg">body: The request body is not valid JSON (line 1, position 14).</span> | Error de sintaxis JSON; la posición indica dónde se encuentra | Corrija el JSON. |
| 400 | <span class="ci-msg">expiresInDays: Expected a whole number (line 1, position 32).</span> | Un valor de un tipo incorrecto; se indica el nombre del campo (los campos anidados como `options.temperature` y los elementos de lista como `folders[0].path`). El tipo esperado es uno de los siguientes: un número entero, un número, true o false, un valor de texto (cadena JSON), un GUID, una fecha y hora, una lista (matriz JSON), un objeto o una enumeración (<span class="ci-msg">one of: …</span>). | Envíe el valor con el tipo JSON correcto. |
| 400 | <span class="ci-msg">This property is required.</span> (por cada propiedad que falte) | Faltan propiedades obligatorias del cuerpo | Añádalas. |
| 400 | <span class="ci-msg">body: A JSON request body is required.</span> | El endpoint necesita un cuerpo y no se ha enviado ninguno | Envíe un cuerpo JSON (`{}` si todo es opcional). |
| 415 | <span class="ci-msg">Send the request body as JSON with the header Content-Type: application/json.</span> (título `Unsupported media type`) | El cuerpo se ha enviado con otro tipo de contenido | Establezca `Content-Type: application/json`. |

### Reglas que comprueban los servicios {#service-validation}

Las reglas que dependen de más de un valor o de datos almacenados (una carpeta de proyecto fuera de las raíces permitidas, un perfil de embeddings desconocido,
una configuración del sistema no válida, un nombre de clave de API) las comprueba el servicio. Generan un `400` con el título `Validation failed` y `errors`
con claves correspondientes a las propiedades, por ejemplo `Folders[docs].Path` para una carpeta de un proyecto o `SearchDefaultPageSize` para una opción de configuración del sistema. Una regla
entre dos valores se notifica en el valor que la incumple. Como en los demás problemas de validación, `detail` repite el primer error como
`field: message`; `errors` los contiene todos.

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Validation failed", "status": 400,
  "detail": "Folders[docs].Path: An absolute folder path is required.",
  "errors": { "Folders[docs].Path": ["An absolute folder path is required."] },
  "traceId": "00-…"
}
```

Una regla del servicio que menciona un parámetro de consulta (por ejemplo <span class="ci-msg">'from' must be before 'to'.</span>) es un problema de validación
de ese parámetro (título `Invalid request`).

## Autenticación y autorización {#authentication-and-authorization}

| Estado | Título | Detalle | Causa | Solución |
|---|---|---|---|---|
| 401 | `Unauthorized` | <span class="ci-msg">Authentication is required: sign in to the web UI (browser session) or send an API key as 'Authorization: Bearer cix_...'.</span> | No hay credenciales, la clave de API es desconocida, ha caducado o se ha revocado, el propietario de la clave está deshabilitado o el token OAuth no es válido | Envíe una clave válida; cree una nueva si ha caducado. |
| 403 | `Forbidden` | <span class="ci-msg">You are authenticated but not allowed to do this: the endpoint needs another role or project permission, an API key with the write or admin scope (beyond knowledge reads), or a browser session.</span> | Una clave de API sin el ámbito necesario, o un token OAuth, en un endpoint de gestión, chat, supervisión o administración, o la falta de un rol | Use una clave con el [ámbito](./authentication.md#key-scopes) necesario o una sesión del navegador con el rol necesario; consulte [Quién puede llamar a qué](./authentication.md#who-may-call-what). |
| 403 | `Forbidden` | <span class="ci-msg" data-key="AdministratorRequired">Se requiere permiso de administrador.</span> | Un usuario que no es administrador ha llamado a un endpoint de administración (se vuelve a comprobar en la base de datos en cada solicitud) | Consulte a un administrador. |
| 403 | `Forbidden` | <span class="ci-msg" data-key="CannotManageProject">No puede administrar este proyecto.</span> o <span class="ci-msg">You cannot manage project '\{0}'.</span> | Se intenta modificar o indexar un proyecto, o cancelar sus ejecuciones, sin el permiso de administración | Solicite el permiso Administrar para el proyecto. |
| 403 | `Forbidden` | <span class="ci-msg" data-key="Svc_ProjectCreateAdminOnly">Solo los administradores pueden crear proyectos.</span> | Se intenta crear un proyecto sin el rol de administrador | Consulte a un administrador. |
| 403 | `CSRF check failed` | <span class="ci-msg">Missing X-Requested-With: ContextIndex header.</span> | Una solicitud que modifica el estado incluye la cookie de sesión, pero no el encabezado CSRF | Añada `X-Requested-With: ContextIndex`; consulte [el encabezado CSRF](./authentication.md#the-csrf-header). |

Otros mensajes `403` proceden de los servicios, por ejemplo los mensajes de claves de API en [Autenticación](./authentication.md#creating-a-key).

## Recurso no encontrado y método no permitido {#not-found}

| Estado | Detalle | Causa | Solución |
|---|---|---|---|
| 404 | <span class="ci-msg">No API endpoint matches \{METHOD} \{path}. See /api/docs for the available endpoints.</span> | La ruta no existe (un error tipográfico, falta `/v1` o se trata de un endpoint de otra versión) | Compruebe la ruta en `/api/docs`. |
| 404 | <span class="ci-msg">The resource does not exist or is not accessible.</span>, o un mensaje específico como <span class="ci-msg" data-key="DocumentNotFound">No se encontró el documento o no tiene acceso a él.</span>, <span class="ci-msg">Project '\{id}' was not found.</span>, <span class="ci-msg">No indexed entity matches '\{key}'.</span> | El objeto no existe **o** usted no tiene permiso para leerlo (los dos casos son deliberadamente indistinguibles) | Compruebe el identificador o la clave; solicite acceso de lectura al proyecto. Los identificadores de documento cambian cuando un proyecto se traslada a otra base de datos. |
| 405 | <span class="ci-msg">\{METHOD} is not supported by \{path}. Allowed: \{methods}.</span> (título `Method not allowed`) | Método HTTP incorrecto | Use uno de los métodos permitidos. |
| 405 | <span class="ci-msg">\{METHOD} is not supported: this MCP endpoint uses Streamable HTTP without sessions (no Mcp-Session-Id), so there is no server-initiated stream to open and no session to terminate. Send JSON-RPC messages with POST.</span> (título `Method not allowed`, encabezado `Allow: POST`) | `GET /mcp` o `DELETE /mcp` (consulte [MCP](../mcp/index.md#protocol-versions)) | Envíe mensajes JSON-RPC con `POST`. |

## Conflictos (409) {#conflicts}

Un `409` significa que la solicitud es válida, pero el estado actual no permite ejecutarla. La mayoría tienen el título `Conflict` y un `detail` que indica qué
hacer, por ejemplo <span class="ci-msg" data-key="RunNotPausable">La ejecución no está en curso ni en cola.</span>, <span class="ci-msg" data-key="Svc_UpdateDownloadRunning">Ya hay una descarga en curso.</span>,
<span class="ci-msg">No download is running.</span>, <span class="ci-msg" data-key="AlertsDisabledByConfiguration">Las alertas están deshabilitadas por la configuración.</span>, un modelo que está
respondiendo, un perfil de conexión existente
(<span class="ci-msg">A postgresql connection profile already exists. Edit or replace it; a second profile is not allowed.</span>) o un
servidor que todavía utilizan algunos proyectos. Espere o cambie primero el estado, según indique el mensaje.

### Entidad ambigua {#ambiguous-entity}

`title`: `Ambiguous entity`. Un nombre proporcionado como `key` o `focus` (rastreo del grafo, impacto, detalles de entidad, explorador) coincide con varias entidades.
El problema incluye `candidates`, las entidades coincidentes con sus claves:

```json
{ "title": "Ambiguous entity", "status": 409, "detail": "…", "candidates": [ { "key": "table:sales.orders", "…": "…" }, { "key": "class:Shop.Orders", "…": "…" } ] }
```

Repita la solicitud con la `key` completa del candidato al que se refiere.

## Códigos de problema {#problem-codes}

Los problemas a los que un cliente debe reaccionar mediante código incluyen un `code`. Esta es la lista completa:

| Código | Estado | Título | Dónde | Significado y miembros adicionales | Solución |
|---|---|---|---|---|---|
| `storage-unavailable` | 409 | `Project database unavailable` | `POST /api/v1/manage/projects` | La base de datos elegida (PostgreSQL) no puede aprovisionar la base de datos del nuevo proyecto. No se ha creado nada. `reasons`: el motivo; `fallbackProvider`: `"sqlite"` cuando se puede usar SQLite como alternativa. | Corrija la conexión PostgreSQL ([Conexiones de base de datos](../administration/database-connections.mdx)) o repita la solicitud con `storage=sqlite&fallbackConfirmed=true&fallbackReason=…` para crear el proyecto en SQLite (se registra en la auditoría). |
| `project-database-unavailable` | 503 | `Project database unavailable` | Cualquier endpoint que necesite la base de datos de un proyecto | No se puede acceder a la base de datos del proyecto en este momento. `projectId`: el proyecto. | Compruebe el servidor de bases de datos y la base de datos del proyecto en [Base de datos](../administration/database.mdx); vuelva a intentarlo. Una búsqueda federada no falla: indica el proyecto en `failedProjects`. |
| `create-database-privilege-missing` | 409 | `Database creation privilege missing` | Al guardar un perfil de conexión PostgreSQL, establecer PostgreSQL como opción predeterminada para los nuevos proyectos o seleccionar una base de datos de gestión PostgreSQL | El rol de PostgreSQL no puede crear bases de datos (CREATEDB), algo necesario para la base de datos de cada proyecto. `role`: el rol; `fix`: la sentencia que se debe ejecutar, por ejemplo `ALTER ROLE "contextindex" CREATEDB;`; `reasons`: los problemas que lo impiden. El detalle dice <span class="ci-msg">'\{role}' cannot create databases. Each project can get its own PostgreSQL database, so this role needs CREATEDB. Grant it with: ALTER ROLE "\{role}" CREATEDB;</span> después de <span class="ci-msg">The PostgreSQL connection was not saved.</span> o <span class="ci-msg">PostgreSQL cannot be the default for new projects.</span> | Un administrador de bases de datos debe ejecutar la sentencia de `fix`; después, repita la operación. Consulte [pgvector no está disponible](../troubleshooting/pgvector-not-available) para preparar el servidor. |
| `plugin-install-unavailable` | 409 | `Plugin installation not available` | `POST /api/v1/admin/plugins/packages` | <span class="ci-msg">Installing plugin packages is turned off on this server (ContextIndex:Plugins:PackageInstallAvailable).</span> `releasesUrl`: la página de versiones, salvo que los enlaces de soporte estén desactivados. | Un administrador desactivó la instalación; vuelva a activarla con `ContextIndex:Plugins:PackageInstallAvailable = true` ([Plugins](../administration/plugins.mdx#installing-a-plugin)). |
| `usage-statistics-disabled` | 409 | `Usage statistics cannot be sent` | `POST /api/v1/admin/usage-statistics/send` | <span class="ci-msg">Usage statistics are turned off.</span> | Active primero las estadísticas de uso o no las envíe. |
| `usage-statistics-no-endpoint` | 409 | `Usage statistics cannot be sent` | `POST /api/v1/admin/usage-statistics/send` | <span class="ci-msg">No usage statistics receiver is configured (ContextIndex:UsageStatistics:Endpoint).</span> | Configure el receptor; consulte [Referencia de configuración](../administration/configuration-reference.mdx). |

### Códigos de error en el flujo del chat {#chat-stream-codes}

La respuesta del chat (`POST /api/v1/chat/conversations/{id}/messages`) se transmite como `text/event-stream`. Los errores **anteriores** al inicio del flujo
(una pregunta vacía, una conversación desconocida, el chat deshabilitado, un modelo que no está disponible, una respuesta que ya está en curso) son
respuestas de problema normales (`400`, `404`, `409`). Los errores **durante** la respuesta llegan como un evento `error` con un `code`:

| Código | Significado |
|---|---|
| `busy` | Hay demasiadas respuestas en curso o en espera. |
| `timeout` | La respuesta ha tardado demasiado. |
| `model-unavailable` | No se puede usar el modelo de la conversación. |
| `model-not-loaded` | El modelo no está cargado y la carga automática está desactivada. |
| `model-no-room` | No hay capacidad para el modelo: se supera el presupuesto de memoria o el número de modelos cargados. |
| `model-load-failed` | La carga del modelo ha fallado (se incluye el motivo). |
| `model-ejected` | Un administrador ha descargado el modelo de la memoria. |
| `failed` | Cualquier otro error (el mensaje es genérico; los detalles están en el registro del servidor). |

Para `model-not-loaded`, `model-no-room` y `model-load-failed`, el evento también enumera `alternatives`: modelos que pueden responder en este momento. Consulte
[Chat de IA](../user-guide/ai-chat.mdx).

## Demasiado grande (413) {#too-large}

| Detalle | Dónde | Solución |
|---|---|---|
| <span class="ci-msg">The request body must not exceed 16384 bytes.</span> (título `Request too large`) | Administración de plugins (`/api/v1/admin/plugins`, cuerpos JSON) | Envíe un cuerpo más pequeño. |
| <span class="ci-msg">The request body must not exceed 64 KB.</span> | Archivos de licencia de plugins (`PUT /api/v1/admin/plugins/licenses/{pluginId}`) | Compruebe que está subiendo el archivo de licencia. |
| <span class="ci-msg">The package must not exceed \{n} MB.</span> | Paquetes de plugins (`ContextIndex:Plugins:MaxPackageSizeMegabytes`, valor predeterminado 64) | Use un paquete más pequeño o aumente el límite. |
| <span class="ci-msg">The request body is too large.</span> (título `Payload too large`) | Cualquier otro endpoint, cuando se supera el límite general de tamaño de las solicitudes del servidor | Envíe menos datos por solicitud. |

Todos los límites: [Versionado y límites](./versioning.md#request-size-limits).

## Demasiadas solicitudes (429) {#too-many-requests}

```text
HTTP/1.1 429 Too Many Requests
Retry-After: 60
Content-Type: application/problem+json

{"type":"https://tools.ietf.org/html/rfc6585#section-4","title":"Too many requests","status":429,"detail":"Too many requests. Wait before retrying.","traceId":"00-…"}
```

El cliente ha agotado su límite de solicitudes. `Retry-After` es el número de segundos que debe esperar. Espere ese tiempo y vuelva a intentarlo; no repita los intentos en bucle.
Los clientes de API, MCP y OAuth reciben este cuerpo de problema; un formulario de inicio de sesión rechazado muestra la página de error. Los límites y cómo cambiarlos:
[Límites de frecuencia](./versioning.md#rate-limits).

## Errores del servidor (500, 503) {#server-errors}

| Estado | Detalle | Causa | Solución |
|---|---|---|---|
| 500 | <span class="ci-msg">The request could not be completed. The error has been logged.</span> (título `Unexpected error`) | Un error inesperado en el servidor. Sus detalles solo están en el registro del servidor. | Vuelva a intentarlo una vez. Si se repite, busque el `traceId` en el registro del servidor o en el paquete de [Diagnóstico](../administration/diagnostics.mdx) e informe del problema. |
| 503 | consulte `project-database-unavailable` | No se puede acceder a la base de datos de un proyecto | Consulte [Códigos de problema](#problem-codes). |

## Errores ajenos al formato de problema {#other-errors}

- **`400 Bad Request` para un nombre de host desconocido.** En modo local, el servidor solo responde a solicitudes dirigidas a `localhost`, `127.0.0.1`
  o `[::1]` (protección frente a ataques de DNS rebinding). Una solicitud a otro nombre (por ejemplo, el nombre del equipo) recibe un `400` sin más. Configure
  `AllowedHosts` con los nombres que utiliza o use el modo central: consulte [Modos de implementación](../administration/deployment-modes.mdx).
- **Los endpoints OAuth** (`/connect/token`, `/connect/authorize`) devuelven respuestas de error OAuth (`error`, `error_description`), tal como
  exigen las especificaciones de OAuth.

## Páginas relacionadas {#related-pages}

- [API HTTP](./index.md), [Autenticación](./authentication.md), [Versionado y límites](./versioning.md).
- [Diagnóstico](../administration/diagnostics.mdx): el paquete de diagnóstico para informar de problemas.

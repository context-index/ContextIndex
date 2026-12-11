---
title: API HTTP
description: La API HTTP versionada bajo /api/v1, su referencia interactiva en /api/docs, el documento OpenAPI, los grupos de endpoints, las convenciones y ejemplos habituales.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

ContextIndex dispone de una API HTTP JSON bajo **`/api/v1`**. La interfaz web, los scripts, los trabajos de CI y otras herramientas utilizan la misma API: búsqueda,
documentos, el grafo de conocimiento, análisis de impacto, información de los proyectos y estado de indexación para todos los usuarios con acceso de lectura; gestión
de proyectos, chat, supervisión, notificaciones y administración para los usuarios que han iniciado sesión.

Esta sección explica cómo utilizar la API. La referencia de cada endpoint, parámetro y respuesta se encuentra en dos lugares: la
[Referencia de la API](./http-api/reference) de este sitio, generada a partir del documento OpenAPI de esta versión, y la referencia
interactiva de **su propia instancia** en `/api/docs`, generada a partir del código de la versión exacta que ejecuta.

| Página | Contenido |
|---|---|
| Esta página | Dónde se encuentra la referencia, los grupos de endpoints, las convenciones y ejemplos |
| [Autenticación](./authentication.md) | Sesión del navegador, claves de API, tokens de acceso OAuth, el encabezado CSRF y qué rol requiere cada endpoint |
| [Errores](./errors.md) | El formato de detalles del problema y cada problema, estado y código con su causa y solución |
| [Versionado y límites](./versioning.md) | Política de versiones, límites de solicitudes, tamaños de página y límites de tamaño de las solicitudes |
| [Referencia de la API](./http-api/reference) | Cada endpoint con su acceso, parámetros, cuerpos de solicitud y respuesta, códigos de estado y un ejemplo de `curl` |

## La referencia interactiva: /api/docs {#the-interactive-reference-apidocs}

Abra **`http(s)://<your host>/api/docs`** en el navegador, por ejemplo, `http://127.0.0.1:5184/api/docs` en una instalación local. En la
interfaz web, la entrada <span class="ci-ui" data-key="NavApiDocs">Documentación de la API</span> de la navegación lateral y el botón del mismo nombre de la
página <span class="ci-ui" data-key="NavDevelopers">Desarrolladores</span> la abren en una pestaña nueva.

| Propiedad | Comportamiento |
|---|---|
| Quién puede abrirla | Solo las sesiones del navegador con sesión iniciada. Una solicitud con una clave de API o un token OAuth recibe `403`. |
| Qué muestra | Todas las operaciones de `/api/v1`, agrupadas por etiqueta, con descripciones, valores predeterminados, valores permitidos, límites, respuestas de problema y ejemplos realistas con nombre para los parámetros y los cuerpos JSON (el selector de ejemplos rellena la solicitud). |
| Prueba de solicitudes | Las solicitudes se envían desde la propia página. Mientras tenga la sesión iniciada, el navegador adjunta automáticamente su cookie de sesión: el esquema *Cookie* no requiere introducir ningún dato. Para probar una solicitud con una clave de API, seleccione **Bearer** en el panel de autenticación (está preseleccionado) y pegue `cix_…`; si deja vacío el campo Bearer, la solicitud utiliza su sesión. Nada de lo que introduzca se almacena en el navegador. |
| Operaciones que modifican el estado | Incluyen el encabezado obligatorio `X-Requested-With: ContextIndex`, ya rellenado (consulte [el encabezado CSRF](./authentication.md#the-csrf-header)). |
| Sin conexión | La página no carga nada externo a su servidor: ni telemetría, ni agentes de IA, ni integración con MCP, ni fuentes web. |

### Idioma de la referencia {#language-of-the-reference}

La referencia utiliza el **idioma de la interfaz** que haya elegido en ContextIndex (el selector de idioma lo guarda en la cookie de cultura):

- la interfaz de la propia referencia (botones, paneles) se muestra en ese idioma, de derecha a izquierda en árabe;
- las descripciones de la API (introducción, nombres de grupos, resúmenes, descripciones de parámetros y esquemas, títulos de ejemplos) están traducidas:
  la página carga el documento como `/openapi/v1.json?lang=<code>` (`de`, `fr`, `es`, `it`, `pt`, `tr`, `el`, `ar`).

Los elementos destinados al procesamiento automático nunca se traducen: las rutas, los identificadores de operación, los nombres de etiquetas, los nombres de esquemas, los valores de enumeraciones, los nombres de parámetros y los ejemplos
JSON son iguales en todos los idiomas. Sin `lang` (o con `lang=en` o un código desconocido), el documento está en inglés, por lo que los generadores
de código siempre reciben el mismo archivo.

:::note[Los mensajes de error están en inglés]

Los mensajes de las respuestas de error de la API y MCP están en inglés en todos los idiomas; no dependen de `Accept-Language`. La interfaz web
muestra esos mismos mensajes del servicio traducidos.

:::

## El documento OpenAPI {#the-openapi-document}

| | |
|---|---|
| URL | `/openapi/v1.json` (opcionalmente, `?lang=<code>` para obtener las descripciones traducidas) |
| Formato | OpenAPI **3.1** |
| Acceso | Cualquier cliente autenticado: sesión del navegador, clave de API o token de acceso OAuth. Las solicitudes anónimas reciben `401`. |
| Ámbito | Solo la API HTTP bajo `/api/v1`. Los endpoints de formularios del navegador bajo `/account` y `/culture`, el endpoint MCP `/mcp` y los endpoints OAuth bajo `/connect` no forman parte de él. |

En la página <span class="ci-ui" data-key="NavDevelopers">Desarrolladores</span>, el botón <span class="ci-ui">OpenAPI (JSON)</span> lo abre en el navegador. Descárguelo
para un generador de clientes:

```bash
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" -o contextindex-openapi.json http://127.0.0.1:5184/openapi/v1.json
```

El documento declara tres esquemas de seguridad y cada operación enumera los esquemas que acepta:

| Esquema | Tipo | Aceptado por |
|---|---|---|
| `ApiKey` | encabezado `X-Api-Key` | Endpoints de conocimiento y del explorador de grafos; endpoints de gestión y administración con una clave que tenga el ámbito `write` o `admin` |
| `Bearer` | `Authorization: Bearer cix_…` (los tokens de acceso OAuth utilizan el mismo encabezado) | Endpoints de conocimiento y del explorador de grafos; endpoints de gestión y administración con una clave que tenga el ámbito `write` o `admin` |
| `Cookie` | la cookie de sesión del navegador `ContextIndex.Auth` | Todos los endpoints protegidos; el único esquema de los endpoints que exigen una sesión interactiva |

`GET /api/v1/health` no tiene ningún requisito de seguridad. Cada operación también indica quién puede invocarla y su límite de solicitudes en las extensiones
`x-contextindex-access` y `x-contextindex-rate-limit` (consulte [Acceso en el documento OpenAPI](./http-api/reference#openapi-extensions)).

## Grupos de endpoints {#endpoint-groups}

Los grupos son las etiquetas de la referencia. «Lectura» significa cualquier cliente autenticado con acceso de lectura al proyecto (sesión del navegador, clave de API
o token OAuth); «Sesión» significa una sesión del navegador con sesión iniciada o una clave de API con el ámbito `write`. Detalles por rol: [Autenticación](./authentication.md#who-may-call-what).

| Grupo (etiqueta) | Rutas | Acceso | Para qué sirve |
|---|---|---|---|
| [Sistema](./http-api/reference/system) | `GET /api/v1/health` | Anónimo | Sonda de actividad: `{"status": "ok", "product": "ContextIndex", "version": "…"}` |
| [Conocimiento](./http-api/reference/knowledge) | `/api/v1/search`, `/documents/{id}`, `/projects`, `/projects/{projectId}`, `/projects/{projectId}/document`, `/projects/{projectId}/documents`, `/projects/{projectId}/hierarchy`, `/entities`, `/entities/details`, `/tables/{name}`, `/graph/trace`, `/graph/impact`, `/graph/mermaid`, `/indexing/status` | Lectura | Búsqueda, lectura de documentos, búsqueda de entidades, detalles de tablas, rastreos de dependencias, análisis de impacto, diagramas Mermaid, estadísticas de proyectos y estado de indexación |
| [Explorador de grafos](./http-api/reference/graph-explorer) | `/api/v1/graph/explorer/files`, `/architecture`, `/knowledge`, `/cross-project`, `/{view}/mermaid` | Lectura | Los grafos acotados del [Explorador de grafos](../user-guide/graph-explorer.mdx) |
| [Gestión de proyectos](./http-api/reference/project-management) | `/api/v1/manage/projects…` | Sesión | Crear, modificar y eliminar proyectos, poner en cola ejecuciones de indexación y consultar el estado de Git de las carpetas |
| [Indexación](./http-api/reference/indexing) | `/api/v1/manage/runs…` | Sesión | Ejecuciones recientes, cancelación de una ejecución y diagnóstico de indexación |
| [Bases de datos de proyecto](./http-api/reference/project-databases) | `/api/v1/manage/projects/{projectId}/storage…`, `/api/v1/admin/storage…` | Sesión | La base de datos de un proyecto: estado, comprobación de la conexión y traslado a otra base de datos |
| [Claves de API](./http-api/reference/api-keys) | `/api/v1/account/api-keys` | Sesión | Crear, enumerar y revocar sus propias claves de API |
| [Informes](./http-api/reference/reports) | `/api/v1/reports/statistics`, `/summary.html`, `/summary.pdf` | Sesión | Estadísticas y el informe de resumen |
| [Chat](./http-api/reference/chat) | `/api/v1/chat…` | Sesión | Conversaciones del chat de IA (las respuestas se transmiten como `text/event-stream`), memoria y su propio uso del chat |
| [Supervisión](./http-api/reference/monitoring) | `/api/v1/monitoring…` | Sesión | Alertas, análisis de indexación, calidad del conocimiento y registros de ejecución |
| [Mis notificaciones](./http-api/reference/my-notifications) | `/api/v1/account/notifications…` | Sesión | Sus propias preferencias de notificación, Telegram y webhook personal |
| [Administración](./http-api/reference/administration) | `/api/v1/admin/settings`, `/users`, `/permissions`, `/audit`, `/source-policy`, `/models`, `/embedding-profiles`, `/project-embeddings`, `/plugins`, `/updates`, `/usage-statistics`, `/oauth-clients` | Sesión de administrador | Configuración del sistema, usuarios y permisos, registro de auditoría, modelos de embeddings, plugins, actualizaciones, estadísticas de uso y clientes OAuth |
| [Administración del chat](./http-api/reference/chat-administration) | `/api/v1/admin/chat…` | Sesión de administrador | Modelos de chat, descargas, entorno de ejecución, configuración y análisis |
| [Administración de la supervisión](./http-api/reference/monitoring-administration) | `/api/v1/admin/monitoring…` | Sesión de administrador | Panel, recursos, análisis de solicitudes y de MCP, calidad de búsqueda, paquete de diagnóstico y retención |
| [Administración de notificaciones](./http-api/reference/notification-administration) | `/api/v1/admin/notifications…` | Sesión de administrador | Canales, webhooks y entregas |
| [Conectores de bases de datos](./http-api/reference/database-connectors) | `/api/v1/admin/database-connectors…` | Sesión de administrador | La conexión PostgreSQL para las bases de datos de proyecto |
| [Base de datos de gestión](./http-api/reference/management-database) | `/api/v1/admin/database…` | Sesión de administrador | La base de datos de usuarios, configuración y proyectos |
| [Plugins](./http-api/reference/plugins) | `/api/v1/ui-contributions…` | Lectura, Sesión | Páginas, secciones, tarjetas, elementos de la barra superior, ajustes y temas de plugins: contenido, botones y ajustes |

Los endpoints OAuth 2.1 (`/.well-known/…`, `/connect/authorize`, `/connect/token`, `/connect/revoke`, `/connect/register`) dan servicio a los clientes
MCP; se describen en [MCP remoto a través de HTTP](../mcp/remote-mcp.md).

## Convenciones {#conventions}

- **JSON.** Las solicitudes y respuestas son JSON con nombres en `camelCase`; las enumeraciones son cadenas (`"Queued"`, `"keyword"`); las propiedades cuyo valor
  es `null` se omiten de las respuestas. Envíe los cuerpos con `Content-Type: application/json` (de lo contrario, `415`).
- **Otros formatos:** `/api/v1/graph/mermaid` y `/graph/explorer/{view}/mermaid` responden con `text/plain`, `/reports/summary.html` con HTML,
  `/reports/summary.pdf` con un PDF, los endpoints `*.csv` con CSV y la respuesta del chat con `text/event-stream`.
- **Los errores** utilizan el formato de detalles del problema de RFC 9457 (`application/problem+json`) en todos los entornos: consulte [Errores](./errors.md).
- **Sin caché.** Las respuestas de `/api`, `/mcp` y `/connect` incluyen `Cache-Control: no-store`.
- **Autorización por proyecto.** La autorización se comprueba por separado para cada proyecto y los datos se leen de su propia base de datos. Un proyecto que no puede leer
  se comporta como si no existiera (`404`), y una búsqueda en varios proyectos solo devuelve resultados de los proyectos que puede leer.
- **Las operaciones prolongadas** (indexación, traslados de bases de datos, descargas de modelos) inician un trabajo en segundo plano y responden con `202 Accepted`; siga el trabajo mediante
  su endpoint de estado.
- **Parámetros repetidos.** Los parámetros como `project` y `kind` pueden repetirse (`project=shop&project=erp`), con un máximo de 50 valores cada uno.

### Paginación {#pagination}

Se utilizan tres estilos de paginación. Todos se validan: los valores inferiores al mínimo dan lugar a un `400`; los valores superiores al máximo documentado se
**reducen** a ese máximo (sin error).

| Estilo | Parámetros | Usado por | Respuesta |
|---|---|---|---|
| Páginas | `page` (desde 1) y `pageSize` | `/search` (10 por página, como máximo el valor de la configuración del sistema `SearchMaxPageSize`, 50 de forma predeterminada), `/entities` (25, como máximo 100) | `page`, `pageSize`, `totalResults`, `hasMore` (búsqueda); `items`, `hasMore` (entidades) |
| Desplazamiento | `offset` (desde 0) y `limit` | `/projects/{projectId}/documents` (100, como máximo 500), `/manage/runs/diagnostics` (100), las listas de ejecuciones y los registros de supervisión | los elementos, con `total` cuando el endpoint lo incluye |
| Líneas | `startLine`, `endLine`, `maxLines` | `/documents/{id}` y `/projects/{projectId}/document` (400 líneas, como máximo 2000) | `startLine`, `endLine`, `totalLines`, `truncated`, `nextStartLine` |

Todos los valores predeterminados y máximos: [Versionado y límites](./versioning.md#page-sizes).

## Ejemplos {#examples}

Los ejemplos utilizan una clave de API en la variable de entorno `CONTEXTINDEX_KEY` y una instancia local en `http://127.0.0.1:5184`. Cree la
clave en <span class="ci-ui" data-key="NavApiAccess">Acceso a la API</span> en la interfaz web (consulte [Acceso a la API](../user-guide/api-access.mdx)); el secreto se muestra
una sola vez.

### Buscar {#example-search}

```bash
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" \
  "http://127.0.0.1:5184/api/v1/search?q=orders%20cancelled&project=shop-docs&pageSize=5"
```

```powershell
$headers = @{ "X-Api-Key" = $env:CONTEXTINDEX_KEY }
$r = Invoke-RestMethod -Headers $headers "http://127.0.0.1:5184/api/v1/search?q=orders%20cancelled&project=shop-docs&pageSize=5"
$r.results | Select-Object citation, excerpt
```

La respuesta (abreviada):

```json
{
  "query": "orders cancelled", "modeRequested": "hybrid", "modeUsed": "keyword", "page": 1, "pageSize": 5,
  "totalResults": 2, "hasMore": false, "projectsSearched": ["shop-docs"],
  "results": [
    { "documentId": 1099511627777, "projectId": "shop-docs", "projectName": "Shop documentation", "storage": "sqlite",
      "source": "docs", "path": "orders.md", "title": "Orders", "kind": "markdown", "headingPath": "Orders > Cancellation",
      "startLine": 5, "endLine": 7, "excerpt": "An order can be cancelled until it is shipped.", "score": 0.6811,
      "matchedBy": "keyword", "citation": "shop-docs/docs/orders.md:5-7", "alsoFoundIn": [] }
  ],
  "relatedEntities": [ { "key": "table:sales.orders", "kind": "table", "name": "orders", "projectId": "shop-docs" } ],
  "warnings": [], "projects": [ { "id": "shop-docs", "name": "Shop documentation", "storage": "sqlite", "status": "searched" } ],
  "failedProjects": [], "partial": false
}
```

- `mode` puede ser `hybrid` (predeterminado), `keyword` o `semantic`. `modeUsed` indica qué se ha utilizado realmente: sin un modelo de embeddings, la búsqueda
  híbrida recurre a la búsqueda por palabras clave.
- Sin `project`, se busca en todos los proyectos con acceso de lectura, cada uno en su propia base de datos. Cuando no se puede leer la base de datos de un proyecto, la
  búsqueda sigue respondiendo: ese proyecto aparece en `failedProjects`, su entrada en `projects` tiene `"status": "failed"` y `partial` es
  `true`.
- Otros filtros: `kind` (tipos de documento, repetible), `branch`, `pathPrefix`, `approvedOnly`, `committedOnly`, `includeLinked`,
  `collapseDuplicates`.
- Mientras hay un plugin reordenador de búsqueda seleccionado para los proyectos, `reranking` indica si reordenó los primeros resultados
  (`status` `applied`, `fallback` o `skipped`, con `reranker`, `name`, `candidates`, `durationMs` y `reason`); los resultados reordenados
  llevan `reranked` y `rerankScore`. Consulte [Reordenación](./user-guide/search#reranking).

### Leer un documento {#example-document}

Por identificador (de un resultado de búsqueda) o por proyecto y ruta:

```bash
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" "http://127.0.0.1:5184/api/v1/documents/1099511627777?startLine=1&maxLines=200"
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" "http://127.0.0.1:5184/api/v1/projects/shop-docs/document?path=docs/orders.md"
```

`path` es `<source folder name>/<relative path>` o solo la ruta relativa. La respuesta contiene `document` (metadatos), `content` y los
campos de paginación; cuando `truncated` es `true`, solicite la siguiente parte con `startLine=<nextStartLine>`. `outline=true` devuelve el esquema
del documento.

### Análisis de impacto {#example-impact}

```bash
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" "http://127.0.0.1:5184/api/v1/graph/impact?key=table:sales.orders&diagram=true"
```

```powershell
Invoke-RestMethod -Headers $headers "http://127.0.0.1:5184/api/v1/graph/impact?key=table:sales.orders&depth=3"
```

`key` es una clave de entidad (`table:sales.orders`) o un nombre; busque las claves con `GET /api/v1/entities?name=orders`. Un nombre que coincida con varias
entidades da lugar a un `409` con los `candidates` entre los que elegir (consulte [Errores](./errors.md#ambiguous-entity)). De forma predeterminada se utilizan las relaciones verificadas y documentadas;
`minimumCertainty=inferred` (o `includeInferred=true`) añade las inferidas. `diagram=true` añade un diagrama
Mermaid.

### Iniciar la indexación {#example-indexing}

Poner en cola una ejecución de indexación es una operación de **gestión**: requiere el permiso de gestión del proyecto, con una sesión del navegador con sesión iniciada
y el encabezado CSRF o con una clave de API que tenga el ámbito `write` (una clave de solo lectura recibe `403`). Para la indexación desatendida, utilice una clave así, la programación de indexación del proyecto o la línea de comandos
([contextindex index](../cli/index-command.md)).

Un script puede iniciar sesión como lo hace el navegador (con una cuenta local; no es posible con el inicio de sesión único):

```powershell
$base = "http://127.0.0.1:5184"
$login = Invoke-WebRequest "$base/account/login" -SessionVariable session
$token = ($login.InputFields | Where-Object name -eq "__RequestVerificationToken").value
Invoke-WebRequest "$base/account/login" -WebSession $session -Method Post -Body @{
  "__RequestVerificationToken" = $token; userName = "admin"; password = $env:CONTEXTINDEX_PASSWORD } | Out-Null

$run = Invoke-RestMethod "$base/api/v1/manage/projects/shop-docs/index" -WebSession $session -Method Post `
  -Headers @{ "X-Requested-With" = "ContextIndex" } -ContentType "application/json" -Body '{"fullRebuild": false}'
$run.status   # Queued
```

La respuesta es `202 Accepted` con la ejecución (`id`, `status` `Queued`, `trigger` `Api`). `{"fullRebuild": true}` reconstruye todo el
índice. Siga la ejecución con `GET /api/v1/indexing/status?projectId=shop-docs` (también con una clave de API) o
`GET /api/v1/manage/runs?projectId=shop-docs`.

El encabezado `Location` de la respuesta apunta a `GET /api/v1/monitoring/indexing/runs/{runId}`: el estado de la ejecución, los tiempos y el
progreso en tiempo real, con una sesión del navegador o una clave con el ámbito `write` (al igual que *reintentar archivos fallidos*). La creación de un proyecto (`POST /api/v1/manage/projects`) responde con
`Location` `GET /api/v1/manage/projects/{id}`, la de una consulta de referencia con `GET /api/v1/admin/monitoring/reference-queries/{id}` y la de un webhook
del sistema con `GET /api/v1/admin/notifications/webhooks/{id}`; todos ellos responden.

### C# {#example-csharp}

```csharp
using var http = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:5184") };
http.DefaultRequestHeaders.Add("X-Api-Key", Environment.GetEnvironmentVariable("CONTEXTINDEX_KEY"));
var search = await http.GetFromJsonAsync<JsonElement>("/api/v1/search?q=Orders&mode=hybrid&pageSize=5");
foreach (var hit in search.GetProperty("results").EnumerateArray())
    Console.WriteLine($"{hit.GetProperty("citation")}  {hit.GetProperty("excerpt")}");
```

## Páginas relacionadas {#related-pages}

- [Autenticación](./authentication.md), [Errores](./errors.md), [Versionado y límites](./versioning.md).
- [Acceso a la API](../user-guide/api-access.mdx): creación de claves de API en la interfaz web.
- [MCP](../mcp/index.md): el mismo conocimiento para agentes de programación a través del Model Context Protocol.
- [Referencia de la CLI](../cli/index.md): indexación y búsqueda desde la línea de comandos.

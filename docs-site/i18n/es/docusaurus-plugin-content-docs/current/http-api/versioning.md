---
title: Versionado y límites
description: La versión de la API y las reglas de compatibilidad, los límites de solicitudes y su configuración, los tamaños de página, los límites de tamaño de las solicitudes y las operaciones de larga duración.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

## Versiones {#versions}

La versión de la API forma parte de la ruta: **`/api/v1`**. Es la única versión; el documento OpenAPI es `/openapi/v1.json`.

La API se versiona junto con el producto. ContextIndex sigue el [versionado semántico](https://semver.org): una única versión describe
todo el producto, y la interfaz web, la API HTTP, ambos transportes MCP, la CLI y la imagen de contenedor de una compilación llevan la misma
versión. `GET /api/v1/health` (anónimo) indica qué versión ejecuta un servidor:

```json
{ "status": "ok", "product": "ContextIndex", "version": "0.9.0-beta.1" }
```

| Versión | Qué puede cambiar en la API |
|---|---|
| **MAJOR** (`2.0.0`) | Cambios incompatibles en la API HTTP, las herramientas MCP, la configuración o la API de plugins |
| **MINOR** (`1.3.0`) | Nuevas funciones: nuevos endpoints, nuevos parámetros opcionales, nuevas propiedades de respuesta |
| **PATCH** (`1.2.4`) | Solo correcciones |

:::warning[Beta pública: versiones 0.x]

Mientras la versión mayor sea `0` (`0.9.0`, `0.10.0`, …), ContextIndex es una beta pública: aún pueden producirse cambios incompatibles en una
versión MINOR. Estos se señalan en el CHANGELOG (en la aplicación: <span class="ci-ui" data-key="ChatOriginReleaseNotes">Notas de la versión</span>). Las reglas anteriores se aplican a partir de
`1.0.0`.

:::

ContextIndex no envía encabezados de obsolescencia ni de retirada. Para mantener la compatibilidad:

- lea las notas de la versión antes de actualizar y compruebe la versión con `/api/v1/health`;
- genere los clientes a partir del documento `/openapi/v1.json` de la versión que ejecute (se genera a partir del código de esa versión);
- ignore las propiedades de respuesta que su cliente no reconozca: pueden aparecer nuevas propiedades en las versiones MINOR, y las propiedades cuyo valor sea
  `null` se omiten de las respuestas.

## Límites de frecuencia {#rate-limits}

Los límites de solicitudes protegen al servidor frente a scripts descontrolados y a intentos de adivinar contraseñas y tokens. Una solicitud rechazada recibe `429` con
`Retry-After` (segundos) y, para quienes realizan llamadas a la API, MCP y OAuth, una [respuesta de problema](./errors.md#too-many-requests).

| Política | Se aplica a | Partición | Predeterminado | Configuración (`ContextIndex:RateLimiting:…`) |
|---|---|---|---|---|
| API | Todos los endpoints de `/api/v1` excepto `/health` y la administración de plugins; el endpoint MCP `/mcp` | Clave de API; si no, usuario; si no, dirección del cliente | Cubeta de tokens: admite **240** solicitudes (`ApiBurst`, de forma predeterminada un minuto completo), se repone con **240** tokens cada minuto (`ApiRequestsPerMinute`), sin superar nunca la capacidad de la cubeta; hasta **20** solicitudes adicionales esperan en una cola (`ApiQueueLimit`) | `ApiRequestsPerMinute` (valor predeterminado: `ContextIndex:RemoteMcp:RequestsPerMinute`, que es `240`), `ApiBurst` (valor predeterminado: el mismo que `ApiRequestsPerMinute`; un valor explícito tiene prioridad), `ApiQueueLimit` (`20`) |
| Administración de plugins | `/api/v1/admin/plugins…` | Clave de API; si no, usuario; si no, dirección del cliente | **30** solicitudes por minuto (ventana fija, sin cola) | `PluginAdminRequestsPerMinute` |
| Inicio de sesión | El formulario de inicio de sesión, la configuración inicial, el registro dinámico de clientes (`/connect/register`) | Dirección del cliente | **10** intentos cada **5 minutos** (ventana fija) | `AuthPermitLimit`, `AuthWindow` (`00:05:00`) |
| OAuth | `/connect/authorize`, `/connect/token`, `/connect/revoke` | Dirección del cliente | **60** solicitudes por minuto (ventana fija) | – (fijo) |

- **Partición.** Cada clave de API tiene su propia cuota, independiente de las demás claves de su propietario y de la sesión del navegador de este. Las solicitudes
  sin clave se contabilizan por usuario; las solicitudes anónimas, por dirección del cliente. En modo central, detrás de un proxy inverso, la dirección del cliente se
  obtiene de `X-Forwarded-For` solo para los proxies de confianza (`ContextIndex:TrustedProxies`, `ContextIndex:TrustedNetworks`).
- **Un minuto completo de una vez.** De forma predeterminada, quien realiza las llamadas puede enviar las 240 solicitudes de un minuto sin esperar. Las versiones anteriores establecían la capacidad de la cubeta
  en la mitad del límite por minuto, por lo que las solicitudes se rechazaban tras 120 llamadas; establezca `ApiBurst` explícitamente si desea que las ráfagas breves sean
  menores que el límite por minuto.
- **Las solicitudes en cola esperan.** Cuando la cubeta está vacía, hasta `ApiQueueLimit` solicitudes de quien realiza las llamadas esperan (las más antiguas primero) hasta la
  siguiente reposición, lo que puede tardar hasta un minuto. Los clientes con tiempos de espera cortos las perciben como tiempos de espera agotados, en lugar de como `429`.
- **Sin límite:** `GET /api/v1/health`, `/openapi/v1.json`, `/api/docs` y las páginas de la interfaz web. Las búsquedas, los análisis de impacto
  y los informes de la interfaz web se ejecutan dentro de la conexión del navegador y tienen su propio límite: como máximo 4 al mismo tiempo por usuario
  (`InteractiveConcurrency`); las operaciones adicionales se ponen en cola y, cuando se supera la capacidad de la cola, la interfaz muestra
  <span class="ci-msg">Too many operations are running for your account. Please wait and try again.</span>
- **Los cambios** en estos ajustes surten efecto tras reiniciar.
- Las solicitudes rechazadas se contabilizan en el análisis de solicitudes (`rateLimited`); consulte [Análisis de la API](../user-guide/api-analytics.mdx).

:::tip[Muchas solicitudes desde un solo script]

Asigne a cada script o trabajo de CI su propia clave de API: tendrá su propia cuota y el análisis mostrará cuál la ha utilizado. Lea `Retry-After` y espere
el tiempo indicado; no vuelva a intentarlo inmediatamente. Cuando un único trabajo necesite realmente más solicitudes, aumente `ApiRequestsPerMinute`; `ApiBurst` adopta ese valor salvo que lo establezca explícitamente.

:::

Ejemplo de configuración (variables de entorno del host web):

```bash
ContextIndex__RateLimiting__ApiRequestsPerMinute=600
ContextIndex__RateLimiting__ApiBurst=300      # optional: by default the bucket holds 600, a whole minute
ContextIndex__RateLimiting__ApiQueueLimit=50
```

Todas las claves de configuración: [Referencia de configuración](../administration/configuration-reference.mdx).

## Tamaños de página {#page-sizes}

Los valores inferiores al mínimo devuelven un `400`; los valores superiores al máximo se reducen al máximo sin generar un error.

| Endpoint | Parámetros | Predeterminado | Máximo |
|---|---|---|---|
| `GET /api/v1/search` | `page` (a partir de 1), `pageSize` | 10 por página (ajuste del sistema `SearchDefaultPageSize`) | 50 (ajuste del sistema `SearchMaxPageSize`) |
| `GET /api/v1/entities` | `page`, `pageSize` | 25 | 100 |
| `GET /api/v1/documents/{id}`, `GET /api/v1/projects/{projectId}/document` | `startLine`, `endLine`, `maxLines` | 400 líneas | 2000 líneas |
| `GET /api/v1/projects/{projectId}/documents` | `offset`, `limit` | 100 | 500 |
| `GET /api/v1/projects/{projectId}/hierarchy` | `maxDepth`, `maxNodes` | 6 niveles, 500 secciones | – |
| `GET /api/v1/entities/details` | `limit` (relaciones por dirección) | 50 | – |
| `GET /api/v1/graph/trace`, `/graph/impact`, `/graph/mermaid` | `depth`, `maxNodes` | 3 niveles (`GraphDefaultDepth`), 100 nodos (`GraphDefaultNodeLimit`) | 8 niveles (`GraphMaxDepth`), 1000 nodos (`GraphMaxNodeLimit`) |
| `GET /api/v1/graph/explorer/…` | `maxNodes`, `maxEdges`, `depth`, `expand` | 1–2 niveles; cuatro aristas por nodo | los límites del grafo establecidos en los ajustes del sistema; como máximo 40 valores de `expand` |
| `GET /api/v1/indexing/status` | – | las 20 ejecuciones más recientes | – |
| `GET /api/v1/manage/runs` | `limit` | 50 | – |
| `GET /api/v1/manage/runs/diagnostics` | `offset`, `limit` | 100 | – |
| `GET /api/v1/monitoring/indexing/runs` | `offset`, `limit` | 50 | – |
| `GET /api/v1/monitoring/indexing/runs/{runId}/log` | `offset`, `limit` | 200 | – |
| `GET /api/v1/monitoring/notifications` | `limit` | 100 | – |
| `GET /api/v1/admin/audit` | `limit` | 200 | 2000 |
| `GET /api/v1/admin/notifications/deliveries` | `limit`, `before` | 100 | – |
| `GET /api/v1/admin/storage/jobs` | `limit` | 50 | – |
| `GET /api/v1/admin/monitoring/resources/live` | `seconds` | 300 | 900 |
| `GET /api/v1/reports/statistics` y los informes | `days` | 30 | 3660 |

Los ajustes del sistema se modifican en [Configuración](../administration/settings.mdx). Los parámetros de cada endpoint, con sus valores predeterminados y
límites, también figuran en `/api/docs`.

## Límites de tamaño de las solicitudes {#request-size-limits}

| Qué | Límite |
|---|---|
| Parámetros de consulta repetidos (`project`, `kind`, `relationKind`, …) | 50 valores por parámetro |
| Texto de búsqueda `q` | 1000 caracteres |
| Cuerpos JSON de la administración de plugins | 16 384 bytes (16 KB) |
| Archivos de licencia de plugins | 64 KB |
| Paquetes de plugins (`.cipkg`) | `ContextIndex:Plugins:MaxPackageSizeMegabytes`, valor predeterminado 64 MB (1–512) |
| Notas de memoria del chat | 20 000 caracteres |
| Cualquier otro cuerpo de solicitud | El límite predeterminado del servidor web (30 000 000 bytes, aproximadamente 28.6 MB) |

Las solicitudes de mayor tamaño reciben una respuesta `413`; consulte [Errores](./errors.md#too-large).

## Operaciones de larga duración y tiempos de espera {#long-running-operations}

La API no establece un tiempo de espera propio para las solicitudes. Las operaciones que tardan mucho no mantienen abierta la solicitud: inician un trabajo en segundo plano y responden
con `202 Accepted` y el trabajo, cuyo estado puede consultar periódicamente a continuación.

| Operación | Inicio | Seguimiento |
|---|---|---|
| Ejecución de indexación | `POST /api/v1/manage/projects/{id}/index` | `GET /api/v1/indexing/status?projectId=…`, `GET /api/v1/manage/runs` |
| Traslado de un proyecto a otra base de datos | `POST /api/v1/manage/projects/{projectId}/storage/change` | `GET /api/v1/admin/storage/jobs/{id}` (el encabezado `Location`) |
| Descarga de un modelo de embeddings | `POST /api/v1/admin/models/{id}/download` | `GET /api/v1/admin/models` |
| Descarga de un modelo de chat | `POST /api/v1/admin/chat/downloads` | `GET /api/v1/admin/chat/downloads` |
| Descarga de una actualización | `POST /api/v1/admin/updates/download` | `GET /api/v1/admin/updates/download` |

Una respuesta de chat se transmite progresivamente a través de la solicitud abierta (`text/event-stream`); al cerrar la conexión, se detiene la generación y se guarda la respuesta
parcial como detenida. Las consultas al grafo están acotadas por los límites de nodos, aristas y profundidad indicados anteriormente, no por el tiempo; si un resultado alcanza un límite, lo indica en
su información de completitud (`truncated`, `depthLimitReached`).

## Páginas relacionadas {#related-pages}

- [API HTTP](./index.md), [Autenticación](./authentication.md), [Errores](./errors.md).
- [Referencia de configuración](../administration/configuration-reference.mdx) y [Configuración](../administration/settings.mdx).
- [Análisis de la API](../user-guide/api-analytics.mdx): solicitudes, fallos y llamadas limitadas por frecuencia.

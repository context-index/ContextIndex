---
title: Referencia de herramientas
description: Todas las herramientas MCP de ContextIndex con sus argumentos (tipo, valor predeterminado, límites), sus campos de resultado y sus mensajes de error, además de las claves de entidad, la certeza y los filtros de evidencias que comparten las herramientas de grafo.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

ContextIndex registra las **herramientas integradas** que se enumeran a continuación; todas ellas son de solo lectura. Son las mismas en el servidor stdio local y
en el endpoint remoto `/mcp`, y la página [Integraciones y MCP](./connect-a-client.md#the-integrations-mcp-page) las enumera en
<span class="ci-ui" data-key="McpTools">Herramientas MCP</span>. Las herramientas de los plugins solo se enumeran junto a ellas mientras un administrador tenga habilitado un
proveedor con licencia; consulte [Herramientas de plugins](#plugin-tools).
Esta página describe cada argumento y cada campo de resultado tal como los implementa el servidor. Las descripciones de las herramientas entre comillas son las que
reciben los agentes en `tools/list`.

Cuando un analizador indica un proyecto vinculado, `get_entity_relationships` incluye `otherProjectId` en la relación resuelta y las aristas del grafo incluyen `targetProjectId`. Estos campos identifican el proyecto cuando la misma clave existe en varios proyectos. El explorador de grafos y `get_cross_project_map` muestran el destino resuelto cuando tienes acceso de lectura a ambos proyectos.

## De un vistazo {#at-a-glance}

| Herramienta | Respuestas | Pregunta habitual |
|---|---|---|
| [`search_documentation`](#search_documentation) | Secciones de la documentación de ContextIndex, con enlaces a las páginas | «¿Cómo añado un proyecto en el panel de control?» |
| [`search_knowledge`](#search_knowledge) | Pasajes de documentación y código, con citas | «¿Dónde se cambia el estado del pedido?» |
| [`get_document`](#get_document) | El texto de un documento, por intervalos de líneas | «Muestre las líneas 40–80 de schema.sql.» |
| [`get_json_value`](#get_json_value) | Un valor de un documento JSON mediante JSON Pointer, sin leer el archivo | «¿Cuál es el resultado del caso 12 en evidence.json?» |
| [`get_document_hierarchy`](#get_document_hierarchy) | El árbol numerado de la documentación (1, 1.1, 1.1.2 …) | «¿Qué hay dentro del capítulo 1.2?» |
| [`get_table_details`](#get_table_details) | Columnas, claves, índices, desencadenadores y usos de una tabla o vista | «¿Cómo es la tabla Orders y qué elementos escriben en ella?» |
| [`find_entities`](#find_entities) | Entidades por nombre: tablas, clases, métodos, endpoints, funcionalidades … | «¿Existe una clase llamada PaymentService?» |
| [`get_entity_relationships`](#get_entity_relationships) | Las definiciones y relaciones directas de una entidad | «¿A qué llama OrderService y qué llama a OrderService?» |
| [`trace_dependencies`](#trace_dependencies) | Un grafo de dependencias de varios niveles | «¿De qué depende el proceso de compra, hasta tres niveles de profundidad?» |
| [`analyze_impact`](#analyze_impact) | Qué puede verse afectado por un cambio, agrupado por tipo | «¿Qué deja de funcionar si cambio la tabla Orders?» |
| [`get_impact_diagram`](#get_impact_diagram) | Un diagrama de flujo Mermaid de las relaciones | «Dibuje qué elementos utilizan Orders.» |
| [`get_project_structure`](#get_project_structure) | Subproyectos, soluciones, dependencias, puntos de entrada, pruebas y árbol de carpetas | «¿Qué proyectos contiene la solución?» |
| [`get_project_information`](#get_project_information) | Proyectos, carpetas de origen, estado de Git, enlaces y estadísticas | «¿Qué proyectos están indexados?» |
| [`get_indexing_status`](#get_indexing_status) | Si el índice está actualizado, la ejecución en curso por etapa y por trabajador con tiempo restante estimado, ejecuciones en pausa y recientes, estado del índice vectorial y problemas | «¿Está actualizado el índice?» |
| [`get_architecture_map`](#get_architecture_map) | Módulos, servicios, controladores, acceso a datos y su comunicación | «Muestre la arquitectura del backend.» |
| [`get_file_dependencies`](#get_file_dependencies) | De qué depende un archivo y qué depende de él | «¿Qué elementos utilizan Orders.cs?» |
| [`get_cross_project_map`](#get_cross_project_map) | Relaciones entre proyectos | «¿Cómo se conectan la aplicación móvil y la API?» |
| [`get_token_usage_summary`](#get_token_usage_summary) | Los tokens que devolvió el índice y los tokens que un cliente habría leído sin él, por día y canal | «¿Cuántos tokens ahorró el índice este mes?» |
| [`get_build_state`](#get_build_state) | Si este host es una compilación oficial, de desarrollo o modificada | «¿Es esta una compilación oficial?» |
| [`list_ui_contributions`](#list_ui_contributions) | Las páginas, secciones, tarjetas y ajustes que los plugins añaden a la interfaz | «¿Qué páginas añade el plugin de análisis?» |
| [`list_plugin_data`](#list_plugin_data) | Lo que los plugins han guardado en su almacén de datos, por plugin o entrada por entrada | «¿Cuántos datos ha guardado cada plugin?» |
| [`export_plugin_data`](#export_plugin_data) | Las entradas guardadas de un plugin con sus valores | «Exporte lo que el plugin de revisión guardó para este proyecto.» |

## Prompt y recursos {#prompt-and-resources}

Además de las herramientas, el servidor ofrece un **prompt** y **recursos** para los pasajes que cita. Ambos están siempre activos, en el servidor stdio
y en `/mcp`; no hay ningún ajuste para ellos. Consulta [Fuentes con enlaces en asistentes de programación](./clickable-citations.md) para saber cómo los muestran
los clientes.

- **Prompt `cite_sources`** ("Answer with numbered, clickable sources.", sin argumentos). `prompts/list` lo enumera y `prompts/get`
  devuelve un mensaje que pide al agente que cite fuentes numeradas en el orden de las evidencias con los enlaces Markdown `file:line` en los que se puede
  hacer clic que se le proporcionan, dando preferencia al archivo local cuando está disponible y, después, al panel indexado. La misma frase forma parte de las
  [instrucciones del servidor](./index.md#what-the-server-tells-the-agent).
- **Plantilla de recurso** `contextindex://project/{projectId}/file/{+path}` (nombre `Indexed file`, `text/plain`), enumerada por
  `resources/templates/list`. `resources/read` acepta una URI de este tipo con un fragmento de líneas opcional (`#L12` o `#L12-L40`) y devuelve el
  texto indexado de esas líneas (como máximo unos 4 MB; de lo contrario, <span class="ci-msg">This indexed passage is too large. Request a smaller line
  range.</span>). Los pasajes desconocidos, sin acceso de lectura o modificados responden con el error de protocolo <span class="ci-msg">Indexed file not found.</span> Se
  aplican los permisos de proyecto del solicitante, igual que en las herramientas. No hay una lista fija de recursos: las URI proceden de las citas.
- **Citas en los resultados de las herramientas.** Consulta [Cómo se devuelven los resultados](#result-format).

## Cómo se devuelven los resultados {#result-format}

- Cada llamada devuelve **un bloque de contenido de texto** con un documento JSON (nombres en camelCase, valores de enumeración en minúsculas). Los campos cuyo valor
  es `null` se omiten. `get_impact_diagram` es la excepción: su texto es el propio código fuente Mermaid.
- Las herramientas que devuelven evidencias (`search_knowledge`, `get_document`, `get_json_value`, `get_document_hierarchy`, `get_table_details`,
  `find_entities`, `get_entity_relationships`, `trace_dependencies`, `analyze_impact`, `get_impact_diagram`, `get_project_structure`,
  `get_architecture_map`, `get_file_dependencies`, `get_cross_project_map`) añaden al documento JSON un array numerado `citations` y
  devuelven el mismo documento como `structuredContent` (para `get_impact_diagram`: `mermaid` más `citations`). Cada cita tiene `id`,
  `projectId`, `source`, `path`, `startLine`, `endLine`, `citation`, el `resourceUri` del pasaje y, cuando están disponibles, `dashboardUrl`,
  `localUri` (una copia local coincidente entre las carpetas de trabajo del cliente), `freshness`, `excerpt` y un enlace Markdown ya preparado
  (`markdown`). Las primeras 20 citas también siguen al texto como bloques `resource_link`. Los enlaces que aparecen dependen de la opción que el usuario
  eligió en el perfil (archivo local, panel o ambos); consulte [Fuentes con enlaces](./clickable-citations.md). Las demás herramientas solo devuelven el
  texto JSON. No hay `outputSchema`.
- Cada ubicación incluye el proyecto, la carpeta de origen (`source`), la ruta relativa a esa carpeta y las líneas numeradas a partir de 1. Los resultados de búsqueda
  también incluyen una `citation` ya preparada (`project/source/path:start-end`).
- Los resultados solo contienen proyectos que el solicitante puede leer (todos los proyectos habilitados en el caso del servidor stdio local).

## Conceptos comunes {#common-concepts}

### Claves y nombres de entidad {#entity-keys}

Las herramientas de grafo aceptan un argumento `entity` (o `table`): una **clave** devuelta por otras herramientas o un **nombre**.

| Entrada | Ejemplo | Resolución |
|---|---|---|
| Clave | `table:sales.orders`, `type:shop.backend.order`, `endpoint:get /api/orders/{id}`, `feature:order management`, `module:billing` | Clave exacta. Las claves SQL se normalizan (`table:dbo.Orders` → `table:dbo.orders`). Las claves pueden contener espacios. |
| Nombre | `Orders`, `OrderService` | Coincidencia de nombre sin distinguir entre mayúsculas y minúsculas. Si no hay coincidencias, se prueba el nombre como clave de tabla, vista, tipo y funcionalidad. |
| Nombre cualificado | `dbo.Orders`, `sales.Orders` | Se busca una coincidencia con el último segmento y después se compara con la parte final cualificada. |

Los documentos y las secciones no se resuelven por nombre. Cuando un nombre coincide con varias entidades y ninguna constituye claramente una definición más sólida, la
llamada falla e incluye los candidatos, por ejemplo:
<span class="ci-msg">'Orders' matches 2 entities. Use one of the keys. Candidates: table:archive.orders (table, schema.sql:3), table:sales.orders (table, schema.sql:9)</span>
(un máximo de 25 candidatos). Repite la llamada con una de las claves o restringe `projectIds`. Una clave o un nombre de entidad debe tener entre 1 y 512 caracteres.

### Certeza {#certainty}

| Valor | Significado |
|---|---|
| `verified` | Demostrado por un analizador o compilador (restricción DDL, símbolo de Roslyn resuelto, manifiesto de compilación) |
| `documented` | Declarado explícitamente en la documentación (tablas estructuradas, diagramas, metadatos iniciales, DDL documentado, enlaces) |
| `inferred` | Heurístico (coincidencia de nombre, mención en el texto, convención de nomenclatura): solo una relación potencial |
| `unknown` | Destino o naturaleza sin determinar: referencias sin resolver o ambiguas |

De forma predeterminada, las herramientas de grafo utilizan hechos **verificados y documentados**. `includeInferred=true` añade los inferidos;
`minimumCertainty` (`verified`, `documented` o `inferred`) establece explícitamente el nivel mínimo de certeza y **prevalece sobre** `includeInferred`.
`minimumCertainty=verified` conserva únicamente los hechos demostrados a partir del código o del DDL; los hechos excluidos se contabilizan en las notas sobre la integridad del resultado. Cada
resultado de grafo indica los niveles utilizados en `includedCertainty` (por ejemplo, `verified,documented`).

Las relaciones también incluyen una `resolution`: `exact`, `name` (resuelta solo por nombre), `ambiguous`, `unresolved`, `external` o `pending`.

### Filtros de evidencias {#common-filters}

La mayoría de las herramientas aceptan los mismos tres filtros. Se aplican a los **documentos que aportan evidencia** de un hecho: las entidades y las relaciones se almacenan
una vez por cada documento en el que se han encontrado, y un hecho se incluye cuando al menos uno de sus documentos de evidencia supera los filtros. Por tanto, una relación encontrada en un
archivo confirmado y en una copia sin confirmar supera `committedOnly` a través del archivo confirmado, y solo se devuelve esa
evidencia.

| Argumento | Tipo | Predeterminado | Efecto |
|---|---|---|---|
| `branch` | string | – | Solo hechos con evidencias procedentes de documentos indexados de esta rama de Git. |
| `approvedOnly` | boolean | `false` | Solo hechos con evidencias procedentes de carpetas de origen aprobadas (centrales); se excluyen las copias de trabajo locales. |
| `committedOnly` | boolean | `false` | Solo hechos con evidencias procedentes de contenido confirmado; se excluyen los cambios locales sin confirmar. |

Cada ubicación de evidencia (`evidence`, `location`, `primaryLocation`) incluye `scope` (`local` o `approved`), `branch`, `commit` y
`uncommitted`. Los resultados cuyas evidencias proceden **únicamente** de contenido sin confirmar se etiquetan con `uncommittedOnly: true`, los resultados con evidencias exclusivamente locales,
con `localOnly: true`, y los elementos afectados a los que se llega únicamente a través de esas relaciones, con `pathUncommitted: true`. Sin filtros, los hechos locales y
sin confirmar se incluyen y se etiquetan, de modo que el desarrollador puede ver el efecto de su copia de trabajo; los agentes que deben basarse en
conocimientos revisados pasan `approvedOnly=true` y/o `committedOnly=true`.

### Objetos de resultado compartidos {#shared-objects}

**Ubicación** (`primaryLocation`, `location`, `evidence`): `documentId`, `projectId`, `source`, `path`, `startLine`, `endLine`,
`certainty`, `scope`, `branch`, `commit`, `uncommitted`.

**Resumen de entidad** (en `find_entities`, `get_entity_relationships`, `get_table_details`): `key`, `kind`, `name`, `qualifiedName`,
`projects`, `primaryLocation`, `definitions` (número de definiciones), `certainty` (la más alta), `uncommittedOnly`, `localOnly`.

**Definición**: `location`, `signature`, `description`, `properties` (por ejemplo, `{"schema": "sales"}`), `origin`.

**Relación** (en `get_entity_relationships`, `get_table_details`): `kind` (por ejemplo, `foreign_key`, `calls`, `reads`, `writes`,
`maps_to`, `on_table`), `direction` (`outgoing` o `incoming`), `otherKey`, `otherName`, `otherKind`, `certainty`, `resolution`,
`evidence`, `description`, `crossProject`, `uncommittedOnly`, `localOnly`.

**Nodo del grafo** (en `trace_dependencies`, `analyze_impact`): `key`, `kind`, `name`, `projects`, `distance` (pasos desde el inicio),
`resolved`, `location`, `uncommittedOnly`, `localOnly`.

**Arista del grafo**: `from`, `to`, `kind`, `certainty`, `resolution`, `evidence`, `crossProject`, `uncommittedOnly`, `localOnly`.

**Integridad del resultado** (herramientas de grafo): `truncated`, `unresolvedReferences`, `ambiguousReferences`, `excludedInferredEdges`, `cyclesDetected`,
`notes` (explicaciones en lenguaje natural, como <span class="ci-msg">The node limit was reached; the result is truncated.</span>) e
`isComplete` (true cuando no se ha truncado nada ni hay referencias sin resolver o ambiguas).

**Grafo del explorador** (`get_architecture_map`, `get_file_dependencies`, `get_cross_project_map`):

| Campo | Contenido |
|---|---|
| `view` | `architecture`, `files` o `cross-project` |
| `nodes[]` | `id` (estable dentro de la vista, por ejemplo, `m:shop/backend`; páselo en `expand`), `kind`, `category`, `label`, `key`, `projectId`, `parent`, `isGroup`, `collapsed`, `memberCount`, `counts` (miembros por tipo), `summary`, `role`, `roleCertainty`, `certainty`, `location`, `resolved`, `focus`, `distance`, `expandable`, `storage`, `status`, `uncommittedOnly`, `localOnly`, `properties` |
| `edges[]` | `id`, `source`, `target`, `kind`, `certainty`, `verified`, `inferredOnly`, `resolution`, `count` (relaciones agregadas en la arista), `aggregated`, `crossProject`, `crossBoundary` (entre módulos o proyectos), `inCycle`, `declared`, `uncommittedOnly`, `localOnly`, `evidence[]` (`location`, `fromKey`, `toKey`, `fromName`, `toName`, `kind`, `certainty`, `resolution`, `origin`, `description`) |
| `focusId` | El nodo del archivo o proyecto en el que se centra la vista |
| `cycles` | Listas de identificadores de nodos que forman un ciclo |
| `completeness` | `truncated`, `nodeLimit`, `edgeLimit`, `omittedNodes`, `omittedEdges`, `filteredNodes`, `depthLimitReached`, `scanLimitReached`, `unresolvedReferences`, `excludedInferred`, `cyclesDetected`, `notes`, `isComplete` |
| `includedCertainty` | Los niveles de certeza utilizados |
| `projects`, `failedProjects`, `partial` | Los proyectos incluidos (`id`, `name`, `storage`, `status`: `searched` o `failed`), aquellos cuya base de datos ha fallado y si el resultado es parcial |
| `nodeKinds`, `relationKinds`, `branches` | Los tipos y las ramas presentes (para filtrar) |
| `elapsedMs`, `generation` | Duración y generación del índice a partir de la cual se ha creado el resultado |

### Límites {#limits}

| Límite | Predeterminado | Máximo | Ajuste |
|---|---|---|---|
| Resultados de búsqueda por página | 10 | 50 | `SearchDefaultPageSize`, `SearchMaxPageSize` |
| Resultados de búsqueda paginables | – | los primeros 1000 | – |
| `find_entities` por página | 25 | 100 | – |
| Profundidad del grafo (`trace_dependencies`, `analyze_impact`, `get_impact_diagram`) | 3 | 8 | `GraphDefaultDepth`, `GraphMaxDepth` |
| Nodos del grafo (`trace_dependencies`, `analyze_impact`) | 100 | 1000 | `GraphDefaultNodeLimit`, `GraphMaxNodeLimit` |
| Nodos del explorador (`get_architecture_map`, `get_file_dependencies`, `get_cross_project_map`) | 150 | 1000 (`GraphMaxNodeLimit`) | aristas: cuatro por nodo |
| `get_entity_relationships` por dirección | 50 | 500 | – |
| Líneas de `get_document` por llamada | 400 | 2000 | – |
| Nodos / profundidad de `get_document_hierarchy` | 300 / 6 | 5000 / 20 | – |
| Subproyectos y carpetas de `get_project_structure` | 200 | 1000 | – |

Los valores superiores a un máximo se reducen hasta ese máximo (sin error); los valores inferiores a 1 se elevan a 1. Los ajustes pertenecen a la configuración del sistema de los
administradores (consulte [Configuración](../administration/settings.mdx)).

## search_documentation {#search_documentation}

> Search ContextIndex's own documentation (the version of this server): how ContextIndex and its dashboard work, their
> pages, settings and features, installation, MCP, API and CLI. Use it first for every question about ContextIndex
> itself and give the page url with the answer; when no result covers the question, say that the documentation does not
> cover it instead of guessing. It never searches the user's projects (use search_knowledge for those).

| Argumento | Tipo | Predeterminado | Reglas |
|---|---|---|---|
| `query` | string | **obligatorio** | Las palabras que se buscan. El nombre del producto y las palabras interrogativas se ignoran. |
| `language` | string | `en` | `en`, `de`, `fr`, `es`, `it`, `pt`, `tr`, `el` o `ar`. Un código desconocido significa inglés; si un idioma no tiene coincidencias, se responde con las páginas en inglés. |
| `limit` | integer | `5` | Se limita a 1–10. |

**Resultado.** `query`, `results[]` (`title`, `url`, `text`) y, cuando nada coincide, `note`. Las páginas son la documentación de la versión del servidor, incluida en él: no se lee ningún proyecto y no se necesita ni un modelo ni la red. `url` apunta al sitio de documentación (`ContextIndex:Documentation:BaseUrl`) y está vacío cuando los enlaces a la documentación están desactivados.

## search_knowledge {#search_knowledge}

> Search indexed documentation and source code (hybrid keyword + semantic by default) in one, several or all accessible projects, even
> when they use different databases. Every result names its originating project (projectId, projectName), source, path, exact line
> numbers and a citation; failedProjects lists projects whose database could not be searched (partial result); reranking (present when a
> search reranker is configured) tells whether it re-ordered the leading results (status applied, fallback or skipped; reranked results
> carry reranked and rerankScore). Use get_document for full text. Queries may be in any language supported by the embedding model (e.g.
> English, German, French, Italian).

| Argumento | Tipo | Predeterminado | Reglas |
|---|---|---|---|
| `query` | string | **obligatorio** | Entre 1 y 1000 caracteres (tras quitar los espacios iniciales y finales). |
| `projectIds` | string[] | todos los proyectos con permiso de lectura | Los identificadores desconocidos o de proyectos deshabilitados o sin permiso de lectura hacen que la llamada falle. |
| `mode` | string | `hybrid` | `hybrid`, `keyword` o `semantic`. |
| `page` | integer | `1` | Numeración a partir de 1. |
| `pageSize` | integer | `10` | Limitado al intervalo 1–50 (el máximo configurado). |
| `documentKinds` | string[] | – | Tipos de documento como `markdown`, `text`, `html`, `csharp`, `sql`, `typescript`, `yaml`, o un grupo: `documentation` (también `docs`: Markdown, texto, HTML, SVG, Mermaid), `code` (todos los lenguajes de programación excepto SQL), `schema` (`sql`), `configuration` (también `config`). Sin distinguir entre mayúsculas y minúsculas. El tipo depende del archivo, no de la carpeta: un archivo Markdown en una carpeta indexada como código es `markdown` y pertenece a `documentation`. |
| `branch` | string | – | Solo documentos indexados de esta rama de Git. |
| `pathPrefix` | string | – | Solo rutas que comiencen por este prefijo (`docs/` o `source/docs/`; se aceptan barras inversas). |
| `includeLinkedProjects` | boolean | `false` | Buscar también en los proyectos vinculados desde los seleccionados. |
| `approvedOnly` | boolean | `false` | Solo orígenes aprobados (centrales). |
| `committedOnly` | boolean | `false` | Excluir documentos con cambios locales sin confirmar. |
| `collapseDuplicates` | boolean | `false` | Combinar en un único resultado los pasajes idénticos encontrados en varios proyectos; las demás ubicaciones se enumeran en `alsoFoundIn`. |

**Resultado.** `query`, `modeRequested`, `modeUsed`, `page`, `pageSize`, `totalResults`, `hasMore`, `projectsSearched`, `results[]`,
`relatedEntities[]`, `warnings[]`, `elapsedMs`, `projects[]` (`id`, `name`, `storage`, `status`: `searched` o `failed`, `error`),
`failedProjects[]` (`projectId`, `reason`), `partial` y, solo mientras hay un reordenador de búsqueda seleccionado para los proyectos,
`reranking` (`status`: `applied`, `fallback` o `skipped`; `reranker`, `name`, `candidates`, `durationMs`, `reason`; consulte
[Reordenación](../user-guide/search#reranking)).

Cada resultado: `documentId`, `chunkId`, `projectId`, `projectName`, `storage` (`sqlite`, `postgresql`, `shared-sqlite` o
`shared-postgresql`), `source`, `path`, `title`, `kind`, `headingPath`, `startLine`, `endLine`, `excerpt` (un máximo de 8 líneas),
`excerptStartLine`, `excerptEndLine`, `score`, `matchedBy` (`keyword`, `semantic` o `hybrid` para ambos), `branch`, `commit`,
`uncommitted`, `scope`, `otherMatchesInDocument`, `citation`, `alsoFoundIn[]` (`projectId`, `source`, `path`, `startLine`,
`documentId`) y, después de que un reordenador lo haya reordenado, `reranked` (`true`) y `rerankScore` (la puntuación del reordenador;
`score` sigue siendo la relevancia fusionada). `relatedEntities[]`: `key`, `kind`, `name`, `projectId`, `documentId`, `location` (`path:line`), `relations`.

```json
{
  "query": "order status", "modeRequested": "keyword", "modeUsed": "keyword",
  "page": 1, "pageSize": 2, "totalResults": 4, "hasMore": true, "projectsSearched": ["shop"],
  "results": [{
    "documentId": 1099511627778, "chunkId": 1099511627789, "projectId": "shop", "projectName": "Shop system",
    "storage": "sqlite", "source": "database", "path": "schema.sql", "kind": "sql",
    "headingPath": "CREATE PROCEDURE sales.usp_CloseOrder", "startLine": 45, "endLine": 50,
    "excerpt": "BEGIN\n    UPDATE sales.Orders SET Status = 'Closed' WHERE Id = @OrderId;\n…",
    "excerptStartLine": 47, "excerptEndLine": 50, "matchedBy": "keyword", "scope": "local",
    "citation": "shop/database/schema.sql:45-50", "alsoFoundIn": []
  }]
}
```

`modeUsed` difiere de `modeRequested` cuando la búsqueda híbrida no dispone de vectores para los proyectos seleccionados: la búsqueda se realiza solo por palabras clave y
`warnings` indica <span class="ci-msg">Semantic search is unavailable for the selected projects; results are keyword-only.</span> Otras
advertencias indican los proyectos sin modelo de embeddings, un modelo no disponible o los proyectos cuya base de datos ha fallado (faltan sus resultados
y `partial` es true). Si no hay proyectos con permiso de lectura, el resultado está vacío e incluye la advertencia <span class="ci-msg">No readable projects match the
request.</span>

## get_document {#get_document}

> Read an indexed document (by documentId, or projectId + path) with line-range paging. Content is returned exactly as indexed with its
> 1-based start line. For an attachment (PDF, Word, PowerPoint, Excel file or image) content is its extracted text (parts start with lines
> such as 'Page 3', 'Slide 4 › Title', 'Sheet Revenue'); attachment describes the file (format, size, pages or slides, image dimensions) and
> downloadLink is a short-lived link to the original file (no raw bytes are returned; the link is audited and expires after a few minutes).

| Argumento | Tipo | Predeterminado | Reglas |
|---|---|---|---|
| `documentId` | integer | – | Procedente de un resultado de búsqueda. Debe especificarse este argumento o `projectId` junto con `path`. |
| `projectId` | string | – | Junto con `path`. |
| `path` | string | – | Relativa a la carpeta de origen, opcionalmente precedida del nombre del origen (`docs/orders.md`). |
| `startLine` | integer | `1` | Primera línea (numeración a partir de 1). |
| `endLine` | integer | – | Última línea. |
| `maxLines` | integer | `400` | Limitado al intervalo 1–2000. |
| `includeOutline` | boolean | `false` | Añadir el esquema de encabezados. |

**Resultado.** `document` (`documentId`, `projectId`, `source`, `path`, `title`, `kind`, `numbering`, `language`, `lineCount`, `sizeBytes`,
`branch`, `commit`, `uncommitted`, `scope`, `indexedAt`, `modifiedAt`, `analysisStatus`), `startLine`, `endLine`, `totalLines`,
`truncated`, `nextStartLine` (cuando está truncado: la línea que debe solicitarse a continuación), `content` y, si se solicita, `outline[]` (`numbering`, `title`,
`level`, `startLine`, `endLine`). Para los adjuntos, además, `attachment` (`documentId`, `format`, `type`, `mediaType`, `sizeBytes`, `title`,
`parts`, `partKind`, `width`, `height`, `previewable`, `downloadUrl`, `previewUrl`) y `downloadLink` (`url`, `absoluteUrl`, `expiresAt`,
`fileName`, `mediaType`, `sizeBytes`): consulte [Adjuntos](../user-guide/attachments.md#download-links). Cada enlace emitido se audita
(`attachment.download-link-issued`). Los resultados de búsqueda (`search_knowledge`) incluyen `attachment` para los pasajes de adjuntos y
`attachments[]` para las imágenes y los archivos que un pasaje de Markdown o HTML muestra o enlaza.

Errores: <span class="ci-msg">Specify a documentId, or a projectId together with a path (source/relative/path.md).</span> ·
<span class="ci-msg" data-key="DocumentNotFound">No se encontró el documento o no tienes acceso a él.</span>

## get_json_value {#get_json_value}

> Read one value of an indexed JSON document by JSON Pointer (RFC 6901, e.g. /cases/12/result) without reading the whole file: its JSON
> text as indexed (truncated at maxCharacters), type, line range, size, value hash and the pointers of its first members or elements to
> drill down. Search results of JSON files carry the pointer of each chunk as their heading path; JSON value entities (kind json_value)
> carry it as their qualified name.

| Argumento | Tipo | Predeterminado | Reglas |
|---|---|---|---|
| `pointer` | string | `""` | `/cases/12/result`; en una clave, `~1` es una barra y `~0` una tilde; vacío: el documento completo. |
| `documentId` | integer | – | Procedente de un resultado de búsqueda. Debe especificarse este argumento o `projectId` junto con `path`. |
| `projectId` | string | – | Junto con `path`. |
| `path` | string | – | Relativa a la carpeta de origen, opcionalmente precedida del nombre del origen (`docs/evidence.json`). |
| `maxCharacters` | integer | `20000` | Limitado al intervalo 100–200000. |
| `maxChildren` | integer | `50` | Limitado al intervalo 0–500. |

**Resultado.** `document` (como en `get_document`) y `value`: `pointer`, `found`, `kind` (`object`, `array`, `string`, `number`,
`boolean`, `null`), `startLine`, `endLine`, `json`, `truncated`, `sizeBytes`, `childCount`, `children[]` (punteros), `childrenTruncated`,
`hash` (16 dígitos hexadecimales; el mismo que el `valueHash` de la entidad) y, cuando no se encontró nada, `error` (el puntero no existe o el JSON
no es válido antes de él). El valor se lee del índice como flujo: un archivo JSON de 45 MB nunca se carga de una vez. Solo lectura.

Errores: <span class="ci-msg">A JSON Pointer is empty or starts with '/', e.g. /cases/12/result.</span> ·
<span class="ci-msg" data-key="DocumentNotFound">No se encontró el documento o no tienes acceso a él.</span>

## get_document_hierarchy {#get_document_hierarchy}

> Documentation hierarchy derived from numbered headings (e.g. 1.2.3) and document structure, with missing/ambiguous parent detection.
> Not a code dependency graph.

| Argumento | Tipo | Predeterminado | Reglas |
|---|---|---|---|
| `projectId` | string | **obligatorio** | |
| `documentId` | integer | – | Solo un documento (en ese caso también se incluyen los encabezados sin numerar). |
| `numberingPrefix` | string | – | Solo el subárbol de esta numeración, por ejemplo, `1.2`. |
| `includeUnnumbered` | boolean | `false` | Incluir encabezados sin numerar. |
| `maxDepth` | integer | `6` | Limitado al intervalo 1–20. |
| `maxNodes` | integer | `300` | Limitado al intervalo 1–5000. |

**Resultado.** `projectId`, `roots[]`, `issues[]`, `totalSections`, `returnedNodes`, `truncated` y la `note` <span class="ci-msg">Documentation
hierarchy derived from heading numbering and document structure. It is not a code dependency graph.</span> Cada nodo: `sectionId`,
`documentId`, `path`, `numbering`, `title`, `level`, `startLine`, `endLine`, `parentResolution` (`structural` = mismo documento,
`same-directory`, `source` = misma carpeta de origen, `none` = raíz o falta el capítulo superior), `issues` y `children[]`. Cada problema: `type` (por
ejemplo, `missing-parent`), `sectionId`, `path`, `numbering`, `message` (<span class="ci-msg">No section numbered 1 exists for
1.1.</span>, <span class="ci-msg">Parent 1.2 of 1.2.3 is ambiguous (2 candidates).</span>), `candidates`.

## get_table_details {#get_table_details}

> Consolidated database table/view details: columns, primary/foreign keys, indexes, triggers, code and SQL that read or write it, and
> documentation — each with source provenance (scope, branch, commit, uncommitted) and certainty.

| Argumento | Tipo | Predeterminado | Reglas |
|---|---|---|---|
| `table` | string | **obligatorio** | Nombre o clave: `Orders`, `dbo.Orders`, `table:dbo.orders`. |
| `projectIds` | string[] | todos con permiso de lectura | |
| `includeInferred` | boolean | `false` | Incluir usos potenciales, como menciones en el texto. |
| `minimumCertainty` | string | – | Consulta [Certeza](#certainty). |
| `branch`, `approvedOnly`, `committedOnly` | | | Consulta [Filtros de evidencias](#common-filters). |

**Resultado.** `table` (resumen de entidad), `definitions[]`, `columns[]` (`name`, `dataType`, `nullable`, `primaryKey`, `foreignKey`,
`references` – la clave de la columna referenciada, `description`, `sources` como `database/schema.sql:10 (verified, uncommitted)`),
`foreignKeys[]`, `referencedBy[]`, `indexes[]`, `triggers[]`, `usedBy[]` (código y SQL que leen la tabla o escriben en ella), `documentation[]`
(todos como relaciones) y `notes[]` (por ejemplo, que se han excluido los usos inferidos).

## find_entities {#find_entities}

> Find technical entities (tables, columns, triggers, procedures, classes, methods, endpoints, features, services, ...) by name.
> Locations carry scope (local/approved), branch, commit and uncommitted; entities defined only in uncommitted files are labelled
> uncommittedOnly.

| Argumento | Tipo | Predeterminado | Reglas |
|---|---|---|---|
| `name` | string | **obligatorio** | Un nombre o parte de un nombre (sin distinguir entre mayúsculas y minúsculas). Un nombre simple (`Dictionary`, `TryInsert`) coincide con nombres de entidad; uno cualificado con `.`, `:` o `/` (`Collections.Generic.Dictionary`, `sales.orders`, `table:sales.orders`) coincide además con claves de entidad, por ejemplo con los miembros de un tipo que coincide. |
| `kinds` | string[] | todos | Por ejemplo, `table`, `view`, `trigger`, `procedure`, `class`, `interface`, `method`, `endpoint`, `feature`, `service`. |
| `projectIds` | string[] | todos con permiso de lectura | |
| `exact` | boolean | `false` | Coincidencia exacta de nombre, sin distinguir entre mayúsculas y minúsculas. |
| `page` | integer | `1` | |
| `pageSize` | integer | `25` | Limitado al intervalo 1–100. |
| `branch`, `approvedOnly`, `committedOnly` | | | Consulta [Filtros de evidencias](#common-filters). |

**Resultado.** `page`, `pageSize`, `hasMore` y `entities[]` (resúmenes de entidad). Si no hay coincidencias, se devuelve una lista vacía, no un error. El orden:

1. Cómo coincide el nombre: primero el mismo nombre, luego los nombres que empiezan por él y después los que lo contienen (y a
   continuación, para nombres cualificados, las coincidencias solo en la clave).
2. Definiciones de elementos con nombre (aplicaciones, servicios, módulos, endpoints, tipos, tablas, vistas, procedimientos) antes que los
   miembros (métodos, constructores, propiedades, campos, columnas); los documentos y las secciones, al final.
3. La grafía exacta (`Span` antes que un campo `span`).
4. Dónde está la definición, según la ruta: la implementación antes que el código generado (`*.g.cs`, `*.Designer.cs`, `*.pb.go`,
   `generated/`), las fuentes de ensamblados de referencia (una carpeta `ref/`), los ejemplos (`samples/`, `examples/`, `benchmarks/`) y
   las pruebas.
5. Visibilidad (public antes que internal y private), certeza, el nombre más corto y, por último, tipo y nombre.

Una entidad definida en varios archivos (un tipo declarado en una fuente de ensamblado de referencia e implementado en `src/`, una clase
parcial) es una sola entrada; su `primaryLocation` es la definición más sólida y, entre las de igual certeza, la implementación.

## get_entity_relationships {#get_entity_relationships}

> An entity's definitions and its direct incoming/outgoing relationships with certainty (verified, documented, inferred, unknown) and
> evidence locations (scope, branch, commit, uncommitted). Verified and documented only unless includeInferred or
> minimumCertainty=inferred is set.

| Argumento | Tipo | Predeterminado | Reglas |
|---|---|---|---|
| `entity` | string | **obligatorio** | Clave o nombre; consulte [Claves de entidad](#entity-keys). |
| `projectIds` | string[] | todos con permiso de lectura | |
| `includeInferred` | boolean | `false` | Con este argumento también se enumeran las referencias sin resolver. |
| `limit` | integer | `50` | Relaciones por dirección, limitado al intervalo 1–500. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Consulta más arriba. |

**Resultado.** `entity` (resumen), `definitions[]`, `outgoing[]`, `incoming[]` (relaciones), `children[]` (entidades contenidas, como las
columnas de una tabla), `truncated` (más relaciones que `limit`) y `notes[]`.

## trace_dependencies {#trace_dependencies}

> Multi-level dependency traversal from an entity: downstream (what it depends on), upstream (what depends on it) or both. Bounded,
> deterministic, with cycle detection and completeness notes. Edges backed only by uncommitted local changes are labelled
> uncommittedOnly.

| Argumento | Tipo | Predeterminado | Reglas |
|---|---|---|---|
| `entity` | string | **obligatorio** | Clave o nombre. |
| `direction` | string | `downstream` | `downstream` (también `outgoing`), `upstream` (también `incoming`, `reverse`) o `both`. |
| `depth` | integer | `3` | Limitado al intervalo 1–8. |
| `relationKinds` | string[] | todos | Por ejemplo, `calls`, `reads`, `writes`, `foreign_key`, `references`, `depends_on`. |
| `includeInferred` | boolean | `false` | |
| `includeUnresolved` | boolean | `false` | Añadir las referencias sin resolver como nodos. |
| `maxNodes` | integer | `100` | Limitado al intervalo 1–1000. |
| `projectIds`, `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Consulta más arriba. |

**Resultado.** `root` (nodo), `direction`, `depth` (el valor aplicado), `nodes[]`, `edges[]`, `cycles[]` (listas de claves), `unresolvedEdges[]`
(un máximo de 100), `completeness` e `includedCertainty`. `trace_dependencies` sobre `module:<name>` sigue `depends_on` entre subproyectos.

## analyze_impact {#analyze_impact}

> Which applications, services, classes, endpoints, tables, triggers, procedures, features and documents may be affected by changing an
> entity. Grouped by kind with dependency paths, weakest-link certainty, evidence and an explicit completeness assessment. Inferred
> relationships only on request; items reached only through uncommitted local changes are labelled pathUncommitted.

| Argumento | Tipo | Predeterminado | Reglas |
|---|---|---|---|
| `entity` | string | **obligatorio** | Clave o nombre, por ejemplo, `table:dbo.orders` u `Orders`. |
| `projectIds` | string[] | todos con permiso de lectura | |
| `depth` | integer | `3` | Limitado al intervalo 1–8. |
| `includeInferred` | boolean | `false` | |
| `maxNodes` | integer | `100` | Entidades afectadas, limitado al intervalo 1–1000. |
| `includeDiagram` | boolean | `false` | Devolver también un diagrama Mermaid en `mermaid`. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Consulta más arriba. |

Un cambio en una entidad también cambia sus partes: el análisis parte de la entidad **y** de las partes que contiene (las columnas de una tabla, los
miembros de una clase), enumeradas en `includedParts`.

**Resultado.** `target` (nodo), `includedParts[]`, `affectedProjects[]`, `groups[]` (`kind`, `count`, `items[]`), `unresolvedEdges[]`,
`cycles[]`, `completeness`, `includedCertainty`, `mermaid` (si se solicita) y el `disclaimer` <span class="ci-msg">Derived from indexed, source-backed evidence
only. Absence of a result does not prove absence of a dependency.</span> Cada elemento: `entity` (nodo), `distance`,
`pathCertainty` (la certeza más baja a lo largo de la ruta), `pathUncommitted`, `explanation` (la cadena de dependencias expresada en palabras) y `path[]`
(aristas).

## get_impact_diagram {#get_impact_diagram}

> Mermaid flowchart of an entity's relationship graph (solid = verified/documented, dotted = inferred/unresolved).

| Argumento | Tipo | Predeterminado | Reglas |
|---|---|---|---|
| `entity` | string | **obligatorio** | Clave o nombre. |
| `direction` | string | `upstream` | `upstream`, `downstream` o `both` (tenga en cuenta que el valor predeterminado es distinto). |
| `depth` | integer | `3` | Se limita al intervalo 1–8. |
| `includeInferred` | boolean | `false` | |
| `projectIds`, `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Consulta más arriba. |

**Resultado.** Texto del código fuente Mermaid (no JSON), por ejemplo:

```text
flowchart LR
    n0[("table: Orders")]
    n1(["feature: Order Management"])
    n4[["procedure: usp_CloseOrder"]]
    n1 -->|"reads"| n0
    n4 -->|"writes"| n0
    classDef root fill:#1f6feb,color:#fff,stroke:#0b3d91;
```

## get_project_structure {#get_project_structure}

> The structure of a project: its sub-projects (the projects of a .NET solution, npm/pnpm/yarn workspace packages, Dart/Flutter
> packages, Go modules, Cargo crates, Maven/Gradle modules, Python packages) with type (web, worker, console, desktop, app, library,
> test), target framework, path and file counts; project-to-project dependencies (dependsOn/usedBy); entry points; test projects;
> solutions and workspaces with their members and solution folders; a compact folder tree with indexed files per kind; and the source
> folders configured in ContextIndex. […] Facts come from the indexed build manifests (.sln/.slnx, .csproj, package.json,
> pubspec.yaml, go.mod/go.work, Cargo.toml, pom.xml, settings.gradle, pyproject.toml) and are verified. Bounded and token-efficient;
> add includePackages for the external packages with versions.

| Argumento | Tipo | Predeterminado | Reglas |
|---|---|---|---|
| `projectId` | string | todos los proyectos con acceso de lectura (como máximo 10) | Id o nombre. |
| `depth` | integer | `2` | Profundidad del árbol de carpetas, 0–4; `0` lo omite. |
| `includePackages` | boolean | `false` | Enumera los paquetes externos de cada subproyecto con sus versiones (de lo contrario, solo los recuentos). |
| `maxNodes` | integer | `200` | Subproyectos y nodos de carpetas por proyecto, 1–1000. |

**Resultado.** `projects[]` y `notes[]` (por ejemplo, <span class="ci-msg">Only the first 10 of 12 readable projects are described; pass projectId for another
one.</span>). Por proyecto: `projectId`, `projectName`, `subProjectCount`, `solutions[]` (`key`, `name`, `kind`:
`solution` o `workspace`, `ecosystem`, `manifest`, `members` – miembros de la solución como `folder/name`), `subProjects[]`, `dependencies[]`
(`from`, `to`, `external`), `entryPoints[]` (`name`, `type`, `certainty`: verificado a partir del manifiesto o inferido a partir de una función `main` o
una clase `Program`, `location`), `testProjects[]`, `folderTree[]` (`path`, `depth`, `files`, `kinds`, `subProject`), `sourceFolders[]`
(`name`, `kind`, `enabled`, `gitMode`, `gitRef`, `path` – solo para gestores, `lastIndexedAt`), `indexedFiles`, `truncated`, `notes[]`.

Cada subproyecto: `key`, `name`, `ecosystem`, `type` (`web`, `worker`, `console`, `desktop`, `app`, `apphost`, `library`, `test`),
`frameworks`, `sdk`, `outputType`, `assemblyName`, `language`, `version`, `description`, `path`, `manifest`, `manifestLine`,
`certainty`, `files`, `filesByKind`, `dependsOn[]`, `usedBy[]`, `packageCount` y, con `includePackages`, `packages[]` (`name`,
`version`, `scope`).

:::tip[Preguntas sobre la estructura]

«¿Tiene X subproyectos?», «¿qué proyectos hay en la solución?», «¿cuáles son los módulos?», «¿qué depende de Y?» y «¿cómo se
organiza X?» se responden con `get_project_structure`. `get_project_information` enumera las **carpetas de origen configuradas en
ContextIndex**, que no son los subproyectos del proyecto. `get_architecture_map` muestra los mismos subproyectos como nodos `module` en un
grafo junto con servicios, controladores y acceso a datos.

:::

## get_project_information {#get_project_information}

> Without projectId: list accessible projects with statistics. With projectId: source folders, Git branch/commit, links to other
> projects, document/entity/relationship statistics, embedding model and a short subProjects summary (names and types of the
> sub-projects found in build manifests). The configured source folders are not the project's sub-projects: for sub-projects,
> solutions, modules, dependencies between them and the folder structure call get_project_structure.

| Argumento | Tipo | Predeterminado | Reglas |
|---|---|---|---|
| `projectId` | string | – | Sin él: una lista de todos los proyectos con acceso de lectura. |

**Resultado.** Una lista de proyectos, o un proyecto, con: `id`, `name`, `enabled`, `indexingMode`, `folders[]` (`id`, `name`, `kind`,
`enabled`, `path` – solo para gestores, `gitMode`, `gitRef`, `scope`, `lastIndexedAt`, `lastIndexedBranch`, `lastIndexedCommit`),
`linkedProjects[]`, `documents`, `chunks`, `entities`, `relations`, `unresolvedRelations`, `embeddedChunks`, `documentsByKind`,
`entitiesByKind`, `relationsByCertainty`, `lastIndexedAt`, `lastRunStatus` y `storage`. Con `projectId`, también `embeddingModel` y
`subProjects` (`count`, `items[]` con `name`, `type`, `ecosystem`, y un `hint` para llamar a `get_project_structure`).

## get_indexing_status {#get_indexing_status}

> Indexing state (read-only): whether each project's index is up to date; the running run with an overall progress and ETA, its concurrent
> stages (scan, parse, write, corpus, link, embed, vector-index) each with counts, throughput, ETA and per-worker progress; paused runs;
> last (successful) runs; pending embeddings; unresolved relationships; recent problems; with projectId also the vector index state
> (PostgreSQL: deferred/building/ready, searches are exact until ready).

| Argumento | Tipo | Predeterminado | Reglas |
|---|---|---|---|
| `projectId` | string | todos los proyectos con acceso de lectura | |

**Resultado.** `projects[]` con `projectId`, `running`, `upToDate` (nada en curso, en cola ni en pausa, la última ejecución terminó y cada
fragmento tiene un vector), `progress` (la ejecución en curso: `phase`, `overallPercent`, `etaSeconds`, `filesProcessed`/`filesTotal`,
`embeddingsDone`/`embeddingsTotal` y `stages[]` con `stage`, `state`, `done`, `total`, `perSecond`, `etaSeconds`, `queueDepth`,
`unit` y `workers[]` (`id`, `label`, `state`, `done`, `perSecond`, `current`, `device`)), `pausedRun`, `vectorIndexes[]` (solo con un
`projectId`: `modelKey`, `dimensions`, `state`, `vectors`), `lastRun`, `lastSuccessfulRun`, `queuedRuns`, `documents`, `chunks`,
`embeddedChunks`, `unresolvedRelations` y `recentProblems[]` (`id`, `runId`, `stage`, `component`, `severity`, `message`, `attempts`,
`createdAt`), y `recentRuns[]` (las últimas 10). Una ejecución: `id`, `projectId`, `status`, `trigger`, `fullRebuild`, `queuedAt`, `startedAt`,
`finishedAt`, `durationSeconds`, `filesDiscovered`, `filesAdded`, `filesChanged`, `filesUnchanged`, `filesDeleted`, `filesRenamed`,
`filesFailed`, `filesSkipped`, `chunksEmbedded`, `embeddingsPending`, `entitiesExtracted`, `relationsExtracted`, `summary`, `requestedBy`,
`phase`, `filesProcessed`, `embeddingsTotal`, `progressUpdatedAt` (el progreso que la ejecución guardó mientras trabajaba) y `timings` (duración de las etapas en milisegundos, bytes leídos, tiempo y porcentaje de CPU, máximo de memoria residente, archivos y embeddings por segundo).

## get_architecture_map {#get_architecture_map}

> Architecture map of one or more projects as a graph: applications, modules (top-level folders and the sub-projects from build
> manifests), services, workers, API controllers with their endpoints, entry points, data access, database objects and features, with
> the communication between them (aggregated relations with counts and evidence). Roles are labelled verified (resolved framework base
> type), documented or inferred (naming convention); crossBoundary marks communication between modules or projects. Bounded; large
> modules are collapsed (pass their ids in expand). For a compact list of sub-projects, their dependencies, entry points and tests use
> get_project_structure.

| Argumento | Tipo | Predeterminado | Reglas |
|---|---|---|---|
| `projectIds` | string[] | todos los que tienen acceso de lectura | |
| `expand` | string[] | – | Ids de nodos de módulos o grupos que se deben abrir, obtenidos de un resultado anterior (por ejemplo, `m:shop/backend`). |
| `maxNodes` | integer | `150` | Se limita al intervalo 1–1000. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Consulta más arriba. |

**Resultado.** Un [grafo del explorador](#shared-objects) con `view: "architecture"`. Los nodos de módulos contienen `role`, `roleCertainty`
(`verified`, `documented` o `inferred`) y `properties.boundary` (`folder` para las carpetas de nivel superior).

## get_file_dependencies {#get_file_dependencies}

> File-level dependencies of one file: the files it depends on (imports, references, calls, inheritance, mappings, documentation links),
> the database objects it reads or writes, and the files and linked projects that depend on it. Every edge aggregates entity relations
> with a count and its strongest evidence (path, lines, certainty).

| Argumento | Tipo | Predeterminado | Reglas |
|---|---|---|---|
| `projectId` | string | **obligatorio** | |
| `path` | string | **obligatorio** | `source/path`, una ruta o una clave de documento. |
| `direction` | string | `both` | `both`, `outgoing` (también `downstream`) o `incoming` (también `upstream`). En caso contrario: <span class="ci-msg" data-key="Svc_ExplorerDirectionInvalid">direction debe ser both, outgoing o incoming.</span> |
| `maxNodes` | integer | `150` | Se limita al intervalo 1–1000. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Consulta más arriba. |

**Resultado.** Un [grafo del explorador](#shared-objects) con `view: "files"` y `focusId` (el nodo del archivo, por ejemplo,
`f:shop/backend/Orders.cs`). Las carpetas de origen aparecen como nodos de grupo.

## get_cross_project_map {#get_cross_project_map}

> Cross-project map: the readable projects (each in its own database), the project links configured between them and the relations the
> linker resolved from one project into another, aggregated per project pair and kind. With focusProjectId the cross-project relations
> of that project are listed entity by entity. Entities of different projects are never merged; name-only resolutions and endpoint
> contract matches are inferred.

| Argumento | Tipo | Predeterminado | Reglas |
|---|---|---|---|
| `projectIds` | string[] | todos los que tienen acceso de lectura | |
| `focusProjectId` | string | – | Enumera las relaciones de este proyecto con otros proyectos, entidad por entidad. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Consulta más arriba. |

**Resultado.** Un [grafo del explorador](#shared-objects) con `view: "cross-project"`; los nodos de proyectos contienen `storage`, `status` y `counts`
(`documents`, `entities`, `relations`). Si solo hay un proyecto con acceso de lectura, una nota indica <span class="ci-msg">Only one project is readable or selected:
there are no cross-project relations to show.</span>

## get_token_usage_summary {#get_token_usage_summary}

> Token usage summary (read-only): for a period, how many searches, tool calls, chat answers and API reads returned context, the tokens
> they returned, the tokens a client would have read without the index (the whole files of the hits, a conservative estimate) and the
> tokens saved, per day and per channel. Your own usage; administrators see the whole installation and may filter by project. Counts
> only: no query, passage or file name is stored.

| Argumento | Tipo | Predeterminado | Reglas |
|---|---|---|---|
| `range` | string | `30d` | `7d`, `30d`, `90d`, `365d` o `all` (desde el día más antiguo con datos) |
| `projectId` | string | todos los proyectos | solo administradores |

**Resultado.** `range`, `from`, `to` (días UTC), `enabled` (si la recopilación está activada), `rawRetentionDays`, `oldestDay`, `ownOnly`,
`totals` (`calls`, `returnedTokens`, `naiveTokens`, `naiveCalls`, `naiveReturnedTokens`, `savedTokens`, `savedPercent`, `results`,
`durationMs`, `estimatedCalls`), `byDay[]` (`day`, `calls`, `returnedTokens`, `naiveTokens`, `savedTokens`), `byChannel[]` (`channel`,
`totals`), `estimationMethod` y `estimationVersion`; para los administradores también `overhead` (el coste medido de la recopilación).
`returnedTokens` son caracteres / 4 (una estimación), salvo en las respuestas del chat, que contó el modelo de chat. Consulta
[Analítica de tokens](../user-guide/token-analytics) para saber cómo se calculan las cifras y qué se almacena. Las llamadas a esta
herramienta no se registran.

## get_build_state {#get_build_state}

> Read this ContextIndex host's build state (official, development or modified).

Sin argumentos. **Resultado.** El texto `official`, `development` o `modified` (no JSON). El mismo estado lo muestran
`GET /api/v1/admin/diagnostics` y `contextindex diagnostics`; los plugins pueden exigir una compilación oficial; consulta
[Plugins](../administration/plugins.mdx).

## list_ui_contributions {#list_ui_contributions}

> The user interface plugins add to ContextIndex (extension point ui-contributions): pages, sections and cards on existing pages, top-bar
> items, settings sections and themes, with their keys, kinds, slots and stable UI ids. Administrators also see the contributions an
> administrator hid and those that are not available now (with the reason). Read-only: hiding and showing happen in the administration,
> the API or the CLI. Empty without a selected, licensed plugin.

Sin argumentos. **Resultado.** Una lista con `key`, `point`, `pluginId`, `pluginName`, `id`, `kind`, `title`, `description`, `slot`, `audience`,
`icon`, `uiId`, `route`, `order`, `hidden`, `available` y `problem`. Consulta [Páginas, tarjetas y temas de plugins](../administration/plugin-ui.mdx).

## list_plugin_data {#list_plugin_data}

> List what plugins stored in their data store (plugin API 1.6), read-only. Without pluginId: per plugin the number of entries, size,
> projects and whether it may write (writable is false after its licence ended: the data stays readable). With pluginId: the entries
> (project, collection, key, kind, size, SHA-256, version, ETag, tags, times; never the values) in pages (pass next as after).
> Administrators see every entry, other callers the entries of the projects they may read. Read values with export_plugin_data.

| Argumento | Tipo | Predeterminado | Reglas |
|---|---|---|---|
| `pluginId` | string | – | Sin él: el uso de todos los plugins. |
| `projectId` | string | – | Solo las entradas de este proyecto. |
| `collection` | string | – | Solo esta colección. |
| `keyPrefix` | string | – | Solo las claves que empiezan por este texto. |
| `tag` | string | – | Solo las entradas con esta etiqueta. |
| `limit` | integer | `50` | como máximo 500 entradas por página |
| `after` | string | – | El valor `next` de la página anterior |

Consulta [Datos de plugins](../administration/plugin-data.mdx).

## export_plugin_data {#export_plugin_data}

> Export a plugin's stored entries with their values (plugin API 1.6), read-only and audited: JSON values as JSON (json), binary values as
> Base64 (base64), with project, collection, key, version, ETag, tags and times. At most limit entries and about one megabyte of values per
> call (valuesTruncated: some values were left out; ask for fewer entries); pass next as after for the next page. Works after a plugin's
> licence ended. Administrators see every entry, other callers the entries of the projects they may read.

| Argumento | Tipo | Predeterminado | Reglas |
|---|---|---|---|
| `pluginId` | string | obligatorio | El id del manifiesto del plugin |
| `projectId`, `collection`, `keyPrefix`, `tag` | string | – | Los mismos filtros que en `list_plugin_data` |
| `limit` | integer | `100` | como máximo 500 entradas por página |
| `after` | string | – | El valor `next` de la página anterior |

**Resultado.** `pluginId`, `entries[]` (`projectId`, `collection`, `key`, `kind`, `contentType`, `tags`, `version`, `eTag`, `size`, `sha256`,
`createdAt`, `updatedAt`, `expiresAt`, `createdBy`, `updatedBy` y el valor como `json` o `base64`), `next` y `valuesTruncated`.

## Herramientas de plugins {#plugin-tools}

Los plugins del punto de extensión `mcp-tools` pueden añadir sus propias herramientas. Solo aparecen en `tools/list` mientras un administrador tenga seleccionado
el proveedor en [Puntos de extensión](../administration/plugins.mdx#extension-points) y su licencia lo permita; un plugin no puede sustituir una
herramienta integrada. Las herramientas de plugins que solo leen están disponibles para todos los solicitantes. Las herramientas de plugins que cambian datos solo se
enumeran y se pueden llamar en `/mcp`, con una clave de API o un token OAuth que incluya el ámbito `mcp:write`, y actúan dentro de los proyectos que el usuario
puede administrar; el servidor stdio local nunca las ofrece. Cada llamada a una herramienta de plugin se audita (`plugin.mcp-tool-called`, `plugin.mcp-tool-denied`).
Consulta [Quién puede utilizarlo](./remote-mcp.md#authentication).

## Errores {#errors}

Los argumentos no válidos y la ausencia de conocimiento se devuelven como **resultados de herramientas con `isError: true`**, no como errores de protocolo. El texto es
`An error occurred invoking '<tool>': <message>`, por ejemplo,
<span class="ci-msg">An error occurred invoking 'search_knowledge': Mode must be hybrid, keyword or semantic.</span>

| Mensaje | Causa |
|---|---|
| <span class="ci-msg">No indexed entity matches '…'.</span> | No hay ninguna entidad con esta clave o nombre (en los proyectos con acceso de lectura, tras aplicar los filtros). |
| <span class="ci-msg">'…' matches N entities. Use one of the keys. Candidates: …</span> | Nombre ambiguo; consulta [Claves de entidad](#entity-keys). |
| <span class="ci-msg">An entity key or name of 1-512 characters is required.</span> | `entity` vacío o demasiado largo. |
| <span class="ci-msg">Project '…' was not found or you do not have access to it.</span> | Proyecto desconocido, deshabilitado o sin acceso de lectura. |
| <span class="ci-msg">The query must contain 1-1000 characters.</span> | `query` vacío o demasiado largo. |
| <span class="ci-msg">Mode must be hybrid, keyword or semantic.</span> | `mode` no válido. |
| <span class="ci-msg">Pagination is limited to the first 1000 results; refine the query.</span> | `page` demasiado alto. |
| <span class="ci-msg">direction must be downstream, upstream or both.</span> | `direction` no válido (`trace_dependencies`, `get_impact_diagram`). |
| <span class="ci-msg" data-key="Svc_ExplorerDirectionInvalid">direction debe ser both, outgoing o incoming.</span> | `direction` no válido (`get_file_dependencies`). |
| <span class="ci-msg" data-key="Svc_MinimumCertaintyInvalid">minimumCertainty debe ser verified, documented o inferred.</span> | `minimumCertainty` no válido. |
| <span class="ci-msg">Specify a documentId, or a projectId together with a path (source/relative/path.md).</span> | `get_document` sin un documento. |
| <span class="ci-msg" data-key="DocumentNotFound">No se encontró el documento o no tienes acceso a él.</span> | Documento desconocido o sin acceso de lectura. |
| <span class="ci-msg">Authentication is required.</span> | La cuenta de quien realiza la llamada dejó de poder utilizarse (por ejemplo, por un bloqueo) mientras la credencial aún se aceptaba. |
| <span class="ci-msg">The request could not be completed. The error has been logged.</span> | Un error inesperado del servidor; los detalles solo figuran en el registro del servidor. |

**Cómo se registran y contabilizan los errores.** Estos errores se deben a la solicitud (un proyecto, documento o entidad desconocidos, falta de acceso,
argumentos no válidos o ausentes). El servidor los registra en una sola línea de nivel **Información** sin traza de pila, de modo que un cliente que solicita un
documento que no existe no llena de errores la página [Registros](../administration/logs), la exportación de registros, las alertas ni los contadores de
errores. Los [Análisis de MCP](../user-guide/mcp-analytics) los contabilizan como llamadas fallidas con el estado que la API HTTP utiliza para el mismo error
(400, 401, 403, 404 o 409). Solo los errores inesperados del servidor se registran con el nivel **Error** y la traza de pila; se contabilizan con el estado 500, y el
cliente recibe el mensaje genérico <span class="ci-msg">The request could not be completed. The error has been logged.</span>

Una llamada cancelada (el cliente envía `notifications/cancelled` o cierra la conexión) detiene el trabajo en el servidor y se registra como
cancelada en los análisis.

## Cambios respecto al prototipo {#changes-from-the-prototype}

Los agentes o prompts escritos para el servidor stdio del prototipo, implementado manualmente (antes de la versión 1), utilizan otros nombres:

| Prototipo | Actual |
|---|---|
| `trace_relations` (`entityId`; relaciones candidatas directas y documentadas) | `get_entity_relationships` (relaciones directas con certeza y evidencia) o `trace_dependencies` (varios niveles) |
| `get_index_statistics` | `get_project_information` (estadísticas) y `get_indexing_status` (ejecuciones, embeddings pendientes, problemas) |
| `allProjects=true` en `search_knowledge` | Omite `projectIds`: se busca en todos los proyectos con acceso de lectura |
| `projectId` en `search_knowledge` / `find_entities`, con los proyectos relacionados añadidos automáticamente | `projectIds` (array); los proyectos vinculados solo se incluyen con `includeLinkedProjects=true` |
| `includeCandidates` en `analyze_impact` / `get_impact_diagram` | `includeInferred` |
| `entityId` (`<project>:table:<name>`) | `entity`: una clave (`table:sales.orders`) o un nombre; restrinja los proyectos con `projectIds` |
| `limit` | `pageSize` + `page` (búsqueda, `find_entities`), `maxNodes` (herramientas de grafo), `limit` (`get_entity_relationships`) |
| `get_document` con `id` / `full` | `documentId` o `projectId` + `path`, con `startLine` / `endLine` / `maxLines` |
| Errores como `{ "error": … }` con `isError: false` | Errores como resultados de herramientas con `isError: true` |

## Páginas relacionadas {#related-pages}

- [MCP](./index.md) y [Conectar un agente de programación](./connect-a-client.md).
- [MCP remoto a través de HTTP](./remote-mcp.md): autenticación, límites y errores HTTP.
- [Conceptos](../getting-started/concepts.md): proyectos, orígenes, entidades y relaciones.
- [API HTTP](../http-api/index.md): el mismo conocimiento a través de REST.

---
title: Referencia de herramientas
description: Todas las herramientas MCP de ContextIndex con sus argumentos (tipo, valor predeterminado, límites), sus campos de resultado y sus mensajes de error, además de las claves de entidad, la certeza y los filtros de evidencias que comparten las herramientas de grafo.
---

ContextIndex registra **15 herramientas de solo lectura**. Son las mismas en el servidor stdio local y en el endpoint remoto `/mcp`, y la
página [Integraciones &amp; MCP](./connect-a-client.md#the-integrations-mcp-page) las enumera en <span class="ci-ui">Herramientas MCP</span>.
Esta página describe cada argumento y cada campo de resultado tal como los implementa el servidor. Las descripciones de las herramientas entre comillas son las que
reciben los agentes en `tools/list`.

## De un vistazo {#at-a-glance}

| Herramienta | Respuestas | Pregunta habitual |
|---|---|---|
| [`search_knowledge`](#search_knowledge) | Pasajes de documentación y código, con citas | «¿Dónde se cambia el estado del pedido?» |
| [`get_document`](#get_document) | El texto de un documento, por intervalos de líneas | «Muestre las líneas 40–80 de schema.sql.» |
| [`get_document_hierarchy`](#get_document_hierarchy) | El árbol numerado de la documentación (1, 1.1, 1.1.2 …) | «¿Qué hay dentro del capítulo 1.2?» |
| [`get_table_details`](#get_table_details) | Columnas, claves, índices, desencadenadores y usos de una tabla o vista | «¿Cómo es la tabla Orders y qué elementos escriben en ella?» |
| [`find_entities`](#find_entities) | Entidades por nombre: tablas, clases, métodos, endpoints, funcionalidades … | «¿Existe una clase llamada PaymentService?» |
| [`get_entity_relationships`](#get_entity_relationships) | Las definiciones y relaciones directas de una entidad | «¿A qué llama OrderService y qué llama a OrderService?» |
| [`trace_dependencies`](#trace_dependencies) | Un grafo de dependencias de varios niveles | «¿De qué depende el proceso de compra, hasta tres niveles de profundidad?» |
| [`analyze_impact`](#analyze_impact) | Qué puede verse afectado por un cambio, agrupado por tipo | «¿Qué deja de funcionar si cambio la tabla Orders?» |
| [`get_impact_diagram`](#get_impact_diagram) | Un diagrama de flujo Mermaid de las relaciones | «Dibuje qué elementos utilizan Orders.» |
| [`get_project_structure`](#get_project_structure) | Subproyectos, soluciones, dependencias, puntos de entrada, pruebas y árbol de carpetas | «¿Qué proyectos contiene la solución?» |
| [`get_project_information`](#get_project_information) | Proyectos, carpetas de origen, estado de Git, enlaces y estadísticas | «¿Qué proyectos están indexados?» |
| [`get_indexing_status`](#get_indexing_status) | Ejecuciones de indexación en curso y recientes, embeddings pendientes y problemas | «¿Está actualizado el índice?» |
| [`get_architecture_map`](#get_architecture_map) | Módulos, servicios, controladores, acceso a datos y su comunicación | «Muestre la arquitectura del backend.» |
| [`get_file_dependencies`](#get_file_dependencies) | De qué depende un archivo y qué depende de él | «¿Qué elementos utilizan Orders.cs?» |
| [`get_cross_project_map`](#get_cross_project_map) | Relaciones entre proyectos | «¿Cómo se conectan la aplicación móvil y la API?» |

No hay recursos MCP ni prompts.

## Cómo se devuelven los resultados {#result-format}

- Cada llamada devuelve **un bloque de contenido de texto** con un documento JSON (nombres en camelCase, valores de enumeración en minúsculas). Los campos cuyo valor
  es `null` se omiten. `get_impact_diagram` es la excepción: su texto es el propio código fuente Mermaid.
- No hay `structuredContent` ni `outputSchema`; analice el texto JSON.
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
<span class="ci-msg">«Orders» coincide con 2 entidades. Utilice una de las claves. Candidatos: table:archive.orders (table, schema.sql:3), table:sales.orders (table, schema.sql:9)</span>
(un máximo de 25 candidatos). Repita la llamada con una de las claves o restrinja `projectIds`. Una clave o un nombre de entidad debe tener entre 1 y 512 caracteres.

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
`notes` (explicaciones en lenguaje natural, como <span class="ci-msg">Se ha alcanzado el límite de nodos; el resultado está truncado.</span>) e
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

## search_knowledge {#search_knowledge}

> Busque en la documentación y el código fuente indexados (búsqueda híbrida por palabras clave + semántica de forma predeterminada) de uno, varios o todos los proyectos accesibles, incluso
> cuando utilicen bases de datos distintas. Cada resultado indica el proyecto del que procede (projectId, projectName), el origen, la ruta, los números de línea
> exactos y una cita; failedProjects enumera los proyectos en cuya base de datos no se ha podido buscar (resultado parcial). Utilice get_document para
> obtener el texto completo. Las consultas pueden estar en cualquier idioma compatible con el modelo de embeddings (por ejemplo, inglés, alemán, francés o italiano).

| Argumento | Tipo | Predeterminado | Reglas |
|---|---|---|---|
| `query` | string | **obligatorio** | Entre 1 y 1000 caracteres (tras quitar los espacios iniciales y finales). |
| `projectIds` | string[] | todos los proyectos con permiso de lectura | Los identificadores desconocidos o de proyectos deshabilitados o sin permiso de lectura hacen que la llamada falle. |
| `mode` | string | `hybrid` | `hybrid`, `keyword` o `semantic`. |
| `page` | integer | `1` | Numeración a partir de 1. |
| `pageSize` | integer | `10` | Limitado al intervalo 1–50 (el máximo configurado). |
| `documentKinds` | string[] | – | Por ejemplo, `markdown`, `text`, `csharp`, `sql`, `dart`, `html`, `svg`, `mermaid`. |
| `branch` | string | – | Solo documentos indexados de esta rama de Git. |
| `pathPrefix` | string | – | Solo rutas que comiencen por este prefijo (`docs/` o `source/docs/`; se aceptan barras inversas). |
| `includeLinkedProjects` | boolean | `false` | Buscar también en los proyectos vinculados desde los seleccionados. |
| `approvedOnly` | boolean | `false` | Solo orígenes aprobados (centrales). |
| `committedOnly` | boolean | `false` | Excluir documentos con cambios locales sin confirmar. |
| `collapseDuplicates` | boolean | `false` | Combinar en un único resultado los pasajes idénticos encontrados en varios proyectos; las demás ubicaciones se enumeran en `alsoFoundIn`. |

**Resultado.** `query`, `modeRequested`, `modeUsed`, `page`, `pageSize`, `totalResults`, `hasMore`, `projectsSearched`, `results[]`,
`relatedEntities[]`, `warnings[]`, `elapsedMs`, `projects[]` (`id`, `name`, `storage`, `status`: `searched` o `failed`, `error`),
`failedProjects[]` (`projectId`, `reason`) y `partial`.

Cada resultado: `documentId`, `chunkId`, `projectId`, `projectName`, `storage` (`sqlite`, `postgresql`, `shared-sqlite` o
`shared-postgresql`), `source`, `path`, `title`, `kind`, `headingPath`, `startLine`, `endLine`, `excerpt` (un máximo de 8 líneas),
`excerptStartLine`, `excerptEndLine`, `score`, `matchedBy` (`keyword`, `semantic` o `hybrid` para ambos), `branch`, `commit`,
`uncommitted`, `scope`, `otherMatchesInDocument`, `citation`, `alsoFoundIn[]` (`projectId`, `source`, `path`, `startLine`,
`documentId`). `relatedEntities[]`: `key`, `kind`, `name`, `projectId`, `documentId`, `location` (`path:line`), `relations`.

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
`warnings` indica <span class="ci-msg">La búsqueda semántica no está disponible para los proyectos seleccionados; los resultados se basan solo en palabras clave.</span> Otras
advertencias indican los proyectos sin modelo de embeddings, un modelo no disponible o los proyectos cuya base de datos ha fallado (faltan sus resultados
y `partial` es true). Si no hay proyectos con permiso de lectura, el resultado está vacío e incluye la advertencia <span class="ci-msg">Ningún proyecto con permiso de lectura coincide con
la solicitud.</span>

## get_document {#get_document}

> Lea un documento indexado (por documentId o projectId + path) con paginación por intervalos de líneas. El contenido se devuelve exactamente como se ha indexado, junto con su
> línea inicial numerada a partir de 1.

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
`level`, `startLine`, `endLine`).

Errores: <span class="ci-msg">Especifique un documentId o un projectId junto con una ruta (source/relative/path.md).</span> ·
<span class="ci-msg">No se encontró el documento o no tiene acceso a él.</span>

## get_document_hierarchy {#get_document_hierarchy}

> Jerarquía de la documentación derivada de los encabezados numerados (por ejemplo, 1.2.3) y de la estructura de los documentos, con detección de capítulos superiores ausentes o ambiguos.
> No es un grafo de dependencias de código.

| Argumento | Tipo | Predeterminado | Reglas |
|---|---|---|---|
| `projectId` | string | **obligatorio** | |
| `documentId` | integer | – | Solo un documento (en ese caso también se incluyen los encabezados sin numerar). |
| `numberingPrefix` | string | – | Solo el subárbol de esta numeración, por ejemplo, `1.2`. |
| `includeUnnumbered` | boolean | `false` | Incluir encabezados sin numerar. |
| `maxDepth` | integer | `6` | Limitado al intervalo 1–20. |
| `maxNodes` | integer | `300` | Limitado al intervalo 1–5000. |

**Resultado.** `projectId`, `roots[]`, `issues[]`, `totalSections`, `returnedNodes`, `truncated` y la `note` <span class="ci-msg">Jerarquía de la
documentación derivada de la numeración de los encabezados y de la estructura de los documentos. No es un grafo de dependencias de código.</span> Cada nodo: `sectionId`,
`documentId`, `path`, `numbering`, `title`, `level`, `startLine`, `endLine`, `parentResolution` (`structural` = mismo documento,
`same-directory`, `source` = misma carpeta de origen, `none` = raíz o falta el capítulo superior), `issues` y `children[]`. Cada problema: `type` (por
ejemplo, `missing-parent`), `sectionId`, `path`, `numbering`, `message` (<span class="ci-msg">No existe ninguna sección con el número 1 para
1.1.</span>, <span class="ci-msg">El capítulo superior 1.2 de 1.2.3 es ambiguo (2 candidatos).</span>), `candidates`.

## get_table_details {#get_table_details}

> Detalles consolidados de una tabla o vista de base de datos: columnas, claves primarias y foráneas, índices, desencadenadores, código y SQL que la leen o escriben en ella, y
> documentación; cada elemento incluye la procedencia del origen (scope, branch, commit, uncommitted) y la certeza.

| Argumento | Tipo | Predeterminado | Reglas |
|---|---|---|---|
| `table` | string | **obligatorio** | Nombre o clave: `Orders`, `dbo.Orders`, `table:dbo.orders`. |
| `projectIds` | string[] | todos con permiso de lectura | |
| `includeInferred` | boolean | `false` | Incluir usos potenciales, como menciones en el texto. |
| `minimumCertainty` | string | – | Consulte [Certeza](#certainty). |
| `branch`, `approvedOnly`, `committedOnly` | | | Consulte [Filtros de evidencias](#common-filters). |

**Resultado.** `table` (resumen de entidad), `definitions[]`, `columns[]` (`name`, `dataType`, `nullable`, `primaryKey`, `foreignKey`,
`references` – la clave de la columna referenciada, `description`, `sources` como `database/schema.sql:10 (verified, uncommitted)`),
`foreignKeys[]`, `referencedBy[]`, `indexes[]`, `triggers[]`, `usedBy[]` (código y SQL que leen la tabla o escriben en ella), `documentation[]`
(todos como relaciones) y `notes[]` (por ejemplo, que se han excluido los usos inferidos).

## find_entities {#find_entities}

> Busque entidades técnicas (tablas, columnas, desencadenadores, procedimientos, clases, métodos, endpoints, funcionalidades, servicios, ...) por nombre.
> Las ubicaciones incluyen el ámbito (local/approved), la rama, el commit y el estado sin confirmar; las entidades definidas únicamente en archivos sin confirmar se etiquetan con
> uncommittedOnly.

| Argumento | Tipo | Predeterminado | Reglas |
|---|---|---|---|
| `name` | string | **obligatorio** | Un nombre o parte de un nombre (sin distinguir entre mayúsculas y minúsculas). |
| `kinds` | string[] | todos | Por ejemplo, `table`, `view`, `trigger`, `procedure`, `class`, `interface`, `method`, `endpoint`, `feature`, `service`. |
| `projectIds` | string[] | todos con permiso de lectura | |
| `exact` | boolean | `false` | Coincidencia exacta de nombre, sin distinguir entre mayúsculas y minúsculas. |
| `page` | integer | `1` | |
| `pageSize` | integer | `25` | Limitado al intervalo 1–100. |
| `branch`, `approvedOnly`, `committedOnly` | | | Consulte [Filtros de evidencias](#common-filters). |

**Resultado.** `page`, `pageSize`, `hasMore` y `entities[]` (resúmenes de entidad). Las coincidencias exactas de nombre aparecen primero; después se ordena por tipo (aplicación,
funcionalidad, servicio, módulo, endpoint, clases … tablas, columnas … documentos) y nombre. Si no hay coincidencias, se devuelve una lista vacía, no un error.

## get_entity_relationships {#get_entity_relationships}

> Las definiciones de una entidad y sus relaciones directas entrantes y salientes, con certeza (verified, documented, inferred, unknown) y
> ubicaciones de evidencia (scope, branch, commit, uncommitted). Solo se incluyen las verificadas y documentadas, salvo que se establezca includeInferred o
> minimumCertainty=inferred.

| Argumento | Tipo | Predeterminado | Reglas |
|---|---|---|---|
| `entity` | string | **obligatorio** | Clave o nombre; consulte [Claves de entidad](#entity-keys). |
| `projectIds` | string[] | todos con permiso de lectura | |
| `includeInferred` | boolean | `false` | Con este argumento también se enumeran las referencias sin resolver. |
| `limit` | integer | `50` | Relaciones por dirección, limitado al intervalo 1–500. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Consulte más arriba. |

**Resultado.** `entity` (resumen), `definitions[]`, `outgoing[]`, `incoming[]` (relaciones), `children[]` (entidades contenidas, como las
columnas de una tabla), `truncated` (más relaciones que `limit`) y `notes[]`.

## trace_dependencies {#trace_dependencies}

> Recorrido de dependencias de varios niveles desde una entidad: descendente (de qué depende), ascendente (qué depende de ella) o ambos. Acotado,
> determinista, con detección de ciclos y notas sobre la integridad del resultado. Las aristas respaldadas únicamente por cambios locales sin confirmar se etiquetan con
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
| `projectIds`, `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Consulte más arriba. |

**Resultado.** `root` (nodo), `direction`, `depth` (el valor aplicado), `nodes[]`, `edges[]`, `cycles[]` (listas de claves), `unresolvedEdges[]`
(un máximo de 100), `completeness` e `includedCertainty`. `trace_dependencies` sobre `module:<name>` sigue `depends_on` entre subproyectos.

## analyze_impact {#analyze_impact}

> Qué aplicaciones, servicios, clases, endpoints, tablas, desencadenadores, procedimientos, funcionalidades y documentos pueden verse afectados al cambiar una
> entidad. Agrupados por tipo, con rutas de dependencias, la certeza del eslabón más débil, evidencias y una evaluación explícita de la integridad del resultado. Las relaciones
> inferidas solo se incluyen si se solicitan; los elementos a los que se llega únicamente a través de cambios locales sin confirmar se etiquetan con pathUncommitted.

| Argumento | Tipo | Predeterminado | Reglas |
|---|---|---|---|
| `entity` | string | **obligatorio** | Clave o nombre, por ejemplo, `table:dbo.orders` u `Orders`. |
| `projectIds` | string[] | todos con permiso de lectura | |
| `depth` | integer | `3` | Limitado al intervalo 1–8. |
| `includeInferred` | boolean | `false` | |
| `maxNodes` | integer | `100` | Entidades afectadas, limitado al intervalo 1–1000. |
| `includeDiagram` | boolean | `false` | Devolver también un diagrama Mermaid en `mermaid`. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Consulte más arriba. |

Un cambio en una entidad también cambia sus partes: el análisis parte de la entidad **y** de las partes que contiene (las columnas de una tabla, los
miembros de una clase), enumeradas en `includedParts`.

**Resultado.** `target` (nodo), `includedParts[]`, `affectedProjects[]`, `groups[]` (`kind`, `count`, `items[]`), `unresolvedEdges[]`,
`cycles[]`, `completeness`, `includedCertainty`, `mermaid` (si se solicita) y el `disclaimer` <span class="ci-msg">Derivado únicamente de evidencias indexadas
y respaldadas por fuentes. La ausencia de un resultado no demuestra la ausencia de una dependencia.</span> Cada elemento: `entity` (nodo), `distance`,
`pathCertainty` (la certeza más baja a lo largo de la ruta), `pathUncommitted`, `explanation` (la cadena de dependencias expresada en palabras) y `path[]`
(aristas).

## get_impact_diagram {#get_impact_diagram}

> Diagrama de flujo Mermaid del grafo de relaciones de una entidad (línea continua = verificado/documentado, línea de puntos = inferido/sin resolver).

| Argumento | Tipo | Predeterminado | Reglas |
|---|---|---|---|
| `entity` | string | **obligatorio** | Clave o nombre. |
| `direction` | string | `upstream` | `upstream`, `downstream` o `both` (tenga en cuenta que el valor predeterminado es distinto). |
| `depth` | integer | `3` | Se limita al intervalo 1–8. |
| `includeInferred` | boolean | `false` | |
| `projectIds`, `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Véase más arriba. |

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

> La estructura de un proyecto: sus subproyectos (los proyectos de una solución .NET, paquetes de espacios de trabajo npm/pnpm/yarn, paquetes
> Dart/Flutter, módulos Go, crates de Cargo, módulos Maven/Gradle, paquetes Python) con su tipo (web, worker, consola, escritorio, aplicación, biblioteca,
> prueba), framework de destino, ruta y recuentos de archivos; dependencias entre proyectos (dependsOn/usedBy); puntos de entrada; proyectos de prueba;
> soluciones y espacios de trabajo con sus miembros y carpetas de solución; un árbol de carpetas compacto con los archivos indexados por clase; y las carpetas
> de origen configuradas en ContextIndex. […] Los datos proceden de los manifiestos de compilación indexados (.sln/.slnx, .csproj, package.json,
> pubspec.yaml, go.mod/go.work, Cargo.toml, pom.xml, settings.gradle, pyproject.toml) y están verificados. El resultado está acotado y optimiza el uso de tokens;
> añada includePackages para obtener los paquetes externos con sus versiones.

| Argumento | Tipo | Predeterminado | Reglas |
|---|---|---|---|
| `projectId` | string | todos los proyectos con acceso de lectura (como máximo 10) | Id o nombre. |
| `depth` | integer | `2` | Profundidad del árbol de carpetas, 0–4; `0` lo omite. |
| `includePackages` | boolean | `false` | Enumera los paquetes externos de cada subproyecto con sus versiones (de lo contrario, solo los recuentos). |
| `maxNodes` | integer | `200` | Subproyectos y nodos de carpetas por proyecto, 1–1000. |

**Resultado.** `projects[]` y `notes[]` (por ejemplo, <span class="ci-msg">Solo se describen los primeros 10 de los 12 proyectos con acceso de lectura; indique
projectId para obtener otro.</span>). Por proyecto: `projectId`, `projectName`, `subProjectCount`, `solutions[]` (`key`, `name`, `kind`:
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

> Sin projectId: enumera los proyectos accesibles con estadísticas. Con projectId: carpetas de origen, rama/commit de Git, enlaces a otros
> proyectos, estadísticas de documentos/entidades/relaciones, modelo de embeddings y un breve resumen subProjects (nombres y tipos de los
> subproyectos encontrados en los manifiestos de compilación). Las carpetas de origen configuradas no son los subproyectos del proyecto: para obtener los subproyectos,
> las soluciones, los módulos, las dependencias entre ellos y la estructura de carpetas, llame a get_project_structure.

| Argumento | Tipo | Predeterminado | Reglas |
|---|---|---|---|
| `projectId` | string | – | Sin él: una lista de todos los proyectos con acceso de lectura. |

**Resultado.** Una lista de proyectos, o un proyecto, con: `id`, `name`, `enabled`, `indexingMode`, `folders[]` (`id`, `name`, `kind`,
`enabled`, `path` – solo para gestores, `gitMode`, `gitRef`, `scope`, `lastIndexedAt`, `lastIndexedBranch`, `lastIndexedCommit`),
`linkedProjects[]`, `documents`, `chunks`, `entities`, `relations`, `unresolvedRelations`, `embeddedChunks`, `documentsByKind`,
`entitiesByKind`, `relationsByCertainty`, `lastIndexedAt`, `lastRunStatus` y `storage`. Con `projectId`, también `embeddingModel` y
`subProjects` (`count`, `items[]` con `name`, `type`, `ecosystem`, y un `hint` para llamar a `get_project_structure`).

## get_indexing_status {#get_indexing_status}

> Estado de indexación: trabajos en curso con su progreso, últimas ejecuciones (correctas), embeddings pendientes, relaciones sin resolver y problemas recientes.

| Argumento | Tipo | Predeterminado | Reglas |
|---|---|---|---|
| `projectId` | string | todos los proyectos con acceso de lectura | |

**Resultado.** `projects[]` con `projectId`, `running`, `lastRun`, `lastSuccessfulRun`, `queuedRuns`, `documents`, `chunks`,
`embeddedChunks`, `unresolvedRelations` y `recentProblems[]` (`id`, `runId`, `stage`, `component`, `severity`, `message`, `attempts`,
`createdAt`), y `recentRuns[]` (las últimas 10). Una ejecución: `id`, `projectId`, `status`, `trigger`, `fullRebuild`, `queuedAt`, `startedAt`,
`finishedAt`, `durationSeconds`, `filesDiscovered`, `filesAdded`, `filesChanged`, `filesUnchanged`, `filesDeleted`, `filesRenamed`,
`filesFailed`, `filesSkipped`, `chunksEmbedded`, `embeddingsPending`, `entitiesExtracted`, `relationsExtracted`, `summary`, `requestedBy`
y `timings` (duración de las etapas en milisegundos, bytes leídos, tiempo y porcentaje de CPU, máximo de memoria residente, archivos y embeddings por segundo).

## get_architecture_map {#get_architecture_map}

> Mapa de arquitectura de uno o varios proyectos en forma de grafo: aplicaciones, módulos (carpetas de nivel superior y subproyectos de los
> manifiestos de compilación), servicios, workers, controladores de API con sus endpoints, puntos de entrada, acceso a datos, objetos de base de datos y funcionalidades, con
> la comunicación entre ellos (relaciones agregadas con recuentos y evidencia). Los roles se etiquetan como verificado (tipo
> base del framework resuelto), documentado o inferido (convención de nombres); crossBoundary marca la comunicación entre módulos o proyectos. El resultado está acotado; los módulos
> grandes se contraen (indique sus ids en expand). Para obtener una lista compacta de subproyectos, sus dependencias, puntos de entrada y pruebas, utilice
> get_project_structure.

| Argumento | Tipo | Predeterminado | Reglas |
|---|---|---|---|
| `projectIds` | string[] | todos los que tienen acceso de lectura | |
| `expand` | string[] | – | Ids de nodos de módulos o grupos que se deben abrir, obtenidos de un resultado anterior (por ejemplo, `m:shop/backend`). |
| `maxNodes` | integer | `150` | Se limita al intervalo 1–1000. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Véase más arriba. |

**Resultado.** Un [grafo del explorador](#shared-objects) con `view: "architecture"`. Los nodos de módulos contienen `role`, `roleCertainty`
(`verified`, `documented` o `inferred`) y `properties.boundary` (`folder` para las carpetas de nivel superior).

## get_file_dependencies {#get_file_dependencies}

> Dependencias de un archivo a nivel de archivo: los archivos de los que depende (importaciones, referencias, llamadas, herencia, asignaciones, enlaces a documentación),
> los objetos de base de datos que lee o escribe, y los archivos y proyectos vinculados que dependen de él. Cada arista agrega relaciones entre entidades
> con un recuento y su evidencia más sólida (ruta, líneas, certeza).

| Argumento | Tipo | Predeterminado | Reglas |
|---|---|---|---|
| `projectId` | string | **obligatorio** | |
| `path` | string | **obligatorio** | `source/path`, una ruta o una clave de documento. |
| `direction` | string | `both` | `both`, `outgoing` (también `downstream`) o `incoming` (también `upstream`). En caso contrario: <span class="ci-msg">direction debe ser both, outgoing o incoming.</span> |
| `maxNodes` | integer | `150` | Se limita al intervalo 1–1000. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Véase más arriba. |

**Resultado.** Un [grafo del explorador](#shared-objects) con `view: "files"` y `focusId` (el nodo del archivo, por ejemplo,
`f:shop/backend/Orders.cs`). Las carpetas de origen aparecen como nodos de grupo.

## get_cross_project_map {#get_cross_project_map}

> Mapa entre proyectos: los proyectos con acceso de lectura (cada uno en su propia base de datos), los enlaces entre proyectos
> configurados y las relaciones que el enlazador resolvió de un proyecto a otro, agregadas por par de proyectos y clase. Con focusProjectId, las relaciones
> entre proyectos de ese proyecto se enumeran entidad por entidad. Las entidades de distintos proyectos nunca se fusionan; las resoluciones basadas solo en el nombre y las coincidencias
> de contratos de endpoints se consideran inferidas.

| Argumento | Tipo | Predeterminado | Reglas |
|---|---|---|---|
| `projectIds` | string[] | todos los que tienen acceso de lectura | |
| `focusProjectId` | string | – | Enumera las relaciones de este proyecto con otros proyectos, entidad por entidad. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Véase más arriba. |

**Resultado.** Un [grafo del explorador](#shared-objects) con `view: "cross-project"`; los nodos de proyectos contienen `storage`, `status` y `counts`
(`documents`, `entities`, `relations`). Si solo hay un proyecto con acceso de lectura, una nota indica <span class="ci-msg">Solo hay un proyecto con acceso de lectura
o seleccionado: no hay relaciones entre proyectos que mostrar.</span>

## Errores {#errors}

Los argumentos no válidos y la ausencia de conocimiento se devuelven como **resultados de herramientas con `isError: true`**, no como errores de protocolo. El texto es
`An error occurred invoking '<tool>': <message>`, por ejemplo,
<span class="ci-msg">Se ha producido un error al invocar «search_knowledge»: Mode debe ser hybrid, keyword o semantic.</span>

| Mensaje | Causa |
|---|---|
| <span class="ci-msg">Ninguna entidad indexada coincide con «…».</span> | No hay ninguna entidad con esta clave o nombre (en los proyectos con acceso de lectura, tras aplicar los filtros). |
| <span class="ci-msg">«…» coincide con N entidades. Utilice una de las claves. Candidatos: …</span> | Nombre ambiguo; consulte [Claves de entidad](#entity-keys). |
| <span class="ci-msg">Se requiere una clave o un nombre de entidad de 1-512 caracteres.</span> | `entity` vacío o demasiado largo. |
| <span class="ci-msg">No se encontró el proyecto «…» o no tiene acceso a él.</span> | Proyecto desconocido, deshabilitado o sin acceso de lectura. |
| <span class="ci-msg">La consulta debe contener 1-1000 caracteres.</span> | `query` vacío o demasiado largo. |
| <span class="ci-msg">Mode debe ser hybrid, keyword o semantic.</span> | `mode` no válido. |
| <span class="ci-msg">La paginación se limita a los primeros 1000 resultados; acote la consulta.</span> | `page` demasiado alto. |
| <span class="ci-msg">direction debe ser downstream, upstream o both.</span> | `direction` no válido (`trace_dependencies`, `get_impact_diagram`). |
| <span class="ci-msg">direction debe ser both, outgoing o incoming.</span> | `direction` no válido (`get_file_dependencies`). |
| <span class="ci-msg">minimumCertainty debe ser verified, documented o inferred.</span> | `minimumCertainty` no válido. |
| <span class="ci-msg">Especifique un documentId, o un projectId junto con una ruta (source/relative/path.md).</span> | `get_document` sin un documento. |
| <span class="ci-msg">No se encontró el documento o no tiene acceso a él.</span> | Documento desconocido o sin acceso de lectura. |
| <span class="ci-msg">Se requiere autenticación.</span> | La cuenta de quien realiza la llamada dejó de poder utilizarse (por ejemplo, por un bloqueo) mientras la credencial aún se aceptaba. |
| <span class="ci-msg">No se ha podido completar la solicitud. El error se ha registrado.</span> | Un error inesperado del servidor; los detalles solo figuran en el registro del servidor. |

**Cómo se registran y contabilizan los errores.** Estos errores se deben a la solicitud (un proyecto, documento o entidad desconocidos, falta de acceso,
argumentos no válidos o ausentes). El servidor los registra en una sola línea de nivel **Información** sin traza de pila, de modo que un cliente que solicita un
documento que no existe no llena de errores la página [Registros](../administration/logs), la exportación de registros, las alertas ni los contadores de
errores. Los [Análisis de MCP](../user-guide/mcp-analytics) los contabilizan como llamadas fallidas con el estado que la API HTTP utiliza para el mismo error
(400, 401, 403, 404 o 409). Solo los errores inesperados del servidor se registran con el nivel **Error** y la traza de pila; se contabilizan con el estado 500, y el
cliente recibe el mensaje genérico <span class="ci-msg">No se ha podido completar la solicitud. El error se ha registrado.</span>

Una llamada cancelada (el cliente envía `notifications/cancelled` o cierra la conexión) detiene el trabajo en el servidor y se registra como
cancelada en los análisis.

## Cambios respecto al prototipo {#changes-from-the-prototype}

Los agentes o prompts escritos para el servidor stdio del prototipo, implementado manualmente (antes de la versión 1), utilizan otros nombres:

| Prototipo | Actual |
|---|---|
| `trace_relations` (`entityId`; relaciones candidatas directas y documentadas) | `get_entity_relationships` (relaciones directas con certeza y evidencia) o `trace_dependencies` (varios niveles) |
| `get_index_statistics` | `get_project_information` (estadísticas) y `get_indexing_status` (ejecuciones, embeddings pendientes, problemas) |
| `allProjects=true` en `search_knowledge` | Omita `projectIds`: se busca en todos los proyectos con acceso de lectura |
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

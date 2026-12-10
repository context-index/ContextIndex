---
title: "Arquitectura"
description: "El monolito modular: los proyectos y sus dependencias, el enrutamiento del almacenamiento, el proceso de indexación, la búsqueda y el grafo, el entorno de ejecución del chat, MCP, la API HTTP y el host de plugins."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

ContextIndex es un **monolito modular** al estilo de Clean Architecture: un SDK de plugins y un núcleo de dominio sin dependencias, módulos
de aplicación con límites claros, infraestructura específica de cada proveedor y hosts ligeros. Los módulos se llaman directamente entre sí y se comunican mediante
eventos de dominio dentro del proceso, por lo que el producto se despliega como un único proceso, aunque podría dividirse más adelante.

Esta página sirve de mapa para los nuevos desarrolladores. Las pantallas se describen en la [guía del usuario](../user-guide/index.md) y la configuración en
[Administración](../administration/index.md); esta página explica cómo encajan las piezas y dónde se encuentra el código.

## Los proyectos {#the-projects}

Todos los proyectos de aplicación tienen como destino **.NET 11** (`net11.0`, `Directory.Build.props`; el SDK se fija mediante `global.json`). El SDK de plugins, las
utilidades de licencias, la herramienta para desarrolladores de plugins y los plugins de ejemplo también se compilan para `net10.0`, para que los plugins destinados a la versión anterior de .NET
sigan compilándose.

| Proyecto | Capa | Responsabilidad |
|---|---|---|
| `ContextIndex.Plugins.Sdk` | Contratos | Contratos de plugins (analizadores, analizadores de diagramas, conectores de origen, proveedores de embeddings, ubicación de modelos), el modelo de análisis, el manifiesto, SemVer. Sin dependencias. |
| `ContextIndex.Plugins.Licensing` | Contratos | Utilidades para plugins con licencia (archivos de licencia, firmas, protección contra el retroceso del reloj). |
| `ContextIndex.Core` | Dominio | Modelo de dominio, puertos (interfaces como `IKnowledgeIndexReader`), eventos de dominio, versión del producto (`ProductInfo`), el analizador del registro de cambios. Reexporta los contratos de plugins del SDK. |
| `ContextIndex.Analyzers` | Dominio | Los analizadores integrados: Markdown, texto, HTML/SVG, Mermaid, SQL, C# (Roslyn), Dart, el analizador Tree-sitter y su grafo de llamadas, el analizador estructural de código, manifiestos de configuración y compilación ([Analizadores y lenguajes](./analyzers.md)). |
| `ContextIndex.Modules.Projects` | Módulo | Proyectos, carpetas de origen, enlaces entre proyectos: validación, auditoría, eventos. |
| `ContextIndex.Modules.Indexing` | Módulo | El proceso de indexación, la detección de cambios, el registro de analizadores, el enlazador, los embeddings, el coordinador (cola y programador). |
| `ContextIndex.Modules.Knowledge` | Módulo | Búsqueda, documentos, jerarquía, recorrido del grafo, análisis de impacto, tablas, el explorador de grafos. |
| `ContextIndex.Modules.Identity` | Módulo | Usuarios, roles, permisos de proyecto, claves de API, ámbitos de acceso, auditoría, configuración inicial. |
| `ContextIndex.Modules.Reports` | Módulo | Métricas de uso, estadísticas, informes HTML y PDF. |
| `ContextIndex.Modules.Monitoring` | Módulo | Supervisor de recursos, análisis de solicitudes y de MCP, registros de indexación, calidad de búsqueda, alertas, agregaciones. |
| `ContextIndex.Modules.Chat` | Módulo | Chat de IA: conversaciones, el proceso RAG, herramientas de proyecto, búsqueda web, el entorno de ejecución compartido de modelos, el catálogo de modelos. |
| `ContextIndex.Modules.Notifications` | Módulo | Catálogo de eventos, suscripciones y permisos, el despachador de la bandeja de salida, canales de correo electrónico, Telegram, webhook y de la aplicación. |
| `ContextIndex.Modules.ClientSync` | Módulo | Agente cliente: dispositivos, códigos de inscripción, proyectos personales, orígenes del cliente y sesiones de sincronización (esquema), la directiva del agente cliente y el aviso a los administradores. |
| `ContextIndex.Infrastructure` | Infraestructura | El contexto de EF Core y la base de datos de gestión, configuración, el publicador de eventos, Git, conectores, proveedores de embeddings, el entorno de ejecución de plugins, enrutamiento del almacenamiento, los backends de endpoints de chat, actualizaciones, estadísticas de uso. |
| `ContextIndex.Infrastructure.Sqlite` | Infraestructura | SQLite: el almacén de conocimiento (FTS5, búsqueda vectorial SIMD dentro del proceso) y las migraciones de EF Core del proveedor de SQLite. |
| `ContextIndex.Infrastructure.PostgreSql` | Infraestructura | PostgreSQL: el almacén de conocimiento (`tsvector`, HNSW de pgvector), el conector del servidor y las migraciones de EF Core del proveedor de PostgreSQL. |
| `ContextIndex.Infrastructure.LlamaCpp` | Infraestructura | Modelos de chat GGUF locales con llama.cpp mediante LLamaSharp; el entorno de ejecución nativo se carga en la primera generación, nunca al iniciar. |
| `ContextIndex.Api` | Parte del host | La API HTTP con versiones (API mínimas) y su documento OpenAPI ([API HTTP](../http-api/index.md)). |
| `ContextIndex.Mcp` | Parte del host | Las herramientas MCP de solo lectura (`KnowledgeTools`), utilizadas por ambos transportes ([MCP](../mcp/index.md)). |
| `ContextIndex.Web` | Host | Interfaz de Blazor Server, la API, el endpoint MCP remoto, autenticación, trabajo en segundo plano. |
| `ContextIndex.Cli` | Host | La herramienta de línea de comandos: el servidor MCP por stdio, indexación sin interfaz, administración ([Referencia de la CLI](../cli/index.md)). |
| `ContextIndex.AppHost` | Host | Orquestación opcional con .NET Aspire ([Ejecutar desde Visual Studio](./visual-studio#contextindexapphost-net-aspire)). |

### Dependencias entre proyectos {#project-dependencies}

Las flechas son referencias `ProjectReference`. Los módulos dependen solo de Core y de los módulos situados debajo de ellos; la infraestructura implementa los puertos y
ensambla los módulos; los hosts solo ensamblan la infraestructura.

```mermaid
flowchart TD
    Web[ContextIndex.Web] --> Api[ContextIndex.Api]
    Web --> Mcp[ContextIndex.Mcp]
    Web --> Llama[Infrastructure.LlamaCpp]
    Web --> Sqlite[Infrastructure.Sqlite]
    Web --> Pg[Infrastructure.PostgreSql]
    Web --> Analyzers[ContextIndex.Analyzers]
    Cli[ContextIndex.Cli] --> Mcp
    Cli --> Sqlite
    Cli --> Pg
    Cli --> Analyzers
    Api --> Infra[ContextIndex.Infrastructure]
    Mcp --> Infra
    Sqlite --> Infra
    Pg --> Infra
    Llama --> Chat
    Infra --> Projects[Modules.Projects]
    Infra --> Indexing[Modules.Indexing]
    Infra --> Knowledge[Modules.Knowledge]
    Infra --> Identity[Modules.Identity]
    Infra --> Reports[Modules.Reports]
    Infra --> Monitoring[Modules.Monitoring]
    Infra --> Chat[Modules.Chat]
    Infra --> Notifications[Modules.Notifications]
    Infra --> ClientSync[Modules.ClientSync]
    Infra --> Licensing[Plugins.Licensing]
    Chat --> Knowledge
    Knowledge --> Indexing
    Monitoring --> Knowledge
    Monitoring --> Reports
    Reports --> Indexing
    Notifications --> Identity
    Indexing --> Projects
    Identity --> Projects
    ClientSync --> Projects
    Projects --> Core[ContextIndex.Core]
    Analyzers --> Core
    Core --> Sdk[ContextIndex.Plugins.Sdk]
    Licensing --> Sdk
```

Reglas que mantienen esta estructura (también en [Contribuir](./contributing.md#code-guidelines)):

- Core no tiene más dependencias que el SDK; los módulos dependen de los puertos de Core; la infraestructura los implementa.
- `ContextIndex.UnitTests` contiene las pruebas de los analizadores y no debe hacer referencia a EF Core: las pruebas del analizador de C# dependen de que los tipos de EF Core
  no puedan resolverse ([Pruebas](./testing.md#the-four-suites)).
- Nunca se escribe en los orígenes indexados: solo cambian las bases de datos propias de ContextIndex.

## Hosts y composición {#hosts-and-composition}

Los tres hosts llaman a la misma raíz de composición, `AddContextIndex` (`src/ContextIndex.Infrastructure/DependencyInjection.cs`), con un
tipo de host (`ContextIndexHostKind`):

| Tipo de host | Proceso | Qué ensambla |
|---|---|---|
| `Web` | `ContextIndex.Web` | Todo, además de los servicios en segundo plano (más abajo). |
| `Cli` | `contextindex <command>` | Los módulos dentro del proceso, **sin** programación en segundo plano: `contextindex index` ejecuta el proceso de indexación directamente. |
| `McpStdio` | `contextindex mcp` | Recuperación de información de solo lectura. El servidor MCP local nunca crea ni actualiza un esquema ([Migraciones de bases de datos](./database-migrations.md#who-applies-migrations)). |

### Trabajo en segundo plano en el host web {#background-work-in-the-web-host}

Solo el host web ejecuta servicios hospedados:

| Servicio | Finalidad |
|---|---|
| `IndexingCoordinator` | Cola de indexación duradera (guardada de forma persistente como ejecuciones), agrupación de solicitudes, el programador por intervalos, supervisores del sistema de archivos con agrupación de eventos sucesivos, recuperación de ejecuciones interrumpidas al iniciar. Ejecuta dos ejecuciones de indexación al mismo tiempo de forma predeterminada (`ContextIndex:Monitoring:Budgets:MaxConcurrentIndexingRuns`, como máximo 16): los proyectos tienen sus propias bases de datos, por lo que los distintos proyectos se indexan en paralelo. |
| `StorageJobRunner` | Trabajos de traslado de proyectos a otra base de datos y de reindexación. |
| `DatabaseConnectorHealthMonitor`, `FirstRunConnectorImport` | Estado de la conexión PostgreSQL guardada; importación de una conexión proporcionada durante la configuración inicial. |
| `NotificationDispatcher` | La bandeja de salida duradera `ci_notification_deliveries` con reintentos y esperas progresivas. |
| `ResourceMonitor`, `AlertEvaluator`, `MetricRollupService`, `TelemetryFlushService` | Recursos del sistema, alertas, agregaciones de métricas y telemetría de solicitudes y de MCP. |
| `UsageFlushService`, `UsageStatisticsBackgroundService` | Métricas de uso; las estadísticas de uso anónimas. |
| `ChatRuntimeMaintenanceService`, `ModelEventFlushService` | Ahorro de energía y mantenimiento de los modelos de chat cargados; el registro de eventos de modelos. |
| `UpdateCheckBackgroundService` | La comprobación opcional de actualizaciones. |
| `MaintenanceService` | Mantenimiento diario de la retención. |
| `PluginAuditFlushService`, `ServiceLifecycleNotifier` | Eventos de plugins registrados antes de que la base de datos estuviera lista; notificaciones de inicio y parada del servicio. |

### Eventos de dominio {#domain-events}

`ContextIndex.Core.Events` define los eventos dentro del proceso (`IndexRunQueued`, `IndexRunStarted`, `IndexRunProgressed`,
`IndexRunCompleted`, `ProjectChanged`, `SettingsChanged`, `ModelInstalled`) y el publicador `IDomainEventPublisher`. Los controladores
implementan `IDomainEventHandler<TEvent>` y se registran en el método `Add…Module` del módulo; los fallos de los controladores se registran y nunca
se propagan al publicador. Por ejemplo, el coordinador de indexación gestiona `ProjectChanged` y `SettingsChanged` para reprogramar los proyectos.

### Blazor Server y el despachador del circuito {#blazor-server-and-the-circuit-dispatcher}

La interfaz interactiva utiliza Blazor Server. El despachador de un circuito gestiona sus eventos, renderizados y navegaciones de uno en uno, y
Microsoft.Data.Sqlite, EF Core sobre SQLite y la inferencia de ONNX ejecutan el trabajo «asíncrono» de forma síncrona, por lo que una consulta lenta en el despachador retrasaría
cada clic de ese usuario. Por ello, las páginas nunca ejecutan trabajo de los servicios en el despachador:

- Las páginas derivan de `AppComponentBase` y llaman a los servicios mediante `QueryAsync` / `ExecuteAsync` (con un límite de operaciones por usuario) o
  `WithServicesAsync` / `InBackgroundAsync`. Ejecutan el trabajo en el grupo de subprocesos (`CircuitWork`) y dejan de esperarlo cuando se abandona
  la página; los resultados se asignan después del `await`, de vuelta en el despachador.
- La búsqueda global de la barra superior (`ContextIndex.Web.QuickSearch`) ejecuta sus grupos de la misma forma, con un token de cancelación por
  pulsación de tecla, de modo que una consulta sustituida por otra se detiene de inmediato (en SQLite mediante `sqlite3_interrupt`).

## Almacenamiento: una base de datos de gestión y una base de datos por proyecto {#storage}

Una **base de datos de gestión** (SQLite o PostgreSQL, una por instalación) contiene usuarios, roles, permisos, claves de API, datos de OAuth
(OpenIddict), proyectos, carpetas de origen, enlaces entre proyectos, ejecuciones de indexación, diagnóstico, auditoría, uso, configuración, aprobaciones de plugins, el
perfil del conector de base de datos, las asignaciones de bases de datos por proyecto y los trabajos de almacenamiento. Su esquema se versiona mediante migraciones de EF Core
([Migraciones de bases de datos](./database-migrations.md)).

El **conocimiento del proyecto** (documentos, fragmentos, secciones, entidades, relaciones, vectores) reside en una base de datos por proyecto: un archivo SQLite
gestionado en `<data>/projects`, o una base de datos PostgreSQL aprovisionada mediante la única conexión PostgreSQL guardada. Los proyectos creados
antes de la introducción de las bases de datos por proyecto, y las instalaciones en modo de compatibilidad (`ContextIndex:Storage:AllowSharedStorage`), utilizan las tablas de conocimiento
compartidas (`kn_*`) de la base de datos de gestión. Las tablas de conocimiento tienen su propia versión de esquema (`kn_meta.schema_version`).

```mermaid
flowchart LR
    Modules["Modules<br/>(search, graph, chat, MCP, API)"] -->|IKnowledgeIndexReader / Writer| Router[KnowledgeStoreRouter]
    Router -->|project id: active database| Pool[KnowledgeStorePool]
    Router -->|id: storage slot| Pool
    Pool --> S1[("SQLite file<br/>data/projects/docs-8f4c1c76.db")]
    Pool --> P1[("PostgreSQL database<br/>ci_orders_3f2a9c1b07")]
    Pool --> Shared[("Shared kn_* tables<br/>in the management database")]
```

- **`KnowledgeStoreRouter`** es el único almacén lógico que ven los módulos (`IKnowledgeIndexReader` / `IKnowledgeIndexWriter`). Las llamadas por
  proyecto se dirigen a la base de datos **activa** del proyecto; las llamadas por id se enrutan según la posición de almacenamiento codificada en el id; las lecturas de varios proyectos se distribuyen
  entre las bases de datos de los proyectos con concurrencia limitada. Solo se devuelven filas de la base de datos activa de cada proyecto, por lo que se ocultan las copias
  obsoletas que queden en otra base de datos.
- **Combinación de clasificaciones.** Las listas cuyas puntuaciones son comparables (el mismo motor de texto completo o la similitud coseno del mismo modelo de embeddings)
  se combinan por puntuación; las listas de palabras clave de varias bases de datos de un mismo motor se vuelven a puntuar primero con estadísticas de todo el corpus (IDF de todo
  el corpus y longitudes de fragmento normalizadas de nuevo). Ambos motores calculan el BM25 de FTS5 sobre los mismos tokens (versión 2 del esquema de conocimiento), por lo que las listas
  de palabras clave de SQLite y PostgreSQL se ordenan de la misma forma; las listas de escalas diferentes (palabras clave frente a semántica, distintos modelos de embeddings) se fusionan por
  posición (fusión de rangos recíprocos). Las bases de datos que fallan o son lentas se notifican por proyecto (`failedProjects`) y se omiten.
- **`KnowledgeStorePool`** abre las bases de datos de los proyectos bajo demanda (el esquema se comprueba una vez por proceso), las comparte entre quienes realizan las llamadas,
  las cierra tras `ContextIndex:Storage:IdleCloseMinutes` (10 de forma predeterminada) sin uso y cierra las que llevan más tiempo sin utilizarse cuando se supera
  `ContextIndex:Storage:MaxOpenDatabases` (64 de forma predeterminada). El cierre libera las conexiones del grupo, las cachés y las instantáneas vectoriales en memoria de SQLite; una base de datos nunca se cierra
  mientras está cedida para su uso. En PostgreSQL, las conexiones inactivas de las bases de datos inactivas se cierran cuando se supera el presupuesto de conexiones.
- Los **ids de conocimiento** llevan la posición de la base de datos en los bits más significativos: `id = slot × 2^40 + local id`. Las tablas compartidas ocupan la posición 0 (los ids de
  las instalaciones anteriores no cambian), las bases de datos dedicadas utilizan las posiciones 1–8191 y los ids se mantienen por debajo de 2^53 (exactos en JavaScript y JSON).
  Cuando un proyecto se traslada a otra base de datos, sus ids cambian; las rutas y las claves de entidad no cambian, por lo que los clientes citan `project/source/path:lines` o
  claves de entidad (`KnowledgeIds.cs`).
- **SQLite** utiliza WAL, `busy_timeout`, lecturas mediante archivos asignados a memoria y un único escritor dentro del proceso por archivo, por lo que los distintos proyectos se indexan en paralelo.
  **PostgreSQL** utiliza un `tsvector` con los tokens de FTS5 (`kn_chunks.search_vector`, escrito por `PostgresFullText`, índice GIN) ordenado con
  el BM25 de FTS5, y pgvector con un índice HNSW por modelo de embeddings
  ([Búsqueda por palabras clave en PostgreSQL](../administration/database.mdx#keyword-search-on-postgresql)).

La elección entre ambos, la conexión, el aprovisionamiento y el traslado de proyectos son temas de administración:
[Base de datos](../administration/database.mdx) y [Conexiones de base de datos](../administration/database-connections.mdx).

## El proceso de indexación {#the-indexing-pipeline}

`IndexingPipeline` (`ContextIndex.Modules.Indexing/Pipeline`) convierte los archivos de las carpetas de origen de un proyecto en conocimiento. Un
bloqueo exclusivo por proyecto (`ProjectIndexLease`) garantiza que solo una ejecución indexe un proyecto a la vez, también entre el host web y la CLI.

```mermaid
flowchart LR
    A[Connector<br/>lists files] --> B[Change detection<br/>blob id, size and mtime, SHA-256]
    B --> C[Analyzers<br/>content, fragment, corpus]
    C --> D[Storage<br/>atomic replace per document]
    D --> E[Linker<br/>resolve relation targets]
    E --> F[Embeddings<br/>missing vectors per model]
    F --> G[(Project database)]
```

1. **Orígenes.** Un conector enumera los archivos de una carpeta: un árbol de trabajo de Git (`git ls-files`, respeta `.gitignore`, marca los archivos
   sin confirmar, admite worktrees vinculados), una referencia de Git o una réplica privada de un repositorio remoto (lee blobs confirmados, nunca el árbol
   de trabajo), o el sistema de archivos sin más (interpreta `.gitignore`). La selección de archivos (`FileSelection/FileFilter.cs`) aplica las listas de extensiones, las
   exclusiones y las reglas para archivos con secretos.
2. **Detección de cambios.** Los ids de blobs de Git o el tamaño y la fecha de modificación permiten omitir los archivos sin cambios; un hash SHA-256 del contenido confirma un cambio. Los archivos
   eliminados solo se quitan tras un análisis completo; los cambios de nombre se detectan mediante el hash del contenido (se reutilizan sus embeddings).
3. **Análisis.** Los analizadores pertinentes se ejecutan de forma aislada, con tiempos de espera y un disyuntor. Los bloques de código delimitados y los bloques HTML de
   la documentación se derivan a analizadores de fragmentos (SQL, Mermaid, HTML). Los analizadores de corpus (C# con Roslyn, manifiestos de compilación) ven una carpeta
   completa. Cada analizador devuelve entidades, relaciones con su certeza, secciones y fragmentos con intervalos de líneas exactos. Los lenguajes con una
   gramática de Tree-sitter (TypeScript, Python, Java, Go, Rust, C/C++, ...) se procesan con el analizador `tree-sitter`, y sus llamadas entre
   archivos con el analizador de corpus `tree-sitter-calls`; los demás lenguajes (Kotlin, Swift, PowerShell, ...) se procesan con el analizador estructural `code`,
   que también actúa como alternativa del analizador Tree-sitter, y los formatos de configuración con el analizador `config`. La versión del analizador
   forma parte de la huella de cada documento, por lo que una nueva versión del analizador vuelve a analizar sus archivos. Más detalles:
   [Analizadores y lenguajes](./analyzers.md).
4. **Almacenamiento.** Un documento se sustituye de forma atómica junto con sus fragmentos, secciones y hechos. Los hechos se delimitan por origen (`file`,
   `corpus:<analyzer>`, `linker:mentions`).
5. **Vinculación** (`KnowledgeLinker`, `EntityResolver`). Los destinos de las relaciones se resuelven dentro del proyecto y de sus proyectos vinculados: primero por
   clave exacta, después por nombre único (`resolution: name`); en los demás casos, `ambiguous`, `unresolved` o `external`. Las posibles relaciones (menciones en el texto,
   etiquetas de diagramas) se añaden como *inferidas*.
6. **Embeddings** (`EmbeddingIndexer`). Los vectores que faltan se calculan por cada par (modelo, hash del texto); los distintos modelos nunca comparten un espacio
   vectorial y nunca se vuelve a generar el embedding de un texto que no ha cambiado. El proveedor ONNX integrado realiza la inferencia de cada texto sin relleno (tamaño de lote 1) con
   operadores de un solo subproceso y ejecuta de forma concurrente un texto por núcleo físico en una sesión compartida, de modo que los vectores no dependen de los
   textos que compartan una llamada y son reproducibles; una consulta de búsqueda durante la indexación no espera al lote de indexación.

Los reintentos (`RetryPolicy`), la cancelación, el progreso (`IndexProgressTracker`, el evento `IndexRunProgressed`) y el diagnóstico por archivo forman parte
del proceso de indexación; el presupuesto de CPU para la indexación limita su actividad (`IIndexingThrottle`).

### El analizador incremental de corpus de C# {#the-incremental-c-corpus-analyzer}

El analizador de corpus de C# es incremental (`IIncrementalCorpusAnalyzer`). Sigue compilando todos los archivos de la carpeta, pero, tras un cambio,
solo vuelve a extraer los hechos de los archivos modificados y de los archivos que nombran una declaración modificada:

- Compara la **superficie de declaraciones** anterior con la actual (firmas, atributos, inicializadores de campos; sin cuerpos, comentarios ni
  espacios en blanco). Una edición que solo afecta al cuerpo vuelve a analizar únicamente el archivo editado; si se cambia el nombre o el tipo de un miembro, o se elimina, también se vuelve a analizar cada archivo que
  mencione su nombre, de modo que quienes lo llaman pierden sus relaciones de llamada o estas se trasladan.
- Los cambios cuyo efecto no puede rastrearse por nombre desencadenan un análisis completo: tipos base, operadores, indexadores y delegados, directivas using globales,
  miembros enlazados mediante patrones del lenguaje (`GetEnumerator`, `Deconstruct`, operadores de consulta, …), cambios en los encabezados de tipos de los que derivan
  otros tipos y cambios que afectan a más de la mitad de los archivos.
- Los hechos de EF Core (entidades, asignaciones de `ToTable` / `[Table]`) se conservan por archivo en el estado del analizador (`kn_meta`, clave
  `corpus-state:<analyzer>:<folder>`); cuando cambian, se vuelven a analizar los archivos que los declaran y todos los DbContexts. El estado se borra
  mientras se escriben los hechos y cuando falla un análisis, por lo que a una ejecución interrumpida le sigue un análisis completo; una reconstrucción completa lo ignora.

La selección por nombre es una aproximación conservadora que se contrasta con análisis completos en las pruebas, no una demostración; una
reconstrucción completa vuelve a obtenerlo todo. El diagnóstico de los archivos que no se vuelven a analizar no se notifica de nuevo.

## El modelo de conocimiento {#the-knowledge-model}

- Las **claves de entidad** están normalizadas y son estables por proyecto: `table:sales.orders`, `column:sales.orders.customerid`,
  `type:myapp.orders.orderservice`, `method:myapp.orders.orderservice.save(order)`, `endpoint:get /api/orders/{id}`,
  `document:docs/orders.md`, `section:docs/orders.md#l12`. Las referencias que solo contienen un nombre utilizan `any:<name>`.
- La **certeza** se asocia a cada definición de entidad y relación, y nunca se eleva: `verified` (analizador o compilador),
  `documented` (indicado en la documentación), `inferred` (posible, basado en el nombre; solo bajo petición), `unknown`. El DDL de un archivo `.sql` de una
  carpeta de código está *verificado*; el DDL de la documentación está *documentado*. La recuperación de información predeterminada incluye hechos verificados y documentados; los hechos
  inferidos requieren `includeInferred=true` y se etiquetan.
- **Procedencia**: proyecto, carpeta de origen, ruta, intervalo de líneas, rama y commit de Git, y si el archivo tenía cambios sin confirmar.

## Búsqueda y recuperación de información {#search-and-retrieval}

La búsqueda por palabras clave (FTS5 en SQLite, `tsvector` en PostgreSQL) y la búsqueda semántica (un recorrido SIMD exacto de instantáneas vectoriales en memoria en
SQLite, pgvector en PostgreSQL) se ejecutan en cada base de datos de proyecto. El modo híbrido fusiona las dos listas mediante fusión de rangos recíprocos. Cuando la consulta
nombra un símbolo que define uno de los archivos de origen presentes en los resultados (su nombre de archivo o una entidad indexada), las coincidencias en archivos de prueba pierden una pequeña
parte configurable de su puntuación (*Configuración → Valores predeterminados de búsqueda → Penalización de archivos de prueba*, 10 % de forma predeterminada, 0 = desactivada), de modo que la definición aparece
antes que sus pruebas; las consultas sobre pruebas no se ven afectadas (`TestFiles`, [Las definiciones antes que sus pruebas](../user-guide/search.mdx#definitions-before-tests)).
Los resultados se agrupan por documento y se paginan; entre proyectos, el enrutador combina las clasificaciones de cada base de datos como se describe [más arriba](#storage). Las consultas
del grafo (dependencias, análisis de impacto, relaciones entre entidades) recorren las relaciones resueltas con filtros de certeza, en anchura, con
límites de profundidad y de nodos.

### El explorador de grafos {#the-graph-explorer}

El explorador (`/graph` en la interfaz, `/api/v1/graph/explorer/…`, las herramientas MCP `get_architecture_map`, `get_file_dependencies` y
`get_cross_project_map`) se construye únicamente a partir de hechos indexados respaldados por los orígenes. Sus vistas se describen en la guía del usuario
([Explorador de grafos](../user-guide/graph-explorer.mdx)); su funcionamiento interno:

- Los **ids de nodo** están cualificados por proyecto y son estables: `e:{project}|{entity key}` (entidades), `f:{project}/{source}/{path}` (archivos), `d:…`
  (directorios), `s:…` (carpetas de origen), `m:…` (módulos), `p:{project}` (proyectos). Las entidades de distintos proyectos nunca se fusionan,
  ni siquiera cuando comparten una clave. Una relación solo sale de un proyecto cuando el enlazador la ha resuelto mediante un enlace entre proyectos configurado;
  las relaciones resueltas entre proyectos **solo por nombre** se notifican como inferidas, y los endpoints con exactamente la misma clave en dos proyectos
  conectados mediante un enlace *depende de* aparecen como una arista `implemented_by` inferida (resolución `link-key`).
- Los **roles de arquitectura** llevan un `roleCertainty`: *verificado* cuando un tipo base resuelto por el compilador demuestra el rol (`BackgroundService`,
  `IHostedService`, `DbContext`, `ControllerBase`, `Hub` de SignalR) o el tipo expone un endpoint, *documentado* para las clases declaradas en
  la documentación, *inferido* para las convenciones de nomenclatura (`…Service`, `…Repository`, `…Client`, `Program`, `main`). Los límites de los módulos son
  las carpetas de primer nivel (inferidos).
- **Autorización.** El acceso a cada proyecto solicitado se autoriza individualmente y se lee desde su propia base de datos; las relaciones hacia proyectos que
  quien realiza la llamada no puede leer aparecen como referencias sin resolver. Los proyectos que fallan se enumeran en `failedProjects`; el resto se sigue devolviendo.
- **Límites.** `depth`, `maxNodes` (150 de forma predeterminada, como máximo el límite de nodos del grafo configurado) y `maxEdges` (cuatro por nodo de forma predeterminada) están limitados
  por los límites del grafo de la configuración; se expanden como máximo 40 nodos por solicitud. Por solicitud, el grafo de archivos enumera como máximo 20 000 archivos y
  analiza las dependencias de un máximo de 600; cada vista lee como máximo 30 000 claves de entidad y 60 000 filas de relaciones; el mapa de arquitectura
  conserva como máximo 400 componentes por proyecto. Cuando se alcanza un límite, el resultado lo indica (`truncated`, `omittedNodes`, `omittedEdges`,
  `scanLimitReached`, notas).
- **Sin estado y con caché.** La solicitud lleva el estado completo de la vista (los enlaces se pueden compartir). Los ciclos se detectan en el grafo
  devuelto (componentes fuertemente conexos, se enumeran hasta 20, aristas marcadas con `inCycle`). Los resultados completos se almacenan en caché durante 90 segundos por
  solicitante, proyectos con permiso de lectura, solicitud y generación de conocimiento; los resultados parciales y el mapa entre proyectos no se almacenan en caché.
- **Lienzo.** Cytoscape.js (MIT), autoalojado en `wwwroot/lib/cytoscape`, con una disposición determinista. La vista de tabla es la
  alternativa accesible completa y sustituye al lienzo por debajo de 720 px.

`tests/ContextIndex.IntegrationTests/Performance/GraphExplorerPerformanceTests.cs` comprueba cada vista con un proyecto sintético de
4000 archivos (4000 clases, 20 000 métodos, 40 000 llamadas).

## El entorno de ejecución del chat {#the-chat-runtime}

El chat de IA opcional (desactivado de forma predeterminada) se encuentra en `ContextIndex.Modules.Chat`. El comportamiento de cara al usuario se describe en
[Chat de IA](../user-guide/ai-chat.mdx) y [Modelos de IA locales](../user-guide/local-ai-models).

```mermaid
flowchart LR
    Q[Question] --> Scope[Scope and model<br/>permissions re-checked]
    Scope --> Ev[EvidenceRetriever<br/>hybrid search, P1 ...]
    Scope --> Tools[Project tools<br/>D1, D2 ...]
    Scope --> Web[Web search<br/>W1 ..., optional]
    Ev --> Prompt[PromptBuilder]
    Tools --> Prompt
    Web --> Prompt
    Prompt --> Rt[ChatModelRuntime<br/>slots, queues, residency]
    Rt --> L[LlamaCppChatBackend]
    Rt --> O[Ollama and OpenAI-compatible<br/>endpoint backends]
    Rt --> Att[AnswerAttribution<br/>citations validated]
```

- **Flujo RAG** (`Rag/`): `QuestionAnalyzer` (idioma, consulta de recuperación, identificadores), `EvidenceRetriever` (búsqueda híbrida en las
  bases de datos propias de los proyectos con una expansión acotada de las relaciones, como máximo dos pasajes por documento, repartidos de forma equilibrada entre los proyectos),
  `SecretRedactor`, `MemoryNotes`, `ReplyLanguage`, `PromptBuilder` (las fuentes son datos no confiables: cada una se encapsula en un elemento `<source …>`
  cuya etiqueta de cierre incluye un nonce aleatorio por solicitud) y `AnswerAttribution` (cada marcador de cita se valida frente a
  las fuentes proporcionadas al modelo; los identificadores desconocidos se marcan como no verificados).
- **Herramientas de proyecto** (`Tools/`): herramientas de solo lectura que el modelo puede invocar, autorizadas por proyecto e invocación; la estructura del proyecto y las
  notas de la versión también son herramientas. El modelo no puede ejecutar código, comandos ni consultas, abrir enlaces ni modificar archivos.
- **`ChatModelRuntime`** (`Runtime/`) es el único entorno de ejecución compartido del proceso. Mantiene el estado de cada modelo: generaciones paralelas por modelo
  y un límite para todo el servidor, una cola por modelo, varios modelos residentes dentro de un presupuesto de memoria, carga automática, descarga de la memoria del modelo
  inactivo utilizado menos recientemente cuando se permite, ahorro de energía, progreso de carga y registro de eventos del modelo. Antes de cada carga se
  determina la ubicación de ejecución (`ModelPlacementResolver`): la GPU fijada o la CPU; en caso contrario, la elección automática; un plugin `model-placement` puede planificar un
  reparto de capas o varias réplicas.
- **Backends** que implementan `IChatBackend`: `LlamaCppChatBackend` (`ContextIndex.Infrastructure.LlamaCpp`, archivos GGUF dentro del proceso, CPU o
  backend Vulkan de llama.cpp, una autoprueba de GPU por dispositivo) y los backends de endpoint `OllamaChatBackend` y
  `OpenAiCompatibleChatBackend` (`ContextIndex.Infrastructure/Chat`). El ensamblado LLamaSharp y la biblioteca nativa se cargan en la
  primera generación de un chat habilitado, nunca al iniciar.
- **Respuestas en segundo plano** (`Background/ChatAnswerManager`): las respuestas siguen generándose cuando se abandona la página y se recuperan tras un
  reinicio (`ChatAnswerRecovery`). La transmisión llega a la página a través de SignalR y a la API como eventos enviados por el servidor.

Solo las sesiones del navegador con sesión iniciada y, mediante la API HTTP, las claves de API con el ámbito `write` o `admin` pueden usar el chat (las claves de solo lectura y los tokens OAuth no), las conversaciones son privadas para su propietario y cada
pregunta vuelve a comprobar los permisos de los proyectos.

## MCP {#mcp}

`ContextIndex.Mcp` contiene las herramientas (`KnowledgeTools`, todas de solo lectura), las instrucciones del servidor y la telemetría
(`McpTelemetry`). Ambos transportes utilizan la misma clase de herramientas:

| Transporte | Host | Acceso |
|---|---|---|
| stdio | `contextindex mcp` (`AddContextIndexMcpStdio`) | El lector local: el índice de este equipo, de solo lectura, nunca modifica el esquema. |
| Streamable HTTP | `/mcp` en el host web | Claves de API o tokens de acceso OAuth; se aplican los permisos de los proyectos de quien realiza la llamada. |

Las herramientas, sus parámetros y resultados: [Referencia de herramientas](../mcp/tools.md); conexión de clientes: [Conectar un agente de programación](../mcp/connect-a-client.md).

## La API HTTP {#the-http-api}

`ContextIndex.Api` asigna las rutas de la API versionada bajo `/api/v1` como API mínimas (`ApiEndpoints.cs` y un archivo por área), valida
los parámetros, responde a los errores con detalles del problema (`ApiProblems.cs`) y se describe mediante un documento OpenAPI (`/openapi/v1.json`, con la
referencia localizada en `/api/docs`). El host web se encarga de la autenticación (cookie de sesión, clave de API, token bearer OAuth) y de la regla CSRF
(`src/ContextIndex.Web/Security`). Consulte [API HTTP](../http-api/index.md).

## El host de plugins {#the-plugin-host}

Los plugins están desactivados de forma predeterminada. La parte del host se encuentra en `ContextIndex.Infrastructure/Plugins`:

| Tipo | Rol |
|---|---|
| `PluginPackageScanner` | Detecta paquetes y lee sus metadatos; no se ejecuta código de ningún plugin. |
| `PluginApproval`, `PluginApprovalBootstrap`, `PluginTrustStore` | Aprobación mediante el SHA-256 del paquete completo (configuración o *Administración → Plugins*), claves de editores de confianza y firmas. |
| `PluginLoader` | Carga un plugin aprobado a partir de bytes verificados en su propio contexto de carga (no liberable: una versión reemplazada permanece en memoria hasta un reinicio). |
| `PluginRuntime` | Gestiona los plugins cargados. Las aportaciones de analizadores (analizadores de contenido, corpus y fragmentos, analizadores sintácticos de diagramas) se publican en `AnalyzerRegistry` como instantáneas inmutables y pueden activarse y desactivarse durante la ejecución; los conectores de origen y los proveedores de embeddings se convierten en servicios de inyección de dependencias al iniciar, por lo que los plugins que los aportan surten efecto tras un reinicio. |
| `PluginPackageInstaller`, `PluginLicenseService`, `PluginAdministrationService` | Instalación, actualización y eliminación de paquetes, licencias de plugins sujetos a licencia, API de administración. |
| `PluginPlacementStrategySource` | Estrategias de ubicación de modelos de los plugins activos para el entorno de ejecución del chat. |

ContextIndex solo acepta complementos firmados por ContextIndex. Un administrador revisa los permisos solicitados y aprueba la instalación o la actualización antes de que se ejecute el complemento.

## Notificaciones para desarrolladores {#notifications-for-developers}

Emita un evento a través de `INotificationPublisher` (`ContextIndex.Core.Notifications`). Los nuevos tipos de evento se añaden a
`NotificationEventTypes`, `NotificationCatalog` y los recursos `NtfType_` / `NtfTitle_` / `NtfBody_` en los nueve idiomas
([Localización](./localization.md)). La publicación nunca lanza excepciones.

El entorno de ejecución de modelos de IA utiliza `IAiModelNotifications` (registrado en todos los hosts; no realiza ninguna operación fuera del host web):

| Método | Tipo de evento |
|---|---|
| `ModelLoadedAsync(model, device)` | `ai.model.loaded` |
| `ModelUnloadedAsync(model, reason?)` | `ai.model.unloaded` |
| `ModelLoadFailedAsync(model, reason)` | `ai.model.load_failed` |
| `OutOfMemoryAsync(model, device, requiredBytes?, availableBytes?)` | `ai.model.out_of_memory` |
| `EnergySaveUnloadAsync(model, idle)` | `ai.model.energy_save_unload` |
| `DownloadFinishedAsync(model, bytes, userId?)` | `ai.model.download_finished` |
| `DownloadFailedAsync(model, reason, userId?)` | `ai.model.download_failed` |
| `InstanceLoadedAsync`, `InstanceUnloadedAsync`, `InstanceLoadFailedAsync`, `InstanceEnergySaveUnloadAsync` | los mismos tipos, por instancia del modelo |

- Los métodos que tienen en cuenta las instancias introducen el identificador de instancia del modelo en `NotificationEvent.Data` (`model`, `instance`). El núcleo tiene una instancia por
  modelo (`0`); las réplicas de un plugin de ubicación añaden «(instancia N)» al texto y se deduplican por instancia.
- Pase identificadores de modelo o nombres para mostrar, nombres de dispositivo y motivos breves sin rutas de archivo, prompts ni secretos; los textos se recortan a una línea de
  120 caracteres. La clave de deduplicación es tipo + modelo, por lo que un modelo que falla repetidamente se notifica una vez por intervalo.
- El entorno de ejecución envía sus notificaciones en segundo plano: una notificación lenta o que falla nunca retrasa ni hace fallar una carga, una descarga de memoria o una
  respuesta. Los modelos de endpoint (Ollama, compatibles con OpenAI) no ocupan memoria en el servidor y no generan notificaciones.

Los canales, los permisos y la configuración de entrega son temas de administración: [Notificaciones](../administration/notifications.mdx).

## Páginas relacionadas {#related-pages}

- [Analizadores y lenguajes](./analyzers.md)
- [Migraciones de bases de datos](./database-migrations.md)
- [Pruebas](./testing.md)
- [Ejecutar desde Visual Studio](./visual-studio)
- [Referencia de herramientas MCP](../mcp/tools.md) y [API HTTP](../http-api/index.md)

---
title: MCP
description: Cómo ContextIndex proporciona a los agentes de programación conocimiento sobre los proyectos mediante el Model Context Protocol, en local a través de stdio o en remoto a través de Streamable HTTP, con herramientas integradas de solo lectura.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

ContextIndex es un **servidor MCP**. Un agente de programación (Claude Code, Codex CLI, GitHub Copilot en VS Code, Cursor y cualquier otro
cliente MCP) se conecta a él y llama a sus herramientas en lugar de leer miles de archivos: búsqueda híbrida con citas de líneas,
documentos completos, tablas de bases de datos, relaciones entre entidades, rastreos de dependencias, análisis de impacto, arquitectura y estructura del proyecto.

Las mismas herramientas integradas (enumeradas en la [referencia de herramientas](./tools.md)) se ofrecen a través de dos transportes. Son de **solo lectura**: ninguna
herramienta integrada puede modificar un archivo de origen, la documentación, el historial de Git, el índice ni la configuración de ContextIndex. Las herramientas de plugins
que cambian datos solo son posibles en `/mcp`, después de que un administrador las haya habilitado y con el ámbito `mcp:write`; consulta
[Herramientas de plugins](./tools.md#plugin-tools).

## Local o remoto {#local-or-remote}

| | Local (stdio) | Remoto (Streamable HTTP) |
|---|---|---|
| Cómo se ejecuta | El agente inicia `contextindex mcp`, un comando de la [CLI](../cli/mcp.md), como proceso secundario y se comunica con él a través de stdin y stdout | El agente se conecta a `http(s)://<host>/mcp` de un host web de ContextIndex en ejecución |
| Dónde | En el equipo donde se ejecuta el agente, junto al índice (el directorio de datos) | En cualquier equipo que pueda acceder al servidor |
| Autenticación | Ninguna: quien pueda leer el directorio de datos puede leer todos los proyectos que contiene | Una [clave de API](./remote-mcp.md#api-keys) o un [token de acceso OAuth](./remote-mcp.md#oauth) de un usuario |
| Qué puede ver | Todos los proyectos habilitados del índice local | Los proyectos habilitados que el usuario tenga permiso para leer (una clave de API puede limitarse aún más a determinados proyectos) |
| Base de datos | Abre el índice en modo de solo lectura; nunca crea, actualiza ni modifica una base de datos | La conexión del propio host web |
| Límite de solicitudes | Ninguno | Cubeta de tokens por clave de API, usuario o dirección (`RemoteMcp:RequestsPerMinute`, valor predeterminado 240) |
| Análisis | Las llamadas a herramientas se registran con el transporte `stdio` y el autor de la llamada `local` | Las llamadas a herramientas se registran con el transporte `http` y el usuario, el id de clave de API o el id de cliente OAuth |
| Uso habitual | El equipo de un desarrollador con ContextIndex instalado localmente | Un servidor de equipo (modo central) o un contenedor |

Ambos transportes ofrecen las mismas herramientas con los mismos argumentos y resultados; la [referencia de herramientas](./tools.md) se aplica a ambos. Se pueden
utilizar al mismo tiempo: varios agentes pueden ejecutar su propio servidor stdio mientras el host web atiende las solicitudes a `/mcp`.

:::tip[¿Cuál debería utilizar?]

Si ContextIndex se ejecuta en tu propio equipo, utiliza **local (stdio)**: sin clave, sin red y sin nada que configurar salvo el comando. Si
ContextIndex se ejecuta en un servidor, en Docker o para un equipo, utiliza **remoto (HTTP)** con una clave de API, u OAuth si tu cliente lo admite.
[Conectar un agente de programación](./connect-a-client.md) contiene la configuración lista para usar de cada cliente.

:::

## Qué comunica el servidor al agente {#what-the-server-tells-the-agent}

Cuando un cliente se conecta (`initialize`), ContextIndex comunica:

| Campo | Valor |
|---|---|
| `serverInfo.name` | `contextindex` |
| `serverInfo.version` | La versión del producto, la misma que muestran `contextindex --version` y la interfaz web (por ejemplo, `0.9.0-beta.1`) |
| `capabilities` | `tools`, `prompts`, `resources` y `logging`: el prompt `cite_sources` y la plantilla de recurso de los pasajes citados; consulta [Prompt y recursos](./tools.md#prompt-and-resources). |
| `instructions` | Las instrucciones del servidor que figuran a continuación. La mayoría de los agentes las añaden a su prompt del sistema. |

Las instrucciones del servidor, palabra por palabra:

> ContextIndex provides read-only, source-backed knowledge about indexed software projects (documentation, source code, database
> schemas and their relationships). For questions about ContextIndex itself (its dashboard, settings and features)
> call search_documentation first and do not guess a feature it does not describe. For the indexed projects
> start with search_knowledge; open full text with get_document; use get_table_details,
> get_entity_relationships, trace_dependencies and analyze_impact for structural questions. For sub-projects, solutions, workspaces,
> modules, layers and how a project is organized call get_project_structure (get_project_information lists source folders, not
> sub-projects). For one value of a large JSON file call get_json_value with its JSON Pointer (e.g. /cases/12/result) instead of
> reading the whole document. Cite numbered sources in evidence order. Use the supplied clickable file:line Markdown links, preferring
> the local file when available, then the indexed dashboard. Relationship certainty: verified (proven by a parser/compiler),
> documented (stated in documentation), inferred (potential; only when includeInferred=true).

Todas las herramientas integradas incluyen las anotaciones MCP `readOnlyHint: true`, `destructiveHint: false`, `idempotentHint: true` y
`openWorldHint: false`. Por tanto, los clientes que piden confirmación antes de utilizar herramientas de «escritura» pueden permitir su ejecución sin solicitarla.

### Versiones del protocolo y detalles del transporte {#protocol-versions}

Los clientes que utilizan `initialize` pueden abrir una sesión HTTP para las carpetas de trabajo. A partir de la versión 2026-07-28 del protocolo, HTTP funciona sin estado. [Fuentes con enlaces en asistentes de programación](./clickable-citations.md)

- la solicitud debe aceptar tanto `application/json` como `text/event-stream`; de lo contrario, la respuesta es `406 Not Acceptable`;
- las respuestas incluyen `Cache-Control: no-store` (el flujo: `no-cache,no-store`).

## Qué no hace nunca {#what-it-never-does}

- **Ninguna escritura por parte de las herramientas integradas.** Ninguna herramienta integrada modifica archivos de origen, documentación, el historial de Git, el índice, la configuración,
  los usuarios ni las claves; solo las [herramientas de plugins](./tools.md#plugin-tools) habilitadas con el ámbito `mcp:write` pueden cambiar datos. La indexación, la
  configuración de proyectos y la administración solo están disponibles en la interfaz web, la API HTTP (con una sesión de navegador) y la CLI.
- **Nada fuera del índice.** Las herramientas devuelven lo que se ha indexado. No abren archivos arbitrarios, ejecutan comandos ni acceden a la red.
- **Sin chat ni modelos.** MCP no expone ni el chat de IA ni la administración de modelos.
- **Ningún secreto.** Los resultados nunca contienen claves de API, tokens ni cadenas de conexión. Las rutas de las carpetas de origen en el servidor solo se muestran a
  quienes tengan permiso para gestionar el proyecto; las claves de API, los tokens OAuth y el servidor stdio local nunca las ven.
- **Ninguna información sobre otros proyectos.** Los resultados se limitan a los proyectos que el autor de la llamada tenga permiso para leer. Un proyecto que el autor de la llamada no pueda
  leer se comunica exactamente igual que uno que no existe: <span class="ci-msg">Project '…' was not found or you do not have access to
  it.</span>
- **Ningún argumento almacenado.** Los análisis de MCP registran el nombre de la herramienta, la duración, el resultado de la ejecución y los tamaños, nunca los argumentos ni los resultados devueltos.
- **El servidor local nunca modifica una base de datos.** `contextindex mcp` se niega a iniciarse si la base de datos no existe o es anterior al
  programa; consulta [contextindex mcp](../cli/mcp.md).

## La certeza y el conocimiento local en pocas palabras {#certainty}

Cada entidad y relación de un resultado incluye una **certeza**:

| Certeza | Significado | Se incluye de forma predeterminada |
|---|---|---|
| `verified` | Demostrado por un analizador sintáctico o compilador a partir de un artefacto de origen (una restricción DDL, un símbolo de C# resuelto, un manifiesto de compilación) | Sí |
| `documented` | Indicado explícitamente en la documentación (tablas estructuradas, diagramas, metadatos iniciales, enlaces) | Sí |
| `inferred` | Deducido mediante heurísticas (coincidencias de nombres, menciones en el texto, convenciones de nomenclatura): solo una relación potencial | No: pasa `includeInferred=true` o `minimumCertainty=inferred` |
| `unknown` | No se ha podido determinar el destino (una referencia sin resolver o ambigua) | No: se comunica como referencia sin resolver |

La evidencia también indica de dónde procede un hecho: `scope` (una copia de trabajo `local` o un origen `approved`), la rama y el commit de Git (`branch` y `commit`),
y `uncommitted` para archivos con cambios locales. Los agentes que deban basarse en conocimiento revisado pasan `approvedOnly=true` y/o
`committedOnly=true`. La [referencia de herramientas](./tools.md#common-filters) explica estos filtros.

## Casos de uso {#use-cases}

- **Antes de modificar una tabla:** «¿Qué aplicaciones, servicios, tablas y desencadenadores pueden verse afectados si modifico la tabla Orders?»
  El agente llama a `analyze_impact` y obtiene una respuesta agrupada con rutas de dependencias, certeza y citas de archivos y líneas.
- **Incorporación al proyecto:** «¿Cómo está organizado este repositorio y qué depende del módulo de facturación?» → `get_project_structure`,
  `get_architecture_map`, `trace_dependencies`.
- **Respuestas fundamentadas:** el agente busca con `search_knowledge`, abre las líneas citadas con `get_document` y las cita
  en lugar de hacer suposiciones.
- **Varios repositorios:** una instancia de ContextIndex contiene muchos proyectos, cada uno en su propia base de datos; `search_knowledge` busca en todos ellos
  a la vez e indica el proyecto de origen de cada resultado.

## Páginas relacionadas {#related-pages}

- [Conectar un agente de programación](./connect-a-client.md): configuración para cada cliente.
- [MCP remoto a través de HTTP](./remote-mcp.md): claves de API, OAuth, límites y errores.
- [Referencia de herramientas](./tools.md): todas las herramientas, argumentos y campos de los resultados.
- [contextindex mcp](../cli/mcp.md): el servidor stdio local.
- [Análisis de MCP](../user-guide/mcp-analytics.mdx): quién llama a cada herramienta, con qué frecuencia y con qué rapidez.

---
title: "contextindex mcp"
description: "El servidor MCP local de solo lectura a través de stdio: qué hace, qué necesita, cómo lo inicia un agente de programación y qué significan sus mensajes."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

`contextindex mcp` ejecuta el **servidor MCP local**: se comunica mediante Model Context Protocol por **stdin y stdout**, para que un agente de programación
(Claude Code, Codex CLI, VS Code, Cursor y otros) pueda iniciarlo como proceso secundario y hacer consultas al índice local. Ofrece el
mismo conjunto de herramientas que el endpoint remoto `/mcp` de la aplicación web, sin conexión de red, clave de API ni inicio de sesión.

```text
contextindex mcp [--data <data-directory>]
```

El comando no tiene opciones propias. Normalmente no lo ejecutará usted en un terminal: el agente lo inicia y se comunica con él.

## Qué hace {#what-it-does}

| Aspecto | Comportamiento |
|---|---|
| Transporte | stdio. **stdout solo transporta el protocolo**; todas las líneas de registro se envían a stderr. |
| Nombre del servidor | `contextindex`, con la versión del producto (la misma que muestra `contextindex --version`). |
| Herramientas | Las herramientas integradas de solo lectura de la [referencia de herramientas](../mcp/tools.md): `search_documentation`, `search_knowledge`, `get_document`, `get_json_value`, `get_document_hierarchy`, `get_table_details`, `find_entities`, `get_entity_relationships`, `trace_dependencies`, `analyze_impact`, `get_impact_diagram`, `get_project_structure`, `get_project_information`, `get_indexing_status`, `get_architecture_map`, `get_file_dependencies`, `get_cross_project_map`, `get_token_usage_summary`, `get_build_state`, `list_ui_contributions`, `list_plugin_data`, `export_plugin_data`. Cada herramienta integrada está anotada como de solo lectura, no destructiva, idempotente y de mundo cerrado. Se añaden las herramientas de solo lectura de los plugins habilitados; las herramientas de plugins que cambian datos nunca se ofrecen a través de stdio. |
| Prompt y recursos | El prompt `cite_sources` y la plantilla de recurso de los pasajes citados (`contextindex://project/{projectId}/file/{+path}`); consulte [Prompt y recursos](../mcp/tools.md#prompt-and-resources). |
| Acceso | Un **lector local**: puede leer todos los proyectos del índice. Los permisos de proyecto de las cuentas de usuario no se aplican, porque quien puede iniciar el proceso ya puede leer el directorio de datos. |
| Base de datos | Se abre en modo de **solo lectura en lo que respecta al esquema**: nunca crea, actualiza ni migra una base de datos. |
| Indexación | Ninguno. El servidor responde a partir del índice existente. Mantenga el índice actualizado con las programaciones de la aplicación web o con [`contextindex index`](./index-command.md). |
| Duración | Hasta que el cliente cierre stdin o detenga el proceso. |

El servidor también envía **instrucciones** al cliente al iniciarse, que indican al agente por dónde empezar:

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

## Requisitos {#requirements}

- Un directorio de datos **inicializado**: la aplicación web se ha ejecutado una vez con él (configuración inicial), o `contextindex migrate` ha creado la
  base de datos. Si la carpeta está vacía, el servidor se detiene (consulte [Mensajes](#messages)).
- El **mismo directorio de datos y la misma base de datos** que utiliza la instalación que realiza la indexación: se aplican las [reglas de configuración](./index.md#configuration)
  de la CLI. El entorno del agente determina qué carpeta utiliza el servidor, por lo que debe establecer `ContextIndex__DataDirectory` en la configuración
  del cliente si el índice no está en la carpeta predeterminada de ese usuario.
- La **misma versión del esquema**: el comando `mcp` de una versión más reciente de ContextIndex rechaza una base de datos antigua hasta que la aplicación web o `contextindex migrate`
  la haya actualizado, y todas las versiones rechazan las bases de datos de versiones más recientes.
- Para la búsqueda semántica e híbrida, el modelo de embeddings de los proyectos debe estar instalado en el directorio de datos; de lo contrario, la búsqueda
  recurre a palabras clave y lo indica en sus advertencias.

## Configuración del cliente {#client-configuration}

La estructura habitual, con `command` y `args`:

```json
{
  "mcpServers": {
    "contextindex": {
      "command": "contextindex",
      "args": ["mcp"],
      "env": { "ContextIndex__DataDirectory": "/path/to/data" }
    }
  }
}
```

- Con un archivo de versión, utilice la ruta completa de `cli/contextindex` (en Windows: `cli\\contextindex.exe` en JSON), salvo que la carpeta esté en
  el `PATH`. Omita `env` si el directorio de datos predeterminado es el correcto.
- Desde una copia del código fuente: `"command": "dotnet"`, `"args": ["run", "--project", "<repo>/src/ContextIndex.Cli", "--", "mcp"]`. El primer
  inicio compila el proyecto, lo que puede superar el tiempo de espera del cliente; compílelo una vez de antemano o publique la CLI.
- Con la [herramienta de .NET](./index.md#net-tool), `contextindex` está en el `PATH` después de ejecutar `dotnet tool install -g`; manténgala en la misma
  versión que la aplicación web (una herramienta de una versión anterior o posterior rechaza una base de datos con otra versión del esquema).
- Claude Code: `claude mcp add contextindex -- contextindex mcp`.
- Codex CLI: `codex mcp add contextindex --env ContextIndex__DataDirectory=<data directory> -- contextindex mcp`, o la
  tabla `[mcp_servers.contextindex]` en `~/.codex/config.toml`; Codex espera 10 segundos a que se inicie el servidor
  (`startup_timeout_sec` aumenta ese tiempo).

Los fragmentos exactos para cada cliente (Claude Code, Codex CLI, VS Code y GitHub Copilot, Cursor y otros), tanto para stdio como para HTTP,
se encuentran en [Conectar un agente de programación](../mcp/connect-a-client.md).

## Prueba manual {#trying-it-by-hand}

El servidor espera mensajes JSON-RPC en stdin. Para comprobar que se inicia, ejecútelo en un terminal: no escribe nada en stdout hasta que un
cliente envía `initialize`, y finaliza cuando usted cierra stdin (Ctrl+Z y después Intro en Windows, Ctrl+D en Linux y macOS) o pulsa Ctrl+C.
Para realizar pruebas reales, utilice un cliente MCP o MCP Inspector con el comando `contextindex` y el argumento `mcp`.

## Mensajes {#messages}

| Mensaje (stderr) | Causa | Solución |
|---|---|---|
| <span class="ci-msg">error: ContextIndex is not initialized in this data directory/database. Start the web host once or run 'contextindex migrate'; the stdio MCP server never creates or changes a database.</span> | El directorio de datos (o la base de datos configurada) está vacío. A menudo, el cliente inicia el servidor con un usuario o un directorio de datos distinto del que utiliza la aplicación web. | Compruebe la carpeta con `contextindex info` en el mismo entorno; establezca `ContextIndex__DataDirectory` en la configuración del cliente. En una instalación nueva, ejecute la aplicación web una vez o ejecute `contextindex migrate`. |
| <span class="ci-msg">error: The database schema is older than this ContextIndex version (&lt;version&gt;; pending migrations: &lt;list&gt;). The stdio MCP server never upgrades databases: start the web host or run 'contextindex migrate'.</span> | La CLI se actualizó antes que la base de datos. | Inicie la nueva aplicación web o ejecute [`contextindex migrate`](./migrate.md). |
| <span class="ci-msg">error: The management database was upgraded by a newer ContextIndex version: …</span> | La CLI es anterior a la base de datos. | Utilice la CLI de la versión instalada (actualice la ruta en la configuración del cliente). |

Los tres finalizan el proceso con el código de salida `2`; el cliente suele informar de que el servidor se ha cerrado o no se ha podido iniciar y muestra las
líneas de stderr en su registro de MCP.

:::tip[El agente no ve ningún proyecto]

El servidor solo lee los proyectos de **su** directorio de datos y base de datos. Si `get_project_information` no devuelve ninguno, el servidor
se está ejecutando con un directorio de datos distinto del de la aplicación web: compare los valores de `dataDirectory` y `database` de `contextindex info`, ejecutado en el mismo
entorno que el cliente, con los de *Administración → Base de datos* de la aplicación web.

:::

## Páginas relacionadas {#related-pages}

- [MCP](../mcp/index.md): MCP local frente a remoto.
- [Conectar un agente de programación](../mcp/connect-a-client.md) y [Referencia de herramientas](../mcp/tools.md).
- [MCP remoto a través de HTTP](../mcp/remote-mcp.md): el endpoint `/mcp` de la aplicación web.
- [Referencia de la CLI](./index.md): configuración, directorio de datos, códigos de salida.

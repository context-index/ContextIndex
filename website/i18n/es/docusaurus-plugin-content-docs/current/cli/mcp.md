---
title: "contextindex mcp"
description: "El servidor MCP local de solo lectura a través de stdio: qué hace, qué necesita, cómo lo inicia un agente de programación y qué significan sus mensajes."
---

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
| Herramientas | Las 15 herramientas de solo lectura de la [referencia de herramientas](../mcp/tools.md): `search_knowledge`, `get_document`, `get_document_hierarchy`, `get_table_details`, `find_entities`, `get_entity_relationships`, `trace_dependencies`, `analyze_impact`, `get_impact_diagram`, `get_project_structure`, `get_project_information`, `get_indexing_status`, `get_architecture_map`, `get_file_dependencies`, `get_cross_project_map`. Cada herramienta está anotada como de solo lectura, no destructiva, idempotente y de mundo cerrado. |
| Acceso | Un **lector local**: puede leer todos los proyectos del índice. Los permisos de proyecto de las cuentas de usuario no se aplican, porque quien puede iniciar el proceso ya puede leer el directorio de datos. |
| Base de datos | Se abre en modo de **solo lectura en lo que respecta al esquema**: nunca crea, actualiza ni migra una base de datos. |
| Indexación | Ninguno. El servidor responde a partir del índice existente. Mantenga el índice actualizado con las programaciones de la aplicación web o con [`contextindex index`](./index-command.md). |
| Duración | Hasta que el cliente cierre stdin o detenga el proceso. |

El servidor también envía **instrucciones** al cliente al iniciarse, que indican al agente por dónde empezar:

> ContextIndex proporciona conocimiento de solo lectura, respaldado por las fuentes, sobre proyectos de software indexados (documentación, código fuente, esquemas
> de bases de datos y sus relaciones). Empiece con search_knowledge; abra el texto completo con get_document; utilice get_table_details,
> get_entity_relationships, trace_dependencies y analyze_impact para consultas estructurales. Para consultar subproyectos, soluciones, espacios de trabajo,
> módulos, capas y la organización de un proyecto, llame a get_project_structure (get_project_information enumera carpetas de origen, no
> subproyectos). Los resultados citan el proyecto, la ruta y los números de línea. Certeza de la relación: verificado (demostrado por un analizador sintáctico o compilador),
> documentado (indicado en la documentación), inferido (potencial; solo cuando includeInferred=true).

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
| <span class="ci-msg">error: ContextIndex no está inicializado en este directorio de datos o base de datos. Inicie el host web una vez o ejecute «contextindex migrate»; el servidor MCP por stdio nunca crea ni modifica una base de datos.</span> | El directorio de datos (o la base de datos configurada) está vacío. A menudo, el cliente inicia el servidor con un usuario o un directorio de datos distinto del que utiliza la aplicación web. | Compruebe la carpeta con `contextindex info` en el mismo entorno; establezca `ContextIndex__DataDirectory` en la configuración del cliente. En una instalación nueva, ejecute la aplicación web una vez o ejecute `contextindex migrate`. |
| <span class="ci-msg">error: El esquema de la base de datos es anterior al de esta versión de ContextIndex (&lt;version&gt;; migraciones pendientes: &lt;list&gt;). El servidor MCP por stdio nunca actualiza bases de datos: inicie el host web o ejecute «contextindex migrate».</span> | La CLI se actualizó antes que la base de datos. | Inicie la nueva aplicación web o ejecute [`contextindex migrate`](./migrate.md). |
| <span class="ci-msg">error: La base de datos de gestión se actualizó con una versión más reciente de ContextIndex: …</span> | La CLI es anterior a la base de datos. | Utilice la CLI de la versión instalada (actualice la ruta en la configuración del cliente). |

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

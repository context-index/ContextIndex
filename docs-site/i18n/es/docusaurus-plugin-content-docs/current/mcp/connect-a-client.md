---
title: Conectar un agente de programación
description: La página Integraciones y MCP y las configuraciones de MCP listas para copiar para Claude Code, Claude Desktop, Codex CLI, VS Code con GitHub Copilot, Cursor y otros clientes, tanto locales (stdio) como remotos (HTTP), y cómo probar la conexión.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Esta página muestra cómo conectar un cliente MCP a ContextIndex. La interfaz web genera la configuración por usted en la
página **Integraciones y MCP**, con la dirección y el directorio de datos de su instalación ya incluidos; esta página explica esa página
y ofrece los mismos fragmentos para cada cliente, además de otros clientes que no aparecen en ella.

Antes de empezar, elija entre **local (stdio)** y **remoto (HTTP)**; [MCP](./index.md#local-or-remote) compara ambas opciones.

## La página Integraciones y MCP {#the-integrations-mcp-page}

Ábrala desde la navegación lateral, en <span class="ci-ui" data-key="NavDevelopers">Desarrolladores</span> → <span class="ci-ui" data-key="NavIntegrations">Integraciones y MCP</span>
(dirección `/developers`). Cualquier usuario que haya iniciado sesión puede abrirla. Su encabezado es <span class="ci-ui" data-key="ConnectAgentsTitle">Conecte sus agentes de programación</span>.

| Parte | Qué muestra |
|---|---|
| Insignia <span class="ci-ui" data-key="AllToolsReadOnly">Todas las herramientas son de solo lectura para sus repositorios</span> | Se muestra cuando todas las herramientas enumeradas llevan la anotación de solo lectura: siempre en el caso de las herramientas integradas; se oculta mientras un plugin habilitado ofrece una herramienta que cambia datos. |
| Pestañas <span class="ci-ui" data-key="LocalStdioTab">Local · stdio</span> y <span class="ci-ui" data-key="RemoteHttpTab">Remoto · HTTP</span> | Los dos transportes, cada uno con tres pasos numerados. |
| <span class="ci-ui" data-key="Client">Cliente</span> | Selecciona el cliente cuya configuración muestran los pasos. Local: <span class="ci-ui">Claude Code</span>, <span class="ci-ui">Codex CLI</span>, <span class="ci-ui" data-key="AnyMcpClientJson">Cualquier cliente MCP (JSON)</span>, <span class="ci-ui" data-key="FromSource">Desde el código fuente (dotnet run)</span>. Remoto: <span class="ci-ui">Claude Code</span>, <span class="ci-ui">Codex CLI</span>, <span class="ci-ui">VS Code</span>, <span class="ci-ui">Cursor</span>. |
| <span class="ci-ui" data-key="YourCredentials">Sus credenciales</span> | Sus claves de API activas (hasta cinco, con las utilizadas más recientemente primero), con nombre, prefijo público, ámbito de proyectos y último uso; enlaces a <span class="ci-ui" data-key="ManageApiKeys">Administrar claves de API</span> y, para los administradores, a <span class="ci-ui" data-key="OAuthClients">Clientes OAuth</span>. Aquí nunca se muestran los secretos. |
| <span class="ci-ui" data-key="AuditChannelApi">API HTTP</span> | La <span class="ci-ui" data-key="DevApiBaseUrl">URL base</span> de la API REST (`…/api/v1`), la <span class="ci-ui" data-key="DevApiDocsUrl">Documentación interactiva</span> (`…/api/docs`) y los botones <span class="ci-ui" data-key="NavApiDocs">Documentación de la API</span> y <span class="ci-ui">OpenAPI (JSON)</span>. |
| <span class="ci-ui" data-key="McpTools">Herramientas MCP</span> | Todas las herramientas que registra el servidor, con una breve descripción y la insignia <span class="ci-ui" data-key="ReadOnly">solo lectura</span>, seguidas de las instrucciones del servidor. La lista se obtiene del propio servidor, por lo que siempre coincide con lo que ven los agentes. |
| <span class="ci-ui" data-key="HttpApiExamples">Ejemplos de la API HTTP</span> | Ejemplos en `curl` y C# de búsqueda, consulta de un documento y análisis de impacto. |

Cada fragmento tiene un botón para copiar. Las direcciones utilizan `ContextIndex:PublicBaseUrl` si está establecido; de lo contrario, utilizan la dirección con la que abrió la
página: abra la página mediante la URL que utilizarán sus agentes (no mediante `localhost` en un servidor).

### Local · stdio {#local-stdio-tab}

<span class="ci-ui" data-key="LocalMcpHint">Ejecuta ContextIndex como servidor MCP stdio en este equipo. No requiere acceso a la red ni clave de API.</span>

1. **<span class="ci-ui" data-key="StepUseCli">Usar la CLI de ContextIndex</span>**: <span class="ci-ui" data-key="StepUseCliHint">El servidor MCP se ejecuta como el comando «mcp» de la CLI, en
   el equipo donde se ejecuta su agente.</span> El bloque de código <span class="ci-ui" data-key="CliLocation">CLI de ContextIndex en este servidor</span> muestra la
   ruta completa de `contextindex(.exe)` cuando la CLI está instalada junto con el host web (a su lado, en su subcarpeta `cli/` o en la carpeta `cli/`
   situada junto a `web/` en el archivo de versión); de lo contrario, muestra solo `contextindex` (el comando disponible en el `PATH`, tal como lo proporcionan la herramienta de .NET y la
   imagen de contenedor), con una nota que indica cómo instalar la CLI.
2. **<span class="ci-ui" data-key="StepRegisterServer">Registrar el servidor en su cliente</span>**: la configuración del cliente seleccionado (más abajo).
3. **<span class="ci-ui" data-key="AiVerify">Verificar</span>**: <span class="ci-ui" data-key="StepVerifyHint">Pida a su agente que enumere los proyectos de ContextIndex
   (get_project_information). La llamada aparece en las estadísticas de solicitudes MCP.</span>

Debajo de los pasos: <span class="ci-ui">El servidor local lee el índice en &lt;directorio de datos&gt; (solo lectura, todos los proyectos).</span> Los
fragmentos pasan este directorio de datos al servidor como `ContextIndex__DataDirectory`, de modo que el agente lee el mismo índice que la interfaz
web.

### Remoto · HTTP {#remote-http-tab}

<span class="ci-ui" data-key="RemoteMcpHint">Endpoint Streamable HTTP para asistentes de IA en otros equipos. Autentíquese con una clave de API personal.</span>

- <span class="ci-ui" data-key="Endpoint">Endpoint</span>: la dirección MCP, `<base URL>/mcp`, con <span class="ci-ui" data-key="CopyUrl">Copiar URL</span>.
- Cuando el endpoint está desactivado, aparece la advertencia <span class="ci-msg" data-key="RemoteMcpDisabled">El endpoint MCP remoto está deshabilitado (ContextIndex:RemoteMcp:Enabled = false).</span>

1. **<span class="ci-ui" data-key="GsActionCreateApiKey">Crear una clave de API</span>**: <span class="ci-ui" data-key="RemoteMcpKeyHint">Sustituya cix_YOUR_API_KEY por una clave de la página Claves de API,
   o guárdela en una variable de entorno.</span> El botón <span class="ci-ui" data-key="CreateApiKey">Crear clave de API</span> abre
   [Acceso a la API](../user-guide/api-access.mdx). Cuando el servidor OAuth está activado (opción predeterminada), a continuación aparece la indicación
   <span class="ci-ui" data-key="OAuthAlternative">Los clientes compatibles con OAuth pueden iniciar sesión en lugar de usar una clave.</span> Basta una clave con acceso <span class="ci-ui" data-key="ApiKeyAccessRead">Solo lectura</span>: el acceso de escritura y de administración no tiene efecto por MCP.
2. **<span class="ci-ui" data-key="StepRegisterServer">Registrar el servidor en su cliente</span>**: la configuración del cliente seleccionado (más abajo).
3. **<span class="ci-ui" data-key="AiVerify">Verificar</span>**: igual que antes.

## Claude Code {#claude-code}

**Local.** La página genera este comando (`<data directory>` es su directorio de datos; las rutas con espacios se entrecomillan):

```bash
claude mcp add --transport stdio contextindex --env ContextIndex__DataDirectory=<data directory> -- contextindex mcp
```

Si `contextindex` no está en el `PATH`, utilice la ruta completa de la CLI (en los archivos de versión:
`<install folder>/cli/contextindex`; en Windows, `cli\contextindex.exe`).

**Remoto con una clave de API.** La página genera un comando y el archivo de proyecto equivalente:

```bash
claude mcp add --transport http contextindex https://contextindex.example.org/mcp --header "Authorization: Bearer cix_YOUR_API_KEY"
```

```json title=".mcp.json"
{
  "mcpServers": {
    "contextindex": {
      "type": "http",
      "url": "https://contextindex.example.org/mcp",
      "headers": {
        "Authorization": "Bearer ${CONTEXTINDEX_API_KEY}"
      }
    }
  }
}
```

La variante `.mcp.json` lee la clave de la variable de entorno `CONTEXTINDEX_API_KEY`, por lo que el archivo puede incluirse en un commit del
repositorio sin el secreto.

**Remoto con OAuth.** Omita el encabezado:

```bash
claude mcp add --transport http contextindex https://contextindex.example.org/mcp
```

A continuación, ejecute `/mcp` en Claude Code y elija autenticarse: el navegador abre el inicio de sesión de ContextIndex y la
[página de consentimiento](./remote-mcp.md#consent). Esto requiere un cliente OAuth registrado o el registro dinámico de clientes; consulte
[MCP remoto a través de HTTP](./remote-mcp.md#oauth).

## Claude Desktop y otros clientes JSON {#json-clients}

El cliente local <span class="ci-ui" data-key="AnyMcpClientJson">Cualquier cliente MCP (JSON)</span> genera el formato `mcpServers` que leen Claude Desktop
(`claude_desktop_config.json`), Claude Code (`.mcp.json`), Cursor (`.cursor/mcp.json`), Windsurf y la mayoría de los demás clientes:

```json title=".mcp.json · claude_desktop_config.json"
{
  "mcpServers": {
    "contextindex": {
      "command": "contextindex",
      "args": [
        "mcp"
      ],
      "env": {
        "ContextIndex__DataDirectory": "<data directory>"
      }
    }
  }
}
```

En JSON, las barras inversas de las rutas de Windows se duplican: `"C:\\Users\\<you>\\AppData\\Local\\ContextIndex"`.

## Codex CLI {#codex-cli}

Codex CLI guarda sus servidores MCP en `~/.codex/config.toml` (en un proyecto de confianza, también en `.codex/config.toml`; la extensión de Codex para el IDE
lee el mismo archivo). La página Integraciones y MCP tiene una opción predefinida **Codex CLI** en ambas pestañas: un bloque <span class="ci-ui" data-key="CodexCommand">Codex CLI (línea
de comandos)</span> con el comando `codex mcp add`, que escribe la entrada por usted, y la misma entrada como tabla de `~/.codex/config.toml`
para pegar. <span class="ci-ui" data-key="CodexConfigHint">Codex lee ~/.codex/config.toml y, en un proyecto de confianza, también .codex/config.toml; la extensión de Codex para IDE usa
el mismo archivo. Añada allí la tabla o ejecute el comando de arriba, que la escribe por usted.</span>

**Local (stdio).** El comando corresponde a la CLI instalada junto con el host web (también en `cli/`, junto a `web/`, en el archivo de versión), o a `contextindex` en el `PATH` (la carpeta `cli/` del archivo o la
[herramienta de .NET](../cli/index.md#net-tool)); el directorio de datos es el de esta instalación:

```bash
codex mcp add contextindex --env ContextIndex__DataDirectory=<data directory> -- contextindex mcp
```

```toml title="~/.codex/config.toml (local)"
[mcp_servers.contextindex]
command = "contextindex"
args = ["mcp"]

[mcp_servers.contextindex.env]
ContextIndex__DataDirectory = "<data directory>"
```

Las rutas de Windows se escriben como cadenas literales de TOML entre comillas simples, tal como las escribe `codex mcp add`:
`command = 'C:\ContextIndex\cli\contextindex.exe'`. Codex espera 10 segundos a que se inicie un servidor stdio; en un equipo lento, añada
`startup_timeout_sec = 30` a la entrada (consulte [Problemas de conexión MCP](../troubleshooting/mcp-connection.md)).

**Remoto (Streamable HTTP).** Codex lee la clave de API de una variable de entorno y la envía como token bearer:

```bash
codex mcp add contextindex --url https://contextindex.example.org/mcp --bearer-token-env-var CONTEXTINDEX_API_KEY
```

```toml title="~/.codex/config.toml (remote)"
[mcp_servers.contextindex]
url = "https://contextindex.example.org/mcp"
bearer_token_env_var = "CONTEXTINDEX_API_KEY"
```

<span class="ci-ui" data-key="CodexRemoteKeyHint">Codex lee la clave de API de la variable de entorno CONTEXTINDEX_API_KEY y la envía como token bearer, de modo que la clave
nunca se guarda en config.toml. Defina la variable en el entorno que inicia Codex.</span> La variable contiene una clave `cix_…` de
[Acceso a la API](../user-guide/api-access.mdx).

Los nombres de las opciones pueden cambiar entre versiones de Codex; `codex mcp --help` enumera los de su versión.

## VS Code y GitHub Copilot {#vs-code}

El modo agente de GitHub Copilot en VS Code lee los servidores MCP de `.vscode/mcp.json` (formato `servers`, no `mcpServers`).

**Remoto.** La página genera una configuración que solicita la clave una sola vez y la guarda en el almacén de secretos de VS Code:

```json title=".vscode/mcp.json"
{
  "inputs": [
    {
      "type": "promptString",
      "id": "contextindex-api-key",
      "description": "ContextIndex API key (cix_...)",
      "password": true
    }
  ],
  "servers": {
    "contextindex": {
      "type": "http",
      "url": "https://contextindex.example.org/mcp",
      "headers": {
        "Authorization": "Bearer ${input:contextindex-api-key}"
      }
    }
  }
}
```

Para OAuth, omita `inputs` y `headers`; VS Code ofrecerá entonces la opción de iniciar sesión.

**Local** (sin opción predefinida en la página; el mismo servidor en el formato de VS Code):

```json title=".vscode/mcp.json"
{
  "servers": {
    "contextindex": {
      "type": "stdio",
      "command": "contextindex",
      "args": ["mcp"],
      "env": { "ContextIndex__DataDirectory": "<data directory>" }
    }
  }
}
```

Después de guardar, inicie el servidor desde el archivo (VS Code muestra **Iniciar** encima de la entrada) o desde la lista de herramientas del chat de Copilot.

## Cursor {#cursor}

**Remoto.** Generado por la página:

```json title=".cursor/mcp.json"
{
  "mcpServers": {
    "contextindex": {
      "url": "https://contextindex.example.org/mcp",
      "headers": {
        "Authorization": "Bearer cix_YOUR_API_KEY"
      }
    }
  }
}
```

Sustituya `cix_YOUR_API_KEY` por su clave. No incluya el archivo en un commit con una clave real; utilice el archivo global `~/.cursor/mcp.json` en lugar del
archivo del proyecto si comparte el repositorio con otras personas.

**Local:** el [formato JSON](#json-clients) anterior, en `.cursor/mcp.json`.

## Desde una copia del código fuente {#from-source}

El cliente local <span class="ci-ui" data-key="FromSource">Desde el código fuente (dotnet run)</span> ejecuta la CLI desde un clon del repositorio; la página
lo etiqueta como <span class="ci-ui" data-key="McpJsonFromSource">Desde una copia del código fuente</span>. La ruta `src/ContextIndex.Cli` es relativa: inicie el agente en la
raíz del repositorio o sustitúyala por una ruta absoluta.

```json title=".mcp.json"
{
  "mcpServers": {
    "contextindex": {
      "command": "dotnet",
      "args": [
        "run",
        "--project",
        "src/ContextIndex.Cli",
        "--",
        "mcp"
      ],
      "env": {
        "ContextIndex__DataDirectory": "<data directory>"
      }
    }
  }
}
```

`dotnet run` compila primero la CLI, lo que ralentiza el primer inicio; los agentes con un tiempo de espera de inicio corto pueden abandonar el intento. Publíquela una vez
en su lugar (`dotnet publish src/ContextIndex.Cli -c Release -o <dir>`) y utilice `<dir>/contextindex mcp`. Consulte también
[Ejecutar ContextIndex desde Visual Studio](../developer-guide/visual-studio#contextindexcli-and-the-mcp-stdio-server).

## ContextIndex en Docker {#docker}

La imagen de contenedor contiene la CLI (`contextindex` en el `PATH` dentro del contenedor). Un agente en el host de Docker tiene dos
opciones:

- **Remoto (recomendado):** conéctese a `http://<host>:<port>/mcp` con una clave de API, como se ha indicado antes.
- **Local a través del contenedor:** deje que el agente inicie el servidor stdio dentro del contenedor en ejecución. `-T` desactiva el terminal,
  que corrompería el protocolo; ejecútelo en la carpeta del archivo de Compose:

  ```json
  {
    "mcpServers": {
      "contextindex": {
        "command": "docker",
        "args": ["compose", "exec", "-T", "contextindex", "contextindex", "mcp"]
      }
    }
  }
  ```

## ¿Qué directorio de datos? {#data-directory}

El servidor local lee el índice de su directorio de datos. Sin `ContextIndex__DataDirectory`, utiliza la variable
`CONTEXTINDEX_DATA` o el valor predeterminado de la plataforma:

| Plataforma | Directorio de datos predeterminado |
|---|---|
| Windows | `%LOCALAPPDATA%\ContextIndex` |
| macOS | `~/Library/Application Support/ContextIndex` |
| Linux | `$XDG_DATA_HOME/contextindex`; en su defecto, `~/.local/share/contextindex` |

Si el host web utiliza PostgreSQL, el servidor local necesita la misma configuración de base de datos (`ContextIndex__Database__Provider` y
`ContextIndex__Database__ConnectionString`, o el archivo `database.json` del directorio de datos). Consulte
[El directorio de datos](../administration/data-directory.md).

## Probar la conexión {#test-the-connection}

1. **Pida al agente** que enumere los proyectos de ContextIndex. Llama a `get_project_information` y responde con sus proyectos. En
   Claude Code, `/mcp` muestra el servidor como conectado con sus herramientas (la [referencia de herramientas](./tools.md) las enumera); `claude mcp list` comprueba todos los servidores.
2. **Consulte las estadísticas.** La llamada aparece en <span class="ci-ui" data-key="Monitoring">Supervisión</span> → <span class="ci-ui" data-key="NavMcpAnalytics">Análisis de
   MCP</span> (administradores), con el transporte `stdio` o `http`; consulte [Análisis de MCP](../user-guide/mcp-analytics.mdx).
3. **Pruebe el servidor local manualmente.** Debe iniciarse sin errores y quedar a la espera de recibir datos:

   ```bash
   contextindex mcp
   ```

   Si se produce un error, se muestra en stderr y el comando termina (consulte [Problemas y soluciones](#problems-and-solutions)). Deténgalo con Ctrl+C.
4. **Pruebe el endpoint remoto con curl.** Una única solicitud sin el encabezado `MCP-Protocol-Version` funciona sin `initialize`. Un script que envía ese encabezado debe inicializarse primero y conservar su `Mcp-Session-Id`; vea [Clientes HTTP con script](./remote-mcp.md#scripted-clients):

   ```bash
   curl -s https://contextindex.example.org/mcp \
     -H "Authorization: Bearer cix_YOUR_API_KEY" \
     -H "Content-Type: application/json" \
     -H "Accept: application/json, text/event-stream" \
     -d '{"jsonrpc":"2.0","id":1,"method":"tools/list"}'
   ```

   La respuesta es un flujo de eventos: `event: message`, seguido de `data: {"result":{"tools":[…]}, …}`.
5. **MCP Inspector**, la herramienta de prueba del protocolo, también funciona con ambos transportes (`npx @modelcontextprotocol/inspector`): seleccione
   *Streamable HTTP* con la URL y un encabezado `Authorization`, o *STDIO* con el comando `contextindex` y el argumento `mcp`.

## Problemas y soluciones {#problems-and-solutions}

| Problema | Causa | Solución |
|---|---|---|
| El servidor local termina inmediatamente con <span class="ci-msg">ContextIndex is not initialized in this data directory/database. Start the web host once or run 'contextindex migrate'; the stdio MCP server never creates or changes a database.</span> | El directorio de datos o la base de datos están vacíos, o el servidor busca en otro directorio de datos. | Compruebe `ContextIndex__DataDirectory`. Inicie el host web una vez o ejecute `contextindex migrate`. |
| <span class="ci-msg">The database schema is older than this ContextIndex version (…; pending migrations: …). The stdio MCP server never upgrades databases: start the web host or run 'contextindex migrate'.</span> | La CLI es más reciente que la base de datos (por ejemplo, tras actualizar solo la CLI). | Inicie el nuevo host web una vez (actualiza la base de datos) o ejecute `contextindex migrate`; consulte [contextindex migrate](../cli/migrate.md). |
| El agente no enumera ningún proyecto | Los proyectos están deshabilitados, aún no se han indexado o el servidor lee otro directorio de datos (por ejemplo, el `%LOCALAPPDATA%` de otro usuario). | Compare la ruta de <span class="ci-ui">El servidor local lee el índice en …</span> con el `env` de su configuración. |
| El agente informa de que se ha agotado el tiempo de espera al iniciarse | `dotnet run` compila primero el proyecto. | Utilice una CLI publicada (consulte [Desde una copia del código fuente](#from-source)). |
| `command not found` / `'contextindex' is not recognized` | La CLI no está en el `PATH` del agente. | Utilice la ruta completa de `contextindex(.exe)`. |
| Remoto: `401 Unauthorized` | La clave de API falta, es incorrecta, ha caducado o se ha revocado, o el token OAuth ha caducado. | Cree una clave nueva; compruebe que el encabezado sea exactamente `Authorization: Bearer cix_…` o `X-Api-Key: cix_…`. Consulte [MCP remoto a través de HTTP](./remote-mcp.md#errors). |
| Remoto: `429 Too Many Requests` | Se ha alcanzado el límite de solicitudes de la clave o del usuario. | Espere el número de segundos indicado en `Retry-After`; consulte [límites de solicitudes](./remote-mcp.md#rate-limits). |
| Remoto: `404` en `/mcp` | El endpoint está desactivado (`ContextIndex:RemoteMcp:Enabled=false`) o un proxy no reenvía la ruta. | Actívelo o corrija la ruta del proxy. |
| Remoto: `406 Not Acceptable` | El cliente (o una herramienta de prueba) no acepta `text/event-stream`. | Envíe `Accept: application/json, text/event-stream`. |
| Los fragmentos contienen `http://localhost:…` en un servidor | La página se abrió mediante `localhost`. | Establezca `ContextIndex:PublicBaseUrl` o abra la página mediante la dirección pública. |

## Páginas relacionadas {#related-pages}

- [MCP](./index.md): local frente a remoto, lo que el servidor nunca hace.
- [MCP remoto a través de HTTP](./remote-mcp.md): claves de API, OAuth, límites y errores.
- [Referencia de herramientas](./tools.md).
- [Acceso a la API](../user-guide/api-access.mdx): creación y revocación de claves de API.
- [contextindex mcp](../cli/mcp.md).

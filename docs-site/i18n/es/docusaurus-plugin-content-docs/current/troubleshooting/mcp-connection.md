---
title: "El agente de programación no puede usar ContextIndex"
description: "El servidor MCP no se inicia, el agente no ve herramientas ni proyectos, ve datos antiguos o se rechaza la conexión al MCP remoto: causas y soluciones para stdio y HTTP."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Los agentes de programación acceden a ContextIndex de dos formas: inician por sí mismos el **servidor MCP local** (`contextindex mcp`, stdio), o
se conectan al **endpoint MCP remoto** de un host web en ejecución (`http(s)://<host>/mcp`). Consulte [Conectar un cliente](../mcp/connect-a-client)
para configurarlo.

## Local (stdio) {#local-stdio}

| Síntoma o mensaje | Causa | Solución |
|---|---|---|
| El agente indica que el servidor no se ha podido iniciar, *command not found* o *ENOENT* | El comando no está en el `PATH` del proceso del agente. Los archivos de versión incluyen la CLI en `cli/`, junto a `web/`; los fragmentos de **Integraciones y MCP** muestran entonces únicamente `contextindex`. | Use la **ruta absoluta** de `cli/contextindex` (`cli\contextindex.exe` en Windows) en la configuración. |
| Codex CLI: el servidor no se inicia a tiempo (se indica que se ha agotado el tiempo de espera de inicio en el registro de Codex o en la lista de `/mcp`), aunque el comando funciona al ejecutarlo manualmente | Codex espera 10 segundos a que se inicie un servidor stdio. El primer inicio de la CLI en un equipo lento, con un disco sin caché o mediante `dotnet run` desde una copia de trabajo del código fuente puede tardar más. | Añada `startup_timeout_sec = 30` a la tabla `[mcp_servers.contextindex]` de `~/.codex/config.toml`; si usa una copia de trabajo del código fuente, compile o publique la CLI una vez antes de iniciarla. |
| `contextindex` es la herramienta de .NET y rechaza la base de datos (el esquema es anterior o posterior) | La herramienta se ha actualizado o instalado con una versión distinta de la del host web. | `dotnet tool update -g ContextIndex.Cli --version <web host version> --source <folder>` ([Herramienta de .NET](../cli/index.md#net-tool)). |
| macOS: el servidor se termina al iniciarse | Atributo de cuarentena de los archivos descargados. | `xattr -dr com.apple.quarantine <folder>` ([macOS](../installation/macos#gatekeeper-and-quarantine)). |
| <span class="ci-msg">ContextIndex is not initialized in this data directory/database. Start the web host once or run 'contextindex migrate'; the stdio MCP server never creates or changes a database.</span> | El servidor MCP consulta un directorio de datos en el que nunca se ha ejecutado ContextIndex, normalmente porque el host web usa otro (otra cuenta, un servicio, `ContextIndex__DataDirectory`). | Indique el directorio de datos del host web: `--env ContextIndex__DataDirectory=<folder>` (Claude Code) o `"env": { "ContextIndex__DataDirectory": "<folder>" }`. |
| <span class="ci-msg">The database schema is older than this ContextIndex version (…). The stdio MCP server never upgrades databases: start the web host or run 'contextindex migrate'.</span> | El agente inicia una CLI más reciente que el host web que se ejecutó por última vez. | Inicie el nuevo host web una vez (actualiza la base de datos), o configure el agente para que use la CLI de la misma versión. |
| <span class="ci-msg">The management database was upgraded by a newer ContextIndex version: …</span> | El agente inicia una CLI anterior. | Configúrelo para que use la carpeta `cli` de la nueva versión. |
| Las herramientas funcionan, pero no se muestra ningún proyecto | Se usa otro directorio de datos (véase más arriba), o la base de datos solo se especifica en la configuración del host web (`appsettings.json`), que la CLI no lee. | Especifique también la base de datos mediante variables de entorno (`ContextIndex__Database__Provider`, `ContextIndex__Database__ConnectionString`) en la configuración de MCP. |
| Los resultados están desactualizados | El servidor MCP solo lee; no realiza indexaciones. | Mantenga el host web en ejecución (realiza indexaciones según su programación), o ejecute `contextindex index`. |
| La búsqueda semántica no devuelve nada, pero la búsqueda por palabras clave funciona | No hay ningún modelo de embeddings instalado, o los embeddings del proyecto están pendientes. | Descargue el modelo (IA → Modelos y embeddings) y deje que se indexe el proyecto. |

Pruebe el comando manualmente, en el mismo entorno que el agente:

```bash
/path/to/cli/contextindex info          # shows the data directory, the database and the projects
```

## Remoto (HTTP) {#remote-http}

| Respuesta | Causa | Solución |
|---|---|---|
| `401` con `WWW-Authenticate: Bearer resource_metadata="…"` | No se han proporcionado credenciales. Los clientes compatibles con OAuth inician aquí el inicio de sesión. | Envíe una clave de API (`Authorization: Bearer cix_…`), o deje que el cliente inicie sesión mediante OAuth. |
| `401` *Authentication is required: …* | La clave de API es incorrecta, ha caducado, se ha revocado o su propietario está deshabilitado. | Cree una nueva clave en **Desarrolladores → Acceso a la API**. |
| `invalid_token`: *The access token is invalid, expired or revoked.* | El token OAuth ha caducado o se ha revocado (se ha modificado la contraseña, el rol o la cuenta). | Vuelva a iniciar sesión en el cliente. |
| `400` *HTTPS is required.* | Se usa OAuth a través de HTTP sin cifrar desde otro equipo. | Use HTTPS. |
| `503` *The OAuth authorization server is unavailable: in central mode its issuer and resource must not be taken from the request's Host header. …* | Se usa el modo central sin `PublicBaseUrl` ni `AllowedHosts` explícitos. | Configure `ContextIndex:PublicBaseUrl`. |
| `/mcp` no responde como un endpoint MCP (devuelve una página o *not found*) | El MCP remoto está desactivado (`ContextIndex:RemoteMcp:Enabled=false`). | Actívelo o use el servidor local. |
| <span class="ci-msg">The tool '…' changes data: the API key or token needs the scope 'mcp:write'.</span> | Se llamó sin ese ámbito a una herramienta MCP de un plugin que cambia datos; los ámbitos `write` y `admin` no cuentan en `/mcp`. | Cree una clave de API con <span class="ci-ui" data-key="ApiKeyMcpWrite">Las herramientas MCP de los plugins pueden cambiar datos (mcp:write)</span>, o vuelva a iniciar sesión mediante OAuth y dé su consentimiento. |
| `429` *Too many requests. Wait before retrying.* | Se ha alcanzado el límite por clave (240 solicitudes por minuto de forma predeterminada). | Reduzca la frecuencia de las solicitudes o aumente `ContextIndex:RateLimiting:ApiRequestsPerMinute`. |
| La conexión falla antes de recibir una respuesta | La dirección es incorrecta, el servidor está en modo local en otro equipo o un proxy bloquea la conexión. | Compruebe la URL en un navegador: `https://<host>/health`. |

Más información sobre claves, tokens e inicio de sesión: [Problemas de inicio de sesión](./sign-in-problems#api-keys-and-mcp-clients-are-refused).

## Páginas relacionadas {#related-pages}

- [Conectar un cliente](../mcp/connect-a-client), [MCP remoto](../mcp/remote-mcp)
- [Inicio rápido → Conectar su agente de programación](../getting-started/quick-start#7-connect-your-coding-agent-mcp)

---
title: Connect a coding agent
description: The Integrations & MCP page and copy-ready MCP configurations for Claude Code, Claude Desktop, Codex CLI, VS Code with GitHub Copilot, Cursor and other clients, local (stdio) and remote (HTTP), and how to test the connection.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

This page shows how to connect an MCP client to ContextIndex. The web interface generates the configuration for you on the
**Integrations & MCP** page, filled in with the address and the data directory of your installation; this page explains that page
and gives the same snippets for every client, plus clients the page does not list.

Before you start, decide between **local (stdio)** and **remote (HTTP)**; [MCP](./index.md#local-or-remote) compares them.

## The Integrations & MCP page {#the-integrations-mcp-page}

Open it in the side navigation under <span class="ci-ui" data-key="NavDevelopers">Developers</span> → <span class="ci-ui" data-key="NavIntegrations">Integrations &amp; MCP</span>
(address `/developers`). Every signed-in user can open it. Its heading is <span class="ci-ui" data-key="ConnectAgentsTitle">Connect your coding agents</span>.

| Part | What it shows |
|---|---|
| Badge <span class="ci-ui" data-key="AllToolsReadOnly">All tools are read-only for your repositories</span> | Shown when every listed tool carries the read-only annotation: always for the built-in tools; hidden while an enabled plugin offers a tool that changes data. |
| Tabs <span class="ci-ui" data-key="LocalStdioTab">Local · stdio</span> and <span class="ci-ui" data-key="RemoteHttpTab">Remote · HTTP</span> | The two transports, each with three numbered steps. |
| <span class="ci-ui" data-key="Client">Client</span> | Selects the client whose configuration the steps show. Local: <span class="ci-ui">Claude Code</span>, <span class="ci-ui">Codex CLI</span>, <span class="ci-ui" data-key="AnyMcpClientJson">Any MCP client (JSON)</span>, <span class="ci-ui" data-key="FromSource">From source (dotnet run)</span>. Remote: <span class="ci-ui">Claude Code</span>, <span class="ci-ui">Codex CLI</span>, <span class="ci-ui">VS Code</span>, <span class="ci-ui">Cursor</span>. |
| <span class="ci-ui" data-key="YourCredentials">Your credentials</span> | Your active API keys (up to five, most recently used first) with name, public prefix, project scope and last use; links to <span class="ci-ui" data-key="ManageApiKeys">Manage API keys</span> and, for administrators, <span class="ci-ui" data-key="OAuthClients">OAuth clients</span>. Secrets are never shown here. |
| <span class="ci-ui" data-key="AuditChannelApi">HTTP API</span> | The <span class="ci-ui" data-key="DevApiBaseUrl">Base URL</span> of the REST API (`…/api/v1`), the <span class="ci-ui" data-key="DevApiDocsUrl">Interactive docs</span> (`…/api/docs`) and the buttons <span class="ci-ui" data-key="NavApiDocs">API docs</span> and <span class="ci-ui">OpenAPI (JSON)</span>. |
| <span class="ci-ui" data-key="McpTools">MCP tools</span> | Every tool the server registers, with a short description and the <span class="ci-ui" data-key="ReadOnly">read-only</span> badge, followed by the server instructions. The list is read from the server itself, so it always matches what agents see. |
| <span class="ci-ui" data-key="HttpApiExamples">HTTP API examples</span> | `curl` and C# examples for search, a document and impact analysis. |

Every snippet has a copy button. Addresses use `ContextIndex:PublicBaseUrl` when it is set, otherwise the address you opened the
page with: open the page through the URL your agents will use (not `localhost` on a server).

### Local · stdio {#local-stdio-tab}

<span class="ci-ui" data-key="LocalMcpHint">Runs ContextIndex as a stdio MCP server on this machine. No network access and no API key required.</span>

1. **<span class="ci-ui" data-key="StepUseCli">Use the ContextIndex CLI</span>**: <span class="ci-ui" data-key="StepUseCliHint">The MCP server runs as the "mcp" command of the CLI,
   on the machine where your agent runs.</span> The code block <span class="ci-ui" data-key="CliLocation">ContextIndex CLI on this server</span> shows the
   full path of `contextindex(.exe)` when the CLI is installed with the web host (next to it, in its `cli/` subfolder, or in the `cli/`
   folder beside `web/` of the release archive), otherwise just `contextindex` (the command on the `PATH`, as the .NET tool and the
   container image provide it) with a note that says how to install the CLI.
2. **<span class="ci-ui" data-key="StepRegisterServer">Register the server with your client</span>**: the configuration of the selected client (below).
3. **<span class="ci-ui" data-key="AiVerify">Verify</span>**: <span class="ci-ui" data-key="StepVerifyHint">Ask your agent to list the ContextIndex projects
   (get_project_information). The call appears in the MCP request statistics.</span>

Below the steps: <span class="ci-ui">The local server reads the index in &lt;data directory&gt; (read-only, all projects).</span> The
snippets pass this data directory to the server as `ContextIndex__DataDirectory`, so the agent reads the same index as the web
interface.

### Remote · HTTP {#remote-http-tab}

<span class="ci-ui" data-key="RemoteMcpHint">Streamable HTTP endpoint for AI assistants on other machines. Authenticate with a personal API key.</span>

- <span class="ci-ui" data-key="Endpoint">Endpoint</span>: the MCP address, `<base URL>/mcp`, with <span class="ci-ui" data-key="CopyUrl">Copy URL</span>.
- When the endpoint is switched off, a warning says <span class="ci-msg" data-key="RemoteMcpDisabled">The remote MCP endpoint is disabled
  (ContextIndex:RemoteMcp:Enabled = false).</span>

1. **<span class="ci-ui" data-key="GsActionCreateApiKey">Create an API key</span>**: <span class="ci-ui" data-key="RemoteMcpKeyHint">Replace cix_YOUR_API_KEY with a key from the API keys page,
   or keep it in an environment variable.</span> The button <span class="ci-ui" data-key="CreateApiKey">Create API key</span> opens
   [API Access](../user-guide/api-access.mdx). When the OAuth server is on (the default), the hint
   <span class="ci-ui" data-key="OAuthAlternative">Clients that support OAuth can sign in instead of using a key.</span> follows. A key with <span class="ci-ui" data-key="ApiKeyAccessRead">Read only</span> access is enough: write and administration access have no effect over MCP.
2. **<span class="ci-ui" data-key="StepRegisterServer">Register the server with your client</span>**: the configuration of the selected client (below).
3. **<span class="ci-ui" data-key="AiVerify">Verify</span>**: as above.

## Claude Code {#claude-code}

**Local.** The page generates this command (`<data directory>` is your data directory; paths with spaces are put in quotes):

```bash
claude mcp add --transport stdio contextindex --env ContextIndex__DataDirectory=<data directory> -- contextindex mcp
```

If `contextindex` is not on the `PATH`, use the full path of the CLI instead (in the release archives:
`<install folder>/cli/contextindex`, on Windows `cli\contextindex.exe`).

**Remote with an API key.** The page generates a command and the equivalent project file:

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

The `.mcp.json` variant reads the key from the environment variable `CONTEXTINDEX_API_KEY`, so the file can be committed to the
repository without the secret.

**Remote with OAuth.** Leave out the header:

```bash
claude mcp add --transport http contextindex https://contextindex.example.org/mcp
```

Then run `/mcp` in Claude Code and choose to authenticate: the browser opens the ContextIndex sign-in and the
[consent page](./remote-mcp.md#consent). This needs a registered OAuth client or dynamic client registration; see
[Remote MCP over HTTP](./remote-mcp.md#oauth).

## Claude Desktop and other JSON clients {#json-clients}

The local client <span class="ci-ui" data-key="AnyMcpClientJson">Any MCP client (JSON)</span> generates the `mcpServers` format that Claude Desktop
(`claude_desktop_config.json`), Claude Code (`.mcp.json`), Cursor (`.cursor/mcp.json`), Windsurf and most other clients read:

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

In JSON, backslashes of Windows paths are doubled: `"C:\\Users\\<you>\\AppData\\Local\\ContextIndex"`.

## Codex CLI {#codex-cli}

Codex CLI keeps its MCP servers in `~/.codex/config.toml` (in a trusted project also `.codex/config.toml`; the Codex IDE extension
reads the same file). The Integrations & MCP page has a **Codex CLI** preset on both tabs: a <span class="ci-ui" data-key="CodexCommand">Codex CLI (command
line)</span> block with the `codex mcp add` command, which writes the entry for you, and the same entry as a `~/.codex/config.toml`
table to paste. <span class="ci-ui" data-key="CodexConfigHint">Codex reads ~/.codex/config.toml, in a trusted project also .codex/config.toml; the Codex IDE
extension uses the same file. Add the table there, or run the command above, which writes it for you.</span>

**Local (stdio).** The command is the CLI installed with the web host (also `cli/` beside `web/` in the release archive), or `contextindex` on the `PATH` (the archive's `cli/` or the
[.NET tool](../cli/index.md#net-tool)); the data directory is the one of this installation:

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

Windows paths are written as TOML literal strings in single quotes, as `codex mcp add` writes them:
`command = 'C:\ContextIndex\cli\contextindex.exe'`. Codex waits 10 seconds for a stdio server to start; on a slow machine add
`startup_timeout_sec = 30` to the entry (see [MCP connection problems](../troubleshooting/mcp-connection.md)).

**Remote (Streamable HTTP).** Codex reads the API key from an environment variable and sends it as a bearer token:

```bash
codex mcp add contextindex --url https://contextindex.example.org/mcp --bearer-token-env-var CONTEXTINDEX_API_KEY
```

```toml title="~/.codex/config.toml (remote)"
[mcp_servers.contextindex]
url = "https://contextindex.example.org/mcp"
bearer_token_env_var = "CONTEXTINDEX_API_KEY"
```

<span class="ci-ui" data-key="CodexRemoteKeyHint">Codex reads the API key from the environment variable CONTEXTINDEX_API_KEY and sends it as a bearer token, so the
key is never stored in config.toml. Set the variable in the environment that starts Codex.</span> The variable holds a `cix_…` key from
[API Access](../user-guide/api-access.mdx).

Option names can change between Codex versions; `codex mcp --help` lists those of yours.

## VS Code and GitHub Copilot {#vs-code}

GitHub Copilot's agent mode in VS Code reads MCP servers from `.vscode/mcp.json` (format `servers`, not `mcpServers`).

**Remote.** The page generates a configuration that asks for the key once and stores it in VS Code's secret storage:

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

For OAuth, leave out `inputs` and `headers`; VS Code then offers to sign in.

**Local** (no preset on the page; the same server in VS Code's format):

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

After saving, start the server from the file (VS Code shows **Start** above the entry) or from the Copilot chat's tool list.

## Cursor {#cursor}

**Remote.** Generated by the page:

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

Replace `cix_YOUR_API_KEY` with your key. Do not commit the file with a real key; use the global `~/.cursor/mcp.json` instead of the
project file if others share the repository.

**Local:** the [JSON format](#json-clients) above, in `.cursor/mcp.json`.

## From a source checkout {#from-source}

The local client <span class="ci-ui" data-key="FromSource">From source (dotnet run)</span> runs the CLI from a clone of the repository; the page
labels it <span class="ci-ui" data-key="McpJsonFromSource">From a source checkout</span>. The path `src/ContextIndex.Cli` is relative: start the agent in the
repository root, or replace it with an absolute path.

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

`dotnet run` builds the CLI first, which makes the first start slow; agents with a short start timeout may give up. Publish it once
instead (`dotnet publish src/ContextIndex.Cli -c Release -o <dir>`) and use `<dir>/contextindex mcp`. See also
[Run ContextIndex from Visual Studio](../developer-guide/visual-studio#contextindexcli-and-the-mcp-stdio-server).

## ContextIndex in Docker {#docker}

The container image contains the CLI (`contextindex` on the `PATH` inside the container). An agent on the Docker host has two
options:

- **Remote (recommended):** connect to `http://<host>:<port>/mcp` with an API key, as above.
- **Local through the container:** let the agent start the stdio server inside the running container. `-T` turns off the terminal,
  which would corrupt the protocol; run it in the folder of the Compose file:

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

## Which data directory? {#data-directory}

The local server reads the index in its data directory. Without `ContextIndex__DataDirectory` it uses the variable
`CONTEXTINDEX_DATA` or the platform default:

| Platform | Default data directory |
|---|---|
| Windows | `%LOCALAPPDATA%\ContextIndex` |
| macOS | `~/Library/Application Support/ContextIndex` |
| Linux | `$XDG_DATA_HOME/contextindex`, else `~/.local/share/contextindex` |

If the web host uses PostgreSQL, the local server needs the same database settings (`ContextIndex__Database__Provider` and
`ContextIndex__Database__ConnectionString`, or the `database.json` of the data directory). See
[The data directory](../administration/data-directory.md).

## Test the connection {#test-the-connection}

1. **Ask the agent** to list the ContextIndex projects. It calls `get_project_information` and answers with your projects. In
   Claude Code, `/mcp` shows the server as connected with its tools (the [tool reference](./tools.md) lists them); `claude mcp list` checks every server.
2. **Look at the statistics.** The call appears under <span class="ci-ui" data-key="Monitoring">Monitoring</span> → <span class="ci-ui" data-key="NavMcpAnalytics">MCP
   analytics</span> (administrators), with the transport `stdio` or `http`; see [MCP analytics](../user-guide/mcp-analytics.mdx).
3. **Test the local server by hand.** It must start without an error and wait for input:

   ```bash
   contextindex mcp
   ```

   An error is printed to stderr and the command ends (see [Problems and solutions](#problems-and-solutions)). Stop it with Ctrl+C.
4. **Test the remote endpoint with curl.** A single request without the `MCP-Protocol-Version` header works without `initialize`. A script that sends that header must initialize first and keep its `Mcp-Session-Id`; see [Scripted HTTP clients](./remote-mcp.md#scripted-clients):

   ```bash
   curl -s https://contextindex.example.org/mcp \
     -H "Authorization: Bearer cix_YOUR_API_KEY" \
     -H "Content-Type: application/json" \
     -H "Accept: application/json, text/event-stream" \
     -d '{"jsonrpc":"2.0","id":1,"method":"tools/list"}'
   ```

   The answer is an event stream: `event: message`, then `data: {"result":{"tools":[…]}, …}`.
5. **MCP Inspector**, the protocol's test tool, also works with both transports (`npx @modelcontextprotocol/inspector`): choose
   *Streamable HTTP* with the URL and an `Authorization` header, or *STDIO* with the command `contextindex` and the argument `mcp`.

## Problems and solutions {#problems-and-solutions}

| Problem | Cause | Solution |
|---|---|---|
| The local server ends at once with <span class="ci-msg">ContextIndex is not initialized in this data directory/database. Start the web host once or run 'contextindex migrate'; the stdio MCP server never creates or changes a database.</span> | The data directory or database is empty, or the server looks in another data directory. | Check `ContextIndex__DataDirectory`. Start the web host once, or run `contextindex migrate`. |
| <span class="ci-msg">The database schema is older than this ContextIndex version (…; pending migrations: …). The stdio MCP server never upgrades databases: start the web host or run 'contextindex migrate'.</span> | The CLI is newer than the database (for example after an update of only the CLI). | Start the new web host once (it upgrades the database) or run `contextindex migrate`; see [contextindex migrate](../cli/migrate.md). |
| The agent lists no projects | Projects are disabled, not yet indexed, or the server reads another data directory (another user's `%LOCALAPPDATA%`, for example). | Compare the path in <span class="ci-ui">The local server reads the index in …</span> with the `env` of your configuration. |
| The agent reports a timeout at start | `dotnet run` builds the project first. | Use a published CLI (see [From a source checkout](#from-source)). |
| `command not found` / `'contextindex' is not recognized` | The CLI is not on the `PATH` of the agent. | Use the full path of `contextindex(.exe)`. |
| Remote: `401 Unauthorized` | Missing, wrong, expired or revoked API key, or an expired OAuth token. | Create a new key; check that the header is exactly `Authorization: Bearer cix_…` or `X-Api-Key: cix_…`. See [Remote MCP over HTTP](./remote-mcp.md#errors). |
| Remote: `429 Too Many Requests` | The rate limit of the key or user is exhausted. | Wait for the `Retry-After` seconds; see [rate limits](./remote-mcp.md#rate-limits). |
| Remote: `404` on `/mcp` | The endpoint is switched off (`ContextIndex:RemoteMcp:Enabled=false`) or a proxy does not forward the path. | Switch it on, or fix the proxy route. |
| Remote: `406 Not Acceptable` | The client (or a test tool) does not accept `text/event-stream`. | Send `Accept: application/json, text/event-stream`. |
| The snippets contain `http://localhost:…` on a server | The page was opened through `localhost`. | Set `ContextIndex:PublicBaseUrl`, or open the page through the public address. |

## Related pages {#related-pages}

- [MCP](./index.md): local versus remote, what the server never does.
- [Remote MCP over HTTP](./remote-mcp.md): API keys, OAuth, limits and errors.
- [Tool reference](./tools.md).
- [API Access](../user-guide/api-access.mdx): creating and revoking API keys.
- [contextindex mcp](../cli/mcp.md).

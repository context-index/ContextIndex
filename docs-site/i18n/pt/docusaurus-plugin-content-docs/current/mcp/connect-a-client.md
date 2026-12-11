---
title: Ligar um agente de programação
description: A página Integrações e MCP e configurações MCP prontas a copiar para Claude Code, Claude Desktop, Codex CLI, VS Code com GitHub Copilot, Cursor e outros clientes, locais (stdio) e remotos (HTTP), e como testar a ligação.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Esta página mostra como ligar um cliente MCP ao ContextIndex. A interface web gera a configuração na página
**Integrações e MCP**, preenchida com o endereço e o diretório de dados da sua instalação; esta página explica essa página
e fornece os mesmos excertos para cada cliente, além de clientes que a página não apresenta.

Antes de começar, escolha entre **local (stdio)** e **remoto (HTTP)**; a página [MCP](./index.md#local-or-remote) compara-os.

## A página Integrações e MCP {#the-integrations-mcp-page}

Abra-a na navegação lateral em <span class="ci-ui" data-key="NavDevelopers">Programadores</span> → <span class="ci-ui" data-key="NavIntegrations">Integrações e MCP</span>
(endereço `/developers`). Qualquer utilizador com sessão iniciada pode abri-la. O título é <span class="ci-ui" data-key="ConnectAgentsTitle">Ligar os seus agentes de programação</span>.

| Parte | O que apresenta |
|---|---|
| Distintivo <span class="ci-ui" data-key="AllToolsReadOnly">Todas as ferramentas são só de leitura para os seus repositórios</span> | Apresentado quando todas as ferramentas listadas têm a anotação de só de leitura: sempre, no caso das ferramentas integradas; fica oculto enquanto um plugin ativado oferecer uma ferramenta que altera dados. |
| Separadores <span class="ci-ui" data-key="LocalStdioTab">Local · stdio</span> e <span class="ci-ui" data-key="RemoteHttpTab">Remoto · HTTP</span> | Os dois transportes, cada um com três passos numerados. |
| <span class="ci-ui" data-key="Client">Cliente</span> | Seleciona o cliente cuja configuração é apresentada nos passos. Local: <span class="ci-ui">Claude Code</span>, <span class="ci-ui">Codex CLI</span>, <span class="ci-ui" data-key="AnyMcpClientJson">Qualquer cliente MCP (JSON)</span>, <span class="ci-ui" data-key="FromSource">A partir do código-fonte (dotnet run)</span>. Remoto: <span class="ci-ui">Claude Code</span>, <span class="ci-ui">Codex CLI</span>, <span class="ci-ui">VS Code</span>, <span class="ci-ui">Cursor</span>. |
| <span class="ci-ui" data-key="YourCredentials">As suas credenciais</span> | As suas chaves de API ativas (até cinco, com as utilizadas mais recentemente em primeiro lugar), com nome, prefixo público, âmbito dos projetos e última utilização; ligações para <span class="ci-ui" data-key="ManageApiKeys">Gerir chaves de API</span> e, para administradores, <span class="ci-ui" data-key="OAuthClients">Clientes OAuth</span>. Os segredos nunca são apresentados aqui. |
| <span class="ci-ui" data-key="AuditChannelApi">API HTTP</span> | O <span class="ci-ui" data-key="DevApiBaseUrl">URL base</span> da API REST (`…/api/v1`), a <span class="ci-ui" data-key="DevApiDocsUrl">Documentação interativa</span> (`…/api/docs`) e os botões <span class="ci-ui" data-key="NavApiDocs">Documentação da API</span> e <span class="ci-ui">OpenAPI (JSON)</span>. |
| <span class="ci-ui" data-key="McpTools">Ferramentas MCP</span> | Todas as ferramentas que o servidor regista, com uma breve descrição e o distintivo <span class="ci-ui" data-key="ReadOnly">só de leitura</span>, seguidas das instruções do servidor. A lista é lida do próprio servidor, pelo que corresponde sempre ao que os agentes veem. |
| <span class="ci-ui" data-key="HttpApiExamples">Exemplos da API HTTP</span> | Exemplos de `curl` e C# para pesquisa, um documento e análise de impacto. |

Cada excerto tem um botão de cópia. Os endereços usam `ContextIndex:PublicBaseUrl` quando está definido; caso contrário, usam o endereço com que abriu a
página: abra a página através do URL que os seus agentes irão usar (não `localhost` num servidor).

### Local · stdio {#local-stdio-tab}

<span class="ci-ui" data-key="LocalMcpHint">Executa o ContextIndex como servidor MCP stdio nesta máquina. Sem acesso à rede e sem necessidade de chave de API.</span>

1. **<span class="ci-ui" data-key="StepUseCli">Utilizar a CLI do ContextIndex</span>**: <span class="ci-ui" data-key="StepUseCliHint">O servidor MCP é executado como o comando "mcp" da CLI,
   na máquina onde o seu agente é executado.</span> O bloco de código <span class="ci-ui" data-key="CliLocation">CLI do ContextIndex neste servidor</span> apresenta o
   caminho completo de `contextindex(.exe)` quando a CLI está instalada com o anfitrião web (junto dele, na respetiva subpasta `cli/`, ou na pasta `cli/`
   ao lado de `web/` do arquivo da versão), caso contrário apenas `contextindex` (o comando no `PATH`, tal como é disponibilizado pela ferramenta .NET e pela
   imagem de contentor), com uma nota que indica como instalar a CLI.
2. **<span class="ci-ui" data-key="StepRegisterServer">Registar o servidor no seu cliente</span>**: a configuração do cliente selecionado (abaixo).
3. **<span class="ci-ui" data-key="AiVerify">Verificar</span>**: <span class="ci-ui" data-key="StepVerifyHint">Peça ao seu agente que liste os projetos do ContextIndex
   (get_project_information). A chamada aparece nas estatísticas de pedidos MCP.</span>

Abaixo dos passos: <span class="ci-ui">O servidor local lê o índice em &lt;diretório de dados&gt; (só de leitura, todos os projetos).</span> Os
excertos passam este diretório de dados ao servidor como `ContextIndex__DataDirectory`, para que o agente leia o mesmo índice que a interface
web.

### Remoto · HTTP {#remote-http-tab}

<span class="ci-ui" data-key="RemoteMcpHint">Endpoint Streamable HTTP para assistentes de IA noutras máquinas. Autentique-se com uma chave de API pessoal.</span>

- <span class="ci-ui" data-key="Endpoint">Endpoint</span>: o endereço MCP, `<base URL>/mcp`, com <span class="ci-ui" data-key="CopyUrl">Copiar URL</span>.
- Quando o endpoint está desativado, um aviso indica <span class="ci-msg" data-key="RemoteMcpDisabled">O endpoint MCP remoto está desativado
  (ContextIndex:RemoteMcp:Enabled = false).</span>

1. **<span class="ci-ui" data-key="GsActionCreateApiKey">Criar uma chave de API</span>**: <span class="ci-ui" data-key="RemoteMcpKeyHint">Substitua cix_YOUR_API_KEY por uma chave da página de chaves de API
   ou mantenha-a numa variável de ambiente.</span> O botão <span class="ci-ui" data-key="CreateApiKey">Criar chave de API</span> abre
   [Acesso à API](../user-guide/api-access.mdx). Quando o servidor OAuth está ativado (a predefinição), segue-se a indicação
   <span class="ci-ui" data-key="OAuthAlternative">Os clientes que suportam OAuth podem iniciar sessão em vez de utilizar uma chave.</span> Basta uma chave com o acesso <span class="ci-ui" data-key="ApiKeyAccessRead">Só leitura</span>: o acesso de escrita e de administração não tem efeito através do MCP.
2. **<span class="ci-ui" data-key="StepRegisterServer">Registar o servidor no seu cliente</span>**: a configuração do cliente selecionado (abaixo).
3. **<span class="ci-ui" data-key="AiVerify">Verificar</span>**: como acima.

## Claude Code {#claude-code}

**Local.** A página gera este comando (`<data directory>` é o seu diretório de dados; os caminhos com espaços são colocados entre aspas):

```bash
claude mcp add --transport stdio contextindex --env ContextIndex__DataDirectory=<data directory> -- contextindex mcp
```

Se `contextindex` não estiver no `PATH`, use o caminho completo da CLI (nos arquivos das versões:
`<install folder>/cli/contextindex`, no Windows `cli\contextindex.exe`).

**Remoto com uma chave de API.** A página gera um comando e o ficheiro de projeto equivalente:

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

A variante `.mcp.json` lê a chave da variável de ambiente `CONTEXTINDEX_API_KEY`, pelo que o ficheiro pode ser incluído num commit no
repositório sem o segredo.

**Remoto com OAuth.** Omita o cabeçalho:

```bash
claude mcp add --transport http contextindex https://contextindex.example.org/mcp
```

Em seguida, execute `/mcp` no Claude Code e escolha a autenticação: o navegador abre o início de sessão do ContextIndex e a
[página de consentimento](./remote-mcp.md#consent). Isto requer um cliente OAuth registado ou o registo dinâmico de clientes; consulte
[MCP remoto por HTTP](./remote-mcp.md#oauth).

## Claude Desktop e outros clientes JSON {#json-clients}

O cliente local <span class="ci-ui" data-key="AnyMcpClientJson">Qualquer cliente MCP (JSON)</span> gera o formato `mcpServers` que o Claude Desktop
(`claude_desktop_config.json`), o Claude Code (`.mcp.json`), o Cursor (`.cursor/mcp.json`), o Windsurf e a maioria dos outros clientes leem:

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

Em JSON, as barras invertidas dos caminhos do Windows são duplicadas: `"C:\\Users\\<you>\\AppData\\Local\\ContextIndex"`.

## Codex CLI {#codex-cli}

O Codex CLI guarda os seus servidores MCP em `~/.codex/config.toml` (num projeto de confiança, também em `.codex/config.toml`; a extensão do Codex para IDE
lê o mesmo ficheiro). A página Integrações e MCP tem uma configuração predefinida **Codex CLI** em ambos os separadores: um bloco <span class="ci-ui" data-key="CodexCommand">Codex CLI (linha de
comandos)</span> com o comando `codex mcp add`, que escreve a entrada por si, e a mesma entrada como uma tabela de `~/.codex/config.toml`
para colar. <span class="ci-ui" data-key="CodexConfigHint">O Codex lê ~/.codex/config.toml e, num projeto de confiança, também .codex/config.toml; a extensão do Codex para IDE
usa o mesmo ficheiro. Adicione aí a tabela ou execute o comando acima, que a escreve por si.</span>

**Local (stdio).** O comando é a CLI instalada com o anfitrião web (também em `cli/` ao lado de `web/` no arquivo da versão), ou `contextindex` no `PATH` (`cli/` do arquivo da versão ou a
[ferramenta .NET](../cli/index.md#net-tool)); o diretório de dados é o desta instalação:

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

Os caminhos do Windows são escritos como cadeias literais TOML entre aspas simples, tal como `codex mcp add` os escreve:
`command = 'C:\ContextIndex\cli\contextindex.exe'`. O Codex aguarda 10 segundos pelo arranque de um servidor stdio; numa máquina lenta, adicione
`startup_timeout_sec = 30` à entrada (consulte [Problemas de ligação MCP](../troubleshooting/mcp-connection.md)).

**Remoto (Streamable HTTP).** O Codex lê a chave de API de uma variável de ambiente e envia-a como token bearer:

```bash
codex mcp add contextindex --url https://contextindex.example.org/mcp --bearer-token-env-var CONTEXTINDEX_API_KEY
```

```toml title="~/.codex/config.toml (remote)"
[mcp_servers.contextindex]
url = "https://contextindex.example.org/mcp"
bearer_token_env_var = "CONTEXTINDEX_API_KEY"
```

<span class="ci-ui" data-key="CodexRemoteKeyHint">O Codex lê a chave de API da variável de ambiente CONTEXTINDEX_API_KEY e envia-a como token bearer, pelo que a
chave nunca fica guardada em config.toml. Defina a variável no ambiente que inicia o Codex.</span> A variável contém uma chave `cix_…` de
[Acesso à API](../user-guide/api-access.mdx).

Os nomes das opções podem mudar entre versões do Codex; `codex mcp --help` lista os da sua versão.

## VS Code e GitHub Copilot {#vs-code}

O modo de agente do GitHub Copilot no VS Code lê os servidores MCP de `.vscode/mcp.json` (formato `servers`, não `mcpServers`).

**Remoto.** A página gera uma configuração que pede a chave uma vez e a guarda no armazenamento de segredos do VS Code:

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

Para OAuth, omita `inputs` e `headers`; o VS Code oferece então a opção de iniciar sessão.

**Local** (sem configuração predefinida na página; o mesmo servidor no formato do VS Code):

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

Depois de guardar, inicie o servidor a partir do ficheiro (o VS Code apresenta **Iniciar** acima da entrada) ou da lista de ferramentas do chat do Copilot.

## Cursor {#cursor}

**Remoto.** Gerado pela página:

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

Substitua `cix_YOUR_API_KEY` pela sua chave. Não inclua o ficheiro num commit com uma chave real; use o ficheiro global `~/.cursor/mcp.json` em vez do
ficheiro do projeto se outras pessoas partilharem o repositório.

**Local:** o [formato JSON](#json-clients) acima, em `.cursor/mcp.json`.

## A partir de um checkout do código-fonte {#from-source}

O cliente local <span class="ci-ui" data-key="FromSource">A partir do código-fonte (dotnet run)</span> executa a CLI a partir de um clone do repositório; a página
identifica-o como <span class="ci-ui" data-key="McpJsonFromSource">A partir de um checkout do código-fonte</span>. O caminho `src/ContextIndex.Cli` é relativo: inicie o agente na
raiz do repositório ou substitua-o por um caminho absoluto.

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

`dotnet run` compila primeiro a CLI, o que torna o primeiro arranque lento; os agentes com um tempo limite de arranque curto podem desistir. Em alternativa, publique-a uma vez
(`dotnet publish src/ContextIndex.Cli -c Release -o <dir>`) e use `<dir>/contextindex mcp`. Consulte também
[Executar o ContextIndex a partir do Visual Studio](../developer-guide/visual-studio#contextindexcli-and-the-mcp-stdio-server).

## ContextIndex em Docker {#docker}

A imagem de contentor contém a CLI (`contextindex` no `PATH` dentro do contentor). Um agente no anfitrião Docker tem duas
opções:

- **Remoto (recomendado):** ligar a `http://<host>:<port>/mcp` com uma chave de API, como acima.
- **Local através do contentor:** permitir que o agente inicie o servidor stdio dentro do contentor em execução. `-T` desativa o terminal,
  que corromperia o protocolo; execute-o na pasta do ficheiro Compose:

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

## Qual é o diretório de dados? {#data-directory}

O servidor local lê o índice no seu diretório de dados. Sem `ContextIndex__DataDirectory`, usa a variável
`CONTEXTINDEX_DATA` ou a predefinição da plataforma:

| Plataforma | Diretório de dados predefinido |
|---|---|
| Windows | `%LOCALAPPDATA%\ContextIndex` |
| macOS | `~/Library/Application Support/ContextIndex` |
| Linux | `$XDG_DATA_HOME/contextindex`, caso contrário `~/.local/share/contextindex` |

Se o anfitrião web usar PostgreSQL, o servidor local precisa das mesmas definições de base de dados (`ContextIndex__Database__Provider` e
`ContextIndex__Database__ConnectionString`, ou o ficheiro `database.json` do diretório de dados). Consulte
[O diretório de dados](../administration/data-directory.md).

## Testar a ligação {#test-the-connection}

1. **Peça ao agente** que liste os projetos do ContextIndex. O agente chama `get_project_information` e responde com os seus projetos. No
   Claude Code, `/mcp` mostra o servidor como ligado, com as suas ferramentas (a [referência das ferramentas](./tools.md) lista-as); `claude mcp list` verifica todos os servidores.
2. **Consulte as estatísticas.** A chamada aparece em <span class="ci-ui" data-key="Monitoring">Monitorização</span> → <span class="ci-ui" data-key="NavMcpAnalytics">Análise de
   MCP</span> (administradores), com o transporte `stdio` ou `http`; consulte [Análise de MCP](../user-guide/mcp-analytics.mdx).
3. **Teste o servidor local manualmente.** Deve arrancar sem erros e aguardar dados de entrada:

   ```bash
   contextindex mcp
   ```

   Um erro é escrito em stderr e o comando termina (consulte [Problemas e soluções](#problems-and-solutions)). Pare-o com Ctrl+C.
4. **Teste o endpoint remoto com curl.** Um único pedido sem o cabeçalho `MCP-Protocol-Version` funciona sem `initialize`. Um script que envia esse cabeçalho tem de se inicializar primeiro e guardar o seu `Mcp-Session-Id`; veja [Clientes HTTP com script](./remote-mcp.md#scripted-clients):

   ```bash
   curl -s https://contextindex.example.org/mcp \
     -H "Authorization: Bearer cix_YOUR_API_KEY" \
     -H "Content-Type: application/json" \
     -H "Accept: application/json, text/event-stream" \
     -d '{"jsonrpc":"2.0","id":1,"method":"tools/list"}'
   ```

   A resposta é um fluxo de eventos: `event: message`, seguido de `data: {"result":{"tools":[…]}, …}`.
5. **MCP Inspector**, a ferramenta de teste do protocolo, também funciona com ambos os transportes (`npx @modelcontextprotocol/inspector`): escolha
   *Streamable HTTP* com o URL e um cabeçalho `Authorization`, ou *STDIO* com o comando `contextindex` e o argumento `mcp`.

## Problemas e soluções {#problems-and-solutions}

| Problema | Causa | Solução |
|---|---|---|
| O servidor local termina imediatamente com <span class="ci-msg">ContextIndex is not initialized in this data directory/database. Start the web host once or run 'contextindex migrate'; the stdio MCP server never creates or changes a database.</span> | O diretório de dados ou a base de dados está vazio, ou o servidor procura noutro diretório de dados. | Verifique `ContextIndex__DataDirectory`. Inicie o anfitrião web uma vez ou execute `contextindex migrate`. |
| <span class="ci-msg">The database schema is older than this ContextIndex version (…; pending migrations: …). The stdio MCP server never upgrades databases: start the web host or run 'contextindex migrate'.</span> | A CLI é mais recente do que a base de dados (por exemplo, após uma atualização apenas da CLI). | Inicie o novo anfitrião web uma vez (atualiza a base de dados) ou execute `contextindex migrate`; consulte [contextindex migrate](../cli/migrate.md). |
| O agente não lista projetos | Os projetos estão desativados, ainda não foram indexados ou o servidor lê outro diretório de dados (o `%LOCALAPPDATA%` de outro utilizador, por exemplo). | Compare o caminho em <span class="ci-ui">O servidor local lê o índice em …</span> com o `env` da sua configuração. |
| O agente indica que o tempo limite foi excedido no arranque | `dotnet run` compila primeiro o projeto. | Use uma CLI publicada (consulte [A partir de um checkout do código-fonte](#from-source)). |
| `command not found` / `'contextindex' is not recognized` | A CLI não está no `PATH` do agente. | Use o caminho completo de `contextindex(.exe)`. |
| Remoto: `401 Unauthorized` | Chave de API em falta, incorreta, expirada ou revogada, ou um token OAuth expirado. | Crie uma nova chave; verifique se o cabeçalho é exatamente `Authorization: Bearer cix_…` ou `X-Api-Key: cix_…`. Consulte [MCP remoto por HTTP](./remote-mcp.md#errors). |
| Remoto: `429 Too Many Requests` | O limite de pedidos da chave ou do utilizador foi atingido. | Aguarde o número de segundos indicado em `Retry-After`; consulte [limites de pedidos](./remote-mcp.md#rate-limits). |
| Remoto: `404` em `/mcp` | O endpoint está desativado (`ContextIndex:RemoteMcp:Enabled=false`) ou um proxy não encaminha o caminho. | Ative-o ou corrija a rota do proxy. |
| Remoto: `406 Not Acceptable` | O cliente (ou uma ferramenta de teste) não aceita `text/event-stream`. | Envie `Accept: application/json, text/event-stream`. |
| Os excertos contêm `http://localhost:…` num servidor | A página foi aberta através de `localhost`. | Defina `ContextIndex:PublicBaseUrl` ou abra a página através do endereço público. |

## Páginas relacionadas {#related-pages}

- [MCP](./index.md): local e remoto, o que o servidor nunca faz.
- [MCP remoto por HTTP](./remote-mcp.md): chaves de API, OAuth, limites e erros.
- [Referência das ferramentas](./tools.md).
- [Acesso à API](../user-guide/api-access.mdx): criar e revogar chaves de API.
- [contextindex mcp](../cli/mcp.md).

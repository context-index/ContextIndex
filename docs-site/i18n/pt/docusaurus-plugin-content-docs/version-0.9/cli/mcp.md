---
title: "contextindex mcp"
description: "O servidor MCP local, apenas de leitura, através de stdio: o que faz, de que precisa, como um agente de programação o inicia e o que significam as suas mensagens."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

`contextindex mcp` executa o **servidor MCP local**: comunica através do Model Context Protocol em **stdin e stdout**, para que um agente de programação
(Claude Code, Codex CLI, VS Code, Cursor e outros) o possa iniciar como processo filho e consultar o índice local. Disponibiliza o
mesmo conjunto de ferramentas que o endpoint remoto `/mcp` da aplicação web, sem ligação de rede, chave de API ou início de sessão.

```text
contextindex mcp [--data <data-directory>]
```

O comando não tem opções próprias. Normalmente, não o executa diretamente num terminal: o agente inicia-o e comunica com ele.

## O que faz {#what-it-does}

| Aspeto | Comportamento |
|---|---|
| Transporte | stdio. **stdout transporta apenas o protocolo**; todas as linhas de registo são enviadas para stderr. |
| Nome do servidor | `contextindex`, com a versão do produto (a mesma que `contextindex --version`). |
| Ferramentas | As ferramentas integradas apenas de leitura da [referência das ferramentas](../mcp/tools.md): `search_documentation`, `search_knowledge`, `get_document`, `get_json_value`, `get_document_hierarchy`, `get_table_details`, `find_entities`, `get_entity_relationships`, `trace_dependencies`, `analyze_impact`, `get_impact_diagram`, `get_project_structure`, `get_project_information`, `get_indexing_status`, `get_architecture_map`, `get_file_dependencies`, `get_cross_project_map`, `get_token_usage_summary`, `get_build_state`, `list_ui_contributions`, `list_plugin_data`, `export_plugin_data`. Cada ferramenta integrada está anotada como apenas de leitura, não destrutiva, idempotente e de mundo fechado. As ferramentas apenas de leitura dos plugins ativados são acrescentadas; as ferramentas de plugins que alteram dados nunca são oferecidas através de stdio. |
| Prompt e recursos | O prompt `cite_sources` e o modelo de recurso das passagens citadas (`contextindex://project/{projectId}/file/{+path}`); consulte [Prompt e recursos](../mcp/tools.md#prompt-and-resources). |
| Acesso | Um **leitor local**: todos os projetos do índice podem ser lidos. As permissões de projeto das contas de utilizador não se aplicam, porque quem pode iniciar o processo já pode ler o diretório de dados. |
| Base de dados | Aberta **apenas para leitura no que respeita ao esquema**: nunca cria, atualiza nem migra uma base de dados. |
| Indexação | Nenhuma. O servidor responde a partir do índice existente. Mantenha o índice atualizado com os agendamentos da aplicação web ou com [`contextindex index`](./index-command.md). |
| Duração | Até o cliente fechar stdin ou parar o processo. |

O servidor também envia **instruções** ao cliente no início, que indicam ao agente por onde começar:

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

- Um diretório de dados **inicializado**: a aplicação web já foi executada uma vez nesse diretório (configuração inicial), ou `contextindex migrate` criou a
  base de dados. Numa pasta vazia, o servidor para (consulte [Mensagens](#messages)).
- O **mesmo diretório de dados e a mesma base de dados** da instalação que faz a indexação: aplicam-se as [regras de configuração](./index.md#configuration)
  da CLI. O ambiente do agente determina a pasta que o servidor utiliza, pelo que deve definir `ContextIndex__DataDirectory` na configuração
  do cliente se o índice não estiver na pasta predefinida desse utilizador.
- A **mesma versão do esquema**: o comando `mcp` de uma versão mais recente do ContextIndex recusa uma base de dados mais antiga até a aplicação web ou `contextindex migrate`
  a atualizar, e todas as versões recusam uma base de dados de uma versão mais recente.
- Para a pesquisa semântica e híbrida, o modelo de embedding dos projetos tem de estar instalado no diretório de dados; caso contrário, a pesquisa
  recorre a palavras-chave e indica-o nos avisos.

## Configuração do cliente {#client-configuration}

A estrutura habitual, com `command` e `args`:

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

- Com um pacote de versão, utilize o caminho completo de `cli/contextindex` (Windows: `cli\\contextindex.exe` em JSON), a menos que a pasta esteja no
  `PATH`. Omita `env` quando o diretório de dados predefinido for o correto.
- A partir de uma cópia do código-fonte: `"command": "dotnet"`, `"args": ["run", "--project", "<repo>/src/ContextIndex.Cli", "--", "mcp"]`. O primeiro
  arranque compila o projeto, o que pode demorar mais do que o cliente espera; compile uma vez antecipadamente ou publique a CLI.
- Com a [ferramenta .NET](./index.md#net-tool), `contextindex` fica no `PATH` após `dotnet tool install -g`; mantenha-a na mesma
  versão da aplicação web (uma ferramenta mais antiga ou mais recente recusa uma base de dados com outra versão do esquema).
- Claude Code: `claude mcp add contextindex -- contextindex mcp`.
- Codex CLI: `codex mcp add contextindex --env ContextIndex__DataDirectory=<data directory> -- contextindex mcp`, ou a
  tabela `[mcp_servers.contextindex]` em `~/.codex/config.toml`; o Codex espera 10 segundos pelo arranque do servidor
  (`startup_timeout_sec` aumenta esse tempo).

Os excertos exatos para cada cliente (Claude Code, Codex CLI, VS Code e GitHub Copilot, Cursor e outros), tanto para stdio como para HTTP,
estão em [Ligar um agente de programação](../mcp/connect-a-client.md).

## Testar manualmente {#trying-it-by-hand}

O servidor aguarda mensagens JSON-RPC em stdin. Para verificar que arranca, execute-o num terminal: não escreve nada em stdout até um
cliente enviar `initialize`, e termina quando fechar stdin (Ctrl+Z seguido de Enter no Windows, Ctrl+D no Linux e no macOS) ou premir Ctrl+C.
Para testes reais, utilize um cliente MCP ou o MCP Inspector com o comando `contextindex` e o argumento `mcp`.

## Mensagens {#messages}

| Mensagem (stderr) | Causa | Solução |
|---|---|---|
| <span class="ci-msg">error: ContextIndex is not initialized in this data directory/database. Start the web host once or run 'contextindex migrate'; the stdio MCP server never creates or changes a database.</span> | O diretório de dados (ou a base de dados configurada) está vazio. É frequente o cliente iniciar o servidor com outro utilizador ou outro diretório de dados que não o da aplicação web. | Verifique a pasta com `contextindex info` no mesmo ambiente; defina `ContextIndex__DataDirectory` na configuração do cliente. Numa instalação nova, execute a aplicação web uma vez ou execute `contextindex migrate`. |
| <span class="ci-msg">error: The database schema is older than this ContextIndex version (&lt;version&gt;; pending migrations: &lt;list&gt;). The stdio MCP server never upgrades databases: start the web host or run 'contextindex migrate'.</span> | A CLI foi atualizada antes da base de dados. | Inicie a nova aplicação web ou execute [`contextindex migrate`](./migrate.md). |
| <span class="ci-msg">error: The management database was upgraded by a newer ContextIndex version: …</span> | A CLI é mais antiga do que a base de dados. | Utilize a CLI da versão instalada (atualize o caminho na configuração do cliente). |

As três mensagens terminam o processo com o código de saída `2`; o cliente indica normalmente que o servidor terminou ou não conseguiu arrancar e apresenta as
linhas de stderr no seu registo MCP.

:::tip[O agente não vê projetos]

O servidor lê apenas os projetos do **seu** diretório de dados e da sua base de dados. Se `get_project_information` não devolver nenhum, o servidor
está a utilizar um diretório de dados diferente do da aplicação web: compare `dataDirectory` e `database` de `contextindex info`, executado no mesmo
ambiente que o cliente, com os dados em *Administração → Base de dados* na aplicação web.

:::

## Páginas relacionadas {#related-pages}

- [MCP](../mcp/index.md): MCP local e remoto.
- [Ligar um agente de programação](../mcp/connect-a-client.md) e [Referência das ferramentas](../mcp/tools.md).
- [MCP remoto por HTTP](../mcp/remote-mcp.md): o endpoint `/mcp` da aplicação web.
- [Referência da CLI](./index.md): configuração, diretório de dados, códigos de saída.

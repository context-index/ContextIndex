---
title: MCP
description: Como o ContextIndex fornece aos agentes de programação conhecimento sobre os projetos através do Model Context Protocol, localmente por stdio ou remotamente por Streamable HTTP, com ferramentas integradas só de leitura.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

O ContextIndex é um **servidor MCP**. Um agente de programação (Claude Code, Codex CLI, GitHub Copilot no VS Code, Cursor e qualquer outro
cliente MCP) liga-se a este servidor e chama as suas ferramentas em vez de ler milhares de ficheiros: pesquisa híbrida com referências a linhas, documentos
completos, tabelas de base de dados, relações entre entidades, rastreios de dependências, análise de impacto, arquitetura e estrutura do projeto.

As mesmas ferramentas integradas (listadas na [referência das ferramentas](./tools.md)) estão disponíveis através de dois transportes. São **só de leitura**: nenhuma
ferramenta integrada pode alterar um ficheiro de origem, a documentação, o histórico do Git, o índice ou a configuração do ContextIndex. As ferramentas de plugins
que alteram dados só são possíveis em `/mcp`, depois de um administrador as ter ativado e com o âmbito `mcp:write`; consulte
[Ferramentas de plugins](./tools.md#plugin-tools).

## Local ou remoto {#local-or-remote}

| | Local (stdio) | Remoto (Streamable HTTP) |
|---|---|---|
| Como funciona | O agente inicia `contextindex mcp`, um comando da [CLI](../cli/mcp.md), como processo subordinado e comunica com ele através de stdin e stdout | O agente liga-se a `http(s)://<host>/mcp` de um anfitrião web do ContextIndex em execução |
| Onde | Na máquina onde o agente é executado, junto do índice (o diretório de dados) | Qualquer máquina que consiga aceder ao servidor |
| Autenticação | Nenhuma: quem puder ler o diretório de dados pode ler todos os projetos nele contidos | Uma [chave de API](./remote-mcp.md#api-keys) ou um [token de acesso OAuth](./remote-mcp.md#oauth) de um utilizador |
| O que pode ver | Todos os projetos ativados do índice local | Os projetos ativados que o utilizador pode ler (uma chave de API pode ser ainda mais limitada a determinados projetos) |
| Base de dados | Abre o índice só de leitura; nunca cria, atualiza ou altera uma base de dados | A ligação do próprio anfitrião web |
| Limite de pedidos | Nenhum | Balde de tokens por chave de API, utilizador ou endereço (`RemoteMcp:RequestsPerMinute`, predefinição 240) |
| Análise | As chamadas a ferramentas são registadas com o transporte `stdio` e o autor da chamada `local` | As chamadas a ferramentas são registadas com o transporte `http` e o utilizador, o ID da chave de API ou o ID do cliente OAuth |
| Utilização típica | A máquina do próprio programador com o ContextIndex instalado localmente | Um servidor de equipa (modo Central) ou um contentor |

Ambos os transportes disponibilizam as mesmas ferramentas com os mesmos argumentos e resultados; a [referência das ferramentas](./tools.md) aplica-se a ambos. Podem
ser utilizados ao mesmo tempo: vários agentes podem executar o seu próprio servidor stdio enquanto o anfitrião web disponibiliza `/mcp`.

:::tip[Qual devo utilizar?]

Se o ContextIndex for executado no teu próprio computador, utiliza **local (stdio)**: sem chave, sem rede, apenas o comando para configurar. Se
o ContextIndex for executado num servidor, em Docker ou para uma equipa, utiliza **remoto (HTTP)** com uma chave de API, ou OAuth se o teu cliente o suportar.
[Ligar um agente de programação](./connect-a-client.md) inclui a configuração pronta a utilizar para cada cliente.

:::

## O que o servidor comunica ao agente {#what-the-server-tells-the-agent}

Quando um cliente se liga (`initialize`), o ContextIndex comunica:

| Campo | Valor |
|---|---|
| `serverInfo.name` | `contextindex` |
| `serverInfo.version` | A versão do produto, a mesma de `contextindex --version` e da interface web (por exemplo, `0.9.0-beta.1`) |
| `capabilities` | `tools`, `prompts`, `resources` e `logging`: o prompt `cite_sources` e o modelo de recurso das passagens citadas; consulte [Prompt e recursos](./tools.md#prompt-and-resources). |
| `instructions` | As instruções do servidor apresentadas abaixo. A maioria dos agentes adiciona-as ao seu prompt de sistema. |

As instruções do servidor, palavra por palavra:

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

Cada ferramenta integrada inclui as anotações MCP `readOnlyHint: true`, `destructiveHint: false`, `idempotentHint: true` e
`openWorldHint: false`. Assim, os clientes que pedem confirmação antes de executar ferramentas de «escrita» podem permitir a sua execução sem pedir confirmação.

### Versões do protocolo e detalhes dos transportes {#protocol-versions}

Os clientes que utilizam `initialize` podem abrir uma sessão HTTP para as pastas de trabalho. A partir da versão 2026-07-28 do protocolo, o HTTP funciona sem estado. [Fontes com ligações nos assistentes de programação](./clickable-citations.md)

- o pedido tem de aceitar tanto `application/json` como `text/event-stream`; caso contrário, a resposta é `406 Not Acceptable`;
- as respostas incluem `Cache-Control: no-store` (o fluxo: `no-cache,no-store`).

## O que nunca faz {#what-it-never-does}

- **Sem escritas pelas ferramentas integradas.** Nenhuma ferramenta integrada modifica ficheiros de origem, documentação, histórico do Git, índice, definições,
  utilizadores ou chaves; só as [ferramentas de plugins](./tools.md#plugin-tools) ativadas com o âmbito `mcp:write` podem alterar dados. A indexação, a
  configuração de projetos e a administração só estão disponíveis na interface web, na HTTP API (com uma sessão de navegador) e na CLI.
- **Nada fora do índice.** As ferramentas devolvem o que foi indexado. Não abrem ficheiros arbitrários, não executam comandos nem acedem à rede.
- **Sem chat nem modelos.** O MCP não expõe o Chat de IA nem a administração de modelos.
- **Sem segredos.** Os resultados nunca contêm chaves de API, tokens ou cadeias de ligação. Os caminhos das pastas de origem no servidor só são apresentados a
  quem pode gerir o projeto; as chaves de API, os tokens OAuth e o servidor stdio local nunca os veem.
- **Sem informações sobre outros projetos.** Os resultados estão limitados aos projetos que o autor da chamada pode ler. Um projeto que o autor da chamada não pode
  ler é comunicado exatamente da mesma forma que um projeto inexistente: <span class="ci-msg">Project '…' was not found or you do not have access
  to it.</span>
- **Sem argumentos guardados.** A análise de MCP regista o nome da ferramenta, a duração, o resultado da execução e os tamanhos, nunca os argumentos ou os resultados.
- **O servidor local nunca altera uma base de dados.** `contextindex mcp` recusa iniciar se a base de dados estiver em falta ou for mais antiga do que o
  programa; consulte [contextindex mcp](../cli/mcp.md).

## Certeza e conhecimento local em poucas palavras {#certainty}

Cada entidade e relação num resultado inclui um **grau de certeza**:

| Certeza | Significado | Incluído por predefinição |
|---|---|---|
| `verified` | Comprovado por um analisador ou compilador a partir de um artefacto de origem (uma restrição DDL, um símbolo C# resolvido, um manifesto de compilação) | Sim |
| `documented` | Declarado explicitamente na documentação (tabelas estruturadas, diagramas, front matter, ligações) | Sim |
| `inferred` | Deduzido por heurísticas (correspondências de nomes, menções no texto, convenções de nomenclatura): apenas uma relação potencial | Não: passe `includeInferred=true` ou `minimumCertainty=inferred` |
| `unknown` | Não foi possível determinar o destino (uma referência não resolvida ou ambígua) | Não: comunicado como referências não resolvidas |

As evidências também indicam a origem de um facto: `scope` (uma cópia de trabalho `local` ou uma origem `approved`), a `branch` e o `commit` do Git,
e `uncommitted` para ficheiros com alterações locais. Os agentes que têm de se basear em conhecimento revisto passam `approvedOnly=true` e/ou
`committedOnly=true`. A [referência das ferramentas](./tools.md#common-filters) explica estes filtros.

## Casos de utilização {#use-cases}

- **Antes de alterar uma tabela:** «Que aplicações, serviços, tabelas e triggers podem ser afetados se alterar a tabela Orders?»
  O agente chama `analyze_impact` e obtém uma resposta agrupada com caminhos de dependências, grau de certeza e referências a ficheiros e linhas.
- **Integração inicial:** «Como está organizado este repositório e o que depende do módulo de faturação?» → `get_project_structure`,
  `get_architecture_map`, `trace_dependencies`.
- **Respostas fundamentadas:** o agente pesquisa com `search_knowledge`, abre as linhas referenciadas com `get_document` e cita-as
  em vez de fazer suposições.
- **Vários repositórios:** uma instância do ContextIndex contém muitos projetos, cada um na sua própria base de dados; `search_knowledge` pesquisa-os todos
  de uma só vez e identifica o projeto de origem de cada resultado.

## Páginas relacionadas {#related-pages}

- [Ligar um agente de programação](./connect-a-client.md): configuração para cada cliente.
- [MCP remoto por HTTP](./remote-mcp.md): chaves de API, OAuth, limites e erros.
- [Referência das ferramentas](./tools.md): todas as ferramentas, argumentos e campos dos resultados.
- [contextindex mcp](../cli/mcp.md): o servidor stdio local.
- [Análise de MCP](../user-guide/mcp-analytics.mdx): quem chama cada ferramenta, com que frequência e com que rapidez.

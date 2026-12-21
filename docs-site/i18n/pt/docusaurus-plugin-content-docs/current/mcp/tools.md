---
title: Referência das ferramentas
description: Todas as ferramentas MCP do ContextIndex com os respetivos argumentos (tipo, predefinição, limites), campos dos resultados e mensagens de erro, além de chaves de entidade, certeza e filtros de evidências partilhados pelas ferramentas de grafo.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

O ContextIndex regista as **ferramentas integradas** listadas abaixo; todas são só de leitura. São as mesmas no servidor stdio local e
no endpoint remoto `/mcp`, e a página [Integrações e MCP](./connect-a-client.md#the-integrations-mcp-page) apresenta-as em
<span class="ci-ui" data-key="McpTools">Ferramentas MCP</span>. As ferramentas dos plugins só são listadas ao lado delas enquanto um administrador tiver ativado um
fornecedor licenciado; consulte [Ferramentas de plugins](#plugin-tools).
Esta página descreve cada argumento e cada campo dos resultados tal como o servidor os implementa. As descrições das ferramentas entre aspas são as que
os agentes recebem em `tools/list`.

Quando um analisador indica um projeto ligado, `get_entity_relationships` inclui `otherProjectId` na relação resolvida e as arestas do grafo incluem `targetProjectId`. Estes campos identificam o projeto quando a mesma chave existe em vários projetos. O explorador de grafos e `get_cross_project_map` apresentam o destino resolvido quando tens acesso de leitura a ambos os projetos.

## Visão rápida {#at-a-glance}

| Ferramenta | Respostas | Pergunta típica |
|---|---|---|
| [`search_documentation`](#search_documentation) | Secções da documentação do ContextIndex, com ligações para as páginas | «Como adiciono um projeto no painel?» |
| [`search_knowledge`](#search_knowledge) | Passagens de documentação e código, com citações | «Onde é alterado o estado da encomenda?» |
| [`get_document`](#get_document) | O texto de um documento, por intervalos de linhas | «Mostre as linhas 40–80 de schema.sql.» |
| [`get_json_value`](#get_json_value) | Um valor de um documento JSON por JSON Pointer, sem ler o ficheiro | «Qual é o resultado do caso 12 em evidence.json?» |
| [`get_document_hierarchy`](#get_document_hierarchy) | A árvore numerada da documentação (1, 1.1, 1.1.2 …) | «O que está incluído no capítulo 1.2?» |
| [`get_table_details`](#get_table_details) | Colunas, chaves, índices, triggers e utilizações de uma tabela ou vista | «Como é a tabela Orders e quem escreve nela?» |
| [`find_entities`](#find_entities) | Entidades por nome: tabelas, classes, métodos, endpoints, funcionalidades … | «Existe uma classe chamada PaymentService?» |
| [`get_entity_relationships`](#get_entity_relationships) | Definições e relações diretas de uma entidade | «O que chama o OrderService e o que o chama?» |
| [`trace_dependencies`](#trace_dependencies) | Um grafo de dependências com vários níveis | «De que depende a finalização da compra, até três níveis de profundidade?» |
| [`analyze_impact`](#analyze_impact) | O que pode ser afetado por uma alteração, agrupado por tipo | «O que deixa de funcionar se alterar a tabela Orders?» |
| [`get_impact_diagram`](#get_impact_diagram) | Um fluxograma Mermaid das relações | «Desenhe o que utiliza Orders.» |
| [`get_project_structure`](#get_project_structure) | Subprojetos, soluções, dependências, pontos de entrada, testes, árvore de pastas | «Que projetos fazem parte da solução?» |
| [`get_project_information`](#get_project_information) | Projetos, pastas de origem, estado do Git, ligações, estatísticas | «Que projetos estão indexados?» |
| [`get_indexing_status`](#get_indexing_status) | Se o índice está atualizado, a execução em curso por etapa e por processo com tempo restante estimado, execuções em pausa e recentes, estado do índice vetorial, problemas | «O índice está atualizado?» |
| [`get_architecture_map`](#get_architecture_map) | Módulos, serviços, controladores, acesso a dados e a comunicação entre eles | «Mostre a arquitetura do backend.» |
| [`get_file_dependencies`](#get_file_dependencies) | De que depende um ficheiro e o que depende dele | «Quem utiliza Orders.cs?» |
| [`get_cross_project_map`](#get_cross_project_map) | Relações entre projetos | «Como se ligam a aplicação móvel e a API?» |
| [`get_token_usage_summary`](#get_token_usage_summary) | Os tokens que o índice devolveu e os tokens que um cliente teria lido sem ele, por dia e canal | «Quantos tokens poupou o índice este mês?» |
| [`get_build_state`](#get_build_state) | Se este anfitrião é uma compilação oficial, de desenvolvimento ou modificada | «Esta é uma compilação oficial?» |
| [`list_ui_contributions`](#list_ui_contributions) | As páginas, secções, cartões e definições que os plugins acrescentam à interface | «Que páginas acrescenta o plugin de análises?» |
| [`list_plugin_data`](#list_plugin_data) | O que os plugins guardaram no seu armazenamento de dados, por plugin ou entrada a entrada | «Quantos dados guardou cada plugin?» |
| [`export_plugin_data`](#export_plugin_data) | As entradas guardadas por um plugin, com os respetivos valores | «Exporta o que o plugin de revisão guardou para este projeto.» |

## Prompt e recursos {#prompt-and-resources}

Além das ferramentas, o servidor oferece um **prompt** e **recursos** para as passagens que cita. Ambos estão sempre ativos, no servidor stdio
e em `/mcp`; não existe nenhuma definição para eles. Consulta [Fontes com ligações nos assistentes de programação](./clickable-citations.md) para saber como os clientes
os apresentam.

- **Prompt `cite_sources`** («Answer with numbered, clickable sources.», sem argumentos). `prompts/list` lista-o e `prompts/get`
  devolve uma mensagem que pede ao agente para citar fontes numeradas pela ordem das evidências, com as ligações Markdown clicáveis `file:line`
  fornecidas, dando preferência ao ficheiro local quando disponível e, em seguida, ao painel indexado. A mesma frase faz parte das
  [instruções do servidor](./index.md#what-the-server-tells-the-agent).
- **Modelo de recurso** `contextindex://project/{projectId}/file/{+path}` (nome `Indexed file`, `text/plain`), listado por
  `resources/templates/list`. `resources/read` aceita um URI deste tipo com um fragmento de linhas opcional (`#L12` ou `#L12-L40`) e devolve o
  texto indexado dessas linhas (no máximo cerca de 4 MB; caso contrário, <span class="ci-msg">This indexed passage is too large. Request a smaller line
  range.</span>). As passagens desconhecidas, ilegíveis ou alteradas respondem com o erro de protocolo <span class="ci-msg">Indexed file not found.</span> As
  permissões de projeto do autor da chamada aplicam-se tal como nas ferramentas. Não existe uma lista fixa de recursos: os URIs provêm das citações.
- **Citações nos resultados das ferramentas.** Consulta [Como são devolvidos os resultados](#result-format).

## Como são devolvidos os resultados {#result-format}

- Cada chamada devolve **um bloco de conteúdo de texto** com um documento JSON (nomes em camelCase, valores de enumeração em minúsculas). Os campos cujo valor
  é `null` são omitidos. `get_impact_diagram` é a exceção: o seu texto é o próprio código-fonte Mermaid.
- As ferramentas que devolvem evidências (`search_knowledge`, `get_document`, `get_json_value`, `get_document_hierarchy`, `get_table_details`,
  `find_entities`, `get_entity_relationships`, `trace_dependencies`, `analyze_impact`, `get_impact_diagram`, `get_project_structure`,
  `get_architecture_map`, `get_file_dependencies`, `get_cross_project_map`) acrescentam ao documento JSON uma matriz numerada `citations` e
  devolvem o mesmo documento como `structuredContent` (no caso de `get_impact_diagram`: `mermaid` mais `citations`). Cada citação tem `id`,
  `projectId`, `source`, `path`, `startLine`, `endLine`, `citation`, o `resourceUri` da passagem e, quando disponíveis, `dashboardUrl`,
  `localUri` (um checkout correspondente entre as pastas de trabalho do cliente), `freshness`, `excerpt` e uma ligação Markdown pronta a utilizar
  (`markdown`). As primeiras 20 citações seguem também o texto como blocos `resource_link`. As ligações apresentadas dependem da escolha do utilizador
  no perfil (ficheiro local, painel ou ambos); consulte [Fontes com ligações](./clickable-citations.md). As outras ferramentas devolvem apenas o texto
  JSON. Não existe `outputSchema`.
- Cada localização inclui o projeto, a pasta de origem (`source`), o caminho relativo a essa pasta e linhas numeradas a partir de 1. Os resultados da pesquisa
  incluem também uma `citation` pronta a utilizar (`project/source/path:start-end`).
- Os resultados contêm apenas projetos que o autor da chamada tem permissão para ler (todos os projetos ativados no caso do servidor stdio local).

## Conceitos comuns {#common-concepts}

### Chaves e nomes de entidades {#entity-keys}

As ferramentas de grafo recebem uma `entity` (ou `table`): uma **chave** devolvida por outras ferramentas ou um **nome**.

| Entrada | Exemplo | Resolução |
|---|---|---|
| Chave | `table:sales.orders`, `type:shop.backend.order`, `endpoint:get /api/orders/{id}`, `feature:order management`, `module:billing` | Chave exata. As chaves SQL são normalizadas (`table:dbo.Orders` → `table:dbo.orders`). As chaves podem conter espaços. |
| Nome | `Orders`, `OrderService` | Correspondência de nome sem distinção entre maiúsculas e minúsculas. Se não houver correspondência, o nome é testado como chave de tabela, vista, tipo e funcionalidade. |
| Nome qualificado | `dbo.Orders`, `sales.Orders` | A correspondência é feita pelo último segmento, seguindo-se a comparação com a parte final qualificada. |

Os documentos e as secções não são resolvidos por nome. Quando um nome corresponde a várias entidades e nenhuma é claramente a definição mais forte, a
chamada falha e apresenta os candidatos, por exemplo:
<span class="ci-msg">'Orders' matches 2 entities. Use one of the keys. Candidates: table:archive.orders (table, schema.sql:3), table:sales.orders (table, schema.sql:9)</span>
(no máximo 25 candidatos). Repete a chamada com uma das chaves ou restringe `projectIds`. Uma chave ou um nome de entidade tem de ter entre 1 e 512 caracteres.

### Certeza {#certainty}

| Valor | Significado |
|---|---|
| `verified` | Comprovado por um analisador sintático ou compilador (restrição DDL, símbolo Roslyn resolvido, manifesto de compilação) |
| `documented` | Declarado explicitamente na documentação (tabelas estruturadas, diagramas, front matter, DDL documentado, ligações) |
| `inferred` | Heurístico (correspondência de nome, menção no texto, convenção de nomenclatura): apenas uma relação potencial |
| `unknown` | Destino ou natureza indeterminados: referências não resolvidas ou ambíguas |

Por predefinição, as ferramentas de grafo utilizam factos **verificados e documentados**. `includeInferred=true` acrescenta os factos inferidos;
`minimumCertainty` (`verified`, `documented` ou `inferred`) define explicitamente o nível mínimo de certeza e **sobrepõe-se** a `includeInferred`.
`minimumCertainty=verified` mantém apenas factos comprovados por código ou DDL; os factos excluídos são contabilizados nas notas de completude. Cada
resultado de grafo indica o que utilizou em `includedCertainty` (por exemplo, `verified,documented`).

As relações incluem também uma `resolution`: `exact`, `name` (resolvida apenas pelo nome), `ambiguous`, `unresolved`, `external` ou `pending`.

### Filtros de evidências {#common-filters}

A maioria das ferramentas aceita os mesmos três filtros. Aplicam-se aos **documentos de evidência** de um facto: as entidades e as relações são armazenadas
uma vez por cada documento em que foram encontradas, e um facto é considerado quando pelo menos um dos seus documentos de evidência passa nos filtros. Uma relação encontrada num
ficheiro com commit e numa cópia sem commit passa, por isso, no filtro `committedOnly` através do ficheiro com commit, e só essa evidência é
devolvida.

| Argumento | Tipo | Predefinição | Efeito |
|---|---|---|---|
| `branch` | string | – | Apenas factos com evidências de documentos indexados a partir desta branch Git. |
| `approvedOnly` | boolean | `false` | Apenas factos com evidências de pastas de origem aprovadas (centrais); as cópias de trabalho locais são excluídas. |
| `committedOnly` | boolean | `false` | Apenas factos com evidências de conteúdo com commit; as alterações locais sem commit são excluídas. |

Cada localização de evidência (`evidence`, `location`, `primaryLocation`) inclui `scope` (`local` ou `approved`), `branch`, `commit` e
`uncommitted`. Os resultados cujas evidências são **apenas** conteúdo sem commit são assinalados com `uncommittedOnly: true`, os resultados com evidências apenas locais
com `localOnly: true`, e os itens de impacto alcançados apenas através dessas relações com `pathUncommitted: true`. Sem filtros, os factos locais e
sem commit são incluídos e assinalados, para que o programador veja o efeito da sua cópia de trabalho; os agentes que têm de se basear em
conhecimento revisto passam `approvedOnly=true` e/ou `committedOnly=true`.

### Objetos de resultado partilhados {#shared-objects}

**Localização** (`primaryLocation`, `location`, `evidence`): `documentId`, `projectId`, `source`, `path`, `startLine`, `endLine`,
`certainty`, `scope`, `branch`, `commit`, `uncommitted`.

**Resumo da entidade** (em `find_entities`, `get_entity_relationships`, `get_table_details`): `key`, `kind`, `name`, `qualifiedName`,
`projects`, `primaryLocation`, `definitions` (número de definições), `certainty` (a mais forte), `uncommittedOnly`, `localOnly`.

**Definição**: `location`, `signature`, `description`, `properties` (por exemplo, `{"schema": "sales"}`), `origin`.

**Relação** (em `get_entity_relationships`, `get_table_details`): `kind` (por exemplo, `foreign_key`, `calls`, `reads`, `writes`,
`maps_to`, `on_table`), `direction` (`outgoing` ou `incoming`), `otherKey`, `otherName`, `otherKind`, `certainty`, `resolution`,
`evidence`, `description`, `crossProject`, `uncommittedOnly`, `localOnly`.

**Nó do grafo** (em `trace_dependencies`, `analyze_impact`): `key`, `kind`, `name`, `projects`, `distance` (passos desde o início),
`resolved`, `location`, `uncommittedOnly`, `localOnly`.

**Aresta do grafo**: `from`, `to`, `kind`, `certainty`, `resolution`, `evidence`, `crossProject`, `uncommittedOnly`, `localOnly`.

**Completude** (ferramentas de grafo): `truncated`, `unresolvedReferences`, `ambiguousReferences`, `excludedInferredEdges`, `cyclesDetected`,
`notes` (explicações em linguagem natural, como <span class="ci-msg">The node limit was reached; the result is truncated.</span>) e
`isComplete` (true quando nada foi truncado, ficou por resolver ou é ambíguo).

**Grafo do explorador** (`get_architecture_map`, `get_file_dependencies`, `get_cross_project_map`):

| Campo | Conteúdo |
|---|---|
| `view` | `architecture`, `files` ou `cross-project` |
| `nodes[]` | `id` (estável dentro da vista, por exemplo, `m:shop/backend`; passe-o em `expand`), `kind`, `category`, `label`, `key`, `projectId`, `parent`, `isGroup`, `collapsed`, `memberCount`, `counts` (membros por tipo), `summary`, `role`, `roleCertainty`, `certainty`, `location`, `resolved`, `focus`, `distance`, `expandable`, `storage`, `status`, `uncommittedOnly`, `localOnly`, `properties` |
| `edges[]` | `id`, `source`, `target`, `kind`, `certainty`, `verified`, `inferredOnly`, `resolution`, `count` (relações agregadas na aresta), `aggregated`, `crossProject`, `crossBoundary` (entre módulos ou projetos), `inCycle`, `declared`, `uncommittedOnly`, `localOnly`, `evidence[]` (`location`, `fromKey`, `toKey`, `fromName`, `toName`, `kind`, `certainty`, `resolution`, `origin`, `description`) |
| `focusId` | O nó do ficheiro ou projeto em foco |
| `cycles` | Listas de identificadores de nós que formam um ciclo |
| `completeness` | `truncated`, `nodeLimit`, `edgeLimit`, `omittedNodes`, `omittedEdges`, `filteredNodes`, `depthLimitReached`, `scanLimitReached`, `unresolvedReferences`, `excludedInferred`, `cyclesDetected`, `notes`, `isComplete` |
| `includedCertainty` | Os níveis de certeza utilizados |
| `projects`, `failedProjects`, `partial` | Os projetos incluídos (`id`, `name`, `storage`, `status`: `searched` ou `failed`), aqueles cuja base de dados falhou e se o resultado é parcial |
| `nodeKinds`, `relationKinds`, `branches` | Os tipos e as branches presentes (para filtragem) |
| `elapsedMs`, `generation` | Duração e geração do índice a partir da qual o resultado foi construído |

### Limites {#limits}

| Limite | Predefinição | Máximo | Definição |
|---|---|---|---|
| Resultados da pesquisa por página | 10 | 50 | `SearchDefaultPageSize`, `SearchMaxPageSize` |
| Resultados da pesquisa pagináveis | – | os primeiros 1000 | – |
| `find_entities` por página | 25 | 100 | – |
| Profundidade do grafo (`trace_dependencies`, `analyze_impact`, `get_impact_diagram`) | 3 | 8 | `GraphDefaultDepth`, `GraphMaxDepth` |
| Nós do grafo (`trace_dependencies`, `analyze_impact`) | 100 | 1000 | `GraphDefaultNodeLimit`, `GraphMaxNodeLimit` |
| Nós do explorador (`get_architecture_map`, `get_file_dependencies`, `get_cross_project_map`) | 150 | 1000 (`GraphMaxNodeLimit`) | arestas: quatro por nó |
| `get_entity_relationships` por direção | 50 | 500 | – |
| Linhas de `get_document` por chamada | 400 | 2000 | – |
| Nós / profundidade de `get_document_hierarchy` | 300 / 6 | 5000 / 20 | – |
| Subprojetos e pastas de `get_project_structure` | 200 | 1000 | – |

Os valores acima de um máximo são reduzidos para esse máximo (sem erro); os valores abaixo de 1 são aumentados para 1. As definições são definições de sistema geridas pelos
administradores (consulte [Definições](../administration/settings.mdx)).

## search_documentation {#search_documentation}

> Search ContextIndex's own documentation (the version of this server): how ContextIndex and its dashboard work, their
> pages, settings and features, installation, MCP, API and CLI. Use it first for every question about ContextIndex
> itself and give the page url with the answer; when no result covers the question, say that the documentation does not
> cover it instead of guessing. It never searches the user's projects (use search_knowledge for those).

| Argumento | Tipo | Predefinição | Regras |
|---|---|---|---|
| `query` | string | **obrigatório** | As palavras a procurar. O nome do produto e as palavras interrogativas são ignorados. |
| `language` | string | `en` | `en`, `de`, `fr`, `es`, `it`, `pt`, `tr`, `el` ou `ar`. Um código desconhecido significa inglês; numa língua sem resultados, respondem as páginas em inglês. |
| `limit` | integer | `5` | Limitado a 1–10. |

**Resultado.** `query`, `results[]` (`title`, `url`, `text`) e, quando nada corresponde, `note`. As páginas são a documentação da versão do servidor, incluída nele: nenhum projeto é lido e não são necessários nem um modelo nem a rede. `url` aponta para o site da documentação (`ContextIndex:Documentation:BaseUrl`) e fica vazio quando as ligações para a documentação estão desativadas.

## search_knowledge {#search_knowledge}

> Search indexed documentation and source code (hybrid keyword + semantic by default) in one, several or all accessible projects, even
> when they use different databases. Every result names its originating project (projectId, projectName), source, path, exact line
> numbers and a citation; failedProjects lists projects whose database could not be searched (partial result); reranking (present when a
> search reranker is configured) tells whether it re-ordered the leading results (status applied, fallback or skipped; reranked results
> carry reranked and rerankScore). Use get_document for full text. Queries may be in any language supported by the embedding model (e.g.
> English, German, French, Italian).

| Argumento | Tipo | Predefinição | Regras |
|---|---|---|---|
| `query` | string | **obrigatório** | 1 a 1000 caracteres (após remoção dos espaços em branco nas extremidades). |
| `projectIds` | string[] | todos os projetos com permissão de leitura | Identificadores desconhecidos, desativados ou sem permissão de leitura fazem a chamada falhar. |
| `mode` | string | `hybrid` | `hybrid`, `keyword` ou `semantic`. |
| `page` | integer | `1` | Numeração a partir de 1. |
| `pageSize` | integer | `10` | Limitado ao intervalo 1–50 (o máximo configurado). |
| `documentKinds` | string[] | – | Tipos de documento como `markdown`, `text`, `html`, `csharp`, `sql`, `typescript`, `yaml`, ou um grupo: `documentation` (também `docs`: Markdown, texto, HTML, SVG, Mermaid), `code` (todas as linguagens de programação exceto SQL), `schema` (`sql`), `configuration` (também `config`). Sem distinção entre maiúsculas e minúsculas. O tipo vem do ficheiro, não da pasta: um ficheiro Markdown numa pasta indexada como código é `markdown` e pertence a `documentation`. |
| `branch` | string | – | Apenas documentos indexados a partir desta branch Git. |
| `pathPrefix` | string | – | Apenas caminhos que comecem por este prefixo (`docs/` ou `source/docs/`; são aceites barras invertidas). |
| `includeLinkedProjects` | boolean | `false` | Pesquisar também os projetos ligados a partir dos selecionados. |
| `approvedOnly` | boolean | `false` | Apenas origens aprovadas (centrais). |
| `committedOnly` | boolean | `false` | Excluir documentos com alterações locais sem commit. |
| `collapseDuplicates` | boolean | `false` | Juntar passagens idênticas encontradas em vários projetos num único resultado; as outras localizações são listadas em `alsoFoundIn`. |

**Resultado.** `query`, `modeRequested`, `modeUsed`, `page`, `pageSize`, `totalResults`, `hasMore`, `projectsSearched`, `results[]`,
`relatedEntities[]`, `warnings[]`, `elapsedMs`, `projects[]` (`id`, `name`, `storage`, `status`: `searched` ou `failed`, `error`),
`failedProjects[]` (`projectId`, `reason`), `partial` e, apenas enquanto estiver selecionado um reordenador de pesquisa para os projetos,
`reranking` (`status`: `applied`, `fallback` ou `skipped`; `reranker`, `name`, `candidates`, `durationMs`, `reason`; consulte
[Reordenação](../user-guide/search#reranking)).

Cada resultado: `documentId`, `chunkId`, `projectId`, `projectName`, `storage` (`sqlite`, `postgresql`, `shared-sqlite` ou
`shared-postgresql`), `source`, `path`, `title`, `kind`, `headingPath`, `startLine`, `endLine`, `excerpt` (no máximo 8 linhas),
`excerptStartLine`, `excerptEndLine`, `score`, `matchedBy` (`keyword`, `semantic` ou `hybrid` para ambos), `branch`, `commit`,
`uncommitted`, `scope`, `otherMatchesInDocument`, `citation`, `alsoFoundIn[]` (`projectId`, `source`, `path`, `startLine`,
`documentId`) e, depois de um reordenador o ter reordenado, `reranked` (`true`) e `rerankScore` (a pontuação do reordenador; `score`
continua a ser a relevância fundida). `relatedEntities[]`: `key`, `kind`, `name`, `projectId`, `documentId`, `location` (`path:line`), `relations`.

```json
{
  "query": "order status", "modeRequested": "keyword", "modeUsed": "keyword",
  "page": 1, "pageSize": 2, "totalResults": 4, "hasMore": true, "projectsSearched": ["shop"],
  "results": [{
    "documentId": 1099511627778, "chunkId": 1099511627789, "projectId": "shop", "projectName": "Shop system",
    "storage": "sqlite", "source": "database", "path": "schema.sql", "kind": "sql",
    "headingPath": "CREATE PROCEDURE sales.usp_CloseOrder", "startLine": 45, "endLine": 50,
    "excerpt": "BEGIN\n    UPDATE sales.Orders SET Status = 'Closed' WHERE Id = @OrderId;\n…",
    "excerptStartLine": 47, "excerptEndLine": 50, "matchedBy": "keyword", "scope": "local",
    "citation": "shop/database/schema.sql:45-50", "alsoFoundIn": []
  }]
}
```

`modeUsed` difere de `modeRequested` quando a pesquisa híbrida não dispõe de vetores para os projetos selecionados: a pesquisa é executada apenas por palavras-chave e
`warnings` indica <span class="ci-msg">Semantic search is unavailable for the selected projects; results are keyword-only.</span> Outros
avisos identificam projetos sem modelo de embedding, um modelo indisponível ou projetos cuja base de dados falhou (os respetivos resultados estão em falta
e `partial` é true). Sem projetos com permissão de leitura, o resultado é vazio e inclui o aviso <span class="ci-msg">No readable projects match
the request.</span>

## get_document {#get_document}

> Read an indexed document (by documentId, or projectId + path) with line-range paging. Content is returned exactly as indexed with its
> 1-based start line. For an attachment (PDF, Word, PowerPoint, Excel file or image) content is its extracted text (parts start with lines
> such as 'Page 3', 'Slide 4 › Title', 'Sheet Revenue'); attachment describes the file (format, size, pages or slides, image dimensions) and
> downloadLink is a short-lived link to the original file (no raw bytes are returned; the link is audited and expires after a few minutes).

| Argumento | Tipo | Predefinição | Regras |
|---|---|---|---|
| `documentId` | integer | – | Proveniente de um resultado da pesquisa. Indica este argumento ou `projectId` com `path`. |
| `projectId` | string | – | Com `path`. |
| `path` | string | – | Relativo à pasta de origem, opcionalmente com o nome da origem como prefixo (`docs/orders.md`). |
| `startLine` | integer | `1` | Primeira linha (numeração a partir de 1). |
| `endLine` | integer | – | Última linha. |
| `maxLines` | integer | `400` | Limitado ao intervalo 1–2000. |
| `includeOutline` | boolean | `false` | Acrescentar a estrutura de títulos. |

**Resultado.** `document` (`documentId`, `projectId`, `source`, `path`, `title`, `kind`, `numbering`, `language`, `lineCount`, `sizeBytes`,
`branch`, `commit`, `uncommitted`, `scope`, `indexedAt`, `modifiedAt`, `analysisStatus`), `startLine`, `endLine`, `totalLines`,
`truncated`, `nextStartLine` (quando truncado: a linha a pedir a seguir), `content` e, quando solicitado, `outline[]` (`numbering`, `title`,
`level`, `startLine`, `endLine`). Para os anexos, também `attachment` (`documentId`, `format`, `type`, `mediaType`, `sizeBytes`, `title`,
`parts`, `partKind`, `width`, `height`, `previewable`, `downloadUrl`, `previewUrl`) e `downloadLink` (`url`, `absoluteUrl`, `expiresAt`,
`fileName`, `mediaType`, `sizeBytes`): consulte [Anexos](../user-guide/attachments.md#download-links). Cada ligação emitida é auditada
(`attachment.download-link-issued`). Os resultados da pesquisa (`search_knowledge`) incluem `attachment` para as passagens de anexos e
`attachments[]` para as imagens e os ficheiros que uma passagem Markdown ou HTML mostra ou liga.

Erros: <span class="ci-msg">Specify a documentId, or a projectId together with a path (source/relative/path.md).</span> ·
<span class="ci-msg" data-key="DocumentNotFound">O documento não foi encontrado ou não tens acesso ao mesmo.</span>

## get_json_value {#get_json_value}

> Read one value of an indexed JSON document by JSON Pointer (RFC 6901, e.g. /cases/12/result) without reading the whole file: its JSON
> text as indexed (truncated at maxCharacters), type, line range, size, value hash and the pointers of its first members or elements to
> drill down. Search results of JSON files carry the pointer of each chunk as their heading path; JSON value entities (kind json_value)
> carry it as their qualified name.

| Argumento | Tipo | Predefinição | Regras |
|---|---|---|---|
| `pointer` | string | `""` | `/cases/12/result`; numa chave, `~1` é uma barra e `~0` um til; vazio: o documento inteiro. |
| `documentId` | integer | – | De um resultado de pesquisa. Ou este, ou `projectId` com `path`. |
| `projectId` | string | – | Com `path`. |
| `path` | string | – | Relativo à pasta de origem, opcionalmente precedido do nome da origem (`docs/evidence.json`). |
| `maxCharacters` | integer | `20000` | Limitado a 100–200000. |
| `maxChildren` | integer | `50` | Limitado a 0–500. |

**Resultado.** `document` (como em `get_document`) e `value`: `pointer`, `found`, `kind` (`object`, `array`, `string`, `number`,
`boolean`, `null`), `startLine`, `endLine`, `json`, `truncated`, `sizeBytes`, `childCount`, `children[]` (pointers), `childrenTruncated`,
`hash` (16 dígitos hexadecimais; o mesmo que o `valueHash` da entidade) e, quando nada foi encontrado, `error` (o pointer não existe, ou o
JSON é inválido antes dele). O valor é lido do índice como fluxo: um ficheiro JSON de 45 MB nunca é carregado de uma só vez. Só de leitura.

Erros: <span class="ci-msg">A JSON Pointer is empty or starts with '/', e.g. /cases/12/result.</span> ·
<span class="ci-msg" data-key="DocumentNotFound">O documento não foi encontrado ou não tens acesso ao mesmo.</span>

## get_document_hierarchy {#get_document_hierarchy}

> Documentation hierarchy derived from numbered headings (e.g. 1.2.3) and document structure, with missing/ambiguous parent detection.
> Not a code dependency graph.

| Argumento | Tipo | Predefinição | Regras |
|---|---|---|---|
| `projectId` | string | **obrigatório** | |
| `documentId` | integer | – | Apenas um documento (nesse caso, os títulos não numerados também são incluídos). |
| `numberingPrefix` | string | – | Apenas a subárvore desta numeração, por exemplo, `1.2`. |
| `includeUnnumbered` | boolean | `false` | Incluir títulos não numerados. |
| `maxDepth` | integer | `6` | Limitado ao intervalo 1–20. |
| `maxNodes` | integer | `300` | Limitado ao intervalo 1–5000. |

**Resultado.** `projectId`, `roots[]`, `issues[]`, `totalSections`, `returnedNodes`, `truncated` e a `note` <span class="ci-msg">Documentation
hierarchy derived from heading numbering and document structure. It is not a code dependency graph.</span> Cada nó: `sectionId`,
`documentId`, `path`, `numbering`, `title`, `level`, `startLine`, `endLine`, `parentResolution` (`structural` = mesmo documento,
`same-directory`, `source` = mesma pasta de origem, `none` = raiz ou elemento ascendente em falta), `issues` e `children[]`. Cada problema: `type` (por
exemplo, `missing-parent`), `sectionId`, `path`, `numbering`, `message` (<span class="ci-msg">No section numbered 1 exists for
1.1.</span>, <span class="ci-msg">Parent 1.2 of 1.2.3 is ambiguous (2 candidates).</span>), `candidates`.

## get_table_details {#get_table_details}

> Consolidated database table/view details: columns, primary/foreign keys, indexes, triggers, code and SQL that read or write it, and
> documentation — each with source provenance (scope, branch, commit, uncommitted) and certainty.

| Argumento | Tipo | Predefinição | Regras |
|---|---|---|---|
| `table` | string | **obrigatório** | Nome ou chave: `Orders`, `dbo.Orders`, `table:dbo.orders`. |
| `projectIds` | string[] | todos com permissão de leitura | |
| `includeInferred` | boolean | `false` | Incluir utilizações potenciais, como menções no texto. |
| `minimumCertainty` | string | – | Consulta [Certeza](#certainty). |
| `branch`, `approvedOnly`, `committedOnly` | | | Consulta [Filtros de evidências](#common-filters). |

**Resultado.** `table` (resumo da entidade), `definitions[]`, `columns[]` (`name`, `dataType`, `nullable`, `primaryKey`, `foreignKey`,
`references` – a chave da coluna referenciada, `description`, `sources` como `database/schema.sql:10 (verified, uncommitted)`),
`foreignKeys[]`, `referencedBy[]`, `indexes[]`, `triggers[]`, `usedBy[]` (código e SQL que leem a tabela ou nela escrevem), `documentation[]`
(todos como relações) e `notes[]` (por exemplo, a indicação de que as utilizações inferidas foram excluídas).

## find_entities {#find_entities}

> Find technical entities (tables, columns, triggers, procedures, classes, methods, endpoints, features, services, ...) by name.
> Locations carry scope (local/approved), branch, commit and uncommitted; entities defined only in uncommitted files are labelled
> uncommittedOnly.

| Argumento | Tipo | Predefinição | Regras |
|---|---|---|---|
| `name` | string | **obrigatório** | Um nome ou parte de um nome (sem distinção entre maiúsculas e minúsculas). Um nome simples (`Dictionary`, `TryInsert`) corresponde a nomes de entidades; um nome qualificado com `.`, `:` ou `/` (`Collections.Generic.Dictionary`, `sales.orders`, `table:sales.orders`) corresponde também a chaves de entidades, por exemplo aos membros de um tipo correspondente. |
| `kinds` | string[] | todos | Por exemplo, `table`, `view`, `trigger`, `procedure`, `class`, `interface`, `method`, `endpoint`, `feature`, `service`. |
| `projectIds` | string[] | todos com permissão de leitura | |
| `exact` | boolean | `false` | Correspondência exata de nome, sem distinção entre maiúsculas e minúsculas. |
| `page` | integer | `1` | |
| `pageSize` | integer | `25` | Limitado ao intervalo 1–100. |
| `branch`, `approvedOnly`, `committedOnly` | | | Consulta [Filtros de evidências](#common-filters). |

**Resultado.** `page`, `pageSize`, `hasMore` e `entities[]` (resumos das entidades). A ausência de correspondências resulta numa lista vazia, não num erro. A ordem:

1. Como o nome corresponde: primeiro o mesmo nome, depois os nomes que começam por ele e depois os nomes que o contêm (seguidos, para nomes
   qualificados, das correspondências apenas na chave).
2. Definições de elementos com nome (aplicações, serviços, módulos, endpoints, tipos, tabelas, vistas, procedimentos) antes dos membros
   (métodos, construtores, propriedades, campos, colunas), com os documentos e as secções no fim.
3. A grafia exata (`Span` antes de um campo `span`).
4. Onde está a definição, a partir do caminho: a implementação antes do código gerado (`*.g.cs`, `*.Designer.cs`, `*.pb.go`,
   `generated/`), das fontes de assemblies de referência (uma pasta `ref/`), dos exemplos (`samples/`, `examples/`, `benchmarks/`) e dos
   testes.
5. Visibilidade (public antes de internal e private), certeza, o nome mais curto e, por fim, tipo e nome.

Uma entidade definida em vários ficheiros (um tipo declarado numa fonte de assembly de referência e implementado em `src/`, uma classe
parcial) é uma única entrada; o respetivo `primaryLocation` é a definição mais forte e, entre definições igualmente certas, a implementação.

## get_entity_relationships {#get_entity_relationships}

> An entity's definitions and its direct incoming/outgoing relationships with certainty (verified, documented, inferred, unknown) and
> evidence locations (scope, branch, commit, uncommitted). Verified and documented only unless includeInferred or
> minimumCertainty=inferred is set.

| Argumento | Tipo | Predefinição | Regras |
|---|---|---|---|
| `entity` | string | **obrigatório** | Chave ou nome; consulte [Chaves de entidade](#entity-keys). |
| `projectIds` | string[] | todos os projetos com acesso de leitura | |
| `includeInferred` | boolean | `false` | Com este argumento, as referências não resolvidas também são listadas. |
| `limit` | integer | `50` | Relações por direção, limitado a 1–500. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Consulta acima. |

**Resultado.** `entity` (resumo), `definitions[]`, `outgoing[]`, `incoming[]` (relações), `children[]` (entidades contidas, como as
colunas de uma tabela), `truncated` (mais relações do que `limit`) e `notes[]`.

## trace_dependencies {#trace_dependencies}

> Multi-level dependency traversal from an entity: downstream (what it depends on), upstream (what depends on it) or both. Bounded,
> deterministic, with cycle detection and completeness notes. Edges backed only by uncommitted local changes are labelled
> uncommittedOnly.

| Argumento | Tipo | Predefinição | Regras |
|---|---|---|---|
| `entity` | string | **obrigatório** | Chave ou nome. |
| `direction` | string | `downstream` | `downstream` (também `outgoing`), `upstream` (também `incoming`, `reverse`) ou `both`. |
| `depth` | integer | `3` | Limitado a 1–8. |
| `relationKinds` | string[] | todos | Por exemplo, `calls`, `reads`, `writes`, `foreign_key`, `references`, `depends_on`. |
| `includeInferred` | boolean | `false` | |
| `includeUnresolved` | boolean | `false` | Adiciona referências não resolvidas como nós. |
| `maxNodes` | integer | `100` | Limitado a 1–1000. |
| `projectIds`, `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Consulta acima. |

**Resultado.** `root` (nó), `direction`, `depth` (conforme aplicada), `nodes[]`, `edges[]`, `cycles[]` (listas de chaves), `unresolvedEdges[]`
(no máximo 100), `completeness` e `includedCertainty`. `trace_dependencies` em `module:<name>` segue `depends_on` entre subprojetos.

## analyze_impact {#analyze_impact}

> Which applications, services, classes, endpoints, tables, triggers, procedures, features and documents may be affected by changing an
> entity. Grouped by kind with dependency paths, weakest-link certainty, evidence and an explicit completeness assessment. Inferred
> relationships only on request; items reached only through uncommitted local changes are labelled pathUncommitted.

| Argumento | Tipo | Predefinição | Regras |
|---|---|---|---|
| `entity` | string | **obrigatório** | Chave ou nome, por exemplo `table:dbo.orders` ou `Orders`. |
| `projectIds` | string[] | todos os projetos com acesso de leitura | |
| `depth` | integer | `3` | Limitado a 1–8. |
| `includeInferred` | boolean | `false` | |
| `maxNodes` | integer | `100` | Entidades afetadas, limitado a 1–1000. |
| `includeDiagram` | boolean | `false` | Devolve também um diagrama Mermaid em `mermaid`. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Consulta acima. |

Uma alteração a uma entidade também altera as suas partes: a análise começa pela entidade **e** pelas partes que contém (as colunas de uma tabela, os
membros de uma classe), listadas em `includedParts`.

**Resultado.** `target` (nó), `includedParts[]`, `affectedProjects[]`, `groups[]` (`kind`, `count`, `items[]`), `unresolvedEdges[]`,
`cycles[]`, `completeness`, `includedCertainty`, `mermaid` (a pedido) e o `disclaimer` <span class="ci-msg">Derived from indexed,
source-backed evidence only. Absence of a result does not prove absence of a dependency.</span> Cada elemento: `entity` (nó), `distance`,
`pathCertainty` (o grau de certeza mais fraco ao longo do caminho), `pathUncommitted`, `explanation` (a cadeia de dependências por palavras) e `path[]`
(arestas).

## get_impact_diagram {#get_impact_diagram}

> Mermaid flowchart of an entity's relationship graph (solid = verified/documented, dotted = inferred/unresolved).

| Argumento | Tipo | Predefinição | Regras |
|---|---|---|---|
| `entity` | string | **obrigatório** | Chave ou nome. |
| `direction` | string | `upstream` | `upstream`, `downstream` ou `both` (tem em atenção a predefinição diferente). |
| `depth` | integer | `3` | Limitado a 1–8. |
| `includeInferred` | boolean | `false` | |
| `projectIds`, `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Consulta acima. |

**Resultado.** Texto-fonte Mermaid (não JSON), por exemplo:

```text
flowchart LR
    n0[("table: Orders")]
    n1(["feature: Order Management"])
    n4[["procedure: usp_CloseOrder"]]
    n1 -->|"reads"| n0
    n4 -->|"writes"| n0
    classDef root fill:#1f6feb,color:#fff,stroke:#0b3d91;
```

## get_project_structure {#get_project_structure}

> The structure of a project: its sub-projects (the projects of a .NET solution, npm/pnpm/yarn workspace packages, Dart/Flutter
> packages, Go modules, Cargo crates, Maven/Gradle modules, Python packages) with type (web, worker, console, desktop, app, library,
> test), target framework, path and file counts; project-to-project dependencies (dependsOn/usedBy); entry points; test projects;
> solutions and workspaces with their members and solution folders; a compact folder tree with indexed files per kind; and the source
> folders configured in ContextIndex. […] Facts come from the indexed build manifests (.sln/.slnx, .csproj, package.json,
> pubspec.yaml, go.mod/go.work, Cargo.toml, pom.xml, settings.gradle, pyproject.toml) and are verified. Bounded and token-efficient;
> add includePackages for the external packages with versions.

| Argumento | Tipo | Predefinição | Regras |
|---|---|---|---|
| `projectId` | string | todos os projetos com acesso de leitura (no máximo 10) | ID ou nome. |
| `depth` | integer | `2` | Profundidade da árvore de pastas, 0–4; `0` omite-a. |
| `includePackages` | boolean | `false` | Lista os pacotes externos de cada subprojeto com as respetivas versões (caso contrário, apenas as contagens). |
| `maxNodes` | integer | `200` | Subprojetos e nós de pastas por projeto, 1–1000. |

**Resultado.** `projects[]` e `notes[]` (por exemplo <span class="ci-msg">Only the first 10 of 12 readable projects are described; pass
projectId for another one.</span>). Por projeto: `projectId`, `projectName`, `subProjectCount`, `solutions[]` (`key`, `name`, `kind`:
`solution` ou `workspace`, `ecosystem`, `manifest`, `members` – membros da solução como `folder/name`), `subProjects[]`, `dependencies[]`
(`from`, `to`, `external`), `entryPoints[]` (`name`, `type`, `certainty`: verificado a partir do manifesto ou inferido a partir de uma função `main` ou
classe `Program`, `location`), `testProjects[]`, `folderTree[]` (`path`, `depth`, `files`, `kinds`, `subProject`), `sourceFolders[]`
(`name`, `kind`, `enabled`, `gitMode`, `gitRef`, `path` – apenas gestores, `lastIndexedAt`), `indexedFiles`, `truncated`, `notes[]`.

Cada subprojeto: `key`, `name`, `ecosystem`, `type` (`web`, `worker`, `console`, `desktop`, `app`, `apphost`, `library`, `test`),
`frameworks`, `sdk`, `outputType`, `assemblyName`, `language`, `version`, `description`, `path`, `manifest`, `manifestLine`,
`certainty`, `files`, `filesByKind`, `dependsOn[]`, `usedBy[]`, `packageCount` e, com `includePackages`, `packages[]` (`name`,
`version`, `scope`).

:::tip[Perguntas sobre a estrutura]

«X tem subprojetos?», «que projetos fazem parte da solução?», «quais são os módulos?», «o que depende de Y?» e «como está X
organizado?» são perguntas a que `get_project_structure` responde. `get_project_information` lista as **pastas de origem configuradas no
ContextIndex**, que não são os subprojetos do projeto. `get_architecture_map` mostra os mesmos subprojetos como nós `module` num
grafo, juntamente com serviços, controladores e acesso a dados.

:::

## get_project_information {#get_project_information}

> Without projectId: list accessible projects with statistics. With projectId: source folders, Git branch/commit, links to other
> projects, document/entity/relationship statistics, embedding model and a short subProjects summary (names and types of the
> sub-projects found in build manifests). The configured source folders are not the project's sub-projects: for sub-projects,
> solutions, modules, dependencies between them and the folder structure call get_project_structure.

| Argumento | Tipo | Predefinição | Regras |
|---|---|---|---|
| `projectId` | string | – | Sem este argumento: uma lista de todos os projetos com acesso de leitura. |

**Resultado.** Uma lista de projetos, ou um projeto, com: `id`, `name`, `enabled`, `indexingMode`, `folders[]` (`id`, `name`, `kind`,
`enabled`, `path` – apenas gestores, `gitMode`, `gitRef`, `scope`, `lastIndexedAt`, `lastIndexedBranch`, `lastIndexedCommit`),
`linkedProjects[]`, `documents`, `chunks`, `entities`, `relations`, `unresolvedRelations`, `embeddedChunks`, `documentsByKind`,
`entitiesByKind`, `relationsByCertainty`, `lastIndexedAt`, `lastRunStatus` e `storage`. Com `projectId`, também `embeddingModel` e
`subProjects` (`count`, `items[]` com `name`, `type`, `ecosystem` e uma `hint` para chamar `get_project_structure`).

## get_indexing_status {#get_indexing_status}

> Indexing state (read-only): whether each project's index is up to date; the running run with an overall progress and ETA, its concurrent
> stages (scan, parse, write, corpus, link, embed, vector-index) each with counts, throughput, ETA and per-worker progress; paused runs;
> last (successful) runs; pending embeddings; unresolved relationships; recent problems; with projectId also the vector index state
> (PostgreSQL: deferred/building/ready, searches are exact until ready).

| Argumento | Tipo | Predefinição | Regras |
|---|---|---|---|
| `projectId` | string | todos os projetos com acesso de leitura | |

**Resultado.** `projects[]` com `projectId`, `running`, `upToDate` (nada em curso, em fila ou em pausa, a última execução terminou e cada
fragmento tem um vetor), `progress` (a execução em curso: `phase`, `overallPercent`, `etaSeconds`, `filesProcessed`/`filesTotal`,
`embeddingsDone`/`embeddingsTotal` e `stages[]` com `stage`, `state`, `done`, `total`, `perSecond`, `etaSeconds`, `queueDepth`,
`unit` e `workers[]` (`id`, `label`, `state`, `done`, `perSecond`, `current`, `device`)), `pausedRun`, `vectorIndexes[]` (apenas com um
`projectId`: `modelKey`, `dimensions`, `state`, `vectors`), `lastRun`, `lastSuccessfulRun`, `queuedRuns`, `documents`, `chunks`,
`embeddedChunks`, `unresolvedRelations` e `recentProblems[]` (`id`, `runId`, `stage`, `component`, `severity`, `message`, `attempts`,
`createdAt`), e `recentRuns[]` (as últimas 10). Uma execução: `id`, `projectId`, `status`, `trigger`, `fullRebuild`, `queuedAt`, `startedAt`,
`finishedAt`, `durationSeconds`, `filesDiscovered`, `filesAdded`, `filesChanged`, `filesUnchanged`, `filesDeleted`, `filesRenamed`,
`filesFailed`, `filesSkipped`, `chunksEmbedded`, `embeddingsPending`, `entitiesExtracted`, `relationsExtracted`, `summary`, `requestedBy`,
`phase`, `filesProcessed`, `embeddingsTotal`, `progressUpdatedAt` (o progresso que a execução guardou enquanto trabalhava) e `timings` (durações das etapas em milissegundos, bytes lidos, tempo e percentagem de CPU, pico do conjunto de trabalho, ficheiros e embeddings por segundo).

## get_architecture_map {#get_architecture_map}

> Architecture map of one or more projects as a graph: applications, modules (top-level folders and the sub-projects from build
> manifests), services, workers, API controllers with their endpoints, entry points, data access, database objects and features, with
> the communication between them (aggregated relations with counts and evidence). Roles are labelled verified (resolved framework base
> type), documented or inferred (naming convention); crossBoundary marks communication between modules or projects. Bounded; large
> modules are collapsed (pass their ids in expand). For a compact list of sub-projects, their dependencies, entry points and tests use
> get_project_structure.

| Argumento | Tipo | Predefinição | Regras |
|---|---|---|---|
| `projectIds` | string[] | todos os projetos com acesso de leitura | |
| `expand` | string[] | – | IDs dos nós de módulos ou grupos a abrir, provenientes de um resultado anterior (por exemplo `m:shop/backend`). |
| `maxNodes` | integer | `150` | Limitado a 1–1000. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Consulta acima. |

**Resultado.** Um [grafo do explorador](#shared-objects) com `view: "architecture"`. Os nós dos módulos incluem `role`, `roleCertainty`
(`verified`, `documented` ou `inferred`) e `properties.boundary` (`folder` para pastas de nível superior).

## get_file_dependencies {#get_file_dependencies}

> File-level dependencies of one file: the files it depends on (imports, references, calls, inheritance, mappings, documentation links),
> the database objects it reads or writes, and the files and linked projects that depend on it. Every edge aggregates entity relations
> with a count and its strongest evidence (path, lines, certainty).

| Argumento | Tipo | Predefinição | Regras |
|---|---|---|---|
| `projectId` | string | **obrigatório** | |
| `path` | string | **obrigatório** | `source/path`, um caminho ou uma chave de documento. |
| `direction` | string | `both` | `both`, `outgoing` (também `downstream`) ou `incoming` (também `upstream`). Caso contrário: <span class="ci-msg" data-key="Svc_ExplorerDirectionInvalid">direction tem de ser both, outgoing ou incoming.</span> |
| `maxNodes` | integer | `150` | Limitado a 1–1000. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Consulta acima. |

**Resultado.** Um [grafo do explorador](#shared-objects) com `view: "files"` e `focusId` (o nó do ficheiro, por exemplo
`f:shop/backend/Orders.cs`). As pastas de origem aparecem como nós de grupo.

## get_cross_project_map {#get_cross_project_map}

> Cross-project map: the readable projects (each in its own database), the project links configured between them and the relations the
> linker resolved from one project into another, aggregated per project pair and kind. With focusProjectId the cross-project relations
> of that project are listed entity by entity. Entities of different projects are never merged; name-only resolutions and endpoint
> contract matches are inferred.

| Argumento | Tipo | Predefinição | Regras |
|---|---|---|---|
| `projectIds` | string[] | todos os projetos com acesso de leitura | |
| `focusProjectId` | string | – | Lista as relações deste projeto com outros projetos, entidade a entidade. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Consulta acima. |

**Resultado.** Um [grafo do explorador](#shared-objects) com `view: "cross-project"`; os nós dos projetos incluem `storage`, `status` e `counts`
(`documents`, `entities`, `relations`). Com apenas um projeto com acesso de leitura, uma nota indica <span class="ci-msg">Only one project is readable
or selected: there are no cross-project relations to show.</span>

## get_token_usage_summary {#get_token_usage_summary}

> Token usage summary (read-only): for a period, how many searches, tool calls, chat answers and API reads returned context, the tokens
> they returned, the tokens a client would have read without the index (the whole files of the hits, a conservative estimate) and the
> tokens saved, per day and per channel. Your own usage; administrators see the whole installation and may filter by project. Counts
> only: no query, passage or file name is stored.

| Argumento | Tipo | Predefinição | Regras |
|---|---|---|---|
| `range` | string | `30d` | `7d`, `30d`, `90d`, `365d` ou `all` (desde o dia mais antigo com dados) |
| `projectId` | string | todos os projetos | apenas administradores |

**Resultado.** `range`, `from`, `to` (dias UTC), `enabled` (se a recolha está ativa), `rawRetentionDays`, `oldestDay`, `ownOnly`,
`totals` (`calls`, `returnedTokens`, `naiveTokens`, `naiveCalls`, `naiveReturnedTokens`, `savedTokens`, `savedPercent`, `results`,
`durationMs`, `estimatedCalls`), `byDay[]` (`day`, `calls`, `returnedTokens`, `naiveTokens`, `savedTokens`), `byChannel[]` (`channel`,
`totals`), `estimationMethod` e `estimationVersion`; para os administradores também `overhead` (o custo medido da recolha).
`returnedTokens` são caracteres / 4 (uma estimativa), exceto nas respostas do chat, que o modelo de chat contou. Consulta
[Análise de tokens](../user-guide/token-analytics) para saber como os valores são calculados e o que é guardado. As chamadas desta
ferramenta não são registadas.

## get_build_state {#get_build_state}

> Read this ContextIndex host's build state (official, development or modified).

Sem argumentos. **Resultado.** O texto `official`, `development` ou `modified` (não JSON). O mesmo estado é apresentado por
`GET /api/v1/admin/diagnostics` e `contextindex diagnostics`; os plugins podem exigir uma compilação oficial; consulta
[Plugins](../administration/plugins.mdx).

## list_ui_contributions {#list_ui_contributions}

> The user interface plugins add to ContextIndex (extension point ui-contributions): pages, sections and cards on existing pages, top-bar
> items, settings sections and themes, with their keys, kinds, slots and stable UI ids. Administrators also see the contributions an
> administrator hid and those that are not available now (with the reason). Read-only: hiding and showing happen in the administration,
> the API or the CLI. Empty without a selected, licensed plugin.

Sem argumentos. **Resultado.** Uma lista com `key`, `point`, `pluginId`, `pluginName`, `id`, `kind`, `title`, `description`, `slot`, `audience`,
`icon`, `uiId`, `route`, `order`, `hidden`, `available` e `problem`. Consulta [Páginas, cartões e temas de plugins](../administration/plugin-ui.mdx).

## list_plugin_data {#list_plugin_data}

> List what plugins stored in their data store (plugin API 1.6), read-only. Without pluginId: per plugin the number of entries, size,
> projects and whether it may write (writable is false after its licence ended: the data stays readable). With pluginId: the entries
> (project, collection, key, kind, size, SHA-256, version, ETag, tags, times; never the values) in pages (pass next as after).
> Administrators see every entry, other callers the entries of the projects they may read. Read values with export_plugin_data.

| Argumento | Tipo | Predefinição | Regras |
|---|---|---|---|
| `pluginId` | string | – | Sem ele: a utilização de cada plugin. |
| `projectId` | string | – | Apenas as entradas deste projeto. |
| `collection` | string | – | Apenas esta coleção. |
| `keyPrefix` | string | – | Apenas as chaves que começam por este texto. |
| `tag` | string | – | Apenas as entradas com esta etiqueta. |
| `limit` | integer | `50` | no máximo 500 entradas por página |
| `after` | string | – | O valor `next` da página anterior |

Consulta [Dados dos plugins](../administration/plugin-data.mdx).

## export_plugin_data {#export_plugin_data}

> Export a plugin's stored entries with their values (plugin API 1.6), read-only and audited: JSON values as JSON (json), binary values as
> Base64 (base64), with project, collection, key, version, ETag, tags and times. At most limit entries and about one megabyte of values per
> call (valuesTruncated: some values were left out; ask for fewer entries); pass next as after for the next page. Works after a plugin's
> licence ended. Administrators see every entry, other callers the entries of the projects they may read.

| Argumento | Tipo | Predefinição | Regras |
|---|---|---|---|
| `pluginId` | string | obrigatório | O id do manifesto do plugin |
| `projectId`, `collection`, `keyPrefix`, `tag` | string | – | Os mesmos filtros que em `list_plugin_data` |
| `limit` | integer | `100` | no máximo 500 entradas por página |
| `after` | string | – | O valor `next` da página anterior |

**Resultado.** `pluginId`, `entries[]` (`projectId`, `collection`, `key`, `kind`, `contentType`, `tags`, `version`, `eTag`, `size`, `sha256`,
`createdAt`, `updatedAt`, `expiresAt`, `createdBy`, `updatedBy` e o valor como `json` ou `base64`), `next` e `valuesTruncated`.

## Ferramentas de plugins {#plugin-tools}

Os plugins do ponto de extensão `mcp-tools` podem acrescentar as suas próprias ferramentas. Estas só aparecem em `tools/list` enquanto um administrador tiver
selecionado o fornecedor em [Pontos de extensão](../administration/plugins.mdx#extension-points) e a respetiva licença o permitir; um plugin não pode substituir
uma ferramenta integrada. As ferramentas de plugins que apenas leem estão disponíveis para qualquer autor da chamada. As ferramentas de plugins que alteram dados só
são listadas e podem ser chamadas em `/mcp`, com uma chave de API ou um token OAuth que inclua o âmbito `mcp:write`, e atuam nos projetos que o utilizador
pode gerir; o servidor stdio local nunca as oferece. Todas as chamadas de uma ferramenta de plugin são auditadas (`plugin.mcp-tool-called`,
`plugin.mcp-tool-denied`). Consulta [Quem pode utilizá-lo](./remote-mcp.md#authentication).

## Erros {#errors}

Os argumentos inválidos e o conhecimento em falta são devolvidos como **resultados de ferramentas com `isError: true`**, e não como erros de protocolo. O texto é
`An error occurred invoking '<tool>': <message>`, por exemplo
<span class="ci-msg">An error occurred invoking 'search_knowledge': Mode must be hybrid, keyword or semantic.</span>

| Mensagem | Causa |
|---|---|
| <span class="ci-msg">No indexed entity matches '…'.</span> | Nenhuma entidade com esta chave ou nome (nos projetos com acesso de leitura, após a aplicação dos filtros). |
| <span class="ci-msg">'…' matches N entities. Use one of the keys. Candidates: …</span> | Nome ambíguo; consulte [Chaves de entidade](#entity-keys). |
| <span class="ci-msg">An entity key or name of 1-512 characters is required.</span> | `entity` vazio ou demasiado longo. |
| <span class="ci-msg">Project '…' was not found or you do not have access to it.</span> | Projeto desconhecido, desativado ou sem acesso de leitura. |
| <span class="ci-msg">The query must contain 1-1000 characters.</span> | `query` vazio ou demasiado longo. |
| <span class="ci-msg">Mode must be hybrid, keyword or semantic.</span> | `mode` inválido. |
| <span class="ci-msg">Pagination is limited to the first 1000 results; refine the query.</span> | `page` demasiado avançado. |
| <span class="ci-msg">direction must be downstream, upstream or both.</span> | `direction` inválido (`trace_dependencies`, `get_impact_diagram`). |
| <span class="ci-msg" data-key="Svc_ExplorerDirectionInvalid">direction tem de ser both, outgoing ou incoming.</span> | `direction` inválido (`get_file_dependencies`). |
| <span class="ci-msg" data-key="Svc_MinimumCertaintyInvalid">minimumCertainty tem de ser verified, documented ou inferred.</span> | `minimumCertainty` inválido. |
| <span class="ci-msg">Specify a documentId, or a projectId together with a path (source/relative/path.md).</span> | `get_document` sem um documento. |
| <span class="ci-msg" data-key="DocumentNotFound">O documento não foi encontrado ou não tens acesso ao mesmo.</span> | Documento desconhecido ou sem acesso de leitura. |
| <span class="ci-msg">Authentication is required.</span> | A conta de quem efetuou a chamada tornou-se inutilizável (por exemplo, bloqueada) enquanto a credencial continuava a ser aceite. |
| <span class="ci-msg">The request could not be completed. The error has been logged.</span> | Um erro inesperado do servidor; os detalhes constam apenas do registo do servidor. |

**Como os erros são registados e contabilizados.** Estes erros são causados pelo pedido (um projeto, documento ou entidade desconhecidos, falta de acesso,
argumentos inválidos ou em falta). O servidor regista-os numa única linha de **Informação** sem rastreio da pilha, pelo que um cliente que pede um
documento que não existe não enche a página [Registos](../administration/logs), a exportação de registos, os alertas ou os contadores de erros com
erros. A [Análise de MCP](../user-guide/mcp-analytics) contabiliza-os como chamadas falhadas com o estado que a HTTP API utiliza para o mesmo erro
(400, 401, 403, 404 ou 409). Apenas os erros inesperados do servidor são registados ao nível **Erro** com o rastreio da pilha; são contabilizados com o estado 500, e o
cliente recebe a mensagem genérica <span class="ci-msg">The request could not be completed. The error has been logged.</span>

Uma chamada cancelada (o cliente envia `notifications/cancelled` ou fecha a ligação) interrompe o trabalho no servidor e é registada como
cancelada na análise.

## Alterações face ao protótipo {#changes-from-the-prototype}

Os agentes ou prompts escritos para o servidor stdio do protótipo, escrito manualmente (antes da versão 1), utilizam outros nomes:

| Protótipo | Atual |
|---|---|
| `trace_relations` (`entityId`; relações candidatas diretas e documentadas) | `get_entity_relationships` (relações diretas com grau de certeza e evidências) ou `trace_dependencies` (a vários níveis) |
| `get_index_statistics` | `get_project_information` (estatísticas) e `get_indexing_status` (execuções, embeddings pendentes, problemas) |
| `allProjects=true` em `search_knowledge` | Omita `projectIds`: a pesquisa abrange todos os projetos com acesso de leitura |
| `projectId` em `search_knowledge` / `find_entities`, projetos relacionados adicionados automaticamente | `projectIds` (array); projetos ligados apenas com `includeLinkedProjects=true` |
| `includeCandidates` em `analyze_impact` / `get_impact_diagram` | `includeInferred` |
| `entityId` (`<project>:table:<name>`) | `entity`: uma chave (`table:sales.orders`) ou um nome; restrinja os projetos com `projectIds` |
| `limit` | `pageSize` + `page` (pesquisa, `find_entities`), `maxNodes` (ferramentas de grafo), `limit` (`get_entity_relationships`) |
| `get_document` com `id` / `full` | `documentId` ou `projectId` + `path`, com `startLine` / `endLine` / `maxLines` |
| Erros como `{ "error": … }` com `isError: false` | Erros como resultados de ferramentas com `isError: true` |

## Páginas relacionadas {#related-pages}

- [MCP](./index.md) e [Ligar um agente de programação](./connect-a-client.md).
- [MCP remoto por HTTP](./remote-mcp.md): autenticação, limites e erros HTTP.
- [Conceitos](../getting-started/concepts.md): projetos, origens, entidades e relações.
- [HTTP API](../http-api/index.md): o mesmo conhecimento através de REST.

---
title: HTTP API
description: A HTTP API com versões em /api/v1, a sua referência interativa em /api/docs, o documento OpenAPI, os grupos de endpoints, as convenções e exemplos comuns.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

O ContextIndex tem uma HTTP API JSON em **`/api/v1`**. A interface web, os scripts, as tarefas de CI e outras ferramentas usam a mesma API: pesquisa,
documentos, grafo de conhecimento, análise de impacto, informações dos projetos e estado da indexação para todos os que têm acesso de leitura; gestão
de projetos, chat, monitorização, notificações e administração para utilizadores com sessão iniciada.

Esta secção explica como usar a API. A referência de cada endpoint, parâmetro e resposta está em dois locais: a
[Referência da API](./http-api/reference) deste site, gerada a partir do documento OpenAPI desta versão, e a referência
interativa da **sua própria instância** em `/api/docs`, gerada a partir do código da versão exata que está a executar.

| Página | Conteúdo |
|---|---|
| Esta página | Onde encontrar a referência, os grupos de endpoints, as convenções, exemplos |
| [Autenticação](./authentication.md) | Sessão do navegador, chaves de API, tokens de acesso OAuth, o cabeçalho CSRF, que endpoints exigem cada função |
| [Erros](./errors.md) | O formato de detalhes do problema e cada problema, estado e código com a respetiva causa e solução |
| [Versionamento e limites](./versioning.md) | Política de versões, limites de pedidos, tamanhos de página e limites do tamanho dos pedidos |
| [Referência da API](./http-api/reference) | Cada endpoint com o respetivo acesso, parâmetros, corpos do pedido e da resposta, códigos de estado e um exemplo de `curl` |

## A referência interativa: /api/docs {#the-interactive-reference-apidocs}

Abra **`http(s)://<your host>/api/docs`** no navegador, por exemplo `http://127.0.0.1:5184/api/docs` numa instalação local. Na
interface web, a entrada <span class="ci-ui" data-key="NavApiDocs">Documentação da API</span> na navegação lateral e o botão com o mesmo nome na
página <span class="ci-ui" data-key="NavDevelopers">Programadores</span> abrem-na num novo separador.

| Propriedade | Comportamento |
|---|---|
| Quem a pode abrir | Apenas sessões do navegador com sessão iniciada. Um pedido com uma chave de API ou um token OAuth recebe `403`. |
| O que apresenta | Todas as operações de `/api/v1`, agrupadas por etiqueta, com descrições, predefinições, valores permitidos, limites, respostas de problemas e exemplos realistas com nome para parâmetros e corpos JSON (o seletor de exemplos preenche o pedido). |
| Experimentar pedidos | Os pedidos são enviados a partir da própria página. Enquanto tiver sessão iniciada, o navegador anexa automaticamente o cookie de sessão: o esquema *Cookie* não exige qualquer introdução de dados. Para experimentar um pedido com uma chave de API, escolha **Bearer** no painel de autenticação (está pré-selecionado) e cole `cix_…`; se deixar o campo Bearer vazio, o pedido usa a sua sessão. Nada do que introduzir é guardado no navegador. |
| Operações que alteram o estado | Indicam o cabeçalho obrigatório `X-Requested-With: ContextIndex`, já preenchido (consulte [o cabeçalho CSRF](./authentication.md#the-csrf-header)). |
| Sem ligação à Internet | A página não carrega nada de fora do seu servidor: nem telemetria, nem agente de IA, nem integração MCP, nem tipos de letra web. |

### Idioma da referência {#language-of-the-reference}

A referência segue o **idioma da interface** que escolheu no ContextIndex (o seletor de idioma guarda-o no cookie de cultura):

- a interface da própria referência (botões, painéis) é apresentada nesse idioma, da direita para a esquerda em árabe;
- as descrições da API (introdução, nomes dos grupos, resumos, descrições dos parâmetros e esquemas, títulos dos exemplos) são traduzidas:
  a página carrega o documento como `/openapi/v1.json?lang=<code>` (`de`, `fr`, `es`, `it`, `pt`, `tr`, `el`, `ar`).

As partes relevantes para processamento automático nunca são traduzidas: caminhos, identificadores de operações, nomes de etiquetas, nomes de esquemas, valores de enumeração, nomes de parâmetros e exemplos
JSON são iguais em todos os idiomas. Sem `lang` (ou com `lang=en` ou um código desconhecido), o documento está em inglês, pelo que os geradores
de código recebem sempre o mesmo ficheiro.

:::note[As mensagens de erro estão em inglês]

As mensagens nas respostas de erro da API e do MCP estão em inglês em todos os idiomas; não dependem de `Accept-Language`. A interface web
apresenta as mesmas mensagens do serviço traduzidas.

:::

## O documento OpenAPI {#the-openapi-document}

| | |
|---|---|
| URL | `/openapi/v1.json` (opcionalmente `?lang=<code>` para descrições traduzidas) |
| Formato | OpenAPI **3.1** |
| Acesso | Qualquer cliente autenticado: sessão do navegador, chave de API ou token de acesso OAuth. Os pedidos anónimos recebem `401`. |
| Âmbito | Apenas a HTTP API em `/api/v1`. Os endpoints de formulários do navegador em `/account` e `/culture`, o endpoint MCP `/mcp` e os endpoints OAuth em `/connect` não fazem parte do documento. |

Na página <span class="ci-ui" data-key="NavDevelopers">Programadores</span>, o botão <span class="ci-ui">OpenAPI (JSON)</span> abre-o no navegador. Transfira-o
para um gerador de clientes:

```bash
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" -o contextindex-openapi.json http://127.0.0.1:5184/openapi/v1.json
```

O documento declara três esquemas de segurança, e cada operação indica os esquemas que aceita:

| Esquema | Tipo | Aceite por |
|---|---|---|
| `ApiKey` | cabeçalho `X-Api-Key` | Endpoints de conhecimento e do explorador de grafos; endpoints de gestão e administração com uma chave que tenha o âmbito `write` ou `admin` |
| `Bearer` | `Authorization: Bearer cix_…` (os tokens de acesso OAuth usam o mesmo cabeçalho) | Endpoints de conhecimento e do explorador de grafos; endpoints de gestão e administração com uma chave que tenha o âmbito `write` ou `admin` |
| `Cookie` | o cookie de sessão do navegador `ContextIndex.Auth` | Todos os endpoints protegidos; o único esquema dos endpoints que exigem uma sessão interativa |

`GET /api/v1/health` não tem requisitos de segurança. Cada operação também indica quem a pode invocar e o respetivo limite de pedidos nas extensões
`x-contextindex-access` e `x-contextindex-rate-limit` (consulte [Acesso no documento OpenAPI](./http-api/reference#openapi-extensions)).

## Grupos de endpoints {#endpoint-groups}

Os grupos são as etiquetas da referência. «Leitura» significa qualquer cliente autenticado com acesso de leitura ao projeto (sessão do navegador, chave de
API ou token OAuth); «Sessão» significa uma sessão do navegador com sessão iniciada ou uma chave de API com o âmbito `write`. Detalhes por função: [Autenticação](./authentication.md#who-may-call-what).

| Grupo (etiqueta) | Caminhos | Acesso | Finalidade |
|---|---|---|---|
| [Sistema](./http-api/reference/system) | `GET /api/v1/health` | Anónimo | Sonda de atividade (liveness): `{"status": "ok", "product": "ContextIndex", "version": "…"}` |
| [Conhecimento](./http-api/reference/knowledge) | `/api/v1/search`, `/documents/{id}`, `/projects`, `/projects/{projectId}`, `/projects/{projectId}/document`, `/projects/{projectId}/documents`, `/projects/{projectId}/hierarchy`, `/entities`, `/entities/details`, `/tables/{name}`, `/graph/trace`, `/graph/impact`, `/graph/mermaid`, `/indexing/status` | Leitura | Pesquisar, ler documentos, encontrar entidades, detalhes de tabelas, rastreios de dependências, análise de impacto, diagramas Mermaid, estatísticas dos projetos e estado da indexação |
| [Explorador de grafos](./http-api/reference/graph-explorer) | `/api/v1/graph/explorer/files`, `/architecture`, `/knowledge`, `/cross-project`, `/{view}/mermaid` | Leitura | Os grafos de âmbito delimitado do [Explorador de arquitetura e grafos](../user-guide/graph-explorer.mdx) |
| [Gestão de projetos](./http-api/reference/project-management) | `/api/v1/manage/projects…` | Sessão | Criar, alterar e eliminar projetos, colocar execuções de indexação na fila, estado Git das pastas |
| [Indexação](./http-api/reference/indexing) | `/api/v1/manage/runs…` | Sessão | Execuções recentes, cancelar uma execução, diagnóstico da indexação |
| [Bases de dados de projeto](./http-api/reference/project-databases) | `/api/v1/manage/projects/{projectId}/storage…`, `/api/v1/admin/storage…` | Sessão | A base de dados de um projeto: estado, verificação da ligação, mudança para outra base de dados |
| [Chaves de API](./http-api/reference/api-keys) | `/api/v1/account/api-keys` | Sessão | Criar, listar e revogar as suas próprias chaves de API |
| [Relatórios](./http-api/reference/reports) | `/api/v1/reports/statistics`, `/summary.html`, `/summary.pdf` | Sessão | Estatísticas e o relatório de resumo |
| [Chat](./http-api/reference/chat) | `/api/v1/chat…` | Sessão | Conversas do Chat de IA (as respostas são transmitidas como `text/event-stream`), memória, a sua própria utilização do chat |
| [Monitorização](./http-api/reference/monitoring) | `/api/v1/monitoring…` | Sessão | Alertas, análise da indexação, qualidade do conhecimento, registos das execuções |
| [As minhas notificações](./http-api/reference/my-notifications) | `/api/v1/account/notifications…` | Sessão | As suas próprias preferências de notificação, Telegram e webhook pessoal |
| [Administração](./http-api/reference/administration) | `/api/v1/admin/settings`, `/users`, `/permissions`, `/audit`, `/source-policy`, `/models`, `/embedding-profiles`, `/project-embeddings`, `/plugins`, `/updates`, `/usage-statistics`, `/oauth-clients` | Sessão de administrador | Definições do sistema, utilizadores e permissões, registo de auditoria, modelos de embedding, plugins, atualizações, estatísticas de utilização, clientes OAuth |
| [Administração do chat](./http-api/reference/chat-administration) | `/api/v1/admin/chat…` | Sessão de administrador | Modelos de chat, transferências, ambiente de execução, definições, análise |
| [Administração da monitorização](./http-api/reference/monitoring-administration) | `/api/v1/admin/monitoring…` | Sessão de administrador | Painel, recursos, análise de pedidos e de MCP, qualidade da pesquisa, pacote de diagnóstico, retenção |
| [Administração das notificações](./http-api/reference/notification-administration) | `/api/v1/admin/notifications…` | Sessão de administrador | Canais, webhooks, entregas |
| [Conectores de base de dados](./http-api/reference/database-connectors) | `/api/v1/admin/database-connectors…` | Sessão de administrador | A ligação PostgreSQL para as bases de dados dos projetos |
| [Base de dados de gestão](./http-api/reference/management-database) | `/api/v1/admin/database…` | Sessão de administrador | A base de dados de utilizadores, definições e projetos |
| [Plugins](./http-api/reference/plugins) | `/api/v1/ui-contributions…` | Leitura, Sessão | Páginas, secções, cartões, elementos da barra superior, definições e temas de plugins: conteúdo, botões e definições |

Os endpoints OAuth 2.1 (`/.well-known/…`, `/connect/authorize`, `/connect/token`, `/connect/revoke`, `/connect/register`) servem clientes
MCP; estão descritos em [MCP remoto por HTTP](../mcp/remote-mcp.md).

## Convenções {#conventions}

- **JSON.** Os pedidos e as respostas são JSON com nomes em `camelCase`; as enumerações são cadeias de caracteres (`"Queued"`, `"keyword"`); as propriedades cujo valor
  é `null` são omitidas das respostas. Envie os corpos com `Content-Type: application/json` (caso contrário, `415`).
- **Outros formatos:** `/api/v1/graph/mermaid` e `/graph/explorer/{view}/mermaid` respondem com `text/plain`, `/reports/summary.html` com HTML,
  `/reports/summary.pdf` com um PDF, os endpoints `*.csv` com CSV e a resposta do chat com `text/event-stream`.
- **Erros** são detalhes de problemas RFC 9457 (`application/problem+json`) em todos os ambientes: consulte [Erros](./errors.md).
- **Sem cache.** As respostas de `/api`, `/mcp` e `/connect` incluem `Cache-Control: no-store`.
- **Autorização por projeto.** A autorização de cada projeto é verificada individualmente e os dados são lidos da respetiva base de dados. Um projeto que não pode ler
  comporta-se como um projeto inexistente (`404`), e uma pesquisa em vários projetos só devolve resultados de projetos com acesso de leitura.
- **Operações demoradas** (indexação, mudanças de base de dados, transferências de modelos) iniciam uma tarefa em segundo plano e respondem com `202 Accepted`; acompanhe a tarefa através
  do respetivo endpoint de estado.
- **Parâmetros repetidos.** Os parâmetros como `project` e `kind` podem ser repetidos (`project=shop&project=erp`), com um máximo de 50 valores cada.

### Paginação {#pagination}

São usados três estilos de paginação. Todos são validados: os valores abaixo do mínimo resultam num `400`, os valores acima do máximo documentado são
**reduzidos** a esse máximo (sem erro).

| Estilo | Parâmetros | Usado por | Resposta |
|---|---|---|---|
| Páginas | `page` (a partir de 1) e `pageSize` | `/search` (10 por página, no máximo o valor da definição do sistema `SearchMaxPageSize`, 50 por predefinição), `/entities` (25, no máximo 100) | `page`, `pageSize`, `totalResults`, `hasMore` (pesquisa); `items`, `hasMore` (entidades) |
| Deslocamento | `offset` (a partir de 0) e `limit` | `/projects/{projectId}/documents` (100, no máximo 500), `/manage/runs/diagnostics` (100), as listas de execuções e os registos da monitorização | os itens, com `total` quando o endpoint o disponibiliza |
| Linhas | `startLine`, `endLine`, `maxLines` | `/documents/{id}` e `/projects/{projectId}/document` (400 linhas, no máximo 2 000) | `startLine`, `endLine`, `totalLines`, `truncated`, `nextStartLine` |

Todas as predefinições e valores máximos: [Versionamento e limites](./versioning.md#page-sizes).

## Exemplos {#examples}

Os exemplos usam uma chave de API na variável de ambiente `CONTEXTINDEX_KEY` e uma instância local em `http://127.0.0.1:5184`. Crie a
chave em <span class="ci-ui" data-key="NavApiAccess">Acesso à API</span> na interface web (consulte [Acesso à API](../user-guide/api-access.mdx)); o segredo é apresentado
uma vez.

### Pesquisa {#example-search}

```bash
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" \
  "http://127.0.0.1:5184/api/v1/search?q=orders%20cancelled&project=shop-docs&pageSize=5"
```

```powershell
$headers = @{ "X-Api-Key" = $env:CONTEXTINDEX_KEY }
$r = Invoke-RestMethod -Headers $headers "http://127.0.0.1:5184/api/v1/search?q=orders%20cancelled&project=shop-docs&pageSize=5"
$r.results | Select-Object citation, excerpt
```

A resposta (abreviada):

```json
{
  "query": "orders cancelled", "modeRequested": "hybrid", "modeUsed": "keyword", "page": 1, "pageSize": 5,
  "totalResults": 2, "hasMore": false, "projectsSearched": ["shop-docs"],
  "results": [
    { "documentId": 1099511627777, "projectId": "shop-docs", "projectName": "Shop documentation", "storage": "sqlite",
      "source": "docs", "path": "orders.md", "title": "Orders", "kind": "markdown", "headingPath": "Orders > Cancellation",
      "startLine": 5, "endLine": 7, "excerpt": "An order can be cancelled until it is shipped.", "score": 0.6811,
      "matchedBy": "keyword", "citation": "shop-docs/docs/orders.md:5-7", "alsoFoundIn": [] }
  ],
  "relatedEntities": [ { "key": "table:sales.orders", "kind": "table", "name": "orders", "projectId": "shop-docs" } ],
  "warnings": [], "projects": [ { "id": "shop-docs", "name": "Shop documentation", "storage": "sqlite", "status": "searched" } ],
  "failedProjects": [], "partial": false
}
```

- `mode` é `hybrid` (predefinição), `keyword` ou `semantic`. `modeUsed` indica o que foi efetivamente usado: sem um modelo de embedding, a pesquisa
  híbrida recorre à pesquisa por palavras-chave.
- Sem `project`, a pesquisa abrange todos os projetos com acesso de leitura, cada um na respetiva base de dados. Quando não é possível ler a base de dados de um projeto, a
  pesquisa continua a responder: esse projeto é listado em `failedProjects`, a sua entrada em `projects` tem `"status": "failed"` e `partial` é
  `true`.
- Outros filtros: `kind` (tipos de documento, repetível), `branch`, `pathPrefix`, `approvedOnly`, `committedOnly`, `includeLinked`,
  `collapseDuplicates`.
- Enquanto estiver selecionado um plugin reordenador de pesquisa para os projetos, `reranking` indica se reordenou os primeiros resultados
  (`status` `applied`, `fallback` ou `skipped`, com `reranker`, `name`, `candidates`, `durationMs` e `reason`); os resultados reordenados
  incluem `reranked` e `rerankScore`. Consulte [Reordenação](./user-guide/search#reranking).

### Ler um documento {#example-document}

Por identificador (de um resultado de pesquisa) ou por projeto e caminho:

```bash
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" "http://127.0.0.1:5184/api/v1/documents/1099511627777?startLine=1&maxLines=200"
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" "http://127.0.0.1:5184/api/v1/projects/shop-docs/document?path=docs/orders.md"
```

`path` é `<source folder name>/<relative path>` ou apenas o caminho relativo. A resposta contém `document` (metadados), `content` e os
campos de paginação; quando `truncated` é `true`, peça a parte seguinte com `startLine=<nextStartLine>`. `outline=true` devolve a estrutura
do documento.

### Análise de impacto {#example-impact}

```bash
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" "http://127.0.0.1:5184/api/v1/graph/impact?key=table:sales.orders&diagram=true"
```

```powershell
Invoke-RestMethod -Headers $headers "http://127.0.0.1:5184/api/v1/graph/impact?key=table:sales.orders&depth=3"
```

`key` é uma chave de entidade (`table:sales.orders`) ou um nome; encontre chaves com `GET /api/v1/entities?name=orders`. Um nome que corresponda a várias
entidades resulta num `409` com os `candidates` entre os quais escolher (consulte [Erros](./errors.md#ambiguous-entity)). Por predefinição, são usadas relações verificadas e documentadas;
`minimumCertainty=inferred` (ou `includeInferred=true`) acrescenta as inferidas. `diagram=true` acrescenta um diagrama
Mermaid.

### Desencadear a indexação {#example-indexing}

Colocar uma execução de indexação na fila é uma operação de **gestão**: exige permissão de gestão para o projeto, com uma sessão do navegador com sessão iniciada
e o cabeçalho CSRF ou com uma chave de API que tenha o âmbito `write` (uma chave só de leitura recebe `403`). Para indexação sem intervenção, use uma chave assim, o agendamento de indexação do projeto ou a linha de comandos
([contextindex index](../cli/index-command.md)).

Um script pode iniciar sessão da mesma forma que o navegador (uma conta local; não é possível com início de sessão único):

```powershell
$base = "http://127.0.0.1:5184"
$login = Invoke-WebRequest "$base/account/login" -SessionVariable session
$token = ($login.InputFields | Where-Object name -eq "__RequestVerificationToken").value
Invoke-WebRequest "$base/account/login" -WebSession $session -Method Post -Body @{
  "__RequestVerificationToken" = $token; userName = "admin"; password = $env:CONTEXTINDEX_PASSWORD } | Out-Null

$run = Invoke-RestMethod "$base/api/v1/manage/projects/shop-docs/index" -WebSession $session -Method Post `
  -Headers @{ "X-Requested-With" = "ContextIndex" } -ContentType "application/json" -Body '{"fullRebuild": false}'
$run.status   # Queued
```

A resposta é `202 Accepted` com a execução (`id`, `status` `Queued`, `trigger` `Api`). `{"fullRebuild": true}` reconstrói todo o
índice. Acompanhe a execução com `GET /api/v1/indexing/status?projectId=shop-docs` (também com uma chave de API) ou
`GET /api/v1/manage/runs?projectId=shop-docs`.

O cabeçalho `Location` da resposta aponta para `GET /api/v1/monitoring/indexing/runs/{runId}`: o estado da execução, os tempos e o progresso
em tempo real, com uma sessão do navegador ou uma chave com o âmbito `write` (tal como *Repetir ficheiros com falha*). Um projeto criado (`POST /api/v1/manage/projects`) responde com
`Location` `GET /api/v1/manage/projects/{id}`, uma consulta de referência com `GET /api/v1/admin/monitoring/reference-queries/{id}` e um
webhook do sistema com `GET /api/v1/admin/notifications/webhooks/{id}`; todos respondem.

### C# {#example-csharp}

```csharp
using var http = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:5184") };
http.DefaultRequestHeaders.Add("X-Api-Key", Environment.GetEnvironmentVariable("CONTEXTINDEX_KEY"));
var search = await http.GetFromJsonAsync<JsonElement>("/api/v1/search?q=Orders&mode=hybrid&pageSize=5");
foreach (var hit in search.GetProperty("results").EnumerateArray())
    Console.WriteLine($"{hit.GetProperty("citation")}  {hit.GetProperty("excerpt")}");
```

## Páginas relacionadas {#related-pages}

- [Autenticação](./authentication.md), [Erros](./errors.md), [Versionamento e limites](./versioning.md).
- [Acesso à API](../user-guide/api-access.mdx): criar chaves de API na interface web.
- [MCP](../mcp/index.md): o mesmo conhecimento para agentes de programação através do Model Context Protocol.
- [Referência da CLI](../cli/index.md): indexação e pesquisa a partir da linha de comandos.

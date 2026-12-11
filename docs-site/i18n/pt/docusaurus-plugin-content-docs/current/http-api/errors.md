---
title: Erros
description: O formato de detalhes do problema (RFC 9457) de cada erro da HTTP API, os códigos de problema, os erros de validação, a limitação de pedidos, os limites de tamanho e a causa e solução de cada um.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Cada erro de `/api/...` é um objeto de **detalhes do problema** (RFC 9457, anteriormente RFC 7807) com o tipo de conteúdo
`application/problem+json`, em todos os ambientes, incluindo Development. As respostas nunca contêm rastreios de pilha, SQL, detalhes internos
do sistema de ficheiros do servidor, cabeçalhos de pedido ou cookies: os erros inesperados são registados no servidor e recebem uma mensagem genérica como resposta.

## O formato {#the-format}

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Not found",
  "status": 404,
  "detail": "The document was not found or you do not have access to it.",
  "traceId": "00-af04fd4b3ac6e222689bbb080e2995f4-f07eb072d99f86e4-02"
}
```

| Membro | Significado |
|---|---|
| `type` | Uma ligação para o estado HTTP no RFC 9110 (para `429`: RFC 6585, `https://tools.ietf.org/html/rfc6585#section-4`; `about:blank` para um estado sem essa ligação). Descreve o estado, não o problema do ContextIndex. |
| `title` | Um resumo breve e fixo do tipo de problema, por exemplo `Invalid request`, `Forbidden`, `Conflict`; nos restantes casos, a expressão descritiva do estado. |
| `status` | O código de estado HTTP, repetido. |
| `detail` | O que correu exatamente mal, em inglês. Apresente-o ao utilizador. Um problema sem mensagem própria recebe uma frase correspondente ao seu estado, por exemplo <span class="ci-msg">The request conflicts with the current state of the resource.</span> |
| `traceId` | O identificador de rastreio W3C do pedido. Indique-o ao comunicar um problema: a entrada do pedido no registo do servidor contém o mesmo identificador. |
| `errors` | Apenas nos problemas de validação: um objeto com uma entrada por campo inválido, cada uma com uma lista de mensagens. |
| `code` | Apenas nos problemas que um cliente deve tratar no código: um identificador estável, consulte [Códigos de problema](#problem-codes). |
| Outros membros | Alguns problemas acrescentam dados: `candidates`, `reasons`, `role`, `fix`, `fallbackProvider`, `projectId`, `releasesUrl`. |

Cada problema escrito pelo servidor tem `type`, `title`, `status` e `detail`, mais `traceId`: o servidor preenche os membros em falta
antes de enviar o problema. Escreva os clientes com base em `status` e, quando existir, `code`. `title` e `detail` destinam-se às pessoas: `detail` pode mudar entre versões.

:::note[Mensagens em inglês]

As mensagens de erro da API e do MCP estão em inglês em todos os idiomas da interface e para qualquer `Accept-Language`. A interface web apresenta as mesmas mensagens
dos serviços traduzidas.

:::

## Erros de validação (400) {#validation-errors}

Os parâmetros são validados antes da execução do endpoint. Um problema de validação identifica cada campo inválido em `errors`, e `detail` repete o
primeiro como `field: message`:

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Invalid request", "status": 400,
  "detail": "mode: 'fuzzy' is not allowed. Allowed values: hybrid, keyword, semantic.",
  "errors": { "mode": ["'fuzzy' is not allowed. Allowed values: hybrid, keyword, semantic."] },
  "traceId": "00-…"
}
```

| Mensagem (em `errors`) | Causa | Solução |
|---|---|---|
| A mensagem do próprio parâmetro, por exemplo <span class="ci-msg">The search text is required.</span> (`q`); caso contrário, <span class="ci-msg">This parameter is required.</span> | Um parâmetro obrigatório está em falta ou vazio (`q`, `key`, `path`, `repository`, …) | Envie o parâmetro. |
| <span class="ci-msg">'\{value}' is not allowed. Allowed values: \{list}.</span> | Um valor fora de um conjunto fechado (`mode`, `direction`, `minimumCertainty`, `storage`, `format`, `range`, `groupBy`, …), comparado sem distinguir maiúsculas de minúsculas | Utilize um dos valores indicados. |
| <span class="ci-msg">Must be at least \{n}.</span> | Um número inferior ao mínimo (`page=0`, `offset=-1`, `pageSize=0`) | Utilize um número igual ou superior ao mínimo. Os valores **acima** de um máximo não são um erro: são reduzidos ao limite. |
| <span class="ci-msg">At most \{n} characters are allowed.</span> | Um texto que ultrapassa o comprimento máximo (por exemplo, `q` com mais de 1 000 caracteres) | Encurte o texto. |
| <span class="ci-msg">'\{value}' is not valid here: expected \{what}.</span> | Um valor que não pode ser interpretado como o tipo do parâmetro: `page=abc` (<span class="ci-msg">expected a whole number</span>), `sourceId=not-a-guid` (<span class="ci-msg">expected a GUID such as 3f9c2a7e-5b1d-4c8e-9a6f-2d7b8e1c4a90</span>), uma data (<span class="ci-msg">expected a date and time such as 2026-11-22T08:30:00Z</span>), `true`/`false` | Envie o valor no formato esperado. Para conjuntos fechados, a mensagem indica os valores permitidos. |

Um `400` diferente, sem `errors`, com o título `Invalid request`:

| Detalhe | Causa | Solução |
|---|---|---|
| <span class="ci-msg">At most 50 values are allowed for '\{name}'.</span> | Um parâmetro repetido (`project`, `kind`, `relationKind`, …) foi enviado mais de 50 vezes | Envie no máximo 50 valores ou omita o filtro para utilizar todos. |

### Corpos dos pedidos {#request-bodies}

| Estado | Mensagem | Causa | Solução |
|---|---|---|---|
| 400 | <span class="ci-msg">body: The request body is not valid JSON (line 1, position 14).</span> | Erro de sintaxe JSON; a posição indica onde se encontra | Corrija o JSON. |
| 400 | <span class="ci-msg">expiresInDays: Expected a whole number (line 1, position 32).</span> | Um valor de tipo incorreto; o campo é identificado (campos aninhados como `options.temperature`, elementos de listas como `folders[0].path`). O tipo esperado é um dos seguintes: um número inteiro, um número, verdadeiro ou falso, um valor de texto (cadeia de caracteres JSON), um GUID, uma data e hora, uma lista (array JSON), um objeto ou uma enumeração (<span class="ci-msg">one of: …</span>). | Envie o valor com o tipo JSON correto. |
| 400 | <span class="ci-msg">This property is required.</span> (por propriedade em falta) | Faltam propriedades obrigatórias no corpo | Adicione-as. |
| 400 | <span class="ci-msg">body: A JSON request body is required.</span> | O endpoint precisa de um corpo e não foi enviado nenhum | Envie um corpo JSON (`{}` quando tudo for opcional). |
| 415 | <span class="ci-msg">Send the request body as JSON with the header Content-Type: application/json.</span> (título `Unsupported media type`) | O corpo foi enviado com outro tipo de conteúdo | Defina `Content-Type: application/json`. |

### Regras verificadas pelos serviços {#service-validation}

As regras que dependem de mais de um valor ou de dados armazenados (uma pasta de projeto fora das raízes permitidas, um perfil de embedding desconhecido,
definições de sistema inválidas, um nome de chave de API) são verificadas pelo serviço. Produzem um `400` com o título `Validation failed` e `errors`
com entradas identificadas pela propriedade, por exemplo `Folders[docs].Path` para uma pasta de um projeto ou `SearchDefaultPageSize` para uma definição de sistema. Uma regra
entre dois valores é comunicada no valor que a viola. Tal como nos outros problemas de validação, `detail` repete o primeiro erro como
`field: message`; `errors` contém todos os erros.

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Validation failed", "status": 400,
  "detail": "Folders[docs].Path: An absolute folder path is required.",
  "errors": { "Folders[docs].Path": ["An absolute folder path is required."] },
  "traceId": "00-…"
}
```

Uma regra de serviço que identifica um parâmetro de consulta (por exemplo <span class="ci-msg">'from' must be before 'to'.</span>) é um problema de validação
desse parâmetro (título `Invalid request`).

## Autenticação e autorização {#authentication-and-authorization}

| Estado | Título | Detalhe | Causa | Solução |
|---|---|---|---|---|
| 401 | `Unauthorized` | <span class="ci-msg">Authentication is required: sign in to the web UI (browser session) or send an API key as 'Authorization: Bearer cix_...'.</span> | Nenhuma credencial, uma chave de API desconhecida, expirada ou revogada, o proprietário da chave está desativado ou um token OAuth inválido | Envie uma chave válida; crie uma nova se tiver expirado. |
| 403 | `Forbidden` | <span class="ci-msg">You are authenticated but not allowed to do this: the endpoint needs another role or project permission, an API key with the write or admin scope (beyond knowledge reads), or a browser session.</span> | Uma chave de API sem o âmbito necessário, ou um token OAuth, num endpoint de gestão, chat, monitorização ou administração, ou uma função em falta | Utilize uma chave com o [âmbito](./authentication.md#key-scopes) necessário ou uma sessão de navegador com a função necessária, consulte [Quem pode chamar cada endpoint](./authentication.md#who-may-call-what). |
| 403 | `Forbidden` | <span class="ci-msg" data-key="AdministratorRequired">É necessária permissão de administrador.</span> | Um endpoint de administração chamado por alguém que não é administrador (verificado novamente na base de dados em cada pedido) | Peça a um administrador. |
| 403 | `Forbidden` | <span class="ci-msg" data-key="CannotManageProject">Não pode gerir este projeto.</span> ou <span class="ci-msg">You cannot manage project '\{0}'.</span> | Alterar, indexar ou cancelar execuções de um projeto sem a permissão de gestão | Peça a permissão Gerir no projeto. |
| 403 | `Forbidden` | <span class="ci-msg" data-key="Svc_ProjectCreateAdminOnly">Só os administradores podem criar projetos.</span> | Criar um projeto sem a função de administrador | Peça a um administrador. |
| 403 | `CSRF check failed` | <span class="ci-msg">Missing X-Requested-With: ContextIndex header.</span> | Um pedido que altera o estado, com o cookie de sessão mas sem o cabeçalho CSRF | Adicione `X-Requested-With: ContextIndex`, consulte [o cabeçalho CSRF](./authentication.md#the-csrf-header). |

Outras mensagens `403` vêm dos serviços, por exemplo as mensagens de chave de API em [Autenticação](./authentication.md#creating-a-key).

## Não encontrado e método não permitido {#not-found}

| Estado | Detalhe | Causa | Solução |
|---|---|---|---|
| 404 | <span class="ci-msg">No API endpoint matches \{METHOD} \{path}. See /api/docs for the available endpoints.</span> | O caminho não existe (um erro de escrita, a ausência de `/v1` ou um endpoint de outra versão) | Verifique o caminho em `/api/docs`. |
| 404 | <span class="ci-msg">The resource does not exist or is not accessible.</span>, ou uma mensagem específica como <span class="ci-msg" data-key="DocumentNotFound">O documento não foi encontrado ou não tem acesso ao mesmo.</span>, <span class="ci-msg">Project '\{id}' was not found.</span>, <span class="ci-msg">No indexed entity matches '\{key}'.</span> | O objeto não existe, **ou** não tem permissão para o ler (os dois casos são deliberadamente indistinguíveis) | Verifique o identificador ou a chave; peça acesso de leitura ao projeto. Os identificadores dos documentos mudam quando um projeto passa para outra base de dados. |
| 405 | <span class="ci-msg">\{METHOD} is not supported by \{path}. Allowed: \{methods}.</span> (título `Method not allowed`) | Método HTTP incorreto | Utilize um dos métodos permitidos. |
| 405 | <span class="ci-msg">\{METHOD} is not supported: this MCP endpoint uses Streamable HTTP without sessions (no Mcp-Session-Id), so there is no server-initiated stream to open and no session to terminate. Send JSON-RPC messages with POST.</span> (título `Method not allowed`, cabeçalho `Allow: POST`) | `GET /mcp` ou `DELETE /mcp` (consulte [MCP](../mcp/index.md#protocol-versions)) | Envie mensagens JSON-RPC com `POST`. |

## Conflitos (409) {#conflicts}

Um `409` significa que o pedido é válido, mas o estado atual não o permite. A maioria tem o título `Conflict` e um `detail` que indica o que
fazer, por exemplo <span class="ci-msg" data-key="RunNotPausable">A execução não está em curso nem em fila.</span>, <span class="ci-msg" data-key="Svc_UpdateDownloadRunning">Já está em curso uma transferência.</span>,
<span class="ci-msg">No download is running.</span>, <span class="ci-msg" data-key="AlertsDisabledByConfiguration">Os alertas estão desativados pela configuração.</span>, um modelo que está
a responder, um perfil de ligação existente
(<span class="ci-msg">A postgresql connection profile already exists. Edit or replace it; a second profile is not allowed.</span>) ou um
servidor que ainda é utilizado por projetos. Aguarde ou altere primeiro o estado, conforme indicado na mensagem.

### Entidade ambígua {#ambiguous-entity}

`title`: `Ambiguous entity`. Um nome fornecido como `key` ou `focus` (rastreio do grafo, impacto, detalhes da entidade, explorador) corresponde a várias entidades.
O problema inclui `candidates`, as entidades correspondentes com as respetivas chaves:

```json
{ "title": "Ambiguous entity", "status": 409, "detail": "…", "candidates": [ { "key": "table:sales.orders", "…": "…" }, { "key": "class:Shop.Orders", "…": "…" } ] }
```

Repita o pedido com a `key` completa do candidato pretendido.

## Códigos de problema {#problem-codes}

Os problemas aos quais um cliente deve reagir no código incluem um `code`. Esta é a lista completa:

| Código | Estado | Título | Onde | Significado e membros adicionais | Solução |
|---|---|---|---|---|---|
| `storage-unavailable` | 409 | `Project database unavailable` | `POST /api/v1/manage/projects` | A base de dados escolhida (PostgreSQL) não consegue aprovisionar a base de dados do novo projeto. Nada foi criado. `reasons`: os motivos; `fallbackProvider`: `"sqlite"` quando é possível utilizar SQLite em alternativa. | Corrija a ligação PostgreSQL ([Ligações de base de dados](../administration/database-connections.mdx)) ou repita com `storage=sqlite&fallbackConfirmed=true&fallbackReason=…` para criar o projeto em SQLite (com registo de auditoria). |
| `project-database-unavailable` | 503 | `Project database unavailable` | Qualquer endpoint que precise da base de dados de um projeto | Não é possível aceder à base de dados do projeto neste momento. `projectId`: o projeto. | Verifique o servidor de base de dados e a base de dados do projeto em [Base de dados](../administration/database.mdx); tente novamente. Uma pesquisa federada não falha: indica o projeto em `failedProjects`. |
| `create-database-privilege-missing` | 409 | `Database creation privilege missing` | Guardar um perfil de ligação PostgreSQL, definir PostgreSQL como predefinição para novos projetos, selecionar uma base de dados de gestão PostgreSQL | A função PostgreSQL não pode criar bases de dados (CREATEDB), uma permissão necessária para cada base de dados de projeto. `role`: a função; `fix`: a instrução a executar, por exemplo `ALTER ROLE "contextindex" CREATEDB;`; `reasons`: os problemas que impedem a operação. O detalhe apresenta <span class="ci-msg">'\{role}' cannot create databases. Each project can get its own PostgreSQL database, so this role needs CREATEDB. Grant it with: ALTER ROLE "\{role}" CREATEDB;</span> após <span class="ci-msg">The PostgreSQL connection was not saved.</span> ou <span class="ci-msg">PostgreSQL cannot be the default for new projects.</span> | Um administrador de base de dados executa a instrução `fix`; depois, repita a operação. Consulte [O pgvector não está disponível](../troubleshooting/pgvector-not-available) para preparar o servidor. |
| `plugin-install-unavailable` | 409 | `Plugin installation not available` | `POST /api/v1/admin/plugins/packages` | <span class="ci-msg">Installing plugin packages is turned off on this server (ContextIndex:Plugins:PackageInstallAvailable).</span> `releasesUrl`: a página de versões, exceto se as ligações de apoio estiverem desativadas. | Um administrador desativou a instalação; volte a ativá-la com `ContextIndex:Plugins:PackageInstallAvailable = true` ([Plugins](../administration/plugins.mdx#installing-a-plugin)). |
| `usage-statistics-disabled` | 409 | `Usage statistics cannot be sent` | `POST /api/v1/admin/usage-statistics/send` | <span class="ci-msg">Usage statistics are turned off.</span> | Ative primeiro as estatísticas de utilização ou não as envie. |
| `usage-statistics-no-endpoint` | 409 | `Usage statistics cannot be sent` | `POST /api/v1/admin/usage-statistics/send` | <span class="ci-msg">No usage statistics receiver is configured (ContextIndex:UsageStatistics:Endpoint).</span> | Configure o recetor, consulte [Referência de configuração](../administration/configuration-reference.mdx). |

### Códigos de erro no fluxo do chat {#chat-stream-codes}

A resposta do chat (`POST /api/v1/chat/conversations/{id}/messages`) é transmitida como `text/event-stream`. Os erros **antes** do início do fluxo
(uma pergunta vazia, uma conversa desconhecida, o chat desativado, um modelo indisponível, uma resposta já em curso) são
respostas de problema normais (`400`, `404`, `409`). Os erros **durante** a resposta chegam como um evento `error` com um `code`:

| Código | Significado |
|---|---|
| `busy` | Há demasiadas respostas em curso ou em espera. |
| `timeout` | A resposta demorou demasiado tempo. |
| `model-unavailable` | O modelo da conversa não pode ser utilizado. |
| `model-not-loaded` | O modelo não está carregado e o carregamento automático está desativado. |
| `model-no-room` | Não há capacidade para o modelo: limite de memória ou número de modelos carregados. |
| `model-load-failed` | O carregamento do modelo falhou (com o motivo). |
| `model-ejected` | Um administrador descarregou o modelo da memória. |
| `failed` | Qualquer outro erro (a mensagem é genérica; os detalhes estão no registo do servidor). |

Para `model-not-loaded`, `model-no-room` e `model-load-failed`, o evento também indica `alternatives`: modelos que podem responder agora. Consulte
[Chat de IA](../user-guide/ai-chat.mdx).

## Demasiado grande (413) {#too-large}

| Detalhe | Onde | Solução |
|---|---|---|
| <span class="ci-msg">The request body must not exceed 16384 bytes.</span> (título `Request too large`) | Administração de plugins (`/api/v1/admin/plugins`, corpos JSON) | Envie um corpo mais pequeno. |
| <span class="ci-msg">The request body must not exceed 64 KB.</span> | Ficheiros de licença de plugins (`PUT /api/v1/admin/plugins/licenses/{pluginId}`) | Verifique se está a carregar o ficheiro de licença. |
| <span class="ci-msg">The package must not exceed \{n} MB.</span> | Pacotes de plugins (`ContextIndex:Plugins:MaxPackageSizeMegabytes`, predefinição 64) | Utilize um pacote mais pequeno ou aumente o limite. |
| <span class="ci-msg">The request body is too large.</span> (título `Payload too large`) | Qualquer outro endpoint, acima do limite geral de tamanho dos pedidos do servidor | Envie menos dados por pedido. |

Todos os limites: [Versionamento e limites](./versioning.md#request-size-limits).

## Demasiados pedidos (429) {#too-many-requests}

```text
HTTP/1.1 429 Too Many Requests
Retry-After: 60
Content-Type: application/problem+json

{"type":"https://tools.ietf.org/html/rfc6585#section-4","title":"Too many requests","status":429,"detail":"Too many requests. Wait before retrying.","traceId":"00-…"}
```

O cliente esgotou o seu limite de pedidos. `Retry-After` é o número de segundos a aguardar. Aguarde esse tempo e tente novamente; não repita os pedidos em ciclo.
Os clientes da API, do MCP e do OAuth recebem este corpo de problema; um formulário de início de sessão rejeitado apresenta a página de erro. Os limites e como os alterar:
[Limites de pedidos](./versioning.md#rate-limits).

## Erros do servidor (500, 503) {#server-errors}

| Estado | Detalhe | Causa | Solução |
|---|---|---|---|
| 500 | <span class="ci-msg">The request could not be completed. The error has been logged.</span> (título `Unexpected error`) | Um erro inesperado no servidor. Os detalhes encontram-se apenas no registo do servidor. | Tente novamente uma vez. Se o erro se repetir, procure o `traceId` no registo do servidor ou no pacote de [Diagnóstico](../administration/diagnostics.mdx) e comunique o problema. |
| 503 | consulte `project-database-unavailable` | Não é possível aceder à base de dados de um projeto | Consulte [Códigos de problema](#problem-codes). |

## Erros fora do formato de problema {#other-errors}

- **`400 Bad Request` para um nome de anfitrião desconhecido.** No modo Local, o servidor só responde a pedidos dirigidos a `localhost`, `127.0.0.1`
  ou `[::1]` (proteção contra DNS rebinding). Um pedido para outro nome (por exemplo, o nome da máquina) recebe um simples `400`. Configure
  `AllowedHosts` com os nomes que utiliza ou utilize o modo Central: consulte [Modos de implementação](../administration/deployment-modes.mdx).
- **Os endpoints OAuth** (`/connect/token`, `/connect/authorize`) respondem com respostas de erro OAuth (`error`, `error_description`), conforme
  exigido pelas especificações OAuth.

## Páginas relacionadas {#related-pages}

- [HTTP API](./index.md), [Autenticação](./authentication.md), [Versionamento e limites](./versioning.md).
- [Diagnóstico](../administration/diagnostics.mdx): o pacote de diagnóstico para comunicar problemas.

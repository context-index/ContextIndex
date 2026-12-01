---
title: Versionamento e limites
description: A versão da API e as regras de compatibilidade, os limites de pedidos e a respetiva configuração, os tamanhos de página, os limites de tamanho dos pedidos e as operações de longa duração.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

## Versões {#versions}

A versão da API faz parte do caminho: **`/api/v1`**. É a única versão; o documento OpenAPI é `/openapi/v1.json`.

A API é versionada em conjunto com o produto. O ContextIndex segue o [Versionamento Semântico](https://semver.org): uma única versão descreve
todo o produto, e a interface web, a HTTP API, ambos os transportes MCP, a CLI e a imagem de contentor de uma compilação têm a mesma
versão. `GET /api/v1/health` (anónimo) indica a versão que um servidor está a executar:

```json
{ "status": "ok", "product": "ContextIndex", "version": "0.9.0-beta.1" }
```

| Versão | O que pode alterar na API |
|---|---|
| **MAJOR** (`2.0.0`) | Alterações incompatíveis na HTTP API, nas ferramentas MCP, na configuração ou na API de plugins |
| **MINOR** (`1.3.0`) | Novas funcionalidades: novos endpoints, novos parâmetros opcionais, novas propriedades das respostas |
| **PATCH** (`1.2.4`) | Apenas correções |

:::warning[Beta pública: versões 0.x]

Enquanto a versão principal for `0` (`0.9.0`, `0.10.0`, …), o ContextIndex está em beta pública: continuam a ser possíveis alterações incompatíveis numa versão MINOR.
Estas são assinaladas no CHANGELOG (na aplicação: <span class="ci-ui" data-key="ChatOriginReleaseNotes">Notas de versão</span>). As regras acima aplicam-se a partir da versão
`1.0.0`.

:::

O ContextIndex não envia cabeçalhos de descontinuação nem de fim de disponibilidade. Para manter a compatibilidade:

- leia as notas de versão antes de uma atualização e verifique a versão com `/api/v1/health`;
- gere os clientes a partir do `/openapi/v1.json` da versão que executa (é gerado a partir do código dessa versão);
- ignore as propriedades das respostas que o seu cliente não conhece: podem surgir novas propriedades nas versões MINOR, e as propriedades cujo valor é
  `null` são omitidas das respostas.

## Limites de pedidos {#rate-limits}

Os limites de pedidos protegem o servidor de scripts descontrolados e de tentativas de adivinhar palavras-passe e tokens. Um pedido rejeitado recebe `429` com
`Retry-After` (segundos) e, para quem faz chamadas à API, ao MCP e ao OAuth, uma [resposta de problema](./errors.md#too-many-requests).

| Política | Aplica-se a | Partição | Predefinição | Configuração (`ContextIndex:RateLimiting:…`) |
|---|---|---|---|---|
| API | Todos os endpoints `/api/v1`, exceto `/health` e a administração de plugins; o endpoint MCP `/mcp` | Chave de API; na sua ausência, utilizador; na ausência de ambos, endereço do cliente | Balde de tokens: comporta **240** pedidos (`ApiBurst`, por predefinição um minuto inteiro), reabastecido com **240** tokens por minuto (`ApiRequestsPerMinute`), sem nunca ultrapassar a capacidade do balde; até **20** pedidos adicionais aguardam numa fila (`ApiQueueLimit`) | `ApiRequestsPerMinute` (predefinição: `ContextIndex:RemoteMcp:RequestsPerMinute`, que é `240`), `ApiBurst` (predefinição: igual a `ApiRequestsPerMinute`; um valor explícito tem precedência), `ApiQueueLimit` (`20`) |
| Administração de plugins | `/api/v1/admin/plugins…` | Chave de API; na sua ausência, utilizador; na ausência de ambos, endereço do cliente | **30** pedidos por minuto (janela fixa, sem fila) | `PluginAdminRequestsPerMinute` |
| Início de sessão | O formulário de início de sessão, a configuração inicial, o registo dinâmico de clientes (`/connect/register`) | Endereço do cliente | **10** tentativas por **5 minutos** (janela fixa) | `AuthPermitLimit`, `AuthWindow` (`00:05:00`) |
| OAuth | `/connect/authorize`, `/connect/token`, `/connect/revoke` | Endereço do cliente | **60** pedidos por minuto (janela fixa) | – (fixo) |

- **Partição.** Cada chave de API tem a sua própria quota, independente das outras chaves do seu proprietário e da sessão do proprietário no navegador. Os pedidos
  sem chave são contabilizados por utilizador; os pedidos anónimos, por endereço do cliente. No modo Central, por trás de um proxy inverso, o endereço do cliente
  só é obtido de `X-Forwarded-For` para proxies de confiança (`ContextIndex:TrustedProxies`, `ContextIndex:TrustedNetworks`).
- **Um minuto inteiro de uma só vez.** Por predefinição, quem faz chamadas pode enviar os 240 pedidos de um minuto sem esperar. As versões anteriores definiam a capacidade do balde
  como metade do limite por minuto, pelo que os pedidos eram rejeitados após 120 pedidos; defina `ApiBurst` explicitamente se pretender que as rajadas curtas sejam
  inferiores ao limite por minuto.
- **Os pedidos em fila aguardam.** Quando o balde está vazio, até `ApiQueueLimit` pedidos de quem faz as chamadas aguardam (os mais antigos primeiro) até ao
  próximo reabastecimento, o que pode demorar até um minuto. Os clientes com tempos limite curtos interpretam estes casos como tempos limite excedidos, e não como `429`.
- **Sem limite:** `GET /api/v1/health`, `/openapi/v1.json`, `/api/docs` e as páginas da interface web. As pesquisas, as análises de impacto
  e os relatórios na interface web são executados através da ligação do navegador e têm o seu próprio limite: no máximo 4 em simultâneo por utilizador
  (`InteractiveConcurrency`); as operações adicionais são colocadas em fila e, quando a fila também está cheia, a interface apresenta
  <span class="ci-msg">Too many operations are running for your account. Please wait and try again.</span>
- As **alterações** a estas definições entram em vigor após um reinício.
- Os pedidos rejeitados são contabilizados na análise dos pedidos (`rateLimited`); consulte [Análise da API](../user-guide/api-analytics.mdx).

:::tip[Muitos pedidos de um único script]

Atribua a cada script ou tarefa de CI a sua própria chave de API: recebe a sua própria quota e a análise mostra qual a chave que a utilizou. Leia `Retry-After` e aguarde
o tempo indicado; não tente novamente de imediato. Quando uma única tarefa precisar realmente de mais, aumente `ApiRequestsPerMinute`; `ApiBurst` acompanha esse valor, a menos que o defina explicitamente.

:::

Exemplo de configuração (variáveis de ambiente do anfitrião web):

```bash
ContextIndex__RateLimiting__ApiRequestsPerMinute=600
ContextIndex__RateLimiting__ApiBurst=300      # optional: by default the bucket holds 600, a whole minute
ContextIndex__RateLimiting__ApiQueueLimit=50
```

Todas as chaves de configuração: [Referência de configuração](../administration/configuration-reference.mdx).

## Tamanhos de página {#page-sizes}

Os valores abaixo do mínimo resultam num `400`; os valores acima do máximo são reduzidos ao máximo sem erro.

| Endpoint | Parâmetros | Predefinição | Máximo |
|---|---|---|---|
| `GET /api/v1/search` | `page` (a partir de 1), `pageSize` | 10 por página (definição do sistema `SearchDefaultPageSize`) | 50 (definição do sistema `SearchMaxPageSize`) |
| `GET /api/v1/entities` | `page`, `pageSize` | 25 | 100 |
| `GET /api/v1/documents/{id}`, `GET /api/v1/projects/{projectId}/document` | `startLine`, `endLine`, `maxLines` | 400 linhas | 2 000 linhas |
| `GET /api/v1/projects/{projectId}/documents` | `offset`, `limit` | 100 | 500 |
| `GET /api/v1/projects/{projectId}/hierarchy` | `maxDepth`, `maxNodes` | 6 níveis, 500 secções | – |
| `GET /api/v1/entities/details` | `limit` (relações por direção) | 50 | – |
| `GET /api/v1/graph/trace`, `/graph/impact`, `/graph/mermaid` | `depth`, `maxNodes` | 3 níveis (`GraphDefaultDepth`), 100 nós (`GraphDefaultNodeLimit`) | 8 níveis (`GraphMaxDepth`), 1 000 nós (`GraphMaxNodeLimit`) |
| `GET /api/v1/graph/explorer/…` | `maxNodes`, `maxEdges`, `depth`, `expand` | 1–2 níveis; quatro arestas por nó | os limites do grafo nas definições do sistema; no máximo 40 valores de `expand` |
| `GET /api/v1/indexing/status` | – | as 20 execuções mais recentes | – |
| `GET /api/v1/manage/runs` | `limit` | 50 | – |
| `GET /api/v1/manage/runs/diagnostics` | `offset`, `limit` | 100 | – |
| `GET /api/v1/monitoring/indexing/runs` | `offset`, `limit` | 50 | – |
| `GET /api/v1/monitoring/indexing/runs/{runId}/log` | `offset`, `limit` | 200 | – |
| `GET /api/v1/monitoring/notifications` | `limit` | 100 | – |
| `GET /api/v1/admin/audit` | `limit` | 200 | 2 000 |
| `GET /api/v1/admin/notifications/deliveries` | `limit`, `before` | 100 | – |
| `GET /api/v1/admin/storage/jobs` | `limit` | 50 | – |
| `GET /api/v1/admin/monitoring/resources/live` | `seconds` | 300 | 900 |
| `GET /api/v1/reports/statistics` e os relatórios | `days` | 30 | 3 660 |

As definições do sistema são alteradas em [Definições](../administration/settings.mdx). Os parâmetros de cada endpoint, com as respetivas predefinições e
limites, também estão listados em `/api/docs`.

## Limites de tamanho dos pedidos {#request-size-limits}

| O quê | Limite |
|---|---|
| Parâmetros de consulta repetidos (`project`, `kind`, `relationKind`, …) | 50 valores por parâmetro |
| Texto de pesquisa `q` | 1 000 caracteres |
| Corpos JSON da administração de plugins | 16 384 bytes (16 KB) |
| Ficheiros de licença de plugins | 64 KB |
| Pacotes de plugins (`.cipkg`) | `ContextIndex:Plugins:MaxPackageSizeMegabytes`, predefinição de 64 MB (1–512) |
| Notas de memória do chat | 20 000 caracteres |
| Todos os outros corpos de pedido | O limite predefinido do servidor web (30 000 000 bytes, cerca de 28,6 MB) |

Os pedidos maiores recebem a resposta `413`; consulte [Erros](./errors.md#too-large).

## Operações de longa duração e tempos limite {#long-running-operations}

A API não define um tempo limite próprio para os pedidos. As operações demoradas não mantêm o pedido aberto: iniciam uma tarefa em segundo plano e respondem
com `202 Accepted` e a tarefa, cujo estado deve depois consultar periodicamente.

| Operação | Iniciar | Acompanhar |
|---|---|---|
| Execução de indexação | `POST /api/v1/manage/projects/{id}/index` | `GET /api/v1/indexing/status?projectId=…`, `GET /api/v1/manage/runs` |
| Mover um projeto para outra base de dados | `POST /api/v1/manage/projects/{projectId}/storage/change` | `GET /api/v1/admin/storage/jobs/{id}` (o cabeçalho `Location`) |
| Transferência de um modelo de embedding | `POST /api/v1/admin/models/{id}/download` | `GET /api/v1/admin/models` |
| Transferência de um modelo de chat | `POST /api/v1/admin/chat/downloads` | `GET /api/v1/admin/chat/downloads` |
| Transferência de uma atualização | `POST /api/v1/admin/updates/download` | `GET /api/v1/admin/updates/download` |

Uma resposta do chat é transmitida progressivamente através do pedido aberto (`text/event-stream`); fechar a ligação interrompe a geração e guarda a resposta
parcial como interrompida. As consultas ao grafo são limitadas pelos limites de nós, arestas e profundidade acima, e não pelo tempo; um resultado que tenha atingido um limite indica-o
nas informações sobre a sua completude (`truncated`, `depthLimitReached`).

## Páginas relacionadas {#related-pages}

- [HTTP API](./index.md), [Autenticação](./authentication.md), [Erros](./errors.md).
- [Referência de configuração](../administration/configuration-reference.mdx) e [Definições](../administration/settings.mdx).
- [Análise da API](../user-guide/api-analytics.mdx): pedidos, falhas e chamadas rejeitadas pelo limite de pedidos.

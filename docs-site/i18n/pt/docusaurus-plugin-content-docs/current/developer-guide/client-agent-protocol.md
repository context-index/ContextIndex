---
title: "Protocolo de sincronização do agente cliente"
description: "Como o agente cliente sincroniza pastas para o armazenamento de conteúdo de cada utilizador: sessões, manifestos, conteúdo em falta, pacotes, envios retomáveis, confirmação, assunção por outro dispositivo, quotas e contrapressão, limpeza."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

O agente cliente sincroniza pastas do computador de um colaborador para o respetivo projeto pessoal. O servidor guarda os ficheiros num
**armazenamento de conteúdo**: uma área por utilizador, onde cada ficheiro é guardado uma única vez pelo seu hash SHA-256, e cada confirmação
de uma pasta escreve uma nova **geração** do respetivo manifesto (a lista de caminhos com os seus hashes). A indexação lê a geração
confirmada, nunca o disco do agente.

O protocolo encontra-se em `/api/agent/v1` (constantes em `ClientAgentProtocol`, tipos de dados em `ContextIndex.Core.ClientAgents`). Só lhe
acede uma identidade de dispositivo: o token de dispositivo de um dispositivo inscrito e não revogado cujo proprietário pode utilizar o agente
cliente. As outras credenciais (sessões do navegador com sessão iniciada, chaves de API, tokens OAuth) são recusadas. Os endpoints não fazem
parte do documento OpenAPI público.

## Uma sincronização, passo a passo {#one-sync}

| Passo | Pedido | O que o servidor faz |
|---|---|---|
| 1. Abrir uma sessão | `POST /sources/{sourceId}/sessions` com a geração base e o modo (`full` ou `delta`) | Verifica a política, o dispositivo e a pasta; recusa uma segunda sessão aberta da mesma pasta (`409 session-open`) e uma geração base desatualizada (`409 generation-conflict`). Uma sessão dura 24 horas, prazo renovado a cada pedido. |
| 2. Transmitir o manifesto | `PUT /sessions/{id}/manifest` (completo) ou `PUT /sessions/{id}/changes` (delta): NDJSON comprimido com Brotli | Valida cada entrada (regras de caminhos, hash, limite de tamanho, exclusões como segredos, duplicados, conflitos de maiúsculas e minúsculas e de Unicode, o limite de ficheiros) e responde com as entradas rejeitadas e os hashes que faltam na área do proprietário. |
| 3. Percorrer o conteúdo em falta | `GET /sessions/{id}/missing?page=<cursor>` | 10 000 hashes por página; `nextPage` é nulo na última página. |
| 4. Enviar o conteúdo | `POST /blobs/packs` (ficheiros pequenos) ou um envio retomável (ficheiros grandes) | Verifica cada hash face ao conteúdo antes de o guardar; o conteúdo que não corresponde é comunicado como `invalid` e nunca é guardado. |
| 5. Confirmar | `POST /sessions/{id}/commit` | Recusa enquanto faltar conteúdo (`409 missing-blobs` com a lista), escreve a nova geração e emite `ClientSourceCommitted`, que inicia a indexação. |

Um delta contém linhas `upsert`, `delete` e `rename` relativas à geração base; um manifesto completo substitui-a. Só são verificados os
hashes que a geração base não referencia, pelo que um ficheiro inalterado nunca volta a ser transferido. `DELETE /sessions/{id}` cancela uma sessão.

### Pacotes e envios retomáveis {#packs-and-uploads}

Um pacote é um fluxo de tramas comprimido com Brotli: 32 bytes de hash, um comprimento de 8 bytes em big-endian e o conteúdo. Um pacote está
limitado a 32 MB após a descompressão, pelo que uma bomba de descompressão termina com `413 too-large`. Os ficheiros a partir de 8 MB usam um
envio retomável: `POST /blobs/uploads` com o hash e o tamanho inicia-o (o mesmo hash volta a encontrar o mesmo envio), `PUT /blobs/uploads/{id}/parts/{n}`
envia a parte `n` (8 MB, numeradas a partir de 0, sendo a última mais curta), `GET /blobs/uploads/{id}` lista as partes já recebidas e
`POST /blobs/uploads/{id}/complete` monta e verifica o ficheiro. Após uma interrupção, o agente pergunta que partes já lá estão e envia
as restantes.

## Isolamento {#isolation}

Cada utilizador tem a sua própria área, cujo nome é um HMAC do id do utilizador com um segredo do armazenamento (`v1/owner-key`), pelo que nem o
nome nem o id do utilizador aparecem no disco. Todas as consultas incidem sobre a área do próprio chamador: nunca se revela se outro utilizador
tem determinado conteúdo (não há oráculo de hashes), pelo que o mesmo ficheiro de dois utilizadores é enviado e guardado duas vezes. Uma sessão,
um envio ou uma pasta de outro utilizador responde com `404`. Coloque o armazenamento num volume encriptado; contém o mesmo código-fonte que os índices.

## Um dispositivo por pasta {#takeover}

Uma pasta é sincronizada por um único dispositivo de cada vez. Outro dispositivo do mesmo proprietário recebe `409 source-taken-over` até chamar
`POST /sources/{sourceId}/takeover`: a partir daí passa a ser ele a sincronizar a pasta, a sessão aberta do dispositivo anterior é cancelada e o
dispositivo anterior passa a receber `409 source-taken-over`. A assunção da pasta é auditada como `agent.source-taken-over`.

## Quotas e contrapressão {#quotas-and-backpressure}

| Resposta | Quando |
|---|---|
| `507 quota-exceeded` | O conteúdo em falta de uma sessão (ou de um envio) excederia a quota do proprietário (bytes sem compressão; a quota da política, 5 GB por predefinição, ou um valor específico do utilizador). A sessão é cancelada e a pasta fica marcada como `quota-exceeded` até que uma sincronização volte a caber. |
| `507 insufficient-storage` | Guardar o conteúdo deixaria menos de `ContextIndex:ClientAgents:MinimumFreeSpaceMb` livres no volume do armazenamento. |
| `503 server-busy` | Uma nova sessão quando o volume já está abaixo dessa reserva (com `Retry-After`). |
| `429 server-busy` | Mais de `ContextIndex:ClientAgents:MaxConcurrentUploads` envios em simultâneo (com `Retry-After`). |
| `413 too-large` | Um pedido ou um ficheiro acima do respetivo limite (o tamanho máximo de ficheiro da política, 50 MB por predefinição). |

Cada recusa é uma resposta no formato de detalhes de problemas com um `code` (`ClientAgentErrorCodes`) e, quando útil, `missing` e `Retry-After`.

## Auditoria e utilização {#audit-and-usage}

Cada sessão é auditada com totais, nunca com caminhos: `agent.sync-started`, `agent.sync-committed` (geração, ficheiros, bytes, ficheiros
adicionados, alterados, eliminados e renomeados, bytes enviados), `agent.sync-rejected` e `agent.sync-aborted`. A transferência de conteúdo
dentro de uma sessão (manifestos, pacotes, partes) não é auditada individualmente. A utilização é contabilizada como `agent.sync.full`,
`agent.sync.delta`, `agent.sync.conflict`, `agent.sync.rejected.quota`, `agent.sync.rejected.policy` e `agent.source.taken-over`.

## Limpeza {#cleanup}

A manutenção noturna faz expirar as sessões sem atividade há um dia (libertando o espaço que tinham reservado) e limpa cada área: dados de
preparação e envios por terminar com mais de um dia, gerações anteriores à atual, salvo se uma execução de indexação ainda as estiver a ler, e
conteúdo que já nenhum manifesto usa, assim que tiver mais de 48 horas. Quando o manifesto atual ou conteúdo por ele referenciado está em falta
(por exemplo, após o restauro de uma cópia de segurança mais antiga), a pasta é marcada como `resync-required` e a próxima sincronização
completa do agente envia o que falta. Eliminar um projeto pessoal remove os manifestos das suas pastas e o conteúdo que só elas usavam. A
limpeza é auditada como `agent.blobs-collected`.

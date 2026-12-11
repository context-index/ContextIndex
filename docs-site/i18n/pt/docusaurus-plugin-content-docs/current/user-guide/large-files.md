---
title: Ficheiros grandes
description: "Como o ContextIndex indexa ficheiros de centenas de megabytes: o tamanho máximo do ficheiro (servidor, projeto, pasta), a leitura como fluxo e a divisão em fragmentos pela estrutura, o JSON Pointer, o limite de embedding por ficheiro e a forma como os ficheiros ignorados são indicados."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

import Screenshot from '@site/src/components/Screenshot';

# Ficheiros grandes

Um projeto pode conter um manual de 200 MB, um ficheiro de provas exportado de 45 MB em JSON, código gerado ou ficheiros de dados. O
ContextIndex indexa-os: são pesquisáveis no início, no meio e no fim, legíveis por intervalo de linhas, e os valores JSON são endereçáveis
por JSON Pointer. Nada é ignorado em silêncio.

## O tamanho máximo do ficheiro {#the-maximum-file-size}

Por predefinição, são indexados ficheiros até **256 MB**. O limite tem três níveis; prevalece o mais específico:

| Nível | Onde | Predefinição | Intervalo |
|---|---|---|---|
| Servidor | Administração → Definições → <span class="ci-ui" data-key="MaxFileSizeKb">Tamanho máximo do ficheiro (KB)</span> | 262144 KB (256 MB) | De 1 KB a 4 GB |
| Projeto | Página do projeto → *Desempenho da indexação* → <span class="ci-ui" data-key="LargeFilesTitle">Ficheiros grandes</span> | vazio: a predefinição do servidor | De 1 KB a 4 GB |
| Pasta | O <span class="ci-ui" data-key="MaxFileSizeKb">Tamanho máximo do ficheiro (KB)</span> da pasta | 0: o limite do projeto ou do servidor | 0, ou de 1 KB a 4 GB |

Porquê 256 MB: abrange com folga manuais grandes, provas exportadas e ficheiros de dados gerados, enquanto um despejo acidental de
gigabytes (uma exportação de base de dados, um arquivo de registos) fica fora do índice até alguém aumentar o limite para ele. A leitura
como fluxo mantém a memória limitada, pelo que um limite grande custa tempo e espaço em disco, não memória. O máximo de 4 GB é o que uma
base de dados de projeto ainda comporta com folga.

Acima de **50 MB**, as definições mostram um aviso: os ficheiros muito grandes demoram mais a indexar, precisam de mais espaço em disco
(cerca de 2,5 vezes o respetivo texto) e produzem muitos mais fragmentos para embedding.

Linha de comandos e API: `contextindex projects file-size-limit <project> <size|inherit> [--folder <name>]` (por exemplo `512MB`),
`contextindex projects update <project> --max-file-size 1GB`, `contextindex projects folders update <project> <folder> --max-file-size inherit`;
`PUT /api/v1/manage/projects/{id}/file-size-limit`. Cada alteração fica registada na auditoria com o valor antigo e o novo
(`project.file-size-limit-changed`, `project.updated`, `settings.updated`).

Atualização: as pastas que ainda tinham a predefinição anterior de 2048 KB nunca escolheram um limite; após a atualização, herdam os novos
limites. As definições de servidor que ainda tinham 2048 KB passam a 256 MB. Um limite que alguém escolheu é mantido.

## Como os ficheiros grandes são indexados {#how-large-files-are-indexed}

Os ficheiros até 16 MB são lidos por inteiro e analisados por todos os analisadores, como antes. Os ficheiros acima de 16 MB são lidos como
**fluxo**: o ContextIndex nunca mantém o ficheiro inteiro em memória. Medido em SQLite (pico do conjunto de trabalho de todo o processo de
indexação, incluindo a cache da base de dados): de 230 a 380 MB para um manual de 50 MB, de 180 a 230 MB para um ficheiro JSON de 45 MB e
cerca de 410 MB para um manual de 200 MB; ler por inteiro os ficheiros de 50 MB e 45 MB exigiu 830 e 730 MB. O texto é dividido em
fragmentos segundo a estrutura do respetivo formato:

| Formato | Os fragmentos terminam em |
|---|---|
| Markdown | títulos (fora de blocos de código); o caminho de títulos é a sequência de títulos, cada título é uma secção |
| JSON | valores: elementos de matrizes grandes, membros de objetos grandes; o caminho de títulos é o JSON Pointer (`/cases/12 … /cases/14`) |
| YAML | documentos (`---`) e chaves de primeiro e segundo nível |
| XML | os elementos filhos da raiz (XML indentado) |
| CSV, TSV | linhas; a linha de cabeçalho é o caminho de títulos de cada fragmento |
| Código-fonte | declarações de nível superior (classes, funções); não são extraídos símbolos de ficheiros acima de 16 MB (indicado) |
| Texto, registos | parágrafos e registos de log que começam com um carimbo de data/hora |

Os fragmentos são partes exatas e contíguas do ficheiro, pelo que o texto de um ficheiro lido como fluxo só é guardado nos respetivos
fragmentos e qualquer intervalo de linhas é reconstruído a partir deles (`get_document`, a página do documento). Uma linha mais longa do
que o tamanho máximo de um fragmento (JSON minificado) é dividida. Os ficheiros binários e gerados são reconhecidos pelos primeiros bytes,
nunca pelo tamanho.

## JSON {#json}

Os ficheiros JSON de qualquer tamanho são analisados pelo mesmo analisador de fluxo (sem limite no número de chaves): os valores dos três
primeiros níveis tornam-se **entidades de valor JSON** (tipo `json_value`) com o respetivo JSON Pointer, tipo, intervalo de linhas,
tamanho, número de filhos e um hash do valor que ignora a formatação (valores iguais em ficheiros diferentes têm o mesmo hash). São
registados no máximo 10 000 por ficheiro, metade em cada nível mais profundo, pelo que os registos de uma matriz grande vêm antes dos
respetivos campos; todos os valores continuam pesquisáveis e legíveis.

Para ler um valor sem o ficheiro inteiro, os agentes chamam a ferramenta MCP só de leitura `get_json_value` com um pointer como
`/cases/12/result`; a API tem `GET /api/v1/documents/{id}/json?pointer=…` e `GET /api/v1/projects/{projectId}/document/json?path=…&pointer=…`,
a linha de comandos `contextindex documents json <id> <pointer>`. A resposta contém o texto JSON do valor (cortado a 20 000 caracteres por
predefinição), o tipo, as linhas, o tamanho, o hash e os pointers dos primeiros membros ou elementos.

## Custo dos embeddings {#embedding-cost}

Um manual de 200 MB tem cerca de 120 000 fragmentos. Os fragmentos de um ficheiro para além do **Limite de embedding por ficheiro
(fragmentos)** (Administração → Definições → *Desempenho da indexação*, predefinição 20 000, 0 = sem limite) não recebem vetor: a pesquisa
por palavras-chave e a híbrida continuam a encontrar texto em qualquer parte do ficheiro; a pesquisa semântica abrange a primeira parte. O
resumo da execução conta-os (*… apenas com palavras-chave pelo limite de embedding por ficheiro*).

Não há limite por modelo de embedding: o que um ficheiro grande custa é o número de fragmentos vezes a velocidade do modelo, que o limite
por ficheiro restringe para todos os modelos; o limite de entrada do próprio modelo já é respeitado pelo tamanho dos fragmentos. Um limite
por modelo faria também o índice depender do modelo, e mudar de modelo alteraria o que é pesquisável semanticamente.

Antes de uma reconstrução completa de um projeto com ficheiros acima de 50 MB, a página do projeto e a confirmação mostram o que custam:
*Ficheiros acima de 50 MB: 3 (1,2 GB): cerca de 780 000 fragmentos, 60 000 deles com vetores. Uma execução completa demora cerca de 7 min
para estes ficheiros e cerca de 20 min para calcular os respetivos embeddings.* O limite de CPU da indexação e os limites de GPU aplicam-se
como em qualquer execução.

## Ficheiros ignorados e limitados {#skipped-and-limited-files}

Cada ficheiro que uma execução ignorou ou indexou com um limite é um diagnóstico com o motivo e o tamanho, listado em
<span class="ci-ui" data-key="FileLimitsTitle">Ficheiros ignorados e limitados</span> na página da execução e no separador de qualidade do projeto
(*Estatísticas do projeto → Qualidade do conhecimento*):

| Motivo | Significado |
|---|---|
| <span class="ci-ui" data-key="AiHfTooLarge">Demasiado grande</span> | Maior do que o tamanho máximo do ficheiro; <span class="ci-ui" data-key="FileLimitsRaise">Aumentar para …</span>, ao lado da pasta, define o limite da pasta para a potência de dois seguinte que o inclui |
| <span class="ci-ui" data-key="FileLimitReason_binary">Binário</span>, <span class="ci-ui" data-key="FileLimitReason_generated">Gerado</span> | Excluído pelo conteúdo |
| <span class="ci-ui" data-key="FileLimitReason_encoding">Codificação</span> | Não é UTF-8 válido; lido como Windows-1252 |
| <span class="ci-ui" data-key="FileLimitReason_analyzer">Limite do analisador</span> | Estrutura registada em parte (entidades JSON, estrutura), ou código-fonte acima de 16 MB indexado como texto |
| <span class="ci-ui" data-key="FileLimitReason_embedding">Limite de embedding</span> | Os fragmentos para além do limite de embedding por ficheiro ficam apenas com palavras-chave |
| <span class="ci-ui" data-key="FileLimitReason_streamed">Ficheiro grande</span> | Lido como fluxo (informação: tamanho, fragmentos, linhas) |

<Screenshot
  name="projects/file-limits"
  pending
  alt="Ficheiros ignorados e limitados no separador de qualidade de um projeto: as contagens por motivo e o tamanho máximo do ficheiro de cada pasta"
  marks={[
    {n: 1, region: 'reasons'},
    {n: 2, region: 'folders'},
  ]}
/>

1. Os ficheiros da última execução contados por motivo, ou <span class="ci-ui" data-key="FileLimitsNone">Nenhum ficheiro foi ignorado nem limitado.</span>
2. <span class="ci-ui" data-key="FileLimitsFolders">Tamanho máximo do ficheiro por pasta</span>: o limite de cada pasta e a sua origem, os
   ficheiros que ignorou devido ao tamanho e <span class="ci-ui" data-key="FileLimitsRaise">Aumentar para …</span> quando um limite maior os incluiria. Por baixo, os
   próprios ficheiros (25 por página) com a pasta, o caminho, o motivo, o tamanho e a mensagem.

`contextindex projects file-limits <project> [--run <run>]` e `GET /api/v1/monitoring/projects/{projectId}/file-limits`
(`…/indexing/runs/{runId}/file-limits`) mostram o mesmo.

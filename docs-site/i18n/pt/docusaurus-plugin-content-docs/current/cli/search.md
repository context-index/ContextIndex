---
title: "contextindex search"
description: "Pesquisar no índice a partir da linha de comandos: modos, filtro de projeto, número de resultados, formato de saída e avisos."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

`contextindex search` executa a mesma pesquisa que a página de pesquisa da aplicação web e `GET /api/v1/search`, diretamente no índice local. É
útil para verificar um índice num terminal ou num script sem iniciar sessão.

```text
contextindex search <query> [--project <id>] [--mode hybrid|keyword|semantic] [--limit <n>] [--data <data-directory>]
```

| Argumento / opção | Predefinição | Efeito |
|---|---|---|
| `<query>` | obrigatório | O texto da pesquisa. Várias palavras formam uma única consulta (`search order status` pesquisa «order status»); coloque-a entre aspas para preservar os caracteres da shell. |
| `--project <id>` | todos os projetos | Pesquisa num projeto. A CLI lê todos os projetos (atua como leitor local). |
| `--mode <mode>` | `hybrid` | `hybrid` (combinação de palavras-chave e embeddings), `keyword` (apenas texto completo) ou `semantic` (apenas embeddings). |
| `--limit <n>` | `10` | Resultados a apresentar: o tamanho da primeira página, limitado ao intervalo entre 1 e o tamanho máximo de página configurado (*Definições*, predefinição `50`). Se não for um número: `10`. |

Só é apresentada a primeira página; não existe opção de paginação. Os filtros da aplicação web e da API (tipos, branch, prefixo do caminho,
apenas aprovados, apenas com commit) não estão disponíveis aqui.

## Saída {#output}

```text
4 result(s), mode keyword, 629 ms

[1.000] shop:docs/database/schema.sql:47-50  (keyword) sales.Customers
    BEGIN
        UPDATE sales.Orders SET Status = 'Closed' WHERE Id = @OrderId;
        SELECT Id, Status FROM sales.Orders WHERE Id = @OrderId;
    END;

[0.989] shop:docs/backend/Orders.cs:6-13  (keyword) Order
    [Table("Orders", Schema = "sales")]
    public sealed class Order
    …
```

- A primeira linha: o número **total** de correspondências (não apenas as apresentadas), o modo **utilizado** e o tempo em
  milissegundos. Enquanto estiver selecionado um plugin reordenador de pesquisa, termina com `, reranked by <name>` ou, quando o reordenador não
  foi usado desta vez, `, fused order (reranker <name>: <reason>)` (`timeout`, `failed`, `refused`, `invalid-output`). Consulte
  [Reordenação](../user-guide/search#reranking).
- Cada resultado: `[score] project:source/path:start-end  (matched by) title`, seguido de até **seis linhas** do excerto, com um avanço
  de quatro espaços. `source` é o nome da pasta de origem, `start-end` é o intervalo de linhas do excerto. «Correspondência por» é `keyword`,
  `semantic` ou `hybrid` quando ambos encontraram a passagem.
- Os avisos são enviados para stderr como linhas `warning: …` antes dos resultados.

O modo utilizado pode diferir do solicitado: quando não existem embeddings disponíveis para os projetos pesquisados, a pesquisa híbrida recorre
a palavras-chave.

## Avisos {#warnings}

| Aviso (stderr) | Causa | Solução |
|---|---|---|
| <span class="ci-msg">warning: No readable projects match the request.</span> | Não existem projetos ou `--project` indica um id que não existe. | `contextindex projects list`. |
| <span class="ci-msg">warning: Embedding model '&lt;profile&gt;' is unavailable: Model files for '&lt;model&gt;' are not installed. Download them under Administration &gt; Embedding models or run 'contextindex models download &lt;model&gt;', or copy model.onnx, tokenizer.json into &lt;data&gt;/models/&lt;model&gt;.</span> | O modelo de embedding do projeto não se encontra neste diretório de dados. | [`contextindex models download`](./models.md), seguido de [`contextindex index`](./index-command.md) para gerar os embeddings dos fragmentos pendentes. |
| <span class="ci-msg">warning: Semantic search is unavailable for the selected projects; results are keyword-only.</span> | Surge após o aviso acima no modo híbrido. | Igual ao indicado acima. No modo `semantic`, a pesquisa devolve 0 resultados. |

## Erros {#errors}

| Mensagem | Código de saída | Causa |
|---|---|---|
| <span class="ci-msg">error: Usage: contextindex search &lt;query&gt; [--project id] [--mode hybrid\|keyword\|semantic]</span> | `2` | Consulta em falta. |
| <span class="ci-msg">error: Mode must be hybrid, keyword or semantic.</span> | `2` | Outro valor para `--mode`. |

Uma pesquisa sem resultados não é um erro: código de saída `0`.

## Exemplos {#examples}

```bash
contextindex search "token validation"
contextindex search "order status" --project shop --mode keyword --limit 3
contextindex search "Kündigung Vertrag" --mode semantic        # multilingual embeddings
```

O PowerShell não exige uma sintaxe diferente; coloque a consulta entre aspas da mesma forma.

## Páginas relacionadas {#related-pages}

- [Pesquisar](../user-guide/search.mdx) no guia do utilizador: modos, filtros e ordenação por relevância.
- [Modelos e embeddings](../user-guide/models-and-embeddings.mdx).
- [contextindex index](./index-command.md) e [contextindex models](./models.md).

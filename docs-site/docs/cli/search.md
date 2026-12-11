---
title: "contextindex search"
description: "Search the index from the command line: modes, project filter, number of results, the output format and the warnings."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

`contextindex search` runs the same search as the web app's search page and `GET /api/v1/search`, directly on the local index. It is
handy for checking an index in a terminal or a script without signing in.

```text
contextindex search <query> [--project <id>] [--mode hybrid|keyword|semantic] [--limit <n>] [--data <data-directory>]
```

| Argument / option | Default | Effect |
|---|---|---|
| `<query>` | required | The search text. Several words form one query (`search order status` searches for "order status"); quote it to keep shell characters. |
| `--project <id>` | all projects | Search one project. The CLI reads every project (it acts as a local reader). |
| `--mode <mode>` | `hybrid` | `hybrid` (keywords and embeddings combined), `keyword` (full-text only) or `semantic` (embeddings only). |
| `--limit <n>` | `10` | Results to print: the page size of the first page, clamped to 1 … the configured maximum page size (*Settings*, default `50`). Not a number: `10`. |

Only the first page is printed; there is no paging option. The filters of the web app and the API (kinds, branch, path prefix,
approved only, committed only) are not available here.

## Output {#output}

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

- The first line: the **total** number of matches (not only the printed ones), the mode that was **used** and the time in
  milliseconds. While a search reranker plugin is selected, it ends with `, reranked by <name>` or, when the reranker was not used this
  time, `, fused order (reranker <name>: <reason>)` (`timeout`, `failed`, `refused`, `invalid-output`). See
  [Reranking](../user-guide/search#reranking).
- Each result: `[score] project:source/path:start-end  (matched by) title`, followed by up to **six lines** of the excerpt, indented
  by four spaces. `source` is the name of the source folder, `start-end` the line range of the excerpt. "Matched by" is `keyword`,
  `semantic`, or `hybrid` when both found the passage.
- Warnings are printed to stderr as `warning: …` lines before the results.

The mode used can differ from the requested one: when no embeddings are available for the searched projects, hybrid search falls back
to keywords.

## Warnings {#warnings}

| Warning (stderr) | Cause | Solution |
|---|---|---|
| <span class="ci-msg">warning: No readable projects match the request.</span> | There are no projects, or `--project` names an id that does not exist. | `contextindex projects list`. |
| <span class="ci-msg">warning: Embedding model '&lt;profile&gt;' is unavailable: Model files for '&lt;model&gt;' are not installed. Download them under Administration &gt; Embedding models or run 'contextindex models download &lt;model&gt;', or copy model.onnx, tokenizer.json into &lt;data&gt;/models/&lt;model&gt;.</span> | The project's embedding model is not in this data directory. | [`contextindex models download`](./models.md), then [`contextindex index`](./index-command.md) to embed the pending chunks. |
| <span class="ci-msg">warning: Semantic search is unavailable for the selected projects; results are keyword-only.</span> | Follows the warning above in hybrid mode. | As above. In `semantic` mode the search returns 0 results instead. |

## Errors {#errors}

| Message | Exit code | Cause |
|---|---|---|
| <span class="ci-msg">error: Usage: contextindex search &lt;query&gt; [--project id] [--mode hybrid\|keyword\|semantic]</span> | `2` | No query. |
| <span class="ci-msg">error: Mode must be hybrid, keyword or semantic.</span> | `2` | Another value for `--mode`. |

A search without results is not an error: exit code `0`.

## Examples {#examples}

```bash
contextindex search "token validation"
contextindex search "order status" --project shop --mode keyword --limit 3
contextindex search "Kündigung Vertrag" --mode semantic        # multilingual embeddings
```

PowerShell needs no other syntax; quote the query the same way.

## Related pages {#related-pages}

- [Search](../user-guide/search.mdx) in the user guide: modes, filters and ranking.
- [Models and embeddings](../user-guide/models-and-embeddings.mdx).
- [contextindex index](./index-command.md) and [contextindex models](./models.md).

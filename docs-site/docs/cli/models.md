---
title: "contextindex models"
description: "List, download, verify and delete the local embedding models from the command line, including license acceptance, mirrors and offline installation."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

`contextindex models` manages the **embedding models** of the catalog: the models that turn text into vectors for semantic and
hybrid search. They run locally with the built-in ONNX runtime. It is the command-line counterpart of *AI → Models &
Embeddings*.

```text
contextindex models [list]
contextindex models download [model] [--accept-license]
contextindex models verify [model]
contextindex models delete [model]
```

`[model]` is a catalog id; without it, every sub-command uses the default model **`multilingual-e5-small`**. `contextindex models`
alone is `models list`.

:::note[Embedding models only]

The chat models of the AI chat (GGUF files for llama.cpp) are not managed by the CLI: download and assign them in the web app under
[Local AI models](../user-guide/local-ai-models).

:::

## models list {#models-list}

```text
multilingual-e5-small  not installed  129 MB  multilingual-e5-small (int8, 384 dimensions)  [Fast; MIT]
multilingual-e5-small-fp16  not installed  240 MB  multilingual-e5-small (fp16, 384 dimensions, GPU)  [None; MIT]
embeddinggemma-300m  not installed  207 MB  EmbeddingGemma 300M (4-bit, 768 dimensions)  [BestQuality; Gemma Terms of Use, needs --accept-license]
qwen3-embedding-0.6b  not installed  2300 MB  Qwen3-Embedding 0.6B (fp32, 1024 dimensions)  [Large; Apache-2.0]
bge-m3  not installed  2178 MB  BGE-M3 (fp32, 1024 dimensions)  [Large; MIT]
snowflake-arctic-embed-l-v2.0  not installed  559 MB  Snowflake Arctic Embed L v2.0 (int8, 1024 dimensions)  [Large; Apache-2.0]
```

Each line: id, `installed` or `not installed` (in this data directory), the download size in MB, the display name, and in brackets the
recommendation and the license. The recommendations are `Fast` (smallest and quickest, the default), `BestQuality` (highest measured
quality, also for source code), `Large` (high quality, large download and slow on the CPU) and `None`. Models marked
`needs --accept-license` have license terms that must be accepted before the download. Which model suits which project is explained
in [Models and embeddings](../user-guide/models-and-embeddings.mdx).

## models download {#models-download}

Downloads the model's files, checks every file against the **SHA-256** and size pinned in the catalog and installs them into
`<data>/models/<model>`. The progress is shown in percent on stderr. On success:
<span class="ci-msg">Model '&lt;model&gt;' installed and verified. A running server embeds pending chunks with its next indexing run.</span>

- The files are written to a temporary folder next to the target and moved into place only after all of them are verified. A failed
  or interrupted download leaves the installed version (if any) unchanged; leftovers of earlier attempts are removed by the next
  download.
- No file is written beyond its catalog size (plus a small margin) before it is verified.
- Downloading again replaces the installed files.
- A running web app on the same data directory uses the model with its next indexing run. Existing chunks of projects that use the
  model are embedded then (or by [`contextindex index`](./index-command.md)).

### License acceptance {#license-acceptance}

Models with license terms (currently **EmbeddingGemma**, Gemma Terms of Use) need `--accept-license`. Without it:

<span class="ci-msg">error: 'embeddinggemma-300m' is licensed under the Gemma Terms of Use (https://ai.google.dev/gemma/terms). Read the
terms and repeat with --accept-license to accept them.</span> (exit code `2`)

With `--accept-license`, the acceptance is written to the audit log (`model.license-accepted`, actor `cli`, with the license and its
URL) before the download starts.

### Mirrors and offline installation {#mirrors-and-offline-installation}

By default the files come from the model's upstream repository on Hugging Face. For corporate networks, set
`ContextIndex__Models__DownloadBaseUrl` to a Hugging Face compatible mirror (same path layout,
`{base}/{organization}/{repository}/resolve/{revision}/{file}`). The SHA-256 check applies either way.

Without any network access, copy the model files (for the default model `model.onnx` and `tokenizer.json`) into
`<data>/models/<model>` and run `contextindex models verify <model>`.

### Errors {#download-errors}

| Message | Exit code | Cause and solution |
|---|---|---|
| <span class="ci-msg">error: Unknown model '&lt;model&gt;'.</span> | `2` | Not a catalog id. `contextindex models list` shows them. |
| <span class="ci-msg">error: Checksum mismatch for &lt;file&gt;: expected &lt;sha256&gt;, got &lt;sha256&gt;.</span> | `2` | The download (or the mirror) delivered other bytes. Nothing was installed; try again, check the mirror. |
| <span class="ci-msg">error: &lt;file&gt; is larger than expected (…).</span> | `2` | The server sent more data than the catalog allows. Nothing was installed. |
| `Unhandled exception. System.Net.Http.HttpRequestException: …` | other | No connection to the download server (offline, proxy, firewall, wrong mirror URL). Check the network or use a mirror or the offline installation. |

## models verify {#models-verify}

Checks that every file of an installed model is present and has the expected SHA-256.

| Output | Exit code |
|---|---|
| <span class="ci-msg">All model files are present and verified.</span> | `0` |
| <span class="ci-msg">&lt;file&gt; is missing in &lt;data&gt;/models/&lt;model&gt;.</span> | `1` |
| <span class="ci-msg">&lt;file&gt; has an unexpected checksum.</span> | `1` |
| <span class="ci-msg">Unknown catalog model; custom models are not verified.</span> | `1` |

## models delete {#models-delete}

Deletes the model's folder in `<data>/models`.

| Output | Exit code |
|---|---|
| <span class="ci-msg">Model '&lt;model&gt;' deleted. Its vectors are removed by maintenance once no profile uses it.</span> | `0` |
| <span class="ci-msg">Model '&lt;model&gt;' is not installed.</span> | `1` |
| <span class="ci-msg">error: Unknown model '&lt;model&gt;'.</span> | `2` |

Projects whose embedding profile uses a deleted model fall back to keyword search (with a warning) until the model is installed
again. The stored vectors are kept until no embedding profile uses the model any more.

## Examples {#examples}

```bash
contextindex models                                        # list
contextindex models download                               # the default model (129 MB)
contextindex models download qwen3-embedding-0.6b
contextindex models download embeddinggemma-300m --accept-license
contextindex models verify multilingual-e5-small
```

Docker:

```bash
docker compose exec contextindex contextindex models download
```

## Related pages {#related-pages}

- [Models and embeddings](../user-guide/models-and-embeddings.mdx): choosing a model, profiles and re-embedding.
- [Local AI models](../user-guide/local-ai-models): the chat models.
- [contextindex search](./search.md) and [contextindex index](./index-command.md).

---
title: "contextindex models"
description: "Listar, transferir, verificar e eliminar os modelos de embedding locais a partir da linha de comandos, incluindo a aceitação de licenças, espelhos e a instalação offline."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

`contextindex models` gere os **modelos de embedding** do catálogo: os modelos que transformam texto em vetores para a pesquisa semântica e
híbrida. São executados localmente com o motor de execução ONNX integrado. É o equivalente, na linha de comandos, a *IA → Modelos e
embeddings*.

```text
contextindex models [list]
contextindex models download [model] [--accept-license]
contextindex models verify [model]
contextindex models delete [model]
```

`[model]` é um identificador do catálogo; sem ele, todos os subcomandos usam o modelo predefinido **`multilingual-e5-small`**. `contextindex models`
por si só equivale a `models list`.

:::note[Apenas modelos de embedding]

Os modelos de chat do Chat de IA (ficheiros GGUF para llama.cpp) não são geridos pela CLI: transfira-os e atribua-os na aplicação web em
[Modelos de IA locais](../user-guide/local-ai-models).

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

Cada linha contém: o identificador, `installed` ou `not installed` (neste diretório de dados), o tamanho da transferência em MB, o nome a apresentar e, entre parênteses retos, a
recomendação e a licença. As recomendações são `Fast` (o mais pequeno e mais rápido, a predefinição), `BestQuality` (a qualidade mais elevada
medida, também para código-fonte), `Large` (qualidade elevada, transferência grande e execução lenta na CPU) e `None`. Os modelos assinalados com
`needs --accept-license` têm termos de licença que devem ser aceites antes da transferência. A escolha do modelo adequado a cada projeto é explicada
em [Modelos e embeddings](../user-guide/models-and-embeddings.mdx).

## models download {#models-download}

Transfere os ficheiros do modelo, verifica cada ficheiro face ao **SHA-256** e ao tamanho fixados no catálogo e instala-os em
`<data>/models/<model>`. O progresso é apresentado em percentagem em stderr. Em caso de sucesso:
<span class="ci-msg">Model '&lt;model&gt;' installed and verified. A running server embeds pending chunks with its next indexing run.</span>

- Os ficheiros são escritos numa pasta temporária junto do destino e só são movidos para o local definitivo depois de todos terem sido verificados. Uma transferência falhada
  ou interrompida mantém a versão instalada (se existir) inalterada; os restos de tentativas anteriores são removidos na transferência
  seguinte.
- Nenhum ficheiro é escrito para além do tamanho indicado no catálogo (mais uma pequena margem) antes de ser verificado.
- Uma nova transferência substitui os ficheiros instalados.
- Uma aplicação web em execução que utilize o mesmo diretório de dados usa o modelo na execução de indexação seguinte. Os fragmentos existentes dos projetos que usam o
  modelo recebem embeddings nessa altura (ou através de [`contextindex index`](./index-command.md)).

### Aceitação da licença {#license-acceptance}

Os modelos com termos de licença (atualmente **EmbeddingGemma**, Gemma Terms of Use) exigem `--accept-license`. Sem esta opção:

<span class="ci-msg">error: 'embeddinggemma-300m' is licensed under the Gemma Terms of Use (https://ai.google.dev/gemma/terms). Read the
terms and repeat with --accept-license to accept them.</span> (código de saída `2`)

Com `--accept-license`, a aceitação é escrita no registo de auditoria (`model.license-accepted`, autor `cli`, com a licença e o respetivo
URL) antes de a transferência começar.

### Espelhos e instalação offline {#mirrors-and-offline-installation}

Por predefinição, os ficheiros provêm do repositório original do modelo no Hugging Face. Para redes empresariais, defina
`ContextIndex__Models__DownloadBaseUrl` como um espelho compatível com o Hugging Face (mesma estrutura de caminhos,
`{base}/{organization}/{repository}/resolve/{revision}/{file}`). A verificação SHA-256 aplica-se em ambos os casos.

Sem qualquer acesso à rede, copie os ficheiros do modelo (para o modelo predefinido, `model.onnx` e `tokenizer.json`) para
`<data>/models/<model>` e execute `contextindex models verify <model>`.

### Erros {#download-errors}

| Mensagem | Código de saída | Causa e solução |
|---|---|---|
| <span class="ci-msg">error: Unknown model '&lt;model&gt;'.</span> | `2` | Não é um identificador do catálogo. `contextindex models list` apresenta os identificadores. |
| <span class="ci-msg">error: Checksum mismatch for &lt;file&gt;: expected &lt;sha256&gt;, got &lt;sha256&gt;.</span> | `2` | A transferência (ou o espelho) forneceu bytes diferentes. Nada foi instalado; tente novamente e verifique o espelho. |
| <span class="ci-msg">error: &lt;file&gt; is larger than expected (…).</span> | `2` | O servidor enviou mais dados do que o catálogo permite. Nada foi instalado. |
| `Unhandled exception. System.Net.Http.HttpRequestException: …` | outro | Sem ligação ao servidor de transferências (offline, proxy, firewall, URL do espelho incorreto). Verifique a rede ou use um espelho ou a instalação offline. |

## models verify {#models-verify}

Verifica se todos os ficheiros de um modelo instalado estão presentes e têm o SHA-256 esperado.

| Saída | Código de saída |
|---|---|
| <span class="ci-msg">All model files are present and verified.</span> | `0` |
| <span class="ci-msg">&lt;file&gt; is missing in &lt;data&gt;/models/&lt;model&gt;.</span> | `1` |
| <span class="ci-msg">&lt;file&gt; has an unexpected checksum.</span> | `1` |
| <span class="ci-msg">Unknown catalog model; custom models are not verified.</span> | `1` |

## models delete {#models-delete}

Elimina a pasta do modelo em `<data>/models`.

| Saída | Código de saída |
|---|---|
| <span class="ci-msg">Model '&lt;model&gt;' deleted. Its vectors are removed by maintenance once no profile uses it.</span> | `0` |
| <span class="ci-msg">Model '&lt;model&gt;' is not installed.</span> | `1` |
| <span class="ci-msg">error: Unknown model '&lt;model&gt;'.</span> | `2` |

Os projetos cujo perfil de embedding usa um modelo eliminado passam a usar a pesquisa por palavras-chave (com um aviso) até o modelo ser instalado
novamente. Os vetores armazenados são mantidos até que nenhum perfil de embedding use o modelo.

## Exemplos {#examples}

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

## Páginas relacionadas {#related-pages}

- [Modelos e embeddings](../user-guide/models-and-embeddings.mdx): escolha de um modelo, perfis e nova geração de embeddings.
- [Modelos de IA locais](../user-guide/local-ai-models): os modelos de chat.
- [contextindex search](./search.md) e [contextindex index](./index-command.md).

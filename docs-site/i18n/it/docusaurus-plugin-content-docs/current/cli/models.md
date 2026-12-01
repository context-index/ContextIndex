---
title: "contextindex models"
description: "Elenca, scarica, verifica ed elimina i modelli di embedding locali dalla riga di comando, con informazioni su accettazione della licenza, mirror e installazione offline."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

`contextindex models` gestisce i **modelli di embedding** del catalogo: i modelli che trasformano il testo in vettori per la ricerca semantica e
ibrida. Vengono eseguiti localmente con il runtime ONNX integrato. È l'equivalente da riga di comando di *IA → Modelli ed embedding*.

```text
contextindex models [list]
contextindex models download [model] [--accept-license]
contextindex models verify [model]
contextindex models delete [model]
```

`[model]` è un ID del catalogo; se omesso, ogni sottocomando usa il modello predefinito **`multilingual-e5-small`**. `contextindex models`
senza argomenti equivale a `models list`.

:::note[Solo modelli di embedding]

I modelli della Chat IA (file GGUF per llama.cpp) non sono gestiti dalla CLI: scaricali e assegnali nell'app web in
[Modelli IA locali](../user-guide/local-ai-models).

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

Ogni riga riporta: ID, `installed` o `not installed` (nella directory dei dati in uso), dimensione del download in MB, nome visualizzato e, tra parentesi quadre,
raccomandazione e licenza. Le raccomandazioni sono `Fast` (il più piccolo e veloce, predefinito), `BestQuality` (la qualità più alta misurata,
anche per il codice sorgente), `Large` (alta qualità, download di grandi dimensioni ed esecuzione lenta sulla CPU) e `None`. I modelli contrassegnati con
`needs --accept-license` prevedono condizioni di licenza da accettare prima del download. Per capire quale modello è adatto a ciascun progetto, consulta
[Modelli ed embedding](../user-guide/models-and-embeddings.mdx).

## models download {#models-download}

Scarica i file del modello, verifica ogni file rispetto al valore **SHA-256** e alla dimensione fissati nel catalogo e li installa in
`<data>/models/<model>`. L'avanzamento viene mostrato in percentuale su stderr. Al termine, se l'operazione riesce:
<span class="ci-msg">Model '&lt;model&gt;' installed and verified. A running server embeds pending chunks with its next indexing run.</span>

- I file vengono scritti in una cartella temporanea accanto a quella di destinazione e spostati nella posizione definitiva solo dopo che sono stati tutti verificati. Un download non riuscito
  o interrotto lascia invariata l'eventuale versione installata; i residui dei tentativi precedenti vengono rimossi al
  download successivo.
- Prima della verifica, nessun file viene scritto oltre la dimensione prevista dal catalogo (più un piccolo margine).
- Un nuovo download sostituisce i file installati.
- Un'app web in esecuzione che usa la stessa directory dei dati utilizza il modello alla successiva esecuzione di indicizzazione. In quel momento vengono generati gli embedding dei chunk esistenti dei progetti che usano il
  modello (oppure tramite [`contextindex index`](./index-command.md)).

### Accettazione della licenza {#license-acceptance}

I modelli soggetti a condizioni di licenza (attualmente **EmbeddingGemma**, con i Termini di utilizzo di Gemma) richiedono `--accept-license`. Senza questa opzione:

<span class="ci-msg">error: 'embeddinggemma-300m' is licensed under the Gemma Terms of Use (https://ai.google.dev/gemma/terms). Read the
terms and repeat with --accept-license to accept them.</span> (codice di uscita `2`)

Con `--accept-license`, l'accettazione viene registrata nel registro di audit (`model.license-accepted`, attore `cli`, con la licenza e il relativo
URL) prima dell'inizio del download.

### Mirror e installazione offline {#mirrors-and-offline-installation}

Per impostazione predefinita, i file provengono dal repository originale del modello su Hugging Face. Per le reti aziendali, imposta
`ContextIndex__Models__DownloadBaseUrl` su un mirror compatibile con Hugging Face (stessa struttura dei percorsi,
`{base}/{organization}/{repository}/resolve/{revision}/{file}`). La verifica SHA-256 viene eseguita in entrambi i casi.

Se non hai accesso alla rete, copia i file del modello (per il modello predefinito, `model.onnx` e `tokenizer.json`) in
`<data>/models/<model>` ed esegui `contextindex models verify <model>`.

### Errori {#download-errors}

| Messaggio | Codice di uscita | Causa e soluzione |
|---|---|---|
| <span class="ci-msg">error: Unknown model '&lt;model&gt;'.</span> | `2` | L'ID non è presente nel catalogo. `contextindex models list` mostra gli ID disponibili. |
| <span class="ci-msg">error: Checksum mismatch for &lt;file&gt;: expected &lt;sha256&gt;, got &lt;sha256&gt;.</span> | `2` | Il download (o il mirror) ha restituito byte diversi da quelli previsti. Non è stato installato nulla; riprova e controlla il mirror. |
| <span class="ci-msg">error: &lt;file&gt; is larger than expected (…).</span> | `2` | Il server ha inviato più dati di quanti ne consenta il catalogo. Non è stato installato nulla. |
| `Unhandled exception. System.Net.Http.HttpRequestException: …` | altro | Nessuna connessione al server di download (assenza di rete, proxy, firewall, URL del mirror errato). Controlla la rete oppure usa un mirror o l'installazione offline. |

## models verify {#models-verify}

Verifica che tutti i file di un modello installato siano presenti e abbiano il valore SHA-256 previsto.

| Output | Codice di uscita |
|---|---|
| <span class="ci-msg">All model files are present and verified.</span> | `0` |
| <span class="ci-msg">&lt;file&gt; is missing in &lt;data&gt;/models/&lt;model&gt;.</span> | `1` |
| <span class="ci-msg">&lt;file&gt; has an unexpected checksum.</span> | `1` |
| <span class="ci-msg">Unknown catalog model; custom models are not verified.</span> | `1` |

## models delete {#models-delete}

Elimina la cartella del modello in `<data>/models`.

| Output | Codice di uscita |
|---|---|
| <span class="ci-msg">Model '&lt;model&gt;' deleted. Its vectors are removed by maintenance once no profile uses it.</span> | `0` |
| <span class="ci-msg">Model '&lt;model&gt;' is not installed.</span> | `1` |
| <span class="ci-msg">error: Unknown model '&lt;model&gt;'.</span> | `2` |

I progetti il cui profilo di embedding usa un modello eliminato ricorrono alla ricerca per parole chiave come ripiego (con un avviso) finché il modello non viene
reinstallato. I vettori memorizzati vengono conservati finché almeno un profilo di embedding usa ancora il modello.

## Esempi {#examples}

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

## Pagine correlate {#related-pages}

- [Modelli ed embedding](../user-guide/models-and-embeddings.mdx): scelta di un modello, profili e rigenerazione degli embedding.
- [Modelli IA locali](../user-guide/local-ai-models): i modelli di chat.
- [contextindex search](./search.md) e [contextindex index](./index-command.md).

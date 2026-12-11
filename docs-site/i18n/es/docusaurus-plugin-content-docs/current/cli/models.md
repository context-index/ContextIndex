---
title: "contextindex models"
description: "Liste, descargue, verifique y elimine los modelos de embeddings locales desde la línea de comandos, con aceptación de licencias, réplicas e instalación sin conexión."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

`contextindex models` gestiona los **modelos de embeddings** del catálogo: los modelos que convierten texto en vectores para la búsqueda semántica e
híbrida. Se ejecutan localmente con el entorno de ejecución ONNX integrado. Es el equivalente en la línea de comandos de *IA → Modelos y
embeddings*.

```text
contextindex models [list]
contextindex models download [model] [--accept-license]
contextindex models verify [model]
contextindex models delete [model]
```

`[model]` es un identificador del catálogo; si se omite, todos los subcomandos usan el modelo predeterminado **`multilingual-e5-small`**. `contextindex models`
sin argumentos equivale a `models list`.

:::note[Solo modelos de embeddings]

Los modelos del chat de IA (archivos GGUF para llama.cpp) no se gestionan con la CLI: descárguelos y asígnelos en la aplicación web, en
[Modelos de IA locales](../user-guide/local-ai-models).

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

Cada línea muestra: el identificador, `installed` o `not installed` (en este directorio de datos), el tamaño de la descarga en MB, el nombre para mostrar y, entre corchetes, la
recomendación y la licencia. Las recomendaciones son `Fast` (el más pequeño y rápido, el predeterminado), `BestQuality` (la mayor calidad
medida, también para código fuente), `Large` (alta calidad, descarga de gran tamaño y ejecución lenta en la CPU) y `None`. Los modelos marcados con
`needs --accept-license` tienen condiciones de licencia que deben aceptarse antes de la descarga. En
[Modelos y embeddings](../user-guide/models-and-embeddings.mdx) se explica qué modelo resulta adecuado para cada proyecto.

## models download {#models-download}

Descarga los archivos del modelo, comprueba cada archivo con el **SHA-256** y el tamaño fijados en el catálogo y los instala en
`<data>/models/<model>`. El progreso se muestra como porcentaje en stderr. Si la operación se completa correctamente:
<span class="ci-msg">Model '&lt;model&gt;' installed and verified. A running server embeds pending chunks with its next indexing run.</span>

- Los archivos se escriben en una carpeta temporal junto a la de destino y solo se trasladan a su ubicación definitiva una vez verificados todos ellos. Si la descarga falla
  o se interrumpe, la versión instalada (si la hay) no cambia; la siguiente descarga elimina los restos de intentos
  anteriores.
- No se escribe ningún archivo que supere su tamaño de catálogo (más un pequeño margen) antes de verificarlo.
- Una nueva descarga sustituye los archivos instalados.
- Una aplicación web en ejecución que utilice el mismo directorio de datos usará el modelo en su próxima ejecución de indexación. En ese momento se generarán los embeddings de los fragmentos existentes de los proyectos que utilicen el
  modelo (o mediante [`contextindex index`](./index-command.md)).

### Aceptación de la licencia {#license-acceptance}

Los modelos con condiciones de licencia (actualmente **EmbeddingGemma**, con las condiciones de uso de Gemma) requieren `--accept-license`. Si se omite:

<span class="ci-msg">error: 'embeddinggemma-300m' is licensed under the Gemma Terms of Use (https://ai.google.dev/gemma/terms). Read the terms and
repeat with --accept-license to accept them.</span> (código de salida `2`)

Con `--accept-license`, la aceptación se escribe en el registro de auditoría (`model.license-accepted`, actor `cli`, con la licencia y su
URL) antes de que comience la descarga.

### Réplicas e instalación sin conexión {#mirrors-and-offline-installation}

De forma predeterminada, los archivos proceden del repositorio original del modelo en Hugging Face. Para redes corporativas, establezca
`ContextIndex__Models__DownloadBaseUrl` en una réplica compatible con Hugging Face (con la misma estructura de rutas,
`{base}/{organization}/{repository}/resolve/{revision}/{file}`). La comprobación SHA-256 se aplica en ambos casos.

Si no dispone de acceso a la red, copie los archivos del modelo (para el modelo predeterminado, `model.onnx` y `tokenizer.json`) en
`<data>/models/<model>` y ejecute `contextindex models verify <model>`.

### Errores {#download-errors}

| Mensaje | Código de salida | Causa y solución |
|---|---|---|
| <span class="ci-msg">error: Unknown model '&lt;model&gt;'.</span> | `2` | No es un identificador del catálogo. `contextindex models list` muestra los identificadores. |
| <span class="ci-msg">error: Checksum mismatch for &lt;file&gt;: expected &lt;sha256&gt;, got &lt;sha256&gt;.</span> | `2` | La descarga (o la réplica) proporcionó bytes distintos. No se ha instalado nada; vuelva a intentarlo y compruebe la réplica. |
| <span class="ci-msg">error: &lt;file&gt; is larger than expected (…).</span> | `2` | El servidor envió más datos de los permitidos por el catálogo. No se ha instalado nada. |
| `Unhandled exception. System.Net.Http.HttpRequestException: …` | otro | No hay conexión con el servidor de descargas (sin conexión, proxy, cortafuegos, URL incorrecta de la réplica). Compruebe la red o utilice una réplica o la instalación sin conexión. |

## models verify {#models-verify}

Comprueba que todos los archivos de un modelo instalado estén presentes y tengan el SHA-256 esperado.

| Salida | Código de salida |
|---|---|
| <span class="ci-msg">All model files are present and verified.</span> | `0` |
| <span class="ci-msg">&lt;file&gt; is missing in &lt;data&gt;/models/&lt;model&gt;.</span> | `1` |
| <span class="ci-msg">&lt;file&gt; has an unexpected checksum.</span> | `1` |
| <span class="ci-msg">Unknown catalog model; custom models are not verified.</span> | `1` |

## models delete {#models-delete}

Elimina la carpeta del modelo en `<data>/models`.

| Salida | Código de salida |
|---|---|
| <span class="ci-msg">Model '&lt;model&gt;' deleted. Its vectors are removed by maintenance once no profile uses it.</span> | `0` |
| <span class="ci-msg">Model '&lt;model&gt;' is not installed.</span> | `1` |
| <span class="ci-msg">error: Unknown model '&lt;model&gt;'.</span> | `2` |

Los proyectos cuyo perfil de embeddings utilice un modelo eliminado pasan a utilizar la búsqueda por palabras clave (con una advertencia) hasta que el modelo se instale
de nuevo. Los vectores almacenados se conservan hasta que ningún perfil de embeddings utilice ya el modelo.

## Ejemplos {#examples}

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

- [Modelos y embeddings](../user-guide/models-and-embeddings.mdx): elección de un modelo, perfiles y regeneración de embeddings.
- [Modelos de IA locales](../user-guide/local-ai-models): los modelos de chat.
- [contextindex search](./search.md) y [contextindex index](./index-command.md).

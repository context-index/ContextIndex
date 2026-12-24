---
title: "Avvisi sui componenti di terze parti"
description: "Componenti di terze parti distribuiti con ContextIndex e relative licenze."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Le librerie, i runtime nativi, i font e le icone distribuiti con ContextIndex e i modelli che un amministratore può scaricare, con le rispettive
licenze. L'elenco di riferimento è
[`THIRD-PARTY-NOTICES.md`](https://github.com/context-index/ContextIndex/blob/main/THIRD-PARTY-NOTICES.md) nel repository; è
incluso anche in ogni archivio di rilascio. Questa pagina riporta gli stessi contenuti per questa versione.

ContextIndex è source-available ai sensi della ContextIndex Source Available License (CISAL) 1.1 (`LICENSE.md`). Utilizza i seguenti componenti di terze parti:

> This product contains ContextIndex Engine, copyright © 2026 Husam Ebish, used under the ContextIndex Engine Source Available License 1.0.

| Componente | Licenza | Utilizzo |
|---|---|---|
| .NET, ASP.NET Core, EF Core, Microsoft.Data.Sqlite, System.Numerics.Tensors | MIT | runtime, web, persistenza |
| Npgsql, Npgsql.EntityFrameworkCore.PostgreSQL, Pgvector | PostgreSQL / MIT | provider PostgreSQL |
| Dapper | Apache-2.0 | accesso ai dati |
| ModelContextProtocol (SDK C#) | Apache-2.0 (licenza del pacchetto; i contributi non ancora rilasciati con la nuova licenza restano sotto MIT) | server MCP |
| Scalar.AspNetCore | MIT | documentazione API interattiva |
| OpenIddict (AspNetCore, EntityFrameworkCore) | Apache-2.0 | server di autorizzazione OAuth 2.1 per client MCP remoti, modello dei dati di identità |
| Markdig | BSD-2-Clause | parsing Markdown |
| ZXing.Net 0.16.11 (Michael Jahn, https://github.com/micjahn/ZXing.Net) | Apache-2.0 | codici QR dei link per le donazioni nella pagina *Sostieni ContextIndex*, codificati localmente |
| Otp.NET 1.4.1 (Kyle Spearrin, https://github.com/kspearrin/Otp.NET) | MIT | codici monouso basati sul tempo (RFC 6238) delle app di autenticazione, calcolati localmente |
| YamlDotNet | MIT | front matter |
| ContextIndex Engine 0.1.0-dev.cd8325f: ContextIndex.Engine, ContextIndex.Engine.Analyzers.Pdf, ContextIndex.Engine.Analyzers.Documents, ContextIndex.Engine.WebSearch, ContextIndex.Engine.Models, ContextIndex.Engine.Embeddings.Onnx, ContextIndex.Engine.Store.Sqlite, ContextIndex.Engine.Store.PostgreSql, ContextIndex.Engine.Chat, ContextIndex.Engine.Chat.LlamaCpp, ContextIndex.Engine.Abstractions (Copyright © 2026 Husam Ebish, https://github.com/context-index/ContextIndex-Engine) | ContextIndex Engine Source Available License 1.0 (`LICENSES/LicenseRef-ContextIndex-Engine-1.0.md`) | testo degli allegati PDF (letto in un processo separato con limiti) e degli allegati Word, PowerPoint ed Excel; decodifica del testo dei file indicizzati (codifica, file binari e generati); ricerche web e testo delle pagine dei risultati nella chat; installazione dei modelli di embedding; tokenizer, pooling e calcolo su CPU dei modelli di embedding locali; risposte testuali dei modelli di chat locali (llama.cpp); indice di ricerca di un progetto (in prova, disattivato per impostazione predefinita) |
| AngleSharp | MIT | parsing HTML/SVG |
| Microsoft.CodeAnalysis (Roslyn) | MIT | analisi C# |
| Microsoft.SqlServer.TransactSql.ScriptDom | MIT | parsing T-SQL |
| TreeSitter.DotNet 1.3.0 (Copyright 2025 Marius Greuel, https://github.com/mariusgreuel/tree-sitter-dotnet-bindings): binding .NET e runtime nativo Tree-sitter 0.26.3 (https://github.com/tree-sitter/tree-sitter, Copyright (c) 2018 Max Brunsfeld) compilato per ogni piattaforma | MIT | alberi sintattici di TypeScript, JavaScript, script Vue e Svelte, Python, Java, Go, Rust, PHP, Ruby, C, C++, Scala, script shell, Haskell e Julia (docs/ANALYZERS.md, «Tree-sitter»); vengono distribuiti solo il runtime della piattaforma di destinazione e le grammatiche riportate di seguito, mentre le altre grammatiche del pacchetto non sono incluse |
| Grammatiche Tree-sitter compilate da TreeSitter.DotNet 1.3.0: tree-sitter-typescript (TypeScript e TSX, commit 75b3874; Copyright (c) 2017 Max Brunsfeld), tree-sitter-javascript (58404d8; Copyright (c) 2014 Max Brunsfeld), tree-sitter-python (26855ea; Copyright (c) 2016 Max Brunsfeld), tree-sitter-java (e10607b; Copyright (c) 2017 Ayman Nadeem), tree-sitter-go (2346a3a; Copyright (c) 2014 Max Brunsfeld), tree-sitter-rust (261b202; Copyright (c) 2017 Maxim Sokolov), tree-sitter-php (7d07b41; Copyright (c) 2017 Josh Vera, GitHub), tree-sitter-ruby (89bd7a8; Copyright (c) 2016 Rob Rix), tree-sitter-c (ae19b67; Copyright (c) 2014 Max Brunsfeld), tree-sitter-cpp (12bd6f7; Copyright (c) 2014 Max Brunsfeld), tree-sitter-scala (97aead1; Copyright (c) 2018 Max Brunsfeld e GitHub), tree-sitter-bash (a06c2e4; Copyright (c) 2017 Max Brunsfeld), tree-sitter-haskell (0975ef7; Copyright (c) 2014 Max Brunsfeld), tree-sitter-julia (e0f9dcd; Copyright (c) 2018 Max Brunsfeld, GitHub), tutte da https://github.com/tree-sitter (commit fissati da TreeSitter.DotNet 1.3.0) | MIT | tabelle di parsing di questi linguaggi (librerie native `tree-sitter-*`; le altre grammatiche del pacchetto non vengono distribuite) |
| Microsoft.ML.OnnxRuntime | MIT | inferenza locale degli embedding |
| Microsoft.ML.OnnxRuntime.Gpu.Linux (l'archivio di release per Linux x64, l'immagine del container per `linux/amd64` e le build su Linux x64, salvo quelle eseguite con `-p:ContextIndexOnnxGpuCore=false`) | MIT | il core di ONNX Runtime e la libreria bridge dei provider della build con supporto CUDA, in modo che il provider CUDA del plugin di accelerazione NVIDIA possa essere abbinato ad essi; i provider CUDA e TensorRT del pacchetto non vengono distribuiti (il plugin scarica il proprio provider) |
| Microsoft.ML.OnnxRuntime.DirectML (archivi di rilascio per Windows e build su Windows, a meno che non siano create con `-p:ContextIndexDirectML=false`) | MIT | inferenza degli embedding su GPU; utilizza la `DirectML.dll` inclusa in Windows. Il pacchetto ridistribuibile DirectML (`Microsoft.AI.DirectML`, Condizioni di licenza software Microsoft) viene ripristinato ma escluso dall'output e non distribuito; su Windows 10 un amministratore può scaricarlo da nuget.org durante l'esecuzione dopo averne accettato la licenza (mostrata dal pacchetto); `DirectML.dll` e la licenza vengono conservate nella directory dei dati. |
| PDFsharp / MigraDoc 6.2.x | MIT | report PDF (la versione 6.5 e le successive sono sotto licenza AGPL-3.0 o commerciale; non aggiornare senza aver prima deciso quale licenza adottare) |
| OpenTelemetry .NET | Apache-2.0 | telemetria (facoltativa) |
| MailKit 5.0.0 e la sua dipendenza MimeKit.Core 5.0.0 (Jeffrey Stedfast, https://github.com/jstedfast/MailKit; dalla versione 5.0 senza BouncyCastle) | MIT | notifiche e-mail tramite SMTP (STARTTLS / TLS) |
| Font Noto Sans (incorporati nei report) | SIL Open Font License 1.1 (`src/ContextIndex.Modules.Reports/Fonts/OFL.txt`) | rendering PDF (latino, greco, cirillico) |
| Noto Sans Arabic Regular 2.013 (TTF statico con hinting da notofonts, incorporato nei report) | SIL Open Font License 1.1 (`src/ContextIndex.Modules.Reports/Fonts/OFL-NotoSansArabic.txt`) | rendering PDF del testo arabo |
| Inter, JetBrains Mono (sottoinsiemi latin, latin-ext e greek dei font web variabili), Space Grotesk (latin, latin-ext; peso variabile 300–700; Copyright 2020 The Space Grotesk Project Authors, https://github.com/floriankarsten/space-grotesk), come distribuiti da Google Fonts | SIL Open Font License 1.1 (`src/ContextIndex.Web/wwwroot/fonts/OFL-*.txt`) | font dell'interfaccia web ospitati localmente (`src/ContextIndex.Web/wwwroot/fonts`); Space Grotesk SemiBold è usato per il logotipo del marchio (`docs/brand`) e i titoli in evidenza |
| Noto Sans Arabic (sottoinsieme arabic del font web variabile, Google Fonts v33, `noto-sans-arabic.woff2`; SHA-256 `ce85091f020920b65762b387b194ef59457ea5b25b760f2dcc35240a94bb8669`), Copyright 2022 The Noto Project Authors | SIL Open Font License 1.1 (`src/ContextIndex.Web/wwwroot/fonts/OFL-NotoSansArabic.txt`) | interfaccia in lingua araba, ospitato localmente (`src/ContextIndex.Web/wwwroot/fonts`) |
| flag-icons 7.6.0 (lipis/flag-icons, https://github.com/lipis/flag-icons; pacchetto npm `flag-icons`): nove bandiere in formato 4:3 copiate senza modifiche da `flags/4x3/` (`us`, `ch`, `sy`, `tr`, `fr`, `es`, `it`, `pt`, `gr`); `sy.svg` è l'attuale bandiera della Siria (verde, bianca e nera con tre stelle rosse, adottata nel 2025). SHA-256: us `e7be4240cf57987926673708f09233be1ab6bdf35acc7b86bd32a263f197a2a7`, ch `ac676cd39d7032988598ef2dd73f6bebcd767738e3e469705d6a437835ac485c`, sy `04c5e853ade8f2e5585a3c42e9c1a1a80248125acf6a44afa85e9bbf36cd96c5`, tr `256a1d6afbedb9f731566982331a1cd1ad14aba211b8a61d338855879505e74f`, fr `a526851c372e3372b1596be71af355ea72b1650bbc4c06e6e2c226900d3de6cc`, es `f9cfaff858e95f830733ade9591037b5322dfb5827a53b70956a3d190bb49b9a`, it `9fa88118818d9b64838f578e2babcca3d0630aed21b5c33b34aff7ac5ce506bc`, pt `a7a2cf0b44aaaaf4f3bdc0ee0fa308ec7085bdfedd3f72da1473d43fd2a569fb`, gr `a184070f7678b06777be8ac38cb05ba41829591a6dac9b64b2b72db66aec82f5` | MIT (`src/ContextIndex.Web/wwwroot/lib/flag-icons/LICENSE.txt`) | bandiere del selettore della lingua, ospitate localmente in `src/ContextIndex.Web/wwwroot/lib/flag-icons` (nessuna CDN; Windows non visualizza le emoji delle bandiere) |
| Cytoscape.js 3.34.4 (`dist/cytoscape.esm.min.mjs` del pacchetto npm, senza modifiche, come `cytoscape.esm.min.js`; SHA-256 `0d7e373a706f0f01d6fb7a6ccf04988c01307cee1c2f9bcc7b068e9f6b431e3f`) | MIT (`src/ContextIndex.Web/wwwroot/lib/cytoscape/LICENSE.txt`) | area di disegno del grafo nell'esploratore dell'architettura e del grafo, ospitata localmente in `src/ContextIndex.Web/wwwroot/lib/cytoscape` (nessuna CDN) |
| LLamaSharp 0.30.0 (SciSharp) | MIT | inferenza locale per la chat (`src/ContextIndex.Infrastructure.LlamaCpp`), caricato solo quando la Chat IA genera con un modello locale |
| LLamaSharp.Backend.Cpu 0.30.0: librerie native llama.cpp e ggml (ggml-org) compilate dal progetto LLamaSharp | MIT | inferenza su CPU (varianti AVX-512/AVX2/AVX/no-AVX su x64, ARM64, Metal su Apple Silicon); vengono copiati solo i file del runtime di destinazione |
| LLamaSharp.Backend.Vulkan.Windows 0.30.0 e LLamaSharp.Backend.Vulkan.Linux 0.30.0: librerie native llama.cpp e ggml con il backend Vulkan di ggml (ggml-org; gli shader SPIR-V incorporati fanno parte di ggml) compilate dal progetto LLamaSharp | MIT | inferenza su GPU su win-x64 e linux-x64 tramite il loader Vulkan del driver GPU (non distribuito: `vulkan-1.dll` / `libvulkan.so.1` sono inclusi nel driver); vengono copiati solo i file del runtime di destinazione; non inclusi nell'immagine del container |
| CommunityToolkit.HighPerformance, System.Linq.Async, Microsoft.Extensions.AI.Abstractions (dipendenze di LLamaSharp) | MIT | runtime della chat |
| libgomp1 (runtime GCC OpenMP, pacchetto Ubuntu installato nell'immagine del container; base `mcr.microsoft.com/dotnet/aspnet:11.0`, Ubuntu 26.04) | GPL-3.0 con GCC Runtime Library Exception | richiesto dalle librerie llama.cpp per Linux; non incluso negli archivi dell'applicazione (pacchetto di sistema) |
| Evidenziazione della sintassi nelle risposte della chat (`src/ContextIndex.Web/Components/Shared/CodeHighlighter.cs`) | codice proprio (CISAL 1.1) | non viene utilizzato alcun evidenziatore di terze parti |

**Modelli di embedding (non distribuiti, scaricati su richiesta da un amministratore, revisioni fissate, verificati tramite SHA-256):**

| Modello (ID catalogo) | Repository di origine @ revisione | Licenza |
|---|---|---|
| `multilingual-e5-small`, `multilingual-e5-small-fp16` | `Xenova/multilingual-e5-small` @ `761b726dd34fb83930e26aab4e9ac3899aa1fa78` (conversione ONNX di `intfloat/multilingual-e5-small`; `onnx/model_quantized.onnx` int8, `onnx/model_fp16.onnx` per il modello GPU facoltativo) | MIT |
| `embeddinggemma-300m` | `onnx-community/embeddinggemma-300m-ONNX` @ `5090578d9565bb06545b4552f76e6bc2c93e4a66` (di `google/embeddinggemma-300m`) | [Termini di utilizzo di Gemma](https://ai.google.dev/gemma/terms) e [Norme sugli usi vietati di Gemma](https://ai.google.dev/gemma/prohibited_use_policy) – mostrati nell'interfaccia; il download richiede l'accettazione esplicita (registrata nel registro di audit) |
| `qwen3-embedding-0.6b` | `onnx-community/Qwen3-Embedding-0.6B-ONNX` @ `c25a394dd583836952667c12f008335071b3f43d` (di `Qwen/Qwen3-Embedding-0.6B`) | Apache-2.0 |
| `bge-m3` | `BAAI/bge-m3` @ `5617a9f61b028005a4858fdac845db406aefb181` | MIT |
| `snowflake-arctic-embed-l-v2.0` | `Snowflake/snowflake-arctic-embed-l-v2.0` @ `ac6544c8a46e00af67e330e85a9028c66b8cfd9a` | Apache-2.0 |

**Modelli di chat (non distribuiti, scaricati su richiesta da un amministratore dopo l'accettazione della licenza (registrata nel registro di audit), revisioni fissate, verificati tramite SHA-256; ContextIndex non esegue nulla da questi repository):**

| Modello (ID catalogo) | Repository di origine @ revisione, file | Licenza |
|---|---|---|
| `qwen3-4b-q4km` | `Qwen/Qwen3-4B-GGUF` @ `bc640142c66e1fdd12af0bd68f40445458f3869b`, `Qwen3-4B-Q4_K_M.gguf` (2.497.280.256 byte) | Apache-2.0 |
| `qwen3-8b-q4km` | `Qwen/Qwen3-8B-GGUF` @ `7c41481f57cb95916b40956ab2f0b139b296d974`, `Qwen3-8B-Q4_K_M.gguf` (5.027.783.488 byte; SHA-256 `d98cdcbd03e17ce47681435b5150e34c1417f50b5c0019dd560e4882c5745785`) | Apache-2.0 |
| `qwen3-1.7b-q8` | `Qwen/Qwen3-1.7B-GGUF` @ `90862c4b9d2787eaed51d12237eafdfe7c5f6077`, `Qwen3-1.7B-Q8_0.gguf` (1.834.426.016 byte; SHA-256 `061b54daade076b5d3362dac252678d17da8c68f07560be70818cace6590cb1a`) | Apache-2.0 |
| `gemma-3-4b-it-q4km` | `ggml-org/gemma-3-4b-it-GGUF` @ `d0976223747697cb51e056d85c532013931fe52e`, `gemma-3-4b-it-Q4_K_M.gguf` (2.489.757.856 byte; conversione di `google/gemma-3-4b-it`) | [Termini di utilizzo di Gemma](https://ai.google.dev/gemma/terms) e [Norme sugli usi vietati di Gemma](https://ai.google.dev/gemma/prohibited_use_policy) |
| `phi-4-mini-instruct-q4km` | `unsloth/Phi-4-mini-instruct-GGUF` @ `78eb92a46fc37e6b524df991ed9aca9bc6aa7b80`, `Phi-4-mini-instruct-Q4_K_M.gguf` (2.491.874.272 byte; quantizzazione di `microsoft/Phi-4-mini-instruct`) | MIT |
| `granite-4.0-micro-q4km` | `ibm-granite/granite-4.0-micro-GGUF` @ `55cded3dcb8ab9f0fdd5373f4e960ffb7fda1c61`, `granite-4.0-micro-Q4_K_M.gguf` (2.099.502.528 byte) | Apache-2.0 |
| `granite-3.3-2b-instruct-q4km` | `ibm-granite/granite-3.3-2b-instruct-GGUF` @ `7cdf86ccd1f1bb3491c9b7017b033f2e51367397`, `granite-3.3-2b-instruct-Q4_K_M.gguf` (1.545.303.328 byte) | Apache-2.0 |
| `qwen2.5-0.5b-instruct-q4km` | `Qwen/Qwen2.5-0.5B-Instruct-GGUF` @ `9217f5db79a29953eb74d5343926648285ec7e67`, `qwen2.5-0.5b-instruct-q4_k_m.gguf` (491.400.032 byte) | Apache-2.0 |
| `qwen3-vl-2b-instruct-q4km` | `Qwen/Qwen3-VL-2B-Instruct-GGUF` @ `52d6c8ffea26cc873ac5ad116f8631268d7eb503`, `Qwen3VL-2B-Instruct-Q4_K_M.gguf` (1.107.409.952 byte; SHA-256 `089d75c52f4b7ffc56ba998ffc50aae89fcafc755f9e7208aacca281dca6c2ae`) + `mmproj-Qwen3VL-2B-Instruct-Q8_0.gguf` (445.053.216 byte; SHA-256 `f9a68fabba69c3b81e153367b2c7521030b0fa8bb0de400c9599c8e6725f9c82`) | Apache-2.0 |
| `qwen3-vl-8b-instruct-q4km` | `Qwen/Qwen3-VL-8B-Instruct-GGUF` @ `f982a07559d4a2f6c8744d840bf6fccab30eea96`, `Qwen3VL-8B-Instruct-Q4_K_M.gguf` (5.027.784.800 byte; SHA-256 `67d1659bfe71b89d50b45a4ad1a9e5b997e5bb16ce5da66a6a6167abd569e9e2`) + `mmproj-Qwen3VL-8B-Instruct-Q8_0.gguf` (752.289.728 byte; SHA-256 `c6ba85508d82f42590e6eb77d5340369ab6fecf107a7561d809523d8aa5f3bfd`) | Apache-2.0 |

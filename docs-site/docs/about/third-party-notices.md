---
title: "Third-party notices"
description: "Third-party components that ship with ContextIndex, with their licenses."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

The libraries, native runtimes, fonts and icons that ship with ContextIndex, and the models an administrator can download, with their
licenses. The authoritative list is
[`THIRD-PARTY-NOTICES.md`](https://github.com/context-index/ContextIndex/blob/main/THIRD-PARTY-NOTICES.md) in the repository; it is
also part of every release archive. This page shows the same content for this version.

ContextIndex is source-available under the ContextIndex Source Available License (CISAL) 1.1 (`LICENSE.md`). It uses the following third-party components:

> This product contains ContextIndex Engine, copyright © 2026 Husam Ebish, used under the ContextIndex Engine Source Available License 1.0.

| Component | License | Use |
|---|---|---|
| .NET, ASP.NET Core, EF Core, Microsoft.Data.Sqlite, System.Numerics.Tensors | MIT | runtime, web, persistence |
| Npgsql, Npgsql.EntityFrameworkCore.PostgreSQL, Pgvector | PostgreSQL / MIT | PostgreSQL provider |
| Dapper | Apache-2.0 | data access |
| ModelContextProtocol (C# SDK) | Apache-2.0 (package license; contributions not yet relicensed remain MIT) | MCP server |
| Scalar.AspNetCore | MIT | interactive API docs |
| OpenIddict (AspNetCore, EntityFrameworkCore) | Apache-2.0 | OAuth 2.1 authorization server for remote MCP clients, identity data model |
| Markdig | BSD-2-Clause | Markdown parsing |
| ZXing.Net 0.16.11 (Michael Jahn, https://github.com/micjahn/ZXing.Net) | Apache-2.0 | QR codes of the donation links on the *Support ContextIndex* page, encoded locally |
| Otp.NET 1.4.1 (Kyle Spearrin, https://github.com/kspearrin/Otp.NET) | MIT | time-based one-time codes (RFC 6238) of authenticator apps, computed locally |
| YamlDotNet | MIT | front matter |
| ContextIndex Engine 0.1.0-dev.cd8325f: ContextIndex.Engine, ContextIndex.Engine.Analyzers.Pdf, ContextIndex.Engine.Analyzers.Documents, ContextIndex.Engine.WebSearch, ContextIndex.Engine.Models, ContextIndex.Engine.Embeddings.Onnx, ContextIndex.Engine.Store.Sqlite, ContextIndex.Engine.Store.PostgreSql, ContextIndex.Engine.Chat, ContextIndex.Engine.Chat.LlamaCpp, ContextIndex.Engine.Abstractions (Copyright © 2026 Husam Ebish, https://github.com/context-index/ContextIndex-Engine) | ContextIndex Engine Source Available License 1.0 (`LICENSES/LicenseRef-ContextIndex-Engine-1.0.md`) | text of PDF attachments (read in a separate process with limits) and of Word, PowerPoint and Excel attachments; text decoding of indexed files (encoding, binary and generated files); web searches and the text of result pages in the chat; installation of the embedding models; tokenizers, pooling and CPU computation of the local embedding models; text answers of the local chat models (llama.cpp); search index of a project (in testing, off by default) |
| AngleSharp | MIT | HTML/SVG parsing |
| Microsoft.CodeAnalysis (Roslyn) | MIT | C# analysis |
| Microsoft.SqlServer.TransactSql.ScriptDom | MIT | T-SQL parsing |
| TreeSitter.DotNet 1.3.0 (Copyright 2025 Marius Greuel, https://github.com/mariusgreuel/tree-sitter-dotnet-bindings): .NET bindings and the native Tree-sitter runtime 0.26.3 (https://github.com/tree-sitter/tree-sitter, Copyright (c) 2018 Max Brunsfeld) built for each platform | MIT | syntax trees of TypeScript, JavaScript, Vue and Svelte scripts, Python, Java, Go, Rust, PHP, Ruby, C, C++, Scala, shell scripts, Haskell and Julia (docs/ANALYZERS.md, "Tree-sitter"); only the target platform's runtime and the grammars below are shipped, the package's other grammars are not |
| Tree-sitter grammars as built by TreeSitter.DotNet 1.3.0: tree-sitter-typescript (TypeScript and TSX, commit 75b3874; Copyright (c) 2017 Max Brunsfeld), tree-sitter-javascript (58404d8; Copyright (c) 2014 Max Brunsfeld), tree-sitter-python (26855ea; Copyright (c) 2016 Max Brunsfeld), tree-sitter-java (e10607b; Copyright (c) 2017 Ayman Nadeem), tree-sitter-go (2346a3a; Copyright (c) 2014 Max Brunsfeld), tree-sitter-rust (261b202; Copyright (c) 2017 Maxim Sokolov), tree-sitter-php (7d07b41; Copyright (c) 2017 Josh Vera, GitHub), tree-sitter-ruby (89bd7a8; Copyright (c) 2016 Rob Rix), tree-sitter-c (ae19b67; Copyright (c) 2014 Max Brunsfeld), tree-sitter-cpp (12bd6f7; Copyright (c) 2014 Max Brunsfeld), tree-sitter-scala (97aead1; Copyright (c) 2018 Max Brunsfeld and GitHub), tree-sitter-bash (a06c2e4; Copyright (c) 2017 Max Brunsfeld), tree-sitter-haskell (0975ef7; Copyright (c) 2014 Max Brunsfeld), tree-sitter-julia (e0f9dcd; Copyright (c) 2018 Max Brunsfeld, GitHub), all from https://github.com/tree-sitter (commits as pinned by TreeSitter.DotNet 1.3.0) | MIT | parsing tables of these languages (native libraries `tree-sitter-*`; the package's other grammars are not shipped) |
| Microsoft.ML.OnnxRuntime | MIT | local embedding inference |
| Microsoft.ML.OnnxRuntime.Gpu.Linux (the Linux x64 release archive, the container image for `linux/amd64` and builds on Linux x64, unless made with `-p:ContextIndexOnnxGpuCore=false`) | MIT | the ONNX Runtime core and provider-bridge library of the CUDA-capable build, so that the CUDA provider of the NVIDIA acceleration plugin can be paired with them; the package's CUDA and TensorRT providers are not distributed (the plugin downloads its provider) |
| Microsoft.ML.OnnxRuntime.DirectML (the Windows release archives and builds on Windows, unless made with `-p:ContextIndexDirectML=false`) | MIT | GPU embedding inference; uses the `DirectML.dll` that ships with Windows. The DirectML redistributable package (`Microsoft.AI.DirectML`, Microsoft Software License Terms) is restored but excluded from the output and not distributed; on Windows 10 an administrator can download it from nuget.org at runtime after accepting its license (shown from the package), which keeps `DirectML.dll` and the license in the data directory. |
| PDFsharp / MigraDoc 6.2.x | MIT | PDF reports (6.5 and later are AGPL-3.0 or commercial; do not upgrade without a license decision) |
| OpenTelemetry .NET | Apache-2.0 | telemetry (optional) |
| MailKit 5.0.0 and its dependency MimeKit.Core 5.0.0 (Jeffrey Stedfast, https://github.com/jstedfast/MailKit; since 5.0 without BouncyCastle) | MIT | e-mail notifications over SMTP (STARTTLS / TLS) |
| Noto Sans fonts (embedded in reports) | SIL Open Font License 1.1 (`src/ContextIndex.Modules.Reports/Fonts/OFL.txt`) | PDF rendering (Latin, Greek, Cyrillic) |
| Noto Sans Arabic Regular 2.013 (hinted static TTF from notofonts, embedded in reports) | SIL Open Font License 1.1 (`src/ContextIndex.Modules.Reports/Fonts/OFL-NotoSansArabic.txt`) | PDF rendering of Arabic text |
| Inter, JetBrains Mono (variable web-font subsets latin, latin-ext and greek), Space Grotesk (latin, latin-ext; variable weight 300–700; Copyright 2020 The Space Grotesk Project Authors, https://github.com/floriankarsten/space-grotesk), as distributed by Google Fonts | SIL Open Font License 1.1 (`src/ContextIndex.Web/wwwroot/fonts/OFL-*.txt`) | self-hosted web UI fonts (`src/ContextIndex.Web/wwwroot/fonts`); Space Grotesk SemiBold sets the brand wordmark (`docs/brand`) and display headings |
| Noto Sans Arabic (variable web-font subset arabic, Google Fonts v33, `noto-sans-arabic.woff2`; SHA-256 `ce85091f020920b65762b387b194ef59457ea5b25b760f2dcc35240a94bb8669`), Copyright 2022 The Noto Project Authors | SIL Open Font License 1.1 (`src/ContextIndex.Web/wwwroot/fonts/OFL-NotoSansArabic.txt`) | Arabic UI language, self-hosted (`src/ContextIndex.Web/wwwroot/fonts`) |
| flag-icons 7.6.0 (lipis/flag-icons, https://github.com/lipis/flag-icons; npm package `flag-icons`): nine 4:3 flags copied unmodified from `flags/4x3/` (`us`, `ch`, `sy`, `tr`, `fr`, `es`, `it`, `pt`, `gr`); `sy.svg` is the current flag of Syria (green-white-black with three red stars, adopted 2025). SHA-256: us `e7be4240cf57987926673708f09233be1ab6bdf35acc7b86bd32a263f197a2a7`, ch `ac676cd39d7032988598ef2dd73f6bebcd767738e3e469705d6a437835ac485c`, sy `04c5e853ade8f2e5585a3c42e9c1a1a80248125acf6a44afa85e9bbf36cd96c5`, tr `256a1d6afbedb9f731566982331a1cd1ad14aba211b8a61d338855879505e74f`, fr `a526851c372e3372b1596be71af355ea72b1650bbc4c06e6e2c226900d3de6cc`, es `f9cfaff858e95f830733ade9591037b5322dfb5827a53b70956a3d190bb49b9a`, it `9fa88118818d9b64838f578e2babcca3d0630aed21b5c33b34aff7ac5ce506bc`, pt `a7a2cf0b44aaaaf4f3bdc0ee0fa308ec7085bdfedd3f72da1473d43fd2a569fb`, gr `a184070f7678b06777be8ac38cb05ba41829591a6dac9b64b2b72db66aec82f5` | MIT (`src/ContextIndex.Web/wwwroot/lib/flag-icons/LICENSE.txt`) | flags of the language picker, self-hosted under `src/ContextIndex.Web/wwwroot/lib/flag-icons` (no CDN; Windows does not render flag emoji) |
| Cytoscape.js 3.34.4 (`dist/cytoscape.esm.min.mjs` of the npm package, unmodified, as `cytoscape.esm.min.js`; SHA-256 `0d7e373a706f0f01d6fb7a6ccf04988c01307cee1c2f9bcc7b068e9f6b431e3f`) | MIT (`src/ContextIndex.Web/wwwroot/lib/cytoscape/LICENSE.txt`) | graph canvas of the architecture and graph explorer, self-hosted under `src/ContextIndex.Web/wwwroot/lib/cytoscape` (no CDN) |
| LLamaSharp 0.30.0 (SciSharp) | MIT | local chat inference (`src/ContextIndex.Infrastructure.LlamaCpp`), loaded only when the AI chat generates with a local model |
| LLamaSharp.Backend.Cpu 0.30.0: native llama.cpp and ggml libraries (ggml-org) built by the LLamaSharp project | MIT | CPU inference (AVX-512/AVX2/AVX/no-AVX variants on x64, ARM64, Metal on Apple Silicon); only the target runtime's files are copied |
| LLamaSharp.Backend.Vulkan.Windows 0.30.0 and LLamaSharp.Backend.Vulkan.Linux 0.30.0: native llama.cpp and ggml libraries with ggml's Vulkan backend (ggml-org; its embedded SPIR-V shaders are part of ggml) built by the LLamaSharp project | MIT | GPU inference on win-x64 and linux-x64 through the GPU driver's Vulkan loader (not shipped: `vulkan-1.dll` / `libvulkan.so.1` come with the driver); only the target runtime's files are copied, not in the container image |
| CommunityToolkit.HighPerformance, System.Linq.Async, Microsoft.Extensions.AI.Abstractions (dependencies of LLamaSharp) | MIT | chat runtime |
| libgomp1 (GCC OpenMP runtime, Ubuntu package installed in the container image; base `mcr.microsoft.com/dotnet/aspnet:11.0`, Ubuntu 26.04) | GPL-3.0 with the GCC Runtime Library Exception | required by the Linux llama.cpp libraries; not bundled in the application archives (system package) |
| Syntax highlighting of chat answers (`src/ContextIndex.Web/Components/Shared/CodeHighlighter.cs`) | own code (CISAL 1.1) | no third-party highlighter is used |

**Embedding models (not distributed, downloaded on demand by an administrator, pinned revisions, verified by SHA-256):**

| Model (catalog id) | Source repository @ revision | License |
|---|---|---|
| `multilingual-e5-small`, `multilingual-e5-small-fp16` | `Xenova/multilingual-e5-small` @ `761b726dd34fb83930e26aab4e9ac3899aa1fa78` (ONNX conversion of `intfloat/multilingual-e5-small`; `onnx/model_quantized.onnx` int8, `onnx/model_fp16.onnx` for the optional GPU model) | MIT |
| `embeddinggemma-300m` | `onnx-community/embeddinggemma-300m-ONNX` @ `5090578d9565bb06545b4552f76e6bc2c93e4a66` (of `google/embeddinggemma-300m`) | [Gemma Terms of Use](https://ai.google.dev/gemma/terms) and [Gemma Prohibited Use Policy](https://ai.google.dev/gemma/prohibited_use_policy) – shown in the UI; downloading requires explicit acceptance (audited) |
| `qwen3-embedding-0.6b` | `onnx-community/Qwen3-Embedding-0.6B-ONNX` @ `c25a394dd583836952667c12f008335071b3f43d` (of `Qwen/Qwen3-Embedding-0.6B`) | Apache-2.0 |
| `bge-m3` | `BAAI/bge-m3` @ `5617a9f61b028005a4858fdac845db406aefb181` | MIT |
| `snowflake-arctic-embed-l-v2.0` | `Snowflake/snowflake-arctic-embed-l-v2.0` @ `ac6544c8a46e00af67e330e85a9028c66b8cfd9a` | Apache-2.0 |

**Chat models (not distributed, downloaded on demand by an administrator after accepting the license (audited), pinned revisions, verified by SHA-256; ContextIndex executes nothing from these repositories):**

| Model (catalog id) | Source repository @ revision, file | License |
|---|---|---|
| `qwen3-4b-q4km` | `Qwen/Qwen3-4B-GGUF` @ `bc640142c66e1fdd12af0bd68f40445458f3869b`, `Qwen3-4B-Q4_K_M.gguf` (2,497,280,256 bytes) | Apache-2.0 |
| `qwen3-8b-q4km` | `Qwen/Qwen3-8B-GGUF` @ `7c41481f57cb95916b40956ab2f0b139b296d974`, `Qwen3-8B-Q4_K_M.gguf` (5,027,783,488 bytes; SHA-256 `d98cdcbd03e17ce47681435b5150e34c1417f50b5c0019dd560e4882c5745785`) | Apache-2.0 |
| `qwen3-1.7b-q8` | `Qwen/Qwen3-1.7B-GGUF` @ `90862c4b9d2787eaed51d12237eafdfe7c5f6077`, `Qwen3-1.7B-Q8_0.gguf` (1,834,426,016 bytes; SHA-256 `061b54daade076b5d3362dac252678d17da8c68f07560be70818cace6590cb1a`) | Apache-2.0 |
| `gemma-3-4b-it-q4km` | `ggml-org/gemma-3-4b-it-GGUF` @ `d0976223747697cb51e056d85c532013931fe52e`, `gemma-3-4b-it-Q4_K_M.gguf` (2,489,757,856 bytes; conversion of `google/gemma-3-4b-it`) | [Gemma Terms of Use](https://ai.google.dev/gemma/terms) and [Gemma Prohibited Use Policy](https://ai.google.dev/gemma/prohibited_use_policy) |
| `phi-4-mini-instruct-q4km` | `unsloth/Phi-4-mini-instruct-GGUF` @ `78eb92a46fc37e6b524df991ed9aca9bc6aa7b80`, `Phi-4-mini-instruct-Q4_K_M.gguf` (2,491,874,272 bytes; quantization of `microsoft/Phi-4-mini-instruct`) | MIT |
| `granite-4.0-micro-q4km` | `ibm-granite/granite-4.0-micro-GGUF` @ `55cded3dcb8ab9f0fdd5373f4e960ffb7fda1c61`, `granite-4.0-micro-Q4_K_M.gguf` (2,099,502,528 bytes) | Apache-2.0 |
| `granite-3.3-2b-instruct-q4km` | `ibm-granite/granite-3.3-2b-instruct-GGUF` @ `7cdf86ccd1f1bb3491c9b7017b033f2e51367397`, `granite-3.3-2b-instruct-Q4_K_M.gguf` (1,545,303,328 bytes) | Apache-2.0 |
| `qwen2.5-0.5b-instruct-q4km` | `Qwen/Qwen2.5-0.5B-Instruct-GGUF` @ `9217f5db79a29953eb74d5343926648285ec7e67`, `qwen2.5-0.5b-instruct-q4_k_m.gguf` (491,400,032 bytes) | Apache-2.0 |
| `qwen3-vl-2b-instruct-q4km` | `Qwen/Qwen3-VL-2B-Instruct-GGUF` @ `52d6c8ffea26cc873ac5ad116f8631268d7eb503`, `Qwen3VL-2B-Instruct-Q4_K_M.gguf` (1,107,409,952 bytes; SHA-256 `089d75c52f4b7ffc56ba998ffc50aae89fcafc755f9e7208aacca281dca6c2ae`) + `mmproj-Qwen3VL-2B-Instruct-Q8_0.gguf` (445,053,216 bytes; SHA-256 `f9a68fabba69c3b81e153367b2c7521030b0fa8bb0de400c9599c8e6725f9c82`) | Apache-2.0 |
| `qwen3-vl-8b-instruct-q4km` | `Qwen/Qwen3-VL-8B-Instruct-GGUF` @ `f982a07559d4a2f6c8744d840bf6fccab30eea96`, `Qwen3VL-8B-Instruct-Q4_K_M.gguf` (5,027,784,800 bytes; SHA-256 `67d1659bfe71b89d50b45a4ad1a9e5b997e5bb16ce5da66a6a6167abd569e9e2`) + `mmproj-Qwen3VL-8B-Instruct-Q8_0.gguf` (752,289,728 bytes; SHA-256 `c6ba85508d82f42590e6eb77d5340369ab6fecf107a7561d809523d8aa5f3bfd`) | Apache-2.0 |

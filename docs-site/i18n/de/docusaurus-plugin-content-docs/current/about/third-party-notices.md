---
title: "Hinweise zu Drittanbietern"
description: "Mit ContextIndex ausgelieferte Drittanbieterkomponenten und ihre Lizenzen."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Die mit ContextIndex ausgelieferten Bibliotheken, nativen Laufzeitumgebungen, Schriftarten und Symbole sowie die Modelle, die ein Administrator herunterladen kann, mit ihren
Lizenzen. Die massgebliche Liste ist
[`THIRD-PARTY-NOTICES.md`](https://github.com/context-index/ContextIndex/blob/main/THIRD-PARTY-NOTICES.md) im Repository; sie ist
auch Bestandteil jedes Release-Archivs. Diese Seite zeigt denselben Inhalt für diese Version.

ContextIndex ist unter der ContextIndex Source Available License (CISAL) 1.1 (`LICENSE.md`) mit einsehbarem Quellcode verfügbar. Es verwendet die folgenden Drittanbieterkomponenten:

> This product contains ContextIndex Engine, copyright © 2026 Husam Ebish, used under the ContextIndex Engine Source Available License 1.0.

| Komponente | Lizenz | Verwendung |
|---|---|---|
| .NET, ASP.NET Core, EF Core, Microsoft.Data.Sqlite, System.Numerics.Tensors | MIT | Laufzeitumgebung, Web, Persistenz |
| Npgsql, Npgsql.EntityFrameworkCore.PostgreSQL, Pgvector | PostgreSQL / MIT | PostgreSQL-Provider |
| Dapper | Apache-2.0 | Datenzugriff |
| ModelContextProtocol (C# SDK) | Apache-2.0 (Paketlizenz; noch nicht neu lizenzierte Beiträge bleiben unter MIT) | MCP-Server |
| Scalar.AspNetCore | MIT | interaktive API-Dokumentation |
| OpenIddict (AspNetCore, EntityFrameworkCore) | Apache-2.0 | OAuth 2.1-Autorisierungsserver für Remote-MCP-Clients, Identitätsdatenmodell |
| Markdig | BSD-2-Clause | Markdown-Parsing |
| ZXing.Net 0.16.11 (Michael Jahn, https://github.com/micjahn/ZXing.Net) | Apache-2.0 | QR-Codes der Spendenlinks auf der Seite *ContextIndex unterstützen*, lokal kodiert |
| Otp.NET 1.4.1 (Kyle Spearrin, https://github.com/kspearrin/Otp.NET) | MIT | zeitbasierte Einmalcodes (RFC 6238) von Authenticator-Apps, lokal berechnet |
| YamlDotNet | MIT | Front Matter |
| ContextIndex Engine 0.1.0-dev.cd8325f: ContextIndex.Engine, ContextIndex.Engine.Analyzers.Pdf, ContextIndex.Engine.Analyzers.Documents, ContextIndex.Engine.WebSearch, ContextIndex.Engine.Models, ContextIndex.Engine.Embeddings.Onnx, ContextIndex.Engine.Store.Sqlite, ContextIndex.Engine.Store.PostgreSql, ContextIndex.Engine.Chat, ContextIndex.Engine.Chat.LlamaCpp, ContextIndex.Engine.Abstractions (Copyright © 2026 Husam Ebish, https://github.com/context-index/ContextIndex-Engine) | ContextIndex Engine Source Available License 1.0 (`LICENSES/LicenseRef-ContextIndex-Engine-1.0.md`) | Text von PDF-Anhängen (in einem eigenen Prozess mit Grenzen gelesen) und von Word-, PowerPoint- und Excel-Anhängen; Textdecodierung der indizierten Dateien (Codierung, Binärdateien und generierte Dateien); Websuchen und Text der Ergebnisseiten im Chat; Installation der Embedding-Modelle; Tokenizer, Pooling und CPU-Berechnung der lokalen Embedding-Modelle; Textantworten der lokalen Chat-Modelle (llama.cpp); Suchindex eines Projekts (in Erprobung, standardmässig aus) |
| AngleSharp | MIT | HTML/SVG-Parsing |
| Microsoft.CodeAnalysis (Roslyn) | MIT | C#-Analyse |
| Microsoft.SqlServer.TransactSql.ScriptDom | MIT | T-SQL-Parsing |
| TreeSitter.DotNet 1.3.0 (Copyright 2025 Marius Greuel, https://github.com/mariusgreuel/tree-sitter-dotnet-bindings): .NET-Bindings und die für jede Plattform erstellte native Tree-sitter-Laufzeitumgebung 0.26.3 (https://github.com/tree-sitter/tree-sitter, Copyright (c) 2018 Max Brunsfeld) | MIT | Syntaxbäume von TypeScript, JavaScript, Vue- und Svelte-Skripten, Python, Java, Go, Rust, PHP, Ruby, C, C++, Scala, Shell-Skripten, Haskell und Julia (docs/ANALYZERS.md, „Tree-sitter“); nur die Laufzeitumgebung der Zielplattform und die unten aufgeführten Grammatiken werden ausgeliefert, die übrigen Grammatiken des Pakets nicht |
| Tree-sitter-Grammatiken, wie von TreeSitter.DotNet 1.3.0 erstellt: tree-sitter-typescript (TypeScript und TSX, Commit 75b3874; Copyright (c) 2017 Max Brunsfeld), tree-sitter-javascript (58404d8; Copyright (c) 2014 Max Brunsfeld), tree-sitter-python (26855ea; Copyright (c) 2016 Max Brunsfeld), tree-sitter-java (e10607b; Copyright (c) 2017 Ayman Nadeem), tree-sitter-go (2346a3a; Copyright (c) 2014 Max Brunsfeld), tree-sitter-rust (261b202; Copyright (c) 2017 Maxim Sokolov), tree-sitter-php (7d07b41; Copyright (c) 2017 Josh Vera, GitHub), tree-sitter-ruby (89bd7a8; Copyright (c) 2016 Rob Rix), tree-sitter-c (ae19b67; Copyright (c) 2014 Max Brunsfeld), tree-sitter-cpp (12bd6f7; Copyright (c) 2014 Max Brunsfeld), tree-sitter-scala (97aead1; Copyright (c) 2018 Max Brunsfeld und GitHub), tree-sitter-bash (a06c2e4; Copyright (c) 2017 Max Brunsfeld), tree-sitter-haskell (0975ef7; Copyright (c) 2014 Max Brunsfeld), tree-sitter-julia (e0f9dcd; Copyright (c) 2018 Max Brunsfeld, GitHub), alle von https://github.com/tree-sitter (Commits wie von TreeSitter.DotNet 1.3.0 festgelegt) | MIT | Parsing-Tabellen dieser Sprachen (native Bibliotheken `tree-sitter-*`; die übrigen Grammatiken des Pakets werden nicht ausgeliefert) |
| Microsoft.ML.OnnxRuntime | MIT | lokale Embedding-Inferenz |
| Microsoft.ML.OnnxRuntime.Gpu.Linux (das Linux-x64-Release-Archiv, das Container-Image für `linux/amd64` und Builds unter Linux x64, ausser mit `-p:ContextIndexOnnxGpuCore=false` gebaut) | MIT | Kern und Provider-Bridge-Bibliothek der ONNX Runtime des CUDA-fähigen Builds, damit sich der CUDA-Provider des NVIDIA-Beschleunigungs-Plugins mit ihnen paaren lässt; der CUDA- und der TensorRT-Provider des Pakets werden nicht ausgeliefert (das Plugin lädt seinen Provider herunter) |
| Microsoft.ML.OnnxRuntime.DirectML (die Windows-Release-Archive und Builds unter Windows, ausser mit `-p:ContextIndexDirectML=false` gebaut) | MIT | GPU-Embedding-Inferenz; verwendet die mit Windows ausgelieferte `DirectML.dll`. Das weiterverteilbare DirectML-Paket (`Microsoft.AI.DirectML`, Microsoft Software License Terms) wird wiederhergestellt, ist aber von der Ausgabe ausgeschlossen und wird nicht ausgeliefert; unter Windows 10 kann ein Administrator es zur Laufzeit von nuget.org herunterladen, nachdem er seine Lizenz (aus dem Paket angezeigt) akzeptiert hat. Dabei werden `DirectML.dll` und die Lizenz im Datenverzeichnis abgelegt. |
| PDFsharp / MigraDoc 6.2.x | MIT | PDF-Berichte (6.5 und spätere Versionen stehen unter AGPL-3.0 oder einer kommerziellen Lizenz; führe kein Upgrade ohne Lizenzentscheidung durch) |
| OpenTelemetry .NET | Apache-2.0 | Telemetrie (optional) |
| MailKit 5.0.0 und seine Abhängigkeit MimeKit.Core 5.0.0 (Jeffrey Stedfast, https://github.com/jstedfast/MailKit; seit 5.0 ohne BouncyCastle) | MIT | E-Mail-Benachrichtigungen über SMTP (STARTTLS / TLS) |
| Noto-Sans-Schriftarten (in Berichte eingebettet) | SIL Open Font License 1.1 (`src/ContextIndex.Modules.Reports/Fonts/OFL.txt`) | PDF-Darstellung (Lateinisch, Griechisch, Kyrillisch) |
| Noto Sans Arabic Regular 2.013 (statische TTF mit Hinting von notofonts, in Berichte eingebettet) | SIL Open Font License 1.1 (`src/ContextIndex.Modules.Reports/Fonts/OFL-NotoSansArabic.txt`) | PDF-Darstellung arabischer Texte |
| Inter, JetBrains Mono (variable Webfont-Teilmengen latin, latin-ext und greek), Space Grotesk (latin, latin-ext; variable Schriftstärke 300–700; Copyright 2020 The Space Grotesk Project Authors, https://github.com/floriankarsten/space-grotesk), wie von Google Fonts bereitgestellt | SIL Open Font License 1.1 (`src/ContextIndex.Web/wwwroot/fonts/OFL-*.txt`) | selbst gehostete Schriftarten der Weboberfläche (`src/ContextIndex.Web/wwwroot/fonts`); Space Grotesk SemiBold wird für die Wortmarke (`docs/brand`) und hervorgehobene Überschriften verwendet |
| Noto Sans Arabic (variable Webfont-Teilmenge arabic, Google Fonts v33, `noto-sans-arabic.woff2`; SHA-256 `ce85091f020920b65762b387b194ef59457ea5b25b760f2dcc35240a94bb8669`), Copyright 2022 The Noto Project Authors | SIL Open Font License 1.1 (`src/ContextIndex.Web/wwwroot/fonts/OFL-NotoSansArabic.txt`) | arabische Oberflächensprache, selbst gehostet (`src/ContextIndex.Web/wwwroot/fonts`) |
| flag-icons 7.6.0 (lipis/flag-icons, https://github.com/lipis/flag-icons; npm-Paket `flag-icons`): neun unverändert aus `flags/4x3/` kopierte 4:3-Flaggen (`us`, `ch`, `sy`, `tr`, `fr`, `es`, `it`, `pt`, `gr`); `sy.svg` ist die aktuelle Flagge Syriens (grün-weiss-schwarz mit drei roten Sternen, 2025 eingeführt). SHA-256: us `e7be4240cf57987926673708f09233be1ab6bdf35acc7b86bd32a263f197a2a7`, ch `ac676cd39d7032988598ef2dd73f6bebcd767738e3e469705d6a437835ac485c`, sy `04c5e853ade8f2e5585a3c42e9c1a1a80248125acf6a44afa85e9bbf36cd96c5`, tr `256a1d6afbedb9f731566982331a1cd1ad14aba211b8a61d338855879505e74f`, fr `a526851c372e3372b1596be71af355ea72b1650bbc4c06e6e2c226900d3de6cc`, es `f9cfaff858e95f830733ade9591037b5322dfb5827a53b70956a3d190bb49b9a`, it `9fa88118818d9b64838f578e2babcca3d0630aed21b5c33b34aff7ac5ce506bc`, pt `a7a2cf0b44aaaaf4f3bdc0ee0fa308ec7085bdfedd3f72da1473d43fd2a569fb`, gr `a184070f7678b06777be8ac38cb05ba41829591a6dac9b64b2b72db66aec82f5` | MIT (`src/ContextIndex.Web/wwwroot/lib/flag-icons/LICENSE.txt`) | Flaggen der Sprachauswahl, selbst gehostet unter `src/ContextIndex.Web/wwwroot/lib/flag-icons` (kein CDN; Windows stellt keine Flaggen-Emojis dar) |
| Cytoscape.js 3.34.4 (`dist/cytoscape.esm.min.mjs` aus dem npm-Paket, unverändert, als `cytoscape.esm.min.js`; SHA-256 `0d7e373a706f0f01d6fb7a6ccf04988c01307cee1c2f9bcc7b068e9f6b431e3f`) | MIT (`src/ContextIndex.Web/wwwroot/lib/cytoscape/LICENSE.txt`) | Graph-Zeichenfläche des Architektur- & Graph-Explorers, selbst gehostet unter `src/ContextIndex.Web/wwwroot/lib/cytoscape` (kein CDN) |
| LLamaSharp 0.30.0 (SciSharp) | MIT | lokale Chat-Inferenz (`src/ContextIndex.Infrastructure.LlamaCpp`), wird nur geladen, wenn der KI-Chat mit einem lokalen Modell Antworten generiert |
| LLamaSharp.Backend.Cpu 0.30.0: native llama.cpp- und ggml-Bibliotheken (ggml-org), erstellt vom LLamaSharp-Projekt | MIT | CPU-Inferenz (AVX-512/AVX2/AVX/no-AVX-Varianten auf x64, ARM64, Metal auf Apple Silicon); nur die Dateien der Ziellaufzeitumgebung werden kopiert |
| LLamaSharp.Backend.Vulkan.Windows 0.30.0 und LLamaSharp.Backend.Vulkan.Linux 0.30.0: native llama.cpp- und ggml-Bibliotheken mit dem Vulkan-Backend von ggml (ggml-org; seine eingebetteten SPIR-V-Shader sind Teil von ggml), erstellt vom LLamaSharp-Projekt | MIT | GPU-Inferenz auf win-x64 und linux-x64 über den Vulkan-Loader des GPU-Treibers (nicht mitgeliefert: `vulkan-1.dll` / `libvulkan.so.1` sind Teil des Treibers); nur die Dateien der Ziellaufzeitumgebung werden kopiert, nicht im Container-Image enthalten |
| CommunityToolkit.HighPerformance, System.Linq.Async, Microsoft.Extensions.AI.Abstractions (Abhängigkeiten von LLamaSharp) | MIT | Chat-Laufzeitumgebung |
| libgomp1 (GCC-OpenMP-Laufzeitumgebung, im Container-Image installiertes Ubuntu-Paket; Basis `mcr.microsoft.com/dotnet/aspnet:11.0`, Ubuntu 26.04) | GPL-3.0 mit der GCC Runtime Library Exception | von den Linux-Bibliotheken von llama.cpp benötigt; nicht in den Anwendungsarchiven enthalten (Systempaket) |
| Syntaxhervorhebung von Chat-Antworten (`src/ContextIndex.Web/Components/Shared/CodeHighlighter.cs`) | eigener Code (CISAL 1.1) | es wird keine Drittanbieterkomponente zur Syntaxhervorhebung verwendet |

**Embedding-Modelle (nicht mitgeliefert, bei Bedarf von einem Administrator heruntergeladen, festgelegte Revisionen, mittels SHA-256 verifiziert):**

| Modell (Katalog-ID) | Quell-Repository @ Revision | Lizenz |
|---|---|---|
| `multilingual-e5-small`, `multilingual-e5-small-fp16` | `Xenova/multilingual-e5-small` @ `761b726dd34fb83930e26aab4e9ac3899aa1fa78` (ONNX-Konvertierung von `intfloat/multilingual-e5-small`; `onnx/model_quantized.onnx` int8, `onnx/model_fp16.onnx` für das optionale GPU-Modell) | MIT |
| `embeddinggemma-300m` | `onnx-community/embeddinggemma-300m-ONNX` @ `5090578d9565bb06545b4552f76e6bc2c93e4a66` (von `google/embeddinggemma-300m`) | [Gemma-Nutzungsbedingungen](https://ai.google.dev/gemma/terms) und [Gemma-Richtlinie zur unzulässigen Nutzung](https://ai.google.dev/gemma/prohibited_use_policy) – in der Benutzeroberfläche angezeigt; der Download erfordert eine ausdrückliche Zustimmung (im Audit-Protokoll erfasst) |
| `qwen3-embedding-0.6b` | `onnx-community/Qwen3-Embedding-0.6B-ONNX` @ `c25a394dd583836952667c12f008335071b3f43d` (von `Qwen/Qwen3-Embedding-0.6B`) | Apache-2.0 |
| `bge-m3` | `BAAI/bge-m3` @ `5617a9f61b028005a4858fdac845db406aefb181` | MIT |
| `snowflake-arctic-embed-l-v2.0` | `Snowflake/snowflake-arctic-embed-l-v2.0` @ `ac6544c8a46e00af67e330e85a9028c66b8cfd9a` | Apache-2.0 |

**Chat-Modelle (nicht mitgeliefert, bei Bedarf von einem Administrator nach Zustimmung zur Lizenz heruntergeladen (im Audit-Protokoll erfasst), festgelegte Revisionen, mittels SHA-256 verifiziert; ContextIndex führt nichts aus diesen Repositorys aus):**

| Modell (Katalog-ID) | Quell-Repository @ Revision, Datei | Lizenz |
|---|---|---|
| `qwen3-4b-q4km` | `Qwen/Qwen3-4B-GGUF` @ `bc640142c66e1fdd12af0bd68f40445458f3869b`, `Qwen3-4B-Q4_K_M.gguf` (2,497,280,256 bytes) | Apache-2.0 |
| `qwen3-8b-q4km` | `Qwen/Qwen3-8B-GGUF` @ `7c41481f57cb95916b40956ab2f0b139b296d974`, `Qwen3-8B-Q4_K_M.gguf` (5,027,783,488 bytes; SHA-256 `d98cdcbd03e17ce47681435b5150e34c1417f50b5c0019dd560e4882c5745785`) | Apache-2.0 |
| `qwen3-1.7b-q8` | `Qwen/Qwen3-1.7B-GGUF` @ `90862c4b9d2787eaed51d12237eafdfe7c5f6077`, `Qwen3-1.7B-Q8_0.gguf` (1,834,426,016 bytes; SHA-256 `061b54daade076b5d3362dac252678d17da8c68f07560be70818cace6590cb1a`) | Apache-2.0 |
| `gemma-3-4b-it-q4km` | `ggml-org/gemma-3-4b-it-GGUF` @ `d0976223747697cb51e056d85c532013931fe52e`, `gemma-3-4b-it-Q4_K_M.gguf` (2,489,757,856 bytes; Konvertierung von `google/gemma-3-4b-it`) | [Gemma-Nutzungsbedingungen](https://ai.google.dev/gemma/terms) und [Gemma-Richtlinie zur unzulässigen Nutzung](https://ai.google.dev/gemma/prohibited_use_policy) |
| `phi-4-mini-instruct-q4km` | `unsloth/Phi-4-mini-instruct-GGUF` @ `78eb92a46fc37e6b524df991ed9aca9bc6aa7b80`, `Phi-4-mini-instruct-Q4_K_M.gguf` (2,491,874,272 bytes; Quantisierung von `microsoft/Phi-4-mini-instruct`) | MIT |
| `granite-4.0-micro-q4km` | `ibm-granite/granite-4.0-micro-GGUF` @ `55cded3dcb8ab9f0fdd5373f4e960ffb7fda1c61`, `granite-4.0-micro-Q4_K_M.gguf` (2,099,502,528 bytes) | Apache-2.0 |
| `granite-3.3-2b-instruct-q4km` | `ibm-granite/granite-3.3-2b-instruct-GGUF` @ `7cdf86ccd1f1bb3491c9b7017b033f2e51367397`, `granite-3.3-2b-instruct-Q4_K_M.gguf` (1,545,303,328 bytes) | Apache-2.0 |
| `qwen2.5-0.5b-instruct-q4km` | `Qwen/Qwen2.5-0.5B-Instruct-GGUF` @ `9217f5db79a29953eb74d5343926648285ec7e67`, `qwen2.5-0.5b-instruct-q4_k_m.gguf` (491,400,032 bytes) | Apache-2.0 |
| `qwen3-vl-2b-instruct-q4km` | `Qwen/Qwen3-VL-2B-Instruct-GGUF` @ `52d6c8ffea26cc873ac5ad116f8631268d7eb503`, `Qwen3VL-2B-Instruct-Q4_K_M.gguf` (1,107,409,952 bytes; SHA-256 `089d75c52f4b7ffc56ba998ffc50aae89fcafc755f9e7208aacca281dca6c2ae`) + `mmproj-Qwen3VL-2B-Instruct-Q8_0.gguf` (445,053,216 bytes; SHA-256 `f9a68fabba69c3b81e153367b2c7521030b0fa8bb0de400c9599c8e6725f9c82`) | Apache-2.0 |
| `qwen3-vl-8b-instruct-q4km` | `Qwen/Qwen3-VL-8B-Instruct-GGUF` @ `f982a07559d4a2f6c8744d840bf6fccab30eea96`, `Qwen3VL-8B-Instruct-Q4_K_M.gguf` (5,027,784,800 bytes; SHA-256 `67d1659bfe71b89d50b45a4ad1a9e5b997e5bb16ce5da66a6a6167abd569e9e2`) + `mmproj-Qwen3VL-8B-Instruct-Q8_0.gguf` (752,289,728 bytes; SHA-256 `c6ba85508d82f42590e6eb77d5340369ab6fecf107a7561d809523d8aa5f3bfd`) | Apache-2.0 |

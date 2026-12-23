---
title: "Avisos de terceros"
description: "Componentes de terceros incluidos en ContextIndex, con sus licencias."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Las bibliotecas, los entornos de ejecución nativos, las fuentes y los iconos incluidos en ContextIndex, y los modelos que un administrador puede descargar, con sus
licencias. La lista de referencia se encuentra en
[`THIRD-PARTY-NOTICES.md`](https://github.com/context-index/ContextIndex/blob/main/THIRD-PARTY-NOTICES.md), en el repositorio; también se
incluye en cada archivo de versión. Esta página muestra el mismo contenido para esta versión.

ContextIndex es de código fuente disponible bajo la ContextIndex Source Available License (CISAL) 1.1 (`LICENSE.md`). Utiliza los siguientes componentes de terceros:

> This product contains ContextIndex Engine, copyright © 2026 Husam Ebish, used under the ContextIndex Engine Source Available License 1.0.

| Componente | Licencia | Uso |
|---|---|---|
| .NET, ASP.NET Core, EF Core, Microsoft.Data.Sqlite, System.Numerics.Tensors | MIT | entorno de ejecución, web, persistencia |
| Npgsql, Npgsql.EntityFrameworkCore.PostgreSQL, Pgvector | PostgreSQL / MIT | proveedor de PostgreSQL |
| Dapper | Apache-2.0 | acceso a datos |
| ModelContextProtocol (SDK de C#) | Apache-2.0 (licencia del paquete; las contribuciones cuya licencia aún no se ha cambiado siguen bajo MIT) | servidor MCP |
| Scalar.AspNetCore | MIT | documentación interactiva de la API |
| OpenIddict (AspNetCore, EntityFrameworkCore) | Apache-2.0 | servidor de autorización OAuth 2.1 para clientes MCP remotos, modelo de datos de identidad |
| Markdig | BSD-2-Clause | análisis de Markdown |
| ZXing.Net 0.16.11 (Michael Jahn, https://github.com/micjahn/ZXing.Net) | Apache-2.0 | códigos QR de los enlaces de donación de la página *Apoyar ContextIndex*, codificados localmente |
| Otp.NET 1.4.1 (Kyle Spearrin, https://github.com/kspearrin/Otp.NET) | MIT | códigos de un solo uso basados en tiempo (RFC 6238) de las aplicaciones de autenticación, calculados localmente |
| YamlDotNet | MIT | metadatos de cabecera |
| ContextIndex Engine 0.1.0-preview.3: ContextIndex.Engine, ContextIndex.Engine.Analyzers.Pdf, ContextIndex.Engine.Analyzers.Documents, ContextIndex.Engine.WebSearch, ContextIndex.Engine.Models, ContextIndex.Engine.Abstractions (Copyright © 2026 Husam Ebish, https://github.com/context-index/ContextIndex-Engine) | ContextIndex Engine Source Available License 1.0 (`LICENSES/LicenseRef-ContextIndex-Engine-1.0.md`) | texto de los adjuntos PDF (leído en un proceso aparte con límites) y de los adjuntos de Word, PowerPoint y Excel; descodificación del texto de los archivos indexados (codificación, archivos binarios y generados); búsquedas web y texto de las páginas de resultados en el chat; instalación de los modelos de embeddings |
| AngleSharp | MIT | análisis de HTML/SVG |
| Microsoft.CodeAnalysis (Roslyn) | MIT | análisis de C# |
| Microsoft.SqlServer.TransactSql.ScriptDom | MIT | análisis de T-SQL |
| TreeSitter.DotNet 1.3.0 (Copyright 2025 Marius Greuel, https://github.com/mariusgreuel/tree-sitter-dotnet-bindings): enlaces para .NET y el entorno de ejecución nativo de Tree-sitter 0.26.3 (https://github.com/tree-sitter/tree-sitter, Copyright (c) 2018 Max Brunsfeld) compilado para cada plataforma | MIT | árboles sintácticos de TypeScript, JavaScript, scripts de Vue y Svelte, Python, Java, Go, Rust, PHP, Ruby, C, C++, Scala, scripts de shell, Haskell y Julia (docs/ANALYZERS.md, «Tree-sitter»); solo se distribuyen el entorno de ejecución de la plataforma de destino y las gramáticas indicadas a continuación, no las demás gramáticas del paquete |
| Gramáticas de Tree-sitter tal como las compila TreeSitter.DotNet 1.3.0: tree-sitter-typescript (TypeScript y TSX, commit 75b3874; Copyright (c) 2017 Max Brunsfeld), tree-sitter-javascript (58404d8; Copyright (c) 2014 Max Brunsfeld), tree-sitter-python (26855ea; Copyright (c) 2016 Max Brunsfeld), tree-sitter-java (e10607b; Copyright (c) 2017 Ayman Nadeem), tree-sitter-go (2346a3a; Copyright (c) 2014 Max Brunsfeld), tree-sitter-rust (261b202; Copyright (c) 2017 Maxim Sokolov), tree-sitter-php (7d07b41; Copyright (c) 2017 Josh Vera, GitHub), tree-sitter-ruby (89bd7a8; Copyright (c) 2016 Rob Rix), tree-sitter-c (ae19b67; Copyright (c) 2014 Max Brunsfeld), tree-sitter-cpp (12bd6f7; Copyright (c) 2014 Max Brunsfeld), tree-sitter-scala (97aead1; Copyright (c) 2018 Max Brunsfeld y GitHub), tree-sitter-bash (a06c2e4; Copyright (c) 2017 Max Brunsfeld), tree-sitter-haskell (0975ef7; Copyright (c) 2014 Max Brunsfeld), tree-sitter-julia (e0f9dcd; Copyright (c) 2018 Max Brunsfeld, GitHub), todas procedentes de https://github.com/tree-sitter (commits fijados por TreeSitter.DotNet 1.3.0) | MIT | tablas de análisis sintáctico de estos lenguajes (bibliotecas nativas `tree-sitter-*`; las demás gramáticas del paquete no se distribuyen) |
| Microsoft.ML.OnnxRuntime | MIT | inferencia local de embeddings |
| Microsoft.ML.OnnxRuntime.Gpu.Linux (el archivo de release para Linux x64, la imagen de contenedor para `linux/amd64` y las compilaciones en Linux x64, salvo las hechas con `-p:ContextIndexOnnxGpuCore=false`) | MIT | el núcleo de ONNX Runtime y la biblioteca de puente de proveedores de la compilación con soporte CUDA, para que el proveedor CUDA del plugin de aceleración NVIDIA pueda emparejarse con ellos; los proveedores CUDA y TensorRT del paquete no se distribuyen (el plugin descarga su proveedor) |
| Microsoft.ML.OnnxRuntime.DirectML (los archivos de versión para Windows y las compilaciones en Windows, salvo las hechas con `-p:ContextIndexDirectML=false`) | MIT | inferencia de embeddings en GPU; utiliza la biblioteca `DirectML.dll` incluida en Windows. El paquete redistribuible de DirectML (`Microsoft.AI.DirectML`, Términos de licencia del software de Microsoft) se restaura, pero se excluye de la salida y no se distribuye; en Windows 10, un administrador puede descargarlo de nuget.org durante la ejecución tras aceptar su licencia (que se muestra desde el paquete), con lo que `DirectML.dll` y la licencia se conservan en el directorio de datos. |
| PDFsharp / MigraDoc 6.2.x | MIT | informes PDF (la versión 6.5 y las posteriores tienen licencia AGPL-3.0 o comercial; no actualices sin tomar una decisión sobre la licencia) |
| OpenTelemetry .NET | Apache-2.0 | telemetría (opcional) |
| MailKit 5.0.0 y su dependencia MimeKit.Core 5.0.0 (Jeffrey Stedfast, https://github.com/jstedfast/MailKit; sin BouncyCastle desde la versión 5.0) | MIT | notificaciones por correo electrónico a través de SMTP (STARTTLS / TLS) |
| Fuentes Noto Sans (incrustadas en los informes) | SIL Open Font License 1.1 (`src/ContextIndex.Modules.Reports/Fonts/OFL.txt`) | renderizado de PDF (latín, griego, cirílico) |
| Noto Sans Arabic Regular 2.013 (TTF estática con instrucciones de ajuste de notofonts, incrustada en los informes) | SIL Open Font License 1.1 (`src/ContextIndex.Modules.Reports/Fonts/OFL-NotoSansArabic.txt`) | renderizado de texto árabe en PDF |
| Inter, JetBrains Mono (subconjuntos latin, latin-ext y greek de las fuentes web variables), Space Grotesk (latin, latin-ext; grosor variable 300–700; Copyright 2020 The Space Grotesk Project Authors, https://github.com/floriankarsten/space-grotesk), tal como las distribuye Google Fonts | SIL Open Font License 1.1 (`src/ContextIndex.Web/wwwroot/fonts/OFL-*.txt`) | fuentes autoalojadas de la interfaz web (`src/ContextIndex.Web/wwwroot/fonts`); Space Grotesk SemiBold se utiliza para el logotipo tipográfico de la marca (`docs/brand`) y los encabezados destacados |
| Noto Sans Arabic (subconjunto arabic de la fuente web variable, Google Fonts v33, `noto-sans-arabic.woff2`; SHA-256 `ce85091f020920b65762b387b194ef59457ea5b25b760f2dcc35240a94bb8669`), Copyright 2022 The Noto Project Authors | SIL Open Font License 1.1 (`src/ContextIndex.Web/wwwroot/fonts/OFL-NotoSansArabic.txt`) | interfaz en árabe, autoalojada (`src/ContextIndex.Web/wwwroot/fonts`) |
| flag-icons 7.6.0 (lipis/flag-icons, https://github.com/lipis/flag-icons; paquete npm `flag-icons`): nueve banderas 4:3 copiadas sin modificaciones de `flags/4x3/` (`us`, `ch`, `sy`, `tr`, `fr`, `es`, `it`, `pt`, `gr`); `sy.svg` es la bandera actual de Siria (verde, blanca y negra con tres estrellas rojas, adoptada en 2025). SHA-256: us `e7be4240cf57987926673708f09233be1ab6bdf35acc7b86bd32a263f197a2a7`, ch `ac676cd39d7032988598ef2dd73f6bebcd767738e3e469705d6a437835ac485c`, sy `04c5e853ade8f2e5585a3c42e9c1a1a80248125acf6a44afa85e9bbf36cd96c5`, tr `256a1d6afbedb9f731566982331a1cd1ad14aba211b8a61d338855879505e74f`, fr `a526851c372e3372b1596be71af355ea72b1650bbc4c06e6e2c226900d3de6cc`, es `f9cfaff858e95f830733ade9591037b5322dfb5827a53b70956a3d190bb49b9a`, it `9fa88118818d9b64838f578e2babcca3d0630aed21b5c33b34aff7ac5ce506bc`, pt `a7a2cf0b44aaaaf4f3bdc0ee0fa308ec7085bdfedd3f72da1473d43fd2a569fb`, gr `a184070f7678b06777be8ac38cb05ba41829591a6dac9b64b2b72db66aec82f5` | MIT (`src/ContextIndex.Web/wwwroot/lib/flag-icons/LICENSE.txt`) | banderas del selector de idioma, autoalojadas en `src/ContextIndex.Web/wwwroot/lib/flag-icons` (sin CDN; Windows no renderiza los emojis de banderas) |
| Cytoscape.js 3.34.4 (`dist/cytoscape.esm.min.mjs` del paquete npm, sin modificaciones, como `cytoscape.esm.min.js`; SHA-256 `0d7e373a706f0f01d6fb7a6ccf04988c01307cee1c2f9bcc7b068e9f6b431e3f`) | MIT (`src/ContextIndex.Web/wwwroot/lib/cytoscape/LICENSE.txt`) | lienzo del grafo de arquitectura y del explorador de grafos, autoalojado en `src/ContextIndex.Web/wwwroot/lib/cytoscape` (sin CDN) |
| LLamaSharp 0.30.0 (SciSharp) | MIT | inferencia local de chat (`src/ContextIndex.Infrastructure.LlamaCpp`), se carga únicamente cuando el Chat de IA genera con un modelo local |
| LLamaSharp.Backend.Cpu 0.30.0: bibliotecas nativas de llama.cpp y ggml (ggml-org) compiladas por el proyecto LLamaSharp | MIT | inferencia en CPU (variantes AVX-512/AVX2/AVX/no-AVX en x64, ARM64, Metal en Apple Silicon); solo se copian los archivos del entorno de ejecución de destino |
| LLamaSharp.Backend.Vulkan.Windows 0.30.0 y LLamaSharp.Backend.Vulkan.Linux 0.30.0: bibliotecas nativas de llama.cpp y ggml con el backend Vulkan de ggml (ggml-org; sus sombreadores SPIR-V integrados forman parte de ggml) compiladas por el proyecto LLamaSharp | MIT | inferencia en GPU en win-x64 y linux-x64 mediante el cargador Vulkan del controlador de la GPU (no se distribuye: `vulkan-1.dll` / `libvulkan.so.1` se incluyen con el controlador); solo se copian los archivos del entorno de ejecución de destino, no se incluyen en la imagen del contenedor |
| CommunityToolkit.HighPerformance, System.Linq.Async, Microsoft.Extensions.AI.Abstractions (dependencias de LLamaSharp) | MIT | entorno de ejecución del chat |
| libgomp1 (entorno de ejecución GCC OpenMP, paquete de Ubuntu instalado en la imagen del contenedor; base `mcr.microsoft.com/dotnet/aspnet:11.0`, Ubuntu 26.04) | GPL-3.0 con la GCC Runtime Library Exception | necesario para las bibliotecas de llama.cpp para Linux; no se incluye en los archivos de la aplicación (paquete del sistema) |
| Resaltado de sintaxis de las respuestas del chat (`src/ContextIndex.Web/Components/Shared/CodeHighlighter.cs`) | código propio (CISAL 1.1) | no se utiliza ningún resaltador de terceros |

**Modelos de embeddings (no se distribuyen, un administrador los descarga bajo demanda, revisiones fijadas, verificados mediante SHA-256):**

| Modelo (id del catálogo) | Repositorio de origen @ revisión | Licencia |
|---|---|---|
| `multilingual-e5-small`, `multilingual-e5-small-fp16` | `Xenova/multilingual-e5-small` @ `761b726dd34fb83930e26aab4e9ac3899aa1fa78` (conversión a ONNX de `intfloat/multilingual-e5-small`; `onnx/model_quantized.onnx` int8, `onnx/model_fp16.onnx` para el modelo opcional de GPU) | MIT |
| `embeddinggemma-300m` | `onnx-community/embeddinggemma-300m-ONNX` @ `5090578d9565bb06545b4552f76e6bc2c93e4a66` (de `google/embeddinggemma-300m`) | [Condiciones de uso de Gemma](https://ai.google.dev/gemma/terms) y [Política de usos prohibidos de Gemma](https://ai.google.dev/gemma/prohibited_use_policy) – se muestran en la interfaz; la descarga requiere una aceptación explícita (registrada en la auditoría) |
| `qwen3-embedding-0.6b` | `onnx-community/Qwen3-Embedding-0.6B-ONNX` @ `c25a394dd583836952667c12f008335071b3f43d` (de `Qwen/Qwen3-Embedding-0.6B`) | Apache-2.0 |
| `bge-m3` | `BAAI/bge-m3` @ `5617a9f61b028005a4858fdac845db406aefb181` | MIT |
| `snowflake-arctic-embed-l-v2.0` | `Snowflake/snowflake-arctic-embed-l-v2.0` @ `ac6544c8a46e00af67e330e85a9028c66b8cfd9a` | Apache-2.0 |

**Modelos de chat (no se distribuyen, un administrador los descarga bajo demanda tras aceptar la licencia (aceptación registrada en la auditoría), revisiones fijadas, verificados mediante SHA-256; ContextIndex no ejecuta nada de estos repositorios):**

| Modelo (id del catálogo) | Repositorio de origen @ revisión, archivo | Licencia |
|---|---|---|
| `qwen3-4b-q4km` | `Qwen/Qwen3-4B-GGUF` @ `bc640142c66e1fdd12af0bd68f40445458f3869b`, `Qwen3-4B-Q4_K_M.gguf` (2 497 280 256 bytes) | Apache-2.0 |
| `qwen3-8b-q4km` | `Qwen/Qwen3-8B-GGUF` @ `7c41481f57cb95916b40956ab2f0b139b296d974`, `Qwen3-8B-Q4_K_M.gguf` (5 027 783 488 bytes; SHA-256 `d98cdcbd03e17ce47681435b5150e34c1417f50b5c0019dd560e4882c5745785`) | Apache-2.0 |
| `qwen3-1.7b-q8` | `Qwen/Qwen3-1.7B-GGUF` @ `90862c4b9d2787eaed51d12237eafdfe7c5f6077`, `Qwen3-1.7B-Q8_0.gguf` (1 834 426 016 bytes; SHA-256 `061b54daade076b5d3362dac252678d17da8c68f07560be70818cace6590cb1a`) | Apache-2.0 |
| `gemma-3-4b-it-q4km` | `ggml-org/gemma-3-4b-it-GGUF` @ `d0976223747697cb51e056d85c532013931fe52e`, `gemma-3-4b-it-Q4_K_M.gguf` (2 489 757 856 bytes; conversión de `google/gemma-3-4b-it`) | [Condiciones de uso de Gemma](https://ai.google.dev/gemma/terms) y [Política de usos prohibidos de Gemma](https://ai.google.dev/gemma/prohibited_use_policy) |
| `phi-4-mini-instruct-q4km` | `unsloth/Phi-4-mini-instruct-GGUF` @ `78eb92a46fc37e6b524df991ed9aca9bc6aa7b80`, `Phi-4-mini-instruct-Q4_K_M.gguf` (2 491 874 272 bytes; cuantización de `microsoft/Phi-4-mini-instruct`) | MIT |
| `granite-4.0-micro-q4km` | `ibm-granite/granite-4.0-micro-GGUF` @ `55cded3dcb8ab9f0fdd5373f4e960ffb7fda1c61`, `granite-4.0-micro-Q4_K_M.gguf` (2 099 502 528 bytes) | Apache-2.0 |
| `granite-3.3-2b-instruct-q4km` | `ibm-granite/granite-3.3-2b-instruct-GGUF` @ `7cdf86ccd1f1bb3491c9b7017b033f2e51367397`, `granite-3.3-2b-instruct-Q4_K_M.gguf` (1 545 303 328 bytes) | Apache-2.0 |
| `qwen2.5-0.5b-instruct-q4km` | `Qwen/Qwen2.5-0.5B-Instruct-GGUF` @ `9217f5db79a29953eb74d5343926648285ec7e67`, `qwen2.5-0.5b-instruct-q4_k_m.gguf` (491 400 032 bytes) | Apache-2.0 |
| `qwen3-vl-2b-instruct-q4km` | `Qwen/Qwen3-VL-2B-Instruct-GGUF` @ `52d6c8ffea26cc873ac5ad116f8631268d7eb503`, `Qwen3VL-2B-Instruct-Q4_K_M.gguf` (1 107 409 952 bytes; SHA-256 `089d75c52f4b7ffc56ba998ffc50aae89fcafc755f9e7208aacca281dca6c2ae`) + `mmproj-Qwen3VL-2B-Instruct-Q8_0.gguf` (445 053 216 bytes; SHA-256 `f9a68fabba69c3b81e153367b2c7521030b0fa8bb0de400c9599c8e6725f9c82`) | Apache-2.0 |
| `qwen3-vl-8b-instruct-q4km` | `Qwen/Qwen3-VL-8B-Instruct-GGUF` @ `f982a07559d4a2f6c8744d840bf6fccab30eea96`, `Qwen3VL-8B-Instruct-Q4_K_M.gguf` (5 027 784 800 bytes; SHA-256 `67d1659bfe71b89d50b45a4ad1a9e5b997e5bb16ce5da66a6a6167abd569e9e2`) + `mmproj-Qwen3VL-8B-Instruct-Q8_0.gguf` (752 289 728 bytes; SHA-256 `c6ba85508d82f42590e6eb77d5340369ab6fecf107a7561d809523d8aa5f3bfd`) | Apache-2.0 |

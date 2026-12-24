---
title: "Avisos de terceiros"
description: "Componentes de terceiros incluídos no ContextIndex, com as respetivas licenças."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

As bibliotecas, os ambientes de execução nativos, os tipos de letra e os ícones incluídos no ContextIndex, bem como os modelos que um administrador pode transferir, com as respetivas
licenças. A lista oficial encontra-se em
[`THIRD-PARTY-NOTICES.md`](https://github.com/context-index/ContextIndex/blob/main/THIRD-PARTY-NOTICES.md) no repositório; está
também incluída em cada pacote de versão. Esta página apresenta o mesmo conteúdo para esta versão.

O ContextIndex é disponibilizado com acesso ao código-fonte ao abrigo da ContextIndex Source Available License (CISAL) 1.1 (`LICENSE.md`). Utiliza os seguintes componentes de terceiros:

> This product contains ContextIndex Engine, copyright © 2026 Husam Ebish, used under the ContextIndex Engine Source Available License 1.0.

| Componente | Licença | Utilização |
|---|---|---|
| .NET, ASP.NET Core, EF Core, Microsoft.Data.Sqlite, System.Numerics.Tensors | MIT | ambiente de execução, web, persistência |
| Npgsql, Npgsql.EntityFrameworkCore.PostgreSQL, Pgvector | PostgreSQL / MIT | fornecedor PostgreSQL |
| Dapper | Apache-2.0 | acesso a dados |
| ModelContextProtocol (SDK de C#) | Apache-2.0 (licença do pacote; as contribuições ainda não relicenciadas permanecem sob a MIT) | servidor MCP |
| Scalar.AspNetCore | MIT | documentação interativa da API |
| OpenIddict (AspNetCore, EntityFrameworkCore) | Apache-2.0 | servidor de autorização OAuth 2.1 para clientes MCP remotos, modelo de dados de identidade |
| Markdig | BSD-2-Clause | análise sintática de Markdown |
| ZXing.Net 0.16.11 (Michael Jahn, https://github.com/micjahn/ZXing.Net) | Apache-2.0 | códigos QR das ligações de donativos na página *Apoiar o ContextIndex*, codificados localmente |
| Otp.NET 1.4.1 (Kyle Spearrin, https://github.com/kspearrin/Otp.NET) | MIT | códigos de utilização única baseados no tempo (RFC 6238) de aplicações de autenticação, calculados localmente |
| YamlDotNet | MIT | front matter |
| ContextIndex Engine 0.1.0-preview.4: ContextIndex.Engine, ContextIndex.Engine.Analyzers.Pdf, ContextIndex.Engine.Analyzers.Documents, ContextIndex.Engine.WebSearch, ContextIndex.Engine.Models, ContextIndex.Engine.Embeddings.Onnx, ContextIndex.Engine.Abstractions (Copyright © 2026 Husam Ebish, https://github.com/context-index/ContextIndex-Engine) | ContextIndex Engine Source Available License 1.0 (`LICENSES/LicenseRef-ContextIndex-Engine-1.0.md`) | texto dos anexos PDF (lido num processo separado com limites) e dos anexos Word, PowerPoint e Excel; descodificação do texto dos ficheiros indexados (codificação, ficheiros binários e gerados); pesquisas na web e texto das páginas de resultados no chat; instalação dos modelos de embedding; tokenizadores, pooling e cálculo no CPU dos modelos de embedding locais |
| AngleSharp | MIT | análise sintática de HTML/SVG |
| Microsoft.CodeAnalysis (Roslyn) | MIT | análise de C# |
| Microsoft.SqlServer.TransactSql.ScriptDom | MIT | análise sintática de T-SQL |
| TreeSitter.DotNet 1.3.0 (Copyright 2025 Marius Greuel, https://github.com/mariusgreuel/tree-sitter-dotnet-bindings): interfaces de ligação .NET e ambiente de execução nativo Tree-sitter 0.26.3 (https://github.com/tree-sitter/tree-sitter, Copyright (c) 2018 Max Brunsfeld) compilado para cada plataforma | MIT | árvores sintáticas de scripts TypeScript, JavaScript, Vue e Svelte, Python, Java, Go, Rust, PHP, Ruby, C, C++, Scala, scripts de shell, Haskell e Julia (docs/ANALYZERS.md, «Tree-sitter»); apenas são incluídos o ambiente de execução da plataforma de destino e as gramáticas abaixo, não sendo incluídas as outras gramáticas do pacote |
| Gramáticas Tree-sitter compiladas pelo TreeSitter.DotNet 1.3.0: tree-sitter-typescript (TypeScript e TSX, commit 75b3874; Copyright (c) 2017 Max Brunsfeld), tree-sitter-javascript (58404d8; Copyright (c) 2014 Max Brunsfeld), tree-sitter-python (26855ea; Copyright (c) 2016 Max Brunsfeld), tree-sitter-java (e10607b; Copyright (c) 2017 Ayman Nadeem), tree-sitter-go (2346a3a; Copyright (c) 2014 Max Brunsfeld), tree-sitter-rust (261b202; Copyright (c) 2017 Maxim Sokolov), tree-sitter-php (7d07b41; Copyright (c) 2017 Josh Vera, GitHub), tree-sitter-ruby (89bd7a8; Copyright (c) 2016 Rob Rix), tree-sitter-c (ae19b67; Copyright (c) 2014 Max Brunsfeld), tree-sitter-cpp (12bd6f7; Copyright (c) 2014 Max Brunsfeld), tree-sitter-scala (97aead1; Copyright (c) 2018 Max Brunsfeld e GitHub), tree-sitter-bash (a06c2e4; Copyright (c) 2017 Max Brunsfeld), tree-sitter-haskell (0975ef7; Copyright (c) 2014 Max Brunsfeld), tree-sitter-julia (e0f9dcd; Copyright (c) 2018 Max Brunsfeld, GitHub), todas de https://github.com/tree-sitter (commits fixados pelo TreeSitter.DotNet 1.3.0) | MIT | tabelas de análise sintática destas linguagens (bibliotecas nativas `tree-sitter-*`; as outras gramáticas do pacote não são incluídas) |
| Microsoft.ML.OnnxRuntime | MIT | inferência local de embeddings |
| Microsoft.ML.OnnxRuntime.Gpu.Linux (o arquivo de versão para Linux x64, a imagem de contentor para `linux/amd64` e as builds no Linux x64, exceto as feitas com `-p:ContextIndexOnnxGpuCore=false`) | MIT | o núcleo do ONNX Runtime e a biblioteca de ponte de fornecedores da build com suporte para CUDA, para que o fornecedor CUDA do plugin de aceleração NVIDIA possa ser emparelhado com eles; os fornecedores CUDA e TensorRT do pacote não são distribuídos (o plugin transfere o seu fornecedor) |
| Microsoft.ML.OnnxRuntime.DirectML (os pacotes de versão para Windows e as compilações no Windows, exceto as feitas com `-p:ContextIndexDirectML=false`) | MIT | inferência de embeddings na GPU; utiliza o `DirectML.dll` incluído no Windows. O pacote redistribuível DirectML (`Microsoft.AI.DirectML`, Microsoft Software License Terms) é restaurado, mas excluído do resultado da compilação e não é distribuído; no Windows 10, um administrador pode transferi-lo de nuget.org durante a execução após aceitar a respetiva licença (apresentada a partir do pacote), ficando o `DirectML.dll` e a licença no diretório de dados. |
| PDFsharp / MigraDoc 6.2.x | MIT | relatórios PDF (a versão 6.5 e posteriores são AGPL-3.0 ou comerciais; não atualizar sem uma decisão sobre a licença) |
| OpenTelemetry .NET | Apache-2.0 | telemetria (opcional) |
| MailKit 5.0.0 e a sua dependência MimeKit.Core 5.0.0 (Jeffrey Stedfast, https://github.com/jstedfast/MailKit; desde a versão 5.0 sem BouncyCastle) | MIT | notificações por correio eletrónico através de SMTP (STARTTLS / TLS) |
| Tipos de letra Noto Sans (incorporados nos relatórios) | SIL Open Font License 1.1 (`src/ContextIndex.Modules.Reports/Fonts/OFL.txt`) | renderização de PDF (latino, grego, cirílico) |
| Noto Sans Arabic Regular 2.013 (TTF estático com ajuste à grelha de píxeis de notofonts, incorporado nos relatórios) | SIL Open Font License 1.1 (`src/ContextIndex.Modules.Reports/Fonts/OFL-NotoSansArabic.txt`) | renderização de texto árabe em PDF |
| Inter, JetBrains Mono (subconjuntos de tipos de letra variáveis para a web latin, latin-ext e greek), Space Grotesk (latin, latin-ext; peso variável 300–700; Copyright 2020 The Space Grotesk Project Authors, https://github.com/floriankarsten/space-grotesk), tal como distribuídos pelo Google Fonts | SIL Open Font License 1.1 (`src/ContextIndex.Web/wwwroot/fonts/OFL-*.txt`) | tipos de letra da interface web alojados localmente (`src/ContextIndex.Web/wwwroot/fonts`); Space Grotesk SemiBold é utilizado no logótipo tipográfico da marca (`docs/brand`) e nos títulos de destaque |
| Noto Sans Arabic (subconjunto de tipo de letra variável para a web arabic, Google Fonts v33, `noto-sans-arabic.woff2`; SHA-256 `ce85091f020920b65762b387b194ef59457ea5b25b760f2dcc35240a94bb8669`), Copyright 2022 The Noto Project Authors | SIL Open Font License 1.1 (`src/ContextIndex.Web/wwwroot/fonts/OFL-NotoSansArabic.txt`) | interface em árabe, alojado localmente (`src/ContextIndex.Web/wwwroot/fonts`) |
| flag-icons 7.6.0 (lipis/flag-icons, https://github.com/lipis/flag-icons; pacote npm `flag-icons`): nove bandeiras 4:3 copiadas sem alterações de `flags/4x3/` (`us`, `ch`, `sy`, `tr`, `fr`, `es`, `it`, `pt`, `gr`); `sy.svg` é a bandeira atual da Síria (verde-branca-preta com três estrelas vermelhas, adotada em 2025). SHA-256: us `e7be4240cf57987926673708f09233be1ab6bdf35acc7b86bd32a263f197a2a7`, ch `ac676cd39d7032988598ef2dd73f6bebcd767738e3e469705d6a437835ac485c`, sy `04c5e853ade8f2e5585a3c42e9c1a1a80248125acf6a44afa85e9bbf36cd96c5`, tr `256a1d6afbedb9f731566982331a1cd1ad14aba211b8a61d338855879505e74f`, fr `a526851c372e3372b1596be71af355ea72b1650bbc4c06e6e2c226900d3de6cc`, es `f9cfaff858e95f830733ade9591037b5322dfb5827a53b70956a3d190bb49b9a`, it `9fa88118818d9b64838f578e2babcca3d0630aed21b5c33b34aff7ac5ce506bc`, pt `a7a2cf0b44aaaaf4f3bdc0ee0fa308ec7085bdfedd3f72da1473d43fd2a569fb`, gr `a184070f7678b06777be8ac38cb05ba41829591a6dac9b64b2b72db66aec82f5` | MIT (`src/ContextIndex.Web/wwwroot/lib/flag-icons/LICENSE.txt`) | bandeiras do seletor de idioma, alojadas localmente em `src/ContextIndex.Web/wwwroot/lib/flag-icons` (sem CDN; o Windows não apresenta emojis de bandeiras) |
| Cytoscape.js 3.34.4 (`dist/cytoscape.esm.min.mjs` do pacote npm, sem alterações, como `cytoscape.esm.min.js`; SHA-256 `0d7e373a706f0f01d6fb7a6ccf04988c01307cee1c2f9bcc7b068e9f6b431e3f`) | MIT (`src/ContextIndex.Web/wwwroot/lib/cytoscape/LICENSE.txt`) | área de desenho do grafo do Explorador de arquitetura e grafos, alojado localmente em `src/ContextIndex.Web/wwwroot/lib/cytoscape` (sem CDN) |
| LLamaSharp 0.30.0 (SciSharp) | MIT | inferência local do chat (`src/ContextIndex.Infrastructure.LlamaCpp`), carregado apenas quando o Chat de IA gera com um modelo local |
| LLamaSharp.Backend.Cpu 0.30.0: bibliotecas nativas llama.cpp e ggml (ggml-org) compiladas pelo projeto LLamaSharp | MIT | inferência na CPU (variantes AVX-512/AVX2/AVX/no-AVX em x64, ARM64, Metal em Apple Silicon); apenas são copiados os ficheiros do ambiente de execução de destino |
| LLamaSharp.Backend.Vulkan.Windows 0.30.0 e LLamaSharp.Backend.Vulkan.Linux 0.30.0: bibliotecas nativas llama.cpp e ggml com o backend Vulkan do ggml (ggml-org; os seus shaders SPIR-V incorporados fazem parte do ggml) compiladas pelo projeto LLamaSharp | MIT | inferência na GPU em win-x64 e linux-x64 através do carregador Vulkan do controlador da GPU (não incluído: `vulkan-1.dll` / `libvulkan.so.1` são fornecidos com o controlador); apenas são copiados os ficheiros do ambiente de execução de destino, não são incluídos na imagem do contentor |
| CommunityToolkit.HighPerformance, System.Linq.Async, Microsoft.Extensions.AI.Abstractions (dependências do LLamaSharp) | MIT | ambiente de execução do chat |
| libgomp1 (ambiente de execução GCC OpenMP, pacote Ubuntu instalado na imagem do contentor; base `mcr.microsoft.com/dotnet/aspnet:11.0`, Ubuntu 26.04) | GPL-3.0 com a GCC Runtime Library Exception | exigido pelas bibliotecas llama.cpp para Linux; não incluído nos pacotes da aplicação (pacote do sistema) |
| Realce de sintaxe das respostas do chat (`src/ContextIndex.Web/Components/Shared/CodeHighlighter.cs`) | código próprio (CISAL 1.1) | não é utilizado nenhum componente de realce de sintaxe de terceiros |

**Modelos de embedding (não distribuídos, transferidos a pedido por um administrador, revisões fixadas, verificados por SHA-256):**

| Modelo (identificador no catálogo) | Repositório de origem @ revisão | Licença |
|---|---|---|
| `multilingual-e5-small`, `multilingual-e5-small-fp16` | `Xenova/multilingual-e5-small` @ `761b726dd34fb83930e26aab4e9ac3899aa1fa78` (conversão ONNX de `intfloat/multilingual-e5-small`; `onnx/model_quantized.onnx` int8, `onnx/model_fp16.onnx` para o modelo opcional para GPU) | MIT |
| `embeddinggemma-300m` | `onnx-community/embeddinggemma-300m-ONNX` @ `5090578d9565bb06545b4552f76e6bc2c93e4a66` (de `google/embeddinggemma-300m`) | [Termos de Utilização do Gemma](https://ai.google.dev/gemma/terms) e [Política de Utilização Proibida do Gemma](https://ai.google.dev/gemma/prohibited_use_policy) – apresentados na interface; a transferência exige aceitação explícita (registada para auditoria) |
| `qwen3-embedding-0.6b` | `onnx-community/Qwen3-Embedding-0.6B-ONNX` @ `c25a394dd583836952667c12f008335071b3f43d` (de `Qwen/Qwen3-Embedding-0.6B`) | Apache-2.0 |
| `bge-m3` | `BAAI/bge-m3` @ `5617a9f61b028005a4858fdac845db406aefb181` | MIT |
| `snowflake-arctic-embed-l-v2.0` | `Snowflake/snowflake-arctic-embed-l-v2.0` @ `ac6544c8a46e00af67e330e85a9028c66b8cfd9a` | Apache-2.0 |

**Modelos de chat (não distribuídos, transferidos a pedido por um administrador após aceitar a licença (aceitação registada para auditoria), revisões fixadas, verificados por SHA-256; o ContextIndex não executa nada destes repositórios):**

| Modelo (identificador no catálogo) | Repositório de origem @ revisão, ficheiro | Licença |
|---|---|---|
| `qwen3-4b-q4km` | `Qwen/Qwen3-4B-GGUF` @ `bc640142c66e1fdd12af0bd68f40445458f3869b`, `Qwen3-4B-Q4_K_M.gguf` (2 497 280 256 bytes) | Apache-2.0 |
| `qwen3-8b-q4km` | `Qwen/Qwen3-8B-GGUF` @ `7c41481f57cb95916b40956ab2f0b139b296d974`, `Qwen3-8B-Q4_K_M.gguf` (5 027 783 488 bytes; SHA-256 `d98cdcbd03e17ce47681435b5150e34c1417f50b5c0019dd560e4882c5745785`) | Apache-2.0 |
| `qwen3-1.7b-q8` | `Qwen/Qwen3-1.7B-GGUF` @ `90862c4b9d2787eaed51d12237eafdfe7c5f6077`, `Qwen3-1.7B-Q8_0.gguf` (1 834 426 016 bytes; SHA-256 `061b54daade076b5d3362dac252678d17da8c68f07560be70818cace6590cb1a`) | Apache-2.0 |
| `gemma-3-4b-it-q4km` | `ggml-org/gemma-3-4b-it-GGUF` @ `d0976223747697cb51e056d85c532013931fe52e`, `gemma-3-4b-it-Q4_K_M.gguf` (2 489 757 856 bytes; conversão de `google/gemma-3-4b-it`) | [Termos de Utilização do Gemma](https://ai.google.dev/gemma/terms) e [Política de Utilização Proibida do Gemma](https://ai.google.dev/gemma/prohibited_use_policy) |
| `phi-4-mini-instruct-q4km` | `unsloth/Phi-4-mini-instruct-GGUF` @ `78eb92a46fc37e6b524df991ed9aca9bc6aa7b80`, `Phi-4-mini-instruct-Q4_K_M.gguf` (2 491 874 272 bytes; quantização de `microsoft/Phi-4-mini-instruct`) | MIT |
| `granite-4.0-micro-q4km` | `ibm-granite/granite-4.0-micro-GGUF` @ `55cded3dcb8ab9f0fdd5373f4e960ffb7fda1c61`, `granite-4.0-micro-Q4_K_M.gguf` (2 099 502 528 bytes) | Apache-2.0 |
| `granite-3.3-2b-instruct-q4km` | `ibm-granite/granite-3.3-2b-instruct-GGUF` @ `7cdf86ccd1f1bb3491c9b7017b033f2e51367397`, `granite-3.3-2b-instruct-Q4_K_M.gguf` (1 545 303 328 bytes) | Apache-2.0 |
| `qwen2.5-0.5b-instruct-q4km` | `Qwen/Qwen2.5-0.5B-Instruct-GGUF` @ `9217f5db79a29953eb74d5343926648285ec7e67`, `qwen2.5-0.5b-instruct-q4_k_m.gguf` (491 400 032 bytes) | Apache-2.0 |
| `qwen3-vl-2b-instruct-q4km` | `Qwen/Qwen3-VL-2B-Instruct-GGUF` @ `52d6c8ffea26cc873ac5ad116f8631268d7eb503`, `Qwen3VL-2B-Instruct-Q4_K_M.gguf` (1 107 409 952 bytes; SHA-256 `089d75c52f4b7ffc56ba998ffc50aae89fcafc755f9e7208aacca281dca6c2ae`) + `mmproj-Qwen3VL-2B-Instruct-Q8_0.gguf` (445 053 216 bytes; SHA-256 `f9a68fabba69c3b81e153367b2c7521030b0fa8bb0de400c9599c8e6725f9c82`) | Apache-2.0 |
| `qwen3-vl-8b-instruct-q4km` | `Qwen/Qwen3-VL-8B-Instruct-GGUF` @ `f982a07559d4a2f6c8744d840bf6fccab30eea96`, `Qwen3VL-8B-Instruct-Q4_K_M.gguf` (5 027 784 800 bytes; SHA-256 `67d1659bfe71b89d50b45a4ad1a9e5b997e5bb16ce5da66a6a6167abd569e9e2`) + `mmproj-Qwen3VL-8B-Instruct-Q8_0.gguf` (752 289 728 bytes; SHA-256 `c6ba85508d82f42590e6eb77d5340369ab6fecf107a7561d809523d8aa5f3bfd`) | Apache-2.0 |

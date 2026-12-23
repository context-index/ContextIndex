---
title: "Mentions relatives aux tiers"
description: "Composants tiers fournis avec ContextIndex et leurs licences."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Les bibliothèques, environnements d'exécution natifs, polices et icônes fournis avec ContextIndex, ainsi que les modèles qu'un administrateur peut télécharger, avec leurs
licences. La liste faisant autorité est
[`THIRD-PARTY-NOTICES.md`](https://github.com/context-index/ContextIndex/blob/main/THIRD-PARTY-NOTICES.md) dans le dépôt ; elle est
également incluse dans chaque archive de version. Cette page présente le même contenu pour cette version.

ContextIndex est à source disponible sous la licence ContextIndex Source Available License (CISAL) 1.1 (`LICENSE.md`). Il utilise les composants tiers suivants :

> This product contains ContextIndex Engine, copyright © 2026 Husam Ebish, used under the ContextIndex Engine Source Available License 1.0.

| Composant | Licence | Utilisation |
|---|---|---|
| .NET, ASP.NET Core, EF Core, Microsoft.Data.Sqlite, System.Numerics.Tensors | MIT | environnement d'exécution, web, persistance |
| Npgsql, Npgsql.EntityFrameworkCore.PostgreSQL, Pgvector | PostgreSQL / MIT | fournisseur PostgreSQL |
| Dapper | Apache-2.0 | accès aux données |
| ModelContextProtocol (SDK C#) | Apache-2.0 (licence du paquet ; les contributions dont la licence n'a pas encore été modifiée restent sous MIT) | serveur MCP |
| Scalar.AspNetCore | MIT | documentation interactive de l'API |
| OpenIddict (AspNetCore, EntityFrameworkCore) | Apache-2.0 | serveur d'autorisation OAuth 2.1 pour les clients MCP distants, modèle de données d'identité |
| Markdig | BSD-2-Clause | analyse syntaxique Markdown |
| ZXing.Net 0.16.11 (Michael Jahn, https://github.com/micjahn/ZXing.Net) | Apache-2.0 | codes QR des liens de don sur la page *Soutenir ContextIndex*, encodés localement |
| Otp.NET 1.4.1 (Kyle Spearrin, https://github.com/kspearrin/Otp.NET) | MIT | codes à usage unique basés sur le temps (RFC 6238) des applications d'authentification, calculés localement |
| YamlDotNet | MIT | en-tête front matter |
| ContextIndex Engine 0.1.0-preview.3: ContextIndex.Engine, ContextIndex.Engine.Analyzers.Pdf, ContextIndex.Engine.Analyzers.Documents, ContextIndex.Engine.WebSearch, ContextIndex.Engine.Models, ContextIndex.Engine.Abstractions (Copyright © 2026 Husam Ebish, https://github.com/context-index/ContextIndex-Engine) | ContextIndex Engine Source Available License 1.0 (`LICENSES/LicenseRef-ContextIndex-Engine-1.0.md`) | texte des pièces jointes PDF (lu dans un processus séparé avec des limites) et des pièces jointes Word, PowerPoint et Excel; décodage du texte des fichiers indexés (encodage, fichiers binaires et générés); recherches web et texte des pages de résultats dans le chat; installation des modèles d'embedding |
| AngleSharp | MIT | analyse syntaxique HTML/SVG |
| Microsoft.CodeAnalysis (Roslyn) | MIT | analyse C# |
| Microsoft.SqlServer.TransactSql.ScriptDom | MIT | analyse syntaxique T-SQL |
| TreeSitter.DotNet 1.3.0 (Copyright 2025 Marius Greuel, https://github.com/mariusgreuel/tree-sitter-dotnet-bindings) : liaisons .NET et environnement d'exécution natif Tree-sitter 0.26.3 (https://github.com/tree-sitter/tree-sitter, Copyright (c) 2018 Max Brunsfeld) compilé pour chaque plateforme | MIT | arbres syntaxiques de TypeScript, JavaScript, des scripts Vue et Svelte, de Python, Java, Go, Rust, PHP, Ruby, C, C++, Scala, des scripts shell, de Haskell et Julia (docs/ANALYZERS.md, « Tree-sitter ») ; seuls l'environnement d'exécution de la plateforme cible et les grammaires ci-dessous sont fournis, les autres grammaires du paquet ne le sont pas |
| Grammaires Tree-sitter telles que compilées par TreeSitter.DotNet 1.3.0 : tree-sitter-typescript (TypeScript et TSX, commit 75b3874 ; Copyright (c) 2017 Max Brunsfeld), tree-sitter-javascript (58404d8 ; Copyright (c) 2014 Max Brunsfeld), tree-sitter-python (26855ea ; Copyright (c) 2016 Max Brunsfeld), tree-sitter-java (e10607b ; Copyright (c) 2017 Ayman Nadeem), tree-sitter-go (2346a3a ; Copyright (c) 2014 Max Brunsfeld), tree-sitter-rust (261b202 ; Copyright (c) 2017 Maxim Sokolov), tree-sitter-php (7d07b41 ; Copyright (c) 2017 Josh Vera, GitHub), tree-sitter-ruby (89bd7a8 ; Copyright (c) 2016 Rob Rix), tree-sitter-c (ae19b67 ; Copyright (c) 2014 Max Brunsfeld), tree-sitter-cpp (12bd6f7 ; Copyright (c) 2014 Max Brunsfeld), tree-sitter-scala (97aead1 ; Copyright (c) 2018 Max Brunsfeld et GitHub), tree-sitter-bash (a06c2e4 ; Copyright (c) 2017 Max Brunsfeld), tree-sitter-haskell (0975ef7 ; Copyright (c) 2014 Max Brunsfeld), tree-sitter-julia (e0f9dcd ; Copyright (c) 2018 Max Brunsfeld, GitHub), toutes issues de https://github.com/tree-sitter (commits figés par TreeSitter.DotNet 1.3.0) | MIT | tables d'analyse syntaxique de ces langages (bibliothèques natives `tree-sitter-*` ; les autres grammaires du paquet ne sont pas fournies) |
| Microsoft.ML.OnnxRuntime | MIT | inférence locale d'embeddings |
| Microsoft.ML.OnnxRuntime.Gpu.Linux (l'archive de release Linux x64, l'image de conteneur pour `linux/amd64` et les builds sous Linux x64, sauf ceux réalisés avec `-p:ContextIndexOnnxGpuCore=false`) | MIT | le noyau d'ONNX Runtime et la bibliothèque de pont de fournisseurs de la build compatible CUDA, afin que le fournisseur CUDA du plugin d'accélération NVIDIA puisse leur être associé ; les fournisseurs CUDA et TensorRT du paquet ne sont pas distribués (le plugin télécharge son fournisseur) |
| Microsoft.ML.OnnxRuntime.DirectML (archives de version Windows et compilations sous Windows, sauf si elles sont réalisées avec `-p:ContextIndexDirectML=false`) | MIT | inférence d'embeddings sur GPU ; utilise le fichier `DirectML.dll` fourni avec Windows. Le paquet redistribuable DirectML (`Microsoft.AI.DirectML`, Microsoft Software License Terms) est restauré, mais exclu des fichiers de sortie et non distribué ; sous Windows 10, un administrateur peut le télécharger depuis nuget.org à l'exécution après avoir accepté sa licence (affichée à partir du paquet), ce qui conserve `DirectML.dll` et la licence dans le répertoire de données. |
| PDFsharp / MigraDoc 6.2.x | MIT | rapports PDF (les versions 6.5 et ultérieures sont sous licence AGPL-3.0 ou commerciale ; ne passe pas à une version supérieure sans décision concernant la licence) |
| OpenTelemetry .NET | Apache-2.0 | télémétrie (facultative) |
| MailKit 5.0.0 et sa dépendance MimeKit.Core 5.0.0 (Jeffrey Stedfast, https://github.com/jstedfast/MailKit ; sans BouncyCastle depuis la version 5.0) | MIT | notifications par e-mail via SMTP (STARTTLS / TLS) |
| Polices Noto Sans (intégrées aux rapports) | SIL Open Font License 1.1 (`src/ContextIndex.Modules.Reports/Fonts/OFL.txt`) | rendu PDF (latin, grec, cyrillique) |
| Noto Sans Arabic Regular 2.013 (TTF statique avec instructions de hinting provenant de notofonts, intégré aux rapports) | SIL Open Font License 1.1 (`src/ContextIndex.Modules.Reports/Fonts/OFL-NotoSansArabic.txt`) | rendu PDF du texte arabe |
| Inter, JetBrains Mono (sous-ensembles de polices web variables latin, latin-ext et greek), Space Grotesk (latin, latin-ext ; graisse variable 300–700 ; Copyright 2020 The Space Grotesk Project Authors, https://github.com/floriankarsten/space-grotesk), telles que distribuées par Google Fonts | SIL Open Font License 1.1 (`src/ContextIndex.Web/wwwroot/fonts/OFL-*.txt`) | polices de l'interface web hébergées localement (`src/ContextIndex.Web/wwwroot/fonts`) ; Space Grotesk SemiBold est utilisée pour le logotype de la marque (`docs/brand`) et les titres d'affichage |
| Noto Sans Arabic (sous-ensemble de police web variable arabic, Google Fonts v33, `noto-sans-arabic.woff2` ; SHA-256 `ce85091f020920b65762b387b194ef59457ea5b25b760f2dcc35240a94bb8669`), Copyright 2022 The Noto Project Authors | SIL Open Font License 1.1 (`src/ContextIndex.Web/wwwroot/fonts/OFL-NotoSansArabic.txt`) | interface en arabe, police hébergée localement (`src/ContextIndex.Web/wwwroot/fonts`) |
| flag-icons 7.6.0 (lipis/flag-icons, https://github.com/lipis/flag-icons ; paquet npm `flag-icons`) : neuf drapeaux 4:3 copiés sans modification depuis `flags/4x3/` (`us`, `ch`, `sy`, `tr`, `fr`, `es`, `it`, `pt`, `gr`) ; `sy.svg` est le drapeau actuel de la Syrie (vert-blanc-noir avec trois étoiles rouges, adopté en 2025). SHA-256 : us `e7be4240cf57987926673708f09233be1ab6bdf35acc7b86bd32a263f197a2a7`, ch `ac676cd39d7032988598ef2dd73f6bebcd767738e3e469705d6a437835ac485c`, sy `04c5e853ade8f2e5585a3c42e9c1a1a80248125acf6a44afa85e9bbf36cd96c5`, tr `256a1d6afbedb9f731566982331a1cd1ad14aba211b8a61d338855879505e74f`, fr `a526851c372e3372b1596be71af355ea72b1650bbc4c06e6e2c226900d3de6cc`, es `f9cfaff858e95f830733ade9591037b5322dfb5827a53b70956a3d190bb49b9a`, it `9fa88118818d9b64838f578e2babcca3d0630aed21b5c33b34aff7ac5ce506bc`, pt `a7a2cf0b44aaaaf4f3bdc0ee0fa308ec7085bdfedd3f72da1473d43fd2a569fb`, gr `a184070f7678b06777be8ac38cb05ba41829591a6dac9b64b2b72db66aec82f5` | MIT (`src/ContextIndex.Web/wwwroot/lib/flag-icons/LICENSE.txt`) | drapeaux du sélecteur de langue, hébergés localement sous `src/ContextIndex.Web/wwwroot/lib/flag-icons` (sans CDN ; Windows n'affiche pas les émojis de drapeaux) |
| Cytoscape.js 3.34.4 (`dist/cytoscape.esm.min.mjs` du paquet npm, sans modification, sous le nom `cytoscape.esm.min.js` ; SHA-256 `0d7e373a706f0f01d6fb7a6ccf04988c01307cee1c2f9bcc7b068e9f6b431e3f`) | MIT (`src/ContextIndex.Web/wwwroot/lib/cytoscape/LICENSE.txt`) | canevas du graphe de l'explorateur d'architecture et de graphes, hébergé localement sous `src/ContextIndex.Web/wwwroot/lib/cytoscape` (sans CDN) |
| LLamaSharp 0.30.0 (SciSharp) | MIT | inférence locale du chat (`src/ContextIndex.Infrastructure.LlamaCpp`), chargé uniquement lorsque le chat IA génère une réponse avec un modèle local |
| LLamaSharp.Backend.Cpu 0.30.0 : bibliothèques natives llama.cpp et ggml (ggml-org) compilées par le projet LLamaSharp | MIT | inférence sur CPU (variantes AVX-512/AVX2/AVX/no-AVX sur x64, ARM64, Metal sur Apple Silicon) ; seuls les fichiers de l'environnement d'exécution cible sont copiés |
| LLamaSharp.Backend.Vulkan.Windows 0.30.0 et LLamaSharp.Backend.Vulkan.Linux 0.30.0 : bibliothèques natives llama.cpp et ggml avec le backend Vulkan de ggml (ggml-org ; ses shaders SPIR-V intégrés font partie de ggml) compilées par le projet LLamaSharp | MIT | inférence sur GPU sous win-x64 et linux-x64 via le chargeur Vulkan du pilote GPU (non fourni : `vulkan-1.dll` / `libvulkan.so.1` sont fournis avec le pilote) ; seuls les fichiers de l'environnement d'exécution cible sont copiés, ils ne sont pas inclus dans l'image du conteneur |
| CommunityToolkit.HighPerformance, System.Linq.Async, Microsoft.Extensions.AI.Abstractions (dépendances de LLamaSharp) | MIT | environnement d'exécution du chat |
| libgomp1 (environnement d'exécution GCC OpenMP, paquet Ubuntu installé dans l'image du conteneur ; base `mcr.microsoft.com/dotnet/aspnet:11.0`, Ubuntu 26.04) | GPL-3.0 avec la GCC Runtime Library Exception | requis par les bibliothèques llama.cpp pour Linux ; non inclus dans les archives de l'application (paquet système) |
| Coloration syntaxique des réponses du chat (`src/ContextIndex.Web/Components/Shared/CodeHighlighter.cs`) | code propre au projet (CISAL 1.1) | aucun outil tiers de coloration syntaxique n'est utilisé |

**Modèles d'embedding (non distribués, téléchargés à la demande par un administrateur, révisions figées, vérifiés par SHA-256) :**

| Modèle (identifiant du catalogue) | Dépôt source @ révision | Licence |
|---|---|---|
| `multilingual-e5-small`, `multilingual-e5-small-fp16` | `Xenova/multilingual-e5-small` @ `761b726dd34fb83930e26aab4e9ac3899aa1fa78` (conversion ONNX de `intfloat/multilingual-e5-small` ; `onnx/model_quantized.onnx` int8, `onnx/model_fp16.onnx` pour le modèle GPU facultatif) | MIT |
| `embeddinggemma-300m` | `onnx-community/embeddinggemma-300m-ONNX` @ `5090578d9565bb06545b4552f76e6bc2c93e4a66` (de `google/embeddinggemma-300m`) | [Conditions d'utilisation de Gemma](https://ai.google.dev/gemma/terms) et [Politique d'utilisation interdite de Gemma](https://ai.google.dev/gemma/prohibited_use_policy) – affichées dans l'interface ; le téléchargement nécessite une acceptation explicite (consignée dans le journal d'audit) |
| `qwen3-embedding-0.6b` | `onnx-community/Qwen3-Embedding-0.6B-ONNX` @ `c25a394dd583836952667c12f008335071b3f43d` (de `Qwen/Qwen3-Embedding-0.6B`) | Apache-2.0 |
| `bge-m3` | `BAAI/bge-m3` @ `5617a9f61b028005a4858fdac845db406aefb181` | MIT |
| `snowflake-arctic-embed-l-v2.0` | `Snowflake/snowflake-arctic-embed-l-v2.0` @ `ac6544c8a46e00af67e330e85a9028c66b8cfd9a` | Apache-2.0 |

**Modèles de chat (non distribués, téléchargés à la demande par un administrateur après acceptation de la licence (consignée dans le journal d'audit), révisions figées, vérifiés par SHA-256 ; ContextIndex n'exécute rien provenant de ces dépôts) :**

| Modèle (identifiant du catalogue) | Dépôt source @ révision, fichier | Licence |
|---|---|---|
| `qwen3-4b-q4km` | `Qwen/Qwen3-4B-GGUF` @ `bc640142c66e1fdd12af0bd68f40445458f3869b`, `Qwen3-4B-Q4_K_M.gguf` (2 497 280 256 octets) | Apache-2.0 |
| `qwen3-8b-q4km` | `Qwen/Qwen3-8B-GGUF` @ `7c41481f57cb95916b40956ab2f0b139b296d974`, `Qwen3-8B-Q4_K_M.gguf` (5 027 783 488 octets ; SHA-256 `d98cdcbd03e17ce47681435b5150e34c1417f50b5c0019dd560e4882c5745785`) | Apache-2.0 |
| `qwen3-1.7b-q8` | `Qwen/Qwen3-1.7B-GGUF` @ `90862c4b9d2787eaed51d12237eafdfe7c5f6077`, `Qwen3-1.7B-Q8_0.gguf` (1 834 426 016 octets ; SHA-256 `061b54daade076b5d3362dac252678d17da8c68f07560be70818cace6590cb1a`) | Apache-2.0 |
| `gemma-3-4b-it-q4km` | `ggml-org/gemma-3-4b-it-GGUF` @ `d0976223747697cb51e056d85c532013931fe52e`, `gemma-3-4b-it-Q4_K_M.gguf` (2 489 757 856 octets ; conversion de `google/gemma-3-4b-it`) | [Conditions d'utilisation de Gemma](https://ai.google.dev/gemma/terms) et [Politique d'utilisation interdite de Gemma](https://ai.google.dev/gemma/prohibited_use_policy) |
| `phi-4-mini-instruct-q4km` | `unsloth/Phi-4-mini-instruct-GGUF` @ `78eb92a46fc37e6b524df991ed9aca9bc6aa7b80`, `Phi-4-mini-instruct-Q4_K_M.gguf` (2 491 874 272 octets ; quantification de `microsoft/Phi-4-mini-instruct`) | MIT |
| `granite-4.0-micro-q4km` | `ibm-granite/granite-4.0-micro-GGUF` @ `55cded3dcb8ab9f0fdd5373f4e960ffb7fda1c61`, `granite-4.0-micro-Q4_K_M.gguf` (2 099 502 528 octets) | Apache-2.0 |
| `granite-3.3-2b-instruct-q4km` | `ibm-granite/granite-3.3-2b-instruct-GGUF` @ `7cdf86ccd1f1bb3491c9b7017b033f2e51367397`, `granite-3.3-2b-instruct-Q4_K_M.gguf` (1 545 303 328 octets) | Apache-2.0 |
| `qwen2.5-0.5b-instruct-q4km` | `Qwen/Qwen2.5-0.5B-Instruct-GGUF` @ `9217f5db79a29953eb74d5343926648285ec7e67`, `qwen2.5-0.5b-instruct-q4_k_m.gguf` (491 400 032 octets) | Apache-2.0 |
| `qwen3-vl-2b-instruct-q4km` | `Qwen/Qwen3-VL-2B-Instruct-GGUF` @ `52d6c8ffea26cc873ac5ad116f8631268d7eb503`, `Qwen3VL-2B-Instruct-Q4_K_M.gguf` (1 107 409 952 octets ; SHA-256 `089d75c52f4b7ffc56ba998ffc50aae89fcafc755f9e7208aacca281dca6c2ae`) + `mmproj-Qwen3VL-2B-Instruct-Q8_0.gguf` (445 053 216 octets ; SHA-256 `f9a68fabba69c3b81e153367b2c7521030b0fa8bb0de400c9599c8e6725f9c82`) | Apache-2.0 |
| `qwen3-vl-8b-instruct-q4km` | `Qwen/Qwen3-VL-8B-Instruct-GGUF` @ `f982a07559d4a2f6c8744d840bf6fccab30eea96`, `Qwen3VL-8B-Instruct-Q4_K_M.gguf` (5 027 784 800 octets ; SHA-256 `67d1659bfe71b89d50b45a4ad1a9e5b997e5bb16ce5da66a6a6167abd569e9e2`) + `mmproj-Qwen3VL-8B-Instruct-Q8_0.gguf` (752 289 728 octets ; SHA-256 `c6ba85508d82f42590e6eb77d5340369ab6fecf107a7561d809523d8aa5f3bfd`) | Apache-2.0 |

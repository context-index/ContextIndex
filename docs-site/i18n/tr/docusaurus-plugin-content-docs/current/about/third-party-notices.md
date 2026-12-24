---
title: "Üçüncü taraf bildirimleri"
description: "ContextIndex ile birlikte dağıtılan üçüncü taraf bileşenler ve lisansları."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

ContextIndex ile birlikte dağıtılan kitaplıklar, yerel çalışma zamanları, yazı tipleri ve simgeler ile bir yöneticinin indirebileceği modeller ve bunların
lisansları. Esas alınacak liste, depodaki
[`THIRD-PARTY-NOTICES.md`](https://github.com/context-index/ContextIndex/blob/main/THIRD-PARTY-NOTICES.md) dosyasıdır; bu dosya
her sürüm arşivinde de bulunur. Bu sayfa, bu sürüm için aynı içeriği gösterir.

ContextIndex'in kaynak kodu, ContextIndex Source Available License (CISAL) 1.1 (`LICENSE.md`) kapsamında erişime açıktır. Aşağıdaki üçüncü taraf bileşenleri kullanır:

> This product contains ContextIndex Engine, copyright © 2026 Husam Ebish, used under the ContextIndex Engine Source Available License 1.0.

| Bileşen | Lisans | Kullanım |
|---|---|---|
| .NET, ASP.NET Core, EF Core, Microsoft.Data.Sqlite, System.Numerics.Tensors | MIT | çalışma zamanı, web, kalıcı depolama |
| Npgsql, Npgsql.EntityFrameworkCore.PostgreSQL, Pgvector | PostgreSQL / MIT | PostgreSQL sağlayıcısı |
| Dapper | Apache-2.0 | veri erişimi |
| ModelContextProtocol (C# SDK) | Apache-2.0 (paket lisansı; henüz yeniden lisanslanmamış katkılar MIT kapsamında kalır) | MCP sunucusu |
| Scalar.AspNetCore | MIT | etkileşimli API belgeleri |
| OpenIddict (AspNetCore, EntityFrameworkCore) | Apache-2.0 | uzak MCP istemcileri için OAuth 2.1 yetkilendirme sunucusu, kimlik veri modeli |
| Markdig | BSD-2-Clause | Markdown ayrıştırma |
| ZXing.Net 0.16.11 (Michael Jahn, https://github.com/micjahn/ZXing.Net) | Apache-2.0 | *ContextIndex'i destekle* sayfasındaki bağış bağlantılarının yerel olarak kodlanan QR kodları |
| Otp.NET 1.4.1 (Kyle Spearrin, https://github.com/kspearrin/Otp.NET) | MIT | kimlik doğrulayıcı uygulamalarının yerel olarak hesaplanan zamana dayalı tek kullanımlık kodları (RFC 6238) |
| YamlDotNet | MIT | ön bilgi |
| ContextIndex Engine 0.1.0-dev.cd8325f: ContextIndex.Engine, ContextIndex.Engine.Analyzers.Pdf, ContextIndex.Engine.Analyzers.Documents, ContextIndex.Engine.WebSearch, ContextIndex.Engine.Models, ContextIndex.Engine.Embeddings.Onnx, ContextIndex.Engine.Store.Sqlite, ContextIndex.Engine.Store.PostgreSql, ContextIndex.Engine.Chat, ContextIndex.Engine.Chat.LlamaCpp, ContextIndex.Engine.Abstractions (Copyright © 2026 Husam Ebish, https://github.com/context-index/ContextIndex-Engine) | ContextIndex Engine Source Available License 1.0 (`LICENSES/LicenseRef-ContextIndex-Engine-1.0.md`) | PDF eklerinin (sınırları olan ayrı bir işlemde okunur) ve Word, PowerPoint ile Excel eklerinin metni; dizinlenen dosyaların metin kod çözümü (kodlama, ikili ve üretilmiş dosyalar); sohbetteki web aramaları ve sonuç sayfalarının metni; embedding modellerinin kurulumu; yerel embedding modellerinin tokenizer'ları, pooling'i ve CPU'daki hesaplaması; yerel sohbet modellerinin metin yanıtları (llama.cpp); bir projenin arama dizini (deneme aşamasında, varsayılan olarak kapalı) |
| AngleSharp | MIT | HTML/SVG ayrıştırma |
| Microsoft.CodeAnalysis (Roslyn) | MIT | C# analizi |
| Microsoft.SqlServer.TransactSql.ScriptDom | MIT | T-SQL ayrıştırma |
| TreeSitter.DotNet 1.3.0 (Copyright 2025 Marius Greuel, https://github.com/mariusgreuel/tree-sitter-dotnet-bindings): .NET bağlamaları ve her platform için derlenen yerel Tree-sitter çalışma zamanı 0.26.3 (https://github.com/tree-sitter/tree-sitter, Copyright (c) 2018 Max Brunsfeld) | MIT | TypeScript, JavaScript, Vue ve Svelte betikleri, Python, Java, Go, Rust, PHP, Ruby, C, C++, Scala, kabuk betikleri, Haskell ve Julia için sözdizimi ağaçları (docs/ANALYZERS.md, "Tree-sitter"); yalnızca hedef platformun çalışma zamanı ve aşağıdaki dilbilgileri dağıtılır, paketin diğer dilbilgileri dağıtılmaz |
| TreeSitter.DotNet 1.3.0 tarafından derlenen Tree-sitter dilbilgileri: tree-sitter-typescript (TypeScript ve TSX, commit 75b3874; Copyright (c) 2017 Max Brunsfeld), tree-sitter-javascript (58404d8; Copyright (c) 2014 Max Brunsfeld), tree-sitter-python (26855ea; Copyright (c) 2016 Max Brunsfeld), tree-sitter-java (e10607b; Copyright (c) 2017 Ayman Nadeem), tree-sitter-go (2346a3a; Copyright (c) 2014 Max Brunsfeld), tree-sitter-rust (261b202; Copyright (c) 2017 Maxim Sokolov), tree-sitter-php (7d07b41; Copyright (c) 2017 Josh Vera, GitHub), tree-sitter-ruby (89bd7a8; Copyright (c) 2016 Rob Rix), tree-sitter-c (ae19b67; Copyright (c) 2014 Max Brunsfeld), tree-sitter-cpp (12bd6f7; Copyright (c) 2014 Max Brunsfeld), tree-sitter-scala (97aead1; Copyright (c) 2018 Max Brunsfeld ve GitHub), tree-sitter-bash (a06c2e4; Copyright (c) 2017 Max Brunsfeld), tree-sitter-haskell (0975ef7; Copyright (c) 2014 Max Brunsfeld), tree-sitter-julia (e0f9dcd; Copyright (c) 2018 Max Brunsfeld, GitHub); tümü https://github.com/tree-sitter kaynağından (TreeSitter.DotNet 1.3.0 tarafından sabitlenen commit'ler) | MIT | bu dillerin ayrıştırma tabloları (yerel kitaplıklar `tree-sitter-*`; paketin diğer dilbilgileri dağıtılmaz) |
| Microsoft.ML.OnnxRuntime | MIT | yerel embedding çıkarımı |
| Microsoft.ML.OnnxRuntime.Gpu.Linux (Linux x64 sürüm arşivi, `linux/amd64` için kapsayıcı imajı ve Linux x64'teki derlemeler; `-p:ContextIndexOnnxGpuCore=false` ile yapılanlar hariç) | MIT | CUDA destekli derlemenin ONNX Runtime çekirdeği ve sağlayıcı köprüsü kitaplığı; böylece NVIDIA hızlandırma eklentisinin CUDA sağlayıcısı bunlarla eşleştirilebilir; paketin CUDA ve TensorRT sağlayıcıları dağıtılmaz (eklenti kendi sağlayıcısını indirir) |
| Microsoft.ML.OnnxRuntime.DirectML (Windows sürüm arşivleri ve `-p:ContextIndexDirectML=false` ile yapılmadıkça Windows'taki derlemeler) | MIT | GPU ile embedding çıkarımı; Windows ile birlikte gelen `DirectML.dll` dosyasını kullanır. DirectML yeniden dağıtılabilir paketi (`Microsoft.AI.DirectML`, Microsoft Yazılımı Lisans Koşulları) geri yüklenir ancak çıktıya dahil edilmez ve dağıtılmaz; Windows 10'da bir yönetici, lisansını (paketten gösterilir) kabul ettikten sonra paketi çalışma zamanında nuget.org adresinden indirebilir; bu işlem `DirectML.dll` dosyasını ve lisansı veri dizininde tutar. |
| PDFsharp / MigraDoc 6.2.x | MIT | PDF raporları (6.5 ve sonraki sürümler AGPL-3.0 veya ticari lisans kapsamındadır; lisans konusunda karar vermeden yükseltme) |
| OpenTelemetry .NET | Apache-2.0 | telemetri (isteğe bağlı) |
| MailKit 5.0.0 ve bağımlılığı MimeKit.Core 5.0.0 (Jeffrey Stedfast, https://github.com/jstedfast/MailKit; 5.0 sürümünden itibaren BouncyCastle olmadan) | MIT | SMTP üzerinden e-posta bildirimleri (STARTTLS / TLS) |
| Noto Sans yazı tipleri (raporlara gömülü) | SIL Open Font License 1.1 (`src/ContextIndex.Modules.Reports/Fonts/OFL.txt`) | PDF oluşturma (Latin, Yunan, Kiril) |
| Noto Sans Arabic Regular 2.013 (notofonts kaynağından hinting uygulanmış statik TTF, raporlara gömülü) | SIL Open Font License 1.1 (`src/ContextIndex.Modules.Reports/Fonts/OFL-NotoSansArabic.txt`) | Arapça metinlerin PDF olarak oluşturulması |
| Google Fonts tarafından dağıtıldığı şekliyle Inter, JetBrains Mono (değişken web yazı tipi alt kümeleri latin, latin-ext ve greek), Space Grotesk (latin, latin-ext; değişken kalınlık 300–700; Copyright 2020 The Space Grotesk Project Authors, https://github.com/floriankarsten/space-grotesk) | SIL Open Font License 1.1 (`src/ContextIndex.Web/wwwroot/fonts/OFL-*.txt`) | kendi sunucusunda barındırılan web arayüzü yazı tipleri (`src/ContextIndex.Web/wwwroot/fonts`); marka yazısı (`docs/brand`) ve büyük başlıklar Space Grotesk SemiBold ile yazılır |
| Noto Sans Arabic (değişken web yazı tipi alt kümesi arabic, Google Fonts v33, `noto-sans-arabic.woff2`; SHA-256 `ce85091f020920b65762b387b194ef59457ea5b25b760f2dcc35240a94bb8669`), Copyright 2022 The Noto Project Authors | SIL Open Font License 1.1 (`src/ContextIndex.Web/wwwroot/fonts/OFL-NotoSansArabic.txt`) | kendi sunucusunda barındırılan Arapça arayüz dili (`src/ContextIndex.Web/wwwroot/fonts`) |
| flag-icons 7.6.0 (lipis/flag-icons, https://github.com/lipis/flag-icons; npm paketi `flag-icons`): `flags/4x3/` dizininden değiştirilmeden kopyalanan dokuz 4:3 bayrak (`us`, `ch`, `sy`, `tr`, `fr`, `es`, `it`, `pt`, `gr`); `sy.svg` dosyası Suriye'nin güncel bayrağıdır (üç kırmızı yıldızlı yeşil-beyaz-siyah, 2025'te kabul edildi). SHA-256: us `e7be4240cf57987926673708f09233be1ab6bdf35acc7b86bd32a263f197a2a7`, ch `ac676cd39d7032988598ef2dd73f6bebcd767738e3e469705d6a437835ac485c`, sy `04c5e853ade8f2e5585a3c42e9c1a1a80248125acf6a44afa85e9bbf36cd96c5`, tr `256a1d6afbedb9f731566982331a1cd1ad14aba211b8a61d338855879505e74f`, fr `a526851c372e3372b1596be71af355ea72b1650bbc4c06e6e2c226900d3de6cc`, es `f9cfaff858e95f830733ade9591037b5322dfb5827a53b70956a3d190bb49b9a`, it `9fa88118818d9b64838f578e2babcca3d0630aed21b5c33b34aff7ac5ce506bc`, pt `a7a2cf0b44aaaaf4f3bdc0ee0fa308ec7085bdfedd3f72da1473d43fd2a569fb`, gr `a184070f7678b06777be8ac38cb05ba41829591a6dac9b64b2b72db66aec82f5` | MIT (`src/ContextIndex.Web/wwwroot/lib/flag-icons/LICENSE.txt`) | dil seçicinin bayrakları, kendi sunucusunda `src/ContextIndex.Web/wwwroot/lib/flag-icons` altında barındırılır (CDN yoktur; Windows bayrak emojilerini görüntülemez) |
| Cytoscape.js 3.34.4 (npm paketindeki `dist/cytoscape.esm.min.mjs` dosyası, değiştirilmeden `cytoscape.esm.min.js` olarak; SHA-256 `0d7e373a706f0f01d6fb7a6ccf04988c01307cee1c2f9bcc7b068e9f6b431e3f`) | MIT (`src/ContextIndex.Web/wwwroot/lib/cytoscape/LICENSE.txt`) | Mimari ve graf gezgininin graf tuvali, kendi sunucusunda `src/ContextIndex.Web/wwwroot/lib/cytoscape` altında barındırılır (CDN yoktur) |
| LLamaSharp 0.30.0 (SciSharp) | MIT | yerel sohbet çıkarımı (`src/ContextIndex.Infrastructure.LlamaCpp`), yalnızca yapay zekâ sohbeti yerel bir modelle yanıt üretirken yüklenir |
| LLamaSharp.Backend.Cpu 0.30.0: LLamaSharp projesi tarafından derlenen yerel llama.cpp ve ggml kitaplıkları (ggml-org) | MIT | CPU çıkarımı (x64 üzerinde AVX-512/AVX2/AVX/no-AVX varyantları, ARM64, Apple Silicon üzerinde Metal); yalnızca hedef çalışma zamanının dosyaları kopyalanır |
| LLamaSharp.Backend.Vulkan.Windows 0.30.0 ve LLamaSharp.Backend.Vulkan.Linux 0.30.0: LLamaSharp projesi tarafından derlenen, ggml'nin Vulkan arka ucunu kullanan yerel llama.cpp ve ggml kitaplıkları (ggml-org; gömülü SPIR-V gölgelendiricileri ggml'nin parçasıdır) | MIT | GPU sürücüsünün Vulkan yükleyicisi aracılığıyla win-x64 ve linux-x64 üzerinde GPU çıkarımı (dağıtılmaz: `vulkan-1.dll` / `libvulkan.so.1` sürücüyle birlikte gelir); yalnızca hedef çalışma zamanının dosyaları kopyalanır, kapsayıcı görüntüsünde bulunmaz |
| CommunityToolkit.HighPerformance, System.Linq.Async, Microsoft.Extensions.AI.Abstractions (LLamaSharp bağımlılıkları) | MIT | sohbet çalışma zamanı |
| libgomp1 (GCC OpenMP çalışma zamanı, kapsayıcı görüntüsüne yüklenen Ubuntu paketi; temel görüntü `mcr.microsoft.com/dotnet/aspnet:11.0`, Ubuntu 26.04) | GCC Runtime Library Exception ile GPL-3.0 | Linux llama.cpp kitaplıkları için gereklidir; uygulama arşivlerine dahil edilmez (sistem paketi) |
| Sohbet yanıtlarının sözdizimi vurgulaması (`src/ContextIndex.Web/Components/Shared/CodeHighlighter.cs`) | kendi kodu (CISAL 1.1) | üçüncü taraf sözdizimi vurgulayıcısı kullanılmaz |

**Embedding modelleri (dağıtılmaz, bir yönetici tarafından talep üzerine indirilir, revizyonları sabitlenmiştir, SHA-256 ile doğrulanır):**

| Model (katalog kimliği) | Kaynak depo @ revizyon | Lisans |
|---|---|---|
| `multilingual-e5-small`, `multilingual-e5-small-fp16` | `Xenova/multilingual-e5-small` @ `761b726dd34fb83930e26aab4e9ac3899aa1fa78` (`intfloat/multilingual-e5-small` modelinin ONNX dönüşümü; int8 için `onnx/model_quantized.onnx`, isteğe bağlı GPU modeli için `onnx/model_fp16.onnx`) | MIT |
| `embeddinggemma-300m` | `onnx-community/embeddinggemma-300m-ONNX` @ `5090578d9565bb06545b4552f76e6bc2c93e4a66` (`google/embeddinggemma-300m` modelinden) | [Gemma Kullanım Koşulları](https://ai.google.dev/gemma/terms) ve [Gemma Yasaklı Kullanım Politikası](https://ai.google.dev/gemma/prohibited_use_policy) – arayüzde gösterilir; indirme için açıkça kabul edilmesi gerekir (denetim günlüğüne kaydedilir) |
| `qwen3-embedding-0.6b` | `onnx-community/Qwen3-Embedding-0.6B-ONNX` @ `c25a394dd583836952667c12f008335071b3f43d` (`Qwen/Qwen3-Embedding-0.6B` modelinden) | Apache-2.0 |
| `bge-m3` | `BAAI/bge-m3` @ `5617a9f61b028005a4858fdac845db406aefb181` | MIT |
| `snowflake-arctic-embed-l-v2.0` | `Snowflake/snowflake-arctic-embed-l-v2.0` @ `ac6544c8a46e00af67e330e85a9028c66b8cfd9a` | Apache-2.0 |

**Sohbet modelleri (dağıtılmaz, bir yönetici tarafından lisans kabul edildikten sonra talep üzerine indirilir (denetim günlüğüne kaydedilir), revizyonları sabitlenmiştir, SHA-256 ile doğrulanır; ContextIndex bu depolardan hiçbir şey çalıştırmaz):**

| Model (katalog kimliği) | Kaynak depo @ revizyon, dosya | Lisans |
|---|---|---|
| `qwen3-4b-q4km` | `Qwen/Qwen3-4B-GGUF` @ `bc640142c66e1fdd12af0bd68f40445458f3869b`, `Qwen3-4B-Q4_K_M.gguf` (2.497.280.256 bayt) | Apache-2.0 |
| `qwen3-8b-q4km` | `Qwen/Qwen3-8B-GGUF` @ `7c41481f57cb95916b40956ab2f0b139b296d974`, `Qwen3-8B-Q4_K_M.gguf` (5.027.783.488 bayt; SHA-256 `d98cdcbd03e17ce47681435b5150e34c1417f50b5c0019dd560e4882c5745785`) | Apache-2.0 |
| `qwen3-1.7b-q8` | `Qwen/Qwen3-1.7B-GGUF` @ `90862c4b9d2787eaed51d12237eafdfe7c5f6077`, `Qwen3-1.7B-Q8_0.gguf` (1.834.426.016 bayt; SHA-256 `061b54daade076b5d3362dac252678d17da8c68f07560be70818cace6590cb1a`) | Apache-2.0 |
| `gemma-3-4b-it-q4km` | `ggml-org/gemma-3-4b-it-GGUF` @ `d0976223747697cb51e056d85c532013931fe52e`, `gemma-3-4b-it-Q4_K_M.gguf` (2.489.757.856 bayt; `google/gemma-3-4b-it` modelinin dönüşümü) | [Gemma Kullanım Koşulları](https://ai.google.dev/gemma/terms) ve [Gemma Yasaklı Kullanım Politikası](https://ai.google.dev/gemma/prohibited_use_policy) |
| `phi-4-mini-instruct-q4km` | `unsloth/Phi-4-mini-instruct-GGUF` @ `78eb92a46fc37e6b524df991ed9aca9bc6aa7b80`, `Phi-4-mini-instruct-Q4_K_M.gguf` (2.491.874.272 bayt; `microsoft/Phi-4-mini-instruct` modelinin nicemlenmiş sürümü) | MIT |
| `granite-4.0-micro-q4km` | `ibm-granite/granite-4.0-micro-GGUF` @ `55cded3dcb8ab9f0fdd5373f4e960ffb7fda1c61`, `granite-4.0-micro-Q4_K_M.gguf` (2.099.502.528 bayt) | Apache-2.0 |
| `granite-3.3-2b-instruct-q4km` | `ibm-granite/granite-3.3-2b-instruct-GGUF` @ `7cdf86ccd1f1bb3491c9b7017b033f2e51367397`, `granite-3.3-2b-instruct-Q4_K_M.gguf` (1.545.303.328 bayt) | Apache-2.0 |
| `qwen2.5-0.5b-instruct-q4km` | `Qwen/Qwen2.5-0.5B-Instruct-GGUF` @ `9217f5db79a29953eb74d5343926648285ec7e67`, `qwen2.5-0.5b-instruct-q4_k_m.gguf` (491.400.032 bayt) | Apache-2.0 |
| `qwen3-vl-2b-instruct-q4km` | `Qwen/Qwen3-VL-2B-Instruct-GGUF` @ `52d6c8ffea26cc873ac5ad116f8631268d7eb503`, `Qwen3VL-2B-Instruct-Q4_K_M.gguf` (1.107.409.952 bayt; SHA-256 `089d75c52f4b7ffc56ba998ffc50aae89fcafc755f9e7208aacca281dca6c2ae`) + `mmproj-Qwen3VL-2B-Instruct-Q8_0.gguf` (445.053.216 bayt; SHA-256 `f9a68fabba69c3b81e153367b2c7521030b0fa8bb0de400c9599c8e6725f9c82`) | Apache-2.0 |
| `qwen3-vl-8b-instruct-q4km` | `Qwen/Qwen3-VL-8B-Instruct-GGUF` @ `f982a07559d4a2f6c8744d840bf6fccab30eea96`, `Qwen3VL-8B-Instruct-Q4_K_M.gguf` (5.027.784.800 bayt; SHA-256 `67d1659bfe71b89d50b45a4ad1a9e5b997e5bb16ce5da66a6a6167abd569e9e2`) + `mmproj-Qwen3VL-8B-Instruct-Q8_0.gguf` (752.289.728 bayt; SHA-256 `c6ba85508d82f42590e6eb77d5340369ab6fecf107a7561d809523d8aa5f3bfd`) | Apache-2.0 |

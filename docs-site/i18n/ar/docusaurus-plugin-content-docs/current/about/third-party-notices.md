---
title: "إشعارات الجهات الخارجية"
description: "مكوّنات الجهات الخارجية المرفقة مع ContextIndex، وتراخيصها."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

المكتبات وبيئات التشغيل الأصلية والخطوط والأيقونات المرفقة مع ContextIndex، والنماذج التي يمكن للمسؤول تنزيلها، مع تراخيصها.
تجد القائمة المعتمدة في
[`THIRD-PARTY-NOTICES.md`](https://github.com/context-index/ContextIndex/blob/main/THIRD-PARTY-NOTICES.md) في المستودع، وهي
مضمّنة أيضًا في كل أرشيف إصدار. وتعرض هذه الصفحة المحتوى نفسه لهذا الإصدار.

ContextIndex متاح المصدر بموجب ContextIndex Source Available License (CISAL) 1.1 (`LICENSE.md`). ويستخدم مكوّنات الجهات الخارجية التالية:

> This product contains ContextIndex Engine, copyright © 2026 Husam Ebish, used under the ContextIndex Engine Source Available License 1.0.

| المكوّن | الترخيص | الاستخدام |
|---|---|---|
| .NET، ASP.NET Core، EF Core، Microsoft.Data.Sqlite، System.Numerics.Tensors | MIT | بيئة التشغيل، الويب، التخزين الدائم |
| Npgsql، Npgsql.EntityFrameworkCore.PostgreSQL، Pgvector | PostgreSQL / MIT | موفّر PostgreSQL |
| Dapper | Apache-2.0 | الوصول إلى البيانات |
| ModelContextProtocol (حزمة SDK لـ C#) | Apache-2.0 (ترخيص الحزمة؛ تظل المساهمات التي لم يُعَد ترخيصها بعد خاضعة لترخيص MIT) | خادم MCP |
| Scalar.AspNetCore | MIT | توثيق API تفاعلي |
| OpenIddict (AspNetCore، EntityFrameworkCore) | Apache-2.0 | خادم تفويض OAuth 2.1 لعملاء MCP عن بُعد، ونموذج بيانات الهوية |
| Markdig | BSD-2-Clause | التحليل النحوي لـ Markdown |
| ZXing.Net 0.16.11 (Michael Jahn، https://github.com/micjahn/ZXing.Net) | Apache-2.0 | رموز QR لروابط التبرع في صفحة *دعم ContextIndex*، تُرمَّز محليًا |
| Otp.NET 1.4.1 (Kyle Spearrin، https://github.com/kspearrin/Otp.NET) | MIT | رموز تطبيقات المصادقة القائمة على الوقت والمخصّصة للاستخدام مرة واحدة (RFC 6238)، تُحتسب محليًا |
| YamlDotNet | MIT | البيانات الوصفية الافتتاحية |
| ContextIndex Engine 0.1.0-dev.cd8325f: ContextIndex.Engine, ContextIndex.Engine.Analyzers.Pdf, ContextIndex.Engine.Analyzers.Documents, ContextIndex.Engine.WebSearch, ContextIndex.Engine.Models, ContextIndex.Engine.Embeddings.Onnx, ContextIndex.Engine.Store.Sqlite, ContextIndex.Engine.Store.PostgreSql, ContextIndex.Engine.Chat, ContextIndex.Engine.Chat.LlamaCpp, ContextIndex.Engine.Abstractions (Copyright © 2026 Husam Ebish, https://github.com/context-index/ContextIndex-Engine) | ContextIndex Engine Source Available License 1.0 (`LICENSES/LicenseRef-ContextIndex-Engine-1.0.md`) | نص مرفقات PDF (يُقرأ في عملية منفصلة بحدود) ونص مرفقات Word وPowerPoint وExcel؛ فك ترميز نصوص الملفات المفهرسة (الترميز والملفات الثنائية والملفات المولَّدة)؛ عمليات البحث على الويب ونص صفحات النتائج في المحادثة؛ وتثبيت نماذج التضمين؛ وتقسيم النصوص إلى رموز والتجميع (pooling) والحساب على المعالج المركزي CPU لنماذج التضمين المحلية؛ والإجابات النصية لنماذج المحادثة المحلية (llama.cpp)؛ وفهرس البحث الخاص بمشروع (قيد الاختبار، متوقف افتراضياً) |
| AngleSharp | MIT | التحليل النحوي لـ HTML/SVG |
| Microsoft.CodeAnalysis (Roslyn) | MIT | تحليل C# |
| Microsoft.SqlServer.TransactSql.ScriptDom | MIT | التحليل النحوي لـ T-SQL |
| TreeSitter.DotNet 1.3.0 (حقوق النشر 2025 Marius Greuel، https://github.com/mariusgreuel/tree-sitter-dotnet-bindings): روابط .NET وبيئة تشغيل Tree-sitter الأصلية 0.26.3 (https://github.com/tree-sitter/tree-sitter، حقوق النشر (c) 2018 Max Brunsfeld) المبنية لكل منصة | MIT | أشجار البنية النحوية لـ TypeScript وJavaScript والبرامج النصية في Vue وSvelte، وPython وJava وGo وRust وPHP وRuby وC وC++ وScala والبرامج النصية للصدفة وHaskell وJulia (docs/ANALYZERS.md، "Tree-sitter")؛ تُرفق فقط بيئة تشغيل المنصة المستهدفة والقواعد النحوية الواردة أدناه، ولا تُرفق القواعد النحوية الأخرى في الحزمة |
| القواعد النحوية لـ Tree-sitter كما بناها TreeSitter.DotNet 1.3.0: tree-sitter-typescript (TypeScript وTSX، الإيداع 75b3874؛ حقوق النشر (c) 2017 Max Brunsfeld)، tree-sitter-javascript (58404d8؛ حقوق النشر (c) 2014 Max Brunsfeld)، tree-sitter-python (26855ea؛ حقوق النشر (c) 2016 Max Brunsfeld)، tree-sitter-java (e10607b؛ حقوق النشر (c) 2017 Ayman Nadeem)، tree-sitter-go (2346a3a؛ حقوق النشر (c) 2014 Max Brunsfeld)، tree-sitter-rust (261b202؛ حقوق النشر (c) 2017 Maxim Sokolov)، tree-sitter-php (7d07b41؛ حقوق النشر (c) 2017 Josh Vera، GitHub)، tree-sitter-ruby (89bd7a8؛ حقوق النشر (c) 2016 Rob Rix)، tree-sitter-c (ae19b67؛ حقوق النشر (c) 2014 Max Brunsfeld)، tree-sitter-cpp (12bd6f7؛ حقوق النشر (c) 2014 Max Brunsfeld)، tree-sitter-scala (97aead1؛ حقوق النشر (c) 2018 Max Brunsfeld وGitHub)، tree-sitter-bash (a06c2e4؛ حقوق النشر (c) 2017 Max Brunsfeld)، tree-sitter-haskell (0975ef7؛ حقوق النشر (c) 2014 Max Brunsfeld)، tree-sitter-julia (e0f9dcd؛ حقوق النشر (c) 2018 Max Brunsfeld، GitHub)، وجميعها من https://github.com/tree-sitter (الإيداعات كما ثبّتها TreeSitter.DotNet 1.3.0) | MIT | جداول التحليل النحوي لهذه اللغات (المكتبات الأصلية `tree-sitter-*`؛ لا تُرفق القواعد النحوية الأخرى في الحزمة) |
| Microsoft.ML.OnnxRuntime | MIT | الاستدلال المحلي للتضمينات |
| Microsoft.ML.OnnxRuntime.Gpu.Linux (أرشيف الإصدار لـ Linux x64 وصورة الحاوية لـ `linux/amd64` وعمليات البناء على Linux x64، ما لم تُبنَ بالخيار `-p:ContextIndexOnnxGpuCore=false`) | MIT | نواة ONNX Runtime ومكتبة جسر المزوّدات من النسخة القادرة على CUDA، ليتسنى إقران مزوّد CUDA الخاص بالمكوّن الإضافي «تسريع NVIDIA» بهما؛ ولا يُوزَّع مزوّدا CUDA وTensorRT الخاصان بالحزمة (ينزّل المكوّن الإضافي مزوّده) |
| Microsoft.ML.OnnxRuntime.DirectML (أرشيفات إصدار Windows وعمليات البناء على Windows، ما لم تُجرَ باستخدام `-p:ContextIndexDirectML=false`) | MIT | استدلال التضمينات باستخدام GPU؛ يستخدم `DirectML.dll` المرفق مع Windows. تُستعاد حزمة DirectML القابلة لإعادة التوزيع (`Microsoft.AI.DirectML`، Microsoft Software License Terms)، لكنها تُستبعَد من المخرجات ولا تُوزَّع؛ على Windows 10، يمكن للمسؤول تنزيلها من nuget.org أثناء التشغيل بعد قبول ترخيصها (المعروض من الحزمة)، ويُحتفَظ عندئذٍ بـ `DirectML.dll` والترخيص في دليل البيانات. |
| PDFsharp / MigraDoc 6.2.x | MIT | تقارير PDF (الإصدارات 6.5 وما بعدها تخضع لترخيص AGPL-3.0 أو ترخيص تجاري؛ لا ترقِّ إليها قبل اتخاذ قرار بشأن الترخيص) |
| OpenTelemetry .NET | Apache-2.0 | بيانات القياس عن بُعد (اختيارية) |
| MailKit 5.0.0 وتبعيته MimeKit.Core 5.0.0 (Jeffrey Stedfast، https://github.com/jstedfast/MailKit؛ دون BouncyCastle بدءًا من 5.0) | MIT | إشعارات البريد الإلكتروني عبر SMTP (STARTTLS / TLS) |
| خطوط Noto Sans (مضمّنة في التقارير) | SIL Open Font License 1.1 (`src/ContextIndex.Modules.Reports/Fonts/OFL.txt`) | عرض PDF (اللاتينية واليونانية والسيريلية) |
| Noto Sans Arabic Regular 2.013 (خط TTF ثابت مزوّد بتلميحات لتحسين العرض من notofonts، مضمّن في التقارير) | SIL Open Font License 1.1 (`src/ContextIndex.Modules.Reports/Fonts/OFL-NotoSansArabic.txt`) | عرض النص العربي في PDF |
| Inter، JetBrains Mono (المجموعات الفرعية latin وlatin-ext وgreek لخطوط الويب المتغيرة)، Space Grotesk (latin وlatin-ext؛ وزن متغير 300–700؛ حقوق النشر 2020 The Space Grotesk Project Authors، https://github.com/floriankarsten/space-grotesk)، كما توزّعها Google Fonts | SIL Open Font License 1.1 (`src/ContextIndex.Web/wwwroot/fonts/OFL-*.txt`) | خطوط واجهة الويب المستضافة ذاتيًا (`src/ContextIndex.Web/wwwroot/fonts`)؛ يُستخدم Space Grotesk SemiBold لكتابة الشعار النصي للعلامة (`docs/brand`) والعناوين البارزة |
| Noto Sans Arabic (المجموعة الفرعية arabic لخط الويب المتغير، Google Fonts v33، `noto-sans-arabic.woff2`؛ SHA-256 `ce85091f020920b65762b387b194ef59457ea5b25b760f2dcc35240a94bb8669`)، حقوق النشر 2022 The Noto Project Authors | SIL Open Font License 1.1 (`src/ContextIndex.Web/wwwroot/fonts/OFL-NotoSansArabic.txt`) | اللغة العربية في الواجهة، مستضاف ذاتيًا (`src/ContextIndex.Web/wwwroot/fonts`) |
| flag-icons 7.6.0 (lipis/flag-icons، https://github.com/lipis/flag-icons؛ حزمة npm `flag-icons`): تسعة أعلام بنسبة 4:3 نُسخت دون تعديل من `flags/4x3/` (`us`، `ch`، `sy`، `tr`، `fr`، `es`، `it`، `pt`، `gr`)؛ `sy.svg` هو علم سوريا الحالي (أخضر وأبيض وأسود مع ثلاث نجوم حمراء، اعتُمد في 2025). SHA-256: us `e7be4240cf57987926673708f09233be1ab6bdf35acc7b86bd32a263f197a2a7`، ch `ac676cd39d7032988598ef2dd73f6bebcd767738e3e469705d6a437835ac485c`، sy `04c5e853ade8f2e5585a3c42e9c1a1a80248125acf6a44afa85e9bbf36cd96c5`، tr `256a1d6afbedb9f731566982331a1cd1ad14aba211b8a61d338855879505e74f`، fr `a526851c372e3372b1596be71af355ea72b1650bbc4c06e6e2c226900d3de6cc`، es `f9cfaff858e95f830733ade9591037b5322dfb5827a53b70956a3d190bb49b9a`، it `9fa88118818d9b64838f578e2babcca3d0630aed21b5c33b34aff7ac5ce506bc`، pt `a7a2cf0b44aaaaf4f3bdc0ee0fa308ec7085bdfedd3f72da1473d43fd2a569fb`، gr `a184070f7678b06777be8ac38cb05ba41829591a6dac9b64b2b72db66aec82f5` | MIT (`src/ContextIndex.Web/wwwroot/lib/flag-icons/LICENSE.txt`) | أعلام أداة اختيار اللغة، مستضافة ذاتيًا ضمن `src/ContextIndex.Web/wwwroot/lib/flag-icons` (دون CDN؛ لا يعرض Windows رموز الأعلام التعبيرية) |
| Cytoscape.js 3.34.4 (`dist/cytoscape.esm.min.mjs` من حزمة npm، دون تعديل، باسم `cytoscape.esm.min.js`؛ SHA-256 `0d7e373a706f0f01d6fb7a6ccf04988c01307cee1c2f9bcc7b068e9f6b431e3f`) | MIT (`src/ContextIndex.Web/wwwroot/lib/cytoscape/LICENSE.txt`) | لوحة الرسم في مستكشف البنية والرسم البياني، مستضافة ذاتيًا ضمن `src/ContextIndex.Web/wwwroot/lib/cytoscape` (دون CDN) |
| LLamaSharp 0.30.0 (SciSharp) | MIT | الاستدلال المحلي للمحادثة (`src/ContextIndex.Infrastructure.LlamaCpp`)، يُحمَّل فقط عندما تولّد محادثة الذكاء الاصطناعي إجابات باستخدام نموذج محلي |
| LLamaSharp.Backend.Cpu 0.30.0: مكتبات llama.cpp وggml الأصلية (ggml-org) التي بناها مشروع LLamaSharp | MIT | الاستدلال باستخدام CPU (متغيرات AVX-512/AVX2/AVX/no-AVX على x64، وARM64، وMetal على Apple Silicon)؛ تُنسخ ملفات بيئة التشغيل المستهدفة فقط |
| LLamaSharp.Backend.Vulkan.Windows 0.30.0 وLLamaSharp.Backend.Vulkan.Linux 0.30.0: مكتبات llama.cpp وggml الأصلية مع الواجهة الخلفية Vulkan الخاصة بـ ggml (ggml-org؛ مظلّلات SPIR-V المضمّنة فيها جزء من ggml) التي بناها مشروع LLamaSharp | MIT | الاستدلال باستخدام GPU على win-x64 وlinux-x64 عبر محمِّل Vulkan الخاص ببرنامج تشغيل GPU (غير مرفق: يأتي `vulkan-1.dll` / `libvulkan.so.1` مع برنامج التشغيل)؛ تُنسخ ملفات بيئة التشغيل المستهدفة فقط، ولا تُضمَّن في صورة الحاوية |
| CommunityToolkit.HighPerformance، System.Linq.Async، Microsoft.Extensions.AI.Abstractions (تبعيات LLamaSharp) | MIT | بيئة تشغيل المحادثة |
| libgomp1 (بيئة تشغيل GCC OpenMP، حزمة Ubuntu مثبّتة في صورة الحاوية؛ الصورة الأساسية `mcr.microsoft.com/dotnet/aspnet:11.0`، Ubuntu 26.04) | GPL-3.0 مع GCC Runtime Library Exception | تتطلبها مكتبات llama.cpp على Linux؛ غير مضمّنة في أرشيفات التطبيق (حزمة نظام) |
| تمييز البنية النحوية في إجابات المحادثة (`src/ContextIndex.Web/Components/Shared/CodeHighlighter.cs`) | الكود البرمجي للمشروع نفسه (CISAL 1.1) | لا تُستخدم أداة تمييز من جهة خارجية |

**نماذج التضمين (لا تُوزَّع، ينزّلها المسؤول عند الطلب، مراجعات مثبّتة، يُتحقَّق منها باستخدام SHA-256):**

| النموذج (معرّف الكتالوج) | مستودع المصدر @ المراجعة | الترخيص |
|---|---|---|
| `multilingual-e5-small`، `multilingual-e5-small-fp16` | `Xenova/multilingual-e5-small` @ `761b726dd34fb83930e26aab4e9ac3899aa1fa78` (تحويل إلى ONNX للنموذج `intfloat/multilingual-e5-small`؛ `onnx/model_quantized.onnx` بصيغة int8، و`onnx/model_fp16.onnx` لنموذج GPU الاختياري) | MIT |
| `embeddinggemma-300m` | `onnx-community/embeddinggemma-300m-ONNX` @ `5090578d9565bb06545b4552f76e6bc2c93e4a66` (من `google/embeddinggemma-300m`) | [شروط استخدام Gemma](https://ai.google.dev/gemma/terms) و[سياسة الاستخدام المحظور لـ Gemma](https://ai.google.dev/gemma/prohibited_use_policy) – تُعرضان في الواجهة؛ يتطلب التنزيل قبولًا صريحًا (يُسجَّل في سجل التدقيق) |
| `qwen3-embedding-0.6b` | `onnx-community/Qwen3-Embedding-0.6B-ONNX` @ `c25a394dd583836952667c12f008335071b3f43d` (من `Qwen/Qwen3-Embedding-0.6B`) | Apache-2.0 |
| `bge-m3` | `BAAI/bge-m3` @ `5617a9f61b028005a4858fdac845db406aefb181` | MIT |
| `snowflake-arctic-embed-l-v2.0` | `Snowflake/snowflake-arctic-embed-l-v2.0` @ `ac6544c8a46e00af67e330e85a9028c66b8cfd9a` | Apache-2.0 |

**نماذج المحادثة (لا تُوزَّع، ينزّلها المسؤول عند الطلب بعد قبول الترخيص (يُسجَّل في سجل التدقيق)، مراجعات مثبّتة، يُتحقَّق منها باستخدام SHA-256؛ لا ينفّذ ContextIndex أي شيء من هذه المستودعات):**

| النموذج (معرّف الكتالوج) | مستودع المصدر @ المراجعة، الملف | الترخيص |
|---|---|---|
| `qwen3-4b-q4km` | `Qwen/Qwen3-4B-GGUF` @ `bc640142c66e1fdd12af0bd68f40445458f3869b`، `Qwen3-4B-Q4_K_M.gguf` (2,497,280,256 بايت) | Apache-2.0 |
| `qwen3-8b-q4km` | `Qwen/Qwen3-8B-GGUF` @ `7c41481f57cb95916b40956ab2f0b139b296d974`، `Qwen3-8B-Q4_K_M.gguf` (5,027,783,488 بايت؛ SHA-256 `d98cdcbd03e17ce47681435b5150e34c1417f50b5c0019dd560e4882c5745785`) | Apache-2.0 |
| `qwen3-1.7b-q8` | `Qwen/Qwen3-1.7B-GGUF` @ `90862c4b9d2787eaed51d12237eafdfe7c5f6077`، `Qwen3-1.7B-Q8_0.gguf` (1,834,426,016 بايت؛ SHA-256 `061b54daade076b5d3362dac252678d17da8c68f07560be70818cace6590cb1a`) | Apache-2.0 |
| `gemma-3-4b-it-q4km` | `ggml-org/gemma-3-4b-it-GGUF` @ `d0976223747697cb51e056d85c532013931fe52e`، `gemma-3-4b-it-Q4_K_M.gguf` (2,489,757,856 بايت؛ تحويل للنموذج `google/gemma-3-4b-it`) | [شروط استخدام Gemma](https://ai.google.dev/gemma/terms) و[سياسة الاستخدام المحظور لـ Gemma](https://ai.google.dev/gemma/prohibited_use_policy) |
| `phi-4-mini-instruct-q4km` | `unsloth/Phi-4-mini-instruct-GGUF` @ `78eb92a46fc37e6b524df991ed9aca9bc6aa7b80`، `Phi-4-mini-instruct-Q4_K_M.gguf` (2,491,874,272 بايت؛ تكميم للنموذج `microsoft/Phi-4-mini-instruct`) | MIT |
| `granite-4.0-micro-q4km` | `ibm-granite/granite-4.0-micro-GGUF` @ `55cded3dcb8ab9f0fdd5373f4e960ffb7fda1c61`، `granite-4.0-micro-Q4_K_M.gguf` (2,099,502,528 بايت) | Apache-2.0 |
| `granite-3.3-2b-instruct-q4km` | `ibm-granite/granite-3.3-2b-instruct-GGUF` @ `7cdf86ccd1f1bb3491c9b7017b033f2e51367397`، `granite-3.3-2b-instruct-Q4_K_M.gguf` (1,545,303,328 بايت) | Apache-2.0 |
| `qwen2.5-0.5b-instruct-q4km` | `Qwen/Qwen2.5-0.5B-Instruct-GGUF` @ `9217f5db79a29953eb74d5343926648285ec7e67`، `qwen2.5-0.5b-instruct-q4_k_m.gguf` (491,400,032 بايت) | Apache-2.0 |
| `qwen3-vl-2b-instruct-q4km` | `Qwen/Qwen3-VL-2B-Instruct-GGUF` @ `52d6c8ffea26cc873ac5ad116f8631268d7eb503`، `Qwen3VL-2B-Instruct-Q4_K_M.gguf` (1,107,409,952 بايت؛ SHA-256 `089d75c52f4b7ffc56ba998ffc50aae89fcafc755f9e7208aacca281dca6c2ae`) + `mmproj-Qwen3VL-2B-Instruct-Q8_0.gguf` (445,053,216 بايت؛ SHA-256 `f9a68fabba69c3b81e153367b2c7521030b0fa8bb0de400c9599c8e6725f9c82`) | Apache-2.0 |
| `qwen3-vl-8b-instruct-q4km` | `Qwen/Qwen3-VL-8B-Instruct-GGUF` @ `f982a07559d4a2f6c8744d840bf6fccab30eea96`، `Qwen3VL-8B-Instruct-Q4_K_M.gguf` (5,027,784,800 بايت؛ SHA-256 `67d1659bfe71b89d50b45a4ad1a9e5b997e5bb16ce5da66a6a6167abd569e9e2`) + `mmproj-Qwen3VL-8B-Instruct-Q8_0.gguf` (752,289,728 بايت؛ SHA-256 `c6ba85508d82f42590e6eb77d5340369ab6fecf107a7561d809523d8aa5f3bfd`) | Apache-2.0 |

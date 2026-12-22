---
title: "الاختبارات"
description: "مجموعات الاختبارات الأربع، وكيفية تشغيلها وتصفيتها، وكل متغير بيئة لتفعيل الاختبارات الاختيارية، وسياسة الاختبارات غير المستقرة، وقواعد كتابة اختبارات موثوقة، ومواقع اختبارات التراجع الأمني."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

يضم ContextIndex أربع مجموعات اختبارات، تستخدم جميعها **xUnit v3** مع **Microsoft.Testing.Platform** (`global.json`). تُشغَّل المجموعات الأربع لكل تغيير
قبل وصوله إلى `main` ([المساهمة](./contributing.md#workflow)). تجد الخطوات الأولى (البناء، وتثبيت Chromium، ومتغير PostgreSQL)
في [التشغيل من Visual Studio](./visual-studio#tests)؛ وهذه الصفحة هي المرجع.

## مجموعات الاختبارات الأربع {#the-four-suites}

| مجموعة الاختبارات | ما تختبره | ملاحظات |
|---|---|---|
| `tests/ContextIndex.UnitTests` | المحلِّلات (C# وSQL وMarkdown وMermaid وHTML وDart والمحلِّل البنيوي للكود البرمجي والإعدادات وملفات البيان)، وإدارة الإصدارات، والدوال المساعدة الأمنية الصغيرة | **يجب ألا تتضمن مرجعًا إلى EF Core**: تعتمد اختبارات محلِّل C# على تعذّر حل أنواع EF Core. لذلك توجد الاختبارات السريعة للوحدات ضمن اختبارات التكامل (`Modules/`). |
| `tests/ContextIndex.IntegrationTests` | الوحدات، والبحث ومدى صلة النتائج، ومخازن المعرفة على SQLite وPostgreSQL، وMCP (بما في ذلك خادم stdio الفعلي)، وGit، والمكوّنات الإضافية، وOAuth، والأمان، ومستند OpenAPI، والترقيات والترحيلات، والمحادثة، والإشعارات، والمراقبة، وإحصاءات الاستخدام | تشغّل CLI في عملية فرعية؛ ويعمل تطبيق الويب داخل العملية نفسها (`WebTestFactory`). تُسمّى المجلدات بحسب المجال (`Mcp/` و`Git/` و`Upgrades/` و`Relevance/` و`Performance/` و…). |
| `tests/ContextIndex.Web.Tests` | مكوّنات Blazor باستخدام bUnit، وملفات الموارد للغات التسع جميعها | سريعة، ولا تحتاج إلى متصفح. |
| `tests/ContextIndex.E2ETests` | تطبيق الويب الفعلي في Chromium دون واجهة باستخدام Playwright لـ.NET | تبدأ كل فئة اختبار خادمها الخاص (بتركيب مكوّنات الإنتاج على منفذ متاح لعنوان الاسترجاع المحلي، ودليل بيانات مؤقت، وتضمينات اختبار حتمية ما لم يحتج الاختبار إلى النموذج الفعلي)؛ ويحصل كل اختبار على سياق متصفح جديد. تُشغَّل مجموعات الاختبارات بالتوازي باستخدام 4 مؤشرات ترابط على الأكثر (`xunit.runner.json`). |

`tests/ContextIndex.TestIdentityProvider` هو موفّر OpenID Connect محاكى تستخدمه اختبارات تسجيل الدخول، ويُستخدم أيضًا لتجربة تسجيل الدخول الموحّد
يدويًا ([التشغيل من Visual Studio](./visual-studio#contextindextestidentityprovider))؛ وهو ليس مجموعة اختبارات.

## تشغيل الاختبارات {#running-the-tests}

```bash
dotnet build ContextIndex.sln -c Release
dotnet test --project tests/ContextIndex.UnitTests -c Release --no-build
dotnet test --project tests/ContextIndex.IntegrationTests -c Release --no-build
dotnet test --project tests/ContextIndex.Web.Tests -c Release --no-build
dotnet test --project tests/ContextIndex.E2ETests -c Release --no-build
```

لتشغيلها جميعًا دفعة واحدة: `pwsh ./scripts/verify.ps1` (في Windows PowerShell 5.1: `powershell -ExecutionPolicy Bypass -File scripts\verify.ps1`) أو
`bash scripts/verify.sh`. تستعيد البرامج النصية الأدوات، وتبني بإعداد Release، وتشغّل مجموعات الاختبارات؛ وتتوقف مع رسالة إرشادية إذا لم يكن Chromium الخاص بـPlaywright
مثبّتًا. يتجاوز `CONTEXTINDEX_SKIP_E2E=1` اختبارات المتصفح.

عوامل التصفية هي خيارات في Microsoft.Testing.Platform، وتأتي بعد `--`:

```bash
dotnet test --project tests/ContextIndex.E2ETests -- --filter-class "*SearchTests"
dotnet test --project tests/ContextIndex.E2ETests -- --filter-method "*Folders*"
dotnet test --project tests/ContextIndex.IntegrationTests -- --filter-not-trait "Category=Performance"
```

تحمل اختبارات الأداء السمة `Category=Performance`؛ استبعدها على جهاز مشغول.

### ما يُشغّله CI {#what-ci-runs}

يبني `.github/workflows/ci.yml` بإعداد Release ويشغّل مجموعات الاختبارات الأربع على `ubuntu-latest` و`windows-latest` و`macos-latest` (Apple Silicon)
و`ubuntu-24.04-arm`. وعلى `ubuntu-latest` فقط، ينفّذ أيضًا ما يلي:

- يبدأ خدمة `pgvector/pgvector:pg17` ويضبط `CONTEXTINDEX_TEST_POSTGRES` و`CONTEXTINDEX_TEST_POSTGRES_ADMIN`، لتشغيل
  اختبارات PostgreSQL؛
- ينزّل نموذج التضمين الافتراضي باستخدام `contextindex models download` ويضبط `CONTEXTINDEX_TEST_MODEL_DIR`، لتشغيل اختبارات
  النموذج الفعلي؛
- يتحقق من عدم إيداع أي بيانات تشغيل أو أسرار.

عند إخفاق اختبار متصفح، تُرفع لقطات الشاشة والتتبّعات الخاصة به ضمن ناتج البناء `playwright-artifacts-<os>`. تُشغَّل GitHub Actions بمجرد أن يصبح
المستودع عامًا؛ وحتى ذلك الحين، يُجرى التحقق نفسه محليًا ([المساهمة](./contributing.md#workflow)).

## الاختبارات الاختيارية ومتغيراتها {#opt-in-variables}

تُتجاوز الاختبارات التي تحتاج إلى شيء غير متوفر على الجهاز الافتراضي **مع ذكر السبب** عندما لا يكون متغيرها مضبوطًا (مثلًا:
<span class="ci-msg">Set CONTEXTINDEX_TEST_POSTGRES to a PostgreSQL (with pgvector) connection string to run this test.</span>).
الاختبار المتجاوز ليس اختبارًا ناجحًا: اذكر في طلب السحب مجموعات الاختبارات الاختيارية التي شغّلتها.

### اختبارات PostgreSQL {#postgresql-tests}

| المتغير | التأثير |
|---|---|
| `CONTEXTINDEX_TEST_POSTGRES` | سلسلة اتصال PostgreSQL (لمستخدم لديه CREATEDB ويمكنه تفعيل pgvector). يشغّل اختبارات مخزن PostgreSQL، واختبارات ترقية PostgreSQL، ومسار المعالجة الكامل (`EndToEndIndexingTests` و`CrossProjectImpactTests` والفهرسة والبحث المتزامنين) على PostgreSQL أيضًا؛ وفي مجموعة E2E يشغّل اختبار اختيار قاعدة البيانات. تنشئ كل فئة اختبار قاعدة بيانات خاصة بها باسم `ci_test_<random>` وتحذفها بعد ذلك. |
| `CONTEXTINDEX_TEST_POSTGRES_ADMIN` | اتصال بصلاحيات **مستخدم فائق** بخادم يعتمد المصادقة بكلمة مرور، لاختبارات الموصل والأدوار (التي تنشئ أدوارها الخاصة وتحذفها) و`DockerInitScriptTests`. |
| `CONTEXTINDEX_TEST_POSTGRES_ROOT_CERT` | اختياري: شهادة الجذر لفحوص TLS في اختبارات الموصل. |
| `CONTEXTINDEX_TEST_EVAL_POSTGRES=1` | يشغّل تقييم جودة الاسترجاع على PostgreSQL أيضًا (مع `CONTEXTINDEX_TEST_MODEL_DIR`). |

لتشغيل خادم محلي: `docker run -d -p 5432:5432 -e POSTGRES_PASSWORD=<password> pgvector/pgvector:pg17`. لا توجّه هذه المتغيرات مطلقًا إلى
قاعدة بيانات تحتوي على بيانات فعلية.

### نماذج التضمين ومدى صلة النتائج {#embedding-models-and-relevance}

| المتغير | التأثير |
|---|---|
| `CONTEXTINDEX_TEST_MODEL_DIR` | مجلد يحتوي على `model.onnx` و`tokenizer.json` لنموذج multilingual-e5-small. يشغّل اختبارات نموذج التضمين الفعلي، واختبارات حدود جودة الاسترجاع، وفي مجموعة E2E اختبار تنزيل النموذج (الذي يُقدَّم من مرآة محلية عبر `ContextIndex:Models:DownloadBaseUrl`، دون إنترنت). |
| `CONTEXTINDEX_TEST_MODELS_ROOT` | مجلد يحتوي على مجلد فرعي لكل معرّف نموذج في الكتالوج: لاختبار معرّفات الوحدات النصية (tokens) التي يُخرجها مقسِّم النص (tokenizer) مقابل القيم المرجعية المعتمدة، والمتجهات المرجعية للنماذج الأخرى في الكتالوج. |
| `CONTEXTINDEX_TEST_COMPARE_MODELS` | معرّفات نماذج من الكتالوج مفصولة بفواصل لمقارنة النماذج (`EmbeddingModelComparisonTests`)؛ يتطلب `CONTEXTINDEX_TEST_MODELS_ROOT` و`CONTEXTINDEX_TEST_EFCORE_DIR`. للقياس فقط، دون عتبات؛ يكتب `eval-<id>.json` و`throughput.txt` في `CONTEXTINDEX_TEST_EVAL_REPORT_DIR` (الافتراضي: المجلد المؤقت). شغّل كل دالة اختبار على حدة للحصول على قياس ذي دلالة لمعدل المعالجة. |
| `CONTEXTINDEX_TEST_EFCORE_DIR` | نسخة عمل من `https://github.com/dotnet/efcore` (سُجّلت الأرقام عند الإيداع `f1dcd5a7bea8d821c39f3784fbd95e4e9a81a98c`): وهي مجموعة البيانات المستخدمة في بوابة التحقق من جودة الاسترجاع (`RetrievalQualityTests`، مع `CONTEXTINDEX_TEST_MODEL_DIR`؛ يجب أن يبقى كل من Recall@10 وMRR@10 ضمن فارق نقطة واحدة عن `TestData/retrieval-eval/baseline.json`) وفي مقارنة النماذج. تستغرق فهرستها بضع دقائق. |
| `CONTEXTINDEX_TEST_EVAL_REPORT` | ملف لتقرير تقييم جودة الاسترجاع المفصّل بحسب الاستعلام. |
| `CONTEXTINDEX_TEST_COMPARE_PRECISION=1` | يقارن درجات الدقة العددية للنماذج (مع `CONTEXTINDEX_TEST_FP16_MODEL_DIR` لنموذج fp16). |
| `CONTEXTINDEX_TEST_EMBEDDINGS_ACCELERATION` | العتاد الذي يستخدمه موفّر ONNX المدمج في اختبارات مدى صلة النتائج: `Auto` (الافتراضي) أو `Cpu` أو `DirectML`. |
| `CONTEXTINDEX_MEASURE_SEARCH_QUALITY=1` | يشغّل قياس جودة البحث. |

### نماذج محادثة الذكاء الاصطناعي وGPU {#ai-chat-models-and-gpu}

| المتغير | التأثير |
|---|---|
| `CONTEXTINDEX_TEST_CHAT_MODEL` | ملف GGUF (مثل `qwen2.5-0.5b-instruct-q4_k_m.gguf` من الكتالوج): لتوليد محلي فعلي في اختبارات التكامل وE2E. يكتب `CONTEXTINDEX_TEST_CHAT_TRANSCRIPT` نص المحادثة في ملف. |
| `CONTEXTINDEX_TEST_REASONING_MODELS_DIR` | مجلد يحتوي على نماذج محادثة من الكتالوج لاختبارات المساعد الفعلية؛ يحدد `CONTEXTINDEX_TEST_REASONING_MODEL` النموذج (الافتراضي `qwen3-4b-q4km`، و`qwen3-1.7b-q8` لاختبار لقطة شاشة حالة GPU). |
| `CONTEXTINDEX_TEST_GPU=1` | يشغّل اختبارات GPU الفعلية. تضبط تفاصيلها المتغيرات `CONTEXTINDEX_TEST_GPU_MODE` (`auto` افتراضيًا، أو `off`) و`CONTEXTINDEX_TEST_GPU_LAYERS` و`CONTEXTINDEX_TEST_GPU_FORCE=1` و`CONTEXTINDEX_TEST_GPU_RESULTS` (ملف لنتائج JSON). |
| `CONTEXTINDEX_TEST_GPU_PLACEMENT=1` | يشغّل اختبارات توزيع النماذج على الأجهزة؛ يحدد `CONTEXTINDEX_TEST_SECOND_MODEL` النموذج الثاني (الافتراضي `qwen3-4b-q4km`). |
| `CONTEXTINDEX_TEST_PINNED_MODELS_DIR` | مجلد يحتوي على ملفّي Qwen3 4B وGemma 3 4B من الكتالوج: لاختبار تثبيت كل نموذج على جهاز معيّن. |
| `CONTEXTINDEX_TEST_PARALLEL_MODELS_DIR` | مجلد يحتوي على ملفّي Qwen3 1.7B وGemma 3 4B من الكتالوج: لاختبار نموذجين ومحادثات متوازية. |
| `CONTEXTINDEX_TEST_VISION_MODELS_DIR` | مجلد يحتوي على ملفي Qwen3-VL 2B من الكتالوج (النموذج وملف الإسقاط)؛ مع `CONTEXTINDEX_TEST_VISION_IMAGE` (صورة PNG يظهر فيها العدد 4417): يقرأ نموذج حقيقي صورة مرفقة. يشغّله `CONTEXTINDEX_TEST_VISION_CPU=1` من دون بطاقة الرسوميات. |
| `CONTEXTINDEX_TEST_LOAD_PROGRESS=1` | اختبارات تقدّم تحميل النموذج (`CONTEXTINDEX_TEST_LOAD_PROGRESS_RESULTS` للنتائج). |

لا تنزّل هذه الاختبارات أي شيء: ضع ملفات النماذج هناك بنفسك (مثلًا باستخدام CLI، عبر [`contextindex models`](../cli/models.md)، أو
صفحة *نماذج الذكاء الاصطناعي المحلية* في تثبيت تجريبي).

### القياسات واختبارات الأداء المرجعية ولقطات الشاشة {#measurements-benchmarks-and-screenshots}

| المتغير | التأثير |
|---|---|
| `CONTEXTINDEX_BENCHMARK` | أعداد المشاريع لاختبار الأداء المرجعي متعدد المشاريع، مثل `1,10,30`؛ تحدد `CONTEXTINDEX_BENCHMARK_STORAGE` و`…_LAYOUT` و`…_DATABASE` و`…_CONNECTOR` و`…_OUT` الإعداد وملف التقرير. |
| `CONTEXTINDEX_TEST_VECTOR_DB`, `CONTEXTINDEX_TEST_VECTOR_PROJECT` | قياس ذاكرة المتجهات باستخدام قاعدة بيانات مشروع SQLite موجودة. |
| `CONTEXTINDEX_STRESS_PLUGIN_CONTEXTS=1` | يشغّل اختبارات الإجهاد لسياقات تحميل المكوّنات الإضافية (`PluginLoadContextStressTests`: 200 عملية تفعيل وستة مضيفين للاختبار في عملية واحدة)، ويغيّر `CONTEXTINDEX_STRESS_PLUGIN_CONTEXTS_ROUNDS` عدد عمليات التفعيل. |
| `CONTEXTINDEX_OVERHEAD_REPORT` | ملف لتقرير كلفة المراقبة الإضافية. |
| `CONTEXTINDEX_PERF_REPORT` | ملف لتقرير أداء مستكشف الرسم البياني. |
| `CONTEXTINDEX_API_EXAMPLES` | ملف لأمثلة API التخزين المسجّلة. |
| `CONTEXTINDEX_E2E_SCREENSHOTS` | مجلد: يشغّل اختبارات لقطات الشاشة في مجموعة E2E. يفعل `CONTEXTINDEX_GS_SCREENSHOTS` الشيء نفسه للبحث الشامل. |
| `CONTEXTINDEX_E2E_HEADED=1` | يعرض المتصفح أثناء تشغيل اختبارات E2E. |
| `CONTEXTINDEX_RECORD_MIGRATION_HISTORY=1` | يسجّل قيم التجزئة للترحيلات ([ترحيلات قاعدة البيانات](./database-migrations.md#the-recorded-migration-history)). |

لقطات شاشة التوثيق ليست اختبارات: بل تأتي من المولّد الموجود في `tools/showcase` ([التوثيق
ولقطات الشاشة](./documentation.md)).

## كتابة اختبارات موثوقة {#writing-reliable-tests}

- **العزل.** لكل اختبار بياناته الخاصة: دليل بيانات مؤقت، وقاعدة بيانات PostgreSQL خاصة به (`ci_test_<random>`)، وخادم خاص به
  في مجموعة E2E. لا تعتمد مطلقًا على ترتيب الاختبارات أو على دليل بيانات المطوّر. نظّف ما تنشئه (قواعد البيانات والأدوار
  والملفات)، حتى عند إخفاق الاختبار.
- **تجنّب فترات الانتظار الثابتة.** في اختبارات المتصفح، انتظر باستخدام تأكيدات Playwright (`Expect(…).ToHaveTextAsync`)، ولا تستخدم `Task.Delay` مطلقًا.
  ينتظر `GotoAsync` في البنية التحتية لاختبارات E2E جاهزية Blazor للتفاعل (`#ci-interactive[data-interactive=true]`). وفي اختبارات التكامل،
  انتظر تحقق شرط مع مهلة زمنية، بدلًا من الانتظار لمدة محددة.
- **المحدِّدات.** فضّل محدِّدات الدور والتسمية (`GetByRole` و`GetByLabel`) مع نصوص الواجهة الإنجليزية؛ وأضف سمات `data-testid`
  للعناصر البنيوية التي لا تحمل اسمًا يمكن لتقنيات تسهيل الوصول قراءته.
- **تُخفق مجموعة E2E عند ظهور أخطاء غير متوقعة في وحدة التحكم، أو إخفاق الطلبات، أو ظهور شريط أخطاء Blazor.** أصلح السبب بدلًا من استبعاد
  الرسالة بالتصفية.
- **التضمينات الحتمية.** تستخدم اختبارات E2E ومعظم اختبارات التكامل تضمينات اختبار حتمية؛ ولا تحتاج إلى `CONTEXTINDEX_TEST_MODEL_DIR`
  إلا الاختبارات المعلَّمة بأنها تتطلب النموذج الفعلي.
- **حدود التأكيدات الزمنية** متساهلة (لمراعاة أجهزة CI الواقعة تحت حمل مرتفع)؛ توضع القيم المقيسة في متغير تقرير، لا في
  التأكيد.
- **اختبارات المحلِّلات** تتحقق من أرقام الأسطر الدقيقة ودرجة اليقين؛ وعندما يتغير محلِّل، ارفع قيمة `Version` الخاصة به ([المحلِّلات
  واللغات](./analyzers.md#where-the-code-is)).
- **عند إخفاق اختبارات المتصفح**، تُكتب لقطة شاشة للصفحة كاملة وتتبّع Playwright في
  `tests/ContextIndex.E2ETests/bin/<Configuration>/net11.0/playwright-artifacts/`؛ افتح التتبّع باستخدام
  `pwsh tests/ContextIndex.E2ETests/bin/<Configuration>/net11.0/playwright.ps1 show-trace <file>.trace.zip`.

## الاختبارات غير المستقرة {#flaky-tests}

الاختبار الذي يُخفق أحيانًا دون تغيير في الكود البرمجي يدل على عيب في الاختبار أو في المنتج. السياسة:

1. **تعامل أولًا مع كل إخفاق على أنه حقيقي.** راجع تفاصيل الإخفاق ولقطة الشاشة والتتبّع قبل إعادة تشغيل أي شيء.
2. **أعد تشغيل الاختبار المخفق بمفرده** (`--filter-class` / `--filter-method`). إذا نجح بمفرده ولم يُخفق إلا مع اختبارات أخرى أو
   تحت الحمل، فهو غير مستقر: بسبب افتراض زمني، أو حالة مشتركة، أو انتظار مفقود.
3. **أبلغ عنه.** يسرد وصف طلب السحب مرات إعادة تشغيل الاختبارات المعروفة بعدم استقرارها مع أعدادها (يطلب القالب ذلك ضمن
   *Verification*). افتح تذكرة لأي اختبار غير مستقر جديد.
4. **أصلح السبب** (انتظار مفقود، أو مورد مشترك، أو حالة تسابق في المنتج). لا تضف محاولات إعادة تلقائية، أو فترات انتظار ثابتة أطول، أو تجاوزات
   شاملة؛ ولا يُتجاوز اختبار يتعذّر إصلاحه فورًا إلا مع ذكر سبب صريح يحدد التذكرة.
5. الإخفاق الذي يتكرر عند تشغيل الاختبار بمفرده هو إخفاق حقيقي: ويمنع الدمج.

## اختبارات التراجع الأمني {#security-regression-tests}

هذه اختبارات تكامل في `tests/ContextIndex.IntegrationTests`، ما لم تُذكر مجموعة الاختبارات بالاسم:

| المجال | فئات الاختبار |
|---|---|
| الحسابات المحلية، وسياسة كلمة المرور، وقفل الحساب، والاسترداد عبر CLI | `AuthenticationSecurityTests`, `CentralModeAuthenticationTests`, `CliAccountRecoveryTests` |
| إعداد التشغيل الأول | `SetupSecurityTests` |
| الجلسات، وملفات تعريف الارتباط، وCSRF، والحماية من تزوير الطلبات | `SessionSecurityTests`, `HttpHardeningTests`, `CentralModeHardeningTests`, `AuthenticationSecurityTests` |
| التخويل، وعزل المشاريع، وإعادة التحقق من صلاحيات المسؤول | `ProjectIsolationTests`, `AuthorizationMatrixTests`, `WebSecurityTests`, `LinkAndPathExposureTests`, `Reports/ReportTests`, UnitTests `Security/AccessScopeTests` |
| مفاتيح API | `ApiKeySecurityTests`, `WebSecurityTests` |
| خادم OAuth، وOpenID Connect الخارجي | `OAuth/OAuthAuthorizationServerTests`, `OAuth/OAuthDynamicRegistrationTests`, `OAuth/ExternalOidcSignInTests` |
| الترويسات، وCSP، وHSTS، وتصفية المضيف، والترويسات المُمرَّرة | `HttpHardeningTests`, `CentralModeHardeningTests`, `ExplicitAllowedHostsTests`, `SetupSecurityTests`, E2E `ContentSecurityPolicyTests` |
| تقييد المعدل، وحدود الطلبات | `RateLimitingTests`, `AnonymousRateLimitingTests`, `HttpHardeningTests`, `ProjectIsolationTests` |
| تنقية رسائل الأخطاء | `ErrorSanitizingTests`, UnitTests `Security/SafeErrorsTests` |
| سياسة المصادر، وتعزيز أمان Git، والمصادر للقراءة فقط، والملفات المفتوحة | `SourcePolicyTests`, `Git/GitHardeningTests`, `Git/GitSourceTests`, `IndexingRobustnessTests`, `Indexing/IndexingLeaseAndReadOnlyTests`, UnitTests `Security/OpenedFilesTests` |
| أدوات MCP للقراءة فقط | `Mcp/McpHttpProtocolTests`, `Mcp/McpStdioProtocolTests` |
| المكوّنات الإضافية | `PluginLoaderTests`, `PluginIntegrityTests`, `Indexing/SecureDefaultsTests` |
| حماية حلقة المفاتيح، والأسرار في السجلات، والتدقيق | `DataProtectionKeyTests`, `OAuth/SecretLoggingTests`, `Audit/AuditCoverageTests`, `Audit/ConfigurationAuditTests` |
| الاتصالات الصادرة (النماذج والتضمينات) | `OutboundConnectionTests`, `Indexing/SecureDefaultsTests` |
| محادثة الذكاء الاصطناعي: العزل، والتخويل، والاستشهادات، وحقن الموجّهات، وحجب المعلومات الحساسة، والتنزيلات، والموافقة على استخدام نقاط النهاية البعيدة | `Chat/ChatPipelineTests`, `Chat/ChatDownloadTests`, `Chat/ChatRagUnitTests`, `Chat/ChatConcurrencyTests`, `OpenApi/OpenApiDocumentTests`, Web.Tests `ChatUiTests` |
| محادثة الذكاء الاصطناعي: أوضاع الإجابة، ونسب المعلومات إلى مصادرها، والبحث في الويب، والذاكرة | `Chat/ChatModesTests`, `Chat/ChatWebSearchTests`, `Chat/ChatAttributionTests`, `OutboundConnectionTests` |
| برامج أدوار PostgreSQL النصية في Docker | `PostgreSql/DockerInitScriptTests` |
| الملفات المودَعة (دون بيانات تشغيل أو أسرار أو ملاحظات الذكاء الاصطناعي؛ ويذكر سير عمل CCA إصدار الاتفاقية وقيمة تجزئتها) | `RepositoryHygieneTests` |

أي تغيير في أحد هذه المجالات يستلزم إضافة اختبار أو توسيع اختبار قائم في الفئات المدرجة.

## صفحات ذات صلة {#related-pages}

- [التشغيل من Visual Studio: الاختبارات](./visual-studio#tests)
- [ترحيلات قاعدة البيانات: اختبار الترقيات](./database-migrations.md#testing-upgrades)
- [المساهمة والإصدارات](./contributing.md)
- [التوطين](./localization.md): اختبارات الموارد

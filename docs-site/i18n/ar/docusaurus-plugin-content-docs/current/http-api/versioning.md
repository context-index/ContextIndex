---
title: الإصدارات والحدود
description: إصدار API وقواعد التوافق وحدود المعدل وإعداداتها وأحجام الصفحات وحدود حجم الطلبات والعمليات طويلة المدة.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

## الإصدارات {#versions}

إصدار API جزء من المسار: **`/api/v1`**. وهو الإصدار الوحيد؛ ومستند OpenAPI هو `/openapi/v1.json`.

تُحدَّد إصدارات API مع إصدارات المنتج. يتبع ContextIndex [الترقيم الدلالي للإصدارات](https://semver.org): يصف رقم إصدار واحد المنتج بأكمله، وتحمل واجهة الويب وHTTP API وطريقتا نقل MCP وCLI وصورة الحاوية للبناء رقم الإصدار نفسه. يبيّن `GET /api/v1/health` (دون مصادقة) الإصدار الذي يعمل به الخادم:

```json
{ "status": "ok", "product": "ContextIndex", "version": "0.9.0-beta.1" }
```

| الإصدار | التغييرات التي قد يُدخلها على API |
|---|---|
| **رئيسي** (`2.0.0`) | تغييرات غير متوافقة في HTTP API أو أدوات MCP أو الإعدادات أو API المكوّنات الإضافية |
| **ثانوي** (`1.3.0`) | ميزات جديدة: نقاط نهاية جديدة ومعلمات اختيارية جديدة وخصائص جديدة للاستجابات |
| **تصحيحي** (`1.2.4`) | إصلاحات فقط |

:::warning[نسخة تجريبية عامة: إصدارات 0.x]

ما دام رقم الإصدار الرئيسي هو `0` (`0.9.0`، `0.10.0`، …)، فإن ContextIndex نسخة تجريبية عامة: قد تتضمن الإصدارات الثانوية تغييرات غير متوافقة. تُذكر هذه التغييرات بوضوح في CHANGELOG (في التطبيق: <span class="ci-ui" data-key="ChatOriginReleaseNotes">ملاحظات الإصدار</span>). تسري القواعد أعلاه بدءًا من `1.0.0`.

:::

لا يرسل ContextIndex ترويسات للإهمال أو إنهاء الدعم. للحفاظ على التوافق:

- اقرأ ملاحظات الإصدار قبل الترقية، وتحقق من الإصدار باستخدام `/api/v1/health`؛
- ولّد العملاء من `/openapi/v1.json` الخاص بالإصدار الذي تشغّله (فهو يُولَّد من الكود البرمجي لذلك الإصدار)؛
- تجاهل خصائص الاستجابة التي لا يعرفها عميلك: قد تظهر خصائص جديدة في الإصدارات الثانوية، وتُحذف من الاستجابات الخصائص التي تكون قيمتها `null`.

## حدود المعدل {#rate-limits}

تحمي حدود المعدل الخادم من البرامج النصية التي ترسل طلبات بلا ضابط ومن تخمين كلمات المرور ورموز الوصول. يتلقى الطلب المرفوض `429` مع `Retry-After` (بالثواني)، ومع [استجابة مشكلة](./errors.md#too-many-requests) للجهات التي تستدعي API وMCP وOAuth.

| السياسة | تنطبق على | التقسيم | افتراضي | الإعدادات (`ContextIndex:RateLimiting:…`) |
|---|---|---|---|---|
| API | كل نقطة نهاية ضمن `/api/v1` باستثناء `/health` وإدارة المكوّنات الإضافية؛ ونقطة نهاية MCP `/mcp` | مفتاح API، وإلا المستخدم، وإلا عنوان العميل | دلو الرموز (token bucket): يستوعب **240** طلبًا (`ApiBurst`، أي حصة دقيقة كاملة افتراضيًا)، ويُعاد ملؤه بـ **240** رمزًا كل دقيقة (`ApiRequestsPerMinute`) دون تجاوز سعته؛ وينتظر ما يصل إلى **20** طلبًا إضافيًا في قائمة انتظار (`ApiQueueLimit`) | `ApiRequestsPerMinute` (افتراضي: `ContextIndex:RemoteMcp:RequestsPerMinute`، وقيمته `240`)، `ApiBurst` (افتراضي: القيمة نفسها لـ `ApiRequestsPerMinute`؛ وتكون الأولوية للقيمة المحددة صراحةً)، `ApiQueueLimit` (`20`) |
| إدارة المكوّنات الإضافية | `/api/v1/admin/plugins…` | مفتاح API، وإلا المستخدم، وإلا عنوان العميل | **30** طلبًا في الدقيقة (نافذة ثابتة، دون قائمة انتظار) | `PluginAdminRequestsPerMinute` |
| تسجيل الدخول | نموذج تسجيل الدخول والإعداد عند التشغيل الأول وتسجيل العميل الديناميكي (`/connect/register`) | عنوان العميل | **10** محاولات كل **5 دقائق** (نافذة ثابتة) | `AuthPermitLimit`، `AuthWindow` (`00:05:00`) |
| OAuth | `/connect/authorize`، `/connect/token`، `/connect/revoke` | عنوان العميل | **60** طلبًا في الدقيقة (نافذة ثابتة) | – (ثابت) |

- **التقسيم.** لكل مفتاح API حصة مستقلة عن مفاتيح مالكه الأخرى وعن جلسة المتصفح الخاصة به. تُحتسب الطلبات التي لا تتضمن مفتاحًا لكل مستخدم؛ والطلبات المجهولة لكل عنوان عميل. في الوضع المركزي خلف وكيل عكسي، لا يُؤخذ عنوان العميل من `X-Forwarded-For` إلا للوكلاء الموثوق بهم (`ContextIndex:TrustedProxies`، `ContextIndex:TrustedNetworks`).
- **حصة دقيقة كاملة دفعة واحدة.** افتراضيًا، يمكن للجهة المستدعية إرسال طلبات الدقيقة البالغ عددها 240 طلبًا دون انتظار. كانت الإصدارات السابقة تضبط سعة دلو الرموز على نصف الحد لكل دقيقة، ولذلك كانت طلبات الجهة المستدعية تُرفض بعد 120 طلبًا؛ اضبط `ApiBurst` صراحةً إذا أردت أن تكون الدفعات القصيرة أصغر من الحد لكل دقيقة.
- **الطلبات في قائمة الانتظار تنتظر.** عندما يفرغ دلو الرموز، ينتظر ما يصل إلى `ApiQueueLimit` من طلبات الجهة المستدعية نفسها (الأقدم أولًا) حتى إعادة الملء التالية، وقد يستغرق ذلك دقيقة كاملة. يرى العملاء ذوو مهل الانتظار القصيرة هذه الحالات على أنها انتهاء للمهلة، لا استجابات `429`.
- **لا تخضع لحدود المعدل:** `GET /api/v1/health` و`/openapi/v1.json` و`/api/docs` وصفحات واجهة الويب. تُنفَّذ عمليات البحث وتحليل الأثر والتقارير في واجهة الويب ضمن اتصال المتصفح، ولها حد خاص بها: 4 عمليات متزامنة على الأكثر لكل مستخدم (`InteractiveConcurrency`)؛ وتُوضع العمليات الإضافية في قائمة انتظار، وعند تجاوز سعة القائمة تعرض الواجهة
  <span class="ci-msg">Too many operations are running for your account. Please wait and try again.</span>
- **التغييرات** على هذه الإعدادات تسري بعد إعادة التشغيل.
- تُحتسب الطلبات المرفوضة في تحليلات الطلبات (`rateLimited`)، انظر [تحليلات API](../user-guide/api-analytics.mdx).

:::tip[طلبات كثيرة من برنامج نصي واحد]

خصّص مفتاح API لكل برنامج نصي أو مهمة CI: يحصل كل منها على حصة مستقلة، وتُظهر التحليلات أيّها استخدم المفتاح. اقرأ `Retry-After` وانتظر المدة المحددة فيه؛ ولا تُعِد المحاولة فورًا. عندما تحتاج مهمة واحدة فعلًا إلى حصة أكبر، ارفع `ApiRequestsPerMinute`؛ ويتبعه `ApiBurst` ما لم تضبطه بنفسك.

:::

مثال على الإعدادات (متغيرات البيئة لمضيف الويب):

```bash
ContextIndex__RateLimiting__ApiRequestsPerMinute=600
ContextIndex__RateLimiting__ApiBurst=300      # optional: by default the bucket holds 600, a whole minute
ContextIndex__RateLimiting__ApiQueueLimit=50
```

جميع مفاتيح الإعدادات: [مرجع الإعدادات](../administration/configuration-reference.mdx).

## أحجام الصفحات {#page-sizes}

تؤدي القيم الأقل من الحد الأدنى إلى استجابة `400`؛ وتُخفَّض القيم الأعلى من الحد الأقصى إلى الحد الأقصى دون خطأ.

| نقطة النهاية | المعلمات | افتراضي | الحد الأقصى |
|---|---|---|---|
| `GET /api/v1/search` | `page` (بدءًا من 1)، `pageSize` | 10 لكل صفحة (إعداد النظام `SearchDefaultPageSize`) | 50 (إعداد النظام `SearchMaxPageSize`) |
| `GET /api/v1/entities` | `page`، `pageSize` | 25 | 100 |
| `GET /api/v1/documents/{id}`، `GET /api/v1/projects/{projectId}/document` | `startLine`، `endLine`، `maxLines` | 400 سطر | 2,000 سطر |
| `GET /api/v1/projects/{projectId}/documents` | `offset`، `limit` | 100 | 500 |
| `GET /api/v1/projects/{projectId}/hierarchy` | `maxDepth`، `maxNodes` | 6 مستويات، 500 قسم | – |
| `GET /api/v1/entities/details` | `limit` (العلاقات لكل اتجاه) | 50 | – |
| `GET /api/v1/graph/trace`، `/graph/impact`، `/graph/mermaid` | `depth`، `maxNodes` | 3 مستويات (`GraphDefaultDepth`)، 100 عقدة (`GraphDefaultNodeLimit`) | 8 مستويات (`GraphMaxDepth`)، 1,000 عقدة (`GraphMaxNodeLimit`) |
| `GET /api/v1/graph/explorer/…` | `maxNodes`، `maxEdges`، `depth`، `expand` | 1–2 مستوى؛ أربع حواف لكل عقدة | حدود الرسم البياني في إعدادات النظام؛ 40 قيمة على الأكثر لـ `expand` |
| `GET /api/v1/indexing/status` | – | أحدث 20 تشغيلًا | – |
| `GET /api/v1/manage/runs` | `limit` | 50 | – |
| `GET /api/v1/manage/runs/diagnostics` | `offset`، `limit` | 100 | – |
| `GET /api/v1/monitoring/indexing/runs` | `offset`، `limit` | 50 | – |
| `GET /api/v1/monitoring/indexing/runs/{runId}/log` | `offset`، `limit` | 200 | – |
| `GET /api/v1/monitoring/notifications` | `limit` | 100 | – |
| `GET /api/v1/admin/audit` | `limit` | 200 | 2,000 |
| `GET /api/v1/admin/notifications/deliveries` | `limit`، `before` | 100 | – |
| `GET /api/v1/admin/storage/jobs` | `limit` | 50 | – |
| `GET /api/v1/admin/monitoring/resources/live` | `seconds` | 300 | 900 |
| `GET /api/v1/reports/statistics` والتقارير | `days` | 30 | 3,660 |

يمكنك تغيير إعدادات النظام ضمن [الإعدادات](../administration/settings.mdx). وتُدرَج أيضًا معلمات كل نقطة نهاية، مع قيمها الافتراضية وحدودها، في `/api/docs`.

## حدود حجم الطلبات {#request-size-limits}

| العنصر | الحد |
|---|---|
| معلمات الاستعلام المتكررة (`project`، `kind`، `relationKind`، …) | 50 قيمة لكل معلمة |
| نص البحث `q` | 1,000 حرف |
| متون JSON لطلبات إدارة المكوّنات الإضافية | 16,384 بايت (16 KB) |
| ملفات ترخيص المكوّنات الإضافية | 64 KB |
| حزم المكوّنات الإضافية (`.cipkg`) | `ContextIndex:Plugins:MaxPackageSizeMegabytes`، افتراضيًا 64 MB (1–512) |
| ملاحظات ذاكرة المحادثة | 20,000 حرف |
| جسم أي طلب آخر | الحد الافتراضي لخادم الويب (30,000,000 بايت، نحو 28.6 MB) |

تتلقى الطلبات الأكبر استجابة `413`، انظر [الأخطاء](./errors.md#too-large).

## العمليات طويلة المدة ومهل الانتظار {#long-running-operations}

لا تحدد API مهلة خاصة بها للطلبات. ولا تُبقي العمليات التي تستغرق وقتًا طويلًا الطلب مفتوحًا: بل تبدأ مهمة في الخلفية وتُرجع `202 Accepted` مع المهمة، ثم تستعلم أنت عن حالتها دوريًا.

| العملية | البدء | المتابعة |
|---|---|---|
| تشغيل الفهرسة | `POST /api/v1/manage/projects/{id}/index` | `GET /api/v1/indexing/status?projectId=…`، `GET /api/v1/manage/runs` |
| نقل مشروع إلى قاعدة بيانات أخرى | `POST /api/v1/manage/projects/{projectId}/storage/change` | `GET /api/v1/admin/storage/jobs/{id}` (ترويسة `Location`) |
| تنزيل نموذج التضمين | `POST /api/v1/admin/models/{id}/download` | `GET /api/v1/admin/models` |
| تنزيل نموذج المحادثة | `POST /api/v1/admin/chat/downloads` | `GET /api/v1/admin/chat/downloads` |
| تنزيل التحديث | `POST /api/v1/admin/updates/download` | `GET /api/v1/admin/updates/download` |

تُبث إجابة المحادثة عبر الطلب المفتوح (`text/event-stream`)؛ ويؤدي إغلاق الاتصال إلى إيقاف التوليد وحفظ الإجابة الجزئية بحالة متوقفة. تخضع استعلامات الرسم البياني لحدود العقد والحواف والعمق أعلاه، ولا تخضع لحد زمني؛ وتُبيّن النتيجة التي بلغت أحد الحدود ذلك في معلومات اكتمالها (`truncated`، `depthLimitReached`).

## صفحات ذات صلة {#related-pages}

- [واجهة HTTP API](./index.md)، [المصادقة](./authentication.md)، [الأخطاء](./errors.md).
- [مرجع الإعدادات](../administration/configuration-reference.mdx) و[الإعدادات](../administration/settings.mdx).
- [تحليلات API](../user-guide/api-analytics.mdx): الطلبات والإخفاقات والاستدعاءات التي خضعت لحدود المعدل.

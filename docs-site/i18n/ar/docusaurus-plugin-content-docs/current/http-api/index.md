---
title: واجهة HTTP API
description: واجهة HTTP API ذات الإصدارات ضمن /api/v1، ومرجعها التفاعلي على /api/docs، ومستند OpenAPI، ومجموعات نقاط النهاية، والاصطلاحات والأمثلة الشائعة.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

يوفّر ContextIndex واجهة HTTP API بتنسيق JSON ضمن **`/api/v1`**. تستخدم واجهة الويب والبرامج النصية ومهام CI والأدوات الأخرى واجهة API نفسها: البحث والمستندات والرسم البياني للمعرفة وتحليل الأثر ومعلومات المشاريع وحالة الفهرسة لكل من يملك صلاحية القراءة؛ وإدارة المشاريع والمحادثة والمراقبة والإشعارات والإدارة للمستخدمين الذين سجّلوا الدخول.

يشرح هذا القسم كيفية استخدام API. يتوفّر المرجع الخاص بكل نقطة نهاية ومعلمة واستجابة في مكانين: [مرجع API](./http-api/reference) في هذا الموقع، المُنشأ من مستند OpenAPI لهذا الإصدار، والمرجع التفاعلي في `/api/docs` على **النسخة التي تشغّلها**، المُنشأ من الكود البرمجي للإصدار ذاته.

| الصفحة | المحتوى |
|---|---|
| هذه الصفحة | موقع المرجع، ومجموعات نقاط النهاية، والاصطلاحات، والأمثلة |
| [المصادقة](./authentication.md) | جلسة المتصفح، ومفاتيح API، ورموز وصول OAuth، وترويسة CSRF، والدور المطلوب لكل نقطة نهاية |
| [الأخطاء](./errors.md) | تنسيق تفاصيل المشكلة، وكل مشكلة وحالة ورمز، مع السبب والحل |
| [الإصدارات والحدود](./versioning.md) | سياسة الإصدارات، وحدود معدل الطلبات، وأحجام الصفحات، وحدود حجم الطلبات |
| [مرجع API](./http-api/reference) | كل نقطة نهاية مع متطلبات الوصول إليها، ومعلماتها، ومتون الطلبات والاستجابات، ورموز الحالة، ومثال `curl` |

## المرجع التفاعلي: /api/docs {#the-interactive-reference-apidocs}

افتح **`http(s)://<your host>/api/docs`** في المتصفح، مثل `http://127.0.0.1:5184/api/docs` في تثبيت محلي. في واجهة الويب، يفتح عنصر التنقل الجانبي <span class="ci-ui" data-key="NavApiDocs">توثيق API</span> والزر الذي يحمل الاسم نفسه في صفحة <span class="ci-ui" data-key="NavDevelopers">المطورون</span> المرجع في علامة تبويب جديدة.

| الخاصية | السلوك |
|---|---|
| من يمكنه فتحه | جلسات المتصفح التي سجّلت الدخول فقط. يتلقى الطلب الذي يستخدم مفتاح API أو رمز OAuth الحالة `403`. |
| ما يعرضه | كل عملية ضمن `/api/v1`، مجمّعة حسب الوسم، مع الأوصاف والقيم الافتراضية والقيم المسموح بها والحدود واستجابات المشكلات وأمثلة واقعية مسمّاة للمعلمات ومتون JSON (يملأ محدّد الأمثلة الطلب). |
| تجربة الطلبات | تُرسَل الطلبات من الصفحة نفسها. ما دمت مسجّل الدخول، يُرفق المتصفح ملف تعريف ارتباط الجلسة تلقائيًا: لا يتطلب مخطط *Cookie* إدخال أي شيء. لتجربة طلب باستخدام مفتاح API، اختر **Bearer** في لوحة المصادقة (وهو محدّد مسبقًا) والصق `cix_…`؛ وإذا تركت حقل Bearer فارغًا، فسيستخدم الطلب جلسة المتصفح. لا يُخزَّن أي شيء تدخله في المتصفح. |
| العمليات التي تغيّر الحالة | تعرض الترويسة المطلوبة `X-Requested-With: ContextIndex`، مملوءة مسبقًا (راجع [ترويسة CSRF](./authentication.md#the-csrf-header)). |
| العمل دون اتصال | لا تحمّل الصفحة أي شيء من خارج خادمك: لا بيانات قياس عن بُعد، ولا وكيل ذكاء اصطناعي، ولا تكامل MCP، ولا خطوط ويب. |

### لغة المرجع {#language-of-the-reference}

يتّبع المرجع **لغة واجهة المستخدم** التي اخترتها في ContextIndex (يخزّنها محدّد اللغة في ملف تعريف ارتباط الثقافة):

- تظهر واجهة المرجع نفسها (الأزرار واللوحات) بتلك اللغة، ومن اليمين إلى اليسار للعربية؛
- تُترجَم أوصاف API (المقدمة وأسماء المجموعات والملخصات وأوصاف المعلمات والمخططات وعناوين الأمثلة):
  تحمّل الصفحة المستند من `/openapi/v1.json?lang=<code>` (`de`، `fr`، `es`، `it`، `pt`، `tr`، `el`، `ar`).

لا تُترجَم أبدًا الأجزاء التي تستخدمها البرمجيات: المسارات ومعرّفات العمليات وأسماء الوسوم وأسماء المخططات وقيم التعدادات وأسماء المعلمات وأمثلة JSON متطابقة في كل اللغات. من دون `lang` (أو مع `lang=en` أو رمز غير معروف)، يكون المستند بالإنجليزية، ولذلك تحصل مولّدات الكود البرمجي دائمًا على الملف نفسه.

:::note[رسائل الخطأ بالإنجليزية]

تكون الرسائل في استجابات أخطاء API وMCP بالإنجليزية في كل اللغات؛ ولا تعتمد على `Accept-Language`. تعرض واجهة الويب رسائل الخدمة نفسها مترجمة.

:::

## مستند OpenAPI {#the-openapi-document}

| | |
|---|---|
| URL | `/openapi/v1.json` (مع `?lang=<code>` اختياريًا للحصول على أوصاف مترجمة) |
| التنسيق | OpenAPI **3.1** |
| الوصول | أي مستدعٍ اجتاز المصادقة: جلسة متصفح أو مفتاح API أو رمز وصول OAuth. تتلقى الطلبات المجهولة الحالة `401`. |
| النطاق | واجهة HTTP API ضمن `/api/v1` فقط. لا يشمل نقاط نهاية نماذج المتصفح ضمن `/account` و`/culture`، ولا نقطة نهاية MCP على `/mcp`، ولا نقاط نهاية OAuth ضمن `/connect`. |

في صفحة <span class="ci-ui" data-key="NavDevelopers">المطورون</span>، يفتح الزر <span class="ci-ui">OpenAPI (JSON)</span> المستند في المتصفح. نزّله لاستخدامه مع مولّد عميل:

```bash
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" -o contextindex-openapi.json http://127.0.0.1:5184/openapi/v1.json
```

يعرّف المستند ثلاثة مخططات أمان، وتعرض كل عملية المخططات التي تقبلها:

| المخطط | النوع | تقبله |
|---|---|---|
| `ApiKey` | الترويسة `X-Api-Key` | نقاط نهاية المعرفة ومستكشف الرسم البياني؛ ونقاط نهاية إدارة المشاريع والإدارة بمفتاح يملك النطاق `write` أو `admin` |
| `Bearer` | `Authorization: Bearer cix_…` (تستخدم رموز وصول OAuth الترويسة نفسها) | نقاط نهاية المعرفة ومستكشف الرسم البياني؛ ونقاط نهاية إدارة المشاريع والإدارة بمفتاح يملك النطاق `write` أو `admin` |
| `Cookie` | ملف تعريف ارتباط جلسة المتصفح `ContextIndex.Auth` | كل نقطة نهاية محمية؛ وهو المخطط الوحيد لنقاط النهاية التي تتطلب جلسة تفاعلية |

لا تتطلب `GET /api/v1/health` أي مخطط أمان. تحدّد كل عملية أيضًا من يمكنه استدعاؤها وحدّ معدل طلباتها في الامتدادين `x-contextindex-access` و`x-contextindex-rate-limit` (راجع [الوصول في مستند OpenAPI](./http-api/reference#openapi-extensions)).

## مجموعات نقاط النهاية {#endpoint-groups}

المجموعات هي وسوم المرجع. تعني «قراءة» أي مستدعٍ اجتاز المصادقة ويملك صلاحية قراءة المشروع (جلسة متصفح أو مفتاح API أو رمز OAuth)؛ وتعني «جلسة» جلسة متصفح سجّلت الدخول أو مفتاح API بالنطاق `write`. للتفاصيل حسب الدور: [المصادقة](./authentication.md#who-may-call-what).

| المجموعة (الوسم) | المسارات | الوصول | الغرض |
|---|---|---|---|
| [النظام](./http-api/reference/system) | `GET /api/v1/health` | مجهول | فحص استمرار التشغيل: `{"status": "ok", "product": "ContextIndex", "version": "…"}` |
| [المعرفة](./http-api/reference/knowledge) | `/api/v1/search`, `/documents/{id}`, `/projects`, `/projects/{projectId}`, `/projects/{projectId}/document`, `/projects/{projectId}/documents`, `/projects/{projectId}/hierarchy`, `/entities`, `/entities/details`, `/tables/{name}`, `/graph/trace`, `/graph/impact`, `/graph/mermaid`, `/indexing/status` | قراءة | البحث وقراءة المستندات والعثور على الكيانات وتفاصيل الجداول وتتبّع التبعيات وتحليل الأثر ومخططات Mermaid وإحصاءات المشاريع وحالة الفهرسة |
| [مستكشف الرسم البياني](./http-api/reference/graph-explorer) | `/api/v1/graph/explorer/files`, `/architecture`, `/knowledge`, `/cross-project`, `/{view}/mermaid` | قراءة | الرسوم البيانية محدودة النطاق في [مستكشف الرسم البياني](../user-guide/graph-explorer.mdx) |
| [إدارة المشاريع](./http-api/reference/project-management) | `/api/v1/manage/projects…` | جلسة | إنشاء المشاريع وتغييرها وحذفها، وإدراج تشغيلات الفهرسة في قائمة الانتظار، وحالة Git للمجلدات |
| [الفهرسة](./http-api/reference/indexing) | `/api/v1/manage/runs…` | جلسة | التشغيلات الأخيرة، وإلغاء تشغيل، وتشخيصات الفهرسة |
| [قواعد بيانات المشاريع](./http-api/reference/project-databases) | `/api/v1/manage/projects/{projectId}/storage…`, `/api/v1/admin/storage…` | جلسة | قاعدة بيانات المشروع: الحالة، وفحص الاتصال، ونقلها إلى قاعدة بيانات أخرى |
| [مفاتيح API](./http-api/reference/api-keys) | `/api/v1/account/api-keys` | جلسة | إنشاء مفاتيح API الشخصية وعرضها وإبطالها |
| [التقارير](./http-api/reference/reports) | `/api/v1/reports/statistics`, `/summary.html`, `/summary.pdf` | جلسة | الإحصاءات والتقرير الموجز |
| [المحادثة](./http-api/reference/chat) | `/api/v1/chat…` | جلسة | محادثات الذكاء الاصطناعي (تُبث الإجابات بتنسيق `text/event-stream`)، والذاكرة، واستخدامك للمحادثة |
| [المراقبة](./http-api/reference/monitoring) | `/api/v1/monitoring…` | جلسة | التنبيهات وتحليلات الفهرسة وجودة المعرفة وسجلات التشغيل |
| [إشعاراتي](./http-api/reference/my-notifications) | `/api/v1/account/notifications…` | جلسة | تفضيلات الإشعارات الشخصية، وTelegram، وWebhook الشخصي |
| [الإدارة](./http-api/reference/administration) | `/api/v1/admin/settings`, `/users`, `/permissions`, `/audit`, `/source-policy`, `/models`, `/embedding-profiles`, `/project-embeddings`, `/plugins`, `/updates`, `/usage-statistics`, `/oauth-clients` | جلسة مسؤول | إعدادات النظام، والمستخدمون والأذونات، وسجل التدقيق، ونماذج التضمين، والمكوّنات الإضافية، والتحديثات، وإحصاءات الاستخدام، وعملاء OAuth |
| [إدارة المحادثة](./http-api/reference/chat-administration) | `/api/v1/admin/chat…` | جلسة مسؤول | نماذج المحادثة والتنزيلات وبيئة التشغيل والإعدادات والتحليلات |
| [إدارة المراقبة](./http-api/reference/monitoring-administration) | `/api/v1/admin/monitoring…` | جلسة مسؤول | لوحة المعلومات والموارد وتحليلات الطلبات وMCP وجودة البحث وحزمة التشخيصات والاحتفاظ |
| [إدارة الإشعارات](./http-api/reference/notification-administration) | `/api/v1/admin/notifications…` | جلسة مسؤول | القنوات وWebhooks وعمليات التسليم |
| [موصلات قواعد البيانات](./http-api/reference/database-connectors) | `/api/v1/admin/database-connectors…` | جلسة مسؤول | اتصال PostgreSQL لقواعد بيانات المشاريع |
| [قاعدة بيانات الإدارة](./http-api/reference/management-database) | `/api/v1/admin/database…` | جلسة مسؤول | قاعدة بيانات المستخدمين والإعدادات والمشاريع |
| [المكوّنات الإضافية](./http-api/reference/plugins) | `/api/v1/ui-contributions…` | قراءة، جلسة | صفحات المكوّنات الإضافية وأقسامها وبطاقاتها وعناصرها في الشريط العلوي وإعداداتها وسماتها: المحتوى والأزرار والإعدادات |

تخدم نقاط نهاية OAuth 2.1 (`/.well-known/…`، `/connect/authorize`، `/connect/token`، `/connect/revoke`، `/connect/register`) عملاء MCP؛ وترد أوصافها في [MCP عن بُعد عبر HTTP](../mcp/remote-mcp.md).

## الاصطلاحات {#conventions}

- **JSON.** تستخدم الطلبات والاستجابات JSON بأسماء بصيغة `camelCase`؛ وتكون قيم التعدادات سلاسل نصية (`"Queued"`، `"keyword"`)؛ وتُحذَف الخصائص التي تكون قيمتها `null` من الاستجابات. أرسل الأجسام مع `Content-Type: application/json` (وإلا فستتلقى `415`).
- **تنسيقات أخرى:** تُرجع `/api/v1/graph/mermaid` و`/graph/explorer/{view}/mermaid` التنسيق `text/plain`، وتُرجع `/reports/summary.html` التنسيق HTML، وتُرجع `/reports/summary.pdf` ملف PDF، وتُرجع نقاط نهاية `*.csv` التنسيق CSV، وتُرجع إجابة المحادثة التنسيق `text/event-stream`.
- **الأخطاء** هي تفاصيل مشكلات وفق RFC 9457 (`application/problem+json`) في كل البيئات: راجع [الأخطاء](./errors.md).
- **بلا تخزين مؤقت.** تحمل استجابات `/api` و`/mcp` و`/connect` الترويسة `Cache-Control: no-store`.
- **التفويض لكل مشروع.** يُتحقَّق من صلاحية الوصول إلى كل مشروع على حدة، وتُقرأ بياناته من قاعدة بياناته الخاصة. يتصرف المشروع الذي لا يمكنك قراءته كما لو أنه غير موجود (`404`)، ولا يعيد البحث عبر عدة مشاريع إلا نتائج المشاريع التي يمكنك قراءتها.
- **العمليات الطويلة** (الفهرسة ونقل قواعد البيانات وتنزيل النماذج) تبدأ مهمة في الخلفية وتُرجع `202 Accepted`؛ تابع المهمة عبر نقطة نهاية حالتها.
- **المعلمات المتكررة.** يمكن تكرار معلمات مثل `project` و`kind` (`project=shop&project=erp`)، بحد أقصى 50 قيمة لكل منها.

### ترقيم الصفحات {#pagination}

تُستخدم ثلاثة أساليب لتقسيم النتائج، ويُتحقَّق من القيم في جميعها: القيم الأقل من الحد الأدنى تُرجع `400`، والقيم الأعلى من الحد الأقصى الموثَّق **تُخفَّض** إلى ذلك الحد (دون خطأ).

| الأسلوب | المعلمات | يستخدمه | الاستجابة |
|---|---|---|---|
| الصفحات | `page` (بدءًا من 1) و`pageSize` | `/search` (10 لكل صفحة، بحد أقصى يحدّده إعداد النظام `SearchMaxPageSize`، وقيمته الافتراضية 50)، و`/entities` (25، بحد أقصى 100) | `page`، `pageSize`، `totalResults`، `hasMore` (البحث)؛ `items`، `hasMore` (الكيانات) |
| الإزاحة | `offset` (بدءًا من 0) و`limit` | `/projects/{projectId}/documents` (100، بحد أقصى 500)، و`/manage/runs/diagnostics` (100)، وقوائم التشغيلات وسجلاتها في المراقبة | العناصر، مع `total` حين توفّره نقطة النهاية |
| الأسطر | `startLine`، `endLine`، `maxLines` | `/documents/{id}` و`/projects/{projectId}/document` (400 سطر، بحد أقصى 2,000) | `startLine`، `endLine`، `totalLines`، `truncated`، `nextStartLine` |

كل القيم الافتراضية والحدود القصوى: [الإصدارات والحدود](./versioning.md#page-sizes).

## أمثلة {#examples}

تستخدم الأمثلة مفتاح API في متغير البيئة `CONTEXTINDEX_KEY` ونسخة محلية على `http://127.0.0.1:5184`. أنشئ المفتاح ضمن <span class="ci-ui" data-key="NavApiAccess">الوصول عبر API</span> في واجهة الويب (راجع [الوصول عبر API](../user-guide/api-access.mdx))؛ تُعرَض القيمة السرية مرة واحدة.

### البحث {#example-search}

```bash
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" \
  "http://127.0.0.1:5184/api/v1/search?q=orders%20cancelled&project=shop-docs&pageSize=5"
```

```powershell
$headers = @{ "X-Api-Key" = $env:CONTEXTINDEX_KEY }
$r = Invoke-RestMethod -Headers $headers "http://127.0.0.1:5184/api/v1/search?q=orders%20cancelled&project=shop-docs&pageSize=5"
$r.results | Select-Object citation, excerpt
```

الاستجابة (مختصرة):

```json
{
  "query": "orders cancelled", "modeRequested": "hybrid", "modeUsed": "keyword", "page": 1, "pageSize": 5,
  "totalResults": 2, "hasMore": false, "projectsSearched": ["shop-docs"],
  "results": [
    { "documentId": 1099511627777, "projectId": "shop-docs", "projectName": "Shop documentation", "storage": "sqlite",
      "source": "docs", "path": "orders.md", "title": "Orders", "kind": "markdown", "headingPath": "Orders > Cancellation",
      "startLine": 5, "endLine": 7, "excerpt": "An order can be cancelled until it is shipped.", "score": 0.6811,
      "matchedBy": "keyword", "citation": "shop-docs/docs/orders.md:5-7", "alsoFoundIn": [] }
  ],
  "relatedEntities": [ { "key": "table:sales.orders", "kind": "table", "name": "orders", "projectId": "shop-docs" } ],
  "warnings": [], "projects": [ { "id": "shop-docs", "name": "Shop documentation", "storage": "sqlite", "status": "searched" } ],
  "failedProjects": [], "partial": false
}
```

- تكون قيمة `mode` هي `hybrid` (الافتراضية) أو `keyword` أو `semantic`. يوضّح `modeUsed` ما استُخدم فعليًا: من دون نموذج تضمين، يستخدم البحث الهجين البحث بالكلمات المفتاحية.
- من دون `project`، يجري البحث في كل المشاريع التي يمكنك قراءتها، كلٌّ في قاعدة بياناته الخاصة. عندما تتعذّر قراءة قاعدة بيانات مشروع، يظل البحث يعيد استجابة: يُدرَج ذلك المشروع في `failedProjects`، ويحمل إدخاله في `projects` القيمة `"status": "failed"`، وتكون قيمة `partial` هي `true`.
- عوامل تصفية إضافية: `kind` (أنواع المستندات، ويمكن تكرارها)، و`branch`، و`pathPrefix`، و`approvedOnly`، و`committedOnly`، و`includeLinked`، و`collapseDuplicates`.
- ما دام مُعيد ترتيب للبحث مختارًا للمشاريع، يوضّح `reranking` ما إذا كان قد أعاد ترتيب أوائل النتائج (`status` إما
  `applied` أو `fallback` أو `skipped`، مع `reranker`، و`name`، و`candidates`، و`durationMs`، و`reason`)؛ وتحمل النتائج المعاد ترتيبها
  `reranked` و`rerankScore`. راجع [إعادة الترتيب](./user-guide/search#reranking).

### قراءة مستند {#example-document}

بالمعرّف (من نتيجة بحث) أو بالمشروع والمسار:

```bash
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" "http://127.0.0.1:5184/api/v1/documents/1099511627777?startLine=1&maxLines=200"
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" "http://127.0.0.1:5184/api/v1/projects/shop-docs/document?path=docs/orders.md"
```

تكون قيمة `path` هي `<source folder name>/<relative path>` أو المسار النسبي وحده. تتضمن الاستجابة `document` (البيانات الوصفية) و`content` وحقول تقسيم النتائج؛ وعندما تكون قيمة `truncated` هي `true`، اطلب الجزء التالي باستخدام `startLine=<nextStartLine>`. يعيد `outline=true` مخطط المستند.

### تحليل الأثر {#example-impact}

```bash
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" "http://127.0.0.1:5184/api/v1/graph/impact?key=table:sales.orders&diagram=true"
```

```powershell
Invoke-RestMethod -Headers $headers "http://127.0.0.1:5184/api/v1/graph/impact?key=table:sales.orders&depth=3"
```

تكون قيمة `key` مفتاح كيان (`table:sales.orders`) أو اسمًا؛ اعثر على المفاتيح باستخدام `GET /api/v1/entities?name=orders`. الاسم الذي يطابق عدة كيانات يُرجع `409` مع `candidates` للاختيار منها (راجع [الأخطاء](./errors.md#ambiguous-entity)). تُستخدم افتراضيًا العلاقات المتحقَّق منها والموثَّقة؛ ويضيف `minimumCertainty=inferred` (أو `includeInferred=true`) العلاقات المستنتَجة. يضيف `diagram=true` مخطط Mermaid.

### تشغيل الفهرسة {#example-indexing}

إدراج تشغيل فهرسة في قائمة الانتظار عملية **إدارة**: تتطلب إذن إدارة المشروع، إما بجلسة متصفح سجّلت الدخول مع ترويسة CSRF أو بمفتاح API بالنطاق `write` (يتلقى المفتاح المخصص للقراءة فقط الحالة `403`). للفهرسة دون تدخل، استخدم مفتاحًا كهذا أو جدول الفهرسة الخاص بالمشروع أو سطر الأوامر ([contextindex index](../cli/index-command.md)).

يمكن لبرنامج نصي تسجيل الدخول كما يفعل المتصفح (بحساب محلي؛ ولا يمكن ذلك باستخدام تسجيل الدخول الموحّد):

```powershell
$base = "http://127.0.0.1:5184"
$login = Invoke-WebRequest "$base/account/login" -SessionVariable session
$token = ($login.InputFields | Where-Object name -eq "__RequestVerificationToken").value
Invoke-WebRequest "$base/account/login" -WebSession $session -Method Post -Body @{
  "__RequestVerificationToken" = $token; userName = "admin"; password = $env:CONTEXTINDEX_PASSWORD } | Out-Null

$run = Invoke-RestMethod "$base/api/v1/manage/projects/shop-docs/index" -WebSession $session -Method Post `
  -Headers @{ "X-Requested-With" = "ContextIndex" } -ContentType "application/json" -Body '{"fullRebuild": false}'
$run.status   # Queued
```

تكون الاستجابة `202 Accepted` مع التشغيل (`id`، و`status` بقيمة `Queued`، و`trigger` بقيمة `Api`). يعيد `{"fullRebuild": true}` بناء الفهرس بالكامل. تابع التشغيل باستخدام `GET /api/v1/indexing/status?projectId=shop-docs` (يمكن ذلك أيضًا بمفتاح API) أو `GET /api/v1/manage/runs?projectId=shop-docs`.

تشير ترويسة `Location` في الاستجابة إلى `GET /api/v1/monitoring/indexing/runs/{runId}`: حالة التشغيل وتوقيتاته وتقدّمه المباشر، باستخدام جلسة متصفح أو مفتاح بالنطاق `write` (كما في *إعادة محاولة الملفات الفاشلة*). عند إنشاء مشروع (`POST /api/v1/manage/projects`)، تتضمن الاستجابة `Location` بقيمة `GET /api/v1/manage/projects/{id}`، وعند إنشاء استعلام مرجعي تكون قيمته `GET /api/v1/admin/monitoring/reference-queries/{id}`، وعند إنشاء Webhook للنظام تكون قيمته `GET /api/v1/admin/notifications/webhooks/{id}`؛ وجميع هذه العناوين تستجيب فعلًا.

### C# {#example-csharp}

```csharp
using var http = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:5184") };
http.DefaultRequestHeaders.Add("X-Api-Key", Environment.GetEnvironmentVariable("CONTEXTINDEX_KEY"));
var search = await http.GetFromJsonAsync<JsonElement>("/api/v1/search?q=Orders&mode=hybrid&pageSize=5");
foreach (var hit in search.GetProperty("results").EnumerateArray())
    Console.WriteLine($"{hit.GetProperty("citation")}  {hit.GetProperty("excerpt")}");
```

## صفحات ذات صلة {#related-pages}

- [المصادقة](./authentication.md)، و[الأخطاء](./errors.md)، و[الإصدارات والحدود](./versioning.md).
- [الوصول عبر API](../user-guide/api-access.mdx): إنشاء مفاتيح API في واجهة الويب.
- [MCP](../mcp/index.md): المعرفة نفسها لوكلاء البرمجة عبر Model Context Protocol.
- [مرجع CLI](../cli/index.md): الفهرسة والبحث من سطر الأوامر.

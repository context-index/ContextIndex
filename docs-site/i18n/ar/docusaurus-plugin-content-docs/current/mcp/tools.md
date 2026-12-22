---
title: مرجع الأدوات
description: جميع أدوات MCP في ContextIndex مع وسيطاتها (النوع، والقيمة الافتراضية، والحدود)، وحقول نتائجها ورسائل أخطائها، بالإضافة إلى مفاتيح الكيانات ودرجة اليقين وعوامل تصفية الأدلة المشتركة بين أدوات الرسم البياني.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

يسجّل ContextIndex **الأدوات المدمجة** المسرودة أدناه، وكلها للقراءة فقط. وهي الأدوات نفسها على خادم stdio المحلي وعلى نقطة النهاية
عن بُعد `/mcp`، وتسردها صفحة [عمليات التكامل وMCP](./connect-a-client.md#the-integrations-mcp-page) ضمن
<span class="ci-ui" data-key="McpTools">أدوات MCP</span>. ولا تُسرد أدوات المكوّنات الإضافية إلى جانبها إلا ما دام مسؤول قد فعّل
موفّرًا مرخَّصًا؛ راجع [أدوات المكوّنات الإضافية](#plugin-tools).
تصف هذه الصفحة كل وسيط وكل حقل في النتائج كما ينفّذها الخادم. أوصاف الأدوات الواردة بين علامتَي اقتباس هي الأوصاف
التي يتلقاها الوكلاء في `tools/list`.

عندما يحدّد المحلّل مشروعًا مرتبطًا، يعرض `get_entity_relationships` الحقل `otherProjectId` في العلاقة المحلولة، وتعرض حواف الرسم البياني الحقل `targetProjectId`. تحدّد هذه الحقول المشروع عندما يتكرر المفتاح نفسه في عدة مشاريع. يعرض مستكشف الرسم البياني و`get_cross_project_map` الهدف المحلول عند توفّر إذن القراءة في المشروعين.

## لمحة سريعة {#at-a-glance}

| الأداة | ما تُرجعه | سؤال نموذجي |
|---|---|---|
| [`search_documentation`](#search_documentation) | أقسام من توثيق ContextIndex نفسه، مع روابط إلى الصفحات | «كيف أضيف مشروعًا في لوحة التحكم؟» |
| [`search_knowledge`](#search_knowledge) | مقاطع نصية من التوثيق والكود، مع استشهادات | «أين تُغيَّر حالة الطلب؟» |
| [`get_document`](#get_document) | نص مستند واحد، حسب نطاقات الأسطر | «اعرض الأسطر 40–80 من schema.sql.» |
| [`get_json_value`](#get_json_value) | قيمة واحدة من مستند JSON عبر JSON Pointer، دون قراءة الملف | «ما نتيجة الحالة 12 في evidence.json؟» |
| [`get_document_hierarchy`](#get_document_hierarchy) | شجرة التوثيق المرقّمة (1، 1.1، 1.1.2 …) | «ماذا يتضمن الفصل 1.2؟» |
| [`get_table_details`](#get_table_details) | الأعمدة والمفاتيح والفهارس والمشغّلات ومواضع استخدام جدول أو عرض | «ما بنية جدول Orders وما الذي يكتب فيه؟» |
| [`find_entities`](#find_entities) | الكيانات بالاسم: الجداول، والأصناف، والدوال، ونقاط النهاية، والميزات … | «هل يوجد صنف باسم PaymentService؟» |
| [`get_entity_relationships`](#get_entity_relationships) | تعريفات كيان واحد وعلاقاته المباشرة | «ما الذي يستدعيه OrderService، وما الذي يستدعي OrderService؟» |
| [`trace_dependencies`](#trace_dependencies) | رسم بياني للتبعيات عبر مستويات متعددة | «على ماذا تعتمد عملية إتمام الشراء، حتى عمق ثلاثة مستويات؟» |
| [`analyze_impact`](#analyze_impact) | ما قد يتأثر بتغيير، مجمّعًا حسب النوع | «ما الذي يتعطّل إذا غيّرت جدول Orders؟» |
| [`get_impact_diagram`](#get_impact_diagram) | مخطط انسيابي للعلاقات بصيغة Mermaid | «ارسم ما يستخدم Orders.» |
| [`get_project_structure`](#get_project_structure) | المشاريع الفرعية، والحلول، والتبعيات، ونقاط الدخول، والاختبارات، وشجرة المجلدات | «ما المشاريع الموجودة في الحل؟» |
| [`get_project_information`](#get_project_information) | المشاريع، ومجلدات المصادر، وحالة Git، والروابط، والإحصاءات | «ما المشاريع المفهرسة؟» |
| [`get_indexing_status`](#get_indexing_status) | هل الفهرس محدَّث، والتشغيل الجاري موزّعًا على المراحل والعمّال مع الوقت المتبقي المقدَّر، والتشغيلات المتوقفة مؤقتًا والأخيرة، وحالة فهرس المتجهات، والمشكلات | «هل الفهرس محدَّث؟» |
| [`get_architecture_map`](#get_architecture_map) | الوحدات والخدمات ووحدات التحكم والوصول إلى البيانات والتواصل بينها | «اعرض بنية الواجهة الخلفية.» |
| [`get_file_dependencies`](#get_file_dependencies) | ما يعتمد عليه ملف واحد، وما يعتمد على هذا الملف | «ما الذي يستخدم Orders.cs؟» |
| [`get_cross_project_map`](#get_cross_project_map) | العلاقات بين المشاريع | «كيف يتصل تطبيق الأجهزة المحمولة بواجهة API؟» |
| [`get_token_usage_summary`](#get_token_usage_summary) | الوحدات النصية التي أعادها الفهرس والوحدات النصية التي كان العميل سيقرؤها من دونه، يوميًا وحسب القناة | «كم وحدة نصية وفّر الفهرس هذا الشهر؟» |
| [`get_build_state`](#get_build_state) | هل هذا المضيف بناء رسمي أم بناء تطويري أم بناء معدّل | «هل هذا بناء رسمي؟» |
| [`list_ui_contributions`](#list_ui_contributions) | الصفحات والأقسام والبطاقات والإعدادات التي تضيفها المكوّنات الإضافية إلى الواجهة | «ما الصفحات التي يضيفها المكوّن الإضافي insights؟» |
| [`list_plugin_data`](#list_plugin_data) | ما حفظته المكوّنات الإضافية في مخزن البيانات، لكل مكوّن إضافي أو إدخالًا بإدخال | «ما حجم البيانات التي حفظها كل مكوّن إضافي؟» |
| [`export_plugin_data`](#export_plugin_data) | الإدخالات المحفوظة لمكوّن إضافي مع قيمها | «صدّر ما حفظه المكوّن الإضافي للمراجعة في هذا المشروع.» |

## الموجّه والموارد {#prompt-and-resources}

إلى جانب الأدوات، يوفّر الخادم **موجّهًا** واحدًا و**موارد** للمقاطع التي يستشهد بها. وكلاهما مفعَّل دائمًا، على خادم stdio وعلى `/mcp`؛
ولا يوجد إعداد لهما. راجع [روابط المصادر في مساعدات البرمجة](./clickable-citations.md) لمعرفة كيف يعرضها
العملاء.

- **الموجّه `cite_sources`** («أجب بمصادر مرقّمة وقابلة للنقر.»، دون وسيطات). يسرده `prompts/list`، ويُعيد `prompts/get`
  رسالة واحدة تطلب من الوكيل الاستشهاد بمصادر مرقّمة وفق ترتيب الأدلة باستخدام روابط Markdown القابلة للنقر بصيغة `file:line` المرفقة،
  مع تفضيل الملف المحلي عند توفّره، ثم لوحة المعلومات المفهرسة. والجملة نفسها جزء من
  [تعليمات الخادم](./index.md#what-the-server-tells-the-agent).
- **قالب الموارد** `contextindex://project/{projectId}/file/{+path}` (الاسم `Indexed file`، والنوع `text/plain`)، ويسرده
  `resources/templates/list`. يقبل `resources/read` عنوان URI كهذا مع جزء اختياري للأسطر (`#L12` أو `#L12-L40`)، ويُعيد النص المفهرس
  لتلك الأسطر (نحو 4 ميغابايت على الأكثر؛ وإلا تظهر الرسالة <span class="ci-msg">This indexed passage is too large. Request a smaller line
  range.</span>). وتردّ المقاطع غير المعروفة أو غير القابلة للقراءة أو التي تغيّرت بخطأ البروتوكول <span class="ci-msg">Indexed file not found.</span>
  وتسري أذونات المشاريع الخاصة بالمستدعي كما في الأدوات. ولا توجد قائمة ثابتة بالموارد: تأتي عناوين URI من الاستشهادات.
- **الاستشهادات في نتائج الأدوات.** راجع [كيفية إرجاع النتائج](#result-format).

## كيفية إرجاع النتائج {#result-format}

- يُرجع كل استدعاء **كتلة محتوى نصي واحدة** تتضمن مستند JSON (بأسماء بصيغة camelCase وقيم تعداد بأحرف صغيرة). تُحذف الحقول التي تكون قيمتها
  `null`. وتُستثنى `get_impact_diagram` من ذلك: فنصها هو مصدر Mermaid نفسه.
- تضيف الأدوات التي تُرجع أدلة (`search_knowledge` و`get_document` و`get_json_value` و`get_document_hierarchy` و`get_table_details`
  و`find_entities` و`get_entity_relationships` و`trace_dependencies` و`analyze_impact` و`get_impact_diagram` و`get_project_structure`
  و`get_architecture_map` و`get_file_dependencies` و`get_cross_project_map`) مصفوفة `citations` مرقّمة إلى مستند JSON، وتُرجع المستند
  نفسه بوصفه `structuredContent` (وفي `get_impact_diagram`: `mermaid` مع `citations`). ويتضمن كل استشهاد `id` و`projectId` و`source`
  و`path` و`startLine` و`endLine` و`citation` و`resourceUri` للمقطع، وعند توفّرها `dashboardUrl` و`localUri` (نسخة محلية مطابقة من
  المستودع ضمن مجلدات مساحة العمل لدى العميل) و`freshness` و`excerpt` ورابط Markdown جاهزًا (`markdown`). وتلي أول 20 استشهادًا النصَّ
  أيضًا على هيئة كتل `resource_link`. وتتبع الروابط الظاهرة اختيار المستخدم في الملف الشخصي (الملف المحلي أو لوحة المعلومات أو كلاهما)؛
  راجع [روابط المصادر](./clickable-citations.md). أما الأدوات الأخرى فتُرجع نص JSON فقط. ولا يوجد `outputSchema`.
- يتضمن كل موقع المشروع ومجلد المصدر (`source`) والمسار النسبي إلى ذلك المجلد وأرقام الأسطر التي تبدأ من 1. وتتضمن نتائج البحث
  أيضًا `citation` جاهزًا للاستخدام (`project/source/path:start-end`).
- لا تتضمن النتائج إلا المشاريع التي يحق للمستدعي قراءتها (جميع المشاريع المفعَّلة في خادم stdio المحلي).

## مفاهيم مشتركة {#common-concepts}

### مفاتيح الكيانات وأسماؤها {#entity-keys}

تأخذ أدوات الرسم البياني وسيط `entity` (أو `table`): إما **مفتاحًا** كما تُرجعه الأدوات الأخرى، أو **اسمًا**.

| المُدخل | مثال | طريقة التحديد |
|---|---|---|
| المفتاح | `table:sales.orders`, `type:shop.backend.order`, `endpoint:get /api/orders/{id}`, `feature:order management`, `module:billing` | مطابقة تامة للمفتاح. تُوحَّد صيغة مفاتيح SQL (`table:dbo.Orders` ← `table:dbo.orders`). قد تحتوي المفاتيح على مسافات. |
| الاسم | `Orders`, `OrderService` | مطابقة للاسم دون تمييز حالة الأحرف. عند عدم العثور على تطابق، يُجرَّب الاسم بوصفه مفتاح جدول وعرض ونوع وميزة. |
| الاسم المؤهَّل | `dbo.Orders`, `sales.Orders` | تُجرى المطابقة باستخدام الجزء الأخير، ثم المقارنة مع نهاية الاسم المؤهَّل. |

لا تُحلّ المستندات والأقسام بالاسم. عندما يطابق اسمٌ عدة كيانات ولا يوجد بينها تعريف أقوى بوضوح، يفشل
الاستدعاء مع إرجاع المرشحين، مثلًا:
<span class="ci-msg">'Orders' matches 2 entities. Use one of the keys. Candidates: table:archive.orders (table, schema.sql:3), table:sales.orders (table, schema.sql:9)</span>
(بحد أقصى 25 مرشحًا). استدعِ الأداة مجددًا بأحد المفاتيح، أو قيّد `projectIds`. يجب أن يتراوح طول مفتاح الكيان أو اسمه بين 1 و512 حرفًا.

### درجة اليقين {#certainty}

| القيمة | المعنى |
|---|---|
| `verified` | أثبته محلّل أو مُصرِّف (قيد DDL، أو رمز Roslyn محلول، أو ملف بيان البناء) |
| `documented` | مذكور صراحةً في التوثيق (جداول منظَّمة، ومخططات، وبيانات وصفية في بداية المستند، وDDL موثَّق، وروابط) |
| `inferred` | مستنتَج استدلاليًا (مطابقة اسم، أو ذكر في النص، أو اصطلاح تسمية): علاقة محتملة فقط |
| `unknown` | الهدف أو طبيعة العلاقة غير محدَّدين: مراجع غير محلولة أو ملتبسة |

تستخدم أدوات الرسم البياني افتراضيًا الحقائق **المتحقَّق منها والموثَّقة**. وتضيف `includeInferred=true` الحقائق المستنتَجة؛
أما `minimumCertainty` (`verified` أو `documented` أو `inferred`) فتحدّد أدنى درجة يقين مقبولة صراحةً و**تتجاوز** `includeInferred`.
تُبقي `minimumCertainty=verified` الحقائق المثبتة من الكود أو DDL فقط؛ وتُحصى الحقائق المستبعَدة في ملاحظات الاكتمال. وتبيّن كل
نتيجة رسم بياني درجات اليقين التي استخدمتها في `includedCertainty` (مثل `verified,documented`).

تتضمن العلاقات أيضًا `resolution`: إما `exact`، أو `name` (محلولة بالاسم فقط)، أو `ambiguous`، أو `unresolved`، أو `external`، أو `pending`.

### عوامل تصفية الأدلة {#common-filters}

تقبل معظم الأدوات عوامل التصفية الثلاثة نفسها. وهي تنطبق على **المستندات التي تقدّم أدلة** على حقيقة ما: تُخزَّن الكيانات والعلاقات
مرة لكل مستند وُجدت فيه، وتُحتسب الحقيقة عندما يجتاز مستند واحد على الأقل من مستندات أدلتها التصفية. لذلك، فإن علاقة وُجدت في
ملف مودَع وفي نسخة غير مودَعة تجتاز `committedOnly` بفضل الملف المودَع، ولا تُرجَع إلا الأدلة من ذلك الملف.

| الوسيطة | النوع | القيمة الافتراضية | التأثير |
|---|---|---|---|
| `branch` | سلسلة نصية | – | الحقائق ذات الأدلة من مستندات فُهرست من فرع Git هذا فقط. |
| `approvedOnly` | قيمة منطقية | `false` | الحقائق ذات الأدلة من مجلدات المصادر المعتمدة (المركزية) فقط؛ تُستبعَد نسخ العمل المحلية. |
| `committedOnly` | قيمة منطقية | `false` | الحقائق ذات الأدلة من محتوى مودَع فقط؛ تُستبعَد التغييرات المحلية غير المودَعة. |

يتضمن كل موقع دليل (`evidence`، أو `location`، أو `primaryLocation`) الحقول `scope` (`local` أو `approved`)، و`branch`، و`commit`،
و`uncommitted`. تُوسَم النتائج التي تكون أدلتها **كلها** غير مودَعة بـ`uncommittedOnly: true`، والنتائج التي لا تتضمن إلا أدلة محلية
بـ`localOnly: true`، وعناصر الأثر التي لا يُوصَل إليها إلا عبر علاقات من هذا النوع بـ`pathUncommitted: true`. عند عدم استخدام عوامل تصفية، تُضمَّن الحقائق المحلية
وغير المودَعة وتُوسَم، بحيث يرى المطوّر أثر نسخة عمله؛ أما الوكلاء الذين يجب أن يعتمدوا على معرفة خضعت للمراجعة
فيمرّرون `approvedOnly=true` و/أو `committedOnly=true`.

### كائنات النتائج المشتركة {#shared-objects}

**الموقع** (`primaryLocation`، و`location`، و`evidence`): `documentId`، و`projectId`، و`source`، و`path`، و`startLine`، و`endLine`،
و`certainty`، و`scope`، و`branch`، و`commit`، و`uncommitted`.

**ملخّص الكيان** (في `find_entities`، و`get_entity_relationships`، و`get_table_details`): `key`، و`kind`، و`name`، و`qualifiedName`،
و`projects`، و`primaryLocation`، و`definitions` (عدد التعريفات)، و`certainty` (الأقوى)، و`uncommittedOnly`، و`localOnly`.

**التعريف**: `location`، و`signature`، و`description`، و`properties` (مثل `{"schema": "sales"}`)، و`origin`.

**علاقة** (في `get_entity_relationships`، و`get_table_details`): `kind` (مثل `foreign_key`، و`calls`، و`reads`، و`writes`،
و`maps_to`، و`on_table`)، و`direction` (`outgoing` أو `incoming`)، و`otherKey`، و`otherName`، و`otherKind`، و`certainty`، و`resolution`،
و`evidence`، و`description`، و`crossProject`، و`uncommittedOnly`، و`localOnly`.

**عقدة الرسم البياني** (في `trace_dependencies`، و`analyze_impact`): `key`، و`kind`، و`name`، و`projects`، و`distance` (عدد الخطوات من البداية)،
و`resolved`، و`location`، و`uncommittedOnly`، و`localOnly`.

**حافة الرسم البياني**: `from`، و`to`، و`kind`، و`certainty`، و`resolution`، و`evidence`، و`crossProject`، و`uncommittedOnly`، و`localOnly`.

**الاكتمال** (أدوات الرسم البياني): `truncated`، و`unresolvedReferences`، و`ambiguousReferences`، و`excludedInferredEdges`، و`cyclesDetected`،
و`notes` (توضيحات بلغة واضحة مثل <span class="ci-msg">The node limit was reached; the result is truncated.</span>)،
و`isComplete` (تكون قيمته true عندما لا يوجد أي اقتطاع أو مرجع غير محلول أو ملتبس).

**الرسم البياني للمستكشف** (`get_architecture_map`، و`get_file_dependencies`، و`get_cross_project_map`):

| الحقل | المحتوى |
|---|---|
| `view` | `architecture` أو `files` أو `cross-project` |
| `nodes[]` | `id` (ثابت ضمن العرض، مثل `m:shop/backend`؛ مرّره في `expand`)، و`kind`، و`category`، و`label`، و`key`، و`projectId`، و`parent`، و`isGroup`، و`collapsed`، و`memberCount`، و`counts` (الأعضاء حسب النوع)، و`summary`، و`role`، و`roleCertainty`، و`certainty`، و`location`، و`resolved`، و`focus`، و`distance`، و`expandable`، و`storage`، و`status`، و`uncommittedOnly`، و`localOnly`، و`properties` |
| `edges[]` | `id`، و`source`، و`target`، و`kind`، و`certainty`، و`verified`، و`inferredOnly`، و`resolution`، و`count` (العلاقات المجمَّعة في الحافة)، و`aggregated`، و`crossProject`، و`crossBoundary` (بين الوحدات أو المشاريع)، و`inCycle`، و`declared`، و`uncommittedOnly`، و`localOnly`، و`evidence[]` (`location`، و`fromKey`، و`toKey`، و`fromName`، و`toName`، و`kind`، و`certainty`، و`resolution`، و`origin`، و`description`) |
| `focusId` | عقدة الملف أو المشروع الذي يجري التركيز عليه |
| `cycles` | قوائم معرّفات العقد التي تشكّل دورة |
| `completeness` | `truncated`، و`nodeLimit`، و`edgeLimit`، و`omittedNodes`، و`omittedEdges`، و`filteredNodes`، و`depthLimitReached`، و`scanLimitReached`، و`unresolvedReferences`، و`excludedInferred`، و`cyclesDetected`، و`notes`، و`isComplete` |
| `includedCertainty` | درجات اليقين المستخدَمة |
| `projects`, `failedProjects`, `partial` | المشاريع المضمَّنة (`id`، و`name`، و`storage`، و`status`: إما `searched` أو `failed`)، والمشاريع التي فشلت قاعدة بياناتها، وما إذا كانت النتيجة جزئية |
| `nodeKinds`, `relationKinds`, `branches` | الأنواع والفروع الموجودة (للتصفية) |
| `elapsedMs`, `generation` | المدة وجيل الفهرس الذي بُنيت منه النتيجة |

### الحدود {#limits}

| الحد | القيمة الافتراضية | الحد الأقصى | الإعداد |
|---|---|---|---|
| نتائج البحث في كل صفحة | 10 | 50 | `SearchDefaultPageSize`, `SearchMaxPageSize` |
| نتائج البحث التي يمكن تصفّحها عبر الصفحات | – | أول 1000 | – |
| نتائج `find_entities` في كل صفحة | 25 | 100 | – |
| عمق الرسم البياني (`trace_dependencies`، و`analyze_impact`، و`get_impact_diagram`) | 3 | 8 | `GraphDefaultDepth`, `GraphMaxDepth` |
| عقد الرسم البياني (`trace_dependencies`، و`analyze_impact`) | 100 | 1000 | `GraphDefaultNodeLimit`, `GraphMaxNodeLimit` |
| عقد المستكشف (`get_architecture_map`، و`get_file_dependencies`، و`get_cross_project_map`) | 150 | 1000 (`GraphMaxNodeLimit`) | الحواف: أربع لكل عقدة |
| نتائج `get_entity_relationships` لكل اتجاه | 50 | 500 | – |
| أسطر `get_document` لكل استدعاء | 400 | 2000 | – |
| عقد / عمق `get_document_hierarchy` | 300 / 6 | 5000 / 20 | – |
| المشاريع الفرعية والمجلدات في `get_project_structure` | 200 | 1000 | – |

تُخفَّض القيم التي تتجاوز الحد الأقصى إلى ذلك الحد (دون خطأ)؛ وتُرفَع القيم الأقل من 1 إلى 1. وهذه الإعدادات من إعدادات النظام
التي يضبطها المسؤولون (راجع [الإعدادات](../administration/settings.mdx)).

## search_documentation {#search_documentation}

> Search ContextIndex's own documentation (the version of this server): how ContextIndex and its dashboard work, their
> pages, settings and features, installation, MCP, API and CLI. Use it first for every question about ContextIndex
> itself and give the page url with the answer; when no result covers the question, say that the documentation does not
> cover it instead of guessing. It never searches the user's projects (use search_knowledge for those).

| الوسيطة | النوع | القيمة الافتراضية | القواعد |
|---|---|---|---|
| `query` | سلسلة نصية | **مطلوب** | الكلمات المطلوب البحث عنها. ويُتجاهل اسم المنتج وأدوات الاستفهام. |
| `language` | سلسلة نصية | `en` | `en` أو `de` أو `fr` أو `es` أو `it` أو `pt` أو `tr` أو `el` أو `ar`. الرمز غير المعروف يعني الإنجليزية، واللغة التي لا نتائج فيها تُجاب بالصفحات الإنجليزية. |
| `limit` | عدد صحيح | `5` | يُحصر بين 1 و10. |

**النتيجة.** `query` و`results[]` (`title` و`url` و`text`)، و`note` حين لا يطابق شيء. والصفحات هي توثيق إصدار الخادم نفسه ومضمَّنة فيه: لا يُقرأ أي مشروع، ولا حاجة إلى نموذج ولا إلى شبكة. ويشير `url` إلى موقع التوثيق (`ContextIndex:Documentation:BaseUrl`)، ويكون فارغًا حين تكون روابط التوثيق متوقفة.

## search_knowledge {#search_knowledge}

> ابحث في التوثيق والكود المصدري المفهرسَين (ببحث هجين يجمع بين الكلمات المفتاحية والبحث الدلالي افتراضيًا) ضمن مشروع واحد أو عدة مشاريع أو جميع المشاريع التي يمكنك الوصول إليها، حتى
> عندما تستخدم قواعد بيانات مختلفة. تحدّد كل نتيجة المشروع الذي أتت منه (projectId، وprojectName)، ومجلد المصدر، والمسار، وأرقام الأسطر
> الدقيقة، واستشهادًا؛ وتسرد failedProjects المشاريع التي تعذّر البحث في قاعدة بياناتها (نتيجة جزئية)؛ ويوضّح reranking (الموجود عند ضبط
> مُعيد ترتيب للبحث) ما إذا كان قد أعاد ترتيب أوائل النتائج (الحالة applied أو fallback أو skipped؛ وتحمل النتائج المعاد ترتيبها reranked
> وrerankScore). استخدم get_document للحصول على النص الكامل. يمكن أن تكون الاستعلامات بأي لغة يدعمها نموذج التضمين (مثل الإنجليزية، أو الألمانية، أو الفرنسية، أو الإيطالية).

| الوسيطة | النوع | القيمة الافتراضية | القواعد |
|---|---|---|---|
| `query` | سلسلة نصية | **مطلوب** | من 1 إلى 1000 حرف (بعد حذف المسافات من الطرفين). |
| `projectIds` | مصفوفة سلاسل نصية | جميع المشاريع القابلة للقراءة | تؤدي المعرّفات غير المعروفة، ومعرّفات المشاريع المعطَّلة أو غير القابلة للقراءة، إلى فشل الاستدعاء. |
| `mode` | سلسلة نصية | `hybrid` | `hybrid` أو `keyword` أو `semantic`. |
| `page` | عدد صحيح | `1` | يبدأ الترقيم من 1. |
| `pageSize` | عدد صحيح | `10` | تُضبَط القيمة ضمن النطاق 1–50 (الحد الأقصى المضبوط). |
| `documentKinds` | مصفوفة سلاسل نصية | – | أنواع مستندات مثل `markdown`، و`text`، و`html`، و`csharp`، و`sql`، و`typescript`، و`yaml`، أو مجموعة: `documentation` (ويُقبل أيضًا `docs`: Markdown والنصوص وHTML وSVG وMermaid)، و`code` (كل لغات البرمجة باستثناء SQL)، و`schema` (`sql`)، و`configuration` (ويُقبل أيضًا `config`). دون تمييز حالة الأحرف. يُحدَّد النوع من الملف لا من المجلد: فملف Markdown في مجلد مفهرَس على أنه كود برمجي يكون من النوع `markdown` وينتمي إلى `documentation`. |
| `branch` | سلسلة نصية | – | المستندات المفهرسة من فرع Git هذا فقط. |
| `pathPrefix` | سلسلة نصية | – | المسارات التي تبدأ بهذه البادئة فقط (`docs/` أو `source/docs/`؛ تُقبَل الشرطات المائلة العكسية). |
| `includeLinkedProjects` | قيمة منطقية | `false` | البحث أيضًا في المشاريع المرتبطة من المشاريع المحدَّدة. |
| `approvedOnly` | قيمة منطقية | `false` | المصادر المعتمدة (المركزية) فقط. |
| `committedOnly` | قيمة منطقية | `false` | استبعاد المستندات التي تحتوي على تغييرات محلية غير مودَعة. |
| `collapseDuplicates` | قيمة منطقية | `false` | دمج المقاطع النصية المتطابقة الموجودة في عدة مشاريع في نتيجة واحدة؛ تُدرَج المواضع الأخرى في `alsoFoundIn`. |

**النتيجة.** `query`، و`modeRequested`، و`modeUsed`، و`page`، و`pageSize`، و`totalResults`، و`hasMore`، و`projectsSearched`، و`results[]`،
و`relatedEntities[]`، و`warnings[]`، و`elapsedMs`، و`projects[]` (`id`، و`name`، و`storage`، و`status`: إما `searched` أو `failed`، و`error`)،
و`failedProjects[]` (`projectId`، و`reason`)، و`partial`، ولا يظهر `reranking` إلا ما دام مُعيد ترتيب للبحث مختارًا للمشاريع
(`status`: إما `applied` أو `fallback` أو `skipped`؛ و`reranker`، و`name`، و`candidates`، و`durationMs`، و`reason`؛ راجع
[إعادة الترتيب](../user-guide/search#reranking)).

كل نتيجة: `documentId`، و`chunkId`، و`projectId`، و`projectName`، و`storage` (`sqlite`، أو `postgresql`، أو `shared-sqlite`، أو
`shared-postgresql`)، و`source`، و`path`، و`title`، و`kind`، و`headingPath`، و`startLine`، و`endLine`، و`excerpt` (بحد أقصى 8 أسطر)،
و`excerptStartLine`، و`excerptEndLine`، و`score`، و`matchedBy` (`keyword`، أو `semantic`، أو `hybrid` لكليهما)، و`branch`، و`commit`،
و`uncommitted`، و`scope`، و`otherMatchesInDocument`، و`citation`، و`alsoFoundIn[]` (`projectId`، و`source`، و`path`، و`startLine`،
و`documentId`)، وبعد أن يعيد مُعيد الترتيب ترتيبها: `reranked` (`true`) و`rerankScore` (درجة مُعيد الترتيب؛ وتبقى `score` هي الصلة
المدمجة). أما `relatedEntities[]`: فتتضمن `key`، و`kind`، و`name`، و`projectId`، و`documentId`، و`location` (`path:line`)، و`relations`.

```json
{
  "query": "order status", "modeRequested": "keyword", "modeUsed": "keyword",
  "page": 1, "pageSize": 2, "totalResults": 4, "hasMore": true, "projectsSearched": ["shop"],
  "results": [{
    "documentId": 1099511627778, "chunkId": 1099511627789, "projectId": "shop", "projectName": "Shop system",
    "storage": "sqlite", "source": "database", "path": "schema.sql", "kind": "sql",
    "headingPath": "CREATE PROCEDURE sales.usp_CloseOrder", "startLine": 45, "endLine": 50,
    "excerpt": "BEGIN\n    UPDATE sales.Orders SET Status = 'Closed' WHERE Id = @OrderId;\n…",
    "excerptStartLine": 47, "excerptEndLine": 50, "matchedBy": "keyword", "scope": "local",
    "citation": "shop/database/schema.sql:45-50", "alsoFoundIn": []
  }]
}
```

تختلف `modeUsed` عن `modeRequested` عندما لا تتوفر متجهات للبحث الهجين في المشاريع المحدَّدة: يُجرى البحث بالكلمات المفتاحية فقط،
وتحتوي `warnings` على <span class="ci-msg">Semantic search is unavailable for the selected projects; results are keyword-only.</span> وتحدّد
التحذيرات الأخرى المشاريع التي لا تملك نموذج تضمين، أو نموذجًا غير متاح، أو المشاريع التي فشلت قاعدة بياناتها (تغيب نتائجها
وتكون قيمة `partial` هي true). عند عدم وجود مشاريع قابلة للقراءة، تكون النتيجة فارغة مع التحذير <span class="ci-msg">No readable projects match
the request.</span>

## get_document {#get_document}

> اقرأ مستندًا مفهرسًا (باستخدام documentId أو projectId + path) مع تقسيم المحتوى إلى صفحات حسب نطاق الأسطر. يُعاد المحتوى كما فُهرس تمامًا، مع
> رقم سطر بدايته الذي يبدأ ترقيمه من 1. وفي حالة المرفق (ملف PDF أو Word أو PowerPoint أو Excel أو صورة) يكون المحتوى نصه المستخرج (وتبدأ أجزاؤه
> بأسطر مثل 'Page 3' و'Slide 4 › Title' و'Sheet Revenue')، ويصف attachment الملف (الصيغة، والحجم، والصفحات أو الشرائح، وأبعاد الصورة)،
> أما downloadLink فرابط قصير الأجل إلى الملف الأصلي (لا تُعاد أي بايتات خام، ويُسجَّل الرابط في سجل التدقيق وتنتهي صلاحيته بعد بضع دقائق).

| الوسيطة | النوع | القيمة الافتراضية | القواعد |
|---|---|---|---|
| `documentId` | عدد صحيح | – | من نتيجة بحث. استخدم إما هذه الوسيطة أو `projectId` مع `path`. |
| `projectId` | سلسلة نصية | – | مع `path`. |
| `path` | سلسلة نصية | – | مسار نسبي إلى مجلد المصدر، ويمكن أن تسبقه بادئة باسم المصدر (`docs/orders.md`). |
| `startLine` | عدد صحيح | `1` | السطر الأول (يبدأ الترقيم من 1). |
| `endLine` | عدد صحيح | – | السطر الأخير. |
| `maxLines` | عدد صحيح | `400` | تُقيَّد القيمة بالنطاق 1–2000. |
| `includeOutline` | قيمة منطقية | `false` | إضافة مخطط العناوين. |

**النتيجة.** `document` (`documentId`، `projectId`، `source`، `path`، `title`، `kind`، `numbering`، `language`، `lineCount`، `sizeBytes`،
`branch`، `commit`، `uncommitted`، `scope`، `indexedAt`، `modifiedAt`، `analysisStatus`)، و`startLine`، و`endLine`، و`totalLines`،
و`truncated`، و`nextStartLine` (عند اقتطاع المحتوى: السطر الذي تطلبه تاليًا)، و`content`، وعند الطلب، `outline[]` (`numbering`، `title`،
`level`، `startLine`، `endLine`). وللمرفقات أيضًا `attachment` (`documentId`، `format`، `type`، `mediaType`، `sizeBytes`، `title`،
`parts`، `partKind`، `width`، `height`، `previewable`، `downloadUrl`، `previewUrl`) و`downloadLink` (`url`، `absoluteUrl`، `expiresAt`،
`fileName`، `mediaType`، `sizeBytes`)، راجع [المرفقات](../user-guide/attachments.md#download-links). ويُسجَّل كل رابط يُصدَر في سجل التدقيق
(`attachment.download-link-issued`). وتحمل نتائج البحث (`search_knowledge`) الحقل `attachment` لمقاطع المرفقات، والحقل `attachments[]`
للصور والملفات التي يعرضها مقطع Markdown أو HTML أو يربط إليها.

الأخطاء: <span class="ci-msg">Specify a documentId, or a projectId together with a path (source/relative/path.md).</span> ·
<span class="ci-msg" data-key="DocumentNotFound">لم يُعثر على المستند أو ليس لديك حق الوصول إليه.</span>

## get_json_value {#get_json_value}

> اقرأ قيمة واحدة من مستند JSON مفهرس عبر JSON Pointer ‏(RFC 6901، مثل /cases/12/result) دون قراءة الملف كله: نص JSON الخاص بها كما
> فُهرس (مقتطعًا عند maxCharacters)، ونوعها، ونطاق أسطرها، وحجمها، وتجزئة القيمة، ومؤشرات أعضائها أو عناصرها الأولى للتعمق فيها. وتحمل
> نتائج البحث في ملفات JSON مؤشر كل مقطع بوصفه مسار العنوان، وتحمله كيانات قيم JSON ‏(النوع json_value) بوصفه اسمها المؤهَّل.

| الوسيطة | النوع | القيمة الافتراضية | القواعد |
|---|---|---|---|
| `pointer` | سلسلة نصية | `""` | `/cases/12/result`؛ يمثّل `~1` شرطة مائلة و`~0` علامة تيلدا داخل المفتاح؛ والقيمة الفارغة: المستند كله. |
| `documentId` | عدد صحيح | – | من نتيجة بحث. استخدم إما هذه الوسيطة أو `projectId` مع `path`. |
| `projectId` | سلسلة نصية | – | مع `path`. |
| `path` | سلسلة نصية | – | مسار نسبي إلى مجلد المصدر، ويمكن أن تسبقه بادئة باسم المصدر (`docs/evidence.json`). |
| `maxCharacters` | عدد صحيح | `20000` | تُقيَّد القيمة بالنطاق 100–200000. |
| `maxChildren` | عدد صحيح | `50` | تُقيَّد القيمة بالنطاق 0–500. |

**النتيجة.** `document` (كما في `get_document`) و`value`: `pointer`، و`found`، و`kind` (`object`، `array`، `string`، `number`،
`boolean`، `null`)، و`startLine`، و`endLine`، و`json`، و`truncated`، و`sizeBytes`، و`childCount`، و`children[]` (مؤشرات)، و`childrenTruncated`،
و`hash` (16 رقمًا ست عشريًا؛ وهي نفسها `valueHash` الخاصة بالكيان)، وعند عدم العثور على شيء، `error` (المؤشر غير موجود، أو أن JSON غير صالح
قبله). وتُقرأ القيمة من الفهرس تدفقيًا: فلا يُحمَّل ملف JSON بحجم 45 MB دفعة واحدة أبدًا. للقراءة فقط.

الأخطاء: <span class="ci-msg">A JSON Pointer is empty or starts with '/', e.g. /cases/12/result.</span> ·
<span class="ci-msg" data-key="DocumentNotFound">لم يُعثر على المستند أو ليس لديك حق الوصول إليه.</span>

## get_document_hierarchy {#get_document_hierarchy}

> التسلسل الهرمي للتوثيق المستمد من العناوين المرقّمة (مثل 1.2.3) وبنية المستند، مع اكتشاف العنصر الأصل المفقود أو الملتبس.
> ليس رسمًا بيانيًا لتبعيات الكود البرمجي.

| الوسيطة | النوع | القيمة الافتراضية | القواعد |
|---|---|---|---|
| `projectId` | سلسلة نصية | **مطلوب** | |
| `documentId` | عدد صحيح | – | مستند واحد فقط (تُضمَّن حينها العناوين غير المرقّمة أيضًا). |
| `numberingPrefix` | سلسلة نصية | – | الشجرة الفرعية لهذا الترقيم فقط، مثل `1.2`. |
| `includeUnnumbered` | قيمة منطقية | `false` | تضمين العناوين غير المرقّمة. |
| `maxDepth` | عدد صحيح | `6` | تُقيَّد القيمة بالنطاق 1–20. |
| `maxNodes` | عدد صحيح | `300` | تُقيَّد القيمة بالنطاق 1–5000. |

**النتيجة.** `projectId`، و`roots[]`، و`issues[]`، و`totalSections`، و`returnedNodes`، و`truncated`، و`note` <span class="ci-msg">Documentation
hierarchy derived from heading numbering and document structure. It is not a code dependency graph.</span> كل عقدة: `sectionId`،
و`documentId`، و`path`، و`numbering`، و`title`، و`level`، و`startLine`، و`endLine`، و`parentResolution` (`structural` = المستند نفسه،
و`same-directory`، و`source` = مجلد المصدر نفسه، و`none` = جذر أو عنصر أصل مفقود)، و`issues`، و`children[]`. كل مشكلة: `type` (مثل
`missing-parent`)، و`sectionId`، و`path`، و`numbering`، و`message` (<span class="ci-msg">No section numbered 1 exists for
1.1.</span>، <span class="ci-msg">Parent 1.2 of 1.2.3 is ambiguous (2 candidates).</span>)، و`candidates`.

## get_table_details {#get_table_details}

> تفاصيل مجمّعة لجدول أو عرض في قاعدة البيانات: الأعمدة، والمفاتيح الأساسية والخارجية، والفهارس، والمشغّلات، والكود البرمجي وSQL اللذان يقرآن منه أو يكتبان فيه،
> والتوثيق؛ مع معلومات منشأ المصدر (النطاق، والفرع، والإيداع، وحالة «غير مودَع») ودرجة اليقين لكل منها.

| الوسيطة | النوع | القيمة الافتراضية | القواعد |
|---|---|---|---|
| `table` | سلسلة نصية | **مطلوب** | الاسم أو المفتاح: `Orders`، `dbo.Orders`، `table:dbo.orders`. |
| `projectIds` | مصفوفة سلاسل نصية | كل المشاريع التي يمكنك قراءتها | |
| `includeInferred` | قيمة منطقية | `false` | تضمين الاستخدامات المحتملة، مثل الإشارات النصية. |
| `minimumCertainty` | سلسلة نصية | – | راجع [درجة اليقين](#certainty). |
| `branch`، `approvedOnly`، `committedOnly` | | | راجع [عوامل تصفية الأدلة](#common-filters). |

**النتيجة.** `table` (ملخص الكيان)، و`definitions[]`، و`columns[]` (`name`، `dataType`، `nullable`، `primaryKey`، `foreignKey`،
`references` – مفتاح العمود المُشار إليه، و`description`، و`sources` مثل `database/schema.sql:10 (verified, uncommitted)`)،
و`foreignKeys[]`، و`referencedBy[]`، و`indexes[]`، و`triggers[]`، و`usedBy[]` (الكود البرمجي وSQL اللذان يقرآن من الجدول أو يكتبان فيه)، و`documentation[]`
(كلها على هيئة علاقات)، و`notes[]` (مثل ملاحظة استبعاد الاستخدامات المستنتَجة).

## find_entities {#find_entities}

> ابحث بالاسم عن كيانات تقنية (جداول، وأعمدة، ومشغّلات، وإجراءات، وأصناف، ودوال، ونقاط نهاية، وميزات، وخدمات، ...).
> تتضمن المواضع النطاق (محلي/معتمد)، والفرع، والإيداع، وحالة «غير مودَع»؛ وتُوسَم الكيانات المعرَّفة
> في ملفات غير مودَعة فقط بالوسم uncommittedOnly.

| الوسيطة | النوع | القيمة الافتراضية | القواعد |
|---|---|---|---|
| `name` | سلسلة نصية | **مطلوب** | اسم أو جزء من اسم (دون تمييز حالة الأحرف). يطابق الاسم البسيط (`Dictionary`، `TryInsert`) أسماء الكيانات؛ أما الاسم المؤهَّل الذي يحتوي على `.` أو `:` أو `/` (`Collections.Generic.Dictionary`، `sales.orders`، `table:sales.orders`) فيطابق مفاتيح الكيانات أيضًا، ومنها مثلًا أعضاء النوع المطابق. |
| `kinds` | مصفوفة سلاسل نصية | الكل | مثل `table`، `view`، `trigger`، `procedure`، `class`، `interface`، `method`، `endpoint`، `feature`، `service`. |
| `projectIds` | مصفوفة سلاسل نصية | كل المشاريع التي يمكنك قراءتها | |
| `exact` | قيمة منطقية | `false` | مطابقة الاسم الدقيق دون تمييز حالة الأحرف. |
| `page` | عدد صحيح | `1` | |
| `pageSize` | عدد صحيح | `25` | تُقيَّد القيمة بالنطاق 1–100. |
| `branch`، `approvedOnly`، `committedOnly` | | | راجع [عوامل تصفية الأدلة](#common-filters). |

**النتيجة.** `page`، و`pageSize`، و`hasMore`، و`entities[]` (ملخصات الكيانات). عند عدم وجود تطابق، تُعاد قائمة فارغة، وليس خطأ. ترتيب النتائج:

1. طريقة مطابقة الاسم: الاسم نفسه أولًا، ثم الأسماء التي تبدأ به، ثم الأسماء التي تحتويه (ثم، في الأسماء المؤهَّلة، المطابقات التي
   تقتصر على المفتاح).
2. تعريفات العناصر المسمّاة (التطبيقات، والخدمات، والوحدات، ونقاط النهاية، والأنواع، والجداول، وطرق العرض، والإجراءات) قبل الأعضاء
   (الأساليب، والمُنشئات، والخصائص، والحقول، والأعمدة)، وتأتي المستندات والأقسام في النهاية.
3. التهجئة المطابقة تمامًا (`Span` قبل حقل `span`).
4. موضع التعريف وفق المسار: التنفيذ الفعلي قبل الكود البرمجي المولَّد (`*.g.cs`، و`*.Designer.cs`، و`*.pb.go`، و`generated/`)،
   ومصادر التجميعات المرجعية (مجلد `ref/`)، والأمثلة (`samples/`، و`examples/`، و`benchmarks/`)، والاختبارات.
5. مستوى الوصول (العام قبل الداخلي والخاص)، ودرجة اليقين، والاسم الأقصر، ثم النوع والاسم.

يظهر الكيان المعرَّف في عدة ملفات (نوع مُعلَن في مصدر تجميع مرجعي ومُنفَّذ في `src/`، أو صنف جزئي) إدخالًا واحدًا، ويشير
`primaryLocation` فيه إلى أقوى تعريف، وعند تساوي درجة اليقين، إلى التنفيذ الفعلي.

## get_entity_relationships {#get_entity_relationships}

> تعريفات الكيان وعلاقاته المباشرة الواردة والصادرة، مع درجة اليقين (متحقَّق منه، موثَّق، مستنتَج، غير معروف)
> ومواضع الأدلة (النطاق، والفرع، والإيداع، وحالة «غير مودَع»). تقتصر على العلاقات المتحقَّق منها والموثَّقة ما لم تضبط includeInferred أو
> minimumCertainty=inferred.

| الوسيطة | النوع | القيمة الافتراضية | القواعد |
|---|---|---|---|
| `entity` | سلسلة نصية | **مطلوب** | المفتاح أو الاسم؛ راجع [مفاتيح الكيانات](#entity-keys). |
| `projectIds` | مصفوفة سلاسل نصية | كل المشاريع التي يمكنك قراءتها | |
| `includeInferred` | قيمة منطقية | `false` | عند تفعيلها، تُدرَج المراجع غير المحلولة أيضًا. |
| `limit` | عدد صحيح | `50` | عدد العلاقات لكل اتجاه، وتُقيَّد القيمة بالنطاق 1–500. |
| `minimumCertainty`، `branch`، `approvedOnly`، `committedOnly` | | | راجع أعلاه. |

**النتيجة.** `entity` (ملخص)، و`definitions[]`، و`outgoing[]`، و`incoming[]` (علاقات)، و`children[]` (الكيانات التي يحتويها، مثل
أعمدة الجدول)، و`truncated` (عدد العلاقات يتجاوز `limit`)، و`notes[]`.

## trace_dependencies {#trace_dependencies}

> اجتياز التبعيات على مستويات متعددة انطلاقًا من كيان: في اتجاه المصبّ (ما يعتمد عليه الكيان)، أو في اتجاه المنبع (ما يعتمد على الكيان)، أو في الاتجاهين. اجتياز محدود
> وحتمي، مع اكتشاف الدورات وملاحظات حول الاكتمال. تُوسَم الحواف التي تدعمها تغييرات محلية غير مودَعة فقط
> بالوسم uncommittedOnly.

| الوسيطة | النوع | القيمة الافتراضية | القواعد |
|---|---|---|---|
| `entity` | سلسلة نصية | **مطلوب** | المفتاح أو الاسم. |
| `direction` | سلسلة نصية | `downstream` | `downstream` (وكذلك `outgoing`)، أو `upstream` (وكذلك `incoming`، `reverse`)، أو `both`. |
| `depth` | عدد صحيح | `3` | تُقيَّد القيمة بالنطاق 1–8. |
| `relationKinds` | مصفوفة سلاسل نصية | الكل | مثل `calls`، `reads`، `writes`، `foreign_key`، `references`، `depends_on`. |
| `includeInferred` | قيمة منطقية | `false` | |
| `includeUnresolved` | قيمة منطقية | `false` | إضافة المراجع غير المحلولة على هيئة عقد. |
| `maxNodes` | عدد صحيح | `100` | تُقيَّد القيمة بالنطاق 1–1000. |
| `projectIds`، `minimumCertainty`، `branch`، `approvedOnly`، `committedOnly` | | | راجع أعلاه. |

**النتيجة.** `root` (عقدة)، و`direction`، و`depth` (القيمة المطبَّقة)، و`nodes[]`، و`edges[]`، و`cycles[]` (قوائم مفاتيح)، و`unresolvedEdges[]`
(100 على الأكثر)، و`completeness`، و`includedCertainty`. عند استخدام `trace_dependencies` مع `module:<name>`، يتتبّع علاقات `depends_on` بين المشاريع الفرعية.

## analyze_impact {#analyze_impact}

> التطبيقات والخدمات والأصناف ونقاط النهاية والجداول والمشغّلات والإجراءات والميزات والمستندات التي قد تتأثر بتغيير
> كيان. تُجمَّع حسب النوع مع مسارات التبعيات، ودرجة يقين أضعف حلقة، والأدلة، وتقييم صريح للاكتمال. لا تُضمَّن
> العلاقات المستنتَجة إلا عند الطلب؛ وتُوسَم العناصر التي لا يُوصَل إليها إلا عبر تغييرات محلية غير مودَعة بالوسم pathUncommitted.

| الوسيطة | النوع | القيمة الافتراضية | القواعد |
|---|---|---|---|
| `entity` | سلسلة نصية | **مطلوب** | المفتاح أو الاسم، مثل `table:dbo.orders` أو `Orders`. |
| `projectIds` | مصفوفة سلاسل نصية | كل المشاريع التي يمكنك قراءتها | |
| `depth` | عدد صحيح | `3` | تُقيَّد القيمة بالنطاق 1–8. |
| `includeInferred` | قيمة منطقية | `false` | |
| `maxNodes` | عدد صحيح | `100` | عدد الكيانات المتأثرة، وتُقيَّد القيمة بالنطاق 1–1000. |
| `includeDiagram` | قيمة منطقية | `false` | إعادة مخطط Mermaid أيضًا في `mermaid`. |
| `minimumCertainty`، `branch`، `approvedOnly`، `committedOnly` | | | راجع أعلاه. |

يؤدي تغيير كيان إلى تغيير أجزائه أيضًا: يبدأ التحليل من الكيان **ومن** الأجزاء التي يحتويها (أعمدة الجدول،
وأعضاء الصنف)، والمدرجة في `includedParts`.

**النتيجة.** `target` (عقدة)، و`includedParts[]`، و`affectedProjects[]`، و`groups[]` (`kind`، `count`، `items[]`)، و`unresolvedEdges[]`،
و`cycles[]`، و`completeness`، و`includedCertainty`، و`mermaid` (عند الطلب)، و`disclaimer` <span class="ci-msg">Derived from indexed,
source-backed evidence only. Absence of a result does not prove absence of a dependency.</span> كل عنصر: `entity` (عقدة)،
و`distance`، و`pathCertainty` (أضعف درجة يقين على طول المسار)، و`pathUncommitted`، و`explanation` (سلسلة التبعيات بصياغة نصية)، و`path[]`
(حواف).

## get_impact_diagram {#get_impact_diagram}

> مخطط تدفق Mermaid للرسم البياني لعلاقات الكيان (خط متصل = متحقَّق منه/موثَّق، خط منقّط = مستنتَج/غير محلول).

| الوسيطة | النوع | القيمة الافتراضية | القواعد |
|---|---|---|---|
| `entity` | سلسلة نصية | **مطلوب** | المفتاح أو الاسم. |
| `direction` | سلسلة نصية | `upstream` | `upstream`، أو `downstream`، أو `both` (لاحظ اختلاف القيمة الافتراضية). |
| `depth` | عدد صحيح | `3` | تُقيَّد القيمة بالنطاق 1–8. |
| `includeInferred` | قيمة منطقية | `false` | |
| `projectIds`، `minimumCertainty`، `branch`، `approvedOnly`، `committedOnly` | | | راجع أعلاه. |

**النتيجة.** النص المصدري لـ Mermaid (وليس JSON)، مثل:

```text
flowchart LR
    n0[("table: Orders")]
    n1(["feature: Order Management"])
    n4[["procedure: usp_CloseOrder"]]
    n1 -->|"reads"| n0
    n4 -->|"writes"| n0
    classDef root fill:#1f6feb,color:#fff,stroke:#0b3d91;
```

## get_project_structure {#get_project_structure}

> بنية المشروع: مشاريعه الفرعية (مشاريع حل .NET، وحزم مساحة عمل npm/pnpm/yarn، وحزم Dart/Flutter،
> ووحدات Go، وحزم Cargo، ووحدات Maven/Gradle، وحزم Python) مع النوع (الويب، عامل، وحدة تحكم، سطح المكتب، تطبيق، مكتبة،
> اختبار)، وإطار العمل المستهدف، والمسار، وأعداد الملفات؛ والتبعيات بين المشاريع (dependsOn/usedBy)؛ ونقاط الدخول؛ ومشاريع الاختبار؛
> والحلول ومساحات العمل مع أعضائها ومجلدات الحلول؛ وشجرة مجلدات موجزة مع الملفات المفهرسة حسب النوع؛ ومجلدات
> المصادر المضبوطة في ContextIndex. […] تُستمد الحقائق من ملفات بيان البناء المفهرسة (.sln/.slnx، و.csproj، وpackage.json،
> وpubspec.yaml، وgo.mod/go.work، وCargo.toml، وpom.xml، وsettings.gradle، وpyproject.toml)، وتكون متحقَّقًا منها. النتائج محدودة وتستهلك عددًا قليلًا من الوحدات النصية (tokens)؛
> أضف includePackages لتضمين الحزم الخارجية مع إصداراتها.

| الوسيطة | النوع | القيمة الافتراضية | القواعد |
|---|---|---|---|
| `projectId` | سلسلة نصية | كل مشروع يمكنك قراءته (10 على الأكثر) | المعرّف أو الاسم. |
| `depth` | عدد صحيح | `2` | عمق شجرة المجلدات، 0–4؛ تؤدي القيمة `0` إلى استبعادها. |
| `includePackages` | قيمة منطقية | `false` | سرد الحزم الخارجية لكل مشروع فرعي مع إصداراتها (وإلا فتُعاد الأعداد فقط). |
| `maxNodes` | عدد صحيح | `200` | عدد المشاريع الفرعية وعقد المجلدات لكل مشروع، 1–1000. |

**النتيجة.** `projects[]`، و`notes[]` (مثل <span class="ci-msg">Only the first 10 of 12 readable projects are described; pass
projectId for another one.</span>). لكل مشروع: `projectId`، و`projectName`، و`subProjectCount`، و`solutions[]` (`key`، `name`، `kind`:
`solution` أو `workspace`، و`ecosystem`، و`manifest`، و`members` – أعضاء الحل بصيغة `folder/name`)، و`subProjects[]`، و`dependencies[]`
(`from`، `to`، `external`)، و`entryPoints[]` (`name`، `type`، `certainty`: متحقَّق منه من ملف البيان أو مستنتَج من دالة `main` أو
صنف `Program`، و`location`)، و`testProjects[]`، و`folderTree[]` (`path`، `depth`، `files`، `kinds`، `subProject`)، و`sourceFolders[]`
(`name`، `kind`، `enabled`، `gitMode`، `gitRef`، `path` – للمديرين فقط، و`lastIndexedAt`)، و`indexedFiles`، و`truncated`، و`notes[]`.

كل مشروع فرعي: `key`، و`name`، و`ecosystem`، و`type` (`web`، `worker`، `console`، `desktop`، `app`، `apphost`، `library`، `test`)،
و`frameworks`، و`sdk`، و`outputType`، و`assemblyName`، و`language`، و`version`، و`description`، و`path`، و`manifest`، و`manifestLine`،
و`certainty`، و`files`، و`filesByKind`، و`dependsOn[]`، و`usedBy[]`، و`packageCount`، ومع `includePackages`، تُضاف `packages[]` (`name`،
`version`، `scope`).

:::tip[أسئلة حول البنية]

تجيب `get_project_structure` عن أسئلة مثل «هل لدى X مشاريع فرعية؟»، و«ما المشاريع الموجودة في الحل؟»، و«ما الوحدات؟»، و«ما الذي يعتمد على Y؟»، و«كيف يُنظَّم X؟».
تسرد `get_project_information` **مجلدات المصادر المضبوطة في
ContextIndex**، وهي ليست المشاريع الفرعية للمشروع. تعرض `get_architecture_map` المشاريع الفرعية نفسها على هيئة عقد `module` في
رسم بياني، إلى جانب الخدمات ووحدات التحكم والوصول إلى البيانات.

:::

## get_project_information {#get_project_information}

> دون projectId: سرد المشاريع التي يمكنك الوصول إليها مع الإحصاءات. مع projectId: مجلدات المصادر، وفرع Git وإيداعه، والروابط إلى
> المشاريع الأخرى، وإحصاءات المستندات والكيانات والعلاقات، ونموذج التضمين، وملخص قصير في subProjects (أسماء
> المشاريع الفرعية وأنواعها كما وُجدت في ملفات بيان البناء). مجلدات المصادر المضبوطة ليست المشاريع الفرعية للمشروع: للحصول على المشاريع الفرعية،
> والحلول، والوحدات، والتبعيات بينها، وبنية المجلدات، استدعِ get_project_structure.

| الوسيطة | النوع | القيمة الافتراضية | القواعد |
|---|---|---|---|
| `projectId` | سلسلة نصية | – | دون هذه الوسيطة: قائمة بكل المشاريع التي يمكنك قراءتها. |

**النتيجة.** قائمة مشاريع أو مشروع واحد، مع: `id`، و`name`، و`enabled`، و`indexingMode`، و`folders[]` (`id`، `name`، `kind`،
`enabled`، `path` – للمديرين فقط، و`gitMode`، و`gitRef`، و`scope`، و`lastIndexedAt`، و`lastIndexedBranch`، و`lastIndexedCommit`)،
و`linkedProjects[]`، و`documents`، و`chunks`، و`entities`، و`relations`، و`unresolvedRelations`، و`embeddedChunks`، و`documentsByKind`،
و`entitiesByKind`، و`relationsByCertainty`، و`lastIndexedAt`، و`lastRunStatus`، و`storage`. مع `projectId`، تُضاف أيضًا `embeddingModel`،
و`subProjects` (`count`، و`items[]` مع `name`، و`type`، و`ecosystem`، و`hint` لاستدعاء `get_project_structure`).

## get_indexing_status {#get_indexing_status}

> حالة الفهرسة (للقراءة فقط): هل فهرس كل مشروع محدَّث؛ والتشغيل الجاري مع تقدّمه الإجمالي والوقت المتبقي المقدَّر، ومراحله المتزامنة
> (scan وparse وwrite وcorpus وlink وembed وvector-index)، لكل منها أعداد وإنتاجية ووقت متبقٍّ مقدَّر وتقدّم كل عامل؛ والتشغيلات
> المتوقفة مؤقتًا؛ وآخر التشغيلات (الناجحة)؛ والتضمينات المعلّقة؛ والعلاقات غير المحلولة؛ والمشكلات الأخيرة؛ ومع projectId أيضًا حالة
> فهرس المتجهات (PostgreSQL: مؤجَّل/قيد البناء/جاهز، ويكون البحث دقيقًا تمامًا إلى أن يجهز الفهرس).

| الوسيطة | النوع | القيمة الافتراضية | القواعد |
|---|---|---|---|
| `projectId` | سلسلة نصية | كل المشاريع التي يمكنك قراءتها | |

**النتيجة.** `projects[]` مع `projectId`، و`running`، و`upToDate` (لا شيء قيد التشغيل أو في قائمة الانتظار أو متوقف مؤقتًا، وانتهى آخر
تشغيل، ولكل مقطع متجه)، و`progress` (التشغيل الجاري: `phase`، و`overallPercent`، و`etaSeconds`، و`filesProcessed`/`filesTotal`،
و`embeddingsDone`/`embeddingsTotal`، و`stages[]` مع `stage`، و`state`، و`done`، و`total`، و`perSecond`، و`etaSeconds`، و`queueDepth`،
و`unit`، و`workers[]` (`id`، `label`، `state`، `done`، `perSecond`، `current`، `device`))، و`pausedRun`، و`vectorIndexes[]` (مع
`projectId` فقط: `modelKey`، `dimensions`، `state`، `vectors`)، و`lastRun`، و`lastSuccessfulRun`، و`queuedRuns`، و`documents`، و`chunks`،
و`embeddedChunks`، و`unresolvedRelations`، و`recentProblems[]` (`id`، `runId`، `stage`، `component`، `severity`، `message`، `attempts`،
`createdAt`)، و`recentRuns[]` (آخر 10 تشغيلات). كل تشغيل: `id`، و`projectId`، و`status`، و`trigger`، و`fullRebuild`، و`queuedAt`، و`startedAt`،
و`finishedAt`، و`durationSeconds`، و`filesDiscovered`، و`filesAdded`، و`filesChanged`، و`filesUnchanged`، و`filesDeleted`، و`filesRenamed`،
و`filesFailed`، و`filesSkipped`، و`chunksEmbedded`، و`embeddingsPending`، و`entitiesExtracted`، و`relationsExtracted`، و`summary`، و`requestedBy`،
و`phase`، و`filesProcessed`، و`embeddingsTotal`، و`progressUpdatedAt` (التقدّم الذي حفظه التشغيل أثناء عمله)، و`timings` (مدد المراحل بالمللي ثانية، وعدد البايتات المقروءة، ووقت CPU ونسبة استخدامه، وأقصى حجم لمجموعة الذاكرة العاملة، وعدد الملفات والتضمينات في الثانية).

## get_architecture_map {#get_architecture_map}

> خريطة بنية لمشروع واحد أو أكثر على هيئة رسم بياني: التطبيقات، والوحدات (مجلدات المستوى الأعلى والمشاريع الفرعية الواردة في ملفات
> بيان البناء)، والخدمات، ومكوّنات تنفيذ المهام في الخلفية، ووحدات تحكم API مع نقاط نهايتها، ونقاط الدخول، والوصول إلى البيانات، وكائنات قواعد البيانات والميزات، مع
> الاتصالات بينها (علاقات مجمَّعة مع أعداد وأدلة). تُوسَم الأدوار بأنها متحقَّق منها (عند تحديد النوع الأساسي في إطار العمل)،
> أو موثَّقة، أو مستنتَجة (وفق اصطلاح التسمية)؛ وتشير crossBoundary إلى الاتصال بين الوحدات أو المشاريع. النتيجة محدودة الحجم؛ وتُطوى
> الوحدات الكبيرة (مرّر معرّفاتها في expand). للحصول على قائمة موجزة بالمشاريع الفرعية وتبعياتها ونقاط دخولها واختباراتها، استخدم
> get_project_structure.

| الوسيطة | النوع | القيمة الافتراضية | القواعد |
|---|---|---|---|
| `projectIds` | مصفوفة سلاسل نصية | جميع المشاريع القابلة للقراءة | |
| `expand` | مصفوفة سلاسل نصية | – | معرّفات عقد الوحدات أو المجموعات المطلوب فتحها، من نتيجة سابقة (مثل `m:shop/backend`). |
| `maxNodes` | عدد صحيح | `150` | تُقيَّد القيمة بالنطاق 1–1000. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | راجع أعلاه. |

**النتيجة.** [رسم بياني للمستكشف](#shared-objects) مع `view: "architecture"`. تحمل عقد الوحدات `role` و`roleCertainty`
(`verified` أو `documented` أو `inferred`) و`properties.boundary` (بالقيمة `folder` لمجلدات المستوى الأعلى).

## get_file_dependencies {#get_file_dependencies}

> تبعيات ملف واحد على مستوى الملفات: الملفات التي يعتمد عليها (عمليات الاستيراد، والمراجع، والاستدعاءات، والوراثة، والتعيينات، وروابط التوثيق)،
> وكائنات قاعدة البيانات التي يقرأ منها أو يكتب إليها، والملفات والمشاريع المرتبطة التي تعتمد عليه. تجمع كل حافة علاقات الكيانات
> مع عددها وأقوى أدلتها (المسار، والأسطر، ودرجة اليقين).

| الوسيطة | النوع | القيمة الافتراضية | القواعد |
|---|---|---|---|
| `projectId` | سلسلة نصية | **مطلوب** | |
| `path` | سلسلة نصية | **مطلوب** | `source/path` أو مسار أو مفتاح مستند. |
| `direction` | سلسلة نصية | `both` | `both` أو `outgoing` (وكذلك `downstream`) أو `incoming` (وكذلك `upstream`). بخلاف ذلك: <span class="ci-msg" data-key="Svc_ExplorerDirectionInvalid">يجب أن تكون قيمة direction إحدى القيم both أو outgoing أو incoming.</span> |
| `maxNodes` | عدد صحيح | `150` | تُقيَّد القيمة بالنطاق 1–1000. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | راجع أعلاه. |

**النتيجة.** [رسم بياني للمستكشف](#shared-objects) مع `view: "files"` و`focusId` (عقدة الملف، مثل
`f:shop/backend/Orders.cs`). تظهر مجلدات المصادر على هيئة عقد مجموعات.

## get_cross_project_map {#get_cross_project_map}

> خريطة عبر المشاريع: المشاريع القابلة للقراءة (كل منها في قاعدة بيانات خاصة به)، وروابط المشاريع المضبوطة بينها، والعلاقات التي
> حلّها مكوّن الربط من مشروع إلى آخر، مجمَّعة بحسب كل زوج من المشاريع ونوع العلاقة. عند استخدام focusProjectId، تُسرَد علاقات هذا المشروع
> عبر المشاريع كيانًا بكيان. لا تُدمَج كيانات المشاريع المختلفة أبدًا؛ وتكون العلاقات المحدَّدة بالاسم وحده وتطابقات
> عقود نقاط النهاية مستنتَجة.

| الوسيطة | النوع | القيمة الافتراضية | القواعد |
|---|---|---|---|
| `projectIds` | مصفوفة سلاسل نصية | جميع المشاريع القابلة للقراءة | |
| `focusProjectId` | سلسلة نصية | – | سرد علاقات هذا المشروع عبر المشاريع كيانًا بكيان. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | راجع أعلاه. |

**النتيجة.** [رسم بياني للمستكشف](#shared-objects) مع `view: "cross-project"`؛ وتحمل عقد المشاريع `storage` و`status` و`counts`
(`documents` و`entities` و`relations`). إذا كان هناك مشروع واحد فقط قابل للقراءة، تظهر الملاحظة <span class="ci-msg">Only one project is readable
or selected: there are no cross-project relations to show.</span>

## get_token_usage_summary {#get_token_usage_summary}

> ملخص استخدام الوحدات النصية (للقراءة فقط): لفترة محددة، عدد عمليات البحث واستدعاءات الأدوات وإجابات المحادثة وقراءات API التي أعادت
> سياقًا، والوحدات النصية التي أعادتها، والوحدات النصية التي كان العميل سيقرؤها من دون الفهرس (الملفات الكاملة للنتائج، وهو تقدير متحفّظ)،
> والوحدات النصية الموفَّرة، يوميًا وحسب القناة. يعرض استخدامك أنت؛ ويرى المسؤولون التثبيت كله ويمكنهم التصفية حسب المشروع. أعداد فقط:
> لا يُخزَّن أي استعلام أو مقطع أو اسم ملف.

| الوسيطة | النوع | القيمة الافتراضية | القواعد |
|---|---|---|---|
| `range` | سلسلة نصية | `30d` | `7d` أو `30d` أو `90d` أو `365d` أو `all` (منذ أقدم يوم تتوفر له بيانات) |
| `projectId` | سلسلة نصية | كل المشاريع | للمسؤولين فقط |

**النتيجة.** `range` و`from` و`to` (أيام بتوقيت UTC)، و`enabled` (هل الجمع مفعَّل)، و`rawRetentionDays` و`oldestDay` و`ownOnly`،
و`totals` (`calls`، و`returnedTokens`، و`naiveTokens`، و`naiveCalls`، و`naiveReturnedTokens`، و`savedTokens`، و`savedPercent`،
و`results`، و`durationMs`، و`estimatedCalls`)، و`byDay[]` (`day`، و`calls`، و`returnedTokens`، و`naiveTokens`، و`savedTokens`)،
و`byChannel[]` (`channel`، و`totals`)، و`estimationMethod` و`estimationVersion`؛ وللمسؤولين أيضًا `overhead` (التكلفة المقيسة للجمع).
تُحسب `returnedTokens` بقسمة عدد الأحرف على 4 (تقدير)، باستثناء إجابات المحادثة التي عدّها نموذج المحادثة. راجع
[تحليلات الوحدات النصية](../user-guide/token-analytics) لمعرفة طريقة حساب الأرقام وما يُخزَّن. ولا تُسجَّل استدعاءات هذه الأداة نفسها.

## get_build_state {#get_build_state}

> اقرأ حالة البناء لمضيف ContextIndex هذا (رسمي أو تطويري أو معدّل).

دون وسيطات. **النتيجة.** النص `official` أو `development` أو `modified` (وليس JSON). ويعرض `GET /api/v1/admin/diagnostics`
و`contextindex diagnostics` الحالة نفسها؛ ويمكن للمكوّنات الإضافية أن تشترط بناءً رسميًا، راجع
[المكوّنات الإضافية](../administration/plugins.mdx).

## list_ui_contributions {#list_ui_contributions}

> عناصر واجهة المستخدم التي تضيفها المكوّنات الإضافية إلى ContextIndex (نقطة التوسعة ui-contributions): الصفحات، والأقسام والبطاقات في الصفحات
> الموجودة، وعناصر الشريط العلوي، وأقسام الإعدادات، والسمات، مع مفاتيحها وأنواعها ومواضعها ومعرّفات الواجهة الثابتة. ويرى المسؤولون أيضًا
> العناصر التي أخفاها مسؤول والعناصر غير المتاحة حاليًا (مع السبب). للقراءة فقط: يجري الإخفاء والإظهار في الإدارة أو API أو CLI.
> وتكون النتيجة فارغة دون مكوّن إضافي مختار ومرخَّص.

دون وسيطات. **النتيجة.** قائمة تتضمن `key` و`point` و`pluginId` و`pluginName` و`id` و`kind` و`title` و`description` و`slot` و`audience`
و`icon` و`uiId` و`route` و`order` و`hidden` و`available` و`problem`. راجع [واجهة المكوّنات الإضافية](../administration/plugin-ui.mdx).

## list_plugin_data {#list_plugin_data}

> اسرد ما حفظته المكوّنات الإضافية في مخزن البيانات (واجهة API للمكوّنات الإضافية 1.6)، للقراءة فقط. دون pluginId: لكل مكوّن إضافي عدد الإدخالات
> والحجم والمشاريع وما إذا كان يمكنه الكتابة (تصبح قيمة writable هي false بعد انتهاء ترخيصه، وتبقى البيانات قابلة للقراءة). مع pluginId: الإدخالات
> (المشروع، والمجموعة، والمفتاح، والنوع، والحجم، وSHA-256، والإصدار، وETag، والوسوم، والأوقات؛ دون القيم أبدًا) على صفحات (مرّر next بوصفها after).
> ويرى المسؤولون كل إدخال، أما المستدعون الآخرون فيرون إدخالات المشاريع التي يمكنهم قراءتها. اقرأ القيم باستخدام export_plugin_data.

| الوسيطة | النوع | القيمة الافتراضية | القواعد |
|---|---|---|---|
| `pluginId` | سلسلة نصية | – | دون هذه الوسيطة: استخدام كل مكوّن إضافي. |
| `projectId` | سلسلة نصية | – | إدخالات هذا المشروع فقط. |
| `collection` | سلسلة نصية | – | هذه المجموعة فقط. |
| `keyPrefix` | سلسلة نصية | – | المفاتيح التي تبدأ بهذا النص فقط. |
| `tag` | سلسلة نصية | – | الإدخالات التي تحمل هذا الوسم فقط. |
| `limit` | عدد صحيح | `50` | 500 إدخال على الأكثر في كل صفحة |
| `after` | سلسلة نصية | – | قيمة `next` من الصفحة السابقة |

راجع [بيانات المكوّنات الإضافية](../administration/plugin-data.mdx).

## export_plugin_data {#export_plugin_data}

> صدّر الإدخالات المحفوظة لمكوّن إضافي مع قيمها (واجهة API للمكوّنات الإضافية 1.6)، للقراءة فقط ومع التسجيل في التدقيق: قيم JSON بصيغة JSON (json)،
> والقيم الثنائية بترميز Base64 (base64)، مع المشروع والمجموعة والمفتاح والإصدار وETag والوسوم والأوقات. وفي كل استدعاء عدد من الإدخالات لا يتجاوز limit
> ونحو ميغابايت واحد من القيم على الأكثر (valuesTruncated: حُذفت بعض القيم، فاطلب إدخالات أقل)؛ ومرّر next بوصفها after للصفحة التالية. وتعمل
> بعد انتهاء ترخيص المكوّن الإضافي. ويرى المسؤولون كل إدخال، أما المستدعون الآخرون فيرون إدخالات المشاريع التي يمكنهم قراءتها.

| الوسيطة | النوع | القيمة الافتراضية | القواعد |
|---|---|---|---|
| `pluginId` | سلسلة نصية | مطلوب | المعرّف في بيان المكوّن الإضافي |
| `projectId`, `collection`, `keyPrefix`, `tag` | سلسلة نصية | – | عوامل التصفية نفسها في `list_plugin_data` |
| `limit` | عدد صحيح | `100` | 500 إدخال على الأكثر في كل صفحة |
| `after` | سلسلة نصية | – | قيمة `next` من الصفحة السابقة |

**النتيجة.** `pluginId`، و`entries[]` (`projectId`، `collection`، `key`، `kind`، `contentType`، `tags`، `version`، `eTag`، `size`، `sha256`،
`createdAt`، `updatedAt`، `expiresAt`، `createdBy`، `updatedBy`، والقيمة بوصفها `json` أو `base64`)، و`next`، و`valuesTruncated`.

## أدوات المكوّنات الإضافية {#plugin-tools}

يمكن للمكوّنات الإضافية التابعة لنقطة التوسعة `mcp-tools` أن تضيف أدواتها الخاصة. ولا تظهر في `tools/list` إلا ما دام مسؤول قد اختار
الموفّر ضمن [نقاط التوسعة](../administration/plugins.mdx#extension-points) وما دام ترخيصه يسمح بذلك؛ ولا يمكن لمكوّن إضافي أن يحلّ محل أداة
مدمجة. وتتاح أدوات المكوّنات الإضافية التي تقرأ فقط لكل مستدعٍ. أما أدوات المكوّنات الإضافية التي تغيّر البيانات فلا تُسرد ولا يمكن
استدعاؤها إلا على `/mcp`، باستخدام مفتاح API أو رمز OAuth يحمل النطاق `mcp:write`، وتعمل ضمن المشاريع التي يحق للمستخدم إدارتها؛
ولا يوفّرها خادم stdio المحلي أبدًا. ويُسجَّل كل استدعاء لأداة مكوّن إضافي في التدقيق (`plugin.mcp-tool-called` و`plugin.mcp-tool-denied`).
راجع [من يمكنه استدعاؤها](./remote-mcp.md#authentication).

## الأخطاء {#errors}

تُعاد الوسيطات غير الصالحة وحالات عدم توفّر المعرفة على هيئة **نتائج أدوات مع `isError: true`**، وليست أخطاء بروتوكول. ويكون النص
`An error occurred invoking '<tool>': <message>`، مثل
<span class="ci-msg">An error occurred invoking 'search_knowledge': Mode must be hybrid, keyword or semantic.</span>

| الرسالة | السبب |
|---|---|
| <span class="ci-msg">لا يوجد كيان مفهرس يطابق '…'.</span> | لا يوجد كيان بهذا المفتاح أو الاسم (في المشاريع القابلة للقراءة، بعد تطبيق عوامل التصفية). |
| <span class="ci-msg">'…' matches N entities. Use one of the keys. Candidates: …</span> | الاسم ملتبس؛ انظر [مفاتيح الكيانات](#entity-keys). |
| <span class="ci-msg">An entity key or name of 1-512 characters is required.</span> | قيمة `entity` فارغة أو طويلة جدًا. |
| <span class="ci-msg">Project '…' was not found or you do not have access to it.</span> | المشروع غير معروف أو معطَّل أو غير قابل للقراءة. |
| <span class="ci-msg">The query must contain 1-1000 characters.</span> | قيمة `query` فارغة أو طويلة جدًا. |
| <span class="ci-msg">Mode must be hybrid, keyword or semantic.</span> | قيمة `mode` غير صالحة. |
| <span class="ci-msg">Pagination is limited to the first 1000 results; refine the query.</span> | قيمة `page` تتجاوز الحد المتاح. |
| <span class="ci-msg">direction must be downstream, upstream or both.</span> | قيمة `direction` غير صالحة (`trace_dependencies` و`get_impact_diagram`). |
| <span class="ci-msg" data-key="Svc_ExplorerDirectionInvalid">يجب أن تكون قيمة direction إحدى القيم both أو outgoing أو incoming.</span> | قيمة `direction` غير صالحة (`get_file_dependencies`). |
| <span class="ci-msg" data-key="Svc_MinimumCertaintyInvalid">يجب أن تكون قيمة minimumCertainty إحدى القيم verified أو documented أو inferred.</span> | قيمة `minimumCertainty` غير صالحة. |
| <span class="ci-msg">Specify a documentId, or a projectId together with a path (source/relative/path.md).</span> | استدعاء `get_document` دون تحديد مستند. |
| <span class="ci-msg" data-key="DocumentNotFound">لم يُعثر على المستند أو ليس لديك حق الوصول إليه.</span> | المستند غير معروف أو غير قابل للقراءة. |
| <span class="ci-msg">Authentication is required.</span> | أصبح حساب المستدعي غير قابل للاستخدام (بسبب قفله مثلًا)، مع بقاء بيانات الاعتماد مقبولة. |
| <span class="ci-msg">The request could not be completed. The error has been logged.</span> | خطأ غير متوقع في الخادم؛ لا تتوفّر التفاصيل إلا في سجل الخادم. |

**كيفية تسجيل الأخطاء واحتسابها.** تنشأ هذه الأخطاء عن الطلب (مشروع أو مستند أو كيان غير معروف، أو عدم توفّر حق الوصول،
أو وسيطات غير صالحة أو مفقودة). يسجّلها الخادم في سطر واحد بمستوى **معلومات** دون تتبّع مكدس الاستدعاءات، لذلك لا يؤدي طلب العميل
لمستند غير موجود إلى ملء صفحة [السجلات](../administration/logs) أو تصدير السجلات أو التنبيهات أو عدّادات الأخطاء
بالأخطاء. وتحتسبها [تحليلات MCP](../user-guide/mcp-analytics) استدعاءاتٍ فاشلة بالحالة التي يستخدمها HTTP API للخطأ نفسه
(400 أو 401 أو 403 أو 404 أو 409). تُسجَّل أخطاء الخادم غير المتوقعة فقط بمستوى **خطأ** مع تتبّع مكدس الاستدعاءات؛ وتُحتسَب بالحالة 500، ويتلقى
العميل الرسالة العامة <span class="ci-msg">The request could not be completed. The error has been logged.</span>

عند إلغاء استدعاء (بإرسال العميل `notifications/cancelled` أو إغلاق الاتصال)، يتوقف العمل على الخادم ويُسجَّل الاستدعاء
في التحليلات على أنه ملغى.

## التغييرات مقارنة بالنموذج الأولي {#changes-from-the-prototype}

يستخدم الوكلاء والموجّهات المكتوبة لخادم stdio المكتوب يدويًا في النموذج الأولي (قبل الإصدار 1) أسماء أخرى:

| النموذج الأولي | الحالي |
|---|---|
| `trace_relations` (`entityId`؛ علاقات مرشحة مباشرة وموثَّقة) | `get_entity_relationships` (علاقات مباشرة مع درجة اليقين والأدلة) أو `trace_dependencies` (متعدد المستويات) |
| `get_index_statistics` | `get_project_information` (الإحصاءات) و`get_indexing_status` (التشغيلات، والتضمينات المعلّقة، والمشكلات) |
| `allProjects=true` في `search_knowledge` | احذف `projectIds`: يُجرى البحث في كل مشروع قابل للقراءة |
| `projectId` في `search_knowledge` / `find_entities`، مع إضافة المشاريع المرتبطة تلقائيًا | `projectIds` (مصفوفة)؛ ولا تُضمَّن المشاريع المرتبطة إلا مع `includeLinkedProjects=true` |
| `includeCandidates` في `analyze_impact` / `get_impact_diagram` | `includeInferred` |
| `entityId` (`<project>:table:<name>`) | `entity`: مفتاح (`table:sales.orders`) أو اسم؛ قيّد المشاريع باستخدام `projectIds` |
| `limit` | `pageSize` + `page` (البحث و`find_entities`)، و`maxNodes` (أدوات الرسم البياني)، و`limit` (`get_entity_relationships`) |
| `get_document` مع `id` / `full` | `documentId` أو `projectId` + `path`، مع `startLine` / `endLine` / `maxLines` |
| الأخطاء على هيئة `{ "error": … }` مع `isError: false` | الأخطاء على هيئة نتائج أدوات مع `isError: true` |

## صفحات ذات صلة {#related-pages}

- [MCP](./index.md) و[ربط وكيل برمجة](./connect-a-client.md).
- [MCP عن بُعد عبر HTTP](./remote-mcp.md): المصادقة والحدود وأخطاء HTTP.
- [المفاهيم](../getting-started/concepts.md): المشاريع والمصادر والكيانات والعلاقات.
- [HTTP API](../http-api/index.md): المعرفة نفسها عبر REST.

---
title: MCP
description: كيف يزوّد ContextIndex وكلاء البرمجة بمعرفة المشروع عبر Model Context Protocol، محليًا عبر stdio أو عن بُعد عبر Streamable HTTP، مع أدوات مدمجة للقراءة فقط.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

ContextIndex هو **خادم MCP**. يتصل به وكيل برمجة (Claude Code أو Codex CLI أو GitHub Copilot في VS Code أو Cursor أو أي عميل MCP آخر) ويستدعي أدواته بدلًا من قراءة آلاف الملفات: البحث الهجين مع الاستشهاد بأرقام الأسطر، والمستندات الكاملة، وجداول قواعد البيانات، وعلاقات الكيانات، وتتبّع التبعيات، وتحليل الأثر، والبنية، وهيكل المشروع.

تُتاح الأدوات المدمجة نفسها (المسرودة في [مرجع الأدوات](./tools.md)) عبر طريقتي نقل. وهي **للقراءة فقط**: لا يمكن لأي أداة مدمجة تغيير ملف مصدر أو توثيق أو سجل Git أو الفهرس أو إعدادات ContextIndex. أما أدوات المكوّنات الإضافية التي تغيّر البيانات فلا تُتاح إلا على `/mcp`، بعد أن يفعّلها مسؤول ومع النطاق `mcp:write`؛ راجع [أدوات المكوّنات الإضافية](./tools.md#plugin-tools).

## محلي أم عن بُعد {#local-or-remote}

| | محلي (stdio) | عن بُعد (Streamable HTTP) |
|---|---|---|
| طريقة التشغيل | يشغّل الوكيل `contextindex mcp`، وهو أمر من أوامر [CLI](../cli/mcp.md)، عمليةً فرعية ويتواصل معه عبر stdin وstdout | يتصل الوكيل بالعنوان `http(s)://<host>/mcp` على مضيف ويب ContextIndex قيد التشغيل |
| المكان | على الجهاز الذي يعمل عليه الوكيل، بجوار الفهرس (دليل البيانات) | أي جهاز يمكنه الوصول إلى الخادم |
| المصادقة | لا توجد: كل من يمكنه قراءة دليل البيانات يمكنه قراءة جميع المشاريع فيه | [مفتاح API](./remote-mcp.md#api-keys) أو [رمز وصول OAuth](./remote-mcp.md#oauth) لمستخدم |
| ما يمكنه الاطلاع عليه | كل مشروع مفعَّل في الفهرس المحلي | المشاريع المفعَّلة التي يُسمح للمستخدم بقراءتها (يمكن تقييد مفتاح API بمشاريع محددة أيضًا) |
| قاعدة البيانات | يفتح الفهرس للقراءة فقط؛ ولا ينشئ قاعدة بيانات أو يرقّيها أو يغيّرها مطلقًا | اتصال مضيف الويب نفسه |
| حد معدل الطلبات | لا يوجد | دلو الرموز (token bucket) لكل مفتاح API أو مستخدم أو عنوان (`RemoteMcp:RequestsPerMinute`، والقيمة الافتراضية 240) |
| التحليلات | تُسجَّل استدعاءات الأدوات باستخدام طريقة النقل `stdio` والمستدعي `local` | تُسجَّل استدعاءات الأدوات باستخدام طريقة النقل `http` والمستخدم أو معرّف مفتاح API أو معرّف عميل OAuth |
| الاستخدام المعتاد | جهاز المطوّر الشخصي المثبَّت عليه ContextIndex محليًا | خادم فريق (الوضع المركزي) أو حاوية |

توفّر طريقتا النقل الأدوات نفسها بالوسيطات والنتائج نفسها؛ وينطبق [مرجع الأدوات](./tools.md) على كلتيهما. ويمكن استخدامهما في الوقت نفسه: يمكن لعدة وكلاء تشغيل خوادم stdio خاصة بهم بينما يوفّر مضيف الويب نقطة النهاية `/mcp`.

:::tip[أيهما أستخدم؟]

إذا كان ContextIndex يعمل على حاسوبك الشخصي، فاستخدم **محلي (stdio)**: لا مفتاح ولا شبكة، ولا شيء يلزم إعداده سوى الأمر. وإذا كان ContextIndex يعمل على خادم أو في Docker أو لفريق، فاستخدم **عن بُعد (HTTP)** مع مفتاح API، أو OAuth إذا كان العميل يدعمه.
تتضمّن صفحة [ربط وكيل برمجة](./connect-a-client.md) إعدادات جاهزة لكل عميل.

:::

## ما يخبر به الخادم الوكيل {#what-the-server-tells-the-agent}

عندما يتصل عميل (`initialize`)، يقدّم ContextIndex ما يلي:

| الحقل | القيمة |
|---|---|
| `serverInfo.name` | `contextindex` |
| `serverInfo.version` | إصدار المنتج، وهو نفسه الذي يعرضه `contextindex --version` وواجهة الويب (مثل `0.9.0-beta.1`) |
| `capabilities` | `tools` و`prompts` و`resources` و`logging`: الموجّه `cite_sources` وقالب موارد المقاطع المستشهد بها، راجع [الموجّه والموارد](./tools.md#prompt-and-resources). |
| `instructions` | تعليمات الخادم أدناه. يضيفها معظم الوكلاء إلى موجّه النظام لديهم. |

تعليمات الخادم حرفيًا (يرسلها الخادم بالإنجليزية):

> ContextIndex provides read-only, source-backed knowledge about indexed software projects (documentation, source code, database
> schemas and their relationships). For questions about ContextIndex itself (its dashboard, settings and features)
> call search_documentation first and do not guess a feature it does not describe. For the indexed projects
> start with search_knowledge; open full text with get_document; use get_table_details,
> get_entity_relationships, trace_dependencies and analyze_impact for structural questions. For sub-projects, solutions, workspaces,
> modules, layers and how a project is organized call get_project_structure (get_project_information lists source folders, not
> sub-projects). For one value of a large JSON file call get_json_value with its JSON Pointer (e.g. /cases/12/result) instead of
> reading the whole document. Cite numbered sources in evidence order. Use the supplied clickable file:line Markdown links, preferring
> the local file when available, then the indexed dashboard. Relationship certainty: verified (proven by a parser/compiler),
> documented (stated in documentation), inferred (potential; only when includeInferred=true).

تحمل كل أداة مدمجة تعليقات MCP التوضيحية `readOnlyHint: true` و`destructiveHint: false` و`idempotentHint: true` و`openWorldHint: false`. لذلك يمكن للعملاء الذين يطلبون تأكيدًا قبل تشغيل أدوات «الكتابة» السماح بتشغيل هذه الأدوات دون طلب تأكيد.

### إصدارات البروتوكول وتفاصيل النقل {#protocol-versions}

يمكن للعملاء الذين يستخدمون `initialize` فتح جلسة HTTP لمجلدات مساحة العمل. بدءًا من إصدار البروتوكول 2026-07-28 يعمل HTTP من دون جلسة. [روابط المصادر في مساعدات البرمجة](./clickable-citations.md)

- يجب أن يقبل الطلب كلًا من `application/json` و`text/event-stream`، وإلا كانت الاستجابة `406 Not Acceptable`؛
- تحمل الاستجابات `Cache-Control: no-store` (وللتدفّق: `no-cache,no-store`).

## ما لا يفعله مطلقًا {#what-it-never-does}

- **لا كتابة عبر الأدوات المدمجة.** لا تعدّل أي أداة مدمجة ملفات المصادر أو التوثيق أو سجل Git أو الفهرس أو الإعدادات أو المستخدمين أو المفاتيح؛ ولا يمكن تغيير البيانات إلا عبر [أدوات المكوّنات الإضافية](./tools.md#plugin-tools) المفعَّلة مع النطاق `mcp:write`. ولا تتاح الفهرسة وإعداد المشروع والإدارة إلا عبر واجهة الويب وHTTP API (باستخدام جلسة متصفح) وCLI.
- **لا شيء خارج الفهرس.** تعيد الأدوات ما جرت فهرسته. ولا تفتح ملفات عشوائية أو تشغّل أوامر أو تتصل بالشبكة.
- **لا محادثة ولا نماذج.** لا يتيح MCP محادثة الذكاء الاصطناعي أو إدارة النماذج.
- **لا أسرار.** لا تحتوي النتائج مطلقًا على مفاتيح API أو رموز وصول أو سلاسل اتصال. لا تظهر مسارات مجلدات المصادر على الخادم إلا للمستدعين الذين يُسمح لهم بإدارة المشروع؛ ولا تظهر مطلقًا لمفاتيح API أو رموز OAuth أو خادم stdio المحلي.
- **لا معلومات عن المشاريع الأخرى.** تقتصر النتائج على المشاريع التي يُسمح للمستدعي بقراءتها. ويُبلَّغ عن المشروع الذي لا يستطيع المستدعي قراءته بالطريقة نفسها تمامًا التي يُبلَّغ بها عن مشروع غير موجود: <span class="ci-msg">Project '…' was not found or you do not have access
  to it.</span>
- **لا تخزين للوسيطات.** تسجّل تحليلات MCP اسم الأداة والمدة والنتيجة والأحجام، ولا تسجّل الوسيطات أو النتائج المعادة مطلقًا.
- **لا يغيّر الخادم المحلي قاعدة بيانات مطلقًا.** يرفض `contextindex mcp` بدء التشغيل إذا كانت قاعدة البيانات مفقودة أو أقدم من البرنامج؛ راجع [contextindex mcp](../cli/mcp.md).

## درجة اليقين والمعرفة المحلية بإيجاز {#certainty}

يحمل كل كيان وعلاقة في النتيجة **درجة يقين**:

| درجة اليقين | المعنى | مشمول افتراضيًا |
|---|---|---|
| `verified` | أثبته محلّل أو مُصرِّف استنادًا إلى عنصر مصدري (قيد DDL أو رمز C# محلول أو ملف بيان بناء) | نعم |
| `documented` | مذكور صراحةً في التوثيق (جداول منظَّمة أو مخططات أو بيانات وصفية في بداية الملف أو روابط) | نعم |
| `inferred` | مستنتَج باستخدام قواعد استدلالية (تطابق الأسماء أو الإشارات في النص أو اصطلاحات التسمية): علاقة محتملة فقط | لا: مرّر `includeInferred=true` أو `minimumCertainty=inferred` |
| `unknown` | تعذّر تحديد الهدف (مرجع غير محلول أو ملتبس) | لا: يُبلَّغ عنه ضمن المراجع غير المحلولة |

توضّح الأدلة أيضًا مصدر المعلومة: `scope` (نسخة عمل `local` أو مصدر `approved`)، و`branch` و`commit` في Git، و`uncommitted` للملفات التي تتضمّن تغييرات محلية. ويمرّر الوكلاء الذين يجب أن يعتمدوا على معرفة خضعت للمراجعة `approvedOnly=true` و/أو `committedOnly=true`. ويشرح [مرجع الأدوات](./tools.md#common-filters) عوامل التصفية هذه.

## حالات الاستخدام {#use-cases}

- **قبل تغيير جدول:** «ما التطبيقات والخدمات والجداول والمشغّلات التي قد تتأثر إذا غيّرت جدول Orders؟»
  يستدعي الوكيل `analyze_impact` ويحصل على إجابة مجمَّعة تتضمّن مسارات التبعيات ودرجة اليقين واستشهادات بالملفات والأسطر.
- **التعرّف على المشروع:** «كيف يُنظَّم هذا المستودع، وما الذي يعتمد على وحدة الفوترة؟» ← `get_project_structure`،
  `get_architecture_map`، `trace_dependencies`.
- **إجابات تستند إلى المصادر:** يبحث الوكيل باستخدام `search_knowledge`، ويفتح الأسطر المستشهَد بها باستخدام `get_document` ويقتبسها بدلًا من التخمين.
- **عدة مستودعات:** يضمّ مثيل واحد من ContextIndex مشاريع كثيرة، لكل منها قاعدة بيانات خاصة؛ ويبحث `search_knowledge` فيها جميعًا دفعة واحدة ويذكر المشروع الذي جاءت منه كل نتيجة.

## صفحات ذات صلة {#related-pages}

- [ربط وكيل برمجة](./connect-a-client.md): إعدادات كل عميل.
- [MCP عن بُعد عبر HTTP](./remote-mcp.md): مفاتيح API وOAuth والحدود والأخطاء.
- [مرجع الأدوات](./tools.md): كل أداة ووسيطة وحقل نتيجة.
- [contextindex mcp](../cli/mcp.md): خادم stdio المحلي.
- [تحليلات MCP](../user-guide/mcp-analytics.mdx): من يستدعي أي أداة، وعدد مرات الاستدعاء وسرعته.

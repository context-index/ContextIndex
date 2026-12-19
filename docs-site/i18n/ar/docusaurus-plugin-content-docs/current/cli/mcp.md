---
title: "contextindex mcp"
description: "خادم MCP المحلي للقراءة فقط عبر stdio: وظائفه ومتطلباته، وكيف يبدأه وكيل برمجة، ومعاني رسائله."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

يشغّل `contextindex mcp` **خادم MCP المحلي**: فهو يتواصل ببروتوكول Model Context Protocol عبر **stdin وstdout**، ليتمكن وكيل برمجة
(Claude Code وCodex CLI وVS Code وCursor وغيرها) من تشغيله عمليةً فرعية وطرح أسئلة على الفهرس المحلي. وهو يوفّر
مجموعة الأدوات نفسها التي توفّرها نقطة النهاية عن بُعد `/mcp` في تطبيق الويب، دون اتصال بالشبكة أو مفتاح API أو تسجيل دخول.

```text
contextindex mcp [--data <data-directory>]
```

ليس لهذا الأمر خيارات خاصة به. وعادةً لا تشغّله بنفسك في طرفية؛ إذ يبدأ الوكيل تشغيله ويتواصل معه.

## ما يفعله {#what-it-does}

| الجانب | السلوك |
|---|---|
| آلية النقل | stdio. **لا ينقل stdout سوى البروتوكول**؛ ويُوجَّه كل سطر سجل إلى stderr. |
| اسم الخادم | `contextindex`، مع إصدار المنتج (وهو نفسه الذي يعرضه `contextindex --version`). |
| الأدوات | الأدوات المدمجة المخصّصة للقراءة فقط في [مرجع الأدوات](../mcp/tools.md): `search_documentation` و`search_knowledge` و`get_document` و`get_json_value` و`get_document_hierarchy` و`get_table_details` و`find_entities` و`get_entity_relationships` و`trace_dependencies` و`analyze_impact` و`get_impact_diagram` و`get_project_structure` و`get_project_information` و`get_indexing_status` و`get_architecture_map` و`get_file_dependencies` و`get_cross_project_map` و`get_token_usage_summary` و`get_build_state` و`list_ui_contributions` و`list_plugin_data` و`export_plugin_data`. تحمل كل أداة مدمجة توصيفات تشير إلى أنها للقراءة فقط، ولا تتلف البيانات، وتعطي الأثر نفسه عند تكرار استدعائها، وتعمل ضمن نطاق مغلق. وتُضاف أدوات القراءة فقط من المكوّنات الإضافية المفعَّلة؛ أما أدوات المكوّنات الإضافية التي تغيّر البيانات فلا تُتاح عبر stdio أبدًا. |
| الموجّه والموارد | الموجّه `cite_sources` وقالب موارد المقاطع المستشهد بها (`contextindex://project/{projectId}/file/{+path}`)؛ راجع [الموجّه والموارد](../mcp/tools.md#prompt-and-resources). |
| الوصول | **قارئ محلي**: يمكنه قراءة كل مشروع في الفهرس. لا تسري أذونات المشاريع الخاصة بحسابات المستخدمين، لأن من يستطيع بدء العملية يمكنه قراءة دليل البيانات على أي حال. |
| قاعدة البيانات | تُفتح **للقراءة فقط فيما يخص المخطط**: فلا ينشئ الخادم قاعدة بيانات أو يرقّيها أو يطبّق ترحيلات عليها مطلقًا. |
| الفهرسة | لا شيء. يجيب الخادم من الفهرس الموجود. حافظ على تحديث الفهرس باستخدام الجداول الزمنية في تطبيق الويب أو [`contextindex index`](./index-command.md). |
| مدة التشغيل | حتى يُغلق العميل stdin أو يوقف العملية. |

يرسل الخادم أيضًا **تعليمات** إلى العميل عند بدء التشغيل، لتوجيه الوكيل إلى نقطة البداية:

> يوفّر ContextIndex معرفة للقراءة فقط مستندة إلى المصادر عن مشاريع البرمجيات المفهرسة (التوثيق والكود المصدري ومخططات قواعد
> البيانات والعلاقات بينها). للأسئلة المتعلقة بـContextIndex نفسه (لوحة التحكم فيه
> وإعداداته وميزاته) استدعِ search_documentation أولًا، ولا تخمّن ميزة لا يصفها.
> وللمشاريع المفهرسة ابدأ باستخدام search_knowledge؛ وافتح النص الكامل باستخدام get_document؛ واستخدم get_table_details
> وget_entity_relationships وtrace_dependencies وanalyze_impact للأسئلة المتعلقة بالبنية. للاستعلام عن المشاريع الفرعية والحلول ومساحات العمل
> والوحدات والطبقات وكيفية تنظيم المشروع، استدعِ get_project_structure (تسرد get_project_information مجلدات المصادر، وليس
> المشاريع الفرعية). وللحصول على قيمة واحدة من ملف JSON كبير، استدعِ get_json_value مع مؤشر JSON Pointer للقيمة (مثل /cases/12/result) بدلًا من
> قراءة المستند كله. استشهد بمصادر مرقّمة وفق ترتيب الأدلة. واستخدم روابط Markdown القابلة للنقر بصيغة file:line المرفقة، مع تفضيل
> الملف المحلي عند توفّره، ثم لوحة المعلومات المفهرسة. درجة اليقين في العلاقة: متحقَّق منه (أثبتها محلّل نحوي أو مصرّف)،
> موثَّق (وردت في التوثيق)، مستنتَج (محتملة؛ فقط عند includeInferred=true).

## المتطلبات {#requirements}

- دليل بيانات **مهيّأ**: سبق تشغيل تطبيق الويب عليه مرة واحدة (إعداد التشغيل الأول)، أو أنشأ `contextindex migrate`
  قاعدة البيانات. يتوقف الخادم إذا كان المجلد فارغًا (انظر [الرسائل](#messages)).
- **دليل البيانات وقاعدة البيانات نفسهما** اللذان يستخدمهما التثبيت الذي يُجري الفهرسة: تنطبق [قواعد إعداد](./index.md#configuration)
  CLI. تحدّد بيئة الوكيل المجلد الذي يستخدمه الخادم، لذا اضبط `ContextIndex__DataDirectory` في إعداد العميل
  إذا لم يكن الفهرس في المجلد الافتراضي لذلك المستخدم.
- **إصدار المخطط نفسه**: يرفض `mcp` من إصدار أحدث من ContextIndex قاعدة بيانات أقدم حتى يرقّيها تطبيق الويب أو `contextindex migrate`،
  ويرفض كل إصدار قاعدة بيانات أنشأها إصدار أحدث منه.
- للبحث الدلالي والهجين، يجب تثبيت نموذج التضمين الذي تستخدمه المشاريع في دليل البيانات؛ وإلا فسيعود البحث
  إلى الكلمات المفتاحية ويذكر ذلك في تحذيراته.

## إعداد العميل {#client-configuration}

الصيغة المعتادة، باستخدام `command` و`args`:

```json
{
  "mcpServers": {
    "contextindex": {
      "command": "contextindex",
      "args": ["mcp"],
      "env": { "ContextIndex__DataDirectory": "/path/to/data" }
    }
  }
}
```

- عند استخدام أرشيف إصدار، استخدم المسار الكامل لـ`cli/contextindex` (على Windows: `cli\\contextindex.exe` في JSON)، ما لم يكن المجلد ضمن
  `PATH`. احذف `env` عندما يكون دليل البيانات الافتراضي هو المطلوب.
- من نسخة الكود المصدري: `"command": "dotnet"` و`"args": ["run", "--project", "<repo>/src/ContextIndex.Cli", "--", "mcp"]`. يؤدي بدء
  التشغيل الأول إلى بناء المشروع، وقد يستغرق ذلك وقتًا أطول من مهلة انتظار العميل؛ لذا ابنِ المشروع مسبقًا مرة واحدة، أو انشر CLI.
- عند استخدام [أداة .NET](./index.md#net-tool)، يصبح `contextindex` ضمن `PATH` بعد تنفيذ `dotnet tool install -g`؛ واحرص على أن يكون إصداره مطابقًا
  لإصدار تطبيق الويب (فالأداة الأقدم أو الأحدث ترفض قاعدة بيانات ذات إصدار مخطط مختلف).
- Claude Code: `claude mcp add contextindex -- contextindex mcp`.
- Codex CLI: `codex mcp add contextindex --env ContextIndex__DataDirectory=<data directory> -- contextindex mcp`، أو جدول
  `[mcp_servers.contextindex]` في `~/.codex/config.toml`؛ ينتظر Codex مدة 10 ثوانٍ لبدء تشغيل الخادم
  (يمكنك زيادتها باستخدام `startup_timeout_sec`).

تجد المقاطع الدقيقة لكل عميل (Claude Code وCodex CLI وVS Code وGitHub Copilot وCursor وغيرها)، لكل من stdio وHTTP،
في صفحة [ربط وكيل برمجة](../mcp/connect-a-client.md).

## تجربته يدويًا {#trying-it-by-hand}

ينتظر الخادم رسائل JSON-RPC على stdin. للتحقق من بدء تشغيله، شغّله في طرفية: لن يطبع شيئًا على stdout حتى
يرسل العميل `initialize`، وينتهي عند إغلاق stdin (بالضغط على Ctrl+Z ثم Enter على Windows، أو Ctrl+D على Linux وmacOS) أو الضغط على Ctrl+C.
لإجراء اختبارات فعلية، استخدم عميل MCP أو MCP Inspector مع الأمر `contextindex` والوسيطة `mcp`.

## الرسائل {#messages}

| الرسالة (stderr) | السبب | الحل |
|---|---|---|
| <span class="ci-msg">error: ContextIndex is not initialized in this data directory/database. Start the web host once or run 'contextindex migrate'; the stdio MCP server never creates or changes a database.</span> | دليل البيانات (أو قاعدة البيانات المحدّدة في الإعدادات) فارغ. غالبًا ما يبدأ العميل تشغيل الخادم بمستخدم مختلف أو بدليل بيانات مختلف عن الذي يستخدمه تطبيق الويب. | افحص المجلد باستخدام `contextindex info` في البيئة نفسها؛ واضبط `ContextIndex__DataDirectory` في إعداد العميل. في التثبيت الجديد، شغّل تطبيق الويب مرة واحدة أو نفّذ `contextindex migrate`. |
| <span class="ci-msg">error: The database schema is older than this ContextIndex version (&lt;version&gt;; pending migrations: &lt;list&gt;). The stdio MCP server never upgrades databases: start the web host or run 'contextindex migrate'.</span> | جرى تحديث CLI قبل قاعدة البيانات. | شغّل تطبيق الويب الجديد، أو نفّذ [`contextindex migrate`](./migrate.md). |
| <span class="ci-msg">error: The management database was upgraded by a newer ContextIndex version: …</span> | إصدار CLI أقدم من قاعدة البيانات. | استخدم CLI من الإصدار المثبّت (حدّث المسار في إعداد العميل). |

تؤدي الرسائل الثلاث كلها إلى إنهاء العملية برمز الخروج `2`؛ وعادةً ما يُبلغ العميل بأن الخادم أُغلق أو تعذّر بدء تشغيله، ويعرض
أسطر stderr في سجل MCP لديه.

:::tip[لا يرى الوكيل أي مشاريع]

لا يقرأ الخادم سوى المشاريع الموجودة في دليل البيانات وقاعدة البيانات **اللذين يستخدمهما هو**. إذا لم تُرجِع `get_project_information` أي مشاريع، فإن الخادم
يعمل بدليل بيانات مختلف عن الذي يستخدمه تطبيق الويب: قارن قيمتَي `dataDirectory` و`database` اللتين يعرضهما `contextindex info`، عند تشغيله في
بيئة العميل نفسها، بما يظهر في *الإدارة ← قاعدة البيانات* في تطبيق الويب.

:::

## صفحات ذات صلة {#related-pages}

- [MCP](../mcp/index.md): مقارنة بين MCP المحلي وMCP عن بُعد.
- [ربط وكيل برمجة](../mcp/connect-a-client.md) و[مرجع الأدوات](../mcp/tools.md).
- [MCP عن بُعد عبر HTTP](../mcp/remote-mcp.md): نقطة النهاية `/mcp` في تطبيق الويب.
- [مرجع CLI](./index.md): الإعداد ودليل البيانات ورموز الخروج.

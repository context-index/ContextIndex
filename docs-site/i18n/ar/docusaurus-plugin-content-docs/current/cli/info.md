---
title: "contextindex info وversion"
description: "المعلومات التي يعرضها contextindex info عن التثبيت، والصيغتان لأمر عرض الإصدار."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

## info {#info}

يعرض `contextindex info` معلومات التثبيت الذي يراه استدعاء CLI هذا، بصيغة JSON على stdout. وهو أول أمر عليك تشغيله عندما تبدو معلومات CLI وخادم MCP وتطبيق الويب غير متطابقة؛ إذ يوضّح دليل البيانات وقاعدة البيانات اللذين يستخدمهما CLI فعليًا.

```text
contextindex info [--json] [--data <data-directory>]
```

JSON هي الصيغة الوحيدة؛ ويمكنك تمرير `--json` لتحديد ذلك صراحةً (تستمر البرامج النصية التي تمرّره في العمل). جميع أسماء الخصائص بصيغة camelCase.

```json
{
  "version": "0.9.0-dev+4be403cf29bb",
  "channel": "dev",
  "commit": "4be403cf29bb1f767a1f6c7edcdb452a9f5295aa",
  "buildTime": "2026-11-22T20:41:12Z",
  "buildTimeApproximate": true,
  "runtime": ".NET 11.0.0",
  "runtimeIdentifier": "linux-x64",
  "pluginApi": 1,
  "dataDirectory": "/home/ada/.local/share/contextindex",
  "database": "Sqlite",
  "databaseSource": "default",
  "connection": "Data Source=/home/ada/.local/share/contextindex/contextindex.db;Foreign Keys=True",
  "projects": 1,
  "models": [
    { "id": "multilingual-e5-small", "displayName": "multilingual-e5-small (int8, 384 dimensions)", "installed": true },
    { "id": "multilingual-e5-small-fp16", "displayName": "multilingual-e5-small (fp16, 384 dimensions, GPU)", "installed": false }
  ]
}
```

(قائمة `models` مختصرة هنا؛ وهي تتضمن عنصرًا واحدًا لكل نموذج في الكتالوج.)

| الحقل | المعنى |
|---|---|
| `version` | إصدار المنتج، مكتوبًا كما هو (لم تعد علامة `+` في إصدار التطوير تُكتب بصيغة الإفلات `\u002B`). |
| `channel` | `stable` أو `prerelease` أو `dev` (بناء للتطوير). |
| `commit` | إيداع Git الذي أُنشئ البناء منه. |
| `buildTime` | وقت إنشاء البناء (UTC، بصيغة ISO 8601). |
| `buildTimeApproximate` | تكون قيمته `true` عندما لا يسجّل البناء وقتًا وتكون قيمة `buildTime` هي وقت ملف التجميعة (في أبنية التطوير)؛ وعندئذٍ يعرض `contextindex version` العبارة `(file time)`. |
| `runtime` | بيئة تشغيل .NET، مثل `.NET 11.0.0`. |
| `runtimeIdentifier` | معرّف بيئة التشغيل للبناء: `win-x64`، `linux-x64`، `linux-arm64`، `osx-arm64`، … |
| `pluginApi` | إصدار API المكوّنات الإضافية الذي يُتحقّق من توافق المكوّنات الإضافية معه. |
| `dataDirectory` | دليل البيانات المستخدَم (راجع [دليل البيانات](./index.md#the-data-directory)). |
| `database` | `Sqlite` أو `PostgreSql`. |
| `databaseSource` | مصدر الاختيار: `configuration` (متغيرات البيئة)، أو `database.json` (يحفظه إعداد التشغيل الأول أو صفحة *الإدارة ← قاعدة البيانات*)، أو `default` (SQLite في دليل البيانات). |
| `connection` | سلسلة الاتصال بقاعدة بيانات الإدارة، مع **حجب** كلمة المرور. |
| `projects` | عدد المشاريع. |
| `models` | كل نموذج تضمين في الكتالوج، مع `id` و`displayName` وما إذا كان `installed` في دليل البيانات هذا. |

الحقول من `buildTime` إلى `pluginApi` هي المعلومات التي يعرضها `contextindex version`، لذا يكفي `info` وحده لوصف التثبيت في تقرير عن خطأ. كانت هذه الحقول غائبة في الإصدارات السابقة، التي كانت تكتب `"Id"` إلى جانب `"installed"` وتكتب علامة `+` في الإصدار بصيغة الإفلات.

يحتاج `info` إلى قاعدة بيانات يمكنه فتحها؛ فإذا كان مخططها قديمًا توقف وعرض [رسالة المخطط](./index.md#schema-rules)، فاستخدم `contextindex migrate status` حينئذٍ.

:::tip[المقارنة مع تطبيق الويب]

شغّل `info` في البيئة نفسها التي تعمل فيها العملية التي تفحصها، مثلًا باستخدام المتغيرات الواردة في إعدادات عميل MCP، أو من داخل الحاوية (`docker compose exec contextindex contextindex info`). إذا اختلفت قيمة `dataDirectory` أو `connection` عما يظهر في *الإدارة ← قاعدة البيانات* في تطبيق الويب، فإن CLI أو خادم MCP يعمل على بيانات أخرى.

:::

## version {#version}

```text
contextindex version
contextindex --version
```

يعرض `contextindex version` ثلاثة أسطر:

```text
ContextIndex 0.9.0-dev+4be403cf29bb (dev, commit 4be403cf29bb, built 2026-11-22T20:41:12Z (file time))
Runtime: .NET 11.0.0 (win-x64)
Plugin API: 1
```

- السطر 1: الإصدار، والقناة، ومعرّف الإيداع المختصر، ووقت البناء. تعني `(file time)` أن وقت البناء هو وقت ملف التجميعة،
  لأن البناء لم يسجّل وقتًا (في أبنية التطوير).
- `Runtime`: بيئة تشغيل .NET ومعرّف بيئة التشغيل للبناء.
- `Plugin API`: إصدار API المكوّنات الإضافية الذي يُتحقّق من توافق المكوّنات الإضافية معه.

يعرض `contextindex --version` (دون أمر) **رقم الإصدار فقط**، لاستخدامه في البرامج النصية:

```text
0.9.0-dev+4be403cf29bb
```

لا تحتاج أيّ من الصيغتين إلى دليل بيانات أو قاعدة بيانات؛ وتنتهي كلتاهما برمز الخروج `0`. الإصدار موحّد في جميع أجزاء التثبيت:
يعرض تطبيق الويب وHTTP API وطريقتا النقل في MCP وCLI القيمة نفسها.

## صفحات ذات صلة {#related-pages}

- [مرجع CLI](./index.md): الإعدادات ودليل البيانات وقاعدة البيانات.
- [contextindex migrate](./migrate.md): حالة المخطط.
- [التحديثات](../administration/updates.mdx): الإصدارات الجديدة.

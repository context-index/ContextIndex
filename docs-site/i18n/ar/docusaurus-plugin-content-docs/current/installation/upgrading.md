---
title: "الترقية"
description: "ترقية ContextIndex إلى إصدار جديد: من التطبيق أو يدويًا، وسياسة ترحيل قواعد البيانات، والنسخ الاحتياطية، والإجراء لكل نوع من أنواع التثبيت، ونقل دور PostgreSQL في Docker، والتراجع، والترقيات المنقطعة، وكل رسائل الرفض."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

تستبدل الترقية **البرنامج** وتحتفظ **بالبيانات**. يُرقّي الإصدار الجديد مخطط قواعد البيانات عند الحاجة،
لكن لا يفعل ذلك أبدًا دون نسخة احتياطية: تُنسخ قواعد بيانات SQLite احتياطيًا ويُتحقَّق منها تلقائيًا، أما قواعد بيانات PostgreSQL فعليك نسخها احتياطيًا
أولًا. ولا يُحاوَل أبدًا خفض إصدار قاعدة البيانات، إذ يرفض الإصدار الأقدم قاعدة بيانات رقّاها إصدار أحدث.

## قبل كل ترقية {#before-every-upgrade}

1. **اقرأ ملاحظات الإصدار** (`CHANGELOG.md` في الأرشيف، أو **ملاحظات الإصدار** في قائمة التنقل بالواجهة) لمعرفة الخطوات اليدوية.
2. **اطّلع على ما سيتغيّر:** باستخدام CLI من الإصدار **الجديد**،

   ```bash
   contextindex migrate status
   ```

   ```text
   ContextIndex <version>
   Management database (Sqlite): upgrade required
     applied migrations: <n>, latest known: <migration>
     pending: <migration>, <migration>
   ```

   تكون الحالة إحدى القيم `up to date` أو `upgrade required` أو `new (not initialized)` أو `NEWER than this version` (وفي الحالة الأخيرة يكون رمز الخروج
   2: أي إن قاعدة البيانات تخص إصدارًا أحدث). عندما تكون قاعدة بيانات الإدارة محدَّثة، يسرد الأمر أيضًا قواعد بيانات
   المشاريع التي تستخدم إصدارًا قديمًا من مخطط المعرفة.
3. **أنشئ نسخة احتياطية**: استخدم `contextindex backup` لقواعد بيانات SQLite؛ و`pg_dump` لقواعد بيانات PostgreSQL. راجع [النسخ الاحتياطي والاستعادة](./backup-and-restore).

## سياسة ترحيل قواعد البيانات {#the-migration-policy}

لا تُغيّر المخطط إلا عمليتان: **مضيف الويب** عند بدء تشغيله، و`contextindex migrate`. ترفض جميع الأوامر الأخرى، وخادم MCP
المحلي، العمل على قاعدة بيانات ذات مخطط قديم.

| العملية | قاعدة بيانات جديدة وفارغة | قاعدة بيانات موجودة بمخطط أقدم | قاعدة بيانات لإصدار أحدث |
|---|---|---|---|
| مضيف الويب، `AutomaticUpgrade=Safe` (الإعداد الافتراضي) | تُنشأ | SQLite: تُرقّى بعد إنشاء نسخة احتياطية والتحقُّق منها. PostgreSQL: **تُرفض** مع عرض التعليمات | تُرفض |
| مضيف الويب، `AutomaticUpgrade=Always` | تُنشأ | تُرقّى؛ PostgreSQL دون نسخة احتياطية ينشئها ContextIndex (على مسؤوليتك، ويُسجَّل ذلك) | تُرفض |
| مضيف الويب، `AutomaticUpgrade=Never` | تُرفض (شغّل `migrate`) | تُرفض (شغّل `migrate`) | تُرفض |
| `contextindex migrate` | تُنشأ | SQLite: تُرقّى بعد إنشاء نسخة احتياطية والتحقُّق منها (استخدم `--skip-backup` لتجاوز ذلك). PostgreSQL: يتطلب `--confirm-backup` | تُرفض |
| أوامر CLI الأخرى (`index`، `search`، `projects`، `setup-admin`، `models`، `info`، …) | تُنشأ | **تُرفض** | تُرفض |
| خادم MCP المحلي (`contextindex mcp`) | **تُرفض** | **تُرفض** | تُرفض |

المفتاح هو `ContextIndex:Database:Migrations:AutomaticUpgrade` (متغير البيئة
`ContextIndex__Database__Migrations__AutomaticUpgrade`). ويوجد مفتاحان آخران في القسم نفسه: `BackupDirectory` (قيمته الافتراضية
`<data>/backups`) و`LockTimeoutSeconds` (قيمته الافتراضية `120`، وهي مدة انتظار العملية بينما تُغيّر عملية أخرى المخطط).

**كيف تُنفَّذ الترقية:**

1. تُقرأ حالة المخطط. تؤدي عمليات الترحيل غير المعروفة لهذا الإصدار (التي كتبها إصدار أحدث) إلى إيقاف كل عملية.
2. يُحجز قفل (SQLite: ملف قفل `<database>.schema.lock`؛ PostgreSQL: قفل استشاري). وتنتظر العمليات الأخرى.
3. SQLite: تُكتب نسخة متسقة من قاعدة البيانات وحلقة المفاتيح و`database.json` في
   `<backups>/<timestamp>-pre-upgrade-<version>/`، أولًا باسم ينتهي بـ`.partial`، ثم يُغيَّر اسمها بعد التحقُّق منها (فحص سلامة البيانات وسجل
   الترحيل). **لا تُنفَّذ الترقية دون نسخة احتياطية متحقَّق منها**، بما في ذلك عند عدم كفاية المساحة المتاحة على القرص؛ وتوضح رسالة الخطأ مقدار المساحة
   المطلوبة.
4. يُزال قفل ترحيل تركته ترقية سابقة أُنهِيت عمليتها قسرًا.
5. تُطبَّق عمليات الترحيل، كل منها في معاملة مستقلة، ويُتحقَّق من النتيجة.

تتبع **قواعد بيانات المشاريع** القواعد نفسها عند فتحها: لا يُرقّي مخطط معرفة أقدم إلا مضيف الويب أو
`contextindex migrate` (ملفات SQLite بعد نسخها إلى `<data>/projects/backups/`، وقواعد بيانات PostgreSQL فقط باستخدام `--confirm-backup` أو
`AutomaticUpgrade=Always`)، كل قاعدة بيانات في معاملة واحدة. إذا كانت قاعدة بيانات مشروع تخص إصدارًا أحدث، يصبح ذلك المشروع وحده غير متاح؛ ولا تُعدَّل
قاعدة البيانات أبدًا.

### الإصدار 5 من مخطط المعرفة: العلاقات مع المشاريع المرتبطة {#knowledge-schema-version-5}

الإصدار 5 هو الإصدار الحالي من مخطط المعرفة. يُضيف العمود `target_project_id` إلى العلاقات في كل قاعدة بيانات مشروع (وفي جداول المعرفة
المشتركة في قاعدة بيانات الإدارة): فيستطيع المحلّل تسمية المشروع المرتبط الذي تشير إليه العلاقة (الإصدار 1.7 من واجهة المكوّنات الإضافية،
[المحلّلات](../developer-guide/analyzers#dropped-relations)). ويبقى العمود فارغًا في العلاقات الموجودة، ولا تتغير هذه العلاقات.

تُرقّى قواعد بيانات المشاريع على SQLite من دون نسخة احتياطية، وعلى PostgreSQL من دون `--confirm-backup`. أما قاعدة بيانات الإدارة
فتحصل على ترحيل (`KnowledgeSchemaV5`) تسري عليه [القواعد المعتادة](#the-migration-policy).

### الإصدار 4 من مخطط المعرفة: بحث أسرع في المشاريع الكبيرة {#knowledge-schema-version-4}

يُضيف الإصدار 4 من مخطط المعرفة إلى كل قاعدة بيانات مشروع (وإلى جداول المعرفة المشتركة في قاعدة
بيانات الإدارة) فهارسَ تحتاج إليها المشاريع الكبيرة لتسريع عمليات البحث:

- `ix_kn_entities_name_rank` (في SQLite وPostgreSQL): تُطابق عمليات البحث عن الكيانات بالاسم (`find_entities`، والبحث عن الكيانات في
  واجهة API وسطر الأوامر CLI والمحادثة) المرشّحين وترتّبهم داخل الفهرس، ولا تقرأ إلا الكيانات التي تُرجعها. وفي مشروع يضم 900,000
  كيان، لم يعد البحث يقرأ كل الكيانات.
- `ix_kn_chunks_document_hash` (في SQLite): يعثر البحث الدلالي أو الهجين المقترن بعوامل تصفية المستندات (الأنواع، وبادئة المسار،
  والفرع) على المقاطع المستوفية للشروط دون قراءة نصوصها.
- `ix_kn_entities_name_trgm` (في PostgreSQL، حيث يمكن إنشاء الامتداد `pg_trgm`، وهو إحدى الوحدات الإضافية القياسية (contrib) في
  PostgreSQL): تستخدم عمليات البحث عن جزء من أسماء الكيانات فهرسًا للثلاثيات الحرفية (trigram). وإذا لم يتوفر الامتداد، أو لم تتوفر
  صلاحية إنشائه، تنجح الخطوة مع ذلك، وتمسح عمليات البحث بالاسم الأسماءَ كما في السابق.

لا تُضيف هذه الخطوة **سوى فهارس**، ولا تُغيّر أي بيانات: تُرقّى قواعد بيانات SQLite دون نسخة احتياطية، وتُرقّى قواعد بيانات المشاريع
من نوع PostgreSQL دون `--confirm-backup` (حتى مع الإعداد الافتراضي `AutomaticUpgrade=Safe`). تُبنى الفهارس مرة واحدة عندما يفتح الإصدار
الجديد قاعدة بيانات المشروع: بضع ثوانٍ في المشاريع الصغيرة، ونحو دقيقة في مشروع يضم 500,000 مقطع. وإلى أن تُرقّى قاعدة
البيانات (ولا يُرقّي خادم MCP العامل عبر stdio قواعد البيانات أبدًا)، تعمل عمليات البحث كما في السابق، لكن بسرعة أقل.

### الإصدار 3 من مخطط المعرفة: إحصاءات أسرع للمشاريع {#knowledge-schema-version-3}

يُضيف الإصدار 3 من مخطط المعرفة فهرسين إلى كل قاعدة بيانات مشروع (وإلى جداول المعرفة المشتركة في قاعدة
بيانات الإدارة)، فتُقرأ إحصاءات المشاريع (المستندات حسب النوع مع أحجامها، والعلاقات حسب درجة اليقين) من هذين الفهرسين بدلًا من صفوف
الجداول. وفي مشروع يضم مليون علاقة، لم تعد صفحة *الفهرسة* ولا صفحة النظرة العامة ولا قوائم المشاريع تنتظر هذه الأعداد عشرات الثواني.

- لا تُضيف هذه الخطوة **سوى فهارس**، ولا تُغيّر أي بيانات: تُرقّى قواعد بيانات SQLite دون نسخة احتياطية، وتُرقّى قواعد بيانات المشاريع من
  نوع PostgreSQL دون `--confirm-backup` (حتى مع الإعداد الافتراضي `AutomaticUpgrade=Safe`).
- يُبنى الفهرسان مرة واحدة عندما يفتح الإصدار الجديد قاعدة بيانات المشروع: بضع ثوانٍ في المشاريع الصغيرة، ونحو نصف دقيقة في مشروع يضم
  مليون علاقة. وفي أثناء ذلك تنتظر عمليات البحث والإحصاءات الخاصة بذلك المشروع.

### الإصدار 2 من مخطط المعرفة: البحث بالكلمات المفتاحية على PostgreSQL {#knowledge-schema-version-2}

يُغيّر الإصدار 2 من مخطط المعرفة قواعد بيانات المشاريع من نوع **PostgreSQL** فقط (وجداول المعرفة المشتركة في
قاعدة بيانات إدارة من نوع PostgreSQL): أصبح البحث بالكلمات المفتاحية فيها يُجزّئ النص إلى وحدات نصية (tokens) ويُرتّب النتائج تمامًا كما يفعل SQLite (وحدات FTS5 النصية وBM25)، راجع
[البحث بالكلمات المفتاحية على PostgreSQL](../administration/database#keyword-search-on-postgresql).

- يحتاج **PostgreSQL** إلى الترقية المعتادة مع التأكيد: أنشئ نسخة احتياطية، ثم شغّل `contextindex migrate --confirm-backup` (أو
  استخدم `AutomaticUpgrade=Always`)، كما هو موضح [أدناه](#postgresql-direct-installation-or-server). وحتى ذلك الحين، يرفض مضيف الويب قواعد البيانات
  الأقدم ويستمر الإصدار السابق في العمل.
- تقتصر الخطوة على **إضافة عمودين**، لذا فهي سريعة ولا تحتفظ بقفل لمدة طويلة. بعد ذلك، يملأ الخادم بيانات المقاطع الموجودة في
  الخلفية، بمعدل 1,000 مقطع لكل معاملة، ويبني الفهرس الجديد بالتزامن. يستمر البحث في العمل طوال الوقت: يواصل البحث بالكلمات المفتاحية استخدام
  العمود السابق حتى اكتمال تعبئة البيانات. وإذا انقطعت التعبئة، تُستأنف بالمقاطع التي لا تزال فارغة.
- تسجّل قواعد بيانات **SQLite** الإصدار 2 دون أي تغيير ودون إنشاء نسخة احتياطية.
- لا يلزم أي امتداد بخلاف pgvector.

### تغييرات المحلِّل: Tree-sitter {#tree-sitter-re-analysis}

تؤدي الترقية التي تتضمن إصدارًا جديدًا من محلِّل إلى إعادة تحليل ملفات ذلك المحلِّل عند التشغيل التالي للمشروع (إصدار المحلِّل
جزء من بصمة كل مستند)؛ ولا يلزم فعل أي شيء يدويًا، وتبقى مفاتيح الكيانات كما هي، لذا تستمر الروابط وعمليات البحث المحفوظة وعملاء MCP
في العمل.

- **Tree-sitter (الإصدار الأول):** تُحلَّل ملفات TypeScript وJavaScript وPython وJava وGo باستخدام أشجار البنية النحوية، وتُضاف استدعاءاتها
  إلى الرسم البياني ([المحلِّلات: Tree-sitter](../developer-guide/analyzers#tree-sitter)). يحلّل التشغيل التالي هذه الملفات مرة أخرى
  ويبني رسم الاستدعاءات البياني لكل مجلد مصدر؛ وتختفي الدوال المحلية التي أُدرجت خطأً على مستوى الملف. ولا يُعاد تحليل أي شيء
  آخر.
- **Tree-sitter لجميع اللغات** (المحلِّلان `tree-sitter` و`tree-sitter-calls` بالإصدار 1.1.0، والمحلِّل البنيوي `code` بالإصدار 1.1.0): تُحلَّل ملفات Rust
  وPHP وRuby وC وC++ وScala وبرامج shell النصية والبرامج النصية لمكوّنات Vue وSvelte باستخدام أشجار البنية النحوية أيضًا، وتُضاف
  لغتا Haskell (`.hs`) وJulia (`.jl`). يحلّل التشغيل التالي للمشروع كل ملف من ملفات الكود البرمجي مرة أخرى، بما في ذلك ملفات
  اللغات التي يظل تحليلها بنيويًا (Kotlin وSwift وPowerShell وLua و...: إصلاحات للأنواع العامة المتداخلة والتعليقات التوضيحية)؛ وتحتفظ ملفات الإعداد
  والتوثيق وC# وSQL وDart ببصمتها. تختفي التعريفات التي لم يُعثَر عليها إلا بسبب أخطاء أنماط الأسطر (داخل
  السلاسل النصية، والدوال المحلية)، وتظهر الأساليب التي أغفلتها الأنماط. تضيف المراجعة 5 من الإعدادات الافتراضية الامتدادين `.hs` و`.jl` إلى
  امتدادات ملفات الكود المخزَّنة مرة واحدة (ولا تُغيَّر مجددًا قائمة حفظها مسؤول باستخدام هذا الإصدار)، لذا يفهرس التشغيل التالي لمجلد الكود
  ملفات Haskell وJulia فيه أيضًا. يزداد حجم أرشيفات الإصدار المضغوطة بنحو 4 إلى 5 MB لكل منصة بسبب القواعد النحوية التسع الجديدة.
- **للاحتفاظ بالتحليل السابق**، اضبط `CONTEXTINDEX_TREE_SITTER=0` لمضيف الويب وCLI (وعندها يعيد التشغيل التالي تحليل هذه
  الملفات مرة أخرى، بنيويًا). يعرض المسار *الإدارة ← المكوّنات الإضافية ← اللغات المدعومة* مستوى التحليل المطبَّق
  ([المكوّنات الإضافية](../administration/plugins#supported-languages)).

## من التطبيق {#from-the-application}

يستطيع التثبيت المباشر (أرشيف إصدار مستخرَج يعمل خدمةً في Windows، أو خدمة systemd، أو خدمة launchd خلفية أو وكيل launchd، أو في وحدة التحكم) تثبيت إصدار
أحدث بنفسه: **الإدارة ← التحديثات**، ثم <span class="ci-ui" data-key="UpdInstButton">تثبيت التحديث</span>، ثم <span class="ci-ui" data-key="UpdInstRestart">إعادة التشغيل والتثبيت</span>
(أو `contextindex updates install <version>` و`contextindex updates install-restart`). ويتبع ذلك القواعد نفسها التي يتبعها الإجراء
اليدوي أدناه، لكن بصورة آلية:

| الخطوة اليدوية | التثبيت من التطبيق |
|---|---|
| التحقق من التنزيل | مقارنة SHA-256 بملف `SHA256SUMS.txt` وببصمة GitHub، ثم تشغيل تجريبي للبرنامجين الجديدين على هذا الجهاز. |
| التثبيت بجوار الإصدار القديم، لا فوقه أبدًا | يُستخرج إلى `<folder>.update-<version>` بجوار التثبيت (بنية الرابط في Linux وmacOS: `contextindex-<version>-<rid>` والرابط `current`). |
| النسخ الاحتياطي | ينشئ الإصدار الجديد نسخة احتياطية متحقَّقًا منها من SQLite قبل الترقية؛ أما PostgreSQL فيحتاج إلى `pg_dump` الخاص بك وإلى التأكيد <span class="ci-ui" data-key="UpdInstConfirmBackup">أنشأتُ نسخة احتياطية من كل قاعدة بيانات PostgreSQL (pg_dump)</span>. |
| الإيقاف، وتوجيه الخدمة إلى المجلد الجديد، والبدء | إعادة تشغيل واحدة: تُبدَّل المجلدات في وقت لا تعمل فيه أي عملية من ContextIndex (في Windows: مساعد PowerShell بعد انتهاء العملية)؛ ويبدأ مدير الخدمات (رمز الخروج 75) أو ContextIndex نفسه الإصدار الجديد. |
| الاحتفاظ بالمجلد القديم سبيلًا للرجوع | يُحتفظ به باسم `<folder>.previous-<version>`؛ مع **تراجع تلقائي** إذا لم يبدأ الإصدار الجديد، بما في ذلك قاعدة بيانات SQLite التي رقّاها. |

ما يحتاج إليه، وما لا يفعله أبدًا من تلقاء نفسه: يجب أن يتمكن حساب الخادم من إنشاء مجلدات وإعادة تسميتها بجوار التثبيت، ويجب أن يعيد
مدير الخدمات تشغيل العملية. تُبقي وحدة systemd المحصَّنة الافتراضية `/opt` للقراءة فقط، ولا تستطيع خدمة Windows ضمن `C:\Program Files`
الكتابة هناك، لذا تشرح الصفحة ما ينقص وتعرض الأوامر التي يمكن للمسؤول تشغيلها، أو الأوامر اليدوية أدناه. لا يغيّر ContextIndex الأذونات
أو الخدمات بنفسه أبدًا. التفاصيل، وكل حالة ورسالة: [التحديثات: تثبيت تحديث](../administration/updates#installing-an-update).

لا تُحدَّث الحاويات من التطبيق أبدًا: راجع [Docker](#docker) أدناه.

## حزم التثبيت (MSI وpkg وdeb وrpm) {#installer-packages}

ملفات البرنامج في أي تثبيت تم بحزمة تثبيت تتبع مدير الحزم. ولا يستبدلها المحدّث المدمج
في التطبيق: بل تعرض **الإدارة ← التحديثات** الأمر المطلوب ([التحديثات](../administration/updates)).

**1. انسخ احتياطيًّا.** لا تغيّر الحزمة دليل بيانات الخدمة أبدًا، لكن النسخة الاحتياطية هي طريق عودتك
([النسخ الاحتياطي والاستعادة](./backup-and-restore)).

**2. نزّل** حزمة الإصدار الجديد وتحقق منها ([التحقق من التنزيل](./verify-download)).

**3. ثبّتها** بالأمر نفسه المستخدم في التثبيت الأول:

```powershell
# Windows (elevated PowerShell)
msiexec /i contextindex-0.9.0-beta.4-win-x64.msi
```

```bash
# macOS
sudo installer -pkg contextindex-0.9.0-beta.4-osx-arm64.pkg -target /
# Debian, Ubuntu
sudo apt install ./contextindex-0.9.0-beta.4-linux-x64.deb
# Fedora, RHEL and compatible
sudo dnf install ./contextindex-0.9.0-beta.4-linux-x64.rpm
```

يستبدل برنامج التثبيت البرنامج ويعيد تشغيل الخدمة (الخدمة التي أوقفتَها تبقى متوقفة على Debian وUbuntu وأنظمة RPM). في
رقم إصدار الحزمة على أنظمة Debian وRPM يُكتب الإصدار التجريبي مثل `0.9.0-beta.4` بالشكل `0.9.0~beta.4`؛ وتحوّله حزمة Windows إلى `0.9.201`.

**4. تحقق.** يرقّي مضيف الويب الجديد قواعد البيانات عند بدء تشغيله ([سياسة الترحيل](#the-migration-policy))؛ ويعرض الأمر `contextindex migrate status`
الحالة مسبقًا.

الحزمة الأقدم تعني الرجوع إلى إصدار سابق: ترفضه حزمة MSI، ويرفض الإصدار الأقدم قاعدة بيانات رقّاها إصدار أحدث
(استعد النسخة الاحتياطية أولًا، انظر [التراجع](#rollback)).

## التثبيت المباشر باستخدام SQLite {#direct-installation-with-sqlite}

هذا هو التثبيت المحلي الافتراضي (Windows وLinux وmacOS).

1. **أوقف** ContextIndex: مضيف الويب، وأي أمر `contextindex` أو خادم MCP يستخدم دليل البيانات نفسه (أغلق جلسة
   وكيل البرمجة).
2. **أنشئ نسخة احتياطية** (يُوصى بذلك؛ وينشئ مضيف الويب أيضًا نسخته الاحتياطية الخاصة قبل الترقية): `contextindex backup`.
3. **ثبّت الإصدار الجديد بجانب القديم**: فك ضغط الأرشيف في مجلد جديد. لا تفك ضغطه أبدًا فوق
   التثبيت قيد التشغيل.
4. **وجّه كل شيء إلى المجلد الجديد**: المهمة المجدولة، وخدمة Windows (`sc.exe config ContextIndex binPath= …`، راجع
   [التشغيل بوصفه خدمة](../administration/running-as-a-service.md#windows-service))، ورابط `current` لوحدة systemd أو وكيل التشغيل؛ وإدخال `PATH` أو الرابط الرمزي
   لـ CLI؛ والأمر في إعدادات عميل MCP. إذا كنت تستخدم CLI بوصفه [أداة .NET](../cli/index.md#net-tool)، فحدّثه إلى
   الإصدار نفسه من حزم الإصدار الجديد (التي نزّلتها في مجلد مستقل):
   `dotnet tool update -g ContextIndex.Cli --version <new version> --source <folder>`. يجب أن يكون للأداة ومضيف الويب الإصدار نفسه:
   يرفض CLI الأقدم أو الأحدث قاعدة البيانات.
5. **شغّل مضيف الويب الجديد.** ينشئ نسخًا احتياطية من قواعد البيانات، ويتحقَّق منها، ويُرقّيها، ويسجّل ذلك:

   ```text
   info: ContextIndex.Infrastructure.Persistence.SchemaMigrator[0]
         Verified pre-upgrade backup: <data>/backups/<yyyyMMddTHHmmssZ>-pre-upgrade-<version>
   info: ContextIndex.Infrastructure.Persistence.SchemaMigrator[0]
         Applying <n> database migration(s): <migration>, …
   ```

   أو شغّل `contextindex migrate` باستخدام CLI الجديد أولًا، ثم شغّل المضيف.
6. احتفظ بالمجلد القديم حتى تتأكد؛ فهو وسيلتك للعودة إلى الإصدار السابق (راجع [التراجع](#rollback)).

على Linux مع بنية مجلدات [التثبيت على خادم](./linux#3-install-as-a-server-systemd-system-service):

```bash
sudo tar -xzf contextindex-<new>-linux-x64.tar.gz -C /opt/contextindex
sudo systemctl stop contextindex
sudo -u contextindex /opt/contextindex/current/cli/contextindex --data /var/lib/contextindex backup
sudo ln -sfn /opt/contextindex/contextindex-<new>-linux-x64 /opt/contextindex/current
sudo systemctl start contextindex
sudo journalctl -u contextindex -f
```

## PostgreSQL: تثبيت مباشر أو خادم {#postgresql-direct-installation-or-server}

لا يستطيع ContextIndex نسخ PostgreSQL احتياطيًا. لذلك **لا** يُرقّي مضيف الويب قاعدة بيانات PostgreSQL افتراضيًا؛ بل يرفض بدء التشغيل
ويوضح لك ما يجب فعله، بينما يواصل الإصدار السابق العمل مع قاعدة البيانات دون تغيير.

1. **أوقف جميع عمليات ContextIndex** التي تستخدم قاعدة البيانات.
2. **أنشئ نسخة احتياطية** من قاعدة بيانات الإدارة وكل قاعدة بيانات مشروع. تُسرد أسماؤها ضمن الإدارة ← اتصالات قواعد البيانات
   ← قواعد بيانات المشاريع، أو باستخدام:

   ```bash
   psql -U contextindex -d postgres -Atc "select datname from pg_database where datname like 'ci_%'"
   pg_dump -U contextindex -Fc -f contextindex.dump contextindex
   pg_dump -U contextindex -Fc -f ci_orders_3f2a9c1b07.dump ci_orders_3f2a9c1b07     # once per project database
   ```

   انسخ حلقة المفاتيح و`database.json` احتياطيًا أيضًا: ينسخ `contextindex backup --management-only` كليهما ويشير إلى أن بيانات PostgreSQL
   غير مضمنة.
3. **نفّذ الترقية** باستخدام CLI من الإصدار الجديد:

   ```bash
   contextindex migrate --confirm-backup
   ```

4. **شغّل** مضيف الويب الجديد.

وإذا كانت قاعدة البيانات مُدارة وتدعم الاستعادة إلى نقطة زمنية، فيمكنك ضبط `ContextIndex__Database__Migrations__AutomaticUpgrade=Always` بدلًا من الخطوة 3.

### عدة نُسخ تشغيل أو أنظمة تنسيق {#several-instances-or-orchestrators}

- نفّذ الترحيل **مرة واحدة**، في خطوة منفصلة قبل نشر مضيفات الويب الجديدة (مثل مهمة Kubernetes أو خطوة نشر
  تستخدم الصورة الجديدة لتشغيل `contextindex migrate --confirm-backup`)، واضبط `AutomaticUpgrade=Never` على مضيفات الويب.
- أثناء التحديث التدريجي، تتشارك نُسخ التشغيل القديمة والجديدة قاعدة البيانات لفترة وجيزة. إذا كان ترحيل إصدار ما غير متوافق مع الإصدارات السابقة، فإن
  ملاحظات إصداره توضح ذلك؛ وعندها أوقف جميع نُسخ التشغيل القديمة قبل الترحيل.
- **التراجع عن صورة لا يُعيد قاعدة البيانات إلى حالتها السابقة.** استعد النسخة الاحتياطية، ثم شغّل الإصدار القديم.

## Docker {#docker}

الصورة هي الإصدار: للترقية، اسحب الوسم الجديد وأعد إنشاء الحاوية (يُحتفظ بوحدات التخزين). لا يغيّر ContextIndex الملفات داخل الحاوية
أبدًا: فهي ستضيع عند إعادة إنشاء الحاوية، وستعود الصورة القديمة إلى العمل دون أن يلاحظ أحد. تعرض صفحة **التحديثات** هذه الأوامر لإصدارك
مع زر نسخ. لا تُعِد إنشاء الحاوية أبدًا بوسم **أقدم** بعد الترقية: فالإصدار الأقدم يرفض قاعدة البيانات المرقّاة؛ استعد أولًا النسخة
الاحتياطية المأخوذة قبل الترقية ([التراجع](#rollback)).

### SQLite (`compose.release.yaml`) {#sqlite-composereleaseyaml}

```bash
docker compose -f compose.release.yaml exec contextindex contextindex backup   # optional manual backup into the data volume
# set CONTEXTINDEX_VERSION in .env to the new version (an explicit version, never "latest")
docker compose -f compose.release.yaml pull
docker compose -f compose.release.yaml up -d                                   # recreates the container; the volumes are kept
docker compose -f compose.release.yaml logs contextindex                       # shows the backup and the applied migrations
```

### PostgreSQL (`compose.release.yaml` + `compose.release.postgres.yaml`) {#postgresql-composereleaseyaml--composereleasepostgresyaml}

```bash
F="-f compose.release.yaml -f compose.release.postgres.yaml"
docker compose $F stop contextindex
# back up every database (the superuser is postgres on volumes created with the current files, contextindex on older ones)
docker compose $F exec -T postgres psql -U postgres -d postgres -Atc "select datname from pg_database where datname = 'contextindex' or datname like 'ci_%'"
docker compose $F exec -T postgres pg_dump -U postgres -Fc contextindex > contextindex-pre-upgrade.dump   # repeat for every ci_* database
# set CONTEXTINDEX_VERSION in .env to the new version
docker compose $F pull
docker compose $F run --rm --entrypoint contextindex contextindex migrate --confirm-backup
docker compose $F up -d
```

احفظ ملفات التفريغ خارج وحدات تخزين Docker.

### Docker دون Compose {#docker-run}

يُعاد إنشاء الحاوية التي شُغّلت باستخدام `docker run` ([البدء السريع](./docker#quick-start)) بالوسم الجديد وبالخيارات **نفسها** السابقة (المنافذ ووحدات التخزين ومتغيرات البيئة)؛ فلا يتغير إلا الوسم:

```bash
docker pull ghcr.io/context-index/contextindex:<version>
docker exec contextindex contextindex backup                # optional manual backup into the data volume
docker stop contextindex && docker rm contextindex          # the volumes are kept
# start it again with the SAME options as before (ports, volumes, environment), only the tag changes
docker run -d --name contextindex --restart unless-stopped -p 127.0.0.1:5184:8080 \
  -v contextindex-data:/data -v contextindex-models:/data/models --read-only --tmpfs /tmp \
  ghcr.io/context-index/contextindex:<version>
docker logs -f contextindex                                 # shows the backup and the applied migrations
```

### PostgreSQL في Docker: التبديل إلى دور مخصص للتطبيق {#postgresql-in-docker-switch-to-a-dedicated-application-role}

تُنشئ طبقات Compose الإضافية الحالية **دورًا مخصصًا للتطبيق** عند تهيئة وحدة تخزين PostgreSQL (راجع
[Docker](./docker#what-the-init-script-creates)): يتصل ContextIndex باسم `contextindex` مع صلاحية `CREATEDB` ودون صلاحيات مستخدم فائق،
وللمستخدم الفائق `postgres` كلمة مرور مستقلة (`CONTEXTINDEX_DB_SUPERUSER_PASSWORD`).

تستمر وحدات التخزين التي أُنشئت **قبل** هذا التغيير في العمل، لكن ContextIndex يظل يتصل فيها باسم المستخدم الفائق `contextindex` (المستخدم الفائق
الذي تُنشئه الصورة عند التهيئة الأولية؛ لا يستطيع PostgreSQL سحب صلاحية المستخدم الفائق منه، ولا تعمل برامج التهيئة النصية أبدًا على وحدة تخزين موجودة). وعندها يعرض
فحص <span class="ci-ui" data-key="CheckCreateDatabase">صلاحية إنشاء قاعدة بيانات</span> للاتصال المحفوظ النص
<span class="ci-ui">'contextindex' مستخدم فائق (superuser)، ويكفي دور يملك CREATEDB فقط، وهو أكثر أمانًا.</span> لتبديل وحدة تخزين كهذه إلى
دور تطبيق منفصل، مثل `contextindex_app`:

```bash
F="-f compose.release.yaml -f compose.release.postgres.yaml"     # from source: F="-f compose.yaml -f compose.postgres.yaml"
docker compose $F stop contextindex
# 1. Back up every database first (pg_dump as above, with -U contextindex).
# 2. The application role (a new, different password) and pgvector in template1, as the existing superuser:
docker compose $F exec -T -e APP_PASSWORD='<new application password>' postgres psql -U contextindex -d postgres -v ON_ERROR_STOP=1 <<'SQL'
\getenv app_password APP_PASSWORD
CREATE ROLE contextindex_app LOGIN CREATEDB NOSUPERUSER NOCREATEROLE NOREPLICATION NOBYPASSRLS PASSWORD :'app_password';
\connect template1
CREATE EXTENSION IF NOT EXISTS vector;
SQL
# 3. Hand the management database and every project database (ci_*) to it, with everything ContextIndex created in them.
#    With a runtime role in the saved PostgreSQL connection add: -v runtime_user=<runtime role>
for db in $(docker compose $F exec -T postgres psql -U contextindex -d postgres -Atc "SELECT datname FROM pg_database WHERE datname = 'contextindex' OR datname LIKE 'ci\_%'"); do
  docker compose $F exec -T postgres psql -U contextindex -d "$db" -v ON_ERROR_STOP=1 -v new_owner=contextindex_app < docker/postgres/transfer-ownership.sql
done
```

ثم:

1. اضبط في `.env`: `CONTEXTINDEX_DB_USER=contextindex_app` و`CONTEXTINDEX_DB_PASSWORD=<new application password>`
   و`CONTEXTINDEX_DB_SUPERUSER_PASSWORD=<the previous CONTEXTINDEX_DB_PASSWORD>` (يحتفظ المستخدم الفائق `contextindex` بكلمة مروره؛ ولا يُقرأ
   المتغير إلا عند تهيئة وحدة تخزين).
2. شغّل مجددًا: `docker compose $F up -d`.
3. عدّل اتصال PostgreSQL المحفوظ (**الإدارة ← اتصالات قواعد البيانات**): اجعل <span class="ci-ui" data-key="ProvisioningUser">مستخدم التهيئة</span>
   `contextindex_app` مع كلمة المرور الجديدة، ثم اختر <span class="ci-ui" data-key="RetestConnection">إعادة اختبار الاتصال المحفوظ</span>. تنجح جميع الفحوص، وتختفي
   ملاحظة المستخدم الفائق.
4. يمكنك اختياريًا تغيير كلمة مرور المستخدم الفائق (`ALTER ROLE contextindex PASSWORD '…'`)، لأن ContextIndex كان يعرفها حتى الآن.

ينقل `docker/postgres/transfer-ownership.sql` ملكية قاعدة البيانات وجداولها وطرق عرضها وتسلسلاتها ودوالها وأنواعها ومخططاتها (دون
كائنات الامتدادات مثل pgvector)، ويمكن تشغيله مجددًا بأمان.

## التراجع {#rollback}

يعيد التراجع الحالة إلى ما كانت عليه قبل الترقية؛ وتُفقد التغييرات التي أُجريت بعد الترقية. يرفض الإصدار القديم قاعدة بيانات
رُقّيت (<span class="ci-msg">The management database was upgraded by a newer ContextIndex version: …</span>)، لذا يجب استعادة النسخة الاحتياطية
أولًا.

**SQLite (تثبيت مباشر أو Docker):** أوقف كل عملية، ثم استعد البيانات من مجلد النسخة الاحتياطية
(`<data>/backups/<timestamp>-pre-upgrade-<version>`):

```bash
contextindex backup verify <backup-folder>          # hashes and SQLite integrity; works with the new or the old version
cp <backup-folder>/management/contextindex.db <data>/contextindex.db
rm -f <data>/contextindex.db-wal <data>/contextindex.db-shm
cp -r <backup-folder>/keys/. <data>/keys/            # only if the key ring changed or was lost
cp <backup-folder>/database.json <data>/             # if present
# project databases from a manual backup: cp <backup-folder>/projects/*.db <data>/projects/ (and remove their -wal/-shm files)
```

توجد نسخ مستقلة لقواعد بيانات المشاريع التي رُقّيت لاحقًا في `<data>/projects/backups/<name>.v<version>.<timestamp>.db`. ثم شغّل
الإصدار القديم (Docker: أعد `CONTEXTINDEX_VERSION` إلى قيمته السابقة وشغّل `docker compose up -d`).

**PostgreSQL:** أوقف كل عملية، واستعد ملفات التفريغ (`pg_restore --clean --if-exists -d contextindex contextindex.dump`، وبالمثل
لكل قاعدة بيانات مشروع)، واستعد `keys/` و`database.json` إذا لزم الأمر، ثم شغّل الإصدار القديم.

## الترقيات المنقطعة {#interrupted-upgrades}

| الانقطاع | الحالة | ما يجب فعله |
|---|---|---|
| أثناء النسخ الاحتياطي | يوجد مجلد `<name>.partial` في مجلد النسخ الاحتياطية؛ ولم تتغير قاعدة البيانات | شغّل مجددًا؛ واحذف مجلد `.partial`. |
| بعد النسخ الاحتياطي، أثناء الترحيل | كل عملية ترحيل معاملة مستقلة: تكون قاعدة البيانات عند آخر عملية ترحيل مكتملة | شغّل مجددًا؛ يُزال قفل الترحيل المتروك تلقائيًا وتُنشأ نسخة احتياطية جديدة. |
| أثناء ترقية قاعدة بيانات مشروع | تراجعت المعاملة (rollback)، والإصدار السابق سليم | شغّل مجددًا. |
| أُنهِيت العملية قسرًا وهي تحتفظ بقفل المخطط | يحرر نظام التشغيل أو الخادم القفل | شغّل مجددًا. |

## الرسائل {#messages}

| الرسالة | مَن يعرضها | الحل |
|---|---|---|
| <span class="ci-msg">The PostgreSQL management database needs an upgrade to this ContextIndex version (…; pending migrations: …). ContextIndex cannot back up PostgreSQL itself: back up the database (pg_dump -Fc), then run 'contextindex migrate --confirm-backup' (Docker: docker compose run --rm --entrypoint contextindex contextindex migrate --confirm-backup), or set ContextIndex:Database:Migrations:AutomaticUpgrade=Always if backups are guaranteed otherwise. The previous version keeps working with the unchanged database.</span> | مضيف الويب عند بدء التشغيل | [إجراء PostgreSQL](#postgresql-direct-installation-or-server) |
| <span class="ci-msg">Pending migrations: …. ContextIndex cannot back up PostgreSQL databases. Back up the management database and the project databases (pg_dump -Fc), then repeat with --confirm-backup.</span> | `contextindex migrate` | أنشئ نسخة احتياطية، ثم أضف `--confirm-backup`. |
| <span class="ci-msg">The database schema is older than this ContextIndex version (…; pending migrations: …). Ordinary commands never upgrade an existing database: run 'contextindex migrate' (or start the web host) first.</span> | أوامر CLI الأخرى | شغّل `contextindex migrate` أو ابدأ تشغيل مضيف الويب مرة واحدة. |
| <span class="ci-msg">The database schema is older than this ContextIndex version (…; pending migrations: …). The stdio MCP server never upgrades databases: start the web host or run 'contextindex migrate'.</span> | خادم MCP المحلي | عادةً: لا يزال الوكيل يبدأ تشغيل CLI **الجديد** بينما يعمل مضيف الويب للإصدار القديم، أو العكس. ابدأ تشغيل مضيف الويب الجديد مرة واحدة. |
| <span class="ci-msg">ContextIndex is not initialized in this data directory/database. Start the web host once or run 'contextindex migrate'; the stdio MCP server never creates or changes a database.</span> | خادم MCP المحلي | يستخدم خادم MCP دليل بيانات مختلفًا عن دليل مضيف الويب (اضبط `ContextIndex__DataDirectory` في إعدادات MCP)، أو لم يُشغَّل ContextIndex من قبل. |
| <span class="ci-msg">The database schema needs an upgrade (pending migrations: …), and automatic migrations are disabled (ContextIndex:Database:Migrations:AutomaticUpgrade=Never). Run 'contextindex migrate' first.</span> | مضيف الويب عند ضبط `AutomaticUpgrade=Never` | شغّل `contextindex migrate`. |
| <span class="ci-msg">The management database was upgraded by a newer ContextIndex version: it contains migrations this version (…) does not know (…). Downgrading is not supported. Install the newer version again, or restore the backup made before the upgrade (see docs/UPGRADING.md, 'Rollback').</span> | كل عملية تعمل بإصدار أقدم | استخدم الإصدار الأحدث، أو [ارجع إلى الإصدار السابق](#rollback). |
| <span class="ci-msg">The configured database contains tables but no ContextIndex migration history. Use an empty database or the database of a ContextIndex installation.</span> | كل عملية | يشير الاتصال إلى قاعدة بيانات تطبيق آخر. استخدم قاعدة بيانات فارغة. |
| `error: project '…' (…): …` و`… project database(s) could not be checked or upgraded; the projects stay unavailable until this is fixed.` | `contextindex migrate` | تعذّر فحص قواعد بيانات المشاريع المذكورة أو ترقيتها (يتعذّر الوصول إليها، أو تخص إصدارًا أحدث، أو غير صالحة): راجع رسالة كل منها. |

## ملاحظات الإصدار حول تغيير بيئة التشغيل {#release-notes-of-the-runtime-change}

يعمل ContextIndex على **.NET 11** (كان يعمل على .NET 10 سابقًا). تحتوي أرشيفات الإصدار على بيئة التشغيل، لذا لا يتغيّر شيء على جهازك. انتقلت صورة الحاوية من Ubuntu 24.04 إلى Ubuntu 26.04 (`mcr.microsoft.com/dotnet/aspnet:11.0`)، ولا تزال تعمل بمعرّف المستخدم UID 1654 على المنفذ 8080 مع `/data`؛ ولا تحتاج وحدات التخزين وملفات `.env` إلى أي تغيير. يتطلب البناء من المصدر .NET 11 SDK.

## صفحات ذات صلة {#related-pages}

- [النسخ الاحتياطي والاستعادة](./backup-and-restore)
- [contextindex migrate](../cli/migrate) و[contextindex backup](../cli/backup)
- [التحديثات](../administration/updates): التحقق من وجود تحديثات في الواجهة

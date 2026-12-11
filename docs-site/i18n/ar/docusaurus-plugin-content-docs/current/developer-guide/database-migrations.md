---
title: "ترحيلات قاعدة البيانات"
description: "المخططان (الإدارة والمعرفة)، وترحيلات EF Core لكل من SQLite وPostgreSQL، وسجل الترحيلات المسجَّل، وخطوات مخطط المعرفة، والجهات التي تطبّق الترحيلات، وقواعد تغيير المخطط."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

يضم ContextIndex **مخططين**، ويوجد كلاهما **لمزوّدَين اثنين** (SQLite وPostgreSQL). هذه الصفحة موجّهة للمساهمين الذين يغيّرون أحدهما. لمعرفة كيفية تطبيق الترقية بصفتك مشغّلًا، راجع [الترقية](../installation/upgrading.md) و[`contextindex migrate`](../cli/migrate.md).

| المخطط | الموقع | آلية إدارة الإصدار | الكود البرمجي |
|---|---|---|---|
| **مخطط الإدارة** | قاعدة بيانات الإدارة (المستخدمون، والمشاريع، والتشغيلات، والإعدادات، وOAuth، والتدقيق، …) | ترحيلات EF Core، بمجموعة مستقلة لكل مزوّد | `src/ContextIndex.Infrastructure/Persistence` (`ContextIndexDbContext`)، `src/ContextIndex.Infrastructure.Sqlite/Migrations`، `src/ContextIndex.Infrastructure.PostgreSql/Migrations` |
| **مخطط المعرفة** | قاعدة بيانات كل مشروع وجداول `kn_*` المشتركة في قاعدة بيانات الإدارة | `kn_meta.schema_version` وخطوات الترقية | `SqliteKnowledgeSchema`، `PostgresKnowledgeSchema`، وفئتا `…KnowledgeSchemaManager` التابعتان لهما، و`KnowledgeSchemaVersion` (`src/ContextIndex.Infrastructure/Storage/ProjectStorageProvisioner.cs`) |

إصدار مخطط المعرفة الحالي هو 5. يضيف هذا الإصدار معرّفًا اختياريًا للمشروع المستهدف في العلاقات لدى مزوّدي التخزين. وتحتفظ العلاقات الحالية بقواعد المطابقة الخاصة بها. تضيف خطوة الترقية من الإصدار 1 إلى 2 فهرس الكلمات المفتاحية في PostgreSQL بتقسيم النص إلى وحدات نصية وBM25 المطابقَين لمخزن SQLite (`kn_chunks.search_vector`)؛ أما قواعد بيانات SQLite فتسجّل الإصدار الجديد فقط، دون نسخة احتياطية، لأن شيئًا آخر لا يتغير. وتضيف خطوة الترقية من الإصدار 2 إلى 3 فهرسين شاملين لإحصاءات المشاريع لدى المزوّدَين كليهما؛ والخطوة التي لا تضيف سوى فهارس تُعلن `RequiresBackup: false`، فلا ينشئ SQLite لها نسخة احتياطية ولا يحتاج PostgreSQL إلى تأكيد النسخ الاحتياطي. وتضيف خطوة الترقية من الإصدار 3 إلى 4 فهارس لعمليات البحث في المشاريع الكبيرة: فهرس أسماء الكيانات المرتَّب لدى المزوّدَين كليهما، وفهرس تجزئة المقاطع في SQLite لعمليات البحث الدلالي المصفّاة، وفهرس الثلاثيات الحرفية (trigram) لأسماء الكيانات في PostgreSQL حيث يمكن إنشاء الامتداد `pg_trgm` (وبدونه تنجح الخطوة مع ذلك). وتختبر الاختبارات الآلية هذه الآلية أيضًا باستخدام خطوة اختبارية (`KnowledgeSchemaUpgradeTests`).

## من يطبّق الترحيلات {#who-applies-migrations}

يتولى `SchemaMigrator` (`src/ContextIndex.Infrastructure/Persistence/SchemaMigrator.cs`) مسؤولية مخطط الإدارة. توجد جهتان فقط مخوّلتان بتغيير المخطط:

| العملية | قاعدة بيانات جديدة وفارغة | مخطط أقدم | مخطط بإصدار **أحدث** |
|---|---|---|---|
| مضيف الويب (`AutomaticUpgrade=Safe`، وهو الإعداد الافتراضي) | تُنشأ | SQLite: تُرقّى بعد التحقّق من نسخة احتياطية؛ PostgreSQL: تُرفض مع عرض التعليمات | تُرفض |
| مضيف الويب (`AutomaticUpgrade=Always`) | تُنشأ | تُرقّى (في PostgreSQL دون نسخة احتياطية من ContextIndex، مع تسجيل ذلك) | تُرفض |
| مضيف الويب (`AutomaticUpgrade=Never`) | تُرفض | تُرفض | تُرفض |
| `contextindex migrate` | تُنشأ | SQLite: بعد التحقّق من نسخة احتياطية (يتيح `--skip-backup` تجاوز ذلك)؛ PostgreSQL: يتطلب `--confirm-backup` | تُرفض |
| أوامر CLI الأخرى | تُنشأ | تُرفض («شغّل `contextindex migrate`») | تُرفض |
| `contextindex mcp` (stdio) | تُرفض | تُرفض | تُرفض |

كيفية تنفيذ الترقية:

1. تُقرأ حالة المخطط: الترحيلات المطبَّقة والمعلّقة و**غير المعروفة**. توقف الترحيلات غير المعروفة (التي كتبها إصدار أحدث من ContextIndex) كل عملية برسالة توضّح الإجراء المطلوب؛ ولا تُجرى أي محاولة للرجوع إلى إصدار أقدم.
2. يُكتسب قفل مشترك بين العمليات: ملف قفل حصري `<database file>.schema.lock` في SQLite، وقفل استشاري على مستوى الجلسة في PostgreSQL. تنتظر العمليات الأخرى (`LockTimeoutSeconds`، والقيمة الافتراضية 120)، ثم تجد أن المخطط محدَّث. يحرّر نظام التشغيل أو الخادم القفل عند انتهاء العملية على نحو غير متوقع.
3. في SQLite: تُكتب نسخة متسقة باستخدام `VACUUM INTO`، مع `keys/` و`database.json`، في `<backups>/<timestamp>-pre-upgrade-<version>/` (باسم `.partial` أولًا، ثم تُعاد تسميتها بعد التحقّق باستخدام `PRAGMA integrity_check` ومقارنة سجل الترحيلات). **لا تُنفَّذ الترقية دون نسخة احتياطية متحقَّق منها.**
4. يُزال قفل ترحيل EF Core الذي خلّفه ترحيل أُنهِي قسرًا (`__EFMigrationsLock`)؛ وهذا آمن لأن الخطوة 2 تثبت عدم تشغيل أي ترحيل آخر.
5. تُطبَّق ترحيلات EF Core، كل منها في معاملة مستقلة، ويُتحقَّق من النتيجة.

تتبع قواعد بيانات المعرفة القواعد نفسها عند فتحها: إذا كانت قيمة `kn_meta.schema_version` أحدث أو غير صالحة، يصبح ذلك المشروع وحده غير متاح (تُدرجه عمليات البحث في `failedProjects`؛ ولا تُعدَّل قاعدة البيانات مطلقًا). لا يرقّي الإصدار الأقدم إلا مضيف الويب أو `contextindex migrate`: تُرقّى ملفات SQLite بعد التحقّق من نسخة أُنشئت باستخدام `VACUUM INTO` في `<data>/projects/backups/`، ولا تُرقّى قواعد بيانات PostgreSQL إلا بعد استخدام `--confirm-backup` (أو `AutomaticUpgrade=Always`). تُنفَّذ كل ترقية للمعرفة في معاملة واحدة تحت قفل، لذا تترك الترقية المنقطعة الإصدار السابق سليمًا.

ترد مفاتيح الإعداد (`ContextIndex:Database:Migrations:AutomaticUpgrade`، و`BackupDirectory`، و`LockTimeoutSeconds`) في [مرجع الإعدادات](../administration/configuration-reference.mdx).

## إضافة ترحيل إلى مخطط الإدارة {#adding-a-migration}

يحتاج كل تغيير في نموذج EF Core إلى ترحيل **لكلا** المزوّدَين. يحتوي مشروع كل مزوّد على مصنع خاص به يُستخدم وقت التصميم (`SqliteDesignTimeFactory`، و`PostgreSqlDesignTimeFactory`)، لذا يكون مشروع المزوّد هو أيضًا مشروع بدء التشغيل، ولا تحتاج إلى قاعدة بيانات لإنشاء ترحيل.

1. استعد الأدوات المحلية مرة واحدة: `dotnet tool restore` (يثبّت `dotnet-ef` بالإصدار 11.0.0 من `dotnet-tools.json`).
2. غيّر النموذج (`ContextIndexDbContext` وتكوين كياناته في `ContextIndex.Infrastructure`).
3. أضف الترحيل **بالاسم نفسه** إلى كلا المزوّدَين:

   ```bash
   dotnet ef migrations add <Name> --project src/ContextIndex.Infrastructure.Sqlite
   dotnet ef migrations add <Name> --project src/ContextIndex.Infrastructure.PostgreSql
   ```

   توضع الملفات في مجلد `Migrations` ضمن مشروع المزوّد (الترحيل، وملف المصمّم، ولقطة النموذج المحدَّثة). تختلف المعرّفات ببضع ثوانٍ بين المزوّدَين (مثلًا `20261122170304_UsageBuckets` و`20261122170337_UsageBuckets`)؛ وهذا متوقَّع.
4. **امنح الملفات المولَّدة ترويسة الترخيص.** يكتب الأمر `dotnet ef` الترحيل وملف المصمّم ولقطة النموذج من دونها، ويفشل فحص الترخيص (`LicenceHeaderTests` وCI) إن لم تُضَف. شغّل سكربت الترويسات من جذر المستودع؛ فهو يضيف الترويسة إلى الملفات الجديدة ويحدّث نطاق السنوات في اللقطة المعدَّلة:

   ```bash
   pwsh scripts/licence-headers.ps1
   # or: python3 tools/release/licence_headers.py
   ```

5. تحقّق من مطابقة كلتا اللقطتين للنموذج:

   ```bash
   dotnet ef migrations has-pending-model-changes --project src/ContextIndex.Infrastructure.Sqlite
   dotnet ef migrations has-pending-model-changes --project src/ContextIndex.Infrastructure.PostgreSql
   ```

   يعرض `dotnet ef migrations list --no-connect --project <provider project>` ترحيلات مزوّد دون الحاجة إلى قاعدة بيانات.
6. **سجّل سجل الترحيلات** (القسم التالي)، وأدرج ملف `migration-history.json` مع الترحيلات في إيداع Git.
7. شغّل اختبارات الترقية (أدناه)، وعلى PostgreSQL أيضًا (`CONTEXTINDEX_TEST_POSTGRES`، راجع [الاختبارات](./testing.md#postgresql-tests)).

### سجل الترحيلات المسجَّل {#the-recorded-migration-history}

أُنشئت قواعد البيانات الحالية باستخدام SQL الترحيلات الصادرة كما هو تمامًا، لذا يجب ألا يتغير ذلك SQL أبدًا. يولّد `MigrationHistoryTests` (`tests/ContextIndex.IntegrationTests/Upgrades`) نص SQL لكل ترحيل لكلا المزوّدَين، ويحسب قيمة تجزئته (SHA-256، مع توحيد نهايات الأسطر)، ويقارنها مع `tests/ContextIndex.IntegrationTests/TestData/migration-history.json` (بمفاتيح مثل `sqlite/20261118075619_InitialCreate` و`postgresql/20261118085251_InitialCreate`).

يتسبب الترحيل الجديد في فشل الاختبار إلى أن يُسجَّل:

```bash
# PowerShell: $env:CONTEXTINDEX_RECORD_MIGRATION_HISTORY = "1"
CONTEXTINDEX_RECORD_MIGRATION_HISTORY=1 dotnet test --project tests/ContextIndex.IntegrationTests -- --filter-class "*MigrationHistoryTests"
```

عند تعيين المتغير، يكتب الاختبار قيم تجزئة جميع الترحيلات في الملف المصدري `tests/ContextIndex.IntegrationTests/TestData/migration-history.json`، ويظهر في النتائج متخطًّى (skipped) مع الرسالة <span class="ci-msg">Recorded N migration hashes in …</span>. شغّله مجددًا دون المتغير: يجب أن ينجح. راجع فرق التغييرات في ملف JSON: يجب ألا تظهر سوى الإدخالات الجديدة.

رسائل الاختبار ومعانيها:

| الرسالة | السبب | الحل |
|---|---|---|
| <span class="ci-msg">New migrations must be recorded (run the test once with CONTEXTINDEX_RECORD_MIGRATION_HISTORY=1 and commit TestData/migration-history.json): …</span> | لا توجد قيمة تجزئة مسجَّلة لأحد الترحيلات بعد. | سجّلها كما هو موضَّح أعلاه، وأدرج الملف في إيداع Git. |
| <span class="ci-msg">The SQL of the released migration … changed. Released migrations must never change; add a new migration instead (an EF Core update that changes SQL generation needs a review, then re-record with CONTEXTINDEX_RECORD_MIGRATION_HISTORY=1).</span> | عُدّل ترحيل صادر، أو أصبح تحديث EF Core يولّد SQL مختلفًا. | تراجع عن التعديل وأضف ترحيلًا جديدًا. بعد تحديث EF Core، راجع الفرق في SQL قبل إعادة التسجيل. |
| <span class="ci-msg">The released migration … no longer exists. Released migrations must never be removed.</span> | حُذف ترحيل صادر أو أُعيدت تسميته. | استعِده. |

لا تدخل سجلات التتبّع الداخلية الخاصة بـ EF Core في المقارنة: يُوحَّد النص الذي يُنشئ `__EFMigrationsHistory` وإصدار EF Core المكتوب في صف السجل ليتطابقا مع الصيغة التي سُجّلت بها الإدخالات (EF Core 10.0.15)، لذا يُبقي تحديث EF Core الإدخالات صالحة، بينما يظل أي تغيير في SQL الخاص بالترحيل سببًا لفشل الاختبار. (يحيط Npgsql 11 تعليمة جدول السجل بكتلة `DO`؛ والجدول موجود بالفعل في قواعد البيانات الحالية.)

تتحقّق فئة الاختبار نفسها من أن DDL المعرفة المجمَّد للإصدار 1 (`SqliteKnowledgeSchema.V1`، و`PostgresKnowledgeSchema.V1`، و`PostgresKnowledgeSchema.DropV1`) يطابق النص الصادر بايتًا ببايت، وأن ترحيلات `KnowledgeSchemaV1` تتضمن النسخة المجمَّدة نفسها، وأن كلا المزوّدَين متفقان على `KnowledgeSchemaVersion.Current` وعدد الخطوات.

## تغيير مخطط المعرفة {#changing-the-knowledge-schema}

مخطط المعرفة عبارة عن SQL مباشر خاص بكل مزوّد، وليس نموذج EF Core:

1. لا تغيّر `SqliteKnowledgeSchema.V1` أو `PostgresKnowledgeSchema.V1` أبدًا (مجمَّدان، وتُختبر قيم تجزئتهما).
2. أضف `KnowledgeSchemaStep(FromVersion, Sql)` إلى `SqliteKnowledgeSchema.Steps` **وإلى** `PostgresKnowledgeSchema.Steps` (ترقّي الخطوة عند الفهرس *i* الإصدار *i*+1 إلى *i*+2).
3. ارفع قيمة `KnowledgeSchemaVersion.Current`.

تُنفَّذ الخطوات في معاملة واحدة لكل قاعدة بيانات، بعد التحقّق من النسخة الاحتياطية كما هو موضَّح أعلاه. وتُرقّى جداول المعرفة المشتركة في قاعدة بيانات الإدارة بالخطوات نفسها. اختبر الترقية باستخدام `KnowledgeSchemaUpgradeTests` (الذي يختبر الآلية بالفعل بخطوة اختبارية: رفض الإصدارات الأحدث وغير الصالحة، والجهات المخوّلة، والنسخة الاحتياطية، والتزامن، والذرّية).

## سياسة تغييرات المخطط {#policy}

- **لا تعدّل ترحيلًا صادرًا أو تعِد تسميته أو تغيّر ترتيبه أو تحذفه أبدًا.** أضف ترحيلًا جديدًا.
- **يجب ألا تشير الترحيلات إلى كود برمجي قد يتغير لاحقًا.** انسخ SQL إلى الترحيل، كما يفعل `KnowledgeSchemaV1` باستخدام الثابت `FrozenV1`؛ ولا تستدعِ فئات المخطط الحالية أو نموذج EF الحالي من ترحيل.
- **فضّل التغييرات الإضافية المتوافقة مع الإصدارات السابقة** (جداول جديدة، وأعمدة تقبل القيمة null)، بحيث يظل التحديث التدريجي (تشغيل نسخ قديمة وجديدة على قاعدة بيانات واحدة لفترة وجيزة) والتراجع السريع باستخدام نسخة احتياطية ممكنَين. يوضّح الإصدار الذي يتضمن ترحيلًا غير متوافق مع الإصدارات السابقة ذلك في ملاحظات الإصدار ([سجل التغييرات](https://github.com/context-index/ContextIndex/blob/main/CHANGELOG.md)).
- **يجب أن تعطي ترحيلات البيانات النتيجة نفسها عند تكرار تنفيذها**، وألا تعتمد على نموذج EF الحالي.
- **كلا المزوّدَين، دائمًا.** يُعدّ التغيير لمزوّد واحد فقط خطأً؛ وتُشغَّل اختبارات PostgreSQL في CI.
- **قواعد الإصدارات.** يُسمح بترحيلات جديدة في إصدار MINOR؛ ولا يجوز أن يتضمن إصدار PATCH ترحيلًا إلا إذا كان يصلح مشكلات في البيانات أو المخطط ([المساهمة والإصدارات](./contributing.md#versioning)).
- **لا رجوع إلى إصدارات أقدم.** يرفض كل مضيف قاعدة بيانات تتضمن ترحيلات أو إصدارًا لمخطط المعرفة لا يعرفه. يعني التراجع استعادة النسخة الاحتياطية المأخوذة قبل الترقية ([الترقية](../installation/upgrading.md)).

## اختبار الترقيات {#testing-upgrades}

| فئة الاختبار | ما تثبته |
|---|---|
| `MigrationHistoryTests` | لا يتغير SQL الترحيلات الصادرة ولا DDL المعرفة المجمَّد أبدًا؛ وتُسجَّل الترحيلات الجديدة. |
| `ManagementSchemaUpgradeTests` | تُرقّى قاعدة بيانات SQLite تحتوي على بيانات من **كل** ترحيل سابق؛ ولا تتغير عند ترقيتها مرتين؛ وتلتزم الجهات المسؤولة بالسياسة (مضيف الويب، و`migrate`، والأوامر الأخرى، وMCP عبر stdio)؛ ويُحترم `AutomaticUpgrade=Never`؛ وتُرفض قاعدة البيانات الأحدث؛ وتطبّق العمليات المتزامنة الترحيلات مرة واحدة بالضبط؛ ويجعل القفل المحتجَز العمليات الأخرى تنتظر ثم تتوقف عن المحاولة؛ ويمكن التعافي من ترقية منقطعة؛ ولا تُنفَّذ ترقية دون إمكانية كتابة نسخة احتياطية؛ وتستعيد النسخة الاحتياطية قاعدة البيانات وحلقة المفاتيح و`database.json` وتكشف العبث. |
| `PostgresManagementUpgradeTests` | قواعد الترقية على PostgreSQL (يتطلب `CONTEXTINDEX_TEST_POSTGRES`). |
| `KnowledgeSchemaUpgradeTests` | إصدارات مخطط المعرفة لقواعد بيانات المشاريع والجداول المشتركة (باستخدام خطوة اختبارية). |

عندما يجب أن يحتفظ جدول جديد ببياناته عبر الترقيات، وسّع `UpgradeTestHost.PopulateAsync` (`tests/ContextIndex.IntegrationTests/Upgrades/UpgradeTestHost.cs`): تملأه اختبارات الترقية حينها عند كل ترحيل سابق، وتتحقّق منه بعد ذلك.

## صفحات ذات صلة {#related-pages}

- [`contextindex migrate`](../cli/migrate.md) و[`contextindex backup`](../cli/backup.md)
- [الترقية](../installation/upgrading.md)
- [البنية: التخزين](./architecture.md#storage)
- [الاختبارات](./testing.md)

---
title: "contextindex migrate"
description: "عرض ترحيلات مخطط قاعدة بيانات الإدارة وقواعد بيانات المشاريع وتطبيقها: الحالة، والنسخة الاحتياطية قبل الترقية، و--confirm-backup لـ PostgreSQL، وكل رسالة."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

`contextindex migrate` هو أمر الترقية الصريح الذي يستخدمه المسؤول. يُحدّث **قاعدة بيانات الإدارة** وكل **قاعدة بيانات مشروع** نشطة إلى مخطط هذا الإصدار من ContextIndex. يكتفي `contextindex migrate status` بعرض الحالة، ولا يغيّر شيئًا.

```text
contextindex migrate status
contextindex migrate [--confirm-backup] [--skip-backup]
```

| الخيار | التأثير |
|---|---|
| `status` (أو `--status`) | عرض حالة المخطط دون تغيير أي شيء. |
| `--confirm-backup` | PostgreSQL: تؤكد أنك أنشأت نسخة احتياطية من قاعدة بيانات الإدارة وكل قاعدة بيانات مشروع تستخدم PostgreSQL (`pg_dump -Fc`). مطلوب لترقية قاعدة بيانات PostgreSQL موجودة. |
| `--skip-backup` | SQLite: ترقية قاعدة بيانات الإدارة **دون** إنشاء نسخة احتياطية متحقَّق منها قبل الترقية. لا يُنصح به. |

## من يغيّر المخطط {#who-changes-the-schema}

لا يغيّر المخطط سوى عمليتين: **تطبيق الويب** (وفقًا للإعداد `ContextIndex:Database:Migrations:AutomaticUpgrade`) و**`contextindex migrate`**.

| العملية | قاعدة بيانات جديدة وفارغة | قاعدة بيانات موجودة ذات مخطط أقدم | قاعدة بيانات من إصدار أحدث |
|---|---|---|---|
| تطبيق الويب، `AutomaticUpgrade=Safe` (الافتراضي) | تُنشأ | SQLite: تُرقّى بعد إنشاء نسخة احتياطية متحقَّق منها. PostgreSQL: تُرفض مع عرض إرشادات | تُرفض |
| تطبيق الويب، `AutomaticUpgrade=Always` | تُنشأ | تُرقّى؛ PostgreSQL دون نسخة احتياطية ينشئها ContextIndex (يُسجَّل ذلك) | تُرفض |
| تطبيق الويب، `AutomaticUpgrade=Never` | تُرفض | تُرفض | تُرفض |
| `contextindex migrate` | تُنشأ | SQLite: تُرقّى بعد إنشاء نسخة احتياطية متحقَّق منها (`--skip-backup` لتجاوز ذلك). PostgreSQL: يتطلب `--confirm-backup` | تُرفض |
| أوامر CLI الأخرى | تُنشأ | تُرفض: شغّل `contextindex migrate` | تُرفض |
| `contextindex mcp` | تُرفض | تُرفض | تُرفض |

استخدم `migrate` عندما لا يُسمح لتطبيق الويب بالترقية تلقائيًا: عند استخدام PostgreSQL مع الإعداد الافتراضي `Safe`، وفي عمليات التثبيت التي تستخدم `AutomaticUpgrade=Never`، وفي عمليات النشر المركزية التي يُنفَّذ فيها الترحيل مرة واحدة، خطوةً مستقلة، قبل بدء مضيفات الويب الجديدة.

## migrate status {#migrate-status}

```text
ContextIndex 0.9.0
Management database (Sqlite): up to date
  applied migrations: 20, latest known: 20261122170304_UsageBuckets
Project databases: 1 active, knowledge schema version of this build: 2
```

| السطر | المعنى |
|---|---|
| `Management database (<provider>): …` | `up to date` أو `upgrade required` أو `new (not initialized)` أو `NEWER than this version`. |
| `applied migrations: n, latest known: <id>` | عدد الترحيلات في قاعدة البيانات، وأحدث ترحيل يعرفه هذا الإصدار. |
| `pending: …` | الترحيلات التي سيطبّقها هذا الإصدار. |
| `unknown (from a newer version): …` | الترحيلات التي طبّقها إصدار أحدث من ContextIndex. يرفض هذا الإصدار قاعدة البيانات. |
| `Project databases: n active, knowledge schema version of this build: v` | يظهر عندما تكون قاعدة بيانات الإدارة محدَّثة. وتظهر تحته كل قاعدة بيانات مشروع يختلف إصدار مخطط المعرفة المسجَّل لها: `<project> (<provider>): recorded schema version <v>`. |

رمز الخروج: `0`، أو **`2`** عندما تكون قاعدة البيانات من إصدار أحدث، لكي يتمكن برنامج نصي للنشر من التوقف قبل تشغيل إصدار قديم على قاعدة بيانات جديدة.

## migrate {#migrate}

ما يفعله التشغيل:

1. **يفحص** المخطط: الترحيلات المطبَّقة والمعلّقة وغير المعروفة. وتوقف الترحيلاتُ غير المعروفة التشغيلَ، فلا يحاول أبدًا الرجوع إلى إصدار أقدم.
2. يحصل على **قفل المخطط**: ملف قفل حصري `<database file>.schema.lock` في SQLite، وقفل استشاري على مستوى الجلسة في PostgreSQL. إذا كانت عملية أخرى تغيّر المخطط في الوقت نفسه، ينتظر انتهاءها لمدة تصل إلى `ContextIndex:Database:Migrations:LockTimeoutSeconds` (القيمة الافتراضية `120`)؛ وبعد ذلك يكون المخطط عادةً محدَّثًا ولا يتبقى ما يلزم تنفيذه.
3. **SQLite: ينشئ نسخة احتياطية متحقَّقًا منها** من قاعدة بيانات الإدارة و`keys/` و`database.json` في `<backups>/<timestamp>-pre-upgrade-<version>/`، ما لم يُستخدم `--skip-backup`. لا تُنفَّذ الترقية دون نسخة احتياطية متحقَّق منها (وينطبق ذلك أيضًا عند عدم كفاية المساحة على القرص؛ إذ توضّح الرسالة مقدار المساحة المطلوبة). أما **PostgreSQL** فيتطلب `--confirm-backup` بدلًا من ذلك.
4. يزيل **قفل ترحيل EF Core متقادمًا** خلّفته ترقية انقطعت (وهذا آمن، لأن الخطوة 2 تؤكد عدم وجود ترحيل آخر قيد التنفيذ).
5. **يطبّق الترحيلات**، كل منها في معاملة مستقلة، ويتحقق من النتيجة.
6. **قواعد بيانات المشاريع**: يفحص كل قاعدة بيانات مشروع نشطة ويرقّي القواعد ذات مخطط المعرفة الأقدم (ملفات SQLite بعد إنشاء نسخة متحقَّق منها في `<data>/projects/backups/`، وقواعد بيانات PostgreSQL فقط مع `--confirm-backup`). تُنفَّذ كل ترقية في معاملة واحدة تحت قفل.

المخرجات:

```text
Verified backup: /srv/contextindex/backups/20261122T211956Z-pre-upgrade-0.9.0
Applied 2 migration(s): 20261122005153_SearchQualityDays, 20261122170304_UsageBuckets
All project databases are at knowledge schema version 4.
```

أو، عندما لا توجد ترحيلات معلّقة، <span class="ci-msg">The management database is up to date.</span> تُطبع التحذيرات إلى stderr بالصيغة `warning: …`، مثل <span class="ci-msg">warning: The pre-upgrade backup was skipped (--skip-backup).</span>، و<span class="ci-msg">warning: ContextIndex did not back up the PostgreSQL database before upgrading it (backup confirmed by the
operator).</span>، و<span class="ci-msg">warning: Removed a stale EF Core migration lock left behind by an interrupted
upgrade.</span>

رموز الخروج: `0` عندما يكون كل شيء محدَّثًا؛ و`1` عند تعذّر فحص قاعدة بيانات مشروع أو ترقيتها؛ و`2` عند رفض قاعدة بيانات الإدارة أو تعذّر ترقيتها.

## الرسائل {#messages}

| الرسالة | السبب | الحل |
|---|---|---|
| <span class="ci-msg">error: Pending migrations: &lt;list&gt;. ContextIndex cannot back up PostgreSQL databases. Back up the management database and the project databases (pg_dump -Fc), then repeat with --confirm-backup.</span> | ترقية PostgreSQL دون `--confirm-backup`. | أنشئ نسخة احتياطية من كل قاعدة بيانات، ثم شغّل `contextindex migrate --confirm-backup`. |
| <span class="ci-msg">error: The management database was upgraded by a newer ContextIndex version: it contains migrations this version (&lt;version&gt;) does not know (&lt;list&gt;). Downgrading is not supported. Install the newer version again, or restore the backup made before the upgrade (see docs/UPGRADING.md, 'Rollback').</span> | يعمل إصدار أقدم مع قاعدة بيانات طُبّقت عليها ترحيلات. | استخدم الإصدار الأحدث، أو استعد النسخة الاحتياطية السابقة للترقية ([النسخ الاحتياطي والاستعادة](../installation/backup-and-restore.md)). |
| <span class="ci-msg">error: The configured database contains tables but no ContextIndex migration history. Use an empty database or the database of a ContextIndex installation.</span> | يشير الاتصال إلى قاعدة بيانات تطبيق آخر. | تحقّق من `ContextIndex__Database__ConnectionString`. |
| <span class="ci-msg">error: Not enough free disk space for the backup in &lt;dir&gt;: &lt;n&gt; MB needed, &lt;m&gt; MB available. Free space or set ContextIndex:Database:Migrations:BackupDirectory.</span> | لا تكفي المساحة لنسخة SQLite الاحتياطية. | حرّر مساحة، أو اجعل `ContextIndex__Database__Migrations__BackupDirectory` يشير إلى قرص آخر. |
| <span class="ci-msg">error: project '&lt;id&gt;' (&lt;provider&gt;): &lt;reason&gt;</span> و<span class="ci-msg">&lt;n&gt; project database(s) could not be checked or upgraded; the projects stay unavailable until this is fixed.</span> | يتعذّر الوصول إلى قاعدة بيانات مشروع، أو أنها من إصدار أحدث، أو تالفة، أو تستخدم PostgreSQL دون `--confirm-backup`. | أصلح السبب (الاتصال، أو تأكيد النسخ الاحتياطي) وشغّل `migrate` مجددًا. تعمل المشاريع الأخرى. |

## الإجراءات المعتادة {#typical-procedures}

**SQLite، تثبيت مباشر.** يُجري تطبيق الويب الترقية تلقائيًا عند بدء تشغيله. لتنفيذها مسبقًا، أوقف تطبيق الويب، ثم:

```bash
contextindex migrate status
contextindex migrate
```

**PostgreSQL.** أوقف كل عملية ContextIndex، وأنشئ نسخة احتياطية من قاعدة بيانات الإدارة وكل قاعدة بيانات مشروع، ثم شغّل أمر migrate من الإصدار الجديد:

```bash
pg_dump -Fc -f contextindex.dump contextindex
pg_dump -Fc -f ci_orders_3f2a9c1b07.dump ci_orders_3f2a9c1b07      # every project database
contextindex backup --management-only                               # keys/ and database.json
contextindex migrate --confirm-backup
```

**Docker مع PostgreSQL** (باستخدام CLI المضمَّن في الصورة الجديدة):

```bash
docker compose -f compose.release.yaml -f compose.release.postgres.yaml run --rm --entrypoint contextindex contextindex migrate --confirm-backup
```

**عمليات النشر المركزية**: شغّل `contextindex migrate --confirm-backup` مرة واحدة، خطوةً مستقلة (مهمة Kubernetes Job، أو خطوة نشر باستخدام الصورة الجديدة)، واضبط `ContextIndex__Database__Migrations__AutomaticUpgrade=Never` على مضيفات الويب، لكيلا يغيّر أي مثيل المخطط أثناء التحديث التدريجي.

تجد الإجراءات الكاملة، والتراجع، وقواعد التعامل مع الترقيات المنقطعة في [الترقية](../installation/upgrading.md).

:::warning[التراجع لا يلغي الترحيلات]

يرفض الإصدار الأقدم قاعدة بيانات طُبّقت عليها ترحيلات. يتطلب الرجوع استعادة النسخة الاحتياطية التي أُنشئت قبل الترقية، ثم بدء تشغيل الإصدار القديم.

:::

## صفحات ذات صلة {#related-pages}

- [الترقية](../installation/upgrading.md) و[النسخ الاحتياطي والاستعادة](../installation/backup-and-restore.md).
- [contextindex backup](./backup.md).
- [ترحيلات قاعدة البيانات](../developer-guide/database-migrations.md): إضافة ترحيل (للمساهمين).
- [مرجع CLI](./index.md#schema-rules): قواعد المخطط للأوامر الأخرى.

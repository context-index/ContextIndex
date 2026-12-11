---
title: "contextindex backup"
description: "نسخ احتياطية متحقَّق منها لقواعد بيانات SQLite أثناء تشغيلها، وحلقة المفاتيح وdatabase.json، وملف البيان، وفحص نسخة احتياطية باستخدام backup verify."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

ينشئ `contextindex backup` **نسخة متحقَّقًا منها ومتسقة** مما يحتاجه ContextIndex لاستعادة التثبيت: قاعدة بيانات الإدارة SQLite، وقواعد بيانات المشاريع SQLite، وحلقة مفاتيح Data Protection و`database.json`. يفحص `contextindex backup verify` هذه النسخة الاحتياطية لاحقًا.

```text
contextindex backup [--output <dir>] [--management-only]
contextindex backup verify <backup-directory>
```

| الخيار | القيمة الافتراضية | التأثير |
|---|---|---|
| `--output <dir>` | `ContextIndex:Database:Migrations:BackupDirectory`، وإلا `<data>/backups` | المجلد الذي يُنشأ فيه مجلد النسخة الاحتياطية. |
| `--management-only` | متوقف | استبعاد قواعد بيانات المشاريع SQLite (`<data>/projects/*.db`). أما قاعدة بيانات الإدارة و`keys/` و`database.json` فتُنسخ في كل الأحوال. |

يمكن أن يظل تطبيق الويب قيد التشغيل: تُنسخ قواعد البيانات أثناء تشغيلها باستخدام `VACUUM INTO` في SQLite، الذي يكتب لقطة متسقة.

## محتويات النسخة الاحتياطية {#what-is-in-a-backup}

مجلد باسم `<timestamp>-manual` (مثل `20261122T211956Z-manual`؛ تُضاف اللاحقة `-2` إلى نسخة احتياطية ثانية في الثانية نفسها) يحتوي على:

| المسار | المحتوى |
|---|---|
| `management/contextindex.db` | قاعدة بيانات الإدارة SQLite (المستخدمون، والأذونات، والمشاريع، والإعدادات، والتدقيق، …). لا تُضمَّن عند استخدام PostgreSQL. |
| `projects/*.db` | قواعد بيانات المشاريع SQLite (لا تُضمَّن مع `--management-only`). |
| `keys/` | حلقة مفاتيح Data Protection. تفك تشفير `database.json` وكلمات مرور الموصلات ومفاتيح توقيع OAuth. |
| `database.json` | اختيار قاعدة البيانات المحفوظ، إن وُجد. |
| `manifest.json` | إصدار التنسيق، والوقت، وإصدار المنتج، والسبب (`manual`)، والموفّر، وما إذا كانت قاعدة بيانات الإدارة مشمولة، والترحيلات المطبَّقة، وكل ملف مع قيمة SHA-256 وحجمه. ويشمل الملاحظات أيضًا. |

غير مضمَّن: النماذج، والمكوّنات الإضافية، ونسخ Git المرآتية، والتقارير (يمكن إعادة تنزيلها أو إنشائها)، والسجلات (`<data>/logs`)، و**قواعد بيانات PostgreSQL**.

كيفية الإنشاء: تُكتب النسخة الاحتياطية في `<name>.partial`، ويُقيَّد الوصول إليها بالمستخدم الحالي، ولا تُعاد تسميتها إلا بعد التحقق من كل نسخة (`PRAGMA integrity_check`، ومطابقة سجل ترحيلات النسخة لسجل قاعدة البيانات). لذلك لا تُعدّ النسخة الاحتياطية التي انقطع إنشاؤها نسخة مكتملة أبدًا. وتُفحص المساحة الحرة قبل البدء.

المخرجات:

```text
Backup created and verified: /srv/contextindex/backups/20261122T211956Z-manual
  3 file(s); management database included: yes; SQLite project databases: 1
The backup contains the Data Protection key ring (secrets): store it as securely as the data directory.
```

تليها ملاحظات من ملف البيان في أسطر بالتنسيق `note: …`:

| ملاحظة | متى |
|---|---|
| <span class="ci-msg">note: The PostgreSQL management database and PostgreSQL project databases are NOT included. Back them up with pg_dump.</span> | عندما تكون قاعدة بيانات الإدارة من نوع PostgreSQL. |
| <span class="ci-msg">note: No key ring (keys/) existed.</span> | عندما لا يكون مجلد `keys/` قد أُنشئ بعد. |

:::danger[النسخة الاحتياطية حساسة بقدر دليل البيانات]

تفك حلقة المفاتيح تشفير الأسرار المخزَّنة. احمِ النسخ الاحتياطية بالقدر نفسه الذي تحمي به دليل البيانات ذاته، واحتفظ بها دائمًا مع نسخ قواعد البيانات: فقاعدة البيانات التي تفتقر إلى `keys/` المطابق لها لا يمكنها فك تشفير `database.json` أو كلمات مرور الموصلات أو مفاتيح OAuth. لا تُحذف النسخ الاحتياطية تلقائيًا أبدًا؛ احذف النسخ القديمة بنفسك (`<data>/backups`، `<data>/projects/backups`).

:::

### مع PostgreSQL {#with-postgresql}

لا يستطيع ContextIndex إنشاء نسخ احتياطية من PostgreSQL بنفسه. استخدم `pg_dump` (أو النسخ الاحتياطية والاستعادة إلى نقطة زمنية في منصتك) لقاعدة بيانات الإدارة وكل قاعدة بيانات مشروع، وشغّل `contextindex backup --management-only` لنسخ `keys/` و`database.json`:

```bash
pg_dump -Fc -f contextindex.dump contextindex
contextindex backup --management-only
```

## backup verify {#backup-verify}

يفحص النسخة الاحتياطية بمقارنتها بملف بيانها: يتأكد من وجود كل ملف ومن مطابقة قيمة SHA-256 له للقيمة المسجَّلة، واجتياز كل نسخة SQLite لفحص السلامة، ومطابقة سجل ترحيلات نسخة قاعدة بيانات الإدارة للسجل المدوَّن في ملف البيان. يعمل مع الإصدار الذي أنشأ النسخة الاحتياطية والإصدارات الأحدث، لذا يمكنك فحص نسخة احتياطية قبل استعادتها.

```text
Backup verified: 3 file(s), created 2026-11-22 21:19:56Z by ContextIndex 0.9.0 (manual).
```

| الرسالة | رمز الخروج | السبب |
|---|---|---|
| <span class="ci-msg">error: Usage: contextindex backup verify &lt;backup-directory&gt;</span> | `2` | لم يُحدَّد مجلد. |
| <span class="ci-msg">error: &lt;dir&gt; is not a ContextIndex backup (no manifest.json).</span> | `2` | مجلد غير صحيح (حدّد مجلد النسخة الاحتياطية نفسه، لا `backups/`)، أو مجلد `.partial` غير مكتمل. |
| <span class="ci-msg">error: The backup manifest is empty.</span> | `2` | ملف البيان تالف. |
| <span class="ci-msg">error: The backup is incomplete: &lt;file&gt; is missing.</span> | `2` | حُذف ملف. |
| <span class="ci-msg">error: &lt;file&gt; was modified after the backup was made.</span> | `2` | قيمة التجزئة مختلفة. |
| <span class="ci-msg">error: The management database copy does not match the migration history recorded in the manifest.</span> | `2` | استُبدلت نسخة قاعدة البيانات أو تلفت. |

## أخطاء النسخ الاحتياطي {#backup-errors}

| الرسالة | الحل |
|---|---|
| <span class="ci-msg">error: Not enough free disk space for the backup in &lt;dir&gt;: &lt;n&gt; MB needed, &lt;m&gt; MB available. Free space or set ContextIndex:Database:Migrations:BackupDirectory.</span> | حرّر مساحة، أو استخدم `--output` على قرص آخر. |
| <span class="ci-msg">error: The backup copy does not contain the same migration history as the database.</span> | تعذّر التحقق من النسخة؛ ولم يُحتفظ بأي شيء. شغّل الأمر مجددًا، وافحص القرص. |

## أمثلة {#examples}

```bash
contextindex backup
contextindex backup --output /mnt/backup/contextindex
contextindex backup verify /mnt/backup/contextindex/20261122T211956Z-manual
```

PowerShell:

```powershell
contextindex backup --output E:\Backups\ContextIndex
contextindex backup verify E:\Backups\ContextIndex\20261122T211956Z-manual
```

Docker (تُحفَظ النسخة الاحتياطية في وحدة تخزين البيانات):

```bash
docker compose -f compose.release.yaml exec contextindex contextindex backup
```

تجري الاستعادة بنسخ الملفات بعد إيقاف جميع العمليات، وتجد الخطوات في [النسخ الاحتياطي والاستعادة](../installation/backup-and-restore.md).

## صفحات ذات صلة {#related-pages}

- [النسخ الاحتياطي والاستعادة](../installation/backup-and-restore.md) و[الترقية](../installation/upgrading.md).
- [contextindex migrate](./migrate.md): النسخ الاحتياطي التلقائي قبل الترقية.
- [دليل البيانات](../administration/data-directory.md).

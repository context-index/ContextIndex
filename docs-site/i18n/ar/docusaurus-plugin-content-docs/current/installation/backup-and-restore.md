---
title: "النسخ الاحتياطي والاستعادة"
description: "ما ينبغي نسخه احتياطيًا، والأمران contextindex backup وbackup verify، وتفريغات PostgreSQL، ووحدات تخزين Docker، والنسخ الاحتياطية المجدولة، والاستعادة على الجهاز نفسه أو على جهاز آخر."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

يمكن دائمًا إعادة بناء المعرفة في ContextIndex من المصادر بإعادة الفهرسة. أما ما لا يمكن إعادة بنائه فهو **المستخدمون والأذونات
ومفاتيح API والإعدادات وتعريفات المشاريع وسجل التدقيق** و**المفاتيح** التي تُشفّر كلمات المرور. احتفظ بنسخة احتياطية منها.

## ما ينبغي نسخه احتياطيًا {#what-to-back-up}

| الجزء | الموقع | مشمول في `contextindex backup` |
|---|---|---|
| قاعدة بيانات الإدارة (المستخدمون، الأذونات، المشاريع، الإعدادات، التدقيق، …) | SQLite في `<data>/contextindex.db`، أو قاعدة بيانات PostgreSQL | SQLite: **نعم**. PostgreSQL: **لا**، استخدم `pg_dump` |
| قواعد بيانات معرفة المشاريع | SQLite في `<data>/projects/*.db`، أو قواعد بيانات PostgreSQL باسم `ci_<project>_<hash>` | SQLite: **نعم**. PostgreSQL: **لا** |
| حلقة المفاتيح | `<data>/keys/` | **نعم**. تُستخدم لفك تشفير `database.json` وكلمات مرور قواعد البيانات المحفوظة ومفاتيح توقيع OAuth وملفات تعريف ارتباط تسجيل الدخول. |
| اختيار قاعدة البيانات | `<data>/database.json` (سلسلة اتصال مشفّرة) | **نعم** |
| نماذج التضمين والمحادثة | `<data>/models`، `<data>/chat-models` | لا: يمكن تنزيلها مجددًا |
| مرفقات المحادثة | `<data>/chat-attachments` | لا: انسخ المجلد بنفسك إذا لزم الاحتفاظ بها |
| المكوّنات الإضافية ونسخ Git المرآتية والتقارير | `<data>/plugins`، `git-mirrors`، `reports` | لا: يمكن إعادة إنشائها |
| بيانات المكوّنات الإضافية (ساعة الترخيص وقيم المكوّنات الإضافية الأخرى؛ توجد نسخة ثانية في قاعدة بيانات الإدارة) | `<data>/plugin-data` | لا |
| السجلات ([مخزن السجلات](../administration/observability#local-log-store)) | `<data>/logs`، أو المجلد المختار في صفحة قابلية الرصد | لا: انسخها بنفسك إذا كان عليك الاحتفاظ بها |
| شهادة PFX لحلقة المفاتيح، إذا أعددت واحدة (Linux، macOS) | الموقع الذي يشير إليه `ContextIndex:DataProtection:CertificatePath` | لا: احتفظ بها مع النسخ الاحتياطية |
| إعداداتك (متغيرات البيئة، `appsettings.json`، `.env`) | خارج دليل البيانات | لا |

:::danger[احتفظ بحلقة المفاتيح مع قواعد البيانات]

لا يمكن لنسخة احتياطية لا تحتوي على مجلد `keys/` المطابق فك تشفير `database.json` أو كلمات مرور قواعد البيانات المحفوظة أو مفاتيح OAuth.
والنسخة الاحتياطية التي **تحتوي** على حلقة المفاتيح لها درجة حساسية دليل البيانات نفسه: خزّنها مشفّرة وقيّد الوصول إليها. لا تُضمَّن النسخ الاحتياطية
في حزم التشخيص مطلقًا.

:::

## `contextindex backup` {#contextindex-backup}

```bash
contextindex backup [--output <folder>] [--management-only]
```

ينشئ الأمر **نسخة متسقة أثناء التشغيل**: يمكن لمضيف الويب الاستمرار في العمل. تُنسخ قواعد بيانات SQLite باستخدام `VACUUM INTO` (نسخة نظيفة من
قاعدة بيانات قيد الاستخدام)، وتُنسخ حلقة المفاتيح و`database.json`، ويُسجَّل كل ملف مع قيمة SHA-256 وحجمه في `manifest.json`،
إلى جانب إصدار المنتج وعمليات ترحيل قاعدة البيانات المطبّقة وملاحظات مثل *قواعد بيانات PostgreSQL غير مشمولة*. تُكتب النسخة الاحتياطية
باسم `<name>.partial` ولا يُغيَّر اسمها إلا بعد التحقق منها.

```text
$ contextindex backup
Backup created and verified: /home/me/.local/share/contextindex/backups/20261122T081500Z-manual
  14 file(s); management database included: yes; SQLite project databases: 6
The backup contains the Data Protection key ring (secrets): store it as securely as the data directory.
```

| الخيار | التأثير |
|---|---|
| `--output <folder>` | الموقع الذي يُنشأ فيه مجلد النسخة الاحتياطية. الافتراضي: `<data>/backups` (أو `ContextIndex:Database:Migrations:BackupDirectory`). |
| `--management-only` | قاعدة بيانات الإدارة وحلقة المفاتيح و`database.json` فقط، دون قواعد بيانات المشاريع. مع PostgreSQL: حلقة المفاتيح و`database.json`، مع ملاحظة أن بيانات PostgreSQL غير مشمولة. |

يبدو مجلد النسخة الاحتياطية كما يلي:

```text
20261122T081500Z-manual/
├── management/contextindex.db
├── projects/<project-id>-<hash>.db   (one per SQLite project database)
├── keys/
├── database.json                      (if present)
└── manifest.json
```

تُنشأ نسخ احتياطية تلقائيًا قبل الترقية، وتُسمّى `<timestamp>-pre-upgrade-<version>`. **لا تُحذف النسخ الاحتياطية
تلقائيًا مطلقًا**: احذف النسخ القديمة في `<data>/backups` و`<data>/projects/backups` بنفسك.

شغّل CLI باستخدام **دليل البيانات نفسه والحساب نفسه** اللذين يستخدمهما مضيف الويب (راجع [Linux](./linux#3-install-as-a-server-systemd-system-service)
و[Windows](./windows#run-as-a-windows-service))؛ وإلا فسينسخ دليل بيانات آخر احتياطيًا، وقد يكون فارغًا.

### التحقق من نسخة احتياطية {#verify-a-backup}

```bash
contextindex backup verify <backup-folder>
# Backup verified: 14 file(s), created 2026-11-22 08:15:00Z by ContextIndex <version> (manual).
```

يفحص الأمر كل قيمة تجزئة وسلامة ملفات SQLite وسجل ترحيل قاعدة البيانات المسجَّل. تحقّق من النسخ بعد نقلها إلى
وسيط تخزين آخر.

### النسخ الاحتياطية المجدولة {#scheduled-backups}

**Linux (باستخدام cron، وبحساب مستخدم الخدمة):**

```bash
# /etc/cron.d/contextindex-backup: every night at 02:30
30 2 * * * contextindex env ContextIndex__DataDirectory=/var/lib/contextindex /opt/contextindex/current/cli/contextindex backup --output /srv/backups/contextindex
```

**Windows (باستخدام مجدول المهام، وبحساب المستخدم الذي يشغّل ContextIndex):**

```powershell
$cli = "$env:LOCALAPPDATA\Programs\ContextIndex\contextindex-<version>-win-x64\cli\contextindex.exe"
$action  = New-ScheduledTaskAction -Execute $cli -Argument 'backup --output C:\Backups\ContextIndex'
$trigger = New-ScheduledTaskTrigger -Daily -At 2:30am
Register-ScheduledTask -TaskName 'ContextIndex backup' -Action $action -Trigger $trigger
```

احذف مجلدات النسخ الاحتياطية القديمة وفق سياسة الاحتفاظ المعتادة لديك، وانسخها إلى جهاز أو وسيط آخر.

## PostgreSQL {#postgresql}

لا ينسخ ContextIndex قواعد بيانات PostgreSQL احتياطيًا. انسخ قاعدة بيانات الإدارة **وكل قاعدة بيانات مشروع** احتياطيًا باستخدام `pg_dump`، أو
استخدم النسخ الاحتياطية التي توفرها منصتك أو الاستعادة إلى نقطة زمنية محددة:

```bash
# the databases of this installation
psql -U contextindex -d postgres -Atc "select datname from pg_database where datname = 'contextindex' or datname like 'ci_%'"
# one dump per database (custom format)
for db in $(psql -U contextindex -d postgres -Atc "select datname from pg_database where datname = 'contextindex' or datname like 'ci_%'"); do
  pg_dump -U contextindex -Fc -f "$db.dump" "$db"
done
# and the key ring and database.json of the data directory
contextindex backup --management-only
```

تُعرض أسماء قواعد بيانات المشاريع أيضًا ضمن «الإدارة ← اتصالات قواعد البيانات ← قواعد بيانات المشاريع».

## Docker {#docker}

**SQLite** (`compose.release.yaml`): تُكتب النسخة الاحتياطية في وحدة تخزين البيانات؛ انسخها إلى خارجها:

```bash
docker compose -f compose.release.yaml exec contextindex contextindex backup
docker compose -f compose.release.yaml cp contextindex:/data/backups ./contextindex-backups
```

**طبقة PostgreSQL الإضافية:** أنشئ تفريغات لقواعد البيانات من حاوية `postgres` (المستخدم الفائق هو `postgres` في وحدات التخزين المنشأة باستخدام
الملفات الحالية، و`contextindex` في الوحدات الأقدم)، وانسخ حلقة المفاتيح الموجودة في وحدة تخزين البيانات احتياطيًا:

```bash
F="-f compose.release.yaml -f compose.release.postgres.yaml"
docker compose $F exec -T postgres pg_dump -U postgres -Fc contextindex > contextindex.dump    # and every ci_* database
docker compose $F exec contextindex contextindex backup --management-only
docker compose $F cp contextindex:/data/backups ./contextindex-backups
```

**وحدات التخزين كاملةً** (مثلًا قبل تغيير ينطوي على مخاطر)، مع إيقاف الحاويات:

```bash
docker compose -f compose.release.yaml stop
docker run --rm -v <project>_contextindex-data:/data -v "$PWD":/backup alpine tar -czf /backup/contextindex-data.tgz -C /data .
docker compose -f compose.release.yaml start
```

يعرض `docker volume ls` أسماء وحدات التخزين الدقيقة (يضيف Compose اسم المشروع كبادئة لها، ويكون عادةً اسم المجلد).

## الاستعادة {#restore}

### على الجهاز نفسه (SQLite) {#on-the-same-machine-sqlite}

1. أوقف كل عمليات ContextIndex (مضيف الويب وCLI وخوادم MCP التي يشغّلها وكلاء البرمجة).
2. تحقّق من النسخة الاحتياطية: `contextindex backup verify <backup-folder>`.
3. انسخ الملفات إلى مواقعها الأصلية واحذف ملفات WAL القديمة:

   ```bash
   cp <backup-folder>/management/contextindex.db <data>/contextindex.db
   rm -f <data>/contextindex.db-wal <data>/contextindex.db-shm
   cp <backup-folder>/projects/*.db <data>/projects/          # remove their -wal and -shm files in <data>/projects as well
   cp -r <backup-folder>/keys/. <data>/keys/
   cp <backup-folder>/database.json <data>/                    # if present
   ```

4. شغّل **الإصدار نفسه** الذي أنشأ النسخة الاحتياطية (أو إصدارًا أحدث؛ إذ يرفض الإصدار الأقدم قاعدة بيانات أحدث).

تُفقد التغييرات التي أُجريت بعد إنشاء النسخة الاحتياطية. وتُحدَّث المشاريع التي تغيّرت منذ ذلك الحين عند تشغيل الفهرسة التالي لها.

### PostgreSQL {#postgresql-restore}

أوقف كل العمليات، ثم استعد كل تفريغ، مثلًا:

```bash
pg_restore -U contextindex --clean --if-exists -d contextindex contextindex.dump
pg_restore -U contextindex --clean --if-exists -d ci_orders_3f2a9c1b07 ci_orders_3f2a9c1b07.dump
```

إذا كانت قاعدة البيانات لم تعد موجودة، فأنشئها أولًا واجعل مستخدم التهيئة مالكًا لها:
`createdb -U contextindex ci_orders_3f2a9c1b07` (يأتي pgvector من `template1`). استعد `keys/` و`database.json` من النسخة الاحتياطية المنشأة باستخدام
`--management-only` عند الحاجة، ثم شغّل ContextIndex.

### على جهاز آخر {#restore-on-another-machine}

1. ثبّت الإصدار نفسه من ContextIndex (أو إصدارًا أحدث).
2. استعد دليل البيانات كما سبق، إلى دليل البيانات على الجهاز الجديد (أو اضبط `ContextIndex__DataDirectory` ليشير إلى
   المجلد المستعاد).
3. استعد إعداداتك (متغيرات البيئة و`.env`)، وعلى Linux وmacOS، شهادة PFX لحلقة المفاتيح.
4. افحص **مجلدات المصادر**: تُخزَّن مساراتها كما كانت على الجهاز القديم. إذا كانت المصادر في موقع آخر الآن، فغيّر
   مسارات المجلدات في المشاريع (للمسؤولين فقط)، ثم فهرِس.

:::warning[Windows: حلقة المفاتيح مرتبطة بالحساب]

على Windows، تُحمى حلقة المفاتيح باستخدام DPAPI لحساب المستخدم الذي يشغّل ContextIndex. ولا يمكن فك تشفيرها على جهاز آخر أو تحت
حساب آخر: يتعيّن على الجميع تسجيل الدخول مجددًا، ولا يمكن قراءة كلمات مرور قواعد البيانات المحفوظة ولا ملف `database.json` المشفّر (عند
اختيار قاعدة بيانات إدارة من نوع PostgreSQL أثناء الإعداد). أدخل اتصال PostgreSQL مجددًا (أو اضبطه عبر
الإعدادات) واحفظ كلمة المرور مرة أخرى ضمن «اتصالات قواعد البيانات». على Linux وmacOS، استخدم شهادة PFX
(`ContextIndex:DataProtection:CertificatePath`) لجعل حلقة المفاتيح قابلة للنقل ومشفّرة.

:::

## اختبار النسخ الاحتياطية {#test-your-backups}

استعد نسخة احتياطية على جهاز اختبار (أو في دليل بيانات مؤقت باستخدام `--data`) من حين إلى آخر، ثم سجّل الدخول. النسخة الاحتياطية التي
لم تُستعد مطلقًا ليست سوى أمل، وليست نسخة احتياطية.

```bash
contextindex info --data /tmp/ci-restore-test     # after copying a backup into /tmp/ci-restore-test
```

## صفحات ذات صلة {#related-pages}

- [الترقية](./upgrading)
- [contextindex backup](../cli/backup)
- [دليل البيانات](../administration/data-directory)
- [إزالة التثبيت](./uninstall)

---
title: "إزالة التثبيت"
description: "إزالة ContextIndex: إيقافه، وإزالة البرنامج، وتحديد مصير دليل البيانات والنماذج والنسخ الاحتياطية وقواعد بيانات PostgreSQL ووحدات تخزين Docker."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

تتكوّن إزالة تثبيت ContextIndex من جزأين مستقلين: إزالة **البرنامج** (مجلد أو حاوية)، وإزالة
**البيانات** إذا أردت (دليل البيانات وقواعد بيانات PostgreSQL ووحدات تخزين Docker). يمكنك إزالة البرنامج في أي وقت دون فقدان البيانات:
فعند تثبيته لاحقًا باستخدام دليل البيانات نفسه، تتابع من حيث توقفت. **لا تُمس مجلدات المصادر مطلقًا**: فـ ContextIndex يكتفي
بقراءتها.

:::tip[أنشئ نسخة احتياطية أولًا إذا كنت تتوقع العودة إليه]

يحفظ `contextindex backup` المستخدمين والإعدادات والمشاريع وحلقة المفاتيح. راجع [النسخ الاحتياطي والاستعادة](./backup-and-restore).

:::

## 1. إيقاف ContextIndex {#1-stop-contextindex}

| طريقة التثبيت | الإيقاف وإزالة التشغيل التلقائي |
|---|---|
| التشغيل اليدوي | أغلق نافذة وحدة التحكم أو اضغط على <kbd>Ctrl</kbd>+<kbd>C</kbd>. |
| مهمة مجدولة في Windows | `Stop-ScheduledTask ContextIndex; Unregister-ScheduledTask ContextIndex -Confirm:$false` (وكذلك `'ContextIndex backup'` إذا أنشأتها) |
| خدمة Windows | نفّذ `contextindex service uninstall` في طرفية بصلاحيات المسؤول (يُوقف الخدمة ويزيلها؛ ويُحتفظ بدليل البيانات `C:\ProgramData\ContextIndex`). إذا أعددت الخدمة باستخدام برنامج تغليف، فأزلها بأدوات ذلك البرنامج. |
| خدمة مستخدم في Linux | `systemctl --user disable --now contextindex; rm ~/.config/systemd/user/contextindex.service` |
| خدمة نظام في Linux | `sudo contextindex service uninstall`، أو يدويًا باستخدام `sudo systemctl disable --now contextindex; sudo rm /etc/systemd/system/contextindex.service; sudo systemctl daemon-reload`. يبقى مستخدم الخدمة `contextindex` والمجلد `/var/lib/contextindex`: نفّذ `sudo userdel contextindex`، واحذف دليل البيانات كما هو موضح أدناه. |
| وكيل تشغيل في macOS | `launchctl bootout gui/$(id -u)/org.contextindex.web; rm ~/Library/LaunchAgents/org.contextindex.web.plist` |
| خدمة launchd خلفية في macOS | `sudo contextindex service uninstall`، أو يدويًا باستخدام `sudo launchctl bootout system/local.contextindex; sudo rm /Library/LaunchDaemons/local.contextindex.plist`. يبقى مستخدم الخدمة `_contextindex` والمجلدان `/Library/Application Support/ContextIndex` و`/Library/Logs/ContextIndex`: نفّذ `sudo dscl . -delete /Users/_contextindex; sudo dscl . -delete /Groups/_contextindex`، واحذف دليل البيانات كما هو موضح أدناه. |
| Docker | `docker compose -f compose.release.yaml down` (أضف طبقة PostgreSQL الإضافية إذا كنت تستخدمها) |

أزل ContextIndex أيضًا من إعدادات MCP لدى وكلاء البرمجة (في Claude Code: `claude mcp remove contextindex`)، وإلا فسيحاولون
تشغيل `contextindex mcp`.

## 2. إزالة البرنامج {#2-remove-the-program}

احذف المجلد الذي استخرجت الأرشيف فيه (جميع الإصدارات):

| المنصة | المجلد المعتاد |
|---|---|
| Windows | `%LOCALAPPDATA%\Programs\ContextIndex\` |
| Linux | `~/.local/opt/contextindex-<version>-<platform>/`، أو `/opt/contextindex/` على الخادم |
| macOS | `~/Applications/ContextIndex/` |

ثم أزل ما أضفته من أجله: إدخال مجلد `cli` في `PATH` (في Windows: *تحرير متغيرات البيئة لحسابك*)،
والرابط الرمزي `~/.local/bin/contextindex`، ومتغيرات البيئة `ContextIndex__*`، والمجلد `/etc/contextindex/` ومستخدم الخدمة
(`sudo userdel contextindex`) على الخادم.

لا يكتب ContextIndex أي إدخالات في سجل Windows، ولا يثبّت برامج تشغيل، ولا يضيف خدمات نظام من تلقاء نفسه. في Docker، أزل الصورة باستخدام
`docker image rm ghcr.io/context-index/contextindex:<version>`.

## 3. إزالة البيانات (اختياري) {#3-remove-the-data-optional}

:::danger[لا يمكن التراجع عن هذا الإجراء]

تؤدي إزالة دليل البيانات إلى حذف جميع المستخدمين ومفاتيح API والإعدادات والمشاريع والفهارس والنماذج المنزّلة و**النسخ الاحتياطية** المخزّنة
فيه، وكذلك حلقة المفاتيح التي تفك تشفيرها. لا يمكن فك تشفير النسخ الاحتياطية المخزّنة في مكان آخر دون نسخة من حلقة المفاتيح تلك.

:::

### دليل البيانات {#the-data-directory}

| المنصة | دليل البيانات الافتراضي |
|---|---|
| Windows | `%LOCALAPPDATA%\ContextIndex` |
| macOS | `~/Library/Application Support/ContextIndex` |
| Linux | `$XDG_DATA_HOME/contextindex` أو `~/.local/share/contextindex` (`/var/lib/contextindex` في بنية مجلدات الخادم) |
| موقع آخر | الموقع الذي كان يشير إليه `ContextIndex__DataDirectory` أو `CONTEXTINDEX_DATA` |

يعرض `contextindex info` دليل البيانات قبل إزالة البرنامج. يحتوي المجلد على ما يلي:

| المجلد أو الملف | المحتوى | الحجم |
|---|---|---|
| `contextindex.db` (+ `-wal`، `-shm`) | قاعدة بيانات الإدارة (SQLite) | صغير إلى متوسط |
| `projects/` | قواعد بيانات المشاريع SQLite ونسخها السابقة للترقية | الجزء الأكبر: يصل إلى عدة GB لكل مشروع كبير |
| `models/`، `chat-models/` | نماذج التضمين (من 135 MB إلى 2.4 GB لكل نموذج) ونماذج المحادثة (من 0.5 إلى 4.7 GB لكل نموذج) | كبير |
| `backups/` | نسخ احتياطية ينشئها `contextindex backup` ونسخ احتياطية تُنشأ قبل الترقيات | نسخة من قواعد البيانات لكل نسخة احتياطية |
| `keys/`، `database.json` | حلقة المفاتيح واختيار قاعدة البيانات | صغير جدًا |
| `logs/` | [مخزن السجلات](../administration/observability#local-log-store): سجل التطبيق وسجل الأمان | يكبر ما لم تُضبط حدود |
| `git-mirrors/`، `plugins/`، `plugin-data/`، `plugin-native/`، `reports/`، `updates/`، `certificates/`، `locks/` | نسخ مرآة من المستودعات البعيدة، ومكوّنات إضافية، وتقارير، وأرشيفات التحديثات المنزّلة، وشهادات، وملفات قفل | متغيّر |

يمكن ضبط بعض المواقع خارج دليل البيانات؛ تحقّق في إعداداتك من `ContextIndex:Chat:ModelsDirectory`،
و`ContextIndex:Storage:SqliteDirectory`، و`ContextIndex:Database:Migrations:BackupDirectory`، و`ContextIndex:Updates:DownloadDirectory`،
و`ContextIndex:Plugins:Directory`.

```powershell
# Windows
Remove-Item -Recurse -Force "$env:LOCALAPPDATA\ContextIndex"
```

```bash
# Linux (personal installation) / macOS
rm -rf ~/.local/share/contextindex
rm -rf ~/Library/Application\ Support/ContextIndex
```

**النماذج فقط:** لتحرير مساحة مع الاحتفاظ بكل شيء آخر، احذف النماذج من «الذكاء الاصطناعي ← النماذج والتضمينات» و«الذكاء الاصطناعي ← نماذج الذكاء الاصطناعي المحلية»
(أو باستخدام `contextindex models delete <model>`)؛ ويمكن تنزيلها مجددًا.

### قواعد بيانات PostgreSQL {#postgresql-databases}

عند استخدام PostgreSQL، تكون البيانات على الخادم، لا في دليل البيانات. اعرض قائمة قواعد بيانات هذا التثبيت:

```sql
SELECT datname FROM pg_database WHERE datname = 'contextindex' OR datname LIKE 'ci\_%';
```

`contextindex` هو الاسم الافتراضي لقاعدة بيانات الإدارة (قد يختلف الاسم لديك)؛ أما `ci_<project>_<hash>` فهي قواعد بيانات المشاريع،
بما فيها قواعد بيانات المشاريع المحذوفة، التي يحتفظ بها ContextIndex حتى يزيلها مسؤول. احذفها باسم مستخدم فائق أو
باسم مالكها، واحذف الأدوار أيضًا إذا لم يكن أحد آخر يستخدمها:

```sql
DROP DATABASE "ci_orders_3f2a9c1b07";     -- once per project database
DROP DATABASE contextindex;
DROP ROLE contextindex_runtime;           -- if you created a runtime role
DROP ROLE contextindex;
```

تحقّق أولًا من أن قواعد البيانات ذات البادئة `ci_` تخص هذا التثبيت: فقد تتشارك عدة تثبيتات خادمًا واحدًا.

### وحدات تخزين Docker {#docker-volumes}

```bash
docker compose -f compose.release.yaml down --volumes                                         # SQLite: data and models
docker compose -f compose.release.yaml -f compose.release.postgres.yaml down --volumes        # also the PostgreSQL volume
```

يزيل `--volumes` وحدات التخزين المسماة التابعة لمشروع Compose (`contextindex-data`، `contextindex-models`، `contextindex-postgres`).
ودونه يحتفظ بها `down`، ويُتابع أي تشغيل لاحق باستخدام `up` بالبيانات نفسها.

## آثار أخرى {#other-traces}

| العنصر | الموقع | الإزالة |
|---|---|---|
| ملفات تعريف الارتباط في المتصفح والإعدادات المحفوظة للموقع `127.0.0.1:5184` | متصفحك | احذف بيانات الموقع في المتصفح إذا أردت. |
| إعدادات عميل MCP | `.mcp.json`، `.vscode/mcp.json`، `.cursor/mcp.json`، `claude_desktop_config.json`، إعدادات Claude Code | أزل إدخال `contextindex`. |
| مفاتيح API ورموز OAuth الممنوحة للوكلاء على أجهزة أخرى | إعدادات هؤلاء الوكلاء | أزلها؛ فهي لن تعمل بعد إزالة الخادم على أي حال. |
| السجلات | `<data>/logs/` (يُزال مع دليل البيانات ما لم يُختر مجلد آخر)، وحدة التحكم، وسجل systemd، و`~/Library/Logs/ContextIndex.log` (إذا أعددته)، وسجل Docker | احذف ملف السجل إذا أنشأت واحدًا. |

## صفحات ذات صلة {#related-pages}

- [النسخ الاحتياطي والاستعادة](./backup-and-restore)
- [دليل البيانات](../administration/data-directory)

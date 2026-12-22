---
title: "التثبيت"
description: "اختر طريقة تثبيت ContextIndex: أرشيف إصدار لكل منصة، أو Docker، أو SQLite أو PostgreSQL؛ وما يُثبَّت وأين."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

يُثبَّت ContextIndex بحزمة تثبيت أصلية (Windows وmacOS وDebian وUbuntu وFedora وRHEL)، أو باستخراج أرشيف، أو بتشغيل حاوية. لا يحتاج الأرشيف إلى برنامج تثبيت،
ولا إلى إدخال في سجل النظام، ولا إلى تغيير على مستوى النظام: البرنامج عبارة عن مجلد، وكل ما يخزّنه موجود في **دليل البيانات**.

## اختر طريقة التثبيت {#choose-your-installation}

| الحالة | التثبيت | قاعدة البيانات | الوضع |
|---|---|---|---|
| حاسوبك الشخصي بنظام Windows | [Windows](./installation/windows) | [SQLite](./installation/sqlite) | محلي |
| محطة عملك بنظام Linux | [Linux](./installation/linux) | SQLite | محلي |
| جهاز Mac بمعالج Apple Silicon | [macOS](./installation/macos) | SQLite | محلي |
| تجربة سريعة، أو إذا كنت تستخدم الحاويات عادةً | [Docker](./installation/docker) | SQLite | محلي |
| خادم لفريق | [Linux](./installation/linux) مع خدمة systemd، أو [Docker](./installation/docker) مع طبقة PostgreSQL الإضافية | [PostgreSQL مع pgvector](./installation/postgresql) | [مركزي](./administration/deployment-modes) |

توفّر جميع طرق التثبيت الميزات نفسها. يتوفّر تسريع GPU لمحادثة الذكاء الاصطناعي المحلية فقط في أرشيفات الإصدار لنظامَي Windows x64 وLinux x64 (راجع [متطلبات النظام](./getting-started/system-requirements#gpu-optional))؛ أما على Windows ARM64 فتعمل المحادثة على CPU. ولا يتوفر لأجهزة Mac بمعالجات Intel إلا [وكيل العميل](./installation/client-agent) دون الخادم
([Windows ARM64 وأجهزة Mac بمعالجات Intel](./getting-started/system-requirements#windows-arm64-and-intel-macs)).

## ما الذي يُثبَّت وأين {#what-is-installed-where}

| الجزء | الموقع | هل يُستبدل عند الترقية |
|---|---|---|
| البرنامج: `web/` (مضيف الويب) و`cli/` (أداة سطر الأوامر وخادم MCP المحلي) | المجلد الذي تستخرج الأرشيف فيه، أو صورة الحاوية | نعم: مجلد جديد لكل إصدار |
| البيانات: قواعد البيانات، وحلقة المفاتيح، والنماذج، ونسخ Git المرآتية، والمكوّنات الإضافية، والنسخ الاحتياطية | [دليل البيانات](./administration/data-directory) | لا: تبقى وتُرقّى في مكانها |
| قواعد بيانات PostgreSQL (عند استخدام PostgreSQL فقط) | خادم PostgreSQL لديك | لا: تُرقّى باستخدام `contextindex migrate --confirm-backup` |

دليل البيانات الافتراضي:

| المنصة | دليل البيانات |
|---|---|
| Windows | `%LOCALAPPDATA%\ContextIndex` |
| macOS | `~/Library/Application Support/ContextIndex` |
| Linux | `$XDG_DATA_HOME/contextindex`، وإلا فالمسار `~/.local/share/contextindex` |
| Docker | `/data` داخل الحاوية (وحدة التخزين `contextindex-data`) |

يعتمد المسار الافتراضي على **حساب المستخدم** الذي يشغّل ContextIndex. لاستخدام مجلد آخر، عيّن متغير البيئة
`ContextIndex__DataDirectory` (أو `CONTEXTINDEX_DATA`) لمضيف الويب **وكذلك** لأداة CLI وخادم MCP، أو مرّر `--data <folder>`
إلى أداة CLI.

## حزم التثبيت {#installer-packages}

لـ**جهاز واحد يشغّل ContextIndex بصورة دائمة**، تُعدّ حزمة التثبيت أبسط طريقة: فهي تثبّت البرنامج، وتضيف الأمر
`contextindex` إلى `PATH`، وتسجّل الخدمة وتشغّلها (`contextindex service install`). يتضمن كل إصدار هذه
الحزم إلى جانب الأرشيفات:

| الملف | مخصّص لـ | موضع التثبيت |
|---|---|---|
| `contextindex-<version>-win-x64.msi`، `contextindex-<version>-win-arm64.msi` | Windows x64، وWindows ARM64 | `C:\Program Files\ContextIndex` |
| `contextindex-<version>-osx-arm64.pkg` | macOS على Apple Silicon | `/usr/local/contextindex` |
| `contextindex-<version>-linux-x64.deb`، `contextindex-<version>-linux-arm64.deb` | Debian وUbuntu | `/opt/contextindex` |
| `contextindex-<version>-linux-x64.rpm`، `contextindex-<version>-linux-arm64.rpm` | Fedora وRHEL والتوزيعات المتوافقة | `/opt/contextindex` |

جميع الحزم مدرجة في `SHA256SUMS.txt` ([التحقق من التنزيل](./installation/verify-download)). الأوامر وما تفعله كل حزمة
موضّحة في صفحات المنصات: [Windows](./installation/windows#installer-package) و[macOS](./installation/macos#installer-package) و
[Linux](./installation/linux#installer-package). للخدمة **دليل بيانات خاص بها** وليس دليل حساب المستخدم الخاص بك، و
إزالة الحزمة لا تحذفه أبدًا. للاستخدام الشخصي بحسابك، حيث يحتفظ ContextIndex بدليل بياناتك (وبوحدة معالجة الرسومات على
Windows)، يبقى الأرشيف هو الخيار الأفضل. تُرقّى التثبيتات المعتمدة على الحزم بمدير الحزم أو ببرنامج تثبيت أحدث
([الترقية](./installation/upgrading#installer-packages))؛ ولا يستبدلها المحدّث المدمج في التطبيق.

## أرشيف الإصدار {#the-release-archive}

يتضمّن كل إصدار هذه الملفات:

| الملف | المحتوى |
|---|---|
| `contextindex-<version>-win-x64.zip` | Windows x64 |
| `contextindex-<version>-win-arm64.zip` | Windows ARM64 |
| `contextindex-<version>-linux-x64.tar.gz` | Linux x64 (glibc) |
| `contextindex-<version>-linux-arm64.tar.gz` | Linux ARM64 |
| `contextindex-<version>-osx-arm64.tar.gz` | macOS على Apple Silicon |
| `contextindex-<version>-docker.zip` | [ملفات التشغيل](./installation/docker#start-file) وملفات Compose لتشغيل Docker مع PostgreSQL |
| `SHA256SUMS.txt` | المجموع الاختباري SHA-256 لكل ملف في الإصدار |
| `SHA256SUMS.txt.sigstore.json` | توقيع Sigstore دون مفتاح لملف `SHA256SUMS.txt` |
| `*.spdx.json` | قوائم مكوّنات البرمجيات (SPDX 2.3) |
| `ContextIndex.Cli.<version>.nupkg`, `ContextIndex.Cli.<rid>.<version>.nupkg` | أداة CLI بصفتها أداة .NET: حزمة إحالة بالإضافة إلى حزمة لكل منصة (`win-x64`، `win-arm64`، `linux-x64`، `linux-arm64`، `osx-arm64`). اختياري، للأجهزة التي تتضمّن .NET 11 SDK؛ راجع [مرجع CLI](../cli/index.md#net-tool) |

يحتوي الأرشيف على مجلد واحد:

```text
contextindex-<version>-<platform>/
├── web/                    the web host: ContextIndex.Web(.exe), appsettings.json, the native libraries
├── cli/                    the CLI and local MCP server: contextindex(.exe)
├── LICENSE.md
├── THIRD-PARTY-NOTICES.md
├── README.md
├── CHANGELOG.md
└── VERSION
```

الأرشيفات **مكتفية ذاتيًا** (تتضمّن بيئة تشغيل .NET 11؛ ولا يلزم تثبيت أي شيء آخر) و**ليست ملفًا واحدًا**: تُحمَّل المكتبات الأصلية والمكوّنات الإضافية من المجلد، لذا أبقِ محتوياته معًا.

### التحقق من التنزيل {#verify-the-download}

```bash
sha256sum -c SHA256SUMS.txt --ignore-missing
```

يوقّع مسار الإصدار ملف `SHA256SUMS.txt` باستخدام Sigstore دون مفتاح، ويأتي كل ملف مع إقرار يثبت منشأ البناء.
تتضمّن صفحة [التحقق من التنزيل](./installation/verify-download) أوامر أنظمة Windows وmacOS وLinux، والتحقق من التوقيع باستخدام cosign، وأداة .NET وصورة Docker:

```bash
gh attestation verify contextindex-<version>-linux-x64.tar.gz --repo context-index/ContextIndex
```

:::note[توقيع الكود البرمجي]

ملفات macOS التنفيذية موقّعة بأسلوب ad-hoc، ولم تخضع لتوثيق Apple: يمنع macOS تشغيلها إلى أن تزيل سمة الحجر (راجع
[macOS](./installation/macos#gatekeeper-and-quarantine)). ملفات Windows التنفيذية غير موقّعة باستخدام Authenticode: قد يعرض Windows SmartScreen تحذيرًا عند تشغيلها للمرة الأولى (راجع [Windows](./installation/windows#smartscreen)). تجد شرحًا لكلا التحذيرين في صفحة
[التحقق من التنزيل](./installation/verify-download#windows-smartscreen).

:::

## خطوات كل عملية تثبيت {#the-steps-of-every-installation}

1. ثبّت البرنامج (استخرج الأرشيف، أو اسحب الصورة).
2. شغّل مضيف الويب وافتح `http://127.0.0.1:5184`.
3. أكمل [إعداد التشغيل الأول](./getting-started/first-run-setup): اختر قاعدة البيانات وأنشئ حساب المسؤول.
4. اختياري: نزّل نموذج التضمين («الذكاء الاصطناعي ← النماذج والتضمينات») للبحث الدلالي.
5. أضف المشاريع، وفهرِسها، واربط وكلاء البرمجة ([البدء السريع](./getting-started/quick-start)).
6. للاستخدام الدائم: شغّل ContextIndex [بوصفه خدمة](./administration/running-as-a-service) (`contextindex service install` على
   Windows وLinux) أو عند تسجيل الدخول، وخطّط لإنشاء [نسخ احتياطية](./installation/backup-and-restore).

## صفحات هذا القسم {#pages-of-this-section}

- [Windows](./installation/windows)، [Linux](./installation/linux)، [macOS](./installation/macos): أرشيف الإصدار، وبدء التشغيل، والتشغيل في الخلفية، وجدار الحماية،
  وبرامج تشغيل GPU.
- [Docker وDocker Compose](./installation/docker): الصورة، وملفات Compose، ومتغيرات `.env`، وطبقة PostgreSQL الإضافية.
- [التحقق من التنزيل](./installation/verify-download): المجاميع الاختبارية، والتوقيع دون مفتاح، ومنشأ البناء، وSmartScreen وGatekeeper.
- [SQLite](./installation/sqlite) و[PostgreSQL مع pgvector](./installation/postgresql): قواعد البيانات.
- [الترقية](./installation/upgrading)، [النسخ الاحتياطي والاستعادة](./installation/backup-and-restore)، [إزالة التثبيت](./installation/uninstall).

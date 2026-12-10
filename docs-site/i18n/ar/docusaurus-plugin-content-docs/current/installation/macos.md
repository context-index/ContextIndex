---
title: "التثبيت على macOS"
description: "ثبّت ContextIndex من أرشيف الإصدار على جهاز Mac مزوّد بـ Apple Silicon: التنزيل، والتحقق، وGatekeeper والحجر، والتشغيل عند تسجيل الدخول باستخدام launchd، ودليل البيانات."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

توضّح هذه الصفحة كيفية تثبيت أرشيف الإصدار على **جهاز Mac مزوّد بـ Apple Silicon** (M1 أو أحدث؛ ويطبع `uname -m` القيمة `arm64`). لا يتوفر خادم
لـ**أجهزة Mac المزودة بمعالجات Intel** (يطبع `uname -m` القيمة `x86_64`)، إذ لا تتوفر نسخة من ONNX Runtime لأجهزة Mac بمعالجات Intel بعد 1.23.2. ويمكن لجهاز Mac بمعالج Intel استخدام
[وكيل العميل](./client-agent) مع خادم يعمل على حاسوب آخر
([متطلبات النظام](../getting-started/system-requirements#windows-arm64-and-intel-macs)).

## المتطلبات {#requirements}

- macOS على Apple Silicon (`osx-arm64`).
- لا حاجة إلى تثبيت .NET؛ إذ يحتوي الأرشيف على بيئة التشغيل.
- اختياري: Git للفهرسة المدركة لـ Git. يعرض macOS تثبيت أدوات سطر الأوامر عند تشغيل `git` لأول مرة
  (`xcode-select --install`)، أو يمكنك استخدام Homebrew (`brew install git`).

تعمل محادثة الذكاء الاصطناعي المحلية على CPU في macOS (تتميز CPU في Apple Silicon بالسرعة؛ وينقل ContextIndex المعالجة إلى وحدات GPU عبر Vulkan فقط، دون Metal). راجع
[متطلبات النظام](../getting-started/system-requirements#gpu-optional). يمكن لنماذج التضمين استخدام CoreML على Apple Silicon
(*Apple GPU / Neural Engine*) عندما يختاره المسؤول ضمن
[النماذج والتضمينات ← العتاد](../user-guide/models-and-embeddings#hardware)؛ لم يُتحقق من ذلك على عتاد فعلي بعد، وعند حدوث أي
فشل تُستخدم CPU تلقائيًا.

## حزمة التثبيت {#installer-package}

تثبّت حزمة **pkg** برنامج ContextIndex لجميع المستخدمين وتشغّله بوصفه خدمة launchd تبدأ مع الحاسوب. وهي الخيار المناسب
لجهاز Mac يقدّم ContextIndex بصورة دائمة. تصف الخطوات من 1 إلى 4 أدناه الأرشيف، وهو يبقى الخيار للاستخدام بحسابك
الخاص.

1. نزّل `contextindex-0.9.0-beta.3-osx-arm64.pkg` و`SHA256SUMS.txt` من صفحة GitHub Releases الخاصة بالمشروع، وتحقق من الملف
   ([التحقق من التنزيل](./verify-download)):

   ```bash
   grep '  contextindex-0.9.0-beta.3-osx-arm64.pkg$' SHA256SUMS.txt | shasum -a 256 -c
   ```

2. ثبّتها في Terminal (أو افتح الملف في Finder واتبع برنامج التثبيت):

   ```bash
   sudo installer -pkg contextindex-0.9.0-beta.3-osx-arm64.pkg -target /
   ```

3. افتح **http://127.0.0.1:5184** وأكمل [الإعداد عند التشغيل الأول](../getting-started/first-run-setup). يطلب الإعداد رمز إعداد يُستخدم مرة واحدة،
   تكتبه الخدمة في ملف سجلها:

   ```bash
   sudo tail -f /Library/Logs/ContextIndex/contextindex.log
   ```

**Gatekeeper.** الحزمة **غير موقّعة بعد** بمعرّف Developer ID (وغير موثّقة لدى Apple). إذا نزّلها متصفح، يحجبها macOS
عند فتحها في Finder برسالة مثل *لم يتم فتح «contextindex-… .pkg»*. بعد أن تتحقق من التنزيل باستخدام
`SHA256SUMS.txt`، اسمح بها من *إعدادات النظام ← الخصوصية والأمان ← فتح على أي حال*، أو أزل علامة الحجر أولًا:

```bash
xattr -d com.apple.quarantine contextindex-0.9.0-beta.3-osx-arm64.pkg
```

الملفات المنزّلة بالأمر `curl` أو `gh release download` لا تحمل علامة الحجر. للمزيد: [التحقق من التنزيل](./verify-download#macos-gatekeeper).

| ماذا | أين |
|---|---|
| البرنامج | `/usr/local/contextindex` (محتويات الأرشيف) |
| واجهة سطر الأوامر | الرابط `/usr/local/bin/contextindex` |
| الخدمة | خدمة launchd باسم `local.contextindex` (`/Library/LaunchDaemons/local.contextindex.plist`)، يشغّلها مستخدم نظام مخفي؛ وتبدأ في نهاية التثبيت وعند كل إقلاع |
| دليل البيانات | `/Library/Application Support/ContextIndex` وليس `~/Library/Application Support/ContextIndex` الخاص بك |
| السجل ورمز الإعداد | `/Library/Logs/ContextIndex/contextindex.log` |
| إيصال الحزمة | `ch.contextindex.contextindex` (`pkgutil --pkg-info ch.contextindex.contextindex`) |

تفاصيل الخدمة موجودة في [التشغيل بوصفه خدمة](../administration/running-as-a-service.md#macos-launchd).

**الترقية:** ثبّت حزمة pkg للإصدار الجديد. تزيل خطوة preinstall الإصدار القديم مع خدمته أولًا، فلا يبقى أي ملف قديم
بجانب الملفات الجديدة؛ ولا يُمسّ دليل البيانات أبدًا. تشرح [الترقية](./upgrading#installer-packages) الخطوات.

**الإزالة:** ليس لحزم macOS برنامج إلغاء تثبيت، لذلك تتضمن الحزمة نصًّا برمجيًّا لذلك:

```bash
sudo /usr/local/contextindex/uninstall.sh
```

يزيل هذا النص الخدمة و`/usr/local/contextindex` والرابط وإيصال الحزمة. يبقى دليل البيانات محفوظًا.

## 1. التنزيل والتحقق {#1-download-and-verify}

نزّل `contextindex-<version>-osx-arm64.tar.gz` و`SHA256SUMS.txt` من صفحة إصدارات المشروع على GitHub، ثم:

```bash
grep '  contextindex-<version>-osx-arm64.tar.gz$' SHA256SUMS.txt | shasum -a 256 -c
# contextindex-<version>-osx-arm64.tar.gz: OK
```

موصى به: تحقّق من توقيع `SHA256SUMS.txt` باستخدام cosign ([التحقق من تنزيل](./verify-download#signature)).

## 2. فك الضغط {#2-extract}

```bash
mkdir -p ~/Applications/ContextIndex
tar -xzf contextindex-<version>-osx-arm64.tar.gz -C ~/Applications/ContextIndex
```

### Gatekeeper والحجر {#gatekeeper-and-quarantine}

الملفات الثنائية موقّعة بتوقيع ad-hoc لكنها **غير موثّقة**. تحمل الملفات المنزّلة عبر المتصفح سمة الحجر، ويرفض Gatekeeper
تشغيلها (*"ContextIndex.Web" cannot be opened because the developer cannot be verified*، أو يفشل تحميل المكتبات الأصلية).
بعد التحقق من التنزيل باستخدام `SHA256SUMS.txt`، أزل السمة من المجلد بأكمله:

```bash
xattr -dr com.apple.quarantine ~/Applications/ContextIndex/contextindex-<version>-osx-arm64
```

أزلها من المجلد، وليس من الملف التنفيذي وحده؛ إذ تُحمَّل المكتبات الأصلية (بيئة تشغيل ONNX وllama.cpp) منه أيضًا.
لا تحمل الأرشيفات المنزّلة باستخدام `curl` أو `gh release download` سمة الحجر.

## 3. التشغيل {#3-start}

```bash
~/Applications/ContextIndex/contextindex-<version>-osx-arm64/web/ContextIndex.Web
```

```text
info: ContextIndex.Startup[0]
      ContextIndex data directory: /Users/<you>/Library/Application Support/ContextIndex; database: Sqlite (default); deployment mode: Local
info: Microsoft.Hosting.Lifetime[14]
      Now listening on: http://127.0.0.1:5184
```

افتح **http://127.0.0.1:5184** وأكمل [إعداد التشغيل الأول](../getting-started/first-run-setup). يؤدي الضغط على <kbd>Ctrl</kbd>+<kbd>C</kbd>
في الطرفية إلى إيقاف ContextIndex.

أضف CLI إلى `PATH` لتستخدمه من الطرفية ويستخدمه وكلاء البرمجة:

```bash
mkdir -p ~/.local/bin
ln -sf ~/Applications/ContextIndex/contextindex-<version>-osx-arm64/cli/contextindex ~/.local/bin/contextindex
# add ~/.local/bin to PATH in ~/.zshrc if it is not there: export PATH="$HOME/.local/bin:$PATH"
contextindex info
```

للمزيد، بما في ذلك التطبيقات التي تُشغَّل من Dock وظهور الرسالة *command not found*، راجع [تثبيت CLI](../cli/install.md#macos).

## 4. التشغيل عند تسجيل الدخول (launchd) {#4-start-at-login-launchd}

لا يتوفر لـ ContextIndex عنصر في شريط القوائم أو عنصر خاص به ضمن عناصر تسجيل الدخول. يشغّله وكيل تشغيل عند تسجيل دخولك، ويعيد تشغيله إذا توقف.
(أما النموذج `contrib/launchd/local.contextindex.plist` المرفق بالأرشيف فهو خدمة خلفية على مستوى النظام، وهي موضّحة في
[التشغيل بوصفه خدمة](../administration/running-as-a-service.md#macos-launchd).) وللمجلد المستخدم في هذه الصفحة، اكتب الوكيل
كما يلي:

```xml title="~/Library/LaunchAgents/org.contextindex.web.plist"
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>Label</key><string>org.contextindex.web</string>
  <key>ProgramArguments</key>
  <array>
    <string>/Users/YOU/Applications/ContextIndex/contextindex-VERSION-osx-arm64/web/ContextIndex.Web</string>
  </array>
  <key>WorkingDirectory</key><string>/Users/YOU/Applications/ContextIndex/contextindex-VERSION-osx-arm64/web</string>
  <key>RunAtLoad</key><true/>
  <key>KeepAlive</key><dict><key>SuccessfulExit</key><false/></dict>
  <key>StandardOutPath</key><string>/Users/YOU/Library/Logs/ContextIndex.log</string>
  <key>StandardErrorPath</key><string>/Users/YOU/Library/Logs/ContextIndex.log</string>
</dict>
</plist>
```

استبدل `YOU` و`VERSION`، ثم:

```bash
launchctl bootstrap gui/$(id -u) ~/Library/LaunchAgents/org.contextindex.web.plist
launchctl kickstart -k gui/$(id -u)/org.contextindex.web     # restart
launchctl bootout gui/$(id -u)/org.contextindex.web          # stop and unload
tail -f ~/Library/Logs/ContextIndex.log                       # the log
```

يعمل الوكيل بحسابك، لذا يستخدم دليل بياناتك ويمكنه قراءة مستودعاتك. يوقفه launchd بإشارة `SIGTERM`، ويتوقف التطبيق المضيف
على نحو سليم (تنتهي تشغيلات الفهرسة الجارية بالحالة *منقطع*)؛ أضف `<key>ExitTimeOut</key><integer>45</integer>` لمنحه
مهلة 30 ثانية كاملة. ولتشغيل ContextIndex مع بدء تشغيل الكمبيوتر، دون تسجيل دخول وباسم مستخدم نظام منفصل، ثبّته بدلًا من ذلك
خدمةً خلفية في launchd: `sudo contextindex service install` ([التشغيل بوصفه خدمة](../administration/running-as-a-service.md#macos-launchd)).

يشغّل launchd البرامج بقيمة `PATH` محدودة. إذا ثبّتَّ Git باستخدام Homebrew، فأضف إدخال `EnvironmentVariables` بقيمة
`PATH` = `/opt/homebrew/bin:/usr/bin:/bin` إلى ملف plist، وإلا فستتعامل الفهرسة المدركة لـ Git مع المصادر بوصفها مجلدات عادية. تُضاف مفاتيح الإعدادات
إلى قاموس `EnvironmentVariables` نفسه، مثل `ContextIndex__DataDirectory`.

## المجلدات والأذونات {#folders-and-permissions}

| المسار | المحتوى |
|---|---|
| `~/Applications/ContextIndex/contextindex-<version>-osx-arm64/` | البرنامج |
| `~/Library/Application Support/ContextIndex/` | [دليل البيانات](../administration/data-directory) |

يحمي macOS بعض المجلدات (سطح المكتب، والمستندات، والتنزيلات، وiCloud Drive، ووحدات التخزين الخارجية). عندما يفهرس ContextIndex مصادر موجودة فيها،
قد يطلب macOS منك منح الطرفية (أو ContextIndex عند استخدام وكيل تشغيل) إذن الوصول في المرة الأولى؛ ودون هذا الإذن لا يمكن قراءة المجلد،
ويُبلّغ تشغيل الفهرسة عن ذلك. لا تتأثر المستودعات الموجودة في مجلد آخر، مثل `~/src`.

على macOS، تُخزَّن حلقة المفاتيح في دليل البيانات دون تشفير ما لم تُضبط شهادة
(`ContextIndex__DataProtection__CertificatePath`)؛ ويقصر ContextIndex الوصول إلى دليل البيانات على مستخدمك (`0700`).

## استكشاف الأخطاء وإصلاحها {#troubleshooting}

| العَرَض | السبب | الحل |
|---|---|---|
| *cannot be opened because the developer cannot be verified*، أو *library load disallowed by system policy* | سمة الحجر | `xattr -dr com.apple.quarantine <folder>` ([أعلاه](#gatekeeper-and-quarantine)) |
| *address already in use* | المنفذ 5184 مستخدم. | أوقف العملية الأخرى أو شغّل باستخدام `--urls http://127.0.0.1:5185`. |
| لا يُفهرَس مجلد في المستندات أو سطح المكتب | حماية الخصوصية في macOS | اسمح بالوصول ضمن إعدادات النظام ← الخصوصية والأمان ← الملفات والمجلدات (أو الوصول الكامل إلى القرص)، أو انقل المصادر. |
| محادثة الذكاء الاصطناعي المحلية أبطأ منها على جهاز PC مزوّد بوحدة GPU | لا يتوفر تسريع GPU على macOS | هذا متوقع؛ اختر نموذجًا أصغر. |

للمزيد: [استكشاف الأخطاء وإصلاحها](../troubleshooting/).

## صفحات ذات صلة {#related-pages}

- [البدء السريع](../getting-started/quick-start)
- [الترقية](./upgrading)، [النسخ الاحتياطي والاستعادة](./backup-and-restore)، [إزالة التثبيت](./uninstall)

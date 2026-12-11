---
title: "contextindex service"
description: "تسجيل مضيف الويب في صورة خدمة Windows أو خدمة systemd أو خدمة launchd خلفية، وإزالته وعرض حالته: الخيارات، وما تفعله كل خطوة، والمخرجات، وملاحظات دليل البيانات، ورموز الخروج."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

يسجّل `contextindex service` **مضيف الويب** الموجود في أرشيف الإصدار خدمةً في نظام التشغيل، ويزيلها لاحقًا ويعرض حالتها. وهو يدعم **خدمات Windows** و**systemd** (Linux) و**launchd** (macOS).

```text
contextindex service install [--web <path>] [--data <dir>] [--name <name>] [--account LocalService|NetworkService|LocalSystem]
                             [--user <user>] [--no-start]
contextindex service uninstall [--name <name>]
contextindex service status [--name <name>]
```

بخلاف الأوامر الأخرى، لا يفتح `service` أي قاعدة بيانات ولا يحتاج إلى دليل بيانات خاص به. وهو يشغّل أدوات نظام التشغيل (`sc.exe`، وسجل النظام، و`useradd`، و`systemctl`، و`dscl`، و`launchctl`). لمعرفة ما تفعله الخدمة بعد تشغيلها، وقواعد دليل البيانات التي تستند إليها القيم الافتراضية، راجع [التشغيل بوصفه خدمة](../administration/running-as-a-service.md).

## الخيارات {#options}

| الخيار | التأثير | القيمة الافتراضية |
|---|---|---|
| `--web <path>` | الملف التنفيذي لمضيف الويب الذي تبدأه الخدمة. | `web/ContextIndex.Web[.exe]` بجوار مجلد `cli/` في أرشيف الإصدار الذي تنتمي إليه أداة CLI هذه |
| `--data <dir>` | دليل بيانات الخدمة، ويُضبط صراحةً في بيئة الخدمة (`ContextIndex__DataDirectory`). | Windows `%ProgramData%\ContextIndex` (`C:\ProgramData\ContextIndex`)؛ Linux `/var/lib/contextindex`؛ macOS `/Library/Application Support/ContextIndex` |
| `--name <name>` | اسم الخدمة. يكون اسم وحدة systemd هو هذا الاسم بأحرف صغيرة، وتسمية launchd هي `local.` متبوعةً بهذا الاسم بأحرف صغيرة. | `ContextIndex` (الوحدة `contextindex.service`، والتسمية `local.contextindex`) |
| `--account <account>` | Windows: حساب الخدمة، `LocalService` أو `NetworkService` أو `LocalSystem`. | `LocalService` |
| `--user <user>` | Linux وmacOS: مستخدم النظام المخصّص (يُنشأ إذا لم يكن موجودًا). | Linux `contextindex`؛ macOS `_contextindex` |
| `--no-start` | تسجيل الخدمة (وتفعيلها) دون بدء تشغيلها، لتغيير حسابها أولًا مثلًا. | يبدأ تشغيل الخدمة |

الخيار `--data` هو خيار عام لكل الأوامر؛ وفي `service install` يحدّد دليل بيانات **الخدمة**، وليس المجلد الذي يعمل عليه استدعاء CLI هذا. يُعدّ أي خيار آخر خطأً (راجع [الوسيطات والخيارات](./index.md#arguments-and-options)). يؤدي تشغيل `contextindex service` دون `install` أو `uninstall` أو `status` إلى طباعة طريقة الاستخدام أعلاه والانتهاء برمز الخروج `2`.

## Windows {#windows}

شغّل الأمر في طرفية **بصلاحيات مرتفعة** (*تشغيل كمسؤول*). دون صلاحيات المسؤول، يتوقف `install` و`uninstall` مع الرسالة
<span class="ci-msg">error: Installing a Windows service requires administrator rights. Run this command in an elevated terminal (Run as
administrator).</span> (أو <span class="ci-msg">Removing a Windows service …</span>). استخرج أرشيف الإصدار إلى مجلد على مستوى الجهاز مثل `C:\Program Files\ContextIndex`: لا يستطيع حساب الخدمة عادةً قراءة المجلدات الموجودة داخل ملف تعريف مستخدم، ويصدر الأمر تحذيرًا عندما يكون مضيف الويب ضمن `C:\Users\`.

```powershell
& "C:\Program Files\ContextIndex\contextindex-1.2.3-win-x64\cli\contextindex.exe" service install
contextindex service status
contextindex service uninstall
```

### install {#windows-install}

1. يُنشأ **دليل البيانات** (`--data`، وافتراضيًا `C:\ProgramData\ContextIndex`) مع إتاحة الوصول لحساب SYSTEM والمسؤولين وحساب الخدمة فقط. يحتفظ المجلد الموجود مسبقًا بأذوناته، ويُضاف حساب الخدمة إليها. يُترك دليل البيانات الموجود داخل ملف تعريف مستخدم دون تغيير: يوضّح الأمر أن الخدمة يجب أن تعمل بحساب ذلك المستخدم (`services.msc`، علامة التبويب *تسجيل الدخول*) قبل بدء تشغيلها.
2. تُسجّل **الخدمة** باستخدام `sc.exe create`: بنوع بدء التشغيل *تلقائي (بدء مؤجل)*، والحساب `NT AUTHORITY\LocalService` (أو الحساب المحدّد في `--account`)، و**إجراءات الاسترداد**: إعادة التشغيل بعد 5 ثوانٍ، ثم 30 ثانية، ثم كل 60 ثانية، مع تصفير عدد مرات الفشل بعد يوم، ويشمل ذلك أيضًا الخروج برمز خطأ (`sc.exe failure … reset= 86400 actions= restart/5000/restart/30000/restart/60000` و`sc.exe failureflag … 1`).
3. يُضاف `ContextIndex__DataDirectory=<data directory>` إلى **بيئة** الخدمة (قيمة سجل النظام `Environment` الخاصة بالخدمة).
4. يُسجّل **مصدر سجل الأحداث** `ContextIndex` (السجل *التطبيق*)، لتظهر التحذيرات والأخطاء في عارض الأحداث.
5. **يبدأ تشغيل الخدمة**، ما لم يُحدّد `--no-start`.

```text
Installed the Windows service 'ContextIndex': C:\Program Files\ContextIndex\contextindex-1.2.3-win-x64\web\ContextIndex.Web.exe
  account NT AUTHORITY\LocalService, start automatic (delayed), restarts after failures, data directory C:\ProgramData\ContextIndex
  logs: Event Viewer > Windows Logs > Application, source ContextIndex (warnings and errors)
Started. Open http://127.0.0.1:5184 (default address) to complete the first-run setup of a new installation.
```

إذا كانت هناك خدمة بالاسم نفسه بالفعل: <span class="ci-msg">error: A service named 'ContextIndex' already exists. Remove it first:
contextindex service uninstall</span>. إذا سُجّلت الخدمة ولكن لم يبدأ تشغيلها، تُطبع الرسالة
<span class="ci-msg">error: the service was installed but did not start: …</span> مع نصيحة بالتحقق من سجل *التطبيق* (المصدران `ContextIndex` و`.NET Runtime`) وبدء تشغيلها باستخدام `sc.exe start ContextIndex`.

### uninstall {#windows-uninstall}

يوقف الخدمة إيقافًا منظّمًا (تنتهي تشغيلات الفهرسة الجارية بالحالة *منقطع*)، ويحذفها باستخدام `sc.exe delete`، ويزيل مصدر سجل الأحداث إذا لم تكن تستخدمه خدمة ContextIndex أخرى. تبقى الأحداث المسجّلة مسبقًا في سجل *التطبيق*، و**يُحتفظ بدليل البيانات**: <span class="ci-msg">The data directory C:\ProgramData\ContextIndex was kept; delete it yourself if it is no longer needed.</span>

### status {#windows-status}

```text
Service 'ContextIndex': Running
  start:          automatic (delayed)
  account:        NT AUTHORITY\LocalService
  executable:     "C:\Program Files\ContextIndex\contextindex-1.2.3-win-x64\web\ContextIndex.Web.exe"
  data directory: C:\ProgramData\ContextIndex
  Event Log:      source ContextIndex (Application)
```

لا يحتاج `status` إلى صلاحيات مرتفعة. إذا سُجّلت الخدمة دون المتغير، فإنه يعرض `data directory: not configured (the service account's default)`.

## Linux (systemd) {#linux}

عند تشغيل الأمر بحساب **root**، يثبّت الخدمة ويبدأ تشغيلها. ودون root، يكتب ملف الوحدة في المجلد الحالي ويطبع الأوامر التي يجب تشغيلها باستخدام `sudo`:

```text
Wrote /home/ada/contextindex.service. Installing a systemd service needs root; run:
  sudo useradd --system --user-group --home-dir /var/lib/contextindex --no-create-home --shell /usr/sbin/nologin contextindex
  sudo usermod --append --groups render contextindex
  sudo install -d -m 0700 -o contextindex -g contextindex /var/lib/contextindex
  sudo install -m 0644 /home/ada/contextindex.service /etc/systemd/system/contextindex.service
  sudo systemctl daemon-reload
  sudo systemctl enable --now contextindex.service
Then: systemctl status contextindex.service; journalctl -u contextindex.service -f (the log shows the one-time setup token of a new installation).
```

مرّر `--web` مع مسار ثابت، مثل الرابط `current` في [بنية المجلدات الموصى بها](../administration/running-as-a-service.md#linux-systemd)، ودونه تشير الوحدة إلى المجلد الذي يحمل رقم الإصدار والذي تعمل منه أداة CLI، وسيتطلب التحديث وحدة جديدة.

```bash
sudo /opt/contextindex/current/cli/contextindex service install --web /opt/contextindex/current/web/ContextIndex.Web
contextindex service status
sudo /opt/contextindex/current/cli/contextindex service uninstall
```

### install {#linux-install}

1. يُنشأ **مستخدم الخدمة** `contextindex` (أو المحدّد في `--user`) إذا لم يكن موجودًا: مستخدم نظام له مجموعته الخاصة، دون واجهة أوامر لتسجيل الدخول، ويكون دليل البيانات مجلده الرئيسي (`useradd --system`).
2. **الوصول إلى GPU:** يُضاف المستخدم إلى المجموعة `render` (أو `video` على الأنظمة التي لا تتوفر فيها)، وهي مالكة عُقد التصيير في GPU التي تستخدمها الواجهة الخلفية Vulkan لمحادثة الذكاء الاصطناعي.
3. يُنشأ **دليل البيانات** (`--data`، وافتراضيًا `/var/lib/contextindex`) بوضع الأذونات `0700` لمستخدم الخدمة. إذا كان دليل البيانات داخل المجلد الرئيسي لمستخدم موجود، فتُنشأ المجلدات الأعلى منه لذلك المستخدم.
4. تُكتب **الوحدة** `/etc/systemd/system/contextindex.service` انطلاقًا من نموذج الوحدة في أرشيف الإصدار (`contrib/systemd/contextindex.service`)، باستخدام مضيف الويب والمستخدم والمجموعة ودليل البيانات في هذا التثبيت. إذا كان دليل البيانات غير `/var/lib/contextindex`، فإن `ReadWritePaths=` في الوحدة يحدّده، ليبقى قابلًا للكتابة رغم `ProtectHome=read-only`.
5. يُشغّل `systemctl daemon-reload` و`systemctl enable --now contextindex.service` (ومع `--no-start`: يُستخدم `enable` فقط). يُطبع كل أمر مسبوقًا بالعلامة `+`.

```text
Installed and started contextindex.service as user 'contextindex' with the data directory /var/lib/contextindex.
Log: journalctl -u contextindex.service -f. Open http://127.0.0.1:5184 (default address) to complete the first-run setup of a new installation.
```

يتوقف الأمر عندما لا يكون systemd قيد التشغيل (<span class="ci-msg">error: systemd is not running on this machine. Run the web host
directly or under your init system (docs/DEPLOYMENT.md).</span>)، وعندما تكون الوحدة موجودة بالفعل (<span class="ci-msg">error:
/etc/systemd/system/contextindex.service already exists. Remove the service first: contextindex service uninstall</span>)، وعندما تفشل خطوة `systemctl` (يذكر الخطوة ورمز خروجها، ويقترح `systemctl status` و`journalctl -xeu`). ويصدر تحذيرًا عندما يكون مضيف الويب ضمن `/home` أو `/root`، حيث قد لا يتمكن مستخدم الخدمة من قراءته.

### uninstall {#linux-uninstall}

بحساب root: يُشغّل `systemctl disable --now contextindex.service` و`rm -f /etc/systemd/system/contextindex.service` و`systemctl daemon-reload`. **يُحتفظ بمستخدم الخدمة ودليل البيانات** (أزلهما باستخدام `userdel` و`rm -r` عندما لا تعود بحاجة إليهما). ودون root، يطبع الأوامر لتشغيلها باستخدام `sudo`.

### status {#linux-status}

```text
Service contextindex.service: active (running)
  enabled:        enabled
  unit file:      /etc/systemd/system/contextindex.service
  user:           contextindex
  main process:   48213 (last exit status 0, restarts 0)
  data directory: /var/lib/contextindex
  log:            journalctl -u contextindex.service
```

لا يحتاج `status` إلى root.

## macOS (launchd) {#macos}

يحتاج الأمر إلى صلاحيات **root**: شغّله باستخدام `sudo`. ودون root، يتوقف `install` و`uninstall` مع الرسالة
<span class="ci-msg">error: Installing a launchd daemon needs root. Run: sudo contextindex service install (with the same options).</span>
(أو <span class="ci-msg">Removing a launchd daemon needs root. …</span>) دون كتابة أي شيء. استخرج أرشيف الإصدار ضمن `/opt/contextindex` ومرّر `--web` مع الرابط `current` في [بنية المجلدات الموصى بها](../administration/running-as-a-service.md#macos-launchd): لا يستطيع مستخدم الخدمة قراءة المجلدات الموجودة داخل مجلدك الرئيسي، ويصدر الأمر تحذيرًا عندما يكون مضيف الويب ضمن `/Users`.

```bash
sudo /opt/contextindex/current/cli/contextindex service install --web /opt/contextindex/current/web/ContextIndex.Web
contextindex service status
sudo /opt/contextindex/current/cli/contextindex service uninstall
```

### install {#macos-install}

1. يُنشأ **مستخدم الخدمة** `_contextindex` (أو المحدّد في `--user`) باستخدام `dscl` إذا لم يكن موجودًا: مستخدم نظام مخفي له مجموعة بالاسم نفسه وبالمعرّف نفسه (أعلى معرّف متاح أقل من 500)، دون واجهة أوامر لتسجيل الدخول (`/usr/bin/false`) ودون كلمة مرور، ويكون دليل البيانات مجلده الرئيسي.
2. يُنشأ **دليل البيانات** (`--data`، وافتراضيًا `/Library/Application Support/ContextIndex`) بوضع الأذونات `0700` لمستخدم الخدمة. إذا كان دليل البيانات داخل المجلد الرئيسي لمستخدم موجود، فتُنشأ المجلدات الأعلى منه لذلك المستخدم.
3. يُنشأ **ملف السجل** `/Library/Logs/ContextIndex/contextindex.log` لمستخدم الخدمة وحده (بوضع الأذونات `0600`) في مجلد يملكه root. ويتلقى هذا الملف مخرجات وحدة التحكم الخاصة بالمضيف، بما فيها رمز الإعداد الذي يُستخدم مرة واحدة للتثبيت الجديد.
4. تُكتب **الخدمة الخلفية** `/Library/LaunchDaemons/local.contextindex.plist` انطلاقًا من النموذج الموجود في أرشيف الإصدار (`contrib/launchd/local.contextindex.plist`)، باستخدام مضيف الويب والمستخدم والمجموعة ودليل البيانات وملف السجل في هذا التثبيت.
5. يُشغّل `launchctl enable system/local.contextindex` و`launchctl bootstrap system /Library/LaunchDaemons/local.contextindex.plist`، ويبدأ الأخير تشغيل الخدمة الخلفية (ومع `--no-start`: يُستخدم `enable` فقط، فتبدأ الخدمة الخلفية عند الإقلاع التالي). يُطبع كل أمر مسبوقًا بالعلامة `+`.

```text
Installed and started the launchd daemon local.contextindex as user '_contextindex' with the data directory /Library/Application Support/ContextIndex.
Log: sudo tail -f /Library/Logs/ContextIndex/contextindex.log. Open http://127.0.0.1:5184 (default address) to complete the first-run setup of a new installation.
```

يتوقف الأمر عندما تكون قائمة الخصائص موجودة بالفعل (<span class="ci-msg">error: /Library/LaunchDaemons/local.contextindex.plist
already exists. Remove the service first: contextindex service uninstall</span>)، وعندما تفشل خطوة (يذكر الخطوة ورمز خروجها، ويقترح `launchctl print system/local.contextindex` وملف السجل).

### uninstall {#macos-uninstall}

يُشغّل `launchctl bootout system/local.contextindex` (الذي يوقف الخدمة الخلفية إيقافًا منظّمًا وينتظر توقفها) و`rm -f /Library/LaunchDaemons/local.contextindex.plist`. **يُحتفظ بمستخدم الخدمة ودليل البيانات والسجل** (أزلها باستخدام `dscl . -delete /Users/_contextindex` و`dscl . -delete /Groups/_contextindex` و`rm -r` عندما لا تعود بحاجة إليها).

### status {#macos-status}

```text
Service local.contextindex: running
  property list:  /Library/LaunchDaemons/local.contextindex.plist
  user:           _contextindex
  executable:     /opt/contextindex/current/web/ContextIndex.Web
  main process:   48213 (last exit code (never exited))
  data directory: /Library/Application Support/ContextIndex
  log:            /Library/Logs/ContextIndex/contextindex.log
```

لا يحتاج `status` إلى root. وتظهر الخدمة الخلفية المثبّتة غير المحمّلة (بعد `--no-start`) بالحالة `not loaded`.

## التثبيت الذي تعمل عليه الخدمة {#which-installation}

لا تستخدم الخدمة أبدًا دليل البيانات التابع **لحسابك** أنت. يوضّح `install` ما ستجده الخدمة في دليل بياناتها:

- <span class="ci-msg">The data directory … already contains a ContextIndex installation; the service serves it.</span> على Windows، يضيف أن حلقة المفاتيح في هذا المجلد مشفّرة باستخدام DPAPI للحساب الذي أنشأها: إذا لم يكن ذلك هو حساب الخدمة، فسيحتاج المستخدمون إلى تسجيل الدخول مجددًا وإعادة إدخال كلمات مرور موصّلات قواعد البيانات المحفوظة.
- <span class="ci-msg">The service uses the data directory …. It contains no installation yet: the first start creates a new one with
  its own first-run setup.</span> عندما يكون لحسابك تثبيت في دليل بياناته الافتراضي، يوضّح السطر التالي ذلك:
  <span class="ci-msg">Your user account's installation in … is NOT used by the service.</span>

لكي تعمل الخدمة على التثبيت الذي أنشأته تفاعليًا، شغّل الخدمة بحسابك مع دليل بياناتك، أو انقل التثبيت: [تثبيت موجود](../administration/running-as-a-service.md#existing-installation).

## رموز الخروج {#exit-codes}

| الرمز | `install`، `uninstall` | `status` |
|---|---|---|
| `0` | اكتملت العملية (وكذلك عند عدم وجود ما يُزال) | الخدمة قيد التشغيل (systemd: `active`؛ launchd: `running`) |
| `2` | يوضّح سطر `error:` السبب: عدم توفر صلاحيات المسؤول أو صلاحيات root (macOS)، أو وجود الخدمة بالفعل، أو عدم العثور على مضيف الويب، أو عدم تشغيل systemd، أو فشل خطوة | تعذّرت قراءة الحالة |
| `3` | – | مثبَّت، لكنه ليس قيد التشغيل |
| `4` | – | غير مثبَّت |

تتبع رموز `status` الأمر `systemctl status` واصطلاح LSB، لتتمكن البرامج النصية من اختبارها مباشرةً.

## صفحات ذات صلة {#related-pages}

- [التشغيل بوصفه خدمة](../administration/running-as-a-service.md): التكامل مع مدير الخدمات، وقواعد دليل البيانات، ووحدة systemd وتعزيز أمانها، والوصول إلى GPU، والخدمة الخلفية في launchd.
- [دليل البيانات](../administration/data-directory.md).
- التثبيت على [Windows](../installation/windows.md) و[Linux](../installation/linux.md) و[macOS](../installation/macos.md).
- [مرجع CLI](./index.md).

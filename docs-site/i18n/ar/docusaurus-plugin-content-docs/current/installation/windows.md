---
title: "التثبيت على Windows"
description: "تثبيت ContextIndex من أرشيف الإصدار على Windows x64: التنزيل والتحقق والبدء وإضافة CLI إلى PATH والبدء عند تسجيل الدخول والتشغيل بوصفه خدمة وجدار الحماية والإعدادات وبرامج تشغيل GPU."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

تشرح هذه الصفحة كيفية تثبيت أرشيف الإصدار على **Windows 10 أو 11 (x64 أو ARM64)** لاستخدامك الشخصي. لإعداد خادم لفريق، اقرأها مع
[أوضاع النشر](../administration/deployment-modes).

## المتطلبات {#requirements}

- Windows x64، أو Windows على ARM ‏(ARM64). على Windows على ARM، استخدم ملفات `win-arm64` بدلًا من `win-x64` (الأرشيف وحزمة MSI)؛ وتبقى
  كل الخطوات كما هي. وتعمل محادثة الذكاء الاصطناعي المحلية هناك على CPU ([Windows ARM64 وأجهزة Mac بمعالجات Intel](../getting-started/system-requirements#windows-arm64-and-intel-macs)).
- لا تحتاج إلى تثبيت .NET؛ إذ يحتوي الأرشيف على بيئة التشغيل.
- اختياري: [Git for Windows](https://git-scm.com/download/win) ضمن `PATH`، لدعم معلومات Git أثناء الفهرسة (الفروع والإيداعات والتغييرات غير المودَعة
  ومراجع Git والمرايا البعيدة).
- اختياري: برنامج تشغيل GPU حديث لتسريع محادثة الذكاء الاصطناعي المحلية باستخدام GPU (راجع [برامج تشغيل GPU](#gpu-drivers)).

## حزمة التثبيت (موصى بها للخدمة) {#installer-package}

تثبّت حزمة **MSI** برنامج ContextIndex للحاسوب كله وتشغّله بوصفه خدمة Windows. وهي الخيار المناسب لحاسوب يقدّم
ContextIndex بصورة دائمة. تصف الخطوات من 1 إلى 5 أدناه الأرشيف، وهو يبقى الخيار للاستخدام بحسابك الخاص.

1. نزّل `contextindex-0.9.0-beta.4-win-x64.msi` و`SHA256SUMS.txt` من صفحة GitHub Releases الخاصة بالمشروع، وقارن
   المجموع الاختباري بسطره في `SHA256SUMS.txt` ([التحقق من التنزيل](./verify-download)):

   ```powershell
   (Get-FileHash .\contextindex-0.9.0-beta.4-win-x64.msi -Algorithm SHA256).Hash.ToLower()
   ```

2. ثبّتها في PowerShell **بصلاحيات المسؤول** (أو انقر على الملف نقرًا مزدوجًا ووافق على طلب المسؤول):

   ```powershell
   msiexec /i contextindex-0.9.0-beta.4-win-x64.msi
   ```

   الحزمة غير موقّعة بتوقيع Authenticode، لذا قد يعرض SmartScreen تحذيرًا عند فتحها ([SmartScreen](#smartscreen)).
3. افتح طرفية **جديدة** (فقد تغيّر `PATH`) وتحقق من الخدمة:

   ```powershell
   contextindex service status
   ```

4. افتح **http://127.0.0.1:5184** وأكمل [الإعداد عند التشغيل الأول](../getting-started/first-run-setup). يطلب الإعداد رمز إعداد يُستخدم مرة واحدة،
   تكتبه الخدمة في سجل الأحداث (انظر أدناه).

| ماذا | أين |
|---|---|
| البرنامج | `C:\Program Files\ContextIndex` (محتويات الأرشيف) |
| واجهة سطر الأوامر | يُضاف المجلد `cli` إلى `PATH` الخاص بالنظام: يعمل `contextindex` في كل طرفية جديدة |
| الخدمة | `ContextIndex`، نوع البدء *تلقائي (بدء متأخر)*، الحساب *LocalService*؛ وتُشغَّل في نهاية التثبيت |
| دليل البيانات | `C:\ProgramData\ContextIndex` وليس `%LOCALAPPDATA%\ContextIndex` الخاص بك |
| السجل ورمز الإعداد | عارض الأحداث ← *سجلات Windows ← التطبيق*، المصدر `ContextIndex` (يظهر الرمز في تحذير: `ContextIndex has no users yet. First-run setup token: …`) |

تعمل الخدمة كما هو موضّح في [التشغيل بوصفه خدمة Windows](#run-as-a-windows-service): دليل بيانات خاص بها، ومجلدات مصدر
يجب أن يتمكن حسابها من قراءتها، ودردشة الذكاء الاصطناعي على المعالج المركزي. يرفض برنامج التثبيت المتابعة إذا كانت هناك خدمة `ContextIndex` موجودة
لم يثبّتها هو (مثل خدمة سُجّلت من أرشيف): أزلها أولًا بالأمر `contextindex service uninstall`
في طرفية بصلاحيات المسؤول. يبقى دليل البيانات محفوظًا.

**الترقية:** شغّل حزمة MSI للإصدار الجديد؛ فهي تزيل الإصدار القديم مع خدمته، وتثبّت الملفات الجديدة، وتعيد تشغيل
الخدمة. يرفض برنامج التثبيت إصدارًا أقدم. تشرح [الترقية](./upgrading#installer-packages) الخطوات، ويكتفي المحدّث
المدمج في التطبيق بعرض الأمر ([التحديثات](../administration/updates)).

**الإزالة:** *الإعدادات ← التطبيقات ← التطبيقات المثبّتة ← ContextIndex ← إلغاء التثبيت*، أو في طرفية بصلاحيات المسؤول:

```powershell
msiexec /x contextindex-0.9.0-beta.4-win-x64.msi
```

يزيل هذا البرنامج والخدمة وإدخال `PATH`. يبقى دليل البيانات `C:\ProgramData\ContextIndex` محفوظًا؛ احذفه
بنفسك إذا لم تعد بحاجة إليه ([إلغاء التثبيت](./uninstall)).

**بعد تثبيت تفاعلي** تعرض نافذة رمز الإعداد وعنوان صفحة الإعداد، ولكل منهما زر للنسخ. إذا لم تكتب الخدمة الرمز بعد 20 ثانية، تذكر النافذة أين تبحث. التثبيت الصامت (`/qn` و`/passive`) لا يعرض أي نافذة.

**رمز في منطقة الإشعارات بدلًا من خدمة** (لحاسوب تعمل عليه): أضف `CONTEXTINDEX_MODE=tray`. لا تُسجَّل أي خدمة؛ ويشغّل برنامج التثبيت [`contextindex tray install`](#5-start-automatically-at-sign-in) للمستخدم الذي يثبّت، وبدليل بياناته. تحتفظ الترقيات بهذا الاختيار. يزيل إلغاء التثبيت مهمة تسجيل الدخول الخاصة بالمستخدم الذي يلغي التثبيت فقط؛ ويشغّل المستخدمون الآخرون `contextindex tray uninstall` أولًا.

```powershell
msiexec /i contextindex-0.9.0-beta.4-win-x64.msi CONTEXTINDEX_MODE=tray
```

## 1. التنزيل والتحقق {#1-download-and-verify}

نزّل `contextindex-<version>-win-x64.zip` و`SHA256SUMS.txt` من صفحة إصدارات المشروع على GitHub. قارن المجموع الاختباري في
PowerShell:

```powershell
$expected = (Select-String -Path .\SHA256SUMS.txt -Pattern 'win-x64.zip').Line.Split(' ')[0]
$actual   = (Get-FileHash .\contextindex-<version>-win-x64.zip -Algorithm SHA256).Hash.ToLower()
$expected -eq $actual   # True
```

موصى به: تحقّق من توقيع `SHA256SUMS.txt` باستخدام cosign، ويمكنك أيضًا التحقق من مصدر البناء باستخدام GitHub CLI
(`gh attestation verify .\contextindex-<version>-win-x64.zip --repo context-index/ContextIndex`)؛ يتوفر كلا الأمرين في
[التحقق من تنزيل](./verify-download#signature).

## 2. فك الضغط {#2-extract}

استخرج الأرشيف إلى مجلد خاص به، مثلًا ضمن `%LOCALAPPDATA%\Programs`:

```powershell
$target = "$env:LOCALAPPDATA\Programs\ContextIndex"
New-Item -ItemType Directory -Force $target | Out-Null
Expand-Archive .\contextindex-<version>-win-x64.zip -DestinationPath $target
# result: %LOCALAPPDATA%\Programs\ContextIndex\contextindex-<version>-win-x64\web and \cli
```

احتفظ بمجلد واحد لكل إصدار: تستخرج [الترقية](./upgrading) الإصدار الجديد بجوار الإصدار القديم، ولا تستبدل أبدًا الملفات قيد التشغيل.
لا تحتاج إلى صلاحيات المسؤول عند التثبيت ضمن ملف تعريف المستخدم.

## 3. البدء {#3-start}

شغّل مضيف الويب:

```powershell
& "$env:LOCALAPPDATA\Programs\ContextIndex\contextindex-<version>-win-x64\web\ContextIndex.Web.exe"
```

أو انقر نقرًا مزدوجًا على `web\ContextIndex.Web.exe` في مستكشف الملفات. تظهر نافذة وحدة تحكم تعرض السجل:

```text
info: ContextIndex.Startup[0]
      ContextIndex data directory: C:\Users\<you>\AppData\Local\ContextIndex; database: Sqlite (default); deployment mode: Local
info: Microsoft.Hosting.Lifetime[14]
      Now listening on: http://127.0.0.1:5184
```

افتح **http://127.0.0.1:5184** وأكمل [إعداد التشغيل الأول](../getting-started/first-run-setup). يؤدي إغلاق نافذة وحدة التحكم (أو
الضغط على <kbd>Ctrl</kbd>+<kbd>C</kbd>) إلى إيقاف ContextIndex؛ وتُوسم تشغيلات الفهرسة الجارية بالحالة <span class="ci-ui" data-key="ChatStatusInterrupted">منقطعة</span>،
ويستأنف البدء التالي الفهرسة تزايديًا.

### SmartScreen {#smartscreen}

ملفات Windows التنفيذية غير موقّعة باستخدام Authenticode. عند تشغيل `ContextIndex.Web.exe` من أرشيف نزّلته للمرة الأولى،
قد يعرض Microsoft Defender SmartScreen رسالة *Windows protected your PC*. تحقّق من التنزيل باستخدام `SHA256SUMS.txt` أولًا، ثم اختر
*More info* ← *Run anyway*. يمكنك بدلًا من ذلك إزالة علامة التنزيل من الأرشيف قبل استخراجه:
`Unblock-File .\contextindex-<version>-win-x64.zip`. للاطلاع على Smart App Control والتفاصيل الأخرى، راجع:
[التحقق من تنزيل](./verify-download#windows-smartscreen).

## 4. إضافة CLI إلى PATH {#4-put-the-cli-on-the-path}

أداة سطر الأوامر هي `cli\contextindex.exe`. أضف المجلد إلى `PATH` للمستخدم ليعمل `contextindex` في كل نافذة طرفية،
وليتمكن وكلاء البرمجة من تشغيل `contextindex mcp`:

```powershell
$cli = "$env:LOCALAPPDATA\Programs\ContextIndex\contextindex-<version>-win-x64\cli"
[Environment]::SetEnvironmentVariable('Path', [Environment]::GetEnvironmentVariable('Path', 'User') + ";$cli", 'User')
# open a new terminal, then:
contextindex info
```

يطبع `contextindex info` الإصدار ودليل البيانات وقاعدة البيانات والنماذج المثبتة بتنسيق JSON. بعد الترقية، غيّر
إدخال `PATH` ليشير إلى المجلد الجديد (أو استخدم المسار المطلق في إعدادات MCP).
ولاستخدام مربع حوار الإعدادات بدلًا من PowerShell، ولمعرفة ما يجب فعله عندما يتعذر *التعرف على* `contextindex`، راجع
[تثبيت CLI](../cli/install.md#windows).

## 5. البدء تلقائيًا عند تسجيل الدخول {#5-start-automatically-at-sign-in}

يشغّل الأمر `contextindex tray install` تطبيق ContextIndex عند كل تسجيل دخول، مع رمز في منطقة الإشعارات. لا يحتاج إلى صلاحيات المسؤول ([أداة CLI في PATH](#4-put-the-cli-on-the-path)):

```powershell
contextindex tray install --start
```

يعمل مضيف الويب بحسابك دون نافذة وحدة تحكم: دليل البيانات وحلقة المفاتيح ووحدة GPU هي نفسها عند تشغيله يدويًا. تعرض قائمة الرمز حالة الخادم وسلامته وتوفّر:

- **إيقاف الخادم** / **تشغيل الخادم**
- **فتح لوحة التحكم**
- **إظهار رمز الإعداد** (في تثبيت جديد؛ وتُفتح النافذة أيضًا من تلقاء نفسها مرة واحدة)
- **إخفاء هذا الرمز**: يستمر الخادم في العمل؛ ويعيد الأمر `contextindex tray` إظهار الرمز

يبيّن الأمر `contextindex tray status` ما إذا كان يعمل ويبدأ عند تسجيل الدخول، ويوقف الأمر `contextindex tray uninstall` الخادم ويزيل المهمة. بعد فك ضغط إصدار جديد، شغّل `tray uninstall` بالقديم و`tray install` بالجديد.

## التشغيل بوصفه خدمة Windows {#run-as-a-windows-service}

يدعم مضيف الويب التشغيل مباشرةً بوصفه خدمة Windows: فهو يُبلغ مدير التحكم بالخدمات بحالته، ويستخدم مجلد
`ContextIndex.Web.exe` بوصفه جذر المحتوى، ويكتب التحذيرات والأخطاء في سجل الأحداث أيضًا. استخرج الأرشيف إلى
مجلد على مستوى الجهاز (مثل `C:\Program Files\ContextIndex`)، ثم نفّذ الأمر التالي في PowerShell **بصلاحيات المسؤول**:

```powershell
& "C:\Program Files\ContextIndex\contextindex-<version>-win-x64\cli\contextindex.exe" service install
contextindex service status
```

يسجّل [`contextindex service install`](../cli/service.md) الخدمة `ContextIndex` (نوع البدء *تلقائي (بدء مؤجل)*، والحساب
*LocalService*، وإعادة التشغيل بعد الإخفاقات)، ويخصص لها دليل البيانات `C:\ProgramData\ContextIndex`، ويسجّل مصدر سجل الأحداث،
ثم يشغّلها. للاطلاع على التفاصيل والخيارات والتحديثات، راجع: [التشغيل بوصفه خدمة](../administration/running-as-a-service.md#windows-service).

| النقطة | السبب |
|---|---|
| للخدمة **دليل بيانات خاص بها** | يتبع دليل البيانات الافتراضي الحساب الذي يشغّل العملية. تستخدم الخدمة `C:\ProgramData\ContextIndex`، وليس دليلك `%LOCALAPPDATA%\ContextIndex`، لذا يُعد تشغيلها الأول تثبيتًا جديدًا له إعداد تشغيل أول مستقل. لاستخدام تثبيتك الحالي، راجع [تثبيت موجود](../administration/running-as-a-service.md#existing-installation). |
| حافظ على استخدام الحساب نفسه دائمًا | على Windows، تُحمى حلقة المفاتيح باستخدام DPAPI للحساب الذي يشغّل ContextIndex. لا يستطيع حساب آخر فك تشفيرها: سيحتاج المستخدمون إلى تسجيل الدخول مجددًا، ولن يمكن قراءة كلمات مرور قواعد البيانات المحفوظة أو اتصال PostgreSQL لقاعدة بيانات الإدارة. |
| شغّل CLI باستخدام دليل بيانات الخدمة | `contextindex --data C:\ProgramData\ContextIndex …`. تحتاج الأوامر التي تتطلب أسرارًا مخزنة إلى حلقة مفاتيح حساب الخدمة؛ استخدم واجهة الويب لتنفيذها. |
| يجب أن يتمكن حساب الخدمة من قراءة مجلدات المصادر | لا يستطيع *LocalService* قراءة ملف تعريف المستخدم، ويقرأ مشاركات الشبكة دون مصادقة. امنح إذن القراءة (`icacls C:\repos /grant "NT AUTHORITY\LocalService:(OI)(CI)RX"`) أو استخدم `--account NetworkService`. |
| توقّع تشغيل محادثة الذكاء الاصطناعي على CPU | تعمل الخدمات دون جلسة سطح مكتب؛ وغالبًا ما يتعذر استخدام محمّل Vulkan في برنامج تشغيل GPU في هذه الحالة (*The Vulkan driver could not be initialized*). |
| السجلات | تظهر التحذيرات والأخطاء (بما فيها رمز الإعداد الذي يُستخدم مرة واحدة) في عارض الأحداث: *سجلات Windows ← التطبيق*، بالمصدر `ContextIndex`. |

للتثبيت الشخصي، تكون [المهمة المجدولة](#5-start-automatically-at-sign-in) أبسط، وتحافظ على دليل بياناتك وإمكانية استخدام
GPU.

## جدار الحماية والشبكة {#firewall-and-network}

في الوضع المحلي، يستمع ContextIndex على `127.0.0.1:5184` فقط. لا يمكن الوصول إليه من أجهزة الكمبيوتر الأخرى، ولا يطلب Windows إنشاء
قاعدة في جدار الحماية.

**منفذ آخر.** شغّله باستخدام `--urls`:

```powershell
.\ContextIndex.Web.exe --urls http://127.0.0.1:5185
```

أو عيّن متغير البيئة `ASPNETCORE_URLS`. إذا كان المنفذ مستخدمًا، يفشل البدء ويعرض خادم الويب خطأ *address already in use*؛
اختر منفذًا آخر.

**الوصول من أجهزة كمبيوتر أخرى.** يحوّل هذا التثبيت الشخصي إلى خادم. يُفضّل إعداد بيئة مناسبة للفريق (الوضع المركزي خلف
وكيل عكسي مع HTTPS؛ راجع [أوضاع النشر](../administration/deployment-modes)). إذا كنت لا تزال ترغب في تجربته على شبكة
موثوقة:

1. استمع على جميع الواجهات: `--urls http://0.0.0.0:5184`.
2. اسمح باسم المضيف الذي يستخدمه الآخرون: في الوضع المحلي، لا يُقبل سوى `localhost` و`127.0.0.1` و`[::1]`، ويؤدي أي اسم مضيف آخر إلى
   *400 Bad Request*. عيّن `AllowedHosts`، مثلًا `$env:AllowedHosts = 'localhost;127.0.0.1;mypc.lan'`.
3. اسمح بالمنفذ في جدار الحماية (بصلاحيات المسؤول):
   `New-NetFirewallRule -DisplayName 'ContextIndex' -Direction Inbound -Protocol TCP -LocalPort 5184 -Action Allow -Profile Private`.
4. يتطلب إعداد التشغيل الأول رمز الإعداد من وحدة التحكم أو السجل (من أي جهاز كمبيوتر)؛ وتُحتسب محاولات تسجيل الدخول من جهاز كمبيوتر آخر
   ضمن حد قفل الحساب (تؤدي 5 كلمات مرور خاطئة إلى قفل الحساب لمدة 15 دقيقة).

## إعدادات التكوين {#configuration}

الإعدادات غير الموجودة في واجهة الويب هي مفاتيح إعدادات (راجع
[مرجع الإعدادات](../administration/configuration-reference)). على Windows، عيّنها بوصفها **متغيرات بيئة للمستخدم**، مع استخدام
`__` فاصلًا:

```powershell
[Environment]::SetEnvironmentVariable('ContextIndex__DataDirectory', 'C:\ContextIndex\data', 'User')
```

تبقى متغيرات البيئة بعد الترقيات، ويقرؤها مضيف الويب **وكذلك** CLI. يعمل `web\appsettings.json` أيضًا مع مضيف
الويب، لكنه يُستبدل مع كل إصدار جديد، ولا يقرؤه CLI.

## برامج تشغيل GPU {#gpu-drivers}

تستخدم محادثة الذكاء الاصطناعي المحلية GPU عبر **Vulkan**، الذي يثبّته كل برنامج تشغيل GPU حديث (`C:\Windows\System32\vulkan-1.dll`). ثبّت
أحدث برنامج تشغيل من الشركة المصنّعة لوحدة GPU (NVIDIA أو AMD أو Intel)؛ لا تحتاج إلى CUDA أو أي SDK آخر. تعرض صفحة **الذكاء الاصطناعي ← نماذج الذكاء الاصطناعي المحلية**
ما إذا كانت GPU مستخدمة وسبب عدم استخدامها. تلجأ جلسات سطح المكتب البعيد والحسابات التي لا تملك وصولًا إلى GPU إلى CPU. راجع
[لا تُستخدم GPU](../troubleshooting/gpu-not-used).

يدعم أرشيف الإصدار أيضًا إنشاء التضمينات على GPU عبر **DirectML**، على أي GPU يدعم DirectX 12، باستخدام DirectML المضمّن في Windows (Windows 11). على
Windows 10، يكون إصدار DirectML المضمّن في النظام قديمًا جدًا: توفر صفحة **الذكاء الاصطناعي ← النماذج والتضمينات ← العتاد** حزمة DirectML القابلة لإعادة التوزيع من Microsoft (يُنزّل نحو
193 MB مرة واحدة من nuget.org أو المرآة التي تستخدمها، ويُحتفظ بنحو 18 MB في دليل البيانات؛ ويتطلب ذلك اتصال HTTPS صادرًا إلى `api.nuget.org`، أو اضبط
`ContextIndex__Embeddings__DirectMlFeed` على `off`). راجع [DirectML على Windows 10](../user-guide/models-and-embeddings#directml-on-windows-10).
عند أي إخفاق في GPU، يُستخدم CPU بدلًا منه.

## الملفات والمجلدات {#files-and-folders}

| المسار | المحتوى |
|---|---|
| `%LOCALAPPDATA%\Programs\ContextIndex\contextindex-<version>-win-x64\` | البرنامج (حيث استخرجته) |
| `%LOCALAPPDATA%\ContextIndex\` | [دليل البيانات](../administration/data-directory): قواعد البيانات وحلقة المفاتيح والنماذج والنسخ الاحتياطية |

لا يكتب ContextIndex أي إدخالات في سجل Windows أو أي شيء في `Program Files`. راجع [إزالة التثبيت](./uninstall).

## استكشاف الأخطاء وإصلاحها {#troubleshooting}

| العَرَض | السبب | الحل |
|---|---|---|
| تُغلق نافذة وحدة التحكم فورًا | خطأ عند بدء التشغيل؛ تختفي الرسالة مع النافذة. | شغّله من نافذة PowerShell لقراءة الخطأ. |
| *address already in use* | يستخدم برنامج آخر (أو نسخة ثانية من ContextIndex) المنفذ 5184. | أوقف العملية الأخرى أو استخدم `--urls` مع منفذ آخر. |
| يعرض المتصفح *400 Bad Request* | فُتحت الصفحة باسم مضيف غير `localhost` أو `127.0.0.1` في الوضع المحلي. | استخدم `http://127.0.0.1:5184` أو عيّن `AllowedHosts`. |
| لا يُتعرّف على `contextindex` | مجلد `cli` غير موجود ضمن `PATH`، أو فُتحت نافذة الطرفية قبل التغيير. | أضفه (الخطوة 4) وافتح نافذة طرفية جديدة. |
| بعد الانتقال إلى حساب آخر، يجب على الجميع تسجيل الدخول مجددًا ولا تعمل كلمات مرور PostgreSQL المحفوظة | حلقة المفاتيح مرتبطة بحساب Windows (DPAPI). | حافظ على استخدام الحساب نفسه، أو أدخل كلمات المرور مجددًا. راجع [النسخ الاحتياطي والاستعادة](./backup-and-restore#restore-on-another-machine). |

للمزيد: [استكشاف الأخطاء وإصلاحها](../troubleshooting/).

## صفحات ذات صلة {#related-pages}

- [البدء السريع](../getting-started/quick-start)
- [الترقية](./upgrading)، [النسخ الاحتياطي والاستعادة](./backup-and-restore)، [إزالة التثبيت](./uninstall)
- [دليل البيانات](../administration/data-directory)

---
title: "تثبيت CLI"
description: "إضافة الأمر contextindex إلى PATH على Windows وLinux وmacOS، وتشغيله في حاوية Docker، وتثبيته من الكود المصدري بوصفه أداة .NET، وحل مشكلتي \"not recognized\" و\"command not found\"."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

يتضمن كل تثبيت لـ ContextIndex أداة سطر الأوامر `contextindex`، غير أن الطرفية لا تعثر على الأمر وحده إلا إذا كان مجلده ضمن
**`PATH`**. ولا تغيّر أرشيفات الإصدار قيمة `PATH`: فإلى أن يُضاف CLI إليه، يفشل `contextindex --help` بإحدى الرسائل التالية:

- Windows PowerShell: <span class="ci-msg">The term 'contextindex' is not recognized as the name of a cmdlet, function, script file, or operable program.</span>
- موجه الأوامر في Windows: <span class="ci-msg">'contextindex' is not recognized as an internal or external command, operable program or batch file.</span>
- Linux وmacOS: <span class="ci-msg">contextindex: command not found</span> (bash) أو <span class="ci-msg">zsh: command not found: contextindex</span>

ويهمّ `PATH` وكلاء البرمجة أيضًا: إذ تشغّل إعدادات MCP المعروضة في صفحة **عمليات التكامل وMCP** وفي هذا التوثيق الأمرَ
`contextindex mcp`، لذا يجب أن تعثر عملية الوكيل نفسها على `contextindex` (أو أن تتلقى مساره الكامل).

## أين يوجد CLI {#where-the-cli-is}

| التثبيت | CLI | ضمن `PATH`؟ |
|---|---|---|
| أرشيف الإصدار لـ Windows (`contextindex-<version>-win-x64.zip`) | `cli\contextindex.exe`، بجوار `web\` | لا: [أضف المجلد](#windows) |
| أرشيف الإصدار لـ Linux (`contextindex-<version>-linux-x64.tar.gz`، `linux-arm64`) | `cli/contextindex`، بجوار `web/` | لا: [أنشئ رابطًا إليه](#linux) |
| أرشيف الإصدار لـ macOS (`contextindex-<version>-osx-arm64.tar.gz`) | `cli/contextindex`، بجوار `web/` | لا: [أنشئ رابطًا إليه](#macos) |
| صورة Docker | `/usr/local/bin/contextindex` داخل الحاوية | داخل الحاوية: نعم ([Docker](#docker)) |
| أداة .NET (`dotnet tool install -g`) | `~/.dotnet/tools` (على Windows: `%USERPROFILE%\.dotnet\tools`) | نعم، حيثما أضاف .NET SDK هذا المجلد إلى `PATH` ([أداة .NET](#net-tool)) |
| نسخة الكود المصدري | المشروع `src/ContextIndex.Cli` | لا: [ثبّته بوصفه أداة .NET](#from-source) أو استخدم `dotnet run` |

مجلد `cli` في الأرشيف **مستقل بذاته**: يحمل بيئة تشغيل .NET الخاصة به، فلا حاجة إلى تثبيت .NET. لكنه ليس ملفًا واحدًا:
إذ توجد بيئة التشغيل وبرامج تشغيل قواعد البيانات والمكتبات الأصلية (ONNX Runtime وSQLite) بجوار الملف التنفيذي. لذا أضف
**المجلد** إلى `PATH` أو أنشئ رابطًا إلى الملف التنفيذي، ولا تنسخ الملف التنفيذي وحده إلى مكان آخر.

بعد أي تغيير في `PATH`، افتح طرفية **جديدة**؛ فالطرفيات والمحررات ووكلاء البرمجة التي كانت تعمل من قبل تحتفظ بقيمة `PATH`
القديمة إلى أن يُعاد تشغيلها. ثم تحقّق:

```bash
contextindex --version   # the version, for example 0.9.0
contextindex --help      # the usage text with every command
contextindex info        # the version, the data directory and the database as JSON
```

## Windows {#windows}

يستخرج [التثبيت على Windows](../installation/windows.md) الأرشيف إلى
`%LOCALAPPDATA%\Programs\ContextIndex\contextindex-<version>-win-x64`، ويوجد CLI في مجلد `cli` داخله. أضف هذا المجلد إلى
`PATH` **الخاص بالمستخدم** (لا حاجة إلى صلاحيات المسؤول).

**من الإعدادات:**

1. افتح قائمة *ابدأ*، واكتب *environment variables* (متغيرات البيئة)، ثم اختر ***Edit environment variables for your account***.
   (يمكن الوصول إلى مربع الحوار نفسه من *الإعدادات ← النظام ← حول ← إعدادات النظام المتقدمة ← متغيرات البيئة…*، وقد يطلب هذا
   المسار صلاحيات المسؤول.)
2. ضمن *متغيرات المستخدم*، حدّد **Path** واختر **تحرير…** (إذا لم يوجد `Path` بعد: **جديد…** مع الاسم `Path`).
3. اختر **جديد**، والصق المسار الكامل لمجلد `cli`، مثل
   `C:\Users\<you>\AppData\Local\Programs\ContextIndex\contextindex-<version>-win-x64\cli`، ثم أكّد كل مربع حوار بالزر **موافق**.
4. افتح طرفية جديدة وشغّل `contextindex --help`.

**من PowerShell** (التغيير نفسه دون مربع حوار؛ ولا يُضاف المجلد مرة ثانية إذا كان له إدخال من قبل):

```powershell
$cli = "$env:LOCALAPPDATA\Programs\ContextIndex\contextindex-<version>-win-x64\cli"
$path = [Environment]::GetEnvironmentVariable('Path', 'User')
$entries = @("$path".Split(';') | Where-Object { $_ -and $_ -ne $cli }) + $cli
[Environment]::SetEnvironmentVariable('Path', ($entries -join ';'), 'User')
$env:Path += ";$cli"   # this terminal too; every new terminal reads the user PATH
contextindex --help
```

يعرض `Get-Command contextindex` (في PowerShell) أو `where.exe contextindex` (في موجه الأوامر) الملف الذي يُشغَّل فعلًا. ملاحظات:

- **الترقيات:** يتضمن اسم المجلد رقم الإصدار. بعد [الترقية](../installation/upgrading.md)، عدّل الإدخال ليشير إلى المجلد الجديد،
  وإلا فسيستمر تشغيل CLI القديم (ويكشف ذلك `contextindex --version`).
- **الملفات المحظورة:** أزل علامة التنزيل من الأرشيف **قبل** استخراجه (`Unblock-File .\contextindex-<version>-win-x64.zip`)،
  وإلا فقد يحظر SmartScreen الملف `contextindex.exe` أيضًا ([SmartScreen](../installation/windows.md#smartscreen)).
- **winget وScoop وChocolatey:** لا تتوفر حزمة لـ ContextIndex فيها. استخدم أرشيف الإصدار، أو [أداة .NET](#net-tool) حيثما كان
  .NET 11 SDK مثبّتًا.
- **خدمة Windows:** لا تحتاج الخدمة إلى `PATH` (فهي تشغّل `web\ContextIndex.Web.exe` بمساره الكامل). ودليل بياناتها هو
  `C:\ProgramData\ContextIndex`، لا دليل بيانات المستخدم: لذا شغّل CLI لها في طرفية بصلاحيات المسؤول باستخدام
  `contextindex --data C:\ProgramData\ContextIndex info` ([contextindex service](./service.md)).

## Linux {#linux}

للاستخدام ضمن حساب المستخدم نفسه (يستخرج [التثبيت على Linux](../installation/linux.md) الأرشيف إلى `~/.local/opt`)، أنشئ رابطًا
إلى الملف التنفيذي في `~/.local/bin`:

```bash
mkdir -p ~/.local/bin
ln -sf ~/.local/opt/contextindex-<version>-linux-x64/cli/contextindex ~/.local/bin/contextindex
contextindex --help
```

تضيف معظم التوزيعات `~/.local/bin` إلى `PATH` عند تسجيل الدخول إذا كان المجلد موجودًا (Debian وUbuntu عبر `~/.profile`). وإذا ظل
`contextindex` غير موجود، فأضفه بنفسك وأعد تحميل الملف (في zsh: `~/.zprofile`):

```bash
echo 'export PATH="$HOME/.local/bin:$PATH"' >> ~/.profile
. ~/.profile
```

ولإتاحته لجميع الحسابات، ولخادم مثبّت بوصفه [خدمة systemd](../installation/linux.md#3-install-as-a-server-systemd-system-service)،
أنشئ الرابط في `/usr/local/bin`. ومع الرابط `current` في ذلك التنظيم، يتبع الأمر كل ترقية تلقائيًا:

```bash
sudo ln -sf /opt/contextindex/current/cli/contextindex /usr/local/bin/contextindex
sudo -u contextindex contextindex --data /var/lib/contextindex info
```

ملاحظات:

- **اجعله قابلًا للتنفيذ:** يحتفظ الأرشيف ببت التنفيذ. وإذا فقده الملف (مثلًا بعد نسخه عبر Windows)، تعرض الصدفة
  <span class="ci-msg">Permission denied</span>: `chmod +x <folder>/cli/contextindex`.
- **أنشئ رابطًا ولا تنسخ** الملف التنفيذي: فهو يحمّل بيئة التشغيل والمكتبات من مجلده.
- **مستخدم الخدمة:** تعمل خدمة systemd باسم المستخدم `contextindex` مع دليل البيانات `/var/lib/contextindex`. وتشغّل الوحدة
  مضيف الويب بمساره الكامل، فلا تحتاج إلى `PATH`. أما CLI فلا يقرأ إلا متغيرات البيئة و`--data`: لذا شغّله باسم مستخدم الخدمة
  مع `--data /var/lib/contextindex`، كما في المثال أعلاه ([شغّل CLI باسم مستخدم الخدمة](../installation/linux.md#3-install-as-a-server-systemd-system-service)).
- يعرض `ls -l "$(command -v contextindex)"` الوجهة التي يشير إليها الرابط؛ وبعد ترقية لا تستخدم الرابط `current`، أنشئ رابطًا إلى
  المجلد الجديد.

## macOS {#macos}

أرشيف macOS مخصص لأجهزة **Apple Silicon** (`osx-arm64`، أي M1 وما بعده؛ ويطبع `uname -m` القيمة `arm64`). ولا يتوفر أرشيف ولا
حزمة أداة .NET لأجهزة Mac المزودة بمعالجات Intel: فلا تتوفر نسخة من ONNX Runtime لأجهزة Mac بمعالجات Intel بعد 1.23.2، لذا
لا يُبنى الخادم ولا CLI الخاص به لهذه الأجهزة. ويمكن لجهاز Mac بمعالج Intel استخدام [وكيل العميل](../installation/client-agent.md) مع خادم
يعمل على حاسوب آخر ([متطلبات النظام](../getting-started/system-requirements.md#windows-arm64-and-intel-macs)).

1. **أزل سمة الحجر.** يضع المتصفح علامة على الملفات المنزّلة، فيرفض Gatekeeper تشغيل CLI ومكتباته الأصلية
   (الملفات الثنائية موقّعة بتوقيع ad-hoc، لكنها غير موثّقة). بعد [التحقق من التنزيل](../installation/verify-download.md)، أزل
   السمة من المجلد بأكمله:

   ```bash
   xattr -dr com.apple.quarantine ~/Applications/ContextIndex/contextindex-<version>-osx-arm64
   ```

   لا تحمل الأرشيفات المنزّلة باستخدام `curl` أو `gh release download` هذه السمة ([Gatekeeper والحجر](../installation/macos.md#gatekeeper-and-quarantine)).
2. **أنشئ رابطًا إلى الملف التنفيذي** في مجلد ضمن `PATH`:

   ```bash
   mkdir -p ~/.local/bin
   ln -sf ~/Applications/ContextIndex/contextindex-<version>-osx-arm64/cli/contextindex ~/.local/bin/contextindex
   ```

3. **أضف `~/.local/bin` إلى `PATH`** إن لم يكن فيه بعد (zsh هي الصدفة الافتراضية في macOS)، ثم افتح طرفية جديدة وتحقّق:

   ```bash
   echo 'export PATH="$HOME/.local/bin:$PATH"' >> ~/.zprofile
   contextindex --help
   ```

   ولإتاحته لجميع الحسابات، أنشئ الرابط في `/usr/local/bin` بدلًا من ذلك (`sudo mkdir -p /usr/local/bin`، ثم `sudo ln -sf … /usr/local/bin/contextindex`)؛
   فهذا المجلد ضمن `PATH` في كل طرفية.

لا تقرأ التطبيقات التي تُشغَّل من Dock أو Finder (مثل Claude Desktop والمحررات) الملف `~/.zprofile`. فإذا لم يعثر أحدها على
`contextindex`، فضع المسار الكامل للملف التنفيذي في إعدادات MCP الخاصة به.

## Docker {#docker}

تضع صورة الحاوية CLI ضمن `PATH` الخاص بها: إذ يشغّل `/usr/local/bin/contextindex` الأمر `dotnet /app/cli/contextindex.dll` ببيئة
الحاوية، فيستخدم دليل البيانات نفسه (`/data`) وقاعدة البيانات نفسها اللذين يستخدمهما تطبيق الويب. شغّله داخل الحاوية، لا على
المضيف:

```bash
# in the folder of the Compose file (service name contextindex)
docker compose exec contextindex contextindex --help
docker compose exec contextindex contextindex info

# any container (docker ps shows its name)
docker exec -it <container> contextindex info
```

عند استخدام `compose.release.yaml`، أضف `-f compose.release.yaml` بعد `docker compose`. ولتشغيل خادم MCP عبر stdio لوكيل برمجة
يعمل على المضيف، عطّل تخصيص الطرفية باستخدام `-T` (`docker compose exec -T contextindex contextindex mcp`)، أو اربط الوكيل عن بُعد
([ContextIndex في Docker](../mcp/connect-a-client.md#docker)). ولاختصار الأمر على المضيف، عرّف اسمًا مستعارًا:

```bash
alias contextindex='docker compose -f /path/to/compose.yaml exec contextindex contextindex'
```

## في صورة أداة .NET {#net-tool}

حيثما كان .NET 11 SDK مثبّتًا، يمكن تثبيت CLI بوصفه أداة .NET من حزم `ContextIndex.Cli*.nupkg` الخاصة بالإصدار
([مرجع CLI: في صورة أداة .NET](./index.md#net-tool)):

```bash
dotnet tool install -g ContextIndex.Cli --version <version> --source <folder with the packages>
```

توجد الأدوات العامة في `~/.dotnet/tools` (على Windows: `%USERPROFILE%\.dotnet\tools`). ويضيف مثبّت .NET SDK على Windows هذا
المجلد إلى `PATH`؛ أما على Linux وmacOS، فيطبع `dotnet tool install -g` طريقة إضافته عندما يكون مفقودًا. أضفه عند الحاجة
(`export PATH="$PATH:$HOME/.dotnet/tools"` في `~/.profile` أو `~/.zprofile`) ثم افتح طرفية جديدة.

## للمطورين: البناء من الكود المصدري {#from-source}

من نسخة الكود المصدري، يشغّل `dotnet run --project src/ContextIndex.Cli -- <command>` أداة CLI دون تثبيتها. وللحصول على الأمر
`contextindex` وحده (ولوكلاء البرمجة الذين يتوقفون عن الانتظار حين يبدأ `dotnet run` بالبناء أولًا)، احزم المشروع وثبّته بوصفه
أداة .NET عامة. يحمل البناء من الكود المصدري إصدار التطوير `<next version>-dev` (مثل `0.9.0-dev`؛ ويضيف
`contextindex --version` الإيداع: `0.9.0-dev+<commit>`).

**Windows:**

```powershell
dotnet pack src/ContextIndex.Cli -c Release -o artifacts/cli-tool
dotnet tool install -g ContextIndex.Cli.win-x64 --source artifacts/cli-tool --version 0.9.0-dev
contextindex --help
```

يستخدم البناء على Windows نسخة DirectML من ONNX Runtime (تضمينات GPU)، ولا تتوفر هذه النسخة إلا لـ Windows. لذلك لا يكتب
`dotnet pack` إلا الحزمة `ContextIndex.Cli.win-x64.<version>.nupkg`، ويُبلغ عن أخطاء للمنصات الأخرى (`win-arm64`
و`linux-x64` و`linux-arm64` و`osx-arm64`)؛ ومع ذلك تبقى الحزمة صالحة للاستخدام. ثبّتها باسمها الخاص، `ContextIndex.Cli.win-x64`. ومع
`-p:ContextIndexDirectML=false` تكتب عملية الحزم الحزمَ الست كلها (مع نسخة CPU من ONNX Runtime)، ويعمل
`dotnet tool install -g ContextIndex.Cli …` كما يعمل مع الإصدارات المنشورة.

**Linux وmacOS:**

```bash
dotnet pack src/ContextIndex.Cli -c Release -o artifacts/cli-tool
dotnet tool install -g ContextIndex.Cli --source artifacts/cli-tool --version 0.9.0-dev
contextindex --help
```

هنا يستخدم البناء نسخة CPU من ONNX Runtime، وتكتب عملية الحزم الحزمة الرئيسية `ContextIndex.Cli.<version>.nupkg` (التي تشير إلى
حزم المنصات) إضافةً إلى حزمة لكل منصة؛ ويختار `dotnet tool install` الحزمة المناسبة لهذا الحاسوب.

**بعد إعادة البناء:** لا يثبّت `dotnet tool update` إلا إصدارًا مختلفًا؛ ومع إصدار `-dev` نفسه يجيب بالرسالة
<span class="ci-msg">Tool 'contextindex.cli.win-x64' (version '0.9.0-dev') is already installed.</span> لذا أزل التثبيت ثم ثبّت مجددًا:

```bash
dotnet tool uninstall -g ContextIndex.Cli.win-x64     # Linux and macOS: ContextIndex.Cli
dotnet tool install -g ContextIndex.Cli.win-x64 --source artifacts/cli-tool --version 0.9.0-dev
```

عندما يتغير الإصدار (إصدار منشور، أو بادئة إصدار جديدة)، يستبدل `dotnet tool update -g <package> --source <folder> --version <version>`
الأداة. ولا يمكن أن يوفّر الأمرَ إلا حزمة واحدة: فتثبيت `ContextIndex.Cli` بينما `ContextIndex.Cli.win-x64` مثبّتة يفشل بالرسالة
<span class="ci-msg">Command 'contextindex' conflicts with an existing command from another tool.</span>
ويعرض `dotnet tool list -g` ما هو مثبّت. واحرص على أن تبقى الأداة بإصدار مضيف الويب الذي تُستخدم معه
([قواعد المخطط](./index.md#schema-rules)).

## استكشاف الأخطاء وإصلاحها {#troubleshooting}

| المشكلة | السبب | الحل |
|---|---|---|
| <span class="ci-msg">'contextindex' is not recognized …</span> أو <span class="ci-msg">command not found</span> | CLI ليس ضمن `PATH`، أو فُتحت الطرفية قبل التغيير. | أضفه ([Windows](#windows)، [Linux](#linux)، [macOS](#macos)) وافتح طرفية جديدة، أو استدعِه بمساره الكامل. |
| تعثر الطرفية عليه، ولا يعثر عليه وكيل البرمجة (*command not found*، *ENOENT*، *failed to start*) | شُغّل الوكيل (أو التطبيق الذي يعمل فيه) قبل التغيير، أو أنه تطبيق سطح مكتب لا يقرأ ملف تعريف الصدفة. | أعد تشغيل الوكيل، وإلا فضع المسار الكامل لـ `contextindex(.exe)` في إعدادات MCP الخاصة به ([ربط وكيل برمجة](../mcp/connect-a-client.md)). |
| يعمل إصدار قديم | إدخال قديم في `PATH` أو رابط قديم، أو تثبيتان (أرشيف وأداة .NET): ويُشغَّل أولهما ظهورًا في `PATH`. | `contextindex --version`؛ ويعرض `Get-Command contextindex -All` (PowerShell) أو `where.exe contextindex` أو `type -a contextindex` كل التطابقات. أزل القديم. |
| <span class="ci-msg">Permission denied</span> (Linux وmacOS) | بت التنفيذ مفقود. | `chmod +x <folder>/cli/contextindex` |
| يرفض macOS فتحه، أو يفشل تحميل مكتباته | سمة الحجر على الملف المنزّل. | `xattr -dr com.apple.quarantine <folder>` ([macOS](#macos)) |
| يرى CLI مشاريع غير التي يراها تطبيق الويب، أو لا يرى أي مشاريع | يستخدم دليل بيانات آخر أو قاعدة بيانات أخرى. | يعرض `contextindex info` القيمتين `dataDirectory` و`database`؛ راجع [أي دليل بيانات](#data-directory). |

### دليل البيانات الذي يستخدمه CLI {#data-directory}

يعمل CLI على **دليل البيانات نفسه** الذي يستخدمه الخادم، ويختاره بالترتيب نفسه: `--data <dir>`، ثم
`ContextIndex__DataDirectory`، ثم `CONTEXTINDEX_DATA`، ثم الدليل الافتراضي للمنصة (Windows: `%LOCALAPPDATA%\ContextIndex`،
وmacOS: `~/Library/Application Support/ContextIndex`، وLinux: `~/.local/share/contextindex`). ولا يقرأ إلا متغيرات البيئة و`--data`،
ولا يقرأ `appsettings.json`. لذا إذا كان الخادم يستخدم دليل بيانات آخر (خدمة، أو مجلد مضبوط، أو PostgreSQL)، فيحتاج CLI إلى القيم
نفسها: `--data` أو المتغيرات ([دليل البيانات](./index.md#the-data-directory)، [إعدادات التكوين](./index.md#configuration)).

### الوضع المحلي أو البعيد {#local-or-remote}

دون خيارات إضافية، يعمل CLI في **الوضع المحلي**، مباشرةً على دليل البيانات في هذا الحاسوب. وللعمل مع خادم على حاسوب آخر (أو
مع ما يحتفظ به خادم قيد التشغيل في ذاكرته)، استخدم **الوضع البعيد**: `--server <url>` (أو `CONTEXTINDEX_SERVER`) مع مفتاح API
في `CONTEXTINDEX_API_KEY` أو في ملف يُحدَّد باستخدام `--api-key-file`:

```bash
export CONTEXTINDEX_API_KEY=cix_…        # PowerShell: $env:CONTEXTINDEX_API_KEY = 'cix_…'
contextindex --server https://contextindex.example.com projects list
```

التفاصيل: [الوضع البعيد ومفاتيح API](./remote-mode.md).

### وكلاء البرمجة {#coding-agents}

تشغّل إعدادات MCP التي تعرضها صفحة **عمليات التكامل وMCP**، وتلك الواردة في [ربط وكيل برمجة](../mcp/connect-a-client.md)، الأمرَ
`contextindex mcp`: إما بالمسار الكامل لـ CLI الموجود بجوار الخادم، وإما بالأمر `contextindex` وحده. ولا يعمل الأمر وحده إلا إذا
كان CLI ضمن `PATH` الخاص بعملية **الوكيل**. وبعد إضافته، أعد تشغيل الوكيل (والمحرر أو التطبيق الذي يعمل فيه). راجع
[contextindex mcp](./mcp.md).

## صفحات ذات صلة {#related-pages}

- [مرجع CLI](./index.md) و[مرجع الأوامر](./reference.mdx)
- [التثبيت على Windows](../installation/windows.md)، و[Linux](../installation/linux.md)، و[macOS](../installation/macos.md)، و[Docker](../installation/docker.md)
- [ربط وكيل برمجة](../mcp/connect-a-client.md)
- [إزالة التثبيت](../installation/uninstall.md): حذف إدخال `PATH` أو الرابط

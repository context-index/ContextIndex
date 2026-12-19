---
title: "وكيل العميل"
description: "ثبّت وكيل العميل على Windows أو macOS أو Linux، واربطه برمز تسجيل لمرة واحدة، وأضف المجلدات وأبقِها متزامنة، وعالج المشكلات الشائعة."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

يعمل **وكيل العميل** (`contextindex-agent`) على حاسوب الموظف، ويزامن المجلدات المختارة مع **مشاريع شخصية** على خادم
ContextIndex. لا يبحث في المشروع الشخصي أحد سوى مالكه؛ ولا يرى المسؤولون إلا الأعداد ومساحة التخزين، ولا يرون أبدًا الأسماء أو
المسارات أو المحتوى. تشرح هذه الصفحة تثبيت الوكيل وربطه وإضافة المجلدات. أما ما تعرضه لوحة المعلومات فتشرحه صفحة
[وكيل العميل](../user-guide/client-agent)، وتجد كل أمر في [مرجع وكيل العميل](../cli/agent).

قبل أن تبدأ:

- يعمل الخادم في وضع **Central**، وقد **فعّل** أحد المسؤولين **وكيل العميل** وسمح لك باستخدامه
  ([وكلاء العميل](../administration/client-agents)). وهو متوقف افتراضيًا. وعند تفعيله يظهر <span class="ci-ui" data-key="NavClientAgent">وكيل العميل</span> في
  الشريط الجانبي للوحة المعلومات (العنوان `/account/agent`).
- يمكن الوصول إلى الخادم عبر **HTTPS** من حاسوبك. ولا يُقبل HTTP غير المشفّر إلا لخادم يعمل على الحاسوب نفسه (عنوان الاسترجاع
  المحلي)، لأغراض الاختبار.

## التنزيل {#download}

يتضمن كل إصدار من ContextIndex على [GitHub](https://github.com/context-index/ContextIndex/releases) أرشيفًا واحدًا للوكيل لكل
منصة. وتوفر صفحة لوحة المعلومات روابط إلى أرشيفات رقم إصدار الخادم، وتعرض أولًا الأرشيف المعتاد لنظام التشغيل لديك
(`win-x64` و`osx-arm64` و`linux-x64`)؛ أما على Windows لمعالجات ARM أو على جهاز Mac بمعالج Intel، فاختر الأرشيف المناسب من القائمة. ويوفر الوكيل
جميع الميزات على المنصات الست كلها. وعلى جهاز Mac بمعالج Intel، يكون الوكيل هو الجزء الوحيد من ContextIndex، إذ يعمل الخادم على حاسوب آخر
([متطلبات النظام](../getting-started/system-requirements#windows-arm64-and-intel-macs)).

| المنصة | الأرشيف |
|---|---|
| Windows (x64) | `contextindex-agent-<version>-win-x64.zip` |
| Windows لمعالجات ARM ‏(ARM64) | `contextindex-agent-<version>-win-arm64.zip` |
| macOS (Apple silicon) | `contextindex-agent-<version>-osx-arm64.tar.gz` |
| macOS (Intel) | `contextindex-agent-<version>-osx-x64.tar.gz` |
| Linux (x64) | `contextindex-agent-<version>-linux-x64.tar.gz` |
| Linux (ARM64) | `contextindex-agent-<version>-linux-arm64.tar.gz` |
| مثبّت Windows (x64) | `contextindex-agent-<version>-win-x64.msi` |
| مثبّت Windows (ARM64) | `contextindex-agent-<version>-win-arm64.msi` |

ولنظامَي macOS وLinux تتوفر أيضًا حزم تثبيت (`.pkg` و`.deb` و`.rpm`) تُعِدّ الوكيل لجميع مستخدمي الحاسوب، وتشغّله في الخلفية،
وتأخذ إعدادات الحاسوب من فريق تقنية المعلومات أو من نظام MDM: [حزم وكيل العميل لنظامَي macOS وLinux](./client-agent-macos-linux).

يحتوي كل أرشيف على ملف تنفيذي واحد مستقل (`contextindex-agent`، وعلى Windows `contextindex-agent.exe`؛ دون الحاجة إلى تثبيت
.NET)، وملف `README.md` قصير، وملفات الترخيص، و`VERSION`. ويسرد ملف `SHA256SUMS.txt` في الإصدار المجموع الاختباري لكل أرشيف؛
فتحقّق منه قبل تشغيل الوكيل ([التحقق من التنزيل](./verify-download)):

```bash
sha256sum -c SHA256SUMS.txt --ignore-missing        # Linux؛ وعلى macOS: shasum -a 256 -c SHA256SUMS.txt --ignore-missing
```

```powershell
Get-FileHash .\contextindex-agent-<version>-win-x64.zip -Algorithm SHA256   # قارن الناتج بسطر هذا الملف في SHA256SUMS.txt
```

### من خادمك {#download-from-server}

عندما يخزّن المسؤول الوكيل على الخادم، تعرض صفحة لوحة المعلومات برامج تثبيته (`.msi` و`.pkg` و`.deb` و`.rpm`) وأرشيفاته من الخادم،
مع ملف `SHA256SUMS.txt` نفسه. وبجوارها، ينزّل **ملف الإعدادات لبرنامج التثبيت** الملف `contextindex-agent.json` متضمنًا عنوان الخادم
(ورمز تسجيل لمرة واحدة إن طلبته)؛ ضعه بجوار برنامج التثبيت قبل تشغيله.

## التثبيت {#install}

يعمل الوكيل لمستخدم نظام التشغيل المسجَّل دخوله، ولا يحتاج إلى صلاحيات المسؤول.

**Windows، باستخدام المثبّت**: شغّل `contextindex-agent-<version>-win-x64.msi` (ARM64: `contextindex-agent-<version>-win-arm64.msi`). فهو يثبّت الوكيل لك (دون صلاحيات المسؤول) في
`%LOCALAPPDATA%\Programs\ContextIndex Agent`، ويضيفه إلى `PATH` لديك، ويبدأ تشغيله في الخلفية عند كل تسجيل دخول
([التشغيل في الخلفية](#background)). الحزمة غير موقَّعة رقميًا: فإذا طلب SmartScreen التأكيد، فتحقّق من المجموع الاختباري، ثم اختر
**مزيد من المعلومات ← تشغيل على أي حال**. وللمسؤولين الذين يثبّتونه على حواسيب كثيرة: [نشر وكيل العميل](./client-agent-rollout).

**Windows، من الأرشيف** (PowerShell):

```powershell
Unblock-File .\contextindex-agent-<version>-win-x64.zip
Expand-Archive .\contextindex-agent-<version>-win-x64.zip "$env:LOCALAPPDATA\Programs"
$dir = "$env:LOCALAPPDATA\Programs\contextindex-agent-<version>-win-x64"
[Environment]::SetEnvironmentVariable("Path", [Environment]::GetEnvironmentVariable("Path", "User") + ";$dir", "User")
```

افتح نافذة أوامر جديدة بعد ذلك. يزيل `Unblock-File` علامة «تم تنزيله من الإنترنت»، فلا يطلب
[SmartScreen](./verify-download#windows-smartscreen) التأكيد عند التشغيل الأول.

**macOS** (على جهاز Mac بمعالج Intel، استخدم `osx-x64` بدلًا من `osx-arm64`):

```bash
tar -xzf contextindex-agent-<version>-osx-arm64.tar.gz
mkdir -p ~/.local/bin && cp contextindex-agent-<version>-osx-arm64/contextindex-agent ~/.local/bin/
xattr -d com.apple.quarantine ~/.local/bin/contextindex-agent 2>/dev/null || true
```

الملف التنفيذي موقَّع توقيعًا مخصصًا، لكنه غير موثَّق من Apple؛ ويزيل الأمر `xattr` علامة الحجر التي يضعها التنزيل عبر المتصفح
([macOS Gatekeeper](./verify-download#macos-gatekeeper)). وأضف `~/.local/bin` إلى `PATH` إن لم يكن مضافًا بعد.

**Linux**:

```bash
tar -xzf contextindex-agent-<version>-linux-x64.tar.gz
install -D -m 0755 contextindex-agent-<version>-linux-x64/contextindex-agent ~/.local/bin/contextindex-agent
```

تحقّق من التثبيت باستخدام `contextindex-agent --version`.

### في صورة أداة .NET {#net-tool}

حيثما كان .NET 11 SDK مثبَّتًا (على أجهزة المطورين)، يمكن أيضًا تثبيت الوكيل بوصفه أداة .NET، كما هو الحال مع
[CLI](../cli/index.md#net-tool). يتضمن كل إصدار الحزمة `ContextIndex.Agent.<version>.nupkg` (الحزمة التي تحدد اسمها) وحزمة لكل
منصة باسم `ContextIndex.Agent.<rid>.<version>.nupkg` لكل من `win-x64` و`win-arm64` و`linux-x64` و`linux-arm64` و`osx-x64` و`osx-arm64`.
نزّل الحزمة الأولى وحزمة منصتك في مجلد واحد، وتحقّق منهما باستخدام `SHA256SUMS.txt`، ثم نفّذ:

```bash
dotnet tool install -g ContextIndex.Agent --source ./downloads --version <version>
contextindex-agent --version
```

وهو البرنامج نفسه الموجود في الأرشيفات، لكنه يعتمد على إطار العمل: يعمل على بيئة تشغيل .NET 11 المضمَّنة في SDK، ويحدّثه الأمر
`dotnet tool update -g ContextIndex.Agent --source ./downloads --version <newer version>`. ويبقى التسجيل والمجلدات
والإعدادات كما هي مع الأرشيف.

## ربط الحاسوب {#enroll}

1. في لوحة المعلومات، افتح <span class="ci-ui" data-key="NavClientAgent">وكيل العميل</span> واختر <span class="ci-ui" data-key="AgentCreateCode">إنشاء رمز تسجيل</span>. يظهر الرمز مرة
   واحدة فقط، ويعمل مرة واحدة، وتنتهي صلاحيته بعد بضع دقائق (15 افتراضيًا).
2. شغّل الأمر الذي تعرضه الصفحة، مع عنوان الخادم:

   ```bash
   contextindex-agent enroll https://contextindex.example.org --code XXXX-XXXX-XXXX
   ```

   يحدد `--name` اسم الجهاز المعروض في لوحة المعلومات (الافتراضي: اسم الحاسوب). ومن دون `--code` يطلب الوكيل إدخال الرمز، فلا
   يُحفظ في سجل أوامر الصدفة.

يخزّن الوكيل **الرمز المميز للجهاز** في المخزن المحمي لمستخدم نظام التشغيل (DPAPI على Windows، وعلى macOS وLinux ملف لا يقرؤه
أحد سواك)، ولا يخزّن رمز التسجيل أبدًا. وتتلقى إشعارًا في لوحة المعلومات عند ربط جهاز بحسابك؛ وتُسرد أجهزتك ضمن
<span class="ci-ui" data-key="AgentDevicesTitle">أجهزتي</span>، حيث يمكنك إعادة تسميتها أو إلغاؤها.

### الربط عبر المتصفح {#enroll-browser}

من دون رمز، يتصل الوكيل عبر متصفحك:

```bash
contextindex-agent enroll https://contextindex.example.org
```

يعرض الوكيل رمزًا قصيرًا ويفتح صفحة **الموافقة على حاسوب** في لوحة المعلومات؛ سجّل الدخول، وتحقّق من الرمز، ثم وافق. بعد ذلك
يتلقى الوكيل الرمز المميز للجهاز ويتابع عمله. ويطلب `--browser` هذه الطريقة صراحةً (في نص برمجي أُعيد توجيه إدخاله مثلًا)، بينما
يكتفي `--no-open` بطباعة العنوان والرمز (للاستخدام في صدفة بعيدة).

## إضافة المجلدات {#add-folders}

```bash
contextindex-agent add ~/src/my-app                      # مشروع شخصي جديد يحمل اسم المجلد
contextindex-agent add ~/notes --project "Team notes"    # مشروع شخصي جديد بهذا الاسم
contextindex-agent add ~/src/api --project u-abcd2345ef  # مجلد إضافي في أحد مشاريعك الشخصية
```

لا يُرسَل إلى الخادم إلا اسم المجلد ومعرّف عشوائي وعنوان Git البعيد دون بيانات الاعتماد، ولا يُرسَل المسار المحلي أبدًا. ويحدد
الخادم الملفات التي تُفهرس (`.gitignore` واستثناءاته والامتدادات وحد الحجم) ويرسل هذه القواعد إلى الوكيل، فلا تُرفع أبدًا الملفات
التي لن يفهرسها الخادم.

## المزامنة {#sync}

```bash
contextindex-agent sync     # يرفع تغييرات كل المجلدات مرة واحدة ثم يخرج
contextindex-agent run      # يستمر في العمل: يراقب المجلدات، ويزامن بعد ثوانٍ من استقرار التغييرات، ويُوقَف بـ Ctrl+C
```

ترفع المزامنة الأولى كل ملف مختار؛ أما المزامنات اللاحقة فلا ترسل إلا ما تغيّر أو أُعيدت تسميته أو حُذف. ولا يُرفع مرتين أبدًا
محتوى موجود لدى الخادم، ويُستأنف الرفع المنقطع. وبعد المزامنة يفهرس الخادم المجلد في المسار المستقل للمشاريع الشخصية (افتراضيًا
بعد دقيقة تقريبًا من آخر مزامنة)، ثم تجده في البحث ومحادثة الذكاء الاصطناعي وعبر MCP.

**المزامنة المدركة لـ Git.** عندما يكون المجلد نسخة عمل Git لمستودع هو أيضًا مشروع للشركة على الخادم (مفهرس من نسخة الخادم من ذلك
المستودع)، وتستطيع قراءة ذلك المشروع، يُبلغ الوكيل بالإيداعات التي تستند إليها نسخة عملك، فيأخذ الخادم كل ملف لم تغيّره من نسخته
الخاصة بدلًا من طلبه. ولا يُرفع إلا ما يختلف (تغييراتك والملفات الجديدة)، وهذا يوفّر معظم الرفع الأول لمستودع كبير. ولا يغادر حاسوبك
لهذا الغرض إلا معرّفات الإيداعات. ولا يُؤخذ شيء من مشروع لا تستطيع قراءته، ولا لملف لا يفهرسه ذلك المشروع.

يعرض `contextindex-agent status` الخادم وحسابك والجهاز وكل مجلد مع تغييراته المعلّقة والملفات المتخطّاة وحالة الفهرس، ومساحة
التخزين التي تستخدمها. ويوقف `contextindex-agent pause` مزامنة مجلد، ويستأنفها `resume`.

**عند انقطاع الاتصال** (لا شبكة، أو لم تتصل الشبكة الافتراضية الخاصة VPN، أو الخادم متوقف أو مشغول)، يواصل `run` مراقبة مجلداتك:
فيسجّل الملفات المتغيّرة على حاسوبك (المسارات وقيم التجزئة فقط، ولا يسجّل المحتوى أبدًا)، ويعرضها `status` بوصفها تغييرات في قائمة
الانتظار، مع الوقت الذي توقف فيه الخادم عن الرد. والمجلد في هذه الحالة *في الانتظار* وليس في حالة خطأ. وعندما تتغيّر الشبكة (كأن
تتصل الشبكة الافتراضية الخاصة) يحاول الوكيل مجددًا على الفور؛ وإلا فيعيد المحاولة بعد فترات توقف متزايدة تصل إلى 15 دقيقة. وقبل أن
يرفع أي شيء من جديد، يجلب القواعد الحالية للخادم، فتسري الاستثناءات أو فحص الأسرار الأكثر صرامة الذي ضُبط في أثناء ذلك على التغييرات
المنتظرة أيضًا.

ما لا يرفعه الوكيل أبدًا، ويُبلغ عنه بدلًا من ذلك:

- **الملفات التي يبدو أنها تحتوي على أسرار** (مفاتيح، أو رموز مميزة، أو كلمات مرور في ملفات الإعدادات). انقل السر إلى خارج
  المجلد أو استثنِ الملف؛ فلا يغادر الحاسوبَ شيء منه.
- **العناصر النائبة السحابية** (على Windows، ملفات OneDrive وDropbox المتاحة عبر الإنترنت فقط)، كي لا تنزّلها المزامنة.
- **الملفات المقفلة** (المفتوحة حصريًا في برنامج آخر)؛ وتُلتقط في المزامنة التالية.
- **الملفات التي تتجاوز حد الحجم**، والملفات ذات الأسماء التي لا يستطيع الخادم تخزينها (مثل اسمين لا يختلفان إلا في تسوية
  Unicode).

## التشغيل في الخلفية {#background}

لا يستمر `run` في العمل إلا ما دامت نافذة الأوامر التي شُغّل فيها مفتوحة. وللمزامنة دون نافذة أوامر، اجعل الوكيل يبدأ في الخلفية
في كل مرة تسجّل فيها الدخول إلى نظام التشغيل:

```bash
contextindex-agent autostart install --start   # يُعدّ بدء التشغيل في الخلفية ويشغّل الوكيل الآن
contextindex-agent autostart status            # هل هو مثبّت؟ هل يعمل؟ وأي ملف تنفيذي يشغّل؟
contextindex-agent autostart uninstall         # يوقف الوكيل ويزيل بدء التشغيل في الخلفية
```

| | بدء التشغيل في الخلفية |
|---|---|
| Windows | مهمة مجدولة باسم `ContextIndex Agent (<your user SID>)` تبدأ عند تسجيل الدخول دون نافذة (يُعدّها مثبّت Windows) |
| macOS | عنصر LaunchAgent في `~/Library/LaunchAgents/local.contextindex.agent.plist` |
| Linux | وحدة مستخدم systemd في `~/.config/systemd/user/contextindex-agent.service` |

يشغّل الوكيل العامل في الخلفية الأمر `contextindex-agent run --background`: فلا يكتب إلا في سجله، ويعمل بأولوية منخفضة، ولا ينتهي
من تلقاء نفسه أبدًا. وقبل ربط الحاسوب ينتظر التسجيل؛ وبعد أن يرفض الخادم الجهاز ينتظر تسجيلًا جديدًا. ولا يعمل إلا وكيل واحد لكل
مستخدم نظام تشغيل، لذا ينتهي `run` في نافذة الأوامر فورًا ما دام الوكيل يعمل في الخلفية. ثبّت بدء التشغيل في الخلفية من الموقع
النهائي للملف التنفيذي: فهو يشغّل ذلك الملف بعينه. وعلى Linux تعمل وحدة المستخدم ما دمت مسجَّل الدخول؛ ويُبقيها
`loginctl enable-linger` عاملة دون جلسة.

ويمكن للمسؤولين إعداده لجميع مستخدمي الحاسوب باستخدام `--all-users` (في موجّه أوامر بصلاحيات مرتفعة أو مع `sudo`): مهمة مجدولة
لمجموعة «المستخدمون»، وعنصر LaunchAgent في `/Library/LaunchAgents`، ووحدة في `/etc/systemd/user`. ويبدأ عند تسجيل الدخول التالي
لكل مستخدم، باسم ذلك المستخدم.

## أيقونة شريط النظام {#tray-icon}

على سطح المكتب يعرض الوكيل العامل في الخلفية أيقونة في منطقة الإعلامات في Windows، أو في شريط القوائم في macOS، أو في لوحة Linux.
تعرض قائمتها الخادم، والحساب، وعدد المجلدات المتزامنة، والتغييرات المنتظرة، وآخر مزامنة، وتتيح **ربط هذا الحاسوب…**
([الموافقة في المتصفح](#enroll-browser) عندما يكون عنوان الخادم مضبوطًا)، و**إيقاف المزامنة مؤقتًا**، و**استئناف المزامنة**، و**فتح لوحة
التحكم**، و**إخفاء هذه الأيقونة** (حتى تسجيل الدخول التالي). وتتبع نصوصها لغة العرض في الحاسوب.

```bash
contextindex-agent tray   # يعرض الأيقونة الآن
```

- يبدأ `run --background` عرض الأيقونة عند وجود سطح مكتب. أما الخوادم وجلسات SSH فتعمل كما كانت، من دون أيقونة.
- لإيقافها اضبط متغير البيئة `CONTEXTINDEX_AGENT_TRAY` على `0`.
- الأيقونة عملية مستقلة: تقرأ حالة الوكيل وتكتبها كما تفعل الأوامر، ولا يوقف أي خلل في سطح المكتب المزامنة أبدًا.

## إعداد أدوات الذكاء الاصطناعي {#ai-tools}

يستطيع الوكيل إضافة خادم `MCP` الخاص بـ `ContextIndex` في شركتك إلى أدوات الذكاء الاصطناعي على حاسوبك، لتبحث في معرفة الخادم
بحسابك. ولا يغيّر شيئًا حتى تنفّذ `tools setup`:

```bash
contextindex-agent tools list                    # الأدوات التي عُثر عليها، وهل فيها الإدخال
contextindex-agent tools setup all --dry-run     # يعرض الملفات التي ستتغير دون كتابة أي شيء
contextindex-agent tools setup all               # كل أداة عُثر عليها؛ أو أداة واحدة: claude أو vscode أو cursor
contextindex-agent tools remove all              # يزيل الإدخال من جديد
```

| الأداة | الملف |
|---|---|
| Claude Code | `~/.claude.json` (عند ضبط `CLAUDE_CONFIG_DIR`: الملف `.claude.json` في ذلك المجلد) |
| VS Code (ملف التعريف الافتراضي) | Windows `%APPDATA%\Code\User\mcp.json`, macOS `~/Library/Application Support/Code/User/mcp.json`, Linux `~/.config/Code/User/mcp.json` |
| Cursor | `~/.cursor/mcp.json` |

لا يُضاف أو يُغيَّر أو يُزال إلا الإدخال المسمى `contextindex`؛ وتبقى الخوادم والإعدادات الأخرى، ويُحتفظ بالملف السابق بجانبه
باسم `<file>.contextindex-backup-<time>`. أما الملف الذي ليس بصيغة `JSON` خالصة (ويشمل ذلك الملفات التي تحوي تعليقات) فيُترك
دون تعديل؛ أضف الخادم يدويًا في هذه الحالة ([ربط وكيل برمجة](../mcp/connect-a-client)). ويُترك الخادم المسمى `contextindex` الذي يشير
إلى عنوان آخر كما هو ما لم تُضف `--replace`.

لا تحصل الأدوات على رمز الجهاز الخاص بالوكيل، فهو للمزامنة فقط، بل تسجّل دخولها بنفسها. ودون `--auth` يسأل الوكيل الخادم:
`OAuth` عندما يُسمح للتطبيقات بتسجيل نفسها (أو مع `--client-id`)، وإلا مفتاح `API`.

- **`OAuth`** (`--auth oauth`): لا يحتوي الإدخال إلا على العنوان. تفتح الأداة المتصفح عند اتصالها أول مرة (في `Claude Code`:
  `/mcp`)، وتسمح أنت بالوصول للقراءة. يجب أن يسمح الخادم للتطبيقات بتسجيل نفسها
  (`ContextIndex:RemoteMcp:AllowDynamicClientRegistration`)، أو أن يسجّل المسؤول عميلًا فتمرر معرّفه عبر `--client-id`.
- **مفتاح `API`** (`--auth api-key`): لا يُكتب أي مفتاح في الملف. أنشئ مفتاحًا بصلاحية <span class="ci-ui" data-key="ApiKeyAccessRead">قراءة فقط</span> ضمن
  <span class="ci-ui" data-key="NavDevelopers">المطورون</span> ← <span class="ci-ui" data-key="NavApiAccess">الوصول عبر API</span>. يطلبه `VS Code` مرة واحدة ويحفظه في مخزن الأسرار لديه. أما `Claude Code`
  و`Cursor` فيقرآنه من متغير البيئة `CONTEXTINDEX_API_KEY` لمستخدمك: اضبطه ثم أعد تشغيل الأداة.

المسؤولون الذين يسجّلون عميلًا واحدًا للأدوات الثلاث ضمن [<span class="ci-ui" data-key="OAuthClients">عملاء OAuth</span>](../administration/oauth-clients)
يُدخلون عناوين إعادة التوجيه هذه: `http://localhost/callback` و`http://127.0.0.1/` و`https://vscode.dev/redirect`
و`http://localhost:8787/callback`.

لا يمس الأمر `logout` هذه الملفات؛ استخدم `tools remove`.

## إزالة مجلد أو الحاسوب {#remove}

```bash
contextindex-agent remove ~/src/my-app                        # يوقف المزامنة؛ تُحفظ النسخة على الخادم وتظل قابلة للبحث
contextindex-agent remove ~/src/my-app --delete-server-copy   # يحذف أيضًا النسخة على الخادم ومشروعها الشخصي
contextindex-agent logout                                     # يلغي هذا الجهاز ويحذف الرمز المميز والحالة المحلية
```

يوقف `logout` أولًا الوكيل إن كان يعمل؛ ويبقى بدء التشغيل في الخلفية مُعدًّا وينتظر تسجيلًا جديدًا.

لإلغاء الجهاز في لوحة المعلومات الأثرُ نفسه الذي يحدثه `logout` على الخادم: إذ يتوقف الوكيل مع طلبه التالي.

## الإعدادات والخوادم الوكيلة والشهادات {#settings}

يعرض `contextindex-agent configure` الإعدادات السارية ومصدر كل منها. ويستخدم الوكيل الخادم الوكيل للنظام (على Windows إعدادات
WinHTTP وPAC، وفي الأنظمة الأخرى `HTTPS_PROXY` و`NO_PROXY`) مع بيانات اعتماد المستخدم المسجَّل دخوله. وإذا كان الخادم الوكيل يفحص
TLS، أو كان الخادم يستخدم شهادة صادرة عن جهة إصدار شهادات خاصة، فأضف شهادة الجذر تلك:

```bash
contextindex-agent configure --proxy http://proxy.example.org:8080
contextindex-agent configure --extra-root-certificate /path/to/company-root-ca.pem
```

تأتي الإعدادات من المصادر التالية، الأعلى أولويةً أولًا: سياسة Windows في مؤسستك (نهج المجموعة أو Intune) وإعدادات حاسوب مقفلة،
وخيارات سطر الأوامر، ومتغيرات البيئة `CONTEXTINDEX_AGENT_*`، وإعدادات المستخدم، وإعدادات الحاسوب، وقيم مثبّت Windows. مواقع
الملفات:

| | Windows | macOS | Linux |
|---|---|---|---|
| إعدادات الحاسوب | `%ProgramData%\ContextIndex Agent\agent.json` | `/Library/Application Support/ContextIndex Agent/agent.json` | `/etc/contextindex-agent/agent.json` |
| إعدادات المستخدم | `%APPDATA%\ContextIndex Agent\agent.json` | `~/Library/Application Support/ContextIndex Agent/agent.json` | `~/.config/contextindex-agent/agent.json` |
| الحالة والرمز المميز للجهاز | `%LOCALAPPDATA%\ContextIndex Agent` | `~/Library/Application Support/ContextIndex Agent` | `~/.local/state/contextindex-agent` |
| السجلات | `%LOCALAPPDATA%\ContextIndex Agent\logs` | `~/Library/Logs/ContextIndex Agent` | `~/.local/state/contextindex-agent/logs` |

تحتفظ الحالة بمسارات الملفات المتزامنة وأحجامها وأوقاتها وتجزئاتها، ولا تحتفظ أبدًا بمحتواها.

## التحديث وإلغاء التثبيت {#update}

للتحديث، ثبّت حزمة مثبّت Windows الأحدث، أو استبدل الملف التنفيذي بالملف الموجود في أرشيف أحدث (وإذا كان الوكيل يعمل في الخلفية،
فشغّل `contextindex-agent autostart uninstall` قبل ذلك، و`autostart install --start` بعده)؛ ويبقى التسجيل والمجلدات كما هي.
وعندما يتطلب الخادم وكيلًا أحدث، يُبلغ الوكيل بذلك ويوقف المزامنة إلى أن يُحدَّث.

ولإلغاء تثبيت حزمة مثبّت Windows، أزل **ContextIndex Agent** من **الإعدادات ← التطبيقات**: فهذا يزيل بدء التشغيل في الخلفية، ويلغي
ربط هذا الجهاز، ويزيل البرنامج. وفي غير ذلك، شغّل `contextindex-agent autostart uninstall` و`contextindex-agent logout`، ثم احذف
الملف التنفيذي والمجلدات المذكورة في الجدول أعلاه.

## استكشاف الأخطاء وإصلاحها {#troubleshooting}

ينتهي كل أمر برمز خروج: `0` اكتمل، و`1` اكتمل بنتيجة سلبية (مثل تعذّر مزامنة مجلد بالكامل)، و`2` استخدام خاطئ أو رفض، و`3`
تعذّر الوصول إلى الخادم، و`4` رفض الخادم الجهاز.

| الرسالة أو العَرَض | ما العمل |
|---|---|
| *لا يتصل الوكيل إلا عبر HTTPS* | استخدم عنوان `https://` للخادم. لا يعمل HTTP غير المشفّر إلا مع خادم على الحاسوب نفسه. |
| *رمز التسجيل غير صالح أو منتهي الصلاحية أو مستخدَم سابقًا* | أنشئ رمزًا جديدًا في لوحة المعلومات؛ فالرمز يعمل مرة واحدة ولحسابك وحده. |
| *لديه بالفعل 5 أجهزة مرتبطة* | ألغِ جهازًا لم تعد تستخدمه ضمن <span class="ci-ui" data-key="AgentDevicesTitle">أجهزتي</span>، ثم سجّل مجددًا. |
| *وكيل العميل متوقف* أو رمز الخروج `4` فورًا | أوقف المسؤول وكيل العميل، أو لا يسمح لحسابك باستخدامه. راجع المسؤول. |
| رمز الخروج `4` من `run` أو `sync` لاحقًا | أُلغي الجهاز (في لوحة المعلومات، أو من أحد المسؤولين، أو بسبب اكتشاف رمز مميز منسوخ)، أو عُطّل حسابك. سجّل مجددًا برمز جديد. |
| رمز الخروج `3`، *تعذّر الوصول إلى الخادم* | تحقّق من العنوان والشبكة وإعدادات الخادم الوكيل (أعلاه). يحتفظ `run` بتغييراتك ويعيد المحاولة تلقائيًا. |
| أخطاء TLS أو الشهادات | يفحص خادم وكيل اتصالات TLS، أو يستخدم الخادم جهة إصدار شهادات خاصة: أضف شهادة الجذر لتلك الجهة باستخدام `configure --extra-root-certificate`. |
| *تجاوز الحصة* في `status` | امتلأت مساحة التخزين المخصصة لك على الخادم. أزل المجلدات التي لم تعد تحتاج إليها باستخدام `--delete-server-copy`، أو اطلب حصة أكبر. |
| لا يظهر ملف في البحث | شغّل `contextindex-agent status`: فهو يسرد الملفات المتخطّاة مع السبب (سر، أو عنصر نائب، أو ملف مقفل، أو ملف كبير جدًا، أو ملف مستثنى) وحالة آخر عملية فهرسة. |
| macOS: *تعذّر على Apple التحقق من "contextindex-agent"* | أزل علامة الحجر (راجع [التثبيت](#install)). وقد تحتاج المجلدات في «المستندات» أو «سطح المكتب» أو «التنزيلات» إلى منح نافذة الأوامر إذنًا في **إعدادات النظام ← الخصوصية والأمان**. |
| *يعمل الوكيل بالفعل لمستخدم نظام التشغيل هذا* | الوكيل العامل في الخلفية (أو `run` في نافذة أوامر أخرى) قيد التشغيل؛ ويعرضه `contextindex-agent autostart status`. أوقفه باستخدام `autostart uninstall` قبل أن تشغّل `run` في نافذة أوامر. |
| لا يزامن الوكيل العامل في الخلفية | يبيّن `contextindex-agent autostart status` ما إذا كان مثبّتًا وقيد التشغيل؛ ويذكر سجله (أدناه) سبب انتظاره (الحاسوب غير مربوط، أو رُفض الجهاز، أو تعذّر الوصول إلى الخادم). |
| Linux: يفشل `autostart install` مع *Failed to connect to bus* | لا توجد جلسة مستخدم systemd (مثلًا عبر SSH دون جلسة تسجيل دخول): سجّل الدخول من سطح المكتب، أو شغّل `loginctl enable-linger` وأعد المحاولة. |
| Linux: لا يلتقط `run` التغييرات إلا كل بضع دقائق | بلغ مراقب الملفات حده الأقصى (`fs.inotify.max_user_watches`)، فلجأ الوكيل إلى إعادة الفحص؛ ارفع الحد أو شغّل `sync` بعد التغييرات. |

يكتب الوكيل ملف سجل واحدًا في اليوم (`agent-YYYYMMDD.log`، ويُحتفظ به 7 أيام، ومجلده مذكور في الجدول أعلاه). ولا يحتوي السجل أبدًا
على محتوى الملفات أو الرمز المميز للجهاز.

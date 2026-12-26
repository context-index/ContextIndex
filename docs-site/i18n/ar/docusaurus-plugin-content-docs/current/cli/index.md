---
title: "مرجع CLI"
description: "الأمر contextindex: مصدره، وكيفية عثوره على دليل البيانات وقاعدة البيانات، وخياراته ومخرجاته ورموز خروجه."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

`contextindex` هو أداة سطر الأوامر في ContextIndex. وكل ما يستطيع المسؤول أو المستخدم فعله في واجهة الويب يمكن فعله به أيضًا: المشاريع ومجلداتها، وتشغيلات الفهرسة، والبحث وطرق عرض المعرفة، والمستخدمون والأذونات ومفاتيح API، ونماذج التضمين والمحادثة مع عتادها، والمراقبة، والسجلات، وسجل التدقيق، والإعدادات، والإشعارات، والتحديثات، والمكوّنات الإضافية. ويشغّل أيضًا خادم MCP المحلي لوكلاء البرمجة، وينشئ المسؤول الأول، ويسترد الحسابات، ويطبّق عمليات ترحيل قواعد البيانات، وينشئ نسخًا احتياطية متحقَّقًا منها.

يعمل في وضعين:

- **الوضع المحلي** (الافتراضي): داخل العملية، **مباشرةً على دليل البيانات وقاعدة البيانات**. لا يحتاج إلى خادم ولا إلى مفتاح API ولا إلى تسجيل الدخول: كل من يستطيع تشغيله مع الوصول إلى دليل البيانات يتصرف بصفة مسؤول محلي. ويرى تطبيق الويب الذي يعمل في الوقت نفسه على دليل البيانات نفسه التغييرات (راجع [التشغيل إلى جانب تطبيق الويب](#running-next-to-the-web-app)).
- **الوضع البعيد**: مع `--server <url>` (أو `CONTEXTINDEX_SERVER`) يستدعي الأمر HTTP API لخادم قيد التشغيل باستخدام مفتاح API ([الوضع البعيد](./remote-mode.md)). ولا تعمل إلا بهذه الطريقة الأوامرُ التي تغيّر ما يحتفظ به الخادم قيد التشغيل في ذاكرته (الأجهزة، والنماذج المحمَّلة، وتشغيلات الفهرسة، والسجلات، وسياسة تسجيل الدخول، وقنوات الإشعارات، والمراقبة).

يسرد [مرجع الأوامر](./reference.mdx)، المولَّد من الأداة نفسها، كل أمر مع خياراته ووضعه ونقطة نهايته وإدخالات سجل التدقيق الخاصة به.

## الأوامر {#commands}

الأوامر بالصيغة `contextindex <noun> <verb> [arguments] [options]`. المجموعات (كل الأوامر في [مرجع الأوامر](./reference.mdx)):

| المجموعة | ما تغطيه | الوضع | الصفحة |
|---|---|---|---|
| `mcp` | خادم MCP المحلي للقراءة فقط، ويعمل عبر stdin/stdout لوكلاء البرمجة | محلي | [contextindex mcp](./mcp.md) |
| `index`, `indexing status`, `runs …` | فهرسة المشاريع (داخل هذه العملية، أو بإضافة تشغيلات إلى قائمة الانتظار على الخادم)؛ وحالة التشغيل مع التقدّم المباشر، والسجل، والتشخيصات، والإلغاء، وإعادة المحاولة | كلاهما / بعيد | [contextindex index](./index-command.md) |
| `search`, `documents …`, `entities …`, `tables show`, `graph …`, `reports …` | البحث وطرق عرض المعرفة | كلاهما / بعيد | [contextindex search](./search.md) |
| `projects …` | إنشاء المشاريع وعرضها وتحديثها وتفعيلها وتعطيلها وإزالتها؛ والمجلدات، وقواعد الملفات، والروابط، وGit، والبنية، ونموذج التضمين، وقاعدة البيانات | كلاهما / بعيد | [contextindex projects](./projects.md) |
| `api-keys …` | إنشاء مفاتيح API (المستخدم والنطاقات ومدة الصلاحية) وسردها وإبطالها | كلاهما | [الوضع البعيد](./remote-mode.md#api-keys) |
| `users …`, `permissions …`, `sign-in …`, `oauth-clients …` | المستخدمون، وأذونات المشاريع، وسياسة تسجيل الدخول، وعملاء OAuth؛ و`setup-admin` و`reset-password` و`unlock` و`reset-sign-in-methods` | كلاهما / بعيد | [المستخدمون](./users.md) |
| `account …`, `alerts …` | إشعاراتك ولغتك واستخدامك؛ وجرس الإشعارات | بعيد | [مرجع الأوامر](./reference.mdx#account) |
| `models …`, `embedding …` | نماذج التضمين (الكتالوج وHugging Face)، وملفات التعريف، والعتاد (الأجهزة، والتثبيت على جهاز، وإلغاء التحميل عند الخمول، والتحميل وإلغاء التحميل)، وDirectML | كلاهما / بعيد | [contextindex models](./models.md) |
| `chat …` | المحادثات، ونماذج المحادثة (التنزيل، والتحميل، وإلغاء التحميل، والأجهزة، والإعدادات، والأسرار) | بعيد | [مرجع الأوامر](./reference.mdx#chat) |
| `monitoring …`, `logs …`, `observability …`, `audit …` | المراقبة، ومخزن السجلات، وتصدير القياس عن بُعد، وسجل التدقيق | بعيد (audit: كلاهما) | [مرجع الأوامر](./reference.mdx#monitoring) |
| `settings …`, `notifications …`, `updates …`, `usage-statistics …`, `database …`, `connectors …`, `storage …`, `source-policy …`, `support` | الإدارة | كلاهما / بعيد | [مرجع الأوامر](./reference.mdx#settings) |
| `plugins …` | حزم المكوّنات الإضافية، والاعتمادات، والتراخيص، ومفاتيح الناشرين | كلاهما / بعيد | [contextindex plugins](./plugins.md) |
| `token-analytics …`, `diagnostics`, `extensions …`, `top-bar …`, `ui-contributions …`, `cloud …` | تحليلات الرموز المميزة، والتشخيص، ونقاط التوسعة والتسريع، والشريط العلوي، وصفحات المكوّنات الإضافية وإجراءاتها، وContextIndex Cloud | انظر المرجع | [مرجع الأوامر](./reference.mdx#token-analytics) |
| `setup-token`, `migrate`, `backup`, `info`, `version`, `service …` | الإعداد، وعمليات ترحيل المخطط، والنسخ الاحتياطية، وتفاصيل التثبيت، والخدمة | محلي | [contextindex migrate](./migrate.md)، [backup](./backup.md)، [info](./info.md)، [service](./service.md) |
| `help`, `--help`, `-h` | طباعة نص الاستخدام | – | [أدناه](#usage-text) |

## من أين تحصل عليه {#where-to-get-it}

| طريقة التثبيت | CLI | طريقة تشغيله |
|---|---|---|
| أرشيف الإصدار (Windows وLinux وmacOS) | المجلد `cli/` داخل الأرشيف، بجوار `web/`. مستقل بذاته: لا يحتاج إلى تثبيت .NET. | `cli/contextindex` (Windows: `cli\contextindex.exe`) |
| أداة .NET (`win-x64` و`win-arm64` و`linux-x64` و`linux-arm64` و`osx-arm64`) | حزم `ContextIndex.Cli*.nupkg` الخاصة بالإصدار، وتُثبَّت باستخدام `dotnet tool install` ([أدناه](#net-tool)). تعتمد على إطار العمل: تحتاج إلى .NET 11 SDK. | `contextindex` (على `PATH` بعد التثبيت العام) |
| صورة Docker | مضمَّن في `/app/cli`، مع برنامج تغليف باسم `contextindex` على `PATH` في الحاوية | `docker compose exec contextindex contextindex <command>` |
| من الكود المصدري | المشروع `src/ContextIndex.Cli` (اسم التجميع `contextindex`) | `dotnet run --project src/ContextIndex.Cli -- <command>` |
| بناء ذاتي | `dotnet publish src/ContextIndex.Cli -c Release -o <dir>` (يعتمد على إطار العمل: يحتاج إلى بيئة تشغيل ASP.NET Core 11) | `<dir>/contextindex` |

### في صورة أداة .NET {#net-tool}

حيثما كان .NET 11 SDK مثبَّتًا (على أجهزة المطورين)، يمكنك تثبيت CLI بوصفه أداة .NET باسم الأمر `contextindex`. وهو البرنامج نفسه الموجود في `cli/` داخل الأرشيفات، لكنه يعتمد على إطار العمل: يعمل على بيئتي تشغيل .NET 11 وASP.NET Core 11 المضمَّنتين في SDK، ويستبدله `dotnet tool update`.

يتضمن كل إصدار ست حزم: `ContextIndex.Cli.<version>.nupkg` (الحزمة التي تحدد اسمها عند التثبيت)، وحزمة لكل منصة باسم `ContextIndex.Cli.<rid>.<version>.nupkg` لكل من `win-x64` و`win-arm64` و`linux-x64` و`linux-arm64` و`osx-arm64`، ولا تحتوي إلا على المكتبات الأصلية لتلك المنصة (ONNX Runtime وSQLite). يختار `dotnet tool install` الحزمة المناسبة، لذا نزّل الحزم الست كلها (أو الحزمة الأولى وحزمة منصتك على الأقل) في مجلد واحد، وتحقّق منها (`sha256sum -c SHA256SUMS.txt --ignore-missing` وتوقيع `SHA256SUMS.txt`،
[التحقق من تنزيل](../installation/verify-download.md#net-tool)).

| المهمة | الأمر |
|---|---|
| التثبيت | `dotnet tool install -g ContextIndex.Cli --version 0.9.0-beta.1 --source <folder>` (تحتاج الإصدارات الأولية إلى تحديد `--version` بدقة) |
| التحديث | `dotnet tool update -g ContextIndex.Cli --version 0.9.0-beta.2 --source <folder of the new release>` |
| الفحص | `contextindex --version` |
| إلغاء التثبيت | `dotnet tool uninstall -g ContextIndex.Cli` |

استخدم **`--source <folder>`**: فهو يثبّت من الحزم المنزَّلة فقط، ويعمل دون اتصال، ولا يمكنه جلب حزمة بالاسم نفسه من مصدر حزم آخر. يعمل `--add-source <folder>` أيضًا، لكنه يستعلم كذلك من مصادر الحزم المضبوطة، مثل nuget.org؛ وهذه الحزم غير منشورة هناك. يؤدي استخدام `--tool-path <dir>` بدلًا من `-g` إلى التثبيت في مجلد تختاره.

تستخدم الأداة دليل البيانات نفسه الذي يستخدمه مضيف الويب وCLI الموجود في الأرشيف (`--data` أو `ContextIndex__DataDirectory` أو الدليل الافتراضي للمنصة). احرص على أن تكون الأداة ومضيف الويب **بالإصدار نفسه**: فالأوامر العادية وخادم MCP الذي يعمل عبر stdio لا يرقّيان مخطط قاعدة بيانات موجودة مطلقًا، ويرفضان المخطط الأحدث ([قواعد المخطط](#schema-rules)، [الترقية](../installation/upgrading.md)). لا تتوفر حزمة أداة للمنصات الأخرى (مثل `osx-x64` أو Alpine/musl)؛ استخدم الأرشيفات أو ابنِ البرنامج من الكود المصدري.

:::tip[إضافته إلى PATH]

يشغّل وكلاء البرمجة `contextindex mcp` بأنفسهم. أعطهم المسار الكامل للملف التنفيذي، أو أضف مجلد `cli` في التثبيت إلى `PATH`، ليعمل الأمر `contextindex` وحده في كل بيئة أوامر. ويشرح [تثبيت CLI](./install.md) كيفية ذلك على Windows وLinux وmacOS وفي Docker، وما يجب فعله عندما يتعذر *التعرف على* الأمر.

:::

في صورة Docker، يشغّل برنامج التغليف `dotnet /app/cli/contextindex.dll` باستخدام بيئة الحاوية. دليل البيانات هناك هو `/data` (`ContextIndex__DataDirectory=/data`)، لذا يعمل الأمر داخل الحاوية على البيانات نفسها التي يستخدمها تطبيق الويب:

```bash
docker compose exec contextindex contextindex info
docker compose exec contextindex contextindex models download
```

## الاستخدام {#usage}

```text
contextindex <command> [arguments] [options]
```

### الوسيطات والخيارات {#arguments-and-options}

- يتكون الأمر من كلمة إلى ثلاث كلمات (`index`، `projects add`، `embedding hardware pin`)؛ ويُعتمد أطول أمر يطابق الكلمات الأولى. وكل كلمة لاحقة لا تبدأ بـ`--` هي وسيطة موضعية (مثل معرّفات المشاريع في `index`، أو كلمات استعلام `search`).
- يضبط `--name value` و`--name=value` خيارًا. ويعرف كل أمر أيّ خياراته **رايات** (بلا قيمة)، لذا لا تبتلع الراية الكلمة التالية أبدًا. ويُعدّ `--flag=value` خطأً (<span class="ci-msg">error: The option '--json' takes no value.</span>).
- يحتفظ الخيار المحدَّد مرتين بقيمته **الأخيرة**، باستثناء الخيارات الموسومة بأنها *قابلة للتكرار* في المرجع (مثل `--folder`).
- **الخيارات غير المعروفة أخطاء.** لا يقبل كل أمر إلا خياراته الخاصة إضافةً إلى الخيارات العامة. أي خيار آخر، وأي خيار بلا قيمة، يوقف الأمر قبل أن ينفّذ أي شيء، مع تعليمات الأمر ورمز الخروج `2`:
  <span class="ci-msg">error: Unknown option '--projct' for 'search'. Its options: --project, --mode, --limit, ….</span>،
  <span class="ci-msg">error: Unknown option '--full': 'mcp' has no options.</span> أو
  <span class="ci-msg">error: The option '--project' needs a value.</span>
- يطبع `contextindex <command> --help` طريقة استخدام الأمر ووضعه ونقطة نهايته وإدخالات سجل التدقيق الخاصة به وخياراته (رمز الخروج `0`)؛ ويشغّل `contextindex <noun>` وحده الأمر `<noun> list` حيثما وُجد (`projects` و`models` و`plugins`)، وإلا فيسرد أوامر تلك المجموعة.
- يمكن وضع الخيارات في أي موضع بعد الأمر؛ ويمكن وضع `--data` و`--server` و`--api-key-file` قبله أيضًا.
- تطلب الأوامر الهدّامة التأكيد قبل التنفيذ، مثل مربعات حوار التأكيد في واجهة الويب. ومن دون طرفية (البرامج النصية، أو الإدخال المعاد توجيهه) تحتاج إلى `--yes`؛ أما التأكيدات المكتوبة في الواجهة (معرّف مشروع، أو `DELETE`، أو `CHANGE ALL`، أو معرّف مكوّن إضافي) فتُكتب عند المطالبة أو تُعطى عبر `--yes`.

:::warning[إحاطة المسارات والاستعلامات بعلامات اقتباس]

أحط القيم التي تحتوي على مسافات أو فواصل منقوطة أو محارف خاصة ببيئة الأوامر بعلامات اقتباس، مثل `--folder "docs=C:\My docs;kind=documentation"`. في PowerShell وbash، تنهي `;` غير المحاطة بعلامات اقتباس الأمر.

:::

### الخيارات العامة {#global-option}

| الخيار | التأثير |
|---|---|
| `--data <dir>` | الوضع المحلي: دليل البيانات لهذا الاستدعاء. يتجاوز `ContextIndex__DataDirectory` و`CONTEXTINDEX_DATA`. |
| `--server <url>` | الوضع البعيد: عنوان الخادم (الافتراضي `CONTEXTINDEX_SERVER`). لا يُستخدم مع `--data`. |
| `--api-key-file <file>` | الوضع البعيد: ملف يحتوي على مفتاح API (الافتراضي `CONTEXTINDEX_API_KEY`). لا يُمرَّر المفتاح نفسه خيارًا في سطر الأوامر أبدًا. |
| `--json` | طباعة النتيجة بصيغة JSON (وفي الوضع البعيد، JSON كما يعيده API). يتوفر في كل أوامر القراءة. |
| `--yes` | تأكيد إجراء هدّام دون سؤال (للبرامج النصية). |
| `--help` | عرض تعليمات الأمر. |

### نص الاستخدام {#usage-text}

تطبع الأوامر `contextindex help` و`contextindex --help` و`contextindex -h` نص الاستخدام، وتنتهي برمز الخروج `0`؛ ويطبعه `contextindex` بلا أمر أيضًا، لكنه ينتهي برمز الخروج `1`. ويسرد النص كل أمر مع وضعه (`L` محلي، و`R` بعيد، و`LR` كلاهما) وملخصه، مولَّدًا من التعريفات نفسها التي يُولَّد منها [مرجع الأوامر](./reference.mdx). يطبع الأمر غير المعروف
<span class="ci-msg">error: Unknown command '&lt;command&gt;'.</span> متبوعًا بنص الاستخدام، مع رمز الخروج `2`.

```text
ContextIndex command-line tool

Usage: contextindex <command> [arguments] [options]

Commands (contextindex <command> --help shows the options of a command; L = local, R = remote mode):

  mcp                                          L   Run the local read-only MCP server on stdio (for coding agents).

  index [project ...]                          LR  Index projects: in this process (local), or queue runs on the server (remote; --wait follows them).

  search <query>                               LR  Search the index (hybrid, keyword or semantic).
  …
```

## إعدادات التكوين {#configuration}

يقرأ CLI إعداداته من **متغيرات البيئة** و`--data` فقط. وهو **لا** يقرأ `appsettings.json` (لا ملفه الخاص ولا ملف تطبيق الويب)، ولا يقبل تجاوزات بصيغة `--Section:Key=value`. ويجب تكرار الإعدادات التي وضعها المسؤول في `appsettings.json` لتطبيق الويب في صورة متغيرات بيئة لـCLI، وإلا فسيستخدم CLI قيمه الافتراضية.

تستخدم متغيرات البيئة صيغة .NET المعتادة: يمثّل `ContextIndex__Database__Provider` المفتاح `ContextIndex:Database:Provider`. يمكنك ضبط كل مفتاح في [مرجع الإعدادات](../administration/configuration-reference.mdx) بهذه الطريقة. وفيما يلي أهمها بالنسبة إلى CLI:

| المتغير | استخدامه |
|---|---|
| `ContextIndex__DataDirectory` | دليل البيانات (يتجاوزه `--data`). تُستبدَل `%VARIABLES%` فيه بقيمها. |
| `CONTEXTINDEX_DATA` | دليل البيانات عندما لا يكون `--data` ولا `ContextIndex__DataDirectory` مضبوطًا. |
| `ContextIndex__Database__Provider` | `Sqlite` أو `PostgreSql`. يؤدي ضبطه (أو ضبط سلسلة اتصال) إلى اعتبار قاعدة البيانات «محدَّدة عبر الإعدادات». |
| `ContextIndex__Database__ConnectionString` | قاعدة بيانات الإدارة. مطلوب لـ`PostgreSql`؛ ومن دونه يتوقف CLI مع الرسالة <span class="ci-msg">A connection string is required for PostgreSQL (ContextIndex__Database__ConnectionString).</span> |
| `ContextIndex__Database__Migrations__BackupDirectory` | موضع حفظ نسخ `backup` الاحتياطية والنسخ الاحتياطية التي ينشئها `migrate` قبل الترقية (الافتراضي `<data>/backups`). |
| `ContextIndex__Database__Migrations__LockTimeoutSeconds` | مدة انتظار `migrate` لعملية أخرى تغيّر المخطط (الافتراضي `120`). |
| `ContextIndex__DataProtection__CertificatePath`, `ContextIndex__DataProtection__CertificatePassword` | شهادة PFX التي تشفّر حلقة المفاتيح عند تخزينها. يجب أن تكون الشهادة نفسها التي يستخدمها تطبيق الويب. |
| `ContextIndex__Plugins__Enabled` | تحميل المكوّنات الإضافية، وهو مفعَّل افتراضيًا؛ ويُرفض `plugins install` ما دامت قيمته `false`. |
| `ContextIndex__AllowedSourceRoots__0`, `__1`, … | جذور المصادر المسموح بها التي يتحقّق `projects add` من المجلدات بمقارنتها بها. |
| `ContextIndex__Models__DownloadBaseUrl` | مرآة لتنزيلات `models download`. |
| `CONTEXTINDEX_ADMIN_PASSWORD` | كلمة المرور لـ`setup-admin` و`reset-password`، دون مطالبة بإدخالها. |
| `CONTEXTINDEX_USER_PASSWORD` | كلمة مرور `users create`، دون مطالبة بإدخالها. |
| `CONTEXTINDEX_SECRET` | قيمة `sign-in secret-set` و`chat secrets set` و`notifications set --smtp-password`، دون مطالبة بإدخالها. |
| `CONTEXTINDEX_DB_CONNECTION_STRING` | سلسلة الاتصال للأمرين `database test` و`database select` مع `--connection-string`. |
| `CONTEXTINDEX_DB_PASSWORD`, `CONTEXTINDEX_DB_RUNTIME_PASSWORD` | كلمات المرور للأمر `connectors save`، كي لا تكون في ملف الموصل. |
| `CONTEXTINDEX_SERVER`, `CONTEXTINDEX_API_KEY` | الوضع البعيد: الخادم ومفتاح API ([الوضع البعيد](./remote-mode.md)). |
| `Logging__LogLevel__ContextIndex` | إخراج مزيد من السجلات، مثل `Information` أو `Debug` (الافتراضي: التحذيرات والأخطاء فقط). |

### دليل البيانات {#the-data-directory}

يُختار بهذا الترتيب:

1. `--data <dir>`؛
2. `ContextIndex__DataDirectory`؛
3. `CONTEXTINDEX_DATA`؛
4. الدليل الافتراضي للمنصة: في Windows `%LOCALAPPDATA%\ContextIndex`، وفي macOS `~/Library/Application Support/ContextIndex`، وفي Linux
   `$XDG_DATA_HOME/contextindex`، وإلا فـ`~/.local/share/contextindex`.

يعتمد الدليل الافتراضي على **المستخدم** الذي يشغّل الأمر. عندما يعمل تطبيق الويب خدمةً بحساب آخر، أو بدليل بيانات محدَّد في إعداداته، حدّد لـCLI الدليل نفسه باستخدام `--data` أو `ContextIndex__DataDirectory`. راجع
[دليل البيانات](../administration/data-directory.md) لمعرفة محتويات المجلد.

يكتب كل أمر محلي الدليل الذي يستخدمه في مجرى الخطأ القياسي (`Local mode, data directory: …`). وتبحث CLI أيضًا عن خدمة ContextIndex على هذا
الحاسوب (خدمة Windows أو وحدة systemd أو خدمة launchd). وعندما تستخدم الخدمة دليلًا آخر:

- الأمر الذي يغيّر البيانات من دون `--data` أو `ContextIndex__DataDirectory` أو `CONTEXTINDEX_DATA` **لا يُنفَّذ** (رمز الخروج `2`)؛
- الأمر الذي يقرأ فقط، وكل أمر بدليل اخترته أنت، يُنفَّذ مع `warning:` تفيد بأن الخدمة لا ترى ذلك الدليل.

لا يتحوّل الدليل الافتراضي إلى دليل الخدمة، لأن حلقة المفاتيح وأذونات الملفات فيه تخص حساب الخدمة. للوصول إلى التثبيت قيد التشغيل، استخدم
[الوضع البعيد](./remote-mode.md).

### قاعدة البيانات {#the-database}

يستخدم CLI قاعدة البيانات نفسها التي يستخدمها تطبيق الويب، وتُختار بهذا الترتيب:

1. **الإعدادات**: عند ضبط `ContextIndex__Database__Provider` و/أو `ContextIndex__Database__ConnectionString`؛
2. **`database.json`** في دليل البيانات: الاختيار المحفوظ أثناء إعداد التشغيل الأول أو ضمن *الإدارة ← قاعدة البيانات*. وتُشفَّر سلسلة الاتصال فيه باستخدام حلقة المفاتيح في `<data>/keys`؛
3. **الافتراضي**: SQLite في `<data>/contextindex.db`.

يعرض `contextindex info` أيًّا من هذه المصادر الثلاثة هو المستخدَم (`databaseSource`: `configuration` أو `database.json` أو `default`).

:::warning[الحساب نفسه والمفاتيح نفسها]

يفك CLI تشفير `database.json` باستخدام حلقة مفاتيح التثبيت. في Windows، تُحمى المفاتيح باستخدام DPAPI لحساب **المستخدم** الذي أنشأها (ما لم تُضبط شهادة): شغّل CLI بحساب خدمة تطبيق الويب، وإلا فلن يمكن قراءة حلقة المفاتيح. في Linux وmacOS، اضبط `ContextIndex__DataProtection__CertificatePath` بالقيمة نفسها المستخدَمة لتطبيق الويب.

:::

### قواعد المخطط {#schema-rules}

يمكن لمعظم الأوامر **إنشاء** قاعدة بيانات جديدة فارغة، لكنها لا **ترقّي** قاعدة بيانات موجودة مطلقًا. إذا كانت قاعدة البيانات قد كُتبت بإصدار أقدم، فإنها تتوقف مع الرسالة <span class="ci-msg">The database schema is older than this ContextIndex version (&lt;version&gt;; pending
migrations: &lt;list&gt;). Ordinary commands never upgrade an existing database: run 'contextindex migrate' (or start the web host)
first.</span> ترفض جميع الأوامر قاعدة بيانات من إصدار **أحدث**. وحده `migrate` (وتطبيق الويب) يجري الترقية؛ ويعمل `migrate status` و`backup` على قواعد البيانات القديمة والجديدة والتي لم تُهيَّأ بعد. لا ينشئ `mcp` قاعدة بيانات ولا يغيّرها مطلقًا. التفاصيل في [contextindex migrate](./migrate.md).

## المخرجات {#output}

- تُرسَل النتائج إلى **المخرج القياسي**: نص عادي (جداول وأسطر بصيغة `name: value`)، أو JSON مع `--json` (في كل أوامر القراءة؛ وفي الوضع البعيد، JSON كما يعيده API). ويطبع `info` دائمًا بصيغة JSON.
- تُرسَل **التحذيرات** (الأسطر التي تبدأ بـ`warning: `)، و**الأخطاء** (`error: `)، والملاحظات (`note: `)، والتقدّم، ومطالبات الإدخال، وجميع السجلات إلى **مخرج الأخطاء القياسي**. لذا لا تلتقط إعادة توجيه المخرج القياسي إلا النتائج؛ ولا يطبع `api-keys create` عليه إلا السر.
- مستوى السجل: التحذيرات والأخطاء افتراضيًا. لمزيد من التفاصيل: `Logging__LogLevel__ContextIndex=Information`.
- النصوص باللغة الإنجليزية؛ لا يستخدم CLI لغات واجهة المستخدم.

## رموز الخروج {#exit-codes}

| الرمز | المعنى |
|---|---|
| `0` | نجاح. كذلك: `help` و`--help` و`-h`؛ بحث بلا نتائج؛ `index` عندما ينتهي كل مشروع بالحالة *ناجح* أو *مكتمل مع أخطاء*. |
| `1` | لم يُحدَّد أمر (يُطبع نص الاستخدام). `index`: فشل مشروع واحد على الأقل أو أُلغي أو كانت عملية أخرى تفهرسه. `runs show --watch`: لم ينجح التشغيل. `models verify`: ملف مفقود أو قيمة المجموع الاختباري له غير صحيحة. `models delete`: النموذج غير مثبّت. `migrate`: تعذّر فحص قاعدة بيانات أحد المشاريع أو ترقيتها. كانت الإجابة عن طلب التأكيد بالرفض. |
| `2` | تعذّر تنفيذ الأمر؛ يوضّح سطر `error: …` السبب (أمر غير معروف، أو خيار غير معروف أو خيار بلا قيمة، أو وسيطة مفقودة، أو خطأ في التحقق من الصحة، أو عنصر غير موجود، أو تعارض، أو رفض الترحيل، أو فشل النسخ الاحتياطي، أو خطأ آخر في قاعدة البيانات، أو غياب `--yes` عند عدم وجود طرفية، …). `migrate status`: قاعدة البيانات من إصدار أحدث. |
| `3` | **تعذّر الوصول إلى خادم** أو لم يستجب في الوقت المحدد: خادم قاعدة بيانات PostgreSQL، أو مضيف تنزيل النماذج، أو خادم ContextIndex في الوضع البعيد (وكذلك استجاباته `5xx` و`429`). يحدّد سطر `error:` ما تعذّر الوصول إليه وما يجب فحصه، مثل <span class="ci-msg">error: Cannot reach the database server: …. Check that the server is running and reachable and the connection settings (ContextIndex__Database__ConnectionString, or database.json in the data directory), then try again.</span> قد تفيد إعادة المحاولة لاحقًا. |
| `4` | الوضع البعيد: رفض الخادم مفتاح API (`401`: مفتاح غير معروف أو منتهي الصلاحية أو مُبطَل، أو مالك معطَّل) أو رفض إذنه (`403`: مثل مفتاح لا يملك النطاق `write` أو `admin`). |
| `service status` | `3`: مثبّت لكنه لا يعمل؛ `4`: غير مثبّت (راجع [contextindex service](./service.md#exit-codes)). |

يمكن للبرامج النصية الاعتماد على `0` للدلالة على النجاح، وإعادة المحاولة عند `3`، وفحص المفتاح عند `4`، وقراءة المخرجات لأي رمز آخر.

## التشغيل إلى جانب تطبيق الويب {#running-next-to-the-web-app}

- تستخدم **الفهرسة** القفل نفسه الذي يستخدمه تطبيق الويب لكل مشروع (ملف في `<data>/locks`)، ولذلك لا تفهرس عمليتان المشروع نفسه في وقت واحد. يتخطّى `contextindex index` أي مشروع يفهرسه تطبيق الويب ويُظهر رسالة بذلك؛ أما `contextindex index --server …` فيضيف التشغيل إلى قائمة الانتظار على الخادم بدلًا من ذلك.
- **يُبلَّغ** تطبيق الويب الذي يعمل على دليل البيانات نفسه بتغييرات **المشاريع والإعدادات** في الوضع المحلي: يكتب CLI ملفًا صغيرًا في `<data>/signals`، فيقرؤه تطبيق الويب خلال ثانيتين ويتصرف كأن التغيير أُجري في واجهته (يحدّث مراقبي المجلدات، ويضيف تشغيلًا ناتجًا عن تغيير الإعدادات إلى قائمة الانتظار، ويلغي تشغيلات المشروع المحذوف، ويعيد تحميل إعدادات النظام). أما المستخدمون والأذونات ومفاتيح API فتُقرأ من قاعدة البيانات عند كل طلب (وتُخزَّن الأذونات مؤقتًا لنحو 20 ثانية).
- تظهر تغييرات CLI على **النماذج والمكوّنات الإضافية** في تطبيق الويب قيد التشغيل: يُستخدم النموذج الذي نزّلته في تشغيل الفهرسة التالي، وتظهر حزمة المكوّن الإضافي المثبّتة ضمن *الإدارة ← المكوّنات الإضافية* دون إعادة تشغيل.
- لا يمكن من عملية أخرى تغيير ما يحتفظ به الخادم قيد التشغيل **في ذاكرته** (أجهزة النماذج المحمَّلة، وبيئة تشغيل المحادثة، والفهرسة الجارية، ومخزن السجلات، وسياسة تسجيل الدخول، وقنوات الإشعارات، والمراقبة): فهذه الأوامر تعمل في الوضع البعيد فقط، وتنبّه إلى ذلك عند تشغيلها دون `--server`.
- تُنفَّذ **تغييرات المخطط** بالتتابع باستخدام قفل (SQLite: `<database file>.schema.lock`؛ PostgreSQL: قفل استشاري).
- مع **PostgreSQL**، لكل عملية CLI تجمّعات اتصال خاصة بها. اترك لها سعة كافية ضمن `max_connections` على الخادم.
- يُسجَّل كل تغيير في الوضع المحلي في سجل التدقيق، مع `cli:<operating-system user>` بوصفه جهة التنفيذ وعلى القناة `cli`؛ أما في الوضع البعيد فمالك مفتاح API هو جهة التنفيذ، على القناة `api`.

## صفحات ذات صلة {#related-pages}

- [تشغيل ContextIndex من Visual Studio](developer-guide/visual-studio#contextindexcli-and-the-mcp-stdio-server): تشغيل CLI من الحل.
- [ربط وكيل برمجة](../mcp/connect-a-client.md): إعدادات العملاء لـ `contextindex mcp`.
- [مرجع الإعدادات](../administration/configuration-reference.mdx).
- [الترقية](../installation/upgrading.md) و[النسخ الاحتياطي والاستعادة](../installation/backup-and-restore.md).

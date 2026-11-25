---
title: "مرجع CLI"
description: "الأمر contextindex: مصدره، وكيفية عثوره على دليل البيانات وقاعدة البيانات، وخياراته ومخرجاته ورموز خروجه."
---

`contextindex` هو أداة سطر الأوامر في ContextIndex. يشغّل خادم MCP المحلي لوكلاء البرمجة، ويفهرس المشاريع ويبحث فيها، وينشئ المسؤول الأول، ويسترد الحسابات، ويدير نماذج التضمين والمكوّنات الإضافية، ويطبّق عمليات ترحيل قواعد البيانات، وينشئ نسخًا احتياطية متحقَّقًا منها.

يعمل CLI **داخل العملية، مباشرةً على دليل البيانات وقاعدة البيانات**. ولا يتواصل مع تطبيق ويب قيد التشغيل عبر HTTP، ولا يحتاج إلى مفتاح API أو تسجيل الدخول: كل من يستطيع تشغيله مع الوصول إلى دليل البيانات يتصرف بصفة مسؤول محلي. ويرى تطبيق الويب الذي يعمل في الوقت نفسه على دليل البيانات نفسه التغييرات (المشاريع والنماذج والمكوّنات الإضافية)، ولا يفهرس الاثنان المشروع نفسه في آن واحد مطلقًا (راجع [التشغيل إلى جانب تطبيق الويب](#running-next-to-the-web-app)).

## الأوامر {#commands}

| الأمر | وظيفته | الصفحة |
|---|---|---|
| `mcp` | خادم MCP المحلي للقراءة فقط، ويعمل عبر stdin/stdout لوكلاء البرمجة | [contextindex mcp](./mcp.md) |
| `index [project ...] [--full]` | فهرسة المشاريع داخل هذه العملية | [contextindex index](./index-command.md) |
| `search <query> [--project id] [--mode …] [--limit n]` | البحث في الفهرس | [contextindex search](./search.md) |
| `projects list`, `projects add`, `projects remove` | سرد المشاريع وإنشاؤها وإزالتها | [contextindex projects](./projects.md) |
| `setup-admin`, `reset-password`, `unlock` | إنشاء المسؤول الأول، وإعادة تعيين كلمة مرور، ورفع حظر تسجيل الدخول | [المستخدمون](./users.md) |
| `models list`, `download`, `verify`, `delete` | إدارة نماذج التضمين المحلية | [contextindex models](./models.md) |
| `plugins list`, `install`, `uninstall` | إدارة حزم المكوّنات الإضافية | [contextindex plugins](./plugins.md) |
| `migrate [status]` | عرض عمليات ترحيل المخطط أو تطبيقها | [contextindex migrate](./migrate.md) |
| `backup`, `backup verify` | إنشاء نسخ احتياطية متحقَّق منها وفحصها | [contextindex backup](./backup.md) |
| `info`, `version`, `--version` | تفاصيل التثبيت والإصدار | [info وversion](./info.md) |
| `service install`, `uninstall`, `status` | تشغيل مضيف الويب كخدمة Windows أو خدمة systemd | [contextindex service](./service.md) |
| `help`, `--help`, `-h` | طباعة نص الاستخدام | [أدناه](#usage-text) |

## من أين تحصل عليه {#where-to-get-it}

| طريقة التثبيت | CLI | طريقة تشغيله |
|---|---|---|
| أرشيف الإصدار (Windows وLinux وmacOS) | المجلد `cli/` داخل الأرشيف، بجوار `web/`. مستقل بذاته: لا يحتاج إلى تثبيت .NET. | `cli/contextindex` (Windows: `cli\contextindex.exe`) |
| أداة .NET (`win-x64` و`linux-x64` و`linux-arm64` و`osx-arm64`) | حزم `ContextIndex.Cli*.nupkg` الخاصة بالإصدار، وتُثبَّت باستخدام `dotnet tool install` ([أدناه](#net-tool)). تعتمد على إطار العمل: تحتاج إلى .NET 11 SDK. | `contextindex` (على `PATH` بعد التثبيت العام) |
| صورة Docker | مضمَّن في `/app/cli`، مع برنامج تغليف باسم `contextindex` على `PATH` الخاص بالحاوية | `docker compose exec contextindex contextindex <command>` |
| من الشيفرة المصدرية | المشروع `src/ContextIndex.Cli` (اسم التجميع `contextindex`) | `dotnet run --project src/ContextIndex.Cli -- <command>` |
| بناء خاص بك | `dotnet publish src/ContextIndex.Cli -c Release -o <dir>` (يعتمد على إطار العمل: يحتاج إلى بيئة تشغيل ASP.NET Core 11) | `<dir>/contextindex` |

### كأداة .NET {#net-tool}

حيثما كان .NET 11 SDK مثبَّتًا (على أجهزة المطورين)، يمكنك تثبيت CLI كأداة .NET بالأمر `contextindex`. وهو البرنامج نفسه الموجود في `cli/` داخل الأرشيفات، لكنه يعتمد على إطار العمل: يعمل على بيئتي تشغيل .NET 11 وASP.NET Core 11 المضمَّنتين في SDK، ويستبدله `dotnet tool update`.

يتضمن كل إصدار خمس حزم: `ContextIndex.Cli.<version>.nupkg` (الحزمة التي تحدد اسمها عند التثبيت)، وحزمة لكل منصة باسم `ContextIndex.Cli.<rid>.<version>.nupkg` لكل من `win-x64` و`linux-x64` و`linux-arm64` و`osx-arm64`، ولا تحتوي إلا على المكتبات الأصلية لتلك المنصة (ONNX Runtime وSQLite). يختار `dotnet tool install` الحزمة المناسبة، لذا نزّل الحزم الخمس كلها (أو الحزمة الأولى وحزمة منصتك على الأقل) في مجلد واحد، وتحقّق منها (`sha256sum -c SHA256SUMS.txt --ignore-missing` وتوقيع `SHA256SUMS.txt`،
[التحقق من تنزيل](../installation/verify-download.md#net-tool)).

| المهمة | الأمر |
|---|---|
| التثبيت | `dotnet tool install -g ContextIndex.Cli --version 0.9.0-beta.1 --source <folder>` (تحتاج الإصدارات الأولية إلى تحديد `--version` بدقة) |
| التحديث | `dotnet tool update -g ContextIndex.Cli --version 0.9.0-beta.2 --source <folder of the new release>` |
| الفحص | `contextindex --version` |
| إلغاء التثبيت | `dotnet tool uninstall -g ContextIndex.Cli` |

استخدم **`--source <folder>`**: فهو يثبّت من الحزم المنزَّلة فقط، ويعمل دون اتصال، ولا يمكنه جلب حزمة بالاسم نفسه من مصدر حزم آخر. يعمل `--add-source <folder>` أيضًا، لكنه يستعلم كذلك من مصادر الحزم المضبوطة، مثل nuget.org؛ وهذه الحزم غير منشورة هناك. يؤدي استخدام `--tool-path <dir>` بدلًا من `-g` إلى التثبيت في مجلد تختاره.

تستخدم الأداة دليل البيانات نفسه الذي يستخدمه مضيف الويب وCLI الموجود في الأرشيف (`--data` أو `ContextIndex__DataDirectory` أو الدليل الافتراضي للمنصة). احرص على أن تكون الأداة ومضيف الويب **بالإصدار نفسه**: فالأوامر العادية وخادم MCP الذي يعمل عبر stdio لا يرقّيان مخطط قاعدة بيانات موجودة مطلقًا، ويرفضان المخطط الأحدث ([قواعد المخطط](#schema-rules)، [الترقية](../installation/upgrading.md)). لا تتوفر حزمة أداة للمنصات الأخرى (مثل `win-arm64` أو Alpine/musl)؛ استخدم الأرشيفات أو ابنِ البرنامج من الشيفرة المصدرية.

:::tip[إضافته إلى PATH]

يشغّل وكلاء البرمجة `contextindex mcp` بأنفسهم. أعطهم المسار الكامل للملف التنفيذي، أو أضف مجلد `cli` الخاص بالتثبيت إلى `PATH`، ليعمل الأمر `contextindex` وحده في كل بيئة أوامر.

:::

في صورة Docker، يشغّل برنامج التغليف `dotnet /app/cli/contextindex.dll` باستخدام بيئة الحاوية. دليل البيانات هناك هو `/data` (`ContextIndex__DataDirectory=/data`)، لذا يعمل الأمر داخل الحاوية على البيانات نفسها التي يستخدمها تطبيق الويب:

```bash
docker compose exec contextindex contextindex info
docker compose exec contextindex contextindex models download
```

## الاستخدام {#usage}

```text
contextindex <command> [arguments] [--data <data-directory>]
```

### الوسيطات والخيارات {#arguments-and-options}

صُمّم المحلّل ليكون صغيرًا عمدًا، ومن دون أي تبعيات:

- الكلمة **الأولى** التي لا تبدأ بـ`--` هي الأمر؛ وكل كلمة لاحقة من هذا النوع هي وسيطة موضعية (مثل معرّفات المشاريع في `index`، أو كلمات استعلام `search`).
- يضبط `--name value` و`--name=value` خيارًا. ولا يكون الخيار **راية** (بلا قيمة) إلا إذا كان أحد الخيارات `--full` و`--help` و`--accept-license` و`--version` و`--status` و`--confirm-backup` و`--skip-backup` و`--management-only` و`--allow-unverified` و`--json` و`--no-start`. يأخذ كل خيار آخر الكلمة التالية قيمةً له، ما لم تبدأ تلك الكلمة بـ`--`.
- يحتفظ الخيار المحدَّد مرتين بقيمته **الأخيرة**. ويُستثنى من ذلك `--folder` في `projects add`: إذ يمكنك تكراره.
- **الخيارات غير المعروفة أخطاء.** لا يقبل كل أمر إلا خياراته الخاصة (إضافةً إلى `--data` و`--help`). أي خيار آخر، وأي خيار بلا قيمة (`--project` في النهاية، أو `--data` بلا دليل)، يوقف الأمر قبل أن ينفّذ أي شيء، مع نص الاستخدام ورمز الخروج `2`:
  <span class="ci-msg">error: Unknown option '--projct' for 'search'. Its options: --project, --mode, --limit.</span>،
  <span class="ci-msg">error: Unknown option '--full': 'mcp' has no options.</span> أو
  <span class="ci-msg">error: The option '--project' needs a value.</span> كانت الإصدارات السابقة تتجاهل الخيارات غير المعروفة، لذا كان
  `contextindex index --project shop` يفهرس جميع المشاريع.
- يطبع `--help` (أو `-h`) بعد الأمر نص الاستخدام أيضًا، مع رمز الخروج `0`.
- يمكن وضع الخيارات في أي موضع، قبل الأمر ووسيطاته أو بعدها.

| الأمر | خياراته |
|---|---|
| `mcp`, `reset-password`, `unlock`, `version` | لا شيء |
| `index` | `--full` |
| `search` | `--project`, `--mode`, `--limit` |
| `projects` | `--name`, `--schedule`, `--folder` |
| `setup-admin` | `--display-name`, `--email` |
| `models` | `--accept-license` |
| `plugins` | `--allow-unverified` |
| `migrate` | `--status`, `--confirm-backup`, `--skip-backup` |
| `backup` | `--output`, `--management-only` |
| `info` | `--json` |
| `service` | `--web`, `--name`, `--account`, `--user`, `--no-start` |

:::warning[إحاطة المسارات والاستعلامات بعلامات اقتباس]

أحط القيم التي تحتوي على مسافات أو فواصل منقوطة أو محارف خاصة ببيئة الأوامر بعلامات اقتباس، مثل `--folder "docs=C:\My docs;kind=documentation"`. في PowerShell وbash، تنهي `;` غير المحاطة بعلامات اقتباس الأمر.

:::

### الخيار العام {#global-option}

| الخيار | التأثير |
|---|---|
| `--data <dir>` | دليل البيانات لهذا الاستدعاء. يتجاوز `ContextIndex__DataDirectory` و`CONTEXTINDEX_DATA`. |

### نص الاستخدام {#usage-text}

تطبع الأوامر `contextindex help` و`contextindex --help` و`contextindex -h` نص الاستخدام أدناه، وتنتهي برمز الخروج `0`.
ويطبعه `contextindex` بلا أمر أيضًا، لكنه ينتهي برمز الخروج `1`. يطبع الأمر غير المعروف
<span class="ci-msg">error: Unknown command '&lt;command&gt;'.</span> متبوعًا بنص الاستخدام، مع رمز الخروج `2`.

```text
ContextIndex command-line tool

Usage: contextindex <command> [arguments] [--data <data-directory>]

Commands:
  mcp                                   Run the local read-only MCP server on stdio (for coding agents).
  index [project ...] [--full]          Index projects in-process (all enabled projects by default).
  search <query> [--project id] [--mode hybrid|keyword|semantic] [--limit n]
  projects list
  projects add <id> [--name N] [--schedule Manual|Interval|Watch|Inherit]
               --folder name=path[;kind=documentation|code|mixed][;ref=branch][;remote=url][;scope=local|approved][;git=mode]
                                        Repeat --folder for more folders. After name=path the parts may come in any
                                        order: ref= indexes a branch, tag or commit; remote= (with ref=) a mirror of a
                                        remote repository (path empty: name=); git= sets the Git mode explicitly
                                        (Auto|WorkingTree|Ref|RemoteMirror|None).
  projects remove <id>                  Remove a project and its index data (source files are never touched).
  setup-admin [user] [--display-name N] [--email E]   Create the first administrator (password via prompt
                                        or CONTEXTINDEX_ADMIN_PASSWORD).
  reset-password <user>                 Reset a user's password (also unlocks the account).
  unlock <user>                         Clear a sign-in lockout.
  models list|download|verify|delete [model] [--accept-license]
                                        Manage local embedding models (default: multilingual-e5-small). Models with
                                        license terms (EmbeddingGemma: Gemma Terms of Use) need --accept-license.
  plugins list                          List plugin packages with status and publisher verification.
  plugins install <package.cipkg> [--allow-unverified]
                                        Install or update a plugin package (validated and signature-checked like an
                                        upload in the UI; a running server picks it up without a restart). It runs
                                        only after an administrator approved it (Administration > Plugins).
  plugins uninstall <plugin-id>         Revoke, deactivate and remove an installed plugin package.
  migrate [status] [--confirm-backup] [--skip-backup]
                                        Show or apply pending schema migrations of the management database and the
                                        project databases (SQLite: verified backup first; PostgreSQL: back up with
                                        pg_dump, then confirm with --confirm-backup). See docs/UPGRADING.md.
  backup [--output dir] [--management-only]
                                        Verified backup of the SQLite databases, the key ring and database.json.
  backup verify <dir>                   Check a backup against its manifest (hashes, SQLite integrity).
  info [--json]                         Show version, build, runtime, data directory, database and model status as
                                        JSON (the only format; --json may be given explicitly).
  service install|uninstall|status      Run the web host as a Windows service or systemd service ('contextindex service'
                                        shows the options). See docs/DEPLOYMENT.md, "Running as a service".
  version | --version                   Show the version (--version prints only the version number).

Configuration: --data or ContextIndex__DataDirectory; database: ContextIndex__Database__Provider (Sqlite|PostgreSql)
and ContextIndex__Database__ConnectionString.

Exit codes: 0 success; 1 see the command (e.g. a project failed to index); 2 the command could not run (an "error:" line
says why); 3 a server could not be reached or did not answer in time (database server, model download host).
```

## إعدادات التكوين {#configuration}

يقرأ CLI إعداداته من **متغيرات البيئة** و`--data` فقط. وهو **لا** يقرأ `appsettings.json` (لا ملفه الخاص ولا ملف تطبيق الويب)، ولا يقبل تجاوزات بصيغة `--Section:Key=value`. يجب تكرار الإعدادات التي وضعها المسؤول في `appsettings.json` الخاص بتطبيق الويب كمتغيرات بيئة لـCLI؛ وإلا فسيستخدم CLI قيمه الافتراضية.

تستخدم متغيرات البيئة صيغة .NET المعتادة: يمثّل `ContextIndex__Database__Provider` المفتاح `ContextIndex:Database:Provider`. يمكنك ضبط كل مفتاح في [مرجع الإعدادات](../administration/configuration-reference.mdx) بهذه الطريقة. وفيما يلي أهمها بالنسبة إلى CLI:

| المتغير | استخدامه |
|---|---|
| `ContextIndex__DataDirectory` | دليل البيانات (يتجاوزه `--data`). تُستبدَل `%VARIABLES%` فيه بقيمها. |
| `CONTEXTINDEX_DATA` | دليل البيانات عندما لا يكون `--data` ولا `ContextIndex__DataDirectory` مضبوطًا. |
| `ContextIndex__Database__Provider` | `Sqlite` أو `PostgreSql`. يؤدي ضبطه (أو ضبط سلسلة اتصال) إلى اعتبار قاعدة البيانات «محدَّدة عبر الإعدادات». |
| `ContextIndex__Database__ConnectionString` | قاعدة بيانات الإدارة. مطلوب لـ`PostgreSql`؛ ومن دونه يتوقف CLI مع الرسالة <span class="ci-msg">A connection string is required for PostgreSQL (ContextIndex__Database__ConnectionString).</span> |
| `ContextIndex__Database__Migrations__BackupDirectory` | موضع حفظ نسخ `backup` الاحتياطية والنسخ الاحتياطية التي ينشئها `migrate` قبل الترقية (الافتراضي `<data>/backups`). |
| `ContextIndex__Database__Migrations__LockTimeoutSeconds` | مدة انتظار `migrate` لعملية أخرى تغيّر المخطط (الافتراضي `120`). |
| `ContextIndex__DataProtection__CertificatePath`, `ContextIndex__DataProtection__CertificatePassword` | شهادة PFX التي تشفّر مجموعة المفاتيح عند تخزينها. يجب أن تكون الشهادة نفسها التي يستخدمها تطبيق الويب. |
| `ContextIndex__Plugins__Enabled` | يجب أن تكون قيمته `true` لاستخدام `plugins install`. |
| `ContextIndex__AllowedSourceRoots__0`, `__1`, … | جذور المصادر المسموح بها التي يتحقّق `projects add` من المجلدات بمقارنتها بها. |
| `ContextIndex__Models__DownloadBaseUrl` | مرآة لتنزيلات `models download`. |
| `CONTEXTINDEX_ADMIN_PASSWORD` | كلمة المرور لـ`setup-admin` و`reset-password`، دون مطالبة بإدخالها. |
| `Logging__LogLevel__ContextIndex` | إخراج مزيد من السجلات، مثل `Information` أو `Debug` (الافتراضي: التحذيرات والأخطاء فقط). |

### دليل البيانات {#the-data-directory}

يُختار بهذا الترتيب:

1. `--data <dir>`؛
2. `ContextIndex__DataDirectory`؛
3. `CONTEXTINDEX_DATA`؛
4. الدليل الافتراضي للمنصة: في Windows `%LOCALAPPDATA%\ContextIndex`، وفي macOS `~/Library/Application Support/ContextIndex`، وفي Linux
   `$XDG_DATA_HOME/contextindex`، وإلا فـ`~/.local/share/contextindex`.

يعتمد الدليل الافتراضي على **المستخدم** الذي يشغّل الأمر. عندما يعمل تطبيق الويب كخدمة بحساب آخر، أو بدليل بيانات محدَّد في إعداداته، حدّد لـCLI الدليل نفسه باستخدام `--data` أو `ContextIndex__DataDirectory`. راجع
[دليل البيانات](../administration/data-directory.md) لمعرفة محتويات المجلد.

### قاعدة البيانات {#the-database}

يستخدم CLI قاعدة البيانات نفسها التي يستخدمها تطبيق الويب، وتُختار بهذا الترتيب:

1. **الإعدادات**: عند ضبط `ContextIndex__Database__Provider` و/أو `ContextIndex__Database__ConnectionString`؛
2. **`database.json`** في دليل البيانات: الاختيار المحفوظ أثناء إعداد التشغيل الأول أو ضمن *الإدارة ← قاعدة البيانات*. تُشفَّر سلسلة الاتصال الخاصة به باستخدام مجموعة المفاتيح في `<data>/keys`؛
3. **الافتراضي**: SQLite في `<data>/contextindex.db`.

يعرض `contextindex info` أيًّا من هذه المصادر الثلاثة هو المستخدَم (`databaseSource`: `configuration` أو `database.json` أو `default`).

:::warning[الحساب نفسه والمفاتيح نفسها]

يفك CLI تشفير `database.json` باستخدام مجموعة مفاتيح التثبيت. في Windows، تُحمى المفاتيح باستخدام DPAPI لحساب **المستخدم** الذي أنشأها (ما لم تُضبط شهادة): شغّل CLI بحساب خدمة تطبيق الويب، وإلا فلن يمكن قراءة مجموعة المفاتيح. في Linux وmacOS، اضبط `ContextIndex__DataProtection__CertificatePath` بالقيمة نفسها المستخدَمة لتطبيق الويب.

:::

### قواعد المخطط {#schema-rules}

يمكن لمعظم الأوامر **إنشاء** قاعدة بيانات جديدة فارغة، لكنها لا **ترقّي** قاعدة بيانات موجودة مطلقًا. إذا كانت قاعدة البيانات قد كُتبت بإصدار أقدم، فإنها تتوقف مع الرسالة <span class="ci-msg">The database schema is older than this ContextIndex version (&lt;version&gt;; pending
migrations: &lt;list&gt;). Ordinary commands never upgrade an existing database: run 'contextindex migrate' (or start the web host)
first.</span> ترفض جميع الأوامر قاعدة بيانات من إصدار **أحدث**. وحده `migrate` (وتطبيق الويب) يجري الترقية؛ ويعمل `migrate status` و`backup` على قواعد البيانات القديمة والجديدة والتي لم تُهيَّأ بعد. لا ينشئ `mcp` قاعدة بيانات ولا يغيّرها مطلقًا. التفاصيل في [contextindex migrate](./migrate.md).

## المخرجات {#output}

- تُرسَل النتائج إلى **المخرج القياسي**: نص عادي، عنصر واحد في كل سطر، وبصيغة JSON للأمر `info`.
- تُرسَل **التحذيرات** (الأسطر التي تبدأ بـ`warning: `)، و**الأخطاء** (`error: `)، وتقدّم التنفيذ (`models download`)، ومطالبات الإدخال، وجميع السجلات إلى **مخرج الأخطاء القياسي**. لذا لا تلتقط إعادة توجيه المخرج القياسي إلا النتائج.
- مستوى السجل: التحذيرات والأخطاء افتراضيًا. لمزيد من التفاصيل: `Logging__LogLevel__ContextIndex=Information`.
- النصوص باللغة الإنجليزية؛ لا يستخدم CLI لغات واجهة المستخدم.

## رموز الخروج {#exit-codes}

| الرمز | المعنى |
|---|---|
| `0` | نجاح. كذلك: `help` و`--help` و`-h`؛ بحث بلا نتائج؛ `index` عندما ينتهي كل مشروع بالحالة *نجح* أو *CompletedWithErrors*. |
| `1` | لم يُحدَّد أمر (يُطبع نص الاستخدام). `index`: فشل مشروع واحد على الأقل أو أُلغي أو كانت عملية أخرى تفهرسه. `models verify`: ملف مفقود أو قيمة المجموع الاختباري له غير صحيحة. `models delete`: النموذج غير مثبّت. `migrate`: تعذّر فحص قاعدة بيانات أحد المشاريع أو ترقيتها. |
| `2` | تعذّر تنفيذ الأمر؛ يوضّح سطر `error: …` السبب (أمر غير معروف، أو خيار غير معروف أو خيار بلا قيمة، أو وسيطة مفقودة، أو خطأ في التحقق من الصحة، أو مستخدم أو نموذج غير معروف، أو رفض الترحيل، أو فشل النسخ الاحتياطي، أو خطأ آخر في قاعدة البيانات، أو حالة خطأ HTTP من مضيف التنزيل، …). `migrate status`: قاعدة البيانات من إصدار أحدث. |
| `3` | **تعذّر الوصول إلى خادم** أو لم يستجب في الوقت المحدد: خادم قاعدة بيانات PostgreSQL أو مضيف تنزيل النماذج. يحدّد سطر `error:` ما تعذّر الوصول إليه وما يجب فحصه، مثل <span class="ci-msg">error: Cannot reach the database server: …. Check that the server is running and reachable and the connection settings (ContextIndex__Database__ConnectionString, or database.json in the data directory), then try again.</span> أو <span class="ci-msg">error: Network error: …. Check the network connection and the proxy settings (HTTPS_PROXY), then try again.</span> قد تفيد إعادة المحاولة لاحقًا. |
| `service status` | `3`: مثبّت لكنه متوقف؛ `4`: غير مثبّت (راجع [contextindex service](./service.md#exit-codes)). |

لم تعد أخطاء الشبكة تنتهي باستثناء غير معالج مصحوب بتتبّع المكدس. يمكن للبرامج النصية الاعتماد على `0` للدلالة على النجاح، وإعادة المحاولة عند `3`، وقراءة المخرجات لأي رمز آخر.

## التشغيل إلى جانب تطبيق الويب {#running-next-to-the-web-app}

- تستخدم **الفهرسة** القفل نفسه الذي يستخدمه تطبيق الويب لكل مشروع (ملف في `<data>/locks`)، ولذلك لا تفهرس عمليتان المشروع نفسه في وقت واحد. يتخطّى `contextindex index` أي مشروع يفهرسه تطبيق الويب ويُظهر رسالة بذلك.
- تظهر تغييرات CLI على **المشاريع والنماذج والمكوّنات الإضافية** في تطبيق الويب قيد التشغيل: يُستخدم النموذج الذي نزّلته في تشغيل الفهرسة التالي، وتظهر حزمة المكوّن الإضافي المثبّتة ضمن *الإدارة ← المكوّنات الإضافية* دون إعادة تشغيل.
- تُنفَّذ **تغييرات المخطط** بالتتابع باستخدام قفل (SQLite: `<database file>.schema.lock`؛ PostgreSQL: قفل استشاري).
- مع **PostgreSQL**، لكل عملية CLI تجمّعات اتصال خاصة بها. اترك لها سعة كافية ضمن `max_connections` على الخادم.
- تُسجَّل تغييرات الحساب (`unlock` و`reset-password`)، والموافقات على تراخيص النماذج، وتغييرات حزم المكوّنات الإضافية في سجل التدقيق، مع `cli` بوصفه جهة التنفيذ.

## صفحات ذات صلة {#related-pages}

- [تشغيل ContextIndex من Visual Studio](developer-guide/visual-studio#contextindexcli-and-the-mcp-stdio-server): تشغيل CLI من الحل.
- [ربط وكيل برمجة](../mcp/connect-a-client.md): إعدادات العملاء لـ `contextindex mcp`.
- [مرجع الإعدادات](../administration/configuration-reference.mdx).
- [الترقية](../installation/upgrading.md) و[النسخ الاحتياطي والاستعادة](../installation/backup-and-restore.md).

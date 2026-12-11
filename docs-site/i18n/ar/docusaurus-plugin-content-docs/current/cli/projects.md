---
title: "contextindex projects"
description: "إنشاء المشاريع وعرضها وتحديثها وإزالتها من سطر الأوامر: مواصفات المجلد واكتشاف نوعه، والمجلدات، والروابط، والجداول الزمنية، ورسائل التحقق، والأمثلة."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

يتيح لك `contextindex projects` إدارة المشاريع دون تطبيق الويب: لإعداد البيئات باستخدام البرامج النصية، وفي الحاويات، وعلى الخوادم التي لا تحتوي على متصفح. ويوفّر كل إعدادات صفحات المشروع: الاسم والوصف والجدول الزمني وحالة التفعيل، والمجلدات مع قواعد ملفاتها، والروابط، ونموذج التضمين، وقاعدة بيانات المشروع. يعمل محليًا على دليل البيانات (ويُبلَّغ تطبيق الويب الذي يعمل على الدليل نفسه بالتغيير فورًا)، ومع `--server` يستخدم HTTP API ([الوضع البعيد](./remote-mode.md)).

```text
contextindex projects list | show <id> | stats <id>
contextindex projects add <id> [--name <name>] [--description <text>] [--schedule Manual|Interval|Watch|Inherit] [--interval-minutes <n>]
                         [--folder <spec> ...] [--storage sqlite|postgresql|shared] [--embedding-model <id>] [--index]
contextindex projects update <id> [--name …] [--description …] [--schedule …] [--interval-minutes …] [--enabled true|false]
                         [--embedding-profile <id>|default] [--embedding-model <id>]
contextindex projects enable <id> | disable <id> | remove <id>
contextindex projects folders list|add|update|remove …    contextindex projects links list|add|remove …
contextindex projects git <id> | structure <id>            contextindex projects embedding … | storage …   (remote)
```

عند تشغيل `contextindex projects` دون أمر فرعي، يُنفَّذ `projects list`. كل الأوامر الفرعية مع خياراتها:
[مرجع الأوامر](./reference.mdx#projects).

## projects list {#projects-list}

يعرض كل مشروع مع مجلداته:

```text
shop  Shop system  (enabled, Inherit)
    - docs: /srv/sources/shop-system [Mixed, git Auto]
    - mirror:  [Mixed, git RemoteMirror main, remote https://git.example.org/platform.git]
```

السطر 1: المعرّف والاسم و`enabled` أو `disabled` والجدول الزمني (`Inherit` أو `Manual` أو `Interval` أو `Watch`). لكل مجلد: الاسم والمسار والنوع (`Documentation` أو `Code` أو `Mixed`) ووضع Git (`Auto` أو `WorkingTree` أو `Ref` أو `RemoteMirror` أو `None`) والمرجع إن كان محددًا، وكذلك URL البعيد في حالة النسخة المرآتية البعيدة. إذا لم توجد مشاريع، فلا يظهر أي ناتج، ويكون رمز الخروج `0`.

## projects add {#projects-add}

ينشئ مشروعًا في التخزين الافتراضي لمشاريع هذا التثبيت (*الإدارة ← قاعدة البيانات*).

| الوسيطة / الخيار | القيمة الافتراضية | التأثير |
|---|---|---|
| `<id>` | مطلوب | معرّف المشروع: من 1 إلى 63 حرفًا من الأحرف اللاتينية الصغيرة أو الأرقام أو `-` أو `_`، ويبدأ بحرف أو رقم. تُحوَّل الأحرف الكبيرة إلى صغيرة (`Shop` يصبح `shop`). لا يمكن تغييره لاحقًا. |
| `--name <name>` | المعرّف | اسم العرض، من 1 إلى 120 حرفًا. |
| `--schedule <mode>` | `Inherit` | `Inherit` (الجدول الزمني الافتراضي في الإعدادات) أو `Manual` أو `Interval` أو `Watch`. لا تتأثر القيمة بحالة الأحرف؛ وتُحوَّل أي قيمة غير معروفة إلى `Inherit` دون رسالة. مع `Interval`، يُستخدم الفاصل الزمني الافتراضي في الإعدادات؛ غيّره في تطبيق الويب. |
| `--folder <spec>` | لا شيء | مجلد مصدر؛ كرّر الخيار لإضافة المزيد من المجلدات (64 مجلدًا على الأكثر). يمكنك إنشاء مشروع دون مجلدات واستكمال إعداده في تطبيق الويب. |

### مواصفات المجلد {#the-folder-specification}

```text
name=path[;kind=documentation|code|mixed][;ref=branch][;remote=url][;scope=local|approved][;git=mode]
```

| الجزء | القيمة الافتراضية | المعنى |
|---|---|---|
| `name=path` | مطلوب، ويأتي أولًا | اسم المجلد (من 1 إلى 63 حرفًا من الأحرف اللاتينية الصغيرة أو الأرقام أو `-` أو `_`، ويكون فريدًا في المشروع؛ تُحوَّل الأحرف الكبيرة إلى صغيرة) ومساره **المطلق** كما يراه هذا الجهاز (أو الحاوية). للنسخة المرآتية البعيدة، اترك المسار فارغًا: `mirror=`. |
| `kind=` | يُحدَّد من الملفات، راجع أدناه | `documentation` أو `code` أو `mixed`. |
| `ref=` | – | فرع أو وسم أو إيداع: فهرسة ذلك المرجع من كائنات Git (وضع Git هو `Ref`) دون استخدام شجرة العمل مطلقًا. |
| `remote=` | – | URL لمستودع بعيد (`https://` أو `ssh://` أو `git@host:path`، دون بيانات اعتماد): يحتفظ ContextIndex بنسخة مرآتية خاصة في دليل البيانات ويفهرس المرجع (وضع Git هو `RemoteMirror`). يتطلب `ref=` (قبله أو بعده). |
| `scope=` | `local` | `local` أو `approved`. المصادر المعتمدة هي ما يحصل عليه الوكلاء عند استخدام `approvedOnly=true`. |
| `git=` | يُستنتج، راجع أدناه | تحديد وضع Git صراحةً: `Auto` أو `WorkingTree` أو `Ref` أو `RemoteMirror` أو `None` (نظام ملفات عادي حتى داخل مستودع). |

تُفصل الأجزاء بالرمز `;`، وتُزال المسافات المحيطة بها، ولا تتأثر القيم بحالة الأحرف (باستثناء الأسماء والمسارات والمراجع وعناوين URL). يأتي `name=path` أولًا؛ **ويمكن أن تأتي الأجزاء الأخرى بأي ترتيب**، على أن يظهر كل منها مرة واحدة على الأكثر. يُحدَّد وضع Git بناءً على الأجزاء، لا على ترتيبها:

1. `git=` عند تحديده؛
2. وإلا، يُستخدم `RemoteMirror` عند وجود `remote=`؛
3. وإلا، يُستخدم `Ref` عند وجود `ref=`؛
4. وإلا، يُستخدم `Auto`.

لذلك، يحدّد كل من `ref=main;remote=<url>` و`remote=<url>;ref=main` النسخة المرآتية البعيدة نفسها. (كانت الإصدارات السابقة تطبّق الأجزاء من اليسار إلى اليمين، وكان آخر جزأَي `ref=` و`remote=` يحدّد الوضع.) تحتفظ أنماط التضمين والاستبعاد والحد الأقصى لحجم الملف وطريقة التعامل مع `.gitignore` بقيمها الافتراضية؛ غيّرها في تطبيق الويب.

عند النجاح: <span class="ci-msg">Project '&lt;id&gt;' created with &lt;n&gt; folder(s).</span> لم يُفهرَس المشروع بعد: شغّل
[`contextindex index <id>`](./index-command.md)، أو اترك جدوله الزمني يتولى ذلك في تطبيق الويب.

### نوع المجلد {#the-folder-kind}

يحدّد النوع الملفات التي تُفهرَس: يفهرس مجلد التوثيق امتدادات التوثيق (و`.sql`)، ويفهرس مجلد الكود البرمجي امتدادات الكود (وملفات README)، ويفهرس المجلد المختلط كليهما. وعند غياب `kind=`، يفحص CLI المجلد (حتى 5,000 ملف، متخطيًا المجلدات المخفية و`node_modules` و`bin` و`obj` و`build` وما شابهها) ويختار:

| ما يجده | النوع |
|---|---|
| ملفات كود برمجي في الغالب (ملفات التوثيق أقل من 20 %) | `code` |
| ملفات توثيق في الغالب (ملفات الكود البرمجي أقل من 20 %) | `documentation` |
| نصيب حقيقي من الاثنين، أو لا هذا ولا ذاك | `mixed` |
| مرآة بعيدة (`remote=`) | `mixed` |

ويذكر ما اختاره على مخرج الأخطاء القياسي، مثل <span class="ci-msg">note: Folder 'src': kind=code (412 code files, 9
documentation files; add ;kind=... to choose).</span> أما المجلد الذي تتعذّر قراءته على هذا الجهاز (مثل مسار على الخادم في الوضع البعيد) فيحتاج إلى `kind=`: <span class="ci-msg">error: Folder 'docs': '/srv/docs' cannot be read here to choose its kind; add ;kind=code,
;kind=documentation or ;kind=mixed.</span>

### رسائل التحقق {#validation-messages}

تبدأ أخطاء التحقق بالرسالة <span class="ci-msg">error: Validation failed:</span>، تليها أزواج بصيغة `field: message`، مفصولة بالرمز
`;`. رمز الخروج `2`.

| الرسالة | السبب |
|---|---|
| <span class="ci-msg">Id: Use 1-63 lowercase letters, digits, '-' or '_' (starting with a letter or digit).</span> | يحتوي المعرّف على مسافات أو أحرف أخرى، أو يبدأ بالرمز `-` أو `_`، أو يتجاوز الطول المسموح به. |
| <span class="ci-msg">Id: A project with id '&lt;id&gt;' already exists.</span> | المعرّف مستخدم. |
| <span class="ci-msg">Name: A name of 1-120 characters is required.</span> | قيمة `--name` فارغة أو تتجاوز الطول المسموح به. |
| <span class="ci-msg">Folders: A project can have at most 64 source folders.</span> | عدد خيارات `--folder` أكبر من المسموح به. |
| <span class="ci-msg">Folders: Folder name '&lt;name&gt;' is used twice.</span> | مجلدان بالاسم نفسه. |
| <span class="ci-msg">Folders: The folder '&lt;path&gt;' is configured more than once with the same mode.</span> | المسار نفسه مكرر بوضع Git والمرجع نفسيهما. |
| <span class="ci-msg">Folders[&lt;name&gt;].Name: Use 1-63 lowercase letters, digits, '-' or '_'.</span> | اسم المجلد غير صالح. |
| <span class="ci-msg">Folders[&lt;name&gt;].Path: The path must be absolute (as seen by the server).</span> | مسار نسبي مثل `./docs`. |
| <span class="ci-msg">Folders[&lt;name&gt;].Path: The folder does not exist or is not accessible to the server.</span> | المسار خاطئ، أو لا يملك المستخدم الذي يشغّل CLI الإذن اللازم. |
| <span class="ci-msg">Folders[&lt;name&gt;].GitRef: A branch, tag or commit is required when indexing a Git ref.</span> | استخدام `git=Ref` دون `ref=`. |
| <span class="ci-msg">Folders[&lt;name&gt;].GitRef: A branch, tag or commit is required for remote mirrors.</span> | استخدام `remote=` دون `ref=`. |
| <span class="ci-msg">Folders[&lt;name&gt;].GitRef: The Git ref contains unsupported characters.</span> | مرجع يبدأ بالرمز `-`، أو يحتوي على `..`، أو يتخذ صيغة أخرى غير آمنة. |
| <span class="ci-msg">Folders[&lt;name&gt;].RemoteUrl: A remote repository URL (https://host/path, ssh://host/path or git@host:path) without embedded credentials is required.</span> | URL غير مدعوم، أو يحتوي على كلمة مرور. |

أخطاء أخرى:

| الرسالة | السبب |
|---|---|
| <span class="ci-msg">error: Missing project id. Usage: contextindex projects add &lt;id&gt; [--name &lt;text&gt;] …</span> | لم يُحدَّد معرّف. |
| <span class="ci-msg">error: Folder '&lt;spec&gt;' must start with name=path (name=path[;kind=documentation\|code\|mixed][;ref=branch][;remote=url][;scope=local\|approved][;git=mode]).</span> | الجزء الأول من قيمة `--folder` لا يحتوي على `=` أو لا يحتوي على اسم. |
| <span class="ci-msg">error: Folder '&lt;spec&gt;': '&lt;part&gt;' must look like key=value (…).</span> | جزء لاحق لا يحتوي على `=` أو لا يحتوي على قيمة (كانت الإصدارات السابقة تتعطل هنا). |
| <span class="ci-msg">error: Folder '&lt;spec&gt;': '&lt;key&gt;=' is given twice.</span> | جزء مكرر. |
| <span class="ci-msg">error: Folder '&lt;spec&gt;': unknown part '&lt;key&gt;='. Use kind=, ref=, remote=, scope= or git= (…).</span> | خطأ إملائي في اسم الجزء. |
| <span class="ci-msg">error: Folder '&lt;spec&gt;': '&lt;value&gt;' is not a valid kind= value. Use one of: documentation, code, mixed.</span> | قيمة غير معروفة لـ `kind=`؛ وينطبق الأمر نفسه على `scope=` (`local, approved`) و`git=` (`Auto, WorkingTree, Ref, RemoteMirror, None`). |
| رسالة من سياسة المصادر، مثل <span class="ci-msg">Network (UNC) paths are only accepted under an explicitly allowed UNC root. …</span> | المسار خارج جذور المصادر المسموح بها (`ContextIndex__AllowedSourceRoots__*`)، أو هو مسار جهاز، أو رابط معطّل، أو دليل البيانات نفسه، أو أن المضيف البعيد غير مسموح به (`ContextIndex__Git__AllowedRemoteHosts__*`). تذكر الرسالة مفتاح الإعداد الذي يسمح به. راجع [تعزيز الأمان](../administration/security-hardening.md). |

## projects remove {#projects-remove}

```text
contextindex projects remove <id>
```

يحذف المشروع وبيانات فهرسه، ويزيله من الأذونات ونطاقات مفاتيح API وروابط المشاريع والتشغيلات وبيانات التشخيص. وتصبح قاعدة بيانات المشروع **متقاعدة** ولا تُحذف: يُحتفَظ بالملف أو بقاعدة بيانات PostgreSQL إلى أن يزيلها مسؤول من
*الإدارة ← اتصالات قواعد البيانات*. **لا تُمَسّ ملفات المصادر والمستودعات مطلقًا.** الناتج:
<span class="ci-msg">Removed (index data deleted; source files untouched).</span> ويطلب التأكيد أولًا كما تفعل واجهة الويب
(<span class="ci-msg">Delete project '&lt;id&gt;' and its index data (the source files stay)? [y/N]</span>)؛ وتضيف البرامج النصية التي تعمل دون طرفية `--yes`. ويُسجَّل الحذف في سجل التدقيق.

| الرسالة | السبب |
|---|---|
| <span class="ci-msg">error: Missing project id. Usage: contextindex projects remove &lt;id&gt;</span> | لم يُحدَّد معرّف. |
| <span class="ci-msg">error: Delete project '&lt;id&gt;' and its index data (the source files stay)? Repeat with --yes to confirm (no terminal to ask on).</span> | لا توجد طرفية ولم يُحدَّد `--yes`. |
| <span class="ci-msg">error: Project '&lt;id&gt;' was not found.</span> | المعرّف خاطئ. |

## أمثلة {#examples}

bash:

```bash
contextindex projects add shop --name "Shop system" \
  --folder "docs=/srv/sources/shop/docs;kind=documentation" \
  --folder "api=/srv/sources/shop/src;kind=code;ref=main;scope=approved"
contextindex projects add platform --schedule Interval \
  --folder "mirror=;kind=mixed;ref=main;remote=https://git.example.org/platform.git"
contextindex projects list
contextindex projects update shop --description "Shop system: docs and API" --schedule Watch
contextindex projects folders update shop api --exclude "**/generated/**"
contextindex projects remove shop --yes
```

PowerShell (تُستخدم العلامة الخلفية لفواصل الأسطر):

```powershell
contextindex projects add shop --name "Shop system" `
  --folder "docs=C:\Sources\shop\docs;kind=documentation" `
  --folder "api=C:\Sources\shop\src;kind=code;ref=main;scope=approved"
```

Docker (المسارات كما رُبطت داخل الحاوية):

```bash
docker compose exec contextindex contextindex projects add shop --folder "docs=/sources/shop;kind=mixed"
```

## صفحات ذات صلة {#related-pages}

- [المشاريع](../user-guide/projects.mdx) في دليل المستخدم: جميع إعدادات المشروع.
- [contextindex index](./index-command.md).
- [مرجع CLI](./index.md): الإعدادات ورموز الخروج.

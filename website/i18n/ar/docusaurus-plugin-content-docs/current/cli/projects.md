---
title: "contextindex projects"
description: "عرض المشاريع وإنشاؤها وإزالتها من سطر الأوامر: مواصفات المجلد والجداول الزمنية ورسائل التحقق والأمثلة."
---

يتيح لك `contextindex projects` إدارة المشاريع دون تطبيق الويب: لإعداد البيئات باستخدام البرامج النصية، وفي الحاويات، وعلى الخوادم التي لا تحتوي على متصفح. يعرض تطبيق الويب المشاريع المنشأة هنا فورًا، ويوفر جميع الإعدادات غير المتاحة في CLI (الأوصاف والروابط والامتدادات والاستثناءات والتخزين والأذونات).

```text
contextindex projects list
contextindex projects add <id> [--name <name>] [--schedule Manual|Interval|Watch|Inherit] --folder <spec> [--folder <spec> ...]
contextindex projects remove <id>
```

عند تشغيل `contextindex projects` دون أمر فرعي، يُنفَّذ `projects list`. يفشل أي أمر فرعي آخر وتظهر الرسالة
<span class="ci-msg">error: Unknown projects sub-command. Use list, add or remove.</span> (رمز الخروج `2`).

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
| `kind=` | `documentation` | `documentation` أو `code` أو `mixed`. |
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
| <span class="ci-msg">error: Usage: contextindex projects add &lt;id&gt; [--name N] [--schedule Manual\|Interval\|Watch\|Inherit] --folder name=path[;kind=documentation\|code\|mixed][;ref=branch][;remote=url][;scope=local\|approved][;git=mode] ...</span> | لم يُحدَّد معرّف. |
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
<span class="ci-msg">Removed (index data deleted; source files untouched).</span> لا تظهر مطالبة بالتأكيد؛ ويُسجَّل الحذف في سجل التدقيق.

| الرسالة | السبب |
|---|---|
| <span class="ci-msg">error: Usage: contextindex projects remove &lt;id&gt;</span> | لم يُحدَّد معرّف. |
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
contextindex projects remove shop
```

PowerShell (تُستخدم العلامة الخلفية لفواصل الأسطر):

```powershell
contextindex projects add shop --name "Shop system" `
  --folder "docs=D:\Sources\shop\docs;kind=documentation" `
  --folder "api=D:\Sources\shop\src;kind=code;ref=main;scope=approved"
```

Docker (المسارات كما رُبطت داخل الحاوية):

```bash
docker compose exec contextindex contextindex projects add shop --folder "docs=/sources/shop;kind=mixed"
```

## صفحات ذات صلة {#related-pages}

- [المشاريع](../user-guide/projects.mdx) في دليل المستخدم: جميع إعدادات المشروع.
- [contextindex index](./index-command.md).
- [مرجع CLI](./index.md): الإعدادات ورموز الخروج.

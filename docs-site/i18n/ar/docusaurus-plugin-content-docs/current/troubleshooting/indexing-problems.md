---
title: "مشكلات الفهرسة"
description: "تشغيلات الفهرسة التي تفشل أو تكتمل مع أخطاء أو تتوقف عن الاستجابة أو تبقى في قائمة الانتظار أو تفوّت ملفات: أين تجد الأسباب، ومعنى كل رسالة تتعلق بسياسة المصادر وGit وقراءة الملفات والتضمينات وقواعد البيانات، وما عليك فعله."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

يقرأ تشغيل الفهرسة مجلدات مصادر المشروع، ويحلّل الملفات التي تغيّرت، ويربط العلاقات، ويحسب التضمينات. توضّح هذه الصفحة كيف تعرف سبب عدم تنفيذ التشغيل لما توقّعته، وما تعنيه كل رسالة.

## أين تبحث {#where-to-look}

| المكان | ما يعرضه |
|---|---|
| **المراقبة ← مهام الفهرسة** | <span class="ci-ui" data-key="IndexingNow">قيد الفهرسة الآن</span> (التقدّم المباشر: الملفات والتضمينات والأخطاء)، و<span class="ci-ui" data-key="ProjectStatus">حالة المشروع</span>، و<span class="ci-ui" data-key="RunHistory">قائمة الانتظار وسجل التشغيلات</span> (<span class="ci-ui" data-key="RunHistoryHint">انقر على تشغيل لعرض تشخيصه.</span>)، و<span class="ci-ui" data-key="DiagnosticsTitle">تشخيص الفهرسة</span>. |
| صفحة المشروع | <span class="ci-ui" data-key="RecentRuns">التشغيلات الأخيرة</span>، و<span class="ci-ui" data-key="IndexNow">الفهرسة الآن</span>، و<span class="ci-ui" data-key="FullRebuild">إعادة بناء كاملة</span>، وتحذيرات بشأن المجلدات. |
| نظرة عامة | عناصر تستدعي الانتباه مثل <span class="ci-ui">فشل آخر تشغيل فهرسة · …</span>، و<span class="ci-ui">فشل … ملفات · …</span>، و<span class="ci-ui">لم يُفهرَس … بعد</span>، و<span class="ci-ui">… مقاطع في انتظار التضمين</span>، مع <span class="ci-ui" data-key="OpenJobAndRetry">فتح المهمة وإعادة المحاولة</span>. |
| الإشعارات | <span class="ci-ui">فشلت فهرسة …</span>، و<span class="ci-ui">فشل … ملفات في …</span>، و<span class="ci-ui">فهرس … قديم</span>، و<span class="ci-ui">نموذج التضمين "…" غير متاح</span>. |
| سجل الخادم | مشكلات مراقب الملفات، وتوفّر Git، وكل ما لا يرتبط بتشغيل واحد. |

:::tip[التشخيصات من مستوى معلومات مخفية افتراضيًا]

تبدأ قائمة التشخيصات بإعداد <span class="ci-ui" data-key="MinimumSeverity">الحد الأدنى للخطورة</span> = تحذير. والملفات المتخطاة (الثنائية والمولّدة) تشخيصات من مستوى *معلومات*: اختر تشغيلًا في السجل (فتنتقل القائمة إلى مستوى معلومات)، أو اضبط الحد الأدنى للخطورة على <span class="ci-ui" data-key="SeverityInfo">معلومات</span>.

:::

## حالات التشغيل {#run-statuses}

| الحالة | المعنى | ما عليك فعله |
|---|---|---|
| <span class="ci-ui" data-key="JobQueued">في قائمة الانتظار</span> | بانتظار انتهاء تشغيل آخر للمشروع نفسه، أو بسبب كثرة التشغيلات المتزامنة، أو لأن عملية أخرى تفهرس المشروع. | انتظر. راجع [يبقى في قائمة الانتظار](#stays-queued). |
| <span class="ci-ui" data-key="JobRunning">قيد التشغيل</span> | <span class="ci-ui" data-key="DeletionRunning">قيد التنفيذ</span>؛ وتبيّن المرحلة موضع التقدّم: <span class="ci-ui" data-key="Phase_scanning">الفحص</span>، أو <span class="ci-ui" data-key="Phase_indexing">فهرسة الملفات</span>، أو <span class="ci-ui" data-key="Phase_analyzing-corpus">تحليل الكود البرمجي</span>، أو <span class="ci-ui" data-key="PhaseLinkMs">الربط</span>، أو <span class="ci-ui" data-key="LuEmbedding">يحسب المتجهات</span>. | – |
| <span class="ci-ui" data-key="RunStatus_Succeeded">ناجح</span> | قُرئ كل شيء؛ وقد توجد تحذيرات. | – |
| <span class="ci-ui" data-key="RunStatus_CompletedWithErrors">مكتمل مع أخطاء</span> | يمكن البحث في المشروع، لكن تعذّرت معالجة ملف أو مجلد واحد على الأقل. تنتهي بهذه الحالة أيضًا التشغيلات التي تتضمن مجلدًا رفضته سياسة المصادر أو مجلدًا مفقودًا على القرص، وغالبًا ما يعرض ملخّصها *0 failed*. | افتح تشخيصات التشغيل؛ تُعاد محاولة معالجة الملفات التي فشلت في التشغيل التالي. |
| <span class="ci-ui" data-key="AccelerationState_failed">فاشل</span> | توقف التشغيل بسبب خطأ (يُعرض بوصفه خطأ التشغيل، وبوصفه تشخيصًا للمرحلة *run*). | اقرأ الخطأ؛ أصلحه؛ ثم اختر <span class="ci-ui" data-key="IndexNow">الفهرسة الآن</span>. |
| <span class="ci-ui" data-key="CloudDownloadStatus_cancelled">ملغى</span> | ألغاه مستخدم (*Cancelled.* أو *Cancelled before start.* لتشغيل في قائمة الانتظار)، أو أُلغي بسبب حذف المشروع. | – |
| <span class="ci-ui" data-key="ChatStatusInterrupted">منقطعة</span> | توقف ContextIndex أثناء التشغيل (*Interrupted by an application restart.*). | لا يلزم إجراء: يتابع التشغيل التالي بصورة تزايدية؛ ومع تفعيل <span class="ci-ui" data-key="IndexOnStartup">الفهرسة عند بدء التشغيل</span> يبدأ تلقائيًا. |

يظهر ملخّص التشغيل، على سبيل المثال، بالشكل `12 added, 3 changed, 0 renamed, 1 deleted, 5,402 unchanged, 0 failed; 17 unresolved
relations; 340 chunks embedded` (مع `, … pending` عندما تظل بعض التضمينات مفقودة).

## المجلدات التي لا تُفهرس {#folders-that-are-not-indexed}

### سياسة المصادر {#the-source-policy}

يتحقق كل تشغيل من توافق كل مجلد مع سياسة مصادر الخادم. يُتخطّى المجلد المخالف، ويُحتفظ بفهرسه الحالي، ويُبلّغ التشغيل عن خطأ:

`Folder '<name>' is not indexed: <reason>`

| السبب | الحالة | الحل |
|---|---|---|
| *the folder overlaps the ContextIndex data directory, which is never indexed.* | المجلد هو دليل البيانات نفسه، أو يقع داخله، أو يحتوي عليه. | اختر مجلدًا خارج دليل البيانات. |
| *the folder overlaps a protected location of the ContextIndex installation, which is never indexed.* | مجلد البرنامج، أو قاعدة بيانات خارج دليل البيانات، أو النسخ الاحتياطية، أو الشهادات. | اختر مجلدًا آخر. |
| *central deployments index only folders under ContextIndex:AllowedSourceRoots, and no roots are configured.* | الوضع المركزي دون جذور للمصادر. | يضبط المسؤول `ContextIndex:AllowedSourceRoots` ويعيد تشغيل الخادم. |
| *the folder is not inside an allowed source root (ContextIndex:AllowedSourceRoots).* | يقع المجلد خارج جميع الجذور المضبوطة. | أضف جذرًا (مثل `ContextIndex__AllowedSourceRoots__1=/srv/docs`) وأعد التشغيل، أو انقل المجلد. |
| *the folder is a link whose target is outside the allowed source roots (ContextIndex:AllowedSourceRoots).* | يشير رابط رمزي أو نقطة وصل إلى موقع خارج الجذور. | سجّل الهدف داخل جذر، أو أضف الهدف بوصفه جذرًا. |
| *network (UNC) paths are only accepted under an explicitly allowed UNC root (ContextIndex:AllowedSourceRoots).* | `\\server\share\…` دون جذر مطابق. | أضف المجلد المشترك بوصفه جذرًا (`ContextIndex__AllowedSourceRoots__2=\\fileserver\docs`). |
| *the folder is not on a local fixed drive and no source roots (ContextIndex:AllowedSourceRoots) are configured.* | Windows، الوضع المحلي: محرك أقراص شبكي أو ضوئي أو غير معروف. | أضف محرك الأقراص أو المجلد بوصفه جذرًا، أو انسخ المصادر إلى محرك أقراص محلي. |
| *the remote host is not allowed (ContextIndex:Git:AllowedRemoteHosts).* | نسخة مرآتية بعيدة على مضيف غير مُدرج. | أضف المضيف إلى `ContextIndex:Git:AllowedRemoteHosts`. |
| *device paths (\\?\…, \\.\…) are not accepted. …* | مسار جهاز في Windows. | أدخل مسار محرك أقراص (`C:\…`) أو مسار UNC. |
| *the path cannot be resolved by the server: a symbolic link or junction in it is broken or not accessible. …* | رابط معطّل في المسار. | أصلح الرابط أو سجّل هدفه مباشرةً. |

تُقرأ الجذور عند بدء التشغيل: أعد التشغيل بعد تغييرها. تعرض **الإدارة ← التشخيص ← سياسة مجلدات المصادر** كل مجلد مسجّل يخالف السياسة (<span class="ci-ui">… مجلدات مسجَّلة تخالف سياسة المصادر ولا تُفهرس</span>)، مع مفتاح الإعداد الذي يسمح به. أما المواقع التي لا يمكن السماح بها بأي إعداد فتظهر لها الرسالة <span class="ci-ui" data-key="SourcePolicyNotFixable">لا يمكن للإعدادات السماح بهذا الموقع: غيّر مسار المجلد أو أزل المجلد.</span>

### المجلد مفقود أو يتعذّر قراءته {#the-folder-is-missing-or-unreadable}

| الرسالة | السبب | الحل |
|---|---|---|
| `No source connector can read folder '<name>'.` | لم يعد المجلد موجودًا على الخادم (حُذف، أو أُعيدت تسميته، أو لم يُركَّب محرك الأقراص أو المجلد المشترك، أو لم تُركَّب وحدة تخزين Docker)، أو أن وضع Git فيه يتطلب Git وهو غير مثبّت. | استعد المجلد أو ركّبه، أو صحّح مساره، أو ثبّت Git. يُحتفظ بفهرس المجلد الحالي. |
| `Scanning '<name>' failed after <n> attempt(s): <message>` | فشل سرد محتويات المجلد بعد إعادة المحاولة (3 محاولات افتراضيًا). | اقرأ الرسالة الداخلية (أدناه). |
| `Cannot read directory '<path>': Access to the path '…' is denied.` (تحذير) | لا يوجد إذن قراءة لمجلد فرعي. | امنح الحساب الذي يشغّل ContextIndex حق الوصول للقراءة. ما دام الفحص غير مكتمل، **لا** تُزال الملفات المفقودة من الفهرس: `The scan was incomplete; <n> missing file(s) were kept in the index for safety.` |
| `Could not read file: …` (خطأ، مع عدد المحاولات) | تعذّرت قراءة ملف، مثلًا لأن برنامجًا آخر يقفله أو لعدم توفّر الإذن. تظل نسخته السابقة قابلة للبحث. | أصلح الإذن؛ يعيد التشغيل التالي المحاولة. |
| `The project has no enabled source folders.` | جميع المجلدات معطّلة، أو لا توجد مجلدات. | أضف مجلدًا أو فعّله (<span class="ci-ui" data-key="NoFoldersHint">أضف مجلد مصدر واحدًا على الأقل لفهرسة هذا المشروع.</span>). |

عند حفظ مجلد، يُفحص المسار: <span class="ci-msg" data-key="SourcePathDoesNotExist">المجلد غير موجود أو لا يستطيع الخادم الوصول إليه.</span>
تذكّر أن المسار يقع **على الخادم** (في Docker: المسار داخل الحاوية، `/sources/...`). لا يفحص ContextIndex المجلد قبل الحفظ: <span class="ci-ui" data-key="NoDryRunHint">لا يفحص ContextIndex المجلدات قبل الحفظ، بل يعرض أول تشغيل للفهرسة أعداد الملفات والملفات المتخطاة والأخطاء.</span>

### Git {#git}

| الرسالة | السبب | الحل |
|---|---|---|
| `Git is not installed or not on PATH.`، أو في السجل `Git is not available; Git-aware indexing falls back to file-system enumeration.` | Git غير موجود. تُقرأ مجلدات أشجار العمل بوصفها مجلدات عادية؛ ولا يمكن قراءة المجلدات ذات مرجع Git أو نسخة مرآتية بعيدة. | ثبّت Git وأضفه إلى `PATH` للحساب الذي يشغّل ContextIndex (ويشمل ذلك الخدمات ووكلاء التشغيل (launch agents)). |
| لا تظهر مؤشرات الفرع أو الإيداع أو التغييرات غير المودَعة للمستودع | يرفض Git المستودع لأنه مملوك لمستخدم آخر (*dubious ownership*)؛ ويُقرأ المجلد في صورة ملفات عادية. | شغّل ContextIndex بحساب المالك، أو اضبط `CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES=true` للمستودعات الموثوقة. |
| `Git ref '<ref>' was not found: …` | الفرع أو الوسم أو الإيداع غير موجود (أو رفض Git المستودع، راجع أعلاه). | صحّح المرجع؛ واجلبه إلى المستودع. |
| `'<path>' is no longer a Git working tree.` | أُزيل مجلد `.git` أو نُقل. | أصلح المستودع، أو اضبط وضع Git على <span class="ci-ui" data-key="GitModeNone">نظام الملفات فقط</span>. |
| `Cloning the remote mirror failed: …` | URL غير صحيح، أو لا يوجد اتصال بالشبكة، أو فشلت المصادقة. لا يطلب ContextIndex بيانات الاعتماد مطلقًا (لا مطالبات ولا وكيل SSH). | استخدم URL دون بيانات اعتماد مضمّنة، واضبط مفتاح SSH باستخدام `ContextIndex:Git:SshCommand` (مثل `ssh -i /keys/deploy -o IdentitiesOnly=yes -o BatchMode=yes`)، واسمح بالمضيف. |
| `Fetching the remote mirror failed; indexing the last fetched state: …` (تحذير) | تعذّر الوصول إلى المستودع البعيد هذه المرة. | تُفهرس آخر حالة جُلبت؛ أصلح الاتصال بالشبكة أو بيانات الاعتماد. |
| `git … exceeded <n> s.` | استغرق Git أكثر من 5 دقائق (لسرد المحتويات) أو 30 دقيقة (للاستنساخ أو الجلب). | تحقّق من المستودع والشبكة؛ قد تحتاج المستودعات الضخمة جدًا إلى استنساخ أولي يدوي. |
| `Skipped: the project mixes worktrees or branches of one Git repository, which this server blocks.` | يمثّل مجلدان شجرتَي عمل أو فرعين مختلفين من المستودع نفسه، ويمنع ذلك إعداد <span class="ci-ui" data-key="WorktreeMixingPolicy">خلط أشجار العمل/الفروع لمستودع واحد في مشروع</span> (الإعداد الافتراضي في الوضع المركزي). | ضع كل شجرة عمل في مشروع خاص بها، أو فهرِس الفرع الآخر بوصفه لقطة (وضع Git <span class="ci-ui" data-key="GitModeRef">فرع / وسم / إيداع</span>)، أو عطّل أحد المجلدين. |

## الملفات المفقودة من الفهرس {#files-that-are-missing-from-the-index}

معظم الاستثناءات مقصودة ولا تظهر لها رسائل. تحقّق منها بهذا الترتيب:

| السبب | التفاصيل | ما عليك تغييره |
|---|---|---|
| الامتداد غير مضمَّن | مجلدات التوثيق: `.md .markdown .txt .html .htm .mmd .mermaid .svg` و`.sql`. مجلدات الكود البرمجي: امتدادات ملفات الكود والإعدادات للغات المدعومة، إضافةً إلى `.md .markdown .txt`. لا تُضمَّن `.xml` و`.pdf` و`.docx` و`.rst` و`.adoc` افتراضيًا. تحل قائمة <span class="ci-ui" data-key="IncludeExtensions">الامتدادات المضمَّنة</span> في المجلد محل القيم الافتراضية بالكامل. | الإدارة ← الإعدادات: <span class="ci-ui" data-key="DocumentationExtensions">امتدادات ملفات التوثيق</span>، و<span class="ci-ui" data-key="CodeExtensions">امتدادات ملفات الكود البرمجي</span>؛ أو قائمة المجلد؛ أو نوع المجلد <span class="ci-ui" data-key="KindMixed">مختلط</span>. |
| يوجد نمط استثناء مطابق | تستثني <span class="ci-ui" data-key="GlobalExcludePatterns">أنماط الاستثناء العامة</span> المجلدات `.git/ .vs/ .idea/ .vscode/ bin/ obj/ node_modules/ build/ dist/ out/ target/ coverage/ vendor/ .venv/ __pycache__/` وغيرها، إضافةً إلى الملفات المولّدة وملفات القفل (`*.min.js`، و`*.g.cs`، و`*.Designer.cs`، و`*.lock`، و`package-lock.json`، و`go.sum`، …). | أزل النمط ضمن الإعدادات، أو تحقّق من <span class="ci-ui" data-key="ExcludePatterns">أنماط الاستثناء</span> في المجلد. |
| `.gitignore` | عند تفعيل <span class="ci-ui" data-key="RespectGitIgnore">احترام .gitignore</span> (مفعَّل افتراضيًا)، لا تُفهرس الملفات التي يتجاهلها Git. تُفهرس الملفات المتتبَّعة حتى إن طابقت `.gitignore`. | عطّل هذا الإعداد للمجلد إذا كنت بحاجة إلى الملفات المتجاهَلة. |
| كبير جدًا | تُتخطّى الملفات التي يتجاوز حجمها <span class="ci-ui" data-key="MaxFileSizeKb">الحد الأقصى لحجم الملف (KB)</span> الساري (حدّ المجلد، وإلا فحدّ المشروع، وإلا فالقيمة الافتراضية للخادم البالغة 256 MB؛ وبحد أقصى 4 GB) ويُبلَّغ عنها: تشخيص تحذيري *Skipped: … is larger than the maximum file size of …* وإدخال ضمن <span class="ci-ui" data-key="FileLimitsTitle">الملفات المتخطّاة والمقيَّدة</span> في صفحة التشغيل وفي علامة تبويب الجودة للمشروع. يُزال الملف الذي ينمو حجمه ليتجاوز الحد من الفهرس في التشغيل التالي. | <span class="ci-ui">رفع الحد إلى …</span> بجانب المجلد (بنقرة واحدة، ويُسجَّل في سجل التدقيق)، أو الحدود في صفحة المشروع وضمن الإعدادات. راجع [الملفات الكبيرة](../user-guide/large-files.md). |
| ملف يحتوي على أسرار | لا تُفهرس **مطلقًا** ملفات `.env` و`.env.*` (باستثناء القوالب مثل `.env.example`)، والمفاتيح والشهادات (`.pem`، و`.key`، و`.pfx`، و`.p12`، …)، وملفات بيانات الاعتماد (`credentials.json`، و`.npmrc`، و`.pypirc`، و`nuget.config`، و`kubeconfig`، …)، وأي شيء داخل `.ssh/ .gnupg/ .aws/ .azure/ .kube/ .m2/`، وملفات الإعدادات التي يحتوي اسمها على *secret*. | غير قابل للضبط، بحكم التصميم. |
| ملف ثنائي أو مولَّد | *Skipped binary file.* (بايت NUL أو عدد كبير من محارف التحكّم في البداية) و*Skipped generated file.* (علامات مثل `<auto-generated`، و`@generated`، و`Code generated by`، و`DO NOT EDIT`) تشخيصات من مستوى معلومات، وتُسرد مع سببها ضمن <span class="ci-ui" data-key="FileLimitsTitle">الملفات المتخطّاة والمقيَّدة</span>. ويُتعرَّف على النوع من المحتوى، لا من الحجم أبدًا. | غير قابل للضبط. |
| رابط رمزي | لا تُتبَع الروابط ونقاط إعادة التحليل داخل المجلد. وتُتخطّى وحدات Git الفرعية. | سجّل هدف الرابط أو الوحدة الفرعية بوصفه مجلدًا مستقلًا. |
| لم يُفهرس بعد | الجدول مضبوط على <span class="ci-ui" data-key="IndexingModeManual">يدوي</span>، أو لم يحِن موعد الفاصل الزمني التالي. | <span class="ci-ui" data-key="IndexNow">الفهرسة الآن</span>. |

تُقرأ الملفات النصية التي لا يصحّ ترميزها بصيغة UTF-8 باستخدام Windows-1252، وتُسرد بالسبب *الترميز*. ويُبلَّغ عن كثرة الأنماط أو الأنماط غير الصالحة بالرسالة
`Invalid pattern '<pattern>': <reason>`.

## البحث الدلالي لا يعثر على شيء جديد {#semantic-search-finds-nothing-new}

تُحسب التضمينات بعد فهرسة الملفات. لا تؤدي المشكلات في هذه المرحلة إلى فشل التشغيل مطلقًا؛ يظل البحث بالكلمات المفتاحية يعمل، وتبقى المقاطع في حالة *معلّق*:

| الرسالة (تشخيص أو إشعار) | السبب | الحل |
|---|---|---|
| `Semantic search is disabled for this project (no embedding profile).` | ليس للمشروع ملف تعريفي للتضمين. | اختر ملفًا تعريفيًا للمشروع. |
| `Embedding model unavailable: Model files for '<model>' are not installed. …` | لم يُنزَّل النموذج مطلقًا، أو حُذف. | نزّله ضمن الذكاء الاصطناعي ← النماذج والتضمينات، أو باستخدام `contextindex models download <model>`. تُعاد فهرسة المشاريع تلقائيًا بعد التنزيل. |
| `Embedding failed: …` | فشل النموذج في معالجة دفعة (مثلًا بسبب نفاد الذاكرة). | اقرأ الرسالة؛ خفّض الحمل الآخر؛ وأعد الفهرسة. |
| `<endpoint> is not reachable or the model '<model>' is not available: …` | خادم تضمين خارجي (Ollama أو متوافق مع OpenAI) متوقف عن العمل. | شغّله، أو غيّر الملف التعريفي. |
| <span class="ci-ui">نموذج التضمين "…" غير متاح</span>: *يعود البحث الدلالي إلى البحث بالكلمات المفتاحية، ولا تُحسب تضمينات المقاطع الجديدة.* | الحالة نفسها، في إشعار. | كما سبق. |

يؤدي تغيير نموذج المشروع أو ملفه التعريفي إلى إعادة تضمين المشروع بأكمله في تشغيله التالي (<span class="ci-ui" data-key="EmbeddingProfileHint">يؤدي تغيير النموذج إلى إعادة تضمين المشروع في تشغيل الفهرسة التالي.</span>)؛ ولا تُخلط متجهات النماذج المختلفة مطلقًا.

## يبقى في قائمة الانتظار {#stays-queued}

| السبب | كيفية التعرّف عليه | الحل |
|---|---|---|
| عملية أخرى تفهرس المشروع | يحتفظ CLI (`contextindex index`) أو مضيف ويب آخر يستخدم دليل البيانات نفسه بقفل المشروع. ينتظر التشغيل ويعيد المحاولة كل 15 ثانية (السجل: `Project … is being indexed by another process; run … waits`). | انتظر انتهاء العملية الأخرى، أو أوقفها. |
| تشغيلات كثيرة في آن واحد | تُفهرس المشاريع بالتوازي ضمن عدد محدود فقط (`ContextIndex:Monitoring:Budgets:MaxConcurrentIndexingRuns`). | انتظر، أو ارفع الحد. |
| لا يمكن الكتابة في مجلد `locks` | يظل التشغيل في الانتظار إلى أجل غير مسمى، كما لو أن عملية أخرى تحتفظ بالقفل. | امنح الحساب إذن الكتابة في `<data>/locks`. |

القفل ملف لكل مشروع في `<data>/locks`. يحرره نظام التشغيل عند انتهاء العملية، لذلك لا تترك العملية التي تتعطل قفلًا عالقًا أبدًا.

## يستغرق التشغيل وقتًا طويلًا جدًا أو يبدو متوقفًا عن الاستجابة {#a-run-takes-very-long-or-seems-to-hang}

لا يوجد حد زمني للتشغيل بأكمله، لكنّ لأجزائه حدودًا: يتوقف المحلّل بعد 60 ثانية لكل ملف
(`Analyzer '<id>' timed out after 60 s.`)، ويُوقف مؤقتًا لبقية التشغيل بعد 25 إخفاقًا متتاليًا
(`Analyzer '<id>' is disabled for this run after repeated failures.`، ويظهر بالحالة <span class="ci-ui" data-key="CircuitOpen">متوقف مؤقتًا (إخفاقات متكررة)</span>)؛
وتتوقف أوامر Git بعد 5 أو 30 دقيقة.

- **يستغرق التشغيل الأول لمستودع كبير** عدة دقائق (وفق القياس: نحو 3 دقائق لـ 5,500 ملف دون تضمينات)، إضافةً إلى وقت إنشاء التضمينات. لا تقرأ التشغيلات اللاحقة إلا التغييرات.
- **حد CPU**: لا تتجاوز الفهرسة <span class="ci-ui" data-key="IndexingMaxCpuPercent">حد استخدام المعالج للفهرسة</span> (الافتراضي 50 % من مؤشرات ترابط المعالج،
  الإدارة ← الإعدادات). ارفعه لتسريع الفهرسة على جهاز لا تعمل عليه.
- **حلول C# الكبيرة**: يُحلّل كود C# الضخم جدًا على مستوى البنية النحوية فقط (`C# corpus too large for semantic analysis …`)، وهذا أسرع.
- **ألغِ** التشغيل باستخدام <span class="ci-ui" data-key="CancelRun">إلغاء التشغيل</span> في سجل التشغيلات؛ وسيتوقف عند الملف التالي.

## علاقات مفقودة مع مشروع مرتبط {#linked-project-relations}

يستطيع مكوّن إضافي للتحليل إنشاء علاقات مع مشروع مرتبط. وعندما يتعذر ذلك، يذكر تشخيص التشغيل السبب
([العلاقات المُسقَطة](../developer-guide/analyzers#dropped-relations)):

| التشخيص | السبب | الحل |
|---|---|---|
| <span class="ci-msg" data-key="Svc_RelationTargetProjectRejected">تم تجاوز العلاقة لأن معرّف المشروع المستهدف «…» غير صالح أو لأن المشروع غير مرتبط مباشرةً بالمشروع الذي أصدر العلاقة.</span> | سمّى المحلّل مشروعًا غير مرتبط بهذا المشروع. | اربط المشروع، أو صحّح المحلّل. |
| <span class="ci-msg" data-key="Svc_RelationsDroppedTargetMissing">تم إسقاط … من العلاقات: مفتاح الهدف غير موجود في المشروع المرتبط.</span> <span class="ci-msg" data-key="Svc_RelationsDroppedTargetMissingBy">تم إسقاط … من علاقات «…»: مفتاح الهدف غير موجود في المشروع المرتبط.</span> | لا يحتوي المشروع المرتبط على المفتاح، أو لم يُفهرس بعد. | فهرس المشروع المرتبط، ثم أعد فهرسة هذا المشروع. |

## قواعد البيانات {#databases}

| الرسالة | السبب | الحل |
|---|---|---|
| `SqliteException: SQLite Error 13: 'database or disk is full'.` | محرك الأقراص الذي يحتوي على دليل البيانات ممتلئ. | حرّر مساحة (لا تُحذف النسخ الاحتياطية القديمة في `<data>/backups` تلقائيًا أبدًا). |
| `SQLite Error 5: 'database is locked'.` | يحتفظ برنامج آخر بملف قاعدة البيانات (أداة نسخ احتياطي، أو برنامج فحص فيروسات، أو عميل مزامنة). | استثنِ دليل البيانات من هذه البرامج. |
| `The PostgreSQL knowledge database of project '<id>' is unavailable. It was not replaced by another database; check the database server and the connection profile.` | يتعذر الوصول إلى خادم PostgreSQL، أو أن الاتصال المحفوظ غير صحيح. | [فشل فحوص اتصال PostgreSQL](./postgresql-connection). |
| `The PostgreSQL database of project '<id>' cannot be opened: no PostgreSQL connection profile is configured.` | أُزيل الاتصال من اتصالات قواعد البيانات. | احفظه من جديد. |
| `Too many PostgreSQL project databases are in use at the same time; try again shortly (ContextIndex:Storage:PostgresMaxOpenDatabases).` | ظلت جميع خانات قواعد البيانات مشغولة لمدة دقيقة. | أعد المحاولة؛ وارفع الحد ضمن [ميزانية الاتصالات](../installation/postgresql#the-connection-budget). |
| `The knowledge database <db> has schema version <n>, written by a newer ContextIndex version; …` | رقّى إصدار أحدث قاعدة بيانات المشروع. | استخدم الإصدار الأحدث مجددًا، أو استعد النسخة الاحتياطية. |
| `… needs an upgrade to version <n>. This process does not upgrade databases: start the web host or run 'contextindex migrate'.` | عثر CLI على قاعدة بيانات مشروع قديمة. | شغّل مضيف الويب مرة واحدة، أو نفّذ `contextindex migrate`. |

## CLI: `contextindex index` {#the-cli-contextindex-index}

| المخرجات | رمز الخروج | المعنى |
|---|---|---|
| `Indexing <id>...` ثم `<id>: Succeeded — …` | 0 | اكتمل (تخرج الحالة `CompletedWithErrors` بالرمز 0 أيضًا). |
| `<id>: the project is being indexed by another process (e.g. the ContextIndex web host); try again later.` | 1 | يفهرس مضيف الويب المشروع حاليًا؛ وتستمر المشاريع الأخرى. |
| `<id>: Failed — …` أو `Cancelled` | 1 | راجع الرسالة. |
| `error: No projects to index. Create one with 'contextindex projects add'.` | 2 | لا يوجد مشروع (مفعَّل) في دليل البيانات هذا: تحقّق من `--data` / `ContextIndex__DataDirectory`. |
| `error: …` | 2 | خطأ في الإعدادات أو قاعدة البيانات، مثل مخطط قديم (نفّذ `contextindex migrate`). |

تظهر تشغيلات CLI في سجل التشغيلات بواجهة الويب، لكن دون عرض مباشر للتقدم. عندما يبدأ مضيف الويب بينما لا يزال تشغيل CLI جاريًا، يعيّن حالة ذلك التشغيل إلى «منقطع».

## وضع المراقبة لا يستجيب {#watch-mode-does-not-react}

- تُراقَب المجلدات فقط إذا كان وضع Git فيها «تلقائي» أو «شجرة العمل» أو «نظام الملفات فقط»؛ **لا تُراقَب مراجع Git والنسخ المرآتية البعيدة أبدًا**
  (فهي تتبع الفاصل الزمني).
- تُتجاهَل التغييرات ضمن `.git/` والملفات ذات الامتدادات غير المشمولة.
- يظهر المجلد الذي تتعذر مراقبته على صفحة المشروع ويؤدي إلى إصدار إشعار، راجع [أدناه](#watch-failed).
- قد لا تُرسِل محركات أقراص الشبكة وعمليات ربط المجلدات في Docker على Windows وmacOS أحداث التغيير. استخدم وضع «فاصل زمني» في هذه الحالات.

### فشل مراقبة التغييرات {#watch-failed}

لم يعد تعذّر مراقبة مجلد في مشروع يعمل بوضع المراقبة، أو توقف أداة مراقبته بسبب خطأ، يمرّ دون تنبيه (كانت الإصدارات السابقة تكتفي بتدوين ذلك في السجل، وتتوقف فهرسة التغييرات دون تنبيه):

- تعرض **صفحة المشروع** التحذير <span class="ci-ui" data-key="WatchProblemTitle">التغييرات غير مراقَبة.</span> مع السبب، مثل
  <span class="ci-msg">لا يمكن مراقبة التغييرات في المجلد '…': بلغ نظام التشغيل الحد الأقصى لمراقبة الملفات (Linux: ارفع fs.inotify.max_user_watches وfs.inotify.max_user_instances). إلى أن تعمل المراقبة، تُفهرس التغييرات بالتشغيل اليدوي.</span>، أو
  <span class="ci-msg">لا يمكن مراقبة التغييرات في المجلد '…': …</span> و<span class="ci-msg">توقفت مراقبة التغييرات في المجلد
  '…': …</span> مع خطأ نظام التشغيل.
- **الإشعار** <span class="ci-ui">فشلت مراقبة التغييرات في …</span> (النوع `indexing.watch_failed`، تحذير، موجّه إلى قرّاء
  المشروع): <span class="ci-ui">… المشروع في وضع المراقبة: ابدأ الفهرسة يدويًا لالتقاط التغييرات إلى أن تعمل المراقبة من جديد.</span> يُحلّ تلقائيًا بمجرد استئناف مراقبة المجلد.
- يُعاد إعداد أداة المراقبة التي توقفت في دورة المجدوِل التالية، لذلك تزول المشكلة العابرة تلقائيًا.

حتى ذلك الحين، ابدأ التشغيلات يدويًا (<span class="ci-ui" data-key="IndexNow">الفهرسة الآن</span>) أو حوّل المشروع إلى وضع *فاصل زمني*. على **Linux**،
يكون السبب المعتاد في المستودعات الكبيرة هو حد inotify في النواة: يحتاج كل مجلد خاضع للمراقبة إلى مراقب، وتحتاج كل عملية مراقبة إلى مثيل.
تحقّق من الحدود وارفعها (بصلاحيات root):

```bash
sysctl fs.inotify.max_user_watches fs.inotify.max_user_instances      # the current values
sudo sysctl -w fs.inotify.max_user_watches=524288 fs.inotify.max_user_instances=512
printf 'fs.inotify.max_user_watches=524288\nfs.inotify.max_user_instances=512\n' | sudo tee /etc/sysctl.d/90-contextindex.conf
```

تُحتسب الحدود لكل مستخدم، لذلك يتشاركها مستخدم الخدمة والبرامج الأخرى التي تعمل بالمستخدم نفسه (بيئات التطوير المتكاملة وأدوات مزامنة الملفات).
وفي الحاوية، تُطبَّق حدود المضيف.

## فهرس قديم {#a-stale-index}

<span class="ci-ui">فهرس … قديم</span>: لم ينجح أي تشغيل منذ أكثر من 72 ساعة (قابلة للإعداد) لمشروع لا يستخدم الوضع «يدوي».
تعني اللافتة <span class="ci-ui">قد يكون … قديمًا</span> أن المصادر تغيّرت بعد آخر فهرسة ناجحة. راجع التشغيلات الأخيرة للمشروع لمعرفة السبب.

## صفحات ذات صلة {#related-pages}

- [مهام الفهرسة](../user-guide/indexing-jobs)
- [المشاريع](../user-guide/projects)
- [الإعدادات](../administration/settings)
- [لا تُستخدم GPU](./gpu-not-used)، [فشل فحوص اتصال PostgreSQL](./postgresql-connection)

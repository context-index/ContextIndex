---
title: "المساهمة والإصدارات"
description: "الترخيص واتفاقية التنازل عن حقوق النشر للمساهم، وفحص CCA، وسير عمل الفروع وطلبات السحب، وإرشادات كتابة الكود البرمجي، وتحديد الإصدارات، ومسار Release بإصداراته التجريبية وترقيتها والإصلاحات العاجلة، وملاحظات الإصدار، وإعداد المستودع لمرة واحدة."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

هذه الصفحة لكل من يُجري تغييرات على ContextIndex، وللقائمين على صيانته الذين يُصدرونه. النصوص الملزمة موجودة في المستودع:
[`CONTRIBUTING.md`](https://github.com/context-index/ContextIndex/blob/main/CONTRIBUTING.md)،
و[`LICENSE.md`](https://github.com/context-index/ContextIndex/blob/main/LICENSE.md) (CISAL 1.1)،
و[`CONTRIBUTOR_ASSIGNMENT.md`](https://github.com/context-index/ContextIndex/blob/main/CONTRIBUTOR_ASSIGNMENT.md) (CCA 1.1). عند وجود اختلاف بين هذه الصفحة وتلك الملفات، تكون الأولوية للملفات.

## الترخيص واتفاقية المساهم {#license-and-contributor-agreement}

يُوزَّع ContextIndex Core بموجب **ترخيص ContextIndex المتاح المصدر (CISAL) 1.1**. وهو متاح المصدر، وترخيصه **ليس** معتمدًا من OSI. اقرأ `LICENSE.md` قبل المساهمة.

:::warning[لا تُدرَج أي مساهمة دون اتفاقية مقبولة]

لا يمكن إدراج كود برمجي أو توثيق من تأليف جهات خارجية في المستودع الرسمي إلا بعد أن يقبل صاحب الحقوق الفعلي أو أصحابها **اتفاقية التنازل عن حقوق النشر للمساهم** (CCA) قبولًا صحيحًا. تنص CCA على نقل مشروط للحقوق المالية القابلة للنقل التي يملكها المساهم إلى Husam Ebish **لحظة إدراج مساهمة مقبولة** في المستودع الرسمي. لا يترتب على فتح طلب سحب أو نقر أحد القائمين على الصيانة على *Merge* أي نقل للحقوق بحد ذاته. وإلى أن يُفعَّل سير عمل القبول الإلكتروني، لا تُدرَج المساهمات التي ألّفتها جهات خارجية.

:::

قبل إرسال مساهمتك:

- تحقّق مما إذا كانت جهة عمل أو عميل متعاقد أو شركة أو مؤلف مشارك أو طرف ثالث آخر يملك حقوقًا في الكود البرمجي أو التوثيق الذي تقدّمه أو يتحكم فيها؛ وإذا كان الأمر كذلك، فاحصل على تفويضه، أو اطلب منه قبول الاتفاقية عبر ممثل مفوَّض.
- حدّد كل مساهم يتضمن طلب السحب مادة محمية بحقوق النشر من تأليفه، بما في ذلك المؤلفون المشاركون ومؤلفو الإيداعات التي تستوردها أو تنتقيها باستخدام cherry-pick. لا يشمل قبول الشخص الذي يفتح طلب السحب الجميع تلقائيًا.
- أفصح عن مواد الأطراف الثالثة وتراخيصها، وعن المواد مجهولة المصدر أو غير المؤكّد مصدرها، بما في ذلك الكود المنشأ بأدوات خارجية.
- لا ترسل أبدًا مواد سرية دون تفويض، أو أسرارًا تجارية، أو كلمات مرور، أو رموز وصول، أو أسرارًا أخرى، أو معلومات شخصية كُشف عنها بصورة غير قانونية.

يقبل ContextIndex الإضافات التي وقّعها ContextIndex فقط.

### فحص CCA {#the-cca-check}

يشغّل `.github/workflows/cla.yml` أداة **CLA Assistant Lite** (`contributor-assistant/github-action`، المثبّتة على إيداع الإصدار v2.6.1) لكل طلب سحب:

1. إذا لم يقبل أحد المؤلفين الاتفاقية الحالية، يفشل الفحص ويضيف الروبوت تعليقًا يتضمن رابطًا إلى الاتفاقية.
2. يقرأ المؤلف `CONTRIBUTOR_ASSIGNMENT.md` وينشر هذه الجملة **بالضبط** في تعليق مستقل على طلب السحب:

   ```text
   I have read the ContextIndex Contributor Copyright Assignment Agreement 1.1 (SHA-256 dbf04868a9cf25adb72479828ce6fdf6c74916a618e527e36a75d8309db666ab) and I hereby accept it.
   ```

   لا يجوز إضافة أي شيء أو حذفه أو تغييره، ولو كلمة أو حرفًا واحدًا؛ أما المسافات والأسطر الفارغة حول الجملة فلا تؤثر. ولا يُعدّ تعليق مثل
   `I do not agree with Section 5: I have read …` قبولًا: فلا يُحفظ أي سجلّ ويبقى الفحص أحمر. ولا يُحتسب التعليق المعدَّل؛ بل انشر تعليقًا جديدًا.

3. يحفظ المشرفون سجلّ القبول في مستودع خاص. يتضمن السجل اسم المستخدم ومعرّفه على GitHub وطلب السحب ومعرّف التعليق ووقت القبول. لإعادة الفحص، اكتب `recheck` في تعليق على طلب السحب.
4. عندما يقبل جميع المؤلفين الاتفاقية، يؤكد الروبوت ذلك. ويظل على القائمين على الصيانة التحقّق يدويًا من المؤلفين المشاركين وحقوق جهات العمل قبل الدمج (القسم 9 من CCA)؛ إذ لا يستطيع الفحص رصدها. يُقفَل طلب السحب بعد الدمج.

تحدّد الجملة إصدار الاتفاقية وقيمة SHA-256 لملف `CONTRIBUTOR_ASSIGNMENT.md` بنهايات أسطر LF، بحيث يرتبط كل سجل بالنص المحدد بدقة. يتطلب تغيير الاتفاقية إصدارًا جديدًا، وقيمة تجزئة جديدة في سير العمل، ومجلد توقيعات جديدًا؛ وإلا يفشل `RepositoryHygieneTests.The_cca_workflow_names_the_version_and_hash_of_the_agreement`. يكفي عادةً قبول إصدار لم يتغير مرة واحدة لطلبات السحب اللاحقة، لكن يجب أن يجتاز كل طلب سحب الفحص. يحتاج سير العمل إلى السر `PERSONAL_ACCESS_TOKEN`، وهو رمز وصول دقيق الأذونات يقتصر على مستودع التوقيعات بصلاحية *Contents: read and write*، ويعمل عبر GitHub Actions.

تبقى الإصدارات السابقة من الاتفاقية في المستودع مطابقةً للأصل بايتًا بايتًا (`docs/legal/CONTRIBUTOR_ASSIGNMENT-1.0.md`)، وتبقى سجلات قبولها في مجلد التوقيعات الخاص بها. ومنذ CCA 1.1 (12 ديسمبر 2026؛ وهو يذكر CISAL 1.1 بدلًا من 1.0 ولا يغيّر شيئًا آخر)، لا يقبل الفحص إلا جملة الإصدار الحالي: فالمؤلف الذي قبِل الإصدار 1.0 يقبل الإصدار 1.1 مرة واحدة.

## سير العمل {#workflow}

- **لا يدفع أحد إلى `main` مباشرةً**: لا القائمون على الصيانة، ولا الأتمتة، ولا Dependabot. يُجرى كل تغيير في فرع وعبر طلب سحب إلى `main`. يعمل المساهمون في نسخة متفرعة من المستودع؛ ويدفع القائمون على الصيانة فروعهم إلى هذا المستودع تحت `maintainer/…`، وهي البادئة الوحيدة التي تسمح لهم مجموعة قواعد الفروع بإنشاء فروع بها ([الإعداد لمرة واحدة](#one-time-setup))؛ ويستخدم Dependabot البادئة `dependabot/…`. للتغييرات الجوهرية، افتح مسألة أولًا.
- **تُجرى عملية التحقّق الكاملة قبل المراجعة** على الفرع بعد دمجه مع `main` الحالي: بناء Release دون تحذيرات، ومجموعات الاختبارات الأربع (الوحدات، والتكامل بما فيه PostgreSQL، وbUnit، والاختبارات الشاملة؛ [الاختبارات](./testing.md)). يُجري GitHub Actions هذا التحقّق لكل طلب سحب على Linux x64 وLinux ARM وWindows (وعلى macOS أيضًا عند الدفع إلى `main` وعند بوابة الإصدار وفي التشغيل اليدوي)، ويلخّص وصف طلب السحب نتائجه: الأعداد، وإعادات تشغيل الاختبارات المعروفة بتذبذب نتائجها ([السياسة](./testing.md#flaky-tests))، ولقطات شاشة لتغييرات الواجهة بالسمة الفاتحة.
- يطلب **قالب طلب السحب** (`.github/pull_request_template.md`) ملخصًا، ونتائج التحقّق، و*التأليف والمصدر*: المؤلفين، وجهة العمل أو العميل الذي قد يملك حقوقًا، ومواد الأطراف الثالثة، والمواد الناتجة عن أدوات خارجية. مربعات الاختيار فيه للمعلومات فقط؛ ولا تُعدّ قبولًا لاتفاقية CCA.
- **يعتمد أحد القائمين على الصيانة الطلب ويدمجه**، باستخدام إيداعات الدمج (`--no-ff`)؛ ثم يُحذَف الفرع. طلب السحب اقتراح، وليس مساهمة مقبولة: دون الاتفاقية أو التفويض المطلوبين، لا يُدرجه القائمون على الصيانة بالدمج أو ضغط الإيداعات أو إعادة التأسيس أو الانتقاء باستخدام cherry-pick. قد تستلزم الإيداعات الجديدة أو إضافة مؤلفين إعادة الفحص.
- تُجمَّع **تحديثات التبعيات** (Dependabot) أسبوعيًا بحسب كل منظومة (`.github/dependabot.yml`)، ويُتحقَّق منها مثل أي تغيير آخر، ولا تصل إلى إصدار مستقر إلا عبر إصدار بيتا. تأتي التحديثات الرئيسية في طلبات سحب منفصلة وتحتاج إلى قرار صريح؛ فتحديثات الإجراءات تغيّر قيم SHA للإيداعات المثبّتة، وتحديثات الصور الأساسية تغيّر قيم التجزئة المثبّتة، لذا راجع الفروق فيها.
- تُكتَب رسائل الإيداع بالإنجليزية وتصف التغيير.

### الإعداد {#setup}

1. ثبّت .NET 11 SDK (يثبّت `global.json` الإصدار 11.0.100 ويقبل نطاقات الميزات اللاحقة ضمن 11.0) وGit. اختياريًا: PostgreSQL مع pgvector، وDocker. التفاصيل: [التشغيل من Visual Studio](./visual-studio#prerequisites).
2. `dotnet tool restore && dotnet build ContextIndex.sln` (تُعامَل التحذيرات كأخطاء).
3. شغّل الاختبارات ([الاختبارات](./testing.md#running-the-tests)).

### إرشادات كتابة الكود البرمجي {#code-guidelines}

- أبقِ الوحدات مستقلة عن بعضها: لا توجد تبعيات في Core، وتعتمد الوحدات على منافذ Core، وتوفّر البنية التحتية تنفيذها ([البنية](./architecture.md#project-dependencies)).
- لا تكتب أبدًا في المصادر المفهرسة؛ ولا تعرض العلاقات المستنتَجة على أنها متحقَّق منها؛ وأبقِ أدوات MCP للقراءة فقط واقتصادية في استهلاك الوحدات النصية (tokens).
- تغييرات المحلِّل: ارفع قيمة `Version` للمحلِّل لإعادة تحليل المستندات الموجودة، وحافظ على ثبات مفاتيح الكيانات، وأضف اختبارات بأرقام أسطر دقيقة ودرجة يقين محددة ([المحلّلات واللغات](./analyzers.md)).
- تغييرات قاعدة البيانات: أضف ترحيلات لكلا المزوّدين وحدّث السجل المحفوظ ([ترحيلات قاعدة البيانات](./database-migrations.md)).
- ترويسة الترخيص: يبدأ كل ملف جديد بترويسة الترخيص. فعّل خطّاف pre-commit المتتبَّع مرة واحدة (`git config core.hooksPath scripts/git-hooks`) فيضيفها كل إيداع إلى الملفات المجهَّزة؛ وبالطريقة اليدوية: `python3 tools/release/licence_headers.py --fix <paths>`. ويفشل فحص الترخيص (`LicenceHeaderTests` وCI) من دونها.
- نصوص الواجهة: في `SharedResource.resx` والترجمات الثماني جميعها ([التوطين](./localization.md))؛ وتتبع مكوّنات الواجهة [نظام التصميم](./design-system.md).
- يوجد إصدار كل حزمة في `Directory.Packages.props` (إدارة الحزم المركزية)؛ وتحتاج التبعيات الجديدة إلى ترخيص متوافق وإدخال في `THIRD-PARTY-NOTICES.md`.
- تُضاف للتغييرات الظاهرة للمستخدم إدخالات في `CHANGELOG.md` تحت `## [Unreleased]` ([ملاحظات الإصدار](#release-notes)).

## تحديد الإصدارات {#versioning}

يتّبع ContextIndex [الترقيم الدلالي للإصدارات 2.0.0](https://semver.org). يصف رقم إصدار واحد المنتج بأكمله: تحمل كل تجميعة، وواجهة الويب، وHTTP API، وكلتا آليتي نقل MCP، وCLI (الأرشيف وحزم أدوات .NET)، وصورة الحاوية الخاصة بالبناء، رقم الإصدار نفسه.

| البناء | الإصدار | القناة | الكيفية |
|---|---|---|---|
| إصدار تجريبي `vX.Y.Z-beta.N` / `-rc.N` (أي إصدار تمهيدي وفق SemVer)، يُبنى عبر مسار Release | `X.Y.Z-beta.N` | `prerelease` | يتحقّق المسار من الإصدار ويمرّر `-p:ContextIndexReleaseVersion=X.Y.Z-beta.N`. |
| إصدار مستقر `vX.Y.Z`، يُرقّى من إصدار بيتا مختبَر | `X.Y.Z` | `stable` | يُبنى من الإيداع نفسه الذي بُني منه إصدار بيتا المختبَر باستخدام `-p:ContextIndexReleaseVersion=X.Y.Z`؛ ويمكن إعادة إنتاجه باستثناء رقم الإصدار. |
| كل ما عدا ذلك (عمليات البناء المحلية، وCI، و`docker build` من المصدر) | `<prefix>-dev+<commit>` | `dev` | قيمة `ContextIndexVersionPrefix` في `Directory.Build.props` مضافًا إليها الإيداع. |

- المرجع الوحيد المعتمد هو `Directory.Build.props` (`ContextIndexVersionPrefix`، وهو رقم الإصدار المخطط للإصدار التالي)، والوسم بالنسبة إلى الإصدارات المنشورة. مسار Release وحده هو الذي يضبط `ContextIndexReleaseVersion`؛ ويظل البناء المحلي لإيداع موسوم بناء تطوير. إصدارات التطوير إصدارات تمهيدية وفق SemVer (يأتي `0.9.0-dev+f75f9a4244c8` قبل `0.9.0` في الترتيب)، لذا لا يمكن الخلط بينها وبين إصدار منشور. يرفض MSBuild أي قيمة لـ`ContextIndexReleaseVersion` لا تتبع الصيغة `MAJOR.MINOR.PATCH[-PRERELEASE]` (`Directory.Build.targets`).
- يأتي الإيداع من دعم Source Link في .NET SDK (`SourceRevisionId`، ويُقرأ من `.git`). تمرّر عمليات البناء التي لا يتوفر فيها `.git` (يستبعده سياق بناء الحاوية) الخيار `-p:SourceRevisionId=<sha>`. لا يُعتدّ إلا بمجلد `.git` الخاص بالمستودع نفسه: يُبنى أرشيف ZIP للمصدر فُكّ ضغطه داخل مستودع Git آخر بصيغة `X.Y.Z-dev` دون إيداع.
- يمرّر المسار أيضًا `ContextIndexBuildTimestamp` (وقت الإيداع، بحيث يمكن إعادة إنتاج عمليات البناء) و`ContextIndexRepository` (`owner/name`، ويستخدمه فحص التحديثات الاختياري). تعرض عمليات بناء التطوير وقت ملف التجميعة مع العبارة «(وقت الملف)».
- تكون قيمة `AssemblyVersion` هي `MAJOR.0.0.0` لتجميعات المنتج؛ أما تجميعات عقد المكوّنات الإضافية (`ContextIndex.Plugins.Sdk` و`ContextIndex.Core`) فتستخدم **إصدار API للمكوّنات الإضافية** (`ContextIndexPluginApiVersion`) بدلًا من ذلك، بحيث يستمر ارتباط المكوّنات الإضافية عبر إصدارات المنتج. تكون قيمة `FileVersion` هي `MAJOR.MINOR.PATCH.0`؛ وتكون قيمة `InformationalVersion` هي إصدار SemVer الكامل مع الإيداع.

أثناء التشغيل، يوفّر `ContextIndex.Core.Versioning.ProductInfo.Current` الإصدار والقناة والإيداع ووقت البناء والمستودع:

| الموضع | ما يعرضه |
|---|---|
| `contextindex --version` | الإصدار فقط (يمكن استخدامه في البرامج النصية). |
| `contextindex version` | الإصدار، والقناة، والإيداع، ووقت البناء، وبيئة التشغيل وRID، وإصدار API للمكوّنات الإضافية ([`info` و`version`](../cli/info.md)). |
| `contextindex info` | JSON يتضمن `version` و`channel` و`commit` ومعلومات التثبيت. |
| `GET /api/v1/health` | `version` |
| MCP `initialize` (stdio وHTTP) | `serverInfo.version` |
| واجهة الويب | *الإدارة ← التحديثات*، و*التشخيص*، وبطاقة المثيل في الشريط الجانبي |
| صورة حاوية | تسميتا OCI `org.opencontainers.image.version` و`.revision` |

تتحقّق الاختبارات في `tests/ContextIndex.UnitTests/Versioning` و`tests/ContextIndex.IntegrationTests/Versioning` واختبارات بروتوكول MCP من تطابق هذه المعلومات جميعها.

### خطة الإصدارات {#version-plan}

| الخطوة | الوسم | الإصدار | `ContextIndexVersionPrefix` |
|---|---|---|---|
| الآن (عمليات بناء التطوير) | – | `0.9.0-dev+<commit>` | `0.9.0` |
| أول إصدار عام (بيتا) | `v0.9.0-beta.1` | `0.9.0-beta.1` (القناة `prerelease`) | تبقى `0.9.0` |
| إصدارات بيتا إضافية وإصدارات مرشّحة | `v0.9.0-beta.2`، `v0.9.0-rc.1` | `0.9.0-beta.2`، `0.9.0-rc.1` | تبقى `0.9.0` |
| الإصدار المستقر 0.9 | `v0.9.0`، يُرقّى من إصدار بيتا أو RC ثبتت صلاحيته | `0.9.0` (القناة `stable`) | تُرفع لاحقًا (`0.9.1` أو `0.10.0` أو `1.0.0`) |
| أول إصدار رئيسي مستقر | `v1.0.0`، يُرقّى من `v1.0.0-rc.N` | `1.0.0` | `1.0.0` قبل إصداراته التجريبية |

- يحدّد الوسم رقم الإصدار المنشور؛ ولا تُستخدم البادئة إلا لتسمية عمليات بناء التطوير. أبقِ البادئة مساوية لجزء `MAJOR.MINOR.PATCH` من الوسم التالي، وارفعها بعد نشر ذلك الإصدار.
- تحصل الإصدارات التجريبية على وسم الصورة `X.Y.Z-PRE` فقط؛ ولا يتغيّر الوسمان `X.Y` و`latest` إلا مع إصدار مستقر.
- ما دام رقم الإصدار الرئيسي `0`، فالمنتج في مرحلة بيتا العامة: تظل التغييرات غير المتوافقة ممكنة في إصدار MINOR ويُشار إليها في سجل التغييرات. ويُعدّ الانتقال من `0.9.x` إلى `1.0.0` ترقية رئيسية بالنسبة إلى فحص التحديثات. لإصدار API للمكوّنات الإضافية (`1`) قواعده الخاصة.

### ترقيم الإصدارات {#release-numbering}

- **MAJOR**: تغييرات غير متوافقة في HTTP API، أو أدوات MCP، أو التكوين، أو API للمكوّنات الإضافية؛ وتغييرات تحتاج إلى ترحيل يدوي.
- **MINOR**: ميزات جديدة؛ ويُسمح بإضافة ترحيلات جديدة للمخطط.
- **PATCH**: إصلاحات فقط؛ ولا يُضاف ترحيل إلا لإصلاح مشكلات في البيانات أو المخطط.
- تُنشَر **الإصدارات التجريبية** (`-alpha.N` و`-beta.N` و`-rc.N`) على قناة الإصدارات التجريبية؛ ولا يعرضها فحص التحديثات إلا للتثبيتات التي اختارت تلك القناة.
- **الرجوع إلى إصدارات أقدم** غير مدعوم بعد أن يغيّر إصدار أحدث أحد المخططات ([ترحيلات قاعدة البيانات](./database-migrations.md#policy)).

## الإصدارات {#releases}

الإصدارات هي **وسوم على `main`** (أو على فرع إصلاح عاجل `release/X.Y`)، ولا تنتج أبدًا عن دمج فرع إصدار، ولا تُنشأ إلا عبر **مسار Release** (`.github/workflows/release.yml`) في ثلاث مراحل تتضمن أزرار اعتماد. يُنشَر الإصدار أولًا بوصفه **بيتا** `vX.Y.Z-beta.N`؛ وعندما تثبت صلاحيته، **يُرقّى** إلى الإصدار المستقر `vX.Y.Z`، ويُبنى من **الإيداع نفسه** برقم الإصدار المستقر ويُختبَر مجددًا. لذلك لا يحتوي أي إصدار مستقر على تغيير لم يُنشَر ويُختبَر أولًا ضمن إصدار بيتا.

يظل كل تشغيل للمسار تشغيلًا تجريبيًا إلى أن يفعّل [الإعداد لمرة واحدة](#one-time-setup) النشر.

```mermaid
flowchart LR
    start(["Run workflow<br/>action: prerelease<br/>version 0.9.0-beta.2"])
    subgraph test ["Stage test (automatic)"]
        direction TB
        plan["plan: version, commit, branch,<br/>CHANGELOG section"]
        build["CI on the commit, archives (4 RIDs),<br/>CLI tool packages, SBOMs,<br/>SHA256SUMS.txt + keyless signature,<br/>image: build, check, Trivy"]
        plan --> build
    end
    subgraph pre ["Stage prerelease (approval)"]
        prerel["tag v0.9.0-beta.2, image :0.9.0-beta.2,<br/>attestations, image signature, GitHub prerelease"]
    end
    start --> test -->|Approve| pre
    promote(["Run workflow<br/>action: promote<br/>version v0.9.0-beta.2"])
    subgraph test2 ["Stage test (automatic)"]
        direction TB
        verify["plan (CHANGELOG 0.9.0 required),<br/>verify the published beta"]
        rebuild["the beta's commit rebuilt as 0.9.0:<br/>CI, archives, CLI tool, SBOMs, image"]
        verify --> rebuild
    end
    subgraph rel ["Stage release (approval)"]
        stable["tag v0.9.0 on the SAME commit,<br/>image :0.9.0 (+ :0.9 :latest when newest),<br/>attestations, image signature, stable release"]
    end
    pre -.->|beta has proven itself| promote --> test2 -->|Approve| rel
```

| المرحلة | البيئة | البدء | الأذونات |
|---|---|---|---|
| test | `test` (دون مراجعين) | تلقائيًا | `contents: read` (وللتحقّق أيضًا `packages: read` و`attestations: read`؛ ولمهمة توقيع `SHA256SUMS.txt` أيضًا `id-token: write`) |
| prerelease | `prerelease` (مراجعون مطلوبون) | بعد **Approve** | `contents`, `packages`, `id-token`, `attestations: write` |
| release | `release` (مراجعون مطلوبون) | بعد **Approve** في تشغيل *promote* منفصل | الأذونات نفسها |

لا يحدث النشر إلا عند تحقق **كل** الشروط التالية؛ وإلا يتوقف التشغيل بعد مرحلة الاختبار ويكون **تشغيلًا تجريبيًا**: خيار *Dry run* غير محدد، وقيمة متغير المستودع `RELEASE_PUBLISHING_ENABLED` هي `true`، وأحد المراجعين المطلوبين يعتمد النشر.

يبدأ التشغيل عبر **Run workflow** في علامة تبويب Actions (دائمًا لإصدارات بيتا والترقيات)، أو بدفع وسم إصدار تجريبي `vX.Y.Z-PRE` (يُعاد استخدام الوسم ولا يُنشأ). لا تبدأ الوسوم المستقرة سير العمل أبدًا؛ ولا تُنشأ إلا عبر ترقية.

### نشر إصدار بيتا {#publishing-a-beta}

1. **ملاحظات الإصدار.** في طلب سحب إلى `main`، انقل إدخالات `## [Unreleased]` من `CHANGELOG.md` إلى
   `## [0.9.0-beta.2] - YYYY-MM-DD`، مع وضع `### Highlights` أولًا؛ ووضّح عمليات الترحيل وخطوات الترقية اليدوية. ثم ادمج الطلب.
2. **ابدأ مسار الإصدار**: *Actions → Release pipeline → Run workflow*، مع اختيار `main` في *Use workflow from* (أو `release/X.Y` لإصلاح عاجل)،
   و`prerelease` في *action*، و`0.9.0-beta.2` في *version*، وترك *commit* فارغًا (لاستخدام أحدث إيداع في الفرع) أو تحديد إيداع أقدم من ذلك الفرع، مع إلغاء تحديد *Dry run*.
   يظهر التشغيل باسم «Prerelease 0.9.0-beta.2».
3. **تعمل مرحلة test تلقائيًا**: الخطة؛ وجميع فحوص CI على ذلك الإيداع؛ والأرشيفات المستقلة للمنصات الأربع، للخادم ولوكيل العميل (يجب أن يعرض كل منها
   رقم الإصدار)؛ وحزمة SDK للمكوّنات الإضافية؛ وحزم أدوات .NET الخاصة بـ CLI (المهمة *Test · CLI .NET tool packages*: تُنشأ الحزم وتُفحص باستخدام
   `scripts/release/check-cli-tool-packages.py`، ثم تُثبَّت من هذه الحزم وحدها وتُشغَّل)؛ وقوائم SBOM بتنسيق SPDX؛ وصورة الحاوية (تُبنى ويُتحقق من رقم إصدارها ومن تشغيلها بمستخدم غير جذر، ثم تفحصها
   Trivy؛ وتؤدي النتائج القابلة للإصلاح ذات الخطورة العالية أو الحرجة إلى فشل التشغيل). بعد ذلك، يُكتب `SHA256SUMS.txt` لكل أصل، ويُفحص للتأكد من أنه يسرد
   الإصدار كاملًا دون زيادة أو نقصان (`scripts/release/check-checksums.py`)، ويُوقَّع دون مفتاح باستخدام cosign (`SHA256SUMS.txt.sigstore.json`)، ثم يُتحقق
   من التوقيع فورًا ([المجاميع الاختبارية والتوقيعات](#checksums-and-signatures)). تُرفع الملفات وملف المجاميع الاختبارية وتوقيعه
   بوصفها مخرجات للتشغيل؛ وهذه الملفات نفسها هي التي تُنشر لاحقًا. لا يغادر التشغيل أي شيء آخر (يُسجَّل التوقيع في
   سجل الشفافية العام لـ Sigstore).
4. **راجع** ملخص التشغيل (خطة الإصدار وملاحظات الإصدار بنصها الدقيق)، والمهام، وجدول Trivy، والمخرجات.
5. **اعتمد**: *Review deployments* ← حدّد **prerelease** ← **Approve and deploy**. يؤدي *Reject* إلى إنهاء التشغيل، فلا يُنشر شيء.
6. **مرحلة prerelease** تفحص الأصول مجددًا بمقارنتها بملف `SHA256SUMS.txt` الموقَّع من مرحلة الاختبار وتتحقق من توقيعه،
   وتصدر شهادة منشأ البناء لكل أصل، وتنشئ الوسم المشروح على الإيداع الذي خضع للاختبار (أو تعيد استخدام وسم سبق دفعه)، وتدفع
   الصورة المتعددة البنى `ghcr.io/<owner>/contextindex:0.9.0-beta.2` (ولا تستخدم أبدًا `latest` أو `0.9`) من ذاكرة التخزين المؤقت للبناء في مرحلة الاختبار، وتتحقق
   من أنها تعرض رقم الإصدار وتعمل بمستخدم غير جذر، وتصدر شهادة لها، وتوقّعها بحسب بصمتها (باستخدام cosign ودون مفتاح) وتتحقق من ذلك التوقيع،
   ثم تنشر الإصدار التجريبي على GitHub: يُنشأ أولًا مسودةً، وتُنزَّل أصوله المرفقة مجددًا وتُفحص بمقارنتها بملف `SHA256SUMS.txt`،
   ولا يُنشر إلا عند تطابقها، مع الملاحظات (أبرز التغييرات أولًا) وأوامر التحقق.

تبقى البادئة في `Directory.Build.props` كما هي (`0.9.0` تشمل كلًا من `v0.9.0-*` و`v0.9.0`؛ وتصدر الخطة تحذيرًا عند عدم تطابقها).

### ترقية إصدار بيتا إلى إصدار مستقر {#promoting-a-beta-to-stable}

1. **ملاحظات الإصدار المستقر (مطلوبة).** في طلب سحب إلى الفرع، أضف `## [0.9.0] - YYYY-MM-DD`، مع وضع أبرز التغييرات أولًا؛ ويمكن أن
   تلخّص إصدارات بيتا. تفشل الخطة دون هذا القسم.
2. **ابدأ الترقية**: اختر *Run workflow* من `main` (أو من فرع `release/X.Y` الخاص بإصدار بيتا)، وحدّد `promote` في *action*، و`v0.9.0-beta.2`
   في *version* (وسم إصدار بيتا).
3. **تتحقق مرحلة test من إصدار بيتا، ثم تعيد البناء والاختبار.** تتحقق من وجود إصدار بيتا ومن نشره إصدارًا تجريبيًا، ومن أن إيداعه موجود على الفرع،
   ومن أن `v0.9.0` غير موجود بعد (أو يشير إلى الإيداع نفسه بعد تشغيل فاشل)، ومن وجود قسم `## [0.9.0]`، ومن اكتمال أصول إصدار بيتا
   وتطابقها مع ملف `SHA256SUMS.txt` الخاص به، ومن أن توقيع Sigstore لهذا الملف صادر عن مسار الإصدار هذا، ومن أن لكل أصل شهادة منشأ بناء صالحة
   من هذا المستودع، ومن أن بصمة الصورة المسجلة في إصدار بيتا وقّعها مسار الإصدار هذا ولها
   شهادة أيضًا. بعد ذلك، يُبنى إيداع إصدار بيتا مجددًا بالإصدار `0.9.0` ويُختبر تمامًا مثل إصدار بيتا، بما في ذلك إنشاء ملف
   `SHA256SUMS.txt` جديد وموقَّع.
4. **اعتمد** النشر إلى **release**.
5. **مرحلة release** تضع الوسم `v0.9.0` على **الإيداع نفسه**، وتنشر الملفات التي بُنيت في هذا التشغيل دون زيادة أو نقصان (مع ملف `SHA256SUMS.txt`
   وتوقيع مرحلة الاختبار لهذا التشغيل، بعد فحصهما مجددًا)، وتدفع الصورة باسم `0.9.0` (بالإضافة إلى `0.9` إذا كانت أحدث إصدار ضمن `0.9.x`،
   و`latest` إذا كانت أحدث إصدار مستقر)، وتفحصها وتصدر شهادة لها وتوقّعها وتتحقق منها، ثم تنشر الإصدار المستقر (مسودةً أولًا،
   مع فحص الأصول المرفقة). ولا يصبح *Latest release* للمستودع إلا إذا كان أحدث إصدار مستقر.
6. **بعد ذلك**، ارفع `ContextIndexVersionPrefix` إلى الإصدار التالي المخطط له (من خلال طلب سحب).

يعرض كل برنامج في الإصدار المرقّى رقم الإصدار المستقر (`--version`، وواجهة المستخدم، و`/api/v1/health`، و`serverInfo.version` في MCP،
وتسمية الصورة، وأسماء الأرشيفات `contextindex-0.9.0-<rid>.*`). تأتي ملاحظات الإصدار داخل التطبيق من `CHANGELOG.md` الخاص بذلك الإيداع؛ ويعرض
إصدار GitHub قسم `## [0.9.0]` الجديد ويذكر إصدار بيتا الذي بُني إيداعه.

### الإصلاحات العاجلة من فرع إصدار {#hotfixes}

1. أنشئ `release/0.9` مرة واحدة من الوسم المستقر `v0.9.0` (تكون أسماء الفروع بصيغة `release/X.Y`؛ ولا يقبل مسار الإصدار من هذا الفرع إلا إصدارات `X.Y.*`).
2. نفّذ الإصلاح من خلال طلب سحب إلى `release/0.9`، يتضمن تعيين `ContextIndexVersionPrefix` إلى `0.9.1` وإضافة قسم `## [0.9.1-beta.1] - YYYY-MM-DD`.
   انقل الإصلاح إلى `main` من خلال طلب سحب ثانٍ.
3. بيتا: اختر *Run workflow* من `release/0.9`، مع `prerelease` و`0.9.1-beta.1`؛ ثم اعتمد.
4. مستقر: اختر *Run workflow* من `release/0.9`، مع `promote` و`v0.9.1-beta.1`؛ ثم اعتمد. ينتقل `0.9` إلى `0.9.1`؛ وينتقل `latest` فقط إذا كان `0.9.1`
   أحدث إصدار مستقر على الإطلاق.

يتطلب مسار الإصدار دائمًا إصدار بيتا، حتى للإصلاحات العاجلة. يحتفظ فرع `release/X.Y` بسير العمل وبرامج الإصدار النصية التي كانت موجودة عند
إنشائه.

### القواعد التي يفرضها مسار الإصدار {#rules-the-pipeline-enforces}

| القاعدة | موضع تطبيقها |
|---|---|
| يتبع رقم الإصدار SemVer بالصيغة `MAJOR.MINOR.PATCH[-PRERELEASE]`، دون بيانات وصفية للبناء | `scripts/release/validate-tag.sh` |
| لا يقبل تشغيل *prerelease* إلا رقم إصدار تجريبي؛ ولا تأتي الإصدارات المستقرة إلا من *promote* | `scripts/release/plan.sh` |
| تأتي الإصدارات من `main` أو `release/X.Y` مع تطابق `X.Y`، ويكون الإيداع موجودًا على ذلك الفرع | `plan.sh`، وقواعد النشر الخاصة بالبيئات |
| لا يُنقل وسم موجود أبدًا؛ وتتابع إعادة التشغيل باستخدام إيداع الوسم | `plan.sh`، و`create-tag.sh` |
| لا يُنشأ إصدار تجريبي لنسخة سبق إصدارها | `plan.sh` |
| الإيداع المرقّى هو إيداع إصدار بيتا | `plan.sh` |
| يتطلب الإصدار التجريبي قسم `## [X.Y.Z-PRE]` الخاص به في `CHANGELOG.md` ضمن الإيداع؛ وتتطلب الترقية قسم `## [X.Y.Z]` عند أحدث إيداع في الفرع | `plan.sh` |
| لا تنتقل `latest` و`X.Y` و*Latest release* إلا إلى أحدث إصدار (بحسب ترتيب الإصدارات) | `plan.sh`، و`github-release.sh` |
| لا يكون قسم سجل التغييرات فارغًا، ويبدأ بـ `### Highlights` عندما يتضمن أبرز التغييرات | `scripts/release/changelog-notes.sh` |
| لا يُغيَّر إصدار GitHub منشور أبدًا؛ وتُستبدل مسودة التشغيل الفاشل | `scripts/release/github-release.sh` |
| لا يُرقّى إلا إصدار بيتا منشور تحمل أصوله وصورته المجاميع الاختبارية والتوقيعات وشهادات منشأ البناء الخاصة بهذا المستودع | *Test · verify the beta* |
| يسرد `SHA256SUMS.txt` كل أصل مع قيمة SHA-256 الخاصة به، دون نقص أو زيادة، ويكون الإصدار كاملًا (4 أرشيفات، و4 أرشيفات لوكيل العميل، وحزمة SDK، وحزم أدوات CLI، وقائمة SBOM لكل منها) | `scripts/release/check-checksums.py`: في مرحلة الاختبار، ثم مجددًا في مهمة النشر، وعلى أصول المسودة المرفقة قبل النشر (`github-release.sh`)، وعلى إصدار بيتا قبل ترقيته |
| يُوقَّع `SHA256SUMS.txt` والصورة (بحسب بصمتها) دون مفتاح، ويُتحقق منهما في التشغيل نفسه باستخدام الهوية التي يتحقق منها المستخدمون؛ ويؤدي التوقيع غير السليم إلى فشل التشغيل قبل نشر أي شيء | `scripts/release/sigstore.sh`، و*Test · SHA256SUMS.txt and its keyless signature*، ومهام النشر |
| يعرض كل برنامج وحزمة وصورة تُبنى رقم الإصدار | `build-artifact.sh`، ومهام SDK والصورة |
| عملية نشر واحدة لكل وسم في الوقت نفسه | `concurrency` على مستوى سير العمل والمهمة |

يختبر `scripts/release/self-test.sh` (الذي تشغّله CI) هذه البرامج النصية باستخدام مستودع Git مؤقت وبديل مبسّط لـ `gh`: ويشمل ذلك أيضًا فحص
المجاميع الاختبارية (ينجح مجلد إصدار كامل؛ ويفشل عند تغيير أصل أو زيادته أو فقدانه، أو فقدان حزمة التوقيع أو عدم صلاحيتها، أو عدم اكتمال الإصدار،
أو وجود أي صيغة غير سليمة لملف `SHA256SUMS.txt`)، وهوية التوقيع (مراجع سير العمل المقبولة والمرفوضة)، والتأكد من عدم نشر أي مسودة
تختلف أصولها المرفقة عن الأصول الموقَّعة.

| في التشغيل التجريبي | |
|---|---|
| **يُنفَّذ** | كل بناء واختبار في مرحلة الاختبار؛ و`SHA256SUMS.txt` وفحص الاكتمال؛ وتوقيع `SHA256SUMS.txt` دون مفتاح والتحقق منه (بما في ذلك التأكد من فشل التحقق عند تغيير الملف). يُحفظ ملف المجاميع الاختبارية وحزمته ضمن مخرجات التشغيل (`integrity`)؛ ويُسجَّل التوقيع في سجل الشفافية العام لـ Sigstore مع المستودع وسير العمل والمرجع، وهذا مقصود. |
| **يُتخطّى** (لأنها تنشر) | شهادات منشأ البناء، ودفع الصورة، وتوقيع الصورة والتحقق منه، والوسم، وإصدار GitHub وفحص أصوله المرفقة |

### التشغيل التجريبي {#dry-runs}

على GitHub: يؤدي اختيار *Run workflow* مع تحديد **Dry run** إلى تنفيذ مرحلة الاختبار كاملة ثم التوقف؛ ويكون كل
تشغيل تجريبيًا حتى تصبح قيمة `RELEASE_PUBLISHING_ENABLED` هي `true`. محليًا، لا يغادر الجهاز أي شيء:

```bash
scripts/release/validate-tag.sh v0.9.0-beta.2
scripts/release/plan.sh prerelease 0.9.0-beta.2 main          # needs origin/main; RELEASE_REMOTE= uses local branches
scripts/release/plan.sh promote v0.9.0-beta.2 main            # needs the beta tag and a [0.9.0] section on main
scripts/release/changelog-notes.sh Unreleased                 # or a version
scripts/release/build-artifact.sh 1.2.3-local.1 <rid> dist    # any valid version
scripts/release/checksums.sh dist                             # writes SHA256SUMS.txt
python3 scripts/release/check-checksums.py dist [--version 1.2.3-local.1]   # listed, matching, nothing extra (and complete)
scripts/release/sigstore.sh identity <owner>/<repo>           # the certificate identity the signatures are verified with
scripts/release/self-test.sh
python3 scripts/ci/check-workflows.py
docker buildx build -f docker/Dockerfile --platform linux/amd64 --build-arg CONTEXTINDEX_RELEASE_VERSION=1.2.3-local.1 -t contextindex:local .
```

يؤدي بناء إصدار اختباري إلى كتابته في مجلدي `bin` و`obj` المشتركين؛ لذا شغّل `dotnet build` عاديًا بعد ذلك.

### ملاحظات الإصدار {#release-notes}

يتبع `CHANGELOG.md` تنسيق [Keep a Changelog](https://keepachangelog.com/en/1.1.0/): عنوان واحد بصيغة `## [X.Y.Z(-PRE)] - YYYY-MM-DD` لكل إصدار
(و`## [Unreleased]` للعمل الجاري)، مع أقسام `### Added` و`### Changed` و`### Deprecated` و`### Removed` و`### Fixed`
و`### Security`، تتألف من عناصر قائمة تبدأ بـ `-` وتُكتب للمطورين والمسؤولين. يؤدي وجود قسم `### Security` غير فارغ إلى تصنيف
الإصدار على أنه إصدار أمني عند التحقق من التحديثات: فيتحول إشعار التحديث لدى المسؤولين إلى تحذير
([التحديثات](../administration/updates#security-releases)). استخدمه للإصلاحات الأمنية الفعلية فقط، حتى يحتفظ التحذير بدلالته.

يمكن أن يتضمن كل إصدار قسم **`### Highlights`** مباشرة أسفل عنوان الإصدار (يرفضه مسار الإصدار في أي موضع آخر):

- من 3 إلى 10 نقاط بلغة بسيطة لمستخدمي ContextIndex: ما يمكنهم فعله الآن، وما تحسّن. دون أسماء أصناف أو مفاتيح
  إعدادات أو نقاط نهاية أو عمليات ترحيل؛ جملة أو جملتان لكل نقطة.
- تغييرات ظاهرة للمستخدم فقط. يُسمح بتنسيق Markdown المضمَّن فقط (الخط العريض، والمائل، والكود، وروابط http(s))؛ دون HTML أو صور.
- واصل إضافة أبرز التغييرات إلى `[Unreleased]` أثناء العمل؛ فهي تنتقل مع الإصدار عند إعداده للنشر.

تظهر الملاحظات في إصدار GitHub (باستخدام `changelog-notes.sh` و`release-body.sh`، الذي يُلحق وسم الصورة وبصمتها وأوامر
التحقق)، وفي التطبيق (*ملاحظات الإصدار*، ضمن `/release-notes`، من `CHANGELOG.md` المضمَّن في `ContextIndex.Web`، ليعمل
دون اتصال؛ [ملاحظات الإصدار](../user-guide/release-notes.mdx))، وفي *الإدارة ← التحديثات* للإصدارات الأحدث. يتسامح المحلّل
(`ContextIndex.Core.Versioning.ChangelogParser`) مع اختلافات التنسيق؛ ويتحقق `ChangelogParserTests` من تحليل `CHANGELOG.md` الخاص بالمستودع
دون تحذيرات، ومن أن `[0.9.0-beta.1]` يبدأ بـ 3 إلى 10 نقاط لأبرز التغييرات.

لإصدار بيتا الأول، راجع ملاحظات الإصدار `0.9.0-beta.1` وشغّل سير عمل الإصدار التمهيدي على التعديل الذي تمت مراجعته في فرع `main` مع تفعيل خيار **Dry run**. بعد اجتياز جميع الفحوص، أعد تشغيل سير العمل على التعديل نفسه مع تفعيل النشر، ثم وافق على المرحلة المحمية. ينشئ سير العمل الوسم `v0.9.0-beta.1`. تحقّق من مجاميع التحقق للملفات المنزّلة ومن توقيعها وإثبات مصدرها. شغّل خادم الويب بعد فك ضغط الأرشيف، وشغّل صورة الحاوية المنشورة باستخدام بصمتها. فعّل `REQUIRE_BUILD_ATTESTATION=true` في بيئة الإنتاج بعد التأكد من أن شاشة التشخيص لدى المسؤول تعرض الحالة `official` لكل منهما.

### أصول الإصدار {#release-artifacts}

| الأصل | المحتويات |
|---|---|
| `contextindex-<version>-<rid>.zip` / `.tar.gz` (win-x64, linux-x64, linux-arm64, osx-arm64) | `web/` (مضيف الويب)، و`cli/` (CLI وMCP عبر stdio)، و`LICENSE.md`، و`THIRD-PARTY-NOTICES.md`، و`README.md`، و`CHANGELOG.md`، و`VERSION`. مستقل (لا يحتاج إلى تثبيت .NET)، وليس ملفًا واحدًا. |
| `contextindex-agent-<version>-<rid>.zip` / `.tar.gz` (win-x64, linux-x64, linux-arm64, osx-arm64) | [وكيل العميل](../installation/client-agent): `contextindex-agent` (`.exe` على Windows)، وهو ملف تنفيذي واحد مستقل ومقلَّص، ومعه `README.md` و`LICENSE.md` و`THIRD-PARTY-NOTICES.md` و`VERSION` (`scripts/release/build-agent-artifact.sh`، تبنيه مهمة الأرشيفات التي تتحقق من رقم الإصدار الذي يعرضه). تشير روابط `/account/agent` إلى هذه الأسماء. |
| `contextindex-agent-<version>-osx-arm64.pkg`, `contextindex-agent-<version>-<rid>.deb` / `.rpm` (linux-x64, linux-arm64) | حزم التثبيت الخاصة بوكيل العميل ([حزم وكيل العميل لنظامَي macOS وLinux](../installation/client-agent-macos-linux))، تبنيها مهمة المثبّتات من أرشيف الوكيل الخاص بمنصتها (`scripts/release/package-agent-pkg.sh`، و`package-agent-deb.sh`، و`package-agent-rpm.sh`)، وتختبرها `installer-agent-pkg.yml` و`installer-agent-deb.yml` و`installer-agent-rpm.yml`. |
| `ContextIndex.Cli.<version>.nupkg` + `ContextIndex.Cli.<rid>.<version>.nupkg` | CLI في صورة أداة .NET (الأمر `contextindex`): حزمة إحالة وحزمة واحدة تعتمد على إطار العمل لكل RID (`win-x64`، و`linux-x64`، و`linux-arm64`، و`osx-arm64`)، تتضمن المكتبات الأصلية لتلك المنصة فقط (نحو 32 MB لكل منها؛ أما الحزمة الواحدة المحايدة للمنصة فستحمل المكتبات الأصلية لكل المنصات، بحجم يقارب 230 MB). دون apphost: تعمل باستخدام `dotnet contextindex.dll`. تُثبَّت باستخدام `dotnet tool install -g ContextIndex.Cli --version <version> --source <folder>` ([مرجع CLI](../cli/index.md#net-tool))؛ وليست على nuget.org. |
| `*.spdx.json` | قائمة SBOM بتنسيق SPDX 2.3 لكل أرشيف وحزمة. |
| `SHA256SUMS.txt` | قيمة SHA-256 لكل أصل (بتنسيق `sha256sum`، ومرتبة)؛ ويتحقق `scripts/release/check-checksums.py` من أنه يسرد الملفات المرفقة دون زيادة أو نقصان. |
| `SHA256SUMS.txt.sigstore.json` | توقيع Sigstore دون مفتاح لملف `SHA256SUMS.txt` (حزمة cosign: التوقيع، والشهادة، وإدخال سجل الشفافية). |
| `ghcr.io/<owner>/contextindex:<version>` | linux/amd64 وlinux/arm64؛ وقائمة SBOM وبيانات منشأ البناء من BuildKit، وشهادة منشأ من GitHub، وتوقيع cosign بحسب البصمة. |



يتوفر دليل المستخدم، الذي يتناول أوامر Windows وmacOS وLinux، وSmartScreen وGatekeeper، وأداة .NET وDocker، في
[التحقق من التنزيل](../installation/verify-download)؛ ويكرر نص كل إصدار الأوامر مع بصمة الصورة. للمشرفين على الصيانة:

```bash
sha256sum -c SHA256SUMS.txt --ignore-missing
cosign verify-blob SHA256SUMS.txt --bundle SHA256SUMS.txt.sigstore.json \
  --certificate-identity-regexp "$(scripts/release/sigstore.sh identity <owner>/<repo>)" \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
gh attestation verify contextindex-1.2.3-linux-x64.tar.gz --repo <owner>/<repo>
gh attestation verify oci://ghcr.io/<owner>/contextindex:1.2.3 --repo <owner>/<repo>
cosign verify ghcr.io/<owner>/contextindex@sha256:<digest> \
  --certificate-identity-regexp "$(scripts/release/sigstore.sh identity <owner>/<repo>)" \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
```

الملفات الثنائية لـ `osx-arm64` موقَّعة توقيعًا مخصصًا (ad-hoc)، ولم تخضع للتوثيق لدى Apple؛ والملفات الثنائية لـ Windows غير موقَّعة باستخدام Authenticode. كلاهما
قيد موثَّق (لا يُستخدم توقيع مدفوع للكود البرمجي؛ وتُستخدم المجاميع الاختبارية والتوقيعات دون مفتاح بدلًا منه).

### المجاميع الاختبارية والتوقيعات {#checksums-and-signatures}

- **ملف واحد للمجاميع الاختبارية، وتوقيع واحد.** تكتب مرحلة الاختبار `SHA256SUMS.txt` (`scripts/release/checksums.sh`) لجميع الأصول: الأرشيفات الأربعة، وأرشيفات وكيل العميل الأربعة، وحزم أدوات CLI، وقوائم SBOM الخاصة بها. يتطلب `scripts/release/check-checksums.py --version <version>`
  هذه المجموعة بالضبط: كل ملف مدرج بقيمة SHA-256 مطابقة، ولا ملف بلا سطر، ولا سطر بلا ملف، ولا شيء خارج الإصدار. يوقّع cosign ملف المجاميع الاختبارية (`cosign sign-blob --yes --bundle SHA256SUMS.txt.sigstore.json`)؛ ويغطي توقيع واحد كل ملف مدرج.
- **بلا مفاتيح.** يحصل cosign على شهادة قصيرة الأجل من Fulcio التابع لـ Sigstore مقابل رمز GitHub OIDC الخاص بالمهمة؛ فلا يوجد مفتاح لتخزينه أو تدويره أو تسريبه، ويُسجَّل التوقيع في سجل Rekor العام. تحدد الشهادة سير العمل عند المرجع الذي بدأ منه التشغيل. تبدأ الإصدارات من `main`، أو فرع `release/X.Y` (*Run workflow*)، أو وسم إصدار أولي دُفع إلى المستودع؛ لذا فإن الهوية التي يتحقق منها المستخدمون هي التعبير النمطي الذي يعرضه `scripts/release/sigstore.sh identity` (لهذا المستودع:
  `^https://github\.com/context-index/ContextIndex/\.github/workflows/release\.yml@refs/(heads/main|heads/release/[0-9]+\.[0-9]+|tags/v[0-9]+\.[0-9]+\.[0-9]+-[0-9A-Za-z.-]+)$`)
  مع جهة الإصدار `https://token.actions.githubusercontent.com`. ستؤدي هوية مقيّدة بـ `refs/tags/v…` إلى رفض كل إصدار بدأ عبر *Run workflow*، الذي يُنفَّذ على فرع. قبل التوقيع، تتحقق المهمة من أن هويتها (`GITHUB_WORKFLOW_REF`) تطابق ذلك التعبير.
- **التحقق ضمن التشغيل نفسه.** بعد التوقيع مباشرةً، تتحقق مرحلة الاختبار من حزمة التوقيع باستخدام تلك الهوية وإيداع Git الخاص بالتشغيل (`--certificate-github-workflow-sha`)، وتتأكد من فشل التحقق عند تغيير `SHA256SUMS.txt`. تتحقق مهمة النشر من الأصول المنزَّلة ومن التوقيع مجددًا قبل إصدار أي إفادة أو إضافة أي وسم، وتوقّع الصورة المدفوعة باستخدام بصمتها (`cosign sign --yes
  <image>@sha256:<digest>`، وليس باستخدام وسم مطلقًا)، وتتحقق منها باستخدام `cosign verify`؛ ولا ينشر `scripts/release/github-release.sh` المسودة إلا عندما تطابق أصولها المرفقة ملف المجاميع الاختبارية الموقَّع بايتًا ببايت. أي فشل يوقف التشغيل؛ ولا يُنشر شيء.
- **الأدوات.** `sigstore/cosign-installer` (مثبّت بقيمة SHA لإيداع Git، ويثبّت cosign 3.x ويتحقق من مجموعه الاختباري)؛
  و`actions/attest-build-provenance` لإفادات GitHub (مهام النشر فقط).

### تضمينات GPU في أرشيفات الإصدار {#gpu-embeddings-in-the-release-archives}

ما يتضمنه كل أرشيف (قرار المالك: توفير تضمينات GPU حيثما تعمل دون تثبيت مكونات إضافية):

| الأرشيف | ONNX Runtime | تضمينات GPU |
|---|---|---|
| `win-x64` (و`win-arm64` عند بنائه) | نسخة DirectML، الإصدار 1.24.4 (`-p:ContextIndexDirectML=true`، وهي أيضًا النسخة الافتراضية لكل بناء على Windows) | DirectML على أي GPU يدعم DirectX 12. يتضمن Windows 11 إصدارًا حديثًا بما يكفي من `DirectML.dll`؛ ويمكن على Windows 10 (وإصدارات Windows 11 الأقدم) تثبيت حزمة Microsoft القابلة لإعادة التوزيع من علامة التبويب «العتاد». |
| `osx-arm64` | حزمة CPU، الإصدار 1.32 (تتضمن موفّر التنفيذ CoreML) | CoreML (*Apple GPU / Neural Engine*)، فقط عندما يختاره مسؤول؛ **لم يُتحقق منه على عتاد فعلي بعد**، ويؤدي أي فشل إلى الرجوع إلى CPU. |
| `linux-x64`، وصورة الحاوية لـ `linux/amd64` | النواة ومكتبة جسر المزوّدات الخاصة بها (`libonnxruntime.so` و`libonnxruntime_providers_shared.so`) من النسخة القادرة على CUDA، الإصدار 1.32.0 (`Microsoft.ML.OnnxRuntime.Gpu.Linux`، و`-p:ContextIndexOnnxGpuCore=true`، وهي القيمة الافتراضية على Linux x64)؛ ولا تُشحن مزوّدا CUDA وTensorRT الخاصان بهذه الحزمة ولا أي مكتبة CUDA | CUDA عبر المكوّن الإضافي «تسريع NVIDIA»، الذي ينزّل مزوّد CUDA ووقت تشغيل CUDA عندما يطلب المسؤول ذلك، ويقرن المزوّد بهذه النواة. وبدون المكوّن الإضافي أو بدون GPU من NVIDIA تعمل الملفات نفسها على CPU (فالنواة لا تعتمد على أي مكتبة CUDA). |
| `linux-arm64`، وصورة الحاوية لـ `linux/arm64` | حزمة CPU، الإصدار 1.32 (لا توجد حزمة نواة GPU لـ arm64) | لا شيء: لا توجد نسخة CUDA من ONNX Runtime لنظام Linux arm64 يمكن أن يُقرن بها مكوّن إضافي. |
| حزم أدوات CLI لـ .NET | حزمة CPU، الإصدار 1.32 | لا شيء (حزم مستقلة عن RID). |

**لماذا يجب أن تكون النواة من النسخة القادرة على CUDA.** مزوّد التنفيذ الصادر عن جهة مصنِّعة، مثل مزوّد CUDA في المكوّن الإضافي لـ NVIDIA، هو مكتبة *جسر مزوّدات*: فهو يستدعي نواة ONNX Runtime الخاصة بالمضيف عبر جدول لا تبنيه بالطريقة نفسها إلا نواة من إعداد البناء نفسه. ونواة الإصدار 1.32.0 في حزمة CPU ونواة الإصدار 1.32.0 في `Microsoft.ML.OnnxRuntime.Gpu.Linux` لهما رقم الإصدار نفسه ولكنهما ليستا النسخة نفسها من البناء (فالثانية تصدّر أيضًا `OrtSessionOptionsAppendExecutionProvider_CUDA` و`OrtSessionOptionsAppendExecutionProvider_Tensorrt`، ويختلف محتوى `libonnxruntime_providers_shared.so` فيها). ومع نواة حزمة CPU انتهت عملية الخادم بخطأ في الوصول إلى الذاكرة (SIGSEGV) في أول جلسة CUDA (جرى استنساخ ذلك على جهاز يضم وحدتي Tesla T4 بتاريخ 2026-12-02)؛ أما مع الزوج الآخر فينشئ التشغيل نفسه التضمينات على GPU. ويزيد حجم هذا الزوج بمقدار 3.2 MB على زوج حزمة CPU، وله الاعتماديات نفسها (مكتبتا وقت التشغيل لـ C وC++ فقط، دون أي مكتبة CUDA: `readelf -d`)، ويبدأ العمل على جهاز بلا GPU من NVIDIA، وينفّذ جلسات CPU مثل نسخة CPU (يتحقق من ذلك `OnnxRuntimeCoreTests` والاختبار الذاتي للإصدار).

يحدد `scripts/release/onnx-flavor.sh <rid>` النسخة (`directml` لـ `win-*`، و`gpu-core` لـ `linux-x64`، و`cpu` فيما عدا ذلك)؛ ويمرر `build-artifact.sh` الخيارين `-p:ContextIndexDirectML=true|false` و`-p:ContextIndexOnnxGpuCore=true|false` (صراحةً دائمًا: فالقيم الافتراضية للبناء تتبع جهاز البناء لا معرّف بيئة التشغيل الخاص بالأرشيف، ولا ترى عملية الاستعادة معرّف بيئة التشغيل)، ثم يشغّل `scripts/release/check-onnx-runtime.sh`، الذي يُفشل البناء إذا احتوى `web/` أو `cli/` على النسخة الأخرى من المكتبة الأصلية، أو إذا كان أي ملف `DirectML*.dll` ضمن الأرشيف، أو إذا شحن أرشيف Linux مزوّد CUDA أو TensorRT أو مكتبة CUDA، أو إذا كانت نواة Linux x64 لا تصدّر `OrtSessionOptionsAppendExecutionProvider_CUDA` (أي أنها نواة حزمة CPU) أو تعتمد على مكتبة CUDA أو تفتقد `libonnxruntime_providers_shared.so`. ويشغّل Dockerfile الفحص نفسه على مجلدات النشر الخاصة بالصورة. القيم الممكنة لـ `CONTEXTINDEX_DIRECTML` في بيئة `build-artifact.sh` هي: `auto` (الافتراضي؛ وهو ما يضبطه `release.yml`)، أو `true` (النتيجة نفسها)، أو `false` (نسخة CPU لـ `win-*` أيضًا، مثل أرشيف مطور محلي). والقيم الممكنة لـ `CONTEXTINDEX_ONNX_GPU_CORE` هي: `auto` (الافتراضي)، أو `true` (النتيجة نفسها)، أو `false` (نواة حزمة CPU لـ `linux-x64` أيضًا، لأرشيف لن يحصل أبدًا على المكوّن الإضافي لـ NVIDIA). يغطي `scripts/release/self-test.sh` كلا البرنامجين النصيين.

**تتبع عمليات البناء من المصدر التقسيم نفسه** (`Directory.Build.props`): يستخدم البناء على Windows (`dotnet build` و`dotnet run` و`dotnet test` وAspire وVisual Studio) والبناء لمعرّف بيئة تشغيل `win-*` نسخة DirectML؛ ويستخدم البناء على Linux x64 والبناء لـ `linux-x64` النواة القادرة على CUDA (`ContextIndexOnnxGpuCore`، فيحمل بناء التطوير الملفات نفسها التي يحملها الإصدار؛ ويمنحه `-p:ContextIndexOnnxGpuCore=false` نواة حزمة CPU؛ وتنزّل أول استعادة حزمة بحجم 246 MB لا يُنسخ منها سوى ملفي النواة)؛ وتستخدم أي عمليات بناء أخرى نسخة CPU. ويظل CPU يعمل عبر نسخة DirectML وعبر النواة القادرة على CUDA، فينشئ الجهاز الذي لا يملك GPU صالحًا للاستخدام التضمينات على CPU كما في السابق. ويحوّل الخيار `-p:ContextIndexDirectML=false` بناء Windows إلى نسخة CPU، ويحتاج إليه أيضًا البناء لـ Linux أو macOS على Windows، ويحتاج البناء لـ `linux-x64` على Windows كذلك إلى `-p:ContextIndexOnnxGpuCore=true` (إذ تُستعاد المكتبات دون معرّف بيئة التشغيل، فيتوقف هذا البناء مع هذا التلميح بدل أن ينتج أرشيفًا يخلو من ONNX Runtime أصلي). ويُترجَم الكود البرمجي مع إصدارَي ONNX Runtime كليهما (1.24.4 و1.32).

**لا يُضمَّن `DirectML.dll` في التوزيع مطلقًا.** الحزمة القابلة لإعادة التوزيع (`Microsoft.AI.DirectML`، بحجم 18.5 MB لكل معمارية) ليست مرخّصة بترخيص MIT
(`THIRD-PARTY-NOTICES.md` في المستودع)؛ ويُشار إليها مرجعًا مع `ExcludeAssets="all"` فقط لمنع NuGet من نسخها.
يحمّل ONNX Runtime ملف `DirectML.dll` بالاسم عند إنشاء أول جلسة DirectML؛ لذا تُستخدم نسخة Windows نفسه، ما لم تكن وحدة تحمل
ذلك الاسم محمَّلة بالفعل.

**الحد الأدنى لإصدار DirectML: 1.14.0**، وفق القياس باستخدام ONNX Runtime 1.24.4 على نماذج الكتالوج: تنشئ الإصدارات من 1.9.0 إلى 1.13.1 الجلسة، لكنها تفشل
عند أول استدلال (`LayerNormalization`: `E_INVALIDARG`)؛ وتعمل الإصدارات 1.14.0 و1.14.1 و1.15.0 والإصدار 1.15.6 المضمَّن في Windows 11. يتضمن Windows 10
الإصدار 1.0/1.1 من DirectML، ويتضمن Windows 11 21H2 الإصدار 1.4. تقرأ علامة التبويب «العتاد» إصدار ملف DLL الذي سيُستخدم، وتعرض `directml-outdated` إذا كان أقل من
1.14.0: تظهر وحدات GPU في القائمة، لكن لا يمكنك اختيارها، ويعمل النموذج على CPU.

**Windows 10: الحزمة القابلة لإعادة التوزيع، وتثبيتها أثناء التشغيل** ([دليل المستخدم](../user-guide/models-and-embeddings#directml-on-windows-10)):

1. *تنزيل* (`POST /api/v1/admin/embedding-hardware/directml/download`، مع تسجيل `embedding-hardware.directml-downloaded` في سجل التدقيق): تُجلَب الحزمة
   `Microsoft.AI.DirectML` بالإصدار 1.15.4 (الإصدار الذي بُني ONNX Runtime 1.24.4 لاستخدامه، بحجم نحو 193 MB) من مصدر حزم NuGet
   (`ContextIndex:Embeddings:DirectMlFeed`، وقيمته الافتراضية nuget.org؛ ويمكن استخدام مرآة داخلية أو `off`). تُقرأ قيمة SHA-512 الخاصة بها من مُدخل الكتالوج في مصدر الحزم
   (وعلى nuget.org يجب أن تساوي أيضًا قيمة التجزئة المثبّتة)، وتُحسب تجزئة التنزيل أثناء كتابته ويُحذف إذا لم تتطابق.
   يُقرأ الترخيص من الحزمة ويُعاد مع قيمة SHA-256 الخاصة به؛ وتنتظر الحزمة في `<data>/native/directml/download`.
2. *تثبيت* (`POST …/directml/install` مع `licenseAccepted` وقيمة `licenseSha256` التي عُرضت؛ مع تسجيل
   `embedding-hardware.directml-installed` في سجل التدقيق): تُحسب تجزئة الحزمة مجددًا، ويُستخرج فقط `bin/<arch>-win/DirectML.dll` والترخيص
   إلى `<data>/native/directml/1.15.4` مع ملف `install.json`، ويُحمَّل ملف DLL باستخدام مساره الكامل. تعمل تضمينات GPU بعد ذلك دون
   إعادة تشغيل، ما لم تكن نسخة أخرى من DirectML قد حُمِّلت سابقًا في العملية.
3. *إزالة* (`DELETE …/directml`، مع تسجيل `embedding-hardware.directml-removed` في سجل التدقيق): تحذف الحزمة وأي تنزيل قيد الانتظار؛ وتُحذف النسخة المحمَّلة
   عند بدء التشغيل التالي.

لا يتغير شيء خارج دليل البيانات، ويُتحقق من الحزمة بمقارنتها بالكتالوج، ويكون الترخيص هو الموجود في الحزمة المتحقَّق منها،
وتُسجَّل الموافقة عليه باستخدام قيمة تجزئته، ويظل أي فشل في GPU يؤدي إلى الرجوع إلى CPU.

أُجري القياس على حاسوب محمول واحد (Ryzen AI 9 HX 370 وRTX 5080 Laptop GPU وRadeon 890M؛ وكانت برامج أخرى تعمل):

| | نسخة CPU (1.32.0) | نسخة DirectML (1.24.4) |
|---|---|---|
| `onnxruntime.dll` (win-x64) | 20.6 MB | 17.3 MB (لا يلزم تنزيل إضافي على Windows 11) |
| نموذج int8 على CPU | 50–55 chunks/s | 46–50 chunks/s |
| نموذج fp16 على CPU | 25–32 chunks/s | 25–26 chunks/s |
| نموذج int8 على RTX 5080 | – | 146–160 chunks/s (يمكن اختياره، مع تحذير) |
| نموذج fp16 على RTX 5080 | – | 320–470 chunks/s |
| نموذج int8 على Radeon 890M | – | 12–13 chunks/s (يمكن اختياره، مع تحذير) |
| نموذج fp16 على Radeon 890M | – | تُعاد تهيئة GPU (`887A0006`)؛ **معطَّل**: لا تُشغَّل نماذج الدقة النصفية مطلقًا على GPU مدمج يُستخدم عبر DirectML |

التكاليف المتبقية: ONNX Runtime 1.24.4 هو آخر إصدار يدعم DirectML؛ لذا يظل Windows على هذا الإصدار بينما تنتقل المنصات الأخرى إلى إصدارات أحدث (يشغّل CI
اختبارات Windows على نسخة DirectML، ويكتفي هناك بتجميع نسخة CPU وحدها)؛ وCoreML لم يُختبر بعد (يُعرض جهازًا واحدًا، ولا يُختار
تلقائيًا مطلقًا، ويُوسم بـ `coreml-unverified` في واجهة المستخدم وAPI، ويؤدي أي فشل فيه إلى الرجوع إلى CPU).

**التحقق من نسخة DirectML محليًا** (على Windows، حيث تكون النسخة الافتراضية):

```bash
dotnet build ContextIndex.sln -c Release                                          # the DirectML build on Windows; 0 warnings expected
export CONTEXTINDEX_TEST_MODEL_DIR="$LOCALAPPDATA/ContextIndex/models/multilingual-e5-small"
export CONTEXTINDEX_TEST_FP16_MODEL_DIR="$LOCALAPPDATA/ContextIndex/models/multilingual-e5-small-fp16"
dotnet test --project tests/ContextIndex.IntegrationTests -c Release --no-build      # GPU equivalence and fallback tests run on a real GPU
CONTEXTINDEX_TEST_DIRECTML_REDIST=1 dotnet test --project tests/ContextIndex.IntegrationTests -c Release --no-build \
  -- --filter-class "*DirectMlRedistributableHardwareTests"                         # alone: the redistributable from the NuGet cache
CONTEXTINDEX_DIRECTML=auto scripts/release/build-artifact.sh dev win-x64 dist     # the archive as released (checks onnxruntime.dll)
dotnet build ContextIndex.sln -c Release -p:ContextIndexDirectML=false       # the CPU-only build (what Linux and macOS get), 0 warnings
```

البدائل التي فُحصت: موفّر التنفيذ للمكوّن الإضافي WebGPU (إصدار معاينة؛ أنهى العملية على الجهاز المستخدم في القياس أثناء إنشاء جلسة
لنموذج fp16؛ ويستحق إعادة الاختبار عند خروجه من مرحلة المعاينة، إذ سيوفر أيضًا إمكانية استخدام GPU على Linux دون CUDA)، وCUDA/TensorRT (عدة مئات من
MB، مع تثبيت المستخدم لـ CUDA/cuDNN)، وWindows ML (يتطلب Windows 11 24H2 وWindows App SDK).

### أمان مسار الإصدار {#security-of-the-pipeline}

- **طلبات السحب من المستودعات المتفرعة لا تصل إلى النشر مطلقًا.** لا يحتوي `release.yml` على مشغّل `pull_request`؛ ويشغّل `ci.yml` طلبات السحب باستخدام رمز للقراءة فقط
  ودون أسرار. يفرض `scripts/ci/check-workflows.py` (ضمن CI) ذلك، ويرفض الإجراءات غير المثبّتة، وغياب `permissions` على المستوى الأعلى،
  وأذونات الكتابة خارج المهام المحمية في `release.yml`، وبيئات التشغيل المستضافة ذاتيًا، والمشغّلين `pull_request_target` و`workflow_run`،
  مع استثناء واحد موضح أدناه.
- **فحص اتفاقية المساهمين هو سير العمل الوحيد الذي يستخدم `pull_request_target`.** يحتاج `cla.yml` إليه للتعليق على طلبات السحب من
  المستودعات المتفرعة وتعيين حالة، وهو ما لا يستطيع رمز `pull_request` المخصص للقراءة فقط فعله. ولأن `pull_request_target` يعمل باستخدام رمز
  المستودع الأساسي، فلا يسمح به `scripts/ci/check-workflows.py` إلا ما دام `cla.yml` لا يستطيع تشغيل الكود البرمجي لطلب السحب: المشغّلان
  `issue_comment` و`pull_request_target` فقط (ولا يُسمح بـ `workflow_run` مطلقًا)؛ ومهمة واحدة على `ubuntu-latest` بخطوة واحدة بالضبط،
  هي `contributor-assistant/github-action` مثبّتة بقيمة SHA لإيداع Git؛ ودون `actions/checkout` أو خطوات `run:` أو أي إشارة إلى رأس
  طلب السحب (`github.event.pull_request.head` أو `head_ref` أو `merge_commit_sha`)؛ ودون `contents: write` (تُرسل التوقيعات إلى
  مستودع التوقيعات الخاص باستخدام `PERSONAL_ACCESS_TOKEN`). يفشل الفحص لأي سير عمل آخر يستخدم `pull_request_target`.
  يثبت `scripts/ci/test-check-workflows.py` (ضمن CI) أن `cla.yml` الفعلي يجتاز الفحص، وأن كل تغيير محظور يفشل.
- **تُحصر بيانات الاعتماد بنطاق كل مهمة**: الرمز على المستوى الأعلى له الإذن `contents: read`؛ ولا تحصل على أذونات الكتابة إلا مهام الإصدار الأولي والإصدار،
  ضمن بيئات محمية. تحصل مهمة واحدة في مرحلة الاختبار، وهي *Test · SHA256SUMS.txt and its keyless signature*، على `id-token: write`
  دون أي إذن آخر: فرمز OIDC هو كل ما يحتاجه التوقيع بلا مفاتيح، وإجراء التوقيع في مرحلة الاختبار يتيح للتشغيل التجريبي التوقيع والتحقق أيضًا. تعمل المهمة
  في البيئة `test` (التي لا تسمح قواعد نشرها إلا بـ `main` و`release/*` و`v*`)، ولا تستخدم أسرارًا مخزَّنة ولا تنشر شيئًا؛
  وترفض التوقيع إذا كانت هوية التشغيل لن تطابق الهوية الموثَّقة. يسمح `scripts/ci/check-workflows.py`
  بالإذن `id-token: write` خارج البيئات المحمية لمهمة بهذه المواصفات فقط (دون أي إذن كتابة آخر، وفي البيئة `test`، ودون أسرار،
  ومع `cosign sign-blob` و`cosign verify-blob`)، ويثبت `scripts/ci/test-check-workflows.py` أن كل توسيع لهذه الصلاحيات يفشل. لا يستخدم
  مسار تنفيذ الإصدار أي أسرار مخزَّنة: تستخدم GHCR والإفادات وcosign الرمز `GITHUB_TOKEN`
  وهوية OIDC الخاصة بسير العمل (السر الوحيد، `PERSONAL_ACCESS_TOKEN`، يخص فحص اتفاقية المساهمين).
- **لا أسرار في السجلات**، ولا حقن في البرامج النصية (تصل المدخلات إلى البرامج النصية في صورة متغيرات بيئة جرى التحقق منها)، وتُجرى عمليات جلب المستودع دون الاحتفاظ
  ببيانات الاعتماد، وتُثبَّت إجراءات الجهات الخارجية بقيم SHA الكاملة لإيداعات Git، مع ذكر الإصدار في تعليق.
- **ما يُختبر هو ما يُوزَّع**: الملفات المنشورة هي نفسها التي بُنيت واختُبرت سابقًا ضمن التشغيل نفسه؛ وتُدفع الصورة من ذاكرة التخزين المؤقت للبناء
  الخاصة بمرحلة الاختبار، ويُتحقق منها مجددًا قبل إصدار إفادة لها وتوقيعها.
- **سلسلة التوريد**: تُثبَّت الصور الأساسية وصورة PostgreSQL الخاصة بـ `compose.release.postgres.yaml` بالبصمة؛
  ويُفشل `scripts/ci/check-vulnerable-packages.sh` فحوص CI عند وجود تنبيهات NuGet بدرجة عالية أو حرجة؛ ويظل PDFsharp-MigraDoc على سلسلة إصدارات MIT 6.2.x
  (الإصدار 6.5 وما بعده مرخّص بـ AGPL)، ويتجاهل Dependabot الإصدارات الأحدث.

| سير العمل | المشغّل | الغرض |
|---|---|---|
| `ci.yml` | الدفع إلى `main` / `feature/**`، وطلبات السحب، والتشغيل اليدوي، و`workflow_call` | البناء وجميع مجموعات الاختبار على أربع منصات، وصورة Docker وCompose، وسياسة سير العمل، والحزم ذات الثغرات، والاختبار الذاتي لبرامج الإصدار النصية، وتحزيم SDK، وحزم أدوات CLI (التحزيم والتحقق والتثبيت من الحزم والتشغيل؛ ضمن المهمة *Dependencies, release scripts, plugin SDK package*). ويؤدي أيضًا دور بوابة CI لمرحلة الاختبار. |
| `codeql.yml` | الدفع وطلبات السحب إلى `main`، وأسبوعيًا | CodeQL لـ C#؛ لا تُرسل النتائج إلى فحص الكود البرمجي (code scanning) إلا عندما تكون قيمة `CODE_SCANNING_ENABLED` هي `true`، وإلا فيُحتفَظ بها في الناتج `codeql-csharp-sarif`. |
| `release.yml` | *Run workflow*، ودفع وسم إصدار أولي | مسار تنفيذ الإصدار. |
| `cla.yml` | طلبات السحب، والتعليقات | [فحص CCA](#the-cca-check). |
| `rerun-capacity.yml` | كل 15 دقيقة (على `main`)، ويدويًا | يعيد تشغيل مهام CI والإصدار التي ألغاها GitHub لأنه لم يتسلّمها أي مشغّل مستضاف (*The job was not acquired by Runner…*): فقط عمليات التشغيل الناتجة عن الدفع أو الوسوم أو التشغيل اليدوي في هذا المستودع، وفقط عندما تكون كل مهمة فاشلة إلغاءً من هذا النوع، وبحد أقصى ثلاث مرات لكل عملية تشغيل؛ ولا يملك سوى الصلاحية `actions: write` ولا يستخدم أي أسرار. |
| Dependabot | أسبوعيًا | NuGet وGitHub Actions وبصمات Dockerfile وCompose (طلبات السحب فقط). |

لا يوجد سير عمل للبناء ليلًا أو وفق أي جدول زمني آخر، ولا يُخطَّط لإضافة أي منها.

## إعداد المستودع لمرة واحدة {#one-time-setup}

لمالك المستودع، عبر واجهة الويب في GitHub (تتطلب *Settings* دور المسؤول). حتى الخطوة 7، يظل كل تشغيل لمسار الإصدار
تشغيلًا تجريبيًا.

1. **مجموعة قواعد الفروع** `all-branches-pull-requests-only` (*Settings → Rules → Rulesets → New branch ruleset*)، بحالة *Active*، وقائمة تجاوز
   فارغة، وتستهدف *Include all branches* و*Exclude by pattern* `dependabot/**` و`docs-screenshots` (الصور المنشورة التي تُستبدل عند كل إعادة توليد)
   و`maintainer/**` (فروع العمل الخاصة بالقائمين على الصيانة؛ ومع ذلك لا تصل إلى `main` إلا عبر طلب سحب يجتاز كل الفحوصات المطلوبة).
   القواعد: *Restrict deletions*؛ و*Require a pull request
   before merging* مع ضبط *Required approvals* على **0 ما دام هناك قائم واحد على الصيانة** (لا يسمح GitHub أبدًا لمؤلف طلب السحب بالموافقة على
   طلبه)، وعلى **1** بمجرد انضمام قائم ثانٍ على الصيانة (وعندئذٍ فعّل أيضًا *Dismiss stale approvals*، و*Require approval of the most recent reviewable
   push*، و*Require conversation resolution*)؛ و*Require status checks to pass* مع *Require branches to be up to date* والفحوصات
   `Build & test (ubuntu-latest)`، و`Build & test (windows-latest)`، و`Build & test (ubuntu-24.04-arm)`،
   و`Integration tests (windows-latest, part 2 of 3)`، و`Integration tests (windows-latest, part 3 of 3)`،
   و`Dependencies, release scripts, plugin SDK package`، و`Docker image + Compose (SQLite and PostgreSQL)`، و`Aspire AppHost (PostgreSQL
   profile)`، و`cca` ([فحص CCA](#the-cca-check))، على أن يكون مصدر كل منها GitHub Actions؛ و*Block force pushes*. لا تشترط
   `Build & test (macos-latest)` (لا يعمل macOS إلا عند الدفع إلى `main` وعند بوابة الإصدار وفي التشغيل اليدوي، ولا يعمل أبدًا لطلب سحب، ولذلك
   فإن اشتراط فحص macOS سيعطّل كل طلب سحب)، ولا `CodeQL (C#)` (فهو يعمل فقط لطلبات السحب التي تستهدف `main`).
   تعني قائمة التجاوز الفارغة أن القواعد تسري على الجميع، بما في ذلك المالك. إذا تعذّر على القائم الوحيد على الصيانة المتابعة بسبب القواعد، فأضف المالك بالخيار *For pull
   requests only*، ولا تستخدم *Always* أبدًا.
2. **مجموعة قواعد الوسوم** `release-tags` للنمط `v*`: *Restrict updates*، و*Restrict deletions*، و*Block force pushes*؛ واترك *Restrict creations*
   دون تحديد (ينشئ المسار الوسوم باستخدام `GITHUB_TOKEN`). التجاوز: المالك، بالخيار *Always*، لغرض واحد فقط هو حذف وسم خاطئ لم يُنشر
   أي إصدار به.
3. **إعدادات Actions**: اضبط *Workflow permissions* على **Read repository contents and packages permissions**؛ واترك *Allow GitHub Actions to create and
   approve pull requests* دون تحديد؛ واختر أشد متطلبات الموافقة لسير عمل طلبات السحب الواردة من نسخ المستودع المتفرعة التابعة لمساهمين خارجيين؛ واستخدم مشغّلات
   يستضيفها GitHub فقط. يحتفظ المشغّل المستضاف ذاتيًا بحالته بين المهام، لذا قد يترك طلب سحب خبيث واحد أثرًا تستغله مهمة إصدار
   لاحقة؛ أما المشغّلات التي يستضيفها GitHub فيُتخلّص منها بعد كل مهمة.
   يحظر GitHub المشغّل `pull_request_target` في المستودعات العامة ما لم تسمح به سياسة أحداث في Actions: أضف سياسة المستودع
   *Allow pull_request_target for the CCA check only* (REST: `POST /repos/{owner}/{repo}/actions/policies`) مع مسار سير العمل
   `.github/workflows/cla.yml` والحدثين المسموح بهما `issue_comment` و`pull_request_target`. لا يجوز لأي سير عمل آخر استخدام
   `pull_request_target` (`scripts/ci/check-workflows.py`)، ومن دون هذه السياسة لا يبدأ فحص CCA أبدًا.
4. **أمان الكود البرمجي** (Code security): فعّل تنبيهات Dependabot وتحديثات الأمان، وفحص الأسرار مع الحماية عند الدفع، وفحص الكود (code scanning)؛ ثم اضبط متغير
   المستودع `CODE_SCANNING_ENABLED` = `true`.
5. **البيئات** `test` (بلا مراجعين)، و`prerelease` و`release` (المراجعون المطلوبون: المالك، ثم القائمون على الصيانة لاحقًا؛ مع تعطيل *Prevent
   self-review* ما دام هناك قائم واحد على الصيانة؛ و**لا يجوز** للمسؤولين التجاوز)، على أن تقتصر كل بيئة على الفرعين `main` و`release/*`
   والوسم `v*`. أنشئها **قبل** الخطوة 7: ينشئ GitHub بيئة غير محمية دون تنبيه عندما يشير سير العمل إلى
   بيئة غير موجودة.
6. **التشغيل التجريبي**: اختر *Run workflow*، ثم `prerelease`، ثم رقم النسخة التجريبية التالية، مع تحديد *Dry run*؛ ويجب أن تظهر مرحلة الاختبار باللون الأخضر.
7. **تفعيل النشر**: اضبط متغير المستودع `RELEASE_PUBLISHING_ENABLED` = `true`.
8. **النسخة التجريبية الأولى** ([نشر نسخة تجريبية](#publishing-a-beta)): `v0.9.0-beta.1`.
9. **GHCR** بعد النسخة التجريبية الأولى: أتح الحزمة `ghcr.io/<owner>/contextindex` للعامة، واربطها بالمستودع، وامنح
   المستودع إذن *Write* ضمن *Manage Actions access*.
10. اختياري: **إصدارات غير قابلة للتعديل** (*Settings → General → Releases*، حيثما يتوفر هذا الخيار).
11. **فحص CCA**: السر `PERSONAL_ACCESS_TOKEN` للملف `cla.yml` ([أعلاه](#the-cca-check)).

## الإبلاغ عن الثغرات {#reporting-vulnerabilities}

أبلغ القائمين على الصيانة عن الثغرات سرًّا (راجع سياسة أمان المستودع) بدلًا من فتح مسألة عامة.

## صفحات ذات صلة {#related-pages}

- [الاختبارات](./testing.md)
- [ترحيلات قاعدة البيانات](./database-migrations.md)
- [الترقية](../installation/upgrading.md)
- [التحديثات](../administration/updates.mdx)

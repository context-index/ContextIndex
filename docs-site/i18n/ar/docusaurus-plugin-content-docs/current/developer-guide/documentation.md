---
title: "التوثيق ولقطات الشاشة"
description: "كيفية بناء موقع التوثيق هذا وكتابته وترجمته، وكيف يتحقق المكوّن Screenshot من أرقامه، وكيف يُنشئ مولّد لقطات الشاشة صور الموقع وREADME من التطبيق الفعلي."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

هذا الموقع جزء من المستودع: تُدار إصدارات الصفحات ولقطات الشاشة والمولّد الذي يُنشئها مع الكود البرمجي، لذا يمكن جمع تغيير شاشة وتحديث توثيقها في طلب سحب واحد. تشرح هذه الصفحة كيفية عمل هذه الأجزاء. وتجد الإرشادات الموجزة للكتّاب في `docs-site/README.md`.

## الموقع {#the-site}

| العنصر | التفاصيل |
|---|---|
| المولّد | [Docusaurus](https://docusaurus.io/) 3 مع TypeScript، في `docs-site/`. الإصدارات مثبّتة بدقة (يحتوي `.npmrc` على `save-exact=true`) وتُحفظ في المستودع مع `package-lock.json`. |
| Node.js | الإصدار 20 أو أحدث (`engines` في `package.json`؛ يُستخدم Node 24 للتطوير). الموقع هو الجزء الوحيد من المستودع الذي يحتاج إلى Node. |
| اللغات | لغات المنتج التسع (`LOCALES` في `docusaurus.config.ts`): الإنجليزية هي لغة المصدر، والعربية تُعرض من اليمين إلى اليسار. |
| العمل دون اتصال | لا يحمّل الموقع أي شيء من جهات خارجية: الخطوط هي ملفات المنتج نفسه (تُضمَّن أثناء البناء من `src/ContextIndex.Web/wwwroot/fonts`)، ويستخدم البحث فهرسًا محليًا يُبنى مع الموقع ([@easyops-cn/docusaurus-search-local](https://github.com/easyops-cn/docusaurus-search-local))، ولا توجد تحليلات. |
| الفهرسة | يُضبط `noIndex: true` ما دام الموقع نسخة معاينة: يُطلب من محركات البحث عدم فهرسته. |
| الصرامة | تُضبط `onBrokenLinks` و`onBrokenAnchors` و`onDuplicateRoutes` وخطّافات روابط Markdown وصوره جميعها على `throw`: أي رابط معطّل أو مرساة معطّلة يتسبب في فشل البناء. |

### الأوامر {#commands}

```bash
cd docs-site
npm ci                            # once, and after package-lock.json changes
npm run start                     # English at http://127.0.0.1:3000/ContextIndex/, reloads on every change
npm run start -- --locale ar      # one other language (de, fr, es, it, pt, tr, el, ar)
npm run build -- --locale en      # build English only: fast, and checks every link
npm run build                     # all nine languages into docs-site/build
npm run serve                     # serve the build with the language switcher at http://127.0.0.1:3000/ContextIndex/
npm run typecheck                 # TypeScript check of the configuration and components
```

يعرض خادم التطوير لغة واحدة في كل مرة؛ أما الموقع المبني فيحتوي على جميع اللغات (الألمانية في `/de/`، والعربية في `/ar/` …). شغّل `npm run build -- --locale en` قبل كل تثبيت تغييرات، وشغّل البناء الكامل باستخدام `npm run build` قبل تقديم طلب سحب.

### إعدادات التكوين {#configuration}

في أعلى `docs-site/docusaurus.config.ts`:

| إعداد | المعنى |
|---|---|
| `LICENSE_URL` | وجهة رابط **الترخيص** في رأس الصفحة وتذييلها: نص الترخيص المنشور، `https://github.com/context-index/ContextIndex/blob/main/LICENSE.md` (CISAL 1.0). |
| `SITE_URL` | عنوان URL العام للموقع، `https://context-index.github.io` (GitHub Pages)؛ ومتغير البيئة `DOCS_URL` لأي نشر آخر. |
| `BASE_URL` | المسار الأساسي، `/ContextIndex/` (فعنوان الموقع هو `https://context-index.github.io/ContextIndex/`)؛ ومتغير البيئة `DOCS_BASE_URL`. |
| `LOCALES` | اللغات؛ يحدد `localeConfigs` تسمياتها ولغة HTML (`de-CH` للألمانية) واتجاه العرض (`rtl` للعربية). |

### البنية {#structure}

| المسار | المحتوى |
|---|---|
| `docs/` | الصفحات الإنجليزية، بمجلد لكل قسم: `getting-started`، `installation`، `user-guide`، `administration`، `plugins`، `developer-guide`، `cli`، `mcp`، `http-api`، `troubleshooting`، `benchmarks`، `about` |
| `sidebars.ts` | بنية المعلومات: كل قسم وصفحة حسب ترتيب القراءة. يجب إضافة أي صفحة جديدة هنا. |
| `i18n/<locale>/` | الترجمات (راجع [ترجمة الصفحات](#translating-pages)) |
| `src/css/custom.css` | السمة: رموز ألوان المنتج (الفاتحة والداكنة)، والخطوط، والتنقل، والجداول، والتنبيهات، وأنماط `ci-ui` و`ci-msg` |
| `src/components/` | `Screenshot` (لقطات شاشة تراعي السمة واللغة وتتحقق من علاماتها المرقّمة) و`MadeInSwitzerland` (سطر التذييل) |
| `src/theme/` | امتداد صغير واحد للسمة: السطر السفلي من التذييل |
| `src/pages/` | الصفحة الرئيسية |
| `src/data/screenshots.json` | يكتبه مولّد لقطات الشاشة: حجم كل لقطة شاشة ونوعها وعلاماتها المرقّمة. لا تعدّله يدويًا أبدًا. |
| `screenshots/` | ليس في main (يتجاهله Git): لقطات الشاشة بالصيغة `img/docs/<name>.<lang>.<theme>.webp`، وتُجلب من الفرع `docs-screenshots` (راجع [أين تُحفظ الصور](#where-the-images-live)) |
| `scripts/` | `fetch-screenshots.mjs` و`check-screenshots.mjs` (راجع [أين تُحفظ الصور](#where-the-images-live)) |
| `static/img/brand/` | نسخ من الشعارات الموجودة في `docs/brand` |

## كتابة الصفحات {#writing-pages}

يُكتب التوثيق بأسلوب دليل استخدام جهاز: يتناول كل شاشة وعنصر تحكم وإعداد ورسالة، مع سببها وحلّها، بلغة يفهمها المستخدمون والمطورون الجدد.

- **البيانات الوصفية الافتتاحية**: `title` و`description`. الوصف جملة واحدة؛ وهو أيضًا المقتطف الذي يظهر في البحث. استخدم `.mdx` عندما تستورد الصفحة مكوّنات (لقطات الشاشة)، و`.md` في غير ذلك.
- **صفحة لكل شاشة** في دليل المستخدم، حسب ترتيب التنقل في المنتج: الغرض من الشاشة ومكان العثور عليها، ولقطة شاشة بعلامات مرقّمة، وقائمة مرقّمة تشرح كل رقم، ثم التفاصيل والإعدادات والرسائل والحلول وحالات الاستخدام والصفحات ذات الصلة. تتبع الصفحات المرجعية (CLI وMCP وHTTP API) الكود: كل أمر وخيار وأداة وخطأ.
- **انقل نصوص المنتج حرفيًا.** تأتي التسميات من `src/ContextIndex.Web/Resources/SharedResource.resx` (النصوص الإنجليزية)، والرسائل من الكود (`ServiceMessages.cs` وملفات الموارد والاستثناءات). ميّز تسميات الواجهة باستخدام `<span class="ci-ui">…</span>` والرسائل المقتبسة باستخدام `<span class="ci-msg">…</span>`. لا تختلق أي سلوك أو حدود أو قيم افتراضية أو رسائل: تحقّق من كل منها في `src/` و`tests/`.
- **التنبيهات**: `:::tip` و`:::info` و`:::note` و`:::warning` و`:::danger`، مع عنوان بين قوسين مربعين: `:::warning[Choose now]`.
- **العناوين** لها مراسٍ صريحة، `## The data directory {#the-data-directory}`، حتى تظل الروابط تعمل عند إعادة صياغة عنوان أو ترجمته.
- **الروابط** بين الصفحات هي روابط Markdown نسبية (`../troubleshooting/pgvector-not-available`، `./testing#tests`). يفشل البناء عند وجود روابط أو مراسٍ معطّلة.
- **الصفحات التي لم تُكتب بعد** تحتفظ بمربع المعلومات «هذه الصفحة قيد الكتابة» وقائمة الموضوعات التي ستغطيها، حتى يعرض الشريط الجانبي الخطة كاملة.
- **MDX**: الصفحات بتنسيق MDX، لذا تُفسَّر `{` و`<` خارج الكود على أنها تعبيرات JavaScript ووسوم. ضع العناصر النائبة مثل `{0}` أو `<path>` أو `<plugin>` داخل مقاطع كود مضمنة.

## المكوّن Screenshot {#the-screenshot-component}

```mdx
import Screenshot from '@site/src/components/Screenshot';

<Screenshot
  name="ai-models/card-pinned"
  alt="A second model pinned to the integrated GPU"
  marks={[{n: 1, region: 'pinned'}, {n: 2, region: 'pin-fallback'}, {n: 3, region: 'device'}, {n: 4, region: 'one-slot'}]}
/>
```

| الخاصية | المعنى |
|---|---|
| `name` | لقطة شاشة من المولّد، مثل `setup/page`. يجب أن تكون موجودة في `src/data/screenshots.json`. |
| `alt` | النص البديل (يُترجم مع الصفحة). |
| `marks` | العلامات المرقّمة المرسومة داخل الصورة، بقيمة `n` تبدأ من 1 بالتسلسل، ولكل منها اسم منطقتها. |
| `caption` | تعليق توضيحي اختياري أسفل الصورة. |
| `width` | الحد الأقصى الاختياري لعرض الصورة بوحدات بكسل CSS (افتراضيًا: عرض الصورة الأصلي، ضمن حدود العمود). |

ما يفعله:

- يعرض نسختَي السمة ويتيح لـCSS إظهار النسخة المطابقة لوضع ألوان الموقع (`ci-only-light`، `ci-only-dark`).
- تعرض كل صفحة اللقطة بلغتها. وإذا لم تتوفر لقطة الشاشة هذه بلغةٍ ما (أو لم تتوفر إحدى سمتَيها)، تُعرض اللقطة الإنجليزية؛ فالإنجليزية مطلوبة لكل لقطة شاشة.
- **يتحقق من العلامات.** يرسم المولّد الأرقام داخل الصورة، ويحدد أيضًا المناطق التي تُرقَّم. يقارن المكوّن `marks` الخاصة بالصفحة مع `marks` الخاصة بكل نسخة في `screenshots.json`، ويتسبب في فشل البناء عند اختلافها، بحيث تطابق القائمة المرقّمة أسفل الصورة محتواها دائمًا. تذكر رسالة الخطأ القائمتين، مثل
  `Screenshot "setup/page" (en, dark) has the numbers 1=database 2=administrator, the page declares 1=database.`
- تتسبب لقطة الشاشة المفقودة أيضًا في فشل البناء: `Screenshot "…" is missing; run the screenshot generator (tools/showcase --scenario docs).`
- ترتبط كل صورة بملفها بالحجم الكامل.

## مولّد لقطات الشاشة {#the-screenshot-generator}

تأتي جميع لقطات الشاشة من **التطبيق الفعلي**: يستضيف `tools/showcase` (وهو ليس جزءًا من الحل البرمجي) تطبيق الويب الفعلي الناتج من بناء هذا المستودع، على منفذ متاح في واجهة الاسترجاع المحلية وبأدلة بيانات جديدة، ويتحكم فيه باستخدام Playwright (Chromium)، ويركّب الصور. وله سيناريوهان.

### لقطات شاشة التوثيق (`--scenario docs`) {#documentation-screenshots}

```bash
dotnet run --project tools/showcase -c Release -- --scenario docs --postgres-admin "Host=127.0.0.1;Port=5432;Username=postgres"
```

| الخيار | التأثير |
|---|---|
| `--work <dir>` | مجلد العمل: أدلة البيانات، ونسخ مستودعات المشاريع النموذجية، واللقطات الخام (`docs-captures`). القيمة الافتراضية `artifacts/docs-screenshots` (يتجاهلها Git). |
| `--cache <dir>` | ذاكرة التخزين المؤقت للنماذج (نموذج التضمين ونماذج المحادثة، وتُحتفظ بها بين التشغيلات). القيمة الافتراضية `<work>/cache`. |
| `--site <dir>` | موقع التوثيق. القيمة الافتراضية `docs-site`: تُكتب الأحجام والعلامات في `src/data/screenshots.json`. |
| `--screenshots <dir>` | نسخة العمل المستخرجة من الفرع `docs-screenshots`، وفيها تُكتب الصور (`<dir>/img/docs`). القيمة الافتراضية `<site>/screenshots` (`npm run fetch-screenshots -- --worktree`). |
| `--langs a,b` | تشغيل بعض لغات المنتج التسع فقط (`en`، `de`، `fr`، `es`، `it`، `pt`، `tr`، `el`، `ar`). يُحتفظ بصور اللغات الأخرى ومدخلاتها في JSON. دون هذا الخيار تُشغَّل كل اللغات. |
| `--docs-steps a,b` | تشغيل بعض الخطوات فقط، بهذا الترتيب: `setup`، `models`، `admin` (بقية دليل المستخدم والإدارة، على نسخة من بيانات `models`)، `workspace` (جزء مساحة العمل من دليل المستخدم، على بيانات `models`)، `troubleshooting`. تحتاج `admin` و`workspace` إلى مجلد عمل سبق تشغيل `models` فيه. دون هذا الخيار تُشغَّل كل الخطوات. تُحتفظ بلقطات الخطوات الأخرى ومدخلاتها في JSON. |
| `--reuse-data` | الاحتفاظ بالمشاريع النموذجية المفهرسة من التشغيل السابق بدلًا من فهرستها مجددًا (لأعمال الالتقاط والقوالب). |
| `--compose-only` | عدم بدء التطبيق: إعادة تصيير الصور من اللقطات الأخيرة. يحصر `--only setup/,ai-models/card` ذلك في الأسماء التي تبدأ بهذه القيم. |
| `--postgres-admin <connection string>` | اتصال بصلاحيات مستخدم فائق في PostgreSQL مع تثبيت pgvector. دونه، تُتخطى لقطات شاشة إخفاقات PostgreSQL. |
| `--chat-models id,id` | معرّفات نماذج المحادثة في الكتالوج. القيمتان الافتراضيتان `granite-3.3-2b-instruct-q4km` و`qwen2.5-0.5b-instruct-q4km`. |
| `--hash-embeddings` | بديل لنموذج التضمين يعمل دون اتصال (حتمي، وليس دلاليًا). |

ما هو فعلي:

- البيانات هي **مشاريع عامة فعلية** (eShop وOpenIddict وMudBlazor وSpring PetClinic وFastAPI وGin)، تُستنسخ بسجل محدود عند تثبيتات تغييرات محددة (`Docs/RealRepositories.cs`) وتُفهرَس بنموذج التضمين الفعلي؛ ونماذج المحادثة نماذج محلية فعلية؛ وحالات الإخفاق فعلية (مثل دور PostgreSQL دون صلاحية CREATEDB). راجع [مشاريع نموذجية](../about/example-projects.md).
- تستخدم إخفاقات PostgreSQL **أدوارًا مؤقتة** (`Docs/PostgresFixtures.cs`): لا يُلغى تثبيت أي شيء، ولا تُمسّ أبدًا الأدوار التي تحمل الاسم نفسه ولم تُنشئها الأداة، ويُحذف كل ما تُنشئه بعد الانتهاء، ولا يُوقَف الخادم أو تُعاد تهيئته أبدًا.
- تُؤخذ كل لقطة شاشة بلغات المنتج التسع، وبالسمة الفاتحة والداكنة، في نافذة بأبعاد 1200 × 900 ومعامل مقياس جهاز 2.
  وتُبدَّل لغة الواجهة عبر ملف تعريف ارتباط الثقافة، كما يفعل منتقي اللغة؛ وتُعرض العربية من اليمين إلى اليسار وتنعكس علاماتها.
- يمكن تشغيل عدة عمليات للمولّد في الوقت نفسه، لكلٍّ منها مجلد `--work` خاص بها (ومن ثَمّ أدلة بيانات خاصة بها) وقيمة `--langs` خاصة بها: تحجز المضيفات
  منافذ متاحة في واجهة الاسترجاع المحلية، ولكل عملية متصفحها الخاص، ويمكن مشاركة ذاكرة التخزين المؤقت للنماذج، وتحمل أدوار PostgreSQL لاحقة مأخوذة من مجلد العمل
  (وتظهر في الصور دونها)، ويُدمج `screenshots.json` بحماية ملف قفل. ابنِ الأداة مرة واحدة (`dotnet build tools/showcase -c Release`) وشغّل العمليات
  من مخرجاتها، حتى لا تُبنى في الوقت نفسه.
- **تُرفض** أي لقطة شاشة قد تعرض اسم مستخدم Windows أو مسار ملف المستخدم التعريفي أو مجلد العمل
  (`Screenshot … would show '…' (a local path or the user name).`). حساب المسؤول هو `admin` / *مسؤول*، كما يقترح الإعداد؛ ولا تظهر أسماء أشخاص مختلقين.

### أين تُحفظ الصور {#where-the-images-live}

الصور **ليست في main**: فنحو 2000 ملف (تسع لغات وسمتان) تتغير مع كل تغيير في الواجهة ستجعل كل نسخة مستنسخة من المستودع أثقل. لذا تُحفظ في الفرع اليتيم
`docs-screenshots`، الذي لا يحتوي إلا على `img/docs/<name>.<lang>.<theme>.webp` وملف README؛ ويحتفظ main بالملف `src/data/screenshots.json` (الأحجام والعلامات).
ويضم المجلد `docs-site/screenshots/` (يتجاهله Git) نسختها المحلية:

| الأمر (داخل `docs-site/`) | الاستخدام |
|---|---|
| `npm run fetch-screenshots` | نسخة من `img/docs` في الفرع، للبناء والمعاينة. يجلب الفرع من `origin`، ويستخدم الفرع المحلي إن كان متقدّمًا عليه. الخيارات: `--remote`، `--branch`، `--depth 1`، `--ref <ref>`. |
| `npm run fetch-screenshots -- --worktree` | شجرة عمل Git (worktree) للفرع، يستخدمها المولّد: ثبّت الصور الجديدة فيها. |
| `npm run check-screenshots` | يتحقق من وجود كل صورة يسردها `screenshots.json`، ومن أن لكل لقطة شاشة صورها الإنجليزية. يُشغَّل قبل كل `npm run build`. |

ينسخ بناء الإنتاج الصور مرة واحدة إلى `build/img/docs`، وتشير إليها كل اللغات هناك (فلو وُضعت في المجلد الثابت لنُسخت إلى جزء كل لغة من البناء، تسع مرات).
ويقدّم خادم التطوير `screenshots/` بوصفه مجلدًا ثابتًا. ويجلب سير العمل `.github/workflows/docs-site.yml` الفرع بآخر تثبيت فيه فقط، ويبني جميع اللغات،
وينشر الموقع على GitHub Pages ما دام المستودع عامًا.

### أنواع الصور {#image-types}

| النوع | طريقة الالتقاط | التركيب |
|---|---|---|
| عرض الصفحة | `shots.PageAsync(page, variant, name, url, regions, marks, until, below, fade)`: النافذة من أعلى الصفحة حتى نهاية الصفحة أو العنصر `until` | الصفحة داخل نافذة متصفح (شريط عنوان يتضمن العنوان، وحد رفيع، وظل خفيف) على خلفية صور README، بعرض 1100 بكسل CSS. `fade`: تمتد النافذة خارج الحافة السفلية وتتلاشى عند الموضع الذي تستمر فيه الصفحة. |
| عرض تفصيلي | `shots.DetailAsync(page, variant, name, selector, regions, marks, pad, focus)`: عنصر واحد مقصوص بدقة | يُعرض عائمًا فوق الخلفية بحجمه الأصلي في التطبيق، مع مساحة داخلية واسعة حوله. `pad`: يكون العنصر جزءًا من مساحة أكبر ويُضاف له لوح بلون تلك المساحة؛ `focus`: الجزء المحيط بالمناطق المعلَّمة فقط، مع تلاشي الحواف المقصوصة. |
| مع علامات توضيحية | `regions` و`marks` لأي من النوعين | حتى خمس علامات: إطار يبتعد عن نص المنطقة وعناصر التحكم فيها، وشارة رقم عند بدايتها، وغطاء خفيف فوق البقية. ست علامات أو أكثر: شارات فقط، بجانب بداية كل منطقة. لا تغطي الشارات أي نص أو عناصر تحكم أو شارات أخرى أبدًا. |

`regions` قائمة بأسماء المناطق ومحدِّدات CSS داخل الصفحة أو العنصر. و`marks` قائمة بأسماء المناطق المطلوب ترقيمها، بالترتيب؛ ودونها، تُرقَّم كل المناطق حسب الترتيب المحدد.

### إضافة لقطة شاشة {#adding-a-screenshot}

1. ضع كود الالتقاط في السيناريو: دالة خطوة في `Docs/DocsScenario.cs` أو في ملف مستقل داخل `tools/showcase/Docs/`
   (يساعد تخصيص ملف لكل قسم على فصل العمل المتوازي)، وسجّل الخطوة بسطر واحد في `RunAsync`:
   `if (Runs("<step>")) await MyAreaAsync(browser);`.
2. في الخطوة، ابدأ مضيفًا، وكرّر عبر `DocsVariant.All` (لغات التشغيل الحالي، بالسمة الفاتحة والداكنة)، وافتح الصفحة واستدعِ `PageAsync` أو
   `DetailAsync` باسم `<area>/<shot>`، مع المناطق والعلامات. استخدم سمات `data-testid` أو محدِّدات ثابتة للمناطق.
3. شغّل خطوتك فقط: `--docs-steps <step>`. يدمج المولّد مدخلاتها في `src/data/screenshots.json` ويترك المدخلات الأخرى دون تغيير.
4. استخدم الصورة عبر `<Screenshot name="<area>/<shot>" marks={…} />` واشرح كل رقم في قائمة مرقّمة أسفلها.
5. افحص نسخ كل صورة (`screenshots/img/docs/<name>.<lang>.<theme>.webp`) قبل تثبيت تغييراتها: تُثبَّت الصور في `docs-site/screenshots`
   (الفرع `docs-screenshots`)، ويُثبَّت `screenshots.json` في main؛ وادفع الفرع أولًا.

عند العمل على القوالب، يعيد `--compose-only --only <area>/` تصيير الصور من اللقطات خلال ثوانٍ. قالب التركيب هو
`tools/showcase/templates/docs/shot.html`، ويصيّره `Docs/DocsComposer.cs` ثم يُرمَّز بتنسيق WebP
(بجودة 80 وألوان كاملة: إذ يؤدي استخدام PNG بلوحة ألوان محدودة إلى ظهور تدرجات متقطعة في الخلفية والظلال).

### صور العرض في README (السيناريو الافتراضي) {#readme-showcase-images}

دون `--scenario`، يُنشئ المولّد الصور التسويقية لملف README الخاص بالمستودع في `docs/images/showcase`:

```bash
dotnet run --project tools/showcase -c Release
```

يملأ البيانات بسبعة مشاريع توضيحية **مختلقة** (`Corpus/`، `demo-content/`: ملفات مصدر مولَّدة لكل حزمة تقنيات، إضافة إلى سجلات قرارات معمارية وأدلة تشغيل وكود مكتوبة يدويًا)، ويفهرسها، وينفّذ عمليات بحث REST واستدعاءات MCP فعلية، ويلتقط لوحة المعلومات والبحث والرسم البياني وصفحة المطورين والنماذج والمحادثة وصفحة عربية. تستخدم محادثة الذكاء الاصطناعي في هذه الصور إجابات مكتوبة مسبقًا (`ShowcaseChatBackend.cs`، وشارة النموذج «Scripted demo answers»)؛ وتشير استشهاداتها إلى المقاطع التي أعادتها عملية الاسترجاع الفعلية.

| الخيار | التأثير |
|---|---|
| `--work <dir>` | القيمة الافتراضية `artifacts/showcase` |
| `--out <dir>` | مجلد إخراج صور PNG. القيمة الافتراضية `docs/images/showcase` |
| `--reuse-data` | البدء باستخدام دليل البيانات الموجود في مجلد العمل |
| `--steps a,b` | التقاط بعض الخطوات فقط (`dashboard`، `search`، `graph`، `developers`، `models`، `chat`، `arabic`) |
| `--compose-only`, `--only hero,bento` | تصيير التركيبات فقط، أو بعضها فقط |
| `--hash-embeddings`, `--cache <dir>` | كما في سيناريو التوثيق |

التركيبات هي `hero` و`devices` و`perspective` و`floating` و`highlight` و`bento`، ولكل منها ملفا `<name>-light.png` و`<name>-dark.png`؛ ويوضح `tools/showcase/README.example.md` كيف يضمّنها ملف README باستخدام `<picture>` ومصادر للسمة الفاتحة والداكنة. تستخدم القوالب ألوان العلامة التجارية وخطوط المنتج والتكوينات الثابتة للشعار من `docs/brand`.

## ترجمة الصفحات {#translating-pages}

الإنجليزية هي اللغة المصدر. الترجمة نسخة من الملف الإنجليزي في المسار نفسه ضمن `i18n/<locale>/`:

```text
docs-site/docs/getting-started/first-run-setup.mdx
docs-site/i18n/de/docusaurus-plugin-content-docs/current/getting-started/first-run-setup.mdx
```

| الملف | ما يترجمه |
|---|---|
| `i18n/<locale>/docusaurus-plugin-content-docs/current/…` | الصفحات |
| `i18n/<locale>/docusaurus-plugin-content-docs/current.json` | تسميات الشريط الجانبي |
| `i18n/<locale>/docusaurus-theme-classic/navbar.json`, `footer.json` | رأس الصفحة وتذييلها |
| `i18n/<locale>/code.json` | نصوص مكوّنات React وصفحاتها |

تظهر الصفحة التي لم تُترجم بعد بالإنجليزية عند اختيار تلك اللغة، لذا يمكنك إكمال ترجمة أي لغة صفحةً بصفحة. بعد تغيير نصوص المكوّنات أو شريط التنقل أو تذييل الصفحة، حدّث ملفات JSON باستخدام `npm run write-translations -- --locale de` (يحتفظ بالترجمات الحالية ويضيف مفاتيح جديدة بالنص الإنجليزي).

الأعراف المتّبعة:

- **الألمانية**: صيغة المخاطبة غير الرسمية "du" والإملاء السويسري (دون "ß"). **العربية**: العربية الفصحى المعاصرة. تتبع اللغات الأخرى أسلوب ترجمة المنتج نفسه (راجع [التوطين](./localization.md#translation-rules)).
- تُكتب **تسميات الواجهة** تمامًا كما يعرضها المنتج بتلك اللغة: خذها من
  `SharedResource.<lang>.resx`، لتطابق الوثائق ما يظهر على الشاشة.
- أبقِ الكود البرمجي والأوامر والمعرّفات ومفاتيح التهيئة وأسماء الملفات وعناوين URL ومفاتيح البيانات الوصفية في بداية الملف وخصائص المكوّنات (`name`، `region`) ومعرّفات روابط العناوين وأنواع التنبيهات وبنية Markdown دون تغيير. ترجم `title` و`description` و`alt` و`caption` وعناوين التنبيهات والنص.
- راجع كل ترجمة: تأكّد من سلامة البنية وعمل الروابط ومعرّفات العناوين (يتحقّق منها `npm run build`) وعدم إضافة أي شيء أو حذفه.

## ترقية Docusaurus {#upgrading-docusaurus}

نفّذ الترقية بتأنٍ: اختر إصدارات مضى على صدورها أسبوعان على الأقل، وعدّل `package.json`، وشغّل `npm install` و`npm run build`، وتحقّق من الصفحات في الوضعين الفاتح والداكن وباللغة العربية.

## صفحات ذات صلة {#related-pages}

- [نظام التصميم](./design-system.md): رموز التصميم والخطوط والهوية البصرية للمنتج التي يعيد الموقع استخدامها.
- [التوطين](./localization.md): ترجمات المنتج.
- [المساهمة والإصدارات](./contributing.md).
- [مشاريع نموذجية](../about/example-projects.md).

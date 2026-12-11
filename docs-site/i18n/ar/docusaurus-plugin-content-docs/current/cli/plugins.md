---
title: "contextindex plugins"
description: "عرض حزم المكوّنات الإضافية وتثبيتها وتحديثها وإلغاء تثبيتها من سطر الأوامر، مع التحقق نفسه وسياسة التوقيع نفسها وسجل التدقيق نفسه كما في الإدارة ← المكوّنات الإضافية."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

ينفّذ `contextindex plugins` عمليات الحزم المتاحة في *الإدارة ← المكوّنات الإضافية* للمشغّلين الذين لديهم وصول إلى الخادم، مع التحقق نفسه وسياسة التوقيع نفسها وسجل التدقيق نفسه. وهو مفيد عند نشر الحزم باستخدام البرامج النصية، أو عندما لا ترغب في رفعها عبر المتصفح.

```text
contextindex plugins [list]
contextindex plugins install <package.cipkg>
contextindex plugins uninstall <plugin-id>
```

أي أمر فرعي آخر، أو وسيطة مفقودة، يؤدي إلى طباعة <span class="ci-msg">error: Usage: contextindex plugins list | install
&lt;package.cipkg&gt; | uninstall &lt;plugin-id&gt;</span> (رمز الخروج `2`).

:::danger[تعمل المكوّنات الإضافية بأذونات ContextIndex]

يقبل ContextIndex الإضافات التي وقّعها ContextIndex فقط. يراجع المسؤول الأذونات المطلوبة ويوافق على التثبيت أو التحديث قبل تشغيل الإضافة. لا يُسمح بالإضافات غير الموقّعة إلا في بيئة `Development`.

:::

## plugins list {#plugins-list}

```text
Plugin loading: enabled; directory: /srv/contextindex/plugins
Installation id: fc535d39-c8b6-4e56-88a7-157cc5ab74f3
acme.proto  1.2.0  not-approved  publisher: trusted ContextIndex  acme.proto/Acme.Proto.dll
```

- السطر 1: ما إذا كان تحميل المكوّنات الإضافية مفعَّلًا. إن لم يكن كذلك، يعرض السطر المتغير الذي يفعّله. ثم يعرض مجلد المكوّنات الإضافية.
- `Installation id`: معرّف هذا التثبيت الذي ترتبط به المكوّنات الإضافية المرخّصة.
- سطر واحد لكل حزمة مكوّن إضافي: معرّف المكوّن الإضافي وإصداره و**حالته** والتحقق من الناشر والمسار داخل مجلد المكوّنات الإضافية.
- عند عدم وجود حزم: <span class="ci-msg">No plugins installed.</span>

| الحالة | المعنى |
|---|---|
| `blocked-by-configuration` | تحميل المكوّنات الإضافية متوقف (`ContextIndex:Plugins:Enabled = false`). |
| `not-approved` | مثبَّت، بانتظار اعتماد مسؤول. |
| `changed` | يوجد ملف يختلف عن الملف المعتمد؛ راجع المكوّن الإضافي واعتمده مجددًا. |
| `approved` | معتمد، لكنه لم يُحمَّل بعد. |
| `active` | محمَّل وقيد التشغيل. |
| `failed` | فشل التحميل أو التسجيل؛ يعرض تطبيق الويب السبب. |
| `requires-restart` | يسري التفعيل أو التعطيل بعد إعادة التشغيل. |
| `update-available` | ثُبّت إصدار جديد؛ يستمر الإصدار النشط في العمل حتى اعتماد الإصدار الجديد. |

| الناشر | المعنى |
|---|---|
| `trusted <publisher>` | موقَّع بمفتاح ناشر موثوق به. |
| `untrusted` | موقَّع، لكن بمفتاح لا يثق به هذا التثبيت. |
| `unsigned` | بلا توقيع. |
| `invalid` | التوقيع لا يطابق الحزمة. |
| `no manifest` | ليس حزمة تحتوي على ملف بيان (مثل تجميعة منفردة). |

## plugins install {#plugins-install}

يثبّت حزمة `.cipkg`، أو **يحدّث** مكوّنًا إضافيًا مثبَّتًا إلى إصدار الحزمة.

| الوسيطة / الخيار | التأثير |
|---|---|
| `<package.cipkg>` | مسار ملف الحزمة (تُحدَّد المسارات النسبية انطلاقًا من المجلد الحالي). |

تُفحَص الحزمة تمامًا كما تُفحَص عند رفعها في تطبيق الويب: حد الحجم، وملف البيان، ومطابقة SHA-256 لكل ملف مع ملف البيان، ووجود تجميعة مكوّن إضافي واحدة في جذر الحزمة بمعرّف ثابت يطابق ملف البيان، والتوافق مع هذا الإصدار من ContextIndex، وتوقيع الناشر. ثم تُنقَل الملفات إلى `<plugins>/<plugin-id>/`. يعرض تطبيق الويب قيد التشغيل الحزمة فورًا، دون إعادة تشغيل.

المخرجات عند النجاح:

```text
installed: acme.proto 1.2.0
Publisher: trusted 'ContextIndex', key 1a2b …
SHA-256: 3f…
Acme Proto 1.2.0 was installed. Review and approve it to activate it.
Approve it under Administration → Plugins; it runs only after the approval.
```

الكلمة الأولى هي النتيجة: `installed` أو `updated` (مع `(was <version>)`) أو `unchanged`
(<span class="ci-msg">This exact package is already installed.</span>). عند تحديث مكوّن إضافي نشط، تكون الرسالة
<span class="ci-msg">Version &lt;new&gt; was installed. Version &lt;old&gt; stays active until you approve the update; approving switches
without a restart.</span> تليها تحذيرات على stderr، مثل <span class="ci-msg">warning: Another copy of this plugin is in the
plugins directory (&lt;path&gt;); remove it so that only one version can be approved.</span>

### أخطاء التثبيت {#install-errors}

جميعها برمز الخروج `2`؛ وتُسجَّل الحزمة المرفوضة في سجل التدقيق.

| الرسالة | السبب والحل |
|---|---|
| <span class="ci-msg">error: '&lt;path&gt;' does not exist.</span> | مسار الملف غير صحيح. |
| <span class="ci-msg">… The package signature is invalid - the package was modified after it was signed or the signature is damaged: …</span> | عُدِّلت الحزمة أو تعرضت للتلف. احصل عليها مجددًا من الناشر. |
| <span class="ci-msg">… The plugin is not compatible with this ContextIndex: …</span> | يحتاج المكوّن الإضافي إلى إصدار آخر من API المكوّنات الإضافية أو من ContextIndex. |
| <span class="ci-msg">… The package is empty.</span> / <span class="ci-msg">The package is larger than &lt;n&gt; MB (ContextIndex:Plugins:MaxPackageSizeMegabytes).</span> | ملف تالف أو كبير جدًا. |
| <span class="ci-msg">… The manifest lists '&lt;file&gt;', which is not in the package.</span>، <span class="ci-msg">'&lt;file&gt;' does not match the SHA-256 in the manifest.</span>، <span class="ci-msg">'&lt;file&gt;' is in the package but not listed in the manifest's files.</span> | الحزمة لا تطابق ملف بيانها. |
| <span class="ci-msg">… The package contains no assembly with a public IContextIndexPlugin implementation.</span> وفحوصات التجميعة الأخرى | حزمة المكوّن الإضافي غير صالحة؛ تواصل مع الناشر. |
| <span class="ci-msg">… The folder for this plugin id already exists in the plugins directory and does not contain this plugin. Remove it first.</span> | يعترض التثبيتَ مجلدٌ غريب يحمل معرّف المكوّن الإضافي. |

## plugins uninstall {#plugins-uninstall}

يلغي اعتمادات المكوّن الإضافي، ويعطّله، وينقل مجلده إلى خارج مجلد المكوّنات الإضافية. يُحتفَظ بترخيصه وبياناته المحمية، لذا فإن إعادة تثبيته تستعيد المكوّن الإضافي بترخيصه.

| المخرجات | المعنى |
|---|---|
| <span class="ci-msg">The plugin was removed and deactivated without a restart. Its license and protected data are kept.</span> | اكتملت العملية. |
| <span class="ci-msg">The plugin was removed. It contributes source connectors or embedding providers and stays active until ContextIndex is restarted.</span> | أعد تشغيل تطبيق الويب لإلغاء تحميله. |

| الخطأ (رمز الخروج `2`) | السبب |
|---|---|
| <span class="ci-msg">error: No installed plugin has this id.</span> | المعرّف غير صحيح؛ يعرض `plugins list` المعرّفات. |
| <span class="ci-msg">error: This plugin lies directly in the plugins directory (not in its own folder); remove its files manually.</span> | مكوّن إضافي نُسخ يدويًا إلى جذر المجلد. |
| <span class="ci-msg">error: The folder '&lt;folder&gt;' also contains other plugins (&lt;path&gt;); remove the files manually.</span> | تتشارك عدة مكوّنات إضافية مجلدًا واحدًا. |

## الأذونات وبيانات الاعتماد {#permissions-and-credentials}

الأذونات التي يعلنها المكوّن الإضافي (واجهة API للمكوّنات الإضافية 1.6: مضيفات الشبكة، ونقاط الاتصال في الشبكة، وبيانات الاعتماد، والقدرات
الحساسة)، بعمليات التحقق نفسها وسجل التدقيق نفسه المستخدمَين في *الإدارة ← المكوّنات الإضافية* ([الأذونات](../administration/plugins.mdx#permissions)).
وتعمل محليًا على دليل البيانات، أو تعمل مع الخيار `--server` على خادم قيد التشغيل.

```text
contextindex plugins permissions [plugin-id] [--json]
contextindex plugins permission-grant <plugin-id> <permission-id[,permission-id…]|all> [--address <url>|network:@<name>=<url>,…]
contextindex plugins permission-deny <plugin-id> <permission-id[,permission-id…]|all> [--yes]
contextindex plugins credential-set <plugin-id> <name>
contextindex plugins credential-remove <plugin-id> <name> [--yes]
contextindex plugins approve <plugin-id> --grant <ids|all> [--deny <ids>] [--address <url>]
```

| الأمر | ما يفعله |
|---|---|
| `permissions` | كتلة لكل مكوّن إضافي: ملخّصه (`none` أو `granted` أو `limited` أو `pending` أو `denied`)، ثم سطر لكل إذن يتضمن حالته، ومعرّفه (`network:<host>` أو `network:@<endpoint>` أو `credential:<name>` أو `capability:<name>`)، والمخططات والمنافذ أو عنوان نقطة الاتصال، وما إذا كانت لبيانات الاعتماد قيمة مخزّنة (دون القيمة نفسها أبدًا)، والغرض. |
| `permission-grant` | يسمح بأذونات؛ وتحتاج نقطة الاتصال في الشبكة إلى عنوانها (`--address http://search.internal:8080`؛ ولنقلها إلى خادم آخر شغّل الأمر مجددًا بعنوان آخر). ويُنشَّط المكوّن الإضافي الذي أصبحت جميع أذوناته الإلزامية مسموحًا بها عندما يكون معتمدًا. |
| `permission-deny` | يرفض أذونات (بعد طلب التأكيد)؛ ويُبقي الإذن الإلزامي المرفوض المكوّن الإضافي معطَّلًا. |
| `credential-set` | يُدخل بيانات اعتماد أو يستبدلها: تأتي القيمة من مطالبة إدخال (دون عرض ما يُكتب) أو من `CONTEXTINDEX_SECRET`، وتُشفَّر على الخادم ولا تُطبع أبدًا. |
| `credential-remove` | يزيل بيانات اعتماد مخزّنة (بعد طلب التأكيد). |
| `approve --grant/--deny/--address` | يبتّ في الأذونات مع الاعتماد؛ ويحتاج كل إذن ينتظر القرار إلى قرار. |

تُطبع الأخطاء بالصيغة `error: …` مع رمز خروج غير صفري، مثل `error: Grant or deny every permission the plugin asks for: …`
أو `error: Enter the address of network:@search (Search service) to grant it.` راجع [الإضافات](../administration/plugins).

## التراخيص والمقاعد {#licenses-and-seats}

إجراءات التراخيص في *الإدارة ← المكوّنات الإضافية* ([التراخيص](../administration/plugins.mdx#licenses))، بعمليات التحقق نفسها وسجل التدقيق
نفسه (المنفِّذ هو `cli:<مستخدم نظام التشغيل>`). وتعمل محليًا على دليل البيانات، أو تعمل مع الخيار `--server` على خادم قيد التشغيل
([مرجع CLI](./reference.mdx#plugins)). وتُفعَّل المقاعد عبر الإنترنت، لذا يحتاج الجهاز الذي يُجري التفعيل إلى اتصال بالإنترنت (وفي الوضع
البعيد يكون هذا الجهاز هو الخادم).

```text
contextindex plugins licenses
contextindex plugins license <plugin-id> [--json]
contextindex plugins license-set <plugin-id> <license.cilic>
contextindex plugins license-remove <plugin-id>
contextindex plugins license-settings [--warning-days n] [--email-rule any-administrator|specific-user] [--user <user-id>]
contextindex plugins seat-activate-online <plugin-id> --email <e-mail> [--seat n]
contextindex plugins seat-transfer <plugin-id> --email <e-mail>
contextindex plugins seat-deactivate <plugin-id> --out <file.ciseatrcpt> [--certificate <id>] [--reason <text>] [--online | --no-online] [--yes]
contextindex plugins seat-receipt <plugin-id> <receipt-id> --out <file.ciseatrcpt>
# التفعيل دون اتصال فقط (ContextIndex:Plugins:Licensing:AllowOfflineActivation مع ترخيص صادر للاستخدام دون اتصال):
contextindex plugins seat-claim <plugin-id> <seat>
contextindex plugins seat-request <plugin-id> --email <e-mail> --out <file.ciseatreq> [--seat n] [--replaces <receipt.ciseatrcpt>]
contextindex plugins seat-import <plugin-id> <seat.ciseat>
```

| الأمر | ما يفعله |
|---|---|
| `licenses` | سطر لكل ترخيص مثبَّت: المكوّن الإضافي، والحالة (`valid`، `expiring-soon`، `grace`، `expired`، `seat-not-activated`، `email-mismatch`، `hardware-changed`، …)، ومعرّف الترخيص، والمرخَّص له، وتاريخ الانتهاء مع الأيام المتبقية، والمقاعد، ومقعد هذا التثبيت. |
| `license` | ترخيص واحد: الحالة والسبب، والمدة، والبريد الإلكتروني للعميل ومدى مطابقته لحساب (`MISMATCH: …` مع السبب)، والمكوّنات الإضافية، والتسلسل، وطريقة تفعيل المقاعد، والمقاعد، وهذا المقعد، والربط بالأجهزة (`HARDWARE CHANGED` عندما يكون المقعد مرتبطًا بأجهزة أخرى)، والشهادات والإيصالات. ويطبع الخيار `--json` المستند نفسه الذي تعيده HTTP API. |
| `license-set` | يثبِّت ترخيصًا أو يستبدله أو **يجدده**؛ ويُطبَّق التجديد دون إعادة تثبيت المكوّن الإضافي. |
| `license-settings` | يعرض أو يغيّر مهلة التنبيه قبل انتهاء الصلاحية (بالأيام) وقاعدة مطابقة البريد الإلكتروني؛ ويُظهر هل التفعيل دون اتصال مسموح به على هذا الخادم (وهو إعداد للخادم لا يُغيَّر من هنا). |
| `seat-activate-online` | يفعِّل مقعدًا عبر خدمة الترخيص التي يحددها الترخيص (ومقعدًا محجوزًا مع `--seat`): لا يحمل الطلب من مكوّنات أجهزة هذا الجهاز سوى تجزئاتها، ثم يُتحقَّق من شهادة المقعد وتُستورد. وعند غياب الاتصال: `error: No connection to the license service …` بعد استنفاد المحاولات. |
| `seat-transfer` | ينقل مقعد هذا التثبيت المرتبط بأجهزة أخرى (`hardware-changed`) إلى هذا الجهاز عبر الإنترنت؛ ويحدّ الناشر من عدد عمليات النقل في كل فترة. |
| `seat-deactivate` | يحرِّر مقعد هذا الجهاز (بعد طلب التأكيد؛ ويُستخدم `--yes` في البرامج النصية)، ويكتب الإيصال الموقَّع، ويُبلغ خدمة الترخيص بالتحرير إذا كان الترخيص يحدد خدمة (ولا يُبلغها مع `--no-online`). |
| `seat-receipt` | يكتب مجددًا إيصالًا أُنشئ سابقًا. |
| `seat-claim`، `seat-request`، `seat-import` | للتفعيل دون اتصال فقط، وبالاتفاق مع الناشر: تفعيل مقعد محجوز محليًا، وكتابة طلب تفعيل موقَّع بمفتاح التثبيت (ويُرفق الخيار `--replaces` إيصال مقعد محرَّر)، واستيراد شهادة المقعد. وفي غير ذلك تُرفض: `error: Offline activation is switched off on this server: …`. |

تُطبع الأخطاء (عدم وجود ترخيص، أو بريد إلكتروني دون حساب، أو شهادة لتثبيت آخر، أو رفض خدمة الترخيص مع رمزها) بالصيغة `error: …` مع رمز
خروج غير صفري.

## أمثلة {#examples}

```bash
contextindex plugins install ./acme-proto-1.2.0.cipkg
contextindex plugins list
contextindex plugins uninstall acme.proto
```

PowerShell:

```powershell
contextindex plugins install .\acme-proto-1.2.0.cipkg
```

## صفحات ذات صلة {#related-pages}

- [المكوّنات الإضافية](../administration/plugins.mdx)
- [مرجع CLI](./index.md).
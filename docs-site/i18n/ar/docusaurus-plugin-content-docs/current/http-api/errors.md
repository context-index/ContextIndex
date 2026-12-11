---
title: الأخطاء
description: تنسيق تفاصيل المشكلة (RFC 9457) لكل خطأ في واجهة HTTP API، ورموز المشكلات، وأخطاء التحقق، وتقييد معدل الطلبات، وحدود الحجم، وسبب كل منها وحلّه.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

كل خطأ في `/api/...` هو كائن **تفاصيل المشكلة** (RFC 9457، المعروف سابقًا باسم RFC 7807) بنوع المحتوى
`application/problem+json`، في جميع البيئات، بما فيها بيئة Development. لا تحتوي الاستجابات مطلقًا على تتبّعات مكدس الاستدعاءات أو SQL أو تفاصيل داخلية لنظام ملفات
الخادم أو ترويسات الطلب أو ملفات تعريف الارتباط؛ إذ تُسجَّل الأخطاء غير المتوقعة على الخادم، ويُردّ عليها برسالة عامة.

## التنسيق {#the-format}

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Not found",
  "status": 404,
  "detail": "The document was not found or you do not have access to it.",
  "traceId": "00-af04fd4b3ac6e222689bbb080e2995f4-f07eb072d99f86e4-02"
}
```

| العضو | المعنى |
|---|---|
| `type` | رابط إلى حالة HTTP في RFC 9110 (للحالة `429`: RFC 6585، `https://tools.ietf.org/html/rfc6585#section-4`؛ و`about:blank` للحالة التي ليس لها رابط من هذا النوع). يصف الحالة، وليس مشكلة ContextIndex. |
| `title` | ملخص قصير وثابت لنوع المشكلة، مثل `Invalid request` أو `Forbidden` أو `Conflict`؛ وفي غير ذلك، العبارة التي تصف سبب الحالة. |
| `status` | رمز حالة HTTP، مكرّرًا. |
| `detail` | ما حدث من خطأ بالتحديد، باللغة الإنجليزية. اعرضه للمستخدم. تحصل المشكلة التي ليس لها رسالة خاصة بها على جملة تناسب حالتها، مثل <span class="ci-msg">The request conflicts with the current state of the resource.</span> |
| `traceId` | معرّف تتبّع W3C للطلب. أدرجه عند الإبلاغ عن مشكلة؛ إذ يحمل إدخال الطلب في سجل الخادم المعرّف نفسه. |
| `errors` | لمشكلات التحقق فقط: كائن يضم إدخالًا واحدًا لكل حقل مخالف، وكل إدخال قائمة رسائل. |
| `code` | للمشكلات التي ينبغي للعميل معالجتها برمجيًا فقط: معرّف ثابت، راجع [رموز المشكلات](#problem-codes). |
| أعضاء إضافية | تضيف بعض المشكلات بيانات: `candidates` و`reasons` و`role` و`fix` و`fallbackProvider` و`projectId` و`releasesUrl`. |

تحتوي كل مشكلة يكتبها الخادم على `type` و`title` و`status` و`detail`، إضافةً إلى `traceId`؛ إذ يستكمل الخادم الأعضاء الناقصة في المشكلة
قبل إرسالها. اكتب تطبيقات العميل بحيث تعتمد على `status` وعلى `code` عند وجوده. أما `title` و`detail` فمخصّصان للقراءة البشرية؛ ويمكن أن يتغير `detail` بين الإصدارات.

:::note[الرسائل باللغة الإنجليزية]

تكون رسائل أخطاء API وMCP باللغة الإنجليزية مهما كانت لغة الواجهة أو قيمة `Accept-Language`. تعرض واجهة الويب رسائل الخدمة نفسها
مترجمةً.

:::

## أخطاء التحقق (400) {#validation-errors}

يجري التحقق من المعلمات قبل تنفيذ نقطة النهاية. تسمّي مشكلة التحقق كل حقل مخالف في `errors`، ويكرّر `detail`
الخطأ الأول بصيغة `field: message`:

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Invalid request", "status": 400,
  "detail": "mode: 'fuzzy' is not allowed. Allowed values: hybrid, keyword, semantic.",
  "errors": { "mode": ["'fuzzy' is not allowed. Allowed values: hybrid, keyword, semantic."] },
  "traceId": "00-…"
}
```

| الرسالة (في `errors`) | السبب | الحل |
|---|---|---|
| رسالة المعلمة نفسها، مثل <span class="ci-msg">The search text is required.</span> (`q`)؛ وفي غير ذلك <span class="ci-msg">This parameter is required.</span> | معلمة مطلوبة مفقودة أو فارغة (`q` أو `key` أو `path` أو `repository` أو …) | أرسل المعلمة. |
| <span class="ci-msg">'\{value}' is not allowed. Allowed values: \{list}.</span> | قيمة خارج مجموعة محددة (`mode` أو `direction` أو `minimumCertainty` أو `storage` أو `format` أو `range` أو `groupBy` أو …)، مع إجراء المقارنة دون تمييز حالة الأحرف | استخدم إحدى القيم المدرجة. |
| <span class="ci-msg">Must be at least \{n}.</span> | عدد أقل من الحد الأدنى (`page=0` أو `offset=-1` أو `pageSize=0`) | استخدم عددًا يساوي الحد الأدنى أو يزيد عليه. القيم **الأعلى** من الحد الأقصى ليست خطأً؛ إذ تُخفَّض إلى الحد المسموح به. |
| <span class="ci-msg">At most \{n} characters are allowed.</span> | نص يتجاوز الحد الأقصى لطوله (مثل `q` أطول من 1,000 حرف) | اختصر النص. |
| <span class="ci-msg">'\{value}' is not valid here: expected \{what}.</span> | قيمة لا يمكن قراءتها وفق نوع المعلمة: `page=abc` (<span class="ci-msg">expected a whole number</span>)، أو `sourceId=not-a-guid` (<span class="ci-msg">expected a GUID such as 3f9c2a7e-5b1d-4c8e-9a6f-2d7b8e1c4a90</span>)، أو تاريخ (<span class="ci-msg">expected a date and time such as 2026-11-22T08:30:00Z</span>)، أو `true`/`false` | أرسل القيمة بالصيغة المتوقعة. بالنسبة إلى المجموعات المحددة، تسرد الرسالة القيم المسموح بها. |

حالة `400` أخرى دون `errors`، وبعنوان `Invalid request`:

| التفاصيل | السبب | الحل |
|---|---|---|
| <span class="ci-msg">At most 50 values are allowed for '\{name}'.</span> | أُرسلت معلمة متكررة (`project` أو `kind` أو `relationKind` أو …) أكثر من 50 مرة | أرسل 50 قيمة على الأكثر، أو احذف عامل التصفية لاستخدام جميع القيم. |

### متون الطلبات {#request-bodies}

| الحالة | الرسالة | السبب | الحل |
|---|---|---|---|
| 400 | <span class="ci-msg">body: The request body is not valid JSON (line 1, position 14).</span> | خطأ في صياغة JSON؛ ويشير الموضع إليه | صحّح JSON. |
| 400 | <span class="ci-msg">expiresInDays: Expected a whole number (line 1, position 32).</span> | قيمة من نوع غير صحيح؛ ويُذكر اسم الحقل (الحقول المتداخلة بصيغة `options.temperature`، وعناصر القوائم بصيغة `folders[0].path`). النوع المتوقَّع هو أحد الأنواع التالية: عدد صحيح، أو عدد، أو true أو false، أو قيمة نصية (سلسلة JSON)، أو GUID، أو تاريخ ووقت، أو قائمة (مصفوفة JSON)، أو كائن، أو تعداد (<span class="ci-msg">one of: …</span>). | أرسل القيمة بنوع JSON الصحيح. |
| 400 | <span class="ci-msg">This property is required.</span> (لكل خاصية مفقودة) | خصائص مطلوبة في الجسم مفقودة | أضفها. |
| 400 | <span class="ci-msg">body: A JSON request body is required.</span> | تحتاج نقطة النهاية إلى متن طلب، ولم يُرسَل أي متن | أرسل متنًا بتنسيق JSON (`{}` عندما تكون جميع الخصائص اختيارية). |
| 415 | <span class="ci-msg">Send the request body as JSON with the header Content-Type: application/json.</span> (العنوان `Unsupported media type`) | أُرسل الجسم بنوع محتوى آخر | اضبط `Content-Type: application/json`. |

### القواعد التي تتحقق منها الخدمات {#service-validation}

تتحقق الخدمة من القواعد التي تعتمد على أكثر من قيمة واحدة أو على بيانات مخزّنة (مجلد مشروع خارج المجلدات الجذرية المسموح بها، أو ملف تضمين تعريفي غير معروف،
أو إعدادات نظام غير صالحة، أو اسم مفتاح API). وتنتج عنها حالة `400` بعنوان `Validation failed`، ويستخدم `errors`
اسم الخاصية مفتاحًا، مثل `Folders[docs].Path` لمجلد في مشروع، أو `SearchDefaultPageSize` لإعداد في النظام. ويُبلَّغ عن مخالفة قاعدة
تربط بين قيمتين عند القيمة التي تخالفها. وكما في مشكلات التحقق الأخرى، يكرّر `detail` الخطأ الأول بصيغة
`field: message`؛ ويحتوي `errors` على جميع الأخطاء.

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Validation failed", "status": 400,
  "detail": "Folders[docs].Path: An absolute folder path is required.",
  "errors": { "Folders[docs].Path": ["An absolute folder path is required."] },
  "traceId": "00-…"
}
```

قاعدة الخدمة التي تسمّي معلمة استعلام (مثل <span class="ci-msg">'from' must be before 'to'.</span>) تُعدّ مشكلة تحقق
لتلك المعلمة (العنوان `Invalid request`).

## المصادقة والتخويل {#authentication-and-authorization}

| الحالة | العنوان | التفاصيل | السبب | الحل |
|---|---|---|---|---|
| 401 | `Unauthorized` | <span class="ci-msg">Authentication is required: sign in to the web UI (browser session) or send an API key as 'Authorization: Bearer cix_...'.</span> | لا توجد بيانات اعتماد، أو مفتاح API غير معروف أو منتهي الصلاحية أو مُلغى، أو حساب مالك المفتاح معطَّل، أو رمز OAuth غير صالح | أرسل مفتاحًا صالحًا؛ وأنشئ مفتاحًا جديدًا إذا انتهت صلاحيته. |
| 403 | `Forbidden` | <span class="ci-msg">You are authenticated but not allowed to do this: the endpoint needs another role or project permission, an API key with the write or admin scope (beyond knowledge reads), or a browser session.</span> | استخدام مفتاح API دون النطاق المطلوب، أو رمز OAuth، مع نقطة نهاية لإدارة المشاريع أو المحادثة أو المراقبة أو الإدارة، أو غياب دور مطلوب | استخدم مفتاحًا يحمل [النطاق](./authentication.md#key-scopes) المطلوب أو جلسة متصفح بالدور المطلوب، وراجع [من يمكنه استدعاء ماذا](./authentication.md#who-may-call-what). |
| 403 | `Forbidden` | <span class="ci-msg" data-key="AdministratorRequired">يلزم إذن المسؤول.</span> | استدعاء نقطة نهاية للإدارة من مستخدم ليس مسؤولًا (يُعاد التحقق في قاعدة البيانات مع كل طلب) | اطلب من مسؤول. |
| 403 | `Forbidden` | <span class="ci-msg" data-key="CannotManageProject">لا يمكنك إدارة هذا المشروع.</span> أو <span class="ci-msg">You cannot manage project '\{0}'.</span> | تغيير مشروع أو فهرسته أو إلغاء تشغيلاته دون إذن الإدارة | اطلب إذن «إدارة» على المشروع. |
| 403 | `Forbidden` | <span class="ci-msg" data-key="Svc_ProjectCreateAdminOnly">لا يمكن إلا للمسؤولين إنشاء المشاريع.</span> | إنشاء مشروع دون دور المسؤول | اطلب من مسؤول. |
| 403 | `CSRF check failed` | <span class="ci-msg">Missing X-Requested-With: ContextIndex header.</span> | طلب يغيّر الحالة ويحمل ملف تعريف ارتباط الجلسة دون ترويسة CSRF | أضف `X-Requested-With: ContextIndex`، وراجع [ترويسة CSRF](./authentication.md#the-csrf-header). |

تأتي رسائل `403` الأخرى من الخدمات، مثل رسائل مفتاح API في [المصادقة](./authentication.md#creating-a-key).

## غير موجود والطريقة غير مسموح بها {#not-found}

| الحالة | التفاصيل | السبب | الحل |
|---|---|---|---|
| 404 | <span class="ci-msg">No API endpoint matches \{METHOD} \{path}. See /api/docs for the available endpoints.</span> | المسار غير موجود (خطأ كتابي، أو غياب `/v1`، أو نقطة نهاية تخص إصدارًا آخر) | تحقّق من المسار في `/api/docs`. |
| 404 | <span class="ci-msg">The resource does not exist or is not accessible.</span>، أو رسالة محددة مثل <span class="ci-msg" data-key="DocumentNotFound">لم يُعثر على المستند أو ليس لديك حق الوصول إليه.</span>، أو <span class="ci-msg">Project '\{id}' was not found.</span>، أو <span class="ci-msg">No indexed entity matches '\{key}'.</span> | الكائن غير موجود، **أو** لا يُسمح لك بقراءته (يتعذّر التمييز بين الحالتين عمدًا) | تحقّق من المعرّف أو المفتاح؛ واطلب حق الوصول للقراءة إلى المشروع. تتغير معرّفات المستندات عند نقل المشروع إلى قاعدة بيانات أخرى. |
| 405 | <span class="ci-msg">\{METHOD} is not supported by \{path}. Allowed: \{methods}.</span> (العنوان `Method not allowed`) | طريقة HTTP غير صحيحة | استخدم إحدى الطرق المسموح بها. |
| 405 | <span class="ci-msg">\{METHOD} is not supported: this MCP endpoint uses Streamable HTTP without sessions (no Mcp-Session-Id), so there is no server-initiated stream to open and no session to terminate. Send JSON-RPC messages with POST.</span> (العنوان `Method not allowed`، والترويسة `Allow: POST`) | `GET /mcp` أو `DELETE /mcp` (راجع [MCP](../mcp/index.md#protocol-versions)) | أرسل رسائل JSON-RPC باستخدام `POST`. |

## التعارضات (409) {#conflicts}

تعني الحالة `409` أن الطلب صالح، لكن الحالة الحالية لا تسمح بتنفيذه. تحمل معظم هذه المشكلات العنوان `Conflict` وقيمة `detail` توضّح ما
ينبغي فعله، مثل <span class="ci-msg" data-key="RunNotPausable">التشغيل ليس قيد التنفيذ ولا في قائمة الانتظار.</span>، أو <span class="ci-msg" data-key="Svc_UpdateDownloadRunning">يجري تنزيل بالفعل.</span>،
أو <span class="ci-msg">No download is running.</span>، أو <span class="ci-msg" data-key="AlertsDisabledByConfiguration">التنبيهات معطَّلة عبر الإعدادات.</span>، أو نموذج يولّد
إجابة، أو ملف اتصال تعريفي موجود بالفعل
(<span class="ci-msg">A postgresql connection profile already exists. Edit or replace it; a second profile is not allowed.</span>)، أو
خادم لا تزال المشاريع تستخدمه. انتظر، أو غيّر الحالة أولًا، وفقًا لما توضّحه الرسالة.

### كيان ملتبس {#ambiguous-entity}

`title`: `Ambiguous entity`. يطابق اسم مقدَّم في `key` أو `focus` (في تتبّع الرسم البياني أو تحليل الأثر أو تفاصيل الكيان أو المستكشف) عدة كيانات.
تحتوي المشكلة على `candidates`، وهي الكيانات المطابقة مع مفاتيحها:

```json
{ "title": "Ambiguous entity", "status": 409, "detail": "…", "candidates": [ { "key": "table:sales.orders", "…": "…" }, { "key": "class:Shop.Orders", "…": "…" } ] }
```

أعِد الطلب باستخدام `key` الكامل للكيان المرشّح الذي تقصده.

## رموز المشكلات {#problem-codes}

تحمل المشكلات التي ينبغي للعميل الاستجابة لها برمجيًا قيمة `code`. وهذه هي القائمة الكاملة:

| الرمز | الحالة | العنوان | الموضع | المعنى والأعضاء الإضافية | الحل |
|---|---|---|---|---|---|
| `storage-unavailable` | 409 | `Project database unavailable` | `POST /api/v1/manage/projects` | لا تستطيع قاعدة البيانات المختارة (PostgreSQL) إنشاء قاعدة بيانات المشروع الجديد. لم يُنشأ شيء. `reasons`: الأسباب؛ و`fallbackProvider`: القيمة `"sqlite"` عندما يمكن استخدام SQLite بدلًا منها. | أصلح اتصال PostgreSQL ([اتصالات قواعد البيانات](../administration/database-connections.mdx))، أو أعِد الطلب باستخدام `storage=sqlite&fallbackConfirmed=true&fallbackReason=…` لإنشاء المشروع على SQLite (يُسجَّل في سجل التدقيق). |
| `project-database-unavailable` | 503 | `Project database unavailable` | أي نقطة نهاية تحتاج إلى قاعدة بيانات مشروع | يتعذّر الوصول إلى قاعدة بيانات المشروع الآن. `projectId`: المشروع. | تحقّق من خادم قاعدة البيانات وقاعدة بيانات المشروع ضمن [قاعدة البيانات](../administration/database.mdx)؛ ثم أعِد المحاولة. لا يفشل البحث الموحّد عبر المشاريع؛ بل يدرج المشروع في `failedProjects`. |
| `create-database-privilege-missing` | 409 | `Database creation privilege missing` | حفظ ملف اتصال PostgreSQL تعريفي، أو جعل PostgreSQL الخيار الافتراضي للمشاريع الجديدة، أو اختيار قاعدة بيانات PostgreSQL للإدارة | لا يملك دور PostgreSQL صلاحية إنشاء قواعد البيانات (CREATEDB)، وهي مطلوبة لإنشاء قاعدة بيانات لكل مشروع. `role`: الدور؛ و`fix`: التعليمة المطلوب تنفيذها، مثل `ALTER ROLE "contextindex" CREATEDB;`؛ و`reasons`: المشكلات التي تمنع الإجراء. يكون نص التفاصيل <span class="ci-msg">'\{role}' cannot create databases. Each project can get its own PostgreSQL database, so this role needs CREATEDB. Grant it with: ALTER ROLE "\{role}" CREATEDB;</span> بعد <span class="ci-msg">The PostgreSQL connection was not saved.</span> أو <span class="ci-msg">PostgreSQL cannot be the default for new projects.</span> | ينفّذ مسؤول قاعدة البيانات التعليمة الموجودة في `fix`؛ ثم أعِد المحاولة. راجع [pgvector غير متاح](../troubleshooting/pgvector-not-available) لإعداد الخادم. |
| `plugin-install-unavailable` | 409 | `Plugin installation not available` | `POST /api/v1/admin/plugins/packages` | <span class="ci-msg">Installing plugin packages is turned off on this server (ContextIndex:Plugins:PackageInstallAvailable).</span> `releasesUrl`: صفحة الإصدارات، ما لم تكن روابط الدعم معطَّلة. | أوقف المسؤول التثبيت؛ أعِد تشغيله بالإعداد `ContextIndex:Plugins:PackageInstallAvailable = true` ([المكوّنات الإضافية](../administration/plugins.mdx#installing-a-plugin)). |
| `usage-statistics-disabled` | 409 | `Usage statistics cannot be sent` | `POST /api/v1/admin/usage-statistics/send` | <span class="ci-msg">Usage statistics are turned off.</span> | فعّل إحصاءات الاستخدام أولًا، أو لا ترسلها. |
| `usage-statistics-no-endpoint` | 409 | `Usage statistics cannot be sent` | `POST /api/v1/admin/usage-statistics/send` | <span class="ci-msg">No usage statistics receiver is configured (ContextIndex:UsageStatistics:Endpoint).</span> | اضبط جهة الاستقبال، وراجع [مرجع الإعدادات](../administration/configuration-reference.mdx). |

### رموز الأخطاء في تدفّق المحادثة {#chat-stream-codes}

تُبث إجابة المحادثة (`POST /api/v1/chat/conversations/{id}/messages`) بتنسيق `text/event-stream`. الأخطاء التي تحدث **قبل** بدء التدفّق
(سؤال فارغ، أو محادثة غير معروفة، أو محادثة معطَّلة، أو نموذج غير متاح، أو إجابة قيد التوليد بالفعل) تكون
استجابات مشكلة عادية (`400` أو `404` أو `409`). أما الأخطاء التي تحدث **أثناء** توليد الإجابة، فتصل في حدث `error` يحمل قيمة `code`:

| الرمز | المعنى |
|---|---|
| `busy` | عدد الإجابات قيد التوليد أو في الانتظار أكبر من المسموح به. |
| `timeout` | استغرق توليد الإجابة وقتًا طويلًا جدًا. |
| `model-unavailable` | لا يمكن استخدام نموذج المحادثة. |
| `model-not-loaded` | النموذج غير محمَّل والتحميل التلقائي متوقف. |
| `model-no-room` | لا تتسع الموارد للنموذج بسبب الحد المخصّص للذاكرة أو عدد النماذج المحمَّلة. |
| `model-load-failed` | فشل تحميل النموذج (مع ذكر السبب). |
| `model-ejected` | ألغى مسؤول تحميل النموذج. |
| `failed` | أي خطأ آخر (الرسالة عامة؛ والتفاصيل في سجل الخادم). |

بالنسبة إلى `model-not-loaded` و`model-no-room` و`model-load-failed`، يسرد الحدث أيضًا `alternatives`، وهي النماذج التي يمكنها الإجابة الآن. راجع
[محادثة الذكاء الاصطناعي](../user-guide/ai-chat.mdx).

## كبير جدًا (413) {#too-large}

| التفاصيل | الموضع | الحل |
|---|---|---|
| <span class="ci-msg">The request body must not exceed 16384 bytes.</span> (العنوان `Request too large`) | إدارة المكوّنات الإضافية (`/api/v1/admin/plugins`، متون JSON) | أرسل متنًا أصغر. |
| <span class="ci-msg">The request body must not exceed 64 KB.</span> | ملفات ترخيص المكوّنات الإضافية (`PUT /api/v1/admin/plugins/licenses/{pluginId}`) | تأكد من أنك ترفع ملف الترخيص. |
| <span class="ci-msg">The package must not exceed \{n} MB.</span> | حزم المكوّنات الإضافية (`ContextIndex:Plugins:MaxPackageSizeMegabytes`، القيمة الافتراضية 64) | استخدم حزمة أصغر أو ارفع الحد. |
| <span class="ci-msg">The request body is too large.</span> (العنوان `Payload too large`) | أي نقطة نهاية أخرى، عند تجاوز الحد العام لحجم الطلبات على الخادم | أرسل بيانات أقل في كل طلب. |

جميع الحدود: [الإصدارات والحدود](./versioning.md#request-size-limits).

## طلبات كثيرة جدًا (429) {#too-many-requests}

```text
HTTP/1.1 429 Too Many Requests
Retry-After: 60
Content-Type: application/problem+json

{"type":"https://tools.ietf.org/html/rfc6585#section-4","title":"Too many requests","status":429,"detail":"Too many requests. Wait before retrying.","traceId":"00-…"}
```

استنفد المستدعي حد المعدل المخصص له. يحدد `Retry-After` عدد الثواني التي يجب انتظارها. انتظر هذه المدة، ثم أعد المحاولة؛ ولا تكرر المحاولة في حلقة.
يتلقى مستدعو API وMCP وOAuth متن تفاصيل المشكلة هذا؛ أما عند رفض نموذج تسجيل الدخول فتظهر صفحة الخطأ. للاطلاع على الحدود وكيفية تغييرها، راجع:
[حدود المعدل](./versioning.md#rate-limits).

## أخطاء الخادم (500, 503) {#server-errors}

| الحالة | التفاصيل | السبب | الحل |
|---|---|---|---|
| 500 | <span class="ci-msg">The request could not be completed. The error has been logged.</span> (العنوان `Unexpected error`) | خطأ غير متوقع على الخادم. لا تتوفر تفاصيله إلا في سجل الخادم. | أعد المحاولة مرة واحدة. إذا تكرر الخطأ، فابحث عن `traceId` في سجل الخادم أو حزمة [التشخيص](../administration/diagnostics.mdx) وأبلغ عن المشكلة. |
| 503 | راجع `project-database-unavailable` | تعذر الوصول إلى قاعدة بيانات أحد المشاريع | راجع [رموز المشكلات](#problem-codes). |

## أخطاء خارج تنسيق تفاصيل المشكلة {#other-errors}

- **`400 Bad Request` عند استخدام اسم مضيف غير معروف.** في الوضع المحلي، لا يستجيب الخادم إلا للطلبات الموجّهة إلى `localhost` أو `127.0.0.1`
  أو `[::1]` (للحماية من إعادة ربط DNS). يتلقى الطلب الموجّه إلى اسم آخر (مثل اسم الجهاز) استجابة `400` بسيطة. اضبط
  `AllowedHosts` بالأسماء التي تستخدمها، أو استخدم الوضع المركزي: راجع [أوضاع النشر](../administration/deployment-modes.mdx).
- **نقاط نهاية OAuth** (`/connect/token`، `/connect/authorize`) ترد باستجابات أخطاء OAuth (`error`، `error_description`) وفقًا
  لما تفرضه مواصفات OAuth.

## صفحات ذات صلة {#related-pages}

- [واجهة HTTP API](./index.md)، [المصادقة](./authentication.md)، [الإصدارات والحدود](./versioning.md).
- [التشخيص](../administration/diagnostics.mdx): حزمة التشخيص لتقارير المشكلات.

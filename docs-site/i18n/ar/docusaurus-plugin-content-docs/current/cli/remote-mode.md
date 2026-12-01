---
title: "الوضع البعيد ومفاتيح API"
description: "تشغيل contextindex على HTTP API لخادم قيد التشغيل باستخدام مفتاح API: --server وCONTEXTINDEX_API_KEY، ونطاقات المفاتيح، وإصدار المفاتيح على الخادم، والأوامر التي تحتاج إلى خادم قيد التشغيل."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

في **الوضع البعيد** يستدعي الأمر HTTP API لخادم ContextIndex قيد التشغيل بدلًا من العمل على دليل البيانات مباشرةً. استخدمه من جهاز آخر، ومن مسارات CI والبرامج النصية، ولكل ما يحتفظ به الخادم قيد التشغيل في ذاكرته: أجهزة النماذج المحمَّلة، وبيئة تشغيل المحادثة، وتشغيلات الفهرسة، ومخزن السجلات، وسياسة تسجيل الدخول، وقنوات الإشعارات، والمراقبة.

```bash
export CONTEXTINDEX_SERVER=https://contextindex.example.org
export CONTEXTINDEX_API_KEY=cix_...            # or: --api-key-file ~/.config/contextindex/key
contextindex projects list
contextindex embedding hardware pin multilingual-e5-small gpu:nvidia-0
contextindex runs show 3f2c... --watch
```

## اختيار الوضع {#choosing-the-mode}

| ما تحدّده | الوضع |
|---|---|
| لا شيء | **محلي**: دليل البيانات (`--data` أو `ContextIndex__DataDirectory` أو الدليل الافتراضي) وقاعدة بياناته. |
| `--server <url>` أو `CONTEXTINDEX_SERVER` | **بعيد** لكل أمر له وضع بعيد. أما الأوامر المحلية فقط (`migrate` و`backup` و`setup-admin` و`setup-token` و`service` و`mcp` و`info` و`version` و`support`) فتتجاهل `CONTEXTINDEX_SERVER` وترفض `--server`. |

لا يُستخدم `--server` و`--data` معًا. ويتوقف الأمر الذي لا يعمل إلا في الوضع البعيد، إذا شُغّل دون خادم، مع الرسالة
<span class="ci-msg">error: '&lt;command&gt;' changes or reads the live state of a running server: pass --server &lt;url&gt; (or set
CONTEXTINDEX_SERVER) and an API key (CONTEXTINDEX_API_KEY or --api-key-file &lt;file&gt;).</span> ويعرض المرجع وضع كل أمر: [مرجع الأوامر](./reference.mdx).

## مفتاح API {#the-api-key}

يُؤخذ المفتاح من **`CONTEXTINDEX_API_KEY`** أو من ملف يُحدَّد باستخدام **`--api-key-file <file>`** (لا يحتوي الملف إلا على المفتاح). ولا يوجد عمدًا خيار يُمرَّر فيه المفتاح نفسه: إذ سينتهي به الأمر في سجل أوامر بيئة الأوامر وفي قائمة العمليات. اجعل الملف قابلًا للقراءة لك وحدك (`chmod 600`). يرسل CLI المفتاح في الصورة `Authorization: Bearer cix_…`؛ ولا تحتاج الطلبات المرسَلة بمفتاح إلى ترويسة CSRF.

يحدّد المفتاح ما يُسمح للأوامر البعيدة بفعله، ولا يتجاوز أبدًا ما يحق لمالكه فعله في واجهة الويب:

| النطاق | الأوامر البعيدة |
|---|---|
| `read` (يملكه كل مفتاح) | `search`، `documents …`، `entities …`، `tables show`، `graph …`، `projects stats`، `projects structure`، `indexing status` |
| `write` | إضافةً إلى ما سبق، الإجراءات غير الإدارية للمالك: `projects show/update/enable/disable/folders/links/git`، `index`، `runs …`، `chat …`، `account …`، `alerts …`، `reports …`، `monitoring project/quality/usage` |
| `admin` | إضافةً إلى ما سبق، إدارة النظام: `users …`، `permissions …`، `sign-in …`، `settings …`، `models …`، `embedding …`، `chat models …`، `monitoring …`، `logs …`، `audit …`، `notifications …`، `updates …`، `plugins …`، `projects add/remove`، و`api-keys create` لمستخدمين آخرين. لمفاتيح المسؤولين فقط. |

تُشرح النطاقات في صفحة [المصادقة](../http-api/authentication.md#key-scopes). وينتهي الأمر الذي رُفض مفتاحه برمز الخروج `4`:
<span class="ci-msg">error: Forbidden (403): … An API key needs the write scope for management and the admin scope for administration
(contextindex api-keys create --scope ...).</span>

## إصدار المفاتيح {#api-keys}

| المكان | الطريقة |
|---|---|
| واجهة الويب | *الوصول عبر API* (قائمة حسابك): الاسم والمشاريع ومدة الصلاحية و**الوصول**: للقراءة فقط، أو للقراءة والكتابة، أو للإدارة. |
| على الخادم (الوضع المحلي) | `contextindex api-keys create --name ci --user alice --scope write --expires-in-days 90`. يستطيع الوضع المحلي إصدار مفتاح لأي مستخدم موجود، تمامًا كما يستطيع `reset-password` إعادة تعيين أي كلمة مرور: فكل من يستطيع تشغيل CLI على دليل البيانات موثوق به أصلًا في كل شيء. لذلك يطلب الوضع المحلي القيم الثلاث كلها: `--user` و`--scope` و`--expires-in-days` (أو `--no-expiry`). |
| عن بُعد | ينشئ `contextindex api-keys create --name ci --scope write` مفتاحًا لمالك المفتاح المستخدَم نفسه؛ ومع النطاق `admin` لمستخدمين آخرين أيضًا (`--user`)، لكن دون نطاقات تفوق نطاقات المفتاح المستدعي أبدًا. |

يُطبع السر **مرة واحدة**، وحده على المخرج القياسي (ويذهب الباقي إلى مخرج الأخطاء القياسي)، لذا يمكن التقاطه:

```bash
contextindex api-keys create --name ci --user alice --scope write --expires-in-days 90 > ci.key
chmod 600 ci.key
contextindex projects list --server https://contextindex.example.org --api-key-file ci.key
```

يعرض `api-keys list` المعرّف والبادئة والمالك والنطاقات والمشاريع ومدة الصلاحية وآخر استخدام؛ ويُبطل `api-keys revoke <id or prefix>` المفتاح فورًا. ويُسجَّل كل إنشاء للمفاتيح وإبطال لها في سجل التدقيق (`apikey.created` مع النطاقات والمالك ومدة الصلاحية؛ و`apikey.revoked`).

## جهة التنفيذ {#actor}

| الوضع | جهة التنفيذ في سجل التدقيق | القناة |
|---|---|---|
| محلي | `cli:<operating-system user>` | `cli` |
| بعيد | مالك مفتاح API (مع معرّف المفتاح) | `api` |

يكتب كل أمر يغيّر الحالة إدخال التدقيق نفسه الذي يكتبه الإجراء نفسه في واجهة الويب؛ ويسرد المرجع هذه الإدخالات لكل أمر.

## الأخطاء ورموز الخروج {#errors}

تتحول استجابات المشكلات من الخادم إلى سطر `error:` واحد يتضمن رسالة الخادم وحقول خطأ التحقق، مثل
<span class="ci-msg">error: Validation failed. name: A name of 1-100 characters is required. (400)</span>. رموز الخروج: `2` للطلبات المرفوضة (`400` و`404` و`409`)، و`3` عندما يتعذّر الوصول إلى الخادم أو يردّ بـ`5xx` أو `429`، و`4` لـ`401` و`403`
([جميع رموز الخروج](./index.md#exit-codes)).

## صفحات ذات صلة {#related-pages}

- [مرجع CLI](./index.md) و[مرجع الأوامر](./reference.mdx).
- [المصادقة](../http-api/authentication.md): الجلسات ومفاتيح API والنطاقات ومن يمكنه استدعاء ماذا.
- `docs/CLI-API-PARITY.md` في الكود البرمجي: كل إجراء في واجهة الويب مع نقطة النهاية والأمر الخاصين به.

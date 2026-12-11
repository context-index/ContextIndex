---
title: "contextindex search"
description: "البحث في الفهرس من سطر الأوامر: الأوضاع، والتصفية حسب المشروع، وعدد النتائج، وتنسيق المخرجات، والتحذيرات."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

ينفّذ `contextindex search` البحث نفسه الذي تنفّذه صفحة البحث في تطبيق الويب و`GET /api/v1/search`، مباشرةً على الفهرس المحلي. وهو
مفيد لفحص فهرس في الطرفية أو في برنامج نصي دون تسجيل الدخول.

```text
contextindex search <query> [--project <id>] [--mode hybrid|keyword|semantic] [--limit <n>] [--data <data-directory>]
```

| الوسيطة / الخيار | القيمة الافتراضية | التأثير |
|---|---|---|
| `<query>` | مطلوب | نص البحث. تشكّل عدة كلمات استعلامًا واحدًا (`search order status` يبحث عن "order status")؛ ضعه بين علامتي اقتباس للحفاظ على المحارف الخاصة ببيئة الأوامر. |
| `--project <id>` | جميع المشاريع | البحث في مشروع واحد. يقرأ CLI جميع المشاريع (إذ يعمل بصفة قارئ محلي). |
| `--mode <mode>` | `hybrid` | `hybrid` (الجمع بين الكلمات المفتاحية والتضمينات)، أو `keyword` (بحث نصي كامل فقط)، أو `semantic` (تضمينات فقط). |
| `--limit <n>` | `10` | عدد النتائج المطلوب طباعتها: حجم الصفحة الأولى، محصورًا بين 1 والحد الأقصى لحجم الصفحة المضبوط في *الإعدادات* (القيمة الافتراضية `50`). وإذا لم تكن القيمة عددًا، فالقيمة `10`. |

تُطبع الصفحة الأولى فقط؛ ولا يتوفر خيار للتنقّل بين الصفحات. ولا تتوفر هنا عوامل التصفية في تطبيق الويب وAPI (الأنواع، والفرع، وبادئة المسار،
والمعتمد فقط، والمثبّت في Git فقط).

## المخرجات {#output}

```text
4 result(s), mode keyword, 629 ms

[1.000] shop:docs/database/schema.sql:47-50  (keyword) sales.Customers
    BEGIN
        UPDATE sales.Orders SET Status = 'Closed' WHERE Id = @OrderId;
        SELECT Id, Status FROM sales.Orders WHERE Id = @OrderId;
    END;

[0.989] shop:docs/backend/Orders.cs:6-13  (keyword) Order
    [Table("Orders", Schema = "sales")]
    public sealed class Order
    …
```

- السطر الأول: العدد **الإجمالي** للمطابقات (وليس المطابقات المطبوعة فقط)، والوضع الذي **استُخدم**، والوقت
  بالمللي ثانية. وما دام مكوّن إضافي لإعادة ترتيب نتائج البحث مختارًا، ينتهي السطر بـ `, reranked by <name>`، أو بـ
  `, fused order (reranker <name>: <reason>)` (`timeout`، `failed`، `refused`، `invalid-output`) عندما لم يُستخدم مُعيد الترتيب هذه المرة.
  راجع [إعادة الترتيب](../user-guide/search#reranking).
- كل نتيجة: `[score] project:source/path:start-end  (matched by) title`، يليها ما يصل إلى **ستة أسطر** من المقتطف، بمسافة بادئة
  قدرها أربع مسافات. يمثّل `source` اسم مجلد المصدر، ويمثّل `start-end` نطاق أسطر المقتطف. تكون «طريقة المطابقة» هي `keyword`،
  أو `semantic`، أو `hybrid` عندما تعثر الطريقتان على المقطع.
- تُطبع التحذيرات إلى stderr على هيئة أسطر `warning: …` قبل النتائج.

قد يختلف الوضع المستخدم عن الوضع المطلوب: عندما لا تتوفر تضمينات للمشاريع التي تبحث فيها، يعود البحث الهجين
إلى البحث بالكلمات المفتاحية.

## التحذيرات {#warnings}

| التحذير (stderr) | السبب | الحل |
|---|---|---|
| <span class="ci-msg">warning: No readable projects match the request.</span> | لا توجد مشاريع، أو يحدّد `--project` معرّفًا غير موجود. | `contextindex projects list`. |
| <span class="ci-msg">warning: Embedding model '&lt;profile&gt;' is unavailable: Model files for '&lt;model&gt;' are not installed. Download them under Administration &gt; Embedding models or run 'contextindex models download &lt;model&gt;', or copy model.onnx, tokenizer.json into &lt;data&gt;/models/&lt;model&gt;.</span> | نموذج التضمين الذي يستخدمه المشروع غير موجود في دليل البيانات هذا. | [`contextindex models download`](./models.md)، ثم [`contextindex index`](./index-command.md) لإنشاء تضمينات المقاطع المعلّقة. |
| <span class="ci-msg">warning: Semantic search is unavailable for the selected projects; results are keyword-only.</span> | يأتي بعد التحذير أعلاه في الوضع الهجين. | كما ورد أعلاه. أما في الوضع `semantic`، فيُرجع البحث 0 نتائج. |

## الأخطاء {#errors}

| الرسالة | رمز الخروج | السبب |
|---|---|---|
| <span class="ci-msg">error: Usage: contextindex search &lt;query&gt; [--project id] [--mode hybrid\|keyword\|semantic]</span> | `2` | لم يُحدّد استعلام. |
| <span class="ci-msg">error: Mode must be hybrid, keyword or semantic.</span> | `2` | قيمة أخرى للخيار `--mode`. |

البحث الذي لا يُرجع نتائج لا يُعدّ خطأً: رمز الخروج `0`.

## أمثلة {#examples}

```bash
contextindex search "token validation"
contextindex search "order status" --project shop --mode keyword --limit 3
contextindex search "Kündigung Vertrag" --mode semantic        # multilingual embeddings
```

لا يحتاج PowerShell إلى صياغة مختلفة؛ ضع الاستعلام بين علامتي اقتباس بالطريقة نفسها.

## صفحات ذات صلة {#related-pages}

- [البحث](../user-guide/search.mdx) في دليل المستخدم: الأوضاع، وعوامل التصفية، وترتيب النتائج.
- [النماذج والتضمينات](../user-guide/models-and-embeddings.mdx).
- [contextindex index](./index-command.md) و[contextindex models](./models.md).

---
title: "contextindex models"
description: "عرض نماذج التضمين المحلية وتنزيلها والتحقق منها وحذفها من سطر الأوامر، بما يشمل قبول الترخيص والمرايا والتثبيت دون اتصال."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

يدير `contextindex models` **نماذج التضمين** في الكتالوج: وهي النماذج التي تحوّل النص إلى متجهات للبحث الدلالي والهجين. تعمل هذه النماذج محليًا باستخدام بيئة تشغيل ONNX المضمّنة. وهو النظير عبر سطر الأوامر لصفحة *الذكاء الاصطناعي ← النماذج والتضمينات*.

```text
contextindex models [list]
contextindex models download [model] [--accept-license]
contextindex models verify [model]
contextindex models delete [model]
```

يمثّل `[model]` معرّفًا في الكتالوج؛ وعند إغفاله، يستخدم كل أمر فرعي النموذج الافتراضي **`multilingual-e5-small`**. ويعادل `contextindex models` وحده الأمر `models list`.

:::note[نماذج التضمين فقط]

لا يدير CLI نماذج محادثة الذكاء الاصطناعي (ملفات GGUF المخصّصة لـ llama.cpp): نزّلها وعيّنها في تطبيق الويب ضمن
[نماذج الذكاء الاصطناعي المحلية](../user-guide/local-ai-models).

:::

## models list {#models-list}

```text
multilingual-e5-small  not installed  129 MB  multilingual-e5-small (int8, 384 dimensions)  [Fast; MIT]
multilingual-e5-small-fp16  not installed  240 MB  multilingual-e5-small (fp16, 384 dimensions, GPU)  [None; MIT]
embeddinggemma-300m  not installed  207 MB  EmbeddingGemma 300M (4-bit, 768 dimensions)  [BestQuality; Gemma Terms of Use, needs --accept-license]
qwen3-embedding-0.6b  not installed  2300 MB  Qwen3-Embedding 0.6B (fp32, 1024 dimensions)  [Large; Apache-2.0]
bge-m3  not installed  2178 MB  BGE-M3 (fp32, 1024 dimensions)  [Large; MIT]
snowflake-arctic-embed-l-v2.0  not installed  559 MB  Snowflake Arctic Embed L v2.0 (int8, 1024 dimensions)  [Large; Apache-2.0]
```

يعرض كل سطر: المعرّف، والحالة `installed` أو `not installed` (في دليل البيانات هذا)، وحجم التنزيل بوحدة MB، واسم العرض، ثم التوصية والترخيص بين قوسين. التوصيات هي `Fast` (الأصغر والأسرع، وهو الافتراضي)، و`BestQuality` (أعلى جودة مقاسة، وللكود المصدري أيضًا)، و`Large` (جودة عالية، وتنزيل كبير الحجم، وأداء بطيء على CPU)، و`None`. تخضع النماذج التي تحمل العلامة `needs --accept-license` لشروط ترخيص يجب قبولها قبل التنزيل. لمعرفة النموذج المناسب لكل مشروع، راجع [النماذج والتضمينات](../user-guide/models-and-embeddings.mdx).

## models download {#models-download}

ينزّل ملفات النموذج، ويتحقق من مطابقة كل ملف لقيمة **SHA-256** والحجم المثبّتين في الكتالوج، ثم يثبّتها في
`<data>/models/<model>`. ويُعرض التقدم بالنسبة المئوية على stderr. عند النجاح:
<span class="ci-msg">Model '&lt;model&gt;' installed and verified. A running server embeds pending chunks with its next indexing run.</span>

- تُكتب الملفات في مجلد مؤقت بجوار المجلد الهدف، ولا تُنقل إلى موضعها إلا بعد التحقق منها جميعًا. إذا فشل التنزيل أو انقطع، يبقى الإصدار المثبّت (إن وُجد) دون تغيير؛ ويزيل التنزيل التالي بقايا المحاولات السابقة.
- قبل التحقق من أي ملف، لا يُسمح بكتابة بيانات تتجاوز حجمه المحدد في الكتالوج (مع هامش صغير).
- يؤدي التنزيل مجددًا إلى استبدال الملفات المثبّتة.
- يستخدم تطبيق الويب قيد التشغيل الذي يعتمد دليل البيانات نفسه النموذج في تشغيل الفهرسة التالي. وتُنشأ حينها تضمينات المقاطع الموجودة في المشاريع التي تستخدم النموذج (أو عبر [`contextindex index`](./index-command.md)).

### قبول الترخيص {#license-acceptance}

تتطلب النماذج الخاضعة لشروط ترخيص (حاليًا **EmbeddingGemma**، بشروط استخدام Gemma) الخيار `--accept-license`. ودونه تظهر الرسالة:

<span class="ci-msg">error: 'embeddinggemma-300m' is licensed under the Gemma Terms of Use (https://ai.google.dev/gemma/terms). Read the
terms and repeat with --accept-license to accept them.</span> (رمز الخروج `2`)

عند استخدام `--accept-license`، يُسجَّل القبول في سجل التدقيق (`model.license-accepted`، والجهة المنفّذة `cli`، مع الترخيص وعنوان URL له) قبل بدء التنزيل.

### المرايا والتثبيت دون اتصال {#mirrors-and-offline-installation}

تأتي الملفات افتراضيًا من المستودع الأصلي للنموذج على Hugging Face. لشبكات الشركات، اضبط
`ContextIndex__Models__DownloadBaseUrl` على مرآة متوافقة مع Hugging Face (ببنية المسارات نفسها،
`{base}/{organization}/{repository}/resolve/{revision}/{file}`). يُطبَّق فحص SHA-256 في كلتا الحالتين.

عند عدم توفر أي اتصال بالشبكة، انسخ ملفات النموذج (للنموذج الافتراضي، الملفين `model.onnx` و`tokenizer.json`) إلى
`<data>/models/<model>` وشغّل `contextindex models verify <model>`.

### الأخطاء {#download-errors}

| الرسالة | رمز الخروج | السبب والحل |
|---|---|---|
| <span class="ci-msg">error: Unknown model '&lt;model&gt;'.</span> | `2` | المعرّف غير موجود في الكتالوج. يعرض الأمر `contextindex models list` المعرّفات المتاحة. |
| <span class="ci-msg">error: Checksum mismatch for &lt;file&gt;: expected &lt;sha256&gt;, got &lt;sha256&gt;.</span> | `2` | قدّم التنزيل (أو المرآة) بايتات مختلفة. لم يُثبَّت شيء؛ حاول مجددًا وافحص المرآة. |
| <span class="ci-msg">error: &lt;file&gt; is larger than expected (…).</span> | `2` | أرسل الخادم بيانات أكثر مما يسمح به الكتالوج. لم يُثبَّت شيء. |
| `Unhandled exception. System.Net.Http.HttpRequestException: …` | أخرى | لا يوجد اتصال بخادم التنزيل (انقطاع الاتصال، أو وكيل، أو جدار حماية، أو عنوان URL غير صحيح للمرآة). افحص الشبكة أو استخدم مرآة أو ثبّت دون اتصال. |

## models verify {#models-verify}

يتحقق من وجود جميع ملفات النموذج المثبّت ومن مطابقة قيمة SHA-256 لكل ملف للقيمة المتوقعة.

| المخرجات | رمز الخروج |
|---|---|
| <span class="ci-msg">All model files are present and verified.</span> | `0` |
| <span class="ci-msg">&lt;file&gt; is missing in &lt;data&gt;/models/&lt;model&gt;.</span> | `1` |
| <span class="ci-msg">&lt;file&gt; has an unexpected checksum.</span> | `1` |
| <span class="ci-msg">Unknown catalog model; custom models are not verified.</span> | `1` |

## models delete {#models-delete}

يحذف مجلد النموذج في `<data>/models`.

| المخرجات | رمز الخروج |
|---|---|
| <span class="ci-msg">Model '&lt;model&gt;' deleted. Its vectors are removed by maintenance once no profile uses it.</span> | `0` |
| <span class="ci-msg">Model '&lt;model&gt;' is not installed.</span> | `1` |
| <span class="ci-msg">error: Unknown model '&lt;model&gt;'.</span> | `2` |

تعود المشاريع التي يستخدم ملف التضمين التعريفي لها نموذجًا محذوفًا إلى البحث بالكلمات المفتاحية (مع تحذير) حتى يُثبَّت النموذج مجددًا. ويُحتفَظ بالمتجهات المخزّنة حتى لا يعود أي ملف تضمين تعريفي يستخدم النموذج.

## أمثلة {#examples}

```bash
contextindex models                                        # list
contextindex models download                               # the default model (129 MB)
contextindex models download qwen3-embedding-0.6b
contextindex models download embeddinggemma-300m --accept-license
contextindex models verify multilingual-e5-small
```

Docker:

```bash
docker compose exec contextindex contextindex models download
```

## صفحات ذات صلة {#related-pages}

- [النماذج والتضمينات](../user-guide/models-and-embeddings.mdx): اختيار نموذج وملفات التضمين التعريفية وإعادة إنشاء التضمينات.
- [نماذج الذكاء الاصطناعي المحلية](../user-guide/local-ai-models): نماذج المحادثة.
- [contextindex search](./search.md) و[contextindex index](./index-command.md).

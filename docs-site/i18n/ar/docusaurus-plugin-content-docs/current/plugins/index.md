---
title: "المكوّنات الإضافية"
description: "المكوّنات الإضافية التي يصدرها ContextIndex، لكل منها صفحة: ما يضيفه كل مكوّن، وهل هو مجاني، وما يتطلبه، وطريقة تثبيته من دليل المكوّنات الإضافية، وإعداداته، وما جرى قياسه."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

يعمل ContextIndex دون أي مكوّن إضافي. وتضيف **المكوّنات الإضافية التي يصدرها ContextIndex** تسريع العتاد
والسمة الداكنة. وهي منشورة من ContextIndex، وموقّعة بمفتاح الناشر الخاص به، وتصدر مع كل إصدار من
ContextIndex برقم الإصدار نفسه تمامًا ([تزامن الإصدارات](../administration/plugins.mdx#version-lockstep)).

أما طريقة تحميل المكوّنات الإضافية واعتمادها وترخيصها وربطها بنقاط التوسعة فهي نظام المكوّنات الإضافية نفسه، وهو موصوف ضمن قسم
الإدارة: [المكوّنات الإضافية](../administration/plugins.mdx)، و[بيانات المكوّنات الإضافية](../administration/plugin-data.mdx)، و
[صفحات المكوّنات الإضافية وبطاقاتها وسماتها](../administration/plugin-ui.mdx).

لمعرفة الخطوة التالية لإضافة مثبّتة، نفّذ الأمر `contextindex plugins status <plugin-id>`.

افتح اسم المكوّن الإضافي للاطلاع على النظرة العامة والأذونات والترخيص والبيانات والتفاصيل التقنية.

ابحث بالاسم أو الناشر أو الميزة. استخدم عوامل التصفية للعثور على المكوّنات الإضافية التي تتطلب الانتباه، ثم افتح الإجراء التالي من الصف. لتثبيت حزمة، استخدم زر الرفع.

## المكوّنات الإضافية {#the-plugins}

| المكوّن الإضافي | ما يضيفه |
|---|---|
| [تسريع NVIDIA](./nvidia-acceleration.mdx) | CUDA وTensorRT for RTX من NVIDIA لنماذج التضمين، وإصدار CUDA من llama.cpp لنماذج المحادثة. |
| [تسريع AMD](./amd-acceleration.mdx) | MIGraphX من AMD لنماذج التضمين على وحدات Radeon. |
| [تسريع Intel](./intel-acceleration.mdx) | OpenVINO من Intel لنماذج التضمين على وحدات GPU من Intel. |
| [Dark Mode](./dark-mode.mdx) | السمة الداكنة لـContextIndex. |

[دعم الرسوميات حسب نظام التشغيل](./gpu-support.mdx) · [تقرير الأداء](https://performance.contextindex.ch/ar/)

تبدأ كل صفحة بالنظرة العامة نفسها (**لمحة سريعة**): التوافق، والتثبيت، والإعدادات، والقياسات، وإحصاءات
الاستخدام.

## التثبيت من دليل المكوّنات الإضافية {#install}

1. افتح [<span class="ci-ui" data-key="PluginStoreTitle">متجر المكوّنات الإضافية</span>](../administration/plugin-store.mdx) وابحث عن المكوّن الإضافي بالاسم أو المعرّف. تحقّق من توافق متطلبات الحزمة مع هذا الخادم.
2. اختر <span class="ci-ui" data-key="PluginCatalogInstall">تثبيت</span>. قبل التنزيل، اقرأ [شروط المكوّنات الإضافية المجانية](../administration/plugins.mdx#free-plugin-terms) إن ظهرت.
3. راجع الناشر والأذونات والحزمة، ثم اختر <span class="ci-ui" data-key="PluginApprove">اعتماد</span>. للمكوّن الإضافي الذي يحتاج إلى ترخيص خاص به، أضف [الترخيص](../administration/plugins.mdx#licenses).
4. ضمن <span class="ci-ui" data-key="PluginFeatures">الميزات</span>، فعّل الوظائف المذكورة في صفحة المكوّن الإضافي.

ويعمل الأمر نفسه مع حزمة مرفوعة ومع واجهة CLI ‏(`contextindex plugins catalog-plugins`،
`contextindex plugins catalog-install <plugin-id>`)؛ انظر [CLI: plugins](../cli/plugins.md).

## المكوّنات الإضافية المجانية والتراخيص {#pricing}

- **المكوّنات الإضافية المجانية** (حزم التسريع وDark Mode) لا تكلّف شيئًا. تؤكد قبل التثبيت
  [شروط المكوّنات الإضافية المجانية](../administration/plugins.mdx#free-plugin-terms)، ويُحفظ تأكيدك مع سجل التثبيت.
  وتحصل تلقائيًا على [ترخيص مجاني لهذا الحاسوب](../administration/plugins.mdx#free-licence) يشمل الاستخدام التجاري؛ ومن دونه
  تبقى غير نشطة.
- **المكوّنات الإضافية الأخرى** تحتاج إلى ترخيص خاص بها؛ ويتيح بعضها ترخيص **Personal** مجانيًا للاستخدام غير التجاري.
- ولا يعمل مثل هذا المكوّن الإضافي دون ترخيص صالح: فيتصرف ContextIndex كما لو لم يكن مثبّتًا.

## إحصاءات الاستخدام {#usage-statistics}

عند تفعيل إحصاءات الاستخدام المجهولة الهوية، تحتسب المكوّنات الإضافية التي يصدرها ContextIndex استخدامها تحت المفتاح
`feature:plugin.<plugin>.*`: أعداد وفئات فقط، ولا تتضمن أبدًا أسماء أو نصوصًا أو مسارات أو مستخدمين
([عدّادات المكوّنات الإضافية](../administration/usage-statistics.mdx#plugin-meters)).

بعد الاعتماد توضح الحالة ما إذا كان المكوّن الإضافي جاهزًا أو يحتاج إلى ترخيص أو إعادة تشغيل. ويمكنك فتح التفاصيل التقنية لفحص التجزئات قبل الاعتماد.

يمكنك عرض الحزم المثبّتة أو التحديثات المتاحة. بعد تثبيت حزمة، راجعها واعتمدها في اللوحة الجانبية نفسها.

[امتدادات الكود البرمجي](../administration/settings.mdx#analyzer-registry) · [الأجهزة](../user-guide/local-ai-models.mdx#gpu-acceleration) · [الفضاءات المتجهية](../user-guide/projects.mdx#vector-spaces)

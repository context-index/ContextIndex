---
title: الإدارة والتهيئة
description: من يتولى إدارة ContextIndex، وما يُضبط في التطبيق وما يُضبط في إعدادات التهيئة، وجميع صفحات الإدارة.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

هذا القسم مخصص لمن يتولى تشغيل ContextIndex، وهو المستخدم نفسه على الحاسوب المحمول، والمسؤولون على خادم الفريق.

## من يحق له تولّي الإدارة {#who-may-administer}

لا تظهر صفحات هذا القسم وصفحات الإدارة في دليل المستخدم (لوحات المعلومات، والنماذج، والمكوّنات الإضافية، وعملاء OAuth) إلا للمستخدمين الذين لديهم دور **مسؤول**. ويُنشأ المسؤول الأول أثناء
[إعداد التشغيل الأول](./getting-started/first-run-setup)؛ ويُعيَّن مسؤولون آخرون من صفحة [المستخدمون والوصول](./administration/users-and-access) أو عبر
مجموعة لدى موفّر الهوية ([تسجيل الدخول الموحّد](./administration/single-sign-on)). وتتطلب صفحات الإدارة جلسة مسجّلة الدخول في المتصفح. وعبر
واجهة HTTP API لا يستطيع الإدارة إلا مفتاح API يحمل النطاق `admin` ويكون مالكه مسؤولًا ([نطاقات المفاتيح](./http-api/authentication#key-scopes))،
أما مفاتيح API الأخرى ورموز OAuth فلا تستطيع ذلك أبدًا.

## في التطبيق أم في إعدادات التهيئة؟ {#application-or-configuration}

| | الضبط في التطبيق | الضبط في إعدادات التهيئة |
|---|---|---|
| أين | صفحات هذا القسم، وتُحفظ القيم في قاعدة بيانات الإدارة | `appsettings.json`، ومتغيرات البيئة `ContextIndex__…`، وسطر الأوامر |
| من | المسؤولون، أثناء تشغيل ContextIndex؛ وتُسجَّل التغييرات في سجل التدقيق | المشغّل، قبل بدء تشغيل الخادم |
| ما الذي يُضبط | الإعدادات الافتراضية للفهرسة والبحث، والاحتفاظ، والمستخدمون والأذونات، وقنوات الإشعارات، وحدود المراقبة، واتصالات قواعد البيانات، واعتماد المكوّنات الإضافية، والتحقق من التحديثات، ومفتاح تبديل إحصاءات الاستخدام، ومحادثة الذكاء الاصطناعي | وضع النشر، ودليل البيانات، وقاعدة البيانات، والعنوان العام، والخوادم الوكيلة، وتسجيل الدخول الموحّد، وما يُسمح بتنزيله أو إتاحته، وحدود المعدل |
| المرجع | صفحة كل شاشة | [مرجع الإعدادات](./administration/configuration-reference) |

عندما يتاح الضبط في الموضعين، تحدد إعدادات التهيئة السياسة، ويتيح التطبيق الاختيار ضمن حدودها، فيعطّل `ContextIndex:Chat:Allowed=false`
مفتاح تبديل المحادثة، ويعطّل `ContextIndex:Updates:Allowed=false` التحقق من التحديثات، ويعطّل ضبط `ContextIndex:Database:Provider`
اختيار قاعدة البيانات في صفحة [قاعدة البيانات](./administration/database).

## الصفحات {#the-pages}

{/* ContextIndex Cloud (administration/contextindex-cloud) is not listed here on purpose; see docs-site/sidebars.ts. */}

| الصفحة | الغرض منها |
|---|---|
| [الوضع المحلي والوضع المركزي](./administration/deployment-modes) | جهاز واحد أو خادم فريق. |
| [التشغيل بوصفه خدمة](./administration/running-as-a-service) | تشغيل ContextIndex مع بدء تشغيل الحاسوب (خدمة Windows، وsystemd، وlaunchd). |
| [المستخدمون والوصول](./administration/users-and-access) | الحسابات والأدوار وأذونات المشاريع. |
| [طرق تسجيل الدخول](./administration/sign-in-methods) | العوامل الثانية، ومفاتيح المرور، وروابط تسجيل الدخول، والرسائل النصية، ومن يلزمه استخدامها. |
| [استرداد كلمة المرور](./administration/password-recovery) | رموز الاسترداد، وروابط إعادة التعيين بالبريد الإلكتروني، وإعادة التعيين على يد المسؤول. |
| [تسجيل الدخول الموحّد](./administration/single-sign-on) | تسجيل الدخول باستخدام موفّر الهوية في الشركة (OpenID Connect). |
| [عملاء OAuth](./administration/oauth-clients) | عملاء MCP الذين يسجّلون الدخول باستخدام OAuth. |
| [الأمان والتدقيق](./administration/security-and-audit) | سجل التدقيق. |
| [التشخيص](./administration/diagnostics) | الحالة الصحية، وإعدادات التهيئة، وحزمة التشخيص. |
| [إعدادات المراقبة](./administration/monitoring) | جمع بيانات المراقبة، والاحتفاظ بها، وعتبات التنبيه، وميزانيات المراقبة. |
| [قابلية المراقبة](./administration/observability) | المقاييس والتتبعات والسجلات لـ OpenTelemetry وPrometheus. |
| [السجلات](./administration/logs) | سجل الخادم: عوامل التصفية، والإدخالات، والتصدير، والحذف. |
| [الإشعارات](./administration/notifications) | قنوات البريد الإلكتروني وTelegram وWebhook، والأحداث التي تنقلها. |
| [قاعدة البيانات](./administration/database) | قاعدة بيانات الإدارة. |
| [اتصالات قواعد البيانات](./administration/database-connections) | خادم PostgreSQL لقواعد بيانات المشاريع. |
| [البحث المتجهي](./administration/vector-search) | البحث المتجهي المدمج، وكيف تختار الواجهة الخلفية لكل مشروع. |
| [الإعدادات](./administration/settings) | الإعدادات الافتراضية للفهرسة، والبحث، وأنواع الملفات، والمرفقات، والرسوم البيانية، والاحتفاظ. |
| [أداء الفهرسة](./administration/indexing-performance) | العمّال والدفعات ومجدول التضمين في تشغيلات الفهرسة. |
| [حدود الموارد](./administration/resource-limits) | مقدار ما يُسمح لـ ContextIndex باستخدامه من المعالج ووحدات GPU ووحدات NPU. |
| [المكوّنات الإضافية](./administration/plugins) | المكوّنات الإضافية المعتمدة والناشرون والحزم ونقاط التوسعة وتسريع GPU. |
| [قسم المكوّنات الإضافية](./plugins) | المكوّنات الإضافية التي يصدرها ContextIndex، لكل منها صفحة: حزم التسريع وDark Mode. |
| [التحديثات](./administration/updates) | التحقق الاختياري من التحديثات. |
| [إحصاءات استخدام مجهولة الهوية](./administration/usage-statistics) | ما الذي يُرسَل، والمعاينة، ومفتاح التبديل. |
| [مرجع الإعدادات](./administration/configuration-reference) | جميع مفاتيح إعدادات التهيئة. |
| [دليل البيانات](./administration/data-directory) | مكان تخزين البيانات، وحلقة المفاتيح، والنسخ الاحتياطية. |
| [تعزيز الأمان](./administration/security-hardening) | قائمة التحقق لخادم الفريق. |

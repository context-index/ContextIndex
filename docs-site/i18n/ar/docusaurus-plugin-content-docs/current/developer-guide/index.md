---
title: "دليل المطوّر"
description: "بناء ContextIndex وتشغيله واختباره وتوسيعه: من أين تبدأ بصفتك مطورًا جديدًا، وصفحات هذا الدليل، وأين انتقلت ملاحظات المطورين السابقة في docs/."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

هذا الدليل موجّه لمن يبني ContextIndex أو يعدّله أو يختبره أو يصدره. يجد المستخدمون
والمسؤولون الموضوعات التي تخصهم في [دليل المستخدم](../user-guide/index.md) وفي [الإدارة](../administration/index.md)؛ أما الأقسام المرجعية
([CLI](../cli/index.md)، [MCP](../mcp/index.md)، [HTTP API](../http-api/index.md)) فتخدم الفئتين.

## من أين تبدأ {#where-to-start}

1. **[التشغيل من Visual Studio](developer-guide/visual-studio)**: من نسخة مستنسخة حديثًا إلى تشغيل ContextIndex، والمشاريع القابلة للتشغيل، والمنافذ، ومجلد
   البيانات، ووضعا Debug وRelease.
2. **[البنية](./architecture.md)**: المشاريع وتبعياتها، وتوجيه التخزين، ومسار الفهرسة، وبيئة تشغيل المحادثة،
   وMCP، وAPI، ومضيف المكوّنات الإضافية.
3. **[الاختبارات](./testing.md)**: مجموعات الاختبارات الأربع، ومتغيرات التفعيل الاختياري، وسياسة التعامل مع الاختبارات غير المستقرة.
4. **[المساهمة والإصدارات](./contributing.md)**: الترخيص واتفاقية المساهم، وسير العمل، وإدارة أرقام الإصدارات، ومسار
   الإصدار.

## صفحات هذا الدليل {#pages}

| الصفحة | اقرأها عندما … |
|---|---|
| [التشغيل من Visual Studio](developer-guide/visual-studio) | تُعدّ الحل البرمجي، أو تشغّل تطبيق الويب، أو Aspire AppHost، أو CLI، أو موفّر الهوية المخصّص للاختبار. |
| [البنية](./architecture.md) | تحتاج إلى خريطة الكود البرمجي: الوحدات، والمضيفات، وخدمات الخلفية، والتخزين، ومسار المعالجة، والبحث والرسم البياني، والمحادثة، وMCP، والمكوّنات الإضافية، والإشعارات. |
| [المحلّلات واللغات](./analyzers.md) | تعمل على محلّل أو تحتاج إلى معرفة ما يستخرجه ContextIndex من لغة ما. |
| [الاختبارات](./testing.md) | تشغّل الاختبارات أو تكتبها أو تصحّح أخطاءها، أو تُعدّ PostgreSQL أو النماذج أو GPU لمجموعات الاختبارات الاختيارية. |
| [ترحيلات قاعدة البيانات](./database-migrations.md) | تغيّر مخطط الإدارة (EF Core، لكلا الموفّرين) أو مخطط المعرفة. |
| [بروتوكول مزامنة وكيل العميل](./client-agent-protocol.md) | تعمل على وكيل العميل أو جانبه في الخادم: الجلسات والبيانات والحزم وعمليات الرفع القابلة للاستئناف ونقل المزامنة والحصص والتنظيف. |
| [التوطين](./localization.md) | تضيف نصًا في واجهة المستخدم أو لغة أو سلوك العرض من اليمين إلى اليسار، أو تعدّل أيًا منها. |
| [نظام التصميم](./design-system.md) | تبني مكوّنات واجهة المستخدم أو تعدّلها: رموز التصميم، والمكوّنات، والسمات، وسياسة أمان المحتوى. |
| [التوثيق ولقطات الشاشة](./documentation.md) | تكتب صفحات هذا الموقع أو تعيد إنشاء لقطات شاشته وصور README. |
| [المساهمة والإصدارات](./contributing.md) | تفتح طلب سحب، أو توقّع اتفاقية المساهم، أو تُصدر إصدارًا تجريبيًا أو مستقرًا. |

## أين انتقلت الملاحظات السابقة في `docs/` {#former-notes}

انتقلت ملاحظات Markdown التي كانت في `docs/` في جذر المستودع إلى هذا الموقع. أما الملفات التي لا يزال الكود البرمجي أو البرامج النصية أو الاختبارات أو
نصوص المنتج تشير إليها، فبقيت إحالةً من سطر واحد؛ وأُزيلت الملفات الأخرى.

| الملف السابق | الآن |
|---|---|
| `ARCHITECTURE.md`، `GRAPH.md` (التفاصيل الداخلية) | [البنية](./architecture.md) |
| `ANALYZERS.md` | [المحلّلات واللغات](./analyzers.md) |
| `LOCALIZATION.md` | [التوطين](./localization.md) |
| `design-system.md` | [نظام التصميم](./design-system.md) |
| `RELEASING.md`، `VERSIONING.md` | [المساهمة والإصدارات](./contributing.md) |
| «إضافة تغيير إلى المخطط» من `UPGRADING.md`، والأجزاء المتعلّقة بالترحيل من `DATABASE.md` | [ترحيلات قاعدة البيانات](./database-migrations.md) |
| تغطية اختبارات الأمان في `SECURITY.md` | [الاختبارات](./testing.md#security-regression-tests) |
| «للمطورين» من `NOTIFICATIONS.md` | [البنية: الإشعارات للمطورين](./architecture.md#notifications-for-developers) |
| `MCP.md` | [MCP](../mcp/index.md)، [مرجع الأدوات](../mcp/tools.md)، [MCP عن بُعد](../mcp/remote-mcp.md)، [`contextindex mcp`](../cli/mcp.md) |
| `API.md` | [HTTP API](../http-api/index.md) والمرجع في `/api/docs` ضمن نسخة قيد التشغيل |
| `UPGRADING.md`، `DEPLOYMENT.md` | [التثبيت](../installation/index.md) و[الترقية](../installation/upgrading.md)؛ والأوامر في [`migrate`](../cli/migrate.md) و[`backup`](../cli/backup.md) |
| `CONFIGURATION.md`، `DATABASE.md`، `SECURITY.md`، `OBSERVABILITY.md`، `NOTIFICATIONS.md`، `UPDATES.md`، والأجزاء المخصّصة للمسؤولين من `PLUGINS.md` | [الإدارة](../administration/index.md) |
| `CHAT.md`، `EMBEDDINGS.md`، وواجهة المستخدم في `GRAPH.md` | [دليل المستخدم](../user-guide/index.md): [محادثة الذكاء الاصطناعي](../user-guide/ai-chat.mdx)، [نماذج الذكاء الاصطناعي المحلية](user-guide/local-ai-models)، [النماذج والتضمينات](../user-guide/models-and-embeddings.mdx)، [مستكشف الرسم البياني](../user-guide/graph-explorer.mdx) |

يبقى `docs/brand` (الشعارات) و`docs/images/showcase` (صور README) في مكانيهما.

## صفحات ذات صلة {#related-pages}

- [الخطوات الأولى](../getting-started/index.md)
- [مرجع CLI](../cli/index.md)
- [استكشاف الأخطاء وإصلاحها](../troubleshooting/index.md)

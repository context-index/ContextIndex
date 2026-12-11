---
title: روابط المصادر في مساعدات البرمجة
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

import Screenshot from '@site/src/components/Screenshot';

اطلب من Claude Code أو Codex CLI إرفاق مصادر مرقمة، ثم افتح رابط الملف والسطر في رد الطرفية. في Cursor أو VS Code Copilot افتح الرابط من المحادثة. تحدد الطرفية أو بيئة التحرير كيفية فتح الملف وما إذا كان الرابط ينقلك إلى السطر المحدد. ويمكن فتح المقطع المفهرس مباشرة في البرامج التي تعرض موارد MCP.

عندما يتيح العميل مجلدات مساحة العمل، يطابق ContextIndex المصدر مع نسخة محلية من المستودع. إذا غابت بيانات المستودع فقد يكفي اسم مجلد لا يتكرر. وعند تعذر المطابقة، يفتح رابط لوحة المعلومات الأسطر المفهرسة. لإتاحة هذا الرابط عبر stdio اضبط `ContextIndex:PublicBaseUrl`.

في صفحة الملف الشخصي اختر الملف المحلي أو لوحة المعلومات أو كليهما، وهو الخيار الافتراضي. يعتمد HTTP الخيار المحفوظ، بينما يتيح stdio الوجهتين. يطلب الموجّه `cite_sources` روابط مرقمة بتنسيق Markdown.

<Screenshot name="profile/citation-links" alt="روابط المصادر في مساعدات البرمجة" />

تعني `changedSinceIndexing` عبر stdio أن النسخة المحلية انتقلت إلى تثبيت آخر وتغيّرت الأسطر المستشهد بها. عند ظهور `deletedLocally` يُحذف رابط الملف المحلي. ويعرض HTTP الحالة `unverified` لأن النسخة المحلية موجودة على جهاز العميل.

[توصيل العميل](./connect-a-client.md)

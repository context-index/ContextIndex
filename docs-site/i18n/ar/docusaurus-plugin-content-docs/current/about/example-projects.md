---
title: مشاريع نموذجية
description: المشاريع العامة التي تظهر في لقطات شاشة هذا التوثيق، مع تراخيصها وروابطها.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

تُظهر لقطات شاشة هذا التوثيق ContextIndex وهو يعمل على كود برمجي حقيقي. ولهذا الغرض تُفهرس ستة مشاريع عامة كما نُشرت، بإصدارات محددة. وهي **أمثلة فقط**، فلا تربط ContextIndex أي علاقة بهذه المشاريع أو مؤلفيها، ولا يحظى بتأييدهم أو رعايتهم. وتعود أسماء هذه المشاريع وكودها المصدري إلى أصحابها.

| المشروع | الإصدار المعروض | الترخيص | المصدر | وصف المشروع |
|---|---|---|---|---|
| eShop | الإيداع `ab10e4c` | MIT | [github.com/dotnet/eShop](https://github.com/dotnet/eShop) | تطبيق .NET مرجعي لمتجر إلكتروني، مبني على .NET Aspire باستخدام الخدمات المصغّرة. |
| OpenIddict | `7.9.0` | Apache-2.0 | [github.com/openiddict/openiddict-core](https://github.com/openiddict/openiddict-core) | حزمة برمجية لخادم وعميل OpenID Connect في ASP.NET Core. |
| MudBlazor | `v9.14.0` | MIT | [github.com/MudBlazor/MudBlazor](https://github.com/MudBlazor/MudBlazor) | مكتبة مكوّنات Material Design لـ Blazor. |
| Spring PetClinic | الإيداع `500158f` | Apache-2.0 | [github.com/spring-projects/spring-petclinic](https://github.com/spring-projects/spring-petclinic) | تطبيق Spring Boot نموذجي لعيادة بيطرية. |
| FastAPI | `0.165.0` | MIT | [github.com/fastapi/fastapi](https://github.com/fastapi/fastapi) | إطار عمل للويب بلغة Python لبناء واجهات API باستخدام تلميحات الأنواع. |
| Gin | `v1.12.0` | MIT | [github.com/gin-gonic/gin](https://github.com/gin-gonic/gin) | إطار عمل للويب يعتمد على HTTP ومكتوب بلغة Go. |

## كيفية إنشاء لقطات الشاشة {#how-the-screenshots-are-made}

تُلتقط صور الشاشة من التطبيق الفعلي، وليست تصاميم محاكية له. إذ يستنسخ مولّد في المستودع (`tools/showcase`، باستخدام السيناريو `docs`) هذه المشاريع بالإصدارات المذكورة أعلاه، ويشغّل ContextIndex بدليل بيانات جديد، ويفهرس المشاريع، ويلتقط صور الشاشة بالسمة الفاتحة (وصفحة Dark Mode بالسمة الداكنة أيضًا)، بكل اللغات، ثم يحفظها في هذا الموقع. ولا تُعدَّل المشاريع ولا يُعاد توزيعها، بل تُقرأ من نسخة مستنسخة مؤقتة، ولا تُظهر لقطات الشاشة إلا ما يعرضه ContextIndex عنها (أسماء الملفات، ومقتطفات قصيرة، وأرقام).

لإعادة إنشاء لقطات الشاشة، راجع [التوثيق ولقطات الشاشة](../developer-guide/documentation).

---
title: "الخطوات الأولى"
description: "ابدأ هنا: ما يقدمه ContextIndex، ومتطلبات جهازك، والخطوات من التنزيل إلى أول بحث وربط أول وكيل برمجة."
---

يرشدك هذا القسم من البداية إلى تثبيت جاهز للعمل: تفهرس مشروعًا، وتبحث فيه، ويستعلم وكيل البرمجة لديك من ContextIndex بدلًا من قراءة ملفاتك واحدًا تلو الآخر.

## المسار {#the-path}

| الخطوة | الصفحة | الوقت |
|---|---|---|
| 1. افهم ما هو ContextIndex وما يفعله بملفاتك | [ما هو ContextIndex؟](./getting-started/what-is-contextindex) | 3 دقائق |
| 2. تحقّق من ملاءمة جهازك | [متطلبات النظام](./getting-started/system-requirements) | دقيقتان |
| 3. نزّل التطبيق، وشغّله، وأنشئ حساب المسؤول، وفهرِس مشروعًا، وابحث فيه، واربط وكيلًا | [البدء السريع](./getting-started/quick-start) | من 5 إلى 10 دقائق بالإضافة إلى وقت الفهرسة |
| 4. صفحة الإعداد بالتفصيل: SQLite أو PostgreSQL، ورمز الإعداد | [الإعداد عند التشغيل الأول](./getting-started/first-run-setup) | عند الحاجة |
| 5. تعرّف على المصطلحات المستخدمة في كل مكان: المشاريع، ومجلدات المصادر، والمقاطع، والتضمينات، والكيانات | [المفاهيم ومسرد المصطلحات](./getting-started/concepts) | 5 دقائق |

## أي تثبيت تختار؟ {#which-installation}

| الحالة | التثبيت | قاعدة البيانات |
|---|---|---|
| حاسوبك الشخصي الذي يعمل بنظام Windows | [Windows](./installation/windows) | [SQLite](./installation/sqlite) (الافتراضية) |
| محطة عملك التي تعمل بنظام Linux | [Linux](./installation/linux) | SQLite |
| جهاز Mac مزوّد بمعالج Apple Silicon | [macOS](./installation/macos) | SQLite |
| حاويات، أو تجربة سريعة دون تثبيت أي شيء | [Docker](./installation/docker) | SQLite، أو PostgreSQL مع ملف التراكب |
| خادم لفريق | [Linux](./installation/linux) أو [Docker](./installation/docker)، بالوضع المركزي | [PostgreSQL مع pgvector](./installation/postgresql) |

توفر جميع طرق التثبيت الميزات نفسها. وحده تسريع GPU لمحادثة الذكاء الاصطناعي المحلية يعتمد على المنصة (Windows وLinux على
معمارية x64؛ راجع [متطلبات النظام](./getting-started/system-requirements#gpu-optional)).

## بعد البدء {#after-the-start}

- يشرح [دليل المستخدم](./user-guide) كل شاشة في واجهة الويب.
- يغطي قسم [الإدارة والتكوين](./administration) المستخدمين، وتسجيل الدخول، وقواعد البيانات، والإعدادات، والأمان.
- يسرد قسم [استكشاف الأخطاء وإصلاحها](./troubleshooting) المشكلات حسب الرسالة والأعراض.

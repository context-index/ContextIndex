---
title: "استكشاف الأخطاء وإصلاحها"
description: "اعثر على الحل بحسب الرسالة أو الشاشة أو العَرَض، واجمع المعلومات المناسبة قبل طلب المساعدة."
---

لكل رسالة يعرضها ContextIndex سبب وحل في هذا التوثيق. ابحث عن نص الرسالة المطابق تمامًا باستخدام مربع البحث أعلى الصفحة، أو ابدأ من العَرَض أدناه.

## بحسب العَرَض {#by-symptom}

| العَرَض | الصفحة |
|---|---|
| يُغلق ContextIndex عند بدء التشغيل، أو يتعذر الوصول إلى الصفحة، أو يظهر الخطأ *400 Bad Request*، أو تُرفض الترقية | [يتعذر بدء تشغيل ContextIndex](./troubleshooting/startup-problems) |
| كلمة مرور غير صحيحة، أو حساب مقفل، أو رسالة *فشل تسجيل الدخول الخارجي*، أو تسجيل الخروج، أو رمز الإعداد | [مشكلات تسجيل الدخول](./troubleshooting/sign-in-problems) |
| يفشل اختبار اتصال PostgreSQL (الاتصال، أو المصادقة، أو TLS، أو CREATEDB، أو دور وقت التشغيل) | [تفشل فحوصات اتصال PostgreSQL](./troubleshooting/postgresql-connection) |
| يفشل فحص *pgvector متاح* أو *pgvector في قواعد البيانات الجديدة* | [pgvector غير متاح](./troubleshooting/pgvector-not-available) |
| يفشل تشغيل الفهرسة، أو يكتمل مع أخطاء، أو يبقى في قائمة الانتظار، أو تكون ملفات أو مجلدات مفقودة | [مشكلات الفهرسة](./troubleshooting/indexing-problems) |
| تعمل محادثة الذكاء الاصطناعي المحلية على CPU رغم وجود GPU | [لا يُستخدم GPU](./troubleshooting/gpu-not-used) |
| يتعذر على وكيل البرمجة بدء تشغيل ContextIndex أو الوصول إليه، أو لا يرى أي مشاريع، أو يتلقى الخطأ 401 | [يتعذر على وكيل البرمجة استخدام ContextIndex](./troubleshooting/mcp-connection) |

## بحسب الشاشة {#by-screen}

| الشاشة | موضع شرح المشكلات |
|---|---|
| الإعداد عند التشغيل الأول | [الإعداد عند التشغيل الأول ← الرسائل والحلول](./getting-started/first-run-setup#messages-and-solutions) |
| تسجيل الدخول | [مشكلات تسجيل الدخول](./troubleshooting/sign-in-problems#the-messages) |
| المراقبة ← مهام الفهرسة | [مشكلات الفهرسة](./troubleshooting/indexing-problems) |
| الذكاء الاصطناعي ← نماذج الذكاء الاصطناعي المحلية | [نماذج الذكاء الاصطناعي المحلية](./user-guide/local-ai-models)، [لا يُستخدم GPU](./troubleshooting/gpu-not-used) |
| الإدارة ← اتصالات قواعد البيانات | [تفشل فحوصات اتصال PostgreSQL](./troubleshooting/postgresql-connection) |
| الإدارة ← قاعدة البيانات | [تفشل فحوصات اتصال PostgreSQL ← الإدارة ← قاعدة البيانات](./troubleshooting/postgresql-connection#administration--database-the-management-database) |
| الإدارة ← التشخيص ← سياسة مجلدات المصادر | [مشكلات الفهرسة ← سياسة المصادر](./troubleshooting/indexing-problems#the-source-policy) |

## اجمع المعلومات قبل طلب المساعدة {#collect-information-before-asking-for-help}

1. **نص الرسالة المطابق تمامًا**، منسوخًا كنص (لا كلقطة شاشة فقط)، والموضع الذي ظهرت فيه.
2. **الإصدار**: `contextindex version` (الإصدار، ووقت التشغيل، والمنصة).
3. **طريقة التثبيت**: أرشيف إصدار، أو Docker، أو بناء من المصدر؛ والمنصة؛ والوضع المحلي أو المركزي؛ وSQLite أو PostgreSQL.
4. **السجل** في الفترة المحيطة بوقت حدوث المشكلة: وحدة التحكم، أو `journalctl -u contextindex`، أو `docker compose logs contextindex`.
5. **`contextindex info`**: الإصدار، ومجلد البيانات، وقاعدة البيانات، والنماذج بتنسيق JSON (تُحجب سلسلة الاتصال).
6. للفهرسة: بيانات تشخيص التشغيل (المراقبة ← مهام الفهرسة، ثم اختر التشغيل). ولـGPU: السبب والتفاصيل التقنية في لوحة GPU.

يمكن للمسؤولين أيضًا تنزيل حزمة تشخيص من **الإدارة ← التشخيص** (راجع
[التشخيص](./administration/diagnostics)).

:::danger[لا تشارك الأسرار أبدًا]

قبل نشر سجل أو إعدادات أو رسالة، أزل كلمات المرور، وسلاسل الاتصال التي تحتوي على كلمات مرور، ومفاتيح API (`cix_…`)، والرموز،
ورمز الإعداد، وأسماء المضيفين الخاصة. تحتوي النسخ الاحتياطية ومجلد `keys` على أسرار: لا تُرفقها أبدًا.

:::

## صفحات ذات صلة {#related-pages}

- [التثبيت](./installation)
- [الإدارة والإعدادات](./administration)

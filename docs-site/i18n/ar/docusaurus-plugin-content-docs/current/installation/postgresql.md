---
title: "PostgreSQL مع pgvector"
description: "استخدم خادم PostgreSQL لقاعدة بيانات الإدارة وقواعد بيانات المشاريع: متطلبات الخادم، ودور التهيئة بصلاحية CREATEDB، ودور وقت التشغيل الاختياري، وpgvector في template1، وTLS، وميزانية الاتصالات، وكيفية توصيل ContextIndex."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

يمكن لـ ContextIndex تخزين بياناته على خادم PostgreSQL بدلًا من ملفات SQLite. هذا هو الإعداد الموصى به لخوادم الفرق، ولأعداد كبيرة من المستخدمين المتزامنين، وللمشاريع الكبيرة جدًا: تبقى المتجهات في قاعدة البيانات مع فهرس HNSW (pgvector) بدلًا من تحميلها في الذاكرة. يعثر البحث بالكلمات المفتاحية على النتائج ويرتّبها تمامًا كما في SQLite ([البحث بالكلمات المفتاحية على PostgreSQL](../administration/database#keyword-search-on-postgresql))، لذا يعطي المشروع النتائج نفسها في كليهما.

يُستخدم PostgreSQL في موضعين مستقلين:

| المحتوى | موضع الاختيار | ملاحظات |
|---|---|---|
| **قاعدة بيانات الإدارة** (المستخدمون، والإعدادات، والمشاريع، والتشغيلات) | في [إعداد التشغيل الأول](../getting-started/first-run-setup#postgresql)، أو عبر إعدادات التهيئة، أو لاحقًا ضمن الإدارة ← قاعدة البيانات | قاعدة بيانات واحدة، اسمها الافتراضي `contextindex`. يؤدي تغييرها لاحقًا إلى البدء بقاعدة بيانات فارغة. |
| **قواعد بيانات المشاريع** (واحدة لكل مشروع) | الخادم المحفوظ ضمن **الإدارة ← اتصالات قواعد البيانات**؛ ولكل مشروع في معالج المشروع أو باستخدام *تغيير قاعدة البيانات* | يحصل كل مشروع على قاعدة بيانات خاصة به باسم `ci_<project-id>_<hash>` على ذلك الخادم. |

يمكنك الجمع بينهما: قاعدة بيانات إدارة SQLite مع قواعد بيانات مشاريع PostgreSQL، أو العكس. يحفظ إعداد التشغيل الأول الخادم الذي أدخلته ضمن اتصالات قواعد البيانات أيضًا، لتتمكن المشاريع الجديدة من استخدامه فورًا.

## متطلبات الخادم {#server-requirements}

| المتطلب | السبب | الفحص الذي يتحقق منه |
|---|---|---|
| PostgreSQL **13 أو أحدث** | الميزات التي يتطلبها المخطط | <span class="ci-ui" data-key="CheckServerVersion">إصدار PostgreSQL</span> |
| تثبيت امتداد **pgvector** على الخادم | المتجهات وفهرس HNSW لها | <span class="ci-ui" data-key="CheckPgvectorAvailable">pgvector متاح</span> |
| تفعيل pgvector في `template1` (أو استخدام مستخدم فائق، أو تعيين pgvector امتدادًا موثوقًا) | يجب أن تتمكن قاعدة بيانات المشروع الجديدة من تفعيل pgvector؛ وpgvector ليس امتدادًا موثوقًا | <span class="ci-ui" data-key="CheckPgvectorInstallable">pgvector في قواعد البيانات الجديدة</span> |
| دور بصلاحية **CREATEDB** (مستخدم التهيئة) | يحصل كل مشروع على قاعدة بيانات خاصة به، ينشئها هذا الدور ويملكها | <span class="ci-ui" data-key="CheckCreateDatabase">صلاحية إنشاء قاعدة بيانات</span> |
| عدد كافٍ من الاتصالات (`max_connections`) | تحتفظ كل عملية ContextIndex بمجمّعات اتصالات | قسم *الاتصالات* في اتصالات قواعد البيانات |

تجد خطوات تثبيت pgvector على Windows وDebian/Ubuntu وRed Hat وmacOS وDocker وخدمات السحابة المُدارة في [pgvector غير متاح](../troubleshooting/pgvector-not-available#install-pgvector).

## 1. تثبيت PostgreSQL وpgvector {#1-install-postgresql-and-pgvector}

| المنصة | PostgreSQL | pgvector |
|---|---|---|
| Debian، Ubuntu | `sudo apt install postgresql-17` من [مستودع PostgreSQL APT](https://wiki.postgresql.org/wiki/Apt) | `sudo apt install postgresql-17-pgvector` |
| Red Hat، Rocky، Alma، Fedora | [مستودع PostgreSQL Yum](https://www.postgresql.org/download/linux/redhat/) | `sudo dnf install pgvector_17` |
| Windows | برنامج تثبيت EDB | ابنِه باستخدام أدوات Visual Studio C++ ([الخطوات](../troubleshooting/pgvector-not-available#windows-edb-installer)) |
| macOS | Homebrew أو Postgres.app | `brew install pgvector`؛ يتضمنه Postgres.app |
| Docker | الصورة `pgvector/pgvector:pg17` (أو إصدار رئيسي آخر) | مضمّن؛ وتجهّز طبقة Compose الإضافية في ContextIndex كل شيء ([Docker](./docker#postgresql-composereleasepostgresyaml)) |
| خدمة سحابة مُدارة | PostgreSQL 13+ لدى المزوّد | فعّل الامتداد `vector` في إعدادات المزوّد |

استبدل `17` برقم الإصدار الرئيسي الذي تستخدمه. يعمل أي إصدار بدءًا من 13؛ استخدم إصدارًا حديثًا.

## 2. إنشاء الأدوار {#2-create-the-roles}

اتصل باسم مستخدم فائق (مثلًا باستخدام `sudo -u postgres psql`) ونفّذ:

```sql
-- The provisioning user: creates and owns the project databases and their schema. Not a superuser.
CREATE ROLE contextindex LOGIN CREATEDB PASSWORD 'choose-a-long-password';

-- Optional, recommended: the runtime user for all reads and writes. No CREATEDB.
CREATE ROLE contextindex_runtime LOGIN PASSWORD 'choose-another-long-password';

-- pgvector for every database created from now on (new databases are copies of template1).
\c template1
CREATE EXTENSION IF NOT EXISTS vector;
```

| الدور | الصلاحيات | الاستخدام |
|---|---|---|
| مستخدم التهيئة (`contextindex`) | `LOGIN CREATEDB` | إنشاء قواعد بيانات المشاريع، وامتلاكها، وترحيل مخططاتها (مخطط المعرفة، وفهرس HNSW لكل نموذج تضمين). عند استخدام PostgreSQL لقاعدة بيانات الإدارة، يملك هذا الدور قاعدة البيانات تلك أيضًا. |
| مستخدم وقت التشغيل (`contextindex_runtime`، اختياري) | `LOGIN` فقط | جميع عمليات القراءة والكتابة في قواعد بيانات المشاريع. يمنحه ContextIndex، لكل قاعدة بيانات مشروع جديدة، صلاحية `CONNECT` (المسحوبة من `PUBLIC`)، وصلاحيات `SELECT, INSERT, UPDATE, DELETE` على الجداول، و`USAGE, SELECT` على التسلسلات، ويضبطها أيضًا بوصفها صلاحيات افتراضية. لا يملك صلاحيات DDL. |

عند عدم تحديد مستخدم وقت التشغيل، يتولى مستخدم التهيئة كل شيء. يمكن أيضًا استخدام مستخدم فائق بوصفه مستخدم تهيئة، لكن الفحص يعرض حينها <span class="ci-ui">'postgres' مستخدم فائق (superuser)، ويكفي دور يملك CREATEDB فقط، وهو أكثر أمانًا.</span> لا يمنح ContextIndex صلاحية `CREATEDB` أو صلاحيات المستخدم الفائق لأي أحد مطلقًا.

## 3. السماح بالاتصال {#3-allow-the-connection}

عندما يعمل ContextIndex على جهاز مختلف عن جهاز PostgreSQL:

```ini title="postgresql.conf"
listen_addresses = '*'          # or the server's address
ssl = on                        # with ssl_cert_file and ssl_key_file
```

```text title="pg_hba.conf"
# TYPE   DATABASE  USER                               ADDRESS          METHOD
hostssl  all       contextindex,contextindex_runtime  10.0.0.20/32     scram-sha-256
```

يلزم استخدام `all` لأن كل مشروع ينشئ قاعدة بيانات جديدة (`ci_…`)، ولأن الفحوص تتصل أيضًا بقاعدة بيانات الصيانة `postgres` وبـ `template1`. أعد تحميل PostgreSQL بعد ذلك (`SELECT pg_reload_conf();`).

## 4. TLS {#4-tls}

| الوضع | المعنى |
|---|---|
| <span class="ci-ui" data-key="TlsRequire">اشتراط</span> | اتصال مشفّر. مع التحقق من الشهادة باستخدام <span class="ci-ui" data-key="ValidateFull">جهة إصدار الشهادات واسم المضيف</span> (الافتراضي)، أو <span class="ci-ui" data-key="ValidateCa">جهة إصدار الشهادات</span>، أو <span class="ci-ui" data-key="ValidateNone">لا شيء (التشفير فقط)</span>. |
| <span class="ci-ui" data-key="TlsPrefer">تفضيل (TLS عند توفره)</span> | اتصال مشفّر عندما يوفّر الخادم TLS؛ لا تُفحص الشهادة. |
| <span class="ci-ui" data-key="TlsDisable">تعطيل (غير مشفّر)</span> | دون TLS. استخدمه على الجهاز نفسه أو داخل شبكة Docker فقط. |

إذا كانت شهادة الخادم صادرة عن جهة إصدار شهادات داخلية، فضع شهادة الجذر (`.crt` أو `.pem` أو `.cer`) في مجلد `certificates` داخل [دليل البيانات](../administration/data-directory)، واخترها بوصفها <span class="ci-ui" data-key="RootCertificate">شهادة الجذر</span>. بخلاف ذلك، يُستخدم مخزن الثقة في نظام التشغيل. يوفّر إعداد التشغيل الأول الأوضاع الثلاثة مع التحقق الكامل باستخدام مخزن الثقة في نظام التشغيل؛ ويمكنك اختيار شهادة جذر لاحقًا ضمن اتصالات قواعد البيانات.

## 5. توصيل ContextIndex {#5-connect-contextindex}

### في إعداد التشغيل الأول {#in-the-first-run-setup}

اختر <span class="ci-ui" data-key="SetupUsePostgres">استخدام PostgreSQL بدلًا من ذلك</span>، وأدخل المضيف، والمنفذ، ومستخدم التهيئة، وكلمة مروره، واسم قاعدة بيانات الإدارة، ووضع TLS، ثم اختر <span class="ci-ui" data-key="SetupUsePostgresSubmit">اختبار PostgreSQL واستخدامه</span>. تجد شرحًا لكل حقل وفحص في [إعداد التشغيل الأول](../getting-started/first-run-setup#postgresql).

### عبر إعدادات التهيئة {#by-configuration}

لعمليات النشر المؤتمتة أو النشر في الحاويات، اضبط قاعدة بيانات الإدارة في متغيرات البيئة:

```bash
ContextIndex__Database__Provider=PostgreSql
ContextIndex__Database__ConnectionString="Host=db.example.org;Port=5432;Database=contextindex;Username=contextindex;Password=<password>;SSL Mode=VerifyFull;Maximum Pool Size=20"
```

تستخدم سلسلة الاتصال تنسيق Npgsql. تنشئ عمليات الترحيل قاعدة البيانات عند بدء التشغيل الأول إذا لم تكن موجودة. تكون الأولوية حينها لهذه الإعدادات على صفحة الإعداد وعلى الإدارة ← قاعدة البيانات. احتفظ بكلمة المرور في متغيرات البيئة أو في مخزن للأسرار، وليس في ملف داخل المستودع. ويقرأ CLI متغيرات البيئة نفسها.

### قواعد بيانات المشاريع: اتصالات قواعد البيانات {#project-databases-database-connections}

ضمن **الإدارة ← اتصالات قواعد البيانات**، يتضمن اتصال PostgreSQL الوحيد في هذا التثبيت الحقول التالية:

| الحقل | القيمة الافتراضية | المعنى |
|---|---|---|
| <span class="ci-ui" data-key="HostOrIp">اسم المضيف أو عنوان IP</span> | – | الخادم |
| <span class="ci-ui" data-key="Port">المنفذ</span> | 5432 | من 1 إلى 65535 |
| <span class="ci-ui" data-key="ProvisioningUser">مستخدم التهيئة</span> | – | <span class="ci-ui" data-key="ProvisioningUserHint">يحتاج إلى CREATEDB؛ ويملك قواعد بيانات المشاريع ومخططاتها.</span> |
| <span class="ci-ui" data-key="Password">كلمة المرور</span> | – | <span class="ci-ui" data-key="PasswordRequiredHint">تُخزَّن مشفّرة؛ ولا تُعرض مرة أخرى أبدًا.</span> إذا تركتها فارغة عند التعديل، يُحتفَظ بكلمة المرور المخزّنة. |
| <span class="ci-ui" data-key="RuntimeUser">مستخدم وقت التشغيل (موصى به)</span> | فارغ | <span class="ci-ui" data-key="RuntimeUserHint">دور مقيَّد دون CREATEDB لجميع عمليات القراءة والكتابة؛ فارغ = مستخدم التهيئة.</span> |
| <span class="ci-ui" data-key="RuntimePassword">كلمة مرور وقت التشغيل</span> | – | مفعَّل عند إدخال مستخدم وقت التشغيل |
| <span class="ci-ui" data-key="TlsMode">وضع SSL/TLS</span> | اشتراط | <span class="ci-ui" data-key="TlsModeHint">اشترط TLS للخوادم التي تتصل بها عبر الشبكة.</span> |
| <span class="ci-ui" data-key="CertificateValidation">التحقق من الشهادة</span> | جهة إصدار الشهادات واسم المضيف | مع وضع اشتراط فقط |
| <span class="ci-ui" data-key="RootCertificate">شهادة الجذر</span> | مخزن الثقة في نظام التشغيل | ملفات مجلد `certificates` |
| <span class="ci-ui" data-key="ConnectionTimeout">مهلة الاتصال</span> | 15 s | من 1 إلى 300 s |
| <span class="ci-ui" data-key="MaintenanceDatabase">قاعدة بيانات الصيانة</span> | `postgres` | <span class="ci-ui" data-key="MaintenanceDatabaseHint">تُستخدم للفحوصات على مستوى الخادم ولـ CREATE DATABASE (عادةً postgres).</span> |

ينفّذ <span class="ci-ui" data-key="TestConnection">اختبار الاتصال</span> أحد عشر فحصًا دون تغيير أي شيء على الخادم. ويضيف <span class="ci-ui" data-key="AllowProvisioningProbe">السماح باختبار التهيئة</span> إنشاء قاعدة بيانات مؤقتة باسم `ci_probe_…`، وتفعيل pgvector، واستخدام جدول (باسم مستخدم وقت التشغيل)، ثم إزالة قاعدة البيانات المؤقتة. ويُجري الزر <span class="ci-ui" data-key="SaveChanges">حفظ التغييرات</span> (في شريط الحفظ الذي يظهر بعد إجراء تغيير) الاختبار أولًا، ويرفض حفظ مستخدم تهيئة لا يملك صلاحية CREATEDB. تجد كل فحص ورسالة مع الحل في [فشل فحوص اتصال PostgreSQL](../troubleshooting/postgresql-connection). والصفحة نفسها: [اتصالات قواعد البيانات](../administration/database-connections).

بعد ذلك، اختر PostgreSQL خيارًا افتراضيًا للمشاريع الجديدة في قسم *المشاريع الجديدة* من الصفحة نفسها، أو لكل مشروع في معالج المشروع (<span class="ci-ui" data-key="KnowledgeDatabase">قاعدة بيانات المعرفة</span>).

## ميزانية الاتصالات {#the-connection-budget}

لكل عملية ContextIndex (مضيف الويب، وكل أمر CLI، وكل خادم MCP محلي) مجمّعات اتصالات خاصة بها:

| المجمّع | الحجم الافتراضي |
|---|---|
| قاعدة بيانات الإدارة | **الحد الأقصى الافتراضي لحجم المجمّع في Npgsql هو 100**، ما لم تحدّد سلسلة الاتصال قيمة أخرى |
| قواعد بيانات المشاريع | `PostgresMaxOpenDatabases` (14) × (`PostgresMaxPoolSizePerDatabase` (5) + 1 لمالك المخطط عند استخدام مستخدم وقت التشغيل) = **84** لكل عملية (70 دون مستخدم وقت التشغيل) |

يقبل PostgreSQL افتراضيًا 100 اتصال (`max_connections`)، منها 3 محجوزة للمستخدمين الفائقين. قد تتجاوز عدة عمليات هذا الحد؛ فتفشل الاتصالات الجديدة عندئذٍ بالرسالة `sorry, too many clients already`. تعرض صفحة اتصالات قواعد البيانات أسوأ حالة لإعداداتك الحالية في قسم *الاتصالات* (<span class="ci-ui" data-key="DbConnBudgetExceeded">قد تنفد اتصالات الخادم</span>)، مع التغييرات التي يمكنك إجراؤها:

- اضبط `Maximum Pool Size=20` (أو قيمة مشابهة) في سلسلة اتصال قاعدة بيانات الإدارة؛
- خفّض `ContextIndex:Storage:PostgresMaxPoolSizePerDatabase` أو `ContextIndex:Storage:PostgresMaxOpenDatabases`؛
- ارفع `max_connections` على الخادم (تضبطه طبقة Docker Compose الإضافية على 200)، أو ضع أمامه وسيطًا لتجميع الاتصالات مثل PgBouncer؛
- شغّل عددًا أقل من عمليات ContextIndex المتصلة بالخادم في الوقت نفسه.

## الترقيات والنسخ الاحتياطية {#upgrades-and-backups}

- **لا ينشئ ContextIndex نسخًا احتياطية من قواعد بيانات PostgreSQL**. انسخها احتياطيًا باستخدام `pg_dump` (أو النسخ الاحتياطية التي توفرها المنصة أو الاسترداد إلى نقطة زمنية محددة): قاعدة بيانات الإدارة وكل قاعدة بيانات مشروع (`ci_…`).
- افتراضيًا، **يرفض** مضيف الويب ترقية مخطط قاعدة بيانات PostgreSQL. أنشئ نسخة احتياطية، ثم نفّذ `contextindex migrate --confirm-backup` باستخدام الإصدار الجديد. راجع [الترقية](./upgrading#postgresql-direct-installation-or-server).
- يحتاج **الإصدار 2 من مخطط المعرفة** (البحث بالكلمات المفتاحية الذي يعثر على النتائج ويرتّبها تمامًا كما في SQLite) أيضًا إلى هذه الترقية المؤكّدة: `contextindex migrate --confirm-backup`. تضيف هذه الخطوة عمودين فقط؛ وتُملأ بيانات المقاطع الموجودة في الخلفية، ويظل البحث يعمل طوال الوقت. راجع [البحث بالكلمات المفتاحية على PostgreSQL](../administration/database#keyword-search-on-postgresql).
- تفكّ حلقة المفاتيح في دليل البيانات تشفير كلمات المرور المحفوظة: انسخها احتياطيًا مع ملفات تفريغ قواعد البيانات. راجع [النسخ الاحتياطي والاستعادة](./backup-and-restore#postgresql).

## صفحات ذات صلة {#related-pages}

- [pgvector غير متاح](../troubleshooting/pgvector-not-available)
- [فشل فحوص اتصال PostgreSQL](../troubleshooting/postgresql-connection)
- [Docker وDocker Compose](./docker)
- [اتصالات قواعد البيانات](../administration/database-connections) و[قاعدة البيانات](../administration/database)

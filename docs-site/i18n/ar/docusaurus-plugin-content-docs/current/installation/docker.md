---
title: "Docker وDocker Compose"
description: "شغّل ContextIndex في حاوية: الصورة وملفات Compose لـ SQLite وPostgreSQL مع pgvector، وكل متغيرات .env، ودور PostgreSQL المخصص، والمنافذ ووحدات التخزين والمصادر والنماذج والنسخ الاحتياطية والمشكلات."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

## الحزمة الكاملة بملف تشغيل واحد {#the-full-stack}

يشغّل ملف تشغيل واحد كل شيء، دون أي ملف تحتاج إلى تعديله:

| الجزء | ما تحصل عليه |
|---|---|
| ContextIndex | الصورة المنشورة للإصدار، مقوّاة (نظام ملفات جذري للقراءة فقط، بلا صلاحيات capabilities)، على **http://127.0.0.1:5184** فقط. |
| PostgreSQL مع pgvector | حاوية مستقلة، بكلمات مرور عشوائية في `.env`؛ ويحصل كل مشروع جديد على قاعدة بيانات خاصة به. |
| مجلداتك | عند التشغيل الأول نافذة لاختيار مجلد (Windows) أو سؤال (Linux وmacOS): *ما المجلد الذي يحتوي على مشاريعك؟* يُربط المجلد **للقراءة فقط**؛ شغّل ملف التشغيل مرة أخرى لإضافة مجلد آخر. |
| GPU | مع بطاقة NVIDIA تعمل في Docker، الصورة `<version>-gpu-nvidia` بالبيانات نفسها؛ وإلا فالمعالج المركزي CPU. |

شغّل `start-contextindex.ps1` (Windows) أو `start-contextindex.sh` (Linux وmacOS) من الملف `contextindex-<version>-docker.zip` الخاص
بالإصدار: راجع [أسهل طريقة](#start-file).

تشغّل صورة الحاوية مضيف الويب (الواجهة وAPI وMCP عن بُعد والفهرسة في الخلفية)، وتتضمن CLI. يحتوي المستودع على خمسة
ملفات Compose:

| الملف | الاستخدام |
|---|---|
| `compose.release.yaml` | صورة **منشورة** بإصدار محدد، مع SQLite وإعدادات لتعزيز الأمان (نظام ملفات جذر للقراءة فقط، ومن دون أي قدرات Linux (capabilities)). للاستخدام اليومي. |
| `compose.release.postgres.yaml` | ملف يُطبّق فوق `compose.release.yaml`: يضيف PostgreSQL مع pgvector، ودورًا مخصصًا للتطبيق. |
| `compose.release.gpu.yaml` | طبقة إضافية لـ `compose.release.yaml`: صورة GPU من NVIDIA `<version>-gpu-nvidia` مع وحدات تخزين البيانات والنماذج **نفسها**. يضيفها ملف التشغيل تلقائيًا. |
| `compose.yaml` | الصورة **المبنية من المصدر** (`docker/Dockerfile`)، مع SQLite. للتطوير والاختبارات. |
| `compose.postgres.yaml` | ملف يُطبّق فوق `compose.yaml`: يضيف PostgreSQL مع pgvector. |

تربط ملفات PostgreSQL الإضافية برنامج التهيئة النصي `docker/postgres/initdb/10-contextindex.sh` من المستودع: أبقِ مجلد `docker/`
بجوار ملفات Compose.
يضم الأرشيف `contextindex-<version>-docker.zip` في الإصدار هذه الملفات في أماكنها الصحيحة، ومعها
[ملفات التشغيل](#start-file)؛ ويمكن أيضًا استنساخ المستودع عند وسم الإصدار.

## أسهل طريقة: ملف تشغيل واحد (PostgreSQL) {#start-file}

تحتاج إلى Docker: ‏Docker Desktop على Windows وmacOS، أو Docker Engine مع إضافة Compose بالإصدار 2.17 أو أحدث على Linux.
نزّل `contextindex-<version>-docker.zip` من الإصدار، وفك ضغطه، ثم شغّل ملف التشغيل داخل المجلد الناتج.

Windows (PowerShell):

```powershell
powershell -ExecutionPolicy Bypass -File .\start-contextindex.ps1
```

Linux وmacOS:

```bash
sh start-contextindex.sh
```

ينفّذ ملف التشغيل ما يلي:

1. يكتب ملف `.env` برقم الإصدار المنزَّل وبكلمات مرور عشوائية لقاعدة البيانات، ولا يستطيع قراءته إلا المستخدم الحالي؛ ولا يعرض كلمات المرور أبدًا؛
2. يسأل عن المجلد الذي يحتوي على مشاريعك: في Windows تُفتح نافذة لاختيار مجلد (*ما المجلد الذي يحتوي على مشاريعك؟*؛ يتخطى زر
   الإلغاء هذه الخطوة)، وفي Linux وmacOS تكتب المسار (يتخطاها الحقل الفارغ). يربط المجلد **للقراءة فقط** تحت `/sources/<name>`. ويرفض
   محركًا كاملًا ومجلدات نظام التشغيل وأي مجلد يحتوي على مجلد التشغيل (مع `.env`)، ويسأل قبل مشاركة مجلد المستخدم بأكمله؛
3. يستخدم GPU عندما تعمل بطاقة NVIDIA في Docker (تقرر ذلك حاوية اختبار قصيرة): الصورة `<version>-gpu-nvidia` مع
   `compose.release.gpu.yaml` ووحدات تخزين البيانات نفسها؛ وإلا، أو إذا فشل ذلك التشغيل، فالمعالج المركزي CPU. يُبقي
   `CONTEXTINDEX_GPU=off` على المعالج المركزي؛
4. ينزّل الصور ويشغّل ContextIndex مع PostgreSQL (‏`compose.release.yaml` مع `compose.release.postgres.yaml`)؛
5. ينتظر حتى يستجيب ContextIndex، ثم يفتح **http://127.0.0.1:5184** ويعرض أوامر الحصول على
   [رمز الإعداد](../getting-started/first-run-setup#the-setup-token) وأمر الإيقاف.

يمكنك تشغيله مرة أخرى في أي وقت: يبقى ملف `.env` وتبقى البيانات. كلمات المرور في `.env` هي مفتاح قاعدة البيانات: إذا فُقد
الملف يتوقف ملف التشغيل بدلًا من إنشاء كلمات مرور جديدة. إذا كان المنفذ 5184 مشغولًا، فاضبط `CONTEXTINDEX_PORT` في `.env`
ثم شغّله مرة أخرى. وللترقية، انسخ `.env` إلى مجلد التنزيل الجديد واتبع [الترقية](./upgrading#docker).

يحفظ PostgreSQL قاعدة بيانات الإدارة في ContextIndex، وكذلك قواعد بيانات المشاريع في التثبيت المنشأ بملف التشغيل: يحصل
كل مشروع جديد على قاعدة بيانات خاصة به من دون أي خطوة إضافية. عند التشغيل الأول يُحفظ الخادم المرفق ضمن **الإدارة ← اتصالات
قواعد البيانات** (الدور `contextindex` ينشئ قواعد البيانات، والدور `contextindex_runtime`، الذي لا يستطيع إنشاء أي منها، يقرأ
فيها ويكتب)، ويصبح الخيار الافتراضي للمشاريع الجديدة. يمكنك تغيير ذلك هناك في أي وقت: لا يستبدل أي تشغيل لاحق ما اخترته، وتبقى
المشاريع الموجودة في أماكنها. أما المجلد الذي كتبت ملف `.env` فيه بنفسك فلا يتغير فيه شيء؛ راجع
[قواعد بيانات المشاريع على PostgreSQL](#project-databases-on-postgresql).

**مجلداتك.** يسأل كل تشغيل لاحق عمّا إذا كنت تريد إضافة مجلد آخر (Enter: لا)؛ ومع مجلد جديد تُنشأ حاوية ContextIndex من جديد
وتبقى وحدات تخزين البيانات. ودون وحدة تحكم (مهمة مجدولة، `-NonInteractive`) لا يسأل شيئًا؛ ويضيف `CONTEXTINDEX_ADD_FOLDER=<path>` مجلدًا
من سكربت. تُسرد المجلدات في `host-folders.txt`، مجلد في كل سطر (احذف سطرًا وشغّل ملف التشغيل مرة أخرى لإزالة مجلد)؛ ومنه يكتب ملف
التشغيل `compose.host-folders.yaml`.

في ContextIndex، يفتح <span class="ci-ui" data-key="FolderBrowse">استعراض</span> بجوار كل حقل مجلد (عند إضافة مشروع، وفي مصادر المشروع) نافذة <span class="ci-ui" data-key="FolderBrowseTitle">اختيار مجلد</span>: المجلدات التي شاركتها، بمساراتها
على حاسوبك (`C:\Users\me\source\shop`)، وأسماء المجلدات فقط. ويُحوَّل مسار حاسوبك الذي تلصقه إلى مساره داخل الحاوية
(`/sources/source/shop`). ولمجلد لم تشاركه تظهر الرسالة <span class="ci-msg" data-key="SourcePathHostFolderNotShared">D:\docs مجلد على حاسوبك لا يستطيع ContextIndex في Docker رؤيته. شغّل ملف التشغيل (start-contextindex) مرة أخرى وأضف هذا المجلد أو مجلدًا أعلى منه، أو اربطه في ملف Compose، ثم اختره مرة أخرى.</span> لا تُبلغ مجلدات Windows المربوطة في Docker عن تغييرات الملفات، لذلك
تفحصها المشاريع في وضع *المراقبة* كل دقيقة.

:::warning
لا يشمل `contextindex backup` المشاريع المخزنة في PostgreSQL: انسخها احتياطيًا باستخدام `pg_dump` ([النسخ الاحتياطي والاستعادة](./backup-and-restore#docker)).
:::

:::info[عدد أقل من المعالجات أو لا توجد بطاقة رسوميات في Docker على Windows]

يرى ContextIndex في Docker معالجات الآلة الافتراضية Linux التابعة لـ Docker وذاكرتها وبطاقة رسومياتها، لا تلك الخاصة بالحاسوب. فإذا
أظهر عددًا من المعالجات أقل مما في الحاسوب، أو لم يُظهر أي بطاقة رسوميات، فالأرجح أن الحد مصدره Docker:
- **المعالجات والذاكرة** (Docker Desktop مع WSL 2، وهو الإعداد الافتراضي): اضبطها في `%UserProfile%\.wslconfig`، في القسم `[wsl2]`،
  بالمفتاحين `processors=` و`memory=`، ثم شغّل `wsl --shutdown` وأعد تشغيل Docker Desktop. ودون هذا الملف يحصل WSL 2 على جميع
  المعالجات المنطقية ونصف الذاكرة. ومع الواجهة الخلفية Hyper-V: في Docker Desktop، **Settings → Resources → Advanced**.
- **بطاقة الرسوميات:** يستخدم ملف التشغيل بطاقة NVIDIA تلقائيًا عندما تعمل في Docker (برنامج تشغيل NVIDIA حديث، وDocker Desktop مع
  WSL 2). ولا يمرّر Docker Desktop إلى الحاويات سوى بطاقات NVIDIA؛ ومع بطاقة رسوميات من AMD أو Intel تبقى الحاوية على المعالج المركزي CPU.
- **أو شغّل ContextIndex مباشرة على Windows**، حيث يرى كل المعالجات وبطاقة الرسوميات: فالأرشيف الذي يبدأ عند تسجيل الدخول
  ([مهمة مجدولة](./windows#5-start-automatically-at-sign-in)) يحتفظ بـ GPU لمحادثة الذكاء الاصطناعي، أما حزمة MSI فتثبّت خدمة Windows
  غالبًا ما تشغّل محادثة الذكاء الاصطناعي على المعالج المركزي ([التشغيل كخدمة Windows](./windows#run-as-a-windows-service)).

:::

## البدء السريع {#quick-start}

لتجربة ContextIndex يكفي أمر `docker run` واحد. نزّل صورة الإصدار الحالي (`linux/amd64` و`linux/arm64`):

```bash
docker pull ghcr.io/context-index/contextindex:0.9.0-beta.4
```

شغّلها مع وحدة تخزين مسمّاة للبيانات وأحد مجلداتك للقراءة فقط ضمن `/sources`:

```bash
docker run -d --name contextindex --restart unless-stopped \
  -p 127.0.0.1:5184:8080 \
  -v contextindex-data:/data \
  -v /home/me/src/shop:/sources/shop:ro \
  ghcr.io/context-index/contextindex:0.9.0-beta.4
```

في PowerShell، أنهِ الأسطر بعلامة الاقتباس المائلة (`` ` ``) بدلًا من `\`، واكتب مجلد المضيف بالصيغة `C:\src\shop`.

اقرأ رمز الإعداد الصالح لمرة واحدة من السجل، ثم افتح **http://127.0.0.1:5184** وأدخله في إعداد التشغيل الأول:

```bash
docker logs contextindex     # ContextIndex has no users yet. First-run setup token: XXXXX-XXXXX-XXXXX-XXXXX (valid until …)
```

يظل الرمز صالحًا 30 دقيقة، ويُصدر الأمر `docker exec contextindex contextindex setup-token --new` رمزًا جديدًا (راجع [رمز الإعداد](../getting-started/first-run-setup#the-setup-token)). سجّل المجلد في ContextIndex بمساره داخل الحاوية (`/sources/shop`). ويعرض `docker ps` الحاوية بالحالة `healthy` بمجرد أن تبدأ بالاستجابة.

للاستخدام اليومي، استخدم [`compose.release.yaml`](#sqlite-composereleaseyaml): فهو يثبّت الإصدار في `.env`، ويحفظ النماذج في وحدة تخزين مستقلة، ويعزّز أمان الحاوية (نظام ملفات جذر للقراءة فقط، ومن دون أي قدرات Linux). ينشئ Compose وحدات تخزين خاصة به، لذا يبدأ تثبيتًا جديدًا؛ احذف حاوية البدء السريع أولًا (`docker rm -f contextindex`)، لأن كلتيهما تستخدمان المنفذ 5184.

## الصورة {#the-image}

| الخاصية | القيمة |
|---|---|
| الاسم | `ghcr.io/context-index/contextindex`، بالوسوم `X.Y.Z` (و`X.Y` و`latest` لأحدث إصدار مستقر؛ لا تستخدم ملفات Compose الوسم `latest` أبدًا)، و`X.Y.Z-beta.N` للإصدار التجريبي، مثل `0.9.0-beta.4` |
| المنصات | `linux/amd64`، `linux/arm64` |
| GPU من NVIDIA | `X.Y.Z-gpu-nvidia` (`linux/amd64`): الصورة نفسها لبطاقات NVIDIA، موقّعة وموثّقة مثل غيرها؛ ويختارها [ملف التشغيل](#start-file) تلقائيًا |
| الأساس | `mcr.microsoft.com/dotnet/aspnet:11.0` (Ubuntu 26.04)، مثبّت ببصمة المحتوى |
| المستخدم | المستخدم `app` الذي لا يملك صلاحيات root (UID 1654) |
| المنفذ | `8080` داخل الحاوية (`ASPNETCORE_URLS=http://+:8080`) |
| البيانات | وحدة التخزين `/data` (`ContextIndex__DataDirectory=/data`) |
| الوضع | `ContextIndex__DeploymentMode=Local` |
| الحزم | `git` و`curl` (لفحص السلامة) و`libgomp1` (لمحادثة الذكاء الاصطناعي المحلية) و`libvulkan1` و`mesa-vulkan-drivers` (لدعم Vulkan على وحدات الرسومات) |
| فحص السلامة | `curl -fsS http://localhost:8080/api/v1/health` كل 30 ثانية (تفحص ملفات Compose المسار `/health`) |
| CLI | `contextindex` (`/usr/local/bin/contextindex`)، مع دليل البيانات نفسه |

تعتمد التضمينات والمحادثة المحلية على وحدة المعالجة المركزية في الحاوية افتراضيًا. لاستخدام وحدة رسومات فعلية من AMD أو Intel، اختر ملف التعريف `gpu-vulkan`. وبالنسبة إلى NVIDIA، اختر `gpu-nvidia` مع NVIDIA Container Toolkit وبرنامج تشغيل Vulkan ICD.

يستخدم NVIDIA Container Toolkit الإعداد `compute,utility` افتراضيًا. لذا قد يعرض الأمر `nvidia-smi` البطاقة حتى عند غياب مشغّل Vulkan الخاص ببطاقات NVIDIA وملف تعريفه (ICD). تحتاج المحادثة المحلية والتضمينات عبر WebGPU إلى هذا المشغّل. عند إنشاء الحاوية، أضف `--gpus all -e NVIDIA_DRIVER_CAPABILITIES=compute,utility,graphics` إلى الأمر `docker run`. على Kaggle أو في عنقود Kubernetes يفرض إمكانات محددة للمشغّل، استخدم حزمة تسريع NVIDIA ‏(CUDA) عند توفرها.

مع [ملف التشغيل](#start-file) لا تحتاج إلى أي من ذلك: فهو يكتشف بطاقة NVIDIA تعمل في Docker ويضيف `compose.release.gpu.yaml` (الصورة
`<version>-gpu-nvidia`، وجميع وحدات GPU، وبرنامج تشغيل Vulkan). ويحتفظ بوحدات تخزين البيانات والنماذج الخاصة بـ `compose.release.yaml`،
فيحافظ التبديل بين المعالج المركزي وGPU على كل شيء (أما `compose.gpu.yaml` فيبني من الكود البرمجي المصدري وله وحدات تخزين خاصة به).

تحقّق من الصورة المنشورة قبل استخدامها (اختياري):

```bash
gh attestation verify oci://ghcr.io/context-index/contextindex:<version> --repo context-index/ContextIndex
cosign verify ghcr.io/context-index/contextindex@sha256:<digest> \
  --certificate-identity-regexp '^https://github.com/context-index/ContextIndex/' \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
```

## SQLite: `compose.release.yaml` {#sqlite-composereleaseyaml}

### 1. ملف `.env` {#1-the-env-file}

أنشئ `.env` بجوار ملفات Compose. لا تودعه في Git أبدًا.

```bash title=".env"
CONTEXTINDEX_IMAGE=ghcr.io/context-index/contextindex
CONTEXTINDEX_VERSION=<version>
# CONTEXTINDEX_PORT=5184
```

### 2. ربط المصادر {#2-mount-your-sources}

عدّل `volumes` في خدمة `contextindex` واربط كل مجلد تريد فهرسته **للقراءة فقط** ضمن `/sources`:

```yaml
    volumes:
      - contextindex-data:/data
      - contextindex-models:/data/models
      - /home/me/src/shop:/sources/shop:ro
      - /home/me/docs:/sources/docs:ro
```

بعد ذلك، سجّل **المسارات داخل الحاوية** (`/sources/shop`) في ContextIndex، وليس مسارات المضيف.

### 3. التشغيل {#3-start}

```bash
docker compose -f compose.release.yaml up -d
docker compose -f compose.release.yaml logs contextindex        # the one-time setup token
```

افتح **http://127.0.0.1:5184**. تصل الطلبات إلى الحاوية عبر ربط المنافذ في Docker، لذلك لا تُعدّ محلية أبدًا:
يطلب إعداد التشغيل الأول رمز الإعداد، كما يحدث في كل إعداد تشغيل أول. انسخه من اللافتة المؤطّرة أو من سطر السجل
`ContextIndex has no users yet. First-run setup token: XXXXX-XXXXX-XXXXX-XXXXX (valid until …)`. ويظل صالحًا 30 دقيقة. وللحصول على
رمز جديد: اختر <span class="ci-ui" data-key="SetupTokenRequest">طلب رمز جديد</span> في صفحة الإعداد، أو استخدم
`docker compose -f compose.release.yaml exec contextindex contextindex setup-token --new` (يتوقف الرمز السابق عن العمل). راجع
[رمز الإعداد](../getting-started/first-run-setup#the-setup-token).

أو أنشئ حساب المسؤول داخل الحاوية، من دون المتصفح:

```bash
docker compose -f compose.release.yaml exec contextindex contextindex setup-admin admin
```

### 4. تنزيل نموذج التضمين {#4-download-the-embedding-model}

من الواجهة (الذكاء الاصطناعي ← النماذج والتضمينات)، أو:

```bash
docker compose -f compose.release.yaml exec contextindex contextindex models download
```

تُخزَّن النماذج في وحدة تخزين خاصة بها، `contextindex-models`، لذلك تبقى محفوظة عند إعادة تعيين وحدة تخزين البيانات وعند الترقية.

### ما يضبطه ملف الإصدار {#what-the-release-file-sets}

| الإعداد | القيمة | السبب |
|---|---|---|
| `ports` | `127.0.0.1:${CONTEXTINDEX_PORT:-5184}:8080` | النشر على واجهة الاسترجاع المحلية للمضيف فقط. |
| `volumes` | `contextindex-data:/data`، `contextindex-models:/data/models` | تبقى البيانات والنماذج محفوظة. |
| `read_only: true`، `tmpfs: /tmp` | | نظام ملفات الجذر للقراءة فقط؛ تُوجَّه عمليات الكتابة إلى `/data` و`/tmp`. |
| `security_opt: no-new-privileges:true`، `cap_drop: ALL` | | لا تصعيد للصلاحيات، ولا قدرات Linux. |
| `restart: unless-stopped`، `stop_grace_period: 30s` | | إعادة التشغيل بعد التعطّل أو إعادة تشغيل النظام؛ مهلة 30 ثانية للإنهاء السليم. |
| فحص السلامة | `/health`، بفاصل زمني 30 ثانية وفترة بدء 60 ثانية | |

:::danger[المنافذ: لا تنشر على جميع الواجهات عن طريق الخطأ أبدًا]

داخل الحاوية، يستمع الخادم على جميع واجهات الحاوية (وهذا مطلوب لنشر المنافذ). يحدد ربط المنافذ ما يكشفه **المضيف**:
ينشر `docker run -p 8080:8080 …` خدمة ContextIndex على **جميع** واجهات المضيف،
وتتجاوز قواعد جدار الحماية التي يضيفها Docker جدران حماية المضيف مثل `ufw`. اربط دائمًا بواجهة الاسترجاع المحلية (`-p 127.0.0.1:5184:8080`)، كما تفعل ملفات Compose،
وضع وكيلًا عكسيًا يدعم HTTPS أمام الخدمة لاستخدامها ضمن فريق.

:::

## PostgreSQL: `compose.release.postgres.yaml` {#postgresql-composereleasepostgresyaml}

يضيف الملف الإضافي خدمة `postgres` (صورة `pgvector/pgvector` الرسمية، بالإصدار `0.8.7-pg17`، مثبّتة ببصمة المحتوى)، ويوجّه
قاعدة بيانات الإدارة في ContextIndex إليها.

### ملف `.env` {#the-env-file}

```bash title=".env"
CONTEXTINDEX_IMAGE=ghcr.io/context-index/contextindex
CONTEXTINDEX_VERSION=<version>
CONTEXTINDEX_DB_PASSWORD=<random password of the application role>
CONTEXTINDEX_DB_SUPERUSER_PASSWORD=<a different random password of the superuser postgres>
```

ولّد كلمتَي المرور، باستخدام `openssl rand -hex 24` مثلًا. وكلتاهما مطلوبة، إذ يرفض Compose بدء التشغيل دونهما
(`Set CONTEXTINDEX_DB_PASSWORD in .env`، `Set CONTEXTINDEX_DB_SUPERUSER_PASSWORD in .env`).

| المتغير | القيمة الافتراضية | المعنى |
|---|---|---|
| `CONTEXTINDEX_IMAGE` | – (مطلوب) | اسم الصورة، مثل `ghcr.io/context-index/contextindex` |
| `CONTEXTINDEX_VERSION` | – (مطلوب) | إصدار محدد صراحةً، وليس `latest` أبدًا |
| `CONTEXTINDEX_PORT` | `5184` | المنفذ على واجهة الاسترجاع المحلية للمضيف |
| `CONTEXTINDEX_DB_PASSWORD` | – (مطلوب) | كلمة مرور **دور التطبيق** الذي يتصل ContextIndex باستخدامه |
| `CONTEXTINDEX_DB_SUPERUSER_PASSWORD` | – (مطلوب) | كلمة مرور المستخدم الفائق `postgres`، للإدارة فقط (`psql` و`pg_dump`)؛ لا يستخدمها ContextIndex أبدًا |
| `CONTEXTINDEX_DB_USER` | `contextindex` | اسم دور التطبيق |
| `CONTEXTINDEX_DB_RUNTIME_USER`، `CONTEXTINDEX_DB_RUNTIME_PASSWORD` | `contextindex_runtime`، من دون كلمة مرور (ينشئها [ملف التشغيل](#start-file)) | دور اختياري لوقت التشغيل من دون CREATEDB، يُنشأ عند تحديد كلمة المرور (راجع أدناه) |
| `CONTEXTINDEX_PROJECTS_ON_POSTGRES` | `false` (يكتب [ملف التشغيل](#start-file) القيمة `true`) | `true`: عند التشغيل الأول يصبح الخادم المرفق قاعدة البيانات الافتراضية للمشاريع الجديدة |

### التشغيل {#start}

```bash
F="-f compose.release.yaml -f compose.release.postgres.yaml"
docker compose $F up -d
docker compose $F logs contextindex          # the setup token
```

ينتظر ContextIndex حتى يجتاز PostgreSQL فحص السلامة. يعرض إعداد التشغيل الأول خطوة قاعدة البيانات للقراءة فقط:
<span class="ci-msg">تُحدَّد قاعدة البيانات في الإعدادات (appsettings أو متغيرات البيئة): PostgreSQL + pgvector.</span>
(راجع [إعداد التشغيل الأول](../getting-started/first-run-setup#when-the-database-is-set-by-configuration)).

### ما ينشئه برنامج التهيئة النصي {#what-the-init-script-creates}

يعمل `docker/postgres/initdb/10-contextindex.sh` **مرة واحدة** بصلاحيات المستخدم الفائق عندما يهيّئ PostgreSQL وحدة تخزين **فارغة**:

1. دور التطبيق `contextindex` (أو `CONTEXTINDEX_DB_USER`): بصلاحيّتَي `LOGIN CREATEDB`، **من دون** صلاحيات المستخدم الفائق أو `CREATEROLE` أو
   صلاحيات النسخ المتماثل أو `BYPASSRLS`، وبكلمة المرور `CONTEXTINDEX_DB_PASSWORD`؛
2. pgvector في `template1`، بحيث يتوفر في كل قاعدة بيانات مشروع تُنشأ لاحقًا؛
3. قاعدة بيانات الإدارة `contextindex`، يملكها دور التطبيق، مع pgvector؛
4. عند تحديد `CONTEXTINDEX_DB_RUNTIME_PASSWORD`: دور لوقت التشغيل (`contextindex_runtime` أو `CONTEXTINDEX_DB_RUNTIME_USER`)، بصلاحية `LOGIN` فقط.

يرفض البرنامج النصي العمل إذا كان دور التطبيق هو نفسه المستخدم الفائق، أو كانت كلمتا المرور متطابقتين، أو لم يكن أحد الأسماء مؤلفًا من
`a-z` و`0-9` و`_` فقط (بحد أقصى 63 حرفًا، ولا يبدأ برقم). يمكنك أيضًا تقديم كلمات المرور عبر ملفات
(`CONTEXTINDEX_DB_PASSWORD_FILE`، وأسرار Docker). لا يغيّر تعديل المتغيرات لاحقًا أي شيء: لا يعمل البرنامج النصي مجددًا على
وحدة تخزين موجودة.

:::info[وحدات التخزين المنشأة قبل إضافة الدور المخصص]

لا تحتوي وحدات التخزين المنشأة بملفات Compose السابقة على دور للتطبيق: يتصل ContextIndex فيها بصفته المستخدم الفائق `contextindex`.
وتظل تعمل. لنقلها إلى دور منفصل للتطبيق، اتبع
[الترقية ← PostgreSQL في Docker: الانتقال إلى دور مخصص للتطبيق](./upgrading#postgresql-in-docker-switch-to-a-dedicated-application-role).

:::

### قواعد بيانات المشاريع على PostgreSQL {#project-databases-on-postgresql}

في التثبيت الجديد المنشأ بواسطة [ملف التشغيل](#start-file) يكون هذا منجزًا مسبقًا.

يضبط الملف الإضافي قاعدة بيانات **الإدارة** فقط. تحصل المشاريع الجديدة على قواعد بيانات SQLite في `/data` إلى أن تحفظ خادم PostgreSQL
ضمن **الإدارة ← اتصالات قواعد البيانات**:

| الحقل | القيمة |
|---|---|
| <span class="ci-ui" data-key="HostOrIp">اسم المضيف أو عنوان IP</span> | `postgres` (اسم الخدمة في شبكة Compose) |
| <span class="ci-ui" data-key="Port">المنفذ</span> | `5432` |
| <span class="ci-ui" data-key="ProvisioningUser">مستخدم التهيئة</span> | `contextindex` (دور التطبيق) |
| <span class="ci-ui" data-key="Password">كلمة المرور</span> | `CONTEXTINDEX_DB_PASSWORD` |
| <span class="ci-ui" data-key="RuntimeUser">مستخدم وقت التشغيل (موصى به)</span> | `contextindex_runtime` إذا أنشأته، وإلا فاتركه فارغًا |
| <span class="ci-ui" data-key="TlsMode">وضع SSL/TLS</span> | <span class="ci-ui" data-key="TlsDisable">تعطيل (غير مشفّر)</span>: تبقى حركة البيانات داخل شبكة Compose |
| <span class="ci-ui" data-key="MaintenanceDatabase">قاعدة بيانات الصيانة</span> | `postgres` |

اختر <span class="ci-ui" data-key="ObsTestConnection">اختبار الاتصال</span>: ينبغي أن يعرض كل فحص <span class="ci-ui" data-key="CheckVerified">متحقَّق منه</span> (يعرض TLS
<span class="ci-ui" data-key="CheckUnknown">غير معروف – لم يُختبر</span> عند تعطيل TLS). ثم اختر PostgreSQL ليكون الخيار الافتراضي للمشاريع الجديدة في
الصفحة نفسها. راجع [PostgreSQL مع pgvector](./postgresql) و[فشل فحوص اتصال PostgreSQL](../troubleshooting/postgresql-connection).

لا يُنشر منفذ PostgreSQL على المضيف. أدِر الخادم عبر الحاوية:

```bash
docker compose $F exec postgres psql -U postgres -d contextindex
```

## من المصدر: `compose.yaml` {#from-source-composeyaml}

```bash
docker compose up --build -d                                              # SQLite
docker compose -f compose.yaml -f compose.postgres.yaml up --build -d     # PostgreSQL (the same .env variables for the database)
docker compose logs contextindex                                          # the setup token
```

يبني `compose.yaml` الملف `docker/Dockerfile` في الصورة `contextindex:local` وينشرها على `127.0.0.1:5184`. لا يتضمن
خيارات لتعزيز الأمان أو وحدة تخزين منفصلة للنماذج؛ استخدمه للتطوير والاختبارات.

## المصادر وGit {#sources-and-git}

- اربط المصادر **للقراءة فقط** (`:ro`) وسجّل المسارات داخل الحاوية (`/sources/...`).
- يرفض Git المستودعات التي تعود ملكية ملفاتها إلى مستخدم غير مستخدم الحاوية (UID 1654)، ويعرض "dubious ownership". عندئذٍ
  يُقرأ مجلد شجرة العمل في صورة ملفات عادية (من دون فروع أو إيداعات أو مؤشرات للتغييرات غير المودَعة). شغّل الحاوية باستخدام
  UID المالك (`user: "1000:1000"` في الخدمة)، أو أضف، **للمستودعات الموثوقة فقط**،
  `CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES: "true"` إلى قسم `environment` في الخدمة. ولا تضبطه الصورة.
- يحتاج وضع المراقبة إلى أحداث نظام الملفات من المضيف. ولا تُرسلها مجلدات محرك Windows المربوطة في Docker Desktop، لذلك تُفحص
  المجلدات التي يربطها [ملف التشغيل](#start-file) في Windows كل دقيقة في وضع *المراقبة*. وللمجلدات التي تربطها بنفسك في Windows، وفي
  macOS إذا لم تُكتشف التغييرات، استخدم وضع *فاصل زمني*.

## إعدادات التهيئة {#configuration}

تُحدَّد مفاتيح الإعدادات في صورة متغيرات بيئة لخدمة `contextindex`، باستخدام `__` فاصلًا:

```yaml
    environment:
      ContextIndex__DeploymentMode: Local
      ContextIndex__Chat__Allowed: "false"          # example: remove the AI chat
```

يرى CLI داخل الحاوية (`docker compose exec contextindex contextindex …`) المتغيرات نفسها. لاستخدام أسماء مضيف غير
`localhost` و`127.0.0.1` في الوضع المحلي، اضبط `AllowedHosts`. يعمل خادم الفريق في الوضع المركزي خلف وكيل عكسي: راجع
[أوضاع النشر](../administration/deployment-modes).

### دليل المكوّنات الإضافية {#plugin-catalog}

في الصورة الرسمية (`DOTNET_RUNNING_IN_CONTAINER=true`) يأتي عنوان دليل المكوّنات الإضافية الموقَّع من الإعدادات وحدها: عيّن `ContextIndex__Plugins__Catalog__Url` (عبر https). ولا يستطيع المسؤولون هناك تعيين العنوان أو تغييره من واجهة المستخدم أو الواجهة البرمجية أو سطر الأوامر (`409`، رمز المشكلة `plugin-catalog-locked`)؛ ويظل تفعيل الدليل أو تعطيله متاحًا ما لم يحدده `ContextIndex__Plugins__Catalog__Enabled` أيضًا. ولا تُقبل في الحاوية أبدًا عناوين http المحلية المخصصة للتطوير. راجع [المكوّنات الإضافية](../administration/plugins#plugin-catalog-by-configuration).

```yaml
    environment:
      ContextIndex__Plugins__Catalog__Url: https://plugins.example.org/index.json
      ContextIndex__Plugins__Catalog__Enabled: "true"
```

## الترقيات والنسخ الاحتياطية والتحديثات {#upgrades-backups-and-updates}

- **الترقية:** اضبط `CONTEXTINDEX_VERSION` على الإصدار الجديد، ثم نفّذ `pull` و`up -d`. تُنسخ قاعدة بيانات SQLite احتياطيًا وتُرقّى عند بدء التشغيل؛
  أما PostgreSQL فيحتاج أولًا إلى `pg_dump` و`contextindex migrate --confirm-backup`. راجع [الترقية](./upgrading#docker).
- **النسخ الاحتياطي:** يكتب `docker compose -f compose.release.yaml exec contextindex contextindex backup` نسخة احتياطية متحقَّقًا منها في
  `/data/backups`؛ انسخها إلى خارج الحاوية باستخدام `docker compose -f compose.release.yaml cp contextindex:/data/backups ./backups`. راجع
  [النسخ الاحتياطي والاستعادة](./backup-and-restore#docker).
- تعرض **الإدارة ← التحديثات** الإصدارات الجديدة، لكن لا يمكنها تنزيلها داخل الحاوية (إذ تكتشف وجود الحاوية)؛ تتولى أنت دائمًا
  إجراء التحديث باستخدام الأوامر أعلاه. لا يملك ContextIndex وصولًا إلى مقبس Docker.

## استكشاف الأخطاء وإصلاحها {#troubleshooting}

| العَرَض | السبب | الحل |
|---|---|---|
| `Set CONTEXTINDEX_IMAGE in .env (e.g. ghcr.io/<owner>/contextindex)` أو `Set CONTEXTINDEX_VERSION in .env to an explicit release version` | المتغير غير موجود في `.env`. | أضفه؛ يجب أن يكون الملف بجوار ملفات Compose (أو استخدم `--env-file`). |
| <span class="ci-msg" data-key="SetupTokenInvalid">رمز الإعداد غير صالح.</span> | استُبدل الرمز بآخر أحدث، أو أُخطئ في كتابته. | انسخ أحدث رمز من السجل، أو أصدر رمزًا: `docker compose $F exec contextindex contextindex setup-token --new`. |
| <span class="ci-msg" data-key="SetupTokenExpired">انتهت صلاحية رمز الإعداد. اطلب رمزًا جديدًا وأدخله.</span> | مضى على إصدار الرمز أكثر من 30 دقيقة. | اختر <span class="ci-ui" data-key="SetupTokenRequest">طلب رمز جديد</span> في صفحة الإعداد وانسخه من السجل. |
| يفشل اختبار الاتصال في الإعداد عند إدخال `localhost` أو `127.0.0.1` مضيفًا | داخل الحاوية يشير `localhost` إلى حاوية ContextIndex نفسها، لا إلى PostgreSQL. | إذا كان PostgreSQL في مشروع Compose نفسه، فأدخل اسم خدمته `postgres`. وإذا كان PostgreSQL على الجهاز المضيف، فأدخل `host.docker.internal`، وعلى Linux أضف كذلك `extra_hosts: ["host.docker.internal:host-gateway"]` إلى الخدمة `contextindex` (ومع `docker run`: `--add-host=host.docker.internal:host-gateway`). وإذا كان ContextIndex مثبّتًا مباشرة على الجهاز (msi أو pkg أو deb أو rpm أو الأرشيف)، فإن `localhost` هو الصحيح. راجع [إعداد التشغيل الأول ← أي مضيف تُدخل؟](../getting-started/first-run-setup#which-host-docker-and-localhost). |
| `contextindex init: CONTEXTINDEX_DB_PASSWORD must differ from the superuser password` في سجل `postgres` | كلمتا المرور متطابقتان. | اختر كلمتَي مرور مختلفتين، وأزل وحدة التخزين (`docker volume rm <project>_contextindex-postgres`، فقط إذا كانت جديدة وفارغة)، ثم ابدأ مجددًا. |
| يظل ContextIndex ينتظر `postgres` إلى ما لا نهاية | فشل برنامج التهيئة النصي، لذلك لا ينجح فحص السلامة أبدًا. | نفّذ `docker compose $F logs postgres`، وصحّح المتغيرات، ثم أزل وحدة التخزين غير المكتملة التي تتركها التهيئة الفاشلة. |
| يمنع تغيير `CONTEXTINDEX_DB_PASSWORD` اتصال ContextIndex | ضُبطت كلمة مرور الدور مرة واحدة عند التهيئة. | غيّرها في PostgreSQL أيضًا: `ALTER ROLE contextindex PASSWORD '…'` (بصفتك `postgres`)، ثم أعد التشغيل. |
| لا يُفهرَس مجلد مربوط | المجلد غير مربوط، أو مساره داخل الحاوية خاطئ، أو لا يملك UID 1654 إذن القراءة. | افحص `volumes`، وسجّل `/sources/...`، وتحقّق من الأذونات. |
| <span class="ci-msg" data-key="SourcePathHostFolderNotShared">D:\docs مجلد على حاسوبك لا يستطيع ContextIndex في Docker رؤيته. شغّل ملف التشغيل (start-contextindex) مرة أخرى وأضف هذا المجلد أو مجلدًا أعلى منه، أو اربطه في ملف Compose، ثم اختره مرة أخرى.</span> | مجلد حاسوبك غير مربوط في الحاوية. | شغّل [ملف التشغيل](#start-file) مرة أخرى وأضفه (أو مجلدًا أعلى منه)، أو اربطه في ملف Compose. |
| `Not added: … holds this folder with the database passwords (.env)` أو `… is a whole drive` | يرفض ملف التشغيل المحرك الكامل ومجلد نظام التشغيل وأي مجلد يحتوي على مجلد التشغيل. | اختر المجلد الذي يحتوي على مشاريعك. |
| معلومات Git مفقودة لمستودع | فحص الملكية في Git. | راجع [المصادر وGit](#sources-and-git). |
| *400 Bad Request* | فُتح باسم مضيف آخر في الوضع المحلي. | استخدم `http://127.0.0.1:5184` أو اضبط `AllowedHosts`. |

للمزيد: [استكشاف الأخطاء وإصلاحها](../troubleshooting/).

## صفحات ذات صلة {#related-pages}

- [إعداد التشغيل الأول](../getting-started/first-run-setup)
- [PostgreSQL مع pgvector](./postgresql)
- [الترقية](./upgrading)، [النسخ الاحتياطي والاستعادة](./backup-and-restore)، [إزالة التثبيت](./uninstall)

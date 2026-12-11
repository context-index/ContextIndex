---
title: "التثبيت على Linux"
description: "تثبيت ContextIndex من أرشيف الإصدار على Linux x64 أو ARM64: الحزم، والتنزيل والتحقق، وخدمة systemd بمستخدم خاص بها، ووكيل عكسي، وبرامج تشغيل GPU، ودليل البيانات."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

تشرح هذه الصفحة تثبيت أرشيف الإصدار على **Linux x64 أو ARM64**: للاستخدام الشخصي أولًا، ثم بوصفه **خدمة systemd** على خادم.
تستخدم الأوامر أسماء حزم Debian وUbuntu؛ وتتوفر الحزم نفسها في التوزيعات الأخرى بأسماء مشابهة.

## المتطلبات {#requirements}

| الحزمة | مطلوبة من أجل | التثبيت |
|---|---|---|
| ICU | .NET (دائمًا) | متوفرة في جميع التوزيعات تقريبًا (`libicu*`) |
| `libgomp1` | محادثة الذكاء الاصطناعي المحلية (بيئة تشغيل OpenMP التي يستخدمها llama.cpp) | `sudo apt install libgomp1` |
| `git` | الفهرسة المدركة لـ Git (اختيارية، موصى بها) | `sudo apt install git` |
| `libvulkan1` وبرنامج تشغيل GPU | تسريع GPU لمحادثة الذكاء الاصطناعي المحلية، **على x64 فقط** (اختياري) | `sudo apt install libvulkan1 mesa-vulkan-drivers` (AMD وIntel) أو برنامج تشغيل NVIDIA |

أُعدّت الأرشيفات للتوزيعات التي تعتمد على glibc. لا تدعم أرشيفات الإصدار Alpine أو التوزيعات الأخرى التي تعتمد على musl
(استخدم [صورة Docker](./docker) عليها). على ARM64، تعمل محادثة الذكاء الاصطناعي المحلية على CPU فقط.

```bash
sudo apt update
sudo apt install libgomp1 git
```

## حزمة التثبيت (موصى بها للخدمة) {#installer-package}

تثبّت الحزمتان **deb** (Debian وUbuntu) و**rpm** (Fedora وRHEL والتوزيعات المتوافقة) برنامج ContextIndex بوصفه خدمة systemd في خطوة واحدة.
وهما الخيار المناسب لجهاز يقدّم ContextIndex بصورة دائمة. تصف الخطوات من 1 إلى 3 أدناه الأرشيف.

| الحزمة | التوزيعات | البنى |
|---|---|---|
| `contextindex-0.9.0-beta.4-linux-x64.deb`، `contextindex-0.9.0-beta.4-linux-arm64.deb` | Debian 12 وUbuntu (مُختبَرتان) والتوزيعات المتوافقة | x86-64 وARM64 |
| `contextindex-0.9.0-beta.4-linux-x64.rpm`، `contextindex-0.9.0-beta.4-linux-arm64.rpm` | Fedora وAlmaLinux 9 (مُختبَرتان) وRHEL 9 والتوزيعات المتوافقة | x86-64 وARM64 |

تحتاج الحزم إلى systemd وتعلن مكتباتها تبعيات (يثبّتها مدير الحزم)؛ أما مكتبات وحدة معالجة الرسومات فهي موصى بها
فقط. **قيد:** على `linux-arm64` تحتاج دردشة الذكاء الاصطناعي المحلية إلى glibc 2.38 (مكتبات llama.cpp)؛ ومع glibc أقدم، كما في
Debian 12 أو RHEL 9 ومشتقاته، لا تُحمَّل نماذج الدردشة المحلية فقط، ويعمل كل ما عداها.

1. نزّل حزمة توزيعتك وبنيتك و`SHA256SUMS.txt` من صفحة GitHub Releases الخاصة بالمشروع، وتحقق
   من الملف ([التحقق من التنزيل](./verify-download)):

   ```bash
   sha256sum -c SHA256SUMS.txt --ignore-missing
   ```

2. ثبّتها بمدير الحزم. على Debian وUbuntu:

   ```bash
   sudo apt install ./contextindex-0.9.0-beta.4-linux-x64.deb      # linux-arm64.deb on ARM64
   ```

   وعلى Fedora وRHEL والتوزيعات المتوافقة:

   ```bash
   sudo dnf install ./contextindex-0.9.0-beta.4-linux-x64.rpm      # linux-arm64.rpm on ARM64
   ```

3. تحقق من الخدمة واقرأ من السجل (journal) رمز الإعداد الذي يُستخدم مرة واحدة لتثبيت جديد:

   ```bash
   contextindex service status
   sudo journalctl -u contextindex -f
   ```

4. افتح **http://127.0.0.1:5184** وأكمل [الإعداد عند التشغيل الأول](../getting-started/first-run-setup).

| ماذا | أين |
|---|---|
| البرنامج | `/opt/contextindex` (محتويات الأرشيف) |
| واجهة سطر الأوامر | `/usr/bin/contextindex` |
| الخدمة | `contextindex.service`، يشغّلها مستخدم النظام `contextindex`، وينشئها ويشغّلها الأمر `contextindex service install`؛ وتبدأ عند الإقلاع |
| دليل البيانات | `/var/lib/contextindex` (الوضع `0700`) وليس `~/.local/share/contextindex` |
| السجل ورمز الإعداد | `journalctl -u contextindex` |

إذا لم يكن systemd قيد التشغيل (مثلًا عند بناء صورة حاوية) فإن الحزمة تثبّت الملفات فقط وتطبع كيفية تشغيل
مضيف الويب أو تنفيذ `sudo contextindex service install` لاحقًا. وحدة الخدمة وتحصينها والوصول إلى وحدة معالجة الرسومات هي نفسها الموضّحة في
[التثبيت بوصفه خادمًا](#3-install-as-a-server-systemd-system-service) وفي
[التشغيل بوصفه خدمة](../administration/running-as-a-service.md#linux-systemd).

**الترقية:** ثبّت حزمة الإصدار الجديد بالأمر نفسه؛ تُستبدل الملفات وتُعاد تشغيل الخدمة (الخدمة
التي أوقفتَها أو عطّلتَها تبقى كذلك على Debian وUbuntu). تشرح [الترقية](./upgrading#installer-packages) الخطوات.

**الإزالة:**

```bash
sudo apt remove contextindex      # Debian, Ubuntu
sudo dnf remove contextindex      # Fedora, RHEL and compatible
```

يوقف هذا الخدمة والبرنامج ويزيلهما. يبقى مستخدم النظام `contextindex` ودليل البيانات `/var/lib/contextindex`
محفوظين دائمًا، حتى مع `apt purge`: احذفهما بنفسك إذا لم تعد بحاجة إليهما ([إلغاء التثبيت](./uninstall)).

## 1. التنزيل والتحقق {#1-download-and-verify}

نزّل `contextindex-<version>-linux-x64.tar.gz` (أو `linux-arm64`) و`SHA256SUMS.txt` من صفحة إصدارات المشروع على GitHub، ثم:

```bash
sha256sum -c SHA256SUMS.txt --ignore-missing
# contextindex-<version>-linux-x64.tar.gz: OK
gh attestation verify contextindex-<version>-linux-x64.tar.gz --repo context-index/ContextIndex   # optional: build provenance
```

موصى به: تحقّق من توقيع `SHA256SUMS.txt` باستخدام cosign ([التحقق من تنزيل](./verify-download#signature)).

## 2. التثبيت للاستخدام الشخصي {#2-install-for-your-own-use}

```bash
mkdir -p ~/.local/opt
tar -xzf contextindex-<version>-linux-x64.tar.gz -C ~/.local/opt
~/.local/opt/contextindex-<version>-linux-x64/web/ContextIndex.Web
```

يعرض السجل دليل البيانات والعنوان:

```text
info: ContextIndex.Startup[0]
      ContextIndex data directory: /home/<you>/.local/share/contextindex; database: Sqlite (default); deployment mode: Local
info: Microsoft.Hosting.Lifetime[14]
      Now listening on: http://127.0.0.1:5184
```

افتح **http://127.0.0.1:5184** وأكمل [إعداد التشغيل الأول](../getting-started/first-run-setup). يؤدي الضغط على <kbd>Ctrl</kbd>+<kbd>C</kbd>
إلى إيقاف ContextIndex.

أضف CLI إلى `PATH` ليستخدمه وكلاء البرمجة وتشغّله من الطرفية:

```bash
ln -sf ~/.local/opt/contextindex-<version>-linux-x64/cli/contextindex ~/.local/bin/contextindex
contextindex info
```

لإتاحة الأمر لجميع الحسابات، أو عندما لا يكون `~/.local/bin` ضمن `PATH` أو تظهر الرسالة *command not found*، راجع
[تثبيت CLI](../cli/install.md#linux).

### البدء عند تسجيل الدخول (خدمة مستخدم systemd) {#start-at-sign-in-systemd-user-service}

```ini title="~/.config/systemd/user/contextindex.service"
[Unit]
Description=ContextIndex (personal)

[Service]
ExecStart=%h/.local/opt/contextindex-<version>-linux-x64/web/ContextIndex.Web
WorkingDirectory=%h/.local/opt/contextindex-<version>-linux-x64/web
Restart=on-failure
TimeoutStopSec=30

[Install]
WantedBy=default.target
```

```bash
systemctl --user daemon-reload
systemctl --user enable --now contextindex
journalctl --user -u contextindex -f        # the log
```

تعمل خدمة المستخدم ضمن حسابك وتستخدم دليل بياناتك (`~/.local/share/contextindex`)، وتتوقف عند تسجيل الخروج، ما لم
تُفعّل استمرار تشغيل الخدمات بعد تسجيل الخروج (`loginctl enable-linger $USER`).

## 3. التثبيت على خادم (خدمة نظام systemd) {#3-install-as-a-server-systemd-system-service}

يتكامل مضيف الويب مع systemd (`Type=notify`: يُبلغ عن الجاهزية والإيقاف، ويسجّل في سجل النظام مع تحديد الأولويات).
يُعدّ الأمر [`contextindex service install`](../cli/service.md) الخدمة انطلاقًا من نموذج الوحدة ذي الحماية المعززة الموجود في الأرشيف
(`contrib/systemd/contextindex.service`). يفصل هذا التنظيم بين البرنامج والبيانات والإعدادات:

| المسار | المحتوى |
|---|---|
| `/opt/contextindex/contextindex-<version>-linux-x64/` | البرنامج، بمجلد مستقل لكل إصدار |
| `/opt/contextindex/current` | رابط رمزي إلى الإصدار المستخدم |
| `/var/lib/contextindex/` | دليل البيانات، يملكه مستخدم الخدمة (بالأذونات `0700`) |
| `/etc/systemd/system/contextindex.service` | الوحدة |
| `/etc/contextindex/contextindex.env` | اختياري: إعدادات تتضمن أسرارًا (متغيرات بيئة)، لا يقرؤها إلا root |

```bash
# the program
sudo mkdir -p /opt/contextindex
sudo tar -xzf contextindex-<version>-linux-x64.tar.gz -C /opt/contextindex
sudo ln -sfn /opt/contextindex/contextindex-<version>-linux-x64 /opt/contextindex/current

# the service: user, GPU group, data directory, unit, enable and start
sudo /opt/contextindex/current/cli/contextindex service install --web /opt/contextindex/current/web/ContextIndex.Web
contextindex service status
sudo journalctl -u contextindex -f
```

ينشئ `service install` مستخدم النظام `contextindex` (بلا صدفة لتسجيل الدخول)، ويضيفه إلى المجموعة `render` للوصول إلى GPU، وينشئ
`/var/lib/contextindex`، ويكتب الوحدة بهذه المسارات، وينفّذ `systemctl enable --now`. عند تشغيله دون `sudo`، يكتب الوحدة في
المجلد الحالي ويطبع الأوامر المطلوب تنفيذها. تضبط الوحدة دليل البيانات صراحةً
(`Environment=ContextIndex__DataDirectory=/var/lib/contextindex`)، وتعيد تشغيل المضيف بعد فشله، وتعزز حمايته
(`ProtectSystem=strict` و`ProtectHome=read-only` ودون قدرات Linux (capabilities)، و…) دون حجب GPU. للاطلاع على كل ما يتعلق بالوحدة وتعزيز حمايتها
والوصول إلى GPU والتحديثات، راجع [التشغيل بوصفه خدمة](../administration/running-as-a-service.md#linux-systemd).

:::warning[للخدمة دليل بيانات خاص بها]

تستخدم الخدمة `/var/lib/contextindex`، ولا تستخدم دليل حسابك `~/.local/share/contextindex`، لذا يكون تشغيلها الأول **تثبيتًا
جديدًا** له إعداد تشغيل أول خاص به. لتشغيل تثبيت أنشأته سابقًا، راجع
[تثبيت موجود](../administration/running-as-a-service.md#existing-installation).

:::

أضف الإعدادات الأخرى إلى الوحدة بصيغة أسطر `Environment=` (`sudo systemctl edit contextindex`)، وضع الأسرار في ملف بيئة
لا يقرؤه إلا root:

```bash
sudo install -d -m 0700 /etc/contextindex
sudo install -m 0600 /dev/null /etc/contextindex/contextindex.env
sudoedit /etc/contextindex/contextindex.env      # NAME=value lines, for example the PostgreSQL connection string
sudo systemctl edit contextindex                 # add: [Service] EnvironmentFile=/etc/contextindex/contextindex.env
sudo systemctl restart contextindex
```

تستمع الخدمة على `127.0.0.1:5184`؛ وللوصول إليها من حاسوب آخر، استخدم نفق SSH (`ssh -L 5184:127.0.0.1:5184 server`) وافتح
`http://127.0.0.1:5184` في المتصفح. يوجد رمز الإعداد اللازم لإعداد التشغيل الأول في سجل النظام
(`sudo journalctl -u contextindex | grep 'setup token'`)؛ ولإنشاء رمز جديد:
`sudo -u contextindex /opt/contextindex/current/cli/contextindex setup-token --new --data /var/lib/contextindex`. يمكنك بدلًا من ذلك
إنشاء حساب المسؤول دون متصفح:

```bash
sudo -u contextindex env CONTEXTINDEX_ADMIN_PASSWORD='<password>' \
  /opt/contextindex/current/cli/contextindex --data /var/lib/contextindex setup-admin admin
```

:::warning[شغّل CLI باسم مستخدم الخدمة]

يجب أن يستخدم CLI دليل البيانات وقاعدة البيانات وحلقة المفاتيح نفسها التي تستخدمها الخدمة. وهو يقرأ **متغيرات
البيئة فقط** (و`--data`)، ولا يقرأ `appsettings.json` أو الوحدة. شغّله باسم مستخدم الخدمة مع تحديد دليل بيانات الخدمة (ومتغيرات
`contextindex.env` إذا كنت تستخدم هذا الملف)، مثلًا:
`sudo -u contextindex /opt/contextindex/current/cli/contextindex --data /var/lib/contextindex info`.

:::

### حماية حلقة المفاتيح {#protect-the-key-ring}

على Linux، تُخزّن حلقة المفاتيح في `<data>/keys` **دون تشفير** ما لم تزوّد ContextIndex بشهادة. وتُستخدم لتشفير كلمات مرور قواعد البيانات المحفوظة،
واتصال PostgreSQL في `database.json`، ومفاتيح OAuth، وملفات تعريف الارتباط لتسجيل الدخول. يضبط ContextIndex أذونات
دليل البيانات و`keys/` على `0700`. على الخادم، أضف شهادة PFX:

```bash
ContextIndex__DataProtection__CertificatePath=/etc/contextindex/dataprotection.pfx
ContextIndex__DataProtection__CertificatePassword=<password>
```

احتفظ بالشهادة مع النسخ الاحتياطية: فمن دونها، لا يمكن قراءة حلقة مفاتيح مستعادة.

### خادم للفريق: الوضع المركزي خلف وكيل عكسي {#a-team-server-central-mode-behind-a-reverse-proxy}

للاستخدام ضمن فريق، يعمل ContextIndex في **الوضع المركزي** خلف وكيل عكسي يتولى إنهاء اتصالات HTTPS. أضف إلى `contextindex.env` (أو بصيغة
أسطر `Environment=` في الوحدة):

```bash
ContextIndex__DeploymentMode=Central
ContextIndex__PublicBaseUrl=https://contextindex.example.org
ContextIndex__AllowedSourceRoots__0=/srv/sources
ContextIndex__TrustedProxies__0=127.0.0.1
ContextIndex__AllowInsecureHttp=true          # only because the proxy talks plain HTTP to ContextIndex on the same machine
AllowedHosts=contextindex.example.org
ASPNETCORE_URLS=http://127.0.0.1:5184
```

- يفهرس **الوضع المركزي** المجلدات الواقعة ضمن `AllowedSourceRoots` فقط، ويرفض جميع المسارات المحلية إلى أن تُضبط المجلدات الجذرية. ضع
  المستودعات فيها، مع إتاحة قراءتها للمستخدم `contextindex`.
- يجب أن يمرّر **الوكيل** اتصالات WebSocket (تحتفظ واجهة الويب باتصال مباشر مستمر). مثال على nginx:

```nginx
server {
    listen 443 ssl;
    server_name contextindex.example.org;
    # ssl_certificate ... ; ssl_certificate_key ... ;

    location / {
        proxy_pass http://127.0.0.1:5184;
        proxy_http_version 1.1;
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto $scheme;
        proxy_set_header Upgrade $http_upgrade;
        proxy_set_header Connection "upgrade";
        proxy_read_timeout 300s;
    }
}
```

ثم اختر PostgreSQL ([PostgreSQL مع pgvector](./postgresql))، واضبط تسجيل الدخول الموحّد وأذونات المشاريع. تجد تفاصيل
الوضع المركزي في [أوضاع النشر](../administration/deployment-modes) و[تعزيز الأمان](../administration/security-hardening).

## مستودعات Git التي يملكها مستخدمون آخرون {#git-repositories-of-other-users}

يرفض Git العمل في مستودع يملكه مستخدم آخر في نظام التشغيل (*dubious ownership*). عندما يفهرس مستخدم الخدمة
مستودعات لا يملكها، لا تعمل الفهرسة المدركة لـ Git عليها: حينها يُقرأ مجلد شجرة العمل بوصفه ملفات عادية (دون فرع
أو إيداع أو مؤشرات على التغييرات غير المودَعة)، وتفشل فهرسة المجلد الذي يستخدم وضع Git المسمى <span class="ci-ui" data-key="GitModeRef">فرع / وسم / إيداع</span>. يمكنك
جعل مستخدم الخدمة يملك المستودعات (أو يستنسخها)، أو ضبط
`CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES=true` للخدمة **للمستودعات الموثوقة فقط** (ويُعطَّل حينها فحص الملكية في Git لـ ContextIndex).

## تسريع GPU {#gpu-acceleration}

يستخدم NVIDIA Container Toolkit الإعداد `compute,utility` افتراضيًا. لذا قد يعرض الأمر `nvidia-smi` البطاقة حتى عند غياب مشغّل Vulkan الخاص ببطاقات NVIDIA وملف تعريفه (ICD). تحتاج المحادثة المحلية والتضمينات عبر WebGPU إلى هذا المشغّل. عند إنشاء الحاوية، أضف `--gpus all -e NVIDIA_DRIVER_CAPABILITIES=compute,utility,graphics` إلى الأمر `docker run`. على Kaggle أو في عنقود Kubernetes يفرض إمكانات محددة للمشغّل، استخدم حزمة تسريع NVIDIA ‏(CUDA) عند توفرها.

على **Linux x64**، يمكن لمحادثة الذكاء الاصطناعي المحلية استخدام وحدات GPU من NVIDIA وAMD وIntel عبر Vulkan:

```bash
sudo apt install libvulkan1 mesa-vulkan-drivers vulkan-tools   # AMD and Intel (Mesa)
# NVIDIA: install the proprietary driver of your distribution (it includes its Vulkan driver), plus libvulkan1
vulkaninfo --summary                                            # lists the devices Vulkan sees
```

يلزم وجود GPU يدعم Vulkan 1.2 أو أحدث؛ ولا تُستخدم عارضات الرسومات البرمجية مثل llvmpipe. تحتاج خدمة النظام إلى الوصول إلى
عُقد أجهزة GPU: لذا يجب أن يكون مستخدم الخدمة عضوًا في المجموعة التي تملكها، وهي عادةً `render` (وفي الأنظمة الأقدم: `video`)؛ ويضيفه `service install` إليها.
لا تستخدم الوحدة الإعدادات التي من شأنها حجب GPU (`PrivateDevices=` و`ProtectClock=` و`DevicePolicy=`)، راجع
[الوصول إلى GPU](../administration/running-as-a-service.md#gpu-access). على ARM64،
تعمل المحادثة على CPU. راجع [لا تُستخدم GPU](../troubleshooting/gpu-not-used).

## الملفات والمجلدات {#files-and-folders}

| المسار | المحتوى |
|---|---|
| المكان الذي استخرجت فيه الأرشيف | البرنامج |
| `~/.local/share/contextindex` (أو `$XDG_DATA_HOME/contextindex` أو `ContextIndex__DataDirectory`) | [دليل البيانات](../administration/data-directory) |
| سجل النظام (`journalctl`) أو الطرفية | السجل: يكتبه ContextIndex إلى وحدة التحكم فقط |

## استكشاف الأخطاء وإصلاحها {#troubleshooting}

| العَرَض | السبب | الحل |
|---|---|---|
| `Couldn't find a valid ICU package installed on the system.` | ICU غير موجودة. | ثبّت حزمة ICU في توزيعتك (`libicu*`). |
| يتعذر على محادثة الذكاء الاصطناعي تحميل نموذج: *the native llama.cpp runtime could not be loaded on this platform* | `libgomp1` غير موجودة. | نفّذ `sudo apt install libgomp1`، ثم أعد تشغيل ContextIndex. |
| *address already in use* | المنفذ 5184 مشغول. | أوقف العملية الأخرى أو اضبط `ASPNETCORE_URLS=http://127.0.0.1:<port>`. |
| يتعذر على مستخدم الخدمة قراءة مجلد مصدر | أذونات الملفات. | امنح المستخدم `contextindex` إذن القراءة (والتنفيذ على المجلدات)، أو أضفه إلى المجموعة المالكة. |
| لا يستجيب وضع المراقبة للتغييرات في المستودعات الكبيرة | بُلغت حدود inotify في النواة. تعرض صفحة المشروع تحذيرًا، ويتلقى المسؤولون الإشعار `indexing.watch_failed`، وتذكر الرسالة `fs.inotify.max_user_watches` و`fs.inotify.max_user_instances`. | ارفع الحدّين (`sysctl`، راجع [توقف وضع المراقبة](../troubleshooting/indexing-problems#watch-failed))، أو استخدم وضع *فاصل زمني*. |
| تبدأ الخدمة بتثبيت فارغ | تستخدم دليل بياناتها الخاص، `/var/lib/contextindex`، ولا تستخدم دليل بيانات حسابك. | راجع [تثبيت موجود](../administration/running-as-a-service.md#existing-installation). |
| يجب على الجميع تسجيل الدخول مجددًا بعد الاستعادة أو النقل | حلقة المفاتيح مفقودة أو استُبدلت. | استعد `keys/` مع قواعد البيانات (والشهادة إذا كنت تستخدم واحدة). |

للمزيد: [استكشاف الأخطاء وإصلاحها](../troubleshooting/).

## صفحات ذات صلة {#related-pages}

- [Docker وDocker Compose](./docker)
- [الترقية](./upgrading)، [النسخ الاحتياطي والاستعادة](./backup-and-restore)، [إزالة التثبيت](./uninstall)
- [أوضاع النشر](../administration/deployment-modes)

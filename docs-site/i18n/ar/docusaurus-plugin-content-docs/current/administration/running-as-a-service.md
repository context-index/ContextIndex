---
title: التشغيل بوصفه خدمة
description: "شغّل مضيف الويب في ContextIndex بوصفه خدمة Windows أو خدمة systemd أو خدمة launchd خلفية: سلوك المضيف تحت إدارة مدير خدمات، ودليل بيانات الخدمة، ووحدة systemd مع إعدادات تعزيز الأمان والوصول إلى GPU، والتحديثات، واستخدام CLI إلى جانب الخدمة."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

يعمل مضيف الويب مباشرةً بوصفه **خدمة Windows** و**خدمة systemd** و**خدمة launchd خلفية** (macOS). ويكتشف المضيف خدمات Windows وsystemd، أما عند تشغيله من وحدة تحكم أو في Docker أو من launchd أو من الاختبارات، فيحتفظ بسلوكه المعتاد في وحدة التحكم، وهو ما يحتاج إليه launchd أيضًا (انظر أدناه).

| المنصة | طريقة التسجيل | النموذج في أرشيف الإصدار |
|---|---|---|
| Windows | [`contextindex service install`](../cli/service.md) في طرفية بصلاحيات المسؤول | – |
| Linux (systemd) | [`contextindex service install`](../cli/service.md) بصلاحيات root، أو تثبيت نموذج الوحدة يدويًا | `contrib/systemd/contextindex.service` |
| macOS (launchd) | [`contextindex service install`](../cli/service.md) بصلاحيات root (`sudo`)، أو تثبيت النموذج يدويًا | `contrib/launchd/local.contextindex.plist` |
| Docker | الحاوية هي الخدمة: [Docker](../installation/docker.md) | – |

## تحت إدارة مدير خدمات {#under-a-service-manager}

- **خدمة Windows** (اسم الخدمة `ContextIndex`): يُبلّغ المضيف مدير التحكم بالخدمات ببدء التشغيل والإيقاف. ومجلد جذر المحتوى هو المجلد الذي يحتوي على `ContextIndex.Web.exe` (وملف `appsettings.json` والملفات الثابتة الخاصة به)، وليس دليل عمل الخدمة `C:\Windows\System32`. وتُرسَل التحذيرات والأخطاء أيضًا إلى سجل الأحداث (*سجلات Windows ← التطبيق*، والمصدر `ContextIndex` الذي يسجّله `service install`)، بما فيها رمز الإعداد الذي يُستخدم مرة واحدة للتثبيت الجديد ([أدناه](#the-setup-token-of-a-new-service)).
- **systemd** (`Type=notify`): يُبلّغ المضيف بأنه جاهز بمجرد أن يبدأ خدمة الطلبات، لذا ينتظر الأمران `systemctl start` و`systemctl enable --now` حتى يصبح جاهزًا، ويُرسل `STOPPING` عند إيقاف تشغيله. وتُرسَل سجلاته إلى journal بمستويات الأولوية الصحيحة (يعرض `journalctl -u contextindex -p warning` التحذيرات والأخطاء فقط).
- **launchd**: يحتفظ المضيف بدورة حياته المعتادة في وحدة التحكم. ويوقفه launchd باستخدام `SIGTERM` (بسلاسة، ضمن `ExitTimeOut` البالغة 45 ثانية)، وتُرسَل مخرجاته إلى ملف السجل المحدد في قائمة الخصائص، أما إعادة التشغيل التي يطلبها إعداد التشغيل الأول فتجري داخل العملية نفسها.
- **الإيقاف** (`sc.exe stop` أو `systemctl stop` أو `launchctl bootout` أو إيقاف تشغيل النظام) سلس، فتنتهي تشغيلات الفهرسة الجارية بالحالة *منقطع*، وتبقى التشغيلات المنتظرة في قائمة الانتظار حتى بدء التشغيل التالي، ضمن مهلة إيقاف تشغيل المضيف البالغة 30 ثانية (وتترك قيمة `TimeoutStopSec=45` في الوحدة وقتًا كافيًا لذلك). وقد يُنهي Windows الخدمة قبل ذلك عند إيقاف تشغيله، فتُوسَم التشغيلات التي كانت لا تزال جارية بالحالة *منقطع* عند بدء التشغيل التالي.
- **إعادة التشغيل التي يطلبها إعداد التشغيل الأول** (بعد اختيارك قاعدة البيانات) تُنهي العملية برمز الخروج `75`، ويبدأ مدير الخدمات تشغيلها مجددًا: على Windows عبر إجراءات الاسترداد مع *إجراءات الفشل في حالات الفشل غير الناتجة عن تعطل* (`sc.exe failureflag ContextIndex 1`)، وتحت systemd عبر `Restart=on-failure`. ويضبط `service install` ونموذج الوحدة هذين الإعدادين. أما الخدمة التي أُعدّت دونهما فتبقى متوقفة بعد تلك الخطوة، فابدأ تشغيلها مجددًا.

## رمز الإعداد لخدمة جديدة {#the-setup-token-of-a-new-service}

يطلب التثبيت الجديد **رمز إعداد** يُستخدم مرة واحدة في صفحة الإعداد، حتى عند فتحها في متصفح على الجهاز نفسه ([إعداد التشغيل الأول](../getting-started/first-run-setup#the-setup-token)). وليس للخدمة وحدة تحكم يمكنك الاطلاع عليها، لذا اقرأ الرمز من سجلها:

| مدير الخدمات | مكان الرمز |
|---|---|
| خدمة Windows | عارض الأحداث ← *سجلات Windows ← التطبيق*، والمصدر `ContextIndex` (تحذير: `ContextIndex has no users yet. First-run setup token: …`) |
| systemd | `journalctl -u contextindex` |
| launchd | `sudo tail -f /Library/Logs/ContextIndex/contextindex.log` (الملف الذي تحدده قائمة الخصائص في `StandardOutPath`) |
| Docker | `docker logs <container>` أو `docker compose logs contextindex` |

يبقى الرمز صالحًا لمدة 30 دقيقة. وللحصول على رمز جديد، اختر <span class="ci-ui" data-key="SetupTokenRequest">طلب رمز جديد</span> في صفحة الإعداد (يظهر الرمز في السجل)، أو أصدِر رمزًا على الخادم **باستخدام حساب الخدمة**، مع دليل بيانات الخدمة، كي يُصدَر للتثبيت الصحيح:

```bash
sudo -u contextindex /opt/contextindex/current/cli/contextindex setup-token --new --data /var/lib/contextindex   # Linux
sudo -u _contextindex /opt/contextindex/current/cli/contextindex setup-token --new --data "/Library/Application Support/ContextIndex"   # macOS
docker compose exec contextindex contextindex setup-token --new                                                  # Docker
```

على Windows، شغّل `contextindex setup-token --new` مع ضبط `ContextIndex__DataDirectory` على دليل بيانات الخدمة، باستخدام حساب يُسمح له بقراءته، أو أنشئ المسؤول دون المتصفح: `contextindex setup-admin <user>` (يطبع رموز استرداد المسؤول مرة واحدة). التفاصيل: [استرداد كلمة المرور ← رمز الإعداد](./password-recovery#the-setup-token).

## دليل بيانات الخدمة {#data-directory-of-a-service}

عند عدم ضبطه صراحةً، يكون [دليل البيانات](./data-directory.md) مجلدًا تابعًا **للحساب** الذي تعمل العملية باسمه:
`%LOCALAPPDATA%\ContextIndex` (Windows) أو `~/.local/share/contextindex` (Linux) أو `~/Library/Application Support/ContextIndex` (macOS).
تعمل الخدمة باسم حساب آخر (Windows: *LocalService*؛ Linux: مستخدم النظام `contextindex`؛ macOS: مستخدم النظام `_contextindex`)، لذا سيكون دليلها الافتراضي مجلدًا مختلفًا (`C:\Windows\ServiceProfiles\LocalService\AppData\Local\ContextIndex` أو المجلد الرئيسي لمستخدم النظام)، وفيه **تثبيت جديد وفارغ**، لا المشاريع والمستخدمون والإعدادات التي أنشأتها تفاعليًا. لذلك:

- يضبط `service install` ونموذج systemd ونموذج launchd دليل البيانات دائمًا بصورة صريحة (`ContextIndex__DataDirectory`): `%ProgramData%\ContextIndex` على Windows، و`/var/lib/contextindex` على Linux، و`/Library/Application Support/ContextIndex` على macOS (يختار `--data <dir>` دليلًا آخر).
- يوضّح `service install` ما إذا كان ذلك الدليل يحتوي بالفعل على تثبيت، ويوضّح أن الخدمة **لن** تستخدم تثبيتك إذا لم يحتوِ على تثبيت بينما يحتوي دليل البيانات الافتراضي لحسابك على واحد.
- تسجّل الخدمة التي تعمل دون دليل بيانات مضبوط تحذيرًا عند كل بدء تشغيل (في سجل الأحداث أو journal). ويذكر التحذير الدليل الذي تستخدمه، ويوضّح ما إذا أُنشئ فيه تثبيت جديد وفارغ.

### تثبيت موجود {#existing-installation}

لمواصلة إتاحة التثبيت الذي أنشأته تفاعليًا، شغّل الخدمة إما باستخدام حسابك ودليل بياناتك، أو انقل التثبيت إلى دليل بيانات الخدمة.

**حسابك:**

- **Windows:** شغّل `contextindex service install --data "$env:LOCALAPPDATA\ContextIndex" --no-start` (في PowerShell بصلاحيات المسؤول)، ثم عيّن حسابك في علامة التبويب *تسجيل الدخول* الخاصة بالخدمة في `services.msc` (يمنح هذا أيضًا حق *تسجيل الدخول كخدمة*) وابدأ تشغيلها. ولا تبدأ تشغيلها قبل ذلك، فلا يستطيع قراءة حلقة مفاتيح ذلك المجلد إلا حسابك.
- **Linux:** شغّل `sudo contextindex service install --user <you> --data /home/<you>/.local/share/contextindex --web …`. تُبقي الوحدة ذلك المجلد قابلًا للكتابة رغم `ProtectHome=read-only`.
- **macOS:** شغّل `sudo contextindex service install --user <you> --data "/Users/<you>/Library/Application Support/ContextIndex" --web …`، فتعمل الخدمة الخلفية عندئذٍ باسمك، حتى دون تسجيل دخول. أو استخدم وكيل launchd، الذي يعمل باسمك أثناء تسجيل دخولك ([أدناه](#launch-agent)).

**نقل التثبيت:** أوقف المضيف الذي شغّلته تفاعليًا وانسخ دليل البيانات بالكامل إلى دليل بيانات الخدمة. على Linux:

```bash
sudo cp -a ~/.local/share/contextindex/. /var/lib/contextindex/ && sudo chown -R contextindex: /var/lib/contextindex
```

على macOS:

```bash
sudo cp -a ~/Library/Application\ Support/ContextIndex/. "/Library/Application Support/ContextIndex/" && sudo chown -R _contextindex:_contextindex "/Library/Application Support/ContextIndex"
```

على Windows، تُشفَّر حلقة المفاتيح (`keys\`) باستخدام DPAPI للحساب الذي أنشأها، لذا يسجّل المستخدمون الدخول مجددًا بعد نسخها إلى حساب آخر، ويجب إدخال كلمات المرور المحفوظة لموصّلات قواعد البيانات مجددًا. وعند استخدام شهادة Data Protection (`ContextIndex__DataProtection__CertificatePath`)، تنتقل حلقة المفاتيح مع المجلد على جميع المنصات.

### استخدام CLI إلى جانب الخدمة {#the-cli-next-to-a-service}

تحتاج أوامر CLI التي تعمل على تثبيت الخدمة إلى دليل بياناتها: `contextindex --data <service data directory> …`. على Linux وmacOS، شغّلها باسم مستخدم الخدمة، كي تكون الملفات الجديدة مملوكة له:

```bash
sudo -u contextindex /opt/contextindex/current/cli/contextindex --data /var/lib/contextindex info                                # Linux
sudo -u _contextindex /opt/contextindex/current/cli/contextindex --data "/Library/Application Support/ContextIndex" info      # macOS
```

على Windows، تنتمي حلقة المفاتيح إلى حساب الخدمة، فاستخدم واجهة الويب لكل ما يتضمن أسرارًا مخزّنة. راجع [مرجع CLI](../cli/index.md#the-data-directory).

## خدمة Windows {#windows-service}

في طرفية **بصلاحيات المسؤول** (*تشغيل كمسؤول*، وإلا يتوقف الأمر ويوضّح السبب)، وبعد استخراج أرشيف الإصدار إلى مجلد متاح على مستوى الجهاز (لا يستطيع حساب الخدمة قراءة المجلدات الموجودة داخل ملفات تعريف المستخدمين):

```powershell
& "C:\Program Files\ContextIndex\contextindex-1.2.3-win-x64\cli\contextindex.exe" service install
contextindex service status       # state, start type, account, executable, data directory, Event Log source (exit code 0 = running)
contextindex service uninstall    # stops it (gracefully) and removes it; the data directory is kept
```

يستخدم `service install` الملف `web\ContextIndex.Web.exe` المجاور للمجلد `cli\` (استخدم `--web <path>` لتحديد ملف آخر)، وينفّذ ما يلي:

1. ينشئ دليل البيانات (`--data`، والافتراضي `C:\ProgramData\ContextIndex`) مع منح الوصول لحساب SYSTEM والمسؤولين وحساب الخدمة فقط (يحتفظ الدليل الموجود بأذوناته ويُضاف حساب الخدمة)؛
2. يسجّل الخدمة باستخدام `sc.exe create`: بدء التشغيل *تلقائي (بدء مؤجل)*، والحساب `NT AUTHORITY\LocalService` (`--account
   NetworkService` أو `LocalSystem`؛ ويمكن تعيين حساب مستخدم لاحقًا في `services.msc`، ضمن علامة التبويب *تسجيل الدخول*)، وإجراءات الاسترداد: إعادة التشغيل بعد 5 ثوانٍ، ثم 30 ثانية، ثم كل 60 ثانية (`sc.exe failure ContextIndex reset= 86400 actions= restart/5000/restart/30000/restart/60000`،
   `sc.exe failureflag ContextIndex 1`)؛
3. يضبط متغير بيئة الخدمة `ContextIndex__DataDirectory=<data directory>` (قيمة السجل `Environment` الخاصة بالخدمة)؛
4. يسجّل مصدر سجل الأحداث `ContextIndex` ويبدأ تشغيل الخدمة.

وتُضاف الإعدادات الأخرى إلى قيمة `Environment` نفسها (إدخال `NAME=value` واحد في كل سطر، مثل `ASPNETCORE_URLS=http://127.0.0.1:5200`) أو إلى `web\appsettings.json`.

- **موارد الشبكة المشتركة.** يقرأ *LocalService* موارد الشبكة دون مصادقة، وتحتاج مجلدات المصادر الموجودة على مورد شبكة مشترك إلى `--account NetworkService` (حساب الكمبيوتر) أو حساب مستخدم.
- **مجلدات المصادر المحلية** التي لا يستطيع جميع المستخدمين قراءتها تحتاج إلى منح حساب الخدمة إذن القراءة:
  `icacls C:\repos /grant "NT AUTHORITY\LocalService:(OI)(CI)RX"`.
- **التحديث:** استخرج الإصدار الجديد إلى مجلد خاص به، ثم

  ```powershell
  sc.exe stop ContextIndex
  sc.exe config ContextIndex binPath= "\"C:\Program Files\ContextIndex\contextindex-1.2.4-win-x64\web\ContextIndex.Web.exe\""
  sc.exe start ContextIndex
  ```

## Linux (systemd) {#linux-systemd}

استخرج كل إصدار إلى مجلد خاص به واجعل `/opt/contextindex/current` يشير إلى الإصدار المستخدم، ثم نفّذ ما يلي بصلاحيات root:

```bash
sudo ln -sfn /opt/contextindex/contextindex-1.2.3-linux-x64 /opt/contextindex/current
sudo /opt/contextindex/current/cli/contextindex service install --web /opt/contextindex/current/web/ContextIndex.Web
contextindex service status                 # or: systemctl status contextindex
journalctl -u contextindex -f               # the log, with the one-time setup token of a new installation
sudo -u contextindex /opt/contextindex/current/cli/contextindex setup-token --new --data /var/lib/contextindex   # a new setup token
sudo /opt/contextindex/current/cli/contextindex service uninstall
```

ينشئ `service install` مستخدم النظام `contextindex` إذا لم يكن موجودًا (`--user` لتحديد مستخدم آخر؛ باستخدام `useradd --system` ودون صدفة تسجيل دخول)، ويضيفه إلى مجموعة `render` (للوصول إلى GPU، انظر أدناه؛ أو `video` على الأنظمة التي لا تحتوي على `render`)، وينشئ دليل البيانات (`--data`، والافتراضي `/var/lib/contextindex`، بالنمط `0700`)، ويكتب `/etc/systemd/system/contextindex.service` انطلاقًا من نموذج الوحدة مع مسارات هذا التثبيت، ويشغّل `systemctl daemon-reload` و`systemctl enable --now contextindex.service`. ودون صلاحيات root يكتب الوحدة في المجلد الحالي ويطبع هذه الأوامر لتشغيلها باستخدام `sudo`. ومرّر `--web` مع رابط `current` كما هو موضّح أعلاه، وإلا تشير الوحدة إلى مجلد الإصدار الذي يعمل منه CLI.

**التحديث:** استخرج الإصدار الجديد، وغيّر وجهة الرابط، ثم شغّل `sudo systemctl restart contextindex`.

### الوحدة {#the-unit}

يمكنك أيضًا تثبيت `contrib/systemd/contextindex.service` يدويًا، وتسرد تعليقاته الأوامر اللازمة. وإعداداته الرئيسية هي:

| الإعداد | السبب |
|---|---|
| `Type=notify` | يُبلّغ المضيف بالجاهزية وإيقاف التشغيل. |
| `User=contextindex`, `Group=contextindex` | مستخدم نظام مخصّص دون صدفة تسجيل دخول. |
| `WorkingDirectory=/opt/contextindex/current/web`, `ExecStart=/opt/contextindex/current/web/ContextIndex.Web` | مضيف الويب للإصدار المستخدم. |
| `Environment=ContextIndex__DataDirectory=/var/lib/contextindex` | يُضبط دائمًا بصورة صريحة (انظر [أعلاه](#data-directory-of-a-service)). |
| `StateDirectory=contextindex`, `StateDirectoryMode=0700` | ينشئ systemd دليل البيانات لمستخدم الخدمة. |
| `CacheDirectory=contextindex`, `Environment=XDG_CACHE_HOME=/var/cache/contextindex` | ذاكرات التخزين المؤقت للمكتبات الأصلية، مثل ذاكرة التخزين المؤقت لمظلّلات Vulkan الخاصة بمحادثة الذكاء الاصطناعي. |
| `Restart=on-failure`, `RestartSec=5` | يعيد التشغيل بعد التعطل وبعد طلب إعادة التشغيل من إعداد التشغيل الأول. |
| `TimeoutStopSec=45` | يتيح وقتًا كافيًا لإيقاف التشغيل السلس الذي يستغرق حتى 30 ثانية. |

**تعزيز الأمان:** `NoNewPrivileges`، و`ProtectSystem=strict` مع ضبط `ReadWritePaths=` على دليل البيانات، و`ProtectHome=read-only`،
و`PrivateTmp`، و`UMask=0077`، ودون قدرات (`CapabilityBoundingSet=`)، و`ProtectKernelTunables`، و`ProtectKernelModules`،
و`ProtectKernelLogs`، و`ProtectControlGroups`، و`ProtectHostname`، و`RestrictNamespaces`، و`RestrictRealtime`، و`RestrictSUIDSGID`،
و`LockPersonality`، و`RestrictAddressFamilies=AF_UNIX AF_INET AF_INET6 AF_NETLINK`. ويمنحه `systemd-analyze security contextindex` التقييم 3.8، أي *OK* (جيد).

تُضاف الإعدادات الأخرى إلى أسطر `Environment=`، أما الأسرار، مثل سلسلة اتصال PostgreSQL، فتوضع في `EnvironmentFile=` لا يستطيع قراءته إلا root (تحتوي الوحدة على السطر المعطّل بتعليق `EnvironmentFile=-/etc/contextindex/contextindex.env`). وبعد أي تغيير:
`sudo systemctl daemon-reload && sudo systemctl restart contextindex`.

- **مجلدات المصادر** يجب أن يستطيع مستخدم الخدمة قراءتها، فاستخدم `/srv/...` مع أذونات مناسبة، أو امنحه حق الوصول (`setfacl -R -m u:contextindex:rX /srv/repos`). وتبقى المجلدات الرئيسية للقراءة فقط بالنسبة إليه، وغالبًا ما تكون خاصة (النمط `0750`).
- **المنفذ والوضع:** `Environment=ASPNETCORE_URLS=http://127.0.0.1:5200`، و`Environment=ContextIndex__DeploymentMode=Central`، … (راجع [أوضاع النشر](./deployment-modes.mdx)).
- **PostgreSQL على الجهاز نفسه:** أضف `After=postgresql.service` إلى القسم `[Unit]`.

### الوصول إلى GPU {#gpu-access}

تشغّل محادثة الذكاء الاصطناعي النماذج المحلية على GPU عبر Vulkan ([لا تُستخدم GPU](../troubleshooting/gpu-not-used.mdx)). وتتعمّد الوحدة **عدم** استخدام `PrivateDevices=` أو `ProtectClock=` (تطبّقه إصدارات systemd الأقدم باستخدام قائمة بالأجهزة المسموح بها) أو `DevicePolicy=`، إذ ستحجب هذه الإعدادات `/dev/dri` و`/dev/nvidia*`، كما لا تستخدم `MemoryDenyWriteExecute=` (يحتاج مترجم JIT في .NET إلى تعطيله).

- يحتاج مستخدم الخدمة إلى الانضمام إلى المجموعة المالكة لعُقد التصيير: عادةً `render`، وعلى الأنظمة الأقدم `video` (`ls -l /dev/dri`؛ ثم `sudo usermod -aG render contextindex`، أو `SupplementaryGroups=render` في الوحدة إذا كانت المجموعة موجودة). ويتولى `service install` ذلك.
- يستخدم برنامج تشغيل NVIDIA الاحتكاري `/dev/nvidia*`، الذي يكون عادةً متاحًا لكل مستخدم.
- إذا فرضت قيودًا على الأجهزة رغم ذلك (`DevicePolicy=closed`)، فاسمح بالوصول إلى GPU صراحةً:

  ```ini
  DeviceAllow=char-drm rw
  DeviceAllow=/dev/nvidiactl rw
  DeviceAllow=/dev/nvidia0 rw
  DeviceAllow=/dev/nvidia-uvm rw
  ```

## macOS (launchd) {#macos-launchd}

استخرج كل إصدار إلى مجلد خاص به واجعل `/opt/contextindex/current` يشير إلى الإصدار المستخدم، ثم:

```bash
sudo ln -sfn /opt/contextindex/contextindex-1.2.3-osx-arm64 /opt/contextindex/current
sudo /opt/contextindex/current/cli/contextindex service install --web /opt/contextindex/current/web/ContextIndex.Web
contextindex service status                                   # or: launchctl print system/local.contextindex
sudo tail -f /Library/Logs/ContextIndex/contextindex.log      # the log, with the one-time setup token of a new installation
sudo /opt/contextindex/current/cli/contextindex service uninstall
```

يحتاج `service install` إلى صلاحيات root (ودونها يتوقف ويوضّح السبب). وينشئ مستخدم النظام المخفي `_contextindex` باستخدام `dscl` إذا لم يكن موجودًا (`--user` لتحديد مستخدم آخر؛ مع مجموعة بالاسم نفسه، ودون صدفة تسجيل دخول، ودون كلمة مرور)، وينشئ دليل البيانات (`--data`، والافتراضي `/Library/Application Support/ContextIndex`، بالنمط `0700`) وملف السجل `/Library/Logs/ContextIndex/contextindex.log` (لا يقرؤه إلا مستخدم الخدمة، ويقع في مجلد يملكه root)، ويكتب `/Library/LaunchDaemons/local.contextindex.plist` انطلاقًا من النموذج مع مسارات هذا التثبيت، ويشغّل `launchctl enable` و`launchctl bootstrap system …`. وتبدأ الخدمة الخلفية مع بدء تشغيل الكمبيوتر، دون تسجيل دخول. ومرّر `--web` مع رابط `current` كما هو موضّح أعلاه، وإلا تشير قائمة الخصائص إلى مجلد الإصدار الذي يعمل منه CLI.

**التحديث:** استخرج الإصدار الجديد، وغيّر وجهة الرابط، ثم شغّل `sudo launchctl kickstart -k system/local.contextindex`.

### قائمة الخصائص {#the-property-list}

يمكنك أيضًا تثبيت `contrib/launchd/local.contextindex.plist` يدويًا، وتسرد تعليقاته الأوامر اللازمة (يجب أن يكون المستخدم موجودًا). ومفاتيحه الرئيسية هي:

| المفتاح | السبب |
|---|---|
| `Label` `local.contextindex` | اسم الخدمة الخلفية لدى `launchctl` (يغيّره `--name` إلى `local.<name>`). |
| `ProgramArguments`, `WorkingDirectory` | مضيف الويب للإصدار المستخدم (`/opt/contextindex/current/web`). |
| `UserName`, `GroupName` `_contextindex` | مستخدم نظام مخفي دون صدفة تسجيل دخول. |
| `EnvironmentVariables`: `ContextIndex__DataDirectory` | يُضبط دائمًا بصورة صريحة (انظر [أعلاه](#data-directory-of-a-service)). |
| `EnvironmentVariables`: `PATH` | لا يتضمن `PATH` الخاص بـ launchd مجلدات Homebrew، أما هذا فيعثر على Git المثبّت باستخدام Homebrew. |
| `Umask` `63` (`0077`) | لا يستطيع قراءة الملفات الجديدة إلا مستخدم الخدمة. |
| `RunAtLoad`, `KeepAlive` مع `SuccessfulExit` `false` | يبدأ مع بدء تشغيل الكمبيوتر، ويعيد التشغيل بعد التعطل أو الخروج برمز غير صفري (بما في ذلك رمز الخروج `75` بعد تحديث من داخل التطبيق)، لا بعد الإيقاف العادي. |
| `ExitTimeOut` `45` | يتيح وقتًا كافيًا لإيقاف التشغيل السلس الذي يستغرق حتى 30 ثانية. |
| `StandardOutPath`, `StandardErrorPath` | ملف السجل. |

تُضاف الإعدادات الأخرى إلى `EnvironmentVariables` (مثل `ASPNETCORE_URLS`). وبعد أي تغيير:
`sudo launchctl bootout system/local.contextindex`، ثم `sudo launchctl bootstrap system /Library/LaunchDaemons/local.contextindex.plist`.

- **مجلدات المصادر** يجب أن يستطيع مستخدم الخدمة قراءتها (مثلًا `sudo chmod -R +a "_contextindex allow read,list,search,readattr,file_inherit,directory_inherit" /path/to/repos`). ويحمي macOS أيضًا مجلدات سطح المكتب والمستندات والتنزيلات وiCloud Drive ووحدات التخزين الخارجية، فلا تستطيع الخدمة الخلفية قراءتها دون منح `ContextIndex.Web` إذن *الوصول الكامل إلى القرص* (*إعدادات النظام ← الخصوصية والأمن*). لذا احتفظ بالمستودعات التي تفهرسها الخدمة الخلفية في مكان آخر، مثل `/Users/Shared` أو `/opt`.
- **GPU:** تستخدم محادثة الذكاء الاصطناعي Metal على Apple Silicon، ولا حاجة إلى الانضمام إلى أي مجموعة.

### وكيل launchd {#launch-agent}

لتشغيل ContextIndex باسم مستخدمك **أنت** أثناء تسجيل دخولك (بدليل بياناتك ومستودعاتك، ودون مستخدم منفصل)، اكتب وكيل launchd بدلًا من ذلك: [التشغيل عند تسجيل الدخول (launchd)](../installation/macos.md#4-start-at-login-launchd). ولا يدير `contextindex service` إلا الخدمة الخلفية.

## بدلًا من خدمة: رمز منطقة الإشعارات (Windows) {#tray-icon}

لا يمكن لخدمة Windows إظهار رمز: فهي تعمل في جلسة دون سطح مكتب. على حاسوب يعمل عليه شخص، يكون [`contextindex tray`](../cli/reference.mdx#tray) هو البديل: يعمل مضيف الويب كعملية عادية للمستخدم المسجَّل دخوله، ويبدأ عند تسجيل الدخول، ويُوقَف ويُشغَّل من رمزه في منطقة الإشعارات ([طريقة الإعداد](../installation/windows.md#5-start-automatically-at-sign-in)). لا يعمل إلا ما دمت مسجِّلًا دخولك، ويستخدم دليل بياناتك الخاص. للخادم الذي لا توجد فيه جلسة سطح مكتب، ثبّت الخدمة.

## صفحات ذات صلة {#related-pages}

- [contextindex service](../cli/service.md): الأمر وخياراته ومخرجاته ورموز الخروج.
- [دليل البيانات](./data-directory.md) و[أوضاع النشر](./deployment-modes.mdx).
- التثبيت على [Windows](../installation/windows.md) و[Linux](../installation/linux.md) و[macOS](../installation/macos.md).
- [الترقية](../installation/upgrading.md).

---
title: "حزم وكيل العميل لنظامَي macOS وLinux"
description: "ثبّت وكيل العميل باستخدام حزمة macOS أو حزم Debian وRPM، وشغّله في الخلفية لجميع المستخدمين، ووزّعه عبر نظام MDM (Jamf Pro أو Intune) أو عبر أداة لإدارة أجهزة المؤسسة (Ansible)."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

إلى جانب الأرشيفات الموضحة في صفحة [وكيل العميل](./client-agent)، يتضمن كل إصدار حزم تثبيت لوكيل العميل على macOS وLinux.
تثبّت هذه الحزم الوكيل لجميع مستخدمي الحاسوب، وتشغّله في الخلفية ضمن جلسة كل مستخدم، وتقرأ **إعدادات الحاسوب** التي يضبطها فريق
تقنية المعلومات مرة واحدة لجميع المستخدمين. ومع ذلك يظل كل مستخدم يربط الحاسوب بحسابه؛ ولا يستطيع أي شيء تثبّته الحزمة قراءة
مجلدات مستخدم آخر.

| المنصة | الحزمة | ما تثبّته |
|---|---|---|
| macOS (Apple silicon؛ ولمعالجات Intel: `osx-x64`) | `contextindex-agent-<version>-osx-arm64.pkg`، و`…-osx-x64.pkg` | `/usr/local/contextindex-agent/`، والأمر `/usr/local/bin/contextindex-agent`، وعنصر LaunchAgent ‏`/Library/LaunchAgents/local.contextindex.agent.plist` |
| Debian وUbuntu (x64 وARM64) | `contextindex-agent-<version>-linux-x64.deb`، و`…-linux-arm64.deb` | `/usr/bin/contextindex-agent`، ووحدة المستخدم في systemd ‏`contextindex-agent.service`، و`/etc/contextindex-agent/agent.json` |
| Fedora وRHEL وAlmaLinux وRocky Linux (x64 وARM64) | `contextindex-agent-<version>-linux-x64.rpm`، و`…-linux-arm64.rpm` | ما تثبّته حزمة Debian نفسه |

تحقّق أولًا من الملف المنزَّل باستخدام ملف `SHA256SUMS.txt` في الإصدار ([التحقق من التنزيل](./verify-download)). ويتطلب تثبيت الحزم
صلاحيات المسؤول؛ أما الوكيل نفسه فيعمل دائمًا بحساب المستخدم المسجَّل دخوله، ولا يعمل أبدًا بحساب root.

## macOS {#macos}

على جهاز Mac بمعالج Intel، استخدم `contextindex-agent-<version>-osx-x64.pkg`؛ وتبقى بقية الخطوات كما هي.

```bash
sudo installer -pkg contextindex-agent-<version>-osx-arm64.pkg -target /
contextindex-agent --version
```

الحزمة غير موقَّعة بمعرّف Apple Developer ID، والملف التنفيذي موقَّع توقيعًا مخصصًا. ويثبّتها `sudo installer` ونظام MDM دون أي
سؤال، وكذلك عند تنزيلها عبر `curl`. أما الحزمة التي تُنزَّل عبر المتصفح وتُفتح في Finder فيحظرها Gatekeeper في المرة الأولى: افتحها
بالنقر بزر الماوس الأيمن ثم اختيار **فتح**، أو أزل علامة الحجر أولًا باستخدام
`xattr -d com.apple.quarantine contextindex-agent-<version>-osx-arm64.pkg` ([macOS Gatekeeper](./verify-download#macos-gatekeeper)).

بعد التثبيت يعمل الوكيل في جلسة كل مستخدم (يبدأ عند تسجيل الدخول، وفورًا للمستخدمين المسجَّل دخولهم أثناء التثبيت). وإلى أن يربط
المستخدم الحاسوب، ينتظر الوكيل التسجيل. ثم يشغّل كل مستخدم مرة واحدة:

```bash
contextindex-agent enroll https://contextindex.example.org     # يطلب إدخال رمز التسجيل المأخوذ من لوحة المعلومات
contextindex-agent add ~/src/my-app
```

**ملف إعدادات بجوار الحزمة.** إذا وُجد ملف باسم `contextindex-agent.json` في المجلد نفسه الذي توجد فيه الحزمة، فإن التثبيت ينقل
إعداداته إلى إعدادات الحاسوب. ويستخدم هذا الملف تنسيق `agent.json` (راجع [الإعدادات](#settings))؛ ويربط الحقل الاختياري
`enrollmentCode` الحاسوب للمستخدم المسجَّل دخوله أمام الشاشة أثناء التثبيت، ولا يُكتب أبدًا في أي ملف. يعمل الرمز مرة واحدة وللحساب
الذي أُنشئ له فقط، لذا استخدمه لحاسوب واحد، ولا تضعه أبدًا في ملف توزّعه على عدة أشخاص:

```json
{ "server": "https://contextindex.example.org", "enrollmentCode": "XXXX-XXXX-XXXX" }
```

**إلغاء التثبيت.** إذا كان ينبغي أن يختفي الجهاز من الخادم أيضًا، فشغّل أولًا `contextindex-agent logout` بحساب كل مستخدم (أو ألغِ
الجهاز لاحقًا في لوحة المعلومات)، ثم:

```bash
sudo /usr/local/contextindex-agent/uninstall.sh                                  # يحتفظ بإعدادات الحاسوب
sudo /usr/local/contextindex-agent/uninstall.sh --remove-machine-configuration   # يحذفها أيضًا
```

لا يحذف سكربت إلغاء التثبيت بيانات أي مستخدم أبدًا: يبقى التسجيل والحالة والسجلات في المجلد الرئيسي لكل مستخدم (المسارات مذكورة
في [وكيل العميل](./client-agent#settings)).

## Debian وUbuntu {#debian}

```bash
sudo apt install ./contextindex-agent-<version>-linux-x64.deb
contextindex-agent --version
```

## Fedora وRHEL والتوزيعات المتوافقة {#rpm}

```bash
sudo dnf install ./contextindex-agent-<version>-linux-x64.rpm
contextindex-agent --version
```

### ما تفعله حزم Linux {#linux-background}

- تُفعَّل وحدة المستخدم في systemd ‏`contextindex-agent.service` (في `/usr/lib/systemd/user`) **لجميع المستخدمين** عند التثبيت
  الأول (`systemctl --global enable`). وتبدأ عند تسجيل الدخول التالي لكل مستخدم، وفورًا للمستخدمين المسجَّل دخولهم أثناء التثبيت.
  وتعمل بصلاحيات المستخدم، وتكتب سجلها في journal وفي `~/.local/state/contextindex-agent/logs`.
- لمنع الوكيل من البدء لجميع المستخدمين، شغّل `sudo systemctl --global disable contextindex-agent.service`؛ وتحافظ الترقيات على هذا
  القرار. ويستطيع مستخدم بمفرده إيقافه باستخدام `systemctl --user disable --now contextindex-agent.service`.
- لا يزامن الوكيل أثناء تسجيل خروج المستخدم إلا عند تفعيل خاصية lingering ‏(`sudo loginctl enable-linger <user>`).
- `/etc/contextindex-agent/agent.json` ملف إعدادات تابع للحزمة: لا تستبدل الترقيات تغييراتك أبدًا.
- تعيد الترقيات تشغيل الوكلاء العاملين بالملف التنفيذي الجديد. وتؤدي إزالة الحزمة (`apt remove`، `dnf remove`) إلى إيقافهم وإزالة
  الملف التنفيذي والوحدة؛ ويحذف `apt purge` أيضًا `/etc/contextindex-agent`. ولا تمسّ أي خطوة من خطوات الحزمة بيانات المستخدمين.

## الأيقونة على Linux وmacOS {#tray-icon}

تضيف الحزم مدخل التشغيل التلقائي XDG وهو `/etc/xdg/autostart/contextindex-agent-tray.desktop`، فتظهر
[أيقونة شريط النظام](./client-agent#tray-icon) عند تسجيل الدخول التالي إلى سطح المكتب؛ ويكتب `autostart install` المدخل نفسه للملف
التنفيذي المثبَّت. يوقفها المستخدم بملف بالاسم نفسه في `~/.config/autostart/` يحتوي على `Hidden=true`. تحتاج الأيقونة إلى GTK 3
و`libayatana-appindicator3` (أو `libappindicator3`)؛ ولا يعرضها GNOME إلا مع امتداد AppIndicator. ومن دونها، وعلى الخوادم، يعمل
الوكيل كما كان، ويوضّح `contextindex-agent tray` سبب عدم ظهور الأيقونة. وعلى macOS يعرض التشغيل الخلفي للوكيل الأيقونة في شريط
القوائم.

## إعدادات لجميع المستخدمين {#settings}

تحتوي إعدادات الحاسوب على الإعدادات التي يقررها فريق تقنية المعلومات لجميع المستخدمين، وتنسيقها هو تنسيق `agent.json`:

```json
{
  "server": "https://contextindex.example.org",
  "proxy": "http://proxy.example.org:8080",
  "tls": { "extraRootCertificate": "/etc/ssl/certs/company-root-ca.pem" },
  "extraExcludePatterns": ["*.log", "tmp/"],
  "locked": true
}
```

| الإعداد | المعنى |
|---|---|
| `server` | عنوان الخادم الذي يستخدمه `enroll` عندما لا يحدد المستخدم عنوانًا. |
| `deviceName` | اسم الجهاز المعروض في لوحة المعلومات (الافتراضي: اسم الحاسوب). |
| `proxy` | خادم وكيل محدد صراحةً بدلًا من الخادم الوكيل للنظام. |
| `tls.extraRootCertificate` | شهادة جذر موثوقة إضافةً إلى شهادات النظام (لخادم وكيل يفحص TLS، أو لجهة إصدار شهادات خاصة). |
| `extraExcludePatterns` | أنماط تُستثنى إضافةً إلى قواعد الخادم (لا يمكن للوكيل إلا أن يكون أكثر تشددًا من الخادم). |
| `debounceSeconds`، و`rescanMinutes`، و`heartbeatMinutes` | توقيت المزامنة في الخلفية. |
| `locked` | `true`: تتقدم هذه الإعدادات على إعدادات المستخدمين أنفسهم وعلى متغيرات البيئة وخيارات سطر الأوامر. |

الملف هو `/Library/Application Support/ContextIndex Agent/agent.json` على macOS و`/etc/contextindex-agent/agent.json` على Linux.
ويستطيع كل مستخدم قراءته، لذا يجب ألا يحتوي على أسرار (لا رموز تسجيل ولا كلمات مرور للخادم الوكيل). اكتبه باستخدام أداة النشر
لديك، أو باستخدام `sudo contextindex-agent configure --scope machine --server https://contextindex.example.org`.
ويعرض `contextindex-agent configure` لكل مستخدم القيمة السارية ومصدرها.

## النشر عبر نظام MDM ‏(macOS) {#mdm}

1. **الحزمة.** ارفع `contextindex-agent-<version>-osx-arm64.pkg` إلى نظام MDM لديك بوصفها حزمة تثبيت: في Jamf Pro حزمةً ضمن سياسة
   (policy)، وفي Microsoft Intune تطبيقَ macOS ‏(PKG)، وفي Kandji أو Mosyle تطبيقًا مخصصًا. ولا يحظر Gatekeeper عمليات التثبيت عبر
   نظام MDM.
2. **الإعدادات.** انشر ملف تعريف تكوين (configuration profile) لنطاق التفضيلات `com.contextindex.agent`. ويتضمن المستودع مثالًا:
   [`contrib/mdm/com.contextindex.agent.mobileconfig`](https://github.com/context-index/ContextIndex/blob/main/contrib/mdm/com.contextindex.agent.mobileconfig)
   (اضبط فيه عنوان خادمك، وقيمًا جديدة لـ `PayloadUUID` باستخدام `uuidgen`). وفي Jamf Pro يمكنك بدلًا من ذلك رفع الإعدادات وحدها ضمن
   **Application & Custom Settings**، وفي Intune بوصفها **Preference file** للنطاق `com.contextindex.agent`. والمفاتيح هي نفسها
   الواردة في الجدول أعلاه. وتُفرض الإعدادات القادمة من ملف التعريف: فهي تتقدم على كل مصدر آخر، كما تفعل إعدادات الحاسوب المقفلة.
3. **التسجيل.** يربط كل مستخدم الحاسوب مرة واحدة باستخدام `contextindex-agent enroll` ورمز من لوحة المعلومات
   (<span class="ci-ui" data-key="NavClientAgent">وكيل العميل</span>)؛ ويأتي عنوان الخادم من ملف التعريف. ورمز التسجيل خاص بمستخدم
   واحد ويعمل مرة واحدة، لذا لا تضعه أبدًا في ملف تعريف أو في ملف إعدادات مشترك.

**أذونات الخصوصية.** يحمي macOS المجلدات الموجودة في «سطح المكتب» و«المستندات» و«التنزيلات»: فقد يحتاج الوكيل إلى إذن المستخدم،
ولأنه موقَّع توقيعًا مخصصًا، لا يستطيع ملف تعريف الخصوصية (PPPC) منحه هذا الإذن مسبقًا، وقد يطلب macOS الإذن مجددًا بعد التحديث.
لذا يُنصح بإبقاء المجلدات المتزامنة في مكان آخر، مثل `~/src` أو `~/Projects`.

## النشر عبر أداة لإدارة أجهزة المؤسسة (Linux) {#fleet}

ثبّت الحزمة من مستودعك الخاص أو من مجلد مشترك على الشبكة، واكتب إعدادات الحاسوب، واترك التسجيل لكل مستخدم. مثال باستخدام
Ansible:

```yaml
- name: وكيل العميل في ContextIndex
  hosts: workstations
  become: true
  tasks:
    - name: الحزمة (Debian وUbuntu؛ استخدم ansible.builtin.dnf لحزمة RPM)
      ansible.builtin.apt:
        deb: "https://files.example.org/contextindex/contextindex-agent-{{ version }}-linux-x64.deb"
    - name: إعدادات الحاسوب لجميع المستخدمين
      ansible.builtin.copy:
        dest: /etc/contextindex-agent/agent.json
        mode: "0644"
        content: |
          { "server": "https://contextindex.example.org", "locked": true }
```

وتؤدي Puppet أو Salt أو Chef المهمة نفسها: مورد الحزمة، ثم الملف `/etc/contextindex-agent/agent.json`. وفي صور النظام المبنية دون
تشغيل systemd تُفعَّل الوحدة أيضًا، وتبدأ عند أول تسجيل دخول.

## استكشاف الأخطاء وإصلاحها {#troubleshooting}

| العَرَض | ما العمل |
|---|---|
| macOS: *تعذّر فتح "contextindex-agent-….pkg"* | افتح الحزمة بالنقر بزر الماوس الأيمن ثم اختيار **فتح**، أو أزل علامة الحجر باستخدام `xattr` (راجع [macOS](#macos)). |
| macOS: لم يُعتمد ملف الإعدادات | يجب أن يكون اسمه `contextindex-agent.json` تمامًا وأن يوجد بجوار الحزمة. ويذكر سجل المثبّت السبب: `grep contextindex-agent /var/log/install.log`. |
| لا يعمل الوكيل في الخلفية | macOS: `launchctl print gui/$(id -u)/local.contextindex.agent`. Linux: `systemctl --user status contextindex-agent.service` و`systemctl --global is-enabled contextindex-agent.service`. |
| لا أثر لإعداد ما | يعرض `contextindex-agent configure` كل قيمة مع مصدرها: تتقدم إعدادات الحاسوب المقفلة أو ملف تعريف MDM على إعدادات المستخدم نفسه. |
| لا يزال الجهاز مدرجًا بعد إلغاء التثبيت | تبقى عملية التسجيل محفوظة على الخادم بعد إزالة الحزمة. ألغِ الجهاز في لوحة المعلومات، أو شغّل `contextindex-agent logout` قبل إلغاء التثبيت. |

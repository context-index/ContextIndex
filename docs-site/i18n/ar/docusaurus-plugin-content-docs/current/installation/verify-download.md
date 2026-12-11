---
title: "التحقق من التنزيل"
description: "تحقّق من أن ملف ContextIndex المنزَّل هو بالضبط الملف الذي أنشأه مسار إصدار المشروع: المجموع الاختباري SHA-256، والتوقيع بلا مفتاح لملف SHA256SUMS.txt، وبيانات منشأ البناء، وتوقيع صورة Docker، وتحذيرات SmartScreen وGatekeeper."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

يتضمن كل إصدار من ContextIndex على [GitHub](https://github.com/context-index/ContextIndex/releases) ما تحتاج إليه للتحقق من أن
الملف هو بالضبط ما أنشأه مسار إصدار المشروع:

| الملف / الفحص | ما يثبته |
|---|---|
| `SHA256SUMS.txt` | المجموع الاختباري SHA-256 لكل ملف في الإصدار (الأرشيفات، وحزم التثبيت `.msi` و`.pkg` و`.deb` و`.rpm`، وحزم `.nupkg`، وقوائم مكونات البرمجيات SBOM). |
| `SHA256SUMS.txt.sigstore.json` | توقيع [Sigstore](https://www.sigstore.dev/) بلا مفتاح لملف `SHA256SUMS.txt`، أنشأه مسار إصدار `context-index/ContextIndex`. |
| `SHA256SUMS.txt.sig` | توقيع المالك نفسه على `SHA256SUMS.txt` بمفتاح توقيع الإصدارات الخاص بالمشروع، ويُضاف دون اتصال بعد نشر الإصدار. لا يملك مسار الإصدار هذا المفتاح أبدًا. |
| بيانات منشأ البناء (`gh attestation verify`) | المستودع وسير العمل والإيداع التي أُنشئ منها كل ملف. |
| توقيع صورة الحاوية (`cosign verify`) | أن مسار الإصدار نفسه دفع الصورة `ghcr.io/context-index/contextindex` ووقّعها، بحسب بصمتها. |

برامج ContextIndex **غير موقَّعة بشهادة مدفوعة لتوقيع الكود البرمجي** (لا توقيع Windows Authenticode ولا Apple Developer ID
ولا توثيق من Apple). هذا خيار مقصود لمنتج مجاني؛ ويعمل البرنامج بالطريقة نفسها في الحالتين. والأثر الظاهر هو
تحذير من Windows SmartScreen أو macOS Gatekeeper عند تشغيل برنامج من أرشيف منزَّل لأول مرة
([أدناه](#windows-smartscreen)). تحلّ عمليات التحقق في هذه الصفحة محل الثقة التي تمنحك إياها الشهادة.

تستخدم الأوامر الإصدار `0.9.0` مثالًا؛ استخدم الإصدار الذي نزّلته.

## 1. التنزيل من صفحة الإصدارات فقط {#download}

نزّل الملفات من `https://github.com/context-index/ContextIndex/releases`، مع `SHA256SUMS.txt` (وللخطوة 3،
`SHA256SUMS.txt.sigstore.json`)، إلى مجلد واحد. لا تستخدم نسخًا من مواقع أخرى أو مواقع مرآة.

## 2. التحقق من المجموع الاختباري {#checksum}

يبيّن المجموع الاختباري أن الملف لم يتغير أو يتلف بعد إنشاء الإصدار. يحتوي `SHA256SUMS.txt` على سطر واحد لكل ملف:
`<sha256>  <file name>`.

**Windows** (PowerShell 5.1 أو 7)، في مجلد التنزيل:

```powershell
Get-Content .\SHA256SUMS.txt | ForEach-Object {
    $hash, $name = $_ -split '  ', 2
    if (Test-Path -LiteralPath $name) {
        $actual = (Get-FileHash -LiteralPath $name -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($actual -eq $hash) { "OK        $name" } else { "MISMATCH  $name  - do not use this file" }
    }
}
```

ملف واحد فقط:

```powershell
Get-FileHash .\contextindex-0.9.0-win-x64.zip -Algorithm SHA256   # compare with the line of that file in SHA256SUMS.txt
```

**macOS** (Terminal)، في مجلد التنزيل:

```bash
grep '  contextindex-0.9.0-osx-arm64.tar.gz$' SHA256SUMS.txt | shasum -a 256 -c
# contextindex-0.9.0-osx-arm64.tar.gz: OK
```

**Linux**، في مجلد التنزيل (يتحقق من كل ملف نزّلته ويتخطى الملفات التي لم تنزّلها):

```bash
sha256sum -c SHA256SUMS.txt --ignore-missing
# contextindex-0.9.0-linux-x64.tar.gz: OK
```

أي نتيجة غير `OK` (أو ظهور `MISMATCH` في PowerShell) تعني أن عليك حذف الملف وتنزيله مجددًا من صفحة الإصدارات. إذا ظلّ
غير مطابق، فلا تستخدمه و[أبلغ عن ذلك](../developer-guide/contributing#reporting-vulnerabilities).

## 3. التحقق من توقيع SHA256SUMS.txt (موصى به) {#signature}

لا يثبت المجموع الاختباري وحده إلا أن الملف يطابق `SHA256SUMS.txt`. أما التوقيع فيثبت أن مسار إصدار المستودع هو الذي أنشأ
`SHA256SUMS.txt` نفسه، وبذلك يشمل الاثنان معًا كل ملف في الإصدار. التوقيع *بلا مفتاح*: أُنشئ باستخدام
شهادة قصيرة الصلاحية صادرة لتشغيل سير عمل GitHub Actions، وهو مسجَّل في سجل الشفافية العام لدى Sigstore
([Rekor](https://search.sigstore.dev/)). لا يوجد مفتاح للمشروع تحتاج إلى تنزيله أو الوثوق به.

ثبّت [cosign](https://docs.sigstore.dev/cosign/system_config/installation/) بالإصدار 3.0 أو أحدث (مثلًا باستخدام `brew install cosign`، أو
الملف التنفيذي المناسب لمنصتك من [إصدارات cosign](https://github.com/sigstore/cosign/releases))، ثم نفّذ ما يلي في مجلد التنزيل:

```bash
cosign verify-blob SHA256SUMS.txt --bundle SHA256SUMS.txt.sigstore.json \
  --certificate-identity-regexp '^https://github\.com/context-index/ContextIndex/\.github/workflows/release\.yml@refs/(heads/main|heads/release/[0-9]+\.[0-9]+|tags/v[0-9]+\.[0-9]+\.[0-9]+-[0-9A-Za-z.-]+)$' \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
# Verified OK
```

Windows PowerShell:

```powershell
cosign verify-blob SHA256SUMS.txt --bundle SHA256SUMS.txt.sigstore.json `
  --certificate-identity-regexp '^https://github\.com/context-index/ContextIndex/\.github/workflows/release\.yml@refs/(heads/main|heads/release/[0-9]+\.[0-9]+|tags/v[0-9]+\.[0-9]+\.[0-9]+-[0-9A-Za-z.-]+)$' `
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
```

ما تعنيه الهوية: لا يُقبل إلا سير العمل `.github/workflows/release.yml` في المستودع `context-index/ContextIndex`، عند تشغيله من
`main`، أو من فرع صيانة `release/X.Y`، أو بوسم إصدار تمهيدي `vX.Y.Z-…`، وبتوقيع GitHub Actions (جهة إصدار OIDC). يفشل
التحقق من أي توقيع صادر عن مستودع أو نسخة متفرعة أو سير عمل أو فرع آخر. ثم نفّذ [الخطوة 2](#checksum): فالملف الذي يطابق
`SHA256SUMS.txt` ذا التوقيع الصحيح هو الملف الذي أنشأه مسار الإصدار.

اختياريًا، باستخدام [GitHub CLI](https://cli.github.com/): تحدد بيانات منشأ البناء المستودع وسير العمل والإيداع بدقة:

```bash
gh attestation verify contextindex-0.9.0-linux-x64.tar.gz --repo context-index/ContextIndex
```

## 4. التحقق من توقيع المالك {#owner-signature}

تثبت الخطوة 3 أيّ مسار إصدار أنشأ الإصدار. وفوق ذلك، يوقّع مالك المشروع دون اتصال ملف `SHA256SUMS.txt` لكل إصدار رسمي بمفتاح
توقيع الإصدارات الخاص بالمشروع، بعد نشر الإصدار. لا يملك مسار الإصدار هذا المفتاح أبدًا، ولذلك يظل هذا التوقيع صالحًا حتى لو أُسيء
استخدام المسار أو حساب على GitHub. نزّل `SHA256SUMS.txt.sig` من صفحة الإصدار إلى المجلد نفسه. إذا لم يكن للإصدار ملف
`SHA256SUMS.txt.sig` بعد، فهذا يعني أن المالك لم يوقّعه بعد: تحقّق مرة أخرى لاحقًا، واعتمد على الخطوتين 2 و3 إلى ذلك الحين.

المفتاح العام (ECDSA P-256) موجود أيضًا في المستودع باسم [`keys/release-signing.pub`](https://github.com/context-index/ContextIndex/blob/main/keys/release-signing.pub). احفظه باسم
`release-signing.pem`:

```text
-----BEGIN PUBLIC KEY-----
MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEjfqGYChp+AyFZyQQQSelBZzZnffs
ftAYlAurTDpGVdFdrriDUV+aCvSPig/zlZK6/Yi8QhPnziqjeRIPn8/1Dw==
-----END PUBLIC KEY-----
```

يجب أن تكون بصمته (قيمة SHA-256 للمفتاح) `8d20eaba3e3dfd5a0814807dea82da22029b531167e268cd9c00168f35f4ed40`. قارنها بمصدر ثانٍ (هذه الصفحة والمستودع) قبل أن تثق بالمفتاح.

**Linux وmacOS** (باستخدام OpenSSL أو LibreSSL)، في مجلد التنزيل:

```bash
openssl pkey -pubin -in release-signing.pem -outform DER | shasum -a 256
# 8d20eaba3e3dfd5a0814807dea82da22029b531167e268cd9c00168f35f4ed40  -
openssl dgst -sha256 -verify release-signing.pem -signature SHA256SUMS.txt.sig SHA256SUMS.txt
# Verified OK
```

**Windows** (باستخدام PowerShell 7)، في مجلد التنزيل:

```powershell
$key = [Security.Cryptography.ECDsa]::Create()
$key.ImportFromPem((Get-Content .\release-signing.pem -Raw))
-join ([Security.Cryptography.SHA256]::HashData($key.ExportSubjectPublicKeyInfo()) | ForEach-Object { $_.ToString('x2') })
# 8d20eaba3e3dfd5a0814807dea82da22029b531167e268cd9c00168f35f4ed40
$key.VerifyData([IO.File]::ReadAllBytes("$PWD\SHA256SUMS.txt"), [IO.File]::ReadAllBytes("$PWD\SHA256SUMS.txt.sig"), 'SHA256', 'Rfc3279DerSequence')
# True
```

في نسخة مستنسخة من المستودع، يُجري `scripts/release/verify-owner-signature.sh` (على Linux وmacOS) و
`scripts/release/verify-owner-signature.ps1` (على Windows PowerShell 5.1 و7) كلا الفحصين بمفتاح المستودع، مثلًا `scripts/release/verify-owner-signature.sh ~/Downloads/SHA256SUMS.txt`.

تعني النتيجة `Verification failure` (أو `False`) ما يلي: لا تستخدم الملفات المدرجة في `SHA256SUMS.txt`، و
[أبلغ عن ذلك](../developer-guide/contributing#reporting-vulnerabilities). أما الصيغة، لمن يستخدم أدوات أخرى: توقيع ECDSA P-256 على
قيمة SHA-256 للملف `SHA256SUMS.txt`، بترميز DER.

## Windows SmartScreen {#windows-smartscreen}

عند تشغيل `web\ContextIndex.Web.exe` أو `cli\contextindex.exe` من أرشيف Windows لأول مرة، قد يعرض Windows ما يلي:

> **قام Windows بحماية الكمبيوتر الخاص بك**
> منع Microsoft Defender SmartScreen بدء تشغيل تطبيق غير معروف. قد يؤدي تشغيل هذا التطبيق إلى تعريض الكمبيوتر الخاص بك للخطر.
> تطبيق: ContextIndex.Web.exe · الناشر: ناشر غير معروف

يحدث هذا لأن البرنامج لا يحمل توقيع Authenticode ولأنه جديد على SmartScreen؛ ولا يعني اكتشاف برنامج ضار. تابع فقط
إذا نزّلت الأرشيف من صفحة الإصدارات **و**نجح التحقق من مجموعه الاختباري (ومن التوقيع أيضًا إن أمكن):

- انقر على **مزيد من المعلومات**، ثم **تشغيل على أي حال** (مرة واحدة لكل برنامج وإصدار)، أو
- يُفضَّل، قبل فك الضغط: انقر بزر الفأرة الأيمن على ملف `.zip` ← **خصائص** ← حدّد **إلغاء الحظر** ← **موافق** (PowerShell:
  `Unblock-File .\contextindex-0.9.0-win-x64.zip`). عندئذٍ لن تحمل الملفات المستخرجة علامة «تم تنزيله من الإنترنت»،
  ولن يطلب SmartScreen التأكيد لكل برنامج.

عند تفعيل **التحكم الذكي في التطبيقات** (Windows 11)، قد تُحظر البرامج غير الموقَّعة دون ظهور زر *تشغيل على أي حال*. استخدم
[أداة .NET](#net-tool) أو [صورة Docker](#docker-image) بدلًا من ذلك؛ فتعطيل التحكم الذكي في التطبيقات قرار يشمل النظام بأكمله،
ولا يُنصح به لمجرد تشغيل ContextIndex.

## macOS Gatekeeper {#macos-gatekeeper}

برامج أرشيف `osx-arm64` موقَّعة توقيعًا مخصصًا (كما يتطلب Apple Silicon)، لكنها غير موثَّقة من Apple. عندما
يُنزَّل الأرشيف عبر متصفح، يضع macOS عليه علامة الحجر، ويعرض تشغيل `web/ContextIndex.Web` أو `cli/contextindex` رسالة مثل:

> **لم يتم فتح "contextindex"** - تعذّر على Apple التحقق من خلو "contextindex" من البرامج الضارة التي قد تلحق الضرر بجهاز Mac أو تنتهك
> خصوصيتك. (في الإصدارات الأقدم: *"contextindex" cannot be opened because the developer cannot be verified.*)

تابع فقط بعد نجاح التحقق من المجموع الاختباري (ومن التوقيع أيضًا إن أمكن). أزل علامة الحجر من المجلد المستخرج مرة واحدة:

```bash
xattr -dr com.apple.quarantine ~/Applications/contextindex-0.9.0-osx-arm64
```

بدلًا من ذلك، بعد حظر التشغيل الأول: **إعدادات النظام ← الخصوصية والأمان ← فتح على أي حال** (macOS 15 والإصدارات الأحدث؛ وفي الإصدارات
الأقدم، انقر بزر الفأرة الأيمن على البرنامج ← **فتح**). يحتوي الأرشيف على مكتبات أصلية عديدة، لذا يُعدّ الأمر `xattr` الطريقة العملية.
لا توضع علامة الحجر على الملفات المنزَّلة باستخدام `curl` أو `gh release download`. لمزيد من المعلومات عن macOS: [macOS](./macos#gatekeeper-and-quarantine).

## Linux {#linux}

لا يظهر أي تحذير؛ فالنظام لا يتحقق من التوقيعات. تحقّق مع ذلك من المجموع الاختباري (ومن التوقيع) قبل فك ضغط الأرشيف.

## أداة .NET {#net-tool}

لا يخضع CLI عند استخدامه بوصفه أداة .NET (`ContextIndex.Cli*.nupkg`، [تثبيت CLI](../cli/index.md#net-tool)) لفحص SmartScreen أو
Gatekeeper ولا يعرض أي تحذير: فهو يعمل عبر `dotnet` (دون ملف تنفيذي مستقل غير موقَّع)، والحزم لا تحمل توقيع NuGet.
تحقّق من ملفات `.nupkg` التي نزّلتها باستخدام [الخطوة 2](#checksum) و[الخطوة 3](#signature) (فهي مدرجة في `SHA256SUMS.txt`)، ثم
ثبّتها من ذلك المجلد **فقط**:

```bash
dotnet tool install -g ContextIndex.Cli --version 0.9.0 --source ./contextindex-0.9.0
```

يضمن `--source <folder>` عدم جلب أي حزمة بالاسم نفسه من مصدر حزم آخر؛ فالحزم غير منشورة على nuget.org.

## صورة Docker {#docker-image}

الصورة `ghcr.io/context-index/contextindex` موقَّعة بحسب بصمتها (تحدد ملاحظات الإصدار الوسم والبصمة). لا يعرض Docker نفسه
أي تحذير ولا يتحقق من التوقيع، لذا تحقّق منه قبل استخدام إصدار جديد:

```bash
cosign verify ghcr.io/context-index/contextindex@sha256:<digest from the release notes> \
  --certificate-identity-regexp '^https://github\.com/context-index/ContextIndex/\.github/workflows/release\.yml@refs/(heads/main|heads/release/[0-9]+\.[0-9]+|tags/v[0-9]+\.[0-9]+\.[0-9]+-[0-9A-Za-z.-]+)$' \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
gh attestation verify oci://ghcr.io/context-index/contextindex:0.9.0 --repo context-index/ContextIndex   # optional: build provenance
```

بعد `docker compose … pull`، تحقّق من أن الوسم الذي تشغّله يشير إلى البصمة التي تحققت منها:

```bash
docker image inspect --format '{{index .RepoDigests 0}}' ghcr.io/context-index/contextindex:0.9.0
```

## النشر في المؤسسات {#enterprise}

في غياب شهادة توقيع الكود البرمجي لا يوجد ناشر يمكن السماح به، ولذلك تسمح الأجهزة المُدارة بـ ContextIndex استنادًا إلى قيمة التجزئة أو
إلى المصدر:

- **تحقّق مرة واحدة وبشكل مركزي.** ينفّذ أحد المسؤولين الخطوات من 2 إلى 4 على جهاز تجهيز، ثم يضع الملفات التي تم التحقق منها في مجلد
  مشترك داخلي أو في مستودع للحزم. ولا تُثبِّت الأجهزة إلا من هناك؛ ويمكن لمعظم أدوات توزيع البرامج أن تشترط قيمة SHA-256 الواردة في
  `SHA256SUMS.txt`.
- **Windows.** اسمح بالملفات التي تم التحقق منها استنادًا إلى قيمة التجزئة لا إلى الناشر: عبر مؤشر تجزئة ملف (Allow) في
  Microsoft Defender for Endpoint، أو قاعدة تجزئة في App Control for Business (WDAC) أو AppLocker. لكل إصدار قيم تجزئة جديدة، لذا
  حدّث القواعد مع كل إصدار. الملفات المنسوخة من مجلد مشترك داخلي أو المثبتة من ملف `.msi` عبر Intune أو Configuration Manager لا تحمل
  علامة "تم التنزيل من الإنترنت"، ولذلك لا يعرض SmartScreen أي سؤال. لا يتيح Smart App Control استثناءات لكل برنامج على حدة؛ وعادةً ما
  تستخدم الأجهزة المُدارة App Control for Business بدلًا منه.
- **macOS.** الملفات التي تنسخها أداة إدارة الأجهزة أو تثبّتها لا توضع في الحجر، ولذلك لا يعرض Gatekeeper أي سؤال. وعندما ينزّل
  المستخدمون الأرشيف بأنفسهم، فإنهم يزيلون علامة الحجر بعد إجراء الفحوص ([أعلاه](#macos-gatekeeper)).
- **Docker وKubernetes.** شغّل الصورة باستخدام الملخص (digest) الذي تم التحقق منه (`image@sha256:…`) لا باستخدام الوسم. ويمكن لسياسة
  قبول (مثل Sigstore policy-controller أو Kyverno) أن تشترط التوقيع بلا مفتاح بالهوية الواردة في [الخطوة 3](#signature).
- **الشبكات التي لا تتصل بالإنترنت.** انسخ `SHA256SUMS.txt` و`SHA256SUMS.txt.sig` والمفتاح العام مع الملفات: تعمل الخطوتان 2 و4 دون
  اتصال.

## ما لا تخبرك به عمليات التحقق {#limits}

تثبت هذه العمليات أن الملف أو الصورة لم يتغير، وأن مسار إصدار `context-index/ContextIndex` أنشأه من إيداع في
المستودع. وهي لا تشكّل مراجعة أمنية للكود البرمجي. لمعرفة كيفية إنشاء الإصدارات واعتمادها:
[المساهمة والإصدارات](../developer-guide/contributing#checksums-and-signatures).

## صفحات ذات صلة {#related-pages}

- [التثبيت](./index.md): ملفات الإصدار.
- [Windows](./windows)، [Linux](./linux)، [macOS](./macos)، [Docker](./docker).
- [التحديثات](../administration/updates): تتحقق آلية التنزيل المدمجة من المجموع الاختباري، لكنها لا تتحقق من التوقيع.

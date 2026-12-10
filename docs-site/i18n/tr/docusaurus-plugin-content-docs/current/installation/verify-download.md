---
title: "İndirilen bir dosyayı doğrulama"
description: "İndirilen bir ContextIndex dosyasının, sürüm yayımlama işlem hattının derlediği dosyayla birebir aynı olduğunu kontrol edin: SHA-256 sağlama toplamı, SHA256SUMS.txt dosyasının anahtarsız imzası, derleme kökeni, Docker görüntüsü imzası ve SmartScreen ile Gatekeeper uyarıları."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

[GitHub](https://github.com/context-index/ContextIndex/releases) üzerindeki her ContextIndex sürümü, bir dosyanın projenin sürüm yayımlama
işlem hattının derlediği dosyayla birebir aynı olduğunu kontrol etmek için gerekenleri içerir:

| Dosya / kontrol | Kanıtladığı şey |
|---|---|
| `SHA256SUMS.txt` | Sürümdeki her dosyanın SHA-256 sağlama toplamı (arşivler, `.msi`, `.pkg`, `.deb` ve `.rpm` kurulum paketleri, `.nupkg` paketleri, SBOM'lar). |
| `SHA256SUMS.txt.sigstore.json` | `context-index/ContextIndex` deposunun sürüm yayımlama işlem hattı tarafından oluşturulan, `SHA256SUMS.txt` dosyasının anahtarsız [Sigstore](https://www.sigstore.dev/) imzası. |
| `SHA256SUMS.txt.sig` | Sahibin, projenin sürüm imzalama anahtarıyla `SHA256SUMS.txt` için attığı kendi imzası; sürüm yayımlandıktan sonra çevrimdışı eklenir. Sürüm hattı bu anahtara hiçbir zaman sahip olmaz. |
| Derleme kökeni (`gh attestation verify`) | Her dosyanın hangi depo, iş akışı ve commit ile derlendiği. |
| Kapsayıcı görüntüsü imzası (`cosign verify`) | `ghcr.io/context-index/contextindex` görüntüsünün aynı işlem hattı tarafından gönderildiği ve özet değeri üzerinden imzalandığı. |

ContextIndex programları **ücretli bir kod imzalama sertifikasıyla imzalanmaz** (Windows Authenticode imzası, Apple Developer ID
veya noter onayı yoktur). Bu, ücretsiz bir ürün için bilinçli bir tercihtir; program her iki durumda da aynı şekilde çalışır. Bunun
görünür etkisi, indirilen bir arşivdeki programı ilk kez başlattığınızda Windows SmartScreen veya macOS Gatekeeper tarafından gösterilen
bir uyarıdır ([aşağıya bakın](#windows-smartscreen)). Bu sayfadaki kontroller, bir sertifikanın sağlayacağı güvenin yerini alır.

Komutlarda örnek olarak `0.9.0` sürümü kullanılmıştır; indirdiğiniz sürümü kullanın.

## 1. Yalnızca sürüm sayfasından indirin {#download}

Dosyaları `https://github.com/context-index/ContextIndex/releases` adresinden, `SHA256SUMS.txt` dosyasıyla (ve 3. adım için
`SHA256SUMS.txt.sigstore.json` dosyasıyla) birlikte tek bir klasöre indirin. Başka sitelerdeki veya yansılardaki kopyaları kullanmayın.

## 2. Sağlama toplamını kontrol edin {#checksum}

Sağlama toplamı, sürüm derlendikten sonra dosyanın değiştirilmediğini veya bozulmadığını gösterir. `SHA256SUMS.txt` dosyasında her dosya için bir satır bulunur:
`<sha256>  <file name>`.

**Windows** (PowerShell 5.1 veya 7), indirme klasöründe:

```powershell
Get-Content .\SHA256SUMS.txt | ForEach-Object {
    $hash, $name = $_ -split '  ', 2
    if (Test-Path -LiteralPath $name) {
        $actual = (Get-FileHash -LiteralPath $name -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($actual -eq $hash) { "OK        $name" } else { "MISMATCH  $name  - do not use this file" }
    }
}
```

Yalnızca tek bir dosya için:

```powershell
Get-FileHash .\contextindex-0.9.0-win-x64.zip -Algorithm SHA256   # compare with the line of that file in SHA256SUMS.txt
```

**macOS** (Terminal), indirme klasöründe:

```bash
grep '  contextindex-0.9.0-osx-arm64.tar.gz$' SHA256SUMS.txt | shasum -a 256 -c
# contextindex-0.9.0-osx-arm64.tar.gz: OK
```

**Linux**, indirme klasöründe (indirilen her dosyayı kontrol eder ve indirmediklerinizi atlar):

```bash
sha256sum -c SHA256SUMS.txt --ignore-missing
# contextindex-0.9.0-linux-x64.tar.gz: OK
```

`OK` dışındaki herhangi bir sonuç (veya PowerShell'de `MISMATCH`) şu anlama gelir: dosyayı silin ve sürüm sayfasından yeniden indirin. Hâlâ
eşleşmiyorsa dosyayı kullanmayın ve [durumu bildirin](../developer-guide/contributing#reporting-vulnerabilities).

## 3. SHA256SUMS.txt dosyasının imzasını kontrol edin (önerilir) {#signature}

Sağlama toplamı tek başına yalnızca dosyanın `SHA256SUMS.txt` dosyasıyla eşleştiğini kanıtlar. İmza, `SHA256SUMS.txt` dosyasının kendisinin
deponun sürüm yayımlama işlem hattı tarafından oluşturulduğunu kanıtlar; dolayısıyla ikisi birlikte sürümdeki her dosyayı kapsar. İmza
*anahtarsızdır*: GitHub Actions iş akışı çalıştırması için verilen kısa ömürlü bir sertifikayla oluşturulmuştur ve Sigstore'un herkese açık
şeffaflık günlüğüne ([Rekor](https://search.sigstore.dev/)) kaydedilmiştir. İndirmeniz veya güvenmeniz gereken bir proje anahtarı yoktur.

[cosign](https://docs.sigstore.dev/cosign/system_config/installation/) 3.0 veya daha yeni bir sürümü yükleyin (örneğin `brew install cosign`
komutuyla veya [cosign sürümlerinden](https://github.com/sigstore/cosign/releases) platformunuza uygun ikili dosyayı indirerek), ardından indirme klasöründe:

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

Kimliğin anlamı: yalnızca `context-index/ContextIndex` deposundaki `.github/workflows/release.yml` iş akışı; `main` dalından,
`release/X.Y` bakım dalından veya `vX.Y.Z-…` ön sürüm etiketiyle başlatılmış ve GitHub Actions (OIDC sağlayıcısı) tarafından imzalanmış
olmalıdır. Başka herhangi bir depodan, çatallamadan, iş akışından veya daldan gelen imza doğrulamadan geçemez. Ardından [2. adımı](#checksum)
uygulayın: doğru biçimde imzalanmış bir `SHA256SUMS.txt` dosyasıyla eşleşen dosya, işlem hattının derlediği dosyadır.

İsteğe bağlı olarak [GitHub CLI](https://cli.github.com/) ile: derleme kökeni, depoyu, iş akışını ve tam commit bilgisini belirtir:

```bash
gh attestation verify contextindex-0.9.0-linux-x64.tar.gz --repo context-index/ContextIndex
```

## 4. Sahibin imzasını doğrulayın {#owner-signature}

3. adım, sürümü hangi hattın oluşturduğunu kanıtlar. Buna ek olarak proje sahibi, her resmi sürümün `SHA256SUMS.txt` dosyasını sürüm
yayımlandıktan sonra projenin kendi sürüm imzalama anahtarıyla çevrimdışı imzalar. Sürüm hattı bu anahtara hiçbir zaman sahip olmaz; bu
nedenle hat ya da bir GitHub hesabı kötüye kullanılsa bile bu imza geçerliliğini korur. `SHA256SUMS.txt.sig` dosyasını sürüm sayfasından
aynı klasöre indirin. Bir sürümde henüz `SHA256SUMS.txt.sig` yoksa sahibi onu henüz imzalamamıştır: daha sonra tekrar kontrol edin ve o
zamana kadar 2. ve 3. adımlara güvenin.

Genel anahtar (ECDSA P-256) depoda da [`keys/release-signing.pub`](https://github.com/context-index/ContextIndex/blob/main/keys/release-signing.pub) olarak bulunur. Onu `release-signing.pem`
adıyla kaydedin:

```text
-----BEGIN PUBLIC KEY-----
MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEjfqGYChp+AyFZyQQQSelBZzZnffs
ftAYlAurTDpGVdFdrriDUV+aCvSPig/zlZK6/Yi8QhPnziqjeRIPn8/1Dw==
-----END PUBLIC KEY-----
```

Parmak izi (anahtarın SHA-256 değeri) `8d20eaba3e3dfd5a0814807dea82da22029b531167e268cd9c00168f35f4ed40` olmalıdır. Anahtara güvenmeden önce onu ikinci bir kaynakla (bu sayfa ve depo) karşılaştırın.

**Linux ve macOS** (OpenSSL veya LibreSSL), indirme klasöründe:

```bash
openssl pkey -pubin -in release-signing.pem -outform DER | shasum -a 256
# 8d20eaba3e3dfd5a0814807dea82da22029b531167e268cd9c00168f35f4ed40  -
openssl dgst -sha256 -verify release-signing.pem -signature SHA256SUMS.txt.sig SHA256SUMS.txt
# Verified OK
```

**Windows** (PowerShell 7), indirme klasöründe:

```powershell
$key = [Security.Cryptography.ECDsa]::Create()
$key.ImportFromPem((Get-Content .\release-signing.pem -Raw))
-join ([Security.Cryptography.SHA256]::HashData($key.ExportSubjectPublicKeyInfo()) | ForEach-Object { $_.ToString('x2') })
# 8d20eaba3e3dfd5a0814807dea82da22029b531167e268cd9c00168f35f4ed40
$key.VerifyData([IO.File]::ReadAllBytes("$PWD\SHA256SUMS.txt"), [IO.File]::ReadAllBytes("$PWD\SHA256SUMS.txt.sig"), 'SHA256', 'Rfc3279DerSequence')
# True
```

Deponun bir klonunda `scripts/release/verify-owner-signature.sh` (Linux, macOS) ve `scripts/release/verify-owner-signature.ps1`
(Windows PowerShell 5.1 ve 7) her iki denetimi deponun anahtarıyla yapar, örneğin `scripts/release/verify-owner-signature.sh ~/Downloads/SHA256SUMS.txt`.

`Verification failure` (veya `False`) şu anlama gelir: `SHA256SUMS.txt` içinde listelenen dosyaları kullanmayın ve
[bildirin](../developer-guide/contributing#reporting-vulnerabilities). Diğer araçlar için biçim: `SHA256SUMS.txt` dosyasının SHA-256
değeri üzerinde ECDSA P-256, DER ile kodlanmış.

## Windows SmartScreen {#windows-smartscreen}

Windows arşivindeki `web\ContextIndex.Web.exe` veya `cli\contextindex.exe` programını ilk kez başlattığınızda Windows şunu gösterebilir:

> **Windows protected your PC**
> Microsoft Defender SmartScreen prevented an unrecognized app from starting. Running this app might put your PC at risk.
> App: ContextIndex.Web.exe · Publisher: Unknown publisher

Bu, programın Authenticode imzası olmadığı ve SmartScreen tarafından henüz tanınmadığı için olur; kötü amaçlı yazılım tespiti değildir. Yalnızca
arşivi sürüm sayfasından indirdiyseniz **ve** sağlama toplamı (ve ideal olarak imza) doğrulandıysa devam edin:

- **Ek bilgi**, ardından **Yine de çalıştır** seçeneğine tıklayın (her program ve sürüm için bir kez) veya
- daha iyisi, arşivi çıkarmadan önce: `.zip` dosyasına sağ tıklayın → **Özellikler** → **Engellemeyi kaldır** seçeneğini işaretleyin → **Tamam** (PowerShell:
  `Unblock-File .\contextindex-0.9.0-win-x64.zip`). Böylece çıkarılan dosyalar "internetten indirildi" işaretini taşımaz ve
  SmartScreen her program için sormaz.

**Akıllı Uygulama Denetimi** açıkken (Windows 11), imzasız programlar *Yine de çalıştır* düğmesi sunulmadan engellenebilir. Bunun yerine
[.NET aracını](#net-tool) veya [Docker görüntüsünü](#docker-image) kullanın; Akıllı Uygulama Denetimi'ni kapatmak sistem genelini etkileyen bir
karardır ve yalnızca ContextIndex için önerilmez.

## macOS Gatekeeper {#macos-gatekeeper}

`osx-arm64` arşivindeki programlar, Apple Silicon'un gerektirdiği şekilde ad hoc olarak imzalanmıştır ancak Apple tarafından noter onayı
verilmemiştir. Arşiv bir tarayıcıyla indirildiğinde macOS onu karantinaya alınmış olarak işaretler ve `web/ContextIndex.Web` veya
`cli/contextindex` programını başlatmak aşağıdakine benzer bir mesaj gösterir:

> **"contextindex" Not Opened** - Apple could not verify "contextindex" is free of malware that may harm your Mac or compromise your
> privacy. (Older versions: *"contextindex" cannot be opened because the developer cannot be verified.*)

Yalnızca sağlama toplamı (ve ideal olarak imza) doğrulandıktan sonra devam edin. Çıkarılan klasördeki karantina işaretini bir kez kaldırın:

```bash
xattr -dr com.apple.quarantine ~/Applications/contextindex-0.9.0-osx-arm64
```

Alternatif olarak, ilk engellenen başlatma girişiminden sonra: **Sistem Ayarları → Gizlilik ve Güvenlik → Yine de Aç** (macOS 15 ve sonrası;
daha eski sürümlerde programa sağ tıklayın → **Aç**). Arşiv birçok yerel kitaplık içerdiğinden pratik yöntem `xattr` komutudur.
`curl` veya `gh release download` ile indirilen dosyalar karantinaya alınmaz. macOS hakkında daha fazla bilgi: [macOS](./macos#gatekeeper-and-quarantine).

## Linux {#linux}

Hiçbir şey gösterilmez; sistem imzaları kontrol etmez. Yine de arşivi çıkarmadan önce sağlama toplamını (ve imzayı) doğrulayın.

## .NET aracı {#net-tool}

.NET aracı olarak CLI (`ContextIndex.Cli*.nupkg`, [CLI kurulumu](../cli/index.md#net-tool)), SmartScreen veya Gatekeeper tarafından
kontrol edilmez ve uyarı göstermez: `dotnet` üzerinden çalışır (kendine ait imzasız bir yürütülebilir dosyası yoktur) ve paketler NuGet imzalı değildir.
İndirdiğiniz `.nupkg` dosyalarını [2. adım](#checksum) ve [3. adım](#signature) ile doğrulayın (bu dosyalar `SHA256SUMS.txt` dosyasında listelenir), ardından
**yalnızca** bu klasörden yükleyin:

```bash
dotnet tool install -g ContextIndex.Cli --version 0.9.0 --source ./contextindex-0.9.0
```

`--source <folder>` seçeneği, aynı adlı bir paketin başka bir paket kaynağından gelmemesini sağlar; paketler nuget.org üzerinde yayımlanmaz.

## Docker görüntüsü {#docker-image}

`ghcr.io/context-index/contextindex` görüntüsü, özet değeri üzerinden imzalanır (sürüm notlarında etiket ve özet değeri belirtilir). Docker'ın
kendisi uyarı göstermez ve imzayı kontrol etmez; bu nedenle yeni bir sürümü kullanmadan önce imzayı doğrulayın:

```bash
cosign verify ghcr.io/context-index/contextindex@sha256:<digest from the release notes> \
  --certificate-identity-regexp '^https://github\.com/context-index/ContextIndex/\.github/workflows/release\.yml@refs/(heads/main|heads/release/[0-9]+\.[0-9]+|tags/v[0-9]+\.[0-9]+\.[0-9]+-[0-9A-Za-z.-]+)$' \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
gh attestation verify oci://ghcr.io/context-index/contextindex:0.9.0 --repo context-index/ContextIndex   # optional: build provenance
```

`docker compose … pull` komutundan sonra, çalıştırdığınız etiketin doğrulanmış özet değerine çözümlendiğini kontrol edin:

```bash
docker image inspect --format '{{index .RepoDigests 0}}' ghcr.io/context-index/contextindex:0.9.0
```

## Kuruluşlarda dağıtım {#enterprise}

Kod imzalama sertifikası olmadığından izin verilecek bir yayımcı yoktur; bu nedenle yönetilen cihazlar ContextIndex'e karma değeri veya
kaynak üzerinden izin verir:

- **Bir kez, merkezi olarak doğrulayın.** Bir yönetici 2. ile 4. adımları bir hazırlık makinesinde çalıştırır ve doğrulanan dosyaları
  dahili bir paylaşıma veya yapıt deposuna koyar. Cihazlar yalnızca oradan kurulum yapar; çoğu yazılım dağıtım aracı `SHA256SUMS.txt`
  içindeki SHA-256 değerini zorunlu kılabilir.
- **Windows.** Doğrulanan dosyalara yayımcıya göre değil, karma değerine göre izin verin: Microsoft Defender for Endpoint'te bir dosya
  karması göstergesi (İzin ver) ya da App Control for Business (WDAC) veya AppLocker'da bir karma kuralı. Her sürümün karmaları yenidir;
  bu yüzden kuralları her sürümde güncelleyin. Dahili bir paylaşımdan kopyalanan ya da Intune veya Configuration Manager ile `.msi`
  üzerinden kurulan dosyalar "internetten indirildi" işaretini taşımaz, bu nedenle SmartScreen soru sormaz. Smart App Control program
  başına istisna tanımaz; yönetilen cihazlar genellikle bunun yerine App Control for Business kullanır.
- **macOS.** Cihaz yönetimi aracınızın kopyaladığı veya kurduğu dosyalar karantinaya alınmaz, bu nedenle Gatekeeper soru sormaz.
  Kullanıcılar arşivi kendileri indirdiğinde, denetimlerden sonra karantina işaretini kaldırırlar ([yukarıda](#macos-gatekeeper)).
- **Docker ve Kubernetes.** İmajı etiketiyle değil, doğrulanmış özetiyle (`image@sha256:…`) çalıştırın. Bir kabul ilkesi (örneğin
  Sigstore policy-controller veya Kyverno), [3. adımdaki](#signature) kimlikle anahtarsız imzayı zorunlu kılabilir.
- **İnternet erişimi olmayan ağlar.** `SHA256SUMS.txt`, `SHA256SUMS.txt.sig` ve genel anahtarı dosyalarla birlikte kopyalayın: 2. ve 4.
  adımlar çevrimdışı çalışır.

## Kontrollerin size söylemediği şeyler {#limits}

Bu kontroller, bir dosyanın veya görüntünün değişmediğini ve `context-index/ContextIndex` deposunun sürüm yayımlama işlem hattı tarafından,
depodaki bir commit kullanılarak derlendiğini kanıtlar. Kodun güvenlik incelemesi değildir. Sürümlerin nasıl derlendiği ve onaylandığı:
[Katkıda bulunma ve sürümler](../developer-guide/contributing#checksums-and-signatures).

## İlgili sayfalar {#related-pages}

- [Kurulum](./index.md): bir sürümün dosyaları.
- [Windows](./windows), [Linux](./linux), [macOS](./macos), [Docker](./docker).
- [Güncellemeler](../administration/updates): yerleşik indirme işlevi sağlama toplamını doğrular, ancak imzayı doğrulamaz.

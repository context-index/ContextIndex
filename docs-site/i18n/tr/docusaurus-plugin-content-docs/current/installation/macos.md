---
title: "macOS'ta kurulum"
description: "Apple Silicon işlemcili bir Mac'te ContextIndex'i sürüm arşivinden kurun: indirme, doğrulama, Gatekeeper ve karantina, launchd ile oturum açıldığında başlatma ve veri dizini."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Bu sayfada, sürüm arşivinin **Apple Silicon işlemcili bir Mac'e** (M1 veya sonrası; `uname -m` komutu `arm64` yazdırır) kurulumu anlatılır.
**Intel Mac'ler** (`uname -m` komutu `x86_64` yazdırır) için sunucu yoktur: ONNX Runtime'ın 1.23.2 sürümünden sonra Intel Mac derlemesi
bulunmamaktadır. Bir Intel Mac, başka bir bilgisayardaki sunucuyla [istemci aracını](./client-agent) kullanabilir
([Sistem gereksinimleri](../getting-started/system-requirements#windows-arm64-and-intel-macs)).

## Gereksinimler {#requirements}

- Apple Silicon üzerinde macOS (`osx-arm64`).
- .NET kurulumu gerekmez: arşiv, çalışma zamanını içerir.
- İsteğe bağlı: Git bilgilerini kullanan dizinleme için Git. macOS, `git` komutunu ilk çalıştırdığınızda Command Line Tools kurulumunu önerir
  (`xcode-select --install`); alternatif olarak Homebrew kullanabilirsiniz (`brew install git`).

Yerel yapay zekâ sohbeti macOS'ta CPU üzerinde çalışır (Apple Silicon'ın CPU'su hızlıdır; ContextIndex, işlemleri GPU'lara yalnızca Vulkan üzerinden aktarır, Metal üzerinden aktarmaz).
[Sistem gereksinimleri](../getting-started/system-requirements#gpu-optional) sayfasına bakın. Bir yönetici
[Modeller ve Embedding'ler → Donanım](../user-guide/models-and-embeddings#hardware) altında seçtiğinde embedding modelleri Apple Silicon üzerinde CoreML
(*Apple GPU / Neural Engine*) kullanabilir; bu henüz gerçek donanımda doğrulanmamıştır ve herhangi bir
hata durumunda CPU'ya geri dönülür.

## Kurulum paketi {#installer-package}

**pkg**, ContextIndex'i tüm kullanıcılar için kurar ve bilgisayarla birlikte başlayan bir launchd arka plan hizmeti olarak çalıştırır. ContextIndex'i sürekli sunan
bir Mac için doğru seçimdir. Aşağıdaki 1 ile 4 arasındaki adımlar, kendi hesabınızla kullanım için geçerli olmaya devam eden arşivi anlatır.

1. Projenin GitHub Releases sayfasından `contextindex-0.9.0-beta.4-osx-arm64.pkg` ve `SHA256SUMS.txt` dosyalarını indirin ve dosyayı denetleyin
   ([İndirmeyi doğrulama](./verify-download)):

   ```bash
   grep '  contextindex-0.9.0-beta.4-osx-arm64.pkg$' SHA256SUMS.txt | shasum -a 256 -c
   ```

2. Terminal'de kurun (veya dosyayı Finder'da açıp kurulum programını izleyin):

   ```bash
   sudo installer -pkg contextindex-0.9.0-beta.4-osx-arm64.pkg -target /
   ```

3. **http://127.0.0.1:5184** adresini açın ve [ilk çalıştırma kurulumunu](../getting-started/first-run-setup) tamamlayın. Bu adım, hizmetin günlük dosyasına yazdığı tek kullanımlık
   bir kurulum belirteci ister:

   ```bash
   sudo tail -f /Library/Logs/ContextIndex/contextindex.log
   ```

**Gatekeeper.** Paket henüz bir Developer ID ile **imzalı değildir** (ve noter onayından geçmemiştir). Bir tarayıcı indirdiyse macOS, Finder'da açtığınızda
paketi *"contextindex-… .pkg" açılmadı* gibi bir iletiyle engeller. İndirmeyi `SHA256SUMS.txt` ile denetledikten sonra
*Sistem Ayarları → Gizlilik ve Güvenlik → Yine de Aç* bölümünden izin verin veya önce karantina işaretini kaldırın:

```bash
xattr -d com.apple.quarantine contextindex-0.9.0-beta.4-osx-arm64.pkg
```

`curl` veya `gh release download` ile indirilen dosyalarda karantina işareti olmaz. Ayrıntılar: [İndirmeyi doğrulama](./verify-download#macos-gatekeeper).

| Ne | Nerede |
|---|---|
| Program | `/usr/local/contextindex` (arşivin içeriği) |
| CLI | `/usr/local/bin/contextindex` bağlantısı |
| Hizmet | `local.contextindex` launchd arka plan hizmeti (`/Library/LaunchDaemons/local.contextindex.plist`), gizli bir sistem kullanıcısı tarafından çalıştırılır; kurulumun sonunda ve her açılışta başlatılır |
| Veri dizini | `/Library/Application Support/ContextIndex`, sizin `~/Library/Application Support/ContextIndex` dizininiz değil |
| Günlük ve kurulum belirteci | `/Library/Logs/ContextIndex/contextindex.log` |
| Paket makbuzu | `ch.contextindex.contextindex` (`pkgutil --pkg-info ch.contextindex.contextindex`) |

Arka plan hizmetinin ayrıntıları [Hizmet olarak çalıştırma](../administration/running-as-a-service.md#macos-launchd) sayfasındadır.

**Yükseltme:** yeni sürümün pkg dosyasını kurun. preinstall adımı önce eski sürümü hizmetiyle birlikte kaldırır; böylece yeni dosyaların yanında eski dosya
kalmaz. Veri dizinine hiçbir zaman dokunulmaz. [Yükseltme](./upgrading#installer-packages) adımları anlatır.

**Kaldırma:** macOS paketlerinin kaldırma programı yoktur; bu nedenle paket kendi kaldırma betiğini getirir:

```bash
sudo /usr/local/contextindex/uninstall.sh
```

Bu betik hizmeti, `/usr/local/contextindex` klasörünü, bağlantıyı ve paket makbuzunu kaldırır. Veri dizini korunur.

## 1. İndirin ve doğrulayın {#1-download-and-verify}

Projenin GitHub Releases sayfasından `contextindex-<version>-osx-arm64.tar.gz` ve `SHA256SUMS.txt` dosyalarını indirin, ardından:

```bash
grep '  contextindex-<version>-osx-arm64.tar.gz$' SHA256SUMS.txt | shasum -a 256 -c
# contextindex-<version>-osx-arm64.tar.gz: OK
```

Önerilir: `SHA256SUMS.txt` dosyasının imzasını cosign ile denetleyin ([İndirilen bir dosyayı doğrulama](./verify-download#signature)).

## 2. Arşivi açın {#2-extract}

```bash
mkdir -p ~/Applications/ContextIndex
tar -xzf contextindex-<version>-osx-arm64.tar.gz -C ~/Applications/ContextIndex
```

### Gatekeeper ve karantina {#gatekeeper-and-quarantine}

İkili dosyalar ad-hoc olarak imzalanmıştır ancak **noter onayından geçirilmemiştir**. Tarayıcıyla indirilen dosyalar karantina özniteliğini taşır ve Gatekeeper
bunları çalıştırmayı reddeder (*"ContextIndex.Web" cannot be opened because the developer cannot be verified* veya yerel kitaplıklar
yüklenemez). İndirilen dosyayı `SHA256SUMS.txt` ile kontrol ettikten sonra özniteliği tüm klasörden kaldırın:

```bash
xattr -dr com.apple.quarantine ~/Applications/ContextIndex/contextindex-<version>-osx-arm64
```

Özniteliği yalnızca yürütülebilir dosyadan değil, klasörden kaldırın: yerel kitaplıklar da (ONNX runtime, llama.cpp) bu klasörden yüklenir.
`curl` veya `gh release download` ile indirilen arşivler karantina özniteliği taşımaz.

## 3. Başlatın {#3-start}

```bash
~/Applications/ContextIndex/contextindex-<version>-osx-arm64/web/ContextIndex.Web
```

```text
info: ContextIndex.Startup[0]
      ContextIndex data directory: /Users/<you>/Library/Application Support/ContextIndex; database: Sqlite (default); deployment mode: Local
info: Microsoft.Hosting.Lifetime[14]
      Now listening on: http://127.0.0.1:5184
```

**http://127.0.0.1:5184** adresini açın ve [ilk çalıştırma kurulumunu](../getting-started/first-run-setup) tamamlayın. Terminalde <kbd>Ctrl</kbd>+<kbd>C</kbd>
tuşlarına basmak ContextIndex'i durdurur.

Terminaliniz ve kodlama ajanlarınız için CLI'yi `PATH` ortam değişkenine ekleyin:

```bash
mkdir -p ~/.local/bin
ln -sf ~/Applications/ContextIndex/contextindex-<version>-osx-arm64/cli/contextindex ~/.local/bin/contextindex
# add ~/.local/bin to PATH in ~/.zshrc if it is not there: export PATH="$HOME/.local/bin:$PATH"
contextindex info
```

Dock'tan başlatılan uygulamalar ve *command not found* hatası dahil daha fazla bilgi: [CLI'yi kurma](../cli/install.md#macos).

## 4. Oturum açıldığında başlatın (launchd) {#4-start-at-login-launchd}

ContextIndex'in menü çubuğunda bir öğesi ve kendine ait bir oturum açma öğesi yoktur. Bir başlatma aracısı, oturum açtığınızda uygulamayı başlatır ve durursa yeniden başlatır.
(Arşivdeki `contrib/launchd/local.contextindex.plist` örneği, sistem genelinde çalışan bir arka plan hizmetidir ve
[Hizmet olarak çalıştırma](../administration/running-as-a-service.md#macos-launchd) sayfasında açıklanır.) Bu sayfada kullanılan klasör için
aracıyı şöyle yazın:

```xml title="~/Library/LaunchAgents/org.contextindex.web.plist"
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>Label</key><string>org.contextindex.web</string>
  <key>ProgramArguments</key>
  <array>
    <string>/Users/YOU/Applications/ContextIndex/contextindex-VERSION-osx-arm64/web/ContextIndex.Web</string>
  </array>
  <key>WorkingDirectory</key><string>/Users/YOU/Applications/ContextIndex/contextindex-VERSION-osx-arm64/web</string>
  <key>RunAtLoad</key><true/>
  <key>KeepAlive</key><dict><key>SuccessfulExit</key><false/></dict>
  <key>StandardOutPath</key><string>/Users/YOU/Library/Logs/ContextIndex.log</string>
  <key>StandardErrorPath</key><string>/Users/YOU/Library/Logs/ContextIndex.log</string>
</dict>
</plist>
```

`YOU` ve `VERSION` yer tutucularını değiştirin, ardından:

```bash
launchctl bootstrap gui/$(id -u) ~/Library/LaunchAgents/org.contextindex.web.plist
launchctl kickstart -k gui/$(id -u)/org.contextindex.web     # restart
launchctl bootout gui/$(id -u)/org.contextindex.web          # stop and unload
tail -f ~/Library/Logs/ContextIndex.log                       # the log
```

Aracı sizin kullanıcı hesabınızla çalışır; dolayısıyla veri dizininizi kullanır ve depolarınızı okuyabilir. launchd, aracıyı `SIGTERM` sinyaliyle durdurur ve barındırıcı düzgün biçimde kapanır (devam eden dizinleme çalışmaları *Kesintiye uğradı* durumuyla sona erer); kapanma için 30 saniyenin tamamını tanımak üzere `<key>ExitTimeOut</key><integer>45</integer>` ekleyin.
ContextIndex'i oturum açılmadan, bilgisayarla birlikte ve ayrı bir sistem kullanıcısı olarak başlatmak için bunun yerine launchd arka plan
hizmeti olarak kurun: `sudo contextindex service install` ([Hizmet olarak çalıştırma](../administration/running-as-a-service.md#macos-launchd)).

launchd, programları asgari bir `PATH` değeriyle başlatır. Git, Homebrew ile kurulduysa plist dosyasına
`PATH` = `/opt/homebrew/bin:/usr/bin:/bin` içeren bir `EnvironmentVariables` girdisi ekleyin; aksi takdirde Git bilgilerini kullanan dizinleme yerine normal klasör dizinlemesi yapılır. Yapılandırma anahtarları da
aynı `EnvironmentVariables` sözlüğüne eklenir; örneğin `ContextIndex__DataDirectory`.

## Klasörler ve izinler {#folders-and-permissions}

| Yol | İçerik |
|---|---|
| `~/Applications/ContextIndex/contextindex-<version>-osx-arm64/` | Program |
| `~/Library/Application Support/ContextIndex/` | [Veri dizini](../administration/data-directory) |

macOS bazı klasörleri korur (Masaüstü, Belgeler, İndirilenler, iCloud Drive, harici birimler). ContextIndex bu konumlardaki kaynakları dizinlediğinde
macOS ilk seferde terminal için (veya bir başlatma aracısı kullanılıyorsa ContextIndex için) erişim izni isteyebilir; erişim izni olmadan klasör okunamaz
ve dizinleme çalışması bunu bildirir. `~/src` gibi başka bir klasördeki depolar bundan etkilenmez.

macOS'ta, bir sertifika yapılandırılmadığı sürece veri dizinindeki anahtar halkası şifrelenmeden saklanır
(`ContextIndex__DataProtection__CertificatePath`); ContextIndex veri dizinine erişimi yalnızca sizin kullanıcınızla sınırlar (`0700`).

## Sorun giderme {#troubleshooting}

| Belirti | Neden | Çözüm |
|---|---|---|
| *cannot be opened because the developer cannot be verified* veya *library load disallowed by system policy* | Karantina özniteliği | `xattr -dr com.apple.quarantine <folder>` ([yukarıda](#gatekeeper-and-quarantine)) |
| *address already in use* | 5184 portu kullanımda. | Diğer işlemi durdurun veya `--urls http://127.0.0.1:5185` ile başlatın. |
| Belgeler veya Masaüstü içindeki bir klasör dizinlenmiyor | macOS gizlilik koruması | Sistem Ayarları → Gizlilik ve Güvenlik → Dosyalar ve Klasörler (veya Tam Disk Erişimi) altında erişime izin verin ya da kaynakları taşıyın. |
| Yerel yapay zekâ sohbeti, GPU bulunan bir PC'ye göre daha yavaş | macOS'ta GPU hızlandırması yok | Beklenen bir durumdur; daha küçük bir model seçin. |

Daha fazlası: [Sorun giderme](../troubleshooting/).

## İlgili sayfalar {#related-pages}

- [Hızlı başlangıç](../getting-started/quick-start)
- [Yükseltme](./upgrading), [Yedekleme ve geri yükleme](./backup-and-restore), [Kaldırma](./uninstall)

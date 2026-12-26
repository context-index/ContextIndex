---
title: "Windows'ta kurulum"
description: "Windows x64 üzerinde sürüm arşivinden ContextIndex kurulumu: indirme, doğrulama, başlatma, CLI'yi PATH'e ekleme, oturum açıldığında başlatma, hizmet olarak çalıştırma, güvenlik duvarı, yapılandırma ve GPU sürücüleri."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Bu sayfada, kişisel kullanımın için **Windows 10 veya 11 (x64 veya ARM64)** üzerinde sürüm arşivinden kurulum anlatılmaktadır. Bir ekip sunucusu için bu sayfayı
[Dağıtım modları](../administration/deployment-modes) ile birlikte oku.

## Gereksinimler {#requirements}

- Windows x64 veya ARM üzerinde Windows (ARM64). ARM üzerinde Windows'ta `win-x64` yerine `win-arm64` dosyalarını (arşiv ve MSI)
  kullan; tüm adımlar aynıdır. Yerel yapay zekâ sohbeti orada CPU üzerinde çalışır ([Windows ARM64 ve Intel Mac'ler](../getting-started/system-requirements#windows-arm64-and-intel-macs)).
- .NET kurulumu gerekmez: arşiv, çalışma zamanını içerir.
- İsteğe bağlı: Git bilgilerini kullanan dizinleme (dallar, commit'ler, commit edilmemiş
  değişiklikler, Git referansları, uzak yansılar) için `PATH` üzerinde [Git for Windows](https://git-scm.com/download/win).
- İsteğe bağlı: yerel yapay zekâ sohbetinde GPU hızlandırması için güncel bir GPU sürücüsü (bkz. [GPU sürücüleri](#gpu-drivers)).

## Kurulum paketi (hizmet için önerilir) {#installer-package}

**MSI**, ContextIndex'i tüm bilgisayar için kurar ve bir Windows hizmeti olarak çalıştırır. ContextIndex'i sürekli sunan bir PC için doğru seçimdir.
Aşağıdaki 1 ile 5 arasındaki adımlar, kendi hesabınla kullanım için geçerli olmaya devam eden arşivi anlatır.

1. Projenin GitHub Releases sayfasından `contextindex-0.9.0-beta.4-win-x64.msi` ve `SHA256SUMS.txt` dosyalarını indir ve sağlama
   toplamını `SHA256SUMS.txt` içindeki satırıyla karşılaştır ([İndirmeyi doğrulama](./verify-download)):

   ```powershell
   (Get-FileHash .\contextindex-0.9.0-beta.4-win-x64.msi -Algorithm SHA256).Hash.ToLower()
   ```

2. **Yönetici olarak açılmış** bir PowerShell'de kur (veya dosyaya çift tıklayıp yönetici istemini onayla):

   ```powershell
   msiexec /i contextindex-0.9.0-beta.4-win-x64.msi
   ```

   Paket Authenticode ile imzalı değildir; bu yüzden SmartScreen açarken uyarı gösterebilir ([SmartScreen](#smartscreen)).
3. **Yeni** bir terminal aç (`PATH` değişti) ve hizmeti denetle:

   ```powershell
   contextindex service status
   ```

4. **http://127.0.0.1:5184** adresini aç ve [ilk çalıştırma kurulumunu](../getting-started/first-run-setup) tamamla. Bu adım, hizmetin Olay Günlüğü'ne yazdığı tek kullanımlık
   bir kurulum belirteci ister (aşağıya bak).

| Ne | Nerede |
|---|---|
| Program | `C:\Program Files\ContextIndex` (arşivin içeriği) |
| CLI | `cli` klasörü sistem `PATH` değişkenine eklenir: `contextindex` her yeni terminalde çalışır |
| Hizmet | `ContextIndex`, başlatma türü *Otomatik (Gecikmeli Başlatma)*, hesap *LocalService*; kurulumun sonunda başlatılır |
| Veri dizini | `C:\ProgramData\ContextIndex`, senin `%LOCALAPPDATA%\ContextIndex` dizinin değil |
| Günlük ve kurulum belirteci | Olay Görüntüleyicisi → *Windows Günlükleri → Uygulama*, kaynak `ContextIndex` (belirteç bir uyarıdadır: `ContextIndex has no users yet. First-run setup token: …`) |

Hizmet, [Windows hizmeti olarak çalıştırma](#run-as-a-windows-service) bölümünde anlatıldığı gibi davranır: kendi veri dizini, hesabının okuyabilmesi gereken kaynak klasörler
ve CPU üzerinde çalışan yapay zekâ sohbeti. Kurulum programı, kendisinin kurmadığı bir `ContextIndex` hizmeti zaten varsa (örneğin bir arşivden kaydedilmiş bir hizmet)
çalışmayı reddeder: önce yönetici olarak açılmış bir terminalde `contextindex service uninstall` ile onu kaldır.
Veri dizini korunur.

**Yükseltme:** yeni sürümün MSI dosyasını çalıştır; eski sürümü hizmetiyle birlikte kaldırır, yeni dosyaları kurar ve hizmeti yeniden
başlatır. Kurulum programı daha eski bir sürümü reddeder. [Yükseltme](./upgrading#installer-packages) adımları anlatır; uygulama içi güncelleyici
yalnızca komutu gösterir ([Güncellemeler](../administration/updates)).

**Kaldırma:** *Ayarlar → Uygulamalar → Yüklü uygulamalar → ContextIndex → Kaldır* veya yönetici olarak açılmış bir terminalde:

```powershell
msiexec /x contextindex-0.9.0-beta.4-win-x64.msi
```

Bu işlem programı, hizmeti ve `PATH` girdisini kaldırır. `C:\ProgramData\ContextIndex` veri dizini korunur; artık gerekmiyorsa
kendin sil ([Kaldırma](./uninstall)).

**Etkileşimli bir kurulumdan sonra** bir pencere kurulum belirtecini ve kurulum sayfasının adresini, her biri bir kopyalama düğmesiyle gösterir. Hizmet 20 saniye sonra belirteci henüz yazmadıysa pencere nereye bakacağını söyler. Sessiz kurulum (`/qn`, `/passive`) pencere göstermez.

**Hizmet yerine bildirim alanı simgesi** (üzerinde çalıştığın bilgisayar için): `CONTEXTINDEX_MODE=tray` ekle. Hizmet kaydedilmez; yükleyici, kurulumu yapan kullanıcı için onun veri diziniyle [`contextindex tray install`](#5-start-automatically-at-sign-in) komutunu çalıştırır. Yükseltmeler bu seçimi korur. Kaldırma yalnızca kaldıran kullanıcının oturum açma görevini siler; diğer kullanıcılar önce `contextindex tray uninstall` çalıştırır.

```powershell
msiexec /i contextindex-0.9.0-beta.4-win-x64.msi CONTEXTINDEX_MODE=tray
```

## 1. İndir ve doğrula {#1-download-and-verify}

Projenin GitHub Releases sayfasından `contextindex-<version>-win-x64.zip` ve `SHA256SUMS.txt` dosyalarını indir. Sağlama toplamını
PowerShell'de karşılaştır:

```powershell
$expected = (Select-String -Path .\SHA256SUMS.txt -Pattern 'win-x64.zip').Line.Split(' ')[0]
$actual   = (Get-FileHash .\contextindex-<version>-win-x64.zip -Algorithm SHA256).Hash.ToLower()
$expected -eq $actual   # True
```

Önerilir: `SHA256SUMS.txt` dosyasının imzasını cosign ile ve isteğe bağlı olarak derleme kökenini GitHub CLI ile
(`gh attestation verify .\contextindex-<version>-win-x64.zip --repo context-index/ContextIndex`) denetle; her iki komut da
[İndirilen bir dosyayı doğrulama](./verify-download#signature) sayfasındadır.

## 2. Arşivi aç {#2-extract}

Arşivi kendine ait bir klasöre, örneğin `%LOCALAPPDATA%\Programs` altında aç:

```powershell
$target = "$env:LOCALAPPDATA\Programs\ContextIndex"
New-Item -ItemType Directory -Force $target | Out-Null
Expand-Archive .\contextindex-<version>-win-x64.zip -DestinationPath $target
# result: %LOCALAPPDATA%\Programs\ContextIndex\contextindex-<version>-win-x64\web and \cli
```

Her sürüm için ayrı bir klasör kullan: [yükseltme](./upgrading) sırasında yeni sürüm, eski sürümün yanına açılır ve hiçbir zaman çalışmakta olan dosyaların üzerine yazılmaz.
Kendi profiline kurulum yaptığında yönetici hakları gerekmez.

## 3. Başlat {#3-start}

Web sunucusunu başlat:

```powershell
& "$env:LOCALAPPDATA\Programs\ContextIndex\contextindex-<version>-win-x64\web\ContextIndex.Web.exe"
```

veya Dosya Gezgini'nde `web\ContextIndex.Web.exe` dosyasına çift tıkla. Bir konsol penceresinde günlük gösterilir:

```text
info: ContextIndex.Startup[0]
      ContextIndex data directory: C:\Users\<you>\AppData\Local\ContextIndex; database: Sqlite (default); deployment mode: Local
info: Microsoft.Hosting.Lifetime[14]
      Now listening on: http://127.0.0.1:5184
```

**http://127.0.0.1:5184** adresini aç ve [ilk çalıştırma kurulumunu](../getting-started/first-run-setup) tamamla. Konsol penceresini kapatmak (veya
<kbd>Ctrl</kbd>+<kbd>C</kbd>) ContextIndex'i durdurur; devam eden dizinleme çalışmaları <span class="ci-ui" data-key="ChatStatusInterrupted">Kesildi</span> olarak işaretlenir ve sonraki
başlatmada artımlı olarak devam eder.

### SmartScreen {#smartscreen}

Windows ikili dosyaları Authenticode ile imzalanmamıştır. İndirilen bir arşivdeki `ContextIndex.Web.exe` dosyasını ilk kez başlattığında
Microsoft Defender SmartScreen, *Windows bilgisayarınızı korudu* mesajını gösterebilir. Önce indirilen dosyayı `SHA256SUMS.txt` ile denetle, ardından *Ek bilgi* → *Yine de çalıştır* seçeneklerini seç. Alternatif olarak, arşivi açmadan önce indirme işaretini kaldır:
`Unblock-File .\contextindex-<version>-win-x64.zip`. Akıllı Uygulama Denetimi ve diğer ayrıntılar:
[İndirilen bir dosyayı doğrulama](./verify-download#windows-smartscreen).

## 4. CLI'yi PATH'e ekle {#4-put-the-cli-on-the-path}

Komut satırı aracı `cli\contextindex.exe` dosyasıdır. `contextindex` komutunun her terminalde çalışması ve
kodlama ajanlarının `contextindex mcp` komutunu başlatabilmesi için klasörü kullanıcı `PATH` değişkenine ekle:

```powershell
$cli = "$env:LOCALAPPDATA\Programs\ContextIndex\contextindex-<version>-win-x64\cli"
[Environment]::SetEnvironmentVariable('Path', [Environment]::GetEnvironmentVariable('Path', 'User') + ";$cli", 'User')
# open a new terminal, then:
contextindex info
```

`contextindex info` komutu sürümü, veri dizinini, veritabanını ve kurulu modelleri JSON olarak yazdırır. Bir yükseltmeden sonra
`PATH` girdisini yeni klasöre göre değiştir (veya MCP yapılandırmanda mutlak yolu kullan).
PowerShell yerine ayarlar iletişim kutusunu kullanma ve `contextindex` komutu *not recognized* hatası verdiğinde yapılacaklar:
[CLI'yi kurma](../cli/install.md#windows).

## 5. Oturum açıldığında otomatik başlat {#5-start-automatically-at-sign-in}

`contextindex tray install`, ContextIndex'i her oturum açılışında bildirim alanında bir simgeyle başlatır. Yönetici hakkı gerektirmez ([CLI PATH'te](#4-put-the-cli-on-the-path)):

```powershell
contextindex tray install --start
```

Web ana bilgisayarı konsol penceresi olmadan senin hesabınla çalışır: veri dizini, anahtar halkası ve GPU, elle başlattığındakiyle aynıdır. Simgenin menüsü sunucunun durumunu ve sağlığını gösterir ve şunları sunar:

- **Sunucuyu durdur** / **Sunucuyu başlat**
- **Panoyu aç**
- **Kurulum belirtecini göster** (yeni kurulum; pencere bir kez kendiliğinden de açılır)
- **Bu simgeyi gizle**: sunucu çalışmaya devam eder; `contextindex tray` simgeyi yeniden gösterir

`contextindex tray status` çalışıp çalışmadığını ve oturum açılışında başlayıp başlamadığını gösterir, `contextindex tray uninstall` sunucuyu durdurur ve görevi siler. Yeni bir sürümü açtıktan sonra eskisiyle `tray uninstall`, yenisiyle `tray install` çalıştır.

## Windows hizmeti olarak çalıştırma {#run-as-a-windows-service}

Web sunucusu yerel olarak bir Windows hizmeti şeklinde çalışır: durumunu Hizmet Denetim Yöneticisi'ne bildirir,
içerik kökü olarak `ContextIndex.Web.exe` dosyasının klasörünü kullanır ve uyarılarla hataları Olay Günlüğü'ne de yazar. Arşivi
makine genelinde kullanılan bir klasöre (örneğin `C:\Program Files\ContextIndex`) aç, ardından **yönetici olarak açılmış** bir PowerShell'de şunu çalıştır:

```powershell
& "C:\Program Files\ContextIndex\contextindex-<version>-win-x64\cli\contextindex.exe" service install
contextindex service status
```

[`contextindex service install`](../cli/service.md) komutu `ContextIndex` hizmetini kaydeder (başlangıç türü *Otomatik (Gecikmeli Başlatma)*, hesap
*LocalService*, hatalardan sonra yeniden başlatma), veri dizini olarak `C:\ProgramData\ContextIndex` dizinini atar, Olay Günlüğü kaynağını kaydeder ve
hizmeti başlatır. Ayrıntılar, seçenekler ve güncellemeler: [Hizmet olarak çalıştırma](../administration/running-as-a-service.md#windows-service).

| Konu | Nedeni |
|---|---|
| Hizmetin **kendi veri dizini** vardır | Varsayılan veri dizini, işlemi çalıştıran hesaba aittir. Hizmet, senin `%LOCALAPPDATA%\ContextIndex` dizinin yerine `C:\ProgramData\ContextIndex` dizinini kullanır: ilk başlatılması, kendi ilk çalıştırma kurulumu olan yeni bir kurulumdur. Mevcut kurulumunu hizmet üzerinden sunmak için [Mevcut kurulum](../administration/running-as-a-service.md#existing-installation) bölümüne bak. |
| Aynı hesabı kalıcı olarak kullan | Windows'ta anahtar halkası, ContextIndex'i çalıştıran hesap için DPAPI ile korunur. Başka bir hesap bunun şifresini çözemez: kullanıcıların yeniden oturum açması gerekir; kaydedilmiş veritabanı parolaları ve yönetim veritabanının PostgreSQL bağlantısı okunamaz. |
| CLI'yi hizmetin veri diziniyle çalıştır | `contextindex --data C:\ProgramData\ContextIndex …`. Kayıtlı gizli bilgilere ihtiyaç duyan komutlar, hizmet hesabının anahtar halkasına ihtiyaç duyar; bunlar için web arayüzünü kullan. |
| Kaynak klasörler hizmet hesabı tarafından okunabilmelidir | *LocalService*, kullanıcı profilini okuyamaz ve ağ paylaşımlarını anonim olarak okur. Okuma erişimi ver (`icacls C:\repos /grant "NT AUTHORITY\LocalService:(OI)(CI)RX"`) veya `--account NetworkService` seçeneğini kullan. |
| Yapay zekâ sohbetinin CPU üzerinde çalışmasını bekle | Hizmetler masaüstü oturumu olmadan çalışır; GPU sürücüsünün Vulkan yükleyicisi bu ortamda çoğu zaman kullanılamaz (*The Vulkan driver could not be initialized*). |
| Günlükler | Uyarılar ve hatalar (tek seferlik kurulum token'ı dahil) Olay Görüntüleyicisi'nde bulunur: *Windows Günlükleri → Uygulama*, kaynak `ContextIndex`. |

Kişisel kurulum için [zamanlanmış görev](#5-start-automatically-at-sign-in) daha basittir ve veri dizinini ve
GPU'yu kullanmaya devam eder.

## Güvenlik duvarı ve ağ {#firewall-and-network}

Yerel modda ContextIndex yalnızca `127.0.0.1:5184` adresini dinler. Diğer bilgisayarlardan hiçbir şeye erişilemez ve Windows
bir güvenlik duvarı kuralı istemez.

**Başka bir port.** `--urls` seçeneğiyle başlat:

```powershell
.\ContextIndex.Web.exe --urls http://127.0.0.1:5185
```

veya `ASPNETCORE_URLS` ortam değişkenini ayarla. Port kullanımda ise başlatma, web sunucusundan gelen *address already in use* hatasıyla
başarısız olur; başka bir port seç.

**Diğer bilgisayarlardan erişim.** Bu işlem, kişisel kurulumu bir sunucuya dönüştürür. Gerçek bir ekip kurulumunu tercih et (HTTPS kullanan
bir ters proxy arkasında Merkezi mod, bkz. [Dağıtım modları](../administration/deployment-modes)). Yine de güvenilir bir
ağda denemek istersen:

1. Tüm arayüzleri dinle: `--urls http://0.0.0.0:5184`.
2. Diğer kullanıcıların kullandığı ana bilgisayar adına izin ver: Yerel modda yalnızca `localhost`, `127.0.0.1` ve `[::1]` kabul edilir, diğer tüm ana bilgisayar adları
   *400 Bad Request* yanıtı alır. `AllowedHosts` ayarını belirt, örneğin `$env:AllowedHosts = 'localhost;127.0.0.1;mypc.lan'`.
3. Güvenlik duvarında porta izin ver (yönetici olarak):
   `New-NetFirewallRule -DisplayName 'ContextIndex' -Direction Inbound -Protocol TCP -LocalPort 5184 -Action Allow -Profile Private`.
4. İlk çalıştırma kurulumu için konsoldaki veya günlükteki kurulum token'ı gerekir (hangi bilgisayardan erişildiğine bakılmaksızın); başka bir bilgisayardan oturum açma girişimleri de
   kilitleme sayacına dahil edilir (5 yanlış parola hesabı 15 dakika boyunca kilitler).

## Yapılandırma {#configuration}

Web arayüzünde bulunmayan ayarlar, yapılandırma anahtarlarıdır (bkz.
[yapılandırma başvurusu](../administration/configuration-reference)). Windows'ta bunları, ayırıcı olarak `__`
kullanarak **kullanıcı ortam değişkenleri** şeklinde ayarla:

```powershell
[Environment]::SetEnvironmentVariable('ContextIndex__DataDirectory', 'C:\ContextIndex\data', 'User')
```

Ortam değişkenleri yükseltmelerden sonra korunur ve web sunucusu **ve** CLI tarafından okunur. `web\appsettings.json` dosyası da web
sunucusu için çalışır, ancak her yeni sürümde değiştirilir ve CLI bu dosyayı okumaz.

## GPU sürücüleri {#gpu-drivers}

Yerel yapay zekâ sohbeti, her güncel GPU sürücüsünün kurduğu **Vulkan** üzerinden GPU kullanır (`C:\Windows\System32\vulkan-1.dll`). GPU
üreticinin (NVIDIA, AMD veya Intel) güncel sürücüsünü kur; CUDA veya başka bir SDK gerekmez. **Yapay zekâ → Yerel yapay zekâ modelleri** sayfası,
GPU'nun kullanılıp kullanılmadığını ve kullanılmıyorsa nedenini gösterir. Uzak Masaüstü oturumlarında ve GPU'ya erişimi olmayan hesaplarda CPU'ya geçilir. Bkz.
[GPU kullanılmıyor](../troubleshooting/gpu-not-used).

Sürüm arşivi, Windows'un DirectML bileşenini (Windows 11) kullanarak herhangi bir DirectX 12 GPU üzerinde **DirectML** aracılığıyla
embedding de üretir. Windows 10'da sistemin DirectML bileşeni çok eskidir: **Yapay zekâ → Modeller ve Embedding'ler → Donanım**, Microsoft'un yeniden dağıtılabilir DirectML paketini sunar (nuget.org veya
yansından bir kez yaklaşık 193 MB indirilir, veri dizininde yaklaşık 18 MB tutulur; `api.nuget.org` adresine giden HTTPS bağlantısı gerekir veya
`ContextIndex__Embeddings__DirectMlFeed` ayarını `off` değerine ayarla). Bkz. [Windows 10'da DirectML](../user-guide/models-and-embeddings#directml-on-windows-10).
Her GPU hatasında CPU'ya geçilir.

## Dosyalar ve klasörler {#files-and-folders}

| Yol | İçerik |
|---|---|
| `%LOCALAPPDATA%\Programs\ContextIndex\contextindex-<version>-win-x64\` | Program (arşivi açtığın konum) |
| `%LOCALAPPDATA%\ContextIndex\` | [Veri dizini](../administration/data-directory): veritabanları, anahtar halkası, modeller, yedekler |

ContextIndex kayıt defteri girdisi oluşturmaz ve `Program Files` konumuna hiçbir şey yazmaz. Bkz. [Kaldırma](./uninstall).

## Sorun giderme {#troubleshooting}

| Belirti | Neden | Çözüm |
|---|---|---|
| Konsol penceresi hemen kapanıyor | Başlatma hatası; mesaj pencereyle birlikte kaybolur. | Hatayı okumak için bir PowerShell penceresinden başlat. |
| *address already in use* | Başka bir program (veya ikinci bir ContextIndex) 5184 portunu kullanıyor. | Diğer işlemi durdur veya `--urls` seçeneğiyle başka bir port kullan. |
| Tarayıcı *400 Bad Request* gösteriyor | Sayfa, Yerel modda `localhost` veya `127.0.0.1` dışında bir ana bilgisayar adıyla açılmıştır. | `http://127.0.0.1:5184` adresini kullan veya `AllowedHosts` ayarını belirt. |
| `contextindex` komutu tanınmıyor | `cli` klasörü `PATH` üzerinde değildir veya terminal değişiklikten önce açılmıştır. | Klasörü ekle (4. adım) ve yeni bir terminal aç. |
| Başka bir hesaba geçtikten sonra herkesin yeniden oturum açması gerekiyor ve kayıtlı PostgreSQL parolaları çalışmıyor | Anahtar halkası Windows hesabına bağlıdır (DPAPI). | Aynı hesabı kullan veya parolaları yeniden gir. Bkz. [Yedekleme ve geri yükleme](./backup-and-restore#restore-on-another-machine). |

Daha fazlası: [Sorun giderme](../troubleshooting/).

## İlgili sayfalar {#related-pages}

- [Hızlı başlangıç](../getting-started/quick-start)
- [Yükseltme](./upgrading), [Yedekleme ve geri yükleme](./backup-and-restore), [Kaldırma](./uninstall)
- [Veri dizini](../administration/data-directory)

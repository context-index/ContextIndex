---
title: Hizmet olarak çalıştırma
description: "ContextIndex web barındırıcısını Windows hizmeti, systemd hizmeti veya launchd arka plan hizmeti olarak çalıştırma: barındırıcının bir hizmet yöneticisi altındaki davranışı, hizmetin veri dizini, güvenlik sıkılaştırması ve GPU erişimiyle systemd birimi, güncellemeler ve hizmetle birlikte CLI kullanımı."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Web barındırıcısı yerel olarak **Windows hizmeti**, **systemd hizmeti** ve **launchd arka plan hizmeti** (macOS) olarak çalışır.
Barındırıcı, Windows hizmetlerini ve systemd'yi algılar; konsoldan, Docker içinde, launchd tarafından veya testler tarafından
başlatıldığında konsol davranışını korur; launchd'nin gerektirdiği de budur (aşağıda).

| Platform | Kaydetme yöntemi | Sürüm arşivindeki örnek |
|---|---|---|
| Windows | Yönetici yetkileriyle açılmış bir terminalde [`contextindex service install`](../cli/service.md) | – |
| Linux (systemd) | root olarak [`contextindex service install`](../cli/service.md) veya örnek birimi elle yükleme | `contrib/systemd/contextindex.service` |
| macOS (launchd) | root olarak (`sudo`) [`contextindex service install`](../cli/service.md) veya örneği elle yükleme | `contrib/launchd/local.contextindex.plist` |
| Docker | Hizmet, kapsayıcının kendisidir: [Docker](../installation/docker.md) | – |

## Hizmet yöneticisi altında {#under-a-service-manager}

- **Windows hizmeti** (hizmet adı `ContextIndex`): barındırıcı, başlatma ve durdurma durumlarını Hizmet Denetim Yöneticisi'ne bildirir.
  İçerik kökü, hizmetin çalışma dizini olan `C:\Windows\System32` yerine `ContextIndex.Web.exe` dosyasının bulunduğu klasördür
  (`appsettings.json` dosyası ve statik dosyalar). Uyarılar ve hatalar, yeni kurulumun tek kullanımlık kurulum token'ı da dahil olmak üzere
  ([aşağıda](#the-setup-token-of-a-new-service)), Olay Günlüğü'ne de yazılır (*Windows Günlükleri → Uygulama*, kaynak `ContextIndex`;
  `service install` tarafından kaydedilir).
- **systemd** (`Type=notify`): barındırıcı, isteklere yanıt vermeye başladığında hazır olduğunu bildirir; bu nedenle `systemctl start` ve
  `systemctl enable --now` komutları bunu bekler. Kapanırken de `STOPPING` durumunu bildirir. Günlükleri, doğru önceliklerle journal'a yazılır
  (`journalctl -u contextindex -p warning` yalnızca uyarıları ve hataları gösterir).
- **launchd**: barındırıcı konsol yaşam döngüsünü korur. launchd onu `SIGTERM` ile durdurur (kontrollü biçimde, `ExitTimeOut` süresi olan
  45 saniye içinde), çıktısı özellik listesinde belirtilen günlük dosyasına yazılır ve ilk çalıştırma kurulumunun istediği yeniden başlatma
  işlemin içinde gerçekleşir.
- **Durdurma** (`sc.exe stop`, `systemctl stop`, `launchctl bootout`, sistemin kapanması) kontrollü biçimde gerçekleşir: barındırıcının 30 saniyelik kapanma zaman
  aşımı içinde, devam eden dizinleme çalışmaları *Kesintiye uğradı* durumuyla sonlanır ve kuyruktaki çalışmalar bir sonraki başlatma için
  kuyrukta kalır (birimdeki `TimeoutStopSec=45` ayarı bunun için süre tanır). Windows kapanırken bir hizmeti daha erken sonlandırabilir;
  devam etmekte olan çalışmalar bir sonraki başlatmada *Kesintiye uğradı* olarak işaretlenir.
- **İlk çalıştırma kurulumunun istediği yeniden başlatma** (veritabanını seçtikten sonra), işlemi `75` çıkış koduyla sonlandırır ve hizmet
  yöneticisi işlemi yeniden başlatır: Windows'ta *çökme dışındaki hatalarda hata eylemleri* etkinleştirilmiş kurtarma eylemleri
  (`sc.exe failureflag ContextIndex 1`), systemd altında ise `Restart=on-failure` aracılığıyla. `service install` ve örnek birim bu
  ayarları yapar. Bunlar olmadan kurulan bir hizmet bu adımdan sonra durmuş durumda kalır: yeniden başlat.

## Yeni hizmetin kurulum token'ı {#the-setup-token-of-a-new-service}

Yeni bir kurulum, aynı makinedeki bir tarayıcıda da kurulum sayfasında tek kullanımlık bir **kurulum token'ı** ister
([İlk çalıştırma kurulumu](../getting-started/first-run-setup#the-setup-token)). Hizmetin bakabileceğin bir konsolu yoktur; bu nedenle
token'ı günlüğünden oku:

| Hizmet yöneticisi | Token'ın bulunduğu yer |
|---|---|
| Windows hizmeti | Olay Görüntüleyicisi → *Windows Günlükleri → Uygulama*, kaynak `ContextIndex` (bir uyarı: `ContextIndex has no users yet. First-run setup token: …`) |
| systemd | `journalctl -u contextindex` |
| launchd | `sudo tail -f /Library/Logs/ContextIndex/contextindex.log` (özellik listesinin `StandardOutPath` içinde belirttiği dosya) |
| Docker | `docker logs <container>` veya `docker compose logs contextindex` |

Token 30 dakika geçerlidir. Yeni bir token için kurulum sayfasında <span class="ci-ui" data-key="SetupTokenRequest">Yeni token iste</span> seçeneğini seç
(token günlükte görünür) veya doğru kuruluma ulaşması için sunucuda **hizmet hesabı olarak**, hizmetin veri dizinini kullanarak
yeni bir token oluştur:

```bash
sudo -u contextindex /opt/contextindex/current/cli/contextindex setup-token --new --data /var/lib/contextindex   # Linux
sudo -u _contextindex /opt/contextindex/current/cli/contextindex setup-token --new --data "/Library/Application Support/ContextIndex"   # macOS
docker compose exec contextindex contextindex setup-token --new                                                  # Docker
```

Windows'ta, `ContextIndex__DataDirectory` değerini hizmetin veri dizini olarak ayarlayıp bu dizini okuyabilen bir hesapla
`contextindex setup-token --new` komutunu çalıştır. Ya da yöneticiyi tarayıcı olmadan oluştur: `contextindex setup-admin <user>`
(yöneticinin kurtarma kodlarını bir kez yazdırır). Ayrıntılar: [Parola kurtarma → Kurulum token'ı](./password-recovery#the-setup-token).

## Hizmetin veri dizini {#data-directory-of-a-service}

Yapılandırma yapılmadığında [veri dizini](./data-directory.md), işlemin çalıştığı **hesaba** ait bir klasördür:
`%LOCALAPPDATA%\ContextIndex` (Windows), `~/.local/share/contextindex` (Linux) veya `~/Library/Application Support/ContextIndex` (macOS).
Hizmet başka bir hesap olarak çalışır (Windows: *LocalService*; Linux: `contextindex` sistem kullanıcısı; macOS: `_contextindex` sistem
kullanıcısı); bu nedenle varsayılan dizini
farklı bir klasör (`C:\Windows\ServiceProfiles\LocalService\AppData\Local\ContextIndex`, sistem kullanıcısının ev dizini) olur ve
**yeni, boş bir kurulum** içerir: etkileşimli olarak oluşturduğun projeleri, kullanıcıları ve ayarları içermez. Bu nedenle:

- `service install`, systemd örneği ve launchd örneği veri dizinini her zaman açıkça ayarlar (`ContextIndex__DataDirectory`):
  Windows'ta `%ProgramData%\ContextIndex`, Linux'ta `/var/lib/contextindex`, macOS'ta `/Library/Application Support/ContextIndex`
  (`--data <dir>` ile başka bir dizin seçilir).
- `service install`, bu dizinin zaten bir kurulum içerip içermediğini belirtir. Bu dizin bir kurulum içermiyorsa ancak hesabının
  varsayılan veri dizini içeriyorsa hizmetin senin kurulumunu **kullanmayacağını** bildirir.
- Yapılandırılmış bir veri dizini olmadan çalışan hizmet, her başlatmada bir uyarı kaydeder (Olay Günlüğü veya journal). Kullandığı
  dizini belirtir ve orada yeni, boş bir kurulum oluşturulup oluşturulmadığını bildirir.

### Mevcut kurulum {#existing-installation}

Etkileşimli olarak oluşturduğun kurulumu sunmaya devam etmek için hizmeti kendi hesabın altında kendi veri dizininle çalıştır
veya kurulumu hizmetin veri dizinine taşı.

**Kendi hesabın:**

- **Windows:** `contextindex service install --data "$env:LOCALAPPDATA\ContextIndex" --no-start` komutunu çalıştır (PowerShell,
  yönetici yetkileriyle), ardından `services.msc` içindeki hizmetin *Oturum Aç* sekmesinde hesabını ayarla (bu işlem
  *Hizmet olarak oturum aç* hakkını da verir) ve hizmeti başlat. Daha önce başlatma: bu klasörün anahtar halkasını yalnızca
  senin hesabın okuyabilir.
- **Linux:** `sudo contextindex service install --user <you> --data /home/<you>/.local/share/contextindex --web …`. Birim,
  `ProtectHome=read-only` ayarına rağmen bu klasörü yazılabilir tutar.
- **macOS:** `sudo contextindex service install --user <you> --data "/Users/<you>/Library/Application Support/ContextIndex" --web …`;
  arka plan hizmeti bu durumda oturum açılmadan da senin hesabınla çalışır. Ya da oturumun açıkken senin hesabınla çalışan bir launch
  aracısı kullan ([aşağıda](#launch-agent)).

**Taşıma:** etkileşimli barındırıcıyı durdur ve veri dizininin tamamını hizmetin veri dizinine kopyala. Linux:

```bash
sudo cp -a ~/.local/share/contextindex/. /var/lib/contextindex/ && sudo chown -R contextindex: /var/lib/contextindex
```

macOS:

```bash
sudo cp -a ~/Library/Application\ Support/ContextIndex/. "/Library/Application Support/ContextIndex/" && sudo chown -R _contextindex:_contextindex "/Library/Application Support/ContextIndex"
```

Windows'ta anahtar halkası (`keys\`), onu oluşturan hesap için DPAPI ile şifrelenir; bu nedenle başka bir hesaba kopyalandıktan sonra
kullanıcıların yeniden oturum açması ve kayıtlı veritabanı bağlayıcısı parolalarının yeniden girilmesi gerekir. Bir Data Protection
sertifikası (`ContextIndex__DataProtection__CertificatePath`) kullanıldığında anahtar halkası tüm platformlarda klasörle birlikte taşınır.

### Hizmetle birlikte CLI kullanımı {#the-cli-next-to-a-service}

Bir hizmet kurulumuna yönelik CLI komutları, hizmetin veri dizinini gerektirir: `contextindex --data <service data directory> …`.
Linux'ta ve macOS'ta yeni dosyaların hizmet kullanıcısına ait olması için komutları bu kullanıcı olarak çalıştır:

```bash
sudo -u contextindex /opt/contextindex/current/cli/contextindex --data /var/lib/contextindex info                                # Linux
sudo -u _contextindex /opt/contextindex/current/cli/contextindex --data "/Library/Application Support/ContextIndex" info      # macOS
```

Windows'ta anahtar halkası hizmet hesabına aittir; kayıtlı gizli bilgilerle ilgili tüm işlemler için web arayüzünü kullan.
Bkz. [CLI başvurusu](../cli/index.md#the-data-directory).

## Windows hizmeti {#windows-service}

Sürüm arşivini makine genelinde kullanılan bir klasöre çıkardıktan sonra (hizmet hesabı kullanıcı profillerinin içindeki klasörleri
okuyamaz), **yönetici yetkileriyle açılmış** bir terminalde (*Yönetici olarak çalıştır*; bu yetki olmadan komut durur ve nedenini belirtir):

```powershell
& "C:\Program Files\ContextIndex\contextindex-1.2.3-win-x64\cli\contextindex.exe" service install
contextindex service status       # state, start type, account, executable, data directory, Event Log source (exit code 0 = running)
contextindex service uninstall    # stops it (gracefully) and removes it; the data directory is kept
```

`service install`, `cli\` klasörünün yanındaki `web\ContextIndex.Web.exe` dosyasını kullanır (başka bir dosya için `--web <path>`) ve:

1. veri dizinini (`--data`, varsayılan `C:\ProgramData\ContextIndex`) yalnızca SYSTEM, Administrators ve hizmet hesabının erişebileceği
   şekilde oluşturur (mevcut bir dizin izinlerini korur ve hizmet hesabı eklenir);
2. hizmeti `sc.exe create` ile kaydeder: başlangıç türü *Otomatik (Gecikmeli Başlatma)*, hesap `NT AUTHORITY\LocalService` (`--account
   NetworkService` veya `LocalSystem`; kullanıcı hesabı daha sonra `services.msc` içindeki *Oturum Aç* sekmesinden ayarlanır) ve kurtarma
   eylemleri: 5 sn, 30 sn ve ardından her 60 sn sonra yeniden başlatma
   (`sc.exe failure ContextIndex reset= 86400 actions= restart/5000/restart/30000/restart/60000`,
   `sc.exe failureflag ContextIndex 1`);
3. hizmet ortamını `ContextIndex__DataDirectory=<data directory>` olarak ayarlar (hizmetin `Environment` kayıt defteri değeri);
4. `ContextIndex` Olay Günlüğü kaynağını kaydeder ve hizmeti başlatır.

Diğer ayarlar aynı `Environment` değerine (her satırda bir `NAME=value`, örneğin `ASPNETCORE_URLS=http://127.0.0.1:5200`) veya
`web\appsettings.json` dosyasına yazılır.

- **Ağ paylaşımları.** *LocalService* ağa anonim olarak erişir; ağ paylaşımındaki kaynak klasörler için `--account NetworkService`
  (bilgisayar hesabı) veya bir kullanıcı hesabı gerekir.
- Tüm kullanıcılar tarafından okunamayan **yerel kaynak klasörler** için hizmet hesabına okuma erişimi verilmelidir:
  `icacls C:\repos /grant "NT AUTHORITY\LocalService:(OI)(CI)RX"`.
- **Güncelleme:** yeni sürümü kendi klasörüne çıkar, ardından

  ```powershell
  sc.exe stop ContextIndex
  sc.exe config ContextIndex binPath= "\"C:\Program Files\ContextIndex\contextindex-1.2.4-win-x64\web\ContextIndex.Web.exe\""
  sc.exe start ContextIndex
  ```

## Linux (systemd) {#linux-systemd}

Her sürümü kendi klasörüne çıkar ve `/opt/contextindex/current` bağlantısının kullanılan sürümü göstermesini sağla, ardından root olarak:

```bash
sudo ln -sfn /opt/contextindex/contextindex-1.2.3-linux-x64 /opt/contextindex/current
sudo /opt/contextindex/current/cli/contextindex service install --web /opt/contextindex/current/web/ContextIndex.Web
contextindex service status                 # or: systemctl status contextindex
journalctl -u contextindex -f               # the log, with the one-time setup token of a new installation
sudo -u contextindex /opt/contextindex/current/cli/contextindex setup-token --new --data /var/lib/contextindex   # a new setup token
sudo /opt/contextindex/current/cli/contextindex service uninstall
```

`service install`, mevcut değilse `contextindex` sistem kullanıcısını oluşturur (başka bir kullanıcı için `--user`; `useradd --system`,
oturum açma kabuğu yoktur), kullanıcıyı `render` grubuna ekler (GPU erişimi, aşağıya bak; `render` olmayan sistemlerde `video`),
veri dizinini oluşturur (`--data`, varsayılan `/var/lib/contextindex`, mod `0700`), örnek birimden bu kurulumun yollarıyla
`/etc/systemd/system/contextindex.service` dosyasını yazar ve `systemctl daemon-reload` ile `systemctl enable --now contextindex.service`
komutlarını çalıştırır. root yetkileri olmadan birimi geçerli klasöre yazar ve bu komutları `sudo` ile çalıştırılmak üzere yazdırır.
Yukarıdaki gibi `--web` seçeneğine `current` bağlantısını ver: bu seçenek olmadan birim, CLI'nin çalıştığı sürüme özgü klasörü gösterir.

**Güncelleme:** yeni sürümü çıkar, bağlantıyı değiştir, `sudo systemctl restart contextindex` komutunu çalıştır.

### Birim {#the-unit}

`contrib/systemd/contextindex.service` elle de yüklenebilir; yorumlarında komutlar listelenmiştir. Başlıca ayarları:

| Ayar | Gerekçe |
|---|---|
| `Type=notify` | Barındırıcı hazır olduğunu ve kapandığını bildirir. |
| `User=contextindex`, `Group=contextindex` | Oturum açma kabuğu olmayan, hizmete ayrılmış bir sistem kullanıcısı. |
| `WorkingDirectory=/opt/contextindex/current/web`, `ExecStart=/opt/contextindex/current/web/ContextIndex.Web` | Kullanılan sürümün web barındırıcısı. |
| `Environment=ContextIndex__DataDirectory=/var/lib/contextindex` | Her zaman açıkça belirtilir ([yukarıya](#data-directory-of-a-service) bak). |
| `StateDirectory=contextindex`, `StateDirectoryMode=0700` | systemd, hizmet kullanıcısı için veri dizinini oluşturur. |
| `CacheDirectory=contextindex`, `Environment=XDG_CACHE_HOME=/var/cache/contextindex` | Yerel kitaplıkların önbellekleri; örneğin yapay zekâ sohbetinin Vulkan gölgelendirici önbelleği. |
| `Restart=on-failure`, `RestartSec=5` | Çökmeden sonra ve ilk çalıştırma kurulumunun istediği yeniden başlatmada yeniden başlatır. |
| `TimeoutStopSec=45` | Kontrollü 30 saniyelik kapanma için süre tanır. |

**Güvenlik sıkılaştırması:** `NoNewPrivileges`, veri dizinini gösteren `ReadWritePaths=` ile `ProtectSystem=strict`, `ProtectHome=read-only`,
`PrivateTmp`, `UMask=0077`, hiçbir yetenek yok (`CapabilityBoundingSet=`), `ProtectKernelTunables`, `ProtectKernelModules`,
`ProtectKernelLogs`, `ProtectControlGroups`, `ProtectHostname`, `RestrictNamespaces`, `RestrictRealtime`, `RestrictSUIDSGID`,
`LockPersonality` ve `RestrictAddressFamilies=AF_UNIX AF_INET AF_INET6 AF_NETLINK`. `systemd-analyze security contextindex` buna
3.8, *OK* değerlendirmesini verir.

Diğer ayarlar `Environment=` satırlarına yazılır; PostgreSQL bağlantı dizesi gibi gizli bilgiler, yalnızca root kullanıcısının
okuyabileceği bir `EnvironmentFile=` dosyasında yer almalıdır (birimde yorum satırı olarak `EnvironmentFile=-/etc/contextindex/contextindex.env`
bulunur). Değişiklikten sonra: `sudo systemctl daemon-reload && sudo systemctl restart contextindex`.

- **Kaynak klasörler** hizmet kullanıcısı tarafından okunabilmelidir: uygun izinlerle `/srv/...` kullan veya kullanıcıya erişim ver
  (`setfacl -R -m u:contextindex:rX /srv/repos`). Ev dizinleri bu kullanıcı için salt okunur kalır ve genellikle özeldir (mod `0750`).
- **Port ve mod:** `Environment=ASPNETCORE_URLS=http://127.0.0.1:5200`, `Environment=ContextIndex__DeploymentMode=Central`, …
  (bkz. [Dağıtım modları](./deployment-modes.mdx)).
- **Aynı makinedeki PostgreSQL:** `[Unit]` bölümüne `After=postgresql.service` ekle.

### GPU erişimi {#gpu-access}

Yapay zekâ sohbeti, yerel modelleri Vulkan üzerinden GPU'da çalıştırır ([GPU kullanılmıyor](../troubleshooting/gpu-not-used.mdx)).
Birim, `/dev/dri` ve `/dev/nvidia*` cihazlarını gizleyecek olan `PrivateDevices=`, `ProtectClock=` (eski systemd sürümleri bunu bir cihaz
izin listesiyle uygular) veya `DevicePolicy=` ayarlarını ve `MemoryDenyWriteExecute=` ayarını bilerek **kullanmaz**
(.NET JIT derleyicisi bu ayarın kapalı olmasını gerektirir).

- Hizmet kullanıcısı, render düğümlerinin sahibi olan gruba üye olmalıdır: genellikle `render`, eski sistemlerde `video` (`ls -l /dev/dri`;
  `sudo usermod -aG render contextindex` veya grup varsa birimde `SupplementaryGroups=render`). `service install` bunu yapar.
- NVIDIA'nın tescilli sürücüsü, normalde tüm kullanıcıların erişebildiği `/dev/nvidia*` cihazlarını kullanır.
- Yine de cihazları kısıtlarsan (`DevicePolicy=closed`), GPU'ya açıkça izin ver:

  ```ini
  DeviceAllow=char-drm rw
  DeviceAllow=/dev/nvidiactl rw
  DeviceAllow=/dev/nvidia0 rw
  DeviceAllow=/dev/nvidia-uvm rw
  ```

## macOS (launchd) {#macos-launchd}

Her sürümü kendi klasörüne çıkar ve `/opt/contextindex/current` bağlantısının kullanılan sürümü göstermesini sağla, ardından:

```bash
sudo ln -sfn /opt/contextindex/contextindex-1.2.3-osx-arm64 /opt/contextindex/current
sudo /opt/contextindex/current/cli/contextindex service install --web /opt/contextindex/current/web/ContextIndex.Web
contextindex service status                                   # or: launchctl print system/local.contextindex
sudo tail -f /Library/Logs/ContextIndex/contextindex.log      # the log, with the one-time setup token of a new installation
sudo /opt/contextindex/current/cli/contextindex service uninstall
```

`service install` root yetkisi gerektirir (bu yetki olmadan durur ve nedenini belirtir). Mevcut değilse gizli `_contextindex` sistem
kullanıcısını `dscl` ile oluşturur (başka bir kullanıcı için `--user`; aynı adlı bir grup, oturum açma kabuğu yok, parola yok), veri dizinini
(`--data`, varsayılan `/Library/Application Support/ContextIndex`, mod `0700`) ve `/Library/Logs/ContextIndex/contextindex.log` günlük
dosyasını oluşturur (yalnızca hizmet kullanıcısı tarafından okunabilir, root'a ait bir klasörde), örnekten bu kurulumun yollarıyla
`/Library/LaunchDaemons/local.contextindex.plist` dosyasını yazar ve `launchctl enable` ile `launchctl bootstrap system …` komutlarını
çalıştırır. Arka plan hizmeti, oturum açılmadan bilgisayarla birlikte başlar. Yukarıdaki gibi `--web` seçeneğine `current` bağlantısını
ver: bu seçenek olmadan özellik listesi, CLI'nin çalıştığı sürüme özgü klasörü gösterir.

**Güncelleme:** yeni sürümü çıkar, bağlantıyı değiştir, `sudo launchctl kickstart -k system/local.contextindex` komutunu çalıştır.

### Özellik listesi {#the-property-list}

`contrib/launchd/local.contextindex.plist` elle de yüklenebilir; yorumlarında komutlar listelenmiştir (kullanıcının mevcut olması gerekir).
Başlıca anahtarları:

| Anahtar | Gerekçe |
|---|---|
| `Label` `local.contextindex` | `launchctl` için arka plan hizmetinin adı (`--name` bunu `local.<name>` olarak değiştirir). |
| `ProgramArguments`, `WorkingDirectory` | Kullanılan sürümün web barındırıcısı (`/opt/contextindex/current/web`). |
| `UserName`, `GroupName` `_contextindex` | Oturum açma kabuğu olmayan gizli bir sistem kullanıcısı. |
| `EnvironmentVariables`: `ContextIndex__DataDirectory` | Her zaman açıkça belirtilir ([yukarıya](#data-directory-of-a-service) bak). |
| `EnvironmentVariables`: `PATH` | launchd'nin kendi `PATH` değeri Homebrew klasörlerini içermez; bu değer, Homebrew ile kurulan Git'i bulur. |
| `Umask` `63` (`0077`) | Yeni dosyalar yalnızca hizmet kullanıcısı tarafından okunabilir. |
| `RunAtLoad`, `SuccessfulExit` `false` ile `KeepAlive` | Bilgisayarla birlikte başlar ve çökmeden veya sıfırdan farklı bir çıkış kodundan sonra (uygulama içi güncellemeden sonraki `75` çıkış kodu dahil) yeniden başlatır; normal bir durdurmadan sonra başlatmaz. |
| `ExitTimeOut` `45` | Kontrollü 30 saniyelik kapanma için süre tanır. |
| `StandardOutPath`, `StandardErrorPath` | Günlük dosyası. |

Diğer ayarlar `EnvironmentVariables` içine yazılır (örneğin `ASPNETCORE_URLS`). Değişiklikten sonra:
`sudo launchctl bootout system/local.contextindex`, ardından `sudo launchctl bootstrap system /Library/LaunchDaemons/local.contextindex.plist`.

- **Kaynak klasörler** hizmet kullanıcısı tarafından okunabilmelidir (örneğin `sudo chmod -R +a "_contextindex allow read,list,search,readattr,file_inherit,directory_inherit" /path/to/repos`).
  macOS ayrıca Masaüstü, Belgeler, İndirilenler, iCloud Drive ve harici birimleri korur: arka plan hizmeti, `ContextIndex.Web` için *Tam Disk
  Erişimi* olmadan bunları okuyamaz (*Sistem Ayarları → Gizlilik ve Güvenlik*). Arka plan hizmetinin dizinlediği depoları başka bir yerde,
  örneğin `/Users/Shared` veya `/opt` altında tut.
- **GPU:** yapay zekâ sohbeti Apple Silicon'da Metal kullanır; herhangi bir grup üyeliği gerekmez.

### Launch aracısı {#launch-agent}

ContextIndex'i oturumun açıkken **senin** kullanıcın olarak çalıştırmak için (senin veri dizinin, senin depoların, ayrı bir kullanıcı
olmadan) bunun yerine bir launch aracısı yaz: [Oturum açıldığında başlat (launchd)](../installation/macos.md#4-start-at-login-launchd).
`contextindex service` yalnızca arka plan hizmetini yönetir.

## Hizmet yerine: bildirim alanı simgesi (Windows) {#tray-icon}

Windows hizmeti simge gösteremez: masaüstü olmayan bir oturumda çalışır. Birinin üzerinde çalıştığı bilgisayarda seçenek [`contextindex tray`](../cli/reference.mdx#tray) komutudur: web ana bilgisayarı oturum açmış kullanıcının normal bir işlemi olarak çalışır, oturum açılışında başlar ve bildirim alanındaki simgesinden durdurulup başlatılır ([nasıl kurulur](../installation/windows.md#5-start-automatically-at-sign-in)). Yalnızca oturumun açıkken çalışır ve kendi veri dizinini kullanır. Masaüstü oturumu olmayan bir sunucu için hizmeti kur.

## İlgili sayfalar {#related-pages}

- [contextindex service](../cli/service.md): komut, seçenekleri, çıktısı ve çıkış kodları.
- [Veri dizini](./data-directory.md) ve [Dağıtım modları](./deployment-modes.mdx).
- [Windows](../installation/windows.md), [Linux](../installation/linux.md) ve [macOS](../installation/macos.md) kurulumu.
- [Yükseltme](../installation/upgrading.md).

---
title: "contextindex service"
description: "Web sunucusunu Windows hizmeti, systemd hizmeti veya launchd arka plan hizmeti olarak kaydetme, kaldırma ve durumunu gösterme: seçenekler, her adımın yaptığı işlemler, çıktı, veri dizini notları ve çıkış kodları."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

`contextindex service`, bir sürüm arşivinin **web sunucusunu** işletim sistemi hizmeti olarak kaydeder, kaldırır ve
durumunu gösterir. **Windows hizmetleri**, **systemd** (Linux) ve **launchd** (macOS) ile çalışır.

```text
contextindex service install [--web <path>] [--data <dir>] [--name <name>] [--account LocalService|NetworkService|LocalSystem]
                             [--user <user>] [--no-start]
contextindex service uninstall [--name <name>]
contextindex service status [--name <name>]
```

Diğer komutlardan farklı olarak `service` hiçbir veritabanını açmaz ve kendine ait bir veri dizini gerektirmez. İşletim sisteminin araçlarını
(`sc.exe`, kayıt defteri, `useradd`, `systemctl`, `dscl`, `launchctl`) çalıştırır. Hizmetin çalışmaya başladıktan sonra yaptığı işlemler ve varsayılanların
dayandığı veri dizini kuralları [Hizmet olarak çalıştırma](../administration/running-as-a-service.md) sayfasındadır.

## Seçenekler {#options}

| Seçenek | Etkisi | Varsayılan |
|---|---|---|
| `--web <path>` | Hizmetin başlattığı web sunucusunun yürütülebilir dosyası. | Bu CLI'nin ait olduğu sürüm arşivinin `cli/` klasörünün yanındaki `web/ContextIndex.Web[.exe]` |
| `--data <dir>` | Hizmetin ortamında açıkça ayarlanan veri dizini (`ContextIndex__DataDirectory`). | Windows `%ProgramData%\ContextIndex` (`C:\ProgramData\ContextIndex`); Linux `/var/lib/contextindex`; macOS `/Library/Application Support/ContextIndex` |
| `--name <name>` | Hizmetin adı. systemd birimi, bu adın küçük harfli biçimidir; launchd etiketi ise `local.` ile bu adın küçük harfli biçimidir. | `ContextIndex` (birim `contextindex.service`, etiket `local.contextindex`) |
| `--account <account>` | Windows: hizmet hesabı, `LocalService`, `NetworkService` veya `LocalSystem`. | `LocalService` |
| `--user <user>` | Linux ve macOS: hizmete ayrılmış sistem kullanıcısı (yoksa oluşturulur). | Linux `contextindex`; macOS `_contextindex` |
| `--no-start` | Örneğin önce hesabını değiştirmek için hizmeti başlatmadan kaydeder (ve etkinleştirir). | hizmet başlatılır |

`--data`, her komutta kullanılabilen genel seçenektir; `service install` için bu CLI çağrısının üzerinde çalıştığı veri dizinini değil,
**hizmetin** veri dizinini belirtir. Başka herhangi bir seçenek hataya neden olur (bkz. [Bağımsız değişkenler ve seçenekler](./index.md#arguments-and-options)). `contextindex service`
komutu `install`, `uninstall` veya `status` olmadan çalıştırıldığında yukarıdaki kullanım bilgisini yazdırır ve `2` çıkış koduyla sonlanır.

## Windows {#windows}

Komutu **yönetici yetkileriyle** açılmış bir terminalde çalıştırın (*Yönetici olarak çalıştır*). Yönetici hakları olmadan `install` ve `uninstall` şu mesajla durur:
<span class="ci-msg">error: Installing a Windows service requires administrator rights. Run this command in an elevated terminal (Run as
administrator).</span> (veya <span class="ci-msg">Removing a Windows service …</span>). Sürüm arşivini `C:\Program Files\ContextIndex` gibi makine genelinde erişilebilen
bir klasöre çıkarın: hizmet hesabı genellikle kullanıcı profilinin içindeki klasörleri okuyamaz ve komut,
web sunucusu `C:\Users\` altında olduğunda uyarı verir.

```powershell
& "C:\Program Files\ContextIndex\contextindex-1.2.3-win-x64\cli\contextindex.exe" service install
contextindex service status
contextindex service uninstall
```

### install {#windows-install}

1. **Veri dizini** (`--data`, varsayılan `C:\ProgramData\ContextIndex`), yalnızca SYSTEM, Administrators ve
   hizmet hesabının erişebileceği şekilde oluşturulur. Mevcut bir dizinin izinleri korunur ve hizmet hesabı eklenir. Kullanıcı profilinin
   içindeki bir veri dizini değiştirilmez: komut, hizmetin başlatılmadan önce bu kullanıcı hesabıyla çalışacak şekilde ayarlanması gerektiğini belirtir (`services.msc`, *Oturum Aç* sekmesi).
2. **Hizmet**, `sc.exe create` ile kaydedilir: başlangıç türü *Otomatik (Gecikmeli Başlatma)*, hesap `NT AUTHORITY\LocalService`
   (veya `--account` ile belirtilen hesap) ve **kurtarma eylemleri**: 5 saniye, 30 saniye ve ardından her 60 saniye sonra yeniden başlatma; hata
   sayısının bir gün sonra sıfırlanması; hata bildiren çıkış kodlarında da bu eylemlerin uygulanması (`sc.exe failure … reset= 86400 actions= restart/5000/restart/30000/restart/60000`
   ve `sc.exe failureflag … 1`).
3. Hizmetin **ortamına** `ContextIndex__DataDirectory=<data directory>` eklenir (hizmetin kayıt defterindeki
   `Environment` değeri).
4. **Olay Günlüğü kaynağı** `ContextIndex` (*Uygulama* günlüğü) kaydedilir; böylece uyarılar ve hatalar Olay Görüntüleyicisi'nde görünür.
5. `--no-start` verilmediyse **hizmet başlatılır**.

```text
Installed the Windows service 'ContextIndex': C:\Program Files\ContextIndex\contextindex-1.2.3-win-x64\web\ContextIndex.Web.exe
  account NT AUTHORITY\LocalService, start automatic (delayed), restarts after failures, data directory C:\ProgramData\ContextIndex
  logs: Event Viewer > Windows Logs > Application, source ContextIndex (warnings and errors)
Started. Open http://127.0.0.1:5184 (default address) to complete the first-run setup of a new installation.
```

Aynı ada sahip bir hizmet zaten varsa: <span class="ci-msg">error: A service named 'ContextIndex' already exists. Remove it first:
contextindex service uninstall</span>. Kaydedilen ancak başlatılamayan bir hizmet,
<span class="ci-msg">error: the service was installed but did not start: …</span> mesajını ve *Uygulama* günlüğünü (`ContextIndex` ve `.NET Runtime`
kaynakları) kontrol etme ve hizmeti `sc.exe start ContextIndex` ile başlatma önerisini yazdırır.

### uninstall {#windows-uninstall}

Hizmeti durdurur (düzgün biçimde: devam eden dizinleme çalışmaları *Kesintiye uğradı* durumuyla sonlanır), `sc.exe delete` ile siler ve
başka bir ContextIndex hizmeti kullanmıyorsa Olay Günlüğü kaynağını kaldırır. Önceden kaydedilmiş olaylar *Uygulama* günlüğünde kalır ve **veri dizini
korunur**: <span class="ci-msg">The data directory C:\ProgramData\ContextIndex was kept; delete it yourself if it is no longer needed.</span>

### status {#windows-status}

```text
Service 'ContextIndex': Running
  start:          automatic (delayed)
  account:        NT AUTHORITY\LocalService
  executable:     "C:\Program Files\ContextIndex\contextindex-1.2.3-win-x64\web\ContextIndex.Web.exe"
  data directory: C:\ProgramData\ContextIndex
  Event Log:      source ContextIndex (Application)
```

`status` yönetici yetkileri gerektirmez. Değişken olmadan kaydedilmiş bir hizmet için `data directory: not configured (the service account's
default)` gösterilir.

## Linux (systemd) {#linux}

Komut **root** olarak çalıştırıldığında hizmeti kurar ve başlatır. root yetkileri olmadan birim dosyasını geçerli klasöre yazar ve
`sudo` ile çalıştırılacak komutları yazdırır:

```text
Wrote /home/ada/contextindex.service. Installing a systemd service needs root; run:
  sudo useradd --system --user-group --home-dir /var/lib/contextindex --no-create-home --shell /usr/sbin/nologin contextindex
  sudo usermod --append --groups render contextindex
  sudo install -d -m 0700 -o contextindex -g contextindex /var/lib/contextindex
  sudo install -m 0644 /home/ada/contextindex.service /etc/systemd/system/contextindex.service
  sudo systemctl daemon-reload
  sudo systemctl enable --now contextindex.service
Then: systemctl status contextindex.service; journalctl -u contextindex.service -f (the log shows the one-time setup token of a new installation).
```

`--web` ile sabit bir yol belirtin; örneğin [önerilen dizin düzenindeki](../administration/running-as-a-service.md#linux-systemd) `current` bağlantısını:
bu seçenek olmadan birim, CLI'nin çalıştığı sürüm numaralı klasörü gösterir ve güncelleme için yeni bir birim gerekir.

```bash
sudo /opt/contextindex/current/cli/contextindex service install --web /opt/contextindex/current/web/ContextIndex.Web
contextindex service status
sudo /opt/contextindex/current/cli/contextindex service uninstall
```

### install {#linux-install}

1. **Hizmet kullanıcısı** `contextindex` (veya `--user` ile belirtilen kullanıcı) yoksa oluşturulur: kendi grubuna sahip, oturum açma kabuğu olmayan
   ve ev dizini olarak veri dizinini kullanan bir sistem kullanıcısı (`useradd --system`).
2. **GPU erişimi:** kullanıcı, yapay zekâ sohbetinin Vulkan arka ucunun kullandığı GPU işleme düğümlerinin sahibi olan
   `render` grubuna (bu grubun bulunmadığı sistemlerde `video` grubuna) eklenir.
3. **Veri dizini** (`--data`, varsayılan `/var/lib/contextindex`), hizmet kullanıcısı için `0700` izinleriyle oluşturulur. Veri dizini
   mevcut bir kullanıcının ev dizininin içindeyse üst klasörler o kullanıcı için oluşturulur.
4. **Birim** `/etc/systemd/system/contextindex.service`, sürüm arşivindeki örnek birimden
   (`contrib/systemd/contextindex.service`), bu kurulumun web sunucusu, kullanıcısı, grubu ve veri diziniyle yazılır. Veri dizini
   `/var/lib/contextindex` dışında bir konumdaysa birimin `ReadWritePaths=` ayarı bu dizini belirtir; böylece `ProtectHome=read-only` ayarına rağmen dizin yazılabilir kalır.
5. `systemctl daemon-reload` ve `systemctl enable --now contextindex.service` çalıştırılır (`--no-start` ile: yalnızca `enable`). Her komut
   başında `+` ile yazdırılır.

```text
Installed and started contextindex.service as user 'contextindex' with the data directory /var/lib/contextindex.
Log: journalctl -u contextindex.service -f. Open http://127.0.0.1:5184 (default address) to complete the first-run setup of a new installation.
```

Komut, systemd çalışmıyorsa (<span class="ci-msg">error: systemd is not running on this machine. Run the web host
directly or under your init system (docs/DEPLOYMENT.md).</span>), birim zaten varsa (<span class="ci-msg">error:
/etc/systemd/system/contextindex.service already exists. Remove the service first: contextindex service uninstall</span>) ve bir
`systemctl` adımı başarısız olursa durur (adımı ve çıkış kodunu belirtir; `systemctl status` ve `journalctl -xeu` komutlarını önerir).
Web sunucusu `/home` veya `/root` altındaysa uyarı verir; hizmet kullanıcısı bu konumlarda dosyayı okuyamayabilir.

### uninstall {#linux-uninstall}

root olarak: `systemctl disable --now contextindex.service`, `rm -f /etc/systemd/system/contextindex.service` ve
`systemctl daemon-reload` çalıştırılır. **Hizmet kullanıcısı ve veri
dizini korunur** (artık gerekmediğinde `userdel` ve `rm -r` ile kaldırın). root yetkileri olmadan
`sudo` ile çalıştırılacak komutları yazdırır.

### status {#linux-status}

```text
Service contextindex.service: active (running)
  enabled:        enabled
  unit file:      /etc/systemd/system/contextindex.service
  user:           contextindex
  main process:   48213 (last exit status 0, restarts 0)
  data directory: /var/lib/contextindex
  log:            journalctl -u contextindex.service
```

`status` root yetkileri gerektirmez.

## macOS (launchd) {#macos}

Komut **root** yetkisi gerektirir: `sudo` ile çalıştırın. root yetkisi olmadan `install` ve `uninstall` şu mesajla durur:
<span class="ci-msg">error: Installing a launchd daemon needs root. Run: sudo contextindex service install (with the same options).</span>
(veya <span class="ci-msg">Removing a launchd daemon needs root. …</span>) ve hiçbir şey yazmaz. Sürüm arşivini `/opt/contextindex`
altına çıkarın ve `--web` seçeneğine [önerilen dizin düzenindeki](../administration/running-as-a-service.md#macos-launchd) `current` bağlantısını verin:
hizmet kullanıcısı ev klasörünüzün içindeki klasörleri okuyamaz ve komut, web sunucusu `/Users` altında olduğunda uyarı verir.

```bash
sudo /opt/contextindex/current/cli/contextindex service install --web /opt/contextindex/current/web/ContextIndex.Web
contextindex service status
sudo /opt/contextindex/current/cli/contextindex service uninstall
```

### install {#macos-install}

1. **Hizmet kullanıcısı** `_contextindex` (veya `--user` ile belirtilen kullanıcı) yoksa `dscl` ile oluşturulur: aynı adlı ve aynı kimlikli
   (500'ün altındaki en yüksek boş kimlik) bir grubu olan, oturum açma kabuğu (`/usr/bin/false`) ve parolası olmayan, ev dizini
   olarak veri dizinini kullanan gizli bir sistem kullanıcısı.
2. **Veri dizini** (`--data`, varsayılan `/Library/Application Support/ContextIndex`), hizmet kullanıcısı için `0700` izinleriyle oluşturulur.
   Veri dizini mevcut bir kullanıcının ev dizininin içindeyse üst klasörler o kullanıcı için oluşturulur.
3. **Günlük dosyası** `/Library/Logs/ContextIndex/contextindex.log`, root'a ait bir klasörde yalnızca hizmet kullanıcısı için (`0600` izinleriyle)
   oluşturulur. Yeni bir kurulumun tek kullanımlık kurulum token'ı da dahil olmak üzere barındırıcının konsol çıktısını alır.
4. **Arka plan hizmeti** `/Library/LaunchDaemons/local.contextindex.plist`, sürüm arşivindeki örnekten
   (`contrib/launchd/local.contextindex.plist`), bu kurulumun web sunucusu, kullanıcısı, grubu, veri dizini ve günlük dosyasıyla yazılır.
5. `launchctl enable system/local.contextindex` ve `launchctl bootstrap system /Library/LaunchDaemons/local.contextindex.plist` çalıştırılır;
   bu, hizmeti başlatır (`--no-start` ile: yalnızca `enable`; arka plan hizmeti bu durumda bir sonraki sistem açılışında başlar). Her komut
   başında `+` ile yazdırılır.

```text
Installed and started the launchd daemon local.contextindex as user '_contextindex' with the data directory /Library/Application Support/ContextIndex.
Log: sudo tail -f /Library/Logs/ContextIndex/contextindex.log. Open http://127.0.0.1:5184 (default address) to complete the first-run setup of a new installation.
```

Komut, özellik listesi zaten varsa (<span class="ci-msg">error: /Library/LaunchDaemons/local.contextindex.plist
already exists. Remove the service first: contextindex service uninstall</span>) ve bir adım başarısız olursa durur (adımı ve çıkış
kodunu belirtir; `launchctl print system/local.contextindex` komutunu ve günlük dosyasını önerir).

### uninstall {#macos-uninstall}

`launchctl bootout system/local.contextindex` (arka plan hizmetini düzgün biçimde durdurur ve bitmesini bekler) ve
`rm -f /Library/LaunchDaemons/local.contextindex.plist` çalıştırılır. **Hizmet kullanıcısı, veri dizini ve günlük korunur** (artık
gerekmediğinde `dscl . -delete /Users/_contextindex`, `dscl . -delete /Groups/_contextindex` ve `rm -r` ile kaldırın).

### status {#macos-status}

```text
Service local.contextindex: running
  property list:  /Library/LaunchDaemons/local.contextindex.plist
  user:           _contextindex
  executable:     /opt/contextindex/current/web/ContextIndex.Web
  main process:   48213 (last exit code (never exited))
  data directory: /Library/Application Support/ContextIndex
  log:            /Library/Logs/ContextIndex/contextindex.log
```

`status` root yetkileri gerektirmez. Kurulu ancak yüklenmemiş bir arka plan hizmeti (`--no-start` sonrasında) `not loaded` olarak gösterilir.

## Hizmetin hangi kurulumu kullanıma sunduğu {#which-installation}

Hizmet hiçbir zaman **sizin** kullanıcı hesabınızın veri dizinini kullanmaz. `install`, hizmetin veri dizininde ne bulacağını belirtir:

- <span class="ci-msg">The data directory … already contains a ContextIndex installation; the service serves it.</span> Windows'ta
  bu klasörün anahtar halkasının, onu oluşturan hesap için DPAPI ile şifrelendiği de belirtilir: bu hesap hizmet hesabı değilse
  kullanıcıların yeniden oturum açması ve kaydedilmiş veritabanı bağlayıcısı parolalarının yeniden girilmesi gerekir.
- <span class="ci-msg">The service uses the data directory …. It contains no installation yet: the first start creates a new one with
  its own first-run setup.</span> Kendi hesabınızın varsayılan veri dizininde bir kurulum varsa sonraki satırda bu belirtilir:
  <span class="ci-msg">Your user account's installation in … is NOT used by the service.</span>

Etkileşimli olarak oluşturduğunuz kurulumu kullanıma sunmak için hizmeti kendi hesabınız altında, kendi veri dizininizle çalıştırın veya
kurulumu taşıyın: [Mevcut kurulum](../administration/running-as-a-service.md#existing-installation).

## Çıkış kodları {#exit-codes}

| Kod | `install`, `uninstall` | `status` |
|---|---|---|
| `0` | Tamamlandı (kaldırılacak bir şey olmadığında da) | Hizmet çalışıyor (systemd: `active`; launchd: `running`) |
| `2` | Bir `error:` satırı nedenini belirtir: yönetici hakları veya root yetkisi (macOS) yok, hizmet zaten var, web sunucusu bulunamadı, systemd çalışmıyor, bir adım başarısız oldu | Durum okunamadı |
| `3` | – | Kurulu, ancak çalışmıyor |
| `4` | – | Kurulu değil |

`status` çıkış kodları, `systemctl status` ve LSB kurallarına uyar; böylece betikler bunları doğrudan denetleyebilir.

## İlgili sayfalar {#related-pages}

- [Hizmet olarak çalıştırma](../administration/running-as-a-service.md): hizmet yöneticisi entegrasyonu, veri dizini kuralları,
  systemd birimi ve güvenlik önlemleri, GPU erişimi ve launchd arka plan hizmeti.
- [Veri dizini](../administration/data-directory.md).
- [Windows](../installation/windows.md), [Linux](../installation/linux.md) ve [macOS](../installation/macos.md) kurulumu.
- [CLI başvurusu](./index.md).

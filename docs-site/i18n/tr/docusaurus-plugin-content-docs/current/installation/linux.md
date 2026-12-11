---
title: "Linux'ta kurulum"
description: "ContextIndex'i Linux x64 veya ARM64 üzerinde sürüm arşivinden kurun: paketler, indirme ve doğrulama, kendi kullanıcısı olan bir systemd hizmeti, ters proxy, GPU sürücüleri ve veri dizini."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Bu sayfada sürüm arşivini **Linux x64 veya ARM64** üzerinde kuracaksınız: önce kişisel kullanımınız için, ardından bir sunucu için **systemd hizmeti** olarak.
Komutlarda Debian ve Ubuntu paket adları kullanılır; diğer dağıtımlarda aynı paketler benzer adlarla bulunur.

## Gereksinimler {#requirements}

| Paket | Gerekli olduğu işlev | Kurulum |
|---|---|---|
| ICU | .NET (her zaman) | Neredeyse her dağıtımda bulunur (`libicu*`) |
| `libgomp1` | Yerel yapay zekâ sohbeti (llama.cpp için OpenMP çalışma zamanı) | `sudo apt install libgomp1` |
| `git` | Git bilgilerini kullanan dizinleme (isteğe bağlı, önerilir) | `sudo apt install git` |
| `libvulkan1` ve bir GPU sürücüsü | Yerel yapay zekâ sohbetinin GPU ile hızlandırılması, **yalnızca x64** (isteğe bağlı) | `sudo apt install libvulkan1 mesa-vulkan-drivers` (AMD, Intel) veya NVIDIA sürücüsü |

Arşivler glibc tabanlı dağıtımlar için derlenmiştir. Sürüm arşivleri Alpine ve diğer musl tabanlı dağıtımları desteklemez
(bu dağıtımlarda [Docker görüntüsünü](./docker) kullanın). ARM64 üzerinde yerel yapay zekâ sohbeti yalnızca CPU üzerinde çalışır.

```bash
sudo apt update
sudo apt install libgomp1 git
```

## Kurulum paketi (hizmet için önerilir) {#installer-package}

**deb** (Debian, Ubuntu) ve **rpm** (Fedora, RHEL ve uyumlu dağıtımlar) paketleri ContextIndex'i tek adımda bir systemd hizmeti olarak kurar.
ContextIndex'i sürekli sunan bir makine için doğru seçimdir. Aşağıdaki 1 ile 3 arasındaki adımlar arşivi anlatır.

| Paket | Dağıtımlar | Mimariler |
|---|---|---|
| `contextindex-0.9.0-beta.4-linux-x64.deb`, `contextindex-0.9.0-beta.4-linux-arm64.deb` | Debian 12 ve Ubuntu (test edildi) ile uyumlu olanlar | x86-64, ARM64 |
| `contextindex-0.9.0-beta.4-linux-x64.rpm`, `contextindex-0.9.0-beta.4-linux-arm64.rpm` | Fedora ve AlmaLinux 9 (test edildi), RHEL 9 ve uyumlu olanlar | x86-64, ARM64 |

Paketler systemd gerektirir ve kitaplıklarını bağımlılık olarak bildirir (paket yöneticisi bunları kurar); GPU kitaplıkları yalnızca
önerilir. **Sınırlama:** `linux-arm64` üzerinde yerel yapay zekâ sohbeti glibc 2.38 gerektirir (llama.cpp kitaplıkları); Debian 12 veya RHEL 9 ve türevleri gibi
daha eski bir glibc'de yalnızca yerel sohbet modelleri yüklenemez, geri kalan her şey çalışır.

1. Dağıtımınıza ve mimarinize uygun paketi ve `SHA256SUMS.txt` dosyasını projenin GitHub Releases sayfasından indirin ve dosyayı
   denetleyin ([İndirmeyi doğrulama](./verify-download)):

   ```bash
   sha256sum -c SHA256SUMS.txt --ignore-missing
   ```

2. Paket yöneticisiyle kurun. Debian ve Ubuntu:

   ```bash
   sudo apt install ./contextindex-0.9.0-beta.4-linux-x64.deb      # linux-arm64.deb on ARM64
   ```

   Fedora, RHEL ve uyumlu dağıtımlar:

   ```bash
   sudo dnf install ./contextindex-0.9.0-beta.4-linux-x64.rpm      # linux-arm64.rpm on ARM64
   ```

3. Hizmeti denetleyin ve yeni bir kurulumun tek kullanımlık kurulum belirtecini günlükten (journal) okuyun:

   ```bash
   contextindex service status
   sudo journalctl -u contextindex -f
   ```

4. **http://127.0.0.1:5184** adresini açın ve [ilk çalıştırma kurulumunu](../getting-started/first-run-setup) tamamlayın.

| Ne | Nerede |
|---|---|
| Program | `/opt/contextindex` (arşivin içeriği) |
| CLI | `/usr/bin/contextindex` |
| Hizmet | `contextindex.service`, `contextindex` sistem kullanıcısı tarafından çalıştırılır, `contextindex service install` tarafından oluşturulur ve başlatılır; sistem açılışında başlar |
| Veri dizini | `/var/lib/contextindex` (kip `0700`), `~/.local/share/contextindex` değil |
| Günlük ve kurulum belirteci | `journalctl -u contextindex` |

systemd çalışmıyorsa (örneğin bir kapsayıcı imajı oluşturulurken) paket yalnızca dosyaları kurar ve web sunucusunu nasıl başlatacağınızı ya da daha sonra
`sudo contextindex service install` komutunu nasıl çalıştıracağınızı yazar. Birim dosyası, sertleştirmesi ve GPU erişimi,
[Sunucu olarak kurulum](#3-install-as-a-server-systemd-system-service) ve
[Hizmet olarak çalıştırma](../administration/running-as-a-service.md#linux-systemd) bölümlerindekiyle aynıdır.

**Yükseltme:** yeni sürümün paketini aynı komutla kurun; dosyalar değiştirilir ve hizmet yeniden başlar (durdurduğunuz veya devre dışı bıraktığınız
bir hizmet Debian ve Ubuntu'da öyle kalır). [Yükseltme](./upgrading#installer-packages) adımları anlatır.

**Kaldırma:**

```bash
sudo apt remove contextindex      # Debian, Ubuntu
sudo dnf remove contextindex      # Fedora, RHEL and compatible
```

Bu işlem hizmeti ve programı durdurup kaldırır. `contextindex` sistem kullanıcısı ve `/var/lib/contextindex` veri dizini
`apt purge` ile bile her zaman korunur: artık gerekmiyorsa kendiniz silin ([Kaldırma](./uninstall)).

## 1. İndirin ve doğrulayın {#1-download-and-verify}

Projenin GitHub Releases sayfasından `contextindex-<version>-linux-x64.tar.gz` (veya `linux-arm64`) ve `SHA256SUMS.txt` dosyalarını indirin, ardından:

```bash
sha256sum -c SHA256SUMS.txt --ignore-missing
# contextindex-<version>-linux-x64.tar.gz: OK
gh attestation verify contextindex-<version>-linux-x64.tar.gz --repo context-index/ContextIndex   # optional: build provenance
```

Önerilir: `SHA256SUMS.txt` dosyasının imzasını cosign ile denetleyin ([İndirilen bir dosyayı doğrulama](./verify-download#signature)).

## 2. Kişisel kullanımınız için kurun {#2-install-for-your-own-use}

```bash
mkdir -p ~/.local/opt
tar -xzf contextindex-<version>-linux-x64.tar.gz -C ~/.local/opt
~/.local/opt/contextindex-<version>-linux-x64/web/ContextIndex.Web
```

Günlük, veri dizinini ve adresi gösterir:

```text
info: ContextIndex.Startup[0]
      ContextIndex data directory: /home/<you>/.local/share/contextindex; database: Sqlite (default); deployment mode: Local
info: Microsoft.Hosting.Lifetime[14]
      Now listening on: http://127.0.0.1:5184
```

**http://127.0.0.1:5184** adresini açın ve [ilk çalıştırma kurulumunu](../getting-started/first-run-setup) tamamlayın. <kbd>Ctrl</kbd>+<kbd>C</kbd>
ContextIndex'i durdurur.

Kodlama ajanları ve terminal için CLI aracını `PATH` ortam değişkeninde belirtilen bir konuma yerleştirin:

```bash
ln -sf ~/.local/opt/contextindex-<version>-linux-x64/cli/contextindex ~/.local/bin/contextindex
contextindex info
```

`~/.local/bin` klasörü `PATH` üzerinde değilse, tüm hesaplar için bir bağlantı ve *command not found* hatası: [CLI'yi kurma](../cli/install.md#linux).

### Oturum açıldığında başlatma (systemd kullanıcı hizmeti) {#start-at-sign-in-systemd-user-service}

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

Kullanıcı hizmeti, hesabınız altında veri dizininizi (`~/.local/share/contextindex`) kullanarak çalışır ve
lingering etkinleştirilmediği sürece (`loginctl enable-linger $USER`) oturumu kapattığınızda durur.

## 3. Sunucu olarak kurun (systemd sistem hizmeti) {#3-install-as-a-server-systemd-system-service}

Web barındırıcısı systemd ile bütünleşir (`Type=notify`: hazır olma ve kapanma durumlarını bildirir, günlükleri öncelikleriyle birlikte sistem günlüğüne yazar).
[`contextindex service install`](../cli/service.md) komutu, arşivdeki güvenliği sıkılaştırılmış örnek birim dosyasını
(`contrib/systemd/contextindex.service`) kullanarak hizmeti kurar. Bu düzen programı, verileri ve yapılandırmayı ayrı tutar:

| Yol | İçerik |
|---|---|
| `/opt/contextindex/contextindex-<version>-linux-x64/` | Program; her sürüm için bir klasör |
| `/opt/contextindex/current` | Kullanılan sürüme yönelik sembolik bağlantı |
| `/var/lib/contextindex/` | Hizmet kullanıcısına ait veri dizini (izin modu `0700`) |
| `/etc/systemd/system/contextindex.service` | Birim dosyası |
| `/etc/contextindex/contextindex.env` | İsteğe bağlı: yalnızca root tarafından okunabilen, gizli bilgiler içeren ayarlar (ortam değişkenleri) |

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

`service install` komutu, `contextindex` sistem kullanıcısını oluşturur (oturum açma kabuğu olmadan), GPU için `render` grubuna ekler,
`/var/lib/contextindex` dizinini oluşturur, bu yolları içeren birim dosyasını yazar ve `systemctl enable --now` komutunu çalıştırır. `sudo` olmadan çalıştırıldığında birim dosyasını
geçerli klasöre yazar ve çalıştırılacak komutları görüntüler. Birim dosyası veri dizinini açıkça ayarlar
(`Environment=ContextIndex__DataDirectory=/var/lib/contextindex`), bir hata sonrasında barındırıcıyı yeniden başlatır ve GPU'yu gizlemeden güvenliğini sıkılaştırır
(`ProtectSystem=strict`, `ProtectHome=read-only`, capability yetkileri olmadan, …). Birim dosyası, güvenliğinin sıkılaştırılması,
GPU erişimi ve güncellemeler hakkında her şey: [Hizmet olarak çalıştırma](../administration/running-as-a-service.md#linux-systemd).

:::warning[Hizmetin kendi veri dizini vardır]

Hizmet, hesabınızın `~/.local/share/contextindex` dizini yerine `/var/lib/contextindex` dizinini kullanır: ilk başlatıldığında kendi
ilk çalıştırma kurulumuna sahip **yeni bir kurulum** olur. Daha önce oluşturduğunuz bir kurulumu hizmet üzerinden sunmak için
[Mevcut kurulum](../administration/running-as-a-service.md#existing-installation) bölümüne bakın.

:::

Diğer ayarlar birim dosyasına `Environment=` satırları olarak (`sudo systemctl edit contextindex`), gizli bilgiler ise
yalnızca root tarafından okunabilen bir ortam dosyasına eklenir:

```bash
sudo install -d -m 0700 /etc/contextindex
sudo install -m 0600 /dev/null /etc/contextindex/contextindex.env
sudoedit /etc/contextindex/contextindex.env      # NAME=value lines, for example the PostgreSQL connection string
sudo systemctl edit contextindex                 # add: [Service] EnvironmentFile=/etc/contextindex/contextindex.env
sudo systemctl restart contextindex
```

Hizmet, `127.0.0.1:5184` adresinde dinler; başka bir bilgisayardan erişmek için bir SSH tüneli (`ssh -L 5184:127.0.0.1:5184 server`) ve
tarayıcınızda `http://127.0.0.1:5184` adresini kullanın. İlk çalıştırma kurulumu için gereken kurulum token'ı sistem günlüğündedir
(`sudo journalctl -u contextindex | grep 'setup token'`); yenisini oluşturmak için:
`sudo -u contextindex /opt/contextindex/current/cli/contextindex setup-token --new --data /var/lib/contextindex`. Alternatif olarak
yöneticiyi tarayıcı kullanmadan oluşturun:

```bash
sudo -u contextindex env CONTEXTINDEX_ADMIN_PASSWORD='<password>' \
  /opt/contextindex/current/cli/contextindex --data /var/lib/contextindex setup-admin admin
```

:::warning[CLI aracını hizmet kullanıcısı olarak çalıştırın]

CLI, hizmetle aynı veri dizinini, aynı veritabanını ve aynı anahtar halkasını kullanmalıdır. **Yalnızca ortam
değişkenlerini** (ve `--data` seçeneğini) okur; `appsettings.json` dosyasını veya birim dosyasını okumaz. Hizmetin veri dizinini (ve
kullanıyorsanız `contextindex.env` dosyasındaki değişkenleri) belirterek hizmet kullanıcısı olarak çalıştırın; örneğin:
`sudo -u contextindex /opt/contextindex/current/cli/contextindex --data /var/lib/contextindex info`.

:::

### Anahtar halkasını koruyun {#protect-the-key-ring}

Linux'ta `<data>/keys` dizinindeki anahtar halkası (kaydedilmiş veritabanı parolalarını, `database.json` dosyasındaki PostgreSQL bağlantısını, OAuth
anahtarlarını ve oturum açma çerezlerini şifreler), ContextIndex'e bir sertifika sağlamadığınız sürece **şifrelenmeden** saklanır. ContextIndex,
veri dizininin ve `keys/` dizininin izinlerini `0700` olarak ayarlar. Sunucuda bir PFX sertifikası ekleyin:

```bash
ContextIndex__DataProtection__CertificatePath=/etc/contextindex/dataprotection.pfx
ContextIndex__DataProtection__CertificatePassword=<password>
```

Sertifikayı yedeklerinizle birlikte saklayın: sertifika olmadan geri yüklenen anahtar halkası okunamaz.

### Ekip sunucusu: ters proxy arkasında Merkezi mod {#a-team-server-central-mode-behind-a-reverse-proxy}

Ekip kullanımı için ContextIndex, HTTPS bağlantısını sonlandıran bir ters proxy arkasında **Merkezi modda** çalışır. `contextindex.env` dosyasına (veya
birim dosyasına `Environment=` satırları olarak) ekleyin:

```bash
ContextIndex__DeploymentMode=Central
ContextIndex__PublicBaseUrl=https://contextindex.example.org
ContextIndex__AllowedSourceRoots__0=/srv/sources
ContextIndex__TrustedProxies__0=127.0.0.1
ContextIndex__AllowInsecureHttp=true          # only because the proxy talks plain HTTP to ContextIndex on the same machine
AllowedHosts=contextindex.example.org
ASPNETCORE_URLS=http://127.0.0.1:5184
```

- **Merkezi mod**, yalnızca `AllowedSourceRoots` altında bulunan klasörleri dizinler ve kökler yapılandırılana kadar tüm yerel yolları reddeder.
  Depoları, `contextindex` kullanıcısının okuyabileceği şekilde buraya yerleştirin.
- **Proxy**, WebSocket bağlantılarını iletmelidir (web arayüzü canlı bir bağlantıyı açık tutar). Bir nginx örneği:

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

Ardından PostgreSQL'i seçin ([pgvector ile PostgreSQL](./postgresql)), tek oturum açmayı ve proje izinlerini yapılandırın.
Merkezi modun ayrıntıları [Dağıtım modları](../administration/deployment-modes) ve [Güvenliği sıkılaştırma](../administration/security-hardening) sayfalarındadır.

## Diğer kullanıcıların Git depoları {#git-repositories-of-other-users}

Git, başka bir işletim sistemi kullanıcısına ait bir depoda çalışmayı reddeder (*dubious ownership*). Hizmet kullanıcısı
kendisine ait olmayan depoları dizinlediğinde, bu depolar için Git bilgilerini kullanan dizinleme çalışmaz: çalışma ağacı klasörü bu durumda düz dosyalar olarak okunur (dal, commit ve commit edilmemiş değişiklik işaretleri olmadan) ve Git modu <span class="ci-ui" data-key="GitModeRef">Dal / etiket / commit</span> olan bir klasörün dizinlenmesi başarısız olur.
Hizmet kullanıcısını depoların sahibi yapın (veya depoları bu kullanıcıyla klonlayın) ya da **yalnızca güvenilir depolar için** hizmette
`CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES=true` ayarını yapın (bu durumda Git'in sahiplik denetimi ContextIndex için devre dışı bırakılır).

## GPU hızlandırması {#gpu-acceleration}

NVIDIA Container Toolkit varsayılan olarak `compute,utility` kullanır. Bu yüzden NVIDIA Vulkan sürücüsü ve bildirim dosyası (ICD) eksik olsa bile `nvidia-smi` GPU’yu görebilir. Yerel sohbet ve WebGPU ile üretilen gömmeler bu sürücüyü gerektirir. Kapsayıcıyı oluştururken `docker run` komutuna `--gpus all -e NVIDIA_DRIVER_CAPABILITIES=compute,utility,graphics` seçeneklerini ekleyin. Kaggle’da veya sürücü yeteneklerini sabitleyen bir Kubernetes kümesinde, kullanılabiliyorsa NVIDIA hızlandırma paketini (CUDA) seçin.

**Linux x64** üzerinde yerel yapay zekâ sohbeti, Vulkan aracılığıyla NVIDIA, AMD ve Intel GPU'larını kullanabilir:

```bash
sudo apt install libvulkan1 mesa-vulkan-drivers vulkan-tools   # AMD and Intel (Mesa)
# NVIDIA: install the proprietary driver of your distribution (it includes its Vulkan driver), plus libvulkan1
vulkaninfo --summary                                            # lists the devices Vulkan sees
```

Vulkan 1.2 veya üzerini destekleyen bir GPU gerekir; llvmpipe gibi yazılımsal işleyiciler kullanılmaz. Sistem hizmetinin GPU
cihaz düğümlerine erişmesi gerekir: hizmet kullanıcısı, bunların sahibi olan grupta bulunmalıdır; bu grup genellikle `render` (eski sistemlerde: `video`) grubudur; `service install` komutu kullanıcıyı bu gruba ekler.
Birim dosyası, GPU'yu gizleyecek ayarları (`PrivateDevices=`, `ProtectClock=`, `DevicePolicy=`) kullanmaz;
[GPU erişimi](../administration/running-as-a-service.md#gpu-access) bölümüne bakın. ARM64 üzerinde
sohbet CPU üzerinde çalışır. [GPU kullanılmıyor](../troubleshooting/gpu-not-used) sayfasına bakın.

## Dosyalar ve klasörler {#files-and-folders}

| Yol | İçerik |
|---|---|
| Arşivi çıkardığınız konum | Program |
| `~/.local/share/contextindex` (veya `$XDG_DATA_HOME/contextindex` ya da `ContextIndex__DataDirectory`) | [Veri dizini](../administration/data-directory) |
| Sistem günlüğü (`journalctl`) veya terminaliniz | Günlük: ContextIndex bunu yalnızca konsola yazar |

## Sorun giderme {#troubleshooting}

| Belirti | Neden | Çözüm |
|---|---|---|
| `Couldn't find a valid ICU package installed on the system.` | ICU eksik. | Dağıtımınızın ICU paketini (`libicu*`) kurun. |
| Yapay zekâ sohbeti bir modeli yükleyemiyor: *the native llama.cpp runtime could not be loaded on this platform* | `libgomp1` eksik. | `sudo apt install libgomp1` komutunu çalıştırın, ContextIndex'i yeniden başlatın. |
| *address already in use* | 5184 portu kullanımda. | Diğer işlemi durdurun veya `ASPNETCORE_URLS=http://127.0.0.1:<port>` ayarını yapın. |
| Hizmet kullanıcısı bir kaynak klasörü okuyamıyor | Dosya izinleri. | `contextindex` kullanıcısına okuma erişimi (ve klasörlerde yürütme izni) verin veya kullanıcıyı sahip gruba ekleyin. |
| İzleme modu büyük depolardaki değişikliklere tepki vermiyor | Çekirdeğin inotify sınırlarına ulaşıldı. Proje sayfası bir uyarı gösterir, yöneticiler `indexing.watch_failed` bildirimini alır ve mesajda `fs.inotify.max_user_watches` ve `fs.inotify.max_user_instances` adları belirtilir. | Her iki sınırı da yükseltin (`sysctl`, [İzleme modu durdu](../troubleshooting/indexing-problems#watch-failed) bölümüne bakın) veya *Aralık* modunu kullanın. |
| Hizmet boş bir kurulumla başlıyor | Hesabınızın veri dizini yerine kendi veri dizinini, `/var/lib/contextindex`, kullanır. | [Mevcut kurulum](../administration/running-as-a-service.md#existing-installation) bölümüne bakın. |
| Geri yükleme veya taşıma sonrasında herkesin yeniden oturum açması gerekiyor | Anahtar halkası eksik veya değiştirilmiş. | `keys/` dizinini veritabanlarıyla (ve kullanıyorsanız sertifikayla) birlikte geri yükleyin. |

Daha fazlası: [Sorun giderme](../troubleshooting/).

## İlgili sayfalar {#related-pages}

- [Docker ve Docker Compose](./docker)
- [Yükseltme](./upgrading), [Yedekleme ve geri yükleme](./backup-and-restore), [Kaldırma](./uninstall)
- [Dağıtım modları](../administration/deployment-modes)

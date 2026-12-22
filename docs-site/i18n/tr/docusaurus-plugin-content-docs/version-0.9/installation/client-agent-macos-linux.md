---
title: "macOS ve Linux için istemci aracı paketleri"
description: "İstemci aracını macOS paketiyle veya Debian ve RPM paketleriyle kurun, her kullanıcı için arka planda çalıştırın ve bir MDM (Jamf Pro, Intune) veya bir filo yönetim aracı (Ansible) ile dağıtın."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

[İstemci aracı](./client-agent) sayfasında açıklanan arşivlerin yanı sıra her sürüm, macOS ve Linux için istemci aracının yükleyici
paketlerini de içerir. Bu paketler aracı bilgisayarın tüm kullanıcıları için kurar, her kullanıcının oturumunda arka planda başlatır ve
BT ekibinin tüm kullanıcılar için bir kez belirlediği bir **makine yapılandırmasını** okur. Her kullanıcı bilgisayarı yine kendi
hesabına bağlar; bir paketin kurduğu hiçbir şey başka bir kullanıcının klasörlerini okuyamaz.

| Platform | Paket | Kurulanlar |
|---|---|---|
| macOS (Apple Silicon; Intel: `osx-x64`) | `contextindex-agent-<version>-osx-arm64.pkg`, `…-osx-x64.pkg` | `/usr/local/contextindex-agent/`, `/usr/local/bin/contextindex-agent` komutu, `/Library/LaunchAgents/local.contextindex.agent.plist` LaunchAgent'ı |
| Debian, Ubuntu (x64, ARM64) | `contextindex-agent-<version>-linux-x64.deb`, `…-linux-arm64.deb` | `/usr/bin/contextindex-agent`, systemd kullanıcı birimi `contextindex-agent.service`, `/etc/contextindex-agent/agent.json` |
| Fedora, RHEL, AlmaLinux, Rocky Linux (x64, ARM64) | `contextindex-agent-<version>-linux-x64.rpm`, `…-linux-arm64.rpm` | Debian paketiyle aynı |

İndirilen dosyayı önce sürümdeki `SHA256SUMS.txt` ile kontrol edin ([İndirilen bir dosyayı doğrulama](./verify-download)). Paketlerin
kurulumu yönetici hakları gerektirir; aracın kendisi ise her zaman oturum açmış kullanıcı olarak çalışır, asla root olarak çalışmaz.

## macOS {#macos}

Bir Intel Mac'te `contextindex-agent-<version>-osx-x64.pkg` paketini kullanın; diğer her şey aynıdır.

```bash
sudo installer -pkg contextindex-agent-<version>-osx-arm64.pkg -target /
contextindex-agent --version
```

Paket bir Apple Developer ID ile imzalanmamıştır ve yürütülebilir dosya ad hoc olarak imzalanmıştır. `sudo installer`, bir MDM ve
`curl` ile yapılan indirmeler paketi soru sormadan kurar. Bir tarayıcıyla indirilip Finder'da açılan paket ilk seferde Gatekeeper
tarafından engellenir: paketi sağ tıklayıp **Aç** ile açın veya önce karantina işaretini
`xattr -d com.apple.quarantine contextindex-agent-<version>-osx-arm64.pkg` komutuyla kaldırın ([macOS Gatekeeper](./verify-download#macos-gatekeeper)).

Kurulumdan sonra araç her kullanıcının oturumunda çalışır (oturum açıldığında başlar; kurulum sırasında oturum açmış olan kullanıcılar
için hemen başlar). Bir kullanıcı bilgisayarı bağlayana kadar araç kaydı bekler. Ardından her kullanıcı bir kez şunu çalıştırır:

```bash
contextindex-agent enroll https://contextindex.example.org     # panodaki kayıt kodunu sorar
contextindex-agent add ~/src/my-app
```

**Paketin yanındaki ayarlar dosyası.** Paketle aynı klasörde `contextindex-agent.json` adlı bir dosya bulunduğunda kurulum, bu dosyanın
ayarlarını makine yapılandırmasına alır. Dosya `agent.json` biçimini kullanır (bkz. [Ayarlar](#settings)); isteğe bağlı bir
`enrollmentCode`, bilgisayarı kurulum sırasında ekranda oturum açmış olan kullanıcı için bağlar ve asla bir dosyaya yazılmaz. Bir kod
yalnızca bir kez ve yalnızca oluşturulduğu hesap için çalışır; bu nedenle onu yalnızca tek bir bilgisayar için kullanın, birkaç kişiye
dağıttığınız bir dosyaya asla koymayın:

```json
{ "server": "https://contextindex.example.org", "enrollmentCode": "XXXX-XXXX-XXXX" }
```

**Kaldırma.** Cihazın sunucudan da kaybolması gerekiyorsa önce her kullanıcı olarak `contextindex-agent logout` komutunu çalıştırın (veya
cihazı daha sonra panoda iptal edin), ardından:

```bash
sudo /usr/local/contextindex-agent/uninstall.sh                                  # makine yapılandırmasını korur
sudo /usr/local/contextindex-agent/uninstall.sh --remove-machine-configuration   # onu da siler
```

Kaldırma betiği bir kullanıcının verilerini asla silmez: kayıt, durum ve günlükler her kullanıcının ana klasöründe kalır (yollar
[İstemci aracı](./client-agent#settings) sayfasındadır).

## Debian ve Ubuntu {#debian}

```bash
sudo apt install ./contextindex-agent-<version>-linux-x64.deb
contextindex-agent --version
```

## Fedora, RHEL ve uyumlu dağıtımlar {#rpm}

```bash
sudo dnf install ./contextindex-agent-<version>-linux-x64.rpm
contextindex-agent --version
```

### Linux paketleri ne yapar {#linux-background}

- systemd kullanıcı birimi `contextindex-agent.service` (`/usr/lib/systemd/user` içinde), ilk kurulumda **tüm kullanıcılar için
  etkinleştirilir** (`systemctl --global enable`). Her kullanıcının bir sonraki oturum açışında, kurulum sırasında oturum açmış olan
  kullanıcılar için ise hemen başlar. Kullanıcının haklarıyla çalışır ve günlüğünü journal'a ve `~/.local/state/contextindex-agent/logs`
  klasörüne yazar.
- Aracın herkes için başlamasını önlemek için `sudo systemctl --global disable contextindex-agent.service` komutunu çalıştırın;
  güncellemeler bu kararı korur. Tek bir kullanıcı aracı `systemctl --user disable --now contextindex-agent.service` ile kapatır.
- Araç, bir kullanıcı oturumu kapattığında da eşitlemeyi yalnızca lingering etkinse sürdürür (`sudo loginctl enable-linger <user>`).
- `/etc/contextindex-agent/agent.json`, paketin bir yapılandırma dosyasıdır: güncellemeler değişikliklerinizin üzerine asla yazmaz.
- Güncellemeler, çalışan araçları yeni yürütülebilir dosyayla yeniden başlatır. Paketi kaldırmak (`apt remove`, `dnf remove`) araçları
  durdurur ve yürütülebilir dosyayı ve birimi kaldırır; `apt purge` ayrıca `/etc/contextindex-agent` klasörünü de siler. Hiçbir paket
  adımı bir kullanıcının verilerine dokunmaz.

## Linux ve macOS'te simge {#tray-icon}

Paketler `/etc/xdg/autostart/contextindex-agent-tray.desktop` XDG otomatik başlatma girdisini ekler; böylece
[sistem tepsisi simgesi](./client-agent#tray-icon) bir sonraki masaüstü oturumunda görünür; `autostart install` aynı girdiyi kurulu
çalıştırılabilir dosya için yazar. Kullanıcı, `~/.config/autostart/` içinde aynı adlı ve `Hidden=true` içeren bir dosyayla simgeyi
kapatır. Simge GTK 3 ve `libayatana-appindicator3` (veya `libappindicator3`) gerektirir; GNOME onu yalnızca bir AppIndicator
uzantısıyla gösterir. Bunlar olmadan ve sunucularda istemci aracı eskisi gibi çalışır, `contextindex-agent tray` de simgenin neden
olmadığını söyler. macOS'te istemci aracının arka plan başlatması simgeyi menü çubuğunda gösterir.

## Tüm kullanıcılar için ayarlar {#settings}

Makine yapılandırması, BT ekibinin tüm kullanıcılar için belirlediği ayarları içerir; biçimi `agent.json` biçimidir:

```json
{
  "server": "https://contextindex.example.org",
  "proxy": "http://proxy.example.org:8080",
  "tls": { "extraRootCertificate": "/etc/ssl/certs/company-root-ca.pem" },
  "extraExcludePatterns": ["*.log", "tmp/"],
  "locked": true
}
```

| Ayar | Anlamı |
|---|---|
| `server` | Kullanıcı bir adres vermediğinde `enroll` komutunun kullandığı sunucu adresi. |
| `deviceName` | Panoda gösterilen cihaz adı (varsayılan: bilgisayarın adı). |
| `proxy` | Sistem proxy'si yerine kullanılan açık bir proxy. |
| `tls.extraRootCertificate` | Sistemin kök sertifikalarına ek olarak güvenilen bir kök sertifika (TLS'i denetleyen bir proxy, özel bir sertifika yetkilisi). |
| `extraExcludePatterns` | Sunucunun kurallarına ek olarak dışlanan desenler (araç yalnızca sunucudan daha katı olabilir). |
| `debounceSeconds`, `rescanMinutes`, `heartbeatMinutes` | Arka plan eşitlemesinin zamanlaması. |
| `locked` | `true`: bu ayarlar kullanıcıların kendi ayarlarına, ortama ve komut satırı seçeneklerine göre önceliklidir. |

Dosya, macOS'ta `/Library/Application Support/ContextIndex Agent/agent.json`, Linux'ta `/etc/contextindex-agent/agent.json` yolundadır.
Her kullanıcı bu dosyayı okuyabilir; bu nedenle gizli bilgi içermemelidir (kayıt kodu veya proxy parolası olmamalıdır). Dosyayı dağıtım
aracınızla veya `sudo contextindex-agent configure --scope machine --server https://contextindex.example.org` komutuyla yazın.
`contextindex-agent configure`, her kullanıcıya hangi değerin geçerli olduğunu ve nereden geldiğini gösterir.

## MDM ile dağıtma (macOS) {#mdm}

1. **Paket.** `contextindex-agent-<version>-osx-arm64.pkg` dosyasını MDM'nize yükleyici paketi olarak yükleyin: Jamf Pro'da bir
   ilkedeki paket olarak, Microsoft Intune'da macOS uygulaması (PKG) olarak, Kandji veya Mosyle'da özel uygulama olarak. MDM
   kurulumları Gatekeeper tarafından engellenmez.
2. **Ayarlar.** `com.contextindex.agent` tercih etki alanı için bir yapılandırma profili dağıtın. Depoda bir örnek bulunur:
   [`contrib/mdm/com.contextindex.agent.mobileconfig`](https://github.com/context-index/ContextIndex/blob/main/contrib/mdm/com.contextindex.agent.mobileconfig)
   (sunucu adresinizi ve `uuidgen` ile yeni `PayloadUUID` değerlerini girin). Bunun yerine Jamf Pro'da yalnızca ayarları
   **Application & Custom Settings** altında, Intune'da ise `com.contextindex.agent` etki alanı için **Preference file** olarak
   yükleyebilirsiniz. Anahtarlar yukarıdaki tablodakilerdir. Bir profilden gelen ayarlar zorunlu kılınır: kilitli bir makine
   yapılandırması gibi diğer tüm kaynaklara göre önceliklidir.
3. **Kayıt.** Her kullanıcı bilgisayarı `contextindex-agent enroll` komutu ve panodan alınan bir kodla
   (<span class="ci-ui" data-key="NavClientAgent">İstemci aracı</span>) bir kez bağlar; sunucu adresi profilden gelir. Bir kayıt kodu
   tek bir kullanıcıya aittir ve yalnızca bir kez çalışır; bu nedenle bir profile veya paylaşılan bir ayarlar dosyasına asla kod koymayın.

**Gizlilik izinleri.** Masaüstü, Belgeler ve İndirilenler içindeki klasörler macOS tarafından korunur: araç kullanıcının iznine ihtiyaç
duyabilir; ad hoc olarak imzalandığı için bir gizlilik (PPPC) profili ona önceden izin veremez ve macOS bir güncellemeden sonra yeniden
sorabilir. Eşitlenen klasörleri başka bir yerde, örneğin `~/src` veya `~/Projects` içinde tutmayı önerin.

## Filo yönetim aracıyla dağıtma (Linux) {#fleet}

Paketi kendi deponuzdan veya dosya paylaşımınızdan kurun, makine yapılandırmasını yazın ve kaydı her kullanıcıya bırakın. Bir Ansible
örneği:

```yaml
- name: ContextIndex istemci aracı
  hosts: workstations
  become: true
  tasks:
    - name: Paket (Debian ve Ubuntu; RPM için ansible.builtin.dnf kullanın)
      ansible.builtin.apt:
        deb: "https://files.example.org/contextindex/contextindex-agent-{{ version }}-linux-x64.deb"
    - name: Tüm kullanıcılar için makine yapılandırması
      ansible.builtin.copy:
        dest: /etc/contextindex-agent/agent.json
        mode: "0644"
        content: |
          { "server": "https://contextindex.example.org", "locked": true }
```

Puppet, Salt veya Chef de aynısını yapar: önce paket kaynağı, ardından `/etc/contextindex-agent/agent.json` dosyası. Çalışan bir
systemd olmadan oluşturulan görüntülerde de birim etkinleştirilir; ilk oturum açışta başlar.

## Sorun giderme {#troubleshooting}

| Belirti | Yapılacaklar |
|---|---|
| macOS: *"contextindex-agent-….pkg" açılamıyor* | Paketi sağ tıklayıp **Aç** ile açın veya karantina işaretini `xattr` ile kaldırın (bkz. [macOS](#macos)). |
| macOS: ayarlar dosyası alınmadı | Dosyanın adı tam olarak `contextindex-agent.json` olmalı ve paketin yanında bulunmalıdır. Yükleyici günlüğü nedenini gösterir: `grep contextindex-agent /var/log/install.log`. |
| Araç arka planda çalışmıyor | macOS: `launchctl print gui/$(id -u)/local.contextindex.agent`. Linux: `systemctl --user status contextindex-agent.service` ve `systemctl --global is-enabled contextindex-agent.service`. |
| Bir ayarın etkisi yok | `contextindex-agent configure` her değeri kaynağıyla birlikte gösterir: kilitli bir makine yapılandırması veya bir MDM profili, kullanıcının kendi ayarlarına göre önceliklidir. |
| Kaldırmadan sonra cihaz hâlâ listeleniyor | Paketi kaldırmak sunucudaki kaydı korur. Cihazı panoda iptal edin veya kaldırmadan önce `contextindex-agent logout` komutunu çalıştırın. |

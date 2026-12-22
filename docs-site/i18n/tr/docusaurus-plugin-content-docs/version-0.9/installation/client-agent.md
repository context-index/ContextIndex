---
title: "İstemci aracı"
description: "İstemci aracını Windows, macOS veya Linux'a kurun, tek kullanımlık bir kayıt koduyla bağlayın, klasör ekleyin, bunları eşitlenmiş tutun ve sık karşılaşılan sorunları giderin."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

**İstemci aracı** (`contextindex-agent`), bir çalışanın bilgisayarında çalışır ve seçilen klasörleri bir ContextIndex sunucusundaki
**kişisel projelere** eşitler. Bir kişisel projede yalnızca sahibi arama yapabilir; yöneticiler sayıları ve depolama alanını görür,
adları, yolları veya içeriği asla görmez. Bu sayfa aracın kurulmasını, bağlanmasını ve klasör eklenmesini açıklar. Panonun neler
gösterdiği [İstemci aracı](../user-guide/client-agent) sayfasında, tüm komutlar [İstemci aracısı başvurusu](../cli/agent) sayfasında açıklanır.

Başlamadan önce:

- Sunucu **Central** modunda çalışır ve bir yönetici **istemci aracını açmış** ve onu kullanmanıza izin vermiştir
  ([İstemci araçları](../administration/client-agents)). İstemci aracı varsayılan olarak kapalıdır. Açık olduğunda panonun kenar
  çubuğunda <span class="ci-ui" data-key="NavClientAgent">İstemci aracı</span> görünür (adres `/account/agent`).
- Sunucuya bilgisayarınızdan **HTTPS** ile erişilebilir. Şifresiz HTTP yalnızca aynı bilgisayardaki bir sunucu (geri döngü adresi)
  için, testlerde kabul edilir.

## İndirme {#download}

[GitHub](https://github.com/context-index/ContextIndex/releases) üzerindeki her ContextIndex sürümü, her platform için aracın bir
arşivini içerir. Panodaki sayfa, sunucunuzun sürümüne ait arşivlere bağlantı verir ve işletim sisteminiz için olağan olanı önce sunar
(`win-x64`, `osx-arm64`, `linux-x64`); ARM üzerinde Windows'ta veya bir Intel Mac'te kendinizinkini listeden seçin. İstemci aracı altı
platformun tümünde bütün özelliklere sahiptir. Bir Intel Mac'te istemci aracı, ContextIndex'in tek parçasıdır: sunucu başka bir
bilgisayarda çalışır ([Sistem gereksinimleri](../getting-started/system-requirements#windows-arm64-and-intel-macs)).

| Platform | Arşiv |
|---|---|
| Windows (x64) | `contextindex-agent-<version>-win-x64.zip` |
| ARM üzerinde Windows (ARM64) | `contextindex-agent-<version>-win-arm64.zip` |
| macOS (Apple Silicon) | `contextindex-agent-<version>-osx-arm64.tar.gz` |
| macOS (Intel) | `contextindex-agent-<version>-osx-x64.tar.gz` |
| Linux (x64) | `contextindex-agent-<version>-linux-x64.tar.gz` |
| Linux (ARM64) | `contextindex-agent-<version>-linux-arm64.tar.gz` |
| Windows yükleyicisi (x64) | `contextindex-agent-<version>-win-x64.msi` |
| Windows yükleyicisi (ARM64) | `contextindex-agent-<version>-win-arm64.msi` |

macOS ve Linux için ayrıca aracı bilgisayarın tüm kullanıcıları için kuran, arka planda çalıştıran ve BT ekibinden veya bir MDM'den
gelen bir makine yapılandırmasını alan yükleyici paketleri (`.pkg`, `.deb`, `.rpm`) de vardır:
[macOS ve Linux için istemci aracı paketleri](./client-agent-macos-linux).

Her arşiv kendi kendine yeterli tek bir yürütülebilir dosya (`contextindex-agent`, Windows'ta `contextindex-agent.exe`; .NET kurulumu
gerekmez), kısa bir `README.md`, lisans dosyaları ve `VERSION` içerir. Sürümdeki `SHA256SUMS.txt` dosyası her arşivin sağlama
toplamını listeler; aracı çalıştırmadan önce bunu kontrol edin ([İndirilen bir dosyayı doğrulama](./verify-download)):

```bash
sha256sum -c SHA256SUMS.txt --ignore-missing        # Linux; macOS: shasum -a 256 -c SHA256SUMS.txt --ignore-missing
```

```powershell
Get-FileHash .\contextindex-agent-<version>-win-x64.zip -Algorithm SHA256   # SHA256SUMS.txt içindeki satırıyla karşılaştırın
```

### Sunucunuzdan {#download-from-server}

Yöneticiniz aracı sunucuda depoladığında pano sayfası, aracın yükleyicilerini (`.msi`, `.pkg`, `.deb`, `.rpm`) ve arşivlerini aynı
`SHA256SUMS.txt` dosyasıyla birlikte sunucudan sunar. Bunların yanında **Yükleyici için ayar dosyası**, sunucu adresini (ve
isterseniz tek kullanımlık bir kayıt kodunu) içeren `contextindex-agent.json` dosyasını indirir; yükleyiciyi çalıştırmadan önce bu
dosyayı yükleyicinin yanına koyun.

## Kurulum {#install}

Araç, oturum açmış işletim sistemi kullanıcısı için çalışır; yönetici hakları gerektirmez.

**Windows, yükleyiciyle**: `contextindex-agent-<version>-win-x64.msi` (ARM64: `contextindex-agent-<version>-win-arm64.msi`) dosyasını çalıştırın. Yükleyici aracı sizin için (yönetici
hakları olmadan) `%LOCALAPPDATA%\Programs\ContextIndex Agent` klasörüne kurar, `PATH` değişkeninize ekler ve her oturum açışınızda
arka planda başlatır ([Arka planda çalıştırma](#background)). Paket kod imzalı değildir: SmartScreen sorarsa sağlama toplamını kontrol
edin, ardından **Ek bilgi → Yine de çalıştır** seçeneğini seçin. Aracı çok sayıda bilgisayara kuran yöneticiler için:
[İstemci aracını kullanıma sunma](./client-agent-rollout).

**Windows, arşivden** (PowerShell):

```powershell
Unblock-File .\contextindex-agent-<version>-win-x64.zip
Expand-Archive .\contextindex-agent-<version>-win-x64.zip "$env:LOCALAPPDATA\Programs"
$dir = "$env:LOCALAPPDATA\Programs\contextindex-agent-<version>-win-x64"
[Environment]::SetEnvironmentVariable("Path", [Environment]::GetEnvironmentVariable("Path", "User") + ";$dir", "User")
```

Ardından yeni bir terminal açın. `Unblock-File`, "internetten indirildi" işaretini kaldırır; böylece
[SmartScreen](./verify-download#windows-smartscreen) ilk başlatmada sormaz.

**macOS** (bir Intel Mac'te `osx-arm64` yerine `osx-x64`):

```bash
tar -xzf contextindex-agent-<version>-osx-arm64.tar.gz
mkdir -p ~/.local/bin && cp contextindex-agent-<version>-osx-arm64/contextindex-agent ~/.local/bin/
xattr -d com.apple.quarantine ~/.local/bin/contextindex-agent 2>/dev/null || true
```

Yürütülebilir dosya ad hoc olarak imzalanmıştır ancak noter onayı almamıştır; `xattr` komutu, tarayıcıyla indirmenin koyduğu
karantina işaretini kaldırır ([macOS Gatekeeper](./verify-download#macos-gatekeeper)). Henüz orada değilse `~/.local/bin` klasörünü
`PATH` değişkeninize ekleyin.

**Linux**:

```bash
tar -xzf contextindex-agent-<version>-linux-x64.tar.gz
install -D -m 0755 contextindex-agent-<version>-linux-x64/contextindex-agent ~/.local/bin/contextindex-agent
```

Kurulumu `contextindex-agent --version` komutuyla kontrol edin.

### .NET aracı olarak {#net-tool}

.NET 11 SDK'nın kurulu olduğu yerlerde (geliştirici makineleri), istemci aracı da [CLI](../cli/index.md#net-tool) gibi bir .NET aracı
olarak yüklenebilir. Her sürüm `ContextIndex.Agent.<version>.nupkg` (adını belirttiğiniz paket) ve `win-x64`, `win-arm64`,
`linux-x64`, `linux-arm64`, `osx-x64` ve `osx-arm64` için platform başına birer `ContextIndex.Agent.<rid>.<version>.nupkg` paketi içerir.
İlk paketi ve platformunuza ait paketi tek bir klasöre indirin, `SHA256SUMS.txt` dosyasıyla kontrol edin, ardından:

```bash
dotnet tool install -g ContextIndex.Agent --source ./downloads --version <version>
contextindex-agent --version
```

Arşivlerdeki ile aynı programdır, ancak çerçeveye bağımlıdır: SDK'nın .NET 11 çalışma zamanında çalışır ve
`dotnet tool update -g ContextIndex.Agent --source ./downloads --version <newer version>` komutu onu günceller. Kayıt, klasörler ve
ayarlar arşivdekiyle aynıdır.

## Bilgisayarı bağlama {#enroll}

1. Panoda <span class="ci-ui" data-key="NavClientAgent">İstemci aracı</span> sayfasını açın ve <span class="ci-ui" data-key="AgentCreateCode">Kayıt kodu oluştur</span> seçeneğini seçin. Kod yalnızca
   bir kez gösterilir, yalnızca bir kez çalışır ve birkaç dakika sonra (varsayılan 15) geçerliliğini yitirir.
2. Sayfanın gösterdiği komutu sunucunuzun adresiyle çalıştırın:

   ```bash
   contextindex-agent enroll https://contextindex.example.org --code XXXX-XXXX-XXXX
   ```

   `--name`, panoda gösterilen cihaz adını belirler (varsayılan: bilgisayarın adı). `--code` verilmezse araç kodu sorar; böylece
   kod kabuk geçmişine girmez.

Araç **cihaz belirtecini** işletim sistemi kullanıcınızın korumalı deposunda saklar (Windows'ta DPAPI, macOS ve Linux'ta yalnızca
sizin okuyabildiğiniz bir dosya) ve kodu asla saklamaz. Hesabınıza bir cihaz bağlandığında panoda bir bildirim alırsınız;
cihazlarınız <span class="ci-ui" data-key="AgentDevicesTitle">Cihazlarım</span> altında listelenir, orada onları yeniden adlandırabilir veya iptal edebilirsiniz.

### Tarayıcıda bağlama {#enroll-browser}

Kod olmadan araç, tarayıcınız üzerinden bağlanır:

```bash
contextindex-agent enroll https://contextindex.example.org
```

Araç kısa bir kod gösterir ve panoda **Bilgisayarı onayla** sayfasını açar; oturum açın, kodu kontrol edin ve onaylayın. Ardından
araç cihaz belirtecini alır ve devam eder. `--browser` bu yolu açıkça ister (örneğin girdisi yönlendirilmiş bir betikte),
`--no-open` yalnızca adresi ve kodu yazdırır (uzak bir kabuk için).

## Klasör ekleme {#add-folders}

```bash
contextindex-agent add ~/src/my-app                      # klasörün adını taşıyan yeni bir kişisel proje
contextindex-agent add ~/notes --project "Team notes"    # bu adı taşıyan yeni bir kişisel proje
contextindex-agent add ~/src/api --project u-abcd2345ef  # kişisel projelerinizden birine ait başka bir klasör
```

Sunucuya yalnızca klasörün adı, rastgele bir kimlik ve kimlik bilgileri olmadan Git uzak adresi gider, yerel yol asla gitmez. Hangi
dosyaların dizinleneceğine sunucu karar verir (`.gitignore`, dışlamaları, uzantılar ve boyut sınırı) ve bu kuralları araca gönderir;
böylece sunucunun dizinlemeyeceği dosyalar asla yüklenmez.

## Eşitleme {#sync}

```bash
contextindex-agent sync     # her klasörün değişikliklerini bir kez yükler ve çıkar
contextindex-agent run      # çalışmaya devam eder: klasörleri izler, değişiklikler durulduktan birkaç saniye sonra eşitler; Ctrl+C ile durdurulur
```

İlk eşitleme seçilen her dosyayı yükler; sonraki eşitlemeler yalnızca değişen, yeniden adlandırılan veya silinen dosyaları gönderir.
Sunucuda zaten bulunan içerik asla iki kez yüklenmez ve yarıda kesilen bir yükleme kaldığı yerden devam eder. Bir eşitlemeden sonra
sunucu klasörü kişisel projeler için ayrılmış kendi kulvarında dizinler (varsayılan olarak son eşitlemeden yaklaşık bir dakika sonra);
ardından klasörü aramada, yapay zekâ sohbetinde ve MCP üzerinden bulursunuz.

**Git farkındalıklı eşitleme.** Bir klasör, sunucuda aynı zamanda bir şirket projesi olan (sunucunun o deponun kopyasından dizinlenen)
bir deponun Git çalışma kopyasıysa ve siz o projeyi okuyabiliyorsanız, araç çalışma kopyanızın dayandığı commit'leri bildirir; sunucu da
değiştirmediğiniz her dosyayı istemek yerine kendi kopyasından alır. Yalnızca farklı olanlar (değişiklikleriniz, yeni dosyalar) yüklenir;
bu, büyük bir deponun ilk yüklemesinin büyük kısmını kazandırır. Bunun için bilgisayarınızdan yalnızca commit kimlikleri çıkar.
Okuyamadığınız bir projeden ya da o projenin dizinlemediği bir dosya için hiçbir şey alınmaz.

`contextindex-agent status`; sunucuyu, hesabınızı, cihazı, bekleyen değişiklikleri, atlanan dosyaları ve dizin durumuyla birlikte her
klasörü ve depolama alanınızı gösterir. `contextindex-agent pause` ve `resume`, bir klasörün eşitlenmesini durdurur ve yeniden başlatır.

**Bağlantı yokken** (ağ yok, VPN bağlı değil, sunucu kapalı veya meşgul) `run` klasörlerinizi izlemeyi sürdürür: değişen dosyaları
bilgisayarınızda kaydeder (yalnızca yollar ve özetler, asla içerik) ve `status` bunları, sunucunun ne zamandan beri yanıt vermediğiyle
birlikte kuyruktaki değişiklikler olarak gösterir. Bu durumdaki bir klasör *beklemededir*, hata durumunda değildir. Ağ değiştiğinde
(örneğin VPN bağlandığında) araç hemen yeniden dener; aksi hâlde giderek uzayan ve en fazla 15 dakikaya varan aralarla yeniden dener.
Yeniden herhangi bir şey yüklemeden önce sunucunun güncel kurallarını alır; böylece bu arada ayarlanan dışlamalar veya daha sıkı bir gizli
bilgi taraması kuyruktaki değişikliklere de uygulanır.

Aracın asla yüklemediği ve bunun yerine bildirdiği dosyalar:

- **Gizli bilgi içeriyor gibi görünen dosyalar** (yapılandırma dosyalarındaki anahtarlar, belirteçler, parolalar). Gizli bilgiyi
  klasörün dışına taşıyın veya dosyayı dışlayın; ondan hiçbir şey bilgisayardan çıkmaz.
- **Bulut yer tutucuları** (Windows'ta yalnızca çevrimiçi olan OneDrive ve Dropbox dosyaları); böylece bir eşitleme bunları indirmez.
- **Kilitli dosyalar** (başka bir programda özel olarak açık olanlar); bunlar bir sonraki eşitlemede alınır.
- **Boyut sınırını aşan dosyalar** ve sunucunun saklayamayacağı adlara sahip dosyalar (örneğin yalnızca Unicode normalleştirmesi
  bakımından farklılık gösteren iki ad).

## Arka planda çalıştırma {#background}

`run` yalnızca terminali açık kaldığı sürece çalışır. Terminal olmadan eşitlemek için aracın, işletim sistemi kullanıcınızın her
oturum açışında arka planda başlamasını sağlayın:

```bash
contextindex-agent autostart install --start   # arka planda başlatmayı kaydeder ve aracı hemen başlatır
contextindex-agent autostart status            # kurulu mu? çalışıyor mu? hangi yürütülebilir dosya?
contextindex-agent autostart uninstall         # aracı durdurur ve arka planda başlatmayı kaldırır
```

| | Arka planda başlatma |
|---|---|
| Windows | oturum açıldığında pencere olmadan çalışan `ContextIndex Agent (<your user SID>)` zamanlanmış görevi (Windows yükleyicisi bunu kaydeder) |
| macOS | `~/Library/LaunchAgents/local.contextindex.agent.plist` LaunchAgent'ı |
| Linux | `~/.config/systemd/user/contextindex-agent.service` systemd kullanıcı birimi |

Arka plandaki araç `contextindex-agent run --background` komutunu çalıştırır: yalnızca günlüğüne yazar, düşük öncelikle çalışır ve
asla kendiliğinden sonlanmaz. Bilgisayar bağlanmadan önce kaydı bekler; sunucu cihazı reddettikten sonra yeni bir kaydı bekler.
İşletim sistemi kullanıcısı başına yalnızca bir araç çalışır; bu nedenle arka plandaki araç çalışırken terminalde başlatılan bir `run`
hemen sona erer. Arka planda başlatmayı yürütülebilir dosyanın son konumundan kurun: başlatılan dosya odur. Linux'ta kullanıcı birimi
siz oturum açıkken çalışır; `loginctl enable-linger` onu oturum olmadan da çalışır durumda tutar.

Yöneticiler bunu `--all-users` ile bilgisayarın tüm kullanıcıları için ayarlayabilir (yükseltilmiş komut istemi veya `sudo`):
Kullanıcılar grubu için zamanlanmış bir görev, `/Library/LaunchAgents` içinde bir LaunchAgent, `/etc/systemd/user` içinde bir birim.
Araç, her kullanıcının bir sonraki oturum açışında o kullanıcı olarak başlar.

## Sistem tepsisi simgesi {#tray-icon}

Masaüstünde arka plandaki istemci aracı, Windows bildirim alanında, macOS menü çubuğunda veya bir Linux panelinde bir simge gösterir.
Menüsü sunucuyu, hesabı, eşitlenen klasör sayısını, bekleyen değişiklikleri ve son eşitlemeyi gösterir ve **Bu bilgisayarı bağla…**
(sunucu adresi yapılandırılmışsa [tarayıcıda onay](#enroll-browser)), **Eşitlemeyi duraklat**, **Eşitlemeyi sürdür**, **Panoyu aç** ve
**Bu simgeyi gizle** (bir sonraki oturum açılışına kadar) seçeneklerini sunar. Metinleri bilgisayarın görüntüleme dilini izler.

```bash
contextindex-agent tray   # simgeyi şimdi gösterir
```

- `run --background`, masaüstü varsa simgeyi başlatır. Sunucular ve SSH oturumları eskisi gibi, simge olmadan çalışır.
- Kapatmak için `CONTEXTINDEX_AGENT_TRAY` ortam değişkenini `0` yapın.
- Simge ayrı bir süreçtir: istemci aracının durumunu komutlar gibi okur ve yazar; masaüstündeki bir hata eşitlemeyi asla durdurmaz.

## Yapay zekâ araçlarınızı kurma {#ai-tools}

Aracı, şirketinizin ContextIndex MCP sunucusunu bilgisayarınızdaki yapay zekâ araçlarına ekleyebilir; böylece bu araçlar sunucudaki
bilgide sizin hesabınızla arama yapar. `tools setup` komutunu çalıştırana kadar hiçbir şeyi değiştirmez:

```bash
contextindex-agent tools list                    # bulunan araçlar ve girdinin olup olmadığı
contextindex-agent tools setup all --dry-run     # değişecek dosyaları gösterir, hiçbir şey yazmaz
contextindex-agent tools setup all               # bulunan tüm araçlar; ya da tek biri: claude, vscode, cursor
contextindex-agent tools remove all              # girdiyi yeniden kaldırır
```

| Araç | Dosya |
|---|---|
| Claude Code | `~/.claude.json` (`CLAUDE_CONFIG_DIR` ayarlıysa: o klasördeki `.claude.json`) |
| VS Code (varsayılan profil) | Windows `%APPDATA%\Code\User\mcp.json`, macOS `~/Library/Application Support/Code/User/mcp.json`, Linux `~/.config/Code/User/mcp.json` |
| Cursor | `~/.cursor/mcp.json` |

Yalnızca `contextindex` adlı girdi eklenir, değiştirilir veya kaldırılır; diğer sunucular ve ayarlar kalır, önceki dosya yanında
`<file>.contextindex-backup-<time>` olarak saklanır. Düz JSON olmayan (yorum içerenler dahil) bir dosyaya dokunulmaz; bu durumda
sunucuyu elle ekleyin ([Bir kodlama ajanını bağlama](../mcp/connect-a-client)). Başka bir yeri gösteren `contextindex` adlı sunucu,
`--replace` eklemediğiniz sürece olduğu gibi bırakılır.

Araçlar, yalnızca eşitleme yapabilen aracı cihaz belirtecini almaz; kendileri oturum açar. `--auth` olmadan aracı sunucuya sorar:
uygulamalar kendilerini kaydedebiliyorsa (veya `--client-id` verilirse) OAuth, aksi halde API anahtarı.

- **OAuth** (`--auth oauth`): girdi yalnızca adresi içerir. Araç ilk bağlandığında tarayıcıyı açar (Claude Code'da: `/mcp`) ve okuma
  erişimine izin verirsiniz. Sunucu, uygulamaların kendilerini kaydetmesine izin vermelidir
  (`ContextIndex:RemoteMcp:AllowDynamicClientRegistration`); ya da bir yönetici bir istemci kaydeder ve siz kimliğini `--client-id` ile verirsiniz.
- **API anahtarı** (`--auth api-key`): dosyaya anahtar yazılmaz. <span class="ci-ui" data-key="NavDevelopers">Geliştiriciler</span> → <span class="ci-ui" data-key="NavApiAccess">API Erişimi</span> altında erişimi
  <span class="ci-ui" data-key="ApiKeyAccessRead">Salt okunur</span> olan bir anahtar oluşturun. VS Code onu bir kez sorar ve gizli bilgi deposunda tutar. Claude Code ve Cursor ise
  anahtarı kullanıcınızın `CONTEXTINDEX_API_KEY` ortam değişkeninden okur: değişkeni ayarlayıp aracı yeniden başlatın.

[<span class="ci-ui" data-key="OAuthClients">OAuth istemcileri</span>](../administration/oauth-clients) altında üç araç için tek bir istemci kaydeden
yöneticiler şu yönlendirme URI'lerini girer: `http://localhost/callback`, `http://127.0.0.1/`,
`https://vscode.dev/redirect` ve `http://localhost:8787/callback`.

`logout` bu dosyalara dokunmaz; `tools remove` kullanın.

## Bir klasörü veya bilgisayarı kaldırma {#remove}

```bash
contextindex-agent remove ~/src/my-app                        # eşitlemeyi durdurur; sunucudaki kopya korunur ve aranabilir kalır
contextindex-agent remove ~/src/my-app --delete-server-copy   # sunucudaki kopyayı ve kişisel projesini de siler
contextindex-agent logout                                     # bu cihazı iptal eder, belirteci ve yerel durumu siler
```

`logout` önce çalışan bir aracı durdurur; arka planda başlatma yerinde kalır ve yeni bir kaydı bekler.

Cihazı panoda iptal etmek, sunucuda `logout` ile aynı etkiye sahiptir: araç bir sonraki isteğinde durur.

## Ayarlar, proxy'ler ve sertifikalar {#settings}

`contextindex-agent configure`, geçerli ayarları ve her birinin nereden geldiğini gösterir. Araç, sistem proxy'sini (Windows'ta
WinHTTP ve PAC ayarları, diğer sistemlerde `HTTPS_PROXY` ve `NO_PROXY`) oturum açmış kullanıcının kimlik bilgileriyle kullanır. TLS'i
denetleyen bir proxy veya özel bir sertifika yetkilisinin sertifikasını kullanan bir sunucu için o kök sertifikayı ekleyin:

```bash
contextindex-agent configure --proxy http://proxy.example.org:8080
contextindex-agent configure --extra-root-certificate /path/to/company-root-ca.pem
```

Ayarlar, en yüksek öncelikli olandan başlayarak şu kaynaklardan gelir: kuruluşunuzun Windows ilkesi (Grup İlkesi veya Intune) ve
kilitli bir makine yapılandırması, komut satırı seçenekleri, `CONTEXTINDEX_AGENT_*` ortam değişkenleri, kullanıcı yapılandırmanız,
makine yapılandırması ve Windows yükleyicisinin değerleri. Dosyaların bulunduğu yerler:

| | Windows | macOS | Linux |
|---|---|---|---|
| Makine yapılandırması | `%ProgramData%\ContextIndex Agent\agent.json` | `/Library/Application Support/ContextIndex Agent/agent.json` | `/etc/contextindex-agent/agent.json` |
| Kullanıcı yapılandırması | `%APPDATA%\ContextIndex Agent\agent.json` | `~/Library/Application Support/ContextIndex Agent/agent.json` | `~/.config/contextindex-agent/agent.json` |
| Durum ve cihaz belirteci | `%LOCALAPPDATA%\ContextIndex Agent` | `~/Library/Application Support/ContextIndex Agent` | `~/.local/state/contextindex-agent` |
| Günlükler | `%LOCALAPPDATA%\ContextIndex Agent\logs` | `~/Library/Logs/ContextIndex Agent` | `~/.local/state/contextindex-agent/logs` |

Durum, eşitlenen dosyaların yollarını, boyutlarını, zamanlarını ve karmalarını tutar, içeriklerini asla tutmaz.

## Güncelleme ve kaldırma {#update}

Güncellemek için daha yeni Windows yükleyici paketini kurun veya yürütülebilir dosyayı daha yeni bir arşivdekiyle değiştirin (arka
plandaki araç çalışıyorsa önce `contextindex-agent autostart uninstall`, sonra `autostart install --start` komutunu çalıştırın); kayıt
ve klasörler korunur. Sunucu daha yeni bir araç gerektirdiğinde araç bunu belirtir ve güncellenene kadar eşitlemeyi durdurur.

Windows yükleyici paketini kaldırmak için **Ayarlar → Uygulamalar** altında **ContextIndex Agent** öğesini kaldırın: bu işlem arka
planda başlatmayı kaldırır, bu cihazın oturumunu kapatır ve programı kaldırır. Aksi halde `contextindex-agent autostart uninstall` ve
`contextindex-agent logout` komutlarını çalıştırın, ardından yürütülebilir dosyayı ve yukarıdaki tablodaki klasörleri silin.

## Sorun giderme {#troubleshooting}

Her komut bir çıkış koduyla sona erer: `0` tamamlandı, `1` olumsuz bir sonuçla tamamlandı (örneğin bir klasör tamamen
eşitlenemedi), `2` hatalı kullanım veya reddedildi, `3` sunucuya ulaşılamadı, `4` sunucu cihazı reddetti.

| Mesaj veya belirti | Yapılacaklar |
|---|---|
| *Araç yalnızca HTTPS ile bağlanır* | Sunucunun `https://` adresini kullanın. Şifresiz HTTP yalnızca aynı bilgisayardaki bir sunucu için çalışır. |
| *Kayıt kodu geçersiz, süresi dolmuş veya zaten kullanılmış* | Panoda yeni bir kod oluşturun; bir kod yalnızca bir kez ve yalnızca sizin hesabınız için çalışır. |
| *zaten 5 bağlı cihaz var* | Artık kullanmadığınız bir cihazı <span class="ci-ui" data-key="AgentDevicesTitle">Cihazlarım</span> altında iptal edin, ardından yeniden kaydolun. |
| *İstemci aracı kapalı* veya hemen `4` çıkış kodu | Yönetici istemci aracını kapatmıştır veya hesabınıza izin vermemektedir. Yöneticinize başvurun. |
| Daha sonra `run` veya `sync` komutundan `4` çıkış kodu | Cihaz iptal edilmiştir (panoda, bir yönetici tarafından veya kopyalanmış bir belirteç tespit edildiği için) ya da hesabınız devre dışı bırakılmıştır. Yeni bir kodla yeniden kaydolun. |
| `3` çıkış kodu, *ulaşılamadı* | Adresi, ağı ve proxy ayarlarını (yukarıda) kontrol edin. `run` değişikliklerinizi saklar ve kendiliğinden yeniden dener. |
| TLS veya sertifika hataları | Bir proxy TLS'i denetliyor veya sunucu özel bir sertifika yetkilisi kullanıyor: kök sertifikasını `configure --extra-root-certificate` ile ekleyin. |
| `status` çıktısında *kota aşıldı* | Sunucudaki depolama alanınız dolmuştur. Artık ihtiyacınız olmayan klasörleri `--delete-server-copy` ile kaldırın veya daha büyük bir kota isteyin. |
| Bir dosya aramada bulunamıyor | `contextindex-agent status` komutunu çalıştırın: atlanan dosyaları nedeniyle (gizli bilgi, yer tutucu, kilitli, çok büyük, dışlanmış) ve son dizinleme çalıştırmasının durumunu listeler. |
| macOS: *Apple, "contextindex-agent" programını doğrulayamadı* | Karantina işaretini kaldırın (bkz. [Kurulum](#install)). Belgeler, Masaüstü veya İndirilenler klasörlerindeki klasörler, **Sistem Ayarları → Gizlilik ve Güvenlik** altında terminal için izninizi gerektirebilir. |
| *Araç bu işletim sistemi kullanıcısı için zaten çalışıyor* | Arka plandaki araç (veya başka bir terminaldeki `run`) çalışıyor; `contextindex-agent autostart status` bunu gösterir. Terminalde `run` komutunu çalıştırmadan önce aracı `autostart uninstall` ile durdurun. |
| Arka plandaki araç eşitleme yapmıyor | `contextindex-agent autostart status`, aracın kurulu olup olmadığını ve çalışıp çalışmadığını gösterir; aracın günlüğü (aşağıda) neden beklediğini belirtir (kayıtlı değil, cihaz reddedildi, sunucuya ulaşılamıyor). |
| Linux: `autostart install`, *Failed to connect to bus* hatasıyla başarısız oluyor | systemd kullanıcı oturumu yok (örneğin oturum açılmadan SSH üzerinden bağlanıldığında): masaüstünde oturum açın veya `loginctl enable-linger` komutunu çalıştırıp yeniden deneyin. |
| Linux: `run` değişiklikleri yalnızca birkaç dakikada bir alıyor | Dosya izleyici sınırına ulaşılmıştır (`fs.inotify.max_user_watches`) ve araç yeniden taramalara geri döner; sınırı yükseltin veya değişikliklerden sonra `sync` komutunu çalıştırın. |

Araç her gün için bir günlük dosyası yazar (`agent-YYYYMMDD.log`, 7 gün saklanır, klasörü yukarıdaki tabloda). Günlük asla dosya
içeriği veya cihaz belirteci içermez.

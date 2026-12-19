---
title: "Docker ve Docker Compose"
description: "ContextIndex'i bir kapsayıcıda çalıştırın: görüntü, SQLite ve pgvector destekli PostgreSQL için Compose dosyaları, tüm .env değişkenleri, özel PostgreSQL rolü, portlar, birimler, kaynaklar, modeller, yedekler ve sorunlar."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

## Tek bir başlatma dosyasıyla tüm yığın {#the-full-stack}

Tek bir başlatma dosyası, hiçbir dosyayı düzenlemeden her şeyi çalıştırır:

| Bölüm | Elde ettiğiniz |
|---|---|
| ContextIndex | Sürümün yayımlanmış görüntüsü, sağlamlaştırılmış (salt okunur kök dosya sistemi, capability yok), yalnızca **http://127.0.0.1:5184** adresinde. |
| pgvector ile PostgreSQL | Kendi kapsayıcısı, `.env` içinde rastgele parolalarla; her yeni proje kendi veritabanını alır. |
| Klasörleriniz | İlk başlatmada bir klasör seçme penceresi (Windows) veya bir soru (Linux, macOS): *Projeleriniz hangi klasörde?* Klasör **salt okunur** olarak bağlanır; başka bir klasör eklemek için başlatma dosyasını yeniden çalıştırın. |
| GPU | Docker'da çalışan bir NVIDIA kartıyla, aynı verilerle `<version>-gpu-nvidia` görüntüsü; aksi halde CPU. |

Sürümün `contextindex-<version>-docker.zip` arşivindeki `start-contextindex.ps1` (Windows) veya `start-contextindex.sh` (Linux, macOS)
dosyasını çalıştırın: bkz. [En kolay yol](#start-file).

Kapsayıcı görüntüsü web sunucusunu (arayüz, API, uzak MCP, arka planda dizinleme) çalıştırır ve CLI içerir. Depoda beş
Compose dosyası bulunur:

| Dosya | Kullanım |
|---|---|
| `compose.release.yaml` | Sürümü açıkça belirtilmiş, SQLite kullanan, güvenliği sıkılaştırılmış (salt okunur kök dosya sistemi, Linux yetenekleri yok) **yayımlanmış** bir görüntü. Günlük kullanım için. |
| `compose.release.postgres.yaml` | `compose.release.yaml` için ek yapılandırma: özel bir uygulama rolüyle pgvector destekli PostgreSQL. |
| `compose.release.gpu.yaml` | `compose.release.yaml` için katman: **aynı** veri ve model birimleriyle NVIDIA GPU görüntüsü `<version>-gpu-nvidia`. Başlatma dosyası bunu kendisi ekler. |
| `compose.yaml` | **Kaynaktan derlenen** görüntü (`docker/Dockerfile`), SQLite. Geliştirme ve testler için. |
| `compose.postgres.yaml` | `compose.yaml` için ek yapılandırma: pgvector destekli PostgreSQL. |

PostgreSQL ek yapılandırmaları, depodaki `docker/postgres/initdb/10-contextindex.sh` başlatma betiğini bağlar: `docker/`
klasörünü Compose dosyalarının yanında tutun.
Sürümün `contextindex-<version>-docker.zip` arşivi bu dosyaları [başlatma dosyalarıyla](#start-file) birlikte doğru konumda
içerir; deponun ilgili sürüm etiketindeki bir klonu da kullanılabilir.

## En kolay yol: tek bir başlatma dosyası (PostgreSQL) {#start-file}

Docker gerekir: Windows ve macOS'te Docker Desktop, Linux'ta Compose eklentisi 2.17 veya daha yeni olan Docker Engine.
Sürümden `contextindex-<version>-docker.zip` dosyasını indirin, arşivi açın ve açılan klasörde başlatma dosyasını çalıştırın.

Windows (PowerShell):

```powershell
powershell -ExecutionPolicy Bypass -File .\start-contextindex.ps1
```

Linux ve macOS:

```bash
sh start-contextindex.sh
```

Başlatma dosyası:

1. indirilen sürümü ve rastgele veritabanı parolalarını içeren, yalnızca kullanıcınızın okuyabileceği `.env` dosyasını yazar; parolaları hiçbir zaman ekrana yazdırmaz;
2. projelerinizin hangi klasörde olduğunu sorar: Windows'ta bir klasör seçme penceresi açılır (*Projeleriniz hangi klasörde?*; İptal
   adımı atlar), Linux ve macOS'ta yolu yazarsınız (boş bırakmak atlar). Klasörü `/sources/<ad>` altına **salt okunur** olarak bağlar. Bir
   sürücünün tamamını, işletim sistemi klasörlerini ve başlatma klasörünü (`.env` ile) içeren bir klasörü reddeder; kullanıcı klasörünüzün
   tamamını paylaşmadan önce sorar;
3. Docker'da bir NVIDIA kartı çalışıyorsa GPU'yu kullanır (kısa bir test kapsayıcısı karar verir): `compose.release.gpu.yaml` ve aynı veri
   birimleriyle `<version>-gpu-nvidia` görüntüsü; aksi halde veya bu başlatma başarısız olursa CPU. `CONTEXTINDEX_GPU=off` CPU'da kalır;
4. görüntüleri indirir ve ContextIndex'i PostgreSQL ile başlatır (`compose.release.yaml` ile `compose.release.postgres.yaml`);
5. ContextIndex yanıt verene kadar bekler, **http://127.0.0.1:5184** adresini açar ve
   [kurulum token'ı](../getting-started/first-run-setup#the-setup-token) ile durdurma komutlarını gösterir.

Dosyayı istediğiniz zaman yeniden çalıştırabilirsiniz: `.env` ve verileriniz korunur. `.env` içindeki parolalar veritabanınızı açar:
bu dosya yoksa başlatma dosyası yeni parola oluşturmak yerine durur. 5184 numaralı bağlantı noktası kullanılıyorsa `.env` içinde
`CONTEXTINDEX_PORT` değerini ayarlayıp yeniden çalıştırın. Yükseltmek için `.env` dosyasını yeni indirmenin klasörüne kopyalayın
ve [Yükseltme](./upgrading#docker) bölümünü izleyin.

PostgreSQL, ContextIndex'in yönetim veritabanını ve başlatma dosyasıyla yapılan bir kurulumda projelerinizin veritabanlarını
tutar: her yeni proje, ek bir adım gerekmeden kendi veritabanını alır. İlk başlatmada paketle gelen sunucu **Yönetim → Veritabanı
bağlantıları** altında kaydedilir (veritabanlarını `contextindex` rolü oluşturur; veritabanı oluşturamayan `contextindex_runtime`
rolü bunlarda okur ve yazar) ve yeni projeler için varsayılan olur. İstediğiniz zaman oradan değiştirebilirsiniz: sonraki bir
başlatma seçiminizin üzerine yazmaz ve mevcut projeler olduğu yerde kalır. `.env` dosyasını kendiniz yazdığınız bir klasörde
hiçbir şey değişmez; [PostgreSQL'de proje veritabanları](#project-databases-on-postgresql) bölümüne bakın.

**Klasörleriniz.** Sonraki her başlatma başka bir klasör eklemek isteyip istemediğinizi sorar (Enter: hayır); yeni bir klasörle
ContextIndex kapsayıcısı yeniden oluşturulur, veri birimleri korunur. Konsol olmadan (zamanlanmış bir görev, `-NonInteractive`) hiçbir şey
sormaz; `CONTEXTINDEX_ADD_FOLDER=<yol>` bir betikten klasör ekler. Klasörler `host-folders.txt` dosyasında satır başına bir tane listelenir
(birini kaldırmak için satırı silip başlatma dosyasını yeniden çalıştırın); başlatma dosyası `compose.host-folders.yaml` dosyasını buradan yazar.

ContextIndex'te her klasör alanının yanındaki <span class="ci-ui" data-key="FolderBrowse">Gözat</span> (proje eklerken, bir projenin kaynaklarında) <span class="ci-ui" data-key="FolderBrowseTitle">Klasör seçin</span> penceresini açar: paylaştığınız
klasörler, bilgisayarınızdaki yollarıyla (`C:\Users\me\source\shop`), yalnızca klasör adları. Yapıştırdığınız bir bilgisayar yolu,
kapsayıcıdaki yoluna (`/sources/source/shop`) çevrilir. Paylaşmadığınız bir klasör için şu ileti görünür: <span class="ci-msg" data-key="SourcePathHostFolderNotShared">D:\docs, bilgisayarınızda Docker'daki ContextIndex'in göremediği bir klasör. Başlatma dosyasını (start-contextindex) yeniden çalıştırıp bu klasörü ya da üstündeki bir klasörü ekleyin veya klasörü Compose dosyanıza bağlayın; ardından yeniden seçin.</span> Docker'a bağlanan Windows
klasörleri dosya değişikliklerini bildirmez; bu nedenle *İzleme* modundaki projeler bunları her dakika denetler.

:::warning
`contextindex backup`, PostgreSQL'de saklanan projeleri içermez: bunları `pg_dump` ile yedekleyin ([Yedekleme ve geri yükleme](./backup-and-restore#docker)).
:::

:::info[Windows'ta Docker'da daha az işlemci veya ekran kartı yok]

Docker'daki ContextIndex, bilgisayarın değil, Docker'ın Linux sanal makinesinin işlemcilerini, belleğini ve ekran kartını görür.
Bilgisayardakinden daha az işlemci gösteriyor veya hiç ekran kartı göstermiyorsa sınır büyük olasılıkla Docker'dan kaynaklanır:
- **İşlemciler ve bellek** (WSL 2 ile Docker Desktop, varsayılan): bunları `%UserProfile%\.wslconfig` dosyasında, `[wsl2]` bölümünde,
  `processors=` ve `memory=` anahtarlarıyla ayarlayın; ardından `wsl --shutdown` komutunu çalıştırıp Docker Desktop'ı yeniden başlatın.
  Bu dosya olmadan WSL 2 tüm mantıksal işlemcileri ve belleğin yarısını alır. Hyper-V arka ucuyla: Docker Desktop,
  **Settings → Resources → Advanced**.
- **Ekran kartı:** başlatma dosyası, Docker'da çalıştığında bir NVIDIA kartını kendisi kullanır (güncel bir NVIDIA sürücüsü, WSL 2 ile
  Docker Desktop). Docker Desktop kapsayıcılara yalnızca NVIDIA kartlarını aktarır; AMD veya Intel ekran kartıyla kapsayıcı CPU'da kalır.
- **Ya da ContextIndex'i doğrudan Windows'ta çalıştırın**; orada her işlemciyi ve ekran kartını görür: oturum açılışında başlatılan arşiv
  ([zamanlanmış görev](./windows#5-start-automatically-at-sign-in)) yapay zekâ sohbeti için GPU'yu korur; MSI bir Windows hizmeti kurar ve bu
  hizmet yapay zekâ sohbetini çoğu zaman CPU'da çalıştırır ([Windows hizmeti olarak çalıştırma](./windows#run-as-a-windows-service)).

:::

## Hızlı başlangıç {#quick-start}

ContextIndex'i denemek için tek bir `docker run` yeterlidir. Güncel sürümün görüntüsünü indirin (`linux/amd64` ve `linux/arm64`):

```bash
docker pull ghcr.io/context-index/contextindex:0.9.0-beta.4
```

Görüntüyü, veriler için adlandırılmış bir birim ve `/sources` altına salt okunur olarak bağlanan klasörlerinizden biriyle başlatın:

```bash
docker run -d --name contextindex --restart unless-stopped \
  -p 127.0.0.1:5184:8080 \
  -v contextindex-data:/data \
  -v /home/me/src/shop:/sources/shop:ro \
  ghcr.io/context-index/contextindex:0.9.0-beta.4
```

PowerShell'de satırları `\` yerine ters tırnak (`` ` ``) ile bitirin ve ana makinedeki klasörü `C:\src\shop` biçiminde verin.

Tek kullanımlık kurulum token'ını günlükten okuyun, **http://127.0.0.1:5184** adresini açın ve token'ı ilk çalıştırma kurulumunda girin:

```bash
docker logs contextindex     # ContextIndex has no users yet. First-run setup token: XXXXX-XXXXX-XXXXX-XXXXX (valid until …)
```

Token 30 dakika geçerlidir; `docker exec contextindex contextindex setup-token --new` yeni bir token oluşturur ([Kurulum token'ı](../getting-started/first-run-setup#the-setup-token) bölümüne bakın). ContextIndex'te klasörü kapsayıcı yoluyla (`/sources/shop`) kaydedin. Kapsayıcı yanıt vermeye başladığında `docker ps` onu `healthy` olarak gösterir.

Günlük kullanım için [`compose.release.yaml`](#sqlite-composereleaseyaml) dosyasını kullanın: sürümü `.env` içinde sabitler, modelleri ayrı bir birimde saklar ve kapsayıcının güvenliğini sıkılaştırır (salt okunur kök dosya sistemi, Linux yetenekleri yok). Compose kendi birimlerini oluşturduğu için yeni bir kurulumla başlar; ikisi de 5184 portunu kullandığından önce hızlı başlangıç kapsayıcısını kaldırın (`docker rm -f contextindex`).

## Görüntü {#the-image}

| Özellik | Değer |
|---|---|
| Ad | `ghcr.io/context-index/contextindex`, etiketler: `X.Y.Z` (ve en yeni kararlı sürüm için `X.Y` ve `latest`; Compose dosyaları hiçbir zaman `latest` kullanmaz), ön sürümler için `X.Y.Z-beta.N`, örneğin `0.9.0-beta.4` |
| Platformlar | `linux/amd64`, `linux/arm64` |
| NVIDIA GPU | `X.Y.Z-gpu-nvidia` (`linux/amd64`): NVIDIA kartları için aynı görüntü, diğerleri gibi imzalı ve doğrulanmış; [başlatma dosyası](#start-file) bunu kendisi seçer |
| Temel | `mcr.microsoft.com/dotnet/aspnet:11.0` (Ubuntu 26.04), özet değeriyle sabitlenmiş |
| Kullanıcı | root olmayan `app` kullanıcısı (UID 1654) |
| Port | Kapsayıcıda `8080` (`ASPNETCORE_URLS=http://+:8080`) |
| Veriler | `/data` birimi (`ContextIndex__DataDirectory=/data`) |
| Mod | `ContextIndex__DeploymentMode=Local` |
| Paketler | `git`, `curl` (sağlık kontrolü), `libgomp1` (yerel yapay zekâ sohbeti), `libvulkan1` ve `mesa-vulkan-drivers` (GPU'lar için Vulkan) |
| Sağlık kontrolü | Her 30 saniyede bir `curl -fsS http://localhost:8080/api/v1/health` (Compose dosyaları `/health` adresini denetler) |
| CLI | Aynı veri dizinini kullanan `contextindex` (`/usr/local/bin/contextindex`) |

Varsayılan kapsayıcıda embedding ve yerel sohbet CPU üzerinde çalışır. Fiziksel AMD veya Intel GPU için `gpu-vulkan` profilini seçin. NVIDIA için NVIDIA Container Toolkit ve Vulkan ICD ile `gpu-nvidia` profilini kullanın.

NVIDIA Container Toolkit varsayılan olarak `compute,utility` kullanır. Bu yüzden NVIDIA Vulkan sürücüsü ve bildirim dosyası (ICD) eksik olsa bile `nvidia-smi` GPU’yu görebilir. Yerel sohbet ve WebGPU ile üretilen gömmeler bu sürücüyü gerektirir. Kapsayıcıyı oluştururken `docker run` komutuna `--gpus all -e NVIDIA_DRIVER_CAPABILITIES=compute,utility,graphics` seçeneklerini ekleyin. Kaggle’da veya sürücü yeteneklerini sabitleyen bir Kubernetes kümesinde, kullanılabiliyorsa NVIDIA hızlandırma paketini (CUDA) seçin.

[Başlatma dosyası](#start-file) ile bunların hiçbiri gerekmez: Docker'da çalışan bir NVIDIA kartını algılar ve
`compose.release.gpu.yaml` dosyasını ekler (`<version>-gpu-nvidia` görüntüsü, tüm GPU'lar, Vulkan sürücüsü). `compose.release.yaml`
dosyasının veri ve model birimlerini korur; böylece CPU ile GPU arasında geçiş her şeyi korur (`compose.gpu.yaml` kaynak koddan derler ve
kendi birimlerine sahiptir).

Yayımlanmış bir görüntüyü kullanmadan önce doğrulayın (isteğe bağlı):

```bash
gh attestation verify oci://ghcr.io/context-index/contextindex:<version> --repo context-index/ContextIndex
cosign verify ghcr.io/context-index/contextindex@sha256:<digest> \
  --certificate-identity-regexp '^https://github.com/context-index/ContextIndex/' \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
```

## SQLite: `compose.release.yaml` {#sqlite-composereleaseyaml}

### 1. `.env` dosyası {#1-the-env-file}

Compose dosyalarının yanında `.env` dosyasını oluşturun. Bu dosyayı hiçbir zaman depoya işlemeyin.

```bash title=".env"
CONTEXTINDEX_IMAGE=ghcr.io/context-index/contextindex
CONTEXTINDEX_VERSION=<version>
# CONTEXTINDEX_PORT=5184
```

### 2. Kaynaklarınızı bağlayın {#2-mount-your-sources}

`contextindex` hizmetinin `volumes` bölümünü düzenleyin ve dizinlemek istediğiniz her klasörü `/sources` altında **salt okunur** olarak bağlayın:

```yaml
    volumes:
      - contextindex-data:/data
      - contextindex-models:/data/models
      - /home/me/src/shop:/sources/shop:ro
      - /home/me/docs:/sources/docs:ro
```

Ardından ContextIndex'te ana makinenin yolları yerine **kapsayıcı yollarını** (`/sources/shop`) kaydedin.

### 3. Başlatın {#3-start}

```bash
docker compose -f compose.release.yaml up -d
docker compose -f compose.release.yaml logs contextindex        # the one-time setup token
```

**http://127.0.0.1:5184** adresini açın. İstekler kapsayıcıya Docker'ın port eşlemesi üzerinden ulaştığı için hiçbir zaman yerel sayılmaz:
ilk çalıştırma kurulumu, her ilk çalıştırma kurulumunda olduğu gibi kurulum token'ını ister. Token'ı çerçeveli başlık alanından veya
`ContextIndex has no users yet. First-run setup token: XXXXX-XXXXX-XXXXX-XXXXX (valid until …)` günlük satırından kopyalayın. Token 30 dakika geçerlidir;
yeni bir token için kurulum sayfasında <span class="ci-ui" data-key="SetupTokenRequest">Yeni token iste</span> seçeneğini kullanın veya
`docker compose -f compose.release.yaml exec contextindex contextindex setup-token --new` komutunu çalıştırın (önceki token artık çalışmaz).
[Kurulum token'ı](../getting-started/first-run-setup#the-setup-token) bölümüne bakın.

Veya tarayıcı kullanmadan kapsayıcıda yönetici oluşturun:

```bash
docker compose -f compose.release.yaml exec contextindex contextindex setup-admin admin
```

### 4. Embedding modelini indirin {#4-download-the-embedding-model}

Arayüzden (Yapay zekâ → Modeller ve Embedding'ler) veya şu komutla:

```bash
docker compose -f compose.release.yaml exec contextindex contextindex models download
```

Modeller kendilerine ait `contextindex-models` biriminde saklanır; böylece veri birimi sıfırlandığında ve sürüm yükseltmelerinde korunur.

### Sürüm dosyasının belirlediği ayarlar {#what-the-release-file-sets}

| Ayar | Değer | Neden |
|---|---|---|
| `ports` | `127.0.0.1:${CONTEXTINDEX_PORT:-5184}:8080` | Yalnızca ana makinenin geri döngü arayüzünde yayımlanır. |
| `volumes` | `contextindex-data:/data`, `contextindex-models:/data/models` | Veriler ve modeller kalıcıdır. |
| `read_only: true`, `tmpfs: /tmp` | | Kök dosya sistemi salt okunurdur; yazma işlemleri `/data` ve `/tmp` dizinlerine yapılır. |
| `security_opt: no-new-privileges:true`, `cap_drop: ALL` | | Ayrıcalık yükseltme ve Linux yetenekleri yoktur. |
| `restart: unless-stopped`, `stop_grace_period: 30s` | | Çökme veya yeniden başlatma sonrasında yeniden başlar; düzgün kapanma için 30 saniye tanır. |
| Sağlık kontrolü | `/health`, 30 saniye aralık, 60 saniye başlangıç süresi | |

:::danger[Portlar: yanlışlıkla tüm arayüzlerde yayımlamayın]

Kapsayıcının içindeki sunucu, kapsayıcının tüm arayüzlerini dinler (port yayımlamak için gereklidir). **Ana makinenin**
neleri erişime açacağını port eşlemesi belirler: `docker run -p 8080:8080 …` komutu ContextIndex'i ana makinenin **tüm**
arayüzlerinde yayımlar ve Docker'ın kendi güvenlik duvarı kuralları, `ufw` gibi ana makine güvenlik duvarlarını atlar. Compose dosyalarında
olduğu gibi her zaman geri döngü adresine bağlayın (`-p 127.0.0.1:5184:8080`) ve ekip kullanımı için önüne HTTPS kullanan bir ters proxy yerleştirin.

:::

## PostgreSQL: `compose.release.postgres.yaml` {#postgresql-composereleasepostgresyaml}

Ek yapılandırma, bir `postgres` hizmeti (özet değeriyle sabitlenmiş, `0.8.7-pg17` sürümündeki resmî `pgvector/pgvector` görüntüsü) ekler ve
ContextIndex'in yönetim veritabanını bu hizmete yönlendirir.

### `.env` dosyası {#the-env-file}

```bash title=".env"
CONTEXTINDEX_IMAGE=ghcr.io/context-index/contextindex
CONTEXTINDEX_VERSION=<version>
CONTEXTINDEX_DB_PASSWORD=<random password of the application role>
CONTEXTINDEX_DB_SUPERUSER_PASSWORD=<a different random password of the superuser postgres>
```

Parolaları örneğin `openssl rand -hex 24` komutuyla oluşturun. İkisi de gereklidir: bunlar olmadan Compose başlatmayı reddeder
(`Set CONTEXTINDEX_DB_PASSWORD in .env`, `Set CONTEXTINDEX_DB_SUPERUSER_PASSWORD in .env`).

| Değişken | Varsayılan | Anlamı |
|---|---|---|
| `CONTEXTINDEX_IMAGE` | – (gerekli) | Görüntü adı, örneğin `ghcr.io/context-index/contextindex` |
| `CONTEXTINDEX_VERSION` | – (gerekli) | Açıkça belirtilmiş bir sürüm; hiçbir zaman `latest` değil |
| `CONTEXTINDEX_PORT` | `5184` | Ana makinenin geri döngü arayüzündeki port |
| `CONTEXTINDEX_DB_PASSWORD` | – (gerekli) | ContextIndex'in bağlantı kurarken kullandığı **uygulama rolünün** parolası |
| `CONTEXTINDEX_DB_SUPERUSER_PASSWORD` | – (gerekli) | Yalnızca yönetim (`psql`, `pg_dump`) için kullanılan `postgres` süper kullanıcısının parolası; ContextIndex bunu hiçbir zaman kullanmaz |
| `CONTEXTINDEX_DB_USER` | `contextindex` | Uygulama rolünün adı |
| `CONTEXTINDEX_DB_RUNTIME_USER`, `CONTEXTINDEX_DB_RUNTIME_PASSWORD` | `contextindex_runtime`, parola yok ([başlatma dosyası](#start-file) bir parola üretir) | CREATEDB yetkisi olmayan, isteğe bağlı bir çalışma zamanı rolü; parola ayarlandığında oluşturulur (aşağıya bakın) |
| `CONTEXTINDEX_PROJECTS_ON_POSTGRES` | `false` ([başlatma dosyası](#start-file) `true` yazar) | `true`: ilk başlatmada paketle gelen sunucu yeni projelerin varsayılan veritabanı olur |

### Başlatın {#start}

```bash
F="-f compose.release.yaml -f compose.release.postgres.yaml"
docker compose $F up -d
docker compose $F logs contextindex          # the setup token
```

ContextIndex, PostgreSQL sağlıklı duruma gelene kadar bekler. İlk çalıştırma kurulumu, veritabanı adımını salt okunur olarak gösterir:
<span class="ci-msg">Veritabanı yapılandırmayla belirlenmiştir (appsettings veya ortam değişkenleri): PostgreSQL + pgvector.</span>
([İlk çalıştırma kurulumu](../getting-started/first-run-setup#when-the-database-is-set-by-configuration) bölümüne bakın).

### Başlatma betiğinin oluşturdukları {#what-the-init-script-creates}

`docker/postgres/initdb/10-contextindex.sh` betiği, PostgreSQL **boş** bir birimi başlatırken süper kullanıcı olarak **bir kez** çalışır:

1. `contextindex` (veya `CONTEXTINDEX_DB_USER`) uygulama rolü: `LOGIN CREATEDB`, **süper kullanıcı değil**, `CREATEROLE`,
   çoğaltma veya `BYPASSRLS` yetkisi yok, parolası `CONTEXTINDEX_DB_PASSWORD`;
2. sonradan oluşturulan her proje veritabanında bulunması için `template1` içinde pgvector;
3. uygulama rolünün sahip olduğu, pgvector içeren `contextindex` yönetim veritabanı;
4. `CONTEXTINDEX_DB_RUNTIME_PASSWORD` ayarlandığında: yalnızca `LOGIN` yetkisine sahip bir çalışma zamanı rolü (`contextindex_runtime` veya `CONTEXTINDEX_DB_RUNTIME_USER`).

Uygulama rolü süper kullanıcıyla aynı olduğunda, iki parola aynı olduğunda veya bir ad yalnızca `a-z`, `0-9` ve `_` karakterlerinden
oluşmadığında (en fazla 63 karakter, rakamla başlamamalı) betik çalışmayı reddeder. Parolalar dosya olarak da verilebilir
(`CONTEXTINDEX_DB_PASSWORD_FILE`, Docker secrets). Değişkenleri sonradan değiştirmek hiçbir şeyi değiştirmez: betik mevcut bir
birimde bir daha çalışmaz.

:::info[Özel rolden önce oluşturulmuş birimler]

Önceki Compose dosyalarıyla oluşturulmuş birimlerde uygulama rolü yoktur: bu birimlerde ContextIndex, `contextindex` süper kullanıcısı olarak bağlanır.
Çalışmaya devam ederler. Bunları ayrı bir uygulama rolüne geçirmek için
[Yükseltme → Docker'da PostgreSQL: özel bir uygulama rolüne geçiş](./upgrading#postgresql-in-docker-switch-to-a-dedicated-application-role) bölümündeki adımları izleyin.

:::

### PostgreSQL'de proje veritabanları {#project-databases-on-postgresql}

[Başlatma dosyasıyla](#start-file) yapılan yeni bir kurulumda bu zaten yapılmıştır.

Ek yapılandırma yalnızca **yönetim** veritabanını ayarlar. PostgreSQL sunucusunu **Yönetim → Veritabanı bağlantıları** altında
kaydedene kadar yeni projeler için `/data` içinde SQLite veritabanları oluşturulur:

| Alan | Değer |
|---|---|
| <span class="ci-ui" data-key="HostOrIp">Ana bilgisayar adı veya IP adresi</span> | `postgres` (Compose ağındaki hizmet adı) |
| <span class="ci-ui" data-key="Port">Port</span> | `5432` |
| <span class="ci-ui" data-key="ProvisioningUser">Hazırlık kullanıcısı</span> | `contextindex` (uygulama rolü) |
| <span class="ci-ui" data-key="Password">Parola</span> | `CONTEXTINDEX_DB_PASSWORD` |
| <span class="ci-ui" data-key="RuntimeUser">Çalışma zamanı kullanıcısı (önerilir)</span> | Oluşturduysanız `contextindex_runtime`, aksi hâlde boş |
| <span class="ci-ui" data-key="TlsMode">SSL/TLS modu</span> | <span class="ci-ui" data-key="TlsDisable">Devre dışı (şifresiz)</span>: trafik Compose ağı içinde kalır |
| <span class="ci-ui" data-key="MaintenanceDatabase">Bakım veritabanı</span> | `postgres` |

<span class="ci-ui" data-key="ObsTestConnection">Bağlantıyı test et</span> seçeneğini seçin: her kontrolde <span class="ci-ui" data-key="CheckVerified">Doğrulandı</span> yazmalıdır (TLS devre dışıyken TLS kontrolünde
<span class="ci-ui" data-key="CheckUnknown">Bilinmiyor – test edilmedi</span> yazar). Ardından aynı sayfada yeni projeler için varsayılan olarak PostgreSQL'i seçin.
[pgvector ile PostgreSQL](./postgresql) ve [PostgreSQL bağlantı denetimleri başarısız oluyor](../troubleshooting/postgresql-connection) bölümlerine bakın.

PostgreSQL portu ana makinede yayımlanmaz. Sunucuyu kapsayıcı üzerinden yönetin:

```bash
docker compose $F exec postgres psql -U postgres -d contextindex
```

## Kaynaktan: `compose.yaml` {#from-source-composeyaml}

```bash
docker compose up --build -d                                              # SQLite
docker compose -f compose.yaml -f compose.postgres.yaml up --build -d     # PostgreSQL (the same .env variables for the database)
docker compose logs contextindex                                          # the setup token
```

`compose.yaml` dosyası, `docker/Dockerfile` dosyasını derleyerek `contextindex:local` görüntüsünü oluşturur ve `127.0.0.1:5184` adresinde yayımlar.
Güvenlik sıkılaştırma seçenekleri ve ayrı bir model birimi yoktur; geliştirme ve testler için kullanın.

## Kaynaklar ve Git {#sources-and-git}

- Kaynakları **salt okunur** olarak (`:ro`) bağlayın ve kapsayıcı yollarını (`/sources/...`) kaydedin.
- Git, dosyaları kapsayıcı kullanıcısından (UID 1654) farklı bir kullanıcıya ait olan depoları "dubious ownership" mesajıyla reddeder.
  Bu durumda çalışma ağacı klasörü düz dosyalar olarak okunur (dal, commit veya commit edilmemiş değişiklik işareti olmadan). Kapsayıcıyı
  sahibinin UID değeriyle çalıştırın (hizmette `user: "1000:1000"`) veya **yalnızca güvenilir depolar için** hizmetin
  `environment` bölümüne `CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES: "true"` ekleyin. Görüntü bu ayarı belirlemez.
- İzleme modu, ana makineden dosya sistemi olaylarına ihtiyaç duyar. Docker Desktop'a bağlanan bir Windows sürücüsündeki klasörler bu
  olayları iletmez; bu nedenle [başlatma dosyasının](#start-file) Windows'ta bağladığı klasörler *İzleme* modunda her dakika denetlenir.
  Windows'ta kendiniz bağladığınız klasörler için ve macOS'ta değişiklikler algılanmıyorsa *Aralık* modunu kullanın.

## Yapılandırma {#configuration}

Yapılandırma anahtarları, ayırıcı olarak `__` kullanan, `contextindex` hizmetinin ortam değişkenleridir:

```yaml
    environment:
      ContextIndex__DeploymentMode: Local
      ContextIndex__Chat__Allowed: "false"          # example: remove the AI chat
```

Kapsayıcıdaki CLI (`docker compose exec contextindex contextindex …`) aynı değişkenleri görür. Yerel modda
`localhost` ve `127.0.0.1` dışındaki ana bilgisayar adları için `AllowedHosts` ayarını belirleyin. Bir ekip sunucusu, ters proxy arkasında Merkezi modda çalışır:
[Dağıtım modları](../administration/deployment-modes) bölümüne bakın.

### Eklenti kataloğu {#plugin-catalog}

Resmî imajda (`DOTNET_RUNNING_IN_CONTAINER=true`) imzalı eklenti kataloğunun adresi yalnızca yapılandırmadan gelir: `ContextIndex__Plugins__Catalog__Url` (https) değerini ayarlayın. Yöneticiler orada adresi arayüzden, API'den veya CLI'dan ayarlayamaz ya da değiştiremez (`409`, sorun kodu `plugin-catalog-locked`); `ContextIndex__Plugins__Catalog__Enabled` de belirlemediği sürece kataloğu açıp kapatmak serbesttir. Geliştirme için yerel http adresleri kapsayıcıda hiçbir zaman kabul edilmez. Bkz. [Eklentiler](../administration/plugins#plugin-catalog-by-configuration).

```yaml
    environment:
      ContextIndex__Plugins__Catalog__Url: https://plugins.example.org/index.json
      ContextIndex__Plugins__Catalog__Enabled: "true"
```

## Sürüm yükseltmeleri, yedekler ve güncellemeler {#upgrades-backups-and-updates}

- **Sürüm yükseltme:** `CONTEXTINDEX_VERSION` değerini yeni sürüme ayarlayın, `pull` ve `up -d` komutlarını çalıştırın. SQLite başlangıçta yedeklenir ve sürümü yükseltilir;
  PostgreSQL için önce `pg_dump` ve `contextindex migrate --confirm-backup` gerekir. [Yükseltme](./upgrading#docker) bölümüne bakın.
- **Yedekleme:** `docker compose -f compose.release.yaml exec contextindex contextindex backup` komutu, doğrulanmış bir yedeği
  `/data/backups` dizinine yazar; `docker compose -f compose.release.yaml cp contextindex:/data/backups ./backups` komutuyla dışarı kopyalayın.
  [Yedekleme ve geri yükleme](./backup-and-restore#docker) bölümüne bakın.
- **Yönetim → Güncellemeler** yeni sürümleri gösterir ancak kapsayıcı içinde bunları indiremez (kapsayıcıyı algılar); güncellemeyi
  her zaman yukarıdaki komutlarla siz yaparsınız. ContextIndex'in Docker soketine erişimi yoktur.

## Sorun giderme {#troubleshooting}

| Belirti | Neden | Çözüm |
|---|---|---|
| `Set CONTEXTINDEX_IMAGE in .env (e.g. ghcr.io/<owner>/contextindex)` veya `Set CONTEXTINDEX_VERSION in .env to an explicit release version` | `.env` dosyasında değişken eksik. | Değişkeni ekleyin; dosya Compose dosyalarının yanında olmalıdır (veya `--env-file` kullanın). |
| <span class="ci-msg" data-key="SetupTokenInvalid">Kurulum token'ı geçersiz.</span> | Token daha yenisiyle değiştirilmiş veya yanlış girilmiş. | En yeni token'ı günlükten kopyalayın veya yeni bir token oluşturun: `docker compose $F exec contextindex contextindex setup-token --new`. |
| <span class="ci-msg" data-key="SetupTokenExpired">Kurulum token'ının süresi doldu. Yenisini isteyip girin.</span> | Token 30 dakikadan eski. | Kurulum sayfasında <span class="ci-ui" data-key="SetupTokenRequest">Yeni token iste</span> seçeneğini kullanın ve token'ı günlükten kopyalayın. |
| Kurulumdaki bağlantı testi, ana bilgisayar olarak `localhost` veya `127.0.0.1` girildiğinde başarısız oluyor | Kapsayıcının içinde `localhost`, PostgreSQL değil, ContextIndex kapsayıcısının kendisidir. | PostgreSQL aynı Compose projesindeyse hizmet adını, `postgres`, girin. PostgreSQL ana makinedeyse `host.docker.internal` girin; Linux'ta ayrıca `contextindex` hizmetine `extra_hosts: ["host.docker.internal:host-gateway"]` ekleyin (`docker run`: `--add-host=host.docker.internal:host-gateway`). ContextIndex doğrudan makineye kuruluysa (msi, pkg, deb, rpm, arşiv): `localhost` doğrudur. [İlk çalıştırma kurulumu → Hangi ana bilgisayar?](../getting-started/first-run-setup#which-host-docker-and-localhost) bölümüne bakın. |
| `postgres` günlüğünde `contextindex init: CONTEXTINDEX_DB_PASSWORD must differ from the superuser password` | İki parola aynı. | İki farklı parola seçin, birimi kaldırın (`docker volume rm <project>_contextindex-postgres`, yalnızca yeni ve boşsa) ve yeniden başlatın. |
| ContextIndex sürekli `postgres` hizmetini bekliyor | Başlatma betiği başarısız olduğu için sağlık kontrolü hiçbir zaman başarılı olmuyor. | `docker compose $F logs postgres` komutunu çalıştırın; değişkenleri düzeltin; başarısız bir başlatma işlemi eksik bir birim bırakır, bu birimi kaldırın. |
| `CONTEXTINDEX_DB_PASSWORD` değerini değiştirmek ContextIndex'in erişimini engelliyor | Rolün parolası, ilk başlatmada bir kez ayarlanmış. | PostgreSQL'de de değiştirin: `ALTER ROLE contextindex PASSWORD '…'` (`postgres` olarak), ardından yeniden başlatın. |
| Bağlanan bir klasör dizinlenmiyor | Klasör bağlanmamış, kapsayıcı yolu yanlış veya UID 1654 için okuma izni yok. | `volumes` bölümünü kontrol edin, `/sources/...` yolunu kaydedin, izinleri kontrol edin. |
| <span class="ci-msg" data-key="SourcePathHostFolderNotShared">D:\docs, bilgisayarınızda Docker'daki ContextIndex'in göremediği bir klasör. Başlatma dosyasını (start-contextindex) yeniden çalıştırıp bu klasörü ya da üstündeki bir klasörü ekleyin veya klasörü Compose dosyanıza bağlayın; ardından yeniden seçin.</span> | Bilgisayarınızdaki klasör kapsayıcıya bağlanmamış. | [Başlatma dosyasını](#start-file) yeniden çalıştırıp klasörü (veya üstündeki bir klasörü) ekleyin ya da Compose dosyanıza bağlayın. |
| `Not added: … holds this folder with the database passwords (.env)` veya `… is a whole drive` | Başlatma dosyası bir sürücüyü, işletim sistemi klasörünü ve başlatma klasörünü içeren bir klasörü reddeder. | Projelerinizi içeren klasörü seçin. |
| Bir deponun Git bilgileri eksik | Git'in sahiplik kontrolü. | [Kaynaklar ve Git](#sources-and-git) bölümüne bakın. |
| *400 Bad Request* | Yerel modda başka bir ana bilgisayar adıyla açılmış. | `http://127.0.0.1:5184` adresini kullanın veya `AllowedHosts` ayarını belirleyin. |

Daha fazlası: [Sorun giderme](../troubleshooting/).

## İlgili sayfalar {#related-pages}

- [İlk çalıştırma kurulumu](../getting-started/first-run-setup)
- [pgvector ile PostgreSQL](./postgresql)
- [Yükseltme](./upgrading), [Yedekleme ve geri yükleme](./backup-and-restore), [Kaldırma](./uninstall)

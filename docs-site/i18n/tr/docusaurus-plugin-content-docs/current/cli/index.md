---
title: "CLI başvurusu"
description: "contextindex komutu: nereden edinildiği, veri dizinini ve veritabanını nasıl bulduğu, seçenekleri, çıktısı ve çıkış kodları."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

`contextindex`, ContextIndex'in komut satırı aracıdır. Bir yöneticinin veya kullanıcının web arayüzünde yapabildiği her şey bu araçla
da yapılabilir: projeler ve klasörleri, dizinleme çalışmaları, arama ve bilgi görünümleri, kullanıcılar, izinler ve API anahtarları,
donanımlarıyla birlikte embedding ve sohbet modelleri, izleme, günlükler, denetim günlüğü, ayarlar, bildirimler, güncellemeler ve
eklentiler. Ayrıca kodlama ajanları için yerel MCP sunucusunu çalıştırır, ilk yöneticiyi oluşturur, hesapları kurtarır, veritabanı
geçişlerini uygular ve doğrulanmış yedekler oluşturur.

İki modda çalışır:

- **Yerel mod** (varsayılan): işlem içinde, **doğrudan veri dizini ve veritabanı üzerinde**. Sunucu, API anahtarı veya oturum açma
  gerektirmez: veri dizinine erişerek aracı çalıştırabilen herkes yerel yönetici olarak işlem yapar. Aynı veri dizininde aynı anda
  çalışan bir web uygulaması değişiklikleri görür (bkz. [Web uygulamasıyla birlikte çalıştırma](#running-next-to-the-web-app)).
- **Uzak mod**: `--server <url>` (veya `CONTEXTINDEX_SERVER`) ile komut, çalışan bir sunucunun HTTP API'sini bir API anahtarıyla
  çağırır ([Uzak mod](./remote-mode.md)). Çalışan bir sunucunun bellekte tuttuklarını değiştiren komutlar (cihazlar, yüklü modeller,
  dizinleme çalışmaları, günlükler, oturum açma politikası, bildirim kanalları, izleme) yalnızca bu şekilde çalışır.

Her komut; seçenekleri, modu, uç noktası ve denetim kayıtlarıyla birlikte, doğrudan araçtan üretilen
[komut başvurusunda](./reference.mdx) listelenir.

## Komutlar {#commands}

Komutların biçimi `contextindex <noun> <verb> [arguments] [options]` şeklindedir. Gruplar (tüm komutlar: [komut başvurusu](./reference.mdx)):

| Grup | Kapsadıkları | Mod | Sayfa |
|---|---|---|---|
| `mcp` | Kodlama ajanları için stdin/stdout üzerinde çalışan, salt okunur yerel MCP sunucusu | yerel | [contextindex mcp](./mcp.md) |
| `index`, `indexing status`, `runs …` | Projeleri dizinleme (bu işlem içinde veya sunucuda çalışmaları kuyruğa alarak); canlı ilerlemeyle çalışma durumu, günlük, tanılama, iptal, yeniden deneme | ikisi de / uzak | [contextindex index](./index-command.md) |
| `search`, `documents …`, `entities …`, `tables show`, `graph …`, `reports …` | Arama ve bilgi görünümleri | ikisi de / uzak | [contextindex search](./search.md) |
| `projects …` | Projeleri oluşturma, gösterme, güncelleme, etkinleştirme, devre dışı bırakma ve kaldırma; klasörler, dosya kuralları, bağlantılar, Git, yapı, embedding modeli, veritabanı | ikisi de / uzak | [contextindex projects](./projects.md) |
| `api-keys …` | API anahtarlarını oluşturma (kullanıcı, kapsamlar, geçerlilik süresi), listeleme ve iptal etme | ikisi de | [Uzak mod](./remote-mode.md#api-keys) |
| `users …`, `permissions …`, `sign-in …`, `oauth-clients …` | Kullanıcılar, proje izinleri, oturum açma politikası, OAuth istemcileri; `setup-admin`, `reset-password`, `unlock`, `reset-sign-in-methods` | ikisi de / uzak | [Kullanıcılar](./users.md) |
| `account …`, `alerts …` | Kendi bildirimlerin, dilin ve kullanımın; bildirim zili | uzak | [komut başvurusu](./reference.mdx#account) |
| `models …`, `embedding …` | Embedding modelleri (katalog ve Hugging Face), profiller, donanım (cihazlar, sabitleme, boşta bellekten kaldırma, yükleme ve bellekten kaldırma), DirectML | ikisi de / uzak | [contextindex models](./models.md) |
| `chat …` | Konuşmalar ve sohbet modelleri (indirme, yükleme, çıkarma, cihazlar, ayarlar, gizli değerler) | uzak | [komut başvurusu](./reference.mdx#chat) |
| `monitoring …`, `logs …`, `observability …`, `audit …` | İzleme, günlük deposu, telemetri dışa aktarımı, denetim günlüğü | uzak (audit: ikisi de) | [komut başvurusu](./reference.mdx#monitoring) |
| `settings …`, `notifications …`, `updates …`, `usage-statistics …`, `database …`, `connectors …`, `storage …`, `source-policy …`, `support` | Sistem yönetimi | ikisi de / uzak | [komut başvurusu](./reference.mdx#settings) |
| `plugins …` | Eklenti paketleri, onaylar, lisanslar, yayıncı anahtarları | ikisi de / uzak | [contextindex plugins](./plugins.md) |
| `token-analytics …`, `diagnostics`, `extensions …`, `top-bar …`, `ui-contributions …`, `cloud …` | Token analizi, tanılama, uzantı noktaları ve hızlandırma, üst çubuk, eklenti sayfaları ve eylemleri, ContextIndex Cloud | başvuruya bak | [komut başvurusu](./reference.mdx#token-analytics) |
| `setup-token`, `migrate`, `backup`, `info`, `version`, `service …` | Kurulum, şema geçişleri, yedekler, kurulum ayrıntıları, hizmet | yerel | [contextindex migrate](./migrate.md), [backup](./backup.md), [info](./info.md), [service](./service.md) |
| `help`, `--help`, `-h` | Kullanım metnini yazdırır | – | [aşağıda](#usage-text) |

## Nereden edinilir {#where-to-get-it}

| Kurulum | CLI | Çalıştırma komutu |
|---|---|---|
| Sürüm arşivi (Windows, Linux, macOS) | Arşivdeki `web/` klasörünün yanında bulunan `cli/` klasörü. Kendi kendine yeterlidir: .NET kurulumu gerekmez. | `cli/contextindex` (Windows: `cli\contextindex.exe`) |
| .NET aracı (`win-x64`, `win-arm64`, `linux-x64`, `linux-arm64`, `osx-arm64`) | Sürümün `dotnet tool install` ile yüklenen `ContextIndex.Cli*.nupkg` paketleri ([aşağıda](#net-tool)). Çerçeveye bağımlıdır: .NET 11 SDK gerektirir. | `contextindex` (genel kurulumdan sonra `PATH` üzerinde bulunur) |
| Docker görüntüsü | `/app/cli` içinde bulunur; kapsayıcının `PATH` ortam değişkeninde bir `contextindex` sarmalayıcısı vardır | `docker compose exec contextindex contextindex <command>` |
| Kaynaktan | `src/ContextIndex.Cli` projesi (derleme adı `contextindex`) | `dotnet run --project src/ContextIndex.Cli -- <command>` |
| Kendi derlemen | `dotnet publish src/ContextIndex.Cli -c Release -o <dir>` (çerçeveye bağımlıdır: ASP.NET Core 11 çalışma zamanı gerektirir) | `<dir>/contextindex` |

### .NET aracı olarak {#net-tool}

.NET 11 SDK'nın kurulu olduğu yerlerde (geliştirici makineleri), CLI, `contextindex` komutuyla çalışan bir .NET aracı olarak
yüklenebilir. Arşivlerdeki `cli/` ile aynı programdır, ancak çerçeveye bağımlıdır: SDK'nın .NET 11 ve ASP.NET Core 11 çalışma
zamanlarında çalışır ve `dotnet tool update` komutu programı yenisiyle değiştirir.

Her sürüm altı paket içerir: `ContextIndex.Cli.<version>.nupkg` (yüklerken adını belirttiğin paket) ve `win-x64`, `win-arm64`,
`linux-x64`, `linux-arm64` ve `osx-arm64` için yalnızca ilgili platformun yerel kitaplıklarını (ONNX Runtime, SQLite) içeren birer
`ContextIndex.Cli.<rid>.<version>.nupkg` paketi. `dotnet tool install` komutu doğru paketi seçer; bu nedenle altısının tamamını (veya en azından
ilk paketi ve platformuna ait paketi) tek bir klasöre indir ve doğrula (`sha256sum -c SHA256SUMS.txt --ignore-missing` ve `SHA256SUMS.txt` dosyasının imzası,
[İndirilen bir dosyayı doğrulama](../installation/verify-download.md#net-tool)).

| Görev | Komut |
|---|---|
| Yükleme | `dotnet tool install -g ContextIndex.Cli --version 0.9.0-beta.1 --source <folder>` (ön sürümler için tam `--version` değeri gerekir) |
| Güncelleme | `dotnet tool update -g ContextIndex.Cli --version 0.9.0-beta.2 --source <folder of the new release>` |
| Denetleme | `contextindex --version` |
| Kaldırma | `dotnet tool uninstall -g ContextIndex.Cli` |

**`--source <folder>`** seçeneğini kullan: yalnızca indirilen paketlerden yükleme yapar, çevrimdışı çalışır ve başka bir paket
kaynağından aynı adlı bir paketi alamaz. `--add-source <folder>` seçeneği de çalışır, ancak nuget.org gibi yapılandırılmış paket
kaynaklarını da sorgular; paketler bu kaynaklarda yayımlanmaz. `-g` yerine `--tool-path <dir>` seçeneğini kullanmak, seçtiğin bir klasöre yükleme yapar.

Araç, web barındırıcısı ve arşiv CLI'sı ile aynı veri dizinini kullanır (`--data`, `ContextIndex__DataDirectory` veya platformun
varsayılanı). Aracı ve web barındırıcısını **aynı sürümde** tut: olağan komutlar ve stdio MCP sunucusu mevcut bir veritabanı şemasını
hiçbir zaman yükseltmez ve daha yeni bir şemayı reddeder ([Şema kuralları](#schema-rules), [Yükseltme](../installation/upgrading.md)). Diğer
platformlar (örneğin `osx-x64` veya Alpine/musl) için araç paketi yoktur; arşivleri kullan veya kaynaktan derle.

:::tip[PATH ortam değişkenine ekle]

Kodlama ajanları `contextindex mcp` komutunu kendileri başlatır. Düz `contextindex` komutunun her kabukta çalışması için ajanlara
yürütülebilir dosyanın tam yolunu ver veya kurulumun `cli` klasörünü `PATH` ortam değişkenine ekle.
[CLI'yi kurma](./install.md) sayfası bunun Windows, Linux, macOS ve Docker'da nasıl yapılacağını ve komut *not recognized* hatası
verdiğinde ne yapman gerektiğini gösterir.

:::

Docker görüntüsünde sarmalayıcı, kapsayıcının ortamıyla `dotnet /app/cli/contextindex.dll` komutunu çalıştırır. Buradaki veri dizini
`/data` yoludur (`ContextIndex__DataDirectory=/data`), dolayısıyla kapsayıcıdaki bir komut web uygulamasıyla aynı veriler üzerinde çalışır:

```bash
docker compose exec contextindex contextindex info
docker compose exec contextindex contextindex models download
```

## Kullanım {#usage}

```text
contextindex <command> [arguments] [options]
```

### Bağımsız değişkenler ve seçenekler {#arguments-and-options}

- Bir komut bir ila üç sözcükten oluşur (`index`, `projects add`, `embedding hardware pin`); ilk sözcüklerle eşleşen en uzun komut
  geçerli olur. `--` ile başlamayan sonraki her sözcük konumsal bir bağımsız değişkendir (örneğin `index` komutunun proje kimlikleri
  veya bir `search` sorgusunun sözcükleri).
- `--name value` ve `--name=value` bir seçenek belirler. Her komut, seçeneklerinden hangilerinin **bayrak** olduğunu (değer almadığını)
  bilir; bu nedenle bir bayrak sonraki sözcüğü hiçbir zaman değer olarak almaz. `--flag=value` bir hatadır
  (<span class="ci-msg">error: The option '--json' takes no value.</span>).
- İki kez verilen bir seçenek **son** değerini korur; başvuruda *tekrarlanabilir* olarak işaretlenen seçenekler (örneğin `--folder`) bunun istisnasıdır.
- **Bilinmeyen seçenekler hatadır.** Her komut yalnızca kendi seçeneklerini ve genel seçenekleri kabul eder. Diğer tüm seçenekler ve
  değeri eksik olan bir seçenek, komutu herhangi bir işlem yapmadan durdurur; komutun yardımı gösterilir ve çıkış kodu `2` olur:
  <span class="ci-msg">error: Unknown option '--projct' for 'search'. Its options: --project, --mode, --limit, ….</span>,
  <span class="ci-msg">error: Unknown option '--full': 'mcp' has no options.</span> veya
  <span class="ci-msg">error: The option '--project' needs a value.</span>
- `contextindex <command> --help` komutun kullanımını, modunu, uç noktasını, denetim kayıtlarını ve seçeneklerini yazdırır (çıkış kodu `0`);
  tek başına `contextindex <noun>`, varsa `<noun> list` komutunu çalıştırır (`projects`, `models`, `plugins`), yoksa o grubun komutlarını listeler.
- Seçenekler komuttan sonra herhangi bir yerde bulunabilir; `--data`, `--server` ve `--api-key-file` komuttan önce de gelebilir.
- Yıkıcı komutlar, web arayüzünün onay iletişim kutuları gibi, işlem yapmadan önce sorar. Terminal yoksa (betikler, yönlendirilmiş
  girdi) `--yes` gerekir; arayüzdeki yazılı onaylar (bir proje kimliği, `DELETE`, `CHANGE ALL`, bir eklenti kimliği) istemde yazılır
  veya `--yes` ile verilir.

:::warning[Yolları ve sorguları tırnak içine al]

Boşluk, noktalı virgül veya kabuk karakterleri içeren değerleri tırnak içine al; örneğin `--folder "docs=C:\My docs;kind=documentation"`.
PowerShell ve bash ortamlarında, tırnak içine alınmamış `;` karakteri komutu sonlandırır.

:::

### Genel seçenekler {#global-option}

| Seçenek | Etkisi |
|---|---|
| `--data <dir>` | Yerel mod: bu çağrının veri dizini. `ContextIndex__DataDirectory` ve `CONTEXTINDEX_DATA` değerlerini geçersiz kılar. |
| `--server <url>` | Uzak mod: sunucunun adresi (varsayılan `CONTEXTINDEX_SERVER`). `--data` ile birlikte kullanılamaz. |
| `--api-key-file <file>` | Uzak mod: API anahtarını içeren bir dosya (varsayılan `CONTEXTINDEX_API_KEY`). Anahtar hiçbir zaman komut satırında bir seçenek olarak verilmez. |
| `--json` | Sonucu JSON olarak yazdırır (uzak modda API'nin JSON'u). Her okuma komutunda bulunur. |
| `--yes` | Yıkıcı bir eylemi sormadan onaylar (betikler). |
| `--help` | Komutun yardımını gösterir. |

### Kullanım metni {#usage-text}

`contextindex help`, `contextindex --help` ve `contextindex -h` komutları kullanım metnini yazdırır ve `0` çıkış koduyla sonlanır;
komut belirtilmeden çalıştırılan `contextindex` de bu metni yazdırır, ancak `1` çıkış koduyla sonlanır. Metin her komutu modu
(`L` yerel, `R` uzak, `LR` ikisi de) ve özetiyle listeler ve [komut başvurusuyla](./reference.mdx) aynı tanımlardan üretilir.
Bilinmeyen bir komut, <span class="ci-msg">error: Unknown command '&lt;command&gt;'.</span> mesajını ve ardından kullanım metnini
yazdırır; çıkış kodu `2` olur.

```text
ContextIndex command-line tool

Usage: contextindex <command> [arguments] [options]

Commands (contextindex <command> --help shows the options of a command; L = local, R = remote mode):

  mcp                                          L   Run the local read-only MCP server on stdio (for coding agents).

  index [project ...]                          LR  Index projects: in this process (local), or queue runs on the server (remote; --wait follows them).

  search <query>                               LR  Search the index (hybrid, keyword or semantic).
  …
```

## Yapılandırma {#configuration}

CLI, yapılandırmasını yalnızca **ortam değişkenlerinden** ve `--data` seçeneğinden okur. `appsettings.json` dosyasını (ne kendisininkini
ne de web uygulamasınınkini) **okumaz** ve `--Section:Key=value` biçimindeki geçersiz kılmaları kabul etmez. Yöneticinin web uygulamasının
`appsettings.json` dosyasına eklediği ayarlar, CLI için ortam değişkenleri olarak yeniden belirtilmelidir; aksi takdirde CLI varsayılanlarını kullanır.

Ortam değişkenleri standart .NET biçimini kullanır: `ContextIndex__Database__Provider`, `ContextIndex:Database:Provider` anahtarına
karşılık gelir. [Yapılandırma başvurusundaki](../administration/configuration-reference.mdx) her anahtar bu şekilde ayarlanabilir.
CLI için en önemli olanlar:

| Değişken | Kullanım amacı |
|---|---|
| `ContextIndex__DataDirectory` | Veri dizini (`--data` ile geçersiz kılınır). İçindeki `%VARIABLES%` ifadeleri genişletilir. |
| `CONTEXTINDEX_DATA` | Ne `--data` ne de `ContextIndex__DataDirectory` ayarlandığında kullanılan veri dizini. |
| `ContextIndex__Database__Provider` | `Sqlite` veya `PostgreSql`. Bu değerin (veya bir bağlantı dizesinin) ayarlanması, veritabanını "yapılandırmayla belirlenmiş" hâle getirir. |
| `ContextIndex__Database__ConnectionString` | Yönetim veritabanı. `PostgreSql` için gereklidir; bu değer olmadan CLI şu mesajla durur: <span class="ci-msg">A connection string is required for PostgreSQL (ContextIndex__Database__ConnectionString).</span> |
| `ContextIndex__Database__Migrations__BackupDirectory` | `backup` yedeklerinin ve `migrate` komutunun yükseltme öncesi yedeklerinin kaydedildiği yer (varsayılan `<data>/backups`). |
| `ContextIndex__Database__Migrations__LockTimeoutSeconds` | `migrate` komutunun şemayı değiştiren başka bir işlemi ne kadar süre beklediği (varsayılan `120`). |
| `ContextIndex__DataProtection__CertificatePath`, `ContextIndex__DataProtection__CertificatePassword` | Anahtar halkasını depolama sırasında şifreleyen PFX sertifikası. Web uygulamasınınkiyle aynı olmalıdır. |
| `ContextIndex__Plugins__Enabled` | Eklenti yükleme, varsayılan olarak açıktır; değer `false` olduğu sürece `plugins install` reddedilir. |
| `ContextIndex__AllowedSourceRoots__0`, `__1`, … | `projects add` komutunun klasörleri denetlerken kullandığı izin verilen kaynak kökleri. |
| `ContextIndex__Models__DownloadBaseUrl` | `models download` için bir yansı. |
| `CONTEXTINDEX_ADMIN_PASSWORD` | İstem gösterilmeden kullanılan `setup-admin` ve `reset-password` parolası. |
| `CONTEXTINDEX_USER_PASSWORD` | İstem gösterilmeden kullanılan `users create` parolası. |
| `CONTEXTINDEX_SECRET` | İstem gösterilmeden kullanılan `sign-in secret-set`, `chat secrets set` ve `notifications set --smtp-password` değeri. |
| `CONTEXTINDEX_DB_CONNECTION_STRING` | `--connection-string` ile kullanılan `database test` ve `database select` komutlarının bağlantı dizesi. |
| `CONTEXTINDEX_DB_PASSWORD`, `CONTEXTINDEX_DB_RUNTIME_PASSWORD` | `connectors save` için parolalar; böylece bağlayıcı dosyasında yer almazlar. |
| `CONTEXTINDEX_SERVER`, `CONTEXTINDEX_API_KEY` | Uzak mod: sunucu ve API anahtarı ([Uzak mod](./remote-mode.md)). |
| `Logging__LogLevel__ContextIndex` | Daha fazla günlük çıktısı; örneğin `Information` veya `Debug` (varsayılan: yalnızca uyarılar ve hatalar). |

### Veri dizini {#the-data-directory}

Şu sırayla seçilir:

1. `--data <dir>`;
2. `ContextIndex__DataDirectory`;
3. `CONTEXTINDEX_DATA`;
4. platformun varsayılanı: Windows `%LOCALAPPDATA%\ContextIndex`, macOS `~/Library/Application Support/ContextIndex`, Linux
   `$XDG_DATA_HOME/contextindex`, bu yoksa `~/.local/share/contextindex`.

Varsayılan, komutu çalıştıran **kullanıcıya** bağlıdır. Web uygulaması başka bir hesap altında hizmet olarak veya yapılandırmasında
belirtilmiş bir veri diziniyle çalışıyorsa, CLI için de aynı dizini `--data` veya `ContextIndex__DataDirectory` ile belirt. Klasörün
içeriği için [Veri dizini](../administration/data-directory.md) sayfasına bak.

Her yerel komut, kullandığı dizini standart hata akışına yazar (`Local mode, data directory: …`). CLI ayrıca bu bilgisayarda bir ContextIndex
hizmeti arar (Windows hizmeti, systemd birimi veya launchd arka plan programı). Hizmet başka bir dizin kullanıyorsa:

- `--data`, `ContextIndex__DataDirectory` veya `CONTEXTINDEX_DATA` olmadan verilen, veri değiştiren bir komut **çalıştırılmaz** (çıkış kodu
  `2`);
- yalnızca okuyan bir komut ve dizinini senin seçtiğin her komut, hizmetin o dizini görmediğini belirten bir `warning:` ile çalışır.

Varsayılan dizin hizmetin dizinine geçmez, çünkü oradaki anahtar halkası ve dosya izinleri hizmet hesabına aittir. Çalışan kuruluma ulaşmak
için [uzak modu](./remote-mode.md) kullan.

### Veritabanı {#the-database}

CLI, web uygulamasıyla aynı veritabanını kullanır; veritabanı şu sırayla seçilir:

1. **Yapılandırma**: `ContextIndex__Database__Provider` ve/veya `ContextIndex__Database__ConnectionString` ayarlanmışsa;
2. veri dizinindeki **`database.json`**: ilk çalıştırma kurulumu sırasında veya *Yönetim → Veritabanı* altında kaydedilen seçim. Bağlantı
   dizesi, `<data>/keys` yolundaki anahtar halkasıyla şifrelenir;
3. **Varsayılan**: `<data>/contextindex.db` yolunda SQLite.

`contextindex info` komutu, bu üç kaynaktan hangisinin geçerli olduğunu gösterir (`databaseSource`: `configuration`, `database.json` veya `default`).

:::warning[Aynı hesap, aynı anahtarlar]

CLI, `database.json` dosyasının şifresini kurulumun anahtar halkasıyla çözer. Windows'ta anahtarlar, onları oluşturan **kullanıcı
hesabı** için DPAPI ile korunur (bir sertifika yapılandırılmadığı sürece): CLI aracını web uygulamasının hizmet hesabıyla çalıştır;
aksi takdirde anahtar halkası okunamaz. Linux ve macOS'ta, web uygulaması için kullanılanla aynı `ContextIndex__DataProtection__CertificatePath`
değerini yapılandır.

:::

### Şema kuralları {#schema-rules}

Çoğu komut yeni, boş bir veritabanı **oluşturabilir**, ancak mevcut bir veritabanını hiçbir zaman **yükseltmez**. Veritabanına daha eski
bir sürüm tarafından yazılmışsa şu mesajla durur: <span class="ci-msg">The database schema is older than this ContextIndex version (&lt;version&gt;; pending
migrations: &lt;list&gt;). Ordinary commands never upgrade an existing database: run 'contextindex migrate' (or start the web host)
first.</span> **Daha yeni** bir sürüme ait veritabanı her komut tarafından reddedilir. Yalnızca `migrate` (ve web uygulaması) yükseltme yapar;
`migrate status` ve `backup` komutları eski, yeni ve henüz başlatılmamış veritabanlarında çalışır. `mcp` hiçbir zaman veritabanı oluşturmaz veya değiştirmez.
Ayrıntılar [contextindex migrate](./migrate.md) sayfasındadır.

## Çıktı {#output}

- Sonuçlar **standart çıktıya** yazılır: düz metin (tablolar ve `name: value` satırları) veya `--json` ile JSON (her okuma komutunda;
  uzak modda API'nin JSON'u). `info` her zaman JSON yazdırır.
- **Uyarılar** (`warning: ` ile başlayan satırlar), **hatalar** (`error: `), notlar (`note: `), ilerleme bilgisi, istemler ve tüm günlükler
  **standart hataya** yazılır. Bu nedenle standart çıktıyı yönlendirmek yalnızca sonuçları yakalar; `api-keys create` oraya yalnızca
  gizli değeri yazdırır.
- Günlük düzeyi: varsayılan olarak uyarılar ve hatalar. Daha fazla ayrıntı: `Logging__LogLevel__ContextIndex=Information`.
- Metinler İngilizcedir; CLI, arayüz dillerini kullanmaz.

## Çıkış kodları {#exit-codes}

| Kod | Anlamı |
|---|---|
| `0` | Başarılı. Ayrıca: `help`, `--help`, `-h`; sonuç bulunamayan bir arama; tüm projeler *Succeeded* veya *CompletedWithErrors* durumuyla tamamlandığında `index`. |
| `1` | Komut belirtilmemiştir (kullanım metni yazdırılır). `index`: en az bir proje başarısız olmuş, iptal edilmiş veya başka bir işlem tarafından dizinlenmekteydi. `runs show --watch`: çalışma başarılı olmamıştır. `models verify`: bir dosya eksiktir veya sağlama toplamı yanlıştır. `models delete`: model yüklü değildir. `migrate`: bir proje veritabanı denetlenememiş veya yükseltilememiştir. Bir onay sorusu hayır ile yanıtlanmıştır. |
| `2` | Komut çalıştırılamamıştır; bir `error: …` satırı nedenini açıklar (bilinmeyen komut, bilinmeyen seçenek veya değeri eksik seçenek, eksik bağımsız değişken, doğrulama hatası, bulunamadı, çakışma, reddedilen geçiş, başarısız yedekleme, başka bir veritabanı hatası, terminal yokken eksik `--yes`, …). `migrate status`: veritabanı daha yeni bir sürüme aittir. |
| `3` | Bir **sunucuya ulaşılamamıştır** veya sunucu zamanında yanıt vermemiştir: PostgreSQL veritabanı sunucusu, model indirme sunucusu ya da uzak modda ContextIndex sunucusu (`5xx` ve `429` yanıtları da). Bir `error:` satırı, neye ulaşılamadığını ve nelerin denetlenmesi gerektiğini belirtir; örneğin <span class="ci-msg">error: Cannot reach the database server: …. Check that the server is running and reachable and the connection settings (ContextIndex__Database__ConnectionString, or database.json in the data directory), then try again.</span> Daha sonra yeniden denemek yardımcı olabilir. |
| `4` | Uzak mod: sunucu API anahtarını (`401`: bilinmeyen, süresi dolmuş veya iptal edilmiş anahtar, devre dışı bırakılmış sahip) veya izni (`403`: örneğin `write` veya `admin` kapsamı olmayan bir anahtar) reddetmiştir. |
| `service status` | `3`: yüklü ancak çalışmıyor; `4`: yüklü değil (bkz. [contextindex service](./service.md#exit-codes)). |

Betikler başarı için `0` koduna güvenebilir, `3` kodunda yeniden deneyebilir, `4` kodunda anahtarı denetleyebilir ve diğer tüm kodlarda
çıktıyı okuyabilir.

## Web uygulamasıyla birlikte çalıştırma {#running-next-to-the-web-app}

- **Dizinleme**, web uygulamasıyla aynı proje başına kilidi (`<data>/locks` yolundaki bir dosya) alır; böylece bir proje hiçbir zaman iki
  işlem tarafından aynı anda dizinlenmez. `contextindex index` komutu, web uygulamasının dizinlediği projeyi atlar ve bunu belirtir;
  `contextindex index --server …` ise çalışmayı bunun yerine sunucuda kuyruğa alır.
- Yerel modda değiştirilen **projeler ve ayarlar**, aynı veri dizinindeki web uygulamasına **sinyal olarak bildirilir**: CLI,
  `<data>/signals` klasörüne küçük bir dosya yazar; web uygulaması bunu iki saniye içinde okur ve değişiklik kendi arayüzünde yapılmış
  gibi tepki verir (klasör izleyicilerini yeniler, bir yapılandırma değişikliği çalışmasını kuyruğa alır, kaldırılan bir projenin
  çalışmalarını iptal eder, sistem ayarlarını yeniden yükler). Kullanıcılar, izinler ve API anahtarları her istekte veritabanından
  okunur (izinler yaklaşık 20 saniye önbellekte tutulur).
- CLI tarafından değiştirilen **modeller ve eklentiler** çalışan web uygulamasına yansır: indirilen bir model, uygulamanın sonraki
  dizinleme çalışmasında kullanılır; kurulan bir eklenti paketi, yeniden başlatma olmadan *Yönetim → Eklentiler* altında görünür.
- Çalışan bir sunucunun **bellekte** tuttukları (yüklü modellerin cihazları, sohbet çalışma zamanı, süren dizinleme, günlük deposu,
  oturum açma politikası, bildirim kanalları, izleme) başka bir işlemden değiştirilemez: bu komutlar yalnızca uzak modda çalışır ve
  `--server` olmadan bunu belirtir.
- **Şema değişiklikleri** bir kilitle sıraya alınır (SQLite: `<database file>.schema.lock`; PostgreSQL: danışma kilidi).
- **PostgreSQL** ile her CLI işleminin kendi bağlantı havuzları vardır. Sunucunun `max_connections` ayarında bunlar için yer bırak.
- Yerel moddaki her değişiklik denetim günlüğüne `cli` kanalında, işlemi yapan olarak `cli:<operating-system user>` ile yazılır; uzak
  modda işlemi yapan API anahtarının sahibidir ve kanal `api` olur.

## İlgili sayfalar {#related-pages}

- [ContextIndex'i Visual Studio'dan çalıştırma](developer-guide/visual-studio#contextindexcli-and-the-mcp-stdio-server): CLI aracını
  çözümden çalıştırma.
- [Bir kodlama ajanını bağlama](../mcp/connect-a-client.md): `contextindex mcp` için istemci yapılandırmaları.
- [Yapılandırma başvurusu](../administration/configuration-reference.mdx).
- [Yükseltme](../installation/upgrading.md) ve [Yedekleme ve geri yükleme](../installation/backup-and-restore.md).

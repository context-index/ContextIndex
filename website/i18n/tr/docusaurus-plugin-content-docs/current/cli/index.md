---
title: "CLI başvurusu"
description: "contextindex komutu: nereden edinildiği, veri dizinini ve veritabanını nasıl bulduğu, seçenekleri, çıktısı ve çıkış kodları."
---

`contextindex`, ContextIndex'in komut satırı aracıdır. Kodlama ajanları için yerel MCP sunucusunu çalıştırır, projeleri dizinler ve
arar, ilk yöneticiyi oluşturur, hesapları kurtarır, embedding modellerini ve eklentileri yönetir, veritabanı geçişlerini uygular ve
doğrulanmış yedekler oluşturur.

CLI, **işlem içinde, doğrudan veri dizini ve veritabanı üzerinde** çalışır. Çalışan bir web uygulamasıyla HTTP üzerinden iletişim
kurmaz ve API anahtarı ya da oturum açma gerektirmez: veri dizinine erişerek aracı çalıştırabilen herkes yerel yönetici olarak işlem
yapar. Aynı veri dizininde aynı anda çalışan bir web uygulaması değişiklikleri (projeler, modeller, eklentiler) görür ve ikisi aynı
projeyi hiçbir zaman aynı anda dizinlemez (bkz. [Web uygulamasıyla birlikte çalıştırma](#running-next-to-the-web-app)).

## Komutlar {#commands}

| Komut | İşlevi | Sayfa |
|---|---|---|
| `mcp` | Kodlama ajanları için stdin/stdout üzerinde çalışan, salt okunur yerel MCP sunucusu | [contextindex mcp](./mcp.md) |
| `index [project ...] [--full]` | Projeleri bu işlem içinde dizinler | [contextindex index](./index-command.md) |
| `search <query> [--project id] [--mode …] [--limit n]` | Dizinde arama yapar | [contextindex search](./search.md) |
| `projects list`, `projects add`, `projects remove` | Projeleri listeler, oluşturur ve kaldırır | [contextindex projects](./projects.md) |
| `setup-admin`, `reset-password`, `unlock` | İlk yöneticiyi oluşturur, parolayı sıfırlar, oturum açma kilidini kaldırır | [Kullanıcılar](./users.md) |
| `models list`, `download`, `verify`, `delete` | Yerel embedding modellerini yönetir | [contextindex models](./models.md) |
| `plugins list`, `install`, `uninstall` | Eklenti paketlerini yönetir | [contextindex plugins](./plugins.md) |
| `migrate [status]` | Şema geçişlerini gösterir veya uygular | [contextindex migrate](./migrate.md) |
| `backup`, `backup verify` | Doğrulanmış yedekler oluşturur ve denetler | [contextindex backup](./backup.md) |
| `info`, `version`, `--version` | Kurulum ayrıntılarını ve sürümü gösterir | [info ve version](./info.md) |
| `service install`, `uninstall`, `status` | Web barındırıcısını Windows hizmeti veya systemd hizmeti olarak çalıştırır | [contextindex service](./service.md) |
| `help`, `--help`, `-h` | Kullanım metnini yazdırır | [aşağıda](#usage-text) |

## Nereden edinilir {#where-to-get-it}

| Kurulum | CLI | Çalıştırma komutu |
|---|---|---|
| Sürüm arşivi (Windows, Linux, macOS) | Arşivdeki `web/` klasörünün yanında bulunan `cli/` klasörü. Kendi kendine yeterlidir: .NET kurulumu gerekmez. | `cli/contextindex` (Windows: `cli\contextindex.exe`) |
| .NET aracı (`win-x64`, `linux-x64`, `linux-arm64`, `osx-arm64`) | Sürümün `dotnet tool install` ile yüklenen `ContextIndex.Cli*.nupkg` paketleri ([aşağıda](#net-tool)). Çerçeveye bağımlıdır: .NET 11 SDK gerektirir. | `contextindex` (genel kurulumdan sonra `PATH` üzerinde bulunur) |
| Docker görüntüsü | `/app/cli` içinde bulunur; kapsayıcının `PATH` ortam değişkeninde bir `contextindex` sarmalayıcısı vardır | `docker compose exec contextindex contextindex <command>` |
| Kaynaktan | `src/ContextIndex.Cli` projesi (derleme adı `contextindex`) | `dotnet run --project src/ContextIndex.Cli -- <command>` |
| Kendi derlemeniz | `dotnet publish src/ContextIndex.Cli -c Release -o <dir>` (çerçeveye bağımlıdır: ASP.NET Core 11 çalışma zamanı gerektirir) | `<dir>/contextindex` |

### .NET aracı olarak {#net-tool}

.NET 11 SDK'nın kurulu olduğu yerlerde (geliştirici makineleri), CLI, `contextindex` komutuyla çalışan bir .NET aracı olarak
yüklenebilir. Arşivlerdeki `cli/` ile aynı programdır, ancak çerçeveye bağımlıdır: SDK'nın .NET 11 ve ASP.NET Core 11 çalışma
zamanlarında çalışır ve `dotnet tool update` komutu programı yenisiyle değiştirir.

Her sürüm beş paket içerir: `ContextIndex.Cli.<version>.nupkg` (yüklerken adını belirttiğiniz paket) ve `win-x64`, `linux-x64`,
`linux-arm64` ve `osx-arm64` için yalnızca ilgili platformun yerel kitaplıklarını (ONNX Runtime, SQLite) içeren birer
`ContextIndex.Cli.<rid>.<version>.nupkg` paketi. `dotnet tool install` komutu doğru paketi seçer; bu nedenle beşinin tamamını (veya en azından
ilk paketi ve platformunuza ait paketi) tek bir klasöre indirin ve doğrulayın (`sha256sum -c SHA256SUMS.txt --ignore-missing` ve `SHA256SUMS.txt` dosyasının imzası,
[İndirilen bir dosyayı doğrulama](../installation/verify-download.md#net-tool)).

| Görev | Komut |
|---|---|
| Yükleme | `dotnet tool install -g ContextIndex.Cli --version 0.9.0-beta.1 --source <folder>` (ön sürümler için tam `--version` değeri gerekir) |
| Güncelleme | `dotnet tool update -g ContextIndex.Cli --version 0.9.0-beta.2 --source <folder of the new release>` |
| Denetleme | `contextindex --version` |
| Kaldırma | `dotnet tool uninstall -g ContextIndex.Cli` |

**`--source <folder>`** seçeneğini kullanın: yalnızca indirilen paketlerden yükleme yapar, çevrimdışı çalışır ve başka bir paket
kaynağından aynı adlı bir paketi alamaz. `--add-source <folder>` seçeneği de çalışır, ancak nuget.org gibi yapılandırılmış paket
kaynaklarını da sorgular; paketler bu kaynaklarda yayımlanmaz. `-g` yerine `--tool-path <dir>` seçeneğini kullanmak, seçtiğiniz bir klasöre yükleme yapar.

Araç, web barındırıcısı ve arşiv CLI'sı ile aynı veri dizinini kullanır (`--data`, `ContextIndex__DataDirectory` veya platformun
varsayılanı). Aracı ve web barındırıcısını **aynı sürümde** tutun: olağan komutlar ve stdio MCP sunucusu mevcut bir veritabanı şemasını
hiçbir zaman yükseltmez ve daha yeni bir şemayı reddeder ([Şema kuralları](#schema-rules), [Yükseltme](../installation/upgrading.md)). Diğer
platformlar (örneğin `win-arm64` veya Alpine/musl) için araç paketi yoktur; arşivleri kullanın veya kaynaktan derleyin.

:::tip[PATH ortam değişkenine ekleyin]

Kodlama ajanları `contextindex mcp` komutunu kendileri başlatır. Düz `contextindex` komutunun her kabukta çalışması için ajanlara
yürütülebilir dosyanın tam yolunu verin veya kurulumun `cli` klasörünü `PATH` ortam değişkenine ekleyin.

:::

Docker görüntüsünde sarmalayıcı, kapsayıcının ortamıyla `dotnet /app/cli/contextindex.dll` komutunu çalıştırır. Buradaki veri dizini
`/data` yoludur (`ContextIndex__DataDirectory=/data`), dolayısıyla kapsayıcıdaki bir komut web uygulamasıyla aynı veriler üzerinde çalışır:

```bash
docker compose exec contextindex contextindex info
docker compose exec contextindex contextindex models download
```

## Kullanım {#usage}

```text
contextindex <command> [arguments] [--data <data-directory>]
```

### Bağımsız değişkenler ve seçenekler {#arguments-and-options}

Ayrıştırıcı bilinçli olarak küçük tutulmuştur ve hiçbir bağımlılığı yoktur:

- `--` ile başlamayan **ilk** sözcük komuttur; bundan sonraki bu tür her sözcük konumsal bir bağımsız değişkendir (örneğin
  `index` komutunun proje kimlikleri veya bir `search` sorgusunun sözcükleri).
- `--name value` ve `--name=value` bir seçenek belirler. Bir seçenek yalnızca `--full`, `--help`,
  `--accept-license`, `--version`, `--status`, `--confirm-backup`, `--skip-backup`, `--management-only`, `--allow-unverified`,
  `--json` ve `--no-start` seçeneklerinden biriyse **bayraktır** (değer almaz). Diğer tüm seçenekler, sonraki sözcük `--` ile başlamadığı sürece bu sözcüğü değer olarak alır.
- İki kez verilen bir seçenek **son** değerini korur. `projects add` komutunun `--folder` seçeneği istisnadır: tekrarlanabilir.
- **Bilinmeyen seçenekler hatadır.** Her komut yalnızca kendi seçeneklerini (ve ayrıca `--data` ve `--help` seçeneklerini) kabul eder. Diğer
  tüm seçenekler ve değeri eksik olan bir seçenek (sonda bulunan `--project`, dizin belirtilmeyen `--data`), komutu herhangi bir işlem
  yapmadan durdurur; kullanım metni gösterilir ve çıkış kodu `2` olur:
  <span class="ci-msg">error: Unknown option '--projct' for 'search'. Its options: --project, --mode, --limit.</span>,
  <span class="ci-msg">error: Unknown option '--full': 'mcp' has no options.</span> veya
  <span class="ci-msg">error: The option '--project' needs a value.</span> Önceki sürümler bilinmeyen seçenekleri yok saydığından
  `contextindex index --project shop` komutu tüm projeleri dizinliyordu.
- Bir komuttan sonra gelen `--help` (veya `-h`) seçeneği de kullanım metnini yazdırır; çıkış kodu `0` olur.
- Seçenekler, komutun ve bağımsız değişkenlerinin öncesinde veya sonrasında herhangi bir yerde bulunabilir.

| Komut | Seçenekleri |
|---|---|
| `mcp`, `reset-password`, `unlock`, `version` | yok |
| `index` | `--full` |
| `search` | `--project`, `--mode`, `--limit` |
| `projects` | `--name`, `--schedule`, `--folder` |
| `setup-admin` | `--display-name`, `--email` |
| `models` | `--accept-license` |
| `plugins` | `--allow-unverified` |
| `migrate` | `--status`, `--confirm-backup`, `--skip-backup` |
| `backup` | `--output`, `--management-only` |
| `info` | `--json` |
| `service` | `--web`, `--name`, `--account`, `--user`, `--no-start` |

:::warning[Yolları ve sorguları tırnak içine alın]

Boşluk, noktalı virgül veya kabuk karakterleri içeren değerleri tırnak içine alın; örneğin `--folder "docs=C:\My docs;kind=documentation"`.
PowerShell ve bash ortamlarında, tırnak içine alınmamış `;` karakteri komutu sonlandırır.

:::

### Genel seçenek {#global-option}

| Seçenek | Etkisi |
|---|---|
| `--data <dir>` | Bu çağrının veri dizini. `ContextIndex__DataDirectory` ve `CONTEXTINDEX_DATA` değerlerini geçersiz kılar. |

### Kullanım metni {#usage-text}

`contextindex help`, `contextindex --help` ve `contextindex -h` komutları aşağıdaki kullanım metnini yazdırır ve `0` çıkış koduyla sonlanır.
Komut belirtilmeden çalıştırılan `contextindex` de bu metni yazdırır, ancak `1` çıkış koduyla sonlanır. Bilinmeyen bir komut,
<span class="ci-msg">error: Unknown command '&lt;command&gt;'.</span> mesajını ve ardından kullanım metnini yazdırır; çıkış kodu `2` olur.

```text
ContextIndex command-line tool

Usage: contextindex <command> [arguments] [--data <data-directory>]

Commands:
  mcp                                   Run the local read-only MCP server on stdio (for coding agents).
  index [project ...] [--full]          Index projects in-process (all enabled projects by default).
  search <query> [--project id] [--mode hybrid|keyword|semantic] [--limit n]
  projects list
  projects add <id> [--name N] [--schedule Manual|Interval|Watch|Inherit]
               --folder name=path[;kind=documentation|code|mixed][;ref=branch][;remote=url][;scope=local|approved][;git=mode]
                                        Repeat --folder for more folders. After name=path the parts may come in any
                                        order: ref= indexes a branch, tag or commit; remote= (with ref=) a mirror of a
                                        remote repository (path empty: name=); git= sets the Git mode explicitly
                                        (Auto|WorkingTree|Ref|RemoteMirror|None).
  projects remove <id>                  Remove a project and its index data (source files are never touched).
  setup-admin [user] [--display-name N] [--email E]   Create the first administrator (password via prompt
                                        or CONTEXTINDEX_ADMIN_PASSWORD).
  reset-password <user>                 Reset a user's password (also unlocks the account).
  unlock <user>                         Clear a sign-in lockout.
  models list|download|verify|delete [model] [--accept-license]
                                        Manage local embedding models (default: multilingual-e5-small). Models with
                                        license terms (EmbeddingGemma: Gemma Terms of Use) need --accept-license.
  plugins list                          List plugin packages with status and publisher verification.
  plugins install <package.cipkg> [--allow-unverified]
                                        Install or update a plugin package (validated and signature-checked like an
                                        upload in the UI; a running server picks it up without a restart). It runs
                                        only after an administrator approved it (Administration > Plugins).
  plugins uninstall <plugin-id>         Revoke, deactivate and remove an installed plugin package.
  migrate [status] [--confirm-backup] [--skip-backup]
                                        Show or apply pending schema migrations of the management database and the
                                        project databases (SQLite: verified backup first; PostgreSQL: back up with
                                        pg_dump, then confirm with --confirm-backup). See docs/UPGRADING.md.
  backup [--output dir] [--management-only]
                                        Verified backup of the SQLite databases, the key ring and database.json.
  backup verify <dir>                   Check a backup against its manifest (hashes, SQLite integrity).
  info [--json]                         Show version, build, runtime, data directory, database and model status as
                                        JSON (the only format; --json may be given explicitly).
  service install|uninstall|status      Run the web host as a Windows service or systemd service ('contextindex service'
                                        shows the options). See docs/DEPLOYMENT.md, "Running as a service".
  version | --version                   Show the version (--version prints only the version number).

Configuration: --data or ContextIndex__DataDirectory; database: ContextIndex__Database__Provider (Sqlite|PostgreSql)
and ContextIndex__Database__ConnectionString.

Exit codes: 0 success; 1 see the command (e.g. a project failed to index); 2 the command could not run (an "error:" line
says why); 3 a server could not be reached or did not answer in time (database server, model download host).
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
| `ContextIndex__Plugins__Enabled` | `plugins install` için `true` olmalıdır. |
| `ContextIndex__AllowedSourceRoots__0`, `__1`, … | `projects add` komutunun klasörleri denetlerken kullandığı izin verilen kaynak kökleri. |
| `ContextIndex__Models__DownloadBaseUrl` | `models download` için bir yansı. |
| `CONTEXTINDEX_ADMIN_PASSWORD` | İstem gösterilmeden kullanılan `setup-admin` ve `reset-password` parolası. |
| `Logging__LogLevel__ContextIndex` | Daha fazla günlük çıktısı; örneğin `Information` veya `Debug` (varsayılan: yalnızca uyarılar ve hatalar). |

### Veri dizini {#the-data-directory}

Şu sırayla seçilir:

1. `--data <dir>`;
2. `ContextIndex__DataDirectory`;
3. `CONTEXTINDEX_DATA`;
4. platformun varsayılanı: Windows `%LOCALAPPDATA%\ContextIndex`, macOS `~/Library/Application Support/ContextIndex`, Linux
   `$XDG_DATA_HOME/contextindex`, bu yoksa `~/.local/share/contextindex`.

Varsayılan, komutu çalıştıran **kullanıcıya** bağlıdır. Web uygulaması başka bir hesap altında hizmet olarak veya yapılandırmasında
belirtilmiş bir veri diziniyle çalışıyorsa, CLI için de aynı dizini `--data` veya `ContextIndex__DataDirectory` ile belirtin. Klasörün
içeriği için [Veri dizini](../administration/data-directory.md) sayfasına bakın.

### Veritabanı {#the-database}

CLI, web uygulamasıyla aynı veritabanını kullanır; veritabanı şu sırayla seçilir:

1. **Yapılandırma**: `ContextIndex__Database__Provider` ve/veya `ContextIndex__Database__ConnectionString` ayarlanmışsa;
2. veri dizinindeki **`database.json`**: ilk çalıştırma kurulumu sırasında veya *Yönetim → Veritabanı* altında kaydedilen seçim. Bağlantı
   dizesi, `<data>/keys` yolundaki anahtar halkasıyla şifrelenir;
3. **Varsayılan**: `<data>/contextindex.db` yolunda SQLite.

`contextindex info` komutu, bu üç kaynaktan hangisinin geçerli olduğunu gösterir (`databaseSource`: `configuration`, `database.json` veya `default`).

:::warning[Aynı hesap, aynı anahtarlar]

CLI, `database.json` dosyasının şifresini kurulumun anahtar halkasıyla çözer. Windows'ta anahtarlar, onları oluşturan **kullanıcı
hesabı** için DPAPI ile korunur (bir sertifika yapılandırılmadığı sürece): CLI aracını web uygulamasının hizmet hesabıyla çalıştırın;
aksi takdirde anahtar halkası okunamaz. Linux ve macOS'ta, web uygulaması için kullanılanla aynı `ContextIndex__DataProtection__CertificatePath`
değerini yapılandırın.

:::

### Şema kuralları {#schema-rules}

Çoğu komut yeni, boş bir veritabanı **oluşturabilir**, ancak mevcut bir veritabanını hiçbir zaman **yükseltmez**. Veritabanına daha eski
bir sürüm tarafından yazılmışsa şu mesajla durur: <span class="ci-msg">The database schema is older than this ContextIndex version (&lt;version&gt;; pending
migrations: &lt;list&gt;). Ordinary commands never upgrade an existing database: run 'contextindex migrate' (or start the web host)
first.</span> **Daha yeni** bir sürüme ait veritabanı her komut tarafından reddedilir. Yalnızca `migrate` (ve web uygulaması) yükseltme yapar;
`migrate status` ve `backup` komutları eski, yeni ve henüz başlatılmamış veritabanlarında çalışır. `mcp` hiçbir zaman veritabanı oluşturmaz veya değiştirmez.
Ayrıntılar [contextindex migrate](./migrate.md) sayfasındadır.

## Çıktı {#output}

- Sonuçlar **standart çıktıya** yazılır: her satırda bir öğe olacak şekilde düz metin; `info` için JSON.
- **Uyarılar** (`warning: ` ile başlayan satırlar), **hatalar** (`error: `), ilerleme bilgisi (`models download`), istemler ve tüm günlükler
  **standart hataya** yazılır. Bu nedenle standart çıktıyı yönlendirmek yalnızca sonuçları yakalar.
- Günlük düzeyi: varsayılan olarak uyarılar ve hatalar. Daha fazla ayrıntı: `Logging__LogLevel__ContextIndex=Information`.
- Metinler İngilizcedir; CLI, arayüz dillerini kullanmaz.

## Çıkış kodları {#exit-codes}

| Kod | Anlamı |
|---|---|
| `0` | Başarılı. Ayrıca: `help`, `--help`, `-h`; sonuç bulunamayan bir arama; tüm projeler *Succeeded* veya *CompletedWithErrors* durumuyla tamamlandığında `index`. |
| `1` | Komut belirtilmemiştir (kullanım metni yazdırılır). `index`: en az bir proje başarısız olmuş, iptal edilmiş veya başka bir işlem tarafından dizinlenmekteydi. `models verify`: bir dosya eksiktir veya sağlama toplamı yanlıştır. `models delete`: model yüklü değildir. `migrate`: bir proje veritabanı denetlenememiş veya yükseltilememiştir. |
| `2` | Komut çalıştırılamamıştır; bir `error: …` satırı nedenini açıklar (bilinmeyen komut, bilinmeyen seçenek veya değeri eksik seçenek, eksik bağımsız değişken, doğrulama hatası, bilinmeyen kullanıcı veya model, reddedilen geçiş, başarısız yedekleme, başka bir veritabanı hatası, indirme sunucusundan gelen bir HTTP hata durumu, …). `migrate status`: veritabanı daha yeni bir sürüme aittir. |
| `3` | Bir **sunucuya ulaşılamamıştır** veya sunucu zamanında yanıt vermemiştir: PostgreSQL veritabanı sunucusu ya da model indirme sunucusu. Bir `error:` satırı, neye ulaşılamadığını ve nelerin denetlenmesi gerektiğini belirtir; örneğin <span class="ci-msg">error: Cannot reach the database server: …. Check that the server is running and reachable and the connection settings (ContextIndex__Database__ConnectionString, or database.json in the data directory), then try again.</span> veya <span class="ci-msg">error: Network error: …. Check the network connection and the proxy settings (HTTPS_PROXY), then try again.</span> Daha sonra yeniden denemek yardımcı olabilir. |
| `service status` | `3`: yüklü ancak çalışmıyor; `4`: yüklü değil (bkz. [contextindex service](./service.md#exit-codes)). |

Ağ hataları artık yığın izi içeren işlenmemiş bir özel durumla sonlanmaz. Betikler başarı için `0` koduna güvenebilir, `3` kodunda
yeniden deneyebilir ve diğer tüm kodlarda çıktıyı okuyabilir.

## Web uygulamasıyla birlikte çalıştırma {#running-next-to-the-web-app}

- **Dizinleme**, web uygulamasıyla aynı proje başına kilidi (`<data>/locks` yolundaki bir dosya) alır; böylece bir proje hiçbir zaman iki
  işlem tarafından aynı anda dizinlenmez. `contextindex index` komutu, web uygulamasının dizinlediği projeyi atlar ve bunu belirtir.
- CLI tarafından değiştirilen **projeler, modeller ve eklentiler** çalışan web uygulamasına yansır: indirilen bir model, uygulamanın
  sonraki dizinleme çalışmasında kullanılır; kurulan bir eklenti paketi, yeniden başlatma olmadan *Yönetim → Eklentiler* altında görünür.
- **Şema değişiklikleri** bir kilitle sıraya alınır (SQLite: `<database file>.schema.lock`; PostgreSQL: danışma kilidi).
- **PostgreSQL** ile her CLI işleminin kendi bağlantı havuzları vardır. Sunucunun `max_connections` ayarında bunlar için yer bırakın.
- Hesap değişiklikleri (`unlock`, `reset-password`), model lisansı kabulleri ve eklenti paketi değişiklikleri, işlemi yapan `cli` olarak
  denetim günlüğüne yazılır.

## İlgili sayfalar {#related-pages}

- [ContextIndex'i Visual Studio'dan çalıştırma](developer-guide/visual-studio#contextindexcli-and-the-mcp-stdio-server): CLI aracını
  çözümden çalıştırma.
- [Bir kodlama ajanını bağlama](../mcp/connect-a-client.md): `contextindex mcp` için istemci yapılandırmaları.
- [Yapılandırma başvurusu](../administration/configuration-reference.mdx).
- [Yükseltme](../installation/upgrading.md) ve [Yedekleme ve geri yükleme](../installation/backup-and-restore.md).

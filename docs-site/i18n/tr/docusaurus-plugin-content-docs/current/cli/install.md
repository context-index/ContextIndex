---
title: "CLI'yi kurma"
description: "contextindex komutunu Windows, Linux ve macOS'ta PATH ortam değişkenine ekleyin, Docker kapsayıcısında çalıştırın, kaynaktan .NET aracı olarak kurun ve \"not recognized\" ile \"command not found\" hatalarını giderin."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Her ContextIndex kurulumu `contextindex` komut satırı aracını içerir; ancak bir terminal, düz komutu yalnızca aracın klasörü
**`PATH`** üzerinde olduğunda bulur. Sürüm arşivleri `PATH` değişkenini değiştirmez: CLI'yi ekleyene kadar `contextindex --help` komutu
şu mesajlardan biriyle başarısız olur:

- Windows'ta PowerShell: <span class="ci-msg">The term 'contextindex' is not recognized as the name of a cmdlet, function, script file, or operable program.</span>
- Windows'ta Komut İstemi: <span class="ci-msg">'contextindex' is not recognized as an internal or external command, operable program or batch file.</span>
- Linux ve macOS: <span class="ci-msg">contextindex: command not found</span> (bash) veya <span class="ci-msg">zsh: command not found: contextindex</span>

`PATH` kodlama ajanları için de önemlidir: **Entegrasyonlar ve MCP** sayfasındaki ve bu belgelerdeki MCP yapılandırmaları
`contextindex mcp` komutunu başlatır; bu nedenle ajanın kendi işlemi `contextindex` komutunu bulabilmelidir (veya tam yolunu almalıdır).

## CLI nerede {#where-the-cli-is}

| Kurulum | CLI | `PATH` üzerinde mi? |
|---|---|---|
| Windows sürüm arşivi (`contextindex-<version>-win-x64.zip`) | `web\` klasörünün yanındaki `cli\contextindex.exe` | Hayır: [klasörü ekleyin](#windows) |
| Linux sürüm arşivi (`contextindex-<version>-linux-x64.tar.gz`, `linux-arm64`) | `web/` klasörünün yanındaki `cli/contextindex` | Hayır: [sembolik bağlantı oluşturun](#linux) |
| macOS sürüm arşivi (`contextindex-<version>-osx-arm64.tar.gz`) | `web/` klasörünün yanındaki `cli/contextindex` | Hayır: [sembolik bağlantı oluşturun](#macos) |
| Docker görüntüsü | Kapsayıcının içinde `/usr/local/bin/contextindex` | Kapsayıcının içinde evet ([Docker](#docker)) |
| .NET aracı (`dotnet tool install -g`) | `~/.dotnet/tools` (Windows'ta `%USERPROFILE%\.dotnet\tools`) | Evet, .NET SDK bu klasörü `PATH` ortam değişkenine eklediyse ([.NET aracı](#net-tool)) |
| Kaynak kod çalışma kopyası | `src/ContextIndex.Cli` projesi | Hayır: [.NET aracı olarak kurun](#from-source) veya `dotnet run` kullanın |

Bir arşivin `cli` klasörü **kendi kendine yeterlidir**: kendi .NET çalışma zamanını içerir, bu nedenle .NET kurulumu gerekmez. Ancak
tek bir dosya değildir: çalışma zamanı, veritabanı sürücüleri ve yerel kitaplıklar (ONNX Runtime, SQLite) yürütülebilir dosyanın
yanında bulunur. `PATH` ortam değişkenine **klasörü** ekleyin veya yürütülebilir dosyaya sembolik bağlantı oluşturun; yürütülebilir
dosyayı tek başına başka bir yere kopyalamayın.

`PATH` üzerinde yaptığınız her değişiklikten sonra **yeni** bir terminal açın. Zaten çalışmakta olan terminaller, düzenleyiciler ve
kodlama ajanları, siz onları yeniden başlatana kadar eski `PATH` değerini kullanmaya devam eder. Ardından denetleyin:

```bash
contextindex --version   # the version, for example 0.9.0
contextindex --help      # the usage text with every command
contextindex info        # the version, the data directory and the database as JSON
```

## Windows {#windows}

[Windows'ta kurulum](../installation/windows.md) sayfası arşivi
`%LOCALAPPDATA%\Programs\ContextIndex\contextindex-<version>-win-x64` konumuna açar; CLI bu klasörün `cli` alt klasöründedir. Bu klasörü
**kullanıcı** `PATH` değişkeninize ekleyin (yönetici hakları gerekmez).

**Ayarlar üzerinden:**

1. *Başlat* menüsünü açın, *ortam değişkenleri* yazın ve ***Edit environment variables for your account*** seçeneğini seçin. (Aynı
   iletişim kutusu: *Ayarlar → Sistem → Hakkında → Gelişmiş sistem ayarları → Ortam Değişkenleri…*; bu yol yönetici hakları isteyebilir.)
2. *Kullanıcı değişkenleri* altında **Path** öğesini seçin ve **Düzenle…** düğmesine tıklayın (henüz `Path` yoksa: **Yeni…** ile `Path`
   adında bir değişken oluşturun).
3. **Yeni** düğmesine tıklayın, `cli` klasörünün tam yolunu yapıştırın, örneğin
   `C:\Users\<you>\AppData\Local\Programs\ContextIndex\contextindex-<version>-win-x64\cli`, ve tüm iletişim kutularını **Tamam** ile onaylayın.
4. Yeni bir terminal açın ve `contextindex --help` komutunu çalıştırın.

**PowerShell'de** (iletişim kutusu olmadan aynı değişiklik; aynı klasör için mevcut bir girdi iki kez eklenmez):

```powershell
$cli = "$env:LOCALAPPDATA\Programs\ContextIndex\contextindex-<version>-win-x64\cli"
$path = [Environment]::GetEnvironmentVariable('Path', 'User')
$entries = @("$path".Split(';') | Where-Object { $_ -and $_ -ne $cli }) + $cli
[Environment]::SetEnvironmentVariable('Path', ($entries -join ';'), 'User')
$env:Path += ";$cli"   # this terminal too; every new terminal reads the user PATH
contextindex --help
```

`Get-Command contextindex` (PowerShell) veya `where.exe contextindex` (Komut İstemi), hangi dosyanın çalıştığını gösterir. Notlar:

- **Yükseltmeler:** klasör adı sürümü içerir. Bir [yükseltmeden](../installation/upgrading.md) sonra girdiyi yeni klasöre göre
  değiştirin; aksi takdirde eski CLI çalışmaya devam eder (`contextindex --version` bunu gösterir).
- **Engellenen dosyalar:** arşivi açmadan **önce** indirme işaretini kaldırın (`Unblock-File .\contextindex-<version>-win-x64.zip`);
  aksi takdirde SmartScreen `contextindex.exe` dosyasını da engelleyebilir ([SmartScreen](../installation/windows.md#smartscreen)).
- **winget, Scoop, Chocolatey:** ContextIndex'in bu kaynaklarda paketi yoktur. Sürüm arşivini veya .NET 11 SDK'nın kurulu olduğu
  yerlerde [.NET aracını](#net-tool) kullanın.
- **Windows hizmeti:** hizmetin `PATH` değişkenine ihtiyacı yoktur (`web\ContextIndex.Web.exe` dosyasını tam yoluyla başlatır). Hizmetin
  veri dizini sizinki değil, `C:\ProgramData\ContextIndex` dizinidir: bu dizin için CLI'yi yönetici olarak açılmış bir terminalde
  `contextindex --data C:\ProgramData\ContextIndex info` biçiminde çalıştırın ([contextindex service](./service.md)).

## Linux {#linux}

Kendi hesabınız için ([Linux'ta kurulum](../installation/linux.md) sayfası arşivi `~/.local/opt` altına açar) yürütülebilir dosyaya
`~/.local/bin` içinde bir sembolik bağlantı oluşturun:

```bash
mkdir -p ~/.local/bin
ln -sf ~/.local/opt/contextindex-<version>-linux-x64/cli/contextindex ~/.local/bin/contextindex
contextindex --help
```

Çoğu dağıtım, klasör mevcutsa `~/.local/bin` klasörünü oturum açıldığında `PATH` ortam değişkenine ekler (Debian ve Ubuntu bunu
`~/.profile` üzerinden yapar). `contextindex` hâlâ bulunamıyorsa klasörü kendiniz ekleyin ve dosyayı yeniden yükleyin (zsh: `~/.zprofile`):

```bash
echo 'export PATH="$HOME/.local/bin:$PATH"' >> ~/.profile
. ~/.profile
```

Tüm hesaplar için ve [systemd hizmeti](../installation/linux.md#3-install-as-a-server-systemd-system-service) olarak kurulmuş bir
sunucu için sembolik bağlantıyı `/usr/local/bin` içinde oluşturun. Bu düzenin `current` bağlantısı sayesinde komut her yükseltmeyi
otomatik olarak izler:

```bash
sudo ln -sf /opt/contextindex/current/cli/contextindex /usr/local/bin/contextindex
sudo -u contextindex contextindex --data /var/lib/contextindex info
```

Notlar:

- **Yürütülebilir yapın:** arşiv, yürütme iznini korur. Dosya bu izni kaybettiyse (örneğin Windows üzerinden kopyalandıktan sonra)
  kabuk <span class="ci-msg">Permission denied</span> mesajını verir: `chmod +x <folder>/cli/contextindex`.
- Yürütülebilir dosyayı **kopyalamayın, sembolik bağlantı oluşturun**: dosya, çalışma zamanını ve kitaplıkları kendi klasöründen yükler.
- **Hizmet kullanıcısı:** systemd hizmeti, `/var/lib/contextindex` veri diziniyle `contextindex` kullanıcısı olarak çalışır. Birim dosyası
  web barındırıcısını tam yoluyla başlatır ve `PATH` değişkenine ihtiyaç duymaz. CLI yalnızca ortam değişkenlerini ve `--data`
  seçeneğini okur: yukarıdaki gibi, hizmet kullanıcısı olarak `--data /var/lib/contextindex` ile çalıştırın
  ([CLI aracını hizmet kullanıcısı olarak çalıştırın](../installation/linux.md#3-install-as-a-server-systemd-system-service)).
- `ls -l "$(command -v contextindex)"` bağlantının nereyi gösterdiğini gösterir; `current` bağlantısı olmadan yapılan bir yükseltmeden
  sonra yeni klasöre bağlantı oluşturun.

## macOS {#macos}

macOS arşivi **Apple Silicon** içindir (`osx-arm64`, M1 ve sonrası; `uname -m` komutu `arm64` yazdırır). Intel Mac'ler için ne arşiv ne
de .NET aracı paketi vardır: ONNX Runtime'ın 1.23.2 sürümünden sonra Intel Mac derlemesi bulunmadığından sunucu ve CLI'si bu
bilgisayarlar için derlenmez. Bir Intel Mac, başka bir bilgisayardaki sunucuyla [istemci aracını](../installation/client-agent.md)
kullanabilir ([Sistem gereksinimleri](../getting-started/system-requirements.md#windows-arm64-and-intel-macs)).

1. **Karantinayı kaldırın.** Tarayıcı, indirilen dosyaları işaretler; Gatekeeper ardından CLI'yi ve yerel kitaplıklarını çalıştırmayı
   reddeder (ikili dosyalar ad-hoc olarak imzalanmıştır, noter onayından geçirilmemiştir). [İndirilen dosyayı doğruladıktan](../installation/verify-download.md)
   sonra işareti tüm klasörden kaldırın:

   ```bash
   xattr -dr com.apple.quarantine ~/Applications/ContextIndex/contextindex-<version>-osx-arm64
   ```

   `curl` veya `gh release download` ile indirilen arşivler bu işareti taşımaz ([Gatekeeper ve karantina](../installation/macos.md#gatekeeper-and-quarantine)).
2. **Yürütülebilir dosyaya**, `PATH` üzerindeki bir klasörde **sembolik bağlantı oluşturun**:

   ```bash
   mkdir -p ~/.local/bin
   ln -sf ~/Applications/ContextIndex/contextindex-<version>-osx-arm64/cli/contextindex ~/.local/bin/contextindex
   ```

3. Henüz eklenmemişse **`~/.local/bin` klasörünü `PATH` ortam değişkenine ekleyin** (zsh, macOS'un varsayılan kabuğudur), yeni bir
   terminal açın ve denetleyin:

   ```bash
   echo 'export PATH="$HOME/.local/bin:$PATH"' >> ~/.zprofile
   contextindex --help
   ```

   Tüm hesaplar için bunun yerine bağlantıyı `/usr/local/bin` içinde oluşturun (`sudo mkdir -p /usr/local/bin`, ardından
   `sudo ln -sf … /usr/local/bin/contextindex`); bu klasör her terminalin `PATH` değerinde bulunur.

Dock'tan veya Finder'dan başlatılan uygulamalar (Claude Desktop, düzenleyiciler) `~/.zprofile` dosyasını okumaz. Böyle bir uygulama
`contextindex` komutunu bulamıyorsa MCP yapılandırmasına yürütülebilir dosyanın tam yolunu verin.

## Docker {#docker}

Kapsayıcı görüntüsünde CLI, `PATH` üzerinde bulunur: `/usr/local/bin/contextindex`, kapsayıcının ortamıyla
`dotnet /app/cli/contextindex.dll` komutunu çalıştırır; bu nedenle web uygulamasıyla aynı veri dizinini (`/data`) ve aynı veritabanını
kullanır. Komutu ana makinede değil, kapsayıcının içinde çalıştırın:

```bash
# in the folder of the Compose file (service name contextindex)
docker compose exec contextindex contextindex --help
docker compose exec contextindex contextindex info

# any container (docker ps shows its name)
docker exec -it <container> contextindex info
```

`compose.release.yaml` kullanıyorsanız `docker compose` komutundan sonra `-f compose.release.yaml` ekleyin. Ana makinedeki bir kodlama
ajanının stdio MCP sunucusu için terminali `-T` ile kapatın (`docker compose exec -T contextindex contextindex mcp`) veya ajanı uzaktan
bağlayın ([Docker'da ContextIndex](../mcp/connect-a-client.md#docker)). Ana makinede kısa bir komut için bir takma ad tanımlayın:

```bash
alias contextindex='docker compose -f /path/to/compose.yaml exec contextindex contextindex'
```

## .NET aracı olarak {#net-tool}

.NET 11 SDK'nın kurulu olduğu yerlerde CLI, sürümün `ContextIndex.Cli*.nupkg` paketlerinden .NET aracı olarak kurulabilir
([CLI başvurusu: .NET aracı olarak](./index.md#net-tool)):

```bash
dotnet tool install -g ContextIndex.Cli --version <version> --source <folder with the packages>
```

Genel araçlar `~/.dotnet/tools` klasöründe bulunur (Windows'ta `%USERPROFILE%\.dotnet\tools`). Windows için .NET SDK yükleyicisi bu
klasörü `PATH` ortam değişkenine ekler; Linux ve macOS'ta klasör eksikse `dotnet tool install -g` komutu onu nasıl ekleyeceğinizi
yazdırır. Gerekirse klasörü ekleyin (`~/.profile` veya `~/.zprofile` içinde `export PATH="$PATH:$HOME/.dotnet/tools"`) ve yeni bir
terminal açın.

## Geliştiriciler: kaynaktan derleme {#from-source}

Bir kaynak kod çalışma kopyasında `dotnet run --project src/ContextIndex.Cli -- <command>` komutu, CLI'yi kurmadan çalıştırır. Düz
`contextindex` komutu için (ve `dotnet run` önce derleme yaptığında beklemekten vazgeçen kodlama ajanları için) projeyi paketleyin ve
genel bir .NET aracı olarak kurun. Kaynaktan yapılan bir derleme `<next version>-dev` geliştirme sürümünü taşır (örneğin `0.9.0-dev`;
`contextindex --version` buna commit'i ekler: `0.9.0-dev+<commit>`).

**Windows:**

```powershell
dotnet pack src/ContextIndex.Cli -c Release -o artifacts/cli-tool
dotnet tool install -g ContextIndex.Cli.win-x64 --source artifacts/cli-tool --version 0.9.0-dev
contextindex --help
```

Windows'ta derleme, ONNX Runtime'ın yalnızca Windows için bulunan DirectML derlemesini (GPU ile embedding) kullanır. Bu nedenle
`dotnet pack` yalnızca `ContextIndex.Cli.win-x64.<version>.nupkg` paketini yazar ve diğer platformlar (`win-arm64`, `linux-x64`,
`linux-arm64`, `osx-arm64`) için hata bildirir; paket yine de kullanılabilir. Paketi kendi adıyla, `ContextIndex.Cli.win-x64` olarak kurun.
`-p:ContextIndexDirectML=false` ile paketleme altı paketin tamamını (ONNX Runtime'ın CPU derlemesiyle) yazar ve
`dotnet tool install -g ContextIndex.Cli …` komutu bir sürümdeki gibi çalışır.

**Linux ve macOS:**

```bash
dotnet pack src/ContextIndex.Cli -c Release -o artifacts/cli-tool
dotnet tool install -g ContextIndex.Cli --source artifacts/cli-tool --version 0.9.0-dev
contextindex --help
```

Burada derleme, ONNX Runtime'ın CPU derlemesini kullanır ve paketleme, yönlendirici paket `ContextIndex.Cli.<version>.nupkg` ile birlikte
her platform için bir paket yazar; `dotnet tool install` bu bilgisayara uygun olanı seçer.

**Yeniden derledikten sonra:** `dotnet tool update` yalnızca farklı bir sürümü kurar; aynı `-dev` sürümünde şu yanıtı verir:
<span class="ci-msg">Tool 'contextindex.cli.win-x64' (version '0.9.0-dev') is already installed.</span> Aracı kaldırıp yeniden kurun:

```bash
dotnet tool uninstall -g ContextIndex.Cli.win-x64     # Linux and macOS: ContextIndex.Cli
dotnet tool install -g ContextIndex.Cli.win-x64 --source artifacts/cli-tool --version 0.9.0-dev
```

Sürüm değiştiğinde (bir sürüm yayımı veya yeni bir sürüm öneki), `dotnet tool update -g <package> --source <folder> --version <version>`
komutu aracı yenisiyle değiştirir. Komutu yalnızca tek bir paket sağlayabilir: `ContextIndex.Cli.win-x64` kuruluyken `ContextIndex.Cli`
paketini kurmak <span class="ci-msg">Command 'contextindex' conflicts with an existing command from another tool.</span> hatasıyla
başarısız olur. `dotnet tool list -g` neyin kurulu olduğunu gösterir. Aracı, birlikte kullandığınız web barındırıcısıyla aynı sürümde
tutun ([Şema kuralları](./index.md#schema-rules)).

## Sorun giderme {#troubleshooting}

| Sorun | Neden | Çözüm |
|---|---|---|
| <span class="ci-msg">'contextindex' is not recognized …</span> veya <span class="ci-msg">command not found</span> | CLI `PATH` üzerinde değildir veya terminal değişiklikten önce açılmıştır. | CLI'yi ekleyin ([Windows](#windows), [Linux](#linux), [macOS](#macos)) ve yeni bir terminal açın. Ya da tam yoluyla çağırın. |
| Terminal komutu buluyor, kodlama ajanı bulamıyor (*command not found*, *ENOENT*, *failed to start*) | Ajan (veya içinde çalıştığı uygulama) değişiklikten önce başlatılmıştır ya da bir masaüstü uygulaması olarak kabuğun profil dosyasını okumaz. | Ajanı yeniden başlatın. Aksi takdirde MCP yapılandırmasına `contextindex(.exe)` dosyasının tam yolunu yazın ([Bir kodlama ajanını bağlama](../mcp/connect-a-client.md)). |
| Eski bir sürüm çalışıyor | Eski bir `PATH` girdisi veya bağlantısı ya da iki kurulum (arşiv ve .NET aracı): `PATH` üzerinde ilk sırada olan kazanır. | `contextindex --version`; `Get-Command contextindex -All` (PowerShell), `where.exe contextindex` veya `type -a contextindex` tüm eşleşmeleri gösterir. Eskisini kaldırın. |
| <span class="ci-msg">Permission denied</span> (Linux, macOS) | Yürütme izni eksik. | `chmod +x <folder>/cli/contextindex` |
| macOS dosyayı açmayı reddediyor veya kitaplıkları yüklenemiyor | İndirilen dosyanın karantina işareti. | `xattr -dr com.apple.quarantine <folder>` ([macOS](#macos)) |
| CLI, web uygulamasından farklı projeler görüyor veya hiç proje görmüyor | Başka bir veri dizini veya veritabanı kullanıyor. | `contextindex info`, `dataDirectory` ve `database` değerlerini gösterir; bkz. [Hangi veri klasörü](#data-directory). |

### CLI hangi veri klasörünü kullanır {#data-directory}

CLI, sunucuyla **aynı veri dizini** üzerinde çalışır ve bu dizini aynı sırayla seçer: `--data <dir>`, ardından
`ContextIndex__DataDirectory`, ardından `CONTEXTINDEX_DATA`, ardından platformun varsayılanı (Windows'ta `%LOCALAPPDATA%\ContextIndex`,
macOS'ta `~/Library/Application Support/ContextIndex`, Linux'ta `~/.local/share/contextindex`). Yalnızca ortam değişkenlerini ve
`--data` seçeneğini okur, `appsettings.json` dosyasını okumaz. Başka bir veri dizini kullanan bir sunucu (bir hizmet, yapılandırılmış
bir klasör, PostgreSQL) için CLI'ye de aynı değerler gerekir: `--data` veya ortam değişkenleri ([Veri dizini](./index.md#the-data-directory),
[Yapılandırma](./index.md#configuration)).

### Yerel veya uzak mod {#local-or-remote}

Başka bir seçenek belirtilmediğinde CLI, doğrudan bu bilgisayarın veri dizini üzerinde **yerel modda** çalışır. Başka bir bilgisayardaki
bir sunucuyla (veya çalışan bir sunucunun bellekte tuttuklarıyla) çalışmak için **uzak modu** kullanın: `--server <url>` (veya
`CONTEXTINDEX_SERVER`) ve `CONTEXTINDEX_API_KEY` değişkenindeki ya da `--api-key-file` ile belirtilen bir dosyadaki API anahtarı:

```bash
export CONTEXTINDEX_API_KEY=cix_…        # PowerShell: $env:CONTEXTINDEX_API_KEY = 'cix_…'
contextindex --server https://contextindex.example.com projects list
```

Ayrıntılar: [Uzak mod ve API anahtarları](./remote-mode.md).

### Kodlama ajanları {#coding-agents}

**Entegrasyonlar ve MCP** sayfasının gösterdiği MCP yapılandırmaları ve [Bir kodlama ajanını bağlama](../mcp/connect-a-client.md)
sayfasındakiler `contextindex mcp` komutunu başlatır: ya sunucunun yanında bulunan CLI'nin tam yoluyla ya da düz `contextindex` komutu
olarak. Düz komut yalnızca CLI, **ajanın** işleminin `PATH` değerinde bulunduğunda çalışır. CLI'yi ekledikten sonra ajanı (ve içinde
çalıştığı düzenleyiciyi veya uygulamayı) yeniden başlatın. Bkz. [contextindex mcp](./mcp.md).

## İlgili sayfalar {#related-pages}

- [CLI başvurusu](./index.md) ve [komut başvurusu](./reference.mdx)
- [Windows'ta kurulum](../installation/windows.md), [Linux](../installation/linux.md), [macOS](../installation/macos.md), [Docker](../installation/docker.md)
- [Bir kodlama ajanını bağlama](../mcp/connect-a-client.md)
- [Kaldırma](../installation/uninstall.md): `PATH` girdisini veya bağlantıyı kaldırma

---
title: Bir kodlama ajanını bağlama
description: Entegrasyonlar ve MCP sayfası, Claude Code, Claude Desktop, Codex CLI, GitHub Copilot ile VS Code, Cursor ve diğer istemciler için yerel (stdio) ve uzak (HTTP) bağlantılara yönelik kopyalamaya hazır MCP yapılandırmaları ve bağlantının nasıl test edileceği.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Bu sayfa, bir MCP istemcisinin ContextIndex'e nasıl bağlanacağını gösterir. Web arayüzü, **Entegrasyonlar ve MCP** sayfasında
kurulumunuzun adresi ve veri diziniyle doldurulmuş yapılandırmayı sizin için oluşturur; bu belge, söz konusu sayfayı açıklar
ve her istemci için aynı kod örneklerini, ayrıca sayfada listelenmeyen istemciler için örnekleri sunar.

Başlamadan önce **yerel (stdio)** ve **uzak (HTTP)** arasında seçim yapın; [MCP](./index.md#local-or-remote) bu seçenekleri karşılaştırır.

## Entegrasyonlar ve MCP sayfası {#the-integrations-mcp-page}

Yan gezinme menüsünde <span class="ci-ui" data-key="NavDevelopers">Geliştiriciler</span> → <span class="ci-ui" data-key="NavIntegrations">Entegrasyonlar ve MCP</span> yolunu izleyerek açın
(adres: `/developers`). Oturum açmış her kullanıcı bu sayfayı açabilir. Sayfanın başlığı <span class="ci-ui" data-key="ConnectAgentsTitle">Kodlama ajanlarınızı bağlayın</span> şeklindedir.

| Bölüm | Gösterdikleri |
|---|---|
| <span class="ci-ui" data-key="AllToolsReadOnly">Tüm araçlar depolarınız için salt okunurdur</span> rozeti | Listelenen tüm araçlar salt okunur açıklama etiketini taşıdığında gösterilir: yerleşik araçlar için her zaman; etkinleştirilmiş bir eklenti veri değiştiren bir araç sunduğu sürece gizlenir. |
| <span class="ci-ui" data-key="LocalStdioTab">Yerel · stdio</span> ve <span class="ci-ui" data-key="RemoteHttpTab">Uzak · HTTP</span> sekmeleri | Her biri numaralandırılmış üç adımdan oluşan iki aktarım yöntemi. |
| <span class="ci-ui" data-key="Client">İstemci</span> | Adımlarda yapılandırması gösterilen istemciyi seçer. Yerel: <span class="ci-ui">Claude Code</span>, <span class="ci-ui">Codex CLI</span>, <span class="ci-ui" data-key="AnyMcpClientJson">Herhangi bir MCP istemcisi (JSON)</span>, <span class="ci-ui" data-key="FromSource">Kaynaktan (dotnet run)</span>. Uzak: <span class="ci-ui">Claude Code</span>, <span class="ci-ui">Codex CLI</span>, <span class="ci-ui">VS Code</span>, <span class="ci-ui">Cursor</span>. |
| <span class="ci-ui" data-key="YourCredentials">Kimlik bilgileriniz</span> | Etkin API anahtarlarınız (en fazla beş, en son kullanılan ilk sırada), adları, herkese açık önekleri, proje kapsamları ve son kullanım bilgileriyle birlikte; <span class="ci-ui" data-key="ManageApiKeys">API anahtarlarını yönet</span> ve yöneticiler için <span class="ci-ui" data-key="OAuthClients">OAuth istemcileri</span> bağlantıları. Gizli değerler burada hiçbir zaman gösterilmez. |
| <span class="ci-ui" data-key="AuditChannelApi">HTTP API</span> | REST API'nin <span class="ci-ui" data-key="DevApiBaseUrl">Temel URL</span> adresi (`…/api/v1`), <span class="ci-ui" data-key="DevApiDocsUrl">Etkileşimli belgeler</span> (`…/api/docs`) ile <span class="ci-ui" data-key="NavApiDocs">API belgeleri</span> ve <span class="ci-ui">OpenAPI (JSON)</span> düğmeleri. |
| <span class="ci-ui" data-key="McpTools">MCP araçları</span> | Sunucunun kaydettiği tüm araçlar, kısa açıklamaları ve <span class="ci-ui" data-key="ReadOnly">salt okunur</span> rozetleriyle birlikte, ardından sunucu talimatları. Liste doğrudan sunucudan okunduğu için ajanların gördükleriyle her zaman eşleşir. |
| <span class="ci-ui" data-key="HttpApiExamples">HTTP API örnekleri</span> | Arama, bir belge ve etki analizi için `curl` ve C# örnekleri. |

Her kod örneğinin bir kopyalama düğmesi vardır. Adreslerde, ayarlanmışsa `ContextIndex:PublicBaseUrl` değeri, aksi takdirde sayfayı
açtığınız adres kullanılır: sayfayı ajanlarınızın kullanacağı URL üzerinden açın (bir sunucuda `localhost` üzerinden açmayın).

### Yerel · stdio {#local-stdio-tab}

<span class="ci-ui" data-key="LocalMcpHint">ContextIndex'i bu makinede bir stdio MCP sunucusu olarak çalıştırır. Ağ erişimi ve API anahtarı gerekmez.</span>

1. **<span class="ci-ui" data-key="StepUseCli">ContextIndex CLI'yi kullanın</span>**: <span class="ci-ui" data-key="StepUseCliHint">MCP sunucusu, CLI'nin "mcp" komutu olarak ajanınızın
   çalıştığı makinede çalışır.</span> <span class="ci-ui" data-key="CliLocation">Bu sunucudaki ContextIndex CLI</span> kod bloğu, CLI web sunucusuyla birlikte
   kurulmuşsa (yanında, altındaki `cli/` klasöründe veya sürüm arşivinde `web/` klasörünün yanındaki `cli/` klasöründe),
   `contextindex(.exe)` dosyasının tam yolunu gösterir; aksi takdirde yalnızca `contextindex` komutunu (.NET aracı ve
   kapsayıcı görüntüsünün sağladığı, `PATH` üzerindeki komut) ve CLI'nin nasıl kurulacağını belirten bir notu gösterir.
2. **<span class="ci-ui" data-key="StepRegisterServer">Sunucuyu istemcinize kaydedin</span>**: seçilen istemcinin yapılandırması (aşağıda).
3. **<span class="ci-ui" data-key="AiVerify">Doğrula</span>**: <span class="ci-ui" data-key="StepVerifyHint">Ajanınızdan ContextIndex projelerini listelemesini isteyin
   (get_project_information). Çağrı, MCP istek istatistiklerinde görünür.</span>

Adımların altında: <span class="ci-ui">Yerel sunucu, dizini &lt;veri dizini&gt; konumunda okur (salt okunur, tüm projeler).</span> Kod
örnekleri bu veri dizinini sunucuya `ContextIndex__DataDirectory` olarak iletir; böylece ajan, web arayüzüyle aynı dizini
okur.

### Uzak · HTTP {#remote-http-tab}

<span class="ci-ui" data-key="RemoteMcpHint">Diğer makinelerdeki yapay zekâ asistanları için Streamable HTTP uç noktası. Kişisel bir API anahtarıyla kimlik doğrulayın.</span>

- <span class="ci-ui" data-key="Endpoint">Uç nokta</span>: <span class="ci-ui" data-key="CopyUrl">URL'yi kopyala</span> düğmesiyle birlikte MCP adresi, `<base URL>/mcp`.
- Uç nokta kapalı olduğunda şu uyarı gösterilir: <span class="ci-msg" data-key="RemoteMcpDisabled">Uzak MCP uç noktası devre dışı
  (ContextIndex:RemoteMcp:Enabled = false).</span>

1. **<span class="ci-ui" data-key="GsActionCreateApiKey">API anahtarı oluştur</span>**: <span class="ci-ui" data-key="RemoteMcpKeyHint">cix_YOUR_API_KEY değerini API anahtarları sayfasındaki bir anahtarla
   değiştirin veya bir ortam değişkeninde tutun.</span> <span class="ci-ui" data-key="CreateApiKey">API anahtarı oluştur</span> düğmesi
   [API Erişimi](../user-guide/api-access.mdx) sayfasını açar. OAuth sunucusu açık olduğunda (varsayılan), ardından
   <span class="ci-ui" data-key="OAuthAlternative">OAuth destekleyen istemciler anahtar kullanmak yerine oturum açabilir.</span> ipucu gösterilir. <span class="ci-ui" data-key="ApiKeyAccessRead">Salt okunur</span> erişimli bir anahtar yeterlidir: yazma ve yönetim erişiminin MCP üzerinden bir etkisi yoktur.
2. **<span class="ci-ui" data-key="StepRegisterServer">Sunucuyu istemcinize kaydedin</span>**: seçilen istemcinin yapılandırması (aşağıda).
3. **<span class="ci-ui" data-key="AiVerify">Doğrula</span>**: yukarıdaki gibi.

## Claude Code {#claude-code}

**Yerel.** Sayfa şu komutu oluşturur (`<data directory>` veri dizininizdir; boşluk içeren yollar tırnak içine alınır):

```bash
claude mcp add --transport stdio contextindex --env ContextIndex__DataDirectory=<data directory> -- contextindex mcp
```

`contextindex` komutu `PATH` üzerinde değilse bunun yerine CLI'nin tam yolunu kullanın (sürüm arşivlerinde:
`<install folder>/cli/contextindex`, Windows'ta `cli\contextindex.exe`).

**API anahtarıyla uzak bağlantı.** Sayfa bir komut ve buna eşdeğer proje dosyasını oluşturur:

```bash
claude mcp add --transport http contextindex https://contextindex.example.org/mcp --header "Authorization: Bearer cix_YOUR_API_KEY"
```

```json title=".mcp.json"
{
  "mcpServers": {
    "contextindex": {
      "type": "http",
      "url": "https://contextindex.example.org/mcp",
      "headers": {
        "Authorization": "Bearer ${CONTEXTINDEX_API_KEY}"
      }
    }
  }
}
```

`.mcp.json` seçeneği, anahtarı `CONTEXTINDEX_API_KEY` ortam değişkeninden okur; böylece dosya, gizli değer olmadan depoya
kaydedilebilir.

**OAuth ile uzak bağlantı.** Üst bilgiyi eklemeyin:

```bash
claude mcp add --transport http contextindex https://contextindex.example.org/mcp
```

Ardından Claude Code'da `/mcp` komutunu çalıştırın ve kimlik doğrulamayı seçin: tarayıcıda ContextIndex oturum açma ekranı ve
[onay sayfası](./remote-mcp.md#consent) açılır. Bunun için kayıtlı bir OAuth istemcisi veya dinamik istemci kaydı gerekir; bkz.
[HTTP üzerinden uzak MCP](./remote-mcp.md#oauth).

## Claude Desktop ve diğer JSON istemcileri {#json-clients}

<span class="ci-ui" data-key="AnyMcpClientJson">Herhangi bir MCP istemcisi (JSON)</span> yerel istemci seçeneği, Claude Desktop
(`claude_desktop_config.json`), Claude Code (`.mcp.json`), Cursor (`.cursor/mcp.json`), Windsurf ve diğer çoğu istemcinin okuduğu `mcpServers` biçimini oluşturur:

```json title=".mcp.json · claude_desktop_config.json"
{
  "mcpServers": {
    "contextindex": {
      "command": "contextindex",
      "args": [
        "mcp"
      ],
      "env": {
        "ContextIndex__DataDirectory": "<data directory>"
      }
    }
  }
}
```

JSON'da Windows yollarındaki ters eğik çizgiler çift yazılır: `"C:\\Users\\<you>\\AppData\\Local\\ContextIndex"`.

## Codex CLI {#codex-cli}

Codex CLI, MCP sunucularını `~/.codex/config.toml` dosyasında tutar (güvenilen bir projede ayrıca `.codex/config.toml`; Codex IDE uzantısı
aynı dosyayı okur). Entegrasyonlar ve MCP sayfasının her iki sekmesinde de bir **Codex CLI** hazır ayarı vardır: kaydı sizin için yazan
`codex mcp add` komutunu içeren bir <span class="ci-ui" data-key="CodexCommand">Codex CLI (komut satırı)</span> bloğu ve yapıştırılmak üzere aynı kaydın
`~/.codex/config.toml` tablosu. <span class="ci-ui" data-key="CodexConfigHint">Codex ~/.codex/config.toml dosyasını, güvenilen bir projede ayrıca .codex/config.toml dosyasını
okur; Codex IDE uzantısı da aynı dosyayı kullanır. Tabloyu oraya ekleyin veya tabloyu sizin için yazan yukarıdaki komutu çalıştırın.</span>

**Yerel (stdio).** Komut, web sunucusuyla birlikte kurulan CLI'dir (sürüm arşivinde `web/` klasörünün yanındaki `cli/` klasöründe de bulunur) veya `PATH` üzerindeki `contextindex` komutudur (arşivin `cli/` klasörü ya da
[.NET aracı](../cli/index.md#net-tool)); veri dizini bu kuruluma ait olandır:

```bash
codex mcp add contextindex --env ContextIndex__DataDirectory=<data directory> -- contextindex mcp
```

```toml title="~/.codex/config.toml (local)"
[mcp_servers.contextindex]
command = "contextindex"
args = ["mcp"]

[mcp_servers.contextindex.env]
ContextIndex__DataDirectory = "<data directory>"
```

Windows yolları, `codex mcp add` komutunun yazdığı gibi, tek tırnak içinde TOML sabit dizeleri olarak yazılır:
`command = 'C:\ContextIndex\cli\contextindex.exe'`. Codex, bir stdio sunucusunun başlaması için 10 saniye bekler; yavaş bir makinede
kayda `startup_timeout_sec = 30` ekleyin (bkz. [MCP bağlantı sorunları](../troubleshooting/mcp-connection.md)).

**Uzak (Streamable HTTP).** Codex, API anahtarını bir ortam değişkeninden okur ve bearer token olarak gönderir:

```bash
codex mcp add contextindex --url https://contextindex.example.org/mcp --bearer-token-env-var CONTEXTINDEX_API_KEY
```

```toml title="~/.codex/config.toml (remote)"
[mcp_servers.contextindex]
url = "https://contextindex.example.org/mcp"
bearer_token_env_var = "CONTEXTINDEX_API_KEY"
```

<span class="ci-ui" data-key="CodexRemoteKeyHint">Codex API anahtarını CONTEXTINDEX_API_KEY ortam değişkeninden okur ve bearer token olarak gönderir; böylece anahtar hiçbir
zaman config.toml dosyasına kaydedilmez. Değişkeni Codex'i başlatan ortamda tanımlayın.</span> Değişken, [API Erişimi](../user-guide/api-access.mdx)
sayfasından alınan bir `cix_…` anahtarını tutar.

Seçenek adları Codex sürümleri arasında değişebilir; `codex mcp --help` komutu, sürümünüzdekileri listeler.

## VS Code ve GitHub Copilot {#vs-code}

VS Code'daki GitHub Copilot ajan modu, MCP sunucularını `.vscode/mcp.json` dosyasından okur (biçim `mcpServers` değil, `servers` şeklindedir).

**Uzak.** Sayfa, anahtarı bir kez isteyen ve VS Code'un gizli bilgi deposunda saklayan bir yapılandırma oluşturur:

```json title=".vscode/mcp.json"
{
  "inputs": [
    {
      "type": "promptString",
      "id": "contextindex-api-key",
      "description": "ContextIndex API key (cix_...)",
      "password": true
    }
  ],
  "servers": {
    "contextindex": {
      "type": "http",
      "url": "https://contextindex.example.org/mcp",
      "headers": {
        "Authorization": "Bearer ${input:contextindex-api-key}"
      }
    }
  }
}
```

OAuth için `inputs` ve `headers` alanlarını eklemeyin; bu durumda VS Code oturum açma seçeneği sunar.

**Yerel** (sayfada hazır ayarı yoktur; aynı sunucunun VS Code biçimindeki yapılandırması):

```json title=".vscode/mcp.json"
{
  "servers": {
    "contextindex": {
      "type": "stdio",
      "command": "contextindex",
      "args": ["mcp"],
      "env": { "ContextIndex__DataDirectory": "<data directory>" }
    }
  }
}
```

Kaydettikten sonra sunucuyu dosyadan (VS Code, kaydın üzerinde **Start** seçeneğini gösterir) veya Copilot sohbetinin araç listesinden başlatın.

## Cursor {#cursor}

**Uzak.** Sayfanın oluşturduğu yapılandırma:

```json title=".cursor/mcp.json"
{
  "mcpServers": {
    "contextindex": {
      "url": "https://contextindex.example.org/mcp",
      "headers": {
        "Authorization": "Bearer cix_YOUR_API_KEY"
      }
    }
  }
}
```

`cix_YOUR_API_KEY` değerini kendi anahtarınızla değiştirin. Dosyayı gerçek bir anahtarla depoya kaydetmeyin; depoyu başkalarıyla
paylaşıyorsanız proje dosyası yerine genel `~/.cursor/mcp.json` dosyasını kullanın.

**Yerel:** `.cursor/mcp.json` dosyasında yukarıdaki [JSON biçimi](#json-clients).

## Kaynak kod çalışma kopyasından {#from-source}

<span class="ci-ui" data-key="FromSource">Kaynaktan (dotnet run)</span> yerel istemci seçeneği, CLI'yi deponun bir klonundan çalıştırır; sayfada
<span class="ci-ui" data-key="McpJsonFromSource">Kaynak kod çalışma kopyasından</span> olarak etiketlenir. `src/ContextIndex.Cli` yolu görecelidir: ajanı depo
kökünde başlatın veya bu yolu mutlak bir yolla değiştirin.

```json title=".mcp.json"
{
  "mcpServers": {
    "contextindex": {
      "command": "dotnet",
      "args": [
        "run",
        "--project",
        "src/ContextIndex.Cli",
        "--",
        "mcp"
      ],
      "env": {
        "ContextIndex__DataDirectory": "<data directory>"
      }
    }
  }
}
```

`dotnet run` önce CLI'yi derler; bu da ilk başlatmayı yavaşlatır. Başlatma zaman aşımı kısa olan ajanlar beklemekten vazgeçebilir. Bunun yerine
bir kez yayımlayın (`dotnet publish src/ContextIndex.Cli -c Release -o <dir>`) ve `<dir>/contextindex mcp` komutunu kullanın. Ayrıca bkz.
[ContextIndex'i Visual Studio'dan çalıştırma](../developer-guide/visual-studio#contextindexcli-and-the-mcp-stdio-server).

## Docker'da ContextIndex {#docker}

Kapsayıcı görüntüsü CLI'yi içerir (kapsayıcı içinde `PATH` üzerindeki `contextindex` komutu). Docker ana makinesindeki bir ajanın iki
seçeneği vardır:

- **Uzak (önerilen):** yukarıdaki gibi bir API anahtarıyla `http://<host>:<port>/mcp` adresine bağlanın.
- **Kapsayıcı üzerinden yerel:** ajanın stdio sunucusunu çalışan kapsayıcının içinde başlatmasını sağlayın. `-T` seçeneği, protokolü
  bozacak olan terminali kapatır; komutu Compose dosyasının bulunduğu klasörde çalıştırın:

  ```json
  {
    "mcpServers": {
      "contextindex": {
        "command": "docker",
        "args": ["compose", "exec", "-T", "contextindex", "contextindex", "mcp"]
      }
    }
  }
  ```

## Hangi veri dizini? {#data-directory}

Yerel sunucu, dizini kendi veri dizininden okur. `ContextIndex__DataDirectory` belirtilmediğinde `CONTEXTINDEX_DATA` değişkenini
veya platformun varsayılanını kullanır:

| Platform | Varsayılan veri dizini |
|---|---|
| Windows | `%LOCALAPPDATA%\ContextIndex` |
| macOS | `~/Library/Application Support/ContextIndex` |
| Linux | `$XDG_DATA_HOME/contextindex`, aksi takdirde `~/.local/share/contextindex` |

Web sunucusu PostgreSQL kullanıyorsa yerel sunucunun aynı veritabanı ayarlarına ihtiyacı vardır (`ContextIndex__Database__Provider` ve
`ContextIndex__Database__ConnectionString` veya veri dizinindeki `database.json` dosyası). Bkz.
[Veri dizini](../administration/data-directory.md).

## Bağlantıyı test etme {#test-the-connection}

1. **Ajandan** ContextIndex projelerini listelemesini **isteyin**. Ajan, `get_project_information` aracını çağırır ve projelerinizi yanıt olarak verir.
   Claude Code'da `/mcp`, sunucuyu araçlarıyla birlikte bağlı olarak gösterir ([araç başvurusu](./tools.md) bunları listeler); `claude mcp list` her sunucuyu kontrol eder.
2. **İstatistiklere bakın.** Çağrı, <span class="ci-ui" data-key="Monitoring">İzleme</span> → <span class="ci-ui" data-key="NavMcpAnalytics">MCP
   analizi</span> altında (yöneticiler için), `stdio` veya `http` aktarım yöntemiyle görünür; bkz. [MCP analizi](../user-guide/mcp-analytics.mdx).
3. **Yerel sunucuyu elle test edin.** Hata vermeden başlamalı ve girdi beklemelidir:

   ```bash
   contextindex mcp
   ```

   Hata varsa stderr çıktısına yazdırılır ve komut sonlanır (bkz. [Sorunlar ve çözümler](#problems-and-solutions)). Ctrl+C ile durdurun.
4. **Uzak uç noktasını curl ile test edin.** `MCP-Protocol-Version` üst bilgisi olmadan gönderilen tek bir istek `initialize` olmadan çalışır. Bu üst bilgiyi gönderen bir betik önce başlatma yapmalı ve `Mcp-Session-Id` değerini saklamalıdır; bkz. [Betik tabanlı HTTP istemcileri](./remote-mcp.md#scripted-clients):

   ```bash
   curl -s https://contextindex.example.org/mcp \
     -H "Authorization: Bearer cix_YOUR_API_KEY" \
     -H "Content-Type: application/json" \
     -H "Accept: application/json, text/event-stream" \
     -d '{"jsonrpc":"2.0","id":1,"method":"tools/list"}'
   ```

   Yanıt bir olay akışıdır: `event: message`, ardından `data: {"result":{"tools":[…]}, …}`.
5. Protokolün test aracı olan **MCP Inspector** da her iki aktarım yöntemiyle çalışır (`npx @modelcontextprotocol/inspector`): URL ve
   `Authorization` üst bilgisiyle *Streamable HTTP* seçeneğini veya `contextindex` komutu ve `mcp` bağımsız değişkeniyle *STDIO* seçeneğini seçin.

## Sorunlar ve çözümler {#problems-and-solutions}

| Sorun | Neden | Çözüm |
|---|---|---|
| Yerel sunucu şu mesajla hemen sonlanıyor: <span class="ci-msg">ContextIndex is not initialized in this data directory/database. Start the web host once or run 'contextindex migrate'; the stdio MCP server never creates or changes a database.</span> | Veri dizini veya veritabanı boş ya da sunucu başka bir veri dizinine bakıyor. | `ContextIndex__DataDirectory` ayarını kontrol edin. Web sunucusunu bir kez başlatın veya `contextindex migrate` komutunu çalıştırın. |
| <span class="ci-msg">The database schema is older than this ContextIndex version (…; pending migrations: …). The stdio MCP server never upgrades databases: start the web host or run 'contextindex migrate'.</span> | CLI, veritabanından daha yeni (örneğin yalnızca CLI güncellendikten sonra). | Yeni web sunucusunu bir kez başlatın (veritabanını yükseltir) veya `contextindex migrate` komutunu çalıştırın; bkz. [contextindex migrate](../cli/migrate.md). |
| Ajan hiçbir proje listelemiyor | Projeler devre dışı, henüz dizinlenmemiş veya sunucu başka bir veri dizinini okuyor (örneğin başka bir kullanıcının `%LOCALAPPDATA%` dizini). | <span class="ci-ui">Yerel sunucu, dizini … konumunda okur</span> metnindeki yolu yapılandırmanızın `env` alanıyla karşılaştırın. |
| Ajan, başlatma sırasında zaman aşımı bildiriyor | `dotnet run` önce projeyi derler. | Yayımlanmış bir CLI kullanın (bkz. [Kaynak kod çalışma kopyasından](#from-source)). |
| `command not found` / `'contextindex' is not recognized` | CLI, ajanın `PATH` ortam değişkeninde yer almıyor. | `contextindex(.exe)` dosyasının tam yolunu kullanın. |
| Uzak: `401 Unauthorized` | API anahtarı eksik, yanlış, süresi dolmuş veya iptal edilmiş ya da OAuth token'ının süresi dolmuş. | Yeni bir anahtar oluşturun; üst bilginin tam olarak `Authorization: Bearer cix_…` veya `X-Api-Key: cix_…` olduğunu kontrol edin. Bkz. [HTTP üzerinden uzak MCP](./remote-mcp.md#errors). |
| Uzak: `429 Too Many Requests` | Anahtarın veya kullanıcının hız sınırına ulaşıldı. | `Retry-After` değerinde belirtilen saniye kadar bekleyin; bkz. [hız sınırları](./remote-mcp.md#rate-limits). |
| Uzak: `/mcp` yolunda `404` | Uç nokta kapalı (`ContextIndex:RemoteMcp:Enabled=false`) veya bir proxy yolu iletmiyor. | Uç noktayı açın veya proxy yönlendirmesini düzeltin. |
| Uzak: `406 Not Acceptable` | İstemci (veya bir test aracı) `text/event-stream` türünü kabul etmiyor. | `Accept: application/json, text/event-stream` üst bilgisini gönderin. |
| Bir sunucudaki kod örnekleri `http://localhost:…` içeriyor | Sayfa `localhost` üzerinden açılmış. | `ContextIndex:PublicBaseUrl` ayarını tanımlayın veya sayfayı herkese açık adres üzerinden açın. |

## İlgili sayfalar {#related-pages}

- [MCP](./index.md): yerel ve uzak bağlantı karşılaştırması, sunucunun hiçbir zaman yapmadıkları.
- [HTTP üzerinden uzak MCP](./remote-mcp.md): API anahtarları, OAuth, sınırlar ve hatalar.
- [Araç başvurusu](./tools.md).
- [API Erişimi](../user-guide/api-access.mdx): API anahtarları oluşturma ve iptal etme.
- [contextindex mcp](../cli/mcp.md).

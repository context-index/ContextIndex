---
title: "Kodlama ajanı ContextIndex'i kullanamıyor"
description: "MCP sunucusu başlamıyor, ajan hiçbir araç veya proje göremiyor ya da eski verileri görüyor veya uzak MCP bağlantısı reddediliyor: stdio ve HTTP için nedenler ve çözümler."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Kodlama ajanları ContextIndex'e iki şekilde erişir: **yerel MCP sunucusunu** (`contextindex mcp`, stdio) kendileri başlatır veya
çalışan bir web sunucusunun **uzak MCP uç noktasına** (`http(s)://<host>/mcp`) bağlanır. Kurulum için [İstemci bağlama](../mcp/connect-a-client)
sayfasına bak.

## Yerel (stdio) {#local-stdio}

| Belirti veya mesaj | Neden | Çözüm |
|---|---|---|
| Ajan, sunucunun başlatılamadığını, *command not found* veya *ENOENT* hatasını bildiriyor | Komut, ajan işleminin `PATH` değişkeninde yer almıyor. Sürüm arşivlerinde CLI, `web/` klasörünün yanındaki `cli/` klasöründe bulunur; bu durumda **Entegrasyonlar ve MCP** sayfasındaki örneklerde yalnızca `contextindex` gösterilir. | Yapılandırmada `cli/contextindex` dosyasının (Windows'ta `cli\contextindex.exe`) **mutlak yolunu** kullanın. |
| Codex CLI: komut elle çalıştırıldığında çalışmasına rağmen sunucu zamanında başlamıyor (Codex günlüğünde veya `/mcp` listesinde başlatma zaman aşımı görülüyor) | Codex, bir stdio sunucusunun başlaması için 10 saniye bekler. CLI'nin yavaş bir makinede, henüz önbelleğe alınmamış bir diskte ilk kez başlatılması veya kaynak kodun yerel kopyasından `dotnet run` ile çalıştırılması daha uzun sürebilir. | `~/.codex/config.toml` dosyasındaki `[mcp_servers.contextindex]` tablosuna `startup_timeout_sec = 30` ekle; kaynak kodun yerel kopyasını kullanıyorsan CLI'yi önceden bir kez derle veya yayımla. |
| `contextindex`, .NET aracı olarak çalışıyor ve veritabanını reddediyor (şema daha eski veya daha yeni) | Araç, web sunucusundan farklı bir sürüme güncellenmiş veya farklı bir sürümde yüklenmiş. | `dotnet tool update -g ContextIndex.Cli --version <web host version> --source <folder>` ([.NET aracı](../cli/index.md#net-tool)). |
| macOS: sunucu başlatılırken sonlandırılıyor | İndirilen dosyalardaki karantina özniteliği. | `xattr -dr com.apple.quarantine <folder>` ([macOS](../installation/macos#gatekeeper-and-quarantine)). |
| <span class="ci-msg">ContextIndex is not initialized in this data directory/database. Start the web host once or run 'contextindex migrate'; the stdio MCP server never creates or changes a database.</span> | MCP sunucusu, ContextIndex'in hiç çalıştırılmadığı bir veri dizinine bakıyor; bunun nedeni genellikle web sunucusunun başka bir dizin kullanmasıdır (başka bir hesap, bir hizmet, `ContextIndex__DataDirectory`). | Web sunucusunun veri dizinini belirt: `--env ContextIndex__DataDirectory=<folder>` (Claude Code) veya `"env": { "ContextIndex__DataDirectory": "<folder>" }`. |
| <span class="ci-msg">The database schema is older than this ContextIndex version (…). The stdio MCP server never upgrades databases: start the web host or run 'contextindex migrate'.</span> | Ajan, son çalıştırılan web sunucusundan daha yeni bir CLI başlatıyor. | Yeni web sunucusunu bir kez başlat (veritabanını yükseltir) veya ajanı aynı sürümdeki CLI'ye yönlendir. |
| <span class="ci-msg">The management database was upgraded by a newer ContextIndex version: …</span> | Ajan daha eski bir CLI başlatıyor. | Ajanı yeni sürümün `cli` klasörüne yönlendir. |
| Araçlar çalışıyor ancak hiçbir proje listelenmiyor | Başka bir veri dizini kullanılıyor (yukarıya bak) veya veritabanı yalnızca web sunucusunun yapılandırmasında (`appsettings.json`) ayarlanmış; CLI bu dosyayı okumaz. | MCP yapılandırmasında da veritabanını ortam değişkenleriyle (`ContextIndex__Database__Provider`, `ContextIndex__Database__ConnectionString`) ayarla. |
| Sonuçlar güncel değil | MCP sunucusu yalnızca okur; dizinleme yapmaz. | Web sunucusunu çalışır durumda tut (zamanlamasına göre dizinleme yapar) veya `contextindex index` komutunu çalıştır. |
| Anlamsal arama hiçbir sonuç döndürmüyor, anahtar kelime araması çalışıyor | Yüklü bir embedding modeli yok veya projenin embedding'leri beklemede. | Modeli indir (Yapay zekâ → Modeller ve Embedding'ler) ve projenin dizinlenmesini bekle. |

Komutu, ajanla aynı ortamda elle test et:

```bash
/path/to/cli/contextindex info          # shows the data directory, the database and the projects
```

## Uzak (HTTP) {#remote-http}

| Yanıt | Neden | Çözüm |
|---|---|---|
| `WWW-Authenticate: Bearer resource_metadata="…"` içeren `401` | Kimlik bilgileri yok. OAuth desteği olan istemciler oturum açma işlemini burada başlatır. | Bir API anahtarı gönder (`Authorization: Bearer cix_…`) veya istemcinin OAuth üzerinden oturum açmasına izin ver. |
| `401` *Authentication is required: …* | API anahtarı yanlış, süresi dolmuş, iptal edilmiş veya sahibi devre dışı bırakılmış. | **Geliştiriciler → API Erişimi** altında yeni bir anahtar oluştur. |
| `invalid_token`: *The access token is invalid, expired or revoked.* | OAuth token'ının süresi dolmuş veya token iptal edilmiş (parola, rol veya hesap değişmiş). | İstemcide yeniden oturum aç. |
| `400` *HTTPS is required.* | Başka bir bilgisayardan şifrelenmemiş HTTP üzerinden OAuth kullanılıyor. | HTTPS kullanın. |
| `503` *The OAuth authorization server is unavailable: in central mode its issuer and resource must not be taken from the request's Host header. …* | Merkezi mod kullanılıyor ancak `PublicBaseUrl` veya açıkça belirtilmiş bir `AllowedHosts` ayarı yok. | `ContextIndex:PublicBaseUrl` ayarını yap. |
| `/mcp`, MCP uç noktası olarak yanıt vermiyor (bunun yerine bir sayfa veya *not found* yanıtı geliyor) | Uzak MCP kapalı (`ContextIndex:RemoteMcp:Enabled=false`). | Uzak MCP'yi aç veya yerel sunucuyu kullan. |
| <span class="ci-msg">The tool '…' changes data: the API key or token needs the scope 'mcp:write'.</span> | Veri değiştiren bir eklenti MCP aracı bu kapsam olmadan çağrıldı; `/mcp` üzerinde `write` ve `admin` kapsamları sayılmaz. | <span class="ci-ui" data-key="ApiKeyMcpWrite">Eklentilerin MCP araçları veri değiştirebilir (mcp:write)</span> seçeneğiyle bir API anahtarı oluştur veya OAuth ile yeniden oturum açıp onay ver. |
| `429` *Too many requests. Wait before retrying.* | Anahtar başına sınır (varsayılan olarak dakikada 240 istek). | İstek hızını azalt veya `ContextIndex:RateLimiting:ApiRequestsPerMinute` değerini artır. |
| Herhangi bir yanıt alınmadan bağlantı başarısız oluyor | Adres yanlış, sunucu başka bir makinede Yerel modda çalışıyor veya bir proxy bağlantıyı engelliyor. | URL'yi bir tarayıcıda kontrol et: `https://<host>/health`. |

Anahtarlar, token'lar ve oturum açma hakkında daha fazla bilgi: [Oturum açma sorunları](./sign-in-problems#api-keys-and-mcp-clients-are-refused).

## İlgili sayfalar {#related-pages}

- [İstemci bağlama](../mcp/connect-a-client), [Uzak MCP](../mcp/remote-mcp)
- [Hızlı başlangıç → Kodlama ajanını bağla](../getting-started/quick-start#7-connect-your-coding-agent-mcp)

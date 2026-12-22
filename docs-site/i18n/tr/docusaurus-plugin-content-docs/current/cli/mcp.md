---
title: "contextindex mcp"
description: "stdio üzerinden çalışan yerel, salt okunur MCP sunucusu: ne yapar, ne gerektirir, bir kodlama ajanı onu nasıl başlatır ve mesajları ne anlama gelir."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

`contextindex mcp`, **yerel MCP sunucusunu** çalıştırır: Model Context Protocol üzerinden **stdin ve stdout** aracılığıyla iletişim kurar; böylece bir kodlama ajanı
(Claude Code, Codex CLI, VS Code, Cursor ve diğerleri) onu bir alt süreç olarak başlatabilir ve yerel dizine sorular yöneltebilir. Web uygulamasının
uzak `/mcp` uç noktasıyla aynı araç kümesini sunar; ağ bağlantısı, API anahtarı veya oturum açma gerektirmez.

```text
contextindex mcp [--data <data-directory>]
```

Komutun kendine özgü bir seçeneği yoktur. Normalde bu komutu bir terminalde kendiniz çalıştırmazsınız: ajan onu başlatır ve onunla iletişim kurar.

## Ne yapar {#what-it-does}

| Özellik | Davranış |
|---|---|
| Aktarım | stdio. **stdout yalnızca protokolü taşır**; tüm günlük satırları stderr akışına gider. |
| Sunucu adı | Ürün sürümüyle birlikte `contextindex` (`contextindex --version` komutundaki sürümle aynı). |
| Araçlar | [Araç başvurusundaki](../mcp/tools.md) salt okunur yerleşik araçlar: `search_documentation`, `search_knowledge`, `get_document`, `get_json_value`, `get_document_hierarchy`, `get_table_details`, `find_entities`, `get_entity_relationships`, `trace_dependencies`, `analyze_impact`, `get_impact_diagram`, `get_project_structure`, `get_project_information`, `get_indexing_status`, `get_architecture_map`, `get_file_dependencies`, `get_cross_project_map`, `get_token_usage_summary`, `get_build_state`, `list_ui_contributions`, `list_plugin_data`, `export_plugin_data`. Her yerleşik araç salt okunur, tahribatsız, idempotent ve kapalı dünya olarak işaretlenir. Etkinleştirilmiş eklentilerin salt okunur araçları da eklenir; veri değiştiren eklenti araçları stdio üzerinden hiçbir zaman sunulmaz. |
| İstem ve kaynaklar | `cite_sources` istemi ve atıf yapılan bölümlerin kaynak şablonu (`contextindex://project/{projectId}/file/{+path}`); bkz. [İstem ve kaynaklar](../mcp/tools.md#prompt-and-resources). |
| Erişim | **Yerel okuyucu**: dizindeki her proje okunabilir. Süreci başlatabilen herkes zaten veri dizinini okuyabildiğinden, kullanıcı hesaplarının proje izinleri uygulanmaz. |
| Veritabanı | **Şema açısından salt okunur** olarak açılır: hiçbir zaman veritabanı oluşturmaz, yükseltmez veya veritabanına geçiş uygulamaz. |
| Dizinleme | Yok. Sunucu mevcut dizinden yanıt verir. Web uygulamasının zamanlamalarıyla veya [`contextindex index`](./index-command.md) komutuyla dizini güncel tutun. |
| Çalışma süresi | İstemci stdin akışını kapatana veya süreci durdurana kadar. |

Sunucu ayrıca başlangıçta istemciye, ajana nereden başlayacağını söyleyen **talimatlar** gönderir:

> ContextIndex provides read-only, source-backed knowledge about indexed software projects (documentation, source code, database
> schemas and their relationships). For questions about ContextIndex itself (its dashboard, settings and features)
> call search_documentation first and do not guess a feature it does not describe. For the indexed projects
> start with search_knowledge; open full text with get_document; use get_table_details,
> get_entity_relationships, trace_dependencies and analyze_impact for structural questions. For sub-projects, solutions, workspaces,
> modules, layers and how a project is organized call get_project_structure (get_project_information lists source folders, not
> sub-projects). For one value of a large JSON file call get_json_value with its JSON Pointer (e.g. /cases/12/result) instead of
> reading the whole document. Cite numbered sources in evidence order. Use the supplied clickable file:line Markdown links, preferring
> the local file when available, then the indexed dashboard. Relationship certainty: verified (proven by a parser/compiler),
> documented (stated in documentation), inferred (potential; only when includeInferred=true).

## Gereksinimler {#requirements}

- **Başlatılmış** bir veri dizini: web uygulaması bu dizinle bir kez çalıştırılmış (ilk çalıştırma kurulumu) veya `contextindex migrate` komutu
  veritabanını oluşturmuş olmalıdır. Boş bir klasörde sunucu durur (bkz. [Mesajlar](#messages)).
- Dizinleme yapan kurulumla **aynı veri dizini ve veritabanı**: CLI [yapılandırma kuralları](./index.md#configuration)
  geçerlidir. Sunucunun hangi klasörü kullanacağını ajanın ortamı belirler; bu nedenle dizin, ilgili kullanıcının varsayılan klasöründe değilse istemci
  yapılandırmasında `ContextIndex__DataDirectory` değerini ayarlayın.
- **Aynı şema sürümü**: daha yeni bir ContextIndex sürümünün `mcp` komutu, web uygulaması veya `contextindex migrate` komutu
  yükseltme yapana kadar eski bir veritabanını reddeder; her sürüm de kendisinden daha yeni bir sürümün veritabanını reddeder.
- Anlamsal ve hibrit arama için projelerin embedding modeli veri dizinine yüklenmiş olmalıdır; aksi takdirde arama
  anahtar kelimelere döner ve bunu uyarılarında belirtir.

## İstemci yapılandırması {#client-configuration}

`command` ve `args` ile kullanılan yaygın yapı:

```json
{
  "mcpServers": {
    "contextindex": {
      "command": "contextindex",
      "args": ["mcp"],
      "env": { "ContextIndex__DataDirectory": "/path/to/data" }
    }
  }
}
```

- Bir sürüm arşivi kullanırken, klasör `PATH` üzerinde değilse `cli/contextindex` dosyasının tam yolunu kullanın (Windows için JSON içinde: `cli\\contextindex.exe`).
  Varsayılan veri dizini doğruysa `env` alanını eklemeyin.
- Kaynak kodun yerel kopyasından çalıştırırken: `"command": "dotnet"`, `"args": ["run", "--project", "<repo>/src/ContextIndex.Cli", "--", "mcp"]`. İlk
  başlatma projeyi derler; bu, istemcinin bekleme süresini aşabilir. Önceden bir kez derleyin veya CLI uygulamasını yayımlayın.
- [.NET aracı](./index.md#net-tool) kullanıldığında, `dotnet tool install -g` komutundan sonra `contextindex` komutu `PATH` üzerinde bulunur; aracı web uygulamasıyla aynı
  sürümde tutun (daha eski veya daha yeni bir araç, farklı şema sürümüne sahip bir veritabanını reddeder).
- Claude Code: `claude mcp add contextindex -- contextindex mcp`.
- Codex CLI: `codex mcp add contextindex --env ContextIndex__DataDirectory=<data directory> -- contextindex mcp` veya
  `~/.codex/config.toml` dosyasındaki `[mcp_servers.contextindex]` tablosu; Codex, sunucunun başlaması için 10 saniye bekler
  (`startup_timeout_sec` ayarı bu süreyi artırır).

Her istemci (Claude Code, Codex CLI, VS Code ve GitHub Copilot, Cursor ve diğerleri) için hem stdio hem de HTTP
kod parçacıkları [Bir kodlama ajanını bağlama](../mcp/connect-a-client.md) sayfasındadır.

## Elle deneme {#trying-it-by-hand}

Sunucu, stdin üzerinden JSON-RPC mesajlarını bekler. Başladığını görmek için bir terminalde çalıştırın: bir
istemci `initialize` gönderene kadar stdout akışına hiçbir şey yazmaz; stdin akışını kapattığınızda (Windows üzerinde Ctrl+Z ve ardından Enter, Linux ve macOS üzerinde Ctrl+D) veya Ctrl+C tuşlarına bastığınızda sonlanır.
Gerçek testler için bir MCP istemcisi veya `contextindex` komutu ve `mcp` bağımsız değişkeniyle MCP Inspector kullanın.

## Mesajlar {#messages}

| Mesaj (stderr) | Neden | Çözüm |
|---|---|---|
| <span class="ci-msg">error: ContextIndex is not initialized in this data directory/database. Start the web host once or run 'contextindex migrate'; the stdio MCP server never creates or changes a database.</span> | Veri dizini (veya yapılandırılmış veritabanı) boştur. Genellikle istemci, sunucuyu web uygulamasından farklı bir kullanıcıyla veya farklı bir veri diziniyle başlatır. | Aynı ortamda `contextindex info` komutuyla klasörü kontrol edin; istemci yapılandırmasında `ContextIndex__DataDirectory` değerini ayarlayın. Yeni bir kurulumda web uygulamasını bir kez çalıştırın veya `contextindex migrate` komutunu çalıştırın. |
| <span class="ci-msg">error: The database schema is older than this ContextIndex version (&lt;version&gt;; pending migrations: &lt;list&gt;). The stdio MCP server never upgrades databases: start the web host or run 'contextindex migrate'.</span> | CLI, veritabanından önce güncellenmiştir. | Yeni web uygulamasını başlatın veya [`contextindex migrate`](./migrate.md) komutunu çalıştırın. |
| <span class="ci-msg">error: The management database was upgraded by a newer ContextIndex version: …</span> | CLI, veritabanından daha eskidir. | Kurulu sürümün CLI uygulamasını kullanın (istemci yapılandırmasındaki yolu güncelleyin). |

Üçü de süreci `2` çıkış koduyla sonlandırır; istemci genellikle sunucunun kapandığını veya başlatılamadığını bildirir ve
stderr satırlarını MCP günlüğünde gösterir.

:::tip[Ajan hiçbir proje görmüyor]

Sunucu yalnızca **kendi** veri dizini ve veritabanındaki projeleri okur. `get_project_information` hiçbir proje döndürmüyorsa sunucu
web uygulamasından farklı bir veri diziniyle çalışıyordur: istemciyle aynı ortamda çalıştırılan `contextindex info` komutunun
`dataDirectory` ve `database` değerlerini web uygulamasındaki *Yönetim → Veritabanı* ile karşılaştırın.

:::

## İlgili sayfalar {#related-pages}

- [MCP](../mcp/index.md): yerel ve uzak MCP karşılaştırması.
- [Bir kodlama ajanını bağlama](../mcp/connect-a-client.md) ve [Araç başvurusu](../mcp/tools.md).
- [HTTP üzerinden uzak MCP](../mcp/remote-mcp.md): web uygulamasının `/mcp` uç noktası.
- [CLI başvurusu](./index.md): yapılandırma, veri dizini, çıkış kodları.

---
title: MCP
description: ContextIndex'in Model Context Protocol aracılığıyla kodlama ajanlarına yerel olarak stdio veya uzaktan Streamable HTTP üzerinden salt okunur yerleşik araçlarla proje bilgisi sunması.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

ContextIndex bir **MCP sunucusudur**. Bir kodlama ajanı (Claude Code, Codex CLI, VS Code içindeki GitHub Copilot, Cursor ve diğer tüm MCP
istemcileri) sunucuya bağlanır ve binlerce dosyayı okumak yerine onun araçlarını çağırır: satır referanslarıyla hibrit arama, tam
belgeler, veritabanı tabloları, varlık ilişkileri, bağımlılık izleri, etki analizi, mimari ve proje yapısı.

Aynı yerleşik araçlar ([araç başvurusunda](./tools.md) listelenir) iki aktarım yöntemi üzerinden sunulur. Bunlar **salt okunurdur**: hiçbir
yerleşik araç bir kaynak dosyasını, belgeleri, Git geçmişini, dizini veya ContextIndex yapılandırmasını değiştiremez. Veri değiştiren eklenti
araçları yalnızca `/mcp` üzerinde, bir yönetici bunları etkinleştirdikten sonra ve `mcp:write` kapsamıyla mümkündür; bkz.
[Eklenti araçları](./tools.md#plugin-tools).

## Yerel veya uzak {#local-or-remote}

| | Yerel (stdio) | Uzak (Streamable HTTP) |
|---|---|---|
| Nasıl çalışır | Ajan, [CLI](../cli/mcp.md) komutlarından `contextindex mcp` komutunu bir alt süreç olarak başlatır ve stdin ile stdout üzerinden iletişim kurar | Ajan, çalışan bir ContextIndex web sunucusunun `http(s)://<host>/mcp` adresine bağlanır |
| Nerede | Ajanın çalıştığı makinede, dizinin (veri dizininin) yanında | Sunucuya erişebilen herhangi bir makinede |
| Kimlik doğrulama | Yok: veri dizinini okuyabilen herkes içindeki tüm projeleri okuyabilir | Bir kullanıcının [API anahtarı](./remote-mcp.md#api-keys) veya [OAuth erişim token'ı](./remote-mcp.md#oauth) |
| Neleri görebilir | Yerel dizindeki etkinleştirilmiş tüm projeler | Kullanıcının okuyabildiği etkinleştirilmiş projeler (bir API anahtarı ayrıca belirli projelerle sınırlandırılabilir) |
| Veritabanı | Dizini salt okunur olarak açar; hiçbir zaman veritabanı oluşturmaz, yükseltmez veya değiştirmez | Web sunucusunun kendi bağlantısı |
| Hız sınırı | Yok | API anahtarı, kullanıcı veya adres başına token kovası (`RemoteMcp:RequestsPerMinute`, varsayılan 240) |
| Analiz | Araç çağrıları, aktarım yöntemi `stdio` ve çağıran `local` olarak kaydedilir | Araç çağrıları, aktarım yöntemi `http` ve kullanıcı, API anahtarı kimliği veya OAuth istemci kimliği ile kaydedilir |
| Tipik kullanım | ContextIndex'in yerel olarak kurulu olduğu bir geliştirici makinesi | Bir ekip sunucusu (merkezî mod) veya bir kapsayıcı |

Her iki aktarım yöntemi de aynı araçları aynı bağımsız değişkenler ve sonuçlarla sunar; [araç başvurusu](./tools.md) her ikisi için de geçerlidir. Bunlar
aynı anda kullanılabilir: web sunucusu `/mcp` üzerinden hizmet verirken birden fazla ajan kendi stdio sunucusunu çalıştırabilir.

:::tip[Hangisini kullanmalıyım?]

ContextIndex kendi bilgisayarınızda çalışıyorsa **yerel (stdio)** yöntemini kullanın: anahtar ve ağ gerekmez, komut dışında yapılandırılacak bir şey yoktur.
ContextIndex bir sunucuda, Docker içinde veya bir ekip için çalışıyorsa API anahtarıyla ya da istemciniz destekliyorsa OAuth ile **uzak (HTTP)** yöntemini kullanın.
[Bir kodlama ajanını bağlama](./connect-a-client.md) sayfasında her istemci için hazır yapılandırma bulunur.

:::

## Sunucu ajana neler bildirir {#what-the-server-tells-the-agent}

Bir istemci bağlandığında (`initialize`), ContextIndex şunları bildirir:

| Alan | Değer |
|---|---|
| `serverInfo.name` | `contextindex` |
| `serverInfo.version` | Ürün sürümü; `contextindex --version` ve web arayüzündeki sürümle aynıdır (örneğin `0.9.0-beta.1`) |
| `capabilities` | `tools`, `prompts`, `resources` ve `logging`: `cite_sources` istemi ve atıf yapılan bölümlerin kaynak şablonu; bkz. [İstem ve kaynaklar](./tools.md#prompt-and-resources). |
| `instructions` | Aşağıdaki sunucu talimatları. Çoğu ajan bunları sistem istemine ekler. |

Sunucu talimatları, kelimesi kelimesine:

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

Her yerleşik araç, `readOnlyHint: true`, `destructiveHint: false`, `idempotentHint: true` ve
`openWorldHint: false` MCP ek açıklamalarını taşır. Bu nedenle "yazma" araçlarından önce onay isteyen istemciler, bu araçların onay istemeden çalışmasına izin verebilir.

### Protokol sürümleri ve aktarım ayrıntıları {#protocol-versions}

`initialize` kullanan istemciler çalışma klasörleri için HTTP oturumu açabilir. Protokolün 2026-07-28 ve sonraki sürümlerinde HTTP durum bilgisi tutmaz. [Kodlama asistanlarında tıklanabilir kaynaklar](./clickable-citations.md)

- istek hem `application/json` hem de `text/event-stream` kabul etmelidir; aksi takdirde yanıt `406 Not Acceptable` olur;
- yanıtlar `Cache-Control: no-store` taşır (akış: `no-cache,no-store`).

## Hiçbir zaman yapmadıkları {#what-it-never-does}

- **Yerleşik araçlar yazma işlemi yapmaz.** Hiçbir yerleşik araç kaynak dosyalarını, belgeleri, Git geçmişini, dizini, ayarları, kullanıcıları veya
  anahtarları değiştirmez; yalnızca `mcp:write` kapsamıyla etkinleştirilmiş [eklenti araçları](./tools.md#plugin-tools) veri değiştirebilir. Dizinleme, proje
  yapılandırması ve yönetim yalnızca web arayüzünde, HTTP API üzerinden (bir tarayıcı oturumuyla) ve CLI üzerinden kullanılabilir.
- **Dizinin dışına çıkılmaz.** Araçlar dizinlenmiş bilgileri döndürür. İsteğe bağlı herhangi bir dosyayı açmaz, komut çalıştırmaz veya ağa erişmez.
- **Sohbet ve modeller sunulmaz.** MCP, yapay zekâ sohbetini veya model yönetimini sunmaz.
- **Gizli bilgiler sunulmaz.** Sonuçlar hiçbir zaman API anahtarları, token'lar veya bağlantı dizeleri içermez. Kaynak klasörlerin sunucudaki yolları yalnızca
  projeyi yönetebilen çağıranlara gösterilir; API anahtarları, OAuth token'ları ve yerel stdio sunucusu bunları hiçbir zaman görmez.
- **Diğer projeler hakkında bilgi sunulmaz.** Sonuçlar, çağıranın okuyabildiği projelerle sınırlıdır. Çağıranın okuyamadığı bir
  proje, var olmayan bir projeyle tamamen aynı şekilde bildirilir: <span class="ci-msg">Project '…' was not found or you do not have access
  to it.</span>
- **Bağımsız değişkenler saklanmaz.** MCP analizi araç adını, süreyi, sonucu ve boyutları kaydeder; bağımsız değişkenleri veya sonuçları hiçbir zaman kaydetmez.
- **Yerel sunucu hiçbir zaman bir veritabanını değiştirmez.** Veritabanı yoksa veya programdan daha eskiyse `contextindex mcp` başlamayı reddeder;
  [contextindex mcp](../cli/mcp.md) sayfasına bakın.

## Kesinlik ve yerel bilgiye kısa bir bakış {#certainty}

Bir sonuçtaki her varlık ve ilişki bir **kesinlik** değeri taşır:

| Kesinlik | Anlamı | Varsayılan olarak dahil edilir |
|---|---|---|
| `verified` | Bir kaynak öğesinden (DDL kısıtı, çözümlenmiş C# sembolü, derleme bildirimi) bir ayrıştırıcı veya derleyici tarafından kanıtlanmıştır | Evet |
| `documented` | Belgelerde açıkça belirtilmiştir (yapılandırılmış tablolar, diyagramlar, ön bilgiler, bağlantılar) | Evet |
| `inferred` | Sezgisel yöntemlerle türetilmiştir (ad eşleşmeleri, metindeki değinmeler, adlandırma kuralları): yalnızca olası bir ilişkidir | Hayır: `includeInferred=true` veya `minimumCertainty=inferred` geçirin |
| `unknown` | Hedef belirlenememiştir (çözümlenmemiş veya belirsiz bir başvuru) | Hayır: çözümlenmemiş başvurular olarak bildirilir |

Kanıt ayrıca bir bilginin nereden geldiğini belirtir: `scope` (bir `local` çalışma kopyası veya `approved` kaynak), Git dalı için `branch` ve commit için `commit`,
ayrıca yerel değişiklikler içeren dosyalar için `uncommitted`. İncelenmiş bilgilere dayanması gereken ajanlar `approvedOnly=true` ve/veya
`committedOnly=true` geçirir. [Araç başvurusu](./tools.md#common-filters) bu filtreleri açıklar.

## Kullanım senaryoları {#use-cases}

- **Bir tabloyu değiştirmeden önce:** "Orders tablosunu değiştirirsem hangi uygulamalar, hizmetler, tablolar ve tetikleyiciler etkilenebilir?"
  Ajan, `analyze_impact` çağrısı yapar ve bağımlılık yollarını, kesinliği, dosya ve satır referanslarını içeren gruplandırılmış bir yanıt alır.
- **Projeye alışma:** "Bu depo nasıl düzenlenmiş ve hangi bileşenler faturalandırma modülüne bağımlı?" → `get_project_structure`,
  `get_architecture_map`, `trace_dependencies`.
- **Kaynağa dayalı yanıtlar:** ajan, `search_knowledge` ile arama yapar, referans verilen satırları `get_document` ile açar ve tahminde bulunmak
  yerine bunlardan alıntı yapar.
- **Birden fazla depo:** tek bir ContextIndex, her biri kendi veritabanında bulunan birçok projeyi barındırır; `search_knowledge` bunların tümünde
  aynı anda arama yapar ve her sonucun kaynaklandığı projeyi belirtir.

## İlgili sayfalar {#related-pages}

- [Bir kodlama ajanını bağlama](./connect-a-client.md): her istemci için yapılandırma.
- [HTTP üzerinden uzak MCP](./remote-mcp.md): API anahtarları, OAuth, sınırlar ve hatalar.
- [Araç başvurusu](./tools.md): her araç, bağımsız değişken ve sonuç alanı.
- [contextindex mcp](../cli/mcp.md): yerel stdio sunucusu.
- [MCP analizi](../user-guide/mcp-analytics.mdx): kimin hangi aracı, ne sıklıkla ve ne hızda çağırdığı.

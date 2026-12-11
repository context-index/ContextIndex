---
title: HTTP API
description: /api/v1 altındaki sürümlendirilmiş HTTP API, /api/docs adresindeki etkileşimli başvurusu, OpenAPI belgesi, uç nokta grupları, kurallar ve yaygın örnekler.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

ContextIndex, **`/api/v1`** altında JSON tabanlı bir HTTP API sunar. Web arayüzü, betikler, CI işleri ve diğer araçlar aynı API'yi kullanır: okuma
erişimi olan herkes için arama, belgeler, bilgi grafı, etki analizi, proje bilgileri ve dizinleme durumu; oturum açmış kullanıcılar için proje yönetimi, sohbet, izleme, bildirimler ve sistem yönetimi.

Bu bölüm, API'nin nasıl kullanılacağını açıklar. Her uç noktanın, parametrenin ve yanıtın başvurusu iki yerde bulunur: bu sürümün OpenAPI
belgesinden oluşturulan, bu sitedeki [API başvurusu](./http-api/reference) ve **kendi kurulumunuzda** `/api/docs` adresinde bulunan,
çalıştırdığınız sürümün kodundan oluşturulan etkileşimli başvuru.

| Sayfa | İçerik |
|---|---|
| Bu sayfa | Başvurunun konumu, uç nokta grupları, kurallar, örnekler |
| [Kimlik doğrulama](./authentication.md) | Tarayıcı oturumu, API anahtarları, OAuth erişim token'ları, CSRF üst bilgisi, hangi uç noktaların hangi rolü gerektirdiği |
| [Hatalar](./errors.md) | Sorun ayrıntıları biçimi ve nedeni ile çözümüyle birlikte her sorun, durum ve kod |
| [Sürümleme ve sınırlar](./versioning.md) | Sürüm politikası, hız sınırları, sayfa boyutları ve istek boyutu sınırları |
| [API başvurusu](./http-api/reference) | Erişim koşulları, parametreleri, istek ve yanıt gövdeleri, durum kodları ve bir `curl` örneğiyle birlikte her uç nokta |

## Etkileşimli başvuru: /api/docs {#the-interactive-reference-apidocs}

Tarayıcıda **`http(s)://<your host>/api/docs`** adresini açın; örneğin yerel bir kurulumda `http://127.0.0.1:5184/api/docs`. Web
arayüzünde, yan gezinme menüsündeki <span class="ci-ui" data-key="NavApiDocs">API belgeleri</span> öğesi ve
<span class="ci-ui" data-key="NavDevelopers">Geliştiriciler</span> sayfasındaki aynı adlı düğme, bu başvuruyu yeni bir sekmede açar.

| Özellik | Davranış |
|---|---|
| Kimler açabilir | Yalnızca oturum açılmış tarayıcı oturumları. API anahtarı veya OAuth token'ı içeren bir istek `403` yanıtı alır. |
| Neleri gösterir | `/api/v1` altındaki her işlemi etiketlerine göre gruplanmış olarak; açıklamalar, varsayılanlar, izin verilen değerler, sınırlar, sorun yanıtları ve parametreler ile JSON gövdeleri için adlandırılmış gerçekçi örneklerle birlikte gösterir (örnek seçici isteği doldurur). |
| İstekleri deneme | İstekler doğrudan sayfadan gönderilir. Oturumunuz açıkken tarayıcı, oturum çerezinizi otomatik olarak ekler: *Cookie* şeması için herhangi bir giriş gerekmez. API anahtarıyla bir istek denemek için kimlik doğrulama panelinde **Bearer** seçeneğini seçin (önceden seçilidir) ve `cix_…` değerini yapıştırın; Bearer alanı boş bırakılırsa istek oturumunuzu kullanır. Girdiğiniz hiçbir şey tarayıcıda saklanmaz. |
| Durumu değiştiren işlemler | Gerekli `X-Requested-With: ContextIndex` üst bilgisini önceden doldurulmuş olarak listelerler (bkz. [CSRF üst bilgisi](./authentication.md#the-csrf-header)). |
| Çevrimdışı | Sayfa, sunucunuzun dışından hiçbir şey yüklemez: telemetri, YZ ajanı, MCP entegrasyonu veya web yazı tipleri yoktur. |

### Başvurunun dili {#language-of-the-reference}

Başvuru, ContextIndex'te seçtiğiniz **arayüz dilini** kullanır (dil seçici bu seçimi kültür çerezinde saklar):

- başvurunun kendi arayüzü (düğmeler, paneller) bu dilde, Arapça için sağdan sola gösterilir;
- API açıklamaları (giriş, grup adları, özetler, parametre ve şema açıklamaları, örnek başlıkları) çevrilir:
  sayfa, belgeyi `/openapi/v1.json?lang=<code>` adresinden yükler (`de`, `fr`, `es`, `it`, `pt`, `tr`, `el`, `ar`).

Makine tarafından kullanılan bölümler hiçbir zaman çevrilmez: yollar, işlem kimlikleri, etiket adları, şema adları, enum değerleri, parametre adları ve JSON
örnekleri her dilde aynıdır. `lang` parametresi olmadan (veya `lang=en` ya da bilinmeyen bir kodla) belge İngilizcedir; dolayısıyla kod
üreticileri her zaman aynı dosyayı alır.

:::note[Hata mesajları İngilizcedir]

API ve MCP hata yanıtlarındaki mesajlar her dilde İngilizcedir; `Accept-Language` değerine bağlı değildir. Web arayüzü,
aynı servis mesajlarını çevrilmiş olarak gösterir.

:::

## OpenAPI belgesi {#the-openapi-document}

| | |
|---|---|
| URL | `/openapi/v1.json` (çevrilmiş açıklamalar için isteğe bağlı olarak `?lang=<code>`) |
| Biçim | OpenAPI **3.1** |
| Erişim | Kimliği doğrulanmış her çağıran: tarayıcı oturumu, API anahtarı veya OAuth erişim token'ı. Anonim istekler `401` yanıtı alır. |
| Kapsam | Yalnızca `/api/v1` altındaki HTTP API. `/account` ve `/culture` altındaki tarayıcı formu uç noktaları, `/mcp` MCP uç noktası ve `/connect` altındaki OAuth uç noktaları bunun parçası değildir. |

<span class="ci-ui" data-key="NavDevelopers">Geliştiriciler</span> sayfasındaki <span class="ci-ui">OpenAPI (JSON)</span> düğmesi, belgeyi tarayıcıda açar. Bir istemci
üreticisi için belgeyi indirin:

```bash
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" -o contextindex-openapi.json http://127.0.0.1:5184/openapi/v1.json
```

Belge üç güvenlik şeması tanımlar ve her işlem kabul ettiği şemaları listeler:

| Şema | Tür | Kabul edenler |
|---|---|---|
| `ApiKey` | `X-Api-Key` üst bilgisi | Bilgi ve graf gezgini uç noktaları; `write` veya `admin` kapsamlı bir anahtarla proje yönetimi ve sistem yönetimi uç noktaları |
| `Bearer` | `Authorization: Bearer cix_…` (OAuth erişim token'ları aynı üst bilgiyi kullanır) | Bilgi ve graf gezgini uç noktaları; `write` veya `admin` kapsamlı bir anahtarla proje yönetimi ve sistem yönetimi uç noktaları |
| `Cookie` | `ContextIndex.Auth` tarayıcı oturumu çerezi | Korunan her uç nokta; etkileşimli oturum gerektiren uç noktaların tek şeması |

`GET /api/v1/health` için güvenlik gereksinimi yoktur. Her işlem ayrıca `x-contextindex-access` ve `x-contextindex-rate-limit`
uzantılarında kimlerin çağrı yapabileceğini ve hız sınırını belirtir (bkz. [OpenAPI belgesinde erişim](./http-api/reference#openapi-extensions)).

## Uç nokta grupları {#endpoint-groups}

Gruplar, başvurunun etiketleridir. "Okuma", projeye okuma erişimi olan, kimliği doğrulanmış herhangi bir çağıran (tarayıcı oturumu, API
anahtarı veya OAuth token'ı); "Oturum" ise oturum açılmış bir tarayıcı oturumu veya `write` kapsamlı bir API anahtarı anlamına gelir. Rollere göre ayrıntılar: [Kimlik doğrulama](./authentication.md#who-may-call-what).

| Grup (etiket) | Yollar | Erişim | Kullanım amacı |
|---|---|---|---|
| [Sistem](./http-api/reference/system) | `GET /api/v1/health` | Anonim | Canlılık denetimi: `{"status": "ok", "product": "ContextIndex", "version": "…"}` |
| [Bilgi](./http-api/reference/knowledge) | `/api/v1/search`, `/documents/{id}`, `/projects`, `/projects/{projectId}`, `/projects/{projectId}/document`, `/projects/{projectId}/documents`, `/projects/{projectId}/hierarchy`, `/entities`, `/entities/details`, `/tables/{name}`, `/graph/trace`, `/graph/impact`, `/graph/mermaid`, `/indexing/status` | Okuma | Arama, belge okuma, varlık bulma, tablo ayrıntıları, bağımlılık izleri, etki analizi, Mermaid diyagramları, proje istatistikleri ve dizinleme durumu |
| [Graf gezgini](./http-api/reference/graph-explorer) | `/api/v1/graph/explorer/files`, `/architecture`, `/knowledge`, `/cross-project`, `/{view}/mermaid` | Okuma | [Graf gezgininin](../user-guide/graph-explorer.mdx) sınırlandırılmış grafları |
| [Proje yönetimi](./http-api/reference/project-management) | `/api/v1/manage/projects…` | Oturum | Proje oluşturma, değiştirme ve silme, dizinleme çalışmalarını kuyruğa alma, klasörlerin Git durumu |
| [Dizinleme](./http-api/reference/indexing) | `/api/v1/manage/runs…` | Oturum | Son çalışmalar, bir çalışmayı iptal etme, dizinleme tanılaması |
| [Proje veritabanları](./http-api/reference/project-databases) | `/api/v1/manage/projects/{projectId}/storage…`, `/api/v1/admin/storage…` | Oturum | Bir projenin veritabanı: durum, bağlantı denetimi, başka bir veritabanına taşıma |
| [API anahtarları](./http-api/reference/api-keys) | `/api/v1/account/api-keys` | Oturum | Kendi API anahtarlarınızı oluşturma, listeleme ve iptal etme |
| [Raporlar](./http-api/reference/reports) | `/api/v1/reports/statistics`, `/summary.html`, `/summary.pdf` | Oturum | İstatistikler ve özet raporu |
| [Sohbet](./http-api/reference/chat) | `/api/v1/chat…` | Oturum | Yapay zekâ sohbeti konuşmaları (yanıtlar `text/event-stream` olarak akış hâlinde iletilir), bellek, kendi sohbet kullanımınız |
| [İzleme](./http-api/reference/monitoring) | `/api/v1/monitoring…` | Oturum | Uyarılar, dizinleme analizi, bilgi kalitesi, çalışma günlükleri |
| [Bildirimlerim](./http-api/reference/my-notifications) | `/api/v1/account/notifications…` | Oturum | Kendi bildirim tercihleriniz, Telegram ve kişisel webhook |
| [Yönetim](./http-api/reference/administration) | `/api/v1/admin/settings`, `/users`, `/permissions`, `/audit`, `/source-policy`, `/models`, `/embedding-profiles`, `/project-embeddings`, `/plugins`, `/updates`, `/usage-statistics`, `/oauth-clients` | Yönetici oturumu | Sistem ayarları, kullanıcılar ve izinler, denetim günlüğü, embedding modelleri, eklentiler, güncellemeler, kullanım istatistikleri, OAuth istemcileri |
| [Sohbet yönetimi](./http-api/reference/chat-administration) | `/api/v1/admin/chat…` | Yönetici oturumu | Sohbet modelleri, indirmeler, çalışma zamanı, ayarlar, analiz |
| [İzleme yönetimi](./http-api/reference/monitoring-administration) | `/api/v1/admin/monitoring…` | Yönetici oturumu | Pano, kaynaklar, istek ve MCP analizi, arama kalitesi, tanılama paketi, saklama |
| [Bildirim yönetimi](./http-api/reference/notification-administration) | `/api/v1/admin/notifications…` | Yönetici oturumu | Kanallar, webhook'lar, teslimler |
| [Veritabanı bağlayıcıları](./http-api/reference/database-connectors) | `/api/v1/admin/database-connectors…` | Yönetici oturumu | Proje veritabanları için PostgreSQL bağlantısı |
| [Yönetim veritabanı](./http-api/reference/management-database) | `/api/v1/admin/database…` | Yönetici oturumu | Kullanıcıların, ayarların ve projelerin veritabanı |
| [Eklentiler](./http-api/reference/plugins) | `/api/v1/ui-contributions…` | Okuma, Oturum | Eklentilerin sayfaları, bölümleri, kartları, üst çubuk öğeleri, ayarları ve temaları: içerik, düğmeler ve ayarlar |

OAuth 2.1 uç noktaları (`/.well-known/…`, `/connect/authorize`, `/connect/token`, `/connect/revoke`, `/connect/register`), MCP
istemcilerine hizmet verir; [HTTP üzerinden uzak MCP](../mcp/remote-mcp.md) sayfasında açıklanmıştır.

## Kurallar {#conventions}

- **JSON.** İstekler ve yanıtlar, `camelCase` adlandırması kullanan JSON biçimindedir; enum değerleri dizelerdir (`"Queued"`, `"keyword"`); değeri
  `null` olan özellikler yanıtlara dahil edilmez. Gövdeleri `Content-Type: application/json` ile gönderin (aksi hâlde `415`).
- **Diğer biçimler:** `/api/v1/graph/mermaid` ve `/graph/explorer/{view}/mermaid`, `text/plain`; `/reports/summary.html`, HTML;
  `/reports/summary.pdf`, PDF; `*.csv` uç noktaları, CSV ve sohbet yanıtı, `text/event-stream` döndürür.
- **Hatalar**, her ortamda RFC 9457 sorun ayrıntılarıdır (`application/problem+json`): bkz. [Hatalar](./errors.md).
- **Önbelleğe alma yoktur.** `/api`, `/mcp` ve `/connect` yanıtları `Cache-Control: no-store` üst bilgisini taşır.
- **Proje bazında yetkilendirme.** Her proje için ayrı yetkilendirme yapılır ve her proje kendi veritabanından okunur. Okuyamadığınız bir proje,
  mevcut olmayan bir proje gibi davranır (`404`); birden fazla projede yapılan arama yalnızca okunabilir projelerin sonuçlarını döndürür.
- **Uzun işlemler** (dizinleme, veritabanı taşıma, model indirme) bir arka plan işi başlatır ve `202 Accepted` yanıtını döndürür; işi,
  durum uç noktası üzerinden takip edin.
- **Tekrarlanan parametreler.** `project` ve `kind` gibi parametreler tekrarlanabilir (`project=shop&project=erp`); her biri için en fazla 50 değer kullanılabilir.

### Sayfalama {#pagination}

Üç sayfalama biçimi kullanılır. Tümü doğrulanır: minimumun altındaki değerler `400` yanıtına yol açar, belgelenmiş maksimumun üzerindeki değerler
bu maksimuma **düşürülür** (hata oluşmaz).

| Biçim | Parametreler | Kullanan uç noktalar | Yanıt |
|---|---|---|---|
| Sayfalar | `page` (1'den başlar) ve `pageSize` | `/search` (sayfa başına 10, en fazla `SearchMaxPageSize` sistem ayarının değeri, varsayılan 50), `/entities` (25, en fazla 100) | `page`, `pageSize`, `totalResults`, `hasMore` (arama); `items`, `hasMore` (varlıklar) |
| Ofset | `offset` (0'dan başlar) ve `limit` | `/projects/{projectId}/documents` (100, en fazla 500), `/manage/runs/diagnostics` (100), izleme çalışma listeleri ve günlükleri | Öğeler; uç noktada mevcutsa `total` ile birlikte |
| Satırlar | `startLine`, `endLine`, `maxLines` | `/documents/{id}` ve `/projects/{projectId}/document` (400 satır, en fazla 2.000) | `startLine`, `endLine`, `totalLines`, `truncated`, `nextStartLine` |

Tüm varsayılanlar ve maksimumlar: [Sürümleme ve sınırlar](./versioning.md#page-sizes).

## Örnekler {#examples}

Örneklerde, `CONTEXTINDEX_KEY` ortam değişkeninde bir API anahtarı ve `http://127.0.0.1:5184` adresinde yerel bir kurulum kullanılır.
Anahtarı web arayüzündeki <span class="ci-ui" data-key="NavApiAccess">API Erişimi</span> altında oluşturun (bkz. [API Erişimi](../user-guide/api-access.mdx)); gizli değer
bir kez gösterilir.

### Arama {#example-search}

```bash
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" \
  "http://127.0.0.1:5184/api/v1/search?q=orders%20cancelled&project=shop-docs&pageSize=5"
```

```powershell
$headers = @{ "X-Api-Key" = $env:CONTEXTINDEX_KEY }
$r = Invoke-RestMethod -Headers $headers "http://127.0.0.1:5184/api/v1/search?q=orders%20cancelled&project=shop-docs&pageSize=5"
$r.results | Select-Object citation, excerpt
```

Yanıt (kısaltılmış):

```json
{
  "query": "orders cancelled", "modeRequested": "hybrid", "modeUsed": "keyword", "page": 1, "pageSize": 5,
  "totalResults": 2, "hasMore": false, "projectsSearched": ["shop-docs"],
  "results": [
    { "documentId": 1099511627777, "projectId": "shop-docs", "projectName": "Shop documentation", "storage": "sqlite",
      "source": "docs", "path": "orders.md", "title": "Orders", "kind": "markdown", "headingPath": "Orders > Cancellation",
      "startLine": 5, "endLine": 7, "excerpt": "An order can be cancelled until it is shipped.", "score": 0.6811,
      "matchedBy": "keyword", "citation": "shop-docs/docs/orders.md:5-7", "alsoFoundIn": [] }
  ],
  "relatedEntities": [ { "key": "table:sales.orders", "kind": "table", "name": "orders", "projectId": "shop-docs" } ],
  "warnings": [], "projects": [ { "id": "shop-docs", "name": "Shop documentation", "storage": "sqlite", "status": "searched" } ],
  "failedProjects": [], "partial": false
}
```

- `mode` değeri `hybrid` (varsayılan), `keyword` veya `semantic` olabilir. `modeUsed`, gerçekte ne kullanıldığını belirtir: embedding modeli yoksa hibrit
  arama, anahtar kelime aramasına döner.
- `project` parametresi olmadan, okunabilir tüm projelerde, her birinin kendi veritabanında arama yapılır. Bir projenin veritabanı okunamıyorsa
  arama yine de yanıt verir: bu proje `failedProjects` alanında listelenir, `projects` alanındaki girdisinde `"status": "failed"` bulunur ve `partial` değeri
  `true` olur.
- Diğer filtreler: `kind` (belge türleri, tekrarlanabilir), `branch`, `pathPrefix`, `approvedOnly`, `committedOnly`, `includeLinked`,
  `collapseDuplicates`.
- Projeler için bir arama yeniden sıralayıcısı seçiliyken `reranking`, öndeki sonuçları yeniden sıralayıp sıralamadığını belirtir (`status`
  `applied`, `fallback` veya `skipped`; `reranker`, `name`, `candidates`, `durationMs` ve `reason` ile); yeniden sıralanan sonuçlar
  `reranked` ve `rerankScore` taşır. Bkz. [Yeniden sıralama](./user-guide/search#reranking).

### Bir belgeyi okuma {#example-document}

Kimliğe göre (bir arama sonucundan) veya proje ve yola göre:

```bash
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" "http://127.0.0.1:5184/api/v1/documents/1099511627777?startLine=1&maxLines=200"
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" "http://127.0.0.1:5184/api/v1/projects/shop-docs/document?path=docs/orders.md"
```

`path` değeri, `<source folder name>/<relative path>` veya yalnızca göreli yoldur. Yanıt, `document` (meta veriler), `content` ve
sayfalama alanlarını içerir; `truncated` değeri `true` olduğunda, sonraki bölümü `startLine=<nextStartLine>` ile isteyin. `outline=true`, belgenin
ana hatlarını döndürür.

### Etki analizi {#example-impact}

```bash
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" "http://127.0.0.1:5184/api/v1/graph/impact?key=table:sales.orders&diagram=true"
```

```powershell
Invoke-RestMethod -Headers $headers "http://127.0.0.1:5184/api/v1/graph/impact?key=table:sales.orders&depth=3"
```

`key` değeri, bir varlık anahtarı (`table:sales.orders`) veya bir addır; anahtarları `GET /api/v1/entities?name=orders` ile bulun. Birden fazla
varlıkla eşleşen bir ad, aralarından seçim yapılabilecek `candidates` alanıyla birlikte `409` yanıtına yol açar (bkz. [Hatalar](./errors.md#ambiguous-entity)). Varsayılan olarak doğrulanmış ve belgelenmiş
ilişkiler kullanılır; `minimumCertainty=inferred` (veya `includeInferred=true`), çıkarımsal ilişkileri ekler. `diagram=true`, bir Mermaid
diyagramı ekler.

### Dizinlemeyi tetikleme {#example-indexing}

Bir dizinleme çalışmasını kuyruğa almak bir **proje yönetimi** işlemidir: proje için yönetme izni gerektirir; bunun için oturum açılmış bir tarayıcı oturumu
ve CSRF üst bilgisi ya da `write` kapsamlı bir API anahtarı kullanılır (salt okunur bir anahtar `403` yanıtı alır). Gözetimsiz dizinleme için böyle bir anahtarı, projenin dizinleme zamanlamasını veya komut satırını
kullanın ([contextindex index](../cli/index-command.md)).

Bir betik, tarayıcı gibi oturum açabilir (yerel bir hesapla; tek oturum açma ile mümkün değildir):

```powershell
$base = "http://127.0.0.1:5184"
$login = Invoke-WebRequest "$base/account/login" -SessionVariable session
$token = ($login.InputFields | Where-Object name -eq "__RequestVerificationToken").value
Invoke-WebRequest "$base/account/login" -WebSession $session -Method Post -Body @{
  "__RequestVerificationToken" = $token; userName = "admin"; password = $env:CONTEXTINDEX_PASSWORD } | Out-Null

$run = Invoke-RestMethod "$base/api/v1/manage/projects/shop-docs/index" -WebSession $session -Method Post `
  -Headers @{ "X-Requested-With" = "ContextIndex" } -ContentType "application/json" -Body '{"fullRebuild": false}'
$run.status   # Queued
```

Yanıt, çalışma bilgileriyle (`id`, `status` değeri `Queued`, `trigger` değeri `Api`) birlikte `202 Accepted` olur. `{"fullRebuild": true}`, tüm
dizini yeniden oluşturur. Çalışmayı `GET /api/v1/indexing/status?projectId=shop-docs` (API anahtarıyla da kullanılabilir) veya
`GET /api/v1/manage/runs?projectId=shop-docs` ile takip edin.

Yanıtın `Location` üst bilgisi, `GET /api/v1/monitoring/indexing/runs/{runId}` adresini gösterir: tarayıcı oturumuyla veya `write` kapsamlı bir anahtarla çalışmanın durumu, süreleri ve canlı
ilerlemesi (*Başarısız dosyaları yeniden dene* gibi). Oluşturulan bir proje (`POST /api/v1/manage/projects`), `Location` olarak
`GET /api/v1/manage/projects/{id}`; bir başvuru sorgusu, `GET /api/v1/admin/monitoring/reference-queries/{id}` ve bir sistem
webhook'u, `GET /api/v1/admin/notifications/webhooks/{id}` adresini döndürür; bunların tümü yanıt verir.

### C# {#example-csharp}

```csharp
using var http = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:5184") };
http.DefaultRequestHeaders.Add("X-Api-Key", Environment.GetEnvironmentVariable("CONTEXTINDEX_KEY"));
var search = await http.GetFromJsonAsync<JsonElement>("/api/v1/search?q=Orders&mode=hybrid&pageSize=5");
foreach (var hit in search.GetProperty("results").EnumerateArray())
    Console.WriteLine($"{hit.GetProperty("citation")}  {hit.GetProperty("excerpt")}");
```

## İlgili sayfalar {#related-pages}

- [Kimlik doğrulama](./authentication.md), [Hatalar](./errors.md), [Sürümleme ve sınırlar](./versioning.md).
- [API Erişimi](../user-guide/api-access.mdx): web arayüzünde API anahtarı oluşturma.
- [MCP](../mcp/index.md): Model Context Protocol aracılığıyla kodlama ajanları için aynı bilgi.
- [CLI başvurusu](../cli/index.md): komut satırından dizinleme ve arama.

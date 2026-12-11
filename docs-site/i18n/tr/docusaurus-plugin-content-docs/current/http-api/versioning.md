---
title: Sürümleme ve sınırlar
description: API sürümü ve uyumluluk kuralları, hız sınırları ve yapılandırmaları, sayfa boyutları, istek boyutu sınırları ve uzun süren işlemler.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

## Sürümler {#versions}

API sürümü yolun bir parçasıdır: **`/api/v1`**. Bu, tek sürümdür; OpenAPI belgesi `/openapi/v1.json` yolundadır.

API, ürünle birlikte sürümlenir. ContextIndex, [Anlamsal Sürümleme](https://semver.org) kurallarını izler: tek bir sürüm tüm ürünü tanımlar;
bir derlemenin web arayüzü, HTTP API, her iki MCP taşıma yöntemi, CLI ve kapsayıcı görüntüsü aynı sürümü taşır.
`GET /api/v1/health` (anonim), sunucunun hangi sürümü çalıştırdığını bildirir:

```json
{ "status": "ok", "product": "ContextIndex", "version": "0.9.0-beta.1" }
```

| Sürüm | API'de neleri değiştirebilir |
|---|---|
| **MAJOR** (`2.0.0`) | HTTP API, MCP araçları, yapılandırma veya eklenti API'sinde uyumsuz değişiklikler |
| **MINOR** (`1.3.0`) | Yeni özellikler: yeni uç noktalar, yeni isteğe bağlı parametreler, yeni yanıt özellikleri |
| **PATCH** (`1.2.4`) | Yalnızca düzeltmeler |

:::warning[Herkese açık beta: 0.x sürümleri]

Ana sürüm `0` olduğu sürece (`0.9.0`, `0.10.0`, …) ContextIndex herkese açık beta aşamasındadır: MINOR sürümlerde hâlâ uyumsuz değişiklikler
yapılabilir. Bunlar CHANGELOG içinde (uygulamada: <span class="ci-ui" data-key="ChatOriginReleaseNotes">Sürüm notları</span>) belirtilir. Yukarıdaki kurallar
`1.0.0` sürümünden itibaren geçerlidir.

:::

ContextIndex, kullanımdan kaldırma (deprecation) veya kullanım sonu (sunset) üst bilgileri göndermez. Uyumluluğu korumak için:

- yükseltmeden önce sürüm notlarını okuyun ve `/api/v1/health` ile sürümü kontrol edin;
- istemcileri, çalıştırdığınız sürümün `/openapi/v1.json` belgesinden üretin (bu belge, ilgili sürümün kodundan üretilir);
- istemcinizin tanımadığı yanıt özelliklerini yok sayın: MINOR sürümlerde yeni özellikler eklenebilir ve değeri
  `null` olan özellikler yanıtlara dahil edilmez.

## Hız sınırları {#rate-limits}

Hız sınırları, sunucuyu denetimden çıkan betiklerden ve parola ile token tahmin girişimlerinden korur. Reddedilen bir isteğe, `Retry-After`
(saniye) üst bilgisiyle birlikte `429` yanıtı ve API, MCP ve OAuth çağrılarını yapanlar için bir [sorun yanıtı](./errors.md#too-many-requests) verilir.

| Politika | Uygulandığı yerler | Bölümlendirme | Varsayılan | Yapılandırma (`ContextIndex:RateLimiting:…`) |
|---|---|---|---|---|
| API | `/health` ve eklenti yönetimi dışındaki tüm `/api/v1` uç noktaları; MCP uç noktası `/mcp` | API anahtarı, yoksa kullanıcı, o da yoksa istemci adresi | Token kovası: **240** istek alır (`ApiBurst`, varsayılan olarak tam bir dakikalık kapasite); her dakika **240** token ile doldurulur (`ApiRequestsPerMinute`), ancak kova boyutu aşılmaz; en fazla **20** ek istek kuyrukta bekler (`ApiQueueLimit`) | `ApiRequestsPerMinute` (varsayılan: değeri `240` olan `ContextIndex:RemoteMcp:RequestsPerMinute`), `ApiBurst` (varsayılan: `ApiRequestsPerMinute` ile aynı; açıkça belirtilen değer önceliklidir), `ApiQueueLimit` (`20`) |
| Eklenti yönetimi | `/api/v1/admin/plugins…` | API anahtarı, yoksa kullanıcı, o da yoksa istemci adresi | Dakikada **30** istek (sabit pencere, kuyruk yok) | `PluginAdminRequestsPerMinute` |
| Oturum açma | Oturum açma formu, ilk çalıştırma kurulumu, dinamik istemci kaydı (`/connect/register`) | İstemci adresi | **5 dakikada** **10** deneme (sabit pencere) | `AuthPermitLimit`, `AuthWindow` (`00:05:00`) |
| OAuth | `/connect/authorize`, `/connect/token`, `/connect/revoke` | İstemci adresi | Dakikada **60** istek (sabit pencere) | – (sabit) |

- **Bölümlendirme.** Her API anahtarının, sahibinin diğer anahtarlarından ve tarayıcı oturumundan bağımsız kendi kotası vardır.
  Anahtarsız istekler kullanıcı başına; anonim istekler istemci adresi başına sayılır. Ters proxy arkasındaki Merkezi modda istemci adresi,
  yalnızca güvenilen proxy'ler için (`ContextIndex:TrustedProxies`, `ContextIndex:TrustedNetworks`) `X-Forwarded-For` üst bilgisinden alınır.
- **Bir dakikalık kotanın tamamı tek seferde.** Varsayılan olarak, çağrıyı yapan taraf bir dakikaya ait 240 isteğin tamamını beklemeden gönderebilir. Önceki sürümlerde kova
  dakikalık sınırın yarısına ayarlandığından, 120 istekten sonra istekler reddedilirdi; kısa süreli istek yoğunluğunun
  dakikalık sınırdan daha düşük olmasını istiyorsanız `ApiBurst` değerini açıkça ayarlayın.
- **Kuyruktaki istekler bekler.** Kova boş olduğunda, aynı çağırana ait en fazla `ApiQueueLimit` sayıda istek bir sonraki
  doluma kadar bekler (önce en eski istek); bu bekleme bir dakika kadar sürebilir. Kısa zaman aşımı süreleri kullanan istemciler bunları `429` olarak değil, zaman aşımı olarak görür.
- **Sınır uygulanmayanlar:** `GET /api/v1/health`, `/openapi/v1.json`, `/api/docs` ve web arayüzünün sayfaları. Web arayüzündeki aramalar, etki analizleri
  ve raporlar tarayıcı bağlantısı içinde çalışır ve kendi sınırlarına sahiptir: kullanıcı başına aynı anda en fazla 4 işlem
  (`InteractiveConcurrency`); daha fazlası kuyruğa alınır ve kuyruk kapasitesi de aşıldığında arayüzde
  <span class="ci-msg">Hesabınız için çok fazla işlem çalışıyor. Lütfen bekleyin ve tekrar deneyin.</span> mesajı gösterilir.
- Bu ayarlardaki **değişiklikler** yeniden başlatmadan sonra geçerli olur.
- Reddedilen istekler, istek analizinde (`rateLimited`) sayılır; bkz. [API analizi](../user-guide/api-analytics.mdx).

:::tip[Tek bir betikten çok sayıda istek]

Her betiğe veya CI işine ayrı bir API anahtarı verin: böylece her birinin kendi kotası olur ve analizlerde hangi anahtarın kullanıldığı görülür. `Retry-After` değerini okuyun ve
belirtilen süre kadar bekleyin; hemen yeniden denemeyin. Tek bir iş gerçekten daha fazlasına ihtiyaç duyuyorsa `ApiRequestsPerMinute` değerini artırın; ayrıca ayarlamadığınız sürece `ApiBurst` değeri de buna göre değişir.

:::

Örnek yapılandırma (web sunucusunun ortam değişkenleri):

```bash
ContextIndex__RateLimiting__ApiRequestsPerMinute=600
ContextIndex__RateLimiting__ApiBurst=300      # optional: by default the bucket holds 600, a whole minute
ContextIndex__RateLimiting__ApiQueueLimit=50
```

Tüm yapılandırma anahtarları: [Yapılandırma başvurusu](../administration/configuration-reference.mdx).

## Sayfa boyutları {#page-sizes}

Minimumun altındaki değerler `400` yanıtına neden olur; maksimumun üzerindeki değerler hata verilmeden maksimuma düşürülür.

| Uç nokta | Parametreler | Varsayılan | Maksimum |
|---|---|---|---|
| `GET /api/v1/search` | `page` (1'den başlayarak), `pageSize` | Sayfa başına 10 (sistem ayarı `SearchDefaultPageSize`) | 50 (sistem ayarı `SearchMaxPageSize`) |
| `GET /api/v1/entities` | `page`, `pageSize` | 25 | 100 |
| `GET /api/v1/documents/{id}`, `GET /api/v1/projects/{projectId}/document` | `startLine`, `endLine`, `maxLines` | 400 satır | 2.000 satır |
| `GET /api/v1/projects/{projectId}/documents` | `offset`, `limit` | 100 | 500 |
| `GET /api/v1/projects/{projectId}/hierarchy` | `maxDepth`, `maxNodes` | 6 düzey, 500 bölüm | – |
| `GET /api/v1/entities/details` | `limit` (yön başına ilişki) | 50 | – |
| `GET /api/v1/graph/trace`, `/graph/impact`, `/graph/mermaid` | `depth`, `maxNodes` | 3 düzey (`GraphDefaultDepth`), 100 düğüm (`GraphDefaultNodeLimit`) | 8 düzey (`GraphMaxDepth`), 1.000 düğüm (`GraphMaxNodeLimit`) |
| `GET /api/v1/graph/explorer/…` | `maxNodes`, `maxEdges`, `depth`, `expand` | 1–2 düzey; düğüm başına dört kenar | sistem ayarlarındaki graf sınırları; en fazla 40 `expand` değeri |
| `GET /api/v1/indexing/status` | – | en son 20 çalışma | – |
| `GET /api/v1/manage/runs` | `limit` | 50 | – |
| `GET /api/v1/manage/runs/diagnostics` | `offset`, `limit` | 100 | – |
| `GET /api/v1/monitoring/indexing/runs` | `offset`, `limit` | 50 | – |
| `GET /api/v1/monitoring/indexing/runs/{runId}/log` | `offset`, `limit` | 200 | – |
| `GET /api/v1/monitoring/notifications` | `limit` | 100 | – |
| `GET /api/v1/admin/audit` | `limit` | 200 | 2.000 |
| `GET /api/v1/admin/notifications/deliveries` | `limit`, `before` | 100 | – |
| `GET /api/v1/admin/storage/jobs` | `limit` | 50 | – |
| `GET /api/v1/admin/monitoring/resources/live` | `seconds` | 300 | 900 |
| `GET /api/v1/reports/statistics` ve raporlar | `days` | 30 | 3.660 |

Sistem ayarları [Ayarlar](../administration/settings.mdx) altında değiştirilir. Her uç noktanın parametreleri, varsayılan değerleri ve
sınırları da `/api/docs` sayfasında listelenir.

## İstek boyutu sınırları {#request-size-limits}

| Öğe | Sınır |
|---|---|
| Tekrarlanan sorgu parametreleri (`project`, `kind`, `relationKind`, …) | Parametre başına 50 değer |
| Arama metni `q` | 1.000 karakter |
| Eklenti yönetiminin JSON gövdeleri | 16.384 bayt (16 KB) |
| Eklenti lisans dosyaları | 64 KB |
| Eklenti paketleri (`.cipkg`) | `ContextIndex:Plugins:MaxPackageSizeMegabytes`, varsayılan 64 MB (1–512) |
| Sohbet belleği notları | 20.000 karakter |
| Diğer tüm istek gövdeleri | Web sunucusunun varsayılan sınırı (30.000.000 bayt, yaklaşık 28,6 MB) |

Daha büyük isteklere `413` yanıtı verilir; bkz. [Hatalar](./errors.md#too-large).

## Uzun süren işlemler ve zaman aşımları {#long-running-operations}

API, kendine ait bir istek zaman aşımı belirlemez. Uzun süren işlemler isteği açık tutmaz: bir arka plan işi başlatır ve
iş bilgileriyle birlikte `202 Accepted` yanıtı verir; ardından işi düzenli aralıklarla sorgularsınız.

| İşlem | Başlatma | Takip |
|---|---|---|
| Dizinleme çalışması | `POST /api/v1/manage/projects/{id}/index` | `GET /api/v1/indexing/status?projectId=…`, `GET /api/v1/manage/runs` |
| Projeyi başka bir veritabanına taşıma | `POST /api/v1/manage/projects/{projectId}/storage/change` | `GET /api/v1/admin/storage/jobs/{id}` (`Location` üst bilgisi) |
| Embedding modeli indirme | `POST /api/v1/admin/models/{id}/download` | `GET /api/v1/admin/models` |
| Sohbet modeli indirme | `POST /api/v1/admin/chat/downloads` | `GET /api/v1/admin/chat/downloads` |
| Güncelleme indirme | `POST /api/v1/admin/updates/download` | `GET /api/v1/admin/updates/download` |

Sohbet yanıtı, açık istek üzerinden akış hâlinde iletilir (`text/event-stream`); bağlantının kapatılması üretimi durdurur ve kısmi
yanıtı durdurulmuş olarak kaydeder. Graf sorguları zamanla değil, yukarıdaki düğüm, kenar ve derinlik sınırlarıyla sınırlanır; bir sınıra ulaşan sonuç,
bunu tamlık bilgilerinde belirtir (`truncated`, `depthLimitReached`).

## İlgili sayfalar {#related-pages}

- [HTTP API](./index.md), [Kimlik doğrulama](./authentication.md), [Hatalar](./errors.md).
- [Yapılandırma başvurusu](../administration/configuration-reference.mdx) ve [Ayarlar](../administration/settings.mdx).
- [API analizi](../user-guide/api-analytics.mdx): istekler, başarısızlıklar ve hız sınırına takılan çağrılar.

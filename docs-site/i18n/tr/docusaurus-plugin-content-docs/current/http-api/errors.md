---
title: Hatalar
description: Tüm HTTP API hatalarının sorun ayrıntıları (problem details) biçimi (RFC 9457), sorun kodları, doğrulama hataları, hız sınırlaması, boyut sınırları ve her birinin nedeni ile çözümü.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

`/api/...` kapsamındaki her hata, Development dahil tüm ortamlarda `application/problem+json` içerik türüne sahip bir **sorun ayrıntıları** (problem details) nesnesidir (RFC 9457, eski adıyla RFC 7807). Yanıtlar hiçbir zaman yığın izleri, SQL, sunucunun dosya sistemine
ait iç ayrıntılar, istek üst bilgileri veya çerezler içermez: beklenmeyen hatalar sunucuda günlüğe kaydedilir ve genel bir mesajla yanıtlanır.

## Biçim {#the-format}

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Not found",
  "status": 404,
  "detail": "The document was not found or you do not have access to it.",
  "traceId": "00-af04fd4b3ac6e222689bbb080e2995f4-f07eb072d99f86e4-02"
}
```

| Üye | Anlamı |
|---|---|
| `type` | RFC 9110 içindeki HTTP durumuna bir bağlantı (`429` için: RFC 6585, `https://tools.ietf.org/html/rfc6585#section-4`; böyle bir bağlantısı olmayan durumlar için `about:blank`). ContextIndex sorununu değil, durumu açıklar. |
| `title` | Sorun türünün kısa ve sabit bir özeti; örneğin `Invalid request`, `Forbidden`, `Conflict`; aksi hâlde durumun açıklama ifadesi. |
| `status` | Tekrarlanan HTTP durum kodu. |
| `detail` | Tam olarak neyin yanlış gittiğini İngilizce olarak açıklar. Kullanıcıya gösterin. Kendine özgü mesajı olmayan bir soruna, durumuna uygun bir cümle atanır; örneğin <span class="ci-msg">The request conflicts with the current state of the resource.</span> |
| `traceId` | İsteğin W3C iz kimliği. Bir sorunu bildirirken bu kimliği belirtin: isteğin sunucu günlüğündeki kaydı aynı kimliği taşır. |
| `errors` | Yalnızca doğrulama sorunlarında: hatalı her alan için bir kayıt içeren bir nesne; her kayıt bir mesaj listesidir. |
| `code` | Yalnızca istemcinin kod içinde işlemesi gereken sorunlarda: sabit bir tanımlayıcı; bkz. [Sorun kodları](#problem-codes). |
| Diğer üyeler | Bazı sorunlar ek veri içerir: `candidates`, `reasons`, `role`, `fix`, `fallbackProvider`, `projectId`, `releasesUrl`. |

Sunucunun yazdığı her sorun `type`, `title`, `status` ve `detail` üyelerinin yanı sıra `traceId` içerir: sunucu, sorun gönderilmeden önce
eksik üyeleri tamamlar. İstemcileri `status` ve varsa `code` değerlerini temel alarak yazın. `title` ve `detail` insanlar içindir: `detail` sürümler arasında değişebilir.

:::note[İngilizce mesajlar]

API ve MCP hata mesajları, arayüz dili ve `Accept-Language` değeri ne olursa olsun İngilizcedir. Web arayüzü aynı servis
mesajlarını çevrilmiş olarak gösterir.

:::

## Doğrulama hataları (400) {#validation-errors}

Parametreler uç nokta çalışmadan önce doğrulanır. Bir doğrulama sorunu, hatalı tüm alanları `errors` içinde belirtir ve `detail`,
ilk hatayı `field: message` biçiminde tekrarlar:

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Invalid request", "status": 400,
  "detail": "mode: 'fuzzy' is not allowed. Allowed values: hybrid, keyword, semantic.",
  "errors": { "mode": ["'fuzzy' is not allowed. Allowed values: hybrid, keyword, semantic."] },
  "traceId": "00-…"
}
```

| Mesaj (`errors` içinde) | Neden | Çözüm |
|---|---|---|
| Parametrenin kendi mesajı; örneğin <span class="ci-msg">The search text is required.</span> (`q`); aksi hâlde <span class="ci-msg">This parameter is required.</span> | Zorunlu bir parametre eksik veya boş (`q`, `key`, `path`, `repository`, …) | Parametreyi gönderin. |
| <span class="ci-msg">'\{value}' is not allowed. Allowed values: \{list}.</span> | Büyük/küçük harf ayrımı yapılmadan karşılaştırılan, kapalı bir kümenin dışındaki bir değer (`mode`, `direction`, `minimumCertainty`, `storage`, `format`, `range`, `groupBy`, …) | Listelenen değerlerden birini kullanın. |
| <span class="ci-msg">Must be at least \{n}.</span> | Alt sınırın altında bir sayı (`page=0`, `offset=-1`, `pageSize=0`) | Alt sınıra eşit veya bu sınırın üzerinde bir sayı kullanın. Üst sınırın **üzerindeki** değerler hata değildir: sınıra indirilirler. |
| <span class="ci-msg">At most \{n} characters are allowed.</span> | Üst sınırdan uzun bir metin (örneğin 1.000 karakterden uzun bir `q` değeri) | Metni kısaltın. |
| <span class="ci-msg">'\{value}' is not valid here: expected \{what}.</span> | Parametrenin türünde okunamayan bir değer: `page=abc` (<span class="ci-msg">expected a whole number</span>), `sourceId=not-a-guid` (<span class="ci-msg">expected a GUID such as 3f9c2a7e-5b1d-4c8e-9a6f-2d7b8e1c4a90</span>), bir tarih (<span class="ci-msg">expected a date and time such as 2026-11-22T08:30:00Z</span>), `true`/`false` | Değeri beklenen biçimde gönderin. Kapalı kümeler için mesaj, izin verilen değerleri listeler. |

`errors` içermeyen ve başlığı `Invalid request` olan farklı bir `400` yanıtı:

| Ayrıntı | Neden | Çözüm |
|---|---|---|
| <span class="ci-msg">At most 50 values are allowed for '\{name}'.</span> | Tekrarlanan bir parametre (`project`, `kind`, `relationKind`, …) 50 kereden fazla gönderilmiş | En fazla 50 değer gönderin veya tümünü kullanmak için filtreyi kaldırın. |

### İstek gövdeleri {#request-bodies}

| Durum | Mesaj | Neden | Çözüm |
|---|---|---|---|
| 400 | <span class="ci-msg">body: The request body is not valid JSON (line 1, position 14).</span> | JSON söz dizimi hatası; konum hatayı işaret eder | JSON içeriğini düzeltin. |
| 400 | <span class="ci-msg">expiresInDays: Expected a whole number (line 1, position 32).</span> | Yanlış türde bir değer; alanın adı belirtilir (iç içe alanlar `options.temperature`, liste öğeleri `folders[0].path` biçiminde). Beklenen tür şunlardan biridir: tam sayı, sayı, true veya false, metin değeri (JSON dizesi), GUID, tarih ve saat, liste (JSON dizisi), nesne veya enum (<span class="ci-msg">one of: …</span>). | Değeri doğru JSON türüyle gönderin. |
| 400 | <span class="ci-msg">This property is required.</span> (eksik her özellik için) | Gövdenin zorunlu özellikleri eksik | Bunları ekleyin. |
| 400 | <span class="ci-msg">body: A JSON request body is required.</span> | Uç nokta bir gövde gerektiriyor ancak gövde gönderilmemiş | Bir JSON gövdesi gönderin (her şey isteğe bağlıysa `{}`). |
| 415 | <span class="ci-msg">Send the request body as JSON with the header Content-Type: application/json.</span> (başlık `Unsupported media type`) | Gövde başka bir içerik türüyle gönderilmiş | `Content-Type: application/json` üst bilgisini ayarlayın. |

### Servislerin denetlediği kurallar {#service-validation}

Birden fazla değere veya kayıtlı verilere bağlı kurallar (izin verilen köklerin dışındaki bir proje klasörü, bilinmeyen bir embedding profili,
geçersiz sistem ayarları, bir API anahtarı adı) servis tarafından denetlenir. Bunlar, başlığı `Validation failed` olan ve `errors` içindeki
kayıtların özellik adlarıyla anahtarlandığı bir `400` yanıtıdır; örneğin bir projenin klasörü için `Folders[docs].Path` veya bir sistem ayarı için `SearchDefaultPageSize`. İki değer
arasındaki bir kural, kuralı ihlal eden değer üzerinde bildirilir. Diğer doğrulama sorunlarında olduğu gibi `detail`, ilk hatayı
`field: message` biçiminde tekrarlar; `errors` tüm hataları içerir.

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Validation failed", "status": 400,
  "detail": "Folders[docs].Path: An absolute folder path is required.",
  "errors": { "Folders[docs].Path": ["An absolute folder path is required."] },
  "traceId": "00-…"
}
```

Bir sorgu parametresini adlandıran servis kuralı (örneğin <span class="ci-msg">'from' must be before 'to'.</span>), o parametre
için bir doğrulama sorunudur (başlık `Invalid request`).

## Kimlik doğrulama ve yetkilendirme {#authentication-and-authorization}

| Durum | Başlık | Ayrıntı | Neden | Çözüm |
|---|---|---|---|---|
| 401 | `Unauthorized` | <span class="ci-msg">Authentication is required: sign in to the web UI (browser session) or send an API key as 'Authorization: Bearer cix_...'.</span> | Kimlik bilgisi yok; API anahtarı bilinmiyor, süresi dolmuş veya iptal edilmiş; anahtarın sahibi devre dışı bırakılmış; ya da OAuth token'ı geçersiz | Geçerli bir anahtar gönderin; süresi dolmuşsa yeni bir anahtar oluşturun. |
| 403 | `Forbidden` | <span class="ci-msg">You are authenticated but not allowed to do this: the endpoint needs another role or project permission, an API key with the write or admin scope (beyond knowledge reads), or a browser session.</span> | Bir proje yönetimi, sohbet, izleme veya sistem yönetimi uç noktasında gerekli kapsama sahip olmayan bir API anahtarı ya da bir OAuth token'ı kullanılması veya gerekli rolün eksik olması | Gerekli [kapsama](./authentication.md#key-scopes) sahip bir anahtar veya gerekli role sahip bir tarayıcı oturumu kullanın; bkz. [Kim hangi uç noktayı çağırabilir](./authentication.md#who-may-call-what). |
| 403 | `Forbidden` | <span class="ci-msg" data-key="AdministratorRequired">Yönetici izni gereklidir.</span> | Bir sistem yönetimi uç noktasının yönetici olmayan biri tarafından çağrılması (her istekte veritabanında yeniden denetlenir) | Bir yöneticiye başvurun. |
| 403 | `Forbidden` | <span class="ci-msg" data-key="CannotManageProject">Bu projeyi yönetemezsiniz.</span> veya <span class="ci-msg">You cannot manage project '\{0}'.</span> | Yönetme izni olmadan bir projeyi değiştirme, dizinleme veya projenin dizinleme çalışmalarını iptal etme | Projede Yönetme izni isteyin. |
| 403 | `Forbidden` | <span class="ci-msg" data-key="Svc_ProjectCreateAdminOnly">Projeleri yalnızca yöneticiler oluşturabilir.</span> | Yönetici rolü olmadan proje oluşturma | Bir yöneticiye başvurun. |
| 403 | `CSRF check failed` | <span class="ci-msg">Missing X-Requested-With: ContextIndex header.</span> | Oturum çerezi içeren ancak CSRF üst bilgisi içermeyen, durumu değiştiren bir istek | `X-Requested-With: ContextIndex` üst bilgisini ekleyin; bkz. [CSRF üst bilgisi](./authentication.md#the-csrf-header). |

Diğer `403` mesajları servislerden gelir; örneğin [Kimlik doğrulama](./authentication.md#creating-a-key) sayfasındaki API anahtarı mesajları.

## Bulunamadı ve yönteme izin verilmiyor {#not-found}

| Durum | Ayrıntı | Neden | Çözüm |
|---|---|---|---|
| 404 | <span class="ci-msg">No API endpoint matches \{METHOD} \{path}. See /api/docs for the available endpoints.</span> | Yol mevcut değil (yazım hatası, eksik `/v1` veya başka bir sürüme ait uç nokta) | Yolu `/api/docs` sayfasında kontrol edin. |
| 404 | <span class="ci-msg">The resource does not exist or is not accessible.</span> ya da <span class="ci-msg" data-key="DocumentNotFound">Belge bulunamadı veya belgeye erişiminiz yok.</span>, <span class="ci-msg">Project '\{id}' was not found.</span>, <span class="ci-msg">No indexed entity matches '\{key}'.</span> gibi belirli bir mesaj | Nesne mevcut değil **veya** nesneyi okuma izniniz yok (bu iki durum kasıtlı olarak ayırt edilemez) | Kimliği veya anahtarı kontrol edin; projeye okuma erişimi isteyin. Proje başka bir veritabanına taşındığında belge kimlikleri değişir. |
| 405 | <span class="ci-msg">\{METHOD} is not supported by \{path}. Allowed: \{methods}.</span> (başlık `Method not allowed`) | Yanlış HTTP yöntemi | İzin verilen yöntemlerden birini kullanın. |
| 405 | <span class="ci-msg">\{METHOD} is not supported: this MCP endpoint uses Streamable HTTP without sessions (no Mcp-Session-Id), so there is no server-initiated stream to open and no session to terminate. Send JSON-RPC messages with POST.</span> (başlık `Method not allowed`, üst bilgi `Allow: POST`) | `GET /mcp` veya `DELETE /mcp` (bkz. [MCP](../mcp/index.md#protocol-versions)) | JSON-RPC mesajlarını `POST` yöntemiyle gönderin. |

## Çakışmalar (409) {#conflicts}

Bir `409` yanıtı, isteğin geçerli olduğunu ancak mevcut durumun buna izin vermediğini belirtir. Çoğunun başlığı `Conflict` olur ve `detail` ne yapılması
gerektiğini söyler; örneğin <span class="ci-msg" data-key="RunNotPausable">Çalışma ne sürüyor ne de kuyrukta.</span>, <span class="ci-msg" data-key="Svc_UpdateDownloadRunning">Zaten devam eden bir indirme var.</span>,
<span class="ci-msg">No download is running.</span>, <span class="ci-msg" data-key="AlertsDisabledByConfiguration">Uyarılar yapılandırma ile devre dışı bırakılmış.</span>, yanıt vermekte olan bir model,
mevcut bir bağlantı profili
(<span class="ci-msg">A postgresql connection profile already exists. Edit or replace it; a second profile is not allowed.</span>) veya
projeler tarafından hâlâ kullanılan bir sunucu. Mesajda belirtildiği gibi bekleyin veya önce durumu değiştirin.

### Birden fazla varlıkla eşleşme {#ambiguous-entity}

`title`: `Ambiguous entity`. `key` veya `focus` olarak verilen bir ad (graf izleme, etki, varlık ayrıntıları, gezgin) birden fazla varlıkla eşleşir.
Sorun, eşleşen varlıkları anahtarlarıyla birlikte `candidates` içinde taşır:

```json
{ "title": "Ambiguous entity", "status": 409, "detail": "…", "candidates": [ { "key": "table:sales.orders", "…": "…" }, { "key": "class:Shop.Orders", "…": "…" } ] }
```

İsteği, kastettiğiniz adayın tam `key` değeriyle tekrarlayın.

## Sorun kodları {#problem-codes}

İstemcinin kod içinde tepki vermesi gereken sorunlar bir `code` taşır. Tam liste şöyledir:

| Kod | Durum | Başlık | Nerede | Anlamı ve ek üyeler | Çözüm |
|---|---|---|---|---|---|
| `storage-unavailable` | 409 | `Project database unavailable` | `POST /api/v1/manage/projects` | Seçilen veritabanı (PostgreSQL), yeni projenin veritabanını oluşturup kullanıma hazırlayamıyor. Hiçbir şey oluşturulmadı. `reasons`: nedeni; `fallbackProvider`: yerine SQLite kullanılabiliyorsa `"sqlite"`. | PostgreSQL bağlantısını düzeltin ([Veritabanı bağlantıları](../administration/database-connections.mdx)) veya projeyi SQLite üzerinde oluşturmak için isteği `storage=sqlite&fallbackConfirmed=true&fallbackReason=…` ile tekrarlayın (denetim günlüğüne kaydedilir). |
| `project-database-unavailable` | 503 | `Project database unavailable` | Bir projenin veritabanına ihtiyaç duyan tüm uç noktalar | Projenin veritabanına şu anda erişilemiyor. `projectId`: proje. | Veritabanı sunucusunu ve [Veritabanı](../administration/database.mdx) altındaki proje veritabanını kontrol edin; yeniden deneyin. Birleşik arama başarısız olmaz: projeyi `failedProjects` içinde bildirir. |
| `create-database-privilege-missing` | 409 | `Database creation privilege missing` | PostgreSQL bağlantı profili kaydetme, PostgreSQL'i yeni projeler için varsayılan yapma, PostgreSQL yönetim veritabanı seçme | PostgreSQL rolü, her proje veritabanı için gereken veritabanı oluşturma yetkisine (CREATEDB) sahip değil. `role`: rol; `fix`: çalıştırılacak ifade, örneğin `ALTER ROLE "contextindex" CREATEDB;`; `reasons`: engelleyen sorunlar. Ayrıntıda <span class="ci-msg">The PostgreSQL connection was not saved.</span> veya <span class="ci-msg">PostgreSQL cannot be the default for new projects.</span> mesajından sonra <span class="ci-msg">'\{role}' cannot create databases. Each project can get its own PostgreSQL database, so this role needs CREATEDB. Grant it with: ALTER ROLE "\{role}" CREATEDB;</span> yazar | Bir veritabanı yöneticisi `fix` ifadesini çalıştırır; ardından isteği tekrarlayın. Sunucuyu hazırlamak için [pgvector kullanılamıyor](../troubleshooting/pgvector-not-available) sayfasına bakın. |
| `plugin-install-unavailable` | 409 | `Plugin installation not available` | `POST /api/v1/admin/plugins/packages` | <span class="ci-msg">Installing plugin packages is turned off on this server (ContextIndex:Plugins:PackageInstallAvailable).</span> `releasesUrl`: destek bağlantıları kapalı değilse sürüm sayfası. | Bir yönetici kurulumu kapattı; `ContextIndex:Plugins:PackageInstallAvailable = true` ile yeniden açın ([Eklentiler](../administration/plugins.mdx#installing-a-plugin)). |
| `usage-statistics-disabled` | 409 | `Usage statistics cannot be sent` | `POST /api/v1/admin/usage-statistics/send` | <span class="ci-msg">Usage statistics are turned off.</span> | Önce kullanım istatistiklerini açın veya göndermeyin. |
| `usage-statistics-no-endpoint` | 409 | `Usage statistics cannot be sent` | `POST /api/v1/admin/usage-statistics/send` | <span class="ci-msg">No usage statistics receiver is configured (ContextIndex:UsageStatistics:Endpoint).</span> | Alıcıyı yapılandırın; bkz. [Yapılandırma başvurusu](../administration/configuration-reference.mdx). |

### Sohbet akışındaki hata kodları {#chat-stream-codes}

Sohbet yanıtı (`POST /api/v1/chat/conversations/{id}/messages`), `text/event-stream` olarak akış hâlinde iletilir. Akış başlamadan **önceki** hatalar
(boş soru, bilinmeyen konuşma, devre dışı sohbet, kullanılamayan model, zaten devam eden yanıt)
normal sorun yanıtlarıdır (`400`, `404`, `409`). Yanıt **sırasındaki** hatalar, bir `code` içeren `error` olayı olarak gelir:

| Kod | Anlamı |
|---|---|
| `busy` | Çok fazla yanıt işleniyor veya bekliyor. |
| `timeout` | Yanıt çok uzun sürdü. |
| `model-unavailable` | Konuşmanın modeli kullanılamıyor. |
| `model-not-loaded` | Model yüklü değil ve otomatik yükleme kapalı. |
| `model-no-room` | Model sığmıyor: bellek bütçesi veya yüklü model sayısı sınırı. |
| `model-load-failed` | Modelin yüklenmesi başarısız oldu (nedeniyle birlikte). |
| `model-ejected` | Bir yönetici modeli bellekten kaldırdı. |
| `failed` | Diğer tüm hatalar (mesaj geneldir; ayrıntılar sunucu günlüğündedir). |

`model-not-loaded`, `model-no-room` ve `model-load-failed` için olay ayrıca `alternatives` listesini içerir: şu anda yanıt verebilen modeller. Bkz.
[Yapay zekâ sohbeti](../user-guide/ai-chat.mdx).

## Çok büyük (413) {#too-large}

| Ayrıntı | Nerede | Çözüm |
|---|---|---|
| <span class="ci-msg">The request body must not exceed 16384 bytes.</span> (başlık `Request too large`) | Eklenti yönetimi (`/api/v1/admin/plugins`, JSON gövdeleri) | Daha küçük bir gövde gönderin. |
| <span class="ci-msg">The request body must not exceed 64 KB.</span> | Eklenti lisans dosyaları (`PUT /api/v1/admin/plugins/licenses/{pluginId}`) | Karşıya yüklediğiniz dosyanın lisans dosyası olduğunu kontrol edin. |
| <span class="ci-msg">The package must not exceed \{n} MB.</span> | Eklenti paketleri (`ContextIndex:Plugins:MaxPackageSizeMegabytes`, varsayılan 64) | Daha küçük bir paket kullanın veya sınırı yükseltin. |
| <span class="ci-msg">The request body is too large.</span> (başlık `Payload too large`) | Sunucunun genel istek boyutu sınırını aşan diğer tüm uç noktalar | İstek başına daha az veri gönderin. |

Tüm sınırlar: [Sürümleme ve sınırlar](./versioning.md#request-size-limits).

## Çok fazla istek (429) {#too-many-requests}

```text
HTTP/1.1 429 Too Many Requests
Retry-After: 60
Content-Type: application/problem+json

{"type":"https://tools.ietf.org/html/rfc6585#section-4","title":"Too many requests","status":429,"detail":"Too many requests. Wait before retrying.","traceId":"00-…"}
```

Çağrıyı yapan taraf hız sınırını tüketmiştir. `Retry-After`, beklenecek saniye sayısıdır. Bu süre kadar bekleyip yeniden deneyin; bir döngü içinde yeniden denemeyin.
API, MCP ve OAuth çağrılarını yapanlar bu sorun gövdesini alır; reddedilen bir oturum açma formu hata sayfasını gösterir. Sınırlar ve bunların nasıl değiştirileceği:
[Hız sınırları](./versioning.md#rate-limits).

## Sunucu hataları (500, 503) {#server-errors}

| Durum | Ayrıntı | Neden | Çözüm |
|---|---|---|---|
| 500 | <span class="ci-msg">The request could not be completed. The error has been logged.</span> (başlık `Unexpected error`) | Sunucuda beklenmeyen bir hata. Ayrıntıları yalnızca sunucu günlüğündedir. | Bir kez yeniden deneyin. Tekrarlanırsa sunucu günlüğünde veya [Tanılama](../administration/diagnostics.mdx) paketinde `traceId` değerini arayın ve sorunu bildirin. |
| 503 | bkz. `project-database-unavailable` | Bir projenin veritabanına erişilemiyor | Bkz. [Sorun kodları](#problem-codes). |

## Sorun biçimi dışındaki hatalar {#other-errors}

- **Bilinmeyen ana bilgisayar adı için `400 Bad Request`.** Yerel modda sunucu yalnızca `localhost`, `127.0.0.1`
  veya `[::1]` adreslerine yöneltilen isteklere yanıt verir (DNS yeniden bağlama saldırılarına karşı koruma). Başka bir ada (örneğin makine adına) gönderilen istek, düz bir `400` yanıtı alır. Kullandığınız adlarla
  `AllowedHosts` ayarını yapılandırın veya Merkezi modu kullanın: bkz. [Dağıtım modları](../administration/deployment-modes.mdx).
- **OAuth uç noktaları** (`/connect/token`, `/connect/authorize`), OAuth belirtimlerinin gerektirdiği şekilde OAuth hata yanıtlarıyla (`error`, `error_description`)
  yanıt verir.

## İlgili sayfalar {#related-pages}

- [HTTP API](./index.md), [Kimlik doğrulama](./authentication.md), [Sürümleme ve sınırlar](./versioning.md).
- [Tanılama](../administration/diagnostics.mdx): sorun bildirimleri için tanılama paketi.

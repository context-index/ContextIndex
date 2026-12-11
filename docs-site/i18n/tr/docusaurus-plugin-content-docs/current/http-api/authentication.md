---
title: Kimlik doğrulama
description: HTTP API'nin çağrıyı yapanı nasıl tanıdığı (tarayıcı oturumu, API anahtarı, OAuth erişim token'ı), CSRF üst bilgisi, hangi uç noktaların hangi rolü gerektirdiği ve 401 ile 403 arasındaki fark.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

`GET /api/v1/health` dışında `/api/v1` kapsamındaki her uç nokta, kimliği doğrulanmış bir çağıran gerektirir. ContextIndex üç tür kimlik bilgisi kabul eder.
Çağıranın yapabilecekleri, kimlik bilgisinin türüne **ve** kullanıcının rolüne ve proje izinlerine bağlıdır.

| Kimlik bilgisi | Nasıl gönderilir | Yapabilecekleri |
|---|---|---|
| [Tarayıcı oturumu](#browser-session) | `/account/login` adresinde oturum açıldığında oluşturulan `ContextIndex.Auth` çerezi | Kullanıcının rolünün ve proje izinlerinin izin verdiği her şey. Durumu değiştiren istekler ayrıca [CSRF üst bilgisini](#the-csrf-header) gerektirir. |
| [API anahtarı](#api-keys) | `X-Api-Key: cix_…` veya `Authorization: Bearer cix_…` | Anahtarın [kapsamlarına](#key-scopes) bağlıdır: `read` (her anahtarda) bilgi ve graf gezgini uç noktalarını, OpenAPI belgesini ve `/mcp` adresini okur; `write` sahibin proje yönetimi, dizinleme, sohbet ve bildirim uç noktalarını ekler; `admin` sistem yönetimini ekler (yalnızca yöneticilerin anahtarları). Her zaman en fazla sahibin yapabildikleri kadar, sahibin projeleri (isteğe bağlı olarak daha azı) için. |
| [OAuth erişim token'ı](#oauth-access-tokens) | `Authorization: Bearer <access token>` | **Yalnızca okuma**: kullanıcının projeleri için API anahtarıyla aynı uç noktalar. Yerleşik yetkilendirme sunucusu tarafından MCP istemcilerine verilir. |

## Kimlik bilgisi nasıl seçilir {#how-the-credential-is-chosen}

Sunucu her isteği şu sırayla değerlendirir:

1. Bir `X-Api-Key` üst bilgisi veya `Bearer cix_` ile başlayan bir `Authorization` üst bilgisi varsa istek bir **API anahtarı** olarak denetlenir.
   İkisi de varsa `X-Api-Key` önceliklidir.
2. Aksi durumda, OAuth sunucusu etkinse (`ContextIndex:OAuth:Enabled`, varsayılan `true`) ve istekte
   boş olmayan bir token içeren `Authorization: Bearer <token>` varsa token bir **OAuth erişim token'ı** olarak denetlenir.
3. Aksi durumda **oturum çerezi** kullanılır. Token değeri boş olan `Authorization: Bearer` bir kimlik bilgisi sayılmaz: token
   alanı boş olan bir istemci tarayıcı oturumuyla çalışmaya devam eder (`/api/docs` adresindeki API başvurusu buna dayanır).

Mevcut ancak geçersiz bir kimlik bilgisi sessizce yok sayılmaz: isteğe `401` yanıtı verilir.

## Tarayıcı oturumu {#browser-session}

Web arayüzünde oturum açılması (`/account/login` adresindeki yerel hesapla veya tek oturum açmayla) oturum çerezini oluşturur.

| Özellik | Değer |
|---|---|
| Ad | `ContextIndex.Auth` |
| Bayraklar | `HttpOnly`, `SameSite=Lax`; Merkezi modda her zaman `Secure` (`ContextIndex:AllowInsecureHttp` değeri `true` değilse), diğer durumlarda istek HTTPS kullandığında |
| Geçerlilik süresi | 8 saat, kullanıldıkça uzar (her kullanım süreyi uzatır); bir oturum çerezidir, tarayıcı kapatıldıktan sonra saklanmaz |
| Yeniden doğrulama | Yaklaşık her dakika (`ContextIndex:Security:SessionRevalidationInterval`, varsayılan `00:01:00`): devre dışı bırakılmış veya kilitlenmiş bir hesap, değiştirilmiş bir parola veya sıfırlanmış bir güvenlik damgası oturumu sonlandırır. Kendi parolasını değiştiren bir kullanıcı, bu şekilde mevcut oturum dahil hesabın tüm oturumlarını ve OAuth token'larını sonlandırır; API anahtarları çalışmaya devam eder. |

Tarayıcı oturumları, kullanıcılarının kullanabildiği her uç noktaya erişebilir. API anahtarları proje yönetimi, sohbet, izleme ve bildirim
uç noktalarına yalnızca `write` kapsamıyla, sistem yönetimi uç noktalarına yalnızca `admin` kapsamıyla erişebilir; OAuth token'ları bu uç
noktalara hiçbir zaman erişemez. Hesabın kendi kimlik bilgileri (parola, kurtarma kodları, oturum açma yöntemleri) yalnızca bir tarayıcı
oturumunda değiştirilir.

`/api`, `/mcp` ve `/openapi` adreslerine yapılan kimliği doğrulanmamış çağrılarda sunucu hiçbir zaman oturum açma sayfasına yönlendirmez. Her `401` yanıtı,
sunucunun hangi bölümü tarafından üretildiğinden bağımsız olarak bir `WWW-Authenticate: Bearer` kimlik doğrulama çağrısı (RFC 9110) içerir. Kimlik bilgisi yoksa:

```text
WWW-Authenticate: Bearer realm="ContextIndex", error="invalid_token", error_description="Use an API key (X-Api-Key or Authorization: Bearer cix_...)"
```

Bilinmeyen, süresi dolmuş, iptal edilmiş veya sahibi devre dışı bırakılmış bir API anahtarı (`X-Api-Key` veya `Authorization: Bearer cix_...`) varsa:

```text
WWW-Authenticate: Bearer realm="ContextIndex", error="invalid_token", error_description="The API key is invalid, expired or revoked."
```

`/mcp` adresinde geçersiz bir OAuth erişim token'ı, `resource_metadata` içeren OAuth kimlik doğrulama çağrısını alır ([OAuth erişim token'ları](#oauth-access-tokens)).

Bir proje yönetimi uç noktasına ihtiyaç duyan bir betik, tarayıcı gibi oturum açabilir (bkz.
[Dizinlemeyi tetikleme](./index.md#example-indexing) örneği). Okuma erişiminin yeterli olduğu her yerde API anahtarlarını tercih edin.

## CSRF üst bilgisi {#the-csrf-header}

Proje yönetimi, sohbet, izleme, bildirim, proje veritabanı ve sistem yönetimi uç noktalarında bir şeyi değiştiren, çerezle kimliği doğrulanmış
istekler (`GET`, `HEAD` ve `OPTIONS` dışındaki tüm yöntemler) şu üst bilgiyi içermelidir:

```text
X-Requested-With: ContextIndex
```

Tarayıcılar bu üst bilgiyi CORS ön kontrolü olmadan başka bir sitenin sunucusuna gönderemez ve ContextIndex CORS'u etkinleştirmez; dolayısıyla başka bir
web sayfası, tarayıcınızın ContextIndex'teki verileri değiştirmesini sağlayamaz. API anahtarı veya OAuth token'ı ile kimliği doğrulanan istekler muaftır (tarayıcı
bunları kendiliğinden eklemez), ancak bu istekler zaten bu uç noktalara erişemez.

Üst bilgi yoksa yanıt `403` olur:

```json
{ "title": "CSRF check failed", "status": 403, "detail": "Missing X-Requested-With: ContextIndex header." }
```

`/api/docs` adresindeki API başvurusu, durumu değiştiren işlemler için üst bilgiyi önceden doldurur.

## API anahtarları {#api-keys}

API anahtarları yalnızca okuma yapan betikler, CI işleri ve MCP istemcileri içindir. Bunları web arayüzünde <span class="ci-ui" data-key="NavApiAccess">API Erişimi</span> altında
(bkz. [API Erişimi](../user-guide/api-access.mdx)) veya API'nin kendisiyle oluşturun ve iptal edin.

### Biçim ve saklama {#key-format}

- Bir anahtar, `cix_` önekinden sonra gelen 43 karakterden oluşur (32 rastgele bayt, Base64url): örneğin `cix_EXAMPLEonlyNotARealKey000000000000000000000`.
- **Gizli değer bir kez gösterilir**; bu, anahtarın oluşturulduğu yanıtta gerçekleşir. ContextIndex yalnızca SHA-256 özetini ve listelerde
  anahtarları ayırt etmek için gösterilen **öneki** (ilk 12 karakter, `cix_EXAMPLEo`) saklar.
- Her anahtarın bir sahibi (onu oluşturan kullanıcı veya bir yönetici oluşturduğunda başka bir kullanıcı), bir adı, isteğe bağlı bir son kullanma tarihi ve
  isteğe bağlı bir proje listesi vardır.

### Anahtar gönderme {#sending-a-key}

```bash
curl -H "X-Api-Key: cix_…" http://127.0.0.1:5184/api/v1/projects
curl -H "Authorization: Bearer cix_…" http://127.0.0.1:5184/api/v1/projects
```

Her iki üst bilgi eşdeğerdir. `Authorization` üst bilgisinde anahtardan önce `Bearer` ifadesini tam olarak bu şekilde yazın (büyük B, bir boşluk).

### Bir anahtar neler yapabilir: kapsamlar {#key-scopes}

| Kapsam | Ekledikleri | Kimler sahip olabilir |
|---|---|---|
| `read` | Bilgi ve graf gezgini uç noktaları, `/openapi/v1.json` ve `/mcp`. Her anahtarda bulunur; kapsam belirtilmeden oluşturulan bir anahtar (kapsamlar kullanılmaya başlanmadan önce oluşturulan her anahtar dahil) salt okunurdur. | Herkes |
| `write` | Sahibin `/api/v1` üzerinden yaptığı yönetimsel olmayan eylemler: sahibin yönetebildiği projelerin proje yönetimi ve dizinlemesi, çalışmalar, sohbet, okunabilir projelerin izlenmesi, sahibin bildirim ayarları ve dili. | Herkes (sahibin haklarını hiçbir zaman aşmaz) |
| `admin` | Sistem yönetimi (`/api/v1/admin/…`, projeleri oluşturma ve silme, diğer kullanıcılar için anahtar oluşturma). `write` kapsamını da içerir. | Proje listesi olmadan, yöneticilerin anahtarları |

- Kapsamlar **yalnızca HTTP API'de** geçerlidir: `/mcp` adresinde her anahtar, kapsamları ne olursa olsun okur.
- Veritabanı altyapısındaki değişiklikler (bağlantılar, yönetim veritabanı, proje veritabanları) `admin` kapsamının yanında sunucuda `ContextIndex:Api:AllowInfrastructureWithApiKeys=true` gerektirir (varsayılan olarak kapalı); aksi halde `403` yanıtı verilir.
- Bir anahtar hiçbir zaman sahibinin **şu anda** yapabileceğinden fazlasını yapmaz: rolü düşürülen bir yöneticinin `admin` anahtarı sistem
  yönetimi erişimini hemen kaybeder ve devre dışı bırakılan bir sahibin anahtarları çalışmayı durdurur.
- Sahibin kimlik bilgilerine bir anahtarla hiçbir zaman erişilemez: parolanın, kurtarma kodlarının ve oturum açma yöntemlerinin
  değiştirilmesi bir tarayıcı oturumu gerektirir.
- API anahtarı içeren bir istek CSRF üst bilgisi gerektirmez (tarayıcılar anahtarları hiçbir zaman kendiliğinden göndermez).

### Bir anahtar neleri okuyabilir {#what-a-key-can-read}

- `write` veya `admin` kapsamı olmayan bir anahtar **salt okunurdur**: bilgi ve graf gezgini uç noktalarına, `/openapi/v1.json` ve
  `/mcp` adreslerine erişir. Diğer tüm uç noktalar, anahtar bir yöneticiye ait olsa da `403` yanıtını verir.
- Proje listesi yoksa anahtar, sahibinin **şimdi** okuyabildiklerini okur. Proje listesi varsa listenin ve sahibinin mevcut erişiminin
  **kesişimini** okur: sahibinden bir iznin kaldırılması, o izni anahtardan da kaldırır. İzin değişiklikleri
  yaklaşık 20 saniye içinde geçerli olur.
- Devre dışı bırakılmış bir kullanıcının anahtarı çalışmayı durdurur.

### API ile anahtar oluşturma {#creating-a-key}

Tarayıcı oturumu ve CSRF üst bilgisiyle (veya `admin` kapsamına sahip bir anahtarla) `POST /api/v1/account/api-keys`:

```json
{ "name": "CI pipeline", "projectIds": ["shop-docs"], "expiresInDays": 90, "scopes": ["write"] }
```

`projectIds`, `expiresInDays` ve `scopes` alanları isteğe bağlıdır (liste yoksa sahibinin erişimi; süre belirtilmemişse iptal edilene kadar
geçerli; kapsam yoksa salt okunur). Yöneticiler, başka bir kullanıcı için anahtar oluşturmak üzere `"ownerUserId"` ekleyebilir. `admin`
kapsamına sahip bir anahtar da anahtar oluşturabilir, ancak hiçbir zaman kendisinden daha fazla kapsamla oluşturamaz. Sunucuda
`contextindex api-keys create --user <name> --scope write --expires-in-days 90` komutu tarayıcı olmadan bir anahtar oluşturur
([CLI uzak modu](../cli/remote-mode.md)). Yanıt gizli değeri içerir:

```json
{ "id": "dc0029b5-1898-4ca1-9d62-4a2e93e4ef55", "name": "CI pipeline", "prefix": "cix_EXAMPLEo",
  "secret": "cix_EXAMPLEonlyNotARealKey000000000000000000000", "expiresAt": "2027-02-20T21:18:44+00:00", "projectIds": ["shop-docs"] }
```

| Mesaj | Durum | Neden | Çözüm |
|---|---|---|---|
| <span class="ci-msg" data-key="Svc_ApiKeyNameRequired">1-100 karakterlik bir ad gereklidir.</span> | 400 (`name` alanı) | Adın boş olması veya 100 karakterden uzun olması | Anahtara kısa bir ad verin. |
| <span class="ci-msg" data-key="Svc_ApiKeyExpiryRange">Geçerlilik süresi 1 ile 3650 gün arasında olmalıdır.</span> | 400 (`expiresInDays` alanı) | `expiresInDays` değerinin 1'den küçük veya 3650'den büyük olması | 1 ile 3650 arasında bir değer kullanın veya süre sınırı olmaması için alanı eklemeyin. |
| <span class="ci-msg">Bilinmeyen proje(ler): \{0}</span> | 400 (`projectIds` alanı) | Listedeki bir proje kimliğinin mevcut olmaması | <span class="ci-ui" data-key="DiagRptProjects">Projeler</span> altında gösterilen proje kimliklerini kullanın. |
| <span class="ci-msg" data-key="Svc_ApiKeyProjectsNotReadable">Anahtarları yalnızca okuyabildiğiniz projelerle sınırlandırabilirsiniz.</span> | 403 | Listenin okuyamadığınız bir proje içermesi | Projeyi kaldırın veya bir yöneticiden okuma erişimi isteyin. |
| <span class="ci-msg" data-key="Svc_ApiKeySignInRequired">API anahtarları yalnızca oturum açmış kullanıcılar tarafından oluşturulabilir.</span> | 403 | İsteğin bir OAuth token'ı veya `admin` kapsamı olmayan bir API anahtarıyla yapılmış olması | Anahtarları tarayıcı oturumuyla veya bir `admin` anahtarıyla oluşturun. |
| <span class="ci-msg">Bilinmeyen kapsam: read, write veya admin kullanın.</span> | 400 (`scopes` alanı) | `read`, `write`, `admin` dışında bir kapsam | Bu üçünü kullanın. |
| <span class="ci-msg" data-key="Svc_ApiKeyAdminScopeNeedsAdministrator">Yalnızca yöneticilerin anahtarları admin kapsamına sahip olabilir.</span> | 400 (`scopes` alanı) | Sahibin yönetici olmaması | `write` kullanın veya anahtarı bir yönetici için oluşturun. |
| <span class="ci-msg" data-key="Svc_ApiKeyAdminScopeAllProjects">admin kapsamına sahip anahtarlar projelerle sınırlandırılamaz.</span> | 400 (`projectIds` alanı) | `admin` ile birlikte bir proje listesi | Listeyi kaldırın. |
| <span class="ci-msg" data-key="Svc_ApiKeyScopeExceedsCaller">Bir API anahtarı, kendisinde olandan daha fazla kapsama sahip bir anahtar oluşturamaz.</span> | 403 | Bir `admin` anahtarının kendisinde olandan fazlasını istemesi | Daha az kapsam isteyin. |
| <span class="ci-msg" data-key="Svc_ApiKeyOtherUsersAdminOnly">Diğer kullanıcılar için anahtarları yalnızca yöneticiler oluşturabilir.</span> | 403 | Yönetici rolü olmadan başka bir kullanıcı için anahtar oluşturulması | Bir yöneticiye başvurun. |

### Listeleme ve iptal etme {#listing-and-revoking}

| İstek | Etki |
|---|---|
| `GET /api/v1/account/api-keys` | Anahtarlarınız: `id`, `name`, `prefix`, `ownerUserId`, `projectIds`, `createdAt`, `expiresAt`, `lastUsedAt` (en fazla 5 dakikada bir güncellenir), `revokedAt`. Gizli değer veya özeti hiçbir zaman verilmez. |
| `GET /api/v1/account/api-keys?all=true` | Yöneticiler: tüm kullanıcıların anahtarları. |
| `DELETE /api/v1/account/api-keys/{id}` | Anahtarı hemen iptal eder (`204`). Kullanıcılar kendi anahtarlarını, yöneticiler herhangi bir anahtarı iptal edebilir. Zaten iptal edilmiş bir anahtarı iptal etmek de `204` yanıtını verir. |

İptal mesajları: <span class="ci-msg" data-key="Svc_ApiKeyNotFound">API anahtarı bulunamadı.</span> (`404`), <span class="ci-msg" data-key="Svc_ApiKeyCannotRevoke">Bu anahtarı iptal edemezsiniz.</span>
(`403`, anahtar başka bir kullanıcıya aittir ve yönetici değilsinizdir).

Bilinmeyen, süresi dolmuş ve iptal edilmiş anahtarlara, kimlik bilgisi yokmuş gibi `401` yanıtı verilir. Anahtar oluşturma ve iptal etme işlemleri denetim
günlüğüne yazılır (`apikey.created`, `apikey.revoked`).

## OAuth erişim token'ları {#oauth-access-tokens}

OAuth destekleyen MCP istemcileri (örneğin Claude Code veya VS Code), erişim token'larını ContextIndex'in yerleşik OAuth 2.1
yetkilendirme sunucusundan alır; kullanıcı oturum açar ve erişimi bir kez onaylar. Akış, istemci kaydı ve uç noktalar
[HTTP üzerinden uzak MCP](../mcp/remote-mcp.md) sayfasında açıklanır.

Aynı token'lar, HTTP API'nin bilgi ve graf gezgini uç noktaları tarafından da kabul edilir:

```bash
curl -H "Authorization: Bearer <access token>" http://127.0.0.1:5184/api/v1/search?q=orders
```

Bir token şu koşullarda kabul edilir:

- imzası, şifrelemesi, geçerlilik süresi ve düzenleyicisi geçerliyse ve iptal edilmemişse;
- hedef kitlesi bu sunucunun MCP kaynağı olan `<base URL>/mcp` ise (ayarlanmışsa `ContextIndex:PublicBaseUrl` değeri kullanılır, aksi durumda
  istekten türetilir);
- `contextindex.read` kapsamına sahipse;
- kullanıcısı hâlâ mevcutsa, etkinse, kilitlenmemişse ve token verildiğinden beri kimlik bilgilerini değiştirmemişse.

Token'lar rol taşımaz ve salt okunurdur; yalnızca kullanıcının onay verdiği `mcp:write` kapsamı, eklentilerin MCP araçlarının `/mcp` üzerinde veri değiştirmesine izin verir ([Uzak MCP](../mcp/remote-mcp.md#authentication)). Erişim token'ları varsayılan olarak 60 dakika geçerlidir (`ContextIndex:OAuth:AccessTokenLifetimeMinutes`);
yenileme token'ları ise 14 gün geçerlidir (`ContextIndex:OAuth:RefreshTokenLifetimeDays`). Reddedilen bir token,
`WWW-Authenticate: Bearer error="invalid_token", error_description="The access token is invalid, expired or revoked.", resource_metadata="<base URL>/.well-known/oauth-protected-resource/mcp"` içeren bir `401` yanıtı alır.

## Roller ve proje izinleri {#roles-and-project-permissions}

| Rol | Anlamı |
|---|---|
| Yönetici | Tüm projeler, tüm sistem yönetimi işlemleri. Her sistem yönetimi isteğinde veritabanında yeniden denetlenir; dolayısıyla rolü düşürülmüş veya devre dışı bırakılmış bir yönetici erişimini hemen kaybeder. |
| Bakımcı | Erişim izni verilen projeleri okur ve **Yönetme** izni verilen projeleri yönetir (ayarlar, klasörler, dizinleme). |
| Okuyucu | Erişim izni verilen projeleri okur. |

İzinler proje başına veya tüm projeler için kullanıcılara, rollere veya kimlik sağlayıcısının gruplarına verilir: bkz.
[Kullanıcılar ve Erişim](../administration/users-and-access.mdx). Yönetici olmayanlar yalnızca erişim izni verilen projeleri görür (varsayılan olarak erişim reddedilir). Rol,
kullanıcıya hangi yoldan ulaşırsa ulaşsın her izne üst sınır koyar: Okuyucu için bir **Yönetme** izni, bir gruba verilmiş olsa da **Okuma** sayılır
([Rol her izne üst sınır koyar](../administration/users-and-access.mdx#the-role-caps-every-grant)).

## Kim hangi uç noktayı çağırabilir {#who-may-call-what}

| Uç noktalar | Tarayıcı oturumu | API anahtarı (kapsam) | OAuth token'ı |
|---|---|---|---|
| `GET /api/v1/health` | evet (anonim) | evet | evet |
| Bilgi, graf gezgini, `/openapi/v1.json` | okunabilir projeler | anahtarın proje listesiyle sınırlı okunabilir projeler | okunabilir projeler |
| `/api/docs` (başvuru sayfası) | evet | 403 | 403 |
| `GET /api/v1/manage/projects`, `GET /api/v1/manage/projects/{id}` | görebildiğiniz projeler (klasör yolları yalnızca yönetebildiğiniz projeler için) | `write` | 403 |
| `POST` ve `DELETE /api/v1/manage/projects…` (oluşturma, silme) | yöneticiler | `admin` | 403 |
| `PUT /api/v1/manage/projects/{id}`, `…/index`, `…/git`, `/api/v1/manage/runs…` | yönetebildiğiniz projeler | `write` | 403 |
| `/api/v1/manage/projects/{projectId}/storage` (durum, denetim) | yönetebildiğiniz projeler | `write` | 403 |
| `…/storage/plan`, `/change`, `/revert`, `/purge-shared-copy` | yöneticiler | `admin` | 403 |
| `/api/v1/account/api-keys` | kendi anahtarları; yöneticiler tüm anahtarlar | `write` (listeleme, iptal etme); `admin` (oluşturma) | 403 |
| `/api/v1/reports…` | okunabilir projeler | `write` | 403 |
| `/api/v1/chat…` | yalnızca kendi konuşmaları (yöneticiler dahil diğer kullanıcılar `404` yanıtı alır) | `write` | 403 |
| `/api/v1/monitoring…` | okunabilir projeler; proje uyarılarını onaylamak için yönetme izni, sistem uyarılarını onaylamak için yönetici rolü gerekir | `write` | 403 |
| `/api/v1/account/notifications…`, `/api/v1/account/language` | yalnızca kendiniz | `write` | 403 |
| `/api/v1/admin/…` | yöneticiler | `admin` | 403 |

## 401 veya 403 {#401-or-403}

| Durum | Anlamı | Tipik nedenler |
|---|---|---|
| `401 Unauthorized` | Geçerli kimlik bilgisi yok | Üst bilgi ve oturum yok; yanlış yazılmış, süresi dolmuş veya iptal edilmiş bir API anahtarı; anahtarın sahibi devre dışı bırakılmış; süresi dolmuş veya iptal edilmiş bir OAuth token'ı |
| `403 Forbidden` | Kimlik bilgisi geçerli, izin yok | Proje yönetimi veya sistem yönetimi uç noktasında gerekli kapsama sahip olmayan bir API anahtarı ya da bir OAuth token'ı kullanılması; gerekli rolün veya proje izninin olmaması; CSRF üst bilgisinin eksik olması |
| `404 Not Found` | Okuyamadığınız projeler ve belgeler için de kullanılır | Diğer projelerin varlığının açığa çıkmaması için |

Sorun ayrıntıları ve metinleri [Hatalar](./errors.md#authentication-and-authorization) sayfasında listelenmiştir.

## İlgili sayfalar {#related-pages}

- [HTTP API](./index.md), [Hatalar](./errors.md), [Sürümleme ve sınırlar](./versioning.md).
- [API Erişimi](../user-guide/api-access.mdx): web arayüzündeki API anahtarları.
- [HTTP üzerinden uzak MCP](../mcp/remote-mcp.md): MCP istemcileri için OAuth.
- [Kullanıcılar ve Erişim](../administration/users-and-access.mdx) ve [OAuth istemcileri](../administration/oauth-clients.mdx).
- [Güvenliği sıkılaştırma](../administration/security-hardening.md).

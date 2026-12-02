---
title: HTTP üzerinden uzak MCP
description: Web sunucusunun /mcp uç noktası – API anahtarları, keşif, PKCE, onay ve dinamik istemci kaydı sunan gömülü OAuth 2.1 yetkilendirme sunucusu, hız sınırları, analiz, yapılandırma ve tüm hatalar.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Çalışan bir ContextIndex web sunucusu, diğer makinelerdeki veya kapsayıcılardaki ajanlar ya da tüm bir ekip için `/mcp` adresinde
**Streamable HTTP** üzerinden MCP sunar. Her istekte kimlik doğrulanır, istek hızına sınır uygulanır ve erişim, isteği yapan kullanıcının
projeleriyle sınırlanır. Bu sayfa, çağrıyı yapanların kimliklerini nasıl doğruladığını, sınırları ve her hatanın anlamını açıklar.

## Uç nokta {#the-endpoint}

| | |
|---|---|
| Adres | `<base URL>/mcp`, örneğin `https://contextindex.example.org/mcp`. [Entegrasyonlar ve MCP](./connect-a-client.md#remote-http-tab) sayfasındaki <span class="ci-ui" data-key="Endpoint">Uç nokta</span> sizin adresinizi gösterir. |
| Yöntemler | `POST` · `GET` · `DELETE` |
| İstek üst bilgileri | `Content-Type: application/json`, `Accept: application/json, text/event-stream` ve kimlik bilgileri |
| Yanıt | İstek başına bir `message` olayı içeren `text/event-stream` |
| Anahtar | `ContextIndex:RemoteMcp:Enabled` (varsayılan `true`). `false` olduğunda `/mcp` mevcut olmaz ve Geliştiriciler sayfasında bir uyarı gösterilir. |

Temel URL, ayarlanmışsa `ContextIndex:PublicBaseUrl` değeridir; aksi hâlde isteğin şeması ve ana bilgisayarıdır. Ters proxy arkasında,
OAuth meta verilerinde ve oluşturulan kod parçacıklarında genel adresin kullanılması için `PublicBaseUrl` ayarını (ve güvenilen
proxy'leri) yapılandırın; bkz. [Dağıtım modları](../administration/deployment-modes.mdx).

## Kimler çağrı yapabilir {#authentication}

| Kimlik bilgisi | Nasıl gönderilir | Sonuç |
|---|---|---|
| **API anahtarı** | `Authorization: Bearer cix_…` veya `X-Api-Key: cix_…` | Anahtar sahibinin okuma erişimi; isteğe bağlı olarak anahtarın projeleriyle sınırlanır |
| **OAuth erişim token'ı** | `Authorization: Bearer <token>` | Onay sonrasında, oturum açmış kullanıcının okuma erişimi |
| Tarayıcı oturumu | Web arayüzünün oturum çerezi | Kullanıcının okuma erişimi (yalnızca aynı kökendeki tarayıcı tabanlı araçlar için kullanışlıdır) |

Bunların tümü `/mcp` üzerinde **salt okunurdur**: yerleşik araçlar yalnızca okur ve API anahtarları ile OAuth token'ları, bir yöneticiye ait
olsalar bile hiçbir zaman yönetici veya proje yöneticisi hakları taşımaz. İzin değişiklikleri (erişim izinleri, roller, devre dışı
bırakılmış bir hesap) 20 saniye içinde geçerli olur.

Tek istisna `mcp:write` kapsamıdır (bir API anahtarı ayarı veya kullanıcının onayladığı bir OAuth kapsamı): bir yönetici bu araçları
[Genişletme noktaları](../administration/plugins.mdx#extension-points) altında açtıktan sonra, veri değiştiren **eklenti MCP
araçlarının** kullanıcının yönetebildiği projelerde işlem yapmasına izin verir. Bu tür her çağrı denetim günlüğüne kaydedilir.

### API anahtarları {#api-keys}

API anahtarları, ajanlar için en basit kimlik bilgisidir. Her kullanıcı kendi anahtarlarını
[API Erişimi](../user-guide/api-access.mdx) sayfasında (yan gezinme menüsünde <span class="ci-ui" data-key="NavDevelopers">Geliştiriciler</span> → <span class="ci-ui" data-key="NavApiAccess">API Erişimi</span>)
veya bir tarayıcı oturumundan `POST /api/v1/account/api-keys` ile oluşturur.

| Özellik | Kural |
|---|---|
| Biçim | `cix_` ardından 43 rastgele karakter (32 rastgele bayt, Base64 URL). Yalnızca bir SHA-256 özeti saklanır. |
| Gösterim | Anahtar oluşturulurken **bir kez**. Daha sonra yalnızca genel öneki (ilk 12 karakter) görünür. |
| Ad | 1 ile 100 karakter. |
| Geçerlilik süresi | 1 ile 3650 gün veya süresiz. Süresi dolan anahtarlar reddedilir. |
| Projeler | Sahibinin okuyabildiği tüm projeler veya bunlardan seçilenler. Sahibi, seçilen her projeyi okuyabilmelidir. |
| Sahip | Sahibinin devre dışı bırakılması, kilitlenmesi veya silinmesi anahtarı kullanılamaz hâle getirir. |
| İptal | API Erişimi sayfasında veya `DELETE /api/v1/account/api-keys/{id}` ile anında; yöneticiler herkesin anahtarını iptal edebilir. |
| Son kullanım | En fazla 5 dakikada bir kaydedilir; API Erişimi ve Entegrasyonlar ve MCP sayfalarında gösterilir. |

Her iki üst bilgi biçimi eşdeğerdir. `Authorization: Bearer` tam olarak bu şekilde yazılmalı ve anahtar `cix_` ile başlamalıdır;
`Authorization: Bearer` içindeki diğer tüm değerler OAuth token'ı olarak değerlendirilir.

:::warning[Anahtarları depolarda tutmayın]

`.mcp.json` veya `.cursor/mcp.json` gibi yapılandırma dosyaları sıklıkla depoya kaydedilir. Anahtara bir ortam değişkeni üzerinden
başvurun (Claude Code'da `${CONTEXTINDEX_API_KEY}`, VS Code'da `${input:…}`) veya dosyayı deponun dışında tutun. Sızan bir anahtar
API Erişimi sayfasında iptal edilir; başka hiçbir şeyin değişmesi gerekmez.

:::

### OAuth {#oauth}

ContextIndex, MCP yetkilendirme belirtimine uyan bir **OAuth 2.1 yetkilendirme sunucusu** (OpenIddict) içerir. MCP OAuth desteği olan
istemciler (Claude Code, VS Code ve diğerleri) yalnızca URL'ye ihtiyaç duyar: sunucuyu keşfeder, tarayıcı üzerinden kullanıcının oturum
açmasını sağlar ve token'larını kendileri yeniler. Hiçbir anahtar elle kopyalanmaz. Sunucu varsayılan olarak açıktır (`ContextIndex:OAuth:Enabled`).

#### İstemci nasıl oturum açar {#oauth-flow}

1. İstemci, token olmadan `/mcp` adresine çağrı yapar ve
   `WWW-Authenticate: Bearer resource_metadata="<base URL>/.well-known/oauth-protected-resource/mcp"` ile `401` yanıtını alır.
2. Bu adresteki **korunan kaynak meta verilerini** (RFC 9728) okur (aynı zamanda
   `/.well-known/oauth-protected-resource` adresinde de sunulur):

   ```json
   {
     "resource": "https://contextindex.example.org/mcp",
     "authorization_servers": ["https://contextindex.example.org/"],
     "bearer_methods_supported": ["header"],
     "scopes_supported": ["contextindex.read", "mcp:write"],
     "resource_name": "ContextIndex",
     "resource_documentation": "https://contextindex.example.org/developers"
   }
   ```

3. `/.well-known/oauth-authorization-server` (veya `/.well-known/openid-configuration`) adresindeki **yetkilendirme sunucusu meta verilerini** okur: issuer, uç noktalar, `code_challenge_methods_supported: ["S256"]`, kapsamlar ve dinamik kayıt açıksa `registration_endpoint`.
   Her istemci genel istemcidir (PKCE, gizli bilgi yok), dolayısıyla `token_endpoint_auth_methods_supported`
   ve `revocation_endpoint_auth_methods_supported` yalnızca `none` değerini listeler.
4. Henüz istemci kimliği yoksa ve [dinamik kayıt](#dynamic-client-registration) açıksa kendini kaydeder.
5. **Yetkilendirme kodu akışı ve PKCE** (yalnızca `S256`), kapsamlar ve
   `resource=<base URL>/mcp` (RFC 8707) ile tarayıcıda `/connect/authorize` adresini açar.
6. Kullanıcı ContextIndex'te oturum açar (yerel hesap veya kurumsal tek oturum açma) ve [onay sayfasına](#consent) yanıt verir.
7. İstemci, kodu `/connect/token` adresinde kullanarak bir erişim token'ı ve `offline_access` ile bir yenileme token'ı alır.
8. `Authorization: Bearer <access token>` ile `/mcp` adresine çağrı yapar.

#### Uç noktalar {#oauth-endpoints}

| Uç nokta | Amaç |
|---|---|
| `/.well-known/oauth-protected-resource/mcp`, `/.well-known/oauth-protected-resource` | Korunan kaynak meta verileri (RFC 9728) |
| `/.well-known/oauth-authorization-server`, `/.well-known/openid-configuration` | Yetkilendirme sunucusu meta verileri |
| `/.well-known/jwks` | Genel imzalama anahtarları |
| `/connect/authorize` | Yetkilendirme (GET veya POST); kullanıcının oturum açmasını sağlar ve onay sayfasını gösterir |
| `/connect/token` | Token uç noktası: yalnızca `authorization_code` ve `refresh_token` izin türleri |
| `/connect/revoke` | Token iptali (RFC 7009) |
| `/connect/register` | Dinamik istemci kaydı (RFC 7591); açılmadığı sürece `404` yanıtını verir |

#### Kapsamlar {#scopes}

| Kapsam | Onay sayfasındaki gösterimi | Anlamı |
|---|---|---|
| `contextindex.read` | <span class="ci-ui" data-key="OAuthScopeRead">projelerinizin bilgisinde arama yapma ve okuma</span> | Okuma kapsamıdır. İstemci istemese de her zaman verilir. Her token için gereklidir. |
| `mcp:write` | <span class="ci-ui" data-key="OAuthScopeMcpWrite">yönettiğiniz projelerdeki verileri eklenti MCP araçlarıyla değiştirme</span> | Yalnızca istendiğinde ve onaylandığında. Yalnızca `/mcp` üzerinde, veri değiştiren eklenti MCP araçları için; HTTP API salt okunur kalır. |
| `openid` | <span class="ci-ui" data-key="OAuthScopeOpenId">kimliğinizi doğrulama</span> | OpenID Connect ile oturum açma |
| `profile` | <span class="ci-ui" data-key="OAuthScopeProfile">kullanıcı adınız</span> | Kimlik token'ındaki kullanıcı adı |
| `offline_access` | <span class="ci-ui" data-key="OAuthScopeOffline">iptal edilene kadar bağlı kalma (yenileme token'ları)</span> | Bir yenileme token'ı verir |

İstenen diğer kapsamlar yok sayılır. `mcp:write` var olmadan önce kaydedilen istemciler de onu isteyebilir: ContextIndex başlatılırken kapsamı her istemciye
ekler (`oauth.client-updated` olarak kaydedilir); kararı yine kullanıcı onay sayfasında verir.

#### Onay sayfası {#consent}

Oturum açtıktan sonra kullanıcı <span class="ci-ui" data-key="OAuthConsentTitle">Uygulamayı yetkilendir</span> sayfasını görür:

- <span class="ci-ui">&lt;client name&gt;, ContextIndex'e &lt;user&gt; olarak erişim istiyor.</span>
- <span class="ci-ui">İstemci kimliği &lt;id&gt;; &lt;address&gt; adresine geri yönlendirileceksiniz.</span>: adresin
  aracınıza ait olduğunu kontrol edin (yerel bir ajan için `http://127.0.0.1:…` veya `http://localhost:…`).
- Kendini kaydeden istemciler için bir uyarı: <span class="ci-ui" data-key="OAuthConsentDynamicWarning">Bu uygulama kendini kaydetti ve bir yönetici tarafından incelenmedi.
  Yalnızca bu oturum açma işlemini kendiniz başlattıysanız devam edin.</span>
- İstenen kapsamlar ve anlamları (yukarıdaki tablo).
- <span class="ci-ui" data-key="OAuthConsentReadOnly">Erişim salt okunurdur: uygulama erişebildiğiniz projelerde arama yapabilir ve bunları okuyabilir, ancak hiçbir zaman
  veri değiştiremez veya ContextIndex'i yönetemez. Erişim, parolanızı değiştirdiğinizde veya bir yönetici uygulamayı kaldırdığında sona erer.</span>
  İstemci `mcp:write` istediğinde bunun yerine bir uyarı gösterilir: <span class="ci-ui" data-key="OAuthConsentMcpWrite">Uygulama veri değiştirmeyi de istiyor: eklentilerin
  MCP araçları, yönetebildiğiniz projelerde sizin adınıza içerik oluşturabilir, değiştirebilir veya silebilir. Her çağrı denetim günlüğüne
  kaydedilir. Yalnızca güvendiğiniz uygulamaları onaylayın.</span>
- <span class="ci-ui" data-key="OAuthConsentDeny">Reddet</span> ve <span class="ci-ui" data-key="OAuthConsentApprove">Salt okunur erişime izin ver</span> (`mcp:write` ile: <span class="ci-ui" data-key="OAuthConsentApproveWrite">Erişime izin ver</span>) düğmeleri.

Karar, kullanıcı ve istemci başına hatırlanır: istemci yeniden istemediği (`prompt=consent`) veya kendini kaydetmediği sürece
aynı istemcinin bir sonraki oturum açmasında sayfa atlanır (kendini kaydeden istemciler her zaman onay ister). <span class="ci-ui" data-key="OAuthConsentDeny">Reddet</span>,
istemciye `access_denied` OAuth hatasını döndürür. İstek hatalıysa veya istemci bilinmiyorsa sayfada
<span class="ci-msg" data-key="OAuthConsentInvalid">Bu yetkilendirme isteği geçersiz veya uygulama kayıtlı değil.</span> gösterilir.

Karar, onaylanan kapsamlar için geçerlidir: bir istemci henüz onaylanmamış bir kapsam isterse (örneğin `mcp:write`), sayfa yeniden
gösterilir.

#### Token'lar {#tokens}

| | Geçerlilik süresi | Ayar |
|---|---|---|
| Yetkilendirme kodu | 2 dakika | – |
| Erişim token'ı | 60 dakika | `ContextIndex:OAuth:AccessTokenLifetimeMinutes` (5–1440) |
| Yenileme token'ı | 14 gün, her kullanımda yenilenir | `ContextIndex:OAuth:RefreshTokenLifetimeDays` (1–365) |

- Erişim token'ları **kaynağa bağlıdır**: hedef kitleleri `<base URL>/mcp` değeridir ve `contextindex.read` kapsamını taşırlar.
  `/mcp` üzerinde ve [HTTP API](../http-api/authentication.md) okuma uç noktalarında çalışırlar; hiçbir zaman proje yönetimi veya sistem yönetimi uç noktalarında çalışmazlar.
- Her istek kullanıcıyı yeniden kontrol eder. **Hesabın devre dışı bırakılması, kilitlenmesi veya silinmesi, parola değişikliği ya da rol değişikliği**,
  kullanıcının tüm token'larını ve yenileme token'larını aynı anda geçersiz kılar (token, hesabın güvenlik damgasının parmak izini taşır).
- <span class="ci-ui" data-key="OAuthClients">OAuth istemcileri</span> altında **istemcinin silinmesi**, onaylarını ve tüm token'larını iptal eder.
- İstemciler, kendi token'larını `/connect/revoke` adresinde iptal edebilir.
- Token'lar, ContextIndex'in bir kez oluşturup `<data directory>/keys/oauth-*.key` konumunda ASP.NET Core Data Protection ile
  şifrelenmiş olarak sakladığı RSA anahtarlarıyla imzalanır ve şifrelenir. Sistem sorumluları bunun yerine PKCS#12 sertifikaları
  sağlayabilir (`ContextIndex:OAuth:SigningCertificatePath`, `EncryptionCertificatePath` ve bunların parolaları).

#### Kayıtlı istemciler {#registered-clients}

Bir yönetici, OAuth istemcilerini <span class="ci-ui" data-key="NavDevelopers">Geliştiriciler</span> → <span class="ci-ui" data-key="OAuthClients">OAuth istemcileri</span> altında
(`/admin/oauth-clients`, bkz. [OAuth istemcileri](../administration/oauth-clients.mdx)) veya `POST /api/v1/admin/oauth-clients` ile kaydeder.
İstemciler **genel istemcidir** (gizli bilgi yoktur), PKCE kullanmalıdır ve yalnızca yetkilendirme kodu ve yenileme token'ı izin türlerini kullanabilir.

| Alan | Kural ve mesaj |
|---|---|
| İstemci kimliği | İsteğe bağlıdır; boş olduğunda `mcp-` ve ardından 20 onaltılık karakter olarak oluşturulur. <span class="ci-msg">The client ID must be 3-100 characters (letters, digits, '.', '_', ':', '-').</span> Yinelenen kimlik: <span class="ci-msg">An OAuth client with ID '…' already exists.</span> |
| Görünen ad | <span class="ci-msg">A display name of 1-100 characters is required.</span> Onay sayfasında gösterilir. |
| Yönlendirme URI'leri | 1 ile 10 (<span class="ci-msg">At least one redirect URI is required.</span>, <span class="ci-msg">At most 10 redirect URIs are allowed.</span>). Her biri mutlak olmalı (<span class="ci-msg">'…' is not an absolute URI.</span>), parça tanımlayıcısı veya kullanıcı bilgisi içermemeli (<span class="ci-msg">'…' must not contain a fragment or user info.</span>) ve `https`, `http://127.0.0.1`, `http://[::1]`, `http://localhost` veya `com.example.app:/oauth` gibi ters alan adına dayalı bir özel kullanım şeması kullanmalıdır (aksi hâlde <span class="ci-msg">'…' is not allowed: use https, http://127.0.0.1, http://[::1] or http://localhost, or a reverse-domain private-use scheme.</span>). |

:::tip[Port belirtilmeyen geri döngü yönlendirme URI'leri]

Komut satırı ajanları, yönlendirme için rastgele bir yerel portta dinler. Geri döngü adresini **port belirtmeden**
kaydedin; örneğin `http://127.0.0.1/callback` veya `http://localhost/callback`: böyle bir URI tüm portları kabul eder
(RFC 8252). Ajan kendini kaydedemiyorsa istemci kimliğini ajana verin.

:::

#### Dinamik istemci kaydı {#dynamic-client-registration}

Birçok MCP istemcisi, istemci kimliği istemek yerine kendini kaydeder (RFC 7591). Bu özellik **varsayılan olarak kapalıdır**:
yöneticiler istemcileri açıkça kaydeder. `ContextIndex:RemoteMcp:AllowDynamicClientRegistration=true` ile açın. Ardından:

- `POST /connect/register`, JSON biçiminde bir istemci meta veri belgesini kabul eder ve `client_id`, `client_id_issued_at`,
  `client_name`, `redirect_uris`, `grant_types`, `response_types`, `token_endpoint_auth_method: "none"` ve `scope` ile `201` yanıtını verir;
- yalnızca genel istemciler (`token_endpoint_auth_method` değeri `none` veya eksik), `authorization_code` ve `refresh_token` izin türleri,
  `code` yanıt türü ve geri döngü veya HTTPS yönlendirme URI'leri kabul edilir (özel kullanım şemaları kabul edilmez); varsayılan ad
  `MCP client` olur ve ad 100 karaktere kırpılır;
- kayıtlar, oturum açma işlemleri gibi istemci adresi başına sınırlandırılır (varsayılan olarak 5 dakikada 10), denetim günlüğüne
  kaydedilir, istemci listesinde kendini kaydeden olarak işaretlenir ve onay sayfalarında her zaman uyarı gösterilir.

Hatalar, `400` durum koduyla döndürülen OAuth hata belgeleridir:

| `error` | `error_description` |
|---|---|
| `invalid_client_metadata` | <span class="ci-msg">The request body must be a JSON client metadata document.</span> · <span class="ci-msg">Client metadata is required.</span> · <span class="ci-msg">Only public clients (token_endpoint_auth_method=none) can be registered.</span> · <span class="ci-msg">Only the authorization_code and refresh_token grant types are supported.</span> · <span class="ci-msg">Only the code response type is supported.</span> |
| `invalid_redirect_uri` | Yukarıdaki tabloda yer alan yönlendirme URI'si mesajları |

#### OAuth uç noktalarının gereksinimleri {#oauth-requirements}

- **HTTPS.** `/connect/*` ve `/.well-known/*`, şifrelenmemiş HTTP isteklerine yalnızca geri döngü istemcilerinden geldiğinde (yerel mod,
  geliştirici makineleri) veya `ContextIndex:AllowInsecureHttp=true` olduğunda (TLS bir ters proxy'de sonlanır) yanıt verir.
  Aksi hâlde: `{"error":"invalid_request","error_description":"HTTPS is required."}` ile `400`.
- **Merkezi modda sabit bir genel adres.** Merkezi modda, `ContextIndex:PublicBaseUrl` ve açıkça belirtilmiş `AllowedHosts` olmadan, issuer değeri herhangi bir istemcinin seçebildiği `Host` üst bilgisinden alınırdı. Bu durumda OAuth uç noktaları, `temporarily_unavailable`
  ve <span class="ci-msg">The OAuth authorization server is unavailable: in central mode its issuer and
  resource must not be taken from the request's Host header. Configure ContextIndex:PublicBaseUrl (or explicit AllowedHosts) and
  restart the server.</span> ile `503` yanıtını verir. Aynı metin, başlangıçta uyarı olarak günlüğe kaydedilir.

## Hız sınırları {#rate-limits}

| Kapsam | Sınır | Bölümleme | Ayarlar |
|---|---|---|---|
| `/mcp` ve HTTP API | Token kovası: dakikada 240 istekle yenilenir, ani artışlarda 240 isteğe kadar izin verir (tam bir dakika), en fazla 20 istek kuyrukta bekler | API anahtarı, yoksa kullanıcı, o da yoksa istemci adresi | `ContextIndex:RemoteMcp:RequestsPerMinute` veya `ContextIndex:RateLimiting:ApiRequestsPerMinute`, `ApiBurst` (varsayılan: dakikadaki istek sayısı), `ApiQueueLimit` (20) |
| `/connect/authorize`, `/connect/token`, `/connect/revoke` | Dakikada 60 | İstemci adresi | – |
| `/connect/register` (ve oturum açma) | 5 dakikada 10 | İstemci adresi | `ContextIndex:RateLimiting:AuthPermitLimit`, `AuthWindow` |

Reddedilen bir istek, `Retry-After` (saniye) ve bir sorun belgesiyle birlikte `429 Too Many Requests` yanıtını alır:
başlık <span class="ci-msg">Too many requests</span>, ayrıntı <span class="ci-msg">Too many requests. Wait before retrying.</span>.
Yerel stdio sunucusunda hız sınırı yoktur. HTTP API tarafı için [Sürümleme ve sınırlar](../http-api/versioning.md) sayfasına bakın.

## Analiz {#analytics}

Her iki aktarımda da her araç çağrısı, [MCP analizi](../user-guide/mcp-analytics.mdx) için kaydedilir: araç adı, aktarım (`http` veya
`stdio`), sonuç (başarılı, hata, iptal edildi), süre, bağımsız değişkenlerin ve sonucun boyutları, sonucun tahmini token sayısı
(karakter sayısı ÷ 4) ve çağrıda tam olarak bir proje belirtildiğinde o proje. Çağrıyı yapanın kimliği yalnızca doğrulanmış kimlik
bilgisinden belirlenir: kullanıcı kimliği, API anahtarı **kimliği**, OAuth istemci kimliği ve kimlik doğrulama yöntemi.
**Bağımsız değişkenler ve sonuçlar hiçbir zaman saklanmaz.**

İstemcinin kendisi hakkında bildirdiği `clientInfo` adı, <span class="ci-ui" data-key="StoreMcpClientLabels">MCP istemci etiketlerini sakla</span> açıkken güvenilmeyen
bir etiket olarak tutulur (İzleme ayarları; yazdırılabilir ASCII, en fazla 64 karakter). Reddedilen MCP isteklerinin (401/403) sayısı
15 dakika içinde en az 20 olduğunda bir uyarı bildirimi oluşturulur (`mcpAuthFailureWarningCount`).

## Betik tabanlı HTTP istemcileri {#scripted-clients}

Claude Code ve VS Code gibi MCP istemcileri oturumlarını kendileri başlatır. `/mcp` adresini doğrudan çağıran bir betik veya küçük bir
program da aynısını yapmalıdır. `/mcp`, başlatma yapan istemciler için oturumlu çalışır: `MCP-Protocol-Version` üst bilgisini taşıyan ama
geçerli bir `Mcp-Session-Id` içermeyen bir istek `400` yanıtı alır, çünkü oturumu yalnızca bir `initialize` isteği açabilir.

1. **Önce `initialize` gönderin.** Bununla birlikte `Mcp-Session-Id` göndermeyin. Yanıt bir `Mcp-Session-Id` üst bilgisi içerir: değerini saklayın.
2. **Oturum üst bilgisiyle `notifications/initialized` gönderin**, ardından isteklerinizi gönderin.
3. **Sonraki her istekte `Mcp-Session-Id` ve `MCP-Protocol-Version` gönderin.** `initialize` ile gönderdiğiniz protokol sürümünü kullanın.
4. **`404` alırsanız oturum sona ermiştir** (veya sunucu yeniden başlatılmıştır): `initialize` işlemini yeniden çalıştırın ve yeni oturum kimliğini kullanın.

`MCP-Protocol-Version` ve oturumu olmayan bir istek, `tools/list`, `tools/call` ve `ping` çağrıları için kabul edilir; bu nedenle
[Bir kodlama ajanını bağlama](./connect-a-client.md) sayfasındaki tek satırlık `curl` örneği hâlâ çalışır. Üst bilgiyi gönderen betikler başlatma yapmalıdır.

```bash
# 1. Initialize; the Mcp-Session-Id header of the response identifies the session
curl -s -D headers.txt https://contextindex.example.org/mcp \
  -H "Authorization: Bearer cix_YOUR_API_KEY" \
  -H "Content-Type: application/json" \
  -H "Accept: application/json, text/event-stream" \
  -d '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"my-script","version":"1.0"}}}'
SESSION=$(grep -i '^mcp-session-id:' headers.txt | cut -d' ' -f2 | tr -d '\r')

# 2. Confirm the initialization, then call a tool with the session header
curl -s https://contextindex.example.org/mcp \
  -H "Authorization: Bearer cix_YOUR_API_KEY" \
  -H "Mcp-Session-Id: $SESSION" \
  -H "MCP-Protocol-Version: 2025-06-18" \
  -H "Content-Type: application/json" \
  -H "Accept: application/json, text/event-stream" \
  -d '{"jsonrpc":"2.0","method":"notifications/initialized"}'
curl -s https://contextindex.example.org/mcp \
  -H "Authorization: Bearer cix_YOUR_API_KEY" \
  -H "Mcp-Session-Id: $SESSION" \
  -H "MCP-Protocol-Version: 2025-06-18" \
  -H "Content-Type: application/json" \
  -H "Accept: application/json, text/event-stream" \
  -d '{"jsonrpc":"2.0","id":2,"method":"tools/list"}'
```

```python
import requests

URL = "https://contextindex.example.org/mcp"
PROTOCOL = "2025-06-18"
HEADERS = {
    "Authorization": "Bearer cix_YOUR_API_KEY",
    "Content-Type": "application/json",
    "Accept": "application/json, text/event-stream",
}

def post(payload, session=None):
    headers = dict(HEADERS)
    if session:
        headers["Mcp-Session-Id"] = session
        headers["MCP-Protocol-Version"] = PROTOCOL
    response = requests.post(URL, headers=headers, json=payload, timeout=30)
    response.raise_for_status()  # 400 and 404 raise here; see the table below
    return response

init = post({"jsonrpc": "2.0", "id": 1, "method": "initialize",
              "params": {"protocolVersion": PROTOCOL, "capabilities": {},
                         "clientInfo": {"name": "my-script", "version": "1.0"}}})
session = init.headers["Mcp-Session-Id"]
post({"jsonrpc": "2.0", "method": "notifications/initialized"}, session)
print(post({"jsonrpc": "2.0", "id": 2, "method": "tools/list"}, session).text)  # an event stream
```

Yanıt, [Bir kodlama ajanını bağlama](./connect-a-client.md) sayfasında anlatıldığı gibi bir olay akışıdır. Artık ihtiyaç duymadığınız bir
oturumu `DELETE /mcp` ve `Mcp-Session-Id` üst bilgisiyle kapatın.

## Hatalar {#errors}

İsteğin kendisiyle ilgili sorunlar HTTP durum kodlarıyla bildirilir; bir araç çağrısının içindeki sorunlar ise `isError: true` içeren
**araç sonuçlarıdır** (bkz. [araç başvurusu](./tools.md#errors)).

| Durum | Ne zaman | Yapılacak işlem |
|---|---|---|
| `WWW-Authenticate: Bearer resource_metadata="…"` ile `401` | Kimlik bilgisi yok | Bir API anahtarı gönderin veya istemcinin OAuth akışını yürütmesine izin verin. |
| `error="invalid_token"`, `error_description="The access token is invalid, expired or revoked."` ile `401` | Süresi dolmuş, iptal edilmiş, başka bir kaynak için verilmiş, `contextindex.read` kapsamını taşımayan veya kullanıcısında değişiklik olmuş bir OAuth token'ı | İstemci token'ı yeniler veya yeniden oturum açar. |
| `WWW-Authenticate: Bearer realm="ContextIndex", error="invalid_token", error_description="The API key is invalid, expired or revoked."` ile `401` | Bilinmeyen, süresi dolmuş veya iptal edilmiş bir API anahtarı ya da anahtar sahibinin devre dışı olması | Yeni bir anahtar oluşturun. |
| `404` | `RemoteMcp:Enabled=false` veya proxy, `/mcp` isteklerini iletmiyor | Özelliği açın veya proxy'yi düzeltin. |
| `400`, metin: `Bad Request: A new session can only be created by an initialize request.` | `MCP-Protocol-Version` içeren ama geçerli bir `Mcp-Session-Id` içermeyen istek; başlatma yapmamış bir betiğin gönderdiği istek | Önce `initialize` gönderin; bkz. [Betik tabanlı HTTP istemcileri](#scripted-clients). |
| `404`, bir oturum verildikten sonra | Oturum sona erdi veya sunucu yeniden başlatıldı | Yeniden başlatın; bkz. [Betik tabanlı HTTP istemcileri](#scripted-clients). |
| `406` | `Accept` üst bilgisinde `application/json` veya `text/event-stream` eksik | İkisini de gönderin. |
| `429` | Hız sınırı | `Retry-After` değerinde belirtilen saniye kadar bekleyin. |
| `/connect/*` üzerinde `400` / `503` | HTTPS veya `PublicBaseUrl` gereksinimi | [OAuth uç noktalarının gereksinimleri](#oauth-requirements) bölümüne bakın. |

## Yapılandırma {#configuration}

| Anahtar | Varsayılan | Etki |
|---|---|---|
| `ContextIndex:RemoteMcp:Enabled` | `true` | `/mcp` uç noktasını sunar. |
| `ContextIndex:RemoteMcp:RequestsPerMinute` | `240` | API ve MCP token kovasının hızı. |
| `ContextIndex:RemoteMcp:AllowDynamicClientRegistration` | `false` | `/connect/register` adresinde RFC 7591 uyarınca istemcilerin kendini kaydetmesine izin verir. |
| `ContextIndex:OAuth:Enabled` | `true` | Gömülü yetkilendirme sunucusu ve `/mcp` ile okuma API'sinde OAuth token'ları. |
| `ContextIndex:OAuth:AccessTokenLifetimeMinutes` | `60` | 5–1440. |
| `ContextIndex:OAuth:RefreshTokenLifetimeDays` | `14` | 1–365. |
| `ContextIndex:OAuth:SigningCertificatePath` / `…Password`, `EncryptionCertificatePath` / `…Password` | – | Oluşturulan anahtarların yerine PKCS#12 sertifikaları. |
| `ContextIndex:PublicBaseUrl` | – | Genel adres; issuer değerini ve `<PublicBaseUrl>/mcp` kaynağını sabitler. `AllowedHosts` açıkça belirtilmedikçe merkezi modda OAuth için gereklidir. |
| `ContextIndex:AllowInsecureHttp` | `false` | OAuth uç noktalarında şifrelenmemiş HTTP kabul eder (TLS proxy'de sonlanır). |

Ortam değişkenlerinde `:` yerine `__` kullanılır (örneğin `ContextIndex__RemoteMcp__AllowDynamicClientRegistration=true`). Tüm anahtarlar:
[Yapılandırma başvurusu](../administration/configuration-reference.mdx).

## İlgili sayfalar {#related-pages}

- [Bir kodlama ajanını bağlama](./connect-a-client.md).
- [Araç başvurusu](./tools.md).
- [API Erişimi](../user-guide/api-access.mdx) ve [OAuth istemcileri](../administration/oauth-clients.mdx).
- [HTTP API kimlik doğrulaması](../http-api/authentication.md).
- [Güvenliği sıkılaştırma](../administration/security-hardening.md).

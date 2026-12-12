---
title: Güvenliği sıkılaştırma
description: ContextIndex'i ekip sunucusu olarak çalıştırmak için kontrol listesi – TLS ve proxy'ler, oturum açma, kaynaklar, en az ayrıcalıklı veritabanı rolleri, gizli bilgiler ve anahtar halkası, dış bağlantılar, eklentiler, izleme ve denetim.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

ContextIndex, tek bir makinede varsayılan olarak güvenlidir: Yerel modda yalnızca `127.0.0.1` adresini dinler, güncelleme denetimi
(GitHub Releases API'sine kurulum verisi içermeyen, günde bir istek; varsayılan olarak açıktır ve kolayca kapatılabilir) dışında, bir yönetici
istemediği sürece dış bağlantı kurmaz ve gizli bilgilerini şifreli olarak saklar. **Ekip sunucusuna** (Merkezi mod) başkaları da erişebildiğinden,
birkaç konuda bilinçli karar vermeniz gerekir. Bu sayfa kontrol listesini sunar; bağlantılı sayfalar her bölümü açıklar.

## ContextIndex'in kendiliğinden sağladıkları {#built-in}

| Alan | Yerleşik koruma |
|---|---|
| Ağ | Yerel mod `127.0.0.1:5184` adresine bağlanır ve yalnızca `localhost`, `127.0.0.1` ve `[::1]` değerlerini `Host` adı olarak kabul eder (DNS yeniden bağlama saldırılarına karşı koruma). Merkezi mod ayrıca HSTS, güvenli çerezler ve yalnızca güvenilir proxy'lerden gelen iletilen üst bilgileri kullanır. |
| Yanıtlar | Her sayfada güvenlik üst bilgileri: Content-Security-Policy, `X-Frame-Options: DENY`, `X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer`, `Permissions-Policy`; API ve MCP için `Cache-Control: no-store`; yığın izleri içermeyen hatalar. |
| Hesaplar | En az 12 karakterden oluşan parolalar PBKDF2 ile özetlenir; 5 başarısız oturum açma girişiminden sonra hesap 15 dakika kilitlenir (Yerel modda yerel makineden doğrudan oturum açma girişimlerine hız sınırı uygulanır ancak bu girişimler hesabı hiçbir zaman kilitlemez). Oturumların süresi 8 saattir, kullanımla uzar ve her dakika kullanıcı veritabanına göre denetlenir (`ContextIndex:Security:SessionRevalidationInterval`); dolayısıyla bir kullanıcının devre dışı bırakılması veya rolünün düşürülmesi, bu süre içinde oturumlarını sonlandırır. İsteğe bağlı ikinci faktörler (kimlik doğrulayıcı uygulaması, geçiş anahtarı, e-posta veya SMS ile kod), parolasız geçiş anahtarları ve oturum açma bağlantıları; ikinci faktörü zorunlu kılabilen bir politikayla birlikte sunulur ([Oturum açma yöntemleri](./sign-in-methods)). |
| İlk çalıştırma | Her ilk çalıştırma kurulumu, yalnızca sunucunun konsoluna ve günlüğüne yazdırılan, 30 dakika geçerli olan, özet olarak saklanan ve ilk yönetici oluşturulduğunda silinen tek kullanımlık bir kurulum token'ı gerektirir. Bunu devre dışı bırakan bir ayar yoktur ([Parola kurtarma](./password-recovery#the-setup-token)). |
| Unutulan parolalar | Yerel hesap başına 10 tek kullanımlık kurtarma kodu (özet olarak saklanır), yalnızca e-postanın çalıştığı doğrulandığında e-postayla sıfırlama bağlantısı, yönetici tarafından sıfırlama ve sunucudaki komut satırı. Yanıtlar hiçbir zaman bir hesabın var olup olmadığını belirtmez ([Parola kurtarma](./password-recovery)). |
| Hız sınırları | Oturum açma, kurulum, kurtarma kodları, parola sıfırlama, ikinci adım ve oturum açma bağlantıları: adres başına 5 dakikada 10 deneme; yanlış kurtarma kodları ve ikinci adım kodları için ayrıca hesap başına 15 dakikada 5 deneme. API ve MCP: API anahtarı, kullanıcı veya adres başına bir token kovası (varsayılan olarak dakikada 240). Arayüzdeki aramalar, etki analizleri ve raporlar: kullanıcı başına aynı anda 4 işlem. Reddedilen isteklere `Retry-After` ile birlikte `429` döndürülür. |
| Erişim | İzin verilmedikçe proje erişimi reddedilir ve her sorguda denetlenir; bilinmeyen ve erişimi yasak projeler aynı görünür. API anahtarları, kendileri için `write` veya `admin` kapsamı seçilmedikçe salt okunurdur (yalnızca HTTP API; `admin` yalnızca bir yönetici için); OAuth token'ları salt okunurdur. `mcp:write` yalnızca eklentilerin MCP araçlarının veri değiştirmesine izin verir. |
| Kaynaklar | Nelerin okunacağını yalnızca yöneticiler seçer; kaynak klasörler izin verilen köklerin altında bulunmalıdır; veri dizini her zaman reddedilir. Git, kabuk, etkileşimli istemler veya kimlik bilgisi yardımcıları olmadan çalışır ve depo filtrelerini ya da kancalarını hiçbir zaman çalıştırmaz. |
| Gizli bilgiler | Veritabanı bağlantılarının parolaları, kanal gizli bilgileri ve OAuth anahtarları Data Protection anahtar halkasıyla şifrelenir; bir daha gösterilmez, günlüklere yazılmaz ve tanılama paketlerine hiçbir zaman dahil edilmez. |
| Dış bağlantılar | Harici yapay zekâ hizmetleri kullanılmaz. Dış bağlantılar yalnızca yönetici işlemleri için (sağlama toplamları sabitlenmiş model indirmeleri, uzak Git depoları, etkinleştirildiğinde sohbetin web araması), açık olduğu sürece [güncelleme denetimi](./updates#update-check) için (varsayılan olarak açık: GitHub Releases API'sine kurulum verisi içermeyen, günde bir istek), yapılandırılmış kimlik sağlayıcısı ve bildirim kanalları için ve açık oldukları sürece [anonim kullanım istatistikleri](./usage-statistics) için kurulur (yalnızca sayılar; sayfa raporun tam içeriğini gösterir). |

## Ekip sunucusu için kontrol listesi {#checklist}

### Ağ ve TLS {#network-and-tls}

- **Merkezi modda** çalıştırın: `ContextIndex__DeploymentMode=Central` ([Yerel ve Merkezi mod](./deployment-modes)).
- Yalnızca **HTTPS** üzerinden hizmet verin. TLS bağlantısını bir ters proxy'de (nginx, Traefik, IIS, bulut yük dengeleyicisi) sonlandırın veya Kestrel'e bir sertifika verin
  (`Kestrel:Certificates:Default:Path`).
- Bir proxy arkasında çalıştırırken proxy'yi `ContextIndex__TrustedProxies__0` veya `ContextIndex__TrustedNetworks__0` (CIDR) ayarında belirtin.
  `ContextIndex__AllowInsecureHttp=true` ayarını **yalnızca** proxy, özel bir ağda ContextIndex ile şifrelenmemiş HTTP üzerinden iletişim kuruyorsa kullanın.
- `ContextIndex__PublicBaseUrl` ayarını dışarıdan erişilen adrese ayarlayın. Bu, OAuth issuer değerini ve MCP kaynağını sabitler; bu ayar yoksa bu değerler
  isteğin `Host` üst bilgisinden alınır.
- Diğer ana bilgisayar adlarına yönelik isteklerin reddedilmesi için `AllowedHosts` ayarına sunucunun adlarını (örneğin `contextindex.example.org`) girin.
- Gerekmedikçe sunucuyu internete açmayın; VPN veya dahili ağ, varsayılan kullanım için daha güvenlidir.

### Oturum açma ve erişim {#sign-in-and-access}

- Şirketin kimlik sağlayıcısını kullanın ([Tek oturum açma](./single-sign-on)) ve grupları rollerle eşleştirin (`AdministratorGroups`,
  `MaintainerGroups`). `AutoProvisionUsers` ayarını yalnızca dizinin her üyesinin Okuyucu olarak oturum açmasına izin veriliyorsa açık tutun.
- Yönetici sayısını az tutun, Bakımcılara yalnızca kendi projelerinde *Yönetme* izni verin ve *Okuma* iznini tüm projeler için vermek yerine proje veya grup
  bazında verin ([Kullanıcılar ve Erişim](./users-and-access)).
- Yerel hesaplar için [Oturum açma yöntemleri](./sign-in-methods) altında en azından yöneticiler için ikinci faktörü zorunlu kılın; geçiş anahtarlarını ve
  kimlik doğrulayıcı uygulamalarını tercih edin, daha iyi bir seçenek mümkün olmadıkça SMS'i kapalı tutun. Geçiş anahtarlarının çalışması için bir ana bilgisayar
  adıyla HTTPS üzerinden hizmet verin ve kullanıcılar geçiş anahtarlarını kaydetmeden önce güvenen taraf kimliğini (`PublicBaseUrl` veya `ContextIndex:Passkeys`) ayarlayın.
- Kullanıcıların unuttukları parolaları kendilerinin sıfırlayabilmesi için e-postayı kurup test edin ([Bildirimler](./notifications#e-mail-smtp)) ve kurtarma
  kodlarını kaydetmiş en az iki yönetici bulundurun ([Parola kurtarma](./password-recovery)).
- İlk çalıştırma kurulumunu, ContextIndex'i yükledikten hemen sonra tamamlayın: o zamana kadar sunucu günlüğündeki kurulum token'ı, kurulumun anahtarıdır.
- Kaldırılan grup üyeliklerinin etkili olması için `ContextIndex:Oidc:MaxSessionLifetime` süresini yeterince kısa tutun (varsayılan bir gün).
- `ContextIndex:RemoteMcp:AllowDynamicClientRegistration` ayarını kapalı tutun ve MCP istemcilerini açıkça kaydedin
  ([OAuth istemcileri](./oauth-clients)).
- Kullanıcılardan API anahtarlarına bir sona erme tarihi ve proje kısıtlaması eklemelerini ve bir betiğin bir şey değiştirmesi gerekmedikçe onları salt okunur tutmalarını isteyin
  ([API Erişimi](../user-guide/api-access)).
- [İstemci aracını](./client-agents) yalnızca ihtiyaç duyan kullanıcılar için açın (ilkesinde izin verilen roller, gruplar veya kullanıcılar). Cihaz
  belirteçleri yalnızca araç protokolünde çalışır, her istekte veritabanına karşı denetlenir, her 7 günde bir yenilenir ve yerine yenisi verilmiş bir belirteç
  yeniden kullanılırsa cihazı iptal eder. Kaybolan bir bilgisayarın cihazlarını hemen iptal edin; bir kullanıcıyı silmek tüm cihazlarını iptal eder.

### Kaynaklar {#sources}

- `ContextIndex:AllowedSourceRoots` ayarını yapılandırın: Merkezi modda kökler ayarlanana kadar hiçbir kaynak klasör kabul edilmez. Kullanıcıların
  ana dizinleri yerine klonlar için ayrılmış klasörler kullanın.
- Uzak yansılar için `ContextIndex:Git:AllowedRemoteHosts` ayarıyla ana bilgisayarları kısıtlayın ve
  `ContextIndex:Git:SshCommand` (`ssh -i /keys/deploy_key -o IdentitiesOnly=yes -o BatchMode=yes`) üzerinden bir dağıtım anahtarı kullanın; hiçbir zaman kişisel anahtar kullanmayın.
- `CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES` ayarını kullanmak yerine ContextIndex'i depoların sahibi olan hesapla çalıştırın.
- Çalışma ağacı politikasını *Otomatik* olarak tutun: Merkezi modda bir deponun çalışma ağaçlarını karıştıran projeleri engeller
  ([Ayarlar](./settings#indexing-defaults)).
- İstemci aracı: içerik deposunu (`ContextIndex:ClientAgents:StorageDirectory`) şifreli bir birime koyun ve veri diziniyle birlikte yedekleyin; her çalışanın eşitlenen kaynak kodunu içerir. Her kullanıcının, kullanıcı kimliğinin anahtarlı karmasıyla adlandırılan kendi alanı vardır ve hiçbir istek başka bir kullanıcının ne depoladığını açığa çıkarmaz ([İstemci aracı eşitleme protokolü](../developer-guide/client-agent-protocol#isolation)).

### Veritabanları {#databases}

- Ekip sunucusu için PostgreSQL kullanın ve ContextIndex'e süper kullanıcı yerine kendine ait bir rol verin.
- Proje veritabanları için `CREATEDB` yetkisine sahip bir hazırlık rolü (süper kullanıcı olmayan) ve bu yetkiye sahip olmayan ayrı bir **çalışma zamanı rolü** kullanın
  ([Veritabanı bağlantıları](./database-connections)). ContextIndex, proje veritabanlarını yalnızca çalışma zamanı rolüyle okur ve yazar.
- Veritabanı sunucusuna bağlantıyı şifreleyin: <span class="ci-ui" data-key="TlsMode">SSL/TLS modu</span> için *Zorunlu*,
  <span class="ci-ui" data-key="CertificateValidation">Sertifika doğrulama</span> için *Sertifika yetkilisi ve ana bilgisayar adı* seçeneğini kullanın ve sunucunun kök sertifikası
  sistemin güven deposunda bulunmuyorsa sertifikayı `<data>/certificates` dizinine yerleştirin.
- Bağlantı dizesini bir ortam değişkeninde veya gizli bilgi deposunda tutun; hiçbir zaman sürüm kontrolü altındaki `appsettings.json` dosyasında tutmayın.
- `ContextIndex:Database:Migrations:AutomaticUpgrade` ayarını `Safe` değerinde tutun; böylece PostgreSQL şeması yalnızca bir yedeklemeyi
  onayladıktan sonra yükseltilir.

### Gizli bilgiler ve anahtar halkası {#secrets-and-the-key-ring}

- [Veri dizinine](./data-directory) erişimi hizmet hesabıyla sınırlandırın: bu dizin veritabanını, yansıları ve anahtar halkasını içerir.
- Linux ve macOS'ta anahtar halkasının diskte şifreli tutulması için `ContextIndex:DataProtection:CertificatePath` (PFX) ayarını yapılandırın. Windows'ta
  DPAPI, anahtar halkasını hizmet hesabı için korur; taşıma sırasında bu hesabı koruyun.
- İsteğe bağlı olarak OAuth sunucusuna kendine ait sertifikalar verin (`ContextIndex:OAuth:SigningCertificatePath`,
  `…:EncryptionCertificatePath`).
- `keys/` dizinini veritabanlarıyla birlikte yedekleyin ve yedekleri sunucunun kendisi kadar güvende tutun: yedekler anahtar halkasını içerir.

### Dış bağlantılar {#outbound-connections}

- Ağdan yalıtılmış veya düzenlemelere tabi ortamlar: `ContextIndex:Updates:Allowed=false` (güncelleme denetimi varsayılan olarak açıktır), `ContextIndex:Chat:WebSearchAllowed=false`, kullanım
  istatistikleri kapalı ([Anonim kullanım istatistikleri](./usage-statistics) veya `ContextIndex:UsageStatistics:Endpoint` ayarı boş bir
  değere ayarlanmış) ve `ContextIndex:Models:DownloadBaseUrl` ile `ContextIndex:Chat:DownloadBaseUrl` dahili bir yansıyı işaret ediyor olmalıdır.
- Model indirmelerini güvendiğiniz ana bilgisayarlarla sınırlandırın (`ContextIndex:Chat:AllowedDownloadHosts`).
- Webhook'lar için HTTPS uç noktaları, SMTP için TLS kullanın ([Bildirimler](./notifications)).
- Yerel embedding modellerini çalıştıran ONNX Runtime, resmî derlemelerinde varsayılan olarak Microsoft için kullanım verileri toplar. ContextIndex bunu Linux ve macOS'ta ve CPU çalışma zamanlı Windows derlemelerinde ONNX Runtime başlamadan önce kapatır. Varsayılan Windows derlemesinde (DirectML) böyle bir anahtar yoktur: başlangıç olayı (çalışma zamanı sürümü, CPU, bellek) hâlâ Windows olay izlemeye yazılır; sonraki olaylar kapalıdır.

### Eklentiler {#plugins}

- Hiçbir eklentiye ihtiyacınız yoksa `ContextIndex:Plugins:Enabled` ayarını kapatın (`false`): eklentiler ContextIndex işlemi içinde, onun yetkileriyle çalışır. Yalnızca bir yöneticinin onayladığı eklentiler yüklenir.
- Eklentileri özet değerlerine göre onaylayın ve yayıncılarınızın anahtarlarıyla birlikte `ContextIndex:Plugins:Signing:RequireTrustedSignature=true` ayarını kullanın
  ([Eklentiler](./plugins)).

### İzleme ve denetim {#monitoring-and-audit}

- Yöneticiler için bir bildirim kanalı yapılandırın ve güvenlik olaylarını (oturum açma kilitlenmeleri, yönetimsel değişiklikler)
  etkin tutun ([Bildirimler](./notifications)).
- [Denetim günlüğünü](./security-and-audit) düzenli olarak inceleyin ve *Denetim saklama süresi* ayarını politikanıza göre yapılandırın
  ([Ayarlar](./settings#privacy-and-retention)).
- İhtiyacınız olmadıkça *Arama sorgusu metnini kaydet* ayarını kapalı tutun: sorgular hassas terimler içerebilir.
- ContextIndex'i güncel tutun: güncelleme denetimini açık tutun (varsayılan) veya sürümleri takip edin ([Güncellemeler](./updates)).

## İlgili sayfalar {#related-pages}

- [Yerel ve Merkezi mod](./deployment-modes).
- [Yapılandırma başvurusu](./configuration-reference).
- [Veri dizini](./data-directory).
- [Güvenlik ve Denetim](./security-and-audit).

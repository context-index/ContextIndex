---
title: "ContextIndex başlamıyor"
description: "Web sunucusu başlangıçta kapanıyor veya sayfaya erişilemiyor: portlar, ana bilgisayar adları, veritabanı yükseltmeleri, yapılandırma hataları, veri dizini ve eksik sistem kitaplıkları."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

ContextIndex başlamadığında, nedenini web sunucusunun **günlüğünde** bulabilirsiniz: konsol penceresinde (kapanmaması için bir terminalden başlatın),
systemd günlüğünde (`journalctl -u contextindex`), başlatma aracısının günlük dosyasında veya `docker compose logs contextindex` çıktısında.
Çalışan bir ContextIndex günlüğünü ayrıca `<data>/logs` klasöründe saklar ([yerel günlük deposu](../administration/observability#local-log-store)), ancak erken başarısız olan bir
başlatma orada hiçbir şey bırakmayabilir; bu yüzden önce yukarıdaki çıktılara bakın.

## Sorunsuz bir başlangıcın ilk satırları {#the-first-lines-of-a-healthy-start}

```text
info: ContextIndex.Startup[0]
      ContextIndex data directory: <folder>; database: Sqlite (default); deployment mode: Local
info: Microsoft.Hosting.Lifetime[14]
      Now listening on: http://127.0.0.1:5184
info: Microsoft.Hosting.Lifetime[0]
      Application started. Press Ctrl+C to shut down.
```

İlk satırdaki veri dizinini ve veritabanını kontrol edin: "veri kaybı" bildirimlerinin çoğu, başka bir hesapla veya başka bir
`ContextIndex__DataDirectory` değeriyle çalışan ve bu nedenle başka bir (boş) kurulum gören bir süreçten kaynaklanır. `database:` alanı, sağlayıcıyı ve
seçimin kaynağını belirtir: `default`, `database.json` (kurulum sırasında seçilmiş) veya `configuration`.

## Başlangıçtaki mesajlar {#messages-at-start}

| Günlükteki mesaj | Neden | Çözüm |
|---|---|---|
| *Failed to bind to address http://127.0.0.1:5184: address already in use.* | Başka bir program veya ikinci bir ContextIndex portu kullanıyor. | Bunu durdurun veya `--urls http://127.0.0.1:<port>` (ya da `ASPNETCORE_URLS`) ile başlatın. |
| `The PostgreSQL management database needs an upgrade to this ContextIndex version (…)` | Bir PostgreSQL veritabanında yeni bir sürüm çalıştırılıyor: web sunucusu, yedek olmadan PostgreSQL'i yükseltmez. | [Yedekleyin ve geçiş yapın](../installation/upgrading#postgresql-direct-installation-or-server). |
| `The management database was upgraded by a newer ContextIndex version: …` | Daha yeni bir veritabanında eski bir sürüm başlatıldı. | Daha yeni sürümü başlatın veya [geri alın](../installation/upgrading#rollback). |
| `The database schema needs an upgrade (…), and automatic migrations are disabled (ContextIndex:Database:Migrations:AutomaticUpgrade=Never). Run 'contextindex migrate' first.` | `AutomaticUpgrade=Never`. | `contextindex migrate`. |
| `The configured database contains tables but no ContextIndex migration history. …` | Bağlantı dizesi başka bir uygulamanın veritabanını gösteriyor. | Boş bir veritabanı kullanın. |
| Eksik alan miktarını belirten bir yükseltme hatası | SQLite yükseltmesi doğrulanmış bir yedek gerektiriyor ve diskte yeterli boş alan yok. | Veri dizininin bulunduğu sürücüde (veya yedekleme klasöründe) yer açın, ardından yeniden başlatın. |
| `ContextIndex:Oidc requires Authority and ClientId when enabled.` | Tek oturum açma etkinleştirilmiş ancak yapılandırması eksik. | `ContextIndex:Oidc` yapılandırmasını tamamlayın veya devre dışı bırakın. |
| `ContextIndex:TrustedProxies: '…' is not an IP address.` / `ContextIndex:TrustedNetworks: '…' is not a CIDR network (e.g. 10.0.0.0/8).` | Geçersiz bir proxy girdisi. | Girdiyi düzeltin. |
| `Couldn't find a valid ICU package installed on the system.` | Linux'ta ICU yok. | Dağıtımın ICU paketini yükleyin. |
| *Central mode is serving plain HTTP on a non-loopback address. Use HTTPS or a TLS-terminating reverse proxy (and set ContextIndex:AllowInsecureHttp=true only behind such a proxy).* (kritik, başlatma devam eder) | Merkezi mod bir ağ adresinde HTTP üzerinden dinliyor. | Önüne bir TLS ters proxy yerleştirin; Merkezi modda düz HTTP üzerinden oturum açma çalışmaz. |
| OAuth veren adresinin (issuer) isteğin Host üst bilgisinden alınacağını belirten bir uyarı (Merkezi mod) | Ne `PublicBaseUrl` ne de açıkça belirtilmiş bir `AllowedHosts` değeri ayarlanmış. Bu durumda uzak MCP oturum açma (OAuth) *503* yanıtı verir. | `ContextIndex:PublicBaseUrl` (veya `AllowedHosts`) ayarını yapın ve yeniden başlatın. |

Veri dizinine ilişkin izin hataları (*Access to the path … is denied*), ContextIndex'i çalıştıran hesabın veri dizinine yazamadığı
anlamına gelir: sahipliği ve izinleri düzeltin veya `ContextIndex__DataDirectory` ayarını hesabın sahip olduğu bir klasörü gösterecek şekilde değiştirin.

## Çalışıyor, ancak sayfa açılmıyor {#it-runs-but-the-page-does-not-open}

| Belirti | Neden | Çözüm |
|---|---|---|
| Başka bir bilgisayardan erişirken *This site can't be reached* | Yerel mod yalnızca `127.0.0.1` adresinde dinler. | Makinenin kendisini veya bir SSH tüneli (`ssh -L 5184:127.0.0.1:5184 server`) kullanın ya da bir sunucu kurun ([Dağıtım modları](../administration/deployment-modes)). |
| *400 Bad Request* | Yerel mod ana bilgisayar adı olarak yalnızca `localhost`, `127.0.0.1` ve `[::1]` değerlerini kabul eder. | `http://127.0.0.1:5184` adresini kullanın veya `AllowedHosts` ayarını yapın. |
| Docker: sayfaya erişilemiyor | Port **ana makinenin** `127.0.0.1` adresinde yayımlanır; tasarım gereği başka bir bilgisayardan erişilemez. Ya da kapsayıcı henüz sağlıklı durumda değildir. | `docker compose ps` (sağlık durumu), `docker compose logs contextindex`. |
| Sayfa yükleniyor, ancak bir proxy arkasında etkileşimlere yanıt vermiyor | Proxy, WebSocket bağlantılarını iletmiyor. | WebSocket yükseltmelerini (`Upgrade` ve `Connection` üst bilgilerini) yapılandırın. Bkz. [Linux](../installation/linux#a-team-server-central-mode-behind-a-reverse-proxy). |
| Her sayfa kurulumu gösteriyor | **Bu** veri dizininde ve veritabanında kullanıcı yok. | İlk günlük satırını kontrol edin; bkz. [Oturum açma sorunları → İlk çalıştırma kurulumu](./sign-in-problems#the-first-run-setup). |

`/health` uç noktası oturum açmadan yanıt verir ve izleme ile kapsayıcı sağlık kontrolleri için doğru adrestir.

## İlgili sayfalar {#related-pages}

- [Yükseltme](../installation/upgrading)
- [Windows'ta kurulum](../installation/windows), [Linux](../installation/linux), [macOS](../installation/macos), [Docker](../installation/docker)
- [Veri dizini](../administration/data-directory)

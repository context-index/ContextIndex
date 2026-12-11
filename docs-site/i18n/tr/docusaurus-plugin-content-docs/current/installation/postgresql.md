---
title: "pgvector ile PostgreSQL"
description: "Yönetim veritabanı ve proje veritabanları için PostgreSQL sunucusu kullanımı: sunucu gereksinimleri, CREATEDB yetkisine sahip hazırlık rolü, isteğe bağlı çalışma zamanı rolü, template1 içinde pgvector, TLS, bağlantı bütçesi ve ContextIndex bağlantısının kurulması."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

ContextIndex, verilerini SQLite dosyaları yerine bir PostgreSQL sunucusunda tutabilir. Bu yapılandırma ekip sunucuları, çok sayıda
eşzamanlı kullanıcı ve çok büyük projeler için önerilir: vektörler belleğe yüklenmek yerine bir HNSW diziniyle (pgvector) veritabanında
kalır. Anahtar kelime araması, bulma ve sıralama işlemlerini SQLite ile tamamen aynı şekilde yapar ([PostgreSQL'de anahtar kelime
araması](../administration/database#keyword-search-on-postgresql)); böylece bir proje her ikisinde de aynı sonuçları verir.

PostgreSQL birbirinden bağımsız iki yerde kullanılır:

| Ne | Nerede seçilir | Notlar |
|---|---|---|
| **Yönetim veritabanı** (kullanıcılar, ayarlar, projeler, çalışmalar) | [İlk çalıştırma kurulumunda](../getting-started/first-run-setup#postgresql), yapılandırmayla veya daha sonra Yönetim → Veritabanı altında | Tek veritabanı; varsayılan adı `contextindex`. Daha sonra değiştirilirse boş bir veritabanıyla başlanır. |
| **Proje veritabanları** (her proje için bir tane) | **Yönetim → Veritabanı bağlantıları** altında kayıtlı sunucu; proje bazında proje sihirbazında veya *Veritabanını değiştir* ile | Her proje, bu sunucuda kendine ait bir `ci_<project-id>_<hash>` veritabanı alır. |

Bunları birlikte kullanabilirsiniz: SQLite yönetim veritabanıyla PostgreSQL proje veritabanları veya bunun tersi. İlk çalıştırma kurulumu,
kendisine verilen sunucuyu Veritabanı bağlantıları altına da kaydeder; böylece yeni projeler bu sunucuyu hemen kullanabilir.

## Sunucu gereksinimleri {#server-requirements}

| Gereksinim | Nedeni | Denetleyen |
|---|---|---|
| PostgreSQL **13 veya üzeri** | Şemanın gerektirdiği özellikler | <span class="ci-ui" data-key="CheckServerVersion">PostgreSQL sürümü</span> |
| Sunucuda **pgvector** uzantısının kurulu olması | Vektörler ve bunların HNSW dizini | <span class="ci-ui" data-key="CheckPgvectorAvailable">pgvector kullanılabilir</span> |
| `template1` içinde pgvector etkin olması (veya bir süper kullanıcı ya da pgvector uzantısının güvenilir olarak işaretlenmiş olması) | Yeni bir proje veritabanı pgvector uzantısını etkinleştirebilmelidir; pgvector güvenilir bir uzantı değildir | <span class="ci-ui" data-key="CheckPgvectorInstallable">Yeni veritabanlarında pgvector</span> |
| **CREATEDB** yetkisine sahip bir rol (hazırlık kullanıcısı) | Her proje, bu rolün oluşturduğu ve sahibi olduğu ayrı bir veritabanı alır | <span class="ci-ui" data-key="CheckCreateDatabase">Veritabanı oluşturma ayrıcalığı</span> |
| Yeterli sayıda bağlantı (`max_connections`) | Her ContextIndex süreci bağlantı havuzları tutar | Veritabanı bağlantıları sayfasının *Bağlantılar* bölümü |

Windows, Debian/Ubuntu, Red Hat, macOS, Docker ve yönetilen bulut hizmetlerinde pgvector kurulumu,
[pgvector kullanılamıyor](../troubleshooting/pgvector-not-available#install-pgvector) sayfasında adım adım açıklanır.

## 1. PostgreSQL ve pgvector'ü kurun {#1-install-postgresql-and-pgvector}

| Platform | PostgreSQL | pgvector |
|---|---|---|
| Debian, Ubuntu | [PostgreSQL APT deposundan](https://wiki.postgresql.org/wiki/Apt) `sudo apt install postgresql-17` | `sudo apt install postgresql-17-pgvector` |
| Red Hat, Rocky, Alma, Fedora | [PostgreSQL Yum deposu](https://www.postgresql.org/download/linux/redhat/) | `sudo dnf install pgvector_17` |
| Windows | EDB yükleyicisi | Visual Studio C++ araçlarıyla derleyin ([adımlar](../troubleshooting/pgvector-not-available#windows-edb-installer)) |
| macOS | Homebrew veya Postgres.app | `brew install pgvector`; Postgres.app bunu içerir |
| Docker | `pgvector/pgvector:pg17` görüntüsü (veya başka bir ana sürüm) | dahildir; ContextIndex'in Compose ek yapılandırması her şeyi hazırlar ([Docker](./docker#postgresql-composereleasepostgresyaml)) |
| Yönetilen bulut hizmeti | sağlayıcının PostgreSQL 13+ sürümü | sağlayıcının ayarlarında `vector` uzantısını etkinleştirin |

`17` değerini kullandığınız ana sürümle değiştirin. 13 ve üzerindeki tüm sürümler çalışır; güncel bir sürüm kullanın.

## 2. Rolleri oluşturun {#2-create-the-roles}

Bir süper kullanıcı olarak bağlanın (örneğin `sudo -u postgres psql`) ve şunları çalıştırın:

```sql
-- The provisioning user: creates and owns the project databases and their schema. Not a superuser.
CREATE ROLE contextindex LOGIN CREATEDB PASSWORD 'choose-a-long-password';

-- Optional, recommended: the runtime user for all reads and writes. No CREATEDB.
CREATE ROLE contextindex_runtime LOGIN PASSWORD 'choose-another-long-password';

-- pgvector for every database created from now on (new databases are copies of template1).
\c template1
CREATE EXTENSION IF NOT EXISTS vector;
```

| Rol | Ayrıcalıklar | Kullanım amacı |
|---|---|---|
| Hazırlık kullanıcısı (`contextindex`) | `LOGIN CREATEDB` | Proje veritabanlarını oluşturma, bunların sahibi olma ve şema geçişlerini uygulama (bilgi şeması, her embedding modeli için HNSW dizini). Yönetim veritabanı olarak PostgreSQL kullanıldığında bu veritabanının da sahibidir. |
| Çalışma zamanı kullanıcısı (`contextindex_runtime`, isteğe bağlı) | yalnızca `LOGIN` | Proje veritabanlarındaki tüm okuma ve yazma işlemleri. ContextIndex, her yeni proje veritabanında bu kullanıcıya `CONNECT` (bu yetki `PUBLIC` rolünden geri alınır), tablolarda `SELECT, INSERT, UPDATE, DELETE` ve dizilerde `USAGE, SELECT` yetkilerini verir; bunlar varsayılan ayrıcalıklar olarak da tanımlanır. DDL yetkisi yoktur. |

Çalışma zamanı kullanıcısı yoksa hazırlık kullanıcısı her şeyi yapar. Bir süper kullanıcı da hazırlık kullanıcısı olarak kullanılabilir; ancak bu durumda denetimde
<span class="ci-ui">'postgres' bir süper kullanıcı (yalnızca CREATEDB yetkisine sahip bir rol yeterlidir ve daha güvenlidir).</span> yazısı görünür. ContextIndex hiç kimseye
`CREATEDB` veya süper kullanıcı yetkileri vermez.

## 3. Bağlantıya izin verin {#3-allow-the-connection}

ContextIndex, PostgreSQL'den farklı bir makinede çalışıyorsa:

```ini title="postgresql.conf"
listen_addresses = '*'          # or the server's address
ssl = on                        # with ssl_cert_file and ssl_key_file
```

```text title="pg_hba.conf"
# TYPE   DATABASE  USER                               ADDRESS          METHOD
hostssl  all       contextindex,contextindex_runtime  10.0.0.20/32     scram-sha-256
```

Her proje yeni bir veritabanı (`ci_…`) oluşturduğu ve denetimler ayrıca `postgres` bakım veritabanına
ve `template1` veritabanına bağlandığı için `all` değeri gereklidir. Ardından PostgreSQL yapılandırmasını yeniden yükleyin (`SELECT pg_reload_conf();`).

## 4. TLS {#4-tls}

| Mod | Anlamı |
|---|---|
| <span class="ci-ui" data-key="TlsRequire">Zorunlu</span> | Şifreli. Sertifika doğrulaması <span class="ci-ui" data-key="ValidateFull">Sertifika yetkilisi ve ana bilgisayar adı</span> (varsayılan), <span class="ci-ui" data-key="ValidateCa">Sertifika yetkilisi</span> veya <span class="ci-ui" data-key="ValidateNone">Yok (yalnızca şifrele)</span> olabilir. |
| <span class="ci-ui" data-key="TlsPrefer">Tercih et (sunulduğunda TLS)</span> | Sunucu TLS sunuyorsa şifreli; sertifika doğrulanmaz. |
| <span class="ci-ui" data-key="TlsDisable">Devre dışı (şifresiz)</span> | TLS kullanılmaz. Yalnızca aynı makinede veya bir Docker ağı içinde. |

Kendi sertifika yetkilinizden alınmış bir sunucu sertifikası için kök sertifikayı (`.crt`, `.pem` veya `.cer`),
[veri dizininin](../administration/data-directory) `certificates` klasörüne koyun ve <span class="ci-ui" data-key="RootCertificate">Kök sertifika</span>
olarak seçin. Aksi takdirde işletim sisteminin güven deposu kullanılır. İlk çalıştırma kurulumu, işletim sisteminin güven deposuna karşı tam doğrulamayla
üç modu sunar; kök sertifika daha sonra Veritabanı bağlantıları altında seçilebilir.

## 5. ContextIndex'i bağlayın {#5-connect-contextindex}

### İlk çalıştırma kurulumunda {#in-the-first-run-setup}

<span class="ci-ui" data-key="SetupUsePostgres">Bunun yerine PostgreSQL kullan</span> seçeneğini seçin; ana bilgisayarı, portu, hazırlık kullanıcısını, parolasını, yönetim
veritabanının adını ve TLS modunu girin, ardından <span class="ci-ui" data-key="SetupUsePostgresSubmit">Test et ve PostgreSQL kullan</span> seçeneğini seçin. Her alan ve denetim,
[İlk çalıştırma kurulumu](../getting-started/first-run-setup#postgresql) sayfasında açıklanır.

### Yapılandırmayla {#by-configuration}

Otomatik dağıtımlar veya kapsayıcı dağıtımları için yönetim veritabanını ortam değişkenlerinde ayarlayın:

```bash
ContextIndex__Database__Provider=PostgreSql
ContextIndex__Database__ConnectionString="Host=db.example.org;Port=5432;Database=contextindex;Username=contextindex;Password=<password>;SSL Mode=VerifyFull;Maximum Pool Size=20"
```

Bağlantı dizesi Npgsql biçimini kullanır. Veritabanı mevcut değilse ilk başlatmada şema geçişleri tarafından oluşturulur.
Bu durumda yapılandırma, kurulum sayfasından ve Yönetim → Veritabanı ayarlarından önceliklidir. Parolayı depodaki bir dosyada değil,
ortam değişkenlerinde veya bir gizli bilgi deposunda tutun. CLI aynı ortam değişkenlerini okur.

### Proje veritabanları: Veritabanı bağlantıları {#project-databases-database-connections}

**Yönetim → Veritabanı bağlantıları** altında, kurulumun tek PostgreSQL bağlantısı şu alanlara sahiptir:

| Alan | Varsayılan | Anlamı |
|---|---|---|
| <span class="ci-ui" data-key="HostOrIp">Ana bilgisayar adı veya IP adresi</span> | – | Sunucu |
| <span class="ci-ui" data-key="Port">Port</span> | 5432 | 1 ile 65535 arası |
| <span class="ci-ui" data-key="ProvisioningUser">Hazırlık kullanıcısı</span> | – | <span class="ci-ui" data-key="ProvisioningUserHint">CREATEDB gerektirir; proje veritabanlarının ve şemalarının sahibidir.</span> |
| <span class="ci-ui" data-key="Password">Parola</span> | – | <span class="ci-ui" data-key="PasswordRequiredHint">Şifrelenmiş olarak saklanır; bir daha asla gösterilmez.</span> Düzenleme sırasında boş bırakılırsa kayıtlı parola korunur. |
| <span class="ci-ui" data-key="RuntimeUser">Çalışma zamanı kullanıcısı (önerilir)</span> | boş | <span class="ci-ui" data-key="RuntimeUserHint">Tüm okuma ve yazma işlemleri için CREATEDB yetkisi olmayan kısıtlı bir rol; boş = hazırlık kullanıcısı.</span> |
| <span class="ci-ui" data-key="RuntimePassword">Çalışma zamanı parolası</span> | – | Çalışma zamanı kullanıcısı girildiğinde etkinleşir |
| <span class="ci-ui" data-key="TlsMode">SSL/TLS modu</span> | Zorunlu | <span class="ci-ui" data-key="TlsModeHint">Ağ üzerinden erişilen sunucular için TLS zorunlu tutun.</span> |
| <span class="ci-ui" data-key="CertificateValidation">Sertifika doğrulama</span> | Sertifika yetkilisi ve ana bilgisayar adı | Yalnızca Zorunlu modunda |
| <span class="ci-ui" data-key="RootCertificate">Kök sertifika</span> | İşletim sisteminin güven deposu | `certificates` klasöründeki dosyalar |
| <span class="ci-ui" data-key="ConnectionTimeout">Bağlantı zaman aşımı</span> | 15 s | 1 ile 300 s arası |
| <span class="ci-ui" data-key="MaintenanceDatabase">Bakım veritabanı</span> | `postgres` | <span class="ci-ui" data-key="MaintenanceDatabaseHint">Sunucu düzeyindeki denetimler ve CREATE DATABASE için kullanılır (genellikle postgres).</span> |

<span class="ci-ui" data-key="TestConnection">Bağlantıyı test et</span> on bir denetim çalıştırır ve sunucuda hiçbir şeyi değiştirmez. <span class="ci-ui" data-key="AllowProvisioningProbe">Bir hazırlık testine izin ver</span>
ayrıca geçici bir `ci_probe_…` veritabanı oluşturur, pgvector uzantısını etkinleştirir, bir tablo kullanır (çalışma zamanı kullanıcısı olarak)
ve geçici veritabanını tekrar kaldırır. <span class="ci-ui" data-key="SaveChanges">Değişiklikleri kaydet</span> (bir değişiklikten sonra beliren kaydetme çubuğunda) önce test eder ve CREATEDB yetkisi olmayan bir hazırlık kullanıcısını kaydetmeyi reddeder.
Her denetim ve mesaj ile bunların çözümleri: [PostgreSQL bağlantı denetimleri başarısız oluyor](../troubleshooting/postgresql-connection). Sayfanın
kendisi: [Veritabanı bağlantıları](../administration/database-connections).

Ardından aynı sayfanın *Yeni projeler* bölümünde yeni projeler için varsayılan olarak PostgreSQL seçin veya proje
sihirbazında proje bazında seçin (<span class="ci-ui" data-key="KnowledgeDatabase">Bilgi veritabanı</span>).

## Bağlantı bütçesi {#the-connection-budget}

Her ContextIndex sürecinin (web sunucusu, her CLI komutu ve her yerel MCP sunucusu) kendi bağlantı havuzları vardır:

| Havuz | Varsayılan boyut |
|---|---|
| Yönetim veritabanı | Bağlantı dizesinde bir değer ayarlanmadıkça Npgsql'nin varsayılan **en fazla havuz boyutu olan 100** |
| Proje veritabanları | `PostgresMaxOpenDatabases` (14) × (`PostgresMaxPoolSizePerDatabase` (5) + çalışma zamanı kullanıcısı varsa şema sahibi için 1) = süreç başına **84** (çalışma zamanı kullanıcısı yoksa 70) |

PostgreSQL varsayılan olarak 100 bağlantı kabul eder (`max_connections`); bunların 3 tanesi süper kullanıcılar için ayrılmıştır. Birden fazla süreç bu sınırı
aşabilir; bu durumda yeni bağlantılar `sorry, too many clients already` hatasıyla başarısız olur. Veritabanı bağlantıları sayfası, yapılandırmanızın en kötü durumunu
*Bağlantılar* bölümünde (<span class="ci-ui" data-key="DbConnBudgetExceeded">Sunucunun bağlantıları tükenebilir</span>) ve yapılması gereken değişiklikleri gösterir:

- yönetim veritabanının bağlantı dizesinde `Maximum Pool Size=20` (veya benzer bir değer) ayarlayın;
- `ContextIndex:Storage:PostgresMaxPoolSizePerDatabase` veya `ContextIndex:Storage:PostgresMaxOpenDatabases` değerini düşürün;
- sunucudaki `max_connections` değerini artırın (Docker Compose ek yapılandırması bunu 200 olarak ayarlar) veya önüne PgBouncer gibi bir bağlantı havuzlayıcısı koyun;
- aynı anda sunucuya bağlanan ContextIndex süreçlerinin sayısını azaltın.

## Yükseltmeler ve yedeklemeler {#upgrades-and-backups}

- ContextIndex **PostgreSQL veritabanlarını yedeklemez**. Yönetim veritabanını ve her proje veritabanını (`ci_…`), `pg_dump` ile (veya platformunuzun yedekleme ya da belirli bir zamana
  geri yükleme olanaklarıyla) yedekleyin.
- Web sunucusu varsayılan olarak bir PostgreSQL veritabanının şemasını yükseltmeyi **reddeder**. Yedek alın, ardından yeni sürümle
  `contextindex migrate --confirm-backup` komutunu çalıştırın. Bkz. [Yükseltme](./upgrading#postgresql-direct-installation-or-server).
- **Bilgi şeması sürüm 2** (SQLite ile tamamen aynı bulma ve sıralama işlemlerini yapan anahtar kelime araması) de bu onaylı yükseltmeyi gerektirir:
  `contextindex migrate --confirm-backup`. Bu adım yalnızca iki sütun ekler; mevcut parçalar arka planda doldurulur ve
  arama bu süreç boyunca çalışır. Bkz. [PostgreSQL'de anahtar kelime araması](../administration/database#keyword-search-on-postgresql).
- Veri dizinindeki anahtar halkası kayıtlı parolaların şifresini çözer: veritabanı dökümleriyle birlikte bunu da yedekleyin. Bkz.
  [Yedekleme ve geri yükleme](./backup-and-restore#postgresql).

## İlgili sayfalar {#related-pages}

- [pgvector kullanılamıyor](../troubleshooting/pgvector-not-available)
- [PostgreSQL bağlantı denetimleri başarısız oluyor](../troubleshooting/postgresql-connection)
- [Docker ve Docker Compose](./docker)
- [Veritabanı bağlantıları](../administration/database-connections) ve [Veritabanı](../administration/database)

---
title: "Yükseltme"
description: "ContextIndex'i yeni bir sürüme yükseltme: uygulamadan veya manuel olarak, geçiş politikası, yedekler, her kurulum türü için prosedür, Docker'da PostgreSQL rol aktarımı, geri alma, kesintiye uğrayan yükseltmeler ve tüm ret mesajları."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Bir yükseltme **programı** değiştirir ve **verileri** korur. Yeni sürüm, gerektiğinde veritabanlarının şemasını yükseltir,
ancak bunu hiçbir zaman yedek olmadan yapmaz: SQLite veritabanları otomatik olarak yedeklenir ve doğrulanır; PostgreSQL veritabanlarını
önce sizin yedeklemeniz gerekir. Sürüm düşürme hiçbir zaman denenmez: eski bir sürüm, daha yeni bir sürümün yükselttiği veritabanını reddeder.

## Her yükseltmeden önce {#before-every-upgrade}

1. Elle uygulanması gereken adımlar için **sürüm notlarını okuyun** (arşivdeki `CHANGELOG.md` veya arayüzün gezinme menüsündeki **Sürüm notları**).
2. **Nelerin değişeceğini görün:** **yeni** sürümün CLI aracıyla,

   ```bash
   contextindex migrate status
   ```

   ```text
   ContextIndex <version>
   Management database (Sqlite): upgrade required
     applied migrations: <n>, latest known: <migration>
     pending: <migration>, <migration>
   ```

   Durum, `up to date`, `upgrade required`, `new (not initialized)` veya `NEWER than this version` değerlerinden biridir (son durumda çıkış kodu
   2 olur: veritabanı daha yeni bir sürüme aittir). Yönetim veritabanı güncelse komut, bilgi şeması sürümü eski olan proje
   veritabanlarını da listeler.
3. **Yedekleyin**: SQLite için `contextindex backup`; PostgreSQL için `pg_dump`. Bkz. [Yedekleme ve geri yükleme](./backup-and-restore).

## Geçiş politikası {#the-migration-policy}

Şemayı yalnızca iki süreç değiştirir: başlatılırken **web barındırıcısı** ve `contextindex migrate`. Diğer tüm komutlar ve yerel MCP
sunucusu, eski şemalı bir veritabanında çalışmayı reddeder.

| Süreç | Yeni, boş veritabanı | Mevcut veritabanı, eski şema | Daha yeni bir sürümün veritabanı |
|---|---|---|---|
| Web barındırıcısı, `AutomaticUpgrade=Safe` (varsayılan) | oluşturulur | SQLite: doğrulanmış bir yedekten sonra yükseltilir. PostgreSQL: yönergelerle birlikte **reddedilir** | reddedilir |
| Web barındırıcısı, `AutomaticUpgrade=Always` | oluşturulur | yükseltilir; PostgreSQL için ContextIndex tarafından yedek alınmaz (sizin sorumluluğunuzdadır, günlüğe kaydedilir) | reddedilir |
| Web barındırıcısı, `AutomaticUpgrade=Never` | reddedilir (`migrate` komutunu çalıştırın) | reddedilir (`migrate` komutunu çalıştırın) | reddedilir |
| `contextindex migrate` | oluşturulur | SQLite: doğrulanmış bir yedekten sonra yükseltilir (yedeklemeyi atlamak için `--skip-backup`). PostgreSQL: `--confirm-backup` gerektirir | reddedilir |
| Diğer CLI komutları (`index`, `search`, `projects`, `setup-admin`, `models`, `info`, …) | oluşturulur | **reddedilir** | reddedilir |
| Yerel MCP sunucusu (`contextindex mcp`) | **reddedilir** | **reddedilir** | reddedilir |

Ayar anahtarı `ContextIndex:Database:Migrations:AutomaticUpgrade` (ortam değişkeni
`ContextIndex__Database__Migrations__AutomaticUpgrade`) şeklindedir. Aynı bölümde iki anahtar daha vardır: `BackupDirectory` (varsayılan
`<data>/backups`) ve `LockTimeoutSeconds` (varsayılan `120`; başka bir süreç şemayı değiştirirken bir sürecin ne kadar bekleyeceği).

**Yükseltme nasıl çalışır:**

1. Şema durumu okunur. Bu sürümün tanımadığı (daha yeni bir sürümün yazdığı) geçişler tüm süreçleri durdurur.
2. Kilit alınır (SQLite: `<database>.schema.lock` kilit dosyası; PostgreSQL: danışma kilidi). Diğer süreçler bekler.
3. SQLite: veritabanının, anahtar halkasının ve `database.json` dosyasının tutarlı bir kopyası
   `<backups>/<timestamp>-pre-upgrade-<version>/` konumuna önce `.partial` olarak yazılır, doğrulandıktan sonra (bütünlük denetimi ve geçiş
   geçmişi) yeniden adlandırılır. Diskte yeterli boş alan olmadığında da **doğrulanmış bir yedek olmadan yükseltme çalışmaz**; hata mesajı ne kadar alan gerektiğini belirtir.
4. Daha önce sonlandırılmış bir yükseltmeden kalan geçiş kilidi kaldırılır.
5. Geçişler, her biri kendi işlemi içinde uygulanır ve sonuç denetlenir.

**Proje veritabanları** açıldıklarında aynı kurallara uyar: eski bir bilgi şeması yalnızca web barındırıcısı veya
`contextindex migrate` tarafından yükseltilir (SQLite dosyaları `<data>/projects/backups/` konumuna kopyalandıktan sonra, PostgreSQL veritabanları ise yalnızca `--confirm-backup` veya
`AutomaticUpgrade=Always` ile); her veritabanı tek bir işlem içinde yükseltilir. Daha yeni bir sürümün proje veritabanı yalnızca o projeyi kullanılamaz duruma getirir;
hiçbir zaman değiştirilmez.

### Bilgi şeması sürüm 5: bağlantılı projelere ilişkiler {#knowledge-schema-version-5}

Bilgi şemasının güncel sürümü 5'tir. Her proje veritabanındaki (ve yönetim veritabanının paylaşılan bilgi tablolarındaki) ilişkilere
`target_project_id` sütununu ekler: çözümleyiciler bir ilişkinin işaret ettiği bağlantılı projeyi belirtebilir
(eklenti API'si 1.7, [çözümleyiciler](../developer-guide/analyzers#dropped-relations)). Mevcut ilişkilerde sütun boş kalır ve ilişkiler değişmez.

SQLite proje veritabanları yedek kopya alınmadan, PostgreSQL proje veritabanları `--confirm-backup` olmadan yükseltilir. Yönetim veritabanı
[olağan kurallara](#the-migration-policy) uyan bir geçiş (`KnowledgeSchemaV5`) alır.

### Bilgi şeması sürüm 4: büyük projelerde daha hızlı aramalar {#knowledge-schema-version-4}

Bilgi şemasının 4. sürümü her proje veritabanına (ve yönetim veritabanının paylaşılan bilgi tablolarına) büyük projelerin
hızlı aramalar için ihtiyaç duyduğu dizinleri ekler:

- `ix_kn_entities_name_rank` (SQLite ve PostgreSQL): ada göre varlık aramaları (`find_entities`; API, CLI ve sohbetteki varlık araması)
  adaylarını dizin içinde eşleştirir ve sıralar, yalnızca döndürdükleri varlıkları okur. 900.000 varlığı olan bir projede bir arama artık
  her varlığı okumaz.
- `ix_kn_chunks_document_hash` (SQLite): belge filtreleri (türler, yol öneki, dal) içeren anlamsal veya hibrit bir arama, filtreleri
  geçen parçaları metinlerini okumadan bulur.
- `ix_kn_entities_name_trgm` (PostgreSQL, `pg_trgm` uzantısının oluşturulabildiği yerlerde; bu uzantı PostgreSQL'in standart contrib
  modüllerinden biridir): varlık adlarında alt dize aramaları bir trigram dizini kullanır. Uzantı yoksa veya onu oluşturma yetkisi yoksa
  adım yine başarılı olur ve ad aramaları adları eskisi gibi tarar.

Bu adım **yalnızca dizin ekler** ve hiçbir veriyi değiştirmez: SQLite veritabanları yedek kopya olmadan, PostgreSQL proje veritabanları
`--confirm-backup` olmadan yükseltilir (varsayılan `AutomaticUpgrade=Safe` ayarıyla da). Dizinler, yeni sürüm bir proje veritabanını
açtığında bir kez oluşturulur: küçük projelerde saniyeler, 500.000 parçalı bir projede yaklaşık bir dakika sürer. Bir veritabanı
yükseltilene kadar (stdio MCP sunucusu hiçbir zaman yükseltme yapmaz) aramalar eskisi gibi çalışır, yalnızca daha yavaştır.

### Bilgi şeması sürüm 3: daha hızlı proje istatistikleri {#knowledge-schema-version-3}

Bilgi şemasının sürüm 3'ü her proje veritabanına (ve yönetim veritabanının paylaşılan bilgi tablolarına) iki dizin ekler; proje
istatistikleri (türe göre belgeler ve boyutları, kesinlik derecesine göre ilişkiler) artık tablo satırlarından değil bu dizinlerden okunur:
bir milyon ilişkisi olan bir projede *Dizinleme* sayfası, Genel Bakış ve proje listeleri bu sayılar için artık onlarca saniye beklemez.

- Bu adım **yalnızca dizin ekler** ve hiçbir veriyi değiştirmez: SQLite veritabanları yedek kopya olmadan, PostgreSQL proje veritabanları
  `--confirm-backup` olmadan yükseltilir (varsayılan `AutomaticUpgrade=Safe` ayarıyla da).
- Dizinler, yeni sürüm bir proje veritabanını açtığında bir kez oluşturulur: küçük projelerde saniyeler, bir milyon ilişkisi olan bir
  projede yaklaşık yarım dakika sürer. Bu sırada o projenin aramaları ve istatistikleri bekler.

### Bilgi şeması sürüm 2: PostgreSQL'de anahtar kelime araması {#knowledge-schema-version-2}

Bilgi şemasının sürüm 2'si yalnızca **PostgreSQL** proje veritabanlarını (ve bir
PostgreSQL yönetim veritabanının paylaşılan bilgi tablolarını) değiştirir: buradaki anahtar kelime araması artık tam olarak SQLite gibi metni token'lara ayırır ve sonuçları sıralar (FTS5 token'ları ve BM25); bkz.
[PostgreSQL'de anahtar kelime araması](../administration/database#keyword-search-on-postgresql).

- **PostgreSQL** için her zamanki onaylı yükseltme gerekir: [aşağıda](#postgresql-direct-installation-or-server) açıklandığı gibi yedekleyin, ardından `contextindex migrate --confirm-backup` komutunu çalıştırın (veya
  `AutomaticUpgrade=Always` ayarını kullanın). O zamana kadar web barındırıcısı eski
  veritabanlarını reddeder ve önceki sürüm çalışmaya devam eder.
- Bu adım yalnızca **iki sütun ekler**; bu nedenle hızlıdır ve uzun süreli kilit almaz. Ardından sunucu, mevcut parçaları arka planda,
  işlem başına 1.000 parça olacak şekilde doldurur ve yeni dizini eşzamanlı olarak oluşturur. Arama tüm bu süreç boyunca çalışır: anahtar kelime araması,
  geriye dönük doldurma tamamlanana kadar önceki sütunu kullanmaya devam eder. Kesintiye uğrayan geriye dönük doldurma, hâlâ boş olan parçalardan devam eder.
- **SQLite** veritabanları herhangi bir değişiklik ve yedek kopyası olmadan sürüm 2'yi kaydeder.
- pgvector dışında bir uzantı gerekmez.

### Analizci değişiklikleri: Tree-sitter {#tree-sitter-re-analysis}

Yeni bir analizci sürümü içeren yükseltme, projenin bir sonraki çalışmasında o analizcinin dosyalarını yeniden analiz eder (analizci sürümü,
her belgenin parmak izinin bir parçasıdır); elle herhangi bir işlem yapılması gerekmez ve varlık anahtarları aynı kalır; böylece bağlantılar, kaydedilmiş aramalar ve MCP
istemcileri çalışmaya devam eder.

- **Tree-sitter (ilk sürüm):** TypeScript, JavaScript, Python, Java ve Go dosyaları sözdizimi ağaçlarıyla analiz edilir ve çağrıları
  grafa eklenir ([Analizciler: Tree-sitter](../developer-guide/analyzers#tree-sitter)). Bir sonraki çalışma bu dosyaları bir kez daha analiz eder
  ve her kaynak klasörün çağrı grafını oluşturur; yanlışlıkla dosya düzeyinde bildirilen yerel işlevler kaybolur. Başka hiçbir şey
  yeniden analiz edilmez.
- **Tüm diller için Tree-sitter** (`tree-sitter` ve `tree-sitter-calls` analizcileri 1.1.0, yapısal analizci `code` 1.1.0): Rust,
  PHP, Ruby, C, C++, Scala, kabuk betikleri ve Vue ile Svelte bileşenlerinin betikleri de sözdizimi ağaçlarıyla analiz edilir;
  Haskell (`.hs`) ve Julia (`.jl`) ise yeni eklenen dillerdir. Bir projenin bir sonraki çalışması, yapısal olarak analiz edilmeye devam eden dillerdekiler
  (Kotlin, Swift, PowerShell, Lua, ...: iç içe genel türler ve ek açıklama düzeltmeleri) de dahil olmak üzere her kod dosyasını bir kez daha analiz eder; yapılandırma dosyaları,
  belgeler, C#, SQL ve Dart parmak izlerini korur. Yalnızca satır kalıplarındaki hatalar nedeniyle bulunan bildirimler (dizelerin içindekiler,
  yerel işlevler) kaybolur ve kalıpların kaçırdığı metotlar görünür. Varsayılanların 5. revizyonu, kaydedilmiş
  kod uzantılarına `.hs` ve `.jl` uzantılarını bir kez ekler (bir yöneticinin bu sürümle kaydettiği liste tekrar değiştirilmez); böylece bir kod klasörünün bir sonraki çalışması,
  Haskell ve Julia dosyalarını da dizinler. Dokuz yeni dilbilgisi nedeniyle sürüm arşivlerinin sıkıştırılmış boyutu platform başına yaklaşık 4 ila 5 MB artar.
- **Önceki analizi korumak için** web barındırıcısı ve CLI için `CONTEXTINDEX_TREE_SITTER=0` ayarını yapın (bu durumda bir sonraki çalışma bu
  dosyaları yapısal olarak bir kez daha analiz eder). *Yönetim → Eklentiler → Desteklenen diller* geçerli düzeyi gösterir
  ([Eklentiler](../administration/plugins#supported-languages)).

## Uygulamadan {#from-the-application}

Doğrudan bir kurulum (Windows hizmeti, systemd hizmeti, launchd arka plan hizmeti veya aracısı olarak ya da bir konsolda çalışan, çıkarılmış bir sürüm arşivi) daha
yeni bir sürümü kendisi kurabilir: **Yönetim → Güncellemeler**, <span class="ci-ui" data-key="UpdInstButton">Güncellemeyi kur</span>, ardından
<span class="ci-ui" data-key="UpdInstRestart">Yeniden başlat ve kur</span> (veya `contextindex updates install <version>` ve `contextindex updates install-restart`).
Aşağıdaki manuel prosedürle aynı kuralları otomatik olarak izler:

| Manuel adım | Uygulama içi kurulum |
|---|---|
| İndirmeyi doğrulayın | `SHA256SUMS.txt` dosyasına ve GitHub'ın özetine karşı SHA-256, ardından her iki yeni programın bu makinede deneme amaçlı başlatılması. |
| Eski sürümün yanına kurun, asla üzerine değil | Kurulumun yanında `<folder>.update-<version>` klasörüne çıkarılır (Linux/macOS bağlantı yapısı: `contextindex-<version>-<rid>` ve `current` bağlantısı). |
| Yedek alın | Yeni sürüm, yükseltmeden önce SQLite'ı yedekler (doğrulanmış); PostgreSQL için sizin `pg_dump` yedeğiniz ve <span class="ci-ui" data-key="UpdInstConfirmBackup">Tüm PostgreSQL veritabanlarını yedekledim (pg_dump)</span> onayı gerekir. |
| Durdurun, hizmeti yeni klasöre yönlendirin, başlatın | Tek bir yeniden başlatma: klasörler hiçbir ContextIndex işlemi çalışmazken değiştirilir (Windows: işlem sona erdikten sonra bir PowerShell yardımcısı); yeni sürümü hizmet yöneticisi (çıkış kodu 75) veya ContextIndex başlatır. |
| Eski klasörü geri dönüş yolu olarak saklayın | `<folder>.previous-<version>` olarak saklanır; yeni sürüm başlamazsa, yükselttiği SQLite veritabanı dahil **otomatik geri alma**. |

Neye ihtiyaç duyduğu ve hiçbir zaman kendiliğinden ne yapmadığı: sunucunun hesabı kurulumun yanında klasör oluşturup yeniden
adlandırabilmeli ve hizmet yöneticisi işlemi yeniden başlatmalıdır. Varsayılan sıkılaştırılmış systemd birimi `/opt` dizinini salt okunur tutar ve
`C:\Program Files` altındaki bir Windows hizmeti oraya yazamaz; bu nedenle sayfa neyin eksik olduğunu açıklar ve bir yöneticinin
çalıştırabileceği komutları ya da aşağıdaki manuel komutları gösterir. ContextIndex izinleri veya hizmetleri hiçbir zaman kendisi değiştirmez.
Ayrıntılar, tüm durumlar ve mesajlar: [Güncellemeler: Güncelleme kurma](../administration/updates#installing-an-update).

Kapsayıcılar hiçbir zaman uygulamadan güncellenmez: aşağıdaki [Docker](#docker) bölümüne bakın.

## Kurulum paketleri (MSI, pkg, deb, rpm) {#installer-packages}

Bir kurulum paketiyle yapılan kurulumun program dosyaları paket yöneticisine aittir. Uygulama içi güncelleyici bunların yerini almaz:
**Yönetim → Güncellemeler** bunun yerine komutu gösterir ([Güncellemeler](../administration/updates)).

**1. Yedekleyin.** Paket hizmetin veri dizinini hiçbir zaman değiştirmez, ancak geri dönüş yolunuz yedektir
([Yedekleme ve geri yükleme](./backup-and-restore)).

**2. İndirin:** yeni sürümün paketini indirin ve denetleyin ([İndirmeyi doğrulama](./verify-download)).

**3. Kurun:** ilk kurulumdaki komutun aynısıyla:

```powershell
# Windows (elevated PowerShell)
msiexec /i contextindex-0.9.0-beta.4-win-x64.msi
```

```bash
# macOS
sudo installer -pkg contextindex-0.9.0-beta.4-osx-arm64.pkg -target /
# Debian, Ubuntu
sudo apt install ./contextindex-0.9.0-beta.4-linux-x64.deb
# Fedora, RHEL and compatible
sudo dnf install ./contextindex-0.9.0-beta.4-linux-x64.rpm
```

Kurulum programı programı değiştirir ve hizmeti yeniden başlatır (durdurduğunuz bir hizmet Debian, Ubuntu ve RPM sistemlerinde durmuş kalır). Debian ve RPM sistemlerinde
paket sürümünde `0.9.0-beta.4` gibi bir ön sürüm `0.9.0~beta.4` olarak yazılır; Windows paketi bunu `0.9.201` olarak eşler.

**4. Denetleyin.** Yeni web sunucusu başlarken veritabanlarını yükseltir ([geçiş ilkesi](#the-migration-policy)); `contextindex migrate status`
durumu önceden gösterir.

Daha eski bir paket sürüm düşürmedir: MSI bunu reddeder ve eski bir sürüm, daha yeni bir sürümün yükselttiği bir veritabanını reddeder
(önce yedeği geri yükleyin, bkz. [Geri alma](#rollback)).

## SQLite ile doğrudan kurulum {#direct-installation-with-sqlite}

Bu, varsayılan yerel kurulumdur (Windows, Linux, macOS).

1. ContextIndex'i **durdurun**: web barındırıcısını ve aynı veri dizinini kullanan tüm `contextindex` komutlarını veya MCP sunucularını (kodlama ajanınızın oturumunu kapatın).
2. **Yedekleyin** (önerilir; web barındırıcısı da kendi yükseltme öncesi yedeğini oluşturur): `contextindex backup`.
3. **Yeni sürümü eski sürümün yanına kurun**: arşivi yeni bir klasöre çıkarın. Hiçbir zaman çalışan
   kurulumun üzerine çıkarmayın.
4. **Her şeyi yeni klasöre yönlendirin**: zamanlanmış görevi, Windows hizmetini (`sc.exe config ContextIndex binPath= …`, bkz.
   [Hizmet olarak çalıştırma](../administration/running-as-a-service.md#windows-service)), systemd biriminin `current` bağlantısını veya başlatma aracısını; CLI aracının `PATH` girdisini veya sembolik
   bağlantısını; MCP istemci yapılandırmanızdaki komutu. CLI aracını [.NET aracı](../cli/index.md#net-tool) olarak kullanıyorsanız yeni sürümün paketlerinden (kendi klasörlerine indirilmiş olarak)
   aynı sürüme güncelleyin:
   `dotnet tool update -g ContextIndex.Cli --version <new version> --source <folder>`. Araç ve web barındırıcısı aynı sürümde olmalıdır:
   daha eski veya daha yeni bir CLI veritabanını reddeder.
5. **Yeni web barındırıcısını başlatın.** Veritabanlarını yedekler, doğrular ve yükseltir; bunu günlüğe kaydeder:

   ```text
   info: ContextIndex.Infrastructure.Persistence.SchemaMigrator[0]
         Verified pre-upgrade backup: <data>/backups/<yyyyMMddTHHmmssZ>-pre-upgrade-<version>
   info: ContextIndex.Infrastructure.Persistence.SchemaMigrator[0]
         Applying <n> database migration(s): <migration>, …
   ```

   Ya da önce yeni CLI ile `contextindex migrate` komutunu çalıştırın, ardından başlatın.
6. Emin olana kadar eski klasörü saklayın; bu, geri dönme yolunuzdur (bkz. [Geri alma](#rollback)).

Linux'ta [sunucu kurulumu](./linux#3-install-as-a-server-systemd-system-service) düzeniyle:

```bash
sudo tar -xzf contextindex-<new>-linux-x64.tar.gz -C /opt/contextindex
sudo systemctl stop contextindex
sudo -u contextindex /opt/contextindex/current/cli/contextindex --data /var/lib/contextindex backup
sudo ln -sfn /opt/contextindex/contextindex-<new>-linux-x64 /opt/contextindex/current
sudo systemctl start contextindex
sudo journalctl -u contextindex -f
```

## PostgreSQL: doğrudan kurulum veya sunucu {#postgresql-direct-installation-or-server}

ContextIndex, PostgreSQL'i yedekleyemez. Bu nedenle web barındırıcısı, varsayılan olarak bir PostgreSQL veritabanını yükselt**mez**; başlatılmayı reddeder
ve ne yapmanız gerektiğini belirtir; bu sırada önceki sürüm, değişmemiş veritabanıyla çalışmaya devam eder.

1. Veritabanını kullanan **tüm ContextIndex süreçlerini durdurun**.
2. Yönetim veritabanını ve her proje veritabanını **yedekleyin**. Adları Yönetim → Veritabanı bağlantıları
   → Proje veritabanları altında listelenir; ya da:

   ```bash
   psql -U contextindex -d postgres -Atc "select datname from pg_database where datname like 'ci_%'"
   pg_dump -U contextindex -Fc -f contextindex.dump contextindex
   pg_dump -U contextindex -Fc -f ci_orders_3f2a9c1b07.dump ci_orders_3f2a9c1b07     # once per project database
   ```

   Anahtar halkasını ve `database.json` dosyasını da yedekleyin: `contextindex backup --management-only` komutu ikisini de kopyalar ve PostgreSQL verilerinin
   dahil edilmediğini belirtir.
3. Yeni sürümün CLI aracıyla **yükseltin**:

   ```bash
   contextindex migrate --confirm-backup
   ```

4. Yeni web barındırıcısını **başlatın**.

Belirli bir zamana geri yükleme özelliği olan yönetilen veritabanlarında 3. adım yerine `ContextIndex__Database__Migrations__AutomaticUpgrade=Always` ayarlanabilir.

### Birden fazla örnek veya orkestratör {#several-instances-or-orchestrators}

- Geçişi, yeni web barındırıcıları devreye alınmadan önce ayrı bir adım olarak **bir kez** çalıştırın (örneğin bir Kubernetes işi veya
  yeni görüntüyle `contextindex migrate --confirm-backup` komutunu çalıştıran bir dağıtım adımı) ve web barındırıcılarında `AutomaticUpgrade=Never` ayarını yapın.
- Aşamalı güncelleme sırasında eski ve yeni örnekler veritabanını kısa süreliğine paylaşır. Geçişi geriye dönük uyumlu olmayan bir sürüm,
  bunu sürüm notlarında belirtir; bu durumda geçişten önce tüm eski örnekleri durdurun.
- **Bir görüntüyü geri almak veritabanını geri almaz.** Yedeği geri yükleyin, ardından eski sürümü başlatın.

## Docker {#docker}

Görüntü, sürümün kendisidir: yeni etiketi çekip kapsayıcıyı yeniden oluşturarak yükseltin (birimler korunur). ContextIndex bir kapsayıcının
içindeki dosyaları hiçbir zaman değiştirmez: bu dosyalar kapsayıcı yeniden oluşturulduğunda kaybolur ve eski görüntü fark edilmeden yeniden
çalışır. **Güncellemeler** sayfası bu komutları sürümünüz için bir kopyalama düğmesiyle gösterir. Bir yükseltmeden sonra kapsayıcıyı asla
**daha eski** bir etiketle yeniden oluşturmayın: eski sürüm yükseltilmiş veritabanını reddeder; önce yükseltmeden önce alınan yedeği geri yükleyin
([Geri alma](#rollback)).

### SQLite (`compose.release.yaml`) {#sqlite-composereleaseyaml}

```bash
docker compose -f compose.release.yaml exec contextindex contextindex backup   # optional manual backup into the data volume
# set CONTEXTINDEX_VERSION in .env to the new version (an explicit version, never "latest")
docker compose -f compose.release.yaml pull
docker compose -f compose.release.yaml up -d                                   # recreates the container; the volumes are kept
docker compose -f compose.release.yaml logs contextindex                       # shows the backup and the applied migrations
```

### PostgreSQL (`compose.release.yaml` + `compose.release.postgres.yaml`) {#postgresql-composereleaseyaml--composereleasepostgresyaml}

```bash
F="-f compose.release.yaml -f compose.release.postgres.yaml"
docker compose $F stop contextindex
# back up every database (the superuser is postgres on volumes created with the current files, contextindex on older ones)
docker compose $F exec -T postgres psql -U postgres -d postgres -Atc "select datname from pg_database where datname = 'contextindex' or datname like 'ci_%'"
docker compose $F exec -T postgres pg_dump -U postgres -Fc contextindex > contextindex-pre-upgrade.dump   # repeat for every ci_* database
# set CONTEXTINDEX_VERSION in .env to the new version
docker compose $F pull
docker compose $F run --rm --entrypoint contextindex contextindex migrate --confirm-backup
docker compose $F up -d
```

Dökümleri Docker birimlerinin dışında saklayın.

### Compose olmadan Docker {#docker-run}

`docker run` ile başlatılan bir kapsayıcı ([Hızlı başlangıç](./docker#quick-start)), yeni etiketle ve öncekiyle **aynı** seçeneklerle (bağlantı noktaları, birimler, ortam) yeniden oluşturulur; yalnızca etiket değişir:

```bash
docker pull ghcr.io/context-index/contextindex:<version>
docker exec contextindex contextindex backup                # optional manual backup into the data volume
docker stop contextindex && docker rm contextindex          # the volumes are kept
# start it again with the SAME options as before (ports, volumes, environment), only the tag changes
docker run -d --name contextindex --restart unless-stopped -p 127.0.0.1:5184:8080 \
  -v contextindex-data:/data -v contextindex-models:/data/models --read-only --tmpfs /tmp \
  ghcr.io/context-index/contextindex:<version>
docker logs -f contextindex                                 # shows the backup and the applied migrations
```

### Docker'da PostgreSQL: özel bir uygulama rolüne geçiş {#postgresql-in-docker-switch-to-a-dedicated-application-role}

Güncel Compose ek yapılandırmaları, bir PostgreSQL birimi başlatılırken **özel bir uygulama rolü** oluşturur (bkz.
[Docker](./docker#what-the-init-script-creates)): ContextIndex, `CREATEDB` yetkisine sahip ancak süper kullanıcı hakları olmayan `contextindex` rolüyle bağlanır;
süper kullanıcı `postgres` ise kendi parolasına sahiptir (`CONTEXTINDEX_DB_SUPERUSER_PASSWORD`).

Bu değişiklikten **önce** oluşturulan birimler çalışmaya devam eder; ancak bunlarda ContextIndex hâlâ süper kullanıcı `contextindex` rolüyle bağlanır (görüntünün
ilk kurulum süper kullanıcısı; PostgreSQL bu kullanıcının süper kullanıcı hakkını kaldıramaz ve başlatma betikleri mevcut bir birimde hiçbir zaman çalışmaz).
Bu durumda kaydedilmiş bağlantının <span class="ci-ui" data-key="CheckCreateDatabase">Veritabanı oluşturma ayrıcalığı</span> denetiminde
<span class="ci-ui">'contextindex' bir süper kullanıcı (yalnızca CREATEDB yetkisine sahip bir rol yeterlidir ve daha güvenlidir).</span> yazar. Böyle bir birimi
ayrı bir uygulama rolüne, örneğin `contextindex_app` rolüne geçirmek için:

```bash
F="-f compose.release.yaml -f compose.release.postgres.yaml"     # from source: F="-f compose.yaml -f compose.postgres.yaml"
docker compose $F stop contextindex
# 1. Back up every database first (pg_dump as above, with -U contextindex).
# 2. The application role (a new, different password) and pgvector in template1, as the existing superuser:
docker compose $F exec -T -e APP_PASSWORD='<new application password>' postgres psql -U contextindex -d postgres -v ON_ERROR_STOP=1 <<'SQL'
\getenv app_password APP_PASSWORD
CREATE ROLE contextindex_app LOGIN CREATEDB NOSUPERUSER NOCREATEROLE NOREPLICATION NOBYPASSRLS PASSWORD :'app_password';
\connect template1
CREATE EXTENSION IF NOT EXISTS vector;
SQL
# 3. Hand the management database and every project database (ci_*) to it, with everything ContextIndex created in them.
#    With a runtime role in the saved PostgreSQL connection add: -v runtime_user=<runtime role>
for db in $(docker compose $F exec -T postgres psql -U contextindex -d postgres -Atc "SELECT datname FROM pg_database WHERE datname = 'contextindex' OR datname LIKE 'ci\_%'"); do
  docker compose $F exec -T postgres psql -U contextindex -d "$db" -v ON_ERROR_STOP=1 -v new_owner=contextindex_app < docker/postgres/transfer-ownership.sql
done
```

Ardından:

1. `.env` dosyasında şu ayarları yapın: `CONTEXTINDEX_DB_USER=contextindex_app`, `CONTEXTINDEX_DB_PASSWORD=<new application password>` ve
   `CONTEXTINDEX_DB_SUPERUSER_PASSWORD=<the previous CONTEXTINDEX_DB_PASSWORD>` (süper kullanıcı `contextindex` parolasını korur;
   değişken yalnızca bir birim başlatılırken okunur).
2. Yeniden başlatın: `docker compose $F up -d`.
3. Kaydedilmiş PostgreSQL bağlantısını düzenleyin (**Yönetim → Veritabanı bağlantıları**): <span class="ci-ui" data-key="ProvisioningUser">Hazırlık kullanıcısı</span>
   olarak yeni parolayla `contextindex_app` girin, ardından <span class="ci-ui" data-key="RetestConnection">Kaydedilen bağlantıyı yeniden test et</span> seçeneğini kullanın. Tüm denetimler başarılı olur ve
   süper kullanıcı notu kaybolur.
4. ContextIndex şimdiye kadar süper kullanıcının parolasını bildiği için isteğe bağlı olarak bu parolayı değiştirin (`ALTER ROLE contextindex PASSWORD '…'`).

`docker/postgres/transfer-ownership.sql` betiği, veritabanının, tablolarının, görünümlerinin, dizilerinin, işlevlerinin, türlerinin ve şemalarının sahipliğini aktarır (pgvector gibi
uzantıların nesneleri hariç) ve güvenle tekrar çalıştırılabilir.

## Geri alma {#rollback}

Geri alma, yükseltmeden önceki durumu geri yükler; yükseltmeden sonra yapılan değişiklikler kaybolur. Eski sürüm, yükseltilmiş bir
veritabanını reddeder (<span class="ci-msg">The management database was upgraded by a newer ContextIndex version: …</span>); bu nedenle önce yedek
geri yüklenir.

**SQLite (doğrudan veya Docker):** tüm süreçleri durdurun, ardından yedek klasöründen geri yükleyin
(`<data>/backups/<timestamp>-pre-upgrade-<version>`):

```bash
contextindex backup verify <backup-folder>          # hashes and SQLite integrity; works with the new or the old version
cp <backup-folder>/management/contextindex.db <data>/contextindex.db
rm -f <data>/contextindex.db-wal <data>/contextindex.db-shm
cp -r <backup-folder>/keys/. <data>/keys/            # only if the key ring changed or was lost
cp <backup-folder>/database.json <data>/             # if present
# project databases from a manual backup: cp <backup-folder>/projects/*.db <data>/projects/ (and remove their -wal/-shm files)
```

Daha sonra yükseltilen proje veritabanlarının kendi kopyaları `<data>/projects/backups/<name>.v<version>.<timestamp>.db` konumunda bulunur. Ardından
eski sürümü başlatın (Docker: `CONTEXTINDEX_VERSION` değerini eski sürüme ayarlayın ve `docker compose up -d` komutunu çalıştırın).

**PostgreSQL:** tüm süreçleri durdurun, dökümleri geri yükleyin (`pg_restore --clean --if-exists -d contextindex contextindex.dump`; her
proje veritabanı için de aynı şekilde), gerekirse `keys/` dizinini ve `database.json` dosyasını geri yükleyin, ardından eski sürümü başlatın.

## Kesintiye uğrayan yükseltmeler {#interrupted-upgrades}

| Kesinti | Durum | Yapılması gereken |
|---|---|---|
| Yedekleme sırasında | Yedek klasöründe bir `<name>.partial` klasörü vardır; veritabanına dokunulmamıştır | Yeniden başlatın; `.partial` klasörünü silin. |
| Yedeklemeden sonra, geçiş sırasında | Her geçiş bir işlemdir: veritabanı son tamamlanan geçiştedir | Yeniden başlatın; eski geçiş kilidi otomatik olarak kaldırılır ve yeni bir yedek oluşturulur. |
| Bir proje veritabanı yükseltilirken | İşlem geri alınmıştır: önceki sürüm sağlamdır | Yeniden başlatın. |
| Süreç, şema kilidini tutarken sonlandırıldı | İşletim sistemi veya sunucu kilidi serbest bırakır | Yeniden başlatın. |

## Mesajlar {#messages}

| Mesaj | Gösteren | Çözüm |
|---|---|---|
| <span class="ci-msg">The PostgreSQL management database needs an upgrade to this ContextIndex version (…; pending migrations: …). ContextIndex cannot back up PostgreSQL itself: back up the database (pg_dump -Fc), then run 'contextindex migrate --confirm-backup' (Docker: docker compose run --rm --entrypoint contextindex contextindex migrate --confirm-backup), or set ContextIndex:Database:Migrations:AutomaticUpgrade=Always if backups are guaranteed otherwise. The previous version keeps working with the unchanged database.</span> | Başlatılırken web barındırıcısı | [PostgreSQL prosedürü](#postgresql-direct-installation-or-server) |
| <span class="ci-msg">Pending migrations: …. ContextIndex cannot back up PostgreSQL databases. Back up the management database and the project databases (pg_dump -Fc), then repeat with --confirm-backup.</span> | `contextindex migrate` | Yedekleyin, ardından `--confirm-backup` seçeneğini ekleyin. |
| <span class="ci-msg">The database schema is older than this ContextIndex version (…; pending migrations: …). Ordinary commands never upgrade an existing database: run 'contextindex migrate' (or start the web host) first.</span> | Diğer CLI komutları | `contextindex migrate` komutunu çalıştırın veya web barındırıcısını bir kez başlatın. |
| <span class="ci-msg">The database schema is older than this ContextIndex version (…; pending migrations: …). The stdio MCP server never upgrades databases: start the web host or run 'contextindex migrate'.</span> | Yerel MCP sunucusu | Genellikle: eski sürümün web barındırıcısı çalışırken ajan hâlâ **yeni** CLI aracını başlatıyordur veya bunun tersi geçerlidir. Yeni web barındırıcısını bir kez başlatın. |
| <span class="ci-msg">ContextIndex is not initialized in this data directory/database. Start the web host once or run 'contextindex migrate'; the stdio MCP server never creates or changes a database.</span> | Yerel MCP sunucusu | MCP sunucusu, web barındırıcısından farklı bir veri dizini kullanıyordur (MCP yapılandırmasında `ContextIndex__DataDirectory` ayarını yapın) veya ContextIndex hiç başlatılmamıştır. |
| <span class="ci-msg">The database schema needs an upgrade (pending migrations: …), and automatic migrations are disabled (ContextIndex:Database:Migrations:AutomaticUpgrade=Never). Run 'contextindex migrate' first.</span> | `AutomaticUpgrade=Never` ayarına sahip web barındırıcısı | `contextindex migrate` komutunu çalıştırın. |
| <span class="ci-msg">The management database was upgraded by a newer ContextIndex version: it contains migrations this version (…) does not know (…). Downgrading is not supported. Install the newer version again, or restore the backup made before the upgrade (see docs/UPGRADING.md, 'Rollback').</span> | Eski bir sürümün tüm süreçleri | Daha yeni sürümü kullanın veya [geri alın](#rollback). |
| <span class="ci-msg">The configured database contains tables but no ContextIndex migration history. Use an empty database or the database of a ContextIndex installation.</span> | Tüm süreçler | Bağlantı, başka bir uygulamanın veritabanına yönlendirilmiştir. Boş bir veritabanı kullanın. |
| `error: project '…' (…): …` ve `… project database(s) could not be checked or upgraded; the projects stay unavailable until this is fixed.` | `contextindex migrate` | Adı belirtilen proje veritabanlarında işlem başarısız olmuştur (erişilemiyor, daha yeni, geçersiz): her birinin mesajına bakın. |

## Çalışma zamanı değişikliğinin sürüm notları {#release-notes-of-the-runtime-change}

ContextIndex **.NET 11** üzerinde çalışır (önceden .NET 10 üzerinde çalışıyordu). Sürüm arşivleri çalışma zamanını içerir; bu nedenle
makinenizde hiçbir şey değişmez. Kapsayıcı görüntüsü Ubuntu 24.04'ten Ubuntu 26.04'e (`mcr.microsoft.com/dotnet/aspnet:11.0`) geçmiştir ve hâlâ
1654 UID değeriyle, 8080 portunda, `/data` konumunu kullanarak çalışır; birimlerde ve `.env` dosyalarında değişiklik gerekmez. Kaynaktan derlemeler için .NET 11 SDK gerekir.

## İlgili sayfalar {#related-pages}

- [Yedekleme ve geri yükleme](./backup-and-restore)
- [contextindex migrate](../cli/migrate) ve [contextindex backup](../cli/backup)
- [Güncellemeler](../administration/updates): arayüzdeki güncelleme denetimi

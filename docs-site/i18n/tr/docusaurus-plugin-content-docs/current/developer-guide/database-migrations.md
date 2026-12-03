---
title: "Veritabanı geçişleri"
description: "İki şema (yönetim ve bilgi), SQLite ve PostgreSQL için EF Core geçişleri, kaydedilen geçiş geçmişi, bilgi şeması adımları, geçişleri kimin uyguladığı ve şema değişikliği kuralları."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

ContextIndex'in **iki şeması** vardır ve her ikisi de **iki sağlayıcı** (SQLite ve PostgreSQL) için mevcuttur. Bu sayfa, bu şemalardan
birini değiştiren katkıda bulunanlar içindir. Operatörlerin yükseltmeyi nasıl uyguladığı [Yükseltme](../installation/upgrading.md) ve [`contextindex migrate`](../cli/migrate.md) sayfalarında açıklanır.

| Şema | Konum | Sürümleme yöntemi | Kod |
|---|---|---|---|
| **Yönetim şeması** | Yönetim veritabanı (kullanıcılar, projeler, çalışmalar, ayarlar, OAuth, denetim, …) | Her sağlayıcı için bir küme olmak üzere EF Core geçişleri | `src/ContextIndex.Infrastructure/Persistence` (`ContextIndexDbContext`), `src/ContextIndex.Infrastructure.Sqlite/Migrations`, `src/ContextIndex.Infrastructure.PostgreSql/Migrations` |
| **Bilgi şeması** | Her proje veritabanı ve yönetim veritabanının paylaşılan `kn_*` tabloları | `kn_meta.schema_version` ve yükseltme adımları | `SqliteKnowledgeSchema`, `PostgresKnowledgeSchema`, bunların `…KnowledgeSchemaManager` sınıfları, `KnowledgeSchemaVersion` (`src/ContextIndex.Infrastructure/Storage/ProjectStorageProvisioner.cs`) |

Geçerli bilgi şeması sürümü 5’tir. Bu sürüm, her iki sağlayıcıda da ilişkilere isteğe bağlı hedef proje kimliği ekler. Mevcut ilişkilerin çözümleme kuralları korunur. Sürüm 1'den 2'ye geçiş adımı, PostgreSQL'e SQLite deposunun token'lara ayırma yöntemi ve BM25 ile
çalışan anahtar kelime dizinini ekler (`kn_chunks.search_vector`); SQLite veritabanları yalnızca yeni sürümü kaydeder, yedek alınmaz,
çünkü başka hiçbir şey değişmez. Sürüm 2'den 3'e geçiş adımı, her iki sağlayıcıda proje istatistikleri için iki kapsayan dizin ekler;
yalnızca dizin ekleyen bir adım `RequiresBackup: false` bildirir, bu nedenle SQLite yedek kopya oluşturmaz ve PostgreSQL bu adım için
onaylanmış bir yedek gerektirmez. Sürüm 3'ten 4'e geçiş adımı, büyük projelerdeki aramalar için dizinler ekler: her iki sağlayıcıda
sıralamalı varlık adı dizini, SQLite'ta filtrelenmiş anlamsal aramalar için parça karması dizini ve `pg_trgm` uzantısının
oluşturulabildiği yerlerde PostgreSQL'in varlık adları için trigram dizini (uzantı olmadan da adım başarılı olur). Mekanizma, bir test
adımı kullanılarak testlerde de sınanır (`KnowledgeSchemaUpgradeTests`).

## Geçişleri kim uygular {#who-applies-migrations}

Yönetim şemasından `SchemaMigrator` (`src/ContextIndex.Infrastructure/Persistence/SchemaMigrator.cs`) sorumludur. Bir şemayı
değiştiren tam olarak iki yetkili süreç vardır:

| Süreç | Yeni, boş veritabanı | Eski şema | **Daha yeni** bir sürümün şeması |
|---|---|---|---|
| Web sunucusu (`AutomaticUpgrade=Safe`, varsayılan) | oluşturulur | SQLite: doğrulanmış bir yedekten sonra yükseltilir; PostgreSQL: talimatlar verilerek reddedilir | reddedilir |
| Web sunucusu (`AutomaticUpgrade=Always`) | oluşturulur | yükseltilir (PostgreSQL, ContextIndex yedeği olmadan; bu durum günlüğe kaydedilir) | reddedilir |
| Web sunucusu (`AutomaticUpgrade=Never`) | reddedilir | reddedilir | reddedilir |
| `contextindex migrate` | oluşturulur | SQLite: doğrulanmış bir yedekten sonra (`--skip-backup` ile bundan vazgeçilir); PostgreSQL: `--confirm-backup` gerektirir | reddedilir |
| Diğer CLI komutları | oluşturulur | reddedilir ("`contextindex migrate` komutunu çalıştırın") | reddedilir |
| `contextindex mcp` (stdio) | reddedilir | reddedilir | reddedilir |

Yükseltmenin işleyişi:

1. Şemanın durumu okunur: uygulanmış, bekleyen ve **bilinmeyen** geçişler. Bilinmeyen geçişler (daha yeni bir ContextIndex tarafından
   yazılmış olanlar), ne yapılması gerektiğini açıklayan bir mesajla tüm süreçleri durdurur; sürüm düşürme hiçbir zaman denenmez.
2. Süreçler arası bir kilit alınır: SQLite üzerinde özel erişim sağlayan `<database file>.schema.lock` kilit dosyası, PostgreSQL üzerinde ise oturum düzeyinde bir danışma kilidi.
   Diğer süreçler bekler (`LockTimeoutSeconds`, varsayılan 120) ve ardından şemanın güncel olduğunu görür. Bir süreç sonlandığında
   işletim sistemi veya sunucu kilidi serbest bırakır.
3. SQLite: `VACUUM INTO` ile tutarlı bir kopya, `keys/` ve `database.json` ile birlikte
   `<backups>/<timestamp>-pre-upgrade-<version>/` konumuna yazılır (önce `.partial` olarak; `PRAGMA integrity_check` ve geçiş
   geçmişinin karşılaştırılması ile doğrulandıktan sonra yeniden adlandırılır). **Doğrulanmış bir yedek olmadan yükseltme çalışmaz.**
4. Sonlandırılmış bir geçişin geride bıraktığı EF Core geçiş kilidi (`__EFMigrationsLock`) kaldırılır; 2. adım başka bir geçişin
   çalışmadığını kanıtladığı için bu işlem güvenlidir.
5. EF Core geçişleri, her biri kendi işlemi içinde uygulanır ve sonuç kontrol edilir.

Bilgi veritabanları açıldıklarında aynı kuralları izler: daha yeni veya geçersiz bir `kn_meta.schema_version` değeri yalnızca ilgili projeyi
kullanılamaz hâle getirir (aramalar projeyi `failedProjects` alanında listeler; veritabanı hiçbir zaman değiştirilmez). Eski bir sürüm yalnızca web sunucusu veya
`contextindex migrate` tarafından yükseltilir: SQLite dosyaları, `<data>/projects/backups/` konumunda doğrulanmış bir `VACUUM INTO` kopyasından
sonra; PostgreSQL veritabanları ise yalnızca `--confirm-backup` (veya `AutomaticUpgrade=Always`) sonrasında yükseltilir. Her bilgi şeması yükseltmesi, bir kilit altında tek bir işlem
içinde çalışır; böylece kesintiye uğrayan bir yükseltme önceki sürümü olduğu gibi bırakır.

Yapılandırma anahtarları (`ContextIndex:Database:Migrations:AutomaticUpgrade`, `BackupDirectory`, `LockTimeoutSeconds`),
[yapılandırma başvurusunda](../administration/configuration-reference.mdx) listelenmiştir.

## Yönetim şemasına geçiş ekleme {#adding-a-migration}

EF Core modelindeki her değişiklik, **her iki** sağlayıcı için de bir geçiş gerektirir. Her sağlayıcı projesi kendi tasarım zamanı fabrikasını
(`SqliteDesignTimeFactory`, `PostgreSqlDesignTimeFactory`) içerir; dolayısıyla sağlayıcı projesi aynı zamanda başlangıç projesidir ve geçiş
oluşturmak için veritabanı gerekmez.

1. Yerel araçları bir kez geri yükleyin: `dotnet tool restore` (`dotnet-tools.json` dosyasından `dotnet-ef` 11.0.0 sürümünü kurar).
2. Modeli değiştirin (`ContextIndexDbContext` ve `ContextIndex.Infrastructure` içindeki varlık yapılandırması).
3. Geçişi her iki sağlayıcıya da **aynı adla** ekleyin:

   ```bash
   dotnet ef migrations add <Name> --project src/ContextIndex.Infrastructure.Sqlite
   dotnet ef migrations add <Name> --project src/ContextIndex.Infrastructure.PostgreSql
   ```

   Dosyalar, sağlayıcı projesinin `Migrations` klasörüne yerleştirilir (geçiş, tasarımcı dosyası ve güncellenmiş model anlık görüntüsü). Kimlikler,
   sağlayıcılar arasında birkaç saniye farklılık gösterir (örneğin `20261122170304_UsageBuckets` ve `20261122170337_UsageBuckets`); bu
   beklenen bir durumdur.
4. **Oluşturulan dosyalara lisans başlığını ekleyin.** `dotnet ef` geçişi, tasarımcı dosyasını ve model anlık görüntüsünü bu başlık olmadan yazar; aksi halde lisans denetimi (`LicenceHeaderTests` ve CI) başarısız olur. Başlık betiğini depo kök dizininden çalıştırın; yeni dosyalara başlığı ekler ve değişen anlık görüntünün yıl aralığını günceller:

   ```bash
   pwsh scripts/licence-headers.ps1
   # or: python3 tools/release/licence_headers.py
   ```

5. Her iki anlık görüntünün de modelle eşleştiğini kontrol edin:

   ```bash
   dotnet ef migrations has-pending-model-changes --project src/ContextIndex.Infrastructure.Sqlite
   dotnet ef migrations has-pending-model-changes --project src/ContextIndex.Infrastructure.PostgreSql
   ```

   `dotnet ef migrations list --no-connect --project <provider project>` komutu, bir sağlayıcının geçişlerini veritabanı olmadan listeler.
6. **Geçiş geçmişini kaydedin** (sonraki bölüm) ve `migration-history.json` dosyasını geçişlerle birlikte commit edin.
7. Yükseltme testlerini (aşağıda) PostgreSQL üzerinde de çalıştırın (`CONTEXTINDEX_TEST_POSTGRES`, bkz. [Testler](./testing.md#postgresql-tests)).

### Kaydedilen geçiş geçmişi {#the-recorded-migration-history}

Mevcut veritabanları, yayımlanmış geçişlerin tam olarak aynı SQL koduyla oluşturulmuştur; bu nedenle bu SQL kodu hiçbir zaman değişmemelidir. `MigrationHistoryTests`
(`tests/ContextIndex.IntegrationTests/Upgrades`), her iki sağlayıcının her geçişi için SQL betiğini oluşturur, özetini hesaplar (SHA-256,
satır sonları normalleştirilmiş olarak) ve bunu `tests/ContextIndex.IntegrationTests/TestData/migration-history.json` dosyasıyla karşılaştırır (`sqlite/20261118075619_InitialCreate`
ve `postgresql/20261118085251_InitialCreate` gibi anahtarlar).

Yeni bir geçiş kaydedilene kadar test başarısız olur:

```bash
# PowerShell: $env:CONTEXTINDEX_RECORD_MIGRATION_HISTORY = "1"
CONTEXTINDEX_RECORD_MIGRATION_HISTORY=1 dotnet test --project tests/ContextIndex.IntegrationTests -- --filter-class "*MigrationHistoryTests"
```

Değişken ayarlandığında test, tüm geçişlerin özetlerini
`tests/ContextIndex.IntegrationTests/TestData/migration-history.json` kaynak dosyasına yazar ve
<span class="ci-msg">Recorded N migration hashes in …</span> mesajıyla atlanmış olarak raporlanır. Değişken olmadan yeniden çalıştırın: başarılı olmalıdır. JSON
dosyasının farkını inceleyin: yalnızca yeni girdiler görünmelidir.

Testin mesajları ve anlamları:

| Mesaj | Neden | Çözüm |
|---|---|---|
| <span class="ci-msg">New migrations must be recorded (run the test once with CONTEXTINDEX_RECORD_MIGRATION_HISTORY=1 and commit TestData/migration-history.json): …</span> | Bir geçişin henüz kaydedilmiş özeti yoktur. | Yukarıdaki gibi kaydedin ve dosyayı commit edin. |
| <span class="ci-msg">The SQL of the released migration … changed. Released migrations must never change; add a new migration instead (an EF Core update that changes SQL generation needs a review, then re-record with CONTEXTINDEX_RECORD_MIGRATION_HISTORY=1).</span> | Yayımlanmış bir geçiş düzenlenmiştir veya bir EF Core güncellemesi farklı SQL üretmektedir. | Düzenlemeyi geri alın ve yeni bir geçiş ekleyin. Bir EF Core güncellemesinden sonra, yeniden kaydetmeden önce SQL farkını inceleyin. |
| <span class="ci-msg">The released migration … no longer exists. Released migrations must never be removed.</span> | Yayımlanmış bir geçiş silinmiş veya yeniden adlandırılmıştır. | Geçişi geri yükleyin. |

EF Core'un kendi kayıt tutma işlemleri karşılaştırmaya dahil değildir: `__EFMigrationsHistory` tablosunu oluşturan betik ve geçmiş satırına
yazılan EF Core sürümü, girdilerin kaydedildiği biçime (EF Core 10.0.15) normalleştirilir; böylece bir EF Core güncellemesi girdilerin
geçerliliğini korurken, geçişin kendi SQL kodundaki herhangi bir değişiklik yine başarısızlığa yol açar. (Npgsql 11, geçmiş tablosu deyimini bir `DO` bloğuyla
korur; mevcut veritabanlarında tablo zaten vardır.)

Aynı test sınıfı, dondurulmuş sürüm 1 bilgi DDL kodunun (`SqliteKnowledgeSchema.V1`, `PostgresKnowledgeSchema.V1`,
`PostgresKnowledgeSchema.DropV1`) yayımlanmış metinle bayt düzeyinde aynı olduğunu, `KnowledgeSchemaV1` geçişlerinin aynı dondurulmuş
kopyayı taşıdığını ve her iki sağlayıcının `KnowledgeSchemaVersion.Current` değeri ile adım sayısı konusunda uyuştuğunu kontrol eder.

## Bilgi şemasını değiştirme {#changing-the-knowledge-schema}

Bilgi şeması, sağlayıcıya özgü düz SQL kodudur; bir EF Core modeli değildir:

1. `SqliteKnowledgeSchema.V1` veya `PostgresKnowledgeSchema.V1` kodunu hiçbir zaman değiştirmeyin (dondurulmuştur, özet ile test edilir).
2. `SqliteKnowledgeSchema.Steps` **ve** `PostgresKnowledgeSchema.Steps` koleksiyonlarına bir `KnowledgeSchemaStep(FromVersion, Sql)` ekleyin (*i*
   dizinindeki adım, *i*+1 sürümünü *i*+2 sürümüne yükseltir).
3. `KnowledgeSchemaVersion.Current` değerini artırın.

Adımlar, yukarıda açıklanan doğrulanmış yedekten sonra, her veritabanı için tek bir işlem içinde çalışır. Yönetim veritabanının paylaşılan bilgi
tabloları da aynı adımlarla yükseltilir. Yükseltmeyi `KnowledgeSchemaUpgradeTests` ile test edin (bu test, bir
test adımıyla mekanizmayı zaten sınar: daha yeni ve geçersiz sürümlerin reddedilmesi, yetkili süreçler, yedekleme, eşzamanlılık, atomiklik).

## Şema değişikliği politikası {#policy}

- **Yayımlanmış bir geçişi hiçbir zaman düzenlemeyin, yeniden adlandırmayın, yeniden sıralamayın veya silmeyin.** Yeni bir geçiş ekleyin.
- **Geçişler, daha sonra değişebilecek koda başvurmamalıdır.** `KnowledgeSchemaV1` geçişinin `FrozenV1` sabitiyle yaptığı gibi SQL kodunu
  geçişin içine kopyalayın; bir geçişten güncel şema sınıflarını veya güncel EF modelini çağırmayın.
- **Eklemeye dayalı, geriye dönük uyumlu değişiklikleri tercih edin** (yeni tablolar, null değer alabilen sütunlar); böylece kademeli güncelleme (eski ve yeni örneklerin bir
  süre aynı veritabanını kullanması) ve yedekten hızlı geri dönüş mümkün kalır. Geçişi geriye dönük uyumlu olmayan bir sürüm, bunu
  sürüm notlarında belirtir ([CHANGELOG](https://github.com/context-index/ContextIndex/blob/main/CHANGELOG.md)).
- **Veri geçişleri idempotent olmalı**, yani tekrar uygulandıklarında sonucu değiştirmemeli ve güncel EF modeline bağımlı olmamalıdır.
- **Her zaman her iki sağlayıcı.** Yalnızca bir sağlayıcı için yapılan değişiklik bir hatadır; PostgreSQL testleri CI içinde çalışır.
- **Sürüm kuralları.** MINOR sürümlerde yeni geçişlere izin verilir; bir PATCH sürümü yalnızca veri veya
  şema sorunlarını düzeltiyorsa geçiş içerebilir ([Katkıda bulunma ve sürümler](./contributing.md#versioning)).
- **Sürüm düşürme yapılmaz.** Her barındırıcı süreç, bilmediği geçişlere veya bilgi şeması sürümüne sahip bir veritabanını reddeder. Geri dönüş,
  yükseltmeden önce alınan yedeğin geri yüklenmesi anlamına gelir ([Yükseltme](../installation/upgrading.md)).

## Yükseltmeleri test etme {#testing-upgrades}

| Test sınıfı | Kanıtladığı durum |
|---|---|
| `MigrationHistoryTests` | Yayımlanmış geçişlerin SQL kodu ve dondurulmuş bilgi DDL kodu hiçbir zaman değişmez; yeni geçişler kaydedilir. |
| `ManagementSchemaUpgradeTests` | Veri içeren bir SQLite veritabanı önceki geçişlerin **her birinden** yükseltilir; iki kez yükseltme hiçbir şeyi değiştirmez; politikayı uygulayan yetkili süreçler (web sunucusu, `migrate`, diğer komutlar, stdio MCP); `AutomaticUpgrade=Never`; daha yeni bir veritabanının reddedilmesi; eşzamanlı süreçlerin geçişleri tam olarak bir kez uygulaması; tutulan bir kilidin diğer süreçleri bekletmesi ve vazgeçirmesi; kesintiye uğrayan bir yükseltmenin kurtarılması; yazılabilir bir yedek olmadan yükseltme yapılmaması; bir yedeğin veritabanını, anahtar halkasını ve `database.json` dosyasını geri yüklemesi ve kurcalamayı algılaması. |
| `PostgresManagementUpgradeTests` | PostgreSQL üzerinde yükseltme kuralları (`CONTEXTINDEX_TEST_POSTGRES` gerektirir). |
| `KnowledgeSchemaUpgradeTests` | Proje veritabanlarının ve paylaşılan tabloların bilgi şeması sürümleri (bir test adımıyla). |

Yeni bir tablonun yükseltmeler boyunca veri taşıması gerekiyorsa `UpgradeTestHost.PopulateAsync` metodunu
(`tests/ContextIndex.IntegrationTests/Upgrades/UpgradeTestHost.cs`) genişletin: yükseltme testleri böylece önceki her geçişte tabloyu doldurur ve
sonrasında kontrol eder.

## İlgili sayfalar {#related-pages}

- [`contextindex migrate`](../cli/migrate.md) ve [`contextindex backup`](../cli/backup.md)
- [Yükseltme](../installation/upgrading.md)
- [Mimari: depolama](./architecture.md#storage)
- [Testler](./testing.md)

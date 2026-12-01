---
title: "contextindex migrate"
description: "Yönetim veritabanının ve proje veritabanlarının şema geçişlerini görüntüleme ve uygulama: durum, yükseltme öncesi yedek, PostgreSQL için --confirm-backup ve tüm mesajlar."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

`contextindex migrate`, yöneticinin yükseltmeyi açıkça başlatmak için kullandığı komuttur. **Yönetim veritabanını** ve etkin olan her
**proje veritabanını** bu ContextIndex sürümünün şemasına geçirir. `contextindex migrate status` yalnızca rapor verir ve hiçbir şeyi değiştirmez.

```text
contextindex migrate status
contextindex migrate [--confirm-backup] [--skip-backup]
```

| Seçenek | Etkisi |
|---|---|
| `status` (veya `--status`) | Şema durumunu gösterir; hiçbir şeyi değiştirmez. |
| `--confirm-backup` | PostgreSQL: yönetim veritabanının ve her PostgreSQL proje veritabanının yedeklendiğini (`pg_dump -Fc`) onaylarsınız. Mevcut bir PostgreSQL veritabanını yükseltmek için gereklidir. |
| `--skip-backup` | SQLite: yönetim veritabanını, yükseltme öncesinde doğrulanmış bir yedek **olmadan** yükseltir. Önerilmez. |

## Şemayı hangi süreçler değiştirir {#who-changes-the-schema}

Şemayı yalnızca iki süreç değiştirir: **web uygulaması** (`ContextIndex:Database:Migrations:AutomaticUpgrade` ayarına göre) ve
**`contextindex migrate`**.

| Süreç | Yeni, boş veritabanı | Mevcut veritabanı, eski şema | Daha yeni bir sürüme ait veritabanı |
|---|---|---|---|
| Web uygulaması, `AutomaticUpgrade=Safe` (varsayılan) | oluşturulur | SQLite: doğrulanmış bir yedekten sonra yükseltilir. PostgreSQL: yönergelerle birlikte reddedilir | reddedilir |
| Web uygulaması, `AutomaticUpgrade=Always` | oluşturulur | yükseltilir; PostgreSQL, ContextIndex tarafından yedek alınmadan yükseltilir (günlüğe kaydedilir) | reddedilir |
| Web uygulaması, `AutomaticUpgrade=Never` | reddedilir | reddedilir | reddedilir |
| `contextindex migrate` | oluşturulur | SQLite: doğrulanmış bir yedekten sonra yükseltilir (yedeklemeyi atlamak için `--skip-backup`). PostgreSQL: `--confirm-backup` gerektirir | reddedilir |
| Diğer CLI komutları | oluşturulur | reddedilir: `contextindex migrate` komutunu çalıştırın | reddedilir |
| `contextindex mcp` | reddedilir | reddedilir | reddedilir |

Web uygulamasının kendi başına yükseltme yapmasına izin verilmeyen durumlarda `migrate` komutunu kullanın: varsayılan `Safe` ayarıyla
PostgreSQL kullanıldığında, `AutomaticUpgrade=Never` ayarına sahip kurulumlarda ve geçişin yeni web sunucuları başlamadan önce ayrı bir adım olarak bir kez çalıştırıldığı merkezi dağıtımlarda.

## migrate status {#migrate-status}

```text
ContextIndex 0.9.0
Management database (Sqlite): up to date
  applied migrations: 20, latest known: 20261122170304_UsageBuckets
Project databases: 1 active, knowledge schema version of this build: 1
```

| Satır | Anlamı |
|---|---|
| `Management database (<provider>): …` | `up to date`, `upgrade required`, `new (not initialized)` veya `NEWER than this version`. |
| `applied migrations: n, latest known: <id>` | Veritabanında kaç geçiş bulunduğu ve bu sürümün tanıdığı en yeni geçiş. |
| `pending: …` | Bu sürümün uygulayacağı geçişler. |
| `unknown (from a newer version): …` | Daha yeni bir ContextIndex sürümünün uyguladığı geçişler. Bu sürüm veritabanını reddeder. |
| `Project databases: n active, knowledge schema version of this build: v` | Yönetim veritabanı güncel olduğunda gösterilir. Altında, kayıtlı bilgi şeması sürümü farklı olan her proje veritabanı yer alır: `<project> (<provider>): recorded schema version <v>`. |

Çıkış kodu: `0`; veritabanı daha yeni bir sürüme aitse **`2`**. Böylece bir dağıtım betiği, yeni bir veritabanında eski bir sürümü
başlatmadan önce durabilir.

## migrate {#migrate}

Bir çalışmanın gerçekleştirdiği işlemler:

1. Şemayı **kontrol eder**: uygulanmış, bekleyen ve bilinmeyen geçişler. Bilinmeyen geçişler çalışmayı durdurur: sürüm düşürme hiçbir zaman denenmez.
2. **Şema kilidini** alır: SQLite için `<database file>.schema.lock` adlı özel erişimli bir kilit dosyası, PostgreSQL için oturum düzeyinde bir danışma kilidi. Aynı anda
   şemayı değiştiren başka bir sürecin tamamlanması, `ContextIndex:Database:Migrations:LockTimeoutSeconds` ayarında belirtilen süreye kadar
   (varsayılan `120`) beklenir; ardından şema genellikle güncel olur ve yapılacak işlem kalmaz.
3. `--skip-backup` kullanılmadıkça **SQLite: yönetim veritabanının, `keys/` ve `database.json` dosyalarının doğrulanmış bir yedeğini**
   `<backups>/<timestamp>-pre-upgrade-<version>/` konumunda **oluşturur**. Doğrulanmış bir yedek olmadan yükseltme çalışmaz (diskte yeterli
   boş alan olmadığında da çalışmaz; mesajda ne kadar alan gerektiği belirtilir). **PostgreSQL** ise bunun yerine `--confirm-backup` gerektirir.
4. Kesintiye uğramış bir yükseltmeden kalan **eski bir EF Core geçiş kilidini** kaldırır (2. adım başka bir
   geçişin çalışmadığını kanıtladığı için güvenlidir).
5. Her biri kendi işlemi içinde olacak şekilde **geçişleri uygular** ve sonucu kontrol eder.
6. **Proje veritabanları**: etkin olan her proje veritabanını kontrol eder ve bilgi şeması eski olanları yükseltir (SQLite dosyaları,
   `<data>/projects/backups/` konumunda doğrulanmış bir kopya oluşturulduktan sonra; PostgreSQL veritabanları ise yalnızca `--confirm-backup` ile yükseltilir). Her yükseltme,
   bir kilit altında tek bir işlem içinde çalışır.

Çıktı:

```text
Verified backup: /srv/contextindex/backups/20261122T211956Z-pre-upgrade-0.9.0
Applied 2 migration(s): 20261122005153_SearchQualityDays, 20261122170304_UsageBuckets
All project databases are at knowledge schema version 4.
```

veya bekleyen geçiş yoksa <span class="ci-msg">The management database is up to date.</span> Uyarılar stderr akışına
`warning: …` biçiminde yazdırılır; örneğin <span class="ci-msg">warning: The pre-upgrade backup was skipped (--skip-backup).</span>,
<span class="ci-msg">warning: ContextIndex did not back up the PostgreSQL database before upgrading it (backup confirmed by the
operator).</span> ve <span class="ci-msg">warning: Removed a stale EF Core migration lock left behind by an interrupted
upgrade.</span>

Çıkış kodları: her şey güncelse `0`; bir proje veritabanı kontrol edilemediyse veya yükseltilemediyse `1`; yönetim
veritabanı reddedildiyse veya yükseltilemediyse `2`.

## Mesajlar {#messages}

| Mesaj | Neden | Çözüm |
|---|---|---|
| <span class="ci-msg">error: Pending migrations: &lt;list&gt;. ContextIndex cannot back up PostgreSQL databases. Back up the management database and the project databases (pg_dump -Fc), then repeat with --confirm-backup.</span> | `--confirm-backup` olmadan PostgreSQL yükseltmesi. | Her veritabanını yedekleyin, ardından `contextindex migrate --confirm-backup` komutunu çalıştırın. |
| <span class="ci-msg">error: The management database was upgraded by a newer ContextIndex version: it contains migrations this version (&lt;version&gt;) does not know (&lt;list&gt;). Downgrading is not supported. Install the newer version again, or restore the backup made before the upgrade (see docs/UPGRADING.md, 'Rollback').</span> | Daha eski bir sürüm, geçiş uygulanmış bir veritabanıyla çalışıyor. | Daha yeni sürümü kullanın veya yükseltme öncesi yedeği geri yükleyin ([Yedekleme ve geri yükleme](../installation/backup-and-restore.md)). |
| <span class="ci-msg">error: The configured database contains tables but no ContextIndex migration history. Use an empty database or the database of a ContextIndex installation.</span> | Bağlantı başka bir uygulamanın veritabanını gösteriyor. | `ContextIndex__Database__ConnectionString` ayarını kontrol edin. |
| <span class="ci-msg">error: Not enough free disk space for the backup in &lt;dir&gt;: &lt;n&gt; MB needed, &lt;m&gt; MB available. Free space or set ContextIndex:Database:Migrations:BackupDirectory.</span> | SQLite yedeği için yeterli alan yok. | Alan açın veya `ContextIndex__Database__Migrations__BackupDirectory` ayarını başka bir diski gösterecek şekilde değiştirin. |
| <span class="ci-msg">error: project '&lt;id&gt;' (&lt;provider&gt;): &lt;reason&gt;</span> ve <span class="ci-msg">&lt;n&gt; project database(s) could not be checked or upgraded; the projects stay unavailable until this is fixed.</span> | Bir proje veritabanına erişilemiyor, veritabanı daha yeni bir sürüme ait, hasarlı veya PostgreSQL için `--confirm-backup` eksik. | Nedeni giderin (bağlantı, yedekleme onayı) ve `migrate` komutunu yeniden çalıştırın. Diğer projeler çalışır. |

## Tipik işlemler {#typical-procedures}

**SQLite, doğrudan kurulum.** Web uygulaması başladığında kendiliğinden yükseltme yapar. Yükseltmeyi önceden yapmak için web uygulamasını durdurun, ardından:

```bash
contextindex migrate status
contextindex migrate
```

**PostgreSQL.** Tüm ContextIndex süreçlerini durdurun, yönetim veritabanını ve her proje veritabanını yedekleyin, ardından yeni
sürümün migrate komutunu çalıştırın:

```bash
pg_dump -Fc -f contextindex.dump contextindex
pg_dump -Fc -f ci_orders_3f2a9c1b07.dump ci_orders_3f2a9c1b07      # every project database
contextindex backup --management-only                               # keys/ and database.json
contextindex migrate --confirm-backup
```

**PostgreSQL ile Docker** (yeni görüntüyle, görüntünün CLI aracı):

```bash
docker compose -f compose.release.yaml -f compose.release.postgres.yaml run --rm --entrypoint contextindex contextindex migrate --confirm-backup
```

**Merkezi dağıtımlar**: `contextindex migrate --confirm-backup` komutunu ayrı bir adım olarak (bir Kubernetes Job, yeni görüntüyle çalışan bir dağıtım adımı)
bir kez çalıştırın ve web sunucularında `ContextIndex__Database__Migrations__AutomaticUpgrade=Never` ayarını yapın; böylece aşamalı güncelleme sırasında
hiçbir örnek şemayı değiştirmez.

İşlemlerin tamamı, geri alma ve kesintiye uğramış yükseltmelere ilişkin kurallar [Yükseltme](../installation/upgrading.md) sayfasındadır.

:::warning[Geri alma, geçişleri geri almaz]

Daha eski bir sürüm, geçiş uygulanmış bir veritabanını reddeder. Geri dönmek, yükseltmeden önce alınan yedeği geri yüklemek ve ardından eski
sürümü başlatmak demektir.

:::

## İlgili sayfalar {#related-pages}

- [Yükseltme](../installation/upgrading.md) ve [Yedekleme ve geri yükleme](../installation/backup-and-restore.md).
- [contextindex backup](./backup.md).
- [Veritabanı geçişleri](../developer-guide/database-migrations.md): geçiş ekleme (katkıda bulunanlar için).
- [CLI başvurusu](./index.md#schema-rules): diğer komutların şema kuralları.

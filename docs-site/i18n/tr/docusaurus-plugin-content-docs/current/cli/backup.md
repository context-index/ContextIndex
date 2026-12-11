---
title: "contextindex backup"
description: "SQLite veritabanlarının, anahtar halkasının ve database.json dosyasının doğrulanmış çevrimiçi yedekleri, manifest dosyası ve backup verify ile yedek denetimi."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

`contextindex backup`, ContextIndex'in bir kurulumu kurtarmak için ihtiyaç duyduğu verilerin **doğrulanmış, tutarlı bir kopyasını** oluşturur: SQLite
yönetim veritabanı, SQLite proje veritabanları, Data Protection anahtar halkası ve `database.json` dosyası. `contextindex backup verify`
komutu, böyle bir yedeği daha sonra denetler.

```text
contextindex backup [--output <dir>] [--management-only]
contextindex backup verify <backup-directory>
```

| Seçenek | Varsayılan | Etki |
|---|---|---|
| `--output <dir>` | `ContextIndex:Database:Migrations:BackupDirectory`, aksi takdirde `<data>/backups` | Yedek klasörünün oluşturulduğu klasör. |
| `--management-only` | kapalı | SQLite proje veritabanlarını (`<data>/projects/*.db`) hariç tutar. Yönetim veritabanı, `keys/` ve `database.json` yine de kopyalanır. |

Web uygulaması çalışmaya devam edebilir: veritabanları, tutarlı bir anlık görüntü yazan SQLite `VACUUM INTO` komutuyla çevrimiçi olarak kopyalanır.

## Bir yedeğin içeriği {#what-is-in-a-backup}

Aşağıdakileri içeren bir `<timestamp>-manual` klasörü (örneğin `20261122T211956Z-manual`; aynı saniyede oluşturulan ikinci yedeğin adına `-2` eklenir):

| Yol | İçerik |
|---|---|
| `management/contextindex.db` | SQLite yönetim veritabanı (kullanıcılar, izinler, projeler, ayarlar, denetim, …). PostgreSQL kullanıldığında dahil edilmez. |
| `projects/*.db` | SQLite proje veritabanları (`--management-only` kullanıldığında dahil edilmez). |
| `keys/` | Data Protection anahtar halkası. `database.json` dosyasının, bağlayıcı parolalarının ve OAuth imzalama anahtarlarının şifresini çözer. |
| `database.json` | Varsa kaydedilmiş veritabanı seçimi. |
| `manifest.json` | Biçim sürümü, zaman, ürün sürümü, neden (`manual`), sağlayıcı, yönetim veritabanının dahil edilip edilmediği, uygulanmış geçişler ve SHA-256 değeri ile boyutuyla birlikte her dosya. Ayrıca notlar. |

Dahil edilmeyenler: modeller, eklentiler, Git yansıları ve raporlar (yeniden indirilebilir veya yeniden üretilebilir), günlükler (`<data>/logs`) ve **PostgreSQL veritabanları**.

Oluşturma yöntemi: yedek, erişimi yalnızca geçerli kullanıcıyla sınırlandırılmış `<name>.partial` klasörüne yazılır ve ancak her kopya
doğrulandıktan sonra yeniden adlandırılır (`PRAGMA integrity_check` denetimi ve kopyanın geçiş geçmişinin veritabanınınkiyle eşleşmesi). Böylece kesintiye uğramış bir yedek
hiçbir zaman tamamlanmış bir yedekle karıştırılmaz. İşlem başlamadan önce boş alan denetlenir.

Çıktı:

```text
Backup created and verified: /srv/contextindex/backups/20261122T211956Z-manual
  3 file(s); management database included: yes; SQLite project databases: 1
The backup contains the Data Protection key ring (secrets): store it as securely as the data directory.
```

Ardından manifest dosyasındaki notlar `note: …` satırları olarak gösterilir:

| Not | Koşul |
|---|---|
| <span class="ci-msg">note: The PostgreSQL management database and PostgreSQL project databases are NOT included. Back them up with pg_dump.</span> | Yönetim veritabanı PostgreSQL olduğunda. |
| <span class="ci-msg">note: No key ring (keys/) existed.</span> | Henüz `keys/` klasörü bulunmadığında. |

:::danger[Bir yedek, veri dizini kadar hassastır]

Anahtar halkası, saklanan gizli bilgilerin şifresini çözer. Yedekleri veri dizininin kendisi kadar korunaklı tutun ve her zaman veritabanı
kopyalarıyla birlikte saklayın: eşleşen `keys/` klasörü olmayan bir veritabanı, `database.json` dosyasının, bağlayıcı parolalarının veya OAuth anahtarlarının şifresini çözemez. Yedekler
hiçbir zaman otomatik olarak silinmez; eskilerini kendiniz kaldırın (`<data>/backups`, `<data>/projects/backups`).

:::

### PostgreSQL ile {#with-postgresql}

ContextIndex, PostgreSQL'i kendisi yedekleyemez. Yönetim veritabanı ve her proje veritabanı için `pg_dump` komutunu (veya platformunuzun yedekleme ve belirli bir zamana kurtarma olanaklarını)
kullanın; `keys/` ve `database.json` için ise `contextindex backup --management-only` komutunu çalıştırın:

```bash
pg_dump -Fc -f contextindex.dump contextindex
contextindex backup --management-only
```

## backup verify {#backup-verify}

Bir yedeği manifest dosyasına göre denetler: her dosyanın mevcut olduğunu ve kayıtlı SHA-256 değerine sahip olduğunu, her SQLite kopyasının bütünlük
denetimini geçtiğini ve yönetim veritabanı kopyasının manifest dosyasında kayıtlı geçiş geçmişine sahip olduğunu doğrular. Yedeği oluşturan
sürümle ve daha yeni sürümlerle çalışır; böylece bir yedeği geri yüklemeden önce denetleyebilirsiniz.

```text
Backup verified: 3 file(s), created 2026-11-22 21:19:56Z by ContextIndex 0.9.0 (manual).
```

| Mesaj | Çıkış kodu | Neden |
|---|---|---|
| <span class="ci-msg">error: Usage: contextindex backup verify &lt;backup-directory&gt;</span> | `2` | Klasör belirtilmedi. |
| <span class="ci-msg">error: &lt;dir&gt; is not a ContextIndex backup (no manifest.json).</span> | `2` | Yanlış klasör (`backups/` yerine yedek klasörünün kendisini belirtin) veya tamamlanmamış bir `.partial` klasörü. |
| <span class="ci-msg">error: The backup manifest is empty.</span> | `2` | Hasarlı manifest dosyası. |
| <span class="ci-msg">error: The backup is incomplete: &lt;file&gt; is missing.</span> | `2` | Bir dosya silinmiş. |
| <span class="ci-msg">error: &lt;file&gt; was modified after the backup was made.</span> | `2` | Özet değeri farklı. |
| <span class="ci-msg">error: The management database copy does not match the migration history recorded in the manifest.</span> | `2` | Veritabanı kopyası değiştirilmiş veya hasar görmüş. |

## Yedekleme hataları {#backup-errors}

| Mesaj | Çözüm |
|---|---|
| <span class="ci-msg">error: Not enough free disk space for the backup in &lt;dir&gt;: &lt;n&gt; MB needed, &lt;m&gt; MB available. Free space or set ContextIndex:Database:Migrations:BackupDirectory.</span> | Yer açın veya `--output` seçeneğiyle başka bir disk kullanın. |
| <span class="ci-msg">error: The backup copy does not contain the same migration history as the database.</span> | Kopya doğrulanamadı; hiçbir şey saklanmadı. Yeniden çalıştırın; diski denetleyin. |

## Örnekler {#examples}

```bash
contextindex backup
contextindex backup --output /mnt/backup/contextindex
contextindex backup verify /mnt/backup/contextindex/20261122T211956Z-manual
```

PowerShell:

```powershell
contextindex backup --output E:\Backups\ContextIndex
contextindex backup verify E:\Backups\ContextIndex\20261122T211956Z-manual
```

Docker (yedek, veri birimine yazılır):

```bash
docker compose -f compose.release.yaml exec contextindex contextindex backup
```

Geri yükleme, tüm süreçler durdurulmuşken dosyaların kopyalanmasıyla yapılır; adımlar [Yedekleme ve geri yükleme](../installation/backup-and-restore.md) sayfasındadır.

## İlgili sayfalar {#related-pages}

- [Yedekleme ve geri yükleme](../installation/backup-and-restore.md) ve [Yükseltme](../installation/upgrading.md).
- [contextindex migrate](./migrate.md): sürüm yükseltme öncesinde otomatik yedekleme.
- [Veri dizini](../administration/data-directory.md).

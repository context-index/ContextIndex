---
title: "Yedekleme ve geri yükleme"
description: "Yedeklenecek öğeler, contextindex backup ve backup verify, PostgreSQL dökümleri, Docker birimleri, zamanlanmış yedeklemeler ve aynı veya başka bir makinede geri yükleme."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

ContextIndex'in bilgileri, kaynaklar yeniden dizinlenerek her zaman yeniden oluşturulabilir. Yeniden oluşturulamayanlar ise **kullanıcılar, izinler,
API anahtarları, ayarlar, proje tanımları, denetim günlüğü** ve parolaları şifreleyen **anahtarlardır**. Bunları yedekleyin.

## Neler yedeklenmeli {#what-to-back-up}

| Bileşen | Konum | `contextindex backup` kapsamı |
|---|---|---|
| Yönetim veritabanı (kullanıcılar, izinler, projeler, ayarlar, denetim, …) | SQLite `<data>/contextindex.db` veya bir PostgreSQL veritabanı | SQLite: **evet**. PostgreSQL: **hayır**, `pg_dump` kullanın |
| Proje bilgi veritabanları | SQLite `<data>/projects/*.db` veya PostgreSQL `ci_<project>_<hash>` veritabanları | SQLite: **evet**. PostgreSQL: **hayır** |
| Anahtar halkası | `<data>/keys/` | **evet**. `database.json` dosyasının, kaydedilmiş veritabanı parolalarının, OAuth imzalama anahtarlarının ve oturum açma çerezlerinin şifresini çözer. |
| Veritabanı seçimi | `<data>/database.json` (şifrelenmiş bağlantı dizesi) | **evet** |
| Embedding ve sohbet modelleri | `<data>/models`, `<data>/chat-models` | hayır: yeniden indirilebilirler |
| Sohbet ekleri | `<data>/chat-attachments` | hayır: saklamanız gerekiyorsa klasörü kendiniz kopyalayın |
| Eklentiler, Git yansıları, raporlar | `<data>/plugins`, `git-mirrors`, `reports` | hayır: yeniden oluşturulabilirler |
| Eklenti verileri (lisans saati ve diğer eklenti değerleri; ikinci bir kopyası yönetim veritabanındadır) | `<data>/plugin-data` | hayır |
| Günlükler ([günlük deposu](../administration/observability#local-log-store)) | `<data>/logs` veya Gözlemlenebilirlik sayfasında seçilen klasör | hayır: saklamanız gerekiyorsa kendiniz kopyalayın |
| Yapılandırdıysanız anahtar halkasının PFX sertifikası (Linux, macOS) | `ContextIndex:DataProtection:CertificatePath` ayarının gösterdiği konum | hayır: yedeklerle birlikte saklayın |
| Yapılandırmanız (ortam değişkenleri, `appsettings.json`, `.env`) | Veri dizininin dışında | hayır |

:::danger[Anahtar halkasını veritabanlarıyla birlikte saklayın]

Eşleşen `keys/` klasörünü içermeyen bir yedek, `database.json` dosyasının, kaydedilmiş veritabanı parolalarının veya OAuth anahtarlarının şifresini çözemez. Anahtar halkasını
**içeren** bir yedek, veri dizininin kendisi kadar hassastır: şifrelenmiş olarak ve erişimi kısıtlanmış şekilde saklayın. Yedekler hiçbir zaman
tanılama paketlerine dahil edilmez.

:::

## `contextindex backup` {#contextindex-backup}

```bash
contextindex backup [--output <folder>] [--management-only]
```

**Çalışma sırasında tutarlı bir kopya** oluşturur: web sunucusu çalışmaya devam edebilir. SQLite veritabanları `VACUUM INTO` ile kopyalanır (kullanımdaki bir
veritabanının temiz bir kopyası); anahtar halkası ve `database.json` dosyası kopyalanır ve her dosya, SHA-256 özeti ve boyutuyla birlikte `manifest.json` dosyasına kaydedilir.
Bu dosyada ayrıca ürün sürümü, uygulanmış geçişler ve *PostgreSQL databases are NOT included* gibi notlar bulunur. Yedek,
`<name>.partial` adıyla yazılır ve yalnızca doğrulandıktan sonra yeniden adlandırılır.

```text
$ contextindex backup
Backup created and verified: /home/me/.local/share/contextindex/backups/20261122T081500Z-manual
  14 file(s); management database included: yes; SQLite project databases: 6
The backup contains the Data Protection key ring (secrets): store it as securely as the data directory.
```

| Seçenek | Etkisi |
|---|---|
| `--output <folder>` | Yedek klasörünün oluşturulacağı konum. Varsayılan: `<data>/backups` (veya `ContextIndex:Database:Migrations:BackupDirectory`). |
| `--management-only` | Yalnızca yönetim veritabanı, anahtar halkası ve `database.json` dosyası; proje veritabanları dahil edilmez. PostgreSQL ile: anahtar halkası ve `database.json` dosyası, PostgreSQL verilerinin dahil edilmediğini belirten bir notla birlikte. |

Bir yedek klasörü şöyle görünür:

```text
20261122T081500Z-manual/
├── management/contextindex.db
├── projects/<project-id>-<hash>.db   (one per SQLite project database)
├── keys/
├── database.json                      (if present)
└── manifest.json
```

Yükseltme öncesi yedekler otomatik olarak oluşturulur ve `<timestamp>-pre-upgrade-<version>` adıyla kaydedilir. Yedekler **hiçbir zaman otomatik olarak
silinmez**: `<data>/backups` ve `<data>/projects/backups` dizinlerindeki eski yedekleri kendiniz kaldırın.

CLI'yi web sunucusuyla **aynı veri dizinini ve aynı hesabı** kullanarak çalıştırın ([Linux](./linux#3-install-as-a-server-systemd-system-service)
ve [Windows](./windows#run-as-a-windows-service) sayfalarına bakın); aksi takdirde başka, belki de boş bir veri dizinini yedekler.

### Bir yedeği doğrulama {#verify-a-backup}

```bash
contextindex backup verify <backup-folder>
# Backup verified: 14 file(s), created 2026-11-22 08:15:00Z by ContextIndex <version> (manual).
```

Her özeti, SQLite dosyalarının bütünlüğünü ve kaydedilmiş geçiş geçmişini denetler. Kopyaları başka bir
depolama alanına taşıdıktan sonra doğrulayın.

### Zamanlanmış yedeklemeler {#scheduled-backups}

**Linux (cron, hizmet kullanıcısı olarak):**

```bash
# /etc/cron.d/contextindex-backup: every night at 02:30
30 2 * * * contextindex env ContextIndex__DataDirectory=/var/lib/contextindex /opt/contextindex/current/cli/contextindex backup --output /srv/backups/contextindex
```

**Windows (Görev Zamanlayıcı, ContextIndex'i çalıştıran kullanıcı olarak):**

```powershell
$cli = "$env:LOCALAPPDATA\Programs\ContextIndex\contextindex-<version>-win-x64\cli\contextindex.exe"
$action  = New-ScheduledTaskAction -Execute $cli -Argument 'backup --output C:\Backups\ContextIndex'
$trigger = New-ScheduledTaskTrigger -Daily -At 2:30am
Register-ScheduledTask -TaskName 'ContextIndex backup' -Action $action -Trigger $trigger
```

Eski yedek klasörlerini her zamanki saklama politikanıza göre silin ve yedekleri başka bir makineye veya ortama kopyalayın.

## PostgreSQL {#postgresql}

ContextIndex, PostgreSQL veritabanlarını yedeklemez. Yönetim veritabanını **ve her proje veritabanını** `pg_dump` ile yedekleyin veya
platformunuzun yedekleme ya da belirli bir zamana geri yükleme olanaklarını kullanın:

```bash
# the databases of this installation
psql -U contextindex -d postgres -Atc "select datname from pg_database where datname = 'contextindex' or datname like 'ci_%'"
# one dump per database (custom format)
for db in $(psql -U contextindex -d postgres -Atc "select datname from pg_database where datname = 'contextindex' or datname like 'ci_%'"); do
  pg_dump -U contextindex -Fc -f "$db.dump" "$db"
done
# and the key ring and database.json of the data directory
contextindex backup --management-only
```

Proje veritabanlarının adları Yönetim → Veritabanı bağlantıları → Proje veritabanları altında da listelenir.

## Docker {#docker}

**SQLite** (`compose.release.yaml`): yedek, veri birimine yazılır; dışarıya kopyalayın:

```bash
docker compose -f compose.release.yaml exec contextindex contextindex backup
docker compose -f compose.release.yaml cp contextindex:/data/backups ./contextindex-backups
```

**PostgreSQL ek yapılandırması:** `postgres` kapsayıcısındaki veritabanlarının dökümünü alın (süper kullanıcı, güncel dosyalarla oluşturulan
birimlerde `postgres`, eski birimlerde `contextindex` hesabıdır) ve veri biriminin anahtar halkasını yedekleyin:

```bash
F="-f compose.release.yaml -f compose.release.postgres.yaml"
docker compose $F exec -T postgres pg_dump -U postgres -Fc contextindex > contextindex.dump    # and every ci_* database
docker compose $F exec contextindex contextindex backup --management-only
docker compose $F cp contextindex:/data/backups ./contextindex-backups
```

Kapsayıcılar durdurulmuş durumdayken **birimlerin tamamını** yedekleme (örneğin riskli bir değişiklikten önce):

```bash
docker compose -f compose.release.yaml stop
docker run --rm -v <project>_contextindex-data:/data -v "$PWD":/backup alpine tar -czf /backup/contextindex-data.tgz -C /data .
docker compose -f compose.release.yaml start
```

`docker volume ls` komutu, birimlerin tam adlarını gösterir (Compose, adların başına proje adını, genellikle klasör adını ekler).

## Geri yükleme {#restore}

### Aynı makinede (SQLite) {#on-the-same-machine-sqlite}

1. Tüm ContextIndex süreçlerini durdurun (web sunucusu, CLI, kodlama ajanlarınızın MCP sunucuları).
2. Yedeği doğrulayın: `contextindex backup verify <backup-folder>`.
3. Dosyaları geri kopyalayın ve eski WAL dosyalarını kaldırın:

   ```bash
   cp <backup-folder>/management/contextindex.db <data>/contextindex.db
   rm -f <data>/contextindex.db-wal <data>/contextindex.db-shm
   cp <backup-folder>/projects/*.db <data>/projects/          # remove their -wal and -shm files in <data>/projects as well
   cp -r <backup-folder>/keys/. <data>/keys/
   cp <backup-folder>/database.json <data>/                    # if present
   ```

4. Yedeği oluşturan **aynı sürümü** başlatın (veya daha yeni bir sürümü; eski bir sürüm, daha yeni bir veritabanını reddeder).

Yedeklemeden sonra yapılan değişiklikler kaybolur. O zamandan beri değişmiş olan projeler, bir sonraki dizinleme çalışmasında güncellenir.

### PostgreSQL {#postgresql-restore}

Tüm süreçleri durdurun, ardından her dökümü geri yükleyin, örneğin:

```bash
pg_restore -U contextindex --clean --if-exists -d contextindex contextindex.dump
pg_restore -U contextindex --clean --if-exists -d ci_orders_3f2a9c1b07 ci_orders_3f2a9c1b07.dump
```

Artık mevcut olmayan bir veritabanını önce hazırlık kullanıcısının sahipliğinde oluşturun:
`createdb -U contextindex ci_orders_3f2a9c1b07` (pgvector, `template1` şablonundan gelir). Gerekirse `keys/` klasörünü ve `database.json` dosyasını
`--management-only` seçeneğiyle oluşturulan yedekten geri yükleyin, ardından ContextIndex'i başlatın.

### Başka bir makinede {#restore-on-another-machine}

1. ContextIndex'in aynı sürümünü (veya daha yeni bir sürümünü) yükleyin.
2. Veri dizinini yukarıda açıklandığı gibi yeni makinenin veri dizinine geri yükleyin (veya `ContextIndex__DataDirectory` ayarını geri yüklenen
   klasöre ayarlayın).
3. Yapılandırmanızı (ortam değişkenleri, `.env`) ve Linux ile macOS'ta anahtar halkasının PFX sertifikasını geri yükleyin.
4. **Kaynak klasörleri** denetleyin: yolları eski makinede oldukları şekliyle saklanır. Kaynaklar artık başka bir konumdaysa projelerdeki
   klasör yollarını değiştirin (yalnızca yöneticiler), ardından dizinleyin.

:::warning[Windows: anahtar halkası hesaba aittir]

Windows'ta anahtar halkası, ContextIndex'i çalıştıran kullanıcı hesabı için DPAPI ile korunur. Başka bir makinede veya başka bir
hesap altında şifresi çözülemez: herkesin yeniden oturum açması gerekir; kaydedilmiş veritabanı parolaları ve şifrelenmiş `database.json` dosyası
(kurulumda seçilen bir PostgreSQL yönetim veritabanı) okunamaz. Bu durumda PostgreSQL bağlantısını yeniden girin (veya
yapılandırma yoluyla ayarlayın) ve parolayı Veritabanı bağlantıları altında yeniden kaydedin. Linux ve macOS'ta anahtar halkasını taşınabilir ve şifrelenmiş hâle getirmek için bir PFX sertifikası
(`ContextIndex:DataProtection:CertificatePath`) kullanın.

:::

## Yedeklerinizi test edin {#test-your-backups}

Zaman zaman bir yedeği test makinesine (veya `--data` seçeneğiyle geçici bir veri dizinine) geri yükleyin ve oturum açın. Hiç
geri yüklenmemiş bir yedek, yedek değil bir umuttur.

```bash
contextindex info --data /tmp/ci-restore-test     # after copying a backup into /tmp/ci-restore-test
```

## İlgili sayfalar {#related-pages}

- [Yükseltme](./upgrading)
- [contextindex backup](../cli/backup)
- [Veri dizini](../administration/data-directory)
- [Kaldırma](./uninstall)

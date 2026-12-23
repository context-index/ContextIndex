---
title: "Kaldırma"
description: "ContextIndex'i kaldır: durdur, programı kaldır ve veri dizininin, modellerin, yedeklerin, PostgreSQL veritabanlarının ve Docker birimlerinin ne olacağına karar ver."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

ContextIndex'i kaldırmanın birbirinden bağımsız iki bölümü vardır: **programı** (bir klasör veya kapsayıcı) kaldırmak ve istersen
**verileri** (veri dizini, PostgreSQL veritabanları, Docker birimleri) kaldırmak. Program, veri kaybı olmadan istediğin zaman kaldırılabilir:
daha sonra aynı veri diziniyle yapılan bir kurulum, kaldığın yerden devam eder. **Kaynak klasörlerine asla dokunulmaz**: ContextIndex
bunları yalnızca okur.

:::tip[Geri dönme ihtimalin varsa önce yedek al]

`contextindex backup` komutu kullanıcıları, ayarları, projeleri ve anahtar halkasını kaydeder. Bkz. [Yedekleme ve geri yükleme](./backup-and-restore).

:::

## 1. ContextIndex'i durdur {#1-stop-contextindex}

| Kurulum | Durdurma ve otomatik başlatmayı kaldırma |
|---|---|
| Elle başlatılmış | Konsol penceresini kapat veya <kbd>Ctrl</kbd>+<kbd>C</kbd> tuşlarına bas. |
| Windows zamanlanmış görevi | `Stop-ScheduledTask ContextIndex; Unregister-ScheduledTask ContextIndex -Confirm:$false` (oluşturduysan `'ContextIndex backup'` görevi için de uygula) |
| Windows hizmeti | Yönetici yetkileriyle açılmış bir terminalde `contextindex service uninstall` komutunu çalıştır (hizmeti durdurur ve kaldırır; `C:\ProgramData\ContextIndex` veri dizini korunur). Bir sarmalayıcıyla kurulmuş hizmeti sarmalayıcının araçlarıyla kaldır. |
| Linux kullanıcı hizmeti | `systemctl --user disable --now contextindex; rm ~/.config/systemd/user/contextindex.service` |
| Linux sistem hizmeti | `sudo contextindex service uninstall` veya elle `sudo systemctl disable --now contextindex; sudo rm /etc/systemd/system/contextindex.service; sudo systemctl daemon-reload`. `contextindex` hizmet kullanıcısı ve `/var/lib/contextindex` dizini kalır: `sudo userdel contextindex` komutunu çalıştır ve veri dizinini aşağıda açıklandığı gibi sil. |
| macOS başlatma aracısı | `launchctl bootout gui/$(id -u)/org.contextindex.web; rm ~/Library/LaunchAgents/org.contextindex.web.plist` |
| macOS launchd arka plan hizmeti | `sudo contextindex service uninstall` veya elle `sudo launchctl bootout system/local.contextindex; sudo rm /Library/LaunchDaemons/local.contextindex.plist`. `_contextindex` hizmet kullanıcısı, `/Library/Application Support/ContextIndex` ve `/Library/Logs/ContextIndex` kalır: `sudo dscl . -delete /Users/_contextindex; sudo dscl . -delete /Groups/_contextindex` komutlarını çalıştır ve veri dizinini aşağıda açıklandığı gibi sil. |
| Docker | `docker compose -f compose.release.yaml down` (kullanıyorsan PostgreSQL ek yapılandırma dosyasını da ekle) |

ContextIndex'i kodlama ajanlarının MCP yapılandırmasından da kaldır (Claude Code için: `claude mcp remove contextindex`); aksi takdirde
`contextindex mcp` komutunu başlatmayı deneyeceklerdir.

## 2. Programı kaldır {#2-remove-the-program}

Arşivi çıkardığın klasörü sil (tüm sürümler):

| Platform | Tipik klasör |
|---|---|
| Windows | `%LOCALAPPDATA%\Programs\ContextIndex\` |
| Linux | `~/.local/opt/contextindex-<version>-<platform>/` veya sunucu için `/opt/contextindex/` |
| macOS | `~/Applications/ContextIndex/` |

Ardından program için eklediklerini kaldır: `cli` klasörünün `PATH` girdisi (Windows: *Hesabınız için ortam değişkenlerini düzenleyin*),
`~/.local/bin/contextindex` sembolik bağlantısı, `ContextIndex__*` ortam değişkenleri, sunucudaki `/etc/contextindex/` dizini ve hizmet kullanıcısı
(`sudo userdel contextindex`).

ContextIndex kendiliğinden kayıt defteri girdileri yazmaz, sürücü kurmaz ve sistem hizmetleri eklemez. Docker: görüntüyü
`docker image rm ghcr.io/context-index/contextindex:<version>` komutuyla kaldır.

## 3. Verileri kaldır (isteğe bağlı) {#3-remove-the-data-optional}

:::danger[Bu işlem geri alınamaz]

Veri dizinini kaldırmak tüm kullanıcıları, API anahtarlarını, ayarları, projeleri, dizinleri, indirilmiş modelleri ve bu dizinde saklanan
**yedekleri**, ayrıca bunların şifresini çözen anahtar halkasını siler. Başka bir yerde saklanan yedeklerin şifresi, bu anahtar halkasının bir kopyası olmadan çözülemez.

:::

### Veri dizini {#the-data-directory}

| Platform | Varsayılan veri dizini |
|---|---|
| Windows | `%LOCALAPPDATA%\ContextIndex` |
| macOS | `~/Library/Application Support/ContextIndex` |
| Linux | `$XDG_DATA_HOME/contextindex` veya `~/.local/share/contextindex` (sunucu yerleşimi için `/var/lib/contextindex`) |
| Başka bir konum | `ContextIndex__DataDirectory` veya `CONTEXTINDEX_DATA` değişkeninin işaret ettiği konum |

Programı kaldırmadan önce `contextindex info` komutu veri dizinini gösterir. İçeriği:

| Klasör veya dosya | İçerik | Boyut |
|---|---|---|
| `contextindex.db` (+ `-wal`, `-shm`) | Yönetim veritabanı (SQLite) | küçük ile orta arası |
| `projects/` | SQLite proje veritabanları ve yükseltme öncesi kopyaları | en büyük bölüm: büyük proje başına birkaç GB'a kadar |
| `models/`, `chat-models/` | Embedding modelleri (her biri 135 MB ile 2,4 GB arası) ve sohbet modelleri (her biri 0,5 ile 4,7 GB arası) | büyük |
| `backups/` | `contextindex backup` komutuyla ve yükseltmelerden önce oluşturulan yedekler | her biri veritabanlarının bir kopyası |
| `keys/`, `database.json` | Anahtar halkası ve veritabanı seçimi | çok küçük |
| `logs/` | [Günlük deposu](../administration/observability#local-log-store): uygulama ve güvenlik günlüğü | sınır konmadıkça büyür |
| `git-mirrors/`, `plugins/`, `plugin-data/`, `plugin-native/`, `reports/`, `updates/`, `certificates/`, `locks/` | Uzak depoların yansıları, eklentiler, raporlar, indirilmiş güncelleme arşivleri, sertifikalar, kilit dosyaları | değişken |

Bazı konumlar veri dizininin dışında olacak şekilde yapılandırılabilir; yapılandırmandaki `ContextIndex:Chat:ModelsDirectory`,
`ContextIndex:Storage:SqliteDirectory`, `ContextIndex:Database:Migrations:BackupDirectory`, `ContextIndex:Updates:DownloadDirectory` ve
`ContextIndex:Plugins:Directory` ayarlarını kontrol et.

```powershell
# Windows
Remove-Item -Recurse -Force "$env:LOCALAPPDATA\ContextIndex"
```

```bash
# Linux (personal installation) / macOS
rm -rf ~/.local/share/contextindex
rm -rf ~/Library/Application\ Support/ContextIndex
```

**Yalnızca modeller:** diğer her şeyi koruyarak yer açmak için Yapay zekâ → Modeller ve Embedding'ler ve Yapay zekâ → Yerel yapay zekâ modelleri
altındaki modelleri sil (veya `contextindex models delete <model>` komutunu kullan); modeller tekrar indirilebilir.

### PostgreSQL veritabanları {#postgresql-databases}

PostgreSQL kullanıldığında veriler veri dizininde değil, sunucuda bulunur. Bu kuruluma ait veritabanlarını listele:

```sql
SELECT datname FROM pg_database WHERE datname = 'contextindex' OR datname LIKE 'ci\_%';
```

`contextindex`, yönetim veritabanının varsayılan adıdır (seninki farklı olabilir); `ci_<project>_<hash>` ise proje veritabanlarıdır.
Bunlara, ContextIndex'in bir yönetici kaldırana kadar tuttuğu silinmiş projelerin veritabanları da dahildir. Bu veritabanlarını süper kullanıcı
veya sahipleri olarak sil; rolleri de başka kimse kullanmıyorsa sil:

```sql
DROP DATABASE "ci_orders_3f2a9c1b07";     -- once per project database
DROP DATABASE contextindex;
DROP ROLE contextindex_runtime;           -- if you created a runtime role
DROP ROLE contextindex;
```

Önce `ci_` veritabanlarının bu kuruluma ait olduğunu kontrol et: birden fazla kurulum aynı sunucuyu paylaşabilir.

### Docker birimleri {#docker-volumes}

```bash
docker compose -f compose.release.yaml down --volumes                                         # SQLite: data and models
docker compose -f compose.release.yaml -f compose.release.postgres.yaml down --volumes        # also the PostgreSQL volume
```

`--volumes` seçeneği, Compose projesinin adlandırılmış birimlerini (`contextindex-data`, `contextindex-models`, `contextindex-postgres`) kaldırır.
Bu seçenek olmadan `down` komutu bunları korur ve daha sonra çalıştırılan `up` komutu aynı verilerle devam eder.

## Diğer izler {#other-traces}

| Öğe | Konum | Kaldırma |
|---|---|---|
| Tarayıcının `127.0.0.1:5184` için sakladığı çerezler ve ayarlar | Tarayıcın | İstersen tarayıcıdaki site verilerini sil. |
| MCP istemcisi yapılandırması | `.mcp.json`, `.vscode/mcp.json`, `.cursor/mcp.json`, `claude_desktop_config.json`, Claude Code ayarları | `contextindex` girdisini kaldır. |
| Diğer makinelerdeki ajanlara verilen API anahtarları ve OAuth token'ları | Ajanların yapılandırması | Bunları kaldır; sunucu kaldırıldığında zaten çalışmazlar. |
| Günlükler | `<data>/logs/` (başka bir klasör seçilmediyse veri dizini ile birlikte silinir), konsol, systemd günlüğü, `~/Library/Logs/ContextIndex.log` (yapılandırdıysan), Docker günlüğü | Oluşturduysan günlük dosyasını sil. |

## İlgili sayfalar {#related-pages}

- [Yedekleme ve geri yükleme](./backup-and-restore)
- [Veri dizini](../administration/data-directory)

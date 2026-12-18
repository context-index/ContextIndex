---
title: "Kurulum"
description: "ContextIndex'i nasıl kuracağınızı seçin: platforma özel sürüm arşivi, Docker, SQLite veya PostgreSQL; neyin nereye kurulduğu."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

ContextIndex, yerel bir kurulum paketiyle (Windows, macOS, Debian, Ubuntu, Fedora, RHEL), bir arşiv çıkarılarak veya bir kapsayıcı
başlatılarak kurulur. Arşiv için kurulum programı, kayıt defteri girdisi veya sistem genelinde bir değişiklik gerekmez: program bir klasörden oluşur ve
sakladığı her şey **veri dizininde** bulunur.

## Kurulumunuzu seçin {#choose-your-installation}

| Durum | Kurulum | Veritabanı | Mod |
|---|---|---|---|
| Kendi Windows bilgisayarınız | [Windows](./installation/windows) | [SQLite](./installation/sqlite) | Yerel |
| Kendi Linux iş istasyonunuz | [Linux](./installation/linux) | SQLite | Yerel |
| Apple Silicon işlemcili bir Mac | [macOS](./installation/macos) | SQLite | Yerel |
| Hızlı bir deneme veya standart olarak kapsayıcı kullanımı | [Docker](./installation/docker) | SQLite | Yerel |
| Bir ekip için sunucu | systemd hizmetiyle [Linux](./installation/linux) veya PostgreSQL ek yapılandırmasıyla [Docker](./installation/docker) | [pgvector ile PostgreSQL](./installation/postgresql) | [Merkezi](./administration/deployment-modes) |

Tüm kurulumlar aynı özelliklere sahiptir. Yerel yapay zekâ sohbeti için GPU hızlandırması yalnızca Windows x64 ve Linux x64
sürüm arşivlerinde kullanılabilir (bkz. [Sistem gereksinimleri](./getting-started/system-requirements#gpu-optional)); Windows ARM64'te
sohbet CPU üzerinde çalışır. Intel Mac'ler sunucuyu değil, yalnızca [istemci aracını](./installation/client-agent) alır
([Windows ARM64 ve Intel Mac'ler](./getting-started/system-requirements#windows-arm64-and-intel-macs)).

## Neyin nereye kurulduğu {#what-is-installed-where}

| Bileşen | Konum | Yükseltme sırasında değiştirilir mi? |
|---|---|---|
| Program: `web/` (web barındırıcısı) ve `cli/` (komut satırı aracı ve yerel MCP sunucusu) | Arşivi çıkardığınız klasör veya kapsayıcı görüntüsü | evet: her sürüm için yeni bir klasör |
| Veriler: veritabanları, anahtar halkası, modeller, Git yansıları, eklentiler, yedekler | [Veri dizini](./administration/data-directory) | hayır: yerinde kalır ve yükseltilir |
| PostgreSQL veritabanları (yalnızca PostgreSQL kullanıldığında) | PostgreSQL sunucunuz | hayır: `contextindex migrate --confirm-backup` komutuyla yükseltilir |

Varsayılan veri dizini:

| Platform | Veri dizini |
|---|---|
| Windows | `%LOCALAPPDATA%\ContextIndex` |
| macOS | `~/Library/Application Support/ContextIndex` |
| Linux | `$XDG_DATA_HOME/contextindex`, aksi durumda `~/.local/share/contextindex` |
| Docker | Kapsayıcı içindeki `/data` dizini (`contextindex-data` birimi) |

Varsayılan konum, ContextIndex'i çalıştıran **kullanıcı hesabına** bağlıdır. Başka bir klasör kullanmak için
`ContextIndex__DataDirectory` (veya `CONTEXTINDEX_DATA`) ortam değişkenini web barındırıcısı **ve** CLI ile MCP sunucusu için ayarlayın veya
CLI'ye `--data <folder>` parametresini iletin.

## Kurulum paketleri {#installer-packages}

**ContextIndex'in sürekli çalıştığı tek bir makine** için kurulum paketi en basit yoldur: programı kurar, `contextindex` komutunu `PATH` içine koyar ve
hizmeti kaydedip başlatır (`contextindex service install`). Her sürümde arşivlerin yanında şu paketler bulunur:

| Dosya | Hedef | Kurulum yeri |
|---|---|---|
| `contextindex-<version>-win-x64.msi`, `contextindex-<version>-win-arm64.msi` | Windows x64, Windows ARM64 | `C:\Program Files\ContextIndex` |
| `contextindex-<version>-osx-arm64.pkg` | Apple Silicon'lu macOS | `/usr/local/contextindex` |
| `contextindex-<version>-linux-x64.deb`, `contextindex-<version>-linux-arm64.deb` | Debian ve Ubuntu | `/opt/contextindex` |
| `contextindex-<version>-linux-x64.rpm`, `contextindex-<version>-linux-arm64.rpm` | Fedora, RHEL ve uyumlu dağıtımlar | `/opt/contextindex` |

Tüm paketler `SHA256SUMS.txt` içinde listelenir ([İndirmeyi doğrulama](./installation/verify-download)). Komutlar ve her paketin yaptıkları
platform sayfalarındadır: [Windows](./installation/windows#installer-package), [macOS](./installation/macos#installer-package),
[Linux](./installation/linux#installer-package). Hizmetin kullanıcı hesabınızınkinden farklı, **kendi veri dizini** vardır ve
bir paketi kaldırmak bu dizini asla silmez. Kendi hesabınızla kişisel kullanım için, yani ContextIndex'in veri dizininizi (ve Windows'ta
GPU'yu) koruduğu durumda, arşiv hâlâ daha iyi seçimdir. Paketle yapılan kurulumlar paket yöneticisiyle veya daha yeni bir
kurulum programıyla yükseltilir ([Yükseltme](./installation/upgrading#installer-packages)); uygulama içi güncelleyici bunların yerini almaz.

## Sürüm arşivi {#the-release-archive}

Her sürüm şu dosyaları içerir:

| Dosya | İçerik |
|---|---|
| `contextindex-<version>-win-x64.zip` | Windows x64 |
| `contextindex-<version>-win-arm64.zip` | Windows ARM64 |
| `contextindex-<version>-linux-x64.tar.gz` | Linux x64 (glibc) |
| `contextindex-<version>-linux-arm64.tar.gz` | Linux ARM64 |
| `contextindex-<version>-osx-arm64.tar.gz` | Apple Silicon üzerinde macOS |
| `contextindex-<version>-docker.zip` | PostgreSQL ile Docker için [başlatma dosyaları](./installation/docker#start-file) ve Compose dosyaları |
| `SHA256SUMS.txt` | Sürümdeki her dosyanın SHA-256 sağlama toplamı |
| `SHA256SUMS.txt.sigstore.json` | `SHA256SUMS.txt` dosyasının anahtarsız Sigstore imzası |
| `*.spdx.json` | Yazılım bileşen listeleri (SPDX 2.3) |
| `ContextIndex.Cli.<version>.nupkg`, `ContextIndex.Cli.<rid>.<version>.nupkg` | .NET aracı olarak CLI: bir yönlendirme paketi ve her platform için bir paket (`win-x64`, `win-arm64`, `linux-x64`, `linux-arm64`, `osx-arm64`). İsteğe bağlıdır, .NET 11 SDK bulunan makineler içindir; bkz. [CLI başvurusu](../cli/index.md#net-tool) |

Bir arşiv tek bir klasör içerir:

```text
contextindex-<version>-<platform>/
├── web/                    the web host: ContextIndex.Web(.exe), appsettings.json, the native libraries
├── cli/                    the CLI and local MCP server: contextindex(.exe)
├── LICENSE.md
├── THIRD-PARTY-NOTICES.md
├── README.md
├── CHANGELOG.md
└── VERSION
```

Arşivler **kendi kendine yeterlidir** (.NET 11 çalışma zamanını içerirler; başka bir şeyin kurulması gerekmez) ve **tek dosyalı değildir**:
yerel kitaplıklar ve eklentiler klasörden yüklenir; bu nedenle klasörün bütünlüğünü koruyun.

### İndirilen dosyayı doğrulayın {#verify-the-download}

```bash
sha256sum -c SHA256SUMS.txt --ignore-missing
```

`SHA256SUMS.txt` dosyası, Release işlem hattı tarafından Sigstore ile anahtarsız olarak imzalanır ve her dosyanın bir derleme kökeni tasdiki vardır.
[İndirilen bir dosyayı doğrulama](./installation/verify-download) sayfasında Windows, macOS ve Linux komutları, cosign ile imza denetimi,
.NET aracı ve Docker görüntüsü için komutlar bulunur:

```bash
gh attestation verify contextindex-<version>-linux-x64.tar.gz --repo context-index/ContextIndex
```

:::note[Kod imzalama]

macOS ikili dosyaları ad-hoc olarak imzalanmıştır ve noter onayına sahip değildir: karantina özniteliğini kaldırana kadar macOS bu dosyaları engeller (bkz.
[macOS](./installation/macos#gatekeeper-and-quarantine)). Windows ikili dosyaları Authenticode ile imzalanmamıştır: Windows SmartScreen, bu dosyaları
ilk kez başlattığınızda uyarı verebilir (bkz. [Windows](./installation/windows#smartscreen)). Her iki uyarı da
[İndirilen bir dosyayı doğrulama](./installation/verify-download#windows-smartscreen) sayfasında açıklanmıştır.

:::

## Her kurulumun adımları {#the-steps-of-every-installation}

1. Programı kurun (arşivi çıkarın veya görüntüyü çekin).
2. Web barındırıcısını başlatın ve `http://127.0.0.1:5184` adresini açın.
3. [İlk çalıştırma kurulumunu](./getting-started/first-run-setup) tamamlayın: veritabanını seçin ve yöneticiyi oluşturun.
4. İsteğe bağlı: anlamsal arama için embedding modelini indirin (Yapay zekâ → Modeller ve Embedding'ler).
5. Projeler ekleyin, bunları dizinleyin ve kodlama ajanlarınızı bağlayın ([Hızlı başlangıç](./getting-started/quick-start)).
6. Kalıcı kullanım için: ContextIndex'i [hizmet olarak](./administration/running-as-a-service) (Windows ve Linux üzerinde
   `contextindex service install` komutuyla) veya oturum açıldığında çalıştırın ve [yedeklemeleri](./installation/backup-and-restore) planlayın.

## Bu bölümdeki sayfalar {#pages-of-this-section}

- [Windows](./installation/windows), [Linux](./installation/linux), [macOS](./installation/macos): sürüm arşivi, başlatma, arka planda çalıştırma, güvenlik duvarı,
  GPU sürücüleri.
- [Docker ve Docker Compose](./installation/docker): görüntü, Compose dosyaları, `.env` değişkenleri, PostgreSQL ek yapılandırması.
- [İndirilen bir dosyayı doğrulama](./installation/verify-download): sağlama toplamları, anahtarsız imza, derleme kökeni, SmartScreen ve Gatekeeper.
- [SQLite](./installation/sqlite) ve [pgvector ile PostgreSQL](./installation/postgresql): veritabanları.
- [Yükseltme](./installation/upgrading), [Yedekleme ve geri yükleme](./installation/backup-and-restore), [Kaldırma](./installation/uninstall).

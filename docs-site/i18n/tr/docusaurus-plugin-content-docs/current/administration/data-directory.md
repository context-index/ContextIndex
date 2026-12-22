---
title: Veri dizini
description: ContextIndex'in veritabanlarını, modellerini, anahtarlarını, eklentilerini ve günlüklerini nerede tuttuğu, her dosya ve klasörün ne olduğu, nasıl taşınacağı, izinleri ve nelerin yedekleneceği.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

**Veri dizini**, ContextIndex'in diskte sakladığı her şeyi içerir: yönetim veritabanı (SQLite kullanıldığında), proje veritabanları,
indirilen modeller, saklanan gizli bilgileri şifreleyen anahtar halkası, eklentiler, Git yansıları ve yedekler. Program klasörü yalnızca
programı içerir; yükseltme sırasında verilerinize dokunmadan bu klasörü değiştirebilirsiniz.

Yöneticiler yolu [Tanılama](./diagnostics) ve [Veritabanı](./database) sayfalarında görebilir.

## Nerede bulunur {#where-it-is}

ContextIndex, aşağıdakilerden ayarlanmış olan ilkini kullanır:

1. `ContextIndex:DataDirectory` yapılandırma anahtarı (`ContextIndex__DataDirectory` ortam değişkeni; CLI ayrıca
   `--data <folder>` seçeneğini kabul eder);
2. `CONTEXTINDEX_DATA` ortam değişkeni;
3. işletim sisteminin varsayılanı:

| Sistem | Varsayılan |
|---|---|
| Windows | `%LOCALAPPDATA%\ContextIndex` (örneğin `C:\Users\<you>\AppData\Local\ContextIndex`) |
| macOS | `~/Library/Application Support/ContextIndex` |
| Linux | `$XDG_DATA_HOME/contextindex` veya `XDG_DATA_HOME` ayarlanmadığında `~/.local/share/contextindex` |
| Docker görüntüsü | `/data` (`ContextIndex__DataDirectory=/data`, bir birim) |

Yapılandırılmış bir yoldaki ortam değişkenleri genişletilir (`%ProgramData%\ContextIndex`). Klasör yoksa oluşturulur.

:::warning[Bir hizmetin kendi veri dizini vardır]

Varsayılan, işlemi çalıştıran **hesabın** bir klasörüdür. Bir Windows hizmeti (*LocalService*) veya systemd hizmeti
(`contextindex` kullanıcısı) sizin hesabınızdan farklı bir hesapla çalışır; bu nedenle yapılandırılmadığında o hesabın klasöründe
yeni, boş bir kurulum başlatır. Bu yüzden `contextindex service install` komutu ve örnekler veri dizinini açıkça ayarlar:
Windows'ta `%ProgramData%\ContextIndex`, Linux'ta `/var/lib/contextindex`. Veri dizini yapılandırılmamış bir hizmet her başlangıçta
günlüğe bir uyarı yazar. Etkileşimli olarak oluşturduğunuz kurulumu hizmet olarak çalıştırmak için
[Hizmet olarak çalıştırma](./running-as-a-service.md#data-directory-of-a-service) sayfasına bakın.

:::

:::warning[Web sunucusu, CLI ve MCP sunucusu için tek bir veri dizini]

Komut satırı aracı ve bir yapay zekâ istemcisi tarafından başlatılan MCP sunucusu (`contextindex mcp`), `appsettings.json` dosyasını
değil, yalnızca ortam değişkenlerini okur. Veri dizinini taşıdığınızda, hepsinin aynı verileri kullanması için kullanıcı veya hizmet
hesabına `ContextIndex__DataDirectory` ya da `CONTEXTINDEX_DATA` ortam değişkenini ayarlayın. Farklı bir veri dizini kullanan CLI,
boş bir kurulum görür.

:::

## İçinde neler bulunur {#what-is-in-it}

| Dosya veya klasör | İçerik |
|---|---|
| `contextindex.db` (`-wal` ve `-shm` ile birlikte) | SQLite yönetim veritabanı: kullanıcılar, projeler, ayarlar, dizinleme çalışmaları, denetim günlüğü, izleme verileri, sohbet konuşmaları. Yönetim veritabanı PostgreSQL olduğunda kullanılmaz. |
| `contextindex.db.schema.lock` | Bir işlem şemayı denetlerken veya yükseltirken tutulur; böylece iki işlem aynı anda yükseltme yapmaz. |
| `database.json` | İlk çalıştırma kurulumunda veya [Veritabanı](./database) sayfasında seçilen veritabanı (anahtar halkasıyla şifrelenmiş PostgreSQL bağlantısı). Yapılandırma (`ContextIndex:Database:*`) buna göre önceliklidir. |
| `setup-connector.json` | Yalnızca ilk çalıştırma kurulumu ile yeniden başlatma arasında bulunur: proje veritabanları için şifrelenmiş, kaydedilmeyi bekleyen PostgreSQL bağlantısı. |
| `projects/` | Proje başına bir SQLite veritabanı (`ContextIndex:Storage:SqliteDirectory` ayarıyla taşınır). PostgreSQL kullanan projelerin veritabanları ise sunucuda bulunur. |
| `models/` | Embedding modelleri; model başına bir klasör (`model.onnx`, `tokenizer.json`, …). |
| `chat-models/` | Yerel sohbet modelleri (GGUF dosyaları), GPU öz sınamasının sonuçları (`.gpu-selftest.json`) ve NVIDIA hızlandırma paketiyle bir kez derlenen CUDA çekirdekleri (`.cuda-cache/`); `ContextIndex:Chat:ModelsDirectory` ayarıyla taşınır. |
| `chat-attachments/` | Sohbet sorularına eklenen resimler ve dosyalar, her konuşma için bir klasör; konuşmayla birlikte silinir. `ContextIndex:Chat:AttachmentsDirectory` ayarıyla taşınır. |
| `keys/` | Data Protection anahtar halkası ve oluşturulan OAuth imzalama ve şifreleme anahtarları. **Gizli.** |
| `certificates/` | Veritabanı bağlantılarının dosya adıyla başvurabileceği kök sertifikalar ([Veritabanı bağlantıları](./database-connections), TLS). |
| `plugins/` | Yüklü eklentiler (`ContextIndex:Plugins:Directory` ayarıyla taşınır); `plugin-native/` klasörü bunların yerel kitaplıklarını içerir. |
| `plugin-data/` | Eklentilerin korunan değerleri (örneğin lisans saati), eklenti başına bir klasör. |
| `git-mirrors/` | Projelerin okuduğu uzak Git depolarının klonları. |
| `locks/` | Dizinleme sırasında proje başına bir kilit dosyası; böylece iki işlem aynı projeyi aynı anda dizinlemez. İşlem sona erdiğinde işletim sistemi kilidi serbest bırakır. |
| `backups/` | Doğrulanmış yedekler (`contextindex backup` komutuyla ve SQLite için her şema yükseltmesinden önce oluşturulur). **Anahtar halkasını içerirler.** `ContextIndex:Database:Migrations:BackupDirectory` ayarıyla taşınırlar. |
| `updates/` | Güncelleme denetimi sırasında yapılan doğrulanmış indirmeler (`ContextIndex:Updates:DownloadDirectory`). |
| `logs/` | [Günlük deposu](./logs#the-log-store-on-disk): `contextindex-yyyyMMdd-NNN.jsonl` biçimindeki uygulama günlüğü (eski dosyalar `.jsonl.gz` biçiminde sıkıştırılır) ve `logs/security/` klasöründeki güvenlik günlüğü. Sınırlar ayarlanmadıkça süresiz saklanır; [Gözlemlenebilirlik](./observability#local-log-store) sayfasında başka bir klasör veya paylaşım seçilebilir. |
| `setup-token.json` | Yalnızca ilk yönetici oluşturulana kadar bulunur: [ilk çalıştırma kurulumunun](../getting-started/first-run-setup) tek kullanımlık kurulum token'ının özeti ve geçerliliği (token'ın kendisi asla saklanmaz; yalnızca sahibi okuyabilir). Kurulum tamamlandığında silinir. |
| `contextindex.running` | Web sunucusu çalışırken bulunur. Sonraki başlangıçta hâlâ mevcutsa önceki çalışmanın düzgün sona ermediğini (çökme, elektrik kesintisi, işlemin zorla sonlandırılması) gösterir ve yöneticilere bildirim gönderilir. |

## Anahtar halkası {#the-key-ring}

Saklanan gizli bilgiler (`database.json` dosyasındaki ve Veritabanı bağlantılarındaki PostgreSQL parolaları, bildirim kanalı gizli
bilgileri, eklenti gizli bilgileri, OAuth anahtarları) ASP.NET Core Data Protection ile şifrelenir. Anahtarları `keys/` klasöründe bulunur:

- **Windows**: anahtarların kendileri de ContextIndex'i çalıştıran hesap için DPAPI ile şifrelenir. Bunları yalnızca o Windows hesabı
  okuyabilir; bu nedenle CLI komutlarını (`contextindex backup`, `migrate`, `index`) hizmetle aynı hesap altında çalıştırın.
- **Linux ve macOS**: sertifika kullanılmadığında anahtarlar şifrelenmeden saklanır ve klasör izinleriyle korunur. Bunları şifrelemek
  için `ContextIndex:DataProtection:CertificatePath` ve `…:CertificatePassword` ayarlarıyla bir PFX sertifikası yapılandırın.
- **Sertifika kullanıldığında** (her sistemde): anahtarlar bu sertifikayla şifrelenir; sertifikayı ve parolasını veri dizininin dışında
  saklayın.

Anahtar halkası olmadan şifrelenmiş gizli bilgiler okunamaz: geri yüklenen bir veritabanı için tüm PostgreSQL parolalarının ve kanal
gizli bilgilerinin yeniden girilmesi gerekir. `keys/` klasörünü veritabanlarıyla birlikte yedekleyin ve başkalarının okuyabileceği bir
yere asla kopyalamayın.

## İzinler {#permissions}

Windows dışındaki sistemlerde ContextIndex, veri dizinini ve `keys/` klasörünü oluştururken veya açarken yalnızca sahiplerinin
erişebileceği şekilde ayarlar (`0700` modu); işlemin sahibi olmadığı bir klasör (bağlanmış bir birim), operatörün verdiği izinleri korur.
Windows'ta varsayılan klasör, `%LOCALAPPDATA%` klasörünün izinlerini devralır (yalnızca kullanıcı); hizmet hesabı için, o hesaba tam
denetim izni veren bir veri dizini gerekir. `contextindex service install` komutu, `%ProgramData%\ContextIndex` klasörünü yalnızca
SYSTEM, Administrators ve hizmet hesabının erişebileceği şekilde oluşturur.

Projelerin kaynak klasörleri hiçbir zaman veri dizininin içinde bulunamaz: böyle bir klasör reddedilir.

## Veri dizinini taşıma {#moving-the-data-directory}

1. ContextIndex'i durdurun (web sunucusunu ve bir yapay zekâ istemcisinin başlattığı tüm MCP sunucularını).
2. Yedek oluşturun: `contextindex backup` (veya her şey durdurulmuşken klasörü kopyalayın).
3. `keys/` dahil tüm klasörü yeni konuma taşıyın.
4. ContextIndex'i çalıştıran hesap ve CLI kullanan kullanıcılar için `ContextIndex__DataDirectory` (veya `CONTEXTINDEX_DATA`) ortam
   değişkenini yeni yola ayarlayın.
5. ContextIndex'i başlatın ve [Tanılama](./diagnostics) sayfasında yolu kontrol edin.

Windows'ta DPAPI ile korunan anahtar halkası yalnızca aynı Windows hesabı tarafından okunabilir: aynı hesap içinde taşıyın veya önce
bir sertifika yapılandırın.

## Yedekler {#backups}

`contextindex backup` komutu, SQLite yönetim veritabanının, isteğe bağlı olarak SQLite proje veritabanlarının
(`--management-only` kullanılmadığında), anahtar halkasının ve `database.json` dosyasının tutarlı, doğrulanmış bir kopyasını `backups/`
klasörüne (veya `--output <dir>` ile belirtilen klasöre) yazar; `contextindex backup verify
<dir>` komutu bir yedeği yeniden denetler. Yedek, `<name>.partial` adıyla yazılır ve yalnızca doğrulamadan sonra yeniden adlandırılır;
böylece kesintiye uğrayan bir yedekleme hiçbir zaman tamamlanmış bir yedekle karıştırılmaz. PostgreSQL veritabanları ContextIndex
tarafından hiçbir zaman kopyalanmaz (yedeğin `manifest.json` dosyası bunu belirtir): bunları `pg_dump` ile veya veritabanı hizmetinizin
yedekleme olanaklarıyla yedekleyin. Modellerin ve Git yansılarının yedeklenmesi gerekmez: yeniden indirilir ve klonlanırlar.
Günlük dosyaları (`logs/` veya [Gözlemlenebilirlik](./observability#local-log-store) sayfasında ayarlanan klasör), `contextindex backup`
kapsamına girmez: günlüklerin saklanması gerektiğinde, örneğin güvenlik günlüğü için, bu klasörü dosya yedeklerinize dahil edin.
[Yedekleme ve geri yükleme](../installation/backup-and-restore) sayfasına bakın.

## Disk alanı {#disk-space}

En fazla yer kaplayan bölümler proje veritabanları (dizin ve vektörler, dizinlenen kaynaklarla birlikte büyür), `chat-models/` (model
başına 0,5 GB ile onlarca GB arası) ve `models/` (embedding modeli başına yaklaşık 0,1 ile 2,3 GB arası) klasörleridir. `logs/` klasörü,
günlük hacmiyle birlikte büyür ve varsayılan olarak hiçbir zaman küçültülmez: bu klasörü, bulunduğu birimin alanı azaldığında da uyarı
veren [Gözlemlenebilirlik](./observability#the-status-cards) sayfasında izleyin. [İzleme ayarları](./monitoring) sayfası, izleme ve denetim
verilerinin büyümesini tahmin eder; veri dizininin bulunduğu birimde boş alan tükendiğinde bir uyarı verilir.

## İlgili sayfalar {#related-pages}

- [Yapılandırma başvurusu](./configuration-reference): veri dizininin bir bölümünü taşıyan tüm anahtarlar.
- [Hizmet olarak çalıştırma](./running-as-a-service.md): bir Windows veya systemd hizmetinin veri dizini.
- [Güvenliği sıkılaştırma](./security-hardening).
- [Yedekleme ve geri yükleme](../installation/backup-and-restore).

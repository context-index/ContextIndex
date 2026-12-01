---
title: "SQLite (varsayılan veritabanı)"
description: "Yerleşik veritabanı: dosyaların konumu, ne kadar büyüdükleri, ContextIndex çalışırken nasıl yedeklendikleri ve bir projenin veya kurulumun tamamının ne zaman PostgreSQL'e taşınacağı."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

SQLite, ContextIndex'in varsayılan veritabanıdır. Yerleşiktir: kurulum, yapılandırma veya parola gerektirmez. [İlk çalıştırma kurulumunda](../getting-started/first-run-setup)
PostgreSQL'i seçmediğiniz sürece her kurulum SQLite ile başlar.

## Dosyalar {#the-files}

Tüm SQLite dosyaları [veri dizininde](../administration/data-directory) bulunur:

| Dosya | İçerik |
|---|---|
| `contextindex.db` | **Yönetim veritabanı**: kullanıcılar, roller, izinler, API anahtarları, ayarlar, projeler ve klasörler, dizinleme çalışmaları, bildirimler, izleme, denetim günlüğü |
| `contextindex.db-wal`, `contextindex.db-shm` | SQLite'ın önceden yazma günlüğü ve bu günlüğün dizini. Veritabanına aittirler: ContextIndex çalışırken bunları asla silmeyin. |
| `projects/<project-id>-<hash>.db` | **Her proje için bir bilgi veritabanı**: belgeler, parçalar, vektörler, varlıklar ve ilişkiler (her birinin kendi `-wal` ve `-shm` dosyaları vardır) |
| `projects/backups/` | Bir proje veritabanının kendi şeması yükseltilmeden önce alınan kopyası |
| `backups/` | `contextindex backup` komutuyla ve yönetim veritabanının her yükseltmesinden önce alınan yedekler |
| `contextindex.db.schema.lock` | Bir işlem şemayı yükseltirken bulunur |

Proje veritabanlarının klasörü, `ContextIndex:Storage:SqliteDirectory` ayarıyla (`ContextIndex__Storage__SqliteDirectory` ortam değişkeni)
örneğin daha hızlı veya daha büyük bir sürücüye taşınabilir.

## SQLite nasıl kullanılır {#how-sqlite-is-used}

| Özellik | SQLite üzerinde |
|---|---|
| Anahtar kelime araması | Tanımlayıcıları dikkate alan FTS5 tam metin dizini (BM25) |
| Anlamsal arama | Projenin tüm vektörleri üzerinde bellekte, SIMD komutlarıyla kesin arama |
| Eşzamanlılık | WAL modu: dosya başına çok sayıda okuyucu, tek yazıcı. Her projenin kendi dosyası olduğundan farklı projeler paralel olarak dizinlenir. |
| Bellekteki vektörler | Bir projede ilk anlamsal arama yapıldığında veya başlangıçta ön yüklemeyle (`ContextIndex:Search:WarmUp`), int8 olarak yüklenir (float boyutlarının yaklaşık dörtte biri: 768 boyutlu 117.000 vektör için ≈ 90 MB). Anlamsal arama yapılmadan geçen 15 dakikanın ardından (`ContextIndex:Storage:VectorCacheIdleMinutes`) veya bellek baskısı altında bir dakika sonra bellekten çıkarılır. |

Başlatmadan sonraki ilk anlamsal arama, embedding modelini ve projenin vektörlerini yükler: büyük bir projede bu işlem birkaç saniye sürer;
arama sayfası hemen açılır ve aramanın sürdüğünü gösterir. Makinede yeterli boş bellek olduğunda web sunucusu, başlatıldıktan hemen sonra
her ikisini de arka planda hazırlar (`ContextIndex:Search:WarmUp`, varsayılan `Auto`; `Keyword`, ilk anlamsal aramaya kadar bunları belleğe
yüklemez, `Off` ise ön yüklemeyi kapatır; [yapılandırma başvurusuna](../administration/configuration-reference#search) bakın). Bir dizinleme çalışmasından sonraki ilk anlamsal arama, bir filtre
önbelleğini yeniden oluşturur (büyük bir dizinde yaklaşık 0,1 s).

## Ne kadar büyür {#how-large-it-grows}

Boyut, kaynaklara ve embedding modeline bağlıdır (daha fazla boyut, parça başına daha fazla bayt). Ölçülen değerler:

| Proje | Belgeler | Parçalar | Vektörler | Veritabanı |
|---|---|---|---|---|
| dotnet/efcore | 5.530 | 72.340 | 384 boyut (multilingual-e5-small) | 853 MB |
| Büyük, karma bir depo | 16.000 | 117.000 | 768 boyut (EmbeddingGemma) | 1,4 GB |

Veritabanlarının en az bir kopyası daha için boş alan ayırın: bir SQLite veritabanının yükseltilmesi ancak doğrulanmış bir yedek alındıktan sonra başlar ve
disk fazla doluysa reddedilir (mesaj, ne kadar alan gerektiğini belirtir).

## Bunun yerine ne zaman PostgreSQL kullanılmalı {#when-to-use-postgresql-instead}

SQLite, tek bir makine ve küçük ve orta ölçekli projeler için doğru seçimdir. Bir proje **50.000 parçayı** veya veritabanı dosyası
**1 GB** boyutunu aştığında ContextIndex, pgvector ile PostgreSQL'i önerir:

- proje sayfasında <span class="ci-ui" data-key="LargeSqliteHintTitle">SQLite üzerinde büyük proje</span> gösterilir: <span class="ci-ui">Bu projenin … boyutunda bir SQLite veritabanında … parçası var. Bu boyuttaki projeler için pgvector ile PostgreSQL önerilir: vektörler, anlamsal arama için belleğe yüklenmek yerine HNSW diziniyle veritabanında kalır.</span>
- yöneticilere bir kez <span class="ci-ui">… projesi SQLite için büyük</span> bildirimi gönderilir.

Sınırlar `ContextIndex:Storage:LargeSqliteProjectChunks` (varsayılan `50000`) ve `LargeSqliteProjectSizeMb` (varsayılan `1024`; `0`
değeri öneriyi kapatır) ayarlarıyla belirlenir.

PostgreSQL'i tercih etmek için diğer nedenler: çok sayıda eşzamanlı kullanıcısı olan bir ekip sunucusu, birden fazla web sunucusu, veritabanı sunucusunun merkezi yedekleri.
SQLite üzerinde istek işleme hızı CPU ile sınırlıdır: kesin vektör puanlaması, modelin her vektörünü işler (72.000
vektör için sorgu başına ≈ 5 ms) ve FTS5, yaygın bir terimle eşleşen her parçayı sıralar. efcore dizininde ölçülen değer: 20 eşzamanlı
kullanıcıyla saniyede yaklaşık 446 istek (95. yüzdelik dilim 103 ms).

### Tek bir projeyi taşıma {#move-one-project}

Proje sayfasındaki <span class="ci-ui" data-key="KnowledgeDatabase">Bilgi veritabanı</span> panelinde <span class="ci-ui" data-key="ChangeDatabase">Veritabanını değiştir</span> seçeneği bulunur:
<span class="ci-ui" data-key="ChangeDatabaseHint">Projenin bilgisini yeni bir veritabanına taşır. Mevcut veritabanı, yenisi doğrulanana kadar kullanımda kalır ve sonrasında saklanır.</span> İki yöntem vardır:

| Yöntem | Ne yapar |
|---|---|
| <span class="ci-ui" data-key="MethodCopy">Mevcut verileri taşı</span> | Belgeleri, parçaları, olguları, ilişkileri, analizci durumunu ve vektörleri kopyalar; tanımlayıcılar yeni veritabanında korunur. |
| <span class="ci-ui" data-key="MethodReindex">Kaynaktan yeniden dizinle</span> | Kaynak klasörlerden her şeyi yeniden oluşturur. Mevcut kaynaklardan yeniden üretilemeyen bilgiler aktarılmaz. |

Önce Yönetim → Veritabanı bağlantıları altında bir PostgreSQL sunucusu kaydedilmelidir ([pgvector ile PostgreSQL](./postgresql)).

### Yönetim veritabanını taşıma {#move-the-management-database}

Yönetim veritabanı, ilk çalıştırma kurulumunda bir kez seçilir. Daha sonra Yönetim → Veritabanı altında değiştirilebilir, ancak bu
**bir taşıma işlemi değildir**: ContextIndex bu durumda **boş** bir yönetim veritabanıyla başlar (kullanıcılar, ayarlar ve projeler kopyalanmaz)
ve tüm projelerin yeniden eklenip dizinlenmesi gerekir. Kararınızı erken verin.

## ContextIndex çalışırken yedekleme {#backups-while-contextindex-runs}

ContextIndex çalışırken `.db` dosyalarını kopyalamayın: WAL dosyası olmadan kopya eksik veya bozuk olabilir. Çalışan bir veritabanının
tutarlı bir kopyasını oluşturan (`VACUUM INTO`) ve doğrulayan yerleşik yedekleme işlevini kullanın:

```bash
contextindex backup
```

Yönetim veritabanını, tüm SQLite proje veritabanlarını, anahtar halkasını ve `database.json` dosyasını kopyalar.
[Yedekleme ve geri yükleme](./backup-and-restore) sayfasına bakın.

## Sorunlar {#problems}

| Mesaj veya belirti | Neden | Çözüm |
|---|---|---|
| Dizinleme tanılamasında `SQLite Error 13: 'database or disk is full'` | Veri dizininin bulunduğu sürücü doludur. | Alan boşaltın veya proje veritabanlarını taşıyın (`Storage:SqliteDirectory`). `backups/` ve `projects/backups/` klasörlerindeki eski yedekleri kaldırın (bunlar hiçbir zaman otomatik olarak silinmez). |
| `SQLite Error 5: 'database is locked'` | Başka bir program dosyayı açık tutuyordur; örneğin veri dizini üzerinde çalışan bir yedekleme aracı, virüs tarayıcısı veya eşitleme istemcisi (OneDrive, Dropbox). | Veri dizinini eşitleme istemcilerinin ve gerçek zamanlı taramaların kapsamı dışında tutun; ContextIndex çalışırken dosyaları başka araçlarla açmayın. |
| Ağ sürücüsünde yavaş aramalar | Ağ dosya sistemlerinde SQLite yavaştır ve kilitlemesi güvenilir değildir. | Veri dizinini yerel bir sürücüde tutun. |
| İlk anlamsal arama saniyeler sürüyor | Model ve vektörler ihtiyaç duyulduğunda yüklenir. | Her başlatmada bir kez (ve boşta kalma süresinden sonra) beklenen bir durumdur. Çok büyük projeler için PostgreSQL kullanın. |

## İlgili sayfalar {#related-pages}

- [pgvector ile PostgreSQL](./postgresql)
- [Yedekleme ve geri yükleme](./backup-and-restore)
- [Veri dizini](../administration/data-directory)
- [Veritabanı](../administration/database) ve [Veritabanı bağlantıları](../administration/database-connections)

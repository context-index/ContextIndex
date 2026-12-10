---
title: "Mimari"
description: "Modüler monolit: projeler ve bağımlılıkları, depolama yönlendirmesi, dizinleme işlem hattı, arama ve graf, sohbet çalışma zamanı, MCP, HTTP API ve eklenti barındırıcısı."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

ContextIndex, Clean Architecture tarzında bir **modüler monolittir**: bağımlılığı olmayan bir eklenti SDK'sı ve etki alanı çekirdeği, sınırları
net uygulama modülleri, sağlayıcıya özgü altyapı ve yalın barındırıcılar. Modüller birbirini doğrudan çağırır ve
süreç içi etki alanı olayları üzerinden iletişim kurar; böylece ürün tek bir süreç olarak dağıtılır ancak daha sonra bölünebilir.

Bu sayfa, yeni bir geliştirici için yol haritasıdır. Ekranlar [kullanıcı kılavuzunda](../user-guide/index.md), ayarlar ise
[Yönetim](../administration/index.md) bölümünde açıklanır; bu sayfa, parçaların nasıl bir araya geldiğini ve kodun nerede olduğunu açıklar.

## Projeler {#the-projects}

Her uygulama projesi **.NET 11** sürümünü hedefler (`net11.0`, `Directory.Build.props`; SDK sürümü `global.json` dosyasında sabitlenir). Eklenti SDK'sı,
lisanslama yardımcıları, eklenti geliştirici aracı ve örnek eklentiler ayrıca `net10.0` için de derlenir; böylece önceki .NET
sürümü için geliştirilen eklentiler derlenmeye devam eder.

| Proje | Katman | Sorumluluk |
|---|---|---|
| `ContextIndex.Plugins.Sdk` | Sözleşmeler | Eklenti sözleşmeleri (analizciler, diyagram ayrıştırıcıları, kaynak bağlayıcıları, embedding sağlayıcıları, model yerleşimi), analiz modeli, bildirim dosyası, SemVer. Bağımlılığı yoktur. |
| `ContextIndex.Plugins.Licensing` | Sözleşmeler | Lisanslı eklentiler için yardımcılar (lisans dosyaları, imzalar, saatin geri alınmasına karşı koruma). |
| `ContextIndex.Core` | Etki alanı | Etki alanı modeli, portlar (`IKnowledgeIndexReader` gibi arayüzler), etki alanı olayları, ürün sürümü (`ProductInfo`), değişiklik günlüğü ayrıştırıcısı. Eklenti sözleşmelerini SDK'ya iletir. |
| `ContextIndex.Analyzers` | Etki alanı | Yerleşik analizciler: Markdown, metin, HTML/SVG, Mermaid, SQL, C# (Roslyn), Dart, Tree-sitter analizcisi ve çağrı grafı, yapısal kod analizcisi, yapılandırma ve derleme bildirim dosyaları ([Analizciler ve diller](./analyzers.md)). |
| `ContextIndex.Modules.Projects` | Modül | Projeler, kaynak klasörler, proje bağlantıları: doğrulama, denetim, olaylar. |
| `ContextIndex.Modules.Indexing` | Modül | Dizinleme işlem hattı, değişiklik algılama, analizci kayıt defteri, bağlayıcı, embedding'ler, koordinatör (kuyruk ve zamanlayıcı). |
| `ContextIndex.Modules.Knowledge` | Modül | Arama, belgeler, hiyerarşi, graf üzerinde gezinme, etki analizi, tablolar, graf gezgini. |
| `ContextIndex.Modules.Identity` | Modül | Kullanıcılar, roller, proje izinleri, API anahtarları, erişim kapsamları, denetim, ilk çalıştırma kurulumu. |
| `ContextIndex.Modules.Reports` | Modül | Kullanım metrikleri, istatistikler, HTML ve PDF raporları. |
| `ContextIndex.Modules.Monitoring` | Modül | Kaynak izleyicisi, istek ve MCP analizi, dizinleme günlükleri, arama kalitesi, uyarılar, toplulaştırmalar. |
| `ContextIndex.Modules.Chat` | Modül | Yapay zekâ sohbeti: konuşmalar, RAG işlem hattı, proje araçları, web araması, paylaşılan model çalışma zamanı, model kataloğu. |
| `ContextIndex.Modules.Notifications` | Modül | Olay kataloğu, abonelikler ve izinler, giden kutusu dağıtıcısı, e-posta, Telegram, webhook ve uygulama içi kanallar. |
| `ContextIndex.Modules.ClientSync` | Modül | İstemci aracı: cihazlar, kayıt kodları, kişisel projeler, istemci kaynakları ve senkronizasyon oturumları (şema), istemci aracı ilkesi ve yönetici bildirimi. |
| `ContextIndex.Infrastructure` | Altyapı | EF Core bağlamı ve yönetim veritabanı, ayarlar, olay yayımlayıcısı, Git, bağlayıcılar, embedding sağlayıcıları, eklenti çalışma zamanı, depolama yönlendirmesi, sohbet uç noktası arka uçları, güncellemeler, kullanım istatistikleri. |
| `ContextIndex.Infrastructure.Sqlite` | Altyapı | SQLite: bilgi deposu (FTS5, süreç içi SIMD vektör araması) ve SQLite sağlayıcısının EF Core geçişleri. |
| `ContextIndex.Infrastructure.PostgreSql` | Altyapı | PostgreSQL: bilgi deposu (`tsvector`, pgvector HNSW), sunucu bağlayıcısı ve PostgreSQL sağlayıcısının EF Core geçişleri. |
| `ContextIndex.Infrastructure.LlamaCpp` | Altyapı | LLamaSharp üzerinden llama.cpp ile yerel GGUF sohbet modelleri; yerel çalışma zamanı başlangıçta değil, ilk üretim sırasında yüklenir. |
| `ContextIndex.Api` | Barındırıcı parçası | Sürümlendirilmiş HTTP API (minimal API'ler) ve OpenAPI belgesi ([HTTP API](../http-api/index.md)). |
| `ContextIndex.Mcp` | Barındırıcı parçası | Her iki aktarım tarafından kullanılan salt okunur MCP araçları (`KnowledgeTools`) ([MCP](../mcp/index.md)). |
| `ContextIndex.Web` | Barındırıcı | Blazor Server arayüzü, API, uzak MCP uç noktası, kimlik doğrulama, arka plan işleri. |
| `ContextIndex.Cli` | Barındırıcı | Komut satırı aracı: stdio MCP sunucusu, arayüzsüz dizinleme, yönetim ([CLI başvurusu](../cli/index.md)). |
| `ContextIndex.AppHost` | Barındırıcı | İsteğe bağlı .NET Aspire orkestrasyonu ([Visual Studio'dan çalıştırma](./visual-studio#contextindexapphost-net-aspire)). |

### Proje bağımlılıkları {#project-dependencies}

Oklar, `ProjectReference` başvurularını gösterir. Modüller yalnızca Core'a ve altlarındaki modüllere bağımlıdır; altyapı, portları uygular ve
modülleri bir araya getirir; barındırıcılar yalnızca altyapıyı bir araya getirir.

```mermaid
flowchart TD
    Web[ContextIndex.Web] --> Api[ContextIndex.Api]
    Web --> Mcp[ContextIndex.Mcp]
    Web --> Llama[Infrastructure.LlamaCpp]
    Web --> Sqlite[Infrastructure.Sqlite]
    Web --> Pg[Infrastructure.PostgreSql]
    Web --> Analyzers[ContextIndex.Analyzers]
    Cli[ContextIndex.Cli] --> Mcp
    Cli --> Sqlite
    Cli --> Pg
    Cli --> Analyzers
    Api --> Infra[ContextIndex.Infrastructure]
    Mcp --> Infra
    Sqlite --> Infra
    Pg --> Infra
    Llama --> Chat
    Infra --> Projects[Modules.Projects]
    Infra --> Indexing[Modules.Indexing]
    Infra --> Knowledge[Modules.Knowledge]
    Infra --> Identity[Modules.Identity]
    Infra --> Reports[Modules.Reports]
    Infra --> Monitoring[Modules.Monitoring]
    Infra --> Chat[Modules.Chat]
    Infra --> Notifications[Modules.Notifications]
    Infra --> ClientSync[Modules.ClientSync]
    Infra --> Licensing[Plugins.Licensing]
    Chat --> Knowledge
    Knowledge --> Indexing
    Monitoring --> Knowledge
    Monitoring --> Reports
    Reports --> Indexing
    Notifications --> Identity
    Indexing --> Projects
    Identity --> Projects
    ClientSync --> Projects
    Projects --> Core[ContextIndex.Core]
    Analyzers --> Core
    Core --> Sdk[ContextIndex.Plugins.Sdk]
    Licensing --> Sdk
```

Bu yapıyı koruyan kurallar ([Katkıda bulunma](./contributing.md#code-guidelines) bölümünde de yer alır):

- Core'un SDK dışında bağımlılığı yoktur; modüller Core portlarına bağımlıdır; altyapı bunları uygular.
- `ContextIndex.UnitTests`, analizci testlerini içerir ve EF Core'a başvurmamalıdır: C# analizci testleri, EF Core türlerinin
  çözümlenememesine dayanır ([Testler](./testing.md#the-four-suites)).
- Dizinlenen kaynaklara hiçbir zaman yazılmaz: yalnızca ContextIndex'in kendi veritabanları değişir.

## Barındırıcılar ve bileşim {#hosts-and-composition}

Üç barındırıcı da aynı bileşim kökü olan `AddContextIndex` metodunu (`src/ContextIndex.Infrastructure/DependencyInjection.cs`), bir
barındırıcı türü (`ContextIndexHostKind`) ile çağırır:

| Barındırıcı türü | Süreç | Bir araya getirdikleri |
|---|---|---|
| `Web` | `ContextIndex.Web` | Her şey ve arka plan hizmetleri (aşağıda). |
| `Cli` | `contextindex <command>` | Süreç içindeki modüller, arka plan zamanlaması **olmadan**: `contextindex index`, işlem hattını doğrudan çalıştırır. |
| `McpStdio` | `contextindex mcp` | Salt okunur bilgi getirme. Yerel MCP sunucusu hiçbir zaman şema oluşturmaz veya yükseltmez ([Veritabanı geçişleri](./database-migrations.md#who-applies-migrations)). |

### Web barındırıcısında arka plan işleri {#background-work-in-the-web-host}

Barındırılan hizmetleri yalnızca web barındırıcısı çalıştırır:

| Hizmet | Amaç |
|---|---|
| `IndexingCoordinator` | Kalıcı dizinleme kuyruğu (çalışmalar olarak saklanır), birleştirme, aralıklı zamanlayıcı, ardışık olayları bekleyip birleştiren dosya sistemi izleyicileri, başlangıçta kesintiye uğramış çalışmaların kurtarılması. Varsayılan olarak aynı anda iki dizinleme çalışması çalıştırır (`ContextIndex:Monitoring:Budgets:MaxConcurrentIndexingRuns`, en fazla 16): projelerin kendi veritabanları vardır, bu nedenle farklı projeler paralel olarak dizinlenir. |
| `StorageJobRunner` | Bir projeyi başka bir veritabanına taşıma ve yeniden dizinleme işleri. |
| `DatabaseConnectorHealthMonitor`, `FirstRunConnectorImport` | Kayıtlı PostgreSQL bağlantısının sağlığı; ilk çalıştırma kurulumu sırasında verilen bir bağlantının içe aktarılması. |
| `NotificationDispatcher` | Yeniden denemeler ve denemeler arası bekleme ile kalıcı `ci_notification_deliveries` giden kutusu. |
| `ResourceMonitor`, `AlertEvaluator`, `MetricRollupService`, `TelemetryFlushService` | Sistem kaynakları, uyarılar, metrik toplulaştırmaları ve istek/MCP telemetrisi. |
| `UsageFlushService`, `UsageStatisticsBackgroundService` | Kullanım metrikleri; anonim kullanım istatistikleri. |
| `ChatRuntimeMaintenanceService`, `ModelEventFlushService` | Yüklü sohbet modellerinin enerji tasarrufu ve bakımı; model olay günlüğü. |
| `UpdateCheckBackgroundService` | İsteğe bağlı güncelleme denetimi. |
| `MaintenanceService` | Günlük saklama bakımı. |
| `PluginAuditFlushService`, `ServiceLifecycleNotifier` | Veritabanı hazır olmadan önce kaydedilen eklenti olayları; hizmet başlatma ve durdurma bildirimleri. |

### Etki alanı olayları {#domain-events}

`ContextIndex.Core.Events`, süreç içi olayları (`IndexRunQueued`, `IndexRunStarted`, `IndexRunProgressed`,
`IndexRunCompleted`, `ProjectChanged`, `SettingsChanged`, `ModelInstalled`) ve `IDomainEventPublisher` yayımlayıcısını tanımlar. İşleyiciler,
`IDomainEventHandler<TEvent>` arayüzünü uygular ve modülün `Add…Module` metodunda kaydedilir; işleyici hataları günlüğe kaydedilir ve hiçbir zaman
yayımlayıcıya ulaşmaz. Örneğin dizinleme koordinatörü, projeleri yeniden zamanlamak için `ProjectChanged` ve `SettingsChanged` olaylarını işler.

### Blazor Server ve devre dağıtıcısı {#blazor-server-and-the-circuit-dispatcher}

Etkileşimli arayüz Blazor Server kullanır. Bir devrenin dağıtıcısı, olaylarını, işleme ve gezinme işlemlerini teker teker ele alır;
Microsoft.Data.Sqlite, SQLite üzerinde EF Core ve ONNX çıkarımı ise "async" işleri eşzamanlı olarak çalıştırır. Bu nedenle dağıtıcıdaki yavaş bir sorgu,
ilgili kullanıcının her tıklamasını bekletir. Bu yüzden sayfalar, hizmet işlerini hiçbir zaman dağıtıcı üzerinde çalıştırmaz:

- Sayfalar `AppComponentBase` sınıfından türetilir ve hizmetleri `QueryAsync` / `ExecuteAsync` (kullanıcı başına işlem sınırıyla) veya
  `WithServicesAsync` / `InBackgroundAsync` üzerinden çağırır. İşleri iş parçacığı havuzunda (`CircuitWork`) çalıştırır ve sayfadan
  ayrılındığında bunları beklemeyi bırakır; sonuçlar `await` sonrasında, tekrar dağıtıcı üzerinde atanır.
- Üst çubuğun genel araması (`ContextIndex.Web.QuickSearch`), gruplarını her tuş vuruşu için bir iptal token'ı kullanarak aynı şekilde
  çalıştırır; böylece yerini yeni bir sorguya bırakan sorgu hemen durur (SQLite üzerinde `sqlite3_interrupt` aracılığıyla).

## Depolama: bir yönetim veritabanı, proje başına bir veritabanı {#storage}

Bir **yönetim veritabanı** (SQLite veya PostgreSQL, kurulum başına bir tane); kullanıcıları, rolleri, izinleri, API anahtarlarını, OAuth verilerini
(OpenIddict), projeleri, kaynak klasörleri, proje bağlantılarını, dizinleme çalışmalarını, tanılama verilerini, denetim kayıtlarını, kullanım verilerini, ayarları, eklenti onaylarını,
veritabanı bağlayıcısı profilini, proje başına veritabanı atamalarını ve depolama işlerini tutar. Şeması, EF Core geçişleriyle sürümlendirilir
([Veritabanı geçişleri](./database-migrations.md)).

**Proje bilgisi** (belgeler, parçalar, bölümler, varlıklar, ilişkiler, vektörler), proje başına bir veritabanında tutulur: `<data>/projects`
içinde yönetilen bir SQLite dosyası veya kayıtlı tek PostgreSQL bağlantısı üzerinden oluşturulan bir PostgreSQL veritabanı. Proje başına
veritabanlarından önce oluşturulan projeler ve uyumluluk modundaki kurulumlar (`ContextIndex:Storage:AllowSharedStorage`), yönetim veritabanının
paylaşılan bilgi tablolarını (`kn_*`) kullanır. Bilgi tablolarının kendi şema sürümü vardır (`kn_meta.schema_version`).

```mermaid
flowchart LR
    Modules["Modules<br/>(search, graph, chat, MCP, API)"] -->|IKnowledgeIndexReader / Writer| Router[KnowledgeStoreRouter]
    Router -->|project id: active database| Pool[KnowledgeStorePool]
    Router -->|id: storage slot| Pool
    Pool --> S1[("SQLite file<br/>data/projects/docs-8f4c1c76.db")]
    Pool --> P1[("PostgreSQL database<br/>ci_orders_3f2a9c1b07")]
    Pool --> Shared[("Shared kn_* tables<br/>in the management database")]
```

- **`KnowledgeStoreRouter`**, modüllerin gördüğü tek mantıksal depodur (`IKnowledgeIndexReader` / `IKnowledgeIndexWriter`). Proje
  çağrıları projenin **etkin** veritabanına gider; kimlik çağrıları, kimlikte kodlanan depolama yuvasına göre yönlendirilir; birden çok projeyi kapsayan okumalar,
  sınırlı eşzamanlılıkla projelerin veritabanlarına dağıtılır. Satırlar yalnızca bir projenin etkin veritabanından döndürülür; böylece başka bir
  veritabanında kalmış eski kopyalar gizlenir.
- **Sıralamaları birleştirme.** Puanları karşılaştırılabilir olan listeler (aynı tam metin motoru veya aynı embedding modelinin kosinüs benzerliği)
  puana göre birleştirilir; bir motorun birden çok veritabanındaki anahtar kelime listeleri önce derlemin tamamını kapsayan istatistiklerle (derlem genelinde
  IDF, yeniden normalleştirilmiş parça uzunlukları) yeniden puanlanır. Her iki motor da aynı token'lar üzerinde FTS5'in BM25 değerini hesaplar (bilgi şeması sürümü 2); böylece SQLite ve
  PostgreSQL anahtar kelime listeleri aynı şekilde sıralanır; farklı ölçeklerdeki listeler (anahtar kelime ile anlamsal arama, farklı embedding modelleri) ise
  sıralamaya göre birleştirilir (karşılıklı sıra birleştirme). Başarısız veya yavaş veritabanları proje başına raporlanır (`failedProjects`) ve atlanır.
- **`KnowledgeStorePool`**, proje veritabanlarını ihtiyaç duyulduğunda açar (şema süreç başına bir kez denetlenir), bunları çağıranlar arasında paylaşır,
  kullanılmadan `ContextIndex:Storage:IdleCloseMinutes` süresi (varsayılan 10) geçtikten sonra kapatır ve
  `ContextIndex:Storage:MaxOpenDatabases` sınırı (varsayılan 64) aşıldığında en uzun süredir kullanılmayanları kapatır. Kapatma, havuzdaki bağlantıları, önbellekleri ve SQLite'ın bellek içi vektör anlık görüntülerini serbest bırakır; bir veritabanı kullanım için kiralanmış durumdayken hiçbir zaman
  kapatılmaz. PostgreSQL için bağlantı bütçesi aşıldığında boşta olan veritabanlarının boşta olan bağlantıları kapatılır.
- **Bilgi kimlikleri**, veritabanının yuvasını yüksek bitlerde taşır: `id = slot × 2^40 + local id`. Paylaşılan tablolar 0 numaralı yuvadadır (eski
  kurulumların kimlikleri değişmez), ayrılmış veritabanları 1–8191 numaralı yuvaları kullanır ve kimlikler 2^53 değerinin altında kalır (JavaScript ve JSON'da tam olarak temsil edilir).
  Bir proje başka bir veritabanına taşındıktan sonra kimlikleri değişir; yollar ve varlık anahtarları değişmez. Bu nedenle istemciler `project/source/path:lines` veya
  varlık anahtarlarıyla başvuruda bulunur (`KnowledgeIds.cs`).
- **SQLite**, WAL, `busy_timeout`, bellek eşlemeli okumalar ve dosya başına bir süreç içi yazıcı kullanır; böylece farklı projeler paralel olarak dizinlenir.
  **PostgreSQL**, FTS5 token'larını içeren ve FTS5'in BM25 yöntemiyle sıralanan bir `tsvector` (`kn_chunks.search_vector`, `PostgresFullText` tarafından yazılır, GIN dizini)
  ve embedding modeli başına bir HNSW diziniyle pgvector kullanır
  ([PostgreSQL üzerinde anahtar kelime araması](../administration/database.mdx#keyword-search-on-postgresql)).

Bunlar arasında seçim yapma, bağlantı, veritabanı oluşturma ve projeleri taşıma yönetim konularıdır:
[Veritabanı](../administration/database.mdx) ve [Veritabanı bağlantıları](../administration/database-connections.mdx).

## Dizinleme işlem hattı {#the-indexing-pipeline}

`IndexingPipeline` (`ContextIndex.Modules.Indexing/Pipeline`), bir projenin kaynak klasörlerindeki dosyaları bilgiye dönüştürür.
Proje başına bir kira (`ProjectIndexLease`), web barındırıcısı ve CLI arasında da bir projenin aynı anda yalnızca bir çalışma tarafından dizinlenmesini sağlar.

```mermaid
flowchart LR
    A[Connector<br/>lists files] --> B[Change detection<br/>blob id, size and mtime, SHA-256]
    B --> C[Analyzers<br/>content, fragment, corpus]
    C --> D[Storage<br/>atomic replace per document]
    D --> E[Linker<br/>resolve relation targets]
    E --> F[Embeddings<br/>missing vectors per model]
    F --> G[(Project database)]
```

1. **Kaynaklar.** Bir bağlayıcı, bir klasörün dosyalarını listeler: bir Git çalışma ağacı (`git ls-files`, `.gitignore` kurallarına uyar, commit edilmemiş
   dosyaları işaretler, bağlantılı çalışma ağaçları desteklenir), bir Git başvurusu veya uzak bir deponun özel yansısı (commit edilmiş blob'ları okur, çalışma
   ağacını hiçbir zaman okumaz) ya da düz dosya sistemi (`.gitignore` ayrıştırılır). Dosya seçimi (`FileSelection/FileFilter.cs`), uzantı listelerini,
   dışlamaları ve gizli bilgi içeren dosyalara ilişkin kuralları uygular.
2. **Değişiklik algılama.** Git blob kimlikleri veya boyut ve değiştirilme zamanı, değişmemiş dosyaların atlanmasını sağlar; içeriğin SHA-256 özeti bir değişikliği doğrular. Silinmiş
   dosyalar yalnızca tam bir taramadan sonra kaldırılır; yeniden adlandırmalar içerik özetiyle algılanır (embedding'leri yeniden kullanılır).
3. **Analiz.** Uygulanabilir analizciler, zaman aşımları ve bir devre kesiciyle yalıtılmış olarak çalışır. Belgelerdeki
   çitle çevrili kod blokları ve HTML blokları, parça analizcilerine (SQL, Mermaid, HTML) yönlendirilir. Derlem analizcileri (Roslyn ile C#, derleme bildirim dosyaları) bir klasörün
   tamamını görür. Her analizci; varlıkları, kesinlikleriyle birlikte ilişkileri, bölümleri ve parçaları tam satır aralıklarıyla raporlar. Tree-sitter
   dilbilgisi olan diller (TypeScript, Python, Java, Go, Rust, C/C++, ...), `tree-sitter` analizcisi tarafından, bunların dosyalar arasındaki
   çağrıları ise `tree-sitter-calls` derlem analizcisi tarafından işlenir; diğer diller (Kotlin, Swift, PowerShell, ...), aynı zamanda Tree-sitter analizcisi için
   yedek olan yapısal `code` analizcisi, yapılandırma biçimleri ise `config` analizcisi tarafından
   işlenir. Analizci sürümü her belgenin parmak izinin bir parçasıdır; bu nedenle yeni bir analizci sürümü, dosyalarını yeniden analiz eder. Ayrıntılar:
   [Analizciler ve diller](./analyzers.md).
4. **Depolama.** Bir belge; parçaları, bölümleri ve olgularıyla birlikte atomik olarak değiştirilir. Olgular, kökene göre kapsamlandırılır (`file`,
   `corpus:<analyzer>`, `linker:mentions`).
5. **Bağlama** (`KnowledgeLinker`, `EntityResolver`). İlişki hedefleri, proje ve bağlantılı projeleri içinde çözümlenir: önce tam
   anahtar, ardından benzersiz ad (`resolution: name`), aksi durumda `ambiguous`, `unresolved` veya `external`. Olası ilişkiler (metin içindeki anmalar,
   diyagram etiketleri) *çıkarımsal* olarak eklenir.
6. **Embedding'ler** (`EmbeddingIndexer`). Eksik vektörler (model, metin özeti) başına hesaplanır; farklı modeller hiçbir zaman bir vektör
   uzayını paylaşmaz ve değişmemiş metin için hiçbir zaman yeniden embedding üretilmez. Yerleşik ONNX sağlayıcısı, her metin için dolgu olmadan (toplu iş boyutu 1),
   tek iş parçacıklı işleçlerle çıkarım yapar ve paylaşılan bir oturumda fiziksel çekirdek başına bir metni eşzamanlı olarak çalıştırır. Böylece vektörler, hangi
   metinlerin aynı çağrıda yer aldığına bağlı olmaz ve yeniden üretilebilir; dizinleme sırasında yapılan bir arama sorgusu, dizinleme toplu işini beklemez.

Yeniden denemeler (`RetryPolicy`), iptal, ilerleme (`IndexProgressTracker`, `IndexRunProgressed` olayı) ve dosya başına tanılama, işlem hattının
parçasıdır; dizinleme CPU bütçesi, işlem hattını sınırlar (`IIndexingThrottle`).

### Artımlı C# derlem analizcisi {#the-incremental-c-corpus-analyzer}

C# derlem analizcisi artımlıdır (`IIncrementalCorpusAnalyzer`). Klasördeki her dosyayı yine derler ancak bir değişiklikten sonra
yalnızca değişen dosyalar ve değişen bir bildirimin adını kullanan dosyalar için olguları yeniden çıkarır:

- Önceki ve geçerli **bildirim yüzeyini** karşılaştırır (imzalar, öznitelikler, alan başlatıcıları; gövdeler, yorumlar veya
  boşluklar dahil değildir). Yalnızca gövdeyi değiştiren bir düzenleme, sadece düzenlenen dosyayı yeniden analiz eder; yeniden adlandırılan, türü değiştirilen veya kaldırılan bir üye, adını
  anan her dosyanın da yeniden analiz edilmesini sağlar; böylece çağıranlar çağrı ilişkilerini kaybeder veya bu ilişkiler taşınır.
- Etkisi ad üzerinden izlenemeyen değişiklikler tam bir analizi tetikler: temel türler, işleçler, dizinleyiciler ve temsilciler, genel using bildirimleri,
  dil kalıplarıyla bağlanan üyeler (`GetEnumerator`, `Deconstruct`, sorgu işleçleri, …), diğer türlerin türetildiği türlerin
  başlık değişiklikleri ve dosyaların yarısından fazlasına ulaşan değişiklikler.
- EF Core olguları (varlıklar, `ToTable` / `[Table]` eşlemeleri), analizci durumunda (`kn_meta`,
  `corpus-state:<analyzer>:<folder>` anahtarı) dosya başına tutulur; bunlar değiştiğinde, bildirimleri içeren dosyalar ve tüm DbContext'ler yeniden analiz edilir. Durum,
  olgular yazılırken ve bir analiz başarısız olduğunda temizlenir; böylece kesintiye uğrayan bir çalışmanın ardından tam bir analiz yapılır; tam bir yeniden derleme bu durumu yok sayar.

Ada dayalı seçim, testlerde tam analizlerle karşılaştırılarak denetlenen ihtiyatlı bir yaklaşımdır, bir kanıt değildir; tam bir
yeniden derleme her şeyi yeniden türetir. Yeniden analiz edilmeyen dosyaların tanılama sonuçları tekrar raporlanmaz.

## Bilgi modeli {#the-knowledge-model}

- **Varlık anahtarları**, proje başına normalleştirilir ve sabittir: `table:sales.orders`, `column:sales.orders.customerid`,
  `type:myapp.orders.orderservice`, `method:myapp.orders.orderservice.save(order)`, `endpoint:get /api/orders/{id}`,
  `document:docs/orders.md`, `section:docs/orders.md#l12`. Yalnızca ada dayalı başvurular `any:<name>` kullanır.
- **Kesinlik**, her varlık tanımına ve ilişkiye eklenir ve hiçbir zaman yükseltilmez: `verified` (ayrıştırıcı veya derleyici),
  `documented` (belgelerde belirtilmiş), `inferred` (olası, ada dayalı; yalnızca istek üzerine), `unknown`. Bir kod klasörünün `.sql` dosyasındaki DDL
  *doğrulanmıştır*; belgelerdeki DDL ise *belgelenmiştir*. Varsayılan bilgi getirme, doğrulanmış ve belgelenmiş olguları içerir; çıkarımsal
  olgular için `includeInferred=true` gerekir ve bunlar etiketlenir.
- **Kaynak bilgisi**: proje, kaynak klasör, yol, satır aralığı, Git dalı ve commit'i, ayrıca dosyanın commit edilmemiş değişiklikler içerip içermediği.

## Arama ve bilgi getirme {#search-and-retrieval}

Anahtar kelime araması (SQLite üzerinde FTS5, PostgreSQL üzerinde `tsvector`) ve anlamsal arama (SQLite üzerinde bellekteki vektör anlık
görüntülerinin tam SIMD taraması, PostgreSQL üzerinde pgvector) her proje veritabanında ayrı çalışır. Hibrit mod, iki listeyi karşılıklı
sıra birleştirme yöntemiyle birleştirir. Sorgu, sonuçlardaki bir kaynak dosyanın tanımladığı bir sembolü (dosya adını veya dizinlenmiş bir
varlığı) adlandırdığında, test dosyalarındaki eşleşmeler puanlarının küçük ve yapılandırılabilir bir bölümünü kaybeder
(*Ayarlar → Arama varsayılanları → Test dosyası sıralama cezası*, varsayılan %10, 0 = kapalı); böylece tanım, testlerinden daha üst sırada
yer alır; testlerle ilgili sorgular bundan etkilenmez (`TestFiles`, [Tanımların testlerinden önce sıralanması](../user-guide/search.mdx#definitions-before-tests)).
Sonuçlar belgeye göre gruplandırılır ve sayfalanır; projeler arası aramalarda yönlendirici, [yukarıda](#storage) açıklandığı gibi her
veritabanının sıralamasını birleştirir. Graf sorguları (bağımlılıklar, etki analizi, varlık ilişkileri), çözümlenmiş ilişkileri kesinlik
filtreleriyle, genişlik öncelikli olarak, derinlik ve düğüm sınırları içinde dolaşır.

### Graf gezgini {#the-graph-explorer}

Gezgin (arayüzde `/graph`, `/api/v1/graph/explorer/…`, `get_architecture_map`, `get_file_dependencies` ve `get_cross_project_map`
MCP araçları) yalnızca dizinlenmiş, kaynakla desteklenen olgulardan oluşturulur. Görünümleri kullanıcı kılavuzunda açıklanır
([Graf gezgini](../user-guide/graph-explorer.mdx)); iç işleyişi:

- **Düğüm kimlikleri** projeyi içerir ve kararlıdır: `e:{project}|{entity key}` (varlıklar), `f:{project}/{source}/{path}` (dosyalar), `d:…`
  (dizinler), `s:…` (kaynak klasörler), `m:…` (modüller), `p:{project}` (projeler). Farklı projelerin varlıkları, aynı anahtarı
  paylaşsalar bile asla birleştirilmez. Bir ilişki, ancak bağlayıcı onu yapılandırılmış bir proje bağlantısı üzerinden çözümlediğinde
  projenin dışına çıkar; projeler arasında **yalnızca ada göre** çözümlenen ilişkiler çıkarımsal olarak bildirilir ve bir
  *bağımlıdır* bağlantısıyla bağlanan iki projede tam olarak aynı anahtara sahip uç noktalar, çıkarımsal bir `implemented_by`
  kenarı olarak görünür (çözümleme `link-key`).
- **Mimari roller** bir `roleCertainty` değeri taşır: derleyicinin çözümlediği bir temel tür rolü kanıtladığında (`BackgroundService`,
  `IHostedService`, `DbContext`, `ControllerBase`, SignalR `Hub`) veya tür bir uç nokta sunduğunda *doğrulanmış*, belgelerde belirtilen
  türler için *belgelenmiş*, adlandırma kuralları için *çıkarımsal* (`…Service`, `…Repository`, `…Client`, `Program`, `main`).
  Modül sınırları, en üst düzeydeki klasörlerdir (çıkarımsal).
- **Yetkilendirme.** İstenen her proje için ayrı ayrı yetki denetimi yapılır ve proje kendi veritabanından okunur; çağrıyı yapanın
  okuyamadığı projelere uzanan ilişkiler, çözümlenmemiş başvurular olarak görünür. İşlenemeyen projeler `failedProjects` içinde
  listelenir; geri kalan sonuçlar yine de döndürülür.
- **Sınırlar.** `depth`, `maxNodes` (varsayılan 150, en fazla yapılandırılmış graf düğümü sınırı kadar) ve `maxEdges` (varsayılan düğüm
  başına dört), ayarlardaki graf sınırlarıyla sınırlandırılır; her istekte en fazla 40 düğüm genişletilir. Dosya grafı, her istekte en fazla
  20.000 dosya listeler ve en fazla 600 dosyanın bağımlılıklarını analiz eder; her görünüm en fazla 30.000 varlık anahtarı ve 60.000 ilişki
  satırı okur; mimari haritası proje başına en fazla 400 bileşen tutar. Bir sınıra ulaşıldığında sonuç bunu belirtir (`truncated`,
  `omittedNodes`, `omittedEdges`, `scanLimitReached`, notlar).
- **Durumsuz ve önbellekli.** İstek, görünüm durumunun tamamını taşır (bağlantılar paylaşılabilir). Döndürülen grafta döngüler algılanır
  (güçlü bağlı bileşenler; en fazla 20 tanesi listelenir, kenarlar `inCycle` ile işaretlenir). Tam sonuçlar; çağrıyı yapan, okunabilen
  projeler, istek ve bilgi nesli bazında 90 saniye önbelleğe alınır; kısmi sonuçlar ve projeler arası harita önbelleğe alınmaz.
- **Tuval.** Belirlenimci bir yerleşimle, `wwwroot/lib/cytoscape` altında uygulamanın kendisinin sunduğu Cytoscape.js (MIT) kullanılır.
  Tablo görünümü, tüm içeriği kapsayan erişilebilir alternatiftir ve 720 px altında tuvalin yerini alır.

`tests/ContextIndex.IntegrationTests/Performance/GraphExplorerPerformanceTests.cs`, her görünümü 4.000 dosyalık sentetik bir projeye
karşı denetler (4.000 sınıf, 20.000 metot, 40.000 çağrı).

## Sohbet çalışma zamanı {#the-chat-runtime}

İsteğe bağlı yapay zekâ sohbeti (varsayılan olarak kapalı), `ContextIndex.Modules.Chat` içinde yer alır. Kullanıcıya yansıyan davranışlar
[Yapay zekâ sohbeti](../user-guide/ai-chat.mdx) ve [Yerel yapay zekâ modelleri](../user-guide/local-ai-models) sayfalarında açıklanır.

```mermaid
flowchart LR
    Q[Question] --> Scope[Scope and model<br/>permissions re-checked]
    Scope --> Ev[EvidenceRetriever<br/>hybrid search, P1 ...]
    Scope --> Tools[Project tools<br/>D1, D2 ...]
    Scope --> Web[Web search<br/>W1 ..., optional]
    Ev --> Prompt[PromptBuilder]
    Tools --> Prompt
    Web --> Prompt
    Prompt --> Rt[ChatModelRuntime<br/>slots, queues, residency]
    Rt --> L[LlamaCppChatBackend]
    Rt --> O[Ollama and OpenAI-compatible<br/>endpoint backends]
    Rt --> Att[AnswerAttribution<br/>citations validated]
```

- **RAG işlem hattı** (`Rag/`): `QuestionAnalyzer` (dil, bilgi getirme sorgusu, tanımlayıcılar), `EvidenceRetriever` (projelerin kendi
  veritabanlarında, sınırlı ilişki genişletmesiyle hibrit arama; belge başına en fazla iki metin bölümü, projeler arasında dengeli dağılım),
  `SecretRedactor`, `MemoryNotes`, `ReplyLanguage`, `PromptBuilder` (kaynaklar güvenilmeyen verilerdir: her biri, kapanış etiketi her
  istek için rastgele üretilen bir nonce taşıyan `<source …>` öğesine sarılır) ve `AnswerAttribution` (her atıf işareti, modele verilen
  kaynaklara göre doğrulanır; bilinmeyen kimlikler doğrulanmamış olarak işaretlenir).
- **Proje araçları** (`Tools/`): modelin çağırabileceği, her proje ve çağrı için yetki denetimi yapılan salt okunur araçlar; proje yapısı
  ve sürüm notları da birer araçtır. Model kod, komut veya sorgu çalıştıramaz, bağlantı açamaz ya da dosya değiştiremez.
- **`ChatModelRuntime`** (`Runtime/`), sürecin paylaşılan tek çalışma zamanıdır. Her model için durum tutar: model başına paralel
  üretimler ve sunucu genelinde bir sınır, model başına bir kuyruk, bellek bütçesi içinde bellekte tutulan birden çok model, otomatik
  yükleme, izin verildiğinde boşta olan ve en uzun süredir kullanılmayan modelin bellekten kaldırılması, enerji tasarrufu, yükleme
  ilerlemesi ve model olay günlüğü. Her yüklemeden önce yerleşim belirlenir (`ModelPlacementResolver`): sabitlenmiş GPU veya CPU,
  aksi hâlde otomatik seçim; bir `model-placement` eklentisi katmanların bölünmesini veya birden çok replikayı planlayabilir
 .
- **Arka uçlar**, `IChatBackend` arayüzünü uygular: `LlamaCppChatBackend` (`ContextIndex.Infrastructure.LlamaCpp`, süreç içinde GGUF
  dosyaları, CPU veya llama.cpp'nin Vulkan arka ucu, cihaz başına bir GPU öz sınaması) ve `OllamaChatBackend` ile
  `OpenAiCompatibleChatBackend` uç nokta arka uçları (`ContextIndex.Infrastructure/Chat`). LLamaSharp derlemesi ve yerel kitaplık,
  etkinleştirilmiş bir sohbetteki ilk üretimde yüklenir; başlangıçta asla yüklenmez.
- **Arka plan yanıtları** (`Background/ChatAnswerManager`): sayfadan ayrılındığında yanıtlar üretilmeye devam eder ve yeniden
  başlatmadan sonra kurtarılır (`ChatAnswerRecovery`). Akış, sayfaya SignalR üzerinden, API'ye ise sunucu tarafından gönderilen olaylar
  olarak iletilir.

Yalnızca oturum açılmış tarayıcı oturumları ve HTTP API üzerinden `write` veya `admin` kapsamlı API anahtarları sohbet edebilir (salt okunur anahtarlar ve OAuth token'ları edemez), konuşmalar sahiplerine
özeldir ve her soruda proje izinleri yeniden denetlenir.

## MCP {#mcp}

`ContextIndex.Mcp`; araçları (`KnowledgeTools`, tüm araçlar salt okunur), sunucu talimatlarını ve telemetriyi (`McpTelemetry`)
içerir. Her iki taşıma yöntemi de aynı araç sınıfını kullanır:

| Taşıma yöntemi | Barındırıcı | Erişim |
|---|---|---|
| stdio | `contextindex mcp` (`AddContextIndexMcpStdio`) | Yerel okuyucu: bu makinedeki dizin, salt okunur, şemayı asla değiştirmez. |
| Akış destekli HTTP | Web barındırıcısında `/mcp` | API anahtarları veya OAuth erişim token'ları; çağrıyı yapanın proje izinleri geçerlidir. |

Araçlar, parametreleri ve sonuçları: [Araç başvurusu](../mcp/tools.md); istemcileri bağlama: [Bir kodlama ajanını bağlama](../mcp/connect-a-client.md).

## HTTP API {#the-http-api}

`ContextIndex.Api`, sürümlendirilmiş API'yi `/api/v1` altında minimal API'ler olarak eşler (`ApiEndpoints.cs` ve alan başına bir dosya),
parametreleri doğrular, hataları sorun ayrıntıları olarak yanıtlar (`ApiProblems.cs`) ve kendisini bir OpenAPI belgesi olarak tanımlar
(`/openapi/v1.json`, yerelleştirilmiş başvuru `/api/docs` konumundadır). Kimlik doğrulama (oturum çerezi, API anahtarı, OAuth bearer
token'ı) ve CSRF kuralı web barındırıcısı tarafından işlenir (`src/ContextIndex.Web/Security`). Bkz. [HTTP API](../http-api/index.md).

## Eklenti barındırıcısı {#the-plugin-host}

Eklentiler varsayılan olarak devre dışıdır. Barındırıcı tarafı `ContextIndex.Infrastructure/Plugins` içinde yer alır:

| Tür | Rol |
|---|---|
| `PluginPackageScanner` | Paketleri keşfeder ve meta verilerini okur; hiçbir eklenti kodu çalışmaz. |
| `PluginApproval`, `PluginApprovalBootstrap`, `PluginTrustStore` | Paketin tamamının SHA-256 özetiyle onay (yapılandırma veya *Yönetim → Eklentiler*), güvenilir yayıncı anahtarları ve imzalar. |
| `PluginLoader` | Onaylanmış bir eklentiyi, doğrulanmış baytlardan kendisine ait bir yükleme bağlamına yükler (bellekten kaldırılamaz: değiştirilen bir sürüm yeniden başlatılana kadar bellekte kalır). |
| `PluginRuntime` | Yüklenmiş eklentileri yönetir. Analizci katkıları (içerik, derlem ve parça analizcileri, diyagram ayrıştırıcıları), değişmez anlık görüntüler olarak `AnalyzerRegistry` içine yayımlanır ve çalışma zamanında etkinleştirilip devre dışı bırakılabilir; kaynak bağlayıcıları ve embedding sağlayıcıları başlangıçta bağımlılık enjeksiyonu hizmetleri hâline gelir, bu nedenle bunları sağlayan eklentiler yeniden başlatmadan sonra etkili olur. |
| `PluginPackageInstaller`, `PluginLicenseService`, `PluginAdministrationService` | Paketlerin kurulması, güncellenmesi ve kaldırılması, lisanslı eklentilerin lisansları, yönetim API'si. |
| `PluginPlacementStrategySource` | Etkin eklentilerin sohbet çalışma zamanı için model yerleşim stratejileri. |

ContextIndex yalnızca ContextIndex tarafından imzalanmış eklentileri kabul eder. Yönetici, eklenti çalıştırılmadan önce istenen izinleri inceler ve kurulumu veya güncellemeyi onaylar.

## Geliştiriciler için bildirimler {#notifications-for-developers}

`INotificationPublisher` üzerinden bir olay yayımlayın (`ContextIndex.Core.Notifications`). Yeni olay türleri, `NotificationEventTypes`,
`NotificationCatalog` ve dokuz dilin tamamındaki `NtfType_` / `NtfTitle_` / `NtfBody_` kaynaklarına eklenir
([Yerelleştirme](./localization.md)). Yayımlama hiçbir zaman özel durum fırlatmaz.

Yapay zekâ modeli çalışma zamanı, `IAiModelNotifications` arayüzünü kullanır (her barındırıcıda kaydedilir; web barındırıcısı dışında işlem yapmaz):

| Metot | Olay türü |
|---|---|
| `ModelLoadedAsync(model, device)` | `ai.model.loaded` |
| `ModelUnloadedAsync(model, reason?)` | `ai.model.unloaded` |
| `ModelLoadFailedAsync(model, reason)` | `ai.model.load_failed` |
| `OutOfMemoryAsync(model, device, requiredBytes?, availableBytes?)` | `ai.model.out_of_memory` |
| `EnergySaveUnloadAsync(model, idle)` | `ai.model.energy_save_unload` |
| `DownloadFinishedAsync(model, bytes, userId?)` | `ai.model.download_finished` |
| `DownloadFailedAsync(model, reason, userId?)` | `ai.model.download_failed` |
| `InstanceLoadedAsync`, `InstanceUnloadedAsync`, `InstanceLoadFailedAsync`, `InstanceEnergySaveUnloadAsync` | model örneği başına aynı türler |

- Örnekleri dikkate alan metotlar, modelin örnek kimliğini `NotificationEvent.Data` içine yerleştirir (`model`, `instance`). Çekirdekte model
  başına bir örnek bulunur (`0`); yerleşim eklentisinin replikaları metne "(instance N)" ekler ve yinelenen bildirimler örnek başına elenir.
- Dosya yolları, istemler veya gizli bilgiler içermeyen model kimlikleri ya da görünen adlar, cihaz adları ve kısa gerekçeler iletin;
  metinler 120 karakterlik tek satıra kısaltılır. Yinelenenleri eleme anahtarı tür + modeldir; dolayısıyla tekrar tekrar başarısız olan
  bir model, her zaman aralığında bir kez bildirilir.
- Çalışma zamanı bildirimlerini arka planda gönderir: yavaş veya başarısız bir bildirim; yüklemeyi, bellekten kaldırmayı ya da yanıtı
  hiçbir zaman geciktirmez veya başarısızlığa uğratmaz. Uç nokta modelleri (Ollama, OpenAI uyumlu) sunucuda bellek tutmaz ve bunlar için
  bildirim gönderilmez.

Kanallar, izinler ve teslim ayarları yönetim konularıdır: [Bildirimler](../administration/notifications.mdx).

## İlgili sayfalar {#related-pages}

- [Analizciler ve diller](./analyzers.md)
- [Veritabanı geçişleri](./database-migrations.md)
- [Testler](./testing.md)
- [Visual Studio'dan çalıştırma](./visual-studio)
- [MCP araç başvurusu](../mcp/tools.md) ve [HTTP API](../http-api/index.md)

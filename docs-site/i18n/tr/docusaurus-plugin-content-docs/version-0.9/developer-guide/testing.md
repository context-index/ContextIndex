---
title: "Testler"
description: "Dört test paketi, bunların nasıl çalıştırılıp filtreleneceği, isteğe bağlı testlere ait tüm ortam değişkenleri, kararsız test politikası, güvenilir test yazma kuralları ve güvenlik regresyon testlerinin konumu."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

ContextIndex'te, tümü **xUnit v3** ve **Microsoft.Testing.Platform** (`global.json`) kullanan dört test paketi vardır. Her değişiklik,
`main` dalına ulaşmadan önce bu dört paketin tümünden geçer ([Katkıda bulunma](./contributing.md#workflow)). İlk adımlar (derleme, Chromium kurulumu,
PostgreSQL değişkeni) [Visual Studio'dan çalıştırma](./visual-studio#tests) sayfasındadır; bu sayfa başvuru kaynağıdır.

## Dört test paketi {#the-four-suites}

| Test paketi | Test ettikleri | Notlar |
|---|---|---|
| `tests/ContextIndex.UnitTests` | Analizciler (C#, SQL, Markdown, Mermaid, HTML, Dart, yapısal kod analizcisi, yapılandırma, bildirim dosyaları), sürümleme, küçük güvenlik yardımcıları | **EF Core'a başvurmamalıdır**: C# analizci testleri, EF Core türlerinin çözümlenememesine dayanır. Bu nedenle modüllerin hızlı testleri entegrasyon testlerinde (`Modules/`) yer alır. |
| `tests/ContextIndex.IntegrationTests` | Modüller, arama ve alaka düzeyi, SQLite ve PostgreSQL üzerindeki bilgi depoları, MCP (gerçek stdio sunucusu da dahil), Git, eklentiler, OAuth, güvenlik, OpenAPI belgesi, yükseltmeler ve geçişler, sohbet, bildirimler, izleme, kullanım istatistikleri | CLI aracını alt süreç olarak başlatır; web uygulaması süreç içinde çalışır (`WebTestFactory`). Klasörler ilgili alana göre adlandırılır (`Mcp/`, `Git/`, `Upgrades/`, `Relevance/`, `Performance/`, …). |
| `tests/ContextIndex.Web.Tests` | bUnit ile Blazor bileşenleri, dokuz dilin tümünün kaynak dosyaları | Hızlıdır, tarayıcı kullanmaz. |
| `tests/ContextIndex.E2ETests` | Playwright for .NET ile başsız Chromium'da gerçek web uygulaması | Her test sınıfı kendi sunucusunu başlatır (kullanılmayan bir geri döngü (loopback) portunda üretim bileşimi, geçici bir veri dizini, test gerçek modeli gerektirmedikçe deterministik test embedding'leri); her test yeni bir tarayıcı bağlamı alır. Test koleksiyonlarını en fazla 4 iş parçacığıyla paralel çalıştırır (`xunit.runner.json`). |

`tests/ContextIndex.TestIdentityProvider`, oturum açma testlerinde ve tek oturum açmayı elle denemek için kullanılan, benzetim amaçlı bir OpenID Connect
sağlayıcısıdır ([Visual Studio'dan çalıştırma](./visual-studio#contextindextestidentityprovider)); bir test paketi değildir.

## Testleri çalıştırma {#running-the-tests}

```bash
dotnet build ContextIndex.sln -c Release
dotnet test --project tests/ContextIndex.UnitTests -c Release --no-build
dotnet test --project tests/ContextIndex.IntegrationTests -c Release --no-build
dotnet test --project tests/ContextIndex.Web.Tests -c Release --no-build
dotnet test --project tests/ContextIndex.E2ETests -c Release --no-build
```

Tümünü tek seferde çalıştırmak için: `pwsh ./scripts/verify.ps1` (Windows PowerShell 5.1: `powershell -ExecutionPolicy Bypass -File scripts\verify.ps1`) veya
`bash scripts/verify.sh`. Betikler araçları geri yükler, Release derlemesini oluşturur ve test paketlerini çalıştırır; Playwright için
Chromium kurulu değilse bir yönlendirme mesajıyla dururlar. `CONTEXTINDEX_SKIP_E2E=1` tarayıcı testlerini atlar.

Filtreler, `--` sonrasına yazılan Microsoft.Testing.Platform seçenekleridir:

```bash
dotnet test --project tests/ContextIndex.E2ETests -- --filter-class "*SearchTests"
dotnet test --project tests/ContextIndex.E2ETests -- --filter-method "*Folders*"
dotnet test --project tests/ContextIndex.IntegrationTests -- --filter-not-trait "Category=Performance"
```

Performans testleri `Category=Performance` özelliğini taşır; yoğun kullanılan bir makinede bunları kapsam dışında bırakın.

### CI'ın çalıştırdıkları {#what-ci-runs}

`.github/workflows/ci.yml`, `ubuntu-latest`, `windows-latest`, `macos-latest` (Apple Silicon)
ve `ubuntu-24.04-arm` üzerinde Release derlemesini oluşturur ve dört test paketini çalıştırır. Yalnızca `ubuntu-latest` üzerinde ayrıca:

- bir `pgvector/pgvector:pg17` hizmeti başlatır ve PostgreSQL testlerinin çalışması için
  `CONTEXTINDEX_TEST_POSTGRES` ile `CONTEXTINDEX_TEST_POSTGRES_ADMIN` değişkenlerini ayarlar;
- `contextindex models download` komutuyla varsayılan embedding modelini indirir ve gerçek model
  testlerinin çalışması için `CONTEXTINDEX_TEST_MODEL_DIR` değişkenini ayarlar;
- çalışma zamanı verilerinin veya gizli bilgilerin commit edilmediğini denetler.

Başarısız olan bir tarayıcı testi, ekran görüntülerini ve iz kayıtlarını `playwright-artifacts-<os>` adlı çıktı olarak yükler. GitHub Actions,
depo herkese açık olduğunda çalışır; o zamana kadar aynı doğrulama yerel olarak çalıştırılır ([Katkıda bulunma](./contributing.md#workflow)).

## İsteğe bağlı testler ve değişkenleri {#opt-in-variables}

Varsayılan makinede bulunmayan bir şeye ihtiyaç duyan testler, ilgili değişken ayarlanmadığında **gerekçesi belirtilerek atlanır** (örneğin
<span class="ci-msg">Set CONTEXTINDEX_TEST_POSTGRES to a PostgreSQL (with pgvector) connection string to run this test.</span>). Atlanan
bir test, başarılı bir test değildir: çekme isteğinde hangi isteğe bağlı test paketlerinin çalıştırıldığını belirtin.

### PostgreSQL testleri {#postgresql-tests}

| Değişken | Etkisi |
|---|---|
| `CONTEXTINDEX_TEST_POSTGRES` | Bir PostgreSQL bağlantı dizesi (CREATEDB yetkisine sahip ve pgvector'ü etkinleştirebilen bir kullanıcı). PostgreSQL depo testlerini, PostgreSQL yükseltme testlerini ve tüm işlem hattını (`EndToEndIndexingTests`, `CrossProjectImpactTests`, eşzamanlı dizinleme ve arama) PostgreSQL üzerinde de çalıştırır; E2E paketinde ise veritabanı seçimi testini çalıştırır. Her test sınıfı kendi `ci_test_<random>` veritabanını oluşturur ve ardından siler. |
| `CONTEXTINDEX_TEST_POSTGRES_ADMIN` | Bağlayıcı ve rol testleri (kendi rollerini oluşturup silerler) ile `DockerInitScriptTests` için parola ile kimlik doğrulama kullanan bir sunucuya ait **süper kullanıcı** bağlantısı. |
| `CONTEXTINDEX_TEST_POSTGRES_ROOT_CERT` | İsteğe bağlı: bağlayıcı testlerinin TLS denetimleri için kök sertifika. |
| `CONTEXTINDEX_TEST_EVAL_POSTGRES=1` | Bilgi erişim kalitesi değerlendirmesini PostgreSQL üzerinde de çalıştırır (`CONTEXTINDEX_TEST_MODEL_DIR` ile). |

Yerel bir sunucu: `docker run -d -p 5432:5432 -e POSTGRES_PASSWORD=<password> pgvector/pgvector:pg17`. Bu değişkenleri asla
gerçek veri içeren bir veritabanına yönlendirmeyin.

### Embedding modelleri ve alaka düzeyi {#embedding-models-and-relevance}

| Değişken | Etkisi |
|---|---|
| `CONTEXTINDEX_TEST_MODEL_DIR` | multilingual-e5-small modeline ait `model.onnx` ve `tokenizer.json` dosyalarını içeren bir klasör. Gerçek embedding modeli testlerini, bilgi erişim kalitesi sınırı denetimlerini ve E2E paketinde model indirme testini çalıştırır (model, `ContextIndex:Models:DownloadBaseUrl` üzerinden yerel bir yansıdan sunulur, internet kullanılmaz). |
| `CONTEXTINDEX_TEST_MODELS_ROOT` | Her katalog modeli kimliği için bir alt klasör içeren bir klasör: diğer katalog modellerinin referans tokenizer kimlikleri ve referans vektörleri. |
| `CONTEXTINDEX_TEST_COMPARE_MODELS` | Model karşılaştırması (`EmbeddingModelComparisonTests`) için virgülle ayrılmış katalog modeli kimlikleri; `CONTEXTINDEX_TEST_MODELS_ROOT` ve `CONTEXTINDEX_TEST_EFCORE_DIR` gerektirir. Yalnızca ölçüm yapar, eşik uygulamaz; `eval-<id>.json` ve `throughput.txt` dosyalarını `CONTEXTINDEX_TEST_EVAL_REPORT_DIR` ile belirtilen dizine yazar (varsayılan: geçici dizin). Anlamlı işlem hacmi ölçümleri için her test metodunu ayrı çalıştırın. |
| `CONTEXTINDEX_TEST_EFCORE_DIR` | `https://github.com/dotnet/efcore` deposunun bir çalışma kopyası (sayılar `f1dcd5a7bea8d821c39f3784fbd95e4e9a81a98c` commit'inde kaydedilmiştir): bilgi erişim kalitesi kontrolünün (`RetrievalQualityTests`, `CONTEXTINDEX_TEST_MODEL_DIR` ile; Recall@10 ve MRR@10, `TestData/retrieval-eval/baseline.json` değerlerinden en fazla bir puan sapmalıdır) ve model karşılaştırmasının veri kümesi. Dizinlenmesi birkaç dakika sürer. |
| `CONTEXTINDEX_TEST_EVAL_REPORT` | Bilgi erişim kalitesi değerlendirmesinin sorgu başına raporu için bir dosya. |
| `CONTEXTINDEX_TEST_COMPARE_PRECISION=1` | Modellerin sayısal hassasiyetlerini karşılaştırır (fp16 modeli için `CONTEXTINDEX_TEST_FP16_MODEL_DIR` ile). |
| `CONTEXTINDEX_TEST_EMBEDDINGS_ACCELERATION` | Alaka düzeyi testlerinde yerleşik ONNX sağlayıcısının kullanacağı donanım: `Auto` (varsayılan), `Cpu` veya `DirectML`. |
| `CONTEXTINDEX_MEASURE_SEARCH_QUALITY=1` | Arama kalitesi ölçümünü çalıştırır. |

### Yapay zekâ sohbet modelleri ve GPU {#ai-chat-models-and-gpu}

| Değişken | Etkisi |
|---|---|
| `CONTEXTINDEX_TEST_CHAT_MODEL` | Bir GGUF dosyası (örneğin katalogdaki `qwen2.5-0.5b-instruct-q4_k_m.gguf`): entegrasyon ve E2E testlerinde gerçek yerel üretim. `CONTEXTINDEX_TEST_CHAT_TRANSCRIPT` konuşma dökümünü bir dosyaya yazar. |
| `CONTEXTINDEX_TEST_REASONING_MODELS_DIR` | Gerçek asistan testleri için katalog sohbet modellerini içeren bir klasör; `CONTEXTINDEX_TEST_REASONING_MODEL` modeli seçer (varsayılan `qwen3-4b-q4km`, GPU durumu ekran görüntüsü testi için `qwen3-1.7b-q8`). |
| `CONTEXTINDEX_TEST_GPU=1` | Gerçek GPU testlerini çalıştırır. `CONTEXTINDEX_TEST_GPU_MODE` (varsayılan olarak `auto` veya `off`), `CONTEXTINDEX_TEST_GPU_LAYERS`, `CONTEXTINDEX_TEST_GPU_FORCE=1` ve `CONTEXTINDEX_TEST_GPU_RESULTS` (JSON sonuçları için bir dosya) bu testlerin ayrıntılarını ayarlar. |
| `CONTEXTINDEX_TEST_GPU_PLACEMENT=1` | Model yerleşimi testlerini çalıştırır; `CONTEXTINDEX_TEST_SECOND_MODEL` ikinci modeli belirtir (varsayılan `qwen3-4b-q4km`). |
| `CONTEXTINDEX_TEST_PINNED_MODELS_DIR` | Qwen3 4B ve Gemma 3 4B katalog dosyalarını içeren bir klasör: model başına cihaz sabitleme. |
| `CONTEXTINDEX_TEST_PARALLEL_MODELS_DIR` | Qwen3 1.7B ve Gemma 3 4B katalog dosyalarını içeren bir klasör: iki model ve paralel sohbetler. |
| `CONTEXTINDEX_TEST_VISION_MODELS_DIR` | Qwen3-VL 2B katalog dosyalarını (model ve projektör) içeren bir klasör; `CONTEXTINDEX_TEST_VISION_IMAGE` (4417 sayısını gösteren bir PNG) ile birlikte: gerçek bir model ekli bir görseli okur. `CONTEXTINDEX_TEST_VISION_CPU=1` testi GPU olmadan çalıştırır. |
| `CONTEXTINDEX_TEST_LOAD_PROGRESS=1` | Model yükleme ilerlemesi testleri (sonuçlar için `CONTEXTINDEX_TEST_LOAD_PROGRESS_RESULTS`). |

Bu testler hiçbir şey indirmez: model dosyalarını belirtilen konuma kendiniz yerleştirin (örneğin CLI ile, [`contextindex models`](../cli/models.md) veya
deneme amaçlı bir kurulumun *Yerel yapay zekâ modelleri* sayfası üzerinden).

### Ölçümler, kıyaslamalar ve ekran görüntüleri {#measurements-benchmarks-and-screenshots}

| Değişken | Etkisi |
|---|---|
| `CONTEXTINDEX_BENCHMARK` | Çok projeli kıyaslama için proje sayıları, örneğin `1,10,30`; `CONTEXTINDEX_BENCHMARK_STORAGE`, `…_LAYOUT`, `…_DATABASE`, `…_CONNECTOR` ve `…_OUT` kurulumu ve rapor dosyasını seçer. |
| `CONTEXTINDEX_TEST_VECTOR_DB`, `CONTEXTINDEX_TEST_VECTOR_PROJECT` | Mevcut bir SQLite proje veritabanına karşı vektör belleği ölçümü. |
| `CONTEXTINDEX_STRESS_PLUGIN_CONTEXTS=1` | Eklenti yükleme bağlamlarının stres testlerini çalıştırır (`PluginLoadContextStressTests`: tek bir süreçte 200 etkinleştirme ve altı test sunucusu); `CONTEXTINDEX_STRESS_PLUGIN_CONTEXTS_ROUNDS` etkinleştirme sayısını değiştirir. |
| `CONTEXTINDEX_OVERHEAD_REPORT` | İzlemenin ek yük raporu için bir dosya. |
| `CONTEXTINDEX_PERF_REPORT` | Graf gezgini performans raporu için bir dosya. |
| `CONTEXTINDEX_API_EXAMPLES` | Kaydedilen depolama API'si örnekleri için bir dosya. |
| `CONTEXTINDEX_E2E_SCREENSHOTS` | Bir klasör: E2E paketinin ekran görüntüsü testlerini çalıştırır. `CONTEXTINDEX_GS_SCREENSHOTS` genel arama için aynısını yapar. |
| `CONTEXTINDEX_E2E_HEADED=1` | E2E testleri çalışırken tarayıcıyı gösterir. |
| `CONTEXTINDEX_RECORD_MIGRATION_HISTORY=1` | Geçişlerin özetlerini kaydeder ([Veritabanı geçişleri](./database-migrations.md#the-recorded-migration-history)). |

Belge ekran görüntüleri test değildir: `tools/showcase` içindeki oluşturucudan gelirler ([Belgeler ve ekran görüntüleri](./documentation.md)).

## Güvenilir testler yazma {#writing-reliable-tests}

- **Yalıtım.** Her test kendi verisine sahiptir: geçici bir veri dizini, kendi PostgreSQL veritabanı (`ci_test_<random>`), E2E paketinde
  kendi sunucusu. Asla testlerin sırasına veya geliştiricinin veri dizinine bağımlı olmayın. Oluşturduğunuz kaynakları (veritabanları, roller,
  dosyalar), test başarısız olduğunda da temizleyin.
- **Sabit gecikmeler kullanmayın.** Tarayıcı testlerinde Playwright doğrulamalarıyla (`Expect(…).ToHaveTextAsync`) bekleyin, asla `Task.Delay` kullanmayın.
  E2E altyapısının `GotoAsync` metodu Blazor etkileşiminin hazır olmasını (`#ci-interactive[data-interactive=true]`) bekler. Entegrasyon testlerinde
  belirli bir sürenin geçmesini değil, zaman aşımı sınırı içinde bir koşulun gerçekleşmesini bekleyin.
- **Seçiciler.** İngilizce arayüz metinleriyle rol ve etiket seçicilerini (`GetByRole`, `GetByLabel`) tercih edin; erişilebilir adı
  olmayan yapısal öğelere `data-testid` öznitelikleri ekleyin.
- **E2E paketi, beklenmeyen konsol hatalarında, başarısız isteklerde veya Blazor hata bandı göründüğünde başarısız olur.** Mesajı filtrelemek yerine
  nedenini düzeltin.
- **Deterministik embedding'ler.** E2E testleri ve entegrasyon testlerinin çoğu deterministik test embedding'leri kullanır; yalnızca gerçek model
  için işaretlenmiş testler `CONTEXTINDEX_TEST_MODEL_DIR` gerektirir.
- **Zamanlama doğrulamalarının sınırları** geniş tutulur (yük altındaki CI makineleri); ölçülen değerler doğrulamada değil,
  bir rapor değişkeninde yer almalıdır.
- **Analizci testleri** tam satır numaralarını ve kesinliği doğrular; bir analizci değiştiğinde `Version` değerini artırın ([Analizciler ve
  diller](./analyzers.md#where-the-code-is)).
- **Tarayıcı testlerindeki başarısızlıklar**, tam sayfa ekran görüntüsünü ve Playwright iz kaydını
  `tests/ContextIndex.E2ETests/bin/<Configuration>/net11.0/playwright-artifacts/` dizinine yazar; bir iz kaydını
  `pwsh tests/ContextIndex.E2ETests/bin/<Configuration>/net11.0/playwright.ps1 show-trace <file>.trace.zip` komutuyla açın.

## Kararsız testler {#flaky-tests}

Kod değişikliği olmadan bazen başarısız olan bir test, testte veya üründe bir hata olduğunu gösterir. Politika:

1. **Önce her başarısızlığı gerçek kabul edin.** Herhangi bir şeyi yeniden çalıştırmadan önce hata ayrıntılarını, ekran görüntüsünü ve iz kaydını inceleyin.
2. **Başarısız testi tek başına yeniden çalıştırın** (`--filter-class` / `--filter-method`). Tek başına başarılı olup yalnızca diğer testlerle birlikte veya
   yük altında başarısız oluyorsa kararsızdır: zamanlama varsayımı, paylaşılan durum veya eksik bir bekleme söz konusudur.
3. **Bildirin.** Çekme isteği açıklamasında, bilinen kararsız testlerin yeniden çalıştırılmalarını sayılarıyla birlikte listeleyin (şablon bunu *Verification* altında ister). Yeni bir kararsız test için bir sorun kaydı açın.
4. **Nedeni düzeltin** (eksik bir bekleme, paylaşılan bir kaynak, üründe bir yarış durumu). Yeniden denemeler, daha uzun sabit gecikmeler veya toplu
   atlamalar eklemeyin; hemen düzeltilemeyen bir test, yalnızca sorun kaydını belirten açık bir gerekçeyle atlanır.
5. Tek başına da tekrarlanabilen bir başarısızlık gerçek bir başarısızlıktır: birleştirmeyi engeller.

## Güvenlik regresyon testleri {#security-regression-tests}

Test paketi belirtilmedikçe bunlar `tests/ContextIndex.IntegrationTests` içindeki entegrasyon testleridir:

| Alan | Test sınıfları |
|---|---|
| Yerel hesaplar, parola politikası, kilitleme, CLI ile kurtarma | `AuthenticationSecurityTests`, `CentralModeAuthenticationTests`, `CliAccountRecoveryTests` |
| İlk çalıştırma kurulumu | `SetupSecurityTests` |
| Oturumlar, çerezler, CSRF, istek sahteciliğine karşı koruma | `SessionSecurityTests`, `HttpHardeningTests`, `CentralModeHardeningTests`, `AuthenticationSecurityTests` |
| Yetkilendirme, proje yalıtımı, yönetici yetkisinin yeniden denetlenmesi | `ProjectIsolationTests`, `AuthorizationMatrixTests`, `WebSecurityTests`, `LinkAndPathExposureTests`, `Reports/ReportTests`, UnitTests `Security/AccessScopeTests` |
| API anahtarları | `ApiKeySecurityTests`, `WebSecurityTests` |
| OAuth sunucusu, harici OpenID Connect | `OAuth/OAuthAuthorizationServerTests`, `OAuth/OAuthDynamicRegistrationTests`, `OAuth/ExternalOidcSignInTests` |
| Üst bilgiler, CSP, HSTS, ana bilgisayar filtreleme, iletilen üst bilgiler | `HttpHardeningTests`, `CentralModeHardeningTests`, `ExplicitAllowedHostsTests`, `SetupSecurityTests`, E2E `ContentSecurityPolicyTests` |
| Hız sınırlama, istek sınırları | `RateLimitingTests`, `AnonymousRateLimitingTests`, `HttpHardeningTests`, `ProjectIsolationTests` |
| Hataların hassas bilgilerden arındırılması | `ErrorSanitizingTests`, UnitTests `Security/SafeErrorsTests` |
| Kaynak politikası, Git güvenliğini sıkılaştırma, salt okunur kaynaklar, açılan dosyalar | `SourcePolicyTests`, `Git/GitHardeningTests`, `Git/GitSourceTests`, `IndexingRobustnessTests`, `Indexing/IndexingLeaseAndReadOnlyTests`, UnitTests `Security/OpenedFilesTests` |
| MCP salt okunur araçları | `Mcp/McpHttpProtocolTests`, `Mcp/McpStdioProtocolTests` |
| Eklentiler | `PluginLoaderTests`, `PluginIntegrityTests`, `Indexing/SecureDefaultsTests` |
| Anahtar halkası koruması, günlüklerdeki gizli bilgiler, denetim | `DataProtectionKeyTests`, `OAuth/SecretLoggingTests`, `Audit/AuditCoverageTests`, `Audit/ConfigurationAuditTests` |
| Giden bağlantılar (modeller, embedding'ler) | `OutboundConnectionTests`, `Indexing/SecureDefaultsTests` |
| Yapay zekâ sohbeti: yalıtım, yetkilendirme, kaynak gösterimleri, istem enjeksiyonu, hassas bilgilerin maskelenmesi, indirmeler, uzak uç nokta onayı | `Chat/ChatPipelineTests`, `Chat/ChatDownloadTests`, `Chat/ChatRagUnitTests`, `Chat/ChatConcurrencyTests`, `OpenApi/OpenApiDocumentTests`, Web.Tests `ChatUiTests` |
| Yapay zekâ sohbeti: yanıt modları, kaynak atfı, web araması, bellek | `Chat/ChatModesTests`, `Chat/ChatWebSearchTests`, `Chat/ChatAttributionTests`, `OutboundConnectionTests` |
| Docker PostgreSQL rol betikleri | `PostgreSql/DockerInitScriptTests` |
| Commit edilen dosyalar (çalışma zamanı verileri, gizli bilgiler veya YZ notları bulunmamalıdır; CCA iş akışı sözleşmenin sürümünü ve özet değerini belirtir) | `RepositoryHygieneTests` |

Bu alanlardan birinde yapılan değişiklik, listelenen sınıflarda bir test ekler veya mevcut bir testi genişletir.

## İlgili sayfalar {#related-pages}

- [Visual Studio'dan çalıştırma: testler](./visual-studio#tests)
- [Veritabanı geçişleri: yükseltmeleri test etme](./database-migrations.md#testing-upgrades)
- [Katkıda bulunma ve sürümler](./contributing.md)
- [Yerelleştirme](./localization.md): kaynak testleri

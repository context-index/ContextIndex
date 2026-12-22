---
title: "Sistem gereksinimleri"
description: "Dizinleme ve yerel yapay zekâ modelleri için işletim sistemi, işlemci, bellek ve disk gereksinimleri, isteğe bağlı GPU hızlandırması ve veritabanları; ölçülen değerlerle."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

ContextIndex sıradan bir geliştirici bilgisayarında çalışır. Programın kendisi dışında hiçbir şey gerekmez: .NET kurulumu (sürüm
arşivleri çalışma zamanını içerir), veritabanı sunucusu, GPU, Docker veya bulut hizmeti gerekmez. Bu sayfada her bölümün gereksinimleri,
geliştirme sırasında ölçülen değerlerle birlikte listelenir.

## Bir bakışta {#at-a-glance}

| | Asgari | Önerilen |
|---|---|---|
| İşletim sistemi | Windows x64 veya ARM64, Linux x64 veya ARM64, Apple Silicon üzerinde macOS (bkz. [aşağıda](#operating-systems)) | Windows 10/11 x64 veya güncel bir Linux x64 dağıtımı |
| İşlemci | Herhangi bir x64 veya ARM64 işlemci | Büyük depolar ve yerel yapay zekâ sohbeti için 8 veya daha fazla çekirdek |
| Bellek (RAM) | Dizinleme ve arama için 4 GB | Yerel yapay zekâ sohbetiyle birlikte 16 GB (4B modeller) |
| Disk | Program, varsayılan embedding modeli ve küçük projeler için yaklaşık 1 GB | Her büyük depo için birkaç GB ve ek olarak sohbet modelleri (her biri 0,5 ila 5 GB) |
| GPU | Gerekmez | Vulkan 1.2 ve güncel bir sürücüye sahip GPU, yerel yapay zekâ sohbetini 5 ila 6 kat hızlandırır |
| Veritabanı | Gerekmez (SQLite yerleşiktir) | Ekip sunucuları ve çok büyük projeler için pgvector ile PostgreSQL 13 veya üzeri |
| Tarayıcı | Güncel bir tarayıcı | – |

## İşletim sistemleri {#operating-systems}

| Platform | Sürüm arşivi | Durum |
|---|---|---|
| Windows x64 | `win-x64` (`.zip`) | Doğrulandı: tam derleme ve test paketleri |
| Linux x64 (glibc) | `linux-x64` (`.tar.gz`) | Ubuntu 26.04 üzerinde doğrulandı |
| Linux ARM64 | `linux-arm64` (`.tar.gz`) | Sürekli entegrasyonda derlendi ve test edildi |
| Apple Silicon üzerinde macOS | `osx-arm64` (`.tar.gz`) | Sürekli entegrasyonda derlendi ve test edildi |
| Windows ARM64 | `win-arm64` (`.zip`) | Sürekli entegrasyonda derlendi, kuruldu ve başlatıldı (ARM üzerinde Windows 11); [sınırlamalar](#windows-arm64-and-intel-macs) |
| Intel üzerinde macOS | Yok: yalnızca [istemci aracı](../installation/client-agent.md) (`osx-x64`) | Sunucu Intel Mac'lerde çalışmaz; [nedeni](#windows-arm64-and-intel-macs) |
| Docker | `linux/amd64` ve `linux/arm64` için görüntü | Sürekli entegrasyonda derlendi ve test edildi |

musl kullanan Linux dağıtımları (Alpine gibi) için sürüm arşivi yoktur. Bunlar `dotnet publish -r <runtime>` komutu ve .NET 11 SDK
ile kaynak koddan derlenebilir; test edilmemiştir.

### Windows ARM64 ve Intel Mac'ler {#windows-arm64-and-intel-macs}

| | Windows ARM64 (`win-arm64`) | Intel üzerinde macOS (`osx-x64`) |
|---|---|---|
| Sunucu ve CLI | Evet: arşiv, MSI ve .NET aracı olarak CLI | Hayır |
| Embedding'ler (ONNX) | Windows x64'te olduğu gibi DirectML üzerinden GPU veya CPU | - |
| Yerel yapay zekâ sohbeti (llama.cpp) | Yalnızca CPU: llama.cpp'nin ARM64 için Vulkan derlemesi yoktur | - |
| İstemci aracı | Arşiv, MSI ve .NET aracı | Arşiv, pkg ve .NET aracı |

**Windows ARM64** tüm özelliklere sahiptir: dizinleme, arama, MCP araçları, embedding'ler ve yerel yapay zekâ sohbeti. Yalnızca yerel
yapay zekâ sohbeti CPU üzerinde çalışır. Pano bunu belirtir: **Yapay zekâ → Yerel yapay zekâ modelleri** altında GPU durumu, bu
sistemde GPU hızlandırmasının kullanılamadığını ve modellerin CPU üzerinde çalıştığını gösterir. ARM üzerinde Windows, `win-x64`
arşivini de öykünmeyle çalıştırır; yerel `win-arm64` arşivi daha hızlıdır ve daha az bellek kullanır.

**Intel Mac'ler** yalnızca istemci aracını alır. Embedding'leri hesaplayan ONNX Runtime'ın 1.23.2 sürümünden sonra Intel Mac derlemesi
yoktur ve ContextIndex, güvenlik güncellemeleri almayan eski bir ONNX Runtime ile dağıtılmaz. İstemci aracının ONNX Runtime'a ihtiyacı
yoktur: yalnızca dosyaları yükler, dizinlemeyi sunucu yapar. Sunucuyu başka bir bilgisayarda (Windows, Linux, Apple Silicon'lu bir Mac
veya Docker) çalıştırın ve Intel Mac'i [istemci aracıyla](../installation/client-agent.md) bağlayın.

Sürüm arşivleri **kendi kendine yeterlidir**: .NET 11 çalışma zamanını içerir. Kaynak koddan derlenen ve kendi kendine yeterli olmayan
bir uygulama, makinede ASP.NET Core 11 çalışma zamanına ihtiyaç duyar. İsteğe bağlı [.NET aracı olarak CLI](../cli/index.md#net-tool) da
çerçeveye bağımlıdır: .NET 11 SDK gerektirir (bu SDK, aracın üzerinde çalıştığı .NET 11 ve ASP.NET Core 11 çalışma zamanlarını içerir)
ve `win-x64`, `win-arm64`, `linux-x64`, `linux-arm64` ve `osx-arm64` için sunulur.

Linux'ta birkaç sistem kitaplığı kullanılır:

| Kitaplık | Gerektiği işlev | Paket (Debian/Ubuntu) |
|---|---|---|
| ICU | .NET küreselleştirme desteği (her zaman) | `libicu*` (neredeyse tüm dağıtımlarda kuruludur) |
| OpenMP çalışma zamanı | Yerel yapay zekâ sohbeti (isteğe bağlı) | `libgomp1` |
| Vulkan yükleyicisi ve GPU sürücüsü | Yerel yapay zekâ sohbetinde GPU hızlandırması (isteğe bağlı) | `libvulkan1` ve Mesa veya NVIDIA sürücüsü |
| Git | Git bilgilerini kullanan dizinleme: dallar, commit'ler, commit edilmemiş değişiklikler, Git ref'leri ve uzak yansılar (isteğe bağlı, önerilir) | `git` |

Git, Windows ve macOS'ta da isteğe bağlıdır. Git olmadan klasörler sıradan klasörler olarak okunur; sayfada şu metin gösterilir:
<span class="ci-ui" data-key="GitNotAvailableHint">Git ref'lerini dizinlemek ve depo bilgilerini göstermek için Git'i yükleyin ve PATH üzerinde kullanılabilir hale getirin.</span>

## İşlemci {#processor}

Asgari bir komut kümesi gereksinimi yoktur. Yerel yapay zekâ çalışma zamanı, başlangıçta en hızlı CPU sürümünü seçer (x64 üzerinde
AVX-512, AVX2, AVX veya bunların hiçbirini kullanmayan sürüm; ARM64 için ayrı bir derleme vardır).

İşlemcinin kullanımı:

- **Dizinleme**, işlemci iş parçacıklarının en fazla belirli bir oranını kullanır; varsayılan oran **%50** değeridir (Yönetim → Ayarlar
  altındaki <span class="ci-ui" data-key="IndexingMaxCpuPercent">Dizinleme CPU sınırı</span> ayarı, %10 ila %100). Arama, sohbet ve arayüz sınırlandırılmaz; böylece
  büyük bir depo dizinlenirken makine yanıt vermeye devam eder.
- **Embedding** (anlamsal arama için vektörlerin hesaplanması) CPU ile sınırlıdır ve bu sınır dahilinde her fiziksel çekirdek için bir işçi çalıştırır.
- **Yerel yapay zekâ sohbeti**, mantıksal işlemci sayısı 4'ten fazlaysa varsayılan olarak bunların yarısını kullanır (*İş parçacıkları* ayarı).
- **Boştayken**, web sunucusu yaklaşık %1 CPU kullanır.

## Bellek {#memory}

### Dizinleme ve arama {#indexing-and-search}

Büyük bir depoyla ölçülmüştür (dotnet/efcore: 6.386 dosya, 5.530 dosya dizinlenmiş; SQLite; 12 çekirdekli AMD Ryzen AI 9 HX 370):

| İşlem | Süre | İşlemin en yüksek bellek kullanımı |
|---|---|---|
| Embedding modeli olmadan tam dizinleme | 180 ila 220 s | 2,0 GB |
| Artımlı çalışma, değişiklik yok | 11 ila 13 s | 0,36 GB |
| Artımlı çalışma, değiştirilmiş 10 C# dosyası | 18 s | 1,2 GB |
| CPU üzerinde varsayılan modelle (multilingual-e5-small int8) embedding oluşturma | ≈ 56 parça/s | 0,8 GB |

Bir sunucu için başlangıç noktası: on binlerce belge ve yaklaşık 20 eşzamanlı kullanıcı için **2 vCPU ve 4 GB RAM**. Bu, o ölçekte
yapılmış bir ölçüm değil, tahmindir; ekip sunucusunun kapasitesini belirlemeden önce kendi kaynaklarınızla ölçüm yapın.

SQLite kullanılırken bir projenin vektörleri ilk anlamsal aramada belleğe yüklenir: float boyutlarının yaklaşık dörtte biri (int8);
örneğin, 768 boyutlu 117.000 vektör için ≈ 90 MB. Anlamsal arama yapılmadan 15 dakika geçtikten sonra veya bellek baskısı altında bir
dakika sonra bellekten kaldırılır. Çok büyük projeler için vektörleri veritabanında tutan [pgvector ile PostgreSQL](../installation/postgresql)
daha uygundur.

### Yerel yapay zekâ sohbeti (isteğe bağlı) {#local-ai-chat-optional}

Bir dil modeli, **ContextIndex'e ek olarak**, dosyası ve bağlam önbelleği için belleğe ihtiyaç duyar. Varsayılan 8.192 token bağlamı
için tahminler:

| Model (katalog) | Parametreler | İndirme | 8k bağlamda bellek |
|---|---|---|---|
| Qwen2.5 0.5B Instruct Q4_K_M | 0,5 B | 0,46 GB | ≈ 1,0 GB |
| IBM Granite 3.3 2B Instruct Q4_K_M | 2,5 B | 1,44 GB | ≈ 2,5 GB |
| Qwen3-VL 2B Instruct Q4_K_M | 2 B | 1,45 GB | ≈ 2,8 GB |
| Qwen3 1.7B Q8_0 | 1,7 B | 1,71 GB | ≈ 3,0 GB |
| IBM Granite 4.0 Micro Q4_K_M | 3 B | 1,96 GB | ≈ 3,0 GB |
| Gemma 3 4B Instruct Q4_K_M | 3,9 B | 2,32 GB | ≈ 3,1 GB |
| Phi-4-mini Instruct Q4_K_M | 3,8 B | 2,32 GB | ≈ 3,8 GB |
| Qwen3 4B Q4_K_M (önerilen) | 4,0 B | 2,33 GB | ≈ 3,9 GB |
| Qwen3 8B Q4_K_M | 8,2 B | 4,68 GB | ≈ 6,2 GB |
| Qwen3-VL 8B Instruct Q4_K_M | 8 B | 5,38 GB | ≈ 6,9 GB |

- ContextIndex'in kendisiyle birlikte 4B modeller için **16 GB RAM**, rahat kullanım sağlayan bir asgari miktardır; Qwen3 8B için 16 GB veya daha fazlası gerekir.
- Bir modelin her ek paralel sohbeti için bir bağlam önbelleği daha gerekir (örneğin, 8.192 token bağlamında Qwen3 1.7B için 0,75 GB).
- ContextIndex, bir modeli yüklemeden önce belleği kontrol eder. Varsayılan olarak yüklenen modeller belleğin **%75** kadarını kullanabilir
  (<span class="ci-ui" data-key="AiRtBudget">Modeller için bellek bütçesi</span> ayarı, %20 ila %95); aynı anda en fazla 2 model yüklenir. Kapsayıcı içinde,
  ana makinenin belleği değil, kapsayıcının bellek sınırı esas alınır.
- Model kataloğu her modeli <span class="ci-ui" data-key="AiFits">Bu makineye uygun</span>, <span class="ci-ui" data-key="AiTight">Bellek sınırda</span>
  (kullanılabilir belleğin %75'inden fazlası) veya <span class="ci-ui" data-key="AiTooLarge">Bu makine için çok büyük</span> olarak işaretler.

## GPU (isteğe bağlı) {#gpu-optional}

GPU **hiçbir zaman gerekli değildir**. ContextIndex, GPU'yu iki yerde kullanır:

| Bölüm | GPU desteği | GPU olmadan |
|---|---|---|
| **Yerel yapay zekâ sohbeti** (llama.cpp) | Windows x64, Linux x64 · Vulkan / macOS (Apple Silicon) · Metal. [İşletim sistemine göre GPU desteği](../plugins/gpu-support.mdx) | CPU |
| **Embedding'ler** (ONNX) | Windows (x64 ve ARM64) · DirectML / macOS (Apple Silicon) · CoreML / Linux (glibc) · WebGPU (Vulkan). [İşletim sistemine göre GPU desteği](../plugins/gpu-support.mdx) | CPU |

Referans bir dizüstü bilgisayarla ölçülmüştür (AMD Ryzen AI 9 HX 370, 32 GB, 16 GB belleğe sahip NVIDIA GeForce RTX 5080 Laptop GPU):

| Model | CPU üzerinde üretim | GPU üzerinde üretim | Video belleği |
|---|---|---|---|
| Qwen3 1.7B Q8_0 | 25 ila 28 token/s | 144 ila 156 token/s | 2,5 GB |
| Qwen3 4B Q4_K_M | 21 ila 23 token/s | 116 token/s | 3,3 GB |
| Qwen3 8B Q4_K_M | 12 ila 13 token/s | 61 ila 63 token/s | 5,4 GB |

- **Tümleşik GPU'lar**, sistem belleğini paylaşır. Yalnızca kullanılabilir bir harici GPU olmadığında veya siz seçtiğinizde ve ancak
  kısa bir öz sınama CPU hızının en az %90 kadarına ulaştıklarını gösterirse kullanılırlar. Bazı tümleşik GPU'lar CPU'dan daha yavaştır
  veya sürücüleri nedeniyle hata verir; bu durumda ContextIndex CPU'yu kullanmaya devam eder ve nedenini belirtir.
- **Küçük GPU'lar** (2 ila 4 GB), modelin katmanlarının en az yarısı boş video belleğine sığıyorsa modelin bir bölümünü çalıştırır.
- ContextIndex veya yeni bir sürücü kurulduktan sonraki ilk yanıt, sürücü gölgelendiricilerini derlerken bir defaya mahsus daha yavaş
  gelir (ölçülen süre yaklaşık 13 s).

GPU kurulu olduğu hâlde kullanılmıyorsa [GPU kullanılmıyor](../troubleshooting/gpu-not-used) sayfasına bakın.

## Disk {#disk}

| Öğe | Boyut |
|---|---|
| Program (sürüm arşivi, çıkarılmış) | Platformunun yerel kitaplıklarını içeren, kendi kendine yeterli .NET uygulaması. Yerel yapay zekâ çalışma zamanı 6 MB (macOS ARM64) ila 30 MB (Linux x64) ekler; Vulkan GPU arka ucu 52 MB (Windows x64) veya 55 MB (Linux x64) ekler. |
| Varsayılan embedding modeli (multilingual-e5-small, int8) | Yaklaşık 135 MB indirme |
| Katalogdaki diğer embedding modelleri | 217 MB (EmbeddingGemma 300M) ila 2,4 GB (Qwen3-Embedding 0.6B) |
| Sohbet modelleri | Her biri 0,46 GB ila 4,68 GB (yukarıdaki tabloya bakın) |
| Proje dizini | Kaynaklara ve embedding modeline bağlıdır. Ölçülen değerler: 5.530 belge ve 72.340 parça içeren dotnet/efcore (384 boyutlu vektörler) = **853 MB** SQLite veritabanı; 16.000 belge ve 117.000 parça içeren bir proje (768 boyutlu vektörler) = **1,4 GB** |
| Yedekler | Her veritabanı yükseltmesinden önce ve her `contextindex backup` çalıştırıldığında bir yedek: SQLite veritabanlarının tam kopyası. Yedekler hiçbir zaman otomatik olarak silinmez. |

Her şey [veri dizininde](../administration/data-directory) saklanır. Bu dizinin bulunduğu sürücüde dizinler, modeller ve veritabanlarının
en az bir ek kopyası için yer olduğundan emin olun: doğrulanmış bir yedek olmadan yükseltme çalışmaz ve mesajda ne kadar alanın eksik
olduğu belirtilir.

## Veritabanları {#databases}

| | SQLite (varsayılan) | pgvector ile PostgreSQL |
|---|---|---|
| Kurulum | Gerekmez: yerleşiktir | **pgvector** uzantısıyla PostgreSQL **13 veya üzeri** |
| Rol | – | **CREATEDB** yetkisine sahip bir rol (her proje için ayrı bir veritabanı oluşturulur) |
| Uygun kullanım | Tek makine; yaklaşık 50.000 parçaya veya proje veritabanı başına 1 GB boyuta kadar projeler | Ekip sunucuları, çok sayıda kullanıcı, çok büyük projeler |

ContextIndex, 50.000 parçayı veya 1 GB boyutunu aşan bir SQLite projesi için PostgreSQL önerir (bunu proje sayfasında gösterir ve
yöneticilere bir kez bildirim gönderir). [SQLite](../installation/sqlite) ve [pgvector ile PostgreSQL](../installation/postgresql) sayfalarına bakın.

## Ağ {#network}

- **Yerel mod** (varsayılan), yalnızca `127.0.0.1:5184` adresinde dinler: diğer bilgisayarlardan erişim sağlanamaz, güvenlik duvarı
  kuralı gerekmez.
- **Ekip sunucusu**, HTTPS kullanan bir ters proxy arkasında Merkezi modda çalışır. Web arayüzü sürekli bir bağlantı (WebSocket)
  tutar; proxy, WebSocket yükseltmelerini iletmelidir.
- Model **indirmeleri** için `huggingface.co` adresine ve CDN hizmetine (`*.hf.co`) veya bir yöneticinin yapılandırdığı yansıya HTTPS
  erişimi gerekir. İnternet erişimi olmayan makinelere modeller elle de kopyalanabilir.

## İlgili sayfalar {#related-pages}

- [Hızlı başlangıç](./quick-start)
- [Kurulum](../installation/)
- [Yerel yapay zekâ modelleri](../user-guide/local-ai-models)
- [GPU kullanılmıyor](../troubleshooting/gpu-not-used)

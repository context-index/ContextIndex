---
title: "Kavramlar ve sözlük"
description: "Projeler, kaynak klasörler, dizinleme çalışmaları, parçalar, embedding'ler, varlıklar, ilişkiler ve kesinlikleri, yönetim ve bilgi veritabanları, Yerel ve Merkezi modlar, MCP: ContextIndex'te her terimin anlamı."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Bu sayfa, ContextIndex'in tamamında ve bu belgelerde kullanılan terimleri açıklar. İlk bölümü bir kez okuyun; daha sonra bir terimi aramak için
[sözlüğü](#glossary) kullanın.

## Genel görünüm {#the-big-picture}

```text
Project "orders"
├── Source folder "api"     (code, Git working tree)     ─┐
├── Source folder "docs"    (documentation)               ├─ indexing run ─► knowledge database of "orders"
└── Source folder "db"      (code: SQL)                  ─┘                  ├── documents and chunks
                                                                            ├── embeddings (vectors)
Project link: "orders" depends on "billing"                                 └── entities and relationships

Management database: users, roles, permissions, projects, folders, settings, indexing runs, audit
```

1. Bir **proje**, birbiriyle ilişkili kaynakları gruplar; örneğin bir uygulamayı kodu, veritabanı betikleri ve
   belgeleriyle birlikte.
2. Her projenin bir veya daha fazla **kaynak klasörü** vardır: sunucudaki klasörler veya Git depoları. Bunlar yalnızca okunur.
3. Bir **dizinleme çalışması**, klasörleri okur, her dosyayı **parçalara** ayırır, her parça için bir **embedding** hesaplar ve
   **varlıkları** (sınıflar, tablolar, uç noktalar, …) ve aralarındaki **ilişkileri** çıkarır.
4. Bunların tamamı projenin kendi **bilgi veritabanında** saklanır. Kullanıcılar, ayarlar ve proje listesi
   **yönetim veritabanında** bulunur.
5. **Ara**, **bilgi grafı**, **etki analizi**, **yapay zekâ sohbeti** ve **MCP araçları**, okuma izniniz olan
   projelerin bilgi veritabanlarını okur.

## Projeler ve kaynaklar {#projects-and-sources}

**Proje.** Dizinleme, izin ve arama birimidir. Bir kimliği (küçük harfler, rakamlar, `-` ve `_`; daha sonra
değiştirilemez), adı, açıklaması, dizinleme zamanlaması, embedding profili ve bilgi veritabanı vardır. Kullanıcılara erişim izni
proje bazında verilir.

**Kaynak klasör.** Bir projeye ait olan ve **sunucunun gördüğü mutlak yol** olarak girilen klasördür (bir ekip sunucusunda,
kendi bilgisayarınızdaki değil, sunucudaki bir yol). Her klasörün bir **klasör adı** (yollarda kullanılan kısa bir tanımlayıcı, örneğin `docs`), bir
**türü** ve kendi dosya kuralları vardır:

| Tür | Varsayılan olarak dizinlenenler |
|---|---|
| <span class="ci-ui" data-key="Documentation">Dokümantasyon</span> | Markdown, metin, HTML, Mermaid ve SVG dosyaları ile SQL betikleri |
| <span class="ci-ui" data-key="Code">Kod</span> | Desteklenen dillerin kaynak kodu ve yapılandırma dosyaları, ayrıca Markdown ve metin dosyaları ile `Dockerfile` veya `Makefile` gibi bilinen dosya adları |
| <span class="ci-ui" data-key="KindMixed">Karma</span> | Her ikisi |

Dosya türleri klasör bazında (<span class="ci-ui" data-key="IncludeExtensions">Dahil edilecek uzantılar</span>, <span class="ci-ui" data-key="ExcludePatterns">Hariç tutma desenleri</span>,
<span class="ci-ui" data-key="MaxFileSizeKb">Maksimum dosya boyutu (KB)</span>, <span class="ci-ui" data-key="RespectGitIgnore">.gitignore dosyasına uy</span>) ve genel olarak
Yönetim → Ayarlar altında değiştirilebilir. Gizli bilgi içeren dosyalar (`.env`, anahtarlar, sertifikalar, kimlik bilgisi dosyaları) hiçbir zaman dizinlenmez. Varsayılan olarak 256 MB'a kadar olan dosyalar dizinlenir
(projeler ve klasörler bunu 4 GB'a yükseltebilir); 16 MB üzerindeki dosyalar akış olarak okunur, bkz. [Büyük dosyalar](../user-guide/large-files.md).

**Git modu.** Git deposu olan bir klasörün nasıl okunduğunu belirler:

| Mod | Anlamı |
|---|---|
| <span class="ci-ui" data-key="GitModeAuto">Otomatik</span> | Klasör bir depoysa çalışma ağacı Git aracılığıyla okunur. |
| <span class="ci-ui" data-key="GitModeWorkingTree">Çalışma ağacı</span> | Commit edilmemiş yerel değişiklikleri içerir (bu şekilde işaretlenir). |
| <span class="ci-ui" data-key="GitModeRef">Dal / etiket / commit</span> | Bir referansın commit edilmiş içeriği; çalışma ağacına hiçbir zaman dokunulmaz. |
| <span class="ci-ui" data-key="GitModeRemoteMirror">Uzak yansı</span> | Veri dizininde tutulan, uzak bir deponun özel çıplak yansısı. |
| <span class="ci-ui" data-key="GitModeNone">Yalnızca dosya sistemi</span> | Bir depo içinde bile dosyalar doğrudan listelenir. |

**Kapsam** (<span class="ci-ui" data-key="ScopeLocal">yerel</span> veya <span class="ci-ui" data-key="ScopeApproved">onaylı</span>): onaylı içerik, merkezi ve gözden geçirilmiş
bilgidir; örneğin bir deponun ana dalı. Aramalar ve MCP araçları onaylı içerikle sınırlandırılabilir.

**Proje bağlantısı.** İki proje arasında belgelenmiş bir bağımlılıktır (<span class="ci-ui" data-key="LinkDependsOn">Bağımlı</span>, <span class="ci-ui" data-key="LinkRelated">İlgili</span>,
<span class="ci-ui" data-key="LinkSharesDatabase">Veritabanını paylaşıyor</span>). Bağlantılar, projeler arasında aramayı mümkün kılar ve uygulamalar arasındaki referansları çözümler;
örneğin bir arka ucu çağıran istemci.

**Alt proje.** Bir kaynak klasörün içindeki derleme bildiriminde bulunan projedir: bir çözümdeki .NET projesi, bir npm çalışma alanı paketi,
bir Go modülü, bir Maven modülü vb. Alt projeler dizinleme sırasında tanınır; yapılandırılmazlar. Bir kaynak klasör,
alt proje değildir.

## Dizinleme {#indexing}

**Dizinleme çalışması.** Bir projenin klasörlerinin bir kez taranmasıdır. Yeni, değiştirilmiş, yeniden adlandırılmış ve silinmiş dosyaları bulur, değiştirilenleri
okur ve analiz eder, ilişkileri bağlar ve eksik embedding'leri hesaplar. Durumu <span class="ci-ui" data-key="JobQueued">Kuyrukta</span>,
<span class="ci-ui" data-key="DeletionRunning">Sürüyor</span>, <span class="ci-ui" data-key="RunStatus_Succeeded">Başarılı</span>, <span class="ci-ui" data-key="RunStatus_CompletedWithErrors">Hatalarla tamamlandı</span> (arama yapılabilir,
ancak bazı dosyalar veya klasörler işlenememiştir), <span class="ci-ui" data-key="AccelerationState_failed">Başarısız</span>, <span class="ci-ui" data-key="CloudDownloadStatus_cancelled">İptal edildi</span> veya
<span class="ci-ui" data-key="ChatStatusInterrupted">Kesildi</span> (uygulama çalışma sırasında durmuştur) olabilir.

**Artımlı dizinleme.** Yalnızca içeriği değişen dosyalar yeniden okunur ve analiz edilir (içerik özetleri, Git blob kimlikleri, yeniden adlandırma
tespiti). <span class="ci-ui" data-key="FullRebuild">Tam yeniden oluşturma</span>, her dosyayı yeniden okur, analiz eder ve her dosyanın embedding'lerini yeniden oluşturur.

**Dizinleme modu** (zamanlama):

| Mod | Çalışmanın ne zaman başladığı |
|---|---|
| <span class="ci-ui" data-key="IndexingModeManual">Manuel</span> | Yalnızca bir kullanıcı veya API tarafından başlatıldığında. |
| <span class="ci-ui" data-key="IndexingModeInterval">Aralık</span> | Değişen dosyaları düzenli aralıklarla yeniden dizinler (ilk kurulumda her 30 dakikada bir). |
| <span class="ci-ui" data-key="IndexingModeWatch">İzle</span> | Klasörleri izler ve değişikliklerden kısa bir süre sonra yeniden dizinler. |
| <span class="ci-ui" data-key="EmbeddingChoiceDefaultProfile">Sistem varsayılanı</span> | Yönetim ayarlarındaki varsayılanı kullanır. |

Çalışmalar ayrıca uygulama başladığında (<span class="ci-ui" data-key="IndexOnStartup">Başlangıçta dizinle</span>), bir projenin yapılandırması kaydedildiğinde
ve bir embedding modeli indirildikten sonra da başlar.

**Tanılama mesajı.** Bir dizinleme çalışmasının bir dosya, klasör veya aşama hakkında ürettiği, önem derecesi (bilgi, uyarı, hata) olan mesajdır.
İzleme → Dizinleme İşleri altında gösterilir.

**Analizci.** Bir dosya türünü anlayan bileşendir: C# için Roslyn, SQL için T-SQL ve DDL ayrıştırıcısı, Dart ayrıştırıcısı, Markdown,
Mermaid ve HTML/SVG diyagram ayrıştırıcıları, 25'ten fazla başka dil için yapısal analizci ve yapılandırma
dosyaları için anahtar yollarını tanıyan analizci. Eklentiler analizci ekleyebilir.

## Belgeler, parçalar ve embedding'ler {#documents-chunks-and-embeddings}

**Belge.** Bir klasörde (ve Git referansları için bir dalda) dizinlenmiş tek bir dosyadır.

**Parça.** Bir belgenin kendi başına aranan ve kaynak gösterilen bölümüdür: bir Markdown bölümü, bir sınıf veya metot bildirimi,
bir yapılandırma dosyasındaki anahtar yolu. Her parça satır numaralarını korur; böylece her sonuç `file:line` biçiminde kaynak gösterilebilir.

**Embedding.** Bir parçanın anlamını tanımlayan sayılardan oluşan vektördür (örneğin 384 sayı). Anlamı benzer olan iki metnin
vektörleri de benzerdir; anlamsal arama bundan yararlanır. Embedding'ler yerel olarak bir **embedding modeli** tarafından hesaplanır.

**Embedding modeli.** Metni vektörlere dönüştüren küçük bir sinir ağıdır. Varsayılan model **multilingual-e5-small** modelidir (yaklaşık 135 MB,
CPU üzerinde hızlıdır); katalogdaki daha büyük modeller daha iyi kalite sağlar. Modeller Yapay zekâ → Modeller ve Embedding'ler altında indirilir.

**Embedding profili.** Bir projenin hangi modeli (veya hangi yerel embedding sunucusunu) kullandığını belirler. Farklı modellerin vektörleri hiçbir zaman karıştırılmaz:
bir projenin modeli değiştirildiğinde, bir sonraki dizinleme çalışmasında projenin embedding'leri yeniden oluşturulur. Değişmemiş bir metnin embedding'i hiçbir zaman iki kez oluşturulmaz.

**Bekleyen embedding'ler.** Dizinlenmiş ancak henüz vektörü olmayan parçalardır (model eksiktir veya embedding işlemi devam ediyordur). Anahtar kelime
araması bunları bulur; embedding'leri oluşturulana kadar anlamsal arama bulamaz.

**Arama modları.**

| Mod | Sonuçları nasıl bulur |
|---|---|
| Anahtar kelime | Metindeki sözcükler ve tanımlayıcılar (BM25 sıralaması). Tam adları bulur. |
| Anlamsal | Sorunuzun vektörüne yakın vektörler. Aynı anlamı farklı sözcüklerle veya başka bir dilde ifade eden metinleri bulur. |
| Hibrit (varsayılan) | Her ikisi, tek bir sıralamada birleştirilir (karşılıklı sıra birleştirme). |

## Varlıklar, ilişkiler ve kanıtlar {#entities-relationships-and-evidence}

**Varlık.** Analizcilerin tanıdığı bir öğedir: uygulama, hizmet, özellik, sınıf, metot, uç nokta, tablo,
sütun, anahtar, dizin, tetikleyici, prosedür, dosya. Varlıkların `table:sales.orders` gibi bir anahtarı vardır.

**İlişki.** İki varlık arasındaki yönlü bağlantıdır: çağrı, kalıtım, içe aktarma, referans, yabancı anahtar,
bir tablodaki tetikleyici, belge bağlantısı. Her ilişki kendi **kanıtını** (bulunduğu dosya ve satırlar) ve bir
**kesinlik** düzeyini taşır:

| Kesinlik | Anlamı | Varsayılan olarak gösterilir |
|---|---|---|
| **doğrulanmış** | Bir ayrıştırıcı veya derleyici tarafından bir kaynak öğesinden kanıtlanmıştır (DDL kısıtlaması, çözümlenmiş C# sembolü). | evet |
| **belgelenmiş** | Belgelerde açıkça belirtilmiştir (yapılandırılmış tablolar, diyagramlar, ön bilgiler, bağlantılar). | evet |
| **çıkarımsal** | Sezgisel yöntemlerle türetilmiştir (ad eşleşmeleri, metindeki anmalar): yalnızca *olası* bir ilişkidir. | hayır, yalnızca istek üzerine |
| **bilinmiyor** | Hedef veya ilişkinin niteliği belirlenememiştir (çözümlenemeyen veya belirsiz referans). | çözümlenmemiş referanslar olarak |

**Bilgi grafı.** Okuma izniniz olan projelerin tüm varlıkları ve ilişkileridir; proje bağlantıları aracılığıyla projeler arasında uzanır.

**Etki analizi.** Bir varlıktan başlayarak ilişkileri aşağı veya yukarı yönde izler ve o varlığın değiştirilmesinden nelerin etkilenebileceğini
türe göre gruplandırarak, yollar, döngüler ve bir eksiksizlik notuyla birlikte gösterir.

## Veritabanları ve depolama {#databases-and-storage}

**Yönetim veritabanı.** Her kurulumda bir tane bulunur. Kullanıcıları, rolleri, izinleri, API anahtarlarını, OAuth istemcilerini, ayarları, projeleri ve
klasörlerini, dizinleme çalışmalarını, bildirimleri, izlemeyi ve denetim günlüğünü tutar. SQLite (veri dizinindeki `contextindex.db`) veya bir
PostgreSQL veritabanıdır. [İlk çalıştırma kurulumu](./first-run-setup) sırasında seçilir.

**Bilgi veritabanı** (proje veritabanı). Her projede bir tane bulunur. Projenin belgelerini, parçalarını, vektörlerini, varlıklarını ve
ilişkilerini tutar. Veri dizinindeki SQLite dosyaları (`projects/<project-id>-<hash>.db`) veya yapılandırılmış sunucudaki PostgreSQL veritabanlarıdır
(`ci_<project-id>_<hash>`). Her proje farklı bir sağlayıcı kullanabilir; arama bunların tümünde çalışır.

**Paylaşılan veritabanı.** Bir uyumluluk modudur: projenin bilgisi, kendine ait bir veritabanı yerine yönetim veritabanındaki paylaşılan
tablolarda tutulur. Proje başına veritabanları kullanıma sunulmadan önce oluşturulan projeler bunu kullanır.

**Veritabanı bağlantısı.** PostgreSQL proje veritabanlarını oluşturan ve açan tek kayıtlı PostgreSQL sunucusudur (Yönetim → Veritabanı bağlantıları).
Bir **hazırlık kullanıcısı** (`CREATEDB` gerektirir; proje veritabanlarının ve şemalarının sahibidir) ve isteğe bağlı bir
**çalışma zamanı kullanıcısı** (`CREATEDB` yoktur; okuma ve yazma yapar) vardır.

**pgvector.** Vektörleri saklayan ve bir HNSW diziniyle arayan PostgreSQL uzantısıdır. PostgreSQL üzerinde gereklidir.

**Veri dizini.** ContextIndex'in yerel olarak sakladığı her şeyi içeren klasördür: SQLite veritabanları, `database.json` (hangi yönetim
veritabanının kullanıldığı), **anahtar halkası** (`keys/`, parolaları, çerezleri ve OAuth anahtarlarını şifreleyen anahtarlar), modeller, Git yansıları, eklentiler ve
yedekler. Bkz. [Veri dizini](../administration/data-directory).

## Dağıtım {#deployment}

**Yerel mod** (varsayılan). Kişisel bir kurulumdur: web sunucusu yalnızca `127.0.0.1:5184` üzerinde dinler, yalnızca
`localhost`, `127.0.0.1` ve `[::1]` ana bilgisayar adlarını kabul eder ve herhangi bir yerel klasör dizinlenebilir.

**Merkezi mod.** Bir ekip sunucusudur: ters proxy arkasında HTTPS (güvenli çerezler, HSTS, güvenilen proxy'lerden iletilen üst bilgiler) kullanır; yalnızca
yapılandırılmış kaynak köklerinin (`ContextIndex:AllowedSourceRoots`) altındaki klasörler dizinlenebilir. Bkz. [Dağıtım modları](../administration/deployment-modes).

**Kurulum token'ı.** Henüz hiçbir kullanıcı yokken sunucunun konsoluna ve günlüğüne yazdırılan, 30 dakika geçerli tek kullanımlık bir koddur. Aynı makinede de
olsa her ilk çalıştırma kurulumu bu kodu gerektirir; böylece ilk yöneticiyi yalnızca sunucuya erişimi olan biri oluşturabilir.

**Web sunucusu ve CLI.** Web sunucusu (`ContextIndex.Web`), arayüzü, API'yi, uzak MCP uç noktasını ve arka planda
dizinlemeyi çalıştırır. CLI (`contextindex`), aynı işlevleri bir terminalde ve yerel MCP sunucusunu çalıştırır. Her ikisi de aynı veri dizinini kullanır;
proje başına bir kilit dosyası, belirli bir anda bir projeyi yalnızca birinin dizinlemesini sağlar.

## Kullanıcılar ve erişim {#users-and-access}

**Roller.**

| Rol | Anlamı |
|---|---|
| <span class="ci-ui" data-key="RoleAdministrator">Yönetici</span> | Kullanıcılar, ayarlar ve tüm projeler dahil tam erişim. |
| <span class="ci-ui" data-key="RoleMaintainer">Bakımcı</span> | Yönetme izni olan projeleri yönetir; erişim izni verilen projeleri okur. |
| <span class="ci-ui" data-key="RoleReader">Okuyucu</span> | Erişim izni verilen projeleri okur; bir projeyi yalnızca kimlik sağlayıcısındaki gruplarından birine verilen yönetme izni aracılığıyla yönetir. |

**Proje izni** (erişim izni). Bir kullanıcıya, role veya kimlik sağlayıcısındaki bir gruba bir proje için (veya tüm projeler için `*`)
verilen okuma veya yönetme erişimidir.

**API anahtarı.** HTTP API ve uzak MCP için bir kullanıcıya ait olan ve o kullanıcının projeleriyle sınırlı bir anahtardır (`cix_…`). HTTP API için yazma veya yönetim erişimi seçilmedikçe salt okunurdur. İptal edilebilir.

**Tek oturum açma (OIDC).** Yerel hesapların yanı sıra, OpenID Connect aracılığıyla şirketin kimlik sağlayıcısıyla oturum açmadır.

## Yapay zekâ {#ai}

**MCP (Model Context Protocol).** Kodlama ajanlarının araçları çağırmak için kullandığı standart arayüzdür. ContextIndex, yerel olarak
**stdio** üzerinden (`contextindex mcp`, ajan tarafından başlatılır) ve uzaktan `/mcp` adresinde **Streamable HTTP** üzerinden (API anahtarı veya OAuth) salt okunur yerleşik araçlar sunar (bkz. [araç başvurusu](../mcp/tools.md)).

**Yapay zekâ sohbeti.** İsteğe bağlıdır, varsayılan olarak açıktır; indirilmiş bir model gerektirir. Projelerinizle ilgili sorular, aramanın bulduğu kanıtlara dayanarak
yerel bir dil modeli tarafından doğrulanmış kaynak atıflarıyla yanıtlanır.

**Sohbet modeli.** Özenle seçilmiş katalogdan (Qwen3, Gemma 3, Phi-4-mini, IBM
Granite) indirilen ve ContextIndex içinde **llama.cpp** tarafından CPU üzerinde veya **Vulkan** aracılığıyla GPU üzerinde çalıştırılan, GGUF biçiminde bir dil modeli dosyasıdır.

**Sabitleme.** Otomatik yerleşim yerine bir sohbet modelini bir cihaza (bir GPU'ya veya yalnızca CPU'ya) atamadır.

## Sözlük {#glossary}

| Terim | Kısa tanım | Bölüm |
|---|---|---|
| Analizci | Bir dosya türünü anlar, parçaları ve varlıkları çıkarır | [Dizinleme](#indexing) |
| API anahtarı | API ve uzak MCP için `cix_…` anahtarı, varsayılan olarak salt okunur | [Kullanıcılar ve erişim](#users-and-access) |
| Onaylı (kapsam) | Bir klasörün gözden geçirilmiş, merkezi içeriği | [Projeler ve kaynaklar](#projects-and-sources) |
| Merkezi mod | HTTPS arkasındaki ekip sunucusu modu | [Dağıtım](#deployment) |
| Kesinlik | doğrulanmış, belgelenmiş, çıkarımsal, bilinmiyor | [Varlıklar, ilişkiler ve kanıtlar](#entities-relationships-and-evidence) |
| Parça | Bir belgenin aranabilir, kaynak gösterilebilir bölümü | [Belgeler, parçalar ve embedding'ler](#documents-chunks-and-embeddings) |
| Veri dizini | Veritabanlarını, anahtarları ve modelleri içeren yerel klasör | [Veritabanları ve depolama](#databases-and-storage) |
| Tanılama mesajı | Bir dizinleme çalışmasının mesajı | [Dizinleme](#indexing) |
| Belge | Dizinlenmiş tek bir dosya | [Belgeler, parçalar ve embedding'ler](#documents-chunks-and-embeddings) |
| Embedding | Bir parçanın anlamını tanımlayan vektör | [Belgeler, parçalar ve embedding'ler](#documents-chunks-and-embeddings) |
| Embedding profili | Bir projenin vektörlerinin üretildiği model | [Belgeler, parçalar ve embedding'ler](#documents-chunks-and-embeddings) |
| Varlık | Tanınan öğe: sınıf, tablo, uç nokta, … | [Varlıklar, ilişkiler ve kanıtlar](#entities-relationships-and-evidence) |
| Kanıt | Bir ilişkinin bulunduğu dosya ve satırlar | [Varlıklar, ilişkiler ve kanıtlar](#entities-relationships-and-evidence) |
| Git modu | Bir depo klasörünün nasıl okunduğu | [Projeler ve kaynaklar](#projects-and-sources) |
| Hibrit arama | Birleştirilmiş anahtar kelime ve anlamsal arama | [Belgeler, parçalar ve embedding'ler](#documents-chunks-and-embeddings) |
| Etki analizi | Bir değişikliğin neleri etkileyebileceği | [Varlıklar, ilişkiler ve kanıtlar](#entities-relationships-and-evidence) |
| Dizinleme çalışması | Bir projenin klasörlerinin bir kez taranması | [Dizinleme](#indexing) |
| Anahtar halkası | Gizli bilgileri ve çerezleri şifreleyen, `keys/` içindeki anahtarlar | [Veritabanları ve depolama](#databases-and-storage) |
| Bilgi veritabanı | Bir projenin kendi veritabanı | [Veritabanları ve depolama](#databases-and-storage) |
| Yerel mod | Kişisel mod, yalnızca geri döngü adresi | [Dağıtım](#deployment) |
| Yönetim veritabanı | Kullanıcılar, ayarlar, projeler, çalışmalar | [Veritabanları ve depolama](#databases-and-storage) |
| MCP | Kodlama ajanları için araç arayüzü | [Yapay zekâ](#ai) |
| pgvector | Vektörler için PostgreSQL uzantısı | [Veritabanları ve depolama](#databases-and-storage) |
| Proje | Dizinleme, izin ve arama birimi | [Projeler ve kaynaklar](#projects-and-sources) |
| Proje bağlantısı | Projeler arasında belgelenmiş bağımlılık | [Projeler ve kaynaklar](#projects-and-sources) |
| Hazırlık kullanıcısı | CREATEDB yetkisine sahip, proje veritabanlarının sahibi olan PostgreSQL rolü | [Veritabanları ve depolama](#databases-and-storage) |
| İlişki | İki varlık arasındaki yönlü bağlantı | [Varlıklar, ilişkiler ve kanıtlar](#entities-relationships-and-evidence) |
| Çalışma zamanı kullanıcısı | Okuma ve yazma için kullanılan, CREATEDB yetkisi olmayan isteğe bağlı PostgreSQL rolü | [Veritabanları ve depolama](#databases-and-storage) |
| Kurulum token'ı | İlk çalıştırma kurulumunun her zaman istediği tek kullanımlık kod | [Dağıtım](#deployment) |
| Kaynak klasör | Bir projenin klasörü veya deposu | [Projeler ve kaynaklar](#projects-and-sources) |
| Alt proje | Bir derleme bildiriminde bulunan proje | [Projeler ve kaynaklar](#projects-and-sources) |

## İlgili sayfalar {#related-pages}

- [ContextIndex nedir?](./what-is-contextindex)
- [Dizinleme nasıl çalışır](./how-indexing-works)
- [Projeler](../user-guide/projects) ve [Ara](../user-guide/search)
- [Dağıtım modları](../administration/deployment-modes)
- [Veri dizini](../administration/data-directory)

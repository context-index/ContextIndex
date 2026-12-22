---
title: Araç başvurusu
description: ContextIndex'in her MCP aracının bağımsız değişkenleri (tür, varsayılan değer, sınırlar), sonuç alanları ve hata mesajları ile varlık anahtarları, kesinlik ve graf araçlarının ortak kanıt filtreleri.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

ContextIndex aşağıda listelenen **yerleşik araçları** kaydeder; bunların her biri salt okunurdur. Bunlar yerel stdio sunucusunda ve uzak `/mcp`
uç noktasında aynıdır; [Entegrasyonlar ve MCP](./connect-a-client.md#the-integrations-mcp-page) sayfasında
<span class="ci-ui" data-key="McpTools">MCP araçları</span> altında listelenirler. Eklentilerin araçları, yalnızca bir yönetici lisanslı bir
sağlayıcıyı etkinleştirdiği sürece bunların yanında listelenir; bkz. [Eklenti araçları](#plugin-tools).
Bu sayfa, her bağımsız değişkeni ve her sonuç alanını sunucudaki uygulamasına göre açıklar. Tırnak içindeki araç açıklamaları, ajanların `tools/list` içinde aldığı açıklamalardır.

Bir çözümleyici bağlantılı bir proje belirttiğinde `get_entity_relationships`, çözümlenen ilişkide `otherProjectId` alanını, grafik kenarları ise `targetProjectId` alanını içerir. Aynı anahtar birden fazla projede varsa bu alanlar projeyi belirtir. Her iki proje için okuma iznin varsa grafik gezgini ve `get_cross_project_map` çözümlenen hedefi gösterir.

## Bir bakışta {#at-a-glance}

| Araç | Sağladığı yanıtlar | Tipik soru |
|---|---|---|
| [`search_documentation`](#search_documentation) | Sayfa bağlantılarıyla birlikte ContextIndex dokümantasyonundan bölümler | "Kontrol panelinde nasıl proje eklerim?" |
| [`search_knowledge`](#search_knowledge) | Kaynak atıflarıyla birlikte belge ve kod bölümleri | "Sipariş durumu nerede değiştiriliyor?" |
| [`get_document`](#get_document) | Satır aralıklarına göre tek bir belgenin metni | "schema.sql dosyasının 40–80. satırlarını gösterin." |
| [`get_json_value`](#get_json_value) | Dosyayı okumadan, JSON Pointer ile bir JSON belgesinin tek bir değeri | "evidence.json içinde 12. vakanın sonucu nedir?" |
| [`get_document_hierarchy`](#get_document_hierarchy) | Numaralandırılmış belge ağacı (1, 1.1, 1.1.2 …) | "1.2 bölümünün altında neler var?" |
| [`get_table_details`](#get_table_details) | Bir tablonun veya görünümün sütunları, anahtarları, dizinleri, tetikleyicileri ve kullanımları | "Orders tablosunun yapısı nasıl ve bu tabloya kim yazıyor?" |
| [`find_entities`](#find_entities) | Ada göre varlıklar: tablolar, sınıflar, metotlar, uç noktalar, özellikler … | "PaymentService adlı bir sınıf var mı?" |
| [`get_entity_relationships`](#get_entity_relationships) | Bir varlığın tanımları ve doğrudan ilişkileri | "OrderService neyi çağırıyor ve onu ne çağırıyor?" |
| [`trace_dependencies`](#trace_dependencies) | Çok düzeyli bir bağımlılık grafı | "Ödeme işlemi üç düzey derinliğe kadar nelere bağımlı?" |
| [`analyze_impact`](#analyze_impact) | Bir değişiklikten etkilenebilecek öğeler, türlerine göre gruplandırılmış olarak | "Orders tablosunu değiştirirsem ne bozulur?" |
| [`get_impact_diagram`](#get_impact_diagram) | İlişkileri gösteren bir Mermaid akış şeması | "Orders tablosunu nelerin kullandığını çizin." |
| [`get_project_structure`](#get_project_structure) | Alt projeler, çözümler, bağımlılıklar, giriş noktaları, testler, klasör ağacı | "Çözümde hangi projeler var?" |
| [`get_project_information`](#get_project_information) | Projeler, kaynak klasörler, Git durumu, bağlantılar, istatistikler | "Hangi projeler dizinlenmiş?" |
| [`get_indexing_status`](#get_indexing_status) | Dizinin güncel olup olmadığı, süren çalışma aşama ve işçi bazında tahmini kalan süreyle, duraklatılmış ve son çalışmalar, vektör dizininin durumu, sorunlar | "Dizin güncel mi?" |
| [`get_architecture_map`](#get_architecture_map) | Modüller, hizmetler, denetleyiciler, veri erişimi ve bunlar arasındaki iletişim | "Arka ucun mimarisini gösterin." |
| [`get_file_dependencies`](#get_file_dependencies) | Bir dosyanın nelere bağımlı olduğu ve nelerin ona bağımlı olduğu | "Orders.cs dosyasını kim kullanıyor?" |
| [`get_cross_project_map`](#get_cross_project_map) | Projeler arasındaki ilişkiler | "Mobil uygulama ile API nasıl bağlantı kuruyor?" |
| [`get_token_usage_summary`](#get_token_usage_summary) | Dizinin döndürdüğü token'lar ve bir istemcinin dizin olmadan okuyacağı token'lar, gün ve kanal başına | "Dizin bu ay kaç token tasarruf sağladı?" |
| [`get_build_state`](#get_build_state) | Bu sunucunun resmî, geliştirme veya değiştirilmiş bir derleme olup olmadığı | "Bu resmî bir derleme mi?" |
| [`list_ui_contributions`](#list_ui_contributions) | Eklentilerin arayüze eklediği sayfalar, bölümler, kartlar ve ayarlar | "Hangi sayfaları insights eklentisi ekliyor?" |
| [`list_plugin_data`](#list_plugin_data) | Eklentilerin veri depolarında sakladıkları, eklenti başına veya kayıt kayıt | "Her eklenti ne kadar veri sakladı?" |
| [`export_plugin_data`](#export_plugin_data) | Bir eklentinin saklanan kayıtları, değerleriyle birlikte | "İnceleme eklentisinin bu proje için sakladıklarını dışa aktarın." |

## İstem ve kaynaklar {#prompt-and-resources}

Sunucu, araçların yanı sıra bir **istem** ve atıf yaptığı bölümler için **kaynaklar** sunar. Her ikisi de stdio sunucusunda ve `/mcp`
üzerinde her zaman açıktır; bunlar için bir ayar yoktur. İstemcilerin bunları nasıl gösterdiği için
[Kodlama asistanlarında tıklanabilir kaynaklar](./clickable-citations.md) sayfasına bakın.

- **`cite_sources` istemi** ("Answer with numbered, clickable sources.", bağımsız değişken yok). `prompts/list` bunu listeler ve `prompts/get`,
  ajandan sağlanan tıklanabilir `file:line` Markdown bağlantılarıyla, kanıt sırasına göre numaralandırılmış kaynaklara atıf yapmasını isteyen
  tek bir mesaj döndürür; varsa yerel dosya, ardından dizinlenmiş kontrol paneli tercih edilir. Aynı cümle
  [sunucu talimatlarının](./index.md#what-the-server-tells-the-agent) bir parçasıdır.
- **Kaynak şablonu** `contextindex://project/{projectId}/file/{+path}` (ad `Indexed file`, `text/plain`); `resources/templates/list`
  tarafından listelenir. `resources/read` böyle bir URI'yi isteğe bağlı bir satır parçasıyla (`#L12` veya `#L12-L40`) kabul eder ve bu
  satırların dizinlenmiş metnini döndürür (en fazla yaklaşık 4 MB; aksi hâlde <span class="ci-msg">This indexed passage is too large. Request a smaller line
  range.</span>). Bilinmeyen, okunamayan veya değişmiş bölümler <span class="ci-msg">Indexed file not found.</span> protokol hatasıyla yanıtlanır.
  Çağıranın proje izinleri araçlarda olduğu gibi uygulanır. Sabit bir kaynak listesi yoktur: URI'ler atıflardan gelir.
- **Araç sonuçlarındaki atıflar.** Bkz. [Sonuçların döndürülme biçimi](#result-format).

## Sonuçların döndürülme biçimi {#result-format}

- Her çağrı, bir JSON belgesi içeren **tek bir metin içerik bloğu** döndürür (adlar camelCase biçimindedir, enum değerleri küçük harflidir).
  Değeri `null` olan alanlar dahil edilmez. `get_impact_diagram` bir istisnadır: metni doğrudan Mermaid kaynak kodudur.
- Kanıt döndüren araçlar (`search_knowledge`, `get_document`, `get_json_value`, `get_document_hierarchy`, `get_table_details`,
  `find_entities`, `get_entity_relationships`, `trace_dependencies`, `analyze_impact`, `get_impact_diagram`, `get_project_structure`,
  `get_architecture_map`, `get_file_dependencies`, `get_cross_project_map`) JSON belgesine numaralandırılmış bir `citations` dizisi ekler ve
  aynı belgeyi `structuredContent` olarak da döndürür (`get_impact_diagram` için: `mermaid` ve `citations`). Her atıf `id`,
  `projectId`, `source`, `path`, `startLine`, `endLine`, `citation`, bölümün `resourceUri` değerini ve mevcut olduğunda `dashboardUrl`,
  `localUri` (istemcinin çalışma klasörleri arasında eşleşen bir çalışma kopyası), `freshness`, `excerpt` ile hazır bir Markdown bağlantısı
  (`markdown`) içerir. İlk 20 atıf, metnin ardından `resource_link` blokları olarak da gelir. Hangi bağlantıların görüneceği, kullanıcının
  profilde yaptığı seçime (yerel dosya, kontrol paneli veya ikisi) bağlıdır; bkz. [Tıklanabilir kaynaklar](./clickable-citations.md). Diğer araçlar
  yalnızca JSON metnini döndürür. `outputSchema` yoktur.
- Her konum; projeyi, kaynak klasörü (`source`), bu klasöre göre göreli yolu ve 1 tabanlı satır numaralarını içerir. Arama sonuçları
  ayrıca hazır bir `citation` (`project/source/path:start-end`) içerir.
- Sonuçlar yalnızca çağrıyı yapanın okuyabildiği projeleri içerir (yerel stdio sunucusu için etkinleştirilmiş tüm projeler).

## Ortak kavramlar {#common-concepts}

### Varlık anahtarları ve adları {#entity-keys}

Graf araçları bir `entity` (veya `table`) alır: diğer araçların döndürdüğü bir **anahtar** ya da bir **ad**.

| Girdi | Örnek | Çözümleme |
|---|---|---|
| Anahtar | `table:sales.orders`, `type:shop.backend.order`, `endpoint:get /api/orders/{id}`, `feature:order management`, `module:billing` | Tam anahtar eşleşmesi. SQL anahtarları normalleştirilir (`table:dbo.Orders` → `table:dbo.orders`). Anahtarlar boşluk içerebilir. |
| Ad | `Orders`, `OrderService` | Büyük/küçük harfe duyarsız ad eşleşmesi. Eşleşme bulunamazsa ad; tablo, görünüm, tür ve özellik anahtarı olarak denenir. |
| Tam nitelikli ad | `dbo.Orders`, `sales.Orders` | Son bölüm üzerinden eşleştirilir, ardından tam nitelikli adın son kısmıyla karşılaştırılır. |

Belgeler ve bölümler ada göre çözümlenmez. Bir ad birden fazla varlıkla eşleştiğinde ve hiçbiri açıkça daha güçlü bir tanım olmadığında,
çağrı adayları belirterek başarısız olur, örneğin:
<span class="ci-msg">'Orders' matches 2 entities. Use one of the keys. Candidates: table:archive.orders (table, schema.sql:3), table:sales.orders (table, schema.sql:9)</span>
(en fazla 25 aday). Anahtarlardan biriyle tekrar çağrı yapın veya `projectIds` kapsamını daraltın. Bir varlık anahtarı veya adı 1 ile 512 karakter arasında olmalıdır.

### Kesinlik {#certainty}

| Değer | Anlamı |
|---|---|
| `verified` | Bir ayrıştırıcı veya derleyici tarafından kanıtlanmış (DDL kısıtı, çözümlenmiş Roslyn sembolü, derleme bildirimi) |
| `documented` | Belgelerde açıkça belirtilmiş (yapılandırılmış tablolar, diyagramlar, ön bilgiler, belgelenmiş DDL, bağlantılar) |
| `inferred` | Sezgisel çıkarım (ad eşleşmesi, metinde anılma, adlandırma kuralı): yalnızca olası bir ilişki |
| `unknown` | Hedef veya nitelik belirlenmemiş: çözümlenmemiş ya da belirsiz başvurular |

Graf araçları varsayılan olarak **doğrulanmış ve belgelenmiş** olguları kullanır. `includeInferred=true`, çıkarımsal olanları ekler;
`minimumCertainty` (`verified`, `documented` veya `inferred`), kabul edilen en düşük kesinlik düzeyini açıkça belirler ve `includeInferred` ayarını **geçersiz kılar**.
`minimumCertainty=verified`, yalnızca koddan veya DDL'den kanıtlanmış olguları tutar; hariç tutulan olgular eksiksizlik notlarında sayılır. Her
graf sonucu, kullandığı kesinlik düzeylerini `includedCertainty` alanında belirtir (örneğin `verified,documented`).

İlişkiler ayrıca bir `resolution` değeri içerir: `exact`, `name` (yalnızca ada göre çözümlenmiş), `ambiguous`, `unresolved`, `external` veya `pending`.

### Kanıt filtreleri {#common-filters}

Çoğu araç aynı üç filtreyi kabul eder. Bunlar bir olgunun **kanıt belgelerine** uygulanır: varlıklar ve ilişkiler,
bulundukları her belge için bir kez saklanır ve kanıt belgelerinden en az biri filtreyi geçtiğinde olgu hesaba katılır. Dolayısıyla
commit edilmiş bir dosyada ve commit edilmemiş bir kopyada bulunan bir ilişki, commit edilmiş dosya üzerinden `committedOnly` filtresini geçer ve yalnızca bu kanıt
döndürülür.

| Bağımsız değişken | Tür | Varsayılan | Etkisi |
|---|---|---|---|
| `branch` | string | – | Yalnızca bu Git dalından dizinlenen belgelerden kanıt içeren olgular. |
| `approvedOnly` | boolean | `false` | Yalnızca onaylı (merkezi) kaynak klasörlerden kanıt içeren olgular; yerel çalışma kopyaları hariç tutulur. |
| `committedOnly` | boolean | `false` | Yalnızca commit edilmiş içerikten kanıt içeren olgular; commit edilmemiş yerel değişiklikler hariç tutulur. |

Her kanıt konumu (`evidence`, `location`, `primaryLocation`); `scope` (`local` veya `approved`), `branch`, `commit` ve
`uncommitted` alanlarını içerir. Kanıtı **yalnızca** commit edilmemiş içerikten gelen sonuçlar `uncommittedOnly: true`, yalnızca yerel kanıt içeren sonuçlar
`localOnly: true` ve yalnızca bu tür ilişkiler üzerinden ulaşılan etki öğeleri `pathUncommitted: true` olarak etiketlenir. Filtre kullanılmadığında yerel ve
commit edilmemiş olgular dahil edilir ve etiketlenir; böylece geliştirici çalışma kopyasının etkisini görür. Gözden geçirilmiş
bilgiye dayanması gereken ajanlar `approvedOnly=true` ve/veya `committedOnly=true` gönderir.

### Ortak sonuç nesneleri {#shared-objects}

**Konum** (`primaryLocation`, `location`, `evidence`): `documentId`, `projectId`, `source`, `path`, `startLine`, `endLine`,
`certainty`, `scope`, `branch`, `commit`, `uncommitted`.

**Varlık özeti** (`find_entities`, `get_entity_relationships`, `get_table_details` içinde): `key`, `kind`, `name`, `qualifiedName`,
`projects`, `primaryLocation`, `definitions` (tanım sayısı), `certainty` (en güçlü düzey), `uncommittedOnly`, `localOnly`.

**Tanım**: `location`, `signature`, `description`, `properties` (örneğin `{"schema": "sales"}`), `origin`.

**İlişki** (`get_entity_relationships`, `get_table_details` içinde): `kind` (örneğin `foreign_key`, `calls`, `reads`, `writes`,
`maps_to`, `on_table`), `direction` (`outgoing` veya `incoming`), `otherKey`, `otherName`, `otherKind`, `certainty`, `resolution`,
`evidence`, `description`, `crossProject`, `uncommittedOnly`, `localOnly`.

**Graf düğümü** (`trace_dependencies`, `analyze_impact` içinde): `key`, `kind`, `name`, `projects`, `distance` (başlangıçtan itibaren adım sayısı),
`resolved`, `location`, `uncommittedOnly`, `localOnly`.

**Graf kenarı**: `from`, `to`, `kind`, `certainty`, `resolution`, `evidence`, `crossProject`, `uncommittedOnly`, `localOnly`.

**Eksiksizlik** (graf araçları): `truncated`, `unresolvedReferences`, `ambiguousReferences`, `excludedInferredEdges`, `cyclesDetected`,
`notes` (<span class="ci-msg">The node limit was reached; the result is truncated.</span> gibi anlaşılır açıklamalar) ve
`isComplete` (hiçbir şey kırpılmadığında, çözümlenmemiş veya belirsiz kalmadığında true).

**Gezgin grafı** (`get_architecture_map`, `get_file_dependencies`, `get_cross_project_map`):

| Alan | İçerik |
|---|---|
| `view` | `architecture`, `files` veya `cross-project` |
| `nodes[]` | `id` (görünüm içinde sabittir, örneğin `m:shop/backend`; `expand` içinde gönderin), `kind`, `category`, `label`, `key`, `projectId`, `parent`, `isGroup`, `collapsed`, `memberCount`, `counts` (türe göre üyeler), `summary`, `role`, `roleCertainty`, `certainty`, `location`, `resolved`, `focus`, `distance`, `expandable`, `storage`, `status`, `uncommittedOnly`, `localOnly`, `properties` |
| `edges[]` | `id`, `source`, `target`, `kind`, `certainty`, `verified`, `inferredOnly`, `resolution`, `count` (kenarda birleştirilen ilişkiler), `aggregated`, `crossProject`, `crossBoundary` (modüller veya projeler arasında), `inCycle`, `declared`, `uncommittedOnly`, `localOnly`, `evidence[]` (`location`, `fromKey`, `toKey`, `fromName`, `toName`, `kind`, `certainty`, `resolution`, `origin`, `description`) |
| `focusId` | Odaklanılan dosyanın veya projenin düğümü |
| `cycles` | Bir döngü oluşturan düğüm kimliklerinin listeleri |
| `completeness` | `truncated`, `nodeLimit`, `edgeLimit`, `omittedNodes`, `omittedEdges`, `filteredNodes`, `depthLimitReached`, `scanLimitReached`, `unresolvedReferences`, `excludedInferred`, `cyclesDetected`, `notes`, `isComplete` |
| `includedCertainty` | Kullanılan kesinlik düzeyleri |
| `projects`, `failedProjects`, `partial` | Dahil edilen projeler (`id`, `name`, `storage`, `status`: `searched` veya `failed`), veritabanında hata oluşan projeler ve sonucun kısmi olup olmadığı |
| `nodeKinds`, `relationKinds`, `branches` | Mevcut türler ve dallar (filtreleme için) |
| `elapsedMs`, `generation` | Süre ve sonucun oluşturulduğu dizin nesli |

### Sınırlar {#limits}

| Sınır | Varsayılan | En fazla | Ayar |
|---|---|---|---|
| Sayfa başına arama sonucu | 10 | 50 | `SearchDefaultPageSize`, `SearchMaxPageSize` |
| Sayfalanabilen arama sonuçları | – | ilk 1000 | – |
| Sayfa başına `find_entities` sonucu | 25 | 100 | – |
| Graf derinliği (`trace_dependencies`, `analyze_impact`, `get_impact_diagram`) | 3 | 8 | `GraphDefaultDepth`, `GraphMaxDepth` |
| Graf düğümleri (`trace_dependencies`, `analyze_impact`) | 100 | 1000 | `GraphDefaultNodeLimit`, `GraphMaxNodeLimit` |
| Gezgin düğümleri (`get_architecture_map`, `get_file_dependencies`, `get_cross_project_map`) | 150 | 1000 (`GraphMaxNodeLimit`) | kenarlar: düğüm başına dört |
| Yön başına `get_entity_relationships` sonucu | 50 | 500 | – |
| Çağrı başına `get_document` satırı | 400 | 2000 | – |
| `get_document_hierarchy` düğümleri / derinliği | 300 / 6 | 5000 / 20 | – |
| `get_project_structure` alt projeleri ve klasörleri | 200 | 1000 | – |

Üst sınırın üzerindeki değerler bu sınıra düşürülür (hata verilmez); 1'in altındaki değerler 1'e yükseltilir. Bu ayarlar,
yöneticilerin sistem ayarlarıdır (bkz. [Ayarlar](../administration/settings.mdx)).

## search_documentation {#search_documentation}

> Search ContextIndex's own documentation (the version of this server): how ContextIndex and its dashboard work, their
> pages, settings and features, installation, MCP, API and CLI. Use it first for every question about ContextIndex
> itself and give the page url with the answer; when no result covers the question, say that the documentation does not
> cover it instead of guessing. It never searches the user's projects (use search_knowledge for those).

| Bağımsız değişken | Tür | Varsayılan | Kurallar |
|---|---|---|---|
| `query` | string | **zorunlu** | Aranacak sözcükler. Ürün adı ve soru sözcükleri dikkate alınmaz. |
| `language` | string | `en` | `en`, `de`, `fr`, `es`, `it`, `pt`, `tr`, `el` veya `ar`. Bilinmeyen kod İngilizce sayılır; bir dilde eşleşme yoksa İngilizce sayfalarla yanıt verilir. |
| `limit` | integer | `5` | 1–10 aralığına sınırlanır. |

**Sonuç.** `query`, `results[]` (`title`, `url`, `text`) ve hiçbir şey eşleşmediğinde `note`. Sayfalar, sunucunun kendi sürümünün dokümantasyonudur ve sunucuyla birlikte gelir: hiçbir proje okunmaz, model veya ağ gerekmez. `url` dokümantasyon sitesini gösterir (`ContextIndex:Documentation:BaseUrl`) ve dokümantasyon bağlantıları kapalıysa boştur.

## search_knowledge {#search_knowledge}

> Search indexed documentation and source code (hybrid keyword + semantic by default) in one, several or all accessible projects, even
> when they use different databases. Every result names its originating project (projectId, projectName), source, path, exact line
> numbers and a citation; failedProjects lists projects whose database could not be searched (partial result); reranking (present when a
> search reranker is configured) tells whether it re-ordered the leading results (status applied, fallback or skipped; reranked results
> carry reranked and rerankScore). Use get_document for full text. Queries may be in any language supported by the embedding model (e.g.
> English, German, French, Italian).

| Bağımsız değişken | Tür | Varsayılan | Kurallar |
|---|---|---|---|
| `query` | string | **zorunlu** | 1 ile 1000 karakter arasında (başındaki ve sonundaki boşluklar temizlenir). |
| `projectIds` | string[] | okunabilen tüm projeler | Bilinmeyen, devre dışı veya okunamayan kimlikler çağrının başarısız olmasına neden olur. |
| `mode` | string | `hybrid` | `hybrid`, `keyword` veya `semantic`. |
| `page` | integer | `1` | 1 tabanlı. |
| `pageSize` | integer | `10` | 1–50 aralığıyla sınırlandırılır (yapılandırılmış üst sınır). |
| `documentKinds` | string[] | – | `markdown`, `text`, `html`, `csharp`, `sql`, `typescript`, `yaml` gibi belge türleri veya bir grup: `documentation` (ayrıca `docs`: Markdown, metin, HTML, SVG, Mermaid), `code` (SQL dışındaki tüm programlama dilleri), `schema` (`sql`), `configuration` (ayrıca `config`). Büyük/küçük harfe duyarsız. Tür klasörden değil dosyadan gelir: kod olarak dizinlenen bir klasördeki Markdown dosyası `markdown` türündedir ve `documentation` grubuna aittir. |
| `branch` | string | – | Yalnızca bu Git dalından dizinlenen belgeler. |
| `pathPrefix` | string | – | Yalnızca bu önekle başlayan yollar (`docs/` veya `source/docs/`; ters eğik çizgiler kabul edilir). |
| `includeLinkedProjects` | boolean | `false` | Seçili projelerden bağlantı verilen projelerde de arama yapın. |
| `approvedOnly` | boolean | `false` | Yalnızca onaylı (merkezi) kaynaklar. |
| `committedOnly` | boolean | `false` | Commit edilmemiş yerel değişiklikler içeren belgeleri hariç tutun. |
| `collapseDuplicates` | boolean | `false` | Birden fazla projede bulunan aynı bölümleri tek bir sonuçta birleştirin; diğer konumlar `alsoFoundIn` içinde listelenir. |

**Sonuç.** `query`, `modeRequested`, `modeUsed`, `page`, `pageSize`, `totalResults`, `hasMore`, `projectsSearched`, `results[]`,
`relatedEntities[]`, `warnings[]`, `elapsedMs`, `projects[]` (`id`, `name`, `storage`, `status`: `searched` veya `failed`, `error`),
`failedProjects[]` (`projectId`, `reason`), `partial` ve yalnızca projeler için bir arama yeniden sıralayıcısı seçiliyken `reranking`
(`status`: `applied`, `fallback` veya `skipped`; `reranker`, `name`, `candidates`, `durationMs`, `reason`; bkz.
[Yeniden sıralama](../user-guide/search#reranking)).

Her sonuç: `documentId`, `chunkId`, `projectId`, `projectName`, `storage` (`sqlite`, `postgresql`, `shared-sqlite` veya
`shared-postgresql`), `source`, `path`, `title`, `kind`, `headingPath`, `startLine`, `endLine`, `excerpt` (en fazla 8 satır),
`excerptStartLine`, `excerptEndLine`, `score`, `matchedBy` (`keyword`, `semantic` veya ikisi için `hybrid`), `branch`, `commit`,
`uncommitted`, `scope`, `otherMatchesInDocument`, `citation`, `alsoFoundIn[]` (`projectId`, `source`, `path`, `startLine`,
`documentId`) ve bir yeniden sıralayıcı onu yeniden sıraladıktan sonra `reranked` (`true`) ile `rerankScore` (yeniden sıralayıcının puanı;
`score` birleştirilmiş alaka değeri olarak kalır). `relatedEntities[]`: `key`, `kind`, `name`, `projectId`, `documentId`, `location` (`path:line`), `relations`.

```json
{
  "query": "order status", "modeRequested": "keyword", "modeUsed": "keyword",
  "page": 1, "pageSize": 2, "totalResults": 4, "hasMore": true, "projectsSearched": ["shop"],
  "results": [{
    "documentId": 1099511627778, "chunkId": 1099511627789, "projectId": "shop", "projectName": "Shop system",
    "storage": "sqlite", "source": "database", "path": "schema.sql", "kind": "sql",
    "headingPath": "CREATE PROCEDURE sales.usp_CloseOrder", "startLine": 45, "endLine": 50,
    "excerpt": "BEGIN\n    UPDATE sales.Orders SET Status = 'Closed' WHERE Id = @OrderId;\n…",
    "excerptStartLine": 47, "excerptEndLine": 50, "matchedBy": "keyword", "scope": "local",
    "citation": "shop/database/schema.sql:45-50", "alsoFoundIn": []
  }]
}
```

Hibrit aramada seçili projeler için vektör bulunmadığında `modeUsed`, `modeRequested` değerinden farklı olur: arama yalnızca anahtar kelimelerle çalışır ve
`warnings` içinde <span class="ci-msg">Semantic search is unavailable for the selected projects; results are keyword-only.</span> mesajı yer alır. Diğer
uyarılar; embedding modeli olmayan projeleri, kullanılamayan bir modeli veya veritabanında hata oluşan projeleri belirtir (bu projelerin sonuçları eksiktir
ve `partial` değeri true olur). Okunabilen proje yoksa sonuç boştur ve <span class="ci-msg">No readable projects match
the request.</span> uyarısını içerir.

## get_document {#get_document}

> Read an indexed document (by documentId, or projectId + path) with line-range paging. Content is returned exactly as indexed with its
> 1-based start line. For an attachment (PDF, Word, PowerPoint, Excel file or image) content is its extracted text (parts start with lines
> such as 'Page 3', 'Slide 4 › Title', 'Sheet Revenue'); attachment describes the file (format, size, pages or slides, image dimensions) and
> downloadLink is a short-lived link to the original file (no raw bytes are returned; the link is audited and expires after a few minutes).

| Bağımsız değişken | Tür | Varsayılan | Kurallar |
|---|---|---|---|
| `documentId` | integer | – | Bir arama sonucundan alınır. Ya bu değer ya da `path` ile birlikte `projectId` gereklidir. |
| `projectId` | string | – | `path` ile birlikte. |
| `path` | string | – | Kaynak klasöre göre göreli yol; isteğe bağlı olarak başına kaynak adı eklenebilir (`docs/orders.md`). |
| `startLine` | integer | `1` | İlk satır (1 tabanlı). |
| `endLine` | integer | – | Son satır. |
| `maxLines` | integer | `400` | 1–2000 aralığıyla sınırlandırılır. |
| `includeOutline` | boolean | `false` | Başlık ana hatlarını ekleyin. |

**Sonuç.** `document` (`documentId`, `projectId`, `source`, `path`, `title`, `kind`, `numbering`, `language`, `lineCount`, `sizeBytes`,
`branch`, `commit`, `uncommitted`, `scope`, `indexedAt`, `modifiedAt`, `analysisStatus`), `startLine`, `endLine`, `totalLines`,
`truncated`, `nextStartLine` (kırpıldığında: sonraki istekte istenecek satır), `content` ve istek üzerine `outline[]` (`numbering`, `title`,
`level`, `startLine`, `endLine`). Ekler için ayrıca `attachment` (`documentId`, `format`, `type`, `mediaType`, `sizeBytes`, `title`,
`parts`, `partKind`, `width`, `height`, `previewable`, `downloadUrl`, `previewUrl`) ve `downloadLink` (`url`, `absoluteUrl`, `expiresAt`,
`fileName`, `mediaType`, `sizeBytes`): bkz. [Ekler](../user-guide/attachments.md#download-links). Oluşturulan her bağlantı denetim kaydına
alınır (`attachment.download-link-issued`). Arama sonuçları (`search_knowledge`), eklerin pasajları için `attachment`, bir Markdown veya
HTML pasajının gösterdiği ya da bağlantı verdiği görseller ve dosyalar için `attachments[]` taşır.

Hatalar: <span class="ci-msg">Specify a documentId, or a projectId together with a path (source/relative/path.md).</span> ·
<span class="ci-msg" data-key="DocumentNotFound">Belge bulunamadı veya belgeye erişiminiz yok.</span>

## get_json_value {#get_json_value}

> Read one value of an indexed JSON document by JSON Pointer (RFC 6901, e.g. /cases/12/result) without reading the whole file: its JSON
> text as indexed (truncated at maxCharacters), type, line range, size, value hash and the pointers of its first members or elements to
> drill down. Search results of JSON files carry the pointer of each chunk as their heading path; JSON value entities (kind json_value)
> carry it as their qualified name.

| Bağımsız değişken | Tür | Varsayılan | Kurallar |
|---|---|---|---|
| `pointer` | string | `""` | `/cases/12/result`; bir anahtarda `~1` eğik çizgi, `~0` yaklaşık işaretidir; boş: belgenin tamamı. |
| `documentId` | integer | – | Bir arama sonucundan alınır. Ya bu değer ya da `path` ile birlikte `projectId` gereklidir. |
| `projectId` | string | – | `path` ile birlikte. |
| `path` | string | – | Kaynak klasöre göre göreli yol; isteğe bağlı olarak başına kaynak adı eklenebilir (`docs/evidence.json`). |
| `maxCharacters` | integer | `20000` | 100–200000 aralığıyla sınırlandırılır. |
| `maxChildren` | integer | `50` | 0–500 aralığıyla sınırlandırılır. |

**Sonuç.** `document` (`get_document` ile aynı) ve `value`: `pointer`, `found`, `kind` (`object`, `array`, `string`, `number`,
`boolean`, `null`), `startLine`, `endLine`, `json`, `truncated`, `sizeBytes`, `childCount`, `children[]` (işaretçiler), `childrenTruncated`,
`hash` (16 onaltılık basamak; varlığın `valueHash` değeriyle aynı) ve hiçbir şey bulunamadığında `error` (işaretçi yok ya da JSON ondan önce
geçersiz). Değer dizinden akış olarak okunur: 45 MB'lık bir JSON dosyası asla tek seferde yüklenmez. Salt okunur.

Hatalar: <span class="ci-msg">A JSON Pointer is empty or starts with '/', e.g. /cases/12/result.</span> ·
<span class="ci-msg" data-key="DocumentNotFound">Belge bulunamadı veya belgeye erişiminiz yok.</span>

## get_document_hierarchy {#get_document_hierarchy}

> Documentation hierarchy derived from numbered headings (e.g. 1.2.3) and document structure, with missing/ambiguous parent detection.
> Not a code dependency graph.

| Bağımsız değişken | Tür | Varsayılan | Kurallar |
|---|---|---|---|
| `projectId` | string | **zorunlu** | |
| `documentId` | integer | – | Yalnızca tek bir belge (bu durumda numaralandırılmamış başlıklar da dahil edilir). |
| `numberingPrefix` | string | – | Yalnızca bu numaralandırmanın alt ağacı, örneğin `1.2`. |
| `includeUnnumbered` | boolean | `false` | Numaralandırılmamış başlıkları dahil edin. |
| `maxDepth` | integer | `6` | 1–20 aralığıyla sınırlandırılır. |
| `maxNodes` | integer | `300` | 1–5000 aralığıyla sınırlandırılır. |

**Sonuç.** `projectId`, `roots[]`, `issues[]`, `totalSections`, `returnedNodes`, `truncated` ve `note` alanında <span class="ci-msg">Documentation
hierarchy derived from heading numbering and document structure. It is not a code dependency graph.</span> mesajı. Her düğüm: `sectionId`,
`documentId`, `path`, `numbering`, `title`, `level`, `startLine`, `endLine`, `parentResolution` (`structural` = aynı belge,
`same-directory`, `source` = aynı kaynak klasör, `none` = kök veya eksik üst öğe), `issues` ve `children[]`. Her sorun: `type` (örneğin
`missing-parent`), `sectionId`, `path`, `numbering`, `message` (<span class="ci-msg">No section numbered 1 exists for
1.1.</span>, <span class="ci-msg">Parent 1.2 of 1.2.3 is ambiguous (2 candidates).</span>), `candidates`.

## get_table_details {#get_table_details}

> Consolidated database table/view details: columns, primary/foreign keys, indexes, triggers, code and SQL that read or write it, and
> documentation — each with source provenance (scope, branch, commit, uncommitted) and certainty.

| Bağımsız değişken | Tür | Varsayılan | Kurallar |
|---|---|---|---|
| `table` | string | **zorunlu** | Ad veya anahtar: `Orders`, `dbo.Orders`, `table:dbo.orders`. |
| `projectIds` | string[] | okunabilen tüm projeler | |
| `includeInferred` | boolean | `false` | Metinde anılma gibi olası kullanımları dahil edin. |
| `minimumCertainty` | string | – | Bkz. [Kesinlik](#certainty). |
| `branch`, `approvedOnly`, `committedOnly` | | | Bkz. [Kanıt filtreleri](#common-filters). |

**Sonuç.** `table` (varlık özeti), `definitions[]`, `columns[]` (`name`, `dataType`, `nullable`, `primaryKey`, `foreignKey`,
`references` – başvurulan sütunun anahtarı, `description`, `sources`, örneğin `database/schema.sql:10 (verified, uncommitted)`),
`foreignKeys[]`, `referencedBy[]`, `indexes[]`, `triggers[]`, `usedBy[]` (tabloyu okuyan veya tabloya yazan kod ve SQL), `documentation[]`
(tümü ilişki olarak) ve `notes[]` (örneğin çıkarımla belirlenen kullanımların hariç tutulduğu bilgisi).

## find_entities {#find_entities}

> Find technical entities (tables, columns, triggers, procedures, classes, methods, endpoints, features, services, ...) by name.
> Locations carry scope (local/approved), branch, commit and uncommitted; entities defined only in uncommitted files are labelled
> uncommittedOnly.

| Bağımsız değişken | Tür | Varsayılan | Kurallar |
|---|---|---|---|
| `name` | string | **zorunlu** | Bir ad veya adın bir kısmı (büyük/küçük harfe duyarsız). Yalın bir ad (`Dictionary`, `TryInsert`) varlık adlarıyla eşleşir; `.`, `:` veya `/` içeren nitelikli bir ad (`Collections.Generic.Dictionary`, `sales.orders`, `table:sales.orders`) varlık anahtarlarıyla da eşleşir, örneğin eşleşen bir türün üyeleriyle. |
| `kinds` | string[] | tümü | Örneğin `table`, `view`, `trigger`, `procedure`, `class`, `interface`, `method`, `endpoint`, `feature`, `service`. |
| `projectIds` | string[] | okunabilen tüm projeler | |
| `exact` | boolean | `false` | Tam, büyük/küçük harfe duyarsız ad eşleşmesi. |
| `page` | integer | `1` | |
| `pageSize` | integer | `25` | 1–100 aralığıyla sınırlandırılır. |
| `branch`, `approvedOnly`, `committedOnly` | | | Bkz. [Kanıt filtreleri](#common-filters). |

**Sonuç.** `page`, `pageSize`, `hasMore` ve `entities[]` (varlık özetleri). Eşleşme bulunmadığında hata yerine boş bir liste döndürülür. Sıralama:

1. Adın nasıl eşleştiği: önce aynı ad, sonra onunla başlayan adlar, sonra onu içeren adlar (ardından, nitelikli adlarda, yalnızca
   anahtarda eşleşenler).
2. Adlandırılmış öğelerin tanımları (uygulamalar, hizmetler, modüller, uç noktalar, türler, tablolar, görünümler, yordamlar) üyelerden
   (metotlar, oluşturucular, özellikler, alanlar, sütunlar) önce gelir; belgeler ve bölümler en sondadır.
3. Tam yazım (`Span`, `span` adlı bir alandan önce gelir).
4. Tanımın yeri, yola göre: gerçekleştirim; üretilmiş koddan (`*.g.cs`, `*.Designer.cs`, `*.pb.go`, `generated/`), başvuru derlemesi
   kaynaklarından (bir `ref/` klasörü), örneklerden (`samples/`, `examples/`, `benchmarks/`) ve testlerden önce gelir.
5. Görünürlük (public, internal ve private'tan önce), kesinlik, daha kısa ad, ardından tür ve ad.

Birden çok dosyada tanımlanan bir varlık (bir başvuru derlemesi kaynağında bildirilip `src/` içinde gerçekleştirilen bir tür, kısmi bir
sınıf) tek bir giriştir; `primaryLocation` değeri en güçlü tanımdır ve eşit kesinlikteki tanımlar arasında gerçekleştirimdir.

## get_entity_relationships {#get_entity_relationships}

> An entity's definitions and its direct incoming/outgoing relationships with certainty (verified, documented, inferred, unknown) and
> evidence locations (scope, branch, commit, uncommitted). Verified and documented only unless includeInferred or
> minimumCertainty=inferred is set.

| Bağımsız değişken | Tür | Varsayılan | Kurallar |
|---|---|---|---|
| `entity` | string | **zorunlu** | Anahtar veya ad; bkz. [Varlık anahtarları](#entity-keys). |
| `projectIds` | string[] | okunabilen tüm projeler | |
| `includeInferred` | boolean | `false` | Etkinleştirildiğinde çözümlenmemiş başvurular da listelenir. |
| `limit` | integer | `50` | Her yön için ilişki sayısı; 1–500 aralığıyla sınırlandırılır. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Yukarıya bakın. |

**Sonuç.** `entity` (özet), `definitions[]`, `outgoing[]`, `incoming[]` (ilişkiler), `children[]` (bir tablonun
sütunları gibi içerilen varlıklar), `truncated` (ilişki sayısı `limit` değerinden fazla) ve `notes[]`.

## trace_dependencies {#trace_dependencies}

> Multi-level dependency traversal from an entity: downstream (what it depends on), upstream (what depends on it) or both. Bounded,
> deterministic, with cycle detection and completeness notes. Edges backed only by uncommitted local changes are labelled
> uncommittedOnly.

| Bağımsız değişken | Tür | Varsayılan | Kurallar |
|---|---|---|---|
| `entity` | string | **zorunlu** | Anahtar veya ad. |
| `direction` | string | `downstream` | `downstream` (ayrıca `outgoing`), `upstream` (ayrıca `incoming`, `reverse`) veya `both`. |
| `depth` | integer | `3` | 1–8 aralığıyla sınırlandırılır. |
| `relationKinds` | string[] | tümü | Örneğin `calls`, `reads`, `writes`, `foreign_key`, `references`, `depends_on`. |
| `includeInferred` | boolean | `false` | |
| `includeUnresolved` | boolean | `false` | Çözümlenmemiş başvuruları düğüm olarak ekleyin. |
| `maxNodes` | integer | `100` | 1–1000 aralığıyla sınırlandırılır. |
| `projectIds`, `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Yukarıya bakın. |

**Sonuç.** `root` (düğüm), `direction`, `depth` (uygulanan değer), `nodes[]`, `edges[]`, `cycles[]` (anahtar listeleri), `unresolvedEdges[]`
(en fazla 100), `completeness` ve `includedCertainty`. `module:<name>` üzerinde `trace_dependencies` çağrısı, alt projeler arasındaki `depends_on` ilişkilerini izler.

## analyze_impact {#analyze_impact}

> Which applications, services, classes, endpoints, tables, triggers, procedures, features and documents may be affected by changing an
> entity. Grouped by kind with dependency paths, weakest-link certainty, evidence and an explicit completeness assessment. Inferred
> relationships only on request; items reached only through uncommitted local changes are labelled pathUncommitted.

| Bağımsız değişken | Tür | Varsayılan | Kurallar |
|---|---|---|---|
| `entity` | string | **zorunlu** | Anahtar veya ad; örneğin `table:dbo.orders` veya `Orders`. |
| `projectIds` | string[] | okunabilen tüm projeler | |
| `depth` | integer | `3` | 1–8 aralığıyla sınırlandırılır. |
| `includeInferred` | boolean | `false` | |
| `maxNodes` | integer | `100` | Etkilenen varlıklar; 1–1000 aralığıyla sınırlandırılır. |
| `includeDiagram` | boolean | `false` | `mermaid` alanında ayrıca bir Mermaid diyagramı döndürün. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Yukarıya bakın. |

Bir varlıkta yapılan değişiklik onun parçalarını da değiştirir: analiz, varlıktan **ve** `includedParts` alanında listelenen
içerdiği parçalardan (bir tablonun sütunları, bir sınıfın üyeleri) başlar.

**Sonuç.** `target` (düğüm), `includedParts[]`, `affectedProjects[]`, `groups[]` (`kind`, `count`, `items[]`), `unresolvedEdges[]`,
`cycles[]`, `completeness`, `includedCertainty`, `mermaid` (istek üzerine) ve `disclaimer` <span class="ci-msg">Derived from indexed,
source-backed evidence only. Absence of a result does not prove absence of a dependency.</span> Her öğe: `entity` (düğüm), `distance`,
`pathCertainty` (yol boyunca en düşük kesinlik düzeyi), `pathUncommitted`, `explanation` (bağımlılık zincirinin sözel açıklaması) ve `path[]`
(kenarlar).

## get_impact_diagram {#get_impact_diagram}

> Mermaid flowchart of an entity's relationship graph (solid = verified/documented, dotted = inferred/unresolved).

| Bağımsız değişken | Tür | Varsayılan | Kurallar |
|---|---|---|---|
| `entity` | string | **zorunlu** | Anahtar veya ad. |
| `direction` | string | `upstream` | `upstream`, `downstream` veya `both` (varsayılan değerin farklı olduğuna dikkat edin). |
| `depth` | integer | `3` | 1–8 aralığıyla sınırlandırılır. |
| `includeInferred` | boolean | `false` | |
| `projectIds`, `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Yukarıya bakın. |

**Sonuç.** Mermaid kaynak metni (JSON değil); örneğin:

```text
flowchart LR
    n0[("table: Orders")]
    n1(["feature: Order Management"])
    n4[["procedure: usp_CloseOrder"]]
    n1 -->|"reads"| n0
    n4 -->|"writes"| n0
    classDef root fill:#1f6feb,color:#fff,stroke:#0b3d91;
```

## get_project_structure {#get_project_structure}

> The structure of a project: its sub-projects (the projects of a .NET solution, npm/pnpm/yarn workspace packages, Dart/Flutter
> packages, Go modules, Cargo crates, Maven/Gradle modules, Python packages) with type (web, worker, console, desktop, app, library,
> test), target framework, path and file counts; project-to-project dependencies (dependsOn/usedBy); entry points; test projects;
> solutions and workspaces with their members and solution folders; a compact folder tree with indexed files per kind; and the source
> folders configured in ContextIndex. […] Facts come from the indexed build manifests (.sln/.slnx, .csproj, package.json,
> pubspec.yaml, go.mod/go.work, Cargo.toml, pom.xml, settings.gradle, pyproject.toml) and are verified. Bounded and token-efficient;
> add includePackages for the external packages with versions.

| Bağımsız değişken | Tür | Varsayılan | Kurallar |
|---|---|---|---|
| `projectId` | string | okunabilir her proje (en fazla 10) | Kimlik veya ad. |
| `depth` | integer | `2` | Klasör ağacının derinliği, 0–4; `0` değeri ağacı hariç tutar. |
| `includePackages` | boolean | `false` | Her alt projenin harici paketlerini sürümleriyle birlikte listeleyin (aksi hâlde yalnızca sayılar döndürülür). |
| `maxNodes` | integer | `200` | Proje başına alt proje ve klasör düğümü sayısı, 1–1000. |

**Sonuç.** `projects[]` ve `notes[]` (örneğin <span class="ci-msg">Only the first 10 of 12 readable projects are described; pass
projectId for another one.</span>). Her proje için: `projectId`, `projectName`, `subProjectCount`, `solutions[]` (`key`, `name`, `kind`:
`solution` veya `workspace`, `ecosystem`, `manifest`, `members` – `folder/name` biçiminde çözüm üyeleri), `subProjects[]`, `dependencies[]`
(`from`, `to`, `external`), `entryPoints[]` (`name`, `type`, `certainty`: bildirimden doğrulanmış veya bir `main` fonksiyonundan ya da
`Program` sınıfından çıkarılmış, `location`), `testProjects[]`, `folderTree[]` (`path`, `depth`, `files`, `kinds`, `subProject`), `sourceFolders[]`
(`name`, `kind`, `enabled`, `gitMode`, `gitRef`, `path` – yalnızca yöneticiler için, `lastIndexedAt`), `indexedFiles`, `truncated`, `notes[]`.

Her alt proje: `key`, `name`, `ecosystem`, `type` (`web`, `worker`, `console`, `desktop`, `app`, `apphost`, `library`, `test`),
`frameworks`, `sdk`, `outputType`, `assemblyName`, `language`, `version`, `description`, `path`, `manifest`, `manifestLine`,
`certainty`, `files`, `filesByKind`, `dependsOn[]`, `usedBy[]`, `packageCount` ve `includePackages` ile birlikte `packages[]` (`name`,
`version`, `scope`).

:::tip[Yapıyla ilgili sorular]

"X'in alt projeleri var mı?", "çözümde hangi projeler var?", "modüller neler?", "Y'ye neler bağımlı?" ve "X nasıl
düzenlenmiş?" sorularını `get_project_structure` yanıtlar. `get_project_information`, **ContextIndex'te yapılandırılan
kaynak klasörleri** listeler; bunlar projenin alt projeleri değildir. `get_architecture_map`, aynı alt projeleri hizmetler,
denetleyiciler ve veri erişimiyle birlikte bir grafta `module` düğümleri olarak gösterir.

:::

## get_project_information {#get_project_information}

> Without projectId: list accessible projects with statistics. With projectId: source folders, Git branch/commit, links to other
> projects, document/entity/relationship statistics, embedding model and a short subProjects summary (names and types of the
> sub-projects found in build manifests). The configured source folders are not the project's sub-projects: for sub-projects,
> solutions, modules, dependencies between them and the folder structure call get_project_structure.

| Bağımsız değişken | Tür | Varsayılan | Kurallar |
|---|---|---|---|
| `projectId` | string | – | Olmadığında: okunabilir tüm projelerin listesi. |

**Sonuç.** Şu alanları içeren bir proje listesi veya tek bir proje: `id`, `name`, `enabled`, `indexingMode`, `folders[]` (`id`, `name`, `kind`,
`enabled`, `path` – yalnızca yöneticiler için, `gitMode`, `gitRef`, `scope`, `lastIndexedAt`, `lastIndexedBranch`, `lastIndexedCommit`),
`linkedProjects[]`, `documents`, `chunks`, `entities`, `relations`, `unresolvedRelations`, `embeddedChunks`, `documentsByKind`,
`entitiesByKind`, `relationsByCertainty`, `lastIndexedAt`, `lastRunStatus` ve `storage`. `projectId` ile ayrıca `embeddingModel` ve
`subProjects` (`count`, `name`, `type`, `ecosystem` içeren `items[]` ve `get_project_structure` çağrısına yönlendiren bir `hint`).

## get_indexing_status {#get_indexing_status}

> Indexing state (read-only): whether each project's index is up to date; the running run with an overall progress and ETA, its concurrent
> stages (scan, parse, write, corpus, link, embed, vector-index) each with counts, throughput, ETA and per-worker progress; paused runs;
> last (successful) runs; pending embeddings; unresolved relationships; recent problems; with projectId also the vector index state
> (PostgreSQL: deferred/building/ready, searches are exact until ready).

| Bağımsız değişken | Tür | Varsayılan | Kurallar |
|---|---|---|---|
| `projectId` | string | okunabilen tüm projeler | |

**Sonuç.** `projectId`, `running`, `upToDate` (çalışan, kuyrukta veya duraklatılmış bir şey yok, son çalışma bitti ve her parçanın bir
vektörü var), `progress` (süren çalışma: `phase`, `overallPercent`, `etaSeconds`, `filesProcessed`/`filesTotal`,
`embeddingsDone`/`embeddingsTotal` ve `stage`, `state`, `done`, `total`, `perSecond`, `etaSeconds`, `queueDepth`, `unit` ile
`workers[]` (`id`, `label`, `state`, `done`, `perSecond`, `current`, `device`) içeren `stages[]`), `pausedRun`, `vectorIndexes[]`
(yalnızca `projectId` verildiğinde: `modelKey`, `dimensions`, `state`, `vectors`), `lastRun`, `lastSuccessfulRun`, `queuedRuns`, `documents`, `chunks`,
`embeddedChunks`, `unresolvedRelations` ve `recentProblems[]` (`id`, `runId`, `stage`, `component`, `severity`, `message`, `attempts`,
`createdAt`) içeren `projects[]` ve `recentRuns[]` (son 10 çalışma). Bir çalışma: `id`, `projectId`, `status`, `trigger`, `fullRebuild`, `queuedAt`, `startedAt`,
`finishedAt`, `durationSeconds`, `filesDiscovered`, `filesAdded`, `filesChanged`, `filesUnchanged`, `filesDeleted`, `filesRenamed`,
`filesFailed`, `filesSkipped`, `chunksEmbedded`, `embeddingsPending`, `entitiesExtracted`, `relationsExtracted`, `summary`, `requestedBy`,
`phase`, `filesProcessed`, `embeddingsTotal`, `progressUpdatedAt` (çalışmanın çalışırken kaydettiği ilerleme) ve `timings` (milisaniye cinsinden aşama süreleri, okunan baytlar, CPU süresi ve yüzdesi, en yüksek çalışma kümesi, saniye başına dosya ve embedding sayısı).

## get_architecture_map {#get_architecture_map}

> Architecture map of one or more projects as a graph: applications, modules (top-level folders and the sub-projects from build
> manifests), services, workers, API controllers with their endpoints, entry points, data access, database objects and features, with
> the communication between them (aggregated relations with counts and evidence). Roles are labelled verified (resolved framework base
> type), documented or inferred (naming convention); crossBoundary marks communication between modules or projects. Bounded; large
> modules are collapsed (pass their ids in expand). For a compact list of sub-projects, their dependencies, entry points and tests use
> get_project_structure.

| Bağımsız değişken | Tür | Varsayılan | Kurallar |
|---|---|---|---|
| `projectIds` | string[] | okunabilen tüm projeler | |
| `expand` | string[] | – | Önceki bir sonuçtan, açılacak modüllerin veya grupların düğüm kimlikleri (örneğin `m:shop/backend`). |
| `maxNodes` | integer | `150` | 1–1000 aralığıyla sınırlandırılır. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Yukarıya bakın. |

**Sonuç.** `view: "architecture"` içeren bir [gezgin grafı](#shared-objects). Modül düğümleri `role`, `roleCertainty`
(`verified`, `documented` veya `inferred`) ve `properties.boundary` (üst düzey klasörler için `folder`) alanlarını taşır.

## get_file_dependencies {#get_file_dependencies}

> File-level dependencies of one file: the files it depends on (imports, references, calls, inheritance, mappings, documentation links),
> the database objects it reads or writes, and the files and linked projects that depend on it. Every edge aggregates entity relations
> with a count and its strongest evidence (path, lines, certainty).

| Bağımsız değişken | Tür | Varsayılan | Kurallar |
|---|---|---|---|
| `projectId` | string | **zorunlu** | |
| `path` | string | **zorunlu** | `source/path`, bir yol veya bir belge anahtarı. |
| `direction` | string | `both` | `both`, `outgoing` (ayrıca `downstream`) veya `incoming` (ayrıca `upstream`). Aksi hâlde: <span class="ci-msg" data-key="Svc_ExplorerDirectionInvalid">direction değeri both, outgoing veya incoming olmalıdır.</span> |
| `maxNodes` | integer | `150` | 1–1000 aralığıyla sınırlandırılır. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Yukarıya bakın. |

**Sonuç.** `view: "files"` ve `focusId` (dosyanın düğümü; örneğin
`f:shop/backend/Orders.cs`) içeren bir [gezgin grafı](#shared-objects). Kaynak klasörler grup düğümleri olarak görünür.

## get_cross_project_map {#get_cross_project_map}

> Cross-project map: the readable projects (each in its own database), the project links configured between them and the relations the
> linker resolved from one project into another, aggregated per project pair and kind. With focusProjectId the cross-project relations
> of that project are listed entity by entity. Entities of different projects are never merged; name-only resolutions and endpoint
> contract matches are inferred.

| Bağımsız değişken | Tür | Varsayılan | Kurallar |
|---|---|---|---|
| `projectIds` | string[] | okunabilen tüm projeler | |
| `focusProjectId` | string | – | Bu projenin projeler arası ilişkilerini varlık bazında listeleyin. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Yukarıya bakın. |

**Sonuç.** `view: "cross-project"` içeren bir [gezgin grafı](#shared-objects); proje düğümleri `storage`, `status` ve `counts`
(`documents`, `entities`, `relations`) alanlarını taşır. Yalnızca bir okunabilir proje olduğunda şu not gösterilir: <span class="ci-msg">Only one project is readable
or selected: there are no cross-project relations to show.</span>

## get_token_usage_summary {#get_token_usage_summary}

> Token usage summary (read-only): for a period, how many searches, tool calls, chat answers and API reads returned context, the tokens
> they returned, the tokens a client would have read without the index (the whole files of the hits, a conservative estimate) and the
> tokens saved, per day and per channel. Your own usage; administrators see the whole installation and may filter by project. Counts
> only: no query, passage or file name is stored.

| Bağımsız değişken | Tür | Varsayılan | Kurallar |
|---|---|---|---|
| `range` | string | `30d` | `7d`, `30d`, `90d`, `365d` veya `all` (verisi olan en eski günden beri) |
| `projectId` | string | tüm projeler | yalnızca yöneticiler |

**Sonuç.** `range`, `from`, `to` (UTC günleri), `enabled` (toplamanın açık olup olmadığı), `rawRetentionDays`, `oldestDay`, `ownOnly`,
`totals` (`calls`, `returnedTokens`, `naiveTokens`, `naiveCalls`, `naiveReturnedTokens`, `savedTokens`, `savedPercent`, `results`,
`durationMs`, `estimatedCalls`), `byDay[]` (`day`, `calls`, `returnedTokens`, `naiveTokens`, `savedTokens`), `byChannel[]` (`channel`,
`totals`), `estimationMethod` ve `estimationVersion`; yöneticiler için ayrıca `overhead` (toplamanın ölçülen maliyeti).
`returnedTokens` karakter / 4'tür (bir tahmin); yalnızca sohbet yanıtlarını sohbet modeli saymıştır. Değerlerin nasıl hesaplandığı ve
nelerin saklandığı için [Token analizi](../user-guide/token-analytics) sayfasına bakın. Bu aracın çağrıları kendileri kaydedilmez.

## get_build_state {#get_build_state}

> Read this ContextIndex host's build state (official, development or modified).

Bağımsız değişken yoktur. **Sonuç.** `official`, `development` veya `modified` metni (JSON değil). Aynı durum
`GET /api/v1/admin/diagnostics` ve `contextindex diagnostics` tarafından da gösterilir; eklentiler resmî bir derleme gerektirebilir, bkz.
[Eklentiler](../administration/plugins.mdx).

## list_ui_contributions {#list_ui_contributions}

> The user interface plugins add to ContextIndex (extension point ui-contributions): pages, sections and cards on existing pages, top-bar
> items, settings sections and themes, with their keys, kinds, slots and stable UI ids. Administrators also see the contributions an
> administrator hid and those that are not available now (with the reason). Read-only: hiding and showing happen in the administration,
> the API or the CLI. Empty without a selected, licensed plugin.

Bağımsız değişken yoktur. **Sonuç.** `key`, `point`, `pluginId`, `pluginName`, `id`, `kind`, `title`, `description`, `slot`, `audience`,
`icon`, `uiId`, `route`, `order`, `hidden`, `available` ve `problem` içeren bir liste. Bkz. [Eklenti sayfaları, kartları ve temaları](../administration/plugin-ui.mdx).

## list_plugin_data {#list_plugin_data}

> List what plugins stored in their data store (plugin API 1.6), read-only. Without pluginId: per plugin the number of entries, size,
> projects and whether it may write (writable is false after its licence ended: the data stays readable). With pluginId: the entries
> (project, collection, key, kind, size, SHA-256, version, ETag, tags, times; never the values) in pages (pass next as after).
> Administrators see every entry, other callers the entries of the projects they may read. Read values with export_plugin_data.

| Bağımsız değişken | Tür | Varsayılan | Kurallar |
|---|---|---|---|
| `pluginId` | string | – | Olmadığında: her eklentinin kullanımı. |
| `projectId` | string | – | Yalnızca bu projenin kayıtları. |
| `collection` | string | – | Yalnızca bu koleksiyon. |
| `keyPrefix` | string | – | Yalnızca bu metinle başlayan anahtarlar. |
| `tag` | string | – | Yalnızca bu etikete sahip kayıtlar. |
| `limit` | integer | `50` | sayfa başına en fazla 500 kayıt |
| `after` | string | – | Önceki sayfanın `next` değeri |

Bkz. [Eklenti verileri](../administration/plugin-data.mdx).

## export_plugin_data {#export_plugin_data}

> Export a plugin's stored entries with their values (plugin API 1.6), read-only and audited: JSON values as JSON (json), binary values as
> Base64 (base64), with project, collection, key, version, ETag, tags and times. At most limit entries and about one megabyte of values per
> call (valuesTruncated: some values were left out; ask for fewer entries); pass next as after for the next page. Works after a plugin's
> licence ended. Administrators see every entry, other callers the entries of the projects they may read.

| Bağımsız değişken | Tür | Varsayılan | Kurallar |
|---|---|---|---|
| `pluginId` | string | zorunlu | Eklentinin manifest kimliği |
| `projectId`, `collection`, `keyPrefix`, `tag` | string | – | `list_plugin_data` ile aynı filtreler |
| `limit` | integer | `100` | sayfa başına en fazla 500 kayıt |
| `after` | string | – | Önceki sayfanın `next` değeri |

**Sonuç.** `pluginId`, `entries[]` (`projectId`, `collection`, `key`, `kind`, `contentType`, `tags`, `version`, `eTag`, `size`, `sha256`,
`createdAt`, `updatedAt`, `expiresAt`, `createdBy`, `updatedBy` ve `json` veya `base64` olarak değer), `next` ve `valuesTruncated`.

## Eklenti araçları {#plugin-tools}

`mcp-tools` genişletme noktasının eklentileri kendi araçlarını ekleyebilir. Bunlar `tools/list` içinde yalnızca bir yönetici sağlayıcıyı
[Genişletme noktaları](../administration/plugins.mdx#extension-points) altında seçtiği ve lisansı buna izin verdiği sürece görünür; bir eklenti
yerleşik bir aracın yerini alamaz. Yalnızca okuyan eklenti araçları her çağıran için kullanılabilir. Veri değiştiren eklenti araçları yalnızca
`/mcp` üzerinde, `mcp:write` kapsamını taşıyan bir API anahtarı veya OAuth token'ı ile listelenir ve çağrılabilir; bunlar kullanıcının
yönetebildiği projeler içinde işlem yapar. Yerel stdio sunucusu bunları hiçbir zaman sunmaz. Bir eklenti aracının her çağrısı denetim günlüğüne
kaydedilir (`plugin.mcp-tool-called`, `plugin.mcp-tool-denied`). Bkz. [Kimler çağrı yapabilir](./remote-mcp.md#authentication).

## Hatalar {#errors}

Geçersiz bağımsız değişkenler ve eksik bilgiler, protokol hataları olarak değil, **`isError: true` içeren araç sonuçları** olarak döndürülür. Metin
`An error occurred invoking '<tool>': <message>` biçimindedir; örneğin
<span class="ci-msg">An error occurred invoking 'search_knowledge': Mode must be hybrid, keyword or semantic.</span>

| Mesaj | Neden |
|---|---|
| <span class="ci-msg">No indexed entity matches '…'.</span> | Bu anahtara veya ada sahip varlık yok (okunabilir projelerde, filtreler uygulandıktan sonra). |
| <span class="ci-msg">'…' matches N entities. Use one of the keys. Candidates: …</span> | Belirsiz ad; bkz. [Varlık anahtarları](#entity-keys). |
| <span class="ci-msg">An entity key or name of 1-512 characters is required.</span> | `entity` değeri boş veya çok uzun. |
| <span class="ci-msg">Project '…' was not found or you do not have access to it.</span> | Bilinmeyen, devre dışı veya okunamayan proje. |
| <span class="ci-msg">The query must contain 1-1000 characters.</span> | `query` değeri boş veya çok uzun. |
| <span class="ci-msg">Mode must be hybrid, keyword or semantic.</span> | Geçersiz `mode` değeri. |
| <span class="ci-msg">Pagination is limited to the first 1000 results; refine the query.</span> | `page` değeri çok ileride. |
| <span class="ci-msg">direction must be downstream, upstream or both.</span> | Geçersiz `direction` değeri (`trace_dependencies`, `get_impact_diagram`). |
| <span class="ci-msg" data-key="Svc_ExplorerDirectionInvalid">direction değeri both, outgoing veya incoming olmalıdır.</span> | Geçersiz `direction` değeri (`get_file_dependencies`). |
| <span class="ci-msg" data-key="Svc_MinimumCertaintyInvalid">minimumCertainty değeri verified, documented veya inferred olmalıdır.</span> | Geçersiz `minimumCertainty` değeri. |
| <span class="ci-msg">Specify a documentId, or a projectId together with a path (source/relative/path.md).</span> | Belge belirtilmeden yapılan `get_document` çağrısı. |
| <span class="ci-msg" data-key="DocumentNotFound">Belge bulunamadı veya belgeye erişiminiz yok.</span> | Bilinmeyen veya okunamayan belge. |
| <span class="ci-msg">Authentication is required.</span> | Kimlik bilgisi hâlâ kabul edilirken çağrıyı yapan kullanıcının hesabı kullanılamaz duruma geldi (örneğin kilitlendi). |
| <span class="ci-msg">The request could not be completed. The error has been logged.</span> | Beklenmeyen bir sunucu hatası; ayrıntılar yalnızca sunucu günlüğündedir. |

**Hataların günlüğe kaydedilmesi ve sayılması.** Bu hatalar istekten kaynaklanır (bilinmeyen bir proje, belge veya varlık, erişim olmaması,
geçersiz veya eksik bağımsız değişkenler). Sunucu bunları yığın izi olmadan tek bir **Bilgi** satırı olarak günlüğe kaydeder; böylece var olmayan bir
belgeyi isteyen istemci [Günlükler](../administration/logs) sayfasını, günlük dışa aktarımını, uyarıları veya hata sayaçlarını
hatalarla doldurmaz. [MCP analizi](../user-guide/mcp-analytics) bunları, HTTP API tarafından aynı hata için kullanılan durumla
(400, 401, 403, 404 veya 409) başarısız çağrılar olarak sayar. Yalnızca beklenmeyen sunucu hataları yığın iziyle birlikte **Hata** düzeyinde günlüğe kaydedilir; bunlar durum 500 olarak sayılır ve
istemciye genel <span class="ci-msg">The request could not be completed. The error has been logged.</span> mesajı gönderilir.

İptal edilen bir çağrı (istemci `notifications/cancelled` gönderir veya bağlantıyı kapatır), sunucudaki çalışmayı durdurur ve analizlerde
iptal edilmiş olarak kaydedilir.

## Prototipe göre değişiklikler {#changes-from-the-prototype}

Prototipin elle yazılmış stdio sunucusu (sürüm 1 öncesi) için yazılmış ajanlar veya istemler farklı adlar kullanır:

| Prototip | Güncel |
|---|---|
| `trace_relations` (`entityId`; doğrudan, belgelenmiş aday ilişkiler) | `get_entity_relationships` (kesinlik düzeyi ve kanıt içeren doğrudan ilişkiler) veya `trace_dependencies` (çok düzeyli) |
| `get_index_statistics` | `get_project_information` (istatistikler) ve `get_indexing_status` (çalışmalar, bekleyen embedding'ler, sorunlar) |
| `search_knowledge` üzerinde `allProjects=true` | `projectIds` bağımsız değişkenini kullanmayın: okunabilir her projede arama yapılır |
| `search_knowledge` / `find_entities` üzerinde `projectId`; ilişkili projeler otomatik olarak eklenir | `projectIds` (dizi); bağlantılı projeler yalnızca `includeLinkedProjects=true` ile dahil edilir |
| `analyze_impact` / `get_impact_diagram` üzerinde `includeCandidates` | `includeInferred` |
| `entityId` (`<project>:table:<name>`) | `entity`: bir anahtar (`table:sales.orders`) veya ad; projeleri `projectIds` ile sınırlandırın |
| `limit` | `pageSize` + `page` (arama, `find_entities`), `maxNodes` (graf araçları), `limit` (`get_entity_relationships`) |
| `id` / `full` ile `get_document` | `startLine` / `endLine` / `maxLines` ile birlikte `documentId` veya `projectId` + `path` |
| `isError: false` ile `{ "error": … }` biçiminde hatalar | `isError: true` içeren araç sonuçları olarak hatalar |

## İlgili sayfalar {#related-pages}

- [MCP](./index.md) ve [Bir kodlama ajanını bağlama](./connect-a-client.md).
- [HTTP üzerinden uzak MCP](./remote-mcp.md): kimlik doğrulama, sınırlar ve HTTP hataları.
- [Kavramlar](../getting-started/concepts.md): projeler, kaynaklar, varlıklar ve ilişkiler.
- [HTTP API](../http-api/index.md): REST üzerinden aynı bilgi.

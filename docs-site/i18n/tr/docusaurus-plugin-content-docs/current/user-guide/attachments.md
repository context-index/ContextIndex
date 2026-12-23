---
title: Ekler
description: "Dokümantasyonundaki PDF, Word, PowerPoint, Excel dosyaları ve görseller: ContextIndex'in bunları sayfa, slayt ve çalışma sayfası çapalarıyla nasıl dizinlediği, arama sonuçlarında ve sohbet yanıtlarında nasıl gösterdiği ve önizleme ile indirmeyi nasıl sağladığı."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

import Screenshot from '@site/src/components/Screenshot';

# Ekler

Dokümantasyon klasörleri nadiren yalnızca Markdown içerir: PDF el kitapları, slayt sunuları, elektronik tablolar ve ekran görüntüleri de
vardır; Markdown sayfaları görseller gösterir ve dosyalara bağlantı verir. ContextIndex bu **ekleri** de dizinler:

- PDF dosyalarının (sayfa sayfa), Word dosyalarının (paragraflar, başlıklar ve tablolar), PowerPoint dosyalarının (slayt metni ve konuşmacı
  notları) ve Excel dosyalarının (her çalışma sayfasının satırları) **metni** her belge gibi aranabilir ve her pasaj kendi **sayfasını,
  slaydını veya çalışma sayfasını** bilir;
- **görseller** (PNG, JPEG, GIF, WebP, BMP) dosya adları, boyutları ve ölçüleriyle ve onları gösteren sayfaların **alternatif metinleriyle**
  kaydedilir;
- bir görsel gösteren (`![Order flow](img/flow.png)`, `<img>`) veya bir dosyaya bağlantı veren (`[slides](deck.pptx)`,
  `[handbook](manual.pdf#page=3)`) bir Markdown veya HTML sayfası, bilgi grafında o eke bağlanır.

Böylece sohbete *"sipariş akışı diyagramını göster"* diye sorduğunda veya bir PDF el kitabındaki bir cümleyi aradığında yanıt eki de
getirir: eki tarayıcıda açabilir veya indirebilirsin.

Görsellerde ve taranmış PDF sayfalarında metin tanıma (OCR) bunun bir parçası değildir:
taranmış bir PDF yalnızca adı ve sayfa yapısıyla dizinlenir (çalışma, metin katmanı olmadığı notuyla birlikte onu listeler).

PDF dosyalarındaki Arapça, İbranice, Farsça ve Urduca metin okuma sırasıyla dizine eklenir. PDF böyle bir satırı genellikle çizildiği gibi, soldan
sağa saklar; ContextIndex sırayı geri kurar ve Arapça sunum biçimlerini normal harflere dönüştürür; böylece arama bu satırın sözcüklerini bulur.

## PDF dosyaları nasıl okunur {#pdf-reader}

ContextIndex her PDF dosyasını ContextIndex Engine'in PDF okuyucusuyla, bellek (1 GB), süre (dosya başına süre sınırı), sayfa (10.000) ve
metin (8 milyon karakter) sınırları olan kendine ait kısa ömürlü bir işlemde okur. Bu nedenle hasarlı veya kötü amaçlı bir dosya sunucuyu
durduramaz: dosya, sınır veya sorunla birlikte <span class="ci-ui" data-key="FileLimitReason_unreadable">Okunamıyor</span> olarak listelenir
(örneğin okuyucunun izlediğinden daha derin iç içe geçmiş bir sayfa ağacı veya çizimler) ve sonraki dosya okunur. Sohbete eklenen dosyalar
her zaman bu şekilde okunur.

Dizine eklenen klasörler bu işlemleri paylaşır: bir işlem en fazla 100 dosyayı art arda okur ve ardından, en geç 5 dakika sonra sona erer;
bu yüzden ölçümlerimizde çok sayıda küçük PDF dosyası içeren bir klasör, sunucu işlemi içindeki önceki okuyucuyla en az aynı hızda dizine
eklenir. Sohbete eklenen bir dosya her zaman yalnızca kendisine ait yeni bir işlem alır ve bu işlem başka hiçbir dosyayı okumaz. O
okuyucuyla karşılaştırıldığında:

- 10.000 sayfadan veya 8 milyon karakter metinden fazlasını içeren bir PDF dosyası dizine eklenmez (önceki okuyucu ilk kısmını dizine
  ekliyordu).
- Metin içermeyen sayfalar (taranmış sayfalar) ayrı bir bölüm oluşturmaz; ekin sayfa sayısı, metin içeren son sayfasının numarasıdır.
  Dosyanın yazarı, konusu ve PDF sürümü kaydedilmez.
- Hasarlı bir sayfası olan dosya okunamaz olarak atlanır (önceki okuyucu yalnızca o sayfayı dışarıda bırakıyordu).

<span class="ci-ui" data-key="AttachmentPdfEngineReader">PDF dosyalarını ayrı bir işlemde oku</span> ayarını kapatmak, dizine eklenen
klasörler için önceki okuyucuyu bu koruma olmadan geri getirir; bu sürümde kalır, ardından kaldırılır. Bir değişiklik, dizine eklenmiş tüm PDF
dosyalarını bir kez yeniden okur.

## Word, PowerPoint ve Excel dosyaları nasıl okunur {#office-reader}

ContextIndex bu dosyaları ContextIndex Engine okuyucularıyla okur. Okuyucular bir dosyayı parça parça işler ve içeriği 256 düzeyden daha derin iç içe geçmişse
veya bir sınırı aşıyorsa dosyayı reddeder: dosya, sınırla birlikte
<span class="ci-ui" data-key="FileLimitReason_unreadable">Okunamıyor</span> olarak listelenir ve sonraki dosya okunur. Sohbete eklenen dosyalar her
zaman bu şekilde okunur. Önceki okuyucularla karşılaştırıldığında:

- **Word:** dipnotların (onlara başvuran paragraftan sonra), içerik denetimlerinin ve tablo içindeki tabloların metni de dizine eklenir. Yorumlar
  ve silinmiş metin, önceden olduğu gibi, dizine eklenmez.
- **PowerPoint:** bir tablo satırı tek bir satırdır ve hücre değerleri ` | ` ile ayrılır. Konuşmacı notları, slayt metninin ardından `Notes:`
  etiketi olmadan gelir. Metin içermeyen slaytlar ayrı bir bölüm oluşturmaz.
- **Excel:** gizli çalışma sayfaları, önceden olduğu gibi, dizine eklenir. Grafik sayfaları ayrı bir bölüm oluşturmaz ve sayılmaz.
- 8 milyon karakterden fazla metin veya 2 milyondan fazla hücre içeren bir dosya dizine eklenmez (önceki okuyucular ilk kısmını dizine
  ekliyordu). Dosyanın yazarı ve konusu kaydedilmez.

<span class="ci-ui" data-key="AttachmentOfficeEngineReader">Office dosyalarını ContextIndex Engine ile oku</span> ayarını kapatmak, dizine eklenen klasörler
için önceki okuyucuları geri getirir; bu sürümde kalırlar, ardından kaldırılırlar. Bir değişiklik, dizine eklenmiş tüm Word, PowerPoint ve Excel
dosyalarını bir kez yeniden okur.

## Neler dizinlenir {#what-is-indexed}

| Tür | Dosyalar | Dizinlenen | Bir pasajın çapası | Varsayılan maksimum boyut |
|---|---|---|---|---|
| PDF | `.pdf` | Her sayfanın metni, okuma sırasıyla | `Page 3` | 100 MB |
| Word | `.docx` | Paragraflar, başlıklar (bölüm olarak), tablolar ve dipnotlar | başlık yolu (`Installation > Requirements`) | 50 MB |
| PowerPoint | `.pptx` | Her slaydın başlığı, metni ve konuşmacı notları | `Slide 4 › Title` | 200 MB |
| Excel | `.xlsx` | Her çalışma sayfasının satırları (hücre değerleri ` \| ` ile ayrılır) | `Sheet Revenue` | 50 MB |
| Görseller | `.png` `.jpg` `.jpeg` `.gif` `.webp` `.bmp` | Ad, biçim, boyut, ölçüler; onları gösteren sayfaların alternatif metinleri | – | 25 MB |

Ekler **dokümantasyon** ve **karma** klasörlerde dizinlenir. Bir yönetici *Kod klasörlerinde de* seçeneğini açmadıkça kod klasörleri
bunları dizinlemez (kod klasörleri uygulamaların simgelerini ve varlıklarını içerir). Kendi uzantı listesi olan bir klasör, ekler dahil
tam olarak bu uzantıları dizinler.

Çıkarılan metin ekin belgesidir: sayfa sayfa okumak için onu bir arama sonucundan aç. Her sayfa, slayt veya çalışma sayfası `Page 3`,
`Slide 4 › Title` veya `Sheet Revenue` gibi bir satırla başlar; böylece sen de yapay zekâ ajanları da bir pasajın nerede olduğunu her zaman
görür.

## Arama sonuçlarında ve sohbet yanıtlarında {#in-search-and-chat}

- Bir ekin pasajı olan bir **arama sonucu** eki gösterir: simgesi (veya görselin kendisi), adı, sayfa, slayt veya çalışma sayfası, boyutu ve
  <span class="ci-ui" data-key="AttachmentOpen">Aç</span> (görseller ve pasajın sayfasında PDF dosyaları) ile
  <span class="ci-ui" data-key="AttachmentDownload">İndir</span> eylemleri.
- Bir Markdown veya HTML sayfasının sonucu <span class="ci-ui" data-key="AttachmentReferences" data-quote="partial">Bu pasajdaki görseller ve dosyalar</span>
  listesini gösterir: pasajın gösterdiği görseller ve bağlantı verdiği dosyalar, her biri önizleme ve indirmeyle. Dizinlenmemiş bir dosya
  (eksik, türü kapatılmış, dizinlenen klasörlerin dışında) yoluyla listelenir.
- **Yapay zekâ sohbetinde** bir yanıtın kaynakları aynı kartları taşır ve yanıtın altında
  <span class="ci-ui" data-key="ChatAnswerAttachments">Kaynakların ekleri</span>, alıntılanan kaynakların eklerini toplar: yanıtın dayandığı PDF
  sayfaları ve slaytlar ile alıntılanan sayfaların gösterdiği görseller.

İndirmeler ve önizlemeler kendi oturumunu kullanır ve her kaynak gibi proje bazında denetlenir: yalnızca okuyabildiğin projelerin
eklerini görürsün.

## Bir ekin belge sayfası {#document-page}

Bir eki açtığında metninin üstünde <span class="ci-ui" data-key="AttachmentSection">Ek</span> bölümü görünür: görseller için görselin
kendisi, açma ve indirme düğmeleriyle dosyanın kartı ve <span class="ci-ui" data-key="AttachmentIssueLink">İndirme bağlantısı oluştur</span>.
Yan panel, onu gösteren veya ona bağlantı veren sayfaları (<span class="ci-ui" data-key="AttachmentReferencedBy">Gösterildiği veya bağlantı verildiği yerler</span>)
kullandıkları alternatif metin veya bağlantı metniyle listeler.

<Screenshot
  name="search/attachment"
  pending
  alt="FastAPI dokümantasyonundaki bir görselin belge sayfası: görsel, açma ve indirme düğmeleriyle dosya kartı ve onu gösteren sayfalar"
  marks={[
    {n: 1, region: 'preview'},
    {n: 2, region: 'card'},
    {n: 3, region: 'referenced-by'},
  ]}
/>

1. Görselin kendisi (yalnızca görsellerde); yeni bir sekmede açmak için seç.
2. Dosyanın kartı: ad, tür ve boyut, <span class="ci-ui" data-key="AttachmentOpen">Aç</span> ve
   <span class="ci-ui" data-key="AttachmentDownload">İndir</span>.
3. <span class="ci-ui" data-key="AttachmentReferencedBy">Gösterildiği veya bağlantı verildiği yerler</span>: görseli gösteren veya dosyaya
   bağlantı veren her sayfa, satırı ve alternatif metni ya da bağlantı metniyle.

## İndirme bağlantıları {#download-links}

Bir indirme bağlantısı dosyayı oturum açmadan açar; örneğin dosyayı bir iş arkadaşının tarayıcısına veya bir yapay zekâ ajanına vermek
için:

- birkaç dakika geçerlidir (ayarlar: varsayılan 10, 1 ile 60 arası);
- onu oluşturan kullanıcıya bağlıdır (bu kullanıcı projeyi artık okuyamadığında çalışmayı durdurur) ve dosyanın dizinlenmiş sürümüne
  bağlıdır: dosya başka içerikle yeniden dizinlendikten sonra yeni bir bağlantı iste;
- oluşturulan her bağlantı denetim kaydına alınır (`attachment.download-link-issued`), her indirme de öyle (`attachment.downloaded`);
  görsellerin ve PDF dosyalarının tarayıcıdaki önizlemeleri, bir belgeyi açmak gibi, denetim kaydına alınmaz.

Belge sayfasında <span class="ci-ui" data-key="AttachmentIssueLink">İndirme bağlantısı oluştur</span> yeni bağlantıyı sona erme zamanıyla gösterir; <span class="ci-ui" data-key="AttachmentCopyLink">Bağlantıyı kopyala</span> ise tam adresi kopyalar.

<Screenshot
  name="search/attachment-link"
  pending
  alt="Sona erme zamanı ve kopyalama düğmesiyle yeni bir indirme bağlantısı"
/>

Aynı eylemler kullanıcı arayüzünün dışında da kullanılabilir:

| | HTTP API | CLI | MCP |
|---|---|---|---|
| Ayrıntılar (biçim, sayfalar, ona başvuran sayfalar) | `GET /api/v1/documents/{id}/attachment` | `contextindex documents attachment <id>` | `get_document` (`attachment`) |
| Özgün dosya | `GET /api/v1/documents/{id}/file` (önizleme için `?inline=true`) | `contextindex documents download <id> [--output file]` | – |
| Bir indirme bağlantısı | `POST /api/v1/documents/{id}/download-link` | `contextindex documents download-link <id>` | `get_document` (`downloadLink`) |
| Bağlantıyla indirme | `GET /api/v1/attachments/download?token=…` (kimlik bilgisi gerekmez) | – | – |

MCP bir dosyanın ham baytlarını asla döndürmez: bir ekin `get_document` yanıtı, çıkarılan metnini, ne olduğunu (`attachment`: biçim, medya
türü, boyut, sayfalar veya slaytlar, görsel ölçüleri) ve kısa ömürlü bir `downloadLink` içerir. Sunucu kendi adresini bildiğinde
(`ContextIndex:PublicBaseUrl` veya uzak MCP oturumunun isteği) bağlantı mutlaktır; yerel stdio MCP sunucusunda web sunucusuna göre
görelidir.

## Ayarlar {#settings}

Yönetim → Ayarlar → <span class="ci-ui" data-key="Attachments">Ekler</span>:

| Ayar | Varsayılan | Aralık |
|---|---|---|
| <span class="ci-ui" data-key="AttachmentsEnabled">Ekleri dizinle</span> | açık | kapatmak, dizinlenen ekleri bir sonraki çalışmada kaldırır |
| PDF, Word, PowerPoint, Excel dosyaları, görseller: açık/kapalı ve <span class="ci-ui" data-key="AttachmentMaxSize">Maksimum boyut</span> | açık; 100, 50, 200, 50, 25 MB | 1 MB ile 4 GB arası |
| <span class="ci-ui" data-key="AttachmentsInCodeFolders">Kod klasörlerinde de</span> | kapalı | |
| <span class="ci-ui" data-key="AttachmentPdfEngineReader">PDF dosyalarını ayrı bir işlemde oku</span> | açık | |
| <span class="ci-ui" data-key="AttachmentOfficeEngineReader">Office dosyalarını ContextIndex Engine ile oku</span> | açık | |
| <span class="ci-ui" data-key="AttachmentTimeout">Dosya başına süre sınırı</span> | 120 sn | 10 ile 1800 sn arası |
| <span class="ci-ui" data-key="AttachmentLinkMinutes">İndirme bağlantılarının geçerlilik süresi</span> | 10 dk | 1 ile 60 dk arası |

Sunucunun, projenin ve klasörün maksimum dosya boyutu ([Büyük dosyalar](large-files.md)) de geçerlidir: bir ek, her iki sınırın da
altındaysa dizinlenir. Ayarlardaki her değişiklik denetim kaydına alınır (`settings.updated`). Komut satırından:
`contextindex settings set --set attachmentPdfMaxMb=200 --set attachmentExcelEnabled=false`.

## Dizinlenmeyen dosyalar {#skipped-files}

Hiçbir ek sessizce atlanmaz. Her biri, çalışma sayfasında ve projenin kalite sekmesinde nedeniyle birlikte listelenir:

| Neden | Anlamı |
|---|---|
| <span class="ci-ui" data-key="FileLimitReason_encrypted">Parola korumalı</span> | Parola gerektiren bir PDF veya Office dosyası (içeriği şifrelidir). |
| <span class="ci-ui" data-key="FileLimitReason_unreadable">Okunamıyor</span> | Hasarlı veya kesik bir dosya, uzantısının söylediği türde olmayan bir dosya, şüpheli bir kapsayıcı (açıldığında 1 GB'tan büyük olacak veya aşırı bir sıkıştırma oranına sahip bir Office dosyası: bir *zip bomb*) ya da süre sınırından uzun süren bir çıkarma işlemi. |
| <span class="ci-ui" data-key="FileLimitReason_attachment-size">Ek çok büyük</span> | Türünün maksimum boyutundan büyük. |

Çok uzun ekler kısmen dizinlenir: dosya başına en fazla 5.000 sayfa, slayt veya çalışma sayfası; çalışma bu dosyaları uygulanan sınırla
birlikte listeler. 8 milyon karakterden fazla metin veya 2 milyondan fazla elektronik tablo hücresi içeren bir dosya dizine eklenmez (önceki
okuyucular ilk kısmını dizine ekler). Dosyalar akış olarak okunur (kaynak konumlanamıyorsa,
örneğin büyük bir Git blob'u için geçici bir dosyada bir kopya), böylece boyutları ne olursa olsun bellek sınırlı kalır.

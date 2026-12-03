---
title: Büyük dosyalar
description: "ContextIndex'in yüzlerce megabaytlık dosyaları nasıl dizinlediği: maksimum dosya boyutu (sunucu, proje, klasör), akış olarak okuma ve yapıya göre parçalama, JSON Pointer, dosya başına embedding sınırı ve atlanan dosyaların nasıl bildirildiği."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

import Screenshot from '@site/src/components/Screenshot';

# Büyük dosyalar

Bir proje 200 MB'lık bir el kitabı, JSON biçiminde dışa aktarılmış 45 MB'lık bir kanıt dosyası, üretilmiş kod veya veri dosyaları
içerebilir. ContextIndex bunları dizinler: başlarında, ortalarında ve sonlarında aranabilirler, satır aralığına göre okunabilirler ve JSON
değerlerine JSON Pointer ile erişilebilir. Hiçbir şey sessizce atlanmaz.

## Maksimum dosya boyutu {#the-maximum-file-size}

Varsayılan olarak **256 MB**'a kadar olan dosyalar dizinlenir. Sınırın üç düzeyi vardır; en özgül olan geçerlidir:

| Düzey | Nerede | Varsayılan | Aralık |
|---|---|---|---|
| Sunucu | Yönetim → Ayarlar → <span class="ci-ui" data-key="MaxFileSizeKb">Maksimum dosya boyutu (KB)</span> | 262144 KB (256 MB) | 1 KB ile 4 GB arası |
| Proje | Proje sayfası → *Dizinleme performansı* → <span class="ci-ui" data-key="LargeFilesTitle">Büyük dosyalar</span> | boş: sunucu varsayılanı | 1 KB ile 4 GB arası |
| Klasör | Klasörün <span class="ci-ui" data-key="MaxFileSizeKb">Maksimum dosya boyutu (KB)</span> alanı | 0: projenin veya sunucunun sınırı | 0 ya da 1 KB ile 4 GB arası |

Neden 256 MB: büyük el kitaplarını, dışa aktarılmış kanıtları ve üretilmiş veri dosyalarını rahatça kapsar; gigabaytlarca tutan tek bir
kazara döküm (bir veritabanı dışa aktarımı, bir günlük arşivi) ise biri onun için sınırı yükseltene kadar dizinin dışında kalır. Akış
olarak okuma belleği sınırlı tuttuğundan büyük bir sınır bellek değil, zaman ve disk alanı harcar. 4 GB'lık üst sınır, tek bir proje
veritabanının hâlâ rahatça taşıyabildiği boyuttur.

**50 MB** üzerinde ayarlar bir uyarı gösterir: çok büyük dosyaların dizinlenmesi daha uzun sürer, daha fazla disk alanı gerektirir
(metinlerinin yaklaşık 2,5 katı) ve embedding'i oluşturulacak çok daha fazla parça üretir.

Komut satırı ve API: `contextindex projects file-size-limit <project> <size|inherit> [--folder <name>]` (örneğin `512MB`),
`contextindex projects update <project> --max-file-size 1GB`, `contextindex projects folders update <project> <folder> --max-file-size inherit`;
`PUT /api/v1/manage/projects/{id}/file-size-limit`. Her değişiklik eski ve yeni değerle denetim kaydına yazılır
(`project.file-size-limit-changed`, `project.updated`, `settings.updated`).

Yükseltme: hâlâ önceki 2.048 KB varsayılanına sahip klasörler hiçbir zaman bir sınır seçmemiştir; yükseltmeden sonra yeni sınırları
devralırlar. Hâlâ 2.048 KB olan sunucu ayarları 256 MB olur. Birinin seçtiği bir sınır korunur.

## Büyük dosyalar nasıl dizinlenir {#how-large-files-are-indexed}

16 MB'a kadar olan dosyalar eskisi gibi bütün olarak okunur ve her analizci tarafından analiz edilir. 16 MB üzerindeki dosyalar **akış**
olarak okunur: ContextIndex dosyanın tamamını hiçbir zaman bellekte tutmaz. SQLite üzerinde ölçülen değerler (veritabanı önbelleği dahil
tüm dizinleme işleminin en yüksek çalışma kümesi): 50 MB'lık bir el kitabı için 230 ile 380 MB, 45 MB'lık bir JSON dosyası için 180 ile
230 MB ve 200 MB'lık bir el kitabı için yaklaşık 410 MB; 50 MB ve 45 MB'lık dosyaların bütün olarak okunması 830 ve 730 MB gerektirdi.
Metin, biçiminin yapısına göre parçalara bölünür:

| Biçim | Parçaların bittiği yer |
|---|---|
| Markdown | başlıklar (kod blokları dışında); başlık yolu başlık izidir, her başlık bir bölümdür |
| JSON | değerler: büyük dizilerin öğeleri, büyük nesnelerin üyeleri; başlık yolu JSON Pointer'dır (`/cases/12 … /cases/14`) |
| YAML | belgeler (`---`) ile birinci ve ikinci düzey anahtarlar |
| XML | kök öğenin alt öğeleri (girintili XML) |
| CSV, TSV | satırlar; başlık satırı her parçanın başlık yoludur |
| Kaynak kod | üst düzey bildirimler (sınıflar, işlevler); 16 MB üzerindeki dosyalardan semboller çıkarılmaz (bildirilir) |
| Metin, günlükler | paragraflar ve bir zaman damgasıyla başlayan günlük kayıtları |

Parçalar dosyanın tam ve kesintisiz dilimleridir; bu nedenle akış olarak okunan bir dosyanın metni yalnızca parçalarında saklanır ve her
satır aralığı onlardan yeniden oluşturulur (`get_document`, belge sayfası). Maksimum parça boyutundan uzun bir satır (küçültülmüş JSON)
bölünür. İkili ve üretilmiş dosyalar boyutlarına göre değil, her zaman ilk baytlarına göre tanınır.

## JSON {#json}

Her boyuttaki JSON dosyası aynı akış analizcisiyle analiz edilir (anahtar sayısında sınır yok): ilk üç düzeyin değerleri JSON Pointer'ları,
türleri, satır aralıkları, boyutları, alt öğe sayıları ve biçimlendirmeyi yok sayan bir değer özetiyle (farklı dosyalardaki eşit
değerlerin özeti aynıdır) **JSON değeri varlıkları** (tür `json_value`) olur. Dosya başına en fazla 10.000 tanesi kaydedilir, her daha derin
düzeyde bunun yarısı; böylece büyük bir dizinin kayıtları alanlarından önce gelir; her değer aranabilir ve okunabilir kalır.

Dosyanın tamamı olmadan tek bir değeri okumak için ajanlar salt okunur MCP aracı `get_json_value`'yu `/cases/12/result` gibi bir
işaretçiyle çağırır; API'de `GET /api/v1/documents/{id}/json?pointer=…` ve `GET /api/v1/projects/{projectId}/document/json?path=…&pointer=…`,
komut satırında `contextindex documents json <id> <pointer>` bulunur. Yanıt, değerin JSON metnini (varsayılan olarak 20.000 karakterde
kesilir), türünü, satırlarını, boyutunu, özetini ve ilk üyelerinin veya öğelerinin işaretçilerini içerir.

## Embedding maliyeti {#embedding-cost}

200 MB'lık bir el kitabında yaklaşık 120.000 parça vardır. Bir dosyanın **Dosya başına embedding sınırı (parça)** değerini aşan parçaları
(Yönetim → Ayarlar → *Dizinleme performansı*, varsayılan 20.000, 0 = sınır yok) vektör almaz: anahtar kelime ve hibrit arama metni
dosyanın her yerinde yine bulur; anlamsal arama dosyanın ilk bölümünü kapsar. Çalışma özeti bunları sayar
(*… keyword-only by the per-file embedding limit*).

Embedding modeli başına bir sınır yoktur: büyük bir dosyanın maliyeti, parça sayısı ile modelin hızının çarpımıdır ve dosya başına sınır
bunu her model için sınırlar; modelin kendi girdi sınırına parça boyutu zaten uyar. Model başına bir sınır dizini modele de bağımlı
kılardı ve model değiştirmek, anlamsal olarak neyin aranabildiğini değiştirirdi.

50 MB üzerinde dosyaları olan bir projenin tam yeniden oluşturulmasından önce proje sayfası ve onay iletişim kutusu bunların maliyetini
gösterir: *50 MB üzerinde 3 dosya (1.2 GB): yaklaşık 780.000 parça, bunların 60.000 tanesi vektörlü. Tam bir çalışma bu dosyalar için
yaklaşık 7 min sürer, embedding'lerinin oluşturulması ise yaklaşık 20 min.* Dizinleme CPU sınırı ve GPU sınırları her çalışmada olduğu
gibi uygulanır.

## Atlanan ve sınırlanan dosyalar {#skipped-and-limited-files}

Bir çalışmanın atladığı veya sınırla dizinlediği her dosya, nedeni ve boyutuyla bir tanılama kaydıdır; çalışma sayfasında ve projenin
kalite sekmesinde (*Proje istatistikleri → Bilgi kalitesi*) <span class="ci-ui" data-key="FileLimitsTitle">Atlanan ve sınırlanan dosyalar</span> altında listelenir:

| Neden | Anlamı |
|---|---|
| <span class="ci-ui" data-key="AiHfTooLarge">Çok büyük</span> | Maksimum dosya boyutundan büyük; klasörün yanındaki <span class="ci-ui" data-key="FileLimitsRaise">Yükselt: …</span>, klasörün sınırını dosyayı kapsayan bir sonraki ikinin kuvvetine ayarlar |
| <span class="ci-ui" data-key="FileLimitReason_binary">İkili</span>, <span class="ci-ui" data-key="FileLimitReason_generated">Üretilmiş</span> | İçeriğe göre hariç tutuldu |
| <span class="ci-ui" data-key="FileLimitReason_encoding">Kodlama</span> | Geçerli UTF-8 değil; Windows-1252 olarak okundu |
| <span class="ci-ui" data-key="FileLimitReason_analyzer">Analizci sınırı</span> | Yapı kısmen kaydedildi (JSON varlıkları, ana hat) ya da 16 MB üzerindeki kaynak kod metin olarak dizinlendi |
| <span class="ci-ui" data-key="FileLimitReason_embedding">Embedding sınırı</span> | Dosya başına embedding sınırını aşan parçalar yalnızca anahtar kelimeyle aranabilir |
| <span class="ci-ui" data-key="FileLimitReason_streamed">Büyük dosya</span> | Akış olarak okundu (bilgi: boyut, parçalar, satırlar) |

<Screenshot
  name="projects/file-limits"
  pending
  alt="Bir projenin kalite sekmesinde atlanan ve sınırlanan dosyalar: nedene göre sayılar ve her klasörün maksimum dosya boyutu"
  marks={[
    {n: 1, region: 'reasons'},
    {n: 2, region: 'folders'},
  ]}
/>

1. Son çalıştırmanın dosyaları nedene göre sayılmış olarak ya da <span class="ci-ui" data-key="FileLimitsNone">Hiçbir dosya atlanmadı veya sınırlanmadı.</span>
2. <span class="ci-ui" data-key="FileLimitsFolders">Klasör başına maksimum dosya boyutu</span>: her klasörün sınırı ve nereden geldiği,
   boyutları nedeniyle atladığı dosyalar ve daha büyük bir sınır onları kapsayacaksa <span class="ci-ui" data-key="FileLimitsRaise">Yükselt: …</span>. Altında
   dosyaların kendisi (sayfa başına 25) klasörü, yolu, nedeni, boyutu ve mesajıyla.

`contextindex projects file-limits <project> [--run <run>]` ve `GET /api/v1/monitoring/projects/{projectId}/file-limits`
(`…/indexing/runs/{runId}/file-limits`) aynısını gösterir.

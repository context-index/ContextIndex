---
title: "İstemci aracı eşitleme protokolü"
description: "İstemci aracının klasörleri kullanıcı başına içerik deposuna nasıl eşitlediği: oturumlar, bildirimler, eksik içerik, paketler, devam ettirilebilir yüklemeler, tamamlama, devralma, kotalar ve geri basınç, temizlik."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

İstemci aracı, bir çalışanın bilgisayarındaki klasörleri o çalışanın kişisel projesine eşitler. Sunucu dosyaları bir **içerik deposunda**
tutar: kullanıcı başına bir alan; bu alanda her dosya SHA-256 karmasıyla yalnızca bir kez saklanır ve bir klasörün her tamamlanışı, o klasörün
bildiriminin (karmalarıyla birlikte yolların listesi) yeni bir **neslini** yazar. Dizinleme, aracın diskini asla okumaz; her zaman
tamamlanmış nesli okur.

Protokol `/api/agent/v1` altında yer alır (sabitler `ClientAgentProtocol` içinde, kayıt türleri `ContextIndex.Core.ClientAgents` içinde).
Ona yalnızca bir cihaz kimliği erişebilir: kaydedilmiş, iptal edilmemiş ve sahibinin istemci aracını kullanmasına izin verilen bir cihazın
cihaz belirteci. Diğer kimlik bilgileri (oturum açılmış tarayıcı oturumları, API anahtarları, OAuth token'ları) reddedilir. Uç noktalar
herkese açık OpenAPI belgesinin parçası değildir.

## Adım adım bir eşitleme {#one-sync}

| Adım | İstek | Sunucunun yaptığı |
|---|---|---|
| 1. Oturum açma | Temel nesil ve mod (`full` veya `delta`) ile `POST /sources/{sourceId}/sessions` | İlkeyi, cihazı ve klasörü denetler; klasör için ikinci bir açık oturumu (`409 session-open`) ve güncelliğini yitirmiş bir temel nesli (`409 generation-conflict`) reddeder. Bir oturum 24 saat geçerlidir ve her istekle bu süre yenilenir. |
| 2. Bildirimi gönderme | `PUT /sessions/{id}/manifest` (tam) veya `PUT /sessions/{id}/changes` (delta): Brotli ile sıkıştırılmış NDJSON | Her girdiyi doğrular (yol kuralları, karma, boyut sınırı, gizli bilgiler gibi hariç tutmalar, yinelenen girdiler, büyük/küçük harf ve Unicode çakışmaları, dosya sınırı) ve yanıt olarak reddedilen girdileri ve sahibin alanında bulunmayan karmaları döndürür. |
| 3. Eksik içeriği sayfa sayfa alma | `GET /sessions/{id}/missing?page=<cursor>` | Sayfa başına 10.000 karma; son sayfada `nextPage` null olur. |
| 4. Yükleme | `POST /blobs/packs` (küçük dosyalar) veya devam ettirilebilir bir yükleme (büyük dosyalar) | Her karmayı, içeriği saklamadan önce içerikle karşılaştırarak doğrular; eşleşmeyen içerik `invalid` olarak bildirilir ve asla saklanmaz. |
| 5. Tamamlama | `POST /sessions/{id}/commit` | İçerik eksik olduğu sürece reddeder (listeyle birlikte `409 missing-blobs`), yeni nesli yazar ve dizinlemeyi başlatan `ClientSourceCommitted` olayını tetikler. |

Bir delta, temel nesle göre `upsert`, `delete` ve `rename` satırları taşır; tam bildirim ise temel neslin yerini alır. Yalnızca temel neslin
başvurmadığı karmalar denetlenir; böylece değişmemiş bir dosya bir daha aktarılmaz. `DELETE /sessions/{id}` bir oturumu iptal eder.

### Paketler ve devam ettirilebilir yüklemeler {#packs-and-uploads}

Paket, Brotli ile sıkıştırılmış bir çerçeve akışıdır: 32 baytlık karma, big-endian biçiminde 8 baytlık uzunluk ve içerik. Bir paket, sıkıştırması
açıldıktan sonra 32 MB ile sınırlıdır; bu nedenle bir sıkıştırma bombası `413 too-large` ile sonlanır. 8 MB ve üzerindeki dosyalar devam
ettirilebilir yükleme kullanır: karma ve boyutla gönderilen `POST /blobs/uploads` yüklemeyi başlatır (aynı karma aynı yüklemeyi yeniden bulur),
`PUT /blobs/uploads/{id}/parts/{n}` `n` numaralı parçayı gönderir (8 MB; numaralandırma 0'dan başlar, son parça daha kısadır),
`GET /blobs/uploads/{id}` zaten alınmış parçaları listeler ve `POST /blobs/uploads/{id}/complete` dosyayı birleştirip doğrular. Bir kesintiden
sonra araç hangi parçaların sunucuda bulunduğunu sorar ve kalanları gönderir.

## Yalıtım {#isolation}

Her kullanıcının kendi alanı vardır; bu alanın adı, kullanıcı kimliğinin deponun gizli anahtarıyla (`v1/owner-key`) hesaplanan HMAC'idir. Bu
nedenle diskte ne kullanıcı adı ne de kullanıcı kimliği görünür. Tüm aramalar çağıranın kendi alanında yapılır: başka bir kullanıcının belirli
bir içeriğe sahip olup olmadığı asla açığa çıkmaz (karmalar üzerinden sorgulama yapılamaz); bu yüzden iki kullanıcıdaki aynı dosya iki kez
yüklenir ve iki kez saklanır. Başka bir kullanıcıya ait bir oturum, yükleme veya klasör `404` yanıtını verir. Depoyu şifreli bir birime koyun;
depo, dizinlerle aynı kaynak kodunu barındırır.

## Klasör başına bir cihaz {#takeover}

Bir klasör aynı anda yalnızca bir cihaz tarafından eşitlenir. Aynı sahibin başka bir cihazı, `POST /sources/{sourceId}/takeover` çağrısını
yapana kadar `409 source-taken-over` alır: bu çağrıdan sonra klasörü o cihaz eşitler, önceki cihazın açık oturumu iptal edilir ve önceki cihaz
o andan itibaren `409 source-taken-over` alır. Devralma, `agent.source-taken-over` olarak denetim kaydına geçer.

## Kotalar ve geri basınç {#quotas-and-backpressure}

| Yanıt | Ne zaman |
|---|---|
| `507 quota-exceeded` | Bir oturumun (veya bir yüklemenin) eksik içeriği sahibin kotasını aşacaksa (sıkıştırılmamış bayt; ilkedeki kota, varsayılan olarak 5 GB, ya da kullanıcıya özel bir değer). Oturum iptal edilir ve klasör, bir eşitleme yeniden kotaya sığana kadar `quota-exceeded` olarak işaretlenir. |
| `507 insufficient-storage` | İçeriğin saklanması, deponun biriminde `ContextIndex:ClientAgents:MinimumFreeSpaceMb` değerinden az boş alan bırakacaksa. |
| `503 server-busy` | Birim zaten bu ayrılmış alanın altındayken yeni bir oturum açılmak istenirse (`Retry-After` ile). |
| `429 server-busy` | Aynı anda `ContextIndex:ClientAgents:MaxConcurrentUploads` değerinden fazla yükleme varsa (`Retry-After` ile). |
| `413 too-large` | Bir istek veya dosya kendi sınırını aşıyorsa (ilkedeki en büyük dosya boyutu, varsayılan olarak 50 MB). |

Her ret, bir `code` (`ClientAgentErrorCodes`) ve yararlı olduğu durumlarda `missing` ile `Retry-After` içeren bir sorun ayrıntıları yanıtıdır.

## Denetim ve kullanım {#audit-and-usage}

Her oturum, asla yollarla değil, toplamlarla denetlenir: `agent.sync-started`, `agent.sync-committed` (nesil, dosyalar, baytlar; eklenen,
değiştirilen, silinen ve yeniden adlandırılan dosyalar; yüklenen baytlar), `agent.sync-rejected` ve `agent.sync-aborted`. Bir oturum içindeki
içerik aktarımı (bildirimler, paketler, parçalar) tek tek denetlenmez. Kullanım `agent.sync.full`, `agent.sync.delta`, `agent.sync.conflict`,
`agent.sync.rejected.quota`, `agent.sync.rejected.policy` ve `agent.source.taken-over` olarak sayılır.

## Temizlik {#cleanup}

Gecelik bakım, bir gün boyunca hiç etkinlik görmeyen oturumların süresini doldurur (ayırdıkları alanı serbest bırakarak) ve her alanı temizler:
bir günden eski tamamlanmamış hazırlık verileri ve yüklemeler, bir dizinleme çalışması hâlâ okumuyorsa geçerli nesilden eski nesiller ve artık
hiçbir bildirimin kullanmadığı, 48 saatten eski içerik. Geçerli bildirim veya başvurduğu içerik eksik olduğunda (örneğin daha eski bir yedek geri
yüklendikten sonra), klasör `resync-required` olarak işaretlenir ve aracın bir sonraki tam eşitlemesi eksik olanı yükler. Bir kişisel projenin
silinmesi, klasörlerinin bildirimlerini ve yalnızca bu bildirimlerin kullandığı içeriği kaldırır. Temizlik `agent.blobs-collected` olarak denetlenir.

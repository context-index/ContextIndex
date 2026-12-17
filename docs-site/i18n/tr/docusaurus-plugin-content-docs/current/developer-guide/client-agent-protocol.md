---
title: "İstemci aracı eşitleme protokolü"
description: "İstemci aracının klasörleri kullanıcı başına içerik deposuna nasıl eşitlediği: oturumlar, bildirimler, eksik içerik, paketler, devam ettirilebilir yüklemeler, tamamlama, devralma, kotalar ve geri basınç, temizlik."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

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

### Git farkındalıklı eşitleme {#git-aware}

Uzak deposu olan bir Git çalışma kopyası niteliğindeki klasör, `PUT …/manifest` ve `PUT …/changes` isteklerine `gitBase=<commit>`
ekler (en fazla üç kez: HEAD, dalının upstream'i, `origin/HEAD`). Bir şirket projesinde aynı deponun, klasörün sahibinin okuyabildiği bir
uzak yansı klasörü varsa (uzak depolar şema, kimlik bilgileri ve `.git` olmadan karşılaştırılır), sunucu bu commit'lerden o klasörün
dizinlenen dalında bulunan ilkini, yoksa dalın ucunu seçer ve yolunu o klasörün dizinlediği, o commit'teki içeriği bildirilen karmaya sahip
olan (CRLF satır sonlarıyla da) her eksik içeriği kendi çıplak yansısından alır. Yanıttaki `seeded` bunları sayar: `missing` içinde yer
almazlar, yüklenen içerik gibi kotaya sayılırlar ve commit'in denetim kaydı bunları belirtir. 16 MB'tan büyük içerik ile sunucuda Git
kurulu değilse her şey her zamanki gibi yüklenir. Kullanım `agent.sync.git-seeded` altında sayılır.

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

## Klasörler {#folders}

| İstek | Sunucunun yaptığı |
|---|---|
| `rootId` (aracın yerel klasöre verdiği kalıcı kimlik), `displayName` ve isteğe bağlı olarak `gitRemote`, `projectName` ve `existingProjectId` ile `POST /sources` | Klasörle birlikte bir kişisel proje oluşturur (rastgele `u-` kimliği, kendi bilgi veritabanı: varsayılan olarak SQLite, PostgreSQL kullanıldığında da) ya da klasörü, aynı sahibin bir kişisel projesi olması gereken `existingProjectId` projesine ekler (aksi hâlde `404`). Klasörle birlikte `201` yanıtını verir; cihaz bu `rootId` değerini zaten kaydetmişse `200` döner (durdurulmuş bir klasör yeniden etkinleşir). İlkenin izin verdiğinden fazla klasör `409 limit` yanıtını alır. |
| `GET /sources` | Sahibin eşitlenen klasörleri; projesi, durumu, geçerli nesli ve türüyle (kod, belgeler veya karma; ilk tamamlamada belirlenir) birlikte. |
| `DELETE /sources/{sourceId}` | Cihaz klasörü eşitlemeyi bırakır; bunu yalnızca klasörü eşitleyen cihaz yapabilir (aksi hâlde `409 source-taken-over`). Sunucudaki kopya **korunur** ve sahibi içinde arama yapmaya devam edebilir. `?deleteProject=true` ile klasörün dizini, bildirimleri ve yalnızca onun kullandığı içerik silinir; son klasörüyse kişisel projenin tamamı da silinir. |
| `GET /sources/{sourceId}/status` | Klasörün eşitleme durumu ve son dizinleme çalışması: `runState` (`queued`, `running`, `succeeded`, `failed`, …), `runFinishedAt`, `filesIndexed` ve `diagnosticCount`. |

Araç yalnızca klasörün görünen adını ve temizlenmiş bir Git uzak depo adresini gönderir, asla yerel bir yol göndermez. Klasör, Git modu
`ClientSync` olan ve sunucu yolu bulunmayan bir kaynak klasör olarak saklanır; ne pano ne de API ona bir sunucu yolu, bağlantı veya
depolama değişikliği ekleyebilir.

## Dizinleme {#indexing}

Bir tamamlama `ClientSourceCommitted` olayını tetikler. Bir bekleme süresinden sonra (ilkedeki saniyeler, varsayılan olarak 60; bu süre
içindeki diğer tamamlamalar tek bir çalışma başlatır), proje dizinleme koordinatörünün kendi **kişisel şeridinde** `ClientSync`
tetikleyicisiyle kuyruğa alınır: kişisel çalışmalar asla şirket projelerinin yerini almaz, aynı anda en fazla ilkedeki sayıda kişisel çalışma
yürütülür (varsayılan olarak 1) ve her biri ilkedeki CPU yüzdesiyle sınırlıdır (varsayılan olarak 50). `client-sync` bağlayıcısı tamamlanmış
nesli aracın diskinden değil, her zaman içerik deposundan okur; nesil çalışma bitene kadar sabitlenir, böylece gecelik temizlik onu kaldırmaz.

Dizinleme artımlıdır: içerik karması değişiklik belirtecidir; bu nedenle değişmemiş bir dosya atlanır, değişmiş bir dosya tek başına
yeniden dizinlenir, yeniden adlandırılmış bir dosya parçalarını korur ve bildirimden çıkarılan bir dosya dizinden çıkar. Eksik bir bildirim
çalışmayı başarısız kılar ve önceki dizin korunur. Arama, belgeler, yapay zekâ sohbeti ve MCP bir kişisel projeyi yalnızca sahibine
döndürür ([Kişisel projeler](../administration/users-and-access#personal-projects)).

## Kotalar ve geri basınç {#quotas-and-backpressure}

| Yanıt | Ne zaman |
|---|---|
| `507 quota-exceeded` | Bir oturumun (veya bir yüklemenin) eksik içeriği sahibin kotasını aşacaksa (sıkıştırılmamış bayt; ilkedeki kota, varsayılan olarak 5 GB, ya da kullanıcıya özel bir değer). Oturum iptal edilir ve klasör, bir eşitleme yeniden kotaya sığana kadar `quota-exceeded` olarak işaretlenir. |
| `507 insufficient-storage` | İçeriğin saklanması, deponun biriminde `ContextIndex:ClientAgents:MinimumFreeSpaceMb` değerinden az boş alan bırakacaksa. |
| `503 server-busy` | Birim zaten bu ayrılmış alanın altındayken yeni bir oturum açılmak istenirse (`Retry-After` ile). |
| `429 server-busy` | Aynı anda `ContextIndex:ClientAgents:MaxConcurrentUploads` değerinden fazla yükleme varsa (`Retry-After` ile). |
| `413 too-large` | Bir istek veya dosya kendi sınırını aşıyorsa (ilkedeki en büyük dosya boyutu, varsayılan olarak 50 MB). |

Her ret, bir `code` (`ClientAgentErrorCodes`) ve yararlı olduğu durumlarda `missing` ile `Retry-After` içeren bir sorun ayrıntıları yanıtıdır.

## Tarayıcıda kayıt {#browser-connect}

Tek kullanımlık bir kodla yapılan `POST /enroll` dışında bir araç, tarayıcı üzerinden de kaydolabilir (OAuth cihaz yetkilendirme
iznini örnek alır):

| Adım | İstek | Sunucunun yaptığı |
|---|---|---|
| 1. Başlatma | Cihaz adı, platform ve araç sürümüyle `POST /connect` (anonim, adres başına hız sınırlamalı) | İsteği bir yoklama sırrının (`deviceCode`) ve kısa bir kullanıcı kodunun (`XXXX-XXXX`) karmalarıyla saklar ve ikisini, onay sayfası (`/account/agent/connect?code=…`), geçerlilik sonu ve yoklama aralığıyla birlikte yanıt olarak verir. |
| 2. Onay | Kullanıcı sayfayı oturum açılmış bir tarayıcı oturumunda açar ve onaylar veya reddeder | İlkeyi, kullanıcının iznini ve cihaz sınırını kontrol eder; istek başına bir karar. |
| 3. Yoklama | `deviceCode` ile `POST /connect/poll` | `pending`, `slow-down` (çok erken yoklandı: aralık 5 saniye uzar), `denied` veya `expired`; onaydan sonra ilk yoklama cihaz belirteciyle birlikte bir kez `approved` alır, sonraki her yoklama `expired` alır. |

İstek, bir kayıt kodu kadar (ilkedeki dakikalar) geçerli kalır. Belirteç teslim sırasında oluşturulur, asla istekte saklanmaz.

## Denetim ve kullanım {#audit-and-usage}

Her oturum, asla yollarla değil, toplamlarla denetlenir: `agent.sync-started`, `agent.sync-committed` (nesil, dosyalar, baytlar; eklenen,
değiştirilen, silinen ve yeniden adlandırılan dosyalar; yüklenen baytlar), `agent.sync-rejected` ve `agent.sync-aborted`. Bir klasörün
eklenmesi ve kaldırılması, yalnızca kimliklerle, `agent.source-added` ve `agent.source-removed` olarak denetlenir. Bir oturum içindeki
içerik aktarımı (bildirimler, paketler, parçalar) tek tek denetlenmez. Kullanım `agent.sync.full`, `agent.sync.delta`, `agent.sync.conflict`,
`agent.sync.rejected.quota`, `agent.sync.rejected.policy`, `agent.source.taken-over`, `agent.source.added` ve `agent.source.removed`
olarak sayılır.

## Temizlik {#cleanup}

Gecelik bakım, bir gün boyunca hiç etkinlik görmeyen oturumların süresini doldurur (ayırdıkları alanı serbest bırakarak) ve her alanı temizler:
bir günden eski tamamlanmamış hazırlık verileri ve yüklemeler, bir dizinleme çalışması hâlâ okumuyorsa geçerli nesilden eski nesiller ve artık
hiçbir bildirimin kullanmadığı, 48 saatten eski içerik. Geçerli bildirim veya başvurduğu içerik eksik olduğunda (örneğin daha eski bir yedek geri
yüklendikten sonra), klasör `resync-required` olarak işaretlenir ve aracın bir sonraki tam eşitlemesi eksik olanı yükler. Bir kişisel projenin
silinmesi, klasörlerinin bildirimlerini ve yalnızca bu bildirimlerin kullandığı içeriği kaldırır. Temizlik `agent.blobs-collected` olarak denetlenir.

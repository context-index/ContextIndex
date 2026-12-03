---
title: "Dizinleme sorunları"
description: "Başarısız olan, hatalarla tamamlanan, takılan, kuyrukta kalan veya dosyaları atlayan dizinleme çalışmaları: nedenini nerede görebileceğiniz, kaynak politikası, Git, dosya okuma, embedding ve veritabanlarıyla ilgili her mesaj ve yapılması gerekenler."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Bir dizinleme çalışması projenin kaynak klasörlerini okur, değişen dosyaları analiz eder, ilişkileri bağlar ve embedding'leri hesaplar. Bu
sayfa, bir çalışmanın neden beklediğiniz sonucu vermediğini nasıl öğrenebileceğinizi ve her mesajın ne anlama geldiğini açıklar.

## Nereye bakmalısınız {#where-to-look}

| Yer | Gösterdikleri |
|---|---|
| **İzleme → Dizinleme İşleri** | <span class="ci-ui" data-key="IndexingNow">Şu anda dizinleniyor</span> (canlı ilerleme: dosyalar, embedding'ler, hatalar), <span class="ci-ui" data-key="ProjectStatus">Proje durumu</span>, <span class="ci-ui" data-key="RunHistory">Kuyruk ve çalışma geçmişi</span> (<span class="ci-ui" data-key="RunHistoryHint">Tanılamasını görmek için bir çalışmaya tıklayın.</span>) ve <span class="ci-ui" data-key="DiagnosticsTitle">Dizinleme tanılaması</span>. |
| Proje sayfası | <span class="ci-ui" data-key="RecentRuns">Son çalışmalar</span>, <span class="ci-ui" data-key="IndexNow">Şimdi dizinle</span>, <span class="ci-ui" data-key="FullRebuild">Tam yeniden oluşturma</span>, klasörlerle ilgili uyarılar. |
| Genel Bakış | <span class="ci-ui">Son dizinleme çalışması başarısız oldu · …</span>, <span class="ci-ui">… dosya başarısız · …</span>, <span class="ci-ui">'…' henüz dizinlenmedi</span>, <span class="ci-ui">… parça embedding bekliyor</span> gibi dikkat gerektiren öğeler ve <span class="ci-ui" data-key="OpenJobAndRetry">İşi aç ve yeniden dene</span>. |
| Bildirimler | <span class="ci-ui">Dizinleme başarısız oldu: …</span>, <span class="ci-ui">…: … dosya dizinlenemedi</span>, <span class="ci-ui">Dizin güncel değil: …</span>, <span class="ci-ui">Embedding modeli kullanılamıyor: '…'</span>. |
| Sunucu günlüğü | Dosya izleyicisi sorunları, Git'in kullanılabilirliği ve belirli bir çalışmaya bağlı olmayan diğer her şey. |

:::tip[Bilgi düzeyindeki tanılama kayıtları varsayılan olarak gizlidir]

Tanılama listesinde başlangıçta <span class="ci-ui" data-key="MinimumSeverity">Minimum önem düzeyi</span> = uyarı olarak ayarlanmıştır. Atlanan dosyalar (ikili, oluşturulmuş) *bilgi*
düzeyinde tanılama kayıtlarıdır: geçmişten bir çalışma seçin (liste bu durumda bilgi düzeyine geçer) veya minimum önem düzeyini
<span class="ci-ui" data-key="SeverityInfo">Bilgi</span> olarak ayarlayın.

:::

## Çalışma durumları {#run-statuses}

| Durum | Anlamı | Yapılması gereken |
|---|---|---|
| <span class="ci-ui" data-key="JobQueued">Kuyrukta</span> | Bekliyor: aynı projenin başka bir çalışması var, aynı anda çok fazla çalışma yürütülüyor veya başka bir işlem projeyi dizinliyor. | Bekleyin. [Kuyrukta kalıyor](#stays-queued) bölümüne bakın. |
| <span class="ci-ui" data-key="DeletionRunning">Sürüyor</span> | Devam ediyor; aşama, hangi adımda olduğunu gösterir: <span class="ci-ui" data-key="Phase_scanning">Taranıyor</span>, <span class="ci-ui" data-key="Phase_indexing">Dosyalar dizinleniyor</span>, <span class="ci-ui" data-key="Phase_analyzing-corpus">Kod analiz ediliyor</span>, <span class="ci-ui" data-key="PhaseLinkMs">Bağlama</span>, <span class="ci-ui" data-key="LuEmbedding">Vektör hesaplıyor</span>. | – |
| <span class="ci-ui" data-key="RunStatus_Succeeded">Başarılı</span> | Her şey okundu; uyarılar olabilir. | – |
| <span class="ci-ui" data-key="RunStatus_CompletedWithErrors">Hatalarla tamamlandı</span> | Projede arama yapılabilir, ancak en az bir dosya veya klasör işlenemedi. Kaynak politikası tarafından reddedilen veya diskte bulunmayan bir klasör de bu duruma yol açar; çoğu zaman *0 başarısız* dosya gösterilir. | Çalışmanın tanılama kayıtlarını açın; başarısız dosyalar bir sonraki çalışmada yeniden denenir. |
| <span class="ci-ui" data-key="AccelerationState_failed">Başarısız</span> | Çalışma bir hatayla durdu (çalışmanın hatası olarak ve *run* aşamasının tanılama kaydı olarak gösterilir). | Hatayı okuyun; düzeltin; <span class="ci-ui" data-key="IndexNow">Şimdi dizinle</span> seçeneğini kullanın. |
| <span class="ci-ui" data-key="CloudDownloadStatus_cancelled">İptal edildi</span> | Bir kullanıcı tarafından (*Cancelled.* veya kuyruktaki bir çalışma için *Cancelled before start.*) ya da proje silindiği için iptal edildi. | – |
| <span class="ci-ui" data-key="ChatStatusInterrupted">Kesildi</span> | ContextIndex çalışma sırasında durdu (*Interrupted by an application restart.*). | Bir şey yapmanız gerekmez: bir sonraki çalışma artımlı olarak devam eder; <span class="ci-ui" data-key="IndexOnStartup">Başlangıçta dizinle</span> etkinse kendiliğinden başlar. |

Bir çalışmanın özeti örneğin şöyle görünür: `12 added, 3 changed, 0 renamed, 1 deleted, 5,402 unchanged, 0 failed; 17 unresolved
relations; 340 chunks embedded` (embedding'ler hâlâ eksikse `, … pending` eklenir).

## Dizinlenmeyen klasörler {#folders-that-are-not-indexed}

### Kaynak politikası {#the-source-policy}

Her çalışma, her klasörü sunucunun kaynak politikasına göre kontrol eder. Politikayı ihlal eden klasör atlanır, mevcut dizini korunur ve
çalışma bir hata bildirir:

`Folder '<name>' is not indexed: <reason>`

| Neden | Sebep | Çözüm |
|---|---|---|
| *the folder overlaps the ContextIndex data directory, which is never indexed.* | Klasör, veri dizininin kendisi, onun içinde bir klasör veya onun üst klasörlerinden biridir. | Veri dizininin dışında bir klasör seçin. |
| *the folder overlaps a protected location of the ContextIndex installation, which is never indexed.* | Program klasörü, veri dizini dışındaki bir veritabanı, yedekler veya sertifikalar. | Başka bir klasör seçin. |
| *central deployments index only folders under ContextIndex:AllowedSourceRoots, and no roots are configured.* | Kaynak kökleri yapılandırılmamış Merkezi mod. | Bir yönetici `ContextIndex:AllowedSourceRoots` ayarını yapılandırır ve sunucuyu yeniden başlatır. |
| *the folder is not inside an allowed source root (ContextIndex:AllowedSourceRoots).* | Klasör, yapılandırılmış köklerin hiçbirinin içinde değildir. | Bir kök ekleyip (örneğin `ContextIndex__AllowedSourceRoots__1=/srv/docs`) yeniden başlatın veya klasörü taşıyın. |
| *the folder is a link whose target is outside the allowed source roots (ContextIndex:AllowedSourceRoots).* | Bir sembolik bağlantı veya birleşim noktası köklerin dışına işaret ediyor. | Hedefi bir kökün içinde kaydedin veya hedefi kök olarak ekleyin. |
| *network (UNC) paths are only accepted under an explicitly allowed UNC root (ContextIndex:AllowedSourceRoots).* | Eşleşen bir kökü olmayan `\\server\share\…` yolu. | Paylaşımı kök olarak ekleyin (`ContextIndex__AllowedSourceRoots__2=\\fileserver\docs`). |
| *the folder is not on a local fixed drive and no source roots (ContextIndex:AllowedSourceRoots) are configured.* | Windows, Yerel mod: bir ağ sürücüsü, optik sürücü veya bilinmeyen sürücü. | Sürücüyü veya klasörü kök olarak ekleyin ya da kaynakları yerel bir sürücüye kopyalayın. |
| *the remote host is not allowed (ContextIndex:Git:AllowedRemoteHosts).* | Listede bulunmayan bir ana bilgisayardaki uzak yansı. | Ana bilgisayarı `ContextIndex:Git:AllowedRemoteHosts` ayarına ekleyin. |
| *device paths (\\?\…, \\.\…) are not accepted. …* | Bir Windows cihaz yolu. | Bir sürücü yolu (`C:\…`) veya UNC yolu girin. |
| *the path cannot be resolved by the server: a symbolic link or junction in it is broken or not accessible. …* | Yolda bozuk bir bağlantı var. | Bağlantıyı düzeltin veya hedefini doğrudan kaydedin. |

Kökler başlangıçta okunur: değiştirdikten sonra yeniden başlatın. **Yönetim → Tanılama → Kaynak klasör politikası**, politikayı ihlal eden
her kayıtlı klasörü (<span class="ci-ui">Kayıtlı … klasör kaynak politikasını ihlal ediyor ve dizinlenmiyor</span>), ona izin verecek yapılandırma girdisiyle birlikte listeler. Hiçbir yapılandırmanın izin veremeyeceği konumlarda
<span class="ci-ui" data-key="SourcePolicyNotFixable">Yapılandırma bu konuma izin veremez: klasör yolunu değiştirin veya klasörü kaldırın.</span> mesajı gösterilir.

### Klasör eksik veya okunamıyor {#the-folder-is-missing-or-unreadable}

| Mesaj | Sebep | Çözüm |
|---|---|---|
| `No source connector can read folder '<name>'.` | Klasör artık sunucuda yoktur (silinmiş, yeniden adlandırılmış, sürücü veya paylaşım bağlanmamış, Docker birimi bağlanmamış) ya da Git modu Git gerektiriyordur ve Git yüklü değildir. | Klasörü geri yükleyin veya bağlayın, yolunu düzeltin ya da Git'i yükleyin. Klasörün mevcut dizini korunur. |
| `Scanning '<name>' failed after <n> attempt(s): <message>` | Yeniden denemelerden sonra (varsayılan 3) klasörün içeriği listelenemedi. | İç mesajı okuyun (aşağıda). |
| `Cannot read directory '<path>': Access to the path '…' is denied.` (uyarı) | Bir alt klasör için okuma izni yok. | ContextIndex'i çalıştıran hesaba okuma erişimi verin. Tarama tamamlanmamışken eksik dosyalar dizinden **kaldırılmaz**: `The scan was incomplete; <n> missing file(s) were kept in the index for safety.` |
| `Could not read file: …` (hata, deneme sayısıyla birlikte) | Bir dosya okunamadı; örneğin başka bir program tarafından kilitlenmiş olabilir veya izin olmayabilir. Önceki sürümünde arama yapılmaya devam edilebilir. | İzni düzeltin; bir sonraki çalışma dosyayı yeniden dener. |
| `The project has no enabled source folders.` | Tüm klasörler devre dışıdır veya hiç klasör yoktur. | Bir klasör ekleyin veya etkinleştirin (<span class="ci-ui" data-key="NoFoldersHint">Bu projeyi dizinlemek için en az bir kaynak klasör ekleyin.</span>). |

Bir klasör kaydedilirken yol kontrol edilir: <span class="ci-msg" data-key="SourcePathDoesNotExist">Klasör mevcut değil veya sunucu tarafından erişilemiyor.</span>
Yolun **sunucuda** olduğunu unutmayın (Docker'da: kapsayıcı içindeki yol, `/sources/...`). ContextIndex, kaydetmeden önce klasörü
taramaz: <span class="ci-ui" data-key="NoDryRunHint">ContextIndex, kaydetmeden önce klasörleri taramaz: dosya sayıları, atlanan dosyalar ve hatalar ilk dizinleme çalışmasında raporlanır.</span>

### Git {#git}

| Mesaj | Sebep | Çözüm |
|---|---|---|
| `Git is not installed or not on PATH.` veya günlükte `Git is not available; Git-aware indexing falls back to file-system enumeration.` | Git eksik. Çalışma ağacı klasörleri normal klasörler olarak okunur; Git ref'i veya uzak yansısı olan klasörler okunamaz. | Git'i yükleyin ve ContextIndex'i çalıştıran hesabın `PATH` değişkenine ekleyin (hizmetler ve başlatma aracıları için de geçerlidir). |
| Bir depo için dal, commit veya commit edilmemiş değişiklik göstergeleri yok | Git, başka bir kullanıcıya ait olduğu için depoyu reddeder (*dubious ownership*); klasör normal dosyalar olarak okunur. | ContextIndex'i deponun sahibi olarak çalıştırın veya güvenilir depolar için `CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES=true` ayarını yapın. |
| `Git ref '<ref>' was not found: …` | Dal, etiket veya commit yoktur (ya da Git depoyu reddetmiştir; yukarıya bakın). | Ref'i düzeltin; depoya getirin. |
| `'<path>' is no longer a Git working tree.` | `.git` klasörü kaldırılmış veya taşınmış. | Depoyu düzeltin veya Git modunu <span class="ci-ui" data-key="GitModeNone">Yalnızca dosya sistemi</span> olarak ayarlayın. |
| `Cloning the remote mirror failed: …` | URL yanlış, ağ bağlantısı yok veya kimlik doğrulama başarısız oldu. ContextIndex hiçbir zaman kimlik bilgisi istemez (istem göstermez, SSH aracısı kullanmaz). | İçinde kimlik bilgileri bulunmayan bir URL kullanın, `ContextIndex:Git:SshCommand` ayarıyla bir SSH anahtarı yapılandırın (örneğin `ssh -i /keys/deploy -o IdentitiesOnly=yes -o BatchMode=yes`) ve ana bilgisayara izin verin. |
| `Fetching the remote mirror failed; indexing the last fetched state: …` (uyarı) | Uzak depoya bu kez ulaşılamadı. | Son getirilen durum dizinlenir; ağı veya kimlik bilgilerini düzeltin. |
| `git … exceeded <n> s.` | Git işlemi 5 dakikadan (listeleme) veya 30 dakikadan (klonlama ya da getirme) uzun sürdü. | Depoyu ve ağı kontrol edin; çok büyük depolarda ilk klonlamayı elle yapmanız gerekebilir. |
| `Skipped: the project mixes worktrees or branches of one Git repository, which this server blocks.` | İki klasör aynı deponun farklı çalışma ağaçları veya dallarıdır ve <span class="ci-ui" data-key="WorktreeMixingPolicy">Bir projede tek bir deponun çalışma ağaçlarını/dallarını karıştırma</span> ayarı bunu engeller (Merkezi modda varsayılan). | Her çalışma ağacını ayrı bir projeye yerleştirin, diğer dalı anlık görüntü olarak dizinleyin (Git modu <span class="ci-ui" data-key="GitModeRef">Dal / etiket / commit</span>) veya bir klasörü devre dışı bırakın. |

## Dizinde eksik olan dosyalar {#files-that-are-missing-from-the-index}

Çoğu hariç tutma işlemi kasıtlıdır ve mesaj gösterilmez. Şu sırayla kontrol edin:

| Neden | Ayrıntılar | Değiştirilecek ayar |
|---|---|---|
| Uzantı dahil değil | Dokümantasyon klasörleri: `.md .markdown .txt .html .htm .mmd .mermaid .svg` ve `.sql`. Kod klasörleri: desteklenen dillerin kod ve yapılandırma uzantıları ile `.md .markdown .txt`. `.xml`, `.pdf`, `.docx`, `.rst` ve `.adoc` varsayılan olarak dahil değildir. Klasörün kendi <span class="ci-ui" data-key="IncludeExtensions">Dahil edilecek uzantılar</span> listesi, varsayılanların tamamen yerini alır. | Yönetim → Ayarlar: <span class="ci-ui" data-key="DocumentationExtensions">Dokümantasyon dosyası uzantıları</span>, <span class="ci-ui" data-key="CodeExtensions">Kod dosyası uzantıları</span>; klasörün listesi veya <span class="ci-ui" data-key="KindMixed">Karma</span> klasör türü. |
| Bir hariç tutma deseni eşleşiyor | <span class="ci-ui" data-key="GlobalExcludePatterns">Genel hariç tutma desenleri</span>, `.git/ .vs/ .idea/ .vscode/ bin/ obj/ node_modules/ build/ dist/ out/ target/ coverage/ vendor/ .venv/ __pycache__/` ve diğer yolların yanı sıra oluşturulmuş dosyaları ve kilit dosyalarını (`*.min.js`, `*.g.cs`, `*.Designer.cs`, `*.lock`, `package-lock.json`, `go.sum`, …) hariç tutar. | Ayarlar altında deseni kaldırın veya klasörün <span class="ci-ui" data-key="ExcludePatterns">Hariç tutma desenleri</span> listesini kontrol edin. |
| `.gitignore` | <span class="ci-ui" data-key="RespectGitIgnore">.gitignore dosyasına uy</span> etkin olduğunda (varsayılan olarak açık), Git tarafından yok sayılan dosyalar dizinlenmez. İzlenen dosyalar, `.gitignore` desenleriyle eşleşseler bile dizinlenir. | Yok sayılan dosyalara ihtiyacınız varsa klasör için bu seçeneği kapatın. |
| Çok büyük | Geçerli <span class="ci-ui" data-key="MaxFileSizeKb">Maksimum dosya boyutu (KB)</span> değerinden (klasörünki, yoksa projeninki, yoksa 256 MB'lık sunucu varsayılanı; en fazla 4 GB) büyük dosyalar atlanır ve bildirilir: *Skipped: … is larger than the maximum file size of …* uyarı düzeyinde tanılama kaydı ve çalışma sayfasında ile projenin kalite sekmesinde <span class="ci-ui" data-key="FileLimitsTitle">Atlanan ve sınırlanan dosyalar</span> altında bir giriş. Büyüyerek sınırı aşan bir dosya, bir sonraki çalışmada dizinden kaldırılır. | Klasörün yanındaki <span class="ci-ui">Yükselt: …</span> (tek tıklama, denetim kaydına yazılır) ya da proje sayfasındaki ve Ayarlar altındaki sınırlar. Bkz. [Büyük dosyalar](../user-guide/large-files.md). |
| Gizli bilgiler içeren bir dosya | `.env` ve `.env.*` (`.env.example` gibi şablonlar hariç), anahtarlar ve sertifikalar (`.pem`, `.key`, `.pfx`, `.p12`, …), kimlik bilgisi dosyaları (`credentials.json`, `.npmrc`, `.pypirc`, `nuget.config`, `kubeconfig`, …), `.ssh/ .gnupg/ .aws/ .azure/ .kube/ .m2/` altındaki her şey ve adında *secret* bulunan yapılandırma dosyaları **asla** dizinlenmez. | Tasarım gereği yapılandırılamaz. |
| İkili veya oluşturulmuş | *Skipped binary file.* (başlangıçta bir NUL baytı veya çok sayıda kontrol karakteri) ve *Skipped generated file.* (`<auto-generated`, `@generated`, `Code generated by`, `DO NOT EDIT` gibi işaretler) bilgi düzeyinde tanılama kayıtlarıdır ve nedenleriyle <span class="ci-ui" data-key="FileLimitsTitle">Atlanan ve sınırlanan dosyalar</span> altında listelenir. Tür boyuta göre değil, her zaman içeriğe göre algılanır. | Yapılandırılamaz. |
| Bir sembolik bağlantı | Klasör içindeki bağlantılar ve yeniden ayrıştırma noktaları izlenmez. Git alt modülleri atlanır. | Bağlantı hedefini veya alt modülü ayrı bir klasör olarak kaydedin. |
| Henüz dizinlenmedi | Zamanlama <span class="ci-ui" data-key="IndexingModeManual">Manuel</span> olarak ayarlanmıştır veya bir sonraki aralık henüz gelmemiştir. | <span class="ci-ui" data-key="IndexNow">Şimdi dizinle</span>. |

Geçerli UTF-8 olmayan metin dosyaları Windows-1252 olarak okunur ve *Kodlama* nedeniyle listelenir. Çok fazla veya geçersiz desen olması şu şekilde bildirilir:
`Invalid pattern '<pattern>': <reason>`.

## Anlamsal arama yeni bir şey bulamıyor {#semantic-search-finds-nothing-new}

Embedding'ler, dosyalar dizinlendikten sonra hesaplanır. Bu aşamadaki sorunlar çalışmanın başarısız olmasına yol açmaz; anahtar kelime araması çalışır ve parçalar
*beklemede* kalır:

| Mesaj (tanılama kaydı veya bildirim) | Sebep | Çözüm |
|---|---|---|
| `Semantic search is disabled for this project (no embedding profile).` | Projenin embedding profili yok. | Proje için bir profil seçin. |
| `Embedding model unavailable: Model files for '<model>' are not installed. …` | Model hiç indirilmemiş veya silinmiş. | Yapay zekâ → Modeller ve Embedding'ler altında veya `contextindex models download <model>` komutuyla indirin. İndirme tamamlandıktan sonra projeler otomatik olarak yeniden dizinlenir. |
| `Embedding failed: …` | Model bir grubu işlerken başarısız oldu (örneğin bellek yetersizliği). | Mesajı okuyun; diğer yükleri azaltın; yeniden dizinleyin. |
| `<endpoint> is not reachable or the model '<model>' is not available: …` | Harici bir embedding sunucusu (Ollama veya OpenAI uyumlu) çalışmıyor. | Sunucuyu başlatın veya profili değiştirin. |
| <span class="ci-ui">Embedding modeli kullanılamıyor: '…'</span>: *Anlamsal arama anahtar kelime aramasına geri döner ve yeni parçalar için embedding oluşturulmaz.* | Aynı durumun bildirim olarak gösterimi. | Yukarıdaki gibi. |

Bir projenin modelini veya profilini değiştirmek, bir sonraki çalışmada tüm projenin embedding'lerini yeniden oluşturur (<span class="ci-ui" data-key="EmbeddingProfileHint">Modeli değiştirmek, bir sonraki dizinleme çalışmasında projenin embedding'lerini yeniden oluşturur.</span>); farklı modellerin vektörleri asla karıştırılmaz.

## Kuyrukta kalıyor {#stays-queued}

| Sebep | Nasıl anlaşılır | Çözüm |
|---|---|---|
| Başka bir işlem projeyi dizinliyor | CLI (`contextindex index`) veya aynı veri dizinini kullanan başka bir web sunucusu projenin kilidini tutuyor. Çalışma bekler ve her 15 saniyede bir yeniden dener (günlük: `Project … is being indexed by another process; run … waits`). | Diğer işlemi bekleyin veya durdurun. |
| Aynı anda çok fazla çalışma yürütülüyor | Yalnızca sınırlı sayıda proje paralel olarak dizinlenir (`ContextIndex:Monitoring:Budgets:MaxConcurrentIndexingRuns`). | Bekleyin veya sınırı yükseltin. |
| `locks` klasörüne yazılamıyor | Çalışma, kilit başka bir işlem tarafından tutuluyormuş gibi süresiz bekler. | Hesaba `<data>/locks` klasörü için yazma erişimi verin. |

Kilit, `<data>/locks` klasöründe her proje için ayrı bir dosyadır. İşletim sistemi işlem sona erdiğinde kilidi serbest bırakır; bu nedenle çöken bir işlem
arkasında geçersiz bir kilit bırakmaz.

## Bir çalışma çok uzun sürüyor veya takılmış görünüyor {#a-run-takes-very-long-or-seems-to-hang}

Çalışmanın tamamı için süre sınırı yoktur, ancak bölümleri sınırlıdır: bir analizci dosya başına 60 saniyeden sonra durur
(`Analyzer '<id>' timed out after 60 s.`) ve art arda 25 başarısızlıktan sonra çalışma boyunca duraklatılır
(`Analyzer '<id>' is disabled for this run after repeated failures.`, <span class="ci-ui" data-key="CircuitOpen">Duraklatıldı (tekrarlanan hatalar)</span> olarak gösterilir);
Git komutları 5 veya 30 dakika sonra durur.

- **Büyük bir deponun ilk çalışması** birkaç dakika sürer (ölçülen: embedding'ler olmadan 5.500 dosya için yaklaşık 3 dakika); buna
  embedding hesaplama süresi eklenir. Sonraki çalışmalar yalnızca değişiklikleri okur.
- **CPU sınırı**: dizinleme en fazla <span class="ci-ui" data-key="IndexingMaxCpuPercent">Dizinleme CPU sınırı</span> kadar kaynak kullanır (varsayılan olarak işlemci iş parçacıklarının %50'si,
  Yönetim → Ayarlar). Üzerinde çalışmadığınız bir makinede daha hızlı dizinleme için bu değeri yükseltin.
- **Büyük C# çözümleri**: çok büyük C# kodu yalnızca sözdizimi bakımından analiz edilir (`C# corpus too large for semantic analysis …`); bu daha hızlıdır.
- Bir çalışmayı çalışma geçmişindeki <span class="ci-ui" data-key="CancelRun">Çalışmayı iptal et</span> seçeneğiyle **iptal edin**; çalışma bir sonraki dosyada durur.

## Bağlantılı bir projeye ilişkiler eksik {#linked-project-relations}

Bir çözümleyici eklentisi bağlantılı bir projeye ilişkiler oluşturabilir. Oluşturamadığında nedeni çalıştırmanın tanılamalarında yazar
([atılan ilişkiler](../developer-guide/analyzers#dropped-relations)):

| Tanılama | Neden | Çözüm |
|---|---|---|
| <span class="ci-msg" data-key="Svc_RelationTargetProjectRejected">Hedef projenin '…' kimliği geçersiz olduğu veya hedef proje kaynak projeye doğrudan bağlı olmadığı için ilişki atlandı.</span> | Çözümleyici bu projeye bağlı olmayan bir proje belirtti. | Projeyi bağlayın veya çözümleyiciyi düzeltin. |
| <span class="ci-msg" data-key="Svc_RelationsDroppedTargetMissing">… ilişki atıldı: hedef anahtar bağlı projede yok.</span> <span class="ci-msg" data-key="Svc_RelationsDroppedTargetMissingBy">'…' tarafından üretilen … ilişki atıldı: hedef anahtar bağlı projede yok.</span> | Bağlantılı projede anahtar yok veya proje henüz dizine alınmadı. | Bağlantılı projeyi dizine alın, ardından bunu yeniden dizine alın. |

## Veritabanları {#databases}

| Mesaj | Sebep | Çözüm |
|---|---|---|
| `SqliteException: SQLite Error 13: 'database or disk is full'.` | Veri dizininin bulunduğu sürücü dolu. | Yer açın (`<data>/backups` klasöründeki eski yedekler hiçbir zaman otomatik olarak silinmez). |
| `SQLite Error 5: 'database is locked'.` | Başka bir program veritabanı dosyasını kullanıyor (yedekleme aracı, virüs tarayıcısı, eşitleme istemcisi). | Veri dizinini bu tür programların kapsamından çıkarın. |
| `The PostgreSQL knowledge database of project '<id>' is unavailable. It was not replaced by another database; check the database server and the connection profile.` | PostgreSQL sunucusuna ulaşılamıyor veya kaydedilmiş bağlantı yanlış. | [PostgreSQL bağlantı denetimleri başarısız oluyor](./postgresql-connection). |
| `The PostgreSQL database of project '<id>' cannot be opened: no PostgreSQL connection profile is configured.` | Veritabanı bağlantıları altındaki bağlantı kaldırılmış. | Yeniden kaydedin. |
| `Too many PostgreSQL project databases are in use at the same time; try again shortly (ContextIndex:Storage:PostgresMaxOpenDatabases).` | Tüm veritabanı yuvaları bir dakika boyunca meşguldü. | Yeniden deneyin; [bağlantı bütçesi](../installation/postgresql#the-connection-budget) dahilinde sınırı yükseltin. |
| `The knowledge database <db> has schema version <n>, written by a newer ContextIndex version; …` | Proje veritabanı daha yeni bir sürüm tarafından yükseltilmiş. | Daha yeni sürümü yeniden kullanın veya yedeği geri yükleyin. |
| `… needs an upgrade to version <n>. This process does not upgrade databases: start the web host or run 'contextindex migrate'.` | CLI eski bir proje veritabanı buldu. | Web sunucusunu bir kez başlatın veya `contextindex migrate` komutunu çalıştırın. |

## CLI: `contextindex index` {#the-cli-contextindex-index}

| Çıktı | Çıkış kodu | Anlamı |
|---|---|---|
| `Indexing <id>...` ardından `<id>: Succeeded — …` | 0 | Tamamlandı (`CompletedWithErrors` durumunda da çıkış kodu 0 olur). |
| `<id>: the project is being indexed by another process (e.g. the ContextIndex web host); try again later.` | 1 | Web sunucusu şu anda projeyi dizinliyor; diğer projeler devam eder. |
| `<id>: Failed — …` veya `Cancelled` | 1 | Mesaja bakın. |
| `error: No projects to index. Create one with 'contextindex projects add'.` | 2 | Bu veri dizininde (etkin) proje yok: `--data` / `ContextIndex__DataDirectory` değerlerini kontrol edin. |
| `error: …` | 2 | Bir yapılandırma veya veritabanı hatası; örneğin eski bir şema (`contextindex migrate` komutunu çalıştırın). |

CLI çalışmaları, web arayüzünün çalışma geçmişinde görünür, ancak canlı ilerleme gösterilmez. Web sunucusu bir CLI çalışması hâlâ
devam ederken başlarsa bu çalışmayı Kesintiye uğradı olarak işaretler.

## İzleme modu tepki vermiyor {#watch-mode-does-not-react}

- Yalnızca Git modu Otomatik, Çalışma ağacı veya Yalnızca dosya sistemi olan klasörler izlenir; **Git ref'leri ve uzak yansılar asla izlenmez**
  (belirlenen aralığa göre işlenirler).
- `.git/` altındaki değişiklikler ve dahil edilmeyen uzantılara sahip dosyalar yok sayılır.
- İzlenemeyen bir klasör proje sayfasında gösterilir ve bir bildirim oluşturur; [aşağıya](#watch-failed) bakın.
- Windows ve macOS üzerindeki ağ sürücüleri ve Docker bağlama noktaları değişiklik olaylarını iletmeyebilir. Bu durumlarda Aralık modunu kullanın.

### Değişiklikleri izleme başarısız oldu {#watch-failed}

İzleme modundaki bir projede izlenemeyen veya izleyicisi bir hatayla duran bir klasör artık fark edilmeden kalmaz (önceki
sürümler bunu yalnızca günlüğe yazıyordu ve değişikliklerin dizinlenmesi sessizce duruyordu):

- **Proje sayfası**, <span class="ci-ui" data-key="WatchProblemTitle">Değişiklikler izlenmiyor.</span> uyarısını nedeniyle birlikte gösterir; örneğin
  <span class="ci-msg">'…' klasöründeki değişiklikler izlenemiyor: işletim sisteminin dosya izleme sınırına ulaşıldı (Linux: fs.inotify.max_user_watches ve fs.inotify.max_user_instances değerlerini artırın). İzlenene kadar değişiklikler elle başlatılan çalışmalarla dizinlenir.</span> veya
  işletim sisteminin hatasıyla birlikte <span class="ci-msg">'…' klasöründeki değişiklikler izlenemiyor: …</span> ve <span class="ci-msg">'…' klasöründeki değişikliklerin izlenmesi durdu: …</span>.
- **Bildirim** <span class="ci-ui">Değişiklik izleme başarısız oldu: …</span> (tür `indexing.watch_failed`, uyarı, projenin
  okuyucularına): <span class="ci-ui">… Proje izleme modunda: izleme yeniden çalışana kadar değişiklikleri almak için dizinlemeyi elle başlatın.</span> Klasör yeniden izlenmeye başlandığında kendiliğinden çözümlenir.
- Duran bir izleyici, bir sonraki zamanlayıcı döngüsünde yeniden kurulur; böylece geçici bir sorun kendiliğinden giderilir.

O zamana kadar çalışmaları elle başlatın (<span class="ci-ui" data-key="IndexNow">Şimdi dizinle</span>) veya projeyi *Aralık* moduna geçirin. **Linux** üzerinde
büyük depolarda yaygın neden, çekirdeğin inotify sınırıdır: izlenen her klasör bir izleme kaydı, izleme yapan her işlem ise bir
örnek gerektirir. Sınırları kontrol edin ve yükseltin (root olarak):

```bash
sysctl fs.inotify.max_user_watches fs.inotify.max_user_instances      # the current values
sudo sysctl -w fs.inotify.max_user_watches=524288 fs.inotify.max_user_instances=512
printf 'fs.inotify.max_user_watches=524288\nfs.inotify.max_user_instances=512\n' | sudo tee /etc/sysctl.d/90-contextindex.conf
```

Sınırlar kullanıcı başına uygulanır; bu nedenle hizmet kullanıcısı ve aynı kullanıcının diğer programları (IDE'ler, dosya eşitleme araçları) bu sınırları paylaşır. Kapsayıcı içinde
ana makinenin sınırları geçerlidir.

## Güncel olmayan bir dizin {#a-stale-index}

<span class="ci-ui">Dizin güncel değil: …</span>: Manuel olmayan bir projede 72 saatten uzun süredir (yapılandırılabilir)
başarılı çalışma yoktur. <span class="ci-ui">'…' güncel olmayabilir</span> başlığı, kaynakların son başarılı dizinlemeden sonra değiştiği anlamına gelir. Nedenini öğrenmek için
projenin son çalışmalarına bakın.

## İlgili sayfalar {#related-pages}

- [Dizinleme işleri](../user-guide/indexing-jobs)
- [Projeler](../user-guide/projects)
- [Ayarlar](../administration/settings)
- [GPU kullanılmıyor](./gpu-not-used), [PostgreSQL bağlantı denetimleri başarısız oluyor](./postgresql-connection)

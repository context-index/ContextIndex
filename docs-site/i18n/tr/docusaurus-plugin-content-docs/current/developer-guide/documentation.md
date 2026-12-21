---
title: "Belgeler ve ekran görüntüleri"
description: "Bu belge sitesinin nasıl derlendiği, yazıldığı ve çevrildiği, Screenshot bileşeninin numaralarını nasıl denetlediği ve ekran görüntüsü oluşturucusunun sitenin ve README'nin görsellerini gerçek uygulamadan nasıl oluşturduğu."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Bu site deponun bir parçasıdır: sayfalar, ekran görüntüleri ve bunları oluşturan araç kodla birlikte sürümlenir; böylece bir ekrandaki
değişiklik ile belgelerindeki değişiklik tek bir çekme isteğinde yer alabilir. Bu sayfa, bileşenlerin nasıl çalıştığını açıklar. Yazarlar
için kısa sürüm `docs-site/README.md` dosyasındadır.

## Site {#the-site}

| Öğe | Ayrıntılar |
|---|---|
| Oluşturucu | `docs-site/` içinde TypeScript ile [Docusaurus](https://docusaurus.io/) 3. Sürümler tam olarak sabitlenir (`.npmrc` dosyasında `save-exact=true` bulunur) ve `package-lock.json` ile birlikte commit edilir. |
| Node.js | 20 veya üzeri (`package.json` dosyasındaki `engines`; geliştirme için Node 24 kullanılır). Site, deponun Node gerektiren tek bölümüdür. |
| Diller | Ürünün dokuz dili (`docusaurus.config.ts` dosyasındaki `LOCALES`): kaynak dil İngilizcedir, Arapça sağdan sola yazılır. |
| Çevrimdışı | Site üçüncü taraflardan yazı tipi, betik veya arama hizmeti yüklemez; yalnızca ekran görüntüleri GitHub'daki herkese açık depolarından gelir (bkz. [Görsellerin bulunduğu yer](#where-the-images-live)). Yazı tipleri ürünün kendi dosyalarıdır (derleme sırasında `src/ContextIndex.Web/wwwroot/fonts` konumundan paketlenir), arama siteyle birlikte oluşturulan yerel bir dizindir ([@easyops-cn/docusaurus-search-local](https://github.com/easyops-cn/docusaurus-search-local)), analiz takibi yoktur. |
| Dizinleme | Site önizleme aşamasındayken `noIndex: true` kullanılır: arama motorlarından siteyi dizine eklememeleri istenir. |
| Katılık | `onBrokenLinks`, `onBrokenAnchors`, `onDuplicateRoutes` ile Markdown bağlantı ve görsel kancalarının tümü `throw` olarak ayarlanır: bozuk bir bağlantı veya çapa derlemenin başarısız olmasına neden olur. |

### Komutlar {#commands}

```bash
cd docs-site
npm ci                            # once, and after package-lock.json changes
npm run start                     # English at http://127.0.0.1:3000/, reloads on every change
npm run start -- --locale ar      # one other language (de, fr, es, it, pt, tr, el, ar)
npm run build -- --locale en      # build English only: fast, and checks every link
npm run build                     # all nine languages into docs-site/build
npm run serve                     # serve the build with the language switcher at http://127.0.0.1:3000/
npm run typecheck                 # TypeScript check of the configuration and components
```

Geliştirme sunucusu aynı anda tek bir dil gösterir; derlenen site ise tüm dilleri içerir (Almanca `/de/`, Arapça `/ar/` konumunda …). Her
commit öncesinde `npm run build -- --locale en` komutunu, çekme isteği öncesinde ise tam derleme için `npm run build` komutunu çalıştırın.

### Yapılandırma {#configuration}

`docs-site/docusaurus.config.ts` dosyasının başında:

| Ayar | Anlamı |
|---|---|
| `LICENSE_URL` | Üst bilgi ve alt bilgideki **Lisans** bağlantısının hedefi: yayımlanan lisans metni, `https://github.com/context-index/ContextIndex/blob/main/LICENSE.md` (CISAL 1.1). |
| `SITE_URL` | Sitenin herkese açık URL'si, `https://docs.contextindex.ch` (GitHub Pages); başka bir dağıtım için ortam değişkeni `DOCS_URL`. |
| `BASE_URL` | Temel yol, `/` (site `https://docs.contextindex.ch/` adresindedir); ortam değişkeni `DOCS_BASE_URL`. |
| `LOCALES` | Diller; `localeConfigs` etiketlerini, HTML dilini (Almanca için `de-CH`) ve yönünü (Arapça için `rtl`) ayarlar. |

### Yapı {#structure}

| Yol | İçerik |
|---|---|
| `docs/` | İngilizce sayfalar, her bölüm için bir klasör: `getting-started`, `installation`, `user-guide`, `administration`, `plugins`, `developer-guide`, `cli`, `mcp`, `http-api`, `troubleshooting`, `benchmarks`, `about` |
| `sidebars.ts` | Bilgi mimarisi: her bölüm sekmesi için bir kenar çubuğu, okuma sırasına göre tüm sayfalar. Yeni sayfalar buraya eklenmelidir. |
| `i18n/<locale>/` | Çeviriler (bkz. [Sayfaları çevirme](#translating-pages)) |
| `src/css/` | Web sitesinin görünümü (contextindex.ch), birebir kopyalanmış hâliyle: `fonts.css` (yazı tipleri, `src/ContextIndex.Web/wwwroot/fonts` klasöründen yüklenir), `tokens.css` (açık ve koyu renk token'ları) ve `site.css` (üst çubuk ve alt bilgi); `custom.css`, Docusaurus temasını bu token'lara eşler ve gezinmeyi, tabloları, uyarı kutularını, kodu ve `ci-ui` ile `ci-msg` stillerini biçimlendirir |
| `src/components/` | `Screenshot` (numaralı işaretlerini denetleyen, temaya ve dile duyarlı ekran görüntüleri) ve `MadeInSwitzerland` (alt bilgi satırı) |
| `src/theme/` | İki tema uzantısı: `Navbar` (web sitesinin üst çubuğu, sayfa kaydırılırken görünür kalan bölüm sekmeleri ve arama) ve `Footer` (web sitesinin alt bilgisi) |
| `src/pages/` | Ana sayfa; `/docs` buraya yönlendirir |
| `src/data/screenshots.json` | Ekran görüntüsü oluşturucusu tarafından yazılır: her ekran görüntüsünün boyutu, türü ve numaralı işaretleri. Asla elle düzenlemeyin. |
| `screenshots/` | Git tarafından yok sayılır, yalnızca ekran görüntüleri üzerinde çalışmak içindir: oluşturucunun `docs-screenshots` dalından getirilen görselleri (bkz. [Görsellerin bulunduğu yer](#where-the-images-live)) |
| `scripts/` | Diğerlerinin yanı sıra ekran görüntüsü denetimleri `check-screenshots.mjs` ve `check-built-images.mjs` ile `fetch-screenshots.mjs` (bkz. [Görsellerin bulunduğu yer](#where-the-images-live)) |
| `static/img/brand/` | `docs/brand` konumundaki logoların kopyaları |

## Sayfa yazma {#writing-pages}

Belgeler bir cihazın kullanım kılavuzu gibi yazılır: her ekran, her denetim, her ayar ve her mesaj, nedeni ve çözümüyle birlikte hem
kullanıcıların hem de yeni geliştiricilerin okuyabileceği biçimde açıklanır.

- **Ön bilgi**: `title` ve `description`. Açıklama tek bir cümledir; arama sonucu özeti olarak da kullanılır. Sayfa bileşenleri
  (ekran görüntülerini) içe aktarıyorsa `.mdx`, diğer durumlarda `.md` kullanın.
- Kullanıcı kılavuzunda, ürünün gezinme sırasına göre **her ekran için bir sayfa**: ekranın ne işe yaradığı ve nerede bulunduğu,
  numaralı işaretler içeren bir ekran görüntüsü, her numarayı açıklayan numaralı bir liste, ardından ayrıntılar, ayarlar, mesajlar ve çözümler, kullanım
  örnekleri ve ilgili sayfalar. Başvuru sayfaları (CLI, MCP, HTTP API) kodu izler: her komut, seçenek, araç ve hata.
- **Üründeki metni aynen alıntılayın.** Etiketler `src/ContextIndex.Web/Resources/SharedResource.resx` dosyasından (İngilizce metinler), mesajlar
  ise koddan (`ServiceMessages.cs`, kaynak dosyaları, özel durumlar) alınır. Arayüz etiketlerini `<span class="ci-ui">…</span>`
  ve alıntılanan mesajları `<span class="ci-msg">…</span>` ile işaretleyin. Davranış, sınır, varsayılan değer veya mesaj uydurmayın: her birini
  `src/` ve `tests/` içinde doğrulayın.
- **Uyarı kutuları**: köşeli parantez içinde bir başlıkla `:::tip`, `:::info`, `:::note`, `:::warning`, `:::danger`: `:::warning[Choose now]`.
- **Başlıklara** açık çapalar eklenir, `## The data directory {#the-data-directory}`; böylece bir başlık yeniden ifade edildiğinde
  veya çevrildiğinde bağlantılar çalışmaya devam eder.
- Sayfalar arasındaki **bağlantılar** göreli Markdown bağlantılarıdır (`../troubleshooting/pgvector-not-available`, `./testing#tests`). Bozuk
  bağlantılar ve çapalar derlemenin başarısız olmasına neden olur.
- **Henüz yazılmamış sayfalarda** "Bu sayfa yazılıyor" bilgi kutusu ve ele alınacak konuların listesi korunur; böylece kenar çubuğu
  planın tamamını gösterir.
- **MDX**: sayfalar MDX biçimindedir; bu nedenle kod dışındaki `{` ve `<` karakterleri JavaScript ifadeleri ve etiketler olarak okunur. `{0}`,
  `<path>` veya `<plugin>` gibi yer tutucuları satır içi kod olarak yazın.

## Screenshot bileşeni {#the-screenshot-component}

```mdx
import Screenshot from '@site/src/components/Screenshot';

<Screenshot
  name="ai-models/card-pinned"
  alt="A second model pinned to the integrated GPU"
  marks={[{n: 1, region: 'pinned'}, {n: 2, region: 'pin-fallback'}, {n: 3, region: 'device'}, {n: 4, region: 'one-slot'}]}
/>
```

| Prop | Anlamı |
|---|---|
| `name` | Oluşturucunun ürettiği bir ekran görüntüsü, örneğin `setup/page`. `src/data/screenshots.json` dosyasında bulunmalıdır. |
| `alt` | Alternatif metin (sayfayla birlikte çevrilir). |
| `marks` | Görsele çizilen numaralı işaretler; `n` değeri 1'den başlayarak sırayla artar ve her işaret bölgesinin adını içerir. |
| `caption` | Görselin altında isteğe bağlı açıklama. |
| `width` | CSS pikseli cinsinden isteğe bağlı en büyük görüntüleme genişliği (varsayılan: sütunla sınırlanan, görselin kendi genişliği). |

Yaptıkları:

- Her iki tema çeşidini de oluşturur ve sitenin renk moduyla eşleşeni CSS aracılığıyla gösterir (`ci-only-light`, `ci-only-dark`).
- Kayıt, ekran görüntüsünü güncel olarak gösterdiğinde ve numaralı bölgeler `marks` listesiyle eşleştiğinde sayfa, görüntüyü okuyucunun dilinde gösterir. Görüntü eksikse, güncelliğini yitirmişse veya eşleşmiyorsa sayfada okuyucunun dilinde bir bildirim görünür. Görselin açıklaması görünür kalır. Bir görsel yüklenemezse yerinde, alternatif metinle birlikte çevrilmiş bir metin görünür.
- Her görsel, tam boyutlu dosyasına bağlantı verir.

## Ekran görüntüsü oluşturucusu {#the-screenshot-generator}

Tüm ekran görüntüleri **gerçek uygulamadan** alınır: `tools/showcase` (çözümün bir parçası değildir), bu deponun derlemesindeki gerçek web
uygulamasını yeni veri dizinleriyle, kullanılmayan bir geri döngü (loopback) portunda barındırır, Playwright (Chromium) ile çalıştırır ve görselleri birleştirir.
İki senaryosu vardır.

### Belge ekran görüntüleri (`--scenario docs`) {#documentation-screenshots}

```bash
dotnet run --project tools/showcase -c Release -- --scenario docs --postgres-admin "Host=127.0.0.1;Port=5432;Username=postgres"
```

| Seçenek | Etkisi |
|---|---|
| `--work <dir>` | Çalışma klasörü: veri dizinleri, örnek projelerin klonları, ham çekimler (`docs-captures`). Varsayılan `artifacts/docs-screenshots` (Git tarafından yok sayılır). |
| `--cache <dir>` | Model önbelleği (çalıştırmalar arasında saklanan embedding modeli ve sohbet modelleri). Varsayılan `<work>/cache`. |
| `--site <dir>` | Belge sitesi. Varsayılan `docs-site`: boyutlar ve işaretler `src/data/screenshots.json` konumuna yazılır. |
| `--screenshots <dir>` | Görsellerin yazıldığı `docs-screenshots` dalının çalışma kopyası (`<dir>/img/docs`). Varsayılan `<site>/screenshots` (`npm run fetch-screenshots -- --worktree`). |
| `--langs a,b` | Dokuz dilden yalnızca bazıları (`en`, `de`, `fr`, `es`, `it`, `pt`, `tr`, `el`, `ar`). Diğer dillerin görselleri ve JSON girdileri korunur. Seçenek verilmezse tüm diller çalışır. |
| `--docs-steps a,b` | Yalnızca bazı adımlar, şu sırayla çalıştırılır: `setup`, `models`, `admin` (kullanıcı kılavuzunun geri kalanı ve yönetim, `models` adımının verilerinin bir kopyası üzerinde), `workspace` (kullanıcı kılavuzunun Çalışma alanı bölümü, `models` adımının verileri üzerinde), `troubleshooting`. `admin` ve `workspace` adımları, `models` adımının çalıştırıldığı bir çalışma klasörü gerektirir. Seçenek verilmezse tüm adımlar çalışır. Diğer adımların çekimleri ve JSON girdileri korunur. |
| `--reuse-data` | Önceki çalıştırmada dizinlenen örnek projeleri yeniden dizinlemek yerine korur (çekim ve şablon çalışmaları). |
| `--compose-only` | Uygulamayı başlatmaz: son çekimlerden görselleri yeniden oluşturur. `--only setup/,ai-models/card` seçeneği bunu bu ifadelerle başlayan adlarla sınırlar. |
| `--postgres-admin <connection string>` | pgvector kurulu bir PostgreSQL süper kullanıcı bağlantısı. Verilmezse PostgreSQL hata ekran görüntüleri atlanır. |
| `--chat-models id,id` | Sohbet modellerinin katalog kimlikleri. Varsayılanlar `granite-3.3-2b-instruct-q4km` ve `qwen2.5-0.5b-instruct-q4km`. |
| `--hash-embeddings` | Embedding modeli için çevrimdışı yedek seçenek (deterministik, anlamsal değil). |

Gerçek olanlar:

- Veriler, sabitlenmiş commit'lerde (`Docs/RealRepositories.cs`) sığ klonlama ile klonlanan ve gerçek embedding modeliyle dizinlenen **gerçek, herkese açık projelerdir**
  (eShop, OpenIddict, MudBlazor, Spring PetClinic, FastAPI ve Gin); sohbet modelleri gerçek yerel modellerdir;
  hata durumları gerçektir (örneğin CREATEDB yetkisi olmayan bir PostgreSQL rolü). Bkz. [Örnek projeler](../about/example-projects.md).
- PostgreSQL hataları **geçici roller** kullanır (`Docs/PostgresFixtures.cs`): hiçbir şey kaldırılmaz, aracın oluşturmadığı aynı adlı
  rollere asla dokunulmaz, oluşturduğu her şey sonrasında silinir ve sunucu asla durdurulmaz veya yeniden yapılandırılmaz.
- Her ekran görüntüsü ürünün dokuz dilinde, açık ve koyu temada, cihaz ölçek faktörü 2 olan 1200 × 900 boyutunda bir pencerede alınır.
  Arayüz dili, dil seçicinin yaptığı gibi kültür çereziyle değiştirilir; Arapça sağdan sola yazılır ve işaretleri
  yansıtılır.
- Birden fazla oluşturucu işlemi aynı anda çalışabilir; her birinin kendi `--work` klasörü (dolayısıyla kendi veri dizinleri) ve kendi
  `--langs` değeri olur: sunucular kullanılmayan geri döngü bağlantı noktalarını alır, her işlemin kendi tarayıcısı vardır, model önbelleği paylaşılabilir, PostgreSQL
  rolleri çalışma klasöründen türetilen bir sonek taşır (sonek olmadan gösterilir) ve `screenshots.json` bir kilit dosyası altında birleştirilir. Aracı bir kez derleyin
  (`dotnet build tools/showcase -c Release`) ve işlemleri derleme çıktısından başlatın; böylece aynı anda derleme yapmazlar.
- Windows kullanıcı adını, kullanıcı profili yolunu veya çalışma klasörünü gösterecek ekran görüntüleri **reddedilir**
  (`Screenshot … would show '…' (a local path or the user name).`). Yönetici, kurulumun önerdiği gibi `admin` / *Administrator*
  olarak kullanılır; uydurma kişiler yer almaz.

### Görsellerin bulunduğu yer {#where-the-images-live}

Görseller **main dalında değildir ve sitenin parçası değildir**: her arayüz değişikliğiyle değişen yaklaşık 9.000 dosya (dokuz dil, iki tema) her klonu
ağırlaştırır ve siteyi GitHub Pages'in izin verdiğinden daha büyük yapardı. Görseller, yalnızca `img/docs/<name>.<lang>.<theme>.webp` dosyalarını,
bir README'yi ve lisansı içeren, her yayım için bir etiketi olan herkese açık `context-index/contextindex-docs-screenshots` deposunda bulunur.
Her sayfa görsellerine oradan bağlantı verir ve tarayıcı onları sayfanın içine yükler. main dalında `src/data/screenshots.json` (boyutlar ve işaretler)
tutulur; böylece bir görsel yüklenirken metin kaymaz.

Görsellerin nerede olduğunu yalnızca `docs-site/docs-images.config.json` belirtir: `repository`, `base` (`{repository}`, `{owner}`, `{name}` ve `{tag}` yer tutucularını
içeren adres) ve `tags` (her sürümün etiketi; `current`, *Sonraki sürüm* demektir). `src/components/imageUrl.ts` tüm adresleri bu dosyadan oluşturur.

| Komut (`docs-site/` içinde) | Kullanımı |
|---|---|
| `npm run check-images` | Her sayfanın yalnızca görseli olan kayıtlı ekran görüntülerini andığını derleme yapmadan denetler. `-- --images <dir>` bir klasörü kayıtlı sağlama toplamlarıyla karşılaştırır, `-- --remote` görselleri görsel deposunun etiketlerinde arar. |
| `npm run check-built-images` | Tamamlanmış derlemenin biri Arapça ve koyu temalı olmak üzere beş sayfasını Chrome'da açar ve görsellerinin yüklendiğini denetler. |
| `npm run check-screenshots` | Her üretim derlemesinden önce her sürümün gösterdiği ekran görüntülerini sayar. |
| `npm run fetch-screenshots` | Yeni görüntülere yayımlanmadan önce bakmak için oluşturucunun görsellerinin (`docs-screenshots` dalının `img/docs` klasörü) `docs-site/screenshots/` içindeki bir kopyası: klasör var olduğu sürece geliştirme sunucusu bunları *Sonraki sürüm* içinde gösterir. Yerel dal daha ilerideyse yerel dalı kullanır. Seçenekler: `--remote`, `--branch`, `--depth 1`, `--ref <ref>`. |
| `npm run fetch-screenshots -- --worktree` | Oluşturucu için dalın bir Git çalışma ağacı (worktree): yeni görselleri orada commit edin. |

`.github/workflows/docs-site.yml` iş akışı denetimleri çalıştırır, tüm dilleri derler ve depo herkese açık olduğu sürece GitHub Pages'e dağıtır.
Bir çekme isteğinde yalnızca derler ve denetler.

### Görsel türleri {#image-types}

| Tür | Çekim yöntemi | Kompozisyon |
|---|---|---|
| Sayfa görünümü | `shots.PageAsync(page, variant, name, url, regions, marks, until, below, fade)`: sayfanın üstünden sayfanın veya `until` öğesinin sonuna kadar olan pencere | README görsellerinin arka planında, 1100 CSS pikseli genişliğinde bir tarayıcı penceresi (adres içeren başlık çubuğu, ince çizgi, yumuşak gölge) içinde sayfa. `fade`: sayfanın devam ettiği yerde pencere alt kenarın dışına taşar ve silikleşerek kaybolur. |
| Ayrıntı görünümü | `shots.DetailAsync(page, variant, name, selector, regions, marks, pad, focus)`: tam sınırlarından kırpılmış tek bir öğe | Arka planın üzerinde, geniş boşluklarla uygulamadaki kendi boyutunda gösterilir. `pad`: öğe daha büyük bir yüzeyin parçasıdır ve bu yüzeyin renginde bir panel alır; `focus`: yalnızca işaretli bölgelerin çevresindeki kısım gösterilir, kesilen kenarlar silikleşerek kaybolur. |
| Açıklamalı | Her iki türün `regions` ve `marks` listeleri | En fazla beş işaret: bölgenin metninden ve denetimlerinden uzak tutulan bir halka, başlangıcında bir numara rozeti, geri kalanın üzerinde hafif bir örtü. Altı ve üzeri: her bölgenin başlangıcının yanında yalnızca rozetler. Rozetler asla metni, denetimleri veya diğer rozetleri kapatmaz. |

`regions`, sayfa veya öğe içindeki bölge adlarının ve CSS seçicilerinin listesidir. `marks`, numaralandırılacak bölge adlarının sıralı
listesidir; verilmezse tüm bölgeler belirtilen sırayla numaralandırılır.

### Ekran görüntüsü ekleme {#adding-a-screenshot}

1. Çekim kodunu senaryoya ekleyin: `Docs/DocsScenario.cs` dosyasında bir adım metodu veya `tools/showcase/Docs/` içinde ayrı bir dosya
   (her alan için bir dosya kullanmak paralel çalışmaları birbirinden ayırır) ve `RunAsync` içinde tek satırla adımı kaydedin:
   `if (Runs("<step>")) await MyAreaAsync(browser);`.
2. Adımda bir sunucu başlatın, `DocsVariant.All` üzerinde döngü kurun (çalıştırmanın dilleri, açık ve koyu), sayfayı açın ve
   `<area>/<shot>` biçiminde bir ad, bölgeler ve işaretlerle `PageAsync` veya `DetailAsync` çağrısı yapın. Bölgeler için `data-testid`
   özniteliklerini veya kararlı seçicileri kullanın.
3. Yalnızca kendi adımınızı çalıştırın: `--docs-steps <step>`. Oluşturucu, adımın girdilerini `src/data/screenshots.json` dosyasına birleştirir ve diğerlerini
   olduğu gibi bırakır.
4. Görseli `<Screenshot name="<area>/<shot>" marks={…} />` ile kullanın ve altındaki numaralı listede her numarayı açıklayın.
5. Commit etmeden önce her görselin çeşitlerini (`screenshots/img/docs/<name>.<lang>.<theme>.webp`) inceleyin: görseller
   `docs-site/screenshots` içinde (`docs-screenshots` dalı), `screenshots.json` ise main dalında commit edilir; önce dalı push edin.

Şablon çalışmaları için `--compose-only --only <area>/`, çekimlerden görselleri saniyeler içinde yeniden oluşturur. Kompozisyon şablonu
`tools/showcase/templates/docs/shot.html` dosyasıdır; `Docs/DocsComposer.cs` tarafından işlenir ve WebP olarak kodlanır
(kalite 80, tam renk: paletli bir PNG arka planda ve gölgelerde renk bantları oluştururdu).

### README tanıtım görselleri (varsayılan senaryo) {#readme-showcase-images}

`--scenario` verilmezse oluşturucu, deponun README dosyasındaki tanıtım görsellerini `docs/images/showcase` konumunda oluşturur:

```bash
dotnet run --project tools/showcase -c Release
```

Yedi **uydurma** demo projesini başlangıç verisi olarak ekler (`Corpus/`, `demo-content/`: teknoloji yığını başına üretilen kaynaklar ile elle yazılmış ADR'ler, işletim kılavuzları ve
kod), bunları dizinler, gerçek REST aramaları ve MCP çağrıları yapar ve panonun, aramanın, grafın, Geliştiriciler sayfasının, modellerin, sohbetin
ve Arapça bir sayfanın ekran görüntülerini alır. Bu görsellerdeki yapay zekâ sohbeti önceden betiklenmiştir (`ShowcaseChatBackend.cs`, model etiketi "Scripted demo answers");
alıntı referansları, gerçek getirme işleminin döndürdüğü metin bölümlerine yönelir.

| Seçenek | Etkisi |
|---|---|
| `--work <dir>` | Varsayılan `artifacts/showcase` |
| `--out <dir>` | PNG dosyalarının çıktı klasörü. Varsayılan `docs/images/showcase` |
| `--reuse-data` | Çalışma klasörünün mevcut veri diziniyle başlatır |
| `--steps a,b` | Yalnızca bazı adımların çekimlerini alır (`dashboard`, `search`, `graph`, `developers`, `models`, `chat`, `arabic`) |
| `--compose-only`, `--only hero,bento` | Yalnızca kompozisyonları veya bunların yalnızca bazılarını oluşturur |
| `--hash-embeddings`, `--cache <dir>` | Belge senaryosundaki gibi |

Kompozisyonlar `hero`, `devices`, `perspective`, `floating`, `highlight` ve `bento` adlarını taşır; her biri `<name>-light.png` ve
`<name>-dark.png` olarak oluşturulur; `tools/showcase/README.example.md`, bir README dosyasının bunları `<picture>` ve açık ve koyu tema kaynaklarıyla nasıl gömdüğünü gösterir.
Şablonlar marka renklerini, ürünün yazı tiplerini ve `docs/brand` konumundaki logo düzenlemelerini kullanır.

## Sayfaları çevirme {#translating-pages}

Kaynak dil İngilizcedir. Çeviri, İngilizce dosyanın `i18n/<locale>/` altında aynı yoldaki bir kopyasıdır:

```text
docs-site/docs/getting-started/first-run-setup.mdx
docs-site/i18n/de/docusaurus-plugin-content-docs/current/getting-started/first-run-setup.mdx
```

| Dosya | Çevirdiği içerik |
|---|---|
| `i18n/<locale>/docusaurus-plugin-content-docs/current/…` | Sayfalar |
| `i18n/<locale>/docusaurus-plugin-content-docs/current.json` | Kenar çubuğu etiketleri |
| `i18n/<locale>/docusaurus-theme-classic/navbar.json`, `footer.json` | Üst bilgi ve alt bilgi |
| `i18n/<locale>/code.json` | React bileşenlerinin ve sayfalarının metinleri |

Çevirisi olmayan bir sayfa, ilgili dilde İngilizce gösterilir; böylece bir dil sayfa sayfa tamamlanabilir. Bileşenlerin, gezinme çubuğunun
veya alt bilginin metinlerini değiştirdikten sonra JSON dosyalarını `npm run write-translations -- --locale de` komutuyla yenileyin (mevcut
çevirileri korur ve yeni anahtarları İngilizce metinle ekler).

Kurallar:

- **Tüm diller, ürünün yaptığı gibi okura samimi hitap eder** (bkz. [Yerelleştirme](./localization.md#translation-rules)):
  Almanca "du" ve İsviçre yazımı ("ß" kullanılmaz), İtalyanca "tu", İspanyolca "tú", Fransızca "tu", Yunanca "εσύ"; Portekizce ve Türkçe, dönüştürülene
  kadar mevcut resmî hitaplarını korur. **Arapça**: Modern Standart Arapça.
- **Arayüz etiketleri**, ürünün ilgili dilde gösterdiği biçimde aynen yazılır:
  `SharedResource.<lang>.resx` dosyasından alınır; böylece belgeler ekranla eşleşir.
- Kodu, komutları, tanımlayıcıları, yapılandırma anahtarlarını, dosya adlarını, URL'leri, ön bilgi anahtarlarını, bileşen prop'larını (`name`, `region`),
  başlık çapalarını, uyarı kutusu türlerini ve Markdown yapısını değiştirmeyin. `title`, `description`, `alt`, `caption` değerlerini,
  uyarı kutusu başlıklarını ve metni çevirin.
- Her çeviriyi gözden geçirin: yapı korunmuş, bağlantılar ve çapalar çalışıyor olmalı (`npm run build` bunları denetler), hiçbir şey eklenmemiş veya atlanmamış olmalıdır.

## Sürümler {#versions}

Site, her alt sürüm için belgelerin bir sürümünü tutar (0.9, 0.10, …). `/docs/…` en son yayımlanan sürümdür, `/docs/0.9/…` daha eski bir sürümdür, `/docs/next/…` ise `main` dalındaki sayfalardır (*Sonraki sürüm*). Üst çubuğun altındaki sürüm menüsü bunlar arasında geçiş yapar ve her iki sürümde de bulunan sayfada kalır. Hiçbir sürüm oluşturulmadığı sürece sitede sürüm yoktur ve `/docs`, `main` dalıdır.

- **Düzenlediğiniz yer** her zaman `main` dalıdır: `docs/` ve `i18n/<code>/docusaurus-plugin-content-docs/current/`. Oluşturulmuş bir sürüm dondurulmuş bir kopyadır; onu yalnızca yayımlanmış bir sürümdeki hatayı düzeltmek için değiştirin ve `main` dalını da değiştirin.
- **Oluşturma** her yayımda bir kez, sürüm notlarının bulunduğu çekme isteğinde yapılır ([Belge sürümünü oluşturma](./contributing.md#documentation-version)): `npm run docs-version -- cut <release>` sayfaları, çevirileri, kenar çubuklarını ve sayfaların gösterdiği ekran görüntülerini kopyalar. Aynı alt sürümün sonraki bir yayımı (bir beta, kararlı sürüm, bir yama) bu kopyayı günceller.
- **Bileşenler** (`src/components`, `src/theme`) tüm sürümler tarafından paylaşılır, çünkü oluşturulmuş bir sürüm kendi kaynağından derlenmez: özelliklerini geriye dönük uyumlu tutun.
- **Ekran görüntüleri** sitenin parçası değildir; bu nedenle bir sürüm yalnızca kendi sayfalarını ekler. `docs-images.config.json`, her sürümün gösterdiği görsel deposu etiketini belirtir; `main` dalının görselleri değiştiğinde sürüm kendi görsellerini korur.
- **Boyut.** GitHub Pages en fazla 1 GB'lık bir siteyi kabul eder. Her derleme baytların nerede olduğunu gösterir ve 950 MB'ın üzerinde başarısız olur (`DOCS_MAX_SITE_MB`); bu durumda daha az sürüm derleyin (`DOCS_ONLY_VERSIONS`, virgülle ayrılmış liste; `current`, *Sonraki sürüm* demektir).
- **Uygulama** kendi sürümünün sayfalarını açar (`ContextIndex:Documentation:Version` bunu değiştirir; [Yapılandırma başvurusu](../administration/configuration-reference#documentation)).

## Docusaurus sürümünü yükseltme {#upgrading-docusaurus}

Sürümü bilinçli olarak yükseltin: en az iki hafta önce yayımlanmış sürümleri seçin, `package.json` dosyasını değiştirin, `npm install` ve `npm run build` komutlarını çalıştırın ve
sayfaları açık temada, koyu temada ve Arapça olarak denetleyin.

## İlgili sayfalar {#related-pages}

- [Tasarım sistemi](./design-system.md): sitenin yeniden kullandığı ürün token'ları, yazı tipleri ve marka.
- [Yerelleştirme](./localization.md): ürünün çevirileri.
- [Katkıda bulunma ve sürümler](./contributing.md).
- [Örnek projeler](../about/example-projects.md).

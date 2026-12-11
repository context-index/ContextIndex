---
title: "Tasarım sistemi"
description: "Web arayüzünün yapı taşları: stil sayfaları, temalar, token'lar, kontrast, bileşen kitaplığı, genel arama, eylemler ve etiketler, doğrulama, Content-Security-Policy ve arayüz kuralları."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Web arayüzü (`src/ContextIndex.Web`), bir UI çatısı kullanılmadan yalın CSS ve Razor bileşenleriyle oluşturulmuş bir geliştirici
konsoludur. Bu sayfa, arayüzün yapı taşlarını ve kurallarını açıklar. Canlı başvuru kaynağı, yalnızca yöneticilere açık olan **`/ui-kit`**
sayfasıdır; bu sayfa her bileşeni geçerli temada (açık tema veya tema değiştiricide seçilen eklenti teması) gösterir.

## Dosyalar {#files}

| Dosya | Amaç |
|---|---|
| `wwwroot/css/tokens.css` | ContextIndex'in tek teması olan açık temanın tasarım token'ları (`--ci-*` özel özellikleri; `:root`, `[data-theme="light"]`) |
| `wwwroot/css/fonts.css` | `wwwroot/fonts` içindeki uygulamanın kendisinin sunduğu yazı tiplerinin `@font-face` kuralları (SIL OFL 1.1, bkz. [Yerelleştirme: Yazı tipleri](./localization.md#fonts)) |
| `wwwroot/css/base.css` | Öğe varsayılanları, odak halkası, seçim, kaydırma çubukları, azaltılmış hareket (animasyonlar hemen sona erer, geçişler kapatılır), içeriğe atlama bağlantısı |
| `wwwroot/css/layout.css` | Uygulama kabuğu (kenar çubuğu, çekmece, üst çubuk), sayfa sarmalayıcısı, sayfa ızgaraları, oturum açma kartı, yazdırma kuralları |
| `wwwroot/css/forms.css` | Alanlar, etiketler, girişler, seçim kutuları, onay kutuları ve anahtarlar, radyo düğmeleri, alan kümeleri, form ızgaraları |
| `wwwroot/css/utilities.css` | Küçük yerleşim ve metin yardımcıları (`ci-stack`, `ci-cluster`, `ci-grid`, `ci-mono`, `ci-muted` …) ve graf gezgininin Cytoscape kuralı |
| `wwwroot/css/tables.css` | [Duyarlı tablolar](#responsive-tables): tablonun kutusunun genişliğine göre sütun öncelikleri (`ci-col-*`), birleştirilmiş değerler (`ci-merge-*`), kesilen değerler (`Truncated`) ve satır eylemleri (`RowActions`) |
| `wwwroot/css/rtl.css` | Sağdan sola sayfalarda mantıksal özelliklerle ifade edilemeyenler (bkz. [Yerelleştirme: Sağdan sola](./localization.md#right-to-left-arabic)) |
| `wwwroot/css/motion.css` | [Hareket kataloğu](#motion): on beş yükleme animasyonu, bunların azaltılmış hareket sürümleri ve ekran dışındayken duraklatma |
| `wwwroot/js/theme-init.js` | Temayı ilk çizimden önce uygular (`<html>` üzerinde `data-theme`, `data-ci-theme`: kayıtlı seçim, koyu bir işletim sisteminde koyu eklenti teması, aksi hâlde açık tema; eski koyu seçimin taşınması) ve `prefers-reduced-motion` altında `ci-rm` sınıfını ayarlar |
| `wwwroot/js/motion.js` | `ci-rm` sınıfını güncel tutar, SMIL dahil ekran dışında (`data-offscreen`) veya gizli bir sekmede (`ci-tab-hidden`) bulunan animasyonları duraklatır |
| `wwwroot/js/ci.js` | ES modülü: tema, pano, `<dialog>` yardımcıları, klavye kısayolları, gezinen odak, liste kutusu ve palet yardımcıları, grafı kaydırma |
| `wwwroot/js/graph-explorer.js` | Graf gezgini |
| `wwwroot/js/api-docs-csp.js` | API başvurusunun oluşturduğu stil öğelerine sayfanın nonce değerini verir (bkz. [Content-Security-Policy](#content-security-policy)) |
| `Components/UI/*` | Bileşen kitaplığı (`ContextIndex.Web.Components.UI` ad alanı) |
| `*.razor.css` | Bileşen kapsamlı stiller (CSS yalıtımı). Sayfalar, `::deep` seçicisinin çalışması için işaretlemelerini `<div class="ci-page">` içine alır. |

`Components/App.razor`, sırasıyla `tokens.css`, `fonts.css`, `base.css`, `layout.css`, `forms.css` ve `utilities.css` dosyalarını, ardından
paketlenmiş kapsamlı stilleri (`ContextIndex.Web.styles.css`) ve son olarak `rtl.css` dosyasını yükler.

## Temalar {#themes}

ContextIndex'in kendine ait tek bir teması vardır: **açık tema** (`tokens.css`). Diğer tüm temalar bir eklentiye aittir
([Eklentiler](../administration/plugins), `theme` türü); örneğin [Dark Mode](../plugins/dark-mode.mdx) eklentisi:
renk token'ları `<html data-ci-theme="<plugin id>/<theme id>">` üzerinde açık temanınkilerin yerini alır (`/plugin-themes.css`, ana
uygulama tarafından yazılır) ve `data-theme` temanın tabanıdır (`light` veya `dark`). Bu nedenle temalar arasında farklılık gösteren her
renk, bileşik değerlerin parçaları da dahil (`--ci-glow` için `glow-1`, `glow-2`; `--ci-shadow-overlay` için `shadow-color`), bir renk
token'ıdır.

`App.razor`, şu anda sunulan eklenti temalarını `<html>` üzerine yazar (`data-ci-themes="<id>=<base> …"`, `data-ci-dark-theme`: koyu
tabanlı ilk tema) ve meta renk düzenini belirler (`light` veya koyu bir eklenti temasıyla `light dark`). `theme-init.js` ilk çizimden önce
şunu uygular: sunulduğu sürece kayıtlı eklenti teması (`localStorage` `ci-theme-plugin`, tabanı `ci-theme` içinde); yoksa, açık bir seçim
yapılmamışsa, koyu bir işletim sisteminde koyu eklenti teması; aksi hâlde koyu bir işletim sisteminde de açık tema (açık sayfalarda koyu
form denetimleri veya kaydırma çubukları olmaz). Sunulmayan kayıtlı bir tema kayıtlı kalır. Önceki sürümlerin koyu teması (eklenti teması
olmadan `ci-theme` `dark`) koyu eklenti temasına ya da tek seferlik bir bildirimle (`ci-theme-notice`, `ThemeNotice` bileşeni) açık temaya
geçer. Tema değiştirici (`ThemeToggle`) açık temayı ve eklenti temalarını, koyu bir eklenti teması yoksa da `DarkModePluginDialog`
iletişim kutusunu açan (yöneticiler için eklentinin eklenti kataloğundaki girişi) *Koyu tema* seçeneğini listeler; oturum açma sayfalarının düğmesi (`StaticThemeToggle`) yalnızca koyu bir eklenti temasıyla bulunur.

Azaltılmış hareket (`prefers-reduced-motion`, `ci-rm`) ve zorunlu renkler (`forced-colors: active`) her temada geçerlidir.

## Token'lar {#tokens}

| Grup | Token'lar |
|---|---|
| Yüzeyler | `bg`, `sidebar`, `surface`, `surface-2`, `surface-3`, `inset`, `hover`, `selected`; kenarlıklar `border`, `border-subtle`, `border-strong`, `border-focus`; form denetimleri için `control-border` |
| Metin | `text`, `text-strong`, `text-2`, `text-muted`, `text-dim` |
| Vurgu | `accent` (petrol yeşili), `accent-2` (mor, ölçülü kullanılır), `on-accent`, yumuşak ve kenarlık varyantları, `inverse-*` |
| Marka | Temaya uyarlanan `brand-frame`, `brand-lines`, `brand-dot`, `brand-word`, `brand-word-accent` (amblem ve yazı logosunun açık varyantı; koyu bir tema koyu varyantın renklerini ayarlar) ve sabit palet `brand-mint`, `brand-paper`, `brand-violet`, `brand-teal`, `brand-ink`, `brand-violet-deep`. Bunları yalnızca marka bileşenleri kullanır. |
| Durum | Her biri `-text`, `-soft` ve `-border` ile birlikte `success`, `info`, `warning`, `error` |
| Kod ve kanıt | `code-bg`, `code-text`, `line-number`, `line-highlight`, `evidence-line`, `mark-*` |
| Grafikler | `chart-1` … `chart-4`, `chart-error`, `chart-grid`, `chart-axis` |
| Tipografi | `font-ui` (Inter), `font-mono` (JetBrains Mono), `font-display` (Space Grotesk); boyutlar `text-xs` … `text-xl` |
| Efektler | `grid-line`, `glow-1` ve `glow-2` (`glow` renkleri), `hero-bg`, `hero-border`, `scrim`, `shadow-color` (`shadow-overlay` rengi), `scrollbar` |
| Boşluk, yarıçap, hareket | `space-1` … `space-8`, `radius-sm` … `radius-xl`, `radius-pill`, `duration`, `ease`; `motion-shine` (iskelet parıltısı, temaya uyarlanır) ve `motion-glow` (uzun görev halesinin parlama gücü) |
| Yerleşim | `sidebar-w`, `sidebar-w-collapsed`, `topbar-h`, `content-max`, `control-h` (`-sm`, `-lg`) |

Bileşen stillerinde doğrudan renk değerleri yerine daima token'ları kullanın.

### Kontrast (WCAG 2.2 AA) {#contrast}

Her metin token'ı her yüzey token'ı üzerinde (4,5:1), metin dışı öğeler (denetim kenarlıkları, odak halkası, durum ve grafik
işaretleri) ise bulundukları yüzeylere karşı (3:1) denetlenir: 122 çift, hiçbir başarısızlık yoktur. En düşük değerler:

| Tema | Metin (en az 4,5) | Metin dışı (en az 3) |
|---|---|---|
| Açık | `surface-3` üzerinde `text-dim` / `line-number`: 4,77 | `surface` üzerinde `chart-1`: 3,30 |

Bir token değiştiğinde çiftleri yeniden denetleyin. Bir eklenti teması kendi eklentisi tarafından denetlenir (Dark Mode eklentisi aynı
çiftleri denetler).

## Marka {#brand}

Amblem, logo düzenlemeleri ve simgeler `docs/brand` içindedir (buradaki `README.md` marka kılavuzudur: dosyalar, renkler, yazı logosu, boş alan ve
minimum boyutlar). Dosyaları oldukları gibi kullanın; yeniden çizmeyin, renklendirmeyin veya oranlarını değiştirmeyin. Arayüzde marka renkleri
`--ci-brand-*` token'larıdır; böylece açık temada amblemin açık varyantı, koyu bir eklenti temasında koyu varyantı kullanılır. Yazı logosu
Space Grotesk SemiBold'dur ve Arapça sayfalarda da daima Latin harfleriyle yazılır.

Web uygulamasının sunduğu raster dosyalar (`wwwroot` içindeki `favicon.ico`, `favicon-*.png`, `apple-touch-icon.png`, `icon-192.png`, `icon-512.png`,
`site.webmanifest`), `favicon.svg` ve `app-icon.svg` dosyalarından üretilir: bir kaynak değiştiğinde bunları tam
piksel boyutlarında yeniden oluşturun. Belge sitesi, `docs-site/static/img/brand` içindeki logo düzenlemesi kopyalarını kullanır.

## Bileşenler {#components}

| Grup | Bileşenler |
|---|---|
| Kabuk | `AppShell`, `SideNav` (`NavCatalog`), `TopBar` (`GlobalSearch` ile), `Breadcrumbs` (`ShellState`), `ProjectSwitcher`, `UserMenu` (`HasNews`: yükseltmeden sonra avatarda bir nokta ve *Sürüm notları* yanında *Yeni*), `ThemeToggle`, `StaticThemeToggle`, `LanguageSwitch`, `MadeInSwitzerland`; `WhatsNewNotice` (`Components/Shared`, kısa bildirimlerin üzerinde bir kez gösterilen "ContextIndex güncellendi" bildirimi) |
| Marka | `BrandMark` (`BrandTheme` aracılığıyla `Auto`, `Dark`, `Light`, `Mono` varyantları), `BrandWordmark`, `BrandLogo` (yatay logo düzenlemesi), `AssistantMark` (YZ asistanının amblemi: nokta yerine ışıltı içeren marka amblemi; 20 px ve altı için `Simplified`, `Active` ışıltıyı titreştirir, azaltılmış harekette titreştirmez; gezinme için çizgi simgesi `Icons.Assistant`) |
| Temel öğeler | `Button`, `Icon` (`Icons`), `Badge`, `StatusChip`, `CertaintyBadge`, `Callout`, `Kbd`, `Avatar`, `Card`, `Section`, `PageHeader`, `StatTile`, `ProgressBar` (göstergeler: kullanım, kalite, bellek), `Tooltip`, `InfoHint` (açılır pencereli bir (i) düğmesi: aksi halde her satırda bir paragraf olacak nedenler ve açıklamalar), `Disclosure` (istenene kadar kapalı kalan bir bölüm: kart ayrıntıları, "Tüm cihazları göster"), `Highlight` |
| Hareket | `IndexScan`, `FrameSweep`, `Breathe`, `Orbit`, `SparkMorph`, `Assemble`, `ThinkingShimmer`, `SourcesFlyIn`, `Constellation`, `StreamCaret` (`StreamText`), `Skeleton`, `TypingIndicator`, `ModelWarmupMeter`, `LogoProgress`, `AuraBorder` - bkz. [Hareket](#motion) |
| Girişler | `TextField`, `NumberField`, `Select`/`SelectOption`, `Checkbox` (anahtar olarak da), `RadioCards`, `SegmentedControl`, `TabBar`, `Tabs`/`TabPanel`, `FilterChip`, `SearchField`, `PathInput` |
| Veri | `SortHeader` ve `Pagination` (10/25/50) ile `DataTable`, `RowActions`/`RowAction` ve `Truncated` ([duyarlı tablolar](#responsive-tables)), `BarChart`, `LineChart` (`ChartSeries`, `ChartPoint`), `StackedBar` (`StackSegment`), `Sparkline`, `ActivityList` |
| Kod ve kanıt | `CodeBlock`, `CopyButton`, `SourceRef`, `SearchResultCard`, `EvidencePanel`, `TokenBudgetMeter`, `Stepper` |
| Graf | `DependencyGraph`: SVG kenarları üzerinde düğüm düğmeleri, kesinlik stilleri (doğrulanmış, belgelenmiş, çıkarımsal, bilinmiyor), yakınlaştırma, sığdırma ve kaydırma, 720 px altında liste alternatifi |
| Katmanlar ve geri bildirim | `Dialog` (yerel `<dialog>`; `Small`, `Medium`, `Large` ve `Wide` boyutları; `Wide`, bölmeleri bağımsız kaydırılan, görüntü alanının neredeyse tamamını kaplayan bir ana öğe ve ayrıntı iletişim kutusudur, 900 px altında tam ekran olur), `ConfirmHost` ile `ConfirmService`, `ToastHost` ile `ToastService`, `Drawer`, `Menu`/`MenuItem` |
| Doğrulama | `ErrorSummary` (`ValidationIssue`, `ValidationField`), `Section ErrorCount`, `Stepper Invalid`, `Id` ile alan `Error` özelliği |
| Yapay zekâ sohbeti (`Components/Shared/Chat`) | `ChatAnswer`, `ChatSources`, `ChatOptionRow`, `ChatUsageView`, `ChatMemoryEditor`, `DownloadRow`, `ModelCapabilityBadges`, `ChatThinkToggle`, `ChatThinkHint`, `ChatModelChip`, `ChatModelPicker` (oklar, Home/End, yazarak bulma ve `aria-activedescendant` içeren bir ARIA liste kutusu, 720 px altında alttan açılan bir panel), `ModelCapabilityIcons`, `HfHitCard`, `HfDetailsPane` |
| Durumlar | `EmptyState`, `ErrorState`, `AccessDenied`, `StaleIndexNotice`, `DegradedModeNotice` |
| Canlı veri | `PageVisibility` (`ci.visibility` aracılığıyla Page Visibility API) ve `Poller` (sekme gizliyken duraklayan ve yeniden görünür olduğunda bir kez yenilenen aralıklı yenileme) |

Asla başka bir iletişim kutusunun üzerine iletişim kutusu açmayın: sonraki adımı mevcut kutunun içinde gösterin.

### Grafikler {#charts}

- `LineChart`, yalın SVG ile en fazla dört zaman serisi çizer: 1-4 grafik renklerinin yanı sıra farklı kesikli çizgi desenleri (asla yalnızca renk değil),
  isteğe bağlı bir eşik çizgisi, son değerleri içeren bir gösterge, özet içeren `role="img"` (seri başına minimum, ortalama, maksimum ve son değer)
  ve görsel olarak gizlenmiş bir veri tablosu (en fazla 48 eşit aralıklı satır, daima son örneği içerir). Aralarındaki süre
  `MaxGap` değerinden fazla olan örnekler birleştirilmez; böylece eksik veriler boşluk olarak görünür. `Fill`, her çizginin altındaki alanı gölgelendirir; `Stacked`, her
  seriyi öncekilerin üzerine çizer; `ShowTable` ise verileri çizim yerine görünür, kaydırılabilir bir tablo olarak gösterir. `Resolution`,
  bir noktanın neyi temsil ettiğini belirtir ("Saatlik ortalamalar"). Üzerine gelinen sütunlar (grafik başına 60), kendi zaman dilimlerinin değerlerini,
  `ChartPoint` bunları içeriyorsa minimum, maksimum ve 95. yüzdelik dilimle birlikte gösterir; 1.200 noktayı aşan seriler piksel sütunu başına
  seyreltilir (ilk, en düşük, en yüksek ve son nokta korunur).
- Gizli grafik tabloları bir `visually-hidden` sarmalayıcısının içinde bulunur: tablolar genişlik ve taşmayı dikkate almaz ve aksi takdirde
  telefonlarda sayfayı genişletir.
- `StackedBar`, bir bütünün parçalarını tek bir çubuk üzerinde, her parçayı metin olarak tekrarlayan bir göstergeyle birlikte gösterir (2 ve 4 numaralı tonlar taralıdır).
- `TimeRangePicker` (`Components/Shared`), her izleme sayfasının zaman filtresidir: 1 saatten 1 yıla kadar hazır aralıklar (sayfa verilerinin
  saklama süresi olan `MaxDays` değerinden uzun hazır aralıklar devre dışı bırakılır ve nedenleri başlıklarında gösterilir; isteğe bağlı olarak *Canlı*) ve saklama süresiyle sınırlı iki `datetime-local` alanı
  içeren *Özel*. Sayfalar `TimeRangeSelection` değerini URL sorgusunda tutar ve
  `replace: true` ile gezinir.

İzleme bileşenleri `Components/Shared` içinde bulunur: `SystemIndicator` ve `NotificationBell` (üst çubuk), `RequestAnalyticsView`,
`Components/Shared/SystemMonitor` içindeki Sistem izleyicisi panelleri ve `MonitoringUi` biçimlendirme yardımcıları.

## Genel arama {#global-search}

Üst çubuktaki alan (`Components/Shared/GlobalSearch`), oturum açmış kullanıcının görmesine izin verilen her şeyi arar. Ctrl+K veya ⌘K (ya da
kendi arama alanı olmayan sayfalarda `/`) bu alana odaklanır.

- **Etkileşim düzeni.** `role="group"` bölümleri ve `role="option"` satırlarından oluşan bir liste kutusu içeren ARIA birleşik giriş kutusu (`role="combobox"`, `aria-expanded`, `aria-controls`, `aria-autocomplete="list"`,
  `aria-activedescendant`). Odak alanda kalır: ↑ ve ↓
  etkin seçeneği değiştirir (uçlarda başa veya sona döner), Enter seçeneği açar, Tab ve Shift+Tab sonraki veya önceki grubun ilk seçeneğine gider, Escape
  kapatır (veya tek bir gruptan tüm sonuçlara döner). Etkin bir seçenek yokken Enter tuşu ve son seçenek olan *Tüm sonuçları göster:
  "…"*, arama sayfasını sorguyla açar. Tüm gruplar yanıt verdiğinde nazik öncelikli bir canlı bölge sonuç sayısını duyurur.
  `ci.js` (`ci.palette`), tarayıcının bu tuşlara ilişkin varsayılan eylemlerini engeller, dışarıya tıklandığında veya odak dışarı taşındığında kapatır, etkin
  seçeneği kaydırarak görünür kılar ve son aramaları ve açılan öğeleri kullanıcı başına `localStorage` içinde saklar (`ci-gs-recent:<user>`, her birinden altı adet).
- **Gruplar** (`ContextIndex.Web.QuickSearch`), her biri açtığı sayfayla aynı yetkilendirmeye tabidir: *Sayfalar ve ayarlar* (etiketler arayüz
  dilinde ve İngilizce olarak eşleştirilir; yönetici öğeleri yalnızca yöneticiler içindir), *Eylemler*, *Projeler*, *Kod ve belgeler* (okunabilir
  projelerde anahtar kelime araması), *Varlıklar ve semboller*, *Sohbet konuşmaları* (kullanıcının kendi konuşmaları; başlık ve sorulara göre, asla yanıtlara göre değil),
  *Günlükler* (okunabilir projelerin dizinleme günlüğü kayıtları: en son 5.000 kaydın tanılama bilgileri ve en son
  500 çalışmanın hataları; mesaj, dosya, aşama veya bileşene göre; kullanıcının yönetemediği projeler için sunucu yolları gizlenir ve aranamaz; bir
  kayıt, ait olduğu çalışmanın günlüğünü kendi dosyasına göre filtrelenmiş olarak açar), *API anahtarları*, *Modeller* (yöneticiler: kurulu tüm sohbet ve embedding modelleri;
  oturum açmış diğer kullanıcılar: yalnızca sohbet etkin olduğu sürece sohbette seçmelerine izin verilen sohbet modelleri, görünen ada göre) ve yöneticiler için
  *Eklentiler* (yalnızca onaylanmış, değiştirilmemiş bir paketten etkin olan eklentiler), *Kullanıcılar*, *OAuth istemcileri* ve *Denetim günlüğü* (en
  son 5.000 kayıt). Tüm kurallar sunucuda `QuickSearchService` tarafından denetlenir, bileşen tarafından değil. Grup başına en fazla beş öğe;
  *Tümünü göster: …* bir grubu en fazla 25 öğeyle listeler.
- **Performans.** Sayfalar, ayarlar ve eylemler bellekte hemen eşleştirilir. 150 ms'lik bir duraklamadan sonra veritabanı grupları
  devre dışında (`CircuitWork`) çalışır ve yanıt verdikçe görünür; her tuş vuruşu önceki sorguyu iptal eder. `QuickSearchPerformanceTests`,
  her grubu ölçer.
- **Yerleşim.** Sonuçlar alanın altında, en az 600 px genişliğinde açılır; 720 px altında alan ve sonuçlar tam ekran bir
  panele dönüşür. Başlıklar metinlerinin yönünü alır (`dir="auto"`); yollar ve kod satırları Arapçada soldan sağa kalır. Eşleşmeler
  `Highlight` ile işaretlenir.

## Hareket {#motion}

Her biri **tek bir sabit anlam** taşıyan on beş animasyon: aynı şey daima aynı şekilde hareket eder, başka hiçbir şey hareket etmez. Animasyonlar,
gerçek amblem geometrisinden (depodaki `docs/brand/README.md`: 64 birimlik ızgara, 32 px ve altında basitleştirilmiş favicon geometrisi) ve token'lardan,
yalın CSS ve SVG ile (SMIL yalnızca `Orbit` ve `SparkMorph` için) `wwwroot/css/motion.css` içinde oluşturulur ve yalnızca bileşenleri
(`Components/UI`) aracılığıyla kullanılır. Yönetici sayfası `/ui-kit`, her birini normal ve azaltılmış hareketle, geçerli temada canlı olarak gösterir.

| # | Bileşen | Anlam | Nerede |
|---|---|---|---|
| A1 | `IndexScan` | Genel yükleme: dizin çizgileri çizilerek belirir | Sayfa ve bölüm yükleme (`Block`), oturum açıldıktan sonraki ilk yükleme (`Routes` *Yetkilendiriliyor*), bir belgenin ek satırları, indirilen bir dosyanın doğrulanması |
| A2 | `FrameSweep` | Meşgul düğme / satır içinde kısa bekleme | `Button Loading` (tek renkli, düğmenin renginde; günlük e-postası, dışa aktarmalar ve oturum açma yöntemlerinde de), statik hesap sayfalarında gönderimden sonra gönder düğmesi (oturum açma, iki faktörlü doğrulama, oturum açma bağlantısı, kurtarma, kurulum: `js/motion.js`, yerleşimdeki `#ci-busy-mark` öğesini kopyalar), yol denetimleri, genel aramanın *Aranıyor* durumu, sohbet kuyruğu, model yükleme ve araç aramaları, yeniden bağlanma iletişim kutusu |
| A3 | `Breathe` | Canlı / sağlıklı | Sistem izleyicisi canlı görünümü, Günlükler canlı takibi, Gözlemlenebilirlik *Dışa aktarılıyor* durumu, izleme modundaki bir proje (*Değişiklikler izleniyor*), uzak MCP uç noktası (*MCP istemcileri dinleniyor*) |
| A4 | `Orbit` | Arka plan etkinliği | `StatusChip Running` (zamanlanmış olanlar dahil dizinleme çalışmaları; yüklenen model örnekleri) |
| A5 | `SparkMorph` | Bir yanıt başlar | Yazılmakta olan yanıtın avatarı: marka noktası asistanın ışıltısına dönüşür, ardından titreşir |
| A6 | `Assemble` | Uygulama başlangıcı | Sunucu seçilen veritabanıyla yeniden başlatılırken ilk çalıştırma kurulumu |
| B1 | `ThinkingShimmer` | Model akıl yürütür | Sohbetin *Düşünüyor* aşaması ve açık akıl yürütme paneli; model yüklemesinin geçerli adımı |
| B2 | `SourcesFlyIn` | Bilgi getirme | Sohbetin arama aşamaları (*Dizinlenmiş kaynaklarda aranıyor*, *Web'de aranıyor*, *n kaynak okunuyor*): getirilen her kaynak için bir kart, bir kez oynatılır |
| B3 | `Constellation` | Bir graf hesaplanır | Bilgi Gezgini araması, etki analizi, bir varlığın izi, etkisi ve diyagramı, graf gezgini |
| B4 | `StreamCaret` + `StreamText` | Akış | Yazılmakta olan yanıt: parlayan bir imleç ve son güncellemeden bu yana eklenen sözcüklerin yavaşça belirmesi |
| B5 | `Skeleton` | Veri yükleme | Tablolar (`DataTable`), raporlar, analiz ve izleme sayfaları, kullanım ve istatistikler, denetim günlüğü |
| B6 | `TypingIndicator` | Model yazar | İlk sözcüklerden önce sohbetin aşama satırı, konuşma listesi (*Yanıtlıyor…*), giriş alanının altındaki model etiketi, yüklemenin geçerli adımı |
| B7 | `ModelWarmupMeter` | Yerel bir model yüklenir | Yanıt bekleme alanı ve model kartı (kompakt satır): yüklemenin gerçek yerleşimine göre GPU veya CPU üzerindeki her katman için bir hücre |
| B8 | `LogoProgress` | İlerlemesi belirli işlem | Model ve güncelleme indirmeleri, eklenti karşıya yüklemeleri, dizinleme çalışmaları, embedding'ler, yerleşimi belirlenene kadar model yüklemesi |
| B9 | `AuraBorder` | Uzun bir görev | 8 saniyeden sonra proje araçlarını kullanan bir yanıt; aynı anda bir tane (en maliyetli olanı) |

- **Daima sözcükler, asla yalnızca hareket değil.** Yükleme durumları, metinlerini içeren durum bölgeleridir (görünür veya ekran okuyucular için: `IndexScan`,
  `Constellation`, `Assemble`, `Skeleton`, `SourcesFlyIn` durum satırı); ilerleme, `aria-valuenow` ve aynı sözcükleri içeren
  bir `aria-valuetext` ile `role="progressbar"` kullanır (`LogoProgress`, `ModelWarmupMeter`); `ThinkingShimmer` gerçek metindir; işaretlerin kendileri
  `aria-hidden` kullanır. Meşgul bir `Button`, `aria-busy` ve `disabled` durumlarını korur; akış hâlindeki bir yanıt `aria-busy` durumunu korur. Isınma göstergesinin CPU hücreleri
  taralıdır ve gösterge her iki cihazı da adlandırır.
- **Azaltılmış hareket.** `prefers-reduced-motion` altında (ilk çizimden önce ayarlanan `html.ci-rm`) ve herhangi bir `.is-reduced` içinde (her
  bileşenin `Reduced` özelliği vardır): A1 yavaş bir parlaklık dalgası, A2 statik amblem, A3 nokta sönükleşir ve geri döner, A4 nokta yerinde kalır, A5 ve A6
  tamamlanmış amblem, B1 düz metin, B2 kartlar doğrudan görünür, B3 tamamen çizilmiş graf, B4 sabit imleç, B5 ve B6 sabit çizgiler, B7
  yanıp sönme yok, B8 yumuşatma yok (ilerleme güncellenmeye devam eder), B9 parlamayan sabit bir halka. Betikler olmadan `base.css`,
  medya sorgusu altında tüm animasyonları durdurur (animasyonlar hemen sona erer ve geçişler kapatılır: çok kısa bir süre yerine `transition-duration: 0s`,
  böylece stil değişikliği aynı karede görünür).
- **Performans.** Efektin izin verdiği yerlerde dönüşüm ve opaklık kullanılır (parıltı, kartlar, nokta); çizgi animasyonları birkaç SVG
  yolunu yeniden boyar; B9 her karede bir halkayı ve bulanık bir parlamayı yeniden boyar ve tek bir uzun görevle sınırlıdır. Hiçbir animasyon yerleşimi değiştirmez (hale
  içerik kutusunun dışına çizilir, model kartının satırı yüksekliğini korur). `js/motion.js`, ekran dışındaki `.ci-motion` köklerini (IntersectionObserver)
  ve gizli sekmeyi işaretler: bunların CSS animasyonları ve SMIL zaman çizelgeleri duraklatılır. Bir animasyonun döngüsel parçaları aynı periyodu paylaşır (aynı
  periyot içinde kademeli gecikmeler), böylece zamanla birbirlerinden kopmazlar; ilerleme daima gerçek değerleri izler, asla bir tanıtım döngüsünü izlemez.
- **Sağdan sola.** Amblemler asla aynalanmaz; ışıltı ve iskelet parıltısı okuma yönünde ilerler, takımyıldızı
  aynalanır, kaynak satır aralıkları soldan sağa kalır.
- **Marka.** Amblemin parçalarını hareket ettirmek yalnızca yükleme durumları için kabul edilen bir istisnadır (`docs/brand/README.md`, "Loading animations");
  statik logo asla hareket etmez.

## Eylemler ve etiketler {#actions-and-labels}

Eylemler ve bilgiler asla birbirine benzememelidir:

- **Eylemler düğmedir.** Bir şey yapan her öğe (kaydeden, varsayılanı ayarlayan, panel açan, eylem çağrısı olarak başka yere götüren),
  bir `Button` bileşenidir (gezinme yapıyorsa `Href` ile). `Variant` vurguyu belirler: ana eylem için primary, normal eylemler için secondary,
  düşük vurgu için ghost, yıkıcı eylemler için danger. Açma/kapatma düğmeleri `Pressed` değerini ayarlar (`aria-pressed`, açık durumda bir onay işareti veya değişen
  bir simgeyle, asla yalnızca renkle değil).
- **Bilgi rozettir.** `Badge` ve `StatusChip` asla etkileşimli değildir: tıklama işleyicisi, bağlantı veya sekmeyle odaklanma noktası içermez. Durumu,
  onu değiştiren eylemlerin yanında belirtirler (varsayılan model "Varsayılan" rozeti gösterir, diğer her model "Varsayılan yap" düğmesi gösterir). Düğmelerin yanında
  rozetler soft veya outline varyantlarını kullanır.
- **Filtre etiketleri yalnızca filtredir.** `FilterChip`, ya bir filtre açma/kapatma düğmesidir (`Pressed`) ya da kaldırma düğmesi
  (`OnRemove`) içeren uygulanmış bir filtredir; ikisi de olmayan bir etiket hata fırlatır. Bağlantıları veya düğmeleri hap ya da etiket biçiminde stillendirmeyin.
- Yapay zekâ sohbetinin paragraf kaynak etiketleri (`.ci-origin`) bilgi amaçlıdır ve asla odaklanılabilir değildir; metindeki atıf işaretleri (`P1`,
  `W1`) bağlantılardır.

## Doğrulama {#validation}

Her doğrulama sorunu bulunduğu yerde gösterilir ve hiçbir şey yalnızca renge dayanmaz:

- **Alan:** `TextField`, `NumberField`, `Select` ve `PathInput`, `Error` (veya hata belirten bir `State`) alır: hata kenarlığı, alanın
  altında simgeli mesaj, `aria-invalid="true"` ve mesajı işaret eden `aria-describedby`. Doğrulanan alanlara sabit bir `Id` verin.
- **Bölüm:** `Section ErrorCount="n"`, hata kenarlığını ve başlangıç kenarında (Arapçada sağda) bir işaret çizer ve başlığa "n
  sorun" etiketi ekler (bkz. [Yerelleştirme: Sayılar ve çoğullar](./localization.md#counts-and-plurals)).
- **Sihirbaz:** `Stepper Invalid`, sorun içeren adımları işaretler (onay işareti yerine "!" ve "Kontrol edilmeli").
- **Özet:** `ErrorSummary Issues=… Attempt=…`, her sorunu, ilgili alana kaydırıp odağı o alana taşıyan (`ci.form.focusField`)
  "Etiket: mesaj" düğmesi olarak listeleyen bir uyarı kutusudur. `Attempt` değiştiğinde (bir gönderim başarısız olduğunda), odak bir
  kez ilk sorunun alanına taşınır.
- `AppComponentBase` sınıfından türetilen **sayfalar**, `ValidationAttempt`, `IssuesFor(new ValidationField(key, label, id), …)`
  (servisin doğrulama anahtarlarını form sırasına göre özet girdilerine dönüştürür), `IssuesOnlyFor` ve `ErrorCountFor(keys)` alır.
- **Gönderim düğmeleri etkin kalır.** Nedeni başka bir yerde açıklanan devre dışı bir düğme yerine, gönderim işlemi eksikleri listeler,
  işaretler ve odağı ilgili yere taşır. Zorunlu değerler ilk denemeden sonra, geçersiz değerler ise yazma sırasında işaretlenir.
- Renkler: kenarlıklar ve işaretler için `error` (`surface` üzerinde metin dışı 3:1: koyu temada 8,3, açık temada 4,7), mesajlar için
  `error-text` (`error-soft` üzerinde koyu temada 9,4, açık temada 5,9).

## Yeniden bağlanma {#reconnection}

Sunucuyla canlı bağlantı (Blazor devresi) koptuğunda `Components/Layout/ReconnectModal.razor`, temayı yok sayan çatının varsayılan
iletişim kutusu (koyu temanın açık renkli metniyle beyaz bir kutu) yerine kalıcı bir iletişim kutusu gösterir.

- **Sunucu olmadan çalışır.** `App.razor` onu etkileşimli ağacın dışında, her sayfaya statik olarak işler: tüm durumların metinleri
  arayüz dilinde işaretlemededir, geri sayım çoğul kategorisi başına bir kalıptır (`data-retrying`) ve renkler tema belirteçleridir;
  böylece sunucuya ulaşılamazken tema değiştirildikten sonra da `data-theme` değerini izler.
- **Durumlar.** `wwwroot/js/reconnect.js`, `blazor.web.js` tarafından gönderilen `components-reconnect-state-changed` olaylarını izler:
  yeniden bağlanma (A2 `FrameSweep`), sonraki denemeye kadar geri sayım (betikte yinelenen `PluralRules` çoğul kuralları), çatı
  denemeyi bıraktığında **Yeniden dene** ve **Sayfayı yeniden yükle** ile *Sunucuya ulaşılamıyor*, **Sürdür** ile *Oturum
  duraklatıldı*; sunucunun artık tanımadığı bir devre sayfayı yeniden yükler.
- **Erişilebilirlik.** `showModal()` ile açılan yerel bir `<dialog>` (arkasındaki sayfa etkisizdir); adı başlığı, açıklaması iletisidir.
  Her durum kibar bir canlı bölgede bir kez duyurulur (geri sayım duyurulmaz), odak ana eyleme geçer, bağlantı yokken Escape onu
  kapatmaz ve mantıksal özellikler onu Arapçada yansıtır.
- **Testler.** `ReconnectModalTests` (bUnit: dokuz dilin tümünde metinler, sunucunun çoğul biçimlendirmesine karşı geri sayım
  biçimleri) ve `ReconnectDialogTests` (E2E: tarayıcı devrenin bağlantılarını reddeder; açık temada karşıtlık, İngilizce ve Arapça,
  başarısız durum ve toparlanma).

## Content-Security-Policy {#content-security-policy}

Uygulamanın her sayfası bir Content-Security-Policy ve her yanıta özgü bir nonce ile sunulur
(`src/ContextIndex.Web/Security/ContentSecurityPolicy.cs`):

```text
default-src 'self'; script-src 'self' 'nonce-…';
style-src 'self' 'unsafe-inline'; style-src-elem 'self' 'nonce-…'; style-src-attr 'unsafe-inline';
img-src 'self' data:; font-src 'self' data:; connect-src 'self' ws://<host> wss://<host>; frame-ancestors 'none'; base-uri 'self';
form-action 'self' <form targets>; object-src 'none'
```

Bunun bileşenler için anlamı:

- **Betikler**: `wwwroot/js` altındaki dosyalar veya nonce taşıyan satır içi betikler (`ContentSecurityPolicy.Nonce(HttpContext)`):
  Blazor içe aktarma haritası, API başvuru sayfası ve kurulum sayfası bunu yapar. Betikler için `'unsafe-inline'` yoktur; diğer tüm
  satır içi betikler veya olay işleyici öznitelikleri engellenir.
- **Stil öğeleri**: bu kökene ait stil sayfaları, **nonce içeren** satır içi `<style>` öğeleri; başka hiçbir şey. Yeniden bağlanma iletişim kutusu uygulamanın kendisine aittir
  ([Yeniden bağlanma](#reconnection)); bu nedenle Blazor, varsayılan iletişim kutusunun satır içi stil sayfasını hiçbir zaman eklemez. API başvurusu (Scalar), oluşturduğu stil öğelerine nonce değerini `<meta property="csp-nonce">` ve `js/api-docs-csp.js`
  aracılığıyla verir. Nonce içermeyen, sonradan eklenen `<style>` öğeleri engellenir.
- **Stil özniteliklerine** izin verilmeye devam edilir (`style-src-attr 'unsafe-inline'`): bileşenler dinamik genişlikleri,
  yükseklikleri, renkleri ve konumları (ilerleme çubukları, göstergeler, grafikler, graf gezgini) `style="…"` ile ayarlar.
  Kullanıcıların veya belgelerin sağladığı işaretleme, işlenmeden önce temizlenir (stil öznitelikleri kaldırılır; `SafeMarkdown`, `ChatMarkdown`).
- `style-src 'self' 'unsafe-inline'`, yalnızca `style-src-elem` ve `style-src-attr` desteği olmayan tarayıcılar için yedek kuraldır
  (75 öncesi Chromium, 108 öncesi Firefox, 15.4 öncesi Safari).
- `form-action`, gerektiğinde OIDC yetkili sunucusunu (authority) ve bir OAuth istemcisinin yönlendirme kökenini de listeler; `connect-src`, devrenin
  WebSocket bağlantısına isteğin ana bilgisayarında izin verir.

HTML raporlarının kendilerine ait, daha katı politikaları vardır: özet raporu (`ReportService.HtmlContentSecurityPolicy`) ve tanılama
raporu (`DiagnosticsHtmlReport.ContentSecurityPolicy`), yalnızca kendi stil sayfalarına özetleri aracılığıyla
(`ContentSecurityPolicyHash.Sha256`, LF satır sonları içeren metin üzerinden hesaplanır) ve `img-src data:` kaynağına izin verir,
başka hiçbir şeye izin vermez ve `sandbox` ile sunulur (betik yok, aynı kökene erişim yok).

## Kurallar {#rules}

- **Yalnızca gerçek veriler.** Bileşenler asla örnek değerler göstermez; arka ucun desteklemediği özellikler gizlenir veya bir
  açıklamayla devre dışı bırakılır.
- **Asla yalnızca renk kullanılmaz.** Durum, kesinlik ve doğrulama için rengin yanında simge ve metin de kullanılır.
- **Klavye.** Her eyleme klavyeyle erişilebilir; bileşik arayüz öğeleri (bölümlü denetimler, sekmeler, menüler), ok tuşlarıyla
  gezinen odak kullanır; Ctrl/⌘+K genel aramayı açar, `/` odağı sayfanın kendi arama alanına (yoksa genel aramaya) taşır;
  iletişim kutuları odağı kendi içlerinde tutar ve kapatıldıklarında önceki yerine döndürür.
- **Adlar.** Yalnızca simge içeren düğmeler için `AriaLabel` zorunludur (aksi takdirde bileşen istisna fırlatır); kopyalama
  düğmeleri neyi kopyaladıklarını adlarında belirtir.
- **Canlı bölgeler.** Geçici bildirimler, duyurusu uygun zamanda yapılan bir durum bölgesi kullanır (hatalar: kapatılana kadar
  korunan, hemen duyurulan bir uyarı bölgesi); uzun süren işler, ölçülebildiklerinde belirli bir ilerleme gösterir (`LogoProgress`);
  yükleme durumları animasyonlarını sözcüklerle belirtir ([Hareket](#motion)).
- **Sayfa başlıkları.** Bir sayfa, tarayıcı sekmesindeki başlığını hiçbir zaman doğrudan `PageTitle` ile değil,
  `<BrandedPageTitle>…</BrandedPageTitle>` ile ayarlar: bileşen `· ContextIndex` ekler veya bir marka eklentisinin ürün adını (beyaz
  etiket). Başka bir `PageTitle` kullanıldığında bir test başarısız olur.
- **Gizli bilgiler ve yollar.** Gizli bilgiler bir kez gösterilir (API anahtarı oluşturma) ve bir daha gösterilmez; sunucu
  yolları yalnızca yöneticilere gösterilir.
- **Yerelleştirme.** Tüm metinler kaynak dosyalarından gelir; işaretlemede doğrudan yazılmış İngilizce metin bulunursa eksiksizlik
  testi başarısız olur (bkz. [Yerelleştirme](./localization.md)).
- **Sağdan sola.** Yalnızca mantıksal özellikler kullanılır; yön belirten simgeler otomatik olarak aynalanır; kod, yollar,
  tanımlayıcılar ve tablolardaki sayılar soldan sağa kalır (bkz. [Yerelleştirme: Sağdan sola](./localization.md#right-to-left-arabic)).
- **Duyarlı tasarım.** Kenar çubuğu 1024 px altında bir çekmeceye dönüşür; sayfalar 390 px genişlikte yatay kaymamalıdır. Tablolar
  1200 px ve üzerinde bulundukları kutuya sığar ([duyarlı tablolar](#responsive-tables)); telefonlarda tablonun kendi bölgesi
  içinde kaydırma son çaredir.
- **Kenarlara kadar uzanan sayfalar.** Kök öğesinde `ci-page-fullbleed` bulunan bir sayfa (yapay zekâ sohbeti), üst çubuğun
  altındaki içerik alanını iç boşluk bırakmadan doldurur ve kendi bölgeleri içinde kayar; görsel olarak gizlenen metinlerin
  kaydırma kapsayıcılarının içinde kalması için bu kapsayıcılara `position: relative` verin.

## Duyarlı tablolar {#responsive-tables}

Bir `DataTable`, bulunduğu kutuya sığar: kaydırma bölgesi bir boyut kapsayıcısıdır (`css/tables.css`); dolayısıyla sütunlar, uzun
değerler ve satır eylemleri pencerenin değil, tablonun kutusunun genişliğine uyum sağlar: aynı tablo 1200 px genişlikte tam genişlikte
bir bölüme, 1440 px genişlikte yarım genişlikte bir karta ve bir telefona sığar. `ResponsiveTableTests` (E2E), tablo içeren her sayfayı
1200 ve 1440 px genişlikte kontrol eder.

- **Sütun önceliği.** Daha az önemli sütunları başlıkta ve satır hücresinde `ci-col-{tier}` ile işaretleyin: sütun, yalnızca
  kutu en az belirtilen genişlikteyken gösterilir: `sm` 480 px, `md` 640 px, `lg` 860 px (1200 px genişlikte tam genişlikte bir
  tablo), `xl` 1060 px (1440 px genişlikte tam genişlikte bir tablo), `xxl` 1240 px. İşaretlenmemiş sütunlar her zaman gösterilir.
- **Birleştirilmiş değerler.** `ci-merge-{tier}`, bir öğeyi yalnızca `ci-col-{tier}` sütunları gizliyken gösterir; böylece gizli
  bir sütunun değeri kaybolmak yerine başka bir sütunun altına taşınır (`<div class="ci-cell-sub ci-merge-lg">…</div>`).
- **Uzun değerler.** `<Truncated Text="…" />`, değeri tek satırda tutar, üç noktayla keser ve tam metni araç ipucu olarak
  gösterir; tablo büyümeden önce sütun daralır. Sütun sıkıştığında başlıklar sözcük aralarından alt satıra geçer.
- **Satır eylemleri.** `<RowAction Icon Label AriaLabel OnClick|Href />` içeren `<RowActions>`: satırda düğmeler, `LabelsFrom`
  eşiğinin altında yalnızca simgeleri (etiket erişilebilir ad olarak kalır ve araç ipucuna dönüşür; `Labels="false"`: her zaman
  simgeler), `MenuBelow` eşiğinin altında tek bir *Eylemler* menüsü gösterilir. Ek öznitelikler (`data-testid`) yalnızca satırdaki düğmeye gider.
- **MinWidth.** `DataTable MinWidth`, masaüstü genişliği değil, telefonlar için yedek çözümdür (bu genişliğin altında tablo kendi
  bölgesi içinde kayar): değeri küçük tutun (320 px) ve önceliklerin tabloyu sığdırmasına izin verin.

## Testler {#tests}

- bUnit (`tests/ContextIndex.Web.Tests`): bileşen davranışı (`UiComponentTests`, `SharedComponentTests`,
  `MotionComponentTests` içindeki hareket kataloğu), form doğrulama
  (`FormValidationUiTests`), sayfalar, genel arama (`GlobalSearchUiTests`), yerelleştirme.
- Playwright (`tests/ContextIndex.E2ETests`): rol ve etiket bulucuları ile `data-testid` öznitelikleri; `MotionTests`, her durumun
  hangi animasyonu gösterdiğini (her bileşenin `data-motion` özniteliği) kaydeder ve azaltılmış sürümleri ve ekran dışında duraklatmayı kontrol eder;
  `ResponsiveAndAccessibilityTests`,
  390 px genişliğindeki bir görüntü alanını yatay taşma açısından kontrol eder ve ana sayfalarda yapısal erişilebilirlik kontrolleri
  (adlar, etiketler, sayfa bölgeleri, ARIA başvuruları, yinelenen kimlikler) çalıştırır; `ContentSecurityPolicyTests`, politikayı gerçek bir tarayıcıda kontrol eder.

## Bileşen sayfasının bölümleri {#ui-kit-sections}

`/ui-kit` sayfası (yöneticiler) şu bölümlere ayrılır: <span class="ci-ui" data-key="KitButtons">Düğmeler ve kimlik</span>, <span class="ci-ui" data-key="KitInputs">Giriş alanları</span>, <span class="ci-ui" data-key="KitStatus">Durum, kesinlik ve rozetler</span>, <span class="ci-ui" data-key="KitFeedback">Geri bildirim ve katmanlar</span>, <span class="ci-ui" data-key="KitData">Veri tablosu</span>, <span class="ci-ui" data-key="KitStates">Boş, hata ve erişim reddedildi durumları</span>, <span class="ci-ui" data-key="KitCharts">Metrikler ve grafikler</span>, <span class="ci-ui" data-key="KitEvidence">Kod, kanıt ve graf</span>, <span class="ci-ui" data-key="KitMotion">Animasyonlar</span>.

## İlgili sayfalar {#related-pages}

- [Yerelleştirme](./localization.md).
- [Belgeler ve ekran görüntüleri](./documentation.md): belge sitesi aynı renk token'larını ve yazı tiplerini kullanır.
- [Mimari](./architecture.md).
- [Testler](./testing.md).

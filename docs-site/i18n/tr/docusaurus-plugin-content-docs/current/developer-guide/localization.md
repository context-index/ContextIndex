---
title: "Yerelleştirme"
description: "Dokuz arayüz dili: kaynak dosyaları, dilin nasıl seçildiği, sağdan sola Arapça düzeni, biçimler, yazı tipleri, metin ve dil ekleme ve bunları denetleyen testler."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Web arayüzü dokuz dilde kullanılabilir. Bu sayfa, metinlerin nerede bulunduğunu, bir isteğin dilinin nasıl belirlendiğini,
sağdan sola düzenin işaretleme ve stiller açısından ne anlama geldiğini ve testleri bozmadan nasıl bir metin veya yeni bir dil ekleneceğini açıklar.

HTTP API, MCP araçları ve günlükler bilinçli olarak **İngilizce** kalır: mesajları sabittir ve aranabilir. Arayüz, aynı servis
mesajlarını çevrilmiş olarak gösterir (bkz. [Servis mesajları](#service-messages)).

## Dokuz dil {#the-nine-languages}

Liste, dil seçicideki sırasıyla `src/ContextIndex.Web/UiLanguages.cs` dosyasında bulunan `UiLanguages.All` listesidir. İstek
yerelleştirme ara yazılımı, `/culture/set` uç noktası ve dil seçici bu listeyi okur.

| Kod | Dil (kendi dilindeki adı) | Seçicideki bayrak | Yön | Notlar |
|---|---|---|---|---|
| `en` | English | Amerika Birleşik Devletleri (`us.svg`) | soldan sağa | Varsayılan ve yedek dil (nötr kaynaklar) |
| `de` | Deutsch | İsviçre (`ch.svg`) | soldan sağa | Samimi "du" hitabı, İsviçre Standart Almancası yazımı |
| `ar` | العربية | Suriye (`sy.svg`, 2025'te kabul edilen güncel bayrak) | **sağdan sola** | Modern Standart Arapça |
| `tr` | Türkçe | Türkiye (`tr.svg`) | soldan sağa | |
| `fr` | Français | Fransa (`fr.svg`) | soldan sağa | |
| `es` | Español | İspanya (`es.svg`) | soldan sağa | İspanya |
| `it` | Italiano | İtalya (`it.svg`) | soldan sağa | |
| `pt` | Português | Portekiz (`pt.svg`) | soldan sağa | Avrupa Portekizcesi |
| `el` | Ελληνικά | Yunanistan (`gr.svg`) | soldan sağa | |

:::note[Makine destekli çeviriler]

İngilizce ve Almanca metinlerin bakımı proje tarafından yapılır. Diğer diller yapay zekâ yardımıyla çevrilmiştir ve
otomatik olarak (eksiksiz anahtar kümesi, yer tutucular, boş değer bulunmaması) ve arayüz incelenerek denetlenir, ancak henüz ana dili bu diller olan kişilerce incelenmemiştir.
Ana dili ilgili dil olan kişilerin düzeltmeleri memnuniyetle karşılanır: bir çekme isteği ile `SharedResource.<code>.resx` dosyasını değiştir (bkz.
[Katkıda bulunma](./contributing.md)).

:::

## Metinlerin bulunduğu yer {#where-the-texts-live}

Tüm kaynak dosyaları `src/ContextIndex.Web/Resources/` klasöründedir. İngilizce, nötr kaynak dosyasıdır (dil eki yoktur); diğer her
dil için kaynak kümesi başına bir dosya bulunur.

| Kaynak kümesi | Dosyalar | Okuma yöntemi | İçerik |
|---|---|---|---|
| `SharedResource` | `SharedResource.resx` ve `SharedResource.<code>.resx` (sekiz dosya) | `IStringLocalizer<SharedResource>` (bileşenlerdeki `L[...]`) | Arayüzdeki tüm metinler ve servis mesajlarının `Svc_<Code>` çevirileri |
| `ApiDocs` | `ApiDocs.resx` ve `ApiDocs.<code>.resx` (sekiz dosya) | `ApiDocsLocalizer` | `/api/docs` adresindeki API başvurusu için OpenAPI belgesinin insanlar tarafından okunabilen metinleri |
| `ScalarUi` | `ScalarUi.resx`, `ScalarUi.it.resx`, `ScalarUi.tr.resx`, `ScalarUi.el.resx` | `ApiReferenceLocalization` | Scalar'ın sağlamadığı diller için API başvurusunun (Scalar) arayüz metinleri |

Bir dilde eksik olan anahtar için, o dilin her kültüründe İngilizce metin kullanılır (`pt-PT` ve `pt-BR` `pt` dosyasını,
`de-CH` `de` dosyasını kullanır).
Her değişiklik, metinlerini aynı değişiklikte dokuz dilin tamamında ekler. Yalnızca İngilizcede bulunan bir anahtar **bekleyen bir çeviridir**:
varsayılan olarak testler başarısız olmak yerine bekleyen anahtarları (sayılarını ve ilklerini) bildirir. CI testleri
`CONTEXTINDEX_STRICT_TRANSLATIONS=1` ile çalıştırır; bu modda bekleyen bir çeviri başarısız olur, böylece hiçbiri `main` dalına veya bir sürüme ulaşmaz (bkz. [Testler](#tests)).

### Anahtar adları {#key-names}

Anahtarlar PascalCase biçimindedir ve ilgili metinlerin birlikte sıralanması için genellikle ait oldukları alanın önekiyle başlar. En yaygın önekler:
`Ai` (yerel yapay zekâ modelleri), `Chat`, `Ntf` (bildirimler), `Plugin`, `Mon` (izleme), `Gx` (graf gezgini), `Model`, `Project`,
`Upd` (güncellemeler), `Diag` (tanılama), `Db`, `Database` ve `Storage`, `Rn` (sürüm notları), `Gs` (genel arama), `Nav`
(gezinme), `Setup` ve servis mesajları için `Svc_`. Metnin ait olduğu sayfanın veya bileşenin önekini seç.

### Sayılar ve çoğullar {#counts-and-plurals}

Sayı içeren bir metin, ICU tarzı bir çoğul argümanı kullanır; böylece "1 proje" ve "2 proje" olarak okunur ve Arapça için altı biçim sağlanır:

```xml
<value>{0, plural, one {# project} other {# projects}}</value>                         <!-- en -->
<value>{0, plural, zero {# مشروع} one {مشروع واحد} two {مشروعان} few {# مشاريع} many {# مشروعًا} other {# مشروع}}</value>  <!-- ar -->
```

- `IStringLocalizer<SharedResource>`, `PluralStringLocalizer` uygulamasını kullanır (`AddUiLocalization()`): `L["ProjectCount", n]`,
  arayüz dilinin çoğul kurallarına göre biçimi seçer (`Localization/PluralFormat.cs`, CLDR). İngilizce, Almanca, Türkçe, İspanyolca, İtalyanca, Avrupa
  Portekizcesi ve Yunancada `one` (tam olarak 1) ve `other`; Fransızcada `one` (0 ve 1) ve `other`; Arapçada `zero`, `one`, `two`,
  `few` (3–10), `many` (11–99) ve `other` bulunur. `=0 {…}` gibi tam bir biçim, kategorilere göre önceliklidir.
- `#`, iletildiği hâliyle sayıdır (`{0}` gibi biçimlendirilir); bir biçim başka yer tutucular (`{1}`) içerebilir. Sayılan her isim için
  bir argüman kullan: `{0, plural, …} · {1, plural, …}`. Argüman bir sayı veya önceden biçimlendirilmiş bir sayı ("1.234") olabilir.
- Her dil tam olarak kendi kategorilerini sağlar ve her biçim `#` gösterir (Arapça sıfır, bir ve ikiyi sözcüklerle yazabilir: "مشروع واحد",
  "مشروعان"). Biçim içindeki fiil ve sıfatların uyumlu olmasını sağla ("1 dosya başarısız oldu" / "2 dosya başarısız oldu"). Asla "(s)" yazma.
- Bildirimler, alıcının dilinde aynı kuralları kullanır (`ResxNotificationTextLocalizer`). Servis mesajları (`Svc_*`),
  çeviriyi bulmak için eşleştirildiğinden sunucunun İngilizce metnini aynen korur. Başka bir modülün kendisinin biçimlendirdiği metinler
  (tanılama raporu, `DiagRpt*`) düz biçim dizeleri olarak kalır.

### Servis mesajları {#service-messages}

Servislerin doğrulama ve etki alanı hataları, `ContextIndex.Core.Text.ServiceMessages` içinde İngilizce şablonlardır; örneğin
`A project with id '{0}' already exists.` HTTP API bunları İngilizce döndürür. Arayüz, bunları
`ServiceMessageLocalizer` ile çevirir: mesaj, İngilizce şablonlarla eşleştirilir ve `Svc_<Code>` kaynağı (burada
`Svc_ProjectIdExists`) yakalanan argümanlarla biçimlendirilir. Şablonu veya kaynağı olmayan bir mesaj
değiştirilmeden gösterilir. Bu nedenle `ServiceMessages` içindeki yeni bir şablon için dokuz `SharedResource` dosyasının tümünde `Svc_<Code>` gerekir.

## Bir isteğin dili nasıl belirlenir {#how-a-request-gets-its-language}

`ContextIndexWebHost`, varsayılan kültür olarak İngilizceyi, desteklenen kültürler olarak dokuz dili
ve tek bir istek kültürü sağlayıcısını kullanarak `UseRequestLocalization` çağrısı yapar: dil seçicinin ayarladığı `.AspNetCore.Culture` kültür çerezi. Çerez
olmadan arayüz İngilizcedir. Ne tarayıcının `Accept-Language` üst bilgisi ne de sorgu dizesindeki `?culture=` / `?ui-culture=`
dili değiştirir; dolayısıyla Almanca olarak ayarlanmış bir tarayıcı, kullanıcı bir dil seçene kadar İngilizce gösterir. Tanılama paketi
de çerezi izler; kültür parametreleri yoktur.

Dokuz kültürden biri olmayan bir kültür (örneğin `ja`) için İngilizce kullanılır; bölgesel bir kültür kendi dilini kullanır (`de-CH` için
`de`, `ar-SY` için `ar` kullanılır).

### Dil seçici {#the-language-picker}

Seçici (`Components/UI/LanguageSwitch.razor`), üst çubukta ve oturum açma, kurulum ve onay sayfalarında bulunur. Her dil,
`/culture/set?culture=<code>&returnUrl=…` adresine (`Security/AccountEndpoints.cs`) bir bağlantıdır; bu uç nokta:

- `.AspNetCore.Culture` kültür çerezini **bir yıl** boyunca saklar (HttpOnly, `SameSite=Lax`, zorunlu olarak işaretlenmiş);
- oturum açmış bir kullanıcı için dili, kullanıcının **bildirim dili** olarak da saklar: e-posta, Telegram ve webhook bildirimleri,
  kullanıcının en son seçtiği dilde yazılır;
- `returnUrl` adresine geri döner (yalnızca yerel adresler). Bilinmeyen bir kod hiçbir şeyi değiştirmez.

Seçici, bir `<details>` açılır öğesidir: düğme geçerli bayrağı ve kısa kodu (`EN`, `AR` …) gösterir ve ekran okuyucular için
"Dil: English" (`LanguagePickerLabel`) olarak adlandırılır; liste, her dilin bayrağını ve kendi dilindeki adını gösterir. Betik
olmadan çalışır; `wwwroot/js/ci.js`, ok tuşlarını, Home/End ve Escape tuşlarını ve dışarı tıklandığında kapanmayı ekler. Bayraklar dekoratiftir
(`alt=""`); Windows bayrak emojilerini görüntülemediği için [flag-icons](https://github.com/lipis/flag-icons) kaynağından alınan, uygulamanın kendisinin barındırdığı SVG dosyalarıdır
(MIT, `wwwroot/lib/flag-icons`, `THIRD-PARTY-NOTICES.md` dosyasında listelenmiştir).

### Canlı güncellemeler kullanıcının kültürünü korur {#live-updates-keep-the-users-culture}

Kültür, yürütme bağlamıyla birlikte aktarılır. Arka plan iş parçacığının tetiklediği bir olay (dizinleyicinin ilerlemesi, sistem örnekleyicisi, bir
indirme, zamanlayıcı, başka bir kullanıcının değişikliği), aksi hâlde sayfayı o iş parçacığının kültürüyle oluşturur: kullanıcınınki yerine sunucunun dili ve saat
biçimiyle. `CircuitCulture`, bir bileşen oluşturulduğunda devrenin kültürlerini yakalar;
`CultureAwareComponentBase` ve `CultureAwareLayoutComponentBase` (`Components/UI` içinde) bunları her `InvokeAsync` çağrısında uygular. Sayfalar
bunu `AppComponentBase` aracılığıyla alır. Arka plan olaylarını görüntüleyen yeni bileşenleri bu temel sınıflardan birinden türet
(`CircuitCultureTests`).

## Biçimler {#formats}

Tarihler ve sayılar, arayüz dilinin biçimlendirme kültürünü kullanır (`UiLanguages.FormattingCulture`). Arapça, teknik
veriler için istisnadır: Latin rakamları (0-9), ondalık ayırıcı olarak `.`, gruplama ayırıcı olarak `,`, Miladi takvim, sayısal tarihler
`dd/MM/yyyy` (`20/11/2026`) ve çift yönlü denetim karakterleri içermeyen 24 saatlik saatler (`HH:mm`, `HH:mm:ss`). Arayüz çoğunlukla,
kullanıcıların günlükler, kod ve diğer araçlarla karşılaştırdığı boyutları, gecikmeleri, sürümleri, satır numaralarını ve zaman damgalarını gösterir.

## Sağdan sola (Arapça) {#right-to-left-arabic}

`Components/App.razor`, `<html lang="@UiLanguages.Current.Code" dir="@UiLanguages.Current.Direction">` öğesini oluşturur; böylece Arapça sayfalar
`dir="rtl"` değerine sahip olur. Stiller aşağıdaki kurallara uyduğu sürece düzen kendiliğinden aynalanır:

- **Yalnızca mantıksal özellikler.** `margin-inline-start/end`, `padding-inline`, `inset-inline-start/end`, `border-inline-start/end`,
  `text-align: start/end`, `float: inline-end`; düzen için asla `left`/`right` kullanma. Böylece arayüz kabuğunun ızgarası kenar çubuğunu sağa yerleştirir;
  çekmeceler, menüler, geçici bildirimler ve açılır menüler aynalanmış taraftan açılır. Fiziksel değerler yalnızca geometrinin aynalanmaması
  gereken yerlerde korunur (kod satırı numaraları, graf sahnesi, grafik çizim alanları, ortalanmış bir araç ipucu).
- **Yön belirten simgeler aynalanır.** `Icon`; oklara, köşeli oklara, daraltma/genişletme, gönderme ve oturumu kapatma simgelerine
  `ci-icon-flip` ekler (`Icons.IsDirectional`), `css/rtl.css` ise bunları aynalar. "İleri" yönünü gösteren metin okları için `ci-flip-rtl` kullan. İçerik haritası
  ayırıcısı da aynalanır.
- **Soldan sağa adalar.** Kod (`code`, `pre`, `kbd`, `samp`, kod blokları ve kaynak görüntüleyici), eş aralıklı değerler (`ci-mono`:
  yollar, tanımlayıcılar, anahtarlar, sürümler), tablolardaki sayılar (`ci-num`), kaynak göstergesi, graf tuvali ve grafik çizim alanları
  soldan sağa kalır (`direction: ltr; unicode-bidi: isolate`). Sırası değiştirilmemesi gereken diğer öğelere `ci-ltr` ekle. Arama
  alıntıları ve belge satırları `unicode-bidi: plaintext` kullanır; böylece her satır kendi metninin yönünü alır.
- Arapça metinde **harf aralığı kullanılmaz**: harf aralığı, birleşik harfleri birbirinden ayırır. `css/rtl.css`, kod ve
  `ci-mono` dışındaki her şey için `letter-spacing: 0` ve biraz daha yüksek satırlar ayarlar. "ContextIndex" yazı logosu Latin harfleriyle kalır ve aralığını korur.
- **Grafikler ve graflar**, soldan sağa eksenlerini ve düzenlerini korur; gösterge açıklamaları, araç çubukları ve etiketler sayfanın yönünü izler.

`css/rtl.css`, yalnızca mantıksal özelliklerin ifade edemediği kuralları içerir. Bileşen kapsamlı stillerden sonra yüklenir.

## Yazı tipleri {#fonts}

Yazı tipleri `src/ContextIndex.Web/wwwroot/fonts` içinde uygulamanın kendisi tarafından barındırılır (SIL Open Font License 1.1, lisans dosyaları `OFL-*.txt`);
arayüz bir yazı tipi hizmetinden hiçbir şey yüklemez. `css/fonts.css`, bunları `unicode-range` ile tanımlar; böylece tarayıcı bir alt kümeyi
yalnızca sayfada o alt kümenin karakterleri bulunduğunda indirir.

| Yazı tipi | Alt kümeler | Kullanım alanı |
|---|---|---|
| Inter | Latin, Genişletilmiş Latin (Türkçe), Yunan | Arayüz metni (`--ci-font-ui`) |
| JetBrains Mono | Latin, Genişletilmiş Latin, Yunan | Kod ve eş aralıklı değerler (`--ci-font-mono`); yazı tipi yığını hemen ardından Noto Sans Arabic yazı tipini listeler; böylece eş aralıklı bir öğe içindeki Arapça metin birleşik harflerini korurken Latin harfleri ve rakamlar eş aralıklı kalır |
| Noto Sans Arabic | Arap | Arapça metin |
| Space Grotesk | Latin, Genişletilmiş Latin | Yazı logosu ve vitrin metni (`--ci-font-display`) |

Diğer yazı sistemleri için sistem yazı tipleri kullanılır. Kod veya tanımlayıcı olmayan metinler (sayılar, etiketler) arayüz yazı tipini kullanır; rakamların
hizalanması gereken yerlerde `font-variant-numeric: tabular-nums` kullan.

## Çeviri kuralları {#translation-rules}

- `{0}`, `{1}` … yer tutucularını (doğal sözcük sırası için yeniden sıralayın), ürün ve protokol adlarını, kod tanımlayıcılarını,
  yapılandırma anahtarlarını, dosya adlarını, URL'leri, `<tokens>` öğelerini ve klavye tuşlarını (`Ctrl+K`, `Enter`) aynen koru.
- **Almanca**: samimi hitap ("du", "dein", "dir"; "Wähle", "Speichere" gibi emir kipleri; küçük harfle "du") ve İsviçre
  yazımı: asla "ß" kullanma ("Grösse", "schliessen"). Büyük harfle başlayan "Sie", "Ihr" ve "Ihnen" hiçbir yerde kullanılamaz:
  "onlar" anlamındaki "Sie" ile başlayan bir cümlede bunun yerine özne açıkça belirtilir ("Diese Ordner werden …"); böylece cümle resmî hitap olarak okunamaz.
- **Tüm diller kullanıcıya samimi hitap eder**; bu kural panoyu, API ve CLI başvurusunu, belgeleri, web sitesini, mağazayı ve e-postaları
  kapsar: Almanca "du", İtalyanca "tu", Fransızca "tu", İspanyolca "tú", Portekizce "tu", Yunanca "εσύ", Türkçe "sen"; Arapça, eril tekil
  ikinci kişiyle Modern Standart Arapça olarak kalır. Onaylanmış biçimler sözlükteki `you` maddesinde yer alır:
  - **İtalyanca**: "tu" ("Seleziona" gibi emir kipleri, "puoi", "tuo"); yönetim sayfalarındaki etiketler ve talimatlar kişisiz mastar
    biçimini kullanabilir. Asla "Lei", "Suo" veya resmî emir kipi ("Selezioni") kullanılmaz.
  - **İspanyolca**: "tú" ("Elige", "Introduce", "Haz clic", "Consulta" emir kipleri; "puedes", "tu proyecto"; olumsuz "No cierres";
    "¿Quieres…?", "Asegúrate", "Inténtalo"). Asla "usted", "Elija", "Haga clic", "¿Desea…?", "Asegúrese" kullanılmaz. "Su", "onun" veya
    "onların" anlamına geldiği yerlerde kalır.
  - **Fransızca**: "tu" ("Sélectionne", "tu peux", "ton projet"); asla "vous", "votre" veya "-ez" emir kipleri kullanılmaz.
  - **Portekizce** (Avrupa Portekizcesi): "tu" ("Seleciona", "podes", "o teu projeto", "Tens a certeza?"); asla "você",
    "sizin" anlamında "o seu" veya üçüncü kişi emir kipi ("Selecione") kullanılmaz.
  - **Yunanca**: "εσύ" ("Επίλεξε", "μπορείς", "το έργο σου"); asla "εσείς", "σας" veya "Επιλέξτε" kullanılmaz.
  - **Türkçe**: "sen" ("Seç", "seçebilirsin", "projen"); asla "siz", "-iniz" veya "-in" emir kipleri kullanılmaz. Yer tutucuya
    asla hâl eki ekleme; bunun yerine ifadeyi yeniden kur.
  - **Arapça**: düğmelerde fiil isimleri (حذف، حفظ). `pt`, Avrupa Portekizcesi sözcük dağarcığını kullanır.

  Tüm diller dönüştürüldü ve hiçbir sayfada iki hitap biçimi karışmasın diye her metinde tek bir hitap biçimi kullanır. `FormOfAddressTests`,
  `FormOfAddressTests.Converted` listesindeki her dilin (de, it, es, fr, el, pt, tr; yeni bir dil dönüştürülünce listeye girer ve
  `CONTEXTINDEX_ADDRESS_LANGUAGES=<code>` onu dönüştürme sırasında da denetler) herhangi bir arayüz metninde, API ve CLI başvurusu metninde veya
  belge sayfasında resmî hitap işareti bulduğunda başarısız olur ve her dilde kalan işaretleri sayar (`Formal_markers_left_per_language`; sonuç
  ayrıca `CONTEXTINDEX_ADDRESS_REPORT` ile belirtilen dosyaya yazılır).
  Test bu dosyaların dışındaki metinleri de okur: API gezginini (`ScalarUi`), istemci aracının sistem tepsisi menüsünü (`tray-strings.json`) ve grup ilkesi metinlerini (`.adml`), ayrıca her dil için bir paragraf içeren README dosyalarını. Aynı zamanda üçüncü kişi biçimi olan sözcükler ("puede", "su", "pode")
  işaret sayılmaz: bunları cümleyi okuyarak denetle.
- Kullanıcının bir yapay zekâ asistanına gönderdiği metinler (önerilen sohbet istemleri, oluşturulan pgvector istemi), asistana
  samimi bir dille hitap edebilir.
- Dilin noktalama işaretleri: İspanyolcada `¿…?`, Yunancada soru işareti olarak `;`, Arapçada `؟ ؛ ،`, Fransızca arayüz metinlerinde
  `: ; ? !` öncesinde bölünemez boşluk, İngilizcede bulunduğu yerlerde "…".
- Mevcut çevirilerdeki terminolojiyi koru (proje, kaynak klasör, dizinleme çalışması, varlık, kanıt, parça, embedding …).
  **Arapçanın** aşağıda kendi üslup kuralları vardır.

### Arapça üslup {#arabic-style}

Arapça arayüz, İngilizceden sözcük sözcük çevrilmiş gibi değil, Arapça yazılmış gibi okunmalıdır:

- **"Code"**, bir metinde ilk geçtiği yerde "الكود البرمجي", sonrasında "الكود" olur; **"source code"** "الكود المصدري" olur.
  "شيفرة" hiçbir biçimde kullanılmaz (الشيفرة، الشيفرة البرمجية، الشيفرة المصدرية، شيفرته): `TranslationStyleTests` bu durumda başarısız
  olur. Yerin dar olduğu çok kısa etiketler yalnızca "الكود" veya "كود" kullanabilir (tür etiketi "كود", "نسخ الكود" düğmesi, `{0} كود`).
  "الكود" erildir: sıfatlar, fiiller ve zamirler ona uyar ("الكود المصدري متاح"، "الكود البرمجي والتوثيق المفهرسَين"، "كوده المصدري").
- **Sözcüğü sözcüğüne iyelik yok.** "your" mekanik olarak çevrilmez: "الخاص بك / الخاصة بك", "كودك", "شيفرتك", "وكيلك" kullanılmaz.
  Bağlam açıksa iyelik atılır ("ربط وكلاء البرمجة"، "أضف أول مشروع"، "اسم المستخدم"); bitişik zamir yalnızca sahipliğin önemli olduğu yerde
  kalır (diğer kullanıcıların projelerinden farklı olarak senin projelerin: "مشاريعك"، "محادثاتك"، "كلمة مرورك").
- **Fiil cümleleri.** Mesajlarda "تم + fiil ismi" yerine fiil tercih edilir: "تم حفظ / تم إنشاء / تم إبطال" yerine "حُفظت الإعدادات"، "أُنشئ
  المشروع"، "أُبطل المفتاح". "بواسطة" yerine bir fiil veya ilgi cümlesi tercih edilir ("Used by" için "يستخدمه", "Requested by" için "طلبه").
- **Doğal bağlaçlar.** Birbiriyle ilişkili ifadeler iki nokta ve noktalı virgülle sıralanmak yerine "و" "ف" "لذا" "إذ" "لكن" ile bağlanır;
  "as" için "كـ" ("بوصفه"، "في صورة"), "بشكل + sıfat" (zarf kullanılır: "تطابقًا تامًا"، "على نحو سليم") ve "بدون" ("دون" kullanılır)
  kullanılmaz.
- **Etiketler kısadır.** Düğmeler ve menü öğeleri fiil isimleridir ("حذف"، "حفظ"، "تعيينه افتراضيًا"); durum etiketleri, tanımladıkları şeye
  uyan sıfatlardır ("ناجح"، "فاشل"، "ملغى"; bir iş veya veritabanı için: "مكتملة"، "فاشلة"). Bir düğmenin ihtiyaç duymadığı sözcükler eklenmez.
- Yalnızca **Modern Standart Arapça**, halk dili biçimleri yok; kullanıcıya hitap edildiğinde eril tekil ikinci kişi.
- **Tutarlı terimler**: "الرسم البياني للمعرفة / للملفات" ("رسم المعرفة البياني" değil)، kullanıcının kendi profili dahil her profil için
  "الملف التعريفي" (asla "الملف الشخصي" veya "ملفك الشخصي")، hız sınırının ilk geçtiği yerde "دلو الرموز (token bucket)" ve sonrasında
  "دلو الرموز"، Data Protection anahtar halkası için "حلقة المفاتيح"، uzaktan MCP ve HTTP erişimi için "عن بُعد" ("MCP عن بُعد"، "عن بُعد · HTTP")،
  dizinleme çalışmaları için "تشغيل الفهرسة" / "تشغيلات الفهرسة"، kullanımdan kaldırılmış bir veritabanı için "متقاعدة"، LLM ve embedding
  token'ları için "الوحدات النصية" (sayılar çoğul metinlerdir, hızlar için "وحدة نصية/ث"; kod sembolleri için "الرموز", güvenlik token'ları için
  "رمز الوصول" / "رمز الإعداد" kalır)، derleme (build) için "البناء" ve sürüm (release) için "الإصدار"، filtreler için "عوامل التصفية"،
  "الإحصاءات"، parametreler için "المعلمات".
- Her çoğul biçimi dilbilgisine uygun tut (bir ve iki sözcükle, sayılan isim cümlenin gerektirdiği hâlde) ve yer tutucuları doğal sözcük
  sırası için yeniden sıralayın. Bir servis mesajındaki (`Svc_…`) veya tanılama raporundaki (`DiagRpt…`) bir sayı çoğul metin olamaz: ifadeyi
  her sayı doğru okunacak şekilde kur ("المهلة المحددة (بالثواني: {0})"، "إجابات قيد الكتابة عددها {0}").

## Metin ekleme veya değiştirme {#adding-or-changing-a-text}

1. İngilizce metni, ait olduğu alanın önekini taşıyan bir anahtarla `SharedResource.resx` dosyasına ekle veya dosyada değiştir.
2. Aynı değişiklikte her `SharedResource.<code>.resx` dosyasına çevir (önce `media translations context <key>` çıktısını oku ve sözlüğe
   uy, `tools/media/README.md`). Bir dilde anahtar eksik olduğunda (CI testleri `CONTEXTINDEX_STRICT_TRANSLATIONS=1` ile çalıştırır) ya da
   fazladan anahtar, boş değer veya farklı yer tutucular olduğunda testler başarısız olur. Metni her dilde denetleyen bir test, daha eski bir
   anahtarın hâlâ beklediği dilleri atlar:
   `PendingTranslations.SkipIfUiTextPending(code, "Key")` (`tests/Shared/PendingTranslations.cs`).
3. Metni bileşende `L["Key"]` veya `L["Key", argument]` aracılığıyla kullan (`@inject IStringLocalizer<SharedResource> L`). İşaretlemeye asla
   İngilizce metin yazma: `LocalizationTests` bu durumda başarısız olur (ürün ve protokol adları kısa bir izin listesindedir). `TranslationStyleTests`,
   bir çeviride İngilizce düz metin kaldığında, bir dilde hitap biçimleri karıştığında (`FormOfAddressTests`: dönüştürülmüş
   bir dil resmî bir biçim kullandığında) veya İspanyolca, Yunanca ya da Arapçada dile özgü
   soru işaretleri eksik olduğunda (Arapçada ayrıca virgül ve noktalı virgül) ya da Arapça "الكود" yerine "شيفرة" kullandığında başarısız olur
   (bkz. [Arapça üslup](#arabic-style)).
4. Kaynak denetimlerini çalıştır:

   ```bash
   dotnet test --project tests/ContextIndex.Web.Tests -c Release -- --filter-class "ContextIndex.Web.Tests.LanguageTests"
   ```

**API başvurusundaki** bir metin (uç nokta özeti veya açıklaması, parametre ya da şema açıklaması), kodda
(uç nokta özetleri, `ApiParameterCatalog`, `ApiRequestExamples`, `OpenApiDocumentation`, `OpenApiSecurity`) İngilizce kalır. `ApiDocs.resx` içindeki anahtarı,
İngilizce metinden türetilir (ilk sözcükleri ve bir özet değeri, `ApiDocsLocalizer.KeyOf`); dolayısıyla İngilizce metnin değiştirilmesi
anahtarı değiştirir; `ApiDocs.resx`, her İngilizce metni anahtarının altında listeler ve `ApiDocsLocalizationTests`, çeviri
gerektiren metinleri belirtir. Bkz. [API başvurusu](#the-api-reference).

## Dil ekleme {#adding-a-language}

1. `SharedResource.resx` dosyasını `SharedResource.<code>.resx` olarak kopyala (iki harfli kod) ve her değeri çevir. Aynısını
   `ApiDocs.resx` için ve Scalar bu dili sağlamıyorsa `ScalarUi.resx` için de yap.
2. Dili `UiLanguages.All` listesine ekle (kod, kendi dilindeki adı, bayrak dosyası, sağdan sola bilgisi) ve bayrak SVG dosyasını flag-icons
   kaynağından değiştirmeden `wwwroot/lib/flag-icons/flags/4x3/` klasörüne kopyala (SHA-256 değerini `THIRD-PARTY-NOTICES.md` dosyasına kaydet).
3. Yazı sistemi, uygulamanın kendisinin barındırdığı yazı tiplerinin kapsamında değilse (Latin, Yunan, Arap), `wwwroot/fonts` klasörüne bir OFL web yazı tipi alt kümesi,
   `css/fonts.css` dosyasına `unicode-range` içeren bir `@font-face` ve `css/tokens.css` içindeki yazı tipi yığınlarına yazı tipi ailesini ekle;
   lisansı kaydet.
4. Sağdan sola yazılan bir dil için [sağdan sola kurallarını](#right-to-left-arabic) denetle ve gerekirse `css/rtl.css` dosyasını genişlet.
   Biçimlendirme istisnaları (rakamlar, takvim) `UiLanguages.FormattingCulture` içinde yer alır.
5. `LanguageTests` beklentilerini (dil listesi, dillerin kendi dilindeki adları ve bayraklar) güncelle ve Web ile E2E testlerini çalıştır.
6. Belgelendirme sitesinin kendi dil listesi vardır (`docs-site/docusaurus.config.ts` içindeki `LOCALES`); bkz.
   [Sayfaları çevirme](./documentation.md#translating-pages).

## API başvurusu {#the-api-reference}

`/api/docs` adresindeki API başvurusu (Scalar), isteğin arayüz dilini izler (`ApiReferenceLocalization`):

- **İçerik**: sayfa, OpenAPI belgesini `/openapi/v1.json?lang=<code>` olarak yükler. `ApiDocsLocalizer`, insanlar tarafından
  okunabilen metni çevirir (giriş, etiketlerin görünen adları, işlem özetleri ve açıklamaları, parametre ve şema açıklamaları,
  örnek özetleri, yanıt ve güvenlik şeması açıklamaları). Makineyle ilgili bölümler (yollar, işlem kimlikleri, etiket adları, şema
  adları, enum değerleri, parametre adları, JSON örnekleri) hiçbir zaman değişmez; etiketler adlarını korur ve bir `x-displayName` alır.
- **Yalın belge İngilizce kalır**: `lang` olmadan (veya `lang=en` ya da desteklenmeyen bir kodla) `/openapi/v1.json` İngilizcedir;
  ne kültür çerezi ne de `Accept-Language` bunu değiştirir; böylece kod üreticileri sabit bir belge alır.
- **Scalar'ın kendi arayüzü**: Scalar; İngilizce, Almanca, Fransızca, İspanyolca, Portekizce ve Arapçayı (sağdan sola) kendisi sağlar.
  İtalyanca, Türkçe ve Yunanca için tüm arayüz metinleri `ScalarUi.<code>.resx` dosyasından gelir (anahtarlar Scalar'ın çeviri yollarıdır;
  `ScalarUi.resx`, paketle birlikte gelen Scalar sürümünün İngilizce metinlerini listeler). Daha yeni bir Scalar sürümünün eklediği metinler, çevrilene kadar
  İngilizce gösterilir.

## Testler {#tests}

| Test sınıfı | Test paketi | Denetimler |
|---|---|---|
| `LanguageTests` | Web (bUnit) | Bayrakları, kendi dilindeki adları ve her biri için bir kaynak dosyasıyla dokuz dil; her dil için İngilizcede olmayan anahtar bulunmaması (dilde eksik olan anahtar beklemededir), boş değer bulunmaması ve aynı yer tutucular; her biçim dizesinin örnek argümanlarla oluşturulması (`FormatException` olmaması; çoğul metinler için ayrıca 0, 1, 2, 3, 11, 100 ve 1234 sayıları); her çoğul metnin tam olarak kendi dilinin kategorilerini sağlaması; her servis mesajının çevrilmesi; Almancanın "du" hitabını ve İsviçre yazımını kullanması; eksik anahtarlar için İngilizce kullanılması; Arapçanın Latin rakamları ve Miladi takvimle biçimlendirilmesi; seçicinin her dili listelemesi ve geçerli dili göstermesi; `<html>` öğesinin dil ve yön içermesi; yön belirten simgelerin aynalanması; yazı tiplerinin Yunan ve Arap yazı sistemlerini kapsaması |
| `FormOfAddressTests` | Web (bUnit) | Dönüştürülmüş her dilin (`Converted` ve ayrıca `CONTEXTINDEX_ADDRESS_LANGUAGES`) arayüz metinlerinde, API ve CLI başvurusu metinlerinde ve belge sayfalarında resmî hitap işareti kullanmaması; her dilin işaretlerinin resmî biçimleri bulması ve samimi biçimlere dokunmaması; dil başına kalan işaretlerin sayılması |
| `LocalizationTests` | Web (bUnit) | Servis mesajlarının aynı yer tutucuları içeren kaynaklara sahip olması ve arayüz kültüründe gösterilmesi; bileşen işaretlemesinin doğrudan yazılmış İngilizce içermemesi |
| `PageAndResourceTests` | Web (bUnit) | Bir bileşende kullanılan her anahtarın İngilizcede bulunması (başka bir dilde eksik olan beklemededir) |
| `ApiDocsResourceTests` | Web (bUnit) | Dokuz dilin tümünde artık anahtar içermeyen (eksik olan beklemededir) ve kod aralıkları, yer tutucular ve Markdown satırları eşleşen `ApiDocs.*.resx`; Almancada İsviçre yazımı; Scalar arayüzünün her dil için yerleşik olması veya sağlanması |
| `CircuitCultureTests` | Web (bUnit) | Arka plan iş parçacıklarından gelen canlı güncellemelerin devrenin kültürleriyle oluşturulması |
| `PendingTranslationTests` | Web (bUnit) | Yalnızca İngilizcede bulunan bir anahtarın (bir test fikstürü) her kültürde (`pt-PT` gibi bölgesel olanlar ve desteklenmeyenler dahil), çoğul metin olarak da İngilizce gösterilmesi, asla anahtarı olarak gösterilmemesi; testlerin bunu bildirmesi ve katı modun (`CONTEXTINDEX_STRICT_TRANSLATIONS=1`) bu durumda başarısız olması |
| `ApiDocsLocalizationTests` | Entegrasyon | Her dil için çevrilmiş OpenAPI belgesi; yalın belgenin İngilizce kalması |
| `LanguageE2ETests` (`Tests/LanguageTests.cs` dosyası) | E2E (Playwright) | Her dilin seçilebilmesi ve hatırlanması; seçicinin klavyeyle ve oturum açma sayfasında çalışması; Arapçanın 1440 px ve 390 px boyutlarında sağdan sola düzenlenmesi (kenar çubuğu sağda, telefonlarda çekmece sağdan açılır, yatay kaydırma yoktur, eş aralıklı içerik soldan sağadır); Yunanca, Türkçe ve Arapçanın uygulamanın kendisinin barındırdığı yazı tiplerini kullanması |

## İlgili sayfalar {#related-pages}

- [Tasarım sistemi](./design-system.md): token'lar, bileşenler ve arayüz kuralları.
- [Belgeler ve ekran görüntüleri](./documentation.md): belgelendirme sitesi ve çevirileri.
- [Testler](./testing.md): test paketlerini çalıştırma.
- [Katkıda bulunma ve sürümler](./contributing.md).

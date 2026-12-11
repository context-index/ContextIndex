---
title: Erişilebilirlik beyanı
description: ContextIndex web arayüzünün ne kadar erişilebilir olduğu. Standart (eCH-0059'un istediği WCAG 2.1 AA düzeyini de içeren WCAG 2.2 AA düzeyi), ulaşılan uygunluk, bilinen eksikler ve planlanan düzeltmeleri, denetimin nasıl yapıldığı ve bir engelin nasıl bildirileceği.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

ContextIndex, onu yöneten ya da kullanan herkes için çalışmalıdır: yalnızca klavyeyle, ekran okuyucuyla, büyüteçle ya da sağdan sola
yazılan bir dilde de. Bu beyan, web arayüzünün bugün bu hedefe ne kadar ulaştığını hiçbir şeyi güzelleştirmeden söyler.

## Standart ve kapsam {#scope}

Hedef **WCAG 2.2 AA düzeyidir**. Bu düzey, İsviçre erişilebilirlik standardı **eCH-0059** (sürüm 3) ile Avrupa standardı EN 301 549'un
atıfta bulunduğu düzey olan WCAG 2.1 AA düzeyinin tüm ölçütlerini içerir ve A ile AA düzeylerinde altı ölçüt ekler.

Bildirim, ContextIndex web arayüzünü belgelerin bu sürümünde anlatıldığı haliyle kapsar: uygulamanın sayfaları (çalışma alanı, izleme,
yapay zeka, geliştirici ve yönetim) sekmeleri, iletişim kutuları ve yan panelleriyle, oturum açma sayfaları ve ilk kurulum;
ContextIndex'in açık temasında ve [Dark Mode](../plugins/dark-mode.mdx) eklentisinin koyu temasında. Arayüz İngilizce ve Arapça (sağdan
sola) olarak test edildi; diğer yedi dil aynı sayfaları ve düzeni kullanır ve tek tek test edilmedi. Kapsam dışı olanlar:

- [eklentilerin](../administration/plugins) arayüze eklediği sayfalar ve ayarlar (yalnızca çevrelerindeki çerçeve, örnek bir eklentiyle
  denetlendi);
- üçüncü taraf bir bileşen olan `/api/docs` adresindeki etkileşimli API başvurusu;
- bu belge sitesi, komut satırı ile MCP ve HTTP arayüzleri.

## Uygunluk durumu {#conformance-status}

**ContextIndex, WCAG 2.2 AA düzeyine kısmen uygundur.** *Kısmen uygun*, arayüzün bazı bölümlerinin henüz tam olarak uymadığı anlamına
gelir. Bildiklerimiz [Bilinen eksikler](#known-gaps) altında listelenir. Her ölçüt test edilmedi (bkz.
[Nasıl test edildi](#how-it-was-tested)); bu nedenle geri kalan her şeyin uygun olduğunu ileri sürmüyoruz.

Denetimin kontrol ettiği ve çalıştığını gördüğü noktalar:

- **Klavye:** temel akışlar yalnızca klavyeyle çalışır: kenar çubuğunda gezinme, dar pencerelerin menüsü, ayarları kaydetme ve vazgeçme,
  iletişim kutuları ve yan paneller, genel arama, kullanıcı menüsü ve eklenti mağazası. Bir sayfanın başından ilk <kbd>Tab</kbd>
  <span class="ci-ui" data-key="SkipToContent">İçeriğe atla</span> bağlantısına gider. Sayfa değişince odak yeni sayfanın başlığına geçer ya da kullandığın menü girdisinde kalır. <kbd>Esc</kbd>
  iletişim kutularını, yan panelleri, menüleri ve genel aramayı kapatır ve odak onları açan denetime döner. Dar bir pencerenin menüsü
  açıkken arkasındaki sayfaya ulaşılamaz. Ayarları kaydettikten ya da vazgeçtikten sonra odak bulunduğun yere döner. Tuşlar için bkz.
  [Klavye](../user-guide/interface#keyboard).
- **Yapı:** her sayfada bir ana başlık; gezinme, üst çubuk ve ana içerik için yer imleri; seçilen arayüz dilinin dili ve yazım yönü
  (`lang`, Arapçada `dir="rtl"`) bulunur.
- **Adlar ve durumlar:** yalnızca simge gösteren düğmelerin erişilebilir adı, form alanlarının etiketi vardır; ipuçları ve hata
  iletileri alanlarına bağlıdır. Bildirimler, ilerleme ve arama sonuçları canlı bölgelerle duyurulur.
- **Renk:** metin her iki temada gereken karşıtlığa ulaşır; form denetimlerinin kenarlıkları ve odak göstergeleri de her iki temada her
  yüzeyde en az 3:1'e ulaşır. Durum hiçbir zaman yalnızca renkle gösterilmez ve metin içindeki bağlantıların altı çizilidir.
- **Yakınlaştırma ve küçük ekranlar:** sayfalar 640 ve 320 CSS pikselinde (1280 piksellik bir pencerede %200 ve %400 yakınlaştırma)
  yana kaydırma olmadan yeniden dizilir; geniş tablolar ve kod kendi kutularında kayar.
- **Hareket:** animasyonlar işletim sisteminin *hareketi azalt* ayarına uyar; bu ayarla hiçbir şey sürekli hareket etmez
  ([Animasyonlar ve azaltılmış hareket](../user-guide/interface#reduced-motion)).
- **Sağdan sola:** Arapçada düzen aynalanır (kenar çubuğu sağda, oklar ters), kod, yollar ve sayılar ise soldan sağa kalır.
- **WCAG 2.2'nin eklediği ölçütler:**
  - *2.4.11 Odağın gizlenmemesi:* sabit üst çubuk ve sabit kaydetme çubuğu, odaktaki denetimi hiçbir zaman örtmez; sayfa ona
    kaydırırken ikisine de yer bırakır.
  - *2.5.7 Sürükleme hareketleri:* hiçbir şey sürükleme gerektirmez. Grafik tuvali sürüklemeden de taşınabilir: bir düğüme tıklayın ve
    seçili düğümü ortaya getiren yakınlaştırma düğmelerini kullanın; <span class="ci-ui" data-key="FitToView">Görünüme sığdır</span> grafiğin tamamını gösterir.
  - *2.5.8 Hedef boyutu:* düğmeler ve alanlar en az 32 piksel yüksekliğindedir; daha küçük bağlantılar ve bir açıklamanın (i) simgesi en
    az 24 pikseldir ya da komşularına bu mesafeyi korur.
  - *3.2.6 Tutarlı yardım:* yardım ve belgeler her zaman aynı yerde, üst çubukta ve kullanıcı menüsündedir.
  - *3.3.7 Yinelenen giriş:* ilk kurulum ve yeni proje adımları, geri döndüğünüzde girdiklerinizi korur; yalnızca yeni parola,
    doğrulamak için iki kez sorulur.
  - *3.3.8 Erişilebilir kimlik doğrulama:* oturum açmak bulmaca ya da hafıza testi gerektirmez. Parola yöneticileri kullanıcı adını,
    parolayı ve tek kullanımlık kodu doldurabilir, yapıştırmaya izin verilir; geçiş anahtarları ve e-postayla gönderilen oturum açma
    bağlantıları hiç parola gerektirmez.

## Bilinen eksikler {#known-gaps}

| Engel | WCAG ölçütü | Planlanan düzeltme |
|---|---|---|
| Arayüzü henüz hiç kimse ekran okuyucularla (NVDA, JAWS, VoiceOver, TalkBack) ya da başka yardımcı teknolojilerle baştan sona denemedi ve engelli kişiler tarafından test edilmedi. Otomatik denetimler ve kaynak kodu incelemesi her engeli bulamaz. | Tümü | İlk herkese açık sürümden önce ekran okuyucularla ve kullanıcılarla bir test. |
| Sistemli olarak test edilmeyenler: metin aralığı, üzerine gelince ya da odaklanınca beliren içerik, süre sınırları, metin alternatiflerinin, başlıkların ve hata önerilerinin ifadesi, yalnızca metni büyütme ve temel akışların dışında klavye kullanımı (örneğin etkileşimli grafikte). | Diğerlerinin yanında 1.4.12, 1.4.13, 2.2.1, 2.1.1 | Ekran okuyucularla ve kullanıcılarla yapılacak testin parçası. |

Kenar çubuğundaki ContextIndex yazı markasının "Index" bölümü marka rengindedir ve açık temada 4,5:1'in altındadır. Bu bir eksik
değildir: WCAG, bir logonun parçası olan metni muaf tutar ve yazı markasını saran bağlantının kendi erişilebilir adı vardır.

## Nasıl test edildi {#how-it-was-tested}

Denetim ilk kez 28 Kasım 2026'da yapıldı, 3 Aralık 2026'da genişletilip yinelendi ve **11 Aralık 2026**'da ContextIndex'in geliştirme
sürümünde WCAG 2.2 ölçütlerini kapsayacak şekilde genişletildi. Tamamı gerçek bir tarayıcıda otomatik testlerden ve kaynak kodu incelemesinden oluşur; bir kişinin yaptığı elle test içermez.

- **Kurallar:** WCAG 2.0, 2.1 ve 2.2 A ve AA düzeyi kurallarıyla [axe-core](https://github.com/dequelabs/axe-core) 4.13, Playwright üzerinden
  Chromium'da 78 sayfa adresinde (69'u yönetici oturumuyla, 9'u oturumsuz) ve sekmeli sayfaların her ek sekmesinde, ilk kurulumda,
  kimlik doğrulayıcı uygulamayla ikinci oturum açma adımında, uygulamalar için onay sayfasında, yanıtlı bir sohbette, eklentili eklenti
  mağazasında ve ayrıntı panelinde, iki iletişim kutusunda, bildirim panelinde, genel aramada ve kullanıcı menüsünde çalıştırıldı. Her
  biri İngilizce ve Arapça (birkaç ara adım yalnızca İngilizce), açık ve koyu temada. Koyu tema, Dark Mode eklentisinin renk değerlerini
  taşıyan bir vekille test edildi.
- **axe'ın karar veremediği noktalar için tarayıcı denetimleri:** sayfaların dili ve yönü, içeriğe atlama bağlantısı ve yer imleri, üç
  sayfada klavyenin ulaştığı ilk 40 denetimde görünür odak, klavye tuzağı olmaması, iletişim kutuları ve açılır pencereler için
  <kbd>Esc</kbd> ve odağın dönüşü, yukarıda sayılan klavye akışları, her sayfa ve sekmede 640 ve 320 CSS pikselinde yana kaydırma
  olmaması ve azaltılmış harekette sürekli hareket olmaması.
- Ortak bileşenlerin (iletişim kutuları, menüler, form alanları, bildirimler, ilerleme çubukları, grafikler, tablolar) ve sağdan sola
  stil sayfasının **kaynak kodu incelemesi** ile renk belirteçlerinin karşıtlık hesabı. axe'ın karar veremediği WCAG 2.2 ölçütleri
  (odağın gizlenmemesi, sürükleme, tutarlı yardım, yinelenen giriş, erişilebilir kimlik doğrulama) kaynak kodunda denetlendi: sabit
  çubuklar, her sürükleme etkileşimi, uygulama çerçevesinin yardım bağlantıları, çok adımlı formların adımları ve oturum açma sayfaları.

Bulgular deponun denetim belgesindedir (`docs/ACCESSIBILITY-AUDIT.md`).

## Erişilebilirliği kendiniz denetleyin {#check-yourself}

**WCAG** (W3C'nin Web Content Accessibility Guidelines yönergeleri), web yazılımını az gören kişiler, yalnızca klavye kullananlar, renk
körü kişiler ve ekran okuyucu kullananlar için kullanılabilir kılan uluslararası standarttır. İsviçre standardı eCH-0059 buna dayanır.
Engellerin çoğunu özel bir araç olmadan bulabilirsiniz:

1. **Yalnızca klavye:** Fareyi bir kenara bırakın. <kbd>Tab</kbd> ve <kbd>Shift</kbd>+<kbd>Tab</kbd> denetimler arasında geçiş yapar,
   <kbd>Enter</kbd> açar ya da etkinleştirir, <kbd>Esc</kbd> iletişim kutularını ve menüleri kapatır. Görünür bir odak çerçevesi her zaman
   nerede olduğunuzu göstermeli ve hiçbir yerde takılıp kalmamalısınız.
2. **Ekran okuyucu:** Windows'ta Ekran Okuyucu'yu <kbd>Ctrl</kbd>+<kbd>Win</kbd>+<kbd>Enter</kbd> ile, macOS'ta VoiceOver'ı
   <kbd>Cmd</kbd>+<kbd>F5</kbd> ile başlatın; Linux'ta Orca'yı kullanın. Her düğme, alan ve ileti anlamlı bir adla okunmalıdır.
3. **Yakınlaştırma ve dar pencereler:** %200'e yakınlaştırın (<kbd>Ctrl</kbd> ya da <kbd>Cmd</kbd> ve <kbd>+</kbd>) veya pencereyi çok
   daraltın (320 piksel). Hiçbir şey kaybolmamalı, kesilmemeli ya da üst üste binmemelidir.
4. **Otomatik tarama:** Ücretsiz tarayıcı uzantısı *axe DevTools*'u yükleyin, tarayıcının geliştirici araçlarında sekmesini açın ve
   *Scan all of my page* seçeneğini seçin. Eksik adları, yetersiz kontrastı ve geçersiz ARIA'yı bulur.

**Geliştiriciler için:** Otomatik denetim uçtan uca testlerle çalışır:

```bash
dotnet test --project tests/ContextIndex.E2ETests -c Release --filter-class "ContextIndex.E2ETests.Tests.Accessibility*"
```

Yeni bir ciddi veya kritik axe-core ihlali testleri başarısız kılar; %200 veya %400 yakınlaştırmada yana kayan ya da azaltılmış
harekette hareket etmeyi sürdüren bir sayfa da öyle. İncelenip şimdilik kabul edilen bilinen axe ihlalleri
`tests/ContextIndex.E2ETests/Accessibility/axe-baseline.json` dosyasında; her biri kural, sayfa, öğe, gerekçe ve planlanan düzeltmeyle
listelenir. Birini düzelten değişiklik girdisini kaldırır, böylece liste yalnızca kısalır.

Bir engel bulursanız [Geri bildirim ve iletişim](#feedback) bölümünde anlatıldığı gibi bildirin.

## Geri bildirim ve iletişim {#feedback}

ContextIndex'te kullanması zor ya da imkânsız olan bir şey varsa bize bildirin. [ContextIndex deposunda](https://github.com/context-index/ContextIndex/issues)
bir issue açın ve `accessibility` etiketini ekleyin. Sayfayı, ne yapmaya çalıştığınızı, ne olduğunu ve tarayıcınızla yardımcı
teknolojinizi (örneğin *Firefox ile NVDA*) anlatın. Bir görevi engelleyen bir engel, bir görevi engelleyen diğer her hata gibi düzeltilir.

## İlgili sayfalar {#related}

- [Arayüz](../user-guide/interface): tüm sayfaların paylaştığı bölümler, klavye ve telefondaki düzen
- [Yerelleştirme](../developer-guide/localization): dokuz dil ve sağdan sola düzen
- [Tasarım sistemi](../developer-guide/design-system): renk token'ları ve bileşenler

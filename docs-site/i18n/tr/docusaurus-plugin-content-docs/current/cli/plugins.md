---
title: "contextindex plugins"
description: "Yönetim → Eklentiler ile aynı doğrulama, imza politikası ve denetim günlüğünü kullanarak eklenti paketlerini komut satırından listeleyin, kurun, güncelleyin ve kaldırın."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

`contextindex plugins`, sunucuya erişimi olan operatörler için *Yönetim → Eklentiler* bölümündeki paket işlemlerini gerçekleştirir:
aynı doğrulama, aynı imza politikası ve aynı denetim günlüğü kullanılır. Paketler betiklerle dağıtıldığında veya tarayıcı üzerinden
karşıya yükleme tercih edilmediğinde kullanışlıdır.

```text
contextindex plugins [list]
contextindex plugins install <package.cipkg>
contextindex plugins uninstall <plugin-id>
```

Başka bir alt komut kullanıldığında veya bir bağımsız değişken eksik olduğunda <span class="ci-msg">error: Usage: contextindex plugins list | install
&lt;package.cipkg&gt; | uninstall &lt;plugin-id&gt;</span> yazdırılır (çıkış kodu `2`).

:::danger[Eklentiler ContextIndex'in izinleriyle çalışır]

ContextIndex yalnızca ContextIndex tarafından imzalanmış eklentileri kabul eder. Yönetici, eklenti çalıştırılmadan önce istenen izinleri inceler ve kurulumu veya güncellemeyi onaylar. İmzasız eklentilere yalnızca `Development` ortamında izin verilir.

:::

## plugins list {#plugins-list}

```text
Plugin loading: enabled; directory: /srv/contextindex/plugins
Installation id: fc535d39-c8b6-4e56-88a7-157cc5ab74f3
acme.proto  1.2.0  not-approved  publisher: trusted ContextIndex  acme.proto/Acme.Proto.dll
```

- 1. satır: eklenti yüklemenin etkin olup olmadığı. Etkin değilse satırda bunu etkinleştiren değişken gösterilir. Ardından eklenti dizini gelir.
- `Installation id`: lisanslı eklentilerin bağlı olduğu bu kurulumun kimliği.
- Her eklenti paketi için bir satır: eklenti kimliği, sürüm, **durum**, yayıncı doğrulaması ve eklenti dizinindeki yol.
- Paket yoksa: <span class="ci-msg">No plugins installed.</span>

| Durum | Anlamı |
|---|---|
| `blocked-by-configuration` | Eklenti yükleme kapalıdır (`ContextIndex:Plugins:Enabled = false`). |
| `not-approved` | Kuruludur, yönetici onayı beklemektedir. |
| `changed` | Bir dosya onaylanan dosyadan farklıdır: inceleyin ve yeniden onaylayın. |
| `approved` | Onaylanmıştır ancak henüz çalıştırılmak üzere yüklenmemiştir. |
| `active` | Çalıştırılmak üzere yüklenmiştir ve çalışmaktadır. |
| `failed` | Çalıştırılmak üzere yükleme veya kaydetme başarısız olmuştur; web uygulaması nedenini gösterir. |
| `requires-restart` | Etkinleştirme veya devre dışı bırakma, yeniden başlatmanın ardından geçerli olur. |
| `update-available` | Yeni bir sürüm kurulmuştur; yeni sürüm onaylanana kadar etkin sürüm çalışmaya devam eder. |

| Yayıncı | Anlamı |
|---|---|
| `trusted <publisher>` | Güvenilir bir yayıncı anahtarıyla imzalanmıştır. |
| `untrusted` | İmzalanmıştır ancak kullanılan anahtara bu kurulum güvenmemektedir. |
| `unsigned` | İmza yoktur. |
| `invalid` | İmza paketle eşleşmemektedir. |
| `no manifest` | Bildirim dosyası içeren bir paket değildir (örneğin tek başına bir derleme). |

## plugins install {#plugins-install}

Bir `.cipkg` paketini kurar veya kurulu bir eklentiyi paketin sürümüne **günceller**.

| Bağımsız değişken / seçenek | Etkisi |
|---|---|
| `<package.cipkg>` | Paket dosyasının yolu (göreli yollar geçerli klasöre göre çözümlenir). |

Paket, web uygulamasında karşıya yüklenen bir paketle tam olarak aynı denetimlerden geçer: boyut sınırı, bildirim dosyası, her dosyanın
SHA-256 değerinin bildirim dosyasındaki değerle eşleşmesi, paket kökünde bildirim dosyasıyla eşleşen sabit bir kimliğe sahip tek bir
eklenti derlemesinin bulunması, bu ContextIndex ile uyumluluk ve yayıncı imzası. Ardından dosyalar `<plugins>/<plugin-id>/` dizinine
taşınır. Çalışan bir web uygulaması, yeniden başlatma gerektirmeden paketi hemen gösterir.

Başarılı işlem çıktısı:

```text
installed: acme.proto 1.2.0
Publisher: trusted 'ContextIndex', key 1a2b …
SHA-256: 3f…
Acme Proto 1.2.0 was installed. Review and approve it to activate it.
Approve it under Administration → Plugins; it runs only after the approval.
```

İlk sözcük sonucu belirtir: `installed`, (`(was <version>)` ile birlikte) `updated` veya `unchanged`
(<span class="ci-msg">This exact package is already installed.</span>). Etkin bir eklenti güncellendiğinde şu mesaj gösterilir:
<span class="ci-msg">Version &lt;new&gt; was installed. Version &lt;old&gt; stays active until you approve the update; approving switches
without a restart.</span> Uyarılar ardından stderr üzerinde gösterilir; örneğin <span class="ci-msg">warning: Another copy of this plugin is in the
plugins directory (&lt;path&gt;); remove it so that only one version can be approved.</span>

### Kurulum hataları {#install-errors}

Tümünde çıkış kodu `2` olur; reddedilen paket denetim günlüğüne kaydedilir.

| Mesaj | Neden ve çözüm |
|---|---|
| <span class="ci-msg">error: '&lt;path&gt;' does not exist.</span> | Dosya yolu yanlıştır. |
| <span class="ci-msg">… The package signature is invalid - the package was modified after it was signed or the signature is damaged: …</span> | Paket değiştirilmiş veya hasar görmüştür. Yayıncıdan yeniden edinin. |
| <span class="ci-msg">… The plugin is not compatible with this ContextIndex: …</span> | Eklenti, başka bir eklenti API'si veya ContextIndex sürümü gerektirir. |
| <span class="ci-msg">… The package is empty.</span> / <span class="ci-msg">The package is larger than &lt;n&gt; MB (ContextIndex:Plugins:MaxPackageSizeMegabytes).</span> | Dosya bozuk veya çok büyüktür. |
| <span class="ci-msg">… The manifest lists '&lt;file&gt;', which is not in the package.</span>, <span class="ci-msg">'&lt;file&gt;' does not match the SHA-256 in the manifest.</span>, <span class="ci-msg">'&lt;file&gt;' is in the package but not listed in the manifest's files.</span> | Paket, bildirim dosyasıyla eşleşmemektedir. |
| <span class="ci-msg">… The package contains no assembly with a public IContextIndexPlugin implementation.</span> ve diğer derleme denetimleri | Geçerli bir eklenti paketi değildir; yayıncıyla iletişime geçin. |
| <span class="ci-msg">… The folder for this plugin id already exists in the plugins directory and does not contain this plugin. Remove it first.</span> | Eklenti dizininde, eklentinin kimliğini taşıyan ve ona ait olmayan bir klasör işlemi engellemektedir. |

## plugins uninstall {#plugins-uninstall}

Eklentinin onaylarını iptal eder, eklentiyi devre dışı bırakır ve klasörünü eklenti dizininin dışına taşır. Lisansı ve korunan verileri
saklanır; böylece yeniden kurulum, lisanslı bir eklentiyi geri getirir.

| Çıktı | Anlamı |
|---|---|
| <span class="ci-msg">The plugin was removed and deactivated without a restart. Its license and protected data are kept.</span> | Tamamlandı. |
| <span class="ci-msg">The plugin was removed. It contributes source connectors or embedding providers and stays active until ContextIndex is restarted.</span> | Eklentiyi bellekten kaldırmak için web uygulamasını yeniden başlatın. |

| Hata (çıkış kodu `2`) | Neden |
|---|---|
| <span class="ci-msg">error: No installed plugin has this id.</span> | Kimlik yanlıştır; `plugins list` komutu kimlikleri gösterir. |
| <span class="ci-msg">error: This plugin lies directly in the plugins directory (not in its own folder); remove its files manually.</span> | Dizin köküne elle kopyalanmış bir eklentidir. |
| <span class="ci-msg">error: The folder '&lt;folder&gt;' also contains other plugins (&lt;path&gt;); remove the files manually.</span> | Birden fazla eklenti aynı klasörü paylaşmaktadır. |

## İzinler ve kimlik bilgileri {#permissions-and-credentials}

Bir eklentinin bildirdiği izinler (eklenti API 1.6: ağ ana bilgisayarları, ağ uç noktaları, kimlik bilgileri, hassas yetenekler); *Yönetim → Eklentiler*
ile aynı denetimler ve aynı denetim kaydıyla ([İzinler](../administration/plugins.mdx#permissions)). Komutlar yerel olarak veri dizini üzerinde veya
`--server` ile çalışan bir sunucuya karşı yürütülür.

```text
contextindex plugins permissions [plugin-id] [--json]
contextindex plugins permission-grant <plugin-id> <permission-id[,permission-id…]|all> [--address <url>|network:@<name>=<url>,…]
contextindex plugins permission-deny <plugin-id> <permission-id[,permission-id…]|all> [--yes]
contextindex plugins credential-set <plugin-id> <name>
contextindex plugins credential-remove <plugin-id> <name> [--yes]
contextindex plugins approve <plugin-id> --grant <ids|all> [--deny <ids>] [--address <url>]
```

| Komut | Ne yapar |
|---|---|
| `permissions` | Eklenti başına bir blok: özeti (`none`, `granted`, `limited`, `pending`, `denied`), ardından izin başına bir satır: durumu, kimliği (`network:<host>`, `network:@<endpoint>`, `credential:<name>`, `capability:<name>`), şemalar ve bağlantı noktaları ya da uç noktanın adresi, bir kimlik bilgisi için değer saklanıp saklanmadığı (değerin kendisi asla) ve amacı. |
| `permission-grant` | İzin verir; bir ağ uç noktası adresine ihtiyaç duyar (`--address http://search.internal:8080`; taşımak için komutu başka bir adresle yeniden çalıştırın). Zorunlu izinlerinin tümüne artık izin verilmiş olan bir eklenti, onaylıysa etkinleştirilir. |
| `permission-deny` | İzinleri reddeder (önce onay ister); reddedilen zorunlu bir izin eklentiyi devre dışı tutar. |
| `credential-set` | Bir kimlik bilgisini girer veya değiştirir: değer bir istemden (ekrana yansıtılmadan) ya da `CONTEXTINDEX_SECRET` değişkeninden alınır, sunucuda şifrelenir ve asla yazdırılmaz. |
| `credential-remove` | Saklanan bir kimlik bilgisini kaldırır (önce onay ister). |
| `approve --grant/--deny/--address` | İzinleri onayla birlikte karara bağlar; bekleyen her izin için bir karar gerekir. |

Hatalar sıfır olmayan bir çıkış koduyla `error: …` biçiminde yazdırılır; örneğin `error: Grant or deny every permission the plugin asks for: …`
veya `error: Enter the address of network:@search (Search service) to grant it.` Bkz. [Eklentiler](../administration/plugins).

## Lisanslar ve koltuklar {#licenses-and-seats}

*Yönetim → Eklentiler* altındaki lisans eylemleri ([Lisanslar](../administration/plugins.mdx#licenses)), aynı denetimler ve aynı denetim
kaydıyla (eylemi yapan `cli:<işletim sistemi kullanıcısı>` olarak kaydedilir). Bu eylemler yerel olarak veri dizini üzerinde veya
`--server` ile çalışan bir sunucuya karşı yürütülür ([CLI başvurusu](./reference.mdx#plugins)). Koltuklar çevrimiçi etkinleştirilir:
etkinleştirmeyi yapan makinenin (uzak modda sunucunun) internet bağlantısına ihtiyacı vardır.

```text
contextindex plugins licenses
contextindex plugins license <plugin-id> [--json]
contextindex plugins license-set <plugin-id> <license.cilic>
contextindex plugins license-remove <plugin-id>
contextindex plugins license-settings [--warning-days n] [--email-rule any-administrator|specific-user] [--user <user-id>]
contextindex plugins seat-activate-online <plugin-id> --email <e-mail> [--seat n]
contextindex plugins seat-transfer <plugin-id> --email <e-mail>
contextindex plugins seat-deactivate <plugin-id> --out <file.ciseatrcpt> [--certificate <id>] [--reason <text>] [--online | --no-online] [--yes]
contextindex plugins seat-receipt <plugin-id> <receipt-id> --out <file.ciseatrcpt>
# Yalnızca çevrimdışı etkinleştirme (ContextIndex:Plugins:Licensing:AllowOfflineActivation ve çevrimdışı kullanım için düzenlenmiş bir lisans):
contextindex plugins seat-claim <plugin-id> <seat>
contextindex plugins seat-request <plugin-id> --email <e-mail> --out <file.ciseatreq> [--seat n] [--replaces <receipt.ciseatrcpt>]
contextindex plugins seat-import <plugin-id> <seat.ciseat>
```

| Komut | Ne yapar |
|---|---|
| `licenses` | Kurulu her lisans için bir satır: eklenti, durum (`valid`, `expiring-soon`, `grace`, `expired`, `seat-not-activated`, `email-mismatch`, `hardware-changed`, …), lisans kimliği, lisans sahibi, kalan günlerle bitiş tarihi, koltuklar ve bu kurulumun koltuğu. |
| `license` | Tek bir lisans: durum ve neden, süre, müşteri e-postası ve bir hesapla eşleşip eşleşmediği (nedeniyle birlikte `MISMATCH: …`), eklentiler, soy, koltukların nasıl etkinleştirildiği, koltuklar, bu koltuk, donanım bağlaması (koltuk başka bir donanıma bağlıysa `HARDWARE CHANGED`), sertifikalar ve makbuzlar. `--json`, HTTP API ile aynı belgeyi yazdırır. |
| `license-set` | Bir lisansı kurar, değiştirir veya **yeniler**; yenileme eklenti yeniden kurulmadan uygulanır. |
| `license-settings` | Bitiş uyarısını (gün) ve e-posta eşleştirme kuralını gösterir veya değiştirir; bu sunucuda çevrimdışı etkinleştirmeye izin verilip verilmediğini gösterir (bu bir sunucu ayarıdır, burada değiştirilmez). |
| `seat-activate-online` | Lisansın belirttiği lisans hizmeti üzerinden bir koltuk etkinleştirir (`--seat` ile ayrılmış bir koltuk): istek yalnızca bu makinenin donanım bileşenlerinin karmalarını içerir; koltuk sertifikası denetlenir ve içe aktarılır. Bağlantı yoksa denemelerden sonra: `error: No connection to the license service …`. |
| `seat-transfer` | Bu kurulumun başka bir donanıma bağlı (`hardware-changed`) koltuğunu çevrimiçi olarak bu makineye taşır; yayıncı dönem başına aktarım sayısını sınırlar. |
| `seat-deactivate` | Bu makinenin koltuğunu serbest bırakır (önce onay ister; betikler için `--yes`), imzalı makbuzu yazar ve lisans bir lisans hizmeti belirtiyorsa serbest bırakmayı oraya bildirir (`--no-online`: bildirmez). |
| `seat-receipt` | Daha önce oluşturulmuş bir makbuzu yeniden yazar. |
| `seat-claim`, `seat-request`, `seat-import` | Yalnızca çevrimdışı etkinleştirme, yayıncıyla anlaşarak: ayrılmış bir koltuğu yerel olarak etkinleştirir, kurulum anahtarıyla imzalanmış bir etkinleştirme isteği yazar (`--replaces` serbest bırakılmış bir koltuğun makbuzunu ekler), koltuk sertifikasını içe aktarır. Aksi halde reddedilir: `error: Offline activation is switched off on this server: …`. |

Hatalar (lisans yok, hesabı olmayan bir e-posta, başka bir kurulum için sertifika, lisans hizmetinin koduyla birlikte bir reddi) `error: …`
olarak sıfırdan farklı bir çıkış koduyla yazdırılır.

## Örnekler {#examples}

```bash
contextindex plugins install ./acme-proto-1.2.0.cipkg
contextindex plugins list
contextindex plugins uninstall acme.proto
```

PowerShell:

```powershell
contextindex plugins install .\acme-proto-1.2.0.cipkg
```

## İlgili sayfalar {#related-pages}

- [Eklentiler](../administration/plugins.mdx)
- [CLI başvurusu](./index.md).
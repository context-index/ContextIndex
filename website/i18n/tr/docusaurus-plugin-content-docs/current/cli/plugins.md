---
title: "contextindex plugins"
description: "Yönetim → Eklentiler ile aynı doğrulama, imza politikası ve denetim günlüğünü kullanarak eklenti paketlerini komut satırından listeleyin, kurun, güncelleyin ve kaldırın."
---

`contextindex plugins`, sunucuya erişimi olan operatörler için *Yönetim → Eklentiler* bölümündeki paket işlemlerini gerçekleştirir:
aynı doğrulama, aynı imza politikası ve aynı denetim günlüğü kullanılır. Paketler betiklerle dağıtıldığında veya tarayıcı üzerinden
karşıya yükleme tercih edilmediğinde kullanışlıdır.

```text
contextindex plugins [list]
contextindex plugins install <package.cipkg> [--allow-unverified]
contextindex plugins uninstall <plugin-id>
```

Başka bir alt komut kullanıldığında veya bir bağımsız değişken eksik olduğunda <span class="ci-msg">error: Usage: contextindex plugins list | install
&lt;package.cipkg&gt; [--allow-unverified] | uninstall &lt;plugin-id&gt;</span> yazdırılır (çıkış kodu `2`).

:::danger[Eklentiler ContextIndex'in izinleriyle çalışır]

Eklenti, ContextIndex içinde çalışan ve onun veri dizinine, veritabanına ve kaynaklara erişimini kullanan .NET kodudur. Yalnızca
güvendiğiniz yayıncıların paketlerini kurun. Kurulum işlemi eklentiyi çalıştırmaz: eklenti ancak bir yöneticinin
*Yönetim → Eklentiler* altında **onaylamasının** ardından çalışır.

:::

## plugins list {#plugins-list}

```text
Plugin loading: disabled (ContextIndex__Plugins__Enabled=true); directory: /srv/contextindex/plugins
Installation id: fc535d39-c8b6-4e56-88a7-157cc5ab74f3
acme.proto  1.2.0  not-approved  publisher: trusted Acme Corp  acme.proto/Acme.Proto.dll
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
| `--allow-unverified` | Sunucu güvenilir imzaları zorunlu tutmuyorsa (`ContextIndex:Plugins:Signing:RequireTrustedSignature`), bu kurulum için imzasız bir paketi veya güvenilmeyen bir anahtarla imzalanmış bir paketi kabul eder. |

Paket, web uygulamasında karşıya yüklenen bir paketle tam olarak aynı denetimlerden geçer: boyut sınırı, bildirim dosyası, her dosyanın
SHA-256 değerinin bildirim dosyasındaki değerle eşleşmesi, paket kökünde bildirim dosyasıyla eşleşen sabit bir kimliğe sahip tek bir
eklenti derlemesinin bulunması, bu ContextIndex ile uyumluluk ve yayıncı imzası. Ardından dosyalar `<plugins>/<plugin-id>/` dizinine
taşınır. Çalışan bir web uygulaması, yeniden başlatma gerektirmeden paketi hemen gösterir.

Başarılı işlem çıktısı:

```text
installed: acme.proto 1.2.0
Publisher: trusted 'Acme Corp', key 1a2b …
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
| <span class="ci-msg">error: Plugin loading is disabled (ContextIndex:Plugins:Enabled = false). Enable it in the deployment configuration first.</span> | **Hem** CLI hem de web uygulaması için `ContextIndex__Plugins__Enabled=true` değerini ayarlayın. |
| <span class="ci-msg">error: Validation failed: package: The package is not signed. Trust the publisher's key or allow unverified packages under Administration → Plugins first.</span> | Paket imzasızdır. Yayıncıya güvenin, doğrulanmamış paketlere izin verin veya `--allow-unverified` seçeneğini kullanın. |
| <span class="ci-msg">… The package is signed by an untrusted publisher key &lt;fingerprint&gt;. …</span> | Bilinmeyen bir anahtarla oluşturulmuş imza için yukarıdaki durum geçerlidir. |
| <span class="ci-msg">… Only packages signed by a trusted publisher can be installed (ContextIndex:Plugins:Signing:RequireTrustedSignature). …</span> | Sunucu yalnızca güvenilir imzaları kabul eder; `--allow-unverified` seçeneği çözüm sağlamaz. |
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
export ContextIndex__Plugins__Enabled=true
contextindex plugins install ./acme-proto-1.2.0.cipkg
contextindex plugins list
contextindex plugins uninstall acme.proto
```

PowerShell:

```powershell
$env:ContextIndex__Plugins__Enabled = "true"
contextindex plugins install .\acme-proto-1.2.0.cipkg
```

## İlgili sayfalar {#related-pages}

- [Eklentiler](../administration/plugins.mdx): web uygulamasında onay, güvenilir yayıncılar ve lisanslar.
- [Eklenti SDK'sı](../developer-guide/plugin-sdk.md): paket oluşturma ve imzalama (yetkili eklenti geliştiricileri).
- [CLI başvurusu](./index.md).

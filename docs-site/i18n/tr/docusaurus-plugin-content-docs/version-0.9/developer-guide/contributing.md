---
title: "Katkıda bulunma ve sürümler"
description: "Lisans ve Katkıda Bulunan Telif Hakkı Devir Sözleşmesi, CCA denetimi, dal ve çekme isteği iş akışı, kod yönergeleri, sürümleme, betalar, kararlı sürüme yükseltme ve acil düzeltmelerle Release işlem hattı, sürüm notları ve tek seferlik depo kurulumu."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Bu sayfa, ContextIndex'te değişiklik yapan herkes ve sürümleri yayımlayan bakım sorumluları içindir. Bağlayıcı metinler depoda bulunur:
[`CONTRIBUTING.md`](https://github.com/context-index/ContextIndex/blob/main/CONTRIBUTING.md),
[`LICENSE.md`](https://github.com/context-index/ContextIndex/blob/main/LICENSE.md) (CISAL 1.1) ve
[`CONTRIBUTOR_ASSIGNMENT.md`](https://github.com/context-index/ContextIndex/blob/main/CONTRIBUTOR_ASSIGNMENT.md) (CCA 1.1). Bu sayfa ile bu
dosyalar arasında farklılık olması durumunda dosyalar esas alınır.

## Lisans ve katkıda bulunan sözleşmesi {#license-and-contributor-agreement}

ContextIndex Core, **ContextIndex Source Available License (CISAL) 1.1** kapsamında dağıtılır. Kaynak kodu erişilebilirdir; lisansı
OSI onaylı **değildir**. Katkıda bulunmadan önce `LICENSE.md` dosyasını okuyun.

:::warning[Sözleşme kabul edilmeden hiçbir katkı dahil edilmez]

Dışarıdan sağlanan kod veya belgeler, yalnızca gerçek hak sahipleri **Katkıda Bulunan Telif Hakkı Devir Sözleşmesi** (CCA) için
geçerli bir kabul beyanında bulunduktan sonra resmî depoya dahil edilebilir. CCA, katkıda bulunanın devredilebilir mali haklarının
**kabul edilmiş bir katkının resmî depoya dahil edildiği anda** Husam Ebish'e koşullu olarak devredilmesini öngörür.
Bir çekme isteği açılması veya bir bakım sorumlusunun *Merge* düğmesine tıklaması tek başına herhangi bir devir gerçekleştirmez. Elektronik kabul
iş akışı etkinleştirilene kadar dışarıdan sağlanan katkılar dahil edilmez.

:::

Göndermeden önce:

- Kodunuz veya belgeleriniz üzerindeki hakların bir işverene, sözleşmeli müşteriye, şirkete, ortak yazara ya da başka bir üçüncü tarafa ait
  olup olmadığını veya bunların denetiminde bulunup bulunmadığını doğrulayın; böyle bir durum varsa yetkilerini alın veya yetkili bir temsilci aracılığıyla sözleşmeyi kabul etmelerini isteyin.
- Ortak yazarlar ve içe aktardığınız ya da cherry-pick ile aldığınız commit'lerin yazarları dahil olmak üzere, çekme isteğinde telif hakkıyla
  korunan materyali bulunan her katkıda bulunanı belirtin. Çekme isteğini açan kişinin kabulü herkesi otomatik olarak kapsamaz.
- Üçüncü taraf materyallerini ve lisanslarını, ayrıca kaynağı belirsiz materyalleri (harici araçlarla oluşturulan kod dahil) açıklayın.
- Yetkiniz olmadan gizli materyaller, ticari sırlar, parolalar, token'lar, diğer gizli bilgiler veya hukuka aykırı biçimde açıklanmış kişisel
  bilgiler asla göndermeyin.

ContextIndex yalnızca ContextIndex tarafından imzalanmış eklentileri kabul eder.

### CCA denetimi {#the-cca-check}

`.github/workflows/cla.yml` iş akışı, her çekme isteğinde **CLA Assistant Lite** aracını (`contributor-assistant/github-action`, v2.6.1 commit'ine sabitlenmiş) çalıştırır:

1. Bir yazar güncel sözleşmeyi kabul etmemişse denetim başarısız olur ve bot, sözleşmenin bağlantısını içeren bir yorum ekler.
2. Yazar, `CONTRIBUTOR_ASSIGNMENT.md` dosyasını okur ve çekme isteğine **tam olarak** şu cümleyi ayrı bir yorum olarak gönderir:

   ```text
   I have read the ContextIndex Contributor Copyright Assignment Agreement 1.1 (SHA-256 dbf04868a9cf25adb72479828ce6fdf6c74916a618e527e36a75d8309db666ab) and I hereby accept it.
   ```

   Hiçbir şey eklenemez, çıkarılamaz veya değiştirilemez; tek bir sözcük de tek bir karakter de. Cümlenin çevresindeki boşluklar ve boş
   satırlar önemli değildir. `I do not agree with Section 5: I have read …` gibi bir yorum kabul sayılmaz: hiçbir kayıt saklanmaz ve
   denetim kırmızı kalır. Düzenlenmiş bir yorum geçerli değildir; yeni bir yorum gönderin.

3. Bakım sorumluları kabul kaydını özel bir depoda saklar. Kayıt, katkıda bulunan kişinin GitHub kullanıcı adını ve kimliğini, çekme isteğini, yorum kimliğini ve kabul zamanını içerir. Denetimi yeniden çalıştırmak için çekme isteğine `recheck` yorumu yazın.
4. Tüm yazarlar kabul ettiğinde bot bunu onaylar. Bakım sorumluları, birleştirmeden önce ortak yazarları ve işveren haklarını yine de elle
   doğrular (CCA Bölüm 9); denetim bunları göremez. Çekme isteği, birleştirmeden sonra kilitlenir.

Bu cümle, sözleşmenin sürümünü ve `CONTRIBUTOR_ASSIGNMENT.md` dosyasının (LF satır sonlarıyla) SHA-256 değerini belirtir; böylece her kayıt
tam olarak bu metne bağlanır. Değiştirilen bir sözleşme için yeni bir sürüm, iş akışında yeni bir özet değeri ve yeni bir imza klasörü gerekir;
aksi takdirde `RepositoryHygieneTests.The_cca_workflow_names_the_version_and_hash_of_the_agreement` testi başarısız olur. Değişmemiş bir sürümü bir kez kabul etmek
normalde sonraki çekme istekleri için yeterlidir; ancak her çekme isteği denetimden geçmelidir. İş akışı,
`PERSONAL_ACCESS_TOKEN` gizli değerini (imza deposuyla sınırlı, *Contents: read and write* yetkisine sahip ayrıntılı bir token) gerektirir ve
GitHub Actions ile çalışır.

Sözleşmenin önceki sürümleri depoda bayt bayt aynı biçimde kalır (`docs/legal/CONTRIBUTOR_ASSIGNMENT-1.0.md`); kabul kayıtları da kendi imza
klasörlerinde saklanır. CCA 1.1'den (12 Aralık 2026; 1.0 yerine CISAL 1.1'e atıfta bulunur ve başka hiçbir şeyi değiştirmez) bu yana denetim
yalnızca güncel sürümün cümlesini kabul eder: 1.0'ı kabul etmiş bir yazar 1.1'i bir kez kabul eder.

## İş akışı {#workflow}

- **Hiç kimse doğrudan `main` dalına gönderim yapmaz**: bakım sorumluları, otomasyon ve Dependabot dahil. Her değişiklik bir dalda
  yapılır ve `main` dalına bir çekme isteği açılır. Katkıda bulunanlar çatallanmış bir depoda çalışır; bakım sorumluları dallarını bu
  depoya `maintainer/…` altında gönderir; dal kural kümesinin onların oluşturmasına izin verdiği tek ön ek budur
  ([tek seferlik kurulum](#one-time-setup)). Dependabot `dependabot/…` kullanır. Kapsamlı değişiklikler için önce bir sorun kaydı açın.
- **İncelemeden önce tam doğrulama çalıştırılır**; bu işlem, güncel `main` dalıyla birleştirilmiş dal üzerinde yapılır: uyarısız bir Release derlemesi ve
  dört test paketi (birim, PostgreSQL dahil entegrasyon, bUnit, uçtan uca; [Testler](./testing.md)). GitHub Actions bu doğrulamayı her
  çekme isteği için Linux x64, Linux ARM ve Windows üzerinde çalıştırır (`main` dalına gönderimlerde, sürüm kapısında ve elle başlatılan
  çalıştırmalarda macOS üzerinde de); çekme isteği açıklaması sonuçları özetler: sayılar, zaman zaman başarısız olduğu bilinen testlerin
  yeniden çalıştırılması ([politika](./testing.md#flaky-tests)), kullanıcı arayüzü değişikliklerinin açık temadaki ekran görüntüleri.
- **Çekme isteği şablonu** (`.github/pull_request_template.md`), bir özet, doğrulama bilgileri ve *Yazarlık ve
  kaynak bilgisi* ister: yazarlar, hak sahibi olabilecek bir işveren veya müşteri, üçüncü taraf materyalleri, harici araçlardan gelen materyaller. Şablondaki
  onay kutuları yalnızca bilgi amaçlıdır; CCA'nın kabulü anlamına gelmez.
- **Bir bakım sorumlusu onaylar ve birleştirir**; birleştirme commit'leri (`--no-ff`) kullanılır ve ardından dal silinir. Çekme isteği bir öneridir,
  kabul edilmiş bir katkı değildir: gerekli sözleşme kabulü veya yetki olmadan bakım sorumluları katkıyı merge, squash, rebase
  ya da cherry-pick yoluyla dahil etmez. Yeni commit'ler veya yazarlar denetimin yenilenmesini gerektirebilir.
- **Bağımlılık güncellemeleri** (Dependabot), ekosistem başına haftalık olarak gruplandırılır (`.github/dependabot.yml`), diğer tüm değişiklikler gibi doğrulanır ve
  kararlı bir sürüme yalnızca bir beta üzerinden ulaşır. Ana sürüm güncellemeleri ayrı çekme istekleri olarak gelir ve açık bir karar gerektirir; action
  güncellemeleri sabitlenmiş commit SHA değerlerini, temel görüntü güncellemeleri ise sabitlenmiş özet değerlerini değiştirir; bu nedenle farklarını inceleyin.
- Commit mesajları İngilizcedir ve değişikliği açıklar.

### Kurulum {#setup}

1. .NET 11 SDK'sını (`global.json` dosyası 11.0.100 sürümüne sabitler ve sonraki 11.0 özellik bantlarını kabul eder) ve Git'i kurun. İsteğe bağlı: pgvector ile
   PostgreSQL, Docker. Ayrıntılar: [Visual Studio'dan çalıştırma](./visual-studio#prerequisites).
2. `dotnet tool restore && dotnet build ContextIndex.sln` (uyarılar hata olarak değerlendirilir).
3. Testleri çalıştırın ([Testler](./testing.md#running-the-tests)).

### Kod yönergeleri {#code-guidelines}

- Modülleri birbirinden bağımsız tutun: Core'un bağımlılığı yoktur, modüller Core portlarına bağımlıdır, altyapı bunları uygular
  ([Mimari](./architecture.md#project-dependencies)).
- Dizinlenen kaynaklara asla yazmayın; çıkarımsal ilişkileri asla doğrulanmış olarak sunmayın; MCP araçlarını salt okunur ve token açısından verimli tutun.
- Analizci değişiklikleri: mevcut belgelerin yeniden analiz edilmesi için analizcinin `Version` değerini artırın, varlık anahtarlarını sabit tutun ve
  kesin satır numaraları ve kesinlik bilgisi içeren testler ekleyin ([Analizciler ve diller](./analyzers.md)).
- Veritabanı değişiklikleri: her iki sağlayıcı için geçişler ve kayıtlı geçmiş ([Veritabanı geçişleri](./database-migrations.md)).
- Lisans başlığı: her yeni dosya lisans başlığıyla başlar. Sürüm denetimindeki pre-commit kancasını bir kez etkinleştirin (`git config core.hooksPath scripts/git-hooks`); her commit başlığı hazırlanan dosyalara ekler; elle: `python3 tools/release/licence_headers.py --fix <paths>`. Başlık yoksa lisans denetimi (`LicenceHeaderTests` ve CI) başarısız olur.
- Kullanıcı arayüzü metinleri: `SharedResource.resx` dosyasında ve sekiz çevirinin tamamında ([Yerelleştirme](./localization.md)); kullanıcı arayüzü bileşenleri
  [tasarım sistemine](./design-system.md) uyar.
- Her paket sürümü `Directory.Packages.props` dosyasındadır (merkezî paket yönetimi); yeni bağımlılıklar için uyumlu bir lisans ve
  `THIRD-PARTY-NOTICES.md` dosyasında bir kayıt gerekir.
- Kullanıcıların görebildiği değişiklikler için `CHANGELOG.md` dosyasında `## [Unreleased]` başlığı altına bir kayıt eklenir ([sürüm notları](#release-notes)).

## Sürümleme {#versioning}

ContextIndex, [Semantic Versioning 2.0.0](https://semver.org) kurallarını izler. Tek bir sürüm tüm ürünü tanımlar: bir derlemedeki her derleme birimi, web
arayüzü, HTTP API, her iki MCP aktarım yöntemi, CLI (arşiv ve .NET araç paketleri) ve kapsayıcı görüntüsü
aynı sürümü taşır.

| Derleme | Sürüm | Kanal | Nasıl |
|---|---|---|---|
| Release işlem hattı tarafından derlenen ön sürüm `vX.Y.Z-beta.N` / `-rc.N` (herhangi bir SemVer ön sürümü) | `X.Y.Z-beta.N` | `prerelease` | İşlem hattı sürümü doğrular ve `-p:ContextIndexReleaseVersion=X.Y.Z-beta.N` parametresini iletir. |
| Test edilmiş bir betadan kararlı sürüme yükseltilen `vX.Y.Z` | `X.Y.Z` | `stable` | Test edilmiş beta ile aynı commit'ten `-p:ContextIndexReleaseVersion=X.Y.Z` parametresiyle derlenir; sürüm dışında yeniden üretilebilirdir. |
| Diğer her şey (yerel derlemeler, CI, kaynaktan `docker build`) | `<prefix>-dev+<commit>` | `dev` | `Directory.Build.props` dosyasındaki `ContextIndexVersionPrefix` değeri ve commit. |

- Tek doğruluk kaynağı `Directory.Build.props` dosyası (`ContextIndexVersionPrefix`, bir sonraki yayının planlanan sürümü) ve
  yayımlanan sürümler için etikettir. `ContextIndexReleaseVersion` değerini yalnızca Release işlem hattı ayarlar; etiketlenmiş bir commit'in yerel derlemesi yine de
  geliştirme derlemesidir. Geliştirme sürümleri SemVer ön sürümleridir (`0.9.0-dev+f75f9a4244c8`, sıralamada `0.9.0` sürümünden önce gelir); böylece yayımlanmış bir sürümle
  asla karıştırılamazlar. MSBuild, `MAJOR.MINOR.PATCH[-PRERELEASE]` biçiminde olmayan bir `ContextIndexReleaseVersion` değerini reddeder
  (`Directory.Build.targets`).
- Commit, .NET SDK'sının Source Link desteğinden gelir (`SourceRevisionId`, `.git` dizininden okunur). `.git` olmadan yapılan derlemelerde (kapsayıcı
  derleme bağlamı bunu dışarıda bırakır) `-p:SourceRevisionId=<sha>` parametresi iletilir. Yalnızca deponun kendi `.git` dizini dikkate alınır: başka bir Git deposunun içine
  çıkarılan kaynak ZIP dosyası, commit bilgisi olmadan `X.Y.Z-dev` olarak derlenir.
- İşlem hattı ayrıca `ContextIndexBuildTimestamp` (yeniden derlemelerin yeniden üretilebilir olması için commit zamanı) ve `ContextIndexRepository`
  (`owner/name`, isteğe bağlı güncelleme denetimi tarafından kullanılır) değerlerini iletir. Geliştirme derlemeleri, derleme biriminin dosya zamanını "(file time)" işaretiyle gösterir.
- Ürün derleme birimleri için `AssemblyVersion` değeri `MAJOR.0.0.0` olur; eklenti sözleşmesi derleme birimleri (`ContextIndex.Plugins.Sdk`,
  `ContextIndex.Core`) ise bunun yerine **eklenti API sürümünü** (`ContextIndexPluginApiVersion`) kullanır; böylece eklentiler, ürün
  sürümleri arasında bağlanmaya devam eder. `FileVersion` değeri `MAJOR.MINOR.PATCH.0` olur; `InformationalVersion` ise commit bilgisiyle birlikte tam SemVer değeridir.

Çalışma zamanında `ContextIndex.Core.Versioning.ProductInfo.Current`, sürüm, kanal, commit, derleme zamanı ve depo bilgilerini sunar:

| Erişim noktası | Gösterilen bilgiler |
|---|---|
| `contextindex --version` | Yalnızca sürüm (betiklerde kullanılabilir). |
| `contextindex version` | Sürüm, kanal, commit, derleme zamanı, çalışma zamanı ve RID, eklenti API sürümü ([`info` ve `version`](../cli/info.md)). |
| `contextindex info` | `version`, `channel`, `commit` ve kurulum bilgilerini içeren JSON. |
| `GET /api/v1/health` | `version` |
| MCP `initialize` (stdio ve HTTP) | `serverInfo.version` |
| Web arayüzü | *Yönetim → Güncellemeler*, *Tanılama*, kenar çubuğundaki örnek kartı |
| Kapsayıcı görüntüsü | OCI etiketleri `org.opencontainers.image.version` ve `.revision` |

`tests/ContextIndex.UnitTests/Versioning`, `tests/ContextIndex.IntegrationTests/Versioning` dizinlerindeki testler ve MCP protokol testleri,
bunların tümünün birbiriyle tutarlı olduğunu denetler.

### Sürüm planı {#version-plan}

| Adım | Etiket | Sürüm | `ContextIndexVersionPrefix` |
|---|---|---|---|
| Şimdi (geliştirme derlemeleri) | – | `0.9.0-dev+<commit>` | `0.9.0` |
| Herkese açık ilk sürüm (beta) | `v0.9.0-beta.1` | `0.9.0-beta.1` (kanal `prerelease`) | `0.9.0` olarak kalır |
| Sonraki betalar ve sürüm adayları | `v0.9.0-beta.2`, `v0.9.0-rc.1` | `0.9.0-beta.2`, `0.9.0-rc.1` | `0.9.0` olarak kalır |
| Kararlı 0.9 | `v0.9.0`, doğrulanmış beta veya RC'den kararlı sürüme yükseltilir | `0.9.0` (kanal `stable`) | sonrasında artırılır (`0.9.1`, `0.10.0` veya `1.0.0`) |
| İlk kararlı ana sürüm | `v1.0.0`, `v1.0.0-rc.N` sürümünden kararlı sürüme yükseltilir | `1.0.0` | ön sürümlerinden önce `1.0.0` |

- Yayımlanan sürümü etiket belirler; önek yalnızca geliştirme derlemelerini adlandırır. Öneki bir sonraki etiketin `MAJOR.MINOR.PATCH` değeriyle
  aynı tutun ve o sürüm yayımlandığında artırın.
- Ön sürümler yalnızca `X.Y.Z-PRE` görüntü etiketini alır; `X.Y` ve `latest` etiketleri yalnızca kararlı bir sürümle birlikte güncellenir.
- Ana sürüm `0` olduğu sürece ürün herkese açık bir betadır: MINOR sürümlerinde uyumsuz değişiklikler hâlâ mümkündür ve bunlar
  değişiklik günlüğünde belirtilir. `0.9.x` → `1.0.0` geçişi, güncelleme denetimi açısından bir ana sürüm yükseltmesidir. Eklenti API sürümünün (`1`) kendi kuralları vardır
 .

### Sürüm numaralandırma {#release-numbering}

- **MAJOR**: HTTP API, MCP araçları, yapılandırma veya eklenti API'sindeki uyumsuz değişiklikler; elle
  geçiş yapılmasını gerektiren değişiklikler.
- **MINOR**: yeni özellikler; yeni şema geçişlerine izin verilir.
- **PATCH**: yalnızca düzeltmeler; geçişe yalnızca veri veya şema sorunlarını düzelttiğinde izin verilir.
- **Ön sürümler** (`-alpha.N`, `-beta.N`, `-rc.N`), ön sürüm kanalında yayımlanır; güncelleme denetimi bunları yalnızca
  bu kanalı kullanmayı seçmiş kurulumlara sunar.
- Daha yeni bir sürüm bir şemayı değiştirdikten sonra **önceki sürümlere dönüş** desteklenmez ([Veritabanı geçişleri](./database-migrations.md#policy)).

## Sürümler {#releases}

Sürümler, **`main` üzerindeki etiketlerdir** (veya bir `release/X.Y` acil düzeltme dalı üzerindeki etiketlerdir); hiçbir zaman bir sürüm dalının birleştirilmesiyle yenisi oluşturulmamaktadırlar ve yalnızca **Release işlem hattı** (`.github/workflows/release.yml`) tarafından, onay düğmeleriyle üç aşamada oluşturulurlar. Bir sürüm önce **beta** olarak
`vX.Y.Z-beta.N` biçiminde yayımlanır; kendini kanıtladığında, **aynı commit** kararlı sürüm numarasıyla derlenip yeniden test edilerek kararlı `vX.Y.Z` sürümüne **yükseltilir**.
Bu nedenle kararlı bir sürüm, önce beta olarak sunulup test edilmemiş hiçbir değişiklik içermez.

[Bir defalık kurulum](#one-time-setup) yayımlamayı etkinleştirene kadar işlem hattının her çalışması bir deneme çalışmasıdır.

```mermaid
flowchart LR
    start(["Run workflow<br/>action: prerelease<br/>version 0.9.0-beta.2"])
    subgraph test ["Stage test (automatic)"]
        direction TB
        plan["plan: version, commit, branch,<br/>CHANGELOG section"]
        build["CI on the commit, archives (4 RIDs),<br/>CLI tool packages, SBOMs,<br/>SHA256SUMS.txt + keyless signature,<br/>image: build, check, Trivy"]
        plan --> build
    end
    subgraph pre ["Stage prerelease (approval)"]
        prerel["tag v0.9.0-beta.2, image :0.9.0-beta.2,<br/>attestations, image signature, GitHub prerelease"]
    end
    start --> test -->|Approve| pre
    promote(["Run workflow<br/>action: promote<br/>version v0.9.0-beta.2"])
    subgraph test2 ["Stage test (automatic)"]
        direction TB
        verify["plan (CHANGELOG 0.9.0 required),<br/>verify the published beta"]
        rebuild["the beta's commit rebuilt as 0.9.0:<br/>CI, archives, CLI tool, SBOMs, image"]
        verify --> rebuild
    end
    subgraph rel ["Stage release (approval)"]
        stable["tag v0.9.0 on the SAME commit,<br/>image :0.9.0 (+ :0.9 :latest when newest),<br/>attestations, image signature, stable release"]
    end
    pre -.->|beta has proven itself| promote --> test2 -->|Approve| rel
```

| Aşama | Ortam | Başlangıç | İzinler |
|---|---|---|---|
| test | `test` (inceleyen yok) | otomatik | `contents: read` (doğrulama için ayrıca `packages: read`, `attestations: read`; `SHA256SUMS.txt` dosyasının imzalama işi için ayrıca `id-token: write`) |
| prerelease | `prerelease` (zorunlu inceleyenler) | **Approve** işleminden sonra | `contents`, `packages`, `id-token`, `attestations: write` |
| release | `release` (zorunlu inceleyenler) | ayrı bir *promote* çalışmasında **Approve** işleminden sonra | aynı izinler |

Yayımlama yalnızca şu koşulların **tümü** sağlandığında gerçekleşir; aksi takdirde çalışma test aşamasından sonra durur ve bir **deneme çalışması** olur: *Dry run* işaretli değildir, `RELEASE_PUBLISHING_ENABLED` depo değişkeni `true` değerindedir ve zorunlu inceleyenlerden biri dağıtımı onaylar.

Bir çalışma, Actions sekmesindeki **Run workflow** ile (betalar ve yükseltmeler için her zaman) veya `vX.Y.Z-PRE` ön sürüm etiketi gönderilerek başlatılır
(etiket yeniden kullanılır, yenisi oluşturulmamaktadır). Kararlı sürüm etiketleri iş akışını hiçbir zaman başlatmaz; yalnızca bir yükseltmeyle oluşturulurlar.

### Belge sürümünü oluşturma {#documentation-version}

Belgeler her alt sürüm için bir kez bulunur (0.9.0-beta.2, 0.9.0 ve 0.9.1 için `0.9`) ve `main` dalı için *Sonraki sürüm* olarak bulunur ([Sürümler](./documentation.md#versions)). Bir yayımın sürümünü **sürüm notlarını ekleyen çekme isteğinde** oluşturun veya güncelleyin: [Beta yayımlama](#publishing-a-beta) ve [Betayı kararlı sürüme yükseltme](#promoting-a-beta-to-stable) bölümlerinin ilk adımında ve [Sürüm dalından acil düzeltmeler](#hotfixes) bölümündeki düzeltmede. Böylece işlem hattının derlediği commit kendi belgelerini taşır. Komutu yayımlanacak commit üzerinde çalıştırın (acil düzeltmede `main` üzerinde değil, kendi `release/X.Y` dalında):

```bash
cd docs-site
npm ci
npm run docs-version -- cut 0.9.0-beta.2   # creates the version 0.9 or updates it
npm run docs-version -- check
```

`versions.json`, `versioned_docs/`, `versioned_sidebars/`, `versioned_screenshots/` ve `i18n/` altındaki `version-0.9` klasörlerini commit'leyin. `docs-images.config.json` dosyasını da commit'leyin: komut, sürümün gösterdiği görsel deposu etiketini (*Sonraki sürüm* etiketi veya `--images-tag <tag>`) bu dosyaya yazar. Bu etiket site derlenmeden önce var olmalıdır ve hiçbir zaman taşınmaz; böylece görseller bu sürüm için erişilebilir kalır. Yayımlanmış bir derlemenin yardım simgesi `docs/0.9/…` adresini, bir geliştirme derlemesinin simgesi `docs/next/…` adresini açar.

### Beta yayımlama {#publishing-a-beta}

1. **Sürüm notları.** `main` dalına yönelik bir çekme isteğinde, `CHANGELOG.md` dosyasındaki `## [Unreleased]` girdilerini
   `## [0.9.0-beta.2] - YYYY-MM-DD` bölümüne taşıyın; `### Highlights` ilk sırada olsun. Geçişleri ve elle uygulanacak yükseltme adımlarını belirtin. Çekme isteğini birleştirin.
2. **İşlem hattını başlatın**: *Actions → Release pipeline → Run workflow* yolunu izleyin; *Use workflow from* için `main` (veya acil düzeltme için `release/X.Y`),
   *action* için `prerelease`, *version* için `0.9.0-beta.2` seçin; *commit* alanını boş bırakın (dalın son commit'i) veya o dalın daha eski bir commit'ini girin; *Dry run* işaretli olmasın. Çalışma, "Prerelease 0.9.0-beta.2" olarak listelenir.
3. **Test aşaması kendiliğinden çalışır**: plan; o commit üzerinde CI sürecinin tamamı; dört platformun tümü için sunucunun ve istemci aracının kendi kendine yeterli arşivleri (her biri
   sürümü bildirmelidir);; CLI'ın .NET araç paketleri (*Test · CLI .NET tool packages* işi: paketlenir, `scripts/release/check-cli-tool-packages.py` ile denetlenir, yalnızca bu paketlerden kurulur ve çalıştırılır); SPDX SBOM'ları; kapsayıcı görüntüsü (derlenir, sürümü ve root olmayan kullanıcıyla çalışması denetlenir,
   Trivy ile taranır; düzeltilebilir High veya Critical bulgular başarısızlığa neden olur). Ardından her varlık için `SHA256SUMS.txt` yazılır, tam sürümü
   eksiksiz ve fazlasız listelediği denetlenir (`scripts/release/check-checksums.py`), cosign ile anahtarsız imzalanır (`SHA256SUMS.txt.sigstore.json`) ve
   imza hemen doğrulanır ([Sağlama toplamları ve imzalar](#checksums-and-signatures)). Dosyalar, sağlama toplamı dosyası ve imzası
   çalışma çıktıları olarak karşıya yüklenir; daha sonra tam olarak bu dosyalar yayımlanır. Çalışmadan başka hiçbir şey dışarı çıkmaz (imza,
   Sigstore'un herkese açık şeffaflık günlüğüne kaydedilir).
4. Çalışmanın özetini (sürüm planını ve yayımlanacak sürüm notlarını), işleri, Trivy tablosunu ve çıktıları **inceleyin**.
5. **Onaylayın**: *Review deployments* → **prerelease** seçeneğini işaretleyin → **Approve and deploy**. *Reject* çalışmayı sonlandırır; hiçbir şey yayımlanmaz.
6. **Ön sürüm aşaması**, varlıkları test aşamasının imzalı `SHA256SUMS.txt` dosyasına göre yeniden denetler ve dosyanın imzasını doğrular,
   her varlığın derleme kökenini tasdik eder, test edilen commit üzerinde açıklamalı etiketi oluşturur (veya gönderilmiş bir etiketi yeniden kullanır), test aşamasının derleme önbelleğinden
   çok mimarili `ghcr.io/<owner>/contextindex:0.9.0-beta.2` görüntüsünü gönderir (asla `latest` veya `0.9` kullanmaz), görüntünün
   sürümü bildirdiğini ve root olmayan kullanıcıyla çalıştığını denetler, tasdikini oluşturur, özet değerine göre imzalar (cosign, anahtarsız) ve bu imzayı doğrular;
   ardından GitHub ön sürümünü yayımlar: taslak olarak oluşturulur, ekli varlıkları yeniden indirilip `SHA256SUMS.txt` dosyasına göre denetlenir,
   yalnızca eşleşmeleri durumunda notlarla (önce öne çıkanlar) ve doğrulama komutlarıyla yayımlanır.

`Directory.Build.props` dosyasındaki önek aynı kalır (`0.9.0`, tüm `v0.9.0-*` ve `v0.9.0` sürümlerini kapsar; eşleşmediğinde plan uyarı verir).

### Betayı kararlı sürüme yükseltme {#promoting-a-beta-to-stable}

1. **Kararlı sürüm notları (zorunlu).** Dala yönelik bir çekme isteğinde, önce öne çıkanlar olmak üzere `## [0.9.0] - YYYY-MM-DD` bölümünü ekleyin; bu bölüm
   betaları özetleyebilir. Bu bölüm olmadan plan başarısız olur.
2. **Yükseltmeyi başlatın**: `main` (veya betanın `release/X.Y` dalı) üzerinden *Run workflow* seçeneğini kullanın; *action* için `promote`, *version* için
   `v0.9.0-beta.2` (beta etiketi) girin.
3. **Test aşaması betayı doğrular, ardından yeniden derleyip test eder.** Beta mevcuttur ve yayımlanmış bir ön sürümdür, commit'i dal üzerindedir,
   `v0.9.0` henüz mevcut değildir (veya başarısız bir çalışmadan sonra aynı commit'i gösterir), `## [0.9.0]` bölümü mevcuttur, betanın varlıkları
   eksiksizdir ve Sigstore imzası bu işlem hattına ait olan `SHA256SUMS.txt` dosyasıyla eşleşir, her varlığın
   bu depoya ait geçerli bir derleme kökeni tasdiki vardır ve betanın sürümünde kaydedilen görüntü özet değeri bu işlem hattı tarafından imzalanmıştır ve
   onun da tasdiki vardır. Ardından betanın commit'i `0.9.0` olarak yeniden derlenir ve yeni bir imzalı
   `SHA256SUMS.txt` dosyası dahil, tıpkı bir beta gibi test edilir.
4. **release** ortamına dağıtımı **onaylayın**.
5. **Sürüm aşaması**, **aynı commit** üzerinde `v0.9.0` etiketini oluşturur, tam olarak bu çalışmada derlenen dosyaları yayımlar (bu çalışmanın test aşamasına ait
   `SHA256SUMS.txt` ve imzasıyla birlikte, yeniden denetlenerek), görüntüyü `0.9.0` olarak gönderir (en yeni `0.9.x` olduğunda ayrıca `0.9`,
   en yeni kararlı sürüm olduğunda ayrıca `latest` olarak), denetler, tasdikini oluşturur, imzalar ve doğrular; ardından kararlı sürümü yayımlar (önce taslak olarak,
   ekli varlıklar denetlenerek). Yalnızca en yeni kararlı sürüm olduğunda deponun *Latest release* sürümü olur.
6. **Sonrasında** `ContextIndexVersionPrefix` değerini planlanan bir sonraki sürüme yükseltin (bir çekme isteği ile).

Yükseltilmiş bir sürümdeki her program kararlı sürüm numarasını bildirir (`--version`, arayüz, `/api/v1/health`, MCP `serverInfo.version`,
görüntü etiketi, `contextindex-0.9.0-<rid>.*` arşiv adları). Uygulama içindeki sürüm notları, o commit'in `CHANGELOG.md` dosyasından alınır;
GitHub sürümü yeni `## [0.9.0]` bölümünü gösterir ve commit'i derlenen betayı belirtir.

### Sürüm dalından acil düzeltmeler {#hotfixes}

1. Kararlı `v0.9.0` etiketinden bir defaya mahsus `release/0.9` dalını oluşturun (dal adları `release/X.Y` biçimindedir; işlem hattı bu daldan yalnızca `X.Y.*`
   sürümlerini kabul eder).
2. `release/0.9` dalına yönelik bir çekme isteği ile düzeltmeyi yapın; `ContextIndexVersionPrefix` değerini `0.9.1` olarak ayarlayın ve `## [0.9.1-beta.1] - YYYY-MM-DD` bölümünü ekleyin.
   Düzeltmeyi ikinci bir çekme isteği ile `main` dalına taşıyın.
3. Beta: `release/0.9` üzerinden *Run workflow* seçeneğini `prerelease`, `0.9.1-beta.1` değerleriyle kullanın; onaylayın.
4. Kararlı sürüm: `release/0.9` üzerinden *Run workflow* seçeneğini `promote`, `v0.9.1-beta.1` değerleriyle kullanın; onaylayın. `0.9` etiketi `0.9.1` sürümüne taşınır; `latest` ise yalnızca `0.9.1`
   tüm kararlı sürümler arasında en yenisi olduğunda taşınır.

İşlem hattı, acil düzeltmeler için de her zaman beta gerektirir. Bir `release/X.Y` dalı, oluşturulduğu sıradaki iş akışını ve sürüm
betiklerini korur.

### İşlem hattının uyguladığı kurallar {#rules-the-pipeline-enforces}

| Kural | Uygulandığı yer |
|---|---|
| Sürüm, derleme meta verisi olmadan SemVer `MAJOR.MINOR.PATCH[-PRERELEASE]` biçimindedir | `scripts/release/validate-tag.sh` |
| Bir *prerelease* çalışması yalnızca ön sürüm numarası alır; kararlı sürümler yalnızca *promote* ile oluşturulur | `scripts/release/plan.sh` |
| Sürümler, `main` veya eşleşen bir `X.Y` ile `release/X.Y` dalından gelir ve commit o dal üzerindedir | `plan.sh`, ortamların dağıtım kuralları |
| Mevcut bir etiket asla taşınmaz; yeniden çalıştırma, etiketin commit'iyle devam eder | `plan.sh`, `create-tag.sh` |
| Zaten yayımlanmış bir sürümün ön sürümü oluşturulamaz | `plan.sh` |
| Yükseltilen commit, betanın commit'idir | `plan.sh` |
| Ön sürüm için commit'in `CHANGELOG.md` dosyasında `## [X.Y.Z-PRE]` bölümü; yükseltme için dalın son commit'inde `## [X.Y.Z]` bölümü gerekir | `plan.sh` |
| `latest`, `X.Y` ve *Latest release* yalnızca en yeni sürüm için taşınır (sürüm sırasına göre) | `plan.sh`, `github-release.sh` |
| Değişiklik günlüğü bölümü boş değildir ve öne çıkanlar varsa `### Highlights` ile başlar | `scripts/release/changelog-notes.sh` |
| Yayımlanmış bir GitHub sürümü asla değiştirilmez; başarısız bir çalışmanın taslağı yenisiyle değiştirilir | `scripts/release/github-release.sh` |
| Yalnızca varlıkları ve görüntüyü bu deponun sağlama toplamlarını, imzalarını ve derleme kökenini taşıyan yayımlanmış bir beta yükseltilir | *Test · verify the beta* |
| `SHA256SUMS.txt`, her varlığı SHA-256 değeriyle listeler; eksik veya fazla hiçbir şey yoktur ve sürüm eksiksizdir (4 arşiv, 4 istemci aracı arşivi, SDK paketi, CLI araç paketleri, her biri için bir SBOM) | `scripts/release/check-checksums.py`: test aşamasında, yayımlama işinde yeniden, yayımlamadan önce taslağın ekli varlıklarında (`github-release.sh`) ve yükseltmeden önce betada |
| `SHA256SUMS.txt` ve görüntü (özet değerine göre), kullanıcıların denetlediği kimlikle anahtarsız imzalanır ve aynı çalışmada doğrulanır; bozuk bir imza, herhangi bir şey yayımlanmadan önce çalışmayı başarısız kılar | `scripts/release/sigstore.sh`, *Test · SHA256SUMS.txt and its keyless signature*, yayımlama işleri |
| Derlenen her program, paket ve görüntü sürüm numarasını bildirir | `build-artifact.sh`, SDK ve görüntü işleri |
| Etiket başına aynı anda tek yayımlama | iş akışı ve iş `concurrency` ayarı |

`scripts/release/self-test.sh` (CI tarafından çalıştırılır), bu betikleri geçici bir Git deposu ve `gh` için bir taklit uygulama ile test eder: sağlama toplamı
denetimi de buna dahildir (eksiksiz bir sürüm klasörü başarılı olur; değiştirilmiş, fazla veya eksik bir varlık, eksik ya da geçersiz bir imza paketi, eksik bir sürüm
ve hatalı biçimlendirilmiş her `SHA256SUMS.txt` başarısız olur); ayrıca imzalama kimliği (kabul edilen ve reddedilen iş akışı ref'leri) ve ekli
varlıkları imzalı olanlardan farklı olan bir taslağın asla yayımlanmadığı test edilir.

| Deneme çalışmasında | |
|---|---|
| **çalışır** | test aşamasındaki her derleme ve test; `SHA256SUMS.txt` ve eksiksizlik denetimi; `SHA256SUMS.txt` dosyasının anahtarsız imzası ve doğrulanması (değiştirilmiş bir dosyanın başarısız olduğunun denetlenmesi de dahil). Sağlama toplamı dosyası ve imza paketi çalışma çıktılarıdır (`integrity`); imza, depo, iş akışı ve ref bilgileriyle Sigstore'un herkese açık şeffaflık günlüğüne kaydedilir; bu, amaçlanan davranıştır. |
| **atlanır** (yayımlama yaparlar) | derleme kökeni tasdikleri, görüntünün gönderilmesi, görüntü imzası ve doğrulanması, etiket, GitHub sürümü ve ekli varlıklarının denetlenmesi |

### Deneme çalışmaları {#dry-runs}

GitHub'da: **Dry run** işaretli olarak *Run workflow* seçeneği, test aşamasının tamamını çalıştırır ve durur; `RELEASE_PUBLISHING_ENABLED` değeri `true` olana kadar her
çalışma bir deneme çalışmasıdır. Yerel olarak makineden dışarı hiçbir şey çıkmaz:

```bash
scripts/release/validate-tag.sh v0.9.0-beta.2
scripts/release/plan.sh prerelease 0.9.0-beta.2 main          # needs origin/main; RELEASE_REMOTE= uses local branches
scripts/release/plan.sh promote v0.9.0-beta.2 main            # needs the beta tag and a [0.9.0] section on main
scripts/release/changelog-notes.sh Unreleased                 # or a version
scripts/release/build-artifact.sh 1.2.3-local.1 <rid> dist    # any valid version
scripts/release/checksums.sh dist                             # writes SHA256SUMS.txt
python3 scripts/release/check-checksums.py dist [--version 1.2.3-local.1]   # listed, matching, nothing extra (and complete)
scripts/release/sigstore.sh identity <owner>/<repo>           # the certificate identity the signatures are verified with
scripts/release/self-test.sh
python3 scripts/ci/check-workflows.py
docker buildx build -f docker/Dockerfile --platform linux/amd64 --build-arg CONTEXTINDEX_RELEASE_VERSION=1.2.3-local.1 -t contextindex:local .
```

Bir test sürümünü derlemek, bu sürümü paylaşılan `bin` ve `obj` klasörlerine yazar; ardından normal bir `dotnet build` çalıştırın.

### Sürüm notları {#release-notes}

`CHANGELOG.md`, [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) biçimini izler: her sürüm için bir `## [X.Y.Z(-PRE)] - YYYY-MM-DD` başlığı
(devam eden çalışmalar için `## [Unreleased]`) ve geliştiriciler ile yöneticiler için yazılmış `-` liste öğelerinden oluşan `### Added`, `### Changed`, `### Deprecated`, `### Removed`, `### Fixed` ve
`### Security` bölümleri bulunur. Boş olmayan bir `### Security` bölümü, güncelleme denetiminde
sürümü güvenlik sürümü olarak işaretler: yöneticilerin güncelleme bildirimi bir uyarıya dönüşür
([Güncellemeler](../administration/updates#security-releases)). Uyarının anlamını koruması için bu bölümü yalnızca gerçek güvenlik düzeltmeleri için kullanın.

Her sürümün, doğrudan sürüm başlığının altında bir **`### Highlights`** bölümü olabilir (işlem hattı başka bir yerde olmasını reddeder):

- ContextIndex kullanan kişiler için sade bir dille yazılmış 3 ila 10 madde: artık neler yapabildikleri, nelerin iyileştiği. Sınıf adları, ayar
  anahtarları, uç noktalar veya geçişler bulunmamalıdır; her madde bir veya iki cümle olmalıdır.
- Yalnızca kullanıcıların görebildiği değişiklikler. Yalnızca satır içi Markdown (kalın, italik, kod, http(s) bağlantıları); HTML veya görsel kullanmayın.
- Çalışırken `[Unreleased]` bölümünün öne çıkanlarına ekleme yapmaya devam edin; sürüm hazırlandığında bunlar sürümle birlikte taşınır.

Notlar, GitHub sürümünde (`changelog-notes.sh` ve görüntü etiketini, özet değerini ve
doğrulama komutlarını ekleyen `release-body.sh`), uygulamada (*Sürüm notları*, `/release-notes`, çevrimdışı çalışması için `ContextIndex.Web` içine gömülü `CHANGELOG.md` dosyasından;
[Sürüm notları](../user-guide/release-notes.mdx)) ve daha yeni sürümler için *Yönetim → Güncellemeler* sayfasında görünür. Ayrıştırıcı
(`ContextIndex.Core.Versioning.ChangelogParser`) toleranslıdır; `ChangelogParserTests`, deponun `CHANGELOG.md` dosyasının uyarı olmadan
ayrıştırıldığını ve `[0.9.0-beta.1]` bölümünün 3 ila 10 öne çıkan maddeyle başladığını denetler.

İlk beta için `0.9.0-beta.1` sürüm notlarını gözden geçirin. Ön sürüm iş akışını `main` dalındaki incelenmiş commit üzerinde **Dry run** seçeneğiyle çalıştırın. Tüm kontroller başarılı olunca aynı commit için yayımlamayı etkinleştirerek akışı yeniden çalıştırın ve korumalı aşamayı onaylayın. İş akışı `v0.9.0-beta.1` etiketini oluşturur. İndirilen dosyaların sağlama toplamlarını, imzayı ve kaynak kaydını doğrulayın. Arşivden çıkarılan web sunucusunu başlatın ve yayımlanan imajı özet değeriyle çalıştırın. Yönetici tanılama ekranında her ikisinin de durumu `official` olarak göründükten sonra üretimde `REQUIRE_BUILD_ATTESTATION=true` ayarını etkinleştirin.

### Sürüm çıktıları {#release-artifacts}

| Varlık | İçerik |
|---|---|
| `contextindex-<version>-<rid>.zip` / `.tar.gz` (win-x64, linux-x64, linux-arm64, osx-arm64) | `web/` (web barındırıcısı), `cli/` (CLI ve stdio MCP), `LICENSE.md`, `THIRD-PARTY-NOTICES.md`, `README.md`, `CHANGELOG.md`, `VERSION`. Kendi kendine yeterlidir (.NET kurulumu gerekmez), tek dosyalı değildir. |
| `contextindex-agent-<version>-<rid>.zip` / `.tar.gz` (win-x64, linux-x64, linux-arm64, osx-arm64) | [İstemci aracı](../installation/client-agent): `contextindex-agent` (Windows'ta `.exe`), kendi kendine yeterli, kırpılmış, tek dosyalı bir yürütülebilir dosya; yanında `README.md`, `LICENSE.md`, `THIRD-PARTY-NOTICES.md` ve `VERSION` bulunur (`scripts/release/build-agent-artifact.sh`; bildirdiği sürümü denetleyen arşivler işi tarafından derlenir). `/account/agent` bu adlara bağlantı verir. |
| `contextindex-agent-<version>-osx-arm64.pkg`, `contextindex-agent-<version>-<rid>.deb` / `.rpm` (linux-x64, linux-arm64) | İstemci aracının yükleyici paketleri ([macOS ve Linux için istemci aracı paketleri](../installation/client-agent-macos-linux)); yükleyiciler işi tarafından ilgili platformun araç arşivinden derlenir (`scripts/release/package-agent-pkg.sh`, `package-agent-deb.sh`, `package-agent-rpm.sh`) ve `installer-agent-pkg.yml`, `installer-agent-deb.yml` ile `installer-agent-rpm.yml` tarafından test edilir. |
| `ContextIndex.Cli.<version>.nupkg` + `ContextIndex.Cli.<rid>.<version>.nupkg` | .NET aracı olarak CLI (`contextindex` komutu): bir yönlendirme paketi ve her RID (`win-x64`, `linux-x64`, `linux-arm64`, `osx-arm64`) için yalnızca o platformun yerel kitaplıklarını içeren, çerçeveye bağımlı bir paket (her biri yaklaşık 32 MB; platformdan bağımsız tek bir paket, her platformun yerel kitaplıklarını taşırdı ve yaklaşık 230 MB olurdu). Apphost yoktur: `dotnet contextindex.dll` ile çalışır. `dotnet tool install -g ContextIndex.Cli --version <version> --source <folder>` ile kurulur ([CLI başvurusu](../cli/index.md#net-tool)); nuget.org üzerinde bulunmaz. |
| `*.spdx.json` | Her arşiv ve paketin SPDX 2.3 SBOM'u. |
| `SHA256SUMS.txt` | Her varlığın SHA-256 değeri (`sha256sum` biçiminde, sıralı); `scripts/release/check-checksums.py`, tam olarak ekli dosyaları listelediğini denetler. |
| `SHA256SUMS.txt.sigstore.json` | `SHA256SUMS.txt` dosyasının anahtarsız Sigstore imzası (cosign paketi: imza, sertifika, şeffaflık günlüğü girdisi). |
| `ghcr.io/<owner>/contextindex:<version>` | linux/amd64 ve linux/arm64; BuildKit SBOM'u ve köken bilgisi, GitHub köken tasdiki, özet değerine göre cosign imzası. |



Windows, macOS ve Linux komutlarını, SmartScreen ve Gatekeeper'ı, .NET aracını ve Docker'ı kapsayan kullanıcı kılavuzu
[İndirilen bir dosyayı doğrulama](../installation/verify-download) sayfasındadır; her sürümün açıklaması komutları görüntü özet değeriyle birlikte tekrarlar. Bakım sorumluları için:

```bash
sha256sum -c SHA256SUMS.txt --ignore-missing
cosign verify-blob SHA256SUMS.txt --bundle SHA256SUMS.txt.sigstore.json \
  --certificate-identity-regexp "$(scripts/release/sigstore.sh identity <owner>/<repo>)" \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
gh attestation verify contextindex-1.2.3-linux-x64.tar.gz --repo <owner>/<repo>
gh attestation verify oci://ghcr.io/<owner>/contextindex:1.2.3 --repo <owner>/<repo>
cosign verify ghcr.io/<owner>/contextindex@sha256:<digest> \
  --certificate-identity-regexp "$(scripts/release/sigstore.sh identity <owner>/<repo>)" \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
```

`osx-arm64` ikili dosyaları ad-hoc imzalıdır, noter onaylı değildir; Windows ikili dosyaları Authenticode imzalı değildir. Her ikisi de belgelenmiş
sınırlamalardır (ücretli kod imzalama yoktur; bunun yerine sağlama toplamları ve anahtarsız imzalar kullanılır).

### Sağlama toplamları ve imzalar {#checksums-and-signatures}

- **Tek sağlama toplamı dosyası, tek imza.** Test aşaması, tüm varlıklar için `SHA256SUMS.txt` dosyasını (`scripts/release/checksums.sh`) yazar: dört
  arşiv, dört istemci aracı arşivi, CLI araç paketleri ve bunların SBOM'ları. `scripts/release/check-checksums.py --version <version>`
  tam olarak bu kümeyi gerektirir: her dosya eşleşen bir SHA-256 değeriyle listelenmelidir; satırı olmayan dosya, dosyası olmayan satır veya
  sürümün parçası olmayan herhangi bir öğe bulunmamalıdır. cosign, sağlama toplamı dosyasını imzalar (`cosign sign-blob --yes --bundle SHA256SUMS.txt.sigstore.json`); tek bir imza,
  listelenen her dosyayı kapsar.
- **Anahtarsız.** cosign, işin GitHub OIDC token'ı için Sigstore'un Fulcio hizmetinden kısa ömürlü bir sertifika alır; saklanacak,
  döndürülecek veya sızabilecek bir anahtar yoktur ve imza herkese açık Rekor günlüğüne kaydedilir. Sertifika, çalışmanın başlatıldığı
  ref üzerindeki iş akışını belirtir. Sürümler `main`, bir `release/X.Y` dalı (*Run workflow*) veya gönderilmiş bir ön sürüm etiketinden başlatılır; bu nedenle kullanıcıların denetlediği kimlik,
  `scripts/release/sigstore.sh identity` komutunun düzenli ifadesidir (bu depo için:
  `^https://github\.com/context-index/ContextIndex/\.github/workflows/release\.yml@refs/(heads/main|heads/release/[0-9]+\.[0-9]+|tags/v[0-9]+\.[0-9]+\.[0-9]+-[0-9A-Za-z.-]+)$`)
  ve sertifikayı veren `https://token.actions.githubusercontent.com` adresidir. `refs/tags/v…` ile sınırlandırılmış bir kimlik,
  dal üzerinde çalışan *Run workflow* ile başlatılan her sürümü reddederdi. İmzalamadan önce iş, kendi kimliğinin (`GITHUB_WORKFLOW_REF`)
  bu ifadeyle eşleştiğini denetler.
- **Aynı çalışmada doğrulanır.** İmzalamanın hemen ardından test aşaması, imza paketini bu kimlik ve çalışmanın commit'iyle
  (`--certificate-github-workflow-sha`) doğrular ve değiştirilmiş bir `SHA256SUMS.txt` dosyasının başarısız olduğunu denetler. Yayımlama işi, indirilen
  varlıkları denetler ve herhangi bir tasdik veya etiket oluşturmadan önce imzayı yeniden doğrular; gönderilen görüntüyü özet değerine göre imzalar (`cosign sign --yes
  <image>@sha256:<digest>`, asla etiketle değil) ve `cosign verify` ile doğrular; `scripts/release/github-release.sh` ise taslağı
  yalnızca ekli varlıkları imzalı sağlama toplamı dosyasıyla bayt bayt eşleştiğinde yayımlar. Herhangi bir başarısızlık çalışmayı durdurur; hiçbir şey yayımlanmaz.
- **Araçlar.** `sigstore/cosign-installer` (commit SHA değeriyle sabitlenmiştir, cosign 3.x sürümünü kurar ve sağlama toplamını denetler);
  GitHub tasdikleri için `actions/attest-build-provenance` (yalnızca yayımlama işleri).

### Sürüm arşivlerinde GPU embedding'leri {#gpu-embeddings-in-the-release-archives}

Her arşivin içeriği (proje sahibinin kararı: ek kurulum olmadan çalıştığı her yerde GPU embedding'leri):

| Arşiv | ONNX Runtime | GPU embedding'leri |
|---|---|---|
| `win-x64` (ve derlendiğinde `win-arm64`) | DirectML derlemesi, 1.24.4 (`-p:ContextIndexDirectML=true`; Windows'taki her derlemenin varsayılanı da budur) | DirectX 12 destekleyen herhangi bir GPU üzerinde DirectML. Windows 11, yeterince güncel bir `DirectML.dll` dosyasıyla gelir; Windows 10 (ve eski Windows 11 sürümleri) için Microsoft'un yeniden dağıtılabilir paketi Donanım sekmesinden kurulabilir. |
| `osx-arm64` | CPU paketi, 1.32 (CoreML yürütme sağlayıcısını içerir) | CoreML (*Apple GPU / Neural Engine*), yalnızca bir yönetici seçtiğinde; **henüz gerçek donanımda doğrulanmadı**, her hatada CPU'ya geri dönülür. |
| `linux-x64`, `linux/amd64` için kapsayıcı imajı | CUDA destekli derlemenin çekirdeği ve sağlayıcı köprüsü kitaplığı (`libonnxruntime.so`, `libonnxruntime_providers_shared.so`), 1.32.0 (`Microsoft.ML.OnnxRuntime.Gpu.Linux`, `-p:ContextIndexOnnxGpuCore=true`, Linux x64'te varsayılan); bu paketin CUDA ve TensorRT sağlayıcıları ile hiçbir CUDA kitaplığı dağıtılmaz | CUDA, bir yönetici istediğinde CUDA sağlayıcısını ve CUDA çalışma zamanını indiren ve sağlayıcıyı bu çekirdekle eşleştiren NVIDIA hızlandırma eklentisi üzerinden. Eklenti olmadan ya da NVIDIA GPU'su olmadan aynı dosyalar CPU üzerinde çalışır (çekirdek hiçbir CUDA kitaplığına bağlı değildir). |
| `linux-arm64`, `linux/arm64` için kapsayıcı imajı | CPU paketi, 1.32 (arm64 için GPU çekirdek paketi yoktur) | Yok: Linux arm64 için bir eklentiyle eşleştirilebilecek bir CUDA ONNX Runtime derlemesi yoktur. |
| CLI .NET araç paketleri | CPU paketi, 1.32 | Yok (RID'den bağımsız paketler). |

**Çekirdeğin neden CUDA destekli derlemeden olması gerekir.** NVIDIA eklentisinin CUDA sağlayıcısı gibi bir üreticinin yürütme sağlayıcısı bir *sağlayıcı köprüsü* kitaplığıdır: ana makinenin ONNX Runtime çekirdeğini, yalnızca aynı derleme yapılandırmasına sahip bir çekirdeğin aynı biçimde düzenlediği bir tablo üzerinden geri çağırır. CPU paketinin 1.32.0 çekirdeği ile `Microsoft.ML.OnnxRuntime.Gpu.Linux` paketinin 1.32.0 çekirdeği aynı sürümdür ancak aynı derleme değildir (ikincisi ayrıca `OrtSessionOptionsAppendExecutionProvider_CUDA` ve `OrtSessionOptionsAppendExecutionProvider_Tensorrt` işlevlerini dışa aktarır ve `libonnxruntime_providers_shared.so` dosyasının içeriği farklıdır). CPU paketinin çekirdeğiyle sunucu ilk CUDA oturumunda bir bellek erişim hatasıyla (SIGSEGV) sonlandı (iki Tesla T4 GPU'lu bir makinede yeniden üretildi, 2026-12-02); diğer çiftle aynı çalıştırma embedding'leri GPU üzerinde üretir. Bu çift, CPU paketinin çiftinden 3,2 MB daha büyüktür, aynı bağımlılıklara sahiptir (yalnızca C ve C++ çalışma zamanı kitaplıkları, hiçbir CUDA kitaplığı yok: `readelf -d`), NVIDIA GPU'su olmayan bir makinede başlar ve CPU oturumlarını CPU derlemesi gibi çalıştırır (bunu `OnnxRuntimeCoreTests` ve sürüm otomatik testi denetler).

`scripts/release/onnx-flavor.sh <rid>` karar verir (`win-*` için `directml`, `linux-x64` için `gpu-core`, diğerleri için `cpu`); `build-artifact.sh`, `-p:ContextIndexDirectML=true|false` ve `-p:ContextIndexOnnxGpuCore=true|false` değerlerini geçirir (her zaman açıkça: derlemenin kendi varsayılanları arşivin çalışma zamanı kimliğine değil derleme makinesine bağlıdır ve geri yükleme çalışma zamanı kimliğini görmez) ve ardından `scripts/release/check-onnx-runtime.sh` betiğini çalıştırır; bu betik, `web/` veya `cli/` yerel kitaplığın diğer derlemesini içerdiğinde, arşivde herhangi bir `DirectML*.dll` bulunduğunda, bir Linux arşivi CUDA ya da TensorRT sağlayıcısı veya bir CUDA kitaplığı içerdiğinde, Linux x64 çekirdeği `OrtSessionOptionsAppendExecutionProvider_CUDA` işlevini dışa aktarmadığında (CPU paketinin çekirdeğidir), bir CUDA kitaplığına bağlı olduğunda ya da `libonnxruntime_providers_shared.so` dosyası eksik olduğunda derlemeyi başarısız kılar. Dockerfile aynı denetimi imajın yayımlanmış klasörlerinde çalıştırır. `build-artifact.sh` ortamındaki `CONTEXTINDEX_DIRECTML`: `auto` (varsayılan; `release.yml` bunu ayarlar), `true` (aynısı) veya `false` (`win-*` için de CPU derlemesi, örneğin yerel bir geliştirici arşivi). `CONTEXTINDEX_ONNX_GPU_CORE`: `auto` (varsayılan), `true` (aynısı) veya `false` (`linux-x64` için de CPU paketinin çekirdeği; NVIDIA eklentisini hiç almayacak bir arşiv için). `scripts/release/self-test.sh` her iki betiği de kapsar.

**Kaynaktan derlemeler aynı ayrımı izler** (`Directory.Build.props`): Windows'ta bir derleme (`dotnet build`, `dotnet run`, `dotnet test`, Aspire, Visual Studio) ve bir `win-*` çalışma zamanı kimliği için derleme DirectML derlemesini kullanır; Linux x64'te bir derleme ve `linux-x64` için bir derleme CUDA destekli çekirdeği kullanır (`ContextIndexOnnxGpuCore`; böylece bir geliştirme derlemesi sürümle aynı dosyaları taşır; `-p:ContextIndexOnnxGpuCore=false` ona CPU paketinin çekirdeğini verir; ilk geri yükleme 246 MB'lık paketi indirir, bunun yalnızca iki çekirdek dosyası kopyalanır); diğer tüm derlemeler CPU derlemesini kullanır. CPU hem DirectML derlemesi hem de CUDA destekli çekirdek üzerinden çalışmaya devam eder; bu yüzden kullanılabilir GPU'su olmayan bir makine embedding'leri eskisi gibi CPU üzerinde üretir. `-p:ContextIndexDirectML=false` bir Windows derlemesini CPU derlemesine geçirir; Windows'ta yapılan Linux veya macOS derlemesi de buna ihtiyaç duyar, Windows'ta yapılan `linux-x64` derlemesi ise ayrıca `-p:ContextIndexOnnxGpuCore=true` gerektirir (kitaplıklar çalışma zamanı kimliği olmadan geri yüklenir; böyle bir derleme, yerel ONNX Runtime içermeyen bir arşiv üretmek yerine bu ipucuyla durur). Kod, ONNX Runtime'ın her iki sürümüyle de derlenir (1.24.4 ve 1.32).

**`DirectML.dll` hiçbir zaman dağıtıma dahil edilmez.** Yeniden dağıtılabilir paket (`Microsoft.AI.DirectML`, mimari başına 18,5 MB) MIT lisanslı
değildir (depodaki `THIRD-PARTY-NOTICES.md` dosyası); yalnızca NuGet'in kopyalamasını önlemek için `ExcludeAssets="all"` ile başvurulur.
ONNX Runtime ilk DirectML oturumunu oluştururken `DirectML.dll` dosyasını adıyla yükler; bu nedenle aynı adlı bir modül önceden
yüklenmemişse Windows'un kendi kopyası kullanılır.

**En düşük DirectML sürümü: 1.14.0**, katalog modellerinde ONNX Runtime 1.24.4 ile ölçülmüştür: 1.9.0 ile 1.13.1 arasındaki sürümler oturumu
oluşturur ancak ilk çıkarımda başarısız olur (`LayerNormalization`: `E_INVALIDARG`); 1.14.0, 1.14.1, 1.15.0 ve Windows 11 ile gelen 1.15.6
çalışır. Windows 10, DirectML 1.0/1.1 ile; Windows 11 21H2 ise 1.4 ile gelir. Donanım sekmesi, kullanılacak DLL dosyasının sürümünü okur
ve 1.14.0 altındaki sürümlerde `directml-outdated` gösterir: GPU'lar listelenir ancak seçilemez ve model CPU üzerinde çalışır.

**Windows 10: çalışma zamanında kurulan yeniden dağıtılabilir paket** ([kullanıcı kılavuzu](../user-guide/models-and-embeddings#directml-on-windows-10)):

1. *İndir* (`POST /api/v1/admin/embedding-hardware/directml/download`, denetim kaydı: `embedding-hardware.directml-downloaded`):
   `Microsoft.AI.DirectML` 1.15.4 paketi (ONNX Runtime 1.24.4 derlenirken kullanılan sürüm, yaklaşık 193 MB) NuGet akışından gelir
   (`ContextIndex:Embeddings:DirectMlFeed`, varsayılan olarak nuget.org; dahili bir yansı veya `off`). SHA-512 değeri akışın katalog kaydından
   okunur (nuget.org üzerinde ayrıca sabitlenmiş özet değeriyle eşleşmelidir), indirilen verinin yazılırken özeti hesaplanır ve eşleşmezse silinir.
   Lisans paketten okunur ve SHA-256 değeriyle birlikte döndürülür; paket `<data>/native/directml/download` konumunda bekler.
2. *Kur* (`POST …/directml/install`, `licenseAccepted` ve gösterilen `licenseSha256` değeriyle; denetim kaydı:
   `embedding-hardware.directml-installed`): paketin özeti yeniden hesaplanır, yalnızca `bin/<arch>-win/DirectML.dll` ve lisans,
   bir `install.json` dosyasıyla birlikte `<data>/native/directml/1.15.4` konumuna çıkarılır ve DLL tam yoluyla yüklenir. İşlemde daha önce
   başka bir DirectML yüklenmemişse GPU embedding'leri yeniden başlatma olmadan çalışır.
3. *Kaldır* (`DELETE …/directml`, denetim kaydı: `embedding-hardware.directml-removed`): paketi ve bekleyen indirmeyi siler; yüklenmiş bir kopya
   bir sonraki başlatmada silinir.

Veri dizini dışında hiçbir şey değişmez, paket kataloğa göre doğrulanır, lisans doğrulanmış paketteki lisanstır ve özet değeriyle kabul
edilir; her GPU hatasında yine CPU'ya geri dönülür.

Tek bir dizüstü bilgisayarda ölçülmüştür (Ryzen AI 9 HX 370, RTX 5080 Laptop GPU, Radeon 890M; başka programlar da çalışıyordu):

| | CPU derlemesi (1.32.0) | DirectML derlemesi (1.24.4) |
|---|---|---|
| `onnxruntime.dll` (win-x64) | 20,6 MB | 17,3 MB (Windows 11 üzerinde ek indirme gerekmez) |
| CPU üzerinde int8 model | 50–55 parça/sn | 46–50 parça/sn |
| CPU üzerinde fp16 model | 25–32 parça/sn | 25–26 parça/sn |
| RTX 5080 üzerinde int8 model | – | 146–160 parça/sn (uyarıyla seçilebilir) |
| RTX 5080 üzerinde fp16 model | – | 320–470 parça/sn |
| Radeon 890M üzerinde int8 model | – | 12–13 parça/sn (uyarıyla seçilebilir) |
| Radeon 890M üzerinde fp16 model | – | GPU sıfırlanır (`887A0006`); **devre dışı**: yarı hassasiyetli modeller hiçbir zaman DirectML üzerinden kullanılan tümleşik bir GPU'ya atanmaz |

Geriye kalan maliyetler: ONNX Runtime 1.24.4, DirectML destekleyen son sürümdür; bu nedenle diğer platformlar ilerlerken Windows bu sürümde
kalır (CI, Windows testlerini DirectML derlemesinde çalıştırır ve orada yalnızca CPU derlemesini derler); ayrıca CoreML test edilmemiştir (tek bir
cihaz olarak sunulur, hiçbir zaman otomatik seçilmez, arayüzde ve API'de `coreml-unverified` olarak işaretlenir, herhangi bir hatada CPU'ya geri dönülür).

**DirectML derlemesini yerel olarak kontrol etme** (varsayılan derlemenin bu olduğu Windows'ta):

```bash
dotnet build ContextIndex.sln -c Release                                          # the DirectML build on Windows; 0 warnings expected
export CONTEXTINDEX_TEST_MODEL_DIR="$LOCALAPPDATA/ContextIndex/models/multilingual-e5-small"
export CONTEXTINDEX_TEST_FP16_MODEL_DIR="$LOCALAPPDATA/ContextIndex/models/multilingual-e5-small-fp16"
dotnet test --project tests/ContextIndex.IntegrationTests -c Release --no-build      # GPU equivalence and fallback tests run on a real GPU
CONTEXTINDEX_TEST_DIRECTML_REDIST=1 dotnet test --project tests/ContextIndex.IntegrationTests -c Release --no-build \
  -- --filter-class "*DirectMlRedistributableHardwareTests"                         # alone: the redistributable from the NuGet cache
CONTEXTINDEX_DIRECTML=auto scripts/release/build-artifact.sh dev win-x64 dist     # the archive as released (checks onnxruntime.dll)
dotnet build ContextIndex.sln -c Release -p:ContextIndexDirectML=false       # the CPU-only build (what Linux and macOS get), 0 warnings
```

İncelenen alternatifler: WebGPU eklenti yürütme sağlayıcısı (önizleme; ölçüm yapılan makinede fp16 model için oturum oluştururken işlemi
sonlandırdı; önizlemeden çıktığında yeniden test edilmeye değer, Linux'ta da CUDA olmadan GPU kullanımı sağlayabilir), CUDA/TensorRT
(birkaç yüz MB ve kullanıcının CUDA/cuDNN kurması gerekir) ve Windows ML (Windows 11 24H2 ve Windows App SDK gerektirir).

### İşlem hattının güvenliği {#security-of-the-pipeline}

- **Çatallanmış depolardan gelen çekme istekleri hiçbir zaman yayımlama aşamasına ulaşmaz.** `release.yml` dosyasında `pull_request`
  tetikleyicisi yoktur; `ci.yml`, çekme isteklerini salt okunur bir token ile ve gizli bilgiler olmadan çalıştırır.
  `scripts/ci/check-workflows.py` (CI) bunu zorunlu kılar ve aşağıdaki tek istisna dışında sabitlenmemiş eylemleri, eksik üst düzey
  `permissions` tanımlarını, `release.yml` içindeki korumalı işlerin dışındaki yazma izinlerini, kendi barındırdığınız çalıştırıcıları
  ve `pull_request_target` / `workflow_run` tetikleyicilerini reddeder.
- **Katkıda bulunan sözleşmesi denetimi, `pull_request_target` kullanan tek iş akışıdır.** `cla.yml`, çatallanmış depolardan gelen çekme
  isteklerine yorum yazmak ve bir durum ayarlamak için buna ihtiyaç duyar; salt okunur `pull_request` token'ı bunları yapamaz.
  `pull_request_target`, temel deponun token'ı ile çalıştığından `scripts/ci/check-workflows.py` buna yalnızca `cla.yml` çekme isteğinin
  kodunu çalıştıramadığı sürece izin verir: yalnızca `issue_comment` ve `pull_request_target` tetikleyicileri (asla `workflow_run`
  değil); `ubuntu-latest` üzerinde tam olarak tek adımlı bir iş, bir commit SHA değerine sabitlenmiş `contributor-assistant/github-action`;
  `actions/checkout` yok, `run:` adımları yok, çekme isteğinin head commit'ine başvuru yok (`github.event.pull_request.head`, `head_ref`,
  `merge_commit_sha`); `contents: write` yok (imzalar `PERSONAL_ACCESS_TOKEN` ile özel imza deposuna gider). `pull_request_target`
  kullanan diğer tüm iş akışları denetimden geçemez.
  `scripts/ci/test-check-workflows.py` (CI), gerçek `cla.yml` dosyasının denetimden geçtiğini ve yasaklanan her değişikliğin başarısız olduğunu kanıtlar.
- **Kimlik bilgilerinin kapsamı iş başına belirlenir**: üst düzey token `contents: read` iznine sahiptir; yalnızca korumalı ortamlardaki
  ön sürüm ve sürüm işleri yazma izni alır. Test aşamasındaki bir iş, *Test · SHA256SUMS.txt and its keyless signature*, yalnızca `id-token: write`
  izni alır: anahtarsız imza için yalnızca OIDC token'ı gerekir ve test aşamasında imzalama, deneme çalışmasının da imzalayıp doğrulayabilmesini
  sağlar. Bu iş `test` ortamında çalışır (dağıtım kuralları yalnızca `main`, `release/*` ve `v*` değerlerine izin verir), saklanan gizli bilgileri
  kullanmaz ve hiçbir şey yayımlamaz; çalışmanın kimliği belgelenen kimlikle eşleşmeyecekse imzalamayı reddeder. `scripts/ci/check-workflows.py`,
  korumalı ortamlar dışında `id-token: write` iznine yalnızca böyle bir iş için izin verir (başka yazma izni yok, ortam `test`, gizli bilgi yok,
  `cosign sign-blob` ve `cosign verify-blob`) ve `scripts/ci/test-check-workflows.py`, bu kapsamı genişleten her değişikliğin başarısız olduğunu
  kanıtlar. Release işlem hattı saklanan gizli bilgileri kullanmaz: GHCR, tasdikler ve cosign, `GITHUB_TOKEN` ile iş akışının
  OIDC kimliğini kullanır (tek gizli bilgi olan `PERSONAL_ACCESS_TOKEN`, katkıda bulunan sözleşmesi denetimine aittir).
- **Günlüklerde gizli bilgi yoktur**, betik enjeksiyonu yoktur (girdiler betiklere doğrulanmış ortam değişkenleri olarak ulaşır), depo
  kopyalama işlemleri kimlik bilgilerini kalıcı olarak saklamaz, üçüncü taraf eylemleri tam commit SHA değerlerine sabitlenir ve sürüm yorum olarak belirtilir.
- **Test edilen içerik dağıtılır**: yayımlanan dosyalar, aynı çalışmada daha önce derlenip test edilen dosyalardır; görüntü, test aşamasının
  derleme önbelleğinden gönderilir ve tasdiki oluşturulup imzalanmadan önce yeniden denetlenir.
- **Tedarik zinciri**: temel görüntüler ve `compose.release.postgres.yaml` dosyasındaki PostgreSQL görüntüsü özet değerleriyle sabitlenir;
  `scripts/ci/check-vulnerable-packages.sh`, High veya Critical düzeyindeki NuGet güvenlik duyurularında CI'ı başarısız kılar; PDFsharp-MigraDoc,
  MIT lisanslı 6.2.x serisinde kalır (6.5 ve sonrası AGPL lisanslıdır) ve Dependabot daha yeni sürümleri yok sayar.

| İş akışı | Tetikleyici | Amaç |
|---|---|---|
| `ci.yml` | `main` / `feature/**` dallarına gönderim, çekme istekleri, elle, `workflow_call` | Dört platformda derleme ve tüm test paketleri, Docker görüntüsü ve Compose, iş akışı politikaları, güvenlik açığı bulunan paketler, sürüm betiklerinin kendi kendini testi, SDK paketleme, CLI araç paketleri (paketleme, kontrol, paketlerden kurulum ve çalıştırma; *Dependencies, release scripts, plugin SDK package* işinde). Ayrıca test aşamasının CI geçiş kontrolü. |
| `codeql.yml` | `main` dalına gönderim ve çekme istekleri, haftalık | CodeQL C#; sonuçlar yalnızca `CODE_SCANNING_ENABLED` değeri `true` olduğunda kod taramasına gider, aksi takdirde `codeql-csharp-sarif` çıktısı olarak saklanır. |
| `release.yml` | *Run workflow*, bir ön sürüm etiketinin gönderilmesi | Release işlem hattı. |
| `cla.yml` | çekme istekleri, yorumlar | [CCA denetimi](#the-cca-check). |
| `rerun-capacity.yml` | 15 dakikada bir (`main` üzerinde), elle | GitHub'ın, hiçbir barındırılan çalıştırıcı devralmadığı için iptal ettiği CI ve sürüm işlerini yeniden çalıştırır (*The job was not acquired by Runner…*): yalnızca bu deponun gönderim, etiket ve elle başlatılan çalıştırmaları, yalnızca başarısız her iş böyle bir iptal olduğunda, çalıştırma başına en fazla üç kez; yalnızca `actions: write` iznine sahiptir ve hiçbir gizli bilgi kullanmaz. |
| Dependabot | haftalık | NuGet, GitHub Actions, Dockerfile ve Compose özet değerleri (yalnızca çekme istekleri). |

Her gece veya başka bir zamanlamayla çalışan derleme iş akışı yoktur ve planlanmamaktadır.

## Deponun tek seferlik kurulumu {#one-time-setup}

Depo sahibi içindir; GitHub web arayüzünde yapılır (*Settings* için yönetici rolü gerekir). 7. adıma kadar Release işlem hattının
her çalışması deneme çalışması olarak kalır.

1. **Dal kural kümesi** `all-branches-pull-requests-only` (*Settings → Rules → Rulesets → New branch ruleset*), *Active*, boş muafiyet (bypass) listesi, hedefler *Include all branches* ve *Exclude by pattern* `dependabot/**`, `docs-screenshots` (her yeniden üretimde değiştirilen ekran görüntüsü oluşturucusu görselleri) ve `maintainer/**` (bakım sorumlularının çalışma dalları; bunlar da `main` dalına yalnızca tüm zorunlu denetimleri içeren bir çekme isteğiyle ulaşır). Kurallar: *Restrict deletions*; *Require a pull request before merging*, *Required approvals* değeri **tek bir bakım sorumlusu varken 0** (GitHub, yazarların kendi
   çekme isteklerini onaylamasına hiçbir zaman izin vermez), ikinci bir bakım sorumlusu olduğunda **1** (ardından ayrıca *Dismiss stale approvals*, *Require approval of the most recent reviewable push*, *Require conversation resolution*); *Require status checks to pass*, *Require branches to be up to date* seçeneği ve şu denetimlerle:
   `Build & test (ubuntu-latest)`, `Build & test (windows-latest)`, `Build & test (ubuntu-24.04-arm)`,
   `Integration tests (windows-latest, part 2 of 3)`, `Integration tests (windows-latest, part 3 of 3)`,
   `Dependencies, release scripts, plugin SDK package`, `Docker image + Compose (SQLite and PostgreSQL)`, `Aspire AppHost (PostgreSQL
   profile)` ve `cca` ([CCA denetimi](#the-cca-check)); her biri GitHub Actions kaynaklı olmalıdır; *Block force pushes*.
   `Build & test (macos-latest)` denetimini zorunlu tutmayın (macOS yalnızca `main` dalına gönderimlerde, sürüm kapısında ve elle
   başlatılan çalıştırmalarda çalışır, çekme isteklerinde hiçbir zaman çalışmaz; bu yüzden zorunlu bir macOS denetimi her çekme isteğini
   engellerdi) ve `CodeQL (C#)` denetimini de zorunlu tutmayın (yalnızca `main` dalını hedefleyen çekme isteklerinde çalışır).
   Boş bir muafiyet listesi, kuralların depo sahibi dahil herkes için geçerli olduğu anlamına gelir. Tek bakım sorumlusu engellenirse
   depo sahibini *For pull requests only* seçeneğiyle ekleyin, asla *Always* seçeneğini kullanmayın.
2. `v*` için **etiket kural kümesi** `release-tags`: *Restrict updates*, *Restrict deletions*, *Block force pushes*; *Restrict creations* seçeneğini işaretlemeyin (işlem hattı etiketleri `GITHUB_TOKEN` ile oluşturur). Muafiyet: yalnızca hiç
   yayımlanmamış hatalı bir etiketi silmek için depo sahibi, *Always*.
3. **Actions ayarları**: *Workflow permissions* için **Read repository contents and packages permissions**; *Allow GitHub Actions to create and approve pull requests* işaretlenmemiş; dış katılımcıların çatallanmış depolardan gelen çekme isteği iş akışları için
   en katı onay seçeneği; yalnızca GitHub tarafından barındırılan çalıştırıcılar. Kendi barındırdığınız bir çalıştırıcı, işler arasında
   durumu korur; bu nedenle tek bir kötü amaçlı çekme isteği, daha sonraki bir sürüm işi için geride bir şey bırakabilir;
   GitHub tarafından barındırılan çalıştırıcılar her işten sonra atılır.
   GitHub, bir Actions olay ilkesi izin vermedikçe herkese açık depolarda `pull_request_target` olayını engeller: iş akışı yolu
   `.github/workflows/cla.yml` ve izin verilen olaylar `issue_comment` ile `pull_request_target` olacak şekilde
   *Allow pull_request_target for the CCA check only* depo ilkesini ekleyin (REST: `POST /repos/{owner}/{repo}/actions/policies`).
   Başka hiçbir iş akışı `pull_request_target` kullanamaz (`scripts/ci/check-workflows.py`) ve ilke olmadan CCA denetimi hiç başlamaz.
4. **Kod güvenliği**: Dependabot uyarıları ve güvenlik güncellemeleri, gönderim korumasıyla gizli bilgi taraması, kod taraması; ardından
   `CODE_SCANNING_ENABLED` depo değişkenini `true` olarak ayarlayın.
5. **Ortamlar** `test` (inceleyen yok), `prerelease` ve `release` (gerekli inceleyenler: depo sahibi, daha sonra bakım sorumluları;
   tek bakım sorumlusu varken *Prevent self-review* kapalı; yöneticiler kuralları **atlayamaz**), her biri `main` ve
   `release/*` dallarıyla ve `v*` etiketiyle sınırlı. Bunları 7. adımdan **önce** oluşturun: bir iş akışı mevcut olmayan bir ortama
   başvurduğunda GitHub bildirimde bulunmadan korumasız bir ortam oluşturur.
6. **Deneme çalışması**: *Run workflow*, `prerelease`, sonraki beta sürümü, *Dry run* işaretli; test aşaması yeşil olmalıdır.
7. **Yayımlamayı etkinleştirin**: `RELEASE_PUBLISHING_ENABLED` depo değişkenini `true` olarak ayarlayın.
8. **İlk beta** ([Beta yayımlama](#publishing-a-beta)): `v0.9.0-beta.1`.
9. İlk betadan sonra **GHCR**: `ghcr.io/<owner>/contextindex` paketini herkese açık hâle getirin, depoya bağlayın ve
   *Manage Actions access* altında depoya *Write* izni verin.
10. İsteğe bağlı: **Immutable releases** (değiştirilemez sürümler; *Settings → General → Releases*, sunulduğu yerlerde).
11. **CCA denetimi**: `cla.yml` için `PERSONAL_ACCESS_TOKEN` gizli bilgisi ([yukarıda](#the-cca-check)).

## Güvenlik açıklarını bildirme {#reporting-vulnerabilities}

Herkese açık bir sorun kaydı açmak yerine güvenlik açıklarını bakım sorumlularına özel olarak bildirin (deponun güvenlik politikasına bakın).

## İlgili sayfalar {#related-pages}

- [Testler](./testing.md)
- [Veritabanı geçişleri](./database-migrations.md)
- [Yükseltme](../installation/upgrading.md)
- [Güncellemeler](../administration/updates.mdx)

---
title: "Analizciler ve diller"
description: "Hangi analizcinin hangi dosyayı işlediği, her dilin analiz derinliği, varlık anahtarları ve içe aktarmalar, derleme bildirimleri ve alt projeler, parçalar, gizli bilgi dosyaları ve yeniden analiz."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Dizinlenen her dosya; parçalar (kesin satır aralıklarına sahip erişim birimleri), bölümler ve dile bağlı olarak varlıklar
(sınıflar, fonksiyonlar, tablolar, ...) ve ilişkiler (içe aktarmalar, kalıtım, çağrılar, ...) içeren bir belgeye dönüştürülür. Bir dosyayı hangi analizcinin işleyeceği,
dosyanın adına ve uzantısına bağlıdır; belge türü (arama, MCP ve API'deki `kind` filtresi) aşağıdaki dil kimliğidir.

## Derinlik {#depth}

| Derinlik | Anlamı |
|---|---|
| **Anlamsal** | Derleyici düzeyinde analiz: çözümlenmiş türler, üyeler, çağrılar, uç noktalar, EF Core eşlemeleri (Roslyn ile C#), DDL, tetikleyiciler ve prosedürler (SQL), Dart/Flutter ayrıştırıcısı. Olgular *doğrulanmıştır*. |
| **Sözdizimsel (Tree-sitter)** | Tree-sitter analizcisi (`tree-sitter`: TypeScript/TSX, JavaScript, Vue ve Svelte betikleri, Python, Java, Go, Rust, PHP, Ruby, C, C++, Scala, kabuk, Haskell, Julia): sözdizimi ağacı kesin bildirim aralıkları (dekoratörler, ek açıklamalar, çok satırlı başlıklar ve tür parametreleri, iç içe türler) sağlar; yorumlardan, dizelerden veya yerel kapsamlardan bildirim çıkarmaz ve bildirimler arasında `calls`/`uses` ilişkileri oluşturur — hem dosya içinde hem de çağrı grafı analizcisi (`tree-sitter-calls`) aracılığıyla bir kaynak klasörün dosyaları arasında. Anahtarlar, bölümler ve parçalar, gerektiğinde dosya bazında başvurulan yapısal analizciyle aynıdır ([Tree-sitter](#tree-sitter)). Olgular yapısal analizcideki gibidir. |
| **Yapısal** | Genel kod analizcisi (`code`): sözcüksel çözümleyici yorumları ve dizeleri maskeler; dile özgü bildirim kalıpları türleri, fonksiyonları, metotları ve kurucuları satır aralıklarıyla (süslü parantezler, girinti veya `end` anahtar kelimeleri) bulur; içe aktarmalar graf kenarlarına dönüşür ve parçalar bildirimleri izler. Türleri veya çağrıları çözümlemez; aşırı yüklemeler tek bir anahtarı paylaşır. Olgular kod klasörlerinde *doğrulanmış* (kaynaktan okunurlar), dokümantasyon klasörlerinde *belgelenmiş* olarak değerlendirilir. |
| **Yapılandırma** | Yapılandırma analizcisi (`config`): anahtar yollarını dikkate alan parçalar (`services > web > environment`) ve üst düzey ile ikinci düzey anahtarlar için bölümler; varlık yoktur. |
| **Metin** | Yalnızca paragraf ve başlık parçaları. |

## Diller {#languages}

| Dil (tür) | Dosyalar | Derinlik | Semboller | İçe aktarımlar → graf |
|---|---|---|---|---|
| C# (`csharp`) | `.cs` | Anlamsal (Roslyn) | türler, üyeler, çağrılar, uç noktalar, EF Core | — (anlamsal başvurular) |
| SQL (`sql`) | `.sql` | Anlamsal | tablolar, sütunlar, anahtarlar, dizinler, görünümler, tetikleyiciler, prosedürler, fonksiyonlar | okuma/yazma |
| Dart / Flutter (`dart`) | `.dart` | Anlamsal (Dart ayrıştırıcısı) | kitaplıklar, sınıflar, widget'lar, mixin'ler, üyeler, REST istemcileri | `import`/`export`/`part` |
| TypeScript (`typescript`) | `.ts` `.tsx` `.mts` `.cts` | Sözdizimsel (Tree-sitter) | sınıflar, arayüzler, enum'lar, tür takma adları, ad alanları, fonksiyonlar, ok fonksiyonları, metotlar, kurucular; çağrılar | `import`, `export … from`, `require()`, `import()` |
| JavaScript (`javascript`) | `.js` `.jsx` `.mjs` `.cjs` | Sözdizimsel (Tree-sitter) | TypeScript ile aynı, ayrıca CommonJS fonksiyonları (`exports.parse = function …`, `app.listen = function …`) | TypeScript ile aynı |
| Vue (`vue`), Svelte (`svelte`) | `.vue` `.svelte` | Sözdizimsel (Tree-sitter) | bileşenin satır numaralarıyla TypeScript (`lang="ts"`) veya JavaScript olarak ayrıştırılan `<script>` blokları; bölüm olarak şablon, betik ve stil blokları, metin olarak şablon; çağrılar | TypeScript ile aynı |
| Python (`python`) | `.py` `.pyi` `.pyw` | Sözdizimsel (Tree-sitter) | sınıflar, fonksiyonlar, metotlar, `__init__`; çağrılar | `import`, `from … import` (göreli içe aktarmalar çözümlenir; standart kitaplık haricidir) |
| Java (`java`) | `.java` | Sözdizimsel (Tree-sitter) | sınıflar, arayüzler, enum'lar, kayıtlar, ek açıklamalar, metotlar, kurucular; çağrılar | `import` (türler; `java.*` haricidir) |
| Kotlin (`kotlin`) | `.kt` `.kts` | Yapısal | sınıflar, veri/mühürlü/enum sınıfları, arayüzler, nesneler, eşlikçi nesne üyeleri, fonksiyonlar, genişletme fonksiyonları (iç içe tür parametreleri ve alıcı türleriyle de), tür takma adları | `import` |
| Scala (`scala`) | `.scala` `.sc` | Sözdizimsel (Tree-sitter) | sınıflar, case sınıfları, trait'ler, nesneler (eşlik ettikleri sınıfın anahtarını paylaşırlar), enum'lar, `def`, tür takma adları; çağrılar (parametresiz metotların çağrıları da dahil) | `import` (`{A, B => C}` ve joker karakterler dahil) |
| Groovy / Gradle (`groovy`) | `.groovy` `.gradle`, `Jenkinsfile` | Yapısal | sınıflar, trait'ler, metotlar; bölüm olarak üst düzey DSL blokları (`dependencies { }`) | `import` |
| Go (`go`) | `.go` | Sözdizimsel (Tree-sitter) | yapılar, arayüzler, tür tanımları (`type ( … )` gruplarındakiler de dahil), fonksiyonlar, metotlar (alıcıya göre); çağrılar | `import` (standart kitaplık haricidir) |
| Rust (`rust`) | `.rs` | Sözdizimsel (Tree-sitter) | yapılar, enum'lar, birleşimler, trait'ler (üst trait'ler), `impl` üyeleri (birkaç başlık satırına yayılanlar da dahil), fonksiyonlar, tür takma adları, `mod { }`, `macro_rules!`; çağrılar | `use` ağaçları (`crate::`, `self::`, `super::`), `mod x;`; `std` ve crate'ler haricidir |
| PHP (`php`) | `.php` | Sözdizimsel (Tree-sitter) | sınıflar, arayüzler, trait'ler, enum'lar, fonksiyonlar, metotlar (ait oldukları türle aynı satırda olanlar da dahil); çağrılar | `use` (türler), `require`/`include` |
| Ruby (`ruby`) | `.rb` `.rake` `.gemspec`, `Gemfile`, `Rakefile`, … | Sözdizimsel (Tree-sitter) | modüller, sınıflar, metotlar (`self.`, ayarlayıcılar, sonsuz metotlar, `private def` dahil); çağrılar | `require`, `require_relative` |
| Swift (`swift`) | `.swift` | Yapısal | sınıflar, yapılar, enum'lar, protokoller, aktörler, genişletmeler (üyeler türe aittir), fonksiyonlar, başlatıcılar, tür takma adları | `import` (harici) |
| C (`c`), C++ (`cpp`) | `.c` `.h`, `.cpp` `.cc` `.cxx` `.hpp` `.hh` `.hxx` | Sözdizimsel (Tree-sitter; C++ bildirimleri içeren C başlık dosyaları C++ dilbilgisini kullanır) | ad alanları, sınıflar, yapılar, birleşimler, enum'lar, `typedef`, şablonlar, fonksiyonlar, üyeler, dönüştürme işleçleri, sınıf dışı tanımlar (`Foo::bar`); çağrılar | `#include "…"` (yerel), `<…>` harici |
| C# betikleri (`csharp-script`) | `.csx` | Yapısal | sınıflar, kayıtlar, metotlar, üst düzey fonksiyonlar | `#load`, `#r "nuget: …"` |
| Kabuk (`shell`) | `.sh` `.bash` `.zsh` `.ksh`, shebang içeren uzantısız betikler | Sözdizimsel (Tree-sitter; uzantısız betikler yapısaldır) | fonksiyonlar; kaynak olarak yüklenen betiklerin fonksiyonları da dahil olmak üzere çağrılar | `source`, `.` |
| Haskell (`haskell`) | `.hs` | Sözdizimsel (Tree-sitter) | veri türleri, newtype'lar, tür eş adları, tür sınıfları, örnek metotları (türe göre), imzaları ve tüm denklemleriyle fonksiyonlar; çağrılar | `import` (listeler, nitelikli takma adlar) |
| Julia (`julia`) | `.jl` | Sözdizimsel (Tree-sitter) | modüller, yapılar, soyut türler, fonksiyonlar ve makrolar (`f(x) = …` dahil); çağrılar | `using`, `import`, `include` |
| PowerShell (`powershell`) | `.ps1` `.psm1` `.psd1` | Yapısal | fonksiyonlar, sınıflar, metotlar, kurucular, enum'lar | nokta ile kaynak yükleme, `Import-Module`, `using module` |
| Lua (`lua`) | `.lua` | Yapısal | fonksiyonlar, tablo fonksiyonları (`M.new`, `M:save`) | `require` |
| Perl (`perl`) | `.pl` `.pm` | Yapısal | paketler, alt yordamlar | `use`, `require` |
| GraphQL (`graphql`) | `.graphql` `.gql` | Yapısal | türler, arayüzler, enum'lar, girdi türleri, birleşimler, skalerler | — |
| Terraform / HCL (`terraform`) | `.tf` `.hcl` | Yapısal | bölüm olarak `resource`, `data`, `module`, `variable`, `output`, … blokları | — |
| Dockerfile (`dockerfile`) | `Dockerfile`, `Dockerfile.*`, `Containerfile`, `*.dockerfile` | Yapısal | bölüm olarak derleme aşamaları (`FROM … AS …`) | temel görüntüler (harici) |
| Makefile (`makefile`) | `Makefile`, `GNUmakefile`, `*.mk` | Yapısal | hedefler | `include` |
| CMake (`cmake`) | `CMakeLists.txt`, `*.cmake` | Yapısal | `function`, `macro` | `include()` |
| Windows toplu iş (`batch`) | `.bat` `.cmd` | Metin | bölüm olarak etiketler | — |
| YAML (`yaml`), JSON (`json`), TOML (`toml`), INI/properties (`ini`) | `.yml` `.yaml`, `.json` `.jsonc`, `.toml`, `.ini` `.cfg` `.conf` `.properties` `.editorconfig` | Yapılandırma | — | — |
| .env şablonları (`dotenv`) | `.env.example`, `.env.sample`, `.env.template`, `.env.dist` | Yapılandırma | — | — |
| Derleme bildirimleri (`msbuild`, `solution`, `gomod`, `maven`) | `.csproj` `.fsproj` `.vbproj` `.props` `.targets`, `.sln` `.slnx`, `go.mod` `go.work`, `pom.xml` | Yapılandırma + derleme bildirimleri | alt projeler (aşağıya bakın) | proje ve paket bağımlılıkları |
| Markdown (`markdown`), metin (`text`), HTML (`html`), SVG (`svg`), Mermaid (`mermaid`) | bkz. [Mimari](./architecture.md#the-indexing-pipeline) | dokümantasyon analizcileri | bölümler, belgelenmiş tablolar ve ilişkiler, diyagramlar, bağlantılar | bağlantılar |

Algılama sırası: bilinen dosya adı (`Dockerfile`, `Makefile`, `CMakeLists.txt`, `Gemfile`, ...), ardından uzantı, ardından —
`scripts/`, `script/` ve Git kancası klasörlerindeki uzantısız dosyalar için — shebang (`#!/usr/bin/env python3`).

Eklentiler başka diller için analizciler ekleyebilir; Protocol Buffers (`.proto`) örnek
eklentidir (`samples/ContextIndex.Samples.ProtoAnalyzer`, [Eklentiler](../administration/plugins.mdx)) ve yerleşik bir analizci tarafından analiz edilmez. Yerleşik genel analizciden (50) daha yüksek önceliğe sahip bir
eklenti analizcisi, dosyanın başlığını, bölümlerini ve parçalarını sağlar; uygulanabilir tüm
analizcilerin varlıkları ve ilişkileri birleştirilir.

## Anahtarlar ve graf {#keys-and-the-graph}

- Modül tabanlı bir dosyanın (TypeScript, JavaScript, Python, Go, Rust, Ruby, Lua, kabuk, ...) bir `library:{module id}` varlığı vardır; modül
  kimliği, noktalı biçimdeki yoldur (`src/orders/service.ts` → `src.orders.service`). Dizin dosyaları bulundukları klasörü temsil eder (`index.ts`,
  `__init__.py`, `mod.rs`, Lua için `init.lua`), Go dosyaları bulundukları klasörün (paketin) modülünü paylaşır, Rust yolları `src/` altında,
  Perl ve Ruby yolları `lib/` altında başlar.
- Sembollerin anahtarları dosyanın modül kimliğiyle (`type:src.orders.service.invoicecalculator`,
  `method:src.orders.service.invoicecalculator.totalof`), Java, Kotlin, Scala, Groovy,
  PHP ve Perl için paket veya ad alanı deyimiyle (`type:com.acme.orders.orderservice`) ya da C/C++, Ruby, Swift ve GraphQL için genel kapsamda
  (ad alanlarından `type:shop.model.order`) oluşturulur.
- `imports` ilişkileri, dosyanın kitaplığından (veya belgesinden) içe aktarılan modüle gider. Göreli içe aktarmalar tam olarak
  içe aktarılan dosyaya çözümlenir; mutlak modül adları (`app.models`, `github.com/acme/shop/internal/db`), bağlayıcı tarafından ad
  son ekine göre (`resolution: name`) çözümlenir; standart kitaplıklar ve üçüncü taraf paketler `package:{ecosystem}/{name}` anahtarlarına (`npm`,
  `node`, `python`, `go`, `rust`, `swift`, `c`, `jvm`, `docker`, `nuget`) işaret eder ve çözümlenmemiş değil, *harici* olarak sayılır.
- `inherits` / `implements` ilişkileri, bir türden temel türlerine ada göre gider ve bağlayıcı tarafından çözümlenir.
- Tree-sitter dillerindeki `calls` (fonksiyonlara, metotlara ve kuruculara) ve `uses` (örneği oluşturulan türler) ilişkileri,
  çağrıyı yapan bildirimden (veya dosya düzeyindeki kod için dosyanın kitaplığından) hedefin tam anahtarına gider; bunlar C# analizcisinin
  yazdığı ilişki türleriyle aynıdır, dolayısıyla etki analizi ve `trace_dependencies` bu ilişkileri izler. Yalnızca hedef mevcut olduğunda yazılırlar; bu nedenle hiçbir zaman
  çözümlenmemiş olarak görünmezler ([Tree-sitter](#tree-sitter)).

Dosya grafı (`/graph/files`, MCP `get_file_dependencies`), bu içe aktarmaları dosya düzeyindeki bağımlılıklar olarak gösterir.

## Derleme bildirimleri ve proje yapısı {#build-manifests-and-project-structure}

Derleme bildirimi analizcisi (`manifests`, bir derlem analizcisi: kaynak klasörün tüm bildirimlerini aynı anda görür), çözümleri,
proje dosyalarını ve paket bildirimlerini **alt projelere** ve bunların bağımlılıklarına dönüştürür. Deterministiktir: hiçbir derleme aracı, paket yöneticisi
veya Gradle çalıştırılmaz, hiçbir şey indirilmez, koşullar değerlendirilmez (koşulsuz bir değer önceliklidir) ve yalnızca basit `$(Property)` /
`${property}` başvurularının yerine değerleri konur. Hatalı biçimlendirilmiş dosyalardan, hâlâ tanınabilen bilgiler ve bir uyarı elde edilir.

| Ekosistem | Dosyalar | Çıkarılan bilgiler |
|---|---|---|
| .NET | `.sln` (metin), `.slnx` (XML), `.csproj` `.fsproj` `.vbproj`, `Directory.Build.props`, `Directory.Packages.props` | çözüm → çözüm klasörleriyle birlikte projeler; proje başına: SDK (Web, Worker, Razor, Aspire, ...), çıktı türü, hedef çerçeve(ler), derleme adı, kök ad alanı, `IsPackable`, test projesi (`IsTestProject`, test SDK'sı/çerçevesi paketleri, `*.Tests` adları), dil; `ProjectReference` (kesin, yola göre); öğeden, `VersionOverride` değerinden veya en yakın `Directory.Packages.props` dosyasından (merkezi paket yönetimi) alınan sürümlerle `PackageReference`; projenin üst klasörlerindeki `Directory.Build.props` dosyalarından devralınan özellikler ve koşulsuz paket başvuruları |
| npm / pnpm / yarn | `package.json`, `pnpm-workspace.yaml` | ad, sürüm, `workspaces` (glob kalıpları, `!` hariç tutmaları) veya pnpm `packages` listesi; çalışma alanı paketleri arasındaki bağımlılıklar (`workspace:` protokolü, `file:`/`link:` yolları veya bir üyenin adına olan bağımlılık); sürüm ve kapsam (dev, peer, optional) bilgileriyle paket olarak diğer bağımlılıklar; `bin` (konsol), web çerçeveleri (Next.js, Express, Nest, ...), Electron (masaüstü) üzerinden belirlenen tür |
| Dart / Flutter | `pubspec.yaml`, `melos.yaml` | ad, sürüm, açıklama, pub `workspace:` üyeleri, Melos `packages` glob kalıpları, `path:` bağımlılıkları, barındırılan/git bağımlılıkları; Flutter uygulamaları (`flutter` SDK'sı ve `publish_to: none`) |
| Go | `go.mod`, `go.work` | modül yolu, Go sürümü, `require` (`// indirect` dahil), yerel `replace` hedefleri, `go.work` içindeki `use` klasörleri |
| Rust | `Cargo.toml` | paket, edisyon, çalışma alanı `members`/`exclude` glob kalıpları, `path` ve `workspace = true` bağımlılıkları (yeniden adlandırılmış `package =` bağımlılıkları da dahil), `[dependencies.x]` tabloları, hedefe özgü bağımlılıklar, geliştirme ve derleme bağımlılıkları |
| Java / Kotlin | `pom.xml`; `settings.gradle(.kts)`, `build.gradle(.kts)` | Maven: koordinatlar, paketleme, `<modules>`, kapsam bilgisiyle doğrudan bağımlılıklar, `${…}` özellikleri; Gradle (düzenli ifadeler, olanaklar ölçüsünde): `rootProject.name`, `include` (`projectDir` geçersiz kılmaları dahil), `project(':x')` ve tür güvenli `projects.x` bağımlılıkları, `group:artifact:version` bağımlılıkları, eklentiler (application, Android, Spring Boot) |
| Python | `pyproject.toml` | PEP 621 `[project]` (ad, sürüm, bağımlılıklar, isteğe bağlı bağımlılıklar, betikler), `[dependency-groups]`, Poetry (`[tool.poetry]` bağımlılıkları ve grupları, `path` bağımlılıkları), uv çalışma alanları (`[tool.uv.workspace]`, `[tool.uv.sources]`); adlar PEP 503'e göre normalleştirilerek karşılaştırılır |

**Graf modeli.** Her alt proje, çözüm ve çalışma alanı, mevcut `module` türünde bir varlıktır (yeni bir tür yoktur). Anahtarlar:
projeler ve paketler için `module:{name}` (uzantısız proje dosyası adı, npm/pub/crate/Python adı, Go modül yolu,
Maven artifactId değeri, Gradle yolunun son bölümü); kendi paket adı olmayan çözümler ve çalışma alanları için anahtarlar yola göre oluşturulur:
`module:{source}/{manifest path}` (örneğin `module:repo/advanced-calculator.sln`); aynı klasörde aynı ada sahip iki birimin anahtarına
klasörleri eklenir (`module:app@samples/app`). Özellikler: `ecosystem` (`dotnet`, `npm`, `dart`, `go`, `rust`, `maven`, `gradle`,
`python`), `moduleType` (`solution`, `workspace`, `project`), `projectType` (`web`, `worker`, `console`, `desktop`, `app`, `apphost`,
`test`, `library`, `solution`, `workspace`), `directory` ve `source` (klasörün altında dizinlenen her dosya alt projeye aittir;
en derindeki alt proje önceliklidir), `manifest`, `isTest`, `containerOnly` ve ekosisteme göre `frameworks`, `sdk`, `outputType`, `assemblyName`,
`rootNamespace`, `isPackable`, `language`, `version`, `groupId`, `packaging`. İlişkiler, tümü kod klasörlerinde *doğrulanmıştır*:

| İlişki | Kaynak → hedef | Özellikler |
|---|---|---|
| `contains` | çözüm/çalışma alanı → alt proje | `folder` (çözüm klasörü) |
| `depends_on` | alt proje → alt proje | `via` (`ProjectReference`, `workspace`, `path`, `replace`, `project()`, `name`), `scope`, `version` |
| `references` | alt proje → `package:{nuget, npm, pub, go, rust, maven, python}/{name}` (harici, hiçbir zaman çözümlenmemiş olmaz) | `version`, `versionSource` (`central`, `project`), `scope` |

`depends_on` bir bağımlılık türüdür; dolayısıyla `trace_dependencies`, `analyze_impact` ve mimari haritası bu ilişkiyi izler; alt projeler
mimari haritasında `module` bileşenleri olarak görünür. MCP `get_project_structure`, sohbetin yapı aracı ve
proje sayfasının *Yapı* bölümü bu olguları okur ([MCP araçları](../mcp/tools.md), [Yapay zekâ sohbeti](../user-guide/ai-chat.mdx)).

**Yalnızca yapı çıkarılır.** Adlar, sürümler, yollar ve üye listeleri okunur; başka hiçbir bildirim değeri (API anahtarları
veya bağlantı dizeleri gibi özellikler, npm betikleri, `publishConfig`, depo kimlik bilgileri) varlık veya ilişki özelliğine dönüştürülmez. Paket kaynağı
kimlik bilgilerini içerebilen paket yöneticisi yapılandırmaları (`nuget.config`, `.npmrc`, `.yarnrc`, `.pypirc`, `pip.conf`, Cargo için `credentials.toml`,
Maven için `settings-security.xml` ve `.m2/`) hiçbir zaman dizinlenmez (bkz. *Gizli bilgiler*). Bildirimlerin kendileri yapılandırma
dosyaları olarak dizinlenir (anahtar yolu parçaları; XML dosyaları öğeye göre) ve diğer dosyalar gibi aranabilir; sohbet, bunlardaki gizli bilgiye benzeyen değerleri maskeler.

**Sınırlamalar.** Hariç tutulan bir klasörün altındaki monorepo üyeleri görülmez. `packages/*` içindeki çalışma alanları (npm, pnpm, Yarn, Lerna, Turborepo,
Melos) dizinlenir: varsayılan `**/packages/*.[0-9]*.[0-9]*/` hariç tutması yalnızca eski NuGet
`packages/` klasörünün paket klasörlerini (`packages/Newtonsoft.Json.13.0.1/`, `<Id>.<Version>` biçiminde adlandırılmış) gizler; `-ExcludeVersion` ile geri yüklenen bir NuGet klasörü
(`packages/Newtonsoft.Json/`) için ayrı bir hariç tutma gerekir. Tanınan kalıpların ötesindeki Gradle mantığı (sürüm katalogları, kural eklentileri, `buildSrc`),
MSBuild koşulları, `Directory.*.props` dışındaki içe aktarmalar ve yalnızca kodda görülen giriş noktaları (Rust için `src/main.rs`, Go için
`package main`) kapsanmaz; `get_project_structure`, alt proje içindeki `main` fonksiyonlarından ve `Program` sınıflarından
*çıkarımla belirlenen* giriş noktaları ekler.

## Parçalar {#chunks}

Kod parçaları bildirimleri izler (Tree-sitter dillerinde sözdizimi ağacından): her tür, üye ve üst düzey fonksiyon, doğrudan üzerindeki yorumlar ve
ek açıklamalarla birlikte bir bölüm başlatır; başlık yolu bildirimi adlandırır (`OrderService > save`); küçük komşu bölümler
hedef parça boyutuna (*Ayarlar → Hedef parça boyutu (karakter)*) kadar birleştirilir ve büyük gövdeler boş satırlardan bölünür; azami boyut hiçbir zaman aşılmaz.
Yapılandırma parçaları anahtarları izler; hedeften büyük girdiler alt anahtarlarından bölünür.

## Gizli bilgiler {#secrets}

Genellikle gizli bilgiler içeren dosyalar, uzantı ayarlarından veya klasörün kendi uzantı listesinden bağımsız olarak hiçbir zaman dizinlenmez:
`.env` ve `.env.*` (yukarıdaki şablonlar hariç), özel anahtarlar ve anahtar depoları (`.pem`, `.key`, `.p12`, `.pfx`, `.jks`,
`.keystore`, `.ppk`, ...), `id_rsa` tarzı SSH anahtarları, `.npmrc`, `.pypirc`, `.netrc`, `.pgpass`, `.git-credentials`, `.htpasswd`,
`credentials.json`, `client_secret.json`, `local.settings.json`, `nuget.config`, `.yarnrc`, `pip.conf`, `credentials.toml`,
`settings-security.xml`, Terraform durum ve değişken dosyaları (`.tfstate`, `.tfvars`),
`.ssh/`, `.gnupg/`, `.aws/`, `.azure/`, `.kube/`, `.m2/` altındaki dosyalar ve gizli bilgi dosyaları gibi adlandırılmış yapılandırma dosyaları (`secrets.json`,
`app.secrets.yaml`). `appsettings.json` veya `compose.yaml` gibi yapılandırma dosyaları dizinlenir; kimlik bilgilerini bu dosyalarda tutmayın
(ortam değişkenleri veya bir gizli bilgi deposu kullanın). Sohbet, bir modele gönderdiği metin bölümlerindeki gizli bilgiye benzeyen değerleri maskeler ([Yapay zekâ sohbeti](../user-guide/ai-chat.mdx)).

## Yükseltmeden sonra yeniden analiz {#re-analysis-after-an-upgrade}

Analizci sürümleri, her belgenin analizci parmak izinin bir parçasıdır. Yeni desteklenen dillerin dosyaları
bir sonraki çalışmada analiz edilir; özel analizcileri olan biçimlerin dosyaları (C#, SQL, Dart, Markdown, metin, HTML/SVG, Mermaid) parmak izlerini korur
ve yeniden analiz edilmez. Tree-sitter analizcisini içeren sürüm, TypeScript, JavaScript, Python, Java ve Go dosyalarını bir kez yeniden analiz eder
(analizcileri `code` yerine `tree-sitter` ve `tree-sitter-calls` olarak değişmiştir); diğer tüm dosyalar parmak izlerini korur. Tüm diller için
Tree-sitter içeren sürüm (`tree-sitter` ve `tree-sitter-calls` 1.1.0, `code` 1.1.0), yapısal kalmaya devam eden
dillerdekiler de dahil olmak üzere her kod dosyasını bir kez yeniden analiz eder; yapılandırma, dokümantasyon, C#, SQL ve Dart dosyaları parmak izlerini korur. Analizcinin
kapatılması (`CONTEXTINDEX_TREE_SITTER=0`) veya platformda yerel kitaplığın bulunmaması, bu dosyaların yine bir kez yapısal olarak yeniden analiz edilmesine yol açar. Derleme bildirimi analizcisi yalnızca bildirim dosyalarına uygulanır: yükseltmeden sonraki ilk çalışma,
`package.json`, `Cargo.toml`, `pyproject.toml`, `pubspec.yaml` ve Gradle dosyalarını bir kez daha analiz eder ve yeni bildirim dosyalarını (`.sln`,
`.csproj`, `.props`, `go.mod`, `pom.xml`) ekler; diğer tüm dosyalar parmak izlerini korur. Böyle bir yükseltmenin ayar değişikliği [Yükseltme](../installation/upgrading.md) bölümünde açıklanmıştır.

## Tree-sitter {#tree-sitter}

TypeScript/TSX, JavaScript (JSX ile), Vue ve Svelte bileşenlerinin `<script>` blokları, Python, Java, Go, Rust, PHP, Ruby, C, C++,
Scala, kabuk betikleri, Haskell ve Julia, [Tree-sitter](https://tree-sitter.github.io/) sözdizimi ağaçlarıyla analiz edilir (`tree-sitter`
analizcisi, öncelik 60, yapısal analizcinin üzerinde). Bunun için **TreeSitter.DotNet 1.3.0** (MIT) kullanılır: yerel
Tree-sitter çalışma zamanı 0.26.3 ve win-x64/arm64, linux-x64/arm64 ve osx-x64/arm64 için önceden derlenmiş dilbilgileri içeren .NET
bağlaması. Diğer .NET bağlamaları uygun değildi: kaynakları herkese açık olmayan çatallar, en son 2023'te güncellenen dile özel paketler veya
tüm dilbilgilerinin bağlandığı, platform başına 464 MB boyutunda bir yerel kitaplık. Yalnızca çalışma zamanı ve analizcinin yüklediği on beş
dilbilgisi (`typescript`, `tsx`, `javascript`, `python`, `java`, `go`, `rust`, `php`, `ruby`, `c`, `cpp`, `scala`, `bash`, `haskell`, `julia`)
dağıtılır ve yalnızca hedef platforma ait kopyalar eklenir (`Directory.Build.targets`, `scripts/release/check-cli-tool-packages.py` ile denetlenir).

*Yönetim → Eklentiler → Desteklenen diller*, her dil için makinede geçerli olan düzeyi — *Derleyici
(Roslyn/ScriptDom)*, *Dil ayrıştırıcısı* (Dart), *Sözdizimsel (Tree-sitter)*, *Yapısal*, *Yapılandırma* veya *Metin* — analizciler,
dilbilgileri, çıkarılan bilgiler (bildirimler, içe aktarmalar, çağrılar, dosyalar arası çağrılar) ve Tree-sitter çalışma zamanının etkin olup olmadığıyla birlikte gösterir.
Dilbilgisi yüklenmeyen bir Tree-sitter dili veya devre dışı bırakma ayarı kullanıldığında tüm diller, gerekçesiyle birlikte *Yapısal* olarak gösterilir
(örneğin `tree-sitter-rust: DllNotFoundException: …` veya `CONTEXTINDEX_TREE_SITTER=0`).

**Anahtarlar aynı kalır.** Sözdizimi ağacı, yapısal analizcinin bildirim modeline dönüştürülür ve aynı kodla oluşturulur; dolayısıyla
varlık anahtarları, türler, bölümler, parça kuralları ve içe aktarma ilişkileri yukarıdaki şemayı izler; arama, graf, MCP ve mevcut bağlantılar
çalışmaya devam eder. Değişenler:

- **Kesin aralıklar**: birden fazla satıra yayılan dekoratörler ve ek açıklamalar, ait oldukları bildirime dahil edilir; birden fazla satıra yayılan tür
  parametrelerine sahip bir TypeScript sınıfı (`class Hono<E extends Env = Env, S extends Schema = {}> {`) üyelerini korur (satır kalıplarında `{}` sınıfı sonlandırıyordu);
  `<-chan struct{}` döndüren bir Go metodu gövdesini korur; 0. sütunda docstring bağımsız değişkeni bulunan bir Python fonksiyonu, gerçekten bittiği yerde biter.
- **Yanlış bildirim yok**: fonksiyon gövdelerinin veya geri çağırma fonksiyonlarının içinde bildirilen fonksiyonlar, türler ve sınıflar (`describe(() => { function
  setup() {} })`) yereldir ve varlık olarak ele alınmaz; yorumlardan veya dizelerden hiçbir bildirim çıkarılmaz; başka yerlerde anahtar kelime olan adlar
  (Go dilinde `func function()`) bulunur.
- **Daha fazla bildirim**: `type ( … )` gruplarındaki Go tür tanımları, JavaScript CommonJS fonksiyonları (`exports.parse = function …`,
  `app.listen = function listen() …`, anahtarı `function:{module}.app.listen`), Rust `default` metotları ve başlığı
  birkaç satıra yayılan impl blokları, arayüzleri veya trait'leri ile aynı satırdaki PHP metotları, Ruby ayarlayıcıları (`def total=`) ve `private def`, C++ şablon
  özelleştirmeleri (şablonları gibi anahtarlanır) ve dönüştürme işleçleri, Haskell instance metotları, Julia kısa fonksiyonları (`f(x) = …`).
- **Bileşenler**: bir Vue veya Svelte bileşeninin betik blokları TypeScript (`lang="ts"`/`"tsx"`) veya JavaScript olarak ayrıştırılır; diğer
  satırlar ayrıştırıcı için boş bırakılır, böylece satır numaraları bileşenin satır numaraları olur; şablon, betik ve stil, bölüm ve parça olarak kalır
  (şablon metin olarak). Bileşenler ve modüller arasındaki içe aktarmalar (`import Row from './Row.vue'`) her iki yönde de çözümlenir.
- **Çağrı çözümlemesinin dile özgü özellikleri**: Java, Scala, Ruby ve C++ için örtük `this` (nitelendirilmemiş çağrılar önce
  kapsayan türlerin ve temel türlerin metotları olarak ele alınır); `self`, `Self::`, `$this->`, `@field`, `self::`/`static::`/`parent::`; modül ve ad alanı yolları
  (`util::run()`, `shop::model::helper()`, `Shop::Order.build`, `M.lookup`, `Base.show`); türünün dışında bildirilen bir üyenin türü
  (Go alıcıları, Rust impl blokları, C++ sınıf tanımı dışında tanımlanan üyeler); joker karakterli içe aktarmalardaki adlar (Python `from x import *`, Rust `use a::*`, Scala
  `import a._`, listesiz Haskell içe aktarmaları, Julia `using`/`include`, kabuk `source`); türü bir başlık dosyasında bildirilirken
  dosyada sınıf tanımı dışında tanımlanan bir kurucu.
- **Çağrılar**: `calls` ve `uses` ilişkileri (C# analizcisinin yazdığı biçimde). Bir dosya içinde bunları dosya analizi çözümler; bir kaynak
  klasörün dosyaları arasında ise `tree-sitter-calls` derlem analizcisi çözümler (her dosyayı görür, dolayısıyla yalnızca hedef
  mevcutsa bir ilişki yazar: çözümlenmemiş ilişki yoktur). Modülün/paketin fonksiyonlarına, içe aktarmalarla bağlanan adlara
  (`__init__.py`, `index.ts` ve `export { a as b }` üzerinden yeniden dışa aktarmalar dahil), `this`/`self` metotlarına, türü
  bildirilmiş veya oluşturulmuş parametrelerin, alanların ve değişkenlerin metotlarına (Java ve TypeScript türleri, Python ek açıklamaları ve `self.x = Repo(...)`,
  Go alıcıları, struct alanları ve bileşik değişmezler), çözümlenmiş temel türler boyunca devralınan metotlara, içe aktarılan modüllerin fonksiyonlarına
  (`render.JSON()`, `utils.slug()`) ve CommonJS nesne fonksiyonları içindeki `this.x()` çağrılarına ilişkin çözümleme yapılır. Klasör dışındaki paketlere
  (npm, PyPI, JDK, Go modülleri) yapılan çağrılar ve dinamik yönlendirme çözümlenmez. Çağrı grafı, aynı çalışmada analiz edilen dosyaların
  sözdizimini yeniden kullanır; bir değişiklikten sonra klasörde bu dillerdeki diğer dosyaları yeniden ayrıştırır (dosya başına yaklaşık 1 ms).

**Yedek yönteme geçiş.** Analizci, bir dosyayı yalnızca yerel çalışma zamanı ve dosyanın dilbilgisi makinede yüklenebildiğinde üstlenir. Bunların
bulunmadığı bir platformda (örneğin linux-musl, win-x86), yerel bir dosya eksik veya bozuk olduğunda ya da
`CONTEXTINDEX_TREE_SITTER=0` ortam değişkeniyle (`false`, `off`, `no` da geçerlidir) her dosya, önceden olduğu gibi yapısal analizciyle analiz edilir. Dosya
2.000.000 karakterden büyük olduğunda, ayrıştırıcı başarısız olduğunda veya sözdizimi hataları yapısal analizcinin bulduğu bir bildirimi
gizlediğinde (Flow veya Python 2 gibi başka bir lehçe ya da dilbilgisindeki bir eksiklik:
TypeScript dilbilgisi, bir arayüzde noktalı virgül olmadan genel çağrı imzalarını kabul etmez) ilgili dosya için bilgilendirici bir tanı ile yapısal analizci kullanılır.
Hata kurtarma işleminin erken kestiği bir bildirime, yapısal analizcinin belirlediği bitiş satırı atanır. C ve C++ dillerinde bir sözdizimi hatası,
onu kapsayan düğümün tamamı için geçerli sayılır; çünkü makrolar ardından gelenlerin anlamını değiştirir
(`FMT_BEGIN_NAMESPACE namespace detail {`, `namespace` adlı bir fonksiyon olarak okunur): bu tür dosyalar yapısal olarak analiz edilir.
Yedek yönteme geçilen bir dosya, aynı çalışmanın çağrı grafı tarafından yeniden ayrıştırılmaz.

**Ölçümler (ilk sürüm, beş dil)**, belgelerdeki örnek projelerde (FastAPI, Gin, Spring PetClinic) ve iki JavaScript/TypeScript projesinde (Hono,
Express) yapıldı; beş dilin tüm dosyaları, önce yapısal analizciyle, sonra Tree-sitter analizcileriyle analiz edildi:

| Proje (dosyalar) | Bildirimler önce → sonra | Düzeltilen aralıklar | Sonraki çağrılar/kullanımlar (tümü çözümlenmiş) | Anahtar kelime araması |
|---|---|---|---|---|
| FastAPI, Python (1.233) | 6.017 → 6.019 | 854 (birden fazla satıra yayılan dekoratörler, docstring bağımsız değişkenleri) | Dosya içinde 1.288, dosyalar arasında 4.666 | 9 sorgunun 2 tanesi daha iyi, daha kötü olan yok |
| Gin, Go (98) | 1.473 → 1.474 | 1 (`Done() <-chan struct{}`) | Dosya içinde 1.055, dosyalar arasında 1.122 | 9 sorgu değişmedi |
| Spring PetClinic, Java (50) | 241 → 242 | 5 (ek açıklamalar) | Dosya içinde 38, dosyalar arasında 257 | 7 sorgu değişmedi |
| Hono, TypeScript (433 + 1 JS) | 1.884 → 1.593: 430 yerel fonksiyon ve tür artık dosya düzeyinde değil, 139 üye bulundu (2 dosyada yedek yönteme geçildi) | 46 | Dosya içinde 1.007, dosyalar arasında 1.054 | 10 sorgunun 2 tanesi daha iyi (bir metot parçası 11. sıradan 1. sıraya çıktı), daha kötü olan yok |
| Express, JavaScript (142) | 79 → 126: 71 CommonJS fonksiyonu bulundu, 24 yerel fonksiyon çıkarıldı | 0 | Dosya içinde 318, dosyalar arasında 20 | 7 sorgunun 1 tanesi daha iyi, 1 tanesi daha kötü (`lib/view.js`, görünümleri arayan `app.render` parçasının arkasına düşerek 1. sıradan 2. sıraya geriledi) |

Hiçbir içe aktarma ilişkisi değişmedi. FastAPI, Gin ve PetClinic parçalarının sayısı ve boyutu aynı kaldı; yerel fonksiyonlar artık parça
başlatmadığı için Hono'da parça sayısı %14 daha az, parçalar ise daha büyük (ortalama
822 → 959 karakter, 95. yüzdelik dilim 2.312 → 2.332); Express'te parça sayısı %6 daha fazla (CommonJS
fonksiyonları parça başlatır). Yalnızca dosya adının başlık olduğu parçaların oranı azaldı (Hono %32 → %23, Express %37 → %31, FastAPI %21 → %19):
düzeltilen bildirimlerin parçaları, bildirim yollarını taşır. Arama, anahtar kelime modunda çalıştırıldı (beklenen dosyanın dosya sıralaması ve
belirli bir bildirimi içeren parçanın sıralaması). Kaynak satırlarla karşılaştırılarak denetlenen 30 ilişkilik örneklemin tamamı doğruydu.

**Maliyet (ilk sürüm, altı dilbilgisi).** Analiz, dosya başına yaklaşık 0,5 ms daha fazla sürer (6 ila 10 MB/s ayrıştırma, artı çağrı grafı); bu
projelerin tam CLI dizinlemesi (yalnızca anahtar kelime, embedding olmadan; yoğun bir makinede üç çalışmanın en iyisi), belgeleriyle birlikte FastAPI için
20,1 → 20,7 s, Hono için 5,0 → 6,0 s, Gin için 1,8 → 2,5 s ve PetClinic için 1,5 → 1,8 s sürdü (Express'teki fark ölçüm gürültüsü içinde kaldı); çağrı grafı aşaması bunun
0,1 ila 0,3 s kadarını alır. CLI'ın en yüksek çalışma kümesi 8 ila 26 MB arttı (178 ila 257 MB düzeyine). Sürüm arşivleri platform başına, açılmış durumda yaklaşık 9 ila 10 MB
(`web/` ve `cli/` içindeki çalışma zamanı ve dilbilgileri) ve sıkıştırılmış durumda 1,1 ila 1,9 MB büyür (win-x64 zip 197,0 MB, ölçülen artış +1,86 MB);
RID'ye özel CLI araç paketleri ise kurulu durumda 4,6 ila 5,1 MB, sıkıştırılmış durumda 0,6 ila 1,0 MB büyür. Tam paket, platform başına yaklaşık 70 MB olacaktı.

**Tüm diller (sürüm 1.1.0).** Bağlamanın altı platformun tümü için dilbilgisi sağladığı her programlama dili,
herkese açık gerçek bir projede ölçüldü (sığ klon; dilin tüm dosyaları; önce yapısal analizci, sonra Tree-sitter; dosya başına
`library` varlıkları hariç bildirimler; "dosya içinde", dosya analizcisinin `calls`/`uses` ilişkilerini, "dosyalar arasında" ise çağrı grafının ilişkilerini belirtir; dizinleme süresi,
yoğun bir makinede tüm projenin yalnızca anahtar kelime kullanan üç CLI çalışmasının en iyisidir; dolayısıyla bir saniyenin altındaki farklar ölçüm gürültüsüdür):

| Dil | Proje (dosyalar) | Karar | Bildirimler önce → sonra | Düzeltilen aralıklar | Çağrılar/kullanımlar: dosya içinde, dosyalar arasında | Yedek yönteme geçilen dosyalar | Dizinleme süresi: kapalı → açık |
|---|---|---|---|---|---|---|---|
| Rust | ripgrep (105) | Tree-sitter | 3.433 → 3.501: 84 bulundu (`default` metotları, `where` yan tümceleri içeren impl blokları), 16 yanlış bildirim kaldırıldı (dizelerdeki bildirimler) | 47 | 3.158 / 546 | 0 | 5,9 → 5,9 s |
| PHP | Slim (125) | Tree-sitter | 863 → 863 (aynı anahtarlar) | 0 | 164 / 1.380 | 0 | 2,4 → 3,6 s |
| Ruby | Rack (98) | Tree-sitter | 946 → 957: 243 bulundu, 232 yanlış bildirim kaldırıldı (`def x=` ayarlayıcısı satır kalıplarında sınıfını sonlandırıyordu) | 24 | 1.091 / 506 | 0 | 3,8 → 4,0 s |
| C | jq (49) | Tree-sitter | 1.057 → 1.059: ayrı satırdaki dönüş türleri, prototip yerine tanım | 16 | 751 / 269 | 8 (makrolar) | 4,6 → 5,9 s |
| C++ | \{fmt\} (48 + 27 başlık dosyası) | Tree-sitter | 3.040 → 3.054: şablon özelleştirmeleri ve üyeleri, `operator bool` | 23 | 378 / 54 | 24 (yoğun makro içeren başlık dosyaları) | 6,4 → 12,8 s¹ |
| Scala | os-lib (61) | Tree-sitter | 688 → 673: yerel `def` bildirimleri ve anonim sınıfların metotları artık üye değil | 46 | 287 / 120 | 0 | 3,0 → 2,8 s |
| Kabuk | bats-core (54) | Tree-sitter | 147 → 147 | 0 | 67 / 0 | 0 | 2,9 → 3,9 s |
| Vue | VitePress (76 `.vue`) | Tree-sitter | 56 → 57 | 0 | 39 / TypeScript modüllerine 51 | 0 | 13,6 → 11,5 s |
| Svelte | shadcn-svelte (2.154 `.svelte` + 1.192 TS/JS) | Tree-sitter | 1.588 → 1.570: yerel kapanışlar çıkarıldı | 77 | 1.417 / 416 | 0 | 65,3 → 66,4 s |
| Haskell | Hakyll (81) | Tree-sitter (yeni dil) | Dizinlenmiyordu → 672 (yapısal yedek profil 558 bulur) | 542 (bir fonksiyon, imzasını ve tüm denklemlerini kapsar) | 270 / 403 | 0 | — |
| Julia | DataFrames.jl (73) | Tree-sitter (yeni dil) | Dizinlenmiyordu → 734 (yedek profil 399 bulur) | 107 | 2.802 / 822 | 0 | — |

¹ Çağrı grafının aynı çalışmada yedek yönteme geçilen dosyaları atlamaya başlamasından önce (ikinci kez ayrıştırılmaları bu sürenin 1,2 s kadarını alıyordu).

Anahtar kelime arama sıralamaları (belirli bir bildirimi içeren parçanın ve beklenen dosyanın sıralaması; ripgrep, Rack, jq,
os-lib ve VitePress üzerinde 16 sorgu) değişmedi. Proje başına örneklenen 30 çağrı ilişkisinin (VitePress için 15) denetiminde, her durumda
hedefin kaynak satırda adı verilen hedef olduğu görüldü; alıcı türlerinin elle yapılan denetimleri (Rust `self.wtr.get_mut()` çağrısının `RefCell<CounterWriter<W>>` üzerinden çözümlenmesi, PHP
`$this->billing->charge()`, `auto o = new Order()` ile oluşturulan nesnenin C++ `o->total()` çağrısı) doğruydu. Analiz, yapısal analizin yaklaşık 2 ila 6 katı kadar
sürer (bu projelerde 0,3 ila 1,8 s; satır başına 30 µs ile en yavaş dil Julia), çağrı grafı ise 0,01 ila 0,3 s sürer; dizin
veritabanları %0 ila %15 büyüdü (yeni ilişkiler). Sürümler, dokuz dilbilgisi nedeniyle kopya başına açılmış durumda 21 ila 22 MB
(web ve CLI: arşiv başına yaklaşık 42 ila 44 MB), sıkıştırılmış durumda ise kopya başına 2,0 ila 2,5 MB büyür (arşiv başına yaklaşık 4 ila 5 MB; en büyük win-x64);
RID'ye özel CLI araç paketleri kurulu durumda 21 ila 22 MB, sıkıştırılmış durumda 2,0 ila 2,5 MB büyür. linux-x64 üzerinde dilbilgisi başına: C++ 5,2 MB, Scala 3,9 MB, Haskell 3,7 MB, Julia
2,5 MB, Ruby 2,0 MB, Bash 1,3 MB, Rust 1,1 MB, PHP 1,1 MB, C 0,6 MB.

**Olduğu gibi kalan diller** ve nedenleri:

| Dil veya biçim | Bağlamadaki dilbilgisi | Karar |
|---|---|---|
| C# | Tüm platformlar | Roslyn (anlamsal model, türler çözümlenir) çok daha kesindir; değişmedi. |
| SQL | Yok | ScriptDom (T-SQL) ve genel SQL ayrıştırıcısı; değişmedi. |
| Dart | Yok | Dart'a özel ayrıştırıcı; değişmedi. |
| Swift, TOML | Yalnızca Windows | Özelliklerin her yerde aynı olması için her platformda yapısal (Swift) ve yapılandırma (TOML) analizi kullanılır. nuget.org üzerindeki hiçbir paket, altı platformun tümü için denetlenebilir bir Swift veya TOML dilbilgisi sağlamaz (alternatifler, 464 MB boyutunda hepsi bir arada bir yerel kitaplık veya resmî olmayan derlemelerdir); ayrıca başka bir çalışma zamanına karşı derlenmiş bir dilbilgisi güvenle bir arada kullanılamaz. |
| OCaml | macOS için yok | Tanınan bir dil değil; platforma bağımlı olurdu. |
| Kotlin, PowerShell, Lua, Perl, Groovy, YAML, … | Yok | Yapısal analizci veya yapılandırma analizcisi. Gerçek kod üzerinde yapılan örnek denetimlerde (square/kotlinpoet, Alamofire, lualine.nvim, posh-git) Kotlin'de eksikler bulundu — iç içe tür parametreleri ve alıcı türleri (`fun <reified T : Enum<T>> Collection<T>.f()`, `Map<String, Set<T>>.g()`), iç içe bağımsız değişkenler içeren veya birden fazla satıra yayılan ek açıklamalar, ters tırnaklı sınıf adları — yapısal analizci (1.1.0) artık bunları bulur (kotlinpoet içindeki 2.702 bildirim satırından varlığı olmayanların sayısı 15 → 10, kalanlar yerel); Swift, Lua ve PowerShell'de aşırı yüklemeler (tasarım gereği tek anahtar) ve yerel fonksiyonlar dışında hiçbir şey atlanmadı. |
| JSON, HTML, CSS | Tüm platformlar | Kazanım yok: JSON zaten tam bir ayrıştırıcıyla anahtar yoluna göre parçalara ayrılır, HTML/SVG ise AngleSharp ile (diyagramları da okuyan eksiksiz bir HTML5 ayrıştırıcısı); CSS dizinlenmez (seçiciler, arama ve graf için çok az bilgi taşır). |
| Gömülü şablonlar (ERB/EJS), JSDoc, Razor | Tüm platformlar | Dil olarak dizinlenmezler (`.erb`, `.ejs`, `.cshtml`, `.razor`); JSDoc, parçaların bir bölümünü oluşturan JavaScript yorumlarının içinde yer alır. |
| Agda | Tüm platformlar | Eklenmedi: bir ispat yardımcısıdır; dosyaları çoğunlukla zaten Markdown olarak dizinlenen, açıklamalı programlama biçimindeki dosyalardır (`.lagda.md`). |
| Verilog/SystemVerilog | Tüm platformlar | Eklenmedi: donanım tanımlama dilidir ve `.v` aynı zamanda Coq'nun uzantısıdır; dolayısıyla dosyalar ada göre ayırt edilemez. |
| CodeQL (QL) | Tüm platformlar | Eklenmedi: tek bir araca yönelik bir sorgu dilidir, uygulama depolarında nadiren yer alır. |


## Kodun konumu {#where-the-code-is}

| Analizci | Kimlik | Öncelik | Kod |
|---|---|---|---|
| C# dosya analizcisi (sözdizimi) ve C# derlem analizcisi (Roslyn, artımlı) | `csharp-syntax`, `csharp-roslyn` | 100 (dosya) | `src/ContextIndex.Analyzers/CSharp` |
| SQL dosyaları ve belgelerdeki SQL bölümleri | `sql`, `sql-fragment` | 100 | `src/ContextIndex.Analyzers/Sql` |
| Dart / Flutter | `dart` | 100 | `src/ContextIndex.Analyzers/Dart` |
| Markdown | `markdown` | 100 | `src/ContextIndex.Analyzers/Markdown` |
| HTML / SVG ve HTML bölümleri | `html`, `html-fragment` | 100 | `src/ContextIndex.Analyzers/Html` |
| Mermaid dosyaları ve Mermaid diyagram ayrıştırıcısı | `mermaid-file` | 100 | `src/ContextIndex.Analyzers/Mermaid` |
| Tree-sitter (TypeScript/TSX, JavaScript, Vue, Svelte, Python, Java, Go, Rust, PHP, Ruby, C, C++, Scala, kabuk, Haskell, Julia) ve çağrı grafı | `tree-sitter`, `tree-sitter-calls` | 60 (dosya) | `src/ContextIndex.Analyzers/Code/TreeSitter` |
| Yapısal kod analizcisi | `code` | 50 | `src/ContextIndex.Analyzers/Code/GenericCodeAnalyzer.cs` |
| Yapılandırma | `config` | 50 | `src/ContextIndex.Analyzers/Code/ConfigFileAnalyzer.cs` |
| Derleme bildirim dosyaları (derlem) | `manifests` | – | `src/ContextIndex.Analyzers/Manifests` |
| Düz metin | `text` | 10 | `src/ContextIndex.Analyzers/Text` |

`BuiltInAnalyzers` (`src/ContextIndex.Analyzers/BuiltInAnalyzers.cs`), yerleşik içerik, derlem ve bölüm analizcilerini ve
diyagram ayrıştırıcılarını listeler; barındırıcılar bunları dizinleme modülünün `AnalyzerRegistry` bileşeni üzerinden eklentiler gibi kaydeder. Bir analizciyi
değiştirdiğinizde, mevcut belgelerin yeniden analiz edilmesi için `Version` değerini artırın, varlık anahtarlarını sabit tutun ve
`tests/ContextIndex.UnitTests/Analyzers` konumuna kesin satır numaraları ve kesinlik değerleri içeren testler ekleyin ([Testler](./testing.md)).

## Eklentiden bağlantılı bir projeyi hedefleme {#linked-project-targets}

Eklenti API’sinin 1.7 sürümünden itibaren `ExtractedRelation.TargetProjectId` alanına kaynak projeden doğrudan bağlantı verilen projenin kimliğini yaz. Eklenti bildiriminde `pluginApiMinorVersion: 7` değerini belirt. Kaynak proje de aynı anahtarı tanımlasa bile ana makine hedef projede `ToKey` ile tam eşleşme arar. Anahtar hedefte yoksa ana makine ilişkiyi oluşturmaz (bkz. [Eksik anahtara giden ilişkiler atılır](#dropped-relations)). Proje kimliği geçersizse veya doğrudan bağlantı yoksa ana makine ilişkiyi atlar ve indeksleme çalışmasına bir uyarı kaydeder. Varsayılan çözümleme kuralları için `TargetProjectId` alanını boş bırak. Projeler arası sonuçları okumak için her iki projede de okuma izni gerekir.

## Bağlantılı projedeki anahtarları denetleme {#linked-project-key-lookup}

Eklenti API’sinin 1.8 sürümünden itibaren bir çözümleyici, bir ilişki üretmeden önce, çözümlediği projeden bağlantı verilen bir projede anahtarların bulunup bulunmadığını sorabilir. Eklenti bildiriminde `pluginApiMinorVersion: 8` değerini belirt ve hem `AnalysisContext` hem de `CorpusContext` tarafından sunulan `context.LinkedProjects` üzerinde `LookupKeysAsync` çağır. Tek bir çağrı en fazla 1.000 anahtarlık bir liste alır; bu yüzden her anahtar için ayrı çağırma. Her ayrı anahtar için yanıt, anahtarın var olup olmadığını ve varsa varlık türünü bildirir.

Denetim salt okunurdur ve kesinlikle çözümlenen projeyle sınırlıdır. Yalnızca çözümlenen projenin bağlantı verdiği bir proje okunur. Başka herhangi bir proje kimliği için, proje var olsun ya da olmasın, yanıt anahtarsız `Linked = false` olur; bu yüzden bir eklenti başka projeleri yoklayamaz. Gereken tek izin bağlantıdır.

```csharp
var answer = await context.LinkedProjects.LookupKeysAsync("upstream", candidateKeys, cancellationToken);
foreach (var key in answer.Keys.Where(k => k.Exists))
{
    analysis.Relations.Add(new ExtractedRelation
    {
        FromKey = ownKey, ToKey = key.Key, TargetProjectId = "upstream", Kind = "translated-from",
    });
}
```

## Eksik anahtara giden ilişkiler atılır {#dropped-relations}

Ana makine, denetimi eklentinin yapacağına güvenmez. Bir çözümleyici `TargetProjectId` belirler ve anahtar o projede yoksa ana makine ilişkiyi oluşturmaz. Bu ilişkileri indeksleme çalışmasının özetinde sayar (örneğin `1 relations dropped: target missing in linked project`), çalışmanın tanılarına her çözümleyici için bir uyarı yazar (`link` aşaması) ve çözümleyici kimliğini günlüğe kaydeder. Atılan ilişki çözümlenmemiş bir başvuru değildir: grafikte ve ilişki listelerinde de çözümlenmemiş ilişki sayısında da hiçbir yerde görünmez.

Ana makine atılan ilişkiyi etkin olmayan bir kayıt olarak saklar ve tüm ilişkiler gibi her bağlama çalışmasında yeniden denetler. Bağlantılı proje daha sonra indekslenir ve artık anahtarı içerirse ilişki görünür. İlişki varken anahtar bağlantılı projeden kaybolursa bağlantılı projenin çalışması ilişkiyi atar, ona bağlanan projenin bir sonraki çalışması da sayıyı bildirir. Tam yeniden oluşturma dosyaları yeniden çözümler.

## Projenin bağlantılarını okuma {#project-links}

1.8 sürümünden itibaren `context.LinkedProjects.Links`, çözümlenen projenin bağlantılarını listeler. Her girişte diğer projenin kimliği, bağlantı türü (`DependsOn`, `SharesDatabase` veya `Related`) ve yön bulunur: çözümlenen proje diğer projeye bağlıysa `Outgoing`, diğer proje ona bağlıysa `Incoming`. Liste, çalışmanın başlangıcından alınmış bir anlık görüntüdür ve başka projeler arasındaki bağlantıları asla içermez. Eklenti sayfaları aynı bilgiyi geçerli proje için alır ([Eklenti sayfaları](../administration/plugin-ui.mdx#project-links)).

## İlgili sayfalar {#related-pages}

- [Mimari: dizinleme işlem hattı](./architecture.md#the-indexing-pipeline)
- [MCP araç başvurusu](../mcp/tools.md)
- [Arama](../user-guide/search.mdx)

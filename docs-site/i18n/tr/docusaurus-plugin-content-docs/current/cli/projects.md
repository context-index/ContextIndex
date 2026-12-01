---
title: "contextindex projects"
description: "Komut satırından projeleri oluşturma, gösterme, güncelleme ve kaldırma: klasör belirtimi ve tür algılama, klasörler, bağlantılar, zamanlamalar, doğrulama mesajları ve örnekler."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

`contextindex projects` komutu, betiklerle yapılan kurulumlarda, kapsayıcılarda ve tarayıcısı olmayan sunucularda projeleri web uygulaması olmadan yönetir.
Proje sayfalarındaki her ayara sahiptir: ad, açıklama, zamanlama, etkinlik durumu, dosya kurallarıyla birlikte klasörler, bağlantılar,
embedding modeli ve proje veritabanı. Yerel olarak veri dizini üzerinde çalışır (çalışan bir web uygulamasına değişiklik hemen bildirilir);
`--server` ile HTTP API'yi kullanır ([Uzak mod](./remote-mode.md)).

```text
contextindex projects list | show <id> | stats <id>
contextindex projects add <id> [--name <name>] [--description <text>] [--schedule Manual|Interval|Watch|Inherit] [--interval-minutes <n>]
                         [--folder <spec> ...] [--storage sqlite|postgresql|shared] [--embedding-model <id>] [--index]
contextindex projects update <id> [--name …] [--description …] [--schedule …] [--interval-minutes …] [--enabled true|false]
                         [--embedding-profile <id>|default] [--embedding-model <id>]
contextindex projects enable <id> | disable <id> | remove <id>
contextindex projects folders list|add|update|remove …    contextindex projects links list|add|remove …
contextindex projects git <id> | structure <id>            contextindex projects embedding … | storage …   (remote)
```

Alt komut olmadan kullanılan `contextindex projects` komutu, `projects list` komutuna karşılık gelir. Her alt komut ve seçenekleri:
[komut başvurusu](./reference.mdx#projects).

## projects list {#projects-list}

Her projeyi klasörleriyle birlikte yazdırır:

```text
shop  Shop system  (enabled, Inherit)
    - docs: /srv/sources/shop-system [Mixed, git Auto]
    - mirror:  [Mixed, git RemoteMirror main, remote https://git.example.org/platform.git]
```

İlk satır: kimlik, ad, `enabled` veya `disabled` ve zamanlama (`Inherit`, `Manual`, `Interval` veya `Watch`). Her klasör için: ad, yol,
tür (`Documentation`, `Code`, `Mixed`), Git modu (`Auto`, `WorkingTree`, `Ref`, `RemoteMirror`, `None`), ayarlanmışsa Git referansı
ve uzak yansı için uzak URL. Proje yoksa çıktı verilmez, çıkış kodu `0` olur.

## projects add {#projects-add}

Kurulumun varsayılan proje depolama alanında (*Yönetim → Veritabanı*) bir proje oluşturur.

| Bağımsız değişken / seçenek | Varsayılan | Etkisi |
|---|---|---|
| `<id>` | zorunlu | Proje kimliği: harf veya rakamla başlayan, 1–63 küçük harf, rakam, `-` veya `_` karakterinden oluşur. Büyük harfler küçük harfe dönüştürülür (`Shop` değeri `shop` olur). Sonradan değiştirilemez. |
| `--name <name>` | kimlik | Görünen ad, 1–120 karakter. |
| `--schedule <mode>` | `Inherit` | `Inherit` (ayarlardaki varsayılan zamanlama), `Manual`, `Interval` veya `Watch`. Büyük/küçük harfe duyarlı değildir; bilinmeyen bir değer, mesaj verilmeden `Inherit` olur. `Interval` kullanıldığında aralık, ayarlardaki varsayılan aralıktır; bunu web uygulamasında değiştirin. |
| `--folder <spec>` | yok | Bir kaynak klasör; daha fazla klasör için seçeneği tekrarlayın (en fazla 64). Klasörsüz bir proje oluşturulabilir ve web uygulamasında tamamlanabilir. |

### Klasör belirtimi {#the-folder-specification}

```text
name=path[;kind=documentation|code|mixed][;ref=branch][;remote=url][;scope=local|approved][;git=mode]
```

| Bölüm | Varsayılan | Anlamı |
|---|---|---|
| `name=path` | zorunlu, ilk sırada | Klasör adı (1–63 küçük harf, rakam, `-` veya `_` karakteri, proje içinde benzersiz; büyük harfler küçük harfe dönüştürülür) ve bu makinenin (veya kapsayıcının) gördüğü **mutlak** yolu. Uzak yansı için yolu boş bırakın: `mirror=`. |
| `kind=` | dosyalardan belirlenir, aşağıya bakın | `documentation`, `code` veya `mixed`. |
| `ref=` | – | Bir dal, etiket veya commit: çalışma ağacı yerine her zaman Git nesnelerindeki bu referansı dizinler (Git modu `Ref`). |
| `remote=` | – | Uzak depo URL'si (`https://`, `ssh://` veya `git@host:path`, kimlik bilgileri olmadan): ContextIndex, veri dizininde özel bir yansı tutar ve referansı dizinler (Git modu `RemoteMirror`). Öncesinde veya sonrasında `ref=` gerektirir. |
| `scope=` | `local` | `local` veya `approved`. Ajanlar, `approvedOnly=true` ile onaylanmış kaynakları alır. |
| `git=` | türetilir, aşağıya bakın | Git modunu açıkça belirtir: `Auto`, `WorkingTree`, `Ref`, `RemoteMirror` veya `None` (bir deponun içinde bile normal dosya sistemi). |

Bölümler `;` ile ayrılır, çevrelerindeki boşluklar kırpılır ve değerler büyük/küçük harfe duyarlı değildir (adlar, yollar, referanslar ve
URL'ler hariç). `name=path` ilk sırada gelir; **diğer bölümler herhangi bir sırada gelebilir**, her biri en fazla bir kez kullanılabilir. Git modu,
bölümlerin sırasına göre değil, bölümlere göre belirlenir:

1. verilmişse `git=` değeri;
2. aksi takdirde `remote=` varsa `RemoteMirror`;
3. aksi takdirde `ref=` varsa `Ref`;
4. aksi takdirde `Auto`.

Dolayısıyla `ref=main;remote=<url>` ve `remote=<url>;ref=main` aynı uzak yansıyı belirtir. (Önceki sürümler bölümleri soldan
sağa uygulardı ve `ref=` ile `remote=` bölümlerinden sonuncusu modu belirlerdi.) Dahil etme ve hariç tutma kalıpları, azami dosya boyutu ve `.gitignore`
işleme davranışı varsayılan değerlerini korur; bunları web uygulamasında değiştirin.

Başarılı olduğunda: <span class="ci-msg">Project '&lt;id&gt;' created with &lt;n&gt; folder(s).</span> Proje henüz dizinlenmemiştir:
[`contextindex index <id>`](./index-command.md) komutunu çalıştırın veya web uygulamasındaki zamanlamasının bunu yapmasını bekleyin.

### Klasör türü {#the-folder-kind}

Tür, hangi dosyaların dizinleneceğini belirler: dokümantasyon klasörü dokümantasyon uzantılarını (ve `.sql`), kod klasörü kod
uzantılarını (ve README dosyalarını), karma klasör ise her ikisini dizinler. `kind=` olmadan CLI klasöre bakar (en fazla 5.000 dosya;
gizli klasörler, `node_modules`, `bin`, `obj`, `build` ve benzerleri atlanır) ve şunu seçer:

| Bulunan | Tür |
|---|---|
| Çoğunlukla kod dosyaları (dokümantasyon dosyaları %20'nin altında) | `code` |
| Çoğunlukla dokümantasyon dosyaları (kod dosyaları %20'nin altında) | `documentation` |
| Her ikisinden de gerçek bir pay veya hiçbiri | `mixed` |
| Uzak yansı (`remote=`) | `mixed` |

Neyi seçtiğini standart hataya yazar; örneğin <span class="ci-msg">note: Folder 'src': kind=code (412 code files, 9
documentation files; add ;kind=... to choose).</span> Bu makinede okunamayan bir klasör (örneğin uzak moddaki bir sunucu yolu)
`kind=` gerektirir: <span class="ci-msg">error: Folder 'docs': '/srv/docs' cannot be read here to choose its kind; add ;kind=code,
;kind=documentation or ;kind=mixed.</span>

### Doğrulama mesajları {#validation-messages}

Doğrulama hataları <span class="ci-msg">error: Validation failed:</span> ile başlar; ardından `;` ile ayrılmış
`field: message` çiftleri gelir. Çıkış kodu `2` olur.

| Mesaj | Neden |
|---|---|
| <span class="ci-msg">Id: Use 1-63 lowercase letters, digits, '-' or '_' (starting with a letter or digit).</span> | Kimlik boşluk veya başka karakterler içeriyordur, `-` veya `_` ile başlıyordur ya da çok uzundur. |
| <span class="ci-msg">Id: A project with id '&lt;id&gt;' already exists.</span> | Kimlik zaten kullanılıyordur. |
| <span class="ci-msg">Name: A name of 1-120 characters is required.</span> | `--name` değeri boştur veya çok uzundur. |
| <span class="ci-msg">Folders: A project can have at most 64 source folders.</span> | Çok fazla `--folder` seçeneği vardır. |
| <span class="ci-msg">Folders: Folder name '&lt;name&gt;' is used twice.</span> | Aynı ada sahip iki klasör vardır. |
| <span class="ci-msg">Folders: The folder '&lt;path&gt;' is configured more than once with the same mode.</span> | Aynı yol, aynı Git modu ve referansıyla iki kez belirtilmiştir. |
| <span class="ci-msg">Folders[&lt;name&gt;].Name: Use 1-63 lowercase letters, digits, '-' or '_'.</span> | Klasör adı geçersizdir. |
| <span class="ci-msg">Folders[&lt;name&gt;].Path: The path must be absolute (as seen by the server).</span> | `./docs` gibi göreli bir yol belirtilmiştir. |
| <span class="ci-msg">Folders[&lt;name&gt;].Path: The folder does not exist or is not accessible to the server.</span> | Yol yanlıştır veya CLI'ı çalıştıran kullanıcının izni yoktur. |
| <span class="ci-msg">Folders[&lt;name&gt;].GitRef: A branch, tag or commit is required when indexing a Git ref.</span> | `ref=` olmadan `git=Ref` belirtilmiştir. |
| <span class="ci-msg">Folders[&lt;name&gt;].GitRef: A branch, tag or commit is required for remote mirrors.</span> | `ref=` olmadan `remote=` belirtilmiştir. |
| <span class="ci-msg">Folders[&lt;name&gt;].GitRef: The Git ref contains unsupported characters.</span> | Referans `-` ile başlıyordur, `..` içeriyordur veya başka bir güvensiz biçimdedir. |
| <span class="ci-msg">Folders[&lt;name&gt;].RemoteUrl: A remote repository URL (https://host/path, ssh://host/path or git@host:path) without embedded credentials is required.</span> | URL desteklenmiyordur veya içinde parola vardır. |

Diğer hatalar:

| Mesaj | Neden |
|---|---|
| <span class="ci-msg">error: Missing project id. Usage: contextindex projects add &lt;id&gt; [--name &lt;text&gt;] …</span> | Kimlik belirtilmemiştir. |
| <span class="ci-msg">error: Folder '&lt;spec&gt;' must start with name=path (name=path[;kind=documentation\|code\|mixed][;ref=branch][;remote=url][;scope=local\|approved][;git=mode]).</span> | Bir `--folder` değerinin ilk bölümünde `=` veya ad yoktur. |
| <span class="ci-msg">error: Folder '&lt;spec&gt;': '&lt;part&gt;' must look like key=value (…).</span> | Sonraki bölümlerden birinde `=` veya değer yoktur (önceki sürümler burada çökerdi). |
| <span class="ci-msg">error: Folder '&lt;spec&gt;': '&lt;key&gt;=' is given twice.</span> | Bir bölüm iki kez belirtilmiştir. |
| <span class="ci-msg">error: Folder '&lt;spec&gt;': unknown part '&lt;key&gt;='. Use kind=, ref=, remote=, scope= or git= (…).</span> | Bir bölüm yanlış yazılmıştır. |
| <span class="ci-msg">error: Folder '&lt;spec&gt;': '&lt;value&gt;' is not a valid kind= value. Use one of: documentation, code, mixed.</span> | Bilinmeyen bir `kind=` değeri belirtilmiştir; aynısı `scope=` (`local, approved`) ve `git=` (`Auto, WorkingTree, Ref, RemoteMirror, None`) için de geçerlidir. |
| Bir kaynak politikası mesajı, örneğin <span class="ci-msg">Network (UNC) paths are only accepted under an explicitly allowed UNC root. …</span> | Yol, izin verilen kaynak köklerinin (`ContextIndex__AllowedSourceRoots__*`) dışındadır, bir cihaz yoludur, bozuk bir bağlantıdır veya veri dizininin kendisidir ya da uzak ana bilgisayara izin verilmemiştir (`ContextIndex__Git__AllowedRemoteHosts__*`). Mesaj, buna izin verecek yapılandırma girdisini belirtir. Bkz. [Güvenliği sıkılaştırma](../administration/security-hardening.md). |

## projects remove {#projects-remove}

```text
contextindex projects remove <id>
```

Projeyi ve dizin verilerini siler; izinlerden, API anahtarı kapsamlarından, proje bağlantılarından, çalışmalardan ve tanılama verilerinden kaldırır.
Proje veritabanı silinmez, **kullanımdan kaldırılır**: bir yönetici *Yönetim → Veritabanı bağlantıları* altında kaldırana kadar dosya veya PostgreSQL veritabanı
tutulur. **Kaynak dosyalara ve depolara asla dokunulmaz.** Çıktı:
<span class="ci-msg">Removed (index data deleted; source files untouched).</span> Web arayüzü gibi önce sorar
(<span class="ci-msg">Delete project '&lt;id&gt;' and its index data (the source files stay)? [y/N]</span>); terminali olmayan betikler
`--yes` ekler. Silme işlemi denetim günlüğüne kaydedilir.

| Mesaj | Neden |
|---|---|
| <span class="ci-msg">error: Missing project id. Usage: contextindex projects remove &lt;id&gt;</span> | Kimlik belirtilmemiştir. |
| <span class="ci-msg">error: Delete project '&lt;id&gt;' and its index data (the source files stay)? Repeat with --yes to confirm (no terminal to ask on).</span> | Terminal yoktur ve `--yes` belirtilmemiştir. |
| <span class="ci-msg">error: Project '&lt;id&gt;' was not found.</span> | Kimlik yanlıştır. |

## Örnekler {#examples}

bash:

```bash
contextindex projects add shop --name "Shop system" \
  --folder "docs=/srv/sources/shop/docs;kind=documentation" \
  --folder "api=/srv/sources/shop/src;kind=code;ref=main;scope=approved"
contextindex projects add platform --schedule Interval \
  --folder "mirror=;kind=mixed;ref=main;remote=https://git.example.org/platform.git"
contextindex projects list
contextindex projects update shop --description "Shop system: docs and API" --schedule Watch
contextindex projects folders update shop api --exclude "**/generated/**"
contextindex projects remove shop --yes
```

PowerShell (satır sonları için ters tırnak):

```powershell
contextindex projects add shop --name "Shop system" `
  --folder "docs=C:\Sources\shop\docs;kind=documentation" `
  --folder "api=C:\Sources\shop\src;kind=code;ref=main;scope=approved"
```

Docker (kapsayıcıya bağlanan yollarla):

```bash
docker compose exec contextindex contextindex projects add shop --folder "docs=/sources/shop;kind=mixed"
```

## İlgili sayfalar {#related-pages}

- Kullanıcı kılavuzundaki [Projeler](../user-guide/projects.mdx): tüm proje ayarları.
- [contextindex index](./index-command.md).
- [CLI başvurusu](./index.md): yapılandırma ve çıkış kodları.

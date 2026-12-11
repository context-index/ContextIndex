---
title: "contextindex index"
description: "Projeleri komut satırından dizinleyin: artımlı ve tam çalışmalar, web uygulamasıyla paylaşılan kilit, özet satırı ve çıkış kodları."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

`contextindex index`, web uygulamasıyla aynı dizinleme işlem hattını kullanarak projeleri **bu işlem içinde** dizinler: kaynak
klasörleri okur, değişen dosyaları analiz eder, bilgi grafındaki bağlantıları kurar ve embedding modeli yüklüyse yeni metinler için embedding üretir. Betikler,
CI işleri, grafik arayüzü olmayan sunucular ve web uygulaması dışında yürütülen büyük ilk dizinleme çalışmaları için tasarlanmıştır.

```text
contextindex index [project ...] [--full] [--data <data-directory>]
```

| Bağımsız değişken / seçenek | Varsayılan | Etki |
|---|---|---|
| `project ...` | **etkin** projelerin tümü | Verilen sırayla, birbiri ardına dizinlenecek projelerin kimlikleri. Adı belirtilen bir proje, devre dışı olsa bile dizinlenir. |
| `--full` | kapalı (artımlı) | Tam yeniden oluşturma: yalnızca değişen dosyalar değil, her dosya yeniden analiz edilir. |

## Bir çalışmada neler yapılır {#what-a-run-does}

Her proje için:

1. Projenin **dizinleme kilidi** (`<data>/locks` içinde bir dosya) alınır. Kilit başka bir işlemdeyse, örneğin web uygulamasındaysa,
   proje şu mesajla atlanır: <span class="ci-msg">&lt;project&gt;: the project is being indexed by another process (e.g. the
   ContextIndex web host); try again later.</span>
2. Tetikleyicisi **CLI**, istekte bulunanı `cli` olan bir dizinleme çalışması kaydedilir. Çalışma, diğer tüm çalışmalar gibi web uygulamasında projenin
   dizinleme geçmişinde görünür.
3. `Indexing <project>...` yazdırılır, işlem hattı yürütülür ve **özet satırı** yazdırılır:

   ```text
   shop: Succeeded — 4 added, 0 changed, 0 renamed, 0 deleted, 0 unchanged, 0 failed; 6 unresolved relations; 0 chunks embedded, 17 pending
   ```

   Durum `Succeeded`, `CompletedWithErrors`, `Failed` veya `Cancelled` olur; ardından çalışmanın özeti veya hatası gelir.

**Artımlı** çalışmalar (varsayılan), içerik özetlerini ve Git blob kimliklerini kullanır: değişmeyen dosyalar atlanır, yeniden adlandırılan ve silinen dosyalar
tanınır ve değişmeyen metinler için asla yeniden embedding üretilmez. Bu nedenle, hiçbir değişiklik olmadan yapılan ikinci bir çalışma yalnızca `unchanged` durumundaki dosyaları raporlar.
Analizcilerle ilgili ayarları değiştirdikten sonra veya bir projeyi sıfırdan yeniden oluşturmak istediğinizde `--full` seçeneğini kullanın.

**Embedding'ler:** projenin embedding modeli veri dizininde yüklüyse çalışma, yeni parçalar için bu modelle embedding üretir.
Aksi takdirde parçalar beklemede kalır (`… chunks embedded, N pending`) ve anahtar kelime araması bu aşamada da çalışır; modeli
[`contextindex models download`](./models.md) ile yükleyin ve yeniden dizinleyin.

Projenin zamanlaması (*Manuel*, *Aralık*, *İzle*) burada önemli değildir: CLI, çağırdığınızda dizinler.

## İptal etme {#cancelling}

**Ctrl+C**, geçerli projenin dizinlenmesini düzgün biçimde iptal eder: çalışma `Cancelled` olarak kaydedilir, sonraki çalışma artımlı olarak devam eder.
Aynı çağrıdaki kalan projeler yine de başlatılır; her biri için tekrar Ctrl+C tuşlarına basın veya işlemi durdurun.

## Çıkış kodları {#exit-codes}

| Kod | Ne zaman |
|---|---|
| `0` | Her proje `Succeeded` veya `CompletedWithErrors` durumuyla sona erdiğinde (dosya bazındaki sorunlar çalışmanın tanılama kayıtlarına kaydedilir). |
| `1` | En az bir proje `Failed` veya `Cancelled` durumuyla sona erdiğinde ya da başka bir işlem tarafından dizinlendiği için atlandığında. Diğer projeler yine de çalıştırılmıştır. |
| `2` | <span class="ci-msg">error: No projects to index. Create one with 'contextindex projects add'.</span>: hiçbir proje etkin değildir ve hiçbir kimlik verilmemiştir. Ayrıca, örneğin güncelliğini yitirmiş bir şema gibi tüm [genel hatalarda](./index.md#exit-codes). |

## Mesajlar {#messages}

| Çıktı | Neden | Çözüm |
|---|---|---|
| <span class="ci-msg">&lt;project&gt;: the project is being indexed by another process (e.g. the ContextIndex web host); try again later.</span> | Web uygulaması (veya ikinci bir CLI) şu anda bu projeyi dizinliyor. | Bekleyip yeniden çalıştırın veya çalışmayı web uygulamasında izleyin. |
| <span class="ci-msg">nope: Failed — Project 'nope' no longer exists.</span> (bir `fail:` günlük kaydıyla birlikte) | Proje kimliği yanlış. | `contextindex projects list` komutu kimlikleri gösterir. |
| <span class="ci-msg">Failed — Skipped: the project mixes worktrees or branches of one Git repository, which this server blocks.</span> | Projenin klasörleri, aynı deponun çalışma ağaçlarını veya dallarını bir araya getiriyor; sunucunun politikası bunu yasaklıyor. | Web uygulamasında klasörleri değiştirin (*Projeler → Düzenle*). |
| Çalışmada bir <span class="ci-msg">The project has no enabled source folders.</span> tanılama kaydı | Projenin tüm klasörleri devre dışı. | Web uygulamasında bir klasörü etkinleştirin. |

Bir çalışmanın ayrıntıları (dosya bazındaki tanılama kayıtları, süreler), web uygulamasında ilgili projenin altında ve [Dizinleme işleri](../user-guide/indexing-jobs.mdx) sayfasında bulunur.
Yavaş veya başarısız çalışmalar için [Dizinleme sorunları](../troubleshooting/indexing-problems.md) sayfasına bakın.

## Örnekler {#examples}

```bash
contextindex index                      # all enabled projects, incremental
contextindex index shop billing         # two projects
contextindex index shop --full          # full rebuild of one project
```

Dizinleme başarısız olduğunda başarısız olan bir gece işi (bash):

```bash
contextindex index --data /srv/contextindex || echo "indexing failed" >&2
```

PowerShell:

```powershell
contextindex index --data C:\ContextIndex
if ($LASTEXITCODE -ne 0) { Write-Error "indexing failed" }
```

:::tip[Büyük ilk dizinleme çalışmaları]

Büyük bir deponun ilk dizinleme çalışmasında hızı CPU sınırlar. Çalışmayı CLI ile yürütmek, web uygulamasının yanıt vermeye devam etmesini sağlar ve düz metin biçiminde bir günlük sunar; her aşamanın
süresini görmek için `Logging__LogLevel__ContextIndex=Information` ekleyin. Hata ayıklama oturumu yerine Release derlemesini tercih edin.

:::

## İlgili sayfalar {#related-pages}

- [contextindex projects](./projects.md): dizinlenecek projeleri oluşturun.
- [contextindex models](./models.md): anlamsal arama için embedding modeli.
- Kullanıcı kılavuzundaki [Dizinleme işleri](../user-guide/indexing-jobs.mdx) ve [Projeler](../user-guide/projects.mdx).
- [CLI başvurusu](./index.md): yapılandırma, veri dizini, çıkış kodları.

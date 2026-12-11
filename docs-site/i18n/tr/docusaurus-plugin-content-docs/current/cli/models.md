---
title: "contextindex models"
description: "Lisans kabulü, yansılar ve çevrimdışı kurulum dahil olmak üzere yerel embedding modellerini komut satırından listeleyin, indirin, doğrulayın ve silin."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

`contextindex models`, katalogdaki **embedding modellerini** yönetir: anlamsal ve hibrit arama için metni vektörlere dönüştüren
modeller. Bu modeller, yerleşik ONNX çalışma zamanı ile yerel olarak çalışır. *Yapay zekâ → Modeller ve Embedding'ler* sayfasının
komut satırındaki karşılığıdır.

```text
contextindex models [list]
contextindex models download [model] [--accept-license]
contextindex models verify [model]
contextindex models delete [model]
```

`[model]` bir katalog kimliğidir; belirtilmediğinde her alt komut varsayılan **`multilingual-e5-small`** modelini kullanır. Tek başına
`contextindex models` komutu, `models list` ile aynıdır.

:::note[Yalnızca embedding modelleri]

Yapay zekâ sohbetinin sohbet modelleri (llama.cpp için GGUF dosyaları) CLI ile yönetilmez: bunları web uygulamasındaki
[Yerel yapay zekâ modelleri](../user-guide/local-ai-models) sayfasından indirin ve atayın.

:::

## models list {#models-list}

```text
multilingual-e5-small  not installed  129 MB  multilingual-e5-small (int8, 384 dimensions)  [Fast; MIT]
multilingual-e5-small-fp16  not installed  240 MB  multilingual-e5-small (fp16, 384 dimensions, GPU)  [None; MIT]
embeddinggemma-300m  not installed  207 MB  EmbeddingGemma 300M (4-bit, 768 dimensions)  [BestQuality; Gemma Terms of Use, needs --accept-license]
qwen3-embedding-0.6b  not installed  2300 MB  Qwen3-Embedding 0.6B (fp32, 1024 dimensions)  [Large; Apache-2.0]
bge-m3  not installed  2178 MB  BGE-M3 (fp32, 1024 dimensions)  [Large; MIT]
snowflake-arctic-embed-l-v2.0  not installed  559 MB  Snowflake Arctic Embed L v2.0 (int8, 1024 dimensions)  [Large; Apache-2.0]
```

Her satır şunları içerir: kimlik, (bu veri dizininde) `installed` veya `not installed` durumu, MB cinsinden indirme boyutu, görünen ad ve
köşeli parantez içinde öneri ve lisans. Öneriler şunlardır: `Fast` (en küçük ve en hızlı, varsayılan), `BestQuality` (kaynak kodu için de
ölçülen en yüksek kalite), `Large` (yüksek kalite, büyük indirme boyutu ve CPU üzerinde yavaş çalışma) ve `None`.
`needs --accept-license` ile işaretlenmiş modellerin, indirmeden önce kabul edilmesi gereken lisans koşulları vardır. Hangi modelin hangi
projeye uygun olduğu [Modeller ve Embedding'ler](../user-guide/models-and-embeddings.mdx) sayfasında açıklanır.

## models download {#models-download}

Modelin dosyalarını indirir, her dosyayı katalogda sabitlenmiş **SHA-256** değeri ve boyut ile karşılaştırarak denetler ve
`<data>/models/<model>` dizinine kurar. İlerleme, stderr üzerinde yüzde olarak gösterilir. İşlem başarılı olduğunda:
<span class="ci-msg">Model '&lt;model&gt;' installed and verified. A running server embeds pending chunks with its next indexing run.</span>

- Dosyalar, hedefin yanındaki geçici bir klasöre yazılır ve yalnızca tümü doğrulandıktan sonra yerlerine taşınır. Başarısız olan
  veya kesintiye uğrayan bir indirme, kurulu sürümü (varsa) değiştirmez; önceki denemelerden kalan dosyalar bir sonraki indirmede
  kaldırılır.
- Hiçbir dosya, doğrulanmadan önce katalogdaki boyutunu (küçük bir ek pay dahil) aşacak şekilde yazılmaz.
- Yeniden indirme, kurulu dosyaları değiştirir.
- Aynı veri dizinini kullanan, çalışır durumdaki bir web uygulaması, modeli bir sonraki dizinleme çalışmasında kullanır. Modeli kullanan
  projelerin mevcut parçaları o sırada (veya [`contextindex index`](./index-command.md) komutuyla) embedding vektörlerine dönüştürülür.

### Lisans kabulü {#license-acceptance}

Lisans koşulları olan modeller (şu anda **EmbeddingGemma**, Gemma Kullanım Koşulları) için `--accept-license` gerekir. Bu seçenek olmadan:

<span class="ci-msg">error: 'embeddinggemma-300m' is licensed under the Gemma Terms of Use (https://ai.google.dev/gemma/terms). Read the
terms and repeat with --accept-license to accept them.</span> (çıkış kodu `2`)

`--accept-license` kullanıldığında, indirme başlamadan önce kabul bilgisi denetim günlüğüne (`model.license-accepted`, gerçekleştiren `cli`,
lisans ve URL'si ile birlikte) yazılır.

### Yansılar ve çevrimdışı kurulum {#mirrors-and-offline-installation}

Varsayılan olarak dosyalar, modelin Hugging Face üzerindeki asıl deposundan alınır. Kurumsal ağlarda
`ContextIndex__Models__DownloadBaseUrl` ayarını, Hugging Face ile uyumlu bir yansıyı gösterecek şekilde yapılandırın (aynı yol düzeni:
`{base}/{organization}/{repository}/resolve/{revision}/{file}`). SHA-256 denetimi her iki durumda da uygulanır.

Ağ erişimi yoksa model dosyalarını (varsayılan model için `model.onnx` ve `tokenizer.json` dosyalarını)
`<data>/models/<model>` dizinine kopyalayın ve `contextindex models verify <model>` komutunu çalıştırın.

### Hatalar {#download-errors}

| Mesaj | Çıkış kodu | Neden ve çözüm |
|---|---|---|
| <span class="ci-msg">error: Unknown model '&lt;model&gt;'.</span> | `2` | Bir katalog kimliği değil. `contextindex models list` komutu katalog kimliklerini gösterir. |
| <span class="ci-msg">error: Checksum mismatch for &lt;file&gt;: expected &lt;sha256&gt;, got &lt;sha256&gt;.</span> | `2` | İndirme (veya yansı) farklı baytlar sağladı. Hiçbir şey kurulmadı; yeniden deneyin, yansıyı denetleyin. |
| <span class="ci-msg">error: &lt;file&gt; is larger than expected (…).</span> | `2` | Sunucu, kataloğun izin verdiğinden daha fazla veri gönderdi. Hiçbir şey kurulmadı. |
| `Unhandled exception. System.Net.Http.HttpRequestException: …` | diğer | İndirme sunucusuna bağlantı yok (çevrimdışı, proxy, güvenlik duvarı, yanlış yansı URL'si). Ağı denetleyin veya bir yansı ya da çevrimdışı kurulum kullanın. |

## models verify {#models-verify}

Kurulu bir modelin tüm dosyalarının mevcut olduğunu ve beklenen SHA-256 değerine sahip olduğunu denetler.

| Çıktı | Çıkış kodu |
|---|---|
| <span class="ci-msg">All model files are present and verified.</span> | `0` |
| <span class="ci-msg">&lt;file&gt; is missing in &lt;data&gt;/models/&lt;model&gt;.</span> | `1` |
| <span class="ci-msg">&lt;file&gt; has an unexpected checksum.</span> | `1` |
| <span class="ci-msg">Unknown catalog model; custom models are not verified.</span> | `1` |

## models delete {#models-delete}

Modelin `<data>/models` dizinindeki klasörünü siler.

| Çıktı | Çıkış kodu |
|---|---|
| <span class="ci-msg">Model '&lt;model&gt;' deleted. Its vectors are removed by maintenance once no profile uses it.</span> | `0` |
| <span class="ci-msg">Model '&lt;model&gt;' is not installed.</span> | `1` |
| <span class="ci-msg">error: Unknown model '&lt;model&gt;'.</span> | `2` |

Embedding profili silinen bir modeli kullanan projeler, model yeniden kurulana kadar (bir uyarıyla birlikte) anahtar kelime aramasına
döner. Saklanan vektörler, artık hiçbir embedding profili modeli kullanmayana kadar tutulur.

## Örnekler {#examples}

```bash
contextindex models                                        # list
contextindex models download                               # the default model (129 MB)
contextindex models download qwen3-embedding-0.6b
contextindex models download embeddinggemma-300m --accept-license
contextindex models verify multilingual-e5-small
```

Docker:

```bash
docker compose exec contextindex contextindex models download
```

## İlgili sayfalar {#related-pages}

- [Modeller ve Embedding'ler](../user-guide/models-and-embeddings.mdx): model seçimi, profiller ve embedding vektörlerinin yeniden oluşturulması.
- [Yerel yapay zekâ modelleri](../user-guide/local-ai-models): sohbet modelleri.
- [contextindex search](./search.md) ve [contextindex index](./index-command.md).

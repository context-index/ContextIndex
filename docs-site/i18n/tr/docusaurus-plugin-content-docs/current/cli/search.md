---
title: "contextindex search"
description: "Komut satırından dizinde arama: modlar, proje filtresi, sonuç sayısı, çıktı biçimi ve uyarılar."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

`contextindex search`, web uygulamasının arama sayfası ve `GET /api/v1/search` ile aynı aramayı doğrudan yerel dizinde çalıştırır.
Oturum açmadan bir terminalde veya betikte dizini kontrol etmek için kullanışlıdır.

```text
contextindex search <query> [--project <id>] [--mode hybrid|keyword|semantic] [--limit <n>] [--data <data-directory>]
```

| Bağımsız değişken / seçenek | Varsayılan | Etki |
|---|---|---|
| `<query>` | zorunlu | Arama metni. Birden fazla sözcük tek bir sorgu oluşturur (`search order status`, "order status" ifadesini arar); kabuk karakterlerini korumak için tırnak içine alın. |
| `--project <id>` | tüm projeler | Tek bir projede arama yapar. CLI her projeyi okur (yerel bir okuyucu olarak çalışır). |
| `--mode <mode>` | `hybrid` | `hybrid` (anahtar kelimeler ve embedding'ler birlikte), `keyword` (yalnızca tam metin) veya `semantic` (yalnızca embedding'ler). |
| `--limit <n>` | `10` | Yazdırılacak sonuç sayısı: ilk sayfanın boyutu; 1 … yapılandırılan en yüksek sayfa boyutu (*Ayarlar*, varsayılan `50`) aralığıyla sınırlandırılır. Sayı değilse: `10`. |

Yalnızca ilk sayfa yazdırılır; sayfalama seçeneği yoktur. Web uygulamasının ve API'nin filtreleri (türler, dal, yol öneki,
yalnızca onaylananlar, yalnızca commit edilenler) burada kullanılamaz.

## Çıktı {#output}

```text
4 result(s), mode keyword, 629 ms

[1.000] shop:docs/database/schema.sql:47-50  (keyword) sales.Customers
    BEGIN
        UPDATE sales.Orders SET Status = 'Closed' WHERE Id = @OrderId;
        SELECT Id, Status FROM sales.Orders WHERE Id = @OrderId;
    END;

[0.989] shop:docs/backend/Orders.cs:6-13  (keyword) Order
    [Table("Orders", Schema = "sales")]
    public sealed class Order
    …
```

- İlk satır: eşleşmelerin **toplam** sayısı (yalnızca yazdırılanların değil), **kullanılan** mod ve milisaniye cinsinden
  süre. Bir arama yeniden sıralama eklentisi seçiliyken satır `, reranked by <name>` ile veya yeniden sıralayıcı bu kez kullanılmadığında
  `, fused order (reranker <name>: <reason>)` (`timeout`, `failed`, `refused`, `invalid-output`) ile biter. Bkz.
  [Yeniden sıralama](../user-guide/search#reranking).
- Her sonuç: `[score] project:source/path:start-end  (matched by) title`, ardından alıntının dört boşlukla girintilenmiş en fazla
  **altı satırı** gelir. `source`, kaynak klasörün adıdır; `start-end` ise alıntının satır aralığıdır. `(matched by)` bölümü `keyword`,
  `semantic` veya her ikisi de metni bulduğunda `hybrid` olur.
- Uyarılar, sonuçlardan önce stderr akışına `warning: …` satırları olarak yazdırılır.

Kullanılan mod, istenen moddan farklı olabilir: aranan projeler için embedding bulunmadığında hibrit arama, anahtar kelime
aramasına döner.

## Uyarılar {#warnings}

| Uyarı (stderr) | Neden | Çözüm |
|---|---|---|
| <span class="ci-msg">warning: No readable projects match the request.</span> | Hiç proje yoktur veya `--project` seçeneğinde belirtilen kimlik mevcut değildir. | `contextindex projects list`. |
| <span class="ci-msg">warning: Embedding model '&lt;profile&gt;' is unavailable: Model files for '&lt;model&gt;' are not installed. Download them under Administration &gt; Embedding models or run 'contextindex models download &lt;model&gt;', or copy model.onnx, tokenizer.json into &lt;data&gt;/models/&lt;model&gt;.</span> | Projenin embedding modeli bu veri dizininde değildir. | [`contextindex models download`](./models.md), ardından bekleyen parçalar için embedding oluşturmak üzere [`contextindex index`](./index-command.md). |
| <span class="ci-msg">warning: Semantic search is unavailable for the selected projects; results are keyword-only.</span> | Hibrit modda yukarıdaki uyarının ardından gelir. | Yukarıdakiyle aynı. `semantic` modunda ise arama 0 sonuç döndürür. |

## Hatalar {#errors}

| Mesaj | Çıkış kodu | Neden |
|---|---|---|
| <span class="ci-msg">error: Usage: contextindex search &lt;query&gt; [--project id] [--mode hybrid\|keyword\|semantic]</span> | `2` | Sorgu yoktur. |
| <span class="ci-msg">error: Mode must be hybrid, keyword or semantic.</span> | `2` | `--mode` seçeneği için başka bir değer verilmiştir. |

Sonuç bulunmayan bir arama hata değildir: çıkış kodu `0` olur.

## Örnekler {#examples}

```bash
contextindex search "token validation"
contextindex search "order status" --project shop --mode keyword --limit 3
contextindex search "Kündigung Vertrag" --mode semantic        # multilingual embeddings
```

PowerShell farklı bir sözdizimi gerektirmez; sorguyu aynı şekilde tırnak içine alın.

## İlgili sayfalar {#related-pages}

- Kullanıcı kılavuzundaki [Ara](../user-guide/search.mdx) sayfası: modlar, filtreler ve sıralama.
- [Modeller ve Embedding'ler](../user-guide/models-and-embeddings.mdx).
- [contextindex index](./index-command.md) ve [contextindex models](./models.md).

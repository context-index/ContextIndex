---
title: "Uzak mod ve API anahtarları"
description: "contextindex komutunu bir API anahtarıyla çalışan bir sunucunun HTTP API'sine karşı çalıştırma: --server, CONTEXTINDEX_API_KEY, anahtar kapsamları, sunucuda anahtar oluşturma ve hangi komutların çalışan bir sunucu gerektirdiği."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

**Uzak modda** bir komut, veri dizini üzerinde kendisi çalışmak yerine çalışan bir ContextIndex sunucusunun HTTP API'sini çağırır. Bu
modu başka bir makineden, CI işlem hatlarından ve betiklerden ve çalışan bir sunucunun bellekte tuttuğu her şey için kullanın: yüklü
modellerin cihazları, sohbet çalışma zamanı, dizinleme çalışmaları, günlük deposu, oturum açma politikası, bildirim kanalları ve izleme.

```bash
export CONTEXTINDEX_SERVER=https://contextindex.example.org
export CONTEXTINDEX_API_KEY=cix_...            # or: --api-key-file ~/.config/contextindex/key
contextindex projects list
contextindex embedding hardware pin multilingual-e5-small gpu:nvidia-0
contextindex runs show 3f2c... --watch
```

## Modu seçme {#choosing-the-mode}

| Verdiğiniz | Mod |
|---|---|
| Hiçbir şey | **Yerel**: veri dizini (`--data`, `ContextIndex__DataDirectory` veya varsayılan) ve veritabanı. |
| `--server <url>` veya `CONTEXTINDEX_SERVER` | Uzak modu olan her komut için **uzak**. Yalnızca yerel komutlar (`migrate`, `backup`, `setup-admin`, `setup-token`, `service`, `mcp`, `info`, `version`, `support`) `CONTEXTINDEX_SERVER` değişkenini yok sayar ve `--server` seçeneğini reddeder. |

`--server` ve `--data` birbirini dışlar. Sunucu belirtilmeden çalıştırılan, yalnızca uzak modda çalışan bir komut şu mesajla durur:
<span class="ci-msg">error: '&lt;command&gt;' changes or reads the live state of a running server: pass --server &lt;url&gt; (or set
CONTEXTINDEX_SERVER) and an API key (CONTEXTINDEX_API_KEY or --api-key-file &lt;file&gt;).</span> Başvuru, her komutun modunu
gösterir: [komut başvurusu](./reference.mdx).

## API anahtarı {#the-api-key}

Anahtar **`CONTEXTINDEX_API_KEY`** değişkeninden veya **`--api-key-file <file>`** ile verilen bir dosyadan (dosya yalnızca anahtarı içerir)
alınır. Anahtarın kendisini alan bir seçenek bilinçli olarak yoktur: anahtar kabuk geçmişine ve işlem listesine düşerdi. Dosyayı
yalnızca sizin okuyabileceğiniz şekilde tutun (`chmod 600`). CLI anahtarı `Authorization: Bearer cix_…` olarak gönderir; anahtar içeren
istekler CSRF üst bilgisi gerektirmez.

Uzak komutların neler yapabileceğini anahtar belirler; bu, hiçbir zaman sahibinin web arayüzünde yapabileceklerinden fazla değildir:

| Kapsam | Uzak komutlar |
|---|---|
| `read` (her anahtarda) | `search`, `documents …`, `entities …`, `tables show`, `graph …`, `projects stats`, `projects structure`, `indexing status` |
| `write` | Ek olarak sahibin yönetimsel olmayan eylemleri: `projects show/update/enable/disable/folders/links/git`, `index`, `runs …`, `chat …`, `account …`, `alerts …`, `reports …`, `monitoring project/quality/usage` |
| `admin` | Ek olarak sistem yönetimi: `users …`, `permissions …`, `sign-in …`, `settings …`, `models …`, `embedding …`, `chat models …`, `monitoring …`, `logs …`, `audit …`, `notifications …`, `updates …`, `plugins …`, `projects add/remove`, diğer kullanıcılar için `api-keys create`. Yalnızca yöneticilerin anahtarları. |

Kapsamlar [Kimlik doğrulama](../http-api/authentication.md#key-scopes) sayfasında açıklanır. Reddedilen bir anahtar komutu `4` çıkış
koduyla sonlandırır:
<span class="ci-msg">error: Forbidden (403): … An API key needs the write scope for management and the admin scope for administration
(contextindex api-keys create --scope ...).</span>

## Anahtar oluşturma {#api-keys}

| Nerede | Nasıl |
|---|---|
| Web arayüzü | *API Erişimi* (hesap menünüz): ad, projeler, geçerlilik süresi ve **Erişim**: salt okunur, okuma ve yazma veya yönetim. |
| Sunucuda (yerel mod) | `contextindex api-keys create --name ci --user alice --scope write --expires-in-days 90`. Yerel mod, `reset-password` komutunun herhangi bir parolayı sıfırlayabilmesi gibi, mevcut herhangi bir kullanıcı için anahtar oluşturabilir: CLI aracını veri dizini üzerinde çalıştırabilen herkese zaten her konuda güvenilmektedir. Bu nedenle yerel mod üçünü de ister: `--user`, `--scope` ve `--expires-in-days` (veya `--no-expiry`). |
| Uzak | `contextindex api-keys create --name ci --scope write`, çağıran anahtarın kendi sahibi için bir anahtar oluşturur; `admin` kapsamıyla diğer kullanıcılar için de (`--user`), ancak hiçbir zaman çağıran anahtardan daha fazla kapsamla oluşturmaz. |

Gizli değer **bir kez**, standart çıktıda tek başına yazdırılır (geri kalanı standart hataya gider); böylece yakalanabilir:

```bash
contextindex api-keys create --name ci --user alice --scope write --expires-in-days 90 > ci.key
chmod 600 ci.key
contextindex projects list --server https://contextindex.example.org --api-key-file ci.key
```

`api-keys list` kimliği, öneki, sahibi, kapsamları, projeleri, geçerlilik süresini ve son kullanımı gösterir; `api-keys revoke <id or prefix>`
bir anahtarı hemen iptal eder. Her anahtar oluşturma ve iptal etme işlemi denetim günlüğündedir (kapsamlar, sahip ve geçerlilik süresiyle
`apikey.created`; `apikey.revoked`).

## İşlemi yapan kimdir {#actor}

| Mod | Denetim kaydında işlemi yapan | Kanal |
|---|---|---|
| Yerel | `cli:<operating-system user>` | `cli` |
| Uzak | API anahtarının sahibi (anahtar kimliğiyle birlikte) | `api` |

Durumu değiştiren her komut, web arayüzündeki aynı eylemle aynı denetim kaydını yazar; başvuru bunları komut başına listeler.

## Hatalar ve çıkış kodları {#errors}

Sunucunun sorun yanıtları, sunucunun mesajını ve bir doğrulama hatasının alanlarını içeren tek bir `error:` satırına dönüşür; örneğin
<span class="ci-msg">error: Validation failed. name: A name of 1-100 characters is required. (400)</span>. Çıkış kodları: reddedilen
istekler (`400`, `404`, `409`) için `2`, sunucuya ulaşılamadığında veya sunucu `5xx` ya da `429` yanıtı verdiğinde `3`, `401` ve `403`
için `4` ([tüm çıkış kodları](./index.md#exit-codes)).

## İlgili sayfalar {#related-pages}

- [CLI başvurusu](./index.md) ve [komut başvurusu](./reference.mdx).
- [Kimlik doğrulama](../http-api/authentication.md): oturumlar, API anahtarları, kapsamlar ve kim hangi uç noktayı çağırabilir.
- Kaynak koddaki `docs/CLI-API-PARITY.md`: web arayüzündeki her eylem, uç noktası ve komutuyla birlikte.

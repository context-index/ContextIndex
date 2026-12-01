---
title: "contextindex info ve version"
description: "contextindex info komutunun bir kurulum hakkında yazdırdığı bilgiler ve version komutunun iki biçimi."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

## info {#info}

`contextindex info` komutu, bu CLI çağrısının gördüğü kuruluma ait bilgileri standart çıktıya JSON olarak yazdırır. CLI, MCP sunucusu ve web uygulaması
birbiriyle çelişiyor gibi göründüğünde çalıştırılacak ilk komuttur: CLI tarafından gerçekte hangi veri dizininin ve hangi veritabanının
kullanıldığını gösterir.

```text
contextindex info [--json] [--data <data-directory>]
```

Tek biçim JSON'dır; bunu açıkça belirtmek için `--json` seçeneği verilebilir (bu seçeneği ileten betikler çalışmaya devam eder). Tüm özellik adları
camelCase biçimindedir.

```json
{
  "version": "0.9.0-dev+4be403cf29bb",
  "channel": "dev",
  "commit": "4be403cf29bb1f767a1f6c7edcdb452a9f5295aa",
  "buildTime": "2026-11-22T20:41:12Z",
  "buildTimeApproximate": true,
  "runtime": ".NET 11.0.0",
  "runtimeIdentifier": "linux-x64",
  "pluginApi": 1,
  "dataDirectory": "/home/ada/.local/share/contextindex",
  "database": "Sqlite",
  "databaseSource": "default",
  "connection": "Data Source=/home/ada/.local/share/contextindex/contextindex.db;Foreign Keys=True",
  "projects": 1,
  "models": [
    { "id": "multilingual-e5-small", "displayName": "multilingual-e5-small (int8, 384 dimensions)", "installed": true },
    { "id": "multilingual-e5-small-fp16", "displayName": "multilingual-e5-small (fp16, 384 dimensions, GPU)", "installed": false }
  ]
}
```

(`models` listesi burada kısaltılmıştır; katalogdaki her model için bir kayıt içerir.)

| Alan | Anlamı |
|---|---|
| `version` | Olduğu gibi yazılan ürün sürümü (geliştirme sürümündeki `+` karakteri artık `\u002B` biçiminde kaçışlanmaz). |
| `channel` | `stable`, `prerelease` veya `dev` (geliştirme derlemesi). |
| `commit` | Derlemenin oluşturulduğu Git commit'i. |
| `buildTime` | Derlemenin oluşturulduğu zaman (UTC, ISO 8601). |
| `buildTimeApproximate` | Derleme sırasında zaman kaydedilmediğinde ve `buildTime` değeri derleme dosyasının zamanı olduğunda `true` olur (geliştirme derlemeleri); bu durumda `contextindex version` komutu `(file time)` yazdırır. |
| `runtime` | .NET çalışma zamanı, örneğin `.NET 11.0.0`. |
| `runtimeIdentifier` | Derlemenin çalışma zamanı tanımlayıcısı: `win-x64`, `linux-x64`, `linux-arm64`, `osx-arm64`, … |
| `pluginApi` | Eklentilerin uyumluluğunun denetlendiği eklenti API'sinin sürümü. |
| `dataDirectory` | Kullanılan veri dizini (bkz. [veri dizini](./index.md#the-data-directory)). |
| `database` | `Sqlite` veya `PostgreSql`. |
| `databaseSource` | Seçimin kaynağı: `configuration` (ortam değişkenleri), `database.json` (ilk çalıştırma kurulumu veya *Yönetim → Veritabanı* tarafından kaydedilen) veya `default` (veri dizininde SQLite). |
| `connection` | Parolası **gizlenmiş** yönetim veritabanı bağlantı dizesi. |
| `projects` | Proje sayısı. |
| `models` | Katalogdaki her embedding modeli; `id` ve `displayName` değerleriyle birlikte, bu veri dizininde kurulu olup olmadığını belirten `installed` bilgisi. |

`buildTime` ile `pluginApi` arasındaki alanlar, `contextindex version` komutunun yazdırdığı bilgilerdir; dolayısıyla tek başına `info` komutu bir hata
raporunda kurulumu tanımlar. Önceki sürümler bu alanları içermiyor, `"installed"` yanında `"Id"` yazıyor ve sürümdeki `+` karakterini kaçışlı biçimde yazıyordu.

`info` komutu açabileceği bir veritabanına ihtiyaç duyar: güncel olmayan bir şemayla karşılaştığında [şema mesajını](./index.md#schema-rules) göstererek durur; bu durumda
`contextindex migrate status` komutunu kullanın.

:::tip[Web uygulamasıyla karşılaştırın]

`info` komutunu, denetlediğiniz süreçle aynı ortamda çalıştırın; örneğin MCP istemcisinin yapılandırmasındaki
değişkenlerle veya kapsayıcının içinde (`docker compose exec contextindex contextindex info`). `dataDirectory` veya `connection` değerleri
web uygulamasındaki *Yönetim → Veritabanı* bölümündekilerden farklıysa CLI veya MCP sunucusu başka veriler üzerinde çalışıyordur.

:::

## version {#version}

```text
contextindex version
contextindex --version
```

`contextindex version` komutu üç satır yazdırır:

```text
ContextIndex 0.9.0-dev+4be403cf29bb (dev, commit 4be403cf29bb, built 2026-11-22T20:41:12Z (file time))
Runtime: .NET 11.0.0 (win-x64)
Plugin API: 1
```

- Satır 1: sürüm, kanal, kısa commit kimliği ve derleme zamanı. `(file time)` ifadesi, derleme sırasında zaman kaydedilmediği için
  derleme zamanı olarak derleme dosyasının zamanının kullanıldığı anlamına gelir (geliştirme derlemeleri).
- `Runtime`: .NET çalışma zamanı ve derlemenin çalışma zamanı tanımlayıcısı.
- `Plugin API`: eklentilerin uyumluluğunun denetlendiği eklenti API'sinin sürümü.

`contextindex --version` (komut olmadan), betiklerde kullanılmak üzere **yalnızca sürüm numarasını** yazdırır:

```text
0.9.0-dev+4be403cf29bb
```

İkisi de veri dizinine veya veritabanına ihtiyaç duymaz; her ikisi de `0` çıkış koduyla sonlanır. Sürüm, bir kurulumun her bölümünde aynıdır:
web uygulaması, HTTP API, her iki MCP aktarımı ve CLI aynı değeri bildirir.

## İlgili sayfalar {#related-pages}

- [CLI başvurusu](./index.md): yapılandırma, veri dizini ve veritabanı.
- [contextindex migrate](./migrate.md): şema durumu.
- [Güncellemeler](../administration/updates.mdx): yeni sürümler.

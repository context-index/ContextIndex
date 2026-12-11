---
title: "Geliştirici kılavuzu"
description: "ContextIndex'i derleyin, çalıştırın, test edin ve genişletin: yeni bir geliştirici olarak nereden başlayacağınız, bu kılavuzun sayfaları ve docs/ içindeki eski geliştirici notlarının nereye taşındığı."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Geliştirici kılavuzu, ContextIndex'i derleyen, değiştiren, test eden veya yayımlayan kişiler içindir. Kullanıcılar ve
yöneticiler, kendileriyle ilgili konuları [kullanıcı kılavuzunda](../user-guide/index.md) ve [Yönetim](../administration/index.md) bölümünde bulabilir; başvuru bölümleri
([CLI](../cli/index.md), [MCP](../mcp/index.md), [HTTP API](../http-api/index.md)) her iki gruba da yöneliktir.

## Nereden başlamalı {#where-to-start}

1. **[Visual Studio'dan çalıştırma](developer-guide/visual-studio)**: yeni klonlanmış bir depodan çalışan bir ContextIndex'e, başlatılabilir projeler, portlar, veri
   dizini, Debug ve Release.
2. **[Mimari](./architecture.md)**: projeler ve bağımlılıkları, depolama yönlendirmesi, dizinleme işlem hattı, sohbet çalışma zamanı,
   MCP, API ve eklenti barındırıcısı.
3. **[Testler](./testing.md)**: dört test paketi, isteğe bağlı etkinleştirme değişkenleri ve kararsız test politikası.
4. **[Katkıda bulunma ve sürümler](./contributing.md)**: lisans ve katkıda bulunan sözleşmesi, iş akışı, sürümleme ve Release işlem hattı.

## Bu kılavuzun sayfaları {#pages}

| Sayfa | Şu durumlarda okuyun … |
|---|---|
| [Visual Studio'dan çalıştırma](developer-guide/visual-studio) | çözümü kurarken, web uygulamasını, Aspire AppHost'u, CLI'ı veya test kimlik sağlayıcısını başlatırken. |
| [Mimari](./architecture.md) | kodun yapısını anlamanız gerektiğinde: modüller, barındırıcılar, arka plan hizmetleri, depolama, işlem hattı, arama ve graf, sohbet, MCP, eklentiler, bildirimler. |
| [Analizciler ve diller](./analyzers.md) | bir analizci üzerinde çalışırken veya ContextIndex'in bir dilden neleri çıkardığını öğrenmeniz gerektiğinde. |
| [Testler](./testing.md) | testleri çalıştırırken, yazarken veya testlerde hata ayıklarken ya da isteğe bağlı test paketleri için PostgreSQL'i, modelleri veya GPU'yu yapılandırırken. |
| [Veritabanı geçişleri](./database-migrations.md) | yönetim şemasını (EF Core, her iki sağlayıcı) veya bilgi şemasını değiştirirken. |
| [İstemci aracı eşitleme protokolü](./client-agent-protocol.md) | istemci aracı veya sunucu tarafı üzerinde çalışırken: oturumlar, bildirimler, paketler, sürdürülebilir yüklemeler, devralma, kotalar, temizlik. |
| [Yerelleştirme](./localization.md) | bir arayüz metnini, dili veya sağdan sola davranışını eklerken ya da değiştirirken. |
| [Tasarım sistemi](./design-system.md) | arayüz bileşenleri oluştururken veya değiştirirken: token'lar, bileşenler, temalar, Content Security Policy. |
| [Belgeler ve ekran görüntüleri](./documentation.md) | bu sitenin sayfalarını yazarken veya ekran görüntülerini ve README görsellerini yeniden oluştururken. |
| [Katkıda bulunma ve sürümler](./contributing.md) | bir çekme isteği açarken, katkıda bulunan sözleşmesini imzalarken veya beta ya da kararlı bir sürüm yayımlarken. |

## `docs/` içindeki eski notlar nereye taşındı {#former-notes}

Daha önce depo kökündeki `docs/` dizininde bulunan Markdown notları bu siteye taşındı. Kodun, betiklerin, testlerin veya
ürün metinlerinin hâlâ başvurduğu dosyalar tek satırlık yönlendirmeler olarak tutuluyor; diğerleri kaldırıldı.

| Eski dosya | Şimdi |
|---|---|
| `ARCHITECTURE.md`, `GRAPH.md` (iç işleyiş) | [Mimari](./architecture.md) |
| `ANALYZERS.md` | [Analizciler ve diller](./analyzers.md) |
| `LOCALIZATION.md` | [Yerelleştirme](./localization.md) |
| `design-system.md` | [Tasarım sistemi](./design-system.md) |
| `RELEASING.md`, `VERSIONING.md` | [Katkıda bulunma ve sürümler](./contributing.md) |
| `UPGRADING.md` dosyasının "Adding a schema change" bölümü, `DATABASE.md` dosyasının geçiş bölümleri | [Veritabanı geçişleri](./database-migrations.md) |
| `SECURITY.md` dosyasının güvenlik testi kapsamı | [Testler](./testing.md#security-regression-tests) |
| `NOTIFICATIONS.md` dosyasının "For developers" bölümü | [Mimari: geliştiriciler için bildirimler](./architecture.md#notifications-for-developers) |
| `MCP.md` | [MCP](../mcp/index.md), [Araç başvurusu](../mcp/tools.md), [Uzak MCP](../mcp/remote-mcp.md), [`contextindex mcp`](../cli/mcp.md) |
| `API.md` | [HTTP API](../http-api/index.md) ve bir örneğin `/api/docs` yolundaki başvuru belgeleri |
| `UPGRADING.md`, `DEPLOYMENT.md` | [Kurulum](../installation/index.md) ve [Yükseltme](../installation/upgrading.md); [`migrate`](../cli/migrate.md) ve [`backup`](../cli/backup.md) bölümlerindeki komutlar |
| `CONFIGURATION.md`, `DATABASE.md`, `SECURITY.md`, `OBSERVABILITY.md`, `NOTIFICATIONS.md`, `UPDATES.md`, `PLUGINS.md` dosyasının yönetici bölümleri | [Yönetim](../administration/index.md) |
| `CHAT.md`, `EMBEDDINGS.md`, `GRAPH.md` dosyasının kullanıcı arayüzü bölümü | [Kullanıcı kılavuzu](../user-guide/index.md): [Yapay zekâ sohbeti](../user-guide/ai-chat.mdx), [Yerel yapay zekâ modelleri](user-guide/local-ai-models), [Modeller ve Embedding'ler](../user-guide/models-and-embeddings.mdx), [Graf gezgini](../user-guide/graph-explorer.mdx) |

`docs/brand` (logolar) ve `docs/images/showcase` (README görselleri) oldukları yerde kalıyor.

## İlgili sayfalar {#related-pages}

- [Başlangıç](../getting-started/index.md)
- [CLI başvurusu](../cli/index.md)
- [Sorun giderme](../troubleshooting/index.md)

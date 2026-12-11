---
title: Örnek projeler
description: Bu belgelerin ekran görüntülerinde yer alan herkese açık projeler, lisansları ve bağlantıları.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Bu belgelerin ekran görüntüleri, ContextIndex'in gerçek kod üzerinde çalışmasını gösterir. Bunun için herkese açık altı proje,
yayımlandıkları hâliyle, sabit bir sürümde dizinlenir. Bunlar **yalnızca örnektir**: ContextIndex'in bu projelerle veya yazarlarıyla
bir bağlantısı yoktur; bu projeler veya yazarları ContextIndex'i onaylamaz veya desteklemez. Projelerin adları ve kodları ilgili sahiplerine aittir.

| Proje | Gösterilen sürüm | Lisans | Kaynak | Açıklama |
|---|---|---|---|---|
| eShop | commit `ab10e4c` | MIT | [github.com/dotnet/eShop](https://github.com/dotnet/eShop) | .NET Aspire üzerinde mikroservislerle oluşturulmuş, çevrimiçi mağaza için referans .NET uygulaması. |
| OpenIddict | `7.9.0` | Apache-2.0 | [github.com/openiddict/openiddict-core](https://github.com/openiddict/openiddict-core) | ASP.NET Core için OpenID Connect sunucu ve istemci yığını. |
| MudBlazor | `v9.14.0` | MIT | [github.com/MudBlazor/MudBlazor](https://github.com/MudBlazor/MudBlazor) | Blazor için Material Design bileşen kitaplığı. |
| Spring PetClinic | commit `500158f` | Apache-2.0 | [github.com/spring-projects/spring-petclinic](https://github.com/spring-projects/spring-petclinic) | Veteriner kliniği için örnek Spring Boot uygulaması. |
| FastAPI | `0.165.0` | MIT | [github.com/fastapi/fastapi](https://github.com/fastapi/fastapi) | Tür ipuçlarıyla API geliştirmek için Python web çatısı. |
| Gin | `v1.12.0` | MIT | [github.com/gin-gonic/gin](https://github.com/gin-gonic/gin) | Go ile yazılmış HTTP web çatısı. |

## Ekran görüntüleri nasıl oluşturulur {#how-the-screenshots-are-made}

Ekran görüntüleri, arayüz taslaklarından değil, gerçek uygulamadan alınır. Depodaki bir oluşturucu (`tools/showcase`, `docs`
senaryosu), bu projeleri yukarıdaki sürümlerde klonlar, ContextIndex'i yeni bir veri diziniyle başlatır, projeleri dizinler, ekran
görüntülerini açık temada (Dark Mode sayfasında koyu temada da) ve her dilde alır ve bunları bu siteye yazar. Projeler değiştirilmez ve yeniden dağıtılmaz:
geçici bir klondan okunur ve ekran görüntüleri yalnızca ContextIndex'in bu projeler hakkında gösterdiklerini içerir (dosya
adları, kısa alıntılar, sayısal veriler).

Ekran görüntülerini yeniden oluşturmak için [Belgeler ve ekran görüntüleri](../developer-guide/documentation) sayfasına bakın.

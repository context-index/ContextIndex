---
title: Projets d'exemple
description: Les projets publics qui apparaissent dans les captures d'écran de cette documentation, avec leurs licences et leurs liens.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Les captures d'écran de cette documentation montrent ContextIndex à l'œuvre sur du code réel. Pour cela, six projets publics sont indexés
tels qu'ils sont publiés, à une version fixe. Ils servent **uniquement d'exemples** : ContextIndex n'est pas affilié à ces projets ou à leurs auteurs,
ni approuvé ou parrainé par eux. Leurs noms et leur code appartiennent à leurs propriétaires respectifs.

| Projet | Version présentée | Licence | Source | Présentation |
|---|---|---|---|---|
| eShop | commit `ab10e4c` | MIT | [github.com/dotnet/eShop](https://github.com/dotnet/eShop) | Application .NET de référence pour une boutique en ligne, basée sur .NET Aspire avec des microservices. |
| OpenIddict | `7.9.0` | Apache-2.0 | [github.com/openiddict/openiddict-core](https://github.com/openiddict/openiddict-core) | Pile serveur et client OpenID Connect pour ASP.NET Core. |
| MudBlazor | `v9.14.0` | MIT | [github.com/MudBlazor/MudBlazor](https://github.com/MudBlazor/MudBlazor) | Bibliothèque de composants Material Design pour Blazor. |
| Spring PetClinic | commit `500158f` | Apache-2.0 | [github.com/spring-projects/spring-petclinic](https://github.com/spring-projects/spring-petclinic) | Exemple d'application Spring Boot pour une clinique vétérinaire. |
| FastAPI | `0.165.0` | MIT | [github.com/fastapi/fastapi](https://github.com/fastapi/fastapi) | Framework web Python pour créer des API avec des annotations de type. |
| Gin | `v1.12.0` | MIT | [github.com/gin-gonic/gin](https://github.com/gin-gonic/gin) | Framework web HTTP écrit en Go. |

## Comment les captures d'écran sont réalisées {#how-the-screenshots-are-made}

Les captures d'écran proviennent de l'application réelle, et non de maquettes. Un générateur dans le dépôt (`tools/showcase`, scénario
`docs`) clone ces projets aux versions indiquées ci-dessus, démarre ContextIndex avec un nouveau répertoire de données, les indexe, réalise les
captures d'écran dans le thème clair (la page Dark Mode également dans le thème sombre), dans toutes les langues, puis les enregistre
sur ce site. Les projets ne sont ni modifiés ni
redistribués : ils sont lus à partir d'un clone temporaire, et les captures d'écran montrent uniquement ce que ContextIndex affiche à leur sujet (noms
de fichiers, courts extraits, données chiffrées).

Pour reproduire les captures d'écran, consultez [Documentation et captures d'écran](../developer-guide/documentation).

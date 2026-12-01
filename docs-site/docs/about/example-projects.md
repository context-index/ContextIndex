---
title: Example projects
description: The public projects that appear in the screenshots of this documentation, with their licenses and links.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

The screenshots of this documentation show ContextIndex working on real code. For this, six public projects are indexed as
they are published, at a fixed version. They are **examples only**: ContextIndex is not affiliated with, endorsed by or sponsored by
these projects or their authors. Their names and code belong to their respective owners.

| Project | Version shown | License | Source | What it is |
|---|---|---|---|---|
| eShop | commit `ab10e4c` | MIT | [github.com/dotnet/eShop](https://github.com/dotnet/eShop) | Reference .NET application of an online shop, built on .NET Aspire with microservices. |
| OpenIddict | `7.9.0` | Apache-2.0 | [github.com/openiddict/openiddict-core](https://github.com/openiddict/openiddict-core) | OpenID Connect server and client stack for ASP.NET Core. |
| MudBlazor | `v9.14.0` | MIT | [github.com/MudBlazor/MudBlazor](https://github.com/MudBlazor/MudBlazor) | Material Design component library for Blazor. |
| Spring PetClinic | commit `500158f` | Apache-2.0 | [github.com/spring-projects/spring-petclinic](https://github.com/spring-projects/spring-petclinic) | Sample Spring Boot application of a veterinary clinic. |
| FastAPI | `0.165.0` | MIT | [github.com/fastapi/fastapi](https://github.com/fastapi/fastapi) | Python web framework for building APIs with type hints. |
| Gin | `v1.12.0` | MIT | [github.com/gin-gonic/gin](https://github.com/gin-gonic/gin) | HTTP web framework written in Go. |

## How the screenshots are made {#how-the-screenshots-are-made}

The screenshots come from the real application, not from mock-ups. A generator in the repository (`tools/showcase`, scenario
`docs`) clones these projects at the versions above, starts ContextIndex with a fresh data directory, indexes them, takes the
screenshots in the light theme (the Dark Mode page also in the dark theme), in every language, and writes them to this site. The projects are not modified and not
redistributed: they are read from a temporary clone, and the screenshots only show what ContextIndex displays about them (file
names, short excerpts, figures).

To reproduce the screenshots, see [Documentation and screenshots](../developer-guide/documentation).

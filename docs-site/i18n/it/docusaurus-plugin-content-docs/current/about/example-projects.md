---
title: Progetti di esempio
description: I progetti pubblici che compaiono nelle schermate di questa documentazione, con le rispettive licenze e i relativi link.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Le schermate di questa documentazione mostrano ContextIndex al lavoro su codice reale. A questo scopo vengono indicizzati sei progetti pubblici,
così come sono pubblicati, a una versione fissa. Sono **solo esempi**: ContextIndex non è affiliato a questi progetti o ai loro autori,
né riceve da loro approvazione o sponsorizzazione. I nomi e il codice appartengono ai rispettivi proprietari.

| Progetto | Versione mostrata | Licenza | Sorgente | Descrizione |
|---|---|---|---|---|
| eShop | commit `ab10e4c` | MIT | [github.com/dotnet/eShop](https://github.com/dotnet/eShop) | Applicazione .NET di riferimento per un negozio online, basata su .NET Aspire con microservizi. |
| OpenIddict | `7.9.0` | Apache-2.0 | [github.com/openiddict/openiddict-core](https://github.com/openiddict/openiddict-core) | Stack server e client OpenID Connect per ASP.NET Core. |
| MudBlazor | `v9.14.0` | MIT | [github.com/MudBlazor/MudBlazor](https://github.com/MudBlazor/MudBlazor) | Libreria di componenti Material Design per Blazor. |
| Spring PetClinic | commit `500158f` | Apache-2.0 | [github.com/spring-projects/spring-petclinic](https://github.com/spring-projects/spring-petclinic) | Applicazione di esempio Spring Boot per una clinica veterinaria. |
| FastAPI | `0.165.0` | MIT | [github.com/fastapi/fastapi](https://github.com/fastapi/fastapi) | Framework web Python per creare API con annotazioni di tipo. |
| Gin | `v1.12.0` | MIT | [github.com/gin-gonic/gin](https://github.com/gin-gonic/gin) | Framework web HTTP scritto in Go. |

## Come vengono realizzate le schermate {#how-the-screenshots-are-made}

Le schermate provengono dall'applicazione reale, non da mockup. Un generatore nel repository (`tools/showcase`, scenario
`docs`) clona questi progetti alle versioni indicate sopra, avvia ContextIndex con una nuova directory dei dati, li indicizza, acquisisce le
schermate nel tema chiaro (la pagina Dark Mode anche nel tema scuro), in tutte le lingue, e le salva in questo sito. I progetti non
vengono modificati né
ridistribuiti: vengono letti da un clone temporaneo e le schermate mostrano solo ciò che ContextIndex visualizza al riguardo (nomi
dei file, brevi estratti, dati numerici).

Per riprodurre le schermate, consulta [Documentazione e schermate](../developer-guide/documentation).

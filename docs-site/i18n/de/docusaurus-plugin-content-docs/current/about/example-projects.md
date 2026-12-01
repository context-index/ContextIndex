---
title: Beispielprojekte
description: Die öffentlichen Projekte, die in den Screenshots dieser Dokumentation erscheinen, mit ihren Lizenzen und Links.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Die Screenshots dieser Dokumentation zeigen ContextIndex bei der Arbeit mit echtem Code. Dafür werden sechs öffentliche Projekte
in ihrer veröffentlichten Form und in einer festgelegten Version indiziert. Diese dienen **nur als Beispiele**: ContextIndex ist mit
diesen Projekten oder ihren Autoren weder verbunden noch wird es von ihnen empfohlen oder gesponsert. Die Namen und der Code der Projekte gehören den jeweiligen Eigentümern.

| Projekt | Gezeigte Version | Lizenz | Quelle | Beschreibung |
|---|---|---|---|---|
| eShop | Commit `ab10e4c` | MIT | [github.com/dotnet/eShop](https://github.com/dotnet/eShop) | .NET-Referenzanwendung für einen Onlineshop, basierend auf .NET Aspire mit Microservices. |
| OpenIddict | `7.9.0` | Apache-2.0 | [github.com/openiddict/openiddict-core](https://github.com/openiddict/openiddict-core) | OpenID-Connect-Server- und Client-Stack für ASP.NET Core. |
| MudBlazor | `v9.14.0` | MIT | [github.com/MudBlazor/MudBlazor](https://github.com/MudBlazor/MudBlazor) | Material-Design-Komponentenbibliothek für Blazor. |
| Spring PetClinic | Commit `500158f` | Apache-2.0 | [github.com/spring-projects/spring-petclinic](https://github.com/spring-projects/spring-petclinic) | Spring-Boot-Beispielanwendung für eine Tierklinik. |
| FastAPI | `0.165.0` | MIT | [github.com/fastapi/fastapi](https://github.com/fastapi/fastapi) | Python-Webframework zum Erstellen von APIs mit Typhinweisen. |
| Gin | `v1.12.0` | MIT | [github.com/gin-gonic/gin](https://github.com/gin-gonic/gin) | In Go geschriebenes HTTP-Webframework. |

## So entstehen die Screenshots {#how-the-screenshots-are-made}

Die Screenshots stammen aus der tatsächlichen Anwendung, nicht aus Mock-ups. Ein Generator im Repository (`tools/showcase`, Szenario
`docs`) klont diese Projekte in den oben angegebenen Versionen, startet ContextIndex mit einem neuen Datenverzeichnis, indiziert die Projekte,
erstellt die Screenshots im hellen Design (die Seite Dark Mode auch im dunklen Design) in jeder Sprache und schreibt sie auf diese Website. Die Projekte werden weder verändert noch
weiterverbreitet: Der Generator liest sie aus einem temporären Klon, und die Screenshots zeigen nur, was ContextIndex über sie anzeigt (Dateinamen,
kurze Auszüge, Zahlen).

Wie du die Screenshots reproduzierst, erfährst du unter [Dokumentation und Screenshots](../developer-guide/documentation).

---
title: Proyectos de ejemplo
description: Los proyectos públicos que aparecen en las capturas de pantalla de esta documentación, con sus licencias y enlaces.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Las capturas de pantalla de esta documentación muestran ContextIndex trabajando con código real. Para ello, se indexan seis proyectos públicos tal
como se publican, en una versión fija. Son **solo ejemplos**: ContextIndex no está afiliado a
estos proyectos ni a sus autores, ni cuenta con su aval o patrocinio. Sus nombres y su código pertenecen a sus respectivos propietarios.

| Proyecto | Versión mostrada | Licencia | Origen | Qué es |
|---|---|---|---|---|
| eShop | commit `ab10e4c` | MIT | [github.com/dotnet/eShop](https://github.com/dotnet/eShop) | Aplicación .NET de referencia de una tienda en línea, basada en .NET Aspire con microservicios. |
| OpenIddict | `7.9.0` | Apache-2.0 | [github.com/openiddict/openiddict-core](https://github.com/openiddict/openiddict-core) | Pila de servidor y cliente OpenID Connect para ASP.NET Core. |
| MudBlazor | `v9.14.0` | MIT | [github.com/MudBlazor/MudBlazor](https://github.com/MudBlazor/MudBlazor) | Biblioteca de componentes Material Design para Blazor. |
| Spring PetClinic | commit `500158f` | Apache-2.0 | [github.com/spring-projects/spring-petclinic](https://github.com/spring-projects/spring-petclinic) | Aplicación de ejemplo de una clínica veterinaria con Spring Boot. |
| FastAPI | `0.165.0` | MIT | [github.com/fastapi/fastapi](https://github.com/fastapi/fastapi) | Framework web de Python para crear API con anotaciones de tipo. |
| Gin | `v1.12.0` | MIT | [github.com/gin-gonic/gin](https://github.com/gin-gonic/gin) | Framework web HTTP escrito en Go. |

## Cómo se crean las capturas de pantalla {#how-the-screenshots-are-made}

Las capturas de pantalla proceden de la aplicación real, no de maquetas. Un generador del repositorio (`tools/showcase`, escenario
`docs`) clona estos proyectos en las versiones indicadas, inicia ContextIndex con un directorio de datos nuevo, los indexa, toma las
capturas de pantalla en el tema claro (la página de Dark Mode también en el tema oscuro), en todos los idiomas, y las guarda en este sitio. Los proyectos no se modifican ni se
redistribuyen: se leen desde un clon temporal y las capturas de pantalla solo muestran lo que ContextIndex presenta sobre ellos (nombres de
archivo, extractos breves, cifras).

Para reproducir las capturas de pantalla, consulte [Documentación y capturas de pantalla](../developer-guide/documentation).

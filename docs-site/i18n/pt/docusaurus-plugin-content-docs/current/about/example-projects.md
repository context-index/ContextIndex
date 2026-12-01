---
title: Projetos de exemplo
description: Os projetos públicos que aparecem nas capturas de ecrã desta documentação, com as respetivas licenças e ligações.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

As capturas de ecrã desta documentação mostram o ContextIndex a trabalhar com código real. Para este efeito, são indexados seis projetos públicos tal como
são publicados, numa versão fixa. São **apenas exemplos**: o ContextIndex não está associado a estes projetos ou aos seus autores, nem é apoiado ou patrocinado
por eles. Os nomes e o código pertencem aos respetivos proprietários.

| Projeto | Versão apresentada | Licença | Origem | O que é |
|---|---|---|---|---|
| eShop | commit `ab10e4c` | MIT | [github.com/dotnet/eShop](https://github.com/dotnet/eShop) | Aplicação .NET de referência de uma loja online, desenvolvida com .NET Aspire e microserviços. |
| OpenIddict | `7.9.0` | Apache-2.0 | [github.com/openiddict/openiddict-core](https://github.com/openiddict/openiddict-core) | Conjunto de componentes de servidor e cliente OpenID Connect para ASP.NET Core. |
| MudBlazor | `v9.14.0` | MIT | [github.com/MudBlazor/MudBlazor](https://github.com/MudBlazor/MudBlazor) | Biblioteca de componentes Material Design para Blazor. |
| Spring PetClinic | commit `500158f` | Apache-2.0 | [github.com/spring-projects/spring-petclinic](https://github.com/spring-projects/spring-petclinic) | Aplicação de exemplo em Spring Boot de uma clínica veterinária. |
| FastAPI | `0.165.0` | MIT | [github.com/fastapi/fastapi](https://github.com/fastapi/fastapi) | Framework web em Python para criar APIs com anotações de tipo. |
| Gin | `v1.12.0` | MIT | [github.com/gin-gonic/gin](https://github.com/gin-gonic/gin) | Framework web HTTP escrito em Go. |

## Como são feitas as capturas de ecrã {#how-the-screenshots-are-made}

As capturas de ecrã provêm da aplicação real, não de maquetes. Um gerador no repositório (`tools/showcase`, cenário
`docs`) clona estes projetos nas versões acima, inicia o ContextIndex com um novo diretório de dados, indexa-os, faz as
capturas de ecrã no tema claro (a página Dark Mode também no tema escuro), em todos os idiomas, e guarda-as neste site. Os projetos não são modificados nem
redistribuídos: são lidos a partir de um clone temporário, e as capturas de ecrã mostram apenas o que o ContextIndex apresenta sobre eles (nomes de
ficheiros, excertos curtos, números).

Para reproduzir as capturas de ecrã, consulte [Documentação e capturas de ecrã](../developer-guide/documentation).

---
title: "Primeiros passos"
description: "Comece aqui: o que faz o ContextIndex, os requisitos da sua máquina e o percurso desde a transferência até à primeira pesquisa e à ligação do primeiro agente de programação."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Esta secção conduz à instalação funcional a partir do zero: um projeto está indexado, já efetuou uma pesquisa e o seu agente de programação
consulta o ContextIndex em vez de ler os seus ficheiros um a um.

## O percurso {#the-path}

| Passo | Página | Tempo |
|---|---|---|
| 1. Compreender o que é o ContextIndex e o que faz com os seus ficheiros | [O que é o ContextIndex?](./getting-started/what-is-contextindex) | 3 minutos |
| 2. Verificar se a sua máquina é adequada | [Requisitos do sistema](./getting-started/system-requirements) | 2 minutos |
| 3. Transferir, iniciar, criar o administrador, indexar um projeto, pesquisar, ligar um agente | [Início rápido](./getting-started/quick-start) | 5 a 10 minutos mais a indexação |
| 4. A página de configuração em detalhe: SQLite ou PostgreSQL, o token de configuração | [Configuração inicial](./getting-started/first-run-setup) | quando necessário |
| 5. Conhecer os termos usados em toda a documentação: projetos, pastas de origem, fragmentos, embeddings, entidades | [Conceitos e glossário](./getting-started/concepts) | 5 minutos |

## Qual a instalação? {#which-installation}

| Situação | Instalação | Base de dados |
|---|---|---|
| O seu próprio PC com Windows | [Windows](./installation/windows) | [SQLite](./installation/sqlite) (predefinição) |
| A sua própria estação de trabalho Linux | [Linux](./installation/linux) | SQLite |
| Um Mac com Apple Silicon | [macOS](./installation/macos) | SQLite |
| Contentores ou um teste rápido sem instalar nada | [Docker](./installation/docker) | SQLite ou PostgreSQL com a sobreposição |
| Um servidor para uma equipa | [Linux](./installation/linux) ou [Docker](./installation/docker), modo Central | [PostgreSQL com pgvector](./installation/postgresql) |

Todas as instalações oferecem as mesmas funcionalidades. Apenas a aceleração por GPU do Chat de IA local depende da plataforma (Windows e Linux em
x64; consulte [Requisitos do sistema](./getting-started/system-requirements#gpu-optional)).

## Após o arranque {#after-the-start}

- [O guia do utilizador](./user-guide) explica cada ecrã da interface web.
- [Administração e configuração](./administration) abrange utilizadores, início de sessão, bases de dados, definições e segurança.
- [Resolução de problemas](./troubleshooting) apresenta os problemas por mensagem e sintoma.

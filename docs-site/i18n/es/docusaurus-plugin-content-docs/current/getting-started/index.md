---
title: "Primeros pasos"
description: "Empiece aquí: qué hace ContextIndex, qué necesita su equipo y cómo pasar de la descarga a la primera búsqueda y al primer agente de programación conectado."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Esta sección le guía desde cero hasta una instalación operativa: un proyecto ya está indexado, usted ha realizado búsquedas en él y su agente de programación
consulta ContextIndex en lugar de leer sus archivos uno a uno.

## El recorrido {#the-path}

| Paso | Página | Hora |
|---|---|---|
| 1. Entienda qué es ContextIndex y qué hace con sus archivos | [¿Qué es ContextIndex?](./getting-started/what-is-contextindex) | 3 minutos |
| 2. Compruebe que su equipo es adecuado | [Requisitos del sistema](./getting-started/system-requirements) | 2 minutos |
| 3. Descargue, inicie, cree el administrador, indexe un proyecto, realice búsquedas y conecte un agente | [Inicio rápido](./getting-started/quick-start) | De 5 a 10 minutos más la indexación |
| 4. La página de configuración en detalle: SQLite o PostgreSQL, el token de configuración | [Configuración inicial](./getting-started/first-run-setup) | Cuando sea necesario |
| 5. Conozca los términos que se utilizan en toda la documentación: proyectos, carpetas de origen, fragmentos, embeddings, entidades | [Conceptos y glosario](./getting-started/concepts) | 5 minutos |

## ¿Qué instalación elegir? {#which-installation}

| Situación | Instalación | Base de datos |
|---|---|---|
| Su propio PC con Windows | [Windows](./installation/windows) | [SQLite](./installation/sqlite) (predeterminado) |
| Su propia estación de trabajo con Linux | [Linux](./installation/linux) | SQLite |
| Un Mac con Apple Silicon | [macOS](./installation/macos) | SQLite |
| Contenedores o una prueba rápida sin instalar nada | [Docker](./installation/docker) | SQLite o PostgreSQL con el archivo complementario |
| Un servidor para un equipo | [Linux](./installation/linux) o [Docker](./installation/docker), modo central | [PostgreSQL con pgvector](./installation/postgresql) |

Todas las instalaciones ofrecen las mismas funciones. Solo la aceleración por GPU del chat de IA local depende de la plataforma (Windows y Linux en
x64; consulte [Requisitos del sistema](./getting-started/system-requirements#gpu-optional)).

## Después del inicio {#after-the-start}

- [La guía del usuario](./user-guide) explica cada pantalla de la interfaz web.
- [Administración y configuración](./administration) abarca usuarios, inicio de sesión, bases de datos, configuración y seguridad.
- [Solución de problemas](./troubleshooting) enumera los problemas por mensaje y síntoma.

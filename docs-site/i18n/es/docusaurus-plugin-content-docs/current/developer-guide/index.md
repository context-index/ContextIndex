---
title: "Guía para desarrolladores"
description: "Compila, ejecuta, prueba y amplía ContextIndex: por dónde empezar como nuevo desarrollador, las páginas de esta guía y dónde se han trasladado las antiguas notas para desarrolladores de docs/."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

La guía para desarrolladores está dirigida a quienes compilan, modifican, prueban o publican versiones de ContextIndex. Los usuarios y
administradores encontrarán los temas que les corresponden en la [guía del usuario](../user-guide/index.md) y en [Administración](../administration/index.md); las secciones de referencia
([CLI](../cli/index.md), [MCP](../mcp/index.md), [API HTTP](../http-api/index.md)) sirven a ambos grupos.

## Por dónde empezar {#where-to-start}

1. **[Ejecutar desde Visual Studio](developer-guide/visual-studio)**: desde un repositorio recién clonado hasta ContextIndex en funcionamiento, los proyectos que se pueden iniciar, los puertos, el directorio
   de datos, Debug y Release.
2. **[Arquitectura](./architecture.md)**: los proyectos y sus dependencias, el enrutamiento del almacenamiento, el proceso de indexación, el entorno de ejecución del chat,
   MCP, la API y el host de plugins.
3. **[Pruebas](./testing.md)**: las cuatro conjuntos de pruebas, las variables para activarlas expresamente y la política sobre pruebas inestables.
4. **[Contribuciones y versiones](./contributing.md)**: la licencia y el acuerdo de contribución, el flujo de trabajo, el control de versiones y el flujo
   de publicación de versiones.

## Las páginas de esta guía {#pages}

| Página | Léela cuando… |
|---|---|
| [Ejecutar desde Visual Studio](developer-guide/visual-studio) | configures la solución o inicies la aplicación web, el AppHost de Aspire, la CLI o el proveedor de identidad de prueba. |
| [Arquitectura](./architecture.md) | necesite un mapa del código: módulos, hosts, servicios en segundo plano, almacenamiento, proceso de indexación, búsqueda y grafo, chat, MCP, plugins, notificaciones. |
| [Analizadores y lenguajes](./analyzers.md) | trabaje en un analizador o necesite saber qué extrae ContextIndex de un lenguaje. |
| [Pruebas](./testing.md) | ejecutes, escribas o depures pruebas, o configures PostgreSQL, los modelos o la GPU para las conjuntos de pruebas opcionales. |
| [Migraciones de bases de datos](./database-migrations.md) | modifique el esquema de gestión (EF Core, ambos proveedores) o el esquema de conocimiento. |
| [Protocolo de sincronización del agente cliente](./client-agent-protocol.md) | trabajes en el agente cliente o en su lado del servidor: sesiones, manifiestos, paquetes, subidas reanudables, traspaso, cuotas, limpieza. |
| [Localización](./localization.md) | añadas o modifiques un texto de la interfaz de usuario, un idioma o el comportamiento de derecha a izquierda. |
| [Sistema de diseño](./design-system.md) | crees o modifiques componentes de la interfaz de usuario: tokens, componentes, temas, la política de seguridad de contenido. |
| [Documentación y capturas de pantalla](./documentation.md) | escribas páginas de este sitio o regeneres sus capturas de pantalla y las imágenes del README. |
| [Contribuciones y versiones](./contributing.md) | abras una solicitud de incorporación de cambios, firmes el acuerdo de contribución o publiques una versión beta o estable. |

## Dónde se han trasladado las antiguas notas de `docs/` {#former-notes}

Las notas en Markdown que antes estaban en `docs/`, en la raíz del repositorio, se han trasladado a este sitio. Los archivos que el código, los scripts, las pruebas o
los textos del producto siguen mencionando se conservan como referencias de una sola línea; los demás se han eliminado.

| Archivo anterior | Ubicación actual |
|---|---|
| `ARCHITECTURE.md`, `GRAPH.md` (funcionamiento interno) | [Arquitectura](./architecture.md) |
| `ANALYZERS.md` | [Analizadores y lenguajes](./analyzers.md) |
| `LOCALIZATION.md` | [Localización](./localization.md) |
| `design-system.md` | [Sistema de diseño](./design-system.md) |
| `RELEASING.md`, `VERSIONING.md` | [Contribuciones y versiones](./contributing.md) |
| «Añadir un cambio de esquema» de `UPGRADING.md`, las partes sobre migraciones de `DATABASE.md` | [Migraciones de bases de datos](./database-migrations.md) |
| Cobertura de las pruebas de seguridad de `SECURITY.md` | [Pruebas](./testing.md#security-regression-tests) |
| «Para desarrolladores» de `NOTIFICATIONS.md` | [Arquitectura: notificaciones para desarrolladores](./architecture.md#notifications-for-developers) |
| `MCP.md` | [MCP](../mcp/index.md), [Referencia de herramientas](../mcp/tools.md), [MCP remoto](../mcp/remote-mcp.md), [`contextindex mcp`](../cli/mcp.md) |
| `API.md` | [API HTTP](../http-api/index.md) y la referencia en `/api/docs` de una instancia |
| `UPGRADING.md`, `DEPLOYMENT.md` | [Instalación](../installation/index.md) y [Actualización](../installation/upgrading.md); los comandos en [`migrate`](../cli/migrate.md) y [`backup`](../cli/backup.md) |
| `CONFIGURATION.md`, `DATABASE.md`, `SECURITY.md`, `OBSERVABILITY.md`, `NOTIFICATIONS.md`, `UPDATES.md`, las partes de `PLUGINS.md` dirigidas a administradores | [Administración](../administration/index.md) |
| `CHAT.md`, `EMBEDDINGS.md`, la interfaz de usuario de `GRAPH.md` | [Guía del usuario](../user-guide/index.md): [Chat de IA](../user-guide/ai-chat.mdx), [Modelos de IA locales](user-guide/local-ai-models), [Modelos y embeddings](../user-guide/models-and-embeddings.mdx), [Explorador de grafos](../user-guide/graph-explorer.mdx) |

`docs/brand` (logotipos) y `docs/images/showcase` (las imágenes del README) permanecen donde están.

## Páginas relacionadas {#related-pages}

- [Primeros pasos](../getting-started/index.md)
- [Referencia de la CLI](../cli/index.md)
- [Solución de problemas](../troubleshooting/index.md)

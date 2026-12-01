---
title: "Guía del usuario"
description: "Todas las pantallas de ContextIndex, componente por componente."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

La guía del usuario explica todas las pantallas de ContextIndex, una página por pantalla, en el orden de la navegación. Cada página
muestra la pantalla real con marcas numeradas y explica cada parte, sus estados y mensajes, y cómo se hace la misma acción en la API HTTP
y en la CLI.

## Quién ve qué {#roles}

Lo que ve depende de su rol. Los **lectores** buscan, exploran y chatean en los proyectos que pueden leer; los **responsables de
mantenimiento** también añaden y modifican proyectos e inician la indexación; los **administradores** lo ven todo, incluidos los paneles,
los modelos, los plugins y las [páginas de administración](../administration/index.md). Una página o sección que un rol no puede abrir no
se muestra en la navegación.

## Las páginas {#the-pages}

| Página | Para qué sirve |
|---|---|
| [La interfaz](./interface.mdx) | La barra lateral, la barra superior, la búsqueda global (Ctrl K), las notificaciones, el idioma, el tema y el menú de usuario. |
| [Inicio de sesión y seguridad de la cuenta](./signing-in.mdx) | La página de inicio de sesión, las contraseñas olvidadas, los códigos de recuperación, la verificación en dos pasos, los enlaces de inicio de sesión y su perfil. |
| [Resumen](./overview.mdx) | El panel tras iniciar sesión. |
| [Proyectos](./projects.mdx) | La lista de proyectos, el asistente Añadir un proyecto y la página del proyecto. |
| [Archivos grandes](./large-files.md) | Archivos de cientos de megabytes: límites, lectura como flujo, JSON Pointer y archivos omitidos. |
| [Adjuntos](./attachments.md) | Archivos PDF, Word, PowerPoint y Excel e imágenes: búsqueda, vistas previas y enlaces de descarga. |
| [Buscar](./search.mdx) | La página de búsqueda: modos, filtros, resultados y citas. |
| [Explorador de conocimiento](./knowledge-explorer.mdx) | Entidades con sus relaciones, definiciones y usos. |
| [Análisis de impacto](./impact-analysis.mdx) | Qué se rompe si cambia una tabla, una clase o una funcionalidad. |
| [Explorador de arquitectura y grafos](./graph-explorer.mdx) | El mapa de arquitectura, el grafo de archivos, el grafo de conocimiento y el mapa entre proyectos. |
| [Chat de IA](./ai-chat.mdx) | Preguntas sobre sus proyectos o sobre cualquier otra cosa, respondidas por un modelo local con citas. |
| [Apoyar ContextIndex](./support.mdx) | Las formas de apoyar el proyecto. |
| [Notas de la versión](./release-notes.mdx) | Las novedades, versión por versión. |
| [Trabajos de indexación](./indexing-jobs.mdx) | Los trabajos en ejecución, la cola, el historial de ejecuciones y el registro de una ejecución. |
| [Informes](./reports.mdx) | Estadísticas de conocimiento, de indexación y de uso, y el informe HTML y PDF. |
| [Integraciones y MCP](./integrations.mdx) | Conectar agentes de programación (MCP local y remoto). |
| [Documentación de la API](./api-docs.mdx) | La referencia interactiva de la API HTTP. |
| [Acceso a la API](./api-access.mdx) | Claves de API personales. |
| [Mi uso](./my-usage.mdx) | Su propio uso del chat y sus llamadas MCP. |
| [Mis notificaciones](./my-notifications.mdx) | Qué eventos le llegan y por qué canal. |
| [Modelos de IA locales](./local-ai-models.mdx) | Cargar, observar y ajustar los modelos de chat locales; cancelar una carga. |
| [Modelos y embeddings](./models-and-embeddings.mdx) | Los modelos de embeddings de la búsqueda semántica, su hardware y su uso en directo. |
| [Rendimiento de los modelos](./model-performance.mdx) | Cobertura, rendimiento y latencia de cada perfil de embeddings. |

### Supervisión {#monitoring}

| Página | Para qué sirve |
|---|---|
| [Panel de operaciones](./operations-dashboard.mdx) | Proyectos, estado del índice, actividad, recursos, estado de los servicios y alertas de la instalación. |
| [Monitor del sistema](./system-monitor.mdx) | CPU, memoria, discos, red, GPU, NPU y temperaturas del equipo. |
| [Análisis de MCP](./mcp-analytics.mdx) | Las llamadas a herramientas MCP de los agentes de programación. |
| [Analítica del chat de IA](./chat-analytics.mdx) | Cómo usan todos el chat de IA. |
| [Análisis de la API](./api-analytics.mdx) | Todas las solicitudes a la API HTTP, al endpoint MCP y al servidor OAuth. |
| [Calidad de la búsqueda](./search-quality.mdx) | Si las búsquedas encuentran lo que buscan los usuarios. |

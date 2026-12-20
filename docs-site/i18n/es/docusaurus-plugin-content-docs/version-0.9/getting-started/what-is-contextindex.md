---
title: "¿Qué es ContextIndex?"
description: "Un motor de conocimiento diseñado para funcionar principalmente sin conexión que indexa su código y documentación y responde a sus agentes de programación con evidencia respaldada por las fuentes."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

import ThemedImage from '@theme/ThemedImage';
import useBaseUrl from '@docusaurus/useBaseUrl';

ContextIndex es un **motor de conocimiento y contexto para proyectos de software**. Lee su código fuente, documentación y configuración
de carpetas y repositorios Git, crea a partir de ellos un índice que permite realizar búsquedas y un grafo de conocimiento, y responde a preguntas sobre su contenido:
en la interfaz web, a través de una API HTTP, en la línea de comandos y mediante el **Model Context Protocol (MCP)**, la interfaz que utilizan los agentes
de programación como Claude Code, VS Code o Cursor para invocar herramientas.

En lugar de leer miles de archivos, un agente puede preguntar *«¿Qué aplicaciones, servicios, tablas y desencadenadores pueden verse afectados si
modifico la tabla Orders?»* y obtener una respuesta agrupada con rutas de dependencias, un grado de certeza para cada relación y el archivo y
la línea exactos de los que procede.

Todo se ejecuta en su propio equipo o servidor. No se necesita ningún servicio en la nube ni ninguna cuenta. La red solo se utiliza cuando usted
descarga un modelo, utiliza la búsqueda web opcional del chat de IA o envía las estadísticas de uso anónimas, y para la comprobación de actualizaciones (activada de forma
predeterminada, una solicitud al día a GitHub sin datos de la instalación; los administradores pueden desactivarla).

## Qué hace {#what-it-does}

| Área | Qué ofrece | Más información |
|---|---|---|
| **Indexación** | Cualquier número de carpetas y repositorios Git de solo lectura por proyecto: documentación (Markdown, texto, HTML y diagramas SVG, Mermaid), código (C#, SQL y Dart/Flutter con analizadores semánticos; TypeScript, JavaScript, Python, Java, Kotlin, Go, Rust, PHP, Ruby, Swift, C/C++, shell, PowerShell y más con un analizador estructural) y configuración (YAML, JSON, TOML, INI, Dockerfiles, Makefiles, manifiestos de compilación). Incremental: solo se vuelven a leer los archivos modificados. | [Proyectos](../user-guide/projects), [Trabajos de indexación](../user-guide/indexing-jobs) |
| **Búsqueda** | Búsqueda híbrida: búsqueda por palabras clave (BM25) y búsqueda semántica sobre embeddings locales, combinadas en una única clasificación, con filtros por proyecto, tipo, rama y ruta, y extractos con números de línea. | [Buscar](../user-guide/search) |
| **Grafo de conocimiento** | Aplicaciones, servicios, clases, métodos, endpoints, tablas, columnas, claves, desencadenadores, procedimientos y sus relaciones, cada una con un grado de certeza: *verificado*, *documentado*, *inferido* o *desconocido*. | [Explorador de conocimiento](../user-guide/knowledge-explorer), [Explorador de grafos](../user-guide/graph-explorer) |
| **Análisis de impacto** | Qué puede verse afectado al modificar una entidad, en ambos sentidos de las dependencias, también entre proyectos, con rutas, ciclos y un diagrama Mermaid. | [Análisis de impacto](../user-guide/impact-analysis) |
| **Chat de IA** (opcional, activado de forma predeterminada; necesita un modelo descargado) | Respuestas de un modelo de lenguaje local (llama.cpp, en la CPU o en una GPU mediante Vulkan), fundamentadas en la evidencia indexada, con citas validadas. | [Chat de IA](../user-guide/ai-chat), [Modelos de IA locales](../user-guide/local-ai-models) |
| **Servidor MCP** | Herramientas de solo lectura para agentes de programación: búsqueda, documentos, tablas, entidades, relaciones, dependencias, impacto, arquitectura, estructura del proyecto, estado de indexación, uso de tokens y datos de plugins, con citas numeradas en las que se puede hacer clic. En local a través de stdio y en remoto a través de HTTP con una clave de API u OAuth. | [MCP](../mcp/), [Conectar un cliente](../mcp/connect-a-client) |
| **API HTTP y CLI** | Una API REST con versiones y documentación interactiva en `/api/docs`, y la herramienta de línea de comandos `contextindex` para indexación, búsqueda, usuarios, modelos, copias de seguridad y migraciones. | [API HTTP](../http-api/), [Referencia de la CLI](../cli/) |
| **Servidor para equipos** | Modo central detrás de HTTPS, PostgreSQL con pgvector, inicio de sesión corporativo (OpenID Connect), roles y permisos de proyecto, claves de API, un registro de auditoría, supervisión y notificaciones. | [Modos de implementación](../administration/deployment-modes) |

La interfaz web está disponible en nueve idiomas (inglés, alemán, francés, español, italiano, portugués, turco, griego y árabe)
con un tema claro; el tema oscuro es el plugin [Dark Mode](../plugins/dark-mode.mdx), gratuito en el catálogo de plugins.

## Qué no hace {#what-it-does-not-do}

- **Nunca modifica sus fuentes.** Las carpetas y los repositorios solo se leen. ContextIndex escribe únicamente en sus propias bases de datos y en su
  [directorio de datos](../administration/data-directory).
- **No hace conjeturas sin indicarlo.** Una relación encontrada por un analizador sintáctico o un compilador se marca como *verificado*; una indicada en la documentación, como
  *documentado*; una conjetura basada en nombres, como *inferido*, y solo se muestra cuando usted lo solicita. Las referencias que no pueden resolverse se
  indican como sin resolver.
- **No indexa secretos.** Los archivos `.env`, las claves privadas, los certificados, los archivos de credenciales y otros archivos similares nunca se indexan,
  independientemente de la configuración de la carpeta.
- **No necesita la nube.** Los modelos de embeddings y los modelos de chat se ejecutan en local. Cada conexión saliente la inicia usted o puede
  desactivarla: las descargas de modelos, la comprobación de actualizaciones (activada de forma predeterminada; los administradores la desactivan en **Administración → Actualizaciones**), la búsqueda web del chat de IA y las
  estadísticas de uso anónimas (una opción de la configuración inicial, disponible después en **Administración → Estadísticas de uso**).

## Cómo encajan los componentes {#how-the-parts-fit-together}

<ThemedImage
  alt="Cómo funciona ContextIndex: su código, su documentación y sus esquemas de base de datos se analizan, se convierten en embeddings y se indexan en un grafo de conocimiento en su equipo; usted y los agentes de programación con IA (a través de MCP y de la API HTTP) obtienen respuestas con las fuentes citadas por archivo y línea."
  sources={{
    light: useBaseUrl('/img/diagrams/how-it-works-light.svg'),
    dark: useBaseUrl('/img/diagrams/how-it-works-dark.svg'),
  }}
/>

ContextIndex consta de dos programas:

- **El host web** (`ContextIndex.Web`): la interfaz web, la API HTTP, el endpoint MCP remoto (`/mcp`) y la indexación
  en segundo plano. De forma predeterminada, escucha en `http://127.0.0.1:5184`, accesible únicamente desde el mismo equipo.
- **La herramienta de línea de comandos** (`contextindex`): indexación, búsqueda y administración en un terminal, y el **servidor MCP local**
  (`contextindex mcp`) que un agente de programación inicia por sí mismo a través de stdio.

Ambos utilizan el mismo directorio de datos y las mismas bases de datos. Los términos utilizados en esta documentación se explican en
[Conceptos y glosario](./concepts).

## A quién va dirigido {#who-it-is-for}

| Su perfil | Configuración habitual |
|---|---|
| Un desarrollador en su propio equipo | El archivo de versión, SQLite, modo local. Su agente de programación inicia `contextindex mcp`. |
| Un equipo | Un servidor central en modo central detrás de HTTPS, PostgreSQL con pgvector, inicio de sesión corporativo, MCP remoto con claves de API. |
| En fase de evaluación | El archivo de versión o Docker Compose con SQLite y uno o dos de sus repositorios. |

## Siguientes pasos {#next-steps}

- [Requisitos del sistema](./system-requirements): qué necesita su equipo.
- [Inicio rápido](./quick-start): desde la descarga hasta la primera búsqueda y el primer agente de programación conectado.
- [Instalación](../installation/): cada plataforma en detalle.

---
title: "contextindex index"
description: "Indexe proyectos desde la línea de comandos: ejecuciones incrementales y completas, el bloqueo compartido con la aplicación web, la línea de resumen y los códigos de salida."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

`contextindex index` indexa proyectos **en este proceso**, con el mismo flujo de indexación que la aplicación web: lee las carpetas
de origen, analiza los archivos modificados, enlaza el grafo de conocimiento y genera embeddings del texto nuevo cuando el modelo de embeddings está instalado. Está pensado
para scripts, trabajos de CI, servidores sin interfaz gráfica y primeras ejecuciones de gran tamaño fuera de la aplicación web.

```text
contextindex index [project ...] [--full] [--data <data-directory>]
```

| Argumento / opción | Predeterminado | Efecto |
|---|---|---|
| `project ...` | todos los proyectos **habilitados** | Identificadores de los proyectos que se van a indexar, uno tras otro, en el orden indicado. Un proyecto especificado se indexa incluso si está deshabilitado. |
| `--full` | desactivado (incremental) | Una reconstrucción completa: se vuelven a analizar todos los archivos, no solo los modificados. |

## Qué hace una ejecución {#what-a-run-does}

Para cada proyecto:

1. Adquiere el **bloqueo de indexación** del proyecto (un archivo en `<data>/locks`). Si otro proceso lo tiene adquirido, por ejemplo, la aplicación web,
   se omite el proyecto con el mensaje <span class="ci-msg">&lt;project&gt;: the project is being indexed by another process (e.g.
   the ContextIndex web host); try again later.</span>
2. Registra una ejecución de indexación con el desencadenante **CLI** y el solicitante `cli`. La ejecución aparece en la aplicación web en el
   historial de indexación del proyecto como cualquier otra ejecución.
3. Muestra `Indexing <project>...`, ejecuta el flujo y muestra la **línea de resumen**:

   ```text
   shop: Succeeded — 4 added, 0 changed, 0 renamed, 0 deleted, 0 unchanged, 0 failed; 6 unresolved relations; 0 chunks embedded, 17 pending
   ```

   El estado es `Succeeded`, `CompletedWithErrors`, `Failed` o `Cancelled`; a continuación aparece el resumen de la ejecución o su error.

Las ejecuciones **incrementales** (la opción predeterminada) utilizan hashes del contenido e identificadores de blobs de Git: se omiten los archivos sin cambios, se reconocen los archivos
renombrados y eliminados, y nunca se vuelven a generar embeddings del texto que no ha cambiado. Por tanto, una segunda ejecución sin cambios solo informa de archivos `unchanged`. Utilice
`--full` después de cambiar la configuración relacionada con los analizadores o cuando desee reconstruir un proyecto desde cero.

**Embeddings:** la ejecución genera embeddings de los fragmentos nuevos con el modelo de embeddings del proyecto cuando ese modelo está instalado en el directorio de datos.
De lo contrario, los fragmentos quedan pendientes (`… chunks embedded, N pending`) y la búsqueda por palabras clave ya funciona; instale el modelo con
[`contextindex models download`](./models.md) y vuelva a indexar.

La programación de un proyecto (*Manual*, *Intervalo*, *Supervisión*) no influye aquí: la CLI indexa cuando usted la invoca.

## Cancelación {#cancelling}

**Ctrl+C** cancela el proyecto actual de forma ordenada: la ejecución se registra como `Cancelled` y la siguiente ejecución continúa de forma incremental. Los
proyectos restantes de la misma invocación se siguen iniciando; vuelva a pulsar Ctrl+C para cada uno o detenga el proceso.

## Códigos de salida {#exit-codes}

| Código | Cuándo |
|---|---|
| `0` | Todos los proyectos finalizaron con `Succeeded` o `CompletedWithErrors` (los problemas de cada archivo se registran como diagnósticos de la ejecución). |
| `1` | Al menos un proyecto finalizó con `Failed` o `Cancelled`, o se omitió porque otro proceso lo estaba indexando. Los demás proyectos se ejecutaron igualmente. |
| `2` | <span class="ci-msg">error: No projects to index. Create one with 'contextindex projects add'.</span>: no hay ningún proyecto habilitado y no se indicó ningún identificador. También se aplica a cualquier [error general](./index.md#exit-codes), por ejemplo, un esquema desactualizado. |

## Mensajes {#messages}

| Salida | Causa | Solución |
|---|---|---|
| <span class="ci-msg">&lt;project&gt;: the project is being indexed by another process (e.g. the ContextIndex web host); try again later.</span> | La aplicación web (o una segunda CLI) está indexando este proyecto en este momento. | Espere y vuelva a ejecutar el comando, o supervise la ejecución en la aplicación web. |
| <span class="ci-msg">nope: Failed — Project 'nope' no longer exists.</span> (con una entrada de registro `fail:`) | El identificador del proyecto es incorrecto. | `contextindex projects list` muestra los identificadores. |
| <span class="ci-msg">Failed — Skipped: the project mixes worktrees or branches of one Git repository, which this server blocks.</span> | Las carpetas del proyecto combinan worktrees o ramas de un mismo repositorio, lo que la directiva del servidor prohíbe. | Cambie las carpetas en la aplicación web (*Proyectos → Editar*). |
| Un diagnóstico <span class="ci-msg">The project has no enabled source folders.</span> en la ejecución | Todas las carpetas del proyecto están deshabilitadas. | Habilite una carpeta en la aplicación web. |

Los detalles de una ejecución (diagnósticos por archivo, tiempos) se encuentran en la aplicación web, dentro del proyecto, y en [Trabajos de indexación](../user-guide/indexing-jobs.mdx).
Para ejecuciones lentas o con errores, consulte [Problemas de indexación](../troubleshooting/indexing-problems.md).

## Ejemplos {#examples}

```bash
contextindex index                      # all enabled projects, incremental
contextindex index shop billing         # two projects
contextindex index shop --full          # full rebuild of one project
```

Un trabajo nocturno que falla cuando falla la indexación (bash):

```bash
contextindex index --data /srv/contextindex || echo "indexing failed" >&2
```

PowerShell:

```powershell
contextindex index --data C:\ContextIndex
if ($LASTEXITCODE -ne 0) { Write-Error "indexing failed" }
```

:::tip[Primeras ejecuciones de gran tamaño]

La primera ejecución de un repositorio grande está limitada por la CPU. Ejecutarla con la CLI mantiene la capacidad de respuesta de la aplicación web y proporciona un registro sencillo; añada
`Logging__LogLevel__ContextIndex=Information` para ver el tiempo de cada fase. Es preferible utilizar una compilación Release a una sesión de depuración.

:::

## Páginas relacionadas {#related-pages}

- [contextindex projects](./projects.md): cree los proyectos que se van a indexar.
- [contextindex models](./models.md): el modelo de embeddings para la búsqueda semántica.
- [Trabajos de indexación](../user-guide/indexing-jobs.mdx) y [Proyectos](../user-guide/projects.mdx) en la guía del usuario.
- [Referencia de la CLI](./index.md): configuración, directorio de datos, códigos de salida.

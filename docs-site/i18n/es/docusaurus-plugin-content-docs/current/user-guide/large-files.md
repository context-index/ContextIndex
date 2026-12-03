---
title: Archivos grandes
description: "Cómo indexa ContextIndex archivos de cientos de megabytes: el tamaño máximo de archivo (servidor, proyecto, carpeta), la lectura como flujo y la división por estructura, JSON Pointer, el límite de embeddings por archivo y cómo se notifican los archivos omitidos."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

import Screenshot from '@site/src/components/Screenshot';

# Archivos grandes

Un proyecto puede contener un manual de 200 MB, un archivo de pruebas exportado de 45 MB en JSON, código generado o archivos de datos.
ContextIndex los indexa: se pueden buscar al principio, en el medio y al final, leer por intervalos de líneas, y los valores JSON se pueden
direccionar mediante JSON Pointer. Nada se omite en silencio.

## El tamaño máximo de archivo {#the-maximum-file-size}

De forma predeterminada se indexan archivos de hasta **256 MB**. El límite tiene tres niveles; prevalece el más específico:

| Nivel | Dónde | Valor predeterminado | Intervalo |
|---|---|---|---|
| Servidor | Administración → Configuración → <span class="ci-ui" data-key="MaxFileSizeKb">Tamaño máximo de archivo (KB)</span> | 262144 KB (256 MB) | de 1 KB a 4 GB |
| Proyecto | Página del proyecto → *Rendimiento de la indexación* → <span class="ci-ui" data-key="LargeFilesTitle">Archivos grandes</span> | vacío: el valor predeterminado del servidor | de 1 KB a 4 GB |
| Carpeta | El <span class="ci-ui" data-key="MaxFileSizeKb">Tamaño máximo de archivo (KB)</span> de la carpeta | 0: el límite del proyecto o del servidor | 0, o de 1 KB a 4 GB |

Por qué 256 MB: cubre con margen manuales grandes, pruebas exportadas y archivos de datos generados, mientras que un volcado accidental de
gigabytes (una exportación de base de datos, un archivo de registros) queda fuera del índice hasta que alguien sube el límite para él. La
lectura como flujo mantiene acotada la memoria, de modo que un límite grande cuesta tiempo y espacio en disco, no memoria. El máximo de 4 GB
es lo que una base de datos de proyecto todavía admite con holgura.

Por encima de **50 MB**, la configuración muestra una advertencia: los archivos muy grandes tardan más en indexarse, necesitan más espacio en
disco (unas 2,5 veces su texto) y producen muchos más fragmentos para generar embeddings.

Línea de comandos y API: `contextindex projects file-size-limit <project> <size|inherit> [--folder <name>]` (por ejemplo `512MB`),
`contextindex projects update <project> --max-file-size 1GB`, `contextindex projects folders update <project> <folder> --max-file-size inherit`;
`PUT /api/v1/manage/projects/{id}/file-size-limit`. Cada cambio se audita con el valor anterior y el nuevo
(`project.file-size-limit-changed`, `project.updated`, `settings.updated`).

Actualización: las carpetas que aún tenían el valor predeterminado anterior de 2048 KB nunca eligieron un límite; tras la actualización
heredan los nuevos límites. La configuración del servidor que aún tenía 2048 KB pasa a 256 MB. Un límite que alguien eligió se conserva.

## Cómo se indexan los archivos grandes {#how-large-files-are-indexed}

Los archivos de hasta 16 MB se leen completos y los analizan todos los analizadores, como antes. Los archivos de más de 16 MB se leen como
**flujo**: ContextIndex nunca mantiene el archivo completo en memoria. Medido con SQLite (pico del conjunto de trabajo de todo el proceso de
indexación, incluida la caché de la base de datos): de 230 a 380 MB para un manual de 50 MB, de 180 a 230 MB para un archivo JSON de 45 MB y
unos 410 MB para un manual de 200 MB; leer completos los archivos de 50 MB y 45 MB requería 830 y 730 MB. El texto se divide en fragmentos
según la estructura de su formato:

| Formato | Los fragmentos terminan en |
|---|---|
| Markdown | encabezados (fuera de los bloques de código); la ruta de encabezados es la secuencia de encabezados, cada encabezado es una sección |
| JSON | valores: elementos de matrices grandes, miembros de objetos grandes; la ruta de encabezados es el JSON Pointer (`/cases/12 … /cases/14`) |
| YAML | documentos (`---`) y claves de primer y segundo nivel |
| XML | los elementos hijos de la raíz (XML con sangría) |
| CSV, TSV | filas; la fila de encabezado es la ruta de encabezados de cada fragmento |
| Código fuente | declaraciones de primer nivel (clases, funciones); de los archivos de más de 16 MB no se extraen símbolos (se notifica) |
| Texto, registros | párrafos y entradas de registro que empiezan con una marca de tiempo |

Los fragmentos son porciones exactas y contiguas del archivo, de modo que el texto de un archivo leído como flujo solo se almacena en sus
fragmentos y cualquier intervalo de líneas se reconstruye a partir de ellos (`get_document`, la página del documento). Una línea más larga
que el tamaño máximo de fragmento (JSON minificado) se divide. Los archivos binarios y generados se reconocen por sus primeros bytes, nunca
por su tamaño.

## JSON {#json}

Los archivos JSON de cualquier tamaño los analiza el mismo analizador de flujo (sin límite en el número de claves): los valores de los tres
primeros niveles se convierten en **entidades de valor JSON** (tipo `json_value`) con su JSON Pointer, tipo, intervalo de líneas, tamaño,
número de elementos hijos y un hash del valor que ignora el formato (valores iguales en archivos distintos tienen el mismo hash). Se
registran como máximo 10.000 por archivo, la mitad en cada nivel más profundo, de modo que los registros de una matriz grande van antes que
sus campos; todos los valores siguen siendo buscables y legibles.

Para leer un valor sin el archivo completo, los agentes llaman a la herramienta MCP de solo lectura `get_json_value` con un puntero como
`/cases/12/result`; la API ofrece `GET /api/v1/documents/{id}/json?pointer=…` y `GET /api/v1/projects/{projectId}/document/json?path=…&pointer=…`,
y la línea de comandos `contextindex documents json <id> <pointer>`. La respuesta contiene el texto JSON del valor (cortado a 20.000
caracteres de forma predeterminada), su tipo, líneas, tamaño, hash y los punteros de sus primeros miembros o elementos.

## Coste de los embeddings {#embedding-cost}

Un manual de 200 MB tiene unos 120.000 fragmentos. Los fragmentos de un archivo que superan el **Límite de embeddings por archivo
(fragmentos)** (Administración → Configuración → *Rendimiento de la indexación*, 20.000 de forma predeterminada, 0 = sin límite) no reciben
vector: la búsqueda por palabras clave y la híbrida siguen encontrando texto en cualquier parte del archivo; la búsqueda semántica cubre su
primera parte. El resumen de la ejecución los cuenta (*… keyword-only by the per-file embedding limit*).

No hay límite por modelo de embeddings: lo que cuesta un archivo grande es su número de fragmentos por la velocidad del modelo, y el límite
por archivo lo acota para todos los modelos; el tamaño de fragmento ya respeta el límite de entrada propio del modelo. Un límite por modelo
haría además que el índice dependiera del modelo, y cambiar de modelo cambiaría lo que se puede buscar semánticamente.

Antes de una reconstrucción completa de un proyecto con archivos de más de 50 MB, la página del proyecto y la confirmación muestran lo que
cuestan: *Archivos de más de 50 MB: 3 (1,2 GB); unos 780.000 fragmentos, 60.000 de ellos con vectores. Una ejecución completa tarda unos
7 min con estos archivos y unos 20 min en generar sus embeddings.* El límite de CPU de la indexación y los límites de GPU se aplican como en
cualquier ejecución.

## Archivos omitidos y limitados {#skipped-and-limited-files}

Cada archivo que una ejecución omitió o indexó con un límite es un diagnóstico con su motivo y su tamaño, listado en <span class="ci-ui" data-key="FileLimitsTitle">Archivos omitidos y
limitados</span> en la página de la ejecución y en la pestaña de calidad del proyecto (*Estadísticas y calidad → Calidad del conocimiento*):

| Motivo | Significado |
|---|---|
| <span class="ci-ui" data-key="AiHfTooLarge">Demasiado grande</span> | Mayor que el tamaño máximo de archivo; <span class="ci-ui" data-key="FileLimitsRaise">Subir a …</span> junto a la carpeta establece el límite de la carpeta en la siguiente potencia de dos que lo incluye |
| <span class="ci-ui" data-key="FileLimitReason_binary">Binario</span>, <span class="ci-ui" data-key="FileLimitReason_generated">Generado</span> | Excluido por su contenido |
| <span class="ci-ui" data-key="FileLimitReason_encoding">Codificación</span> | No es UTF-8 válido; se lee como Windows-1252 |
| <span class="ci-ui" data-key="FileLimitReason_analyzer">Límite del analizador</span> | Estructura registrada en parte (entidades JSON, esquema), o código fuente de más de 16 MB indexado como texto |
| <span class="ci-ui" data-key="FileLimitReason_embedding">Límite de embeddings</span> | Los fragmentos que superan el límite de embeddings por archivo solo se encuentran por palabras clave |
| <span class="ci-ui" data-key="FileLimitReason_streamed">Archivo grande</span> | Leído como flujo (información: tamaño, fragmentos, líneas) |

<Screenshot
  name="projects/file-limits"
  pending
  alt="Archivos omitidos y limitados en la pestaña de calidad de un proyecto: los recuentos por motivo y el tamaño máximo de archivo de cada carpeta"
  marks={[
    {n: 1, region: 'reasons'},
    {n: 2, region: 'folders'},
  ]}
/>

1. Los archivos de la última ejecución contados por motivo, o <span class="ci-ui" data-key="FileLimitsNone">No se omitió ni limitó ningún archivo.</span>
2. <span class="ci-ui" data-key="FileLimitsFolders">Tamaño máximo de archivo por carpeta</span>: el límite de cada carpeta y de dónde
   procede, los archivos que omitió por su tamaño y <span class="ci-ui" data-key="FileLimitsRaise">Subir a …</span> cuando un límite mayor los incluiría. Debajo,
   los propios archivos (25 por página) con su carpeta, ruta, motivo, tamaño y mensaje.

`contextindex projects file-limits <project> [--run <run>]` y `GET /api/v1/monitoring/projects/{projectId}/file-limits`
(`…/indexing/runs/{runId}/file-limits`) muestran lo mismo.

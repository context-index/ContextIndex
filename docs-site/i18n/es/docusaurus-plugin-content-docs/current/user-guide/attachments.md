---
title: Adjuntos
description: "Archivos PDF, Word, PowerPoint, Excel e imágenes en tu documentación: cómo los indexa ContextIndex con anclas de página, diapositiva y hoja, cómo los muestra en los resultados de búsqueda y en las respuestas del chat, y cómo permite verlos y descargarlos."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

import Screenshot from '@site/src/components/Screenshot';

# Adjuntos

Las carpetas de documentación rara vez contienen solo Markdown: hay manuales en PDF, presentaciones, hojas de cálculo y capturas de pantalla,
y las páginas Markdown muestran imágenes y enlazan archivos. ContextIndex también indexa estos **adjuntos**:

- el **texto** de los archivos PDF (página a página), de Word (párrafos, encabezados y tablas), de PowerPoint (texto de las diapositivas y notas
  del orador) y de Excel (las filas de cada hoja) se puede buscar como cualquier documento, y cada pasaje conoce su **página, diapositiva u hoja**;
- las **imágenes** (PNG, JPEG, GIF, WebP, BMP) se registran con su nombre de archivo, tamaño y dimensiones, y con los **textos alternativos** de
  las páginas que las muestran;
- una página Markdown o HTML que muestra una imagen (`![Order flow](img/flow.png)`, `<img>`) o enlaza un archivo (`[slides](deck.pptx)`,
  `[handbook](manual.pdf#page=3)`) queda vinculada a ese adjunto en el grafo de conocimiento.

Así, cuando pides al chat *«muéstrame el diagrama del flujo de pedidos»* o buscas una frase de un manual en PDF, la respuesta trae consigo el
adjunto: puedes abrirlo en el navegador o descargarlo.

El reconocimiento de texto en imágenes y en páginas de PDF escaneadas (OCR) no forma parte de esto: un PDF
escaneado se indexa solo con su nombre y su estructura de páginas (su ejecución lo indica con la nota de que no tiene capa de texto).

El texto árabe, hebreo, persa y urdu de los archivos PDF se indexa en el orden de lectura. Un PDF suele guardar una línea así tal como se dibuja,
de izquierda a derecha; ContextIndex restablece el orden y convierte las formas de presentación árabes en letras normales, para que una búsqueda
encuentre sus palabras.

## Cómo se leen los archivos PDF {#pdf-reader}

ContextIndex lee cada archivo PDF con el lector de PDF de ContextIndex Engine, en un proceso propio de corta duración con límites de memoria
(1 GB), tiempo (el límite de tiempo por archivo), páginas (10000) y texto (8 millones de caracteres). Por eso un archivo dañado o malicioso no
puede detener el servidor: el archivo aparece como <span class="ci-ui" data-key="FileLimitReason_unreadable">Ilegible</span> con el límite o
el problema (por ejemplo, un árbol de páginas o dibujos anidados a más profundidad de la que sigue el lector) y se lee el archivo siguiente.
Los archivos adjuntados en el chat siempre se leen así.

Las carpetas indexadas comparten estos procesos: un proceso lee hasta 100 archivos uno tras otro y termina después de ellos, a más tardar a
los 5 minutos, por lo que en nuestras mediciones una carpeta con muchos archivos PDF pequeños se indexa al menos tan rápido como con el
lector anterior dentro del proceso del servidor. Un archivo adjuntado en el chat siempre recibe un proceso nuevo propio, que no lee ningún
otro archivo. En comparación con ese lector:

- Un archivo PDF con más de 10000 páginas o 8 millones de caracteres de texto no se indexa (el lector anterior indexaba su primera parte).
- Las páginas sin texto (páginas escaneadas) no son una parte propia; el número de páginas del adjunto es el de su última página con texto.
  No se registran el autor, el asunto ni la versión PDF del archivo.
- Un archivo con una página dañada se omite como ilegible (el lector anterior solo omitía esa página).

Desactivar <span class="ci-ui" data-key="AttachmentPdfEngineReader">Leer los archivos PDF en un proceso aparte</span> devuelve el lector
anterior para las carpetas indexadas, sin esta protección; se mantiene en esta versión y después se elimina. Un cambio vuelve a leer una vez
todos los archivos PDF indexados.

## Cómo se leen los archivos de Word, PowerPoint y Excel {#office-reader}

ContextIndex lee estos archivos con los lectores de ContextIndex Engine. Recorren un archivo parte por parte y lo rechazan si su contenido está anidado a más
de 256 niveles o supera un límite: el archivo aparece como
<span class="ci-ui" data-key="FileLimitReason_unreadable">Ilegible</span> con el límite y se lee el archivo siguiente. Los archivos adjuntados en
el chat siempre se leen así. En comparación con los lectores anteriores:

- **Word:** también se indexa el texto de las notas al pie (después del párrafo que remite a ellas), de los controles de contenido y de las
  tablas dentro de tablas. Los comentarios y el texto eliminado no se indexan, igual que antes.
- **PowerPoint:** una fila de una tabla es una línea, con los valores de sus celdas separados por ` | `. Las notas del orador siguen al texto de
  la diapositiva sin la etiqueta `Notes:`. Las diapositivas sin texto no son una parte propia.
- **Excel:** las hojas ocultas se indexan, igual que antes. Las hojas de gráfico no son una parte propia y no se cuentan.
- Un archivo con más de 8 millones de caracteres de texto o 2 millones de celdas no se indexa (los lectores anteriores indexaban su primera
  parte). No se registran el autor ni el asunto del archivo.

Desactivar <span class="ci-ui" data-key="AttachmentOfficeEngineReader">Leer los archivos de Office con ContextIndex Engine</span> devuelve los lectores
anteriores para las carpetas indexadas; se mantienen en esta versión y después se eliminan. Un cambio vuelve a leer una vez todos los archivos
de Word, PowerPoint y Excel indexados.

## Qué se indexa {#what-is-indexed}

| Tipo | Archivos | Se indexa | Ancla de un pasaje | Tamaño máximo predeterminado |
|---|---|---|---|---|
| PDF | `.pdf` | El texto de cada página en orden de lectura | `Page 3` | 100 MB |
| Word | `.docx` | Párrafos, encabezados (como secciones), tablas y notas al pie | la ruta de encabezados (`Installation > Requirements`) | 50 MB |
| PowerPoint | `.pptx` | Título, texto y notas del orador de cada diapositiva | `Slide 4 › Title` | 200 MB |
| Excel | `.xlsx` | Las filas de cada hoja (valores de celda separados por ` \| `) | `Sheet Revenue` | 50 MB |
| Imágenes | `.png` `.jpg` `.jpeg` `.gif` `.webp` `.bmp` | Nombre, formato, tamaño, dimensiones; los textos alternativos de las páginas que las muestran | – | 25 MB |

Los adjuntos se indexan en las carpetas de **documentación** y **mixtas**. Las carpetas de código no los indexan, salvo que un administrador
active *También en carpetas de código* (las carpetas de código contienen los iconos y recursos de las aplicaciones). Una carpeta con su propia
lista de extensiones indexa exactamente esas extensiones, adjuntos incluidos.

El texto extraído es el documento del adjunto: ábrelo desde un resultado de búsqueda para leerlo página a página. Cada página, diapositiva u
hoja empieza con una línea como `Page 3`, `Slide 4 › Title` o `Sheet Revenue`, de modo que tú y los agentes de IA siempre veis dónde está un
pasaje.

## En los resultados de búsqueda y las respuestas del chat {#in-search-and-chat}

- Un **resultado de búsqueda** que es un pasaje de un adjunto muestra el adjunto: su icono (o la propia imagen), su nombre, la página,
  diapositiva u hoja, su tamaño y las acciones <span class="ci-ui" data-key="AttachmentOpen">Abrir</span> (imágenes, y archivos PDF en la página
  del pasaje) y <span class="ci-ui" data-key="AttachmentDownload">Descargar</span>.
- Un resultado de una página Markdown o HTML enumera <span class="ci-ui" data-key="AttachmentReferences" data-quote="partial">Imágenes y archivos de este pasaje</span>:
  las imágenes que muestra el pasaje y los archivos que enlaza, cada uno con vista previa y descarga. Un archivo que no está indexado (ausente,
  con su tipo desactivado, fuera de las carpetas indexadas) aparece con su ruta.
- En el **chat de IA**, las fuentes de una respuesta llevan las mismas tarjetas, y debajo de la respuesta
  <span class="ci-ui" data-key="ChatAnswerAttachments">Adjuntos de las fuentes</span> reúne los adjuntos de las fuentes citadas: las páginas de
  PDF y las diapositivas en las que se basa la respuesta, y las imágenes que muestran las páginas citadas.

Las descargas y las vistas previas usan tu propia sesión y se comprueban por proyecto como cualquier fuente: solo ves los adjuntos de los
proyectos que puedes leer.

## La página de documento de un adjunto {#document-page}

Al abrir un adjunto se muestra la sección <span class="ci-ui" data-key="AttachmentSection">Adjunto</span> encima de su texto: la propia imagen en
el caso de las imágenes, la tarjeta del archivo con abrir y descargar, y <span class="ci-ui" data-key="AttachmentIssueLink">Crear enlace de descarga</span>.
El panel lateral enumera las páginas que lo muestran o enlazan (<span class="ci-ui" data-key="AttachmentReferencedBy">Se muestra o enlaza en</span>)
con el texto alternativo o el texto de enlace que usan.

<Screenshot
  name="search/attachment"
  pending
  alt="La página de documento de una imagen de la documentación de FastAPI: la imagen, la tarjeta del archivo con abrir y descargar, y las páginas que la muestran"
  marks={[
    {n: 1, region: 'preview'},
    {n: 2, region: 'card'},
    {n: 3, region: 'referenced-by'},
  ]}
/>

1. La propia imagen (solo en las imágenes); selecciónala para abrirla en una pestaña nueva.
2. La tarjeta del archivo: nombre, tipo y tamaño, <span class="ci-ui" data-key="AttachmentOpen">Abrir</span> y
   <span class="ci-ui" data-key="AttachmentDownload">Descargar</span>.
3. <span class="ci-ui" data-key="AttachmentReferencedBy">Se muestra o enlaza en</span>: cada página que muestra la imagen o enlaza el
   archivo, con la línea y el texto alternativo o el texto de enlace.

## Enlaces de descarga {#download-links}

Un enlace de descarga abre el archivo sin iniciar sesión, por ejemplo para pasarlo al navegador de un compañero o a un agente de IA:

- es válido durante unos minutos (configuración: 10 de forma predeterminada, de 1 a 60);
- está vinculado al usuario que lo emitió —deja de funcionar cuando ese usuario ya no puede leer el proyecto— y a la versión indexada del
  archivo: después de que el archivo se haya vuelto a indexar con otro contenido, solicita un enlace nuevo;
- cada enlace emitido se audita (`attachment.download-link-issued`), al igual que cada descarga (`attachment.downloaded`); las vistas previas en
  el navegador de imágenes y archivos PDF no se auditan, igual que abrir un documento.

En la página del documento, <span class="ci-ui" data-key="AttachmentIssueLink">Crear enlace de descarga</span> muestra el enlace nuevo con la hora en que caduca, y <span class="ci-ui" data-key="AttachmentCopyLink">Copiar enlace</span> copia la dirección completa.

<Screenshot
  name="search/attachment-link"
  pending
  alt="Un enlace de descarga nuevo con su caducidad y el botón para copiarlo"
/>

Las mismas acciones están disponibles fuera de la interfaz de usuario:

| | API HTTP | CLI | MCP |
|---|---|---|---|
| Detalles (formato, páginas, páginas que lo referencian) | `GET /api/v1/documents/{id}/attachment` | `contextindex documents attachment <id>` | `get_document` (`attachment`) |
| El archivo original | `GET /api/v1/documents/{id}/file` (`?inline=true` para la vista previa) | `contextindex documents download <id> [--output file]` | – |
| Un enlace de descarga | `POST /api/v1/documents/{id}/download-link` | `contextindex documents download-link <id>` | `get_document` (`downloadLink`) |
| Descarga con un enlace | `GET /api/v1/attachments/download?token=…` (sin credenciales) | – | – |

MCP nunca devuelve los bytes sin procesar de un archivo: `get_document` de un adjunto devuelve su texto extraído, qué es (`attachment`: formato,
tipo MIME, tamaño, páginas o diapositivas, dimensiones de la imagen) y un `downloadLink` de corta duración. El enlace es absoluto cuando el
servidor conoce su dirección (`ContextIndex:PublicBaseUrl`, o la solicitud de la sesión MCP remota); con el servidor MCP local por stdio es
relativo al servidor web.

## Configuración {#settings}

Administración → Configuración → <span class="ci-ui" data-key="Attachments">Adjuntos</span>:

| Ajuste | Valor predeterminado | Intervalo |
|---|---|---|
| <span class="ci-ui" data-key="AttachmentsEnabled">Indexar adjuntos</span> | activado | desactivarlo elimina los adjuntos indexados en la siguiente ejecución |
| Archivos PDF, Word, PowerPoint, Excel, imágenes: activado/desactivado y <span class="ci-ui" data-key="AttachmentMaxSize">Tamaño máximo</span> | activado; 100, 50, 200, 50, 25 MB | de 1 MB a 4 GB |
| <span class="ci-ui" data-key="AttachmentsInCodeFolders">También en carpetas de código</span> | desactivado | |
| <span class="ci-ui" data-key="AttachmentPdfEngineReader">Leer los archivos PDF en un proceso aparte</span> | activado | |
| <span class="ci-ui" data-key="AttachmentOfficeEngineReader">Leer los archivos de Office con ContextIndex Engine</span> | activado | |
| <span class="ci-ui" data-key="AttachmentTimeout">Tiempo límite por archivo</span> | 120 s | de 10 a 1800 s |
| <span class="ci-ui" data-key="AttachmentLinkMinutes">Validez de los enlaces de descarga</span> | 10 min | de 1 a 60 min |

También se aplica el tamaño máximo de archivo del servidor, del proyecto y de la carpeta ([Archivos grandes](large-files.md)): un adjunto se
indexa cuando está por debajo de ambos límites. Cada cambio de la configuración se audita (`settings.updated`). Desde la línea de comandos:
`contextindex settings set --set attachmentPdfMaxMb=200 --set attachmentExcelEnabled=false`.

## Archivos que no se indexan {#skipped-files}

Un adjunto nunca se omite en silencio. Cada uno aparece en la página de la ejecución y en la pestaña de calidad del proyecto con su motivo:

| Motivo | Significado |
|---|---|
| <span class="ci-ui" data-key="FileLimitReason_encrypted">Protegido con contraseña</span> | Un archivo PDF o de Office que necesita una contraseña (su contenido está cifrado). |
| <span class="ci-ui" data-key="FileLimitReason_unreadable">Ilegible</span> | Un archivo dañado o truncado, un archivo que no es lo que dice su extensión, un contenedor sospechoso (un archivo de Office que se descomprimiría en más de 1 GB, o con una tasa de compresión extrema: una *bomba zip*), o una extracción que tardó más que el tiempo límite. |
| <span class="ci-ui" data-key="FileLimitReason_attachment-size">Adjunto demasiado grande</span> | Mayor que el tamaño máximo de su tipo. |

Los adjuntos muy largos se indexan en parte: como máximo 5000 páginas, diapositivas u hojas por archivo; la ejecución indica esos archivos con
el límite que se aplicó. Un archivo con más de 8 millones de caracteres de texto o 2 millones de celdas de hoja de cálculo no se indexa (los
lectores anteriores indexan su primera parte). Los archivos se leen como flujo (una copia
en un archivo temporal cuando el origen no admite búsqueda, por ejemplo un blob de Git grande), por lo que la memoria se mantiene acotada sea
cual sea su tamaño.

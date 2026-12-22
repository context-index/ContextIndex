---
title: "Conceptos y glosario"
description: "Proyectos, carpetas de origen, ejecuciones de indexación, fragmentos, embeddings, entidades, relaciones y su certeza, bases de datos de gestión y de conocimiento, modos local y central, MCP: qué significa cada término en ContextIndex."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Esta página explica los términos utilizados en todo ContextIndex y en esta documentación. Lea la primera sección una vez; utilice el
[glosario](#glossary) para consultar un término más adelante.

## Visión general {#the-big-picture}

```text
Project "orders"
├── Source folder "api"     (code, Git working tree)     ─┐
├── Source folder "docs"    (documentation)               ├─ indexing run ─► knowledge database of "orders"
└── Source folder "db"      (code: SQL)                  ─┘                  ├── documents and chunks
                                                                            ├── embeddings (vectors)
Project link: "orders" depends on "billing"                                 └── entities and relationships

Management database: users, roles, permissions, projects, folders, settings, indexing runs, audit
```

1. Un **proyecto** agrupa los orígenes que están relacionados entre sí, por ejemplo, una aplicación con su código, sus scripts de base de datos y su
   documentación.
2. Cada proyecto tiene una o varias **carpetas de origen**: carpetas del servidor o repositorios Git. Solo se leen.
3. Una **ejecución de indexación** lee las carpetas, divide cada archivo en **fragmentos**, calcula un **embedding** para cada fragmento y extrae
   **entidades** (clases, tablas, endpoints, …) y las **relaciones** entre ellas.
4. Todo esto se almacena en la **base de datos de conocimiento** propia del proyecto. Los usuarios, la configuración y la lista de proyectos se encuentran en la
   **base de datos de gestión**.
5. La **búsqueda**, el **grafo de conocimiento**, el **análisis de impacto**, el **chat de IA** y las **herramientas MCP** leen las bases de datos de conocimiento de los
   proyectos para los que usted tiene permiso de lectura.

## Proyectos y orígenes {#projects-and-sources}

**Proyecto.** La unidad de indexación, permisos y búsqueda. Tiene un identificador (letras minúsculas, dígitos, `-` y `_`; no se puede cambiar
posteriormente), un nombre, una descripción, una programación de indexación, un perfil de embeddings y una base de datos de conocimiento. El acceso de los usuarios se concede por
proyecto.

**Carpeta de origen.** Una carpeta que pertenece a un proyecto, introducida como una **ruta absoluta tal como la ve el servidor** (en un servidor de equipo, una
ruta del servidor, no de su equipo). Cada carpeta tiene un **nombre de carpeta** (un identificador breve utilizado en las rutas, por ejemplo, `docs`), un
**tipo** y sus propias reglas de archivos:

| Tipo | Qué se indexa de forma predeterminada |
|---|---|
| <span class="ci-ui" data-key="Documentation">Documentación</span> | Archivos Markdown, de texto, HTML, Mermaid y SVG, y scripts SQL |
| <span class="ci-ui" data-key="Code">Código</span> | Archivos de código fuente y de configuración de los lenguajes compatibles, además de archivos Markdown y de texto, y nombres de archivo conocidos, como `Dockerfile` o `Makefile` |
| <span class="ci-ui" data-key="KindMixed">Mixto</span> | Ambos |

Los tipos de archivo se pueden cambiar por carpeta (<span class="ci-ui" data-key="IncludeExtensions">Extensiones incluidas</span>, <span class="ci-ui" data-key="ExcludePatterns">Patrones
de exclusión</span>, <span class="ci-ui" data-key="MaxFileSizeKb">Tamaño máximo de archivo (KB)</span>, <span class="ci-ui" data-key="RespectGitIgnore">Respetar .gitignore</span>) y globalmente en
Administración → Configuración. Los archivos con secretos (`.env`, claves, certificados, archivos de credenciales) nunca se indexan. De forma predeterminada se indexan
archivos de hasta 256 MB (los proyectos y las carpetas pueden subirlo a 4 GB); los archivos de más de 16 MB se leen como flujo, consulte [Archivos grandes](../user-guide/large-files.md).

**Modo Git.** Cómo se lee una carpeta que es un repositorio Git:

| Modo | Significado |
|---|---|
| <span class="ci-ui" data-key="GitModeAuto">Automático</span> | Árbol de trabajo mediante Git cuando la carpeta es un repositorio. |
| <span class="ci-ui" data-key="GitModeWorkingTree">Árbol de trabajo</span> | Incluye los cambios locales sin confirmar (marcados como tales). |
| <span class="ci-ui" data-key="GitModeRef">Rama / etiqueta / commit</span> | Contenido confirmado de una referencia; el árbol de trabajo nunca se toca. |
| <span class="ci-ui" data-key="GitModeRemoteMirror">Réplica remota</span> | Réplica bare privada de un repositorio remoto en el directorio de datos. |
| <span class="ci-ui" data-key="GitModeNone">Solo sistema de archivos</span> | Enumeración simple de archivos, incluso dentro de un repositorio. |

**Ámbito** (<span class="ci-ui" data-key="ScopeLocal">local</span> o <span class="ci-ui" data-key="ScopeApproved">aprobado</span>): el contenido aprobado constituye el conocimiento central y revisado,
por ejemplo, la rama principal de un repositorio. Las búsquedas y las herramientas MCP pueden limitarse al contenido aprobado.

**Vínculo entre proyectos.** Una dependencia documentada entre dos proyectos (<span class="ci-ui" data-key="LinkDependsOn">Depende de</span>, <span class="ci-ui" data-key="LinkRelated">Relacionado</span>,
<span class="ci-ui" data-key="LinkSharesDatabase">Comparte base de datos</span>). Los vínculos permiten buscar entre proyectos y resolver referencias entre aplicaciones, por
ejemplo, un cliente que llama a un backend.

**Subproyecto.** Un proyecto encontrado en un manifiesto de compilación dentro de una carpeta de origen: un proyecto .NET de una solución, un paquete de un espacio de trabajo npm, un
módulo Go, un módulo Maven, etc. La indexación reconoce los subproyectos; no se configuran. Una carpeta de origen no es un
subproyecto.

## Indexación {#indexing}

**Ejecución de indexación.** Una pasada por las carpetas de un proyecto. Detecta archivos nuevos, modificados, renombrados y eliminados, lee y analiza los
modificados, enlaza las relaciones y calcula los embeddings que faltan. Su estado es <span class="ci-ui" data-key="JobQueued">En cola</span>,
<span class="ci-ui" data-key="DeletionRunning">En curso</span>, <span class="ci-ui" data-key="RunStatus_Succeeded">Correcto</span>, <span class="ci-ui" data-key="RunStatus_CompletedWithErrors">Completado con errores</span> (el contenido se puede buscar,
pero se produjeron errores en algunos archivos o carpetas), <span class="ci-ui" data-key="AccelerationState_failed">Error</span>, <span class="ci-ui" data-key="CloudDownloadStatus_cancelled">Cancelada</span> o
<span class="ci-ui" data-key="ChatStatusInterrupted">Interrumpida</span> (la aplicación se detuvo durante la ejecución).

**Indexación incremental.** Solo se vuelven a leer y analizar los archivos cuyo contenido ha cambiado (hashes de contenido, identificadores de blobs de Git, detección de
cambios de nombre). <span class="ci-ui" data-key="FullRebuild">Reconstrucción completa</span> vuelve a leer y analizar cada archivo y a generar sus embeddings.

**Modo de indexación** (programación):

| Modo | Cuándo se inicia una ejecución |
|---|---|
| <span class="ci-ui" data-key="IndexingModeManual">Manual</span> | Solo cuando lo inicia un usuario o la API. |
| <span class="ci-ui" data-key="IndexingModeInterval">Intervalo</span> | Vuelve a indexar los archivos modificados periódicamente (de forma predeterminada, cada 30 minutos). |
| <span class="ci-ui" data-key="IndexingModeWatch">Supervisión</span> | Supervisa las carpetas y vuelve a indexar poco después de los cambios. |
| <span class="ci-ui" data-key="EmbeddingChoiceDefaultProfile">Predeterminado del sistema</span> | Usa el valor predeterminado de la configuración de administración. |

Las ejecuciones también se inician al arrancar la aplicación (<span class="ci-ui" data-key="IndexOnStartup">Indexar al iniciar</span>), al guardar la configuración de un proyecto
y después de descargar un modelo de embeddings.

**Diagnóstico.** Un mensaje de una ejecución de indexación sobre un archivo, una carpeta o una etapa, con un nivel de gravedad (información, advertencia, error). Se muestra en
Supervisión → Trabajos de indexación.

**Analizador.** El componente que interpreta un tipo de archivo: Roslyn para C#, un analizador sintáctico de T-SQL y DDL para SQL, un analizador sintáctico de Dart, analizadores de Markdown,
Mermaid y diagramas HTML/SVG, un analizador estructural para más de 25 lenguajes adicionales y un analizador que reconoce las rutas de claves de los archivos de
configuración. Los plugins pueden añadir analizadores.

## Documentos, fragmentos y embeddings {#documents-chunks-and-embeddings}

**Documento.** Un archivo indexado en una carpeta (y, para las referencias de Git, en una rama).

**Fragmento.** Una sección de un documento que se busca y se cita de forma independiente: una sección de Markdown, una declaración de clase o método, una
ruta de claves de un archivo de configuración. Cada fragmento conserva sus números de línea, por lo que cada resultado se puede citar como `file:line`.

**Embedding.** Un vector de números (por ejemplo, 384) que describe el significado de un fragmento. Dos textos con un significado similar tienen
vectores similares, y la búsqueda semántica aprovecha esta propiedad. Los embeddings se calculan localmente mediante un **modelo de embeddings**.

**Modelo de embeddings.** Una pequeña red neuronal que convierte texto en vectores. El modelo predeterminado es **multilingual-e5-small** (unos 135 MB,
rápido en la CPU); los modelos más grandes del catálogo ofrecen mayor calidad. Los modelos se descargan en IA → Modelos y embeddings.

**Perfil de embeddings.** Determina qué modelo (o qué servidor local de embeddings) utiliza un proyecto. Los vectores de distintos modelos nunca se mezclan:
al cambiar el modelo de un proyecto, se vuelven a generar los embeddings del proyecto en su siguiente ejecución de indexación. Nunca se generan dos veces embeddings para un texto que no ha cambiado.

**Embeddings pendientes.** Fragmentos que están indexados pero aún no tienen vector (falta el modelo o la generación de embeddings sigue en curso). La búsqueda por palabras clave
los encuentra; la búsqueda semántica no los encuentra hasta que se generan sus embeddings.

**Modos de búsqueda.**

| Modo | Cómo encuentra los resultados |
|---|---|
| Palabras clave | Palabras e identificadores en el texto (clasificación BM25). Encuentra nombres exactos. |
| Semántica | Vectores cercanos al vector de su pregunta. Encuentra texto con el mismo significado expresado con otras palabras o en otro idioma. |
| Híbrida (predeterminado) | Ambos, combinados en una única clasificación (fusión por rango recíproco). |

## Entidades, relaciones y evidencias {#entities-relationships-and-evidence}

**Entidad.** Algo que los analizadores han reconocido: una aplicación, un servicio, una funcionalidad, una clase, un método, un endpoint, una tabla, una
columna, una clave, un índice, un desencadenador, un procedimiento, un archivo. Las entidades tienen una clave como `table:sales.orders`.

**Relación.** Una conexión dirigida entre dos entidades: una llamada, una herencia, una importación, una referencia, una clave externa, un
desencadenador en una tabla, un vínculo de documentación. Cada relación incluye su **evidencia** (el archivo y las líneas donde se ha encontrado) y una
**certeza**:

| Certeza | Significado | Se muestra de forma predeterminada |
|---|---|---|
| **verificado** | Demostrada por un analizador sintáctico o un compilador a partir de un artefacto de origen (una restricción DDL, un símbolo de C# resuelto). | sí |
| **documentado** | Indicada explícitamente en la documentación (tablas estructuradas, diagramas, metadatos iniciales, vínculos). | sí |
| **inferido** | Deducida mediante heurísticas (coincidencias de nombres, menciones en el texto): solo es una relación *posible*. | no, solo si se solicita |
| **desconocido** | No se ha podido determinar el destino o la naturaleza (referencia sin resolver o ambigua). | como referencias sin resolver |

**Grafo de conocimiento.** Todas las entidades y relaciones de los proyectos para los que usted tiene permiso de lectura, conectadas entre proyectos mediante vínculos entre proyectos.

**Análisis de impacto.** Sigue las relaciones desde una entidad, en sentido descendente o ascendente, para mostrar qué puede verse afectado al modificarla,
agrupado por tipo, con las rutas, los ciclos y una nota sobre el grado de integridad del análisis.

## Bases de datos y almacenamiento {#databases-and-storage}

**Base de datos de gestión.** Una por instalación. Contiene los usuarios, roles, permisos, claves de API, clientes OAuth, configuración, proyectos y
sus carpetas, ejecuciones de indexación, notificaciones, supervisión y registro de auditoría. Puede ser SQLite (`contextindex.db` en el directorio de datos) o una
base de datos PostgreSQL. Se elige en la [configuración inicial](./first-run-setup).

**Base de datos de conocimiento** (base de datos del proyecto). Una por proyecto. Contiene los documentos, fragmentos, vectores, entidades y
relaciones del proyecto. Puede utilizar archivos SQLite en el directorio de datos (`projects/<project-id>-<hash>.db`) o bases de datos PostgreSQL en el servidor configurado
(`ci_<project-id>_<hash>`). Cada proyecto puede utilizar un proveedor distinto; la búsqueda funciona entre todos ellos.

**Base de datos compartida.** Un modo de compatibilidad: el conocimiento del proyecto se almacena en tablas compartidas de la base de datos de gestión en lugar de en una
base de datos propia. Lo utilizan los proyectos creados antes de que existieran las bases de datos por proyecto.

**Conexión de base de datos.** El único servidor PostgreSQL guardado (Administración → Conexiones de base de datos), que crea y abre las
bases de datos PostgreSQL de los proyectos. Tiene un **usuario de aprovisionamiento** (necesita `CREATEDB`; es propietario de las bases de datos de los proyectos y de su esquema) y un
**usuario en tiempo de ejecución** opcional (sin `CREATEDB`; lee y escribe).

**pgvector.** La extensión de PostgreSQL que almacena vectores y permite buscarlos mediante un índice HNSW. Es obligatoria en PostgreSQL.

**Directorio de datos.** La carpeta con todo lo que ContextIndex almacena localmente: las bases de datos SQLite, `database.json` (qué base de datos de gestión
se utiliza), el **anillo de claves** (`keys/`, las claves que cifran contraseñas, cookies y claves OAuth), modelos, réplicas de Git, plugins y
copias de seguridad. Consulte [El directorio de datos](../administration/data-directory).

## Implementación {#deployment}

**Modo local** (el predeterminado). Una instalación personal: el host web solo escucha en `127.0.0.1:5184`, solo acepta los nombres de host
`localhost`, `127.0.0.1` y `[::1]`, y se puede indexar cualquier carpeta local.

**Modo central.** Un servidor de equipo: HTTPS detrás de un proxy inverso (cookies seguras, HSTS, encabezados reenviados por proxies de confianza); solo
se pueden indexar las carpetas situadas bajo las raíces de origen configuradas (`ContextIndex:AllowedSourceRoots`). Consulte [Modos de implementación](../administration/deployment-modes).

**Token de configuración.** Un código de un solo uso que se muestra en la consola y en el registro del servidor mientras no exista ningún usuario, válido durante 30 minutos. Toda
configuración inicial lo requiere, incluso en el mismo equipo, para que solo alguien con acceso al servidor pueda crear el primer administrador.

**Host web y CLI.** El host web (`ContextIndex.Web`) ejecuta la interfaz, la API, el endpoint MCP remoto y la indexación en
segundo plano. La CLI (`contextindex`) ejecuta las mismas funciones en un terminal y el servidor MCP local. Ambos utilizan el mismo directorio de datos; un
archivo de bloqueo por proyecto garantiza que solo uno de ellos indexe un proyecto a la vez.

## Usuarios y acceso {#users-and-access}

**Roles.**

| Rol | Significado |
|---|---|
| <span class="ci-ui" data-key="RoleAdministrator">Administrador</span> | Acceso completo, incluidos usuarios, configuración y todos los proyectos. |
| <span class="ci-ui" data-key="RoleMaintainer">Mantenedor</span> | Administra los proyectos con una concesión de administración; lee los proyectos concedidos. |
| <span class="ci-ui" data-key="RoleReader">Lector</span> | Lee los proyectos concedidos y nunca administra ninguno: el rol limita cada concesión, también las concesiones de administración a sus grupos del proveedor de identidad. |

**Permiso de proyecto** (concesión). Acceso de lectura o administración a un proyecto (o `*` para todos los proyectos) para un usuario, un rol o un grupo del
proveedor de identidad.

**Clave de API.** Una clave (`cix_…`) para la API HTTP y MCP remoto, propiedad de un usuario y limitada a los proyectos de ese usuario. De solo lectura salvo que se haya elegido acceso de escritura o de administración para la API HTTP. Se puede revocar.

**Inicio de sesión único (OIDC).** Inicio de sesión con el proveedor de identidad de la empresa mediante OpenID Connect, además de las cuentas locales.

## IA {#ai}

**MCP (Model Context Protocol).** La interfaz estándar que utilizan los agentes de programación para llamar a herramientas. ContextIndex ofrece herramientas integradas de solo lectura (consulte la [referencia de herramientas](../mcp/tools.md)),
localmente mediante **stdio** (`contextindex mcp`, iniciado por el agente) y de forma remota mediante **Streamable HTTP** en `/mcp` (clave de API u OAuth).

**Chat de IA.** Opcional, activado de forma predeterminada; necesita un modelo descargado. Un modelo de lenguaje local responde a las preguntas sobre sus proyectos a partir de la evidencia que
encuentra la búsqueda, con citas validadas.

**Modelo de chat.** Un archivo de modelo de lenguaje en formato GGUF, descargado del catálogo seleccionado (Qwen3, Gemma 3, Phi-4-mini, IBM
Granite) y ejecutado por **llama.cpp** dentro de ContextIndex, en la CPU o en una GPU mediante **Vulkan**.

**Asignación fija.** Asignar un modelo de chat a un dispositivo (una GPU o solo la CPU) en lugar de utilizar la asignación automática.

## Glosario {#glossary}

| Término | Definición breve | Sección |
|---|---|---|
| Analizador | Interpreta un tipo de archivo y extrae fragmentos y entidades | [Indexación](#indexing) |
| Clave de API | Clave `cix_…` para la API y MCP remoto, de solo lectura de forma predeterminada | [Usuarios y acceso](#users-and-access) |
| Aprobado (ámbito) | Contenido central y revisado de una carpeta | [Proyectos y orígenes](#projects-and-sources) |
| Modo central | Modo de servidor de equipo con HTTPS | [Implementación](#deployment) |
| Certeza | verificado, documentado, inferido, desconocido | [Entidades, relaciones y evidencias](#entities-relationships-and-evidence) |
| Fragmento | Sección de un documento que se puede buscar y citar | [Documentos, fragmentos y embeddings](#documents-chunks-and-embeddings) |
| Directorio de datos | Carpeta local con bases de datos, claves y modelos | [Bases de datos y almacenamiento](#databases-and-storage) |
| Diagnóstico | Mensaje de una ejecución de indexación | [Indexación](#indexing) |
| Documento | Un archivo indexado | [Documentos, fragmentos y embeddings](#documents-chunks-and-embeddings) |
| Embedding | Vector que describe el significado de un fragmento | [Documentos, fragmentos y embeddings](#documents-chunks-and-embeddings) |
| Perfil de embeddings | El modelo del que proceden los vectores de un proyecto | [Documentos, fragmentos y embeddings](#documents-chunks-and-embeddings) |
| Entidad | Elemento reconocido: clase, tabla, endpoint, … | [Entidades, relaciones y evidencias](#entities-relationships-and-evidence) |
| Evidencia | Archivo y líneas donde se ha encontrado una relación | [Entidades, relaciones y evidencias](#entities-relationships-and-evidence) |
| Modo Git | Cómo se lee una carpeta de un repositorio | [Proyectos y orígenes](#projects-and-sources) |
| Búsqueda híbrida | Combinación de la búsqueda por palabras clave y la búsqueda semántica | [Documentos, fragmentos y embeddings](#documents-chunks-and-embeddings) |
| Análisis de impacto | Qué puede verse afectado por un cambio | [Entidades, relaciones y evidencias](#entities-relationships-and-evidence) |
| Ejecución de indexación | Una pasada por las carpetas de un proyecto | [Indexación](#indexing) |
| Anillo de claves | Claves en `keys/` que cifran secretos y cookies | [Bases de datos y almacenamiento](#databases-and-storage) |
| Base de datos de conocimiento | Base de datos propia de un proyecto | [Bases de datos y almacenamiento](#databases-and-storage) |
| Modo local | Modo personal, solo mediante la interfaz de bucle local | [Implementación](#deployment) |
| Base de datos de gestión | Usuarios, configuración, proyectos, ejecuciones | [Bases de datos y almacenamiento](#databases-and-storage) |
| MCP | Interfaz de herramientas para agentes de programación | [IA](#ai) |
| pgvector | Extensión de PostgreSQL para vectores | [Bases de datos y almacenamiento](#databases-and-storage) |
| Proyecto | Unidad de indexación, permisos y búsqueda | [Proyectos y orígenes](#projects-and-sources) |
| Vínculo entre proyectos | Dependencia documentada entre proyectos | [Proyectos y orígenes](#projects-and-sources) |
| Usuario de aprovisionamiento | Rol de PostgreSQL con CREATEDB que es propietario de las bases de datos de los proyectos | [Bases de datos y almacenamiento](#databases-and-storage) |
| Relación | Conexión dirigida entre dos entidades | [Entidades, relaciones y evidencias](#entities-relationships-and-evidence) |
| Usuario en tiempo de ejecución | Rol opcional de PostgreSQL sin CREATEDB para lecturas y escrituras | [Bases de datos y almacenamiento](#databases-and-storage) |
| Token de configuración | Código de un solo uso que siempre se solicita en la configuración inicial | [Implementación](#deployment) |
| Carpeta de origen | Una carpeta o un repositorio de un proyecto | [Proyectos y orígenes](#projects-and-sources) |
| Subproyecto | Un proyecto encontrado en un manifiesto de compilación | [Proyectos y orígenes](#projects-and-sources) |

## Páginas relacionadas {#related-pages}

- [¿Qué es ContextIndex?](./what-is-contextindex)
- [Cómo funciona la indexación](./how-indexing-works)
- [Proyectos](../user-guide/projects) y [Buscar](../user-guide/search)
- [Modos de implementación](../administration/deployment-modes)
- [El directorio de datos](../administration/data-directory)

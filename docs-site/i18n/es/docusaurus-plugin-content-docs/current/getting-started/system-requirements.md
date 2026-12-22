---
title: "Requisitos del sistema"
description: "Sistemas operativos, procesador, memoria y disco para la indexación y los modelos de IA locales, aceleración por GPU y bases de datos opcionales, con cifras medidas."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

ContextIndex funciona en un equipo de desarrollo corriente. Solo se necesita el propio programa: no hace falta instalar .NET (los archivos de versión
incluyen el entorno de ejecución), ni disponer de un servidor de bases de datos, una GPU, Docker o un servicio en la nube. Esta página detalla los requisitos de cada componente, con
las cifras medidas durante el desarrollo.

## De un vistazo {#at-a-glance}

| | Mínimo | Recomendado |
|---|---|---|
| Sistema operativo | Windows x64 o ARM64, Linux x64 o ARM64, macOS en Apple Silicon (consulte [más abajo](#operating-systems)) | Windows 10/11 x64 o una distribución actual de Linux x64 |
| Procesador | Cualquier procesador x64 o ARM64 | 8 núcleos o más para repositorios grandes y el chat de IA local |
| Memoria (RAM) | 4 GB para la indexación y la búsqueda | 16 GB con el chat de IA local (modelos de 4B) |
| Disco | Aproximadamente 1 GB para el programa, el modelo de embeddings predeterminado y proyectos pequeños | Varios GB por repositorio grande, más los modelos de chat (de 0.5 a 5 GB cada uno) |
| GPU | Ninguna | Una GPU con Vulkan 1.2 y un controlador actualizado acelera el chat de IA local entre 5 y 6 veces |
| Base de datos | Ninguna (SQLite está integrado) | PostgreSQL 13 o posterior con pgvector para servidores de equipo y proyectos muy grandes |
| Navegador | Un navegador actualizado | – |

## Sistemas operativos {#operating-systems}

| Plataforma | Archivo de versión | Estado |
|---|---|---|
| Windows x64 | `win-x64` (`.zip`) | Verificado: compilación completa y conjuntos de pruebas |
| Linux x64 (glibc) | `linux-x64` (`.tar.gz`) | Verificado en Ubuntu 26.04 |
| Linux ARM64 | `linux-arm64` (`.tar.gz`) | Compilado y probado en integración continua |
| macOS en Apple Silicon | `osx-arm64` (`.tar.gz`) | Compilado y probado en integración continua |
| Windows ARM64 | `win-arm64` (`.zip`) | Compilado, instalado e iniciado en integración continua (Windows 11 en ARM); [limitaciones](#windows-arm64-and-intel-macs) |
| macOS en Intel | Ninguno: solo el [agente cliente](../installation/client-agent.md) (`osx-x64`) | El servidor no se ejecuta en los Mac con Intel; [motivo](#windows-arm64-and-intel-macs) |
| Docker | Imagen para `linux/amd64` y `linux/arm64` | Compilada y probada en integración continua |

Linux con musl (como Alpine) no dispone de archivo de versión. Se puede compilar a partir del código fuente con `dotnet publish -r <runtime>` y el
SDK de .NET 11; no se ha probado.

### Windows ARM64 y Mac con Intel {#windows-arm64-and-intel-macs}

| | Windows ARM64 (`win-arm64`) | macOS en Intel (`osx-x64`) |
|---|---|---|
| Servidor y CLI | Sí: archivo de versión, MSI y CLI como herramienta de .NET | No |
| Embeddings (ONNX) | GPU mediante DirectML, como en Windows x64, o la CPU | - |
| Chat de IA local (llama.cpp) | Solo CPU: llama.cpp no tiene compilación Vulkan para ARM64 | - |
| Agente cliente | Archivo comprimido, MSI y herramienta de .NET | Archivo comprimido, pkg y herramienta de .NET |

**Windows ARM64** dispone de todas las funciones: indexación, búsqueda, las herramientas MCP, los embeddings y el chat de IA local. Solo el chat de IA local
se ejecuta en la CPU. El panel lo indica: en **IA → Modelos de IA locales**, el estado de la GPU muestra que la aceleración por GPU no está disponible en este
sistema y que los modelos se ejecutan en la CPU. Windows en ARM también ejecuta el archivo de versión `win-x64` mediante emulación; el archivo nativo `win-arm64`
es más rápido y utiliza menos memoria.

**Los Mac con Intel** solo disponen del agente cliente. ONNX Runtime, que calcula los embeddings, no tiene compilación para Mac con Intel posterior a la versión 1.23.2, y
ContextIndex no distribuye una versión antigua de ONNX Runtime sin actualizaciones de seguridad. El agente no necesita ONNX Runtime: solo sube archivos, y el
servidor los indexa. Ejecute el servidor en otro equipo (Windows, Linux, un Mac con Apple Silicon o Docker) y conecte el Mac con Intel
con el [agente cliente](../installation/client-agent.md).

Los archivos de versión son **autónomos**: contienen el entorno de ejecución de .NET 11. Una compilación a partir del código fuente que no sea autónoma necesita
el entorno de ejecución de ASP.NET Core 11 en el equipo. La [CLI como herramienta de .NET](../cli/index.md#net-tool), opcional, también depende del framework: 
necesita el SDK de .NET 11 (que incluye los entornos de ejecución de .NET 11 y ASP.NET Core 11 que utiliza) y está disponible para `win-x64`, `win-arm64`,
`linux-x64`, `linux-arm64` y `osx-arm64`.

En Linux se utilizan algunas bibliotecas del sistema:

| Biblioteca | Necesaria para | Paquete (Debian/Ubuntu) |
|---|---|---|
| ICU | Globalización de .NET (siempre) | `libicu*` (instalado en casi todas las distribuciones) |
| Entorno de ejecución de OpenMP | Chat de IA local (opcional) | `libgomp1` |
| Cargador de Vulkan y un controlador de GPU | Aceleración por GPU del chat de IA local (opcional) | `libvulkan1` y Mesa o el controlador de NVIDIA |
| Git | Indexación con reconocimiento de Git: ramas, commits, cambios sin confirmar, referencias de Git y réplicas remotas (opcional, recomendado) | `git` |

Git también es opcional en Windows y macOS. Sin él, las carpetas se leen como carpetas normales: la página muestra
<span class="ci-ui" data-key="GitNotAvailableHint">Instale Git y haga que esté disponible en el PATH para indexar referencias de Git y mostrar información del repositorio.</span>

## Procesador {#processor}

No se exige ningún conjunto mínimo de instrucciones. El entorno de ejecución de IA local selecciona al iniciarse la variante de CPU más rápida (AVX-512, AVX2, AVX o ninguna en x64;
ARM64 tiene su propia compilación).

Cómo se utiliza el procesador:

- **La indexación** utiliza como máximo una parte de los subprocesos del procesador, de forma predeterminada el **50 %** (ajuste <span class="ci-ui" data-key="IndexingMaxCpuPercent">Límite de CPU para la
  indexación</span> en Administración → Configuración, de 10 a 100 %). La búsqueda, el chat y la interfaz no están limitados, por lo que el equipo sigue
  respondiendo mientras se indexa un repositorio grande.
- **La generación de embeddings** (el cálculo de los vectores para la búsqueda semántica) está limitada por la capacidad de la CPU y ejecuta un proceso de trabajo por núcleo físico dentro de ese límite.
- **El chat de IA local** utiliza de forma predeterminada la mitad de los procesadores lógicos cuando hay más de 4 (ajuste *Subprocesos*).
- **En reposo**, el host web utiliza aproximadamente un 1 % de CPU.

## Memoria {#memory}

### Indexación y búsqueda {#indexing-and-search}

Mediciones con un repositorio grande (dotnet/efcore: 6386 archivos, 5530 indexados; SQLite; AMD Ryzen AI 9 HX 370 con 12 núcleos):

| Operación | Hora | Memoria máxima del proceso |
|---|---|---|
| Indexación completa, sin modelo de embeddings | De 180 a 220 s | 2.0 GB |
| Ejecución incremental, sin cambios | De 11 a 13 s | 0.36 GB |
| Ejecución incremental, con 10 archivos C# modificados | 18 s | 1.2 GB |
| Generación de embeddings con el modelo predeterminado (multilingual-e5-small int8) en la CPU | ≈ 56 fragmentos/s | 0.8 GB |

Como punto de partida para un servidor: **2 vCPU y 4 GB de RAM** para decenas de miles de documentos y unos 20 usuarios simultáneos. Se trata de una
estimación, no de una medición a esa escala; realice mediciones con sus propias fuentes antes de dimensionar un servidor de equipo.

Con SQLite, los vectores de un proyecto se cargan en memoria en la primera búsqueda semántica: ocupan aproximadamente una cuarta parte de su tamaño en formato float (int8),
por ejemplo, ≈ 90 MB para 117 000 vectores de 768 dimensiones. Se liberan tras 15 minutos sin búsquedas semánticas, o tras un
minuto si hay presión de memoria. Para los proyectos muy grandes es preferible [PostgreSQL con pgvector](../installation/postgresql), que mantiene los
vectores en la base de datos.

### Chat de IA local (opcional) {#local-ai-chat-optional}

Un modelo de lenguaje necesita memoria para su archivo y su caché de contexto, **además de** la que utiliza ContextIndex. Estas son las estimaciones con el contexto predeterminado de
8192 tokens:

| Modelo (catálogo) | Parámetros | Descargar | Memoria con un contexto de 8k |
|---|---|---|---|
| Qwen2.5 0.5B Instruct Q4_K_M | 0.5 B | 0.46 GB | ≈ 1.0 GB |
| IBM Granite 3.3 2B Instruct Q4_K_M | 2.5 B | 1.44 GB | ≈ 2.5 GB |
| Qwen3-VL 2B Instruct Q4_K_M | 2 B | 1.45 GB | ≈ 2.8 GB |
| Qwen3 1.7B Q8_0 | 1.7 B | 1.71 GB | ≈ 3.0 GB |
| IBM Granite 4.0 Micro Q4_K_M | 3 B | 1.96 GB | ≈ 3.0 GB |
| Gemma 3 4B Instruct Q4_K_M | 3.9 B | 2.32 GB | ≈ 3.1 GB |
| Phi-4-mini Instruct Q4_K_M | 3.8 B | 2.32 GB | ≈ 3.8 GB |
| Qwen3 4B Q4_K_M (recomendado) | 4.0 B | 2.33 GB | ≈ 3.9 GB |
| Qwen3 8B Q4_K_M | 8.2 B | 4.68 GB | ≈ 6.2 GB |
| Qwen3-VL 8B Instruct Q4_K_M | 8 B | 5.38 GB | ≈ 6.9 GB |

- **16 GB de RAM** es un mínimo holgado para los modelos de 4B junto con el propio ContextIndex; Qwen3 8B necesita 16 GB o más.
- Cada chat adicional que se ejecute en paralelo con un modelo necesita una caché de contexto más (por ejemplo, 0.75 GB para Qwen3 1.7B con 8192 tokens).
- ContextIndex comprueba la memoria antes de cargar un modelo. De forma predeterminada, los modelos cargados pueden utilizar el **75 %** de la memoria (ajuste <span class="ci-ui" data-key="AiRtBudget">Presupuesto de memoria
  para modelos</span>, de 20 a 95 %), y se cargan como máximo 2 modelos al mismo tiempo. En un contenedor se tiene en cuenta el límite de memoria del contenedor,
  no la memoria del host.
- El catálogo de modelos marca cada modelo con <span class="ci-ui" data-key="AiFits">Adecuado para este equipo</span>, <span class="ci-ui" data-key="AiTight">Memoria justa</span>
  (más del 75 % de la memoria disponible) o <span class="ci-ui" data-key="AiTooLarge">Demasiado grande para este equipo</span>.

## GPU (opcional) {#gpu-optional}

**Nunca se necesita** una GPU. ContextIndex la utiliza en dos componentes:

| Componente | Compatibilidad con GPU | Sin GPU |
|---|---|---|
| **Chat de IA local** (llama.cpp) | Windows x64, Linux x64 · Vulkan / macOS (Apple Silicon) · Metal. [Compatibilidad con GPU por sistema operativo](../plugins/gpu-support.mdx) | CPU |
| **Embeddings** (ONNX) | Windows (x64 y ARM64) · DirectML / macOS (Apple Silicon) · CoreML / Linux (glibc) · WebGPU (Vulkan). [Compatibilidad con GPU por sistema operativo](../plugins/gpu-support.mdx) | CPU |

Mediciones con un portátil de referencia (AMD Ryzen AI 9 HX 370, 32 GB, NVIDIA GeForce RTX 5080 Laptop GPU con 16 GB):

| Modelo | Generación en la CPU | Generación en la GPU | Memoria de vídeo |
|---|---|---|---|
| Qwen3 1.7B Q8_0 | De 25 a 28 tokens/s | De 144 a 156 tokens/s | 2.5 GB |
| Qwen3 4B Q4_K_M | De 21 a 23 tokens/s | 116 tokens/s | 3.3 GB |
| Qwen3 8B Q4_K_M | De 12 a 13 tokens/s | De 61 a 63 tokens/s | 5.4 GB |

- **Las GPU integradas** comparten la memoria del sistema. Solo se utilizan cuando no se puede utilizar ninguna GPU dedicada, o cuando usted las selecciona, y solo
  si una breve autoprueba demuestra que alcanzan al menos el 90 % de la velocidad de la CPU. Algunas GPU integradas son más lentas que la CPU o fallan con su
  controlador; en ese caso, ContextIndex sigue utilizando la CPU e indica el motivo.
- **Las GPU pequeñas** (de 2 a 4 GB) ejecutan parte de un modelo cuando al menos la mitad de sus capas caben en la memoria de vídeo libre.
- La primera respuesta tras instalar ContextIndex o un controlador nuevo es más lenta una sola vez (unos 13 s medidos), mientras el controlador compila sus
  shaders.

Si no se utiliza la GPU aunque haya una instalada, consulte [No se utiliza la GPU](../troubleshooting/gpu-not-used).

## Disco {#disk}

| Qué | Tamaño |
|---|---|
| El programa (archivo de versión, extraído) | Aplicación .NET autónoma con las bibliotecas nativas de su plataforma. El entorno de ejecución de IA local añade entre 6 MB (macOS ARM64) y 30 MB (Linux x64); el backend de GPU Vulkan añade 52 MB (Windows x64) o 55 MB (Linux x64). |
| Modelo de embeddings predeterminado (multilingual-e5-small, int8) | Aproximadamente 135 MB de descarga |
| Otros modelos de embeddings del catálogo | De 217 MB (EmbeddingGemma 300M) a 2.4 GB (Qwen3-Embedding 0.6B) |
| Modelos de chat | De 0.46 GB a 4.68 GB cada uno (consulte la tabla anterior) |
| Índice de un proyecto | Depende de las fuentes y del modelo de embeddings. Mediciones: dotnet/efcore con 5530 documentos y 72 340 fragmentos (vectores de 384 dimensiones) = base de datos SQLite de **853 MB**; un proyecto con 16 000 documentos y 117 000 fragmentos (vectores de 768 dimensiones) = **1.4 GB** |
| Copias de seguridad | Una copia de seguridad antes de cada actualización de la base de datos y cada vez que se ejecuta `contextindex backup`: una copia completa de las bases de datos SQLite. Las copias de seguridad nunca se eliminan automáticamente. |

Todo se almacena en el [directorio de datos](../administration/data-directory). Asegúrese de que la unidad que lo contiene tenga espacio para los índices, los
modelos y al menos una copia más de las bases de datos: las actualizaciones no se ejecutan sin una copia de seguridad verificada, y el mensaje indica cuánto
espacio falta.

## Bases de datos {#databases}

| | SQLite (predeterminado) | PostgreSQL con pgvector |
|---|---|---|
| Instalación | Ninguna: integrado | PostgreSQL **13 o posterior** con la extensión **pgvector** |
| Rol | – | Un rol con **CREATEDB** (cada proyecto tiene su propia base de datos) |
| Adecuado para | Un solo equipo; proyectos de hasta unos 50 000 fragmentos o 1 GB por base de datos de proyecto | Servidores de equipo, muchos usuarios, proyectos muy grandes |

ContextIndex recomienda PostgreSQL para un proyecto de SQLite que supere los 50 000 fragmentos o 1 GB (lo muestra en la página del proyecto y
notifica a los administradores una sola vez). Consulte [SQLite](../installation/sqlite) y [PostgreSQL con pgvector](../installation/postgresql).

## Red {#network}

- **El modo local** (predeterminado) solo escucha en `127.0.0.1:5184`: no se puede acceder desde otros equipos y no se necesita ninguna regla de
  cortafuegos.
- **Un servidor de equipo** se ejecuta en modo central detrás de un proxy inverso con HTTPS. La interfaz web mantiene una conexión activa (WebSocket);
  el proxy debe permitir las solicitudes de actualización a WebSocket.
- **Las descargas** de modelos necesitan acceso HTTPS a `huggingface.co` y su CDN (`*.hf.co`), o a una réplica configurada por un administrador.
  Los modelos también se pueden copiar manualmente en equipos sin acceso a Internet.

## Páginas relacionadas {#related-pages}

- [Inicio rápido](./quick-start)
- [Instalación](../installation/)
- [Modelos de IA locales](../user-guide/local-ai-models)
- [No se utiliza la GPU](../troubleshooting/gpu-not-used)

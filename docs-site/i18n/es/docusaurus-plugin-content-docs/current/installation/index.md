---
title: "Instalación"
description: "Elija cómo instalar ContextIndex: archivo de versión para cada plataforma, Docker, SQLite o PostgreSQL; qué se instala y dónde."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

ContextIndex se instala con un paquete de instalación nativo (Windows, macOS, Debian, Ubuntu, Fedora, RHEL), extrayendo un archivo comprimido o
iniciando un contenedor. El archivo comprimido no necesita instalador, entrada de registro ni cambios en todo el sistema: el programa es una carpeta, y
todo lo que guarda está en su **directorio de datos**.

## Elija su instalación {#choose-your-installation}

| Situación | Instalación | Base de datos | Modo |
|---|---|---|---|
| Su propio PC con Windows | [Windows](./installation/windows) | [SQLite](./installation/sqlite) | Local |
| Su propia estación de trabajo con Linux | [Linux](./installation/linux) | SQLite | Local |
| Un Mac con Apple Silicon | [macOS](./installation/macos) | SQLite | Local |
| Una prueba rápida, o si suele utilizar contenedores | [Docker](./installation/docker) | SQLite | Local |
| Un servidor para un equipo | [Linux](./installation/linux) con un servicio de systemd, o [Docker](./installation/docker) con el archivo complementario de PostgreSQL | [PostgreSQL con pgvector](./installation/postgresql) | [Central](./administration/deployment-modes) |

Todas las instalaciones ofrecen las mismas funciones. La aceleración por GPU del chat de IA local solo está disponible en los archivos de versión para
Windows x64 y Linux x64 (consulte [Requisitos del sistema](./getting-started/system-requirements#gpu-optional)); en Windows ARM64 se ejecuta en
la CPU. Los Mac con Intel solo disponen del [agente cliente](./installation/client-agent), no del servidor
([Windows ARM64 y Mac con Intel](./getting-started/system-requirements#windows-arm64-and-intel-macs)).

## Qué se instala y dónde {#what-is-installed-where}

| Componente | Ubicación | Se sustituye al actualizar |
|---|---|---|
| El programa: `web/` (host web) y `cli/` (herramienta de línea de comandos y servidor MCP local) | La carpeta en la que extraiga el archivo, o la imagen del contenedor | sí: una carpeta nueva por versión |
| Los datos: bases de datos, anillo de claves, modelos, réplicas de Git, plugins, copias de seguridad | El [directorio de datos](./administration/data-directory) | no: se conservan y se actualizan en su ubicación |
| Bases de datos PostgreSQL (solo con PostgreSQL) | Su servidor PostgreSQL | no: se actualizan con `contextindex migrate --confirm-backup` |

El directorio de datos predeterminado:

| Plataforma | Directorio de datos |
|---|---|
| Windows | `%LOCALAPPDATA%\ContextIndex` |
| macOS | `~/Library/Application Support/ContextIndex` |
| Linux | `$XDG_DATA_HOME/contextindex`; en su defecto, `~/.local/share/contextindex` |
| Docker | `/data` en el contenedor (el volumen `contextindex-data`) |

El valor predeterminado depende de la **cuenta de usuario** que ejecute ContextIndex. Para utilizar otra carpeta, establezca la variable de entorno
`ContextIndex__DataDirectory` (o `CONTEXTINDEX_DATA`) para el host web **y** para la CLI y el servidor MCP, o pase `--data <folder>`
a la CLI.

## Paquetes de instalación {#installer-packages}

Para **un equipo que ejecuta ContextIndex de forma permanente**, el paquete de instalación es la vía más sencilla: instala el programa, añade
el comando `contextindex` al `PATH` y registra e inicia el servicio (`contextindex service install`). Cada versión incluye estos
paquetes junto a los archivos comprimidos:

| Archivo | Para | Se instala en |
|---|---|---|
| `contextindex-<version>-win-x64.msi`, `contextindex-<version>-win-arm64.msi` | Windows x64, Windows ARM64 | `C:\Program Files\ContextIndex` |
| `contextindex-<version>-osx-arm64.pkg` | macOS con Apple Silicon | `/usr/local/contextindex` |
| `contextindex-<version>-linux-x64.deb`, `contextindex-<version>-linux-arm64.deb` | Debian y Ubuntu | `/opt/contextindex` |
| `contextindex-<version>-linux-x64.rpm`, `contextindex-<version>-linux-arm64.rpm` | Fedora, RHEL y distribuciones compatibles | `/opt/contextindex` |

Todos los paquetes figuran en `SHA256SUMS.txt` ([Verificar una descarga](./installation/verify-download)). Los comandos y lo que hace cada paquete
están en las páginas de cada plataforma: [Windows](./installation/windows#installer-package), [macOS](./installation/macos#installer-package),
[Linux](./installation/linux#installer-package). El servicio tiene su **propio directorio de datos**, no el de su cuenta de usuario, y
al quitar un paquete nunca se borra. Para el uso personal con su propia cuenta, donde ContextIndex conserva su directorio de datos (y, en
Windows, la GPU), el archivo comprimido sigue siendo la mejor opción. Las instalaciones con paquete se actualizan con el gestor de paquetes o con un
instalador más reciente ([Actualización](./installation/upgrading#installer-packages)); el actualizador de la aplicación no las sustituye.

## El archivo de versión {#the-release-archive}

Cada versión incluye estos archivos:

| Archivo | Contenido |
|---|---|
| `contextindex-<version>-win-x64.zip` | Windows x64 |
| `contextindex-<version>-win-arm64.zip` | Windows ARM64 |
| `contextindex-<version>-linux-x64.tar.gz` | Linux x64 (glibc) |
| `contextindex-<version>-linux-arm64.tar.gz` | Linux ARM64 |
| `contextindex-<version>-osx-arm64.tar.gz` | macOS en Apple Silicon |
| `contextindex-<version>-docker.zip` | Los [archivos de inicio](./installation/docker#start-file) y los archivos de Compose para Docker con PostgreSQL |
| `SHA256SUMS.txt` | La suma de comprobación SHA-256 de cada archivo de la versión |
| `SHA256SUMS.txt.sigstore.json` | La firma sin clave de Sigstore de `SHA256SUMS.txt` |
| `*.spdx.json` | Listas de materiales de software (SPDX 2.3) |
| `ContextIndex.Cli.<version>.nupkg`, `ContextIndex.Cli.<rid>.<version>.nupkg` | La CLI como herramienta de .NET: un paquete de referencia más un paquete por plataforma (`win-x64`, `win-arm64`, `linux-x64`, `linux-arm64`, `osx-arm64`). Opcional, para equipos con el SDK de .NET 11; consulte [Referencia de la CLI](../cli/index.md#net-tool) |

Cada archivo contiene una carpeta:

```text
contextindex-<version>-<platform>/
├── web/                    the web host: ContextIndex.Web(.exe), appsettings.json, the native libraries
├── cli/                    the CLI and local MCP server: contextindex(.exe)
├── LICENSE.md
├── THIRD-PARTY-NOTICES.md
├── README.md
├── CHANGELOG.md
└── VERSION
```

Los archivos son **autocontenidos** (incluyen el entorno de ejecución de .NET 11; no es necesario instalar nada más) y **no se distribuyen como un único archivo**: las
bibliotecas nativas y los plugins se cargan desde la carpeta, por lo que debe mantener todo su contenido junto.

### Verificar la descarga {#verify-the-download}

```bash
sha256sum -c SHA256SUMS.txt --ignore-missing
```

El flujo de publicación de versiones firma `SHA256SUMS.txt` sin clave mediante Sigstore, y cada archivo cuenta con una certificación de procedencia de la compilación.
[Verificar una descarga](./installation/verify-download) incluye los comandos para Windows, macOS y Linux, la comprobación de la firma con cosign, la
herramienta de .NET y la imagen de Docker:

```bash
gh attestation verify contextindex-<version>-linux-x64.tar.gz --repo context-index/ContextIndex
```

:::note[Firma de código]

Los binarios de macOS tienen una firma ad hoc y no están notarizados: macOS los bloquea hasta que quite el atributo de cuarentena (consulte
[macOS](./installation/macos#gatekeeper-and-quarantine)). Los binarios de Windows no están firmados con Authenticode: Windows SmartScreen puede mostrar una advertencia cuando los
inicie por primera vez (consulte [Windows](./installation/windows#smartscreen)). Ambas advertencias se explican en
[Verificar una descarga](./installation/verify-download#windows-smartscreen).

:::

## Los pasos de cualquier instalación {#the-steps-of-every-installation}

1. Instale el programa (extraiga el archivo o descargue la imagen).
2. Inicie el host web y abra `http://127.0.0.1:5184`.
3. Complete la [configuración inicial](./getting-started/first-run-setup): elija la base de datos y cree el administrador.
4. Opcional: descargue el modelo de embeddings (IA → Modelos y embeddings) para la búsqueda semántica.
5. Añada proyectos, indéxelos y conecte sus agentes de programación ([Inicio rápido](./getting-started/quick-start)).
6. Para un uso permanente: ejecute ContextIndex [como servicio](./administration/running-as-a-service) (`contextindex service install` en
   Windows y Linux) o al iniciar sesión, y planifique las [copias de seguridad](./installation/backup-and-restore).

## Páginas de esta sección {#pages-of-this-section}

- [Windows](./installation/windows), [Linux](./installation/linux), [macOS](./installation/macos): el archivo de versión, el inicio, la ejecución en segundo plano, el cortafuegos,
  los controladores de GPU.
- [Docker y Docker Compose](./installation/docker): la imagen, los archivos de Compose, las variables de `.env`, el archivo complementario de PostgreSQL.
- [Verificar una descarga](./installation/verify-download): sumas de comprobación, la firma sin clave, la procedencia de la compilación, SmartScreen y Gatekeeper.
- [SQLite](./installation/sqlite) y [PostgreSQL con pgvector](./installation/postgresql): las bases de datos.
- [Actualización](./installation/upgrading), [Copia de seguridad y restauración](./installation/backup-and-restore), [Desinstalar](./installation/uninstall).

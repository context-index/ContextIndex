---
title: "Instalar la CLI"
description: "Añada el comando contextindex al PATH en Windows, Linux y macOS, ejecútelo en el contenedor de Docker, instálelo desde el código fuente como herramienta de .NET y solucione los errores \"not recognized\" y \"command not found\"."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Toda instalación de ContextIndex incluye la herramienta de línea de comandos `contextindex`, pero un terminal solo encuentra el comando sin ruta cuando
su carpeta está en el **`PATH`**. Los archivos de versión no modifican el `PATH`: hasta que añada la CLI, `contextindex --help` falla con uno de estos mensajes:

- Windows PowerShell: <span class="ci-msg">The term 'contextindex' is not recognized as the name of a cmdlet, function, script file, or operable program.</span>
- Símbolo del sistema de Windows: <span class="ci-msg">'contextindex' is not recognized as an internal or external command, operable program or batch file.</span>
- Linux y macOS: <span class="ci-msg">contextindex: command not found</span> (bash) o <span class="ci-msg">zsh: command not found: contextindex</span>

El `PATH` también es importante para los agentes de programación: las configuraciones de MCP de **Integraciones y MCP** y de esta documentación inician
`contextindex mcp`, por lo que el propio proceso del agente debe encontrar `contextindex` (o recibir su ruta completa).

## Dónde está la CLI {#where-the-cli-is}

| Instalación | La CLI | ¿En el `PATH`? |
|---|---|---|
| Archivo de versión para Windows (`contextindex-<version>-win-x64.zip`) | `cli\contextindex.exe`, junto a `web\` | No: [añada la carpeta](#windows) |
| Archivo de versión para Linux (`contextindex-<version>-linux-x64.tar.gz`, `linux-arm64`) | `cli/contextindex`, junto a `web/` | No: [cree un enlace](#linux) |
| Archivo de versión para macOS (`contextindex-<version>-osx-arm64.tar.gz`) | `cli/contextindex`, junto a `web/` | No: [cree un enlace](#macos) |
| Imagen de Docker | `/usr/local/bin/contextindex` dentro del contenedor | Dentro del contenedor, sí ([Docker](#docker)) |
| Herramienta de .NET (`dotnet tool install -g`) | `~/.dotnet/tools` (en Windows, `%USERPROFILE%\.dotnet\tools`) | Sí, si el SDK de .NET añadió esa carpeta al `PATH` ([Herramienta de .NET](#net-tool)) |
| Copia del código fuente | El proyecto `src/ContextIndex.Cli` | No: [instálela como herramienta de .NET](#from-source) o utilice `dotnet run` |

La carpeta `cli` de un archivo es **autónoma**: incluye su propio entorno de ejecución de .NET, por lo que no es necesario instalar .NET. No es un único
archivo: el entorno de ejecución, los controladores de base de datos y las bibliotecas nativas (ONNX Runtime, SQLite) se encuentran junto al ejecutable. Añada la
**carpeta** al `PATH` o cree un enlace al ejecutable; no copie solo el ejecutable a otro lugar.

Tras cualquier cambio en el `PATH`, abra un terminal **nuevo**. Los terminales, editores y agentes de programación que ya estaban en ejecución conservan el `PATH`
anterior hasta que los reinicie. Después, compruébelo:

```bash
contextindex --version   # the version, for example 0.9.0
contextindex --help      # the usage text with every command
contextindex info        # the version, the data directory and the database as JSON
```

## Windows {#windows}

La [instalación en Windows](../installation/windows.md) extrae el archivo en
`%LOCALAPPDATA%\Programs\ContextIndex\contextindex-<version>-win-x64`; la CLI está en su carpeta `cli`. Añada esa carpeta al `PATH` de su
**usuario** (no se necesitan permisos de administrador).

**En la configuración de Windows:**

1. Abra *Inicio*, escriba *variables de entorno* y elija **Editar las variables de entorno de esta cuenta**. (Es el mismo cuadro de diálogo que
   *Configuración → Sistema → Información → Configuración avanzada del sistema → Variables de entorno…*, que puede pedir permisos de administrador).
2. En *Variables de usuario*, seleccione **Path** y elija **Editar…** (si aún no existe `Path`, elija **Nueva…** con el nombre `Path`).
3. Elija **Nuevo**, pegue la ruta completa de la carpeta `cli`, por ejemplo,
   `C:\Users\<you>\AppData\Local\Programs\ContextIndex\contextindex-<version>-win-x64\cli`, y confirme todos los cuadros de diálogo con **Aceptar**.
4. Abra un terminal nuevo y ejecute `contextindex --help`.

**En PowerShell** (el mismo cambio, sin cuadros de diálogo; si la misma carpeta ya figura en el `PATH`, no se añade por segunda vez):

```powershell
$cli = "$env:LOCALAPPDATA\Programs\ContextIndex\contextindex-<version>-win-x64\cli"
$path = [Environment]::GetEnvironmentVariable('Path', 'User')
$entries = @("$path".Split(';') | Where-Object { $_ -and $_ -ne $cli }) + $cli
[Environment]::SetEnvironmentVariable('Path', ($entries -join ';'), 'User')
$env:Path += ";$cli"   # this terminal too; every new terminal reads the user PATH
contextindex --help
```

`Get-Command contextindex` (PowerShell) o `where.exe contextindex` (Símbolo del sistema) muestran qué archivo se ejecuta. Notas:

- **Actualizaciones:** el nombre de la carpeta contiene la versión. Tras una [actualización](../installation/upgrading.md), cambie la entrada para que apunte a la
  nueva carpeta; de lo contrario, se seguirá ejecutando la CLI anterior (`contextindex --version` lo indica).
- **Archivos bloqueados:** quite la marca de descarga del archivo comprimido **antes** de extraerlo (`Unblock-File .\contextindex-<version>-win-x64.zip`);
  de lo contrario, SmartScreen también puede bloquear `contextindex.exe` ([SmartScreen](../installation/windows.md#smartscreen)).
- **winget, Scoop, Chocolatey:** ContextIndex no tiene paquetes en ellos. Utilice el archivo de versión o, donde esté instalado el SDK de .NET 11, la
  [herramienta de .NET](#net-tool).
- **Servicio de Windows:** el servicio no necesita el `PATH` (inicia `web\ContextIndex.Web.exe` mediante su ruta completa). Su directorio de datos es
  `C:\ProgramData\ContextIndex`, no el suyo: para trabajar con él, ejecute la CLI en un terminal con privilegios de administrador con
  `contextindex --data C:\ProgramData\ContextIndex info` ([contextindex service](./service.md)).

## Linux {#linux}

Para su propia cuenta (la [instalación en Linux](../installation/linux.md) extrae el archivo en `~/.local/opt`), cree un enlace al ejecutable en
`~/.local/bin`:

```bash
mkdir -p ~/.local/bin
ln -sf ~/.local/opt/contextindex-<version>-linux-x64/cli/contextindex ~/.local/bin/contextindex
contextindex --help
```

La mayoría de las distribuciones añaden `~/.local/bin` al `PATH` al iniciar sesión si la carpeta existe (Debian y Ubuntu, a través de `~/.profile`). Si
`contextindex` sigue sin encontrarse, añada la carpeta usted mismo y vuelva a cargar el archivo (en zsh: `~/.zprofile`):

```bash
echo 'export PATH="$HOME/.local/bin:$PATH"' >> ~/.profile
. ~/.profile
```

Para todas las cuentas, y para un servidor instalado como [servicio de systemd](../installation/linux.md#3-install-as-a-server-systemd-system-service),
cree el enlace en `/usr/local/bin`. Con el enlace `current` de esa estructura, el comando sigue automáticamente cada actualización:

```bash
sudo ln -sf /opt/contextindex/current/cli/contextindex /usr/local/bin/contextindex
sudo -u contextindex contextindex --data /var/lib/contextindex info
```

Notas:

- **Permiso de ejecución:** el archivo conserva el bit de ejecución. Si el ejecutable lo ha perdido (por ejemplo, tras copiarlo a través de Windows),
  el intérprete de comandos muestra <span class="ci-msg">Permission denied</span>: `chmod +x <folder>/cli/contextindex`.
- **Cree un enlace al ejecutable, no lo copie:** carga el entorno de ejecución y las bibliotecas desde su propia carpeta.
- **El usuario del servicio:** el servicio de systemd se ejecuta como el usuario `contextindex` con el directorio de datos `/var/lib/contextindex`. La unidad
  inicia el host web mediante su ruta completa y no necesita el `PATH`. La CLI solo lee las variables de entorno y `--data`: ejecútela como usuario del
  servicio con `--data /var/lib/contextindex`, como se muestra arriba ([Ejecute la CLI como usuario del servicio](../installation/linux.md#3-install-as-a-server-systemd-system-service)).
- `ls -l "$(command -v contextindex)"` muestra adónde apunta el enlace; tras una actualización sin el enlace `current`, cree un enlace a la nueva carpeta.

## macOS {#macos}

El archivo para macOS es para **Apple Silicon** (`osx-arm64`, M1 o posterior; `uname -m` muestra `arm64`). No hay ningún archivo ni paquete de herramienta de .NET
para los Mac con Intel: ONNX Runtime no tiene compilación para Mac con Intel posterior a la 1.23.2, por lo que el servidor y su CLI no se compilan para ellos. Un Mac
con Intel puede utilizar el [agente cliente](../installation/client-agent.md) con un servidor en otro equipo
([Requisitos del sistema](../getting-started/system-requirements.md#windows-arm64-and-intel-macs)).

1. **Elimine la cuarentena.** Los navegadores marcan los archivos descargados y, después, Gatekeeper impide que se ejecuten la CLI y sus bibliotecas nativas
   (los binarios tienen una firma ad hoc, pero no están notarizados). Tras [verificar la descarga](../installation/verify-download.md), elimine la marca de
   toda la carpeta:

   ```bash
   xattr -dr com.apple.quarantine ~/Applications/ContextIndex/contextindex-<version>-osx-arm64
   ```

   Los archivos descargados con `curl` o `gh release download` no llevan esta marca ([Gatekeeper y cuarentena](../installation/macos.md#gatekeeper-and-quarantine)).
2. **Cree un enlace al ejecutable** en una carpeta que esté en el `PATH`:

   ```bash
   mkdir -p ~/.local/bin
   ln -sf ~/Applications/ContextIndex/contextindex-<version>-osx-arm64/cli/contextindex ~/.local/bin/contextindex
   ```

3. **Añada `~/.local/bin` al `PATH`** si aún no está (zsh es el intérprete de comandos predeterminado de macOS), abra un terminal nuevo y compruébelo:

   ```bash
   echo 'export PATH="$HOME/.local/bin:$PATH"' >> ~/.zprofile
   contextindex --help
   ```

   Para todas las cuentas, cree en su lugar el enlace en `/usr/local/bin` (`sudo mkdir -p /usr/local/bin` y, después, `sudo ln -sf … /usr/local/bin/contextindex`);
   esa carpeta está en el `PATH` de todos los terminales.

Las aplicaciones iniciadas desde el Dock o el Finder (Claude Desktop, editores) no leen `~/.zprofile`. Si una de ellas no encuentra
`contextindex`, indique en su configuración de MCP la ruta completa del ejecutable.

## Docker {#docker}

La imagen del contenedor tiene la CLI en su `PATH`: `/usr/local/bin/contextindex` ejecuta `dotnet /app/cli/contextindex.dll` con el
entorno del contenedor, por lo que utiliza el mismo directorio de datos (`/data`) y la misma base de datos que la aplicación web. Ejecútela dentro del
contenedor, no en el host:

```bash
# in the folder of the Compose file (service name contextindex)
docker compose exec contextindex contextindex --help
docker compose exec contextindex contextindex info

# any container (docker ps shows its name)
docker exec -it <container> contextindex info
```

Con `compose.release.yaml`, añada `-f compose.release.yaml` después de `docker compose`. Para el servidor MCP mediante stdio de un agente de programación que se
ejecuta en el host, desactive la asignación de terminal con `-T` (`docker compose exec -T contextindex contextindex mcp`) o conecte el agente de forma remota
([ContextIndex en Docker](../mcp/connect-a-client.md#docker)). Para disponer de un comando corto en el host, defina un alias:

```bash
alias contextindex='docker compose -f /path/to/compose.yaml exec contextindex contextindex'
```

## Como herramienta de .NET {#net-tool}

Donde esté instalado el SDK de .NET 11, la CLI se puede instalar como herramienta de .NET a partir de los paquetes `ContextIndex.Cli*.nupkg` de la versión
([Referencia de la CLI: Como herramienta de .NET](./index.md#net-tool)):

```bash
dotnet tool install -g ContextIndex.Cli --version <version> --source <folder with the packages>
```

Las herramientas globales se encuentran en `~/.dotnet/tools` (en Windows, `%USERPROFILE%\.dotnet\tools`). El instalador del SDK de .NET para Windows añade esa
carpeta al `PATH`; en Linux y macOS, `dotnet tool install -g` indica cómo añadirla si falta. Añádala si es necesario
(`export PATH="$PATH:$HOME/.dotnet/tools"` en `~/.profile` o `~/.zprofile`) y abra un terminal nuevo.

## Desarrolladores: compilar desde el código fuente {#from-source}

Desde una copia del código fuente, `dotnet run --project src/ContextIndex.Cli -- <command>` ejecuta la CLI sin instalarla. Para disponer del comando
`contextindex` sin ruta (y para los agentes de programación, que desisten cuando `dotnet run` compila primero), empaquete el proyecto e instálelo como
herramienta global de .NET. Una compilación desde el código fuente tiene la versión de desarrollo `<next version>-dev` (por ejemplo, `0.9.0-dev`;
`contextindex --version` añade el commit: `0.9.0-dev+<commit>`).

**Windows:**

```powershell
dotnet pack src/ContextIndex.Cli -c Release -o artifacts/cli-tool
dotnet tool install -g ContextIndex.Cli.win-x64 --source artifacts/cli-tool --version 0.9.0-dev
contextindex --help
```

En Windows, la compilación utiliza la variante DirectML de ONNX Runtime (embeddings en la GPU), que solo existe para Windows. Por eso, `dotnet pack`
escribe únicamente `ContextIndex.Cli.win-x64.<version>.nupkg` y notifica errores para las demás plataformas (`win-arm64`, `linux-x64`,
`linux-arm64`, `osx-arm64`); aun así, el paquete se puede utilizar. Instálelo por su propio nombre, `ContextIndex.Cli.win-x64`. Con
`-p:ContextIndexDirectML=false`, el empaquetado escribe los seis paquetes (con la variante para CPU de ONNX Runtime) y
`dotnet tool install -g ContextIndex.Cli …` funciona igual que con una versión publicada.

**Linux y macOS:**

```bash
dotnet pack src/ContextIndex.Cli -c Release -o artifacts/cli-tool
dotnet tool install -g ContextIndex.Cli --source artifacts/cli-tool --version 0.9.0-dev
contextindex --help
```

En este caso, la compilación utiliza la variante para CPU de ONNX Runtime, y el empaquetado escribe el paquete principal `ContextIndex.Cli.<version>.nupkg`
(que remite a los demás) y un paquete por plataforma; `dotnet tool install` elige el de este equipo.

**Después de volver a compilar:** `dotnet tool update` solo instala una versión distinta; con la misma versión `-dev`, responde
<span class="ci-msg">Tool 'contextindex.cli.win-x64' (version '0.9.0-dev') is already installed.</span> Desinstale la herramienta e instálela de nuevo:

```bash
dotnet tool uninstall -g ContextIndex.Cli.win-x64     # Linux and macOS: ContextIndex.Cli
dotnet tool install -g ContextIndex.Cli.win-x64 --source artifacts/cli-tool --version 0.9.0-dev
```

Cuando cambia la versión (una versión publicada o un nuevo prefijo de versión), `dotnet tool update -g <package> --source <folder> --version <version>`
sustituye la herramienta. Solo un paquete puede proporcionar el comando: instalar `ContextIndex.Cli` mientras está instalado `ContextIndex.Cli.win-x64`
falla con <span class="ci-msg">Command 'contextindex' conflicts with an existing command from another tool.</span>
`dotnet tool list -g` muestra lo que está instalado. Mantenga la herramienta en la misma versión que el host web con el que la utiliza
([Reglas del esquema](./index.md#schema-rules)).

## Solución de problemas {#troubleshooting}

| Problema | Causa | Solución |
|---|---|---|
| <span class="ci-msg">'contextindex' is not recognized …</span> o <span class="ci-msg">command not found</span> | La CLI no está en el `PATH`, o el terminal se abrió antes del cambio. | Añádala ([Windows](#windows), [Linux](#linux), [macOS](#macos)) y abra un terminal nuevo. También puede llamarla mediante su ruta completa. |
| El terminal la encuentra, pero el agente de programación no (*command not found*, *ENOENT*, *failed to start*) | El agente (o la aplicación en la que se ejecuta) se inició antes del cambio o, al ser una aplicación de escritorio, no lee el perfil del intérprete de comandos. | Reinicie el agente. Si no basta, indique la ruta completa de `contextindex(.exe)` en su configuración de MCP ([Conectar un agente de programación](../mcp/connect-a-client.md)). |
| Se ejecuta una versión antigua | Una entrada del `PATH` o un enlace antiguos, o dos instalaciones (archivo de versión y herramienta de .NET): prevalece la primera que aparece en el `PATH`. | `contextindex --version`; `Get-Command contextindex -All` (PowerShell), `where.exe contextindex` o `type -a contextindex` muestran todas las coincidencias. Quite la antigua. |
| <span class="ci-msg">Permission denied</span> (Linux, macOS) | Falta el bit de ejecución. | `chmod +x <folder>/cli/contextindex` |
| macOS se niega a abrirla o no se cargan sus bibliotecas | La marca de cuarentena de la descarga. | `xattr -dr com.apple.quarantine <folder>` ([macOS](#macos)) |
| La CLI ve proyectos distintos de los de la aplicación web, o ninguno | Utiliza otro directorio de datos u otra base de datos. | `contextindex info` muestra `dataDirectory` y `database`; consulte [Qué directorio de datos utiliza la CLI](#data-directory). |

### Qué directorio de datos utiliza la CLI {#data-directory}

La CLI trabaja sobre el **mismo directorio de datos** que el servidor, elegido en el mismo orden: `--data <dir>`, después
`ContextIndex__DataDirectory`, después `CONTEXTINDEX_DATA` y, por último, el valor predeterminado de la plataforma (Windows: `%LOCALAPPDATA%\ContextIndex`; macOS:
`~/Library/Application Support/ContextIndex`; Linux: `~/.local/share/contextindex`). Solo lee las variables de entorno y `--data`,
no `appsettings.json`. Un servidor con otro directorio de datos (un servicio, una carpeta configurada, PostgreSQL) necesita los mismos valores para
la CLI: `--data` o las variables ([El directorio de datos](./index.md#the-data-directory), [Configuración](./index.md#configuration)).

### Modo local o remoto {#local-or-remote}

Sin más opciones, la CLI se ejecuta en **modo local**, directamente sobre el directorio de datos de este equipo. Para trabajar con un servidor de
otro equipo (o con lo que un servidor en ejecución mantiene en memoria), utilice el **modo remoto**: `--server <url>` (o `CONTEXTINDEX_SERVER`)
y una clave de API en `CONTEXTINDEX_API_KEY` o en un archivo indicado con `--api-key-file`:

```bash
export CONTEXTINDEX_API_KEY=cix_…        # PowerShell: $env:CONTEXTINDEX_API_KEY = 'cix_…'
contextindex --server https://contextindex.example.com projects list
```

Detalles: [Modo remoto y claves de API](./remote-mode.md).

### Agentes de programación {#coding-agents}

Las configuraciones de MCP que muestra **Integraciones y MCP**, y las de [Conectar un agente de programación](../mcp/connect-a-client.md), inician
`contextindex mcp`, ya sea mediante la ruta completa de la CLI que se encuentra junto al servidor o como el comando `contextindex` sin ruta. El comando
sin ruta solo funciona cuando la CLI está en el `PATH` del proceso **del agente**. Después de añadirla, reinicie el agente (y el editor o la
aplicación en la que se ejecuta). Consulte [contextindex mcp](./mcp.md).

## Páginas relacionadas {#related-pages}

- [Referencia de la CLI](./index.md) y la [referencia de comandos](./reference.mdx)
- [Instalar en Windows](../installation/windows.md), [Linux](../installation/linux.md), [macOS](../installation/macos.md), [Docker](../installation/docker.md)
- [Conectar un agente de programación](../mcp/connect-a-client.md)
- [Desinstalar](../installation/uninstall.md): quitar la entrada del `PATH` o el enlace

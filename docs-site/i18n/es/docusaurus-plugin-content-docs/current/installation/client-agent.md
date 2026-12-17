---
title: "Agente cliente"
description: "Instale el agente cliente en Windows, macOS o Linux, conéctelo con un código de registro de un solo uso, añada carpetas, manténgalas sincronizadas y resuelva los problemas habituales."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

El **agente cliente** (`contextindex-agent`) se ejecuta en el ordenador de un empleado y sincroniza las carpetas elegidas con
**proyectos personales** en un servidor ContextIndex. Solo el propietario puede buscar en un proyecto personal; los administradores ven
recuentos y almacenamiento, nunca nombres, rutas ni contenido. Esta página instala el agente, lo conecta y añade carpetas. Lo que
muestra el panel se describe en [Agente cliente](../user-guide/client-agent), y cada comando en [Referencia del agente cliente](../cli/agent).

Antes de empezar:

- El servidor se ejecuta en modo **Central** y un administrador ha **activado el agente cliente** y le permite usarlo
  ([Agentes cliente](../administration/client-agents)). Está desactivado de forma predeterminada. Cuando está activado, <span class="ci-ui" data-key="NavClientAgent">Agente cliente</span> aparece en la
  barra lateral del panel (dirección `/account/agent`).
- El servidor es accesible por **HTTPS** desde su ordenador. HTTP sin cifrar solo se acepta para un servidor en el mismo ordenador
  (dirección de loopback), para pruebas.

## Descarga {#download}

Cada versión de ContextIndex publicada en [GitHub](https://github.com/context-index/ContextIndex/releases) incluye un archivo comprimido
del agente por plataforma. La página del panel enlaza a los archivos comprimidos de la versión de su servidor y ofrece primero el habitual
para su sistema operativo (`win-x64`, `osx-arm64`, `linux-x64`); en Windows en ARM o en un Mac con Intel, elija el suyo de la lista. El agente
dispone de todas las funciones en las seis plataformas. En un Mac con Intel, el agente es el único componente de ContextIndex: el servidor se
ejecuta en otro equipo ([Requisitos del sistema](../getting-started/system-requirements#windows-arm64-and-intel-macs)).

| Plataforma | Archivo comprimido |
|---|---|
| Windows (x64) | `contextindex-agent-<version>-win-x64.zip` |
| Windows en ARM (ARM64) | `contextindex-agent-<version>-win-arm64.zip` |
| macOS (Apple Silicon) | `contextindex-agent-<version>-osx-arm64.tar.gz` |
| macOS (Intel) | `contextindex-agent-<version>-osx-x64.tar.gz` |
| Linux (x64) | `contextindex-agent-<version>-linux-x64.tar.gz` |
| Linux (ARM64) | `contextindex-agent-<version>-linux-arm64.tar.gz` |
| Instalador de Windows (x64) | `contextindex-agent-<version>-win-x64.msi` |
| Instalador de Windows (ARM64) | `contextindex-agent-<version>-win-arm64.msi` |

Para macOS y Linux también hay paquetes de instalación (`.pkg`, `.deb`, `.rpm`) que configuran el agente para todos los usuarios del
ordenador, lo ejecutan en segundo plano y reciben una configuración del equipo del departamento de TI o de un MDM:
[Paquetes del agente cliente para macOS y Linux](./client-agent-macos-linux).

Cada archivo comprimido contiene un único ejecutable autocontenido (`contextindex-agent`, en Windows `contextindex-agent.exe`; no requiere
instalar .NET), un breve `README.md`, los archivos de licencia y `VERSION`. El `SHA256SUMS.txt` de la versión enumera la suma de
comprobación de cada archivo comprimido; compruébela antes de ejecutar el agente ([Verificar una descarga](./verify-download)):

```bash
sha256sum -c SHA256SUMS.txt --ignore-missing        # Linux; macOS: shasum -a 256 -c SHA256SUMS.txt --ignore-missing
```

```powershell
Get-FileHash .\contextindex-agent-<version>-win-x64.zip -Algorithm SHA256   # compárela con su línea en SHA256SUMS.txt
```

### Desde su servidor {#download-from-server}

Cuando su administrador ha guardado el agente en el servidor, la página del panel ofrece sus instaladores (`.msi`, `.pkg`, `.deb`, `.rpm`)
y archivos comprimidos desde el servidor, con el mismo `SHA256SUMS.txt`. Junto a ellos, **Archivo de configuración para el instalador** descarga
`contextindex-agent.json` con la dirección del servidor (y, si lo solicita, un código de registro de un solo uso); colóquelo junto al instalador
antes de ejecutarlo.

## Instalación {#install}

El agente se ejecuta para el usuario del sistema operativo que ha iniciado sesión; no necesita derechos de administrador.

**Windows, con el instalador**: ejecute `contextindex-agent-<version>-win-x64.msi` (ARM64: `contextindex-agent-<version>-win-arm64.msi`). Instala el agente para su usuario (sin derechos
de administrador) en `%LOCALAPPDATA%\Programs\ContextIndex Agent`, lo añade a su `PATH` y lo inicia en segundo plano en cada inicio
de sesión ([Ejecutar en segundo plano](#background)). El paquete no tiene firma de código: si SmartScreen pregunta, compruebe la suma
de comprobación y, después, elija **Más información → Ejecutar de todas formas**. Administradores que lo instalan en muchos
ordenadores: [Implantar el agente cliente](./client-agent-rollout).

**Windows, desde el archivo comprimido** (PowerShell):

```powershell
Unblock-File .\contextindex-agent-<version>-win-x64.zip
Expand-Archive .\contextindex-agent-<version>-win-x64.zip "$env:LOCALAPPDATA\Programs"
$dir = "$env:LOCALAPPDATA\Programs\contextindex-agent-<version>-win-x64"
[Environment]::SetEnvironmentVariable("Path", [Environment]::GetEnvironmentVariable("Path", "User") + ";$dir", "User")
```

Después, abra un terminal nuevo. `Unblock-File` quita la marca de «descargado de Internet», de modo que
[SmartScreen](./verify-download#windows-smartscreen) no pregunta en el primer inicio.

**macOS** (en un Mac con Intel, `osx-x64` en lugar de `osx-arm64`):

```bash
tar -xzf contextindex-agent-<version>-osx-arm64.tar.gz
mkdir -p ~/.local/bin && cp contextindex-agent-<version>-osx-arm64/contextindex-agent ~/.local/bin/
xattr -d com.apple.quarantine ~/.local/bin/contextindex-agent 2>/dev/null || true
```

El ejecutable tiene una firma ad hoc, pero no cuenta con la certificación notarial; el comando `xattr` quita la marca de cuarentena que
establece una descarga desde el navegador ([macOS Gatekeeper](./verify-download#macos-gatekeeper)). Añada `~/.local/bin` a su `PATH` si
todavía no figura en él.

**Linux**:

```bash
tar -xzf contextindex-agent-<version>-linux-x64.tar.gz
install -D -m 0755 contextindex-agent-<version>-linux-x64/contextindex-agent ~/.local/bin/contextindex-agent
```

Compruebe la instalación con `contextindex-agent --version`.

### Como herramienta de .NET {#net-tool}

Donde esté instalado el SDK de .NET 11 (equipos de desarrollo), el agente también se puede instalar como herramienta de .NET, igual que la
[CLI](../cli/index.md#net-tool). Cada versión incluye `ContextIndex.Agent.<version>.nupkg` (el paquete que debe indicar) y un paquete por
plataforma, `ContextIndex.Agent.<rid>.<version>.nupkg`, para `win-x64`, `win-arm64`, `linux-x64`, `linux-arm64`, `osx-x64` y `osx-arm64`.
Descargue el primero y el de su plataforma en una misma carpeta, compruébelos con `SHA256SUMS.txt` y, a continuación, ejecute:

```bash
dotnet tool install -g ContextIndex.Agent --source ./downloads --version <version>
contextindex-agent --version
```

Es el mismo programa que el de los archivos comprimidos, pero dependiente del framework: se ejecuta con el entorno de ejecución de .NET 11 del SDK, y
`dotnet tool update -g ContextIndex.Agent --source ./downloads --version <newer version>` lo actualiza. El registro, las carpetas y la
configuración son los mismos que con el archivo comprimido.

## Conectar el ordenador {#enroll}

1. En el panel, abra <span class="ci-ui" data-key="NavClientAgent">Agente cliente</span> y seleccione <span class="ci-ui" data-key="AgentCreateCode">Crear código de registro</span>. El código se muestra
   una sola vez, funciona una sola vez y caduca al cabo de unos minutos (15 de forma predeterminada).
2. Ejecute el comando que muestra la página, con la dirección de su servidor:

   ```bash
   contextindex-agent enroll https://contextindex.example.org --code XXXX-XXXX-XXXX
   ```

   `--name` establece el nombre del dispositivo que se muestra en el panel (predeterminado: el nombre del ordenador). Sin `--code`, el
   agente pide el código, de modo que no queda en el historial del shell.

El agente guarda su **token de dispositivo** en el almacén protegido de su usuario del sistema operativo (DPAPI en Windows; en macOS y
Linux, un archivo que solo usted puede leer) y nunca guarda el código. Recibe una notificación en el panel cuando se conecta un
dispositivo a su cuenta; sus dispositivos aparecen en <span class="ci-ui" data-key="AgentDevicesTitle">Mis dispositivos</span>, donde puede cambiarles el nombre o revocarlos.

### Conectar en el navegador {#enroll-browser}

Sin código, el agente se conecta a través de su navegador:

```bash
contextindex-agent enroll https://contextindex.example.org
```

Muestra un código corto y abre la página del panel **Aprobar un ordenador**; inicie sesión, compruebe el código y apruébelo. Después, el agente
recibe su token de dispositivo y continúa. `--browser` lo solicita de forma explícita (por ejemplo, en un script con la entrada redirigida),
`--no-open` solo imprime la dirección y el código (para un shell remoto).

## Añadir carpetas {#add-folders}

```bash
contextindex-agent add ~/src/my-app                      # un nuevo proyecto personal con el nombre de la carpeta
contextindex-agent add ~/notes --project "Team notes"    # un nuevo proyecto personal con este nombre
contextindex-agent add ~/src/api --project u-abcd2345ef  # otra carpeta de uno de sus proyectos personales
```

Solo llegan al servidor el nombre de la carpeta, un identificador aleatorio y el remoto de Git sin credenciales, nunca la ruta local. El
servidor decide qué archivos se indexan (`.gitignore`, sus exclusiones, extensiones y límite de tamaño) y envía estas reglas al agente,
de modo que nunca se suben archivos que el servidor no indexaría.

## Sincronizar {#sync}

```bash
contextindex-agent sync     # sube una vez los cambios de todas las carpetas y termina
contextindex-agent run      # sigue en ejecución: vigila las carpetas, sincroniza unos segundos después de que los cambios se estabilicen; se detiene con Ctrl+C
```

La primera sincronización sube todos los archivos seleccionados; las siguientes solo envían lo que se ha modificado, renombrado o
eliminado. El contenido que el servidor ya tiene nunca se sube dos veces, y una subida interrumpida se reanuda. Tras una sincronización,
el servidor indexa la carpeta en su propio carril para proyectos personales (de forma predeterminada, aproximadamente un minuto después
de la última sincronización); después la encontrará en la búsqueda, en el chat de IA y a través de MCP.

**Sincronización con Git.** Cuando una carpeta es una copia de trabajo de Git de un repositorio que también es un proyecto de la empresa
en el servidor (indexado a partir de la copia de ese repositorio que tiene el servidor) y usted puede leer ese proyecto, el agente indica
los commits en los que se basa su copia de trabajo y el servidor toma de su propia copia todos los archivos que usted no ha modificado, en
lugar de pedirlos. Solo se sube lo que difiere (sus cambios, los archivos nuevos), lo que ahorra la mayor parte de la primera subida de un
repositorio grande. Para ello solo salen de su ordenador los identificadores de los commits. No se toma nada de un proyecto que usted no
puede leer ni para un archivo que ese proyecto no indexa.

`contextindex-agent status` muestra el servidor, su cuenta, el dispositivo, cada carpeta con sus cambios pendientes, los archivos
omitidos y el estado del índice, y su almacenamiento. `contextindex-agent pause` y `resume` detienen y reanudan la sincronización de una
carpeta.

**Sin conexión** (sin red, con la VPN desconectada, con el servidor caído u ocupado), `run` sigue vigilando sus carpetas: registra en su
ordenador los archivos modificados (solo rutas y hashes, nunca contenido), y `status` los muestra como cambios en cola, junto con el
momento desde el que el servidor no responde. Una carpeta en este estado está *en espera*, no en error. Cuando la red cambia (por
ejemplo, al conectarse la VPN), el agente vuelve a intentarlo de inmediato; si no, lo reintenta tras pausas cada vez más largas de hasta
15 minutos. Antes de volver a subir nada, obtiene las reglas actuales del servidor, de modo que las exclusiones o un análisis de secretos
más estricto configurados entretanto se aplican también a los cambios en cola.

Lo que el agente nunca sube y, en su lugar, notifica:

- **Archivos que parecen contener secretos** (claves, tokens, contraseñas en archivos de configuración). Saque el secreto de la carpeta
  o excluya el archivo; nada de él sale del ordenador.
- **Marcadores de posición de la nube** (en Windows, archivos de OneDrive y Dropbox que solo están en línea), para que una sincronización
  no los descargue.
- **Archivos bloqueados** (abiertos en exclusiva por otro programa); se recogen en la siguiente sincronización.
- **Archivos que superan el límite de tamaño** y archivos con nombres que el servidor no puede almacenar (por ejemplo, dos nombres que
  solo difieren en su normalización Unicode).

## Ejecutar en segundo plano {#background}

`run` solo sigue funcionando mientras su terminal está abierto. Para sincronizar sin un terminal, deje que el agente se inicie en
segundo plano en cada inicio de sesión de su usuario del sistema operativo:

```bash
contextindex-agent autostart install --start   # registra el inicio en segundo plano e inicia el agente ahora
contextindex-agent autostart status            # ¿instalado? ¿en ejecución? ¿qué ejecutable?
contextindex-agent autostart uninstall         # detiene el agente y quita el inicio en segundo plano
```

| | Inicio en segundo plano |
|---|---|
| Windows | una tarea programada `ContextIndex Agent (<your user SID>)` al iniciar sesión, sin ventana (la registra el instalador de Windows) |
| macOS | un LaunchAgent `~/Library/LaunchAgents/local.contextindex.agent.plist` |
| Linux | una unidad de usuario de systemd `~/.config/systemd/user/contextindex-agent.service` |

El agente en segundo plano ejecuta `contextindex-agent run --background`: solo escribe en su archivo de registro, se ejecuta con
prioridad baja y nunca termina por sí solo. Mientras el ordenador no está registrado, espera el registro; si el servidor ha rechazado el
dispositivo, espera un registro nuevo. Por cada usuario del sistema operativo solo se ejecuta un agente, de modo que un `run` en un
terminal termina de inmediato mientras se ejecuta el agente en segundo plano. Instale el inicio en segundo plano desde la ubicación
definitiva del ejecutable: es ese archivo el que se inicia. En Linux, la unidad de usuario se ejecuta mientras usted tiene la sesión
iniciada; `loginctl enable-linger` la mantiene en ejecución sin una sesión.

Los administradores pueden configurarlo para todos los usuarios del ordenador con `--all-users` (símbolo del sistema con privilegios
elevados o `sudo`): una tarea programada para el grupo Usuarios, un LaunchAgent en `/Library/LaunchAgents`, una unidad en
`/etc/systemd/user`. Se inicia en el siguiente inicio de sesión de cada usuario, como ese usuario.

## Icono de la bandeja {#tray-icon}

En un escritorio, el agente en segundo plano muestra un icono en el área de notificación de Windows, en la barra de menús de macOS o en un
panel de Linux. Su menú muestra el servidor, la cuenta, el número de carpetas sincronizadas, los cambios en espera y la última
sincronización, y ofrece **Conectar este ordenador…** (la [aprobación en el navegador](#enroll-browser), cuando hay una dirección de
servidor configurada), **Pausar la sincronización**, **Reanudar la sincronización**, **Abrir el panel** y **Ocultar este icono** (hasta el
siguiente inicio de sesión). Sus textos siguen el idioma de la pantalla del ordenador.

```bash
contextindex-agent tray   # muestra el icono ahora
```

- `run --background` inicia el icono cuando hay escritorio. Los servidores y las sesiones SSH funcionan como antes, sin icono.
- Para desactivarlo, ponga la variable de entorno `CONTEXTINDEX_AGENT_TRAY` en `0`.
- El icono es un proceso propio: lee y escribe el estado del agente como los comandos, y un fallo del escritorio nunca detiene la
  sincronización.

## Configurar sus herramientas de IA {#ai-tools}

El agente puede añadir el servidor MCP de ContextIndex de su empresa a las herramientas de IA de su ordenador, para que busquen en
el conocimiento del servidor con su cuenta. No cambia nada hasta que ejecute `tools setup`:

```bash
contextindex-agent tools list                    # las herramientas encontradas y si tienen la entrada
contextindex-agent tools setup all --dry-run     # muestra los archivos que cambiarían, no escribe nada
contextindex-agent tools setup all               # todas las herramientas encontradas; o una: claude, vscode, cursor
contextindex-agent tools remove all              # vuelve a quitar la entrada
```

| Herramienta | Archivo |
|---|---|
| Claude Code | `~/.claude.json` (si `CLAUDE_CONFIG_DIR` está definida: `.claude.json` en esa carpeta) |
| VS Code (perfil predeterminado) | Windows `%APPDATA%\Code\User\mcp.json`, macOS `~/Library/Application Support/Code/User/mcp.json`, Linux `~/.config/Code/User/mcp.json` |
| Cursor | `~/.cursor/mcp.json` |

Solo se añade, cambia o quita la entrada llamada `contextindex`; los demás servidores y ajustes se conservan, y el archivo anterior
se guarda a su lado como `<file>.contextindex-backup-<time>`. Un archivo que no sea JSON puro (incluidos los comentarios) no se
toca; en ese caso añada el servidor a mano ([Conectar un agente de programación](../mcp/connect-a-client)). Un servidor llamado `contextindex` que
apunta a otro sitio se deja como está, salvo que añada `--replace`.

Las herramientas no reciben el token de dispositivo del agente, que solo sirve para sincronizar. Inician sesión por su cuenta. Sin
`--auth` el agente pregunta al servidor: OAuth cuando las aplicaciones pueden registrarse solas (o con `--client-id`); si no, una
clave de API.

- **OAuth** (`--auth oauth`): la entrada solo contiene la dirección. La herramienta abre el navegador cuando se conecta por primera
  vez (en Claude Code: `/mcp`) y usted permite el acceso de lectura. El servidor debe permitir que las aplicaciones se registren
  solas (`ContextIndex:RemoteMcp:AllowDynamicClientRegistration`), o un administrador registra un cliente y usted indica su ID con `--client-id`.
- **Clave de API** (`--auth api-key`): no se escribe ninguna clave en el archivo. Cree una clave con el acceso <span class="ci-ui" data-key="ApiKeyAccessRead">Solo lectura</span> en
  <span class="ci-ui" data-key="NavDevelopers">Desarrolladores</span> → <span class="ci-ui" data-key="NavApiAccess">Acceso a la API</span>. VS Code la pide una vez y la guarda en su almacén de secretos. Claude Code y Cursor
  la leen de la variable de entorno `CONTEXTINDEX_API_KEY` de su usuario: defínala y reinicie la herramienta.

Los administradores que registran un cliente para las tres herramientas en [<span class="ci-ui" data-key="OAuthClients">Clientes OAuth</span>](../administration/oauth-clients)
introducen estos URI de redirección: `http://localhost/callback`, `http://127.0.0.1/`, `https://vscode.dev/redirect`
y `http://localhost:8787/callback`.

`logout` no toca estos archivos; use `tools remove`.

## Quitar una carpeta o el ordenador {#remove}

```bash
contextindex-agent remove ~/src/my-app                        # deja de sincronizar; la copia del servidor se conserva y se puede seguir buscando en ella
contextindex-agent remove ~/src/my-app --delete-server-copy   # elimina también la copia del servidor y su proyecto personal
contextindex-agent logout                                     # revoca este dispositivo y elimina el token y el estado local
```

`logout` detiene primero un agente en ejecución; el inicio en segundo plano se conserva y espera un nuevo registro.

Revocar el dispositivo en el panel tiene el mismo efecto que `logout` en el servidor: el agente se detiene en su siguiente solicitud.

## Configuración, proxies y certificados {#settings}

`contextindex-agent configure` muestra la configuración efectiva y la procedencia de cada ajuste. El agente usa el proxy del sistema (en
Windows, la configuración de WinHTTP y PAC; en los demás sistemas, `HTTPS_PROXY` y `NO_PROXY`) con las credenciales del usuario que ha
iniciado sesión. Para un proxy que inspecciona TLS, o un servidor con un certificado de una entidad de certificación privada, añada ese
certificado raíz:

```bash
contextindex-agent configure --proxy http://proxy.example.org:8080
contextindex-agent configure --extra-root-certificate /path/to/company-root-ca.pem
```

La configuración procede, de mayor a menor prioridad, de: la directiva de Windows de su organización (directiva de grupo o Intune) y
una configuración del equipo bloqueada, las opciones de la línea de comandos, las variables de entorno `CONTEXTINDEX_AGENT_*`, su
configuración de usuario, la configuración del equipo y los valores del instalador de Windows. Dónde están los archivos:

| | Windows | macOS | Linux |
|---|---|---|---|
| Configuración del equipo | `%ProgramData%\ContextIndex Agent\agent.json` | `/Library/Application Support/ContextIndex Agent/agent.json` | `/etc/contextindex-agent/agent.json` |
| Configuración del usuario | `%APPDATA%\ContextIndex Agent\agent.json` | `~/Library/Application Support/ContextIndex Agent/agent.json` | `~/.config/contextindex-agent/agent.json` |
| Estado y token de dispositivo | `%LOCALAPPDATA%\ContextIndex Agent` | `~/Library/Application Support/ContextIndex Agent` | `~/.local/state/contextindex-agent` |
| Registros | `%LOCALAPPDATA%\ContextIndex Agent\logs` | `~/Library/Logs/ContextIndex Agent` | `~/.local/state/contextindex-agent/logs` |

El estado contiene rutas, tamaños, fechas y hashes de los archivos sincronizados, nunca su contenido.

## Actualizar y desinstalar {#update}

Para actualizar, instale el paquete más reciente del instalador de Windows, o sustituya el ejecutable por el de un archivo comprimido
más reciente (si el agente en segundo plano está en ejecución, ejecute antes `contextindex-agent autostart uninstall` y, después,
`autostart install --start`); el registro y las carpetas se conservan. Cuando el servidor necesita un agente más reciente, el agente lo
indica y deja de sincronizar hasta que se actualice.

Para desinstalar el paquete del instalador de Windows, desinstale **ContextIndex Agent** en **Configuración → Aplicaciones**: quita el
inicio en segundo plano, cierra la sesión de este dispositivo y quita el programa. En los demás casos, ejecute
`contextindex-agent autostart uninstall` y `contextindex-agent logout` y, después, elimine el ejecutable y las carpetas de la tabla
anterior.

## Solución de problemas {#troubleshooting}

Cada comando termina con un código de salida: `0` completado, `1` completado con un resultado negativo (por ejemplo, una carpeta no se
pudo sincronizar por completo), `2` uso incorrecto o rechazado, `3` no se pudo contactar con el servidor, `4` el servidor rechazó el
dispositivo.

| Mensaje o síntoma | Qué hacer |
|---|---|
| *El agente solo se conecta por HTTPS* | Use la dirección `https://` del servidor. HTTP sin cifrar solo funciona para un servidor en el mismo ordenador. |
| *El código de registro no es válido, ha caducado o ya se ha usado* | Cree un código nuevo en el panel; un código funciona una sola vez y solo para su cuenta. |
| *ya tiene 5 dispositivos conectados* | Revoque un dispositivo que ya no use en <span class="ci-ui" data-key="AgentDevicesTitle">Mis dispositivos</span> y vuelva a registrarse. |
| *El agente cliente está desactivado* o código de salida `4` de inmediato | El administrador ha desactivado el agente cliente o no permite su cuenta. Consulte a su administrador. |
| Código de salida `4` más tarde, en `run` o `sync` | El dispositivo se revocó (en el panel, por un administrador o porque se detectó un token copiado), o su cuenta se desactivó. Vuelva a registrarse con un código nuevo. |
| Código de salida `3`, *no se pudo contactar* | Compruebe la dirección, la red y la configuración del proxy (más arriba). `run` conserva sus cambios y reintenta por sí solo. |
| Errores de TLS o de certificado | Un proxy inspecciona TLS o el servidor usa una entidad de certificación privada: añada su certificado raíz con `configure --extra-root-certificate`. |
| *cuota superada* en `status` | Su almacenamiento en el servidor está lleno. Quite las carpetas que ya no necesite con `--delete-server-copy` o solicite una cuota mayor. |
| Un archivo no aparece en la búsqueda | Ejecute `contextindex-agent status`: enumera los archivos omitidos con el motivo (secreto, marcador de posición, bloqueado, demasiado grande, excluido) y el estado de la última ejecución de indexación. |
| macOS: *Apple no ha podido verificar «contextindex-agent»* | Quite la marca de cuarentena (consulte [Instalación](#install)). Las carpetas de Documentos, Escritorio o Descargas pueden requerir su permiso para el terminal en **Ajustes del Sistema → Privacidad y seguridad**. |
| *El agente ya se está ejecutando para este usuario del sistema operativo* | El agente en segundo plano (o un `run` en otro terminal) está en ejecución; `contextindex-agent autostart status` lo muestra. Deténgalo con `autostart uninstall` antes de ejecutar `run` en un terminal. |
| El agente en segundo plano no sincroniza | `contextindex-agent autostart status` muestra si está instalado y en ejecución; su archivo de registro (más abajo) indica por qué espera (ordenador no registrado, dispositivo rechazado, servidor inaccesible). |
| Linux: `autostart install` falla con *Failed to connect to bus* | No hay una sesión de usuario de systemd (por ejemplo, por SSH sin una sesión de inicio): inicie sesión en el escritorio, o ejecute `loginctl enable-linger` y vuelva a intentarlo. |
| Linux: `run` solo detecta cambios cada pocos minutos | Se ha alcanzado el límite de vigilancia de archivos (`fs.inotify.max_user_watches`) y el agente recurre a nuevos exámenes completos; aumente el límite o ejecute `sync` después de los cambios. |

El agente escribe un archivo de registro por día (`agent-YYYYMMDD.log`, que se conserva durante 7 días; carpeta en la tabla anterior).
Nunca contiene contenido de archivos ni el token de dispositivo.

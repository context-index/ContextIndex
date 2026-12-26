---
title: Ejecución como servicio
description: "Ejecuta el host web de ContextIndex como servicio de Windows, servicio de systemd o demonio de launchd: cómo se comporta el host bajo un gestor de servicios, el directorio de datos de un servicio, la unidad de systemd con sus medidas de seguridad y acceso a la GPU, las actualizaciones y el uso de la CLI junto con un servicio."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

El host web se ejecuta de forma nativa como **servicio de Windows**, como **servicio de systemd** y como **demonio de launchd** (macOS). El host detecta
los servicios de Windows y systemd; si se inicia desde una consola, en Docker, mediante launchd o mediante pruebas, mantiene su comportamiento de consola, que es
también lo que necesita launchd (más abajo).

| Plataforma | Cómo registrarlo | Ejemplo en el archivo de versión |
|---|---|---|
| Windows | [`contextindex service install`](../cli/service.md) en un terminal con privilegios elevados | – |
| Linux (systemd) | [`contextindex service install`](../cli/service.md) como root, o la unidad de ejemplo de forma manual | `contrib/systemd/contextindex.service` |
| macOS (launchd) | [`contextindex service install`](../cli/service.md) como root (`sudo`), o el ejemplo de forma manual | `contrib/launchd/local.contextindex.plist` |
| Docker | el contenedor es el servicio: [Docker](../installation/docker.md) | – |

## Bajo un gestor de servicios {#under-a-service-manager}

- **Servicio de Windows** (nombre del servicio: `ContextIndex`): el host comunica el inicio y la parada al Administrador de control de servicios. Su raíz de contenido
  es la carpeta de `ContextIndex.Web.exe` (su `appsettings.json` y sus archivos estáticos), no el directorio de trabajo del servicio,
  `C:\Windows\System32`. Las advertencias y los errores también se envían al registro de eventos (*Registros de Windows → Aplicación*, origen `ContextIndex`, registrado por
  `service install`), incluido el token de configuración de un solo uso de una instalación nueva ([más abajo](#the-setup-token-of-a-new-service)).
- **systemd** (`Type=notify`): el host comunica que está listo cuando empieza a atender solicitudes, por lo que `systemctl start` y `systemctl enable --now`
  esperan a que lo esté, y comunica `STOPPING` cuando se apaga. Su registro se envía al journal con las prioridades adecuadas
  (`journalctl -u contextindex -p warning` muestra solo advertencias y errores).
- **launchd**: el host mantiene su ciclo de vida de consola. launchd lo detiene con `SIGTERM` (de forma ordenada, dentro de `ExitTimeOut`, 45 segundos), su
  salida se escribe en el archivo de registro de la lista de propiedades y el reinicio solicitado por la configuración inicial se produce dentro del proceso.
- **La parada** (`sc.exe stop`, `systemctl stop`, `launchctl bootout`, un apagado del sistema) es ordenada: las ejecuciones de indexación en curso terminan con el estado *Interrumpido* y las ejecuciones en cola
  permanecen en cola para el siguiente inicio, dentro del tiempo de espera de apagado de 30 segundos del host (`TimeoutStopSec=45` en la unidad deja margen
  para ello). Al apagarse, Windows puede finalizar un servicio antes; las ejecuciones que seguían en curso se marcan como *Interrumpido* en el siguiente inicio.
- **Un reinicio solicitado por la configuración inicial** (después de elegir la base de datos) finaliza el proceso con el código de salida `75`, y el gestor
  de servicios lo vuelve a iniciar: en Windows, mediante las acciones de recuperación con *acciones de error en errores sin bloqueo*
  (`sc.exe failureflag ContextIndex 1`); en systemd, mediante `Restart=on-failure`. `service install` y la unidad de ejemplo configuran ambos mecanismos. Un
  servicio configurado sin ellos permanece detenido tras ese paso: vuelve a iniciarlo.

## El token de configuración de un servicio nuevo {#the-setup-token-of-a-new-service}

Una instalación nueva solicita un **token de configuración** de un solo uso en su página de configuración, también si se accede desde un navegador en el mismo equipo
([Configuración inicial](../getting-started/first-run-setup#the-setup-token)). Un servicio no tiene una consola que puedas consultar, así que lee el token
en su registro:

| Gestor de servicios | Dónde está el token |
|---|---|
| Servicio de Windows | Visor de eventos → *Registros de Windows → Aplicación*, origen `ContextIndex` (una advertencia: `ContextIndex has no users yet. First-run setup token: …`) |
| systemd | `journalctl -u contextindex` |
| launchd | `sudo tail -f /Library/Logs/ContextIndex/contextindex.log` (el archivo que indica la lista de propiedades en `StandardOutPath`) |
| Docker | `docker logs <container>` o `docker compose logs contextindex` |

El token tiene una validez de 30 minutos. Para obtener uno nuevo, selecciona <span class="ci-ui" data-key="SetupTokenRequest">Solicitar un nuevo token</span> en la página de configuración (aparecerá en
el registro), o genera uno en el servidor **con la cuenta del servicio**, utilizando el directorio de datos del servicio, para que corresponda a la
instalación correcta:

```bash
sudo -u contextindex /opt/contextindex/current/cli/contextindex setup-token --new --data /var/lib/contextindex   # Linux
sudo -u _contextindex /opt/contextindex/current/cli/contextindex setup-token --new --data "/Library/Application Support/ContextIndex"   # macOS
docker compose exec contextindex contextindex setup-token --new                                                  # Docker
```

En Windows, ejecuta `contextindex setup-token --new` con `ContextIndex__DataDirectory` establecido en el directorio de datos del servicio, con una
cuenta que tenga permiso de lectura sobre él. También puedes crear el administrador sin el navegador: `contextindex setup-admin <user>` (muestra los
códigos de recuperación del administrador una sola vez). Más información: [Recuperación de contraseña → El token de configuración](./password-recovery#the-setup-token).

## Directorio de datos de un servicio {#data-directory-of-a-service}

Si no se configura, el [directorio de datos](./data-directory.md) es una carpeta de la **cuenta** con la que se ejecuta el proceso:
`%LOCALAPPDATA%\ContextIndex` (Windows), `~/.local/share/contextindex` (Linux) o `~/Library/Application Support/ContextIndex` (macOS).
Un servicio se ejecuta con otra cuenta (Windows: *LocalService*; Linux: el usuario del sistema `contextindex`; macOS: el usuario del sistema `_contextindex`), por lo que su carpeta predeterminada sería otra
(`C:\Windows\ServiceProfiles\LocalService\AppData\Local\ContextIndex`, el directorio personal del usuario del sistema), con una **instalación nueva y
vacía**: sin los proyectos, usuarios y ajustes que creó de forma interactiva. Por tanto:

- `service install`, el ejemplo de systemd y el ejemplo de launchd siempre establecen explícitamente el directorio de datos (`ContextIndex__DataDirectory`):
  `%ProgramData%\ContextIndex` en Windows, `/var/lib/contextindex` en Linux, `/Library/Application Support/ContextIndex` en macOS
  (`--data <dir>` permite elegir otro).
- `service install` indica si ese directorio ya contiene una instalación y, si no la contiene pero el directorio de datos predeterminado de tu cuenta
  sí, indica que el servicio **no** utilizará tu instalación.
- Un servicio que se ejecuta sin un directorio de datos configurado escribe una advertencia en el registro en cada inicio (registro de eventos o journal). Indica el directorio
  que utiliza y si se ha creado allí una instalación nueva y vacía.

### Instalación existente {#existing-installation}

Para seguir utilizando la instalación que creaste de forma interactiva, ejecuta el servicio con tu propia cuenta y tu directorio de datos,
o mueve la instalación al directorio de datos del servicio.

**Tu propia cuenta:**

- **Windows:** `contextindex service install --data "$env:LOCALAPPDATA\ContextIndex" --no-start` (PowerShell, con privilegios elevados); después, configura tu
  cuenta en la pestaña *Iniciar sesión* del servicio en `services.msc` (esto también concede el derecho *Iniciar sesión como servicio*) e inícialo. No
  lo inicies antes: solo tu cuenta puede leer el anillo de claves de esa carpeta.
- **Linux:** `sudo contextindex service install --user <you> --data /home/<you>/.local/share/contextindex --web …`. La unidad mantiene los permisos de
  escritura en esa carpeta a pesar de `ProtectHome=read-only`.
- **macOS:** `sudo contextindex service install --user <you> --data "/Users/<you>/Library/Application Support/ContextIndex" --web …`;
  el demonio se ejecuta entonces con tu cuenta, incluso sin iniciar sesión. O utiliza un agente de launchd, que se ejecuta con tu cuenta mientras tienes la
  sesión iniciada ([más abajo](#launch-agent)).

**Mover la instalación:** detén el host interactivo y copia todo el directorio de datos al del servicio. En Linux:

```bash
sudo cp -a ~/.local/share/contextindex/. /var/lib/contextindex/ && sudo chown -R contextindex: /var/lib/contextindex
```

En macOS:

```bash
sudo cp -a ~/Library/Application\ Support/ContextIndex/. "/Library/Application Support/ContextIndex/" && sudo chown -R _contextindex:_contextindex "/Library/Application Support/ContextIndex"
```

En Windows, el anillo de claves (`keys\`) está cifrado con DPAPI para la cuenta que lo creó, por lo que, tras copiarlo a otra cuenta, los usuarios
deben volver a iniciar sesión y se deben volver a introducir las contraseñas guardadas de los conectores de bases de datos. Con un certificado de Data Protection
(`ContextIndex__DataProtection__CertificatePath`), el anillo de claves se traslada con la carpeta en todas las plataformas.

### La CLI junto con un servicio {#the-cli-next-to-a-service}

Los comandos de la CLI para una instalación de servicio necesitan su directorio de datos: `contextindex --data <service data directory> …`. En Linux y macOS,
ejecútalos con el usuario del servicio para que los archivos nuevos le pertenezcan:

```bash
sudo -u contextindex /opt/contextindex/current/cli/contextindex --data /var/lib/contextindex info                                # Linux
sudo -u _contextindex /opt/contextindex/current/cli/contextindex --data "/Library/Application Support/ContextIndex" info      # macOS
```

En Windows, el anillo de claves pertenece a la cuenta del servicio; utiliza la interfaz web para cualquier operación que implique secretos almacenados. Consulta
la [Referencia de la CLI](../cli/index.md#the-data-directory).

## Servicio de Windows {#windows-service}

En un terminal **con privilegios elevados** (*Ejecutar como administrador*; sin ellos, el comando se detiene y lo indica), con el archivo de versión extraído en una
carpeta accesible para todo el equipo (la cuenta del servicio no puede leer carpetas dentro de los perfiles de usuario):

```powershell
& "C:\Program Files\ContextIndex\contextindex-1.2.3-win-x64\cli\contextindex.exe" service install
contextindex service status       # state, start type, account, executable, data directory, Event Log source (exit code 0 = running)
contextindex service uninstall    # stops it (gracefully) and removes it; the data directory is kept
```

`service install` utiliza `web\ContextIndex.Web.exe` junto a la carpeta `cli\` (`--web <path>` para indicar otro) y:

1. crea el directorio de datos (`--data`, predeterminado: `C:\ProgramData\ContextIndex`) con acceso únicamente para SYSTEM, Administradores y la
   cuenta del servicio (un directorio existente conserva sus permisos y se añade la cuenta del servicio);
2. registra el servicio con `sc.exe create`: inicio *Automático (inicio retrasado)*, cuenta `NT AUTHORITY\LocalService` (`--account
   NetworkService` o `LocalSystem`; una cuenta de usuario se configura después en `services.msc`, en la pestaña *Iniciar sesión*), y acciones de recuperación: reiniciar tras
   5 s, 30 s y, después, cada 60 s (`sc.exe failure ContextIndex reset= 86400 actions= restart/5000/restart/30000/restart/60000`,
   `sc.exe failureflag ContextIndex 1`);
3. establece la variable de entorno del servicio `ContextIndex__DataDirectory=<data directory>` (el valor del registro `Environment` del servicio);
4. registra el origen del registro de eventos `ContextIndex` e inicia el servicio.

Los demás ajustes se añaden al mismo valor `Environment` (un `NAME=value` por línea, por ejemplo, `ASPNETCORE_URLS=http://127.0.0.1:5200`) o
a `web\appsettings.json`.

- **Recursos compartidos de red.** *LocalService* accede a la red de forma anónima; las carpetas de origen en un recurso compartido de red necesitan `--account NetworkService`
  (la cuenta del equipo) o una cuenta de usuario.
- **Las carpetas de origen locales** que no sean legibles por todos los usuarios necesitan permisos de lectura para la cuenta del servicio:
  `icacls C:\repos /grant "NT AUTHORITY\LocalService:(OI)(CI)RX"`.
- **Actualización:** extrae la nueva versión en su propia carpeta y, a continuación,

  ```powershell
  sc.exe stop ContextIndex
  sc.exe config ContextIndex binPath= "\"C:\Program Files\ContextIndex\contextindex-1.2.4-win-x64\web\ContextIndex.Web.exe\""
  sc.exe start ContextIndex
  ```

## Linux (systemd) {#linux-systemd}

Extrae cada versión en su propia carpeta y haz que `/opt/contextindex/current` apunte a la versión en uso; después, como root:

```bash
sudo ln -sfn /opt/contextindex/contextindex-1.2.3-linux-x64 /opt/contextindex/current
sudo /opt/contextindex/current/cli/contextindex service install --web /opt/contextindex/current/web/ContextIndex.Web
contextindex service status                 # or: systemctl status contextindex
journalctl -u contextindex -f               # the log, with the one-time setup token of a new installation
sudo -u contextindex /opt/contextindex/current/cli/contextindex setup-token --new --data /var/lib/contextindex   # a new setup token
sudo /opt/contextindex/current/cli/contextindex service uninstall
```

`service install` crea el usuario del sistema `contextindex` si no existe (`--user` para indicar otro; `useradd --system`, sin shell de inicio de
sesión), lo añade al grupo `render` (acceso a la GPU, consulta más abajo; `video` en sistemas sin `render`), crea el directorio de datos
(`--data`, predeterminado: `/var/lib/contextindex`, modo `0700`), escribe `/etc/systemd/system/contextindex.service` a partir de la unidad de ejemplo con
las rutas de esta instalación y ejecuta `systemctl daemon-reload` y `systemctl enable --now contextindex.service`. Sin root, escribe
la unidad en la carpeta actual y muestra estos comandos para ejecutarlos con `sudo`. Indica `--web` con el enlace `current` como se muestra arriba: sin él, la
unidad apunta a la carpeta de la versión desde la que se ejecuta la CLI.

**Actualización:** extrae la nueva versión, cambia el destino del enlace y ejecuta `sudo systemctl restart contextindex`.

### La unidad {#the-unit}

`contrib/systemd/contextindex.service` también se puede instalar de forma manual; sus comentarios incluyen los comandos. Sus ajustes principales:

| Ajuste | Motivo |
|---|---|
| `Type=notify` | El host comunica que está listo y que se está apagando. |
| `User=contextindex`, `Group=contextindex` | Un usuario del sistema dedicado, sin shell de inicio de sesión. |
| `WorkingDirectory=/opt/contextindex/current/web`, `ExecStart=/opt/contextindex/current/web/ContextIndex.Web` | El host web de la versión en uso. |
| `Environment=ContextIndex__DataDirectory=/var/lib/contextindex` | Siempre explícito (consulta [más arriba](#data-directory-of-a-service)). |
| `StateDirectory=contextindex`, `StateDirectoryMode=0700` | systemd crea el directorio de datos para el usuario del servicio. |
| `CacheDirectory=contextindex`, `Environment=XDG_CACHE_HOME=/var/cache/contextindex` | Cachés de bibliotecas nativas, por ejemplo, la caché de sombreadores de Vulkan del chat de IA. |
| `Restart=on-failure`, `RestartSec=5` | Reinicia tras un fallo y tras el reinicio solicitado por la configuración inicial. |
| `TimeoutStopSec=45` | Margen para el apagado ordenado de 30 segundos. |

**Medidas de seguridad:** `NoNewPrivileges`, `ProtectSystem=strict` con `ReadWritePaths=` establecido en el directorio de datos, `ProtectHome=read-only`,
`PrivateTmp`, `UMask=0077`, sin capacidades (`CapabilityBoundingSet=`), `ProtectKernelTunables`, `ProtectKernelModules`,
`ProtectKernelLogs`, `ProtectControlGroups`, `ProtectHostname`, `RestrictNamespaces`, `RestrictRealtime`, `RestrictSUIDSGID`,
`LockPersonality` y `RestrictAddressFamilies=AF_UNIX AF_INET AF_INET6 AF_NETLINK`. `systemd-analyze security contextindex` le asigna una puntuación de
3.8, *OK*.

Los demás ajustes se añaden en líneas `Environment=`; los secretos, como una cadena de conexión PostgreSQL, deben incluirse en un `EnvironmentFile=` que
solo root pueda leer (la unidad contiene un `EnvironmentFile=-/etc/contextindex/contextindex.env` comentado). Después de un cambio:
`sudo systemctl daemon-reload && sudo systemctl restart contextindex`.

- **Las carpetas de origen** deben ser legibles por el usuario del servicio: utiliza `/srv/...` con los permisos adecuados, o concédele acceso
  (`setfacl -R -m u:contextindex:rX /srv/repos`). Los directorios personales siguen siendo de solo lectura para él y suelen ser privados (modo `0750`).
- **Puerto y modo:** `Environment=ASPNETCORE_URLS=http://127.0.0.1:5200`, `Environment=ContextIndex__DeploymentMode=Central`, … (consulta
  [Modos de implementación](./deployment-modes.mdx)).
- **PostgreSQL en el mismo equipo:** añade `After=postgresql.service` a la sección `[Unit]`.

### Acceso a la GPU {#gpu-access}

El chat de IA ejecuta modelos locales en una GPU mediante Vulkan ([No se utiliza la GPU](../troubleshooting/gpu-not-used.mdx)). La unidad
deliberadamente **no** utiliza `PrivateDevices=`, `ProtectClock=` (las versiones antiguas de systemd lo implementan con una lista de dispositivos permitidos) ni
`DevicePolicy=`, que ocultarían `/dev/dri` y `/dev/nvidia*`, ni tampoco `MemoryDenyWriteExecute=` (el compilador JIT de .NET necesita que esté desactivado).

- El usuario del servicio debe pertenecer al grupo propietario de los nodos de renderizado: normalmente `render`; en sistemas antiguos, `video` (`ls -l /dev/dri`;
  `sudo usermod -aG render contextindex`, o `SupplementaryGroups=render` en la unidad si el grupo existe). `service install` se encarga de ello.
- El controlador propietario de NVIDIA utiliza `/dev/nvidia*`, que normalmente es accesible para todos los usuarios.
- Si aun así restringes los dispositivos (`DevicePolicy=closed`), permite explícitamente el acceso a la GPU:

  ```ini
  DeviceAllow=char-drm rw
  DeviceAllow=/dev/nvidiactl rw
  DeviceAllow=/dev/nvidia0 rw
  DeviceAllow=/dev/nvidia-uvm rw
  ```

## macOS (launchd) {#macos-launchd}

Extrae cada versión en su propia carpeta y haz que `/opt/contextindex/current` apunte a la versión en uso; después:

```bash
sudo ln -sfn /opt/contextindex/contextindex-1.2.3-osx-arm64 /opt/contextindex/current
sudo /opt/contextindex/current/cli/contextindex service install --web /opt/contextindex/current/web/ContextIndex.Web
contextindex service status                                   # or: launchctl print system/local.contextindex
sudo tail -f /Library/Logs/ContextIndex/contextindex.log      # the log, with the one-time setup token of a new installation
sudo /opt/contextindex/current/cli/contextindex service uninstall
```

`service install` necesita root (sin él, se detiene y lo indica). Crea el usuario oculto del sistema `_contextindex` con `dscl` si no existe
(`--user` para indicar otro; un grupo con el mismo nombre, sin shell de inicio de sesión, sin contraseña), crea el directorio de datos (`--data`,
predeterminado: `/Library/Application Support/ContextIndex`, modo `0700`) y el archivo de registro `/Library/Logs/ContextIndex/contextindex.log`
(legible solo por el usuario del servicio, en una carpeta que pertenece a root), escribe `/Library/LaunchDaemons/local.contextindex.plist` a partir del
ejemplo con las rutas de esta instalación y ejecuta `launchctl enable` y `launchctl bootstrap system …`. El demonio se inicia con el equipo,
sin iniciar sesión. Indica `--web` con el enlace `current` como se muestra arriba: sin él, la lista de propiedades apunta a la carpeta de la versión desde la que
se ejecuta la CLI.

**Actualización:** extrae la nueva versión, cambia el destino del enlace y ejecuta `sudo launchctl kickstart -k system/local.contextindex`.

### La lista de propiedades {#the-property-list}

`contrib/launchd/local.contextindex.plist` también se puede instalar de forma manual; sus comentarios incluyen los comandos (el usuario debe existir). Sus claves
principales:

| Clave | Motivo |
|---|---|
| `Label` `local.contextindex` | El nombre del demonio para `launchctl` (`--name` lo cambia a `local.<name>`). |
| `ProgramArguments`, `WorkingDirectory` | El host web de la versión en uso (`/opt/contextindex/current/web`). |
| `UserName`, `GroupName` `_contextindex` | Un usuario oculto del sistema sin shell de inicio de sesión. |
| `EnvironmentVariables`: `ContextIndex__DataDirectory` | Siempre explícito (consulta [más arriba](#data-directory-of-a-service)). |
| `EnvironmentVariables`: `PATH` | El `PATH` propio de launchd no incluye las carpetas de Homebrew; este encuentra Git instalado con Homebrew. |
| `Umask` `63` (`0077`) | Solo el usuario del servicio puede leer los archivos nuevos. |
| `RunAtLoad`, `KeepAlive` con `SuccessfulExit` `false` | Se inicia con el equipo y se reinicia tras un fallo o una salida con código distinto de cero (también con el código de salida `75` tras una actualización desde la aplicación), no tras una parada normal. |
| `ExitTimeOut` `45` | Margen para el apagado ordenado de 30 segundos. |
| `StandardOutPath`, `StandardErrorPath` | El archivo de registro. |

Los ajustes adicionales van en `EnvironmentVariables` (por ejemplo, `ASPNETCORE_URLS`). Después de un cambio:
`sudo launchctl bootout system/local.contextindex` y, a continuación, `sudo launchctl bootstrap system /Library/LaunchDaemons/local.contextindex.plist`.

- **Las carpetas de origen** deben ser legibles por el usuario del servicio (por ejemplo, `sudo chmod -R +a "_contextindex allow read,list,search,readattr,file_inherit,directory_inherit" /path/to/repos`).
  macOS también protege Escritorio, Documentos, Descargas, iCloud Drive y los volúmenes externos: un demonio no puede leerlos sin *Acceso total al
  disco* para `ContextIndex.Web` (*Ajustes del Sistema → Privacidad y seguridad*). Guarda los repositorios que indexa el demonio en otra ubicación, por
  ejemplo, en `/Users/Shared` o `/opt`.
- **GPU:** el chat de IA utiliza Metal en Apple Silicon; no es necesario pertenecer a ningún grupo.

### Agente de launchd {#launch-agent}

Para ejecutar ContextIndex con **tu** usuario mientras tienes la sesión iniciada (tu directorio de datos, tus repositorios, sin un usuario independiente), crea en tu
lugar un agente de launchd: [Iniciar al iniciar sesión (launchd)](../installation/macos.md#4-start-at-login-launchd). `contextindex service` solo gestiona el
demonio.

## En lugar de un servicio: el icono de notificación (Windows) {#tray-icon}

Un servicio de Windows no puede mostrar un icono: se ejecuta en una sesión sin escritorio. En un equipo en el que alguien trabaja, [`contextindex tray`](../cli/reference.mdx#tray) es la alternativa: el host web se ejecuta como un proceso normal del usuario conectado, arranca al iniciar sesión y se detiene e inicia desde su icono del área de notificación ([cómo configurarlo](../installation/windows.md#5-start-automatically-at-sign-in)). Solo se ejecuta mientras tienes la sesión iniciada y usa tu propio directorio de datos. Para un servidor sin sesión de escritorio, instala el servicio.

## Páginas relacionadas {#related-pages}

- [contextindex service](../cli/service.md): el comando, sus opciones, su salida y sus códigos de salida.
- [El directorio de datos](./data-directory.md) y [Modos de implementación](./deployment-modes.mdx).
- Instalación en [Windows](../installation/windows.md), [Linux](../installation/linux.md) y [macOS](../installation/macos.md).
- [Actualización](../installation/upgrading.md).

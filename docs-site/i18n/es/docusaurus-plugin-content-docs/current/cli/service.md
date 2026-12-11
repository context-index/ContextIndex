---
title: "contextindex service"
description: "Registre el host web como servicio de Windows, servicio de systemd o demonio de launchd, elimínelo y consulte su estado: opciones, qué hace cada paso, la salida, las notas sobre el directorio de datos y los códigos de salida."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

`contextindex service` registra el **host web** de un archivo de versión como servicio del sistema operativo, permite quitarlo y muestra su
estado. Funciona con **servicios de Windows**, **systemd** (Linux) y **launchd** (macOS).

```text
contextindex service install [--web <path>] [--data <dir>] [--name <name>] [--account LocalService|NetworkService|LocalSystem]
                             [--user <user>] [--no-start]
contextindex service uninstall [--name <name>]
contextindex service status [--name <name>]
```

A diferencia de los demás comandos, `service` no abre ninguna base de datos ni necesita un directorio de datos propio. Ejecuta las herramientas del sistema operativo
(`sc.exe`, el registro, `useradd`, `systemctl`, `dscl`, `launchctl`). El funcionamiento del servicio una vez iniciado y las reglas del directorio de datos que determinan los
valores predeterminados se explican en [Ejecución como servicio](../administration/running-as-a-service.md).

## Opciones {#options}

| Opción | Efecto | Valor predeterminado |
|---|---|---|
| `--web <path>` | El ejecutable del host web que inicia el servicio. | `web/ContextIndex.Web[.exe]` junto a la carpeta `cli/` del archivo de versión al que pertenece esta CLI |
| `--data <dir>` | El directorio de datos del servicio, establecido explícitamente en el entorno del servicio (`ContextIndex__DataDirectory`). | Windows `%ProgramData%\ContextIndex` (`C:\ProgramData\ContextIndex`); Linux `/var/lib/contextindex`; macOS `/Library/Application Support/ContextIndex` |
| `--name <name>` | El nombre del servicio. La unidad de systemd utiliza ese nombre en minúsculas; la etiqueta de launchd es `local.` seguido de ese nombre en minúsculas. | `ContextIndex` (unidad `contextindex.service`, etiqueta `local.contextindex`) |
| `--account <account>` | Windows: la cuenta del servicio, `LocalService`, `NetworkService` o `LocalSystem`. | `LocalService` |
| `--user <user>` | Linux y macOS: el usuario del sistema dedicado (se crea si no existe). | Linux `contextindex`; macOS `_contextindex` |
| `--no-start` | Registra (y habilita) el servicio sin iniciarlo, por ejemplo, para cambiar primero su cuenta. | se inicia el servicio |

`--data` es la opción global de todos los comandos; en `service install` indica el directorio de datos **del servicio**, no aquel sobre el que actúa esta
invocación de la CLI. Cualquier otra opción provoca un error (consulte [Argumentos y opciones](./index.md#arguments-and-options)). `contextindex service`
sin `install`, `uninstall` ni `status` muestra las instrucciones de uso anteriores y termina con el código de salida `2`.

## Windows {#windows}

Ejecútelo en un terminal **con privilegios elevados** (*Ejecutar como administrador*). Sin derechos de administrador, `install` y `uninstall` se detienen con
<span class="ci-msg">error: Installing a Windows service requires administrator rights. Run this command in an elevated terminal (Run as
administrator).</span> (o <span class="ci-msg">Removing a Windows service …</span>). Extraiga el archivo de versión en una
carpeta común para todo el equipo, como `C:\Program Files\ContextIndex`: la cuenta del servicio normalmente no puede leer las carpetas de un perfil de usuario, y el comando
muestra una advertencia si el host web se encuentra en `C:\Users\`.

```powershell
& "C:\Program Files\ContextIndex\contextindex-1.2.3-win-x64\cli\contextindex.exe" service install
contextindex service status
contextindex service uninstall
```

### install {#windows-install}

1. **El directorio de datos** (`--data`, de forma predeterminada `C:\ProgramData\ContextIndex`) se crea con acceso únicamente para SYSTEM, Administradores y la
   cuenta del servicio. Si el directorio ya existe, conserva sus permisos y se añade la cuenta del servicio. Un directorio de datos dentro de un perfil de
   usuario se deja intacto: el comando indica que el servicio debe ejecutarse con ese usuario (`services.msc`, pestaña *Iniciar sesión*) antes de iniciarse.
2. **El servicio** se registra con `sc.exe create`: tipo de inicio *Automático (inicio retrasado)*, la cuenta `NT AUTHORITY\LocalService`
   (o la indicada en `--account`) y **acciones de recuperación**: reinicio tras 5 segundos, 30 segundos y, después, cada 60 segundos, con el contador de errores
   restablecido al cabo de un día, también cuando el código de salida indica un error (`sc.exe failure … reset= 86400 actions= restart/5000/restart/30000/restart/60000`
   y `sc.exe failureflag … 1`).
3. **El entorno** del servicio recibe `ContextIndex__DataDirectory=<data directory>` (el valor del registro `Environment` del
   servicio).
4. Se registra **el origen del registro de eventos** `ContextIndex` (registro *Aplicación*), para que las advertencias y los errores aparezcan en el Visor de eventos.
5. **Se inicia el servicio**, salvo que se indique `--no-start`.

```text
Installed the Windows service 'ContextIndex': C:\Program Files\ContextIndex\contextindex-1.2.3-win-x64\web\ContextIndex.Web.exe
  account NT AUTHORITY\LocalService, start automatic (delayed), restarts after failures, data directory C:\ProgramData\ContextIndex
  logs: Event Viewer > Windows Logs > Application, source ContextIndex (warnings and errors)
Started. Open http://127.0.0.1:5184 (default address) to complete the first-run setup of a new installation.
```

Si ya existe un servicio con el mismo nombre: <span class="ci-msg">error: A service named 'ContextIndex' already exists. Remove it first:
contextindex service uninstall</span>. Si el servicio se ha registrado pero no se ha iniciado, se muestra
<span class="ci-msg">error: the service was installed but did not start: …</span> y se recomienda consultar el registro *Aplicación* (orígenes
`ContextIndex` y `.NET Runtime`) e iniciarlo con `sc.exe start ContextIndex`.

### uninstall {#windows-uninstall}

Detiene el servicio (de forma ordenada: las ejecuciones de indexación en curso terminan como *Interrumpido*), lo elimina con `sc.exe delete` y quita el origen del registro de
eventos si ningún otro servicio de ContextIndex lo utiliza. Los eventos ya registrados permanecen en el registro *Aplicación* y **se conserva el directorio de
datos**: <span class="ci-msg">The data directory C:\ProgramData\ContextIndex was kept; delete it yourself if it is no longer needed.</span>

### status {#windows-status}

```text
Service 'ContextIndex': Running
  start:          automatic (delayed)
  account:        NT AUTHORITY\LocalService
  executable:     "C:\Program Files\ContextIndex\contextindex-1.2.3-win-x64\web\ContextIndex.Web.exe"
  data directory: C:\ProgramData\ContextIndex
  Event Log:      source ContextIndex (Application)
```

`status` no necesita privilegios elevados. Un servicio registrado sin la variable muestra `data directory: not configured (the service account's
default)`.

## Linux (systemd) {#linux}

Como **root**, el comando instala e inicia el servicio. Sin root, escribe el archivo de unidad en la carpeta actual y muestra los
comandos que debe ejecutar con `sudo`:

```text
Wrote /home/ada/contextindex.service. Installing a systemd service needs root; run:
  sudo useradd --system --user-group --home-dir /var/lib/contextindex --no-create-home --shell /usr/sbin/nologin contextindex
  sudo usermod --append --groups render contextindex
  sudo install -d -m 0700 -o contextindex -g contextindex /var/lib/contextindex
  sudo install -m 0644 /home/ada/contextindex.service /etc/systemd/system/contextindex.service
  sudo systemctl daemon-reload
  sudo systemctl enable --now contextindex.service
Then: systemctl status contextindex.service; journalctl -u contextindex.service -f (the log shows the one-time setup token of a new installation).
```

Indique `--web` con una ruta estable, por ejemplo, el enlace `current` de la [estructura recomendada](../administration/running-as-a-service.md#linux-systemd):
sin esta opción, la unidad apunta a la carpeta con número de versión desde la que se ejecuta la CLI, y una actualización requeriría una nueva unidad.

```bash
sudo /opt/contextindex/current/cli/contextindex service install --web /opt/contextindex/current/web/ContextIndex.Web
contextindex service status
sudo /opt/contextindex/current/cli/contextindex service uninstall
```

### install {#linux-install}

1. **El usuario del servicio** `contextindex` (o el indicado en `--user`) se crea si no existe: un usuario del sistema con su propio grupo, sin shell de inicio de sesión
   y con el directorio de datos como directorio personal (`useradd --system`).
2. **Acceso a la GPU:** el usuario se añade al grupo `render` (en sistemas donde no existe: `video`), propietario de los nodos de renderizado de la GPU que
   utiliza el backend Vulkan del chat de IA.
3. **El directorio de datos** (`--data`, de forma predeterminada `/var/lib/contextindex`) se crea con el modo `0700` para el usuario del servicio. Las carpetas superiores
   a un directorio de datos situado dentro del directorio personal de un usuario existente se crean para ese usuario.
4. **La unidad** `/etc/systemd/system/contextindex.service` se escribe a partir de la unidad de ejemplo del archivo de versión
   (`contrib/systemd/contextindex.service`), con el host web, el usuario, el grupo y el directorio de datos de esta instalación. Si el directorio de datos
   es distinto de `/var/lib/contextindex`, `ReadWritePaths=` de la unidad lo especifica, para que siga admitiendo escritura a pesar de `ProtectHome=read-only`.
5. `systemctl daemon-reload` y `systemctl enable --now contextindex.service` (con `--no-start`: solo `enable`). Cada comando se
   muestra precedido de `+`.

```text
Installed and started contextindex.service as user 'contextindex' with the data directory /var/lib/contextindex.
Log: journalctl -u contextindex.service -f. Open http://127.0.0.1:5184 (default address) to complete the first-run setup of a new installation.
```

El comando se detiene si systemd no está en ejecución (<span class="ci-msg">error: systemd is not running on this machine. Run the web host directly
or under your init system (docs/DEPLOYMENT.md).</span>), si la unidad ya existe (<span class="ci-msg">error:
/etc/systemd/system/contextindex.service already exists. Remove the service first: contextindex service uninstall</span>) y si falla un
paso de `systemctl` (indica el paso y su código de salida y sugiere `systemctl status` y `journalctl -xeu`). Muestra una advertencia si el
host web se encuentra en `/home` o `/root`, donde el usuario del servicio podría no tener acceso de lectura.

### uninstall {#linux-uninstall}

Como root: `systemctl disable --now contextindex.service`, `rm -f /etc/systemd/system/contextindex.service` y
`systemctl daemon-reload`. **Se conservan el usuario del servicio y el directorio de
datos** (elimínelos con `userdel` y `rm -r` cuando ya no los necesite). Sin root, muestra los comandos para
`sudo`.

### status {#linux-status}

```text
Service contextindex.service: active (running)
  enabled:        enabled
  unit file:      /etc/systemd/system/contextindex.service
  user:           contextindex
  main process:   48213 (last exit status 0, restarts 0)
  data directory: /var/lib/contextindex
  log:            journalctl -u contextindex.service
```

`status` no necesita root.

## macOS (launchd) {#macos}

El comando necesita **root**: ejecútelo con `sudo`. Sin root, `install` y `uninstall` se detienen con
<span class="ci-msg">error: Installing a launchd daemon needs root. Run: sudo contextindex service install (with the same options).</span>
(o <span class="ci-msg">Removing a launchd daemon needs root. …</span>) y no escriben nada. Extraiga el archivo de versión en
`/opt/contextindex` e indique `--web` con el enlace `current` de la [estructura recomendada](../administration/running-as-a-service.md#macos-launchd):
el usuario del servicio no puede leer carpetas dentro de su carpeta personal, y el comando muestra una advertencia si el host web se encuentra en `/Users`.

```bash
sudo /opt/contextindex/current/cli/contextindex service install --web /opt/contextindex/current/web/ContextIndex.Web
contextindex service status
sudo /opt/contextindex/current/cli/contextindex service uninstall
```

### install {#macos-install}

1. **El usuario del servicio** `_contextindex` (o el indicado en `--user`) se crea con `dscl` si no existe: un usuario oculto del sistema con un grupo
   del mismo nombre y el mismo id (el id libre más alto por debajo de 500), sin shell de inicio de sesión (`/usr/bin/false`), sin contraseña y con el directorio
   de datos como directorio personal.
2. **El directorio de datos** (`--data`, de forma predeterminada `/Library/Application Support/ContextIndex`) se crea con el modo `0700` para el usuario del
   servicio. Las carpetas superiores a un directorio de datos situado dentro del directorio personal de un usuario existente se crean para ese usuario.
3. **El archivo de registro** `/Library/Logs/ContextIndex/contextindex.log` se crea solo para el usuario del servicio (modo `0600`) en una carpeta que
   pertenece a root. Recibe la salida de consola del host, incluido el token de configuración de un solo uso de una instalación nueva.
4. **El demonio** `/Library/LaunchDaemons/local.contextindex.plist` se escribe a partir del ejemplo del archivo de versión
   (`contrib/launchd/local.contextindex.plist`), con el host web, el usuario, el grupo, el directorio de datos y el archivo de registro de esta instalación.
5. `launchctl enable system/local.contextindex` y `launchctl bootstrap system /Library/LaunchDaemons/local.contextindex.plist`, que
   lo inicia (con `--no-start`: solo `enable`; el demonio se inicia entonces en el siguiente arranque). Cada comando se muestra precedido de `+`.

```text
Installed and started the launchd daemon local.contextindex as user '_contextindex' with the data directory /Library/Application Support/ContextIndex.
Log: sudo tail -f /Library/Logs/ContextIndex/contextindex.log. Open http://127.0.0.1:5184 (default address) to complete the first-run setup of a new installation.
```

El comando se detiene si la lista de propiedades ya existe (<span class="ci-msg">error: /Library/LaunchDaemons/local.contextindex.plist
already exists. Remove the service first: contextindex service uninstall</span>) y si falla un paso (indica el paso y su código de salida
y sugiere `launchctl print system/local.contextindex` y el archivo de registro).

### uninstall {#macos-uninstall}

`launchctl bootout system/local.contextindex` (detiene el demonio de forma ordenada y espera a que termine) y
`rm -f /Library/LaunchDaemons/local.contextindex.plist`. **Se conservan el usuario del servicio, el directorio de datos y el registro** (elimínelos con
`dscl . -delete /Users/_contextindex`, `dscl . -delete /Groups/_contextindex` y `rm -r` cuando ya no los necesite).

### status {#macos-status}

```text
Service local.contextindex: running
  property list:  /Library/LaunchDaemons/local.contextindex.plist
  user:           _contextindex
  executable:     /opt/contextindex/current/web/ContextIndex.Web
  main process:   48213 (last exit code (never exited))
  data directory: /Library/Application Support/ContextIndex
  log:            /Library/Logs/ContextIndex/contextindex.log
```

`status` no necesita root. Un demonio instalado pero no cargado (después de `--no-start`) muestra `not loaded`.

## Qué instalación utiliza el servicio {#which-installation}

El servicio nunca utiliza el directorio de datos de **su** cuenta de usuario. `install` indica qué encontrará el servicio en su directorio de datos:

- <span class="ci-msg">The data directory … already contains a ContextIndex installation; the service serves it.</span> En Windows,
  añade que el anillo de claves de esa carpeta está cifrado con DPAPI para la cuenta que lo creó: si no es la cuenta del servicio,
  los usuarios deberán volver a iniciar sesión y las contraseñas guardadas de los conectores de bases de datos deberán introducirse de nuevo.
- <span class="ci-msg">The service uses the data directory …. It contains no installation yet: the first start creates a new one with its own
  first-run setup.</span> Si su cuenta tiene una instalación en su directorio de datos predeterminado, la línea siguiente lo indica:
  <span class="ci-msg">Your user account's installation in … is NOT used by the service.</span>

Para utilizar la instalación que creó de forma interactiva, ejecute el servicio con su propia cuenta y su directorio de datos, o traslade la
instalación: [Instalación existente](../administration/running-as-a-service.md#existing-installation).

## Códigos de salida {#exit-codes}

| Código | `install`, `uninstall` | `status` |
|---|---|---|
| `0` | Listo (también: no hay nada que quitar) | El servicio está en ejecución (systemd: `active`; launchd: `running`) |
| `2` | Una línea `error:` indica el motivo: no hay derechos de administrador o no hay root (macOS), el servicio existe, no se ha encontrado el host web, systemd no está en ejecución, ha fallado un paso | No se ha podido leer el estado |
| `3` | – | Instalado, pero no está en ejecución |
| `4` | – | No instalado |

Los códigos de `status` siguen los de `systemctl status` y la convención LSB, por lo que los scripts pueden comprobarlos directamente.

## Páginas relacionadas {#related-pages}

- [Ejecución como servicio](../administration/running-as-a-service.md): la integración con el gestor de servicios, las reglas del directorio de datos, la
  unidad de systemd y su refuerzo de seguridad, el acceso a la GPU y el demonio de launchd.
- [El directorio de datos](../administration/data-directory.md).
- Instalación en [Windows](../installation/windows.md), [Linux](../installation/linux.md) y [macOS](../installation/macos.md).
- [Referencia de la CLI](./index.md).

---
title: "Instalar en macOS"
description: "Instale ContextIndex desde el archivo de versión en un Mac con Apple Silicon: descarga, verificación, Gatekeeper y cuarentena, inicio al iniciar sesión con launchd y directorio de datos."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Esta página explica cómo instalar el archivo de versión en un **Mac con Apple Silicon** (M1 o posterior; `uname -m` muestra `arm64`). No hay servidor
para los **Mac con Intel** (`uname -m` muestra `x86_64`): ONNX Runtime no tiene compilación para Mac con Intel posterior a la 1.23.2. Un Mac con Intel puede utilizar el
[agente cliente](./client-agent) con un servidor en otro equipo
([Requisitos del sistema](../getting-started/system-requirements#windows-arm64-and-intel-macs)).

## Requisitos {#requirements}

- macOS en Apple Silicon (`osx-arm64`).
- No es necesario instalar .NET: el archivo incluye el entorno de ejecución.
- Opcional: Git para la indexación con reconocimiento de Git. macOS ofrece instalar las herramientas de línea de comandos la primera vez que se ejecuta `git`
  (`xcode-select --install`); también puede usar Homebrew (`brew install git`).

El chat de IA local se ejecuta en la CPU en macOS (la CPU de Apple Silicon es rápida; ContextIndex solo delega el procesamiento en GPU a través de Vulkan, no de Metal). Consulte
[Requisitos del sistema](../getting-started/system-requirements#gpu-optional). Los modelos de embeddings pueden usar CoreML en Apple Silicon
(*GPU de Apple / Neural Engine*) cuando un administrador lo selecciona en
[Modelos y embeddings → Hardware](../user-guide/models-and-embeddings#hardware); esto aún no se ha verificado en hardware real y, si se produce algún
fallo, se utiliza la CPU como alternativa.

## Paquete de instalación {#installer-package}

El **pkg** instala ContextIndex para todos los usuarios y lo ejecuta como demonio de launchd que se inicia con el equipo. Es la opción adecuada
para un Mac que ofrece ContextIndex de forma permanente. Los pasos 1 a 4 siguientes describen el archivo comprimido, que sigue siendo la opción para el uso con su
propia cuenta.

1. Descargue `contextindex-0.9.0-beta.4-osx-arm64.pkg` y `SHA256SUMS.txt` de la página de GitHub Releases del proyecto y compruebe el archivo
   ([Verificar una descarga](./verify-download)):

   ```bash
   grep '  contextindex-0.9.0-beta.4-osx-arm64.pkg$' SHA256SUMS.txt | shasum -a 256 -c
   ```

2. Instálelo en Terminal (o abra el archivo en el Finder y siga el instalador):

   ```bash
   sudo installer -pkg contextindex-0.9.0-beta.4-osx-arm64.pkg -target /
   ```

3. Abra **http://127.0.0.1:5184** y complete la [configuración inicial](../getting-started/first-run-setup). Esta pide un token de configuración de un solo uso,
   que el servicio escribe en su archivo de registro:

   ```bash
   sudo tail -f /Library/Logs/ContextIndex/contextindex.log
   ```

**Gatekeeper.** El paquete **aún no está firmado** con un Developer ID (ni notarizado). Cuando lo ha descargado un navegador, macOS lo bloquea
al abrirlo en el Finder con un mensaje como *No se ha abierto «contextindex-… .pkg»*. Después de comprobar la descarga con
`SHA256SUMS.txt`, permítalo en *Ajustes del Sistema → Privacidad y seguridad → Abrir igualmente*, o quite antes la marca de cuarentena:

```bash
xattr -d com.apple.quarantine contextindex-0.9.0-beta.4-osx-arm64.pkg
```

Los archivos descargados con `curl` o `gh release download` no llevan marca de cuarentena. Más información: [Verificar una descarga](./verify-download#macos-gatekeeper).

| Qué | Dónde |
|---|---|
| El programa | `/usr/local/contextindex` (el contenido del archivo comprimido) |
| La CLI | El enlace `/usr/local/bin/contextindex` |
| El servicio | El demonio de launchd `local.contextindex` (`/Library/LaunchDaemons/local.contextindex.plist`), ejecutado por un usuario de sistema oculto; se inicia al final de la instalación y en cada arranque |
| El directorio de datos | `/Library/Application Support/ContextIndex`, no su `~/Library/Application Support/ContextIndex` |
| El registro y el token de configuración | `/Library/Logs/ContextIndex/contextindex.log` |
| El recibo del paquete | `ch.contextindex.contextindex` (`pkgutil --pkg-info ch.contextindex.contextindex`) |

Los detalles del demonio están en [Ejecutar como servicio](../administration/running-as-a-service.md#macos-launchd).

**Actualización:** instale el pkg de la nueva versión. Su paso preinstall elimina primero la versión anterior con su servicio, de modo que ningún archivo antiguo
queda junto a los nuevos; el directorio de datos nunca se toca. [Actualización](./upgrading#installer-packages) detalla los pasos.

**Desinstalación:** los paquetes de macOS no tienen desinstalador, por lo que el paquete incluye uno:

```bash
sudo /usr/local/contextindex/uninstall.sh
```

Elimina el servicio, `/usr/local/contextindex`, el enlace y el recibo del paquete. El directorio de datos se conserva.

## 1. Descargar y verificar {#1-download-and-verify}

Descargue `contextindex-<version>-osx-arm64.tar.gz` y `SHA256SUMS.txt` desde la página de versiones del proyecto en GitHub y, a continuación, ejecute:

```bash
grep '  contextindex-<version>-osx-arm64.tar.gz$' SHA256SUMS.txt | shasum -a 256 -c
# contextindex-<version>-osx-arm64.tar.gz: OK
```

Recomendado: compruebe la firma de `SHA256SUMS.txt` con cosign ([Verificar una descarga](./verify-download#signature)).

## 2. Extraer {#2-extract}

```bash
mkdir -p ~/Applications/ContextIndex
tar -xzf contextindex-<version>-osx-arm64.tar.gz -C ~/Applications/ContextIndex
```

### Gatekeeper y cuarentena {#gatekeeper-and-quarantine}

Los binarios tienen una firma ad hoc, pero **no están notarizados**. Los archivos descargados con un navegador llevan el atributo de cuarentena y Gatekeeper
impide que se ejecuten (*No se puede abrir «ContextIndex.Web» porque no se puede verificar el desarrollador*, o las bibliotecas nativas no se
cargan). Tras comprobar la descarga con `SHA256SUMS.txt`, elimine el atributo de toda la carpeta:

```bash
xattr -dr com.apple.quarantine ~/Applications/ContextIndex/contextindex-<version>-osx-arm64
```

Elimínelo de la carpeta, no solo del ejecutable: las bibliotecas nativas (el entorno de ejecución de ONNX y llama.cpp) también se cargan desde ella.
Los archivos descargados con `curl` o `gh release download` no llevan el atributo de cuarentena.

## 3. Iniciar {#3-start}

```bash
~/Applications/ContextIndex/contextindex-<version>-osx-arm64/web/ContextIndex.Web
```

```text
info: ContextIndex.Startup[0]
      ContextIndex data directory: /Users/<you>/Library/Application Support/ContextIndex; database: Sqlite (default); deployment mode: Local
info: Microsoft.Hosting.Lifetime[14]
      Now listening on: http://127.0.0.1:5184
```

Abra **http://127.0.0.1:5184** y complete la [configuración inicial](../getting-started/first-run-setup). <kbd>Ctrl</kbd>+<kbd>C</kbd>
en el terminal detiene ContextIndex.

Añada la CLI a su `PATH` para que esté disponible en el terminal y para sus agentes de programación:

```bash
mkdir -p ~/.local/bin
ln -sf ~/Applications/ContextIndex/contextindex-<version>-osx-arm64/cli/contextindex ~/.local/bin/contextindex
# add ~/.local/bin to PATH in ~/.zshrc if it is not there: export PATH="$HOME/.local/bin:$PATH"
contextindex info
```

Para obtener más información, también sobre las aplicaciones iniciadas desde el Dock y sobre *command not found*, consulte
[Instalar la CLI](../cli/install.md#macos).

## 4. Iniciar al iniciar sesión (launchd) {#4-start-at-login-launchd}

ContextIndex no tiene ningún elemento en la barra de menús ni ningún ítem de inicio propio. Un agente de launchd lo inicia cuando usted inicia sesión y lo reinicia si se detiene.
(El ejemplo incluido en el archivo, `contrib/launchd/local.contextindex.plist`, es un demonio para todo el sistema, descrito en
[Ejecución como servicio](../administration/running-as-a-service.md#macos-launchd).) Para la carpeta utilizada en esta página, cree el agente
de la siguiente manera:

```xml title="~/Library/LaunchAgents/org.contextindex.web.plist"
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>Label</key><string>org.contextindex.web</string>
  <key>ProgramArguments</key>
  <array>
    <string>/Users/YOU/Applications/ContextIndex/contextindex-VERSION-osx-arm64/web/ContextIndex.Web</string>
  </array>
  <key>WorkingDirectory</key><string>/Users/YOU/Applications/ContextIndex/contextindex-VERSION-osx-arm64/web</string>
  <key>RunAtLoad</key><true/>
  <key>KeepAlive</key><dict><key>SuccessfulExit</key><false/></dict>
  <key>StandardOutPath</key><string>/Users/YOU/Library/Logs/ContextIndex.log</string>
  <key>StandardErrorPath</key><string>/Users/YOU/Library/Logs/ContextIndex.log</string>
</dict>
</plist>
```

Sustituya `YOU` y `VERSION` y, a continuación, ejecute:

```bash
launchctl bootstrap gui/$(id -u) ~/Library/LaunchAgents/org.contextindex.web.plist
launchctl kickstart -k gui/$(id -u)/org.contextindex.web     # restart
launchctl bootout gui/$(id -u)/org.contextindex.web          # stop and unload
tail -f ~/Library/Logs/ContextIndex.log                       # the log
```

El agente se ejecuta con su cuenta de usuario, por lo que utiliza su directorio de datos y puede leer sus repositorios. launchd lo detiene con `SIGTERM` y el host
se cierra de forma ordenada (las ejecuciones de indexación en curso terminan con el estado *Interrumpido*); añada `<key>ExitTimeOut</key><integer>45</integer>` para concederle los
30 segundos completos. Para iniciar ContextIndex con el equipo, sin iniciar sesión y con un usuario del sistema independiente, instálelo en su lugar como
demonio de launchd: `sudo contextindex service install` ([Ejecución como servicio](../administration/running-as-a-service.md#macos-launchd)).

launchd inicia los programas con un `PATH` mínimo. Si Git se instaló con Homebrew, añada una entrada `EnvironmentVariables` con
`PATH` = `/opt/homebrew/bin:/usr/bin:/bin` al archivo plist; de lo contrario, la indexación con reconocimiento de Git tratará las carpetas como carpetas normales. Las claves de configuración se incluyen
en el mismo diccionario `EnvironmentVariables`, por ejemplo, `ContextIndex__DataDirectory`.

## Carpetas y permisos {#folders-and-permissions}

| Ruta | Contenido |
|---|---|
| `~/Applications/ContextIndex/contextindex-<version>-osx-arm64/` | El programa |
| `~/Library/Application Support/ContextIndex/` | El [directorio de datos](../administration/data-directory) |

macOS protege algunas carpetas (Escritorio, Documentos, Descargas, iCloud Drive y volúmenes externos). Cuando ContextIndex indexa orígenes ubicados en ellas,
macOS puede solicitar permiso de acceso para el terminal (o, en el caso de un agente de launchd, para ContextIndex) la primera vez; sin ese permiso, la carpeta no se puede leer
y la ejecución de indexación informa de ello. Los repositorios ubicados en otra carpeta, como `~/src`, no se ven afectados.

En macOS, el anillo de claves del directorio de datos se almacena sin cifrar, a menos que se configure un certificado
(`ContextIndex__DataProtection__CertificatePath`); ContextIndex restringe el acceso al directorio de datos a su usuario (`0700`).

## Solución de problemas {#troubleshooting}

| Síntoma | Causa | Solución |
|---|---|---|
| *No se puede abrir porque no se puede verificar el desarrollador*, o *library load disallowed by system policy* | Atributo de cuarentena | `xattr -dr com.apple.quarantine <folder>` ([más arriba](#gatekeeper-and-quarantine)) |
| *address already in use* | El puerto 5184 está ocupado. | Detenga el otro proceso o inicie con `--urls http://127.0.0.1:5185`. |
| No se indexa una carpeta de Documentos o Escritorio | Protección de la privacidad de macOS | Permita el acceso en Ajustes del Sistema → Privacidad y seguridad → Archivos y carpetas (o Acceso total al disco), o mueva los orígenes. |
| El chat de IA local es más lento que en un PC con GPU | No hay aceleración por GPU en macOS | Es lo previsto; elija un modelo más pequeño. |

Más información: [Solución de problemas](../troubleshooting/).

## Páginas relacionadas {#related-pages}

- [Inicio rápido](../getting-started/quick-start)
- [Actualización](./upgrading), [Copia de seguridad y restauración](./backup-and-restore), [Desinstalar](./uninstall)

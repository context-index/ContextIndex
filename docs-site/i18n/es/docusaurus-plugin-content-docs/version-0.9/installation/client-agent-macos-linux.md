---
title: "Paquetes del agente cliente para macOS y Linux"
description: "Instale el agente cliente con el paquete de macOS o con los paquetes Debian y RPM, ejecútelo en segundo plano para todos los usuarios y despliéguelo con un MDM (Jamf Pro, Intune) o una herramienta de gestión de flotas (Ansible)."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Además de los archivos comprimidos descritos en [Agente cliente](./client-agent), cada versión incluye paquetes de instalación del
agente cliente para macOS y Linux. Instalan el agente para todos los usuarios del ordenador, lo inician en segundo plano en la sesión de
cada usuario y leen una **configuración del equipo** que el departamento de TI establece una sola vez para todos los usuarios. Cada
usuario sigue conectando el ordenador a su propia cuenta; nada de lo que instala un paquete puede leer las carpetas de otro usuario.

| Plataforma | Paquete | Instala |
|---|---|---|
| macOS (Apple Silicon; Intel: `osx-x64`) | `contextindex-agent-<version>-osx-arm64.pkg`, `…-osx-x64.pkg` | `/usr/local/contextindex-agent/`, el comando `/usr/local/bin/contextindex-agent`, el LaunchAgent `/Library/LaunchAgents/local.contextindex.agent.plist` |
| Debian, Ubuntu (x64, ARM64) | `contextindex-agent-<version>-linux-x64.deb`, `…-linux-arm64.deb` | `/usr/bin/contextindex-agent`, la unidad de usuario de systemd `contextindex-agent.service`, `/etc/contextindex-agent/agent.json` |
| Fedora, RHEL, AlmaLinux, Rocky Linux (x64, ARM64) | `contextindex-agent-<version>-linux-x64.rpm`, `…-linux-arm64.rpm` | lo mismo que el paquete Debian |

Compruebe primero la descarga con el `SHA256SUMS.txt` de la versión ([Verificar una descarga](./verify-download)). Para instalar los
paquetes se necesitan derechos de administrador; el propio agente siempre se ejecuta como el usuario que ha iniciado sesión, nunca como
root.

## macOS {#macos}

En un Mac con Intel, utilice `contextindex-agent-<version>-osx-x64.pkg`; todo lo demás es igual.

```bash
sudo installer -pkg contextindex-agent-<version>-osx-arm64.pkg -target /
contextindex-agent --version
```

El paquete no está firmado con un Developer ID de Apple y el ejecutable tiene una firma ad hoc. `sudo installer`, un MDM y las
descargas con `curl` lo instalan sin preguntar. Un paquete descargado con un navegador y abierto en el Finder queda bloqueado por
Gatekeeper la primera vez: ábralo con clic derecho > **Abrir**, o quite antes la marca de cuarentena con
`xattr -d com.apple.quarantine contextindex-agent-<version>-osx-arm64.pkg` ([macOS Gatekeeper](./verify-download#macos-gatekeeper)).

Tras la instalación, el agente se ejecuta en la sesión de cada usuario (se inicia al iniciar sesión y, de inmediato, para los usuarios
que tenían la sesión iniciada durante la instalación). Hasta que un usuario conecta el ordenador, el agente espera el registro.
Después, cada usuario ejecuta una vez:

```bash
contextindex-agent enroll https://contextindex.example.org     # pide el código de registro del panel
contextindex-agent add ~/src/my-app
```

**Archivo de configuración junto al paquete.** Cuando un archivo llamado `contextindex-agent.json` se encuentra en la misma carpeta que
el paquete, la instalación incorpora sus ajustes a la configuración del equipo. Usa el formato de `agent.json` (consulte
[Configuración](#settings)); un `enrollmentCode` opcional conecta el ordenador para el usuario que tiene la sesión iniciada en la
pantalla durante la instalación y nunca se escribe en un archivo. Un código funciona una sola vez y solo para la cuenta para la que se
creó, así que úselo para un único ordenador, nunca en un archivo que entregue a varias personas:

```json
{ "server": "https://contextindex.example.org", "enrollmentCode": "XXXX-XXXX-XXXX" }
```

**Desinstalar.** Si el dispositivo también debe desaparecer del servidor, ejecute primero `contextindex-agent logout` como cada usuario
(o revoque el dispositivo más tarde en el panel) y, después:

```bash
sudo /usr/local/contextindex-agent/uninstall.sh                                  # conserva la configuración del equipo
sudo /usr/local/contextindex-agent/uninstall.sh --remove-machine-configuration   # también la elimina
```

El script de desinstalación nunca elimina los datos de un usuario: el registro del dispositivo, el estado y los archivos de registro
permanecen en la carpeta personal de cada usuario (las rutas están en [Agente cliente](./client-agent#settings)).

## Debian y Ubuntu {#debian}

```bash
sudo apt install ./contextindex-agent-<version>-linux-x64.deb
contextindex-agent --version
```

## Fedora, RHEL y distribuciones compatibles {#rpm}

```bash
sudo dnf install ./contextindex-agent-<version>-linux-x64.rpm
contextindex-agent --version
```

### Qué hacen los paquetes de Linux {#linux-background}

- La unidad de usuario de systemd `contextindex-agent.service` (en `/usr/lib/systemd/user`) se **activa para todos los usuarios** en la
  primera instalación (`systemctl --global enable`). Se inicia en el siguiente inicio de sesión de cada usuario y, de inmediato, para los
  usuarios que tenían la sesión iniciada durante la instalación. Se ejecuta con los derechos del usuario y escribe su registro en el
  journal y en `~/.local/state/contextindex-agent/logs`.
- Para que el agente no se inicie para todos, ejecute `sudo systemctl --global disable contextindex-agent.service`; las actualizaciones
  respetan esa decisión. Un usuario concreto lo desactiva con `systemctl --user disable --now contextindex-agent.service`.
- El agente solo sincroniza también mientras un usuario tiene la sesión cerrada si está activado el lingering
  (`sudo loginctl enable-linger <user>`).
- `/etc/contextindex-agent/agent.json` es un archivo de configuración del paquete: las actualizaciones nunca sobrescriben sus cambios.
- Las actualizaciones reinician los agentes en ejecución con el nuevo ejecutable. Quitar el paquete (`apt remove`, `dnf remove`) los
  detiene y elimina el ejecutable y la unidad; `apt purge` elimina también `/etc/contextindex-agent`. Ningún paso del paquete toca los
  datos de un usuario.

## El icono en Linux y macOS {#tray-icon}

Los paquetes añaden la entrada de inicio automático XDG `/etc/xdg/autostart/contextindex-agent-tray.desktop`, de modo que el
[icono de la bandeja](./client-agent#tray-icon) aparece en el siguiente inicio de sesión en el escritorio; `autostart install` escribe la
misma entrada para el ejecutable instalado. Un usuario lo desactiva con un archivo de ese nombre en `~/.config/autostart/` que contenga
`Hidden=true`. El icono necesita GTK 3 y `libayatana-appindicator3` (o `libappindicator3`); GNOME solo lo muestra con una extensión
AppIndicator. Sin ellos, y en servidores, el agente funciona como antes y `contextindex-agent tray` explica por qué no hay icono. En
macOS, el arranque en segundo plano del agente muestra el icono en la barra de menús.

## Configuración para todos los usuarios {#settings}

La configuración del equipo contiene los ajustes que el departamento de TI decide para todos los usuarios; el formato es el de
`agent.json`:

```json
{
  "server": "https://contextindex.example.org",
  "proxy": "http://proxy.example.org:8080",
  "tls": { "extraRootCertificate": "/etc/ssl/certs/company-root-ca.pem" },
  "extraExcludePatterns": ["*.log", "tmp/"],
  "locked": true
}
```

| Ajuste | Significado |
|---|---|
| `server` | La dirección del servidor que usa `enroll` cuando el usuario no indica ninguna. |
| `deviceName` | El nombre del dispositivo que se muestra en el panel (predeterminado: el nombre del ordenador). |
| `proxy` | Un proxy explícito en lugar del proxy del sistema. |
| `tls.extraRootCertificate` | Un certificado raíz de confianza además de los del sistema (un proxy que inspecciona TLS, una entidad de certificación privada). |
| `extraExcludePatterns` | Patrones que se excluyen además de las reglas del servidor (el agente solo puede ser más estricto que el servidor). |
| `debounceSeconds`, `rescanMinutes`, `heartbeatMinutes` | La temporización de la sincronización en segundo plano. |
| `locked` | `true`: estos ajustes prevalecen sobre los ajustes propios de los usuarios, el entorno y las opciones de la línea de comandos. |

El archivo es `/Library/Application Support/ContextIndex Agent/agent.json` en macOS y `/etc/contextindex-agent/agent.json` en Linux.
Todos los usuarios pueden leerlo, por lo que no debe contener secretos (ni códigos de registro ni contraseñas de proxy). Escríbalo con su
herramienta de despliegue o con `sudo contextindex-agent configure --scope machine --server https://contextindex.example.org`.
`contextindex-agent configure` muestra a cada usuario qué valor prevalece y de dónde procede.

## Desplegar con un MDM (macOS) {#mdm}

1. **Paquete.** Suba `contextindex-agent-<version>-osx-arm64.pkg` a su MDM como paquete de instalación: en Jamf Pro, como paquete de
   una política; en Microsoft Intune, como aplicación de macOS (PKG); en Kandji o Mosyle, como aplicación personalizada. Gatekeeper no
   bloquea las instalaciones mediante MDM.
2. **Configuración.** Despliegue un perfil de configuración para el dominio de preferencias `com.contextindex.agent`. El repositorio
   incluye un ejemplo:
   [`contrib/mdm/com.contextindex.agent.mobileconfig`](https://github.com/context-index/ContextIndex/blob/main/contrib/mdm/com.contextindex.agent.mobileconfig)
   (establezca la dirección de su servidor y nuevos valores de `PayloadUUID` con `uuidgen`). En Jamf Pro puede, en su lugar, subir solo
   los ajustes en **Application & Custom Settings**, y en Intune, como **Preference file** para el dominio `com.contextindex.agent`. Las
   claves son las de la tabla anterior. Los ajustes de un perfil se imponen: prevalecen sobre cualquier otra fuente, como una
   configuración del equipo bloqueada.
3. **Registro.** Cada usuario conecta el ordenador una vez con `contextindex-agent enroll` y un código del panel
   (<span class="ci-ui" data-key="NavClientAgent">Agente cliente</span>); la dirección del servidor procede del perfil. Un código de
   registro pertenece a un solo usuario y funciona una sola vez, así que nunca lo ponga en un perfil ni en un archivo de configuración
   compartido.

**Permisos de privacidad.** macOS protege las carpetas de Escritorio, Documentos y Descargas: el agente puede necesitar el permiso del
usuario y, como tiene una firma ad hoc, un perfil de privacidad (PPPC) no puede autorizarlo de antemano, y macOS puede volver a
preguntar tras una actualización. Recomiende mantener las carpetas sincronizadas en otro lugar, por ejemplo en `~/src` o `~/Projects`.

## Desplegar con una herramienta de gestión de flotas (Linux) {#fleet}

Instale el paquete desde su propio repositorio o recurso compartido de archivos, escriba la configuración del equipo y deje el registro
en manos de cada usuario. Un ejemplo de Ansible:

```yaml
- name: Agente cliente de ContextIndex
  hosts: workstations
  become: true
  tasks:
    - name: Paquete (Debian y Ubuntu; para el RPM, use ansible.builtin.dnf)
      ansible.builtin.apt:
        deb: "https://files.example.org/contextindex/contextindex-agent-{{ version }}-linux-x64.deb"
    - name: Configuración del equipo para todos los usuarios
      ansible.builtin.copy:
        dest: /etc/contextindex-agent/agent.json
        mode: "0644"
        content: |
          { "server": "https://contextindex.example.org", "locked": true }
```

Puppet, Salt o Chef hacen lo mismo: el recurso del paquete y, después, el archivo `/etc/contextindex-agent/agent.json`. Las imágenes
creadas sin systemd en ejecución también reciben la unidad activada; se inicia en el primer inicio de sesión.

## Solución de problemas {#troubleshooting}

| Síntoma | Qué hacer |
|---|---|
| macOS: *No se ha abierto «contextindex-agent-….pkg»* | Abra el paquete con clic derecho > **Abrir** o quite la marca de cuarentena con `xattr` (consulte [macOS](#macos)). |
| macOS: no se tuvo en cuenta el archivo de configuración | Debe llamarse exactamente `contextindex-agent.json` y estar junto al paquete. El registro del instalador indica el motivo: `grep contextindex-agent /var/log/install.log`. |
| El agente no se ejecuta en segundo plano | macOS: `launchctl print gui/$(id -u)/local.contextindex.agent`. Linux: `systemctl --user status contextindex-agent.service` y `systemctl --global is-enabled contextindex-agent.service`. |
| Un ajuste no tiene efecto | `contextindex-agent configure` muestra cada valor con su procedencia: una configuración del equipo bloqueada o un perfil de MDM prevalece sobre los ajustes propios del usuario. |
| El dispositivo sigue apareciendo tras la desinstalación | Quitar el paquete conserva el registro en el servidor. Revoque el dispositivo en el panel o ejecute `contextindex-agent logout` antes de desinstalar. |

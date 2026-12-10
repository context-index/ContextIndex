---
title: "Instalar en Linux"
description: "Instale ContextIndex desde el archivo de versión en Linux x64 o ARM64: paquetes, descarga y verificación, un servicio de systemd con su propio usuario, un proxy inverso, controladores de GPU y el directorio de datos."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Esta página explica cómo instalar el archivo de versión en **Linux x64 o ARM64**: primero para uso personal y después como **servicio de systemd** en un servidor.
Los comandos utilizan los nombres de los paquetes de Debian y Ubuntu; otras distribuciones ofrecen los mismos paquetes con nombres similares.

## Requisitos {#requirements}

| Paquete | Necesario para | Instalación |
|---|---|---|
| ICU | .NET (siempre) | Presente en casi todas las distribuciones (`libicu*`) |
| `libgomp1` | El chat de IA local (el entorno de ejecución OpenMP de llama.cpp) | `sudo apt install libgomp1` |
| `git` | Indexación con reconocimiento de Git (opcional, recomendada) | `sudo apt install git` |
| `libvulkan1` y un controlador de GPU | Aceleración por GPU del chat de IA local, **solo en x64** (opcional) | `sudo apt install libvulkan1 mesa-vulkan-drivers` (AMD, Intel) o el controlador de NVIDIA |

Los archivos se compilan para distribuciones basadas en glibc. Los archivos de versión no son compatibles con Alpine ni con otras
distribuciones basadas en musl (utilice la [imagen de Docker](./docker) en ellas). En ARM64, el chat de IA local se ejecuta solo en la CPU.

```bash
sudo apt update
sudo apt install libgomp1 git
```

## Paquete de instalación (recomendado para un servicio) {#installer-package}

Los paquetes **deb** (Debian, Ubuntu) y **rpm** (Fedora, RHEL y distribuciones compatibles) instalan ContextIndex como servicio de systemd en un solo paso.
Son la opción adecuada para un equipo que ofrece ContextIndex de forma permanente. Los pasos 1 a 3 siguientes describen el archivo comprimido.

| Paquete | Distribuciones | Arquitecturas |
|---|---|---|
| `contextindex-0.9.0-beta.3-linux-x64.deb`, `contextindex-0.9.0-beta.3-linux-arm64.deb` | Debian 12 y Ubuntu (probadas), y compatibles | x86-64, ARM64 |
| `contextindex-0.9.0-beta.3-linux-x64.rpm`, `contextindex-0.9.0-beta.3-linux-arm64.rpm` | Fedora y AlmaLinux 9 (probadas), RHEL 9 y compatibles | x86-64, ARM64 |

Los paquetes necesitan systemd y declaran sus bibliotecas como dependencias (el gestor de paquetes las instala); las bibliotecas de la GPU solo son
recomendadas. **Limitación:** en `linux-arm64`, el chat de IA local necesita glibc 2.38 (las bibliotecas de llama.cpp); con una glibc más antigua, como la de
Debian 12 o RHEL 9 y sus derivadas, solo fallan los modelos de chat locales y todo lo demás funciona.

1. Descargue el paquete de su distribución y arquitectura y `SHA256SUMS.txt` de la página de GitHub Releases del proyecto y compruebe
   el archivo ([Verificar una descarga](./verify-download)):

   ```bash
   sha256sum -c SHA256SUMS.txt --ignore-missing
   ```

2. Instálelo con el gestor de paquetes. Debian y Ubuntu:

   ```bash
   sudo apt install ./contextindex-0.9.0-beta.3-linux-x64.deb      # linux-arm64.deb on ARM64
   ```

   Fedora, RHEL y distribuciones compatibles:

   ```bash
   sudo dnf install ./contextindex-0.9.0-beta.3-linux-x64.rpm      # linux-arm64.rpm on ARM64
   ```

3. Compruebe el servicio y lea en el diario el token de configuración de un solo uso de una instalación nueva:

   ```bash
   contextindex service status
   sudo journalctl -u contextindex -f
   ```

4. Abra **http://127.0.0.1:5184** y complete la [configuración inicial](../getting-started/first-run-setup).

| Qué | Dónde |
|---|---|
| El programa | `/opt/contextindex` (el contenido del archivo comprimido) |
| La CLI | `/usr/bin/contextindex` |
| El servicio | `contextindex.service`, ejecutado por el usuario de sistema `contextindex`, creado e iniciado por `contextindex service install`; se inicia con el arranque |
| El directorio de datos | `/var/lib/contextindex` (modo `0700`), no `~/.local/share/contextindex` |
| El registro y el token de configuración | `journalctl -u contextindex` |

Sin systemd en ejecución (por ejemplo, al construir una imagen de contenedor), el paquete solo instala los archivos e indica cómo iniciar el
host web o ejecutar más tarde `sudo contextindex service install`. La unidad, su refuerzo de seguridad y el acceso a la GPU son los mismos que en
[Instalar como servidor](#3-install-as-a-server-systemd-system-service) y en
[Ejecutar como servicio](../administration/running-as-a-service.md#linux-systemd).

**Actualización:** instale el paquete de la nueva versión con el mismo comando; los archivos se sustituyen y el servicio se reinicia (un servicio
que haya detenido o desactivado sigue así en Debian y Ubuntu). [Actualización](./upgrading#installer-packages) detalla los pasos.

**Desinstalación:**

```bash
sudo apt remove contextindex      # Debian, Ubuntu
sudo dnf remove contextindex      # Fedora, RHEL and compatible
```

Esto detiene y elimina el servicio y el programa. El usuario de sistema `contextindex` y el directorio de datos `/var/lib/contextindex` se
conservan siempre, también con `apt purge`: bórrelos usted mismo si ya no los necesita ([Desinstalación](./uninstall)).

## 1. Descargar y verificar {#1-download-and-verify}

Descargue `contextindex-<version>-linux-x64.tar.gz` (o `linux-arm64`) y `SHA256SUMS.txt` desde la página de versiones del proyecto en GitHub y, a continuación:

```bash
sha256sum -c SHA256SUMS.txt --ignore-missing
# contextindex-<version>-linux-x64.tar.gz: OK
gh attestation verify contextindex-<version>-linux-x64.tar.gz --repo context-index/ContextIndex   # optional: build provenance
```

Recomendado: compruebe la firma de `SHA256SUMS.txt` con cosign ([Verificar una descarga](./verify-download#signature)).

## 2. Instalar para uso personal {#2-install-for-your-own-use}

```bash
mkdir -p ~/.local/opt
tar -xzf contextindex-<version>-linux-x64.tar.gz -C ~/.local/opt
~/.local/opt/contextindex-<version>-linux-x64/web/ContextIndex.Web
```

El registro muestra el directorio de datos y la dirección:

```text
info: ContextIndex.Startup[0]
      ContextIndex data directory: /home/<you>/.local/share/contextindex; database: Sqlite (default); deployment mode: Local
info: Microsoft.Hosting.Lifetime[14]
      Now listening on: http://127.0.0.1:5184
```

Abra **http://127.0.0.1:5184** y complete la [configuración inicial](../getting-started/first-run-setup). <kbd>Ctrl</kbd>+<kbd>C</kbd>
detiene ContextIndex.

Añada la CLI a su `PATH` para los agentes de programación y el terminal:

```bash
ln -sf ~/.local/opt/contextindex-<version>-linux-x64/cli/contextindex ~/.local/bin/contextindex
contextindex info
```

Si `~/.local/bin` no está en el `PATH`, para crear un enlace para todas las cuentas o si aparece *command not found*, consulte
[Instalar la CLI](../cli/install.md#linux).

### Iniciar al iniciar sesión (servicio de usuario de systemd) {#start-at-sign-in-systemd-user-service}

```ini title="~/.config/systemd/user/contextindex.service"
[Unit]
Description=ContextIndex (personal)

[Service]
ExecStart=%h/.local/opt/contextindex-<version>-linux-x64/web/ContextIndex.Web
WorkingDirectory=%h/.local/opt/contextindex-<version>-linux-x64/web
Restart=on-failure
TimeoutStopSec=30

[Install]
WantedBy=default.target
```

```bash
systemctl --user daemon-reload
systemctl --user enable --now contextindex
journalctl --user -u contextindex -f        # the log
```

El servicio de usuario se ejecuta con su cuenta y su directorio de datos (`~/.local/share/contextindex`) y se detiene cuando cierra sesión, salvo que
se haya habilitado su ejecución tras el cierre de sesión (`loginctl enable-linger $USER`).

## 3. Instalar como servidor (servicio de sistema de systemd) {#3-install-as-a-server-systemd-system-service}

El host web se integra con systemd (`Type=notify`: notifica cuándo está listo y cuándo se apaga, y escribe en el registro de systemd con prioridades).
[`contextindex service install`](../cli/service.md) configura el servicio a partir de la unidad de ejemplo con seguridad reforzada del archivo
(`contrib/systemd/contextindex.service`). Esta estructura mantiene separados el programa, los datos y la configuración:

| Ruta | Contenido |
|---|---|
| `/opt/contextindex/contextindex-<version>-linux-x64/` | El programa, con una carpeta por versión |
| `/opt/contextindex/current` | Un enlace simbólico a la versión en uso |
| `/var/lib/contextindex/` | El directorio de datos, propiedad del usuario del servicio (modo `0700`) |
| `/etc/systemd/system/contextindex.service` | La unidad |
| `/etc/contextindex/contextindex.env` | Opcional: configuración con secretos (variables de entorno), legible solo por root |

```bash
# the program
sudo mkdir -p /opt/contextindex
sudo tar -xzf contextindex-<version>-linux-x64.tar.gz -C /opt/contextindex
sudo ln -sfn /opt/contextindex/contextindex-<version>-linux-x64 /opt/contextindex/current

# the service: user, GPU group, data directory, unit, enable and start
sudo /opt/contextindex/current/cli/contextindex service install --web /opt/contextindex/current/web/ContextIndex.Web
contextindex service status
sudo journalctl -u contextindex -f
```

`service install` crea el usuario del sistema `contextindex` (sin shell de inicio de sesión), lo añade al grupo `render` para acceder a la GPU, crea
`/var/lib/contextindex`, escribe la unidad con estas rutas y ejecuta `systemctl enable --now`. Sin `sudo`, escribe la unidad en la
carpeta actual y muestra los comandos que debe ejecutar. La unidad establece explícitamente el directorio de datos
(`Environment=ContextIndex__DataDirectory=/var/lib/contextindex`), reinicia el host tras un fallo y refuerza su seguridad
(`ProtectSystem=strict`, `ProtectHome=read-only`, sin capacidades, …) sin ocultar la GPU. Encontrará toda la información sobre la unidad, el refuerzo de su seguridad,
el acceso a la GPU y las actualizaciones en [Ejecución como servicio](../administration/running-as-a-service.md#linux-systemd).

:::warning[El servicio tiene su propio directorio de datos]

El servicio utiliza `/var/lib/contextindex`, en lugar del directorio `~/.local/share/contextindex` de su cuenta: su primer inicio corresponde a una **nueva
instalación** con su propia configuración inicial. Para utilizar como servicio una instalación que ya haya creado, consulte
[Instalación existente](../administration/running-as-a-service.md#existing-installation).

:::

Añada los ajustes adicionales a la unidad mediante líneas `Environment=` (`sudo systemctl edit contextindex`), y los secretos a un archivo de entorno
que solo root pueda leer:

```bash
sudo install -d -m 0700 /etc/contextindex
sudo install -m 0600 /dev/null /etc/contextindex/contextindex.env
sudoedit /etc/contextindex/contextindex.env      # NAME=value lines, for example the PostgreSQL connection string
sudo systemctl edit contextindex                 # add: [Service] EnvironmentFile=/etc/contextindex/contextindex.env
sudo systemctl restart contextindex
```

El servicio escucha en `127.0.0.1:5184`; desde otro equipo, utilice un túnel SSH (`ssh -L 5184:127.0.0.1:5184 server`) y
`http://127.0.0.1:5184` en su navegador. El token de configuración para la configuración inicial se encuentra en el registro de systemd
(`sudo journalctl -u contextindex | grep 'setup token'`); para generar uno nuevo:
`sudo -u contextindex /opt/contextindex/current/cli/contextindex setup-token --new --data /var/lib/contextindex`. Como alternativa,
cree el administrador sin navegador:

```bash
sudo -u contextindex env CONTEXTINDEX_ADMIN_PASSWORD='<password>' \
  /opt/contextindex/current/cli/contextindex --data /var/lib/contextindex setup-admin admin
```

:::warning[Ejecute la CLI como usuario del servicio]

La CLI debe utilizar el mismo directorio de datos, la misma base de datos y el mismo anillo de claves que el servicio. Lee **solo las variables
de entorno** (y `--data`), no lee `appsettings.json` ni la unidad. Ejecútela como usuario del servicio con el directorio de datos del servicio (y
las variables de `contextindex.env`, si utiliza ese archivo), por ejemplo:
`sudo -u contextindex /opt/contextindex/current/cli/contextindex --data /var/lib/contextindex info`.

:::

### Proteger el anillo de claves {#protect-the-key-ring}

En Linux, el anillo de claves de `<data>/keys` (que cifra las contraseñas guardadas de las bases de datos, la conexión PostgreSQL de `database.json`, las claves
de OAuth y las cookies de inicio de sesión) se almacena **sin cifrar**, salvo que proporcione un certificado a ContextIndex. ContextIndex establece los permisos
del directorio de datos y de `keys/` en `0700`. En un servidor, añada un certificado PFX:

```bash
ContextIndex__DataProtection__CertificatePath=/etc/contextindex/dataprotection.pfx
ContextIndex__DataProtection__CertificatePassword=<password>
```

Guarde el certificado junto con sus copias de seguridad: sin él, no se podrá leer un anillo de claves restaurado.

### Un servidor para un equipo: modo central detrás de un proxy inverso {#a-team-server-central-mode-behind-a-reverse-proxy}

Para un equipo, ContextIndex se ejecuta en **modo central** detrás de un proxy inverso que termina la conexión HTTPS. Añada lo siguiente a `contextindex.env` (o como
líneas `Environment=` de la unidad):

```bash
ContextIndex__DeploymentMode=Central
ContextIndex__PublicBaseUrl=https://contextindex.example.org
ContextIndex__AllowedSourceRoots__0=/srv/sources
ContextIndex__TrustedProxies__0=127.0.0.1
ContextIndex__AllowInsecureHttp=true          # only because the proxy talks plain HTTP to ContextIndex on the same machine
AllowedHosts=contextindex.example.org
ASPNETCORE_URLS=http://127.0.0.1:5184
```

- El **modo central** solo indexa carpetas situadas bajo `AllowedSourceRoots` y rechaza todas las rutas locales hasta que se configuren las rutas raíz. Coloque
  los repositorios allí, con permisos de lectura para el usuario `contextindex`.
- El **proxy** debe permitir el paso de conexiones WebSocket (la interfaz web mantiene una conexión activa). Ejemplo con nginx:

```nginx
server {
    listen 443 ssl;
    server_name contextindex.example.org;
    # ssl_certificate ... ; ssl_certificate_key ... ;

    location / {
        proxy_pass http://127.0.0.1:5184;
        proxy_http_version 1.1;
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto $scheme;
        proxy_set_header Upgrade $http_upgrade;
        proxy_set_header Connection "upgrade";
        proxy_read_timeout 300s;
    }
}
```

Después, seleccione PostgreSQL ([PostgreSQL con pgvector](./postgresql)), configure el inicio de sesión único y los permisos de los proyectos. Encontrará los detalles del
modo central en [Modos de implementación](../administration/deployment-modes) y [Refuerzo de la seguridad](../administration/security-hardening).

## Repositorios Git de otros usuarios {#git-repositories-of-other-users}

Git se niega a trabajar en un repositorio que pertenece a otro usuario del sistema operativo (*dubious ownership*). Cuando el usuario del servicio indexa
repositorios de los que no es propietario, la indexación con reconocimiento de Git no funciona en ellos: en ese caso, una carpeta del árbol de trabajo se lee como archivos normales (sin rama,
sin commit ni indicadores de cambios sin confirmar), y una carpeta con el modo Git <span class="ci-ui" data-key="GitModeRef">Rama / etiqueta / commit</span> produce un fallo. Haga
que el usuario del servicio sea el propietario de los repositorios (o que los clone) o, **solo para repositorios de confianza**, establezca
`CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES=true` para el servicio (esto desactiva la comprobación de propiedad de Git para ContextIndex).

## Aceleración por GPU {#gpu-acceleration}

NVIDIA Container Toolkit usa `compute,utility` de forma predeterminada. Así, `nvidia-smi` puede detectar la GPU aunque falten el controlador Vulkan de NVIDIA y su manifiesto (ICD). El chat local y los embeddings con WebGPU necesitan ese controlador. Al crear el contenedor, añade `--gpus all -e NVIDIA_DRIVER_CAPABILITIES=compute,utility,graphics` a `docker run`. En Kaggle o en un clúster de Kubernetes que fije estas capacidades, usa el paquete de aceleración NVIDIA (CUDA) cuando esté disponible.

En **Linux x64**, el chat de IA local puede utilizar GPU de NVIDIA, AMD e Intel a través de Vulkan:

```bash
sudo apt install libvulkan1 mesa-vulkan-drivers vulkan-tools   # AMD and Intel (Mesa)
# NVIDIA: install the proprietary driver of your distribution (it includes its Vulkan driver), plus libvulkan1
vulkaninfo --summary                                            # lists the devices Vulkan sees
```

Se necesita una GPU compatible con Vulkan 1.2 o posterior; no se utilizan renderizadores por software como llvmpipe. Un servicio de sistema necesita acceso a los nodos
de dispositivo de la GPU: el usuario del servicio debe pertenecer al grupo propietario de estos nodos, normalmente `render` (en sistemas antiguos: `video`); `service install` lo añade.
La unidad no utiliza los ajustes que ocultarían la GPU (`PrivateDevices=`, `ProtectClock=`, `DevicePolicy=`); consulte
[Acceso a la GPU](../administration/running-as-a-service.md#gpu-access). En ARM64, el
chat se ejecuta en la CPU. Consulte [No se utiliza la GPU](../troubleshooting/gpu-not-used).

## Archivos y carpetas {#files-and-folders}

| Ruta | Contenido |
|---|---|
| Donde haya extraído el archivo | El programa |
| `~/.local/share/contextindex` (o `$XDG_DATA_HOME/contextindex`, o `ContextIndex__DataDirectory`) | El [directorio de datos](../administration/data-directory) |
| El registro de systemd (`journalctl`) o su terminal | El registro: ContextIndex solo lo escribe en la consola |

## Solución de problemas {#troubleshooting}

| Síntoma | Causa | Solución |
|---|---|---|
| `Couldn't find a valid ICU package installed on the system.` | Falta ICU. | Instale el paquete ICU de su distribución (`libicu*`). |
| El chat de IA no puede cargar un modelo: *the native llama.cpp runtime could not be loaded on this platform* | Falta `libgomp1`. | `sudo apt install libgomp1`, reinicie ContextIndex. |
| *address already in use* | El puerto 5184 está ocupado. | Detenga el otro proceso o establezca `ASPNETCORE_URLS=http://127.0.0.1:<port>`. |
| El usuario del servicio no puede leer una carpeta de origen | Permisos de archivos. | Conceda al usuario `contextindex` acceso de lectura (y de ejecución en las carpetas), o añádalo al grupo propietario. |
| El modo Supervisión no reacciona a los cambios en repositorios grandes | Se han alcanzado los límites de inotify del kernel. La página del proyecto muestra una advertencia, los administradores reciben la notificación `indexing.watch_failed` y el mensaje menciona `fs.inotify.max_user_watches` y `fs.inotify.max_user_instances`. | Aumente ambos límites (`sysctl`, consulte [El modo Supervisión se ha detenido](../troubleshooting/indexing-problems#watch-failed)), o utilice el modo *Intervalo*. |
| El servicio se inicia con una instalación vacía | Utiliza su propio directorio de datos, `/var/lib/contextindex`, en lugar del de su cuenta. | Consulte [Instalación existente](../administration/running-as-a-service.md#existing-installation). |
| Todos deben volver a iniciar sesión después de una restauración o un traslado | Falta el anillo de claves o se ha sustituido. | Restaure `keys/` junto con las bases de datos (y el certificado, si utiliza uno). |

Más información: [Solución de problemas](../troubleshooting/).

## Páginas relacionadas {#related-pages}

- [Docker y Docker Compose](./docker)
- [Actualización](./upgrading), [Copia de seguridad y restauración](./backup-and-restore), [Desinstalar](./uninstall)
- [Modos de implementación](../administration/deployment-modes)

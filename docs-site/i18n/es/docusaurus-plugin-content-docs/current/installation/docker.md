---
title: "Docker y Docker Compose"
description: "Ejecute ContextIndex en un contenedor: la imagen, los archivos de Compose para SQLite y PostgreSQL con pgvector, todas las variables de .env, el rol dedicado de PostgreSQL, puertos, volúmenes, orígenes, modelos, copias de seguridad y problemas."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

## Toda la pila con un archivo de inicio {#the-full-stack}

Un archivo de inicio ejecuta todo, sin archivos que editar:

| Parte | Lo que obtienes |
|---|---|
| ContextIndex | La imagen publicada de la versión, reforzada (sistema de archivos raíz de solo lectura, sin capabilities), solo en **http://127.0.0.1:5184**. |
| PostgreSQL con pgvector | Un contenedor propio, con contraseñas aleatorias en `.env`; cada proyecto nuevo recibe su propia base de datos. |
| Tus carpetas | En el primer inicio, un diálogo de carpetas (Windows) o una pregunta (Linux, macOS): *¿Qué carpeta contiene tus proyectos?* La carpeta se monta en modo de **solo lectura**; ejecuta de nuevo el archivo de inicio para añadir otra. |
| GPU | Con una tarjeta NVIDIA que funcione en Docker, la imagen `<version>-gpu-nvidia` con los mismos datos; si no, la CPU. |

Ejecuta `start-contextindex.ps1` (Windows) o `start-contextindex.sh` (Linux, macOS) desde `contextindex-<version>-docker.zip` de la
versión: consulta [La forma más sencilla](#start-file).

La imagen del contenedor ejecuta el host web (interfaz, API, MCP remoto, indexación en segundo plano) e incluye la CLI. El repositorio contiene cinco
archivos de Compose:

| Archivo | Uso |
|---|---|
| `compose.release.yaml` | Una imagen **publicada** con una versión explícita, SQLite y medidas de seguridad reforzadas (sistema de archivos raíz de solo lectura, sin capacidades). Para uso diario. |
| `compose.release.postgres.yaml` | Archivo complementario para `compose.release.yaml`: PostgreSQL con pgvector y un rol dedicado para la aplicación. |
| `compose.release.gpu.yaml` | Capa para `compose.release.yaml`: la imagen de GPU NVIDIA `<version>-gpu-nvidia` con los **mismos** volúmenes de datos y modelos. El archivo de inicio la añade por sí solo. |
| `compose.yaml` | La imagen **compilada a partir del código fuente** (`docker/Dockerfile`), SQLite. Para desarrollo y pruebas. |
| `compose.postgres.yaml` | Archivo complementario para `compose.yaml`: PostgreSQL con pgvector. |

Los archivos complementarios de PostgreSQL montan el script de inicialización `docker/postgres/initdb/10-contextindex.sh` del repositorio: mantenga la carpeta `docker/`
junto a los archivos de Compose.
El archivo `contextindex-<version>-docker.zip` de la versión contiene estos archivos en el lugar correcto, junto con los
[archivos de inicio](#start-file); también sirve un clon del repositorio en la etiqueta de la versión.

## La forma más sencilla: un archivo de inicio (PostgreSQL) {#start-file}

Necesita Docker: Docker Desktop en Windows y macOS, o Docker Engine con el complemento Compose 2.17 o posterior en Linux.
Descargue `contextindex-<version>-docker.zip` de la versión, descomprímalo y ejecute el archivo de inicio en la carpeta extraída.

Windows (PowerShell):

```powershell
powershell -ExecutionPolicy Bypass -File .\start-contextindex.ps1
```

Linux y macOS:

```bash
sh start-contextindex.sh
```

El archivo de inicio:

1. escribe `.env` con la versión de la descarga y contraseñas aleatorias de la base de datos, legible solo por su usuario; nunca las muestra;
2. pregunta qué carpeta contiene tus proyectos: en Windows se abre un diálogo de carpetas (*¿Qué carpeta contiene tus proyectos?*;
   Cancelar lo omite), en Linux y macOS escribes la ruta (vacía lo omite). Monta la carpeta en modo de **solo lectura** en `/sources/<nombre>`.
   Rechaza una unidad entera, las carpetas del sistema operativo y una carpeta que contenga la carpeta de inicio (con `.env`), y pregunta
   antes de compartir toda tu carpeta de usuario;
3. usa la GPU cuando una tarjeta NVIDIA funciona en Docker (lo decide un breve contenedor de prueba): la imagen `<version>-gpu-nvidia` con
   `compose.release.gpu.yaml` y los mismos volúmenes de datos; si no, o si ese inicio falla, la CPU. `CONTEXTINDEX_GPU=off` se queda en la
   CPU;
4. descarga las imágenes e inicia ContextIndex con PostgreSQL (`compose.release.yaml` con `compose.release.postgres.yaml`);
5. espera a que ContextIndex responda, abre **http://127.0.0.1:5184** y muestra los comandos para el
   [token de configuración](../getting-started/first-run-setup#the-setup-token) y para detenerlo.

Puede ejecutarlo de nuevo en cualquier momento: conserva `.env` y sus datos. Las contraseñas de `.env` abren su base de datos:
sin ese archivo, el archivo de inicio se detiene en lugar de crear otras nuevas. Si el puerto 5184 está ocupado, defina
`CONTEXTINDEX_PORT` en `.env` y vuelva a ejecutarlo. Para actualizar, copie `.env` en la carpeta de la nueva descarga y siga
[Actualización](./upgrading#docker).

PostgreSQL contiene la base de datos de administración de ContextIndex y, en una instalación hecha con el archivo de inicio,
las bases de datos de sus proyectos: cada proyecto nuevo recibe su propia base de datos sin ningún paso adicional. En el primer
inicio, el servidor incluido se guarda en **Administración → Conexiones de base de datos** (el rol `contextindex` crea las bases de
datos; `contextindex_runtime`, que no puede crear ninguna, las lee y escribe) y pasa a ser el predeterminado para los proyectos
nuevos. Cámbielo allí cuando quiera: un inicio posterior no sobrescribe su elección y los proyectos existentes se quedan donde
están. Una carpeta cuyo `.env` haya escrito usted no cambia; consulte
[Bases de datos de proyecto en PostgreSQL](#project-databases-on-postgresql).

**Tus carpetas.** Cada inicio posterior pregunta si quieres añadir otra carpeta (Intro: no); con una carpeta nueva se vuelve a crear el
contenedor de ContextIndex y los volúmenes de datos se conservan. Sin consola (una tarea programada, `-NonInteractive`) no pregunta nada;
`CONTEXTINDEX_ADD_FOLDER=<ruta>` añade una carpeta desde un script. Las carpetas figuran en `host-folders.txt`, una por línea (borra una
línea y vuelve a ejecutar el archivo de inicio para quitar una); a partir de él, el archivo de inicio escribe `compose.host-folders.yaml`.

En ContextIndex, <span class="ci-ui" data-key="FolderBrowse">Examinar</span> junto a cada campo de carpeta (al añadir un proyecto, en las fuentes de un proyecto) abre <span class="ci-ui" data-key="FolderBrowseTitle">Elegir una carpeta</span>: las carpetas
que compartiste, con sus rutas en tu equipo (`C:\Users\me\source\shop`), solo nombres de carpetas. Una ruta de tu equipo que pegues se
traduce a su ruta en el contenedor (`/sources/source/shop`). Para una carpeta que no compartiste aparece <span class="ci-msg" data-key="SourcePathHostFolderNotShared">D:\docs es una carpeta de tu equipo que ContextIndex en Docker no puede ver. Ejecuta de nuevo el archivo de inicio (start-contextindex) y añade esta carpeta o una superior, o móntala en tu archivo de Compose; después vuelve a elegirla.</span> Las carpetas de Windows
montadas en Docker no notifican cambios de archivos, por lo que los proyectos en modo *Supervisión* las comprueban cada minuto.

:::warning
`contextindex backup` no incluye los proyectos almacenados en PostgreSQL: haz su copia de seguridad con `pg_dump` ([Copia de seguridad y restauración](./backup-and-restore#docker)).
:::

:::info[Menos procesadores o ninguna tarjeta gráfica en Docker en Windows]

ContextIndex en Docker ve los procesadores, la memoria y la tarjeta gráfica de la máquina virtual Linux de Docker, no los del PC. Si
muestra menos procesadores de los que tiene el PC, o ninguna tarjeta gráfica, lo más probable es que el límite sea de Docker:
- **Procesadores y memoria** (Docker Desktop con WSL 2, la opción predeterminada): configúralos en `%UserProfile%\.wslconfig`, sección
  `[wsl2]`, claves `processors=` y `memory=`; después ejecuta `wsl --shutdown` y vuelve a iniciar Docker Desktop. Sin ese archivo, WSL 2
  recibe todos los procesadores lógicos y la mitad de la memoria. Con el backend Hyper-V: Docker Desktop, **Settings → Resources → Advanced**.
- **Tarjeta gráfica:** el archivo de inicio usa por sí solo una tarjeta NVIDIA cuando funciona en Docker (un controlador NVIDIA actual,
  Docker Desktop con WSL 2). Docker Desktop solo pasa tarjetas NVIDIA a los contenedores; con una tarjeta gráfica AMD o Intel, el
  contenedor se queda en la CPU.
- **O ejecuta ContextIndex directamente en Windows**, donde ve todos los procesadores y la tarjeta gráfica: el archivo iniciado al iniciar
  sesión ([tarea programada](./windows#5-start-automatically-at-sign-in)) conserva la GPU para el chat de IA; el MSI instala un servicio de
  Windows, que a menudo ejecuta el chat de IA en la CPU ([Ejecutar como servicio de Windows](./windows#run-as-a-windows-service)).

:::

## Inicio rápido {#quick-start}

Para probar ContextIndex basta con un solo `docker run`. Descargue la imagen de la versión actual (`linux/amd64` y `linux/arm64`):

```bash
docker pull ghcr.io/context-index/contextindex:0.9.0-beta.4
```

Iníciela con un volumen con nombre para los datos y una de sus carpetas, en modo de solo lectura, bajo `/sources`:

```bash
docker run -d --name contextindex --restart unless-stopped \
  -p 127.0.0.1:5184:8080 \
  -v contextindex-data:/data \
  -v /home/me/src/shop:/sources/shop:ro \
  ghcr.io/context-index/contextindex:0.9.0-beta.4
```

En PowerShell, termine las líneas con un acento grave (`` ` ``) en lugar de `\` e indique la carpeta del host como `C:\src\shop`.

Lea en el registro el token de configuración de un solo uso, abra **http://127.0.0.1:5184** e introdúzcalo en la configuración inicial:

```bash
docker logs contextindex     # ContextIndex has no users yet. First-run setup token: XXXXX-XXXXX-XXXXX-XXXXX (valid until …)
```

El token tiene una validez de 30 minutos; `docker exec contextindex contextindex setup-token --new` emite uno nuevo (consulte [El token de configuración](../getting-started/first-run-setup#the-setup-token)). En ContextIndex, registre la carpeta por su ruta en el contenedor (`/sources/shop`). `docker ps` muestra el contenedor como `healthy` en cuanto responde.

Para el uso diario, utilice [`compose.release.yaml`](#sqlite-composereleaseyaml): fija la versión en `.env`, guarda los modelos en un volumen propio y refuerza la seguridad del contenedor (sistema de archivos raíz de solo lectura, sin capacidades). Compose crea sus propios volúmenes, por lo que empieza con una instalación nueva; elimine primero el contenedor del inicio rápido (`docker rm -f contextindex`), ya que ambos usan el puerto 5184.

## La imagen {#the-image}

| Propiedad | Valor |
|---|---|
| Nombre | `ghcr.io/context-index/contextindex`, etiquetas `X.Y.Z` (y `X.Y` y `latest` para la versión estable más reciente; los archivos de Compose nunca utilizan `latest`), `X.Y.Z-beta.N` para una versión preliminar, por ejemplo `0.9.0-beta.4` |
| Plataformas | `linux/amd64`, `linux/arm64` |
| GPU NVIDIA | `X.Y.Z-gpu-nvidia` (`linux/amd64`): la misma imagen para tarjetas NVIDIA, firmada y atestada como las demás; el [archivo de inicio](#start-file) la elige por sí solo |
| Base | `mcr.microsoft.com/dotnet/aspnet:11.0` (Ubuntu 26.04), fijada mediante digest |
| Usuario | el usuario sin privilegios de root `app` (UID 1654) |
| Puerto | `8080` en el contenedor (`ASPNETCORE_URLS=http://+:8080`) |
| Datos | el volumen `/data` (`ContextIndex__DataDirectory=/data`) |
| Modo | `ContextIndex__DeploymentMode=Local` |
| Paquetes | `git`, `curl` (comprobación de estado), `libgomp1` (chat de IA local), `libvulkan1` y `mesa-vulkan-drivers` (Vulkan para GPU) |
| Comprobación de estado | `curl -fsS http://localhost:8080/api/v1/health` cada 30 s (los archivos de Compose comprueban `/health`) |
| CLI | `contextindex` (`/usr/local/bin/contextindex`), con el mismo directorio de datos |

Por defecto, los embeddings y el chat local usan la CPU del contenedor. Para una GPU física AMD o Intel, selecciona el perfil `gpu-vulkan`. Para NVIDIA, usa `gpu-nvidia` con NVIDIA Container Toolkit y un controlador ICD de Vulkan.

NVIDIA Container Toolkit usa `compute,utility` de forma predeterminada. Así, `nvidia-smi` puede detectar la GPU aunque falten el controlador Vulkan de NVIDIA y su manifiesto (ICD). El chat local y los embeddings con WebGPU necesitan ese controlador. Al crear el contenedor, añade `--gpus all -e NVIDIA_DRIVER_CAPABILITIES=compute,utility,graphics` a `docker run`. En Kaggle o en un clúster de Kubernetes que fije estas capacidades, usa el paquete de aceleración NVIDIA (CUDA) cuando esté disponible.

Con el [archivo de inicio](#start-file) no necesitas nada de esto: detecta una tarjeta NVIDIA que funcione en Docker y añade
`compose.release.gpu.yaml` (imagen `<version>-gpu-nvidia`, todas las GPU, el controlador Vulkan). Conserva los volúmenes de datos y modelos
de `compose.release.yaml`, así que cambiar entre la CPU y la GPU lo conserva todo (`compose.gpu.yaml` compila desde el código fuente y tiene
volúmenes propios).

Verifique una imagen publicada antes de utilizarla (opcional):

```bash
gh attestation verify oci://ghcr.io/context-index/contextindex:<version> --repo context-index/ContextIndex
cosign verify ghcr.io/context-index/contextindex@sha256:<digest> \
  --certificate-identity-regexp '^https://github.com/context-index/ContextIndex/' \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
```

## SQLite: `compose.release.yaml` {#sqlite-composereleaseyaml}

### 1. El archivo `.env` {#1-the-env-file}

Cree `.env` junto a los archivos de Compose. Nunca lo incluya en un commit.

```bash title=".env"
CONTEXTINDEX_IMAGE=ghcr.io/context-index/contextindex
CONTEXTINDEX_VERSION=<version>
# CONTEXTINDEX_PORT=5184
```

### 2. Monte sus orígenes {#2-mount-your-sources}

Edite los `volumes` del servicio `contextindex` y monte cada carpeta que desee indexar en modo de **solo lectura** bajo `/sources`:

```yaml
    volumes:
      - contextindex-data:/data
      - contextindex-models:/data/models
      - /home/me/src/shop:/sources/shop:ro
      - /home/me/docs:/sources/docs:ro
```

A continuación, registre en ContextIndex las **rutas del contenedor** (`/sources/shop`), no las rutas del host.

### 3. Inicie {#3-start}

```bash
docker compose -f compose.release.yaml up -d
docker compose -f compose.release.yaml logs contextindex        # the one-time setup token
```

Abra **http://127.0.0.1:5184**. Las solicitudes llegan al contenedor a través de la asignación de puertos de Docker, por lo que nunca se consideran locales: la
configuración inicial solicita el token de configuración, como ocurre en toda configuración inicial. Cópielo del recuadro o de la línea de registro
`ContextIndex has no users yet. First-run setup token: XXXXX-XXXXX-XXXXX-XXXXX (valid until …)`. Tiene una validez de 30 minutos; para obtener un nuevo
token: <span class="ci-ui" data-key="SetupTokenRequest">Solicitar un nuevo token</span> en la página de configuración, o
`docker compose -f compose.release.yaml exec contextindex contextindex setup-token --new` (el token anterior deja de funcionar). Consulte
[El token de configuración](../getting-started/first-run-setup#the-setup-token).

O cree el administrador en el contenedor, sin utilizar el navegador:

```bash
docker compose -f compose.release.yaml exec contextindex contextindex setup-admin admin
```

### 4. Descargue el modelo de embeddings {#4-download-the-embedding-model}

En la interfaz (IA → Modelos y embeddings), o:

```bash
docker compose -f compose.release.yaml exec contextindex contextindex models download
```

Los modelos se almacenan en su propio volumen, `contextindex-models`, por lo que se conservan al restablecer el volumen de datos y al actualizar.

### Qué configura el archivo de versión {#what-the-release-file-sets}

| Ajuste | Valor | Motivo |
|---|---|---|
| `ports` | `127.0.0.1:${CONTEXTINDEX_PORT:-5184}:8080` | Se publica únicamente en la interfaz de bucle local del host. |
| `volumes` | `contextindex-data:/data`, `contextindex-models:/data/models` | Los datos y los modelos persisten. |
| `read_only: true`, `tmpfs: /tmp` | | El sistema de archivos raíz es de solo lectura; las escrituras se realizan en `/data` y `/tmp`. |
| `security_opt: no-new-privileges:true`, `cap_drop: ALL` | | Sin escalada de privilegios ni capacidades de Linux. |
| `restart: unless-stopped`, `stop_grace_period: 30s` | | Se reinicia tras un fallo o un reinicio del equipo; dispone de 30 s para finalizar correctamente. |
| Comprobación de estado | `/health`, intervalo de 30 s, periodo de inicio de 60 s | |

:::danger[Puertos: nunca publique en todas las interfaces por accidente]

Dentro del contenedor, el servidor escucha en todas las interfaces del contenedor (necesario para publicar puertos). Lo que expone el **host**
lo determina la asignación de puertos: `docker run -p 8080:8080 …` publica ContextIndex en **todas** las interfaces del host, y
las propias reglas de cortafuegos de Docker eluden los cortafuegos del host, como `ufw`. Vincule siempre el puerto a la interfaz de bucle local (`-p 127.0.0.1:5184:8080`), como hacen los archivos de Compose,
y sitúe un proxy inverso con HTTPS delante para el uso en equipo.

:::

## PostgreSQL: `compose.release.postgres.yaml` {#postgresql-composereleasepostgresyaml}

El archivo complementario añade un servicio `postgres` (la imagen oficial `pgvector/pgvector`, versión `0.8.7-pg17`, fijada mediante digest) y configura
la base de datos de gestión de ContextIndex para que lo utilice.

### El archivo `.env` {#the-env-file}

```bash title=".env"
CONTEXTINDEX_IMAGE=ghcr.io/context-index/contextindex
CONTEXTINDEX_VERSION=<version>
CONTEXTINDEX_DB_PASSWORD=<random password of the application role>
CONTEXTINDEX_DB_SUPERUSER_PASSWORD=<a different random password of the superuser postgres>
```

Genere las contraseñas, por ejemplo, con `openssl rand -hex 24`. Ambas son obligatorias: Compose no se inicia sin ellas
(`Set CONTEXTINDEX_DB_PASSWORD in .env`, `Set CONTEXTINDEX_DB_SUPERUSER_PASSWORD in .env`).

| Variable | Predeterminado | Significado |
|---|---|---|
| `CONTEXTINDEX_IMAGE` | – (obligatoria) | Nombre de la imagen, por ejemplo, `ghcr.io/context-index/contextindex` |
| `CONTEXTINDEX_VERSION` | – (obligatoria) | Una versión explícita, nunca `latest` |
| `CONTEXTINDEX_PORT` | `5184` | El puerto en la interfaz de bucle local del host |
| `CONTEXTINDEX_DB_PASSWORD` | – (obligatoria) | Contraseña del **rol de la aplicación** con el que se conecta ContextIndex |
| `CONTEXTINDEX_DB_SUPERUSER_PASSWORD` | – (obligatoria) | Contraseña del superusuario `postgres`, solo para administración (`psql`, `pg_dump`); ContextIndex nunca la utiliza |
| `CONTEXTINDEX_DB_USER` | `contextindex` | Nombre del rol de la aplicación |
| `CONTEXTINDEX_DB_RUNTIME_USER`, `CONTEXTINDEX_DB_RUNTIME_PASSWORD` | `contextindex_runtime`, sin contraseña (el [archivo de inicio](#start-file) genera una) | Un rol opcional en tiempo de ejecución sin CREATEDB, que se crea cuando se define la contraseña (véase más abajo) |
| `CONTEXTINDEX_PROJECTS_ON_POSTGRES` | `false` (el [archivo de inicio](#start-file) escribe `true`) | `true`: en el primer inicio, el servidor incluido pasa a ser la base de datos predeterminada de los proyectos nuevos |

### Inicie {#start}

```bash
F="-f compose.release.yaml -f compose.release.postgres.yaml"
docker compose $F up -d
docker compose $F logs contextindex          # the setup token
```

ContextIndex espera hasta que PostgreSQL esté en buen estado. La configuración inicial muestra el paso de la base de datos en modo de solo lectura:
<span class="ci-msg">La base de datos está fijada por la configuración (appsettings o variables de entorno): PostgreSQL + pgvector.</span>
(consulte [Configuración inicial](../getting-started/first-run-setup#when-the-database-is-set-by-configuration)).

### Qué crea el script de inicialización {#what-the-init-script-creates}

`docker/postgres/initdb/10-contextindex.sh` se ejecuta **una vez**, como superusuario, cuando PostgreSQL inicializa un volumen **vacío**:

1. el rol de la aplicación `contextindex` (o `CONTEXTINDEX_DB_USER`): `LOGIN CREATEDB`, **sin** privilegios de superusuario, sin `CREATEROLE`, sin
   replicación, sin `BYPASSRLS`, con `CONTEXTINDEX_DB_PASSWORD`;
2. pgvector en `template1`, para que todas las bases de datos de proyecto creadas posteriormente lo incluyan;
3. la base de datos de gestión `contextindex`, propiedad del rol de la aplicación, con pgvector;
4. con `CONTEXTINDEX_DB_RUNTIME_PASSWORD`: un rol en tiempo de ejecución (`contextindex_runtime` o `CONTEXTINDEX_DB_RUNTIME_USER`), únicamente con `LOGIN`.

El script se niega a ejecutarse cuando el rol de la aplicación coincide con el superusuario, cuando ambas contraseñas son iguales o cuando un nombre no está compuesto
por `a-z`, `0-9` y `_` (como máximo 63 caracteres, sin comenzar por un dígito). Las contraseñas también se pueden proporcionar mediante archivos
(`CONTEXTINDEX_DB_PASSWORD_FILE`, secretos de Docker). Cambiar las variables posteriormente no modifica nada: el script no vuelve a ejecutarse en un
volumen existente.

:::info[Volúmenes creados antes del rol dedicado]

Los volúmenes creados con archivos de Compose anteriores no tienen un rol para la aplicación: en ellos ContextIndex se conecta como el superusuario `contextindex`.
Siguen funcionando. Para migrarlos a un rol independiente para la aplicación, siga
[Actualización → PostgreSQL en Docker: cambiar a un rol dedicado para la aplicación](./upgrading#postgresql-in-docker-switch-to-a-dedicated-application-role).

:::

### Bases de datos de proyecto en PostgreSQL {#project-databases-on-postgresql}

En una instalación nueva hecha con el [archivo de inicio](#start-file), esto ya está hecho.

El archivo complementario configura únicamente la base de datos de **gestión**. Los nuevos proyectos reciben bases de datos SQLite en `/data` hasta que guarde el servidor PostgreSQL
en **Administración → Conexiones de base de datos**:

| Campo | Valor |
|---|---|
| <span class="ci-ui" data-key="HostOrIp">Nombre de host o dirección IP</span> | `postgres` (el nombre del servicio en la red de Compose) |
| <span class="ci-ui" data-key="Port">Puerto</span> | `5432` |
| <span class="ci-ui" data-key="ProvisioningUser">Usuario de aprovisionamiento</span> | `contextindex` (el rol de la aplicación) |
| <span class="ci-ui" data-key="Password">Contraseña</span> | `CONTEXTINDEX_DB_PASSWORD` |
| <span class="ci-ui" data-key="RuntimeUser">Usuario en tiempo de ejecución (recomendado)</span> | `contextindex_runtime` si lo ha creado; de lo contrario, vacío |
| <span class="ci-ui" data-key="TlsMode">Modo SSL/TLS</span> | <span class="ci-ui" data-key="TlsDisable">Deshabilitar (sin cifrar)</span>: el tráfico permanece dentro de la red de Compose |
| <span class="ci-ui" data-key="MaintenanceDatabase">Base de datos de mantenimiento</span> | `postgres` |

Seleccione <span class="ci-ui" data-key="ObsTestConnection">Probar conexión</span>: todas las comprobaciones deberían mostrar <span class="ci-ui" data-key="CheckVerified">Verificado</span> (TLS muestra
<span class="ci-ui" data-key="CheckUnknown">Desconocido – sin probar</span> cuando TLS está deshabilitado). A continuación, elija PostgreSQL como opción predeterminada para los nuevos proyectos en la misma
página. Consulte [PostgreSQL con pgvector](./postgresql) y [Fallan las comprobaciones de la conexión PostgreSQL](../troubleshooting/postgresql-connection).

El puerto de PostgreSQL no se publica en el host. Administre el servidor a través del contenedor:

```bash
docker compose $F exec postgres psql -U postgres -d contextindex
```

## A partir del código fuente: `compose.yaml` {#from-source-composeyaml}

```bash
docker compose up --build -d                                              # SQLite
docker compose -f compose.yaml -f compose.postgres.yaml up --build -d     # PostgreSQL (the same .env variables for the database)
docker compose logs contextindex                                          # the setup token
```

`compose.yaml` compila `docker/Dockerfile` para crear la imagen `contextindex:local` y la publica en `127.0.0.1:5184`. No tiene
opciones de refuerzo de seguridad ni un volumen independiente para los modelos; utilícelo para desarrollo y pruebas.

## Orígenes y Git {#sources-and-git}

- Monte los orígenes en modo de **solo lectura** (`:ro`) y registre las rutas del contenedor (`/sources/...`).
- Git rechaza los repositorios cuyos archivos pertenecen a un usuario distinto del usuario del contenedor (UID 1654), con el mensaje «dubious ownership». En ese caso, una
  carpeta del árbol de trabajo se lee como archivos simples (sin ramas, commits ni indicadores de cambios sin confirmar). Ejecute el contenedor con el
  UID del propietario (`user: "1000:1000"` en el servicio) o, **solo para repositorios de confianza**, añada
  `CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES: "true"` a `environment` del servicio. La imagen no lo establece.
- El modo Supervisión necesita recibir eventos del sistema de archivos del host. Las carpetas de una unidad de Windows montadas en Docker
  Desktop no los envían, así que las carpetas que el [archivo de inicio](#start-file) monta en Windows se comprueban cada minuto en modo
  *Supervisión*. Para las carpetas que montes tú en Windows, y en macOS si no se detectan los cambios, usa el modo *Intervalo*.

## Configuración {#configuration}

Las claves de configuración son variables de entorno del servicio `contextindex`, con `__` como separador:

```yaml
    environment:
      ContextIndex__DeploymentMode: Local
      ContextIndex__Chat__Allowed: "false"          # example: remove the AI chat
```

La CLI del contenedor (`docker compose exec contextindex contextindex …`) ve las mismas variables. Para nombres de host distintos de
`localhost` y `127.0.0.1` en modo local, establezca `AllowedHosts`. Un servidor de equipo se ejecuta en modo central detrás de un proxy inverso: consulte
[Modos de implementación](../administration/deployment-modes).

### Catálogo de plugins {#plugin-catalog}

En la imagen oficial (`DOTNET_RUNNING_IN_CONTAINER=true`) la dirección del catálogo de plugins firmado solo procede de la configuración: establezca `ContextIndex__Plugins__Catalog__Url` (https). Allí los administradores no pueden establecer ni cambiar la dirección desde la interfaz, la API o la CLI (`409`, código de problema `plugin-catalog-locked`); activar o desactivar el catálogo sigue estando permitido, salvo que `ContextIndex__Plugins__Catalog__Enabled` también lo establezca. Las direcciones http locales para desarrollo nunca se aceptan en el contenedor. Consulte [Plugins](../administration/plugins#plugin-catalog-by-configuration).

```yaml
    environment:
      ContextIndex__Plugins__Catalog__Url: https://plugins.example.org/index.json
      ContextIndex__Plugins__Catalog__Enabled: "true"
```

## Actualizaciones de versión, copias de seguridad y actualizaciones {#upgrades-backups-and-updates}

- **Actualización de versión:** establezca `CONTEXTINDEX_VERSION` en la nueva versión, ejecute `pull` y después `up -d`. Al iniciar, se crea una copia de seguridad de SQLite y se actualiza;
  PostgreSQL requiere ejecutar primero `pg_dump` y `contextindex migrate --confirm-backup`. Consulte [Actualización](./upgrading#docker).
- **Copia de seguridad:** `docker compose -f compose.release.yaml exec contextindex contextindex backup` escribe una copia de seguridad verificada en
  `/data/backups`; cópiela fuera del contenedor con `docker compose -f compose.release.yaml cp contextindex:/data/backups ./backups`. Consulte
  [Copia de seguridad y restauración](./backup-and-restore#docker).
- **Administración → Actualizaciones** muestra las nuevas versiones, pero no puede descargarlas en un contenedor (detecta el contenedor); la actualización
  siempre debe realizarla usted con los comandos anteriores. ContextIndex no tiene acceso al socket de Docker.

## Solución de problemas {#troubleshooting}

| Síntoma | Causa | Solución |
|---|---|---|
| `Set CONTEXTINDEX_IMAGE in .env (e.g. ghcr.io/<owner>/contextindex)` o `Set CONTEXTINDEX_VERSION in .env to an explicit release version` | Falta la variable en `.env`. | Añádala; el archivo debe estar junto a los archivos de Compose (o utilice `--env-file`). |
| <span class="ci-msg" data-key="SetupTokenInvalid">El token de configuración no es válido.</span> | El token se ha sustituido por uno más reciente o se ha introducido incorrectamente. | Copie el token más reciente del registro o genere uno: `docker compose $F exec contextindex contextindex setup-token --new`. |
| <span class="ci-msg" data-key="SetupTokenExpired">El token de configuración ha caducado. Solicite uno nuevo e introdúzcalo.</span> | El token tiene más de 30 minutos. | Seleccione <span class="ci-ui" data-key="SetupTokenRequest">Solicitar un nuevo token</span> en la página de configuración y cópielo del registro. |
| La prueba de conexión de la configuración inicial falla con `localhost` o `127.0.0.1` como host | Dentro del contenedor, `localhost` es el propio contenedor de ContextIndex, no PostgreSQL. | PostgreSQL en el mismo proyecto de Compose: introduzca su nombre de servicio, `postgres`. PostgreSQL en el equipo anfitrión: introduzca `host.docker.internal`; en Linux, añada además `extra_hosts: ["host.docker.internal:host-gateway"]` al servicio `contextindex` (`docker run`: `--add-host=host.docker.internal:host-gateway`). ContextIndex instalado directamente en el equipo (msi, pkg, deb, rpm, archivo comprimido): `localhost` es correcto. Consulte [Configuración inicial → ¿Qué host?](../getting-started/first-run-setup#which-host-docker-and-localhost). |
| `contextindex init: CONTEXTINDEX_DB_PASSWORD must differ from the superuser password` en el registro de `postgres` | Las dos contraseñas son iguales. | Elija dos contraseñas distintas, quite el volumen (`docker volume rm <project>_contextindex-postgres`, solo si es nuevo y está vacío) y vuelva a iniciar. |
| ContextIndex espera a `postgres` indefinidamente | El script de inicialización ha fallado, por lo que la comprobación de estado nunca se supera. | Ejecute `docker compose $F logs postgres`; corrija las variables; una inicialización fallida deja un volumen incompleto, quítelo. |
| Cambiar `CONTEXTINDEX_DB_PASSWORD` impide que ContextIndex se conecte | La contraseña del rol se estableció una sola vez durante la inicialización. | Cámbiela también en PostgreSQL: `ALTER ROLE contextindex PASSWORD '…'` (como `postgres`) y después reinicie. |
| Una carpeta montada no se indexa | No está montada, la ruta del contenedor es incorrecta o el UID 1654 no tiene permiso de lectura. | Compruebe los `volumes`, registre `/sources/...` y compruebe los permisos. |
| <span class="ci-msg" data-key="SourcePathHostFolderNotShared">D:\docs es una carpeta de tu equipo que ContextIndex en Docker no puede ver. Ejecuta de nuevo el archivo de inicio (start-contextindex) y añade esta carpeta o una superior, o móntala en tu archivo de Compose; después vuelve a elegirla.</span> | La carpeta de tu equipo no está montada en el contenedor. | Vuelve a ejecutar el [archivo de inicio](#start-file) y añádela (o una carpeta superior), o móntala en tu archivo de Compose. |
| `Not added: … holds this folder with the database passwords (.env)` o `… is a whole drive` | El archivo de inicio rechaza una unidad, una carpeta del sistema operativo y una carpeta que contenga la carpeta de inicio. | Elige la carpeta que contiene tus proyectos. |
| Falta información de Git para un repositorio | Comprobación de propiedad de Git. | Consulte [Orígenes y Git](#sources-and-git). |
| *400 Bad Request* | Se ha abierto con otro nombre de host en modo local. | Utilice `http://127.0.0.1:5184` o establezca `AllowedHosts`. |

Más información: [Solución de problemas](../troubleshooting/).

## Páginas relacionadas {#related-pages}

- [Configuración inicial](../getting-started/first-run-setup)
- [PostgreSQL con pgvector](./postgresql)
- [Actualización](./upgrading), [Copia de seguridad y restauración](./backup-and-restore), [Desinstalar](./uninstall)

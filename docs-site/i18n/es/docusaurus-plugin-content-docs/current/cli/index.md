---
title: "Referencia de la CLI"
description: "El comando contextindex: de dónde procede, cómo localiza el directorio de datos y la base de datos, sus opciones, su salida y sus códigos de salida."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

`contextindex` es la herramienta de línea de comandos de ContextIndex. Todo lo que un administrador o un usuario puede hacer en la interfaz web también se puede hacer
con ella: proyectos y sus carpetas, ejecuciones de indexación, la búsqueda y las vistas de conocimiento, usuarios, permisos y claves de API, modelos de embeddings y
de chat con su hardware, supervisión, registros, el registro de auditoría, configuración, notificaciones, actualizaciones y plugins. Además, ejecuta el servidor
MCP local para agentes de programación, crea el primer administrador, recupera cuentas, migra las bases de datos y realiza copias de seguridad verificadas.

Funciona en dos modos:

- **Modo local** (el predeterminado): en el propio proceso, **directamente sobre el directorio de datos y la base de datos**. No necesita servidor, clave de API
  ni inicio de sesión: cualquier persona que pueda ejecutarla con acceso al directorio de datos actúa como administrador local. Una aplicación web que se ejecute al mismo tiempo
  sobre el mismo directorio de datos verá los cambios (consulta [Ejecución junto con la aplicación web](#running-next-to-the-web-app)).
- **Modo remoto**: con `--server <url>` (o `CONTEXTINDEX_SERVER`), el comando llama a la API HTTP de un servidor en ejecución con una clave de API
  ([Modo remoto](./remote-mode.md)). Los comandos que modifican lo que un servidor en ejecución mantiene en memoria (dispositivos, modelos cargados, ejecuciones de indexación,
  registros, la directiva de inicio de sesión, canales de notificación, supervisión) solo funcionan de este modo.

Todos los comandos, con sus opciones, modo, endpoint y entradas de auditoría, figuran en la [referencia de comandos](./reference.mdx), generada a partir
de la propia herramienta.

## Comandos {#commands}

Los comandos tienen la forma `contextindex <noun> <verb> [arguments] [options]`. Los grupos (todos los comandos: [referencia de comandos](./reference.mdx)):

| Grupo | Qué abarca | Modo | Página |
|---|---|---|---|
| `mcp` | El servidor MCP local de solo lectura mediante stdin/stdout para agentes de programación | local | [contextindex mcp](./mcp.md) |
| `index`, `indexing status`, `runs …` | Indexar proyectos (en este proceso, o poniendo ejecuciones en cola en el servidor); estado de las ejecuciones con progreso en directo, registro, diagnósticos, cancelación, reintento | ambos / remoto | [contextindex index](./index-command.md) |
| `search`, `documents …`, `entities …`, `tables show`, `graph …`, `reports …` | La búsqueda y las vistas de conocimiento | ambos / remoto | [contextindex search](./search.md) |
| `projects …` | Crear, mostrar, actualizar, habilitar, deshabilitar y quitar proyectos; carpetas, reglas de archivos, enlaces, Git, estructura, modelo de embeddings, base de datos | ambos / remoto | [contextindex projects](./projects.md) |
| `api-keys …` | Crear (usuario, ámbitos, caducidad), enumerar y revocar claves de API | ambos | [Modo remoto](./remote-mode.md#api-keys) |
| `users …`, `permissions …`, `sign-in …`, `oauth-clients …` | Usuarios, permisos de proyecto, la directiva de inicio de sesión, clientes OAuth; `setup-admin`, `reset-password`, `unlock`, `reset-sign-in-methods` | ambos / remoto | [Usuarios](./users.md) |
| `account …`, `alerts …` | Tus propias notificaciones, idioma y uso; la campana de notificaciones | remoto | [referencia de comandos](./reference.mdx#account) |
| `models …`, `embedding …` | Modelos de embeddings (catálogo y Hugging Face), perfiles, hardware (dispositivos, fijación, descarga de memoria por inactividad, carga y descarga de memoria), DirectML | ambos / remoto | [contextindex models](./models.md) |
| `chat …` | Conversaciones y los modelos de chat (descarga, carga, expulsión, dispositivos, configuración, secretos) | remoto | [referencia de comandos](./reference.mdx#chat) |
| `monitoring …`, `logs …`, `observability …`, `audit …` | Supervisión, el almacén de registros, la exportación de telemetría, el registro de auditoría | remoto (audit: ambos) | [referencia de comandos](./reference.mdx#monitoring) |
| `settings …`, `notifications …`, `updates …`, `usage-statistics …`, `database …`, `connectors …`, `storage …`, `source-policy …`, `support` | Administración | ambos / remoto | [referencia de comandos](./reference.mdx#settings) |
| `plugins …` | Paquetes de plugins, aprobaciones, licencias, claves de editores | ambos / remoto | [contextindex plugins](./plugins.md) |
| `token-analytics …`, `diagnostics`, `extensions …`, `top-bar …`, `ui-contributions …`, `cloud …` | Análisis de tokens, diagnóstico, puntos de extensión y aceleración, la barra superior, páginas y acciones de plugins, ContextIndex Cloud | consulta la referencia | [referencia de comandos](./reference.mdx#token-analytics) |
| `setup-token`, `migrate`, `backup`, `info`, `version`, `service …` | Configuración inicial, migraciones del esquema, copias de seguridad, detalles de la instalación, el servicio | local | [contextindex migrate](./migrate.md), [backup](./backup.md), [info](./info.md), [service](./service.md) |
| `help`, `--help`, `-h` | Muestra el texto de uso | – | [más abajo](#usage-text) |

## Dónde obtenerla {#where-to-get-it}

| Instalación | La CLI | Cómo ejecutarla |
|---|---|---|
| Archivo de versión (Windows, Linux, macOS) | La carpeta `cli/` del archivo, junto a `web/`. Autónoma: no requiere instalar .NET. | `cli/contextindex` (Windows: `cli\contextindex.exe`) |
| Herramienta de .NET (`win-x64`, `win-arm64`, `linux-x64`, `linux-arm64`, `osx-arm64`) | Los paquetes `ContextIndex.Cli*.nupkg` de la versión, instalados con `dotnet tool install` ([más abajo](#net-tool)). Dependiente del framework: necesita el SDK de .NET 11. | `contextindex` (en el `PATH` tras una instalación global) |
| Imagen de Docker | Incluida en `/app/cli`, con un script envoltorio `contextindex` en el `PATH` del contenedor | `docker compose exec contextindex contextindex <command>` |
| Desde el código fuente | El proyecto `src/ContextIndex.Cli` (nombre del ensamblado: `contextindex`) | `dotnet run --project src/ContextIndex.Cli -- <command>` |
| Compilación propia | `dotnet publish src/ContextIndex.Cli -c Release -o <dir>` (dependiente del framework: necesita el entorno de ejecución de ASP.NET Core 11) | `<dir>/contextindex` |

### Como herramienta de .NET {#net-tool}

En los equipos donde esté instalado el SDK de .NET 11 (equipos de desarrollo), la CLI se puede instalar como herramienta de .NET con el comando `contextindex`. Es el
mismo programa que el de `cli/` de los archivos de versión, pero depende del framework: se ejecuta sobre los entornos de ejecución de .NET 11 y ASP.NET Core 11 del SDK, y
`dotnet tool update` lo sustituye.

Cada versión incluye seis paquetes: `ContextIndex.Cli.<version>.nupkg` (el paquete que debes indicar al instalar) y un paquete por
plataforma, `ContextIndex.Cli.<rid>.<version>.nupkg`, para `win-x64`, `win-arm64`, `linux-x64`, `linux-arm64` y `osx-arm64`, que contiene únicamente
las bibliotecas nativas de esa plataforma (ONNX Runtime, SQLite). `dotnet tool install` elige el adecuado, así que descarga los seis (o, al menos, el
primero y el de tu plataforma) en una misma carpeta y verifícalos (`sha256sum -c SHA256SUMS.txt --ignore-missing` y la firma de `SHA256SUMS.txt`,
[Verificar una descarga](../installation/verify-download.md#net-tool)).

| Tarea | Comando |
|---|---|
| Instalar | `dotnet tool install -g ContextIndex.Cli --version 0.9.0-beta.1 --source <folder>` (las versiones preliminares requieren indicar la versión exacta con `--version`) |
| Actualizar | `dotnet tool update -g ContextIndex.Cli --version 0.9.0-beta.2 --source <folder of the new release>` |
| Comprobar | `contextindex --version` |
| Desinstalar | `dotnet tool uninstall -g ContextIndex.Cli` |

Utiliza **`--source <folder>`**: instala únicamente a partir de los paquetes descargados, funciona sin conexión y no puede obtener un paquete con el mismo
nombre de otro origen. `--add-source <folder>` también funciona, pero consulta además los orígenes configurados, como nuget.org; los paquetes
no se publican allí. `--tool-path <dir>` en lugar de `-g` instala en una carpeta de tu elección.

La herramienta utiliza el mismo directorio de datos que el host web y la CLI del archivo de versión (`--data`, `ContextIndex__DataDirectory` o el valor
predeterminado de la plataforma). Mantén la herramienta y el host web en la **misma versión**: los comandos habituales y el servidor MCP mediante stdio nunca actualizan un
esquema de base de datos existente y rechazan uno más reciente ([Reglas del esquema](#schema-rules), [Actualización](../installation/upgrading.md)). Otras
plataformas (por ejemplo, `osx-x64` o Alpine/musl) no disponen de un paquete de herramienta; utiliza los archivos de versión o compila desde el código fuente.

:::tip[Añádela al PATH]

Los agentes de programación inician `contextindex mcp` por sí mismos. Facilítales la ruta completa del ejecutable o añade la carpeta `cli` de la
instalación al `PATH`, para que el comando `contextindex` funcione en cualquier intérprete de comandos. [Instalar la CLI](./install.md) explica
cómo hacerlo en Windows, Linux, macOS y Docker, y qué hacer cuando el comando *no se reconoce*.

:::

En la imagen de Docker, el script envoltorio ejecuta `dotnet /app/cli/contextindex.dll` con el entorno del contenedor. Allí, el directorio de datos
es `/data` (`ContextIndex__DataDirectory=/data`), por lo que un comando ejecutado en el contenedor trabaja sobre los mismos datos que la aplicación web:

```bash
docker compose exec contextindex contextindex info
docker compose exec contextindex contextindex models download
```

## Uso {#usage}

```text
contextindex <command> [arguments] [options]
```

### Argumentos y opciones {#arguments-and-options}

- Un comando consta de una a tres palabras (`index`, `projects add`, `embedding hardware pin`); prevalece el comando más largo que coincida con las primeras palabras.
  Cada palabra posterior que no empieza por `--` es un argumento posicional (por ejemplo, los identificadores de proyecto de `index` o las
  palabras de una consulta de `search`).
- `--name value` y `--name=value` establecen una opción. Cada comando sabe cuáles de sus opciones son **indicadores** (sin valor), por lo que un indicador nunca
  consume la palabra siguiente. `--flag=value` es un error (<span class="ci-msg">error: The option '--json' takes no value.</span>).
- Si una opción se especifica dos veces, conserva su **último** valor, salvo las opciones marcadas como *repetibles* en la referencia (por ejemplo, `--folder`).
- **Las opciones desconocidas son errores.** Cada comando acepta únicamente sus propias opciones y las globales. Cualquier otra opción, así como una opción
  sin su valor, detiene el comando antes de que realice ninguna acción y muestra la ayuda del comando con el código de salida `2`:
  <span class="ci-msg">error: Unknown option '--projct' for 'search'. Its options: --project, --mode, --limit, ….</span>,
  <span class="ci-msg">error: Unknown option '--full': 'mcp' has no options.</span> o
  <span class="ci-msg">error: The option '--project' needs a value.</span>
- `contextindex <command> --help` muestra el uso, el modo, el endpoint, las entradas de auditoría y las opciones del comando (código de salida `0`);
  `contextindex <noun>` por sí solo ejecuta `<noun> list` cuando existe (`projects`, `models`, `plugins`) y, si no, enumera los comandos del sustantivo.
- Las opciones pueden aparecer en cualquier posición después del comando; `--data`, `--server` y `--api-key-file`, también antes de él.
- Los comandos destructivos piden confirmación antes de actuar, como los cuadros de diálogo de confirmación de la interfaz web. Sin terminal (scripts, entrada
  redirigida) necesitan `--yes`; las confirmaciones escritas de la interfaz (un id de proyecto, `DELETE`, `CHANGE ALL`, un id de plugin) se escriben en la solicitud
  o se dan con `--yes`.

:::warning[Entrecomille las rutas y las consultas]

Entrecomille los valores que contengan espacios, puntos y comas o caracteres especiales del intérprete de comandos, por ejemplo, `--folder "docs=C:\My docs;kind=documentation"`. En
PowerShell y bash, un `;` sin entrecomillar finaliza el comando.

:::

### Opciones globales {#global-option}

| Opción | Efecto |
|---|---|
| `--data <dir>` | Modo local: el directorio de datos para esta invocación. Tiene prioridad sobre `ContextIndex__DataDirectory` y `CONTEXTINDEX_DATA`. |
| `--server <url>` | Modo remoto: la dirección del servidor (valor predeterminado: `CONTEXTINDEX_SERVER`). No se puede combinar con `--data`. |
| `--api-key-file <file>` | Modo remoto: un archivo con la clave de API (valor predeterminado: `CONTEXTINDEX_API_KEY`). La clave nunca es una opción de la línea de comandos. |
| `--json` | Muestra el resultado como JSON (en modo remoto, el JSON de la API). Todos los comandos de lectura la tienen. |
| `--yes` | Confirma una acción destructiva sin preguntar (scripts). |
| `--help` | Muestra la ayuda del comando. |

### Texto de uso {#usage-text}

`contextindex help`, `contextindex --help` y `contextindex -h` muestran el texto de uso y terminan con el código de salida `0`; `contextindex`
sin un comando también lo muestra, pero termina con el código de salida `1`. Enumera todos los comandos con su modo (`L` local, `R` remoto, `LR` ambos)
y su resumen, generados a partir de las mismas definiciones que la [referencia de comandos](./reference.mdx). Un comando desconocido muestra
<span class="ci-msg">error: Unknown command '&lt;command&gt;'.</span> seguido del texto de uso, con el código de salida `2`.

```text
ContextIndex command-line tool

Usage: contextindex <command> [arguments] [options]

Commands (contextindex <command> --help shows the options of a command; L = local, R = remote mode):

  mcp                                          L   Run the local read-only MCP server on stdio (for coding agents).

  index [project ...]                          LR  Index projects: in this process (local), or queue runs on the server (remote; --wait follows them).

  search <query>                               LR  Search the index (hybrid, keyword or semantic).
  …
```

## Configuración {#configuration}

La CLI lee su configuración únicamente de las **variables de entorno** y de `--data`. **No** lee `appsettings.json` (ni
el suyo ni el de la aplicación web) y no acepta valores de sustitución mediante `--Section:Key=value`. Los ajustes que un administrador haya introducido en el
`appsettings.json` de la aplicación web deben repetirse como variables de entorno para la CLI; de lo contrario, esta utiliza sus valores predeterminados.

Las variables de entorno utilizan el formato habitual de .NET: `ContextIndex__Database__Provider` corresponde a la clave `ContextIndex:Database:Provider`. Todas las
claves de la [referencia de configuración](../administration/configuration-reference.mdx) pueden establecerse de este modo. Las más relevantes para
la CLI son:

| Variable | Para qué se utiliza |
|---|---|
| `ContextIndex__DataDirectory` | El directorio de datos (`--data` tiene prioridad). Las referencias `%VARIABLES%` que contenga se expanden. |
| `CONTEXTINDEX_DATA` | El directorio de datos cuando no se ha establecido ni `--data` ni `ContextIndex__DataDirectory`. |
| `ContextIndex__Database__Provider` | `Sqlite` o `PostgreSql`. Establecer esta variable (o una cadena de conexión) hace que la base de datos quede «establecida mediante la configuración». |
| `ContextIndex__Database__ConnectionString` | La base de datos de gestión. Obligatoria para `PostgreSql`; sin ella, la CLI se detiene con <span class="ci-msg">A connection string is required for PostgreSQL (ContextIndex__Database__ConnectionString).</span> |
| `ContextIndex__Database__Migrations__BackupDirectory` | Dónde se guardan las copias de seguridad de `backup` y las que realiza `migrate` antes de actualizar (valor predeterminado: `<data>/backups`). |
| `ContextIndex__Database__Migrations__LockTimeoutSeconds` | Cuánto tiempo espera `migrate` a otro proceso que esté modificando el esquema (valor predeterminado: `120`). |
| `ContextIndex__DataProtection__CertificatePath`, `ContextIndex__DataProtection__CertificatePassword` | El certificado PFX que cifra el anillo de claves en reposo. Debe ser el mismo que utiliza la aplicación web. |
| `ContextIndex__Plugins__Enabled` | Carga de plugins, activada de forma predeterminada; `plugins install` se rechaza mientras valga `false`. |
| `ContextIndex__AllowedSourceRoots__0`, `__1`, … | Las raíces de origen permitidas con las que `projects add` contrasta las carpetas. |
| `ContextIndex__Models__DownloadBaseUrl` | Una réplica para `models download`. |
| `CONTEXTINDEX_ADMIN_PASSWORD` | La contraseña para `setup-admin` y `reset-password`, sin solicitarla de forma interactiva. |
| `CONTEXTINDEX_USER_PASSWORD` | La contraseña de `users create`, sin solicitarla de forma interactiva. |
| `CONTEXTINDEX_SECRET` | El valor de `sign-in secret-set`, `chat secrets set` y `notifications set --smtp-password`, sin solicitarlo de forma interactiva. |
| `CONTEXTINDEX_DB_CONNECTION_STRING` | La cadena de conexión de `database test` y `database select` con `--connection-string`. |
| `CONTEXTINDEX_DB_PASSWORD`, `CONTEXTINDEX_DB_RUNTIME_PASSWORD` | Las contraseñas de `connectors save`, para que no estén en el archivo del conector. |
| `CONTEXTINDEX_SERVER`, `CONTEXTINDEX_API_KEY` | Modo remoto: el servidor y la clave de API ([Modo remoto](./remote-mode.md)). |
| `Logging__LogLevel__ContextIndex` | Una salida de registros más detallada, por ejemplo, `Information` o `Debug` (de forma predeterminada: solo advertencias y errores). |

### El directorio de datos {#the-data-directory}

Se elige en este orden:

1. `--data <dir>`;
2. `ContextIndex__DataDirectory`;
3. `CONTEXTINDEX_DATA`;
4. el valor predeterminado de la plataforma: Windows `%LOCALAPPDATA%\ContextIndex`, macOS `~/Library/Application Support/ContextIndex`, Linux
   `$XDG_DATA_HOME/contextindex` o, en su defecto, `~/.local/share/contextindex`.

El valor predeterminado depende del **usuario** que ejecuta el comando. Si la aplicación web se ejecuta como servicio con otra cuenta, o con un directorio de
datos establecido en su configuración, indica a la CLI el mismo directorio mediante `--data` o `ContextIndex__DataDirectory`. Consulta
[El directorio de datos](../administration/data-directory.md) para conocer el contenido de la carpeta.

Cada comando local escribe en la salida de error estándar el directorio que usa (`Local mode, data directory: …`). La CLI busca además un
servicio de ContextIndex en este equipo (servicio de Windows, unidad de systemd o daemon de launchd). Si el servicio usa otro directorio:

- un comando que cambia datos, sin `--data`, `ContextIndex__DataDirectory` ni `CONTEXTINDEX_DATA`, **no se ejecuta** (código de salida `2`);
- un comando que solo lee, y todo comando con un directorio que hayas elegido, se ejecuta con una `warning:` que indica que el servicio no ve
  ese directorio.

El valor predeterminado no cambia al directorio del servicio, porque su conjunto de claves y los permisos de sus archivos pertenecen a la
cuenta del servicio. Para llegar a la instalación en ejecución, usa el [modo remoto](./remote-mode.md).

### La base de datos {#the-database}

La CLI utiliza la misma base de datos que la aplicación web, elegida en este orden:

1. **Configuración**: se han establecido `ContextIndex__Database__Provider` y/o `ContextIndex__Database__ConnectionString`;
2. **`database.json`** en el directorio de datos: la selección guardada durante la configuración inicial o en *Administración → Base de datos*. Su
   cadena de conexión se cifra con el anillo de claves de `<data>/keys`;
3. **Predeterminado**: SQLite en `<data>/contextindex.db`.

`contextindex info` muestra cuál de las tres opciones se aplica (`databaseSource`: `configuration`, `database.json` o `default`).

:::warning[Misma cuenta, mismas claves]

La CLI descifra `database.json` con el anillo de claves de la instalación. En Windows, las claves se protegen con DPAPI para la **cuenta de
usuario** que las creó (salvo que se haya configurado un certificado): ejecuta la CLI con la cuenta del servicio de la aplicación web; de lo contrario,
no se podrá leer el anillo de claves. En Linux y macOS, configura el mismo `ContextIndex__DataProtection__CertificatePath` que para la aplicación
web.

:::

### Reglas del esquema {#schema-rules}

La mayoría de los comandos pueden **crear** una base de datos nueva y vacía, pero nunca **actualizan** una existente. Si la base de datos fue escrita por una
versión anterior, se detienen con <span class="ci-msg">The database schema is older than this ContextIndex version (&lt;version&gt;; pending migrations:
&lt;list&gt;). Ordinary commands never upgrade an existing database: run 'contextindex migrate' (or start the web host) first.</span> Todos los comandos rechazan una base de datos de una versión **más reciente**. Solo `migrate` (y la aplicación web) realiza actualizaciones;
`migrate status` y `backup` funcionan con bases de datos antiguas, nuevas y aún sin inicializar. `mcp` nunca crea ni modifica una base de datos. Encontrarás más información
en [contextindex migrate](./migrate.md).

## Salida {#output}

- Los resultados se envían a la **salida estándar**: texto sin formato (tablas y líneas `name: value`) o JSON con `--json` (todos los comandos de lectura; en modo
  remoto, el JSON de la API). `info` siempre muestra JSON.
- Las **advertencias** (líneas que empiezan por `warning: `), los **errores** (`error: `), las notas (`note: `), el progreso, las solicitudes de entrada y todos los registros se envían a la
  **salida de error estándar**. Por tanto, al redirigir la salida estándar se capturan únicamente los resultados; `api-keys create` solo escribe allí el secreto.
- Nivel de registro: advertencias y errores de forma predeterminada. Más detalle: `Logging__LogLevel__ContextIndex=Information`.
- Los textos están en inglés; la CLI no utiliza los idiomas de la interfaz de usuario.

## Códigos de salida {#exit-codes}

| Código | Significado |
|---|---|
| `0` | Correcto. También: `help`, `--help`, `-h`; una búsqueda sin resultados; `index` cuando todos los proyectos terminaron con el estado *Succeeded* o *CompletedWithErrors*. |
| `1` | No se ha indicado ningún comando (se muestra el texto de uso). `index`: al menos un proyecto falló, se canceló o estaba siendo indexado por otro proceso. `runs show --watch`: la ejecución no se ha completado correctamente. `models verify`: falta un archivo o su suma de comprobación es incorrecta. `models delete`: el modelo no está instalado. `migrate`: no se ha podido comprobar o actualizar la base de datos de un proyecto. Se ha respondido que no a una confirmación. |
| `2` | El comando no se ha podido ejecutar; una línea `error: …` explica el motivo (comando desconocido, opción desconocida u opción sin su valor, argumento ausente, error de validación, elemento no encontrado, conflicto, migración rechazada, copia de seguridad fallida, otro error de base de datos, falta `--yes` sin terminal, …). `migrate status`: la base de datos es de una versión más reciente. |
| `3` | **No se ha podido conectar con un servidor** o este no ha respondido a tiempo: el servidor de base de datos PostgreSQL, el servidor de descarga de modelos o, en modo remoto, el servidor de ContextIndex (también sus respuestas `5xx` y `429`). Una línea `error:` indica con qué no se ha podido conectar y qué debes comprobar, por ejemplo, <span class="ci-msg">error: Cannot reach the database server: …. Check that the server is running and reachable and the connection settings (ContextIndex__Database__ConnectionString, or database.json in the data directory), then try again.</span> Volver a intentarlo más tarde puede ayudar. |
| `4` | Modo remoto: el servidor ha rechazado la clave de API (`401`: clave desconocida, caducada o revocada, o propietario deshabilitado) o su permiso (`403`: por ejemplo, una clave sin el ámbito `write` o `admin`). |
| `service status` | `3`: instalado pero sin ejecutar; `4`: no instalado (consulta [contextindex service](./service.md#exit-codes)). |

Los scripts pueden interpretar `0` como éxito, volver a intentarlo con `3`, comprobar la clave con `4` y leer la salida para cualquier otro código.

## Ejecución junto con la aplicación web {#running-next-to-the-web-app}

- La **indexación** utiliza el mismo bloqueo por proyecto que la aplicación web (un archivo en `<data>/locks`), por lo que un proyecto nunca se indexa mediante dos
  procesos a la vez. `contextindex index` omite los proyectos que la aplicación web está indexando y lo indica; `contextindex index --server …`
  pone en cola la ejecución en el servidor en su lugar.
- Los cambios en **proyectos y configuración** realizados en modo local se **notifican** a una aplicación web sobre el mismo directorio de datos: la CLI escribe un pequeño archivo
  en `<data>/signals`, la aplicación web lo lee en dos segundos y reacciona como si el cambio se hubiera hecho en su interfaz (actualiza sus
  observadores de carpetas, pone en cola una ejecución por cambio de configuración, cancela las ejecuciones de un proyecto quitado, vuelve a cargar la configuración del sistema). Los usuarios,
  los permisos y las claves de API se leen de la base de datos en cada solicitud (los permisos se almacenan en caché durante unos 20 segundos).
- Los cambios que la CLI realiza en **modelos y plugins** son visibles para la aplicación web en ejecución: un modelo descargado se utiliza en su siguiente ejecución de indexación, y un
  paquete de plugin instalado aparece en *Administración → Plugins* sin necesidad de reiniciar.
- Lo que un servidor en ejecución mantiene **en memoria** (dispositivos de los modelos cargados, el entorno de ejecución del chat, la indexación en curso, el almacén de registros, la directiva
  de inicio de sesión, los canales de notificación, la supervisión) no se puede cambiar desde otro proceso: esos comandos son solo remotos y lo indican
  si se ejecutan sin `--server`.
- Los **cambios del esquema** se ejecutan de forma secuencial mediante un bloqueo (SQLite: `<database file>.schema.lock`; PostgreSQL: un bloqueo consultivo).
- Con **PostgreSQL**, cada proceso de la CLI tiene sus propios pools de conexiones. Deja capacidad para ellos en el valor `max_connections` del servidor.
- Todos los cambios en modo local se escriben en el registro de auditoría con el actor `cli:<operating-system user>` en el canal `cli`; en modo
  remoto, el actor es el propietario de la clave de API, en el canal `api`.

## Páginas relacionadas {#related-pages}

- [Ejecutar ContextIndex desde Visual Studio](developer-guide/visual-studio#contextindexcli-and-the-mcp-stdio-server): ejecución de la CLI
  desde la solución.
- [Conectar un agente de programación](../mcp/connect-a-client.md): configuraciones de cliente para `contextindex mcp`.
- [Referencia de configuración](../administration/configuration-reference.mdx).
- [Actualización](../installation/upgrading.md) y [Copia de seguridad y restauración](../installation/backup-and-restore.md).

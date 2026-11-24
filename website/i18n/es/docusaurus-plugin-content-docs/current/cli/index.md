---
title: "Referencia de la CLI"
description: "El comando contextindex: de dónde procede, cómo localiza el directorio de datos y la base de datos, sus opciones, su salida y sus códigos de salida."
---

`contextindex` es la herramienta de línea de comandos de ContextIndex. Ejecuta el servidor MCP local para agentes de programación, indexa y busca en
proyectos, crea el primer administrador, recupera cuentas, administra modelos de embeddings y plugins, migra las bases de datos y
realiza copias de seguridad verificadas.

La CLI funciona **en el propio proceso, directamente sobre el directorio de datos y la base de datos**. No se comunica por HTTP con una aplicación web en ejecución y
no necesita una clave de API ni un inicio de sesión: cualquier persona que pueda ejecutarla con acceso al directorio de datos actúa como administrador local. Una aplicación web que se ejecute
al mismo tiempo sobre el mismo directorio de datos verá los cambios (proyectos, modelos, plugins), y ambas nunca indexarán el mismo proyecto
a la vez (consulte [Ejecución junto con la aplicación web](#running-next-to-the-web-app)).

## Comandos {#commands}

| Comando | Qué hace | Página |
|---|---|---|
| `mcp` | El servidor MCP local de solo lectura mediante stdin/stdout para agentes de programación | [contextindex mcp](./mcp.md) |
| `index [project ...] [--full]` | Indexa proyectos en este proceso | [contextindex index](./index-command.md) |
| `search <query> [--project id] [--mode …] [--limit n]` | Busca en el índice | [contextindex search](./search.md) |
| `projects list`, `projects add`, `projects remove` | Enumera, crea y quita proyectos | [contextindex projects](./projects.md) |
| `setup-admin`, `reset-password`, `unlock` | Crea el primer administrador, restablece una contraseña y elimina un bloqueo de acceso | [Usuarios](./users.md) |
| `models list`, `download`, `verify`, `delete` | Administra los modelos de embeddings locales | [contextindex models](./models.md) |
| `plugins list`, `install`, `uninstall` | Administra paquetes de plugins | [contextindex plugins](./plugins.md) |
| `migrate [status]` | Muestra o aplica migraciones del esquema | [contextindex migrate](./migrate.md) |
| `backup`, `backup verify` | Realiza y comprueba copias de seguridad verificadas | [contextindex backup](./backup.md) |
| `info`, `version`, `--version` | Muestra los detalles de la instalación y la versión | [info y version](./info.md) |
| `service install`, `uninstall`, `status` | Ejecuta el host web como servicio de Windows o servicio de systemd | [contextindex service](./service.md) |
| `help`, `--help`, `-h` | Muestra el texto de uso | [más abajo](#usage-text) |

## Dónde obtenerla {#where-to-get-it}

| Instalación | La CLI | Cómo ejecutarla |
|---|---|---|
| Archivo de versión (Windows, Linux, macOS) | La carpeta `cli/` del archivo, junto a `web/`. Autónoma: no requiere instalar .NET. | `cli/contextindex` (Windows: `cli\contextindex.exe`) |
| Herramienta de .NET (`win-x64`, `linux-x64`, `linux-arm64`, `osx-arm64`) | Los paquetes `ContextIndex.Cli*.nupkg` de la versión, instalados con `dotnet tool install` ([más abajo](#net-tool)). Dependiente del framework: necesita el SDK de .NET 11. | `contextindex` (en el `PATH` tras una instalación global) |
| Imagen de Docker | Incluida en `/app/cli`, con un script envoltorio `contextindex` en el `PATH` del contenedor | `docker compose exec contextindex contextindex <command>` |
| Desde el código fuente | El proyecto `src/ContextIndex.Cli` (nombre del ensamblado: `contextindex`) | `dotnet run --project src/ContextIndex.Cli -- <command>` |
| Compilación propia | `dotnet publish src/ContextIndex.Cli -c Release -o <dir>` (dependiente del framework: necesita el entorno de ejecución de ASP.NET Core 11) | `<dir>/contextindex` |

### Como herramienta de .NET {#net-tool}

En los equipos donde esté instalado el SDK de .NET 11 (equipos de desarrollo), la CLI se puede instalar como herramienta de .NET con el comando `contextindex`. Es el
mismo programa que el de `cli/` de los archivos de versión, pero depende del framework: se ejecuta sobre los entornos de ejecución de .NET 11 y ASP.NET Core 11 del SDK, y
`dotnet tool update` lo sustituye.

Cada versión incluye cinco paquetes: `ContextIndex.Cli.<version>.nupkg` (el paquete que debe indicar al instalar) y un paquete por
plataforma, `ContextIndex.Cli.<rid>.<version>.nupkg`, para `win-x64`, `linux-x64`, `linux-arm64` y `osx-arm64`, que contiene únicamente
las bibliotecas nativas de esa plataforma (ONNX Runtime, SQLite). `dotnet tool install` elige el adecuado, así que descargue los cinco (o, al menos, el
primero y el de su plataforma) en una misma carpeta y verifíquelos (`sha256sum -c SHA256SUMS.txt --ignore-missing` y la firma de `SHA256SUMS.txt`,
[Verificar una descarga](../installation/verify-download.md#net-tool)).

| Tarea | Comando |
|---|---|
| Instalar | `dotnet tool install -g ContextIndex.Cli --version 0.9.0-beta.1 --source <folder>` (las versiones preliminares requieren indicar la versión exacta con `--version`) |
| Actualizar | `dotnet tool update -g ContextIndex.Cli --version 0.9.0-beta.2 --source <folder of the new release>` |
| Comprobar | `contextindex --version` |
| Desinstalar | `dotnet tool uninstall -g ContextIndex.Cli` |

Utilice **`--source <folder>`**: instala únicamente a partir de los paquetes descargados, funciona sin conexión y no puede obtener un paquete con el mismo
nombre de otro origen. `--add-source <folder>` también funciona, pero consulta además los orígenes configurados, como nuget.org; los paquetes
no se publican allí. `--tool-path <dir>` en lugar de `-g` instala en una carpeta de su elección.

La herramienta utiliza el mismo directorio de datos que el host web y la CLI del archivo de versión (`--data`, `ContextIndex__DataDirectory` o el valor
predeterminado de la plataforma). Mantenga la herramienta y el host web en la **misma versión**: los comandos habituales y el servidor MCP mediante stdio nunca actualizan un
esquema de base de datos existente y rechazan uno más reciente ([Reglas del esquema](#schema-rules), [Actualización](../installation/upgrading.md)). Otras
plataformas (por ejemplo, `win-arm64` o Alpine/musl) no disponen de un paquete de herramienta; utilice los archivos de versión o compile desde el código fuente.

:::tip[Añádala al PATH]

Los agentes de programación inician `contextindex mcp` por sí mismos. Facilíteles la ruta completa del ejecutable o añada la carpeta `cli` de la
instalación al `PATH`, para que el comando `contextindex` funcione en cualquier intérprete de comandos.

:::

En la imagen de Docker, el script envoltorio ejecuta `dotnet /app/cli/contextindex.dll` con el entorno del contenedor. Allí, el directorio de datos
es `/data` (`ContextIndex__DataDirectory=/data`), por lo que un comando ejecutado en el contenedor trabaja sobre los mismos datos que la aplicación web:

```bash
docker compose exec contextindex contextindex info
docker compose exec contextindex contextindex models download
```

## Uso {#usage}

```text
contextindex <command> [arguments] [--data <data-directory>]
```

### Argumentos y opciones {#arguments-and-options}

El analizador es deliberadamente sencillo y no tiene dependencias:

- La **primera** palabra que no empieza por `--` es el comando; cada palabra posterior que cumpla esa condición es un argumento posicional (por ejemplo,
  los identificadores de proyecto de `index` o las palabras de una consulta de `search`).
- `--name value` y `--name=value` establecen una opción. Una opción es un **indicador** (sin valor) únicamente si es una de las siguientes: `--full`, `--help`,
  `--accept-license`, `--version`, `--status`, `--confirm-backup`, `--skip-backup`, `--management-only`, `--allow-unverified`,
  `--json` y `--no-start`. Cualquier otra opción toma la palabra siguiente como valor, salvo que esa palabra empiece por `--`.
- Si una opción se especifica dos veces, conserva su **último** valor. `--folder` de `projects add` es la excepción: puede repetirse.
- **Las opciones desconocidas son errores.** Cada comando acepta únicamente sus propias opciones (además de `--data` y `--help`). Cualquier otra opción, así como una
  opción sin su valor (`--project` al final, `--data` sin un directorio), detiene el comando antes de que realice ninguna acción y muestra
  el texto de uso con el código de salida `2`:
  <span class="ci-msg">error: Opción desconocida «--projct» para «search». Sus opciones: --project, --mode, --limit.</span>,
  <span class="ci-msg">error: Opción desconocida «--full»: «mcp» no tiene opciones.</span> o
  <span class="ci-msg">error: La opción «--project» necesita un valor.</span> Las versiones anteriores ignoraban las opciones desconocidas, por lo que
  `contextindex index --project shop` indexaba todos los proyectos.
- `--help` (o `-h`) después de un comando también muestra el texto de uso, con el código de salida `0`.
- Las opciones pueden aparecer en cualquier posición, antes o después del comando y de sus argumentos.

| Comando | Sus opciones |
|---|---|
| `mcp`, `reset-password`, `unlock`, `version` | ninguna |
| `index` | `--full` |
| `search` | `--project`, `--mode`, `--limit` |
| `projects` | `--name`, `--schedule`, `--folder` |
| `setup-admin` | `--display-name`, `--email` |
| `models` | `--accept-license` |
| `plugins` | `--allow-unverified` |
| `migrate` | `--status`, `--confirm-backup`, `--skip-backup` |
| `backup` | `--output`, `--management-only` |
| `info` | `--json` |
| `service` | `--web`, `--name`, `--account`, `--user`, `--no-start` |

:::warning[Entrecomille las rutas y las consultas]

Entrecomille los valores que contengan espacios, puntos y comas o caracteres especiales del intérprete de comandos, por ejemplo, `--folder "docs=C:\My docs;kind=documentation"`. En
PowerShell y bash, un `;` sin entrecomillar finaliza el comando.

:::

### Opción global {#global-option}

| Opción | Efecto |
|---|---|
| `--data <dir>` | El directorio de datos para esta invocación. Tiene prioridad sobre `ContextIndex__DataDirectory` y `CONTEXTINDEX_DATA`. |

### Texto de uso {#usage-text}

`contextindex help`, `contextindex --help` y `contextindex -h` muestran el texto de uso que aparece a continuación y terminan con el código de salida `0`.
`contextindex` sin un comando también lo muestra, pero termina con el código de salida `1`. Un comando desconocido muestra
<span class="ci-msg">error: Comando desconocido «&lt;command&gt;».</span> seguido del texto de uso, con el código de salida `2`.

```text
ContextIndex command-line tool

Usage: contextindex <command> [arguments] [--data <data-directory>]

Commands:
  mcp                                   Run the local read-only MCP server on stdio (for coding agents).
  index [project ...] [--full]          Index projects in-process (all enabled projects by default).
  search <query> [--project id] [--mode hybrid|keyword|semantic] [--limit n]
  projects list
  projects add <id> [--name N] [--schedule Manual|Interval|Watch|Inherit]
               --folder name=path[;kind=documentation|code|mixed][;ref=branch][;remote=url][;scope=local|approved][;git=mode]
                                        Repeat --folder for more folders. After name=path the parts may come in any
                                        order: ref= indexes a branch, tag or commit; remote= (with ref=) a mirror of a
                                        remote repository (path empty: name=); git= sets the Git mode explicitly
                                        (Auto|WorkingTree|Ref|RemoteMirror|None).
  projects remove <id>                  Remove a project and its index data (source files are never touched).
  setup-admin [user] [--display-name N] [--email E]   Create the first administrator (password via prompt
                                        or CONTEXTINDEX_ADMIN_PASSWORD).
  reset-password <user>                 Reset a user's password (also unlocks the account).
  unlock <user>                         Clear a sign-in lockout.
  models list|download|verify|delete [model] [--accept-license]
                                        Manage local embedding models (default: multilingual-e5-small). Models with
                                        license terms (EmbeddingGemma: Gemma Terms of Use) need --accept-license.
  plugins list                          List plugin packages with status and publisher verification.
  plugins install <package.cipkg> [--allow-unverified]
                                        Install or update a plugin package (validated and signature-checked like an
                                        upload in the UI; a running server picks it up without a restart). It runs
                                        only after an administrator approved it (Administration > Plugins).
  plugins uninstall <plugin-id>         Revoke, deactivate and remove an installed plugin package.
  migrate [status] [--confirm-backup] [--skip-backup]
                                        Show or apply pending schema migrations of the management database and the
                                        project databases (SQLite: verified backup first; PostgreSQL: back up with
                                        pg_dump, then confirm with --confirm-backup). See docs/UPGRADING.md.
  backup [--output dir] [--management-only]
                                        Verified backup of the SQLite databases, the key ring and database.json.
  backup verify <dir>                   Check a backup against its manifest (hashes, SQLite integrity).
  info [--json]                         Show version, build, runtime, data directory, database and model status as
                                        JSON (the only format; --json may be given explicitly).
  service install|uninstall|status      Run the web host as a Windows service or systemd service ('contextindex service'
                                        shows the options). See docs/DEPLOYMENT.md, "Running as a service".
  version | --version                   Show the version (--version prints only the version number).

Configuration: --data or ContextIndex__DataDirectory; database: ContextIndex__Database__Provider (Sqlite|PostgreSql)
and ContextIndex__Database__ConnectionString.

Exit codes: 0 success; 1 see the command (e.g. a project failed to index); 2 the command could not run (an "error:" line
says why); 3 a server could not be reached or did not answer in time (database server, model download host).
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
| `ContextIndex__Database__ConnectionString` | La base de datos de gestión. Obligatoria para `PostgreSql`; sin ella, la CLI se detiene con <span class="ci-msg">Se requiere una cadena de conexión para PostgreSQL (ContextIndex__Database__ConnectionString).</span> |
| `ContextIndex__Database__Migrations__BackupDirectory` | Dónde se guardan las copias de seguridad de `backup` y las que realiza `migrate` antes de actualizar (valor predeterminado: `<data>/backups`). |
| `ContextIndex__Database__Migrations__LockTimeoutSeconds` | Cuánto tiempo espera `migrate` a otro proceso que esté modificando el esquema (valor predeterminado: `120`). |
| `ContextIndex__DataProtection__CertificatePath`, `ContextIndex__DataProtection__CertificatePassword` | El certificado PFX que cifra el anillo de claves en reposo. Debe ser el mismo que utiliza la aplicación web. |
| `ContextIndex__Plugins__Enabled` | Debe ser `true` para `plugins install`. |
| `ContextIndex__AllowedSourceRoots__0`, `__1`, … | Las rutas raíz de origen permitidas con las que `projects add` contrasta las carpetas. |
| `ContextIndex__Models__DownloadBaseUrl` | Un servidor espejo para `models download`. |
| `CONTEXTINDEX_ADMIN_PASSWORD` | La contraseña para `setup-admin` y `reset-password`, sin solicitarla de forma interactiva. |
| `Logging__LogLevel__ContextIndex` | Una salida de registros más detallada, por ejemplo, `Information` o `Debug` (de forma predeterminada: solo advertencias y errores). |

### El directorio de datos {#the-data-directory}

Se elige en este orden:

1. `--data <dir>`;
2. `ContextIndex__DataDirectory`;
3. `CONTEXTINDEX_DATA`;
4. el valor predeterminado de la plataforma: Windows `%LOCALAPPDATA%\ContextIndex`, macOS `~/Library/Application Support/ContextIndex`, Linux
   `$XDG_DATA_HOME/contextindex` o, en su defecto, `~/.local/share/contextindex`.

El valor predeterminado depende del **usuario** que ejecuta el comando. Si la aplicación web se ejecuta como servicio con otra cuenta, o con un directorio de
datos establecido en su configuración, indique a la CLI el mismo directorio mediante `--data` o `ContextIndex__DataDirectory`. Consulte
[El directorio de datos](../administration/data-directory.md) para conocer el contenido de la carpeta.

### La base de datos {#the-database}

La CLI utiliza la misma base de datos que la aplicación web, elegida en este orden:

1. **Configuración**: se han establecido `ContextIndex__Database__Provider` y/o `ContextIndex__Database__ConnectionString`;
2. **`database.json`** en el directorio de datos: la selección guardada durante la configuración inicial o en *Administración → Base de datos*. Su
   cadena de conexión se cifra con el anillo de claves de `<data>/keys`;
3. **Predeterminado**: SQLite en `<data>/contextindex.db`.

`contextindex info` muestra cuál de las tres opciones se aplica (`databaseSource`: `configuration`, `database.json` o `default`).

:::warning[Misma cuenta, mismas claves]

La CLI descifra `database.json` con el anillo de claves de la instalación. En Windows, las claves se protegen con DPAPI para la **cuenta de
usuario** que las creó (salvo que se haya configurado un certificado): ejecute la CLI con la cuenta del servicio de la aplicación web; de lo contrario,
no se podrá leer el anillo de claves. En Linux y macOS, configure el mismo `ContextIndex__DataProtection__CertificatePath` que para la aplicación
web.

:::

### Reglas del esquema {#schema-rules}

La mayoría de los comandos pueden **crear** una base de datos nueva y vacía, pero nunca **actualizan** una existente. Si la base de datos fue escrita por una
versión anterior, se detienen con <span class="ci-msg">El esquema de la base de datos es anterior a esta versión de ContextIndex (&lt;version&gt;; migraciones
pendientes: &lt;list&gt;). Los comandos habituales nunca actualizan una base de datos existente: ejecute «contextindex migrate» (o inicie el host web)
primero.</span> Todos los comandos rechazan una base de datos de una versión **más reciente**. Solo `migrate` (y la aplicación web) realiza actualizaciones;
`migrate status` y `backup` funcionan con bases de datos antiguas, nuevas y aún sin inicializar. `mcp` nunca crea ni modifica una base de datos. Encontrará más información
en [contextindex migrate](./migrate.md).

## Salida {#output}

- Los resultados se envían a la **salida estándar**: texto sin formato, un elemento por línea, y JSON para `info`.
- Las **advertencias** (líneas que empiezan por `warning: `), los **errores** (`error: `), el progreso (`models download`), las solicitudes de entrada y todos los registros se envían a la
  **salida de error estándar**. Por tanto, al redirigir la salida estándar se capturan únicamente los resultados.
- Nivel de registro: advertencias y errores de forma predeterminada. Más detalle: `Logging__LogLevel__ContextIndex=Information`.
- Los textos están en inglés; la CLI no utiliza los idiomas de la interfaz de usuario.

## Códigos de salida {#exit-codes}

| Código | Significado |
|---|---|
| `0` | Correcto. También: `help`, `--help`, `-h`; una búsqueda sin resultados; `index` cuando todos los proyectos terminaron con el estado *Correcto* o *CompletedWithErrors*. |
| `1` | No se ha indicado ningún comando (se muestra el texto de uso). `index`: al menos un proyecto falló, se canceló o estaba siendo indexado por otro proceso. `models verify`: falta un archivo o su suma de comprobación es incorrecta. `models delete`: el modelo no está instalado. `migrate`: no se ha podido comprobar o actualizar la base de datos de un proyecto. |
| `2` | El comando no se ha podido ejecutar; una línea `error: …` explica el motivo (comando desconocido, opción desconocida u opción sin su valor, argumento ausente, error de validación, usuario o modelo desconocido, migración rechazada, copia de seguridad fallida, otro error de base de datos, un estado de error HTTP de un servidor de descargas, …). `migrate status`: la base de datos es de una versión más reciente. |
| `3` | **No se ha podido conectar con un servidor** o este no ha respondido a tiempo: el servidor de base de datos PostgreSQL o el servidor de descarga de modelos. Una línea `error:` indica con qué no se ha podido conectar y qué debe comprobar, por ejemplo, <span class="ci-msg">error: No se puede conectar con el servidor de base de datos: …. Compruebe que el servidor está en ejecución y es accesible y revise la configuración de conexión (ContextIndex__Database__ConnectionString o database.json en el directorio de datos); después, vuelva a intentarlo.</span> o <span class="ci-msg">error: Error de red: …. Compruebe la conexión de red y la configuración del proxy (HTTPS_PROXY); después, vuelva a intentarlo.</span> Volver a intentarlo más tarde puede ayudar. |
| `service status` | `3`: instalado pero sin ejecutar; `4`: no instalado (consulte [contextindex service](./service.md#exit-codes)). |

Los errores de red ya no terminan en una excepción no controlada con una traza de pila. Los scripts pueden interpretar `0` como éxito, volver a intentarlo con `3` y leer
la salida para cualquier otro código.

## Ejecución junto con la aplicación web {#running-next-to-the-web-app}

- La **indexación** utiliza el mismo bloqueo por proyecto que la aplicación web (un archivo en `<data>/locks`), por lo que un proyecto nunca se indexa mediante dos
  procesos a la vez. `contextindex index` omite los proyectos que la aplicación web está indexando y lo indica.
- Los cambios que la CLI realiza en **proyectos, modelos y plugins** son visibles para la aplicación web en ejecución: un modelo descargado se utiliza en su siguiente
  ejecución de indexación, y un paquete de plugin instalado aparece en *Administración → Plugins* sin necesidad de reiniciar.
- Los **cambios del esquema** se ejecutan de forma secuencial mediante un bloqueo (SQLite: `<database file>.schema.lock`; PostgreSQL: un bloqueo consultivo).
- Con **PostgreSQL**, cada proceso de la CLI tiene sus propias agrupaciones de conexiones. Deje capacidad para ellas en el valor `max_connections` del servidor.
- Los cambios en las cuentas (`unlock`, `reset-password`), las aceptaciones de licencias de modelos y los cambios en los paquetes de plugins se escriben en el registro de auditoría
  con el actor `cli`.

## Páginas relacionadas {#related-pages}

- [Ejecutar ContextIndex desde Visual Studio](developer-guide/visual-studio#contextindexcli-and-the-mcp-stdio-server): ejecución de la CLI
  desde la solución.
- [Conectar un agente de programación](../mcp/connect-a-client.md): configuraciones de cliente para `contextindex mcp`.
- [Referencia de configuración](../administration/configuration-reference.mdx).
- [Actualización](../installation/upgrading.md) y [Copia de seguridad y restauración](../installation/backup-and-restore.md).

---
title: "Actualización"
description: "Actualice ContextIndex a una nueva versión: desde la aplicación o manualmente, la política de migración, las copias de seguridad, el procedimiento para cada tipo de instalación, la transferencia de roles de PostgreSQL en Docker, la reversión, las actualizaciones interrumpidas y todos los mensajes de rechazo."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Una actualización sustituye el **programa** y conserva los **datos**. La nueva versión actualiza el esquema de las bases de datos cuando es necesario,
pero nunca sin una copia de seguridad: las bases de datos SQLite se copian y las copias se verifican automáticamente; en el caso de PostgreSQL, usted debe hacer primero
las copias de seguridad. Nunca se intenta volver a una versión anterior: una versión antigua rechaza una base de datos que haya actualizado una versión más reciente.

## Antes de cada actualización {#before-every-upgrade}

1. **Lea las notas de la versión** (`CHANGELOG.md` en el archivo, o **Notas de la versión** en la navegación de la interfaz) para conocer los pasos manuales.
2. **Consulte qué cambiará:** con la CLI de la **nueva** versión,

   ```bash
   contextindex migrate status
   ```

   ```text
   ContextIndex <version>
   Management database (Sqlite): upgrade required
     applied migrations: <n>, latest known: <migration>
     pending: <migration>, <migration>
   ```

   El estado es uno de los siguientes: `up to date`, `upgrade required`, `new (not initialized)` o `NEWER than this version` (en este caso, el código de salida es
   2: la base de datos pertenece a una versión más reciente). Cuando la base de datos de gestión está actualizada, el comando también enumera las bases de datos
   de proyecto con una versión antigua del esquema de conocimiento.
3. **Haga una copia de seguridad**: `contextindex backup` para SQLite; `pg_dump` para PostgreSQL. Consulte [Copia de seguridad y restauración](./backup-and-restore).

## La política de migración {#the-migration-policy}

Solo dos procesos modifican un esquema: el **host web** al iniciarse y `contextindex migrate`. Todos los demás comandos, así como el servidor MCP
local, se niegan a trabajar con una base de datos cuyo esquema sea antiguo.

| Proceso | Base de datos nueva y vacía | Base de datos existente, esquema antiguo | Base de datos de una versión más reciente |
|---|---|---|---|
| Host web, `AutomaticUpgrade=Safe` (predeterminado) | se crea | SQLite: se actualiza tras verificar una copia de seguridad. PostgreSQL: **se rechaza** con instrucciones | se rechaza |
| Host web, `AutomaticUpgrade=Always` | se crea | se actualiza; PostgreSQL sin copia de seguridad por parte de ContextIndex (responsabilidad suya, se registra) | se rechaza |
| Host web, `AutomaticUpgrade=Never` | se rechaza (ejecute `migrate`) | se rechaza (ejecute `migrate`) | se rechaza |
| `contextindex migrate` | se crea | SQLite: se actualiza tras verificar una copia de seguridad (`--skip-backup` para omitirla). PostgreSQL: requiere `--confirm-backup` | se rechaza |
| Otros comandos de la CLI (`index`, `search`, `projects`, `setup-admin`, `models`, `info`, …) | se crea | **se rechaza** | se rechaza |
| Servidor MCP local (`contextindex mcp`) | **se rechaza** | **se rechaza** | se rechaza |

La clave es `ContextIndex:Database:Migrations:AutomaticUpgrade` (variable de entorno
`ContextIndex__Database__Migrations__AutomaticUpgrade`). Hay otras dos claves en la misma sección: `BackupDirectory` (valor predeterminado:
`<data>/backups`) y `LockTimeoutSeconds` (valor predeterminado: `120`, el tiempo que espera un proceso mientras otro modifica el esquema).

**Cómo se ejecuta una actualización:**

1. Se lee el estado del esquema. Las migraciones que esta versión desconoce (escritas por una más reciente) detienen todos los procesos.
2. Se adquiere un bloqueo (SQLite: un archivo de bloqueo `<database>.schema.lock`; PostgreSQL: un bloqueo consultivo). Los demás procesos esperan.
3. SQLite: se escribe una copia coherente de la base de datos, del anillo de claves y de `database.json` en
   `<backups>/<timestamp>-pre-upgrade-<version>/`, primero como `.partial`, y se le cambia el nombre tras verificarla (comprobación de integridad e historial
   de migraciones). **Sin una copia de seguridad verificada, la actualización no se ejecuta**, tampoco cuando no hay suficiente espacio en disco; el error indica cuánto espacio
   se necesita.
4. Se elimina cualquier bloqueo de migración que haya dejado una actualización anterior cuyo proceso se haya terminado forzosamente.
5. Se aplican las migraciones, cada una en su propia transacción, y se comprueba el resultado.

Las **bases de datos de proyecto** siguen las mismas reglas al abrirse: solo el host web o
`contextindex migrate` pueden actualizar un esquema de conocimiento antiguo (los archivos SQLite, tras copiarlos a `<data>/projects/backups/`; las bases de datos PostgreSQL, solo con `--confirm-backup` o
`AutomaticUpgrade=Always`), cada una en una única transacción. Una base de datos de proyecto de una versión más reciente solo hace que ese proyecto deje de estar disponible; nunca
se modifica.

### Versión 5 del esquema de conocimiento: relaciones con proyectos vinculados {#knowledge-schema-version-5}

La versión 5 del esquema de conocimiento es la actual. Añade la columna `target_project_id` a las relaciones de cada base de datos de proyecto (y de
las tablas de conocimiento compartidas de la base de datos de gestión): los analizadores pueden indicar el proyecto vinculado al que apunta una relación
(API de plugins 1.7, [analizadores](../developer-guide/analyzers#dropped-relations)). La columna queda vacía en las relaciones existentes, que no cambian.

Las bases de datos SQLite de proyecto se actualizan sin copia de seguridad y las de PostgreSQL sin `--confirm-backup`. La base de datos de gestión
recibe una migración (`KnowledgeSchemaV5`) que sigue las [reglas habituales](#the-migration-policy).

### Versión 4 del esquema de conocimiento: búsquedas más rápidas en proyectos grandes {#knowledge-schema-version-4}

La versión 4 del esquema de conocimiento añade a cada base de datos de proyecto (y a las tablas de conocimiento compartidas
de la base de datos de administración) los índices que los proyectos grandes necesitan para búsquedas rápidas:

- `ix_kn_entities_name_rank` (SQLite y PostgreSQL): las búsquedas de entidades por nombre (`find_entities`, la búsqueda de entidades de la
  API, la CLI y el chat) comparan y clasifican sus candidatos en el índice y solo leen las entidades que devuelven. En un proyecto con
  900.000 entidades, una búsqueda ya no lee todas las entidades.
- `ix_kn_chunks_document_hash` (SQLite): una búsqueda semántica o híbrida con filtros de documento (tipos, prefijo de ruta, rama) encuentra
  los fragmentos que los cumplen sin leer su texto.
- `ix_kn_entities_name_trgm` (PostgreSQL, donde se puede crear la extensión `pg_trgm`, uno de los módulos contrib estándar de PostgreSQL):
  las búsquedas de subcadenas en nombres de entidad usan un índice de trigramas. Sin la extensión, o sin permiso para crearla, el paso se
  completa igualmente y las búsquedas por nombre recorren los nombres como antes.

El paso **solo añade índices** y no modifica datos: las bases de datos SQLite se actualizan sin copia de seguridad y las bases de datos de
proyecto PostgreSQL sin `--confirm-backup` (también con el valor predeterminado `AutomaticUpgrade=Safe`). Los índices se crean una sola
vez, cuando la nueva versión abre una base de datos de proyecto: segundos en proyectos pequeños, alrededor de un minuto en un proyecto
con 500.000 fragmentos. Hasta que una base de datos se actualiza (el servidor MCP stdio nunca actualiza), las búsquedas funcionan como
antes, solo que más despacio.

### Versión 3 del esquema de conocimiento: estadísticas de proyecto más rápidas {#knowledge-schema-version-3}

La versión 3 del esquema de conocimiento añade dos índices a cada base de datos de proyecto (y a las tablas de conocimiento
compartidas de la base de datos de administración), y las estadísticas de los proyectos (documentos por tipo con su tamaño, relaciones por
certeza) se leen de ellos en lugar de las filas de las tablas: en un proyecto con un millón de relaciones, la página *Indexación*, la vista
general y las listas de proyectos ya no esperan decenas de segundos por estos recuentos.

- El paso **solo añade índices** y no modifica datos: las bases de datos SQLite se actualizan sin copia de seguridad y las bases de datos de
  proyecto PostgreSQL sin `--confirm-backup` (también con el valor predeterminado `AutomaticUpgrade=Safe`).
- Los índices se crean una sola vez, cuando la nueva versión abre una base de datos de proyecto: segundos en proyectos pequeños, alrededor
  de medio minuto en un proyecto con un millón de relaciones. Mientras tanto, las búsquedas y las estadísticas de ese proyecto esperan.

### Versión 2 del esquema de conocimiento: búsqueda por palabras clave en PostgreSQL {#knowledge-schema-version-2}

La versión 2 del esquema de conocimiento solo modifica las bases de datos de proyecto **PostgreSQL** (y las tablas de conocimiento compartidas de una
base de datos de gestión PostgreSQL): la búsqueda por palabras clave ahora tokeniza y clasifica los resultados exactamente igual que SQLite (tokens de FTS5 y BM25); consulte
[Búsqueda por palabras clave en PostgreSQL](../administration/database#keyword-search-on-postgresql).

- **PostgreSQL** necesita la actualización confirmada habitual: haga una copia de seguridad y después ejecute `contextindex migrate --confirm-backup` (o utilice
  `AutomaticUpgrade=Always`), como se explica [más abajo](#postgresql-direct-installation-or-server). Hasta entonces, el host web rechaza las bases de datos
  antiguas y la versión anterior sigue funcionando.
- Este paso solo **añade dos columnas**, por lo que es rápido y no mantiene un bloqueo prolongado. Después, el servidor rellena los fragmentos existentes en
  segundo plano, 1000 por transacción, y crea el nuevo índice de forma concurrente. La búsqueda funciona durante todo el proceso: la búsqueda por palabras clave sigue utilizando la
  columna anterior hasta que finaliza el relleno. Si se interrumpe el relleno, se reanuda con los fragmentos que sigan vacíos.
- Las bases de datos **SQLite** registran la versión 2 sin ningún cambio y sin una copia de seguridad.
- No se necesita ninguna extensión aparte de pgvector.

### Cambios en los analizadores: Tree-sitter {#tree-sitter-re-analysis}

Una actualización con una nueva versión de un analizador vuelve a analizar los archivos de ese analizador en la siguiente ejecución de un proyecto (la versión del analizador
forma parte de la huella de cada documento); no hay que hacer nada manualmente y las claves de las entidades siguen siendo las mismas, por lo que los enlaces, las búsquedas guardadas y los clientes MCP
siguen funcionando.

- **Tree-sitter (primera versión):** los archivos TypeScript, JavaScript, Python, Java y Go se analizan con árboles sintácticos y sus llamadas se
  añaden al grafo ([Analizadores: Tree-sitter](../developer-guide/analyzers#tree-sitter)). La siguiente ejecución vuelve a analizar estos archivos
  y crea el grafo de llamadas de cada carpeta de origen; desaparecen las funciones locales que se habían identificado erróneamente a nivel de archivo. No se vuelve a analizar
  nada más.
- **Tree-sitter para todos los lenguajes** (analizadores `tree-sitter` y `tree-sitter-calls` 1.1.0, analizador estructural `code` 1.1.0): Rust,
  PHP, Ruby, C, C++, Scala, los scripts de shell y los scripts de los componentes Vue y Svelte también se analizan con árboles sintácticos, y
  Haskell (`.hs`) y Julia (`.jl`) se incorporan como nuevos lenguajes. La siguiente ejecución de un proyecto vuelve a analizar todos los archivos de código, incluidos los de los
  lenguajes que mantienen el análisis estructural (Kotlin, Swift, PowerShell, Lua, ...: correcciones de genéricos anidados y anotaciones); los archivos de configuración,
  la documentación, C#, SQL y Dart conservan su huella. Desaparecen las declaraciones que solo se habían encontrado por errores en los patrones de línea (dentro de
  cadenas, funciones locales) y aparecen métodos que los patrones no habían detectado. La revisión 5 de los valores predeterminados añade `.hs` y `.jl` una sola vez a las extensiones de código
  almacenadas (una lista que un administrador haya guardado con esta versión no se vuelve a modificar), por lo que la siguiente ejecución de una carpeta de código también
  indexa sus archivos Haskell y Julia. Los archivos de versión aumentan aproximadamente entre 4 y 5 MB comprimidos por plataforma debido a las nueve gramáticas nuevas.
- **Para conservar el análisis anterior**, establezca `CONTEXTINDEX_TREE_SITTER=0` para el host web y la CLI (la siguiente ejecución volverá a analizar estos
  archivos una vez más, de forma estructural). *Administración → Plugins → Lenguajes compatibles* muestra el nivel que se aplica
  ([Plugins](../administration/plugins#supported-languages)).

## Desde la aplicación {#from-the-application}

Una instalación directa (un archivo comprimido de versión extraído, como servicio de Windows, servicio systemd, demonio o agente launchd, o en una consola) puede
instalar por sí misma una versión más reciente: **Administración → Actualizaciones**, <span class="ci-ui" data-key="UpdInstButton">Instalar actualización</span> y, después,
<span class="ci-ui" data-key="UpdInstRestart">Reiniciar e instalar</span> (o `contextindex updates install <version>` y `contextindex updates install-restart`).
Sigue las mismas reglas que el procedimiento manual que se describe a continuación, de forma automatizada:

| Paso manual | Instalación desde la aplicación |
|---|---|
| Verificar la descarga | SHA-256 con `SHA256SUMS.txt` y con el resumen de GitHub; después, un inicio de prueba de los dos programas nuevos en este equipo. |
| Instalar junto a la versión anterior, nunca sobre ella | Se extrae en `<folder>.update-<version>` junto a la instalación (estructura con enlace de Linux/macOS: `contextindex-<version>-<rid>` y el enlace `current`). |
| Hacer una copia de seguridad | La nueva versión hace una copia de seguridad (verificada) de SQLite antes de actualizarla; PostgreSQL necesita su `pg_dump` y la confirmación <span class="ci-ui" data-key="UpdInstConfirmBackup">He hecho una copia de seguridad de todas las bases de datos PostgreSQL (pg_dump)</span>. |
| Detener, apuntar el servicio a la nueva carpeta, iniciar | Un solo reinicio: las carpetas se intercambian mientras no se ejecuta ningún proceso de ContextIndex (Windows: un script auxiliar de PowerShell después de que termine el proceso); el gestor de servicios (código de salida 75) o ContextIndex inicia la nueva versión. |
| Conservar la carpeta anterior como vía de retorno | Se conserva como `<folder>.previous-<version>`; **reversión automática** cuando la nueva versión no se inicia, incluida la base de datos SQLite que actualizó. |

Lo que necesita y lo que nunca hace por sí misma: la cuenta del servidor debe poder crear carpetas y cambiarles el nombre junto a la
instalación, y el gestor de servicios debe reiniciar el proceso. La unidad systemd reforzada predeterminada mantiene `/opt` en solo lectura y un servicio de
Windows en `C:\Program Files` no puede escribir allí, por lo que la página explica lo que falta y muestra los comandos que puede ejecutar un administrador,
o los comandos manuales que se indican a continuación. ContextIndex nunca modifica por sí mismo los permisos ni los servicios. Detalles, todos los estados y
mensajes: [Actualizaciones: Instalación de una actualización](../administration/updates#installing-an-update).

Los contenedores nunca se actualizan desde la aplicación: consulte [Docker](#docker) más abajo.

## Paquetes de instalación (MSI, pkg, deb, rpm) {#installer-packages}

Los archivos del programa de una instalación hecha con un paquete de instalación pertenecen al gestor de paquetes. El actualizador de la aplicación
no los sustituye: **Administración → Actualizaciones** muestra el comando en su lugar ([Actualizaciones](../administration/updates)).

**1. Copia de seguridad.** El paquete nunca modifica el directorio de datos del servicio, pero una copia de seguridad es su camino de vuelta
([Copia de seguridad y restauración](./backup-and-restore)).

**2. Descargue** el paquete de la nueva versión y compruébelo ([Verificar una descarga](./verify-download)).

**3. Instálelo** con el mismo comando que en la primera instalación:

```powershell
# Windows (elevated PowerShell)
msiexec /i contextindex-0.9.0-beta.4-win-x64.msi
```

```bash
# macOS
sudo installer -pkg contextindex-0.9.0-beta.4-osx-arm64.pkg -target /
# Debian, Ubuntu
sudo apt install ./contextindex-0.9.0-beta.4-linux-x64.deb
# Fedora, RHEL and compatible
sudo dnf install ./contextindex-0.9.0-beta.4-linux-x64.rpm
```

El instalador sustituye el programa y vuelve a iniciar el servicio (un servicio que haya detenido sigue detenido en Debian, Ubuntu y sistemas RPM). En la
versión del paquete de los sistemas Debian y RPM, una versión preliminar como `0.9.0-beta.4` se escribe `0.9.0~beta.4`; el paquete de Windows la convierte en `0.9.201`.

**4. Compruebe.** El nuevo host web actualiza las bases de datos al iniciarse ([la política de migración](#the-migration-policy)); `contextindex migrate status`
muestra antes el estado.

Un paquete más antiguo es una degradación: el MSI la rechaza, y una versión anterior rechaza una base de datos que una versión más reciente ha actualizado
(restaure antes la copia de seguridad, véase [Reversión](#rollback)).

## Instalación directa con SQLite {#direct-installation-with-sqlite}

Esta es la instalación local predeterminada (Windows, Linux, macOS).

1. **Detenga** ContextIndex: el host web y cualquier comando `contextindex` o servidor MCP que utilice el mismo directorio de datos (cierre la sesión
   de su agente de programación).
2. **Haga una copia de seguridad** (recomendado; el host web también crea su propia copia de seguridad previa a la actualización): `contextindex backup`.
3. **Instale la nueva versión junto a la anterior**: extraiga el archivo en una carpeta nueva. Nunca lo extraiga sobre la instalación
   en ejecución.
4. **Haga que todo apunte a la nueva carpeta**: la tarea programada, el servicio de Windows (`sc.exe config ContextIndex binPath= …`, consulte
   [Ejecución como servicio](../administration/running-as-a-service.md#windows-service)), el enlace `current` de la unidad de systemd o el agente de inicio; la entrada de `PATH` o el enlace simbólico de la
   CLI; el comando en la configuración de su cliente MCP. Si utiliza la CLI como una [herramienta de .NET](../cli/index.md#net-tool), actualícela a la
   misma versión a partir de los paquetes de la nueva versión (descargados en una carpeta propia):
   `dotnet tool update -g ContextIndex.Cli --version <new version> --source <folder>`. La herramienta y el host web deben tener la misma versión:
   una CLI más antigua o más reciente rechaza la base de datos.
5. **Inicie el nuevo host web.** Crea copias de seguridad, las verifica, actualiza las bases de datos y lo registra:

   ```text
   info: ContextIndex.Infrastructure.Persistence.SchemaMigrator[0]
         Verified pre-upgrade backup: <data>/backups/<yyyyMMddTHHmmssZ>-pre-upgrade-<version>
   info: ContextIndex.Infrastructure.Persistence.SchemaMigrator[0]
         Applying <n> database migration(s): <migration>, …
   ```

   También puede ejecutar primero `contextindex migrate` con la nueva CLI y después iniciar el host.
6. Conserve la carpeta anterior hasta estar seguro; le permite volver atrás (consulte [Reversión](#rollback)).

En Linux, con la estructura de la [instalación como servidor](./linux#3-install-as-a-server-systemd-system-service):

```bash
sudo tar -xzf contextindex-<new>-linux-x64.tar.gz -C /opt/contextindex
sudo systemctl stop contextindex
sudo -u contextindex /opt/contextindex/current/cli/contextindex --data /var/lib/contextindex backup
sudo ln -sfn /opt/contextindex/contextindex-<new>-linux-x64 /opt/contextindex/current
sudo systemctl start contextindex
sudo journalctl -u contextindex -f
```

## PostgreSQL: instalación directa o servidor {#postgresql-direct-installation-or-server}

ContextIndex no puede hacer copias de seguridad de PostgreSQL. Por tanto, el host web **no** actualiza una base de datos PostgreSQL de forma predeterminada; se niega a iniciarse
y le indica qué debe hacer, mientras la versión anterior sigue funcionando con la base de datos sin modificar.

1. **Detenga todos los procesos de ContextIndex** que utilicen la base de datos.
2. **Haga una copia de seguridad** de la base de datos de gestión y de cada base de datos de proyecto. Sus nombres aparecen en Administración → Conexiones de base de datos
   → Bases de datos de proyecto, o bien:

   ```bash
   psql -U contextindex -d postgres -Atc "select datname from pg_database where datname like 'ci_%'"
   pg_dump -U contextindex -Fc -f contextindex.dump contextindex
   pg_dump -U contextindex -Fc -f ci_orders_3f2a9c1b07.dump ci_orders_3f2a9c1b07     # once per project database
   ```

   Haga también una copia de seguridad del anillo de claves y de `database.json`: `contextindex backup --management-only` copia ambos e indica que los datos de PostgreSQL
   no se incluyen.
3. **Actualice** con la CLI de la nueva versión:

   ```bash
   contextindex migrate --confirm-backup
   ```

4. **Inicie** el nuevo host web.

Para las bases de datos gestionadas con recuperación a un punto en el tiempo, puede establecer `ContextIndex__Database__Migrations__AutomaticUpgrade=Always` en lugar de realizar el paso 3.

### Varias instancias u orquestadores {#several-instances-or-orchestrators}

- Ejecute la migración **una sola vez**, como un paso independiente antes de desplegar los nuevos hosts web (por ejemplo, un trabajo de Kubernetes o un paso del despliegue
  con la nueva imagen que ejecute `contextindex migrate --confirm-backup`), y establezca `AutomaticUpgrade=Never` en los hosts web.
- Durante una actualización gradual, las instancias antiguas y nuevas comparten brevemente la base de datos. Si la migración de una versión no es compatible con versiones anteriores,
  sus notas de la versión lo indican; en ese caso, detenga todas las instancias antiguas antes de migrar.
- **Volver a una imagen anterior no revierte la base de datos.** Restaure la copia de seguridad y después inicie la versión anterior.

## Docker {#docker}

La imagen es la versión: actualice descargando la nueva etiqueta y volviendo a crear el contenedor (los volúmenes se conservan). ContextIndex nunca
modifica los archivos dentro de un contenedor: se perderían al volver a crear el contenedor y la imagen anterior volvería a ejecutarse sin que nadie lo
notara. La página **Actualizaciones** muestra estos comandos para su versión con un botón de copia. Nunca vuelva a crear el contenedor con una etiqueta
**anterior** después de una actualización: la versión anterior rechaza la base de datos actualizada; restaure primero la copia de seguridad realizada antes
de la actualización ([Reversión](#rollback)).

### SQLite (`compose.release.yaml`) {#sqlite-composereleaseyaml}

```bash
docker compose -f compose.release.yaml exec contextindex contextindex backup   # optional manual backup into the data volume
# set CONTEXTINDEX_VERSION in .env to the new version (an explicit version, never "latest")
docker compose -f compose.release.yaml pull
docker compose -f compose.release.yaml up -d                                   # recreates the container; the volumes are kept
docker compose -f compose.release.yaml logs contextindex                       # shows the backup and the applied migrations
```

### PostgreSQL (`compose.release.yaml` + `compose.release.postgres.yaml`) {#postgresql-composereleaseyaml--composereleasepostgresyaml}

```bash
F="-f compose.release.yaml -f compose.release.postgres.yaml"
docker compose $F stop contextindex
# back up every database (the superuser is postgres on volumes created with the current files, contextindex on older ones)
docker compose $F exec -T postgres psql -U postgres -d postgres -Atc "select datname from pg_database where datname = 'contextindex' or datname like 'ci_%'"
docker compose $F exec -T postgres pg_dump -U postgres -Fc contextindex > contextindex-pre-upgrade.dump   # repeat for every ci_* database
# set CONTEXTINDEX_VERSION in .env to the new version
docker compose $F pull
docker compose $F run --rm --entrypoint contextindex contextindex migrate --confirm-backup
docker compose $F up -d
```

Guarde los volcados fuera de los volúmenes de Docker.

### Docker sin Compose {#docker-run}

Un contenedor iniciado con `docker run` ([Inicio rápido](./docker#quick-start)) se vuelve a crear con la nueva etiqueta y las **mismas** opciones que antes (puertos, volúmenes, entorno); solo cambia la etiqueta:

```bash
docker pull ghcr.io/context-index/contextindex:<version>
docker exec contextindex contextindex backup                # optional manual backup into the data volume
docker stop contextindex && docker rm contextindex          # the volumes are kept
# start it again with the SAME options as before (ports, volumes, environment), only the tag changes
docker run -d --name contextindex --restart unless-stopped -p 127.0.0.1:5184:8080 \
  -v contextindex-data:/data -v contextindex-models:/data/models --read-only --tmpfs /tmp \
  ghcr.io/context-index/contextindex:<version>
docker logs -f contextindex                                 # shows the backup and the applied migrations
```

### PostgreSQL en Docker: cambiar a un rol dedicado para la aplicación {#postgresql-in-docker-switch-to-a-dedicated-application-role}

Los archivos complementarios actuales de Compose crean un **rol dedicado para la aplicación** cuando se inicializa un volumen de PostgreSQL (consulte
[Docker](./docker#what-the-init-script-creates)): ContextIndex se conecta como `contextindex` con `CREATEDB`, pero sin privilegios de superusuario,
y el superusuario `postgres` tiene su propia contraseña (`CONTEXTINDEX_DB_SUPERUSER_PASSWORD`).

Los volúmenes creados **antes** de este cambio siguen funcionando, pero en ellos ContextIndex sigue conectándose como el superusuario `contextindex` (el
superusuario inicial de la imagen; PostgreSQL no permite retirarle el privilegio de superusuario y los scripts de inicialización nunca se ejecutan en un volumen existente). En ese caso, la
comprobación <span class="ci-ui" data-key="CheckCreateDatabase">Privilegio de creación de bases de datos</span> de la conexión guardada muestra
<span class="ci-ui">'contextindex' es un superusuario (un rol con solo CREATEDB es suficiente y más seguro).</span> Para cambiar un volumen de este tipo a un
rol independiente para la aplicación, por ejemplo `contextindex_app`:

```bash
F="-f compose.release.yaml -f compose.release.postgres.yaml"     # from source: F="-f compose.yaml -f compose.postgres.yaml"
docker compose $F stop contextindex
# 1. Back up every database first (pg_dump as above, with -U contextindex).
# 2. The application role (a new, different password) and pgvector in template1, as the existing superuser:
docker compose $F exec -T -e APP_PASSWORD='<new application password>' postgres psql -U contextindex -d postgres -v ON_ERROR_STOP=1 <<'SQL'
\getenv app_password APP_PASSWORD
CREATE ROLE contextindex_app LOGIN CREATEDB NOSUPERUSER NOCREATEROLE NOREPLICATION NOBYPASSRLS PASSWORD :'app_password';
\connect template1
CREATE EXTENSION IF NOT EXISTS vector;
SQL
# 3. Hand the management database and every project database (ci_*) to it, with everything ContextIndex created in them.
#    With a runtime role in the saved PostgreSQL connection add: -v runtime_user=<runtime role>
for db in $(docker compose $F exec -T postgres psql -U contextindex -d postgres -Atc "SELECT datname FROM pg_database WHERE datname = 'contextindex' OR datname LIKE 'ci\_%'"); do
  docker compose $F exec -T postgres psql -U contextindex -d "$db" -v ON_ERROR_STOP=1 -v new_owner=contextindex_app < docker/postgres/transfer-ownership.sql
done
```

Después:

1. Establezca en `.env`: `CONTEXTINDEX_DB_USER=contextindex_app`, `CONTEXTINDEX_DB_PASSWORD=<new application password>` y
   `CONTEXTINDEX_DB_SUPERUSER_PASSWORD=<the previous CONTEXTINDEX_DB_PASSWORD>` (el superusuario `contextindex` conserva su contraseña; la
   variable solo se lee cuando se inicializa un volumen).
2. Inicie de nuevo: `docker compose $F up -d`.
3. Edite la conexión PostgreSQL guardada (**Administración → Conexiones de base de datos**): <span class="ci-ui" data-key="ProvisioningUser">Usuario de aprovisionamiento</span>
   `contextindex_app` con la nueva contraseña y, a continuación, <span class="ci-ui" data-key="RetestConnection">Volver a probar la conexión guardada</span>. Todas las comprobaciones se superan y la
   nota sobre el superusuario desaparece.
4. Si lo desea, cambie la contraseña del superusuario (`ALTER ROLE contextindex PASSWORD '…'`), ya que ContextIndex la conocía hasta ahora.

`docker/postgres/transfer-ownership.sql` transfiere la propiedad de la base de datos, sus tablas, vistas, secuencias, funciones, tipos y esquemas (no la de los
objetos de extensiones como pgvector) y puede volver a ejecutarse de forma segura.

## Reversión {#rollback}

Una reversión restaura el estado anterior a la actualización; se pierden los cambios realizados después de la actualización. La versión anterior rechaza una base de datos
actualizada (<span class="ci-msg">The management database was upgraded by a newer ContextIndex version: …</span>), por lo que primero hay que restaurar la copia
de seguridad.

**SQLite (instalación directa o Docker):** detenga todos los procesos y después restaure desde la carpeta de la copia de seguridad
(`<data>/backups/<timestamp>-pre-upgrade-<version>`):

```bash
contextindex backup verify <backup-folder>          # hashes and SQLite integrity; works with the new or the old version
cp <backup-folder>/management/contextindex.db <data>/contextindex.db
rm -f <data>/contextindex.db-wal <data>/contextindex.db-shm
cp -r <backup-folder>/keys/. <data>/keys/            # only if the key ring changed or was lost
cp <backup-folder>/database.json <data>/             # if present
# project databases from a manual backup: cp <backup-folder>/projects/*.db <data>/projects/ (and remove their -wal/-shm files)
```

Las bases de datos de proyecto actualizadas posteriormente tienen sus propias copias en `<data>/projects/backups/<name>.v<version>.<timestamp>.db`. A continuación, inicie la
versión anterior (Docker: vuelva a establecer el valor anterior de `CONTEXTINDEX_VERSION` y ejecute `docker compose up -d`).

**PostgreSQL:** detenga todos los procesos, restaure los volcados (`pg_restore --clean --if-exists -d contextindex contextindex.dump`, y del mismo modo para
cada base de datos de proyecto), restaure `keys/` y `database.json` si es necesario y después inicie la versión anterior.

## Actualizaciones interrumpidas {#interrupted-upgrades}

| Interrupción | Estado | Qué hacer |
|---|---|---|
| Durante la copia de seguridad | Una carpeta `<name>.partial` en la carpeta de copias de seguridad; la base de datos permanece intacta | Inicie de nuevo; elimine la carpeta `.partial`. |
| Después de la copia de seguridad, durante la migración | Cada migración es una transacción: la base de datos se encuentra en la última migración completada | Inicie de nuevo; el bloqueo de migración obsoleto se elimina automáticamente y se crea una nueva copia de seguridad. |
| Durante la actualización de una base de datos de proyecto | La transacción se ha revertido: la versión anterior permanece intacta | Inicie de nuevo. |
| El proceso se terminó forzosamente mientras mantenía el bloqueo del esquema | El sistema operativo o el servidor libera el bloqueo | Inicie de nuevo. |

## Mensajes {#messages}

| Mensaje | Quién lo muestra | Solución |
|---|---|---|
| <span class="ci-msg">The PostgreSQL management database needs an upgrade to this ContextIndex version (…; pending migrations: …). ContextIndex cannot back up PostgreSQL itself: back up the database (pg_dump -Fc), then run 'contextindex migrate --confirm-backup' (Docker: docker compose run --rm --entrypoint contextindex contextindex migrate --confirm-backup), or set ContextIndex:Database:Migrations:AutomaticUpgrade=Always if backups are guaranteed otherwise. The previous version keeps working with the unchanged database.</span> | Host web al iniciarse | [Procedimiento para PostgreSQL](#postgresql-direct-installation-or-server) |
| <span class="ci-msg">Pending migrations: …. ContextIndex cannot back up PostgreSQL databases. Back up the management database and the project databases (pg_dump -Fc), then repeat with --confirm-backup.</span> | `contextindex migrate` | Haga una copia de seguridad y después añada `--confirm-backup`. |
| <span class="ci-msg">The database schema is older than this ContextIndex version (…; pending migrations: …). Ordinary commands never upgrade an existing database: run 'contextindex migrate' (or start the web host) first.</span> | Otros comandos de la CLI | Ejecute `contextindex migrate` o inicie el host web una vez. |
| <span class="ci-msg">The database schema is older than this ContextIndex version (…; pending migrations: …). The stdio MCP server never upgrades databases: start the web host or run 'contextindex migrate'.</span> | Servidor MCP local | Lo habitual: el agente sigue iniciando la **nueva** CLI mientras se ejecuta el host web de la versión anterior, o al revés. Inicie el nuevo host web una vez. |
| <span class="ci-msg">ContextIndex is not initialized in this data directory/database. Start the web host once or run 'contextindex migrate'; the stdio MCP server never creates or changes a database.</span> | Servidor MCP local | El servidor MCP utiliza un directorio de datos distinto al del host web (establezca `ContextIndex__DataDirectory` en la configuración de MCP), o ContextIndex nunca se ha iniciado. |
| <span class="ci-msg">The database schema needs an upgrade (pending migrations: …), and automatic migrations are disabled (ContextIndex:Database:Migrations:AutomaticUpgrade=Never). Run 'contextindex migrate' first.</span> | Host web con `AutomaticUpgrade=Never` | Ejecute `contextindex migrate`. |
| <span class="ci-msg">The management database was upgraded by a newer ContextIndex version: it contains migrations this version (…) does not know (…). Downgrading is not supported. Install the newer version again, or restore the backup made before the upgrade (see docs/UPGRADING.md, 'Rollback').</span> | Todos los procesos de una versión anterior | Utilice la versión más reciente o [revierta la actualización](#rollback). |
| <span class="ci-msg">The configured database contains tables but no ContextIndex migration history. Use an empty database or the database of a ContextIndex installation.</span> | Todos los procesos | La conexión apunta a una base de datos de otra aplicación. Utilice una base de datos vacía. |
| `error: project '…' (…): …` y `… project database(s) could not be checked or upgraded; the projects stay unavailable until this is fixed.` | `contextindex migrate` | Se han producido errores en las bases de datos de proyecto indicadas (inaccesibles, más recientes, no válidas): consulte el mensaje de cada una. |

## Notas de la versión sobre el cambio del entorno de ejecución {#release-notes-of-the-runtime-change}

ContextIndex se ejecuta en **.NET 11** (antes se ejecutaba en .NET 10). Los archivos de versión contienen el entorno de ejecución, por lo que nada cambia en su
equipo. La imagen del contenedor ha pasado de Ubuntu 24.04 a Ubuntu 26.04 (`mcr.microsoft.com/dotnet/aspnet:11.0`) y sigue ejecutándose con el UID
1654 en el puerto 8080 con `/data`; los volúmenes y los archivos `.env` no necesitan cambios. Para compilar a partir del código fuente se necesita el SDK de .NET 11.

## Páginas relacionadas {#related-pages}

- [Copia de seguridad y restauración](./backup-and-restore)
- [contextindex migrate](../cli/migrate) y [contextindex backup](../cli/backup)
- [Actualizaciones](../administration/updates): la comprobación de actualizaciones en la interfaz

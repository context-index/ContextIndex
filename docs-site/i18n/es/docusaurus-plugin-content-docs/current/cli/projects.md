---
title: "contextindex projects"
description: "Cree, muestre, actualice y quite proyectos desde la línea de comandos: la especificación de carpetas y la detección de su tipo, las carpetas, los enlaces, las programaciones, los mensajes de validación y los ejemplos."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

`contextindex projects` permite gestionar proyectos sin la aplicación web: para configuraciones mediante scripts, contenedores y servidores sin navegador. Dispone
de todas las opciones de configuración de las páginas de proyectos: nombre, descripción, programación, estado de habilitación, carpetas con sus reglas de archivos, enlaces, el modelo
de embeddings y la base de datos del proyecto. En modo local trabaja sobre el directorio de datos (una aplicación web en ejecución recibe el aviso del cambio de inmediato); con
`--server` utiliza la API HTTP ([Modo remoto](./remote-mode.md)).

```text
contextindex projects list | show <id> | stats <id>
contextindex projects add <id> [--name <name>] [--description <text>] [--schedule Manual|Interval|Watch|Inherit] [--interval-minutes <n>]
                         [--folder <spec> ...] [--storage sqlite|postgresql|shared] [--embedding-model <id>] [--index]
contextindex projects update <id> [--name …] [--description …] [--schedule …] [--interval-minutes …] [--enabled true|false]
                         [--embedding-profile <id>|default] [--embedding-model <id>]
contextindex projects enable <id> | disable <id> | remove <id>
contextindex projects folders list|add|update|remove …    contextindex projects links list|add|remove …
contextindex projects git <id> | structure <id>            contextindex projects embedding … | storage …   (remote)
```

`contextindex projects` sin subcomando equivale a `projects list`. Todos los subcomandos con sus opciones:
[referencia de comandos](./reference.mdx#projects).

## projects list {#projects-list}

Muestra todos los proyectos con sus carpetas:

```text
shop  Shop system  (enabled, Inherit)
    - docs: /srv/sources/shop-system [Mixed, git Auto]
    - mirror:  [Mixed, git RemoteMirror main, remote https://git.example.org/platform.git]
```

Línea 1: id, nombre, `enabled` o `disabled`, y la programación (`Inherit`, `Manual`, `Interval` o `Watch`). Cada carpeta: nombre, ruta,
tipo (`Documentation`, `Code`, `Mixed`), modo Git (`Auto`, `WorkingTree`, `Ref`, `RemoteMirror`, `None`), la referencia si se ha establecido
y, en el caso de una réplica remota, su URL remota. Sin proyectos: sin salida, código de salida `0`.

## projects add {#projects-add}

Crea un proyecto en el almacenamiento de proyectos predeterminado de la instalación (*Administración → Base de datos*).

| Argumento / opción | Valor predeterminado | Efecto |
|---|---|---|
| `<id>` | obligatorio | El id del proyecto: de 1 a 63 letras minúsculas, dígitos, `-` o `_`, empezando por una letra o un dígito. Las mayúsculas se convierten en minúsculas (`Shop` pasa a ser `shop`). No se puede cambiar más adelante. |
| `--name <name>` | el id | El nombre para mostrar, de 1 a 120 caracteres. |
| `--schedule <mode>` | `Inherit` | `Inherit` (la programación predeterminada de la configuración), `Manual`, `Interval` o `Watch`. No distingue entre mayúsculas y minúsculas; un valor desconocido se convierte en `Inherit` sin mostrar ningún mensaje. Con `Interval`, el intervalo es el intervalo predeterminado de la configuración; cámbielo en la aplicación web. |
| `--folder <spec>` | ninguna | Una carpeta de origen; repita la opción para añadir más carpetas (64 como máximo). Puede crear un proyecto sin carpetas y completarlo en la aplicación web. |

### La especificación de carpetas {#the-folder-specification}

```text
name=path[;kind=documentation|code|mixed][;ref=branch][;remote=url][;scope=local|approved][;git=mode]
```

| Parte | Valor predeterminado | Significado |
|---|---|---|
| `name=path` | obligatoria, en primer lugar | El nombre de la carpeta (de 1 a 63 letras minúsculas, dígitos, `-` o `_`, único en el proyecto; las mayúsculas se convierten en minúsculas) y su ruta **absoluta** tal como la ve este equipo (o el contenedor). Para una réplica remota, deje la ruta vacía: `mirror=`. |
| `kind=` | según los archivos, véase más abajo | `documentation`, `code` o `mixed`. |
| `ref=` | – | Una rama, una etiqueta o un commit: indexa esa referencia a partir de los objetos de Git (modo Git `Ref`), nunca el árbol de trabajo. |
| `remote=` | – | Una URL de repositorio remoto (`https://`, `ssh://` o `git@host:path`, sin credenciales): ContextIndex mantiene una réplica privada en el directorio de datos e indexa la referencia (modo Git `RemoteMirror`). Requiere un `ref=` (antes o después). |
| `scope=` | `local` | `local` o `approved`. Los orígenes aprobados son los que obtienen los agentes con `approvedOnly=true`. |
| `git=` | derivado, véase más abajo | El modo Git indicado explícitamente: `Auto`, `WorkingTree`, `Ref`, `RemoteMirror` o `None` (sistema de archivos simple incluso dentro de un repositorio). |

Las partes se separan con `;`, se eliminan los espacios que las rodean y los valores no distinguen entre mayúsculas y minúsculas (excepto los nombres, las rutas, las referencias y las
URL). `name=path` va en primer lugar; **las demás partes pueden aparecer en cualquier orden**, cada una como máximo una vez. El modo Git se determina a partir de las partes, no
de su orden:

1. `git=` si se proporciona;
2. en caso contrario, `RemoteMirror` si hay un `remote=`;
3. en caso contrario, `Ref` si hay un `ref=`;
4. en caso contrario, `Auto`.

Por tanto, `ref=main;remote=<url>` y `remote=<url>;ref=main` corresponden a la misma réplica remota. (Las versiones anteriores aplicaban las partes de izquierda a
derecha, y el último de `ref=` y `remote=` determinaba el modo). Los patrones de inclusión y exclusión, el tamaño máximo de archivo y el tratamiento de `.gitignore`
conservan sus valores predeterminados; cámbielos en la aplicación web.

Si se completa correctamente: <span class="ci-msg">Project '&lt;id&gt;' created with &lt;n&gt; folder(s).</span> El proyecto aún no está indexado: ejecute
[`contextindex index <id>`](./index-command.md), o deje que su programación lo haga en la aplicación web.

### El tipo de carpeta {#the-folder-kind}

El tipo determina qué archivos se indexan: una carpeta de documentación indexa las extensiones de documentación (y `.sql`); una carpeta de código, las
extensiones de código (y los archivos README); una carpeta mixta, ambas. Sin `kind=`, la CLI examina la carpeta (hasta 5.000 archivos, omitiendo las
carpetas ocultas, `node_modules`, `bin`, `obj`, `build` y similares) y elige:

| Contenido encontrado | Tipo |
|---|---|
| Mayoría de archivos de código (archivos de documentación por debajo del 20 %) | `code` |
| Mayoría de archivos de documentación (archivos de código por debajo del 20 %) | `documentation` |
| Una proporción real de ambos, o de ninguno | `mixed` |
| Una réplica remota (`remote=`) | `mixed` |

Indica lo que ha elegido en la salida de error estándar, por ejemplo <span class="ci-msg">note: Folder 'src': kind=code (412 code files, 9
documentation files; add ;kind=... to choose).</span> Una carpeta que no se puede leer en este equipo (por ejemplo, una ruta del servidor en modo
remoto) necesita `kind=`: <span class="ci-msg">error: Folder 'docs': '/srv/docs' cannot be read here to choose its kind; add ;kind=code,
;kind=documentation or ;kind=mixed.</span>

### Mensajes de validación {#validation-messages}

Los errores de validación empiezan con <span class="ci-msg">error: Validation failed:</span> seguido de pares `field: message`, separados por
`;`. Código de salida `2`.

| Mensaje | Causa |
|---|---|
| <span class="ci-msg">Id: Use 1-63 lowercase letters, digits, '-' or '_' (starting with a letter or digit).</span> | El id contiene espacios u otros caracteres, empieza por `-` o `_`, o es demasiado largo. |
| <span class="ci-msg">Id: A project with id '&lt;id&gt;' already exists.</span> | El id ya está en uso. |
| <span class="ci-msg">Name: A name of 1-120 characters is required.</span> | `--name` está vacío o es demasiado largo. |
| <span class="ci-msg">Folders: A project can have at most 64 source folders.</span> | Demasiadas opciones `--folder`. |
| <span class="ci-msg">Folders: Folder name '&lt;name&gt;' is used twice.</span> | Dos carpetas con el mismo nombre. |
| <span class="ci-msg">Folders: The folder '&lt;path&gt;' is configured more than once with the same mode.</span> | La misma ruta dos veces con el mismo modo Git y la misma referencia. |
| <span class="ci-msg">Folders[&lt;name&gt;].Name: Use 1-63 lowercase letters, digits, '-' or '_'.</span> | Nombre de carpeta no válido. |
| <span class="ci-msg">Folders[&lt;name&gt;].Path: The path must be absolute (as seen by the server).</span> | Una ruta relativa como `./docs`. |
| <span class="ci-msg">Folders[&lt;name&gt;].Path: The folder does not exist or is not accessible to the server.</span> | Ruta incorrecta, o el usuario que ejecuta la CLI no tiene permisos. |
| <span class="ci-msg">Folders[&lt;name&gt;].GitRef: A branch, tag or commit is required when indexing a Git ref.</span> | `git=Ref` sin `ref=`. |
| <span class="ci-msg">Folders[&lt;name&gt;].GitRef: A branch, tag or commit is required for remote mirrors.</span> | `remote=` sin `ref=`. |
| <span class="ci-msg">Folders[&lt;name&gt;].GitRef: The Git ref contains unsupported characters.</span> | Una referencia que empieza por `-`, contiene `..` o presenta otra forma no segura. |
| <span class="ci-msg">Folders[&lt;name&gt;].RemoteUrl: A remote repository URL (https://host/path, ssh://host/path or git@host:path) without embedded credentials is required.</span> | Una URL no admitida, o una que contiene una contraseña. |

Otros errores:

| Mensaje | Causa |
|---|---|
| <span class="ci-msg">error: Missing project id. Usage: contextindex projects add &lt;id&gt; [--name &lt;text&gt;] …</span> | Falta el id. |
| <span class="ci-msg">error: Folder '&lt;spec&gt;' must start with name=path (name=path[;kind=documentation\|code\|mixed][;ref=branch][;remote=url][;scope=local\|approved][;git=mode]).</span> | La primera parte de un valor de `--folder` no tiene `=` o no tiene nombre. |
| <span class="ci-msg">error: Folder '&lt;spec&gt;': '&lt;part&gt;' must look like key=value (…).</span> | Una parte posterior sin `=` o sin valor (las versiones anteriores fallaban en este punto). |
| <span class="ci-msg">error: Folder '&lt;spec&gt;': '&lt;key&gt;=' is given twice.</span> | Una parte aparece dos veces. |
| <span class="ci-msg">error: Folder '&lt;spec&gt;': unknown part '&lt;key&gt;='. Use kind=, ref=, remote=, scope= or git= (…).</span> | Una parte mal escrita. |
| <span class="ci-msg">error: Folder '&lt;spec&gt;': '&lt;value&gt;' is not a valid kind= value. Use one of: documentation, code, mixed.</span> | Un valor desconocido de `kind=`; lo mismo ocurre con `scope=` (`local, approved`) y `git=` (`Auto, WorkingTree, Ref, RemoteMirror, None`). |
| Un mensaje de la directiva de orígenes, por ejemplo <span class="ci-msg">Network (UNC) paths are only accepted under an explicitly allowed UNC root. …</span> | La ruta está fuera de las raíces de origen permitidas (`ContextIndex__AllowedSourceRoots__*`), es una ruta de dispositivo, un enlace roto o el propio directorio de datos, o el host remoto no está permitido (`ContextIndex__Git__AllowedRemoteHosts__*`). El mensaje indica la entrada de configuración que lo permitiría. Consulte [Refuerzo de la seguridad](../administration/security-hardening.md). |

## projects remove {#projects-remove}

```text
contextindex projects remove <id>
```

Elimina el proyecto y los datos de su índice, y lo quita de los permisos, los ámbitos de las claves de API, los enlaces entre proyectos, las ejecuciones y los diagnósticos. Su
base de datos de proyecto se **retira**, no se elimina: el archivo o la base de datos de PostgreSQL se conserva hasta que un administrador lo quite en
*Administración → Conexiones de base de datos*. **Los archivos de origen y los repositorios nunca se modifican.** Salida:
<span class="ci-msg">Removed (index data deleted; source files untouched).</span> Al igual que la interfaz web, primero pide confirmación
(<span class="ci-msg">Delete project '&lt;id&gt;' and its index data (the source files stay)? [y/N]</span>); los scripts sin terminal
añaden `--yes`. La eliminación se registra en el registro de auditoría.

| Mensaje | Causa |
|---|---|
| <span class="ci-msg">error: Missing project id. Usage: contextindex projects remove &lt;id&gt;</span> | Falta el id. |
| <span class="ci-msg">error: Delete project '&lt;id&gt;' and its index data (the source files stay)? Repeat with --yes to confirm (no terminal to ask on).</span> | No hay terminal ni `--yes`. |
| <span class="ci-msg">error: Project '&lt;id&gt;' was not found.</span> | Id incorrecto. |

## Ejemplos {#examples}

bash:

```bash
contextindex projects add shop --name "Shop system" \
  --folder "docs=/srv/sources/shop/docs;kind=documentation" \
  --folder "api=/srv/sources/shop/src;kind=code;ref=main;scope=approved"
contextindex projects add platform --schedule Interval \
  --folder "mirror=;kind=mixed;ref=main;remote=https://git.example.org/platform.git"
contextindex projects list
contextindex projects update shop --description "Shop system: docs and API" --schedule Watch
contextindex projects folders update shop api --exclude "**/generated/**"
contextindex projects remove shop --yes
```

PowerShell (acento grave para los saltos de línea):

```powershell
contextindex projects add shop --name "Shop system" `
  --folder "docs=C:\Sources\shop\docs;kind=documentation" `
  --folder "api=C:\Sources\shop\src;kind=code;ref=main;scope=approved"
```

Docker (rutas tal como están montadas en el contenedor):

```bash
docker compose exec contextindex contextindex projects add shop --folder "docs=/sources/shop;kind=mixed"
```

## Páginas relacionadas {#related-pages}

- [Proyectos](../user-guide/projects.mdx) en la guía del usuario: todas las opciones de configuración de los proyectos.
- [contextindex index](./index-command.md).
- [Referencia de la CLI](./index.md): configuración y códigos de salida.

---
title: "Desinstalar"
description: "Quita ContextIndex: detenlo, quita el programa y decide qué hacer con el directorio de datos, los modelos, las copias de seguridad, las bases de datos PostgreSQL y los volúmenes de Docker."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

La desinstalación de ContextIndex consta de dos partes independientes: quitar el **programa** (una carpeta o un contenedor) y, si quieres, eliminar los
**datos** (el directorio de datos, las bases de datos PostgreSQL, los volúmenes de Docker). Puedes quitar el programa en cualquier momento sin perder datos: una
instalación posterior con el mismo directorio de datos continuará donde lo dejaste. **Tus carpetas de origen nunca se modifican**: ContextIndex
solo las lee.

:::tip[Haz primero una copia de seguridad si crees que podrías volver]

`contextindex backup` guarda los usuarios, la configuración, los proyectos y el anillo de claves. Consulta [Copia de seguridad y restauración](./backup-and-restore).

:::

## 1. Detén ContextIndex {#1-stop-contextindex}

| Instalación | Detener y quitar el inicio automático |
|---|---|
| Inicio manual | Cierra la ventana de la consola o pulsa <kbd>Ctrl</kbd>+<kbd>C</kbd>. |
| Tarea programada de Windows | `Stop-ScheduledTask ContextIndex; Unregister-ScheduledTask ContextIndex -Confirm:$false` (y `'ContextIndex backup'` si la creaste) |
| Servicio de Windows | `contextindex service uninstall` en un terminal con privilegios elevados (detiene y quita el servicio; se conserva el directorio de datos `C:\ProgramData\ContextIndex`). Si el servicio se configuró con un wrapper, quítalo con las herramientas del wrapper. |
| Servicio de usuario de Linux | `systemctl --user disable --now contextindex; rm ~/.config/systemd/user/contextindex.service` |
| Servicio del sistema de Linux | `sudo contextindex service uninstall`, o manualmente con `sudo systemctl disable --now contextindex; sudo rm /etc/systemd/system/contextindex.service; sudo systemctl daemon-reload`. El usuario de servicio `contextindex` y `/var/lib/contextindex` se conservan: ejecuta `sudo userdel contextindex` y elimina el directorio de datos como se indica más abajo. |
| Agente de inicio de macOS | `launchctl bootout gui/$(id -u)/org.contextindex.web; rm ~/Library/LaunchAgents/org.contextindex.web.plist` |
| Demonio de launchd de macOS | `sudo contextindex service uninstall`, o manualmente con `sudo launchctl bootout system/local.contextindex; sudo rm /Library/LaunchDaemons/local.contextindex.plist`. El usuario de servicio `_contextindex`, `/Library/Application Support/ContextIndex` y `/Library/Logs/ContextIndex` se conservan: ejecuta `sudo dscl . -delete /Users/_contextindex; sudo dscl . -delete /Groups/_contextindex` y elimina el directorio de datos como se indica más abajo. |
| Docker | `docker compose -f compose.release.yaml down` (añade el archivo complementario de PostgreSQL si lo utilizas) |

Quita también ContextIndex de la configuración de MCP de tus agentes de programación (para Claude Code: `claude mcp remove contextindex`), o
intentarán iniciar `contextindex mcp`.

## 2. Quita el programa {#2-remove-the-program}

Elimina la carpeta en la que extrajiste el archivo (todas las versiones):

| Plataforma | Carpeta habitual |
|---|---|
| Windows | `%LOCALAPPDATA%\Programs\ContextIndex\` |
| Linux | `~/.local/opt/contextindex-<version>-<platform>/`, o `/opt/contextindex/` para un servidor |
| macOS | `~/Applications/ContextIndex/` |

A continuación, quita lo que hayas añadido para el programa: la entrada de la carpeta `cli` en `PATH` (Windows: *Editar las variables de entorno de esta cuenta*), el
enlace simbólico `~/.local/bin/contextindex`, las variables de entorno `ContextIndex__*`, `/etc/contextindex/` y el usuario de servicio
(`sudo userdel contextindex`) en un servidor.

ContextIndex no escribe entradas en el registro, no instala controladores ni añade servicios del sistema por sí solo. En Docker, quita la imagen con
`docker image rm ghcr.io/context-index/contextindex:<version>`.

## 3. Elimina los datos (opcional) {#3-remove-the-data-optional}

:::danger[Esta acción no se puede deshacer]

Al eliminar el directorio de datos se eliminan todos los usuarios, las claves de API, la configuración, los proyectos, los índices, los modelos descargados y las **copias de seguridad** almacenadas en
él, así como el anillo de claves que permite descifrarlas. Las copias de seguridad almacenadas en otras ubicaciones no se pueden descifrar sin una copia de ese anillo de claves.

:::

### El directorio de datos {#the-data-directory}

| Plataforma | Directorio de datos predeterminado |
|---|---|
| Windows | `%LOCALAPPDATA%\ContextIndex` |
| macOS | `~/Library/Application Support/ContextIndex` |
| Linux | `$XDG_DATA_HOME/contextindex` o `~/.local/share/contextindex` (`/var/lib/contextindex` para la estructura de directorios del servidor) |
| Otra ubicación | La ubicación a la que apuntara `ContextIndex__DataDirectory` o `CONTEXTINDEX_DATA` |

`contextindex info` muestra el directorio de datos antes de que quites el programa. Su contenido:

| Carpeta o archivo | Contenido | Tamaño |
|---|---|---|
| `contextindex.db` (+ `-wal`, `-shm`) | Base de datos de gestión (SQLite) | pequeño o mediano |
| `projects/` | Bases de datos de proyectos SQLite y sus copias previas a las actualizaciones | la mayor parte: hasta varios GB por proyecto grande |
| `models/`, `chat-models/` | Modelos de embeddings (de 135 MB a 2.4 GB cada uno) y modelos de chat (de 0.5 a 4.7 GB cada uno) | grande |
| `backups/` | Copias de seguridad de `contextindex backup` y previas a las actualizaciones | cada una contiene una copia de las bases de datos |
| `keys/`, `database.json` | Anillo de claves y selección de la base de datos | muy pequeño |
| `logs/` | El [almacén de registros](../administration/observability#local-log-store): registro de la aplicación y de seguridad | crece salvo que se fijen límites |
| `git-mirrors/`, `plugins/`, `plugin-data/`, `plugin-native/`, `reports/`, `updates/`, `certificates/`, `locks/` | Réplicas de repositorios remotos, plugins, informes, archivos de actualización descargados, certificados, archivos de bloqueo | variable |

Algunas ubicaciones se pueden configurar fuera del directorio de datos; revisa los valores de `ContextIndex:Chat:ModelsDirectory`,
`ContextIndex:Storage:SqliteDirectory`, `ContextIndex:Database:Migrations:BackupDirectory`, `ContextIndex:Updates:DownloadDirectory` y
`ContextIndex:Plugins:Directory` en tu configuración.

```powershell
# Windows
Remove-Item -Recurse -Force "$env:LOCALAPPDATA\ContextIndex"
```

```bash
# Linux (personal installation) / macOS
rm -rf ~/.local/share/contextindex
rm -rf ~/Library/Application\ Support/ContextIndex
```

**Solo los modelos:** para liberar espacio y conservar todo lo demás, elimina los modelos en IA → Modelos y embeddings e IA → Modelos de IA locales
(o con `contextindex models delete <model>`); puedes volver a descargarlos.

### Bases de datos PostgreSQL {#postgresql-databases}

Con PostgreSQL, los datos residen en el servidor, no en el directorio de datos. Enumera las bases de datos de esta instalación:

```sql
SELECT datname FROM pg_database WHERE datname = 'contextindex' OR datname LIKE 'ci\_%';
```

`contextindex` es el nombre predeterminado de la base de datos de gestión (el tuyo puede ser distinto); `ci_<project>_<hash>` son las bases de datos de los proyectos,
incluidas las de los proyectos eliminados, que ContextIndex conserva hasta que un administrador las elimina. Elimínalas como superusuario o
como su propietario, y elimina también los roles si nadie más los utiliza:

```sql
DROP DATABASE "ci_orders_3f2a9c1b07";     -- once per project database
DROP DATABASE contextindex;
DROP ROLE contextindex_runtime;           -- if you created a runtime role
DROP ROLE contextindex;
```

Comprueba primero que las bases de datos `ci_` pertenecen a esta instalación: varias instalaciones pueden compartir un mismo servidor.

### Volúmenes de Docker {#docker-volumes}

```bash
docker compose -f compose.release.yaml down --volumes                                         # SQLite: data and models
docker compose -f compose.release.yaml -f compose.release.postgres.yaml down --volumes        # also the PostgreSQL volume
```

`--volumes` elimina los volúmenes con nombre del proyecto de Compose (`contextindex-data`, `contextindex-models`, `contextindex-postgres`).
Sin esta opción, `down` los conserva y una ejecución posterior de `up` continúa con los mismos datos.

## Otros rastros {#other-traces}

| Qué | Dónde | Quitar |
|---|---|---|
| Las cookies del navegador y la configuración guardada para `127.0.0.1:5184` | Tu navegador | Elimina los datos del sitio en el navegador, si quieres. |
| Configuración del cliente MCP | `.mcp.json`, `.vscode/mcp.json`, `.cursor/mcp.json`, `claude_desktop_config.json`, configuración de Claude Code | Quita la entrada `contextindex`. |
| Claves de API y tokens OAuth proporcionados a agentes en otros equipos | Su configuración | Quítalos; sin el servidor, ya no funcionan de todos modos. |
| Registros | `<data>/logs/` (se elimina con el directorio de datos, salvo que se haya elegido otra carpeta), la consola, el registro de systemd, `~/Library/Logs/ContextIndex.log` (si lo configuraste), el registro de Docker | Elimina el archivo de registro si creaste uno. |

## Páginas relacionadas {#related-pages}

- [Copia de seguridad y restauración](./backup-and-restore)
- [El directorio de datos](../administration/data-directory)

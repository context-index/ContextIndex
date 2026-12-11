---
title: "contextindex info y version"
description: "Qué muestra contextindex info sobre una instalación y las dos formas del comando version."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

## info {#info}

`contextindex info` muestra, en formato JSON en stdout, los datos de la instalación que ve esta invocación de la CLI. Es el primer comando que debe ejecutar
cuando la CLI, el servidor MCP y la aplicación web parecen discrepar: muestra qué directorio de datos y qué base de datos utiliza realmente
la CLI.

```text
contextindex info [--json] [--data <data-directory>]
```

JSON es el único formato; puede indicar `--json` para especificarlo de forma explícita (los scripts que lo incluyen siguen funcionando). Todos los nombres de las propiedades están en
camelCase.

```json
{
  "version": "0.9.0-dev+4be403cf29bb",
  "channel": "dev",
  "commit": "4be403cf29bb1f767a1f6c7edcdb452a9f5295aa",
  "buildTime": "2026-11-22T20:41:12Z",
  "buildTimeApproximate": true,
  "runtime": ".NET 11.0.0",
  "runtimeIdentifier": "linux-x64",
  "pluginApi": 1,
  "dataDirectory": "/home/ada/.local/share/contextindex",
  "database": "Sqlite",
  "databaseSource": "default",
  "connection": "Data Source=/home/ada/.local/share/contextindex/contextindex.db;Foreign Keys=True",
  "projects": 1,
  "models": [
    { "id": "multilingual-e5-small", "displayName": "multilingual-e5-small (int8, 384 dimensions)", "installed": true },
    { "id": "multilingual-e5-small-fp16", "displayName": "multilingual-e5-small (fp16, 384 dimensions, GPU)", "installed": false }
  ]
}
```

(La lista `models` se ha abreviado aquí; contiene una entrada por cada modelo del catálogo.)

| Campo | Significado |
|---|---|
| `version` | La versión del producto, escrita tal cual (el `+` de una versión de desarrollo ya no se representa mediante la secuencia de escape `\u002B`). |
| `channel` | `stable`, `prerelease` o `dev` (una compilación de desarrollo). |
| `commit` | El commit de Git a partir del cual se generó la compilación. |
| `buildTime` | Cuándo se generó la compilación (UTC, ISO 8601). |
| `buildTimeApproximate` | `true` cuando la compilación no registró una fecha y hora y `buildTime` corresponde a la fecha y hora del archivo del ensamblado (compilaciones de desarrollo); en ese caso, `contextindex version` muestra `(file time)`. |
| `runtime` | El entorno de ejecución de .NET, por ejemplo, `.NET 11.0.0`. |
| `runtimeIdentifier` | El identificador del entorno de ejecución de la compilación: `win-x64`, `linux-x64`, `linux-arm64`, `osx-arm64`, … |
| `pluginApi` | La versión de la API de plugins con la que se comprueba la compatibilidad de los plugins. |
| `dataDirectory` | El directorio de datos en uso (consulte [el directorio de datos](./index.md#the-data-directory)). |
| `database` | `Sqlite` o `PostgreSql`. |
| `databaseSource` | De dónde procede la elección: `configuration` (variables de entorno), `database.json` (guardado por la configuración inicial o desde *Administración → Base de datos*) o `default` (SQLite en el directorio de datos). |
| `connection` | La cadena de conexión de la base de datos de gestión, con la contraseña **ocultada**. |
| `projects` | Número de proyectos. |
| `models` | Todos los modelos de embeddings del catálogo con su `id`, su `displayName` y la indicación de si están instalados (`installed`) en este directorio de datos. |

Los campos de `buildTime` a `pluginApi` contienen los datos que muestra `contextindex version`, por lo que basta con `info` para describir una instalación en un informe de
errores. Las versiones anteriores no los incluían, escribían `"Id"` junto a `"installed"` y representaban el `+` de la versión mediante una secuencia de escape.

`info` necesita una base de datos que pueda abrir: si el esquema está desactualizado, se detiene con el [mensaje sobre el esquema](./index.md#schema-rules); en ese caso, utilice
`contextindex migrate status`.

:::tip[Compare con la aplicación web]

Ejecute `info` en el mismo entorno que el proceso que esté comprobando, por ejemplo, con las variables de la
configuración del cliente MCP o dentro del contenedor (`docker compose exec contextindex contextindex info`). Si `dataDirectory` o `connection`
difieren de lo que aparece en *Administración → Base de datos* en la aplicación web, la CLI o el servidor MCP están trabajando con otros datos.

:::

## version {#version}

```text
contextindex version
contextindex --version
```

`contextindex version` muestra tres líneas:

```text
ContextIndex 0.9.0-dev+4be403cf29bb (dev, commit 4be403cf29bb, built 2026-11-22T20:41:12Z (file time))
Runtime: .NET 11.0.0 (win-x64)
Plugin API: 1
```

- Línea 1: versión, canal, commit abreviado y fecha y hora de compilación. `(file time)` significa que la fecha y hora de compilación corresponden a las del archivo del ensamblado,
  porque la compilación no las registró (compilaciones de desarrollo).
- `Runtime`: el entorno de ejecución de .NET y el identificador del entorno de ejecución de la compilación.
- `Plugin API`: la versión de la API de plugins con la que se comprueba la compatibilidad de los plugins.

`contextindex --version` (sin ningún comando) muestra **solo el número de versión**, para su uso en scripts:

```text
0.9.0-dev+4be403cf29bb
```

Ninguno de los dos necesita un directorio de datos ni una base de datos; ambos finalizan con el código de salida `0`. La versión es la misma en todas las partes de una instalación:
la aplicación web, la API HTTP, ambos transportes MCP y la CLI muestran el mismo valor.

## Páginas relacionadas {#related-pages}

- [Referencia de la CLI](./index.md): configuración, directorio de datos y base de datos.
- [contextindex migrate](./migrate.md): el estado del esquema.
- [Actualizaciones](../administration/updates.mdx): nuevas versiones.

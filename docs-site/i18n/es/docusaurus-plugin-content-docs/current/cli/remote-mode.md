---
title: "Modo remoto y claves de API"
description: "Ejecute contextindex contra la API HTTP de un servidor en ejecución con una clave de API: --server, CONTEXTINDEX_API_KEY, ámbitos de las claves, emisión de claves en el servidor y qué comandos necesitan un servidor en ejecución."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

En **modo remoto**, un comando llama a la API HTTP de un servidor de ContextIndex en ejecución en lugar de trabajar directamente sobre el directorio de datos. Utilícelo
desde otro equipo, desde canalizaciones de CI y scripts, y para todo lo que un servidor en ejecución mantiene en memoria: los dispositivos de los modelos
cargados, el entorno de ejecución del chat, las ejecuciones de indexación, el almacén de registros, la directiva de inicio de sesión, los canales de notificación y la supervisión.

```bash
export CONTEXTINDEX_SERVER=https://contextindex.example.org
export CONTEXTINDEX_API_KEY=cix_...            # or: --api-key-file ~/.config/contextindex/key
contextindex projects list
contextindex embedding hardware pin multilingual-e5-small gpu:nvidia-0
contextindex runs show 3f2c... --watch
```

## Elegir el modo {#choosing-the-mode}

| Lo que indica | Modo |
|---|---|
| Nada | **Local**: el directorio de datos (`--data`, `ContextIndex__DataDirectory` o el valor predeterminado) y su base de datos. |
| `--server <url>` o `CONTEXTINDEX_SERVER` | **Remoto** para todos los comandos que tienen un modo remoto. Los comandos solo locales (`migrate`, `backup`, `setup-admin`, `setup-token`, `service`, `mcp`, `info`, `version`, `support`) ignoran `CONTEXTINDEX_SERVER` y rechazan `--server`. |

`--server` y `--data` son excluyentes. Un comando solo remoto sin servidor se detiene con
<span class="ci-msg">error: '&lt;command&gt;' changes or reads the live state of a running server: pass --server &lt;url&gt; (or set
CONTEXTINDEX_SERVER) and an API key (CONTEXTINDEX_API_KEY or --api-key-file &lt;file&gt;).</span> La referencia muestra el modo de cada
comando: [referencia de comandos](./reference.mdx).

## La clave de API {#the-api-key}

La clave procede de **`CONTEXTINDEX_API_KEY`** o de un archivo indicado con **`--api-key-file <file>`** (el archivo contiene únicamente la clave). Deliberadamente
no existe ninguna opción con la propia clave: quedaría en el historial del intérprete de comandos y en la lista de procesos. Haga que solo usted pueda leer el
archivo (`chmod 600`). La CLI la envía como `Authorization: Bearer cix_…`; las solicitudes con una clave no necesitan el encabezado CSRF.

La clave determina lo que pueden hacer los comandos remotos, nunca más de lo que su propietario puede hacer en la interfaz web:

| Ámbito | Comandos remotos |
|---|---|
| `read` (todas las claves) | `search`, `documents …`, `entities …`, `tables show`, `graph …`, `projects stats`, `projects structure`, `indexing status` |
| `write` | Además, las acciones no administrativas del propietario: `projects show/update/enable/disable/folders/links/git`, `index`, `runs …`, `chat …`, `account …`, `alerts …`, `reports …`, `monitoring project/quality/usage` |
| `admin` | Además, la administración: `users …`, `permissions …`, `sign-in …`, `settings …`, `models …`, `embedding …`, `chat models …`, `monitoring …`, `logs …`, `audit …`, `notifications …`, `updates …`, `plugins …`, `projects add/remove`, `api-keys create` para otros usuarios. Solo claves de administradores. |

Los ámbitos se explican en [Autenticación](../http-api/authentication.md#key-scopes). Una clave rechazada termina el comando con el código de salida `4`:
<span class="ci-msg">error: Forbidden (403): … An API key needs the write scope for management and the admin scope for administration
(contextindex api-keys create --scope ...).</span>

## Emitir claves {#api-keys}

| Dónde | Cómo |
|---|---|
| Interfaz web | *Acceso a la API* (el menú de su cuenta): nombre, proyectos, caducidad y **Acceso**: solo lectura, lectura y escritura, o administración. |
| En el servidor (modo local) | `contextindex api-keys create --name ci --user alice --scope write --expires-in-days 90`. El modo local puede emitir una clave para cualquier usuario existente, igual que `reset-password` puede restablecer cualquier contraseña: quien puede ejecutar la CLI sobre el directorio de datos ya goza de plena confianza. Por eso el modo local exige las tres opciones: `--user`, `--scope` y `--expires-in-days` (o `--no-expiry`). |
| Remoto | `contextindex api-keys create --name ci --scope write` crea una clave para el propietario de la propia clave; con el ámbito `admin`, también para otros usuarios (`--user`), nunca con más ámbitos que la clave que realiza la llamada. |

El secreto se muestra **una sola vez**, solo en la salida estándar (el resto va a la salida de error estándar), de modo que se puede capturar:

```bash
contextindex api-keys create --name ci --user alice --scope write --expires-in-days 90 > ci.key
chmod 600 ci.key
contextindex projects list --server https://contextindex.example.org --api-key-file ci.key
```

`api-keys list` muestra el id, el prefijo, el propietario, los ámbitos, los proyectos, la caducidad y el último uso; `api-keys revoke <id or prefix>` revoca una clave de inmediato.
Cada creación y revocación de claves figura en el registro de auditoría (`apikey.created` con los ámbitos, el propietario y la caducidad; `apikey.revoked`).

## Quién es el actor {#actor}

| Modo | Actor de auditoría | Canal |
|---|---|---|
| Local | `cli:<operating-system user>` | `cli` |
| Remoto | El propietario de la clave de API (con el id de la clave) | `api` |

Cada comando que modifica el estado escribe la misma entrada de auditoría que la misma acción en la interfaz web; la referencia las enumera por comando.

## Errores y códigos de salida {#errors}

Las respuestas de problema del servidor se convierten en una línea `error:` con el mensaje del servidor y los campos de un error de validación, por ejemplo
<span class="ci-msg">error: Validation failed. name: A name of 1-100 characters is required. (400)</span>. Códigos de salida: `2` para las solicitudes
rechazadas (`400`, `404`, `409`), `3` cuando no se puede conectar con el servidor o este responde `5xx` o `429`, y `4` para `401` y `403`
([todos los códigos de salida](./index.md#exit-codes)).

## Páginas relacionadas {#related-pages}

- [Referencia de la CLI](./index.md) y la [referencia de comandos](./reference.mdx).
- [Autenticación](../http-api/authentication.md): sesiones, claves de API, ámbitos y quién puede llamar a qué.
- `docs/CLI-API-PARITY.md` en el código fuente: cada acción de la interfaz web con su endpoint y su comando.

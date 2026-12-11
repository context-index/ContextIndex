---
title: "contextindex info e version"
description: "Le informazioni sull'installazione mostrate da contextindex info e le due forme del comando version."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

## info {#info}

`contextindex info` mostra i dati dell'installazione rilevati da questa chiamata alla CLI, in formato JSON su stdout. È il primo comando da eseguire
quando la CLI, il server MCP e l'app web sembrano fornire informazioni discordanti: mostra quale directory dei dati e quale database la CLI
usa effettivamente.

```text
contextindex info [--json] [--data <data-directory>]
```

JSON è l'unico formato; puoi specificare `--json` per indicarlo esplicitamente (gli script che lo passano continuano a funzionare). Tutti i nomi delle proprietà sono in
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

(L'elenco `models` è abbreviato qui; contiene una voce per ogni modello del catalogo.)

| Campo | Significato |
|---|---|
| `version` | La versione del prodotto, riportata così com'è (il `+` di una versione di sviluppo non viene più convertito nella sequenza di escape `\u002B`). |
| `channel` | `stable`, `prerelease` o `dev` (una build di sviluppo). |
| `commit` | Il commit Git da cui è stata creata la build. |
| `buildTime` | La data e l'ora di creazione della build (UTC, ISO 8601). |
| `buildTimeApproximate` | `true` quando la build non ha registrato data e ora e `buildTime` riporta quelle del file dell'assembly (build di sviluppo); in questo caso `contextindex version` mostra `(file time)`. |
| `runtime` | Il runtime .NET, ad esempio `.NET 11.0.0`. |
| `runtimeIdentifier` | L'identificatore del runtime della build: `win-x64`, `linux-x64`, `linux-arm64`, `osx-arm64`, … |
| `pluginApi` | La versione dell'API dei plugin rispetto alla quale viene verificata la compatibilità dei plugin. |
| `dataDirectory` | La directory dei dati in uso (vedi [la directory dei dati](./index.md#the-data-directory)). |
| `database` | `Sqlite` o `PostgreSql`. |
| `databaseSource` | L'origine della scelta: `configuration` (variabili d'ambiente), `database.json` (salvata dalla configurazione iniziale al primo avvio o da *Amministrazione → Database*) o `default` (SQLite nella directory dei dati). |
| `connection` | La stringa di connessione al database di gestione, con la password **oscurata**. |
| `projects` | Numero di progetti. |
| `models` | Ogni modello di embedding del catalogo con i relativi `id`, `displayName` e lo stato `installed`, che indica se è installato in questa directory dei dati. |

I campi da `buildTime` a `pluginApi` riportano i dati mostrati da `contextindex version`, quindi basta `info` per descrivere un'installazione in una segnalazione
di bug. Le versioni precedenti non li includevano, scrivevano `"Id"` accanto a `"installed"` e convertivano il `+` della versione in una sequenza di escape.

`info` richiede un database che possa aprire: se lo schema non è aggiornato, si interrompe con il [messaggio relativo allo schema](./index.md#schema-rules); in questo caso usa
`contextindex migrate status`.

:::tip[Confronta con l'app web]

Esegui `info` nello stesso ambiente del processo che stai verificando, ad esempio con le variabili della
configurazione del client MCP, oppure all'interno del container (`docker compose exec contextindex contextindex info`). Se `dataDirectory` o `connection`
differiscono dai valori in *Amministrazione → Database* nell'app web, la CLI o il server MCP opera su dati diversi.

:::

## version {#version}

```text
contextindex version
contextindex --version
```

`contextindex version` mostra tre righe:

```text
ContextIndex 0.9.0-dev+4be403cf29bb (dev, commit 4be403cf29bb, built 2026-11-22T20:41:12Z (file time))
Runtime: .NET 11.0.0 (win-x64)
Plugin API: 1
```

- Riga 1: versione, canale, commit abbreviato e data e ora della build. `(file time)` indica che data e ora della build corrispondono a quelle del file dell'assembly,
  perché la build non le ha registrate (build di sviluppo).
- `Runtime`: il runtime .NET e l'identificatore del runtime della build.
- `Plugin API`: la versione dell'API dei plugin rispetto alla quale viene verificata la compatibilità dei plugin.

`contextindex --version` (senza un comando) mostra **solo il numero di versione**, per gli script:

```text
0.9.0-dev+4be403cf29bb
```

Nessuno dei due richiede una directory dei dati o un database; entrambi terminano con codice di uscita `0`. La versione è la stessa in ogni parte di un'installazione:
l'app web, l'API HTTP, entrambi i trasporti MCP e la CLI riportano lo stesso valore.

## Pagine correlate {#related-pages}

- [Riferimento della CLI](./index.md): configurazione, directory dei dati e database.
- [contextindex migrate](./migrate.md): lo stato dello schema.
- [Aggiornamenti](../administration/updates.mdx): nuove versioni.

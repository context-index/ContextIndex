---
title: "contextindex info und version"
description: "Was contextindex info über eine Installation ausgibt und welche zwei Formen des Versionsbefehls es gibt."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

## info {#info}

`contextindex info` gibt die Angaben zur Installation, die dieser CLI-Aufruf sieht, als JSON auf stdout aus. Führe diesen Befehl zuerst aus,
wenn die CLI, der MCP-Server und die Web-App widersprüchliche Angaben zu machen scheinen: Er zeigt, welches Datenverzeichnis und welche Datenbank die CLI tatsächlich
verwendet.

```text
contextindex info [--json] [--data <data-directory>]
```

JSON ist das einzige Format; mit `--json` kannst du es ausdrücklich angeben (Skripte, die es übergeben, funktionieren weiterhin). Alle Eigenschaftsnamen sind
in camelCase geschrieben.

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

(Die Liste `models` ist hier gekürzt; sie enthält einen Eintrag pro Katalogmodell.)

| Feld | Bedeutung |
|---|---|
| `version` | Die Produktversion, unverändert ausgegeben (das `+` einer Entwicklungsversion wird nicht mehr als `\u002B` maskiert). |
| `channel` | `stable`, `prerelease` oder `dev` (ein Entwicklungsbuild). |
| `commit` | Der Git-Commit, aus dem der Build erstellt wurde. |
| `buildTime` | Zeitpunkt, zu dem der Build erstellt wurde (UTC, ISO 8601). |
| `buildTimeApproximate` | `true`, wenn der Build keinen Zeitpunkt aufgezeichnet hat und `buildTime` der Dateizeitstempel der Assembly ist (Entwicklungsbuilds); `contextindex version` gibt dann `(file time)` aus. |
| `runtime` | Die .NET-Laufzeit, zum Beispiel `.NET 11.0.0`. |
| `runtimeIdentifier` | Die Laufzeitkennung des Builds: `win-x64`, `linux-x64`, `linux-arm64`, `osx-arm64`, … |
| `pluginApi` | Die Version der Plugin-API, gegen die Plugins geprüft werden. |
| `dataDirectory` | Das verwendete Datenverzeichnis (siehe [das Datenverzeichnis](./index.md#the-data-directory)). |
| `database` | `Sqlite` oder `PostgreSql`. |
| `databaseSource` | Woher die Auswahl stammt: `configuration` (Umgebungsvariablen), `database.json` (gespeichert bei der Ersteinrichtung oder unter *Administration → Datenbank*) oder `default` (SQLite im Datenverzeichnis). |
| `connection` | Die Verbindungszeichenfolge der Verwaltungsdatenbank, mit **unkenntlich gemachtem** Passwort. |
| `projects` | Anzahl der Projekte. |
| `models` | Jedes Embedding-Modell im Katalog mit seiner `id`, seinem `displayName` und der Angabe, ob es in diesem Datenverzeichnis `installed` ist. |

`buildTime` bis `pluginApi` sind die Angaben, die `contextindex version` ausgibt. Damit beschreibt `info` allein eine Installation in einem
Fehlerbericht. Frühere Versionen enthielten diese Angaben nicht, schrieben `"Id"` neben `"installed"` und maskierten das `+` der Version.

`info` benötigt eine Datenbank, die es öffnen kann: Bei einem veralteten Schema bricht es mit der [Schemameldung](./index.md#schema-rules) ab; verwende
dann `contextindex migrate status`.

:::tip[Mit der Web-App vergleichen]

Führe `info` in derselben Umgebung aus wie den Prozess, den du prüfst, zum Beispiel mit den Variablen aus der Konfiguration des MCP-Clients
oder innerhalb des Containers (`docker compose exec contextindex contextindex info`). Wenn `dataDirectory` oder `connection`
von den Angaben unter *Administration → Datenbank* in der Web-App abweichen, arbeitet die CLI oder der MCP-Server mit anderen Daten.

:::

## version {#version}

```text
contextindex version
contextindex --version
```

`contextindex version` gibt drei Zeilen aus:

```text
ContextIndex 0.9.0-dev+4be403cf29bb (dev, commit 4be403cf29bb, built 2026-11-22T20:41:12Z (file time))
Runtime: .NET 11.0.0 (win-x64)
Plugin API: 1
```

- Zeile 1: Version, Kanal, verkürzter Commit und Build-Zeitpunkt. `(file time)` bedeutet, dass der Build-Zeitpunkt dem Dateizeitstempel der Assembly entspricht,
  weil der Build keinen Zeitpunkt aufgezeichnet hat (Entwicklungsbuilds).
- `Runtime`: die .NET-Laufzeit und die Laufzeitkennung des Builds.
- `Plugin API`: die Version der Plugin-API, gegen die Plugins geprüft werden.

`contextindex --version` (ohne Befehl) gibt für Skripte **nur die Versionsnummer** aus:

```text
0.9.0-dev+4be403cf29bb
```

Keiner der beiden Aufrufe benötigt ein Datenverzeichnis oder eine Datenbank; beide enden mit Exitcode `0`. Die Version ist in allen Teilen einer Installation gleich:
Die Web-App, die HTTP-API, beide MCP-Transporte und die CLI melden denselben Wert.

## Verwandte Seiten {#related-pages}

- [CLI-Referenz](./index.md): Konfiguration, Datenverzeichnis und Datenbank.
- [contextindex migrate](./migrate.md): der Schemazustand.
- [Updates](../administration/updates.mdx): neue Versionen.

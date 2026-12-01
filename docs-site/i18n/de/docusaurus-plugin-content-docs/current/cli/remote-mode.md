---
title: "Remote-Modus und API-Schlüssel"
description: "contextindex mit einem API-Schlüssel gegen die HTTP-API eines laufenden Servers ausführen: --server, CONTEXTINDEX_API_KEY, Scopes von Schlüsseln, Schlüssel auf dem Server ausstellen und welche Befehle einen laufenden Server benötigen."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Im **Remote-Modus** ruft ein Befehl die HTTP-API eines laufenden ContextIndex-Servers auf, statt selbst auf dem Datenverzeichnis zu arbeiten. Verwende ihn
von einem anderen Rechner aus, in CI-Pipelines und Skripten sowie für alles, was ein laufender Server im Arbeitsspeicher hält: die Geräte geladener
Modelle, die Chat-Laufzeit, Indizierungsläufe, den Protokollspeicher, die Anmelderichtlinie, Benachrichtigungskanäle und die Überwachung.

```bash
export CONTEXTINDEX_SERVER=https://contextindex.example.org
export CONTEXTINDEX_API_KEY=cix_...            # or: --api-key-file ~/.config/contextindex/key
contextindex projects list
contextindex embedding hardware pin multilingual-e5-small gpu:nvidia-0
contextindex runs show 3f2c... --watch
```

## Den Modus wählen {#choosing-the-mode}

| Was du angibst | Modus |
|---|---|
| Nichts | **Lokal**: das Datenverzeichnis (`--data`, `ContextIndex__DataDirectory` oder der Standard) und seine Datenbank. |
| `--server <url>` oder `CONTEXTINDEX_SERVER` | **Remote** für jeden Befehl, der einen Remote-Modus hat. Rein lokale Befehle (`migrate`, `backup`, `setup-admin`, `setup-token`, `service`, `mcp`, `info`, `version`, `support`) ignorieren `CONTEXTINDEX_SERVER` und lehnen `--server` ab. |

`--server` und `--data` schliessen sich gegenseitig aus. Ein reiner Remote-Befehl ohne Server stoppt mit
<span class="ci-msg">error: '&lt;command&gt;' changes or reads the live state of a running server: pass --server &lt;url&gt; (or set
CONTEXTINDEX_SERVER) and an API key (CONTEXTINDEX_API_KEY or --api-key-file &lt;file&gt;).</span> Die Referenz zeigt den Modus jedes
Befehls: [Befehlsreferenz](./reference.mdx).

## Der API-Schlüssel {#the-api-key}

Der Schlüssel stammt aus **`CONTEXTINDEX_API_KEY`** oder aus einer mit **`--api-key-file <file>`** angegebenen Datei (die Datei enthält nur den Schlüssel). Es gibt
bewusst keine Option, die den Schlüssel selbst enthält: Er würde sonst im Shell-Verlauf und in der Prozessliste landen. Halte die Datei nur für dich
lesbar (`chmod 600`). Die CLI sendet ihn als `Authorization: Bearer cix_…`; Anfragen mit einem Schlüssel benötigen keinen CSRF-Header.

Der Schlüssel bestimmt, was Remote-Befehle tun dürfen, nie mehr, als sein Eigentümer in der Weboberfläche tun darf:

| Scope | Remote-Befehle |
|---|---|
| `read` (jeder Schlüssel) | `search`, `documents …`, `entities …`, `tables show`, `graph …`, `projects stats`, `projects structure`, `indexing status` |
| `write` | Zusätzlich die nicht administrativen Aktionen des Eigentümers: `projects show/update/enable/disable/folders/links/git`, `index`, `runs …`, `chat …`, `account …`, `alerts …`, `reports …`, `monitoring project/quality/usage` |
| `admin` | Zusätzlich die Administration: `users …`, `permissions …`, `sign-in …`, `settings …`, `models …`, `embedding …`, `chat models …`, `monitoring …`, `logs …`, `audit …`, `notifications …`, `updates …`, `plugins …`, `projects add/remove`, `api-keys create` für andere Benutzer. Nur Schlüssel von Administratoren. |

Die Scopes sind unter [Authentifizierung](../http-api/authentication.md#key-scopes) erklärt. Ein abgelehnter Schlüssel beendet den Befehl mit Exitcode `4`:
<span class="ci-msg">error: Forbidden (403): … An API key needs the write scope for management and the admin scope for administration
(contextindex api-keys create --scope ...).</span>

## Schlüssel ausstellen {#api-keys}

| Wo | Wie |
|---|---|
| Weboberfläche | *API-Zugriff* (dein Kontomenü): Name, Projekte, Ablaufdatum und **Zugriff**: Nur lesen, Lesen und schreiben oder Administration. |
| Auf dem Server (lokaler Modus) | `contextindex api-keys create --name ci --user alice --scope write --expires-in-days 90`. Der lokale Modus kann einen Schlüssel für jeden bestehenden Benutzer ausstellen, so wie `reset-password` jedes Passwort zurücksetzen kann: Wer die CLI auf dem Datenverzeichnis ausführen kann, geniesst ohnehin bereits volles Vertrauen. Der lokale Modus verlangt daher alle drei Angaben: `--user`, `--scope` und `--expires-in-days` (oder `--no-expiry`). |
| Remote | `contextindex api-keys create --name ci --scope write` erstellt einen Schlüssel für den Eigentümer des verwendeten Schlüssels; mit dem Scope `admin` auch für andere Benutzer (`--user`), nie mit mehr Scopes als der aufrufende Schlüssel. |

Der geheime Wert wird **einmalig** ausgegeben, allein auf der Standardausgabe (alles andere geht an die Standardfehlerausgabe), sodass er sich abfangen lässt:

```bash
contextindex api-keys create --name ci --user alice --scope write --expires-in-days 90 > ci.key
chmod 600 ci.key
contextindex projects list --server https://contextindex.example.org --api-key-file ci.key
```

`api-keys list` zeigt ID, Präfix, Eigentümer, Scopes, Projekte, Ablaufdatum und letzte Verwendung; `api-keys revoke <id or prefix>` widerruft einen Schlüssel sofort.
Jede Erstellung und jeder Widerruf eines Schlüssels steht im Audit-Protokoll (`apikey.created` mit den Scopes, dem Eigentümer und dem Ablaufdatum; `apikey.revoked`).

## Wer der Akteur ist {#actor}

| Modus | Audit-Akteur | Kanal |
|---|---|---|
| Lokal | `cli:<operating-system user>` | `cli` |
| Remote | Der Eigentümer des API-Schlüssels (mit der Schlüssel-ID) | `api` |

Jeder zustandsändernde Befehl schreibt denselben Audit-Eintrag wie dieselbe Aktion in der Weboberfläche; die Referenz führt sie pro Befehl auf.

## Fehler und Exitcodes {#errors}

Problemantworten des Servers werden zu einer Zeile mit `error:`, die die Meldung des Servers und die Felder eines Validierungsfehlers enthält, zum Beispiel
<span class="ci-msg">error: Validation failed. name: A name of 1-100 characters is required. (400)</span>. Exitcodes: `2` bei abgelehnten
Anfragen (`400`, `404`, `409`), `3`, wenn der Server nicht erreichbar ist oder mit `5xx` oder `429` antwortet, `4` bei `401` und `403`
([alle Exitcodes](./index.md#exit-codes)).

## Verwandte Seiten {#related-pages}

- [CLI-Referenz](./index.md) und die [Befehlsreferenz](./reference.mdx).
- [Authentifizierung](../http-api/authentication.md): Sitzungen, API-Schlüssel, Scopes und wer was aufrufen darf.
- `docs/CLI-API-PARITY.md` im Quellcode: jede Aktion der Weboberfläche mit ihrem Endpunkt und Befehl.

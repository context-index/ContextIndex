---
title: Authentifizierung
description: Wie die HTTP-API den Aufrufer erkennt (Browsersitzung, API-Schlüssel, OAuth-Zugriffstoken), der CSRF-Header, welche Endpunkte welche Rolle erfordern und der Unterschied zwischen 401 und 403.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Jeder Endpunkt von `/api/v1` ausser `GET /api/v1/health` erfordert einen authentifizierten Aufrufer. ContextIndex akzeptiert drei Arten von Anmeldedaten.
Was ein Aufrufer tun darf, hängt von der Art der Anmeldedaten **und** von der Rolle und den Projektberechtigungen des Benutzers ab.

| Anmeldedaten | Übertragung | Möglichkeiten |
|---|---|---|
| [Browsersitzung](#browser-session) | Das Cookie `ContextIndex.Auth` aus der Anmeldung unter `/account/login` | Alles, was die Rolle und die Projektberechtigungen des Benutzers erlauben. Anfragen, die den Zustand ändern, benötigen zusätzlich den [CSRF-Header](#the-csrf-header). |
| [API-Schlüssel](#api-keys) | `X-Api-Key: cix_…` oder `Authorization: Bearer cix_…` | Hängt von den [Scopes](#key-scopes) des Schlüssels ab: `read` (jeder Schlüssel) liest Endpunkte des Wissens- und Graph-Explorers, das OpenAPI-Dokument und `/mcp`; `write` ergänzt die Verwaltungs-, Indizierungs-, Chat- und Benachrichtigungsendpunkte des Eigentümers; `admin` ergänzt die Administration (nur Schlüssel von Administratoren). Immer höchstens das, was der Eigentümer darf, für die Projekte des Eigentümers (optional weniger). |
| [OAuth-Zugriffstoken](#oauth-access-tokens) | `Authorization: Bearer <access token>` | **Nur Lesezugriff**: dieselben Endpunkte wie bei einem API-Schlüssel, für die Projekte des Benutzers. Wird vom integrierten Autorisierungsserver an MCP-Clients ausgegeben. |

## Wie die Anmeldedaten ausgewählt werden {#how-the-credential-is-chosen}

Der Server prüft jede Anfrage in dieser Reihenfolge:

1. Ein `X-Api-Key`-Header oder ein `Authorization`-Header, der mit `Bearer cix_` beginnt: Die Anfrage wird als **API-Schlüssel** geprüft.
   `X-Api-Key` hat Vorrang, wenn beide vorhanden sind.
2. Andernfalls, wenn der OAuth-Server aktiviert ist (`ContextIndex:OAuth:Enabled`, standardmässig `true`) und die Anfrage
   `Authorization: Bearer <token>` mit einem nicht leeren Token enthält: Das Token wird als **OAuth-Zugriffstoken** geprüft.
3. Andernfalls wird das **Sitzungscookie** verwendet. `Authorization: Bearer` mit einem leeren Token gilt nicht als Anmeldeinformation: Ein Client mit einem leeren Tokenfeld
   funktioniert weiterhin mit der Browsersitzung (darauf beruht die API-Referenz unter `/api/docs`).

Vorhandene, aber ungültige Anmeldedaten werden nicht stillschweigend ignoriert: Die Anfrage wird mit `401` beantwortet.

## Browsersitzung {#browser-session}

Die Anmeldung an der Weboberfläche (lokales Konto unter `/account/login` oder Single Sign-on) erstellt das Sitzungscookie.

| Eigenschaft | Wert |
|---|---|
| Name | `ContextIndex.Auth` |
| Flags | `HttpOnly`, `SameSite=Lax`; `Secure` im Central-Modus immer (ausser wenn `ContextIndex:AllowInsecureHttp` auf `true` steht), andernfalls bei Anfragen über HTTPS |
| Lebensdauer | 8 Stunden, gleitend (jede Verwendung verlängert sie); ein Sitzungscookie, das nach dem Schliessen des Browsers nicht gespeichert bleibt |
| Erneute Validierung | Ungefähr jede Minute (`ContextIndex:Security:SessionRevalidationInterval`, standardmässig `00:01:00`): Ein deaktiviertes oder gesperrtes Konto, ein geändertes Passwort oder ein zurückgesetzter Sicherheitsstempel beendet die Sitzung. Wenn ein Benutzer sein eigenes Passwort ändert, beendet dies auf diese Weise sämtliche Sitzungen des Kontos, einschliesslich der aktuellen Sitzung, sowie dessen OAuth-Token; API-Schlüssel funktionieren weiterhin. |

Browsersitzungen erhalten Zugriff auf jeden Endpunkt, den ihr Benutzer verwenden darf. API-Schlüssel erhalten Zugriff auf die Verwaltungs-, Chat-, Überwachungs- und Benachrichtigungsendpunkte nur
mit dem Scope `write` und auf die Administrationsendpunkte nur mit dem Scope `admin`; OAuth-Token erhalten niemals Zugriff. Die eigenen
Anmeldedaten des Kontos (Passwort, Wiederherstellungscodes, Anmeldemethoden) werden nur in einer Browsersitzung geändert.

Bei nicht authentifizierten Aufrufen von `/api`, `/mcp` und `/openapi` leitet der Server niemals zur Anmeldeseite weiter. Jede `401`-Antwort enthält eine
`WWW-Authenticate: Bearer`-Challenge (RFC 9110), unabhängig davon, welcher Teil des Servers sie erzeugt hat. Ohne Anmeldedaten:

```text
WWW-Authenticate: Bearer realm="ContextIndex", error="invalid_token", error_description="Use an API key (X-Api-Key or Authorization: Bearer cix_...)"
```

Mit einem API-Schlüssel (`X-Api-Key` oder `Authorization: Bearer cix_...`), der unbekannt, abgelaufen oder widerrufen ist oder dessen Eigentümer deaktiviert ist:

```text
WWW-Authenticate: Bearer realm="ContextIndex", error="invalid_token", error_description="The API key is invalid, expired or revoked."
```

Ein ungültiges OAuth-Zugriffstoken auf `/mcp` erhält die OAuth-Challenge mit `resource_metadata` ([OAuth-Zugriffstoken](#oauth-access-tokens)).

Ein Skript, das einen Verwaltungsendpunkt benötigt, kann sich wie der Browser anmelden (siehe das Beispiel
[Indizierung auslösen](./index.md#example-indexing)). Verwende bevorzugt API-Schlüssel, wo Lesezugriff ausreicht.

## Der CSRF-Header {#the-csrf-header}

Über Cookies authentifizierte Anfragen, die etwas ändern (jede Methode ausser `GET`, `HEAD` und `OPTIONS`), müssen auf den Endpunkten für Verwaltung, Chat,
Überwachung, Benachrichtigungen, Projektdatenbanken und Administration folgenden Header enthalten:

```text
X-Requested-With: ContextIndex
```

Browser können diesen Header nicht ohne eine CORS-Preflight-Anfrage an den Server einer anderen Website senden. Da ContextIndex CORS nicht aktiviert, kann eine fremde
Webseite deinen Browser nicht dazu bringen, Daten in ContextIndex zu ändern. Anfragen, die mit einem API-Schlüssel oder einem OAuth-Token authentifiziert sind, sind ausgenommen (ein
Browser fügt diese niemals von sich aus hinzu), können diese Endpunkte jedoch ohnehin nicht erreichen.

Ohne den Header lautet die Antwort `403`:

```json
{ "title": "CSRF check failed", "status": 403, "detail": "Missing X-Requested-With: ContextIndex header." }
```

Die API-Referenz unter `/api/docs` füllt den Header für Vorgänge, die den Zustand ändern, vorab aus.

## API-Schlüssel {#api-keys}

API-Schlüssel sind für Skripte, CI-Jobs und MCP-Clients vorgesehen, die nur lesen. Erstelle und widerrufe sie unter <span class="ci-ui" data-key="NavApiAccess">API-Zugriff</span> in
der Weboberfläche (siehe [API-Zugriff](../user-guide/api-access.mdx)) oder über die API selbst.

### Format und Speicherung {#key-format}

- Ein Schlüssel besteht aus `cix_`, gefolgt von 43 Zeichen (32 zufällige Bytes, Base64url): zum Beispiel `cix_EXAMPLEonlyNotARealKey000000000000000000000`.
- Der **geheime Wert wird einmal angezeigt**, in der Antwort auf die Erstellung. ContextIndex speichert nur seinen SHA-256-Hash und das **Präfix** (die
  ersten 12 Zeichen, `cix_EXAMPLEo`), das in Listen zur Unterscheidung der Schlüssel angezeigt wird.
- Jeder Schlüssel hat einen Eigentümer (den Benutzer, der ihn erstellt hat, oder einen anderen Benutzer, wenn ein Administrator ihn erstellt), einen Namen, ein optionales Ablaufdatum und eine
  optionale Projektliste.

### Einen Schlüssel senden {#sending-a-key}

```bash
curl -H "X-Api-Key: cix_…" http://127.0.0.1:5184/api/v1/projects
curl -H "Authorization: Bearer cix_…" http://127.0.0.1:5184/api/v1/projects
```

Beide Header sind gleichwertig. Schreibe in `Authorization` vor dem Schlüssel `Bearer` genau so (grosses B, ein Leerzeichen).

### Was ein Schlüssel tun kann: Scopes {#key-scopes}

| Scope | Ergänzt | Wer ihn haben kann |
|---|---|---|
| `read` | Die Endpunkte des Wissens- und Graph-Explorers, `/openapi/v1.json` und `/mcp`. Jeder Schlüssel hat ihn; ein ohne Scopes erstellter Schlüssel (jeder Schlüssel, der vor der Einführung der Scopes erstellt wurde) hat nur Lesezugriff. | Alle |
| `write` | Die nicht administrativen Aktionen des Eigentümers über `/api/v1`: Projektverwaltung und Indizierung der Projekte, die der Eigentümer verwalten darf, Läufe, Chat, Überwachung lesbarer Projekte, die Benachrichtigungseinstellungen und die Sprache des Eigentümers. | Alle (er geht nie über die Rechte des Eigentümers hinaus) |
| `admin` | Administration (`/api/v1/admin/…`, Erstellen und Löschen von Projekten, Erstellen von Schlüsseln für andere Benutzer). Schliesst `write` ein. | Schlüssel von Administratoren, ohne Projektliste |

- Scopes gelten **nur für die HTTP-API**: Auf `/mcp` liest jeder Schlüssel, unabhängig von seinen Scopes.
- Änderungen der Datenbank-Infrastruktur (Verbindungen, Verwaltungsdatenbank, Projektdatenbanken) brauchen neben dem Scope `admin` auf dem Server `ContextIndex:Api:AllowInfrastructureWithApiKeys=true` (standardmässig aus); sonst antworten sie mit `403`.
- Ein Schlüssel tut nie mehr, als sein Eigentümer **jetzt** tun darf: Der `admin`-Schlüssel eines herabgestuften Administrators verliert die Administration sofort, und die
  Schlüssel eines deaktivierten Eigentümers funktionieren nicht mehr.
- Die Anmeldedaten des Eigentümers sind mit einem Schlüssel nie erreichbar: Das Ändern des Passworts, der Wiederherstellungscodes und der Anmeldemethoden erfordert eine
  Browsersitzung.
- Eine Anfrage mit einem API-Schlüssel benötigt keinen CSRF-Header (Browser senden Schlüssel nie von sich aus).

### Was ein Schlüssel lesen kann {#what-a-key-can-read}

- Ohne den Scope `write` oder `admin` hat ein Schlüssel **nur Lesezugriff**: Er erreicht die Endpunkte des Wissens- und Graph-Explorers,
  `/openapi/v1.json` und `/mcp`. Jeder andere Endpunkt antwortet mit `403`, auch bei einem Schlüssel eines Administrators.
- Ohne Projektliste liest der Schlüssel das, was sein Eigentümer **jetzt** lesen kann. Mit einer Projektliste liest er die **Schnittmenge** der Liste
  und der aktuellen Zugriffsrechte des Eigentümers: Wird dem Eigentümer eine Berechtigung entzogen, verliert auch der Schlüssel diese Berechtigung. Berechtigungsänderungen werden
  innerhalb von etwa 20 Sekunden wirksam.
- Ein Schlüssel eines deaktivierten Benutzers funktioniert nicht mehr.

### Einen Schlüssel über die API erstellen {#creating-a-key}

`POST /api/v1/account/api-keys` mit einer Browsersitzung und dem CSRF-Header (oder mit einem Schlüssel, der den Scope `admin` hat):

```json
{ "name": "CI pipeline", "projectIds": ["shop-docs"], "expiresInDays": 90, "scopes": ["write"] }
```

`projectIds`, `expiresInDays` und `scopes` sind optional (keine Liste: Zugriffsrechte des Eigentümers; kein Ablaufdatum: gültig bis zum Widerruf; keine Scopes:
nur Lesezugriff). Administratoren können `"ownerUserId"` hinzufügen, um einen Schlüssel für einen anderen Benutzer auszustellen. Ein Schlüssel mit dem Scope `admin` kann ebenfalls Schlüssel erstellen,
aber nie mit mehr Scopes, als er selbst hat. Auf dem Server stellt `contextindex api-keys create --user <name> --scope write --expires-in-days 90`
einen Schlüssel ohne Browser aus ([Remote-Modus der CLI](../cli/remote-mode.md)). Die Antwort enthält den geheimen Wert:

```json
{ "id": "dc0029b5-1898-4ca1-9d62-4a2e93e4ef55", "name": "CI pipeline", "prefix": "cix_EXAMPLEo",
  "secret": "cix_EXAMPLEonlyNotARealKey000000000000000000000", "expiresAt": "2027-02-20T21:18:44+00:00", "projectIds": ["shop-docs"] }
```

| Meldung | Status | Ursache | Lösung |
|---|---|---|---|
| <span class="ci-msg" data-key="Svc_ApiKeyNameRequired">Ein Name mit 1–100 Zeichen ist erforderlich.</span> | 400 (Feld `name`) | Leerer Name oder mehr als 100 Zeichen | Gib dem Schlüssel einen kurzen Namen. |
| <span class="ci-msg" data-key="Svc_ApiKeyExpiryRange">Die Gültigkeit muss zwischen 1 und 3650 Tagen liegen.</span> | 400 (Feld `expiresInDays`) | `expiresInDays` unter 1 oder über 3650 | Verwende 1 bis 3650 oder lasse das Feld für eine unbegrenzte Gültigkeit weg. |
| <span class="ci-msg">Unbekannte(s) Projekt(e): \{0}</span> | 400 (Feld `projectIds`) | Eine Projekt-ID in der Liste existiert nicht | Verwende die unter <span class="ci-ui" data-key="DiagRptProjects">Projekte</span> angezeigten Projekt-IDs. |
| <span class="ci-msg" data-key="Svc_ApiKeyProjectsNotReadable">Du kannst Schlüssel nur auf Projekte beschränken, die du lesen darfst.</span> | 403 | Die Liste enthält ein Projekt, das du nicht lesen kannst | Entferne es oder bitte einen Administrator um Lesezugriff. |
| <span class="ci-msg" data-key="Svc_ApiKeySignInRequired">API-Schlüssel können nur von angemeldeten Benutzern erstellt werden.</span> | 403 | Die Anfrage wurde mit einem OAuth-Token oder einem API-Schlüssel ohne den Scope `admin` gestellt | Erstelle Schlüssel mit einer Browsersitzung oder einem `admin`-Schlüssel. |
| <span class="ci-msg">Unknown scope: use read, write or admin.</span> | 400 (Feld `scopes`) | Ein anderer Scope als `read`, `write`, `admin` | Verwende diese drei. |
| <span class="ci-msg" data-key="Svc_ApiKeyAdminScopeNeedsAdministrator">Nur Schlüssel von Administratoren können den Bereich admin haben.</span> | 400 (Feld `scopes`) | Der Eigentümer ist kein Administrator | Verwende `write` oder stelle den Schlüssel für einen Administrator aus. |
| <span class="ci-msg" data-key="Svc_ApiKeyAdminScopeAllProjects">Schlüssel mit dem Bereich admin können nicht auf Projekte beschränkt werden.</span> | 400 (Feld `projectIds`) | `admin` zusammen mit einer Projektliste | Lass die Liste weg. |
| <span class="ci-msg" data-key="Svc_ApiKeyScopeExceedsCaller">Ein API-Schlüssel kann keinen Schlüssel mit mehr Bereichen erstellen, als er selbst hat.</span> | 403 | Ein `admin`-Schlüssel hat mehr angefordert, als er hat | Fordere weniger Scopes an. |
| <span class="ci-msg" data-key="Svc_ApiKeyOtherUsersAdminOnly">Nur Administratoren können Schlüssel für andere Benutzer erstellen.</span> | 403 | Erstellung eines Schlüssels für einen anderen Benutzer ohne Administratorrolle | Bitte einen Administrator darum. |

### Auflisten und widerrufen {#listing-and-revoking}

| Anfrage | Wirkung |
|---|---|
| `GET /api/v1/account/api-keys` | Deine Schlüssel: `id`, `name`, `prefix`, `ownerUserId`, `projectIds`, `createdAt`, `expiresAt`, `lastUsedAt` (wird höchstens alle 5 Minuten aktualisiert), `revokedAt`. Niemals der geheime Wert oder sein Hash. |
| `GET /api/v1/account/api-keys?all=true` | Administratoren: die Schlüssel aller Benutzer. |
| `DELETE /api/v1/account/api-keys/{id}` | Widerruft den Schlüssel sofort (`204`). Deine eigenen Schlüssel; Administratoren jeden Schlüssel. Auch der Widerruf eines bereits widerrufenen Schlüssels wird mit `204` beantwortet. |

Meldungen beim Widerruf: <span class="ci-msg" data-key="Svc_ApiKeyNotFound">API-Schlüssel nicht gefunden.</span> (`404`), <span class="ci-msg" data-key="Svc_ApiKeyCannotRevoke">Du kannst diesen Schlüssel nicht widerrufen.</span>
(`403`, der Schlüssel gehört einem anderen Benutzer und du bist kein Administrator).

Unbekannte, abgelaufene und widerrufene Schlüssel werden wie fehlende Anmeldedaten mit `401` beantwortet. Das Erstellen und Widerrufen von Schlüsseln wird im Audit-Protokoll
festgehalten (`apikey.created`, `apikey.revoked`).

## OAuth-Zugriffstoken {#oauth-access-tokens}

MCP-Clients, die OAuth unterstützen (zum Beispiel Claude Code oder VS Code), erhalten Zugriffstoken vom integrierten OAuth 2.1-Autorisierungsserver
von ContextIndex; der Benutzer meldet sich an und bestätigt den Zugriff einmal. Der Ablauf, die Clientregistrierung und die Endpunkte sind
unter [Remote-MCP über HTTP](../mcp/remote-mcp.md) beschrieben.

Dieselben Token werden von den Endpunkten des Wissens- und Graph-Explorers der HTTP-API akzeptiert:

```bash
curl -H "Authorization: Bearer <access token>" http://127.0.0.1:5184/api/v1/search?q=orders
```

Ein Token wird akzeptiert, wenn:

- seine Signatur, Verschlüsselung, Lebensdauer und sein Aussteller gültig sind und es nicht widerrufen wurde;
- seine Zielgruppe die MCP-Ressource dieses Servers ist, `<base URL>/mcp` (`ContextIndex:PublicBaseUrl`, falls gesetzt, andernfalls aus der
  Anfrage abgeleitet);
- es den Scope `contextindex.read` hat;
- sein Benutzer weiterhin existiert, aktiviert und nicht gesperrt ist und seine Anmeldedaten seit der Ausstellung des Tokens nicht geändert hat.

Token enthalten keine Rollen und haben nur Lesezugriff; einzig der Scope `mcp:write`, wenn der Benutzer ihm zugestimmt hat, erlaubt MCP-Tools von Plugins auf `/mcp`, Daten zu ändern ([Remote-MCP](../mcp/remote-mcp.md#authentication)). Zugriffstoken sind standardmässig 60 Minuten gültig (`ContextIndex:OAuth:AccessTokenLifetimeMinutes`);
Refresh-Token 14 Tage (`ContextIndex:OAuth:RefreshTokenLifetimeDays`). Ein abgelehntes Token erhält `401` mit
`WWW-Authenticate: Bearer error="invalid_token", error_description="The access token is invalid, expired or revoked.", resource_metadata="<base URL>/.well-known/oauth-protected-resource/mcp"`.

## Rollen und Projektberechtigungen {#roles-and-project-permissions}

| Rolle | Bedeutung |
|---|---|
| Administrator | Alle Projekte, die gesamte Administration. Wird bei jeder Administrationsanfrage erneut in der Datenbank geprüft, sodass ein herabgestufter oder deaktivierter Administrator den Zugriff sofort verliert. |
| Maintainer | Liest die für ihn freigegebenen Projekte und verwaltet (Einstellungen, Ordner, Indizierung) die mit **Verwalten** freigegebenen Projekte. |
| Leser | Liest die für ihn freigegebenen Projekte. |

Freigaben werden pro Projekt oder für alle Projekte an Benutzer, Rollen oder Gruppen des Identitätsanbieters vergeben: siehe
[Benutzer & Zugriff](../administration/users-and-access.mdx). Benutzer ohne Administratorrolle sehen nur freigegebene Projekte (standardmässig wird der Zugriff verweigert). Die Rolle
begrenzt jede Freigabe, unabhängig davon, auf welchem Weg sie den Benutzer erreicht: Für einen Leser zählt eine Freigabe für **Verwalten**, auch eine an eine Gruppe, als **Lesen**
([Die Rolle begrenzt jede Freigabe](../administration/users-and-access.mdx#the-role-caps-every-grant)).

## Wer was aufrufen darf {#who-may-call-what}

| Endpunkte | Browsersitzung | API-Schlüssel (Scope) | OAuth-Token |
|---|---|---|---|
| `GET /api/v1/health` | ja (anonym) | ja | ja |
| Wissen, Graph-Explorer, `/openapi/v1.json` | lesbare Projekte | lesbare Projekte, beschränkt durch die Projektliste des Schlüssels | lesbare Projekte |
| `/api/docs` (die Referenzseite) | ja | 403 | 403 |
| `GET /api/v1/manage/projects`, `GET /api/v1/manage/projects/{id}` | Projekte, die du sehen kannst (Ordnerpfade nur für Projekte, die du verwalten kannst) | `write` | 403 |
| `POST` und `DELETE /api/v1/manage/projects…` (erstellen, löschen) | Administratoren | `admin` | 403 |
| `PUT /api/v1/manage/projects/{id}`, `…/index`, `…/git`, `/api/v1/manage/runs…` | Projekte, die du verwalten kannst | `write` | 403 |
| `/api/v1/manage/projects/{projectId}/storage` (Status, Prüfung) | Projekte, die du verwalten kannst | `write` | 403 |
| `…/storage/plan`, `/change`, `/revert`, `/purge-shared-copy`, `/engine-index…` | Administratoren | `admin` | 403 |
| `/api/v1/account/api-keys` | eigene Schlüssel; Administratoren alle Schlüssel | `write` (auflisten, widerrufen); `admin` (erstellen) | 403 |
| `/api/v1/reports…` | lesbare Projekte | `write` | 403 |
| `/api/v1/chat…` | nur eigene Unterhaltungen (andere Benutzer, einschliesslich Administratoren, erhalten `404`) | `write` | 403 |
| `/api/v1/monitoring…` | lesbare Projekte; das Bestätigen von Projektwarnungen erfordert Verwaltungsberechtigung, von Systemwarnungen die Administratorrolle | `write` | 403 |
| `/api/v1/account/notifications…`, `/api/v1/account/language` | nur du selbst | `write` | 403 |
| `/api/v1/admin/…` | Administratoren | `admin` | 403 |

## 401 oder 403 {#401-or-403}

| Status | Bedeutung | Typische Ursachen |
|---|---|---|
| `401 Unauthorized` | Keine gültigen Anmeldedaten | Kein Header und keine Sitzung; ein falsch eingegebener, abgelaufener oder widerrufener API-Schlüssel; der Eigentümer des Schlüssels ist deaktiviert; ein abgelaufenes oder widerrufenes OAuth-Token |
| `403 Forbidden` | Gültige Anmeldedaten, Zugriff nicht erlaubt | Ein API-Schlüssel ohne den nötigen Scope oder ein OAuth-Token an einem Verwaltungs- oder Administrationsendpunkt; eine fehlende Rolle oder Projektberechtigung; ein fehlender CSRF-Header |
| `404 Not Found` | Wird auch für Projekte und Dokumente verwendet, die du nicht lesen kannst | Damit die Existenz anderer Projekte nicht offengelegt wird |

Die Problemdetails und ihre Texte sind unter [Fehler](./errors.md#authentication-and-authorization) aufgeführt.

## Verwandte Seiten {#related-pages}

- [HTTP-API](./index.md), [Fehler](./errors.md), [Versionierung und Limits](./versioning.md).
- [API-Zugriff](../user-guide/api-access.mdx): API-Schlüssel in der Weboberfläche.
- [Remote-MCP über HTTP](../mcp/remote-mcp.md): OAuth für MCP-Clients.
- [Benutzer & Zugriff](../administration/users-and-access.mdx) und [OAuth-Clients](../administration/oauth-clients.mdx).
- [Sicherheitshärtung](../administration/security-hardening.md).

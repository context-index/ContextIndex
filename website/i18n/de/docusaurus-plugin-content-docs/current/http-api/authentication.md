---
title: Authentifizierung
description: Wie die HTTP-API den Aufrufer erkennt (Browsersitzung, API-Schlüssel, OAuth-Zugriffstoken), der CSRF-Header, welche Endpunkte welche Rolle erfordern und der Unterschied zwischen 401 und 403.
---

Jeder Endpunkt von `/api/v1` ausser `GET /api/v1/health` erfordert einen authentifizierten Aufrufer. ContextIndex akzeptiert drei Arten von Anmeldedaten.
Was ein Aufrufer tun darf, hängt von der Art der Anmeldedaten **und** von der Rolle und den Projektberechtigungen des Benutzers ab.

| Anmeldedaten | Übertragung | Möglichkeiten |
|---|---|---|
| [Browsersitzung](#browser-session) | Das Cookie `ContextIndex.Auth` aus der Anmeldung unter `/account/login` | Alles, was die Rolle und die Projektberechtigungen des Benutzers erlauben. Anfragen, die den Zustand ändern, benötigen zusätzlich den [CSRF-Header](#the-csrf-header). |
| [API-Schlüssel](#api-keys) | `X-Api-Key: cix_…` oder `Authorization: Bearer cix_…` | **Nur Lesezugriff**: Endpunkte des Wissens- und Graph-Explorers, das OpenAPI-Dokument und `/mcp`, für die Projekte des Eigentümers (optional weniger). Niemals Verwaltung oder Administration, auch bei einem Schlüssel eines Administrators. |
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

Nur Browsersitzungen erhalten Zugriff auf die **interaktiven** Endpunkte (Verwaltung, Chat, Überwachung, Benachrichtigungen, Administration). API-Schlüssel und
OAuth-Token erhalten niemals Zugriff, unabhängig von der Rolle ihres Benutzers.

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

API-Schlüssel sind für Skripte, CI-Jobs und MCP-Clients vorgesehen, die nur lesen. Erstelle und widerrufe sie unter <span class="ci-ui">API-Zugriff</span> in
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

### Was ein Schlüssel lesen kann {#what-a-key-can-read}

- Ein Schlüssel hat **immer nur Lesezugriff**: Er erreicht die Endpunkte des Wissens- und Graph-Explorers, `/openapi/v1.json` und `/mcp`. Jeder andere
  Endpunkt antwortet mit `403`, auch bei einem Schlüssel eines Administrators.
- Ohne Projektliste liest der Schlüssel das, was sein Eigentümer **jetzt** lesen kann. Mit einer Projektliste liest er die **Schnittmenge** der Liste
  und der aktuellen Zugriffsrechte des Eigentümers: Wird dem Eigentümer eine Berechtigung entzogen, verliert auch der Schlüssel diese Berechtigung. Berechtigungsänderungen werden
  innerhalb von etwa 20 Sekunden wirksam.
- Ein Schlüssel eines deaktivierten Benutzers funktioniert nicht mehr.

### Einen Schlüssel über die API erstellen {#creating-a-key}

`POST /api/v1/account/api-keys` mit einer Browsersitzung und dem CSRF-Header:

```json
{ "name": "CI pipeline", "projectIds": ["shop-docs"], "expiresInDays": 90 }
```

`projectIds` und `expiresInDays` sind optional (keine Liste: Zugriffsrechte des Eigentümers; kein Ablaufdatum: gültig bis zum Widerruf). Die Antwort enthält den
geheimen Wert:

```json
{ "id": "dc0029b5-1898-4ca1-9d62-4a2e93e4ef55", "name": "CI pipeline", "prefix": "cix_EXAMPLEo",
  "secret": "cix_EXAMPLEonlyNotARealKey000000000000000000000", "expiresAt": "2027-02-20T21:18:44+00:00", "projectIds": ["shop-docs"] }
```

| Meldung | Status | Ursache | Lösung |
|---|---|---|---|
| <span class="ci-msg">Ein Name mit 1–100 Zeichen ist erforderlich.</span> | 400 (Feld `name`) | Leerer Name oder mehr als 100 Zeichen | Gib dem Schlüssel einen kurzen Namen. |
| <span class="ci-msg">Die Gültigkeit muss zwischen 1 und 3650 Tagen liegen.</span> | 400 (Feld `expiresInDays`) | `expiresInDays` unter 1 oder über 3650 | Verwende 1 bis 3650 oder lasse das Feld für eine unbegrenzte Gültigkeit weg. |
| <span class="ci-msg">Unbekannte(s) Projekt(e): \{0}</span> | 400 (Feld `projectIds`) | Eine Projekt-ID in der Liste existiert nicht | Verwende die unter <span class="ci-ui">Projekte</span> angezeigten Projekt-IDs. |
| <span class="ci-msg">Du kannst Schlüssel nur auf Projekte beschränken, die du lesen darfst.</span> | 403 | Die Liste enthält ein Projekt, das du nicht lesen kannst | Entferne es oder bitte einen Administrator um Lesezugriff. |
| <span class="ci-msg">API-Schlüssel können nur von angemeldeten Benutzern erstellt werden.</span> | 403 | Die Anfrage wurde mit einem API-Schlüssel oder OAuth-Token gestellt | Erstelle Schlüssel mit einer Browsersitzung. |
| <span class="ci-msg">Nur Administratoren können Schlüssel für andere Benutzer erstellen.</span> | 403 | Erstellung eines Schlüssels für einen anderen Benutzer ohne Administratorrolle | Bitte einen Administrator darum. |

### Auflisten und widerrufen {#listing-and-revoking}

| Anfrage | Wirkung |
|---|---|
| `GET /api/v1/account/api-keys` | Deine Schlüssel: `id`, `name`, `prefix`, `ownerUserId`, `projectIds`, `createdAt`, `expiresAt`, `lastUsedAt` (wird höchstens alle 5 Minuten aktualisiert), `revokedAt`. Niemals der geheime Wert oder sein Hash. |
| `GET /api/v1/account/api-keys?all=true` | Administratoren: die Schlüssel aller Benutzer. |
| `DELETE /api/v1/account/api-keys/{id}` | Widerruft den Schlüssel sofort (`204`). Deine eigenen Schlüssel; Administratoren jeden Schlüssel. Auch der Widerruf eines bereits widerrufenen Schlüssels wird mit `204` beantwortet. |

Meldungen beim Widerruf: <span class="ci-msg">API-Schlüssel nicht gefunden.</span> (`404`), <span class="ci-msg">Du kannst diesen Schlüssel nicht widerrufen.</span>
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

Token haben immer nur Lesezugriff (sie enthalten keine Rollen) und sind standardmässig 60 Minuten gültig (`ContextIndex:OAuth:AccessTokenLifetimeMinutes`);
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

| Endpunkte | Browsersitzung | API-Schlüssel | OAuth-Token |
|---|---|---|---|
| `GET /api/v1/health` | ja (anonym) | ja | ja |
| Wissen, Graph-Explorer, `/openapi/v1.json` | lesbare Projekte | lesbare Projekte, beschränkt durch die Projektliste des Schlüssels | lesbare Projekte |
| `/api/docs` (die Referenzseite) | ja | 403 | 403 |
| `GET /api/v1/manage/projects`, `GET /api/v1/manage/projects/{id}` | Projekte, die du sehen kannst (Ordnerpfade nur für Projekte, die du verwalten kannst) | 403 | 403 |
| `POST` und `DELETE /api/v1/manage/projects…` (erstellen, löschen) | Administratoren | 403 | 403 |
| `PUT /api/v1/manage/projects/{id}`, `…/index`, `…/git`, `/api/v1/manage/runs…` | Projekte, die du verwalten kannst | 403 | 403 |
| `/api/v1/manage/projects/{projectId}/storage` (Status, Prüfung) | Projekte, die du verwalten kannst | 403 | 403 |
| `…/storage/plan`, `/change`, `/revert`, `/purge-shared-copy` | Administratoren | 403 | 403 |
| `/api/v1/account/api-keys` | eigene Schlüssel; Administratoren alle Schlüssel | 403 | 403 |
| `/api/v1/reports…` | lesbare Projekte | 403 | 403 |
| `/api/v1/chat…` | nur eigene Unterhaltungen (andere Benutzer, einschliesslich Administratoren, erhalten `404`) | 403 | 403 |
| `/api/v1/monitoring…` | lesbare Projekte; das Bestätigen von Projektwarnungen erfordert Verwaltungsberechtigung, von Systemwarnungen die Administratorrolle | 403 | 403 |
| `/api/v1/account/notifications…` | nur du selbst | 403 | 403 |
| `/api/v1/admin/…` | Administratoren | 403 | 403 |

## 401 oder 403 {#401-or-403}

| Status | Bedeutung | Typische Ursachen |
|---|---|---|
| `401 Unauthorized` | Keine gültigen Anmeldedaten | Kein Header und keine Sitzung; ein falsch eingegebener, abgelaufener oder widerrufener API-Schlüssel; der Eigentümer des Schlüssels ist deaktiviert; ein abgelaufenes oder widerrufenes OAuth-Token |
| `403 Forbidden` | Gültige Anmeldedaten, Zugriff nicht erlaubt | Ein API-Schlüssel oder OAuth-Token an einem Verwaltungs- oder Administrationsendpunkt; eine fehlende Rolle oder Projektberechtigung; ein fehlender CSRF-Header |
| `404 Not Found` | Wird auch für Projekte und Dokumente verwendet, die du nicht lesen kannst | Damit die Existenz anderer Projekte nicht offengelegt wird |

Die Problemdetails und ihre Texte sind unter [Fehler](./errors.md#authentication-and-authorization) aufgeführt.

## Verwandte Seiten {#related-pages}

- [HTTP-API](./index.md), [Fehler](./errors.md), [Versionierung und Limits](./versioning.md).
- [API-Zugriff](../user-guide/api-access.mdx): API-Schlüssel in der Weboberfläche.
- [Remote-MCP über HTTP](../mcp/remote-mcp.md): OAuth für MCP-Clients.
- [Benutzer & Zugriff](../administration/users-and-access.mdx) und [OAuth-Clients](../administration/oauth-clients.mdx).
- [Sicherheitshärtung](../administration/security-hardening.md).

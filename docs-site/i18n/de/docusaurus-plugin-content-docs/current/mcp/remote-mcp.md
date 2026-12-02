---
title: Remote-MCP über HTTP
description: Der /mcp-Endpunkt des Webhosts – API-Schlüssel, der eingebettete OAuth-2.1-Autorisierungsserver mit Erkennung, PKCE, Zustimmung und dynamischer Client-Registrierung, Anfragelimits, Analyse, Konfiguration und sämtliche Fehler.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Ein laufender ContextIndex-Webhost stellt MCP über **Streamable HTTP** unter `/mcp` bereit, für Agenten auf anderen Rechnern, in Containern oder für ein
ganzes Team. Jede Anfrage wird authentifiziert, unterliegt einem Anfragelimit und ist auf die Projekte des dahinterstehenden Benutzers beschränkt. Diese Seite beschreibt, wie
Aufrufer sich authentifizieren, welche Limits gelten und was die einzelnen Fehler bedeuten.

## Der Endpunkt {#the-endpoint}

| | |
|---|---|
| Adresse | `<base URL>/mcp`, zum Beispiel `https://contextindex.example.org/mcp`. Der <span class="ci-ui" data-key="Endpoint">Endpunkt</span> auf der Seite [Integrationen &amp; MCP](./connect-a-client.md#remote-http-tab) zeigt deine Adresse an. |
| Methoden | `POST` · `GET` · `DELETE` |
| Anfrageheader | `Content-Type: application/json`, `Accept: application/json, text/event-stream` und die Zugangsdaten |
| Antwort | `text/event-stream` mit einem `message`-Ereignis pro Anfrage |
| Schalter | `ContextIndex:RemoteMcp:Enabled` (Standard `true`). Bei `false` existiert `/mcp` nicht und die Seite Entwickler zeigt eine Warnung an. |

Die Basis-URL ist `ContextIndex:PublicBaseUrl`, falls gesetzt, andernfalls das Schema und der Host der Anfrage. Setze hinter einem Reverse-Proxy
`PublicBaseUrl` (und die vertrauenswürdigen Proxys), damit die OAuth-Metadaten und generierten Codeausschnitte die öffentliche Adresse enthalten; siehe
[Betriebsmodi](../administration/deployment-modes.mdx).

## Wer darauf zugreifen darf {#authentication}

| Zugangsdaten | Übermittlung | Ergebnis |
|---|---|---|
| **API-Schlüssel** | `Authorization: Bearer cix_…` oder `X-Api-Key: cix_…` | Der Lesezugriff des Schlüsselinhabers, optional auf die Projekte des Schlüssels beschränkt |
| **OAuth-Zugriffstoken** | `Authorization: Bearer <token>` | Der Lesezugriff des angemeldeten Benutzers nach dessen Zustimmung |
| Browsersitzung | Das Sitzungscookie der Weboberfläche | Der Lesezugriff des Benutzers (nur für browserbasierte Tools desselben Ursprungs nützlich) |

Alle erlauben auf `/mcp` **nur lesenden** Zugriff: Die eingebauten Tools lesen nur, und API-Schlüssel und OAuth-Token enthalten niemals Administrator- oder Verwaltungsrechte,
auch dann nicht, wenn sie einem Administrator gehören. Berechtigungsänderungen (Freigaben, Rollen, ein deaktiviertes Konto) werden innerhalb von 20
Sekunden wirksam.

Die einzige Ausnahme ist der Scope `mcp:write` (eine Einstellung des API-Schlüssels oder ein OAuth-Scope, dem die Person zustimmt): Er
erlaubt **MCP-Tools von Plugins**, die Daten ändern, in den Projekten zu handeln, die die Person verwalten darf, sobald ein Administrator
diese Tools unter [Erweiterungspunkte](../administration/plugins.mdx#extension-points) eingeschaltet hat. Jeder solche Aufruf wird
protokolliert.

### API-Schlüssel {#api-keys}

API-Schlüssel sind die einfachsten Zugangsdaten für Agenten. Jeder Benutzer erstellt seine eigenen auf der Seite
[API-Zugriff](../user-guide/api-access.mdx) (Seitennavigation <span class="ci-ui" data-key="NavDevelopers">Entwickler</span> → <span class="ci-ui" data-key="NavApiAccess">API-Zugriff</span>)
oder mit `POST /api/v1/account/api-keys` aus einer Browsersitzung.

| Eigenschaft | Regel |
|---|---|
| Format | `cix_`, gefolgt von 43 zufälligen Zeichen (32 zufällige Bytes, Base64 URL). Nur ein SHA-256-Hash wird gespeichert. |
| Anzeige | **Einmal**, beim Erstellen des Schlüssels. Danach ist nur sein öffentliches Präfix (die ersten 12 Zeichen) sichtbar. |
| Name | 1 bis 100 Zeichen. |
| Ablauf | 1 bis 3650 Tage oder nie. Abgelaufene Schlüssel werden abgelehnt. |
| Projekte | Alle Projekte, die der Inhaber lesen kann, oder eine Auswahl davon. Der Inhaber muss jedes ausgewählte Projekt lesen können. |
| Inhaber | Wird der Inhaber deaktiviert, gesperrt oder gelöscht, wird der Schlüssel unbrauchbar. |
| Widerruf | Sofort, auf der Seite API-Zugriff oder mit `DELETE /api/v1/account/api-keys/{id}`; Administratoren können den Schlüssel jedes Benutzers widerrufen. |
| Letzte Verwendung | Wird höchstens alle 5 Minuten erfasst; wird auf den Seiten API-Zugriff und Integrationen &amp; MCP angezeigt. |

Beide Headerformen sind gleichwertig. `Authorization: Bearer` muss genau so geschrieben werden, und der Schlüssel muss mit `cix_` beginnen;
alles andere in `Authorization: Bearer` wird als OAuth-Token behandelt.

:::warning[Halte Schlüssel aus Repositorys heraus]

Konfigurationsdateien wie `.mcp.json` oder `.cursor/mcp.json` werden oft committet. Referenziere den Schlüssel über eine Umgebungsvariable
(`${CONTEXTINDEX_API_KEY}` in Claude Code, `${input:…}` in VS Code) oder bewahre die Datei ausserhalb des Repositorys auf. Einen offengelegten Schlüssel widerrufst du
auf der Seite API-Zugriff; sonst muss nichts geändert werden.

:::

### OAuth {#oauth}

ContextIndex enthält einen **OAuth-2.1-Autorisierungsserver** (OpenIddict), der der MCP-Autorisierungsspezifikation folgt. Clients,
die MCP OAuth unterstützen (Claude Code, VS Code und andere), benötigen nur die URL: Diese Clients erkennen den Server, melden den Benutzer über den
Browser an und erneuern ihre Token selbst. Kein Schlüssel muss von Hand kopiert werden. Der Server ist standardmässig eingeschaltet (`ContextIndex:OAuth:Enabled`).

#### Wie sich ein Client anmeldet {#oauth-flow}

1. Der Client ruft `/mcp` ohne Token auf und erhält `401` mit
   `WWW-Authenticate: Bearer resource_metadata="<base URL>/.well-known/oauth-protected-resource/mcp"`.
2. Der Client liest die **Metadaten der geschützten Ressource** (RFC 9728) unter dieser Adresse (auch unter
   `/.well-known/oauth-protected-resource` verfügbar):

   ```json
   {
     "resource": "https://contextindex.example.org/mcp",
     "authorization_servers": ["https://contextindex.example.org/"],
     "bearer_methods_supported": ["header"],
     "scopes_supported": ["contextindex.read", "mcp:write"],
     "resource_name": "ContextIndex",
     "resource_documentation": "https://contextindex.example.org/developers"
   }
   ```

3. Der Client liest die **Metadaten des Autorisierungsservers** unter `/.well-known/oauth-authorization-server` (oder
   `/.well-known/openid-configuration`): Aussteller, Endpunkte, `code_challenge_methods_supported: ["S256"]`, die Scopes und bei aktivierter dynamischer
   Registrierung `registration_endpoint`. Jeder Client ist öffentlich (PKCE, kein Geheimnis), daher führen `token_endpoint_auth_methods_supported`
   und `revocation_endpoint_auth_methods_supported` nur `none` auf.
4. Der Client registriert sich selbst, falls er noch keine Client-ID hat und die [dynamische Registrierung](#dynamic-client-registration) eingeschaltet ist.
5. Der Client öffnet den Browser unter `/connect/authorize` mit dem **Autorisierungscode-Flow und PKCE** (nur `S256`), den Scopes und
   `resource=<base URL>/mcp` (RFC 8707).
6. Der Benutzer meldet sich bei ContextIndex an (lokales Konto oder unternehmensweites Single Sign-on) und trifft seine Entscheidung auf der [Zustimmungsseite](#consent).
7. Der Client löst den Code unter `/connect/token` ein und erhält ein Zugriffstoken und mit `offline_access` ein Refresh-Token.
8. Der Client ruft `/mcp` mit `Authorization: Bearer <access token>` auf.

#### Endpunkte {#oauth-endpoints}

| Endpunkt | Zweck |
|---|---|
| `/.well-known/oauth-protected-resource/mcp`, `/.well-known/oauth-protected-resource` | Metadaten der geschützten Ressource (RFC 9728) |
| `/.well-known/oauth-authorization-server`, `/.well-known/openid-configuration` | Metadaten des Autorisierungsservers |
| `/.well-known/jwks` | Öffentliche Signaturschlüssel |
| `/connect/authorize` | Autorisierung (GET oder POST); meldet den Benutzer an und zeigt die Zustimmungsseite |
| `/connect/token` | Token-Endpunkt: nur die Grant-Typen `authorization_code` und `refresh_token` |
| `/connect/revoke` | Token-Widerruf (RFC 7009) |
| `/connect/register` | Dynamische Client-Registrierung (RFC 7591); antwortet mit `404`, sofern sie nicht eingeschaltet ist |

#### Scopes {#scopes}

| Scope | Anzeige auf der Zustimmungsseite | Bedeutung |
|---|---|---|
| `contextindex.read` | <span class="ci-ui" data-key="OAuthScopeRead">Wissen deiner Projekte durchsuchen und lesen</span> | Der Lesescope. Wird immer gewährt, auch wenn der Client ihn nicht anfordert. Für jedes Token erforderlich. |
| `mcp:write` | <span class="ci-ui" data-key="OAuthScopeMcpWrite">Daten in den Projekten, die du verwaltest, über MCP-Tools von Plugins ändern</span> | Nur wenn angefordert und bestätigt. Nur auf `/mcp`, für MCP-Tools von Plugins, die Daten ändern; die HTTP-API bleibt schreibgeschützt. |
| `openid` | <span class="ci-ui" data-key="OAuthScopeOpenId">Deine Identität bestätigen</span> | OpenID-Connect-Anmeldung |
| `profile` | <span class="ci-ui" data-key="OAuthScopeProfile">Deinen Benutzernamen</span> | Der Benutzername im Identitätstoken |
| `offline_access` | <span class="ci-ui" data-key="OAuthScopeOffline">verbunden bleiben, bis der Zugriff widerrufen wird (Refresh-Tokens)</span> | Stellt ein Refresh-Token aus |

Andere angeforderte Scopes werden ignoriert. Auch Clients, die vor `mcp:write` registriert wurden, dürfen ihn anfordern: ContextIndex ergänzt den Scope beim Start bei
jedem Client (protokolliert als `oauth.client-updated`); die Person entscheidet weiterhin auf der Zustimmungsseite.

#### Die Zustimmungsseite {#consent}

Nach der Anmeldung sieht der Benutzer <span class="ci-ui" data-key="OAuthConsentTitle">Anwendung autorisieren</span>:

- <span class="ci-ui">&lt;client name&gt; fordert Zugriff auf ContextIndex als &lt;user&gt; an.</span>
- <span class="ci-ui">Client-ID &lt;id&gt;; du wirst zu &lt;address&gt; zurückgeleitet.</span>: Prüfe, ob die Adresse zu deinem
  Tool gehört (bei einem lokalen Agenten `http://127.0.0.1:…` oder `http://localhost:…`).
- Bei selbst registrierten Clients eine Warnung: <span class="ci-ui" data-key="OAuthConsentDynamicWarning">Diese Anwendung hat sich selbst registriert und wurde nicht von einem
  Administrator geprüft. Fahre nur fort, wenn du diese Anmeldung selbst gestartet hast.</span>
- Die angeforderten Scopes mit ihrer Bedeutung (Tabelle oben).
- <span class="ci-ui" data-key="OAuthConsentReadOnly">Der Zugriff ist schreibgeschützt: Die Anwendung kann die für dich freigegebenen Projekte durchsuchen und lesen, aber niemals
  Daten ändern oder ContextIndex verwalten. Er endet, wenn du dein Passwort änderst oder ein Administrator die Anwendung entfernt.</span>
  Fordert der Client `mcp:write` an, ersetzt ihn eine Warnung: <span class="ci-ui" data-key="OAuthConsentMcpWrite">Die Anwendung möchte auch Daten ändern: MCP-Tools von
  Plugins dürfen in deinem Namen Inhalte in den Projekten, die du verwalten darfst, anlegen, ändern oder löschen. Jeder Aufruf wird im
  Audit-Protokoll festgehalten. Erlaube das nur Anwendungen, denen du vertraust.</span>
- Die Schaltflächen <span class="ci-ui" data-key="OAuthConsentDeny">Ablehnen</span> und <span class="ci-ui" data-key="OAuthConsentApprove">Lesezugriff erlauben</span> (mit `mcp:write`: <span class="ci-ui" data-key="OAuthConsentApproveWrite">Zugriff erlauben</span>).

Die Entscheidung wird pro Benutzer und Client gespeichert: Bei der nächsten Anmeldung desselben Clients wird die Seite übersprungen, es sei denn, der Client fordert sie
erneut an (`prompt=consent`) oder hat sich selbst registriert (selbst registrierte Clients fragen immer nach). <span class="ci-ui" data-key="OAuthConsentDeny">Ablehnen</span> gibt den
OAuth-Fehler `access_denied` an den Client zurück. Ist die Anfrage fehlerhaft oder der Client unbekannt, zeigt die Seite
<span class="ci-msg" data-key="OAuthConsentInvalid">Diese Autorisierungsanfrage ist ungültig oder die Anwendung ist nicht registriert.</span>

Die Entscheidung gilt für die zugestimmten Scopes: Fordert ein Client einen Scope an, dem noch nicht zugestimmt wurde (etwa `mcp:write`),
erscheint die Seite wieder.

#### Token {#tokens}

| | Gültigkeitsdauer | Einstellung |
|---|---|---|
| Autorisierungscode | 2 Minuten | – |
| Zugriffstoken | 60 Minuten | `ContextIndex:OAuth:AccessTokenLifetimeMinutes` (5–1440) |
| Refresh-Token | 14 Tage, bei jeder Verwendung erneuert | `ContextIndex:OAuth:RefreshTokenLifetimeDays` (1–365) |

- Zugriffstoken sind **an die Ressource gebunden**, nämlich `<base URL>/mcp` (ihre Zielgruppe), und enthalten `contextindex.read`. Diese Token funktionieren auf `/mcp`
  und auf den Leseendpunkten der [HTTP-API](../http-api/authentication.md), niemals auf Management- oder Administrationsendpunkten.
- Jede Anfrage prüft den Benutzer erneut. **Das Deaktivieren, Sperren oder Löschen des Kontos, eine Passwortänderung oder eine Rollenänderung** macht alle
  Token und Refresh-Token des Benutzers auf einmal ungültig (das Token enthält einen Fingerabdruck des Sicherheitsstempels des Kontos).
- **Das Löschen des Clients** unter <span class="ci-ui" data-key="OAuthClients">OAuth-Clients</span> widerruft seine Zustimmungen und alle seine Token.
- Clients können ihre eigenen Token unter `/connect/revoke` widerrufen.
- Token werden mit RSA-Schlüsseln signiert und verschlüsselt, die ContextIndex einmalig erzeugt und unter `<data directory>/keys/oauth-*.key` speichert,
  verschlüsselt mit ASP.NET Core Data Protection. Betreiber können stattdessen PKCS#12-Zertifikate bereitstellen (`ContextIndex:OAuth:SigningCertificatePath`,
  `EncryptionCertificatePath` und die zugehörigen Passwörter).

#### Registrierte Clients {#registered-clients}

Ein Administrator registriert OAuth-Clients unter <span class="ci-ui" data-key="NavDevelopers">Entwickler</span> → <span class="ci-ui" data-key="OAuthClients">OAuth-Clients</span>
(`/admin/oauth-clients`, siehe [OAuth-Clients](../administration/oauth-clients.mdx)) oder mit `POST /api/v1/admin/oauth-clients`. Clients
sind **öffentlich** (kein Geheimnis), müssen PKCE verwenden und dürfen nur die Grant-Typen Autorisierungscode und Refresh-Token verwenden.

| Feld | Regel und Meldung |
|---|---|
| Client-ID | Optional; wird bei leerem Feld als `mcp-` plus 20 Hexadezimalzeichen erzeugt. <span class="ci-msg">The client ID must be 3-100 characters (letters, digits, '.', '_', ':', '-').</span> Duplikat: <span class="ci-msg">An OAuth client with ID '…' already exists.</span> |
| Anzeigename | <span class="ci-msg">A display name of 1-100 characters is required.</span> Er wird auf der Zustimmungsseite angezeigt. |
| Weiterleitungs-URIs | 1 bis 10 (<span class="ci-msg">At least one redirect URI is required.</span>, <span class="ci-msg">At most 10 redirect URIs are allowed.</span>). Jede muss absolut sein (<span class="ci-msg">'…' is not an absolute URI.</span>), darf weder Fragment noch Benutzerinformationen enthalten (<span class="ci-msg">'…' must not contain a fragment or user info.</span>) und muss `https`, `http://127.0.0.1`, `http://[::1]`, `http://localhost` oder ein privates URI-Schema nach dem Reverse-Domain-Prinzip wie `com.example.app:/oauth` verwenden (andernfalls <span class="ci-msg">'…' is not allowed: use https, http://127.0.0.1, http://[::1] or http://localhost, or a reverse-domain private-use scheme.</span>). |

:::tip[Loopback-Weiterleitungs-URIs ohne Port]

Kommandozeilenagenten warten für die Weiterleitung auf einem zufälligen lokalen Port. Registriere die Loopback-Adresse **ohne Port**, zum Beispiel
`http://127.0.0.1/callback` oder `http://localhost/callback`: Eine solche URI akzeptiert jeden Port (RFC 8252). Gib dem Agenten die Client-ID, wenn er
sich nicht selbst registrieren kann.

:::

#### Dynamische Client-Registrierung {#dynamic-client-registration}

Viele MCP-Clients registrieren sich selbst (RFC 7591), statt nach einer Client-ID zu fragen. Dies ist **standardmässig ausgeschaltet**: Administratoren registrieren
Clients ausdrücklich. Schalte es mit `ContextIndex:RemoteMcp:AllowDynamicClientRegistration=true` ein. Dann gilt:

- `POST /connect/register` akzeptiert ein JSON-Dokument mit Client-Metadaten und antwortet mit `201` sowie `client_id`, `client_id_issued_at`,
  `client_name`, `redirect_uris`, `grant_types`, `response_types`, `token_endpoint_auth_method: "none"` und `scope`;
- nur öffentliche Clients (`token_endpoint_auth_method` ist `none` oder fehlt), die Grant-Typen `authorization_code` und `refresh_token`, der
  Antworttyp `code` sowie Loopback- oder HTTPS-Weiterleitungs-URIs werden akzeptiert (keine privaten URI-Schemas); der Name ist standardmässig `MCP client`
  und wird auf 100 Zeichen gekürzt;
- Registrierungen werden pro Clientadresse wie Anmeldungen begrenzt (standardmässig 10 pro 5 Minuten), im Audit-Protokoll erfasst, in
  der Client-Liste als selbst registriert markiert, und ihre Zustimmungsseite zeigt immer die Warnung.

Fehler sind OAuth-Fehlerdokumente mit Status `400`:

| `error` | `error_description` |
|---|---|
| `invalid_client_metadata` | <span class="ci-msg">The request body must be a JSON client metadata document.</span> · <span class="ci-msg">Client metadata is required.</span> · <span class="ci-msg">Only public clients (token_endpoint_auth_method=none) can be registered.</span> · <span class="ci-msg">Only the authorization_code and refresh_token grant types are supported.</span> · <span class="ci-msg">Only the code response type is supported.</span> |
| `invalid_redirect_uri` | Die Meldungen zu Weiterleitungs-URIs aus der Tabelle oben |

#### Anforderungen der OAuth-Endpunkte {#oauth-requirements}

- **HTTPS.** `/connect/*` und `/.well-known/*` beantworten unverschlüsseltes HTTP nur von Loopback-Clients (Local-Modus, Entwicklerrechner) oder wenn
  `ContextIndex:AllowInsecureHttp=true` gesetzt ist (TLS endet an einem Reverse-Proxy). Andernfalls: `400` mit
  `{"error":"invalid_request","error_description":"HTTPS is required."}`.
- **Eine feste öffentliche Adresse im Central-Modus.** Im Central-Modus ohne `ContextIndex:PublicBaseUrl` und ohne explizite
  `AllowedHosts` würde der Aussteller aus dem `Host`-Header stammen, den jeder Client frei wählt. Die OAuth-Endpunkte antworten dann mit `503`,
  `temporarily_unavailable` und <span class="ci-msg">The OAuth authorization server is unavailable: in central mode its issuer and
  resource must not be taken from the request's Host header. Configure ContextIndex:PublicBaseUrl (or explicit AllowedHosts) and
  restart the server.</span> Derselbe Text wird beim Start als Warnung protokolliert.

## Anfragelimits {#rate-limits}

| Was | Limit | Aufteilung | Einstellungen |
|---|---|---|---|
| `/mcp` und die HTTP-API | Token-Bucket: wird mit 240 Anfragen pro Minute aufgefüllt, erlaubt Lastspitzen bis zu 240 Anfragen (eine ganze Minute), bis zu 20 Anfragen warten in einer Warteschlange | API-Schlüssel, sonst Benutzer, sonst Clientadresse | `ContextIndex:RemoteMcp:RequestsPerMinute` oder `ContextIndex:RateLimiting:ApiRequestsPerMinute`, `ApiBurst` (Standard: die Anfragen pro Minute), `ApiQueueLimit` (20) |
| `/connect/authorize`, `/connect/token`, `/connect/revoke` | 60 pro Minute | Clientadresse | – |
| `/connect/register` (und Anmeldung) | 10 pro 5 Minuten | Clientadresse | `ContextIndex:RateLimiting:AuthPermitLimit`, `AuthWindow` |

Eine abgelehnte Anfrage erhält `429 Too Many Requests` mit `Retry-After` (Sekunden) und einem Problemdokument: Titel
<span class="ci-msg">Too many requests</span>, Detail <span class="ci-msg">Too many requests. Wait before retrying.</span> Der lokale
stdio-Server hat kein Anfragelimit. Die Angaben zur HTTP-API findest du unter [Versionierung und Limits](../http-api/versioning.md).

## Analyse {#analytics}

Jeder Tool-Aufruf wird auf beiden Transportwegen für die [MCP-Analyse](../user-guide/mcp-analytics.mdx) erfasst: Tool-Name, Transport (`http` oder
`stdio`), Ergebnis (Erfolg, Fehler, abgebrochen), Dauer, Grösse der Argumente und des Ergebnisses sowie eine geschätzte Token-Anzahl des Ergebnisses
(Zeichen ÷ 4) und das Projekt, wenn der Aufruf genau eines nennt. Der Aufrufer wird nur anhand der authentifizierten Zugangsdaten identifiziert:
Benutzer-ID, API-Schlüssel-**ID**, OAuth-Client-ID und Authentifizierungsmethode. **Argumente und Ergebnisse werden niemals gespeichert.**

Der `clientInfo`-Name, den ein Client über sich selbst meldet, wird als nicht vertrauenswürdige Bezeichnung gespeichert, solange <span class="ci-ui" data-key="StoreMcpClientLabels">MCP-Client-Bezeichnungen speichern</span>
eingeschaltet ist (Überwachungseinstellungen; druckbares ASCII, höchstens 64 Zeichen). Abgelehnte MCP-Anfragen (401/403) lösen eine Warnbenachrichtigung
aus, wenn es mindestens 20 in 15 Minuten gibt (`mcpAuthFailureWarningCount`).

## Skriptbasierte HTTP-Clients {#scripted-clients}

MCP-Clients wie Claude Code und VS Code initialisieren ihre Sitzung selbst. Ein Skript oder ein kleines Programm, das `/mcp` direkt
aufruft, muss dasselbe tun. `/mcp` arbeitet für Clients, die sich initialisieren, mit Sitzungen: Eine Anfrage mit dem Header
`MCP-Protocol-Version`, aber ohne gültigen `Mcp-Session-Id`, wird mit `400` beantwortet, denn nur eine `initialize`-Anfrage darf eine
Sitzung eröffnen.

1. **Sende zuerst `initialize`.** Sende dabei keinen `Mcp-Session-Id`. Die Antwort enthält einen `Mcp-Session-Id`-Header: Bewahre seinen Wert auf.
2. **Sende `notifications/initialized`** mit dem Sitzungs-Header, danach deine Anfragen.
3. **Sende `Mcp-Session-Id` und `MCP-Protocol-Version` bei jeder weiteren Anfrage.** Verwende die Protokollversion, die du in `initialize` gesendet hast.
4. **Bei `404` ist die Sitzung abgelaufen** (oder der Server wurde neu gestartet): Führe `initialize` erneut aus und verwende die neue Sitzungs-ID.

Eine Anfrage ohne `MCP-Protocol-Version` und ohne Sitzung wird für die Aufrufe `tools/list`, `tools/call` und `ping` angenommen. Deshalb funktioniert
auch das einzeilige `curl` aus [Einen Coding-Agenten verbinden](./connect-a-client.md) weiterhin. Skripte, die den Header senden, müssen initialisieren.

```bash
# 1. Initialize; the Mcp-Session-Id header of the response identifies the session
curl -s -D headers.txt https://contextindex.example.org/mcp \
  -H "Authorization: Bearer cix_YOUR_API_KEY" \
  -H "Content-Type: application/json" \
  -H "Accept: application/json, text/event-stream" \
  -d '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"my-script","version":"1.0"}}}'
SESSION=$(grep -i '^mcp-session-id:' headers.txt | cut -d' ' -f2 | tr -d '\r')

# 2. Confirm the initialization, then call a tool with the session header
curl -s https://contextindex.example.org/mcp \
  -H "Authorization: Bearer cix_YOUR_API_KEY" \
  -H "Mcp-Session-Id: $SESSION" \
  -H "MCP-Protocol-Version: 2025-06-18" \
  -H "Content-Type: application/json" \
  -H "Accept: application/json, text/event-stream" \
  -d '{"jsonrpc":"2.0","method":"notifications/initialized"}'
curl -s https://contextindex.example.org/mcp \
  -H "Authorization: Bearer cix_YOUR_API_KEY" \
  -H "Mcp-Session-Id: $SESSION" \
  -H "MCP-Protocol-Version: 2025-06-18" \
  -H "Content-Type: application/json" \
  -H "Accept: application/json, text/event-stream" \
  -d '{"jsonrpc":"2.0","id":2,"method":"tools/list"}'
```

```python
import requests

URL = "https://contextindex.example.org/mcp"
PROTOCOL = "2025-06-18"
HEADERS = {
    "Authorization": "Bearer cix_YOUR_API_KEY",
    "Content-Type": "application/json",
    "Accept": "application/json, text/event-stream",
}

def post(payload, session=None):
    headers = dict(HEADERS)
    if session:
        headers["Mcp-Session-Id"] = session
        headers["MCP-Protocol-Version"] = PROTOCOL
    response = requests.post(URL, headers=headers, json=payload, timeout=30)
    response.raise_for_status()  # 400 and 404 raise here; see the table below
    return response

init = post({"jsonrpc": "2.0", "id": 1, "method": "initialize",
              "params": {"protocolVersion": PROTOCOL, "capabilities": {},
                         "clientInfo": {"name": "my-script", "version": "1.0"}}})
session = init.headers["Mcp-Session-Id"]
post({"jsonrpc": "2.0", "method": "notifications/initialized"}, session)
print(post({"jsonrpc": "2.0", "id": 2, "method": "tools/list"}, session).text)  # an event stream
```

Die Antwort ist ein Event-Stream, wie auf [Einen Coding-Agenten verbinden](./connect-a-client.md) beschrieben. Beende eine Sitzung, die du nicht
mehr brauchst, mit `DELETE /mcp` und dem Header `Mcp-Session-Id`.

## Fehler {#errors}

Probleme mit der Anfrage selbst sind HTTP-Statuscodes; Probleme innerhalb eines Tool-Aufrufs sind **Tool-Ergebnisse** mit `isError: true` (siehe die
[Tool-Referenz](./tools.md#errors)).

| Status | Wann | Was du tun kannst |
|---|---|---|
| `401` mit `WWW-Authenticate: Bearer resource_metadata="…"` | Keine Zugangsdaten | Sende einen API-Schlüssel oder lass den Client den OAuth-Flow durchlaufen. |
| `401` mit `error="invalid_token"`, `error_description="The access token is invalid, expired or revoked."` | Ein OAuth-Token, das abgelaufen, widerrufen, für eine andere Ressource ausgestellt oder ohne `contextindex.read` ist oder dessen Benutzer sich geändert hat | Der Client erneuert das Token oder meldet sich erneut an. |
| `401` mit `WWW-Authenticate: Bearer realm="ContextIndex", error="invalid_token", error_description="The API key is invalid, expired or revoked."` | Ein unbekannter, abgelaufener oder widerrufener API-Schlüssel oder der Schlüsselinhaber ist deaktiviert | Erstelle einen neuen Schlüssel. |
| `404` | `RemoteMcp:Enabled=false` oder ein Proxy leitet `/mcp` nicht weiter | Schalte es ein oder korrigiere den Proxy. |
| `400` mit dem Text `Bad Request: A new session can only be created by an initialize request.` | Eine Anfrage mit `MCP-Protocol-Version`, aber ohne gültigen `Mcp-Session-Id`, wie sie ein Skript sendet, das nicht initialisiert hat | Sende zuerst `initialize`; siehe [Skriptbasierte HTTP-Clients](#scripted-clients). |
| `404` nach einer ausgestellten Sitzung | Die Sitzung ist abgelaufen oder der Server wurde neu gestartet | Initialisiere erneut; siehe [Skriptbasierte HTTP-Clients](#scripted-clients). |
| `406` | Im `Accept`-Header fehlt `application/json` oder `text/event-stream` | Sende beide. |
| `429` | Anfragelimit | Warte `Retry-After` Sekunden. |
| `400` / `503` auf `/connect/*` | HTTPS- oder `PublicBaseUrl`-Anforderung | Siehe [Anforderungen der OAuth-Endpunkte](#oauth-requirements). |

## Konfiguration {#configuration}

| Schlüssel | Standard | Wirkung |
|---|---|---|
| `ContextIndex:RemoteMcp:Enabled` | `true` | Stellt `/mcp` bereit. |
| `ContextIndex:RemoteMcp:RequestsPerMinute` | `240` | Rate des Token-Buckets für API und MCP. |
| `ContextIndex:RemoteMcp:AllowDynamicClientRegistration` | `false` | Erlaubt die Selbstregistrierung nach RFC 7591 unter `/connect/register`. |
| `ContextIndex:OAuth:Enabled` | `true` | Der eingebettete Autorisierungsserver und OAuth-Token auf `/mcp` und der Lese-API. |
| `ContextIndex:OAuth:AccessTokenLifetimeMinutes` | `60` | 5–1440. |
| `ContextIndex:OAuth:RefreshTokenLifetimeDays` | `14` | 1–365. |
| `ContextIndex:OAuth:SigningCertificatePath` / `…Password`, `EncryptionCertificatePath` / `…Password` | – | PKCS#12-Zertifikate anstelle der erzeugten Schlüssel. |
| `ContextIndex:PublicBaseUrl` | – | Öffentliche Adresse; legt den Aussteller und die Ressource `<PublicBaseUrl>/mcp` fest. Für OAuth im Central-Modus erforderlich, sofern `AllowedHosts` nicht explizit gesetzt ist. |
| `ContextIndex:AllowInsecureHttp` | `false` | Akzeptiert unverschlüsseltes HTTP auf den OAuth-Endpunkten (TLS an einem Proxy). |

Bei Umgebungsvariablen wird `:` zu `__` (zum Beispiel `ContextIndex__RemoteMcp__AllowDynamicClientRegistration=true`). Alle Schlüssel:
[Konfigurationsreferenz](../administration/configuration-reference.mdx).

## Verwandte Seiten {#related-pages}

- [Einen Coding-Agenten verbinden](./connect-a-client.md).
- [Tool-Referenz](./tools.md).
- [API-Zugriff](../user-guide/api-access.mdx) und [OAuth-Clients](../administration/oauth-clients.mdx).
- [Authentifizierung der HTTP-API](../http-api/authentication.md).
- [Sicherheitshärtung](../administration/security-hardening.md).

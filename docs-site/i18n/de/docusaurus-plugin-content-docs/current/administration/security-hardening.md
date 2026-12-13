---
title: Sicherheitshärtung
description: Eine Checkliste für den Betrieb von ContextIndex als Teamserver – TLS und Proxys, Anmeldung, Quellen, Datenbankrollen mit minimalen Berechtigungen, Geheimnisse und der Schlüsselbund, ausgehende Verbindungen, Plugins, Überwachung und Audit.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

ContextIndex ist auf einem einzelnen Rechner standardmässig sicher: Im Local-Modus lauscht es nur auf `127.0.0.1`, stellt ausser der Updateprüfung
(eine Anfrage pro Tag an die GitHub-Releases-API ohne Installationsdaten, standardmässig aktiviert und einfach auszuschalten) keine ausgehenden Verbindungen her,
ausser wenn ein Administrator dies veranlasst, und speichert seine Geheimnisse verschlüsselt. Ein **Teamserver** (Central-Modus) ist für andere erreichbar und erfordert deshalb
einige bewusste Entscheidungen. Diese Seite enthält die Checkliste; die verlinkten Seiten erläutern die einzelnen Punkte.

## Was ContextIndex selbst übernimmt {#built-in}

| Bereich | Integrierter Schutz |
|---|---|
| Netzwerk | Im Local-Modus bindet sich ContextIndex an `127.0.0.1:5184` und akzeptiert nur die `Host`-Namen `localhost`, `127.0.0.1` und `[::1]` (Schutz vor DNS-Rebinding). Im Central-Modus kommen HSTS, sichere Cookies und die Verarbeitung weitergeleiteter Header ausschliesslich von vertrauenswürdigen Proxys hinzu. |
| Antworten | Sicherheitsheader auf jeder Seite: eine Content-Security-Policy, `X-Frame-Options: DENY`, `X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer`, `Permissions-Policy`; `Cache-Control: no-store` für die API und MCP; Fehler ohne Stacktraces. |
| Konten | Passwörter mit mindestens 12 Zeichen, mit PBKDF2 gehasht; ein Konto wird nach 5 fehlgeschlagenen Anmeldungen für 15 Minuten gesperrt (direkte Anmeldungen vom lokalen Rechner im Local-Modus unterliegen einer Ratenbegrenzung, führen aber nie zu einer Sperre). Sitzungen gelten für 8 Stunden mit gleitender Verlängerung und werden jede Minute mit der Benutzerdatenbank abgeglichen (`ContextIndex:Security:SessionRevalidationInterval`). Wird ein Benutzer deaktiviert oder werden seine Berechtigungen herabgestuft, enden seine Sitzungen daher innerhalb dieses Zeitraums. Optionale zweite Faktoren (Authenticator-App, Passkey, Code per E-Mail oder SMS) sowie passwortlose Passkeys und Anmeldelinks, mit einer Richtlinie, die einen zweiten Faktor verlangen kann ([Anmeldemethoden](./sign-in-methods)). |
| Erster Start | Jede Ersteinrichtung erfordert ein einmaliges Einrichtungs-Token, das nur in der Konsole und im Protokoll des Servers ausgegeben wird, 30 Minuten gültig ist, als Hash gespeichert und gelöscht wird, sobald der erste Administrator existiert. Es gibt keinen Schalter zum Deaktivieren ([Passwortwiederherstellung](./password-recovery#the-setup-token)). |
| Vergessene Passwörter | 10 einmalige Wiederherstellungscodes pro lokalem Konto (als Hashes gespeichert), ein Link zum Zurücksetzen per E-Mail nur bei nachweislich funktionierendem E-Mail-Versand, Zurücksetzen durch Administratoren und über die Befehlszeile auf dem Server. Antworten geben nie preis, ob ein Konto existiert ([Passwortwiederherstellung](./password-recovery)). |
| Ratenbegrenzungen | Anmeldung, Einrichtung, Wiederherstellungscodes, Zurücksetzen des Passworts, zweiter Schritt und Anmeldelinks: 10 Versuche pro 5 Minuten und Adresse; falsche Wiederherstellungscodes und Codes für den zweiten Schritt zusätzlich 5 pro Konto in 15 Minuten. API und MCP: ein Token-Bucket pro API-Schlüssel, Benutzer oder Adresse (standardmässig 240 pro Minute). Suchen, Auswirkungsanalysen und Berichte in der Benutzeroberfläche: 4 gleichzeitig pro Benutzer. Abgelehnte Anfragen erhalten `429` mit `Retry-After`. |
| Zugriff | Der Projektzugriff wird verweigert, solange er nicht gewährt wurde, und bei jeder Abfrage geprüft; unbekannte und nicht zugängliche Projekte erscheinen gleich. API-Schlüssel erlauben nur Lesezugriff, sofern für sie nicht der Scope `write` oder `admin` gewählt wurde (nur HTTP-API; `admin` nur für Administratoren); OAuth-Tokens erlauben nur Lesezugriff. `mcp:write` erlaubt ausschliesslich Plugin-MCP-Tools, Daten zu ändern. |
| Quellen | Nur Administratoren bestimmen, was gelesen wird; Quellordner müssen unterhalb der erlaubten Stammverzeichnisse liegen; das Datenverzeichnis wird immer abgelehnt. Git läuft ohne Shell, Eingabeaufforderungen oder Hilfsprogramme für Anmeldedaten und führt niemals Repository-Filter oder Hooks aus. |
| Geheimnisse | Passwörter für Datenbankverbindungen, Kanalgeheimnisse und OAuth-Schlüssel werden mit dem Data-Protection-Schlüsselbund verschlüsselt, nie erneut angezeigt, nie protokolliert und nie in Diagnosepakete aufgenommen. |
| Ausgehende Verbindungen | Keine externen KI-Dienste. Ausgehende Verbindungen entstehen nur durch Aktionen eines Administrators (Modelldownloads mit festgelegten Prüfsummen, Git-Remotes, die Websuche im Chat nach ihrer Aktivierung), für die [Updateprüfung](./updates#update-check), solange sie aktiviert ist (standardmässig aktiviert: eine Anfrage pro Tag an die GitHub-Releases-API ohne Installationsdaten), für den konfigurierten Identitätsanbieter und die Benachrichtigungskanäle sowie für die [anonyme Nutzungsstatistik](./usage-statistics), solange diese aktiviert ist (nur Zählwerte; die Seite zeigt den genauen Bericht). |

## Checkliste für einen Teamserver {#checklist}

### Netzwerk und TLS {#network-and-tls}

- Betreibe ContextIndex im **Central-Modus**: `ContextIndex__DeploymentMode=Central` ([Local- und Central-Modus](./deployment-modes)).
- Stelle ausschliesslich **HTTPS** bereit. Terminiere TLS an einem Reverse-Proxy (nginx, Traefik, IIS, ein Cloud-Load-Balancer) oder weise Kestrel ein Zertifikat zu
  (`Kestrel:Certificates:Default:Path`).
- Trage bei Betrieb hinter einem Proxy diesen unter `ContextIndex__TrustedProxies__0` oder `ContextIndex__TrustedNetworks__0` (CIDR) ein. Setze
  `ContextIndex__AllowInsecureHttp=true` **nur**, wenn der Proxy über ein privates Netzwerk per unverschlüsseltem HTTP mit ContextIndex kommuniziert.
- Setze `ContextIndex__PublicBaseUrl` auf die externe Adresse. Damit legst du den OAuth-Aussteller und die MCP-Ressource fest; ohne diese Einstellung werden beide
  aus dem `Host`-Header der Anfrage abgeleitet.
- Setze `AllowedHosts` auf die Namen des Servers (zum Beispiel `contextindex.example.org`), damit Anfragen für andere Hostnamen abgelehnt werden.
- Mache den Server nur dann über das Internet erreichbar, wenn du es benötigst; ein VPN oder ein internes Netzwerk ist die sicherere Standardeinstellung.

### Anmeldung und Zugriff {#sign-in-and-access}

- Verwende den Identitätsanbieter deines Unternehmens ([Single Sign-on](./single-sign-on)) und ordne Gruppen Rollen zu (`AdministratorGroups`,
  `MaintainerGroups`). Lass `AutoProvisionUsers` nur aktiviert, wenn sich jedes Mitglied des Verzeichnisses als Leser anmelden darf.
- Halte die Anzahl der Administratoren klein, erteile Maintainern *Verwalten* nur für ihre eigenen Projekte und gewähre *Lesen* pro Projekt oder Gruppe
  statt für alle Projekte ([Benutzer & Zugriff](./users-and-access)).
- Verlange für lokale Konten unter [Anmeldemethoden](./sign-in-methods) mindestens für Administratoren einen zweiten Faktor; bevorzuge Passkeys und
  Authenticator-Apps und lass SMS deaktiviert, sofern eine bessere Möglichkeit besteht. Stelle HTTPS mit einem Hostnamen bereit, damit Passkeys funktionieren, und lege die
  Relying-Party-ID (`PublicBaseUrl` oder `ContextIndex:Passkeys`) fest, bevor Benutzer Passkeys registrieren.
- Richte E-Mail ein und teste den Versand ([Benachrichtigungen](./notifications#e-mail-smtp)), damit Benutzer vergessene Passwörter selbst zurücksetzen können. Sorge dafür, dass es mindestens
  zwei Administratoren gibt, die ihre Wiederherstellungscodes gespeichert haben ([Passwortwiederherstellung](./password-recovery)).
- Schliesse die Ersteinrichtung direkt nach der Installation ab: Bis dahin ist das Einrichtungs-Token im Serverprotokoll der Schlüssel zur Installation.
- Halte `ContextIndex:Oidc:MaxSessionLifetime` kurz genug, damit entfernte Gruppenmitgliedschaften wirksam werden (standardmässig ein Tag).
- Lass `ContextIndex:RemoteMcp:AllowDynamicClientRegistration` deaktiviert und registriere MCP-Clients ausdrücklich
  ([OAuth-Clients](./oauth-clients)).
- Bitte Benutzer, für API-Schlüssel ein Ablaufdatum und eine Projektbeschränkung festzulegen und sie auf Lesezugriff zu belassen, solange kein Skript etwas ändern muss
  ([API-Zugriff](../user-guide/api-access)).
- Schalte den [Client-Agent](./client-agents) nur für die Benutzer ein, die ihn brauchen (zugelassene Rollen, Gruppen oder Benutzer seiner Richtlinie). Seine
  Geräte-Tokens funktionieren nur im Agent-Protokoll, werden bei jeder Anfrage gegen die Datenbank geprüft, alle 7 Tage rotiert und widerrufen das Gerät,
  wenn ein ersetztes Token erneut verwendet wird. Widerrufe die Geräte eines verlorenen Computers sofort; das Löschen eines Benutzers widerruft alle seine Geräte.

### Quellen {#sources}

- Konfiguriere `ContextIndex:AllowedSourceRoots`: Im Central-Modus wird kein Quellordner akzeptiert, bis Stammverzeichnisse festgelegt sind. Verwende eigens dafür vorgesehene
  Ordner mit Klonen, keine Benutzerverzeichnisse.
- Beschränke für Spiegel entfernter Repositorys die Hosts mit `ContextIndex:Git:AllowedRemoteHosts` und verwende einen Deploy-Schlüssel über
  `ContextIndex:Git:SshCommand` (`ssh -i /keys/deploy_key -o IdentitiesOnly=yes -o BatchMode=yes`), niemals einen persönlichen Schlüssel.
- Führe ContextIndex unter dem Eigentümer der Repositorys aus, statt `CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES` zu setzen.
- Lass die Worktree-Richtlinie auf *Automatisch*: Im Central-Modus blockiert sie Projekte, die Worktrees desselben Repositorys mischen
  ([Einstellungen](./settings#indexing-defaults)).
- Client-Agent: Leg den Inhaltsspeicher (`ContextIndex:ClientAgents:StorageDirectory`) auf ein verschlüsseltes Volume und sichere ihn mit dem Datenverzeichnis; er enthält den synchronisierten Quellcode aller Mitarbeitenden. Jeder Benutzer hat einen eigenen Bereich, benannt nach einem verschlüsselten Hash der Benutzer-ID, und keine Anfrage verrät, was ein anderer Benutzer speichert ([Sync-Protokoll des Client-Agents](../developer-guide/client-agent-protocol#isolation)).

### Datenbanken {#databases}

- Verwende PostgreSQL für einen Teamserver, mit einer eigenen Rolle für ContextIndex statt des Superusers.
- Verwende für Projektdatenbanken eine Bereitstellungsrolle mit `CREATEDB` (ohne Superuser-Rechte) und eine separate **Laufzeitrolle** ohne diese Berechtigung
  ([Datenbankverbindungen](./database-connections)). ContextIndex liest und schreibt Projektdatenbanken ausschliesslich mit der Laufzeitrolle.
- Verschlüssle die Verbindung zum Datenbankserver: <span class="ci-ui" data-key="TlsMode">SSL/TLS-Modus</span> *Verlangen* mit
  <span class="ci-ui" data-key="CertificateValidation">Zertifikatsprüfung</span> *Zertifizierungsstelle und Hostname* sowie dem Stammzertifikat des Servers in
  `<data>/certificates`, wenn es sich nicht im Vertrauensspeicher des Systems befindet.
- Bewahre die Verbindungszeichenfolge in einer Umgebungsvariable oder einem Geheimnisspeicher auf, niemals in einer versionierten `appsettings.json`.
- Lass `ContextIndex:Database:Migrations:AutomaticUpgrade` auf `Safe`, damit ein PostgreSQL-Schema erst aktualisiert wird, nachdem du eine
  Sicherung bestätigt hast.

### Geheimnisse und der Schlüsselbund {#secrets-and-the-key-ring}

- Beschränke den Zugriff auf das [Datenverzeichnis](./data-directory) auf das Dienstkonto: Es enthält die Datenbank, die Spiegel und den Schlüsselbund.
- Konfiguriere unter Linux und macOS `ContextIndex:DataProtection:CertificatePath` (PFX), damit der Schlüsselbund im Ruhezustand verschlüsselt ist. Unter Windows
  schützt DPAPI ihn für das Dienstkonto; behalte dieses Konto bei einer Migration bei.
- Weise dem OAuth-Server bei Bedarf eigene Zertifikate zu (`ContextIndex:OAuth:SigningCertificatePath`,
  `…:EncryptionCertificatePath`).
- Sichere `keys/` zusammen mit den Datenbanken und schütze Sicherungen genauso gut wie den Server selbst: Die Sicherungen enthalten den Schlüsselbund.

### Ausgehende Verbindungen {#outbound-connections}

- In abgeschotteten oder regulierten Umgebungen: `ContextIndex:Updates:Allowed=false` (die Updateprüfung ist standardmässig aktiviert), `ContextIndex:Chat:WebSearchAllowed=false`,
  Nutzungsstatistik deaktivieren ([Anonyme Nutzungsstatistik](./usage-statistics) oder `ContextIndex:UsageStatistics:Endpoint` auf einen leeren
  Wert setzen) und `ContextIndex:Models:DownloadBaseUrl` sowie `ContextIndex:Chat:DownloadBaseUrl` auf einen internen Spiegel verweisen lassen.
- Beschränke Modelldownloads auf Hosts, denen du vertraust (`ContextIndex:Chat:AllowedDownloadHosts`).
- Verwende HTTPS-Endpunkte für Webhooks und TLS für SMTP ([Benachrichtigungen](./notifications)).
- ONNX Runtime, das die lokalen Embedding-Modelle ausführt, sammelt in seinen offiziellen Builds standardmässig Nutzungsdaten für Microsoft. ContextIndex schaltet das ab, bevor ONNX Runtime startet: unter Linux und macOS und in Windows-Builds mit der CPU-Laufzeit. Der Standard-Build für Windows (DirectML) hat keinen solchen Schalter: Sein Startereignis (Laufzeitversion, CPU, Arbeitsspeicher) wird weiterhin in die Windows-Ereignisablaufverfolgung geschrieben; spätere Ereignisse sind abgeschaltet.

### Plugins {#plugins}

- Schalte `ContextIndex:Plugins:Enabled` aus (`false`), wenn du kein Plugin benötigst: Plugins laufen im ContextIndex-Prozess mit dessen Berechtigungen. Geladen werden nur Plugins, die ein Administrator freigegeben hat.
- Gib Plugins anhand ihres Hashs frei und setze `ContextIndex:Plugins:Signing:RequireTrustedSignature=true` mit den Schlüsseln deiner Herausgeber
  ([Plugins](./plugins)).

### Überwachung und Audit {#monitoring-and-audit}

- Konfiguriere einen Benachrichtigungskanal für Administratoren und lass die Sicherheitsereignisse (Kontosperren nach fehlgeschlagenen Anmeldungen, administrative Änderungen)
  aktiviert ([Benachrichtigungen](./notifications)).
- Prüfe das [Audit-Protokoll](./security-and-audit) regelmässig und passe die *Audit-Aufbewahrung* an deine Richtlinie an
  ([Einstellungen](./settings#privacy-and-retention)).
- Lass *Text von Suchanfragen speichern* deaktiviert, solange du es nicht benötigst: Suchanfragen können sensible Begriffe enthalten.
- Halte ContextIndex aktuell: Lass die Updateprüfung aktiviert (der Standard) oder verfolge die Veröffentlichungen ([Updates](./updates)).

## Verwandte Seiten {#related-pages}

- [Local- und Central-Modus](./deployment-modes).
- [Konfigurationsreferenz](./configuration-reference).
- [Das Datenverzeichnis](./data-directory).
- [Sicherheit & Audit](./security-and-audit).

---
title: "PostgreSQL mit pgvector"
description: "Verwende einen PostgreSQL-Server für die Verwaltungsdatenbank und die Projektdatenbanken: Serveranforderungen, die Bereitstellungsrolle mit CREATEDB, die optionale Laufzeitrolle, pgvector in template1, TLS, das Verbindungsbudget und die Anbindung von ContextIndex."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

ContextIndex kann seine Daten auf einem PostgreSQL-Server statt in SQLite-Dateien speichern. Dies ist die empfohlene Einrichtung für Teamserver, für viele
gleichzeitige Benutzer und für sehr grosse Projekte: Die Vektoren bleiben mit einem HNSW-Index (pgvector) in der Datenbank, statt in den
Arbeitsspeicher geladen zu werden. Die Stichwortsuche findet und gewichtet Ergebnisse genau wie unter SQLite ([Stichwortsuche unter
PostgreSQL](../administration/database#keyword-search-on-postgresql)), sodass ein Projekt auf beiden dieselben Ergebnisse liefert.

PostgreSQL wird an zwei voneinander unabhängigen Stellen verwendet:

| Was | Wo ausgewählt | Hinweise |
|---|---|---|
| **Verwaltungsdatenbank** (Benutzer, Einstellungen, Projekte, Indizierungsläufe) | Bei der [Ersteinrichtung](../getting-started/first-run-setup#postgresql), per Konfiguration oder später unter Administration → Datenbank | Eine Datenbank, standardmässig `contextindex`. Bei einem späteren Wechsel beginnst du mit einer leeren Datenbank. |
| **Projektdatenbanken** (eine pro Projekt) | Der gespeicherte Server unter **Administration → Datenbankverbindungen**; pro Projekt im Projektassistenten oder mit *Datenbank wechseln* | Jedes Projekt erhält auf diesem Server eine eigene Datenbank `ci_<project-id>_<hash>`. |

Du kannst beides kombinieren: eine SQLite-Verwaltungsdatenbank mit PostgreSQL-Projektdatenbanken oder umgekehrt. Die Ersteinrichtung
speichert den angegebenen Server auch unter Datenbankverbindungen, sodass neue Projekte ihn sofort verwenden können.

## Serveranforderungen {#server-requirements}

| Anforderung | Grund | Geprüft durch |
|---|---|---|
| PostgreSQL **13 oder neuer** | Erforderliche Funktionen des Schemas | <span class="ci-ui" data-key="CheckServerVersion">PostgreSQL-Version</span> |
| Die Erweiterung **pgvector** ist auf dem Server installiert | Vektoren und ihr HNSW-Index | <span class="ci-ui" data-key="CheckPgvectorAvailable">pgvector verfügbar</span> |
| pgvector ist in `template1` aktiviert (oder ein Superuser oder pgvector ist als vertrauenswürdig markiert) | Eine neue Projektdatenbank muss pgvector aktivieren können; pgvector ist keine vertrauenswürdige Erweiterung | <span class="ci-ui" data-key="CheckPgvectorInstallable">pgvector in neuen Datenbanken</span> |
| Eine Rolle mit **CREATEDB** (der Bereitstellungsbenutzer) | Jedes Projekt erhält eine eigene Datenbank, die von dieser Rolle erstellt wird und ihr gehört | <span class="ci-ui" data-key="CheckCreateDatabase">Recht zum Anlegen von Datenbanken</span> |
| Genügend Verbindungen (`max_connections`) | Jeder ContextIndex-Prozess unterhält Verbindungspools | Der Abschnitt *Verbindungen* unter Datenbankverbindungen |

Die Installation von pgvector unter Windows, Debian/Ubuntu, Red Hat, macOS, Docker und bei verwalteten Cloud-Diensten wird unter
[pgvector ist nicht verfügbar](../troubleshooting/pgvector-not-available#install-pgvector) Schritt für Schritt beschrieben.

## 1. PostgreSQL und pgvector installieren {#1-install-postgresql-and-pgvector}

| Plattform | PostgreSQL | pgvector |
|---|---|---|
| Debian, Ubuntu | `sudo apt install postgresql-17` aus dem [PostgreSQL-APT-Repository](https://wiki.postgresql.org/wiki/Apt) | `sudo apt install postgresql-17-pgvector` |
| Red Hat, Rocky, Alma, Fedora | das [PostgreSQL-Yum-Repository](https://www.postgresql.org/download/linux/redhat/) | `sudo dnf install pgvector_17` |
| Windows | das EDB-Installationsprogramm | mit den Visual Studio C++-Tools kompilieren ([Schritte](../troubleshooting/pgvector-not-available#windows-edb-installer)) |
| macOS | Homebrew oder Postgres.app | `brew install pgvector`; in Postgres.app enthalten |
| Docker | das Image `pgvector/pgvector:pg17` (oder eine andere Hauptversion) | enthalten; das Compose-Overlay von ContextIndex bereitet alles vor ([Docker](./docker#postgresql-composereleasepostgresyaml)) |
| Verwalteter Cloud-Dienst | PostgreSQL 13+ des Anbieters | die Erweiterung `vector` in den Einstellungen des Anbieters aktivieren |

Ersetze `17` durch deine Hauptversion. Jede Version ab 13 funktioniert; verwende eine aktuelle Version.

## 2. Rollen erstellen {#2-create-the-roles}

Verbinde dich als Superuser (zum Beispiel mit `sudo -u postgres psql`) und führe Folgendes aus:

```sql
-- The provisioning user: creates and owns the project databases and their schema. Not a superuser.
CREATE ROLE contextindex LOGIN CREATEDB PASSWORD 'choose-a-long-password';

-- Optional, recommended: the runtime user for all reads and writes. No CREATEDB.
CREATE ROLE contextindex_runtime LOGIN PASSWORD 'choose-another-long-password';

-- pgvector for every database created from now on (new databases are copies of template1).
\c template1
CREATE EXTENSION IF NOT EXISTS vector;
```

| Rolle | Berechtigungen | Verwendet für |
|---|---|---|
| Bereitstellungsbenutzer (`contextindex`) | `LOGIN CREATEDB` | Erstellen und Besitzen von Projektdatenbanken, Migrieren ihres Schemas (Wissensschema, HNSW-Index pro Embedding-Modell). Bei PostgreSQL als Verwaltungsdatenbank gehört ihm auch diese Datenbank. |
| Laufzeitbenutzer (`contextindex_runtime`, optional) | nur `LOGIN` | Alle Lese- und Schreibzugriffe auf die Projektdatenbanken. ContextIndex erteilt ihm für jede neue Projektdatenbank `CONNECT` (wird `PUBLIC` entzogen), `SELECT, INSERT, UPDATE, DELETE` auf die Tabellen und `USAGE, SELECT` auf die Sequenzen, auch als Standardberechtigungen. Kein DDL. |

Ohne Laufzeitbenutzer übernimmt der Bereitstellungsbenutzer alles. Ein Superuser funktioniert ebenfalls als Bereitstellungsbenutzer, aber die Prüfung zeigt dann
<span class="ci-ui">'postgres' ist ein Superuser (eine Rolle mit nur CREATEDB genügt und ist sicherer).</span> ContextIndex erteilt niemandem
`CREATEDB`- oder Superuser-Rechte.

## 3. Verbindung erlauben {#3-allow-the-connection}

Wenn ContextIndex auf einem anderen Rechner als PostgreSQL läuft:

```ini title="postgresql.conf"
listen_addresses = '*'          # or the server's address
ssl = on                        # with ssl_cert_file and ssl_key_file
```

```text title="pg_hba.conf"
# TYPE   DATABASE  USER                               ADDRESS          METHOD
hostssl  all       contextindex,contextindex_runtime  10.0.0.20/32     scram-sha-256
```

`all` ist erforderlich, weil jedes Projekt eine neue Datenbank (`ci_…`) erstellt und die Prüfungen auch eine Verbindung zur Wartungsdatenbank
`postgres` und zu `template1` herstellen. Lade die PostgreSQL-Konfiguration anschliessend neu (`SELECT pg_reload_conf();`).

## 4. TLS {#4-tls}

| Modus | Bedeutung |
|---|---|
| <span class="ci-ui" data-key="TlsRequire">Verlangen</span> | Verschlüsselt. Mit der Zertifikatsprüfung <span class="ci-ui" data-key="ValidateFull">Zertifizierungsstelle und Hostname</span> (Standard), <span class="ci-ui" data-key="ValidateCa">Zertifizierungsstelle</span> oder <span class="ci-ui" data-key="ValidateNone">Keine (nur verschlüsseln)</span>. |
| <span class="ci-ui" data-key="TlsPrefer">Bevorzugen (TLS, wenn angeboten)</span> | Verschlüsselt, wenn der Server TLS anbietet; das Zertifikat wird nicht geprüft. |
| <span class="ci-ui" data-key="TlsDisable">Deaktivieren (unverschlüsselt)</span> | Kein TLS. Nur auf demselben Rechner oder innerhalb eines Docker-Netzwerks. |

Lege für ein Serverzertifikat deiner eigenen Zertifizierungsstelle das Stammzertifikat (`.crt`, `.pem` oder `.cer`) im
Ordner `certificates` des [Datenverzeichnisses](../administration/data-directory) ab und wähle es als <span class="ci-ui" data-key="RootCertificate">Stammzertifikat</span>.
Andernfalls wird der Zertifikatsspeicher des Betriebssystems verwendet. Die Ersteinrichtung bietet die drei Modi mit vollständiger Prüfung
gegen den Zertifikatsspeicher des Betriebssystems an; ein Stammzertifikat kannst du später unter Datenbankverbindungen auswählen.

## 5. ContextIndex verbinden {#5-connect-contextindex}

### Bei der Ersteinrichtung {#in-the-first-run-setup}

Wähle <span class="ci-ui" data-key="SetupUsePostgres">Stattdessen PostgreSQL verwenden</span>, gib Host, Port, den Bereitstellungsbenutzer, sein Passwort, den Namen der Verwaltungsdatenbank
und den TLS-Modus ein und wähle <span class="ci-ui" data-key="SetupUsePostgresSubmit">Testen und PostgreSQL verwenden</span>. Alle Felder und Prüfungen werden unter
[Ersteinrichtung](../getting-started/first-run-setup#postgresql) erklärt.

### Per Konfiguration {#by-configuration}

Lege für automatisierte Bereitstellungen oder Container-Bereitstellungen die Verwaltungsdatenbank über Umgebungsvariablen fest:

```bash
ContextIndex__Database__Provider=PostgreSql
ContextIndex__Database__ConnectionString="Host=db.example.org;Port=5432;Database=contextindex;Username=contextindex;Password=<password>;SSL Mode=VerifyFull;Maximum Pool Size=20"
```

Die Verbindungszeichenfolge verwendet das Npgsql-Format. Die Datenbank wird beim ersten Start durch die Migrationen erstellt, falls sie noch nicht existiert.
Die Konfiguration hat dann Vorrang vor der Einrichtungsseite und vor Administration → Datenbank. Bewahre das Passwort in Umgebungsvariablen oder einem
Geheimnisspeicher auf, nicht in einer Datei im Repository. Die CLI liest dieselben Umgebungsvariablen.

### Projektdatenbanken: Datenbankverbindungen {#project-databases-database-connections}

Unter **Administration → Datenbankverbindungen** hat die einzige PostgreSQL-Verbindung der Installation diese Felder:

| Feld | Standardwert | Bedeutung |
|---|---|---|
| <span class="ci-ui" data-key="HostOrIp">Hostname oder IP-Adresse</span> | – | Der Server |
| <span class="ci-ui" data-key="Port">Port</span> | 5432 | 1 bis 65535 |
| <span class="ci-ui" data-key="ProvisioningUser">Bereitstellungsbenutzer</span> | – | <span class="ci-ui" data-key="ProvisioningUserHint">Benötigt CREATEDB; besitzt die Projektdatenbanken und ihr Schema.</span> |
| <span class="ci-ui" data-key="Password">Passwort</span> | – | <span class="ci-ui" data-key="PasswordRequiredHint">Wird verschlüsselt gespeichert und nie wieder angezeigt.</span> Beim Bearbeiten leer: Das gespeicherte Passwort bleibt erhalten. |
| <span class="ci-ui" data-key="RuntimeUser">Laufzeitbenutzer (empfohlen)</span> | leer | <span class="ci-ui" data-key="RuntimeUserHint">Eine eingeschränkte Rolle ohne CREATEDB für alle Lese- und Schreibzugriffe; leer = Bereitstellungsbenutzer.</span> |
| <span class="ci-ui" data-key="RuntimePassword">Passwort der Laufzeitrolle</span> | – | Aktiviert, wenn ein Laufzeitbenutzer eingegeben ist |
| <span class="ci-ui" data-key="TlsMode">SSL/TLS-Modus</span> | Verlangen | <span class="ci-ui" data-key="TlsModeHint">TLS für Server, die über ein Netzwerk erreicht werden, verlangen.</span> |
| <span class="ci-ui" data-key="CertificateValidation">Zertifikatsprüfung</span> | Zertifizierungsstelle und Hostname | Nur bei Verlangen |
| <span class="ci-ui" data-key="RootCertificate">Stammzertifikat</span> | Zertifikatsspeicher des Betriebssystems | Dateien im Ordner `certificates` |
| <span class="ci-ui" data-key="ConnectionTimeout">Verbindungs-Timeout</span> | 15 s | 1 bis 300 s |
| <span class="ci-ui" data-key="MaintenanceDatabase">Wartungsdatenbank</span> | `postgres` | <span class="ci-ui" data-key="MaintenanceDatabaseHint">Für serverweite Prüfungen und CREATE DATABASE (meist postgres).</span> |

<span class="ci-ui" data-key="TestConnection">Verbindung testen</span> führt elf Prüfungen durch und ändert nichts auf dem Server. <span class="ci-ui" data-key="AllowProvisioningProbe">Bereitstellungstest erlauben</span>
erstellt zusätzlich eine temporäre Datenbank `ci_probe_…`, aktiviert pgvector, verwendet eine Tabelle (als Laufzeitbenutzer)
und entfernt sie wieder. <span class="ci-ui" data-key="SaveChanges">Änderungen speichern</span> (in der Speicherleiste, die nach einer Änderung erscheint) prüft zuerst und verweigert das Speichern eines Bereitstellungsbenutzers ohne CREATEDB.
Alle Prüfungen und Meldungen mit ihrer Lösung: [PostgreSQL-Verbindungsprüfungen schlagen fehl](../troubleshooting/postgresql-connection). Die Seite
selbst: [Datenbankverbindungen](../administration/database-connections).

Wähle anschliessend PostgreSQL als Standard für neue Projekte im Abschnitt *Neue Projekte* derselben Seite oder pro Projekt im
Projektassistenten (<span class="ci-ui" data-key="KnowledgeDatabase">Wissensdatenbank</span>).

## Das Verbindungsbudget {#the-connection-budget}

Jeder ContextIndex-Prozess (der Webhost, jeder CLI-Befehl und jeder lokale MCP-Server) hat eigene Verbindungspools:

| Pool | Standardgrösse |
|---|---|
| Verwaltungsdatenbank | Npgsql-Standardwert **Maximum Pool Size von 100**, sofern die Verbindungszeichenfolge keinen Wert festlegt |
| Projektdatenbanken | `PostgresMaxOpenDatabases` (14) × (`PostgresMaxPoolSizePerDatabase` (5) + 1 für den Schemaeigentümer bei Verwendung eines Laufzeitbenutzers) = **84** pro Prozess (70 ohne Laufzeitbenutzer) |

PostgreSQL akzeptiert standardmässig 100 Verbindungen (`max_connections`), davon sind 3 für Superuser reserviert. Mehrere Prozesse können
diese Grenze überschreiten; neue Verbindungen schlagen dann mit `sorry, too many clients already` fehl. Datenbankverbindungen zeigt den ungünstigsten Fall deiner Einrichtung im
Abschnitt *Verbindungen* (<span class="ci-ui" data-key="DbConnBudgetExceeded">Dem Server können die Verbindungen ausgehen</span>) und die möglichen Anpassungen an:

- Setze `Maximum Pool Size=20` (oder einen ähnlichen Wert) in der Verbindungszeichenfolge der Verwaltungsdatenbank;
- senke `ContextIndex:Storage:PostgresMaxPoolSizePerDatabase` oder `ContextIndex:Storage:PostgresMaxOpenDatabases`;
- erhöhe `max_connections` auf dem Server (das Docker-Compose-Overlay setzt 200) oder schalte einen Pooler wie PgBouncer davor;
- betreibe weniger ContextIndex-Prozesse gleichzeitig mit Verbindungen zu diesem Server.

## Upgrades und Sicherungen {#upgrades-and-backups}

- ContextIndex **sichert keine PostgreSQL-Datenbanken**. Sichere sie mit `pg_dump` (oder den Sicherungen deiner Plattform oder einer zeitpunktbezogenen
  Wiederherstellung): die Verwaltungsdatenbank und jede Projektdatenbank (`ci_…`).
- Standardmässig **verweigert** der Webhost das Upgrade des Schemas einer PostgreSQL-Datenbank. Erstelle eine Sicherung und führe dann
  `contextindex migrate --confirm-backup` mit der neuen Version aus. Siehe [Upgrade](./upgrading#postgresql-direct-installation-or-server).
- **Wissensschema-Version 2** (Stichwortsuche, die genau wie SQLite findet und gewichtet) benötigt ebenfalls dieses bestätigte Upgrade:
  `contextindex migrate --confirm-backup`. Der Schritt fügt nur zwei Spalten hinzu; die bestehenden Chunks werden im Hintergrund ergänzt, und
  die Suche funktioniert währenddessen durchgehend. Siehe [Stichwortsuche unter PostgreSQL](../administration/database#keyword-search-on-postgresql).
- Der Schlüsselbund im Datenverzeichnis entschlüsselt die gespeicherten Passwörter: Sichere ihn zusammen mit den Dumps. Siehe
  [Sicherung und Wiederherstellung](./backup-and-restore#postgresql).

## Verwandte Seiten {#related-pages}

- [pgvector ist nicht verfügbar](../troubleshooting/pgvector-not-available)
- [PostgreSQL-Verbindungsprüfungen schlagen fehl](../troubleshooting/postgresql-connection)
- [Docker und Docker Compose](./docker)
- [Datenbankverbindungen](../administration/database-connections) und [Datenbank](../administration/database)

---
title: "Docker und Docker Compose"
description: "ContextIndex in einem Container ausführen: das Image, die Compose-Dateien für SQLite und PostgreSQL mit pgvector, alle .env-Variablen, die dedizierte PostgreSQL-Rolle, Ports, Volumes, Quellen, Modelle, Backups und Probleme."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

## Der ganze Stack mit einer Startdatei {#the-full-stack}

Eine Startdatei startet alles, ohne dass du eine Datei bearbeitest:

| Teil | Was du bekommst |
|---|---|
| ContextIndex | Das veröffentlichte Image der Version, gehärtet (Root-Dateisystem nur lesend, keine Capabilities), nur auf **http://127.0.0.1:5184**. |
| PostgreSQL mit pgvector | Ein eigener Container mit zufälligen Passwörtern in `.env`; jedes neue Projekt erhält eine eigene Datenbank. |
| Deine Ordner | Beim ersten Start ein Ordnerdialog (Windows) oder eine Frage (Linux, macOS): *Welcher Ordner enthält deine Projekte?* Der Ordner wird **nur lesend** eingebunden; führe die Startdatei erneut aus, um einen weiteren hinzuzufügen. |
| GPU | Mit einer NVIDIA-Karte, die in Docker funktioniert, das Image `<version>-gpu-nvidia` mit denselben Daten; sonst die CPU. |

Starte `start-contextindex.ps1` (Windows) oder `start-contextindex.sh` (Linux, macOS) aus `contextindex-<version>-docker.zip` der Version:
siehe [Am einfachsten](#start-file).

Das Container-Image führt den Webhost aus (Oberfläche, API, Remote-MCP, Indizierung im Hintergrund) und enthält die CLI. Das Repository hat fünf
Compose-Dateien:

| Datei | Verwendung |
|---|---|
| `compose.release.yaml` | Ein **veröffentlichtes** Image mit einer expliziten Version, SQLite, gehärtet (Root-Dateisystem nur lesend, keine Capabilities). Für den täglichen Einsatz. |
| `compose.release.postgres.yaml` | Overlay für `compose.release.yaml`: PostgreSQL mit pgvector, mit einer dedizierten Anwendungsrolle. |
| `compose.release.gpu.yaml` | Overlay für `compose.release.yaml`: das NVIDIA-GPU-Image `<version>-gpu-nvidia` mit **denselben** Daten- und Modell-Volumes. Die Startdatei fügt es selbst hinzu. |
| `compose.yaml` | Das **aus dem Quellcode erstellte** Image (`docker/Dockerfile`), SQLite. Für Entwicklung und Tests. |
| `compose.postgres.yaml` | Overlay für `compose.yaml`: PostgreSQL mit pgvector. |

Die PostgreSQL-Overlays binden das Initialisierungsskript `docker/postgres/initdb/10-contextindex.sh` aus dem Repository ein: Belasse den Ordner `docker/`
neben den Compose-Dateien.
Das Archiv `contextindex-<version>-docker.zip` der Version enthält diese Dateien am richtigen Ort, zusammen mit den
[Startdateien](#start-file); ein Klon des Repositorys auf dem Release-Tag geht auch.

## Am einfachsten: eine Startdatei (PostgreSQL) {#start-file}

Du brauchst Docker: unter Windows und macOS Docker Desktop, unter Linux Docker Engine mit dem Compose-Plugin ab Version 2.17.
Lade `contextindex-<version>-docker.zip` aus der Version herunter, entpacke es und starte die Startdatei im entpackten Ordner.

Windows (PowerShell):

```powershell
powershell -ExecutionPolicy Bypass -File .\start-contextindex.ps1
```

Linux und macOS:

```bash
sh start-contextindex.sh
```

Die Startdatei:

1. schreibt `.env` mit der Version des Downloads und zufälligen Datenbankpasswörtern, nur für deinen Benutzer lesbar; sie gibt sie nie aus;
2. fragt, welcher Ordner deine Projekte enthält: Unter Windows öffnet sich ein Ordnerdialog (*Welcher Ordner enthält deine Projekte?*;
   Abbrechen überspringt), unter Linux und macOS gibst du den Pfad ein (leer überspringt). Dabei bindet sie den Ordner **nur lesend** unter
   `/sources/<name>` ein. Die Startdatei lehnt ein ganzes Laufwerk, Ordner des Betriebssystems und einen Ordner ab, der den Startordner (mit `.env`)
   enthält, und fragt nach, bevor sie deinen ganzen Benutzerordner teilt;
3. verwendet die GPU, wenn eine NVIDIA-Karte in Docker funktioniert (ein kurzer Testcontainer entscheidet): das Image
   `<version>-gpu-nvidia` mit `compose.release.gpu.yaml` und denselben Daten-Volumes; sonst, oder wenn dieser Start fehlschlägt, die CPU.
   `CONTEXTINDEX_GPU=off` bleibt bei der CPU;
4. lädt die Images herunter und startet ContextIndex mit PostgreSQL (`compose.release.yaml` mit `compose.release.postgres.yaml`);
5. wartet, bis ContextIndex antwortet, öffnet **http://127.0.0.1:5184** und zeigt die Befehle für das
   [Einrichtungs-Token](../getting-started/first-run-setup#the-setup-token) und zum Beenden.

Du kannst sie jederzeit erneut ausführen: `.env` und deine Daten bleiben erhalten. Die Passwörter in `.env` öffnen deine Datenbank:
Fehlt die Datei, bricht die Startdatei ab, statt neue Passwörter zu erzeugen. Ist Port 5184 belegt, setze `CONTEXTINDEX_PORT` in
`.env` und starte sie erneut. Für ein Upgrade kopierst du `.env` in den Ordner des neuen Downloads und folgst [Upgrade](./upgrading#docker).

PostgreSQL enthält die Verwaltungsdatenbank von ContextIndex und bei einer Installation mit der Startdatei auch die
Datenbanken deiner Projekte: Jedes neue Projekt erhält ohne weiteren Schritt eine eigene Datenbank. Beim ersten Start wird der
mitgelieferte Server unter **Administration → Datenbankverbindungen** gespeichert (die Rolle `contextindex` erstellt die
Datenbanken; `contextindex_runtime`, die keine erstellen kann, liest und schreibt darin) und wird zum Standard für neue Projekte.
Du kannst das dort jederzeit ändern: Ein späterer Start überschreibt deine Wahl nicht, und vorhandene Projekte bleiben, wo sie
sind. In einem Ordner, dessen `.env` du selbst geschrieben hast, ändert sich nichts; siehe
[Projektdatenbanken auf PostgreSQL](#project-databases-on-postgresql).

**Deine Ordner.** Jeder spätere Start fragt, ob du einen weiteren Ordner hinzufügen willst (Enter: nein); mit einem neuen Ordner wird der
ContextIndex-Container neu erstellt, die Daten-Volumes bleiben. Ohne Konsole (eine geplante Aufgabe, `-NonInteractive`) fragt sie nichts;
`CONTEXTINDEX_ADD_FOLDER=<pfad>` fügt einen Ordner aus einem Skript hinzu. Die Ordner stehen in `host-folders.txt`, einer pro Zeile (lösche
eine Zeile und führe die Startdatei erneut aus, um einen zu entfernen); daraus schreibt die Startdatei `compose.host-folders.yaml`.

In ContextIndex öffnet <span class="ci-ui" data-key="FolderBrowse">Durchsuchen</span> neben jedem Ordnerfeld (Projekt hinzufügen, Quellen eines Projekts) <span class="ci-ui" data-key="FolderBrowseTitle">Ordner auswählen</span>: die Ordner, die du geteilt
hast, mit ihren Pfaden auf deinem Computer (`C:\Users\me\source\shop`), nur Ordnernamen. Einen Pfad deines Computers, den du einfügst,
übersetzt ContextIndex in seinen Pfad im Container (`/sources/source/shop`). Für einen Ordner, den du nicht geteilt hast, erscheint <span class="ci-msg" data-key="SourcePathHostFolderNotShared">D:\docs ist ein Ordner deines Computers, den ContextIndex in Docker nicht sieht. Führe die Startdatei (start-contextindex) erneut aus und füge diesen Ordner oder einen übergeordneten Ordner hinzu, oder binde ihn in deiner Compose-Datei ein; wähle ihn dann erneut.</span>
Unter Windows in Docker eingebundene Ordner melden keine Dateiänderungen; Projekte im Modus *Überwachen* prüfen sie deshalb jede Minute.

:::warning
`contextindex backup` enthält die in PostgreSQL gespeicherten Projekte nicht: Sichere sie mit `pg_dump` ([Backup und Wiederherstellung](./backup-and-restore#docker)).
:::

:::info[Weniger Prozessoren oder keine Grafikkarte in Docker unter Windows]

ContextIndex in Docker sieht die Prozessoren, den Arbeitsspeicher und die Grafikkarte der Linux-VM von Docker, nicht die des PCs. Zeigt
es weniger Prozessoren als der PC hat oder keine Grafikkarte, liegt die Grenze höchstwahrscheinlich bei Docker:
- **Prozessoren und Arbeitsspeicher** (Docker Desktop mit WSL 2, die Voreinstellung): lege sie in `%UserProfile%\.wslconfig` fest,
  Abschnitt `[wsl2]`, Schlüssel `processors=` und `memory=`, führe dann `wsl --shutdown` aus und starte Docker Desktop neu. Ohne diese
  Datei erhält WSL 2 alle logischen Prozessoren und die Hälfte des Arbeitsspeichers. Mit dem Hyper-V-Backend: Docker Desktop,
  **Settings → Resources → Advanced**.
- **Grafikkarte:** Die Startdatei verwendet eine NVIDIA-Karte selbst, wenn sie in Docker funktioniert (ein aktueller NVIDIA-Treiber,
  Docker Desktop mit WSL 2). Docker Desktop reicht nur NVIDIA-Karten an Container weiter; mit einer AMD- oder Intel-Grafikkarte bleibt der
  Container auf der CPU.
- **Oder führe ContextIndex direkt unter Windows aus**, wo es jeden Prozessor und die Grafikkarte sieht: Das bei der Anmeldung gestartete
  Archiv ([geplante Aufgabe](./windows#5-start-automatically-at-sign-in)) behält die GPU für den KI-Chat; das MSI installiert einen
  Windows-Dienst, der den KI-Chat oft auf der CPU ausführt ([Als Windows-Dienst ausführen](./windows#run-as-a-windows-service)).

:::

## Schnellstart {#quick-start}

Zum Ausprobieren genügt ein einziges `docker run`. Lade das Image der aktuellen Version herunter (`linux/amd64` und `linux/arm64`):

```bash
docker pull ghcr.io/context-index/contextindex:0.9.0-beta.4
```

Starte es mit einem benannten Volume für die Daten und einem deiner Ordner, nur lesend, unter `/sources`:

```bash
docker run -d --name contextindex --restart unless-stopped \
  -p 127.0.0.1:5184:8080 \
  -v contextindex-data:/data \
  -v /home/me/src/shop:/sources/shop:ro \
  ghcr.io/context-index/contextindex:0.9.0-beta.4
```

In PowerShell beendest du die Zeilen mit einem Backtick (`` ` ``) statt mit `\` und gibst den Ordner des Hosts als `C:\src\shop` an.

Lies das einmalige Einrichtungs-Token aus dem Protokoll, öffne **http://127.0.0.1:5184** und gib es in der Ersteinrichtung ein:

```bash
docker logs contextindex     # ContextIndex has no users yet. First-run setup token: XXXXX-XXXXX-XXXXX-XXXXX (valid until …)
```

Das Token ist 30 Minuten gültig; `docker exec contextindex contextindex setup-token --new` stellt ein neues aus (siehe [Das Einrichtungs-Token](../getting-started/first-run-setup#the-setup-token)). In ContextIndex registrierst du den Ordner mit seinem Container-Pfad (`/sources/shop`). `docker ps` zeigt den Container als `healthy`, sobald er antwortet.

Für den täglichen Einsatz nimm [`compose.release.yaml`](#sqlite-composereleaseyaml): Es hält die Version in `.env` fest, speichert die Modelle in einem eigenen Volume und härtet den Container (Root-Dateisystem nur lesend, keine Capabilities). Compose legt eigene Volumes an und beginnt deshalb mit einer neuen Installation; entferne zuerst den Container des Schnellstarts (`docker rm -f contextindex`), denn beide verwenden den Port 5184.

## Das Image {#the-image}

| Eigenschaft | Wert |
|---|---|
| Name | `ghcr.io/context-index/contextindex`, Tags `X.Y.Z` (sowie `X.Y` und `latest` für die neueste stabile Version; die Compose-Dateien verwenden nie `latest`), `X.Y.Z-beta.N` für eine Vorabversion, zum Beispiel `0.9.0-beta.4` |
| Plattformen | `linux/amd64`, `linux/arm64` |
| NVIDIA-GPU | `X.Y.Z-gpu-nvidia` (`linux/amd64`): dasselbe Image für NVIDIA-Karten, signiert und attestiert wie die anderen; die [Startdatei](#start-file) wählt es selbst |
| Basis | `mcr.microsoft.com/dotnet/aspnet:11.0` (Ubuntu 26.04), per Digest fixiert |
| Benutzer | der Benutzer `app` ohne Root-Rechte (UID 1654) |
| Port | `8080` im Container (`ASPNETCORE_URLS=http://+:8080`) |
| Daten | das Volume `/data` (`ContextIndex__DataDirectory=/data`) |
| Modus | `ContextIndex__DeploymentMode=Local` |
| Pakete | `git`, `curl` (Zustandsprüfung), `libgomp1` (lokaler KI-Chat), `libvulkan1` und `mesa-vulkan-drivers` (Vulkan für GPUs) |
| Zustandsprüfung | `curl -fsS http://localhost:8080/api/v1/health` alle 30 s (die Compose-Dateien prüfen `/health`) |
| CLI | `contextindex` (`/usr/local/bin/contextindex`), mit demselben Datenverzeichnis |

Im Standardcontainer laufen Embeddings und lokaler Chat auf der CPU. Für eine physische GPU wähle bei AMD oder Intel das Profil `gpu-vulkan`, bei NVIDIA das Profil `gpu-nvidia` mit NVIDIA Container Toolkit und Vulkan-ICD.

Das NVIDIA Container Toolkit verwendet standardmässig `compute,utility`. Damit kann `nvidia-smi` die GPU anzeigen, auch wenn der NVIDIA-Vulkan-Treiber und sein Manifest (ICD) fehlen. Der lokale Chat und WebGPU-Embeddings benötigen diesen Treiber. Ergänze beim Erstellen des Containers den Befehl `docker run` um `--gpus all -e NVIDIA_DRIVER_CAPABILITIES=compute,utility,graphics`. Verwende auf Kaggle oder in einem Kubernetes-Cluster mit fest vorgegebenen Treiberfunktionen das NVIDIA-Beschleunigungspaket (CUDA), sofern es verfügbar ist.

Mit der [Startdatei](#start-file) brauchst du nichts davon: Die Startdatei erkennt eine NVIDIA-Karte, die in Docker funktioniert, und fügt
`compose.release.gpu.yaml` hinzu (Image `<version>-gpu-nvidia`, alle GPUs, der Vulkan-Treiber). Es behält die Daten- und Modell-Volumes
von `compose.release.yaml`, sodass ein Wechsel zwischen CPU und GPU alles behält (`compose.gpu.yaml` baut aus dem Quellcode und hat eigene
Volumes).

Überprüfe ein veröffentlichtes Image, bevor du es verwendest (optional):

```bash
gh attestation verify oci://ghcr.io/context-index/contextindex:<version> --repo context-index/ContextIndex
cosign verify ghcr.io/context-index/contextindex@sha256:<digest> \
  --certificate-identity-regexp '^https://github.com/context-index/ContextIndex/' \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
```

## SQLite: `compose.release.yaml` {#sqlite-composereleaseyaml}

### 1. Die Datei `.env` {#1-the-env-file}

Erstelle `.env` neben den Compose-Dateien. Committe sie niemals.

```bash title=".env"
CONTEXTINDEX_IMAGE=ghcr.io/context-index/contextindex
CONTEXTINDEX_VERSION=<version>
# CONTEXTINDEX_PORT=5184
```

### 2. Deine Quellen einbinden {#2-mount-your-sources}

Bearbeite die `volumes` des Dienstes `contextindex` und binde jeden Ordner, den du indizieren möchtest, **nur lesend** unter `/sources` ein:

```yaml
    volumes:
      - contextindex-data:/data
      - contextindex-models:/data/models
      - /home/me/src/shop:/sources/shop:ro
      - /home/me/docs:/sources/docs:ro
```

In ContextIndex registrierst du anschliessend die **Container-Pfade** (`/sources/shop`), nicht die Pfade des Hosts.

### 3. Starten {#3-start}

```bash
docker compose -f compose.release.yaml up -d
docker compose -f compose.release.yaml logs contextindex        # the one-time setup token
```

Öffne **http://127.0.0.1:5184**. Anfragen erreichen den Container über die Portzuordnung von Docker und gelten deshalb nie als lokal: Die
Ersteinrichtung fragt nach dem Einrichtungs-Token, wie jede Ersteinrichtung. Kopiere es aus dem umrahmten Banner oder der Protokollzeile
`ContextIndex has no users yet. First-run setup token: XXXXX-XXXXX-XXXXX-XXXXX (valid until …)`. Es ist 30 Minuten gültig; ein neues
Token erhältst du über <span class="ci-ui" data-key="SetupTokenRequest">Neues Token anfordern</span> auf der Einrichtungsseite oder mit
`docker compose -f compose.release.yaml exec contextindex contextindex setup-token --new` (das bisherige Token wird ungültig). Siehe
[Das Einrichtungs-Token](../getting-started/first-run-setup#the-setup-token).

Oder erstelle den Administrator im Container, ohne Browser:

```bash
docker compose -f compose.release.yaml exec contextindex contextindex setup-admin admin
```

### 4. Das Embedding-Modell herunterladen {#4-download-the-embedding-model}

In der Oberfläche (KI → Modelle & Embeddings) oder mit:

```bash
docker compose -f compose.release.yaml exec contextindex contextindex models download
```

Modelle werden in einem eigenen Volume, `contextindex-models`, gespeichert und bleiben dadurch beim Zurücksetzen des Daten-Volumes und bei Upgrades erhalten.

### Was die Release-Datei festlegt {#what-the-release-file-sets}

| Einstellung | Wert | Grund |
|---|---|---|
| `ports` | `127.0.0.1:${CONTEXTINDEX_PORT:-5184}:8080` | Nur auf der Loopback-Schnittstelle des Hosts veröffentlicht. |
| `volumes` | `contextindex-data:/data`, `contextindex-models:/data/models` | Daten und Modelle bleiben erhalten. |
| `read_only: true`, `tmpfs: /tmp` | | Das Root-Dateisystem ist nur lesend; Schreibzugriffe erfolgen auf `/data` und `/tmp`. |
| `security_opt: no-new-privileges:true`, `cap_drop: ALL` | | Keine Rechteausweitung, keine Linux-Capabilities. |
| `restart: unless-stopped`, `stop_grace_period: 30s` | | Neustart nach einem Absturz oder einem Neustart des Hosts; 30 s zum sauberen Beenden. |
| Zustandsprüfung | `/health`, Intervall 30 s, Startphase 60 s | |

:::danger[Ports: niemals versehentlich auf allen Schnittstellen veröffentlichen]

Im Container lauscht der Server auf jeder Schnittstelle des Containers (für die Portveröffentlichung erforderlich). Was der **Host**
nach aussen zugänglich macht, bestimmt die Portzuordnung: `docker run -p 8080:8080 …` veröffentlicht ContextIndex auf **jeder** Schnittstelle des Hosts, und
die eigenen Firewall-Regeln von Docker umgehen Host-Firewalls wie `ufw`. Binde den Port immer an Loopback (`-p 127.0.0.1:5184:8080`), wie es die Compose-Dateien
tun, und schalte für die Nutzung im Team einen Reverse Proxy mit HTTPS davor.

:::

## PostgreSQL: `compose.release.postgres.yaml` {#postgresql-composereleasepostgresyaml}

Das Overlay fügt einen Dienst `postgres` hinzu (das offizielle Image `pgvector/pgvector`, Version `0.8.7-pg17`, per Digest fixiert) und richtet
die Verwaltungsdatenbank von ContextIndex darauf aus.

### Die Datei `.env` {#the-env-file}

```bash title=".env"
CONTEXTINDEX_IMAGE=ghcr.io/context-index/contextindex
CONTEXTINDEX_VERSION=<version>
CONTEXTINDEX_DB_PASSWORD=<random password of the application role>
CONTEXTINDEX_DB_SUPERUSER_PASSWORD=<a different random password of the superuser postgres>
```

Erzeuge die Passwörter beispielsweise mit `openssl rand -hex 24`. Beide sind erforderlich: Ohne sie verweigert Compose den Start
(`Set CONTEXTINDEX_DB_PASSWORD in .env`, `Set CONTEXTINDEX_DB_SUPERUSER_PASSWORD in .env`).

| Variable | Standardwert | Bedeutung |
|---|---|---|
| `CONTEXTINDEX_IMAGE` | – (erforderlich) | Image-Name, beispielsweise `ghcr.io/context-index/contextindex` |
| `CONTEXTINDEX_VERSION` | – (erforderlich) | Eine explizite Release-Version, niemals `latest` |
| `CONTEXTINDEX_PORT` | `5184` | Der Port auf der Loopback-Schnittstelle des Hosts |
| `CONTEXTINDEX_DB_PASSWORD` | – (erforderlich) | Passwort der **Anwendungsrolle**, mit der ContextIndex die Verbindung herstellt |
| `CONTEXTINDEX_DB_SUPERUSER_PASSWORD` | – (erforderlich) | Passwort des Superusers `postgres`, nur für die Administration (`psql`, `pg_dump`); ContextIndex verwendet es nie |
| `CONTEXTINDEX_DB_USER` | `contextindex` | Name der Anwendungsrolle |
| `CONTEXTINDEX_DB_RUNTIME_USER`, `CONTEXTINDEX_DB_RUNTIME_PASSWORD` | `contextindex_runtime`, kein Passwort (die [Startdatei](#start-file) erzeugt eines) | Eine optionale Laufzeitrolle ohne CREATEDB, die erstellt wird, wenn das Passwort gesetzt ist (siehe unten) |
| `CONTEXTINDEX_PROJECTS_ON_POSTGRES` | `false` (die [Startdatei](#start-file) schreibt `true`) | `true`: Beim ersten Start wird der mitgelieferte Server zur Standarddatenbank neuer Projekte |

### Starten {#start}

```bash
F="-f compose.release.yaml -f compose.release.postgres.yaml"
docker compose $F up -d
docker compose $F logs contextindex          # the setup token
```

ContextIndex wartet, bis PostgreSQL betriebsbereit ist. Die Ersteinrichtung zeigt den Datenbankschritt nur lesend an:
<span class="ci-msg">Die Datenbank ist durch die Konfiguration festgelegt (appsettings oder Umgebungsvariablen): PostgreSQL + pgvector.</span>
(siehe [Ersteinrichtung](../getting-started/first-run-setup#when-the-database-is-set-by-configuration)).

### Was das Initialisierungsskript erstellt {#what-the-init-script-creates}

`docker/postgres/initdb/10-contextindex.sh` wird **einmal** als Superuser ausgeführt, wenn PostgreSQL ein **leeres** Volume initialisiert:

1. die Anwendungsrolle `contextindex` (oder `CONTEXTINDEX_DB_USER`): `LOGIN CREATEDB`, **kein** Superuser, kein `CREATEROLE`, keine
   Replikation, kein `BYPASSRLS`, mit `CONTEXTINDEX_DB_PASSWORD`;
2. pgvector in `template1`, damit jede später erstellte Projektdatenbank darüber verfügt;
3. die Verwaltungsdatenbank `contextindex`, deren Eigentümer die Anwendungsrolle ist, mit pgvector;
4. mit `CONTEXTINDEX_DB_RUNTIME_PASSWORD`: eine Laufzeitrolle (`contextindex_runtime` oder `CONTEXTINDEX_DB_RUNTIME_USER`), nur mit `LOGIN`.

Das Skript verweigert die Ausführung, wenn die Anwendungsrolle mit dem Superuser identisch ist, beide Passwörter gleich sind oder ein Name nicht aus
`a-z`, `0-9` und `_` besteht (höchstens 63 Zeichen, nicht mit einer Ziffer beginnend). Passwörter können auch als Dateien angegeben werden
(`CONTEXTINDEX_DB_PASSWORD_FILE`, Docker-Secrets). Spätere Änderungen an den Variablen ändern nichts: Auf einem
vorhandenen Volume wird das Skript nie erneut ausgeführt.

:::info[Volumes, die vor Einführung der dedizierten Rolle erstellt wurden]

Volumes, die mit früheren Compose-Dateien erstellt wurden, haben keine Anwendungsrolle: Dort verbindet sich ContextIndex als Superuser `contextindex`.
Diese Volumes funktionieren weiterhin. Um sie auf eine separate Anwendungsrolle umzustellen, folge
[Upgrade → PostgreSQL in Docker: auf eine dedizierte Anwendungsrolle umstellen](./upgrading#postgresql-in-docker-switch-to-a-dedicated-application-role).

:::

### Projektdatenbanken auf PostgreSQL {#project-databases-on-postgresql}

Bei einer neuen Installation mit der [Startdatei](#start-file) ist das bereits erledigt.

Das Overlay legt nur die **Verwaltungsdatenbank** fest. Neue Projekte erhalten SQLite-Datenbanken in `/data`, bis du den PostgreSQL-Server
unter **Administration → Datenbankverbindungen** speicherst:

| Feld | Wert |
|---|---|
| <span class="ci-ui" data-key="HostOrIp">Hostname oder IP-Adresse</span> | `postgres` (der Dienstname im Compose-Netzwerk) |
| <span class="ci-ui" data-key="Port">Port</span> | `5432` |
| <span class="ci-ui" data-key="ProvisioningUser">Bereitstellungsbenutzer</span> | `contextindex` (die Anwendungsrolle) |
| <span class="ci-ui" data-key="Password">Passwort</span> | `CONTEXTINDEX_DB_PASSWORD` |
| <span class="ci-ui" data-key="RuntimeUser">Laufzeitbenutzer (empfohlen)</span> | `contextindex_runtime`, falls du ihn erstellt hast, andernfalls leer |
| <span class="ci-ui" data-key="TlsMode">SSL/TLS-Modus</span> | <span class="ci-ui" data-key="TlsDisable">Deaktivieren (unverschlüsselt)</span>: Der Datenverkehr bleibt innerhalb des Compose-Netzwerks |
| <span class="ci-ui" data-key="MaintenanceDatabase">Wartungsdatenbank</span> | `postgres` |

Wähle <span class="ci-ui" data-key="ObsTestConnection">Verbindung testen</span>: Jede Prüfung sollte <span class="ci-ui" data-key="CheckVerified">Bestätigt</span> anzeigen (bei deaktiviertem TLS zeigt die TLS-Prüfung
<span class="ci-ui" data-key="CheckUnknown">Unbekannt – nicht geprüft</span> an). Wähle anschliessend auf derselben Seite PostgreSQL als Standard für neue Projekte.
Siehe [PostgreSQL mit pgvector](./postgresql) und [PostgreSQL-Verbindungsprüfungen schlagen fehl](../troubleshooting/postgresql-connection).

Der PostgreSQL-Port wird nicht auf dem Host veröffentlicht. Administriere den Server über den Container:

```bash
docker compose $F exec postgres psql -U postgres -d contextindex
```

## Aus dem Quellcode: `compose.yaml` {#from-source-composeyaml}

```bash
docker compose up --build -d                                              # SQLite
docker compose -f compose.yaml -f compose.postgres.yaml up --build -d     # PostgreSQL (the same .env variables for the database)
docker compose logs contextindex                                          # the setup token
```

`compose.yaml` erstellt aus `docker/Dockerfile` das Image `contextindex:local` und veröffentlicht es auf `127.0.0.1:5184`. Es enthält keine
Härtungsoptionen und kein separates Volume für Modelle; verwende es für Entwicklung und Tests.

## Quellen und Git {#sources-and-git}

- Binde Quellen **nur lesend** (`:ro`) ein und registriere die Container-Pfade (`/sources/...`).
- Git lehnt Repositorys ab, deren Dateien einem anderen Benutzer als dem Container-Benutzer (UID 1654) gehören: „dubious ownership“. Dann wird ein
  Worktree-Ordner als einfache Dateien gelesen (ohne Branches, Commits oder Kennzeichnungen nicht committeter Änderungen). Führe den Container entweder mit der
  UID des Eigentümers aus (`user: "1000:1000"` im Dienst) oder füge **nur für vertrauenswürdige Repositorys**
  `CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES: "true"` zu `environment` des Dienstes hinzu. Das Image setzt diese Variable nicht.
- Der Überwachungsmodus benötigt Dateisystemereignisse vom Host. Ordner eines Windows-Laufwerks, die in Docker Desktop eingebunden sind,
  liefern keine; die Ordner, die die [Startdatei](#start-file) unter Windows einbindet, werden im Modus *Überwachen* deshalb jede Minute
  geprüft. Für Ordner, die du unter Windows selbst einbindest, und unter macOS, wenn Änderungen nicht erkannt werden, verwende den Modus
  *Intervall*.

## Konfiguration {#configuration}

Konfigurationsschlüssel werden als Umgebungsvariablen des Dienstes `contextindex` angegeben, mit `__` als Trennzeichen:

```yaml
    environment:
      ContextIndex__DeploymentMode: Local
      ContextIndex__Chat__Allowed: "false"          # example: remove the AI chat
```

Die CLI im Container (`docker compose exec contextindex contextindex …`) sieht dieselben Variablen. Setze im Local-Modus für andere Hostnamen als
`localhost` und `127.0.0.1` die Einstellung `AllowedHosts`. Ein Teamserver läuft im Central-Modus hinter einem Reverse Proxy: siehe
[Betriebsmodi](../administration/deployment-modes).

### Plugin-Katalog {#plugin-catalog}

Im offiziellen Image (`DOTNET_RUNNING_IN_CONTAINER=true`) kommt die Adresse des signierten Plugin-Katalogs nur aus der Konfiguration: Setze `ContextIndex__Plugins__Catalog__Url` (https). Administratoren können die Adresse dort weder in der Benutzeroberfläche noch über die API oder die CLI setzen oder ändern (`409`, Problemcode `plugin-catalog-locked`); den Katalog ein- und ausschalten bleibt erlaubt, solange `ContextIndex__Plugins__Catalog__Enabled` das nicht ebenfalls festlegt. Lokale http-Adressen für die Entwicklung werden im Container nie akzeptiert. Siehe [Plugins](../administration/plugins#plugin-catalog-by-configuration).

```yaml
    environment:
      ContextIndex__Plugins__Catalog__Url: https://plugins.example.org/index.json
      ContextIndex__Plugins__Catalog__Enabled: "true"
```

## Upgrades, Backups und Updates {#upgrades-backups-and-updates}

- **Upgrade:** Setze `CONTEXTINDEX_VERSION` auf die neue Version, führe `pull` und `up -d` aus. SQLite wird beim Start gesichert und aktualisiert;
  PostgreSQL benötigt zuerst ein `pg_dump` und `contextindex migrate --confirm-backup`. Siehe [Upgrade](./upgrading#docker).
- **Backup:** `docker compose -f compose.release.yaml exec contextindex contextindex backup` schreibt ein verifiziertes Backup nach
  `/data/backups`; kopiere es mit `docker compose -f compose.release.yaml cp contextindex:/data/backups ./backups` heraus. Siehe
  [Sicherung und Wiederherstellung](./backup-and-restore#docker).
- **Administration → Updates** zeigt neue Versionen an, kann sie in einem Container aber nicht herunterladen (der Container wird erkannt); das Update führst
  immer du mit den obigen Befehlen durch. ContextIndex hat keinen Zugriff auf den Docker-Socket.

## Fehlerbehebung {#troubleshooting}

| Symptom | Ursache | Lösung |
|---|---|---|
| `Set CONTEXTINDEX_IMAGE in .env (e.g. ghcr.io/<owner>/contextindex)` oder `Set CONTEXTINDEX_VERSION in .env to an explicit release version` | Die Variable fehlt in `.env`. | Füge sie hinzu; die Datei muss neben den Compose-Dateien liegen (oder verwende `--env-file`). |
| <span class="ci-msg" data-key="SetupTokenInvalid">Das Einrichtungs-Token ist ungültig.</span> | Das Token wurde durch ein neueres ersetzt oder falsch eingegeben. | Kopiere das neueste Token aus dem Protokoll oder fordere eines an: `docker compose $F exec contextindex contextindex setup-token --new`. |
| <span class="ci-msg" data-key="SetupTokenExpired">Das Einrichtungs-Token ist abgelaufen. Fordere ein neues an und gib es ein.</span> | Das Token ist älter als 30 Minuten. | Wähle auf der Einrichtungsseite <span class="ci-ui" data-key="SetupTokenRequest">Neues Token anfordern</span> und kopiere es aus dem Protokoll. |
| Der Verbindungstest der Einrichtung schlägt mit `localhost` oder `127.0.0.1` als Host fehl | Im Container ist `localhost` der ContextIndex-Container selbst, nicht PostgreSQL. | PostgreSQL im selben Compose-Projekt: Gib seinen Dienstnamen ein, `postgres`. PostgreSQL auf dem Host-Rechner: Gib `host.docker.internal` ein; unter Linux ergänzt du zusätzlich `extra_hosts: ["host.docker.internal:host-gateway"]` beim Dienst `contextindex` (`docker run`: `--add-host=host.docker.internal:host-gateway`). ContextIndex direkt auf dem Rechner installiert (msi, pkg, deb, rpm, Archiv): `localhost` ist richtig. Siehe [Ersteinrichtung → Welcher Host?](../getting-started/first-run-setup#which-host-docker-and-localhost). |
| `contextindex init: CONTEXTINDEX_DB_PASSWORD must differ from the superuser password` im Protokoll von `postgres` | Die beiden Passwörter sind gleich. | Wähle zwei unterschiedliche Passwörter, entferne das Volume (`docker volume rm <project>_contextindex-postgres`, nur wenn es neu und leer ist) und starte erneut. |
| ContextIndex wartet endlos auf `postgres` | Das Initialisierungsskript ist fehlgeschlagen, deshalb ist die Zustandsprüfung nie erfolgreich. | `docker compose $F logs postgres`; korrigiere die Variablen; eine fehlgeschlagene Initialisierung hinterlässt ein unvollständiges Volume, entferne es. |
| Eine Änderung von `CONTEXTINDEX_DB_PASSWORD` verhindert den Zugriff von ContextIndex | Das Passwort der Rolle wurde einmalig bei der Initialisierung gesetzt. | Ändere es auch in PostgreSQL: `ALTER ROLE contextindex PASSWORD '…'` (als `postgres`), und starte anschliessend neu. |
| Ein eingebundener Ordner wird nicht indiziert | Nicht eingebunden, falscher Container-Pfad oder keine Leseberechtigung für UID 1654. | Prüfe die `volumes`, registriere `/sources/...` und prüfe die Berechtigungen. |
| <span class="ci-msg" data-key="SourcePathHostFolderNotShared">D:\docs ist ein Ordner deines Computers, den ContextIndex in Docker nicht sieht. Führe die Startdatei (start-contextindex) erneut aus und füge diesen Ordner oder einen übergeordneten Ordner hinzu, oder binde ihn in deiner Compose-Datei ein; wähle ihn dann erneut.</span> | Der Ordner deines Computers ist nicht in den Container eingebunden. | Führe die [Startdatei](#start-file) erneut aus und füge ihn (oder einen übergeordneten Ordner) hinzu, oder binde ihn in deiner Compose-Datei ein. |
| `Not added: … holds this folder with the database passwords (.env)` oder `… is a whole drive` | Die Startdatei lehnt ein Laufwerk, einen Ordner des Betriebssystems und einen Ordner ab, der den Startordner enthält. | Wähle den Ordner, der deine Projekte enthält. |
| Git-Informationen für ein Repository fehlen | Eigentümerprüfung von Git. | Siehe [Quellen und Git](#sources-and-git). |
| *400 Bad Request* | Im Local-Modus unter einem anderen Hostnamen geöffnet. | Verwende `http://127.0.0.1:5184` oder setze `AllowedHosts`. |

Mehr: [Fehlerbehebung](../troubleshooting/).

## Verwandte Seiten {#related-pages}

- [Ersteinrichtung](../getting-started/first-run-setup)
- [PostgreSQL mit pgvector](./postgresql)
- [Upgrade](./upgrading), [Sicherung und Wiederherstellung](./backup-and-restore), [Deinstallation](./uninstall)

---
title: "Docker e Docker Compose"
description: "Esegui ContextIndex in un container: l'immagine, i file Compose per SQLite e PostgreSQL con pgvector, tutte le variabili .env, il ruolo PostgreSQL dedicato, porte, volumi, sorgenti, modelli, backup e problemi."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

## L'intero stack con un solo file di avvio {#the-full-stack}

Un solo file di avvio esegue tutto, senza file da modificare:

| Parte | Cosa ottieni |
|---|---|
| ContextIndex | L'immagine pubblicata della versione, protetta (file system radice in sola lettura, nessuna capability), solo su **http://127.0.0.1:5184**. |
| PostgreSQL con pgvector | Un container a sé, con password casuali in `.env`; ogni nuovo progetto riceve un proprio database. |
| Le tue cartelle | Al primo avvio una finestra di selezione cartella (Windows) o una domanda (Linux, macOS): *Quale cartella contiene i tuoi progetti?* La cartella viene montata **in sola lettura**; esegui di nuovo il file di avvio per aggiungerne un'altra. |
| GPU | Con una scheda NVIDIA che funziona in Docker, l'immagine `<version>-gpu-nvidia` con gli stessi dati; altrimenti la CPU. |

Esegui `start-contextindex.ps1` (Windows) o `start-contextindex.sh` (Linux, macOS) da `contextindex-<version>-docker.zip` della versione:
vedi [Il modo più semplice](#start-file).

L'immagine del container esegue l'host web (interfaccia, API, MCP remoto, indicizzazione in background) e contiene la CLI. Il repository include cinque
file Compose:

| File | Utilizzo |
|---|---|
| `compose.release.yaml` | Un'immagine **pubblicata** con una versione esplicita, SQLite e misure di sicurezza rafforzate (file system radice in sola lettura, nessuna capability). Per l'uso quotidiano. |
| `compose.release.postgres.yaml` | Overlay per `compose.release.yaml`: PostgreSQL con pgvector e un ruolo applicativo dedicato. |
| `compose.release.gpu.yaml` | Overlay per `compose.release.yaml`: l'immagine GPU NVIDIA `<version>-gpu-nvidia` con gli **stessi** volumi di dati e modelli. Il file di avvio lo aggiunge da solo. |
| `compose.yaml` | L'immagine **compilata dai sorgenti** (`docker/Dockerfile`), SQLite. Per sviluppo e test. |
| `compose.postgres.yaml` | Overlay per `compose.yaml`: PostgreSQL con pgvector. |

Gli overlay PostgreSQL montano lo script di inizializzazione `docker/postgres/initdb/10-contextindex.sh` dal repository: mantieni la cartella `docker/`
accanto ai file Compose.
L'archivio `contextindex-<version>-docker.zip` della release contiene questi file al posto giusto, insieme ai
[file di avvio](#start-file); va bene anche un clone del repository al tag della release.

## Il modo più semplice: un file di avvio (PostgreSQL) {#start-file}

Ti serve Docker: Docker Desktop su Windows e macOS, oppure Docker Engine con il plugin Compose 2.17 o successivo su Linux.
Scarica `contextindex-<version>-docker.zip` dalla release, estrailo ed esegui il file di avvio nella cartella estratta.

Windows (PowerShell):

```powershell
powershell -ExecutionPolicy Bypass -File .\start-contextindex.ps1
```

Linux e macOS:

```bash
sh start-contextindex.sh
```

Il file di avvio:

1. scrive `.env` con la versione del download e password casuali del database, leggibile solo dal tuo utente; non le mostra mai;
2. chiede quale cartella contiene i tuoi progetti: su Windows si apre una finestra di selezione cartella (*Quale cartella contiene i tuoi
   progetti?*; Annulla salta), su Linux e macOS digiti il percorso (vuoto salta). Monta la cartella **in sola lettura** in `/sources/<nome>`.
   Rifiuta un'unità intera, le cartelle del sistema operativo e una cartella che contiene la cartella di avvio (con `.env`), e chiede
   conferma prima di condividere l'intera cartella utente;
3. usa la GPU quando una scheda NVIDIA funziona in Docker (decide un breve container di prova): l'immagine `<version>-gpu-nvidia` con
   `compose.release.gpu.yaml` e gli stessi volumi di dati; altrimenti, o se quell'avvio non riesce, la CPU. `CONTEXTINDEX_GPU=off` resta
   sulla CPU;
4. scarica le immagini e avvia ContextIndex con PostgreSQL (`compose.release.yaml` con `compose.release.postgres.yaml`);
5. attende che ContextIndex risponda, apre **http://127.0.0.1:5184** e mostra i comandi per il
   [token di configurazione](../getting-started/first-run-setup#the-setup-token) e per l'arresto.

Puoi eseguirlo di nuovo in qualsiasi momento: conserva `.env` e i tuoi dati. Le password in `.env` aprono il tuo database: senza
quel file, il file di avvio si ferma invece di crearne di nuove. Se la porta 5184 è occupata, imposta `CONTEXTINDEX_PORT` in
`.env` ed eseguilo di nuovo. Per aggiornare, copia `.env` nella cartella del nuovo download e segui [Aggiornamento](./upgrading#docker).

PostgreSQL contiene il database di gestione di ContextIndex e, in un'installazione fatta con il file di avvio, i database dei
tuoi progetti: ogni nuovo progetto riceve un database proprio, senza altri passaggi. Al primo avvio il server incluso viene salvato
in **Amministrazione → Connessioni ai database** (il ruolo `contextindex` crea i database; `contextindex_runtime`, che non può
crearne, li legge e li scrive) e diventa il predefinito per i nuovi progetti. Puoi cambiarlo lì quando vuoi: un avvio successivo
non sovrascrive la tua scelta e i progetti esistenti restano dove sono. Una cartella di cui hai scritto tu il file `.env` non viene
modificata; vedi [Database di progetto su PostgreSQL](#project-databases-on-postgresql).

**Le tue cartelle.** Ogni avvio successivo chiede se aggiungere un'altra cartella (Invio: no); con una nuova cartella il container di
ContextIndex viene ricreato, i volumi di dati restano. Senza console (un'attività pianificata, `-NonInteractive`) non chiede nulla;
`CONTEXTINDEX_ADD_FOLDER=<percorso>` aggiunge una cartella da uno script. Le cartelle sono elencate in `host-folders.txt`, una per riga
(elimina una riga ed esegui di nuovo il file di avvio per rimuoverne una); da questo file il file di avvio scrive `compose.host-folders.yaml`.

In ContextIndex, <span class="ci-ui" data-key="FolderBrowse">Sfoglia</span> accanto a ogni campo cartella (aggiunta di un progetto, sorgenti di un progetto) apre <span class="ci-ui" data-key="FolderBrowseTitle">Scegli una cartella</span>: le cartelle che hai
condiviso, con i loro percorsi sul tuo computer (`C:\Users\me\source\shop`), solo nomi di cartelle. Un percorso del tuo computer che
incolli viene tradotto nel suo percorso nel container (`/sources/source/shop`). Per una cartella che non hai condiviso compare <span class="ci-msg" data-key="SourcePathHostFolderNotShared">D:\docs è una cartella del tuo computer che ContextIndex in Docker non può vedere. Esegui di nuovo il file di avvio (start-contextindex) e aggiungi questa cartella o una cartella superiore, oppure montala nel tuo file Compose; poi sceglila di nuovo.</span> Le
cartelle di Windows montate in Docker non segnalano modifiche ai file, quindi i progetti in modalità *Monitoraggio* le controllano ogni minuto.

:::warning
`contextindex backup` non include i progetti memorizzati in PostgreSQL: esegui il loro backup con `pg_dump` ([Backup e ripristino](./backup-and-restore#docker)).
:::

:::info[Meno processori o nessuna scheda grafica in Docker su Windows]

ContextIndex in Docker vede i processori, la memoria e la scheda grafica della macchina virtuale Linux di Docker, non quelli del PC. Se
mostra meno processori di quelli del PC, o nessuna scheda grafica, il limite è molto probabilmente di Docker:
- **Processori e memoria** (Docker Desktop con WSL 2, l'impostazione predefinita): impostali in `%UserProfile%\.wslconfig`, sezione
  `[wsl2]`, chiavi `processors=` e `memory=`, poi esegui `wsl --shutdown` e riavvia Docker Desktop. Senza quel file WSL 2 riceve tutti i
  processori logici e metà della memoria. Con il backend Hyper-V: Docker Desktop, **Settings → Resources → Advanced**.
- **Scheda grafica:** il file di avvio usa da solo una scheda NVIDIA quando funziona in Docker (un driver NVIDIA aggiornato, Docker Desktop
  con WSL 2). Docker Desktop passa ai container solo le schede NVIDIA; con una scheda grafica AMD o Intel il container resta sulla CPU.
- **Oppure esegui ContextIndex direttamente su Windows**, dove vede ogni processore e la scheda grafica: l'archivio avviato all'accesso
  ([attività pianificata](./windows#5-start-automatically-at-sign-in)) mantiene la GPU per la chat IA; l'MSI installa un servizio Windows,
  che spesso esegue la chat IA sulla CPU ([Eseguire come servizio Windows](./windows#run-as-a-windows-service)).

:::

## Avvio rapido {#quick-start}

Per provare ContextIndex basta un solo `docker run`. Scarica l'immagine della release attuale (`linux/amd64` e `linux/arm64`):

```bash
docker pull ghcr.io/context-index/contextindex:0.9.0-beta.4
```

Avviala con un volume con nome per i dati e una delle tue cartelle, in sola lettura, sotto `/sources`:

```bash
docker run -d --name contextindex --restart unless-stopped \
  -p 127.0.0.1:5184:8080 \
  -v contextindex-data:/data \
  -v /home/me/src/shop:/sources/shop:ro \
  ghcr.io/context-index/contextindex:0.9.0-beta.4
```

In PowerShell termina le righe con un apice inverso (`` ` ``) invece di `\` e indica la cartella dell'host come `C:\src\shop`.

Leggi nel log il token di configurazione monouso, apri **http://127.0.0.1:5184** e inseriscilo nella configurazione al primo avvio:

```bash
docker logs contextindex     # ContextIndex has no users yet. First-run setup token: XXXXX-XXXXX-XXXXX-XXXXX (valid until …)
```

Il token è valido per 30 minuti; `docker exec contextindex contextindex setup-token --new` ne emette uno nuovo (vedi [Il token di configurazione](../getting-started/first-run-setup#the-setup-token)). In ContextIndex registra la cartella con il suo percorso nel container (`/sources/shop`). `docker ps` mostra il container come `healthy` non appena risponde.

Per l'uso quotidiano usa [`compose.release.yaml`](#sqlite-composereleaseyaml): fissa la versione in `.env`, conserva i modelli in un volume dedicato e rafforza la sicurezza del container (file system radice in sola lettura, nessuna capability). Compose crea volumi propri e quindi parte con una nuova installazione; rimuovi prima il container dell'avvio rapido (`docker rm -f contextindex`), perché entrambi usano la porta 5184.

## L'immagine {#the-image}

| Proprietà | Valore |
|---|---|
| Nome | `ghcr.io/context-index/contextindex`, tag `X.Y.Z` (e `X.Y` e `latest` per la release stabile più recente; i file Compose non usano mai `latest`), `X.Y.Z-beta.N` per una pre-release, per esempio `0.9.0-beta.4` |
| Piattaforme | `linux/amd64`, `linux/arm64` |
| GPU NVIDIA | `X.Y.Z-gpu-nvidia` (`linux/amd64`): la stessa immagine per le schede NVIDIA, firmata e attestata come le altre; il [file di avvio](#start-file) la sceglie da solo |
| Base | `mcr.microsoft.com/dotnet/aspnet:11.0` (Ubuntu 26.04), fissata tramite digest |
| Utente | l'utente non root `app` (UID 1654) |
| Porta | `8080` nel container (`ASPNETCORE_URLS=http://+:8080`) |
| Dati | il volume `/data` (`ContextIndex__DataDirectory=/data`) |
| Modalità | `ContextIndex__DeploymentMode=Local` |
| Pacchetti | `git`, `curl` (controllo di integrità), `libgomp1` (chat IA locale), `libvulkan1` e `mesa-vulkan-drivers` (Vulkan per le GPU) |
| Controllo di integrità | `curl -fsS http://localhost:8080/api/v1/health` ogni 30 s (i file Compose controllano `/health`) |
| CLI | `contextindex` (`/usr/local/bin/contextindex`), con la stessa directory dei dati |

Per impostazione predefinita gli embedding e la chat locale usano la CPU nel container. Per una GPU fisica AMD o Intel, scegli il profilo `gpu-vulkan`. Per NVIDIA, usa `gpu-nvidia` con NVIDIA Container Toolkit e un driver ICD Vulkan.

NVIDIA Container Toolkit usa `compute,utility` per impostazione predefinita. In questo modo `nvidia-smi` può rilevare la GPU anche se mancano il driver Vulkan di NVIDIA e il suo manifesto (ICD). La chat locale e gli embedding WebGPU richiedono questo driver. Quando crei il contenitore, aggiungi `--gpus all -e NVIDIA_DRIVER_CAPABILITIES=compute,utility,graphics` a `docker run`. Su Kaggle o in un cluster Kubernetes che impone queste funzionalità, usa il pacchetto di accelerazione NVIDIA (CUDA) quando disponibile.

Con il [file di avvio](#start-file) non serve nulla di tutto questo: rileva una scheda NVIDIA che funziona in Docker e aggiunge
`compose.release.gpu.yaml` (immagine `<version>-gpu-nvidia`, tutte le GPU, il driver Vulkan). Mantiene i volumi di dati e modelli di
`compose.release.yaml`, quindi passare dalla CPU alla GPU conserva tutto (`compose.gpu.yaml` compila dai sorgenti e ha volumi propri).

Verifica un'immagine pubblicata prima di usarla (facoltativo):

```bash
gh attestation verify oci://ghcr.io/context-index/contextindex:<version> --repo context-index/ContextIndex
cosign verify ghcr.io/context-index/contextindex@sha256:<digest> \
  --certificate-identity-regexp '^https://github.com/context-index/ContextIndex/' \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
```

## SQLite: `compose.release.yaml` {#sqlite-composereleaseyaml}

### 1. Il file `.env` {#1-the-env-file}

Crea `.env` accanto ai file Compose. Non includerlo mai in un commit.

```bash title=".env"
CONTEXTINDEX_IMAGE=ghcr.io/context-index/contextindex
CONTEXTINDEX_VERSION=<version>
# CONTEXTINDEX_PORT=5184
```

### 2. Monta i tuoi sorgenti {#2-mount-your-sources}

Modifica la sezione `volumes` del servizio `contextindex` e monta ogni cartella che vuoi indicizzare **in sola lettura** sotto `/sources`:

```yaml
    volumes:
      - contextindex-data:/data
      - contextindex-models:/data/models
      - /home/me/src/shop:/sources/shop:ro
      - /home/me/docs:/sources/docs:ro
```

In ContextIndex registra poi i **percorsi nel container** (`/sources/shop`), non quelli dell'host.

### 3. Avvia {#3-start}

```bash
docker compose -f compose.release.yaml up -d
docker compose -f compose.release.yaml logs contextindex        # the one-time setup token
```

Apri **http://127.0.0.1:5184**. Le richieste raggiungono il container tramite la mappatura delle porte di Docker, quindi non sono mai considerate locali: la
configurazione al primo avvio richiede il token di configurazione, come ogni configurazione al primo avvio. Copialo dal banner incorniciato o dalla riga di log
`ContextIndex has no users yet. First-run setup token: XXXXX-XXXXX-XXXXX-XXXXX (valid until …)`. È valido per 30 minuti; per un nuovo
token: <span class="ci-ui" data-key="SetupTokenRequest">Richiedi un nuovo token</span> nella pagina di configurazione, oppure
`docker compose -f compose.release.yaml exec contextindex contextindex setup-token --new` (il token precedente smette di funzionare). Vedi
[Il token di configurazione](../getting-started/first-run-setup#the-setup-token).

Oppure crea l'amministratore nel container, senza browser:

```bash
docker compose -f compose.release.yaml exec contextindex contextindex setup-admin admin
```

### 4. Scarica il modello di embedding {#4-download-the-embedding-model}

Nell'interfaccia (IA → Modelli ed embedding), oppure:

```bash
docker compose -f compose.release.yaml exec contextindex contextindex models download
```

I modelli sono archiviati in un volume dedicato, `contextindex-models`, quindi vengono conservati anche dopo l'azzeramento del volume dei dati e dopo gli aggiornamenti.

### Cosa imposta il file di release {#what-the-release-file-sets}

| Impostazione | Valore | Motivo |
|---|---|---|
| `ports` | `127.0.0.1:${CONTEXTINDEX_PORT:-5184}:8080` | Pubblicata solo sull'interfaccia di loopback dell'host. |
| `volumes` | `contextindex-data:/data`, `contextindex-models:/data/models` | I dati e i modelli vengono conservati. |
| `read_only: true`, `tmpfs: /tmp` | | Il file system radice è in sola lettura; le scritture avvengono in `/data` e `/tmp`. |
| `security_opt: no-new-privileges:true`, `cap_drop: ALL` | | Nessuna elevazione dei privilegi, nessuna capability Linux. |
| `restart: unless-stopped`, `stop_grace_period: 30s` | | Riavvio dopo un arresto anomalo o un riavvio del sistema; 30 s per terminare correttamente. |
| Controllo di integrità | `/health`, intervallo di 30 s, periodo iniziale di 60 s | |

:::danger[Porte: non pubblicare mai su tutte le interfacce per errore]

All'interno del container, il server è in ascolto su tutte le interfacce del container (necessario per la pubblicazione delle porte). Ciò che l'**host**
espone dipende dalla mappatura delle porte: `docker run -p 8080:8080 …` pubblica ContextIndex su **tutte** le interfacce dell'host e
le regole del firewall di Docker aggirano i firewall dell'host come `ufw`. Associa sempre la porta all'interfaccia di loopback (`-p 127.0.0.1:5184:8080`), come fanno i file
Compose, e anteponi un reverse proxy con HTTPS per l'uso in team.

:::

## PostgreSQL: `compose.release.postgres.yaml` {#postgresql-composereleasepostgresyaml}

L'overlay aggiunge un servizio `postgres` (l'immagine ufficiale `pgvector/pgvector`, versione `0.8.7-pg17`, fissata tramite digest) e configura
il database di gestione di ContextIndex su questo servizio.

### Il file `.env` {#the-env-file}

```bash title=".env"
CONTEXTINDEX_IMAGE=ghcr.io/context-index/contextindex
CONTEXTINDEX_VERSION=<version>
CONTEXTINDEX_DB_PASSWORD=<random password of the application role>
CONTEXTINDEX_DB_SUPERUSER_PASSWORD=<a different random password of the superuser postgres>
```

Genera le password, ad esempio con `openssl rand -hex 24`. Sono entrambe obbligatorie: Compose non si avvia se mancano
(`Set CONTEXTINDEX_DB_PASSWORD in .env`, `Set CONTEXTINDEX_DB_SUPERUSER_PASSWORD in .env`).

| Variabile | Valore predefinito | Significato |
|---|---|---|
| `CONTEXTINDEX_IMAGE` | – (obbligatoria) | Nome dell'immagine, ad esempio `ghcr.io/context-index/contextindex` |
| `CONTEXTINDEX_VERSION` | – (obbligatoria) | Una versione di release esplicita, mai `latest` |
| `CONTEXTINDEX_PORT` | `5184` | La porta sull'interfaccia di loopback dell'host |
| `CONTEXTINDEX_DB_PASSWORD` | – (obbligatoria) | Password del **ruolo applicativo** con cui ContextIndex si connette |
| `CONTEXTINDEX_DB_SUPERUSER_PASSWORD` | – (obbligatoria) | Password del superutente `postgres`, solo per l'amministrazione (`psql`, `pg_dump`); ContextIndex non la usa mai |
| `CONTEXTINDEX_DB_USER` | `contextindex` | Nome del ruolo applicativo |
| `CONTEXTINDEX_DB_RUNTIME_USER`, `CONTEXTINDEX_DB_RUNTIME_PASSWORD` | `contextindex_runtime`, nessuna password (il [file di avvio](#start-file) ne genera una) | Un ruolo di runtime facoltativo senza CREATEDB, creato quando la password è impostata (vedi sotto) |
| `CONTEXTINDEX_PROJECTS_ON_POSTGRES` | `false` (il [file di avvio](#start-file) scrive `true`) | `true`: al primo avvio il server incluso diventa il database predefinito dei nuovi progetti |

### Avvia {#start}

```bash
F="-f compose.release.yaml -f compose.release.postgres.yaml"
docker compose $F up -d
docker compose $F logs contextindex          # the setup token
```

ContextIndex attende che PostgreSQL superi il controllo di integrità. La configurazione al primo avvio mostra il passaggio relativo al database in sola lettura:
<span class="ci-msg">Il database è impostato dalla configurazione (appsettings o variabili d'ambiente): PostgreSQL + pgvector.</span>
(vedi [Configurazione al primo avvio](../getting-started/first-run-setup#when-the-database-is-set-by-configuration)).

### Cosa crea lo script di inizializzazione {#what-the-init-script-creates}

`docker/postgres/initdb/10-contextindex.sh` viene eseguito **una sola volta**, come superutente, quando PostgreSQL inizializza un volume **vuoto**:

1. il ruolo applicativo `contextindex` (o `CONTEXTINDEX_DB_USER`): `LOGIN CREATEDB`, **senza** privilegi di superutente, senza `CREATEROLE`, senza
   replica, senza `BYPASSRLS`, con `CONTEXTINDEX_DB_PASSWORD`;
2. pgvector in `template1`, così ogni database di progetto creato in seguito lo include;
3. il database di gestione `contextindex`, di proprietà del ruolo applicativo, con pgvector;
4. con `CONTEXTINDEX_DB_RUNTIME_PASSWORD`: un ruolo di runtime (`contextindex_runtime` o `CONTEXTINDEX_DB_RUNTIME_USER`), solo `LOGIN`.

Lo script si rifiuta di essere eseguito se il ruolo applicativo coincide con il superutente, se le due password sono uguali o se un nome non è composto
da `a-z`, `0-9` e `_` (massimo 63 caratteri, senza iniziare con una cifra). Le password possono essere fornite anche tramite file
(`CONTEXTINDEX_DB_PASSWORD_FILE`, secret Docker). Modificare le variabili in seguito non cambia nulla: lo script non viene più eseguito su un
volume esistente.

:::info[Volumi creati prima dell'introduzione del ruolo dedicato]

I volumi creati con i file Compose precedenti non hanno un ruolo applicativo: in quel caso ContextIndex si connette come superutente `contextindex`.
Continuano a funzionare. Per passare a un ruolo applicativo separato, segui
[Aggiornamento → PostgreSQL in Docker: passare a un ruolo applicativo dedicato](./upgrading#postgresql-in-docker-switch-to-a-dedicated-application-role).

:::

### Database di progetto su PostgreSQL {#project-databases-on-postgresql}

In una nuova installazione fatta con il [file di avvio](#start-file) è già fatto.

L'overlay imposta solo il database di **gestione**. I nuovi progetti ricevono database SQLite in `/data` finché non salvi il server PostgreSQL
in **Amministrazione → Connessioni ai database**:

| Campo | Valore |
|---|---|
| <span class="ci-ui" data-key="HostOrIp">Nome host o indirizzo IP</span> | `postgres` (il nome del servizio nella rete Compose) |
| <span class="ci-ui" data-key="Port">Porta</span> | `5432` |
| <span class="ci-ui" data-key="ProvisioningUser">Utente di provisioning</span> | `contextindex` (il ruolo applicativo) |
| <span class="ci-ui" data-key="Password">Password</span> | `CONTEXTINDEX_DB_PASSWORD` |
| <span class="ci-ui" data-key="RuntimeUser">Utente di runtime (consigliato)</span> | `contextindex_runtime` se lo hai creato, altrimenti vuoto |
| <span class="ci-ui" data-key="TlsMode">Modalità SSL/TLS</span> | <span class="ci-ui" data-key="TlsDisable">Disattiva (non crittografato)</span>: il traffico rimane all'interno della rete Compose |
| <span class="ci-ui" data-key="MaintenanceDatabase">Database di manutenzione</span> | `postgres` |

Seleziona <span class="ci-ui" data-key="ObsTestConnection">Verifica connessione</span>: ogni controllo dovrebbe riportare <span class="ci-ui" data-key="CheckVerified">Verificato</span> (TLS riporta
<span class="ci-ui" data-key="CheckUnknown">Sconosciuto – non verificato</span> quando TLS è disattivato). Poi scegli PostgreSQL come predefinito per i nuovi progetti nella stessa
pagina. Vedi [PostgreSQL con pgvector](./postgresql) e [I controlli della connessione PostgreSQL non riescono](../troubleshooting/postgresql-connection).

La porta PostgreSQL non è pubblicata sull'host. Amministra il server tramite il container:

```bash
docker compose $F exec postgres psql -U postgres -d contextindex
```

## Dai sorgenti: `compose.yaml` {#from-source-composeyaml}

```bash
docker compose up --build -d                                              # SQLite
docker compose -f compose.yaml -f compose.postgres.yaml up --build -d     # PostgreSQL (the same .env variables for the database)
docker compose logs contextindex                                          # the setup token
```

`compose.yaml` usa `docker/Dockerfile` per creare l'immagine `contextindex:local` e la pubblica su `127.0.0.1:5184`. Non include
opzioni di sicurezza rafforzata né un volume separato per i modelli; usalo per sviluppo e test.

## Sorgenti e Git {#sources-and-git}

- Monta i sorgenti **in sola lettura** (`:ro`) e registra i percorsi nel container (`/sources/...`).
- Git rifiuta i repository i cui file appartengono a un utente diverso da quello del container (UID 1654), con il messaggio «dubious ownership». In quel caso, una
  cartella della directory di lavoro viene letta come semplici file (senza branch, commit o indicatori delle modifiche senza commit). Esegui il container con
  l'UID del proprietario (`user: "1000:1000"` nel servizio), oppure, **solo per i repository attendibili**, aggiungi
  `CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES: "true"` alla sezione `environment` del servizio. L'immagine non lo imposta.
- La modalità di monitoraggio richiede eventi del file system dall'host. Le cartelle di un'unità Windows montate in Docker Desktop non li
  inviano, perciò le cartelle che il [file di avvio](#start-file) monta su Windows vengono controllate ogni minuto in modalità *Monitoraggio*.
  Per le cartelle che monti tu su Windows, e su macOS se le modifiche non vengono rilevate, usa la modalità *Intervallo*.

## Configurazione {#configuration}

Le chiavi di configurazione sono variabili d'ambiente del servizio `contextindex`, con `__` come separatore:

```yaml
    environment:
      ContextIndex__DeploymentMode: Local
      ContextIndex__Chat__Allowed: "false"          # example: remove the AI chat
```

La CLI nel container (`docker compose exec contextindex contextindex …`) vede le stesse variabili. Per nomi host diversi da
`localhost` e `127.0.0.1` in modalità locale, imposta `AllowedHosts`. Un server per il team viene eseguito in modalità centralizzata dietro un reverse proxy: vedi
[Modalità di distribuzione](../administration/deployment-modes).

### Catalogo dei plugin {#plugin-catalog}

Nell'immagine ufficiale (`DOTNET_RUNNING_IN_CONTAINER=true`) l'indirizzo del catalogo firmato dei plugin proviene solo dalla configurazione: impostare `ContextIndex__Plugins__Catalog__Url` (https). Lì gli amministratori non possono impostare né modificare l'indirizzo dall'interfaccia utente, dall'API o dalla CLI (`409`, codice di problema `plugin-catalog-locked`); attivare o disattivare il catalogo resta consentito, a meno che anche `ContextIndex__Plugins__Catalog__Enabled` non lo imposti. Gli indirizzi http locali per lo sviluppo non vengono mai accettati nel container. Vedere [Plugin](../administration/plugins#plugin-catalog-by-configuration).

```yaml
    environment:
      ContextIndex__Plugins__Catalog__Url: https://plugins.example.org/index.json
      ContextIndex__Plugins__Catalog__Enabled: "true"
```

## Passaggi di versione, backup e aggiornamenti {#upgrades-backups-and-updates}

- **Passaggio di versione:** imposta `CONTEXTINDEX_VERSION` sulla nuova versione, esegui `pull`, poi `up -d`. Per SQLite vengono eseguiti un backup e l'aggiornamento all'avvio;
  PostgreSQL richiede prima un `pg_dump` e `contextindex migrate --confirm-backup`. Vedi [Aggiornamento](./upgrading#docker).
- **Backup:** `docker compose -f compose.release.yaml exec contextindex contextindex backup` scrive un backup verificato in
  `/data/backups`; copialo fuori dal container con `docker compose -f compose.release.yaml cp contextindex:/data/backups ./backups`. Vedi
  [Backup e ripristino](./backup-and-restore#docker).
- **Amministrazione → Aggiornamenti** mostra le nuove release ma non può scaricarle in un container (rileva l'esecuzione in un container); l'aggiornamento
  viene sempre eseguito da te con i comandi sopra. ContextIndex non ha accesso al socket Docker.

## Risoluzione dei problemi {#troubleshooting}

| Sintomo | Causa | Soluzione |
|---|---|---|
| `Set CONTEXTINDEX_IMAGE in .env (e.g. ghcr.io/<owner>/contextindex)` oppure `Set CONTEXTINDEX_VERSION in .env to an explicit release version` | La variabile manca in `.env`. | Aggiungila; il file deve trovarsi accanto ai file Compose (oppure usa `--env-file`). |
| <span class="ci-msg" data-key="SetupTokenInvalid">Il token di configurazione non è valido.</span> | Il token è stato sostituito da uno più recente oppure è stato digitato in modo errato. | Copia il token più recente dal log oppure generane uno: `docker compose $F exec contextindex contextindex setup-token --new`. |
| <span class="ci-msg" data-key="SetupTokenExpired">Il token di configurazione è scaduto. Richiederne uno nuovo e inserirlo.</span> | Il token è stato generato più di 30 minuti fa. | Seleziona <span class="ci-ui" data-key="SetupTokenRequest">Richiedi un nuovo token</span> nella pagina di configurazione e copialo dal log. |
| Il test di connessione della configurazione non riesce con `localhost` o `127.0.0.1` come host | All'interno del container, `localhost` è il container di ContextIndex stesso, non PostgreSQL. | PostgreSQL nello stesso progetto Compose: inserisci il nome del suo servizio, `postgres`. PostgreSQL sulla macchina host: inserisci `host.docker.internal`; su Linux aggiungi anche `extra_hosts: ["host.docker.internal:host-gateway"]` al servizio `contextindex` (`docker run`: `--add-host=host.docker.internal:host-gateway`). ContextIndex installato direttamente sulla macchina (msi, pkg, deb, rpm, archivio): `localhost` è corretto. Vedi [Configurazione al primo avvio → Quale host?](../getting-started/first-run-setup#which-host-docker-and-localhost). |
| `contextindex init: CONTEXTINDEX_DB_PASSWORD must differ from the superuser password` nel log di `postgres` | Le due password sono uguali. | Scegli due password diverse, rimuovi il volume (`docker volume rm <project>_contextindex-postgres`, solo se è nuovo e vuoto) e avvia di nuovo. |
| ContextIndex rimane in attesa di `postgres` all'infinito | Lo script di inizializzazione non è riuscito, quindi il controllo di integrità non viene mai superato. | Esegui `docker compose $F logs postgres`; correggi le variabili; un'inizializzazione non riuscita lascia un volume incompleto, rimuovilo. |
| La modifica di `CONTEXTINDEX_DB_PASSWORD` impedisce l'accesso a ContextIndex | La password del ruolo è stata impostata una sola volta durante l'inizializzazione. | Modificala anche in PostgreSQL: `ALTER ROLE contextindex PASSWORD '…'` (come `postgres`), poi riavvia. |
| Una cartella montata non viene indicizzata | Montaggio assente, percorso nel container errato oppure permesso di lettura mancante per l'UID 1654. | Controlla la sezione `volumes`, registra `/sources/...`, verifica i permessi. |
| <span class="ci-msg" data-key="SourcePathHostFolderNotShared">D:\docs è una cartella del tuo computer che ContextIndex in Docker non può vedere. Esegui di nuovo il file di avvio (start-contextindex) e aggiungi questa cartella o una cartella superiore, oppure montala nel tuo file Compose; poi sceglila di nuovo.</span> | La cartella del tuo computer non è montata nel container. | Esegui di nuovo il [file di avvio](#start-file) e aggiungila (o una cartella superiore), oppure montala nel tuo file Compose. |
| `Not added: … holds this folder with the database passwords (.env)` o `… is a whole drive` | Il file di avvio rifiuta un'unità, una cartella del sistema operativo e una cartella che contiene la cartella di avvio. | Scegli la cartella che contiene i tuoi progetti. |
| Mancano le informazioni Git per un repository | Controllo della proprietà da parte di Git. | Vedi [Sorgenti e Git](#sources-and-git). |
| *400 Bad Request* | Apertura con un altro nome host in modalità locale. | Usa `http://127.0.0.1:5184` oppure imposta `AllowedHosts`. |

Per saperne di più: [Risoluzione dei problemi](../troubleshooting/).

## Pagine correlate {#related-pages}

- [Configurazione al primo avvio](../getting-started/first-run-setup)
- [PostgreSQL con pgvector](./postgresql)
- [Aggiornamento](./upgrading), [Backup e ripristino](./backup-and-restore), [Disinstallazione](./uninstall)

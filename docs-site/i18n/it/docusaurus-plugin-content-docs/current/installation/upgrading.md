---
title: "Aggiornamento"
description: "Aggiorna ContextIndex a una nuova versione: dall'applicazione o manualmente, i criteri di migrazione, i backup, la procedura per ogni tipo di installazione, il trasferimento del ruolo PostgreSQL in Docker, il ripristino della versione precedente, gli aggiornamenti interrotti e tutti i messaggi di rifiuto."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Un aggiornamento sostituisce il **programma** e conserva i **dati**. La nuova versione aggiorna lo schema dei database quando necessario,
ma mai senza un backup: i database SQLite vengono salvati e verificati automaticamente, mentre per i database PostgreSQL devi prima eseguire
tu il backup. Non viene mai tentato un downgrade: una versione precedente rifiuta un database aggiornato da una versione più recente.

## Prima di ogni aggiornamento {#before-every-upgrade}

1. **Leggi le note di rilascio** (`CHANGELOG.md` nell'archivio, oppure **Note di rilascio** nella navigazione dell'interfaccia) per verificare se sono necessari passaggi manuali.
2. **Verifica cosa cambierà:** con la CLI della **nuova** versione,

   ```bash
   contextindex migrate status
   ```

   ```text
   ContextIndex <version>
   Management database (Sqlite): upgrade required
     applied migrations: <n>, latest known: <migration>
     pending: <migration>, <migration>
   ```

   Lo stato è uno tra `up to date`, `upgrade required`, `new (not initialized)` o `NEWER than this version` (in quest'ultimo caso il codice di uscita è
   2: il database appartiene a una versione più recente). Quando il database di gestione è aggiornato, il comando elenca anche i database
   di progetto con una versione precedente dello schema della conoscenza.
3. **Esegui un backup**: `contextindex backup` per SQLite; `pg_dump` per PostgreSQL. Vedi [Backup e ripristino](./backup-and-restore).

## I criteri di migrazione {#the-migration-policy}

Solo due processi modificano uno schema: l'**host web** all'avvio e `contextindex migrate`. Tutti gli altri comandi e il server MCP
locale rifiutano di operare su un database con uno schema precedente.

| Processo | Database nuovo e vuoto | Database esistente, schema precedente | Database di una versione più recente |
|---|---|---|---|
| Host web, `AutomaticUpgrade=Safe` (predefinito) | creato | SQLite: aggiornato dopo un backup verificato. PostgreSQL: **rifiutato** con istruzioni | rifiutato |
| Host web, `AutomaticUpgrade=Always` | creato | aggiornato; PostgreSQL senza backup da parte di ContextIndex (sotto la tua responsabilità, con registrazione nel log) | rifiutato |
| Host web, `AutomaticUpgrade=Never` | rifiutato (esegui `migrate`) | rifiutato (esegui `migrate`) | rifiutato |
| `contextindex migrate` | creato | SQLite: aggiornato dopo un backup verificato (`--skip-backup` per saltarlo). PostgreSQL: richiede `--confirm-backup` | rifiutato |
| Altri comandi CLI (`index`, `search`, `projects`, `setup-admin`, `models`, `info`, …) | creato | **rifiutato** | rifiutato |
| Server MCP locale (`contextindex mcp`) | **rifiutato** | **rifiutato** | rifiutato |

La chiave è `ContextIndex:Database:Migrations:AutomaticUpgrade` (variabile d'ambiente
`ContextIndex__Database__Migrations__AutomaticUpgrade`). Nella stessa sezione sono presenti altre due chiavi: `BackupDirectory` (valore predefinito
`<data>/backups`) e `LockTimeoutSeconds` (valore predefinito `120`, il tempo per cui un processo attende mentre un altro modifica lo schema).

**Come si svolge un aggiornamento:**

1. Viene letto lo stato dello schema. Le migrazioni sconosciute a questa versione (scritte da una versione più recente) bloccano ogni processo.
2. Viene acquisito un lock (SQLite: un file di lock `<database>.schema.lock`; PostgreSQL: un advisory lock). Gli altri processi attendono.
3. SQLite: una copia coerente del database, del portachiavi e di `database.json` viene scritta in
   `<backups>/<timestamp>-pre-upgrade-<version>/`, inizialmente come `.partial`, e rinominata dopo la verifica (controllo di integrità e cronologia
   delle migrazioni). **Senza un backup verificato l'aggiornamento non viene eseguito**, anche quando lo spazio libero sul disco è insufficiente; l'errore indica quanto spazio
   è necessario.
4. Viene rimosso l'eventuale lock di migrazione lasciato da un precedente aggiornamento terminato forzatamente.
5. Le migrazioni vengono applicate, ciascuna nella propria transazione, e il risultato viene controllato.

I **database di progetto** seguono le stesse regole all'apertura: uno schema della conoscenza precedente viene aggiornato solo dall'host web o da
`contextindex migrate` (i file SQLite dopo una copia in `<data>/projects/backups/`, i database PostgreSQL solo con `--confirm-backup` o
`AutomaticUpgrade=Always`), ciascuno in un'unica transazione. Un database di progetto di una versione più recente rende indisponibile solo quel progetto; non viene
mai modificato.

### Versione 5 dello schema della conoscenza: relazioni verso progetti collegati {#knowledge-schema-version-5}

La versione attuale dello schema della conoscenza è la 5. Aggiunge la colonna `target_project_id` alle relazioni di ogni database di progetto (e delle
tabelle condivise della conoscenza del database di gestione): gli analizzatori possono indicare il progetto collegato a cui punta una relazione
(API dei plugin 1.7, [analizzatori](../developer-guide/analyzers#dropped-relations)). La colonna resta vuota nelle relazioni esistenti, che non cambiano.

I database di progetto SQLite vengono aggiornati senza copia di backup, quelli PostgreSQL senza `--confirm-backup`. Il database di gestione
riceve una migrazione (`KnowledgeSchemaV5`) che segue le [regole consuete](#the-migration-policy).

### Versione 4 dello schema della conoscenza: ricerche più rapide nei progetti di grandi dimensioni {#knowledge-schema-version-4}

La versione 4 dello schema della conoscenza aggiunge a ogni database di progetto (e alle tabelle condivise della conoscenza
del database di gestione) gli indici di cui i progetti di grandi dimensioni hanno bisogno per ricerche rapide:

- `ix_kn_entities_name_rank` (SQLite e PostgreSQL): le ricerche di entità per nome (`find_entities`, la ricerca di entità di API, CLI e
  chat) confrontano e ordinano i candidati nell'indice e leggono solo le entità che restituiscono. In un progetto con 900.000 entità una
  ricerca non legge più ogni entità.
- `ix_kn_chunks_document_hash` (SQLite): una ricerca semantica o ibrida con filtri sui documenti (tipi, prefisso del percorso, branch)
  trova i chunk che li soddisfano senza leggerne il testo.
- `ix_kn_entities_name_trgm` (PostgreSQL, dove è possibile creare l'estensione `pg_trgm`, uno dei moduli contrib standard di PostgreSQL):
  le ricerche di sottostringhe nei nomi delle entità usano un indice di trigrammi. Senza l'estensione, o senza il permesso di crearla, il
  passaggio riesce comunque e le ricerche per nome scorrono i nomi come prima.

Il passaggio **aggiunge solo indici** e non modifica alcun dato: i database SQLite vengono aggiornati senza copia di backup, i database di
progetto PostgreSQL senza `--confirm-backup` (anche con l'impostazione predefinita `AutomaticUpgrade=Safe`). Gli indici vengono creati una
sola volta, quando la nuova versione apre un database di progetto: pochi secondi per i progetti piccoli, circa un minuto per un
progetto con 500.000 chunk. Finché un database non viene aggiornato (il server MCP stdio non esegue mai aggiornamenti), le ricerche
funzionano come prima, solo più lentamente.

### Versione 3 dello schema della conoscenza: statistiche dei progetti più rapide {#knowledge-schema-version-3}

La versione 3 dello schema della conoscenza aggiunge due indici a ogni database di progetto (e alle tabelle condivise della
conoscenza del database di gestione), e le statistiche dei progetti (documenti per tipo con la loro dimensione, relazioni per grado di
certezza) vengono lette da questi indici invece che dalle righe delle tabelle: in un progetto con un milione di relazioni la pagina
*Indicizzazione*, la Panoramica e gli elenchi dei progetti non attendono più decine di secondi questi conteggi.

- Il passaggio **aggiunge solo indici** e non modifica alcun dato: i database SQLite vengono aggiornati senza copia di backup, i database di
  progetto PostgreSQL senza `--confirm-backup` (anche con l'impostazione predefinita `AutomaticUpgrade=Safe`).
- Gli indici vengono creati una sola volta, quando la nuova versione apre un database di progetto: pochi secondi per i progetti piccoli,
  circa mezzo minuto per un progetto con un milione di relazioni. Nel frattempo le ricerche e le statistiche di quel progetto attendono.

### Versione 2 dello schema della conoscenza: ricerca per parole chiave su PostgreSQL {#knowledge-schema-version-2}

La versione 2 dello schema della conoscenza modifica solo i database di progetto **PostgreSQL** (e le tabelle condivise della conoscenza di un
database di gestione PostgreSQL): la ricerca per parole chiave ora usa la stessa tokenizzazione e lo stesso ordinamento per rilevanza di SQLite (token di FTS5 e BM25), vedi
[Ricerca per parole chiave su PostgreSQL](../administration/database#keyword-search-on-postgresql).

- **PostgreSQL** richiede la consueta conferma dell'aggiornamento: esegui un backup, poi `contextindex migrate --confirm-backup` (oppure
  `AutomaticUpgrade=Always`), come descritto [di seguito](#postgresql-direct-installation-or-server). Fino ad allora l'host web rifiuta i database
  precedenti e la versione precedente continua a funzionare.
- Il passaggio **aggiunge solo due colonne**, quindi è rapido e non mantiene un lock a lungo. In seguito il server popola i chunk esistenti in
  background, 1.000 per transazione, e crea il nuovo indice in modo concorrente. La ricerca rimane sempre disponibile: la ricerca per parole chiave continua a usare la
  colonna precedente fino al completamento del popolamento. Se il popolamento viene interrotto, riprende dai chunk ancora vuoti.
- I database **SQLite** registrano la versione 2 senza alcuna modifica e senza una copia di backup.
- Non è necessaria alcuna estensione oltre a pgvector.

### Modifiche agli analizzatori: Tree-sitter {#tree-sitter-re-analysis}

Un aggiornamento con una nuova versione di un analizzatore analizza nuovamente i file di quell'analizzatore alla successiva esecuzione del progetto (la versione dell'analizzatore
fa parte dell'impronta di ogni documento); non è necessario alcun intervento manuale e le chiavi delle entità rimangono le stesse, quindi link, ricerche salvate e client MCP
continuano a funzionare.

- **Tree-sitter (prima versione):** i file TypeScript, JavaScript, Python, Java e Go vengono analizzati con alberi sintattici e le loro chiamate vengono
  aggiunte al grafo ([Analizzatori: Tree-sitter](../developer-guide/analyzers#tree-sitter)). L'esecuzione successiva analizza nuovamente questi file
  e crea il grafo delle chiamate di ogni cartella sorgente; le funzioni locali erroneamente segnalate a livello di file scompaiono. Nient'altro viene
  analizzato di nuovo.
- **Tree-sitter per tutti i linguaggi** (analizzatori `tree-sitter` e `tree-sitter-calls` 1.1.0, analizzatore strutturale `code` 1.1.0): anche Rust,
  PHP, Ruby, C, C++, Scala, gli script di shell e gli script dei componenti Vue e Svelte vengono analizzati con alberi sintattici, mentre
  Haskell (`.hs`) e Julia (`.jl`) sono nuovi linguaggi supportati. L'esecuzione successiva del progetto analizza nuovamente ogni file di codice, anche quelli dei
  linguaggi che mantengono l'analisi strutturale (Kotlin, Swift, PowerShell, Lua, ...: correzioni per generici annidati e annotazioni); i file di configurazione,
  la documentazione, C#, SQL e Dart mantengono la propria impronta. Le dichiarazioni rilevate solo a causa di errori nei pattern per riga (all'interno di
  stringhe, funzioni locali) scompaiono e vengono rilevati i metodi che i pattern non individuavano. La revisione 5 dei valori predefiniti aggiunge `.hs` e `.jl` alle estensioni
  di codice memorizzate una sola volta (un elenco salvato da un amministratore con questa versione non viene modificato di nuovo), quindi l'esecuzione successiva su una cartella di codice
  indicizza anche i file Haskell e Julia. Le nove nuove grammatiche aumentano le dimensioni degli archivi di rilascio di circa 4–5 MB compressi per piattaforma.
- **Per mantenere l'analisi precedente**, imposta `CONTEXTINDEX_TREE_SITTER=0` per l'host web e la CLI (l'esecuzione successiva analizza quindi nuovamente questi
  file con l'analisi strutturale). *Amministrazione → Plugin → Linguaggi supportati* mostra il livello applicato
  ([Plugin](../administration/plugins#supported-languages)).

## Dall'applicazione {#from-the-application}

Un'installazione diretta (un archivio di rilascio estratto, come servizio Windows, servizio systemd, daemon o agente launchd, o in una console) può
installare da sola una release più recente: **Amministrazione → Aggiornamenti**, <span class="ci-ui" data-key="UpdInstButton">Installa aggiornamento</span>, quindi
<span class="ci-ui" data-key="UpdInstRestart">Riavvia e installa</span> (oppure `contextindex updates install <version>` e `contextindex updates install-restart`).
Segue le stesse regole della procedura manuale descritta sotto, in modo automatizzato:

| Passaggio manuale | Installazione dall'applicazione |
|---|---|
| Verificare il download | SHA-256 confrontato con `SHA256SUMS.txt` e con il digest di GitHub, quindi un avvio di prova di entrambi i nuovi programmi su questo computer. |
| Installare accanto alla vecchia versione, mai sopra | Estratta in `<folder>.update-<version>` accanto all'installazione (struttura con collegamento Linux/macOS: `contextindex-<version>-<rid>` e il collegamento `current`). |
| Eseguire il backup | La nuova versione esegue il backup (verificato) di SQLite prima dell'aggiornamento; PostgreSQL richiede il tuo `pg_dump` e la conferma <span class="ci-ui" data-key="UpdInstConfirmBackup">Ho eseguito il backup di tutti i database PostgreSQL (pg_dump)</span>. |
| Arrestare, puntare il servizio alla nuova cartella, avviare | Un solo riavvio: le cartelle vengono scambiate mentre non è in esecuzione alcun processo ContextIndex (Windows: uno script di supporto PowerShell dopo la fine del processo); il gestore dei servizi (codice di uscita 75) o ContextIndex avvia la nuova versione. |
| Conservare la vecchia cartella per tornare indietro | Conservata come `<folder>.previous-<version>`; **ripristino automatico** quando la nuova versione non si avvia, incluso il database SQLite che ha aggiornato. |

Cosa richiede e cosa non fa mai da sola: l'account del server deve poter creare e rinominare cartelle accanto all'installazione, e il gestore
dei servizi deve riavviare il processo. L'unità systemd protetta predefinita mantiene `/opt` in sola lettura e un servizio Windows in
`C:\Program Files` non può scrivervi, quindi la pagina spiega cosa manca e mostra i comandi che un amministratore può eseguire, oppure i comandi
manuali riportati sotto. ContextIndex non modifica mai da solo autorizzazioni o servizi. Dettagli, tutti gli stati e i messaggi:
[Aggiornamenti: Installare un aggiornamento](../administration/updates#installing-an-update).

I container non vengono mai aggiornati dall'applicazione: vedi [Docker](#docker) sotto.

## Pacchetti di installazione (MSI, pkg, deb, rpm) {#installer-packages}

I file del programma di un'installazione fatta con un pacchetto di installazione appartengono al gestore di pacchetti. L'aggiornamento integrato nell'applicazione
non li sostituisce: **Amministrazione → Aggiornamenti** mostra invece il comando ([Aggiornamenti](../administration/updates)).

**1. Backup.** Il pacchetto non modifica mai la directory dei dati del servizio, ma un backup è la tua via di ritorno
([Backup e ripristino](./backup-and-restore)).

**2. Scarica** il pacchetto della nuova versione e controllalo ([Verificare un download](./verify-download)).

**3. Installalo** con lo stesso comando della prima installazione:

```powershell
# Windows (elevated PowerShell)
msiexec /i contextindex-0.9.0-beta.4-win-x64.msi
```

```bash
# macOS
sudo installer -pkg contextindex-0.9.0-beta.4-osx-arm64.pkg -target /
# Debian, Ubuntu
sudo apt install ./contextindex-0.9.0-beta.4-linux-x64.deb
# Fedora, RHEL and compatible
sudo dnf install ./contextindex-0.9.0-beta.4-linux-x64.rpm
```

Il programma di installazione sostituisce il programma e riavvia il servizio (un servizio che hai fermato resta fermo su Debian, Ubuntu e sistemi RPM). Nella
versione del pacchetto dei sistemi Debian e RPM una pre-release come `0.9.0-beta.4` si scrive `0.9.0~beta.4`; il pacchetto Windows la converte in `0.9.201`.

**4. Controlla.** Il nuovo host web aggiorna i database all'avvio ([la policy di migrazione](#the-migration-policy)); `contextindex migrate status`
mostra prima lo stato.

Un pacchetto più vecchio è un downgrade: l'MSI lo rifiuta e una versione più vecchia rifiuta un database che una versione più recente ha aggiornato
(ripristina prima il backup, vedi [Rollback](#rollback)).

## Installazione diretta con SQLite {#direct-installation-with-sqlite}

Questa è l'installazione locale predefinita (Windows, Linux, macOS).

1. **Interrompi** ContextIndex: l'host web e qualsiasi comando `contextindex` o server MCP che usa la stessa directory dei dati (chiudi la sessione del tuo
   agente di programmazione).
2. **Esegui un backup** (consigliato; anche l'host web esegue un proprio backup prima dell'aggiornamento): `contextindex backup`.
3. **Installa la nuova versione accanto a quella precedente**: estrai l'archivio in una nuova cartella. Non estrarlo mai sopra l'installazione
   in esecuzione.
4. **Fai puntare tutto alla nuova cartella**: l'attività pianificata, il servizio Windows (`sc.exe config ContextIndex binPath= …`, vedi
   [Esecuzione come servizio](../administration/running-as-a-service.md#windows-service)), il link `current` dell'unità systemd o l'agente di avvio; la voce nel `PATH` o il link simbolico della
   CLI; il comando nella configurazione del tuo client MCP. Se usi la CLI come [strumento .NET](../cli/index.md#net-tool), aggiornala alla
   stessa versione usando i pacchetti della nuova release (scaricati in una cartella dedicata):
   `dotnet tool update -g ContextIndex.Cli --version <new version> --source <folder>`. Lo strumento e l'host web devono avere la stessa versione:
   una CLI precedente o più recente rifiuta il database.
5. **Avvia il nuovo host web.** Esegue il backup, verifica e aggiorna i database e registra le operazioni nel log:

   ```text
   info: ContextIndex.Infrastructure.Persistence.SchemaMigrator[0]
         Verified pre-upgrade backup: <data>/backups/<yyyyMMddTHHmmssZ>-pre-upgrade-<version>
   info: ContextIndex.Infrastructure.Persistence.SchemaMigrator[0]
         Applying <n> database migration(s): <migration>, …
   ```

   In alternativa, esegui prima `contextindex migrate` con la nuova CLI, poi avvia l'host.
6. Conserva la vecchia cartella finché non sei sicuro; ti permette di tornare indietro (vedi [Ripristino della versione precedente](#rollback)).

Su Linux con la struttura dell'[installazione server](./linux#3-install-as-a-server-systemd-system-service):

```bash
sudo tar -xzf contextindex-<new>-linux-x64.tar.gz -C /opt/contextindex
sudo systemctl stop contextindex
sudo -u contextindex /opt/contextindex/current/cli/contextindex --data /var/lib/contextindex backup
sudo ln -sfn /opt/contextindex/contextindex-<new>-linux-x64 /opt/contextindex/current
sudo systemctl start contextindex
sudo journalctl -u contextindex -f
```

## PostgreSQL: installazione diretta o server {#postgresql-direct-installation-or-server}

ContextIndex non può eseguire il backup di PostgreSQL. Per questo, per impostazione predefinita, l'host web **non** aggiorna un database PostgreSQL; rifiuta di avviarsi
e ti indica cosa fare, mentre la versione precedente continua a funzionare con il database invariato.

1. **Interrompi tutti i processi ContextIndex** che usano il database.
2. **Esegui un backup** del database di gestione e di ogni database di progetto. I loro nomi sono elencati in Amministrazione → Connessioni ai database
   → Database di progetto, oppure:

   ```bash
   psql -U contextindex -d postgres -Atc "select datname from pg_database where datname like 'ci_%'"
   pg_dump -U contextindex -Fc -f contextindex.dump contextindex
   pg_dump -U contextindex -Fc -f ci_orders_3f2a9c1b07.dump ci_orders_3f2a9c1b07     # once per project database
   ```

   Esegui anche il backup del portachiavi e di `database.json`: `contextindex backup --management-only` li copia entrambi e segnala che i dati PostgreSQL
   non sono inclusi.
3. **Aggiorna** con la CLI della nuova versione:

   ```bash
   contextindex migrate --confirm-backup
   ```

4. **Avvia** il nuovo host web.

Per i database gestiti con ripristino a un punto nel tempo puoi impostare `ContextIndex__Database__Migrations__AutomaticUpgrade=Always` al posto del passaggio 3.

### Più istanze o orchestratori {#several-instances-or-orchestrators}

- Esegui la migrazione **una sola volta**, come passaggio separato prima della distribuzione dei nuovi host web (ad esempio un processo Kubernetes o un passaggio di distribuzione
  con la nuova immagine che esegue `contextindex migrate --confirm-backup`), e imposta `AutomaticUpgrade=Never` sugli host web.
- Durante un aggiornamento progressivo, le istanze precedenti e quelle nuove condividono brevemente il database. Se la migrazione di una release non è compatibile con le versioni precedenti, questo viene indicato
  nelle note di rilascio; in tal caso interrompi tutte le istanze precedenti prima della migrazione.
- **Ripristinare un'immagine precedente non ripristina il database.** Ripristina il backup, poi avvia la versione precedente.

## Docker {#docker}

L'immagine è la versione: aggiorna scaricando il nuovo tag e ricreando il container (i volumi vengono mantenuti). ContextIndex non modifica mai i
file all'interno di un container: andrebbero persi alla ricreazione del container e la vecchia immagine verrebbe eseguita di nuovo senza che nessuno se ne
accorga. La pagina **Aggiornamenti** mostra questi comandi per la tua versione con un pulsante di copia. Non ricreare mai il container con un tag
**precedente** dopo un aggiornamento: la versione precedente rifiuta il database aggiornato; ripristina prima il backup eseguito prima dell'aggiornamento
([Ripristino della versione precedente](#rollback)).

### SQLite (`compose.release.yaml`) {#sqlite-composereleaseyaml}

```bash
docker compose -f compose.release.yaml exec contextindex contextindex backup   # optional manual backup into the data volume
# set CONTEXTINDEX_VERSION in .env to the new version (an explicit version, never "latest")
docker compose -f compose.release.yaml pull
docker compose -f compose.release.yaml up -d                                   # recreates the container; the volumes are kept
docker compose -f compose.release.yaml logs contextindex                       # shows the backup and the applied migrations
```

### PostgreSQL (`compose.release.yaml` + `compose.release.postgres.yaml`) {#postgresql-composereleaseyaml--composereleasepostgresyaml}

```bash
F="-f compose.release.yaml -f compose.release.postgres.yaml"
docker compose $F stop contextindex
# back up every database (the superuser is postgres on volumes created with the current files, contextindex on older ones)
docker compose $F exec -T postgres psql -U postgres -d postgres -Atc "select datname from pg_database where datname = 'contextindex' or datname like 'ci_%'"
docker compose $F exec -T postgres pg_dump -U postgres -Fc contextindex > contextindex-pre-upgrade.dump   # repeat for every ci_* database
# set CONTEXTINDEX_VERSION in .env to the new version
docker compose $F pull
docker compose $F run --rm --entrypoint contextindex contextindex migrate --confirm-backup
docker compose $F up -d
```

Conserva i dump al di fuori dei volumi Docker.

### Docker senza Compose {#docker-run}

Un container avviato con `docker run` ([Avvio rapido](./docker#quick-start)) viene ricreato con il nuovo tag e le **stesse** opzioni di prima (porte, volumi, ambiente); cambia solo il tag:

```bash
docker pull ghcr.io/context-index/contextindex:<version>
docker exec contextindex contextindex backup                # optional manual backup into the data volume
docker stop contextindex && docker rm contextindex          # the volumes are kept
# start it again with the SAME options as before (ports, volumes, environment), only the tag changes
docker run -d --name contextindex --restart unless-stopped -p 127.0.0.1:5184:8080 \
  -v contextindex-data:/data -v contextindex-models:/data/models --read-only --tmpfs /tmp \
  ghcr.io/context-index/contextindex:<version>
docker logs -f contextindex                                 # shows the backup and the applied migrations
```

### PostgreSQL in Docker: passa a un ruolo applicativo dedicato {#postgresql-in-docker-switch-to-a-dedicated-application-role}

Gli attuali overlay di Compose creano un **ruolo applicativo dedicato** quando viene inizializzato un volume PostgreSQL (vedi
[Docker](./docker#what-the-init-script-creates)): ContextIndex si connette come `contextindex` con `CREATEDB` ma senza privilegi di superutente,
e il superutente `postgres` ha una propria password (`CONTEXTINDEX_DB_SUPERUSER_PASSWORD`).

I volumi creati **prima** di questa modifica continuano a funzionare, ma ContextIndex vi si connette ancora come superutente `contextindex` (il
superutente di inizializzazione dell'immagine; PostgreSQL non può revocargli i privilegi di superutente e gli script di inizializzazione non vengono mai eseguiti su un volume esistente). Il
controllo <span class="ci-ui" data-key="CheckCreateDatabase">Privilegio di creazione di database</span> della connessione salvata mostra quindi
<span class="ci-ui">'contextindex' è un superutente (un ruolo con il solo CREATEDB è sufficiente e più sicuro).</span> Per passare a un
ruolo applicativo separato su un volume di questo tipo, ad esempio `contextindex_app`:

```bash
F="-f compose.release.yaml -f compose.release.postgres.yaml"     # from source: F="-f compose.yaml -f compose.postgres.yaml"
docker compose $F stop contextindex
# 1. Back up every database first (pg_dump as above, with -U contextindex).
# 2. The application role (a new, different password) and pgvector in template1, as the existing superuser:
docker compose $F exec -T -e APP_PASSWORD='<new application password>' postgres psql -U contextindex -d postgres -v ON_ERROR_STOP=1 <<'SQL'
\getenv app_password APP_PASSWORD
CREATE ROLE contextindex_app LOGIN CREATEDB NOSUPERUSER NOCREATEROLE NOREPLICATION NOBYPASSRLS PASSWORD :'app_password';
\connect template1
CREATE EXTENSION IF NOT EXISTS vector;
SQL
# 3. Hand the management database and every project database (ci_*) to it, with everything ContextIndex created in them.
#    With a runtime role in the saved PostgreSQL connection add: -v runtime_user=<runtime role>
for db in $(docker compose $F exec -T postgres psql -U contextindex -d postgres -Atc "SELECT datname FROM pg_database WHERE datname = 'contextindex' OR datname LIKE 'ci\_%'"); do
  docker compose $F exec -T postgres psql -U contextindex -d "$db" -v ON_ERROR_STOP=1 -v new_owner=contextindex_app < docker/postgres/transfer-ownership.sql
done
```

Poi:

1. Imposta in `.env`: `CONTEXTINDEX_DB_USER=contextindex_app`, `CONTEXTINDEX_DB_PASSWORD=<new application password>` e
   `CONTEXTINDEX_DB_SUPERUSER_PASSWORD=<the previous CONTEXTINDEX_DB_PASSWORD>` (il superutente `contextindex` mantiene la propria password; la
   variabile viene letta solo quando viene inizializzato un volume).
2. Riavvia: `docker compose $F up -d`.
3. Modifica la connessione PostgreSQL salvata (**Amministrazione → Connessioni ai database**): imposta <span class="ci-ui" data-key="ProvisioningUser">Utente di provisioning</span>
   su `contextindex_app` con la nuova password, quindi seleziona <span class="ci-ui" data-key="RetestConnection">Verifica di nuovo la connessione salvata</span>. Tutti i controlli vengono superati e la
   nota sul superutente scompare.
4. Se vuoi, cambia la password del superutente (`ALTER ROLE contextindex PASSWORD '…'`), poiché finora ContextIndex la conosceva.

`docker/postgres/transfer-ownership.sql` trasferisce la proprietà del database, delle relative tabelle, viste, sequenze, funzioni, tipi e schemi (ma non degli
oggetti delle estensioni come pgvector) e può essere eseguito nuovamente in sicurezza.

## Ripristino della versione precedente {#rollback}

Il ripristino della versione precedente riporta allo stato prima dell'aggiornamento; le modifiche apportate dopo l'aggiornamento vanno perse. La vecchia versione rifiuta un
database aggiornato (<span class="ci-msg">The management database was upgraded by a newer ContextIndex version: …</span>), quindi il backup va
eseguito prima.

**SQLite (installazione diretta o Docker):** arresta tutti i processi, quindi ripristina dalla cartella di backup
(`<data>/backups/<timestamp>-pre-upgrade-<version>`):

```bash
contextindex backup verify <backup-folder>          # hashes and SQLite integrity; works with the new or the old version
cp <backup-folder>/management/contextindex.db <data>/contextindex.db
rm -f <data>/contextindex.db-wal <data>/contextindex.db-shm
cp -r <backup-folder>/keys/. <data>/keys/            # only if the key ring changed or was lost
cp <backup-folder>/database.json <data>/             # if present
# project databases from a manual backup: cp <backup-folder>/projects/*.db <data>/projects/ (and remove their -wal/-shm files)
```

I database di progetto aggiornati in seguito hanno le proprie copie in `<data>/projects/backups/<name>.v<version>.<timestamp>.db`. Avvia quindi la
vecchia versione (Docker: reimposta `CONTEXTINDEX_VERSION` al valore precedente ed esegui `docker compose up -d`).

**PostgreSQL:** arresta tutti i processi, ripristina i dump (`pg_restore --clean --if-exists -d contextindex contextindex.dump`, e analogamente per
ogni database di progetto), ripristina `keys/` e `database.json` se necessario, quindi avvia la vecchia versione.

## Aggiornamenti interrotti {#interrupted-upgrades}

| Interruzione | Stato | Cosa fare |
|---|---|---|
| Durante il backup | Una cartella `<name>.partial` nella cartella di backup; il database non è stato modificato | Riavvia; elimina la cartella `.partial`. |
| Dopo il backup, durante la migrazione | Ogni migrazione è una transazione: il database si trova all'ultima migrazione completata | Riavvia; il blocco di migrazione rimasto attivo viene rimosso automaticamente e viene creato un nuovo backup. |
| Durante l'aggiornamento di un database di progetto | La transazione è stata annullata: la versione precedente è intatta | Riavvia. |
| Il processo è stato terminato mentre deteneva il blocco dello schema | Il sistema operativo o il server rilascia il blocco | Riavvia. |

## Messaggi {#messages}

| Messaggio | Chi lo mostra | Soluzione |
|---|---|---|
| <span class="ci-msg">The PostgreSQL management database needs an upgrade to this ContextIndex version (…; pending migrations: …). ContextIndex cannot back up PostgreSQL itself: back up the database (pg_dump -Fc), then run 'contextindex migrate --confirm-backup' (Docker: docker compose run --rm --entrypoint contextindex contextindex migrate --confirm-backup), or set ContextIndex:Database:Migrations:AutomaticUpgrade=Always if backups are guaranteed otherwise. The previous version keeps working with the unchanged database.</span> | Host web all'avvio | [Procedura per PostgreSQL](#postgresql-direct-installation-or-server) |
| <span class="ci-msg">Pending migrations: …. ContextIndex cannot back up PostgreSQL databases. Back up the management database and the project databases (pg_dump -Fc), then repeat with --confirm-backup.</span> | `contextindex migrate` | Esegui il backup, quindi aggiungi `--confirm-backup`. |
| <span class="ci-msg">The database schema is older than this ContextIndex version (…; pending migrations: …). Ordinary commands never upgrade an existing database: run 'contextindex migrate' (or start the web host) first.</span> | Altri comandi CLI | Esegui `contextindex migrate` oppure avvia l'host web una volta. |
| <span class="ci-msg">The database schema is older than this ContextIndex version (…; pending migrations: …). The stdio MCP server never upgrades databases: start the web host or run 'contextindex migrate'.</span> | Server MCP locale | Di solito: l'agente avvia ancora la **nuova** CLI mentre è in esecuzione l'host web della vecchia versione, o viceversa. Avvia una volta il nuovo host web. |
| <span class="ci-msg">ContextIndex is not initialized in this data directory/database. Start the web host once or run 'contextindex migrate'; the stdio MCP server never creates or changes a database.</span> | Server MCP locale | Il server MCP usa una directory dati diversa da quella dell'host web (imposta `ContextIndex__DataDirectory` nella configurazione MCP), oppure ContextIndex non è mai stato avviato. |
| <span class="ci-msg">The database schema needs an upgrade (pending migrations: …), and automatic migrations are disabled (ContextIndex:Database:Migrations:AutomaticUpgrade=Never). Run 'contextindex migrate' first.</span> | Host web con `AutomaticUpgrade=Never` | Esegui `contextindex migrate`. |
| <span class="ci-msg">The management database was upgraded by a newer ContextIndex version: it contains migrations this version (…) does not know (…). Downgrading is not supported. Install the newer version again, or restore the backup made before the upgrade (see docs/UPGRADING.md, 'Rollback').</span> | Tutti i processi di una versione precedente | Usa la versione più recente oppure [ripristina la versione precedente](#rollback). |
| <span class="ci-msg">The configured database contains tables but no ContextIndex migration history. Use an empty database or the database of a ContextIndex installation.</span> | Tutti i processi | La connessione punta al database di un'altra applicazione. Usa un database vuoto. |
| `error: project '…' (…): …` e `… project database(s) could not be checked or upgraded; the projects stay unavailable until this is fixed.` | `contextindex migrate` | La verifica o l'aggiornamento dei database di progetto indicati non è riuscito (irraggiungibili, di una versione più recente, non validi): consulta il messaggio di ciascuno. |

## Note di rilascio sul cambio di runtime {#release-notes-of-the-runtime-change}

ContextIndex viene eseguito su **.NET 11** (in precedenza usava .NET 10). Gli archivi di rilascio contengono il runtime, quindi non cambia nulla sul tuo
computer. L'immagine del container è passata da Ubuntu 24.04 a Ubuntu 26.04 (`mcr.microsoft.com/dotnet/aspnet:11.0`) e continua a essere eseguita con UID
1654 sulla porta 8080 con `/data`; i volumi e i file `.env` non richiedono modifiche. Per compilare dal codice sorgente serve l'SDK di .NET 11.

## Pagine correlate {#related-pages}

- [Backup e ripristino](./backup-and-restore)
- [contextindex migrate](../cli/migrate) e [contextindex backup](../cli/backup)
- [Aggiornamenti](../administration/updates): il controllo degli aggiornamenti nell'interfaccia

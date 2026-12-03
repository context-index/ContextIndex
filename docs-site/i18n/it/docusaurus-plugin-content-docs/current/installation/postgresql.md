---
title: "PostgreSQL con pgvector"
description: "Usa un server PostgreSQL per il database di gestione e i database di progetto: requisiti del server, ruolo di provisioning con CREATEDB, ruolo di runtime facoltativo, pgvector in template1, TLS, budget delle connessioni e connessione di ContextIndex."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

ContextIndex può conservare i dati su un server PostgreSQL anziché in file SQLite. È la configurazione consigliata per i server condivisi da un team, per molti
utenti simultanei e per progetti molto grandi: i vettori rimangono nel database con un indice HNSW (pgvector) anziché essere caricati
in memoria. La ricerca per parole chiave trova e ordina i risultati esattamente come su SQLite ([Ricerca per parole chiave su
PostgreSQL](../administration/database#keyword-search-on-postgresql)), quindi un progetto restituisce gli stessi risultati su entrambi.

PostgreSQL viene usato in due ambiti indipendenti:

| Ambito | Dove si sceglie | Note |
|---|---|---|
| **Database di gestione** (utenti, impostazioni, progetti, esecuzioni) | Nella [configurazione al primo avvio](../getting-started/first-run-setup#postgresql), tramite configurazione o in seguito in Amministrazione → Database | Un solo database, `contextindex` per impostazione predefinita. Se lo cambi in seguito, riparti con un database vuoto. |
| **Database di progetto** (uno per progetto) | Il server salvato in **Amministrazione → Connessioni ai database**; per ciascun progetto nella procedura guidata o con *Cambia database* | Ogni progetto ha un proprio database `ci_<project-id>_<hash>` su quel server. |

Puoi combinarli: un database di gestione SQLite con database di progetto PostgreSQL, o viceversa. La configurazione al primo avvio
salva anche il server specificato in Connessioni ai database, così i nuovi progetti possono usarlo subito.

## Requisiti del server {#server-requirements}

| Requisito | Motivo | Verifica |
|---|---|---|
| PostgreSQL **13 o successivo** | Funzionalità richieste dallo schema | <span class="ci-ui" data-key="CheckServerVersion">Versione di PostgreSQL</span> |
| Estensione **pgvector** installata sul server | Vettori e relativo indice HNSW | <span class="ci-ui" data-key="CheckPgvectorAvailable">pgvector disponibile</span> |
| pgvector abilitato in `template1` (oppure un superutente o pgvector contrassegnato come attendibile) | Un nuovo database di progetto deve poter abilitare pgvector; pgvector non è un'estensione attendibile | <span class="ci-ui" data-key="CheckPgvectorInstallable">pgvector nei nuovi database</span> |
| Un ruolo con **CREATEDB** (l'utente di provisioning) | Ogni progetto ha un proprio database, creato da questo ruolo, che ne è anche il proprietario | <span class="ci-ui" data-key="CheckCreateDatabase">Privilegio di creazione di database</span> |
| Connessioni sufficienti (`max_connections`) | Ogni processo ContextIndex mantiene dei pool di connessioni | La sezione *Connessioni* di Connessioni ai database |

L'installazione di pgvector su Windows, Debian/Ubuntu, Red Hat, macOS, Docker e servizi cloud gestiti è descritta passo passo in
[pgvector non è disponibile](../troubleshooting/pgvector-not-available#install-pgvector).

## 1. Installa PostgreSQL e pgvector {#1-install-postgresql-and-pgvector}

| Piattaforma | PostgreSQL | pgvector |
|---|---|---|
| Debian, Ubuntu | `sudo apt install postgresql-17` dal [repository APT di PostgreSQL](https://wiki.postgresql.org/wiki/Apt) | `sudo apt install postgresql-17-pgvector` |
| Red Hat, Rocky, Alma, Fedora | il [repository Yum di PostgreSQL](https://www.postgresql.org/download/linux/redhat/) | `sudo dnf install pgvector_17` |
| Windows | il programma di installazione EDB | compilalo con gli strumenti C++ di Visual Studio ([procedura](../troubleshooting/pgvector-not-available#windows-edb-installer)) |
| macOS | Homebrew o Postgres.app | `brew install pgvector`; Postgres.app lo include |
| Docker | l'immagine `pgvector/pgvector:pg17` (o un'altra versione principale) | incluso; l'overlay Compose di ContextIndex prepara tutto ([Docker](./docker#postgresql-composereleasepostgresyaml)) |
| Servizio cloud gestito | PostgreSQL 13 o successivo del fornitore | abilita l'estensione `vector` nelle impostazioni del fornitore |

Sostituisci `17` con la tua versione principale. Funzionano tutte le versioni dalla 13 in poi; usane una recente.

## 2. Crea i ruoli {#2-create-the-roles}

Connettiti come superutente (ad esempio con `sudo -u postgres psql`) ed esegui:

```sql
-- The provisioning user: creates and owns the project databases and their schema. Not a superuser.
CREATE ROLE contextindex LOGIN CREATEDB PASSWORD 'choose-a-long-password';

-- Optional, recommended: the runtime user for all reads and writes. No CREATEDB.
CREATE ROLE contextindex_runtime LOGIN PASSWORD 'choose-another-long-password';

-- pgvector for every database created from now on (new databases are copies of template1).
\c template1
CREATE EXTENSION IF NOT EXISTS vector;
```

| Ruolo | Privilegi | Utilizzo |
|---|---|---|
| Utente di provisioning (`contextindex`) | `LOGIN CREATEDB` | Creazione dei database di progetto, proprietà dei database e migrazione del relativo schema (schema della conoscenza, indice HNSW per ciascun modello di embedding). Se PostgreSQL viene usato come database di gestione, è proprietario anche di quel database. |
| Utente di runtime (`contextindex_runtime`, facoltativo) | Solo `LOGIN` | Tutte le letture e scritture dei database di progetto. Per ogni nuovo database di progetto, ContextIndex gli concede `CONNECT` (revocato a `PUBLIC`), `SELECT, INSERT, UPDATE, DELETE` sulle tabelle e `USAGE, SELECT` sulle sequenze, anche come privilegi predefiniti. Nessun privilegio DDL. |

Senza un utente di runtime, l'utente di provisioning esegue tutte le operazioni. Puoi usare anche un superutente come utente di provisioning, ma in quel caso la verifica mostra
<span class="ci-ui">'postgres' è un superutente (un ruolo con il solo CREATEDB è sufficiente e più sicuro).</span> ContextIndex non concede mai
`CREATEDB` o privilegi di superutente a nessuno.

## 3. Consenti la connessione {#3-allow-the-connection}

Quando ContextIndex viene eseguito su una macchina diversa da quella di PostgreSQL:

```ini title="postgresql.conf"
listen_addresses = '*'          # or the server's address
ssl = on                        # with ssl_cert_file and ssl_key_file
```

```text title="pg_hba.conf"
# TYPE   DATABASE  USER                               ADDRESS          METHOD
hostssl  all       contextindex,contextindex_runtime  10.0.0.20/32     scram-sha-256
```

`all` è necessario perché ogni progetto crea un nuovo database (`ci_…`) e le verifiche si connettono anche al database di manutenzione
`postgres` e a `template1`. Poi ricarica la configurazione di PostgreSQL (`SELECT pg_reload_conf();`).

## 4. TLS {#4-tls}

| Modalità | Significato |
|---|---|
| <span class="ci-ui" data-key="TlsRequire">Richiedi</span> | Connessione crittografata. Con convalida del certificato <span class="ci-ui" data-key="ValidateFull">Autorità di certificazione e nome host</span> (predefinita), <span class="ci-ui" data-key="ValidateCa">Autorità di certificazione</span> o <span class="ci-ui" data-key="ValidateNone">Nessuna (solo crittografia)</span>. |
| <span class="ci-ui" data-key="TlsPrefer">Preferisci (TLS se offerto)</span> | Connessione crittografata quando il server offre TLS; il certificato non viene convalidato. |
| <span class="ci-ui" data-key="TlsDisable">Disattiva (non crittografato)</span> | Nessun TLS. Solo sulla stessa macchina o all'interno di una rete Docker. |

Se il certificato del server è emesso da una tua autorità di certificazione, inserisci il certificato radice (`.crt`, `.pem` o `.cer`) nella
cartella `certificates` della [directory dei dati](../administration/data-directory) e selezionalo come <span class="ci-ui" data-key="RootCertificate">Certificato radice</span>.
Altrimenti viene usato l'archivio certificati attendibili del sistema operativo. La configurazione al primo avvio offre le tre modalità con convalida completa
tramite l'archivio certificati attendibili del sistema operativo; puoi scegliere un certificato radice in seguito in Connessioni ai database.

## 5. Connetti ContextIndex {#5-connect-contextindex}

### Nella configurazione al primo avvio {#in-the-first-run-setup}

Scegli <span class="ci-ui" data-key="SetupUsePostgres">Usa invece PostgreSQL</span>, inserisci host, porta, utente di provisioning, relativa password, nome del database
di gestione e modalità TLS, quindi seleziona <span class="ci-ui" data-key="SetupUsePostgresSubmit">Verifica e usa PostgreSQL</span>. Ogni campo e verifica è spiegato in
[Configurazione al primo avvio](../getting-started/first-run-setup#postgresql).

### Tramite configurazione {#by-configuration}

Per le distribuzioni automatizzate o in container, imposta il database di gestione tramite le variabili d'ambiente:

```bash
ContextIndex__Database__Provider=PostgreSql
ContextIndex__Database__ConnectionString="Host=db.example.org;Port=5432;Database=contextindex;Username=contextindex;Password=<password>;SSL Mode=VerifyFull;Maximum Pool Size=20"
```

La stringa di connessione usa il formato Npgsql. Se il database non esiste, viene creato dalle migrazioni al primo avvio.
La configurazione ha quindi la precedenza sulla pagina della configurazione al primo avvio e su Amministrazione → Database. Conserva la password nelle variabili d'ambiente o in un
archivio di segreti, anziché in un file nel repository. La CLI legge le stesse variabili d'ambiente.

### Database di progetto: Connessioni ai database {#project-databases-database-connections}

In **Amministrazione → Connessioni ai database**, l'unica connessione PostgreSQL dell'installazione presenta questi campi:

| Campo | Valore predefinito | Significato |
|---|---|---|
| <span class="ci-ui" data-key="HostOrIp">Nome host o indirizzo IP</span> | – | Il server |
| <span class="ci-ui" data-key="Port">Porta</span> | 5432 | Da 1 a 65535 |
| <span class="ci-ui" data-key="ProvisioningUser">Utente di provisioning</span> | – | <span class="ci-ui" data-key="ProvisioningUserHint">Richiede CREATEDB; è proprietario dei database di progetto e del relativo schema.</span> |
| <span class="ci-ui" data-key="Password">Password</span> | – | <span class="ci-ui" data-key="PasswordRequiredHint">Memorizzata in forma crittografata; non viene mai più mostrata.</span> Se lasci il campo vuoto durante la modifica, la password memorizzata viene mantenuta. |
| <span class="ci-ui" data-key="RuntimeUser">Utente di runtime (consigliato)</span> | vuoto | <span class="ci-ui" data-key="RuntimeUserHint">Un ruolo con privilegi limitati, senza CREATEDB, per tutte le letture e scritture; vuoto = l'utente di provisioning.</span> |
| <span class="ci-ui" data-key="RuntimePassword">Password di runtime</span> | – | Abilitata quando viene inserito un utente di runtime |
| <span class="ci-ui" data-key="TlsMode">Modalità SSL/TLS</span> | Richiedi | <span class="ci-ui" data-key="TlsModeHint">Richiedere TLS per i server raggiunti tramite rete.</span> |
| <span class="ci-ui" data-key="CertificateValidation">Convalida del certificato</span> | Autorità di certificazione e nome host | Solo con Richiedi |
| <span class="ci-ui" data-key="RootCertificate">Certificato radice</span> | Archivio certificati attendibili del sistema operativo | File della cartella `certificates` |
| <span class="ci-ui" data-key="ConnectionTimeout">Timeout di connessione</span> | 15 s | Da 1 a 300 s |
| <span class="ci-ui" data-key="MaintenanceDatabase">Database di manutenzione</span> | `postgres` | <span class="ci-ui" data-key="MaintenanceDatabaseHint">Usato per le verifiche a livello di server e per CREATE DATABASE (di solito postgres).</span> |

<span class="ci-ui" data-key="TestConnection">Verifica connessione</span> esegue undici verifiche e non modifica nulla sul server. <span class="ci-ui" data-key="AllowProvisioningProbe">Autorizza un test di provisioning</span>
crea inoltre un database temporaneo `ci_probe_…`, abilita pgvector, usa una tabella (come utente di runtime)
e infine rimuove il database. <span class="ci-ui" data-key="SaveChanges">Salva modifiche</span> (nella barra di salvataggio che compare dopo una modifica) esegue prima le verifiche e rifiuta di salvare un utente di provisioning privo di CREATEDB.
Tutte le verifiche e i messaggi con le relative soluzioni: [I controlli della connessione PostgreSQL non riescono](../troubleshooting/postgresql-connection). La pagina
stessa: [Connessioni ai database](../administration/database-connections).

Poi scegli PostgreSQL come opzione predefinita per i nuovi progetti nella sezione *Nuovi progetti* della stessa pagina, oppure per ciascun progetto nella procedura
guidata (<span class="ci-ui" data-key="KnowledgeDatabase">Database della conoscenza</span>).

## Il budget delle connessioni {#the-connection-budget}

Ogni processo ContextIndex (l'host web, ogni comando CLI e ogni server MCP locale) ha i propri pool di connessioni:

| Pool | Dimensione predefinita |
|---|---|
| Database di gestione | **Maximum Pool Size pari a 100**, il valore predefinito di Npgsql, a meno che la stringa di connessione non ne imposti uno |
| Database di progetto | `PostgresMaxOpenDatabases` (14) × (`PostgresMaxPoolSizePerDatabase` (5) + 1 per il proprietario dello schema se è presente un utente di runtime) = **84** per processo (70 senza un utente di runtime) |

PostgreSQL accetta 100 connessioni per impostazione predefinita (`max_connections`), di cui 3 riservate ai superutenti. Più processi possono superare
questo limite; a quel punto le nuove connessioni falliscono con `sorry, too many clients already`. Connessioni ai database mostra il caso peggiore per la tua configurazione nella
sezione *Connessioni* (<span class="ci-ui" data-key="DbConnBudgetExceeded">Il server può esaurire le connessioni</span>), indicando cosa modificare:

- imposta `Maximum Pool Size=20` (o un valore simile) nella stringa di connessione del database di gestione;
- riduci `ContextIndex:Storage:PostgresMaxPoolSizePerDatabase` o `ContextIndex:Storage:PostgresMaxOpenDatabases`;
- aumenta `max_connections` sul server (l'overlay Docker Compose lo imposta a 200) oppure metti davanti un pooler di connessioni come PgBouncer;
- esegui meno processi ContextIndex connessi al server contemporaneamente.

## Aggiornamenti e backup {#upgrades-and-backups}

- ContextIndex **non esegue il backup dei database PostgreSQL**. Esegui il backup con `pg_dump` (o con i backup della tua piattaforma o il ripristino a un momento
  specifico): sia del database di gestione sia di ogni database di progetto (`ci_…`).
- Per impostazione predefinita, l'host web **rifiuta** di aggiornare lo schema di un database PostgreSQL. Esegui un backup, poi esegui
  `contextindex migrate --confirm-backup` con la nuova versione. Vedi [Aggiornamento](./upgrading#postgresql-direct-installation-or-server).
- Anche la **versione 2 dello schema della conoscenza** (ricerca per parole chiave che trova e ordina i risultati esattamente come SQLite) richiede questo aggiornamento con conferma:
  `contextindex migrate --confirm-backup`. L'operazione aggiunge solo due colonne; i valori per i chunk esistenti vengono inseriti in background e
  la ricerca continua a funzionare per tutta la durata dell'operazione. Vedi [Ricerca per parole chiave su PostgreSQL](../administration/database#keyword-search-on-postgresql).
- Il portachiavi nella directory dei dati serve a decrittografare le password salvate: eseguine il backup insieme ai dump. Vedi
  [Backup e ripristino](./backup-and-restore#postgresql).

## Pagine correlate {#related-pages}

- [pgvector non è disponibile](../troubleshooting/pgvector-not-available)
- [I controlli della connessione PostgreSQL non riescono](../troubleshooting/postgresql-connection)
- [Docker e Docker Compose](./docker)
- [Connessioni ai database](../administration/database-connections) e [Database](../administration/database)

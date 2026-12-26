---
title: "Riferimento CLI"
description: "Il comando contextindex: dove trovarlo, come individua la directory dei dati e il database, le opzioni, l'output e i codici di uscita."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

`contextindex` è lo strumento da riga di comando di ContextIndex. Tutto ciò che un amministratore o un utente può fare nell'interfaccia web si può fare anche
con esso: progetti e relative cartelle, esecuzioni di indicizzazione, ricerca e viste della conoscenza, utenti, permessi e chiavi API, modelli di embedding e
modelli di chat con il relativo hardware, monitoraggio, log, registro di audit, impostazioni, notifiche, aggiornamenti e plugin. Esegue inoltre il server MCP
locale per gli agenti di programmazione, crea il primo amministratore, recupera gli account, esegue la migrazione dei database e crea backup verificati.

Funziona in due modalità:

- **Modalità locale** (predefinita): all'interno del proprio processo, **direttamente sulla directory dei dati e sul database**. Non richiede né un server, né una chiave API, né
  l'accesso: chiunque possa eseguirla con accesso alla directory dei dati agisce come amministratore locale. Un'app web in esecuzione contemporaneamente
  sulla stessa directory dei dati vede le modifiche (vedi [Esecuzione insieme all'app web](#running-next-to-the-web-app)).
- **Modalità remota**: con `--server <url>` (o `CONTEXTINDEX_SERVER`) il comando chiama l'API HTTP di un server in esecuzione con una chiave API
  ([Modalità remota](./remote-mode.md)). I comandi che modificano ciò che un server in esecuzione mantiene in memoria (dispositivi, modelli caricati, esecuzioni di indicizzazione,
  log, criterio di accesso, canali di notifica, monitoraggio) funzionano solo in questo modo.

Ogni comando è elencato con le sue opzioni, la modalità, l'endpoint e le voci di audit nel [riferimento dei comandi](./reference.mdx), generato dallo
strumento stesso.

## Comandi {#commands}

I comandi hanno la forma `contextindex <noun> <verb> [arguments] [options]`. I gruppi (tutti i comandi: [riferimento dei comandi](./reference.mdx)):

| Gruppo | Cosa copre | Modalità | Pagina |
|---|---|---|---|
| `mcp` | Il server MCP locale di sola lettura su stdin/stdout per gli agenti di programmazione | locale | [contextindex mcp](./mcp.md) |
| `index`, `indexing status`, `runs …` | Indicizza i progetti (in questo processo, oppure accoda esecuzioni sul server); stato delle esecuzioni con avanzamento in tempo reale, log, diagnostica, annullamento, nuovo tentativo | entrambe / remota | [contextindex index](./index-command.md) |
| `search`, `documents …`, `entities …`, `tables show`, `graph …`, `reports …` | Ricerca e viste della conoscenza | entrambe / remota | [contextindex search](./search.md) |
| `projects …` | Crea, mostra, aggiorna, abilita, disabilita e rimuove i progetti; cartelle, regole dei file, collegamenti, Git, struttura, modello di embedding, database | entrambe / remota | [contextindex projects](./projects.md) |
| `api-keys …` | Crea (utente, ambiti, scadenza), elenca e revoca le chiavi API | entrambe | [Modalità remota](./remote-mode.md#api-keys) |
| `users …`, `permissions …`, `sign-in …`, `oauth-clients …` | Utenti, permessi sui progetti, criterio di accesso, client OAuth; `setup-admin`, `reset-password`, `unlock`, `reset-sign-in-methods` | entrambe / remota | [Utenti](./users.md) |
| `account …`, `alerts …` | Le tue notifiche, la lingua e l'utilizzo; la campanella delle notifiche | remota | [riferimento dei comandi](./reference.mdx#account) |
| `models …`, `embedding …` | Modelli di embedding (catalogo e Hugging Face), profili, hardware (dispositivi, assegnazione, scaricamento per inattività, caricamento e scaricamento), DirectML | entrambe / remota | [contextindex models](./models.md) |
| `chat …` | Conversazioni e modelli di chat (download, caricamento, espulsione, dispositivi, impostazioni, segreti) | remota | [riferimento dei comandi](./reference.mdx#chat) |
| `monitoring …`, `logs …`, `observability …`, `audit …` | Monitoraggio, archivio dei log, esportazione della telemetria, registro di audit | remota (audit: entrambe) | [riferimento dei comandi](./reference.mdx#monitoring) |
| `settings …`, `notifications …`, `updates …`, `usage-statistics …`, `database …`, `connectors …`, `storage …`, `source-policy …`, `support` | Amministrazione | entrambe / remota | [riferimento dei comandi](./reference.mdx#settings) |
| `plugins …` | Pacchetti dei plugin, approvazioni, licenze, chiavi degli editori | entrambe / remota | [contextindex plugins](./plugins.md) |
| `token-analytics …`, `diagnostics`, `extensions …`, `top-bar …`, `ui-contributions …`, `cloud …` | Analisi dei token, diagnostica, punti di estensione e accelerazione, la barra superiore, pagine e azioni dei plugin, ContextIndex Cloud | vedi il riferimento | [riferimento dei comandi](./reference.mdx#token-analytics) |
| `setup-token`, `migrate`, `backup`, `info`, `version`, `service …` | Configurazione iniziale, migrazioni dello schema, backup, dettagli dell'installazione, il servizio | locale | [contextindex migrate](./migrate.md), [backup](./backup.md), [info](./info.md), [service](./service.md) |
| `help`, `--help`, `-h` | Stampa il testo di utilizzo | – | [più avanti](#usage-text) |

## Dove trovarla {#where-to-get-it}

| Installazione | La CLI | Come eseguirla |
|---|---|---|
| Archivio di rilascio (Windows, Linux, macOS) | La cartella `cli/` dell'archivio, accanto a `web/`. Autonoma: non richiede l'installazione di .NET. | `cli/contextindex` (Windows: `cli\contextindex.exe`) |
| Strumento .NET (`win-x64`, `win-arm64`, `linux-x64`, `linux-arm64`, `osx-arm64`) | I pacchetti `ContextIndex.Cli*.nupkg` della release, installati con `dotnet tool install` ([più avanti](#net-tool)). Dipende dal framework: richiede l'SDK di .NET 11. | `contextindex` (nel `PATH` dopo un'installazione globale) |
| Immagine Docker | Inclusa in `/app/cli`, con un wrapper `contextindex` nel `PATH` del container | `docker compose exec contextindex contextindex <command>` |
| Dal sorgente | Il progetto `src/ContextIndex.Cli` (nome dell'assembly `contextindex`) | `dotnet run --project src/ContextIndex.Cli -- <command>` |
| Compilazione personalizzata | `dotnet publish src/ContextIndex.Cli -c Release -o <dir>` (dipende dal framework: richiede il runtime di ASP.NET Core 11) | `<dir>/contextindex` |

### Come strumento .NET {#net-tool}

Dove è installato l'SDK di .NET 11 (sui computer di sviluppo), puoi installare la CLI come strumento .NET, con il comando `contextindex`. È lo
stesso programma presente in `cli/` negli archivi, ma dipende dal framework: viene eseguito sui runtime di .NET 11 e ASP.NET Core 11 dell'SDK, e
`dotnet tool update` lo sostituisce.

Ogni release include sei pacchetti: `ContextIndex.Cli.<version>.nupkg` (il pacchetto da indicare durante l'installazione) e un pacchetto per
piattaforma, `ContextIndex.Cli.<rid>.<version>.nupkg` per `win-x64`, `win-arm64`, `linux-x64`, `linux-arm64` e `osx-arm64`, contenente solo le
librerie native di quella piattaforma (ONNX Runtime, SQLite). `dotnet tool install` sceglie quello corretto, quindi scaricali tutti e sei (o almeno il
primo e quello della tua piattaforma) in un'unica cartella e verificali (`sha256sum -c SHA256SUMS.txt --ignore-missing` e la firma di `SHA256SUMS.txt`,
[Verificare un download](../installation/verify-download.md#net-tool)).

| Operazione | Comando |
|---|---|
| Installazione | `dotnet tool install -g ContextIndex.Cli --version 0.9.0-beta.1 --source <folder>` (le versioni preliminari richiedono il valore esatto di `--version`) |
| Aggiornamento | `dotnet tool update -g ContextIndex.Cli --version 0.9.0-beta.2 --source <folder of the new release>` |
| Verifica | `contextindex --version` |
| Disinstallazione | `dotnet tool uninstall -g ContextIndex.Cli` |

Usa **`--source <folder>`**: installa solo dai pacchetti scaricati, funziona offline e non può selezionare un pacchetto con lo stesso
nome da un altro feed. Anche `--add-source <folder>` funziona, ma interroga anche i feed configurati, come nuget.org; i pacchetti
non sono pubblicati lì. `--tool-path <dir>` al posto di `-g` installa in una cartella a tua scelta.

Lo strumento usa la stessa directory dei dati dell'host web e della CLI degli archivi (`--data`, `ContextIndex__DataDirectory` o il valore
predefinito della piattaforma). Mantieni lo strumento e l'host web alla **stessa versione**: i comandi ordinari e il server MCP su stdio non aggiornano mai lo
schema di un database esistente e rifiutano uno schema più recente ([Regole dello schema](#schema-rules), [Aggiornamento](../installation/upgrading.md)). Per le altre
piattaforme (ad esempio `osx-x64` o Alpine/musl) non è disponibile un pacchetto dello strumento; usa gli archivi o compila dal sorgente.

:::tip[Aggiungila al PATH]

Gli agenti di programmazione avviano autonomamente `contextindex mcp`. Fornisci loro il percorso completo dell'eseguibile oppure aggiungi la cartella `cli`
dell'installazione al `PATH`, in modo che il semplice comando `contextindex` funzioni in qualsiasi shell. [Installare la CLI](./install.md)
mostra come farlo su Windows, Linux, macOS e in Docker, e cosa fare quando il comando *non viene riconosciuto*.

:::

Nell'immagine Docker, il wrapper esegue `dotnet /app/cli/contextindex.dll` con l'ambiente del container. La directory dei dati
è `/data` (`ContextIndex__DataDirectory=/data`), quindi un comando nel container opera sugli stessi dati dell'app web:

```bash
docker compose exec contextindex contextindex info
docker compose exec contextindex contextindex models download
```

## Utilizzo {#usage}

```text
contextindex <command> [arguments] [options]
```

### Argomenti e opzioni {#arguments-and-options}

- Un comando è composto da una a tre parole (`index`, `projects add`, `embedding hardware pin`); vince il comando più lungo che corrisponde alle prime parole.
  Ogni parola successiva che non inizia con `--` è un argomento posizionale (ad esempio gli ID dei progetti di `index` o le
  parole di una query di `search`).
- `--name value` e `--name=value` impostano un'opzione. Ogni comando sa quali delle sue opzioni sono **flag** (senza valore), quindi un flag non
  consuma mai la parola successiva. `--flag=value` è un errore (<span class="ci-msg">error: The option '--json' takes no value.</span>).
- Un'opzione specificata due volte mantiene il suo **ultimo** valore, tranne le opzioni contrassegnate come *ripetibili* nel riferimento (ad esempio `--folder`).
- **Le opzioni sconosciute sono errori.** Ogni comando accetta solo le proprie opzioni oltre a quelle globali. Qualsiasi altra opzione, così come un'opzione
  priva del relativo valore, interrompe il comando prima che esegua qualsiasi operazione, con la guida del comando e il codice di uscita `2`:
  <span class="ci-msg">error: Unknown option '--projct' for 'search'. Its options: --project, --mode, --limit, ….</span>,
  <span class="ci-msg">error: Unknown option '--full': 'mcp' has no options.</span> oppure
  <span class="ci-msg">error: The option '--project' needs a value.</span>
- `contextindex <command> --help` stampa l'utilizzo del comando, la modalità, l'endpoint, le voci di audit e le opzioni (codice di uscita `0`);
  `contextindex <noun>` da solo esegue `<noun> list` dove esiste (`projects`, `models`, `plugins`), altrimenti elenca i comandi del sostantivo.
- Le opzioni possono trovarsi ovunque dopo il comando; `--data`, `--server` e `--api-key-file` anche prima.
- I comandi distruttivi chiedono conferma prima di agire, come le finestre di conferma dell'interfaccia web. Senza un terminale (script, input
  reindirizzato) richiedono `--yes`; le conferme digitate dell'interfaccia (un ID di progetto, `DELETE`, `CHANGE ALL`, un ID di plugin) si digitano alla richiesta
  oppure si forniscono con `--yes`.

:::warning[Racchiudi percorsi e query tra virgolette]

Racchiudi tra virgolette i valori che contengono spazi, punti e virgola o caratteri della shell, ad esempio `--folder "docs=C:\My docs;kind=documentation"`. In
PowerShell e bash, un `;` non racchiuso tra virgolette termina il comando.

:::

### Opzioni globali {#global-option}

| Opzione | Effetto |
|---|---|
| `--data <dir>` | Modalità locale: la directory dei dati per questa invocazione. Ha la precedenza su `ContextIndex__DataDirectory` e `CONTEXTINDEX_DATA`. |
| `--server <url>` | Modalità remota: l'indirizzo del server (valore predefinito `CONTEXTINDEX_SERVER`). Non insieme a `--data`. |
| `--api-key-file <file>` | Modalità remota: un file con la chiave API (valore predefinito `CONTEXTINDEX_API_KEY`). La chiave non è mai un'opzione sulla riga di comando. |
| `--json` | Stampa il risultato come JSON (in modalità remota il JSON dell'API). Ogni comando di lettura la prevede. |
| `--yes` | Conferma un'azione distruttiva senza chiedere (script). |
| `--help` | Mostra la guida del comando. |

### Testo di utilizzo {#usage-text}

`contextindex help`, `contextindex --help` e `contextindex -h` stampano il testo di utilizzo e terminano con il codice di uscita `0`; anche `contextindex`
senza un comando lo stampa, ma termina con il codice di uscita `1`. Elenca ogni comando con la sua modalità (`L` locale, `R` remota, `LR` entrambe)
e il riepilogo, generati dalle stesse definizioni del [riferimento dei comandi](./reference.mdx). Un comando sconosciuto stampa
<span class="ci-msg">error: Unknown command '&lt;command&gt;'.</span> seguito dal testo di utilizzo, con codice di uscita `2`.

```text
ContextIndex command-line tool

Usage: contextindex <command> [arguments] [options]

Commands (contextindex <command> --help shows the options of a command; L = local, R = remote mode):

  mcp                                          L   Run the local read-only MCP server on stdio (for coding agents).

  index [project ...]                          LR  Index projects: in this process (local), or queue runs on the server (remote; --wait follows them).

  search <query>                               LR  Search the index (hybrid, keyword or semantic).
  …
```

## Configurazione {#configuration}

La CLI legge la propria configurazione solo dalle **variabili d'ambiente** e da `--data`. **Non** legge `appsettings.json` (né
il proprio né quello dell'app web) e non accetta sostituzioni tramite `--Section:Key=value`. Le impostazioni che un amministratore ha inserito nel file
`appsettings.json` dell'app web devono essere riportate come variabili d'ambiente per la CLI; altrimenti la CLI usa i propri valori predefiniti.

Le variabili d'ambiente usano il consueto formato .NET: `ContextIndex__Database__Provider` corrisponde alla chiave `ContextIndex:Database:Provider`. Puoi impostare ogni
chiave del [riferimento della configurazione](../administration/configuration-reference.mdx) in questo modo. Quelle più rilevanti per
la CLI sono:

| Variabile | Utilizzo |
|---|---|
| `ContextIndex__DataDirectory` | La directory dei dati (`--data` ha la precedenza). Le espressioni `%VARIABLES%` al suo interno vengono espanse. |
| `CONTEXTINDEX_DATA` | La directory dei dati quando non sono impostati né `--data` né `ContextIndex__DataDirectory`. |
| `ContextIndex__Database__Provider` | `Sqlite` o `PostgreSql`. Se la imposti (o imposti una stringa di connessione), il database viene considerato «impostato tramite configurazione». |
| `ContextIndex__Database__ConnectionString` | Il database di gestione. Obbligatoria per `PostgreSql`; in sua assenza la CLI si interrompe con <span class="ci-msg">A connection string is required for PostgreSQL (ContextIndex__Database__ConnectionString).</span> |
| `ContextIndex__Database__Migrations__BackupDirectory` | Dove vengono salvati i backup di `backup` e quelli precedenti all'aggiornamento creati da `migrate` (valore predefinito `<data>/backups`). |
| `ContextIndex__Database__Migrations__LockTimeoutSeconds` | Quanto tempo `migrate` attende un altro processo che modifica lo schema (valore predefinito `120`). |
| `ContextIndex__DataProtection__CertificatePath`, `ContextIndex__DataProtection__CertificatePassword` | Il certificato PFX che crittografa il portachiavi a riposo. Deve essere lo stesso dell'app web. |
| `ContextIndex__Plugins__Enabled` | Caricamento dei plugin, attivo per impostazione predefinita; `plugins install` viene rifiutato finché vale `false`. |
| `ContextIndex__AllowedSourceRoots__0`, `__1`, … | Le directory radice consentite per i sorgenti, rispetto alle quali `projects add` verifica le cartelle. |
| `ContextIndex__Models__DownloadBaseUrl` | Un mirror per `models download`. |
| `CONTEXTINDEX_ADMIN_PASSWORD` | La password per `setup-admin` e `reset-password`, senza richiesta interattiva. |
| `CONTEXTINDEX_USER_PASSWORD` | La password di `users create`, senza richiesta interattiva. |
| `CONTEXTINDEX_SECRET` | Il valore di `sign-in secret-set`, `chat secrets set` e `notifications set --smtp-password`, senza richiesta interattiva. |
| `CONTEXTINDEX_DB_CONNECTION_STRING` | La stringa di connessione di `database test` e `database select` con `--connection-string`. |
| `CONTEXTINDEX_DB_PASSWORD`, `CONTEXTINDEX_DB_RUNTIME_PASSWORD` | Le password di `connectors save`, affinché non stiano nel file del connettore. |
| `CONTEXTINDEX_SERVER`, `CONTEXTINDEX_API_KEY` | Modalità remota: il server e la chiave API ([Modalità remota](./remote-mode.md)). |
| `Logging__LogLevel__ContextIndex` | Un output di log più dettagliato, ad esempio `Information` o `Debug` (per impostazione predefinita: solo avvisi ed errori). |

### La directory dei dati {#the-data-directory}

Viene scelta in quest'ordine:

1. `--data <dir>`;
2. `ContextIndex__DataDirectory`;
3. `CONTEXTINDEX_DATA`;
4. il percorso predefinito della piattaforma: Windows `%LOCALAPPDATA%\ContextIndex`, macOS `~/Library/Application Support/ContextIndex`, Linux
   `$XDG_DATA_HOME/contextindex`, altrimenti `~/.local/share/contextindex`.

Il percorso predefinito dipende dall'**utente** che esegue il comando. Quando l'app web viene eseguita come servizio con un altro account, o con una directory
dei dati specificata nella configurazione, indica alla CLI la stessa directory tramite `--data` o `ContextIndex__DataDirectory`. Consulta
[La directory dei dati](../administration/data-directory.md) per sapere cosa contiene la cartella.

Ogni comando locale scrive sullo standard error la directory che usa (`Local mode, data directory: …`). La CLI cerca inoltre un servizio
ContextIndex su questo computer (servizio Windows, unità systemd o daemon launchd). Quando il servizio usa un'altra directory:

- un comando che modifica i dati, senza `--data`, `ContextIndex__DataDirectory` o `CONTEXTINDEX_DATA`, **non viene eseguito** (codice di
  uscita `2`);
- un comando che legge soltanto, e ogni comando con una directory scelta da te, viene eseguito con una `warning:` che avvisa che il servizio
  non vede quella directory.

Il percorso predefinito non passa alla directory del servizio, perché il key ring e i permessi dei file appartengono all'account del
servizio. Per raggiungere l'installazione in esecuzione, usa la [modalità remota](./remote-mode.md).

### Il database {#the-database}

La CLI usa lo stesso database dell'app web, scelto in quest'ordine:

1. **Configurazione**: sono impostati `ContextIndex__Database__Provider` e/o `ContextIndex__Database__ConnectionString`;
2. **`database.json`** nella directory dei dati: la scelta salvata durante la configurazione iniziale o in *Amministrazione → Database*. La
   stringa di connessione è crittografata con il portachiavi in `<data>/keys`;
3. **Predefinito**: SQLite in `<data>/contextindex.db`.

`contextindex info` mostra quale dei tre casi si applica (`databaseSource`: `configuration`, `database.json` o `default`).

:::warning[Stesso account, stesse chiavi]

La CLI decrittografa `database.json` con il portachiavi dell'installazione. Su Windows le chiavi sono protette con DPAPI per l'**account
utente** che le ha create (a meno che non sia configurato un certificato): esegui la CLI con l'account del servizio dell'app web, altrimenti
non è possibile leggere il portachiavi. Su Linux e macOS, configura lo stesso `ContextIndex__DataProtection__CertificatePath` dell'app
web.

:::

### Regole per lo schema {#schema-rules}

La maggior parte dei comandi può **creare** un nuovo database vuoto, ma non **aggiorna** mai un database esistente. Se il database è stato scritto da una
versione precedente, i comandi si interrompono con <span class="ci-msg">The database schema is older than this ContextIndex version (&lt;version&gt;; pending
migrations: &lt;list&gt;). Ordinary commands never upgrade an existing database: run 'contextindex migrate' (or start the web host)
first.</span> Un database di una versione **più recente** viene rifiutato da ogni comando. Solo `migrate` (e l'app web) esegue l'aggiornamento;
`migrate status` e `backup` funzionano con database di versioni precedenti, più recenti e non ancora inizializzati. `mcp` non crea né modifica mai un database. Dettagli
su [contextindex migrate](./migrate.md).

## Output {#output}

- I risultati vengono inviati allo **standard output**: testo semplice (tabelle e righe `name: value`), oppure JSON con `--json` (ogni comando di lettura; in modalità
  remota il JSON dell'API). `info` stampa sempre JSON.
- Gli **avvisi** (righe che iniziano con `warning: `), gli **errori** (`error: `), le note (`note: `), l'avanzamento, le richieste di input e tutti i messaggi di log vengono inviati allo
  **standard error**. Reindirizzando lo standard output acquisisci quindi solo i risultati; `api-keys create` vi stampa solo il segreto.
- Livello di log: avvisi ed errori per impostazione predefinita. Per maggiori dettagli: `Logging__LogLevel__ContextIndex=Information`.
- I testi sono in inglese; la CLI non usa le lingue dell'interfaccia.

## Codici di uscita {#exit-codes}

| Codice | Significato |
|---|---|
| `0` | Operazione riuscita. Anche: `help`, `--help`, `-h`; una ricerca senza risultati; `index` quando ogni progetto termina con lo stato *Riuscito* o *Completato con errori*. |
| `1` | Nessun comando specificato (viene stampato il testo di utilizzo). `index`: almeno un progetto non è riuscito, è stato annullato o era in fase di indicizzazione da parte di un altro processo. `runs show --watch`: l'esecuzione non è riuscita. `models verify`: un file è mancante o ha un checksum errato. `models delete`: il modello non è installato. `migrate`: non è stato possibile verificare o aggiornare il database di un progetto. A una richiesta di conferma è stato risposto no. |
| `2` | Non è stato possibile eseguire il comando; una riga `error: …` ne spiega il motivo (comando sconosciuto, opzione sconosciuta o priva del relativo valore, argomento mancante, errore di validazione, elemento non trovato, conflitto, migrazione rifiutata, backup non riuscito, altro errore del database, `--yes` mancante senza un terminale, …). `migrate status`: il database proviene da una versione più recente. |
| `3` | Un **server non è raggiungibile** o non ha risposto in tempo: il server del database PostgreSQL, l'host di download del modello oppure, in modalità remota, il server ContextIndex (anche le sue risposte `5xx` e `429`). Una riga `error:` indica cosa non è stato possibile raggiungere e cosa controllare, ad esempio <span class="ci-msg">error: Cannot reach the database server: …. Check that the server is running and reachable and the connection settings (ContextIndex__Database__ConnectionString, or database.json in the data directory), then try again.</span> Riprovare più tardi può essere utile. |
| `4` | Modalità remota: il server ha rifiutato la chiave API (`401`: chiave sconosciuta, scaduta o revocata, proprietario disabilitato) o il suo permesso (`403`: ad esempio una chiave senza l'ambito `write` o `admin`). |
| `service status` | `3`: installato ma non in esecuzione; `4`: non installato (vedi [contextindex service](./service.md#exit-codes)). |

Gli script possono interpretare `0` come esito positivo, riprovare con `3`, controllare la chiave con `4` e leggere l'output per qualsiasi altro codice.

## Esecuzione insieme all'app web {#running-next-to-the-web-app}

- L'**indicizzazione** acquisisce lo stesso blocco per progetto dell'app web (un file in `<data>/locks`), quindi un progetto non viene mai indicizzato da due
  processi contemporaneamente. `contextindex index` salta un progetto che l'app web sta indicizzando e lo segnala; `contextindex index --server …`
  accoda invece l'esecuzione sul server.
- Le modifiche a **progetti e impostazioni** apportate in modalità locale vengono **segnalate** a un'app web sulla stessa directory dei dati: la CLI scrive un piccolo file
  in `<data>/signals`, l'app web lo legge entro due secondi e reagisce come se la modifica fosse stata apportata nella sua interfaccia (aggiorna i
  watcher delle cartelle, accoda un'esecuzione per modifica della configurazione, annulla le esecuzioni di un progetto rimosso, ricarica le impostazioni di sistema). Utenti,
  permessi e chiavi API vengono letti dal database a ogni richiesta (i permessi restano in cache per circa 20 secondi).
- Le modifiche a **modelli e plugin** apportate dalla CLI vengono rilevate dall'app web in esecuzione: un modello scaricato viene usato alla successiva esecuzione di indicizzazione, un
  pacchetto plugin installato compare in *Amministrazione → Plugin* senza riavvio.
- Ciò che un server in esecuzione mantiene **in memoria** (dispositivi dei modelli caricati, runtime della chat, indicizzazione in corso, archivio dei log, criterio
  di accesso, canali di notifica, monitoraggio) non può essere modificato da un altro processo: quei comandi sono solo remoti e lo segnalano
  senza `--server`.
- Le **modifiche allo schema** vengono serializzate tramite un blocco (SQLite: `<database file>.schema.lock`; PostgreSQL: un blocco consultivo).
- Con **PostgreSQL**, ogni processo CLI ha i propri pool di connessioni. Lascia un margine sufficiente in `max_connections` sul server.
- Ogni modifica in modalità locale viene scritta nel registro di audit con l'attore `cli:<operating-system user>` sul canale `cli`; in modalità
  remota l'attore è il proprietario della chiave API, sul canale `api`.

## Pagine correlate {#related-pages}

- [Esegui ContextIndex da Visual Studio](developer-guide/visual-studio#contextindexcli-and-the-mcp-stdio-server): esecuzione della CLI
  dalla soluzione.
- [Collega un agente di programmazione](../mcp/connect-a-client.md): configurazioni dei client per `contextindex mcp`.
- [Riferimento della configurazione](../administration/configuration-reference.mdx).
- [Aggiornamento](../installation/upgrading.md) e [Backup e ripristino](../installation/backup-and-restore.md).

---
title: "Riferimento CLI"
description: "Il comando contextindex: dove trovarlo, come individua la directory dei dati e il database, le opzioni, l'output e i codici di uscita."
---

`contextindex` è lo strumento da riga di comando di ContextIndex. Esegue il server MCP locale per gli agenti di programmazione, indicizza i progetti ed esegue ricerche al loro interno,
crea il primo amministratore, recupera gli account, gestisce i modelli di embedding e i plugin, esegue la migrazione dei database e
crea backup verificati.

La CLI opera **all'interno del proprio processo, direttamente sulla directory dei dati e sul database**. Non comunica via HTTP con un'app web in esecuzione e
non richiede né una chiave API né l'accesso: chiunque possa eseguirla con accesso alla directory dei dati agisce come amministratore locale. Un'app web in esecuzione
contemporaneamente sulla stessa directory dei dati vede le modifiche (progetti, modelli, plugin), e i due processi non indicizzano mai lo stesso progetto
contemporaneamente (vedi [Esecuzione insieme all'app web](#running-next-to-the-web-app)).

## Comandi {#commands}

| Comando | Funzione | Pagina |
|---|---|---|
| `mcp` | Il server MCP locale di sola lettura su stdin/stdout per gli agenti di programmazione | [contextindex mcp](./mcp.md) |
| `index [project ...] [--full]` | Indicizza i progetti in questo processo | [contextindex index](./index-command.md) |
| `search <query> [--project id] [--mode …] [--limit n]` | Esegue una ricerca nell'indice | [contextindex search](./search.md) |
| `projects list`, `projects add`, `projects remove` | Elenca, crea e rimuove i progetti | [contextindex projects](./projects.md) |
| `setup-admin`, `reset-password`, `unlock` | Crea il primo amministratore, reimposta una password, rimuove un blocco di accesso | [Utenti](./users.md) |
| `models list`, `download`, `verify`, `delete` | Gestisce i modelli di embedding locali | [contextindex models](./models.md) |
| `plugins list`, `install`, `uninstall` | Gestisce i pacchetti dei plugin | [contextindex plugins](./plugins.md) |
| `migrate [status]` | Mostra o applica le migrazioni dello schema | [contextindex migrate](./migrate.md) |
| `backup`, `backup verify` | Crea e controlla backup verificati | [contextindex backup](./backup.md) |
| `info`, `version`, `--version` | Dettagli dell'installazione e versione | [info e version](./info.md) |
| `service install`, `uninstall`, `status` | Esegue l'host web come servizio Windows o servizio systemd | [contextindex service](./service.md) |
| `help`, `--help`, `-h` | Stampa il testo di utilizzo | [più avanti](#usage-text) |

## Dove trovarla {#where-to-get-it}

| Installazione | La CLI | Come eseguirla |
|---|---|---|
| Archivio della release (Windows, Linux, macOS) | La cartella `cli/` dell'archivio, accanto a `web/`. Autonoma: non richiede l'installazione di .NET. | `cli/contextindex` (Windows: `cli\contextindex.exe`) |
| Strumento .NET (`win-x64`, `linux-x64`, `linux-arm64`, `osx-arm64`) | I pacchetti `ContextIndex.Cli*.nupkg` della release, installati con `dotnet tool install` ([più avanti](#net-tool)). Dipende dal framework: richiede l'SDK di .NET 11. | `contextindex` (nel `PATH` dopo un'installazione globale) |
| Immagine Docker | Inclusa in `/app/cli`, con un wrapper `contextindex` nel `PATH` del container | `docker compose exec contextindex contextindex <command>` |
| Dal sorgente | Il progetto `src/ContextIndex.Cli` (nome dell'assembly `contextindex`) | `dotnet run --project src/ContextIndex.Cli -- <command>` |
| Compilazione personalizzata | `dotnet publish src/ContextIndex.Cli -c Release -o <dir>` (dipende dal framework: richiede il runtime di ASP.NET Core 11) | `<dir>/contextindex` |

### Come strumento .NET {#net-tool}

Dove è installato l'SDK di .NET 11 (sui computer di sviluppo), puoi installare la CLI come strumento .NET, con il comando `contextindex`. È lo
stesso programma presente in `cli/` negli archivi, ma dipende dal framework: viene eseguito sui runtime di .NET 11 e ASP.NET Core 11 dell'SDK, e
`dotnet tool update` lo sostituisce.

Ogni release include cinque pacchetti: `ContextIndex.Cli.<version>.nupkg` (il pacchetto da indicare durante l'installazione) e un pacchetto per
piattaforma, `ContextIndex.Cli.<rid>.<version>.nupkg` per `win-x64`, `linux-x64`, `linux-arm64` e `osx-arm64`, contenente solo le
librerie native di quella piattaforma (ONNX Runtime, SQLite). `dotnet tool install` sceglie quello corretto, quindi scaricali tutti e cinque (o almeno il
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
piattaforme (ad esempio `win-arm64` o Alpine/musl) non è disponibile un pacchetto dello strumento; usa gli archivi o compila dal sorgente.

:::tip[Aggiungila al PATH]

Gli agenti di programmazione avviano autonomamente `contextindex mcp`. Fornisci loro il percorso completo dell'eseguibile oppure aggiungi la cartella `cli`
dell'installazione al `PATH`, in modo che il semplice comando `contextindex` funzioni in qualsiasi shell.

:::

Nell'immagine Docker, il wrapper esegue `dotnet /app/cli/contextindex.dll` con l'ambiente del container. La directory dei dati
è `/data` (`ContextIndex__DataDirectory=/data`), quindi un comando nel container opera sugli stessi dati dell'app web:

```bash
docker compose exec contextindex contextindex info
docker compose exec contextindex contextindex models download
```

## Utilizzo {#usage}

```text
contextindex <command> [arguments] [--data <data-directory>]
```

### Argomenti e opzioni {#arguments-and-options}

Il parser è volutamente essenziale e non ha dipendenze:

- La **prima** parola che non inizia con `--` è il comando; ogni parola successiva che soddisfa questa condizione è un argomento posizionale (ad esempio gli
  ID dei progetti di `index` o le parole di una query di `search`).
- `--name value` e `--name=value` impostano un'opzione. Un'opzione è un **flag** (senza valore) solo se è una tra `--full`, `--help`,
  `--accept-license`, `--version`, `--status`, `--confirm-backup`, `--skip-backup`, `--management-only`, `--allow-unverified`,
  `--json` e `--no-start`. Ogni altra opzione usa la parola successiva come valore, a meno che quella parola non inizi con `--`.
- Un'opzione specificata due volte mantiene il suo **ultimo** valore. L'eccezione è `--folder` di `projects add`, che può essere ripetuta.
- **Le opzioni sconosciute sono errori.** Ogni comando accetta solo le proprie opzioni (oltre a `--data` e `--help`). Qualsiasi altra opzione, così come
  un'opzione priva del relativo valore (`--project` alla fine, `--data` senza una directory), interrompe il comando prima che esegua qualsiasi operazione, con
  il testo di utilizzo e il codice di uscita `2`:
  <span class="ci-msg">errore: Opzione sconosciuta '--projct' per 'search'. Opzioni disponibili: --project, --mode, --limit.</span>,
  <span class="ci-msg">errore: Opzione sconosciuta '--full': 'mcp' non ha opzioni.</span> oppure
  <span class="ci-msg">errore: L'opzione '--project' richiede un valore.</span> Le versioni precedenti ignoravano le opzioni sconosciute, quindi
  `contextindex index --project shop` indicizzava tutti i progetti.
- Anche `--help` (o `-h`) dopo un comando stampa il testo di utilizzo, con codice di uscita `0`.
- Le opzioni possono trovarsi ovunque, prima o dopo il comando e i suoi argomenti.

| Comando | Opzioni disponibili |
|---|---|
| `mcp`, `reset-password`, `unlock`, `version` | nessuna |
| `index` | `--full` |
| `search` | `--project`, `--mode`, `--limit` |
| `projects` | `--name`, `--schedule`, `--folder` |
| `setup-admin` | `--display-name`, `--email` |
| `models` | `--accept-license` |
| `plugins` | `--allow-unverified` |
| `migrate` | `--status`, `--confirm-backup`, `--skip-backup` |
| `backup` | `--output`, `--management-only` |
| `info` | `--json` |
| `service` | `--web`, `--name`, `--account`, `--user`, `--no-start` |

:::warning[Racchiudi percorsi e query tra virgolette]

Racchiudi tra virgolette i valori che contengono spazi, punti e virgola o caratteri della shell, ad esempio `--folder "docs=C:\My docs;kind=documentation"`. In
PowerShell e bash, un `;` non racchiuso tra virgolette termina il comando.

:::

### Opzione globale {#global-option}

| Opzione | Effetto |
|---|---|
| `--data <dir>` | La directory dei dati per questa invocazione. Ha la precedenza su `ContextIndex__DataDirectory` e `CONTEXTINDEX_DATA`. |

### Testo di utilizzo {#usage-text}

`contextindex help`, `contextindex --help` e `contextindex -h` stampano il testo di utilizzo seguente e terminano con il codice di uscita `0`.
Anche `contextindex` senza un comando lo stampa, ma termina con il codice di uscita `1`. Un comando sconosciuto stampa
<span class="ci-msg">errore: Comando sconosciuto '&lt;command&gt;'.</span> seguito dal testo di utilizzo, con codice di uscita `2`.

```text
ContextIndex command-line tool

Usage: contextindex <command> [arguments] [--data <data-directory>]

Commands:
  mcp                                   Run the local read-only MCP server on stdio (for coding agents).
  index [project ...] [--full]          Index projects in-process (all enabled projects by default).
  search <query> [--project id] [--mode hybrid|keyword|semantic] [--limit n]
  projects list
  projects add <id> [--name N] [--schedule Manual|Interval|Watch|Inherit]
               --folder name=path[;kind=documentation|code|mixed][;ref=branch][;remote=url][;scope=local|approved][;git=mode]
                                        Repeat --folder for more folders. After name=path the parts may come in any
                                        order: ref= indexes a branch, tag or commit; remote= (with ref=) a mirror of a
                                        remote repository (path empty: name=); git= sets the Git mode explicitly
                                        (Auto|WorkingTree|Ref|RemoteMirror|None).
  projects remove <id>                  Remove a project and its index data (source files are never touched).
  setup-admin [user] [--display-name N] [--email E]   Create the first administrator (password via prompt
                                        or CONTEXTINDEX_ADMIN_PASSWORD).
  reset-password <user>                 Reset a user's password (also unlocks the account).
  unlock <user>                         Clear a sign-in lockout.
  models list|download|verify|delete [model] [--accept-license]
                                        Manage local embedding models (default: multilingual-e5-small). Models with
                                        license terms (EmbeddingGemma: Gemma Terms of Use) need --accept-license.
  plugins list                          List plugin packages with status and publisher verification.
  plugins install <package.cipkg> [--allow-unverified]
                                        Install or update a plugin package (validated and signature-checked like an
                                        upload in the UI; a running server picks it up without a restart). It runs
                                        only after an administrator approved it (Administration > Plugins).
  plugins uninstall <plugin-id>         Revoke, deactivate and remove an installed plugin package.
  migrate [status] [--confirm-backup] [--skip-backup]
                                        Show or apply pending schema migrations of the management database and the
                                        project databases (SQLite: verified backup first; PostgreSQL: back up with
                                        pg_dump, then confirm with --confirm-backup). See docs/UPGRADING.md.
  backup [--output dir] [--management-only]
                                        Verified backup of the SQLite databases, the key ring and database.json.
  backup verify <dir>                   Check a backup against its manifest (hashes, SQLite integrity).
  info [--json]                         Show version, build, runtime, data directory, database and model status as
                                        JSON (the only format; --json may be given explicitly).
  service install|uninstall|status      Run the web host as a Windows service or systemd service ('contextindex service'
                                        shows the options). See docs/DEPLOYMENT.md, "Running as a service".
  version | --version                   Show the version (--version prints only the version number).

Configuration: --data or ContextIndex__DataDirectory; database: ContextIndex__Database__Provider (Sqlite|PostgreSql)
and ContextIndex__Database__ConnectionString.

Exit codes: 0 success; 1 see the command (e.g. a project failed to index); 2 the command could not run (an "error:" line
says why); 3 a server could not be reached or did not answer in time (database server, model download host).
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
| `ContextIndex__Database__ConnectionString` | Il database di gestione. Obbligatoria per `PostgreSql`; in sua assenza la CLI si interrompe con <span class="ci-msg">È richiesta una stringa di connessione per PostgreSQL (ContextIndex__Database__ConnectionString).</span> |
| `ContextIndex__Database__Migrations__BackupDirectory` | Dove vengono salvati i backup di `backup` e quelli precedenti all'aggiornamento creati da `migrate` (valore predefinito `<data>/backups`). |
| `ContextIndex__Database__Migrations__LockTimeoutSeconds` | Quanto tempo `migrate` attende un altro processo che modifica lo schema (valore predefinito `120`). |
| `ContextIndex__DataProtection__CertificatePath`, `ContextIndex__DataProtection__CertificatePassword` | Il certificato PFX che crittografa il portachiavi a riposo. Deve essere lo stesso dell'app web. |
| `ContextIndex__Plugins__Enabled` | Deve essere `true` per `plugins install`. |
| `ContextIndex__AllowedSourceRoots__0`, `__1`, … | Le directory radice consentite per i sorgenti, rispetto alle quali `projects add` verifica le cartelle. |
| `ContextIndex__Models__DownloadBaseUrl` | Un mirror per `models download`. |
| `CONTEXTINDEX_ADMIN_PASSWORD` | La password per `setup-admin` e `reset-password`, senza richiesta interattiva. |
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
versione precedente, i comandi si interrompono con <span class="ci-msg">Lo schema del database è precedente a questa versione di ContextIndex (&lt;version&gt;; migrazioni
in sospeso: &lt;list&gt;). I comandi ordinari non aggiornano mai un database esistente: esegui prima «contextindex migrate» (o avvia l'host web).</span> Un database di una versione **più recente** viene rifiutato da ogni comando. Solo `migrate` (e l'app web) esegue l'aggiornamento;
`migrate status` e `backup` funzionano con database di versioni precedenti, più recenti e non ancora inizializzati. `mcp` non crea né modifica mai un database. Dettagli
su [contextindex migrate](./migrate.md).

## Output {#output}

- I risultati vengono inviati allo **standard output**: testo semplice, un elemento per riga, e JSON per `info`.
- Gli **avvisi** (righe che iniziano con `warning: `), gli **errori** (`error: `), l'avanzamento (`models download`), le richieste di input e tutti i messaggi di log vengono inviati allo
  **standard error**. Reindirizzando lo standard output acquisisci quindi solo i risultati.
- Livello di log: avvisi ed errori per impostazione predefinita. Per maggiori dettagli: `Logging__LogLevel__ContextIndex=Information`.
- I testi sono in inglese; la CLI non usa le lingue dell'interfaccia.

## Codici di uscita {#exit-codes}

| Codice | Significato |
|---|---|
| `0` | Operazione riuscita. Anche: `help`, `--help`, `-h`; una ricerca senza risultati; `index` quando ogni progetto termina con lo stato *Riuscito* o *Completato con errori*. |
| `1` | Nessun comando specificato (viene stampato il testo di utilizzo). `index`: almeno un progetto non è riuscito, è stato annullato o era in fase di indicizzazione da parte di un altro processo. `models verify`: un file è mancante o ha un checksum errato. `models delete`: il modello è non installato. `migrate`: non è stato possibile verificare o aggiornare il database di un progetto. |
| `2` | Non è stato possibile eseguire il comando; una riga `error: …` ne spiega il motivo (comando sconosciuto, opzione sconosciuta o priva del relativo valore, argomento mancante, errore di validazione, utente o modello sconosciuto, migrazione rifiutata, backup non riuscito, altro errore del database, codice di stato di errore HTTP restituito da un host di download, …). `migrate status`: il database proviene da una versione più recente. |
| `3` | Un **server non è raggiungibile** o non ha risposto in tempo: il server del database PostgreSQL o l'host di download del modello. Una riga `error:` indica cosa non è stato possibile raggiungere e cosa controllare, ad esempio <span class="ci-msg">error: Impossibile raggiungere il server del database: …. Verifica che il server sia in esecuzione e raggiungibile e controlla le impostazioni di connessione (ContextIndex__Database__ConnectionString, oppure database.json nella directory dei dati), quindi riprova.</span> oppure <span class="ci-msg">error: Errore di rete: …. Controlla la connessione di rete e le impostazioni del proxy (HTTPS_PROXY), quindi riprova.</span> Riprovare più tardi può essere utile. |
| `service status` | `3`: installato ma non in esecuzione; `4`: non installato (vedi [contextindex service](./service.md#exit-codes)). |

Gli errori di rete non causano più un'eccezione non gestita con una traccia dello stack. Gli script possono interpretare `0` come esito positivo, riprovare con `3` e leggere
l'output per qualsiasi altro codice.

## Esecuzione insieme all'app web {#running-next-to-the-web-app}

- L'**indicizzazione** acquisisce lo stesso blocco per progetto dell'app web (un file in `<data>/locks`), quindi un progetto non viene mai indicizzato da due
  processi contemporaneamente. `contextindex index` salta un progetto che l'app web sta indicizzando e lo segnala.
- Le modifiche a **progetti, modelli e plugin** apportate dalla CLI vengono rilevate dall'app web in esecuzione: un modello scaricato viene usato alla successiva
  esecuzione di indicizzazione, un pacchetto plugin installato compare in *Amministrazione → Plugin* senza riavvio.
- Le **modifiche allo schema** vengono serializzate tramite un blocco (SQLite: `<database file>.schema.lock`; PostgreSQL: un blocco consultivo).
- Con **PostgreSQL**, ogni processo CLI ha i propri pool di connessioni. Lascia un margine sufficiente in `max_connections` sul server.
- Le modifiche agli account (`unlock`, `reset-password`), le accettazioni delle licenze dei modelli e le modifiche ai pacchetti plugin vengono scritte nel registro di audit
  con l'attore `cli`.

## Pagine correlate {#related-pages}

- [Esegui ContextIndex da Visual Studio](developer-guide/visual-studio#contextindexcli-and-the-mcp-stdio-server): esecuzione della CLI
  dalla soluzione.
- [Collega un agente di programmazione](../mcp/connect-a-client.md): configurazioni dei client per `contextindex mcp`.
- [Riferimento della configurazione](../administration/configuration-reference.mdx).
- [Aggiornamento](../installation/upgrading.md) e [Backup e ripristino](../installation/backup-and-restore.md).

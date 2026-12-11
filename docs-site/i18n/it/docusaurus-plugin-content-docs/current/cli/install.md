---
title: "Installare la CLI"
description: "Aggiungi il comando contextindex al PATH su Windows, Linux e macOS, eseguilo nel container Docker, installalo dai sorgenti come strumento .NET e risolvi gli errori \"not recognized\" e \"command not found\"."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Ogni installazione di ContextIndex contiene lo strumento da riga di comando `contextindex`, ma un terminale trova il semplice comando solo se
la sua cartella è nel **`PATH`**. Gli archivi di rilascio non modificano il `PATH`: finché non aggiungi la CLI, `contextindex --help` non riesce e mostra uno di questi messaggi:

- Windows PowerShell: <span class="ci-msg">The term 'contextindex' is not recognized as the name of a cmdlet, function, script file, or operable program.</span>
- Prompt dei comandi di Windows: <span class="ci-msg">'contextindex' is not recognized as an internal or external command, operable program or batch file.</span>
- Linux e macOS: <span class="ci-msg">contextindex: command not found</span> (bash) oppure <span class="ci-msg">zsh: command not found: contextindex</span>

Il `PATH` conta anche per gli agenti di programmazione: le configurazioni MCP della pagina **Integrazioni e MCP** e di questa documentazione avviano
`contextindex mcp`, quindi è il processo dell'agente stesso a dover trovare `contextindex` (oppure ricevere il suo percorso completo).

## Dove si trova la CLI {#where-the-cli-is}

| Installazione | La CLI | Nel `PATH`? |
|---|---|---|
| Archivio di rilascio per Windows (`contextindex-<version>-win-x64.zip`) | `cli\contextindex.exe`, accanto a `web\` | No: [aggiungi la cartella](#windows) |
| Archivio di rilascio per Linux (`contextindex-<version>-linux-x64.tar.gz`, `linux-arm64`) | `cli/contextindex`, accanto a `web/` | No: [crea un link](#linux) |
| Archivio di rilascio per macOS (`contextindex-<version>-osx-arm64.tar.gz`) | `cli/contextindex`, accanto a `web/` | No: [crea un link](#macos) |
| Immagine Docker | `/usr/local/bin/contextindex` all'interno del container | All'interno del container: sì ([Docker](#docker)) |
| Strumento .NET (`dotnet tool install -g`) | `~/.dotnet/tools` (Windows `%USERPROFILE%\.dotnet\tools`) | Sì, se l'SDK di .NET ha aggiunto quella cartella al `PATH` ([Strumento .NET](#net-tool)) |
| Checkout dei sorgenti | Il progetto `src/ContextIndex.Cli` | No: [installalo come strumento .NET](#from-source) oppure usa `dotnet run` |

La cartella `cli` di un archivio è **autonoma**: include il proprio runtime .NET, quindi non serve installare .NET. Non è però un
singolo file: il runtime, i driver dei database e le librerie native (ONNX Runtime, SQLite) si trovano accanto all'eseguibile. Aggiungi al `PATH`
la **cartella** oppure crea un link all'eseguibile; non copiare l'eseguibile da solo in un'altra posizione.

Dopo ogni modifica al `PATH`, apri un **nuovo** terminale. Terminali, editor e agenti di programmazione già in esecuzione mantengono il vecchio
`PATH` finché non li riavvii. Poi verifica:

```bash
contextindex --version   # the version, for example 0.9.0
contextindex --help      # the usage text with every command
contextindex info        # the version, the data directory and the database as JSON
```

## Windows {#windows}

L'[installazione su Windows](../installation/windows.md) estrae l'archivio in
`%LOCALAPPDATA%\Programs\ContextIndex\contextindex-<version>-win-x64`; la CLI si trova nella sua cartella `cli`. Aggiungi questa cartella al `PATH`
del tuo **utente** (non servono diritti di amministratore).

**Dalle impostazioni:**

1. Apri *Start*, digita *variabili d'ambiente* e scegli *Edit environment variables for your account*. (La stessa finestra si apre da
   *Settings → System → About → Advanced system settings → Environment Variables…*, che potrebbe richiedere i diritti di amministratore.)
2. In *User variables*, seleziona **Path** e scegli *Edit…* (se `Path` non esiste ancora: *New…* con il nome `Path`).
3. Scegli *New*, incolla il percorso completo della cartella `cli`, ad esempio
   `C:\Users\<you>\AppData\Local\Programs\ContextIndex\contextindex-<version>-win-x64\cli`, e conferma ogni finestra con **OK**.
4. Apri un nuovo terminale ed esegui `contextindex --help`.

**In PowerShell** (la stessa modifica, senza finestre; una voce già presente per la stessa cartella non viene aggiunta due volte):

```powershell
$cli = "$env:LOCALAPPDATA\Programs\ContextIndex\contextindex-<version>-win-x64\cli"
$path = [Environment]::GetEnvironmentVariable('Path', 'User')
$entries = @("$path".Split(';') | Where-Object { $_ -and $_ -ne $cli }) + $cli
[Environment]::SetEnvironmentVariable('Path', ($entries -join ';'), 'User')
$env:Path += ";$cli"   # this terminal too; every new terminal reads the user PATH
contextindex --help
```

`Get-Command contextindex` (PowerShell) oppure `where.exe contextindex` (Prompt dei comandi) mostra quale file viene eseguito. Note:

- **Aggiornamenti:** il nome della cartella contiene la versione. Dopo un [aggiornamento](../installation/upgrading.md), fai puntare la voce alla nuova
  cartella, altrimenti continua a essere eseguita la vecchia CLI (lo rivela `contextindex --version`).
- **File bloccati:** rimuovi dall'archivio il contrassegno di file scaricato **prima** di estrarlo (`Unblock-File .\contextindex-<version>-win-x64.zip`),
  altrimenti SmartScreen potrebbe bloccare anche `contextindex.exe` ([SmartScreen](../installation/windows.md#smartscreen)).
- **winget, Scoop, Chocolatey:** ContextIndex non ha un pacchetto su questi gestori. Usa l'archivio di rilascio oppure, dove è installato l'SDK di .NET 11,
  lo [strumento .NET](#net-tool).
- **Servizio Windows:** il servizio non ha bisogno del `PATH` (avvia `web\ContextIndex.Web.exe` tramite il percorso completo). La sua directory dei
  dati è `C:\ProgramData\ContextIndex`, non la tua: esegui la CLI per il servizio in un terminale con privilegi elevati, con
  `contextindex --data C:\ProgramData\ContextIndex info` ([contextindex service](./service.md)).

## Linux {#linux}

Per il tuo account (l'[installazione su Linux](../installation/linux.md) estrae in `~/.local/opt`), crea un link all'eseguibile in
`~/.local/bin`:

```bash
mkdir -p ~/.local/bin
ln -sf ~/.local/opt/contextindex-<version>-linux-x64/cli/contextindex ~/.local/bin/contextindex
contextindex --help
```

La maggior parte delle distribuzioni aggiunge `~/.local/bin` al `PATH` all'accesso, se la cartella esiste (Debian e Ubuntu tramite `~/.profile`). Se
`contextindex` continua a non essere trovato, aggiungila tu e ricarica il file (zsh: `~/.zprofile`):

```bash
echo 'export PATH="$HOME/.local/bin:$PATH"' >> ~/.profile
. ~/.profile
```

Per tutti gli account, e per un server installato come [servizio systemd](../installation/linux.md#3-install-as-a-server-systemd-system-service),
crea il link in `/usr/local/bin`. Con il link `current` di quella struttura, il comando segue ogni aggiornamento:

```bash
sudo ln -sf /opt/contextindex/current/cli/contextindex /usr/local/bin/contextindex
sudo -u contextindex contextindex --data /var/lib/contextindex info
```

Note:

- **Rendilo eseguibile:** l'archivio conserva il bit di esecuzione. Se il file lo ha perso (ad esempio dopo una copia passata per Windows),
  la shell risponde <span class="ci-msg">Permission denied</span>: `chmod +x <folder>/cli/contextindex`.
- **Crea un link, non copiare** l'eseguibile: carica il runtime e le librerie dalla propria cartella.
- **L'utente del servizio:** il servizio systemd viene eseguito come utente `contextindex`, con la directory dei dati `/var/lib/contextindex`. L'unità
  avvia l'host web tramite il percorso completo e non ha bisogno del `PATH`. La CLI legge solo le variabili d'ambiente e `--data`: eseguila come
  utente del servizio con `--data /var/lib/contextindex`, come sopra ([Esegui la CLI come utente del servizio](../installation/linux.md#3-install-as-a-server-systemd-system-service)).
- `ls -l "$(command -v contextindex)"` mostra dove punta il link; dopo un aggiornamento senza il link `current`, crea il link alla nuova cartella.

## macOS {#macos}

L'archivio per macOS è destinato ad **Apple Silicon** (`osx-arm64`, M1 e successivi; `uname -m` stampa `arm64`). Per i Mac Intel non esistono né un archivio
né un pacchetto dello strumento .NET: ONNX Runtime non ha una build per Mac Intel successiva alla 1.23.2, quindi il server e la sua CLI non vengono
compilati per questi computer. Un Mac Intel può usare l'[agente client](../installation/client-agent.md) con un server su un altro computer
([Requisiti di sistema](../getting-started/system-requirements.md#windows-arm64-and-intel-macs)).

1. **Rimuovi la quarantena.** Il browser contrassegna i file scaricati e Gatekeeper rifiuta poi di eseguire la CLI e le sue librerie native
   (i binari hanno una firma ad hoc ma non sono autenticati da Apple). Dopo aver [verificato il download](../installation/verify-download.md), rimuovi
   l'attributo dall'intera cartella:

   ```bash
   xattr -dr com.apple.quarantine ~/Applications/ContextIndex/contextindex-<version>-osx-arm64
   ```

   Gli archivi scaricati con `curl` o `gh release download` non hanno l'attributo ([Gatekeeper e quarantena](../installation/macos.md#gatekeeper-and-quarantine)).
2. **Crea un link all'eseguibile** in una cartella che si trova nel `PATH`:

   ```bash
   mkdir -p ~/.local/bin
   ln -sf ~/Applications/ContextIndex/contextindex-<version>-osx-arm64/cli/contextindex ~/.local/bin/contextindex
   ```

3. **Aggiungi `~/.local/bin` al `PATH`** se non c'è ancora (zsh è la shell predefinita di macOS), apri un nuovo terminale e verifica:

   ```bash
   echo 'export PATH="$HOME/.local/bin:$PATH"' >> ~/.zprofile
   contextindex --help
   ```

   Per tutti gli account, crea invece il link in `/usr/local/bin` (`sudo mkdir -p /usr/local/bin`, poi `sudo ln -sf … /usr/local/bin/contextindex`):
   questa cartella è nel `PATH` di ogni terminale.

Le app avviate dal Dock o dal Finder (Claude Desktop, editor) non leggono `~/.zprofile`. Se una di queste app non trova
`contextindex`, indica nella sua configurazione MCP il percorso completo dell'eseguibile.

## Docker {#docker}

Nell'immagine del container la CLI è nel `PATH`: `/usr/local/bin/contextindex` esegue `dotnet /app/cli/contextindex.dll` con
l'ambiente del container, quindi usa la stessa directory dei dati (`/data`) e lo stesso database dell'app web. Eseguila all'interno del
container, non sull'host:

```bash
# in the folder of the Compose file (service name contextindex)
docker compose exec contextindex contextindex --help
docker compose exec contextindex contextindex info

# any container (docker ps shows its name)
docker exec -it <container> contextindex info
```

Con `compose.release.yaml`, aggiungi `-f compose.release.yaml` dopo `docker compose`. Per il server MCP su stdio di un agente di programmazione
sull'host, disattiva il terminale con `-T` (`docker compose exec -T contextindex contextindex mcp`), oppure collega l'agente da remoto
([ContextIndex in Docker](../mcp/connect-a-client.md#docker)). Per avere un comando breve sull'host, definisci un alias:

```bash
alias contextindex='docker compose -f /path/to/compose.yaml exec contextindex contextindex'
```

## Come strumento .NET {#net-tool}

Dove è installato l'SDK di .NET 11, puoi installare la CLI come strumento .NET dai pacchetti `ContextIndex.Cli*.nupkg` della release
([Riferimento CLI: Come strumento .NET](./index.md#net-tool)):

```bash
dotnet tool install -g ContextIndex.Cli --version <version> --source <folder with the packages>
```

Gli strumenti globali si trovano in `~/.dotnet/tools` (Windows `%USERPROFILE%\.dotnet\tools`). Il programma di installazione dell'SDK di .NET per Windows aggiunge
quella cartella al `PATH`; su Linux e macOS, `dotnet tool install -g` spiega come aggiungerla se manca. Aggiungila se necessario
(`export PATH="$PATH:$HOME/.dotnet/tools"` in `~/.profile` o `~/.zprofile`) e apri un nuovo terminale.

## Sviluppatori: compilare dai sorgenti {#from-source}

Da un checkout dei sorgenti, `dotnet run --project src/ContextIndex.Cli -- <command>` esegue la CLI senza installarla. Per avere il semplice
comando `contextindex` (e per gli agenti di programmazione, che rinunciano all'attesa quando `dotnet run` compila prima), crea il pacchetto del progetto e installalo come
strumento .NET globale. Una build dai sorgenti ha la versione di sviluppo `<next version>-dev` (ad esempio `0.9.0-dev`; `contextindex
--version` aggiunge il commit: `0.9.0-dev+<commit>`).

**Windows:**

```powershell
dotnet pack src/ContextIndex.Cli -c Release -o artifacts/cli-tool
dotnet tool install -g ContextIndex.Cli.win-x64 --source artifacts/cli-tool --version 0.9.0-dev
contextindex --help
```

Su Windows la build usa la versione DirectML di ONNX Runtime (embedding su GPU), che esiste solo per Windows. Per questo `dotnet pack`
scrive solo `ContextIndex.Cli.win-x64.<version>.nupkg` e segnala errori per le altre piattaforme (`win-arm64`, `linux-x64`,
`linux-arm64`, `osx-arm64`); il pacchetto è comunque utilizzabile. Installalo con il suo nome, `ContextIndex.Cli.win-x64`. Con
`-p:ContextIndexDirectML=false`, il pack scrive tutti e sei i pacchetti (con la versione CPU di ONNX Runtime) e
`dotnet tool install -g ContextIndex.Cli …` funziona come con una release.

**Linux e macOS:**

```bash
dotnet pack src/ContextIndex.Cli -c Release -o artifacts/cli-tool
dotnet tool install -g ContextIndex.Cli --source artifacts/cli-tool --version 0.9.0-dev
contextindex --help
```

Qui la build usa la versione CPU di ONNX Runtime e il pack scrive il pacchetto di riferimento `ContextIndex.Cli.<version>.nupkg` più un
pacchetto per piattaforma; `dotnet tool install` sceglie quello adatto a questo computer.

**Dopo una nuova build:** `dotnet tool update` installa solo una versione diversa; con la stessa versione `-dev` risponde
<span class="ci-msg">Tool 'contextindex.cli.win-x64' (version '0.9.0-dev') is already installed.</span> Disinstalla e reinstalla:

```bash
dotnet tool uninstall -g ContextIndex.Cli.win-x64     # Linux and macOS: ContextIndex.Cli
dotnet tool install -g ContextIndex.Cli.win-x64 --source artifacts/cli-tool --version 0.9.0-dev
```

Quando la versione cambia (una release o un nuovo prefisso di versione), `dotnet tool update -g <package> --source <folder> --version <version>`
sostituisce lo strumento. Il comando può essere fornito da un solo pacchetto: installare `ContextIndex.Cli` mentre è installato `ContextIndex.Cli.win-x64`
non riesce e restituisce <span class="ci-msg">Command 'contextindex' conflicts with an existing command from another tool.</span>
`dotnet tool list -g` mostra cosa è installato. Mantieni lo strumento alla stessa versione dell'host web con cui lo usi
([Regole per lo schema](./index.md#schema-rules)).

## Risoluzione dei problemi {#troubleshooting}

| Problema | Causa | Soluzione |
|---|---|---|
| <span class="ci-msg">'contextindex' is not recognized …</span> oppure <span class="ci-msg">command not found</span> | La CLI non è nel `PATH`, oppure il terminale è stato aperto prima della modifica. | Aggiungila ([Windows](#windows), [Linux](#linux), [macOS](#macos)) e apri un nuovo terminale. Oppure chiamala con il percorso completo. |
| Il terminale la trova, l'agente di programmazione no (*command not found*, *ENOENT*, *failed to start*) | L'agente (o l'app in cui viene eseguito) è stato avviato prima della modifica, oppure, come app desktop, non legge il profilo della shell. | Riavvia l'agente. Altrimenti indica il percorso completo di `contextindex(.exe)` nella sua configurazione MCP ([Collegare un agente di programmazione](../mcp/connect-a-client.md)). |
| Viene eseguita una versione vecchia | Una vecchia voce nel `PATH` o un vecchio link, oppure due installazioni (archivio e strumento .NET): vince la prima nel `PATH`. | `contextindex --version`; `Get-Command contextindex -All` (PowerShell), `where.exe contextindex` o `type -a contextindex` mostrano tutte le corrispondenze. Rimuovi quella vecchia. |
| <span class="ci-msg">Permission denied</span> (Linux, macOS) | Manca il bit di esecuzione. | `chmod +x <folder>/cli/contextindex` |
| macOS si rifiuta di aprirla, oppure le sue librerie non vengono caricate | Attributo di quarantena del download. | `xattr -dr com.apple.quarantine <folder>` ([macOS](#macos)) |
| La CLI vede progetti diversi da quelli dell'app web, oppure nessun progetto | Usa un'altra directory dei dati o un altro database. | `contextindex info` mostra `dataDirectory` e `database`; vedi [Quale cartella dei dati](#data-directory). |

### Quale cartella dei dati usa la CLI {#data-directory}

La CLI lavora sulla **stessa directory dei dati** del server, scelta con lo stesso ordine: `--data <dir>`, poi
`ContextIndex__DataDirectory`, poi `CONTEXTINDEX_DATA`, poi il valore predefinito della piattaforma (Windows `%LOCALAPPDATA%\ContextIndex`, macOS
`~/Library/Application Support/ContextIndex`, Linux `~/.local/share/contextindex`). Legge solo le variabili d'ambiente e `--data`,
non `appsettings.json`. Un server con un'altra directory dei dati (un servizio, una cartella configurata, PostgreSQL) richiede gli stessi valori anche per
la CLI: `--data` oppure le variabili ([La directory dei dati](./index.md#the-data-directory), [Configurazione](./index.md#configuration)).

### Modalità locale o remota {#local-or-remote}

Senza altre opzioni, la CLI viene eseguita in **modalità locale**, direttamente sulla directory dei dati di questo computer. Per lavorare con un server su
un altro computer (o con ciò che un server in esecuzione mantiene in memoria), usa la **modalità remota**: `--server <url>` (o `CONTEXTINDEX_SERVER`)
e una chiave API in `CONTEXTINDEX_API_KEY` oppure in un file indicato con `--api-key-file`:

```bash
export CONTEXTINDEX_API_KEY=cix_…        # PowerShell: $env:CONTEXTINDEX_API_KEY = 'cix_…'
contextindex --server https://contextindex.example.com projects list
```

Dettagli: [Modalità remota e chiavi API](./remote-mode.md).

### Agenti di programmazione {#coding-agents}

Le configurazioni MCP mostrate da **Integrazioni e MCP** e quelle di [Collegare un agente di programmazione](../mcp/connect-a-client.md) avviano
`contextindex mcp`: tramite il percorso completo della CLI trovata accanto al server oppure come semplice comando `contextindex`. Il semplice
comando funziona solo se la CLI è nel `PATH` del processo **dell'agente**. Dopo averla aggiunta, riavvia l'agente (e l'editor o
l'app in cui viene eseguito). Vedi [contextindex mcp](./mcp.md).

## Pagine correlate {#related-pages}

- [Riferimento CLI](./index.md) e il [riferimento dei comandi](./reference.mdx)
- [Installazione su Windows](../installation/windows.md), [Linux](../installation/linux.md), [macOS](../installation/macos.md), [Docker](../installation/docker.md)
- [Collegare un agente di programmazione](../mcp/connect-a-client.md)
- [Disinstallazione](../installation/uninstall.md): rimuovere la voce dal `PATH` o il link

---
title: "Agente client"
description: "Installa l'agente client su Windows, macOS o Linux, collegalo con un codice di registrazione monouso, aggiungi cartelle, mantienile sincronizzate e risolvi i problemi più comuni."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

L'**agente client** (`contextindex-agent`) viene eseguito sul computer di un dipendente e sincronizza le cartelle scelte in **progetti
personali** su un server ContextIndex. Solo il proprietario può cercare in un progetto personale; gli amministratori vedono conteggi e
spazio di archiviazione, mai nomi, percorsi o contenuti. Questa pagina spiega come installare l'agente, collegarlo e aggiungere cartelle.
Ciò che mostra la dashboard è descritto in [Agente client](../user-guide/client-agent), ogni comando in
[Riferimento dell'agente client](../cli/agent).

Prima di iniziare:

- Il server è in modalità **Central** e un amministratore ha **attivato l'agente client** e ti consente di usarlo
  ([Agenti client](../administration/client-agents)). Per impostazione predefinita è disattivato. Quando è attivo, <span class="ci-ui" data-key="NavClientAgent">Agente client</span> compare nella
  barra laterale della dashboard (indirizzo `/account/agent`).
- Il server è raggiungibile in **HTTPS** dal tuo computer. HTTP in chiaro è accettato solo per un server sullo stesso computer
  (indirizzo di loopback), a scopo di test.

## Download {#download}

Ogni release di ContextIndex su [GitHub](https://github.com/context-index/ContextIndex/releases) contiene un archivio dell'agente per
piattaforma. La pagina della dashboard rimanda agli archivi della versione del tuo server e propone per primo quello abituale per il tuo sistema
operativo (`win-x64`, `osx-arm64`, `linux-x64`); su Windows su ARM o su un Mac Intel, scegli il tuo dall'elenco. L'agente offre tutte le
funzionalità su tutte e sei le piattaforme. Su un Mac Intel l'agente è l'unico componente di ContextIndex: il server viene eseguito su un altro computer
([Requisiti di sistema](../getting-started/system-requirements#windows-arm64-and-intel-macs)).

| Piattaforma | Archivio |
|---|---|
| Windows (x64) | `contextindex-agent-<version>-win-x64.zip` |
| Windows su ARM (ARM64) | `contextindex-agent-<version>-win-arm64.zip` |
| macOS (Apple Silicon) | `contextindex-agent-<version>-osx-arm64.tar.gz` |
| macOS (Intel) | `contextindex-agent-<version>-osx-x64.tar.gz` |
| Linux (x64) | `contextindex-agent-<version>-linux-x64.tar.gz` |
| Linux (ARM64) | `contextindex-agent-<version>-linux-arm64.tar.gz` |
| Programma di installazione per Windows (x64) | `contextindex-agent-<version>-win-x64.msi` |
| Programma di installazione per Windows (ARM64) | `contextindex-agent-<version>-win-arm64.msi` |

Per macOS e Linux sono disponibili anche pacchetti di installazione (`.pkg`, `.deb`, `.rpm`) che configurano l'agente per tutti gli utenti
del computer, lo eseguono in background e acquisiscono una configurazione della macchina fornita dall'IT o da un MDM:
[Pacchetti dell'agente client per macOS e Linux](./client-agent-macos-linux).

Ogni archivio contiene un unico eseguibile autonomo (`contextindex-agent`, su Windows `contextindex-agent.exe`; non richiede
l'installazione di .NET), un breve `README.md`, i file di licenza e `VERSION`. Il file `SHA256SUMS.txt` della release elenca il checksum
di ogni archivio; verificalo prima di eseguire l'agente ([Verificare un download](./verify-download)):

```bash
sha256sum -c SHA256SUMS.txt --ignore-missing        # Linux; macOS: shasum -a 256 -c SHA256SUMS.txt --ignore-missing
```

```powershell
Get-FileHash .\contextindex-agent-<version>-win-x64.zip -Algorithm SHA256   # confrontalo con la sua riga in SHA256SUMS.txt
```

### Dal tuo server {#download-from-server}

Quando il tuo amministratore ha memorizzato l'agente sul server, la pagina della dashboard propone i suoi programmi di installazione (`.msi`, `.pkg`, `.deb`, `.rpm`)
e gli archivi dal server, con lo stesso `SHA256SUMS.txt`. Accanto a essi, **File di impostazioni per il programma di installazione** scarica
`contextindex-agent.json` con l'indirizzo del server (e, se lo richiedi, un codice di registrazione monouso); mettilo accanto al programma di installazione
prima di eseguirlo.

## Installazione {#install}

L'agente viene eseguito per l'utente del sistema operativo che ha effettuato l'accesso; non richiede diritti di amministratore.

**Windows, con il programma di installazione**: esegui `contextindex-agent-<version>-win-x64.msi` (ARM64: `contextindex-agent-<version>-win-arm64.msi`). Installa l'agente per il tuo
utente (senza diritti di amministratore) in `%LOCALAPPDATA%\Programs\ContextIndex Agent`, lo aggiunge al tuo `PATH` e lo avvia in
background a ogni accesso ([Eseguire in background](#background)). Il pacchetto non ha una firma del codice: se SmartScreen chiede
conferma, verifica il checksum, poi scegli **Ulteriori informazioni → Esegui comunque**. Per gli amministratori che lo installano su
molti computer: [Distribuire l'agente client](./client-agent-rollout).

**Windows, dall'archivio** (PowerShell):

```powershell
Unblock-File .\contextindex-agent-<version>-win-x64.zip
Expand-Archive .\contextindex-agent-<version>-win-x64.zip "$env:LOCALAPPDATA\Programs"
$dir = "$env:LOCALAPPDATA\Programs\contextindex-agent-<version>-win-x64"
[Environment]::SetEnvironmentVariable("Path", [Environment]::GetEnvironmentVariable("Path", "User") + ";$dir", "User")
```

Apri poi un nuovo terminale. `Unblock-File` rimuove il contrassegno «scaricato da Internet», così
[SmartScreen](./verify-download#windows-smartscreen) non chiede conferma al primo avvio.

**macOS** (su un Mac Intel, `osx-x64` al posto di `osx-arm64`):

```bash
tar -xzf contextindex-agent-<version>-osx-arm64.tar.gz
mkdir -p ~/.local/bin && cp contextindex-agent-<version>-osx-arm64/contextindex-agent ~/.local/bin/
xattr -d com.apple.quarantine ~/.local/bin/contextindex-agent 2>/dev/null || true
```

L'eseguibile ha una firma ad hoc ma non è autenticato da Apple; il comando `xattr` rimuove il contrassegno di quarantena impostato da un
download tramite browser ([macOS Gatekeeper](./verify-download#macos-gatekeeper)). Aggiungi `~/.local/bin` al tuo `PATH` se non è
ancora presente.

**Linux**:

```bash
tar -xzf contextindex-agent-<version>-linux-x64.tar.gz
install -D -m 0755 contextindex-agent-<version>-linux-x64/contextindex-agent ~/.local/bin/contextindex-agent
```

Verifica l'installazione con `contextindex-agent --version`.

### Come strumento .NET {#net-tool}

Dove è installato l'SDK di .NET 11 (computer degli sviluppatori), l'agente può essere installato anche come strumento .NET, come la
[CLI](../cli/index.md#net-tool). Ogni release include `ContextIndex.Agent.<version>.nupkg` (il pacchetto da indicare) e un pacchetto per
piattaforma, `ContextIndex.Agent.<rid>.<version>.nupkg` per `win-x64`, `win-arm64`, `linux-x64`, `linux-arm64`, `osx-x64` e `osx-arm64`.
Scarica il primo e quello della tua piattaforma in un'unica cartella, verificali con `SHA256SUMS.txt`, quindi esegui:

```bash
dotnet tool install -g ContextIndex.Agent --source ./downloads --version <version>
contextindex-agent --version
```

È lo stesso programma degli archivi, ma dipende dal framework: viene eseguito sul runtime .NET 11 dell'SDK, e
`dotnet tool update -g ContextIndex.Agent --source ./downloads --version <newer version>` lo aggiorna. La registrazione, le cartelle e le
impostazioni sono le stesse dell'archivio.

## Collegare il computer {#enroll}

1. Nella dashboard, apri <span class="ci-ui" data-key="NavClientAgent">Agente client</span> e seleziona <span class="ci-ui" data-key="AgentCreateCode">Crea codice di registrazione</span>. Il codice viene mostrato
   una sola volta, funziona una sola volta e scade dopo pochi minuti (15 per impostazione predefinita).
2. Esegui il comando mostrato nella pagina, con l'indirizzo del tuo server:

   ```bash
   contextindex-agent enroll https://contextindex.example.org --code XXXX-XXXX-XXXX
   ```

   `--name` imposta il nome del dispositivo mostrato nella dashboard (predefinito: il nome del computer). Senza `--code` l'agente chiede
   il codice, così non finisce nella cronologia della shell.

L'agente memorizza il suo **token del dispositivo** nell'archivio protetto del tuo utente del sistema operativo (DPAPI su Windows, un file
che solo tu puoi leggere su macOS e Linux) e non memorizza mai il codice. Ricevi una notifica nella dashboard quando un dispositivo viene
collegato al tuo account; i tuoi dispositivi sono elencati in <span class="ci-ui" data-key="AgentDevicesTitle">I miei dispositivi</span>, dove puoi rinominarli o revocarli.

### Collegare nel browser {#enroll-browser}

Senza codice, l'agente si collega tramite il tuo browser:

```bash
contextindex-agent enroll https://contextindex.example.org
```

Mostra un codice breve e apre la pagina della dashboard **Approva un computer**; accedi, controlla il codice e approva. L'agente poi
riceve il suo token di dispositivo e prosegue. `--browser` lo richiede esplicitamente (ad esempio in uno script con input reindirizzato),
`--no-open` stampa solo l'indirizzo e il codice (per una shell remota).

## Aggiungere cartelle {#add-folders}

```bash
contextindex-agent add ~/src/my-app                      # un nuovo progetto personale con il nome della cartella
contextindex-agent add ~/notes --project "Team notes"    # un nuovo progetto personale con questo nome
contextindex-agent add ~/src/api --project u-abcd2345ef  # un'altra cartella di uno dei tuoi progetti personali
```

Al server arrivano solo il nome della cartella, un id casuale e il remote Git senza credenziali, mai il percorso locale. Il server
decide quali file vengono indicizzati (`.gitignore`, le sue esclusioni, le estensioni e il limite di dimensione) e invia queste regole
all'agente, così i file che il server non indicizzerebbe non vengono mai caricati.

## Sincronizzazione {#sync}

```bash
contextindex-agent sync     # carica una volta le modifiche di ogni cartella e termina
contextindex-agent run      # resta in esecuzione: sorveglia le cartelle, sincronizza pochi secondi dopo che le modifiche si sono stabilizzate, si interrompe con Ctrl+C
```

La prima sincronizzazione carica ogni file selezionato; le successive inviano solo ciò che è stato modificato, rinominato o eliminato. Il
contenuto già presente sul server non viene mai caricato due volte e un caricamento interrotto riprende. Dopo una sincronizzazione, il
server indicizza la cartella nella corsia separata dei progetti personali (per impostazione predefinita circa un minuto dopo l'ultima
sincronizzazione); poi la trovi nella ricerca, nella chat IA e tramite MCP.

**Sincronizzazione consapevole di Git.** Quando una cartella è una copia di lavoro Git di un repository che sul server è anche un
progetto aziendale (indicizzato dalla copia di quel repository presente sul server) e puoi leggere quel progetto, l'agente indica i commit
su cui si basa la tua copia di lavoro e il server prende dalla propria copia ogni file che hai invariato, invece di richiederlo. Viene
caricato solo ciò che differisce (le tue modifiche, i nuovi file), risparmiando gran parte del primo caricamento di un repository grande.
Per questo lasciano il tuo computer solo gli identificatori dei commit. Non viene preso nulla da un progetto che non puoi leggere, né per
un file che quel progetto non indicizza.

`contextindex-agent status` mostra il server, il tuo account, il dispositivo, ogni cartella con le modifiche in sospeso, i file ignorati e
lo stato dell'indice, e il tuo spazio di archiviazione. `contextindex-agent pause` e `resume` sospendono e riprendono la sincronizzazione
di una cartella.

**Senza connessione** (nessuna rete, VPN non connessa, server non disponibile o occupato), `run` continua a sorvegliare le tue cartelle:
registra sul tuo computer i file modificati (solo percorsi e hash, mai il contenuto), e `status` li mostra come modifiche in coda,
insieme al momento da cui il server non risponde. Una cartella in questo stato è *in attesa*, non in errore. Quando la rete cambia (per
esempio quando la VPN si connette), l'agente riprova subito; altrimenti riprova dopo pause sempre più lunghe, fino a 15 minuti. Prima di
caricare di nuovo qualcosa, recupera le regole attuali del server, così le esclusioni o un controllo dei segreti più severo impostati nel
frattempo valgono anche per le modifiche in coda.

Cosa l'agente non carica mai, segnalandolo invece:

- **File che sembrano contenere segreti** (chiavi, token, password nei file di configurazione). Sposta il segreto fuori dalla
  cartella o escludi il file; nulla di esso lascia il computer.
- **Segnaposto cloud** (su Windows, i file di OneDrive e Dropbox disponibili solo online), così una sincronizzazione non li scarica.
- **File bloccati** (aperti in modo esclusivo da un altro programma); vengono recepiti alla sincronizzazione successiva.
- **File oltre il limite di dimensione** e file con nomi che il server non può memorizzare (ad esempio due nomi che differiscono solo per
  la normalizzazione Unicode).

## Eseguire in background {#background}

`run` continua a funzionare solo finché il suo terminale è aperto. Per sincronizzare senza un terminale, fai avviare l'agente in
background a ogni accesso del tuo utente del sistema operativo:

```bash
contextindex-agent autostart install --start   # registra l'avvio in background e avvia subito l'agente
contextindex-agent autostart status            # installato? in esecuzione? quale eseguibile?
contextindex-agent autostart uninstall         # arresta l'agente e rimuove l'avvio in background
```

| | Avvio in background |
|---|---|
| Windows | un'attività pianificata `ContextIndex Agent (<your user SID>)` all'accesso, senza finestra (la registra il programma di installazione di Windows) |
| macOS | un LaunchAgent `~/Library/LaunchAgents/local.contextindex.agent.plist` |
| Linux | un'unità utente di systemd `~/.config/systemd/user/contextindex-agent.service` |

L'agente in background esegue `contextindex-agent run --background`: scrive solo nel suo log, funziona con priorità bassa e non termina
mai da solo. Finché il computer non è registrato, attende la registrazione; dopo che il server ha rifiutato il dispositivo, attende una
nuova registrazione. Per ogni utente del sistema operativo è in esecuzione un solo agente, quindi un `run` in un terminale termina subito
mentre l'agente in background è in esecuzione. Installa l'avvio in background dalla posizione definitiva dell'eseguibile: è quel file
che viene avviato. Su Linux l'unità utente è in esecuzione finché hai una sessione aperta; `loginctl enable-linger` la mantiene in
esecuzione anche senza sessione.

Gli amministratori possono configurarlo per tutti gli utenti del computer con `--all-users` (prompt con privilegi elevati o `sudo`):
un'attività pianificata per il gruppo Utenti, un LaunchAgent in `/Library/LaunchAgents`, un'unità in `/etc/systemd/user`. Si avvia al
successivo accesso di ciascun utente, come quell'utente.

## Icona nell'area di notifica {#tray-icon}

Su un desktop l'agente in background mostra un'icona nell'area di notifica di Windows, nella barra dei menu di macOS o in un pannello di
Linux. Il suo menu mostra il server, l'account, il numero di cartelle sincronizzate, le modifiche in attesa e l'ultima sincronizzazione,
e offre **Connetti questo computer…** (l'[approvazione nel browser](#enroll-browser), quando è configurato un indirizzo del server),
**Sospendi la sincronizzazione**, **Riprendi la sincronizzazione**, **Apri la dashboard** e **Nascondi questa icona** (fino al prossimo
accesso). I testi seguono la lingua di visualizzazione del computer.

```bash
contextindex-agent tray   # mostra subito l'icona
```

- `run --background` avvia l'icona quando c'è un desktop. I server e le sessioni SSH funzionano come prima, senza icona.
- Per disattivarla, imposta la variabile d'ambiente `CONTEXTINDEX_AGENT_TRAY` su `0`.
- L'icona è un processo a sé: legge e scrive lo stato dell'agente come i comandi, e un guasto del desktop non ferma mai la
  sincronizzazione.

## Configurare i tuoi strumenti di IA {#ai-tools}

L'agente può aggiungere il server MCP di ContextIndex della tua azienda agli strumenti di IA del tuo computer, in modo che possano
cercare nella conoscenza del server con il tuo account. Non modifica nulla finché non esegui `tools setup`:

```bash
contextindex-agent tools list                    # gli strumenti trovati e se hanno la voce
contextindex-agent tools setup all --dry-run     # mostra i file che cambierebbero, non scrive nulla
contextindex-agent tools setup all               # ogni strumento trovato; oppure uno: claude, vscode, cursor
contextindex-agent tools remove all              # rimuove di nuovo la voce
```

| Strumento | File |
|---|---|
| Claude Code | `~/.claude.json` (se `CLAUDE_CONFIG_DIR` è impostata: `.claude.json` in quella cartella) |
| VS Code (profilo predefinito) | Windows `%APPDATA%\Code\User\mcp.json`, macOS `~/Library/Application Support/Code/User/mcp.json`, Linux `~/.config/Code/User/mcp.json` |
| Cursor | `~/.cursor/mcp.json` |

Viene aggiunta, modificata o rimossa solo la voce di nome `contextindex`; gli altri server e le altre impostazioni restano e il
file precedente viene conservato accanto come `<file>.contextindex-backup-<time>`. Un file che non è JSON puro (commenti compresi)
non viene toccato; in questo caso aggiungi il server a mano ([Collegare un agente di programmazione](../mcp/connect-a-client)). Un server di nome
`contextindex` che punta altrove viene lasciato com'è, a meno che tu non aggiunga `--replace`.

Gli strumenti non ricevono il token del dispositivo dell'agente, che serve solo a sincronizzare. Accedono per conto proprio. Senza
`--auth` l'agente interroga il server: OAuth quando le applicazioni possono registrarsi da sole (o con `--client-id`), altrimenti
una chiave API.

- **OAuth** (`--auth oauth`): la voce contiene solo l'indirizzo. Lo strumento apre il browser quando si collega per la prima volta (in
  Claude Code: `/mcp`) e tu consenti l'accesso in lettura. Il server deve permettere alle applicazioni di registrarsi da sole
  (`ContextIndex:RemoteMcp:AllowDynamicClientRegistration`), oppure un amministratore registra un client e tu ne indichi l'ID con `--client-id`.
- **Chiave API** (`--auth api-key`): nel file non viene scritta alcuna chiave. Crea una chiave con l'accesso <span class="ci-ui" data-key="ApiKeyAccessRead">Sola lettura</span> in
  <span class="ci-ui" data-key="NavDevelopers">Sviluppatori</span> → <span class="ci-ui" data-key="NavApiAccess">Accesso API</span>. VS Code la chiede una volta e la conserva nel proprio archivio dei segreti. Claude Code e
  Cursor la leggono dalla variabile d'ambiente `CONTEXTINDEX_API_KEY` del tuo utente: impostala e riavvia lo strumento.

Gli amministratori che registrano un solo client per i tre strumenti in [<span class="ci-ui" data-key="OAuthClients">Client OAuth</span>](../administration/oauth-clients)
inseriscono questi URI di reindirizzamento: `http://localhost/callback`, `http://127.0.0.1/`,
`https://vscode.dev/redirect` e `http://localhost:8787/callback`.

`logout` non tocca questi file; usa `tools remove`.

## Rimuovere una cartella o il computer {#remove}

```bash
contextindex-agent remove ~/src/my-app                        # interrompe la sincronizzazione; la copia sul server viene conservata e resta ricercabile
contextindex-agent remove ~/src/my-app --delete-server-copy   # elimina anche la copia sul server e il suo progetto personale
contextindex-agent logout                                     # revoca questo dispositivo ed elimina il token e lo stato locale
```

`logout` arresta prima un agente in esecuzione; l'avvio in background resta e attende una nuova registrazione.

Revocare il dispositivo nella dashboard ha sul server lo stesso effetto di `logout`: l'agente si ferma alla richiesta successiva.

## Impostazioni, proxy e certificati {#settings}

`contextindex-agent configure` mostra le impostazioni effettive e l'origine di ciascuna. L'agente usa il proxy di sistema (su Windows le
impostazioni WinHTTP e PAC, altrove `HTTPS_PROXY` e `NO_PROXY`) con le credenziali dell'utente che ha effettuato l'accesso. Per un proxy
che ispeziona TLS, o per un server con un certificato di un'autorità di certificazione privata, aggiungi quel certificato radice:

```bash
contextindex-agent configure --proxy http://proxy.example.org:8080
contextindex-agent configure --extra-root-certificate /path/to/company-root-ca.pem
```

Le impostazioni provengono, dalla più prioritaria: dai criteri di Windows della tua organizzazione (Criteri di gruppo o Intune) e da
una configurazione della macchina bloccata, dalle opzioni della riga di comando, dalle variabili d'ambiente `CONTEXTINDEX_AGENT_*`,
dalla tua configurazione utente, dalla configurazione della macchina e dai valori del programma di installazione di Windows. Dove si
trovano i file:

| | Windows | macOS | Linux |
|---|---|---|---|
| Configurazione della macchina | `%ProgramData%\ContextIndex Agent\agent.json` | `/Library/Application Support/ContextIndex Agent/agent.json` | `/etc/contextindex-agent/agent.json` |
| Configurazione dell'utente | `%APPDATA%\ContextIndex Agent\agent.json` | `~/Library/Application Support/ContextIndex Agent/agent.json` | `~/.config/contextindex-agent/agent.json` |
| Stato e token del dispositivo | `%LOCALAPPDATA%\ContextIndex Agent` | `~/Library/Application Support/ContextIndex Agent` | `~/.local/state/contextindex-agent` |
| Log | `%LOCALAPPDATA%\ContextIndex Agent\logs` | `~/Library/Logs/ContextIndex Agent` | `~/.local/state/contextindex-agent/logs` |

Lo stato contiene percorsi, dimensioni, orari e hash dei file sincronizzati, mai il loro contenuto.

## Aggiornamento e disinstallazione {#update}

Per aggiornare, installa il pacchetto più recente del programma di installazione di Windows, oppure sostituisci l'eseguibile con quello
di un archivio più recente (se l'agente in background è in esecuzione, esegui prima `contextindex-agent autostart uninstall` e poi
`autostart install --start`); la registrazione e le cartelle restano. Quando il server richiede un agente più recente, l'agente lo
segnala e sospende la sincronizzazione finché non viene aggiornato.

Per disinstallare il pacchetto del programma di installazione di Windows, disinstalla **ContextIndex Agent** in **Impostazioni → App**:
rimuove l'avvio in background, disconnette questo dispositivo e rimuove il programma. Altrimenti esegui
`contextindex-agent autostart uninstall` e `contextindex-agent logout`, poi elimina l'eseguibile e le cartelle indicate nella tabella
sopra.

## Risoluzione dei problemi {#troubleshooting}

Ogni comando termina con un codice di uscita: `0` completato, `1` completato con esito negativo (ad esempio una cartella non è stata
sincronizzata completamente), `2` uso errato o rifiutato, `3` il server non era raggiungibile, `4` il server ha rifiutato il dispositivo.

| Messaggio o sintomo | Cosa fare |
|---|---|
| *L'agente si collega solo in HTTPS* | Usa l'indirizzo `https://` del server. HTTP in chiaro funziona solo per un server sullo stesso computer. |
| *Il codice di registrazione non è valido, è scaduto o è già stato usato* | Crea un nuovo codice nella dashboard; un codice funziona una sola volta e solo per il tuo account. |
| *ha già 5 dispositivi collegati* | Revoca un dispositivo che non usi più in <span class="ci-ui" data-key="AgentDevicesTitle">I miei dispositivi</span>, poi esegui di nuovo la registrazione. |
| *L'agente client è disattivato* o codice di uscita `4` subito | L'amministratore ha disattivato l'agente client oppure non consente l'accesso al tuo account. Rivolgiti all'amministratore. |
| Codice di uscita `4` da `run` o `sync` in seguito | Il dispositivo è stato revocato (nella dashboard, da un amministratore o perché è stato rilevato un token copiato), oppure il tuo account è stato disattivato. Esegui di nuovo la registrazione con un nuovo codice. |
| Codice di uscita `3`, *non raggiungibile* | Controlla l'indirizzo, la rete e le impostazioni del proxy (sopra). `run` conserva le tue modifiche e riprova da solo. |
| Errori TLS o di certificato | Un proxy ispeziona TLS oppure il server usa un'autorità di certificazione privata: aggiungi il suo certificato radice con `configure --extra-root-certificate`. |
| *quota superata* in `status` | Il tuo spazio di archiviazione sul server è pieno. Rimuovi le cartelle che non ti servono più con `--delete-server-copy`, oppure chiedi una quota più ampia. |
| Un file non viene trovato nella ricerca | Esegui `contextindex-agent status`: elenca i file ignorati con il motivo (segreto, segnaposto, bloccato, troppo grande, escluso) e lo stato dell'ultima indicizzazione. |
| macOS: *Apple non ha potuto verificare «contextindex-agent»* | Rimuovi il contrassegno di quarantena (vedi [Installazione](#install)). Le cartelle in Documenti, Scrivania o Download possono richiedere la tua autorizzazione per il terminale in **Impostazioni di Sistema → Privacy e sicurezza**. |
| *L'agente è già in esecuzione per questo utente del sistema operativo* | L'agente in background (o un `run` in un altro terminale) è in esecuzione; `contextindex-agent autostart status` lo mostra. Arrestalo con `autostart uninstall` prima di eseguire `run` in un terminale. |
| L'agente in background non sincronizza | `contextindex-agent autostart status` mostra se è installato e in esecuzione; il suo log (sotto) indica perché è in attesa (computer non registrato, dispositivo rifiutato, server non raggiungibile). |
| Linux: `autostart install` non riesce con *Failed to connect to bus* | Non esiste una sessione utente di systemd (ad esempio via SSH senza una sessione di login): accedi al desktop, oppure esegui `loginctl enable-linger` e riprova. |
| Linux: `run` recepisce le modifiche solo ogni pochi minuti | È stato raggiunto il limite degli osservatori di file (`fs.inotify.max_user_watches`) e l'agente ripiega su nuove scansioni periodiche; aumenta il limite oppure esegui `sync` dopo le modifiche. |

L'agente scrive un file di log al giorno (`agent-YYYYMMDD.log`, conservato per 7 giorni, nella cartella indicata nella tabella sopra).
Non contiene mai il contenuto dei file né il token del dispositivo.

---
title: "contextindex service"
description: "Registra l'host web come servizio Windows o systemd, rimuovilo e visualizzane lo stato: opzioni, operazioni eseguite a ogni passaggio, output, note sulla directory dei dati e codici di uscita."
---

`contextindex service` registra l'**host web** di un archivio di rilascio come servizio del sistema operativo, lo rimuove e ne mostra lo
stato. Supporta i **servizi Windows** e **systemd** (Linux). Su macOS il comando `service` non è disponibile: usa l'esempio per launchd incluso
nell'archivio di rilascio ([macOS (launchd)](../administration/running-as-a-service.md#macos-launchd)).

```text
contextindex service install [--web <path>] [--data <dir>] [--name <name>] [--account LocalService|NetworkService|LocalSystem]
                             [--user <user>] [--no-start]
contextindex service uninstall [--name <name>]
contextindex service status [--name <name>]
```

A differenza degli altri comandi, `service` non apre alcun database e non richiede una propria directory dei dati. Esegue gli strumenti del sistema operativo
(`sc.exe`, il registro di sistema, `useradd`, `systemctl`). Il comportamento del servizio una volta avviato e le regole della directory dei dati che determinano i
valori predefiniti sono descritti in [Esecuzione come servizio](../administration/running-as-a-service.md).

## Opzioni {#options}

| Opzione | Effetto | Valore predefinito |
|---|---|---|
| `--web <path>` | L'eseguibile dell'host web avviato dal servizio. | `web/ContextIndex.Web[.exe]` accanto alla cartella `cli/` dell'archivio di rilascio a cui appartiene questa CLI |
| `--data <dir>` | La directory dei dati del servizio, impostata esplicitamente nell'ambiente del servizio (`ContextIndex__DataDirectory`). | Windows `%ProgramData%\ContextIndex` (`C:\ProgramData\ContextIndex`); Linux `/var/lib/contextindex` |
| `--name <name>` | Il nome del servizio. L'unità systemd usa lo stesso nome in minuscolo. | `ContextIndex` (unità `contextindex.service`) |
| `--account <account>` | Windows: l'account del servizio, `LocalService`, `NetworkService` o `LocalSystem`. | `LocalService` |
| `--user <user>` | Linux: l'utente di sistema dedicato (creato se non esiste). | `contextindex` |
| `--no-start` | Registra (e abilita) il servizio senza avviarlo, ad esempio per modificarne prima l'account. | il servizio viene avviato |

`--data` è l'opzione globale disponibile per ogni comando; per `service install` indica la directory dei dati **del servizio**, non quella su cui opera questa
chiamata alla CLI. Qualsiasi altra opzione genera un errore (vedi [Argomenti e opzioni](./index.md#arguments-and-options)). `contextindex service`
senza `install`, `uninstall` o `status` stampa la sintassi riportata sopra e termina con il codice di uscita `2`.

## Windows {#windows}

Esegui il comando in un terminale **con privilegi elevati** (*Esegui come amministratore*). Senza diritti di amministratore, `install` e `uninstall` si interrompono con
<span class="ci-msg">errore: l'installazione di un servizio Windows richiede diritti di amministratore. Esegui questo comando in un terminale con privilegi elevati (Esegui come
amministratore).</span> (oppure <span class="ci-msg">La rimozione di un servizio Windows …</span>). Estrai l'archivio di rilascio in una
cartella accessibile a livello di sistema, ad esempio `C:\Program Files\ContextIndex`: in genere l'account del servizio non può leggere le cartelle all'interno di un profilo utente e il comando
mostra un avviso quando l'host web si trova sotto `C:\Users\`.

```powershell
& "C:\Program Files\ContextIndex\contextindex-1.2.3-win-x64\cli\contextindex.exe" service install
contextindex service status
contextindex service uninstall
```

### install {#windows-install}

1. **La directory dei dati** (`--data`, valore predefinito `C:\ProgramData\ContextIndex`) viene creata consentendo l'accesso solo a SYSTEM, Administrators e
   all'account del servizio. Una cartella esistente mantiene i propri permessi e viene aggiunto l'accesso per l'account del servizio. Una directory dei dati all'interno di un profilo
   utente non viene modificata: il comando indica che, prima di avviarlo, devi configurare il servizio perché venga eseguito con quell'utente (`services.msc`, scheda *Connessione*).
2. **Il servizio** viene registrato con `sc.exe create`: tipo di avvio *Automatico (avvio ritardato)*, account `NT AUTHORITY\LocalService`
   (o quello indicato da `--account`) e **azioni di ripristino**: riavvio dopo 5 secondi, dopo 30 secondi e poi ogni 60 secondi, azzeramento del contatore
   degli errori dopo un giorno, anche in caso di codice di uscita di errore (`sc.exe failure … reset= 86400 actions= restart/5000/restart/30000/restart/60000`
   e `sc.exe failureflag … 1`).
3. **All'ambiente** del servizio viene aggiunto `ContextIndex__DataDirectory=<data directory>` (il valore di registro `Environment` del
   servizio).
4. **L'origine del registro eventi** `ContextIndex` (registro *Applicazione*) viene registrata, in modo che avvisi ed errori compaiano nel Visualizzatore eventi.
5. **Il servizio viene avviato**, a meno che non sia specificato `--no-start`.

```text
Installed the Windows service 'ContextIndex': C:\Program Files\ContextIndex\contextindex-1.2.3-win-x64\web\ContextIndex.Web.exe
  account NT AUTHORITY\LocalService, start automatic (delayed), restarts after failures, data directory C:\ProgramData\ContextIndex
  logs: Event Viewer > Windows Logs > Application, source ContextIndex (warnings and errors)
Started. Open http://127.0.0.1:5184 (default address) to complete the first-run setup of a new installation.
```

Se esiste già un servizio con lo stesso nome: <span class="ci-msg">errore: esiste già un servizio denominato «ContextIndex». Rimuovilo prima:
contextindex service uninstall</span>. Se un servizio è stato registrato ma non si è avviato, viene stampato
<span class="ci-msg">errore: il servizio è stato installato ma non si è avviato: …</span>, insieme al suggerimento di controllare il registro *Applicazione* (origini
`ContextIndex` e `.NET Runtime`) e di avviarlo con `sc.exe start ContextIndex`.

### uninstall {#windows-uninstall}

Arresta il servizio (in modo controllato: le esecuzioni di indicizzazione in corso terminano con stato *Interrotta*), lo elimina con `sc.exe delete` e rimuove l'origine del registro
eventi se nessun altro servizio ContextIndex la utilizza. Gli eventi già registrati rimangono nel registro *Applicazione* e **la directory dei dati viene
mantenuta**: <span class="ci-msg">La directory dei dati C:\ProgramData\ContextIndex è stata mantenuta; eliminala manualmente se non ti serve più.</span>

### status {#windows-status}

```text
Service 'ContextIndex': Running
  start:          automatic (delayed)
  account:        NT AUTHORITY\LocalService
  executable:     "C:\Program Files\ContextIndex\contextindex-1.2.3-win-x64\web\ContextIndex.Web.exe"
  data directory: C:\ProgramData\ContextIndex
  Event Log:      source ContextIndex (Application)
```

`status` non richiede privilegi elevati. Un servizio registrato senza la variabile mostra `data directory: not configured (the service account's
default)`.

## Linux (systemd) {#linux}

Se eseguito come **root**, il comando installa e avvia il servizio. Senza root, scrive il file di unità nella cartella corrente e stampa i
comandi da eseguire con `sudo`:

```text
Wrote /home/ada/contextindex.service. Installing a systemd service needs root; run:
  sudo useradd --system --user-group --home-dir /var/lib/contextindex --no-create-home --shell /usr/sbin/nologin contextindex
  sudo usermod --append --groups render contextindex
  sudo install -d -m 0700 -o contextindex -g contextindex /var/lib/contextindex
  sudo install -m 0644 /home/ada/contextindex.service /etc/systemd/system/contextindex.service
  sudo systemctl daemon-reload
  sudo systemctl enable --now contextindex.service
Then: systemctl status contextindex.service; journalctl -u contextindex.service -f (the log shows the one-time setup token of a new installation).
```

Specifica `--web` con un percorso stabile, ad esempio il link `current` della [struttura consigliata](../administration/running-as-a-service.md#linux-systemd):
senza questa opzione, l'unità punta alla cartella con numero di versione da cui viene eseguita la CLI e un aggiornamento richiederebbe una nuova unità.

```bash
sudo /opt/contextindex/current/cli/contextindex service install --web /opt/contextindex/current/web/ContextIndex.Web
contextindex service status
sudo /opt/contextindex/current/cli/contextindex service uninstall
```

### install {#linux-install}

1. **L'utente del servizio** `contextindex` (o quello indicato da `--user`) viene creato se non esiste: un utente di sistema con un proprio gruppo, senza shell di accesso
   e con la directory dei dati come home (`useradd --system`).
2. **Accesso alla GPU:** l'utente viene aggiunto al gruppo `render` (sui sistemi in cui non esiste: `video`), proprietario dei nodi di rendering della GPU usati
   dal backend Vulkan di Chat IA.
3. **La directory dei dati** (`--data`, valore predefinito `/var/lib/contextindex`) viene creata con modalità `0700` per l'utente del servizio. Le cartelle superiori
   a una directory dei dati all'interno della home di un utente esistente vengono create per quell'utente.
4. **L'unità** `/etc/systemd/system/contextindex.service` viene scritta a partire dall'unità di esempio inclusa nell'archivio di rilascio
   (`contrib/systemd/contextindex.service`), con l'host web, l'utente, il gruppo e la directory dei dati di questa installazione. Se la directory dei dati
   è diversa da `/var/lib/contextindex`, viene indicata in `ReadWritePaths=` nell'unità, così da rimanere scrivibile nonostante `ProtectHome=read-only`.
5. `systemctl daemon-reload` e `systemctl enable --now contextindex.service` (con `--no-start`: solo `enable`). Ogni comando viene
   stampato preceduto da `+`.

```text
Installed and started contextindex.service as user 'contextindex' with the data directory /var/lib/contextindex.
Log: journalctl -u contextindex.service -f. Open http://127.0.0.1:5184 (default address) to complete the first-run setup of a new installation.
```

Il comando si interrompe quando systemd non è in esecuzione (<span class="ci-msg">errore: systemd non è in esecuzione su questa macchina. Esegui l'host web
direttamente o tramite il tuo sistema init (docs/DEPLOYMENT.md).</span>), quando l'unità esiste già (<span class="ci-msg">errore:
/etc/systemd/system/contextindex.service esiste già. Rimuovi prima il servizio: contextindex service uninstall</span>) e quando un
passaggio `systemctl` non riesce (indica il passaggio e il relativo codice di uscita e suggerisce `systemctl status` e `journalctl -xeu`). Mostra un avviso quando
l'host web si trova sotto `/home` o `/root`, dove l'utente del servizio potrebbe non avere accesso in lettura.

### uninstall {#linux-uninstall}

Come root: `systemctl disable --now contextindex.service`, `rm -f /etc/systemd/system/contextindex.service` e
`systemctl daemon-reload`. **L'utente del servizio e la cartella dei
dati vengono mantenuti** (rimuovili con `userdel` e `rm -r` quando non ti servono più). Senza root, stampa i comandi da eseguire con
`sudo`.

### status {#linux-status}

```text
Service contextindex.service: active (running)
  enabled:        enabled
  unit file:      /etc/systemd/system/contextindex.service
  user:           contextindex
  main process:   48213 (last exit status 0, restarts 0)
  data directory: /var/lib/contextindex
  log:            journalctl -u contextindex.service
```

`status` non richiede root.

## Quale installazione viene gestita dal servizio {#which-installation}

Il servizio non usa mai la directory dei dati del **tuo** account utente. `install` indica cosa troverà il servizio nella propria directory dei dati:

- <span class="ci-msg">La directory dei dati … contiene già un'installazione di ContextIndex; il servizio la gestisce.</span> Su Windows
  aggiunge che il portachiavi di quella cartella è crittografato con DPAPI per l'account che l'ha creato: se non è l'account del servizio,
  gli utenti devono accedere nuovamente e le password salvate dei connettori ai database devono essere reinserite.
- <span class="ci-msg">Il servizio usa la directory dei dati …. Non contiene ancora un'installazione: il primo avvio ne crea una nuova con
  una propria configurazione iniziale.</span> Se il tuo account dispone di un'installazione nella propria directory dei dati predefinita, la riga successiva lo indica:
  <span class="ci-msg">L'installazione del tuo account utente in … NON viene usata dal servizio.</span>

Per gestire l'installazione che hai creato in modo interattivo, esegui il servizio con il tuo account e la tua directory dei dati oppure sposta
l'installazione: [Installazione esistente](../administration/running-as-a-service.md#existing-installation).

## Codici di uscita {#exit-codes}

| Codice | `install`, `uninstall` | `status` |
|---|---|---|
| `0` | Operazione completata (anche quando non c'è nulla da rimuovere) | Il servizio è in esecuzione (systemd: `active`) |
| `2` | Una riga `error:` indica il motivo: diritti di amministratore mancanti, servizio già esistente, host web non trovato, systemd non in esecuzione, passaggio non riuscito | Impossibile leggere lo stato |
| `3` | – | Installato, ma non in esecuzione |
| `4` | – | Non installato |

I codici di `status` seguono quelli di `systemctl status` e la convenzione LSB, quindi gli script possono verificarli direttamente.

## Pagine correlate {#related-pages}

- [Esecuzione come servizio](../administration/running-as-a-service.md): integrazione con il gestore dei servizi, regole della directory dei dati,
  unità systemd e relative misure di sicurezza, accesso alla GPU ed esempio per launchd.
- [La directory dei dati](../administration/data-directory.md).
- Installazione su [Windows](../installation/windows.md), [Linux](../installation/linux.md) e [macOS](../installation/macos.md).
- [Riferimento della CLI](./index.md).

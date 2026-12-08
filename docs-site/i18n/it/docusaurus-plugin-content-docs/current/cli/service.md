---
title: "contextindex service"
description: "Registra l'host web come servizio Windows, servizio systemd o daemon launchd, rimuovilo e visualizzane lo stato: opzioni, operazioni eseguite a ogni passaggio, output, note sulla directory dei dati e codici di uscita."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

`contextindex service` registra l'**host web** di un archivio di rilascio come servizio del sistema operativo, lo rimuove e ne mostra lo
stato. Supporta i **servizi Windows**, **systemd** (Linux) e **launchd** (macOS).

```text
contextindex service install [--web <path>] [--data <dir>] [--name <name>] [--account LocalService|NetworkService|LocalSystem]
                             [--user <user>] [--no-start]
contextindex service uninstall [--name <name>]
contextindex service status [--name <name>]
```

A differenza degli altri comandi, `service` non apre alcun database e non richiede una propria directory dei dati. Esegue gli strumenti del sistema operativo
(`sc.exe`, il registro di sistema, `useradd`, `systemctl`, `dscl`, `launchctl`). Il comportamento del servizio una volta avviato e le regole della directory dei dati che determinano i
valori predefiniti sono descritti in [Esecuzione come servizio](../administration/running-as-a-service.md).

## Opzioni {#options}

| Opzione | Effetto | Valore predefinito |
|---|---|---|
| `--web <path>` | L'eseguibile dell'host web avviato dal servizio. | `web/ContextIndex.Web[.exe]` accanto alla cartella `cli/` dell'archivio di rilascio a cui appartiene questa CLI |
| `--data <dir>` | La directory dei dati del servizio, impostata esplicitamente nell'ambiente del servizio (`ContextIndex__DataDirectory`). | Windows `%ProgramData%\ContextIndex` (`C:\ProgramData\ContextIndex`); Linux `/var/lib/contextindex`; macOS `/Library/Application Support/ContextIndex` |
| `--name <name>` | Il nome del servizio. L'unità systemd usa lo stesso nome in minuscolo, l'etichetta launchd `local.` seguito dal nome in minuscolo. | `ContextIndex` (unità `contextindex.service`, etichetta `local.contextindex`) |
| `--account <account>` | Windows: l'account del servizio, `LocalService`, `NetworkService` o `LocalSystem`. | `LocalService` |
| `--user <user>` | Linux e macOS: l'utente di sistema dedicato (creato se non esiste). | Linux `contextindex`; macOS `_contextindex` |
| `--no-start` | Registra (e abilita) il servizio senza avviarlo, ad esempio per modificarne prima l'account. | il servizio viene avviato |

`--data` è l'opzione globale disponibile per ogni comando; per `service install` indica la directory dei dati **del servizio**, non quella su cui opera questa
chiamata alla CLI. Qualsiasi altra opzione genera un errore (vedi [Argomenti e opzioni](./index.md#arguments-and-options)). `contextindex service`
senza `install`, `uninstall` o `status` stampa la sintassi riportata sopra e termina con il codice di uscita `2`.

## Windows {#windows}

Esegui il comando in un terminale **con privilegi elevati** (*Esegui come amministratore*). Senza diritti di amministratore, `install` e `uninstall` si interrompono con
<span class="ci-msg">error: Installing a Windows service requires administrator rights. Run this command in an elevated terminal (Run as
administrator).</span> (oppure <span class="ci-msg">Removing a Windows service …</span>). Estrai l'archivio di rilascio in una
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

Se esiste già un servizio con lo stesso nome: <span class="ci-msg">error: A service named 'ContextIndex' already exists. Remove it first:
contextindex service uninstall</span>. Se un servizio è stato registrato ma non si è avviato, viene stampato
<span class="ci-msg">error: the service was installed but did not start: …</span>, insieme al suggerimento di controllare il registro *Applicazione* (origini
`ContextIndex` e `.NET Runtime`) e di avviarlo con `sc.exe start ContextIndex`.

### uninstall {#windows-uninstall}

Arresta il servizio (in modo controllato: le esecuzioni di indicizzazione in corso terminano con stato *Interrotta*), lo elimina con `sc.exe delete` e rimuove l'origine del registro
eventi se nessun altro servizio ContextIndex la utilizza. Gli eventi già registrati rimangono nel registro *Applicazione* e **la directory dei dati viene
mantenuta**: <span class="ci-msg">The data directory C:\ProgramData\ContextIndex was kept; delete it yourself if it is no longer needed.</span>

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

Il comando si interrompe quando systemd non è in esecuzione (<span class="ci-msg">error: systemd is not running on this machine. Run the web host
directly or under your init system (docs/DEPLOYMENT.md).</span>), quando l'unità esiste già (<span class="ci-msg">error:
/etc/systemd/system/contextindex.service already exists. Remove the service first: contextindex service uninstall</span>) e quando un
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

## macOS (launchd) {#macos}

Il comando richiede i privilegi di **root**: eseguilo con `sudo`. Senza root, `install` e `uninstall` si interrompono con
<span class="ci-msg">error: Installing a launchd daemon needs root. Run: sudo contextindex service install (with the same options).</span>
(oppure <span class="ci-msg">Removing a launchd daemon needs root. …</span>) e non scrivono nulla. Estrai l'archivio di rilascio in
`/opt/contextindex` e specifica `--web` con il link `current` della [struttura consigliata](../administration/running-as-a-service.md#macos-launchd):
l'utente del servizio non può leggere le cartelle all'interno della tua cartella home e il comando mostra un avviso quando l'host web si trova sotto `/Users`.

```bash
sudo /opt/contextindex/current/cli/contextindex service install --web /opt/contextindex/current/web/ContextIndex.Web
contextindex service status
sudo /opt/contextindex/current/cli/contextindex service uninstall
```

### install {#macos-install}

1. **L'utente del servizio** `_contextindex` (o quello indicato da `--user`) viene creato con `dscl` se non esiste: un utente di sistema nascosto con un gruppo
   con lo stesso nome e lo stesso ID (l'ID libero più alto inferiore a 500), senza shell di accesso (`/usr/bin/false`), senza password e con la directory dei dati
   come home.
2. **La directory dei dati** (`--data`, valore predefinito `/Library/Application Support/ContextIndex`) viene creata con modalità `0700` per l'utente del
   servizio. Le cartelle superiori a una directory dei dati all'interno della home di un utente esistente vengono create per quell'utente.
3. **Il file di log** `/Library/Logs/ContextIndex/contextindex.log` viene creato solo per l'utente del servizio (modalità `0600`) in una cartella di
   proprietà di root. Riceve l'output della console dell'host, compreso il token di configurazione monouso di una nuova installazione.
4. **Il daemon** `/Library/LaunchDaemons/local.contextindex.plist` viene scritto a partire dall'esempio incluso nell'archivio di rilascio
   (`contrib/launchd/local.contextindex.plist`), con l'host web, l'utente, il gruppo, la directory dei dati e il file di log di questa installazione.
5. `launchctl enable system/local.contextindex` e `launchctl bootstrap system /Library/LaunchDaemons/local.contextindex.plist`, che lo
   avvia (con `--no-start`: solo `enable`; il daemon si avvia quindi al successivo avvio del sistema). Ogni comando viene stampato preceduto da `+`.

```text
Installed and started the launchd daemon local.contextindex as user '_contextindex' with the data directory /Library/Application Support/ContextIndex.
Log: sudo tail -f /Library/Logs/ContextIndex/contextindex.log. Open http://127.0.0.1:5184 (default address) to complete the first-run setup of a new installation.
```

Il comando si interrompe quando l'elenco di proprietà esiste già (<span class="ci-msg">error: /Library/LaunchDaemons/local.contextindex.plist
already exists. Remove the service first: contextindex service uninstall</span>) e quando un passaggio non riesce (indica il passaggio e il relativo
codice di uscita e suggerisce `launchctl print system/local.contextindex` e il file di log).

### uninstall {#macos-uninstall}

`launchctl bootout system/local.contextindex` (arresta il daemon in modo controllato e ne attende la terminazione) e
`rm -f /Library/LaunchDaemons/local.contextindex.plist`. **L'utente del servizio, la directory dei dati e il log vengono mantenuti** (rimuovili con
`dscl . -delete /Users/_contextindex`, `dscl . -delete /Groups/_contextindex` e `rm -r` quando non ti servono più).

### status {#macos-status}

```text
Service local.contextindex: running
  property list:  /Library/LaunchDaemons/local.contextindex.plist
  user:           _contextindex
  executable:     /opt/contextindex/current/web/ContextIndex.Web
  main process:   48213 (last exit code (never exited))
  data directory: /Library/Application Support/ContextIndex
  log:            /Library/Logs/ContextIndex/contextindex.log
```

`status` non richiede root. Un daemon installato ma non caricato (dopo `--no-start`) mostra `not loaded`.

## Quale installazione viene gestita dal servizio {#which-installation}

Il servizio non usa mai la directory dei dati del **tuo** account utente. `install` indica cosa troverà il servizio nella propria directory dei dati:

- <span class="ci-msg">The data directory … already contains a ContextIndex installation; the service serves it.</span> Su Windows
  aggiunge che il portachiavi di quella cartella è crittografato con DPAPI per l'account che l'ha creato: se non è l'account del servizio,
  gli utenti devono accedere nuovamente e le password salvate dei connettori ai database devono essere reinserite.
- <span class="ci-msg">The service uses the data directory …. It contains no installation yet: the first start creates a new one with
  its own first-run setup.</span> Se il tuo account dispone di un'installazione nella propria directory dei dati predefinita, la riga successiva lo indica:
  <span class="ci-msg">Your user account's installation in … is NOT used by the service.</span>

Per gestire l'installazione che hai creato in modo interattivo, esegui il servizio con il tuo account e la tua directory dei dati oppure sposta
l'installazione: [Installazione esistente](../administration/running-as-a-service.md#existing-installation).

## Codici di uscita {#exit-codes}

| Codice | `install`, `uninstall` | `status` |
|---|---|---|
| `0` | Operazione completata (anche quando non c'è nulla da rimuovere) | Il servizio è in esecuzione (systemd: `active`; launchd: `running`) |
| `2` | Una riga `error:` indica il motivo: diritti di amministratore o di root (macOS) mancanti, servizio già esistente, host web non trovato, systemd non in esecuzione, passaggio non riuscito | Impossibile leggere lo stato |
| `3` | – | Installato, ma non in esecuzione |
| `4` | – | Non installato |

I codici di `status` seguono quelli di `systemctl status` e la convenzione LSB, quindi gli script possono verificarli direttamente.

## Pagine correlate {#related-pages}

- [Esecuzione come servizio](../administration/running-as-a-service.md): integrazione con il gestore dei servizi, regole della directory dei dati,
  unità systemd e relative misure di sicurezza, accesso alla GPU e daemon launchd.
- [La directory dei dati](../administration/data-directory.md).
- Installazione su [Windows](../installation/windows.md), [Linux](../installation/linux.md) e [macOS](../installation/macos.md).
- [Riferimento della CLI](./index.md).

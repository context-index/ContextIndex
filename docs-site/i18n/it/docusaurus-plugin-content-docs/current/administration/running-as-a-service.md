---
title: Esecuzione come servizio
description: "Esegui l'host web di ContextIndex come servizio Windows, servizio systemd o daemon launchd: comportamento dell'host sotto un gestore di servizi, directory dei dati di un servizio, unità systemd con misure di sicurezza e accesso alla GPU, aggiornamenti e uso della CLI con un servizio."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

L'host web supporta nativamente l'esecuzione come **servizio Windows**, **servizio systemd** e **daemon launchd** (macOS). L'host rileva
i servizi Windows e systemd; se avviato da una console, in Docker, da launchd o dai test, mantiene il comportamento da console, che è anche
quello di cui launchd ha bisogno (vedi sotto).

| Piattaforma | Come registrarlo | Esempio nell'archivio di rilascio |
|---|---|---|
| Windows | [`contextindex service install`](../cli/service.md) in un terminale con privilegi elevati | – |
| Linux (systemd) | [`contextindex service install`](../cli/service.md) come root, oppure installa manualmente l'unità di esempio | `contrib/systemd/contextindex.service` |
| macOS (launchd) | [`contextindex service install`](../cli/service.md) come root (`sudo`), oppure installa manualmente l'esempio | `contrib/launchd/local.contextindex.plist` |
| Docker | il container è il servizio: [Docker](../installation/docker.md) | – |

## Sotto un gestore di servizi {#under-a-service-manager}

- **Servizio Windows** (nome del servizio `ContextIndex`): l'host segnala l'avvio e l'arresto al Service Control Manager. La radice dei contenuti
  è la cartella di `ContextIndex.Web.exe` (con il relativo `appsettings.json` e i file statici), non la directory di lavoro del servizio
  `C:\Windows\System32`. Gli avvisi e gli errori vengono scritti anche nel registro eventi (*Registri di Windows → Applicazione*, origine `ContextIndex`, registrata da
  `service install`), compreso il token di configurazione monouso di una nuova installazione ([vedi sotto](#the-setup-token-of-a-new-service)).
- **systemd** (`Type=notify`): l'host segnala di essere pronto quando inizia a gestire le richieste, quindi `systemctl start` e `systemctl enable --now`
  attendono quel momento, e segnala `STOPPING` durante l'arresto. Il log viene scritto nel journal con le priorità corrette
  (`journalctl -u contextindex -p warning` mostra solo avvisi ed errori).
- **launchd**: l'host mantiene il ciclo di vita da console. launchd lo arresta con `SIGTERM` (arresto controllato, entro `ExitTimeOut`, 45 secondi),
  il suo output va nel file di log dell'elenco di proprietà e il riavvio richiesto dalla configurazione iniziale avviene all'interno del processo.
- **L'arresto** (`sc.exe stop`, `systemctl stop`, `launchctl bootout`, arresto del sistema) è controllato: le esecuzioni di indicizzazione in corso terminano nello stato *Interrotta* e quelle in coda
  rimangono in coda per l'avvio successivo, entro il timeout di arresto dell'host di 30 secondi (`TimeoutStopSec=45` nell'unità lascia il tempo
  necessario). Durante l'arresto, Windows potrebbe terminare un servizio prima; le esecuzioni ancora in corso vengono contrassegnate come *Interrotta* all'avvio successivo.
- **Un riavvio richiesto dalla configurazione iniziale** (dopo aver scelto il database) termina il processo con il codice di uscita `75` e il gestore
  di servizi lo avvia nuovamente: su Windows tramite le azioni di ripristino con le *azioni in caso di errore per gli errori senza arresto anomalo*
  (`sc.exe failureflag ContextIndex 1`), sotto systemd tramite `Restart=on-failure`. `service install` e l'unità di esempio impostano entrambi i meccanismi. Un
  servizio configurato senza questi meccanismi rimane arrestato dopo quel passaggio: avvialo di nuovo.

## Il token di configurazione di un nuovo servizio {#the-setup-token-of-a-new-service}

Una nuova installazione richiede un **token di configurazione** monouso nella pagina di configurazione, anche se apri il browser sulla stessa macchina
([Configurazione al primo avvio](../getting-started/first-run-setup#the-setup-token)). Un servizio non ha una console che puoi consultare, quindi leggi il token
nel suo registro:

| Gestore di servizi | Dove si trova il token |
|---|---|
| Servizio Windows | Visualizzatore eventi → *Registri di Windows → Applicazione*, origine `ContextIndex` (un avviso: `ContextIndex has no users yet. First-run setup token: …`) |
| systemd | `journalctl -u contextindex` |
| launchd | `sudo tail -f /Library/Logs/ContextIndex/contextindex.log` (il file indicato dall'elenco di proprietà in `StandardOutPath`) |
| Docker | `docker logs <container>` oppure `docker compose logs contextindex` |

Il token è valido per 30 minuti. Per ottenerne uno nuovo, seleziona <span class="ci-ui" data-key="SetupTokenRequest">Richiedi un nuovo token</span> nella pagina di configurazione (il token appare
nel registro), oppure generane uno sul server **con l'account del servizio**, specificando la directory dei dati del servizio, in modo da raggiungere
l'installazione corretta:

```bash
sudo -u contextindex /opt/contextindex/current/cli/contextindex setup-token --new --data /var/lib/contextindex   # Linux
sudo -u _contextindex /opt/contextindex/current/cli/contextindex setup-token --new --data "/Library/Application Support/ContextIndex"   # macOS
docker compose exec contextindex contextindex setup-token --new                                                  # Docker
```

Su Windows, esegui `contextindex setup-token --new` con `ContextIndex__DataDirectory` impostata sulla directory dei dati del servizio, usando un
account che possa leggerla. Oppure crea l'amministratore senza il browser: `contextindex setup-admin <user>` (mostra una sola volta i
codici di recupero dell'amministratore). Dettagli: [Recupero della password → Il token di configurazione](./password-recovery#the-setup-token).

## Directory dei dati di un servizio {#data-directory-of-a-service}

In assenza di configurazione, la [directory dei dati](./data-directory.md) è una cartella dell'**account** con cui viene eseguito il processo:
`%LOCALAPPDATA%\ContextIndex` (Windows), `~/.local/share/contextindex` (Linux) oppure `~/Library/Application Support/ContextIndex` (macOS).
Un servizio viene eseguito con un altro account (Windows: *LocalService*; Linux: l'utente di sistema `contextindex`; macOS: l'utente di sistema
`_contextindex`), quindi userebbe per impostazione predefinita una cartella
diversa (`C:\Windows\ServiceProfiles\LocalService\AppData\Local\ContextIndex`, la home dell'utente di sistema) con una **nuova installazione
vuota**: non vi troveresti i progetti, gli utenti e le impostazioni che hai creato in modo interattivo. Pertanto:

- `service install`, l'esempio per systemd e quello per launchd impostano sempre esplicitamente la directory dei dati (`ContextIndex__DataDirectory`):
  `%ProgramData%\ContextIndex` su Windows, `/var/lib/contextindex` su Linux, `/Library/Application Support/ContextIndex` su macOS
  (`--data <dir>` ne sceglie un'altra).
- `service install` indica se quella directory contiene già un'installazione e, quando non la contiene ma la directory dei dati predefinita del tuo account
  sì, segnala che il servizio **non** userà la tua installazione.
- Un servizio eseguito senza una directory dei dati configurata scrive un avviso a ogni avvio (nel registro eventi o nel journal). L'avviso indica la directory
  usata e se al suo interno è stata creata una nuova installazione vuota.

### Installazione esistente {#existing-installation}

Per continuare a usare l'installazione che hai creato in modo interattivo, esegui il servizio con il tuo account e la tua directory dei dati,
oppure sposta l'installazione nella directory dei dati del servizio.

**Il tuo account:**

- **Windows:** `contextindex service install --data "$env:LOCALAPPDATA\ContextIndex" --no-start` (PowerShell, con privilegi elevati), quindi imposta il tuo
  account nella scheda *Connessione* del servizio in `services.msc` (questo concede anche il diritto *Accesso come servizio*) e avvialo. Non
  avviarlo prima: il portachiavi di quella cartella può essere letto solo dal tuo account.
- **Linux:** `sudo contextindex service install --user <you> --data /home/<you>/.local/share/contextindex --web …`. L'unità mantiene quella
  cartella scrivibile nonostante `ProtectHome=read-only`.
- **macOS:** `sudo contextindex service install --user <you> --data "/Users/<you>/Library/Application Support/ContextIndex" --web …`;
  il daemon viene quindi eseguito con il tuo account, anche senza accesso. In alternativa usa un agente di avvio, che viene eseguito con il tuo account
  mentre hai una sessione aperta ([vedi sotto](#launch-agent)).

**Spostamento:** arresta l'host interattivo e copia l'intera directory dei dati in quella del servizio. Linux:

```bash
sudo cp -a ~/.local/share/contextindex/. /var/lib/contextindex/ && sudo chown -R contextindex: /var/lib/contextindex
```

macOS:

```bash
sudo cp -a ~/Library/Application\ Support/ContextIndex/. "/Library/Application Support/ContextIndex/" && sudo chown -R _contextindex:_contextindex "/Library/Application Support/ContextIndex"
```

Su Windows il portachiavi (`keys\`) è crittografato con DPAPI per l'account che lo ha creato, quindi, dopo averlo copiato per un altro account, gli utenti
devono accedere di nuovo e le password salvate dei connettori ai database devono essere reinserite. Con un certificato Data Protection
(`ContextIndex__DataProtection__CertificatePath`) il portachiavi può essere spostato insieme alla cartella su ogni piattaforma.

### La CLI con un servizio {#the-cli-next-to-a-service}

I comandi CLI per un'installazione eseguita come servizio richiedono la relativa directory dei dati: `contextindex --data <service data directory> …`. Su Linux e macOS
eseguili come utente del servizio, in modo che i nuovi file gli appartengano:

```bash
sudo -u contextindex /opt/contextindex/current/cli/contextindex --data /var/lib/contextindex info                                # Linux
sudo -u _contextindex /opt/contextindex/current/cli/contextindex --data "/Library/Application Support/ContextIndex" info      # macOS
```

Su Windows il portachiavi appartiene all'account del servizio; usa l'interfaccia web per tutte le operazioni che coinvolgono segreti memorizzati. Vedi
[Riferimento della CLI](../cli/index.md#the-data-directory).

## Servizio Windows {#windows-service}

In un terminale **con privilegi elevati** (*Esegui come amministratore*; senza questi privilegi il comando si interrompe e lo segnala), dopo aver estratto l'archivio di rilascio in una
cartella accessibile a livello di sistema (l'account del servizio non può leggere le cartelle all'interno dei profili utente):

```powershell
& "C:\Program Files\ContextIndex\contextindex-1.2.3-win-x64\cli\contextindex.exe" service install
contextindex service status       # state, start type, account, executable, data directory, Event Log source (exit code 0 = running)
contextindex service uninstall    # stops it (gracefully) and removes it; the data directory is kept
```

`service install` usa `web\ContextIndex.Web.exe` accanto alla cartella `cli\` (`--web <path>` per specificarne un altro) e:

1. crea la directory dei dati (`--data`, valore predefinito `C:\ProgramData\ContextIndex`) con accesso riservato a SYSTEM, Administrators e
   all'account del servizio (una directory esistente mantiene i propri permessi e viene aggiunto l'account del servizio);
2. registra il servizio con `sc.exe create`: avvio *Automatico (avvio ritardato)*, account `NT AUTHORITY\LocalService` (`--account
   NetworkService` oppure `LocalSystem`; puoi impostare un account utente in seguito in `services.msc`, nella scheda *Connessione*) e azioni di ripristino: riavvio dopo
   5 s, 30 s e poi ogni 60 s (`sc.exe failure ContextIndex reset= 86400 actions= restart/5000/restart/30000/restart/60000`,
   `sc.exe failureflag ContextIndex 1`);
3. imposta la variabile d'ambiente del servizio `ContextIndex__DataDirectory=<data directory>` (il valore di registro `Environment` del servizio);
4. registra l'origine del registro eventi `ContextIndex` e avvia il servizio.

Le altre impostazioni vanno nello stesso valore `Environment` (una voce `NAME=value` per riga, ad esempio `ASPNETCORE_URLS=http://127.0.0.1:5200`) oppure
in `web\appsettings.json`.

- **Condivisioni di rete.** *LocalService* accede alla rete in modo anonimo; le cartelle sorgente su una condivisione di rete richiedono `--account NetworkService`
  (l'account del computer) oppure un account utente.
- **Le cartelle sorgente locali** che non sono leggibili da tutti gli utenti richiedono l'accesso in lettura per l'account del servizio:
  `icacls C:\repos /grant "NT AUTHORITY\LocalService:(OI)(CI)RX"`.
- **Aggiornamento:** estrai la nuova versione in una cartella dedicata, quindi

  ```powershell
  sc.exe stop ContextIndex
  sc.exe config ContextIndex binPath= "\"C:\Program Files\ContextIndex\contextindex-1.2.4-win-x64\web\ContextIndex.Web.exe\""
  sc.exe start ContextIndex
  ```

## Linux (systemd) {#linux-systemd}

Estrai ogni release in una cartella dedicata e fai puntare `/opt/contextindex/current` alla versione in uso, quindi, come root:

```bash
sudo ln -sfn /opt/contextindex/contextindex-1.2.3-linux-x64 /opt/contextindex/current
sudo /opt/contextindex/current/cli/contextindex service install --web /opt/contextindex/current/web/ContextIndex.Web
contextindex service status                 # or: systemctl status contextindex
journalctl -u contextindex -f               # the log, with the one-time setup token of a new installation
sudo -u contextindex /opt/contextindex/current/cli/contextindex setup-token --new --data /var/lib/contextindex   # a new setup token
sudo /opt/contextindex/current/cli/contextindex service uninstall
```

`service install` crea l'utente di sistema `contextindex` se non esiste (`--user` per specificarne un altro; `useradd --system`, senza shell
di accesso), lo aggiunge al gruppo `render` (accesso alla GPU, vedi sotto; `video` sui sistemi senza `render`), crea la directory dei dati
(`--data`, valore predefinito `/var/lib/contextindex`, modalità `0700`), scrive `/etc/systemd/system/contextindex.service` a partire dall'unità di esempio con
i percorsi di questa installazione ed esegue `systemctl daemon-reload` e `systemctl enable --now contextindex.service`. Senza privilegi di root scrive
l'unità nella cartella corrente e mostra questi comandi da eseguire con `sudo`. Passa a `--web` il collegamento `current` come sopra: senza questa opzione
l'unità punta alla cartella della specifica versione da cui viene eseguita la CLI.

**Aggiornamento:** estrai la nuova versione, modifica il collegamento, `sudo systemctl restart contextindex`.

### L'unità {#the-unit}

Puoi anche installare manualmente `contrib/systemd/contextindex.service`; i commenti al suo interno elencano i comandi. Le impostazioni principali:

| Impostazione | Scopo |
|---|---|
| `Type=notify` | L'host segnala quando è pronto e quando si arresta. |
| `User=contextindex`, `Group=contextindex` | Un utente di sistema dedicato senza shell di accesso. |
| `WorkingDirectory=/opt/contextindex/current/web`, `ExecStart=/opt/contextindex/current/web/ContextIndex.Web` | L'host web della versione in uso. |
| `Environment=ContextIndex__DataDirectory=/var/lib/contextindex` | Sempre esplicita (vedi [sopra](#data-directory-of-a-service)). |
| `StateDirectory=contextindex`, `StateDirectoryMode=0700` | systemd crea la directory dei dati per l'utente del servizio. |
| `CacheDirectory=contextindex`, `Environment=XDG_CACHE_HOME=/var/cache/contextindex` | Cache delle librerie native, ad esempio la cache degli shader Vulkan della Chat IA. |
| `Restart=on-failure`, `RestartSec=5` | Riavvia dopo un arresto anomalo e dopo il riavvio richiesto dalla configurazione iniziale. |
| `TimeoutStopSec=45` | Lascia il tempo necessario per l'arresto controllato di 30 secondi. |

**Misure di sicurezza:** `NoNewPrivileges`, `ProtectSystem=strict` con `ReadWritePaths=` impostato sulla directory dei dati, `ProtectHome=read-only`,
`PrivateTmp`, `UMask=0077`, nessuna capability (`CapabilityBoundingSet=`), `ProtectKernelTunables`, `ProtectKernelModules`,
`ProtectKernelLogs`, `ProtectControlGroups`, `ProtectHostname`, `RestrictNamespaces`, `RestrictRealtime`, `RestrictSUIDSGID`,
`LockPersonality` e `RestrictAddressFamilies=AF_UNIX AF_INET AF_INET6 AF_NETLINK`. `systemd-analyze security contextindex` assegna un punteggio di
3.8, *OK*.

Le altre impostazioni vanno nelle righe `Environment=`; i segreti, come una stringa di connessione PostgreSQL, vanno in un `EnvironmentFile=` che
solo root può leggere (l'unità contiene una riga commentata `EnvironmentFile=-/etc/contextindex/contextindex.env`). Dopo una modifica:
`sudo systemctl daemon-reload && sudo systemctl restart contextindex`.

- **Le cartelle sorgente** devono essere leggibili dall'utente del servizio: usa `/srv/...` con permessi adeguati, oppure concedigli l'accesso
  (`setfacl -R -m u:contextindex:rX /srv/repos`). Le directory home rimangono di sola lettura per tale utente e sono spesso private (modalità `0750`).
- **Porta e modalità:** `Environment=ASPNETCORE_URLS=http://127.0.0.1:5200`, `Environment=ContextIndex__DeploymentMode=Central`, … (vedi
  [Modalità di distribuzione](./deployment-modes.mdx)).
- **PostgreSQL sulla stessa macchina:** aggiungi `After=postgresql.service` alla sezione `[Unit]`.

### Accesso alla GPU {#gpu-access}

La Chat IA esegue modelli locali su una GPU tramite Vulkan ([La GPU non viene utilizzata](../troubleshooting/gpu-not-used.mdx)). L'unità
**non** usa volutamente `PrivateDevices=`, `ProtectClock=` (le versioni meno recenti di systemd lo implementano tramite un elenco di dispositivi consentiti) o
`DevicePolicy=`, che nasconderebbero `/dev/dri` e `/dev/nvidia*`, né `MemoryDenyWriteExecute=` (il compilatore JIT di .NET richiede che sia disattivato).

- L'utente del servizio deve appartenere al gruppo proprietario dei nodi di rendering: solitamente `render`, sui sistemi meno recenti `video` (`ls -l /dev/dri`;
  `sudo usermod -aG render contextindex`, oppure `SupplementaryGroups=render` nell'unità se il gruppo esiste). `service install` lo fa automaticamente.
- Il driver proprietario NVIDIA usa `/dev/nvidia*`, normalmente accessibile a tutti gli utenti.
- Se limiti comunque l'accesso ai dispositivi (`DevicePolicy=closed`), consenti esplicitamente la GPU:

  ```ini
  DeviceAllow=char-drm rw
  DeviceAllow=/dev/nvidiactl rw
  DeviceAllow=/dev/nvidia0 rw
  DeviceAllow=/dev/nvidia-uvm rw
  ```

## macOS (launchd) {#macos-launchd}

Estrai ogni release in una cartella dedicata e fai puntare `/opt/contextindex/current` alla versione in uso, quindi:

```bash
sudo ln -sfn /opt/contextindex/contextindex-1.2.3-osx-arm64 /opt/contextindex/current
sudo /opt/contextindex/current/cli/contextindex service install --web /opt/contextindex/current/web/ContextIndex.Web
contextindex service status                                   # or: launchctl print system/local.contextindex
sudo tail -f /Library/Logs/ContextIndex/contextindex.log      # the log, with the one-time setup token of a new installation
sudo /opt/contextindex/current/cli/contextindex service uninstall
```

`service install` richiede i privilegi di root (senza, il comando si interrompe e lo segnala). Crea l'utente di sistema nascosto `_contextindex` con `dscl`
se non esiste (`--user` per specificarne un altro; un gruppo con lo stesso nome, senza shell di accesso, senza password), crea la directory dei dati (`--data`,
valore predefinito `/Library/Application Support/ContextIndex`, modalità `0700`) e il file di log `/Library/Logs/ContextIndex/contextindex.log`
(leggibile solo dall'utente del servizio, in una cartella di proprietà di root), scrive `/Library/LaunchDaemons/local.contextindex.plist` a partire
dall'esempio con i percorsi di questa installazione ed esegue `launchctl enable` e `launchctl bootstrap system …`. Il daemon si avvia insieme al computer,
senza bisogno di accedere. Passa a `--web` il collegamento `current` come sopra: senza questa opzione l'elenco di proprietà punta alla cartella della
specifica versione da cui viene eseguita la CLI.

**Aggiornamento:** estrai la nuova versione, modifica il collegamento, `sudo launchctl kickstart -k system/local.contextindex`.

### L'elenco di proprietà {#the-property-list}

Puoi anche installare manualmente `contrib/launchd/local.contextindex.plist`; i commenti al suo interno elencano i comandi (l'utente deve esistere).
Le chiavi principali:

| Chiave | Scopo |
|---|---|
| `Label` `local.contextindex` | Il nome del daemon per `launchctl` (`--name` lo cambia in `local.<name>`). |
| `ProgramArguments`, `WorkingDirectory` | L'host web della versione in uso (`/opt/contextindex/current/web`). |
| `UserName`, `GroupName` `_contextindex` | Un utente di sistema nascosto senza shell di accesso. |
| `EnvironmentVariables`: `ContextIndex__DataDirectory` | Sempre esplicita (vedi [sopra](#data-directory-of-a-service)). |
| `EnvironmentVariables`: `PATH` | Il `PATH` di launchd non include le cartelle di Homebrew; questo permette di trovare Git installato con Homebrew. |
| `Umask` `63` (`0077`) | I nuovi file sono leggibili solo dall'utente del servizio. |
| `RunAtLoad`, `KeepAlive` con `SuccessfulExit` `false` | Si avvia insieme al computer e si riavvia dopo un arresto anomalo o un'uscita con codice diverso da zero (anche con il codice di uscita `75` dopo un aggiornamento dall'applicazione), non dopo un arresto regolare. |
| `ExitTimeOut` `45` | Lascia il tempo necessario per l'arresto controllato di 30 secondi. |
| `StandardOutPath`, `StandardErrorPath` | Il file di log. |

Le altre impostazioni vanno in `EnvironmentVariables` (ad esempio `ASPNETCORE_URLS`). Dopo una modifica:
`sudo launchctl bootout system/local.contextindex`, quindi `sudo launchctl bootstrap system /Library/LaunchDaemons/local.contextindex.plist`.

- **Le cartelle sorgente** devono essere leggibili dall'utente del servizio (ad esempio `sudo chmod -R +a "_contextindex allow read,list,search,readattr,file_inherit,directory_inherit" /path/to/repos`).
  macOS protegge inoltre Scrivania, Documenti, Download, iCloud Drive e i volumi esterni: un daemon non può leggerli senza l'*Accesso completo
  al disco* per `ContextIndex.Web` (*Impostazioni di Sistema → Privacy e sicurezza*). Tieni altrove i repository indicizzati dal daemon, ad esempio
  in `/Users/Shared` o `/opt`.
- **GPU:** la Chat IA usa Metal su Apple Silicon; non è necessaria l'appartenenza ad alcun gruppo.

### Agente di avvio {#launch-agent}

Per eseguire ContextIndex con il **tuo** utente mentre hai una sessione aperta (la tua directory dei dati, i tuoi repository, nessun utente separato),
crea invece un agente di avvio: [Avvia all'accesso (launchd)](../installation/macos.md#4-start-at-login-launchd). `contextindex service` gestisce
solo il daemon.

## Invece di un servizio: l'icona di notifica (Windows) {#tray-icon}

Un servizio Windows non può mostrare un'icona: viene eseguito in una sessione senza desktop. Su un computer su cui lavora qualcuno, [`contextindex tray`](../cli/reference.mdx#tray) è l'alternativa: l'host web viene eseguito come un normale processo dell'utente connesso, parte all'accesso e si arresta e si avvia dalla sua icona nell'area di notifica ([come configurarlo](../installation/windows.md#5-start-automatically-at-sign-in)). Funziona solo mentre hai effettuato l'accesso e usa la tua directory dei dati. Per un server senza sessione desktop, installa il servizio.

## Pagine correlate {#related-pages}

- [contextindex service](../cli/service.md): il comando, le sue opzioni, l'output e i codici di uscita.
- [La directory dei dati](./data-directory.md) e [Modalità di distribuzione](./deployment-modes.mdx).
- Installazione su [Windows](../installation/windows.md), [Linux](../installation/linux.md) e [macOS](../installation/macos.md).
- [Aggiornamento](../installation/upgrading.md).

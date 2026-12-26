---
title: "Installazione su Windows"
description: "Installa ContextIndex dall'archivio di rilascio su Windows x64: download, verifica, avvio, aggiunta della CLI al PATH, avvio all'accesso, esecuzione come servizio, firewall, configurazione e driver GPU."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Questa pagina ti guida nell'installazione dall'archivio di rilascio su **Windows 10 o 11 (x64 o ARM64)** per uso personale. Per un server destinato a un team, leggila insieme a
[Modalità di distribuzione](../administration/deployment-modes).

## Requisiti {#requirements}

- Windows x64, oppure Windows su ARM (ARM64). Su Windows su ARM usa i file `win-arm64` al posto di `win-x64` (archivio e MSI); tutti
  i passaggi sono identici. Lì la chat IA locale viene eseguita sulla CPU ([Windows ARM64 e Mac Intel](../getting-started/system-requirements#windows-arm64-and-intel-macs)).
- Non serve installare .NET: l'archivio contiene il runtime.
- Facoltativo: [Git for Windows](https://git-scm.com/download/win) nel `PATH`, per l'indicizzazione con supporto Git (branch, commit, modifiche
  non sottoposte a commit, ref Git, mirror remoti).
- Facoltativo: un driver GPU aggiornato per l'accelerazione GPU della chat IA locale (vedi [Driver GPU](#gpu-drivers)).

## Pacchetto di installazione (consigliato per un servizio) {#installer-package}

L'**MSI** installa ContextIndex per l'intero computer e lo esegue come servizio Windows. È la scelta giusta per un PC che offre
ContextIndex in modo continuo. I passaggi da 1 a 5 qui sotto descrivono l'archivio, che resta la scelta per l'uso con il tuo account.

1. Scarica `contextindex-0.9.0-beta.4-win-x64.msi` e `SHA256SUMS.txt` dalla pagina GitHub Releases del progetto e confronta il
   checksum con la sua riga in `SHA256SUMS.txt` ([Verificare un download](./verify-download)):

   ```powershell
   (Get-FileHash .\contextindex-0.9.0-beta.4-win-x64.msi -Algorithm SHA256).Hash.ToLower()
   ```

2. Installalo in una finestra di PowerShell **con privilegi elevati** (oppure fai doppio clic sul file e conferma la richiesta di amministratore):

   ```powershell
   msiexec /i contextindex-0.9.0-beta.4-win-x64.msi
   ```

   Il pacchetto non è firmato con Authenticode, quindi SmartScreen può mostrare un avviso all'apertura ([SmartScreen](#smartscreen)).
3. Apri un **nuovo** terminale (il `PATH` è cambiato) e controlla il servizio:

   ```powershell
   contextindex service status
   ```

4. Apri **http://127.0.0.1:5184** e completa la [configurazione iniziale](../getting-started/first-run-setup). Richiede un token di configurazione monouso,
   che il servizio scrive nel registro eventi (vedi sotto).

| Cosa | Dove |
|---|---|
| Il programma | `C:\Program Files\ContextIndex` (il contenuto dell'archivio) |
| La CLI | La cartella `cli` viene aggiunta al `PATH` di sistema: `contextindex` funziona in ogni nuovo terminale |
| Il servizio | `ContextIndex`, avvio *Automatico (avvio ritardato)*, account *LocalService*; viene avviato al termine dell'installazione |
| La directory dei dati | `C:\ProgramData\ContextIndex`, non il tuo `%LOCALAPPDATA%\ContextIndex` |
| Il log e il token di configurazione | Visualizzatore eventi → *Registri di Windows → Applicazione*, origine `ContextIndex` (il token è in un avviso: `ContextIndex has no users yet. First-run setup token: …`) |

Il servizio si comporta come descritto in [Esegui come servizio Windows](#run-as-a-windows-service): una propria directory dei dati, cartelle di origine
che il suo account deve poter leggere e la chat IA sulla CPU. Il programma di installazione si rifiuta di procedere se esiste già un servizio `ContextIndex` che
non ha installato lui (per esempio uno registrato da un archivio): rimuovilo prima con `contextindex service uninstall`
in un terminale con privilegi elevati. La directory dei dati viene mantenuta.

**Aggiornamento:** esegui l'MSI della nuova versione; rimuove la vecchia versione con il suo servizio, installa i nuovi file e riavvia il
servizio. Il programma di installazione rifiuta una versione più vecchia. [Aggiornamento](./upgrading#installer-packages) descrive i passaggi, e l'aggiornamento
integrato nell'applicazione mostra soltanto il comando ([Aggiornamenti](../administration/updates)).

**Rimozione:** *Impostazioni → App → App installate → ContextIndex → Disinstalla*, oppure in un terminale con privilegi elevati:

```powershell
msiexec /x contextindex-0.9.0-beta.4-win-x64.msi
```

In questo modo vengono rimossi il programma, il servizio e la voce nel `PATH`. La directory dei dati `C:\ProgramData\ContextIndex` viene mantenuta; eliminala
tu stesso se non ti serve più ([Disinstallazione](./uninstall)).

**Dopo un'installazione interattiva** una finestra mostra il token di configurazione e l'indirizzo della pagina di configurazione, ciascuno con un pulsante per copiare. Se dopo 20 secondi il servizio non ha ancora scritto il token, la finestra indica dove cercarlo. Un'installazione invisibile (`/qn`, `/passive`) non mostra alcuna finestra.

**Un'icona di notifica invece di un servizio** (per un computer su cui lavori): aggiungi `CONTEXTINDEX_MODE=tray`. Non viene registrato alcun servizio; il programma di installazione esegue [`contextindex tray install`](#5-start-automatically-at-sign-in) per l'utente che installa, con la sua directory dei dati. Gli aggiornamenti mantengono la scelta. La disinstallazione rimuove solo l'attività di accesso dell'utente che disinstalla; gli altri utenti eseguono prima `contextindex tray uninstall`.

```powershell
msiexec /i contextindex-0.9.0-beta.4-win-x64.msi CONTEXTINDEX_MODE=tray
```

## 1. Scarica e verifica {#1-download-and-verify}

Scarica `contextindex-<version>-win-x64.zip` e `SHA256SUMS.txt` dalla pagina Releases del progetto su GitHub. Confronta il checksum in
PowerShell:

```powershell
$expected = (Select-String -Path .\SHA256SUMS.txt -Pattern 'win-x64.zip').Line.Split(' ')[0]
$actual   = (Get-FileHash .\contextindex-<version>-win-x64.zip -Algorithm SHA256).Hash.ToLower()
$expected -eq $actual   # True
```

Consigliato: verifica la firma di `SHA256SUMS.txt` con cosign e, facoltativamente, la provenienza della build con la CLI di GitHub
(`gh attestation verify .\contextindex-<version>-win-x64.zip --repo context-index/ContextIndex`); trovi entrambi i comandi in
[Verifica di un download](./verify-download#signature).

## 2. Estrai {#2-extract}

Estrai l'archivio in una cartella dedicata, ad esempio sotto `%LOCALAPPDATA%\Programs`:

```powershell
$target = "$env:LOCALAPPDATA\Programs\ContextIndex"
New-Item -ItemType Directory -Force $target | Out-Null
Expand-Archive .\contextindex-<version>-win-x64.zip -DestinationPath $target
# result: %LOCALAPPDATA%\Programs\ContextIndex\contextindex-<version>-win-x64\web and \cli
```

Mantieni una cartella per ogni versione: un [aggiornamento](./upgrading) estrae la nuova versione accanto alla precedente, senza mai sovrascrivere i file in esecuzione.
Non servono diritti di amministratore se installi nel tuo profilo.

## 3. Avvia {#3-start}

Avvia l'host web:

```powershell
& "$env:LOCALAPPDATA\Programs\ContextIndex\contextindex-<version>-win-x64\web\ContextIndex.Web.exe"
```

oppure fai doppio clic su `web\ContextIndex.Web.exe` in Esplora file. Una finestra della console mostra il log:

```text
info: ContextIndex.Startup[0]
      ContextIndex data directory: C:\Users\<you>\AppData\Local\ContextIndex; database: Sqlite (default); deployment mode: Local
info: Microsoft.Hosting.Lifetime[14]
      Now listening on: http://127.0.0.1:5184
```

Apri **http://127.0.0.1:5184** e completa la [configurazione iniziale](../getting-started/first-run-setup). Chiudendo la finestra della console (o premendo
<kbd>Ctrl</kbd>+<kbd>C</kbd>) arresti ContextIndex; le esecuzioni di indicizzazione in corso vengono contrassegnate come <span class="ci-ui" data-key="ChatStatusInterrupted">Interrotta</span> e al successivo
avvio l'indicizzazione riprende in modo incrementale.

### SmartScreen {#smartscreen}

I binari per Windows non sono firmati con Authenticode. Quando avvii per la prima volta `ContextIndex.Web.exe` da un archivio scaricato,
Microsoft Defender SmartScreen potrebbe mostrare *PC protetto da Windows*. Verifica prima il download con `SHA256SUMS.txt`, poi scegli
*Ulteriori informazioni* → *Esegui comunque*. In alternativa, rimuovi dall'archivio il contrassegno di file scaricato prima di estrarlo:
`Unblock-File .\contextindex-<version>-win-x64.zip`. Per Smart App Control e altri dettagli:
[Verifica di un download](./verify-download#windows-smartscreen).

## 4. Aggiungi la CLI al PATH {#4-put-the-cli-on-the-path}

Lo strumento da riga di comando è `cli\contextindex.exe`. Aggiungi la cartella al tuo `PATH` utente affinché `contextindex` funzioni in ogni terminale e
gli agenti di programmazione possano avviare `contextindex mcp`:

```powershell
$cli = "$env:LOCALAPPDATA\Programs\ContextIndex\contextindex-<version>-win-x64\cli"
[Environment]::SetEnvironmentVariable('Path', [Environment]::GetEnvironmentVariable('Path', 'User') + ";$cli", 'User')
# open a new terminal, then:
contextindex info
```

`contextindex info` stampa la versione, la directory dei dati, il database e i modelli installati in formato JSON. Dopo un aggiornamento, modifica
la voce nel `PATH` in modo che punti alla nuova cartella (oppure usa il percorso assoluto nella configurazione MCP). La finestra delle impostazioni
al posto di PowerShell, e cosa fare quando `contextindex` *non viene riconosciuto*: [Installare la CLI](../cli/install.md#windows).

## 5. Avvia automaticamente all'accesso {#5-start-automatically-at-sign-in}

`contextindex tray install` avvia ContextIndex a ogni accesso, con un'icona nell'area di notifica. Non richiede diritti di amministratore ([la CLI nel PATH](#4-put-the-cli-on-the-path)):

```powershell
contextindex tray install --start
```

L'host web viene eseguito con il tuo account senza finestra della console: directory dei dati, portachiavi e GPU sono gli stessi di quando lo avvii a mano. Il menu dell'icona mostra lo stato e l'integrità del server e offre:

- **Arresta il server** / **Avvia il server**
- **Apri la dashboard**
- **Mostra il token di configurazione** (nuova installazione; la finestra si apre anche una volta da sola)
- **Nascondi questa icona**: il server resta in esecuzione; `contextindex tray` mostra di nuovo l'icona

`contextindex tray status` mostra se è in esecuzione e se si avvia all'accesso, `contextindex tray uninstall` arresta il server e rimuove l'attività. Dopo aver estratto una nuova versione, esegui `tray uninstall` con la vecchia e `tray install` con la nuova.

## Esegui come servizio Windows {#run-as-a-windows-service}

L'host web può essere eseguito nativamente come servizio Windows: comunica il proprio stato a Gestione controllo servizi, usa la cartella di
`ContextIndex.Web.exe` come radice dei contenuti e scrive avvisi ed errori anche nel registro eventi. Estrai l'archivio in una
cartella accessibile a livello di sistema (ad esempio `C:\Program Files\ContextIndex`), poi, in una finestra di PowerShell **con privilegi elevati**:

```powershell
& "C:\Program Files\ContextIndex\contextindex-<version>-win-x64\cli\contextindex.exe" service install
contextindex service status
```

[`contextindex service install`](../cli/service.md) registra il servizio `ContextIndex` (avvio *Automatico (avvio ritardato)*, account
*LocalService*, riavvio dopo un errore), gli assegna la directory dei dati `C:\ProgramData\ContextIndex`, registra l'origine nel registro eventi e
lo avvia. Per dettagli, opzioni e aggiornamenti: [Esecuzione come servizio](../administration/running-as-a-service.md#windows-service).

| Aspetto | Motivo |
|---|---|
| Il servizio ha una **propria directory dei dati** | La directory dei dati predefinita appartiene all'account che esegue il processo. Il servizio usa `C:\ProgramData\ContextIndex`, anziché la tua `%LOCALAPPDATA%\ContextIndex`: il suo primo avvio corrisponde a una nuova installazione con una propria configurazione iniziale. Per usare l'installazione esistente, vedi [Installazione esistente](../administration/running-as-a-service.md#existing-installation). |
| Mantieni sempre lo stesso account | Su Windows il portachiavi è protetto con DPAPI per l'account che esegue ContextIndex. Un altro account non può decrittografarlo: gli utenti devono accedere di nuovo e non è possibile leggere le password dei database salvate né la connessione PostgreSQL del database di gestione. |
| Esegui la CLI con la directory dei dati del servizio | `contextindex --data C:\ProgramData\ContextIndex …`. I comandi che richiedono segreti memorizzati hanno bisogno del portachiavi dell'account del servizio; per questi usa l'interfaccia web. |
| Le cartelle sorgente devono essere leggibili dall'account del servizio | *LocalService* non può leggere il tuo profilo utente e accede alle condivisioni di rete in modo anonimo. Concedi l'accesso in lettura (`icacls C:\repos /grant "NT AUTHORITY\LocalService:(OI)(CI)RX"`) oppure usa `--account NetworkService`. |
| Prevedi che la chat IA usi la CPU | I servizi vengono eseguiti senza una sessione desktop; spesso il caricatore Vulkan del driver GPU non è utilizzabile in questo contesto (*Impossibile inizializzare il driver Vulkan*). |
| Log | Avvisi ed errori (incluso il token di configurazione monouso) nel Visualizzatore eventi: *Registri di Windows → Applicazione*, origine `ContextIndex`. |

Per un'installazione personale, l'[attività pianificata](#5-start-automatically-at-sign-in) è più semplice e mantiene la tua directory dei dati e l'uso della
GPU.

## Firewall e rete {#firewall-and-network}

In modalità locale, ContextIndex resta in ascolto solo su `127.0.0.1:5184`. Non è raggiungibile da altri computer e Windows non richiede una
regola del firewall.

**Un'altra porta.** Avvialo con `--urls`:

```powershell
.\ContextIndex.Web.exe --urls http://127.0.0.1:5185
```

oppure imposta la variabile d'ambiente `ASPNETCORE_URLS`. Se la porta è occupata, l'avvio non riesce e il server web restituisce un errore *indirizzo già in uso*;
scegli un'altra porta.

**Accesso da altri computer.** Questa operazione trasforma un'installazione personale in un server. Preferisci una configurazione dedicata al team (modalità centralizzata dietro un
reverse proxy con HTTPS, vedi [Modalità di distribuzione](../administration/deployment-modes)). Se vuoi comunque provare su una rete
fidata:

1. Metti il server in ascolto su tutte le interfacce: `--urls http://0.0.0.0:5184`.
2. Consenti il nome host usato dagli altri: in modalità locale sono accettati solo `localhost`, `127.0.0.1` e `[::1]`; qualsiasi altro nome host riceve
   *400 Richiesta non valida*. Imposta `AllowedHosts`, ad esempio `$env:AllowedHosts = 'localhost;127.0.0.1;mypc.lan'`.
3. Consenti la porta nel firewall (come amministratore):
   `New-NetFirewallRule -DisplayName 'ContextIndex' -Direction Inbound -Protocol TCP -LocalPort 5184 -Action Allow -Profile Private`.
4. La configurazione iniziale richiede il token di configurazione presente nella console o nel log (da qualsiasi computer); un tentativo di accesso da un altro computer viene conteggiato
   ai fini del blocco (5 password errate bloccano l'account per 15 minuti).

## Configurazione {#configuration}

Le impostazioni non presenti nell'interfaccia web si gestiscono tramite chiavi di configurazione (vedi il
[riferimento della configurazione](../administration/configuration-reference)). Su Windows, impostale come **variabili d'ambiente utente**, usando
`__` come separatore:

```powershell
[Environment]::SetEnvironmentVariable('ContextIndex__DataDirectory', 'C:\ContextIndex\data', 'User')
```

Le variabili d'ambiente persistono dopo gli aggiornamenti e vengono lette dall'host web **e** dalla CLI. Anche `web\appsettings.json` funziona per l'host
web, ma viene sostituito a ogni nuova versione e la CLI non lo legge.

## Driver GPU {#gpu-drivers}

La chat IA locale usa la GPU tramite **Vulkan**, installato da tutti i driver GPU aggiornati (`C:\Windows\System32\vulkan-1.dll`). Installa
il driver aggiornato del produttore della tua GPU (NVIDIA, AMD o Intel); non servono CUDA né altri SDK. La pagina **IA → Modelli IA locali** mostra
se la GPU viene usata e, in caso contrario, il motivo. Nelle sessioni Desktop remoto e con account senza accesso alla GPU viene usata la CPU come ripiego. Vedi
[La GPU non viene utilizzata](../troubleshooting/gpu-not-used).

L'archivio di rilascio consente anche di generare embedding sulla GPU tramite **DirectML**, su qualsiasi GPU DirectX 12, con la versione di DirectML inclusa in Windows (Windows 11). Su
Windows 10 la versione di DirectML del sistema è troppo vecchia: **IA → Modelli ed embedding → Hardware** offre il pacchetto ridistribuibile DirectML di Microsoft (circa
193 MB scaricati una sola volta da nuget.org o dal tuo mirror, circa 18 MB conservati nella directory dei dati; richiede HTTPS in uscita verso `api.nuget.org`, oppure imposta
`ContextIndex__Embeddings__DirectMlFeed` su `off`). Vedi [DirectML su Windows 10](../user-guide/models-and-embeddings#directml-on-windows-10).
In caso di qualsiasi errore della GPU, viene usata la CPU come ripiego.

## File e cartelle {#files-and-folders}

| Percorso | Contenuto |
|---|---|
| `%LOCALAPPDATA%\Programs\ContextIndex\contextindex-<version>-win-x64\` | Il programma (dove lo hai estratto) |
| `%LOCALAPPDATA%\ContextIndex\` | La [directory dei dati](../administration/data-directory): database, portachiavi, modelli, backup |

ContextIndex non scrive voci nel registro di sistema né file in `Program Files`. Vedi [Disinstallazione](./uninstall).

## Risoluzione dei problemi {#troubleshooting}

| Sintomo | Causa | Soluzione |
|---|---|---|
| La finestra della console si chiude subito | Un errore di avvio; il messaggio scompare con la finestra. | Avvialo da una finestra di PowerShell per leggere l'errore. |
| *indirizzo già in uso* | Un altro programma (o una seconda istanza di ContextIndex) usa la porta 5184. | Arresta l'altro processo oppure usa `--urls` con un'altra porta. |
| Il browser mostra *400 Richiesta non valida* | La pagina è stata aperta con un nome host diverso da `localhost` o `127.0.0.1` in modalità locale. | Usa `http://127.0.0.1:5184` oppure imposta `AllowedHosts`. |
| `contextindex` non viene riconosciuto | La cartella `cli` non è nel `PATH`, oppure il terminale è stato aperto prima della modifica. | Aggiungila (passaggio 4) e apri un nuovo terminale. |
| Dopo il passaggio a un altro account, tutti devono accedere di nuovo e le password PostgreSQL salvate non funzionano | Il portachiavi è vincolato all'account Windows (DPAPI). | Mantieni lo stesso account oppure inserisci di nuovo le password. Vedi [Backup e ripristino](./backup-and-restore#restore-on-another-machine). |

Per saperne di più: [Risoluzione dei problemi](../troubleshooting/).

## Pagine correlate {#related-pages}

- [Avvio rapido](../getting-started/quick-start)
- [Aggiornamento](./upgrading), [Backup e ripristino](./backup-and-restore), [Disinstallazione](./uninstall)
- [La directory dei dati](../administration/data-directory)

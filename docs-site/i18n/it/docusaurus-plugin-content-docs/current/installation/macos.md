---
title: "Installazione su macOS"
description: "Installa ContextIndex dall'archivio di rilascio su un Mac con Apple Silicon: download, verifica, Gatekeeper e quarantena, avvio all'accesso con launchd e directory dei dati."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Questa pagina descrive come installare l'archivio di rilascio su un **Mac con Apple Silicon** (M1 o successivo). Non è disponibile un archivio per i Mac Intel; su questi puoi
compilare dai sorgenti (`dotnet publish -r osx-x64`, non testato).

## Requisiti {#requirements}

- macOS su Apple Silicon (`osx-arm64`).
- Non è necessario installare .NET: l'archivio contiene il runtime.
- Facoltativo: Git per l'indicizzazione con supporto Git. macOS propone di installare i Command Line Tools la prima volta che esegui `git`
  (`xcode-select --install`), oppure puoi usare Homebrew (`brew install git`).

La Chat IA locale usa la CPU su macOS (la CPU di Apple Silicon è veloce; ContextIndex delega i calcoli alle GPU solo tramite Vulkan, non Metal). Vedi
[Requisiti di sistema](../getting-started/system-requirements#gpu-optional). I modelli di embedding possono usare CoreML su Apple Silicon
(*GPU Apple / Neural Engine*) quando un amministratore lo seleziona in
[Modelli ed embedding → Hardware](../user-guide/models-and-embeddings#hardware); questa funzionalità non è ancora stata verificata su hardware reale e, in caso di
errore, viene usata la CPU come ripiego.

## 1. Scarica e verifica {#1-download-and-verify}

Scarica `contextindex-<version>-osx-arm64.tar.gz` e `SHA256SUMS.txt` dalla pagina delle release del progetto su GitHub, poi esegui:

```bash
grep '  contextindex-<version>-osx-arm64.tar.gz$' SHA256SUMS.txt | shasum -a 256 -c
# contextindex-<version>-osx-arm64.tar.gz: OK
```

Consigliato: verifica la firma di `SHA256SUMS.txt` con cosign ([Verificare un download](./verify-download#signature)).

## 2. Estrai {#2-extract}

```bash
mkdir -p ~/Applications/ContextIndex
tar -xzf contextindex-<version>-osx-arm64.tar.gz -C ~/Applications/ContextIndex
```

### Gatekeeper e quarantena {#gatekeeper-and-quarantine}

I binari hanno una firma ad hoc ma **non sono autenticati da Apple**. I file scaricati con un browser hanno l'attributo di quarantena e Gatekeeper
ne impedisce l'esecuzione (*Impossibile aprire «ContextIndex.Web» perché lo sviluppatore non può essere verificato*, oppure le librerie native non vengono
caricate). Dopo aver verificato il download con `SHA256SUMS.txt`, rimuovi l'attributo dall'intera cartella:

```bash
xattr -dr com.apple.quarantine ~/Applications/ContextIndex/contextindex-<version>-osx-arm64
```

Rimuovilo dalla cartella, non solo dall'eseguibile: da lì vengono caricate anche le librerie native (runtime ONNX, llama.cpp).
Gli archivi scaricati con `curl` o `gh release download` non hanno l'attributo di quarantena.

## 3. Avvia {#3-start}

```bash
~/Applications/ContextIndex/contextindex-<version>-osx-arm64/web/ContextIndex.Web
```

```text
info: ContextIndex.Startup[0]
      ContextIndex data directory: /Users/<you>/Library/Application Support/ContextIndex; database: Sqlite (default); deployment mode: Local
info: Microsoft.Hosting.Lifetime[14]
      Now listening on: http://127.0.0.1:5184
```

Apri **http://127.0.0.1:5184** e completa la [configurazione al primo avvio](../getting-started/first-run-setup). <kbd>Ctrl</kbd>+<kbd>C</kbd>
nel terminale arresta ContextIndex.

Aggiungi la CLI al tuo `PATH` per usarla dal terminale e con i tuoi agenti di programmazione:

```bash
mkdir -p ~/.local/bin
ln -sf ~/Applications/ContextIndex/contextindex-<version>-osx-arm64/cli/contextindex ~/.local/bin/contextindex
# add ~/.local/bin to PATH in ~/.zshrc if it is not there: export PATH="$HOME/.local/bin:$PATH"
contextindex info
```

Altri dettagli, anche per le app avviate dal Dock e per *command not found*: [Installare la CLI](../cli/install.md#macos).

## 4. Avvia all'accesso (launchd) {#4-start-at-login-launchd}

ContextIndex non ha un elemento nella barra dei menu né un proprio elemento di login. Un agente launchd lo avvia quando accedi e lo riavvia se si arresta.
(Il file di esempio dell'archivio, `contrib/launchd/local.contextindex.plist`, è un daemon a livello di sistema, descritto in
[Esecuzione come servizio](../administration/running-as-a-service.md#macos-launchd).) Per la cartella usata in questa pagina, crea
l'agente in questo modo:

```xml title="~/Library/LaunchAgents/org.contextindex.web.plist"
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>Label</key><string>org.contextindex.web</string>
  <key>ProgramArguments</key>
  <array>
    <string>/Users/YOU/Applications/ContextIndex/contextindex-VERSION-osx-arm64/web/ContextIndex.Web</string>
  </array>
  <key>WorkingDirectory</key><string>/Users/YOU/Applications/ContextIndex/contextindex-VERSION-osx-arm64/web</string>
  <key>RunAtLoad</key><true/>
  <key>KeepAlive</key><dict><key>SuccessfulExit</key><false/></dict>
  <key>StandardOutPath</key><string>/Users/YOU/Library/Logs/ContextIndex.log</string>
  <key>StandardErrorPath</key><string>/Users/YOU/Library/Logs/ContextIndex.log</string>
</dict>
</plist>
```

Sostituisci `YOU` e `VERSION`, poi esegui:

```bash
launchctl bootstrap gui/$(id -u) ~/Library/LaunchAgents/org.contextindex.web.plist
launchctl kickstart -k gui/$(id -u)/org.contextindex.web     # restart
launchctl bootout gui/$(id -u)/org.contextindex.web          # stop and unload
tail -f ~/Library/Logs/ContextIndex.log                       # the log
```

L'agente viene eseguito con il tuo account, quindi usa la tua directory dei dati e può leggere i tuoi repository. launchd lo arresta con `SIGTERM` e l'host
si arresta in modo ordinato (le esecuzioni di indicizzazione in corso terminano con lo stato *Interrotta*); aggiungi `<key>ExitTimeOut</key><integer>45</integer>` per concedergli
tutti i 30 secondi. Per avviare ContextIndex insieme al computer, senza accesso e con un utente di sistema separato, installalo invece
come daemon launchd: `sudo contextindex service install` ([Esecuzione come servizio](../administration/running-as-a-service.md#macos-launchd)).

launchd avvia i programmi con un `PATH` minimo. Se hai installato Git con Homebrew, aggiungi una voce `EnvironmentVariables` con
`PATH` = `/opt/homebrew/bin:/usr/bin:/bin` al file plist, altrimenti l'indicizzazione con supporto Git ripiega sulla normale indicizzazione delle cartelle. Le chiavi di configurazione vanno
nello stesso dizionario `EnvironmentVariables`, ad esempio `ContextIndex__DataDirectory`.

## Cartelle e permessi {#folders-and-permissions}

| Percorso | Contenuto |
|---|---|
| `~/Applications/ContextIndex/contextindex-<version>-osx-arm64/` | Il programma |
| `~/Library/Application Support/ContextIndex/` | La [directory dei dati](../administration/data-directory) |

macOS protegge alcune cartelle (Scrivania, Documenti, Download, iCloud Drive, volumi esterni). Quando ContextIndex indicizza sorgenti in queste posizioni,
macOS può chiederti di autorizzare l'accesso al terminale (o, nel caso di un agente launchd, a ContextIndex) al primo utilizzo; senza autorizzazione la cartella non può essere letta
e l'esecuzione di indicizzazione lo segnala. I repository in altre cartelle, come `~/src`, non sono interessati.

Su macOS il portachiavi nella directory dei dati viene salvato senza crittografia, a meno che non sia configurato un certificato
(`ContextIndex__DataProtection__CertificatePath`); ContextIndex limita l'accesso alla directory dei dati al tuo utente (`0700`).

## Risoluzione dei problemi {#troubleshooting}

| Sintomo | Causa | Soluzione |
|---|---|---|
| *impossibile aprire perché lo sviluppatore non può essere verificato*, oppure *caricamento della libreria non consentito dai criteri di sistema* | Attributo di quarantena | `xattr -dr com.apple.quarantine <folder>` ([sopra](#gatekeeper-and-quarantine)) |
| *indirizzo già in uso* | La porta 5184 è occupata. | Arresta l'altro processo oppure avvia con `--urls http://127.0.0.1:5185`. |
| Una cartella in Documenti o Scrivania non viene indicizzata | Protezione della privacy di macOS | Consenti l'accesso in Impostazioni di Sistema → Privacy e sicurezza → File e cartelle (o Accesso completo al disco), oppure sposta i sorgenti. |
| La Chat IA locale è più lenta rispetto a un PC con GPU | Nessuna accelerazione GPU su macOS | È normale; scegli un modello più piccolo. |

Per saperne di più: [Risoluzione dei problemi](../troubleshooting/).

## Pagine correlate {#related-pages}

- [Avvio rapido](../getting-started/quick-start)
- [Aggiornamento](./upgrading), [Backup e ripristino](./backup-and-restore), [Disinstallazione](./uninstall)

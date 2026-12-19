---
title: "Pacchetti dell'agente client per macOS e Linux"
description: "Installa l'agente client con il pacchetto macOS o con i pacchetti Debian e RPM, eseguilo in background per ogni utente e distribuiscilo con un MDM (Jamf Pro, Intune) o con uno strumento di gestione della flotta (Ansible)."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Oltre agli archivi descritti in [Agente client](./client-agent), ogni release contiene pacchetti di installazione dell'agente client per
macOS e Linux. Installano l'agente per tutti gli utenti del computer, lo avviano in background nella sessione di ciascun utente e leggono
una **configurazione della macchina** che l'IT imposta una sola volta per tutti gli utenti. Ogni utente collega comunque il computer al
proprio account; nulla di ciò che un pacchetto installa può leggere le cartelle di un altro utente.

| Piattaforma | Pacchetto | Installa |
|---|---|---|
| macOS (Apple Silicon; Intel: `osx-x64`) | `contextindex-agent-<version>-osx-arm64.pkg`, `…-osx-x64.pkg` | `/usr/local/contextindex-agent/`, il comando `/usr/local/bin/contextindex-agent`, il LaunchAgent `/Library/LaunchAgents/local.contextindex.agent.plist` |
| Debian, Ubuntu (x64, ARM64) | `contextindex-agent-<version>-linux-x64.deb`, `…-linux-arm64.deb` | `/usr/bin/contextindex-agent`, l'unità utente systemd `contextindex-agent.service`, `/etc/contextindex-agent/agent.json` |
| Fedora, RHEL, AlmaLinux, Rocky Linux (x64, ARM64) | `contextindex-agent-<version>-linux-x64.rpm`, `…-linux-arm64.rpm` | gli stessi file del pacchetto Debian |

Verifica prima il download con il file `SHA256SUMS.txt` della release ([Verificare un download](./verify-download)). Per installare i
pacchetti servono diritti di amministratore; l'agente stesso viene sempre eseguito come l'utente che ha effettuato l'accesso, mai come root.

## macOS {#macos}

Su un Mac Intel usa `contextindex-agent-<version>-osx-x64.pkg`; tutto il resto è invariato.

```bash
sudo installer -pkg contextindex-agent-<version>-osx-arm64.pkg -target /
contextindex-agent --version
```

Il pacchetto non è firmato con un Developer ID di Apple e l'eseguibile ha una firma ad hoc. `sudo installer`, un MDM e i download con
`curl` lo installano senza chiedere nulla. Un pacchetto scaricato con un browser e aperto nel Finder viene bloccato da Gatekeeper la prima
volta: aprilo con clic destro > **Apri**, oppure rimuovi prima il contrassegno di quarantena con
`xattr -d com.apple.quarantine contextindex-agent-<version>-osx-arm64.pkg` ([macOS Gatekeeper](./verify-download#macos-gatekeeper)).

Dopo l'installazione l'agente viene eseguito nella sessione di ogni utente (si avvia all'accesso, e subito per gli utenti che hanno
effettuato l'accesso durante l'installazione). Finché un utente non collega il computer, l'agente attende la registrazione. Ogni utente
esegue poi una sola volta:

```bash
contextindex-agent enroll https://contextindex.example.org     # chiede il codice di registrazione mostrato nella dashboard
contextindex-agent add ~/src/my-app
```

**File di impostazioni accanto al pacchetto.** Quando un file chiamato `contextindex-agent.json` si trova nella stessa cartella del
pacchetto, l'installazione ne riprende le impostazioni nella configurazione della macchina. Usa il formato di `agent.json` (vedi
[Impostazioni](#settings)); un `enrollmentCode` facoltativo collega il computer per l'utente che ha effettuato l'accesso allo schermo
durante l'installazione e non viene mai scritto in un file. Un codice funziona una sola volta e solo per l'account per cui è stato creato,
quindi usalo per un solo computer, mai in un file che distribuisci a più persone:

```json
{ "server": "https://contextindex.example.org", "enrollmentCode": "XXXX-XXXX-XXXX" }
```

**Disinstallazione.** Se il dispositivo deve sparire anche dal server, esegui prima `contextindex-agent logout` come ciascun utente (oppure
revoca il dispositivo in seguito nella dashboard), poi:

```bash
sudo /usr/local/contextindex-agent/uninstall.sh                                  # conserva la configurazione della macchina
sudo /usr/local/contextindex-agent/uninstall.sh --remove-machine-configuration   # elimina anche quella
```

Lo script di disinstallazione non elimina mai i dati di un utente: la registrazione, lo stato e i log restano nella cartella home di
ciascuno (i percorsi sono in [Agente client](./client-agent#settings)).

## Debian e Ubuntu {#debian}

```bash
sudo apt install ./contextindex-agent-<version>-linux-x64.deb
contextindex-agent --version
```

## Fedora, RHEL e distribuzioni compatibili {#rpm}

```bash
sudo dnf install ./contextindex-agent-<version>-linux-x64.rpm
contextindex-agent --version
```

### Cosa fanno i pacchetti Linux {#linux-background}

- L'unità utente systemd `contextindex-agent.service` (in `/usr/lib/systemd/user`) viene **abilitata per tutti gli utenti** alla prima
  installazione (`systemctl --global enable`). Si avvia al successivo accesso di ciascun utente, e subito per gli utenti che hanno
  effettuato l'accesso durante l'installazione. Viene eseguita con i diritti dell'utente e scrive il suo log nel journal di systemd e in
  `~/.local/state/contextindex-agent/logs`.
- Per impedire che l'agente si avvii per tutti, esegui `sudo systemctl --global disable contextindex-agent.service`; gli aggiornamenti
  rispettano questa scelta. Un singolo utente lo disattiva per sé con `systemctl --user disable --now contextindex-agent.service`.
- L'agente continua a sincronizzare mentre un utente è disconnesso solo con il lingering (`sudo loginctl enable-linger <user>`).
- `/etc/contextindex-agent/agent.json` è un file di configurazione del pacchetto: gli aggiornamenti non sovrascrivono mai le tue modifiche.
- Gli aggiornamenti riavviano gli agenti in esecuzione con il nuovo eseguibile. La rimozione del pacchetto (`apt remove`, `dnf remove`) li
  arresta e rimuove l'eseguibile e l'unità; `apt purge` elimina anche `/etc/contextindex-agent`. Nessun passaggio del pacchetto tocca i
  dati di un utente.

## L'icona su Linux e macOS {#tray-icon}

I pacchetti aggiungono la voce di avvio automatico XDG `/etc/xdg/autostart/contextindex-agent-tray.desktop`, così
l'[icona](./client-agent#tray-icon) compare al successivo accesso al desktop; `autostart install` scrive la stessa voce per l'eseguibile
installato. Un utente la disattiva con un file con lo stesso nome in `~/.config/autostart/` che contiene `Hidden=true`. L'icona richiede
GTK 3 e `libayatana-appindicator3` (o `libappindicator3`); GNOME la mostra solo con un'estensione AppIndicator. Senza, e sui server,
l'agente funziona come prima e `contextindex-agent tray` spiega perché non c'è l'icona. Su macOS l'avvio in background dell'agente mostra
l'icona nella barra dei menu.

## Impostazioni per tutti gli utenti {#settings}

La configurazione della macchina contiene le impostazioni che l'IT decide per tutti gli utenti; il formato è quello di `agent.json`:

```json
{
  "server": "https://contextindex.example.org",
  "proxy": "http://proxy.example.org:8080",
  "tls": { "extraRootCertificate": "/etc/ssl/certs/company-root-ca.pem" },
  "extraExcludePatterns": ["*.log", "tmp/"],
  "locked": true
}
```

| Impostazione | Significato |
|---|---|
| `server` | L'indirizzo del server che `enroll` usa quando l'utente non ne indica uno. |
| `deviceName` | Il nome del dispositivo mostrato nella dashboard (predefinito: il nome del computer). |
| `proxy` | Un proxy esplicito al posto del proxy di sistema. |
| `tls.extraRootCertificate` | Un certificato radice considerato attendibile oltre a quelli del sistema (un proxy che ispeziona TLS, un'autorità di certificazione privata). |
| `extraExcludePatterns` | Pattern esclusi in aggiunta alle regole del server (l'agente può solo essere più restrittivo del server). |
| `debounceSeconds`, `rescanMinutes`, `heartbeatMinutes` | Tempistiche della sincronizzazione in background. |
| `locked` | `true`: queste impostazioni prevalgono sulle impostazioni proprie degli utenti, sull'ambiente e sulle opzioni della riga di comando. |

Il file è `/Library/Application Support/ContextIndex Agent/agent.json` su macOS e `/etc/contextindex-agent/agent.json` su Linux. Ogni
utente può leggerlo, quindi non deve contenere segreti (nessun codice di registrazione, nessuna password del proxy). Scrivilo con il tuo
strumento di distribuzione, oppure con `sudo contextindex-agent configure --scope machine --server https://contextindex.example.org`.
`contextindex-agent configure` mostra a ogni utente quale valore prevale e da dove proviene.

## Distribuire con un MDM (macOS) {#mdm}

1. **Pacchetto.** Carica `contextindex-agent-<version>-osx-arm64.pkg` nel tuo MDM come pacchetto di installazione: in Jamf Pro come
   pacchetto in una policy, in Microsoft Intune come app macOS (PKG), in Kandji o Mosyle come app personalizzata. Le installazioni tramite
   MDM non vengono bloccate da Gatekeeper.
2. **Impostazioni.** Distribuisci un profilo di configurazione per il dominio delle preferenze `com.contextindex.agent`. Il repository
   contiene un esempio:
   [`contrib/mdm/com.contextindex.agent.mobileconfig`](https://github.com/context-index/ContextIndex/blob/main/contrib/mdm/com.contextindex.agent.mobileconfig)
   (imposta l'indirizzo del tuo server e nuovi valori `PayloadUUID` generati con `uuidgen`). In Jamf Pro puoi invece caricare solo le
   impostazioni in **Application & Custom Settings**, in Intune come **Preference file** per il dominio `com.contextindex.agent`. Le chiavi
   sono quelle della tabella sopra. Le impostazioni di un profilo sono imposte: prevalgono su ogni altra origine, come una configurazione
   della macchina bloccata.
3. **Registrazione.** Ogni utente collega il computer una sola volta con `contextindex-agent enroll` e un codice della dashboard
   (<span class="ci-ui" data-key="NavClientAgent">Agente client</span>); l'indirizzo del server proviene dal profilo. Un codice di
   registrazione appartiene a un solo utente e funziona una sola volta, quindi non inserirlo mai in un profilo o in un file di impostazioni
   condiviso.

**Autorizzazioni per la privacy.** Le cartelle in Scrivania, Documenti e Download sono protette da macOS: l'agente può avere bisogno
dell'autorizzazione dell'utente e, poiché ha una firma ad hoc, un profilo per la privacy (PPPC) non può autorizzarlo in anticipo e macOS può
chiedere di nuovo l'autorizzazione dopo un aggiornamento. Consiglia di tenere le cartelle sincronizzate altrove, ad esempio in `~/src` o
`~/Projects`.

## Distribuire con uno strumento di gestione della flotta (Linux) {#fleet}

Installa il pacchetto dal tuo repository o dalla tua condivisione di file, scrivi la configurazione della macchina e lascia la
registrazione a ciascun utente. Un esempio Ansible:

```yaml
- name: Agente client ContextIndex
  hosts: workstations
  become: true
  tasks:
    - name: Pacchetto (Debian e Ubuntu; per l'RPM usa ansible.builtin.dnf)
      ansible.builtin.apt:
        deb: "https://files.example.org/contextindex/contextindex-agent-{{ version }}-linux-x64.deb"
    - name: Configurazione della macchina per tutti gli utenti
      ansible.builtin.copy:
        dest: /etc/contextindex-agent/agent.json
        mode: "0644"
        content: |
          { "server": "https://contextindex.example.org", "locked": true }
```

Puppet, Salt o Chef fanno lo stesso: la risorsa del pacchetto, poi il file `/etc/contextindex-agent/agent.json`. Anche nelle immagini
create senza systemd in esecuzione l'unità viene abilitata; si avvia al primo accesso.

## Risoluzione dei problemi {#troubleshooting}

| Sintomo | Cosa fare |
|---|---|
| macOS: *Impossibile aprire «contextindex-agent-….pkg»* | Apri il pacchetto con clic destro > **Apri**, oppure rimuovi il contrassegno di quarantena con `xattr` (vedi [macOS](#macos)). |
| macOS: il file di impostazioni non è stato recepito | Deve chiamarsi esattamente `contextindex-agent.json` e trovarsi accanto al pacchetto. Il log del programma di installazione indica il motivo: `grep contextindex-agent /var/log/install.log`. |
| L'agente non viene eseguito in background | macOS: `launchctl print gui/$(id -u)/local.contextindex.agent`. Linux: `systemctl --user status contextindex-agent.service` e `systemctl --global is-enabled contextindex-agent.service`. |
| Un'impostazione non ha effetto | `contextindex-agent configure` mostra ogni valore con la sua origine: una configurazione della macchina bloccata o un profilo MDM prevale sulle impostazioni proprie dell'utente. |
| Il dispositivo è ancora elencato dopo la disinstallazione | La rimozione del pacchetto mantiene la registrazione sul server. Revoca il dispositivo nella dashboard, oppure esegui `contextindex-agent logout` prima di disinstallare. |

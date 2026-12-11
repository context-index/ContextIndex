---
title: "Installazione su Linux"
description: "Installa ContextIndex dall'archivio di rilascio su Linux x64 o ARM64: pacchetti, download e verifica, un servizio systemd con un utente dedicato, un reverse proxy, driver GPU e la directory dei dati."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Questa pagina ti guida nell'installazione dell'archivio di rilascio su **Linux x64 o ARM64**: prima per uso personale, poi come **servizio systemd** per un server.
I comandi usano i nomi dei pacchetti di Debian e Ubuntu; nelle altre distribuzioni gli stessi pacchetti hanno nomi simili.

## Requisiti {#requirements}

| Pacchetto | Necessario per | Installazione |
|---|---|---|
| ICU | .NET (sempre) | Presente in quasi tutte le distribuzioni (`libicu*`) |
| `libgomp1` | La Chat IA locale (runtime OpenMP di llama.cpp) | `sudo apt install libgomp1` |
| `git` | Indicizzazione con supporto Git (facoltativo, consigliato) | `sudo apt install git` |
| `libvulkan1` e un driver GPU | Accelerazione GPU della Chat IA locale, **solo x64** (facoltativo) | `sudo apt install libvulkan1 mesa-vulkan-drivers` (AMD, Intel) oppure il driver NVIDIA |

Gli archivi sono compilati per distribuzioni basate su glibc. Alpine e le altre distribuzioni basate su musl non sono supportate dagli archivi
di rilascio (su queste distribuzioni usa l'[immagine Docker](./docker)). Su ARM64 la Chat IA locale viene eseguita solo sulla CPU.

```bash
sudo apt update
sudo apt install libgomp1 git
```

## Pacchetto di installazione (consigliato per un servizio) {#installer-package}

I pacchetti **deb** (Debian, Ubuntu) e **rpm** (Fedora, RHEL e distribuzioni compatibili) installano ContextIndex come servizio systemd in un solo passaggio.
Sono la scelta giusta per una macchina che offre ContextIndex in modo continuo. I passaggi da 1 a 3 qui sotto descrivono l'archivio.

| Pacchetto | Distribuzioni | Architetture |
|---|---|---|
| `contextindex-0.9.0-beta.3-linux-x64.deb`, `contextindex-0.9.0-beta.3-linux-arm64.deb` | Debian 12 e Ubuntu (testate) e compatibili | x86-64, ARM64 |
| `contextindex-0.9.0-beta.3-linux-x64.rpm`, `contextindex-0.9.0-beta.3-linux-arm64.rpm` | Fedora e AlmaLinux 9 (testate), RHEL 9 e compatibili | x86-64, ARM64 |

I pacchetti richiedono systemd e dichiarano le loro librerie come dipendenze (le installa il gestore di pacchetti); le librerie GPU sono solo
consigliate. **Limite:** su `linux-arm64` la chat IA locale richiede glibc 2.38 (le librerie llama.cpp); con una glibc più vecchia, come quella di
Debian 12 o di RHEL 9 e dei suoi derivati, a non caricarsi sono solo i modelli di chat locali e tutto il resto funziona.

1. Scarica il pacchetto per la tua distribuzione e architettura e `SHA256SUMS.txt` dalla pagina GitHub Releases del progetto e controlla
   il file ([Verificare un download](./verify-download)):

   ```bash
   sha256sum -c SHA256SUMS.txt --ignore-missing
   ```

2. Installalo con il gestore di pacchetti. Debian e Ubuntu:

   ```bash
   sudo apt install ./contextindex-0.9.0-beta.3-linux-x64.deb      # linux-arm64.deb on ARM64
   ```

   Fedora, RHEL e distribuzioni compatibili:

   ```bash
   sudo dnf install ./contextindex-0.9.0-beta.3-linux-x64.rpm      # linux-arm64.rpm on ARM64
   ```

3. Controlla il servizio e leggi nel journal il token di configurazione monouso di una nuova installazione:

   ```bash
   contextindex service status
   sudo journalctl -u contextindex -f
   ```

4. Apri **http://127.0.0.1:5184** e completa la [configurazione iniziale](../getting-started/first-run-setup).

| Cosa | Dove |
|---|---|
| Il programma | `/opt/contextindex` (il contenuto dell'archivio) |
| La CLI | `/usr/bin/contextindex` |
| Il servizio | `contextindex.service`, eseguito dall'utente di sistema `contextindex`, creato e avviato da `contextindex service install`; parte all'avvio |
| La directory dei dati | `/var/lib/contextindex` (modalità `0700`), non `~/.local/share/contextindex` |
| Il log e il token di configurazione | `journalctl -u contextindex` |

Senza systemd in esecuzione (per esempio durante la creazione di un'immagine container) il pacchetto installa solo i file e indica come avviare
l'host web o eseguire più tardi `sudo contextindex service install`. L'unità, il suo rafforzamento e l'accesso alla GPU sono gli stessi di
[Installare come server](#3-install-as-a-server-systemd-system-service) e di
[Esecuzione come servizio](../administration/running-as-a-service.md#linux-systemd).

**Aggiornamento:** installa il pacchetto della nuova versione con lo stesso comando; i file vengono sostituiti e il servizio si riavvia (un servizio
che hai fermato o disattivato resta tale su Debian e Ubuntu). [Aggiornamento](./upgrading#installer-packages) descrive i passaggi.

**Rimozione:**

```bash
sudo apt remove contextindex      # Debian, Ubuntu
sudo dnf remove contextindex      # Fedora, RHEL and compatible
```

In questo modo vengono fermati e rimossi il servizio e il programma. L'utente di sistema `contextindex` e la directory dei dati `/var/lib/contextindex` vengono
sempre mantenuti, anche con `apt purge`: eliminali tu stesso se non ti servono più ([Disinstallazione](./uninstall)).

## 1. Scarica e verifica {#1-download-and-verify}

Scarica `contextindex-<version>-linux-x64.tar.gz` (oppure `linux-arm64`) e `SHA256SUMS.txt` dalla pagina GitHub Releases del progetto, poi esegui:

```bash
sha256sum -c SHA256SUMS.txt --ignore-missing
# contextindex-<version>-linux-x64.tar.gz: OK
gh attestation verify contextindex-<version>-linux-x64.tar.gz --repo context-index/ContextIndex   # optional: build provenance
```

Consigliato: verifica la firma di `SHA256SUMS.txt` con cosign ([Verifica di un download](./verify-download#signature)).

## 2. Installa per uso personale {#2-install-for-your-own-use}

```bash
mkdir -p ~/.local/opt
tar -xzf contextindex-<version>-linux-x64.tar.gz -C ~/.local/opt
~/.local/opt/contextindex-<version>-linux-x64/web/ContextIndex.Web
```

Il log mostra la directory dei dati e l'indirizzo:

```text
info: ContextIndex.Startup[0]
      ContextIndex data directory: /home/<you>/.local/share/contextindex; database: Sqlite (default); deployment mode: Local
info: Microsoft.Hosting.Lifetime[14]
      Now listening on: http://127.0.0.1:5184
```

Apri **http://127.0.0.1:5184** e completa la [configurazione iniziale](../getting-started/first-run-setup). <kbd>Ctrl</kbd>+<kbd>C</kbd>
arresta ContextIndex.

Aggiungi la CLI al tuo `PATH`, per gli agenti di programmazione e il terminale:

```bash
ln -sf ~/.local/opt/contextindex-<version>-linux-x64/cli/contextindex ~/.local/bin/contextindex
contextindex info
```

`~/.local/bin` non è nel `PATH`, un link per tutti gli account, *command not found*: [Installare la CLI](../cli/install.md#linux).

### Avvia all'accesso (servizio utente systemd) {#start-at-sign-in-systemd-user-service}

```ini title="~/.config/systemd/user/contextindex.service"
[Unit]
Description=ContextIndex (personal)

[Service]
ExecStart=%h/.local/opt/contextindex-<version>-linux-x64/web/ContextIndex.Web
WorkingDirectory=%h/.local/opt/contextindex-<version>-linux-x64/web
Restart=on-failure
TimeoutStopSec=30

[Install]
WantedBy=default.target
```

```bash
systemctl --user daemon-reload
systemctl --user enable --now contextindex
journalctl --user -u contextindex -f        # the log
```

Il servizio utente viene eseguito con il tuo account e la tua directory dei dati (`~/.local/share/contextindex`) e si arresta quando esci dalla sessione, a meno che
non sia abilitato il lingering (`loginctl enable-linger $USER`).

## 3. Installa come server (servizio di sistema systemd) {#3-install-as-a-server-systemd-system-service}

L'host web si integra con systemd (`Type=notify`: segnala quando è pronto e quando si arresta, e scrive nel journal con i livelli di priorità).
[`contextindex service install`](../cli/service.md) configura il servizio a partire dall'unità di esempio con misure di sicurezza rafforzate inclusa nell'archivio
(`contrib/systemd/contextindex.service`). Questa struttura mantiene separati il programma, i dati e la configurazione:

| Percorso | Contenuto |
|---|---|
| `/opt/contextindex/contextindex-<version>-linux-x64/` | Il programma, una cartella per versione |
| `/opt/contextindex/current` | Un collegamento simbolico alla versione in uso |
| `/var/lib/contextindex/` | La directory dei dati, di proprietà dell'utente del servizio (permessi `0700`) |
| `/etc/systemd/system/contextindex.service` | L'unità |
| `/etc/contextindex/contextindex.env` | Facoltativo: impostazioni contenenti segreti (variabili d'ambiente), leggibili solo da root |

```bash
# the program
sudo mkdir -p /opt/contextindex
sudo tar -xzf contextindex-<version>-linux-x64.tar.gz -C /opt/contextindex
sudo ln -sfn /opt/contextindex/contextindex-<version>-linux-x64 /opt/contextindex/current

# the service: user, GPU group, data directory, unit, enable and start
sudo /opt/contextindex/current/cli/contextindex service install --web /opt/contextindex/current/web/ContextIndex.Web
contextindex service status
sudo journalctl -u contextindex -f
```

`service install` crea l'utente di sistema `contextindex` (senza shell di accesso), lo aggiunge al gruppo `render` per la GPU, crea
`/var/lib/contextindex`, scrive l'unità con questi percorsi ed esegue `systemctl enable --now`. Senza `sudo` scrive l'unità nella
cartella corrente e mostra i comandi da eseguire. L'unità imposta esplicitamente la directory dei dati
(`Environment=ContextIndex__DataDirectory=/var/lib/contextindex`), riavvia l'host dopo un errore e ne rafforza la sicurezza
(`ProtectSystem=strict`, `ProtectHome=read-only`, nessuna capability, …) senza nascondere la GPU. Tutti i dettagli sull'unità, sulle misure di sicurezza,
sull'accesso alla GPU e sugli aggiornamenti: [Esecuzione come servizio](../administration/running-as-a-service.md#linux-systemd).

:::warning[Il servizio ha una propria directory dei dati]

Il servizio usa `/var/lib/contextindex`, non la cartella `~/.local/share/contextindex` del tuo account: il primo avvio corrisponde a una **nuova
installazione** con una propria configurazione iniziale. Per usare come servizio un'installazione che hai già creato, vedi
[Installazione esistente](../administration/running-as-a-service.md#existing-installation).

:::

Le ulteriori impostazioni vanno inserite nell'unità come righe `Environment=` (`sudo systemctl edit contextindex`), i segreti in un file di variabili d'ambiente
leggibile solo da root:

```bash
sudo install -d -m 0700 /etc/contextindex
sudo install -m 0600 /dev/null /etc/contextindex/contextindex.env
sudoedit /etc/contextindex/contextindex.env      # NAME=value lines, for example the PostgreSQL connection string
sudo systemctl edit contextindex                 # add: [Service] EnvironmentFile=/etc/contextindex/contextindex.env
sudo systemctl restart contextindex
```

Il servizio è in ascolto su `127.0.0.1:5184`; da un altro computer, usa un tunnel SSH (`ssh -L 5184:127.0.0.1:5184 server`) e apri
`http://127.0.0.1:5184` nel browser. Il token di configurazione per la configurazione iniziale si trova nel journal
(`sudo journalctl -u contextindex | grep 'setup token'`); per generarne uno nuovo:
`sudo -u contextindex /opt/contextindex/current/cli/contextindex setup-token --new --data /var/lib/contextindex`. In alternativa,
crea l'amministratore senza un browser:

```bash
sudo -u contextindex env CONTEXTINDEX_ADMIN_PASSWORD='<password>' \
  /opt/contextindex/current/cli/contextindex --data /var/lib/contextindex setup-admin admin
```

:::warning[Esegui la CLI come utente del servizio]

La CLI deve usare la stessa directory dei dati, lo stesso database e lo stesso portachiavi del servizio. Legge **solo le variabili
d'ambiente** (e `--data`), non `appsettings.json` né l'unità. Eseguila come utente del servizio con la directory dei dati del servizio (e
le variabili di `contextindex.env`, se usi questo file), ad esempio
`sudo -u contextindex /opt/contextindex/current/cli/contextindex --data /var/lib/contextindex info`.

:::

### Proteggi il portachiavi {#protect-the-key-ring}

Su Linux il portachiavi in `<data>/keys` (che cifra le password dei database salvate, la Connessione PostgreSQL di `database.json`, le chiavi OAuth
e i cookie di accesso) viene memorizzato **senza cifratura**, a meno che tu non fornisca un certificato a ContextIndex. ContextIndex imposta i permessi
della directory dei dati e di `keys/` su `0700`. Su un server, aggiungi un certificato PFX:

```bash
ContextIndex__DataProtection__CertificatePath=/etc/contextindex/dataprotection.pfx
ContextIndex__DataProtection__CertificatePassword=<password>
```

Conserva il certificato insieme ai backup: senza di esso, un portachiavi ripristinato non può essere letto.

### Un server per il team: modalità centralizzata dietro un reverse proxy {#a-team-server-central-mode-behind-a-reverse-proxy}

Per un team, ContextIndex viene eseguito in **modalità centralizzata** dietro un reverse proxy che termina HTTPS. Aggiungi a `contextindex.env` (oppure come
righe `Environment=` dell'unità):

```bash
ContextIndex__DeploymentMode=Central
ContextIndex__PublicBaseUrl=https://contextindex.example.org
ContextIndex__AllowedSourceRoots__0=/srv/sources
ContextIndex__TrustedProxies__0=127.0.0.1
ContextIndex__AllowInsecureHttp=true          # only because the proxy talks plain HTTP to ContextIndex on the same machine
AllowedHosts=contextindex.example.org
ASPNETCORE_URLS=http://127.0.0.1:5184
```

- La **modalità centralizzata** indicizza solo le cartelle all'interno di `AllowedSourceRoots` e rifiuta qualsiasi percorso locale finché non vengono configurate le cartelle radice. Colloca lì
  i repository e rendili leggibili dall'utente `contextindex`.
- Il **proxy** deve inoltrare le connessioni WebSocket (l'interfaccia web mantiene una connessione persistente). Un esempio con nginx:

```nginx
server {
    listen 443 ssl;
    server_name contextindex.example.org;
    # ssl_certificate ... ; ssl_certificate_key ... ;

    location / {
        proxy_pass http://127.0.0.1:5184;
        proxy_http_version 1.1;
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto $scheme;
        proxy_set_header Upgrade $http_upgrade;
        proxy_set_header Connection "upgrade";
        proxy_read_timeout 300s;
    }
}
```

Poi scegli PostgreSQL ([PostgreSQL con pgvector](./postgresql)), configura l'accesso Single Sign-On e i permessi dei progetti. I dettagli sulla
modalità centralizzata si trovano in [Modalità di distribuzione](../administration/deployment-modes) e [Rafforzamento della sicurezza](../administration/security-hardening).

## Repository Git di altri utenti {#git-repositories-of-other-users}

Git si rifiuta di operare in un repository di proprietà di un altro utente del sistema operativo (*proprietà dubbia*). Quando l'utente del servizio indicizza
repository di cui non è proprietario, l'indicizzazione con supporto Git non funziona per quei repository: una cartella della directory di lavoro viene quindi letta come un insieme di semplici file (senza branch,
commit o indicatori delle modifiche non sottoposte a commit), mentre l'indicizzazione di una cartella con la Modalità Git <span class="ci-ui" data-key="GitModeRef">Branch / tag / commit</span> non riesce. Puoi
rendere l'utente del servizio proprietario dei repository (o farglieli clonare) oppure, **solo per i repository attendibili**, impostare
`CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES=true` per il servizio (il controllo di proprietà di Git viene così disabilitato per ContextIndex).

## Accelerazione GPU {#gpu-acceleration}

NVIDIA Container Toolkit usa `compute,utility` per impostazione predefinita. In questo modo `nvidia-smi` può rilevare la GPU anche se mancano il driver Vulkan di NVIDIA e il suo manifesto (ICD). La chat locale e gli embedding WebGPU richiedono questo driver. Quando crei il contenitore, aggiungi `--gpus all -e NVIDIA_DRIVER_CAPABILITIES=compute,utility,graphics` a `docker run`. Su Kaggle o in un cluster Kubernetes che impone queste funzionalità, usa il pacchetto di accelerazione NVIDIA (CUDA) quando disponibile.

Su **Linux x64**, la Chat IA locale può usare GPU NVIDIA, AMD e Intel tramite Vulkan:

```bash
sudo apt install libvulkan1 mesa-vulkan-drivers vulkan-tools   # AMD and Intel (Mesa)
# NVIDIA: install the proprietary driver of your distribution (it includes its Vulkan driver), plus libvulkan1
vulkaninfo --summary                                            # lists the devices Vulkan sees
```

È necessaria una GPU compatibile con Vulkan 1.2 o versioni successive; i renderer software come llvmpipe non vengono usati. Un servizio di sistema deve poter accedere ai
nodi di dispositivo della GPU: l'utente del servizio deve appartenere al gruppo che ne è proprietario, di solito `render` (sui sistemi meno recenti: `video`); `service install` lo aggiunge.
L'unità non usa le impostazioni che nasconderebbero la GPU (`PrivateDevices=`, `ProtectClock=`, `DevicePolicy=`), vedi
[Accesso alla GPU](../administration/running-as-a-service.md#gpu-access). Su ARM64 la
chat viene eseguita sulla CPU. Vedi [La GPU non viene usata](../troubleshooting/gpu-not-used).

## File e cartelle {#files-and-folders}

| Percorso | Contenuto |
|---|---|
| Dove hai estratto l'archivio | Il programma |
| `~/.local/share/contextindex` (oppure `$XDG_DATA_HOME/contextindex`, oppure `ContextIndex__DataDirectory`) | La [directory dei dati](../administration/data-directory) |
| Il journal (`journalctl`) o il tuo terminale | Il log: ContextIndex lo scrive solo sulla console |

## Risoluzione dei problemi {#troubleshooting}

| Sintomo | Causa | Soluzione |
|---|---|---|
| `Couldn't find a valid ICU package installed on the system.` | ICU non è installato. | Installa il pacchetto ICU della tua distribuzione (`libicu*`). |
| La Chat IA non riesce a caricare un modello: *impossibile caricare il runtime nativo di llama.cpp su questa piattaforma* | `libgomp1` non è installato. | `sudo apt install libgomp1`, riavvia ContextIndex. |
| *indirizzo già in uso* | La porta 5184 è occupata. | Arresta l'altro processo oppure imposta `ASPNETCORE_URLS=http://127.0.0.1:<port>`. |
| L'utente del servizio non riesce a leggere una cartella sorgente | Permessi dei file. | Concedi all'utente `contextindex` l'accesso in lettura (e il permesso di esecuzione sulle cartelle), oppure aggiungilo al gruppo proprietario. |
| La modalità di monitoraggio non reagisce alle modifiche nei repository di grandi dimensioni | Sono stati raggiunti i limiti inotify del kernel. La pagina del progetto mostra un avviso, gli amministratori ricevono la notifica `indexing.watch_failed` e il messaggio indica `fs.inotify.max_user_watches` e `fs.inotify.max_user_instances`. | Aumenta i due limiti (`sysctl`, vedi [La modalità di monitoraggio si è arrestata](../troubleshooting/indexing-problems#watch-failed)), oppure usa la modalità *Intervallo*. |
| Il servizio si avvia con un'installazione vuota | Usa la propria directory dei dati, `/var/lib/contextindex`, non quella del tuo account. | Vedi [Installazione esistente](../administration/running-as-a-service.md#existing-installation). |
| Tutti devono accedere di nuovo dopo un ripristino o uno spostamento | Il portachiavi manca o è stato sostituito. | Ripristina `keys/` insieme ai database (e al certificato, se ne usi uno). |

Per saperne di più: [Risoluzione dei problemi](../troubleshooting/).

## Pagine correlate {#related-pages}

- [Docker e Docker Compose](./docker)
- [Aggiornamento](./upgrading), [Backup e ripristino](./backup-and-restore), [Disinstallazione](./uninstall)
- [Modalità di distribuzione](../administration/deployment-modes)

---
title: La directory dei dati
description: Dove ContextIndex conserva database, modelli, chiavi, plugin e log, cosa contiene ogni file e cartella, come spostare la directory, quali permessi richiede e di cosa eseguire il backup.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

La **directory dei dati** contiene tutto ciò che ContextIndex salva su disco: il database di gestione (con SQLite), i database di progetto,
i modelli scaricati, il portachiavi che crittografa i segreti archiviati, i plugin, i mirror Git e i backup. La cartella del programma contiene solo il
programma; puoi sostituirla durante un aggiornamento senza toccare i tuoi dati.

Gli amministratori possono vedere il percorso nelle pagine [Diagnostica](./diagnostics) e [Database](./database).

## Dove si trova {#where-it-is}

ContextIndex usa il primo valore impostato tra i seguenti:

1. la chiave di configurazione `ContextIndex:DataDirectory` (variabile d'ambiente `ContextIndex__DataDirectory`; la CLI accetta anche
   `--data <folder>`);
2. la variabile d'ambiente `CONTEXTINDEX_DATA`;
3. il percorso predefinito del sistema operativo:

| Sistema | Percorso predefinito |
|---|---|
| Windows | `%LOCALAPPDATA%\ContextIndex` (ad esempio `C:\Users\<you>\AppData\Local\ContextIndex`) |
| macOS | `~/Library/Application Support/ContextIndex` |
| Linux | `$XDG_DATA_HOME/contextindex`, oppure `~/.local/share/contextindex` se `XDG_DATA_HOME` non è impostata |
| Immagine Docker | `/data` (`ContextIndex__DataDirectory=/data`, un volume) |

Le variabili d'ambiente presenti in un percorso configurato vengono espanse (`%ProgramData%\ContextIndex`). La cartella viene creata se non esiste.

:::warning[Un servizio ha una propria directory dei dati]

Il percorso predefinito è una cartella dell'**account** che esegue il processo. Un servizio Windows (*LocalService*) o un servizio systemd (l'utente
`contextindex`) viene eseguito con un account diverso dal tuo, quindi, senza una configurazione esplicita, avvierebbe una nuova installazione vuota nella
cartella di quell'account. Per questo `contextindex service install` e gli esempi impostano esplicitamente la directory dei dati:
`%ProgramData%\ContextIndex` su Windows, `/var/lib/contextindex` su Linux. Un servizio senza una directory dei dati configurata registra un avviso
a ogni avvio. Per usare come servizio l'installazione che hai creato in modalità interattiva, consulta
[Esecuzione come servizio](./running-as-a-service.md#data-directory-of-a-service).

:::

:::warning[Un'unica directory dei dati per il server web, la CLI e il server MCP]

Lo strumento da riga di comando e un server MCP avviato da un client IA (`contextindex mcp`) leggono solo le variabili d'ambiente, non
`appsettings.json`. Quando sposti la directory dei dati, imposta `ContextIndex__DataDirectory` o `CONTEXTINDEX_DATA` come variabile
d'ambiente per l'utente o per l'account del servizio, in modo che tutti usino gli stessi dati. Una CLI con una directory dei dati diversa vedrebbe
un'installazione vuota.

:::

## Cosa contiene {#what-is-in-it}

| File o cartella | Contenuto |
|---|---|
| `contextindex.db` (con `-wal` e `-shm`) | Il database di gestione SQLite: utenti, progetti, impostazioni, esecuzioni di indicizzazione, registro di audit, dati di monitoraggio, conversazioni di chat. Non viene usato quando il database di gestione è PostgreSQL. |
| `contextindex.db.schema.lock` | Mantenuto bloccato mentre un processo verifica o aggiorna lo schema, per impedire che due processi lo aggiornino contemporaneamente. |
| `database.json` | Il database scelto durante la configurazione iniziale o nella pagina [Database](./database) (la connessione PostgreSQL crittografata con il portachiavi). La configurazione (`ContextIndex:Database:*`) ha la precedenza su questo file. |
| `setup-connector.json` | Presente solo tra la configurazione iniziale e il riavvio: la connessione PostgreSQL per i database di progetto, crittografata e in attesa di essere salvata. |
| `projects/` | Un database SQLite per progetto (`ContextIndex:Storage:SqliteDirectory` ne cambia la posizione). I progetti che usano PostgreSQL hanno invece il proprio database sul server. |
| `models/` | I modelli di embedding, una cartella per modello (`model.onnx`, `tokenizer.json`, …). |
| `chat-models/` | I modelli di chat locali (file GGUF), i risultati del test automatico della GPU (`.gpu-selftest.json`) e i kernel CUDA compilati una sola volta con il pacchetto di accelerazione NVIDIA (`.cuda-cache/`); `ContextIndex:Chat:ModelsDirectory` ne cambia la posizione. |
| `chat-attachments/` | Immagini e file allegati alle domande della chat, una cartella per conversazione, eliminata con la conversazione; `ContextIndex:Chat:AttachmentsDirectory` ne cambia la posizione. |
| `keys/` | Il portachiavi di Data Protection e le chiavi di firma e crittografia OAuth generate. **Contenuto segreto.** |
| `certificates/` | Certificati radice a cui le connessioni ai database possono fare riferimento tramite il nome del file ([Connessioni ai database](./database-connections), TLS). |
| `plugins/` | Plugin installati (`ContextIndex:Plugins:Directory` ne cambia la posizione); `plugin-native/` contiene le loro librerie native. |
| `plugin-data/` | Valori protetti dei plugin (per esempio l’orologio delle licenze), una cartella per plugin. |
| `git-mirrors/` | Cloni dei repository Git remoti letti dai progetti. |
| `locks/` | Un file di blocco per progetto durante l'indicizzazione, per impedire che due processi indicizzino lo stesso progetto contemporaneamente. Il sistema operativo rilascia il blocco quando un processo termina. |
| `backups/` | Backup verificati (`contextindex backup` e prima di ogni aggiornamento dello schema SQLite). **Contengono il portachiavi.** `ContextIndex:Database:Migrations:BackupDirectory` ne cambia la posizione. |
| `updates/` | Download verificati del controllo degli aggiornamenti (`ContextIndex:Updates:DownloadDirectory`). |
| `logs/` | L'[archivio dei log](./logs#the-log-store-on-disk): il log dell'applicazione in file `contextindex-yyyyMMdd-NNN.jsonl` (i file meno recenti vengono compressi in `.jsonl.gz`) e il log di sicurezza in `logs/security/`. I log vengono conservati per sempre, salvo se si impostano dei limiti; puoi scegliere un'altra cartella o una condivisione nella pagina [Osservabilità](./observability#local-log-store). |
| `setup-token.json` | Presente solo finché non esiste il primo amministratore: l'hash e la validità del token di configurazione monouso della [configurazione iniziale](../getting-started/first-run-setup) (mai il token stesso; leggibile solo dal proprietario). Viene eliminato al termine della configurazione. |
| `contextindex.running` | Presente mentre il server web è in esecuzione. Se è ancora presente all'avvio successivo, significa che l'esecuzione precedente non è terminata correttamente (arresto anomalo, interruzione di corrente, processo terminato forzatamente) e gli amministratori ricevono una notifica. |

## Il portachiavi {#the-key-ring}

I segreti archiviati (le password PostgreSQL di `database.json` e di Connessioni ai database, i segreti dei canali di notifica, i segreti
dei plugin, le chiavi OAuth) vengono crittografati con ASP.NET Core Data Protection. Le relative chiavi si trovano in `keys/`:

- **Windows**: le chiavi stesse vengono crittografate con DPAPI per l'account che esegue ContextIndex. Solo quell'account Windows può
  leggerle, quindi esegui la CLI (`contextindex backup`, `migrate`, `index`) con lo stesso account del servizio.
- **Linux e macOS**: senza un certificato, le chiavi vengono archiviate senza crittografia e protette dai permessi della cartella. Configura un certificato PFX
  con `ContextIndex:DataProtection:CertificatePath` e `…:CertificatePassword` per crittografarle.
- **Con un certificato** (qualsiasi sistema): le chiavi vengono crittografate con il certificato; conserva il certificato e la relativa password al di fuori della directory
  dei dati.

Senza il portachiavi non è possibile leggere i segreti crittografati: dopo il ripristino di un database dovresti reinserire tutte le password PostgreSQL e tutti i
segreti dei canali. Esegui il backup di `keys/` insieme ai database e non copiarlo mai in una posizione accessibile ad altri.

## Permessi {#permissions}

Sui sistemi diversi da Windows, ContextIndex rende la directory dei dati e `keys/` accessibili solo al rispettivo proprietario (modalità `0700`) quando le crea o
le apre; una cartella di cui il processo non è proprietario (un volume montato) mantiene i permessi assegnati dall'operatore. Su Windows la cartella
predefinita eredita i permessi di `%LOCALAPPDATA%` (solo l'utente); un account di servizio richiede una directory dei dati su cui
abbia il controllo completo. `contextindex service install` crea `%ProgramData%\ContextIndex` consentendo l'accesso solo a SYSTEM, Administrators e
all'account del servizio.

Le cartelle sorgente dei progetti non possono mai trovarsi all'interno della directory dei dati: una cartella in questa posizione viene rifiutata.

## Spostare la directory dei dati {#moving-the-data-directory}

1. Arresta ContextIndex (il server web e qualsiasi server MCP avviato da un client IA).
2. Esegui un backup: `contextindex backup` (oppure copia la cartella mentre tutti i processi sono arrestati).
3. Sposta l'intera cartella, inclusa `keys/`, nella nuova posizione.
4. Imposta `ContextIndex__DataDirectory` (o `CONTEXTINDEX_DATA`) sul nuovo percorso per l'account che esegue ContextIndex e per gli utenti
   che eseguono la CLI.
5. Avvia ContextIndex e controlla il percorso nella pagina [Diagnostica](./diagnostics).

Su Windows il portachiavi protetto da DPAPI può essere letto solo dallo stesso account Windows: spostalo mantenendo lo stesso account oppure configura prima un
certificato.

## Backup {#backups}

`contextindex backup` scrive una copia coerente e verificata del database di gestione SQLite, facoltativamente dei database di progetto SQLite
(senza `--management-only`), del portachiavi e di `database.json` in `backups/` (o in `--output <dir>`); `contextindex backup verify
<dir>` verifica nuovamente un backup. Un backup viene scritto come `<name>.partial` e rinominato solo dopo la verifica, così un backup interrotto non viene mai
scambiato per uno completo. ContextIndex non copia mai i database PostgreSQL (il file `manifest.json` del backup lo indica): eseguine il backup
con `pg_dump` o con le funzioni di backup del tuo servizio di database. Modelli e mirror Git non richiedono backup: vengono scaricati e clonati di nuovo.
I file di log (`logs/` o la cartella impostata nella pagina [Osservabilità](./observability#local-log-store)) non sono inclusi in `contextindex backup`:
includi quella cartella nei tuoi backup dei file quando i log devono essere conservati, ad esempio per il log di sicurezza.
Consulta [Backup e ripristino](../installation/backup-and-restore).

## Spazio su disco {#disk-space}

Le parti che occupano più spazio sono i database di progetto (l'indice e i vettori crescono con le sorgenti indicizzate), `chat-models/` (da 0,5 GB a decine di GB per
modello) e `models/` (da circa 0,1 a 2,3 GB per modello di embedding). `logs/` cresce con la quantità di log e, per impostazione predefinita, non viene mai ridotta:
tienila sotto controllo nella pagina [Osservabilità](./observability#the-status-cards), che avvisa anche quando lo spazio disponibile sul volume che la ospita è in esaurimento. La pagina [Impostazioni di monitoraggio](./monitoring) stima la crescita dei
dati di monitoraggio e di audit, e un avviso segnala quando il volume della directory dei dati esaurisce lo spazio libero.

## Pagine correlate {#related-pages}

- [Riferimento della configurazione](./configuration-reference): tutte le chiavi che cambiano la posizione di una parte della directory dei dati.
- [Esecuzione come servizio](./running-as-a-service.md): la directory dei dati di un servizio Windows o systemd.
- [Rafforzamento della sicurezza](./security-hardening).
- [Backup e ripristino](../installation/backup-and-restore).

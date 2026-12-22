---
title: "Requisiti di sistema"
description: "Sistemi operativi, processore, memoria e disco per l'indicizzazione e i modelli IA locali, accelerazione GPU e database opzionali, con dati misurati."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

ContextIndex funziona su un normale computer da sviluppatore. Serve solo il programma: nessuna installazione di .NET (gli archivi di rilascio
includono il runtime), nessun server di database, nessuna GPU, nessun Docker e nessun servizio cloud. Questa pagina elenca i requisiti di ogni componente, con
i dati misurati durante lo sviluppo.

## Panoramica {#at-a-glance}

| | Minimo | Consigliato |
|---|---|---|
| Sistema operativo | Windows x64 o ARM64, Linux x64 o ARM64, macOS su Apple Silicon (vedi [sotto](#operating-systems)) | Windows 10/11 x64 o una distribuzione Linux x64 recente |
| Processore | Qualsiasi processore x64 o ARM64 | 8 core o più per repository di grandi dimensioni e la chat IA locale |
| Memoria (RAM) | 4 GB per indicizzazione e ricerca | 16 GB con la chat IA locale (modelli 4B) |
| Disco | Circa 1 GB per il programma, il modello di embedding predefinito e progetti di piccole dimensioni | Diversi GB per ogni repository di grandi dimensioni, più i modelli di chat (da 0,5 a 5 GB ciascuno) |
| GPU | Nessuna | Una GPU con Vulkan 1.2 e un driver aggiornato rende la chat IA locale da 5 a 6 volte più veloce |
| Database | Nessuno (SQLite è integrato) | PostgreSQL 13 o successivo con pgvector per server di team e progetti molto grandi ||
| Browser | Un browser aggiornato | – |

## Sistemi operativi {#operating-systems}

| Piattaforma | Archivio di rilascio | Stato |
|---|---|---|
| Windows x64 | `win-x64` (`.zip`) | Verificato: compilazione e suite di test complete |
| Linux x64 (glibc) | `linux-x64` (`.tar.gz`) | Verificato su Ubuntu 26.04 |
| Linux ARM64 | `linux-arm64` (`.tar.gz`) | Compilato e testato nell'integrazione continua |
| macOS su Apple Silicon | `osx-arm64` (`.tar.gz`) | Compilato e testato nell'integrazione continua |
| Windows ARM64 | `win-arm64` (`.zip`) | Compilato, installato e avviato nell'integrazione continua (Windows 11 su ARM); [limiti](#windows-arm64-and-intel-macs) |
| macOS su Intel | Nessuno: solo l'[agente client](../installation/client-agent.md) (`osx-x64`) | Il server non funziona sui Mac Intel; [perché](#windows-arm64-and-intel-macs) |
| Docker | Immagine per `linux/amd64` e `linux/arm64` | Compilato e testato nell'integrazione continua |

Per Linux con musl (come Alpine) non è disponibile un archivio di rilascio. Puoi compilarlo dai sorgenti con `dotnet publish -r <runtime>` e l'SDK
.NET 11; non è testato.

### Windows ARM64 e Mac Intel {#windows-arm64-and-intel-macs}

| | Windows ARM64 (`win-arm64`) | macOS su Intel (`osx-x64`) |
|---|---|---|
| Server e CLI | Sì: archivio, MSI e CLI come strumento .NET | No |
| Embedding (ONNX) | GPU tramite DirectML, come su Windows x64, oppure la CPU | - |
| Chat IA locale (llama.cpp) | Solo CPU: llama.cpp non ha una build Vulkan per ARM64 | - |
| Agente client | Archivio, MSI e strumento .NET | Archivio, pkg e strumento .NET |

**Windows ARM64** offre tutte le funzionalità: indicizzazione, ricerca, strumenti MCP, embedding e chat IA locale. Solo la chat IA locale viene
eseguita sulla CPU. La dashboard lo indica: in **IA → Modelli IA locali**, lo stato della GPU mostra che l'accelerazione GPU non è disponibile su
questo sistema e che i modelli vengono eseguiti sulla CPU. Windows su ARM esegue anche l'archivio `win-x64` tramite emulazione; l'archivio nativo
`win-arm64` è più veloce e usa meno memoria.

I **Mac Intel** ricevono solo l'agente client. ONNX Runtime, che calcola gli embedding, non ha una build per Mac Intel successiva alla versione 1.23.2, e
ContextIndex non distribuisce una versione vecchia di ONNX Runtime priva di aggiornamenti di sicurezza. L'agente non ha bisogno di ONNX Runtime: si limita
a caricare i file, e l'indicizzazione la esegue il server. Esegui il server su un altro computer (Windows, Linux, un Mac con Apple Silicon o Docker) e collega
il Mac Intel con l'[agente client](../installation/client-agent.md).

Gli archivi di rilascio sono **autonomi**: contengono il runtime .NET 11. Una compilazione dai sorgenti non autonoma richiede
il runtime ASP.NET Core 11 sulla macchina. Anche la [CLI come strumento .NET](../cli/index.md#net-tool) dipende dal framework:
richiede l'SDK .NET 11 (che include i runtime .NET 11 e ASP.NET Core 11 su cui viene eseguita) ed è disponibile per `win-x64`, `win-arm64`,
`linux-x64`, `linux-arm64` e `osx-arm64`.

Su Linux vengono usate alcune librerie di sistema:

| Libreria | Necessaria per | Pacchetto (Debian/Ubuntu) |
|---|---|---|
| ICU | Globalizzazione di .NET (sempre) | `libicu*` (installato su quasi tutte le distribuzioni) |
| Runtime OpenMP | Chat IA locale (opzionale) | `libgomp1` |
| Loader Vulkan e un driver GPU | Accelerazione GPU della chat IA locale (opzionale) | `libvulkan1` e Mesa o il driver NVIDIA |
| Git | Indicizzazione con supporto Git: branch, commit, modifiche senza commit, ref Git e mirror remoti (opzionale, consigliato) | `git` |

Git è opzionale anche su Windows e macOS. Senza Git, le cartelle vengono lette come semplici cartelle: la pagina mostra
<span class="ci-ui" data-key="GitNotAvailableHint">Installare Git e renderlo disponibile nel PATH per indicizzare i ref Git e mostrare le informazioni sul repository.</span>

## Processore {#processor}

Non è richiesto un set minimo di istruzioni. All'avvio, il runtime IA locale seleziona la variante più veloce per la CPU (AVX-512, AVX2, AVX o nessuna su x64;
ARM64 ha una propria compilazione).

Come viene usato il processore:

- **Indicizzazione**: usa al massimo una quota dei thread del processore, per impostazione predefinita il **50 %** (impostazione <span class="ci-ui" data-key="IndexingMaxCpuPercent">Limite CPU per l'indicizzazione</span>
  in Amministrazione → Impostazioni, dal 10 al 100 %). Ricerca, chat e interfaccia non sono soggette a limiti, quindi la macchina rimane
  reattiva durante l'indicizzazione di un repository di grandi dimensioni.
- **Embedding** (calcolo dei vettori per la ricerca semantica): è limitato dalle prestazioni della CPU ed esegue un worker per core fisico entro tale limite.
- **La chat IA locale** usa per impostazione predefinita metà dei processori logici quando sono più di 4 (impostazione *Thread*).
- **Inattivo**: l'host web usa circa l'1 % della CPU.

## Memoria {#memory}

### Indicizzazione e ricerca {#indexing-and-search}

Misurazioni con un repository di grandi dimensioni (dotnet/efcore: 6.386 file, 5.530 indicizzati; SQLite; AMD Ryzen AI 9 HX 370 con 12 core):

| Operazione | Tempo | Picco di memoria del processo |
|---|---|---|
| Indicizzazione completa, senza un modello di embedding | Da 180 a 220 s | 2,0 GB |
| Esecuzione incrementale, nessuna modifica | Da 11 a 13 s | 0,36 GB |
| Esecuzione incrementale, 10 file C# modificati | 18 s | 1,2 GB |
| Embedding con il modello predefinito (multilingual-e5-small int8) sulla CPU | ≈ 56 chunk/s | 0,8 GB |

Come punto di partenza per un server: **2 vCPU e 4 GB di RAM** per decine di migliaia di documenti e circa 20 utenti simultanei. Si tratta di una
stima, non di una misurazione su quella scala; misura le prestazioni con le tue sorgenti prima di dimensionare un server di team.

Con SQLite, i vettori di un progetto vengono caricati in memoria alla prima ricerca semantica: occupano circa un quarto dello spazio che richiederebbero in formato float (int8),
ad esempio ≈ 90 MB per 117.000 vettori a 768 dimensioni. Vengono liberati dopo 15 minuti senza ricerche semantiche, o dopo un
minuto in caso di memoria insufficiente. Per progetti molto grandi è preferibile [PostgreSQL con pgvector](../installation/postgresql), che mantiene i
vettori nel database.

### Chat IA locale (opzionale) {#local-ai-chat-optional}

Un modello linguistico richiede memoria per il proprio file e per la cache del contesto, **in aggiunta a** quella di ContextIndex. Le stime con il contesto predefinito di
8.192 token:

| Modello (catalogo) | Parametri | Download | Memoria con contesto di 8k |
|---|---|---|---|
| Qwen2.5 0.5B Instruct Q4_K_M | 0,5 B | 0,46 GB | ≈ 1,0 GB |
| IBM Granite 3.3 2B Instruct Q4_K_M | 2,5 B | 1,44 GB | ≈ 2,5 GB |
| Qwen3-VL 2B Instruct Q4_K_M | 2 B | 1,45 GB | ≈ 2,8 GB |
| Qwen3 1.7B Q8_0 | 1,7 B | 1,71 GB | ≈ 3,0 GB |
| IBM Granite 4.0 Micro Q4_K_M | 3 B | 1,96 GB | ≈ 3,0 GB |
| Gemma 3 4B Instruct Q4_K_M | 3,9 B | 2,32 GB | ≈ 3,1 GB |
| Phi-4-mini Instruct Q4_K_M | 3,8 B | 2,32 GB | ≈ 3,8 GB |
| Qwen3 4B Q4_K_M (consigliato) | 4,0 B | 2,33 GB | ≈ 3,9 GB |
| Qwen3 8B Q4_K_M | 8,2 B | 4,68 GB | ≈ 6,2 GB |
| Qwen3-VL 8B Instruct Q4_K_M | 8 B | 5,38 GB | ≈ 6,9 GB |

- **16 GB di RAM** sono un minimo adeguato per usare i modelli 4B insieme a ContextIndex; Qwen3 8B richiede almeno 16 GB.
- Ogni chat parallela aggiuntiva di un modello richiede un'altra cache del contesto (ad esempio 0,75 GB per Qwen3 1.7B a 8.192 token).
- ContextIndex controlla la memoria prima di caricare un modello. Per impostazione predefinita, i modelli caricati possono usare il **75 %** della memoria (impostazione <span class="ci-ui" data-key="AiRtBudget">Budget di memoria per i modelli</span>,
  dal 20 al 95 %); vengono caricati al massimo 2 modelli contemporaneamente. In un container viene considerato il limite di memoria
  del container, non la memoria dell'host.
- Il catalogo dei modelli contrassegna ogni modello con <span class="ci-ui" data-key="AiFits">Adatto a questa macchina</span>, <span class="ci-ui" data-key="AiTight">Memoria al limite</span>
  (oltre il 75 % della memoria disponibile) o <span class="ci-ui" data-key="AiTooLarge">Troppo grande per questa macchina</span>.

## GPU (opzionale) {#gpu-optional}

Una GPU **non è mai necessaria**. ContextIndex la usa in due ambiti:

| Componente | Supporto GPU | Senza GPU |
|---|---|---|
| **Chat IA locale** (llama.cpp) | Windows x64, Linux x64 · Vulkan / macOS (Apple Silicon) · Metal. [Supporto GPU per sistema operativo](../plugins/gpu-support.mdx) | CPU |
| **Embedding** (ONNX) | Windows (x64 e ARM64) · DirectML / macOS (Apple Silicon) · CoreML / Linux (glibc) · WebGPU (Vulkan). [Supporto GPU per sistema operativo](../plugins/gpu-support.mdx) | CPU |

Misurazioni con un portatile di riferimento (AMD Ryzen AI 9 HX 370, 32 GB, NVIDIA GeForce RTX 5080 Laptop GPU con 16 GB):

| Modello | Generazione sulla CPU | Generazione sulla GPU | Memoria video |
|---|---|---|---|
| Qwen3 1.7B Q8_0 | Da 25 a 28 token/s | Da 144 a 156 token/s | 2,5 GB |
| Qwen3 4B Q4_K_M | Da 21 a 23 token/s | 116 token/s | 3,3 GB |
| Qwen3 8B Q4_K_M | Da 12 a 13 token/s | Da 61 a 63 token/s | 5,4 GB |

- **Le GPU integrate** condividono la memoria di sistema. Vengono usate solo quando non è disponibile una GPU dedicata utilizzabile, o quando le scegli tu, e solo
  se un breve test automatico mostra che raggiungono almeno il 90 % della velocità della CPU. Alcune GPU integrate sono più lente della CPU o non funzionano con il proprio
  driver; in questi casi ContextIndex continua a usare la CPU e ne indica il motivo.
- **Le GPU di piccole dimensioni** (da 2 a 4 GB) eseguono parte di un modello quando almeno metà dei suoi layer può essere caricata nella memoria video libera.
- La prima risposta dopo l'installazione di ContextIndex o di un nuovo driver è più lenta, una sola volta (circa 13 s misurati), mentre il driver compila i propri
  shader.

Se la GPU non viene usata pur essendo installata, consulta [La GPU non viene usata](../troubleshooting/gpu-not-used).

## Disco {#disk}

| Elemento | Dimensioni |
|---|---|
| Il programma (archivio di rilascio, estratto) | Applicazione .NET autonoma con le librerie native della propria piattaforma. Il runtime IA locale aggiunge da 6 MB (macOS ARM64) a 30 MB (Linux x64); il backend GPU Vulkan aggiunge 52 MB (Windows x64) o 55 MB (Linux x64). |
| Modello di embedding predefinito (multilingual-e5-small, int8) | Circa 135 MB da scaricare |
| Altri modelli di embedding del catalogo | Da 217 MB (EmbeddingGemma 300M) a 2,4 GB (Qwen3-Embedding 0.6B) |
| Modelli di chat | Da 0,46 GB a 4,68 GB ciascuno (vedi la tabella sopra) |
| Indice di un progetto | Dipende dalle sorgenti e dal modello di embedding. Misurazioni: dotnet/efcore con 5.530 documenti e 72.340 chunk (vettori a 384 dimensioni) = database SQLite di **853 MB**; un progetto con 16.000 documenti e 117.000 chunk (vettori a 768 dimensioni) = **1,4 GB** |
| Backup | Un backup prima di ogni aggiornamento del database e a ogni esecuzione di `contextindex backup`: una copia completa dei database SQLite. I backup non vengono mai eliminati automaticamente. |

Tutto viene memorizzato nella [directory dei dati](../administration/data-directory). Assicurati che l'unità che la ospita abbia spazio per gli indici, i
modelli e almeno un'altra copia dei database: un aggiornamento non viene eseguito senza un backup verificato e il messaggio indica quanto
spazio manca.

## Database {#databases}

| | SQLite (predefinito) | PostgreSQL con pgvector |
|---|---|---|
| Installazione | Nessuna: integrato | PostgreSQL **13 o successivo** con l'estensione **pgvector** |
| Ruolo | – | Un ruolo con **CREATEDB** (ogni progetto ha il proprio database) |
| Adatto a | Una sola macchina; progetti fino a circa 50.000 chunk o 1 GB per database di progetto | Server di team, molti utenti, progetti molto grandi ||

ContextIndex consiglia PostgreSQL quando un progetto SQLite supera i 50.000 chunk o 1 GB (lo mostra nella pagina del progetto e
invia una notifica agli amministratori una sola volta). Consulta [SQLite](../installation/sqlite) e [PostgreSQL con pgvector](../installation/postgresql).

## Rete {#network}

- **La modalità locale** (predefinita) è in ascolto solo su `127.0.0.1:5184`: nulla è raggiungibile da altri computer e non serve alcuna regola del
  firewall.
- **Un server di team** viene eseguito in modalità centralizzata dietro un reverse proxy con HTTPS. L'interfaccia web mantiene una connessione persistente (WebSocket);
  il proxy deve consentire l'upgrade delle connessioni a WebSocket.
- **I download** dei modelli richiedono l'accesso HTTPS a `huggingface.co` e alla sua CDN (`*.hf.co`), oppure a un mirror configurato da un amministratore.
  Puoi anche copiare manualmente i modelli sulle macchine senza accesso a Internet.

## Pagine correlate {#related-pages}

- [Avvio rapido](./quick-start)
- [Installazione](../installation/)
- [Modelli IA locali](../user-guide/local-ai-models)
- [La GPU non viene usata](../troubleshooting/gpu-not-used)

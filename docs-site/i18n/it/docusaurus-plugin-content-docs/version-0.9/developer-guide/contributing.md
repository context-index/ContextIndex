---
title: "Contributi e rilasci"
description: "La licenza e l'Accordo di cessione dei diritti d'autore del collaboratore, il controllo CCA, il flusso di lavoro con branch e pull request, le linee guida per il codice, la gestione delle versioni, la pipeline Release con beta, promozione e hotfix, le note di rilascio e la configurazione iniziale del repository."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Questa pagina è rivolta a chiunque modifichi ContextIndex e ai manutentori che ne pubblicano i rilasci. I testi vincolanti si trovano nel repository:
[`CONTRIBUTING.md`](https://github.com/context-index/ContextIndex/blob/main/CONTRIBUTING.md),
[`LICENSE.md`](https://github.com/context-index/ContextIndex/blob/main/LICENSE.md) (CISAL 1.1) e
[`CONTRIBUTOR_ASSIGNMENT.md`](https://github.com/context-index/ContextIndex/blob/main/CONTRIBUTOR_ASSIGNMENT.md) (CCA 1.1). In caso di divergenze tra questa
pagina e tali file, prevalgono i file.

## Licenza e accordo per i collaboratori {#license-and-contributor-agreement}

ContextIndex Core è distribuito con la **ContextIndex Source Available License (CISAL) 1.1**. È una licenza a sorgente disponibile, **non**
approvata dall'OSI. Leggi `LICENSE.md` prima di contribuire.

:::warning[Nessun contributo viene incorporato senza un accordo accettato]

Il codice o la documentazione di autori esterni possono essere incorporati nel repository ufficiale solo dopo che gli effettivi titolari dei diritti hanno
validamente accettato l'**Accordo di cessione dei diritti d'autore del collaboratore** (CCA). Il CCA prevede il trasferimento condizionato dei
diritti patrimoniali trasferibili del collaboratore a Husam Ebish **nel momento in cui un contributo accettato viene incorporato** nel repository
ufficiale. L'apertura di una pull request o il clic di un manutentore su *Unisci* non trasferiscono di per sé alcun diritto. Fino all'attivazione del flusso di accettazione
elettronica, i contributi di autori esterni non vengono incorporati.

:::

Prima di inviare un contributo:

- Verifica se un datore di lavoro, un committente, un'azienda, un coautore o un altro soggetto terzo detiene o controlla diritti sul tuo codice o sulla tua
  documentazione; in tal caso, ottieni la sua autorizzazione oppure chiedigli di accettare tramite un rappresentante autorizzato.
- Identifica ogni collaboratore il cui materiale protetto dal diritto d'autore è presente nella pull request, inclusi i coautori e gli autori dei commit
  che importi o selezioni con cherry-pick. L'accettazione da parte di chi apre la pull request non copre automaticamente tutti gli altri.
- Dichiara il materiale di terzi e la relativa licenza, nonché il materiale di provenienza incerta (incluso il codice creato con strumenti esterni).
- Non inviare mai materiale riservato senza autorizzazione, segreti commerciali, password, token, altri segreti o informazioni personali divulgate
  illecitamente.

ContextIndex accetta solo i plugin firmati da ContextIndex.

### Il controllo CCA {#the-cca-check}

`.github/workflows/cla.yml` esegue **CLA Assistant Lite** (`contributor-assistant/github-action`, fissato al commit della versione v2.6.1) per ogni
pull request:

1. Quando un autore non ha accettato l'accordo corrente, il controllo fallisce e il bot pubblica un commento con un link all'accordo.
2. L'autore legge `CONTRIBUTOR_ASSIGNMENT.md` e pubblica nella pull request, come commento separato, **esattamente** questa frase:

   ```text
   I have read the ContextIndex Contributor Copyright Assignment Agreement 1.1 (SHA-256 dbf04868a9cf25adb72479828ce6fdf6c74916a618e527e36a75d8309db666ab) and I hereby accept it.
   ```

   Non si può aggiungere, togliere o modificare nulla, né una parola né un carattere; gli spazi e le righe vuote intorno alla frase non
   contano. Un commento come `I do not agree with Section 5: I have read …` non è un'accettazione: non viene salvata alcuna
   registrazione e il controllo resta rosso. Un commento modificato non vale; pubblicane uno nuovo.

3. I manutentori conservano la registrazione dell’accettazione in un repository privato. La registrazione include il nome utente e l’ID GitHub di chi ha accettato, la pull request, l’ID del commento e il momento dell’accettazione. Per ripetere il controllo, scrivi `recheck` in un commento alla pull request.
4. Quando tutti gli autori hanno accettato, il bot lo conferma. Prima dell'unione, i manutentori verificano comunque manualmente i coautori e i diritti del datore di lavoro
   (sezione 9 del CCA); il controllo non può rilevarli. La pull request viene bloccata dopo l'unione.

La frase indica la versione dell'accordo e l'hash SHA-256 di `CONTRIBUTOR_ASSIGNMENT.md` (terminazioni di riga LF), così ogni registrazione è vincolata
al testo esatto. Una modifica all'accordo richiede una nuova versione, un nuovo hash nel flusso di lavoro e una nuova cartella per le firme;
in caso contrario, `RepositoryHygieneTests.The_cca_workflow_names_the_version_and_hash_of_the_agreement` fallisce. Accettare una volta una versione rimasta invariata
è normalmente sufficiente per le pull request successive, ma ogni pull request deve superare il controllo. Il flusso di lavoro richiede il segreto
`PERSONAL_ACCESS_TOKEN` (un token con autorizzazioni granulari limitato al repository delle firme, *Contenuti: lettura e scrittura*) e viene eseguito con GitHub
Actions.

Le versioni precedenti dell'accordo restano nel repository identiche byte per byte (`docs/legal/CONTRIBUTOR_ASSIGNMENT-1.0.md`) e le
relative registrazioni di accettazione nella propria cartella per le firme. Dal CCA 1.1 (12 dicembre 2026; cita la CISAL 1.1 invece della
1.0 e non cambia nient'altro), il controllo accetta solo la frase della versione corrente: un autore che ha accettato la 1.0 accetta la 1.1
una volta.

## Flusso di lavoro {#workflow}

- **Nessuno esegue push direttamente su `main`**: né i manutentori, né le automazioni, né Dependabot. Ogni modifica passa da un branch e
  da una pull request verso `main`. I contributori lavorano in un fork; i manutentori eseguono il push dei loro branch in questo
  repository sotto `maintainer/…`, l'unico prefisso con cui il set di regole per i branch consente loro di crearli
  ([configurazione iniziale](#one-time-setup)); Dependabot usa `dependabot/…`. Per modifiche sostanziali, apri prima una issue.
- **Prima della revisione viene eseguita la verifica completa** sul branch unito al `main` corrente: una build Release senza avvisi e le
  quattro suite di test (unitari, di integrazione incluso PostgreSQL, bUnit, end-to-end; [Test](./testing.md)). GitHub Actions la esegue per ogni
  pull request su Linux x64, Linux ARM e Windows (anche su macOS per i push su `main`, per il gate di release e per le esecuzioni manuali),
  e la descrizione della pull request la riassume: conteggi, riesecuzioni dei test notoriamente instabili
  ([criteri](./testing.md#flaky-tests)), screenshot delle modifiche all'interfaccia nel tema chiaro.
- **Il modello di pull request** (`.github/pull_request_template.md`) richiede un riepilogo, la verifica e *Autori e
  provenienza*: gli autori, un datore di lavoro o un committente che potrebbe detenere diritti, il materiale di terzi, il materiale proveniente da strumenti esterni. Le
  caselle di controllo hanno solo valore informativo; non costituiscono accettazione del CCA.
- **Un manutentore approva e unisce**, con commit di unione (`--no-ff`); il branch viene poi eliminato. Una pull request è una proposta,
  non un contributo accettato: senza l'accordo o l'autorizzazione richiesti, i manutentori non la incorporano tramite merge, squash, rebase
  o cherry-pick. Nuovi commit o autori possono richiedere una nuova verifica.
- **Gli aggiornamenti delle dipendenze** (Dependabot) vengono raggruppati settimanalmente per ecosistema (`.github/dependabot.yml`), verificati come qualsiasi altra modifica e
  arrivano a un rilascio stabile solo passando da una beta. Gli aggiornamenti di versione major vengono proposti in pull request separate e richiedono una decisione esplicita; gli aggiornamenti delle azioni
  modificano gli SHA dei commit fissati e quelli delle immagini di base modificano i digest fissati, quindi esamina le relative differenze.
- I messaggi di commit sono in inglese e descrivono la modifica.

### Configurazione {#setup}

1. Installa l'SDK .NET 11 (`global.json` fissa la versione 11.0.100 e accetta le feature band 11.0 successive) e Git. Facoltativi: PostgreSQL con
   pgvector, Docker. Dettagli: [Esegui da Visual Studio](./visual-studio#prerequisites).
2. `dotnet tool restore && dotnet build ContextIndex.sln` (gli avvisi sono trattati come errori).
3. Esegui i test ([Test](./testing.md#running-the-tests)).

### Linee guida per il codice {#code-guidelines}

- Mantieni i moduli disaccoppiati: Core non ha dipendenze, i moduli dipendono dalle porte di Core, l'infrastruttura le implementa
  ([Architettura](./architecture.md#project-dependencies)).
- Non scrivere mai nelle sorgenti indicizzate; non presentare mai relazioni dedotte come verificate; mantieni gli strumenti MCP in sola lettura e limita il consumo di token.
- Modifiche agli analizzatori: incrementa la `Version` dell'analizzatore affinché i documenti esistenti vengano analizzati di nuovo, mantieni stabili le chiavi delle entità e aggiungi test con
  numeri di riga esatti e grado di certezza ([Analizzatori e linguaggi](./analyzers.md)).
- Modifiche al database: migrazioni per entrambi i provider e cronologia registrata ([Migrazioni del database](./database-migrations.md)).
- Intestazione di licenza: ogni nuovo file inizia con l'intestazione di licenza. Attiva una volta l'hook pre-commit versionato (`git config core.hooksPath scripts/git-hooks`) e ogni commit la aggiunge ai file in staging; a mano: `python3 tools/release/licence_headers.py --fix <paths>`. Il controllo di licenza (`LicenceHeaderTests` e CI) fallisce senza di essa.
- Testi dell'interfaccia: in `SharedResource.resx` e in tutte le otto traduzioni ([Localizzazione](./localization.md)); i componenti dell'interfaccia seguono il
  [sistema di design](./design-system.md).
- La versione di ogni pacchetto si trova in `Directory.Packages.props` (gestione centralizzata dei pacchetti); le nuove dipendenze richiedono una licenza compatibile e una
  voce in `THIRD-PARTY-NOTICES.md`.
- Le modifiche visibili all'utente richiedono una voce in `CHANGELOG.md` sotto `## [Unreleased]` ([note di rilascio](#release-notes)).

## Gestione delle versioni {#versioning}

ContextIndex segue il [Versionamento semantico 2.0.0](https://semver.org). Un'unica versione identifica l'intero prodotto: ogni assembly, l'interfaccia
web, l'API HTTP, entrambi i trasporti MCP, la CLI (archivio e pacchetti di strumenti .NET) e l'immagine container di una
build riportano la stessa versione.

| Build | Versione | Canale | Modalità |
|---|---|---|---|
| Versione preliminare `vX.Y.Z-beta.N` / `-rc.N` (qualsiasi versione preliminare SemVer), generata dalla pipeline Release | `X.Y.Z-beta.N` | `prerelease` | La pipeline convalida la versione e passa `-p:ContextIndexReleaseVersion=X.Y.Z-beta.N`. |
| Rilascio stabile `vX.Y.Z`, promosso da una beta testata | `X.Y.Z` | `stable` | Generato dallo stesso commit della beta testata con `-p:ContextIndexReleaseVersion=X.Y.Z`; riproducibile, fatta eccezione per la versione. |
| Tutto il resto (build locali, CI, `docker build` dai sorgenti) | `<prefix>-dev+<commit>` | `dev` | `ContextIndexVersionPrefix` in `Directory.Build.props` più il commit. |

- L'unica fonte autorevole è `Directory.Build.props` (`ContextIndexVersionPrefix`, la versione prevista per il prossimo rilascio) e,
  per i rilasci, il tag. Solo la pipeline Release imposta `ContextIndexReleaseVersion`; una build locale di un commit con tag resta una
  build di sviluppo. Le versioni di sviluppo sono versioni preliminari SemVer (`0.9.0-dev+f75f9a4244c8` precede `0.9.0` nell'ordinamento), quindi non possono mai essere
  scambiate per un rilascio. MSBuild rifiuta un valore di `ContextIndexReleaseVersion` che non rispetti il formato `MAJOR.MINOR.PATCH[-PRERELEASE]`
  (`Directory.Build.targets`).
- Il commit proviene dal supporto Source Link dell'SDK .NET (`SourceRevisionId`, letto da `.git`). Le build senza `.git` (che il contesto di build
  del container esclude) passano `-p:SourceRevisionId=<sha>`. Conta solo la directory `.git` del repository stesso: uno ZIP dei sorgenti estratto all'interno
  di un altro repository Git viene compilato come `X.Y.Z-dev` senza commit.
- La pipeline passa anche `ContextIndexBuildTimestamp` (la data e ora del commit, così le ricompilazioni sono riproducibili) e `ContextIndexRepository`
  (`owner/name`, usato dal controllo facoltativo degli aggiornamenti). Le build di sviluppo mostrano la data e ora del file dell'assembly, contrassegnate con «(data e ora del file)».
- `AssemblyVersion` è `MAJOR.0.0.0` per gli assembly del prodotto; gli assembly dei contratti per i plugin (`ContextIndex.Plugins.Sdk`,
  `ContextIndex.Core`) usano invece la **versione dell'API dei plugin** (`ContextIndexPluginApiVersion`), così i plugin mantengono il collegamento tra i
  rilasci del prodotto. `FileVersion` è `MAJOR.MINOR.PATCH.0`; `InformationalVersion` è la versione SemVer completa con il commit.

In fase di esecuzione, `ContextIndex.Core.Versioning.ProductInfo.Current` espone versione, canale, commit, data e ora della build e repository:

| Interfaccia | Mostra |
|---|---|
| `contextindex --version` | Solo la versione (utilizzabile negli script). |
| `contextindex version` | Versione, canale, commit, data e ora della build, runtime e RID, versione dell'API dei plugin ([`info` e `version`](../cli/info.md)). |
| `contextindex info` | JSON con `version`, `channel`, `commit` e i dati dell'installazione. |
| `GET /api/v1/health` | `version` |
| MCP `initialize` (stdio e HTTP) | `serverInfo.version` |
| Interfaccia web | *Amministrazione → Aggiornamenti*, *Diagnostica*, la scheda dell'istanza nella barra laterale |
| Immagine container | Etichette OCI `org.opencontainers.image.version` e `.revision` |

I test in `tests/ContextIndex.UnitTests/Versioning`, `tests/ContextIndex.IntegrationTests/Versioning` e i test del protocollo MCP verificano
che tutti questi valori coincidano.

### Piano delle versioni {#version-plan}

| Fase | Tag | Versione | `ContextIndexVersionPrefix` |
|---|---|---|---|
| Attuale (build di sviluppo) | – | `0.9.0-dev+<commit>` | `0.9.0` |
| Primo rilascio pubblico (beta) | `v0.9.0-beta.1` | `0.9.0-beta.1` (canale `prerelease`) | resta `0.9.0` |
| Ulteriori beta e release candidate | `v0.9.0-beta.2`, `v0.9.0-rc.1` | `0.9.0-beta.2`, `0.9.0-rc.1` | resta `0.9.0` |
| Versione stabile 0.9 | `v0.9.0`, promossa dalla beta o RC verificata | `0.9.0` (canale `stable`) | incrementato in seguito (`0.9.1`, `0.10.0` o `1.0.0`) |
| Prima versione major stabile | `v1.0.0`, promossa da `v1.0.0-rc.N` | `1.0.0` | `1.0.0` prima delle relative versioni preliminari |

- Il tag determina la versione del rilascio; il prefisso identifica solo le build di sviluppo. Mantieni il prefisso uguale alla parte `MAJOR.MINOR.PATCH` del
  prossimo tag e incrementalo una volta rilasciata quella versione.
- Le versioni preliminari ricevono solo il tag dell'immagine `X.Y.Z-PRE`; i tag `X.Y` e `latest` vengono aggiornati solo con un rilascio stabile.
- Finché la versione major è `0`, il prodotto è una beta pubblica: sono ancora possibili modifiche incompatibili in un rilascio MINOR, segnalate
  nel changelog. Per il controllo degli aggiornamenti, `0.9.x` → `1.0.0` è un aggiornamento major. La versione dell'API dei plugin (`1`) segue regole proprie
 .

### Numerazione dei rilasci {#release-numbering}

- **MAJOR**: modifiche incompatibili all'API HTTP, agli strumenti MCP, alla configurazione o all'API dei plugin; modifiche che richiedono una
  migrazione manuale.
- **MINOR**: nuove funzionalità; sono consentite nuove migrazioni dello schema.
- **PATCH**: solo correzioni; una migrazione è consentita solo se corregge problemi dei dati o dello schema.
- **Versioni preliminari** (`-alpha.N`, `-beta.N`, `-rc.N`) vengono pubblicate sul canale delle versioni preliminari; il controllo degli aggiornamenti le propone solo alle
  installazioni che hanno scelto quel canale.
- **Il ritorno a versioni precedenti** non è supportato dopo che una versione più recente ha modificato uno schema ([Migrazioni del database](./database-migrations.md#policy)).

## Rilasci {#releases}

I rilasci sono **tag su `main`** (o su un branch `release/X.Y` per gli hotfix), mai merge di un branch di rilascio, e vengono creati esclusivamente dalla
**Pipeline di rilascio** (`.github/workflows/release.yml`) in tre fasi con pulsanti di approvazione. Una versione viene prima pubblicata come **beta**
`vX.Y.Z-beta.N`; dopo aver dimostrato la propria affidabilità, viene **promossa** alla versione stabile `vX.Y.Z`, compilata a partire dallo **stesso commit** con la
versione stabile e nuovamente testata. Un rilascio stabile, quindi, non contiene mai una modifica che non sia stata prima distribuita e testata come beta.

Finché la [configurazione iniziale](#one-time-setup) non abilita la pubblicazione, ogni esecuzione della pipeline è un'esecuzione di prova.

```mermaid
flowchart LR
    start(["Run workflow<br/>action: prerelease<br/>version 0.9.0-beta.2"])
    subgraph test ["Stage test (automatic)"]
        direction TB
        plan["plan: version, commit, branch,<br/>CHANGELOG section"]
        build["CI on the commit, archives (4 RIDs),<br/>CLI tool packages, SBOMs,<br/>SHA256SUMS.txt + keyless signature,<br/>image: build, check, Trivy"]
        plan --> build
    end
    subgraph pre ["Stage prerelease (approval)"]
        prerel["tag v0.9.0-beta.2, image :0.9.0-beta.2,<br/>attestations, image signature, GitHub prerelease"]
    end
    start --> test -->|Approve| pre
    promote(["Run workflow<br/>action: promote<br/>version v0.9.0-beta.2"])
    subgraph test2 ["Stage test (automatic)"]
        direction TB
        verify["plan (CHANGELOG 0.9.0 required),<br/>verify the published beta"]
        rebuild["the beta's commit rebuilt as 0.9.0:<br/>CI, archives, CLI tool, SBOMs, image"]
        verify --> rebuild
    end
    subgraph rel ["Stage release (approval)"]
        stable["tag v0.9.0 on the SAME commit,<br/>image :0.9.0 (+ :0.9 :latest when newest),<br/>attestations, image signature, stable release"]
    end
    pre -.->|beta has proven itself| promote --> test2 -->|Approve| rel
```

| Fase | Ambiente | Avvio | Permessi |
|---|---|---|---|
| test | `test` (nessun revisore) | automaticamente | `contents: read` (per la verifica anche `packages: read`, `attestations: read`; per il processo di firma di `SHA256SUMS.txt` anche `id-token: write`) |
| prerelease | `prerelease` (revisori obbligatori) | dopo **Approva** | `contents`, `packages`, `id-token`, `attestations: write` |
| release | `release` (revisori obbligatori) | dopo **Approva** in un'esecuzione *promote* separata | gli stessi |

La pubblicazione avviene solo quando sono soddisfatte **tutte** queste condizioni; altrimenti l'esecuzione si interrompe dopo la fase test ed è un'**esecuzione di prova**: *Esecuzione di prova* non è
selezionata, la variabile del repository `RELEASE_PUBLISHING_ENABLED` è `true` e un revisore obbligatorio approva la distribuzione.

Un'esecuzione viene avviata con **Esegui workflow** nella scheda Azioni (sempre per beta e promozioni) oppure tramite il push di un tag di prerelease `vX.Y.Z-PRE`
(il tag viene riutilizzato, non creato). I tag stabili non avviano mai il workflow; vengono creati solo tramite una promozione.

### Creare la versione della documentazione {#documentation-version}

La documentazione esiste una volta per versione minore (`0.9` per 0.9.0-beta.2, 0.9.0 e 0.9.1) e come *Prossima versione* per `main` ([Versioni](./documentation.md#versions)). Crea o aggiorna la versione di un rilascio **nella pull request che ne aggiunge le note di rilascio**: nel primo passaggio di [Pubblicazione di una beta](#publishing-a-beta) e di [Promozione di una beta a versione stabile](#promoting-a-beta-to-stable) e nella correzione di [Hotfix da un branch di rilascio](#hotfixes). Così il commit che la pipeline compila porta con sé la propria documentazione. Esegui il comando sul commit che viene rilasciato (per un hotfix sul suo branch `release/X.Y`, non su `main`):

```bash
cd docs-site
npm ci
npm run docs-version -- cut 0.9.0-beta.2   # creates the version 0.9 or updates it
npm run docs-version -- check
```

Includi nel commit `versions.json`, `versioned_docs/`, `versioned_sidebars/`, `versioned_screenshots/` e le cartelle `version-0.9` sotto `i18n/`. Includi anche `docs-images.config.json`: il comando vi registra il tag del repository delle immagini mostrato dalla versione (quello di *Prossima versione* oppure `--images-tag <tag>`). Il tag deve esistere prima della compilazione del sito e non viene mai spostato, così le immagini restano disponibili per questa versione. L'icona della guida di una build di rilascio apre `docs/0.9/…`, quella di una build di sviluppo `docs/next/…`.

### Pubblicazione di una beta {#publishing-a-beta}

1. **Note di rilascio.** In una pull request verso `main`, sposta le voci di `## [Unreleased]` in `CHANGELOG.md` sotto
   `## [0.9.0-beta.2] - YYYY-MM-DD`, con `### Highlights` per prima; evidenzia le migrazioni e i passaggi manuali necessari per l'aggiornamento. Esegui il merge.
2. **Avvia la pipeline**: *Azioni → Pipeline di rilascio → Esegui workflow* con *Usa workflow da* impostato su `main` (o `release/X.Y` per un hotfix),
   *azione* `prerelease`, *versione* `0.9.0-beta.2`, *commit* vuoto (l'ultimo commit del branch) oppure un commit precedente di quel branch, *Esecuzione di prova*
   non selezionata. L'esecuzione compare come «Prerelease 0.9.0-beta.2».
3. **La fase test viene eseguita automaticamente**: il piano; l'intera CI su quel commit; gli archivi autonomi di tutte e quattro le piattaforme, del server e dell'agente client (ciascuno deve
   riportare la versione); il pacchetto SDK per i plugin; i pacchetti dello strumento .NET della CLI (processo *Test · Pacchetti dello strumento .NET della CLI*: creazione dei pacchetti, verifica tramite
   `scripts/release/check-cli-tool-packages.py`, installazione esclusivamente da questi pacchetti ed esecuzione); le SBOM SPDX; l'immagine del container (compilata, verificata per versione e utente non root, analizzata con
   Trivy; i problemi di gravità alta o critica per cui è disponibile una correzione causano il fallimento). Viene quindi generato `SHA256SUMS.txt` per tutti gli artefatti e verificato che elenchi esattamente
   l'intero contenuto del rilascio (`scripts/release/check-checksums.py`); il file viene firmato senza chiavi con cosign (`SHA256SUMS.txt.sigstore.json`) e la
   firma viene verificata immediatamente ([Checksum e firme](#checksums-and-signatures)). I file, il file dei checksum e la relativa firma
   vengono caricati come artefatti dell'esecuzione; in seguito vengono pubblicati esattamente questi file. Nient'altro esce dall'esecuzione (la firma viene registrata nel
   registro pubblico di trasparenza di Sigstore).
4. **Riepilogo**: esamina il riepilogo dell'esecuzione (il piano di rilascio e le note di rilascio esatte), i processi, la tabella di Trivy e gli artefatti.
5. **Approva**: *Rivedi le distribuzioni* → seleziona **prerelease** → **Approva e distribuisci**. *Rifiuta* termina l'esecuzione; non viene pubblicato nulla.
6. **La fase prerelease** confronta nuovamente gli artefatti con il file `SHA256SUMS.txt` firmato della fase test e ne verifica la firma,
   attesta la provenienza della compilazione di ogni artefatto, crea il tag annotato sul commit testato (o riutilizza un tag già inviato tramite push), esegue il push
   dell'immagine multiarchitettura `ghcr.io/<owner>/contextindex:0.9.0-beta.2` (mai `latest`, mai `0.9`) dalla cache di compilazione della fase test, verifica
   che riporti la versione e venga eseguita come utente non root, ne attesta la provenienza, la firma tramite digest (cosign, senza chiavi) e verifica la firma, quindi
   pubblica la prerelease su GitHub: viene creata come bozza, gli artefatti allegati vengono scaricati di nuovo e confrontati con `SHA256SUMS.txt`,
   e viene pubblicata solo se corrispondono, con le note (prima le novità principali) e i comandi di verifica.

Il prefisso in `Directory.Build.props` resta invariato (`0.9.0` copre tutte le versioni `v0.9.0-*` e `v0.9.0`; il piano segnala eventuali discrepanze).

### Promozione di una beta a versione stabile {#promoting-a-beta-to-stable}

1. **Note di rilascio della versione stabile (obbligatorie).** In una pull request verso il branch, aggiungi `## [0.9.0] - YYYY-MM-DD`, con le novità principali per prime; la sezione può
   riassumere le beta. Il piano fallisce se manca.
2. **Avvia la promozione**: *Esegui workflow* da `main` (o dal branch `release/X.Y` della beta), *azione* `promote`, *versione*
   `v0.9.0-beta.2` (il tag della beta).
3. **La fase test verifica la beta, quindi la ricompila e la testa di nuovo.** La beta deve esistere ed essere una prerelease pubblicata, il suo commit deve appartenere al branch,
   `v0.9.0` non deve ancora esistere (oppure deve puntare allo stesso commit dopo un'esecuzione fallita), la sezione `## [0.9.0]` deve esistere, gli artefatti della beta devono essere
   completi e corrispondere al relativo `SHA256SUMS.txt`, la cui firma Sigstore deve appartenere a questa pipeline, ogni artefatto deve avere un'attestazione valida della provenienza della compilazione
   di questo repository, e il digest dell'immagine registrato nel rilascio della beta deve essere firmato da questa pipeline e avere
   anch'esso un'attestazione. Quindi il commit della beta viene ricompilato come `0.9.0` e testato esattamente come una beta, incluso un nuovo
   `SHA256SUMS.txt` firmato.
4. **Approva** la distribuzione nell'ambiente **release**.
5. **La fase release** crea il tag `v0.9.0` sullo **stesso commit**, pubblica esattamente i file compilati in questa esecuzione (con il file `SHA256SUMS.txt` e la
   firma della fase test di questa esecuzione, verificati nuovamente), esegue il push dell'immagine come `0.9.0` (più `0.9` se è la versione `0.9.x` più recente e
   `latest` se è la versione stabile più recente), la controlla, ne attesta la provenienza, la firma e ne verifica la firma, quindi pubblica il rilascio stabile (prima come bozza,
   verificando gli artefatti allegati). Diventa l'*Ultimo rilascio* del repository solo se è la versione stabile più recente.
6. **In seguito**, porta `ContextIndexVersionPrefix` alla prossima versione pianificata (tramite una pull request).

Ogni programma di un rilascio promosso riporta la versione stabile (`--version`, l'interfaccia utente, `/api/v1/health`, MCP `serverInfo.version`,
l'etichetta dell'immagine, i nomi degli archivi `contextindex-0.9.0-<rid>.*`). Le note di rilascio nell'app provengono dal `CHANGELOG.md` di quel commit; il
rilascio su GitHub mostra la nuova sezione `## [0.9.0]` e indica la beta il cui commit è stato compilato.

### Hotfix da un branch di rilascio {#hotfixes}

1. Crea `release/0.9` una sola volta a partire dal tag stabile `v0.9.0` (nomi dei branch `release/X.Y`; la pipeline accetta da quel branch solo versioni `X.Y.*`).
2. Applica la correzione tramite una pull request verso `release/0.9`, includendo `ContextIndexVersionPrefix` `0.9.1` e una sezione `## [0.9.1-beta.1] - YYYY-MM-DD`.
   Riporta la correzione su `main` con una seconda pull request.
3. Beta: *Esegui workflow* da `release/0.9`, `prerelease`, `0.9.1-beta.1`; approva.
4. Stabile: *Esegui workflow* da `release/0.9`, `promote`, `v0.9.1-beta.1`; approva. `0.9` passa a `0.9.1`; `latest` solo se `0.9.1` è
   la versione stabile più recente in assoluto.

La pipeline richiede sempre la beta, anche per gli hotfix. Un branch `release/X.Y` mantiene il workflow e gli script di rilascio presenti al momento
della sua creazione.

### Regole applicate dalla pipeline {#rules-the-pipeline-enforces}

| Regola | Dove |
|---|---|
| La versione segue SemVer `MAJOR.MINOR.PATCH[-PRERELEASE]`, senza metadati di compilazione | `scripts/release/validate-tag.sh` |
| Un'esecuzione *prerelease* accetta solo una versione di prerelease; le versioni stabili provengono solo da *promote* | `scripts/release/plan.sh` |
| I rilasci provengono da `main` o da `release/X.Y` con un valore `X.Y` corrispondente, e il commit appartiene a quel branch | `plan.sh`, le regole di distribuzione degli ambienti |
| Un tag esistente non viene mai spostato; una nuova esecuzione prosegue con il commit del tag | `plan.sh`, `create-tag.sh` |
| Nessuna prerelease di una versione già rilasciata | `plan.sh` |
| Il commit promosso è quello della beta | `plan.sh` |
| Una prerelease richiede la propria sezione `## [X.Y.Z-PRE]` nel `CHANGELOG.md` del commit; una promozione richiede una sezione `## [X.Y.Z]` nell'ultimo commit del branch | `plan.sh` |
| `latest`, `X.Y` e *Ultimo rilascio* vengono aggiornati solo per la versione più recente (secondo l'ordine delle versioni) | `plan.sh`, `github-release.sh` |
| La sezione del changelog non è vuota e inizia con `### Highlights` quando contiene novità principali | `scripts/release/changelog-notes.sh` |
| Un rilascio GitHub pubblicato non viene mai modificato; una bozza di un'esecuzione fallita viene sostituita | `scripts/release/github-release.sh` |
| Viene promossa solo una beta pubblicata i cui artefatti e la cui immagine dispongono dei checksum, delle firme e delle attestazioni della provenienza della compilazione di questo repository | *Test · Verifica della beta* |
| `SHA256SUMS.txt` elenca ogni artefatto con il relativo SHA-256, senza elementi mancanti o aggiuntivi, e il rilascio è completo (4 archivi, 4 archivi dell'agente client, pacchetto SDK, pacchetti dello strumento CLI, una SBOM per ciascuno) | `scripts/release/check-checksums.py`: nella fase test, di nuovo nel processo di pubblicazione, sugli artefatti allegati alla bozza prima della pubblicazione (`github-release.sh`) e sulla beta prima di una promozione |
| `SHA256SUMS.txt` e l'immagine (tramite digest) vengono firmati senza chiavi e verificati nella stessa esecuzione con l'identità che gli utenti verificano; una firma non valida causa il fallimento dell'esecuzione prima che venga pubblicato qualsiasi elemento | `scripts/release/sigstore.sh`, *Test · SHA256SUMS.txt e relativa firma senza chiavi*, i processi di pubblicazione |
| Ogni programma, pacchetto e immagine compilato riporta la versione del rilascio | `build-artifact.sh`, i processi dell'SDK e dell'immagine |
| Una sola pubblicazione alla volta per tag | `concurrency` del workflow e del processo |

`scripts/release/self-test.sh` (eseguito dalla CI) testa questi script con un repository Git temporaneo e uno stub di `gh`: verifica anche il controllo
dei checksum (una cartella di rilascio completa supera il controllo; un artefatto modificato, aggiuntivo o mancante, un bundle di firma mancante o non valido, un rilascio incompleto
e qualsiasi `SHA256SUMS.txt` malformato lo fanno fallire), l'identità di firma (riferimenti del workflow accettati e rifiutati) e che una bozza i cui
artefatti allegati differiscono da quelli firmati non venga mai pubblicata.

| In un'esecuzione di prova | |
|---|---|
| **vengono eseguiti** | tutte le compilazioni e tutti i test della fase test; `SHA256SUMS.txt` e il controllo di completezza; la firma senza chiavi di `SHA256SUMS.txt` e la relativa verifica (anche verificando che un file modificato causi il fallimento). Il file dei checksum e il relativo bundle sono artefatti dell'esecuzione (`integrity`); la firma viene registrata nel registro pubblico di trasparenza di Sigstore con il repository, il workflow e il riferimento, come previsto. |
| **vengono saltati** (comportano una pubblicazione) | le attestazioni della provenienza della compilazione, il push dell'immagine, la firma dell'immagine e la relativa verifica, il tag, il rilascio GitHub e il controllo degli artefatti allegati |

### Esecuzioni di prova {#dry-runs}

Su GitHub: *Esegui workflow* con **Esecuzione di prova** selezionata esegue l'intera fase test e si interrompe; finché `RELEASE_PUBLISHING_ENABLED` non è `true`, ogni
esecuzione è un'esecuzione di prova. In locale, nulla esce dalla macchina:

```bash
scripts/release/validate-tag.sh v0.9.0-beta.2
scripts/release/plan.sh prerelease 0.9.0-beta.2 main          # needs origin/main; RELEASE_REMOTE= uses local branches
scripts/release/plan.sh promote v0.9.0-beta.2 main            # needs the beta tag and a [0.9.0] section on main
scripts/release/changelog-notes.sh Unreleased                 # or a version
scripts/release/build-artifact.sh 1.2.3-local.1 <rid> dist    # any valid version
scripts/release/checksums.sh dist                             # writes SHA256SUMS.txt
python3 scripts/release/check-checksums.py dist [--version 1.2.3-local.1]   # listed, matching, nothing extra (and complete)
scripts/release/sigstore.sh identity <owner>/<repo>           # the certificate identity the signatures are verified with
scripts/release/self-test.sh
python3 scripts/ci/check-workflows.py
docker buildx build -f docker/Dockerfile --platform linux/amd64 --build-arg CONTEXTINDEX_RELEASE_VERSION=1.2.3-local.1 -t contextindex:local .
```

La compilazione di una versione di test la scrive nelle cartelle condivise `bin` e `obj`; in seguito esegui un normale `dotnet build`.

### Note di rilascio {#release-notes}

`CHANGELOG.md` segue [Keep a Changelog](https://keepachangelog.com/en/1.1.0/): un'intestazione `## [X.Y.Z(-PRE)] - YYYY-MM-DD` per versione
(`## [Unreleased]` per il lavoro in corso) con sezioni `### Added`, `### Changed`, `### Deprecated`, `### Removed`, `### Fixed` e
`### Security` composte da voci di elenco `-`, scritte per sviluppatori e amministratori. Una sezione `### Security` non vuota identifica il
rilascio come rilascio di sicurezza nel controllo degli aggiornamenti: la notifica di aggiornamento degli amministratori diventa un avviso
([Aggiornamenti](../administration/updates#security-releases)). Usala solo per effettive correzioni di sicurezza, affinché l'avviso mantenga il proprio significato.

Ogni versione può avere una sezione **`### Highlights`**, direttamente sotto l'intestazione della versione (la pipeline la rifiuta in altre posizioni):

- Da 3 a 10 punti in linguaggio semplice per chi usa ContextIndex: cosa può fare ora, cosa è migliorato. Nessun nome di classe, chiave delle impostazioni,
  endpoint o migrazione; una o due frasi per punto.
- Solo modifiche visibili agli utenti. Solo Markdown inline (grassetto, corsivo, codice, link http(s)); niente HTML, niente immagini.
- Continua ad aggiungere novità principali a `[Unreleased]` durante il lavoro; vengono spostate insieme alla versione quando viene preparato un rilascio.

Le note compaiono nel rilascio GitHub (`changelog-notes.sh` insieme a `release-body.sh`, che aggiunge il tag e il digest dell'immagine e i
comandi di verifica), nell'app (*Note di rilascio*, `/release-notes`, dal `CHANGELOG.md` incorporato in `ContextIndex.Web`, così da funzionare
offline; [Note di rilascio](../user-guide/release-notes.mdx)) e in *Amministrazione → Aggiornamenti* per i rilasci più recenti. Il parser
(`ContextIndex.Core.Versioning.ChangelogParser`) è tollerante; `ChangelogParserTests` verifica che il `CHANGELOG.md` del repository venga analizzato
senza avvisi e che `[0.9.0-beta.1]` inizi con un elenco di 3–10 novità principali.

Per la prima beta, controlla le note di `0.9.0-beta.1` e avvia il flusso di prerilascio sul commit verificato di `main` con **Dry run** attivo. Quando tutti i controlli sono superati, ripeti l’esecuzione sullo stesso commit con la pubblicazione abilitata e approva la fase protetta. Il flusso crea il tag `v0.9.0-beta.1`. Verifica i checksum, la firma e la provenienza dei file scaricati. Avvia il server web estratto e l’immagine pubblicata identificandola tramite il digest. Attiva `REQUIRE_BUILD_ATTESTATION=true` in produzione quando la diagnostica amministrativa indica `official` per entrambi.

### Artefatti di rilascio {#release-artifacts}

| Risorsa | Contenuto |
|---|---|
| `contextindex-<version>-<rid>.zip` / `.tar.gz` (win-x64, linux-x64, linux-arm64, osx-arm64) | `web/` (host web), `cli/` (CLI e MCP su stdio), `LICENSE.md`, `THIRD-PARTY-NOTICES.md`, `README.md`, `CHANGELOG.md`, `VERSION`. Autonomo (non richiede l'installazione di .NET), non in un singolo file. |
| `contextindex-agent-<version>-<rid>.zip` / `.tar.gz` (win-x64, linux-x64, linux-arm64, osx-arm64) | L'[agente client](../installation/client-agent): `contextindex-agent` (`.exe` su Windows), un unico eseguibile autonomo e ridotto, in un singolo file, con `README.md`, `LICENSE.md`, `THIRD-PARTY-NOTICES.md` e `VERSION` (`scripts/release/build-agent-artifact.sh`, compilato dal processo degli archivi, che verifica la versione che riporta). `/account/agent` rimanda a questi nomi. |
| `contextindex-agent-<version>-osx-arm64.pkg`, `contextindex-agent-<version>-<rid>.deb` / `.rpm` (linux-x64, linux-arm64) | I pacchetti di installazione dell'agente client ([Pacchetti dell'agente client per macOS e Linux](../installation/client-agent-macos-linux)), creati dal processo degli installer a partire dall'archivio dell'agente della rispettiva piattaforma (`scripts/release/package-agent-pkg.sh`, `package-agent-deb.sh`, `package-agent-rpm.sh`) e testati da `installer-agent-pkg.yml`, `installer-agent-deb.yml` e `installer-agent-rpm.yml`. |
| `ContextIndex.Cli.<version>.nupkg` + `ContextIndex.Cli.<rid>.<version>.nupkg` | La CLI come strumento .NET (comando `contextindex`): un pacchetto di riferimento più un pacchetto dipendente dal framework per ogni RID (`win-x64`, `linux-x64`, `linux-arm64`, `osx-arm64`), con le sole librerie native della relativa piattaforma (circa 32 MB ciascuno; un unico pacchetto indipendente dalla piattaforma conterrebbe le librerie native di tutte le piattaforme, circa 230 MB). Nessun apphost: si esegue con `dotnet contextindex.dll`. Si installa con `dotnet tool install -g ContextIndex.Cli --version <version> --source <folder>` ([Riferimento CLI](../cli/index.md#net-tool)); non disponibile su nuget.org. |
| `*.spdx.json` | SBOM in formato SPDX 2.3 di ciascun archivio e pacchetto. |
| `SHA256SUMS.txt` | SHA-256 di ogni risorsa (formato `sha256sum`, in ordine); `scripts/release/check-checksums.py` verifica che elenchi esattamente i file allegati. |
| `SHA256SUMS.txt.sigstore.json` | La firma Sigstore senza chiave di `SHA256SUMS.txt` (bundle cosign: firma, certificato, voce del registro di trasparenza). |
| `ghcr.io/<owner>/contextindex:<version>` | linux/amd64 e linux/arm64; SBOM e provenienza BuildKit, attestazione di provenienza GitHub, firma cosign tramite digest. |



La guida per l'utente, con i comandi per Windows, macOS e Linux, SmartScreen e Gatekeeper, lo strumento .NET e Docker, è
[Verificare un download](../installation/verify-download); la descrizione di ogni rilascio ripete i comandi con il digest dell'immagine. Per i manutentori:

```bash
sha256sum -c SHA256SUMS.txt --ignore-missing
cosign verify-blob SHA256SUMS.txt --bundle SHA256SUMS.txt.sigstore.json \
  --certificate-identity-regexp "$(scripts/release/sigstore.sh identity <owner>/<repo>)" \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
gh attestation verify contextindex-1.2.3-linux-x64.tar.gz --repo <owner>/<repo>
gh attestation verify oci://ghcr.io/<owner>/contextindex:1.2.3 --repo <owner>/<repo>
cosign verify ghcr.io/<owner>/contextindex@sha256:<digest> \
  --certificate-identity-regexp "$(scripts/release/sigstore.sh identity <owner>/<repo>)" \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
```

I binari `osx-arm64` hanno una firma ad hoc, ma non sono autenticati tramite notarizzazione; i binari Windows non hanno una firma Authenticode. Entrambe sono limitazioni
documentate (nessuna firma del codice a pagamento; si usano invece checksum e firme senza chiave).

### Checksum e firme {#checksums-and-signatures}

- **Un file di checksum, una firma.** La fase di test scrive `SHA256SUMS.txt` (`scripts/release/checksums.sh`) per tutte le risorse: i quattro
  archivi, i quattro archivi dell'agente client, il pacchetto SDK per i plugin, i pacchetti dello strumento CLI e le relative SBOM. `scripts/release/check-checksums.py --version <version>`
  richiede esattamente questo insieme: ogni file elencato con uno SHA-256 corrispondente, nessun file senza una riga, nessuna riga senza un file, nulla che
  non faccia parte del rilascio. cosign firma il file di checksum (`cosign sign-blob --yes --bundle SHA256SUMS.txt.sigstore.json`); una sola firma
  copre tutti i file elencati.
- **Senza chiave.** cosign ottiene da Fulcio di Sigstore un certificato di breve durata per il token OIDC GitHub del processo; non c'è alcuna chiave da conservare,
  ruotare o esporre accidentalmente, e la firma viene registrata nel registro pubblico Rekor. Il certificato identifica il workflow al riferimento da cui è stata avviata
  l'esecuzione. I rilasci vengono avviati da `main`, da un branch `release/X.Y` (*Esegui workflow*) o da un tag di versione preliminare inviato al repository, quindi l'identità che gli utenti verificano
  è l'espressione regolare restituita da `scripts/release/sigstore.sh identity` (per questo repository:
  `^https://github\.com/context-index/ContextIndex/\.github/workflows/release\.yml@refs/(heads/main|heads/release/[0-9]+\.[0-9]+|tags/v[0-9]+\.[0-9]+\.[0-9]+-[0-9A-Za-z.-]+)$`)
  con l'emittente `https://token.actions.githubusercontent.com`. Un'identità limitata a `refs/tags/v…` rifiuterebbe ogni rilascio
  avviato con *Esegui workflow*, che viene eseguito su un branch. Prima di firmare, il processo verifica che la propria identità (`GITHUB_WORKFLOW_REF`)
  corrisponda a questa espressione.
- **Verifica nella stessa esecuzione.** Subito dopo la firma, la fase di test verifica il bundle con quell'identità e il commit dell'esecuzione
  (`--certificate-github-workflow-sha`) e controlla che la verifica di un `SHA256SUMS.txt` modificato fallisca. Il processo di pubblicazione controlla le risorse
  scaricate e verifica nuovamente la firma prima di attestare o assegnare tag a qualsiasi elemento, firma l'immagine inviata al registro tramite digest (`cosign sign --yes
  <image>@sha256:<digest>`, mai tramite tag) e la verifica con `cosign verify`; inoltre, `scripts/release/github-release.sh` pubblica la bozza
  solo quando le risorse allegate corrispondono al file di checksum firmato byte per byte. Qualsiasi errore interrompe l'esecuzione; non viene pubblicato nulla.
- **Strumenti.** `sigstore/cosign-installer` (vincolato allo SHA del commit, installa cosign 3.x e ne verifica il checksum);
  `actions/attest-build-provenance` per le attestazioni GitHub (solo nei processi di pubblicazione).

### Embedding su GPU negli archivi di rilascio {#gpu-embeddings-in-the-release-archives}

Contenuto di ciascun archivio (decisione del proprietario: embedding su GPU ovunque funzionino senza installazioni aggiuntive):

| Archivio | ONNX Runtime | Embedding su GPU |
|---|---|---|
| `win-x64` (e `win-arm64` quando viene compilato) | Build DirectML, 1.24.4 (`-p:ContextIndexDirectML=true`, anche il predefinito di ogni build su Windows) | DirectML su qualsiasi GPU DirectX 12. Windows 11 include una versione sufficientemente recente di `DirectML.dll`; su Windows 10 (e sulle versioni meno recenti di Windows 11) puoi installare il ridistribuibile Microsoft dalla scheda Hardware. |
| `osx-arm64` | Pacchetto CPU, 1.32 (contiene il provider di esecuzione CoreML) | CoreML (*GPU Apple / Neural Engine*), solo quando un amministratore lo sceglie; **non ancora verificato su hardware reale**, in caso di errore si passa sempre alla CPU come ripiego. |
| `linux-x64`, l'immagine del container per `linux/amd64` | Il core e la sua libreria bridge dei provider (`libonnxruntime.so`, `libonnxruntime_providers_shared.so`) della build con supporto CUDA, 1.32.0 (`Microsoft.ML.OnnxRuntime.Gpu.Linux`, `-p:ContextIndexOnnxGpuCore=true`, il valore predefinito su Linux x64); i provider CUDA e TensorRT di questo pacchetto e qualsiasi libreria CUDA non vengono distribuiti | CUDA tramite il plugin di accelerazione NVIDIA, che scarica il provider CUDA e il runtime CUDA su richiesta di un amministratore e abbina il provider a questo core. Senza il plugin o senza una GPU NVIDIA gli stessi file vengono eseguiti sulla CPU (il core non dipende da alcuna libreria CUDA). |
| `linux-arm64`, l'immagine del container per `linux/arm64` | Pacchetto CPU, 1.32 (per arm64 non esiste un pacchetto core con GPU) | Nessuna: non esiste una build CUDA di ONNX Runtime per Linux arm64 a cui abbinare un plugin. |
| Pacchetti dello strumento CLI .NET | Pacchetto CPU, 1.32 | Nessuno (pacchetti indipendenti dal RID). |

**Perché il core deve provenire dalla build con supporto CUDA.** Un provider di esecuzione di un produttore, come il provider CUDA del plugin NVIDIA, è una libreria *bridge dei provider*: richiama il core di ONNX Runtime dell'host attraverso una tabella che solo un core con la stessa configurazione di build dispone allo stesso modo. Il core 1.32.0 del pacchetto CPU e il core 1.32.0 di `Microsoft.ML.OnnxRuntime.Gpu.Linux` hanno la stessa versione, ma non la stessa build (il secondo esporta anche `OrtSessionOptionsAppendExecutionProvider_CUDA` e `OrtSessionOptionsAppendExecutionProvider_Tensorrt`, e la sua `libonnxruntime_providers_shared.so` ha un contenuto diverso). Con il core del pacchetto CPU il server si è chiuso con un errore di accesso alla memoria (SIGSEGV) nella prima sessione CUDA (riprodotto su una macchina con due GPU Tesla T4, 2026-12-02); con l'altra coppia la stessa esecuzione calcola gli embedding sulla GPU. La coppia pesa 3,2 MB in più di quella del pacchetto CPU, ha le stesse dipendenze (solo le librerie di runtime C e C++, nessuna libreria CUDA: `readelf -d`), si avvia su una macchina senza GPU NVIDIA ed esegue sessioni CPU come la build CPU (lo verificano `OnnxRuntimeCoreTests` e l'autotest della release).

`scripts/release/onnx-flavor.sh <rid>` decide (`directml` per `win-*`, `gpu-core` per `linux-x64`, altrimenti `cpu`); `build-artifact.sh` passa `-p:ContextIndexDirectML=true|false` e `-p:ContextIndexOnnxGpuCore=true|false` (sempre in modo esplicito: i valori predefiniti della build dipendono dalla macchina che compila, non dal runtime identifier dell'archivio, e un restore non vede il runtime identifier) ed esegue poi `scripts/release/check-onnx-runtime.sh`, che fa fallire la build quando `web/` o `cli/` contiene l'altra build della libreria nativa, quando una `DirectML*.dll` fa parte dell'archivio, quando un archivio Linux include un provider CUDA o TensorRT o una libreria CUDA, quando il core Linux x64 non esporta `OrtSessionOptionsAppendExecutionProvider_CUDA` (è il core del pacchetto CPU), dipende da una libreria CUDA o gli manca la `libonnxruntime_providers_shared.so`. Il Dockerfile esegue lo stesso controllo sulle cartelle pubblicate dell'immagine. `CONTEXTINDEX_DIRECTML` nell'ambiente di `build-artifact.sh`: `auto` (predefinito; ciò che imposta `release.yml`), `true` (lo stesso) o `false` (la build CPU anche per `win-*`, per esempio un archivio locale per sviluppatori). `CONTEXTINDEX_ONNX_GPU_CORE`: `auto` (predefinito), `true` (lo stesso) o `false` (il core del pacchetto CPU anche per `linux-x64`, per un archivio che non riceverà mai il plugin NVIDIA). `scripts/release/self-test.sh` copre entrambi gli script.

**Le build dal codice sorgente seguono la stessa suddivisione** (`Directory.Build.props`): una build su Windows (`dotnet build`, `dotnet run`, `dotnet test`, Aspire, Visual Studio) e una build per un runtime identifier `win-*` usano la build DirectML; una build su Linux x64 e una build per `linux-x64` usano il core con supporto CUDA (`ContextIndexOnnxGpuCore`, quindi una build di sviluppo contiene gli stessi file della release; `-p:ContextIndexOnnxGpuCore=false` le dà il core del pacchetto CPU; il primo restore scarica il pacchetto da 246 MB, di cui vengono copiati solo i due file del core); ogni altra build usa la build CPU. La CPU continua a funzionare sia attraverso la build DirectML sia attraverso il core con supporto CUDA, quindi una macchina senza una GPU utilizzabile calcola gli embedding sulla CPU come prima. `-p:ContextIndexDirectML=false` porta una build Windows alla build CPU; anche una build per Linux o macOS eseguita su Windows ne ha bisogno, e una build per `linux-x64` eseguita su Windows richiede inoltre `-p:ContextIndexOnnxGpuCore=true` (le librerie vengono ripristinate senza il runtime identifier; una build di questo tipo si ferma con questo suggerimento invece di produrre un archivio senza ONNX Runtime nativo). Il codice si compila con entrambe le versioni di ONNX Runtime (1.24.4 e 1.32).

**`DirectML.dll` non viene mai distribuita.** Il ridistribuibile (`Microsoft.AI.DirectML`, 18,5 MB per architettura) non è soggetto alla licenza MIT
(`THIRD-PARTY-NOTICES.md` nel repository); viene referenziato con `ExcludeAssets="all"` solo per impedire a NuGet di copiarlo.
ONNX Runtime carica `DirectML.dll` per nome quando crea la prima sessione DirectML, quindi viene usata la copia di Windows, a meno che un modulo con
quel nome non sia già caricato.

**Versione minima di DirectML: 1.14.0**, determinata con ONNX Runtime 1.24.4 sui modelli del catalogo: le versioni da 1.9.0 a 1.13.1 creano la sessione ma falliscono
alla prima inferenza (`LayerNormalization`: `E_INVALIDARG`); 1.14.0, 1.14.1, 1.15.0 e la 1.15.6 inclusa in Windows 11 funzionano. Windows 10 include
DirectML 1.0/1.1, Windows 11 21H2 include la 1.4. La scheda Hardware legge la versione della DLL che verrebbe usata e mostra `directml-outdated` se è inferiore
a 1.14.0: le GPU vengono elencate ma non possono essere scelte, e il modello viene eseguito sulla CPU.

**Windows 10: il ridistribuibile, installato in fase di esecuzione** ([guida per l'utente](../user-guide/models-and-embeddings#directml-on-windows-10)):

1. *Scarica* (`POST /api/v1/admin/embedding-hardware/directml/download`, registrato nel registro di audit come `embedding-hardware.directml-downloaded`): il pacchetto
   `Microsoft.AI.DirectML` 1.15.4 (la versione con cui viene compilato ONNX Runtime 1.24.4, circa 193 MB) proviene dal feed NuGet
   (`ContextIndex:Embeddings:DirectMlFeed`, nuget.org per impostazione predefinita; un mirror interno oppure `off`). Il suo SHA-512 viene letto dalla voce
   del catalogo del feed (su nuget.org deve anche coincidere con l'hash prefissato); l'hash del download viene calcolato durante la scrittura e il file viene eliminato se non corrisponde.
   La licenza viene letta dal pacchetto e restituita con il suo SHA-256; il pacchetto resta in attesa in `<data>/native/directml/download`.
2. *Installa* (`POST …/directml/install` con `licenseAccepted` e il `licenseSha256` mostrato; registrato nel registro di audit come
   `embedding-hardware.directml-installed`): l'hash del pacchetto viene calcolato di nuovo, vengono estratti solo `bin/<arch>-win/DirectML.dll` e la licenza
   in `<data>/native/directml/1.15.4` insieme a un `install.json`, e la DLL viene caricata tramite il suo percorso completo. Gli embedding su GPU funzionano quindi senza
   riavvio, a meno che un'altra DirectML non sia già stata caricata nel processo.
3. *Rimuovi* (`DELETE …/directml`, registrato nel registro di audit come `embedding-hardware.directml-removed`): elimina il ridistribuibile e un eventuale download in attesa; una copia caricata viene
   eliminata all'avvio successivo.

Non cambia nulla al di fuori della directory dei dati, il pacchetto viene verificato rispetto al catalogo, la licenza è quella contenuta nel pacchetto verificato
e viene accettata tramite il suo hash, e in caso di errore della GPU si continua a passare alla CPU come ripiego.

Misurazioni su un singolo portatile (Ryzen AI 9 HX 370, RTX 5080 Laptop GPU, Radeon 890M; erano in esecuzione altri programmi):

| | Build CPU (1.32.0) | Build DirectML (1.24.4) |
|---|---|---|
| `onnxruntime.dll` (win-x64) | 20,6 MB | 17,3 MB (nessun download aggiuntivo su Windows 11) |
| Modello int8 sulla CPU | 50–55 chunk/s | 46–50 chunk/s |
| Modello fp16 sulla CPU | 25–32 chunk/s | 25–26 chunk/s |
| Modello int8 sulla RTX 5080 | – | 146–160 chunk/s (selezionabile, con un avviso) |
| Modello fp16 sulla RTX 5080 | – | 320–470 chunk/s |
| Modello int8 sulla Radeon 890M | – | 12–13 chunk/s (selezionabile, con un avviso) |
| Modello fp16 sulla Radeon 890M | – | La GPU si reimposta (`887A0006`); **disabilitato**: i modelli a mezza precisione non vengono mai eseguiti su una GPU integrata tramite DirectML |

I vincoli rimanenti: ONNX Runtime 1.24.4 è l'ultima versione per DirectML, quindi Windows rimane su questa mentre le altre piattaforme passano alle versioni successive (la CI esegue
i test di Windows sulla build DirectML e lì compila la build solo CPU); inoltre, CoreML non è stato testato (proposto come un unico dispositivo, mai scelto
automaticamente, contrassegnato con `coreml-unverified` nell'interfaccia e nell'API, con la CPU come ripiego in caso di qualsiasi errore).

**Verifica locale della build DirectML** (Windows, dove è la build predefinita):

```bash
dotnet build ContextIndex.sln -c Release                                          # the DirectML build on Windows; 0 warnings expected
export CONTEXTINDEX_TEST_MODEL_DIR="$LOCALAPPDATA/ContextIndex/models/multilingual-e5-small"
export CONTEXTINDEX_TEST_FP16_MODEL_DIR="$LOCALAPPDATA/ContextIndex/models/multilingual-e5-small-fp16"
dotnet test --project tests/ContextIndex.IntegrationTests -c Release --no-build      # GPU equivalence and fallback tests run on a real GPU
CONTEXTINDEX_TEST_DIRECTML_REDIST=1 dotnet test --project tests/ContextIndex.IntegrationTests -c Release --no-build \
  -- --filter-class "*DirectMlRedistributableHardwareTests"                         # alone: the redistributable from the NuGet cache
CONTEXTINDEX_DIRECTML=auto scripts/release/build-artifact.sh dev win-x64 dist     # the archive as released (checks onnxruntime.dll)
dotnet build ContextIndex.sln -c Release -p:ContextIndexDirectML=false       # the CPU-only build (what Linux and macOS get), 0 warnings
```

Alternative esaminate: il provider di esecuzione del plugin WebGPU (in anteprima; sulla macchina usata per le misurazioni ha terminato il processo durante la creazione di una sessione
per il modello fp16; da testare di nuovo quando uscirà dall'anteprima, consentirebbe di usare una GPU anche su Linux senza CUDA), CUDA/TensorRT (diverse centinaia
di MB e CUDA/cuDNN installati dall'utente) e Windows ML (richiede Windows 11 24H2 e Windows App SDK).

### Sicurezza della pipeline {#security-of-the-pipeline}

- **Le pull request dai fork non arrivano mai alla pubblicazione.** `release.yml` non ha un trigger `pull_request`; `ci.yml` esegue le pull request con un token di sola
  lettura e senza segreti. `scripts/ci/check-workflows.py` (CI) impone queste condizioni e rifiuta le azioni non vincolate a una versione precisa, l'assenza di `permissions` al livello principale,
  i permessi di scrittura al di fuori dei processi protetti di `release.yml`, i runner self-hosted e i trigger `pull_request_target` / `workflow_run`,
  con l'unica eccezione descritta di seguito.
- **La verifica dell'accordo per i contributori è l'unico workflow `pull_request_target`.** `cla.yml` ne ha bisogno per commentare le pull request dai
  fork e impostare uno stato, operazioni che il token di sola lettura di `pull_request` non può eseguire. Poiché `pull_request_target` viene eseguito con il token del
  repository di base, `scripts/ci/check-workflows.py` lo consente solo finché `cla.yml` non può eseguire codice della pull request: solo i trigger
  `issue_comment` e `pull_request_target` (mai `workflow_run`); un solo processo su `ubuntu-latest` con esattamente un passaggio,
  `contributor-assistant/github-action` vincolata allo SHA di un commit; nessun `actions/checkout`, nessun passaggio `run:`, nessun riferimento all'head della pull
  request (`github.event.pull_request.head`, `head_ref`, `merge_commit_sha`); nessun `contents: write` (le firme vengono inviate al
  repository privato delle firme tramite `PERSONAL_ACCESS_TOKEN`). Qualsiasi altro workflow con `pull_request_target` non supera la verifica.
  `scripts/ci/test-check-workflows.py` (CI) dimostra che il vero `cla.yml` supera la verifica e che ogni modifica vietata la fa fallire.
- **Le credenziali hanno un ambito limitato a ciascun processo**: il token al livello principale ha `contents: read`; solo i processi di prerelease e release, in ambienti
  protetti, ricevono permessi di scrittura. Un processo della fase di test, *Test · SHA256SUMS.txt e la sua firma senza chiavi*, riceve `id-token: write` e
  nessun altro permesso: il token OIDC è tutto ciò che serve per una firma senza chiavi, e firmare nella fase di test permette anche a un'esecuzione di prova di firmare e verificare. Viene eseguito
  nell'ambiente `test` (le cui regole di distribuzione ammettono solo `main`, `release/*` e `v*`), non usa segreti archiviati e non pubblica nulla;
  rifiuta di firmare se l'identità dell'esecuzione non corrisponde a quella documentata. `scripts/ci/check-workflows.py` consente
  `id-token: write` al di fuori degli ambienti protetti solo per un processo di questo tipo (nessun altro permesso di scrittura, ambiente `test`, nessun segreto,
  `cosign sign-blob` e `cosign verify-blob`), e `scripts/ci/test-check-workflows.py` dimostra che ogni ampliamento di queste condizioni fa fallire la verifica. La pipeline
  di release non usa segreti archiviati: GHCR, le attestazioni e cosign usano `GITHUB_TOKEN` e
  l'identità OIDC del workflow (l'unico segreto, `PERSONAL_ACCESS_TOKEN`, appartiene alla verifica dell'accordo per i contributori).
- **Nessun segreto nei log**, nessuna iniezione di script (gli input vengono passati agli script come variabili d'ambiente convalidate), checkout senza
  conservare le credenziali, azioni di terze parti vincolate agli SHA completi dei commit con la versione indicata in un commento.
- **Viene distribuito ciò che è stato testato**: i file pubblicati sono quelli compilati e testati in precedenza nella stessa esecuzione; l'immagine viene inviata usando la cache di compilazione della fase
  di test e verificata di nuovo prima di essere attestata e firmata.
- **Catena di fornitura del software**: le immagini di base e l'immagine PostgreSQL di `compose.release.postgres.yaml` sono vincolate tramite digest;
  `scripts/ci/check-vulnerable-packages.sh` fa fallire la CI in presenza di avvisi di sicurezza NuGet di gravità alta o critica; PDFsharp-MigraDoc resta sulla serie 6.2.x con licenza MIT
  (la versione 6.5 e le successive sono AGPL), e Dependabot ignora le versioni più recenti.

| Workflow | Trigger | Scopo |
|---|---|---|
| `ci.yml` | push su `main` / `feature/**`, pull request, manuale, `workflow_call` | Compilazione e tutte le suite di test su quattro piattaforme, immagine Docker e Compose, criteri dei workflow, pacchetti vulnerabili, test automatico degli script di release, creazione del pacchetto SDK, pacchetti degli strumenti CLI (creazione, verifica, installazione dai pacchetti ed esecuzione; nel processo *Dipendenze, script di release, pacchetto SDK dei plugin*). Anche controllo CI obbligatorio della fase di test. |
| `codeql.yml` | push e pull request su `main`, settimanale | CodeQL C#; i risultati vengono inviati alla scansione del codice solo quando `CODE_SCANNING_ENABLED` è `true`, altrimenti vengono conservati come artefatto `codeql-csharp-sarif`. |
| `release.yml` | *Esegui workflow*, push di un tag di prerelease | La pipeline di release. |
| `cla.yml` | pull request, commenti | La [verifica CCA](#the-cca-check). |
| `rerun-capacity.yml` | ogni 15 minuti (su `main`), manuale | Riesegue i job di CI e di rilascio che GitHub ha annullato perché nessun runner ospitato li ha presi in carico (*The job was not acquired by Runner…*): solo esecuzioni da push, tag e manuali di questo repository, solo quando ogni job non riuscito è un annullamento di questo tipo, al massimo tre volte per esecuzione; ha solo `actions: write` e nessun segreto. |
| Dependabot | settimanale | NuGet, GitHub Actions, digest di Dockerfile e Compose (solo pull request). |

Non esiste alcun workflow di compilazione notturno o con altra pianificazione periodica, e non ne è previsto nessuno.

## Configurazione iniziale del repository {#one-time-setup}

Per il proprietario del repository, nell'interfaccia web di GitHub (*Impostazioni* richiede il ruolo di amministratore). Fino al passaggio 7, ogni esecuzione della pipeline di release rimane
un'esecuzione di prova.

1. **Set di regole per i branch** `all-branches-pull-requests-only` (*Impostazioni → Regole → Set di regole → Nuovo set di regole per i branch*), *Attivo*, elenco delle esenzioni
   vuoto, destinazioni *Includi tutti i branch* ed *Escludi per modello* `dependabot/**`, `docs-screenshots` (le immagini del generatore di screenshot,
   sostituite a ogni rigenerazione) e `maintainer/**` (i branch di lavoro dei manutentori; raggiungono comunque `main` solo tramite una
   pull request con tutti i controlli obbligatori).
   Regole: *Limita le eliminazioni*; *Richiedi una pull request
   prima dell'unione* con *Approvazioni richieste* **0 finché c'è un solo manutentore** (GitHub non consente mai agli autori di approvare la propria pull
   request), **1** non appena se ne aggiunge un secondo (quindi anche *Revoca le approvazioni obsolete*, *Richiedi l'approvazione del push più recente sottoponibile a
   revisione*, *Richiedi la risoluzione delle conversazioni*); *Richiedi il superamento dei controlli di stato* con *Richiedi che i branch siano aggiornati* e i controlli
   `Build & test (ubuntu-latest)`, `Build & test (windows-latest)`, `Build & test (ubuntu-24.04-arm)`,
   `Integration tests (windows-latest, part 2 of 3)`, `Integration tests (windows-latest, part 3 of 3)`,
   `Dependencies, release scripts, plugin SDK package`, `Docker image + Compose (SQLite and PostgreSQL)`, `Aspire AppHost (PostgreSQL
   profile)` e `cca` (la [verifica del CCA](#the-cca-check)), ciascuno da GitHub Actions; *Blocca i push forzati*. Non rendere
   obbligatorio `Build & test (macos-latest)` (macOS viene eseguito solo per i push su `main`, per il gate di release e per le
   esecuzioni manuali, mai per una pull request, quindi un controllo macOS obbligatorio bloccherebbe ogni pull request) né
   `CodeQL (C#)` (viene eseguito solo per le pull request verso `main`).
   Un elenco delle esenzioni vuoto significa che le regole valgono per tutti, proprietario incluso. Se l'unico manutentore rimane bloccato, aggiungi il proprietario *solo per le pull
   request*, mai *Sempre*.
2. **Set di regole per i tag** `release-tags` per `v*`: *Limita gli aggiornamenti*, *Limita le eliminazioni*, *Blocca i push forzati*; lascia *Limita le creazioni*
   deselezionato (la pipeline crea i tag con `GITHUB_TOKEN`). Esenzione: il proprietario, *Sempre*, solo per eliminare un tag errato mai
   rilasciato.
3. **Impostazioni di Actions**: *Permessi del workflow* **Permessi di lettura dei contenuti e dei pacchetti del repository**; *Consenti a GitHub Actions di creare e
   approvare pull request* deselezionato; approvazione più restrittiva per i workflow delle pull request dai fork dei contributori esterni; solo runner ospitati
   da GitHub. Un runner self-hosted conserva lo stato tra i processi, quindi una singola pull request dannosa potrebbe lasciare qualcosa che comprometta un successivo processo
   di release; i runner ospitati da GitHub vengono eliminati dopo ogni processo.
   GitHub blocca `pull_request_target` nei repository pubblici a meno che un criterio sugli eventi di Actions non lo consenta: aggiungi
   il criterio del repository *Allow pull_request_target for the CCA check only* (REST: `POST /repos/{owner}/{repo}/actions/policies`)
   con il percorso del workflow `.github/workflows/cla.yml` e gli eventi consentiti `issue_comment` e `pull_request_target`. Nessun
   altro workflow può usare `pull_request_target` (`scripts/ci/check-workflows.py`), e senza il criterio la verifica del CCA non si
   avvia mai.
4. **Sicurezza del codice**: avvisi e aggiornamenti di sicurezza di Dependabot, scansione dei segreti con protezione dei push, scansione del codice; poi la variabile
   del repository `CODE_SCANNING_ENABLED` = `true`.
5. **Ambienti** `test` (nessun revisore), `prerelease` e `release` (revisori obbligatori: il proprietario, in seguito i manutentori; *Impedisci
   l'autorevisione* disattivato finché c'è un solo manutentore; gli amministratori **non** possono aggirare le regole), ciascuno limitato ai branch `main` e
   `release/*` e al tag `v*`. Creali **prima** del passaggio 7: GitHub crea senza avvisare un ambiente non protetto quando un workflow fa riferimento a
   un ambiente che non esiste.
6. **Esecuzione di prova**: *Esegui workflow*, `prerelease`, la prossima versione beta, *Esecuzione di prova* selezionato; la fase di test deve risultare verde.
7. **Abilita la pubblicazione**: la variabile del repository `RELEASE_PUBLISHING_ENABLED` = `true`.
8. **Prima beta** ([Pubblicare una beta](#publishing-a-beta)): `v0.9.0-beta.1`.
9. **GHCR** dopo la prima beta: rendi pubblico il pacchetto `ghcr.io/<owner>/contextindex`, collegalo al repository e assegna al
   repository il permesso *Scrittura* in *Gestisci l'accesso di Actions*.
10. Facoltativo: **Release immutabili** (*Impostazioni → Generali → Release*, dove disponibile).
11. **Verifica CCA**: il segreto `PERSONAL_ACCESS_TOKEN` per `cla.yml` ([sopra](#the-cca-check)).

## Segnalare vulnerabilità {#reporting-vulnerabilities}

Segnala le vulnerabilità in privato ai manutentori (consulta la politica di sicurezza del repository) invece di aprire una segnalazione pubblica.

## Pagine correlate {#related-pages}

- [Test](./testing.md)
- [Migrazioni del database](./database-migrations.md)
- [Aggiornamento](../installation/upgrading.md)
- [Aggiornamenti](../administration/updates.mdx)

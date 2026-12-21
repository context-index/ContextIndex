---
title: "Documentazione e screenshot"
description: "Come viene creato, scritto e tradotto questo sito di documentazione, come il componente Screenshot verifica la numerazione e come il generatore di screenshot crea le immagini del sito e del README a partire dall'applicazione reale."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Questo sito fa parte del repository: le pagine, gli screenshot e il generatore che li crea sono versionati insieme al codice, così una
modifica a una schermata e il relativo aggiornamento della documentazione possono rientrare in un'unica pull request. Questa pagina spiega come funzionano i vari elementi. La versione
breve per chi scrive è `docs-site/README.md`.

## Il sito {#the-site}

| Elemento | Dettagli |
|---|---|
| Generatore | [Docusaurus](https://docusaurus.io/) 3 con TypeScript, in `docs-site/`. Le versioni sono fissate esattamente (`.npmrc` contiene `save-exact=true`) e incluse nei commit insieme a `package-lock.json`. |
| Node.js | 20 o successivo (`engines` in `package.json`; per lo sviluppo si usa Node 24). Il sito è l'unica parte del repository che richiede Node. |
| Lingue | Le nove lingue del prodotto (`LOCALES` in `docusaurus.config.ts`): l'inglese è la lingua di origine, l'arabo si legge da destra a sinistra. |
| Offline | Il sito non carica font, script o servizi di ricerca da terze parti; solo gli screenshot provengono dal loro repository pubblico su GitHub (vedi [Dove si trovano le immagini](#where-the-images-live)). I font sono i file del prodotto stesso (inclusi durante la compilazione da `src/ContextIndex.Web/wwwroot/fonts`), la ricerca usa un indice locale creato insieme al sito ([@easyops-cn/docusaurus-search-local](https://github.com/easyops-cn/docusaurus-search-local)) e non sono presenti strumenti di analisi del traffico. |
| Indicizzazione | `noIndex: true` finché il sito è in anteprima: ai motori di ricerca viene chiesto di non indicizzarlo. |
| Rigorosità | `onBrokenLinks`, `onBrokenAnchors`, `onDuplicateRoutes` e gli hook per i link e le immagini Markdown sono tutti impostati su `throw`: un link o un'ancora non validi fanno fallire la compilazione. |

### Comandi {#commands}

```bash
cd docs-site
npm ci                            # once, and after package-lock.json changes
npm run start                     # English at http://127.0.0.1:3000/, reloads on every change
npm run start -- --locale ar      # one other language (de, fr, es, it, pt, tr, el, ar)
npm run build -- --locale en      # build English only: fast, and checks every link
npm run build                     # all nine languages into docs-site/build
npm run serve                     # serve the build with the language switcher at http://127.0.0.1:3000/
npm run typecheck                 # TypeScript check of the configuration and components
```

Il server di sviluppo mostra una lingua alla volta; il sito compilato le include tutte (tedesco in `/de/`, arabo in `/ar/` …). Esegui
`npm run build -- --locale en` prima di ogni commit e la compilazione completa con `npm run build` prima di una pull request.

### Configurazione {#configuration}

All'inizio di `docs-site/docusaurus.config.ts`:

| Impostazione | Significato |
|---|---|
| `LICENSE_URL` | La destinazione del link **Licenza** nell'intestazione e nel piè di pagina: il testo pubblicato della licenza, `https://github.com/context-index/ContextIndex/blob/main/LICENSE.md` (CISAL 1.1). |
| `SITE_URL` | L'URL pubblico del sito, `https://docs.contextindex.ch` (GitHub Pages); variabile d'ambiente `DOCS_URL` per un'altra distribuzione. |
| `BASE_URL` | Il percorso di base, `/` (il sito è `https://docs.contextindex.ch/`); variabile d'ambiente `DOCS_BASE_URL`. |
| `LOCALES` | Le lingue; `localeConfigs` ne imposta le etichette, la lingua HTML (`de-CH` per il tedesco) e la direzione (`rtl` per l'arabo). |

### Struttura {#structure}

| Percorso | Contenuto |
|---|---|
| `docs/` | Le pagine in inglese, una cartella per sezione: `getting-started`, `installation`, `user-guide`, `administration`, `plugins`, `developer-guide`, `cli`, `mcp`, `http-api`, `troubleshooting`, `benchmarks`, `about` |
| `sidebars.ts` | L'architettura dell'informazione: una barra laterale per ogni scheda di sezione, tutte le pagine nell'ordine di lettura. Ogni nuova pagina va aggiunta qui. |
| `i18n/<locale>/` | Traduzioni (vedi [Traduzione delle pagine](#translating-pages)) |
| `src/css/` | L'aspetto del sito web (contextindex.ch), ripreso 1:1: `fonts.css` (i font, caricati da `src/ContextIndex.Web/wwwroot/fonts`), `tokens.css` (i token dei colori, chiaro e scuro) e `site.css` (barra superiore e piè di pagina); `custom.css` collega il tema di Docusaurus a questi token e definisce l'aspetto di navigazione, tabelle, avvisi, codice e degli stili `ci-ui` e `ci-msg` |
| `src/components/` | `Screenshot` (screenshot che si adattano al tema e alla lingua e verificano i propri indicatori numerati) e `MadeInSwitzerland` (la riga nel piè di pagina) |
| `src/theme/` | Due estensioni del tema: `Navbar` (la barra superiore del sito web, le schede di sezione che restano visibili durante lo scorrimento e la ricerca) e `Footer` (il piè di pagina del sito web) |
| `src/pages/` | La pagina iniziale; `/docs` reindirizza a essa |
| `src/data/screenshots.json` | Scritto dal generatore di screenshot: dimensioni, tipo e indicatori numerati di ogni screenshot. Non modificarlo mai a mano. |
| `screenshots/` | Ignorata da Git, serve solo per lavorare sugli screenshot: le immagini del generatore, scaricate dal branch `docs-screenshots` (vedi [Dove si trovano le immagini](#where-the-images-live)) |
| `scripts/` | Tra gli altri, i controlli degli screenshot, `check-screenshots.mjs` e `check-built-images.mjs`, e `fetch-screenshots.mjs` (vedi [Dove si trovano le immagini](#where-the-images-live)) |
| `static/img/brand/` | Copie dei loghi da `docs/brand` |

## Scrittura delle pagine {#writing-pages}

La documentazione è scritta come il manuale di un dispositivo: ogni schermata, ogni controllo, ogni impostazione e ogni messaggio, con la relativa
causa e soluzione, in modo comprensibile sia per gli utenti sia per i nuovi sviluppatori.

- **Front matter**: `title` e `description`. La descrizione è una sola frase; è anche l'estratto mostrato nei risultati di ricerca. Usa `.mdx` quando la
  pagina importa componenti (gli screenshot), `.md` negli altri casi.
- **Una pagina per schermata** nella guida utente, nell'ordine della navigazione del prodotto: a cosa serve la schermata e dove trovarla, uno
  screenshot con indicatori numerati, un elenco numerato che spiega ogni numero, poi dettagli, impostazioni, messaggi e soluzioni, casi
  d'uso e pagine correlate. Le pagine di riferimento (CLI, MCP, API HTTP) seguono il codice: ogni comando, opzione, strumento ed errore.
- **Riporta esattamente i testi del prodotto.** Le etichette provengono da `src/ContextIndex.Web/Resources/SharedResource.resx` (i testi in inglese), i messaggi
  dal codice (`ServiceMessages.cs`, i file delle risorse, le eccezioni). Contrassegna le etichette dell'interfaccia con `<span class="ci-ui">…</span>`
  e i messaggi citati con `<span class="ci-msg">…</span>`. Non inventare mai comportamenti, limiti, valori predefiniti o messaggi: verifica ciascuno di essi in
  `src/` e `tests/`.
- **Avvisi**: `:::tip`, `:::info`, `:::note`, `:::warning`, `:::danger`, con un titolo tra parentesi quadre: `:::warning[Choose now]`.
- **Le intestazioni** ricevono ancore esplicite, `## The data directory {#the-data-directory}`, così i link continuano a funzionare quando un'intestazione viene
  riformulata o tradotta.
- **I link** tra le pagine sono link Markdown relativi (`../troubleshooting/pgvector-not-available`, `./testing#tests`). La compilazione fallisce
  in presenza di link e ancore non validi.
- **Le pagine ancora da scrivere** mantengono il riquadro informativo «Questa pagina è in fase di scrittura» e l'elenco degli argomenti che tratteranno, così la barra laterale mostra
  l'intero piano.
- **MDX**: le pagine sono in formato MDX, quindi `{` e `<` fuori dal codice vengono interpretati come espressioni JavaScript e tag. Inserisci segnaposto come `{0}`,
  `<path>` o `<plugin>` in segmenti di codice inline.

## Il componente Screenshot {#the-screenshot-component}

```mdx
import Screenshot from '@site/src/components/Screenshot';

<Screenshot
  name="ai-models/card-pinned"
  alt="A second model pinned to the integrated GPU"
  marks={[{n: 1, region: 'pinned'}, {n: 2, region: 'pin-fallback'}, {n: 3, region: 'device'}, {n: 4, region: 'one-slot'}]}
/>
```

| Prop | Significato |
|---|---|
| `name` | Uno screenshot del generatore, per esempio `setup/page`. Deve esistere in `src/data/screenshots.json`. |
| `alt` | Il testo alternativo (tradotto insieme alla pagina). |
| `marks` | Gli indicatori numerati disegnati nell'immagine, con `n` a partire da 1 in ordine, ciascuno con il nome della propria regione. |
| `caption` | Didascalia facoltativa sotto l'immagine. |
| `width` | Larghezza massima di visualizzazione facoltativa in pixel CSS (valore predefinito: la larghezza dell'immagine stessa, limitata dalla colonna). |

Come funziona:

- Renderizza entrambe le varianti del tema e lascia che il CSS mostri quella corrispondente alla modalità colore del sito (`ci-only-light`, `ci-only-dark`).
- La pagina mostra una schermata nella tua lingua se il registro la indica come aggiornata e le aree numerate corrispondono a `marks`. Se la variante manca, è obsoleta o non corrisponde, la pagina mostra un avviso tradotto e mantiene la didascalia. Se un'immagine non può essere caricata, al suo posto compare un testo tradotto con il testo alternativo.
- Ogni immagine rimanda al proprio file a dimensioni intere.

## Il generatore di screenshot {#the-screenshot-generator}

Tutti gli screenshot provengono dall'**applicazione reale**: `tools/showcase` (che non fa parte della soluzione) ospita l'app web reale compilata da questo
repository su una porta di loopback libera con nuove directory dei dati, la controlla con Playwright (Chromium) e compone le immagini.
Prevede due scenari.

### Screenshot della documentazione (`--scenario docs`) {#documentation-screenshots}

```bash
dotnet run --project tools/showcase -c Release -- --scenario docs --postgres-admin "Host=127.0.0.1;Port=5432;Username=postgres"
```

| Opzione | Effetto |
|---|---|
| `--work <dir>` | Cartella di lavoro: directory dei dati, cloni dei progetti di esempio, acquisizioni grezze (`docs-captures`). Valore predefinito: `artifacts/docs-screenshots` (ignorata da Git). |
| `--cache <dir>` | Cache dei modelli (il modello di embedding e i modelli di chat, conservati tra un'esecuzione e l'altra). Valore predefinito: `<work>/cache`. |
| `--site <dir>` | Il sito di documentazione. Valore predefinito: `docs-site`: dimensioni e indicatori in `src/data/screenshots.json`. |
| `--screenshots <dir>` | La copia di lavoro del branch `docs-screenshots` in cui vengono scritte le immagini (`<dir>/img/docs`). Valore predefinito: `<site>/screenshots` (`npm run fetch-screenshots -- --worktree`). |
| `--langs a,b` | Solo alcune delle nove lingue (`en`, `de`, `fr`, `es`, `it`, `pt`, `tr`, `el`, `ar`). Le immagini e le voci JSON delle altre lingue vengono conservate. Senza questa opzione vengono elaborate tutte le lingue. |
| `--docs-steps a,b` | Solo alcuni passaggi, eseguiti in questo ordine: `setup`, `models`, `admin` (il resto della guida utente e l'amministrazione, su una copia dei dati di `models`), `workspace` (la parte Area di lavoro della guida utente, sui dati di `models`), `troubleshooting`. `admin` e `workspace` richiedono una cartella di lavoro in cui sia stato eseguito `models`. Senza questa opzione vengono eseguiti tutti i passaggi. Le acquisizioni e le voci JSON degli altri passaggi vengono conservate. |
| `--reuse-data` | Conserva i progetti di esempio indicizzati dell'esecuzione precedente invece di indicizzarli di nuovo (per lavorare sulle acquisizioni e sui template). |
| `--compose-only` | Non avvia l'app: renderizza nuovamente le immagini a partire dalle ultime acquisizioni. `--only setup/,ai-models/card` limita l'operazione ai nomi che iniziano con questi prefissi. |
| `--postgres-admin <connection string>` | Una connessione con privilegi di superutente a PostgreSQL con pgvector installato. In sua assenza, gli screenshot degli errori di PostgreSQL vengono saltati. |
| `--chat-models id,id` | ID di catalogo dei modelli di chat. Valori predefiniti: `granite-3.3-2b-instruct-q4km` e `qwen2.5-0.5b-instruct-q4km`. |
| `--hash-embeddings` | Ripiego offline per il modello di embedding (deterministico, non semantico). |

Cosa è reale:

- I dati provengono da **progetti pubblici reali** (eShop, OpenIddict, MudBlazor, Spring PetClinic, FastAPI e Gin), clonati con cronologia ridotta a
  commit fissati (`Docs/RealRepositories.cs`) e indicizzati con il modello di embedding reale; i modelli di chat sono modelli locali reali; gli
  stati di errore sono reali (per esempio un ruolo PostgreSQL senza CREATEDB). Vedi [Progetti di esempio](../about/example-projects.md).
- Gli errori di PostgreSQL usano **ruoli temporanei** (`Docs/PostgresFixtures.cs`): non viene disinstallato nulla, i ruoli omonimi che lo strumento
  non ha creato non vengono mai toccati, tutto ciò che crea viene eliminato al termine e il server non viene mai arrestato o riconfigurato.
- Ogni screenshot viene acquisito nelle nove lingue del prodotto, con tema chiaro e scuro, in una finestra di 1200 × 900 con fattore di scala del dispositivo pari a 2.
  La lingua dell'interfaccia viene cambiata tramite il cookie della cultura, come fa il selettore della lingua; l'arabo si legge da destra a sinistra e i suoi
  indicatori sono specchiati.
- Più processi del generatore possono essere eseguiti contemporaneamente, ciascuno con la propria cartella `--work` (e quindi le proprie directory dei dati) e i
  propri `--langs`: gli host usano porte di loopback libere, ogni processo ha il proprio browser, la cache dei modelli può essere condivisa, i ruoli PostgreSQL
  portano un suffisso della cartella di lavoro (mostrati senza di esso) e `screenshots.json` viene unito sotto un file di lock. Compila lo strumento una volta
  (`dotnet build tools/showcase -c Release`) e avvia i processi dal suo output, così non vengono compilati contemporaneamente.
- Uno screenshot che mostrerebbe il nome utente di Windows, il percorso del profilo utente o la cartella di lavoro viene **rifiutato**
  (`Screenshot … would show '…' (a local path or the user name).`). L'amministratore è `admin` / *Amministratore*, come suggerisce la configurazione
  iniziale; non compaiono persone inventate.

### Dove si trovano le immagini {#where-the-images-live}

Le immagini **non sono in main e non fanno parte del sito**: circa 9000 file (nove lingue, due temi) che cambiano a ogni modifica
dell'interfaccia renderebbero più pesante ogni clone e il sito più grande di quanto consenta GitHub Pages. Si trovano nel repository pubblico
`context-index/contextindex-docs-screenshots`, che contiene solo `img/docs/<name>.<lang>.<theme>.webp`, un README e la licenza, con un tag per
ogni rilascio. Ogni pagina rimanda lì alle proprie immagini e il browser le carica nella pagina. main conserva `src/data/screenshots.json`
(dimensioni e indicatori), così il testo non si sposta mentre un'immagine viene caricata.

`docs-site/docs-images.config.json` è l'unico punto che indica dove si trovano le immagini: `repository`, `base` (l'indirizzo, con i segnaposto
`{repository}`, `{owner}`, `{name}` e `{tag}`) e `tags` (il tag di ogni versione; `current` è *Prossima versione*). `src/components/imageUrl.ts`
ne ricava ogni indirizzo.

| Comando (in `docs-site/`) | Uso |
|---|---|
| `npm run check-images` | Controlla senza compilazione che ogni pagina citi solo screenshot registrati che hanno un'immagine. `-- --images <dir>` confronta una cartella con le somme di controllo registrate, `-- --remote` cerca le immagini nei tag del repository delle immagini. |
| `npm run check-built-images` | Apre in Chrome cinque pagine della compilazione completata, una delle quali in arabo e con il tema scuro, e controlla che le immagini si carichino. |
| `npm run check-screenshots` | Conta gli screenshot mostrati da ogni versione prima di ogni compilazione di produzione. |
| `npm run fetch-screenshots` | Una copia delle immagini del generatore (`img/docs` del branch `docs-screenshots`) in `docs-site/screenshots/`, per esaminare le nuove schermate prima della pubblicazione: finché la cartella esiste, il server di sviluppo le mostra in *Prossima versione*. Usa il branch locale quando è più avanti. Opzioni: `--remote`, `--branch`, `--depth 1`, `--ref <ref>`. |
| `npm run fetch-screenshots -- --worktree` | Un worktree Git del branch, per il generatore: esegui lì il commit delle nuove immagini. |

Il workflow `.github/workflows/docs-site.yml` esegue i controlli, compila tutte le lingue e pubblica il sito su GitHub Pages finché il repository è
pubblico. Per una pull request si limita a compilare e controllare.

### Tipi di immagine {#image-types}

| Tipo | Acquisito con | Composizione |
|---|---|---|
| Vista della pagina | `shots.PageAsync(page, variant, name, url, regions, marks, until, below, fade)`: la finestra dall'inizio della pagina fino alla fine della pagina o dell'elemento `until` | La pagina in una finestra del browser (barra del titolo con l'indirizzo, bordo sottile, ombra morbida) sullo sfondo delle immagini del README, larga 1100 pixel CSS. `fade`: la finestra prosegue oltre il bordo inferiore e sfuma nel punto in cui la pagina continua. |
| Vista di dettaglio | `shots.DetailAsync(page, variant, name, selector, regions, marks, pad, focus)`: un singolo elemento, ritagliato con precisione | Sospeso sullo sfondo alle dimensioni originali dell'app, con ampio spazio intorno. `pad`: l'elemento fa parte di una superficie più ampia e riceve un pannello del colore di quella superficie; `focus`: solo la parte intorno alle regioni contrassegnate, con i bordi tagliati che sfumano. |
| Con annotazioni | `regions` e `marks` di una delle due viste | Fino a cinque indicatori: un contorno distanziato dal testo e dai controlli della regione, un contrassegno numerato all'inizio e un velo chiaro sul resto. Da sei in su: solo contrassegni, accanto all'inizio di ogni regione. I contrassegni non coprono mai testo, controlli o altri contrassegni. |

`regions` è un elenco di nomi di regioni e selettori CSS all'interno della pagina o dell'elemento. `marks` è l'elenco dei nomi delle regioni da numerare, in
ordine; in sua assenza, ogni regione viene numerata nell'ordine indicato.

### Aggiunta di uno screenshot {#adding-a-screenshot}

1. Inserisci il codice di acquisizione nello scenario: un metodo per il passaggio in `Docs/DocsScenario.cs` o in un file dedicato in `tools/showcase/Docs/`
   (un file per area mantiene separato il lavoro svolto in parallelo), e registra il passaggio con una riga in `RunAsync`:
   `if (Runs("<step>")) await MyAreaAsync(browser);`.
2. Nel passaggio, avvia un host, itera su `DocsVariant.All` (le lingue dell'esecuzione, chiaro e scuro), apri la pagina e chiama `PageAsync` o
   `DetailAsync` con un nome `<area>/<shot>`, le regioni e gli indicatori. Usa attributi `data-testid` o selettori stabili per le
   regioni.
3. Esegui solo il tuo passaggio: `--docs-steps <step>`. Il generatore unisce le sue voci a quelle di `src/data/screenshots.json` e lascia le altre
   invariate.
4. Usa l'immagine con `<Screenshot name="<area>/<shot>" marks={…} />` e spiega ogni numero in un elenco numerato sotto di essa.
5. Esamina le varianti di ogni immagine (`screenshots/img/docs/<name>.<lang>.<theme>.webp`) prima di includerle in un commit: le immagini in
   `docs-site/screenshots` (branch `docs-screenshots`), `screenshots.json` in main; esegui prima il push del branch.

Per lavorare sui template, `--compose-only --only <area>/` renderizza nuovamente le immagini a partire dalle acquisizioni in pochi secondi. Il template di composizione è
`tools/showcase/templates/docs/shot.html`, renderizzato da `Docs/DocsComposer.cs` e codificato in WebP
(qualità 80, a colori completi: un PNG con tavolozza creerebbe bande nello sfondo e nelle ombre).

### Immagini di presentazione del README (scenario predefinito) {#readme-showcase-images}

Senza `--scenario`, il generatore crea le immagini promozionali del README del repository in `docs/images/showcase`:

```bash
dotnet run --project tools/showcase -c Release
```

Popola i dati iniziali con sette progetti dimostrativi **inventati** (`Corpus/`, `demo-content/`: sorgenti generate per ogni stack, più ADR, runbook e
codice scritti a mano), li indicizza, esegue ricerche REST e chiamate MCP reali e acquisisce la dashboard, la ricerca, il grafo, la pagina Sviluppatori, i modelli, la chat
e una pagina in arabo. La Chat IA in queste immagini segue un copione (`ShowcaseChatBackend.cs`, etichetta del modello «Risposte demo predefinite»); le sue
citazioni rimandano ai passaggi restituiti dal recupero reale.

| Opzione | Effetto |
|---|---|
| `--work <dir>` | Valore predefinito: `artifacts/showcase` |
| `--out <dir>` | Cartella di destinazione dei PNG. Valore predefinito: `docs/images/showcase` |
| `--reuse-data` | Avvia usando la directory dei dati già presente nella cartella di lavoro |
| `--steps a,b` | Acquisisce solo alcuni passaggi (`dashboard`, `search`, `graph`, `developers`, `models`, `chat`, `arabic`) |
| `--compose-only`, `--only hero,bento` | Renderizza solo le composizioni, oppure solo alcune di esse |
| `--hash-embeddings`, `--cache <dir>` | Come nello scenario della documentazione |

Le composizioni sono `hero`, `devices`, `perspective`, `floating`, `highlight` e `bento`, ciascuna come `<name>-light.png` e
`<name>-dark.png`; `tools/showcase/README.example.md` mostra come un README le incorpora con `<picture>` e sorgenti per il tema chiaro e scuro. I
template usano i colori del marchio, i font del prodotto e le composizioni di logo e logotipo da `docs/brand`.

## Traduzione delle pagine {#translating-pages}

L'inglese è la lingua di origine. Una traduzione è una copia del file inglese nello stesso percorso sotto `i18n/<locale>/`:

```text
docs-site/docs/getting-started/first-run-setup.mdx
docs-site/i18n/de/docusaurus-plugin-content-docs/current/getting-started/first-run-setup.mdx
```

| File | Traduce |
|---|---|
| `i18n/<locale>/docusaurus-plugin-content-docs/current/…` | Le pagine |
| `i18n/<locale>/docusaurus-plugin-content-docs/current.json` | Le etichette della barra laterale |
| `i18n/<locale>/docusaurus-theme-classic/navbar.json`, `footer.json` | L'intestazione e il piè di pagina |
| `i18n/<locale>/code.json` | I testi dei componenti e delle pagine React |

Una pagina senza traduzione viene mostrata in inglese anche nella lingua selezionata, quindi puoi completare una lingua pagina per pagina. Dopo aver modificato i
testi dei componenti, della barra di navigazione o del piè di pagina, aggiorna i file JSON con `npm run write-translations -- --locale de` (mantiene
le traduzioni esistenti e aggiunge le nuove chiavi con il testo inglese).

Convenzioni:

- **Ogni lingua si rivolge al lettore in modo informale**, come fa il prodotto (vedi [Localizzazione](./localization.md#translation-rules)):
  tedesco «du» e ortografia svizzera (senza «ß»), italiano «tu», spagnolo «tú», francese «tu», greco «εσύ», portoghese «tu»; il turco mantiene il registro formale
  attuale fino alla sua conversione. **Arabo**: arabo standard moderno.
- **Le etichette dell'interfaccia** vanno scritte esattamente come appaiono nel prodotto in quella lingua: prendile da
  `SharedResource.<lang>.resx`, così la documentazione corrisponde a ciò che appare sullo schermo.
- Mantieni invariati codice, comandi, identificatori, chiavi di configurazione, nomi di file, URL, chiavi del front matter, prop dei componenti (`name`, `region`),
  ancore dei titoli, tipi di avviso e struttura Markdown. Traduci `title`, `description`, `alt`, `caption`, i
  titoli degli avvisi e il testo.
- Rivedi ogni traduzione: struttura intatta, link e ancore funzionanti (`npm run build` li verifica), nessuna aggiunta o omissione.

## Versioni {#versions}

Il sito conserva una versione della documentazione per ogni versione minore (0.9, 0.10, …). `/docs/…` è l'ultimo rilascio, `/docs/0.9/…` uno precedente e `/docs/next/…` le pagine di `main` (*Prossima versione*). Il menu delle versioni sotto la barra superiore passa dall'una all'altra e resta sulla stessa pagina quando entrambe le versioni la contengono. Finché non è stata creata nessuna versione, il sito non ha versioni e `/docs` è `main`.

- **Quello che modifichi** è sempre `main`: `docs/` e `i18n/<code>/docusaurus-plugin-content-docs/current/`. Una versione creata è una copia congelata; modificala solo per correggere un errore in un rilascio già pubblicato e modifica anche `main`.
- **La creazione** avviene una volta per rilascio, nella pull request con le sue note di rilascio ([Creare la versione della documentazione](./contributing.md#documentation-version)): `npm run docs-version -- cut <release>` copia le pagine, le traduzioni, le barre laterali e gli screenshot mostrati dalle pagine. Un rilascio successivo della stessa versione minore (una beta, il rilascio stabile, una patch) aggiorna questa copia.
- **I componenti** (`src/components`, `src/theme`) sono condivisi da tutte le versioni, perché una versione creata non viene compilata dal proprio codice sorgente: mantieni compatibili le loro proprietà.
- **Gli screenshot** non fanno parte del sito, quindi una versione aggiunge solo le proprie pagine. `docs-images.config.json` indica il tag del repository delle immagini mostrato da ogni versione; una versione conserva le proprie immagini quando cambiano quelle di `main`.
- **Le dimensioni.** GitHub Pages accetta un sito fino a 1 GB. Ogni build mostra dove si trovano i byte e fallisce oltre 950 MB (`DOCS_MAX_SITE_MB`); compila allora meno versioni (`DOCS_ONLY_VERSIONS`, elenco separato da virgole; `current` è *Prossima versione*).
- **L'applicazione** apre le pagine della propria versione (`ContextIndex:Documentation:Version` lo cambia; [Riferimento della configurazione](../administration/configuration-reference#documentation)).

## Aggiornamento di Docusaurus {#upgrading-docusaurus}

Aggiorna con criterio: scegli versioni rilasciate da almeno due settimane, modifica `package.json`, esegui `npm install`, `npm run build` e
verifica le pagine con il tema chiaro, con il tema scuro e in Arabo.

## Pagine correlate {#related-pages}

- [Sistema di design](./design-system.md): i token, i caratteri e l'identità visiva del prodotto riutilizzati dal sito.
- [Localizzazione](./localization.md): le traduzioni del prodotto.
- [Contributi e rilasci](./contributing.md).
- [Progetti di esempio](../about/example-projects.md).

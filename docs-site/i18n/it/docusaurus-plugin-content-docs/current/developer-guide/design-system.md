---
title: "Sistema di design"
description: "Gli elementi costitutivi dell'interfaccia web: fogli di stile, temi, token, contrasto, libreria di componenti, ricerca globale, azioni ed etichette, validazione, Content-Security-Policy e regole dell'interfaccia."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

L'interfaccia web (`src/ContextIndex.Web`) è una console per sviluppatori realizzata con CSS puro e componenti Razor, senza un framework
per l'interfaccia utente. Questa pagina ne descrive gli elementi costitutivi e le regole. Il riferimento dal vivo è la pagina **`/ui-kit`**, riservata agli amministratori, che
mostra ogni componente nel tema in uso (il tema chiaro, oppure il tema di un plugin scelto nel selettore del tema).

## File {#files}

| File | Scopo |
|---|---|
| `wwwroot/css/tokens.css` | Token di design (proprietà personalizzate `--ci-*`) del tema chiaro, l'unico tema di ContextIndex (`:root`, `[data-theme="light"]`) |
| `wwwroot/css/fonts.css` | Regole `@font-face` dei caratteri ospitati localmente in `wwwroot/fonts` (SIL OFL 1.1, vedi [Localizzazione: Caratteri](./localization.md#fonts)) |
| `wwwroot/css/base.css` | Stili predefiniti degli elementi, indicatore di focus, selezione, barre di scorrimento, movimento ridotto (le animazioni terminano subito, le transizioni sono disattivate), link per saltare al contenuto |
| `wwwroot/css/layout.css` | Struttura dell'applicazione (barra laterale, pannello a scomparsa, barra superiore), contenitore della pagina, griglie delle pagine, scheda di accesso, regole di stampa |
| `wwwroot/css/forms.css` | Campi, etichette, campi di input, elenchi a discesa, caselle di controllo e interruttori, pulsanti di opzione, gruppi di campi, griglie dei moduli |
| `wwwroot/css/utilities.css` | Piccole utilità per il layout e il testo (`ci-stack`, `ci-cluster`, `ci-grid`, `ci-mono`, `ci-muted` …) e regola Cytoscape dell'esploratore del grafo |
| `wwwroot/css/tables.css` | [Tabelle responsive](#responsive-tables): priorità delle colonne (`ci-col-*`), valori uniti (`ci-merge-*`), valori troncati (`Truncated`) e azioni sulle righe (`RowActions`), in base alla larghezza del contenitore della tabella |
| `wwwroot/css/rtl.css` | Ciò che le proprietà logiche non possono esprimere per le pagine da destra a sinistra (vedi [Localizzazione: Da destra a sinistra](./localization.md#right-to-left-arabic)) |
| `wwwroot/css/motion.css` | Il [catalogo delle animazioni](#motion): le quindici animazioni di caricamento, le relative versioni con movimento ridotto e la pausa fuori dallo schermo |
| `wwwroot/js/theme-init.js` | Applica il tema prima del primo rendering (`data-theme`, `data-ci-theme` su `<html>`: la scelta memorizzata, il tema scuro di un plugin su un sistema operativo scuro, altrimenti quello chiaro; la migrazione della vecchia scelta del tema scuro) e `ci-rm` con `prefers-reduced-motion` |
| `wwwroot/js/motion.js` | Mantiene aggiornato `ci-rm`, mette in pausa le animazioni fuori dallo schermo (`data-offscreen`) o in una scheda nascosta (`ci-tab-hidden`), incluse quelle SMIL |
| `wwwroot/js/ci.js` | Modulo ES: tema, appunti, utilità per `<dialog>`, scorciatoie da tastiera, focus mobile, utilità per listbox e palette, spostamento del grafo |
| `wwwroot/js/graph-explorer.js` | L'esploratore del grafo |
| `wwwroot/js/api-docs-csp.js` | Assegna agli elementi di stile creati dal riferimento API il nonce della pagina (vedi [Content-Security-Policy](#content-security-policy)) |
| `Components/UI/*` | La libreria di componenti (namespace `ContextIndex.Web.Components.UI`) |
| `*.razor.css` | Stili circoscritti al componente (isolamento CSS). Le pagine racchiudono il markup in `<div class="ci-page">` affinché `::deep` funzioni. |

`Components/App.razor` carica `tokens.css`, `fonts.css`, `base.css`, `layout.css`, `forms.css` e `utilities.css` in quest'ordine, poi
gli stili circoscritti raccolti nel bundle (`ContextIndex.Web.styles.css`) e infine `rtl.css`.

## Temi {#themes}

ContextIndex ha un solo tema proprio, il **tema chiaro** (`tokens.css`). Ogni altro tema è di un plugin
([Plugin](../administration/plugins), tipo `theme`), per esempio il plugin
[Dark Mode](../plugins/dark-mode.mdx): i suoi token di colore sostituiscono quelli del tema chiaro su
`<html data-ci-theme="<plugin id>/<theme id>">` (`/plugin-themes.css`, scritto dall'host), e `data-theme` è la sua base (`light` o `dark`).
Quindi ogni colore che cambia da un tema all'altro è un token di colore, comprese le parti dei token composti (`glow-1`, `glow-2` di
`--ci-glow`, `shadow-color` di `--ci-shadow-overlay`).

`App.razor` scrive su `<html>` i temi dei plugin offerti in quel momento (`data-ci-themes="<id>=<base> …"`, `data-ci-dark-theme`: il primo con
una base scura) e il color scheme dei meta (`light`, oppure `light dark` con un tema scuro di un plugin). `theme-init.js` applica, prima del
primo rendering: il tema del plugin memorizzato (`localStorage` `ci-theme-plugin`, la sua base in `ci-theme`) finché viene offerto; altrimenti,
senza una scelta esplicita, il tema scuro di un plugin su un sistema operativo scuro; altrimenti il tema chiaro, anche su un sistema operativo
scuro (niente controlli dei moduli o barre di scorrimento scuri su pagine chiare). Un tema memorizzato che non viene offerto resta memorizzato.
Il tema scuro delle versioni precedenti (`ci-theme` `dark` senza un tema di un plugin) passa al tema scuro del plugin, oppure al tema chiaro con
un avviso mostrato una sola volta (`ci-theme-notice`, il componente `ThemeNotice`). Il selettore del tema (`ThemeToggle`) elenca il tema chiaro
e i temi dei plugin e, senza un tema scuro di un plugin, *Tema scuro*, che apre `DarkModePluginDialog` (la voce del plugin nel catalogo dei
plugin per gli amministratori); il pulsante delle pagine di accesso (`StaticThemeToggle`) esiste solo con un tema scuro di un plugin.

Il movimento ridotto (`prefers-reduced-motion`, `ci-rm`) e i colori forzati (`forced-colors: active`) valgono in ogni tema.

## Token {#tokens}

| Gruppo | Token |
|---|---|
| Superfici | `bg`, `sidebar`, `surface`, `surface-2`, `surface-3`, `inset`, `hover`, `selected`; bordi `border`, `border-subtle`, `border-strong`, `border-focus`; `control-border` per i controlli dei moduli |
| Testo | `text`, `text-strong`, `text-2`, `text-muted`, `text-dim` |
| Accento | `accent` (verde petrolio), `accent-2` (viola, usato con parsimonia), `on-accent`, varianti tenui e per i bordi, `inverse-*` |
| Marchio | `brand-frame`, `brand-lines`, `brand-dot`, `brand-word`, `brand-word-accent` adattati al tema (la variante chiara del simbolo e del logotipo; un tema scuro imposta i colori della variante scura) e la palette fissa `brand-mint`, `brand-paper`, `brand-violet`, `brand-teal`, `brand-ink`, `brand-violet-deep`. Sono usati solo dai componenti del marchio. |
| Stato | `success`, `info`, `warning`, `error`, ciascuno con `-text`, `-soft` e `-border` |
| Codice ed evidenze | `code-bg`, `code-text`, `line-number`, `line-highlight`, `evidence-line`, `mark-*` |
| Grafici | `chart-1` … `chart-4`, `chart-error`, `chart-grid`, `chart-axis` |
| Tipografia | `font-ui` (Inter), `font-mono` (JetBrains Mono), `font-display` (Space Grotesk); dimensioni `text-xs` … `text-xl` |
| Effetti | `grid-line`, `glow-1` e `glow-2` (i colori di `glow`), `hero-bg`, `hero-border`, `scrim`, `shadow-color` (di `shadow-overlay`), `scrollbar` |
| Spaziatura, raggio, animazioni | `space-1` … `space-8`, `radius-sm` … `radius-xl`, `radius-pill`, `duration`, `ease`; `motion-shine` (il riflesso dello scheletro di caricamento, adattato al tema) e `motion-glow` (l'intensità del bagliore dell'alone per le attività lunghe) |
| Layout | `sidebar-w`, `sidebar-w-collapsed`, `topbar-h`, `content-max`, `control-h` (`-sm`, `-lg`) |

Negli stili dei componenti usa i token, mai colori letterali.

### Contrasto (WCAG 2.2 AA) {#contrast}

Ogni token di testo viene verificato su ogni token di superficie (4,5:1), e gli elementi non testuali (bordi dei controlli, indicatore di focus, indicatori di stato ed elementi dei
grafici) sulle superfici su cui si trovano (3:1): 122 coppie, nessuna verifica fallita. I valori più bassi:

| Tema | Testo (almeno 4,5) | Elementi non testuali (almeno 3) |
|---|---|---|
| Chiaro | `text-dim` / `line-number` su `surface-3`: 4,77 | `chart-1` su `surface`: 3,30 |

Quando un token cambia, verifica di nuovo le coppie. Il tema di un plugin viene verificato dal suo plugin (il plugin Dark Mode verifica le
stesse coppie).

## Marchio {#brand}

Il simbolo, le composizioni del logo e le icone si trovano in `docs/brand` (il relativo `README.md` è la guida al marchio: file, colori, logotipo, spazio di rispetto e
dimensioni minime). Usa i file così come sono; non ridisegnarli, non cambiarne i colori e non modificarne le proporzioni. Nell'interfaccia i colori del marchio sono i
token `--ci-brand-*`, quindi il simbolo usa la variante chiara nel tema chiaro e quella scura nel tema scuro di un plugin. Il logotipo usa
Space Grotesk SemiBold, sempre in caratteri latini, anche nelle pagine in arabo.

Le immagini raster distribuite dall'app web (`favicon.ico`, `favicon-*.png`, `apple-touch-icon.png`, `icon-192.png`, `icon-512.png`,
`site.webmanifest` in `wwwroot`) sono generate da `favicon.svg` e `app-icon.svg`: quando cambia un file sorgente, rigenerale alle
dimensioni esatte in pixel. Il sito della documentazione usa copie delle composizioni del logo in `docs-site/static/img/brand`.

## Componenti {#components}

| Gruppo | Componenti |
|---|---|
| Struttura | `AppShell`, `SideNav` (`NavCatalog`), `TopBar` (con `GlobalSearch`), `Breadcrumbs` (`ShellState`), `ProjectSwitcher`, `UserMenu` (`HasNews`: un punto sull'avatar e *Novità* accanto a *Note di rilascio* dopo un aggiornamento), `ThemeToggle`, `StaticThemeToggle`, `LanguageSwitch`, `MadeInSwitzerland`; `WhatsNewNotice` (`Components/Shared`, l'avviso «ContextIndex è stato aggiornato» mostrato una sola volta sopra le notifiche toast) |
| Marchio | `BrandMark` (varianti `Auto`, `Dark`, `Light`, `Mono` tramite `BrandTheme`), `BrandWordmark`, `BrandLogo` (la composizione orizzontale), `AssistantMark` (il simbolo dell'assistente IA: il simbolo del marchio con una scintilla al posto del punto; `Simplified` per 20 px e meno, `Active` fa pulsare la scintilla, salvo quando il movimento è ridotto; l'icona lineare `Icons.Assistant` per la navigazione) |
| Elementi di base | `Button`, `Icon` (`Icons`), `Badge`, `StatusChip`, `CertaintyBadge`, `Callout`, `Kbd`, `Avatar`, `Card`, `Section`, `PageHeader`, `StatTile`, `ProgressBar` (indicatori: utilizzo, qualità, memoria), `Tooltip`, `InfoHint` (un pulsante (i) con un popover: motivi e spiegazioni che altrimenti sarebbero un paragrafo per riga), `Disclosure` (una sezione chiusa finché non la si apre: dettagli delle schede, "Mostra tutti i dispositivi"), `Highlight` |
| Animazioni | `IndexScan`, `FrameSweep`, `Breathe`, `Orbit`, `SparkMorph`, `Assemble`, `ThinkingShimmer`, `SourcesFlyIn`, `Constellation`, `StreamCaret` (`StreamText`), `Skeleton`, `TypingIndicator`, `ModelWarmupMeter`, `LogoProgress`, `AuraBorder` - vedi [Animazioni](#motion) |
| Campi di input | `TextField`, `NumberField`, `Select`/`SelectOption`, `Checkbox` (anche come interruttore), `RadioCards`, `SegmentedControl`, `TabBar`, `Tabs`/`TabPanel`, `FilterChip`, `SearchField`, `PathInput` |
| Dati | `DataTable` con `SortHeader` e `Pagination` (10/25/50), `RowActions`/`RowAction` e `Truncated` ([tabelle responsive](#responsive-tables)), `BarChart`, `LineChart` (`ChartSeries`, `ChartPoint`), `StackedBar` (`StackSegment`), `Sparkline`, `ActivityList` |
| Codice ed evidenze | `CodeBlock`, `CopyButton`, `SourceRef`, `SearchResultCard`, `EvidencePanel`, `TokenBudgetMeter`, `Stepper` |
| Grafo | `DependencyGraph`: pulsanti dei nodi sovrapposti ad archi SVG, stili per il grado di certezza (verificato, documentato, inferito, sconosciuto), zoom, adattamento alla vista e spostamento, un elenco di ripiego sotto i 720 px |
| Sovrapposizioni e feedback | `Dialog` (`<dialog>` nativo; dimensioni `Small`, `Medium`, `Large` e `Wide`, un dialogo principale-dettaglio che occupa quasi tutta l'area visibile, con pannelli a scorrimento indipendente, a schermo intero sotto i 900 px), `ConfirmService` con `ConfirmHost`, `ToastService` con `ToastHost`, `Drawer`, `Menu`/`MenuItem` |
| Validazione | `ErrorSummary` (`ValidationIssue`, `ValidationField`), `Section ErrorCount`, `Stepper Invalid`, `Error` del campo con `Id` |
| Chat IA (`Components/Shared/Chat`) | `ChatAnswer`, `ChatSources`, `ChatOptionRow`, `ChatUsageView`, `ChatMemoryEditor`, `DownloadRow`, `ModelCapabilityBadges`, `ChatThinkToggle`, `ChatThinkHint`, `ChatModelChip`, `ChatModelPicker` (una listbox ARIA con frecce, Home/End, ricerca durante la digitazione e `aria-activedescendant`, un pannello dal basso sotto i 720 px), `ModelCapabilityIcons`, `HfHitCard`, `HfDetailsPane` |
| Stati | `EmptyState`, `ErrorState`, `AccessDenied`, `StaleIndexNotice`, `DegradedModeNotice` |
| Dati in tempo reale | `PageVisibility` (la Page Visibility API tramite `ci.visibility`) e `Poller` (aggiornamento a intervalli che si interrompe quando la scheda è nascosta ed esegue un aggiornamento quando torna visibile) |

Non aprire mai un dialogo sopra un altro: mostra il passaggio successivo al suo interno.

### Grafici {#charts}

- `LineChart` disegna fino a quattro serie temporali in SVG puro: colori dei grafici 1-4 e tratteggi distinti (mai il solo colore), una
  linea di soglia facoltativa, una legenda con gli ultimi valori, `role="img"` con un riepilogo (valore minimo, medio, massimo e più recente
  per ogni serie) e una tabella dati nascosta visivamente (al massimo 48 righe distribuite a intervalli regolari, includendo sempre il campione più recente). I campioni distanti
  più di `MaxGap` non sono collegati, così i dati mancanti appaiono come un'interruzione. `Fill` colora l'area sotto ogni linea, `Stacked` disegna ogni
  serie sopra le precedenti e `ShowTable` mostra i dati in una tabella visibile e scorrevole al posto del grafico. `Resolution`
  indica cosa rappresenta un punto («Medie orarie»). Le colonne interattive al passaggio del puntatore (60 per grafico) mostrano i valori del rispettivo intervallo temporale, con minimo, massimo
  e 95º percentile quando `ChartPoint` li contiene; le serie con oltre 1.200 punti vengono diradate per colonna di pixel (conservando il primo punto, quello più basso, quello più alto
  e l'ultimo).
- Le tabelle nascoste dei grafici si trovano in un contenitore `visually-hidden`: le tabelle ignorano larghezza e overflow e altrimenti allargherebbero la pagina sui
  telefoni.
- `StackedBar` mostra le parti di un insieme su un'unica barra, con una legenda che ripete ogni parte come testo (le tonalità 2 e 4 sono tratteggiate).
- `TimeRangePicker` (`Components/Shared`) è il filtro temporale di ogni pagina di monitoraggio: intervalli predefiniti da 1 h a 1 anno (quelli più lunghi
  di `MaxDays`, il periodo di conservazione dei dati della pagina, sono disabilitati e riportano il motivo nel titolo; facoltativamente *In tempo reale*) e *Personalizzato*
  con due campi `datetime-local` limitati al periodo di conservazione. Le pagine mantengono `TimeRangeSelection` nella query dell'URL e navigano con
  `replace: true`.

I componenti di monitoraggio si trovano in `Components/Shared`: `SystemIndicator` e `NotificationBell` (barra superiore), `RequestAnalyticsView`,
i pannelli di Monitor di sistema in `Components/Shared/SystemMonitor` e le utilità di formattazione `MonitoringUi`.

## Ricerca globale {#global-search}

Il campo nella barra superiore (`Components/Shared/GlobalSearch`) cerca in tutto ciò che l'utente che ha effettuato l'accesso può vedere. Ctrl+K o ⌘K (oppure `/` nelle
pagine senza un proprio campo di ricerca) vi porta il focus.

- **Schema.** Una combobox ARIA (`role="combobox"`, `aria-expanded`, `aria-controls`, `aria-autocomplete="list"`,
  `aria-activedescendant`) con una listbox composta da sezioni `role="group"` e righe `role="option"`. Il focus rimane nel campo: ↑ e ↓
  spostano l'opzione attiva (in modo ciclico), Invio la apre, Tab e Maiusc+Tab passano alla prima opzione del gruppo successivo o precedente, Esc
  chiude (oppure torna da un singolo gruppo a tutti i risultati). Invio senza un'opzione attiva e l'ultima opzione *Vedi tutti i risultati per
  «…»* aprono la pagina di ricerca con la query. Una regione live con priorità non invasiva annuncia il numero di risultati una volta che tutti i gruppi hanno risposto.
  `ci.js` (`ci.palette`) impedisce le azioni predefinite del browser per questi tasti, chiude quando fai clic o sposti il focus all'esterno, scorre per rendere
  visibile l'opzione attiva e memorizza le ricerche recenti e gli elementi aperti per utente in `localStorage` (`ci-gs-recent:<user>`, sei per ciascuno).
- **Gruppi** (`ContextIndex.Web.QuickSearch`), ciascuno con le stesse autorizzazioni della pagina che apre: *Pagine e impostazioni* (etichette cercate nella lingua
  dell'interfaccia e in inglese; voci di amministrazione riservate agli amministratori), *Azioni*, *Progetti*, *Codice e documentazione* (ricerca per parole chiave
  nei progetti accessibili in lettura), *Entità e simboli*, *Conversazioni della chat* (solo quelle dell'utente, per titolo e domande, mai per risposte),
  *Log* (voci dei log di indicizzazione dei progetti accessibili in lettura: diagnostica delle 5.000 voci più recenti ed errori delle 500
  esecuzioni più recenti, per messaggio, file, fase o componente; percorsi del server oscurati e non ricercabili per i progetti che l'utente non può gestire; una
  voce apre il log della relativa esecuzione filtrato per il suo file), *Chiavi API*, *Modelli* (amministratori: tutti i modelli di chat e di embedding installati;
  altri utenti che hanno effettuato l'accesso: solo i modelli di chat che possono scegliere nella chat, per nome visualizzato, quando la chat è abilitata) e, per gli
  amministratori, *Plugin* (solo i plugin attivi provenienti da un pacchetto approvato e non modificato), *Utenti*, *Client OAuth* e *Registro di audit* (le
  5.000 voci più recenti). Tutte le regole sono verificate da `QuickSearchService` sul server, non dal componente. Al massimo cinque elementi
  per gruppo; *Mostra tutto in …* elenca un gruppo con un massimo di 25 elementi.
- **Prestazioni.** La ricerca di corrispondenze per pagine, impostazioni e azioni avviene subito in memoria. Dopo una pausa di 150 ms, i gruppi che interrogano il database vengono eseguiti al di fuori del
  circuito (`CircuitWork`) e compaiono man mano che rispondono; ogni pressione di un tasto annulla la query precedente. `QuickSearchPerformanceTests`
  misura le prestazioni di ogni gruppo.
- **Layout.** I risultati si aprono sotto il campo, con una larghezza minima di 600 px; sotto i 720 px il campo e i risultati diventano un pannello a schermo
  intero. I titoli seguono la direzione del proprio testo (`dir="auto"`); i percorsi e le righe di codice rimangono da sinistra a destra in arabo. Le corrispondenze sono evidenziate
  con `Highlight`.

## Animazioni {#motion}

Quindici animazioni, ciascuna con **un unico significato fisso**: lo stesso elemento si muove sempre allo stesso modo e nient'altro si muove. Sono realizzate a partire dalla
geometria effettiva del marchio (`docs/brand/README.md` nel repository: la griglia a 64 unità, la geometria semplificata della favicon a 32 px e inferiori) e dai token,
in CSS e SVG puri (SMIL solo per `Orbit` e `SparkMorph`), in `wwwroot/css/motion.css`, e si usano esclusivamente tramite i rispettivi componenti
(`Components/UI`). La pagina di amministrazione `/ui-kit` le mostra tutte, in movimento e con movimento ridotto, nel tema in uso.

| # | Componente | Significato | Dove |
|---|---|---|---|
| A1 | `IndexScan` | Caricamento generico: le linee dell'indice vengono tracciate | Caricamento di pagine e sezioni (`Block`), primo caricamento dopo l'accesso (`Routes` *Autorizzazione in corso*), ulteriori righe di un documento, verifica di un download |
| A2 | `FrameSweep` | Pulsante occupato / breve attesa in linea | `Button Loading` (monocromatico, nel colore del pulsante; anche per l'e-mail dei log, le esportazioni e i metodi di accesso), pulsante di invio delle pagine statiche dell'account dopo una richiesta POST (accesso, autenticazione a due fattori, link di accesso, recupero, configurazione: `js/motion.js` copia `#ci-busy-mark` dal layout), verifica dei percorsi, fase *Ricerca in corso* della ricerca globale, coda della chat, caricamento del modello e ricerca degli strumenti, la finestra di dialogo di riconnessione |
| A3 | `Breathe` | In tempo reale / integro | Vista in tempo reale di Monitor di sistema, visualizzazione in tempo reale delle ultime righe dei Log, fase *Esportazione in corso* di Osservabilità, progetto in modalità di monitoraggio (*Monitoraggio delle modifiche*), endpoint MCP remoto (*In ascolto dei client MCP*) |
| A4 | `Orbit` | Attività in background | `StatusChip Running` (esecuzioni di indicizzazione, anche pianificate; istanze di modello in fase di caricamento) |
| A5 | `SparkMorph` | Inizio della risposta | Avatar della risposta in corso di scrittura: il punto del marchio si trasforma nella scintilla dell'assistente, poi pulsa |
| A6 | `Assemble` | Avvio dell'app | Configurazione al primo avvio mentre il server si riavvia con il database scelto |
| B1 | `ThinkingShimmer` | Il modello ragiona | Fase *Ragionamento in corso* della chat e pannello di ragionamento aperto; passaggio corrente del caricamento di un modello |
| B2 | `SourcesFlyIn` | Recupero delle informazioni | Fasi di ricerca della chat (*Ricerca nelle sorgenti indicizzate*, *Ricerca sul web*, *Lettura di n sorgenti*): una scheda per ogni sorgente recuperata, con animazione eseguita una sola volta |
| B3 | `Constellation` | Calcolo di un grafo | Ricerca in Esplora conoscenza, analisi dell'impatto, traccia, impatto e diagramma di un'entità, esploratore del grafo |
| B4 | `StreamCaret` + `StreamText` | Streaming | Risposta in corso di scrittura: un cursore luminoso e la comparsa graduale delle parole aggiunte dall'ultimo aggiornamento |
| B5 | `Skeleton` | Caricamento dei dati | Tabelle (`DataTable`), report, pagine di analisi e monitoraggio, utilizzo e statistiche, registro di audit |
| B6 | `TypingIndicator` | Il modello scrive | Riga della fase della chat prima delle prime parole, elenco delle conversazioni (*Risposta in corso…*), chip del modello sotto il campo di immissione, passaggio corrente di un caricamento |
| B7 | `ModelWarmupMeter` | Caricamento di un modello locale | Risposta in attesa e scheda del modello (riga compatta): una cella per ogni livello, GPU o CPU, in base all'allocazione effettiva durante il caricamento |
| B8 | `LogoProgress` | Avanzamento determinato | Download di modelli e aggiornamenti, caricamento di plugin sul server, esecuzioni di indicizzazione, embedding, caricamento di un modello finché non se ne conosce l'allocazione |
| B9 | `AuraBorder` | Attività lunga | Risposta che usa gli strumenti del progetto, dopo 8 s; una alla volta (quella più onerosa) |

- **Parole, mai il solo movimento.** Gli stati di caricamento sono regioni di stato con il relativo testo (visibile o per gli screen reader: `IndexScan`,
  `Constellation`, `Assemble`, `Skeleton`, la riga di stato di `SourcesFlyIn`); l'avanzamento usa `role="progressbar"` con `aria-valuenow` e un
  `aria-valuetext` con le stesse parole (`LogoProgress`, `ModelWarmupMeter`); `ThinkingShimmer` è testo vero e proprio; gli elementi grafici stessi sono
  `aria-hidden`. Un `Button` occupato mantiene `aria-busy` e `disabled`; una risposta in streaming mantiene `aria-busy`. Le celle CPU dell'indicatore di preparazione
  sono tratteggiate e la legenda nomina entrambi i dispositivi.
- **Movimento ridotto.** Con `prefers-reduced-motion` (`html.ci-rm`, impostato prima del primo rendering) e all'interno di qualsiasi `.is-reduced` (ogni
  componente dispone di `Reduced`): A1 un'onda lenta di luminosità, A2 il marchio statico, A3 il punto si attenua e torna alla luminosità iniziale, A4 il punto resta nella posizione iniziale, A5 e A6
  il marchio completo, B1 testo semplice, B2 le schede compaiono direttamente, B3 il grafo interamente tracciato, B4 un cursore fermo, B5 e B6 linee ferme, B7 nessun
  lampo, B8 nessuna curva di attenuazione (l'avanzamento continua ad aggiornarsi), B9 un anello fermo senza alone luminoso. Senza script, `base.css` interrompe tutte le animazioni quando si applica
  la media query (le animazioni terminano immediatamente e le transizioni vengono disattivate: `transition-duration: 0s`, non una durata brevissima,
  così una modifica dello stile compare nello stesso fotogramma).
- **Prestazioni.** Trasformazioni e opacità dove l'effetto lo consente (il riflesso, le schede, il punto); le animazioni dei tratti ridisegnano pochi tracciati SVG;
  B9 ridisegna un anello e un alone luminoso sfocato a ogni fotogramma ed è limitato a una sola attività lunga. Nessuna animazione modifica il layout (l'aura viene disegnata
  all'esterno del riquadro del contenuto, la riga della scheda del modello mantiene la propria altezza). `js/motion.js` contrassegna gli elementi radice `.ci-motion` fuori schermo (IntersectionObserver)
  e la scheda nascosta: le loro animazioni CSS e le sequenze temporali SMIL vengono messe in pausa. Le parti cicliche di una stessa animazione condividono un unico periodo (con
  ritardi sfalsati all'interno dello stesso periodo), quindi non perdono mai la sincronizzazione; l'avanzamento segue valori reali, mai un ciclo dimostrativo.
- **Da destra a sinistra.** Gli elementi del marchio non vengono mai specchiati; il riflesso del testo e quello dello scheletro seguono la direzione di lettura, la costellazione viene
  specchiata, gli intervalli di righe delle sorgenti restano da sinistra a destra.
- **Marchio.** Il movimento di parti del marchio è un'eccezione ammessa solo per gli stati di caricamento (`docs/brand/README.md`, «Animazioni di caricamento»);
  il logo statico non viene mai animato.

## Azioni ed etichette {#actions-and-labels}

Azioni e informazioni non devono mai avere lo stesso aspetto:

- **Le azioni sono pulsanti.** Tutto ciò che esegue un'operazione (salva, imposta un valore predefinito, apre un pannello, naviga come invito all'azione) è un
  `Button` (con `Href` quando serve a navigare). `Variant` ne determina il peso visivo: primary per l'azione principale, secondary per le azioni normali,
  ghost per quelle poco evidenziate, danger per quelle distruttive. I pulsanti di attivazione impostano `Pressed` (`aria-pressed`, con un segno di spunta o un'icona
  diversa nello stato attivo, mai il solo colore).
- **Le informazioni sono badge.** `Badge` e `StatusChip` non sono mai interattivi: nessun gestore di clic, nessun link, nessuna tappa nella navigazione con Tab. Indicano lo stato
  accanto alle azioni che lo modificano (il modello predefinito mostra un badge «Predefinito», ogni altro modello un pulsante «Imposta come predefinito»). Accanto ai
  pulsanti, i badge usano le varianti soft o outline.
- **I chip di filtro sono solo filtri.** `FilterChip` è un filtro attivabile (`Pressed`) oppure un filtro applicato con un pulsante di rimozione
  (`OnRemove`); un chip senza nessuna delle due opzioni genera un'eccezione. Non dare a link o pulsanti l'aspetto di pillole o tag.
- Le etichette di origine dei paragrafi della Chat IA (`.ci-origin`) sono informazioni e non ricevono mai il focus; i marcatori delle citazioni nel testo (`P1`,
  `W1`) sono i link.

## Validazione {#validation}

Ogni problema di validazione viene mostrato nel punto in cui si trova e nulla si basa sul solo colore:

- **Campo:** `TextField`, `NumberField`, `Select` e `PathInput` accettano `Error` (o uno `State` di errore): bordo di errore, messaggio sotto il
  campo con un'icona, `aria-invalid="true"` e `aria-describedby` che rimanda al messaggio. Assegna ai campi sottoposti a validazione un `Id` stabile.
- **Sezione:** `Section ErrorCount="n"` disegna il bordo di errore e un indicatore sul lato iniziale (a destra in arabo) e aggiunge un'etichetta «n
  problemi» al titolo (vedi [Localizzazione: conteggi e plurali](./localization.md#counts-and-plurals)).
- **Procedura guidata:** `Stepper Invalid` contrassegna i passaggi con problemi («!» e «Richiede attenzione» al posto del segno di spunta).
- **Riepilogo:** `ErrorSummary Issues=… Attempt=…` è un riquadro di avviso che elenca ogni problema come pulsante «Etichetta: messaggio» che scorre fino al
  campo e gli assegna il focus (`ci.form.focusField`). Quando `Attempt` cambia (un invio non è riuscito), il campo del primo problema riceve il
  focus una sola volta.
- **Le pagine** derivate da `AppComponentBase` dispongono di `ValidationAttempt`, `IssuesFor(new ValidationField(key, label, id), …)` (trasforma le
  chiavi di validazione del servizio in voci del riepilogo nell'ordine del modulo), `IssuesOnlyFor` e `ErrorCountFor(keys)`.
- **I pulsanti di invio restano abilitati.** Invece di disabilitare il pulsante e mostrarne il motivo altrove, l'invio elenca ciò che manca, lo segnala
  e vi sposta il focus. I valori obbligatori vengono segnalati dopo il primo tentativo; i valori non validi durante la digitazione.
- Colori: `error` per bordi e indicatori (contrasto non testuale 3:1: 8,3 nel tema scuro, 4,7 nel tema chiaro su `surface`), `error-text` per i messaggi (9,4 nel tema scuro, 5,9
  nel tema chiaro su `error-soft`).

## Riconnessione {#reconnection}

Quando la connessione in tempo reale con il server (il circuito Blazor) si interrompe, `Components/Layout/ReconnectModal.razor` mostra
una finestra di dialogo modale al posto di quella predefinita del framework, che ignorava il tema (un riquadro bianco con il testo chiaro
del tema scuro).

- **Funziona senza il server.** `App.razor` la inserisce in modo statico in ogni pagina, fuori dall'albero interattivo: i
  testi di tutti gli stati sono nel markup nella lingua dell'interfaccia, il conto alla rovescia come un modello per categoria di plurale
  (`data-retrying`) e i colori sono token del tema, quindi segue `data-theme`, anche dopo un cambio di tema mentre il server non è
  raggiungibile.
- **Stati.** `wwwroot/js/reconnect.js` segue gli eventi `components-reconnect-state-changed` di `blazor.web.js`: riconnessione (A2
  `FrameSweep`), il conto alla rovescia fino al tentativo successivo (le regole del plurale di `PluralRules`, riprodotte nello script),
  *Server non raggiungibile* con **Riprova** e **Ricarica la pagina** quando il framework rinuncia, *Sessione in pausa* con **Riprendi**;
  un circuito che il server non ha più ricarica la pagina.
- **Accessibilità.** Un `<dialog>` nativo aperto con `showModal()` (la pagina dietro diventa inerte), denominato dal titolo e descritto
  dal messaggio. Ogni stato viene annunciato una volta in una regione live cortese (il conto alla rovescia no), il focus passa all'azione
  principale, Esc non la chiude finché manca la connessione e le proprietà logiche la rispecchiano in arabo.
- **Test.** `ReconnectModalTests` (bUnit: i testi in tutte le nove lingue, le forme del conto alla rovescia confrontate con la
  formattazione dei plurali del server) e `ReconnectDialogTests` (E2E: il browser rifiuta le connessioni del circuito; contrasto nel
  tema chiaro, inglese e arabo, lo stato di errore e il ripristino).

## Content-Security-Policy {#content-security-policy}

Ogni pagina dell'applicazione viene servita con una Content-Security-Policy e un nonce specifico per ogni risposta
(`src/ContextIndex.Web/Security/ContentSecurityPolicy.cs`):

```text
default-src 'self'; script-src 'self' 'nonce-…';
style-src 'self' 'unsafe-inline'; style-src-elem 'self' 'nonce-…'; style-src-attr 'unsafe-inline';
img-src 'self' data:; font-src 'self' data:; connect-src 'self' ws://<host> wss://<host>; frame-ancestors 'none'; base-uri 'self';
form-action 'self' <form targets>; object-src 'none'
```

Cosa significa per i componenti:

- **Script**: file in `wwwroot/js` oppure script in linea che includono il nonce (`ContentSecurityPolicy.Nonce(HttpContext)`): lo fanno la mappa delle importazioni di Blazor,
  la pagina di riferimento delle API e la pagina di configurazione. Per gli script non è previsto `'unsafe-inline'`; qualsiasi altro script in linea o
  attributo di gestione degli eventi viene bloccato.
- **Elementi di stile**: fogli di stile di questa origine, elementi `<style>` in linea **con il nonce**, e nient'altro. La finestra di dialogo di riconnessione è quella dell'applicazione ([Riconnessione](#reconnection)),
  quindi Blazor non inserisce mai il foglio di stile in linea della sua finestra predefinita. Il riferimento delle API (Scalar) assegna il nonce agli
  elementi di stile che crea tramite `<meta property="csp-nonce">` e `js/api-docs-csp.js`. Gli elementi `<style>` inseriti senza
  il nonce vengono bloccati.
- **Gli attributi di stile** restano consentiti (`style-src-attr 'unsafe-inline'`): i componenti impostano larghezze, altezze, colori e posizioni dinamici
  (barre di avanzamento, indicatori, grafici, esploratore del grafo) con `style="…"`. Il markup fornito dagli utenti o dai documenti viene sanificato prima del
  rendering (nessun attributo di stile; `SafeMarkdown`, `ChatMarkdown`).
- `style-src 'self' 'unsafe-inline'` è solo il ripiego per i browser senza `style-src-elem` e `style-src-attr` (Chromium prima della versione
  75, Firefox prima della 108, Safari prima della 15.4).
- `form-action` elenca anche l'autorità OIDC e l'origine di reindirizzamento di un client OAuth dove necessario; `connect-src` consente il
  WebSocket del circuito sull'host della richiesta.

I report HTML hanno criteri propri, più restrittivi: il report di riepilogo (`ReportService.HtmlContentSecurityPolicy`) e il report di diagnostica
(`DiagnosticsHtmlReport.ContentSecurityPolicy`) consentono solo il proprio foglio di stile tramite il relativo hash
(`ContentSecurityPolicyHash.Sha256`, calcolato sul testo con terminazioni di riga LF), `img-src data:` e nient'altro, e vengono serviti
con `sandbox` (nessuno script, nessun accesso alla stessa origine).

## Regole {#rules}

- **Solo dati reali.** I componenti non mostrano mai valori di esempio; le funzionalità non disponibili nel backend sono nascoste o disabilitate con una
  spiegazione.
- **Mai il solo colore.** Stato, certezza e validazione usano un'icona e un testo oltre al colore.
- **Tastiera.** Ogni azione è raggiungibile da tastiera; i widget compositi (controlli segmentati, schede, menu) usano un focus mobile con i
  tasti freccia; Ctrl/⌘+K apre la ricerca globale, `/` assegna il focus al campo di ricerca della pagina (altrimenti alla ricerca globale); le finestre di dialogo trattengono il focus
  al proprio interno e lo restituiscono alla chiusura.
- **Nomi.** I pulsanti con la sola icona richiedono `AriaLabel` (altrimenti il componente genera un'eccezione); i pulsanti di copia indicano ciò che copiano.
- **Regioni live.** Le notifiche toast usano una regione di stato non intrusiva (per gli errori: una regione di avviso assertiva, mantenuta fino alla chiusura); le attività di lunga durata mostrano
  un avanzamento determinato quando è misurabile (`LogoProgress`), gli stati di caricamento mostrano la propria animazione accompagnata da parole ([Animazioni](#motion)).
- **Titoli delle pagine.** Una pagina imposta il titolo della sua scheda con `<BrandedPageTitle>…</BrandedPageTitle>`, mai direttamente con
  `PageTitle`: il componente aggiunge `· ContextIndex`, oppure il nome del prodotto di un plugin di branding (white label). Un test
  fallisce per qualsiasi altro `PageTitle`.
- **Segreti e percorsi.** I segreti vengono mostrati una sola volta (creazione di una chiave API) e mai più; i percorsi del server sono mostrati solo agli amministratori.
- **Localizzazione.** Tutti i testi provengono dai file di risorse; il test di completezza fallisce se trova testo inglese scritto direttamente nel markup (vedi
  [Localizzazione](./localization.md)).
- **Da destra a sinistra.** Solo proprietà logiche; le icone direzionali vengono specchiate automaticamente; codice, percorsi, identificatori e numeri nelle tabelle restano
  da sinistra a destra (vedi [Localizzazione: da destra a sinistra](./localization.md#right-to-left-arabic)).
- **Layout adattivo.** La barra laterale diventa un pannello a scomparsa sotto i 1024 px; le pagine non devono scorrere orizzontalmente a 390 px. Le tabelle si adattano al riquadro che
  le contiene a partire da 1200 px ([tabelle adattive](#responsive-tables)); lo scorrimento all'interno della regione della tabella è l'ultima risorsa sui
  telefoni.
- **Pagine a tutta area.** Una pagina il cui elemento radice ha `ci-page-fullbleed` (la Chat IA) riempie l'area dei contenuti sotto la barra superiore senza
  spaziatura interna e scorre all'interno delle proprie regioni; assegna ai contenitori di scorrimento `position: relative` affinché i testi nascosti visivamente restino al loro
  interno.

## Tabelle adattive {#responsive-tables}

Una `DataTable` si adatta al riquadro che la contiene: la sua regione di scorrimento è un contenitore dimensionale (`css/tables.css`), quindi colonne, valori lunghi e azioni delle righe
si adattano alla larghezza del riquadro della tabella, non della finestra: la stessa tabella si adatta a una sezione a tutta larghezza a 1200 px, a una scheda a metà larghezza
a 1440 px e a un telefono. `ResponsiveTableTests` (E2E) verifica ogni pagina con tabelle a 1200 e 1440 px.

- **Priorità delle colonne.** Contrassegna le colonne meno importanti nell'intestazione e nella cella della riga con `ci-col-{tier}`: la colonna viene mostrata solo
  quando il riquadro raggiunge almeno la larghezza indicata: `sm` 480 px, `md` 640 px, `lg` 860 px (una tabella a tutta larghezza a 1200 px), `xl` 1060 px (una
  tabella a tutta larghezza a 1440 px), `xxl` 1240 px. Le colonne non contrassegnate vengono sempre mostrate.
- **Valori accorpati.** `ci-merge-{tier}` mostra un elemento solo quando le colonne `ci-col-{tier}` sono nascoste, così il valore di una colonna nascosta
  si sposta sotto un altro (`<div class="ci-cell-sub ci-merge-lg">…</div>`) invece di scomparire.
- **Valori lunghi.** `<Truncated Text="…" />` mantiene un valore su una sola riga, lo tronca con i puntini di sospensione e mostra il testo completo come
  suggerimento; la colonna si restringe prima che la tabella si allarghi. Le intestazioni vanno a capo tra una parola e l'altra quando la colonna viene compressa.
- **Azioni delle righe.** `<RowActions>` con `<RowAction Icon Label AriaLabel OnClick|Href />`: pulsanti nella riga, con le sole icone sotto
  `LabelsFrom` (l'etichetta resta il nome accessibile e diventa il suggerimento; `Labels="false"`: sempre icone), un unico menu *Azioni*
  sotto `MenuBelow`. Gli attributi aggiuntivi (`data-testid`) vengono applicati solo al pulsante nella riga.
- **MinWidth.** `DataTable MinWidth` è la soglia di ripiego per i telefoni (sotto questa larghezza la tabella scorre all'interno della propria regione), non la larghezza su desktop:
  mantienila bassa (320 px) e lascia che le priorità adattino la tabella.

## Test {#tests}

- bUnit (`tests/ContextIndex.Web.Tests`): comportamento dei componenti (`UiComponentTests`, `SharedComponentTests`, catalogo delle animazioni in
  `MotionComponentTests`), validazione dei moduli
  (`FormValidationUiTests`), pagine, ricerca globale (`GlobalSearchUiTests`), localizzazione.
- Playwright (`tests/ContextIndex.E2ETests`): localizzatori per ruolo ed etichetta e attributi `data-testid`; `MotionTests` registra quale
  animazione mostra ogni stato (l'attributo `data-motion` di ogni componente) e verifica le versioni con movimento ridotto e la pausa fuori schermo;
  `ResponsiveAndAccessibilityTests`
  verifica l'assenza di contenuti che debordano orizzontalmente con un'area di visualizzazione di 390 px ed esegue controlli strutturali di accessibilità (nomi, etichette, landmark, riferimenti ARIA,
  ID duplicati) sulle pagine principali; `ContentSecurityPolicyTests` verifica i criteri in un browser reale.

## Le sezioni della pagina dei componenti {#ui-kit-sections}

La pagina `/ui-kit` (amministratori) è divisa in queste sezioni: <span class="ci-ui" data-key="KitButtons">Pulsanti e identità</span>, <span class="ci-ui" data-key="KitInputs">Campi di input</span>, <span class="ci-ui" data-key="KitStatus">Stato, certezza e badge</span>, <span class="ci-ui" data-key="KitFeedback">Feedback e sovrapposizioni</span>, <span class="ci-ui" data-key="KitData">Tabella dati</span>, <span class="ci-ui" data-key="KitStates">Stati vuoto, errore e accesso negato</span>, <span class="ci-ui" data-key="KitCharts">Metriche e grafici</span>, <span class="ci-ui" data-key="KitEvidence">Codice, evidenze e grafo</span>, <span class="ci-ui" data-key="KitMotion">Animazioni</span>.

## Pagine correlate {#related-pages}

- [Localizzazione](./localization.md).
- [Documentazione e screenshot](./documentation.md): il sito della documentazione usa gli stessi token di colore e gli stessi caratteri.
- [Architettura](./architecture.md).
- [Test](./testing.md).

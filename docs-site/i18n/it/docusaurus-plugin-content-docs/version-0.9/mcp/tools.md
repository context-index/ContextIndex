---
title: Riferimento degli strumenti
description: Tutti gli strumenti MCP di ContextIndex con i relativi argomenti (tipo, valore predefinito, limiti), i campi dei risultati e i messaggi di errore, oltre alle chiavi delle entità, ai livelli di certezza e ai filtri delle evidenze condivisi dagli strumenti del grafo.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

ContextIndex registra gli **strumenti integrati** elencati di seguito; ognuno di essi è in sola lettura. Sono gli stessi sul server stdio locale e
sull'endpoint remoto `/mcp`, e la pagina [Integrazioni &amp; MCP](./connect-a-client.md#the-integrations-mcp-page) li elenca sotto
<span class="ci-ui" data-key="McpTools">Strumenti MCP</span>. Gli strumenti dei plugin vengono elencati accanto a essi solo finché un amministratore ha attivato
un provider con licenza; vedi [Strumenti dei plugin](#plugin-tools).
Questa pagina descrive ogni argomento e ogni campo dei risultati secondo l'implementazione del server. Le descrizioni degli strumenti tra virgolette sono quelle
che gli agenti ricevono in `tools/list`.

Quando un analizzatore indica un progetto collegato, `get_entity_relationships` include `otherProjectId` nella relazione risolta e gli archi del grafo includono `targetProjectId`. Questi campi identificano il progetto quando la stessa chiave è presente in più progetti. L’esploratore del grafo e `get_cross_project_map` mostrano la destinazione risolta se puoi leggere entrambi i progetti.

## Panoramica {#at-a-glance}

| Strumento | Risposta | Domanda tipica |
|---|---|---|
| [`search_documentation`](#search_documentation) | Sezioni della documentazione di ContextIndex, con i link alle pagine | «Come aggiungo un progetto nella dashboard?» |
| [`search_knowledge`](#search_knowledge) | Passaggi di documentazione e codice, con citazioni | «Dove viene modificato lo stato dell'ordine?» |
| [`get_document`](#get_document) | Il testo di un documento, per intervalli di righe | «Mostra le righe 40–80 di schema.sql.» |
| [`get_json_value`](#get_json_value) | Un valore di un documento JSON tramite JSON Pointer, senza leggere il file | «Qual è il risultato del caso 12 in evidence.json?» |
| [`get_document_hierarchy`](#get_document_hierarchy) | L'albero numerato della documentazione (1, 1.1, 1.1.2 …) | «Cosa contiene il capitolo 1.2?» |
| [`get_table_details`](#get_table_details) | Colonne, chiavi, indici, trigger e utilizzi di una tabella o vista | «Com'è strutturata la tabella Orders e chi vi scrive?» |
| [`find_entities`](#find_entities) | Entità per nome: tabelle, classi, metodi, endpoint, funzionalità … | «Esiste una classe chiamata PaymentService?» |
| [`get_entity_relationships`](#get_entity_relationships) | Le definizioni e le relazioni dirette di un'entità | «Cosa chiama OrderService e chi lo chiama?» |
| [`trace_dependencies`](#trace_dependencies) | Un grafo delle dipendenze su più livelli | «Da cosa dipende il checkout, fino a tre livelli di profondità?» |
| [`analyze_impact`](#analyze_impact) | Gli elementi che potrebbero risentire di una modifica, raggruppati per tipo | «Cosa smette di funzionare se modifico la tabella Orders?» |
| [`get_impact_diagram`](#get_impact_diagram) | Un diagramma di flusso Mermaid delle relazioni | «Disegna gli elementi che usano Orders.» |
| [`get_project_structure`](#get_project_structure) | Sottoprogetti, soluzioni, dipendenze, punti di ingresso, test, albero delle cartelle | «Quali progetti sono inclusi nella soluzione?» |
| [`get_project_information`](#get_project_information) | Progetti, cartelle sorgente, stato Git, collegamenti, statistiche | «Quali progetti sono indicizzati?» |
| [`get_indexing_status`](#get_indexing_status) | Se l'indice è aggiornato, l'esecuzione in corso per fase e per worker con tempo stimato, esecuzioni in pausa e recenti, stato dell'indice vettoriale, problemi | «L'indice è aggiornato?» |
| [`get_architecture_map`](#get_architecture_map) | Moduli, servizi, controller, accesso ai dati e comunicazioni tra questi elementi | «Mostra l'architettura del backend.» |
| [`get_file_dependencies`](#get_file_dependencies) | Le dipendenze di un file e gli elementi che dipendono da esso | «Chi usa Orders.cs?» |
| [`get_cross_project_map`](#get_cross_project_map) | Relazioni tra progetti | «Come si collegano l'app mobile e l'API?» |
| [`get_token_usage_summary`](#get_token_usage_summary) | I token restituiti dall'indice e i token che un client avrebbe letto senza di esso, per giorno e canale | «Quanti token ha risparmiato l'indice questo mese?» |
| [`get_build_state`](#get_build_state) | Se questo host è una build ufficiale, di sviluppo o modificata | «È una build ufficiale?» |
| [`list_ui_contributions`](#list_ui_contributions) | Le pagine, le sezioni, le schede e le impostazioni che i plugin aggiungono all'interfaccia | «Quali pagine aggiunge il plugin insights?» |
| [`list_plugin_data`](#list_plugin_data) | Ciò che i plugin hanno memorizzato nel loro archivio dati, per plugin o voce per voce | «Quanti dati ha memorizzato ogni plugin?» |
| [`export_plugin_data`](#export_plugin_data) | Le voci memorizzate da un plugin con i relativi valori | «Esporta ciò che il plugin di revisione ha memorizzato per questo progetto.» |

## Prompt e risorse {#prompt-and-resources}

Oltre agli strumenti, il server offre un **prompt** e delle **risorse** per i passaggi che cita. Entrambi sono sempre attivi, sul server stdio
e su `/mcp`; non esiste alcuna impostazione per essi. Vedi [Fonti cliccabili negli assistenti di programmazione](./clickable-citations.md) per come i client
li mostrano.

- **Prompt `cite_sources`** («Rispondi con fonti numerate e cliccabili.», nessun argomento). `prompts/list` lo elenca e `prompts/get`
  restituisce un messaggio che chiede all'agente di citare fonti numerate nell'ordine delle evidenze con i collegamenti Markdown `file:line` cliccabili
  forniti, preferendo il file locale quando disponibile, poi il pannello di controllo indicizzato. La stessa frase fa parte delle
  [istruzioni del server](./index.md#what-the-server-tells-the-agent).
- **Modello di risorsa** `contextindex://project/{projectId}/file/{+path}` (nome `Indexed file`, `text/plain`), elencato da
  `resources/templates/list`. `resources/read` accetta un URI di questo tipo con un frammento di riga facoltativo (`#L12` o `#L12-L40`) e restituisce il
  testo indicizzato di quelle righe (al massimo circa 4 MB; altrimenti <span class="ci-msg">This indexed passage is too large. Request a smaller line
  range.</span>). I passaggi sconosciuti, non leggibili o modificati rispondono con l'errore di protocollo <span class="ci-msg">Indexed file not found.</span> Si
  applicano i permessi di progetto del chiamante, come per gli strumenti. Non esiste un elenco fisso di risorse: gli URI provengono dalle citazioni.
- **Citazioni nei risultati degli strumenti.** Vedi [Formato dei risultati](#result-format).

## Formato dei risultati {#result-format}

- Ogni chiamata restituisce **un unico blocco di contenuto testuale** con un documento JSON (nomi in camelCase, valori degli enum in minuscolo). I campi con valore
  `null` vengono omessi. `get_impact_diagram` fa eccezione: il suo testo è il sorgente Mermaid stesso.
- Gli strumenti che restituiscono evidenze (`search_knowledge`, `get_document`, `get_json_value`, `get_document_hierarchy`, `get_table_details`,
  `find_entities`, `get_entity_relationships`, `trace_dependencies`, `analyze_impact`, `get_impact_diagram`, `get_project_structure`,
  `get_architecture_map`, `get_file_dependencies`, `get_cross_project_map`) aggiungono al documento JSON un array numerato `citations` e
  restituiscono lo stesso documento come `structuredContent` (per `get_impact_diagram`: `mermaid` più `citations`). Ogni citazione contiene `id`,
  `projectId`, `source`, `path`, `startLine`, `endLine`, `citation`, il `resourceUri` del passaggio e, quando disponibili, `dashboardUrl`,
  `localUri` (un checkout corrispondente tra le cartelle di lavoro del client), `freshness`, `excerpt` e un collegamento Markdown pronto all'uso
  (`markdown`). Le prime 20 citazioni seguono il testo anche come blocchi `resource_link`. Quali collegamenti compaiono dipende dalla scelta dell'utente nel
  profilo (file locale, pannello di controllo o entrambi); vedi [Fonti cliccabili](./clickable-citations.md). Gli altri strumenti restituiscono solo
  il testo JSON. Non è presente `outputSchema`.
- Ogni posizione riporta il progetto, la cartella sorgente (`source`), il percorso relativo a tale cartella e le righe con numerazione a partire da 1. I risultati di ricerca
  includono anche una `citation` pronta all'uso (`project/source/path:start-end`).
- I risultati contengono solo i progetti che il chiamante può leggere (tutti i progetti abilitati per il server stdio locale).

## Concetti comuni {#common-concepts}

### Chiavi e nomi delle entità {#entity-keys}

Gli strumenti del grafo accettano un argomento `entity` (o `table`): una **chiave** restituita da altri strumenti oppure un **nome**.

| Input | Esempio | Risoluzione |
|---|---|---|
| Chiave | `table:sales.orders`, `type:shop.backend.order`, `endpoint:get /api/orders/{id}`, `feature:order management`, `module:billing` | Corrispondenza esatta della chiave. Le chiavi SQL vengono normalizzate (`table:dbo.Orders` → `table:dbo.orders`). Le chiavi possono contenere spazi. |
| Nome | `Orders`, `OrderService` | Corrispondenza del nome senza distinzione tra maiuscole e minuscole. Se non viene trovata una corrispondenza, il nome viene provato come chiave di tabella, vista, tipo e funzionalità. |
| Nome qualificato | `dbo.Orders`, `sales.Orders` | La corrispondenza viene cercata sull'ultimo segmento, quindi viene confrontata la parte finale del nome qualificato. |

I documenti e le sezioni non vengono risolti per nome. Quando un nome corrisponde a più entità e nessuna ha una definizione chiaramente più solida delle altre, la
chiamata fallisce e riporta i candidati, ad esempio:
<span class="ci-msg">'Orders' matches 2 entities. Use one of the keys. Candidates: table:archive.orders (table, schema.sql:3), table:sales.orders (table, schema.sql:9)</span>
(al massimo 25 candidati). Ripeti la chiamata con una delle chiavi oppure restringi `projectIds`. Una chiave o un nome di entità deve contenere da 1 a 512 caratteri.

### Certezza {#certainty}

| Valore | Significato |
|---|---|
| `verified` | Dimostrato da un parser o compilatore (vincolo DDL, simbolo Roslyn risolto, manifest di compilazione) |
| `documented` | Dichiarato esplicitamente nella documentazione (tabelle strutturate, diagrammi, front matter, DDL documentato, collegamenti) |
| `inferred` | Dedotto tramite euristiche (corrispondenza del nome, menzione nel testo, convenzione di denominazione): indica solo una relazione potenziale |
| `unknown` | Destinazione o natura non determinata: riferimenti non risolti o ambigui |

Per impostazione predefinita, gli strumenti del grafo usano fatti **verificati e documentati**. `includeInferred=true` aggiunge quelli dedotti;
`minimumCertainty` (`verified`, `documented` o `inferred`) imposta esplicitamente il livello minimo di certezza e **prevale su** `includeInferred`.
`minimumCertainty=verified` mantiene solo i fatti dimostrati dal codice o dal DDL; i fatti esclusi vengono conteggiati nelle note sulla completezza. Ogni
risultato del grafo indica i livelli usati in `includedCertainty` (ad esempio `verified,documented`).

Le relazioni riportano anche una `resolution`: `exact`, `name` (risolta solo per nome), `ambiguous`, `unresolved`, `external` o `pending`.

### Filtri delle evidenze {#common-filters}

La maggior parte degli strumenti accetta gli stessi tre filtri. Si applicano ai **documenti che forniscono evidenze** di un fatto: le entità e le relazioni vengono memorizzate
una volta per ogni documento in cui sono state trovate, e un fatto viene incluso quando almeno uno dei documenti che ne forniscono evidenza soddisfa i filtri. Una relazione trovata in un
file incluso in un commit e in una copia non inclusa in alcun commit soddisfa quindi `committedOnly` tramite il file incluso nel commit, e viene restituita solo quell'evidenza.

| Argomento | Tipo | Valore predefinito | Effetto |
|---|---|---|---|
| `branch` | string | – | Solo fatti con evidenze provenienti da documenti indicizzati da questo branch Git. |
| `approvedOnly` | boolean | `false` | Solo fatti con evidenze provenienti da cartelle sorgente approvate (centrali); le copie di lavoro locali sono escluse. |
| `committedOnly` | boolean | `false` | Solo fatti con evidenze provenienti da contenuti inclusi in un commit; le modifiche locali non incluse in un commit sono escluse. |

Ogni posizione delle evidenze (`evidence`, `location`, `primaryLocation`) riporta `scope` (`local` o `approved`), `branch`, `commit` e
`uncommitted`. I risultati le cui evidenze provengono **solo** da contenuti non inclusi in un commit sono contrassegnati con `uncommittedOnly: true`, quelli con sole evidenze locali con
`localOnly: true`, e gli elementi di impatto raggiunti solo attraverso tali relazioni con `pathUncommitted: true`. Senza filtri, vengono inclusi e
contrassegnati anche i fatti locali e quelli non inclusi in un commit, così lo sviluppatore vede l'effetto della propria copia di lavoro; gli agenti che devono basarsi su
conoscenze già sottoposte a revisione passano `approvedOnly=true` e/o `committedOnly=true`.

### Oggetti condivisi nei risultati {#shared-objects}

**Posizione** (`primaryLocation`, `location`, `evidence`): `documentId`, `projectId`, `source`, `path`, `startLine`, `endLine`,
`certainty`, `scope`, `branch`, `commit`, `uncommitted`.

**Riepilogo dell'entità** (in `find_entities`, `get_entity_relationships`, `get_table_details`): `key`, `kind`, `name`, `qualifiedName`,
`projects`, `primaryLocation`, `definitions` (numero di definizioni), `certainty` (il livello più alto), `uncommittedOnly`, `localOnly`.

**Definizione**: `location`, `signature`, `description`, `properties` (ad esempio `{"schema": "sales"}`), `origin`.

**Relazione** (in `get_entity_relationships`, `get_table_details`): `kind` (ad esempio `foreign_key`, `calls`, `reads`, `writes`,
`maps_to`, `on_table`), `direction` (`outgoing` o `incoming`), `otherKey`, `otherName`, `otherKind`, `certainty`, `resolution`,
`evidence`, `description`, `crossProject`, `uncommittedOnly`, `localOnly`.

**Nodo del grafo** (in `trace_dependencies`, `analyze_impact`): `key`, `kind`, `name`, `projects`, `distance` (passi dal punto iniziale),
`resolved`, `location`, `uncommittedOnly`, `localOnly`.

**Arco del grafo**: `from`, `to`, `kind`, `certainty`, `resolution`, `evidence`, `crossProject`, `uncommittedOnly`, `localOnly`.

**Completezza** (strumenti del grafo): `truncated`, `unresolvedReferences`, `ambiguousReferences`, `excludedInferredEdges`, `cyclesDetected`,
`notes` (spiegazioni in linguaggio naturale come <span class="ci-msg">The node limit was reached; the result is truncated.</span>) e
`isComplete` (true quando nulla è stato troncato e non vi sono riferimenti non risolti o ambigui).

**Grafo di esplorazione** (`get_architecture_map`, `get_file_dependencies`, `get_cross_project_map`):

| Campo | Contenuto |
|---|---|
| `view` | `architecture`, `files` o `cross-project` |
| `nodes[]` | `id` (stabile all'interno della vista, ad esempio `m:shop/backend`; passalo in `expand`), `kind`, `category`, `label`, `key`, `projectId`, `parent`, `isGroup`, `collapsed`, `memberCount`, `counts` (membri per tipo), `summary`, `role`, `roleCertainty`, `certainty`, `location`, `resolved`, `focus`, `distance`, `expandable`, `storage`, `status`, `uncommittedOnly`, `localOnly`, `properties` |
| `edges[]` | `id`, `source`, `target`, `kind`, `certainty`, `verified`, `inferredOnly`, `resolution`, `count` (relazioni aggregate nell'arco), `aggregated`, `crossProject`, `crossBoundary` (tra moduli o progetti), `inCycle`, `declared`, `uncommittedOnly`, `localOnly`, `evidence[]` (`location`, `fromKey`, `toKey`, `fromName`, `toName`, `kind`, `certainty`, `resolution`, `origin`, `description`) |
| `focusId` | Il nodo del file o del progetto su cui è focalizzata la vista |
| `cycles` | Elenchi di ID dei nodi che formano un ciclo |
| `completeness` | `truncated`, `nodeLimit`, `edgeLimit`, `omittedNodes`, `omittedEdges`, `filteredNodes`, `depthLimitReached`, `scanLimitReached`, `unresolvedReferences`, `excludedInferred`, `cyclesDetected`, `notes`, `isComplete` |
| `includedCertainty` | I livelli di certezza usati |
| `projects`, `failedProjects`, `partial` | I progetti inclusi (`id`, `name`, `storage`, `status`: `searched` o `failed`), quelli il cui database ha restituito un errore e l'indicazione che il risultato sia parziale |
| `nodeKinds`, `relationKinds`, `branches` | I tipi e i branch presenti (per i filtri) |
| `elapsedMs`, `generation` | Durata e generazione dell'indice da cui è stato costruito il risultato |

### Limiti {#limits}

| Limite | Valore predefinito | Massimo | Impostazione |
|---|---|---|---|
| Risultati di ricerca per pagina | 10 | 50 | `SearchDefaultPageSize`, `SearchMaxPageSize` |
| Risultati di ricerca paginabili | – | i primi 1000 | – |
| `find_entities` per pagina | 25 | 100 | – |
| Profondità del grafo (`trace_dependencies`, `analyze_impact`, `get_impact_diagram`) | 3 | 8 | `GraphDefaultDepth`, `GraphMaxDepth` |
| Nodi del grafo (`trace_dependencies`, `analyze_impact`) | 100 | 1000 | `GraphDefaultNodeLimit`, `GraphMaxNodeLimit` |
| Nodi di esplorazione (`get_architecture_map`, `get_file_dependencies`, `get_cross_project_map`) | 150 | 1000 (`GraphMaxNodeLimit`) | archi: quattro per nodo |
| `get_entity_relationships` per direzione | 50 | 500 | – |
| Righe di `get_document` per chiamata | 400 | 2000 | – |
| Nodi / profondità di `get_document_hierarchy` | 300 / 6 | 5000 / 20 | – |
| Sottoprogetti e cartelle di `get_project_structure` | 200 | 1000 | – |

I valori superiori a un massimo vengono ridotti a tale massimo (senza errori); i valori inferiori a 1 vengono portati a 1. Le impostazioni sono quelle di sistema gestite dagli
amministratori (vedi [Impostazioni](../administration/settings.mdx)).

## search_documentation {#search_documentation}

> Search ContextIndex's own documentation (the version of this server): how ContextIndex and its dashboard work, their
> pages, settings and features, installation, MCP, API and CLI. Use it first for every question about ContextIndex
> itself and give the page url with the answer; when no result covers the question, say that the documentation does not
> cover it instead of guessing. It never searches the user's projects (use search_knowledge for those).

| Argomento | Tipo | Predefinito | Regole |
|---|---|---|---|
| `query` | string | **obbligatorio** | Le parole da cercare. Il nome del prodotto e le parole interrogative vengono ignorati. |
| `language` | string | `en` | `en`, `de`, `fr`, `es`, `it`, `pt`, `tr`, `el` o `ar`. Un codice sconosciuto vale come inglese; se in una lingua non ci sono risultati, rispondono le pagine in inglese. |
| `limit` | integer | `5` | Limitato a 1–10. |

**Risultato.** `query`, `results[]` (`title`, `url`, `text`) e, se non c'è nessuna corrispondenza, `note`. Le pagine sono la documentazione della versione del server, inclusa in esso: non viene letto alcun progetto e non servono né un modello né la rete. `url` punta al sito della documentazione (`ContextIndex:Documentation:BaseUrl`) ed è vuoto quando i link alla documentazione sono disattivati.

## search_knowledge {#search_knowledge}

> Cerca nella documentazione e nel codice sorgente indicizzati (per impostazione predefinita con ricerca ibrida per parole chiave + semantica) in uno, più o tutti i progetti accessibili, anche
> quando usano database diversi. Ogni risultato indica il progetto di origine (projectId, projectName), la cartella sorgente, il percorso, i numeri esatti delle
> righe e una citazione; failedProjects elenca i progetti nei cui database non è stato possibile eseguire la ricerca (risultato parziale); reranking
> (presente quando è configurato un riordinatore della ricerca) indica se ha riordinato i primi risultati (status applied, fallback o skipped; i
> risultati riordinati riportano reranked e rerankScore). Usa get_document per il testo completo. Le query possono essere in qualsiasi lingua
> supportata dal modello di embedding (ad esempio inglese, tedesco, francese, italiano).

| Argomento | Tipo | Predefinito | Regole |
|---|---|---|---|
| `query` | string | **obbligatorio** | Da 1 a 1000 caratteri (dopo la rimozione degli spazi iniziali e finali). |
| `projectIds` | string[] | tutti i progetti leggibili | Gli ID sconosciuti, disabilitati o non leggibili causano il fallimento della chiamata. |
| `mode` | string | `hybrid` | `hybrid`, `keyword` o `semantic`. |
| `page` | integer | `1` | Numerazione a partire da 1. |
| `pageSize` | integer | `10` | Limitato all'intervallo 1–50 (il massimo configurato). |
| `documentKinds` | string[] | – | Tipi di documento come `markdown`, `text`, `html`, `csharp`, `sql`, `typescript`, `yaml`, oppure un gruppo: `documentation` (anche `docs`: Markdown, testo, HTML, SVG, Mermaid), `code` (ogni linguaggio di programmazione tranne SQL), `schema` (`sql`), `configuration` (anche `config`). Senza distinzione tra maiuscole e minuscole. Il tipo dipende dal file, non dalla cartella: un file Markdown in una cartella indicizzata come codice è `markdown` e appartiene a `documentation`. |
| `branch` | string | – | Solo documenti indicizzati da questo branch Git. |
| `pathPrefix` | string | – | Solo percorsi che iniziano con questo prefisso (`docs/` o `source/docs/`; sono accettate anche le barre rovesciate). |
| `includeLinkedProjects` | boolean | `false` | Cerca anche nei progetti collegati a quelli selezionati. |
| `approvedOnly` | boolean | `false` | Solo cartelle sorgente approvate (centrali). |
| `committedOnly` | boolean | `false` | Esclude i documenti con modifiche locali non incluse in un commit. |
| `collapseDuplicates` | boolean | `false` | Unisce in un unico risultato i passaggi identici trovati in più progetti; le altre posizioni sono elencate in `alsoFoundIn`. |

**Risultato.** `query`, `modeRequested`, `modeUsed`, `page`, `pageSize`, `totalResults`, `hasMore`, `projectsSearched`, `results[]`,
`relatedEntities[]`, `warnings[]`, `elapsedMs`, `projects[]` (`id`, `name`, `storage`, `status`: `searched` o `failed`, `error`),
`failedProjects[]` (`projectId`, `reason`), `partial` e, solo quando per i progetti è selezionato un riordinatore della ricerca, `reranking`
(`status`: `applied`, `fallback` o `skipped`; `reranker`, `name`, `candidates`, `durationMs`, `reason`; vedi
[Riordinamento](../user-guide/search#reranking)).

Ogni risultato: `documentId`, `chunkId`, `projectId`, `projectName`, `storage` (`sqlite`, `postgresql`, `shared-sqlite` o
`shared-postgresql`), `source`, `path`, `title`, `kind`, `headingPath`, `startLine`, `endLine`, `excerpt` (al massimo 8 righe),
`excerptStartLine`, `excerptEndLine`, `score`, `matchedBy` (`keyword`, `semantic` o `hybrid` per entrambe), `branch`, `commit`,
`uncommitted`, `scope`, `otherMatchesInDocument`, `citation`, `alsoFoundIn[]` (`projectId`, `source`, `path`, `startLine`,
`documentId`) e, dopo che un riordinatore lo ha riordinato, `reranked` (`true`) e `rerankScore` (il punteggio del riordinatore; `score` resta la
rilevanza fusa). `relatedEntities[]`: `key`, `kind`, `name`, `projectId`, `documentId`, `location` (`path:line`), `relations`.

```json
{
  "query": "order status", "modeRequested": "keyword", "modeUsed": "keyword",
  "page": 1, "pageSize": 2, "totalResults": 4, "hasMore": true, "projectsSearched": ["shop"],
  "results": [{
    "documentId": 1099511627778, "chunkId": 1099511627789, "projectId": "shop", "projectName": "Shop system",
    "storage": "sqlite", "source": "database", "path": "schema.sql", "kind": "sql",
    "headingPath": "CREATE PROCEDURE sales.usp_CloseOrder", "startLine": 45, "endLine": 50,
    "excerpt": "BEGIN\n    UPDATE sales.Orders SET Status = 'Closed' WHERE Id = @OrderId;\n…",
    "excerptStartLine": 47, "excerptEndLine": 50, "matchedBy": "keyword", "scope": "local",
    "citation": "shop/database/schema.sql:45-50", "alsoFoundIn": []
  }]
}
```

`modeUsed` differisce da `modeRequested` quando la ricerca ibrida non dispone di vettori per i progetti selezionati: la ricerca viene eseguita solo per parole chiave e
`warnings` riporta <span class="ci-msg">Semantic search is unavailable for the selected projects; results are keyword-only.</span> Altri
avvisi segnalano i progetti senza un modello di embedding, un modello non disponibile o i progetti il cui database ha restituito un errore (i relativi risultati sono assenti
e `partial` è true). In assenza di progetti leggibili, il risultato è vuoto e contiene l'avviso <span class="ci-msg">No readable projects match
the request.</span>

## get_document {#get_document}

> Legge un documento indicizzato (tramite documentId oppure projectId + path) con paginazione per intervalli di righe. Il contenuto viene restituito esattamente come indicizzato, con la
> riga iniziale numerata a partire da 1. Per un allegato (file PDF, Word, PowerPoint, Excel o immagine) content è il testo estratto (le parti
> iniziano con righe come 'Page 3', 'Slide 4 › Title', 'Sheet Revenue'); attachment descrive il file (formato, dimensione, pagine o diapositive,
> dimensioni dell'immagine) e downloadLink è un link di breve durata al file originale (non vengono restituiti byte grezzi; il link viene
> registrato nell'audit e scade dopo pochi minuti).

| Argomento | Tipo | Predefinito | Regole |
|---|---|---|---|
| `documentId` | intero | – | Da un risultato di ricerca. Specifica questo argomento oppure `projectId` con `path`. |
| `projectId` | stringa | – | Con `path`. |
| `path` | stringa | – | Relativo alla cartella sorgente, facoltativamente preceduto dal nome della sorgente (`docs/orders.md`). |
| `startLine` | intero | `1` | Prima riga (numerata a partire da 1). |
| `endLine` | intero | – | Ultima riga. |
| `maxLines` | intero | `400` | Limitato all'intervallo 1–2000. |
| `includeOutline` | booleano | `false` | Aggiunge la struttura dei titoli. |

**Risultato.** `document` (`documentId`, `projectId`, `source`, `path`, `title`, `kind`, `numbering`, `language`, `lineCount`, `sizeBytes`,
`branch`, `commit`, `uncommitted`, `scope`, `indexedAt`, `modifiedAt`, `analysisStatus`), `startLine`, `endLine`, `totalLines`,
`truncated`, `nextStartLine` (in caso di troncamento: la riga da richiedere successivamente), `content` e, su richiesta, `outline[]` (`numbering`, `title`,
`level`, `startLine`, `endLine`). Per gli allegati anche `attachment` (`documentId`, `format`, `type`, `mediaType`, `sizeBytes`, `title`,
`parts`, `partKind`, `width`, `height`, `previewable`, `downloadUrl`, `previewUrl`) e `downloadLink` (`url`, `absoluteUrl`, `expiresAt`,
`fileName`, `mediaType`, `sizeBytes`): vedi [Allegati](../user-guide/attachments.md#download-links). Ogni link emesso viene registrato
nell'audit (`attachment.download-link-issued`). I risultati di ricerca (`search_knowledge`) riportano `attachment` per i passaggi degli allegati e
`attachments[]` per le immagini e i file che un passaggio Markdown o HTML mostra o a cui rimanda.

Errori: <span class="ci-msg">Specify a documentId, or a projectId together with a path (source/relative/path.md).</span> ·
<span class="ci-msg" data-key="DocumentNotFound">Il documento non è stato trovato oppure non si dispone dell'accesso.</span>

## get_json_value {#get_json_value}

> Legge un valore di un documento JSON indicizzato tramite JSON Pointer (RFC 6901, ad es. /cases/12/result) senza leggere l'intero file: il suo
> testo JSON come indicizzato (troncato a maxCharacters), il tipo, l'intervallo di righe, la dimensione, l'hash del valore e i puntatori dei primi
> membri o elementi per scendere nel dettaglio. I risultati di ricerca dei file JSON riportano il puntatore di ogni chunk come percorso dei titoli;
> le entità valore JSON (tipo json_value) lo riportano come nome qualificato.

| Argomento | Tipo | Predefinito | Regole |
|---|---|---|---|
| `pointer` | stringa | `""` | `/cases/12/result`; in una chiave `~1` è una barra e `~0` una tilde; vuoto: l'intero documento. |
| `documentId` | intero | – | Da un risultato di ricerca. Specifica questo argomento oppure `projectId` con `path`. |
| `projectId` | stringa | – | Con `path`. |
| `path` | stringa | – | Relativo alla cartella sorgente, facoltativamente preceduto dal nome della sorgente (`docs/evidence.json`). |
| `maxCharacters` | intero | `20000` | Limitato all'intervallo 100–200000. |
| `maxChildren` | intero | `50` | Limitato all'intervallo 0–500. |

**Risultato.** `document` (come per `get_document`) e `value`: `pointer`, `found`, `kind` (`object`, `array`, `string`, `number`,
`boolean`, `null`), `startLine`, `endLine`, `json`, `truncated`, `sizeBytes`, `childCount`, `children[]` (puntatori), `childrenTruncated`,
`hash` (16 cifre esadecimali; lo stesso `valueHash` dell'entità) e, quando non è stato trovato nulla, `error` (il puntatore non esiste, oppure il
JSON non è valido prima di esso). Il valore viene letto dall'indice come flusso: un file JSON di 45 MB non viene mai caricato per intero. Sola lettura.

Errori: <span class="ci-msg">A JSON Pointer is empty or starts with '/', e.g. /cases/12/result.</span> ·
<span class="ci-msg" data-key="DocumentNotFound">Il documento non è stato trovato oppure non si dispone dell'accesso.</span>

## get_document_hierarchy {#get_document_hierarchy}

> Gerarchia della documentazione derivata dai titoli numerati (ad es. 1.2.3) e dalla struttura dei documenti, con rilevamento dei padri mancanti o ambigui.
> Non è un grafo delle dipendenze del codice.

| Argomento | Tipo | Predefinito | Regole |
|---|---|---|---|
| `projectId` | stringa | **obbligatorio** | |
| `documentId` | intero | – | Un solo documento (in questo caso vengono inclusi anche i titoli non numerati). |
| `numberingPrefix` | stringa | – | Solo il sottoalbero di questa numerazione, ad esempio `1.2`. |
| `includeUnnumbered` | booleano | `false` | Includi titoli non numerati. |
| `maxDepth` | intero | `6` | Limitato all'intervallo 1–20. |
| `maxNodes` | intero | `300` | Limitato all'intervallo 1–5000. |

**Risultato.** `projectId`, `roots[]`, `issues[]`, `totalSections`, `returnedNodes`, `truncated` e la `note` <span class="ci-msg">Documentation
hierarchy derived from heading numbering and document structure. It is not a code dependency graph.</span> Ogni nodo: `sectionId`,
`documentId`, `path`, `numbering`, `title`, `level`, `startLine`, `endLine`, `parentResolution` (`structural` = stesso documento,
`same-directory`, `source` = stessa cartella sorgente, `none` = radice o padre mancante), `issues` e `children[]`. Ogni problema: `type` (ad
esempio `missing-parent`), `sectionId`, `path`, `numbering`, `message` (<span class="ci-msg">No section numbered 1 exists for
1.1.</span>, <span class="ci-msg">Parent 1.2 of 1.2.3 is ambiguous (2 candidates).</span>), `candidates`.

## get_table_details {#get_table_details}

> Dettagli consolidati di una tabella o vista del database: colonne, chiavi primarie ed esterne, indici, trigger, codice e SQL che vi leggono o scrivono, e
> documentazione, ciascuno con provenienza dalla sorgente (ambito, branch, commit, modifiche senza commit) e grado di certezza.

| Argomento | Tipo | Predefinito | Regole |
|---|---|---|---|
| `table` | stringa | **obbligatorio** | Nome o chiave: `Orders`, `dbo.Orders`, `table:dbo.orders`. |
| `projectIds` | stringa[] | tutti quelli accessibili in lettura | |
| `includeInferred` | booleano | `false` | Include utilizzi potenziali, come le menzioni nel testo. |
| `minimumCertainty` | stringa | – | Vedi [Certezza](#certainty). |
| `branch`, `approvedOnly`, `committedOnly` | | | Vedi [Filtri delle evidenze](#common-filters). |

**Risultato.** `table` (riepilogo dell'entità), `definitions[]`, `columns[]` (`name`, `dataType`, `nullable`, `primaryKey`, `foreignKey`,
`references` – la chiave della colonna a cui si fa riferimento, `description`, `sources` come `database/schema.sql:10 (verified, uncommitted)`),
`foreignKeys[]`, `referencedBy[]`, `indexes[]`, `triggers[]`, `usedBy[]` (codice e SQL che leggono o scrivono nella tabella), `documentation[]`
(tutti come relazioni) e `notes[]` (ad esempio, per indicare che gli utilizzi dedotti sono stati esclusi).

## find_entities {#find_entities}

> Trova entità tecniche (tabelle, colonne, trigger, procedure, classi, metodi, endpoint, funzionalità, servizi, ...) per nome.
> Le posizioni riportano ambito (locale/approvato), branch, commit e modifiche senza commit; le entità definite solo in file senza commit sono contrassegnate come
> uncommittedOnly.

| Argomento | Tipo | Predefinito | Regole |
|---|---|---|---|
| `name` | stringa | **obbligatorio** | Un nome o parte di un nome (senza distinzione tra maiuscole e minuscole). Un nome semplice (`Dictionary`, `TryInsert`) corrisponde ai nomi delle entità; uno qualificato con `.`, `:` o `/` (`Collections.Generic.Dictionary`, `sales.orders`, `table:sales.orders`) corrisponde anche alle chiavi delle entità, ad esempio ai membri di un tipo corrispondente. |
| `kinds` | stringa[] | tutti | Ad esempio `table`, `view`, `trigger`, `procedure`, `class`, `interface`, `method`, `endpoint`, `feature`, `service`. |
| `projectIds` | stringa[] | tutti quelli accessibili in lettura | |
| `exact` | booleano | `false` | Corrispondenza esatta del nome, senza distinzione tra maiuscole e minuscole. |
| `page` | intero | `1` | |
| `pageSize` | intero | `25` | Limitato all'intervallo 1–100. |
| `branch`, `approvedOnly`, `committedOnly` | | | Vedi [Filtri delle evidenze](#common-filters). |

**Risultato.** `page`, `pageSize`, `hasMore` ed `entities[]` (riepiloghi delle entità). Se non ci sono corrispondenze, viene restituito un elenco vuoto, non un errore. L'ordine:

1. Come corrisponde il nome: prima lo stesso nome, poi i nomi che iniziano con esso, poi i nomi che lo contengono (poi, per i nomi
   qualificati, le corrispondenze solo sulla chiave).
2. Le definizioni di elementi con nome (applicazioni, servizi, moduli, endpoint, tipi, tabelle, viste, procedure) prima dei membri (metodi,
   costruttori, proprietà, campi, colonne), documenti e sezioni per ultimi.
3. La grafia esatta (`Span` prima di un campo `span`).
4. Dove si trova la definizione, in base al percorso: l'implementazione prima del codice generato (`*.g.cs`, `*.Designer.cs`, `*.pb.go`,
   `generated/`), dei sorgenti degli assembly di riferimento (una cartella `ref/`), degli esempi (`samples/`, `examples/`, `benchmarks/`)
   e dei test.
5. Visibilità (public prima di internal e private), grado di certezza, il nome più corto, poi tipo e nome.

Un'entità definita in più file (un tipo dichiarato in un sorgente di assembly di riferimento e implementato in `src/`, una classe parziale)
è una sola voce; il suo `primaryLocation` è la definizione più forte e, a parità di certezza, l'implementazione.

## get_entity_relationships {#get_entity_relationships}

> Le definizioni di un'entità e le sue relazioni dirette in entrata e in uscita, con grado di certezza (verificato, documentato, dedotto, sconosciuto) e
> posizioni delle evidenze (ambito, branch, commit, modifiche senza commit). Solo relazioni verificate e documentate, a meno che non sia impostato includeInferred o
> minimumCertainty=inferred.

| Argomento | Tipo | Predefinito | Regole |
|---|---|---|---|
| `entity` | stringa | **obbligatorio** | Chiave o nome; vedi [Chiavi delle entità](#entity-keys). |
| `projectIds` | stringa[] | tutti quelli accessibili in lettura | |
| `includeInferred` | booleano | `false` | Se attivo, vengono elencati anche i riferimenti non risolti. |
| `limit` | intero | `50` | Relazioni per direzione, limitate all'intervallo 1–500. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Vedi sopra. |

**Risultato.** `entity` (riepilogo), `definitions[]`, `outgoing[]`, `incoming[]` (relazioni), `children[]` (entità contenute, come le
colonne di una tabella), `truncated` (relazioni in numero superiore a `limit`) e `notes[]`.

## trace_dependencies {#trace_dependencies}

> Esplorazione delle dipendenze su più livelli a partire da un'entità: a valle (da cosa dipende), a monte (cosa dipende da essa) o in entrambe le direzioni. Limitata,
> deterministica, con rilevamento dei cicli e note sulla completezza. Gli archi supportati solo da modifiche locali senza commit sono contrassegnati come
> uncommittedOnly.

| Argomento | Tipo | Predefinito | Regole |
|---|---|---|---|
| `entity` | stringa | **obbligatorio** | Chiave o nome. |
| `direction` | stringa | `downstream` | `downstream` (anche `outgoing`), `upstream` (anche `incoming`, `reverse`) o `both`. |
| `depth` | intero | `3` | Limitato all'intervallo 1–8. |
| `relationKinds` | stringa[] | tutti | Ad esempio `calls`, `reads`, `writes`, `foreign_key`, `references`, `depends_on`. |
| `includeInferred` | booleano | `false` | |
| `includeUnresolved` | booleano | `false` | Aggiunge i riferimenti non risolti come nodi. |
| `maxNodes` | intero | `100` | Limitato all'intervallo 1–1000. |
| `projectIds`, `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Vedi sopra. |

**Risultato.** `root` (nodo), `direction`, `depth` (valore effettivamente applicato), `nodes[]`, `edges[]`, `cycles[]` (elenchi di chiavi), `unresolvedEdges[]`
(al massimo 100), `completeness` e `includedCertainty`. `trace_dependencies` su `module:<name>` segue le relazioni `depends_on` tra sottoprogetti.

## analyze_impact {#analyze_impact}

> Quali applicazioni, servizi, classi, endpoint, tabelle, trigger, procedure, funzionalità e documenti potrebbero risentire della modifica di
> un'entità. Raggruppati per tipo, con percorsi di dipendenza, grado di certezza dell'anello più debole, evidenze e una valutazione esplicita della completezza. Relazioni dedotte
> solo su richiesta; gli elementi raggiunti solo tramite modifiche locali senza commit sono contrassegnati come pathUncommitted.

| Argomento | Tipo | Predefinito | Regole |
|---|---|---|---|
| `entity` | stringa | **obbligatorio** | Chiave o nome, ad esempio `table:dbo.orders` o `Orders`. |
| `projectIds` | stringa[] | tutti quelli accessibili in lettura | |
| `depth` | intero | `3` | Limitato all'intervallo 1–8. |
| `includeInferred` | booleano | `false` | |
| `maxNodes` | intero | `100` | Entità interessate, limitate all'intervallo 1–1000. |
| `includeDiagram` | booleano | `false` | Restituisce anche un diagramma Mermaid in `mermaid`. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Vedi sopra. |

Una modifica a un'entità modifica anche le sue parti: l'analisi parte dall'entità **e** dalle parti che contiene (le colonne di una tabella, i
membri di una classe), elencate in `includedParts`.

**Risultato.** `target` (nodo), `includedParts[]`, `affectedProjects[]`, `groups[]` (`kind`, `count`, `items[]`), `unresolvedEdges[]`,
`cycles[]`, `completeness`, `includedCertainty`, `mermaid` (su richiesta) e il `disclaimer` <span class="ci-msg">Derived from indexed,
source-backed evidence only. Absence of a result does not prove absence of a dependency.</span> Ogni elemento: `entity` (nodo), `distance`,
`pathCertainty` (il grado di certezza più basso lungo il percorso), `pathUncommitted`, `explanation` (la catena di dipendenze descritta a parole) e `path[]`
(archi).

## get_impact_diagram {#get_impact_diagram}

> Diagramma di flusso Mermaid del grafo delle relazioni di un'entità (linea continua = verificata/documentata, puntinata = dedotta/non risolta).

| Argomento | Tipo | Predefinito | Regole |
|---|---|---|---|
| `entity` | stringa | **obbligatorio** | Chiave o nome. |
| `direction` | stringa | `upstream` | `upstream`, `downstream` o `both` (nota il diverso valore predefinito). |
| `depth` | intero | `3` | Limitato all'intervallo 1–8. |
| `includeInferred` | booleano | `false` | |
| `projectIds`, `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Vedi sopra. |

**Risultato.** Testo sorgente Mermaid (non JSON), ad esempio:

```text
flowchart LR
    n0[("table: Orders")]
    n1(["feature: Order Management"])
    n4[["procedure: usp_CloseOrder"]]
    n1 -->|"reads"| n0
    n4 -->|"writes"| n0
    classDef root fill:#1f6feb,color:#fff,stroke:#0b3d91;
```

## get_project_structure {#get_project_structure}

> La struttura di un progetto: i suoi sottoprogetti (i progetti di una soluzione .NET, i pacchetti di workspace npm/pnpm/yarn, i pacchetti Dart/Flutter,
> i moduli Go, i crate Cargo, i moduli Maven/Gradle, i pacchetti Python) con tipo (web, worker, console, desktop, app, libreria,
> test), framework di destinazione, percorso e conteggio dei file; dipendenze tra progetti (dependsOn/usedBy); punti di ingresso; progetti di test;
> soluzioni e workspace con i rispettivi membri e cartelle della soluzione; un albero compatto delle cartelle con i file indicizzati per tipo; e le cartelle
> sorgente configurate in ContextIndex. […] I dati provengono dai manifest di compilazione indicizzati (.sln/.slnx, .csproj, package.json,
> pubspec.yaml, go.mod/go.work, Cargo.toml, pom.xml, settings.gradle, pyproject.toml) e sono verificati. Il risultato è limitato e ottimizzato per il consumo di token;
> aggiungi includePackages per includere i pacchetti esterni con le relative versioni.

| Argomento | Tipo | Predefinito | Regole |
|---|---|---|---|
| `projectId` | stringa | ogni progetto accessibile in lettura (al massimo 10) | ID o nome. |
| `depth` | intero | `2` | Profondità dell'albero delle cartelle, 0–4; `0` lo esclude. |
| `includePackages` | booleano | `false` | Elenca i pacchetti esterni di ciascun sottoprogetto con le relative versioni (altrimenti solo i conteggi). |
| `maxNodes` | intero | `200` | Sottoprogetti e nodi delle cartelle per progetto, 1–1000. |

**Risultato.** `projects[]` e `notes[]` (ad esempio <span class="ci-msg">Only the first 10 of 12 readable projects are described; pass
projectId for another one.</span>). Per progetto: `projectId`, `projectName`, `subProjectCount`, `solutions[]` (`key`, `name`, `kind`:
`solution` o `workspace`, `ecosystem`, `manifest`, `members` – membri della soluzione nel formato `folder/name`), `subProjects[]`, `dependencies[]`
(`from`, `to`, `external`), `entryPoints[]` (`name`, `type`, `certainty`: verificato dal manifest o dedotto da una funzione `main` o
una classe `Program`, `location`), `testProjects[]`, `folderTree[]` (`path`, `depth`, `files`, `kinds`, `subProject`), `sourceFolders[]`
(`name`, `kind`, `enabled`, `gitMode`, `gitRef`, `path` – solo per i gestori, `lastIndexedAt`), `indexedFiles`, `truncated`, `notes[]`.

Ogni sottoprogetto: `key`, `name`, `ecosystem`, `type` (`web`, `worker`, `console`, `desktop`, `app`, `apphost`, `library`, `test`),
`frameworks`, `sdk`, `outputType`, `assemblyName`, `language`, `version`, `description`, `path`, `manifest`, `manifestLine`,
`certainty`, `files`, `filesByKind`, `dependsOn[]`, `usedBy[]`, `packageCount` e, con `includePackages`, `packages[]` (`name`,
`version`, `scope`).

:::tip[Domande sulla struttura]

«X ha sottoprogetti?», «Quali progetti sono nella soluzione?», «Quali sono i moduli?», «Cosa dipende da Y?» e «Come è
organizzato X?» trovano risposta in `get_project_structure`. `get_project_information` elenca le **cartelle sorgente configurate in
ContextIndex**, che non sono i sottoprogetti del progetto. `get_architecture_map` mostra gli stessi sottoprogetti come nodi `module` in un
grafo insieme a servizi, controller e accesso ai dati.

:::

## get_project_information {#get_project_information}

> Senza projectId: elenca i progetti accessibili con le relative statistiche. Con projectId: cartelle sorgente, branch/commit Git, collegamenti ad altri
> progetti, statistiche su documenti/entità/relazioni, modello di embedding e un breve riepilogo subProjects (nomi e tipi dei
> sottoprogetti trovati nei manifest di compilazione). Le cartelle sorgente configurate non sono i sottoprogetti del progetto: per sottoprogetti,
> soluzioni, moduli, dipendenze tra essi e struttura delle cartelle, chiama get_project_structure.

| Argomento | Tipo | Predefinito | Regole |
|---|---|---|---|
| `projectId` | stringa | – | Senza questo argomento: un elenco di tutti i progetti accessibili in lettura. |

**Risultato.** Un elenco di progetti, oppure un singolo progetto, con: `id`, `name`, `enabled`, `indexingMode`, `folders[]` (`id`, `name`, `kind`,
`enabled`, `path` – solo per i gestori, `gitMode`, `gitRef`, `scope`, `lastIndexedAt`, `lastIndexedBranch`, `lastIndexedCommit`),
`linkedProjects[]`, `documents`, `chunks`, `entities`, `relations`, `unresolvedRelations`, `embeddedChunks`, `documentsByKind`,
`entitiesByKind`, `relationsByCertainty`, `lastIndexedAt`, `lastRunStatus` e `storage`. Con `projectId` anche `embeddingModel` e
`subProjects` (`count`, `items[]` con `name`, `type`, `ecosystem` e un `hint` che suggerisce di chiamare `get_project_structure`).

## get_indexing_status {#get_indexing_status}

> Stato dell'indicizzazione (sola lettura): se l'indice di ogni progetto è aggiornato; l'esecuzione in corso con un avanzamento complessivo e il tempo
> stimato, le sue fasi concorrenti (scan, parse, write, corpus, link, embed, vector-index), ciascuna con conteggi, throughput, tempo stimato e
> avanzamento per worker; le esecuzioni in pausa; le ultime esecuzioni (riuscite); gli embedding in attesa; le relazioni non risolte; i problemi
> recenti; con projectId anche lo stato dell'indice vettoriale (PostgreSQL: deferred/building/ready, le ricerche sono esatte finché non è pronto).

| Argomento | Tipo | Predefinito | Regole |
|---|---|---|---|
| `projectId` | stringa | tutti i progetti accessibili in lettura | |

**Risultato.** `projects[]` con `projectId`, `running`, `upToDate` (nulla in esecuzione, in coda o in pausa, l'ultima esecuzione è terminata e ogni
chunk ha un vettore), `progress` (l'esecuzione in corso: `phase`, `overallPercent`, `etaSeconds`, `filesProcessed`/`filesTotal`,
`embeddingsDone`/`embeddingsTotal` e `stages[]` con `stage`, `state`, `done`, `total`, `perSecond`, `etaSeconds`, `queueDepth`,
`unit` e `workers[]` (`id`, `label`, `state`, `done`, `perSecond`, `current`, `device`)), `pausedRun`, `vectorIndexes[]` (solo con un
`projectId`: `modelKey`, `dimensions`, `state`, `vectors`), `lastRun`, `lastSuccessfulRun`, `queuedRuns`, `documents`, `chunks`,
`embeddedChunks`, `unresolvedRelations` e `recentProblems[]` (`id`, `runId`, `stage`, `component`, `severity`, `message`, `attempts`,
`createdAt`), e `recentRuns[]` (le ultime 10). Un'esecuzione: `id`, `projectId`, `status`, `trigger`, `fullRebuild`, `queuedAt`, `startedAt`,
`finishedAt`, `durationSeconds`, `filesDiscovered`, `filesAdded`, `filesChanged`, `filesUnchanged`, `filesDeleted`, `filesRenamed`,
`filesFailed`, `filesSkipped`, `chunksEmbedded`, `embeddingsPending`, `entitiesExtracted`, `relationsExtracted`, `summary`, `requestedBy`,
`phase`, `filesProcessed`, `embeddingsTotal`, `progressUpdatedAt` (l'avanzamento che l'esecuzione ha salvato mentre lavorava) e `timings` (durata delle fasi in millisecondi, byte letti, tempo e percentuale di utilizzo della CPU, picco del working set, file ed embedding al secondo).

## get_architecture_map {#get_architecture_map}

> Mappa dell'architettura di uno o più progetti sotto forma di grafo: applicazioni, moduli (cartelle di primo livello e sottoprogetti dai
> manifest di compilazione), servizi, worker, controller API con i relativi endpoint, punti di ingresso, accesso ai dati, oggetti di database e funzionalità, con
> le comunicazioni tra di essi (relazioni aggregate con conteggi ed evidenze). I ruoli sono contrassegnati come verificati (tipo base del framework
> risolto), documentati o inferiti (convenzione di denominazione); crossBoundary contrassegna le comunicazioni tra moduli o progetti. Il grafo ha dimensioni limitate; i moduli
> grandi sono compressi (passa i loro ID in expand). Per un elenco compatto dei sottoprogetti, delle loro dipendenze, dei punti di ingresso e dei test, usa
> get_project_structure.

| Argomento | Tipo | Predefinito | Regole |
|---|---|---|---|
| `projectIds` | stringa[] | tutti quelli accessibili in lettura | |
| `expand` | string[] | – | ID dei nodi dei moduli o dei gruppi da espandere, ottenuti da un risultato precedente (ad esempio `m:shop/backend`). |
| `maxNodes` | integer | `150` | Limitato all'intervallo 1–1000. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Vedi sopra. |

**Risultato.** Un [grafo esplorabile](#shared-objects) con `view: "architecture"`. I nodi dei moduli contengono `role`, `roleCertainty`
(`verified`, `documented` o `inferred`) e `properties.boundary` (`folder` per le cartelle di primo livello).

## get_file_dependencies {#get_file_dependencies}

> Dipendenze a livello di file per un singolo file: i file da cui dipende (importazioni, riferimenti, chiamate, ereditarietà, mappature, link alla documentazione),
> gli oggetti di database che legge o scrive e i file e i progetti collegati che dipendono da esso. Ogni arco aggrega le relazioni tra entità
> con un conteggio e l'evidenza più solida (percorso, righe, grado di certezza).

| Argomento | Tipo | Predefinito | Regole |
|---|---|---|---|
| `projectId` | string | **obbligatorio** | |
| `path` | string | **obbligatorio** | `source/path`, un percorso o una chiave di documento. |
| `direction` | string | `both` | `both`, `outgoing` (anche `downstream`) o `incoming` (anche `upstream`). Altrimenti: <span class="ci-msg" data-key="Svc_ExplorerDirectionInvalid">direction deve essere both, outgoing o incoming.</span> |
| `maxNodes` | integer | `150` | Limitato all'intervallo 1–1000. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Vedi sopra. |

**Risultato.** Un [grafo esplorabile](#shared-objects) con `view: "files"` e `focusId` (il nodo del file, ad esempio
`f:shop/backend/Orders.cs`). Le cartelle sorgente appaiono come nodi di gruppo.

## get_cross_project_map {#get_cross_project_map}

> Mappa tra progetti: i progetti leggibili (ciascuno nel proprio database), i collegamenti configurati tra di essi e le relazioni che il
> linker ha risolto da un progetto a un altro, aggregate per coppia di progetti e tipo. Con focusProjectId le relazioni tra progetti
> di quel progetto sono elencate entità per entità. Le entità di progetti diversi non vengono mai unite; le risoluzioni basate solo sul nome e le
> corrispondenze tra contratti degli endpoint sono inferite.

| Argomento | Tipo | Predefinito | Regole |
|---|---|---|---|
| `projectIds` | stringa[] | tutti quelli accessibili in lettura | |
| `focusProjectId` | string | – | Elenca le relazioni di questo progetto con altri progetti, entità per entità. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Vedi sopra. |

**Risultato.** Un [grafo esplorabile](#shared-objects) con `view: "cross-project"`; i nodi dei progetti contengono `storage`, `status` e `counts`
(`documents`, `entities`, `relations`). Se c'è un solo progetto leggibile, una nota indica <span class="ci-msg">Only one project is readable
or selected: there are no cross-project relations to show.</span>

## get_token_usage_summary {#get_token_usage_summary}

> Riepilogo dell'uso dei token (sola lettura): per un periodo, quante ricerche, chiamate di strumenti, risposte della chat e letture API hanno
> restituito contesto, i token restituiti, i token che un client avrebbe letto senza l'indice (i file interi dei risultati, una stima prudente) e
> i token risparmiati, per giorno e per canale. Il tuo utilizzo; gli amministratori vedono l'intera installazione e possono filtrare per progetto.
> Solo conteggi: non viene memorizzata alcuna query, passaggio o nome di file.

| Argomento | Tipo | Predefinito | Regole |
|---|---|---|---|
| `range` | stringa | `30d` | `7d`, `30d`, `90d`, `365d` o `all` (dal giorno più vecchio con dati) |
| `projectId` | stringa | tutti i progetti | solo amministratori |

**Risultato.** `range`, `from`, `to` (giorni UTC), `enabled` (se la raccolta è attiva), `rawRetentionDays`, `oldestDay`, `ownOnly`,
`totals` (`calls`, `returnedTokens`, `naiveTokens`, `naiveCalls`, `naiveReturnedTokens`, `savedTokens`, `savedPercent`, `results`,
`durationMs`, `estimatedCalls`), `byDay[]` (`day`, `calls`, `returnedTokens`, `naiveTokens`, `savedTokens`), `byChannel[]` (`channel`,
`totals`), `estimationMethod` e `estimationVersion`; per gli amministratori anche `overhead` (il costo misurato della raccolta).
`returnedTokens` sono caratteri / 4 (una stima), tranne per le risposte della chat, contate dal modello di chat. Vedi
[Analisi dei token](../user-guide/token-analytics) per come vengono calcolati i valori e cosa viene memorizzato. Le chiamate di questo
strumento non vengono registrate.

## get_build_state {#get_build_state}

> Legge lo stato della build di questo host ContextIndex (ufficiale, di sviluppo o modificata).

Nessun argomento. **Risultato.** Il testo `official`, `development` o `modified` (non JSON). Lo stesso stato viene mostrato da
`GET /api/v1/admin/diagnostics` e `contextindex diagnostics`; i plugin possono richiedere una build ufficiale, vedi
[Plugin](../administration/plugins.mdx).

## list_ui_contributions {#list_ui_contributions}

> L'interfaccia utente che i plugin aggiungono a ContextIndex (punto di estensione ui-contributions): pagine, sezioni e schede su pagine esistenti,
> elementi della barra superiore, sezioni delle impostazioni e temi, con le relative chiavi, tipi, slot e ID UI stabili. Gli amministratori vedono anche i
> contributi nascosti da un amministratore e quelli attualmente non disponibili (con il motivo). Sola lettura: nascondere e mostrare avvengono
> nell'amministrazione, nell'API o nella CLI. Vuoto senza un plugin selezionato e con licenza.

Nessun argomento. **Risultato.** Un elenco con `key`, `point`, `pluginId`, `pluginName`, `id`, `kind`, `title`, `description`, `slot`, `audience`,
`icon`, `uiId`, `route`, `order`, `hidden`, `available` e `problem`. Vedi [Pagine, schede e temi dei plugin](../administration/plugin-ui.mdx).

## list_plugin_data {#list_plugin_data}

> Elenca ciò che i plugin hanno memorizzato nel loro archivio dati (API dei plugin 1.6), in sola lettura. Senza pluginId: per ogni plugin il numero di
> voci, la dimensione, i progetti e se può scrivere (writable è false dopo la scadenza della sua licenza: i dati restano leggibili). Con pluginId: le
> voci (progetto, raccolta, chiave, tipo, dimensione, SHA-256, versione, ETag, tag, orari; mai i valori) in pagine (passa next come after).
> Gli amministratori vedono ogni voce, gli altri chiamanti le voci dei progetti che possono leggere. Leggi i valori con export_plugin_data.

| Argomento | Tipo | Predefinito | Regole |
|---|---|---|---|
| `pluginId` | stringa | – | Senza di esso: l'utilizzo di ogni plugin. |
| `projectId` | stringa | – | Solo le voci di questo progetto. |
| `collection` | stringa | – | Solo questa raccolta. |
| `keyPrefix` | stringa | – | Solo le chiavi che iniziano con questo testo. |
| `tag` | stringa | – | Solo le voci con questo tag. |
| `limit` | intero | `50` | al massimo 500 voci per pagina |
| `after` | stringa | – | Il valore `next` della pagina precedente |

Vedi [Dati dei plugin](../administration/plugin-data.mdx).

## export_plugin_data {#export_plugin_data}

> Esporta le voci memorizzate da un plugin con i relativi valori (API dei plugin 1.6), in sola lettura e con registrazione nell'audit: i valori JSON come JSON
> (json), i valori binari come Base64 (base64), con progetto, raccolta, chiave, versione, ETag, tag e orari. Al massimo limit voci e circa un megabyte
> di valori per chiamata (valuesTruncated: alcuni valori sono stati omessi; richiedi meno voci); passa next come after per la pagina successiva.
> Funziona anche dopo la scadenza della licenza di un plugin. Gli amministratori vedono ogni voce, gli altri chiamanti le voci dei progetti che possono leggere.

| Argomento | Tipo | Predefinito | Regole |
|---|---|---|---|
| `pluginId` | stringa | obbligatorio | L'ID del manifest del plugin |
| `projectId`, `collection`, `keyPrefix`, `tag` | stringa | – | Gli stessi filtri di `list_plugin_data` |
| `limit` | intero | `100` | al massimo 500 voci per pagina |
| `after` | stringa | – | Il valore `next` della pagina precedente |

**Risultato.** `pluginId`, `entries[]` (`projectId`, `collection`, `key`, `kind`, `contentType`, `tags`, `version`, `eTag`, `size`, `sha256`,
`createdAt`, `updatedAt`, `expiresAt`, `createdBy`, `updatedBy` e il valore come `json` o `base64`), `next` e `valuesTruncated`.

## Strumenti dei plugin {#plugin-tools}

I plugin del punto di estensione `mcp-tools` possono aggiungere strumenti propri. Compaiono in `tools/list` solo finché un amministratore ha selezionato
il provider in [Punti di estensione](../administration/plugins.mdx#extension-points) e la sua licenza lo consente; un plugin non può sostituire uno
strumento integrato. Gli strumenti dei plugin che si limitano a leggere sono disponibili per ogni chiamante. Gli strumenti dei plugin che modificano i dati vengono elencati e
possono essere chiamati solo su `/mcp`, con una chiave API o un token OAuth che include l'ambito `mcp:write`, e agiscono nei progetti che l'utente può gestire; il
server stdio locale non li offre mai. Ogni chiamata di uno strumento di un plugin viene registrata nell'audit (`plugin.mcp-tool-called`, `plugin.mcp-tool-denied`). Vedi
[Chi può chiamarlo](./remote-mcp.md#authentication).

## Errori {#errors}

Gli argomenti non validi e le informazioni mancanti vengono restituiti come **risultati degli strumenti con `isError: true`**, non come errori di protocollo. Il testo è
`An error occurred invoking '<tool>': <message>`, ad esempio
<span class="ci-msg">An error occurred invoking 'search_knowledge': Mode must be hybrid, keyword or semantic.</span>

| Messaggio | Causa |
|---|---|
| <span class="ci-msg">Nessuna entità indicizzata corrisponde a «…».</span> | Nessuna entità con questa chiave o questo nome (nei progetti leggibili, dopo l'applicazione dei filtri). |
| <span class="ci-msg">'…' matches N entities. Use one of the keys. Candidates: …</span> | Nome ambiguo; vedi [Chiavi delle entità](#entity-keys). |
| <span class="ci-msg">An entity key or name of 1-512 characters is required.</span> | `entity` vuoto o troppo lungo. |
| <span class="ci-msg">Project '…' was not found or you do not have access to it.</span> | Progetto sconosciuto, disabilitato o non leggibile. |
| <span class="ci-msg">The query must contain 1-1000 characters.</span> | `query` vuota o troppo lunga. |
| <span class="ci-msg">Mode must be hybrid, keyword or semantic.</span> | `mode` non valido. |
| <span class="ci-msg">Pagination is limited to the first 1000 results; refine the query.</span> | `page` oltre il limite. |
| <span class="ci-msg">direction must be downstream, upstream or both.</span> | `direction` non valido (`trace_dependencies`, `get_impact_diagram`). |
| <span class="ci-msg" data-key="Svc_ExplorerDirectionInvalid">direction deve essere both, outgoing o incoming.</span> | `direction` non valido (`get_file_dependencies`). |
| <span class="ci-msg" data-key="Svc_MinimumCertaintyInvalid">minimumCertainty deve essere verified, documented o inferred.</span> | `minimumCertainty` non valido. |
| <span class="ci-msg">Specify a documentId, or a projectId together with a path (source/relative/path.md).</span> | `get_document` senza un documento. |
| <span class="ci-msg" data-key="DocumentNotFound">Il documento non è stato trovato oppure non si dispone dell'accesso.</span> | Documento sconosciuto o non leggibile. |
| <span class="ci-msg">Authentication is required.</span> | L'account del chiamante è diventato inutilizzabile (ad esempio bloccato) mentre la credenziale era ancora accettata. |
| <span class="ci-msg">The request could not be completed. The error has been logged.</span> | Errore imprevisto del server; i dettagli sono disponibili solo nel log del server. |

**Come vengono registrati e conteggiati gli errori.** Questi errori sono causati dalla richiesta (un progetto, un documento o un'entità sconosciuti, accesso negato,
argomenti non validi o mancanti). Il server li registra come un'unica riga di livello **Informazioni** senza traccia dello stack, così un client che richiede un
documento inesistente non riempie di errori la pagina [Registri](../administration/logs), l'esportazione dei registri, gli avvisi o i contatori
degli errori. Le [Analisi MCP](../user-guide/mcp-analytics) li conteggiano come chiamate non riuscite con lo stato che l'API HTTP usa per lo stesso errore
(400, 401, 403, 404 o 409). Solo gli errori imprevisti del server vengono registrati al livello **Errore** con la traccia dello stack; vengono conteggiati con stato 500 e il
client riceve il messaggio generico <span class="ci-msg">The request could not be completed. The error has been logged.</span>

Una chiamata annullata (il client invia `notifications/cancelled` o chiude la connessione) interrompe il lavoro sul server e viene registrata come
annullata nelle analisi.

## Modifiche rispetto al prototipo {#changes-from-the-prototype}

Gli agenti o i prompt scritti per il server stdio del prototipo, implementato manualmente (prima della versione 1), usano nomi diversi:

| Prototipo | Attuale |
|---|---|
| `trace_relations` (`entityId`; relazioni candidate dirette e documentate) | `get_entity_relationships` (relazioni dirette con grado di certezza ed evidenze) o `trace_dependencies` (su più livelli) |
| `get_index_statistics` | `get_project_information` (statistiche) e `get_indexing_status` (esecuzioni, embedding in attesa, problemi) |
| `allProjects=true` su `search_knowledge` | Ometti `projectIds`: la ricerca viene eseguita in ogni progetto leggibile |
| `projectId` su `search_knowledge` / `find_entities`, progetti correlati aggiunti automaticamente | `projectIds` (array); progetti collegati solo con `includeLinkedProjects=true` |
| `includeCandidates` su `analyze_impact` / `get_impact_diagram` | `includeInferred` |
| `entityId` (`<project>:table:<name>`) | `entity`: una chiave (`table:sales.orders`) o un nome; limita i progetti con `projectIds` |
| `limit` | `pageSize` + `page` (ricerca, `find_entities`), `maxNodes` (strumenti per i grafi), `limit` (`get_entity_relationships`) |
| `get_document` con `id` / `full` | `documentId` o `projectId` + `path`, con `startLine` / `endLine` / `maxLines` |
| Errori come `{ "error": … }` con `isError: false` | Errori come risultati degli strumenti con `isError: true` |

## Pagine correlate {#related-pages}

- [MCP](./index.md) e [Collega un agente di programmazione](./connect-a-client.md).
- [MCP remoto tramite HTTP](./remote-mcp.md): autenticazione, limiti ed errori HTTP.
- [Concetti](../getting-started/concepts.md): progetti, sorgenti, entità e relazioni.
- [API HTTP](../http-api/index.md): le stesse conoscenze tramite REST.

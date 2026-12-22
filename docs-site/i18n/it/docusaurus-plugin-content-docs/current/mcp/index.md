---
title: MCP
description: Come ContextIndex fornisce agli agenti di programmazione conoscenze sui progetti tramite il Model Context Protocol, in locale su stdio o da remoto su Streamable HTTP, con strumenti integrati in sola lettura.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

ContextIndex è un **server MCP**. Un agente di programmazione (Claude Code, Codex CLI, GitHub Copilot in VS Code, Cursor e qualsiasi altro
client MCP) si connette al server e ne chiama gli strumenti invece di leggere migliaia di file: ricerca ibrida con riferimenti alle righe,
documenti completi, tabelle di database, relazioni tra entità, tracce delle dipendenze, analisi dell'impatto, architettura e struttura del progetto.

Gli stessi strumenti integrati (elencati nel [riferimento degli strumenti](./tools.md)) sono disponibili tramite due trasporti. Sono in **sola lettura**: nessuno
strumento integrato può modificare un file sorgente, la documentazione, la cronologia Git, l'indice o la configurazione di ContextIndex. Gli strumenti dei plugin
che modificano i dati sono possibili solo su `/mcp`, dopo che un amministratore li ha attivati e con l'ambito `mcp:write`; vedi
[Strumenti dei plugin](./tools.md#plugin-tools).

## Locale o remoto {#local-or-remote}

| | Locale (stdio) | Remoto (Streamable HTTP) |
|---|---|---|
| Come funziona | L'agente avvia `contextindex mcp`, un comando della [CLI](../cli/mcp.md), come processo figlio e comunica con esso tramite stdin e stdout | L'agente si connette a `http(s)://<host>/mcp` di un host web ContextIndex in esecuzione |
| Dove | Sulla macchina su cui viene eseguito l'agente, insieme all'indice (la directory dei dati) | Qualsiasi macchina in grado di raggiungere il server |
| Autenticazione | Nessuna: chiunque possa leggere la directory dei dati può leggere tutti i progetti che contiene | Una [chiave API](./remote-mcp.md#api-keys) o un [token di accesso OAuth](./remote-mcp.md#oauth) di un utente |
| Cosa può vedere | Tutti i progetti abilitati nell'indice locale | I progetti abilitati che l'utente può leggere (una chiave API può essere ulteriormente limitata ad alcuni progetti) |
| Database | Apre l'indice in sola lettura; non crea, aggiorna o modifica mai un database | La connessione dell'host web |
| Limite di frequenza | Nessuno | Token bucket per chiave API, utente o indirizzo (`RemoteMcp:RequestsPerMinute`, valore predefinito 240) |
| Analisi | Le chiamate agli strumenti vengono registrate con il trasporto `stdio` e il chiamante `local` | Le chiamate agli strumenti vengono registrate con il trasporto `http` e l'utente, l'id della chiave API o l'id del client OAuth |
| Uso tipico | Il computer di uno sviluppatore con ContextIndex installato localmente | Un server di team (modalità centralizzata) o un container |

Entrambi i trasporti offrono gli stessi strumenti con gli stessi argomenti e risultati; il [riferimento degli strumenti](./tools.md) si applica a entrambi. Puoi
usarli contemporaneamente: più agenti possono eseguire ciascuno il proprio server stdio mentre l'host web serve `/mcp`.

:::tip[Quale dovrei usare?]

Se ContextIndex viene eseguito sul tuo computer, usa **locale (stdio)**: nessuna chiave, nessuna rete, solo il comando da configurare. Se
ContextIndex viene eseguito su un server, in Docker o per un team, usa **remoto (HTTP)** con una chiave API, oppure OAuth se il tuo client lo supporta.
La pagina [Collegare un agente di programmazione](./connect-a-client.md) contiene la configurazione pronta all'uso per ogni client.

:::

## Cosa comunica il server all'agente {#what-the-server-tells-the-agent}

Quando un client si connette (`initialize`), ContextIndex comunica:

| Campo | Valore |
|---|---|
| `serverInfo.name` | `contextindex` |
| `serverInfo.version` | La versione del prodotto, la stessa restituita da `contextindex --version` e mostrata nell'interfaccia web (ad esempio `0.9.0-beta.1`) |
| `capabilities` | `tools`, `prompts`, `resources` e `logging`: il prompt `cite_sources` e il modello di risorsa dei passaggi citati, vedi [Prompt e risorse](./tools.md#prompt-and-resources). |
| `instructions` | Le istruzioni del server riportate di seguito. La maggior parte degli agenti le aggiunge al proprio prompt di sistema. |

Le istruzioni del server, parola per parola:

> ContextIndex provides read-only, source-backed knowledge about indexed software projects (documentation, source code, database
> schemas and their relationships). For questions about ContextIndex itself (its dashboard, settings and features)
> call search_documentation first and do not guess a feature it does not describe. For the indexed projects
> start with search_knowledge; open full text with get_document; use get_table_details,
> get_entity_relationships, trace_dependencies and analyze_impact for structural questions. For sub-projects, solutions, workspaces,
> modules, layers and how a project is organized call get_project_structure (get_project_information lists source folders, not
> sub-projects). For one value of a large JSON file call get_json_value with its JSON Pointer (e.g. /cases/12/result) instead of
> reading the whole document. Cite numbered sources in evidence order. Use the supplied clickable file:line Markdown links, preferring
> the local file when available, then the indexed dashboard. Relationship certainty: verified (proven by a parser/compiler),
> documented (stated in documentation), inferred (potential; only when includeInferred=true).

Ogni strumento integrato include le annotazioni MCP `readOnlyHint: true`, `destructiveHint: false`, `idempotentHint: true` e
`openWorldHint: false`. I client che chiedono conferma prima di eseguire strumenti di «scrittura» possono quindi eseguirli senza richiederla.

### Versioni del protocollo e dettagli dei trasporti {#protocol-versions}

I client che usano `initialize` possono aprire una sessione HTTP per le cartelle di lavoro. Dalla versione 2026-07-28 del protocollo, HTTP opera senza stato. [Fonti cliccabili negli assistenti di programmazione](./clickable-citations.md)

- la richiesta deve accettare sia `application/json` sia `text/event-stream`, altrimenti la risposta è `406 Not Acceptable`;
- le risposte includono `Cache-Control: no-store` (per il flusso: `no-cache,no-store`).

## Cosa non fa mai {#what-it-never-does}

- **Nessuna scrittura da parte degli strumenti integrati.** Nessuno strumento integrato modifica file sorgente, documentazione, cronologia Git, indice, impostazioni,
  utenti o chiavi; solo gli [strumenti dei plugin](./tools.md#plugin-tools) attivati con l'ambito `mcp:write` possono modificare i dati. L'indicizzazione, la
  configurazione dei progetti e l'amministrazione sono disponibili solo nell'interfaccia web, nell'API HTTP (con una sessione del browser) e nella CLI.
- **Nulla al di fuori dell'indice.** Gli strumenti restituiscono ciò che è stato indicizzato. Non aprono file arbitrari, non eseguono comandi e non accedono alla rete.
- **Nessuna chat e nessun modello.** MCP non espone né la Chat IA né l'amministrazione dei modelli.
- **Nessun segreto.** I risultati non contengono mai chiavi API, token o stringhe di connessione. I percorsi delle cartelle sorgente sul server sono mostrati solo ai
  chiamanti che possono gestire il progetto; le chiavi API, i token OAuth e il server stdio locale non li vedono mai.
- **Nessuna informazione su altri progetti.** I risultati sono limitati ai progetti che il chiamante può leggere. Un progetto che il chiamante non può
  leggere viene segnalato esattamente come uno che non esiste: <span class="ci-msg">Project '…' was not found or you do not have access
  to it.</span>
- **Nessun argomento memorizzato.** Le analisi MCP registrano il nome dello strumento, la durata, l'esito e le dimensioni, mai gli argomenti o i risultati.
- **Il server locale non modifica mai un database.** `contextindex mcp` rifiuta di avviarsi quando il database è assente o precedente alla versione del
  programma; vedi [contextindex mcp](../cli/mcp.md).

## Certezza e conoscenze locali in breve {#certainty}

Ogni entità e relazione in un risultato ha un **grado di certezza**:

| Certezza | Significato | Inclusa per impostazione predefinita |
|---|---|---|
| `verified` | Dimostrata da un parser o compilatore a partire da un artefatto sorgente (un vincolo DDL, un simbolo C# risolto, un manifesto di build) | Sì |
| `documented` | Dichiarata esplicitamente nella documentazione (tabelle strutturate, diagrammi, front matter, link) | Sì |
| `inferred` | Ricavata tramite euristiche (corrispondenze tra nomi, menzioni nel testo, convenzioni di denominazione): indica solo una relazione potenziale | No: passa `includeInferred=true` o `minimumCertainty=inferred` |
| `unknown` | Non è stato possibile determinare la destinazione (un riferimento non risolto o ambiguo) | No: segnalata tra i riferimenti non risolti |

Le evidenze indicano anche la provenienza di un fatto: `scope` (una copia di lavoro `local` o una fonte `approved`), `branch` e `commit` Git,
e `uncommitted` per i file con modifiche locali. Gli agenti che devono basarsi su conoscenze sottoposte a revisione passano `approvedOnly=true` e/o
`committedOnly=true`. Il [riferimento degli strumenti](./tools.md#common-filters) spiega questi filtri.

## Casi d'uso {#use-cases}

- **Prima di modificare una tabella:** «Quali applicazioni, servizi, tabelle e trigger potrebbero risentire di una modifica alla tabella Orders?»
  L'agente chiama `analyze_impact` e ottiene una risposta raggruppata con percorsi delle dipendenze, gradi di certezza e riferimenti a file e righe.
- **Primo approccio al progetto:** «Come è organizzato questo repository e cosa dipende dal modulo di fatturazione?» → `get_project_structure`,
  `get_architecture_map`, `trace_dependencies`.
- **Risposte fondate sulle fonti:** l'agente cerca con `search_knowledge`, apre le righe citate con `get_document` e le cita
  invece di formulare ipotesi.
- **Più repository:** un'istanza di ContextIndex contiene molti progetti, ciascuno nel proprio database; `search_knowledge` li cerca tutti
  contemporaneamente e indica il progetto di origine di ogni risultato.

## Pagine correlate {#related-pages}

- [Collegare un agente di programmazione](./connect-a-client.md): configurazione per ogni client.
- [MCP remoto tramite HTTP](./remote-mcp.md): chiavi API, OAuth, limiti ed errori.
- [Riferimento degli strumenti](./tools.md): tutti gli strumenti, gli argomenti e i campi dei risultati.
- [contextindex mcp](../cli/mcp.md): il server stdio locale.
- [Analisi MCP](../user-guide/mcp-analytics.mdx): chi chiama quale strumento, con quale frequenza e con quali tempi di risposta.

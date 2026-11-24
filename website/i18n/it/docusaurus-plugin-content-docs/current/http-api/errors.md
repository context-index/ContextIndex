---
title: Errori
description: Il formato problem details (RFC 9457) di ogni errore dell'API HTTP, i codici dei problemi, gli errori di validazione, i limiti di frequenza e di dimensione, con le relative cause e soluzioni.
---

Ogni errore di `/api/...` è un oggetto **problem details** (RFC 9457, in precedenza RFC 7807) con il tipo di contenuto
`application/problem+json`, in ogni ambiente, incluso Development. Le risposte non contengono mai stack trace, SQL, dettagli interni del file system
del server, intestazioni della richiesta o cookie: gli errori imprevisti vengono registrati sul server e ricevono una risposta con un messaggio generico.

## Il formato {#the-format}

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Not found",
  "status": 404,
  "detail": "The document was not found or you do not have access to it.",
  "traceId": "00-af04fd4b3ac6e222689bbb080e2995f4-f07eb072d99f86e4-02"
}
```

| Membro | Significato |
|---|---|
| `type` | Un link al codice di stato HTTP nella RFC 9110 (per `429`: RFC 6585, `https://tools.ietf.org/html/rfc6585#section-4`; `about:blank` per un codice di stato privo di tale link). Descrive il codice di stato, non il problema di ContextIndex. |
| `title` | Una sintesi breve e fissa del tipo di problema, ad esempio `Invalid request`, `Forbidden`, `Conflict`; altrimenti, la descrizione testuale del codice di stato. |
| `status` | Il codice di stato HTTP, ripetuto. |
| `detail` | Che cosa è andato storto esattamente, in inglese. Mostralo all'utente. Un problema senza un messaggio specifico riceve una frase corrispondente al suo codice di stato, ad esempio <span class="ci-msg">La richiesta è in conflitto con lo stato attuale della risorsa.</span> |
| `traceId` | L'ID di traccia W3C della richiesta. Riportalo quando segnali un problema: la voce del registro del server relativa alla richiesta contiene lo stesso ID. |
| `errors` | Solo per i problemi di validazione: un oggetto con una voce per ogni campo non valido, ciascuna contenente un elenco di messaggi. |
| `code` | Solo per i problemi che un client dovrebbe gestire nel codice: un identificatore stabile, vedi [Codici dei problemi](#problem-codes). |
| Altri membri | Alcuni problemi aggiungono dati: `candidates`, `reasons`, `role`, `fix`, `fallbackProvider`, `projectId`, `releasesUrl`. |

Ogni problema generato dal server contiene `type`, `title`, `status` e `detail`, oltre a `traceId`: il server completa i membri mancanti
prima di inviarlo. Scrivi i client basandoti su `status` e, se presente, `code`. `title` e `detail` sono destinati alle persone: `detail` può cambiare tra una versione e l'altra.

:::note[Messaggi in inglese]

I messaggi di errore dell'API e di MCP sono in inglese per ogni lingua dell'interfaccia e per qualsiasi valore di `Accept-Language`. L'interfaccia web mostra gli stessi messaggi
dei servizi tradotti.

:::

## Errori di validazione (400) {#validation-errors}

I parametri vengono validati prima dell'esecuzione dell'endpoint. Un problema di validazione indica ogni campo non valido in `errors`, mentre `detail` ripete il
primo come `field: message`:

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Invalid request", "status": 400,
  "detail": "mode: 'fuzzy' is not allowed. Allowed values: hybrid, keyword, semantic.",
  "errors": { "mode": ["'fuzzy' is not allowed. Allowed values: hybrid, keyword, semantic."] },
  "traceId": "00-…"
}
```

| Messaggio (in `errors`) | Causa | Soluzione |
|---|---|---|
| Il messaggio specifico del parametro, ad esempio <span class="ci-msg">Il testo di ricerca è obbligatorio.</span> (`q`); altrimenti <span class="ci-msg">Questo parametro è obbligatorio.</span> | Un parametro obbligatorio è assente o vuoto (`q`, `key`, `path`, `repository`, …) | Invia il parametro. |
| <span class="ci-msg">'\{value}' non è consentito. Valori consentiti: \{list}.</span> | Un valore esterno a un insieme chiuso (`mode`, `direction`, `minimumCertainty`, `storage`, `format`, `range`, `groupBy`, …), confrontato senza distinzione tra maiuscole e minuscole | Usa uno dei valori elencati. |
| <span class="ci-msg">Deve essere almeno \{n}.</span> | Un numero inferiore al minimo (`page=0`, `offset=-1`, `pageSize=0`) | Usa un numero pari o superiore al minimo. I valori **superiori** al massimo non generano un errore: vengono ridotti al limite. |
| <span class="ci-msg">Sono consentiti al massimo \{n} caratteri.</span> | Un testo più lungo del massimo consentito (ad esempio `q` con più di 1.000 caratteri) | Accorcia il testo. |
| <span class="ci-msg">'\{value}' non è valido qui: è previsto \{what}.</span> | Un valore che non può essere interpretato come il tipo del parametro: `page=abc` (<span class="ci-msg">è previsto un numero intero</span>), `sourceId=not-a-guid` (<span class="ci-msg">è previsto un GUID come 3f9c2a7e-5b1d-4c8e-9a6f-2d7b8e1c4a90</span>), una data (<span class="ci-msg">sono previste una data e un'ora come 2026-11-22T08:30:00Z</span>), `true`/`false` | Invia il valore nel formato previsto. Per gli insiemi chiusi, il messaggio elenca i valori consentiti. |

Un altro errore `400` senza `errors`, con titolo `Invalid request`:

| Dettaglio | Causa | Soluzione |
|---|---|---|
| <span class="ci-msg">Sono consentiti al massimo 50 valori per '\{name}'.</span> | Un parametro ripetuto (`project`, `kind`, `relationKind`, …) è stato inviato più di 50 volte | Invia al massimo 50 valori oppure ometti il filtro per usarli tutti. |

### Corpi delle richieste {#request-bodies}

| Codice di stato | Messaggio | Causa | Soluzione |
|---|---|---|---|
| 400 | <span class="ci-msg">body: Il corpo della richiesta non è un JSON valido (riga 1, posizione 14).</span> | Errore di sintassi JSON; la posizione lo individua | Correggi il JSON. |
| 400 | <span class="ci-msg">expiresInDays: È previsto un numero intero (riga 1, posizione 32).</span> | Un valore di tipo errato; viene indicato il campo (i campi annidati come `options.temperature`, gli elementi degli elenchi come `folders[0].path`). Il tipo previsto è uno tra: un numero intero, un numero, true o false, un valore testuale (stringa JSON), un GUID, una data e un'ora, un elenco (array JSON), un oggetto o un'enumerazione (<span class="ci-msg">uno tra: …</span>). | Invia il valore con il tipo JSON corretto. |
| 400 | <span class="ci-msg">Questa proprietà è obbligatoria.</span> (per ogni proprietà mancante) | Mancano proprietà obbligatorie del corpo | Aggiungile. |
| 400 | <span class="ci-msg">body: È richiesto un corpo della richiesta in formato JSON.</span> | L'endpoint richiede un corpo, ma non ne è stato inviato alcuno | Invia un corpo JSON (`{}` se tutto è facoltativo). |
| 415 | <span class="ci-msg">Invia il corpo della richiesta in formato JSON con l'intestazione Content-Type: application/json.</span> (titolo `Unsupported media type`) | Il corpo è stato inviato con un altro tipo di contenuto | Imposta `Content-Type: application/json`. |

### Regole verificate dai servizi {#service-validation}

Le regole che dipendono da più valori o dai dati memorizzati (una cartella di progetto esterna alle radici consentite, un profilo di embedding sconosciuto,
impostazioni di sistema non valide, un nome di chiave API) vengono verificate dal servizio. Generano un errore `400` con titolo `Validation failed` ed `errors`
con chiavi corrispondenti alle proprietà, ad esempio `Folders[docs].Path` per una cartella di un progetto o `SearchDefaultPageSize` per un'impostazione di sistema. Una regola
che mette in relazione due valori viene segnalata sul valore che la viola. Come per gli altri problemi di validazione, `detail` ripete il primo errore come
`field: message`; `errors` li contiene tutti.

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Validation failed", "status": 400,
  "detail": "Folders[docs].Path: An absolute folder path is required.",
  "errors": { "Folders[docs].Path": ["An absolute folder path is required."] },
  "traceId": "00-…"
}
```

Una regola del servizio che indica un parametro di query (ad esempio <span class="ci-msg">'from' deve precedere 'to'.</span>) è un problema di validazione
per quel parametro (titolo `Invalid request`).

## Autenticazione e autorizzazione {#authentication-and-authorization}

| Codice di stato | Titolo | Dettaglio | Causa | Soluzione |
|---|---|---|---|---|
| 401 | `Unauthorized` | <span class="ci-msg">È richiesta l'autenticazione: accedi all'interfaccia web (sessione del browser) oppure invia una chiave API come 'Authorization: Bearer cix_...'.</span> | Nessuna credenziale, una chiave API sconosciuta, scaduta o revocata, il proprietario della chiave disabilitato oppure un token OAuth non valido | Invia una chiave valida; creane una nuova se è scaduta. |
| 403 | `Forbidden` | <span class="ci-msg">L'autenticazione è riuscita, ma non hai il permesso di eseguire questa operazione: l'endpoint richiede un altro ruolo o permesso sul progetto, oppure una sessione del browser (le chiavi API sono di sola lettura).</span> | Una chiave API o un token OAuth su un endpoint di gestione, chat, monitoraggio o amministrazione, oppure un ruolo mancante | Usa una sessione del browser con il ruolo richiesto, vedi [Chi può chiamare cosa](./authentication.md#who-may-call-what). |
| 403 | `Forbidden` | <span class="ci-msg">È richiesto il permesso di amministratore.</span> | Un endpoint di amministrazione chiamato da un utente che non è amministratore (verificato nuovamente nel database a ogni richiesta) | Rivolgiti a un amministratore. |
| 403 | `Forbidden` | <span class="ci-msg">Non è possibile gestire questo progetto.</span> oppure <span class="ci-msg">Non è possibile gestire il progetto '\{0}'.</span> | Modifica, indicizzazione o annullamento delle esecuzioni di un progetto senza il permesso di gestione | Richiedi il permesso Gestisci sul progetto. |
| 403 | `Forbidden` | <span class="ci-msg">Solo gli amministratori possono creare progetti.</span> | Creazione di un progetto senza il ruolo di amministratore | Rivolgiti a un amministratore. |
| 403 | `CSRF check failed` | <span class="ci-msg">Intestazione X-Requested-With: ContextIndex mancante.</span> | Una richiesta che modifica lo stato, con il cookie di sessione ma senza l'intestazione CSRF | Aggiungi `X-Requested-With: ContextIndex`, vedi [l'intestazione CSRF](./authentication.md#the-csrf-header). |

Altri messaggi `403` provengono dai servizi, ad esempio i messaggi relativi alle chiavi API in [Autenticazione](./authentication.md#creating-a-key).

## Risorsa non trovata e metodo non consentito {#not-found}

| Codice di stato | Dettaglio | Causa | Soluzione |
|---|---|---|---|
| 404 | <span class="ci-msg">Nessun endpoint API corrisponde a \{METHOD} \{path}. Consulta /api/docs per gli endpoint disponibili.</span> | Il percorso non esiste (un errore di digitazione, un `/v1` mancante oppure un endpoint di un'altra versione) | Controlla il percorso in `/api/docs`. |
| 404 | <span class="ci-msg">La risorsa non esiste o non è accessibile.</span>, oppure un messaggio specifico come <span class="ci-msg">Il documento non è stato trovato oppure non si dispone dell'accesso.</span>, <span class="ci-msg">Il progetto '\{id}' non è stato trovato.</span>, <span class="ci-msg">Nessuna entità indicizzata corrisponde a '\{key}'.</span> | L'oggetto non esiste **oppure** non hai il permesso di leggerlo (i due casi sono volutamente indistinguibili) | Controlla l'ID o la chiave; richiedi l'accesso in lettura al progetto. Gli ID dei documenti cambiano quando un progetto viene spostato in un altro database. |
| 405 | <span class="ci-msg">\{METHOD} non è supportato da \{path}. Metodi consentiti: \{methods}.</span> (titolo `Method not allowed`) | Metodo HTTP errato | Usa uno dei metodi consentiti. |
| 405 | <span class="ci-msg">\{METHOD} non è supportato: questo endpoint MCP usa Streamable HTTP senza sessioni (nessun Mcp-Session-Id), quindi non ci sono flussi avviati dal server da aprire né sessioni da terminare. Invia messaggi JSON-RPC con POST.</span> (titolo `Method not allowed`, intestazione `Allow: POST`) | `GET /mcp` o `DELETE /mcp` (vedi [MCP](../mcp/index.md#protocol-versions)) | Invia messaggi JSON-RPC con `POST`. |

## Conflitti (409) {#conflicts}

Un errore `409` indica che la richiesta è valida, ma lo stato attuale non ne consente l'esecuzione. La maggior parte ha il titolo `Conflict` e un `detail` che indica cosa
fare, ad esempio <span class="ci-msg">L'esecuzione non è in corso né in coda.</span>, <span class="ci-msg">È già in corso un download.</span>,
<span class="ci-msg">Nessun download in corso.</span>, <span class="ci-msg">Gli avvisi sono disattivati dalla configurazione.</span>, un modello che sta
rispondendo, un profilo di connessione già esistente
(<span class="ci-msg">Esiste già un profilo di connessione postgresql. Modificalo o sostituiscilo; non è consentito un secondo profilo.</span>) oppure un
server ancora usato dai progetti. Attendi oppure modifica prima lo stato, come indicato dal messaggio.

### Entità ambigua {#ambiguous-entity}

`title`: `Ambiguous entity`. Un nome fornito come `key` o `focus` (traccia del grafo, impatto, dettagli dell'entità, esploratore) corrisponde a più entità.
Il problema contiene `candidates`, le entità corrispondenti con le rispettive chiavi:

```json
{ "title": "Ambiguous entity", "status": 409, "detail": "…", "candidates": [ { "key": "table:sales.orders", "…": "…" }, { "key": "class:Shop.Orders", "…": "…" } ] }
```

Ripeti la richiesta con la `key` completa dell'entità candidata desiderata.

## Codici dei problemi {#problem-codes}

I problemi ai quali un client dovrebbe reagire nel codice contengono un `code`. Questo è l'elenco completo:

| Codice | Codice di stato | Titolo | Dove | Significato e membri aggiuntivi | Soluzione |
|---|---|---|---|---|---|
| `storage-unavailable` | 409 | `Project database unavailable` | `POST /api/v1/manage/projects` | Il database scelto (PostgreSQL) non può predisporre il database del nuovo progetto. Non è stato creato nulla. `reasons`: i motivi; `fallbackProvider`: `"sqlite"` quando è possibile usare SQLite in alternativa. | Correggi la connessione PostgreSQL ([Connessioni ai database](../administration/database-connections.mdx)) oppure ripeti con `storage=sqlite&fallbackConfirmed=true&fallbackReason=…` per creare il progetto su SQLite (operazione registrata nel registro di audit). |
| `project-database-unavailable` | 503 | `Project database unavailable` | Qualsiasi endpoint che richieda il database di un progetto | Il database del progetto non è attualmente raggiungibile. `projectId`: il progetto. | Controlla il server del database e il database del progetto in [Database](../administration/database.mdx); riprova. Una ricerca federata non fallisce: segnala il progetto in `failedProjects`. |
| `create-database-privilege-missing` | 409 | `Database creation privilege missing` | Salvataggio di un profilo di connessione PostgreSQL, impostazione di PostgreSQL come predefinito per i nuovi progetti, selezione di un database di gestione PostgreSQL | Il ruolo PostgreSQL non può creare database (CREATEDB), capacità necessaria per ogni database di progetto. `role`: il ruolo; `fix`: l'istruzione da eseguire, ad esempio `ALTER ROLE "contextindex" CREATEDB;`; `reasons`: i problemi che bloccano l'operazione. Il dettaglio riporta <span class="ci-msg">'\{role}' non può creare database. Ogni progetto può avere un proprio database PostgreSQL, quindi questo ruolo richiede CREATEDB. Concedilo con: ALTER ROLE "\{role}" CREATEDB;</span> dopo <span class="ci-msg">La connessione PostgreSQL non è stata salvata.</span> oppure <span class="ci-msg">PostgreSQL non può essere l'opzione predefinita per i nuovi progetti.</span> | Un amministratore di database esegue l'istruzione `fix`; poi ripeti l'operazione. Vedi [pgvector non è disponibile](../troubleshooting/pgvector-not-available) per preparare il server. |
| `plugin-install-unavailable` | 409 | `Plugin installation not available` | `POST /api/v1/admin/plugins/packages` | <span class="ci-msg">L'installazione dei plugin non è ancora disponibile. I nuovi plugin saranno annunciati nella pagina dei rilasci.</span> `releasesUrl`: la pagina dei rilasci, a meno che i link di supporto non siano disattivati. | Attendi la pubblicazione dei plugin ([Plugin](../administration/plugins.mdx)). |
| `usage-statistics-disabled` | 409 | `Usage statistics cannot be sent` | `POST /api/v1/admin/usage-statistics/send` | <span class="ci-msg">Le statistiche d'uso sono disattivate.</span> | Attiva prima le statistiche di utilizzo oppure non inviarle. |
| `usage-statistics-no-endpoint` | 409 | `Usage statistics cannot be sent` | `POST /api/v1/admin/usage-statistics/send` | <span class="ci-msg">Nessun destinatario delle statistiche d'uso configurato (ContextIndex:UsageStatistics:Endpoint).</span> | Configura il destinatario, vedi [Riferimento della configurazione](../administration/configuration-reference.mdx). |

### Codici di errore nel flusso della chat {#chat-stream-codes}

La risposta della chat (`POST /api/v1/chat/conversations/{id}/messages`) viene trasmessa come `text/event-stream`. Gli errori **prima** dell'avvio del flusso
(una domanda vuota, una conversazione sconosciuta, la chat disabilitata, un modello non disponibile, una risposta già in corso) sono
normali risposte in formato problem (`400`, `404`, `409`). Gli errori **durante** la risposta arrivano come evento `error` con un `code`:

| Codice | Significato |
|---|---|
| `busy` | Troppe risposte sono in corso o in attesa. |
| `timeout` | La risposta ha richiesto troppo tempo. |
| `model-unavailable` | Il modello della conversazione non può essere utilizzato. |
| `model-not-loaded` | Il modello non è caricato e il caricamento automatico è disattivato. |
| `model-no-room` | Il modello non può essere caricato: è stato raggiunto il limite di memoria o il numero massimo di modelli caricati. |
| `model-load-failed` | Il caricamento del modello non è riuscito (con il motivo). |
| `model-ejected` | Un amministratore ha rimosso il modello dalla memoria. |
| `failed` | Qualsiasi altro errore (il messaggio è generico; i dettagli si trovano nel registro del server). |

Per `model-not-loaded`, `model-no-room` e `model-load-failed`, l'evento elenca anche le `alternatives`: i modelli che possono rispondere al momento. Vedi
[Chat IA](../user-guide/ai-chat.mdx).

## Troppo grande (413) {#too-large}

| Dettaglio | Dove | Soluzione |
|---|---|---|
| <span class="ci-msg">Il corpo della richiesta non deve superare 16384 byte.</span> (titolo `Request too large`) | Amministrazione dei plugin (`/api/v1/admin/plugins`, corpi JSON) | Invia un corpo più piccolo. |
| <span class="ci-msg">Il corpo della richiesta non deve superare 64 KB.</span> | File di licenza dei plugin (`PUT /api/v1/admin/plugins/licenses/{pluginId}`) | Verifica di caricare il file di licenza. |
| <span class="ci-msg">Il pacchetto non deve superare \{n} MB.</span> | Pacchetti dei plugin (`ContextIndex:Plugins:MaxPackageSizeMegabytes`, valore predefinito 64) | Usa un pacchetto più piccolo o aumenta il limite. |
| <span class="ci-msg">Il corpo della richiesta è troppo grande.</span> (titolo `Payload too large`) | Qualsiasi altro endpoint, quando viene superato il limite generale del server per le dimensioni delle richieste | Invia meno dati per richiesta. |

Tutti i limiti: [Versionamento e limiti](./versioning.md#request-size-limits).

## Troppe richieste (429) {#too-many-requests}

```text
HTTP/1.1 429 Too Many Requests
Retry-After: 60
Content-Type: application/problem+json

{"type":"https://tools.ietf.org/html/rfc6585#section-4","title":"Too many requests","status":429,"detail":"Too many requests. Wait before retrying.","traceId":"00-…"}
```

Il chiamante ha esaurito il numero di richieste consentite dal proprio limite di frequenza. `Retry-After` indica il numero di secondi da attendere. Attendi il tempo indicato, poi riprova; non riprovare in un ciclo.
I chiamanti API, MCP e OAuth ricevono questo corpo in formato problem; se un modulo di accesso viene rifiutato, viene visualizzata la pagina di errore. Per i limiti e come modificarli:
[Limiti di frequenza](./versioning.md#rate-limits).

## Errori del server (500, 503) {#server-errors}

| Stato | Dettaglio | Causa | Soluzione |
|---|---|---|---|
| 500 | <span class="ci-msg">Impossibile completare la richiesta. L'errore è stato registrato.</span> (titolo `Unexpected error`) | Un errore imprevisto sul server. I dettagli sono disponibili solo nel registro del server. | Riprova una volta. Se l'errore si ripete, cerca il `traceId` nel registro del server o nel pacchetto di [Diagnostica](../administration/diagnostics.mdx) e segnala il problema. |
| 503 | vedi `project-database-unavailable` | Il database di un progetto non è raggiungibile | Vedi [Codici dei problemi](#problem-codes). |

## Errori al di fuori del formato problem {#other-errors}

- **`400 Bad Request` per un nome host sconosciuto.** In modalità Locale il server risponde solo alle richieste indirizzate a `localhost`, `127.0.0.1`
  o `[::1]` (protezione contro il DNS rebinding). Una richiesta a un altro nome (ad esempio il nome del computer) riceve un semplice `400`. Configura
  `AllowedHosts` con i nomi che usi, oppure usa la modalità Centrale: vedi [Modalità di distribuzione](../administration/deployment-modes.mdx).
- **Gli endpoint OAuth** (`/connect/token`, `/connect/authorize`) restituiscono risposte di errore OAuth (`error`, `error_description`) come
  richiesto dalle specifiche OAuth.

## Pagine correlate {#related-pages}

- [API HTTP](./index.md), [Autenticazione](./authentication.md), [Versionamento e limiti](./versioning.md).
- [Diagnostica](../administration/diagnostics.mdx): il pacchetto di diagnostica per le segnalazioni dei problemi.

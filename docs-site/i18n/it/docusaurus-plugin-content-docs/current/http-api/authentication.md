---
title: Autenticazione
description: Come l'API HTTP riconosce il chiamante (sessione del browser, chiave API, token di accesso OAuth), l'header CSRF, i ruoli richiesti dai vari endpoint e la differenza tra 401 e 403.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Ogni endpoint di `/api/v1`, tranne `GET /api/v1/health`, richiede un chiamante autenticato. ContextIndex accetta tre tipi di credenziali.
Le operazioni consentite al chiamante dipendono dal tipo di credenziale **e** dal ruolo e dai permessi dell'utente sui progetti.

| Credenziale | Come viene inviata | Operazioni consentite |
|---|---|---|
| [Sessione del browser](#browser-session) | Il cookie `ContextIndex.Auth` ottenuto accedendo da `/account/login` | Tutte le operazioni consentite dal ruolo e dai permessi dell'utente sui progetti. Le richieste che modificano lo stato richiedono anche l'[header CSRF](#the-csrf-header). |
| [Chiave API](#api-keys) | `X-Api-Key: cix_…` oppure `Authorization: Bearer cix_…` | Dipende dagli [ambiti](#key-scopes) della chiave: `read` (ogni chiave) legge gli endpoint di esplorazione della conoscenza e del grafo, il documento OpenAPI e `/mcp`; `write` aggiunge gli endpoint di gestione, indicizzazione, chat e notifiche del proprietario; `admin` aggiunge l'amministrazione (solo chiavi di amministratori). Sempre al massimo ciò che il proprietario può fare, per i progetti del proprietario (eventualmente limitati a un sottoinsieme). |
| [Token di accesso OAuth](#oauth-access-tokens) | `Authorization: Bearer <access token>` | **Solo lettura**: gli stessi endpoint di una chiave API, per i progetti dell'utente. Viene rilasciato ai client MCP dal server di autorizzazione integrato. |

## Come viene scelta la credenziale {#how-the-credential-is-chosen}

Il server esamina ogni richiesta in quest'ordine:

1. Un header `X-Api-Key` oppure un header `Authorization` che inizia con `Bearer cix_`: la richiesta viene verificata come **chiave API**.
   Se sono presenti entrambi, `X-Api-Key` ha la precedenza.
2. Altrimenti, se il server OAuth è abilitato (`ContextIndex:OAuth:Enabled`, valore predefinito `true`) e la richiesta contiene
   `Authorization: Bearer <token>` con un token non vuoto: il token viene verificato come **token di accesso OAuth**.
3. Altrimenti viene usato il **cookie di sessione**. `Authorization: Bearer` con un token vuoto non costituisce una credenziale: un client con il campo del token
   vuoto continua a funzionare con la sessione del browser (è il comportamento su cui si basa la documentazione di riferimento dell'API in `/api/docs`).

Una credenziale presente ma non valida non viene ignorata silenziosamente: il server risponde alla richiesta con `401`.

## Sessione del browser {#browser-session}

L'accesso all'interfaccia web (con un account locale da `/account/login` o tramite Single Sign-On) crea il cookie di sessione.

| Proprietà | Valore |
|---|---|
| Nome | `ContextIndex.Auth` |
| Flag | `HttpOnly`, `SameSite=Lax`; `Secure` sempre in modalità centralizzata (a meno che `ContextIndex:AllowInsecureHttp` non sia `true`), altrimenti quando la richiesta usa HTTPS |
| Durata | 8 ore, con rinnovo a ogni utilizzo; è un cookie di sessione, che non viene conservato dopo la chiusura del browser |
| Nuova convalida | Circa ogni minuto (`ContextIndex:Security:SessionRevalidationInterval`, valore predefinito `00:01:00`): un account disabilitato o bloccato, una password modificata o un contrassegno di sicurezza reimpostato terminano la sessione. Quando un utente modifica la propria password, questo meccanismo termina tutte le sessioni dell'account, compresa quella corrente, e ne invalida i token OAuth; le chiavi API continuano a funzionare. |

Le sessioni del browser consentono l'accesso a ogni endpoint che il loro utente può usare. Le chiavi API consentono l'accesso agli endpoint di gestione, chat, monitoraggio
e notifiche solo con l'ambito `write` e agli endpoint di amministrazione solo con l'ambito `admin`; i token OAuth non lo consentono mai. Le credenziali dell'account
stesso (password, codici di recupero, metodi di accesso) si modificano solo in una sessione del browser.

Per le chiamate non autenticate a `/api`, `/mcp` e `/openapi`, il server non reindirizza mai alla pagina di accesso. Ogni risposta `401` include una
richiesta di autenticazione `WWW-Authenticate: Bearer` (RFC 9110), qualunque sia il componente del server che l'ha generata. Senza credenziali:

```text
WWW-Authenticate: Bearer realm="ContextIndex", error="invalid_token", error_description="Use an API key (X-Api-Key or Authorization: Bearer cix_...)"
```

Con una chiave API (`X-Api-Key` o `Authorization: Bearer cix_...`) sconosciuta, scaduta o revocata, oppure il cui proprietario è disabilitato:

```text
WWW-Authenticate: Bearer realm="ContextIndex", error="invalid_token", error_description="The API key is invalid, expired or revoked."
```

Un token di accesso OAuth non valido su `/mcp` riceve la richiesta di autenticazione OAuth con `resource_metadata` ([Token di accesso OAuth](#oauth-access-tokens)).

Uno script che necessita di un endpoint di gestione può accedere come il browser (vedi l'esempio
[Avviare l'indicizzazione](./index.md#example-indexing)). Preferisci le chiavi API ogni volta che l'accesso in lettura è sufficiente.

## L'header CSRF {#the-csrf-header}

Le richieste autenticate tramite cookie che modificano qualcosa (tutti i metodi tranne `GET`, `HEAD` e `OPTIONS`) sugli endpoint di gestione, chat,
monitoraggio, notifiche, database dei progetti e amministrazione devono includere:

```text
X-Requested-With: ContextIndex
```

I browser non possono inviare questo header al server di un altro sito senza una richiesta preliminare CORS, e ContextIndex non abilita CORS; quindi una pagina
web esterna non può far modificare al tuo browser i dati in ContextIndex. Le richieste autenticate con una chiave API o un token OAuth sono esenti (un
browser non li allega mai autonomamente), ma in ogni caso non possono accedere a questi endpoint.

Senza l'header, la risposta è `403`:

```json
{ "title": "CSRF check failed", "status": 403, "detail": "Missing X-Requested-With: ContextIndex header." }
```

La documentazione di riferimento dell'API in `/api/docs` precompila l'header per le operazioni che modificano lo stato.

## Chiavi API {#api-keys}

Le chiavi API sono destinate a script, processi CI e client MCP che eseguono solo operazioni di lettura. Creale e revocale in <span class="ci-ui" data-key="NavApiAccess">Accesso API</span>
nell'interfaccia web (vedi [Accesso API](../user-guide/api-access.mdx)) oppure tramite l'API stessa.

### Formato e archiviazione {#key-format}

- Una chiave è composta da `cix_` seguito da 43 caratteri (32 byte casuali, Base64url): ad esempio `cix_EXAMPLEonlyNotARealKey000000000000000000000`.
- Il **segreto viene mostrato una sola volta**, nella risposta alla richiesta di creazione. ContextIndex conserva solo il suo hash SHA-256 e il **prefisso** (i
  primi 12 caratteri, `cix_EXAMPLEo`), che gli elenchi mostrano per distinguere le chiavi.
- Ogni chiave ha un proprietario (l'utente che l'ha creata, oppure un altro utente se a crearla è un amministratore), un nome, una scadenza facoltativa e un
  elenco facoltativo di progetti.

### Invio di una chiave {#sending-a-key}

```bash
curl -H "X-Api-Key: cix_…" http://127.0.0.1:5184/api/v1/projects
curl -H "Authorization: Bearer cix_…" http://127.0.0.1:5184/api/v1/projects
```

I due header sono equivalenti. In `Authorization`, scrivi `Bearer` esattamente così (B maiuscola, uno spazio) prima della chiave.

### Cosa può fare una chiave: gli ambiti {#key-scopes}

| Ambito | Aggiunge | Chi può averlo |
|---|---|---|
| `read` | Gli endpoint di esplorazione della conoscenza e del grafo, `/openapi/v1.json` e `/mcp`. Ogni chiave lo ha; una chiave creata senza ambiti (ogni chiave creata prima dell'introduzione degli ambiti) è di sola lettura. | Tutti |
| `write` | Le azioni non amministrative del proprietario tramite `/api/v1`: gestione e indicizzazione dei progetti che il proprietario può gestire, esecuzioni, chat, monitoraggio dei progetti leggibili, le impostazioni di notifica e la lingua del proprietario. | Tutti (non supera mai i diritti del proprietario) |
| `admin` | Amministrazione (`/api/v1/admin/…`, creazione ed eliminazione di progetti, creazione di chiavi per altri utenti). Implica `write`. | Chiavi di amministratori, senza elenco di progetti |

- Gli ambiti valgono **solo sull'API HTTP**: su `/mcp` ogni chiave legge, qualunque siano i suoi ambiti.
- Le modifiche all'infrastruttura dei database (connessioni, database di gestione, database dei progetti) richiedono, oltre all'ambito `admin`, `ContextIndex:Api:AllowInfrastructureWithApiKeys=true` sul server (disattivato per impostazione predefinita); altrimenti rispondono `403`.
- Una chiave non fa mai più di ciò che il suo proprietario può fare **ora**: la chiave `admin` di un amministratore declassato perde subito l'amministrazione, e
  le chiavi di un proprietario disabilitato smettono di funzionare.
- Le credenziali del proprietario non sono mai raggiungibili con una chiave: la modifica della password, dei codici di recupero e dei metodi di accesso richiede una
  sessione del browser.
- Una richiesta con una chiave API non richiede l'header CSRF (i browser non inviano mai le chiavi autonomamente).

### Cosa può leggere una chiave {#what-a-key-can-read}

- Senza l'ambito `write` o `admin` una chiave è **di sola lettura**: consente l'accesso agli endpoint di esplorazione della conoscenza e del grafo,
  a `/openapi/v1.json` e a `/mcp`. Ogni altro endpoint risponde con `403`, anche per la chiave di un amministratore.
- Senza un elenco di progetti, la chiave può leggere ciò che il suo proprietario può leggere **ora**. Con un elenco di progetti, può leggere l'**intersezione** tra l'elenco
  e gli accessi attuali del proprietario: rimuovere un permesso al proprietario lo rimuove anche alla chiave. Le modifiche ai permessi diventano effettive
  entro circa 20 secondi.
- La chiave di un utente disabilitato smette di funzionare.

### Creazione di una chiave tramite l'API {#creating-a-key}

`POST /api/v1/account/api-keys` con una sessione del browser e l'header CSRF (oppure con una chiave che ha l'ambito `admin`):

```json
{ "name": "CI pipeline", "projectIds": ["shop-docs"], "expiresInDays": 90, "scopes": ["write"] }
```

`projectIds`, `expiresInDays` e `scopes` sono facoltativi (senza elenco: gli accessi del proprietario; senza scadenza: valida fino alla revoca; senza ambiti:
sola lettura). Gli amministratori possono aggiungere `"ownerUserId"` per rilasciare una chiave a un altro utente. Anche una chiave con l'ambito `admin` può creare chiavi,
mai con più ambiti di quelli che ha essa stessa. Sul server, `contextindex api-keys create --user <name> --scope write --expires-in-days 90`
rilascia una chiave senza browser ([modalità remota della CLI](../cli/remote-mode.md)). La risposta contiene il segreto:

```json
{ "id": "dc0029b5-1898-4ca1-9d62-4a2e93e4ef55", "name": "CI pipeline", "prefix": "cix_EXAMPLEo",
  "secret": "cix_EXAMPLEonlyNotARealKey000000000000000000000", "expiresAt": "2027-02-20T21:18:44+00:00", "projectIds": ["shop-docs"] }
```

| Messaggio | Stato | Causa | Soluzione |
|---|---|---|---|
| <span class="ci-msg" data-key="Svc_ApiKeyNameRequired">È richiesto un nome di 1-100 caratteri.</span> | 400 (campo `name`) | Nome vuoto o con più di 100 caratteri | Assegna alla chiave un nome breve. |
| <span class="ci-msg" data-key="Svc_ApiKeyExpiryRange">La scadenza deve essere compresa tra 1 e 3650 giorni.</span> | 400 (campo `expiresInDays`) | `expiresInDays` inferiore a 1 o superiore a 3650 | Usa un valore da 1 a 3650 oppure omettilo per non impostare una scadenza. |
| <span class="ci-msg">Unknown project(s): \{0}</span> | 400 (campo `projectIds`) | Un ID di progetto nell'elenco non esiste | Usa gli ID dei progetti mostrati in <span class="ci-ui" data-key="DiagRptProjects">Progetti</span>. |
| <span class="ci-msg" data-key="Svc_ApiKeyProjectsNotReadable">È possibile limitare le chiavi solo ai progetti leggibili.</span> | 403 | L'elenco contiene un progetto che non puoi leggere | Rimuovilo oppure chiedi a un amministratore l'accesso in lettura. |
| <span class="ci-msg" data-key="Svc_ApiKeySignInRequired">Le chiavi API possono essere create solo da utenti che hanno effettuato l'accesso.</span> | 403 | La richiesta è stata effettuata con un token OAuth o con una chiave API senza l'ambito `admin` | Crea le chiavi con una sessione del browser o con una chiave `admin`. |
| <span class="ci-msg">Unknown scope: use read, write or admin.</span> | 400 (campo `scopes`) | Un ambito diverso da `read`, `write`, `admin` | Usa questi tre. |
| <span class="ci-msg" data-key="Svc_ApiKeyAdminScopeNeedsAdministrator">Solo le chiavi degli amministratori possono avere l'ambito admin.</span> | 400 (campo `scopes`) | Il proprietario non è un amministratore | Usa `write` oppure rilascia la chiave a un amministratore. |
| <span class="ci-msg" data-key="Svc_ApiKeyAdminScopeAllProjects">Le chiavi con l'ambito admin non possono essere limitate a progetti.</span> | 400 (campo `projectIds`) | `admin` insieme a un elenco di progetti | Ometti l'elenco. |
| <span class="ci-msg" data-key="Svc_ApiKeyScopeExceedsCaller">Una chiave API non può creare una chiave con più ambiti di quelli che possiede.</span> | 403 | Una chiave `admin` ha chiesto più di quanto possiede | Chiedi meno ambiti. |
| <span class="ci-msg" data-key="Svc_ApiKeyOtherUsersAdminOnly">Solo gli amministratori possono creare chiavi per altri utenti.</span> | 403 | Creazione di una chiave per un altro utente senza il ruolo di amministratore | Rivolgiti a un amministratore. |

### Elenco e revoca {#listing-and-revoking}

| Richiesta | Effetto |
|---|---|
| `GET /api/v1/account/api-keys` | Le tue chiavi: `id`, `name`, `prefix`, `ownerUserId`, `projectIds`, `createdAt`, `expiresAt`, `lastUsedAt` (aggiornato al massimo ogni 5 minuti), `revokedAt`. Mai il segreto o il suo hash. |
| `GET /api/v1/account/api-keys?all=true` | Amministratori: le chiavi di tutti gli utenti. |
| `DELETE /api/v1/account/api-keys/{id}` | Revoca immediatamente la chiave (`204`). Puoi revocare le tue chiavi; gli amministratori possono revocare qualsiasi chiave. Anche la revoca di una chiave già revocata restituisce `204`. |

Messaggi di revoca: <span class="ci-msg" data-key="Svc_ApiKeyNotFound">Chiave API non trovata.</span> (`404`), <span class="ci-msg" data-key="Svc_ApiKeyCannotRevoke">Non è possibile revocare questa chiave.</span>
(`403`, la chiave appartiene a un altro utente e non sei un amministratore).

Le chiavi sconosciute, scadute e revocate ricevono una risposta `401`, come in caso di credenziale mancante. La creazione e la revoca delle chiavi vengono registrate nel registro
di audit (`apikey.created`, `apikey.revoked`).

## Token di accesso OAuth {#oauth-access-tokens}

I client MCP che supportano OAuth (ad esempio Claude Code o VS Code) ottengono i token di accesso dal server di autorizzazione OAuth 2.1
integrato in ContextIndex; l'utente accede e conferma l'accesso una sola volta. Il flusso, la registrazione dei client e gli endpoint sono descritti
in [MCP remoto tramite HTTP](../mcp/remote-mcp.md).

Gli stessi token sono accettati dagli endpoint di esplorazione della conoscenza e del grafo dell'API HTTP:

```bash
curl -H "Authorization: Bearer <access token>" http://127.0.0.1:5184/api/v1/search?q=orders
```

Un token viene accettato quando:

- la firma, la crittografia, la durata e l'emittente sono validi e il token non è stato revocato;
- il suo destinatario è la risorsa MCP di questo server, `<base URL>/mcp` (`ContextIndex:PublicBaseUrl` se impostato, altrimenti ricavato dalla
  richiesta);
- ha l'ambito `contextindex.read`;
- il suo utente esiste ancora, è abilitato, non è bloccato e non ha modificato le credenziali dal rilascio del token.

I token non contengono ruoli e sono di sola lettura, tranne per il fatto che l'ambito `mcp:write`, se l'utente lo ha consentito, permette agli strumenti MCP dei plugin di modificare dati su `/mcp` ([MCP remoto](../mcp/remote-mcp.md#authentication)). I token di accesso hanno una durata predefinita di 60 minuti (`ContextIndex:OAuth:AccessTokenLifetimeMinutes`);
i token di aggiornamento durano 14 giorni (`ContextIndex:OAuth:RefreshTokenLifetimeDays`). Un token rifiutato riceve una risposta `401` con
`WWW-Authenticate: Bearer error="invalid_token", error_description="The access token is invalid, expired or revoked.", resource_metadata="<base URL>/.well-known/oauth-protected-resource/mcp"`.

## Ruoli e permessi sui progetti {#roles-and-project-permissions}

| Ruolo | Significato |
|---|---|
| Amministratore | Tutti i progetti, tutte le funzioni di amministrazione. Il ruolo viene ricontrollato nel database a ogni richiesta di amministrazione, quindi un amministratore a cui viene rimosso il ruolo o che viene disabilitato perde immediatamente l'accesso. |
| Manutentore | Legge i progetti per i quali ha una concessione e gestisce (impostazioni, cartelle, indicizzazione) i progetti per i quali ha una concessione **Gestisci**. |
| Lettore | Legge i progetti per i quali ha una concessione. |

Le concessioni vengono assegnate per singolo progetto o per tutti i progetti, a utenti, ruoli o gruppi del provider di identità: vedi
[Utenti e accesso](../administration/users-and-access.mdx). Gli utenti non amministratori vedono solo i progetti per i quali hanno una concessione (accesso negato per impostazione predefinita). Il ruolo
limita ogni concessione, indipendentemente dal modo in cui raggiunge l'utente: per un Lettore, una concessione **Gestisci**, anche se assegnata a un gruppo, vale come **Lettura**
([Il ruolo limita ogni concessione](../administration/users-and-access.mdx#the-role-caps-every-grant)).

## Chi può chiamare cosa {#who-may-call-what}

| Endpoint | Sessione del browser | Chiave API (ambito) | Token OAuth |
|---|---|---|---|
| `GET /api/v1/health` | sì (anonimo) | sì | sì |
| Conoscenza, esplorazione del grafo, `/openapi/v1.json` | progetti leggibili | progetti leggibili, limitati dall'elenco di progetti della chiave | progetti leggibili |
| `/api/docs` (la pagina di riferimento) | sì | 403 | 403 |
| `GET /api/v1/manage/projects`, `GET /api/v1/manage/projects/{id}` | progetti che puoi vedere (percorsi delle cartelle solo per i progetti che puoi gestire) | `write` | 403 |
| `POST` e `DELETE /api/v1/manage/projects…` (creazione, eliminazione) | amministratori | `admin` | 403 |
| `PUT /api/v1/manage/projects/{id}`, `…/index`, `…/git`, `/api/v1/manage/runs…` | progetti che puoi gestire | `write` | 403 |
| `/api/v1/manage/projects/{projectId}/storage` (stato, verifica) | progetti che puoi gestire | `write` | 403 |
| `…/storage/plan`, `/change`, `/revert`, `/purge-shared-copy`, `/engine-index…` | amministratori | `admin` | 403 |
| `/api/v1/account/api-keys` | le tue chiavi; per gli amministratori, tutte le chiavi | `write` (elenco, revoca); `admin` (creazione) | 403 |
| `/api/v1/reports…` | progetti leggibili | `write` | 403 |
| `/api/v1/chat…` | solo le tue conversazioni (gli altri utenti, amministratori inclusi, ricevono `404`) | `write` | 403 |
| `/api/v1/monitoring…` | progetti leggibili; per confermare gli avvisi di progetto serve il permesso di gestione, per quelli di sistema il ruolo di amministratore | `write` | 403 |
| `/api/v1/account/notifications…`, `/api/v1/account/language` | solo il tuo utente | `write` | 403 |
| `/api/v1/admin/…` | amministratori | `admin` | 403 |

## 401 o 403 {#401-or-403}

| Stato | Significato | Cause tipiche |
|---|---|---|
| `401 Unauthorized` | Nessuna credenziale valida | Nessun header e nessuna sessione; una chiave API digitata in modo errato, scaduta o revocata; il proprietario della chiave è disabilitato; un token OAuth scaduto o revocato |
| `403 Forbidden` | Credenziale valida, operazione non consentita | Una chiave API senza l'ambito necessario, o un token OAuth, su un endpoint di gestione o amministrazione; un ruolo o un permesso sul progetto mancante; un header CSRF mancante |
| `404 Not Found` | Usato anche per progetti e documenti che non puoi leggere | Per non rivelare l'esistenza di altri progetti |

I dettagli dei problemi e i relativi testi sono elencati in [Errori](./errors.md#authentication-and-authorization).

## Pagine correlate {#related-pages}

- [API HTTP](./index.md), [Errori](./errors.md), [Versionamento e limiti](./versioning.md).
- [Accesso API](../user-guide/api-access.mdx): chiavi API nell'interfaccia web.
- [MCP remoto tramite HTTP](../mcp/remote-mcp.md): OAuth per i client MCP.
- [Utenti e accesso](../administration/users-and-access.mdx) e [Client OAuth](../administration/oauth-clients.mdx).
- [Rafforzamento della sicurezza](../administration/security-hardening.md).

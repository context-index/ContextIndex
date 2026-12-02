---
title: MCP remoto tramite HTTP
description: L'endpoint /mcp dell'host web – chiavi API, il server di autorizzazione OAuth 2.1 integrato con individuazione automatica, PKCE, consenso e registrazione dinamica dei client, limiti di frequenza, analisi, configurazione e tutti gli errori.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Un host web ContextIndex in esecuzione espone MCP tramite **Streamable HTTP** all'indirizzo `/mcp`, per gli agenti su altre macchine, nei container o per un
intero team. Ogni richiesta è autenticata, soggetta a limiti di frequenza e circoscritta ai progetti dell'utente che la effettua. Questa pagina descrive come
si autenticano i chiamanti, quali sono i limiti e cosa significa ciascun errore.

## L'endpoint {#the-endpoint}

| | |
|---|---|
| Indirizzo | `<base URL>/mcp`, ad esempio `https://contextindex.example.org/mcp`. Il campo <span class="ci-ui" data-key="Endpoint">Endpoint</span> nella pagina [Integrazioni &amp; MCP](./connect-a-client.md#remote-http-tab) mostra il tuo. |
| Metodi | `POST` · `GET` · `DELETE` |
| Intestazioni della richiesta | `Content-Type: application/json`, `Accept: application/json, text/event-stream` e le credenziali |
| Risposta | `text/event-stream` con un evento `message` per richiesta |
| Attivazione | `ContextIndex:RemoteMcp:Enabled` (valore predefinito `true`). Quando è `false`, `/mcp` non esiste e la pagina Sviluppatori mostra un avviso. |

L'URL di base è `ContextIndex:PublicBaseUrl`, se impostato; altrimenti viene ricavato dallo schema e dall'host della richiesta. Se usi un reverse proxy, imposta
`PublicBaseUrl` (e i proxy attendibili) in modo che i metadati OAuth e i frammenti generati riportino l'indirizzo pubblico; vedi
[Modalità di distribuzione](../administration/deployment-modes.mdx).

## Chi può chiamarlo {#authentication}

| Credenziale | Come viene inviata | Risultato |
|---|---|---|
| **Chiave API** | `Authorization: Bearer cix_…` o `X-Api-Key: cix_…` | Accesso in lettura del proprietario della chiave, eventualmente limitato ai progetti della chiave |
| **Token di accesso OAuth** | `Authorization: Bearer <token>` | Accesso in lettura dell'utente che ha effettuato l'accesso, dopo il consenso |
| Sessione del browser | Il cookie di sessione dell'interfaccia web | Accesso in lettura dell'utente (utile solo per gli strumenti basati su browser con la stessa origine) |

Tutte queste credenziali consentono solo l'accesso **in sola lettura** su `/mcp`: gli strumenti integrati si limitano a leggere e le chiavi API e i token OAuth non conferiscono mai
diritti di amministratore o gestore, nemmeno quando appartengono a un amministratore. Le modifiche ai permessi (concessioni, ruoli, disabilitazione di un account) diventano effettive entro 20
secondi.

L'unica eccezione è l'ambito `mcp:write` (un'impostazione della chiave API o un ambito OAuth confermato dall'utente): consente agli
**strumenti MCP dei plugin** che modificano i dati di agire nei progetti che l'utente può gestire, dopo che un amministratore ha attivato
questi strumenti in [Punti di estensione](../administration/plugins.mdx#extension-points). Ogni chiamata di questo tipo viene registrata.

### Chiavi API {#api-keys}

Le chiavi API sono le credenziali più semplici per gli agenti. Ogni utente crea le proprie nella pagina
[Accesso API](../user-guide/api-access.mdx) (navigazione laterale <span class="ci-ui" data-key="NavDevelopers">Sviluppatori</span> → <span class="ci-ui" data-key="NavApiAccess">Accesso API</span>), oppure con `POST /api/v1/account/api-keys` da una sessione del browser.

| Proprietà | Regola |
|---|---|
| Formato | `cix_` seguito da 43 caratteri casuali (32 byte casuali, Base64 URL). Viene memorizzato solo un hash SHA-256. |
| Visualizzazione | **Una sola volta**, alla creazione della chiave. In seguito è visibile solo il prefisso pubblico (i primi 12 caratteri). |
| Nome | Da 1 a 100 caratteri. |
| Scadenza | Da 1 a 3650 giorni, oppure mai. Le chiavi scadute vengono rifiutate. |
| Progetti | Tutti i progetti che il proprietario può leggere, oppure una selezione. Il proprietario deve poter leggere ogni progetto selezionato. |
| Proprietario | Se il proprietario viene disabilitato, bloccato o eliminato, la chiave diventa inutilizzabile. |
| Revoca | Immediata, dalla pagina Accesso API o con `DELETE /api/v1/account/api-keys/{id}`; gli amministratori possono revocare le chiavi di qualsiasi utente. |
| Ultimo utilizzo | Registrato al massimo ogni 5 minuti; visualizzato nelle pagine Accesso API e Integrazioni &amp; MCP. |

Le due forme di intestazione sono equivalenti. `Authorization: Bearer` deve essere scritto esattamente così, con la chiave che inizia con `cix_`;
qualsiasi altro valore in `Authorization: Bearer` viene trattato come un token OAuth.

:::warning[Non inserire le chiavi nei repository]

I file di configurazione come `.mcp.json` o `.cursor/mcp.json` vengono spesso inclusi nei commit. Fai riferimento alla chiave tramite una variabile d'ambiente
(`${CONTEXTINDEX_API_KEY}` in Claude Code, `${input:…}` in VS Code) oppure conserva il file fuori dal repository. Se una chiave viene esposta, revocala
dalla pagina Accesso API; non occorre modificare altro.

:::

### OAuth {#oauth}

ContextIndex include un **server di autorizzazione OAuth 2.1** (OpenIddict) conforme alla specifica di autorizzazione MCP. Ai client
che supportano OAuth per MCP (Claude Code, VS Code e altri) basta l'URL: individuano il server, fanno accedere l'utente tramite il
browser e aggiornano autonomamente i propri token. Non serve copiare manualmente alcuna chiave. Il server è attivo per impostazione predefinita (`ContextIndex:OAuth:Enabled`).

#### Come accede un client {#oauth-flow}

1. Il client chiama `/mcp` senza un token e riceve `401` con
   `WWW-Authenticate: Bearer resource_metadata="<base URL>/.well-known/oauth-protected-resource/mcp"`.
2. Legge i **metadati della risorsa protetta** (RFC 9728) a quell'indirizzo (disponibili anche su
   `/.well-known/oauth-protected-resource`):

   ```json
   {
     "resource": "https://contextindex.example.org/mcp",
     "authorization_servers": ["https://contextindex.example.org/"],
     "bearer_methods_supported": ["header"],
     "scopes_supported": ["contextindex.read", "mcp:write"],
     "resource_name": "ContextIndex",
     "resource_documentation": "https://contextindex.example.org/developers"
   }
   ```

3. Legge i **metadati del server di autorizzazione** su `/.well-known/oauth-authorization-server` (o
   `/.well-known/openid-configuration`): emittente, endpoint, `code_challenge_methods_supported: ["S256"]`, ambiti e, quando la registrazione
   dinamica è attiva, `registration_endpoint`. Ogni client è pubblico (PKCE, nessun segreto), quindi `token_endpoint_auth_methods_supported`
   e `revocation_endpoint_auth_methods_supported` elencano solo `none`.
4. Si registra, se non ha ancora un ID client e la [registrazione dinamica](#dynamic-client-registration) è attiva.
5. Apre il browser su `/connect/authorize` con il **flusso con codice di autorizzazione e PKCE** (solo `S256`), gli ambiti e
   `resource=<base URL>/mcp` (RFC 8707).
6. L'utente accede a ContextIndex (con un account locale o il Single Sign-On aziendale) e risponde nella [pagina del consenso](#consent).
7. Il client scambia il codice su `/connect/token` e riceve un token di accesso e, con `offline_access`, un token di aggiornamento.
8. Chiama `/mcp` con `Authorization: Bearer <access token>`.

#### Endpoint {#oauth-endpoints}

| Endpoint | Scopo |
|---|---|
| `/.well-known/oauth-protected-resource/mcp`, `/.well-known/oauth-protected-resource` | Metadati della risorsa protetta (RFC 9728) |
| `/.well-known/oauth-authorization-server`, `/.well-known/openid-configuration` | Metadati del server di autorizzazione |
| `/.well-known/jwks` | Chiavi pubbliche di firma |
| `/connect/authorize` | Autorizzazione (GET o POST); fa accedere l'utente e mostra la pagina del consenso |
| `/connect/token` | Endpoint dei token: solo concessioni `authorization_code` e `refresh_token` |
| `/connect/revoke` | Revoca dei token (RFC 7009) |
| `/connect/register` | Registrazione dinamica dei client (RFC 7591); restituisce `404` se non è attiva |

#### Ambiti {#scopes}

| Ambito | Testo nella pagina del consenso | Significato |
|---|---|---|
| `contextindex.read` | <span class="ci-ui" data-key="OAuthScopeRead">cercare e leggere la conoscenza dei tuoi progetti</span> | L'ambito di lettura. Sempre concesso, anche quando il client non lo richiede. Obbligatorio in ogni token. |
| `mcp:write` | <span class="ci-ui" data-key="OAuthScopeMcpWrite">modificare i dati dei progetti che gestisci tramite gli strumenti MCP dei plugin</span> | Solo se richiesto e confermato. Solo su `/mcp`, per gli strumenti MCP dei plugin che modificano i dati; l'API HTTP resta in sola lettura. |
| `openid` | <span class="ci-ui" data-key="OAuthScopeOpenId">confermare la tua identità</span> | Accesso tramite OpenID Connect |
| `profile` | <span class="ci-ui" data-key="OAuthScopeProfile">il tuo nome utente</span> | Il nome utente nel token di identità |
| `offline_access` | <span class="ci-ui" data-key="OAuthScopeOffline">restare connessa fino alla revoca (token di aggiornamento)</span> | Emette un token di aggiornamento |

Gli altri ambiti richiesti vengono ignorati. Anche i client registrati prima che esistesse `mcp:write` possono richiederlo: all'avvio ContextIndex aggiunge l'ambito a
ogni client (registrato come `oauth.client-updated`); decide comunque l'utente nella pagina del consenso.

#### La pagina del consenso {#consent}

Dopo l'accesso, l'utente vede <span class="ci-ui" data-key="OAuthConsentTitle">Autorizza applicazione</span>:

- <span class="ci-ui">&lt;nome client&gt; richiede l'accesso a ContextIndex come &lt;utente&gt;.</span>
- <span class="ci-ui">ID client &lt;id&gt;; al termine si verrà reindirizzati a &lt;indirizzo&gt;.</span>: verifica che l'indirizzo sia quello del tuo
  strumento (per un agente locale, `http://127.0.0.1:…` o `http://localhost:…`).
- Per i client registrati autonomamente, un avviso: <span class="ci-ui" data-key="OAuthConsentDynamicWarning">Questa applicazione si è registrata autonomamente e non è stata esaminata da un amministratore. Continua solo se hai avviato tu questo accesso.</span>
- Gli ambiti richiesti con il relativo significato (tabella sopra).
- <span class="ci-ui" data-key="OAuthConsentReadOnly">L'accesso è in sola lettura: l'applicazione può cercare e leggere i progetti a cui hai accesso, ma non può mai modificare dati né amministrare ContextIndex. L'accesso termina quando cambi la password o quando un amministratore rimuove l'applicazione.</span>
  Quando il client richiede `mcp:write`, lo sostituisce un avviso: <span class="ci-ui" data-key="OAuthConsentMcpWrite">L'applicazione chiede anche di modificare i dati:
  gli strumenti MCP dei plugin possono creare, modificare o eliminare contenuti a tuo nome nei progetti che puoi gestire. Ogni chiamata
  viene registrata nel registro di controllo. Approva solo le applicazioni di cui ti fidi.</span>
- I pulsanti <span class="ci-ui" data-key="OAuthConsentDeny">Nega</span> e <span class="ci-ui" data-key="OAuthConsentApprove">Consenti accesso in sola lettura</span> (con `mcp:write`: <span class="ci-ui" data-key="OAuthConsentApproveWrite">Consenti l'accesso</span>).

La decisione viene memorizzata per ciascuna coppia utente-client: all'accesso successivo dello stesso client, la pagina non viene mostrata, a meno che il client non la richieda
di nuovo (`prompt=consent`) o si sia registrato autonomamente (i client registrati autonomamente richiedono sempre il consenso). <span class="ci-ui" data-key="OAuthConsentDeny">Nega</span> restituisce
al client l'errore OAuth `access_denied`. Quando la richiesta non è valida o il client è sconosciuto, la pagina mostra
<span class="ci-msg" data-key="OAuthConsentInvalid">Questa richiesta di autorizzazione non è valida oppure l'applicazione non è registrata.</span>

La decisione vale per gli ambiti confermati: se un client richiede un ambito non ancora confermato (come `mcp:write`), la pagina viene
mostrata di nuovo.

#### Token {#tokens}

| | Durata | Impostazione |
|---|---|---|
| Codice di autorizzazione | 2 minuti | – |
| Token di accesso | 60 minuti | `ContextIndex:OAuth:AccessTokenLifetimeMinutes` (5–1440) |
| Token di aggiornamento | 14 giorni, rinnovati a ogni utilizzo | `ContextIndex:OAuth:RefreshTokenLifetimeDays` (1–365) |

- I token di accesso sono **vincolati alla risorsa** `<base URL>/mcp` (il loro destinatario, o audience) e includono `contextindex.read`. Funzionano su `/mcp`
  e sugli endpoint di lettura dell'[API HTTP](../http-api/authentication.md), mai sugli endpoint di gestione o amministrazione.
- Ogni richiesta verifica nuovamente l'utente. **La disabilitazione, il blocco o l'eliminazione dell'account, una modifica della password o del ruolo** invalida immediatamente tutti
  i token di accesso e di aggiornamento dell'utente (il token contiene un'impronta del contrassegno di sicurezza dell'account).
- **L'eliminazione del client** in <span class="ci-ui" data-key="OAuthClients">Client OAuth</span> revoca i relativi consensi e tutti i suoi token.
- I client possono revocare i propri token su `/connect/revoke`.
- I token vengono firmati e crittografati con chiavi RSA che ContextIndex genera una sola volta e memorizza in `<data directory>/keys/oauth-*.key`,
  crittografate con ASP.NET Core Data Protection. Gli operatori possono fornire certificati PKCS#12 in alternativa (`ContextIndex:OAuth:SigningCertificatePath`,
  `EncryptionCertificatePath` e le relative password).

#### Client registrati {#registered-clients}

Un amministratore registra i client OAuth in <span class="ci-ui" data-key="NavDevelopers">Sviluppatori</span> → <span class="ci-ui" data-key="OAuthClients">Client OAuth</span>
(`/admin/oauth-clients`, vedi [Client OAuth](../administration/oauth-clients.mdx)) oppure con `POST /api/v1/admin/oauth-clients`. I client
sono **pubblici** (nessun segreto), devono usare PKCE e possono usare solo le concessioni con codice di autorizzazione e token di aggiornamento.

| Campo | Regola e messaggio |
|---|---|
| ID client | Facoltativo; se vuoto, viene generato come `mcp-` seguito da 20 caratteri esadecimali. <span class="ci-msg">The client ID must be 3-100 characters (letters, digits, '.', '_', ':', '-').</span> Duplicato: <span class="ci-msg">An OAuth client with ID '…' already exists.</span> |
| Nome visualizzato | <span class="ci-msg">A display name of 1-100 characters is required.</span> Viene mostrato nella pagina del consenso. |
| URI di reindirizzamento | Da 1 a 10 (<span class="ci-msg">At least one redirect URI is required.</span>, <span class="ci-msg">At most 10 redirect URIs are allowed.</span>). Ciascuno deve essere assoluto (<span class="ci-msg">'…' is not an absolute URI.</span>), senza frammento né informazioni utente (<span class="ci-msg">'…' must not contain a fragment or user info.</span>), e usare `https`, `http://127.0.0.1`, `http://[::1]`, `http://localhost` oppure uno schema per uso privato basato sul dominio inverso, come `com.example.app:/oauth` (altrimenti <span class="ci-msg">'…' is not allowed: use https, http://127.0.0.1, http://[::1] or http://localhost, or a reverse-domain private-use scheme.</span>). |

:::tip[URI di reindirizzamento loopback senza porta]

Gli agenti da riga di comando restano in ascolto su una porta locale casuale per il reindirizzamento. Registra l'indirizzo di loopback **senza porta**, ad esempio
`http://127.0.0.1/callback` o `http://localhost/callback`: un URI di questo tipo accetta qualsiasi porta (RFC 8252). Fornisci all'agente l'ID client se
non può registrarsi autonomamente.

:::

#### Registrazione dinamica dei client {#dynamic-client-registration}

Molti client MCP si registrano autonomamente (RFC 7591) anziché richiedere un ID client. Questa funzione è **disattivata per impostazione predefinita**: gli amministratori registrano
i client esplicitamente. Attivala con `ContextIndex:RemoteMcp:AllowDynamicClientRegistration=true`. Una volta attivata:

- `POST /connect/register` accetta un documento JSON con i metadati del client e restituisce `201` con `client_id`, `client_id_issued_at`,
  `client_name`, `redirect_uris`, `grant_types`, `response_types`, `token_endpoint_auth_method: "none"` e `scope`;
- sono accettati solo client pubblici (`token_endpoint_auth_method` impostato su `none` o assente), le concessioni `authorization_code` e `refresh_token`, il
  tipo di risposta `code` e gli URI di reindirizzamento loopback o HTTPS (nessuno schema per uso privato); il nome predefinito è `MCP client`
  e viene troncato a 100 caratteri;
- le registrazioni sono soggette a limiti per indirizzo del client, come gli accessi (10 ogni 5 minuti per impostazione predefinita), vengono registrate nel registro di audit e contrassegnate come registrazioni autonome
  nell'elenco dei client; la relativa pagina del consenso mostra sempre l'avviso.

Gli errori sono documenti di errore OAuth con stato `400`:

| `error` | `error_description` |
|---|---|
| `invalid_client_metadata` | <span class="ci-msg">The request body must be a JSON client metadata document.</span> · <span class="ci-msg">Client metadata is required.</span> · <span class="ci-msg">Only public clients (token_endpoint_auth_method=none) can be registered.</span> · <span class="ci-msg">Only the authorization_code and refresh_token grant types are supported.</span> · <span class="ci-msg">Only the code response type is supported.</span> |
| `invalid_redirect_uri` | I messaggi relativi agli URI di reindirizzamento della tabella sopra |

#### Requisiti degli endpoint OAuth {#oauth-requirements}

- **HTTPS.** `/connect/*` e `/.well-known/*` rispondono tramite HTTP non crittografato solo ai client loopback (modalità locale, macchine degli sviluppatori) oppure quando
  `ContextIndex:AllowInsecureHttp=true` (TLS termina su un reverse proxy). Altrimenti: `400` con
  `{"error":"invalid_request","error_description":"HTTPS is required."}`.
- **Un indirizzo pubblico fisso in modalità centralizzata.** In modalità centralizzata, senza `ContextIndex:PublicBaseUrl` e senza
  `AllowedHosts` espliciti, l'emittente verrebbe ricavato dall'intestazione `Host`, che qualsiasi client può scegliere. Gli endpoint OAuth restituiscono quindi `503` con
  `temporarily_unavailable` e <span class="ci-msg">The OAuth authorization server is unavailable: in central mode its issuer and
  resource must not be taken from the request's Host header. Configure ContextIndex:PublicBaseUrl (or explicit AllowedHosts) and
  restart the server.</span> Lo stesso testo viene registrato come avviso all'avvio.

## Limiti di frequenza {#rate-limits}

| Elemento | Limite | Partizione | Impostazioni |
|---|---|---|---|
| `/mcp` e l'API HTTP | Token bucket: ricarica di 240 richieste al minuto, picchi fino a 240 (un minuto intero), fino a 20 richieste in attesa nella coda | Chiave API, altrimenti utente, altrimenti indirizzo del client | `ContextIndex:RemoteMcp:RequestsPerMinute`, oppure `ContextIndex:RateLimiting:ApiRequestsPerMinute`, `ApiBurst` (valore predefinito: le richieste al minuto), `ApiQueueLimit` (20) |
| `/connect/authorize`, `/connect/token`, `/connect/revoke` | 60 al minuto | Indirizzo del client | – |
| `/connect/register` (e accesso) | 10 ogni 5 minuti | Indirizzo del client | `ContextIndex:RateLimiting:AuthPermitLimit`, `AuthWindow` |

Una richiesta rifiutata riceve `429 Too Many Requests` con `Retry-After` (secondi) e un documento che descrive il problema: titolo
<span class="ci-msg">Too many requests</span>, dettaglio <span class="ci-msg">Too many requests. Wait before retrying.</span> Il server
stdio locale non ha limiti di frequenza. Vedi [Versionamento e limiti](../http-api/versioning.md) per gli aspetti relativi all'API HTTP.

## Analisi {#analytics}

Ogni chiamata a uno strumento, su entrambi i trasporti, viene registrata per le [Analisi MCP](../user-guide/mcp-analytics.mdx): nome dello strumento, trasporto (`http` o
`stdio`), esito (successo, errore, annullamento), durata, dimensioni degli argomenti e del risultato, una stima del numero di token del risultato
(caratteri ÷ 4) e il progetto, quando la chiamata ne specifica esattamente uno. Il chiamante viene identificato esclusivamente tramite la credenziale usata per l'autenticazione:
id utente, **id** della chiave API, id del client OAuth e metodo di autenticazione. **Gli argomenti e i risultati non vengono mai memorizzati.**

Il nome `clientInfo` che un client dichiara per sé viene conservato come etichetta non attendibile quando <span class="ci-ui" data-key="StoreMcpClientLabels">Memorizza le etichette dei client MCP</span>
è attivo (Impostazioni di monitoraggio; ASCII stampabile, massimo 64 caratteri). Le richieste MCP respinte (401/403) generano una notifica
di avviso quando sono almeno 20 in 15 minuti (`mcpAuthFailureWarningCount`).

## Client HTTP da script {#scripted-clients}

I client MCP come Claude Code e VS Code inizializzano la sessione da soli. Uno script o un piccolo programma che chiama `/mcp`
direttamente deve fare lo stesso. Per i client che si inizializzano, `/mcp` usa sessioni: una richiesta che porta l'header
`MCP-Protocol-Version` ma non un `Mcp-Session-Id` valido riceve `400`, perché solo una richiesta `initialize` può aprire una sessione.

1. **Invia prima `initialize`.** Non inviare `Mcp-Session-Id` con essa. La risposta contiene un header `Mcp-Session-Id`: conservane il valore.
2. **Invia `notifications/initialized`** con l'header di sessione, poi le richieste.
3. **Invia `Mcp-Session-Id` e `MCP-Protocol-Version` in ogni richiesta successiva.** Usa la versione del protocollo che hai inviato in `initialize`.
4. **Con `404` la sessione è scaduta** (o il server è stato riavviato): esegui di nuovo `initialize` e usa il nuovo ID di sessione.

Una richiesta senza `MCP-Protocol-Version` e senza sessione viene accettata per le chiamate `tools/list`, `tools/call` e `ping`, quindi il `curl`
su una riga di [Collegare un agente di programmazione](./connect-a-client.md) continua a funzionare. Gli script che inviano l'header devono inizializzarsi.

```bash
# 1. Initialize; the Mcp-Session-Id header of the response identifies the session
curl -s -D headers.txt https://contextindex.example.org/mcp \
  -H "Authorization: Bearer cix_YOUR_API_KEY" \
  -H "Content-Type: application/json" \
  -H "Accept: application/json, text/event-stream" \
  -d '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"my-script","version":"1.0"}}}'
SESSION=$(grep -i '^mcp-session-id:' headers.txt | cut -d' ' -f2 | tr -d '\r')

# 2. Confirm the initialization, then call a tool with the session header
curl -s https://contextindex.example.org/mcp \
  -H "Authorization: Bearer cix_YOUR_API_KEY" \
  -H "Mcp-Session-Id: $SESSION" \
  -H "MCP-Protocol-Version: 2025-06-18" \
  -H "Content-Type: application/json" \
  -H "Accept: application/json, text/event-stream" \
  -d '{"jsonrpc":"2.0","method":"notifications/initialized"}'
curl -s https://contextindex.example.org/mcp \
  -H "Authorization: Bearer cix_YOUR_API_KEY" \
  -H "Mcp-Session-Id: $SESSION" \
  -H "MCP-Protocol-Version: 2025-06-18" \
  -H "Content-Type: application/json" \
  -H "Accept: application/json, text/event-stream" \
  -d '{"jsonrpc":"2.0","id":2,"method":"tools/list"}'
```

```python
import requests

URL = "https://contextindex.example.org/mcp"
PROTOCOL = "2025-06-18"
HEADERS = {
    "Authorization": "Bearer cix_YOUR_API_KEY",
    "Content-Type": "application/json",
    "Accept": "application/json, text/event-stream",
}

def post(payload, session=None):
    headers = dict(HEADERS)
    if session:
        headers["Mcp-Session-Id"] = session
        headers["MCP-Protocol-Version"] = PROTOCOL
    response = requests.post(URL, headers=headers, json=payload, timeout=30)
    response.raise_for_status()  # 400 and 404 raise here; see the table below
    return response

init = post({"jsonrpc": "2.0", "id": 1, "method": "initialize",
              "params": {"protocolVersion": PROTOCOL, "capabilities": {},
                         "clientInfo": {"name": "my-script", "version": "1.0"}}})
session = init.headers["Mcp-Session-Id"]
post({"jsonrpc": "2.0", "method": "notifications/initialized"}, session)
print(post({"jsonrpc": "2.0", "id": 2, "method": "tools/list"}, session).text)  # an event stream
```

La risposta è un flusso di eventi, come descritto in [Collegare un agente di programmazione](./connect-a-client.md). Chiudi una sessione
che non ti serve più con `DELETE /mcp` e l'header `Mcp-Session-Id`.

## Errori {#errors}

I problemi della richiesta stessa vengono segnalati con codici di stato HTTP; i problemi all'interno di una chiamata a uno strumento vengono segnalati come **risultati dello strumento** con `isError: true` (vedi il
[riferimento degli strumenti](./tools.md#errors)).

| Stato | Quando | Cosa fare |
|---|---|---|
| `401` con `WWW-Authenticate: Bearer resource_metadata="…"` | Credenziali mancanti | Invia una chiave API oppure lascia che il client esegua il flusso OAuth. |
| `401` con `error="invalid_token"`, `error_description="The access token is invalid, expired or revoked."` | Un token OAuth scaduto, revocato, emesso per un'altra risorsa, privo di `contextindex.read` o il cui utente è cambiato | Il client aggiorna il token o esegue nuovamente l'accesso. |
| `401` con `WWW-Authenticate: Bearer realm="ContextIndex", error="invalid_token", error_description="The API key is invalid, expired or revoked."` | Una chiave API sconosciuta, scaduta o revocata, oppure il proprietario della chiave è disabilitato | Crea una nuova chiave. |
| `404` | `RemoteMcp:Enabled=false`, oppure un proxy non inoltra `/mcp` | Attiva l'impostazione o correggi la configurazione del proxy. |
| `400` con il testo `Bad Request: A new session can only be created by an initialize request.` | Una richiesta con `MCP-Protocol-Version` ma senza `Mcp-Session-Id` valido, come quella di uno script che non si è inizializzato | Invia prima `initialize`; vedi [Client HTTP da script](#scripted-clients). |
| `404` dopo che una sessione è stata emessa | La sessione è scaduta o il server è stato riavviato | Inizializza di nuovo; vedi [Client HTTP da script](#scripted-clients). |
| `406` | Nell'header `Accept` manca `application/json` o `text/event-stream` | Invia entrambi. |
| `429` | Limite di frequenza | Attendi il numero di secondi indicato da `Retry-After`. |
| `400` / `503` su `/connect/*` | Requisito relativo a HTTPS o a `PublicBaseUrl` | Vedi [Requisiti degli endpoint OAuth](#oauth-requirements). |

## Configurazione {#configuration}

| Chiave | Valore predefinito | Effetto |
|---|---|---|
| `ContextIndex:RemoteMcp:Enabled` | `true` | Espone `/mcp`. |
| `ContextIndex:RemoteMcp:RequestsPerMinute` | `240` | Frequenza di rifornimento del token bucket per API e MCP. |
| `ContextIndex:RemoteMcp:AllowDynamicClientRegistration` | `false` | Consente la registrazione autonoma secondo RFC 7591 su `/connect/register`. |
| `ContextIndex:OAuth:Enabled` | `true` | Abilita il server di autorizzazione integrato e i token OAuth su `/mcp` e sull'API di lettura. |
| `ContextIndex:OAuth:AccessTokenLifetimeMinutes` | `60` | 5–1440. |
| `ContextIndex:OAuth:RefreshTokenLifetimeDays` | `14` | 1–365. |
| `ContextIndex:OAuth:SigningCertificatePath` / `…Password`, `EncryptionCertificatePath` / `…Password` | – | Certificati PKCS#12 al posto delle chiavi generate. |
| `ContextIndex:PublicBaseUrl` | – | Indirizzo pubblico; fissa l'emittente e la risorsa `<PublicBaseUrl>/mcp`. Obbligatorio per OAuth in modalità centralizzata, a meno che `AllowedHosts` non sia impostato esplicitamente. |
| `ContextIndex:AllowInsecureHttp` | `false` | Accetta HTTP non cifrato sugli endpoint OAuth (TLS gestito da un proxy). |

Nelle variabili d'ambiente, `:` diventa `__` (ad esempio `ContextIndex__RemoteMcp__AllowDynamicClientRegistration=true`). Tutte le chiavi:
[Riferimento della configurazione](../administration/configuration-reference.mdx).

## Pagine correlate {#related-pages}

- [Collega un agente di programmazione](./connect-a-client.md).
- [Riferimento degli strumenti](./tools.md).
- [Accesso API](../user-guide/api-access.mdx) e [Client OAuth](../administration/oauth-clients.mdx).
- [Autenticazione dell'API HTTP](../http-api/authentication.md).
- [Rafforzamento della sicurezza](../administration/security-hardening.md).

---
title: Rafforzamento della sicurezza
description: Una lista di controllo per eseguire ContextIndex come server per un team – TLS e proxy, accesso, sorgenti, ruoli del database con privilegi minimi, segreti e portachiavi, connessioni in uscita, plugin, monitoraggio e audit.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

ContextIndex è sicuro per impostazione predefinita su una singola macchina: in modalità locale ascolta solo su `127.0.0.1`, non stabilisce connessioni in uscita, tranne il controllo degli aggiornamenti
(una richiesta al giorno all'API GitHub Releases senza dati dell'installazione, attivato per impostazione predefinita e facile da disattivare), a meno che
un amministratore non lo richieda e archivia i segreti in forma crittografata. Un **server per un team** (modalità centralizzata) è raggiungibile da altri utenti, quindi richiede
alcune scelte consapevoli. Questa pagina contiene la lista di controllo; le pagine collegate spiegano ogni aspetto.

## Cosa fa ContextIndex autonomamente {#built-in}

| Area | Protezione integrata |
|---|---|
| Rete | La modalità locale si associa a `127.0.0.1:5184` e accetta solo i nomi `Host` `localhost`, `127.0.0.1` e `[::1]` (protezione contro il DNS rebinding). La modalità centralizzata aggiunge HSTS, cookie sicuri e intestazioni inoltrate solo da proxy attendibili. |
| Risposte | Intestazioni di sicurezza su ogni pagina: una Content-Security-Policy, `X-Frame-Options: DENY`, `X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer`, `Permissions-Policy`; `Cache-Control: no-store` per l'API e MCP; errori senza tracce dello stack. |
| Account | Password di almeno 12 caratteri, sottoposte a hashing con PBKDF2; un account viene bloccato per 15 minuti dopo 5 accessi non riusciti (gli accessi diretti dalla macchina locale in modalità locale sono soggetti a limiti di frequenza, ma non causano mai il blocco). Le sessioni durano 8 ore, con scadenza rinnovata a ogni attività, e vengono verificate nel database degli utenti ogni minuto (`ContextIndex:Security:SessionRevalidationInterval`), quindi la disabilitazione di un utente o la riduzione dei suoi privilegi termina le sue sessioni entro tale intervallo. Secondi fattori facoltativi (app di autenticazione, passkey, codice via e-mail o SMS) e accesso senza password tramite passkey e link di accesso, con un criterio che può rendere obbligatorio un secondo fattore ([Metodi di accesso](./sign-in-methods)). |
| Primo avvio | Ogni configurazione al primo avvio richiede un token di configurazione monouso, visualizzato solo nella console e nel log del server, valido per 30 minuti, archiviato come hash ed eliminato quando viene creato il primo amministratore. Non esiste un'opzione per disattivarlo ([Recupero della password](./password-recovery#the-setup-token)). |
| Password dimenticate | 10 codici di recupero monouso per account locale (archiviati come hash), un link di reimpostazione via e-mail solo quando il funzionamento dell'e-mail è verificato, reimpostazioni da parte degli amministratori e riga di comando sul server. Le risposte non rivelano mai se un account esiste ([Recupero della password](./password-recovery)). |
| Limiti di frequenza | Accesso, configurazione, codici di recupero, reimpostazione della password, secondo passaggio e link di accesso: 10 tentativi ogni 5 minuti per indirizzo; per i codici di recupero e del secondo passaggio errati si applica anche un limite di 5 tentativi per account in 15 minuti. API e MCP: un token bucket per chiave API, utente o indirizzo (240 al minuto per impostazione predefinita). Ricerche, analisi di impatto e report nell'interfaccia: 4 alla volta per utente. Le richieste rifiutate ricevono `429` con `Retry-After`. |
| Accesso | L'accesso ai progetti è negato in assenza di una concessione esplicita e viene verificato a ogni query; i progetti sconosciuti e quelli a cui non si ha accesso risultano indistinguibili. Le chiavi API consentono solo la lettura, a meno che non sia stato scelto per loro l'ambito `write` o `admin` (solo API HTTP; `admin` solo per un amministratore); i token OAuth consentono solo la lettura. `mcp:write` permette soltanto agli strumenti MCP dei plugin di modificare i dati. |
| Sorgenti | Solo gli amministratori scelgono cosa leggere; le cartelle sorgenti devono trovarsi sotto le radici consentite; la directory dei dati viene sempre rifiutata. Git viene eseguito senza shell, richieste interattive o gestori delle credenziali e non esegue mai filtri o hook dei repository. |
| Segreti | Le password delle connessioni ai database, i segreti dei canali e le chiavi OAuth sono crittografati con il portachiavi di Data Protection, non vengono mai più visualizzati, non vengono mai registrati nei log e non vengono mai inclusi nei pacchetti diagnostici. |
| Connessioni in uscita | Nessun servizio di IA esterno. Le connessioni in uscita avvengono solo per azioni di un amministratore (download dei modelli con checksum prefissati, repository Git remoti, ricerca web della chat se abilitata), per il [controllo degli aggiornamenti](./updates#update-check) quando è attivo (attivato per impostazione predefinita: una richiesta al giorno all'API GitHub Releases senza dati dell'installazione), per il provider di identità e i canali di notifica configurati e per le [statistiche d'uso anonime](./usage-statistics) quando sono attive (solo conteggi; la pagina mostra il report esatto). |

## Lista di controllo per un server per un team {#checklist}

### Rete e TLS {#network-and-tls}

- Esegui in **modalità centralizzata**: `ContextIndex__DeploymentMode=Central` ([Modalità locale e centralizzata](./deployment-modes)).
- Usa esclusivamente **HTTPS**. Termina TLS su un reverse proxy (nginx, Traefik, IIS, un bilanciatore di carico cloud) oppure fornisci a Kestrel un certificato
  (`Kestrel:Certificates:Default:Path`).
- Se usi un proxy, inseriscilo in `ContextIndex__TrustedProxies__0` o `ContextIndex__TrustedNetworks__0` (CIDR). Imposta
  `ContextIndex__AllowInsecureHttp=true` **solo** quando il proxy comunica con ContextIndex tramite HTTP non crittografato su una rete privata.
- Imposta `ContextIndex__PublicBaseUrl` sull'indirizzo esterno. Definisce l'emittente OAuth e la risorsa MCP; in sua assenza vengono ricavati
  dall'intestazione `Host` della richiesta.
- Imposta `AllowedHosts` sui nomi del server (ad esempio `contextindex.example.org`), in modo da rifiutare le richieste per altri nomi host.
- Non esporre il server a Internet se non è necessario; una VPN o una rete interna è la scelta predefinita più sicura.

### Accesso e permessi {#sign-in-and-access}

- Usa il provider di identità aziendale ([Single sign-on](./single-sign-on)) e associa i gruppi ai ruoli (`AdministratorGroups`,
  `MaintainerGroups`). Mantieni attivo `AutoProvisionUsers` solo se ogni membro della directory può accedere come Lettore.
- Limita il numero di amministratori, assegna ai manutentori *Gestisci* solo sui loro progetti e concedi *Leggi* per progetto o gruppo
  anziché per tutti i progetti ([Utenti e accessi](./users-and-access)).
- Per gli account locali, richiedi un secondo fattore almeno per gli amministratori in [Metodi di accesso](./sign-in-methods); preferisci passkey e
  app di autenticazione e lascia disattivati gli SMS se sono disponibili alternative migliori. Usa HTTPS con un nome host affinché le passkey funzionino e imposta l'ID della relying
  party (`PublicBaseUrl` o `ContextIndex:Passkeys`) prima che gli utenti registrino le passkey.
- Configura e verifica l'e-mail ([Notifiche](./notifications#e-mail-smtp)) affinché gli utenti possano reimpostare autonomamente le password dimenticate e mantieni
  almeno due amministratori che abbiano salvato i propri codici di recupero ([Recupero della password](./password-recovery)).
- Completa la configurazione al primo avvio subito dopo l'installazione: fino ad allora, il token di configurazione nel log del server è la chiave di accesso all'installazione.
- Imposta `ContextIndex:Oidc:MaxSessionLifetime` su una durata sufficientemente breve da rendere effettive le rimozioni dai gruppi (un giorno per impostazione predefinita).
- Lascia disattivato `ContextIndex:RemoteMcp:AllowDynamicClientRegistration` e registra esplicitamente i client MCP
  ([Client OAuth](./oauth-clients)).
- Chiedi agli utenti di assegnare alle chiavi API una scadenza e una restrizione ai progetti, e di lasciarle in sola lettura a meno che uno script debba modificare qualcosa
  ([Accesso API](../user-guide/api-access)).
- Attiva l'[agente client](./client-agents) solo per gli utenti che ne hanno bisogno (ruoli, gruppi o utenti consentiti dal suo criterio). I suoi
  token di dispositivo funzionano solo nel protocollo dell'agente, vengono verificati nel database a ogni richiesta, ruotano ogni 7 giorni e revocano il
  dispositivo se un token sostituito viene riutilizzato. Revoca subito i dispositivi di un computer smarrito; eliminare un utente revoca tutti i suoi dispositivi.

### Sorgenti {#sources}

- Configura `ContextIndex:AllowedSourceRoots`: in modalità centralizzata non viene accettata alcuna cartella sorgente finché non imposti le radici. Usa cartelle
  dedicate ai cloni, evitando le directory personali.
- Per le copie mirror remote, limita gli host con `ContextIndex:Git:AllowedRemoteHosts` e usa una chiave di distribuzione tramite
  `ContextIndex:Git:SshCommand` (`ssh -i /keys/deploy_key -o IdentitiesOnly=yes -o BatchMode=yes`), mai una chiave personale.
- Esegui ContextIndex con l'account proprietario dei repository anziché impostare `CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES`.
- Mantieni il criterio per i worktree su *Automatico*: in modalità centralizzata blocca i progetti che combinano worktree dello stesso repository
  ([Impostazioni](./settings#indexing-defaults)).
- Agente client: metti l'archivio dei contenuti (`ContextIndex:ClientAgents:StorageDirectory`) su un volume cifrato e includilo nel backup con la directory dei dati; contiene il codice sorgente sincronizzato di ogni dipendente. Ogni utente ha un'area propria, con il nome di un hash con chiave del suo id, e nessuna richiesta rivela ciò che archivia un altro utente ([Protocollo di sincronizzazione dell'agente client](../developer-guide/client-agent-protocol#isolation)).

### Database {#databases}

- Usa PostgreSQL per un server per un team, con un ruolo dedicato a ContextIndex anziché il superutente.
- Per i database dei progetti, usa un ruolo di provisioning con `CREATEDB` (senza privilegi di superutente) e un **ruolo di esecuzione** separato che ne sia privo
  ([Connessioni ai database](./database-connections)). ContextIndex legge e scrive nei database dei progetti solo con il ruolo di esecuzione.
- Crittografa la connessione al server del database: <span class="ci-ui" data-key="TlsMode">Modalità SSL/TLS</span> *Richiedi* con
  <span class="ci-ui" data-key="CertificateValidation">Convalida del certificato</span> *Autorità di certificazione e nome host* e il certificato radice del server in
  `<data>/certificates` quando non è presente nell'archivio dei certificati attendibili del sistema.
- Conserva la stringa di connessione in una variabile di ambiente o in un archivio dei segreti, mai in un file `appsettings.json` sotto controllo di versione.
- Mantieni `ContextIndex:Database:Migrations:AutomaticUpgrade` su `Safe`, in modo che uno schema PostgreSQL venga aggiornato solo dopo la tua conferma
  di un backup.

### Segreti e portachiavi {#secrets-and-the-key-ring}

- Limita l'accesso alla [directory dei dati](./data-directory) all'account del servizio: contiene il database, le copie mirror e il portachiavi.
- Su Linux e macOS, configura `ContextIndex:DataProtection:CertificatePath` (PFX) per crittografare il portachiavi a riposo. Su Windows,
  DPAPI lo protegge per l'account del servizio; mantieni lo stesso account quando esegui una migrazione.
- Se lo desideri, assegna al server OAuth certificati dedicati (`ContextIndex:OAuth:SigningCertificatePath`,
  `…:EncryptionCertificatePath`).
- Esegui il backup di `keys/` insieme ai database e proteggi i backup con lo stesso livello di sicurezza del server: contengono il portachiavi.

### Connessioni in uscita {#outbound-connections}

- Ambienti isolati dalla rete o soggetti a vincoli normativi: `ContextIndex:Updates:Allowed=false` (il controllo degli aggiornamenti è attivato per impostazione predefinita), `ContextIndex:Chat:WebSearchAllowed=false`,
  statistiche di utilizzo disattivate ([Statistiche d'uso anonime](./usage-statistics), oppure `ContextIndex:UsageStatistics:Endpoint` impostato su un valore
  vuoto) e `ContextIndex:Models:DownloadBaseUrl` e `ContextIndex:Chat:DownloadBaseUrl` che puntano a un mirror interno.
- Limita i download dei modelli agli host di cui ti fidi (`ContextIndex:Chat:AllowedDownloadHosts`).
- Usa endpoint HTTPS per i webhook e TLS per SMTP ([Notifiche](./notifications)).
- ONNX Runtime, che esegue i modelli di embedding locali, nelle sue build ufficiali raccoglie per impostazione predefinita dati d'uso per Microsoft. ContextIndex disattiva questa raccolta prima dell'avvio di ONNX Runtime su Linux e macOS e nelle build Windows con il runtime CPU. La build Windows predefinita (DirectML) non ha questo interruttore: il suo evento di avvio (versione del runtime, CPU, memoria) viene ancora scritto nel tracciamento eventi di Windows; gli eventi successivi sono disattivati.

### Plugin {#plugins}

- Disattiva `ContextIndex:Plugins:Enabled` (`false`) se non ti serve alcun plugin: i plugin vengono eseguiti all'interno del processo ContextIndex con i suoi diritti. Vengono caricati solo i plugin approvati da un amministratore.
- Approva i plugin in base all'hash e imposta `ContextIndex:Plugins:Signing:RequireTrustedSignature=true` con le chiavi dei tuoi editori
  ([Plugin](./plugins)).

### Monitoraggio e audit {#monitoring-and-audit}

- Configura un canale di notifica per gli amministratori e mantieni attivi gli eventi di sicurezza (blocchi dell'accesso, modifiche amministrative)
  ([Notifiche](./notifications)).
- Esamina regolarmente il [registro di audit](./security-and-audit) e imposta *Conservazione audit* secondo il tuo criterio
  ([Impostazioni](./settings#privacy-and-retention)).
- Mantieni disattivato *Registra il testo delle query di ricerca* se non ti serve: le query possono contenere termini sensibili.
- Mantieni aggiornato ContextIndex: lascia attivo il controllo degli aggiornamenti (impostazione predefinita) o segui le nuove versioni ([Aggiornamenti](./updates)).

## Pagine correlate {#related-pages}

- [Modalità locale e centralizzata](./deployment-modes).
- [Riferimento della configurazione](./configuration-reference).
- [La directory dei dati](./data-directory).
- [Sicurezza e audit](./security-and-audit).

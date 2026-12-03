---
title: "Utenti: setup-admin, setup-token, reset-password, reset-sign-in-methods, unlock"
description: "Crea il primo amministratore senza browser, emetti un nuovo token di configurazione, reimposta una password dimenticata o i metodi di accesso persi e rimuovi un blocco dell'accesso dalla riga di comando."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Questi comandi gestiscono gli account locali accedendo direttamente alla directory dei dati: servono per le installazioni senza interfaccia grafica, le configurazioni tramite script e
i casi in cui un amministratore non riesce più ad accedere. Sono pensati per gli **account locali** (nome utente e password); gli utenti che accedono tramite
SSO aziendale sono gestiti dal provider di identità.

```text
contextindex setup-admin [user] [--display-name <name>] [--email <address>]
contextindex setup-token [--new]
contextindex reset-password <user>
contextindex reset-sign-in-methods <user>
contextindex unlock <user>
```

`reset-password`, `unlock` e `reset-sign-in-methods` esistono anche come comandi `users …` ([riferimento dei comandi](./reference.mdx#users)), che
funzionano anche con un server in esecuzione.

Come tutti i comandi, accettano `--data <folder>` per specificare la directory dei dati ([Riferimento CLI](./index.md)). Eseguili con l'account che
esegue l'host web, usando la sua directory dei dati: altrimenti modificheranno un'altra installazione, magari vuota.

## Password {#passwords}

`setup-admin` e `reset-password` leggono la password dalla variabile d'ambiente **`CONTEXTINDEX_ADMIN_PASSWORD`** se è
impostata; altrimenti la richiedono nel terminale senza visualizzarla (Backspace funziona, Invio termina l'immissione).

- Richieste: <span class="ci-msg">Administrator password (min. 12 characters):</span> e <span class="ci-msg">New password (min. 12
  characters):</span>. La password viene richiesta **una sola volta**; non è prevista una conferma, quindi digitala con attenzione.
- Quando l'input è reindirizzato (uno script, una pipe, `docker compose exec -T`), la password non viene richiesta e il comando si interrompe con
  <span class="ci-msg">error: Set CONTEXTINDEX_ADMIN_PASSWORD when input is redirected.</span>
- Le regole per la password sono le stesse dell'app web: almeno **12 caratteri**, di cui almeno **4 diversi**; non sono
  richieste categorie specifiche di caratteri. Va bene anche una passphrase lunga.

:::warning[Non lasciare la password nella cronologia e nei log]

Una variabile d'ambiente impostata sulla riga di comando finisce nella cronologia della shell. Nelle sessioni interattive, preferisci l'immissione alla richiesta del terminale; negli script,
leggi il valore da un archivio di segreti e rimuovi la variabile dopo l'uso.

:::

## setup-admin {#setup-admin}

Crea il **primo amministratore** di un'installazione che non ha ancora utenti: lo stesso account creato nel passaggio dedicato all'account della
[configurazione iniziale](../getting-started/first-run-setup).

| Argomento / opzione | Valore predefinito | Effetto |
|---|---|---|
| `user` | `admin` | Il nome utente dell'amministratore. |
| `--display-name <name>` | il nome utente | Il nome mostrato nell'interfaccia. |
| `--email <address>` | nessuno | Indirizzo e-mail facoltativo. Se specificato, viene salvato come confermato. |

In caso di successo: <span class="ci-msg">Administrator '&lt;user&gt;' created.</span> (e la riga di log
<span class="ci-msg">First-run setup completed: administrator '&lt;user&gt;' created</span>), seguiti dai **10
codici di recupero** dell'amministratore, visualizzati solo in questa occasione:

```text
Administrator 'admin' created.

Recovery codes (shown only now - save them somewhere safe, e.g. a password manager or a printout):

   1. k7m2q-xr4td
   2. …
  10. …

If you forget your password, you can reset it only with one of these codes (each works once; sign-in page:
'Use a recovery code'), by another administrator, or on the server with 'contextindex reset-password'.
A reset link by e-mail exists only when e-mail (SMTP) is set up under Administration > Notifications.
```

In seguito, l'app web mostra la pagina di accesso al posto di quella di configurazione; il token di configurazione non serve più. Negli script, salva i codici
nel tuo archivio di segreti anziché in un log di compilazione.

:::info[Cos'altro avrebbe chiesto la configurazione nel browser]

`setup-admin` crea solo l'account. Le altre opzioni della configurazione iniziale mantengono i valori predefiniti: il database è quello che la CLI
[usa sempre](./index.md#the-database) (impostato dalla configurazione, altrimenti salvato in `database.json`, altrimenti SQLite nella directory dei dati), mentre le altre impostazioni si
modificano in seguito in *Amministrazione*. Per usare PostgreSQL fin dall'inizio, imposta `ContextIndex__Database__Provider` e
`ContextIndex__Database__ConnectionString` sia per la CLI sia per l'app web prima di eseguire `setup-admin`.

:::

| Messaggio | Codice di uscita | Causa e soluzione |
|---|---|---|
| <span class="ci-msg">error: An administrator already exists.</span> | `2` | L'installazione ha già degli utenti. Accedi oppure usa `reset-password`. |
| <span class="ci-msg">error: Validation failed: password: Passwords must be at least 12 characters.</span> | `2` | Password troppo corta. Le altre regole per la password vengono segnalate allo stesso modo, ad esempio <span class="ci-msg">Passwords must use at least 4 different characters.</span> |
| <span class="ci-msg">error: Set CONTEXTINDEX_ADMIN_PASSWORD when input is redirected.</span> | `2` | Nessun terminale disponibile per richiedere la password. |

Docker, senza terminale:

```bash
docker compose exec -T -e CONTEXTINDEX_ADMIN_PASSWORD='<password>' contextindex contextindex setup-admin admin
```

Con un terminale (richiede la password):

```bash
docker compose exec contextindex contextindex setup-admin admin --display-name "Ada Admin" --email ada@example.org
```

## setup-token {#setup-token}

Mostra o rinnova il **token di configurazione** monouso di una nuova installazione ([Configurazione al primo avvio](../getting-started/first-run-setup#the-setup-token)).
È utile quando il token nel log è scaduto o il log non è accessibile.

| Comando | Effetto |
|---|---|
| `contextindex setup-token` | Indica se un token è valido: <span class="ci-msg">A setup token is valid until ….</span>, <span class="ci-msg">The last setup token has expired.</span> oppure <span class="ci-msg">No setup token has been issued yet.</span>, e dove il server lo visualizza. Viene memorizzato solo l'hash, quindi il token stesso non può essere mostrato di nuovo. |
| `contextindex setup-token --new` | Emette un nuovo token e lo visualizza nello stesso riquadro usato dal server (con l'indirizzo di configurazione se `ContextIndex:PublicBaseUrl` è impostato). Il token precedente smette di funzionare. L'operazione viene registrata nel registro di audit come `setup.token-issued` (il valore non viene mai registrato). |

```bash
sudo -u contextindex contextindex setup-token --new --data /var/lib/contextindex   # Linux service
docker compose exec contextindex contextindex setup-token --new                    # Docker
```

| Messaggio | Codice di uscita | Causa |
|---|---|---|
| <span class="ci-msg">error: Setup is complete: an administrator exists, so no setup token is needed or accepted.</span> | `2` | La configurazione è completata; accedi direttamente. |

## reset-password {#reset-password}

Imposta una nuova password per un utente locale, **rimuove il blocco dell'accesso** e azzera il contatore dei tentativi di accesso non riusciti. Le sessioni esistenti dell'utente vengono
disconnesse (il contrassegno di sicurezza cambia) e la reimpostazione viene registrata nel registro di audit (`user.password-reset`, autore `cli`).

Output: <span class="ci-msg">Password reset; the account is unlocked and existing sessions are signed out.</span> Per un account locale,
anche <span class="ci-msg">At the next sign-in the user saves a new set of recovery codes (the old ones no longer work).</span> I secondi
fattori e le passkey vengono mantenuti; vedi [reset-sign-in-methods](#reset-sign-in-methods).

| Messaggio | Codice di uscita | Causa |
|---|---|---|
| <span class="ci-msg">error: Usage: contextindex reset-password &lt;user&gt;</span> | `2` | Nome utente mancante. |
| <span class="ci-msg">error: User not found.</span> | `2` | Nessun utente con questo nome utente (il nome utente, non il nome visualizzato o l'indirizzo e-mail). |
| <span class="ci-msg">error: Passwords must be at least 12 characters.</span> | `2` | La nuova password non rispetta una regola per la password (più regole vengono elencate su una sola riga). |

```bash
contextindex reset-password admin
```

PowerShell 7, con la password richiesta dalla shell e mascherata durante l'immissione (ad esempio in una sessione remota senza una console per la
CLI):

```powershell
$env:CONTEXTINDEX_ADMIN_PASSWORD = Read-Host -Prompt "New password" -MaskInput
contextindex reset-password admin
Remove-Item Env:CONTEXTINDEX_ADMIN_PASSWORD
```

## reset-sign-in-methods {#reset-sign-in-methods}

L'ultima risorsa quando un utente ha perso tutti i secondi fattori (telefono, chiave di sicurezza) **e** i codici di recupero, e nessun amministratore può reimpostarli
dall'interfaccia ([Reimposta i metodi di accesso](../administration/users-and-access#reset-sign-in-methods)). Rimuove tutte le passkey e tutti i secondi
fattori di un account locale, ne termina le sessioni e revoca i dispositivi ricordati; al prossimo accesso l'utente salva nuovi codici di recupero e configura nuovamente un
secondo fattore, se richiesto. La password non viene modificata. L'operazione viene registrata nel registro di audit come `user.sign-in-methods-reset`.

Output: <span class="ci-msg">The second factors and passkeys of '&lt;user&gt;' were removed; existing sessions are signed out.</span>
<span class="ci-msg">At the next sign-in the user saves a new set of recovery codes and sets up a second factor again if one is
required.</span>

| Messaggio | Codice di uscita | Causa |
|---|---|---|
| <span class="ci-msg">error: Usage: contextindex reset-sign-in-methods &lt;user&gt;</span> | `2` | Nome utente mancante. |
| <span class="ci-msg">error: User not found.</span> | `2` | Nome utente errato. |
| <span class="ci-msg">error: The account signs in with an identity provider; its sign-in methods are managed there.</span> | `2` | Un account con accesso Single Sign-On. |

## unlock {#unlock}

Rimuove un **blocco dell'accesso** senza modificare la password. Dopo 5 tentativi di accesso non riusciti, un account viene bloccato per 15 minuti; `unlock`
rimuove immediatamente il blocco e azzera il contatore. L'operazione viene registrata nel registro di audit come `user.unlocked`. Nell'interfaccia web, gli amministratori eseguono la
stessa operazione con il pulsante [Sblocca](../administration/users-and-access.mdx#unlock-an-account) di un account bloccato.

Output: <span class="ci-msg">User '&lt;user&gt;' unlocked.</span> Il comando riesce anche se l'account non era bloccato.

| Messaggio | Codice di uscita | Causa |
|---|---|---|
| <span class="ci-msg">error: Usage: contextindex unlock &lt;user&gt;</span> | `2` | Nome utente mancante. |
| <span class="ci-msg">error: User not found.</span> | `2` | Nome utente errato. |

`unlock` non abilita un account **disabilitato**; un amministratore lo abilita in *Amministrazione → Utenti e accessi*.

## Chi può eseguire questi comandi {#who-may-run-these-commands}

Chiunque possa eseguire la CLI con accesso alla directory dei dati e al database. È una scelta progettuale: questi comandi permettono di recuperare l'accesso
quando nessun amministratore riesce ad accedere. Proteggi quindi la directory dei dati (e le credenziali di PostgreSQL) di conseguenza; vedi
[Sicurezza e audit](../administration/security-and-audit.mdx).

## Pagine correlate {#related-pages}

- [Configurazione al primo avvio](../getting-started/first-run-setup).
- [Recupero della password](../administration/password-recovery.mdx): tutti i modi per recuperare l'accesso a un account.
- [Utenti e accessi](../administration/users-and-access.mdx).
- [Problemi di accesso](../troubleshooting/sign-in-problems.mdx).
- [Riferimento CLI](./index.md): directory dei dati, database e codici di uscita.

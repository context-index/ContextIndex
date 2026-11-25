---
title: "contextindex plugins"
description: "Elenca, installa, aggiorna e disinstalla pacchetti di plugin dalla riga di comando, con le stesse verifiche, gli stessi criteri per le firme e lo stesso registro di audit di Amministrazione → Plugin."
---

`contextindex plugins` esegue le operazioni sui pacchetti disponibili in *Amministrazione → Plugin* per gli operatori con accesso al server:
le stesse verifiche, gli stessi criteri per le firme e lo stesso registro di audit. È utile quando i pacchetti vengono distribuiti tramite script o quando
si preferisce evitare il caricamento tramite browser.

```text
contextindex plugins [list]
contextindex plugins install <package.cipkg> [--allow-unverified]
contextindex plugins uninstall <plugin-id>
```

Qualsiasi altro sottocomando, o un argomento mancante, visualizza <span class="ci-msg">error: Usage: contextindex plugins list | install
&lt;package.cipkg&gt; [--allow-unverified] | uninstall &lt;plugin-id&gt;</span> (codice di uscita `2`).

:::danger[I plugin vengono eseguiti con i permessi di ContextIndex]

Un plugin è codice .NET eseguito all'interno di ContextIndex, con gli stessi diritti di accesso alla directory dei dati, al database e alle sorgenti. Installa
solo pacchetti di autori di cui ti fidi. L'installazione non esegue mai un plugin: viene eseguito solo dopo che un amministratore lo ha **approvato** in
*Amministrazione → Plugin*.

:::

## plugins list {#plugins-list}

```text
Plugin loading: disabled (ContextIndex__Plugins__Enabled=true); directory: /srv/contextindex/plugins
Installation id: fc535d39-c8b6-4e56-88a7-157cc5ab74f3
acme.proto  1.2.0  not-approved  publisher: trusted Acme Corp  acme.proto/Acme.Proto.dll
```

- Riga 1: indica se il caricamento dei plugin è abilitato. Se non lo è, la riga mostra la variabile che lo abilita. Segue la cartella dei plugin.
- `Installation id`: l'id di questa installazione, a cui sono vincolati i plugin con licenza.
- Una riga per ogni pacchetto di plugin: id del plugin, versione, **stato**, verifica dell'autore e percorso nella cartella dei plugin.
- In assenza di pacchetti: <span class="ci-msg">No plugins installed.</span>

| Stato | Significato |
|---|---|
| `blocked-by-configuration` | Il caricamento dei plugin è disabilitato (`ContextIndex:Plugins:Enabled = false`). |
| `not-approved` | Installato, in attesa dell'approvazione di un amministratore. |
| `changed` | Un file è diverso da quello approvato: esaminalo e approvalo di nuovo. |
| `approved` | Approvato ma non ancora caricato. |
| `active` | Caricato e in esecuzione. |
| `failed` | Caricamento o registrazione non riusciti; l'app web mostra il motivo. |
| `requires-restart` | L'attivazione o la disattivazione ha effetto dopo un riavvio. |
| `update-available` | È installata una nuova versione; la versione attiva continua a essere eseguita finché la nuova non viene approvata. |

| Autore | Significato |
|---|---|
| `trusted <publisher>` | Firmato con una chiave di un autore attendibile. |
| `untrusted` | Firmato, ma con una chiave che questa installazione non considera attendibile. |
| `unsigned` | Nessuna firma. |
| `invalid` | La firma non corrisponde al pacchetto. |
| `no manifest` | Non è un pacchetto con un manifesto (ad esempio un assembly singolo). |

## plugins install {#plugins-install}

Installa un pacchetto `.cipkg` oppure **aggiorna** un plugin installato alla versione del pacchetto.

| Argomento / opzione | Effetto |
|---|---|
| `<package.cipkg>` | Percorso del file del pacchetto (i percorsi relativi vengono risolti rispetto alla cartella corrente). |
| `--allow-unverified` | Accetta un pacchetto non firmato o firmato con una chiave non attendibile per questa installazione, a meno che il server non richieda firme attendibili (`ContextIndex:Plugins:Signing:RequireTrustedSignature`). |

Il pacchetto viene verificato esattamente come quando viene caricato nell'app web: limite di dimensione, manifesto, corrispondenza dello SHA-256 di ogni file con il manifesto,
presenza di un unico assembly del plugin nella radice del pacchetto con un id costante corrispondente al manifesto, compatibilità con questa versione di ContextIndex e
firma dell'autore. I file vengono quindi spostati in `<plugins>/<plugin-id>/`. Se l'app web è in esecuzione, mostra subito il pacchetto, senza
riavvio.

Output in caso di esito positivo:

```text
installed: acme.proto 1.2.0
Publisher: trusted 'Acme Corp', key 1a2b …
SHA-256: 3f…
Acme Proto 1.2.0 was installed. Review and approve it to activate it.
Approve it under Administration → Plugins; it runs only after the approval.
```

La prima parola indica l'esito: `installed`, `updated` (con `(was <version>)`) oppure `unchanged`
(<span class="ci-msg">This exact package is already installed.</span>). Per l'aggiornamento di un plugin attivo, il messaggio è
<span class="ci-msg">Version &lt;new&gt; was installed. Version &lt;old&gt; stays active until you approve the update; approving switches
without a restart.</span> Seguono gli avvisi su stderr, ad esempio <span class="ci-msg">warning: Another copy of this plugin is in the
plugins directory (&lt;path&gt;); remove it so that only one version can be approved.</span>

### Errori di installazione {#install-errors}

Tutti con codice di uscita `2`; un pacchetto rifiutato viene registrato nel registro di audit.

| Messaggio | Causa e soluzione |
|---|---|
| <span class="ci-msg">error: '&lt;path&gt;' does not exist.</span> | Percorso del file errato. |
| <span class="ci-msg">error: Plugin loading is disabled (ContextIndex:Plugins:Enabled = false). Enable it in the deployment configuration first.</span> | Imposta `ContextIndex__Plugins__Enabled=true` per la CLI **e** per l'app web. |
| <span class="ci-msg">error: Validation failed: package: The package is not signed. Trust the publisher's key or allow unverified packages under Administration → Plugins first.</span> | Pacchetto non firmato. Considera attendibile l'autore, consenti i pacchetti non verificati oppure usa `--allow-unverified`. |
| <span class="ci-msg">… The package is signed by an untrusted publisher key &lt;fingerprint&gt;. …</span> | Come sopra, per una firma con una chiave sconosciuta. |
| <span class="ci-msg">… Only packages signed by a trusted publisher can be installed (ContextIndex:Plugins:Signing:RequireTrustedSignature). …</span> | Il server accetta solo firme attendibili; `--allow-unverified` non risolve il problema. |
| <span class="ci-msg">… The package signature is invalid - the package was modified after it was signed or the signature is damaged: …</span> | Il pacchetto è stato modificato o danneggiato. Procuratelo di nuovo dall'autore. |
| <span class="ci-msg">… The plugin is not compatible with this ContextIndex: …</span> | Il plugin richiede una versione diversa dell'API dei plugin o di ContextIndex. |
| <span class="ci-msg">… The package is empty.</span> / <span class="ci-msg">The package is larger than &lt;n&gt; MB (ContextIndex:Plugins:MaxPackageSizeMegabytes).</span> | File danneggiato o troppo grande. |
| <span class="ci-msg">… The manifest lists '&lt;file&gt;', which is not in the package.</span>, <span class="ci-msg">'&lt;file&gt;' does not match the SHA-256 in the manifest.</span>, <span class="ci-msg">'&lt;file&gt;' is in the package but not listed in the manifest's files.</span> | Il pacchetto non corrisponde al suo manifesto. |
| <span class="ci-msg">… The package contains no assembly with a public IContextIndexPlugin implementation.</span> e le altre verifiche sugli assembly | Non è un pacchetto di plugin valido; contatta l'autore. |
| <span class="ci-msg">… The folder for this plugin id already exists in the plugins directory and does not contain this plugin. Remove it first.</span> | Una cartella estranea con l'id del plugin impedisce l'installazione. |

## plugins uninstall {#plugins-uninstall}

Revoca le approvazioni del plugin, lo disattiva e sposta la sua cartella fuori dalla cartella dei plugin. La licenza e i dati protetti vengono
conservati, quindi la reinstallazione ripristina un plugin con licenza.

| Output | Significato |
|---|---|
| <span class="ci-msg">The plugin was removed and deactivated without a restart. Its license and protected data are kept.</span> | Operazione completata. |
| <span class="ci-msg">The plugin was removed. It contributes source connectors or embedding providers and stays active until ContextIndex is restarted.</span> | Riavvia l'app web per scaricarlo dalla memoria. |

| Errore (codice di uscita `2`) | Causa |
|---|---|
| <span class="ci-msg">error: No installed plugin has this id.</span> | Id errato; `plugins list` mostra gli id. |
| <span class="ci-msg">error: This plugin lies directly in the plugins directory (not in its own folder); remove its files manually.</span> | Un plugin copiato a mano nella radice della cartella. |
| <span class="ci-msg">error: The folder '&lt;folder&gt;' also contains other plugins (&lt;path&gt;); remove the files manually.</span> | Più plugin condividono una cartella. |

## Licenze e postazioni {#licenses-and-seats}

Le azioni di licenza di *Amministrazione → Plugin* ([Licenze](../administration/plugins.mdx#licenses)), con gli stessi controlli e lo stesso
registro di audit (l'attore è `cli:<utente del sistema operativo>`). Vengono eseguite localmente sulla directory dei dati oppure, con
`--server`, su un server in esecuzione ([Riferimento CLI](./reference.mdx#plugins)). Le postazioni si attivano online: la macchina che
esegue l'attivazione ha bisogno di una connessione Internet (in modalità remota, il server).

```text
contextindex plugins licenses
contextindex plugins license <plugin-id> [--json]
contextindex plugins license-set <plugin-id> <license.cilic>
contextindex plugins license-remove <plugin-id>
contextindex plugins license-settings [--warning-days n] [--email-rule any-administrator|specific-user] [--user <user-id>]
contextindex plugins seat-activate-online <plugin-id> --email <e-mail> [--seat n]
contextindex plugins seat-transfer <plugin-id> --email <e-mail>
contextindex plugins seat-deactivate <plugin-id> --out <file.ciseatrcpt> [--certificate <id>] [--reason <text>] [--online | --no-online] [--yes]
contextindex plugins seat-receipt <plugin-id> <receipt-id> --out <file.ciseatrcpt>
# Solo attivazione offline (ContextIndex:Plugins:Licensing:AllowOfflineActivation e una licenza emessa per l'uso offline):
contextindex plugins seat-claim <plugin-id> <seat>
contextindex plugins seat-request <plugin-id> --email <e-mail> --out <file.ciseatreq> [--seat n] [--replaces <receipt.ciseatrcpt>]
contextindex plugins seat-import <plugin-id> <seat.ciseat>
```

| Comando | Cosa fa |
|---|---|
| `licenses` | Una riga per licenza installata: plugin, stato (`valid`, `expiring-soon`, `grace`, `expired`, `seat-not-activated`, `email-mismatch`, `hardware-changed`, …), id della licenza, licenziatario, scadenza con i giorni rimanenti, postazioni e la postazione di questa installazione. |
| `license` | Una licenza: stato e motivo, durata, e-mail del cliente e se corrisponde a un account (`MISMATCH: …` con il motivo), plugin, discendenza, come si attivano le postazioni, postazioni, questa postazione, il vincolo hardware (`HARDWARE CHANGED` quando la postazione è vincolata ad altro hardware), certificati e ricevute. `--json` stampa lo stesso documento dell'API HTTP. |
| `license-set` | Installa, sostituisce o **rinnova** una licenza; un rinnovo si applica senza reinstallare il plugin. |
| `license-settings` | Mostra o modifica il preavviso di scadenza (giorni) e la regola di corrispondenza delle e-mail; mostra se su questo server è consentita l'attivazione offline (un'impostazione del server, che qui non si modifica). |
| `seat-activate-online` | Attiva una postazione tramite il servizio licenze indicato dalla licenza (una postazione riservata con `--seat`): la richiesta contiene solo gli hash dei componenti hardware di questa macchina; il certificato di postazione viene verificato e importato. Senza connessione: `error: No connection to the license service …` dopo i tentativi. |
| `seat-transfer` | Sposta online su questa macchina la postazione di questa installazione vincolata ad altro hardware (`hardware-changed`); l'editore limita i trasferimenti per periodo. |
| `seat-deactivate` | Rilascia la postazione di questa macchina (chiede prima conferma; `--yes` per gli script), scrive la ricevuta firmata e la comunica al servizio licenze se la licenza ne indica uno (`--no-online`: no). |
| `seat-receipt` | Riscrive una ricevuta creata in precedenza. |
| `seat-claim`, `seat-request`, `seat-import` | Solo attivazione offline, previo accordo con l'editore: attivano localmente una postazione riservata, scrivono una richiesta di attivazione firmata con la chiave dell'installazione (`--replaces` allega la ricevuta di una postazione rilasciata), importano il certificato di postazione. Altrimenti vengono rifiutati: `error: Offline activation is switched off on this server: …`. |

Gli errori (nessuna licenza, un'e-mail senza account, un certificato per un'altra installazione, un rifiuto del servizio licenze con il suo
codice) vengono stampati come `error: …` con un codice di uscita diverso da zero.

## Esempi {#examples}

```bash
export ContextIndex__Plugins__Enabled=true
contextindex plugins install ./acme-proto-1.2.0.cipkg
contextindex plugins list
contextindex plugins uninstall acme.proto
```

PowerShell:

```powershell
$env:ContextIndex__Plugins__Enabled = "true"
contextindex plugins install .\acme-proto-1.2.0.cipkg
```

## Pagine correlate {#related-pages}

- [Plugin](../administration/plugins.mdx): approvazione, autori attendibili e licenze nell'app web.
- [SDK dei plugin](../developer-guide/plugin-sdk.md): creazione e firma dei pacchetti (sviluppatori di plugin autorizzati).
- [Riferimento CLI](./index.md).

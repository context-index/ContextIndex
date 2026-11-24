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

Qualsiasi altro sottocomando, o un argomento mancante, visualizza <span class="ci-msg">errore: Uso: contextindex plugins list | install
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
- In assenza di pacchetti: <span class="ci-msg">Nessun plugin installato.</span>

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
(<span class="ci-msg">Questo esatto pacchetto è già installato.</span>). Per l'aggiornamento di un plugin attivo, il messaggio è
<span class="ci-msg">La versione &lt;new&gt; è stata installata. La versione &lt;old&gt; resta attiva finché non approvi l'aggiornamento; l'approvazione attiva la nuova versione
senza riavvio.</span> Seguono gli avvisi su stderr, ad esempio <span class="ci-msg">avviso: Nella cartella dei plugin è presente un'altra copia di questo
plugin (&lt;path&gt;); rimuovila in modo che sia possibile approvare una sola versione.</span>

### Errori di installazione {#install-errors}

Tutti con codice di uscita `2`; un pacchetto rifiutato viene registrato nel registro di audit.

| Messaggio | Causa e soluzione |
|---|---|
| <span class="ci-msg">errore: «&lt;path&gt;» non esiste.</span> | Percorso del file errato. |
| <span class="ci-msg">errore: Il caricamento dei plugin è disabilitato (ContextIndex:Plugins:Enabled = false). Abilitalo prima nella configurazione di distribuzione.</span> | Imposta `ContextIndex__Plugins__Enabled=true` per la CLI **e** per l'app web. |
| <span class="ci-msg">errore: Verifica non riuscita: pacchetto: Il pacchetto non è firmato. Considera attendibile la chiave dell'autore oppure consenti prima i pacchetti non verificati in Amministrazione → Plugin.</span> | Pacchetto non firmato. Considera attendibile l'autore, consenti i pacchetti non verificati oppure usa `--allow-unverified`. |
| <span class="ci-msg">… Il pacchetto è firmato con una chiave di un autore non attendibile &lt;fingerprint&gt;. …</span> | Come sopra, per una firma con una chiave sconosciuta. |
| <span class="ci-msg">… È possibile installare solo pacchetti firmati da un autore attendibile (ContextIndex:Plugins:Signing:RequireTrustedSignature). …</span> | Il server accetta solo firme attendibili; `--allow-unverified` non risolve il problema. |
| <span class="ci-msg">… La firma del pacchetto non è valida - il pacchetto è stato modificato dopo la firma oppure la firma è danneggiata: …</span> | Il pacchetto è stato modificato o danneggiato. Procuratelo di nuovo dall'autore. |
| <span class="ci-msg">… Il plugin non è compatibile con questa versione di ContextIndex: …</span> | Il plugin richiede una versione diversa dell'API dei plugin o di ContextIndex. |
| <span class="ci-msg">… Il pacchetto è vuoto.</span> / <span class="ci-msg">Il pacchetto supera &lt;n&gt; MB (ContextIndex:Plugins:MaxPackageSizeMegabytes).</span> | File danneggiato o troppo grande. |
| <span class="ci-msg">… Il manifesto elenca «&lt;file&gt;», che non è presente nel pacchetto.</span>, <span class="ci-msg">«&lt;file&gt;» non corrisponde allo SHA-256 nel manifesto.</span>, <span class="ci-msg">«&lt;file&gt;» è presente nel pacchetto ma non è elencato tra i file del manifesto.</span> | Il pacchetto non corrisponde al suo manifesto. |
| <span class="ci-msg">… Il pacchetto non contiene alcun assembly con un'implementazione pubblica di IContextIndexPlugin.</span> e le altre verifiche sugli assembly | Non è un pacchetto di plugin valido; contatta l'autore. |
| <span class="ci-msg">… La cartella per questo id del plugin esiste già nella cartella dei plugin e non contiene questo plugin. Rimuovila prima.</span> | Una cartella estranea con l'id del plugin impedisce l'installazione. |

## plugins uninstall {#plugins-uninstall}

Revoca le approvazioni del plugin, lo disattiva e sposta la sua cartella fuori dalla cartella dei plugin. La licenza e i dati protetti vengono
conservati, quindi la reinstallazione ripristina un plugin con licenza.

| Output | Significato |
|---|---|
| <span class="ci-msg">Il plugin è stato rimosso e disattivato senza riavvio. La licenza e i dati protetti vengono conservati.</span> | Operazione completata. |
| <span class="ci-msg">Il plugin è stato rimosso. Fornisce connettori per le sorgenti o provider di embedding e resta attivo fino al riavvio di ContextIndex.</span> | Riavvia l'app web per scaricarlo dalla memoria. |

| Errore (codice di uscita `2`) | Causa |
|---|---|
| <span class="ci-msg">errore: Nessun plugin installato ha questo id.</span> | Id errato; `plugins list` mostra gli id. |
| <span class="ci-msg">errore: Questo plugin si trova direttamente nella cartella dei plugin (non in una propria cartella); rimuovi i suoi file manualmente.</span> | Un plugin copiato a mano nella radice della cartella. |
| <span class="ci-msg">errore: La cartella «&lt;folder&gt;» contiene anche altri plugin (&lt;path&gt;); rimuovi i file manualmente.</span> | Più plugin condividono una cartella. |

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

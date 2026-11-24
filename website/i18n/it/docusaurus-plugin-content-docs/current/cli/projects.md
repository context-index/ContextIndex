---
title: "contextindex projects"
description: "Elenca, crea e rimuovi progetti dalla riga di comando: specifica delle cartelle, pianificazioni, messaggi di convalida ed esempi."
---

`contextindex projects` gestisce i progetti senza l'app web: per configurazioni tramite script, container e server senza browser. L'app
web mostra subito i progetti creati qui e offre tutte le impostazioni non disponibili nella CLI (descrizioni, link, estensioni,
esclusioni, archiviazione, permessi).

```text
contextindex projects list
contextindex projects add <id> [--name <name>] [--schedule Manual|Interval|Watch|Inherit] --folder <spec> [--folder <spec> ...]
contextindex projects remove <id>
```

`contextindex projects` senza sottocomando equivale a `projects list`. Qualsiasi altro sottocomando restituisce
<span class="ci-msg">errore: Sottocomando projects sconosciuto. Usa list, add o remove.</span> (codice di uscita `2`).

## projects list {#projects-list}

Stampa ogni progetto con le relative cartelle:

```text
shop  Shop system  (enabled, Inherit)
    - docs: /srv/sources/shop-system [Mixed, git Auto]
    - mirror:  [Mixed, git RemoteMirror main, remote https://git.example.org/platform.git]
```

Riga 1: ID, nome, `enabled` o `disabled` e pianificazione (`Inherit`, `Manual`, `Interval` o `Watch`). Per ogni cartella: nome, percorso,
tipo (`Documentation`, `Code`, `Mixed`), modalità Git (`Auto`, `WorkingTree`, `Ref`, `RemoteMirror`, `None`), ref se impostato
e, per un mirror remoto, il relativo URL remoto. Se non ci sono progetti: nessun output, codice di uscita `0`.

## projects add {#projects-add}

Crea un progetto nell'archivio predefinito dei progetti dell'installazione (*Amministrazione → Database*).

| Argomento / opzione | Valore predefinito | Effetto |
|---|---|---|
| `<id>` | obbligatorio | L'ID del progetto: da 1 a 63 lettere minuscole, cifre, `-` o `_`, con una lettera o una cifra come primo carattere. Le maiuscole vengono convertite in minuscole (`Shop` diventa `shop`). Non può essere modificato in seguito. |
| `--name <name>` | l'ID | Il nome visualizzato, da 1 a 120 caratteri. |
| `--schedule <mode>` | `Inherit` | `Inherit` (la pianificazione predefinita nelle impostazioni), `Manual`, `Interval` o `Watch`. Non distingue tra maiuscole e minuscole; un valore sconosciuto diventa `Inherit` senza alcun messaggio. Con `Interval`, viene usato l'intervallo predefinito nelle impostazioni; modificalo nell'app web. |
| `--folder <spec>` | nessuno | Una cartella sorgente; ripeti l'opzione per aggiungere altre cartelle (fino a 64). Puoi creare un progetto senza cartelle e completarlo nell'app web. |

### La specifica della cartella {#the-folder-specification}

```text
name=path[;kind=documentation|code|mixed][;ref=branch][;remote=url][;scope=local|approved][;git=mode]
```

| Parte | Valore predefinito | Significato |
|---|---|---|
| `name=path` | obbligatoria, per prima | Il nome della cartella (da 1 a 63 lettere minuscole, cifre, `-` o `_`, univoco nel progetto; le maiuscole vengono convertite in minuscole) e il suo percorso **assoluto** come visto da questa macchina (o dal container). Per un mirror remoto lascia vuoto il percorso: `mirror=`. |
| `kind=` | `documentation` | `documentation`, `code` o `mixed`. |
| `ref=` | – | Un branch, un tag o un commit: indicizza quel ref dagli oggetti Git (modalità Git `Ref`), mai dall'albero di lavoro. |
| `remote=` | – | L'URL di un repository remoto (`https://`, `ssh://` o `git@host:path`, senza credenziali): ContextIndex mantiene un mirror privato nella directory dei dati e indicizza il ref (modalità Git `RemoteMirror`). Richiede un `ref=` (prima o dopo). |
| `scope=` | `local` | `local` o `approved`. Le sorgenti approvate sono quelle che gli agenti ottengono con `approvedOnly=true`. |
| `git=` | derivata, vedi sotto | La modalità Git impostata esplicitamente: `Auto`, `WorkingTree`, `Ref`, `RemoteMirror` o `None` (semplice file system anche all'interno di un repository). |

Le parti sono separate da `;`, gli spazi circostanti vengono rimossi e i valori non distinguono tra maiuscole e minuscole (tranne nomi, percorsi, ref e
URL). `name=path` va per primo; **le altre parti possono comparire in qualsiasi ordine**, ciascuna al massimo una volta. La modalità Git dipende dalle parti, non
dal loro ordine:

1. `git=` se specificato;
2. altrimenti `RemoteMirror` se è presente un `remote=`;
3. altrimenti `Ref` se è presente un `ref=`;
4. altrimenti `Auto`.

Quindi `ref=main;remote=<url>` e `remote=<url>;ref=main` definiscono lo stesso mirror remoto. (Le versioni precedenti applicavano le parti da sinistra a
destra e l'ultimo tra `ref=` e `remote=` determinava la modalità.) I pattern di inclusione ed esclusione, la dimensione massima dei file e la gestione di `.gitignore`
mantengono i valori predefiniti; modificali nell'app web.

In caso di successo: <span class="ci-msg">Progetto «&lt;id&gt;» creato con &lt;n&gt; cartelle.</span> Il progetto non è ancora indicizzato: esegui
[`contextindex index <id>`](./index-command.md), oppure lascia che la sua pianificazione avvii l'indicizzazione nell'app web.

### Messaggi di convalida {#validation-messages}

Gli errori di convalida iniziano con <span class="ci-msg">errore: Convalida non riuscita:</span> seguito da coppie `field: message`, separate da
`;`. Codice di uscita `2`.

| Messaggio | Causa |
|---|---|
| <span class="ci-msg">Id: Usa da 1 a 63 lettere minuscole, cifre, '-' o '_' (con una lettera o una cifra come primo carattere).</span> | L'ID contiene spazi o altri caratteri, inizia con `-` o `_` oppure è troppo lungo. |
| <span class="ci-msg">Id: Esiste già un progetto con ID «&lt;id&gt;».</span> | L'ID è già in uso. |
| <span class="ci-msg">Name: È richiesto un nome di 1-120 caratteri.</span> | `--name` è vuoto o troppo lungo. |
| <span class="ci-msg">Folders: Un progetto può avere al massimo 64 cartelle sorgenti.</span> | Troppe opzioni `--folder`. |
| <span class="ci-msg">Folders: Il nome della cartella «&lt;name&gt;» è usato due volte.</span> | Due cartelle hanno lo stesso nome. |
| <span class="ci-msg">Folders: La cartella «&lt;path&gt;» è configurata più di una volta con la stessa modalità.</span> | Lo stesso percorso compare due volte con la stessa modalità Git e lo stesso ref. |
| <span class="ci-msg">Folders[&lt;name&gt;].Name: Usa da 1 a 63 lettere minuscole, cifre, '-' o '_'.</span> | Nome della cartella non valido. |
| <span class="ci-msg">Folders[&lt;name&gt;].Path: Il percorso deve essere assoluto (come visto dal server).</span> | Un percorso relativo come `./docs`. |
| <span class="ci-msg">Folders[&lt;name&gt;].Path: La cartella non esiste o non è accessibile al server.</span> | Percorso errato o permessi mancanti per l'utente che esegue la CLI. |
| <span class="ci-msg">Folders[&lt;name&gt;].GitRef: È richiesto un branch, un tag o un commit per indicizzare un ref Git.</span> | `git=Ref` senza `ref=`. |
| <span class="ci-msg">Folders[&lt;name&gt;].GitRef: È richiesto un branch, un tag o un commit per i mirror remoti.</span> | `remote=` senza `ref=`. |
| <span class="ci-msg">Folders[&lt;name&gt;].GitRef: Il ref Git contiene caratteri non supportati.</span> | Un ref che inizia con `-`, contiene `..` o presenta un'altra forma non sicura. |
| <span class="ci-msg">Folders[&lt;name&gt;].RemoteUrl: È richiesto l'URL di un repository remoto (https://host/path, ssh://host/path o git@host:path) senza credenziali incorporate.</span> | Un URL non supportato o contenente una password. |

Altri errori:

| Messaggio | Causa |
|---|---|
| <span class="ci-msg">errore: Uso: contextindex projects add &lt;id&gt; [--name N] [--schedule Manual\|Interval\|Watch\|Inherit] --folder name=path[;kind=documentation\|code\|mixed][;ref=branch][;remote=url][;scope=local\|approved][;git=mode] ...</span> | ID mancante. |
| <span class="ci-msg">errore: La cartella «&lt;spec&gt;» deve iniziare con name=path (name=path[;kind=documentation\|code\|mixed][;ref=branch][;remote=url][;scope=local\|approved][;git=mode]).</span> | La prima parte di un valore `--folder` non contiene `=` o non ha un nome. |
| <span class="ci-msg">errore: Cartella «&lt;spec&gt;»: «&lt;part&gt;» deve avere la forma key=value (…).</span> | Una parte successiva è priva di `=` o di un valore (le versioni precedenti si arrestavano qui). |
| <span class="ci-msg">errore: Cartella «&lt;spec&gt;»: «&lt;key&gt;=» è specificato due volte.</span> | Una parte compare due volte. |
| <span class="ci-msg">errore: Cartella «&lt;spec&gt;»: parte sconosciuta «&lt;key&gt;=». Usa kind=, ref=, remote=, scope= o git= (…).</span> | Una parte contiene un errore di scrittura. |
| <span class="ci-msg">errore: Cartella «&lt;spec&gt;»: «&lt;value&gt;» non è un valore valido per kind=. Usa uno tra: documentation, code, mixed.</span> | Un valore `kind=` sconosciuto; lo stesso vale per `scope=` (`local, approved`) e `git=` (`Auto, WorkingTree, Ref, RemoteMirror, None`). |
| Un messaggio sui criteri delle sorgenti, ad esempio <span class="ci-msg">I percorsi di rete (UNC) sono accettati solo all'interno di una radice UNC esplicitamente consentita. …</span> | Il percorso è esterno alle radici consentite per le sorgenti (`ContextIndex__AllowedSourceRoots__*`), è un percorso di dispositivo, un link interrotto o la directory stessa dei dati, oppure l'host remoto non è consentito (`ContextIndex__Git__AllowedRemoteHosts__*`). Il messaggio indica la voce di configurazione che lo consentirebbe. Vedi [Rafforzamento della sicurezza](../administration/security-hardening.md). |

## projects remove {#projects-remove}

```text
contextindex projects remove <id>
```

Elimina il progetto e i dati del suo indice e lo rimuove dai permessi, dagli ambiti delle chiavi API, dai link tra progetti, dalle esecuzioni e dalla diagnostica. Il
database del progetto viene **dismesso**, non eliminato: il file o il database PostgreSQL viene conservato finché un amministratore non lo rimuove in
*Amministrazione → Connessioni ai database*. **I file sorgenti e i repository non vengono mai modificati.** Output:
<span class="ci-msg">Rimosso (dati dell'indice eliminati; file sorgenti inalterati).</span> Non viene richiesta alcuna conferma; l'eliminazione viene
annotata nel registro di audit.

| Messaggio | Causa |
|---|---|
| <span class="ci-msg">errore: Uso: contextindex projects remove &lt;id&gt;</span> | ID mancante. |
| <span class="ci-msg">errore: Progetto «&lt;id&gt;» non trovato.</span> | ID errato. |

## Esempi {#examples}

bash:

```bash
contextindex projects add shop --name "Shop system" \
  --folder "docs=/srv/sources/shop/docs;kind=documentation" \
  --folder "api=/srv/sources/shop/src;kind=code;ref=main;scope=approved"
contextindex projects add platform --schedule Interval \
  --folder "mirror=;kind=mixed;ref=main;remote=https://git.example.org/platform.git"
contextindex projects list
contextindex projects remove shop
```

PowerShell (accento grave per andare a capo):

```powershell
contextindex projects add shop --name "Shop system" `
  --folder "docs=D:\Sources\shop\docs;kind=documentation" `
  --folder "api=D:\Sources\shop\src;kind=code;ref=main;scope=approved"
```

Docker (percorsi come montati nel container):

```bash
docker compose exec contextindex contextindex projects add shop --folder "docs=/sources/shop;kind=mixed"
```

## Pagine correlate {#related-pages}

- [Progetti](../user-guide/projects.mdx) nella guida utente: tutte le impostazioni del progetto.
- [contextindex index](./index-command.md).
- [Riferimento CLI](./index.md): configurazione e codici di uscita.

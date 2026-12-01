---
title: "contextindex projects"
description: "Crea, mostra, aggiorna e rimuovi progetti dalla riga di comando: la specifica delle cartelle e il rilevamento del tipo, cartelle, link, pianificazioni, messaggi di convalida ed esempi."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

`contextindex projects` gestisce i progetti senza l'app web: per configurazioni tramite script, container e server senza browser. Dispone
di tutte le impostazioni delle pagine dei progetti: nome, descrizione, pianificazione, stato di abilitazione, cartelle con le relative regole dei file, link, il modello di
embedding e il database del progetto. In locale opera sulla directory dei dati (un'app web in esecuzione viene informata subito della modifica); con
`--server` usa l'API HTTP ([Modalità remota](./remote-mode.md)).

```text
contextindex projects list | show <id> | stats <id>
contextindex projects add <id> [--name <name>] [--description <text>] [--schedule Manual|Interval|Watch|Inherit] [--interval-minutes <n>]
                         [--folder <spec> ...] [--storage sqlite|postgresql|shared] [--embedding-model <id>] [--index]
contextindex projects update <id> [--name …] [--description …] [--schedule …] [--interval-minutes …] [--enabled true|false]
                         [--embedding-profile <id>|default] [--embedding-model <id>]
contextindex projects enable <id> | disable <id> | remove <id>
contextindex projects folders list|add|update|remove …    contextindex projects links list|add|remove …
contextindex projects git <id> | structure <id>            contextindex projects embedding … | storage …   (remote)
```

`contextindex projects` senza sottocomando equivale a `projects list`. Ogni sottocomando con le sue opzioni:
[riferimento dei comandi](./reference.mdx#projects).

## projects list {#projects-list}

Stampa ogni progetto con le relative cartelle:

```text
shop  Shop system  (enabled, Inherit)
    - docs: /srv/sources/shop-system [Mixed, git Auto]
    - mirror:  [Mixed, git RemoteMirror main, remote https://git.example.org/platform.git]
```

Riga 1: ID, nome, `enabled` o `disabled` e pianificazione (`Inherit`, `Manual`, `Interval` o `Watch`). Per ogni cartella: nome, percorso,
tipo (`Documentation`, `Code`, `Mixed`), modalità Git (`Auto`, `WorkingTree`, `Ref`, `RemoteMirror`, `None`), il ref, se impostato,
e per un mirror remoto, il relativo URL remoto. Se non ci sono progetti: nessun output, codice di uscita `0`.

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
| `kind=` | dai file, vedi sotto | `documentation`, `code` o `mixed`. |
| `ref=` | – | Un branch, un tag o un commit: indicizza quel ref dagli oggetti Git (modalità Git `Ref`), mai dalla directory di lavoro. |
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

In caso di successo: <span class="ci-msg">Project '&lt;id&gt;' created with &lt;n&gt; folder(s).</span> Il progetto non è ancora indicizzato: esegui
[`contextindex index <id>`](./index-command.md), oppure lascia che la sua pianificazione avvii l'indicizzazione nell'app web.

### Il tipo di cartella {#the-folder-kind}

Il tipo decide quali file vengono indicizzati: una cartella di documentazione indicizza le estensioni di documentazione (e `.sql`), una cartella di codice le
estensioni di codice (e i file README), una cartella mista entrambe. Senza `kind=`, la CLI esamina la cartella (fino a 5.000 file, saltando le
cartelle nascoste, `node_modules`, `bin`, `obj`, `build` e simili) e sceglie:

| Contenuto trovato | Tipo |
|---|---|
| Soprattutto file di codice (file di documentazione sotto il 20 %) | `code` |
| Soprattutto file di documentazione (file di codice sotto il 20 %) | `documentation` |
| Una quota reale di entrambi, o di nessuno dei due | `mixed` |
| Un mirror remoto (`remote=`) | `mixed` |

Indica la scelta sullo standard error, ad esempio <span class="ci-msg">note: Folder 'src': kind=code (412 code files, 9
documentation files; add ;kind=... to choose).</span> Una cartella che non può essere letta su questa macchina (ad esempio un percorso del server in modalità
remota) richiede `kind=`: <span class="ci-msg">error: Folder 'docs': '/srv/docs' cannot be read here to choose its kind; add ;kind=code,
;kind=documentation or ;kind=mixed.</span>

### Messaggi di convalida {#validation-messages}

Gli errori di convalida iniziano con <span class="ci-msg">error: Validation failed:</span> seguito da coppie `field: message`, separate da
`;`. Codice di uscita `2`.

| Messaggio | Causa |
|---|---|
| <span class="ci-msg">Id: Use 1-63 lowercase letters, digits, '-' or '_' (starting with a letter or digit).</span> | L'ID contiene spazi o altri caratteri, inizia con `-` o `_` oppure è troppo lungo. |
| <span class="ci-msg">Id: A project with id '&lt;id&gt;' already exists.</span> | L'ID è già in uso. |
| <span class="ci-msg">Name: A name of 1-120 characters is required.</span> | `--name` è vuoto o troppo lungo. |
| <span class="ci-msg">Folders: A project can have at most 64 source folders.</span> | Troppe opzioni `--folder`. |
| <span class="ci-msg">Folders: Folder name '&lt;name&gt;' is used twice.</span> | Due cartelle hanno lo stesso nome. |
| <span class="ci-msg">Folders: The folder '&lt;path&gt;' is configured more than once with the same mode.</span> | Lo stesso percorso compare due volte con la stessa modalità Git e lo stesso ref. |
| <span class="ci-msg">Folders[&lt;name&gt;].Name: Use 1-63 lowercase letters, digits, '-' or '_'.</span> | Nome della cartella non valido. |
| <span class="ci-msg">Folders[&lt;name&gt;].Path: The path must be absolute (as seen by the server).</span> | Un percorso relativo come `./docs`. |
| <span class="ci-msg">Folders[&lt;name&gt;].Path: The folder does not exist or is not accessible to the server.</span> | Percorso errato o permessi mancanti per l'utente che esegue la CLI. |
| <span class="ci-msg">Folders[&lt;name&gt;].GitRef: A branch, tag or commit is required when indexing a Git ref.</span> | `git=Ref` senza `ref=`. |
| <span class="ci-msg">Folders[&lt;name&gt;].GitRef: A branch, tag or commit is required for remote mirrors.</span> | `remote=` senza `ref=`. |
| <span class="ci-msg">Folders[&lt;name&gt;].GitRef: The Git ref contains unsupported characters.</span> | Un ref che inizia con `-`, contiene `..` o presenta un'altra forma non sicura. |
| <span class="ci-msg">Folders[&lt;name&gt;].RemoteUrl: A remote repository URL (https://host/path, ssh://host/path or git@host:path) without embedded credentials is required.</span> | Un URL non supportato o contenente una password. |

Altri errori:

| Messaggio | Causa |
|---|---|
| <span class="ci-msg">error: Missing project id. Usage: contextindex projects add &lt;id&gt; [--name &lt;text&gt;] …</span> | ID mancante. |
| <span class="ci-msg">error: Folder '&lt;spec&gt;' must start with name=path (name=path[;kind=documentation\|code\|mixed][;ref=branch][;remote=url][;scope=local\|approved][;git=mode]).</span> | La prima parte di un valore `--folder` non contiene `=` o non ha un nome. |
| <span class="ci-msg">error: Folder '&lt;spec&gt;': '&lt;part&gt;' must look like key=value (…).</span> | Una parte successiva è priva di `=` o di un valore (le versioni precedenti si arrestavano in modo anomalo in questo caso). |
| <span class="ci-msg">error: Folder '&lt;spec&gt;': '&lt;key&gt;=' is given twice.</span> | Una parte compare due volte. |
| <span class="ci-msg">error: Folder '&lt;spec&gt;': unknown part '&lt;key&gt;='. Use kind=, ref=, remote=, scope= or git= (…).</span> | Il nome di una parte è scritto in modo errato. |
| <span class="ci-msg">error: Folder '&lt;spec&gt;': '&lt;value&gt;' is not a valid kind= value. Use one of: documentation, code, mixed.</span> | Un valore `kind=` sconosciuto; lo stesso vale per `scope=` (`local, approved`) e `git=` (`Auto, WorkingTree, Ref, RemoteMirror, None`). |
| Un messaggio sui criteri delle sorgenti, ad esempio <span class="ci-msg">Network (UNC) paths are only accepted under an explicitly allowed UNC root. …</span> | Il percorso è esterno alle radici consentite per le sorgenti (`ContextIndex__AllowedSourceRoots__*`), è un percorso di dispositivo, un link interrotto o la directory stessa dei dati, oppure l'host remoto non è consentito (`ContextIndex__Git__AllowedRemoteHosts__*`). Il messaggio indica la voce di configurazione che lo consentirebbe. Vedi [Rafforzamento della sicurezza](../administration/security-hardening.md). |

## projects remove {#projects-remove}

```text
contextindex projects remove <id>
```

Elimina il progetto e i dati del suo indice e lo rimuove dai permessi, dagli ambiti delle chiavi API, dai link tra progetti, dalle esecuzioni e dalla diagnostica. Il
database del progetto viene **dismesso**, non eliminato: il file o il database PostgreSQL viene conservato finché un amministratore non lo rimuove in
*Amministrazione → Connessioni ai database*. **I file sorgente e i repository non vengono mai modificati.** Output:
<span class="ci-msg">Removed (index data deleted; source files untouched).</span> Come l'interfaccia web, chiede prima conferma
(<span class="ci-msg">Delete project '&lt;id&gt;' and its index data (the source files stay)? [y/N]</span>); gli script senza terminale
aggiungono `--yes`. L'eliminazione viene registrata nel registro di audit.

| Messaggio | Causa |
|---|---|
| <span class="ci-msg">error: Missing project id. Usage: contextindex projects remove &lt;id&gt;</span> | ID mancante. |
| <span class="ci-msg">error: Delete project '&lt;id&gt;' and its index data (the source files stay)? Repeat with --yes to confirm (no terminal to ask on).</span> | Nessun terminale e nessun `--yes`. |
| <span class="ci-msg">error: Project '&lt;id&gt;' was not found.</span> | ID errato. |

## Esempi {#examples}

bash:

```bash
contextindex projects add shop --name "Shop system" \
  --folder "docs=/srv/sources/shop/docs;kind=documentation" \
  --folder "api=/srv/sources/shop/src;kind=code;ref=main;scope=approved"
contextindex projects add platform --schedule Interval \
  --folder "mirror=;kind=mixed;ref=main;remote=https://git.example.org/platform.git"
contextindex projects list
contextindex projects update shop --description "Shop system: docs and API" --schedule Watch
contextindex projects folders update shop api --exclude "**/generated/**"
contextindex projects remove shop --yes
```

PowerShell (accento grave per andare a capo):

```powershell
contextindex projects add shop --name "Shop system" `
  --folder "docs=C:\Sources\shop\docs;kind=documentation" `
  --folder "api=C:\Sources\shop\src;kind=code;ref=main;scope=approved"
```

Docker (percorsi come montati nel container):

```bash
docker compose exec contextindex contextindex projects add shop --folder "docs=/sources/shop;kind=mixed"
```

## Pagine correlate {#related-pages}

- [Progetti](../user-guide/projects.mdx) nella guida utente: tutte le impostazioni del progetto.
- [contextindex index](./index-command.md).
- [Riferimento CLI](./index.md): configurazione e codici di uscita.

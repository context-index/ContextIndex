---
title: "Analizzatori e linguaggi"
description: "Quale analizzatore gestisce ciascun file, il livello di analisi di ogni linguaggio, chiavi delle entità e importazioni, manifest di build e sottoprogetti, chunk, file con segreti e nuova analisi."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Ogni file indicizzato viene trasformato in un documento con chunk (unità di recupero con intervalli di righe esatti), sezioni e, a seconda del
linguaggio, entità (classi, funzioni, tabelle, ...) e relazioni (importazioni, ereditarietà, chiamate, ...). L'analizzatore che gestisce un
file dipende dal nome e dall'estensione; il tipo di documento (filtro `kind` della ricerca, di MCP e dell'API) corrisponde all'identificatore del linguaggio riportato di seguito.

## Livello di analisi {#depth}

| Livello di analisi | Significato |
|---|---|
| **Semantica** | Analisi a livello di compilatore: tipi, membri, chiamate ed endpoint risolti, mapping di EF Core (C# con Roslyn), DDL, trigger e procedure (SQL), parser Dart/Flutter. I fatti sono *verificati*. |
| **Sintattica (Tree-sitter)** | L'analizzatore Tree-sitter (`tree-sitter`: TypeScript/TSX, JavaScript, script Vue e Svelte, Python, Java, Go, Rust, PHP, Ruby, C, C++, Scala, shell, Haskell, Julia): un albero sintattico fornisce gli intervalli esatti delle dichiarazioni (decoratori, annotazioni, intestazioni su più righe e parametri di tipo, tipi annidati), esclude le dichiarazioni da commenti, stringhe o ambiti locali e crea relazioni `calls`/`uses` tra dichiarazioni, sia all'interno di un file sia, tramite l'analizzatore del grafo delle chiamate (`tree-sitter-calls`), tra i file di una cartella sorgente. Usa le stesse chiavi, sezioni e chunk dell'analizzatore strutturale, a cui ricorre come ripiego per ciascun file ([Tree-sitter](#tree-sitter)). Per i fatti valgono gli stessi criteri dell'analizzatore strutturale. |
| **Strutturale** | L'analizzatore di codice generico (`code`): un analizzatore lessicale maschera commenti e stringhe, i pattern di dichiarazione specifici di ciascun linguaggio individuano tipi, funzioni, metodi e costruttori con i relativi intervalli di righe (parentesi graffe, indentazione o parole chiave `end`), le importazioni diventano archi del grafo e i chunk seguono le dichiarazioni. Non risolve tipi o chiamate; gli overload condividono una sola chiave. I fatti sono *verificati* nelle cartelle di codice (vengono letti dal sorgente), *documentati* nelle cartelle di documentazione. |
| **Configurazione** | L'analizzatore di configurazione (`config`): chunk basati sui percorsi delle chiavi (`services > web > environment`) e sezioni per le chiavi di primo e secondo livello; nessuna entità. |
| **Testo** | Solo chunk di paragrafi e titoli. |

## Linguaggi {#languages}

| Linguaggio (tipo) | File | Livello di analisi | Simboli | Importazioni → grafo |
|---|---|---|---|---|
| C# (`csharp`) | `.cs` | Semantica (Roslyn) | tipi, membri, chiamate, endpoint, EF Core | — (riferimenti semantici) |
| SQL (`sql`) | `.sql` | Semantica | tabelle, colonne, chiavi, indici, viste, trigger, procedure, funzioni | letture/scritture |
| Dart / Flutter (`dart`) | `.dart` | Semantica (parser Dart) | librerie, classi, widget, mixin, membri, client REST | `import`/`export`/`part` |
| TypeScript (`typescript`) | `.ts` `.tsx` `.mts` `.cts` | Sintattica (Tree-sitter) | classi, interfacce, enumerazioni, alias di tipo, namespace, funzioni, funzioni freccia, metodi, costruttori; chiamate | `import`, `export … from`, `require()`, `import()` |
| JavaScript (`javascript`) | `.js` `.jsx` `.mjs` `.cjs` | Sintattica (Tree-sitter) | come TypeScript, più le funzioni CommonJS (`exports.parse = function …`, `app.listen = function …`) | come TypeScript |
| Vue (`vue`), Svelte (`svelte`) | `.vue` `.svelte` | Sintattica (Tree-sitter) | i blocchi `<script>` analizzati come TypeScript (`lang="ts"`) o JavaScript con i numeri di riga del componente; blocchi template, script e style come sezioni, il template come testo; chiamate | come TypeScript |
| Python (`python`) | `.py` `.pyi` `.pyw` | Sintattica (Tree-sitter) | classi, funzioni, metodi, `__init__`; chiamate | `import`, `from … import` (importazioni relative risolte; libreria standard esterna) |
| Java (`java`) | `.java` | Sintattica (Tree-sitter) | classi, interfacce, enumerazioni, record, annotazioni, metodi, costruttori; chiamate | `import` (tipi; `java.*` esterno) |
| Kotlin (`kotlin`) | `.kt` `.kts` | Strutturale | classi, classi data/sealed/enum, interfacce, oggetti, membri dei companion object, funzioni, funzioni di estensione (anche con parametri di tipo e tipi riceventi annidati), alias di tipo | `import` |
| Scala (`scala`) | `.scala` `.sc` | Sintattica (Tree-sitter) | classi, case class, trait, oggetti (che condividono la chiave della classe companion), enumerazioni, `def`, alias di tipo; chiamate (anche a metodi senza parametri) | `import` (inclusi `{A, B => C}` e caratteri jolly) |
| Groovy / Gradle (`groovy`) | `.groovy` `.gradle`, `Jenkinsfile` | Strutturale | classi, trait, metodi; blocchi DSL di primo livello (`dependencies { }`) come sezioni | `import` |
| Go (`go`) | `.go` | Sintattica (Tree-sitter) | strutture, interfacce, definizioni di tipo (anche nei gruppi `type ( … )`), funzioni, metodi (per ricevente); chiamate | `import` (libreria standard esterna) |
| Rust (`rust`) | `.rs` | Sintattica (Tree-sitter) | strutture, enumerazioni, unioni, trait (supertrait), membri di `impl` (anche con intestazioni su più righe), funzioni, alias di tipo, `mod { }`, `macro_rules!`; chiamate | alberi `use` (`crate::`, `self::`, `super::`), `mod x;`; `std` e crate esterni |
| PHP (`php`) | `.php` | Sintattica (Tree-sitter) | classi, interfacce, trait, enumerazioni, funzioni, metodi (anche sulla stessa riga del tipo a cui appartengono); chiamate | `use` (tipi), `require`/`include` |
| Ruby (`ruby`) | `.rb` `.rake` `.gemspec`, `Gemfile`, `Rakefile`, … | Sintattica (Tree-sitter) | moduli, classi, metodi (inclusi `self.`, setter, metodi endless, `private def`); chiamate | `require`, `require_relative` |
| Swift (`swift`) | `.swift` | Strutturale | classi, strutture, enumerazioni, protocolli, actor, estensioni (i membri appartengono al tipo), funzioni, inizializzatori, alias di tipo | `import` (esterno) |
| C (`c`), C++ (`cpp`) | `.c` `.h`, `.cpp` `.cc` `.cxx` `.hpp` `.hh` `.hxx` | Sintattica (Tree-sitter; i file di intestazione C con dichiarazioni C++ usano la grammatica C++) | namespace, classi, strutture, unioni, enumerazioni, `typedef`, template, funzioni, membri, operatori di conversione, definizioni esterne alla classe (`Foo::bar`); chiamate | `#include "…"` (locale), `<…>` esterno |
| Script C# (`csharp-script`) | `.csx` | Strutturale | classi, record, metodi, funzioni di primo livello | `#load`, `#r "nuget: …"` |
| Shell (`shell`) | `.sh` `.bash` `.zsh` `.ksh`, script senza estensione con shebang | Sintattica (Tree-sitter; strutturale per gli script senza estensione) | funzioni; chiamate, anche a funzioni di script caricati tramite source | `source`, `.` |
| Haskell (`haskell`) | `.hs` | Sintattica (Tree-sitter) | tipi di dati, newtype, sinonimi di tipo, classi di tipi, metodi delle istanze (per tipo), funzioni con la relativa firma e tutte le equazioni; chiamate | `import` (liste, alias qualificati) |
| Julia (`julia`) | `.jl` | Sintattica (Tree-sitter) | moduli, strutture, tipi astratti, funzioni e macro (anche `f(x) = …`); chiamate | `using`, `import`, `include` |
| PowerShell (`powershell`) | `.ps1` `.psm1` `.psd1` | Strutturale | funzioni, classi, metodi, costruttori, enumerazioni | dot-sourcing, `Import-Module`, `using module` |
| Lua (`lua`) | `.lua` | Strutturale | funzioni, funzioni di tabella (`M.new`, `M:save`) | `require` |
| Perl (`perl`) | `.pl` `.pm` | Strutturale | package, subroutine | `use`, `require` |
| GraphQL (`graphql`) | `.graphql` `.gql` | Strutturale | tipi, interfacce, enumerazioni, input, unioni, scalari | — |
| Terraform / HCL (`terraform`) | `.tf` `.hcl` | Strutturale | blocchi `resource`, `data`, `module`, `variable`, `output`, … come sezioni | — |
| Dockerfile (`dockerfile`) | `Dockerfile`, `Dockerfile.*`, `Containerfile`, `*.dockerfile` | Strutturale | fasi di build (`FROM … AS …`) come sezioni | immagini di base (esterne) |
| Makefile (`makefile`) | `Makefile`, `GNUmakefile`, `*.mk` | Strutturale | target | `include` |
| CMake (`cmake`) | `CMakeLists.txt`, `*.cmake` | Strutturale | `function`, `macro` | `include()` |
| Batch Windows (`batch`) | `.bat` `.cmd` | Testo | etichette come sezioni | — |
| YAML (`yaml`), JSON (`json`), TOML (`toml`), INI/properties (`ini`) | `.yml` `.yaml`, `.json` `.jsonc`, `.toml`, `.ini` `.cfg` `.conf` `.properties` `.editorconfig` | Configurazione | — | — |
| Modelli .env (`dotenv`) | `.env.example`, `.env.sample`, `.env.template`, `.env.dist` | Configurazione | — | — |
| Manifest di build (`msbuild`, `solution`, `gomod`, `maven`) | `.csproj` `.fsproj` `.vbproj` `.props` `.targets`, `.sln` `.slnx`, `go.mod` `go.work`, `pom.xml` | Configurazione + manifest di build | sottoprogetti (vedi sotto) | dipendenze da progetti e pacchetti |
| Markdown (`markdown`), testo (`text`), HTML (`html`), SVG (`svg`), Mermaid (`mermaid`) | vedi [Architettura](./architecture.md#the-indexing-pipeline) | analizzatori di documentazione | sezioni, tabelle e relazioni documentate, diagrammi, link | link |

Ordine di rilevamento: nome di file noto (`Dockerfile`, `Makefile`, `CMakeLists.txt`, `Gemfile`, ...), poi l'estensione, infine —
per i file senza estensione in `scripts/`, `script/` e nelle cartelle degli hook Git — lo shebang (`#!/usr/bin/env python3`).

I plugin possono aggiungere analizzatori per altri linguaggi; Protocol Buffers (`.proto`) è il linguaggio del
plugin di esempio (`samples/ContextIndex.Samples.ProtoAnalyzer`, [Plugin](../administration/plugins.mdx)) e non viene analizzato da un analizzatore integrato. Un analizzatore di plugin con una priorità superiore a quella
dell'analizzatore generico integrato (50) fornisce il titolo, le sezioni e i chunk di un file; le entità e le relazioni di tutti gli analizzatori
applicabili vengono unite.

## Chiavi e grafo {#keys-and-the-graph}

- Un file basato su moduli (TypeScript, JavaScript, Python, Go, Rust, Ruby, Lua, shell, ...) ha un'entità `library:{module id}`; il suo identificatore di modulo
  è il percorso con i punti (`src/orders/service.ts` → `src.orders.service`). I file indice rappresentano la propria directory (`index.ts`,
  `__init__.py`, `mod.rs`, `init.lua` di Lua), i file Go condividono il modulo della propria directory (package), i percorsi Rust iniziano sotto `src/`,
  quelli Perl e Ruby sotto `lib/`.
- Le chiavi dei simboli usano l'identificatore di modulo del file (`type:src.orders.service.invoicecalculator`,
  `method:src.orders.service.invoicecalculator.totalof`), la dichiarazione di package o namespace per Java, Kotlin, Scala, Groovy,
  PHP e Perl (`type:com.acme.orders.orderservice`), oppure sono globali per C/C++, Ruby, Swift e GraphQL
  (`type:shop.model.order` dai namespace).
- Le relazioni `imports` vanno dalla libreria del file (o dal suo documento) al modulo importato. Le importazioni relative vengono risolte esattamente al
  file importato; i nomi assoluti dei moduli (`app.models`, `github.com/acme/shop/internal/db`) vengono risolti dal linker in base al suffisso
  del nome (`resolution: name`); le librerie standard e i pacchetti di terze parti puntano a chiavi `package:{ecosystem}/{name}` (`npm`,
  `node`, `python`, `go`, `rust`, `swift`, `c`, `jvm`, `docker`, `nuget`) e sono considerati *esterni*, non irrisolti.
- Le relazioni `inherits` / `implements` vanno da un tipo ai suoi tipi base per nome e vengono risolte dal linker.
- Le relazioni `calls` (verso funzioni, metodi e costruttori) e `uses` (tipi istanziati) dei linguaggi Tree-sitter vanno dalla
  dichiarazione chiamante (o dalla libreria del file per il codice a livello di file) alla chiave esatta della destinazione; sono gli stessi tipi di relazione scritti
  dall'analizzatore C#, quindi l'analisi dell'impatto e `trace_dependencies` le seguono. Vengono scritte solo quando la destinazione esiste, quindi non compaiono mai
  come irrisolte ([Tree-sitter](#tree-sitter)).

Il grafo dei file (`/graph/files`, `get_file_dependencies` di MCP) mostra queste importazioni come dipendenze a livello di file.

## Manifesti di compilazione e struttura del progetto {#build-manifests-and-project-structure}

L'analizzatore dei manifesti di compilazione (`manifests`, un analizzatore di corpus: vede contemporaneamente tutti i manifesti di una cartella sorgente) trasforma soluzioni,
file di progetto e manifesti dei pacchetti in **sottoprogetti** e relative dipendenze. È deterministico: non viene eseguito alcuno strumento di compilazione, gestore di pacchetti
o Gradle, non viene scaricato nulla, le condizioni non vengono valutate (prevale un valore incondizionato) e vengono sostituiti solo i riferimenti semplici `$(Property)` /
`${property}`. Dai file malformati viene estratto ciò che è ancora riconoscibile e viene generato un avviso.

| Ecosistema | File | Dati estratti |
|---|---|---|
| .NET | `.sln` (testo), `.slnx` (XML), `.csproj` `.fsproj` `.vbproj`, `Directory.Build.props`, `Directory.Packages.props` | soluzione → progetti con cartelle della soluzione; per ogni progetto: SDK (Web, Worker, Razor, Aspire, ...), tipo di output, framework di destinazione, nome dell'assembly, namespace radice, `IsPackable`, progetto di test (`IsTestProject`, pacchetti SDK/framework di test, nomi `*.Tests`), linguaggio; `ProjectReference` (esatto, per percorso); `PackageReference` con versioni ricavate dall'elemento, da `VersionOverride` o dal `Directory.Packages.props` più vicino (gestione centralizzata dei pacchetti); proprietà e riferimenti incondizionati ai pacchetti ereditati dai file `Directory.Build.props` nelle cartelle superiori al progetto |
| npm / pnpm / yarn | `package.json`, `pnpm-workspace.yaml` | nome, versione, `workspaces` (pattern glob, esclusioni con `!`) o elenco `packages` di pnpm; dipendenze tra pacchetti del workspace (protocollo `workspace:`, percorsi `file:`/`link:` o una dipendenza dal nome di un membro); altre dipendenze come pacchetti con versione e ambito (sviluppo, peer, opzionale); tipo ricavato da `bin` (console), framework web (Next.js, Express, Nest, ...), Electron (desktop) |
| Dart / Flutter | `pubspec.yaml`, `melos.yaml` | nome, versione, descrizione, membri `workspace:` di pub, pattern glob `packages` di Melos, dipendenze `path:`, dipendenze ospitate/git; app Flutter (SDK `flutter` e `publish_to: none`) |
| Go | `go.mod`, `go.work` | percorso del modulo, versione di Go, `require` (con `// indirect`), destinazioni locali di `replace`, directory `use` di `go.work` |
| Rust | `Cargo.toml` | pacchetto, edizione, pattern glob `members`/`exclude` del workspace, dipendenze `path` e `workspace = true` (anche dipendenze rinominate con `package =`), tabelle `[dependencies.x]`, dipendenze specifiche della destinazione, di sviluppo e di compilazione |
| Java / Kotlin | `pom.xml`; `settings.gradle(.kts)`, `build.gradle(.kts)` | Maven: coordinate, tipo di pacchetto, `<modules>`, dipendenze dirette con ambito, proprietà `${…}`; Gradle (espressioni regolari, nei limiti dei pattern riconosciuti): `rootProject.name`, `include` (e sostituzioni di `projectDir`), dipendenze `project(':x')` e `projects.x` con sicurezza dei tipi, dipendenze `group:artifact:version`, plugin (application, Android, Spring Boot) |
| Python | `pyproject.toml` | PEP 621 `[project]` (nome, versione, dipendenze, dipendenze opzionali, script), `[dependency-groups]`, Poetry (dipendenze e gruppi di `[tool.poetry]`, dipendenze `path`), workspace uv (`[tool.uv.workspace]`, `[tool.uv.sources]`); nomi confrontati previa normalizzazione secondo PEP 503 |

**Modello del grafo.** Ogni sottoprogetto, soluzione e workspace è un'entità del tipo esistente `module` (nessun nuovo tipo). Chiavi:
`module:{name}` per progetti e pacchetti (il nome del file di progetto senza estensione, il nome npm/pub/crate/Python, il percorso del modulo Go,
l'artifactId Maven, l'ultimo segmento del percorso Gradle); le soluzioni e i workspace privi di un proprio nome di pacchetto hanno una chiave basata sul percorso,
`module:{source}/{manifest path}` (ad esempio `module:repo/advanced-calculator.sln`); a due unità con lo stesso nome in una cartella viene aggiunta la rispettiva
directory (`module:app@samples/app`). Proprietà: `ecosystem` (`dotnet`, `npm`, `dart`, `go`, `rust`, `maven`, `gradle`,
`python`), `moduleType` (`solution`, `workspace`, `project`), `projectType` (`web`, `worker`, `console`, `desktop`, `app`, `apphost`,
`test`, `library`, `solution`, `workspace`), `directory` e `source` (ogni file indicizzato sotto la directory appartiene al sottoprogetto;
prevale quello più annidato), `manifest`, `isTest`, `containerOnly` e, per ciascun ecosistema, `frameworks`, `sdk`, `outputType`, `assemblyName`,
`rootNamespace`, `isPackable`, `language`, `version`, `groupId`, `packaging`. Relazioni, tutte *verificate* nelle cartelle del codice:

| Relazione | Da → a | Proprietà |
|---|---|---|
| `contains` | soluzione/workspace → sottoprogetto | `folder` (cartella della soluzione) |
| `depends_on` | sottoprogetto → sottoprogetto | `via` (`ProjectReference`, `workspace`, `path`, `replace`, `project()`, `name`), `scope`, `version` |
| `references` | sottoprogetto → `package:{nuget, npm, pub, go, rust, maven, python}/{name}` (esterno, mai non risolto) | `version`, `versionSource` (`central`, `project`), `scope` |

`depends_on` è un tipo di dipendenza, quindi `trace_dependencies`, `analyze_impact` e la mappa dell'architettura la seguono; i sottoprogetti compaiono
come componenti `module` della mappa dell'architettura. Lo strumento MCP `get_project_structure`, lo strumento per la struttura della chat e la sezione *Struttura* della
pagina del progetto leggono questi dati ([Strumenti MCP](../mcp/tools.md), [Chat IA](../user-guide/ai-chat.mdx)).

**Viene estratta solo la struttura.** Vengono letti nomi, versioni, percorsi ed elenchi dei membri; nessun altro valore del manifesto (proprietà come chiavi API
o stringhe di connessione, script npm, `publishConfig`, credenziali del repository) diventa una proprietà di entità o relazione. I file di configurazione dei gestori di pacchetti
che possono contenere credenziali dei feed (`nuget.config`, `.npmrc`, `.yarnrc`, `.pypirc`, `pip.conf`, `credentials.toml` di Cargo,
`settings-security.xml` e `.m2/` di Maven) non vengono mai indicizzati (vedi *Segreti*). I manifesti stessi vengono indicizzati come file di configurazione
(chunk per percorso delle chiavi; file XML per elemento) e possono essere cercati come gli altri file; la chat oscura al loro interno i valori che sembrano segreti.

**Limiti.** I membri di un monorepo sotto una cartella esclusa non vengono rilevati. I workspace in `packages/*` (npm, pnpm, Yarn, Lerna, Turborepo,
Melos) vengono indicizzati: l'esclusione predefinita `**/packages/*.[0-9]*.[0-9]*/` nasconde solo le cartelle dei pacchetti della cartella NuGet legacy
`packages/` (`packages/Newtonsoft.Json.13.0.1/`, con nomi nel formato `<Id>.<Version>`); una cartella NuGet ripristinata con `-ExcludeVersion`
(`packages/Newtonsoft.Json/`) richiede un'esclusione dedicata. Non sono coperti la logica Gradle che va oltre i pattern riconosciuti (cataloghi delle versioni, plugin di convenzione, `buildSrc`),
le condizioni MSBuild, le importazioni diverse da `Directory.*.props` e i punti di ingresso visibili solo nel codice (un `src/main.rs` di Rust, un
`package main` di Go); `get_project_structure` aggiunge punti di ingresso *inferiti* dalle funzioni `main` e dalle classi `Program` all'interno di un
sottoprogetto.

## Chunk {#chunks}

I chunk di codice seguono le dichiarazioni (dall'albero sintattico per i linguaggi gestiti da Tree-sitter): ogni tipo, membro e funzione di primo livello avvia un segmento insieme ai commenti e alle
annotazioni immediatamente precedenti; il percorso dei titoli identifica la dichiarazione (`OrderService > save`), i segmenti adiacenti piccoli vengono uniti fino alla
dimensione desiderata dei chunk (*Impostazioni → Numero di caratteri desiderato per chunk*) e i corpi di grandi dimensioni vengono suddivisi in corrispondenza delle righe vuote, senza mai superare la dimensione massima.
I chunk di configurazione seguono le chiavi; le voci più grandi della dimensione desiderata vengono suddivise in corrispondenza delle chiavi figlie.

## Segreti {#secrets}

I file che in genere contengono segreti non vengono mai indicizzati, indipendentemente dalle impostazioni delle estensioni o dall'elenco di estensioni specifico di una cartella:
`.env` e `.env.*` (eccetto i modelli indicati sopra), chiavi private e archivi di chiavi (`.pem`, `.key`, `.p12`, `.pfx`, `.jks`,
`.keystore`, `.ppk`, ...), chiavi SSH come `id_rsa`, `.npmrc`, `.pypirc`, `.netrc`, `.pgpass`, `.git-credentials`, `.htpasswd`,
`credentials.json`, `client_secret.json`, `local.settings.json`, `nuget.config`, `.yarnrc`, `pip.conf`, `credentials.toml`,
`settings-security.xml`, file di stato e di variabili di Terraform (`.tfstate`, `.tfvars`),
file sotto `.ssh/`, `.gnupg/`, `.aws/`, `.azure/`, `.kube/`, `.m2/` e file di configurazione con nomi che indicano segreti (`secrets.json`,
`app.secrets.yaml`). I file di configurazione come `appsettings.json` o `compose.yaml` vengono indicizzati; conserva le credenziali al di fuori di questi file
(variabili d'ambiente, un archivio di segreti). La chat oscura i valori che sembrano segreti nei passaggi che invia a un modello ([Chat IA](../user-guide/ai-chat.mdx)).

## Nuova analisi dopo un aggiornamento {#re-analysis-after-an-upgrade}

Le versioni degli analizzatori fanno parte dell'impronta dell'analizzatore di ogni documento. I file dei nuovi linguaggi supportati vengono analizzati alla
successiva esecuzione; i file dei formati con analizzatori dedicati (C#, SQL, Dart, Markdown, testo, HTML/SVG, Mermaid) mantengono la propria impronta
e non vengono analizzati di nuovo. La versione con l'analizzatore Tree-sitter analizza di nuovo una sola volta i file TypeScript, JavaScript, Python, Java e Go
(i loro analizzatori sono passati da `code` a `tree-sitter` e `tree-sitter-calls`); tutti gli altri file mantengono la propria impronta. La versione con
Tree-sitter per tutti i linguaggi (`tree-sitter` e `tree-sitter-calls` 1.1.0, `code` 1.1.0) analizza di nuovo una sola volta ogni file di codice, anche quelli
dei linguaggi per i quali l'analisi rimane strutturale; i file di configurazione, documentazione, C#, SQL e Dart mantengono la propria impronta. La disattivazione
dell'analizzatore (`CONTEXTINDEX_TREE_SITTER=0`) o l'uso di una piattaforma priva della libreria nativa comporta una nuova analisi strutturale di questi file, ancora una sola volta. L'analizzatore dei manifesti di compilazione si applica solo ai file dei manifesti: dopo l'aggiornamento, l'esecuzione successiva analizza
i file `package.json`, `Cargo.toml`, `pyproject.toml`, `pubspec.yaml` e Gradle ancora una volta e aggiunge i nuovi file dei manifesti (`.sln`,
`.csproj`, `.props`, `go.mod`, `pom.xml`); tutti gli altri file mantengono la propria impronta. La modifica alle impostazioni introdotta da un aggiornamento di questo tipo è descritta in [Aggiornamento](../installation/upgrading.md).

## Tree-sitter {#tree-sitter}

TypeScript/TSX, JavaScript (con JSX), i blocchi `<script>` dei componenti Vue e Svelte, Python, Java, Go, Rust, PHP, Ruby, C, C++,
Scala, gli script shell, Haskell e Julia vengono analizzati tramite gli alberi sintattici di [Tree-sitter](https://tree-sitter.github.io/) (analizzatore
`tree-sitter`, priorità 60, superiore a quella dell'analizzatore strutturale). Viene usato **TreeSitter.DotNet 1.3.0** (MIT): il binding .NET con il runtime
nativo Tree-sitter 0.26.3 e grammatiche precompilate per win-x64/arm64, linux-x64/arm64 e osx-x64/arm64. Gli altri binding .NET non erano
adatti: fork senza sorgenti pubblici, pacchetti per singolo linguaggio aggiornati l'ultima volta nel 2023 oppure una libreria nativa da 464 MB per piattaforma con tutte le
grammatiche collegate. Vengono distribuiti solo il runtime e le quindici grammatiche caricate dall'analizzatore (`typescript`, `tsx`, `javascript`, `python`, `java`,
`go`, `rust`, `php`, `ruby`, `c`, `cpp`, `scala`, `bash`, `haskell`, `julia`), e solo le copie per la piattaforma di destinazione
(`Directory.Build.targets`, verificato da `scripts/release/check-cli-tool-packages.py`).

*Amministrazione → Plugin → Linguaggi supportati* mostra per ogni linguaggio il livello applicabile sulla macchina — *Compilatore
(Roslyn/ScriptDom)*, *Parser del linguaggio* (Dart), *Sintattica (Tree-sitter)*, *Strutturale*, *Configurazione* o *Testo* — con gli analizzatori, le
grammatiche, gli elementi estratti (dichiarazioni, importazioni, chiamate, chiamate tra file) e l'indicazione se il runtime Tree-sitter è attivo. Un
linguaggio Tree-sitter la cui grammatica non è stata caricata, oppure tutti i linguaggi quando è impostata l'opzione di disattivazione, mostra *Strutturale* con il motivo (ad esempio
`tree-sitter-rust: DllNotFoundException: …` o `CONTEXTINDEX_TREE_SITTER=0`).

**Le chiavi restano le stesse.** L'albero sintattico viene convertito nel modello delle dichiarazioni dell'analizzatore strutturale ed elaborato dallo stesso codice, quindi
chiavi delle entità, tipi, sezioni, regole dei chunk e relazioni di importazione seguono lo schema descritto sopra; ricerca, grafo, MCP e link esistenti continuano a
funzionare. Ecco cosa cambia:

- **Intervalli esatti**: i decoratori e le annotazioni su più righe appartengono alla rispettiva dichiarazione; una classe TypeScript con parametri di tipo
  su più righe (`class Hono<E extends Env = Env, S extends Schema = {}> {`) mantiene i propri membri (con i pattern basati sulle righe, le parentesi `{}` ne segnavano la fine); un
  metodo Go che restituisce `<-chan struct{}` mantiene il proprio corpo; una funzione Python con un argomento docstring alla colonna 0 termina nel punto corretto.
- **Nessuna falsa dichiarazione**: funzioni, tipi e classi dichiarati all'interno di corpi di funzioni o callback (`describe(() => { function
  setup() {} })`) sono locali e non diventano entità; nessuna dichiarazione viene estratta da commenti o stringhe; vengono individuati anche i nomi che altrove sono parole chiave (`func function()` in Go).
- **Più dichiarazioni**: definizioni di tipo Go nei gruppi `type ( … )`, funzioni CommonJS JavaScript (`exports.parse = function …`,
  `app.listen = function listen() …`, con chiave `function:{module}.app.listen`), metodi `default` di Rust e blocchi impl la cui intestazione occupa
  più righe, metodi PHP sulla stessa riga della loro interfaccia o trait, setter Ruby (`def total=`) e `private def`, specializzazioni di template
  C++ (con chiavi analoghe a quelle dei rispettivi template) e operatori di conversione, metodi di istanza Haskell, funzioni brevi Julia (`f(x) = …`).
- **Componenti**: i blocchi script di un componente Vue o Svelte vengono analizzati come TypeScript (`lang="ts"`/`"tsx"`) o JavaScript; le altre
  righe risultano vuote per il parser, così i numeri di riga corrispondono a quelli del componente e template, script e stile restano sezioni e chunk (il
  template come testo). Le importazioni tra componenti e moduli (`import Row from './Row.vue'`) vengono risolte in entrambe le direzioni.
- **Specificità dei linguaggi nella risoluzione delle chiamate**: `this` implicito per Java, Scala, Ruby e C++ (le chiamate non qualificate vengono cercate prima tra i metodi del
  tipo che le contiene e dei suoi tipi base); `self`, `Self::`, `$this->`, `@field`, `self::`/`static::`/`parent::`; percorsi di moduli e namespace
  (`util::run()`, `shop::model::helper()`, `Shop::Order.build`, `M.lookup`, `Base.show`); il tipo di un membro dichiarato al di fuori del proprio tipo
  (ricevitori Go, blocchi impl Rust, membri C++ definiti fuori dal tipo); nomi provenienti da importazioni con caratteri jolly (Python `from x import *`, Rust `use a::*`, Scala
  `import a._`, importazioni Haskell senza elenco, Julia `using`/`include`, shell `source`); un costruttore definito fuori dal tipo nel file
  mentre il suo tipo è dichiarato in un header.
- **Chiamate**: relazioni `calls` e `uses` (come quelle scritte dall'analizzatore C#). All'interno di un file le risolve l'analisi del file; tra i file
  di una cartella sorgente le risolve l'analizzatore del corpus `tree-sitter-calls` (vede tutti i file, quindi scrive una relazione solo quando la destinazione
  esiste: nessuna relazione non risolta). Vengono risolte le chiamate a funzioni del modulo/pacchetto, a nomi associati tramite importazioni (anche attraverso
  riesportazioni in `__init__.py`, `index.ts` ed `export { a as b }`), a metodi di `this`/`self`, di parametri, campi e variabili con un
  tipo dichiarato o costruito (tipi Java e TypeScript, annotazioni Python e `self.x = Repo(...)`, ricevitori Go, campi di struct e
  letterali compositi), a metodi ereditati lungo la catena dei tipi base risolti, a funzioni di moduli importati (`render.JSON()`, `utils.slug()`) e a
  `this.x()` all'interno di funzioni di oggetti CommonJS. Le chiamate a pacchetti esterni alla cartella (npm, PyPI, JDK, moduli Go) e il dispatch
  dinamico non vengono risolti. Il grafo delle chiamate riutilizza la sintassi dei file analizzati nella stessa esecuzione; dopo una modifica analizza
  nuovamente gli altri file della cartella scritti in questi linguaggi (circa 1 ms per file).

**Ripiego.** L'analizzatore prende in carico un file solo quando il runtime nativo e la grammatica del file vengono caricati sulla macchina. Su una piattaforma che ne è
priva (ad esempio linux-musl, win-x86), quando un file nativo è mancante o danneggiato oppure con la variabile d'ambiente
`CONTEXTINDEX_TREE_SITTER=0` (anche `false`, `off`, `no`), ogni file viene analizzato dall'analizzatore strutturale esattamente come prima. Per ciascun file
viene usato l'analizzatore strutturale, con un messaggio diagnostico informativo, quando il file supera i 2.000.000 di caratteri, il parser
fallisce oppure gli errori di sintassi nascondono una dichiarazione che l'analizzatore strutturale individua (un altro dialetto come Flow o Python 2, oppure una lacuna della grammatica:
la grammatica TypeScript non accetta firme di chiamata generiche senza punto e virgola in un'interfaccia). Una dichiarazione troncata dal recupero
degli errori riceve la riga finale individuata dall'analizzatore strutturale. In C e C++ un errore di sintassi si estende all'intero nodo che lo contiene, perché le macro cambiano il
significato di ciò che segue (`FMT_BEGIN_NAMESPACE namespace detail {` viene interpretato come una funzione chiamata `namespace`): questi file vengono analizzati
strutturalmente. Un file per cui è stato usato il ripiego non viene analizzato nuovamente dal grafo delle chiamate nella stessa esecuzione.

**Misurazioni (prima versione, cinque linguaggi)** sui progetti di esempio della documentazione (FastAPI, Gin, Spring PetClinic) e su due progetti JavaScript/TypeScript (Hono,
Express); tutti i file dei cinque linguaggi, con l'analizzatore strutturale prima e gli analizzatori Tree-sitter dopo:

| Progetto (file) | Dichiarazioni prima → dopo | Intervalli corretti | Chiamate/usi dopo (tutti risolti) | Ricerca per parole chiave |
|---|---|---|---|---|
| FastAPI, Python (1.233) | 6.017 → 6.019 | 854 (decoratori su più righe, argomenti docstring) | 1.288 nei file, 4.666 tra file | 2 query su 9 migliorate, nessuna peggiorata |
| Gin, Go (98) | 1.473 → 1.474 | 1 (`Done() <-chan struct{}`) | 1.055 nei file, 1.122 tra file | 9 query invariate |
| Spring PetClinic, Java (50) | 241 → 242 | 5 (annotazioni) | 38 nei file, 257 tra file | 7 query invariate |
| Hono, TypeScript (433 + 1 JS) | 1.884 → 1.593: 430 funzioni e tipi locali non più a livello di file, 139 membri individuati (ripiego per 2 file) | 46 | 1.007 nei file, 1.054 tra file | 2 query su 10 migliorate (un chunk di metodo dalla posizione 11 alla 1), nessuna peggiorata |
| Express, JavaScript (142) | 79 → 126: 71 funzioni CommonJS individuate, 24 funzioni locali escluse | 0 | 318 nei file, 20 tra file | 1 query su 7 migliorata, 1 peggiorata (`lib/view.js` dalla posizione 1 alla 2, dietro al chunk di `app.render` che cerca le viste) |

Nessuna relazione di importazione è cambiata. I chunk di FastAPI, Gin e PetClinic mantengono numero e dimensioni; Hono ha il 14 % di chunk in meno e più grandi (media
822 → 959 caratteri, 95º percentile 2.312 → 2.332) perché le funzioni locali non avviano più nuovi chunk; Express ne ha il 6 % in più (le funzioni
CommonJS avviano nuovi chunk). Meno chunk hanno come intestazione soltanto il nome del file (Hono 32 % → 23 %, Express 37 % → 31 %, FastAPI 21 % → 19 %):
i chunk delle dichiarazioni corrette riportano il percorso della dichiarazione. La ricerca è stata eseguita in modalità per parole chiave (posizione del file atteso e
posizione del chunk contenente una determinata dichiarazione). Tutte le 30 relazioni di un campione verificato rispetto alle righe sorgente sono risultate corrette.

**Costo (prima versione, sei grammatiche).** L'analisi richiede circa 0,5 ms in più per file (parsing da 6 a 10 MB/s, più il grafo delle chiamate); un'indicizzazione completa da CLI di questi
progetti (solo parole chiave, senza embedding; il migliore di tre tentativi su una macchina sotto carico) ha richiesto 20,1 → 20,7 s per FastAPI con la relativa documentazione,
5,0 → 6,0 s per Hono, 1,8 → 2,5 s per Gin e 1,5 → 1,8 s per PetClinic (Express entro il margine di rumore); la fase del grafo delle chiamate occupa da 0,1 a
0,3 s di questo tempo. Il picco del working set della CLI è aumentato da 8 a 26 MB (raggiungendo da 178 a 257 MB). Gli archivi di rilascio crescono per piattaforma di circa 9–10 MB non compressi (il runtime e le
grammatiche in `web/` e `cli/`) e di 1,1–1,9 MB compressi (zip win-x64 da 197,0 MB, aumento misurato di 1,86 MB); i pacchetti dello strumento CLI specifici per RID crescono di
4,6–5,1 MB una volta installati e di 0,6–1,0 MB compressi. Il pacchetto completo avrebbe occupato circa 70 MB per piattaforma.

**Tutti i linguaggi (versione 1.1.0).** Ogni linguaggio di programmazione per cui il binding distribuisce una grammatica per tutte e sei le piattaforme è stato misurato su un
progetto pubblico reale (clone superficiale; tutti i file del linguaggio; analizzatore strutturale prima, Tree-sitter dopo; dichiarazioni escluse
le entità `library` per file; «nei file» indica le relazioni `calls`/`uses` dell'analizzatore dei file, «tra file» quelle del grafo delle chiamate; il tempo di indicizzazione è il
migliore di tre esecuzioni CLI dell'intero progetto, solo per parole chiave, su una macchina sotto carico, quindi le differenze inferiori a un secondo rientrano nel rumore):

| Linguaggio | Progetto (file) | Scelta | Dichiarazioni prima → dopo | Intervalli corretti | Chiamate/usi nei file, tra file | File con ripiego | Tempo di indicizzazione disattivato → attivato |
|---|---|---|---|---|---|---|---|
| Rust | ripgrep (105) | Tree-sitter | 3.433 → 3.501: 84 individuate (metodi `default`, blocchi impl con clausole `where`), 16 false eliminate (dichiarazioni nelle stringhe) | 47 | 3.158 / 546 | 0 | 5,9 → 5,9 s |
| PHP | Slim (125) | Tree-sitter | 863 → 863 (stesse chiavi) | 0 | 164 / 1.380 | 0 | 2,4 → 3,6 s |
| Ruby | Rack (98) | Tree-sitter | 946 → 957: 243 individuate, 232 errate eliminate (con i pattern basati sulle righe, un setter `def x=` segnava la fine della propria classe) | 24 | 1.091 / 506 | 0 | 3,8 → 4,0 s |
| C | jq (49) | Tree-sitter | 1.057 → 1.059: tipi restituiti su una riga a sé, definizione al posto del prototipo | 16 | 751 / 269 | 8 (macro) | 4,6 → 5,9 s |
| C++ | \{fmt\} (48 + 27 header) | Tree-sitter | 3.040 → 3.054: specializzazioni di template e relativi membri, `operator bool` | 23 | 378 / 54 | 24 (header con molte macro) | 6,4 → 12,8 s¹ |
| Scala | os-lib (61) | Tree-sitter | 688 → 673: le dichiarazioni `def` locali e i metodi delle classi anonime non sono più membri | 46 | 287 / 120 | 0 | 3,0 → 2,8 s |
| Shell | bats-core (54) | Tree-sitter | 147 → 147 | 0 | 67 / 0 | 0 | 2,9 → 3,9 s |
| Vue | VitePress (76 `.vue`) | Tree-sitter | 56 → 57 | 0 | 39 / 51 verso i moduli TypeScript | 0 | 13,6 → 11,5 s |
| Svelte | shadcn-svelte (2.154 `.svelte` + 1.192 TS/JS) | Tree-sitter | 1.588 → 1.570: closure locali escluse | 77 | 1.417 / 416 | 0 | 65,3 → 66,4 s |
| Haskell | Hakyll (81) | Tree-sitter (nuovo linguaggio) | non indicizzato → 672 (il profilo strutturale di ripiego ne individua 558) | 542 (una funzione comprende la propria firma e tutte le equazioni) | 270 / 403 | 0 | — |
| Julia | DataFrames.jl (73) | Tree-sitter (nuovo linguaggio) | non indicizzato → 734 (il profilo di ripiego ne individua 399) | 107 | 2.802 / 822 | 0 | — |

¹ Prima che il grafo delle chiamate escludesse i file per cui era stato usato il ripiego nella stessa esecuzione (la seconda analisi di questi file richiedeva 1,2 s del totale).

Le posizioni nella ricerca per parole chiave (posizione del chunk contenente una determinata dichiarazione e del file atteso, 16 query su ripgrep, Rack, jq,
os-lib e VitePress) non sono cambiate. Una verifica di 30 relazioni di chiamata campionate per progetto (15 per VitePress) ha individuato in
ogni caso la destinazione nominata nella riga sorgente; anche le verifiche manuali dei tipi dei ricevitori (Rust `self.wtr.get_mut()` attraverso `RefCell<CounterWriter<W>>`, PHP
`$this->billing->charge()`, C++ `o->total()` di `auto o = new Order()`) hanno dato risultati corretti. L'analisi richiede da circa 2 a 6 volte il tempo dell'analisi
strutturale (da 0,3 a 1,8 s per questi progetti, con Julia il più lento a 30 µs per riga), il grafo delle chiamate da 0,01 a 0,3 s; i database
dell'indice sono cresciuti dallo 0 al 15 % (per le nuove relazioni). I rilasci crescono per effetto delle nove grammatiche: da 21 a 22 MB non compressi per copia (web e CLI: circa
42–44 MB per archivio) e da 2,0 a 2,5 MB compressi per copia (circa 4–5 MB per archivio; win-x64 è il più grande); i pacchetti dello strumento CLI specifici per RID
crescono di 21–22 MB una volta installati e di 2,0–2,5 MB compressi. Per grammatica su linux-x64: C++ 5,2 MB, Scala 3,9 MB, Haskell 3,7 MB, Julia
2,5 MB, Ruby 2,0 MB, Bash 1,3 MB, Rust 1,1 MB, PHP 1,1 MB, C 0,6 MB.

**Linguaggi che restano invariati**, e perché:

| Linguaggio o formato | Grammatica nel binding | Scelta |
|---|---|---|
| C# | tutte le piattaforme | Roslyn (modello semantico, tipi risolti) è molto più preciso; invariato. |
| SQL | nessuna | ScriptDom (T-SQL) e il parser SQL generico; invariati. |
| Dart | nessuna | Il parser Dart dedicato; invariato. |
| Swift, TOML | solo Windows | Analizzatore strutturale (Swift) e di configurazione (TOML) su ogni piattaforma, per offrire le stesse funzionalità ovunque. Nessun pacchetto su nuget.org distribuisce una grammatica Swift o TOML verificabile per tutte e sei le piattaforme (le alternative sono una libreria nativa monolitica da 464 MB o build non ufficiali), e non è possibile integrare in sicurezza una grammatica compilata per un altro runtime. |
| OCaml | non per macOS | Non è un linguaggio riconosciuto; dipenderebbe dalla piattaforma. |
| Kotlin, PowerShell, Lua, Perl, Groovy, YAML, … | nessuna | Analizzatore strutturale o di configurazione. Verifiche a campione su codice reale (square/kotlinpoet, Alamofire, lualine.nvim, posh-git) hanno rilevato dichiarazioni Kotlin non individuate — parametri di tipo annidati e tipi dei ricevitori (`fun <reified T : Enum<T>> Collection<T>.f()`, `Map<String, Set<T>>.g()`), annotazioni con argomenti annidati o su più righe, nomi di classi tra backtick — che l'analizzatore strutturale (1.1.0) ora individua (15 → 10 righe di dichiarazione su 2.702 senza un'entità in kotlinpoet, con quelle rimanenti locali); per Swift, Lua e PowerShell non mancava nulla tranne gli overload (una sola chiave per scelta progettuale) e le funzioni locali. |
| JSON, HTML, CSS | tutte le piattaforme | Nessun vantaggio: JSON è già suddiviso in chunk per percorso di chiave tramite un parser completo, HTML/SVG tramite AngleSharp (un parser HTML5 completo che legge anche i diagrammi), mentre CSS non viene indicizzato (i selettori offrono poche informazioni utili alla ricerca e al grafo). |
| Template incorporati (ERB/EJS), JSDoc, Razor | tutte le piattaforme | Non indicizzati come linguaggi (`.erb`, `.ejs`, `.cshtml`, `.razor`); JSDoc si trova nei commenti JavaScript, che fanno parte dei chunk. |
| Agda | tutte le piattaforme | Non aggiunto: un assistente di dimostrazione, con file prevalentemente in formato literate (`.lagda.md`) già indicizzati come Markdown. |
| Verilog/SystemVerilog | tutte le piattaforme | Non aggiunti: linguaggi di descrizione hardware; inoltre `.v` è anche l'estensione di Coq, quindi non è possibile distinguere i file per nome. |
| CodeQL (QL) | tutte le piattaforme | Non aggiunto: un linguaggio di query per un singolo strumento, raramente presente nei repository di applicazioni. |


## Dove si trova il codice {#where-the-code-is}

| Analizzatore | Id | Priorità | Codice |
|---|---|---|---|
| Analizzatore di file C# (sintassi) e analizzatore di corpus C# (Roslyn, incrementale) | `csharp-syntax`, `csharp-roslyn` | 100 (file) | `src/ContextIndex.Analyzers/CSharp` |
| File SQL e frammenti SQL nella documentazione | `sql`, `sql-fragment` | 100 | `src/ContextIndex.Analyzers/Sql` |
| Dart / Flutter | `dart` | 100 | `src/ContextIndex.Analyzers/Dart` |
| Markdown | `markdown` | 100 | `src/ContextIndex.Analyzers/Markdown` |
| HTML / SVG e frammenti HTML | `html`, `html-fragment` | 100 | `src/ContextIndex.Analyzers/Html` |
| File Mermaid e parser dei diagrammi Mermaid | `mermaid-file` | 100 | `src/ContextIndex.Analyzers/Mermaid` |
| Tree-sitter (TypeScript/TSX, JavaScript, Vue, Svelte, Python, Java, Go, Rust, PHP, Ruby, C, C++, Scala, shell, Haskell, Julia) e relativo grafo delle chiamate | `tree-sitter`, `tree-sitter-calls` | 60 (file) | `src/ContextIndex.Analyzers/Code/TreeSitter` |
| Analizzatore strutturale del codice | `code` | 50 | `src/ContextIndex.Analyzers/Code/GenericCodeAnalyzer.cs` |
| Configurazione | `config` | 50 | `src/ContextIndex.Analyzers/Code/ConfigFileAnalyzer.cs` |
| Manifest di compilazione (corpus) | `manifests` | – | `src/ContextIndex.Analyzers/Manifests` |
| Testo semplice | `text` | 10 | `src/ContextIndex.Analyzers/Text` |

`BuiltInAnalyzers` (`src/ContextIndex.Analyzers/BuiltInAnalyzers.cs`) elenca gli analizzatori integrati di contenuti, corpus e frammenti e i
parser di diagrammi; gli host li registrano come plugin, tramite l'`AnalyzerRegistry` del modulo di indicizzazione. Quando modifichi un
analizzatore, incrementa la sua `Version` affinché i documenti esistenti vengano analizzati di nuovo, mantieni stabili le chiavi delle entità e aggiungi test con numeri di riga
e livelli di certezza esatti in `tests/ContextIndex.UnitTests/Analyzers` ([Test](./testing.md)).

## Indicare un progetto collegato da un plugin {#linked-project-targets}

Dalla versione 1.7 dell’API dei plugin, imposta `ExtractedRelation.TargetProjectId` con l’identificativo di un progetto collegato direttamente dal progetto di origine. Dichiara `pluginApiMinorVersion: 7` nel manifesto del plugin. L’host cerca una corrispondenza esatta di `ToKey` nel progetto di destinazione, anche se il progetto di origine definisce la stessa chiave. Se la chiave non esiste nel progetto di destinazione, l’host non crea la relazione (vedi [Le relazioni verso una chiave mancante vengono scartate](#dropped-relations)). L’host ignora la relazione se l’identificativo del progetto non è valido o se manca un collegamento diretto e registra un avviso nell’esecuzione dell’indicizzazione. Ometti `TargetProjectId` per usare le regole predefinite. I risultati tra progetti richiedono l’accesso in lettura a entrambi.

## Verificare le chiavi in un progetto collegato {#linked-project-key-lookup}

Dalla versione 1.8 dell’API dei plugin, un analizzatore può chiedere, prima di emettere una relazione, se esistono chiavi in un progetto collegato dal progetto che analizza. Dichiara `pluginApiMinorVersion: 8` nel manifesto del plugin e chiama `LookupKeysAsync` su `context.LinkedProjects`, offerto sia da `AnalysisContext` sia da `CorpusContext`. Una chiamata accetta un elenco di al massimo 1.000 chiavi, quindi non chiamarla una volta per chiave. Per ogni chiave distinta la risposta indica se esiste e, in tal caso, il suo tipo di entità.

Il controllo è di sola lettura ed è limitato rigorosamente al progetto analizzato. Viene letto solo un progetto a cui è collegato. Per qualsiasi altro identificativo di progetto, che il progetto esista o no, la risposta è `Linked = false` senza chiavi, quindi un plugin non può sondare altri progetti. Il collegamento è l’unica autorizzazione necessaria.

```csharp
var answer = await context.LinkedProjects.LookupKeysAsync("upstream", candidateKeys, cancellationToken);
foreach (var key in answer.Keys.Where(k => k.Exists))
{
    analysis.Relations.Add(new ExtractedRelation
    {
        FromKey = ownKey, ToKey = key.Key, TargetProjectId = "upstream", Kind = "translated-from",
    });
}
```

## Le relazioni verso una chiave mancante vengono scartate {#dropped-relations}

L’host non si affida al controllo del plugin. Quando un analizzatore imposta `TargetProjectId` e la chiave non esiste in quel progetto, l’host non crea la relazione. Conta queste relazioni nel riepilogo dell’esecuzione dell’indicizzazione (ad esempio `1 relations dropped: target missing in linked project`), registra un avviso per ogni analizzatore nella diagnostica dell’esecuzione (fase `link`) e scrive l’identificativo dell’analizzatore nel log. Una relazione scartata non è un riferimento irrisolto: non compare da nessuna parte, né nel grafo e negli elenchi delle relazioni né nel conteggio delle relazioni irrisolte.

L’host conserva la relazione scartata come record inattivo e la ricontrolla a ogni esecuzione di collegamento, come tutte le relazioni. Se il progetto collegato viene indicizzato più tardi e ora ha la chiave, la relazione compare. Se la chiave scompare dal progetto collegato dopo che la relazione esisteva, l’esecuzione del progetto collegato la scarta e la successiva esecuzione del progetto che lo collega ne riporta il numero. Una ricostruzione completa analizza di nuovo i file.

## Leggere i collegamenti del progetto {#project-links}

Dalla versione 1.8, `context.LinkedProjects.Links` elenca i collegamenti del progetto analizzato. Ogni voce contiene l’identificativo dell’altro progetto, il tipo (`DependsOn`, `SharesDatabase` o `Related`) e la direzione: `Outgoing` quando il progetto analizzato è collegato all’altro progetto, `Incoming` quando l’altro progetto è collegato a esso. L’elenco è un’istantanea dell’inizio dell’esecuzione e non contiene mai collegamenti tra altri progetti. Le pagine dei plugin ricevono le stesse informazioni per il progetto corrente ([Pagine dei plugin](../administration/plugin-ui.mdx#project-links)).

## Pagine correlate {#related-pages}

- [Architettura: la pipeline di indicizzazione](./architecture.md#the-indexing-pipeline)
- [Riferimento degli strumenti MCP](../mcp/tools.md)
- [Ricerca](../user-guide/search.mdx)

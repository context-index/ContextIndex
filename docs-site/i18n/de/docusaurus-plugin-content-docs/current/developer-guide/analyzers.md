---
title: "Analyzer und Sprachen"
description: "Welcher Analyzer welche Datei verarbeitet, die Analysetiefe je Sprache, Entitätsschlüssel und Imports, Build-Manifeste und Unterprojekte, Chunks, Dateien mit Geheimnissen und erneute Analyse."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Jede indizierte Datei wird in ein Dokument mit Chunks (Abrufeinheiten mit exakten Zeilenbereichen), Abschnitten und, je nach
Sprache, Entitäten (Klassen, Funktionen, Tabellen, ...) und Beziehungen (Imports, Vererbung, Aufrufe, ...) umgewandelt. Welcher Analyzer eine
Datei verarbeitet, hängt von ihrem Namen und ihrer Erweiterung ab; die Dokumentart (Filter `kind` in der Suche, in MCP und in der API) entspricht der unten angegebenen Sprach-ID.

## Analysetiefe {#depth}

| Analysetiefe | Bedeutung |
|---|---|
| **Semantisch** | Analyse auf Compiler-Niveau: aufgelöste Typen, Member, Aufrufe, Endpunkte, EF-Core-Zuordnungen (C# mit Roslyn), DDL, Trigger und Prozeduren (SQL), der Dart/Flutter-Parser. Fakten sind *verifiziert*. |
| **Syntax (Tree-sitter)** | Der Tree-sitter-Analyzer (`tree-sitter`: TypeScript/TSX, JavaScript, Vue- und Svelte-Skripte, Python, Java, Go, Rust, PHP, Ruby, C, C++, Scala, Shell, Haskell, Julia): Ein Syntaxbaum liefert exakte Deklarationsbereiche (Dekoratoren, Annotationen, mehrzeilige Deklarationsköpfe und Typparameter, verschachtelte Typen), keine Deklarationen aus Kommentaren, Zeichenfolgen oder lokalen Gültigkeitsbereichen sowie `calls`-/`uses`-Beziehungen zwischen Deklarationen – innerhalb einer Datei und über den Aufrufgraph-Analyzer (`tree-sitter-calls`) auch über die Dateien eines Quellordners hinweg. Dieselben Schlüssel, Abschnitte und Chunks wie beim strukturellen Analyzer, auf den bei Bedarf pro Datei zurückgegriffen wird ([Tree-sitter](#tree-sitter)). Für Fakten gilt dasselbe wie beim strukturellen Analyzer. |
| **Strukturell** | Der generische Code-Analyzer (`code`): Ein Lexer maskiert Kommentare und Zeichenfolgen, sprachspezifische Deklarationsmuster finden Typen, Funktionen, Methoden und Konstruktoren mit ihren Zeilenbereichen (geschweifte Klammern, Einrückung oder `end`-Schlüsselwörter), Imports werden zu Graphkanten und Chunks folgen den Deklarationen. Typen oder Aufrufe werden nicht aufgelöst; Überladungen teilen sich einen Schlüssel. Fakten sind in Codeordnern *verifiziert* (sie werden aus dem Quelltext gelesen), in Dokumentationsordnern *dokumentiert*. |
| **Konfiguration** | Der Konfigurationsanalyzer (`config`): Chunks, die Schlüsselpfade berücksichtigen (`services > web > environment`), und Abschnitte für die Schlüssel der obersten und zweiten Ebene; keine Entitäten. |
| **Text** | Nur Chunks anhand von Absätzen und Überschriften. |

## Sprachen {#languages}

| Sprache (Dokumentart) | Dateien | Analysetiefe | Symbole | Imports → Graph |
|---|---|---|---|---|
| C# (`csharp`) | `.cs` | Semantisch (Roslyn) | Typen, Member, Aufrufe, Endpunkte, EF Core | — (semantische Referenzen) |
| SQL (`sql`) | `.sql` | Semantisch | Tabellen, Spalten, Schlüssel, Indizes, Sichten, Trigger, Prozeduren, Funktionen | Lese-/Schreibzugriffe |
| Dart / Flutter (`dart`) | `.dart` | Semantisch (Dart-Parser) | Bibliotheken, Klassen, Widgets, Mixins, Member, REST-Clients | `import`/`export`/`part` |
| TypeScript (`typescript`) | `.ts` `.tsx` `.mts` `.cts` | Syntax (Tree-sitter) | Klassen, Interfaces, Enums, Typaliase, Namespaces, Funktionen, Pfeilfunktionen, Methoden, Konstruktoren; Aufrufe | `import`, `export … from`, `require()`, `import()` |
| JavaScript (`javascript`) | `.js` `.jsx` `.mjs` `.cjs` | Syntax (Tree-sitter) | wie TypeScript, zusätzlich CommonJS-Funktionen (`exports.parse = function …`, `app.listen = function …`) | wie TypeScript |
| Vue (`vue`), Svelte (`svelte`) | `.vue` `.svelte` | Syntax (Tree-sitter) | die als TypeScript (`lang="ts"`) oder JavaScript geparsten `<script>`-Blöcke mit den Zeilennummern der Komponente; Template-, Skript- und Stilblöcke als Abschnitte, das Template als Text; Aufrufe | wie TypeScript |
| Python (`python`) | `.py` `.pyi` `.pyw` | Syntax (Tree-sitter) | Klassen, Funktionen, Methoden, `__init__`; Aufrufe | `import`, `from … import` (relative Imports werden aufgelöst; Standardbibliothek extern) |
| Java (`java`) | `.java` | Syntax (Tree-sitter) | Klassen, Interfaces, Enums, Records, Annotationen, Methoden, Konstruktoren; Aufrufe | `import` (Typen; `java.*` extern) |
| Kotlin (`kotlin`) | `.kt` `.kts` | Strukturell | Klassen, Data-/Sealed-/Enum-Klassen, Interfaces, Objekte, Companion-Member, Funktionen, Erweiterungsfunktionen (auch mit verschachtelten Typparametern und Empfängertypen), Typaliase | `import` |
| Scala (`scala`) | `.scala` `.sc` | Syntax (Tree-sitter) | Klassen, Case-Klassen, Traits, Objekte (die sich den Schlüssel ihrer Companion-Klasse teilen), Enums, `def`, Typaliase; Aufrufe (auch von parameterlosen Methoden) | `import` (einschliesslich `{A, B => C}`, Platzhaltern) |
| Groovy / Gradle (`groovy`) | `.groovy` `.gradle`, `Jenkinsfile` | Strukturell | Klassen, Traits, Methoden; DSL-Blöcke auf oberster Ebene (`dependencies { }`) als Abschnitte | `import` |
| Go (`go`) | `.go` | Syntax (Tree-sitter) | Structs, Interfaces, Typdefinitionen (auch in `type ( … )`-Gruppen), Funktionen, Methoden (nach Empfänger); Aufrufe | `import` (Standardbibliothek extern) |
| Rust (`rust`) | `.rs` | Syntax (Tree-sitter) | Structs, Enums, Unions, Traits (Supertraits), `impl`-Member (auch mit mehrzeiligen Deklarationsköpfen), Funktionen, Typaliase, `mod { }`, `macro_rules!`; Aufrufe | `use`-Bäume (`crate::`, `self::`, `super::`), `mod x;`; `std` und Crates extern |
| PHP (`php`) | `.php` | Syntax (Tree-sitter) | Klassen, Interfaces, Traits, Enums, Funktionen, Methoden (auch in derselben Zeile wie ihr Typ); Aufrufe | `use` (Typen), `require`/`include` |
| Ruby (`ruby`) | `.rb` `.rake` `.gemspec`, `Gemfile`, `Rakefile`, … | Syntax (Tree-sitter) | Module, Klassen, Methoden (einschliesslich `self.`, Settern, endlosen Methoden, `private def`); Aufrufe | `require`, `require_relative` |
| Swift (`swift`) | `.swift` | Strukturell | Klassen, Structs, Enums, Protokolle, Actors, Erweiterungen (Member gehören zum Typ), Funktionen, Initialisierer, Typaliase | `import` (extern) |
| C (`c`), C++ (`cpp`) | `.c` `.h`, `.cpp` `.cc` `.cxx` `.hpp` `.hh` `.hxx` | Syntax (Tree-sitter; C-Header mit C++-Deklarationen verwenden die C++-Grammatik) | Namespaces, Klassen, Structs, Unions, Enums, `typedef`, Templates, Funktionen, Member, Konvertierungsoperatoren, Definitionen ausserhalb der Klasse (`Foo::bar`); Aufrufe | `#include "…"` (lokal), `<…>` extern |
| C#-Skripte (`csharp-script`) | `.csx` | Strukturell | Klassen, Records, Methoden, Funktionen auf oberster Ebene | `#load`, `#r "nuget: …"` |
| Shell (`shell`) | `.sh` `.bash` `.zsh` `.ksh`, Skripte ohne Erweiterung mit Shebang | Syntax (Tree-sitter; Skripte ohne Erweiterung strukturell) | Funktionen; Aufrufe, auch von Funktionen aus per Source eingebundenen Skripten | `source`, `.` |
| Haskell (`haskell`) | `.hs` | Syntax (Tree-sitter) | Datentypen, Newtypes, Typsynonyme, Typklassen, Instanzmethoden (nach Typ), Funktionen mit ihrer Signatur und allen Gleichungen; Aufrufe | `import` (Listen, qualifizierte Aliase) |
| Julia (`julia`) | `.jl` | Syntax (Tree-sitter) | Module, Structs, abstrakte Typen, Funktionen und Makros (auch `f(x) = …`); Aufrufe | `using`, `import`, `include` |
| PowerShell (`powershell`) | `.ps1` `.psm1` `.psd1` | Strukturell | Funktionen, Klassen, Methoden, Konstruktoren, Enums | Dot-Sourcing, `Import-Module`, `using module` |
| Lua (`lua`) | `.lua` | Strukturell | Funktionen, Tabellenfunktionen (`M.new`, `M:save`) | `require` |
| Perl (`perl`) | `.pl` `.pm` | Strukturell | Pakete, Unterprogramme | `use`, `require` |
| GraphQL (`graphql`) | `.graphql` `.gql` | Strukturell | Typen, Interfaces, Enums, Eingabetypen, Unions, Skalare | — |
| Terraform / HCL (`terraform`) | `.tf` `.hcl` | Strukturell | `resource`-, `data`-, `module`-, `variable`-, `output`-, … Blöcke als Abschnitte | — |
| Dockerfile (`dockerfile`) | `Dockerfile`, `Dockerfile.*`, `Containerfile`, `*.dockerfile` | Strukturell | Build-Stufen (`FROM … AS …`) als Abschnitte | Basis-Images (extern) |
| Makefile (`makefile`) | `Makefile`, `GNUmakefile`, `*.mk` | Strukturell | Ziele | `include` |
| CMake (`cmake`) | `CMakeLists.txt`, `*.cmake` | Strukturell | `function`, `macro` | `include()` |
| Windows-Batch (`batch`) | `.bat` `.cmd` | Text | Sprungmarken als Abschnitte | — |
| YAML (`yaml`), JSON (`json`), TOML (`toml`), INI/Properties (`ini`) | `.yml` `.yaml`, `.json` `.jsonc`, `.toml`, `.ini` `.cfg` `.conf` `.properties` `.editorconfig` | Konfiguration | — | — |
| .env-Vorlagen (`dotenv`) | `.env.example`, `.env.sample`, `.env.template`, `.env.dist` | Konfiguration | — | — |
| Build-Manifeste (`msbuild`, `solution`, `gomod`, `maven`) | `.csproj` `.fsproj` `.vbproj` `.props` `.targets`, `.sln` `.slnx`, `go.mod` `go.work`, `pom.xml` | Konfiguration + Build-Manifeste | Unterprojekte (siehe unten) | Projekt- und Paketabhängigkeiten |
| Markdown (`markdown`), Text (`text`), HTML (`html`), SVG (`svg`), Mermaid (`mermaid`) | siehe [Architektur](./architecture.md#the-indexing-pipeline) | Dokumentationsanalyzer | Abschnitte, dokumentierte Tabellen und Beziehungen, Diagramme, Links | Links |

Erkennungsreihenfolge: bekannter Dateiname (`Dockerfile`, `Makefile`, `CMakeLists.txt`, `Gemfile`, ...), dann die Erweiterung, dann –
bei Dateien ohne Erweiterung in `scripts/`, `script/` und Git-Hook-Ordnern – der Shebang (`#!/usr/bin/env python3`).

Plugins können Analyzer für weitere Sprachen hinzufügen; Protocol Buffers (`.proto`) sind das Beispiel-Plugin
(`samples/ContextIndex.Samples.ProtoAnalyzer`, [Plugins](../administration/plugins.mdx)) und werden von keinem integrierten Analyzer analysiert. Ein Plugin-Analyzer mit höherer Priorität als
der integrierte generische Analyzer (50) liefert den Titel, die Abschnitte und die Chunks einer Datei; Entitäten und Beziehungen aller anwendbaren
Analyzer werden zusammengeführt.

## Schlüssel und der Graph {#keys-and-the-graph}

- Eine modulbasierte Datei (TypeScript, JavaScript, Python, Go, Rust, Ruby, Lua, Shell, ...) hat eine `library:{module id}`-Entität; ihre Modul-ID
  ist der Pfad mit Punkten (`src/orders/service.ts` → `src.orders.service`). Indexdateien stehen für ihr Verzeichnis (`index.ts`,
  `__init__.py`, `mod.rs`, bei Lua `init.lua`), Go-Dateien teilen sich das Modul ihres Verzeichnisses (Paket), Rust-Pfade beginnen unterhalb von `src/`,
  Perl- und Ruby-Pfade unterhalb von `lib/`.
- Symbolschlüssel verwenden die Modul-ID der Datei (`type:src.orders.service.invoicecalculator`,
  `method:src.orders.service.invoicecalculator.totalof`), die Paket- oder Namespace-Deklaration bei Java, Kotlin, Scala, Groovy,
  PHP und Perl (`type:com.acme.orders.orderservice`) oder sind bei C/C++, Ruby, Swift und GraphQL global
  (`type:shop.model.order` aus den Namespaces).
- `imports`-Beziehungen führen von der Bibliothek der Datei (oder ihrem Dokument) zum importierten Modul. Relative Imports werden exakt zur
  importierten Datei aufgelöst; absolute Modulnamen (`app.models`, `github.com/acme/shop/internal/db`) werden vom Linker anhand des Namenssuffixes
  aufgelöst (`resolution: name`); Standardbibliotheken und Drittanbieterpakete verweisen auf `package:{ecosystem}/{name}`-Schlüssel (`npm`,
  `node`, `python`, `go`, `rust`, `swift`, `c`, `jvm`, `docker`, `nuget`) und gelten als *extern*, nicht als unaufgelöst.
- `inherits`- / `implements`-Beziehungen führen von einem Typ anhand des Namens zu seinen Basistypen und werden vom Linker aufgelöst.
- `calls`-Beziehungen (zu Funktionen, Methoden und Konstruktoren) und `uses`-Beziehungen (instanziierte Typen) der Tree-sitter-Sprachen führen von der
  aufrufenden Deklaration (oder bei Code auf Dateiebene von der Bibliothek der Datei) zum exakten Schlüssel des Ziels. Es sind dieselben Beziehungsarten, die der C#-Analyzer
  schreibt, sodass die Auswirkungsanalyse und `trace_dependencies` ihnen folgen. Diese Beziehungen werden nur geschrieben, wenn das Ziel existiert, und erscheinen daher nie
  als unaufgelöst ([Tree-sitter](#tree-sitter)).

Der Dateigraph (`/graph/files`, MCP `get_file_dependencies`) zeigt diese Imports als Abhängigkeiten auf Dateiebene.

## Build-Manifeste und Projektstruktur {#build-manifests-and-project-structure}

Der Build-Manifest-Analyzer (`manifests`, ein Korpusanalyzer: Er sieht alle Manifeste eines Quellordners auf einmal) wandelt Solutions,
Projektdateien und Paketmanifeste in **Unterprojekte** und deren Abhängigkeiten um. Er arbeitet deterministisch: Es werden weder Build-Tools noch Paketmanager
noch Gradle ausgeführt, nichts wird heruntergeladen, Bedingungen werden nicht ausgewertet (ein bedingungsloser Wert hat Vorrang) und nur einfache `$(Property)`- /
`${property}`-Referenzen werden ersetzt. Fehlerhafte Dateien liefern das, was noch erkennbar ist, und eine Warnung.

| Ökosystem | Dateien | Extrahierte Informationen |
|---|---|---|
| .NET | `.sln` (Text), `.slnx` (XML), `.csproj` `.fsproj` `.vbproj`, `Directory.Build.props`, `Directory.Packages.props` | Solution → Projekte mit Solution-Ordnern; pro Projekt: SDK (Web, Worker, Razor, Aspire, ...), Ausgabetyp, Zielframework(s), Assemblyname, Stamm-Namespace, `IsPackable`, Testprojekt (`IsTestProject`, Test-SDK-/Framework-Pakete, `*.Tests`-Namen), Sprache; `ProjectReference` (exakt, nach Pfad); `PackageReference` mit Versionen aus dem Eintrag, `VersionOverride` oder der nächstgelegenen `Directory.Packages.props` (zentrale Paketverwaltung); Eigenschaften und bedingungslose Paketreferenzen, die aus den `Directory.Build.props`-Dateien oberhalb des Projekts geerbt werden |
| npm / pnpm / yarn | `package.json`, `pnpm-workspace.yaml` | Name, Version, `workspaces` (Glob-Muster, `!`-Ausschlüsse) oder die pnpm-Liste `packages`; Abhängigkeiten zwischen Workspace-Paketen (`workspace:`-Protokoll, `file:`-/`link:`-Pfade oder eine Abhängigkeit vom Namen eines Mitglieds); andere Abhängigkeiten als Pakete mit Version und Geltungsbereich (dev, peer, optional); Typ aus `bin` (Konsole), Web-Frameworks (Next.js, Express, Nest, ...), Electron (Desktop) |
| Dart / Flutter | `pubspec.yaml`, `melos.yaml` | Name, Version, Beschreibung, pub-`workspace:`-Mitglieder, Melos-`packages`-Glob-Muster, `path:`-Abhängigkeiten, gehostete/Git-Abhängigkeiten; Flutter-Apps (`flutter`-SDK und `publish_to: none`) |
| Go | `go.mod`, `go.work` | Modulpfad, Go-Version, `require` (mit `// indirect`), lokale `replace`-Ziele, `use`-Verzeichnisse aus `go.work` |
| Rust | `Cargo.toml` | Paket, Edition, Glob-Muster für Workspace-`members`/`exclude`, `path`- und `workspace = true`-Abhängigkeiten (auch umbenannte `package =`-Abhängigkeiten), `[dependencies.x]`-Tabellen, zielspezifische Abhängigkeiten, Entwicklungs- und Build-Abhängigkeiten |
| Java / Kotlin | `pom.xml`; `settings.gradle(.kts)`, `build.gradle(.kts)` | Maven: Koordinaten, Paketierungsart, `<modules>`, direkte Abhängigkeiten mit Geltungsbereich, `${…}`-Eigenschaften; Gradle (reguläre Ausdrücke, soweit erkennbar): `rootProject.name`, `include` (und `projectDir`-Überschreibungen), `project(':x')`- und typsichere `projects.x`-Abhängigkeiten, `group:artifact:version`-Abhängigkeiten, Plugins (application, Android, Spring Boot) |
| Python | `pyproject.toml` | PEP 621 `[project]` (Name, Version, Abhängigkeiten, optionale Abhängigkeiten, Skripte), `[dependency-groups]`, Poetry (`[tool.poetry]`-Abhängigkeiten und -Gruppen, `path`-Abhängigkeiten), uv-Workspaces (`[tool.uv.workspace]`, `[tool.uv.sources]`); Namen werden nach PEP 503 normalisiert verglichen |

**Graphmodell.** Jedes Unterprojekt, jede Solution und jeder Workspace ist eine Entität der bestehenden Art `module` (keine neue Art). Schlüssel:
`module:{name}` für Projekte und Pakete (der Projektdateiname ohne Erweiterung, der npm-/pub-/Crate-/Python-Name, der Go-Modulpfad,
die Maven-artifactId, das letzte Segment des Gradle-Pfads); Solutions und Workspaces ohne eigenen Paketnamen erhalten einen pfadbasierten Schlüssel,
`module:{source}/{manifest path}` (zum Beispiel `module:repo/advanced-calculator.sln`); bei zwei Einheiten mit demselben Namen in einem Ordner wird ihr
Verzeichnis angehängt (`module:app@samples/app`). Eigenschaften: `ecosystem` (`dotnet`, `npm`, `dart`, `go`, `rust`, `maven`, `gradle`,
`python`), `moduleType` (`solution`, `workspace`, `project`), `projectType` (`web`, `worker`, `console`, `desktop`, `app`, `apphost`,
`test`, `library`, `solution`, `workspace`), `directory` und `source` (jede indizierte Datei unterhalb des Verzeichnisses gehört zum Unterprojekt;
das am tiefsten verschachtelte hat Vorrang), `manifest`, `isTest`, `containerOnly` und je nach Ökosystem `frameworks`, `sdk`, `outputType`, `assemblyName`,
`rootNamespace`, `isPackable`, `language`, `version`, `groupId`, `packaging`. Beziehungen, in Codeordnern alle *verifiziert*:

| Beziehung | Von → zu | Eigenschaften |
|---|---|---|
| `contains` | Solution/Workspace → Unterprojekt | `folder` (Solution-Ordner) |
| `depends_on` | Unterprojekt → Unterprojekt | `via` (`ProjectReference`, `workspace`, `path`, `replace`, `project()`, `name`), `scope`, `version` |
| `references` | Unterprojekt → `package:{nuget, npm, pub, go, rust, maven, python}/{name}` (extern, nie unaufgelöst) | `version`, `versionSource` (`central`, `project`), `scope` |

`depends_on` ist eine Abhängigkeitsart, daher folgen `trace_dependencies`, `analyze_impact` und die Architekturkarte dieser Beziehung; die Unterprojekte erscheinen
als `module`-Komponenten der Architekturkarte. MCP `get_project_structure`, das Struktur-Tool des Chats und der Abschnitt *Struktur* auf
der Projektseite lesen diese Fakten ([MCP-Tools](../mcp/tools.md), [KI-Chat](../user-guide/ai-chat.mdx)).

**Nur die Struktur wird extrahiert.** Namen, Versionen, Pfade und Mitgliederlisten werden gelesen; kein anderer Manifestwert (Eigenschaften wie API-Schlüssel
oder Verbindungszeichenfolgen, npm-Skripte, `publishConfig`, Repository-Zugangsdaten) wird zu einer Entitäts- oder Beziehungseigenschaft. Paketmanager-Konfigurationen,
die Zugangsdaten für Paketquellen enthalten können (`nuget.config`, `.npmrc`, `.yarnrc`, `.pypirc`, `pip.conf`, Cargo-`credentials.toml`,
Maven-`settings-security.xml` und `.m2/`), werden nie indiziert (siehe *Geheimnisse*). Die Manifeste selbst werden als Konfigurationsdateien
indiziert (Chunks anhand von Schlüsselpfaden; XML-Dateien anhand von Elementen) und können wie andere Dateien durchsucht werden; der Chat schwärzt darin Werte, die wie Geheimnisse aussehen.

**Grenzen.** Monorepo-Mitglieder unterhalb eines ausgeschlossenen Ordners werden nicht erfasst. Workspaces in `packages/*` (npm, pnpm, Yarn, Lerna, Turborepo,
Melos) werden indiziert: Der standardmässige Ausschluss `**/packages/*.[0-9]*.[0-9]*/` blendet nur die Paketordner des alten NuGet-Ordners
`packages/` aus (`packages/Newtonsoft.Json.13.0.1/`, benannt nach `<Id>.<Version>`); ein mit `-ExcludeVersion` wiederhergestellter NuGet-Ordner
(`packages/Newtonsoft.Json/`) benötigt einen eigenen Ausschluss. Gradle-Logik jenseits der erkannten Muster (Versionskataloge, Konventions-Plugins, `buildSrc`),
MSBuild-Bedingungen, andere Imports als `Directory.*.props` und Einstiegspunkte, die nur aus dem Code hervorgehen (eine Rust-Datei `src/main.rs`, ein Go-`package
main`), werden nicht abgedeckt; `get_project_structure` ergänzt *abgeleitete* Einstiegspunkte aus `main`-Funktionen und `Program`-Klassen innerhalb eines
Unterprojekts.

## Chunks {#chunks}

Code-Chunks folgen Deklarationen (bei den Tree-sitter-Sprachen aus dem Syntaxbaum): Jeder Typ, jeder Member und jede Funktion auf oberster Ebene beginnt zusammen mit den direkt darüberliegenden Kommentaren und
Annotationen ein Segment. Dessen Überschriftenpfad benennt die Deklaration (`OrderService > save`), kleine benachbarte Segmente werden bis zur
Chunk-Zielgrösse (*Einstellungen → Ziel-Chunk-Grösse (Zeichen)*) zusammengeführt und grosse Funktions- oder Methodenkörper an Leerzeilen aufgeteilt, ohne je die Maximalgrösse zu überschreiten.
Konfigurations-Chunks folgen Schlüsseln; Einträge, die grösser als die Zielgrösse sind, werden an ihren untergeordneten Schlüsseln aufgeteilt.

## Geheimnisse {#secrets}

Dateien, die typischerweise Geheimnisse enthalten, werden nie indiziert, unabhängig von den Einstellungen für Dateierweiterungen oder der eigenen Erweiterungsliste eines Ordners:
`.env` und `.env.*` (ausser den oben genannten Vorlagen), private Schlüssel und Schlüsselspeicher (`.pem`, `.key`, `.p12`, `.pfx`, `.jks`,
`.keystore`, `.ppk`, ...), SSH-Schlüssel im Stil von `id_rsa`, `.npmrc`, `.pypirc`, `.netrc`, `.pgpass`, `.git-credentials`, `.htpasswd`,
`credentials.json`, `client_secret.json`, `local.settings.json`, `nuget.config`, `.yarnrc`, `pip.conf`, `credentials.toml`,
`settings-security.xml`, Terraform-Zustands- und Variablendateien (`.tfstate`, `.tfvars`),
Dateien unter `.ssh/`, `.gnupg/`, `.aws/`, `.azure/`, `.kube/`, `.m2/` sowie Konfigurationsdateien, deren Namen auf Geheimnisse hinweisen (`secrets.json`,
`app.secrets.yaml`). Konfigurationsdateien wie `appsettings.json` oder `compose.yaml` werden indiziert; halte Zugangsdaten aus diesen Dateien heraus
(Umgebungsvariablen, ein Geheimnisspeicher). Der Chat schwärzt Werte, die wie Geheimnisse aussehen, in Passagen, die er an ein Modell sendet ([KI-Chat](../user-guide/ai-chat.mdx)).

## Erneute Analyse nach einem Upgrade {#re-analysis-after-an-upgrade}

Analyzer-Versionen sind Teil des Analyzer-Fingerabdrucks jedes Dokuments. Dateien der neu unterstützten Sprachen werden beim
nächsten Lauf analysiert; Dateien der Formate mit eigenen Analyzern (C#, SQL, Dart, Markdown, Text, HTML/SVG, Mermaid) behalten ihren Fingerabdruck
und werden nicht erneut analysiert. Die Version mit dem Tree-sitter-Analyzer analysiert die TypeScript-, JavaScript-, Python-, Java- und Go-Dateien einmal erneut
(ihre Analyzer wurden von `code` auf `tree-sitter` und `tree-sitter-calls` umgestellt); alle anderen Dateien behalten ihren Fingerabdruck. Die Version mit
Tree-sitter für alle Sprachen (`tree-sitter` und `tree-sitter-calls` 1.1.0, `code` 1.1.0) analysiert jede Codedatei einmal erneut, auch die
der Sprachen, deren Analyse strukturell bleibt; Konfigurations-, Dokumentations-, C#-, SQL- und Dart-Dateien behalten ihren Fingerabdruck. Wird der
Analyzer deaktiviert (`CONTEXTINDEX_TREE_SITTER=0`) oder fehlt auf einer Plattform die native Bibliothek, werden diese Dateien erneut strukturell analysiert, wiederum einmal. Der Build-Manifest-Analyzer gilt nur für Manifestdateien: Nach dem Upgrade analysiert der nächste Lauf die
`package.json`-, `Cargo.toml`-, `pyproject.toml`-, `pubspec.yaml`- und Gradle-Dateien noch einmal und fügt die neuen Manifestdateien hinzu (`.sln`,
`.csproj`, `.props`, `go.mod`, `pom.xml`); jede andere Datei behält ihren Fingerabdruck. Die Einstellungsänderung bei einem solchen Upgrade wird unter [Upgrade](../installation/upgrading.md) beschrieben.

## Tree-sitter {#tree-sitter}

TypeScript/TSX, JavaScript (mit JSX), die `<script>`-Blöcke von Vue- und Svelte-Komponenten, Python, Java, Go, Rust, PHP, Ruby, C, C++,
Scala, Shellskripte, Haskell und Julia werden mit Syntaxbäumen von [Tree-sitter](https://tree-sitter.github.io/) analysiert (Analyzer
`tree-sitter`, Priorität 60, über dem strukturellen Analyzer). Zum Einsatz kommt **TreeSitter.DotNet 1.3.0** (MIT): die .NET-Anbindung mit der nativen
Tree-sitter-Laufzeit 0.26.3 und vorkompilierten Grammatiken für win-x64/arm64, linux-x64/arm64 und osx-x64/arm64. Andere .NET-Anbindungen waren
ungeeignet: Forks ohne öffentlich zugänglichen Quellcode, Sprachpakete mit letzter Aktualisierung im Jahr 2023 oder eine native Bibliothek von 464 MB pro Plattform mit allen
eingebundenen Grammatiken. Ausgeliefert werden nur die Laufzeit und die fünfzehn Grammatiken, die der Analyzer lädt (`typescript`, `tsx`, `javascript`, `python`, `java`,
`go`, `rust`, `php`, `ruby`, `c`, `cpp`, `scala`, `bash`, `haskell`, `julia`), und davon nur die Exemplare für die Zielplattform
(`Directory.Build.targets`, geprüft durch `scripts/release/check-cli-tool-packages.py`).

*Administration → Plugins → Unterstützte Sprachen* zeigt für jede Sprache die auf dem Rechner geltende Stufe – *Compiler
(Roslyn/ScriptDom)*, *Sprachparser* (Dart), *Syntax (Tree-sitter)*, *Strukturell*, *Konfiguration* oder *Text* – mit den Analyzern, den
Grammatiken und den extrahierten Informationen (Deklarationen, Imports, Aufrufe, dateiübergreifende Aufrufe) sowie dem Aktivierungsstatus der Tree-sitter-Laufzeit. Eine
Tree-sitter-Sprache, deren Grammatik nicht geladen wurde, oder alle diese Sprachen bei gesetztem Schalter zeigen *Strukturell* mit dem Grund an (zum Beispiel
`tree-sitter-rust: DllNotFoundException: …` oder `CONTEXTINDEX_TREE_SITTER=0`).

**Schlüssel bleiben gleich.** Der Syntaxbaum wird in das Deklarationsmodell des strukturellen Analyzers umgewandelt und mit demselben Code verarbeitet. Daher
folgen Entitätsschlüssel, Arten, Abschnitte, Chunk-Regeln und Importbeziehungen dem obigen Schema; Suche, Graph, MCP und bestehende Links funktionieren
weiterhin. Was sich ändert:

- **Exakte Bereiche**: Mehrzeilige Dekoratoren und Annotationen gehören zu ihrer Deklaration; eine TypeScript-Klasse mit mehrzeiligen
  Typparametern (`class Hono<E extends Env = Env, S extends Schema = {}> {`) behält ihre Member (bei den Zeilenmustern beendete das `{}` die Klasse); eine
  Go-Methode, die `<-chan struct{}` zurückgibt, behält ihren Rumpf; eine Python-Funktion mit einem Docstring-Argument in Spalte 0 endet an ihrem tatsächlichen Ende.
- **Keine falschen Deklarationen**: Funktionen, Typen und Klassen, die innerhalb von Funktionsrümpfen oder Callbacks (`describe(() => { function
  setup() {} })`) deklariert werden, sind lokal und keine Entitäten; keine Deklarationen aus Kommentaren oder Zeichenfolgen; Namen, die anderswo Schlüsselwörter sind (`func function()` in Go),
  werden gefunden.
- **Mehr Deklarationen**: Go-Typdefinitionen in `type ( … )`-Gruppen, JavaScript-CommonJS-Funktionen (`exports.parse = function …`,
  `app.listen = function listen() …`, mit dem Schlüssel `function:{module}.app.listen`), Rust-`default`-Methoden und impl-Blöcke, deren Kopf sich über
  mehrere Zeilen erstreckt, PHP-Methoden auf derselben Zeile wie ihr Interface oder Trait, Ruby-Setter (`def total=`) und `private def`, C++-Template-Spezialisierungen
  (mit demselben Schlüssel wie ihr Template) und Konvertierungsoperatoren, Haskell-Instanzmethoden, Julia-Kurzfunktionen (`f(x) = …`).
- **Komponenten**: Die Skriptblöcke einer Vue- oder Svelte-Komponente werden als TypeScript (`lang="ts"`/`"tsx"`) oder JavaScript geparst; die anderen
  Zeilen sind für den Parser leer. Dadurch entsprechen die Zeilennummern denen der Komponente, und Template, Skript und Stil bleiben Abschnitte und Chunks (das
  Template als Text). Imports zwischen Komponenten und Modulen (`import Row from './Row.vue'`) werden in beide Richtungen aufgelöst.
- **Sprachspezifische Aufrufauflösung**: implizites `this` für Java, Scala, Ruby und C++ (unqualifizierte Aufrufe werden zuerst als Methoden des
  umschliessenden Typs und seiner Basistypen aufgelöst); `self`, `Self::`, `$this->`, `@field`, `self::`/`static::`/`parent::`; Modul- und Namensraumpfade
  (`util::run()`, `shop::model::helper()`, `Shop::Order.build`, `M.lookup`, `Base.show`); der Typ eines Members, der ausserhalb seines Typs deklariert ist
  (Go-Receiver, Rust-impl-Blöcke, ausserhalb der Typdefinition definierte C++-Member); Namen aus Wildcard-Imports (Python `from x import *`, Rust `use a::*`, Scala
  `import a._`, Haskell-Imports ohne Liste, Julia `using`/`include`, Shell `source`); ein ausserhalb der Typdefinition in der Datei definierter Konstruktor,
  dessen Typ in einer Headerdatei deklariert ist.
- **Aufrufe**: `calls`- und `uses`-Beziehungen (wie sie der C#-Analyzer schreibt). Innerhalb einer Datei löst die Dateianalyse diese auf; zwischen den Dateien
  eines Quellordners übernimmt dies der Korpusanalyzer `tree-sitter-calls` (er sieht jede Datei und schreibt daher nur dann eine Beziehung, wenn das Ziel
  existiert: keine unaufgelösten Beziehungen). Aufgelöst werden Aufrufe von Funktionen des Moduls/Pakets, von durch Imports gebundenen Namen (auch über
  Re-Exports in `__init__.py`, `index.ts` und `export { a as b }`), Methoden von `this`/`self`, von Parametern, Feldern und Variablen mit einem
  deklarierten oder durch Konstruktion bestimmten Typ (Java- und TypeScript-Typen, Python-Annotationen und `self.x = Repo(...)`, Go-Receiver, Struct-Felder und
  zusammengesetzte Literale), geerbte Methoden entlang aufgelöster Basistypen, Funktionen importierter Module (`render.JSON()`, `utils.slug()`) und
  `this.x()` innerhalb von CommonJS-Objektfunktionen. Aufrufe in Pakete ausserhalb des Ordners (npm, PyPI, das JDK, Go-Module) und dynamische
  Methodenbindung werden nicht aufgelöst. Der Aufrufgraph verwendet die Syntax der im selben Lauf analysierten Dateien erneut; nach einer Änderung parst er die
  anderen Dateien dieser Sprachen im Ordner erneut (etwa 1 ms pro Datei).

**Fallback.** Der Analyzer übernimmt eine Datei nur, wenn die native Laufzeit und die Grammatik der Datei auf dem Rechner geladen werden können. Auf einer Plattform ohne
diese Komponenten (zum Beispiel linux-musl, win-x86), wenn eine native Datei fehlt oder beschädigt ist oder wenn die Umgebungsvariable
`CONTEXTINDEX_TREE_SITTER=0` gesetzt ist (auch `false`, `off`, `no`), wird jede Datei wie bisher vom strukturellen Analyzer analysiert. Für einzelne Dateien
kommt der strukturelle Analyzer mit einer Informationsdiagnose zum Einsatz, wenn die Datei grösser als 2,000,000 Zeichen ist, der Parser
fehlschlägt oder Syntaxfehler eine Deklaration verdecken, die der strukturelle Analyzer findet (ein anderer Dialekt wie Flow oder Python 2 oder eine Lücke in der Grammatik:
Die TypeScript-Grammatik akzeptiert keine generischen Aufrufsignaturen ohne Semikolon in einem Interface). Eine Deklaration, die durch die Fehlerbehandlung
verkürzt wurde, erhält die vom strukturellen Analyzer ermittelte Endzeile. In C und C++ gilt ein Syntaxfehler für den gesamten umschliessenden Knoten, da Makros die
Bedeutung des folgenden Codes verändern (`FMT_BEGIN_NAMESPACE namespace detail {` wird als Funktion namens `namespace` gelesen): Solche Dateien werden
strukturell analysiert. Eine Datei, für die ein Fallback verwendet wurde, wird vom Aufrufgraphen desselben Laufs nicht erneut geparst.

**Gemessen (erste Version, fünf Sprachen)** an den Beispielprojekten der Dokumentation (FastAPI, Gin, Spring PetClinic) und zwei JavaScript-/TypeScript-Projekten (Hono,
Express); alle Dateien der fünf Sprachen, vorher der strukturelle Analyzer, nachher die Tree-sitter-Analyzer:

| Projekt (Dateien) | Deklarationen vorher → nachher | Korrigierte Bereiche | Aufrufe/Verwendungen nachher (alle aufgelöst) | Stichwortsuche |
|---|---|---|---|---|
| FastAPI, Python (1,233) | 6,017 → 6,019 | 854 (mehrzeilige Dekoratoren, Docstring-Argumente) | 1,288 innerhalb von Dateien, 4,666 dateiübergreifend | 2 von 9 Abfragen besser, keine schlechter |
| Gin, Go (98) | 1,473 → 1,474 | 1 (`Done() <-chan struct{}`) | 1,055 innerhalb von Dateien, 1,122 dateiübergreifend | 9 Abfragen unverändert |
| Spring PetClinic, Java (50) | 241 → 242 | 5 (Annotationen) | 38 innerhalb von Dateien, 257 dateiübergreifend | 7 Abfragen unverändert |
| Hono, TypeScript (433 + 1 JS) | 1,884 → 1,593: 430 lokale Funktionen und Typen nicht mehr auf Dateiebene, 139 Member gefunden (2 Dateien nutzen den Fallback) | 46 | 1,007 innerhalb von Dateien, 1,054 dateiübergreifend | 2 von 10 Abfragen besser (ein Methoden-Chunk von Rang 11 auf 1), keine schlechter |
| Express, JavaScript (142) | 79 → 126: 71 CommonJS-Funktionen gefunden, 24 lokale Funktionen entfallen | 0 | 318 innerhalb von Dateien, 20 dateiübergreifend | 1 von 7 Abfragen besser, 1 schlechter (`lib/view.js` von Rang 1 auf 2, hinter dem `app.render`-Chunk, der Views sucht) |

Keine Importbeziehung hat sich geändert. Die Chunks von FastAPI, Gin und PetClinic behalten ihre Anzahl und Grösse; Hono hat 14 % weniger, grössere Chunks (Mittelwert
822 → 959 Zeichen, 95. Perzentil 2,312 → 2,332), da lokale Funktionen keine Chunks mehr beginnen, Express 6 % mehr (die CommonJS-Funktionen
beginnen Chunks). Weniger Chunks tragen nur den Dateinamen als Überschrift (Hono 32 % → 23 %, Express 37 % → 31 %, FastAPI 21 % → 19 %):
Die Chunks der korrigierten Deklarationen tragen ihren Deklarationspfad. Die Suche lief im Stichwortmodus (Rang der erwarteten Datei und
Rang des Chunks, der eine bestimmte Deklaration enthält). Eine anhand der Quellcodezeilen geprüfte Stichprobe von 30 Beziehungen war durchgehend korrekt.

**Aufwand (erste Version, sechs Grammatiken).** Die Analyse dauert etwa 0.5 ms länger pro Datei (Parsing mit 6 bis 10 MB/s, zuzüglich Aufrufgraph); eine vollständige CLI-Indizierung dieser
Projekte (nur Stichwörter, ohne Embeddings; bester von drei Läufen auf einem ausgelasteten Rechner) dauerte 20.1 → 20.7 s für FastAPI mit seiner Dokumentation,
5.0 → 6.0 s für Hono, 1.8 → 2.5 s für Gin und 1.5 → 1.8 s für PetClinic (Express innerhalb der Messschwankungen); die Aufrufgraphphase beansprucht davon 0.1 bis
0.3 s. Der maximale Arbeitsspeicherbedarf der CLI stieg um 8 bis 26 MB (auf 178 bis 257 MB). Release-Archive wachsen pro Plattform um etwa 9 bis 10 MB entpackt (Laufzeit und
Grammatiken in `web/` und `cli/`) und 1.1 bis 1.9 MB gepackt (win-x64-ZIP 197.0 MB, gemessene Zunahme +1.86 MB); die RID-spezifischen CLI-Toolpakete um
4.6 bis 5.1 MB installiert und 0.6 bis 1.0 MB gepackt. Das vollständige Paket hätte etwa 70 MB pro Plattform beansprucht.

**Alle Sprachen (Version 1.1.0).** Jede Programmiersprache, deren Grammatik die Anbindung für alle sechs Plattformen mitliefert, wurde an einem
echten öffentlichen Projekt gemessen (flacher Klon; alle Dateien der Sprache; vorher der strukturelle Analyzer, nachher Tree-sitter; Deklarationen ohne
die `library`-Entitäten pro Datei; „innerhalb von Dateien“ bezeichnet die `calls`/`uses` des Dateianalyzers, „dateiübergreifend“ diejenigen des Aufrufgraphen; die Indizierungszeit ist die
beste von drei CLI-Läufen des gesamten Projekts, nur mit Stichwörtern, auf einem ausgelasteten Rechner. Unterschiede unter einer Sekunde liegen daher innerhalb der Messschwankungen):

| Sprache | Projekt (Dateien) | Entscheidung | Deklarationen vorher → nachher | Korrigierte Bereiche | Aufrufe/Verwendungen innerhalb von Dateien, dateiübergreifend | Dateien mit Fallback | Indizierungszeit aus → ein |
|---|---|---|---|---|---|---|---|
| Rust | ripgrep (105) | Tree-sitter | 3,433 → 3,501: 84 gefunden (`default`-Methoden, impl-Blöcke mit `where`-Klauseln), 16 falsche entfallen (Deklarationen in Zeichenfolgen) | 47 | 3,158 / 546 | 0 | 5.9 → 5.9 s |
| PHP | Slim (125) | Tree-sitter | 863 → 863 (gleiche Schlüssel) | 0 | 164 / 1,380 | 0 | 2.4 → 3.6 s |
| Ruby | Rack (98) | Tree-sitter | 946 → 957: 243 gefunden, 232 falsche entfallen (ein Setter `def x=` beendete bei den Zeilenmustern seine Klasse) | 24 | 1,091 / 506 | 0 | 3.8 → 4.0 s |
| C | jq (49) | Tree-sitter | 1,057 → 1,059: Rückgabetypen auf einer eigenen Zeile, die Definition anstelle des Prototyps | 16 | 751 / 269 | 8 (Makros) | 4.6 → 5.9 s |
| C++ | \{fmt\} (48 + 27 Headerdateien) | Tree-sitter | 3,040 → 3,054: Template-Spezialisierungen und ihre Member, `operator bool` | 23 | 378 / 54 | 24 (Headerdateien mit vielen Makros) | 6.4 → 12.8 s¹ |
| Scala | os-lib (61) | Tree-sitter | 688 → 673: lokale `def`-Deklarationen und Methoden anonymer Klassen nicht mehr als Member erfasst | 46 | 287 / 120 | 0 | 3.0 → 2.8 s |
| Shell | bats-core (54) | Tree-sitter | 147 → 147 | 0 | 67 / 0 | 0 | 2.9 → 3.9 s |
| Vue | VitePress (76 `.vue`) | Tree-sitter | 56 → 57 | 0 | 39 / 51 in die TypeScript-Module | 0 | 13.6 → 11.5 s |
| Svelte | shadcn-svelte (2,154 `.svelte` + 1,192 TS/JS) | Tree-sitter | 1,588 → 1,570: lokale Closures entfallen | 77 | 1,417 / 416 | 0 | 65.3 → 66.4 s |
| Haskell | Hakyll (81) | Tree-sitter (neue Sprache) | nicht indiziert → 672 (das strukturelle Fallback-Profil findet 558) | 542 (eine Funktion umfasst ihre Signatur und alle Gleichungen) | 270 / 403 | 0 | — |
| Julia | DataFrames.jl (73) | Tree-sitter (neue Sprache) | nicht indiziert → 734 (das Fallback-Profil findet 399) | 107 | 2,802 / 822 | 0 | — |

¹ Bevor der Aufrufgraph Dateien übersprang, die im selben Lauf den Fallback genutzt hatten (deren zweiter Parsing-Durchgang beanspruchte davon 1.2 s).

Die Ränge bei der Stichwortsuche (Rang des Chunks mit einer bestimmten Deklaration und der erwarteten Datei, 16 Abfragen zu ripgrep, Rack, jq,
os-lib und VitePress) änderten sich nicht. Bei der Prüfung von 30 stichprobenartig ausgewählten Aufrufbeziehungen pro Projekt (15 für VitePress) war das Ziel in
jedem Fall auf der Quellcodezeile genannt; manuelle Prüfungen der Receiver-Typen (Rust `self.wtr.get_mut()` über `RefCell<CounterWriter<W>>`, PHP
`$this->billing->charge()`, C++ `o->total()` von `auto o = new Order()`) waren korrekt. Die Analyse dauert etwa 2- bis 6-mal so lange wie die
strukturelle Analyse (0.3 bis 1.8 s für diese Projekte, Julia am langsamsten mit 30 µs pro Zeile), der Aufrufgraph 0.01 bis 0.3 s; die Indexdatenbanken
wuchsen um 0 bis 15 % (die neuen Beziehungen). Releases wachsen durch die neun Grammatiken: 21 bis 22 MB entpackt pro Exemplar (Web und CLI: etwa
42 bis 44 MB pro Archiv) und 2.0 bis 2.5 MB gepackt pro Exemplar (etwa 4 bis 5 MB pro Archiv; win-x64 am grössten); die RID-spezifischen CLI-Tool-Pakete
um 21 bis 22 MB installiert und 2.0 bis 2.5 MB gepackt. Pro Grammatik auf linux-x64: C++ 5.2 MB, Scala 3.9 MB, Haskell 3.7 MB, Julia
2.5 MB, Ruby 2.0 MB, Bash 1.3 MB, Rust 1.1 MB, PHP 1.1 MB, C 0.6 MB.

**Sprachen, die unverändert bleiben**, und warum:

| Sprache oder Format | Grammatik in der Anbindung | Entscheidung |
|---|---|---|
| C# | alle Plattformen | Roslyn (semantisches Modell, aufgelöste Typen) ist wesentlich genauer; unverändert. |
| SQL | keine | ScriptDom (T-SQL) und der generische SQL-Parser; unverändert. |
| Dart | keine | Der dedizierte Dart-Parser; unverändert. |
| Swift, TOML | nur Windows | Strukturell (Swift) und Konfiguration (TOML) auf jeder Plattform, damit die Funktionen überall gleich sind. Kein Paket auf nuget.org liefert eine Swift- oder TOML-Grammatik für alle sechs Plattformen, die sich überprüfen liesse (die Alternativen sind eine native Komplettbibliothek von 464 MB oder inoffizielle Builds), und eine gegen eine andere Laufzeit kompilierte Grammatik lässt sich nicht sicher einbinden. |
| OCaml | nicht für macOS | Keine erkannte Sprache; wäre plattformabhängig. |
| Kotlin, PowerShell, Lua, Perl, Groovy, YAML, … | keine | Struktureller oder Konfigurationsanalyzer. Stichproben an echtem Code (square/kotlinpoet, Alamofire, lualine.nvim, posh-git) zeigten Lücken bei Kotlin – verschachtelte Typparameter und Receiver-Typen (`fun <reified T : Enum<T>> Collection<T>.f()`, `Map<String, Set<T>>.g()`), Annotationen mit verschachtelten Argumenten oder über mehrere Zeilen, Klassennamen in Backticks –, die der strukturelle Analyzer (1.1.0) jetzt findet (15 → 10 von 2,702 Deklarationszeilen ohne Entität in kotlinpoet, die verbleibenden sind lokal); bei Swift, Lua und PowerShell fehlten nur Überladungen (absichtlich ein Schlüssel) und lokale Funktionen. |
| JSON, HTML, CSS | alle Plattformen | Kein Gewinn: JSON wird bereits mit einem vollständigen Parser anhand von Schlüsselpfaden in Chunks aufgeteilt, HTML/SVG durch AngleSharp (ein vollständiger HTML5-Parser, der auch die Diagramme liest), und CSS wird nicht indiziert (Selektoren tragen wenig zur Suche und zum Graphen bei). |
| Eingebettete Templates (ERB/EJS), JSDoc, Razor | alle Plattformen | Nicht als Sprachen indiziert (`.erb`, `.ejs`, `.cshtml`, `.razor`); JSDoc steht innerhalb von JavaScript-Kommentaren, die Teil der Chunks sind. |
| Agda | alle Plattformen | Nicht hinzugefügt: ein Beweisassistent, überwiegend Dateien mit eingebettetem Code und erläuterndem Text (`.lagda.md`), die bereits als Markdown indiziert werden. |
| Verilog/SystemVerilog | alle Plattformen | Nicht hinzugefügt: Hardwarebeschreibung, und `.v` ist auch die Dateiendung von Coq. Daher lassen sich die Dateien nicht anhand des Namens unterscheiden. |
| CodeQL (QL) | alle Plattformen | Nicht hinzugefügt: eine Abfragesprache für ein einzelnes Tool, selten Teil von Anwendungsrepositorys. |


## Wo der Code liegt {#where-the-code-is}

| Analyzer | ID | Priorität | Code |
|---|---|---|---|
| C#-Dateianalyzer (Syntax) und C#-Korpusanalyzer (Roslyn, inkrementell) | `csharp-syntax`, `csharp-roslyn` | 100 (Datei) | `src/ContextIndex.Analyzers/CSharp` |
| SQL-Dateien und SQL-Fragmente in der Dokumentation | `sql`, `sql-fragment` | 100 | `src/ContextIndex.Analyzers/Sql` |
| Dart / Flutter | `dart` | 100 | `src/ContextIndex.Analyzers/Dart` |
| Markdown | `markdown` | 100 | `src/ContextIndex.Analyzers/Markdown` |
| HTML / SVG und HTML-Fragmente | `html`, `html-fragment` | 100 | `src/ContextIndex.Analyzers/Html` |
| Mermaid-Dateien und der Mermaid-Diagrammparser | `mermaid-file` | 100 | `src/ContextIndex.Analyzers/Mermaid` |
| Tree-sitter (TypeScript/TSX, JavaScript, Vue, Svelte, Python, Java, Go, Rust, PHP, Ruby, C, C++, Scala, Shell, Haskell, Julia) und sein Aufrufgraph | `tree-sitter`, `tree-sitter-calls` | 60 (Datei) | `src/ContextIndex.Analyzers/Code/TreeSitter` |
| Struktureller Codeanalyzer | `code` | 50 | `src/ContextIndex.Analyzers/Code/GenericCodeAnalyzer.cs` |
| Konfiguration | `config` | 50 | `src/ContextIndex.Analyzers/Code/ConfigFileAnalyzer.cs` |
| Build-Manifeste (Korpus) | `manifests` | – | `src/ContextIndex.Analyzers/Manifests` |
| Reiner Text | `text` | 10 | `src/ContextIndex.Analyzers/Text` |

`BuiltInAnalyzers` (`src/ContextIndex.Analyzers/BuiltInAnalyzers.cs`) listet die integrierten Inhalts-, Korpus- und Fragmentanalyzer sowie
Diagrammparser auf; die Hosts registrieren sie wie Plugins über die `AnalyzerRegistry` des Indizierungsmoduls. Wenn du einen
Analyzer änderst, erhöhe seine `Version`, damit bestehende Dokumente erneut analysiert werden, halte Entitätsschlüssel stabil und füge Tests mit exakten Zeilennummern
und Sicherheitswerten in `tests/ContextIndex.UnitTests/Analyzers` hinzu ([Tests](./testing.md)).

## Ein verknüpftes Projekt aus einem Plugin angeben {#linked-project-targets}

Setze ab Plugin-API 1.7 `ExtractedRelation.TargetProjectId` auf die ID eines Projekts, mit dem das Quellprojekt direkt verknüpft ist. Gib `pluginApiMinorVersion: 7` im Plugin-Manifest an. Der Host sucht `ToKey` als exakten Schlüssel im Zielprojekt, auch wenn derselbe Schlüssel im Quellprojekt vorkommt. Existiert der Schlüssel dort nicht, legt der Host die Beziehung nicht an (siehe [Beziehungen zu einem fehlenden Schlüssel werden verworfen](#dropped-relations)). Bei einer ungültigen ID oder einem unverknüpften Projekt überspringt der Host die Beziehung und protokolliert eine Warnung im Indexierungslauf. Lass `TargetProjectId` für die Standardauflösung weg. Projektübergreifende Ergebnisse setzen Lesezugriff auf beide Projekte voraus.

## Schlüssel in einem verknüpften Projekt prüfen {#linked-project-key-lookup}

Ab Plugin-API 1.8 kann ein Analyzer vor dem Erzeugen einer Beziehung fragen, ob Schlüssel in einem Projekt existieren, mit dem das analysierte Projekt verknüpft ist. Gib `pluginApiMinorVersion: 8` im Plugin-Manifest an und rufe `LookupKeysAsync` auf `context.LinkedProjects` auf; sowohl `AnalysisContext` als auch `CorpusContext` bieten es an. Ein Aufruf nimmt eine Liste mit bis zu 1.000 Schlüsseln entgegen, rufe ihn also nicht einmal pro Schlüssel auf. Für jeden unterschiedlichen Schlüssel sagt die Antwort, ob er existiert und welchen Entitätstyp er hat.

Die Prüfung ist schreibgeschützt und strikt auf das analysierte Projekt beschränkt. Gelesen wird nur ein Projekt, mit dem es verknüpft ist. Bei jeder anderen Projekt-ID lautet die Antwort `Linked = false` ohne Schlüssel, unabhängig davon, ob das Projekt existiert. Ein Plugin kann andere Projekte also nicht erkunden. Die Verknüpfung ist die einzige nötige Berechtigung.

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

## Beziehungen zu einem fehlenden Schlüssel werden verworfen {#dropped-relations}

Der Host verlässt sich nicht darauf, dass das Plugin selbst prüft. Setzt ein Analyzer `TargetProjectId` und der Schlüssel existiert in diesem Projekt nicht, legt der Host die Beziehung nicht an. Er zählt diese Beziehungen in der Zusammenfassung des Indexierungslaufs (zum Beispiel `1 relations dropped: target missing in linked project`), schreibt für jeden Analyzer eine Warnung in die Diagnose des Laufs (Phase `link`) und protokolliert die Analyzer-ID. Eine verworfene Beziehung ist keine unaufgelöste Referenz und erscheint nirgends: weder im Graphen noch in den Beziehungslisten noch in der Zahl der unaufgelösten Beziehungen.

Der Host behält die verworfene Beziehung als inaktiven Eintrag und prüft sie wie alle Beziehungen bei jedem Verknüpfungslauf erneut. Wird das verknüpfte Projekt später indexiert und enthält den Schlüssel jetzt, erscheint die Beziehung. Verschwindet der Schlüssel aus dem verknüpften Projekt, nachdem die Beziehung existierte, verwirft sie der Lauf des verknüpften Projekts, und der nächste Lauf des Projekts, das darauf verweist, meldet die Zahl. Ein vollständiger Neuaufbau analysiert die Dateien erneut.

## Die Verknüpfungen des Projekts lesen {#project-links}

Ab Plugin-API 1.8 listet `context.LinkedProjects.Links` die Verknüpfungen des analysierten Projekts auf. Jeder Eintrag enthält die ID des anderen Projekts, die Art (`DependsOn`, `SharesDatabase` oder `Related`) und die Richtung: `Outgoing`, wenn das analysierte Projekt mit dem anderen Projekt verknüpft ist, `Incoming`, wenn das andere Projekt mit ihm verknüpft ist. Die Liste ist eine Momentaufnahme vom Start des Laufs und enthält nie Verknüpfungen zwischen anderen Projekten. Plugin-Seiten erhalten dieselben Informationen für das aktuelle Projekt ([Plugin-Seiten](../administration/plugin-ui.mdx#project-links)).

## Verwandte Seiten {#related-pages}

- [Architektur: die Indizierungspipeline](./architecture.md#the-indexing-pipeline)
- [Tool-Referenz](../mcp/tools.md)
- [Suche](../user-guide/search.mdx)

# Analyzers and supported languages

Every indexed file is turned into a document with chunks (retrieval units with exact line ranges), sections and, depending on the
language, entities (classes, functions, tables, ...) and relations (imports, inheritance, calls, ...). Which analyzer handles a
file depends on its name and extension; the document kind (`kind` filter of search, MCP and the API) is the language id below.

## Depth

| Depth | Meaning |
|---|---|
| **Semantic** | Compiler-grade analysis: resolved types, members, calls, endpoints, EF Core mappings (C# with Roslyn), DDL, triggers and procedures (SQL), the Dart/Flutter parser. Facts are *verified*. |
| **Structural** | The generic code analyzer (`code`): a lexer masks comments and strings, per-language declaration patterns find types, functions, methods and constructors with their line ranges (braces, indentation or `end` keywords), imports become graph edges and chunks follow the declarations. It does not resolve types or calls; overloads share one key. Facts are *verified* in code folders (they are read from the source), *documented* in documentation folders. |
| **Configuration** | The configuration analyzer (`config`): key-path-aware chunks (`services > web > environment`) and sections for the top-level and second-level keys; no entities. |
| **Text** | Paragraph and heading chunks only. |

## Languages

| Language (kind) | Files | Depth | Symbols | Imports → graph |
|---|---|---|---|---|
| C# (`csharp`) | `.cs` | Semantic (Roslyn) | types, members, calls, endpoints, EF Core | — (semantic references) |
| SQL (`sql`) | `.sql` | Semantic | tables, columns, keys, indexes, views, triggers, procedures, functions | reads/writes |
| Dart / Flutter (`dart`) | `.dart` | Semantic (Dart parser) | libraries, classes, widgets, mixins, members, REST clients | `import`/`export`/`part` |
| TypeScript (`typescript`) | `.ts` `.tsx` `.mts` `.cts` | Structural | classes, interfaces, enums, type aliases, namespaces, functions, arrow functions, methods, constructors | `import`, `export … from`, `require()`, `import()` |
| JavaScript (`javascript`) | `.js` `.jsx` `.mjs` `.cjs` | Structural | as TypeScript | as TypeScript |
| Vue (`vue`), Svelte (`svelte`) | `.vue` `.svelte` | Structural | the `<script>` block as TypeScript/JavaScript; template, script and style blocks as sections | as TypeScript |
| Python (`python`) | `.py` `.pyi` `.pyw` | Structural (indentation) | classes, functions, methods, `__init__` | `import`, `from … import` (relative imports resolved; standard library external) |
| Java (`java`) | `.java` | Structural | classes, interfaces, enums, records, annotations, methods, constructors | `import` (types; `java.*` external) |
| Kotlin (`kotlin`) | `.kt` `.kts` | Structural | classes, data/sealed/enum classes, interfaces, objects, companion members, functions, extension functions, type aliases | `import` |
| Scala (`scala`) | `.scala` `.sc` | Structural | classes, traits, objects, enums, `def`, type aliases | `import` (incl. `{A, B}`) |
| Groovy / Gradle (`groovy`) | `.groovy` `.gradle`, `Jenkinsfile` | Structural | classes, traits, methods; top-level DSL blocks (`dependencies { }`) as sections | `import` |
| Go (`go`) | `.go` | Structural | structs, interfaces, type definitions, functions, methods (by receiver) | `import` (standard library external) |
| Rust (`rust`) | `.rs` | Structural | structs, enums, unions, traits, `impl` members, functions, type aliases, `mod { }`, `macro_rules!` | `use` trees (`crate::`, `self::`, `super::`), `mod x;`; `std` and crates external |
| PHP (`php`) | `.php` | Structural | classes, interfaces, traits, enums, functions, methods | `use` (types), `require`/`include` |
| Ruby (`ruby`) | `.rb` `.rake` `.gemspec`, `Gemfile`, `Rakefile`, … | Structural (`end` keywords) | modules, classes, methods (incl. `self.` and endless methods) | `require`, `require_relative` |
| Swift (`swift`) | `.swift` | Structural | classes, structs, enums, protocols, actors, extensions (members belong to the type), functions, initializers, type aliases | `import` (external) |
| C (`c`), C++ (`cpp`) | `.c` `.h`, `.cpp` `.cc` `.cxx` `.hpp` `.hh` `.hxx` | Structural | namespaces, classes, structs, unions, enums, `typedef`, functions, members, out-of-line definitions (`Foo::bar`) | `#include "…"` (local), `<…>` external |
| C# scripts (`csharp-script`) | `.csx` | Structural | classes, records, methods, top-level functions | `#load`, `#r "nuget: …"` |
| Shell (`shell`) | `.sh` `.bash` `.zsh` `.ksh`, extensionless scripts with a shebang | Structural | functions | `source`, `.` |
| PowerShell (`powershell`) | `.ps1` `.psm1` `.psd1` | Structural | functions, classes, methods, constructors, enums | dot-sourcing, `Import-Module`, `using module` |
| Lua (`lua`) | `.lua` | Structural | functions, table functions (`M.new`, `M:save`) | `require` |
| Perl (`perl`) | `.pl` `.pm` | Structural | packages, subs | `use`, `require` |
| GraphQL (`graphql`) | `.graphql` `.gql` | Structural | types, interfaces, enums, inputs, unions, scalars | — |
| Terraform / HCL (`terraform`) | `.tf` `.hcl` | Structural | `resource`, `data`, `module`, `variable`, `output`, … blocks as sections | — |
| Dockerfile (`dockerfile`) | `Dockerfile`, `Dockerfile.*`, `Containerfile`, `*.dockerfile` | Structural | build stages (`FROM … AS …`) as sections | base images (external) |
| Makefile (`makefile`) | `Makefile`, `GNUmakefile`, `*.mk` | Structural | targets | `include` |
| CMake (`cmake`) | `CMakeLists.txt`, `*.cmake` | Structural | `function`, `macro` | `include()` |
| Windows batch (`batch`) | `.bat` `.cmd` | Text | labels as sections | — |
| YAML (`yaml`), JSON (`json`), TOML (`toml`), INI/properties (`ini`) | `.yml` `.yaml`, `.json` `.jsonc`, `.toml`, `.ini` `.cfg` `.conf` `.properties` `.editorconfig` | Configuration | — | — |
| .env templates (`dotenv`) | `.env.example`, `.env.sample`, `.env.template`, `.env.dist` | Configuration | — | — |
| Markdown (`markdown`), text (`text`), HTML (`html`), SVG (`svg`), Mermaid (`mermaid`) | see [ARCHITECTURE.md](ARCHITECTURE.md) | documentation analyzers | sections, documented tables and relationships, diagrams, links | links |

Detection order: well-known file name (`Dockerfile`, `Makefile`, `CMakeLists.txt`, `Gemfile`, ...), then the extension, then —
for extensionless files in `scripts/`, `script/` and Git hook folders — the shebang (`#!/usr/bin/env python3`).

Plugins can add analyzers for further languages ([PLUGIN-SDK.md](PLUGIN-SDK.md)); Protocol Buffers (`.proto`) are the example
plugin (`samples/ContextIndex.Samples.ProtoAnalyzer`, [PLUGINS.md](PLUGINS.md)) and are not analyzed by a built-in analyzer. A plugin analyzer with a higher priority than
the built-in generic analyzer (50) supplies the title, sections and chunks of a file; entities and relations of all applicable
analyzers are merged.

## Keys and the graph

- A module-based file (TypeScript, JavaScript, Python, Go, Rust, Ruby, Lua, shell, ...) has a `library:{module id}` entity; its module
  id is the path with dots (`src/orders/service.ts` → `src.orders.service`). Index files stand for their directory (`index.ts`,
  `__init__.py`, `mod.rs`, Lua `init.lua`), Go files share the module of their directory (package), Rust paths start below `src/`,
  Perl and Ruby paths below `lib/`.
- Symbols are keyed with the file's module id (`type:src.orders.service.invoicecalculator`,
  `method:src.orders.service.invoicecalculator.totalof`), with the package or namespace statement for Java, Kotlin, Scala, Groovy,
  PHP and Perl (`type:com.acme.orders.orderservice`), or globally for C/C++, Ruby, Swift and GraphQL
  (`type:shop.model.order` from the namespaces).
- `imports` relations go from the file's library (or its document) to the imported module. Relative imports resolve exactly to
  the imported file; absolute module names (`app.models`, `github.com/acme/shop/internal/db`) are resolved by the linker by name
  suffix (`resolution: name`); standard libraries and third-party packages point to `package:{ecosystem}/{name}` keys (`npm`,
  `node`, `python`, `go`, `rust`, `swift`, `c`, `jvm`, `docker`, `nuget`) and count as *external*, not unresolved.
- `inherits` / `implements` relations go from a type to its base types by name and are resolved by the linker.

The file graph (`/graph/files`, MCP `get_file_dependencies`) shows these imports as file-level dependencies.

## Chunks

Code chunks follow declarations: every type, member and top-level function starts a segment together with the comments and
annotations directly above it, its heading path names the declaration (`OrderService > save`), small neighbours are merged up to the
chunk target size (*Settings → Chunk target characters*) and large bodies are split at blank lines, never beyond the maximum size.
Configuration chunks follow keys; entries larger than the target are split at their child keys.

## Secrets

Files that typically hold secrets are never indexed, whatever the extension settings or a folder's own extension list:
`.env` and `.env.*` (except the templates above), private keys and key stores (`.pem`, `.key`, `.p12`, `.pfx`, `.jks`,
`.keystore`, `.ppk`, ...), `id_rsa`-style SSH keys, `.npmrc`, `.pypirc`, `.netrc`, `.pgpass`, `.git-credentials`, `.htpasswd`,
`credentials.json`, `client_secret.json`, `local.settings.json`, Terraform state and variable files (`.tfstate`, `.tfvars`),
files under `.ssh/`, `.gnupg/`, `.aws/`, `.azure/`, `.kube/`, and configuration files named like secrets (`secrets.json`,
`app.secrets.yaml`). Configuration files such as `appsettings.json` or `compose.yaml` are indexed; keep credentials out of them
(environment variables, a secret store). The chat redacts secret-like values in passages it sends to a model ([CHAT.md](CHAT.md)).

## Re-analysis after an upgrade

Analyzer versions are part of every document's analyzer fingerprint. Files of the newly supported languages are analyzed on the
next run; files of the formats with dedicated analyzers (C#, SQL, Dart, Markdown, text, HTML/SVG, Mermaid) keep their fingerprint
and are not re-analyzed. See [UPGRADING.md](UPGRADING.md#language-support) for the settings change.

## Precise parsing (Tree-sitter)

Tree-sitter grammars would give exact syntax trees for some of these languages. The maintained .NET binding (`TreeSitter.DotNet`,
MIT, native assets for win-x64/arm64, linux-x64/arm64 and osx-x64/arm64) was evaluated: it is a 53 MB package, has no Kotlin, YAML,
PowerShell or Lua grammar, and ships Swift and TOML only for Windows. The structural analyzer therefore stays the default for all
listed languages; a Tree-sitter analyzer for the languages with complete native coverage (TypeScript/TSX, JavaScript, Python, Java,
Go, Rust, PHP, Ruby, C, C++, Scala, Bash) could be added later as a higher-priority analyzer or plugin without changing keys.

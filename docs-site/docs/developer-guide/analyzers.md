---
title: "Analyzers and languages"
description: "Which analyzer handles which file, the depth of each language, entity keys and imports, build manifests and sub-projects, chunks, secret files and re-analysis."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Every indexed file is turned into a document with chunks (retrieval units with exact line ranges), sections and, depending on the
language, entities (classes, functions, tables, ...) and relations (imports, inheritance, calls, ...). Which analyzer handles a
file depends on its name and extension; the document kind (`kind` filter of search, MCP and the API) is the language id below.

## Depth {#depth}

| Depth | Meaning |
|---|---|
| **Semantic** | Compiler-grade analysis: resolved types, members, calls, endpoints, EF Core mappings (C# with Roslyn), DDL, triggers and procedures (SQL), the Dart/Flutter parser. Facts are *verified*. |
| **Syntax (Tree-sitter)** | The Tree-sitter analyzer (`tree-sitter`: TypeScript/TSX, JavaScript, Vue and Svelte scripts, Python, Java, Go, Rust, PHP, Ruby, C, C++, Scala, shell, Haskell, Julia): a syntax tree gives exact declaration ranges (decorators, annotations, multi-line headers and type parameters, nested types), no declarations from comments, strings or local scopes, and `calls`/`uses` relations between declarations — within a file and, through the call graph analyzer (`tree-sitter-calls`), across the files of a source folder. Same keys, sections and chunks as the structural analyzer, which it falls back to per file ([Tree-sitter](#tree-sitter)). Facts as for the structural analyzer. |
| **Structural** | The generic code analyzer (`code`): a lexer masks comments and strings, per-language declaration patterns find types, functions, methods and constructors with their line ranges (braces, indentation or `end` keywords), imports become graph edges and chunks follow the declarations. It does not resolve types or calls; overloads share one key. Facts are *verified* in code folders (they are read from the source), *documented* in documentation folders. |
| **Configuration** | The configuration analyzer (`config`): key-path-aware chunks (`services > web > environment`) and sections for the top-level and second-level keys; no entities. |
| **Text** | Paragraph and heading chunks only. |

## Languages {#languages}

| Language (kind) | Files | Depth | Symbols | Imports → graph |
|---|---|---|---|---|
| C# (`csharp`) | `.cs` | Semantic (Roslyn) | types, members, calls, endpoints, EF Core | — (semantic references) |
| SQL (`sql`) | `.sql` | Semantic | tables, columns, keys, indexes, views, triggers, procedures, functions | reads/writes |
| Dart / Flutter (`dart`) | `.dart` | Semantic (Dart parser) | libraries, classes, widgets, mixins, members, REST clients | `import`/`export`/`part` |
| TypeScript (`typescript`) | `.ts` `.tsx` `.mts` `.cts` | Syntax (Tree-sitter) | classes, interfaces, enums, type aliases, namespaces, functions, arrow functions, methods, constructors; calls | `import`, `export … from`, `require()`, `import()` |
| JavaScript (`javascript`) | `.js` `.jsx` `.mjs` `.cjs` | Syntax (Tree-sitter) | as TypeScript, plus CommonJS functions (`exports.parse = function …`, `app.listen = function …`) | as TypeScript |
| Vue (`vue`), Svelte (`svelte`) | `.vue` `.svelte` | Syntax (Tree-sitter) | the `<script>` blocks parsed as TypeScript (`lang="ts"`) or JavaScript with the component's line numbers; template, script and style blocks as sections, the template as text; calls | as TypeScript |
| Python (`python`) | `.py` `.pyi` `.pyw` | Syntax (Tree-sitter) | classes, functions, methods, `__init__`; calls | `import`, `from … import` (relative imports resolved; standard library external) |
| Java (`java`) | `.java` | Syntax (Tree-sitter) | classes, interfaces, enums, records, annotations, methods, constructors; calls | `import` (types; `java.*` external) |
| Kotlin (`kotlin`) | `.kt` `.kts` | Structural | classes, data/sealed/enum classes, interfaces, objects, companion members, functions, extension functions (also with nested type parameters and receiver types), type aliases | `import` |
| Scala (`scala`) | `.scala` `.sc` | Syntax (Tree-sitter) | classes, case classes, traits, objects (sharing the key of their companion class), enums, `def`, type aliases; calls (also of parameterless methods) | `import` (incl. `{A, B => C}`, wildcards) |
| Groovy / Gradle (`groovy`) | `.groovy` `.gradle`, `Jenkinsfile` | Structural | classes, traits, methods; top-level DSL blocks (`dependencies { }`) as sections | `import` |
| Go (`go`) | `.go` | Syntax (Tree-sitter) | structs, interfaces, type definitions (also in `type ( … )` groups), functions, methods (by receiver); calls | `import` (standard library external) |
| Rust (`rust`) | `.rs` | Syntax (Tree-sitter) | structs, enums, unions, traits (supertraits), `impl` members (also over several header lines), functions, type aliases, `mod { }`, `macro_rules!`; calls | `use` trees (`crate::`, `self::`, `super::`), `mod x;`; `std` and crates external |
| PHP (`php`) | `.php` | Syntax (Tree-sitter) | classes, interfaces, traits, enums, functions, methods (also on the line of their type); calls | `use` (types), `require`/`include` |
| Ruby (`ruby`) | `.rb` `.rake` `.gemspec`, `Gemfile`, `Rakefile`, … | Syntax (Tree-sitter) | modules, classes, methods (incl. `self.`, setters, endless methods, `private def`); calls | `require`, `require_relative` |
| Swift (`swift`) | `.swift` | Structural | classes, structs, enums, protocols, actors, extensions (members belong to the type), functions, initializers, type aliases | `import` (external) |
| C (`c`), C++ (`cpp`) | `.c` `.h`, `.cpp` `.cc` `.cxx` `.hpp` `.hh` `.hxx` | Syntax (Tree-sitter; C headers with C++ declarations use the C++ grammar) | namespaces, classes, structs, unions, enums, `typedef`, templates, functions, members, conversion operators, out-of-line definitions (`Foo::bar`); calls | `#include "…"` (local), `<…>` external |
| C# scripts (`csharp-script`) | `.csx` | Structural | classes, records, methods, top-level functions | `#load`, `#r "nuget: …"` |
| Shell (`shell`) | `.sh` `.bash` `.zsh` `.ksh`, extensionless scripts with a shebang | Syntax (Tree-sitter; extensionless scripts structural) | functions; calls, also of functions of sourced scripts | `source`, `.` |
| Haskell (`haskell`) | `.hs` | Syntax (Tree-sitter) | data types, newtypes, type synonyms, type classes, instance methods (by type), functions with their signature and all equations; calls | `import` (lists, qualified aliases) |
| Julia (`julia`) | `.jl` | Syntax (Tree-sitter) | modules, structs, abstract types, functions and macros (also `f(x) = …`); calls | `using`, `import`, `include` |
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
| Build manifests (`msbuild`, `solution`, `gomod`, `maven`) | `.csproj` `.fsproj` `.vbproj` `.props` `.targets`, `.sln` `.slnx`, `go.mod` `go.work`, `pom.xml` | Configuration + build manifests | sub-projects (see below) | project and package dependencies |
| Markdown (`markdown`), text (`text`), HTML (`html`), SVG (`svg`), Mermaid (`mermaid`) | see [Architecture](./architecture.md#the-indexing-pipeline) | documentation analyzers | sections, documented tables and relationships, diagrams, links | links |

Detection order: well-known file name (`Dockerfile`, `Makefile`, `CMakeLists.txt`, `Gemfile`, ...), then the extension, then —
for extensionless files in `scripts/`, `script/` and Git hook folders — the shebang (`#!/usr/bin/env python3`).

Plugins can add analyzers for further languages; Protocol Buffers (`.proto`) are the example
plugin (`samples/ContextIndex.Samples.ProtoAnalyzer`, [Plugins](../administration/plugins.mdx)) and are not analyzed by a built-in analyzer. A plugin analyzer with a higher priority than
the built-in generic analyzer (50) supplies the title, sections and chunks of a file; entities and relations of all applicable
analyzers are merged.

## Keys and the graph {#keys-and-the-graph}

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
- `calls` (to functions, methods and constructors) and `uses` (instantiated types) relations of the Tree-sitter languages go from the
  calling declaration (or the file's library for file-level code) to the exact key of the target, the same relation kinds the C# analyzer
  writes, so impact analysis and `trace_dependencies` follow them. They are only written when the target exists, so they never show up
  as unresolved ([Tree-sitter](#tree-sitter)).

The file graph (`/graph/files`, MCP `get_file_dependencies`) shows these imports as file-level dependencies.

## Build manifests and project structure {#build-manifests-and-project-structure}

The build manifest analyzer (`manifests`, a corpus analyzer: it sees all manifests of a source folder at once) turns solutions,
project files and package manifests into **sub-projects** and their dependencies. It is deterministic: no build tool, package manager
or Gradle is run, nothing is downloaded, conditions are not evaluated (an unconditional value wins) and only simple `$(Property)` /
`${property}` references are substituted. Malformed files yield what is still recognizable and a warning.

| Ecosystem | Files | Extracted |
|---|---|---|
| .NET | `.sln` (text), `.slnx` (XML), `.csproj` `.fsproj` `.vbproj`, `Directory.Build.props`, `Directory.Packages.props` | solution → projects with solution folders; per project: SDK (Web, Worker, Razor, Aspire, ...), output type, target framework(s), assembly name, root namespace, `IsPackable`, test project (`IsTestProject`, test SDK/framework packages, `*.Tests` names), language; `ProjectReference` (exact, by path); `PackageReference` with versions from the item, `VersionOverride` or the nearest `Directory.Packages.props` (central package management); properties and unconditional package references inherited from the `Directory.Build.props` files above the project |
| npm / pnpm / yarn | `package.json`, `pnpm-workspace.yaml` | name, version, `workspaces` (globs, `!` exclusions) or the pnpm `packages` list; dependencies between workspace packages (`workspace:` protocol, `file:`/`link:` paths, or a dependency on a member's name); other dependencies as packages with version and scope (dev, peer, optional); type from `bin` (console), web frameworks (Next.js, Express, Nest, ...), Electron (desktop) |
| Dart / Flutter | `pubspec.yaml`, `melos.yaml` | name, version, description, pub `workspace:` members, Melos `packages` globs, `path:` dependencies, hosted/git dependencies; Flutter apps (`flutter` SDK and `publish_to: none`) |
| Go | `go.mod`, `go.work` | module path, Go version, `require` (with `// indirect`), local `replace` targets, `go.work` `use` directories |
| Rust | `Cargo.toml` | package, edition, workspace `members`/`exclude` globs, `path` and `workspace = true` dependencies (also renamed `package =` dependencies), `[dependencies.x]` tables, target-specific, dev and build dependencies |
| Java / Kotlin | `pom.xml`; `settings.gradle(.kts)`, `build.gradle(.kts)` | Maven: coordinates, packaging, `<modules>`, direct dependencies with scope, `${…}` properties; Gradle (regular expressions, best effort): `rootProject.name`, `include` (and `projectDir` overrides), `project(':x')` and type-safe `projects.x` dependencies, `group:artifact:version` dependencies, plugins (application, Android, Spring Boot) |
| Python | `pyproject.toml` | PEP 621 `[project]` (name, version, dependencies, optional dependencies, scripts), `[dependency-groups]`, Poetry (`[tool.poetry]` dependencies and groups, `path` dependencies), uv workspaces (`[tool.uv.workspace]`, `[tool.uv.sources]`); names compared PEP 503-normalized |

**Graph model.** Every sub-project, solution and workspace is an entity of the existing kind `module` (no new kind). Keys:
`module:{name}` for projects and packages (the project file name without extension, the npm/pub/crate/Python name, the Go module path,
the Maven artifactId, the last segment of the Gradle path); solutions and workspaces without an own package name are keyed by path,
`module:{source}/{manifest path}` (for example `module:repo/advanced-calculator.sln`); two units with the same name in one folder get their
directory appended (`module:app@samples/app`). Properties: `ecosystem` (`dotnet`, `npm`, `dart`, `go`, `rust`, `maven`, `gradle`,
`python`), `moduleType` (`solution`, `workspace`, `project`), `projectType` (`web`, `worker`, `console`, `desktop`, `app`, `apphost`,
`test`, `library`, `solution`, `workspace`), `directory` and `source` (every indexed file below the directory belongs to the sub-project;
the deepest one wins), `manifest`, `isTest`, `containerOnly` and per ecosystem `frameworks`, `sdk`, `outputType`, `assemblyName`,
`rootNamespace`, `isPackable`, `language`, `version`, `groupId`, `packaging`. Relations, all *verified* in code folders:

| Relation | From → to | Properties |
|---|---|---|
| `contains` | solution/workspace → sub-project | `folder` (solution folder) |
| `depends_on` | sub-project → sub-project | `via` (`ProjectReference`, `workspace`, `path`, `replace`, `project()`, `name`), `scope`, `version` |
| `references` | sub-project → `package:{nuget, npm, pub, go, rust, maven, python}/{name}` (external, never unresolved) | `version`, `versionSource` (`central`, `project`), `scope` |

`depends_on` is a dependency kind, so `trace_dependencies`, `analyze_impact` and the architecture map follow it; the sub-projects appear
as `module` components of the architecture map. MCP `get_project_structure`, the chat's structure tool and the *Structure* section of
the project page read these facts ([MCP tools](../mcp/tools.md), [AI chat](../user-guide/ai-chat.mdx)).

**Only structure is extracted.** Names, versions, paths and member lists are read; no other manifest value (properties such as API keys
or connection strings, npm scripts, `publishConfig`, repository credentials) becomes an entity or relation property. Package manager
configuration that can hold feed credentials (`nuget.config`, `.npmrc`, `.yarnrc`, `.pypirc`, `pip.conf`, Cargo `credentials.toml`,
Maven `settings-security.xml` and `.m2/`) is never indexed (see *Secrets*). The manifests themselves are indexed as configuration
files (key-path chunks; XML files by element) and can be searched like other files; the chat redacts secret-like values in them.

**Limits.** Monorepo members below an excluded folder are not seen. Workspaces in `packages/*` (npm, pnpm, Yarn, Lerna, Turborepo,
Melos) are indexed: the default exclusion `**/packages/*.[0-9]*.[0-9]*/` only hides the package folders of the legacy NuGet
`packages/` folder (`packages/Newtonsoft.Json.13.0.1/`, named `<Id>.<Version>`); a NuGet folder restored with `-ExcludeVersion`
(`packages/Newtonsoft.Json/`) needs an exclusion of its own. Gradle logic beyond the recognized patterns (version catalogs, convention plugins, `buildSrc`),
MSBuild conditions, imports other than `Directory.*.props`, and entry points that only the code shows (a Rust `src/main.rs`, a Go
`package main`) are not covered; `get_project_structure` adds *inferred* entry points from `main` functions and `Program` classes inside a
sub-project.

## Chunks {#chunks}

Code chunks follow declarations (from the syntax tree for the Tree-sitter languages): every type, member and top-level function starts a segment together with the comments and
annotations directly above it, its heading path names the declaration (`OrderService > save`), small neighbours are merged up to the
chunk target size (*Settings → Chunk target characters*) and large bodies are split at blank lines, never beyond the maximum size.
Configuration chunks follow keys; entries larger than the target are split at their child keys.

## Secrets {#secrets}

Files that typically hold secrets are never indexed, whatever the extension settings or a folder's own extension list:
`.env` and `.env.*` (except the templates above), private keys and key stores (`.pem`, `.key`, `.p12`, `.pfx`, `.jks`,
`.keystore`, `.ppk`, ...), `id_rsa`-style SSH keys, `.npmrc`, `.pypirc`, `.netrc`, `.pgpass`, `.git-credentials`, `.htpasswd`,
`credentials.json`, `client_secret.json`, `local.settings.json`, `nuget.config`, `.yarnrc`, `pip.conf`, `credentials.toml`,
`settings-security.xml`, Terraform state and variable files (`.tfstate`, `.tfvars`),
files under `.ssh/`, `.gnupg/`, `.aws/`, `.azure/`, `.kube/`, `.m2/`, and configuration files named like secrets (`secrets.json`,
`app.secrets.yaml`). Configuration files such as `appsettings.json` or `compose.yaml` are indexed; keep credentials out of them
(environment variables, a secret store). The chat redacts secret-like values in passages it sends to a model ([AI chat](../user-guide/ai-chat.mdx)).

## Re-analysis after an upgrade {#re-analysis-after-an-upgrade}

Analyzer versions are part of every document's analyzer fingerprint. Files of the newly supported languages are analyzed on the
next run; files of the formats with dedicated analyzers (C#, SQL, Dart, Markdown, text, HTML/SVG, Mermaid) keep their fingerprint
and are not re-analyzed. The version with the Tree-sitter analyzer re-analyzes the TypeScript, JavaScript, Python, Java and Go files once
(their analyzers changed from `code` to `tree-sitter` and `tree-sitter-calls`); all other files keep their fingerprint. The version with
Tree-sitter for all languages (`tree-sitter` and `tree-sitter-calls` 1.1.0, `code` 1.1.0) re-analyzes every code file once, also those of
the languages that stay structural; configuration, documentation, C#, SQL and Dart files keep their fingerprint. Turning the
analyzer off (`CONTEXTINDEX_TREE_SITTER=0`) or a platform without the native library re-analyzes these files structurally, again once. The build manifest analyzer applies only to manifest files: after the upgrade the next run analyzes the
`package.json`, `Cargo.toml`, `pyproject.toml`, `pubspec.yaml` and Gradle files once more and adds the new manifest files (`.sln`,
`.csproj`, `.props`, `go.mod`, `pom.xml`); every other file keeps its fingerprint. The settings change of such an upgrade is described in [Upgrading](../installation/upgrading.md).

## Tree-sitter {#tree-sitter}

TypeScript/TSX, JavaScript (with JSX), the `<script>` blocks of Vue and Svelte components, Python, Java, Go, Rust, PHP, Ruby, C, C++,
Scala, shell scripts, Haskell and Julia are analyzed with [Tree-sitter](https://tree-sitter.github.io/) syntax trees (analyzer
`tree-sitter`, priority 60, above the structural analyzer). It uses **TreeSitter.DotNet 1.3.0** (MIT): the .NET binding with the native
Tree-sitter runtime 0.26.3 and prebuilt grammars for win-x64/arm64, linux-x64/arm64 and osx-x64/arm64. Other .NET bindings were not
suitable: forks without public sources, per-language packages last updated in 2023, or a 464 MB native library per platform with all
grammars linked in. Only the runtime and the fifteen grammars the analyzer loads (`typescript`, `tsx`, `javascript`, `python`, `java`,
`go`, `rust`, `php`, `ruby`, `c`, `cpp`, `scala`, `bash`, `haskell`, `julia`) are shipped, and only the target platform's copies
(`Directory.Build.targets`, checked by `scripts/release/check-cli-tool-packages.py`).

*Administration → Plugins → Supported languages* shows for every language the level that applies on the machine — *Compiler
(Roslyn/ScriptDom)*, *Language parser* (Dart), *Syntax (Tree-sitter)*, *Structural*, *Configuration* or *Text* — with the analyzers, the
grammars and what is extracted (declarations, imports, calls, calls between files), and whether the Tree-sitter runtime is active. A
Tree-sitter language whose grammar did not load, or all of them with the switch set, shows *Structural* with the reason (for example
`tree-sitter-rust: DllNotFoundException: …` or `CONTEXTINDEX_TREE_SITTER=0`).

**Keys stay the same.** The syntax tree is turned into the structural analyzer's declaration model and built by the same code, so
entity keys, kinds, sections, chunk rules and import relations follow the scheme above; search, graph, MCP and existing links keep
working. What changes:

- **Exact ranges**: multi-line decorators and annotations belong to their declaration; a TypeScript class with multi-line type
  parameters (`class Hono<E extends Env = Env, S extends Schema = {}> {`) keeps its members (the `{}` ended it for the line patterns); a
  Go method returning `<-chan struct{}` keeps its body; a Python function with a docstring argument at column 0 ends where it ends.
- **No false declarations**: functions, types and classes declared inside function bodies or callbacks (`describe(() => { function
  setup() {} })`) are local and no entities; nothing in comments or strings; names that are keywords elsewhere (`func function()` in Go)
  are found.
- **More declarations**: Go type definitions in `type ( … )` groups, JavaScript CommonJS functions (`exports.parse = function …`,
  `app.listen = function listen() …`, keyed `function:{module}.app.listen`), Rust `default` methods and impl blocks whose header spans
  several lines, PHP methods on the line of their interface or trait, Ruby setters (`def total=`) and `private def`, C++ template
  specializations (keyed like their template) and conversion operators, Haskell instance methods, Julia short functions (`f(x) = …`).
- **Components**: the script blocks of a Vue or Svelte component are parsed as TypeScript (`lang="ts"`/`"tsx"`) or JavaScript; the other
  lines are blank for the parser, so line numbers are the component's, and template, script and style stay sections and chunks (the
  template as text). Imports between components and modules (`import Row from './Row.vue'`) resolve both ways.
- **Language specifics of the call resolution**: implicit `this` for Java, Scala, Ruby and C++ (unqualified calls are methods of the
  enclosing and base types first); `self`, `Self::`, `$this->`, `@field`, `self::`/`static::`/`parent::`; module and namespace paths
  (`util::run()`, `shop::model::helper()`, `Shop::Order.build`, `M.lookup`, `Base.show`); the type of a member declared outside its type
  (Go receivers, Rust impl blocks, out-of-line C++ members); names of wildcard imports (Python `from x import *`, Rust `use a::*`, Scala
  `import a._`, Haskell imports without a list, Julia `using`/`include`, shell `source`); a constructor defined out of line in the file
  while its type is declared in a header.
- **Calls**: `calls` and `uses` relations (as written by the C# analyzer). Within a file the file analysis resolves them; across the files
  of a source folder the corpus analyzer `tree-sitter-calls` does (it sees every file, so it writes a relation only when the target
  exists: no unresolved relations). Resolved are calls of functions of the module/package, of names bound by imports (also through
  re-exports in `__init__.py`, `index.ts` and `export { a as b }`), methods of `this`/`self`, of parameters, fields and variables with a
  declared or constructed type (Java and TypeScript types, Python annotations and `self.x = Repo(...)`, Go receivers, struct fields and
  composite literals), inherited methods along resolved base types, functions of imported modules (`render.JSON()`, `utils.slug()`), and
  `this.x()` inside CommonJS object functions. Calls into packages outside the folder (npm, PyPI, the JDK, Go modules) and dynamic
  dispatch are not resolved. The call graph reuses the syntax of the files analyzed in the same run; after a change it parses the
  folder's other files of these languages again (about 1 ms per file).

**Fallback.** The analyzer claims a file only when the native runtime and the file's grammar load on the machine. On a platform without
them (for example linux-musl, win-x86), when a native file is missing or broken, or with the environment variable
`CONTEXTINDEX_TREE_SITTER=0` (also `false`, `off`, `no`), every file is analyzed by the structural analyzer exactly as before. Per file
the structural analyzer is used, with an informational diagnostic, when the file is larger than 2,000,000 characters, the parser
fails, or syntax errors hide a declaration the structural analyzer finds (another dialect such as Flow or Python 2, or a grammar gap:
the TypeScript grammar does not accept generic call signatures without a semicolon in an interface). A declaration that error recovery
cut short gets the structural end line. In C and C++ a syntax error counts for its whole enclosing node, because macros change the
meaning of what follows (`FMT_BEGIN_NAMESPACE namespace detail {` reads as a function named `namespace`): such files are analyzed
structurally. A file that fell back is not parsed again by the call graph of the same run.

**Measured (first version, five languages)** on the example projects of the documentation (FastAPI, Gin, Spring PetClinic) and two JavaScript/TypeScript projects (Hono,
Express); all files of the five languages, the structural analyzer before, the Tree-sitter analyzers after:

| Project (files) | Declarations before → after | Ranges corrected | Calls/uses after (all resolved) | Keyword search |
|---|---|---|---|---|
| FastAPI, Python (1,233) | 6,017 → 6,019 | 854 (multi-line decorators, docstring arguments) | 1,288 in files, 4,666 across files | 2 of 9 queries better, none worse |
| Gin, Go (98) | 1,473 → 1,474 | 1 (`Done() <-chan struct{}`) | 1,055 in files, 1,122 across files | 9 queries unchanged |
| Spring PetClinic, Java (50) | 241 → 242 | 5 (annotations) | 38 in files, 257 across files | 7 queries unchanged |
| Hono, TypeScript (433 + 1 JS) | 1,884 → 1,593: 430 local functions and types no longer at file level, 139 members found (2 files fall back) | 46 | 1,007 in files, 1,054 across files | 2 of 10 queries better (a method chunk from rank 11 to 1), none worse |
| Express, JavaScript (142) | 79 → 126: 71 CommonJS functions found, 24 local functions dropped | 0 | 318 in files, 20 across files | 1 of 7 queries better, 1 worse (`lib/view.js` from rank 1 to 2, behind the `app.render` chunk that looks views up) |

No import relation changed. Chunks of FastAPI, Gin and PetClinic keep their number and size; Hono has 14 % fewer, larger chunks (mean
822 → 959 characters, 95th percentile 2,312 → 2,332) because local functions no longer start chunks, Express 6 % more (the CommonJS
functions start chunks). Fewer chunks are headed only by the file name (Hono 32 % → 23 %, Express 37 % → 31 %, FastAPI 21 % → 19 %):
the chunks of the corrected declarations carry their declaration path. Search ran in keyword mode (file rank of the expected file, and
the rank of the chunk containing a given declaration). A sample of 30 relations checked against the source lines was correct throughout.

**Cost (first version, six grammars).** Analysis takes about 0.5 ms more per file (parse 6 to 10 MB/s, plus the call graph); a full CLI index of these
projects (keyword only, without embeddings; best of three runs on a busy machine) took 20.1 → 20.7 s for FastAPI with its documentation,
5.0 → 6.0 s for Hono, 1.8 → 2.5 s for Gin and 1.5 → 1.8 s for PetClinic (Express within the noise); the call graph phase takes 0.1 to
0.3 s of it. The peak working set of the CLI grew by 8 to 26 MB (to 178 to 257 MB). Release archives grow per platform by about 9 to 10 MB unpacked (the runtime and
grammars in `web/` and `cli/`) and 1.1 to 1.9 MB packed (win-x64 zip 197.0 MB, +1.86 MB measured); the RID-specific CLI tool packages by
4.6 to 5.1 MB installed and 0.6 to 1.0 MB packed. The full package would have been about 70 MB per platform.

**All languages (version 1.1.0).** Every programming language whose grammar the binding ships for all six platforms was measured on a
real public project (shallow clone; all files of the language; the structural analyzer before, Tree-sitter after; declarations without
the per-file `library` entities; "in files" are the file analyzer's `calls`/`uses`, "across files" the call graph's; index time is the
best of three CLI runs of the whole project, keyword only, on a busy machine, so differences under a second are noise):

| Language | Project (files) | Decision | Declarations before → after | Ranges corrected | Calls/uses in files, across files | Fallback files | Index time off → on |
|---|---|---|---|---|---|---|---|
| Rust | ripgrep (105) | Tree-sitter | 3,433 → 3,501: 84 found (`default` methods, impl blocks with `where` clauses), 16 false ones gone (declarations in strings) | 47 | 3,158 / 546 | 0 | 5.9 → 5.9 s |
| PHP | Slim (125) | Tree-sitter | 863 → 863 (same keys) | 0 | 164 / 1,380 | 0 | 2.4 → 3.6 s |
| Ruby | Rack (98) | Tree-sitter | 946 → 957: 243 found, 232 wrong ones gone (a setter `def x=` ended its class for the line patterns) | 24 | 1,091 / 506 | 0 | 3.8 → 4.0 s |
| C | jq (49) | Tree-sitter | 1,057 → 1,059: return types on their own line, the definition instead of the prototype | 16 | 751 / 269 | 8 (macros) | 4.6 → 5.9 s |
| C++ | \{fmt\} (48 + 27 headers) | Tree-sitter | 3,040 → 3,054: template specializations and their members, `operator bool` | 23 | 378 / 54 | 24 (macro-heavy headers) | 6.4 → 12.8 s¹ |
| Scala | os-lib (61) | Tree-sitter | 688 → 673: local `def`s and methods of anonymous classes no longer members | 46 | 287 / 120 | 0 | 3.0 → 2.8 s |
| Shell | bats-core (54) | Tree-sitter | 147 → 147 | 0 | 67 / 0 | 0 | 2.9 → 3.9 s |
| Vue | VitePress (76 `.vue`) | Tree-sitter | 56 → 57 | 0 | 39 / 51 into the TypeScript modules | 0 | 13.6 → 11.5 s |
| Svelte | shadcn-svelte (2,154 `.svelte` + 1,192 TS/JS) | Tree-sitter | 1,588 → 1,570: local closures dropped | 77 | 1,417 / 416 | 0 | 65.3 → 66.4 s |
| Haskell | Hakyll (81) | Tree-sitter (new language) | not indexed → 672 (the structural fallback profile finds 558) | 542 (a function spans its signature and all equations) | 270 / 403 | 0 | — |
| Julia | DataFrames.jl (73) | Tree-sitter (new language) | not indexed → 734 (the fallback profile finds 399) | 107 | 2,802 / 822 | 0 | — |

¹ Before the call graph skipped files that had fallen back in the same run (their second parse took 1.2 s of it).

Keyword search ranks (the rank of the chunk containing a given declaration and of the expected file, 16 queries on ripgrep, Rack, jq,
os-lib and VitePress) did not change. A check of 30 sampled call relations per project (15 for VitePress) found the target named on
the source line in every case; hand checks of receiver types (Rust `self.wtr.get_mut()` through `RefCell<CounterWriter<W>>`, PHP
`$this->billing->charge()`, C++ `o->total()` of `auto o = new Order()`) were right. Analysis takes about 2 to 6 times as long as the
structural analysis (0.3 to 1.8 s for these projects, Julia the slowest at 30 µs per line), the call graph 0.01 to 0.3 s; the index
databases grew by 0 to 15 % (the new relations). Releases grow by the nine grammars: 21 to 22 MB unpacked per copy (web and CLI: about
42 to 44 MB per archive) and 2.0 to 2.5 MB packed per copy (about 4 to 5 MB per archive; win-x64 the largest); the RID-specific CLI tool
packages by 21 to 22 MB installed and 2.0 to 2.5 MB packed. Per grammar on linux-x64: C++ 5.2 MB, Scala 3.9 MB, Haskell 3.7 MB, Julia
2.5 MB, Ruby 2.0 MB, Bash 1.3 MB, Rust 1.1 MB, PHP 1.1 MB, C 0.6 MB.

**Languages that stay as they are**, and why:

| Language or format | Grammar in the binding | Decision |
|---|---|---|
| C# | all platforms | Roslyn (semantic model, types resolved) is far more exact; unchanged. |
| SQL | none | ScriptDom (T-SQL) and the generic SQL parser; unchanged. |
| Dart | none | The dedicated Dart parser; unchanged. |
| Swift, TOML | Windows only | Structural (Swift) and configuration (TOML) on every platform, so that features are the same everywhere. No package on nuget.org ships a Swift or TOML grammar for all six platforms that could be checked (the alternatives are a 464 MB all-in-one native library or unofficial builds), and a grammar built against another runtime cannot be mixed in safely. |
| OCaml | not for macOS | Not a recognized language; would be platform-dependent. |
| Kotlin, PowerShell, Lua, Perl, Groovy, YAML, … | none | Structural or configuration analyzer. Spot checks on real code (square/kotlinpoet, Alamofire, lualine.nvim, posh-git) found Kotlin misses — nested type parameters and receiver types (`fun <reified T : Enum<T>> Collection<T>.f()`, `Map<String, Set<T>>.g()`), annotations with nested arguments or over several lines, backtick class names — which the structural analyzer (1.1.0) now finds (15 → 10 of 2,702 declaration lines without an entity in kotlinpoet, the remaining ones local); Swift, Lua and PowerShell missed nothing but overloads (one key by design) and local functions. |
| JSON, HTML, CSS | all platforms | No gain: JSON is chunked by key path from a full parser already, HTML/SVG by AngleSharp (a complete HTML5 parser that also reads the diagrams), and CSS is not indexed (selectors carry little for search and the graph). |
| Embedded templates (ERB/EJS), JSDoc, Razor | all platforms | Not indexed as languages (`.erb`, `.ejs`, `.cshtml`, `.razor`); JSDoc lives inside JavaScript comments, which are part of the chunks. |
| Agda | all platforms | Not added: a proof assistant, mostly literate files (`.lagda.md`) that are already indexed as Markdown. |
| Verilog/SystemVerilog | all platforms | Not added: hardware description, and `.v` is also Coq's extension, so files cannot be told apart by name. |
| CodeQL (QL) | all platforms | Not added: a query language for one tool, rarely part of application repositories. |


## Where the code is {#where-the-code-is}

| Analyzer | Id | Priority | Code |
|---|---|---|---|
| C# file analyzer (syntax) and C# corpus analyzer (Roslyn, incremental) | `csharp-syntax`, `csharp-roslyn` | 100 (file) | `src/ContextIndex.Analyzers/CSharp` |
| SQL files and SQL fragments in documentation | `sql`, `sql-fragment` | 100 | `src/ContextIndex.Analyzers/Sql` |
| Dart / Flutter | `dart` | 100 | `src/ContextIndex.Analyzers/Dart` |
| Markdown | `markdown` | 100 | `src/ContextIndex.Analyzers/Markdown` |
| HTML / SVG and HTML fragments | `html`, `html-fragment` | 100 | `src/ContextIndex.Analyzers/Html` |
| Mermaid files and the Mermaid diagram parser | `mermaid-file` | 100 | `src/ContextIndex.Analyzers/Mermaid` |
| Tree-sitter (TypeScript/TSX, JavaScript, Vue, Svelte, Python, Java, Go, Rust, PHP, Ruby, C, C++, Scala, shell, Haskell, Julia) and its call graph | `tree-sitter`, `tree-sitter-calls` | 60 (file) | `src/ContextIndex.Analyzers/Code/TreeSitter` |
| Structural code analyzer | `code` | 50 | `src/ContextIndex.Analyzers/Code/GenericCodeAnalyzer.cs` |
| Configuration | `config` | 50 | `src/ContextIndex.Analyzers/Code/ConfigFileAnalyzer.cs` |
| Build manifests (corpus) | `manifests` | – | `src/ContextIndex.Analyzers/Manifests` |
| Plain text | `text` | 10 | `src/ContextIndex.Analyzers/Text` |

`BuiltInAnalyzers` (`src/ContextIndex.Analyzers/BuiltInAnalyzers.cs`) lists the built-in content, corpus and fragment analyzers and
diagram parsers; the hosts register them like plugins, through the `AnalyzerRegistry` of the indexing module. When you change an
analyzer, raise its `Version` so existing documents are analyzed again, keep entity keys stable, and add tests with exact line numbers
and certainty in `tests/ContextIndex.UnitTests/Analyzers` ([Tests](./testing.md)).

## Target a linked project from a plugin {#linked-project-targets}

With plugin API 1.7, set `ExtractedRelation.TargetProjectId` to the ID of a project directly linked from the emitting project. Declare `pluginApiMinorVersion: 7` in the plugin manifest. The host resolves `ToKey` as an exact key in that project, even when the emitting project defines the same key. If the key does not exist there, the host does not create the relation (see [Relations to a missing key are dropped](#dropped-relations)). The host skips a relation with an invalid or unlinked project ID and records a warning in the indexing run. Leave `TargetProjectId` unset to use the default resolution rules. Cross-project results require read access to both projects.

## Check keys in a linked project {#linked-project-key-lookup}

With plugin API 1.8, an analyzer can ask whether keys exist in a project linked from the project it analyses, before it emits a relation. Declare `pluginApiMinorVersion: 8` in the plugin manifest and call `LookupKeysAsync` on `context.LinkedProjects`, which both `AnalysisContext` and `CorpusContext` offer. One call takes a list of up to 1,000 keys, so do not call it once per key. For every distinct key the answer says whether it exists and, if it does, its entity kind.

The check is read-only and strictly limited to the project being analysed. Only a project that it links to is read. For any other project ID, whether the project exists or not, the answer is `Linked = false` without keys, so a plugin cannot probe other projects. The link is the only permission needed.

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

## Relations to a missing key are dropped {#dropped-relations}

The host does not rely on the plugin to check. When an analyzer sets `TargetProjectId` and the key does not exist in that project, the host does not create the relation. It counts these relations in the indexing run summary (for example `1 relations dropped: target missing in linked project`), records a warning for each analyzer in the diagnostics of the run (stage `link`) and logs the analyzer ID. A dropped relation is not an unresolved reference: it appears nowhere, neither in the graph and the relationship lists nor in the count of unresolved relations.

The host keeps the dropped relation as an inactive record and checks it again at every link run, like all relations. If the linked project is indexed later and now has the key, the relation appears. If the key disappears from the linked project after the relation existed, the run of the linked project drops it, and the next run of the project that links to it reports the count. A full rebuild analyses the files again.

## Read the links of the project {#project-links}

With plugin API 1.8, `context.LinkedProjects.Links` lists the links of the project being analysed. Each entry has the ID of the other project, the kind (`DependsOn`, `SharesDatabase` or `Related`) and the direction: `Outgoing` when the analysed project links to the other project, `Incoming` when the other project links to it. The list is a snapshot from the start of the run and never contains links between other projects. Plugin pages get the same information for the current project ([Plugin pages](../administration/plugin-ui.mdx#project-links)).

## Related pages {#related-pages}

- [Architecture: the indexing pipeline](./architecture.md#the-indexing-pipeline)
- [MCP tool reference](../mcp/tools.md)
- [Search](../user-guide/search.mdx)

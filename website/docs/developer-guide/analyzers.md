---
title: "Analyzers and languages"
description: "Which analyzer handles which file, the depth of each language, entity keys and imports, build manifests and sub-projects, chunks, secret files and re-analysis."
---

Every indexed file is turned into a document with chunks (retrieval units with exact line ranges), sections and, depending on the
language, entities (classes, functions, tables, ...) and relations (imports, inheritance, calls, ...). Which analyzer handles a
file depends on its name and extension; the document kind (`kind` filter of search, MCP and the API) is the language id below.

## Depth {#depth}

| Depth | Meaning |
|---|---|
| **Semantic** | Compiler-grade analysis: resolved types, members, calls, endpoints, EF Core mappings (C# with Roslyn), DDL, triggers and procedures (SQL), the Dart/Flutter parser. Facts are *verified*. |
| **Structural** | The generic code analyzer (`code`): a lexer masks comments and strings, per-language declaration patterns find types, functions, methods and constructors with their line ranges (braces, indentation or `end` keywords), imports become graph edges and chunks follow the declarations. It does not resolve types or calls; overloads share one key. Facts are *verified* in code folders (they are read from the source), *documented* in documentation folders. |
| **Configuration** | The configuration analyzer (`config`): key-path-aware chunks (`services > web > environment`) and sections for the top-level and second-level keys; no entities. |
| **Text** | Paragraph and heading chunks only. |

## Languages {#languages}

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
| Build manifests (`msbuild`, `solution`, `gomod`, `maven`) | `.csproj` `.fsproj` `.vbproj` `.props` `.targets`, `.sln` `.slnx`, `go.mod` `go.work`, `pom.xml` | Configuration + build manifests | sub-projects (see below) | project and package dependencies |
| Markdown (`markdown`), text (`text`), HTML (`html`), SVG (`svg`), Mermaid (`mermaid`) | see [Architecture](./architecture.md#the-indexing-pipeline) | documentation analyzers | sections, documented tables and relationships, diagrams, links | links |

Detection order: well-known file name (`Dockerfile`, `Makefile`, `CMakeLists.txt`, `Gemfile`, ...), then the extension, then —
for extensionless files in `scripts/`, `script/` and Git hook folders — the shebang (`#!/usr/bin/env python3`).

Plugins can add analyzers for further languages ([Plugin SDK](./plugin-sdk.md)); Protocol Buffers (`.proto`) are the example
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

Code chunks follow declarations: every type, member and top-level function starts a segment together with the comments and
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
and are not re-analyzed. The build manifest analyzer applies only to manifest files: after the upgrade the next run analyzes the
`package.json`, `Cargo.toml`, `pyproject.toml`, `pubspec.yaml` and Gradle files once more and adds the new manifest files (`.sln`,
`.csproj`, `.props`, `go.mod`, `pom.xml`); every other file keeps its fingerprint. The settings change of such an upgrade is described in [Upgrading](../installation/upgrading.md).

## Precise parsing (Tree-sitter) {#precise-parsing-tree-sitter}

Tree-sitter grammars would give exact syntax trees for some of these languages. The maintained .NET binding (`TreeSitter.DotNet`,
MIT, native assets for win-x64/arm64, linux-x64/arm64 and osx-x64/arm64) was evaluated: it is a 53 MB package, has no Kotlin, YAML,
PowerShell or Lua grammar, and ships Swift and TOML only for Windows. The structural analyzer therefore stays the default for all
listed languages; a Tree-sitter analyzer for the languages with complete native coverage (TypeScript/TSX, JavaScript, Python, Java,
Go, Rust, PHP, Ruby, C, C++, Scala, Bash) could be added later as a higher-priority analyzer or plugin without changing keys.

## Where the code is {#where-the-code-is}

| Analyzer | Id | Priority | Code |
|---|---|---|---|
| C# file analyzer (syntax) and C# corpus analyzer (Roslyn, incremental) | `csharp-syntax`, `csharp-roslyn` | 100 (file) | `src/ContextIndex.Analyzers/CSharp` |
| SQL files and SQL fragments in documentation | `sql`, `sql-fragment` | 100 | `src/ContextIndex.Analyzers/Sql` |
| Dart / Flutter | `dart` | 100 | `src/ContextIndex.Analyzers/Dart` |
| Markdown | `markdown` | 100 | `src/ContextIndex.Analyzers/Markdown` |
| HTML / SVG and HTML fragments | `html`, `html-fragment` | 100 | `src/ContextIndex.Analyzers/Html` |
| Mermaid files and the Mermaid diagram parser | `mermaid-file` | 100 | `src/ContextIndex.Analyzers/Mermaid` |
| Structural code analyzer | `code` | 50 | `src/ContextIndex.Analyzers/Code/GenericCodeAnalyzer.cs` |
| Configuration | `config` | 50 | `src/ContextIndex.Analyzers/Code/ConfigFileAnalyzer.cs` |
| Build manifests (corpus) | `manifests` | – | `src/ContextIndex.Analyzers/Manifests` |
| Plain text | `text` | 10 | `src/ContextIndex.Analyzers/Text` |

`BuiltInAnalyzers` (`src/ContextIndex.Analyzers/BuiltInAnalyzers.cs`) lists the built-in content, corpus and fragment analyzers and
diagram parsers; the hosts register them like plugins, through the `AnalyzerRegistry` of the indexing module. When you change an
analyzer, raise its `Version` so existing documents are analyzed again, keep entity keys stable, and add tests with exact line numbers
and certainty in `tests/ContextIndex.UnitTests/Analyzers` ([Tests](./testing.md)).

## Related pages {#related-pages}

- [Architecture: the indexing pipeline](./architecture.md#the-indexing-pipeline)
- [Plugin SDK](./plugin-sdk.md): analyzers for further languages
- [MCP tool reference](../mcp/tools.md)
- [Search](../user-guide/search.mdx)

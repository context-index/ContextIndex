---
title: "Analyseurs et langages"
description: "Quel analyseur traite quel fichier, la profondeur d'analyse de chaque langage, les clés des entités et les imports, les manifestes de compilation et les sous-projets, les fragments, les fichiers secrets et la réanalyse."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Chaque fichier indexé devient un document contenant des fragments (unités de recherche avec des plages de lignes exactes), des sections et, selon le
langage, des entités (classes, fonctions, tables, ...) et des relations (imports, héritage, appels, ...). L'analyseur qui traite un
fichier dépend de son nom et de son extension ; le type de document (filtre `kind` de la recherche, de MCP et de l'API) correspond à l'identifiant de langage ci-dessous.

## Profondeur {#depth}

| Profondeur | Signification |
|---|---|
| **Sémantique** | Analyse de niveau compilateur : types, membres, appels, points de terminaison et mappages EF Core résolus (C# avec Roslyn), DDL, déclencheurs et procédures (SQL), parseur Dart/Flutter. Les faits sont *vérifiés*. |
| **Syntaxique (Tree-sitter)** | L'analyseur Tree-sitter (`tree-sitter` : TypeScript/TSX, JavaScript, scripts Vue et Svelte, Python, Java, Go, Rust, PHP, Ruby, C, C++, Scala, shell, Haskell, Julia) : un arbre syntaxique fournit les plages exactes des déclarations (décorateurs, annotations, en-têtes sur plusieurs lignes et paramètres de type, types imbriqués), sans extraire de déclarations des commentaires, des chaînes ou des portées locales, ainsi que des relations `calls`/`uses` entre déclarations — au sein d'un fichier et, grâce à l'analyseur de graphe d'appels (`tree-sitter-calls`), entre les fichiers d'un dossier source. Les clés, sections et fragments sont les mêmes que ceux de l'analyseur structurel, utilisé en repli pour chaque fichier ([Tree-sitter](#tree-sitter)). Les faits sont traités comme pour l'analyseur structurel. |
| **Structurelle** | L'analyseur de code générique (`code`) : un analyseur lexical masque les commentaires et les chaînes, des motifs de déclaration propres à chaque langage repèrent les types, fonctions, méthodes et constructeurs avec leurs plages de lignes (accolades, indentation ou mots-clés `end`), les imports deviennent des arêtes du graphe et les fragments suivent les déclarations. Il ne résout ni les types ni les appels ; les surcouches partagent une même clé. Les faits sont *vérifiés* dans les dossiers de code (ils sont lus dans le code source), *documentés* dans les dossiers de documentation. |
| **Configuration** | L'analyseur de configuration (`config`) : des fragments tenant compte du chemin des clés (`services > web > environment`) et des sections pour les clés de premier et de deuxième niveau ; aucune entité. |
| **Texte** | Uniquement des fragments de paragraphes et de titres. |

## Langages {#languages}

| Langage (type) | Fichiers | Profondeur | Symboles | Imports → graphe |
|---|---|---|---|---|
| C# (`csharp`) | `.cs` | Sémantique (Roslyn) | types, membres, appels, points de terminaison, EF Core | — (références sémantiques) |
| SQL (`sql`) | `.sql` | Sémantique | tables, colonnes, clés, index, vues, déclencheurs, procédures, fonctions | lectures/écritures |
| Dart / Flutter (`dart`) | `.dart` | Sémantique (parseur Dart) | bibliothèques, classes, widgets, mixins, membres, clients REST | `import`/`export`/`part` |
| TypeScript (`typescript`) | `.ts` `.tsx` `.mts` `.cts` | Syntaxique (Tree-sitter) | classes, interfaces, énumérations, alias de types, espaces de noms, fonctions, fonctions fléchées, méthodes, constructeurs ; appels | `import`, `export … from`, `require()`, `import()` |
| JavaScript (`javascript`) | `.js` `.jsx` `.mjs` `.cjs` | Syntaxique (Tree-sitter) | comme TypeScript, avec en plus les fonctions CommonJS (`exports.parse = function …`, `app.listen = function …`) | comme TypeScript |
| Vue (`vue`), Svelte (`svelte`) | `.vue` `.svelte` | Syntaxique (Tree-sitter) | les blocs `<script>` analysés comme du TypeScript (`lang="ts"`) ou du JavaScript avec les numéros de ligne du composant ; les blocs de template, de script et de style comme sections, le template comme texte ; appels | comme TypeScript |
| Python (`python`) | `.py` `.pyi` `.pyw` | Syntaxique (Tree-sitter) | classes, fonctions, méthodes, `__init__` ; appels | `import`, `from … import` (imports relatifs résolus ; bibliothèque standard externe) |
| Java (`java`) | `.java` | Syntaxique (Tree-sitter) | classes, interfaces, énumérations, records, annotations, méthodes, constructeurs ; appels | `import` (types ; `java.*` externe) |
| Kotlin (`kotlin`) | `.kt` `.kts` | Structurelle | classes, classes data/sealed/enum, interfaces, objets, membres compagnons, fonctions, fonctions d'extension (y compris avec des paramètres de type imbriqués et des types de récepteur), alias de types | `import` |
| Scala (`scala`) | `.scala` `.sc` | Syntaxique (Tree-sitter) | classes, case classes, traits, objets (partageant la clé de leur classe compagnon), énumérations, `def`, alias de types ; appels (y compris de méthodes sans paramètres) | `import` (y compris `{A, B => C}`, caractères génériques) |
| Groovy / Gradle (`groovy`) | `.groovy` `.gradle`, `Jenkinsfile` | Structurelle | classes, traits, méthodes ; blocs DSL de premier niveau (`dependencies { }`) comme sections | `import` |
| Go (`go`) | `.go` | Syntaxique (Tree-sitter) | structures, interfaces, définitions de types (y compris dans les groupes `type ( … )`), fonctions, méthodes (par récepteur) ; appels | `import` (bibliothèque standard externe) |
| Rust (`rust`) | `.rs` | Syntaxique (Tree-sitter) | structures, énumérations, unions, traits (supertraits), membres `impl` (y compris avec un en-tête sur plusieurs lignes), fonctions, alias de types, `mod { }`, `macro_rules!` ; appels | arbres `use` (`crate::`, `self::`, `super::`), `mod x;` ; `std` et crates externes |
| PHP (`php`) | `.php` | Syntaxique (Tree-sitter) | classes, interfaces, traits, énumérations, fonctions, méthodes (y compris sur la même ligne que leur type) ; appels | `use` (types), `require`/`include` |
| Ruby (`ruby`) | `.rb` `.rake` `.gemspec`, `Gemfile`, `Rakefile`, … | Syntaxique (Tree-sitter) | modules, classes, méthodes (y compris `self.`, setters, méthodes sans mot-clé de fin, `private def`) ; appels | `require`, `require_relative` |
| Swift (`swift`) | `.swift` | Structurelle | classes, structures, énumérations, protocoles, acteurs, extensions (les membres appartiennent au type), fonctions, initialiseurs, alias de types | `import` (externe) |
| C (`c`), C++ (`cpp`) | `.c` `.h`, `.cpp` `.cc` `.cxx` `.hpp` `.hh` `.hxx` | Syntaxique (Tree-sitter ; les en-têtes C contenant des déclarations C++ utilisent la grammaire C++) | espaces de noms, classes, structures, unions, énumérations, `typedef`, templates, fonctions, membres, opérateurs de conversion, définitions hors classe (`Foo::bar`) ; appels | `#include "…"` (local), `<…>` externe |
| Scripts C# (`csharp-script`) | `.csx` | Structurelle | classes, records, méthodes, fonctions de premier niveau | `#load`, `#r "nuget: …"` |
| Shell (`shell`) | `.sh` `.bash` `.zsh` `.ksh`, scripts sans extension avec un shebang | Syntaxique (Tree-sitter ; structurelle pour les scripts sans extension) | fonctions ; appels, y compris de fonctions de scripts chargés avec source | `source`, `.` |
| Haskell (`haskell`) | `.hs` | Syntaxique (Tree-sitter) | types de données, newtypes, synonymes de types, classes de types, méthodes d'instance (par type), fonctions avec leur signature et toutes leurs équations ; appels | `import` (listes, alias qualifiés) |
| Julia (`julia`) | `.jl` | Syntaxique (Tree-sitter) | modules, structures, types abstraits, fonctions et macros (y compris `f(x) = …`) ; appels | `using`, `import`, `include` |
| PowerShell (`powershell`) | `.ps1` `.psm1` `.psd1` | Structurelle | fonctions, classes, méthodes, constructeurs, énumérations | dot-sourcing, `Import-Module`, `using module` |
| Lua (`lua`) | `.lua` | Structurelle | fonctions, fonctions de table (`M.new`, `M:save`) | `require` |
| Perl (`perl`) | `.pl` `.pm` | Structurelle | paquets, sous-programmes | `use`, `require` |
| GraphQL (`graphql`) | `.graphql` `.gql` | Structurelle | types, interfaces, énumérations, types d'entrée, unions, scalaires | — |
| Terraform / HCL (`terraform`) | `.tf` `.hcl` | Structurelle | blocs `resource`, `data`, `module`, `variable`, `output`, … comme sections | — |
| Dockerfile (`dockerfile`) | `Dockerfile`, `Dockerfile.*`, `Containerfile`, `*.dockerfile` | Structurelle | étapes de compilation (`FROM … AS …`) comme sections | images de base (externes) |
| Makefile (`makefile`) | `Makefile`, `GNUmakefile`, `*.mk` | Structurelle | cibles | `include` |
| CMake (`cmake`) | `CMakeLists.txt`, `*.cmake` | Structurelle | `function`, `macro` | `include()` |
| Scripts batch Windows (`batch`) | `.bat` `.cmd` | Texte | étiquettes comme sections | — |
| YAML (`yaml`), JSON (`json`), TOML (`toml`), INI/properties (`ini`) | `.yml` `.yaml`, `.json` `.jsonc`, `.toml`, `.ini` `.cfg` `.conf` `.properties` `.editorconfig` | Configuration | — | — |
| Modèles .env (`dotenv`) | `.env.example`, `.env.sample`, `.env.template`, `.env.dist` | Configuration | — | — |
| Manifestes de compilation (`msbuild`, `solution`, `gomod`, `maven`) | `.csproj` `.fsproj` `.vbproj` `.props` `.targets`, `.sln` `.slnx`, `go.mod` `go.work`, `pom.xml` | Configuration + manifestes de compilation | sous-projets (voir ci-dessous) | dépendances de projets et de paquets |
| Markdown (`markdown`), texte (`text`), HTML (`html`), SVG (`svg`), Mermaid (`mermaid`) | voir [Architecture](./architecture.md#the-indexing-pipeline) | analyseurs de documentation | sections, tables et relations documentées, diagrammes, liens | liens |

Ordre de détection : nom de fichier connu (`Dockerfile`, `Makefile`, `CMakeLists.txt`, `Gemfile`, ...), puis extension, puis —
pour les fichiers sans extension dans `scripts/`, `script/` et les dossiers de hooks Git — le shebang (`#!/usr/bin/env python3`).

Les plugins peuvent ajouter des analyseurs pour d'autres langages ; Protocol Buffers (`.proto`) sert d'exemple
de plugin (`samples/ContextIndex.Samples.ProtoAnalyzer`, [Plugins](../administration/plugins.mdx)) et n'est pas analysé par un analyseur intégré. Un analyseur de plugin dont la priorité est supérieure à
celle de l'analyseur générique intégré (50) fournit le titre, les sections et les fragments d'un fichier ; les entités et les relations de tous les analyseurs
applicables sont fusionnées.

## Clés et graphe {#keys-and-the-graph}

- Un fichier reposant sur des modules (TypeScript, JavaScript, Python, Go, Rust, Ruby, Lua, shell, ...) possède une entité `library:{module id}` ; son identifiant
  de module est le chemin dont les segments sont séparés par des points (`src/orders/service.ts` → `src.orders.service`). Les fichiers d'index représentent leur répertoire (`index.ts`,
  `__init__.py`, `mod.rs`, `init.lua` pour Lua), les fichiers Go partagent le module de leur répertoire (paquet), les chemins Rust commencent sous `src/`,
  ceux de Perl et Ruby sous `lib/`.
- Les clés des symboles utilisent l'identifiant de module du fichier (`type:src.orders.service.invoicecalculator`,
  `method:src.orders.service.invoicecalculator.totalof`), la déclaration de paquet ou d'espace de noms pour Java, Kotlin, Scala, Groovy,
  PHP et Perl (`type:com.acme.orders.orderservice`), ou sont globales pour C/C++, Ruby, Swift et GraphQL
  (`type:shop.model.order` à partir des espaces de noms).
- Les relations `imports` vont de la bibliothèque du fichier (ou de son document) au module importé. Les imports relatifs sont résolus exactement vers
  le fichier importé ; les noms de modules absolus (`app.models`, `github.com/acme/shop/internal/db`) sont résolus par l'éditeur de liens selon le suffixe
  du nom (`resolution: name`) ; les bibliothèques standard et les paquets tiers pointent vers des clés `package:{ecosystem}/{name}` (`npm`,
  `node`, `python`, `go`, `rust`, `swift`, `c`, `jvm`, `docker`, `nuget`) et sont considérés comme *externes*, et non comme non résolus.
- Les relations `inherits` / `implements` vont d'un type à ses types de base par leur nom et sont résolues par l'éditeur de liens.
- Les relations `calls` (vers les fonctions, méthodes et constructeurs) et `uses` (types instanciés) des langages pris en charge par Tree-sitter vont de la
  déclaration appelante (ou de la bibliothèque du fichier pour le code au niveau du fichier) à la clé exacte de la cible. Ce sont les mêmes types de relations que ceux écrits par l'analyseur C#,
  de sorte que l'analyse d'impact et `trace_dependencies` les suivent. Elles ne sont écrites que si la cible existe et n'apparaissent donc jamais
  comme non résolues ([Tree-sitter](#tree-sitter)).

Le graphe des fichiers (`/graph/files`, MCP `get_file_dependencies`) présente ces imports comme des dépendances au niveau des fichiers.

## Manifestes de compilation et structure du projet {#build-manifests-and-project-structure}

L'analyseur de manifestes de compilation (`manifests`, un analyseur de corpus : il voit tous les manifestes d'un dossier source en même temps) transforme les solutions,
les fichiers de projet et les manifestes de paquets en **sous-projets** avec leurs dépendances. Il est déterministe : aucun outil de compilation, gestionnaire de paquets
ou Gradle n'est exécuté, rien n'est téléchargé, les conditions ne sont pas évaluées (une valeur inconditionnelle l'emporte) et seules les références simples `$(Property)` /
`${property}` sont substituées. Pour les fichiers mal formés, il extrait ce qui reste reconnaissable et émet un avertissement.

| Écosystème | Fichiers | Éléments extraits |
|---|---|---|
| .NET | `.sln` (texte), `.slnx` (XML), `.csproj` `.fsproj` `.vbproj`, `Directory.Build.props`, `Directory.Packages.props` | solution → projets avec dossiers de solution ; par projet : SDK (Web, Worker, Razor, Aspire, ...), type de sortie, framework(s) cible(s), nom d'assembly, espace de noms racine, `IsPackable`, projet de test (`IsTestProject`, paquets de SDK/framework de test, noms `*.Tests`), langage ; `ProjectReference` (exact, par chemin) ; `PackageReference` avec les versions provenant de l'élément, de `VersionOverride` ou du fichier `Directory.Packages.props` le plus proche (gestion centralisée des paquets) ; propriétés et références de paquets inconditionnelles héritées des fichiers `Directory.Build.props` situés au-dessus du projet |
| npm / pnpm / yarn | `package.json`, `pnpm-workspace.yaml` | nom, version, `workspaces` (motifs glob, exclusions `!`) ou liste `packages` de pnpm ; dépendances entre paquets de l'espace de travail (protocole `workspace:`, chemins `file:`/`link:`, ou dépendance sur le nom d'un membre) ; autres dépendances sous forme de paquets avec version et portée (dev, peer, optional) ; type déterminé à partir de `bin` (console), des frameworks web (Next.js, Express, Nest, ...), d'Electron (bureau) |
| Dart / Flutter | `pubspec.yaml`, `melos.yaml` | nom, version, description, membres `workspace:` de pub, motifs glob `packages` de Melos, dépendances `path:`, dépendances hébergées/git ; applications Flutter (SDK `flutter` et `publish_to: none`) |
| Go | `go.mod`, `go.work` | chemin du module, version de Go, `require` (avec `// indirect`), cibles locales de `replace`, répertoires `use` de `go.work` |
| Rust | `Cargo.toml` | paquet, édition, motifs glob `members`/`exclude` de l'espace de travail, dépendances `path` et `workspace = true` (y compris les dépendances renommées avec `package =`), tables `[dependencies.x]`, dépendances propres à une cible, de développement et de compilation |
| Java / Kotlin | `pom.xml` ; `settings.gradle(.kts)`, `build.gradle(.kts)` | Maven : coordonnées, packaging, `<modules>`, dépendances directes avec portée, propriétés `${…}` ; Gradle (expressions régulières, dans la mesure du possible) : `rootProject.name`, `include` (et redéfinitions de `projectDir`), dépendances `project(':x')` et `projects.x` avec sécurité de type, dépendances `group:artifact:version`, plugins (application, Android, Spring Boot) |
| Python | `pyproject.toml` | PEP 621 `[project]` (nom, version, dépendances, dépendances facultatives, scripts), `[dependency-groups]`, Poetry (dépendances et groupes de `[tool.poetry]`, dépendances `path`), espaces de travail uv (`[tool.uv.workspace]`, `[tool.uv.sources]`) ; noms comparés après normalisation selon PEP 503 |

**Modèle de graphe.** Chaque sous-projet, solution et espace de travail est une entité du type existant `module` (aucun nouveau type). Clés :
`module:{name}` pour les projets et les paquets (nom du fichier de projet sans extension, nom npm/pub/crate/Python, chemin du module Go,
artifactId Maven, dernier segment du chemin Gradle) ; les solutions et espaces de travail sans nom de paquet propre ont une clé fondée sur leur chemin,
`module:{source}/{manifest path}` (par exemple `module:repo/advanced-calculator.sln`) ; pour deux unités de même nom dans un même dossier, leur
répertoire est ajouté à la clé (`module:app@samples/app`). Propriétés : `ecosystem` (`dotnet`, `npm`, `dart`, `go`, `rust`, `maven`, `gradle`,
`python`), `moduleType` (`solution`, `workspace`, `project`), `projectType` (`web`, `worker`, `console`, `desktop`, `app`, `apphost`,
`test`, `library`, `solution`, `workspace`), `directory` et `source` (chaque fichier indexé sous le répertoire appartient au sous-projet ;
le plus profond l'emporte), `manifest`, `isTest`, `containerOnly` et, selon l'écosystème, `frameworks`, `sdk`, `outputType`, `assemblyName`,
`rootNamespace`, `isPackable`, `language`, `version`, `groupId`, `packaging`. Relations, toutes *vérifiées* dans les dossiers de code :

| Relation | De → vers | Propriétés |
|---|---|---|
| `contains` | solution/espace de travail → sous-projet | `folder` (dossier de solution) |
| `depends_on` | sous-projet → sous-projet | `via` (`ProjectReference`, `workspace`, `path`, `replace`, `project()`, `name`), `scope`, `version` |
| `references` | sous-projet → `package:{nuget, npm, pub, go, rust, maven, python}/{name}` (externe, jamais non résolu) | `version`, `versionSource` (`central`, `project`), `scope` |

`depends_on` est un type de dépendance : `trace_dependencies`, `analyze_impact` et la carte d'architecture le suivent donc ; les sous-projets apparaissent
comme des composants `module` de la carte d'architecture. L'outil MCP `get_project_structure`, l'outil de structure du chat et la section *Structure* de
la page du projet lisent ces faits ([Outils MCP](../mcp/tools.md), [Chat IA](../user-guide/ai-chat.mdx)).

**Seule la structure est extraite.** Les noms, versions, chemins et listes de membres sont lus ; aucune autre valeur du manifeste (propriétés telles que les clés d'API
ou les chaînes de connexion, scripts npm, `publishConfig`, identifiants d'accès aux dépôts) ne devient une propriété d'entité ou de relation. La configuration des gestionnaires de paquets
susceptible de contenir des identifiants d'accès aux flux (`nuget.config`, `.npmrc`, `.yarnrc`, `.pypirc`, `pip.conf`, `credentials.toml` de Cargo,
`settings-security.xml` de Maven et `.m2/`) n'est jamais indexée (voir *Secrets*). Les manifestes eux-mêmes sont indexés comme des fichiers de
configuration (fragments par chemin de clés ; fichiers XML par élément) et peuvent être recherchés comme les autres fichiers ; le chat y masque les valeurs susceptibles d'être des secrets.

**Limites.** Les membres d'un monorepo situés sous un dossier exclu ne sont pas détectés. Les espaces de travail dans `packages/*` (npm, pnpm, Yarn, Lerna, Turborepo,
Melos) sont indexés : l'exclusion par défaut `**/packages/*.[0-9]*.[0-9]*/` masque uniquement les dossiers de paquets du dossier
`packages/` de l'ancien système NuGet (`packages/Newtonsoft.Json.13.0.1/`, nommés `<Id>.<Version>`) ; un dossier NuGet restauré avec `-ExcludeVersion`
(`packages/Newtonsoft.Json/`) nécessite sa propre exclusion. La logique Gradle au-delà des motifs reconnus (catalogues de versions, plugins de convention, `buildSrc`),
les conditions MSBuild, les imports autres que `Directory.*.props` et les points d'entrée visibles uniquement dans le code (un fichier Rust `src/main.rs`, un
`package main` Go) ne sont pas couverts ; `get_project_structure` ajoute des points d'entrée *déduits* à partir des fonctions `main` et des classes `Program` au sein d'un
sous-projet.

## Fragments {#chunks}

Les fragments de code suivent les déclarations (à partir de l'arbre syntaxique pour les langages pris en charge par Tree-sitter) : chaque type, membre et fonction de premier niveau commence un segment avec les commentaires et
annotations placés directement au-dessus ; son chemin de titres nomme la déclaration (`OrderService > save`), les petits segments voisins sont fusionnés jusqu'à la
taille cible des fragments (*Paramètres → Taille cible des fragments (caractères)*) et les corps volumineux sont découpés aux lignes vides, sans jamais dépasser la taille maximale.
Les fragments de configuration suivent les clés ; les entrées dépassant la taille cible sont découpées au niveau de leurs clés enfants.

## Secrets {#secrets}

Les fichiers contenant habituellement des secrets ne sont jamais indexés, quels que soient les paramètres d'extension ou la liste d'extensions propre à un dossier :
`.env` et `.env.*` (sauf les modèles ci-dessus), clés privées et magasins de clés (`.pem`, `.key`, `.p12`, `.pfx`, `.jks`,
`.keystore`, `.ppk`, ...), clés SSH de type `id_rsa`, `.npmrc`, `.pypirc`, `.netrc`, `.pgpass`, `.git-credentials`, `.htpasswd`,
`credentials.json`, `client_secret.json`, `local.settings.json`, `nuget.config`, `.yarnrc`, `pip.conf`, `credentials.toml`,
`settings-security.xml`, fichiers d'état et de variables Terraform (`.tfstate`, `.tfvars`),
fichiers sous `.ssh/`, `.gnupg/`, `.aws/`, `.azure/`, `.kube/`, `.m2/` et fichiers de configuration dont le nom évoque des secrets (`secrets.json`,
`app.secrets.yaml`). Les fichiers de configuration tels que `appsettings.json` ou `compose.yaml` sont indexés ; conservez les identifiants d'accès ailleurs
(variables d'environnement, magasin de secrets). Le chat masque les valeurs susceptibles d'être des secrets dans les passages qu'il envoie à un modèle ([Chat IA](../user-guide/ai-chat.mdx)).

## Réanalyse après une mise à niveau {#re-analysis-after-an-upgrade}

Les versions des analyseurs font partie de l'empreinte des analyseurs de chaque document. Les fichiers des langages nouvellement pris en charge sont analysés lors de
l'exécution suivante ; les fichiers des formats disposant d'analyseurs dédiés (C#, SQL, Dart, Markdown, texte, HTML/SVG, Mermaid) conservent leur empreinte
et ne sont pas réanalysés. La version introduisant l'analyseur Tree-sitter réanalyse une fois les fichiers TypeScript, JavaScript, Python, Java et Go
(leurs analyseurs sont passés de `code` à `tree-sitter` et `tree-sitter-calls`) ; tous les autres fichiers conservent leur empreinte. La version introduisant
Tree-sitter pour tous les langages (`tree-sitter` et `tree-sitter-calls` 1.1.0, `code` 1.1.0) réanalyse une fois chaque fichier de code, y compris ceux des
langages qui conservent une analyse structurelle ; les fichiers de configuration, de documentation, C#, SQL et Dart conservent leur empreinte. La désactivation de
l'analyseur (`CONTEXTINDEX_TREE_SITTER=0`) ou l'utilisation d'une plateforme sans la bibliothèque native entraîne une nouvelle analyse structurelle de ces fichiers, là encore une seule fois. L'analyseur de manifestes de compilation s'applique uniquement aux fichiers manifestes : après la mise à niveau, l'exécution suivante analyse une nouvelle fois les fichiers
`package.json`, `Cargo.toml`, `pyproject.toml`, `pubspec.yaml` et Gradle et ajoute les nouveaux fichiers manifestes (`.sln`,
`.csproj`, `.props`, `go.mod`, `pom.xml`) ; tous les autres fichiers conservent leur empreinte. La modification des paramètres liée à une telle mise à niveau est décrite dans [Mise à niveau](../installation/upgrading.md).

## Tree-sitter {#tree-sitter}

TypeScript/TSX, JavaScript (avec JSX), les blocs `<script>` des composants Vue et Svelte, Python, Java, Go, Rust, PHP, Ruby, C, C++,
Scala, les scripts shell, Haskell et Julia sont analysés à l'aide des arbres syntaxiques de [Tree-sitter](https://tree-sitter.github.io/) (analyseur
`tree-sitter`, priorité 60, supérieure à celle de l'analyseur structurel). Il utilise **TreeSitter.DotNet 1.3.0** (MIT) : la liaison .NET avec le runtime
natif Tree-sitter 0.26.3 et des grammaires précompilées pour win-x64/arm64, linux-x64/arm64 et osx-x64/arm64. Les autres liaisons .NET ne
convenaient pas : forks sans sources publiques, paquets par langage dont la dernière mise à jour remonte à 2023, ou bibliothèque native de 464 Mo par plateforme avec toutes
les grammaires intégrées. Seuls le runtime et les quinze grammaires chargées par l'analyseur (`typescript`, `tsx`, `javascript`, `python`, `java`,
`go`, `rust`, `php`, `ruby`, `c`, `cpp`, `scala`, `bash`, `haskell`, `julia`) sont distribués, et uniquement les copies destinées à la plateforme cible
(`Directory.Build.targets`, vérifié par `scripts/release/check-cli-tool-packages.py`).

*Administration → Plugins → Langages pris en charge* affiche pour chaque langage le niveau applicable sur la machine — *Compilateur
(Roslyn/ScriptDom)*, *Analyseur du langage* (Dart), *Syntaxique (Tree-sitter)*, *Structurelle*, *Configuration* ou *Texte* — ainsi que les analyseurs, les
grammaires, les éléments extraits (déclarations, imports, appels, appels entre fichiers) et l'état d'activation du runtime Tree-sitter. Un
langage Tree-sitter dont la grammaire n'a pas été chargée, ou tous ces langages lorsque le commutateur est défini, affiche *Structurelle* avec la raison (par exemple
`tree-sitter-rust: DllNotFoundException: …` ou `CONTEXTINDEX_TREE_SITTER=0`).

**Les clés restent identiques.** L'arbre syntaxique est converti en modèle de déclarations de l'analyseur structurel, puis traité par le même code ; les
clés et catégories d'entités, les sections, les règles de fragmentation et les relations d'import suivent donc le schéma ci-dessus ; la recherche, le graphe, MCP et les liens existants continuent
de fonctionner. Ce qui change :

- **Plages exactes** : les décorateurs et annotations sur plusieurs lignes appartiennent à leur déclaration ; une classe TypeScript avec des paramètres de type
  sur plusieurs lignes (`class Hono<E extends Env = Env, S extends Schema = {}> {`) conserve ses membres (les motifs de détection par ligne considéraient que
  `{}` y mettait fin) ; une méthode Go renvoyant `<-chan struct{}` conserve son corps ; une fonction Python avec un argument docstring en colonne 0 se termine à sa véritable fin.
- **Aucune fausse déclaration** : les fonctions, types et classes déclarés dans des corps de fonction ou des fonctions de rappel (`describe(() => { function
  setup() {} })`) sont locaux et ne deviennent pas des entités ; rien n'est extrait des commentaires ou des chaînes ; les noms qui sont des mots-clés ailleurs (`func function()` en Go)
  sont détectés.
- **Davantage de déclarations** : définitions de types Go dans les groupes `type ( … )`, fonctions CommonJS JavaScript (`exports.parse = function …`,
  `app.listen = function listen() …`, avec la clé `function:{module}.app.listen`), méthodes `default` et blocs impl Rust dont l'en-tête s'étend sur
  plusieurs lignes, méthodes PHP sur la même ligne que leur interface ou leur trait, accesseurs en écriture Ruby (`def total=`) et `private def`, spécialisations de templates
  C++ (avec la même clé que leur template) et opérateurs de conversion, méthodes d'instance Haskell, fonctions courtes Julia (`f(x) = …`).
- **Composants** : les blocs script d'un composant Vue ou Svelte sont analysés comme du TypeScript (`lang="ts"`/`"tsx"`) ou du JavaScript ; les autres
  lignes sont vides pour l'analyseur syntaxique, de sorte que les numéros de ligne restent ceux du composant, et que le template, le script et le style restent des sections et des fragments (le
  template étant traité comme du texte). Les imports entre composants et modules (`import Row from './Row.vue'`) sont résolus dans les deux sens.
- **Particularités des langages pour la résolution des appels** : `this` implicite pour Java, Scala, Ruby et C++ (les appels non qualifiés sont d'abord recherchés parmi les méthodes des
  types englobants et de base) ; `self`, `Self::`, `$this->`, `@field`, `self::`/`static::`/`parent::` ; chemins de modules et d'espaces de noms
  (`util::run()`, `shop::model::helper()`, `Shop::Order.build`, `M.lookup`, `Base.show`) ; type d'un membre déclaré hors de son type
  (receveurs Go, blocs impl Rust, membres C++ définis hors de la déclaration du type) ; noms provenant d'imports avec joker (Python `from x import *`, Rust `use a::*`, Scala
  `import a._`, imports Haskell sans liste, Julia `using`/`include`, shell `source`) ; constructeur défini hors de la déclaration du type dans le fichier,
  alors que son type est déclaré dans un fichier d'en-tête.
- **Appels** : relations `calls` et `uses` (telles que les produit l'analyseur C#). Dans un fichier, l'analyse du fichier les résout ; entre les fichiers
  d'un dossier source, l'analyseur de corpus `tree-sitter-calls` s'en charge (il voit tous les fichiers et n'écrit donc une relation que si la cible
  existe : aucune relation non résolue). Sont résolus les appels de fonctions du module/paquet, de noms liés par des imports (y compris par
  des réexports dans `__init__.py`, `index.ts` et `export { a as b }`), de méthodes de `this`/`self`, de paramètres, de champs et de variables dont le type est
  déclaré ou déterminé par construction (types Java et TypeScript, annotations Python et `self.x = Repo(...)`, receveurs Go, champs de structures et
  littéraux composites), de méthodes héritées le long des types de base résolus, de fonctions de modules importés (`render.JSON()`, `utils.slug()`), ainsi que
  `this.x()` dans les fonctions d'objets CommonJS. Les appels vers des paquets extérieurs au dossier (npm, PyPI, le JDK, les modules Go) et la résolution dynamique
  ne sont pas résolus. Le graphe d'appels réutilise la syntaxe des fichiers analysés lors de la même exécution ; après une modification, il analyse de nouveau les
  autres fichiers du dossier écrits dans ces langages (environ 1 ms par fichier).

**Repli.** L'analyseur ne prend en charge un fichier que si le runtime natif et la grammaire du fichier se chargent sur la machine. Sur une plateforme qui n'en
dispose pas (par exemple linux-musl, win-x86), lorsqu'un fichier natif est manquant ou endommagé, ou avec la variable d'environnement
`CONTEXTINDEX_TREE_SITTER=0` (également `false`, `off`, `no`), chaque fichier est analysé par l'analyseur structurel exactement comme auparavant. Pour un fichier
donné, l'analyseur structurel est utilisé, avec un diagnostic informatif, lorsque le fichier dépasse 2 000 000 caractères, que l'analyseur syntaxique
échoue ou que des erreurs de syntaxe masquent une déclaration que l'analyseur structurel détecte (un autre dialecte tel que Flow ou Python 2, ou une lacune de la grammaire :
la grammaire TypeScript n'accepte pas les signatures d'appel génériques sans point-virgule dans une interface). Une déclaration tronquée par la récupération
après erreur reçoit la ligne de fin déterminée par l'analyseur structurel. En C et C++, une erreur de syntaxe s'applique à l'ensemble du nœud englobant, car les macros modifient le
sens de ce qui suit (`FMT_BEGIN_NAMESPACE namespace detail {` est interprété comme une fonction nommée `namespace`) : ces fichiers sont analysés
structurellement. Un fichier ayant fait l'objet d'un repli n'est pas analysé de nouveau par le graphe d'appels de la même exécution.

**Mesures (première version, cinq langages)** sur les projets d'exemple de la documentation (FastAPI, Gin, Spring PetClinic) et deux projets JavaScript/TypeScript (Hono,
Express) ; tous les fichiers des cinq langages, avec l'analyseur structurel avant et les analyseurs Tree-sitter après :

| Projet (fichiers) | Déclarations avant → après | Plages corrigées | Appels/utilisations après (tous résolus) | Recherche par mots-clés |
|---|---|---|---|---|
| FastAPI, Python (1 233) | 6 017 → 6 019 | 854 (décorateurs sur plusieurs lignes, arguments docstring) | 1 288 dans les fichiers, 4 666 entre fichiers | 2 requêtes sur 9 améliorées, aucune dégradée |
| Gin, Go (98) | 1 473 → 1 474 | 1 (`Done() <-chan struct{}`) | 1 055 dans les fichiers, 1 122 entre fichiers | 9 requêtes inchangées |
| Spring PetClinic, Java (50) | 241 → 242 | 5 (annotations) | 38 dans les fichiers, 257 entre fichiers | 7 requêtes inchangées |
| Hono, TypeScript (433 + 1 JS) | 1 884 → 1 593 : 430 fonctions et types locaux ne sont plus au niveau du fichier, 139 membres détectés (repli pour 2 fichiers) | 46 | 1 007 dans les fichiers, 1 054 entre fichiers | 2 requêtes sur 10 améliorées (un fragment de méthode passe du rang 11 au rang 1), aucune dégradée |
| Express, JavaScript (142) | 79 → 126 : 71 fonctions CommonJS détectées, 24 fonctions locales retirées | 0 | 318 dans les fichiers, 20 entre fichiers | 1 requête sur 7 améliorée, 1 dégradée (`lib/view.js` passe du rang 1 au rang 2, derrière le fragment `app.render` qui recherche les vues) |

Aucune relation d'import n'a changé. Les fragments de FastAPI, Gin et PetClinic conservent leur nombre et leur taille ; Hono compte 14 % de fragments en moins, plus grands (moyenne
822 → 959 caractères, 95e centile 2 312 → 2 332), car les fonctions locales ne commencent plus de fragments, et Express 6 % de plus (les fonctions
CommonJS commencent des fragments). Moins de fragments ont pour seul en-tête le nom du fichier (Hono 32 % → 23 %, Express 37 % → 31 %, FastAPI 21 % → 19 %) :
les fragments des déclarations corrigées portent le chemin de leur déclaration. La recherche a été exécutée en mode mots-clés (rang du fichier attendu et
rang du fragment contenant une déclaration donnée). Un échantillon de 30 relations vérifiées par rapport aux lignes sources était entièrement correct.

**Coût (première version, six grammaires).** L'analyse prend environ 0,5 ms de plus par fichier (analyse syntaxique de 6 à 10 Mo/s, plus le graphe d'appels) ; une indexation complète de ces
projets avec la CLI (mots-clés uniquement, sans embeddings ; meilleure de trois exécutions sur une machine chargée) a pris 20,1 → 20,7 s pour FastAPI avec sa documentation,
5,0 → 6,0 s pour Hono, 1,8 → 2,5 s pour Gin et 1,5 → 1,8 s pour PetClinic (Express reste dans la marge de bruit) ; la phase du graphe d'appels représente 0.1 à
0,3 s de ce temps. Le pic de mémoire résidente de la CLI a augmenté de 8 à 26 Mo (pour atteindre 178 à 257 Mo). Les archives de version augmentent par plateforme d'environ 9 à 10 Mo après décompression (le runtime et les
grammaires dans `web/` et `cli/`) et de 1,1 à 1,9 Mo sous forme compressée (zip win-x64 de 197,0 Mo, +1,86 Mo mesurés) ; les paquets de l'outil CLI propres à chaque RID augmentent de
4,6 à 5,1 Mo après installation et de 0,6 à 1,0 Mo sous forme compressée. Le paquet complet aurait représenté environ 70 Mo par plateforme.

**Tous les langages (version 1.1.0).** Chaque langage de programmation dont la liaison fournit la grammaire pour les six plateformes a fait l'objet de mesures sur un
projet public réel (clone superficiel ; tous les fichiers du langage ; analyseur structurel avant, Tree-sitter après ; déclarations sans
les entités `library` par fichier ; « dans les fichiers » désigne les relations `calls`/`uses` de l'analyseur de fichiers, « entre fichiers » celles du graphe d'appels ; le temps d'indexation est le
meilleur de trois exécutions de la CLI sur l'ensemble du projet, en mode mots-clés uniquement, sur une machine chargée ; les écarts inférieurs à une seconde relèvent donc du bruit) :

| Langage | Projet (fichiers) | Décision | Déclarations avant → après | Plages corrigées | Appels/utilisations dans les fichiers, entre fichiers | Fichiers avec repli | Temps d'indexation désactivé → activé |
|---|---|---|---|---|---|---|---|
| Rust | ripgrep (105) | Tree-sitter | 3 433 → 3 501 : 84 détectées (méthodes `default`, blocs impl avec clauses `where`), 16 fausses déclarations retirées (déclarations dans des chaînes) | 47 | 3 158 / 546 | 0 | 5,9 → 5,9 s |
| PHP | Slim (125) | Tree-sitter | 863 → 863 (mêmes clés) | 0 | 164 / 1 380 | 0 | 2,4 → 3,6 s |
| Ruby | Rack (98) | Tree-sitter | 946 → 957 : 243 détectées, 232 déclarations erronées retirées (un accesseur en écriture `def x=` mettait fin à sa classe pour les motifs de détection par ligne) | 24 | 1 091 / 506 | 0 | 3,8 → 4,0 s |
| C | jq (49) | Tree-sitter | 1 057 → 1 059 : types de retour sur leur propre ligne, définition à la place du prototype | 16 | 751 / 269 | 8 (macros) | 4,6 → 5,9 s |
| C++ | \{fmt\} (48 + 27 fichiers d'en-tête) | Tree-sitter | 3 040 → 3 054 : spécialisations de templates et leurs membres, `operator bool` | 23 | 378 / 54 | 24 (fichiers d'en-tête utilisant beaucoup de macros) | 6,4 → 12.8 s¹ |
| Scala | os-lib (61) | Tree-sitter | 688 → 673 : les déclarations `def` locales et les méthodes de classes anonymes ne sont plus des membres | 46 | 287 / 120 | 0 | 3,0 → 2,8 s |
| Shell | bats-core (54) | Tree-sitter | 147 → 147 | 0 | 67 / 0 | 0 | 2,9 → 3,9 s |
| Vue | VitePress (76 `.vue`) | Tree-sitter | 56 → 57 | 0 | 39 / 51 vers les modules TypeScript | 0 | 13,6 → 11,5 s |
| Svelte | shadcn-svelte (2 154 `.svelte` + 1 192 TS/JS) | Tree-sitter | 1 588 → 1 570 : fermetures locales retirées | 77 | 1 417 / 416 | 0 | 65,3 → 66,4 s |
| Haskell | Hakyll (81) | Tree-sitter (nouveau langage) | non indexé → 672 (le profil de repli structurel en détecte 558) | 542 (une fonction couvre sa signature et toutes ses équations) | 270 / 403 | 0 | — |
| Julia | DataFrames.jl (73) | Tree-sitter (nouveau langage) | non indexé → 734 (le profil de repli en détecte 399) | 107 | 2 802 / 822 | 0 | — |

¹ Avant que le graphe d'appels n'ignore les fichiers ayant fait l'objet d'un repli lors de la même exécution (leur seconde analyse syntaxique représentait 1,2 s de ce temps).

Les rangs de recherche par mots-clés (rang du fragment contenant une déclaration donnée et du fichier attendu, 16 requêtes sur ripgrep, Rack, jq,
os-lib et VitePress) n'ont pas changé. Une vérification de 30 relations d'appel échantillonnées par projet (15 pour VitePress) a retrouvé la cible nommée sur
la ligne source dans chaque cas ; les vérifications manuelles des types des receveurs (Rust `self.wtr.get_mut()` à travers `RefCell<CounterWriter<W>>`, PHP
`$this->billing->charge()`, C++ `o->total()` pour `auto o = new Order()`) étaient correctes. L'analyse prend environ 2 à 6 fois plus de temps que
l'analyse structurelle (0,3 à 1,8 s pour ces projets, Julia étant le plus lent à 30 µs par ligne), et le graphe d'appels 0,01 à 0,3 s ; les bases de données
d'index ont augmenté de 0 à 15 % (les nouvelles relations). Les distributions augmentent avec les neuf grammaires : 21 à 22 Mo après décompression par copie (web et CLI : environ
42 à 44 Mo par archive) et 2,0 à 2,5 Mo sous forme compressée par copie (environ 4 à 5 Mo par archive ; win-x64 étant la plus volumineuse) ; les paquets de l'outil CLI propres à chaque RID
augmentent de 21 à 22 Mo après installation et de 2,0 à 2,5 Mo sous forme compressée. Par grammaire sur linux-x64 : C++ 5,2 Mo, Scala 3,9 Mo, Haskell 3,7 Mo, Julia
2,5 Mo, Ruby 2,0 Mo, Bash 1,3 Mo, Rust 1,1 Mo, PHP 1,1 Mo, C 0,6 Mo.

**Langages dont le traitement reste inchangé**, et pourquoi :

| Langage ou format | Grammaire dans la liaison | Décision |
|---|---|---|
| C# | toutes les plateformes | Roslyn (modèle sémantique, types résolus) est bien plus précis ; inchangé. |
| SQL | aucune | ScriptDom (T-SQL) et l'analyseur SQL générique ; inchangés. |
| Dart | aucune | L'analyseur Dart dédié ; inchangé. |
| Swift, TOML | Windows uniquement | Analyse structurelle (Swift) et de configuration (TOML) sur toutes les plateformes, afin que les fonctionnalités soient identiques partout. Aucun paquet sur nuget.org ne fournit de grammaire Swift ou TOML pour les six plateformes qui puisse être vérifiée (les alternatives sont une bibliothèque native tout-en-un de 464 Mo ou des compilations non officielles), et une grammaire compilée pour un autre runtime ne peut pas être intégrée en toute sécurité. |
| OCaml | absente pour macOS | Langage non reconnu ; sa prise en charge dépendrait de la plateforme. |
| Kotlin, PowerShell, Lua, Perl, Groovy, YAML, … | aucune | Analyseur structurel ou de configuration. Des vérifications ponctuelles sur du code réel (square/kotlinpoet, Alamofire, lualine.nvim, posh-git) ont révélé des omissions en Kotlin — paramètres de type imbriqués et types de receveurs (`fun <reified T : Enum<T>> Collection<T>.f()`, `Map<String, Set<T>>.g()`), annotations avec arguments imbriqués ou sur plusieurs lignes, noms de classes entre accents graves — que l'analyseur structurel (1.1.0) détecte désormais (15 → 10 des 2 702 lignes de déclaration sans entité dans kotlinpoet, les restantes étant locales) ; Swift, Lua et PowerShell n'omettaient que les surcouches (une seule clé par conception) et les fonctions locales. |
| JSON, HTML, CSS | toutes les plateformes | Aucun gain : JSON est déjà découpé en fragments par chemin de clé à l'aide d'un analyseur complet, HTML/SVG par AngleSharp (un analyseur HTML5 complet qui lit également les diagrammes), et CSS n'est pas indexé (les sélecteurs apportent peu à la recherche et au graphe). |
| Templates intégrés (ERB/EJS), JSDoc, Razor | toutes les plateformes | Non indexés en tant que langages (`.erb`, `.ejs`, `.cshtml`, `.razor`) ; JSDoc se trouve dans les commentaires JavaScript, qui font partie des fragments. |
| Agda | toutes les plateformes | Non ajouté : un assistant de preuve, avec principalement des fichiers de programmation lettrée (`.lagda.md`) déjà indexés comme Markdown. |
| Verilog/SystemVerilog | toutes les plateformes | Non ajouté : description de matériel, et `.v` est aussi l'extension de Coq ; les fichiers ne peuvent donc pas être distingués par leur nom. |
| CodeQL (QL) | toutes les plateformes | Non ajouté : un langage de requête propre à un outil, rarement présent dans les dépôts d'applications. |


## Où se trouve le code {#where-the-code-is}

| Analyseur | Id | Priorité | Code |
|---|---|---|---|
| Analyseur de fichiers C# (syntaxe) et analyseur de corpus C# (Roslyn, incrémental) | `csharp-syntax`, `csharp-roslyn` | 100 (fichier) | `src/ContextIndex.Analyzers/CSharp` |
| Fichiers SQL et fragments SQL dans la documentation | `sql`, `sql-fragment` | 100 | `src/ContextIndex.Analyzers/Sql` |
| Dart / Flutter | `dart` | 100 | `src/ContextIndex.Analyzers/Dart` |
| Markdown | `markdown` | 100 | `src/ContextIndex.Analyzers/Markdown` |
| HTML / SVG et fragments HTML | `html`, `html-fragment` | 100 | `src/ContextIndex.Analyzers/Html` |
| Fichiers Mermaid et analyseur de diagrammes Mermaid | `mermaid-file` | 100 | `src/ContextIndex.Analyzers/Mermaid` |
| Tree-sitter (TypeScript/TSX, JavaScript, Vue, Svelte, Python, Java, Go, Rust, PHP, Ruby, C, C++, Scala, shell, Haskell, Julia) et son graphe d'appels | `tree-sitter`, `tree-sitter-calls` | 60 (fichier) | `src/ContextIndex.Analyzers/Code/TreeSitter` |
| Analyseur de code structurel | `code` | 50 | `src/ContextIndex.Analyzers/Code/GenericCodeAnalyzer.cs` |
| Configuration | `config` | 50 | `src/ContextIndex.Analyzers/Code/ConfigFileAnalyzer.cs` |
| Manifestes de build (corpus) | `manifests` | – | `src/ContextIndex.Analyzers/Manifests` |
| Texte brut | `text` | 10 | `src/ContextIndex.Analyzers/Text` |

`BuiltInAnalyzers` (`src/ContextIndex.Analyzers/BuiltInAnalyzers.cs`) répertorie les analyseurs intégrés de contenu, de corpus et de fragments, ainsi que les
analyseurs de diagrammes ; les hôtes les enregistrent comme des plugins, au moyen de l'`AnalyzerRegistry` du module d'indexation. Lorsque vous modifiez un
analyseur, augmentez sa `Version` pour que les documents existants soient analysés de nouveau, conservez des clés d'entité stables et ajoutez des tests avec des numéros de ligne
exacts et un degré de certitude dans `tests/ContextIndex.UnitTests/Analyzers` ([Tests](./testing.md)).

## Cibler un projet lié depuis un plugin {#linked-project-targets}

À partir de l’API de plugins 1.7, renseignez `ExtractedRelation.TargetProjectId` avec l’identifiant d’un projet lié directement depuis le projet source. Déclarez `pluginApiMinorVersion: 7` dans le manifeste du plugin. L’hôte recherche la clé exacte `ToKey` dans le projet cible, même si le projet source définit la même clé. Si la clé n’existe pas dans le projet cible, l’hôte ne crée pas la relation (voir [Les relations vers une clé absente sont abandonnées](#dropped-relations)). L’hôte ignore la relation si l’identifiant du projet est invalide ou si le projet ne fait pas l’objet d’un lien direct, puis consigne un avertissement dans l’exécution d’indexation. Omettez `TargetProjectId` pour appliquer les règles par défaut. Les résultats interprojets nécessitent un accès en lecture aux deux projets.

## Vérifier des clés dans un projet lié {#linked-project-key-lookup}

À partir de l’API de plugins 1.8, un analyseur peut demander, avant d’émettre une relation, si des clés existent dans un projet lié depuis le projet qu’il analyse. Déclarez `pluginApiMinorVersion: 8` dans le manifeste du plugin et appelez `LookupKeysAsync` sur `context.LinkedProjects`, que proposent `AnalysisContext` et `CorpusContext`. Un appel accepte une liste de 1 000 clés au maximum ; ne l’appelez donc pas une fois par clé. Pour chaque clé distincte, la réponse indique si elle existe et, le cas échéant, son type d’entité.

La vérification est en lecture seule et strictement limitée au projet analysé. Seul un projet auquel il est lié est lu. Pour tout autre identifiant de projet, que ce projet existe ou non, la réponse est `Linked = false` sans clés : un plugin ne peut donc pas sonder d’autres projets. Le lien est la seule autorisation nécessaire.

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

## Les relations vers une clé absente sont abandonnées {#dropped-relations}

L’hôte ne compte pas sur le plugin pour vérifier. Lorsqu’un analyseur renseigne `TargetProjectId` et que la clé n’existe pas dans ce projet, l’hôte ne crée pas la relation. Il compte ces relations dans le résumé de l’exécution d’indexation (par exemple `1 relations dropped: target missing in linked project`), consigne un avertissement par analyseur dans les diagnostics de l’exécution (étape `link`) et écrit l’identifiant de l’analyseur dans le journal. Une relation abandonnée n’est pas une référence non résolue : elle n’apparaît nulle part, ni dans le graphe ni dans les listes de relations ni dans le nombre de relations non résolues.

L’hôte conserve la relation abandonnée comme enregistrement inactif et la vérifie de nouveau à chaque exécution de liaison, comme toutes les relations. Si le projet lié est indexé plus tard et possède désormais la clé, la relation apparaît. Si la clé disparaît du projet lié alors que la relation existait, l’exécution du projet lié l’abandonne, et la prochaine exécution du projet qui le référence indique le nombre. Une reconstruction complète analyse de nouveau les fichiers.

## Lire les liens du projet {#project-links}

À partir de l’API de plugins 1.8, `context.LinkedProjects.Links` énumère les liens du projet analysé. Chaque entrée contient l’identifiant de l’autre projet, le type (`DependsOn`, `SharesDatabase` ou `Related`) et le sens : `Outgoing` lorsque le projet analysé est lié à l’autre projet, `Incoming` lorsque l’autre projet est lié à lui. La liste est un instantané pris au début de l’exécution et ne contient jamais de liens entre d’autres projets. Les pages de plugins reçoivent les mêmes informations pour le projet actuel ([Pages de plugins](../administration/plugin-ui.mdx#project-links)).

## Pages connexes {#related-pages}

- [Architecture : le pipeline d'indexation](./architecture.md#the-indexing-pipeline)
- [Référence des outils MCP](../mcp/tools.md)
- [Recherche](../user-guide/search.mdx)

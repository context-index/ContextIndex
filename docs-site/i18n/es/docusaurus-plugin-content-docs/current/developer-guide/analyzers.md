---
title: "Analizadores y lenguajes"
description: "Qué analizador procesa cada archivo, la profundidad de cada lenguaje, las claves de entidad y las importaciones, los manifiestos de compilación y los subproyectos, los fragmentos, los archivos con secretos y el nuevo análisis."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Cada archivo indexado se convierte en un documento con fragmentos (unidades de recuperación con rangos de líneas exactos), secciones y, según el
lenguaje, entidades (clases, funciones, tablas, ...) y relaciones (importaciones, herencia, llamadas, ...). El analizador que procesa un
archivo depende de su nombre y extensión; el tipo de documento (filtro `kind` de la búsqueda, MCP y la API) es el identificador de lenguaje que figura a continuación.

## Profundidad {#depth}

| Profundidad | Significado |
|---|---|
| **Semántica** | Análisis con la precisión de un compilador: tipos, miembros, llamadas y endpoints resueltos, asignaciones de EF Core (C# con Roslyn), DDL, desencadenadores y procedimientos (SQL), el analizador sintáctico de Dart/Flutter. Los hechos están *verificados*. |
| **Sintáctico (Tree-sitter)** | El analizador Tree-sitter (`tree-sitter`: TypeScript/TSX, JavaScript, scripts de Vue y Svelte, Python, Java, Go, Rust, PHP, Ruby, C, C++, Scala, shell, Haskell, Julia): un árbol sintáctico proporciona rangos exactos de las declaraciones (decoradores, anotaciones, encabezados de varias líneas y parámetros de tipo, tipos anidados), sin extraer declaraciones de comentarios, cadenas ni ámbitos locales, y relaciones `calls`/`uses` entre declaraciones, tanto dentro de un archivo como, mediante el analizador del grafo de llamadas (`tree-sitter-calls`), entre los archivos de una carpeta de origen. Utiliza las mismas claves, secciones y fragmentos que el analizador estructural, al que recurre como alternativa para cada archivo ([Tree-sitter](#tree-sitter)). Los hechos se tratan igual que en el analizador estructural. |
| **Estructural** | El analizador genérico de código (`code`): un analizador léxico enmascara los comentarios y las cadenas; los patrones de declaración de cada lenguaje encuentran tipos, funciones, métodos y constructores con sus rangos de líneas (llaves, sangría o palabras clave `end`); las importaciones se convierten en aristas del grafo y los fragmentos siguen las declaraciones. No resuelve tipos ni llamadas; las sobrecargas comparten una misma clave. Los hechos están *verificados* en las carpetas de código (se leen del código fuente) y *documentados* en las carpetas de documentación. |
| **Configuración** | El analizador de configuración (`config`): fragmentos que tienen en cuenta la ruta de las claves (`services > web > environment`) y secciones para las claves de primer y segundo nivel; sin entidades. |
| **Texto** | Solo fragmentos de párrafos y encabezados. |

## Lenguajes {#languages}

| Lenguaje (tipo) | Archivos | Profundidad | Símbolos | Importaciones → grafo |
|---|---|---|---|---|
| C# (`csharp`) | `.cs` | Semántica (Roslyn) | tipos, miembros, llamadas, endpoints, EF Core | — (referencias semánticas) |
| SQL (`sql`) | `.sql` | Semántica | tablas, columnas, claves, índices, vistas, desencadenadores, procedimientos, funciones | lecturas/escrituras |
| Dart / Flutter (`dart`) | `.dart` | Semántica (analizador sintáctico de Dart) | bibliotecas, clases, widgets, mixins, miembros, clientes REST | `import`/`export`/`part` |
| TypeScript (`typescript`) | `.ts` `.tsx` `.mts` `.cts` | Sintáctico (Tree-sitter) | clases, interfaces, enumeraciones, alias de tipo, espacios de nombres, funciones, funciones flecha, métodos, constructores; llamadas | `import`, `export … from`, `require()`, `import()` |
| JavaScript (`javascript`) | `.js` `.jsx` `.mjs` `.cjs` | Sintáctico (Tree-sitter) | como TypeScript, además de funciones CommonJS (`exports.parse = function …`, `app.listen = function …`) | como TypeScript |
| Vue (`vue`), Svelte (`svelte`) | `.vue` `.svelte` | Sintáctico (Tree-sitter) | los bloques `<script>` se analizan como TypeScript (`lang="ts"`) o JavaScript con los números de línea del componente; los bloques de plantilla, script y estilo como secciones, la plantilla como texto; llamadas | como TypeScript |
| Python (`python`) | `.py` `.pyi` `.pyw` | Sintáctico (Tree-sitter) | clases, funciones, métodos, `__init__`; llamadas | `import`, `from … import` (importaciones relativas resueltas; biblioteca estándar externa) |
| Java (`java`) | `.java` | Sintáctico (Tree-sitter) | clases, interfaces, enumeraciones, registros, anotaciones, métodos, constructores; llamadas | `import` (tipos; `java.*` externa) |
| Kotlin (`kotlin`) | `.kt` `.kts` | Estructural | clases, clases de datos/selladas/de enumeración, interfaces, objetos, miembros de objetos complementarios, funciones, funciones de extensión (también con parámetros de tipo anidados y tipos receptores), alias de tipo | `import` |
| Scala (`scala`) | `.scala` `.sc` | Sintáctico (Tree-sitter) | clases, clases de caso, traits, objetos (que comparten la clave de su clase complementaria), enumeraciones, `def`, alias de tipo; llamadas (también de métodos sin parámetros) | `import` (incluidos `{A, B => C}` y comodines) |
| Groovy / Gradle (`groovy`) | `.groovy` `.gradle`, `Jenkinsfile` | Estructural | clases, traits, métodos; bloques DSL de nivel superior (`dependencies { }`) como secciones | `import` |
| Go (`go`) | `.go` | Sintáctico (Tree-sitter) | estructuras, interfaces, definiciones de tipo (también en grupos `type ( … )`), funciones, métodos (por receptor); llamadas | `import` (biblioteca estándar externa) |
| Rust (`rust`) | `.rs` | Sintáctico (Tree-sitter) | estructuras, enumeraciones, uniones, traits (supertraits), miembros de `impl` (también con encabezados de varias líneas), funciones, alias de tipo, `mod { }`, `macro_rules!`; llamadas | árboles de `use` (`crate::`, `self::`, `super::`), `mod x;`; `std` y crates externos |
| PHP (`php`) | `.php` | Sintáctico (Tree-sitter) | clases, interfaces, traits, enumeraciones, funciones, métodos (también en la misma línea que su tipo); llamadas | `use` (tipos), `require`/`include` |
| Ruby (`ruby`) | `.rb` `.rake` `.gemspec`, `Gemfile`, `Rakefile`, … | Sintáctico (Tree-sitter) | módulos, clases, métodos (incluidos `self.`, métodos de asignación, métodos sin `end`, `private def`); llamadas | `require`, `require_relative` |
| Swift (`swift`) | `.swift` | Estructural | clases, estructuras, enumeraciones, protocolos, actores, extensiones (los miembros pertenecen al tipo), funciones, inicializadores, alias de tipo | `import` (externa) |
| C (`c`), C++ (`cpp`) | `.c` `.h`, `.cpp` `.cc` `.cxx` `.hpp` `.hh` `.hxx` | Sintáctico (Tree-sitter; los encabezados de C con declaraciones de C++ utilizan la gramática de C++) | espacios de nombres, clases, estructuras, uniones, enumeraciones, `typedef`, plantillas, funciones, miembros, operadores de conversión, definiciones fuera de la declaración del tipo (`Foo::bar`); llamadas | `#include "…"` (local), `<…>` externa |
| Scripts de C# (`csharp-script`) | `.csx` | Estructural | clases, registros, métodos, funciones de nivel superior | `#load`, `#r "nuget: …"` |
| Shell (`shell`) | `.sh` `.bash` `.zsh` `.ksh`, scripts sin extensión con una línea shebang | Sintáctico (Tree-sitter; estructural para los scripts sin extensión) | funciones; llamadas, también de funciones de scripts cargados en el entorno actual | `source`, `.` |
| Haskell (`haskell`) | `.hs` | Sintáctico (Tree-sitter) | tipos de datos, newtypes, sinónimos de tipo, clases de tipos, métodos de instancia (por tipo), funciones con su firma y todas sus ecuaciones; llamadas | `import` (listas, alias cualificados) |
| Julia (`julia`) | `.jl` | Sintáctico (Tree-sitter) | módulos, estructuras, tipos abstractos, funciones y macros (también `f(x) = …`); llamadas | `using`, `import`, `include` |
| PowerShell (`powershell`) | `.ps1` `.psm1` `.psd1` | Estructural | funciones, clases, métodos, constructores, enumeraciones | carga mediante punto, `Import-Module`, `using module` |
| Lua (`lua`) | `.lua` | Estructural | funciones, funciones de tabla (`M.new`, `M:save`) | `require` |
| Perl (`perl`) | `.pl` `.pm` | Estructural | paquetes, subrutinas | `use`, `require` |
| GraphQL (`graphql`) | `.graphql` `.gql` | Estructural | tipos, interfaces, enumeraciones, tipos de entrada, uniones, escalares | — |
| Terraform / HCL (`terraform`) | `.tf` `.hcl` | Estructural | bloques `resource`, `data`, `module`, `variable`, `output`, … como secciones | — |
| Dockerfile (`dockerfile`) | `Dockerfile`, `Dockerfile.*`, `Containerfile`, `*.dockerfile` | Estructural | etapas de compilación (`FROM … AS …`) como secciones | imágenes base (externas) |
| Makefile (`makefile`) | `Makefile`, `GNUmakefile`, `*.mk` | Estructural | objetivos | `include` |
| CMake (`cmake`) | `CMakeLists.txt`, `*.cmake` | Estructural | `function`, `macro` | `include()` |
| Archivos por lotes de Windows (`batch`) | `.bat` `.cmd` | Texto | etiquetas como secciones | — |
| YAML (`yaml`), JSON (`json`), TOML (`toml`), INI/propiedades (`ini`) | `.yml` `.yaml`, `.json` `.jsonc`, `.toml`, `.ini` `.cfg` `.conf` `.properties` `.editorconfig` | Configuración | — | — |
| Plantillas .env (`dotenv`) | `.env.example`, `.env.sample`, `.env.template`, `.env.dist` | Configuración | — | — |
| Manifiestos de compilación (`msbuild`, `solution`, `gomod`, `maven`) | `.csproj` `.fsproj` `.vbproj` `.props` `.targets`, `.sln` `.slnx`, `go.mod` `go.work`, `pom.xml` | Configuración + manifiestos de compilación | subproyectos (véase más abajo) | dependencias de proyectos y paquetes |
| Markdown (`markdown`), texto (`text`), HTML (`html`), SVG (`svg`), Mermaid (`mermaid`) | véase [Arquitectura](./architecture.md#the-indexing-pipeline) | analizadores de documentación | secciones, tablas y relaciones documentadas, diagramas, enlaces | enlaces |

Orden de detección: nombre de archivo conocido (`Dockerfile`, `Makefile`, `CMakeLists.txt`, `Gemfile`, ...), después la extensión y, por último,
para los archivos sin extensión de `scripts/`, `script/` y las carpetas de hooks de Git, la línea shebang (`#!/usr/bin/env python3`).

Los plugins pueden añadir analizadores para más lenguajes; Protocol Buffers (`.proto`) es el plugin de
ejemplo (`samples/ContextIndex.Samples.ProtoAnalyzer`, [Plugins](../administration/plugins.mdx)) y no se analiza con ningún analizador integrado. Un analizador de plugin con una prioridad superior a
la del analizador genérico integrado (50) proporciona el título, las secciones y los fragmentos de un archivo; las entidades y relaciones de todos los analizadores
aplicables se combinan.

## Claves y el grafo {#keys-and-the-graph}

- Un archivo basado en módulos (TypeScript, JavaScript, Python, Go, Rust, Ruby, Lua, shell, ...) tiene una entidad `library:{module id}`; su identificador de
  módulo es la ruta con puntos (`src/orders/service.ts` → `src.orders.service`). Los archivos de índice representan su directorio (`index.ts`,
  `__init__.py`, `mod.rs`, `init.lua` de Lua); los archivos de Go comparten el módulo de su directorio (paquete); las rutas de Rust comienzan por debajo de `src/`,
  y las de Perl y Ruby, por debajo de `lib/`.
- Las claves de los símbolos utilizan el identificador de módulo del archivo (`type:src.orders.service.invoicecalculator`,
  `method:src.orders.service.invoicecalculator.totalof`), la declaración de paquete o espacio de nombres para Java, Kotlin, Scala, Groovy,
  PHP y Perl (`type:com.acme.orders.orderservice`), o se asignan globalmente para C/C++, Ruby, Swift y GraphQL
  (`type:shop.model.order`, a partir de los espacios de nombres).
- Las relaciones `imports` van desde la biblioteca del archivo (o su documento) hasta el módulo importado. Las importaciones relativas se resuelven de forma exacta al
  archivo importado; el enlazador resuelve los nombres de módulo absolutos (`app.models`, `github.com/acme/shop/internal/db`) por el sufijo
  del nombre (`resolution: name`); las bibliotecas estándar y los paquetes de terceros apuntan a claves `package:{ecosystem}/{name}` (`npm`,
  `node`, `python`, `go`, `rust`, `swift`, `c`, `jvm`, `docker`, `nuget`) y cuentan como *externos*, no como elementos sin resolver.
- Las relaciones `inherits` / `implements` van desde un tipo hasta sus tipos base por nombre y las resuelve el enlazador.
- Las relaciones `calls` (a funciones, métodos y constructores) y `uses` (tipos instanciados) de los lenguajes de Tree-sitter van desde la
  declaración que realiza la llamada (o la biblioteca del archivo para el código a nivel de archivo) hasta la clave exacta del destino; son los mismos tipos de relación que registra el analizador de C#,
  por lo que el análisis de impacto y `trace_dependencies` las siguen. Solo se registran cuando el destino existe, por lo que nunca aparecen
  como sin resolver ([Tree-sitter](#tree-sitter)).

El grafo de archivos (`/graph/files`, MCP `get_file_dependencies`) muestra estas importaciones como dependencias a nivel de archivo.

## Manifiestos de compilación y estructura del proyecto {#build-manifests-and-project-structure}

El analizador de manifiestos de compilación (`manifests`, un analizador de corpus: ve todos los manifiestos de una carpeta de origen a la vez) convierte las soluciones,
los archivos de proyecto y los manifiestos de paquetes en **subproyectos** y sus dependencias. Es determinista: no se ejecuta ninguna herramienta de compilación, gestor de paquetes
ni Gradle, no se descarga nada, no se evalúan las condiciones (prevalece un valor incondicional) y solo se sustituyen las referencias simples `$(Property)` /
`${property}`. De los archivos mal formados se extrae lo que aún resulta reconocible y se genera una advertencia.

| Ecosistema | Archivos | Extrae |
|---|---|---|
| .NET | `.sln` (texto), `.slnx` (XML), `.csproj` `.fsproj` `.vbproj`, `Directory.Build.props`, `Directory.Packages.props` | solución → proyectos con carpetas de solución; por proyecto: SDK (Web, Worker, Razor, Aspire, ...), tipo de salida, frameworks de destino, nombre del ensamblado, espacio de nombres raíz, `IsPackable`, proyecto de pruebas (`IsTestProject`, paquetes de SDK/framework de pruebas, nombres `*.Tests`), lenguaje; `ProjectReference` (exacta, por ruta); `PackageReference` con versiones del elemento, de `VersionOverride` o del archivo `Directory.Packages.props` más cercano (gestión centralizada de paquetes); propiedades y referencias incondicionales a paquetes heredadas de los archivos `Directory.Build.props` situados por encima del proyecto |
| npm / pnpm / yarn | `package.json`, `pnpm-workspace.yaml` | nombre, versión, `workspaces` (patrones glob, exclusiones con `!`) o la lista `packages` de pnpm; dependencias entre paquetes del espacio de trabajo (protocolo `workspace:`, rutas `file:`/`link:` o una dependencia del nombre de un miembro); otras dependencias como paquetes con versión y ámbito (desarrollo, pares, opcional); tipo a partir de `bin` (consola), frameworks web (Next.js, Express, Nest, ...), Electron (escritorio) |
| Dart / Flutter | `pubspec.yaml`, `melos.yaml` | nombre, versión, descripción, miembros de `workspace:` de pub, patrones glob de `packages` de Melos, dependencias `path:`, dependencias alojadas/de Git; aplicaciones Flutter (SDK `flutter` y `publish_to: none`) |
| Go | `go.mod`, `go.work` | ruta del módulo, versión de Go, `require` (con `// indirect`), destinos locales de `replace`, directorios de `use` de `go.work` |
| Rust | `Cargo.toml` | paquete, edición, patrones glob de `members`/`exclude` del espacio de trabajo, dependencias `path` y `workspace = true` (también dependencias `package =` con otro nombre), tablas `[dependencies.x]`, dependencias específicas de un destino, de desarrollo y de compilación |
| Java / Kotlin | `pom.xml`; `settings.gradle(.kts)`, `build.gradle(.kts)` | Maven: coordenadas, empaquetado, `<modules>`, dependencias directas con ámbito, propiedades `${…}`; Gradle (expresiones regulares, en la medida de lo posible): `rootProject.name`, `include` (y sustituciones de `projectDir`), dependencias `project(':x')` y `projects.x` con seguridad de tipos, dependencias `group:artifact:version`, plugins (application, Android, Spring Boot) |
| Python | `pyproject.toml` | `[project]` de PEP 621 (nombre, versión, dependencias, dependencias opcionales, scripts), `[dependency-groups]`, Poetry (dependencias y grupos de `[tool.poetry]`, dependencias `path`), espacios de trabajo de uv (`[tool.uv.workspace]`, `[tool.uv.sources]`); nombres comparados tras normalizarlos según PEP 503 |

**Modelo del grafo.** Cada subproyecto, solución y espacio de trabajo es una entidad del tipo existente `module` (no se añade un tipo nuevo). Claves:
`module:{name}` para proyectos y paquetes (el nombre del archivo de proyecto sin extensión, el nombre de npm/pub/crate/Python, la ruta del módulo de Go,
el artifactId de Maven, el último segmento de la ruta de Gradle); las claves de las soluciones y los espacios de trabajo sin nombre de paquete propio se basan en la ruta,
`module:{source}/{manifest path}` (por ejemplo, `module:repo/advanced-calculator.sln`); a dos unidades con el mismo nombre en una carpeta se les añade
su directorio (`module:app@samples/app`). Propiedades: `ecosystem` (`dotnet`, `npm`, `dart`, `go`, `rust`, `maven`, `gradle`,
`python`), `moduleType` (`solution`, `workspace`, `project`), `projectType` (`web`, `worker`, `console`, `desktop`, `app`, `apphost`,
`test`, `library`, `solution`, `workspace`), `directory` y `source` (cada archivo indexado por debajo del directorio pertenece al subproyecto;
prevalece el más profundo), `manifest`, `isTest`, `containerOnly` y, según el ecosistema, `frameworks`, `sdk`, `outputType`, `assemblyName`,
`rootNamespace`, `isPackable`, `language`, `version`, `groupId`, `packaging`. Relaciones, todas *verificadas* en las carpetas de código:

| Relación | Desde → hasta | Propiedades |
|---|---|---|
| `contains` | solución/espacio de trabajo → subproyecto | `folder` (carpeta de solución) |
| `depends_on` | subproyecto → subproyecto | `via` (`ProjectReference`, `workspace`, `path`, `replace`, `project()`, `name`), `scope`, `version` |
| `references` | subproyecto → `package:{nuget, npm, pub, go, rust, maven, python}/{name}` (externo, nunca sin resolver) | `version`, `versionSource` (`central`, `project`), `scope` |

`depends_on` es un tipo de dependencia, por lo que `trace_dependencies`, `analyze_impact` y el mapa de arquitectura lo siguen; los subproyectos aparecen
como componentes `module` del mapa de arquitectura. `get_project_structure` de MCP, la herramienta de estructura del chat y la sección *Estructura* de
la página del proyecto leen estos hechos ([Herramientas MCP](../mcp/tools.md), [Chat de IA](../user-guide/ai-chat.mdx)).

**Solo se extrae la estructura.** Se leen los nombres, las versiones, las rutas y las listas de miembros; ningún otro valor del manifiesto (propiedades como claves de API
o cadenas de conexión, scripts de npm, `publishConfig`, credenciales de repositorios) se convierte en una propiedad de entidad o relación. La configuración de los gestores de paquetes
que puede contener credenciales de fuentes de paquetes (`nuget.config`, `.npmrc`, `.yarnrc`, `.pypirc`, `pip.conf`, `credentials.toml` de Cargo,
`settings-security.xml` de Maven y `.m2/`) nunca se indexa (véase *Secretos*). Los propios manifiestos se indexan como archivos de
configuración (fragmentos por ruta de claves; los archivos XML, por elemento) y se pueden buscar como otros archivos; el chat oculta los valores que parecen secretos.

**Límites.** No se detectan los miembros de un monorepositorio situados por debajo de una carpeta excluida. Los espacios de trabajo de `packages/*` (npm, pnpm, Yarn, Lerna, Turborepo,
Melos) se indexan: la exclusión predeterminada `**/packages/*.[0-9]*.[0-9]*/` solo oculta las carpetas de paquetes de la carpeta
`packages/` del sistema antiguo de NuGet (`packages/Newtonsoft.Json.13.0.1/`, con nombres de la forma `<Id>.<Version>`); una carpeta de NuGet restaurada con `-ExcludeVersion`
(`packages/Newtonsoft.Json/`) necesita su propia exclusión. No se cubren la lógica de Gradle que va más allá de los patrones reconocidos (catálogos de versiones, plugins de convenciones, `buildSrc`),
las condiciones de MSBuild, las importaciones distintas de `Directory.*.props` ni los puntos de entrada que solo aparecen en el código (un `src/main.rs` de Rust, un
`package main` de Go); `get_project_structure` añade puntos de entrada *inferidos* a partir de funciones `main` y clases `Program` dentro de un
subproyecto.

## Fragmentos {#chunks}

Los fragmentos de código siguen las declaraciones (a partir del árbol sintáctico para los lenguajes de Tree-sitter): cada tipo, miembro y función de nivel superior inicia un segmento junto con los comentarios y
las anotaciones situados justo encima; su ruta de encabezados indica el nombre de la declaración (`OrderService > save`); los fragmentos vecinos pequeños se combinan hasta alcanzar el
tamaño objetivo del fragmento (*Configuración → Tamaño objetivo de fragmento (caracteres)*) y los cuerpos grandes se dividen por las líneas en blanco, sin superar nunca el tamaño máximo.
Los fragmentos de configuración siguen las claves; las entradas que superan el tamaño objetivo se dividen por sus claves secundarias.

## Secretos {#secrets}

Los archivos que suelen contener secretos nunca se indexan, con independencia de la configuración de extensiones o de la lista de extensiones propia de una carpeta:
`.env` y `.env.*` (excepto las plantillas anteriores), claves privadas y almacenes de claves (`.pem`, `.key`, `.p12`, `.pfx`, `.jks`,
`.keystore`, `.ppk`, ...), claves SSH del estilo de `id_rsa`, `.npmrc`, `.pypirc`, `.netrc`, `.pgpass`, `.git-credentials`, `.htpasswd`,
`credentials.json`, `client_secret.json`, `local.settings.json`, `nuget.config`, `.yarnrc`, `pip.conf`, `credentials.toml`,
`settings-security.xml`, archivos de estado y variables de Terraform (`.tfstate`, `.tfvars`),
archivos bajo `.ssh/`, `.gnupg/`, `.aws/`, `.azure/`, `.kube/`, `.m2/` y archivos de configuración con nombres que indican secretos (`secrets.json`,
`app.secrets.yaml`). Los archivos de configuración como `appsettings.json` o `compose.yaml` se indexan; mantenga las credenciales fuera de ellos
(utilice variables de entorno o un almacén de secretos). El chat oculta los valores que parecen secretos en los pasajes que envía a un modelo ([Chat de IA](../user-guide/ai-chat.mdx)).

## Nuevo análisis tras una actualización {#re-analysis-after-an-upgrade}

Las versiones de los analizadores forman parte de la huella del analizador de cada documento. Los archivos de los lenguajes que se acaban de incorporar se analizan en la
siguiente ejecución; los archivos de los formatos con analizadores específicos (C#, SQL, Dart, Markdown, texto, HTML/SVG, Mermaid) conservan su huella
y no se vuelven a analizar. La versión con el analizador Tree-sitter vuelve a analizar los archivos de TypeScript, JavaScript, Python, Java y Go una vez
(sus analizadores cambiaron de `code` a `tree-sitter` y `tree-sitter-calls`); todos los demás archivos conservan su huella. La versión con
Tree-sitter para todos los lenguajes (`tree-sitter` y `tree-sitter-calls` 1.1.0, `code` 1.1.0) vuelve a analizar cada archivo de código una vez, incluidos los de
los lenguajes que siguen siendo estructurales; los archivos de configuración, documentación, C#, SQL y Dart conservan su huella. Desactivar el
analizador (`CONTEXTINDEX_TREE_SITTER=0`) o utilizar una plataforma sin la biblioteca nativa hace que estos archivos se vuelvan a analizar de forma estructural, de nuevo una sola vez. El analizador de manifiestos de compilación solo se aplica a los archivos de manifiesto: tras la actualización, la siguiente ejecución analiza los
archivos `package.json`, `Cargo.toml`, `pyproject.toml`, `pubspec.yaml` y Gradle una vez más y añade los nuevos archivos de manifiesto (`.sln`,
`.csproj`, `.props`, `go.mod`, `pom.xml`); todos los demás archivos conservan su huella. El cambio de configuración de una actualización de este tipo se describe en [Actualización](../installation/upgrading.md).

## Tree-sitter {#tree-sitter}

TypeScript/TSX, JavaScript (con JSX), los bloques `<script>` de los componentes Vue y Svelte, Python, Java, Go, Rust, PHP, Ruby, C, C++,
Scala, los scripts de shell, Haskell y Julia se analizan mediante árboles sintácticos de [Tree-sitter](https://tree-sitter.github.io/) (analizador
`tree-sitter`, prioridad 60, por encima del analizador estructural). Utiliza **TreeSitter.DotNet 1.3.0** (MIT): la vinculación para .NET con el entorno de ejecución nativo de
Tree-sitter 0.26.3 y gramáticas precompiladas para win-x64/arm64, linux-x64/arm64 y osx-x64/arm64. Otras vinculaciones para .NET no
resultaban adecuadas: forks sin código fuente público, paquetes por lenguaje cuya última actualización fue en 2023 o una biblioteca nativa de 464 MB por plataforma con todas
las gramáticas enlazadas. Solo se distribuyen el entorno de ejecución y las quince gramáticas que carga el analizador (`typescript`, `tsx`, `javascript`, `python`, `java`,
`go`, `rust`, `php`, `ruby`, `c`, `cpp`, `scala`, `bash`, `haskell`, `julia`), y únicamente las copias de la plataforma de destino
(`Directory.Build.targets`, comprobado por `scripts/release/check-cli-tool-packages.py`).

*Administración → Plugins → Lenguajes compatibles* muestra, para cada lenguaje, el nivel que se aplica en el equipo — *Compilador
(Roslyn/ScriptDom)*, *Analizador del lenguaje* (Dart), *Sintáctico (Tree-sitter)*, *Estructural*, *Configuración* o *Texto* — junto con los analizadores, las
gramáticas y lo que se extrae (declaraciones, importaciones, llamadas, llamadas entre archivos), así como si el entorno de ejecución de Tree-sitter está activo. Un
lenguaje de Tree-sitter cuya gramática no se haya cargado, o todos ellos cuando se haya establecido la opción de desactivación, muestra *Estructural* con el motivo (por ejemplo,
`tree-sitter-rust: DllNotFoundException: …` o `CONTEXTINDEX_TREE_SITTER=0`).

**Las claves se mantienen.** El árbol sintáctico se convierte al modelo de declaraciones del analizador estructural y se construye con el mismo código, de modo que
las claves de las entidades, sus tipos, las secciones, las reglas de fragmentación y las relaciones de importación siguen el esquema anterior; la búsqueda, el grafo, MCP y los enlaces existentes siguen
funcionando. Qué cambia:

- **Rangos exactos**: los decoradores y las anotaciones de varias líneas pertenecen a su declaración; una clase de TypeScript con parámetros de tipo
  de varias líneas (`class Hono<E extends Env = Env, S extends Schema = {}> {`) conserva sus miembros (los patrones por líneas la daban por terminada en `{}`); un
  método de Go que devuelve `<-chan struct{}` conserva su cuerpo; una función de Python con un argumento de cadena de documentación en la columna 0 termina donde corresponde.
- **Sin declaraciones falsas**: las funciones, los tipos y las clases declarados dentro de cuerpos de funciones o callbacks (`describe(() => { function
  setup() {} })`) son locales y no se convierten en entidades; no se extrae nada de comentarios ni cadenas; se detectan los nombres que son palabras clave en otros contextos (`func function()` en Go).
- **Más declaraciones**: definiciones de tipos de Go en grupos `type ( … )`, funciones CommonJS de JavaScript (`exports.parse = function …`,
  `app.listen = function listen() …`, con la clave `function:{module}.app.listen`), métodos `default` y bloques impl de Rust cuyo encabezado ocupa
  varias líneas, métodos de PHP en la misma línea que su interfaz o trait, setters de Ruby (`def total=`) y `private def`, especializaciones de plantillas de C++
  (con claves como las de su plantilla) y operadores de conversión, métodos de instancias de Haskell, funciones cortas de Julia (`f(x) = …`).
- **Componentes**: los bloques de script de un componente Vue o Svelte se analizan como TypeScript (`lang="ts"`/`"tsx"`) o JavaScript; las demás
  líneas quedan en blanco para el analizador sintáctico, por lo que los números de línea son los del componente, y la plantilla, el script y el estilo se mantienen como secciones y fragmentos (la
  plantilla como texto). Las importaciones entre componentes y módulos (`import Row from './Row.vue'`) se resuelven en ambos sentidos.
- **Particularidades de la resolución de llamadas según el lenguaje**: `this` implícito en Java, Scala, Ruby y C++ (las llamadas sin calificar se buscan primero entre los métodos de los
  tipos contenedores y base); `self`, `Self::`, `$this->`, `@field`, `self::`/`static::`/`parent::`; rutas de módulos y espacios de nombres
  (`util::run()`, `shop::model::helper()`, `Shop::Order.build`, `M.lookup`, `Base.show`); el tipo de un miembro declarado fuera de su tipo
  (receptores de Go, bloques impl de Rust, miembros de C++ definidos fuera de la declaración del tipo); nombres de importaciones con comodines (`from x import *` de Python, `use a::*` de Rust, Scala
  `import a._`, importaciones de Haskell sin lista, `using`/`include` de Julia, `source` de shell); un constructor definido fuera de la declaración del tipo en el archivo
  mientras su tipo se declara en un encabezado.
- **Llamadas**: relaciones `calls` y `uses` (como las que genera el analizador de C#). Dentro de un archivo las resuelve el análisis del archivo; entre los archivos
  de una carpeta de origen lo hace el analizador de corpus `tree-sitter-calls` (ve todos los archivos, por lo que solo escribe una relación cuando el destino
  existe: no hay relaciones sin resolver). Se resuelven las llamadas a funciones del módulo/paquete, a nombres vinculados mediante importaciones (también a través de
  reexportaciones en `__init__.py`, `index.ts` y `export { a as b }`), a métodos de `this`/`self`, de parámetros, campos y variables con un
  tipo declarado o construido (tipos de Java y TypeScript, anotaciones de Python y `self.x = Repo(...)`, receptores, campos de estructuras y
  literales compuestos de Go), a métodos heredados a través de los tipos base resueltos, a funciones de módulos importados (`render.JSON()`, `utils.slug()`) y a
  `this.x()` dentro de funciones de objetos CommonJS. No se resuelven las llamadas a paquetes externos a la carpeta (npm, PyPI, el JDK, módulos de Go) ni el despacho
  dinámico. El grafo de llamadas reutiliza la sintaxis de los archivos analizados en la misma ejecución; después de un cambio, vuelve a analizar sintácticamente los
  demás archivos de estos lenguajes de la carpeta (aproximadamente 1 ms por archivo).

**Análisis alternativo.** El analizador solo se hace cargo de un archivo cuando el entorno de ejecución nativo y la gramática del archivo se cargan en el equipo. En una plataforma que carezca de
ellos (por ejemplo, linux-musl, win-x86), cuando falta un archivo nativo o está dañado, o con la variable de entorno
`CONTEXTINDEX_TREE_SITTER=0` (también `false`, `off`, `no`), todos los archivos se analizan con el analizador estructural exactamente como antes. Para cada archivo
se utiliza el analizador estructural, con un diagnóstico informativo, cuando el archivo supera los 2 000 000 de caracteres, el analizador sintáctico
falla o los errores de sintaxis ocultan una declaración que el analizador estructural detecta (otro dialecto como Flow o Python 2, o una carencia de la gramática:
la gramática de TypeScript no acepta firmas de llamada genéricas sin punto y coma en una interfaz). Una declaración que la recuperación de errores
haya truncado recibe la línea final del análisis estructural. En C y C++, un error de sintaxis afecta a todo el nodo que lo contiene, porque las macros cambian el
significado de lo que sigue (`FMT_BEGIN_NAMESPACE namespace detail {` se interpreta como una función llamada `namespace`): estos archivos se analizan
estructuralmente. El grafo de llamadas de la misma ejecución no vuelve a analizar sintácticamente un archivo para el que se haya recurrido al análisis alternativo.

**Mediciones (primera versión, cinco lenguajes)** en los proyectos de ejemplo de la documentación (FastAPI, Gin, Spring PetClinic) y dos proyectos de JavaScript/TypeScript (Hono,
Express); todos los archivos de los cinco lenguajes, con el analizador estructural antes y los analizadores de Tree-sitter después:

| Proyecto (archivos) | Declaraciones antes → después | Rangos corregidos | Llamadas/usos después (todos resueltos) | Búsqueda por palabras clave |
|---|---|---|---|---|
| FastAPI, Python (1233) | 6017 → 6019 | 854 (decoradores de varias líneas, argumentos de cadenas de documentación) | 1288 dentro de archivos, 4666 entre archivos | 2 de 9 consultas mejoran, ninguna empeora |
| Gin, Go (98) | 1473 → 1474 | 1 (`Done() <-chan struct{}`) | 1055 dentro de archivos, 1122 entre archivos | 9 consultas sin cambios |
| Spring PetClinic, Java (50) | 241 → 242 | 5 (anotaciones) | 38 dentro de archivos, 257 entre archivos | 7 consultas sin cambios |
| Hono, TypeScript (433 + 1 JS) | 1884 → 1593: 430 funciones y tipos locales dejan de estar en el nivel de archivo, se detectan 139 miembros (2 archivos recurren al análisis alternativo) | 46 | 1007 dentro de archivos, 1054 entre archivos | 2 de 10 consultas mejoran (un fragmento de método pasa de la posición 11 a la 1), ninguna empeora |
| Express, JavaScript (142) | 79 → 126: se detectan 71 funciones CommonJS, se descartan 24 funciones locales | 0 | 318 dentro de archivos, 20 entre archivos | 1 de 7 consultas mejora, 1 empeora (`lib/view.js` pasa de la posición 1 a la 2, detrás del fragmento de `app.render` que busca las vistas) |

No cambió ninguna relación de importación. Los fragmentos de FastAPI, Gin y PetClinic mantienen su número y tamaño; Hono tiene un 14 % menos de fragmentos, de mayor tamaño (media
822 → 959 caracteres, percentil 95 de 2312 → 2332) porque las funciones locales ya no inician fragmentos, y Express un 6 % más (las funciones
CommonJS inician fragmentos). Hay menos fragmentos encabezados únicamente por el nombre del archivo (Hono 32 % → 23 %, Express 37 % → 31 %, FastAPI 21 % → 19 %):
los fragmentos de las declaraciones corregidas incluyen la ruta de su declaración. La búsqueda se ejecutó en modo de palabras clave (posición del archivo esperado y
posición del fragmento que contiene una declaración determinada). Una muestra de 30 relaciones comprobadas con las líneas del código fuente resultó correcta en todos los casos.

**Coste (primera versión, seis gramáticas).** El análisis tarda aproximadamente 0.5 ms más por archivo (análisis sintáctico de 6 a 10 MB/s, más el grafo de llamadas); una indexación completa mediante la CLI de estos
proyectos (solo palabras clave, sin embeddings; la mejor de tres ejecuciones en un equipo con carga) tardó 20.1 → 20.7 s para FastAPI con su documentación,
5.0 → 6.0 s para Hono, 1.8 → 2.5 s para Gin y 1.5 → 1.8 s para PetClinic (Express dentro del margen de ruido); la fase del grafo de llamadas ocupa entre 0.1 y
0.3 s de ese tiempo. El pico del conjunto de trabajo de la CLI aumentó entre 8 y 26 MB (hasta entre 178 y 257 MB). Los archivos de versión crecen por plataforma aproximadamente entre 9 y 10 MB sin comprimir (el entorno de ejecución y
las gramáticas en `web/` y `cli/`) y entre 1.1 y 1.9 MB comprimidos (zip de win-x64 de 197.0 MB, +1.86 MB medidos); los paquetes de la herramienta CLI específicos de RID crecen entre
4.6 y 5.1 MB instalados y entre 0.6 y 1.0 MB comprimidos. El paquete completo habría ocupado aproximadamente 70 MB por plataforma.

**Todos los lenguajes (versión 1.1.0).** Cada lenguaje de programación cuya gramática distribuye la vinculación para las seis plataformas se midió en un
proyecto público real (clonación superficial; todos los archivos del lenguaje; analizador estructural antes, Tree-sitter después; declaraciones sin
las entidades `library` por archivo; «dentro de archivos» corresponde a las relaciones `calls`/`uses` del analizador de archivos y «entre archivos» a las del grafo de llamadas; el tiempo de indexación es el
mejor de tres ejecuciones de la CLI para todo el proyecto, solo con palabras clave, en un equipo con carga, por lo que las diferencias inferiores a un segundo son ruido):

| Lenguaje | Proyecto (archivos) | Decisión | Declaraciones antes → después | Rangos corregidos | Llamadas/usos dentro de archivos, entre archivos | Archivos con análisis alternativo | Tiempo de indexación desactivado → activado |
|---|---|---|---|---|---|---|---|
| Rust | ripgrep (105) | Tree-sitter | 3433 → 3501: se detectan 84 (métodos `default`, bloques impl con cláusulas `where`), se eliminan 16 falsos positivos (declaraciones en cadenas) | 47 | 3158 / 546 | 0 | 5.9 → 5.9 s |
| PHP | Slim (125) | Tree-sitter | 863 → 863 (mismas claves) | 0 | 164 / 1380 | 0 | 2.4 → 3.6 s |
| Ruby | Rack (98) | Tree-sitter | 946 → 957: se detectan 243, se eliminan 232 incorrectas (los patrones por líneas daban por terminada una clase en un setter `def x=`) | 24 | 1091 / 506 | 0 | 3.8 → 4.0 s |
| C | jq (49) | Tree-sitter | 1057 → 1059: tipos de retorno en una línea propia, la definición en lugar del prototipo | 16 | 751 / 269 | 8 (macros) | 4.6 → 5.9 s |
| C++ | \{fmt\} (48 + 27 encabezados) | Tree-sitter | 3040 → 3054: especializaciones de plantillas y sus miembros, `operator bool` | 23 | 378 / 54 | 24 (encabezados con muchas macros) | 6.4 → 12.8 s¹ |
| Scala | os-lib (61) | Tree-sitter | 688 → 673: las declaraciones `def` locales y los métodos de clases anónimas dejan de ser miembros | 46 | 287 / 120 | 0 | 3.0 → 2.8 s |
| Shell | bats-core (54) | Tree-sitter | 147 → 147 | 0 | 67 / 0 | 0 | 2.9 → 3.9 s |
| Vue | VitePress (76 `.vue`) | Tree-sitter | 56 → 57 | 0 | 39 / 51 hacia los módulos de TypeScript | 0 | 13.6 → 11.5 s |
| Svelte | shadcn-svelte (2154 `.svelte` + 1192 TS/JS) | Tree-sitter | 1588 → 1570: se descartan los cierres locales | 77 | 1417 / 416 | 0 | 65.3 → 66.4 s |
| Haskell | Hakyll (81) | Tree-sitter (nuevo lenguaje) | sin indexar → 672 (el perfil estructural alternativo detecta 558) | 542 (una función abarca su firma y todas sus ecuaciones) | 270 / 403 | 0 | — |
| Julia | DataFrames.jl (73) | Tree-sitter (nuevo lenguaje) | sin indexar → 734 (el perfil alternativo detecta 399) | 107 | 2802 / 822 | 0 | — |

¹ Antes de que el grafo de llamadas omitiera los archivos que habían recurrido al análisis alternativo en la misma ejecución (su segundo análisis sintáctico consumía 1.2 s de ese tiempo).

Las posiciones en la búsqueda por palabras clave (la posición del fragmento que contiene una declaración determinada y la del archivo esperado, 16 consultas en ripgrep, Rack, jq,
os-lib y VitePress) no cambiaron. Una comprobación de 30 relaciones de llamada seleccionadas por proyecto (15 para VitePress) encontró el destino nombrado en
la línea del código fuente en todos los casos; las comprobaciones manuales de tipos de receptor (`self.wtr.get_mut()` de Rust a través de `RefCell<CounterWriter<W>>`, PHP
`$this->billing->charge()`, `o->total()` de C++ con `auto o = new Order()`) fueron correctas. El análisis tarda aproximadamente entre 2 y 6 veces lo que tarda el
análisis estructural (entre 0.3 y 1.8 s para estos proyectos, con Julia como el más lento, a 30 µs por línea), y el grafo de llamadas entre 0.01 y 0.3 s; las bases de datos de los
índices crecieron entre un 0 y un 15 % (las nuevas relaciones). Las versiones crecen por las nueve gramáticas: entre 21 y 22 MB sin comprimir por copia (web y CLI: aproximadamente
entre 42 y 44 MB por archivo) y entre 2.0 y 2.5 MB comprimidos por copia (aproximadamente entre 4 y 5 MB por archivo; win-x64 es el mayor); los paquetes de la herramienta CLI específicos de RID
crecen entre 21 y 22 MB instalados y entre 2.0 y 2.5 MB comprimidos. Por gramática en linux-x64: C++ 5.2 MB, Scala 3.9 MB, Haskell 3.7 MB, Julia
2.5 MB, Ruby 2.0 MB, Bash 1.3 MB, Rust 1.1 MB, PHP 1.1 MB, C 0.6 MB.

**Lenguajes que se mantienen como están**, y por qué:

| Lenguaje o formato | Gramática en la vinculación | Decisión |
|---|---|---|
| C# | todas las plataformas | Roslyn (modelo semántico, tipos resueltos) es mucho más exacto; sin cambios. |
| SQL | ninguna | ScriptDom (T-SQL) y el analizador sintáctico genérico de SQL; sin cambios. |
| Dart | ninguna | El analizador sintáctico específico de Dart; sin cambios. |
| Swift, TOML | solo Windows | Análisis estructural (Swift) y de configuración (TOML) en todas las plataformas, para que las funciones sean las mismas en todas ellas. Ningún paquete de nuget.org distribuye una gramática de Swift o TOML para las seis plataformas que se haya podido comprobar (las alternativas son una biblioteca nativa de 464 MB que lo incluye todo o compilaciones no oficiales), y no se puede incorporar de forma segura una gramática compilada para otro entorno de ejecución. |
| OCaml | no disponible para macOS | No es un lenguaje reconocido; dependería de la plataforma. |
| Kotlin, PowerShell, Lua, Perl, Groovy, YAML, … | ninguna | Analizador estructural o de configuración. Las comprobaciones puntuales con código real (square/kotlinpoet, Alamofire, lualine.nvim, posh-git) detectaron omisiones en Kotlin — parámetros de tipo anidados y tipos de receptor (`fun <reified T : Enum<T>> Collection<T>.f()`, `Map<String, Set<T>>.g()`), anotaciones con argumentos anidados o que ocupan varias líneas, nombres de clase entre acentos graves — que el analizador estructural (1.1.0) ahora detecta (15 → 10 de 2702 líneas de declaración sin entidad en kotlinpoet; las restantes son locales); Swift, Lua y PowerShell no omitieron nada salvo sobrecargas (una sola clave por diseño) y funciones locales. |
| JSON, HTML, CSS | todas las plataformas | Sin mejoras: JSON ya se divide en fragmentos por ruta de claves mediante un analizador sintáctico completo, HTML/SVG mediante AngleSharp (un analizador sintáctico completo de HTML5 que también lee los diagramas), y CSS no se indexa (los selectores aportan poco a la búsqueda y al grafo). |
| Plantillas integradas (ERB/EJS), JSDoc, Razor | todas las plataformas | No se indexan como lenguajes (`.erb`, `.ejs`, `.cshtml`, `.razor`); JSDoc se encuentra dentro de los comentarios de JavaScript, que forman parte de los fragmentos. |
| Agda | todas las plataformas | No se añade: es un asistente de demostración, principalmente con archivos de programación literaria (`.lagda.md`) que ya se indexan como Markdown. |
| Verilog/SystemVerilog | todas las plataformas | No se añade: es un lenguaje de descripción de hardware, y `.v` también es la extensión de Coq, por lo que no se pueden distinguir los archivos por su nombre. |
| CodeQL (QL) | todas las plataformas | No se añade: es un lenguaje de consulta para una única herramienta y rara vez forma parte de repositorios de aplicaciones. |


## Dónde está el código {#where-the-code-is}

| Analizador | Id | Prioridad | Código |
|---|---|---|---|
| Analizador de archivos C# (sintaxis) y analizador de corpus C# (Roslyn, incremental) | `csharp-syntax`, `csharp-roslyn` | 100 (archivo) | `src/ContextIndex.Analyzers/CSharp` |
| Archivos SQL y fragmentos SQL en la documentación | `sql`, `sql-fragment` | 100 | `src/ContextIndex.Analyzers/Sql` |
| Dart / Flutter | `dart` | 100 | `src/ContextIndex.Analyzers/Dart` |
| Markdown | `markdown` | 100 | `src/ContextIndex.Analyzers/Markdown` |
| HTML / SVG y fragmentos HTML | `html`, `html-fragment` | 100 | `src/ContextIndex.Analyzers/Html` |
| Archivos Mermaid y analizador sintáctico de diagramas Mermaid | `mermaid-file` | 100 | `src/ContextIndex.Analyzers/Mermaid` |
| Tree-sitter (TypeScript/TSX, JavaScript, Vue, Svelte, Python, Java, Go, Rust, PHP, Ruby, C, C++, Scala, shell, Haskell, Julia) y su grafo de llamadas | `tree-sitter`, `tree-sitter-calls` | 60 (archivo) | `src/ContextIndex.Analyzers/Code/TreeSitter` |
| Analizador estructural de código | `code` | 50 | `src/ContextIndex.Analyzers/Code/GenericCodeAnalyzer.cs` |
| Configuración | `config` | 50 | `src/ContextIndex.Analyzers/Code/ConfigFileAnalyzer.cs` |
| Manifiestos de compilación (corpus) | `manifests` | – | `src/ContextIndex.Analyzers/Manifests` |
| Texto sin formato | `text` | 10 | `src/ContextIndex.Analyzers/Text` |

`BuiltInAnalyzers` (`src/ContextIndex.Analyzers/BuiltInAnalyzers.cs`) enumera los analizadores integrados de contenido, corpus y fragmentos, así como los
analizadores sintácticos de diagramas; los hosts los registran como plugins, a través del `AnalyzerRegistry` del módulo de indexación. Cuando modifique un
analizador, incremente su `Version` para que los documentos existentes se analicen de nuevo, mantenga estables las claves de las entidades y añada pruebas con números de línea exactos
y certeza en `tests/ContextIndex.UnitTests/Analyzers` ([Pruebas](./testing.md)).

## Indicar un proyecto vinculado desde un plugin {#linked-project-targets}

Desde la versión 1.7 de la API de plugins, asigna a `ExtractedRelation.TargetProjectId` el identificador de un proyecto vinculado directamente desde el proyecto de origen. Declara `pluginApiMinorVersion: 7` en el manifiesto del plugin. El host busca una coincidencia exacta de `ToKey` en el proyecto de destino, aunque el proyecto de origen defina la misma clave. Si la clave no existe en el destino, el host no crea la relación (consulta [Las relaciones con una clave inexistente se descartan](#dropped-relations)). El host omite las relaciones con identificadores de proyecto no válidos o sin vínculo directo y anota un aviso en la ejecución de indexación. Omite `TargetProjectId` para aplicar las reglas predeterminadas. Los resultados entre proyectos requieren acceso de lectura a ambos.

## Comprobar claves en un proyecto vinculado {#linked-project-key-lookup}

Desde la versión 1.8 de la API de plugins, un analizador puede preguntar, antes de emitir una relación, si existen claves en un proyecto vinculado desde el proyecto que analiza. Declara `pluginApiMinorVersion: 8` en el manifiesto del plugin y llama a `LookupKeysAsync` en `context.LinkedProjects`, que ofrecen tanto `AnalysisContext` como `CorpusContext`. Una llamada acepta una lista de hasta 1000 claves, así que no la llames una vez por clave. Para cada clave distinta, la respuesta indica si existe y, en ese caso, su tipo de entidad.

La comprobación es de solo lectura y se limita estrictamente al proyecto que se analiza. Solo se lee un proyecto con el que está vinculado. Para cualquier otro identificador de proyecto, exista o no, la respuesta es `Linked = false` sin claves, de modo que un plugin no puede sondear otros proyectos. El vínculo es el único permiso necesario.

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

## Las relaciones con una clave inexistente se descartan {#dropped-relations}

El host no confía en que el plugin lo compruebe. Cuando un analizador asigna `TargetProjectId` y la clave no existe en ese proyecto, el host no crea la relación. Cuenta estas relaciones en el resumen de la ejecución de indexación (por ejemplo, `1 relations dropped: target missing in linked project`), anota un aviso por cada analizador en los diagnósticos de la ejecución (fase `link`) y registra el identificador del analizador en el log. Una relación descartada no es una referencia sin resolver: no aparece en ningún sitio, ni en el grafo ni en las listas de relaciones ni en el recuento de relaciones sin resolver.

El host conserva la relación descartada como registro inactivo y la comprueba de nuevo en cada ejecución de enlazado, como todas las relaciones. Si el proyecto vinculado se indexa más tarde y ya tiene la clave, la relación aparece. Si la clave desaparece del proyecto vinculado después de que existiera la relación, la ejecución del proyecto vinculado la descarta y la siguiente ejecución del proyecto que lo vincula informa del recuento. Una reconstrucción completa vuelve a analizar los archivos.

## Leer los vínculos del proyecto {#project-links}

Desde la versión 1.8, `context.LinkedProjects.Links` enumera los vínculos del proyecto que se analiza. Cada entrada contiene el identificador del otro proyecto, el tipo (`DependsOn`, `SharesDatabase` o `Related`) y la dirección: `Outgoing` cuando el proyecto analizado está vinculado al otro proyecto, `Incoming` cuando el otro proyecto está vinculado a él. La lista es una instantánea del inicio de la ejecución y nunca contiene vínculos entre otros proyectos. Las páginas de plugins reciben la misma información del proyecto actual ([Páginas de plugins](../administration/plugin-ui.mdx#project-links)).

## Páginas relacionadas {#related-pages}

- [Arquitectura: el proceso de indexación](./architecture.md#the-indexing-pipeline)
- [Referencia de herramientas MCP](../mcp/tools.md)
- [Buscar](../user-guide/search.mdx)

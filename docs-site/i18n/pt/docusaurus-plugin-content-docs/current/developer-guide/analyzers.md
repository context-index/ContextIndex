---
title: "Analisadores e linguagens"
description: "Que analisador trata cada ficheiro, a profundidade de cada linguagem, chaves de entidades e importações, manifestos de compilação e subprojetos, fragmentos, ficheiros com segredos e nova análise."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Cada ficheiro indexado é transformado num documento com fragmentos (unidades de recuperação com intervalos de linhas exatos), secções e, consoante a
linguagem, entidades (classes, funções, tabelas, ...) e relações (importações, herança, chamadas, ...). O analisador que trata um
ficheiro depende do seu nome e extensão; o tipo de documento (filtro `kind` da pesquisa, do MCP e da API) é o identificador da linguagem indicado abaixo.

## Profundidade {#depth}

| Profundidade | Significado |
|---|---|
| **Semântica** | Análise ao nível de um compilador: tipos resolvidos, membros, chamadas, endpoints, mapeamentos do EF Core (C# com Roslyn), DDL, triggers e procedimentos (SQL), o analisador sintático de Dart/Flutter. Os factos são *verificados*. |
| **Sintática (Tree-sitter)** | O analisador Tree-sitter (`tree-sitter`: TypeScript/TSX, JavaScript, scripts de Vue e Svelte, Python, Java, Go, Rust, PHP, Ruby, C, C++, Scala, shell, Haskell, Julia): uma árvore sintática fornece intervalos exatos das declarações (decoradores, anotações, cabeçalhos com várias linhas e parâmetros de tipo, tipos aninhados), sem declarações provenientes de comentários, cadeias de caracteres ou âmbitos locais, e relações `calls`/`uses` entre declarações — dentro de um ficheiro e, através do analisador do grafo de chamadas (`tree-sitter-calls`), entre os ficheiros de uma pasta de origem. As mesmas chaves, secções e fragmentos do analisador estrutural, ao qual recorre como alternativa por ficheiro ([Tree-sitter](#tree-sitter)). Os factos seguem as mesmas regras do analisador estrutural. |
| **Estrutural** | O analisador de código genérico (`code`): um analisador léxico mascara comentários e cadeias de caracteres, os padrões de declaração específicos de cada linguagem encontram tipos, funções, métodos e construtores com os respetivos intervalos de linhas (chavetas, indentação ou palavras-chave `end`), as importações tornam-se arestas do grafo e os fragmentos seguem as declarações. Não resolve tipos nem chamadas; as sobrecargas partilham uma chave. Os factos são *verificados* nas pastas de código (são lidos a partir do código-fonte) e *documentados* nas pastas de documentação. |
| **Configuração** | O analisador de configuração (`config`): fragmentos que têm em conta o caminho das chaves (`services > web > environment`) e secções para as chaves de primeiro e segundo nível; sem entidades. |
| **Texto** | Apenas fragmentos de parágrafos e títulos. |

## Linguagens {#languages}

| Linguagem (tipo) | Ficheiros | Profundidade | Símbolos | Importações → grafo |
|---|---|---|---|---|
| C# (`csharp`) | `.cs` | Semântica (Roslyn) | tipos, membros, chamadas, endpoints, EF Core | — (referências semânticas) |
| SQL (`sql`) | `.sql` | Semântica | tabelas, colunas, chaves, índices, vistas, triggers, procedimentos, funções | leituras/escritas |
| Dart / Flutter (`dart`) | `.dart` | Semântica (analisador sintático de Dart) | bibliotecas, classes, widgets, mixins, membros, clientes REST | `import`/`export`/`part` |
| TypeScript (`typescript`) | `.ts` `.tsx` `.mts` `.cts` | Sintática (Tree-sitter) | classes, interfaces, enumerações, aliases de tipos, espaços de nomes, funções, funções de seta, métodos, construtores; chamadas | `import`, `export … from`, `require()`, `import()` |
| JavaScript (`javascript`) | `.js` `.jsx` `.mjs` `.cjs` | Sintática (Tree-sitter) | como em TypeScript, mais funções CommonJS (`exports.parse = function …`, `app.listen = function …`) | como em TypeScript |
| Vue (`vue`), Svelte (`svelte`) | `.vue` `.svelte` | Sintática (Tree-sitter) | os blocos `<script>` analisados como TypeScript (`lang="ts"`) ou JavaScript com os números de linha do componente; blocos de template, script e estilo como secções, o template como texto; chamadas | como em TypeScript |
| Python (`python`) | `.py` `.pyi` `.pyw` | Sintática (Tree-sitter) | classes, funções, métodos, `__init__`; chamadas | `import`, `from … import` (importações relativas resolvidas; biblioteca padrão externa) |
| Java (`java`) | `.java` | Sintática (Tree-sitter) | classes, interfaces, enumerações, records, anotações, métodos, construtores; chamadas | `import` (tipos; `java.*` externo) |
| Kotlin (`kotlin`) | `.kt` `.kts` | Estrutural | classes, classes de dados/seladas/de enumeração, interfaces, objetos, membros de objetos companion, funções, funções de extensão (também com parâmetros de tipo aninhados e tipos recetores), aliases de tipos | `import` |
| Scala (`scala`) | `.scala` `.sc` | Sintática (Tree-sitter) | classes, classes case, traits, objetos (que partilham a chave da respetiva classe companion), enumerações, `def`, aliases de tipos; chamadas (também de métodos sem parâmetros) | `import` (incl. `{A, B => C}`, caracteres universais) |
| Groovy / Gradle (`groovy`) | `.groovy` `.gradle`, `Jenkinsfile` | Estrutural | classes, traits, métodos; blocos DSL de nível superior (`dependencies { }`) como secções | `import` |
| Go (`go`) | `.go` | Sintática (Tree-sitter) | estruturas, interfaces, definições de tipos (também em grupos `type ( … )`), funções, métodos (por recetor); chamadas | `import` (biblioteca padrão externa) |
| Rust (`rust`) | `.rs` | Sintática (Tree-sitter) | estruturas, enumerações, uniões, traits (supertraits), membros de `impl` (também com cabeçalhos de várias linhas), funções, aliases de tipos, `mod { }`, `macro_rules!`; chamadas | árvores de `use` (`crate::`, `self::`, `super::`), `mod x;`; `std` e crates externos |
| PHP (`php`) | `.php` | Sintática (Tree-sitter) | classes, interfaces, traits, enumerações, funções, métodos (também na linha do respetivo tipo); chamadas | `use` (tipos), `require`/`include` |
| Ruby (`ruby`) | `.rb` `.rake` `.gemspec`, `Gemfile`, `Rakefile`, … | Sintática (Tree-sitter) | módulos, classes, métodos (incl. `self.`, setters, métodos *endless*, `private def`); chamadas | `require`, `require_relative` |
| Swift (`swift`) | `.swift` | Estrutural | classes, estruturas, enumerações, protocolos, atores, extensões (os membros pertencem ao tipo), funções, inicializadores, aliases de tipos | `import` (externo) |
| C (`c`), C++ (`cpp`) | `.c` `.h`, `.cpp` `.cc` `.cxx` `.hpp` `.hh` `.hxx` | Sintática (Tree-sitter; os cabeçalhos C com declarações C++ usam a gramática de C++) | espaços de nomes, classes, estruturas, uniões, enumerações, `typedef`, templates, funções, membros, operadores de conversão, definições fora da classe (`Foo::bar`); chamadas | `#include "…"` (local), `<…>` externo |
| Scripts C# (`csharp-script`) | `.csx` | Estrutural | classes, records, métodos, funções de nível superior | `#load`, `#r "nuget: …"` |
| Shell (`shell`) | `.sh` `.bash` `.zsh` `.ksh`, scripts sem extensão com shebang | Sintática (Tree-sitter; estrutural para scripts sem extensão) | funções; chamadas, também de funções de scripts carregados com source | `source`, `.` |
| Haskell (`haskell`) | `.hs` | Sintática (Tree-sitter) | tipos de dados, newtypes, sinónimos de tipos, classes de tipos, métodos de instância (por tipo), funções com a respetiva assinatura e todas as equações; chamadas | `import` (listas, aliases qualificados) |
| Julia (`julia`) | `.jl` | Sintática (Tree-sitter) | módulos, estruturas, tipos abstratos, funções e macros (também `f(x) = …`); chamadas | `using`, `import`, `include` |
| PowerShell (`powershell`) | `.ps1` `.psm1` `.psd1` | Estrutural | funções, classes, métodos, construtores, enumerações | dot-sourcing, `Import-Module`, `using module` |
| Lua (`lua`) | `.lua` | Estrutural | funções, funções de tabelas (`M.new`, `M:save`) | `require` |
| Perl (`perl`) | `.pl` `.pm` | Estrutural | pacotes, sub-rotinas | `use`, `require` |
| GraphQL (`graphql`) | `.graphql` `.gql` | Estrutural | tipos, interfaces, enumerações, tipos de entrada, uniões, escalares | — |
| Terraform / HCL (`terraform`) | `.tf` `.hcl` | Estrutural | blocos `resource`, `data`, `module`, `variable`, `output`, … como secções | — |
| Dockerfile (`dockerfile`) | `Dockerfile`, `Dockerfile.*`, `Containerfile`, `*.dockerfile` | Estrutural | fases de compilação (`FROM … AS …`) como secções | imagens base (externas) |
| Makefile (`makefile`) | `Makefile`, `GNUmakefile`, `*.mk` | Estrutural | alvos | `include` |
| CMake (`cmake`) | `CMakeLists.txt`, `*.cmake` | Estrutural | `function`, `macro` | `include()` |
| Batch do Windows (`batch`) | `.bat` `.cmd` | Texto | etiquetas como secções | — |
| YAML (`yaml`), JSON (`json`), TOML (`toml`), INI/propriedades (`ini`) | `.yml` `.yaml`, `.json` `.jsonc`, `.toml`, `.ini` `.cfg` `.conf` `.properties` `.editorconfig` | Configuração | — | — |
| Modelos de .env (`dotenv`) | `.env.example`, `.env.sample`, `.env.template`, `.env.dist` | Configuração | — | — |
| Manifestos de compilação (`msbuild`, `solution`, `gomod`, `maven`) | `.csproj` `.fsproj` `.vbproj` `.props` `.targets`, `.sln` `.slnx`, `go.mod` `go.work`, `pom.xml` | Configuração + manifestos de compilação | subprojetos (ver abaixo) | dependências de projetos e pacotes |
| Markdown (`markdown`), texto (`text`), HTML (`html`), SVG (`svg`), Mermaid (`mermaid`) | ver [Arquitetura](./architecture.md#the-indexing-pipeline) | analisadores de documentação | secções, tabelas e relações documentadas, diagramas, ligações | ligações |

Ordem de deteção: nome de ficheiro conhecido (`Dockerfile`, `Makefile`, `CMakeLists.txt`, `Gemfile`, ...), depois a extensão e depois —
para ficheiros sem extensão em `scripts/`, `script/` e pastas de hooks do Git — o shebang (`#!/usr/bin/env python3`).

Os plugins podem adicionar analisadores para outras linguagens; Protocol Buffers (`.proto`) é o
plugin de exemplo (`samples/ContextIndex.Samples.ProtoAnalyzer`, [Plugins](../administration/plugins.mdx)) e não é analisado por um analisador integrado. Um analisador de plugin com uma prioridade superior à
do analisador genérico integrado (50) fornece o título, as secções e os fragmentos de um ficheiro; as entidades e relações de todos os analisadores
aplicáveis são combinadas.

## Chaves e o grafo {#keys-and-the-graph}

- Um ficheiro baseado em módulos (TypeScript, JavaScript, Python, Go, Rust, Ruby, Lua, shell, ...) tem uma entidade `library:{module id}`; o identificador
  do módulo é o caminho com pontos (`src/orders/service.ts` → `src.orders.service`). Os ficheiros de índice representam o respetivo diretório (`index.ts`,
  `__init__.py`, `mod.rs`, `init.lua` de Lua), os ficheiros Go partilham o módulo do respetivo diretório (pacote), os caminhos Rust começam abaixo de `src/`,
  e os caminhos Perl e Ruby abaixo de `lib/`.
- As chaves dos símbolos usam o identificador do módulo do ficheiro (`type:src.orders.service.invoicecalculator`,
  `method:src.orders.service.invoicecalculator.totalof`), a declaração de pacote ou de espaço de nomes para Java, Kotlin, Scala, Groovy,
  PHP e Perl (`type:com.acme.orders.orderservice`), ou são globais para C/C++, Ruby, Swift e GraphQL
  (`type:shop.model.order` a partir dos espaços de nomes).
- As relações `imports` vão da biblioteca do ficheiro (ou do respetivo documento) para o módulo importado. As importações relativas são resolvidas exatamente para
  o ficheiro importado; os nomes absolutos de módulos (`app.models`, `github.com/acme/shop/internal/db`) são resolvidos pelo ligador através do sufixo
  do nome (`resolution: name`); as bibliotecas padrão e os pacotes de terceiros apontam para chaves `package:{ecosystem}/{name}` (`npm`,
  `node`, `python`, `go`, `rust`, `swift`, `c`, `jvm`, `docker`, `nuget`) e contam como *externos*, não como não resolvidos.
- As relações `inherits` / `implements` vão de um tipo para os respetivos tipos base por nome e são resolvidas pelo ligador.
- As relações `calls` (para funções, métodos e construtores) e `uses` (tipos instanciados) das linguagens Tree-sitter vão da
  declaração que faz a chamada (ou da biblioteca do ficheiro para código ao nível do ficheiro) para a chave exata do destino, os mesmos tipos de relação que o analisador C#
  escreve, pelo que a análise de impacto e `trace_dependencies` as seguem. Só são escritas quando o destino existe, pelo que nunca aparecem
  como não resolvidas ([Tree-sitter](#tree-sitter)).

O grafo de ficheiros (`/graph/files`, MCP `get_file_dependencies`) mostra estas importações como dependências ao nível dos ficheiros.

## Manifestos de compilação e estrutura do projeto {#build-manifests-and-project-structure}

O analisador de manifestos de compilação (`manifests`, um analisador de corpus: vê todos os manifestos de uma pasta de origem de uma só vez) transforma soluções,
ficheiros de projeto e manifestos de pacotes em **subprojetos** e nas respetivas dependências. É determinístico: não é executada nenhuma ferramenta de compilação, gestor de pacotes
ou Gradle, nada é transferido, as condições não são avaliadas (prevalece um valor incondicional) e apenas são substituídas referências simples `$(Property)` /
`${property}`. Os ficheiros malformados fornecem o que ainda é reconhecível e um aviso.

| Ecossistema | Ficheiros | Informação extraída |
|---|---|---|
| .NET | `.sln` (texto), `.slnx` (XML), `.csproj` `.fsproj` `.vbproj`, `Directory.Build.props`, `Directory.Packages.props` | solução → projetos com pastas de solução; por projeto: SDK (Web, Worker, Razor, Aspire, ...), tipo de saída, framework(s) de destino, nome do assembly, espaço de nomes raiz, `IsPackable`, projeto de teste (`IsTestProject`, pacotes de SDK/framework de testes, nomes `*.Tests`), linguagem; `ProjectReference` (exato, por caminho); `PackageReference` com versões do item, de `VersionOverride` ou do `Directory.Packages.props` mais próximo (gestão central de pacotes); propriedades e referências incondicionais a pacotes herdadas dos ficheiros `Directory.Build.props` acima do projeto |
| npm / pnpm / yarn | `package.json`, `pnpm-workspace.yaml` | nome, versão, `workspaces` (padrões glob, exclusões com `!`) ou a lista `packages` do pnpm; dependências entre pacotes da área de trabalho (protocolo `workspace:`, caminhos `file:`/`link:` ou uma dependência do nome de um membro); outras dependências como pacotes com versão e âmbito (desenvolvimento, par, opcional); tipo a partir de `bin` (consola), frameworks web (Next.js, Express, Nest, ...), Electron (ambiente de trabalho) |
| Dart / Flutter | `pubspec.yaml`, `melos.yaml` | nome, versão, descrição, membros de `workspace:` do pub, padrões glob de `packages` do Melos, dependências `path:`, dependências alojadas/git; aplicações Flutter (SDK `flutter` e `publish_to: none`) |
| Go | `go.mod`, `go.work` | caminho do módulo, versão do Go, `require` (com `// indirect`), destinos locais de `replace`, diretórios `use` de `go.work` |
| Rust | `Cargo.toml` | pacote, edição, padrões glob de `members`/`exclude` da área de trabalho, dependências `path` e `workspace = true` (também dependências renomeadas com `package =`), tabelas `[dependencies.x]`, dependências específicas do destino, de desenvolvimento e de compilação |
| Java / Kotlin | `pom.xml`; `settings.gradle(.kts)`, `build.gradle(.kts)` | Maven: coordenadas, empacotamento, `<modules>`, dependências diretas com âmbito, propriedades `${…}`; Gradle (expressões regulares, na medida do possível): `rootProject.name`, `include` (e substituições de `projectDir`), dependências `project(':x')` e `projects.x` com segurança de tipos, dependências `group:artifact:version`, plugins (application, Android, Spring Boot) |
| Python | `pyproject.toml` | PEP 621 `[project]` (nome, versão, dependências, dependências opcionais, scripts), `[dependency-groups]`, Poetry (dependências e grupos de `[tool.poetry]`, dependências `path`), áreas de trabalho uv (`[tool.uv.workspace]`, `[tool.uv.sources]`); nomes comparados após normalização segundo a PEP 503 |

**Modelo do grafo.** Cada subprojeto, solução e área de trabalho é uma entidade do tipo existente `module` (nenhum tipo novo). Chaves:
`module:{name}` para projetos e pacotes (o nome do ficheiro de projeto sem extensão, o nome npm/pub/crate/Python, o caminho do módulo Go,
o artifactId do Maven, o último segmento do caminho Gradle); as soluções e áreas de trabalho sem nome de pacote próprio têm chaves baseadas no caminho,
`module:{source}/{manifest path}` (por exemplo, `module:repo/advanced-calculator.sln`); duas unidades com o mesmo nome numa pasta recebem o
respetivo diretório como sufixo (`module:app@samples/app`). Propriedades: `ecosystem` (`dotnet`, `npm`, `dart`, `go`, `rust`, `maven`, `gradle`,
`python`), `moduleType` (`solution`, `workspace`, `project`), `projectType` (`web`, `worker`, `console`, `desktop`, `app`, `apphost`,
`test`, `library`, `solution`, `workspace`), `directory` e `source` (cada ficheiro indexado abaixo do diretório pertence ao subprojeto;
prevalece o mais profundo), `manifest`, `isTest`, `containerOnly` e, por ecossistema, `frameworks`, `sdk`, `outputType`, `assemblyName`,
`rootNamespace`, `isPackable`, `language`, `version`, `groupId`, `packaging`. Relações, todas *verificadas* nas pastas de código:

| Relação | De → para | Propriedades |
|---|---|---|
| `contains` | solução/área de trabalho → subprojeto | `folder` (pasta de solução) |
| `depends_on` | subprojeto → subprojeto | `via` (`ProjectReference`, `workspace`, `path`, `replace`, `project()`, `name`), `scope`, `version` |
| `references` | subprojeto → `package:{nuget, npm, pub, go, rust, maven, python}/{name}` (externo, nunca não resolvido) | `version`, `versionSource` (`central`, `project`), `scope` |

`depends_on` é um tipo de dependência, pelo que `trace_dependencies`, `analyze_impact` e o mapa de arquitetura o seguem; os subprojetos aparecem
como componentes `module` do mapa de arquitetura. A ferramenta MCP `get_project_structure`, a ferramenta de estrutura do chat e a secção *Estrutura* da
página do projeto leem estes factos ([Ferramentas MCP](../mcp/tools.md), [Chat de IA](../user-guide/ai-chat.mdx)).

**Apenas é extraída a estrutura.** São lidos nomes, versões, caminhos e listas de membros; nenhum outro valor do manifesto (propriedades como chaves de API
ou cadeias de ligação, scripts npm, `publishConfig`, credenciais de repositórios) se torna uma propriedade de entidade ou relação. A configuração dos gestores de pacotes
que pode conter credenciais de feeds (`nuget.config`, `.npmrc`, `.yarnrc`, `.pypirc`, `pip.conf`, `credentials.toml` do Cargo,
`settings-security.xml` do Maven e `.m2/`) nunca é indexada (ver *Segredos*). Os próprios manifestos são indexados como ficheiros de
configuração (fragmentos por caminho de chaves; ficheiros XML por elemento) e podem ser pesquisados como outros ficheiros; o chat oculta neles os valores que aparentam ser segredos.

**Limites.** Os membros de monorepositórios abaixo de uma pasta excluída não são detetados. As áreas de trabalho em `packages/*` (npm, pnpm, Yarn, Lerna, Turborepo,
Melos) são indexadas: a exclusão predefinida `**/packages/*.[0-9]*.[0-9]*/` apenas oculta as pastas de pacotes da pasta
`packages/` do NuGet legado (`packages/Newtonsoft.Json.13.0.1/`, com nomes `<Id>.<Version>`); uma pasta NuGet restaurada com `-ExcludeVersion`
(`packages/Newtonsoft.Json/`) necessita de uma exclusão própria. A lógica Gradle para além dos padrões reconhecidos (catálogos de versões, plugins de convenções, `buildSrc`),
as condições MSBuild, as importações que não sejam `Directory.*.props` e os pontos de entrada que apenas o código revela (um `src/main.rs` de Rust, um
`package main` de Go) não são abrangidos; `get_project_structure` adiciona pontos de entrada *inferidos* a partir de funções `main` e classes `Program` dentro de um
subprojeto.

## Fragmentos {#chunks}

Os fragmentos de código seguem as declarações (a partir da árvore sintática para as linguagens Tree-sitter): cada tipo, membro e função de nível superior inicia um segmento juntamente com os comentários e
anotações imediatamente acima, o respetivo caminho de títulos identifica a declaração (`OrderService > save`), os segmentos vizinhos pequenos são combinados até ao
tamanho-alvo do fragmento (*Definições → Tamanho-alvo do fragmento (caracteres)*) e os corpos grandes são divididos nas linhas em branco, sem nunca ultrapassar o tamanho máximo.
Os fragmentos de configuração seguem as chaves; as entradas maiores do que o tamanho-alvo são divididas nas respetivas chaves subordinadas.

## Segredos {#secrets}

Os ficheiros que normalmente contêm segredos nunca são indexados, independentemente das definições de extensões ou da lista de extensões própria de uma pasta:
`.env` e `.env.*` (exceto os modelos acima), chaves privadas e repositórios de chaves (`.pem`, `.key`, `.p12`, `.pfx`, `.jks`,
`.keystore`, `.ppk`, ...), chaves SSH do tipo `id_rsa`, `.npmrc`, `.pypirc`, `.netrc`, `.pgpass`, `.git-credentials`, `.htpasswd`,
`credentials.json`, `client_secret.json`, `local.settings.json`, `nuget.config`, `.yarnrc`, `pip.conf`, `credentials.toml`,
`settings-security.xml`, ficheiros de estado e de variáveis do Terraform (`.tfstate`, `.tfvars`),
ficheiros em `.ssh/`, `.gnupg/`, `.aws/`, `.azure/`, `.kube/`, `.m2/` e ficheiros de configuração com nomes que indicam segredos (`secrets.json`,
`app.secrets.yaml`). Os ficheiros de configuração como `appsettings.json` ou `compose.yaml` são indexados; mantenha as credenciais fora deles
(variáveis de ambiente, um cofre de segredos). O chat oculta os valores que aparentam ser segredos nas passagens que envia a um modelo ([Chat de IA](../user-guide/ai-chat.mdx)).

## Nova análise após uma atualização {#re-analysis-after-an-upgrade}

As versões dos analisadores fazem parte da impressão digital do analisador de cada documento. Os ficheiros das linguagens que passaram a ser suportadas são analisados na
execução seguinte; os ficheiros dos formatos com analisadores dedicados (C#, SQL, Dart, Markdown, texto, HTML/SVG, Mermaid) mantêm a sua impressão digital
e não são analisados novamente. A versão com o analisador Tree-sitter analisa novamente os ficheiros TypeScript, JavaScript, Python, Java e Go uma vez
(os respetivos analisadores mudaram de `code` para `tree-sitter` e `tree-sitter-calls`); todos os outros ficheiros mantêm a sua impressão digital. A versão com
Tree-sitter para todas as linguagens (`tree-sitter` e `tree-sitter-calls` 1.1.0, `code` 1.1.0) analisa novamente cada ficheiro de código uma vez, incluindo os das
linguagens que continuam a ter análise estrutural; os ficheiros de configuração, documentação, C#, SQL e Dart mantêm a sua impressão digital. Desativar o
analisador (`CONTEXTINDEX_TREE_SITTER=0`) ou usar uma plataforma sem a biblioteca nativa faz com que estes ficheiros sejam analisados novamente de forma estrutural, também uma vez. O analisador de manifestos de compilação aplica-se apenas a ficheiros de manifesto: após a atualização, a execução seguinte analisa os
ficheiros `package.json`, `Cargo.toml`, `pyproject.toml`, `pubspec.yaml` e Gradle mais uma vez e adiciona os novos ficheiros de manifesto (`.sln`,
`.csproj`, `.props`, `go.mod`, `pom.xml`); todos os outros ficheiros mantêm a sua impressão digital. A alteração das definições decorrente de uma atualização deste tipo é descrita em [Atualização](../installation/upgrading.md).

## Tree-sitter {#tree-sitter}

TypeScript/TSX, JavaScript (com JSX), os blocos `<script>` dos componentes Vue e Svelte, Python, Java, Go, Rust, PHP, Ruby, C, C++,
Scala, scripts de shell, Haskell e Julia são analisados com árvores sintáticas do [Tree-sitter](https://tree-sitter.github.io/) (analisador
`tree-sitter`, prioridade 60, acima do analisador estrutural). Usa **TreeSitter.DotNet 1.3.0** (MIT): a ligação .NET com o runtime nativo
do Tree-sitter 0.26.3 e gramáticas pré-compiladas para win-x64/arm64, linux-x64/arm64 e osx-x64/arm64. As outras ligações .NET não eram
adequadas: forks sem código-fonte público, pacotes por linguagem cuja última atualização foi em 2023, ou uma biblioteca nativa de 464 MB por plataforma com todas
as gramáticas incorporadas. São distribuídos apenas o runtime e as quinze gramáticas que o analisador carrega (`typescript`, `tsx`, `javascript`, `python`, `java`,
`go`, `rust`, `php`, `ruby`, `c`, `cpp`, `scala`, `bash`, `haskell`, `julia`), e apenas as cópias para a plataforma de destino
(`Directory.Build.targets`, verificado por `scripts/release/check-cli-tool-packages.py`).

*Administração → Plugins → Linguagens suportadas* mostra, para cada linguagem, o nível que se aplica na máquina — *Compilador
(Roslyn/ScriptDom)*, *Analisador da linguagem* (Dart), *Sintática (Tree-sitter)*, *Estrutural*, *Configuração* ou *Texto* — com os analisadores, as
gramáticas e o que é extraído (declarações, importações, chamadas, chamadas entre ficheiros), e se o runtime do Tree-sitter está ativo. Uma
linguagem do Tree-sitter cuja gramática não foi carregada, ou todas elas quando a opção de desativação está definida, mostra *Estrutural* com o motivo (por exemplo,
`tree-sitter-rust: DllNotFoundException: …` ou `CONTEXTINDEX_TREE_SITTER=0`).

**As chaves mantêm-se.** A árvore sintática é convertida no modelo de declarações do analisador estrutural e processada pelo mesmo código, pelo que
as chaves das entidades, os tipos, as secções, as regras dos fragmentos e as relações de importação seguem o esquema acima; a pesquisa, o grafo, o MCP e as ligações existentes continuam
a funcionar. O que muda:

- **Intervalos exatos**: os decoradores e as anotações com várias linhas pertencem à sua declaração; uma classe TypeScript com parâmetros de tipo
  em várias linhas (`class Hono<E extends Env = Env, S extends Schema = {}> {`) mantém os seus membros (o `{}` terminava-a nos padrões por linha); um
  método Go que devolve `<-chan struct{}` mantém o seu corpo; uma função Python com um argumento de docstring na coluna 0 termina onde deve terminar.
- **Sem falsas declarações**: as funções, os tipos e as classes declarados dentro de corpos de funções ou callbacks (`describe(() => { function
  setup() {} })`) são locais e não constituem entidades; nada é extraído de comentários ou cadeias de caracteres; os nomes que são palavras-chave noutros contextos (`func function()` em Go)
  são encontrados.
- **Mais declarações**: definições de tipos Go em grupos `type ( … )`, funções CommonJS de JavaScript (`exports.parse = function …`,
  `app.listen = function listen() …`, com a chave `function:{module}.app.listen`), métodos `default` de Rust e blocos impl cujo cabeçalho ocupa
  várias linhas, métodos PHP na linha da sua interface ou trait, setters de Ruby (`def total=`) e `private def`, especializações de templates
  C++ (com chaves como as do respetivo template) e operadores de conversão, métodos de instância Haskell, funções curtas de Julia (`f(x) = …`).
- **Componentes**: os blocos de script de um componente Vue ou Svelte são analisados como TypeScript (`lang="ts"`/`"tsx"`) ou JavaScript; as restantes
  linhas ficam em branco para o analisador sintático, pelo que os números de linha são os do componente, e o template, o script e o estilo mantêm-se como secções e fragmentos (o
  template como texto). As importações entre componentes e módulos (`import Row from './Row.vue'`) são resolvidas nos dois sentidos.
- **Especificidades de cada linguagem na resolução de chamadas**: `this` implícito para Java, Scala, Ruby e C++ (as chamadas não qualificadas são procuradas primeiro nos métodos dos
  tipos envolventes e dos tipos base); `self`, `Self::`, `$this->`, `@field`, `self::`/`static::`/`parent::`; caminhos de módulos e espaços de nomes
  (`util::run()`, `shop::model::helper()`, `Shop::Order.build`, `M.lookup`, `Base.show`); o tipo de um membro declarado fora do seu tipo
  (recetores Go, blocos impl de Rust, membros C++ definidos fora do tipo); nomes de importações com caracteres universais (Python `from x import *`, Rust `use a::*`, Scala
  `import a._`, importações Haskell sem lista, Julia `using`/`include`, shell `source`); um construtor definido fora da declaração do tipo no ficheiro,
  estando o tipo declarado num cabeçalho.
- **Chamadas**: relações `calls` e `uses` (como as escritas pelo analisador C#). Dentro de um ficheiro, a análise do ficheiro resolve-as; entre os ficheiros
  de uma pasta de origem, é o analisador de corpus `tree-sitter-calls` que o faz (vê todos os ficheiros, pelo que só escreve uma relação quando o destino
  existe: não há relações por resolver). São resolvidas as chamadas a funções do módulo/pacote, a nomes associados por importações (também através de
  reexportações em `__init__.py`, `index.ts` e `export { a as b }`), a métodos de `this`/`self`, de parâmetros, campos e variáveis com um
  tipo declarado ou construído (tipos Java e TypeScript, anotações Python e `self.x = Repo(...)`, recetores Go, campos de estruturas e
  literais compostos), a métodos herdados ao longo dos tipos base resolvidos, a funções de módulos importados (`render.JSON()`, `utils.slug()`) e
  a `this.x()` dentro de funções de objetos CommonJS. As chamadas a pacotes fora da pasta (npm, PyPI, o JDK, módulos Go) e o despacho
  dinâmico não são resolvidos. O grafo de chamadas reutiliza a sintaxe dos ficheiros analisados na mesma execução; após uma alteração, volta a analisar
  sintaticamente os restantes ficheiros destas linguagens na pasta (cerca de 1 ms por ficheiro).

**Alternativa.** O analisador só assume a análise de um ficheiro quando o runtime nativo e a gramática do ficheiro são carregados na máquina. Numa plataforma sem
estes elementos (por exemplo, linux-musl, win-x86), quando um ficheiro nativo está em falta ou danificado, ou com a variável de ambiente
`CONTEXTINDEX_TREE_SITTER=0` (também `false`, `off`, `no`), todos os ficheiros são analisados pelo analisador estrutural exatamente como antes. Para cada ficheiro,
é usado o analisador estrutural, com um diagnóstico informativo, quando o ficheiro tem mais de 2 000 000 caracteres, a análise sintática
falha ou os erros de sintaxe ocultam uma declaração que o analisador estrutural encontra (outro dialeto, como Flow ou Python 2, ou uma lacuna na gramática:
a gramática TypeScript não aceita assinaturas de chamada genéricas sem ponto e vírgula numa interface). Uma declaração truncada pela recuperação de erros
recebe a linha final determinada pelo analisador estrutural. Em C e C++, um erro de sintaxe aplica-se a todo o nó envolvente, porque as macros alteram o
significado do que se segue (`FMT_BEGIN_NAMESPACE namespace detail {` é interpretado como uma função chamada `namespace`): esses ficheiros são analisados
estruturalmente. Um ficheiro que recorreu à alternativa não volta a ser analisado sintaticamente pelo grafo de chamadas da mesma execução.

**Medições (primeira versão, cinco linguagens)** nos projetos de exemplo da documentação (FastAPI, Gin, Spring PetClinic) e em dois projetos JavaScript/TypeScript (Hono,
Express); todos os ficheiros das cinco linguagens, com o analisador estrutural antes e os analisadores Tree-sitter depois:

| Projeto (ficheiros) | Declarações antes → depois | Intervalos corrigidos | Chamadas/utilizações depois (todas resolvidas) | Pesquisa por palavras-chave |
|---|---|---|---|---|
| FastAPI, Python (1 233) | 6 017 → 6 019 | 854 (decoradores com várias linhas, argumentos de docstring) | 1 288 nos ficheiros, 4 666 entre ficheiros | 2 de 9 consultas melhoraram, nenhuma piorou |
| Gin, Go (98) | 1 473 → 1 474 | 1 (`Done() <-chan struct{}`) | 1 055 nos ficheiros, 1 122 entre ficheiros | 9 consultas sem alterações |
| Spring PetClinic, Java (50) | 241 → 242 | 5 (anotações) | 38 nos ficheiros, 257 entre ficheiros | 7 consultas sem alterações |
| Hono, TypeScript (433 + 1 JS) | 1 884 → 1 593: 430 funções e tipos locais deixam de estar ao nível do ficheiro, 139 membros encontrados (2 ficheiros recorrem à alternativa) | 46 | 1 007 nos ficheiros, 1 054 entre ficheiros | 2 de 10 consultas melhoraram (um fragmento de método passou da posição 11 para a 1), nenhuma piorou |
| Express, JavaScript (142) | 79 → 126: 71 funções CommonJS encontradas, 24 funções locais removidas | 0 | 318 nos ficheiros, 20 entre ficheiros | 1 de 7 consultas melhorou, 1 piorou (`lib/view.js` passou da posição 1 para a 2, atrás do fragmento `app.render` que procura as vistas) |

Nenhuma relação de importação mudou. Os fragmentos de FastAPI, Gin e PetClinic mantêm o número e o tamanho; Hono tem menos 14 % de fragmentos, de maior tamanho (média
822 → 959 caracteres, percentil 95 de 2 312 → 2 332), porque as funções locais deixam de iniciar fragmentos, e Express tem mais 6 % (as funções
CommonJS iniciam fragmentos). Menos fragmentos têm apenas o nome do ficheiro como cabeçalho (Hono 32 % → 23 %, Express 37 % → 31 %, FastAPI 21 % → 19 %):
os fragmentos das declarações corrigidas incluem o caminho da respetiva declaração. A pesquisa foi executada no modo de palavras-chave (posição do ficheiro esperado e
posição do fragmento que contém uma determinada declaração). Uma amostra de 30 relações verificada face às linhas do código-fonte estava inteiramente correta.

**Custo (primeira versão, seis gramáticas).** A análise demora cerca de mais 0,5 ms por ficheiro (análise sintática de 6 a 10 MB/s, mais o grafo de chamadas); uma indexação completa pela CLI destes
projetos (apenas palavras-chave, sem embeddings; a melhor de três execuções numa máquina ocupada) demorou 20,1 → 20,7 s para FastAPI com a sua documentação,
5,0 → 6,0 s para Hono, 1,8 → 2,5 s para Gin e 1,5 → 1,8 s para PetClinic (Express dentro da margem de ruído); a fase do grafo de chamadas ocupa 0,1 a
0,3 s desse tempo. O pico de memória residente da CLI aumentou entre 8 e 26 MB (para 178 a 257 MB). Os arquivos das versões aumentam, por plataforma, cerca de 9 a 10 MB descomprimidos (o runtime e as
gramáticas em `web/` e `cli/`) e 1,1 a 1,9 MB comprimidos (zip win-x64 de 197,0 MB, +1,86 MB medidos); os pacotes da ferramenta CLI específicos de cada RID aumentam
4,6 a 5,1 MB após a instalação e 0,6 a 1,0 MB comprimidos. O pacote completo teria cerca de 70 MB por plataforma.

**Todas as linguagens (versão 1.1.0).** Cada linguagem de programação cuja gramática a ligação distribui para as seis plataformas foi medida num
projeto público real (clone superficial; todos os ficheiros da linguagem; o analisador estrutural antes, Tree-sitter depois; declarações sem
as entidades `library` por ficheiro; «nos ficheiros» corresponde às relações `calls`/`uses` do analisador de ficheiros, «entre ficheiros» às do grafo de chamadas; o tempo de indexação é o
melhor de três execuções da CLI sobre o projeto inteiro, apenas com palavras-chave, numa máquina ocupada, pelo que as diferenças inferiores a um segundo são ruído):

| Linguagem | Projeto (ficheiros) | Decisão | Declarações antes → depois | Intervalos corrigidos | Chamadas/utilizações nos ficheiros, entre ficheiros | Ficheiros com recurso à alternativa | Tempo de indexação desativado → ativado |
|---|---|---|---|---|---|---|---|
| Rust | ripgrep (105) | Tree-sitter | 3 433 → 3 501: 84 encontradas (métodos `default`, blocos impl com cláusulas `where`), 16 falsas removidas (declarações em cadeias de caracteres) | 47 | 3 158 / 546 | 0 | 5,9 → 5,9 s |
| PHP | Slim (125) | Tree-sitter | 863 → 863 (as mesmas chaves) | 0 | 164 / 1 380 | 0 | 2,4 → 3,6 s |
| Ruby | Rack (98) | Tree-sitter | 946 → 957: 243 encontradas, 232 incorretas removidas (um setter `def x=` terminava a sua classe nos padrões por linha) | 24 | 1 091 / 506 | 0 | 3,8 → 4,0 s |
| C | jq (49) | Tree-sitter | 1 057 → 1 059: tipos de retorno numa linha própria, a definição em vez do protótipo | 16 | 751 / 269 | 8 (macros) | 4,6 → 5,9 s |
| C++ | \{fmt\} (48 + 27 cabeçalhos) | Tree-sitter | 3 040 → 3 054: especializações de templates e os seus membros, `operator bool` | 23 | 378 / 54 | 24 (cabeçalhos com muitas macros) | 6.4 → 12.8 s¹ |
| Scala | os-lib (61) | Tree-sitter | 688 → 673: declarações `def` locais e métodos de classes anónimas deixam de ser membros | 46 | 287 / 120 | 0 | 3,0 → 2,8 s |
| Shell | bats-core (54) | Tree-sitter | 147 → 147 | 0 | 67 / 0 | 0 | 2,9 → 3,9 s |
| Vue | VitePress (76 `.vue`) | Tree-sitter | 56 → 57 | 0 | 39 / 51 para os módulos TypeScript | 0 | 13,6 → 11,5 s |
| Svelte | shadcn-svelte (2 154 `.svelte` + 1 192 TS/JS) | Tree-sitter | 1 588 → 1 570: closures locais removidas | 77 | 1 417 / 416 | 0 | 65,3 → 66,4 s |
| Haskell | Hakyll (81) | Tree-sitter (nova linguagem) | não indexada → 672 (o perfil estrutural de recurso encontra 558) | 542 (uma função abrange a sua assinatura e todas as equações) | 270 / 403 | 0 | — |
| Julia | DataFrames.jl (73) | Tree-sitter (nova linguagem) | não indexada → 734 (o perfil de recurso encontra 399) | 107 | 2 802 / 822 | 0 | — |

¹ Antes de o grafo de chamadas passar a ignorar os ficheiros que tinham recorrido à alternativa na mesma execução (a segunda análise sintática desses ficheiros ocupava 1,2 s desse tempo).

As posições na pesquisa por palavras-chave (a posição do fragmento que contém uma determinada declaração e a do ficheiro esperado, 16 consultas sobre ripgrep, Rack, jq,
os-lib e VitePress) não mudaram. Uma verificação de 30 relações de chamada amostradas por projeto (15 para VitePress) encontrou o destino indicado na
linha do código-fonte em todos os casos; as verificações manuais dos tipos dos recetores (Rust `self.wtr.get_mut()` através de `RefCell<CounterWriter<W>>`, PHP
`$this->billing->charge()`, C++ `o->total()` de `auto o = new Order()`) estavam corretas. A análise demora cerca de 2 a 6 vezes mais do que a
análise estrutural (0,3 a 1,8 s nestes projetos, sendo Julia a mais lenta com 30 µs por linha), e o grafo de chamadas demora 0,01 a 0,3 s; as bases de dados
do índice aumentaram entre 0 e 15 % (as novas relações). As distribuições das versões aumentam com as nove gramáticas: 21 a 22 MB descomprimidos por cópia (web e CLI: cerca de
42 a 44 MB por arquivo da versão) e 2,0 a 2,5 MB comprimidos por cópia (cerca de 4 a 5 MB por arquivo da versão; win-x64 é o maior); os pacotes da ferramenta CLI
específicos de cada RID aumentam 21 a 22 MB após a instalação e 2,0 a 2,5 MB comprimidos. Por gramática em linux-x64: C++ 5,2 MB, Scala 3,9 MB, Haskell 3,7 MB, Julia
2,5 MB, Ruby 2,0 MB, Bash 1,3 MB, Rust 1,1 MB, PHP 1,1 MB, C 0,6 MB.

**Linguagens que se mantêm como estão**, e porquê:

| Linguagem ou formato | Gramática na ligação | Decisão |
|---|---|---|
| C# | todas as plataformas | Roslyn (modelo semântico, tipos resolvidos) é muito mais exato; sem alterações. |
| SQL | nenhuma | ScriptDom (T-SQL) e o analisador sintático SQL genérico; sem alterações. |
| Dart | nenhuma | O analisador sintático dedicado de Dart; sem alterações. |
| Swift, TOML | apenas Windows | Análise estrutural (Swift) e de configuração (TOML) em todas as plataformas, para que as funcionalidades sejam iguais em todo o lado. Nenhum pacote em nuget.org distribui uma gramática Swift ou TOML para as seis plataformas que pudesse ser verificada (as alternativas são uma biblioteca nativa de 464 MB que inclui tudo ou compilações não oficiais), e uma gramática compilada para outro runtime não pode ser integrada em segurança. |
| OCaml | não disponível para macOS | Não é uma linguagem reconhecida; dependeria da plataforma. |
| Kotlin, PowerShell, Lua, Perl, Groovy, YAML, … | nenhuma | Analisador estrutural ou de configuração. Verificações pontuais em código real (square/kotlinpoet, Alamofire, lualine.nvim, posh-git) encontraram omissões em Kotlin — parâmetros de tipo aninhados e tipos de recetores (`fun <reified T : Enum<T>> Collection<T>.f()`, `Map<String, Set<T>>.g()`), anotações com argumentos aninhados ou em várias linhas, nomes de classes entre acentos graves — que o analisador estrutural (1.1.0) agora encontra (15 → 10 de 2 702 linhas de declaração sem entidade em kotlinpoet, sendo as restantes locais); em Swift, Lua e PowerShell, só ficaram por detetar sobrecargas (uma única chave por opção de conceção) e funções locais. |
| JSON, HTML, CSS | todas as plataformas | Sem ganhos: JSON já é dividido em fragmentos por caminho de chaves por um analisador sintático completo, HTML/SVG pelo AngleSharp (um analisador HTML5 completo que também lê os diagramas), e CSS não é indexado (os seletores fornecem pouca informação para a pesquisa e o grafo). |
| Templates incorporados (ERB/EJS), JSDoc, Razor | todas as plataformas | Não são indexados como linguagens (`.erb`, `.ejs`, `.cshtml`, `.razor`); JSDoc está nos comentários JavaScript, que fazem parte dos fragmentos. |
| Agda | todas as plataformas | Não adicionada: um assistente de demonstração, sobretudo com ficheiros de programação literária (`.lagda.md`) que já são indexados como Markdown. |
| Verilog/SystemVerilog | todas as plataformas | Não adicionada: descrição de hardware, e `.v` também é a extensão de Coq, pelo que não é possível distinguir os ficheiros pelo nome. |
| CodeQL (QL) | todas as plataformas | Não adicionada: uma linguagem de consulta para uma única ferramenta, raramente presente nos repositórios de aplicações. |


## Onde está o código {#where-the-code-is}

| Analisador | Id | Prioridade | Código |
|---|---|---|---|
| Analisador de ficheiros C# (sintaxe) e analisador de corpus C# (Roslyn, incremental) | `csharp-syntax`, `csharp-roslyn` | 100 (ficheiro) | `src/ContextIndex.Analyzers/CSharp` |
| Ficheiros SQL e fragmentos SQL na documentação | `sql`, `sql-fragment` | 100 | `src/ContextIndex.Analyzers/Sql` |
| Dart / Flutter | `dart` | 100 | `src/ContextIndex.Analyzers/Dart` |
| Markdown | `markdown` | 100 | `src/ContextIndex.Analyzers/Markdown` |
| HTML / SVG e fragmentos HTML | `html`, `html-fragment` | 100 | `src/ContextIndex.Analyzers/Html` |
| Ficheiros Mermaid e o analisador sintático de diagramas Mermaid | `mermaid-file` | 100 | `src/ContextIndex.Analyzers/Mermaid` |
| Tree-sitter (TypeScript/TSX, JavaScript, Vue, Svelte, Python, Java, Go, Rust, PHP, Ruby, C, C++, Scala, shell, Haskell, Julia) e o seu grafo de chamadas | `tree-sitter`, `tree-sitter-calls` | 60 (ficheiro) | `src/ContextIndex.Analyzers/Code/TreeSitter` |
| Analisador estrutural de código | `code` | 50 | `src/ContextIndex.Analyzers/Code/GenericCodeAnalyzer.cs` |
| Configuração | `config` | 50 | `src/ContextIndex.Analyzers/Code/ConfigFileAnalyzer.cs` |
| Manifestos de compilação (corpus) | `manifests` | – | `src/ContextIndex.Analyzers/Manifests` |
| Texto simples | `text` | 10 | `src/ContextIndex.Analyzers/Text` |

`BuiltInAnalyzers` (`src/ContextIndex.Analyzers/BuiltInAnalyzers.cs`) lista os analisadores de conteúdo, de corpus e de fragmentos e os
analisadores sintáticos de diagramas incorporados; os anfitriões registam-nos como plugins, através do `AnalyzerRegistry` do módulo de indexação. Quando alterar um
analisador, aumente a sua `Version` para que os documentos existentes sejam analisados novamente, mantenha as chaves das entidades estáveis e adicione testes com números de linha
exatos e certeza em `tests/ContextIndex.UnitTests/Analyzers` ([Testes](./testing.md)).

## Indicar um projeto ligado a partir de um plugin {#linked-project-targets}

A partir da versão 1.7 da API de plugins, atribui a `ExtractedRelation.TargetProjectId` o identificador de um projeto ligado diretamente a partir do projeto de origem. Declara `pluginApiMinorVersion: 7` no manifesto do plugin. O anfitrião procura uma correspondência exata de `ToKey` no projeto de destino, mesmo quando o projeto de origem define a mesma chave. Se a chave não existir no destino, o anfitrião não cria a relação (consulta [As relações para uma chave inexistente são descartadas](#dropped-relations)). O anfitrião ignora a relação se o identificador do projeto for inválido ou se não houver uma ligação direta e regista um aviso na execução da indexação. Omite `TargetProjectId` para usar as regras predefinidas. Os resultados entre projetos exigem acesso de leitura a ambos.

## Verificar chaves num projeto ligado {#linked-project-key-lookup}

A partir da versão 1.8 da API de plugins, um analisador pode perguntar, antes de emitir uma relação, se existem chaves num projeto ligado a partir do projeto que analisa. Declara `pluginApiMinorVersion: 8` no manifesto do plugin e chama `LookupKeysAsync` em `context.LinkedProjects`, que `AnalysisContext` e `CorpusContext` oferecem. Uma chamada aceita uma lista de até 1000 chaves, por isso não a chames uma vez por chave. Para cada chave distinta, a resposta indica se existe e, nesse caso, o seu tipo de entidade.

A verificação é só de leitura e limita-se estritamente ao projeto que está a ser analisado. Só é lido um projeto a que ele esteja ligado. Para qualquer outro identificador de projeto, exista ou não, a resposta é `Linked = false` sem chaves, pelo que um plugin não consegue sondar outros projetos. A ligação é a única permissão necessária.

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

## As relações para uma chave inexistente são descartadas {#dropped-relations}

O anfitrião não conta com o plugin para verificar. Quando um analisador define `TargetProjectId` e a chave não existe nesse projeto, o anfitrião não cria a relação. Conta estas relações no resumo da execução da indexação (por exemplo, `1 relations dropped: target missing in linked project`), regista um aviso por analisador nos diagnósticos da execução (fase `link`) e escreve o identificador do analisador no registo. Uma relação descartada não é uma referência por resolver: não aparece em lado nenhum, nem no grafo e nas listas de relações nem na contagem de relações por resolver.

O anfitrião mantém a relação descartada como registo inativo e volta a verificá-la em cada execução de ligação, como todas as relações. Se o projeto ligado for indexado mais tarde e já tiver a chave, a relação aparece. Se a chave desaparecer do projeto ligado depois de a relação existir, a execução do projeto ligado descarta-a e a execução seguinte do projeto que se liga a ele indica o número. Uma reconstrução completa analisa os ficheiros de novo.

## Ler as ligações do projeto {#project-links}

A partir da versão 1.8, `context.LinkedProjects.Links` enumera as ligações do projeto analisado. Cada entrada contém o identificador do outro projeto, o tipo (`DependsOn`, `SharesDatabase` ou `Related`) e o sentido: `Outgoing` quando o projeto analisado está ligado ao outro projeto, `Incoming` quando o outro projeto está ligado a ele. A lista é um instantâneo do início da execução e nunca contém ligações entre outros projetos. As páginas de plugins recebem as mesmas informações do projeto atual ([Páginas de plugins](../administration/plugin-ui.mdx#project-links)).

## Páginas relacionadas {#related-pages}

- [Arquitetura: o pipeline de indexação](./architecture.md#the-indexing-pipeline)
- [Referência das ferramentas MCP](../mcp/tools.md)
- [Pesquisar](../user-guide/search.mdx)

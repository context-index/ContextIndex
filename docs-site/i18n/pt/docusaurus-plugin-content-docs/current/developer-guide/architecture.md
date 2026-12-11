---
title: "Arquitetura"
description: "O monólito modular: os projetos e as suas dependências, o encaminhamento do armazenamento, o pipeline de indexação, a pesquisa e o grafo, o ambiente de execução do chat, MCP, a HTTP API e o anfitrião de plugins."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

O ContextIndex é um **monólito modular** ao estilo da Clean Architecture: um SDK de plugins e um núcleo de domínio sem dependências, módulos
de aplicação com limites claros, infraestrutura específica de cada fornecedor e anfitriões leves. Os módulos chamam-se diretamente e comunicam através
de eventos de domínio dentro do processo, pelo que o produto é implementado como um único processo, mas pode ser dividido mais tarde.

Esta página serve de mapa para um novo programador. Os ecrãs são descritos no [guia do utilizador](../user-guide/index.md), as definições em
[Administração](../administration/index.md); esta página explica como as partes se articulam e onde se encontra o código.

## Os projetos {#the-projects}

Todos os projetos da aplicação têm como destino **.NET 11** (`net11.0`, `Directory.Build.props`; SDK fixado por `global.json`). O SDK de plugins, os
utilitários de licenciamento, a ferramenta para programadores de plugins e os plugins de exemplo também são compilados para `net10.0`, para que os plugins para a versão anterior do .NET
continuem a compilar.

| Projeto | Camada | Responsabilidade |
|---|---|---|
| `ContextIndex.Plugins.Sdk` | Contratos | Contratos de plugins (analisadores, analisadores sintáticos de diagramas, conectores de origem, fornecedores de embeddings, colocação de modelos), o modelo de análise, o manifesto, SemVer. Sem dependências. |
| `ContextIndex.Plugins.Licensing` | Contratos | Utilitários para plugins licenciados (ficheiros de licença, assinaturas, proteção contra o recuo do relógio). |
| `ContextIndex.Core` | Domínio | Modelo de domínio, portas (interfaces como `IKnowledgeIndexReader`), eventos de domínio, versão do produto (`ProductInfo`), o analisador sintático do registo de alterações. Reencaminha os contratos de plugins para o SDK. |
| `ContextIndex.Analyzers` | Domínio | Os analisadores incorporados: Markdown, texto, HTML/SVG, Mermaid, SQL, C# (Roslyn), Dart, o analisador Tree-sitter e o respetivo grafo de chamadas, o analisador estrutural de código, configurações e manifestos de compilação ([Analisadores e linguagens](./analyzers.md)). |
| `ContextIndex.Modules.Projects` | Módulo | Projetos, pastas de origem, ligações entre projetos: validação, auditoria, eventos. |
| `ContextIndex.Modules.Indexing` | Módulo | O pipeline de indexação, a deteção de alterações, o registo de analisadores, o componente de ligação, embeddings, o coordenador (fila e agendador). |
| `ContextIndex.Modules.Knowledge` | Módulo | Pesquisa, documentos, hierarquia, travessia do grafo, análise de impacto, tabelas, o explorador de grafos. |
| `ContextIndex.Modules.Identity` | Módulo | Utilizadores, funções, permissões de projeto, chaves de API, âmbitos de acesso, auditoria, configuração inicial. |
| `ContextIndex.Modules.Reports` | Módulo | Métricas de utilização, estatísticas, relatórios HTML e PDF. |
| `ContextIndex.Modules.Monitoring` | Módulo | Monitor de recursos, análise de pedidos e de MCP, registos de indexação, qualidade da pesquisa, alertas, agregações. |
| `ContextIndex.Modules.Chat` | Módulo | Chat de IA: conversas, o pipeline RAG, ferramentas de projeto, pesquisa na web, o ambiente de execução partilhado de modelos, o catálogo de modelos. |
| `ContextIndex.Modules.Notifications` | Módulo | Catálogo de eventos, subscrições e permissões, o expedidor da caixa de saída, canais de e-mail, Telegram, webhook e na aplicação. |
| `ContextIndex.Modules.ClientSync` | Módulo | Agente cliente: dispositivos, códigos de inscrição, projetos pessoais, origens do cliente e sessões de sincronização (esquema), a política do agente cliente e o aviso aos administradores. |
| `ContextIndex.Infrastructure` | Infraestrutura | O contexto EF Core e a base de dados de gestão, definições, o publicador de eventos, Git, conectores, fornecedores de embeddings, o ambiente de execução de plugins, encaminhamento do armazenamento, os backends dos endpoints de chat, atualizações, estatísticas de utilização. |
| `ContextIndex.Infrastructure.Sqlite` | Infraestrutura | SQLite: o armazenamento de conhecimento (FTS5, pesquisa vetorial SIMD dentro do processo) e as migrações EF Core do fornecedor SQLite. |
| `ContextIndex.Infrastructure.PostgreSql` | Infraestrutura | PostgreSQL: o armazenamento de conhecimento (`tsvector`, pgvector HNSW), o conector do servidor e as migrações EF Core do fornecedor PostgreSQL. |
| `ContextIndex.Infrastructure.LlamaCpp` | Infraestrutura | Modelos de chat GGUF locais com llama.cpp através de LLamaSharp; o ambiente de execução nativo é carregado na primeira geração, nunca no arranque. |
| `ContextIndex.Api` | Parte do anfitrião | A HTTP API com versões (APIs mínimas) e o respetivo documento OpenAPI ([HTTP API](../http-api/index.md)). |
| `ContextIndex.Mcp` | Parte do anfitrião | As ferramentas MCP só de leitura (`KnowledgeTools`), utilizadas por ambos os transportes ([MCP](../mcp/index.md)). |
| `ContextIndex.Web` | Anfitrião | Interface Blazor Server, a API, o endpoint MCP remoto, autenticação, trabalho em segundo plano. |
| `ContextIndex.Cli` | Anfitrião | A ferramenta de linha de comandos: o servidor MCP stdio, indexação sem interface, administração ([Referência da CLI](../cli/index.md)). |
| `ContextIndex.AppHost` | Anfitrião | Orquestração opcional com .NET Aspire ([Executar a partir do Visual Studio](./visual-studio#contextindexapphost-net-aspire)). |

### Dependências dos projetos {#project-dependencies}

As setas são referências `ProjectReference`. Os módulos dependem apenas do Core e dos módulos abaixo deles; a infraestrutura implementa as portas e
compõe os módulos; os anfitriões apenas compõem a infraestrutura.

```mermaid
flowchart TD
    Web[ContextIndex.Web] --> Api[ContextIndex.Api]
    Web --> Mcp[ContextIndex.Mcp]
    Web --> Llama[Infrastructure.LlamaCpp]
    Web --> Sqlite[Infrastructure.Sqlite]
    Web --> Pg[Infrastructure.PostgreSql]
    Web --> Analyzers[ContextIndex.Analyzers]
    Cli[ContextIndex.Cli] --> Mcp
    Cli --> Sqlite
    Cli --> Pg
    Cli --> Analyzers
    Api --> Infra[ContextIndex.Infrastructure]
    Mcp --> Infra
    Sqlite --> Infra
    Pg --> Infra
    Llama --> Chat
    Infra --> Projects[Modules.Projects]
    Infra --> Indexing[Modules.Indexing]
    Infra --> Knowledge[Modules.Knowledge]
    Infra --> Identity[Modules.Identity]
    Infra --> Reports[Modules.Reports]
    Infra --> Monitoring[Modules.Monitoring]
    Infra --> Chat[Modules.Chat]
    Infra --> Notifications[Modules.Notifications]
    Infra --> ClientSync[Modules.ClientSync]
    Infra --> Licensing[Plugins.Licensing]
    Chat --> Knowledge
    Knowledge --> Indexing
    Monitoring --> Knowledge
    Monitoring --> Reports
    Reports --> Indexing
    Notifications --> Identity
    Indexing --> Projects
    Identity --> Projects
    ClientSync --> Projects
    Projects --> Core[ContextIndex.Core]
    Analyzers --> Core
    Core --> Sdk[ContextIndex.Plugins.Sdk]
    Licensing --> Sdk
```

Regras que mantêm esta estrutura (também em [Contribuir](./contributing.md#code-guidelines)):

- O Core não tem dependências além do SDK; os módulos dependem das portas do Core; a infraestrutura implementa-as.
- `ContextIndex.UnitTests` contém os testes dos analisadores e não pode referenciar EF Core: os testes do analisador C# dependem de não ser
  possível resolver os tipos de EF Core ([Testes](./testing.md#the-four-suites)).
- Nunca se escreve nas origens indexadas: apenas as bases de dados do próprio ContextIndex são alteradas.

## Anfitriões e composição {#hosts-and-composition}

Os três anfitriões chamam a mesma raiz de composição, `AddContextIndex` (`src/ContextIndex.Infrastructure/DependencyInjection.cs`), com um
tipo de anfitrião (`ContextIndexHostKind`):

| Tipo de anfitrião | Processo | O que compõe |
|---|---|---|
| `Web` | `ContextIndex.Web` | Tudo, mais os serviços em segundo plano (abaixo). |
| `Cli` | `contextindex <command>` | Os módulos dentro do processo, **sem** agendamento em segundo plano: `contextindex index` executa o pipeline diretamente. |
| `McpStdio` | `contextindex mcp` | Consulta só de leitura. O servidor MCP local nunca cria nem atualiza um esquema ([Migrações da base de dados](./database-migrations.md#who-applies-migrations)). |

### Trabalho em segundo plano no anfitrião web {#background-work-in-the-web-host}

Apenas o anfitrião web executa serviços alojados:

| Serviço | Finalidade |
|---|---|
| `IndexingCoordinator` | Fila durável de indexação (persistida como execuções), coalescência, o agendador por intervalos, observadores do sistema de ficheiros com debounce, recuperação de execuções interrompidas no arranque. Executa duas execuções de indexação ao mesmo tempo por predefinição (`ContextIndex:Monitoring:Budgets:MaxConcurrentIndexingRuns`, no máximo 16): os projetos têm as suas próprias bases de dados, pelo que diferentes projetos são indexados em paralelo. |
| `StorageJobRunner` | Tarefas de transferência de um projeto para outra base de dados e de reindexação. |
| `DatabaseConnectorHealthMonitor`, `FirstRunConnectorImport` | Estado da ligação PostgreSQL guardada; importação de uma ligação fornecida na configuração inicial. |
| `NotificationDispatcher` | A caixa de saída durável `ci_notification_deliveries`, com novas tentativas e espera progressiva. |
| `ResourceMonitor`, `AlertEvaluator`, `MetricRollupService`, `TelemetryFlushService` | Recursos do sistema, alertas, agregações de métricas e telemetria de pedidos/MCP. |
| `UsageFlushService`, `UsageStatisticsBackgroundService` | Métricas de utilização; as estatísticas anónimas de utilização. |
| `ChatRuntimeMaintenanceService`, `ModelEventFlushService` | Poupança de energia e manutenção dos modelos de chat carregados; o registo de eventos dos modelos. |
| `UpdateCheckBackgroundService` | A verificação opcional de atualizações. |
| `MaintenanceService` | Manutenção diária da retenção. |
| `PluginAuditFlushService`, `ServiceLifecycleNotifier` | Eventos de plugins registados antes de a base de dados estar pronta; notificações de início e paragem do serviço. |

### Eventos de domínio {#domain-events}

`ContextIndex.Core.Events` define os eventos dentro do processo (`IndexRunQueued`, `IndexRunStarted`, `IndexRunProgressed`,
`IndexRunCompleted`, `ProjectChanged`, `SettingsChanged`, `ModelInstalled`) e o publicador `IDomainEventPublisher`. Os processadores
implementam `IDomainEventHandler<TEvent>` e são registados no método `Add…Module` do módulo; as falhas dos processadores são registadas e nunca
chegam ao publicador. Por exemplo, o coordenador de indexação processa `ProjectChanged` e `SettingsChanged` para reagendar projetos.

### Blazor Server e o dispatcher do circuito {#blazor-server-and-the-circuit-dispatcher}

A interface interativa utiliza Blazor Server. O dispatcher de um circuito trata os seus eventos, renderizações e navegações um de cada vez, e
Microsoft.Data.Sqlite, EF Core sobre SQLite e a inferência ONNX executam trabalho «assíncrono» de forma síncrona, pelo que uma consulta lenta no dispatcher atrasaria
todos os cliques desse utilizador. Por isso, as páginas nunca executam trabalho dos serviços no dispatcher:

- As páginas derivam de `AppComponentBase` e chamam os serviços através de `QueryAsync` / `ExecuteAsync` (com um limite de operações por utilizador) ou
  `WithServicesAsync` / `InBackgroundAsync`. Executam o trabalho no conjunto de threads (`CircuitWork`) e deixam de aguardar por ele quando se sai
  da página; os resultados são atribuídos após o `await`, de novo no dispatcher.
- A pesquisa global da barra superior (`ContextIndex.Web.QuickSearch`) executa os seus grupos da mesma forma, com um token de cancelamento por
  tecla premida, pelo que uma consulta substituída para imediatamente (em SQLite, através de `sqlite3_interrupt`).

## Armazenamento: uma base de dados de gestão, uma base de dados por projeto {#storage}

Uma **base de dados de gestão** (SQLite ou PostgreSQL, uma por instalação) contém utilizadores, funções, permissões, chaves de API, dados OAuth
(OpenIddict), projetos, pastas de origem, ligações entre projetos, execuções de indexação, diagnóstico, auditoria, utilização, definições, aprovações de plugins, o
perfil do conector de base de dados, as atribuições de bases de dados por projeto e as tarefas de armazenamento. O seu esquema é versionado por migrações EF Core
([Migrações da base de dados](./database-migrations.md)).

O **conhecimento do projeto** (documentos, fragmentos, secções, entidades, relações, vetores) reside numa base de dados por projeto: um ficheiro SQLite
gerido em `<data>/projects`, ou uma base de dados PostgreSQL aprovisionada através da única ligação PostgreSQL guardada. Os projetos criados
antes da introdução das bases de dados por projeto, e as instalações em modo de compatibilidade (`ContextIndex:Storage:AllowSharedStorage`), utilizam as tabelas
de conhecimento partilhadas (`kn_*`) da base de dados de gestão. As tabelas de conhecimento têm a sua própria versão de esquema (`kn_meta.schema_version`).

```mermaid
flowchart LR
    Modules["Modules<br/>(search, graph, chat, MCP, API)"] -->|IKnowledgeIndexReader / Writer| Router[KnowledgeStoreRouter]
    Router -->|project id: active database| Pool[KnowledgeStorePool]
    Router -->|id: storage slot| Pool
    Pool --> S1[("SQLite file<br/>data/projects/docs-8f4c1c76.db")]
    Pool --> P1[("PostgreSQL database<br/>ci_orders_3f2a9c1b07")]
    Pool --> Shared[("Shared kn_* tables<br/>in the management database")]
```

- **`KnowledgeStoreRouter`** é o único armazenamento lógico que os módulos veem (`IKnowledgeIndexReader` / `IKnowledgeIndexWriter`). As chamadas
  por projeto são dirigidas à base de dados **ativa** do projeto; as chamadas por id são encaminhadas pela posição de armazenamento codificada no id; as leituras de vários projetos são distribuídas
  pelas bases de dados dos projetos com concorrência limitada. Só são devolvidas linhas da base de dados ativa de um projeto, pelo que as cópias
  desatualizadas deixadas noutra base de dados ficam ocultas.
- **Combinação de classificações.** As listas cujas pontuações são comparáveis (o mesmo motor de pesquisa de texto integral, ou a semelhança de cosseno do mesmo modelo de embedding)
  são combinadas por pontuação; as listas de palavras-chave de várias bases de dados de um mesmo motor são primeiro pontuadas de novo com estatísticas de todo o corpus (IDF
  de todo o corpus, comprimentos dos fragmentos renormalizados). Ambos os motores calculam o BM25 do FTS5 sobre os mesmos tokens (versão 2 do esquema de conhecimento), pelo que as
  listas de palavras-chave de SQLite e PostgreSQL apresentam classificações equivalentes; as listas com escalas diferentes (palavras-chave face a pesquisa semântica, modelos de embedding diferentes) são combinadas pela
  posição (fusão de classificações recíprocas). As bases de dados com falhas ou lentas são comunicadas por projeto (`failedProjects`) e ignoradas.
- **`KnowledgeStorePool`** abre as bases de dados dos projetos a pedido (o esquema é verificado uma vez por processo), partilha-as entre os chamadores,
  fecha-as após `ContextIndex:Storage:IdleCloseMinutes` (predefinição: 10) sem utilização e fecha as utilizadas há mais tempo quando se excede
  `ContextIndex:Storage:MaxOpenDatabases` (predefinição: 64). O fecho liberta ligações do conjunto, caches e os instantâneos vetoriais em memória do SQLite; uma base de dados nunca é fechada
  enquanto estiver cedida para utilização. No PostgreSQL, as ligações inativas das bases de dados inativas são fechadas quando se excede o orçamento de ligações.
- **Os ids de conhecimento** contêm a posição da base de dados nos bits mais significativos: `id = slot × 2^40 + local id`. As tabelas partilhadas ocupam a posição 0 (os ids
  das instalações mais antigas não mudam), as bases de dados dedicadas utilizam as posições 1–8191 e os ids mantêm-se abaixo de 2^53 (exatos em JavaScript e JSON).
  Depois de um projeto ser transferido para outra base de dados, os seus ids mudam; os caminhos e as chaves das entidades não mudam, pelo que os clientes citam `project/source/path:lines` ou
  chaves de entidades (`KnowledgeIds.cs`).
- **SQLite** utiliza WAL, `busy_timeout`, leituras mapeadas em memória e um escritor dentro do processo por ficheiro, pelo que diferentes projetos são indexados em paralelo.
  **PostgreSQL** utiliza um `tsvector` com os tokens do FTS5 (`kn_chunks.search_vector`, escrito por `PostgresFullText`, índice GIN) classificado com
  o BM25 do FTS5, e pgvector com um índice HNSW por modelo de embedding
  ([Pesquisa por palavras-chave no PostgreSQL](../administration/database.mdx#keyword-search-on-postgresql)).

A escolha entre ambos, a ligação, o aprovisionamento e a transferência de projetos são tópicos de administração:
[Base de dados](../administration/database.mdx) e [Ligações de base de dados](../administration/database-connections.mdx).

## O pipeline de indexação {#the-indexing-pipeline}

`IndexingPipeline` (`ContextIndex.Modules.Indexing/Pipeline`) transforma os ficheiros das pastas de origem de um projeto em conhecimento. Uma
concessão por projeto (`ProjectIndexLease`) garante que um projeto é indexado por uma única execução de cada vez, incluindo entre o anfitrião web e a CLI.

```mermaid
flowchart LR
    A[Connector<br/>lists files] --> B[Change detection<br/>blob id, size and mtime, SHA-256]
    B --> C[Analyzers<br/>content, fragment, corpus]
    C --> D[Storage<br/>atomic replace per document]
    D --> E[Linker<br/>resolve relation targets]
    E --> F[Embeddings<br/>missing vectors per model]
    F --> G[(Project database)]
```

1. **Origens.** Um conector lista os ficheiros de uma pasta: uma árvore de trabalho Git (`git ls-files`, respeita `.gitignore`, assinala ficheiros
   sem commit, suporta worktrees ligadas), uma referência Git ou um espelho privado de um repositório remoto (lê blobs com commit, nunca a árvore
   de trabalho) ou o sistema de ficheiros simples (com análise de `.gitignore`). A seleção de ficheiros (`FileSelection/FileFilter.cs`) aplica as listas de extensões, as
   exclusões e as regras para ficheiros com segredos.
2. **Deteção de alterações.** Os ids dos blobs Git ou o tamanho e a hora de modificação permitem ignorar ficheiros inalterados; um SHA-256 do conteúdo confirma uma alteração. Os ficheiros
   eliminados só são removidos após uma análise completa; as mudanças de nome são detetadas pelo hash do conteúdo (os respetivos embeddings são reutilizados).
3. **Análise.** Os analisadores aplicáveis são executados de forma isolada, com tempos limite e um disjuntor. Os blocos de código delimitados e os blocos HTML na
   documentação são encaminhados para analisadores de fragmentos (SQL, Mermaid, HTML). Os analisadores de corpus (C# com Roslyn, manifestos de compilação) veem uma pasta
   inteira. Cada analisador comunica entidades, relações com a respetiva certeza, secções e fragmentos com intervalos de linhas exatos. As linguagens com uma
   gramática Tree-sitter (TypeScript, Python, Java, Go, Rust, C/C++, ...) são tratadas pelo analisador `tree-sitter` e as suas chamadas entre
   ficheiros pelo analisador de corpus `tree-sitter-calls`; as restantes linguagens (Kotlin, Swift, PowerShell, ...) pelo analisador estrutural `code`,
   que também é a alternativa de recurso do analisador Tree-sitter, e os formatos de configuração pelo analisador `config`. A versão do analisador
   faz parte da impressão digital de cada documento, pelo que uma nova versão do analisador volta a analisar os respetivos ficheiros. Detalhes:
   [Analisadores e linguagens](./analyzers.md).
4. **Armazenamento.** Um documento com os seus fragmentos, secções e factos é substituído atomicamente. Os factos são delimitados pela origem (`file`,
   `corpus:<analyzer>`, `linker:mentions`).
5. **Ligação** (`KnowledgeLinker`, `EntityResolver`). Os destinos das relações são resolvidos no projeto e nos projetos a ele ligados: primeiro pela
   chave exata, depois por um nome único (`resolution: name`), caso contrário como `ambiguous`, `unresolved` ou `external`. As relações potenciais (menções no texto,
   rótulos de diagramas) são adicionadas como *inferidas*.
6. **Embeddings** (`EmbeddingIndexer`). Os vetores em falta são calculados por (modelo, hash do texto); modelos diferentes nunca partilham um espaço
   vetorial e nunca se volta a calcular o embedding de texto inalterado. O fornecedor ONNX incorporado efetua a inferência de cada texto sem preenchimento (tamanho de lote 1), com
   operadores de uma única thread, e executa um texto por núcleo físico em simultâneo numa sessão partilhada, pelo que os vetores não dependem dos
   textos que partilham uma chamada e são reproduzíveis; uma consulta de pesquisa durante a indexação não espera pelo lote de indexação.

As novas tentativas (`RetryPolicy`), o cancelamento, o progresso (`IndexProgressTracker`, o evento `IndexRunProgressed`) e o diagnóstico por ficheiro fazem parte
do pipeline; o orçamento de CPU para indexação limita o seu ritmo (`IIndexingThrottle`).

### O analisador incremental de corpus C# {#the-incremental-c-corpus-analyzer}

O analisador de corpus C# é incremental (`IIncrementalCorpusAnalyzer`). Continua a compilar todos os ficheiros da pasta, mas, após uma alteração,
volta a extrair factos apenas dos ficheiros alterados e dos ficheiros que mencionam pelo nome uma declaração alterada:

- Compara a **superfície de declaração** anterior com a atual (assinaturas, atributos, inicializadores de campos; sem corpos, comentários ou
  espaços em branco). Uma edição apenas no corpo volta a analisar só o ficheiro editado; um membro cujo nome ou tipo foi alterado, ou que foi removido, também leva a uma nova análise de todos os ficheiros que
  mencionam o seu nome, pelo que os chamadores perdem ou mudam as suas relações de chamada.
- As alterações cujo efeito não pode ser rastreado pelo nome desencadeiam uma análise completa: tipos base, operadores, indexadores e delegados, diretivas using globais,
  membros associados por padrões da linguagem (`GetEnumerator`, `Deconstruct`, operadores de consulta, …), alterações nos cabeçalhos de tipos dos quais outros tipos
  derivam e alterações que atingem mais de metade dos ficheiros.
- Os factos de EF Core (entidades, mapeamentos `ToTable` / `[Table]`) são mantidos por ficheiro no estado do analisador (`kn_meta`, chave
  `corpus-state:<analyzer>:<folder>`); quando mudam, os ficheiros que os declaram e todos os DbContexts são analisados novamente. O estado é limpo
  durante a escrita dos factos e quando uma análise falha, pelo que uma execução interrompida é seguida de uma análise completa; uma reconstrução completa ignora-o.

A seleção baseada no nome é uma aproximação conservadora, verificada por comparação com análises completas nos testes, e não uma prova; uma reconstrução
completa volta a derivar tudo. O diagnóstico dos ficheiros que não são analisados novamente não volta a ser comunicado.

## O modelo de conhecimento {#the-knowledge-model}

- **As chaves das entidades** são normalizadas e estáveis por projeto: `table:sales.orders`, `column:sales.orders.customerid`,
  `type:myapp.orders.orderservice`, `method:myapp.orders.orderservice.save(order)`, `endpoint:get /api/orders/{id}`,
  `document:docs/orders.md`, `section:docs/orders.md#l12`. As referências apenas por nome utilizam `any:<name>`.
- **Certeza** é associada a cada definição de entidade e relação e nunca é elevada: `verified` (analisador sintático ou compilador),
  `documented` (declarado na documentação), `inferred` (potencial, baseado no nome; apenas a pedido), `unknown`. O DDL num ficheiro `.sql` de uma
  pasta de código é *verificado*; o DDL na documentação é *documentado*. A consulta por predefinição inclui factos verificados e documentados; os factos
  inferidos exigem `includeInferred=true` e são identificados como tal.
- **Proveniência**: projeto, pasta de origem, caminho, intervalo de linhas, branch e commit Git, e se o ficheiro tinha alterações sem commit.

## Pesquisa e recuperação {#search-and-retrieval}

A pesquisa por palavras-chave (FTS5 em SQLite, `tsvector` em PostgreSQL) e a pesquisa semântica (uma pesquisa exata com SIMD em instantâneos de vetores em memória em
SQLite, pgvector em PostgreSQL) são executadas em cada base de dados de projeto. O modo híbrido combina as duas listas através da fusão de posições recíprocas. Quando a consulta
menciona um símbolo definido por um ficheiro de origem entre os resultados (o nome do ficheiro ou uma entidade indexada), os resultados em ficheiros de teste perdem uma pequena
percentagem configurável da sua pontuação (*Definições → Predefinições de pesquisa → Penalização de ficheiros de teste*, predefinição de 10 %, 0 = desativada), para que a definição apareça
antes dos seus testes; as consultas sobre testes não são afetadas (`TestFiles`, [Definições antes dos seus testes](../user-guide/search.mdx#definitions-before-tests)).
Os resultados são agrupados por documento e paginados; entre projetos, o router combina as classificações de cada base de dados conforme descrito [acima](#storage). As consultas ao
grafo (dependências, análise de impacto, relações entre entidades) percorrem as relações resolvidas com filtros de certeza, em largura, com
limites de profundidade e de nós.

### O explorador de grafos {#the-graph-explorer}

O explorador (`/graph` na interface, `/api/v1/graph/explorer/…`, as ferramentas MCP `get_architecture_map`, `get_file_dependencies` e
`get_cross_project_map`) é construído apenas a partir de factos indexados e sustentados pelo código de origem. As suas vistas estão descritas no guia do utilizador
([Explorador de arquitetura e grafos](../user-guide/graph-explorer.mdx)); o funcionamento interno:

- **Os identificadores dos nós** incluem o projeto e são estáveis: `e:{project}|{entity key}` (entidades), `f:{project}/{source}/{path}` (ficheiros), `d:…`
  (diretórios), `s:…` (pastas de origem), `m:…` (módulos), `p:{project}` (projetos). As entidades de projetos diferentes nunca são combinadas,
  mesmo quando partilham uma chave. Uma relação só sai de um projeto quando o mecanismo de ligação a resolve através de uma ligação entre projetos configurada;
  as relações resolvidas entre projetos **apenas pelo nome** são assinaladas como inferidas, e os extremos com exatamente a mesma chave em dois projetos
  ligados por uma ligação *depende de* aparecem como uma aresta `implemented_by` inferida (resolução `link-key`).
- **As funções de arquitetura** têm um `roleCertainty`: *verificada* quando um tipo base resolvido pelo compilador comprova a função (`BackgroundService`,
  `IHostedService`, `DbContext`, `ControllerBase`, `Hub` de SignalR) ou o tipo expõe um endpoint, *documentada* para os tipos declarados na
  documentação, *inferida* para convenções de nomenclatura (`…Service`, `…Repository`, `…Client`, `Program`, `main`). Os limites dos módulos são
  as pastas de nível superior (inferidos).
- **Autorização.** Cada projeto solicitado é autorizado individualmente e lido da sua própria base de dados; as relações com projetos que o
  chamador não pode ler aparecem como referências não resolvidas. Os projetos com falhas são listados em `failedProjects`; os restantes continuam a ser devolvidos.
- **Limites.** `depth`, `maxNodes` (predefinição de 150, no máximo o limite de nós do grafo configurado) e `maxEdges` (predefinição de quatro por nó) são limitados
  pelos limites do grafo nas definições; são expandidos, no máximo, 40 nós por pedido. Em cada pedido, o grafo de ficheiros lista, no máximo, 20 000 ficheiros e
  analisa as dependências de, no máximo, 600; cada vista lê, no máximo, 30 000 chaves de entidades e 60 000 linhas de relações; o mapa de arquitetura
  mantém, no máximo, 400 componentes por projeto. Quando um limite é atingido, o resultado indica-o (`truncated`, `omittedNodes`, `omittedEdges`,
  `scanLimitReached`, notas).
- **Sem estado e com cache.** O pedido contém o estado completo da vista (as ligações podem ser partilhadas). Os ciclos são detetados no grafo
  devolvido (componentes fortemente conexas, com um máximo de 20 listadas, arestas assinaladas com `inCycle`). Os resultados completos são mantidos em cache durante 90 segundos por
  chamador, projetos com permissão de leitura, pedido e geração de conhecimento; os resultados parciais e o mapa entre projetos não são mantidos em cache.
- **Área de desenho.** Cytoscape.js (MIT), alojado localmente em `wwwroot/lib/cytoscape`, com uma disposição determinística. A vista de tabela é a
  alternativa acessível completa e substitui a área de desenho abaixo de 720 px.

`tests/ContextIndex.IntegrationTests/Performance/GraphExplorerPerformanceTests.cs` verifica cada vista com um projeto sintético de
4 000 ficheiros (4 000 classes, 20 000 métodos, 40 000 chamadas).

## O ambiente de execução do chat {#the-chat-runtime}

O Chat de IA opcional (desativado por predefinição) encontra-se em `ContextIndex.Modules.Chat`. O comportamento visível para o utilizador está descrito em
[Chat de IA](../user-guide/ai-chat.mdx) e [Modelos de IA locais](../user-guide/local-ai-models).

```mermaid
flowchart LR
    Q[Question] --> Scope[Scope and model<br/>permissions re-checked]
    Scope --> Ev[EvidenceRetriever<br/>hybrid search, P1 ...]
    Scope --> Tools[Project tools<br/>D1, D2 ...]
    Scope --> Web[Web search<br/>W1 ..., optional]
    Ev --> Prompt[PromptBuilder]
    Tools --> Prompt
    Web --> Prompt
    Prompt --> Rt[ChatModelRuntime<br/>slots, queues, residency]
    Rt --> L[LlamaCppChatBackend]
    Rt --> O[Ollama and OpenAI-compatible<br/>endpoint backends]
    Rt --> Att[AnswerAttribution<br/>citations validated]
```

- **Pipeline RAG** (`Rag/`): `QuestionAnalyzer` (idioma, consulta de recuperação, identificadores), `EvidenceRetriever` (pesquisa híbrida nas
  próprias bases de dados dos projetos com uma expansão limitada das relações, no máximo duas passagens por documento, equilibradas entre projetos),
  `SecretRedactor`, `MemoryNotes`, `ReplyLanguage`, `PromptBuilder` (as fontes são dados não fidedignos: cada uma é envolvida num elemento `<source …>`
  cuja etiqueta de fecho contém um nonce aleatório por pedido) e `AnswerAttribution` (cada marcador de citação é validado face
  às fontes fornecidas ao modelo; os identificadores desconhecidos são assinalados como não verificados).
- **Ferramentas de projeto** (`Tools/`): ferramentas só de leitura que o modelo pode chamar, autorizadas por projeto e por chamada; a estrutura do projeto e as
  notas de versão também são ferramentas. O modelo não pode executar código, comandos ou consultas, abrir ligações ou alterar ficheiros.
- **`ChatModelRuntime`** (`Runtime/`) é o único ambiente de execução partilhado do processo. Mantém o estado por modelo: gerações paralelas por modelo
  e um limite global do servidor, uma fila por modelo, vários modelos residentes dentro de um orçamento de memória, carregamento automático, descarregamento da memória do modelo inativo
  utilizado há mais tempo quando permitido, poupança de energia, progresso do carregamento e registo de eventos do modelo. Antes de cada carregamento, a colocação é
  resolvida (`ModelPlacementResolver`): a GPU fixada ou a CPU, caso contrário a escolha automática; um plugin `model-placement` pode planear uma
  divisão por camadas ou várias réplicas.
- **Backends** que implementam `IChatBackend`: `LlamaCppChatBackend` (`ContextIndex.Infrastructure.LlamaCpp`, ficheiros GGUF no processo, CPU ou
  backend Vulkan de llama.cpp, um autoteste da GPU por dispositivo) e os backends de endpoint `OllamaChatBackend` e
  `OpenAiCompatibleChatBackend` (`ContextIndex.Infrastructure/Chat`). O assembly LLamaSharp e a biblioteca nativa são carregados na
  primeira geração de um chat ativado, nunca no arranque.
- **Respostas em segundo plano** (`Background/ChatAnswerManager`): as respostas continuam a ser geradas quando se sai da página e são recuperadas após um
  reinício (`ChatAnswerRecovery`). A transmissão em fluxo é enviada para a página através de SignalR e para a API como eventos enviados pelo servidor.

Apenas as sessões do navegador com sessão iniciada e, através da HTTP API, as chaves de API com o âmbito `write` ou `admin` podem utilizar o chat (as chaves só de leitura e os tokens OAuth não), as conversas são privadas para o seu proprietário e cada
pergunta volta a verificar as permissões do projeto.

## MCP {#mcp}

`ContextIndex.Mcp` contém as ferramentas (`KnowledgeTools`, todas só de leitura), as instruções do servidor e a telemetria
(`McpTelemetry`). Ambos os transportes utilizam a mesma classe de ferramentas:

| Transporte | Anfitrião | Acesso |
|---|---|---|
| stdio | `contextindex mcp` (`AddContextIndexMcpStdio`) | O leitor local: o índice nesta máquina, só de leitura, nunca altera o esquema. |
| Streamable HTTP | `/mcp` no anfitrião web | Chaves de API ou tokens de acesso OAuth; aplicam-se as permissões de projeto do chamador. |

As ferramentas, os seus parâmetros e resultados: [Referência das ferramentas](../mcp/tools.md); ligação de clientes: [Ligar um agente de programação](../mcp/connect-a-client.md).

## A HTTP API {#the-http-api}

`ContextIndex.Api` mapeia a API com versões em `/api/v1` como APIs mínimas (`ApiEndpoints.cs` e um ficheiro por área), valida
parâmetros, devolve erros no formato de detalhes de problemas (`ApiProblems.cs`) e descreve-se num documento OpenAPI (`/openapi/v1.json`, a
referência traduzida em `/api/docs`). A autenticação (cookie de sessão, chave de API, token bearer OAuth) e a regra CSRF são tratadas pelo anfitrião
web (`src/ContextIndex.Web/Security`). Consulte [HTTP API](../http-api/index.md).

## O anfitrião de plugins {#the-plugin-host}

Os plugins estão desativados por predefinição. A parte do anfitrião encontra-se em `ContextIndex.Infrastructure/Plugins`:

| Tipo | Função |
|---|---|
| `PluginPackageScanner` | Descobre pacotes e lê os seus metadados; não é executado código de plugins. |
| `PluginApproval`, `PluginApprovalBootstrap`, `PluginTrustStore` | Aprovação pelo SHA-256 de todo o pacote (configuração ou *Administração → Plugins*), chaves de editores de confiança e assinaturas. |
| `PluginLoader` | Carrega um plugin aprovado a partir de bytes verificados para o seu próprio contexto de carregamento (não descarregável: uma versão substituída permanece em memória até um reinício). |
| `PluginRuntime` | Gere os plugins carregados. As contribuições dos analisadores (analisadores de conteúdo, corpus e fragmentos, analisadores sintáticos de diagramas) são publicadas no `AnalyzerRegistry` como instantâneos imutáveis e podem ser ativadas e desativadas durante a execução; os conectores de origem e os fornecedores de embeddings tornam-se serviços de injeção de dependências no arranque, pelo que os plugins que os disponibilizam entram em vigor após um reinício. |
| `PluginPackageInstaller`, `PluginLicenseService`, `PluginAdministrationService` | Instalação, atualização e remoção de pacotes, licenças de plugins licenciados, a API de administração. |
| `PluginPlacementStrategySource` | Estratégias de colocação de modelos dos plugins ativos para o ambiente de execução do chat. |

O ContextIndex só aceita extensões assinadas pelo ContextIndex. Um administrador verifica as permissões pedidas e aprova a instalação ou a atualização antes de a extensão ser executada.

## Notificações para programadores {#notifications-for-developers}

Emita um evento através de `INotificationPublisher` (`ContextIndex.Core.Notifications`). Os novos tipos de evento são adicionados a
`NotificationEventTypes`, `NotificationCatalog` e aos recursos `NtfType_` / `NtfTitle_` / `NtfBody_` nos nove idiomas
([Localização](./localization.md)). A publicação nunca lança exceções.

O ambiente de execução dos modelos de IA utiliza `IAiModelNotifications` (registado em todos os anfitriões; sem efeito fora do anfitrião web):

| Método | Tipo de evento |
|---|---|
| `ModelLoadedAsync(model, device)` | `ai.model.loaded` |
| `ModelUnloadedAsync(model, reason?)` | `ai.model.unloaded` |
| `ModelLoadFailedAsync(model, reason)` | `ai.model.load_failed` |
| `OutOfMemoryAsync(model, device, requiredBytes?, availableBytes?)` | `ai.model.out_of_memory` |
| `EnergySaveUnloadAsync(model, idle)` | `ai.model.energy_save_unload` |
| `DownloadFinishedAsync(model, bytes, userId?)` | `ai.model.download_finished` |
| `DownloadFailedAsync(model, reason, userId?)` | `ai.model.download_failed` |
| `InstanceLoadedAsync`, `InstanceUnloadedAsync`, `InstanceLoadFailedAsync`, `InstanceEnergySaveUnloadAsync` | os mesmos tipos, por instância do modelo |

- Os métodos que têm em conta a instância colocam o identificador da instância do modelo em `NotificationEvent.Data` (`model`, `instance`). O núcleo tem uma instância por
  modelo (`0`); as réplicas de um plugin de colocação acrescentam «(instância N)» ao texto e são desduplicadas por instância.
- Passe identificadores ou nomes a apresentar dos modelos, nomes de dispositivos e motivos curtos sem caminhos de ficheiros, prompts ou segredos; os textos são limitados a uma linha de
  120 caracteres. A chave de desduplicação é tipo + modelo, pelo que um modelo que falhe repetidamente é comunicado uma vez por janela.
- O ambiente de execução envia as suas notificações em segundo plano: uma notificação lenta ou com falhas nunca atrasa nem faz falhar um carregamento, um descarregamento da memória ou uma
  resposta. Os modelos de endpoint (Ollama, compatíveis com OpenAI) não ocupam memória no servidor e não originam notificações.

Os canais, as permissões e as definições de entrega são temas de administração: [Notificações](../administration/notifications.mdx).

## Páginas relacionadas {#related-pages}

- [Analisadores e linguagens](./analyzers.md)
- [Migrações da base de dados](./database-migrations.md)
- [Testes](./testing.md)
- [Executar a partir do Visual Studio](./visual-studio)
- [Referência das ferramentas MCP](../mcp/tools.md) e [HTTP API](../http-api/index.md)

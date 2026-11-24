---
title: Referência das ferramentas
description: Todas as ferramentas MCP do ContextIndex com os respetivos argumentos (tipo, predefinição, limites), campos dos resultados e mensagens de erro, além de chaves de entidade, certeza e filtros de evidências partilhados pelas ferramentas de grafo.
---

O ContextIndex regista **15 ferramentas só de leitura**. São as mesmas no servidor stdio local e no endpoint remoto `/mcp`, e a
página [Integrações e MCP](./connect-a-client.md#the-integrations-mcp-page) apresenta-as em <span class="ci-ui">Ferramentas MCP</span>.
Esta página descreve cada argumento e cada campo dos resultados tal como o servidor os implementa. As descrições das ferramentas entre aspas são as que
os agentes recebem em `tools/list`.

## Visão rápida {#at-a-glance}

| Ferramenta | Respostas | Pergunta típica |
|---|---|---|
| [`search_knowledge`](#search_knowledge) | Passagens de documentação e código, com citações | «Onde é alterado o estado da encomenda?» |
| [`get_document`](#get_document) | O texto de um documento, por intervalos de linhas | «Mostre as linhas 40–80 de schema.sql.» |
| [`get_document_hierarchy`](#get_document_hierarchy) | A árvore numerada da documentação (1, 1.1, 1.1.2 …) | «O que está incluído no capítulo 1.2?» |
| [`get_table_details`](#get_table_details) | Colunas, chaves, índices, triggers e utilizações de uma tabela ou vista | «Como é a tabela Orders e quem escreve nela?» |
| [`find_entities`](#find_entities) | Entidades por nome: tabelas, classes, métodos, endpoints, funcionalidades … | «Existe uma classe chamada PaymentService?» |
| [`get_entity_relationships`](#get_entity_relationships) | Definições e relações diretas de uma entidade | «O que chama o OrderService e o que o chama?» |
| [`trace_dependencies`](#trace_dependencies) | Um grafo de dependências com vários níveis | «De que depende a finalização da compra, até três níveis de profundidade?» |
| [`analyze_impact`](#analyze_impact) | O que pode ser afetado por uma alteração, agrupado por tipo | «O que deixa de funcionar se alterar a tabela Orders?» |
| [`get_impact_diagram`](#get_impact_diagram) | Um fluxograma Mermaid das relações | «Desenhe o que utiliza Orders.» |
| [`get_project_structure`](#get_project_structure) | Subprojetos, soluções, dependências, pontos de entrada, testes, árvore de pastas | «Que projetos fazem parte da solução?» |
| [`get_project_information`](#get_project_information) | Projetos, pastas de origem, estado do Git, ligações, estatísticas | «Que projetos estão indexados?» |
| [`get_indexing_status`](#get_indexing_status) | Execuções de indexação em curso e recentes, embeddings pendentes, problemas | «O índice está atualizado?» |
| [`get_architecture_map`](#get_architecture_map) | Módulos, serviços, controladores, acesso a dados e a comunicação entre eles | «Mostre a arquitetura do backend.» |
| [`get_file_dependencies`](#get_file_dependencies) | De que depende um ficheiro e o que depende dele | «Quem utiliza Orders.cs?» |
| [`get_cross_project_map`](#get_cross_project_map) | Relações entre projetos | «Como se ligam a aplicação móvel e a API?» |

Não existem recursos MCP nem prompts.

## Como são devolvidos os resultados {#result-format}

- Cada chamada devolve **um bloco de conteúdo de texto** com um documento JSON (nomes em camelCase, valores de enumeração em minúsculas). Os campos cujo valor
  é `null` são omitidos. `get_impact_diagram` é a exceção: o seu texto é o próprio código-fonte Mermaid.
- Não existe `structuredContent` nem `outputSchema`; analise o texto JSON.
- Cada localização inclui o projeto, a pasta de origem (`source`), o caminho relativo a essa pasta e linhas numeradas a partir de 1. Os resultados da pesquisa
  incluem também uma `citation` pronta a utilizar (`project/source/path:start-end`).
- Os resultados contêm apenas projetos que o autor da chamada tem permissão para ler (todos os projetos ativados no caso do servidor stdio local).

## Conceitos comuns {#common-concepts}

### Chaves e nomes de entidades {#entity-keys}

As ferramentas de grafo recebem uma `entity` (ou `table`): uma **chave** devolvida por outras ferramentas ou um **nome**.

| Entrada | Exemplo | Resolução |
|---|---|---|
| Chave | `table:sales.orders`, `type:shop.backend.order`, `endpoint:get /api/orders/{id}`, `feature:order management`, `module:billing` | Chave exata. As chaves SQL são normalizadas (`table:dbo.Orders` → `table:dbo.orders`). As chaves podem conter espaços. |
| Nome | `Orders`, `OrderService` | Correspondência de nome sem distinção entre maiúsculas e minúsculas. Se não houver correspondência, o nome é testado como chave de tabela, vista, tipo e funcionalidade. |
| Nome qualificado | `dbo.Orders`, `sales.Orders` | A correspondência é feita pelo último segmento, seguindo-se a comparação com a parte final qualificada. |

Os documentos e as secções não são resolvidos por nome. Quando um nome corresponde a várias entidades e nenhuma é claramente a definição mais forte, a
chamada falha e apresenta os candidatos, por exemplo:
<span class="ci-msg">'Orders' matches 2 entities. Use one of the keys. Candidates: table:archive.orders (table, schema.sql:3), table:sales.orders (table, schema.sql:9)</span>
(no máximo 25 candidatos). Repita a chamada com uma das chaves ou restrinja `projectIds`. Uma chave ou um nome de entidade tem de ter entre 1 e 512 caracteres.

### Certeza {#certainty}

| Valor | Significado |
|---|---|
| `verified` | Comprovado por um analisador sintático ou compilador (restrição DDL, símbolo Roslyn resolvido, manifesto de compilação) |
| `documented` | Declarado explicitamente na documentação (tabelas estruturadas, diagramas, front matter, DDL documentado, ligações) |
| `inferred` | Heurístico (correspondência de nome, menção no texto, convenção de nomenclatura): apenas uma relação potencial |
| `unknown` | Destino ou natureza indeterminados: referências não resolvidas ou ambíguas |

Por predefinição, as ferramentas de grafo utilizam factos **verificados e documentados**. `includeInferred=true` acrescenta os factos inferidos;
`minimumCertainty` (`verified`, `documented` ou `inferred`) define explicitamente o nível mínimo de certeza e **sobrepõe-se** a `includeInferred`.
`minimumCertainty=verified` mantém apenas factos comprovados por código ou DDL; os factos excluídos são contabilizados nas notas de completude. Cada
resultado de grafo indica o que utilizou em `includedCertainty` (por exemplo, `verified,documented`).

As relações incluem também uma `resolution`: `exact`, `name` (resolvida apenas pelo nome), `ambiguous`, `unresolved`, `external` ou `pending`.

### Filtros de evidências {#common-filters}

A maioria das ferramentas aceita os mesmos três filtros. Aplicam-se aos **documentos de evidência** de um facto: as entidades e as relações são armazenadas
uma vez por cada documento em que foram encontradas, e um facto é considerado quando pelo menos um dos seus documentos de evidência passa nos filtros. Uma relação encontrada num
ficheiro com commit e numa cópia sem commit passa, por isso, no filtro `committedOnly` através do ficheiro com commit, e só essa evidência é
devolvida.

| Argumento | Tipo | Predefinição | Efeito |
|---|---|---|---|
| `branch` | string | – | Apenas factos com evidências de documentos indexados a partir deste branch Git. |
| `approvedOnly` | boolean | `false` | Apenas factos com evidências de pastas de origem aprovadas (centrais); as cópias de trabalho locais são excluídas. |
| `committedOnly` | boolean | `false` | Apenas factos com evidências de conteúdo com commit; as alterações locais sem commit são excluídas. |

Cada localização de evidência (`evidence`, `location`, `primaryLocation`) inclui `scope` (`local` ou `approved`), `branch`, `commit` e
`uncommitted`. Os resultados cujas evidências são **apenas** conteúdo sem commit são assinalados com `uncommittedOnly: true`, os resultados com evidências apenas locais
com `localOnly: true`, e os itens de impacto alcançados apenas através dessas relações com `pathUncommitted: true`. Sem filtros, os factos locais e
sem commit são incluídos e assinalados, para que o programador veja o efeito da sua cópia de trabalho; os agentes que têm de se basear em
conhecimento revisto passam `approvedOnly=true` e/ou `committedOnly=true`.

### Objetos de resultado partilhados {#shared-objects}

**Localização** (`primaryLocation`, `location`, `evidence`): `documentId`, `projectId`, `source`, `path`, `startLine`, `endLine`,
`certainty`, `scope`, `branch`, `commit`, `uncommitted`.

**Resumo da entidade** (em `find_entities`, `get_entity_relationships`, `get_table_details`): `key`, `kind`, `name`, `qualifiedName`,
`projects`, `primaryLocation`, `definitions` (número de definições), `certainty` (a mais forte), `uncommittedOnly`, `localOnly`.

**Definição**: `location`, `signature`, `description`, `properties` (por exemplo, `{"schema": "sales"}`), `origin`.

**Relação** (em `get_entity_relationships`, `get_table_details`): `kind` (por exemplo, `foreign_key`, `calls`, `reads`, `writes`,
`maps_to`, `on_table`), `direction` (`outgoing` ou `incoming`), `otherKey`, `otherName`, `otherKind`, `certainty`, `resolution`,
`evidence`, `description`, `crossProject`, `uncommittedOnly`, `localOnly`.

**Nó do grafo** (em `trace_dependencies`, `analyze_impact`): `key`, `kind`, `name`, `projects`, `distance` (passos desde o início),
`resolved`, `location`, `uncommittedOnly`, `localOnly`.

**Aresta do grafo**: `from`, `to`, `kind`, `certainty`, `resolution`, `evidence`, `crossProject`, `uncommittedOnly`, `localOnly`.

**Completude** (ferramentas de grafo): `truncated`, `unresolvedReferences`, `ambiguousReferences`, `excludedInferredEdges`, `cyclesDetected`,
`notes` (explicações em linguagem natural, como <span class="ci-msg">The node limit was reached; the result is truncated.</span>) e
`isComplete` (true quando nada foi truncado, ficou por resolver ou é ambíguo).

**Grafo do explorador** (`get_architecture_map`, `get_file_dependencies`, `get_cross_project_map`):

| Campo | Conteúdo |
|---|---|
| `view` | `architecture`, `files` ou `cross-project` |
| `nodes[]` | `id` (estável dentro da vista, por exemplo, `m:shop/backend`; passe-o em `expand`), `kind`, `category`, `label`, `key`, `projectId`, `parent`, `isGroup`, `collapsed`, `memberCount`, `counts` (membros por tipo), `summary`, `role`, `roleCertainty`, `certainty`, `location`, `resolved`, `focus`, `distance`, `expandable`, `storage`, `status`, `uncommittedOnly`, `localOnly`, `properties` |
| `edges[]` | `id`, `source`, `target`, `kind`, `certainty`, `verified`, `inferredOnly`, `resolution`, `count` (relações agregadas na aresta), `aggregated`, `crossProject`, `crossBoundary` (entre módulos ou projetos), `inCycle`, `declared`, `uncommittedOnly`, `localOnly`, `evidence[]` (`location`, `fromKey`, `toKey`, `fromName`, `toName`, `kind`, `certainty`, `resolution`, `origin`, `description`) |
| `focusId` | O nó do ficheiro ou projeto em foco |
| `cycles` | Listas de identificadores de nós que formam um ciclo |
| `completeness` | `truncated`, `nodeLimit`, `edgeLimit`, `omittedNodes`, `omittedEdges`, `filteredNodes`, `depthLimitReached`, `scanLimitReached`, `unresolvedReferences`, `excludedInferred`, `cyclesDetected`, `notes`, `isComplete` |
| `includedCertainty` | Os níveis de certeza utilizados |
| `projects`, `failedProjects`, `partial` | Os projetos incluídos (`id`, `name`, `storage`, `status`: `searched` ou `failed`), aqueles cuja base de dados falhou e se o resultado é parcial |
| `nodeKinds`, `relationKinds`, `branches` | Os tipos e os branches presentes (para filtragem) |
| `elapsedMs`, `generation` | Duração e geração do índice a partir da qual o resultado foi construído |

### Limites {#limits}

| Limite | Predefinição | Máximo | Definição |
|---|---|---|---|
| Resultados da pesquisa por página | 10 | 50 | `SearchDefaultPageSize`, `SearchMaxPageSize` |
| Resultados da pesquisa pagináveis | – | os primeiros 1000 | – |
| `find_entities` por página | 25 | 100 | – |
| Profundidade do grafo (`trace_dependencies`, `analyze_impact`, `get_impact_diagram`) | 3 | 8 | `GraphDefaultDepth`, `GraphMaxDepth` |
| Nós do grafo (`trace_dependencies`, `analyze_impact`) | 100 | 1000 | `GraphDefaultNodeLimit`, `GraphMaxNodeLimit` |
| Nós do explorador (`get_architecture_map`, `get_file_dependencies`, `get_cross_project_map`) | 150 | 1000 (`GraphMaxNodeLimit`) | arestas: quatro por nó |
| `get_entity_relationships` por direção | 50 | 500 | – |
| Linhas de `get_document` por chamada | 400 | 2000 | – |
| Nós / profundidade de `get_document_hierarchy` | 300 / 6 | 5000 / 20 | – |
| Subprojetos e pastas de `get_project_structure` | 200 | 1000 | – |

Os valores acima de um máximo são reduzidos para esse máximo (sem erro); os valores abaixo de 1 são aumentados para 1. As definições são definições de sistema geridas pelos
administradores (consulte [Definições](../administration/settings.mdx)).

## search_knowledge {#search_knowledge}

> Pesquise documentação e código-fonte indexados (pesquisa híbrida por palavras-chave + semântica por predefinição) num, em vários ou em todos os projetos acessíveis, mesmo
> quando utilizam bases de dados diferentes. Cada resultado indica o projeto de origem (projectId, projectName), a origem, o caminho, os números exatos das
> linhas e uma citação; failedProjects lista os projetos cuja base de dados não pôde ser pesquisada (resultado parcial). Utilize get_document para
> obter o texto completo. As consultas podem estar em qualquer idioma suportado pelo modelo de embedding (por exemplo, inglês, alemão, francês, italiano).

| Argumento | Tipo | Predefinição | Regras |
|---|---|---|---|
| `query` | string | **obrigatório** | 1 a 1000 caracteres (após remoção dos espaços em branco nas extremidades). |
| `projectIds` | string[] | todos os projetos com permissão de leitura | Identificadores desconhecidos, desativados ou sem permissão de leitura fazem a chamada falhar. |
| `mode` | string | `hybrid` | `hybrid`, `keyword` ou `semantic`. |
| `page` | integer | `1` | Numeração a partir de 1. |
| `pageSize` | integer | `10` | Limitado ao intervalo 1–50 (o máximo configurado). |
| `documentKinds` | string[] | – | Por exemplo, `markdown`, `text`, `csharp`, `sql`, `dart`, `html`, `svg`, `mermaid`. |
| `branch` | string | – | Apenas documentos indexados a partir deste branch Git. |
| `pathPrefix` | string | – | Apenas caminhos que comecem por este prefixo (`docs/` ou `source/docs/`; são aceites barras invertidas). |
| `includeLinkedProjects` | boolean | `false` | Pesquisar também os projetos ligados a partir dos selecionados. |
| `approvedOnly` | boolean | `false` | Apenas origens aprovadas (centrais). |
| `committedOnly` | boolean | `false` | Excluir documentos com alterações locais sem commit. |
| `collapseDuplicates` | boolean | `false` | Juntar passagens idênticas encontradas em vários projetos num único resultado; as outras localizações são listadas em `alsoFoundIn`. |

**Resultado.** `query`, `modeRequested`, `modeUsed`, `page`, `pageSize`, `totalResults`, `hasMore`, `projectsSearched`, `results[]`,
`relatedEntities[]`, `warnings[]`, `elapsedMs`, `projects[]` (`id`, `name`, `storage`, `status`: `searched` ou `failed`, `error`),
`failedProjects[]` (`projectId`, `reason`) e `partial`.

Cada resultado: `documentId`, `chunkId`, `projectId`, `projectName`, `storage` (`sqlite`, `postgresql`, `shared-sqlite` ou
`shared-postgresql`), `source`, `path`, `title`, `kind`, `headingPath`, `startLine`, `endLine`, `excerpt` (no máximo 8 linhas),
`excerptStartLine`, `excerptEndLine`, `score`, `matchedBy` (`keyword`, `semantic` ou `hybrid` para ambos), `branch`, `commit`,
`uncommitted`, `scope`, `otherMatchesInDocument`, `citation`, `alsoFoundIn[]` (`projectId`, `source`, `path`, `startLine`,
`documentId`). `relatedEntities[]`: `key`, `kind`, `name`, `projectId`, `documentId`, `location` (`path:line`), `relations`.

```json
{
  "query": "order status", "modeRequested": "keyword", "modeUsed": "keyword",
  "page": 1, "pageSize": 2, "totalResults": 4, "hasMore": true, "projectsSearched": ["shop"],
  "results": [{
    "documentId": 1099511627778, "chunkId": 1099511627789, "projectId": "shop", "projectName": "Shop system",
    "storage": "sqlite", "source": "database", "path": "schema.sql", "kind": "sql",
    "headingPath": "CREATE PROCEDURE sales.usp_CloseOrder", "startLine": 45, "endLine": 50,
    "excerpt": "BEGIN\n    UPDATE sales.Orders SET Status = 'Closed' WHERE Id = @OrderId;\n…",
    "excerptStartLine": 47, "excerptEndLine": 50, "matchedBy": "keyword", "scope": "local",
    "citation": "shop/database/schema.sql:45-50", "alsoFoundIn": []
  }]
}
```

`modeUsed` difere de `modeRequested` quando a pesquisa híbrida não dispõe de vetores para os projetos selecionados: a pesquisa é executada apenas por palavras-chave e
`warnings` indica <span class="ci-msg">Semantic search is unavailable for the selected projects; results are keyword-only.</span> Outros
avisos identificam projetos sem modelo de embedding, um modelo indisponível ou projetos cuja base de dados falhou (os respetivos resultados estão em falta
e `partial` é true). Sem projetos com permissão de leitura, o resultado é vazio e inclui o aviso <span class="ci-msg">No readable projects match
the request.</span>

## get_document {#get_document}

> Leia um documento indexado (por documentId ou projectId + path) com paginação por intervalos de linhas. O conteúdo é devolvido exatamente como foi indexado, com a
> linha inicial numerada a partir de 1.

| Argumento | Tipo | Predefinição | Regras |
|---|---|---|---|
| `documentId` | integer | – | Proveniente de um resultado da pesquisa. Indique este argumento ou `projectId` com `path`. |
| `projectId` | string | – | Com `path`. |
| `path` | string | – | Relativo à pasta de origem, opcionalmente com o nome da origem como prefixo (`docs/orders.md`). |
| `startLine` | integer | `1` | Primeira linha (numeração a partir de 1). |
| `endLine` | integer | – | Última linha. |
| `maxLines` | integer | `400` | Limitado ao intervalo 1–2000. |
| `includeOutline` | boolean | `false` | Acrescentar a estrutura de títulos. |

**Resultado.** `document` (`documentId`, `projectId`, `source`, `path`, `title`, `kind`, `numbering`, `language`, `lineCount`, `sizeBytes`,
`branch`, `commit`, `uncommitted`, `scope`, `indexedAt`, `modifiedAt`, `analysisStatus`), `startLine`, `endLine`, `totalLines`,
`truncated`, `nextStartLine` (quando truncado: a linha a pedir a seguir), `content` e, quando solicitado, `outline[]` (`numbering`, `title`,
`level`, `startLine`, `endLine`).

Erros: <span class="ci-msg">Specify a documentId, or a projectId together with a path (source/relative/path.md).</span> ·
<span class="ci-msg">O documento não foi encontrado ou não tem acesso ao mesmo.</span>

## get_document_hierarchy {#get_document_hierarchy}

> Hierarquia da documentação derivada de títulos numerados (por exemplo, 1.2.3) e da estrutura dos documentos, com deteção de elementos ascendentes em falta ou ambíguos.
> Não é um grafo de dependências de código.

| Argumento | Tipo | Predefinição | Regras |
|---|---|---|---|
| `projectId` | string | **obrigatório** | |
| `documentId` | integer | – | Apenas um documento (nesse caso, os títulos não numerados também são incluídos). |
| `numberingPrefix` | string | – | Apenas a subárvore desta numeração, por exemplo, `1.2`. |
| `includeUnnumbered` | boolean | `false` | Incluir títulos não numerados. |
| `maxDepth` | integer | `6` | Limitado ao intervalo 1–20. |
| `maxNodes` | integer | `300` | Limitado ao intervalo 1–5000. |

**Resultado.** `projectId`, `roots[]`, `issues[]`, `totalSections`, `returnedNodes`, `truncated` e a `note` <span class="ci-msg">Documentation
hierarchy derived from heading numbering and document structure. It is not a code dependency graph.</span> Cada nó: `sectionId`,
`documentId`, `path`, `numbering`, `title`, `level`, `startLine`, `endLine`, `parentResolution` (`structural` = mesmo documento,
`same-directory`, `source` = mesma pasta de origem, `none` = raiz ou elemento ascendente em falta), `issues` e `children[]`. Cada problema: `type` (por
exemplo, `missing-parent`), `sectionId`, `path`, `numbering`, `message` (<span class="ci-msg">No section numbered 1 exists for
1.1.</span>, <span class="ci-msg">Parent 1.2 of 1.2.3 is ambiguous (2 candidates).</span>), `candidates`.

## get_table_details {#get_table_details}

> Detalhes consolidados de uma tabela/vista de base de dados: colunas, chaves primárias/estrangeiras, índices, triggers, código e SQL que a leem ou nela escrevem, e
> documentação — cada um com proveniência da origem (scope, branch, commit, uncommitted) e certeza.

| Argumento | Tipo | Predefinição | Regras |
|---|---|---|---|
| `table` | string | **obrigatório** | Nome ou chave: `Orders`, `dbo.Orders`, `table:dbo.orders`. |
| `projectIds` | string[] | todos com permissão de leitura | |
| `includeInferred` | boolean | `false` | Incluir utilizações potenciais, como menções no texto. |
| `minimumCertainty` | string | – | Consulte [Certeza](#certainty). |
| `branch`, `approvedOnly`, `committedOnly` | | | Consulte [Filtros de evidências](#common-filters). |

**Resultado.** `table` (resumo da entidade), `definitions[]`, `columns[]` (`name`, `dataType`, `nullable`, `primaryKey`, `foreignKey`,
`references` – a chave da coluna referenciada, `description`, `sources` como `database/schema.sql:10 (verified, uncommitted)`),
`foreignKeys[]`, `referencedBy[]`, `indexes[]`, `triggers[]`, `usedBy[]` (código e SQL que leem a tabela ou nela escrevem), `documentation[]`
(todos como relações) e `notes[]` (por exemplo, a indicação de que as utilizações inferidas foram excluídas).

## find_entities {#find_entities}

> Encontre entidades técnicas (tabelas, colunas, triggers, procedimentos, classes, métodos, endpoints, funcionalidades, serviços, ...) por nome.
> As localizações incluem scope (local/approved), branch, commit e uncommitted; as entidades definidas apenas em ficheiros sem commit são assinaladas com
> uncommittedOnly.

| Argumento | Tipo | Predefinição | Regras |
|---|---|---|---|
| `name` | string | **obrigatório** | Um nome ou parte de um nome (sem distinção entre maiúsculas e minúsculas). |
| `kinds` | string[] | todos | Por exemplo, `table`, `view`, `trigger`, `procedure`, `class`, `interface`, `method`, `endpoint`, `feature`, `service`. |
| `projectIds` | string[] | todos com permissão de leitura | |
| `exact` | boolean | `false` | Correspondência exata de nome, sem distinção entre maiúsculas e minúsculas. |
| `page` | integer | `1` | |
| `pageSize` | integer | `25` | Limitado ao intervalo 1–100. |
| `branch`, `approvedOnly`, `committedOnly` | | | Consulte [Filtros de evidências](#common-filters). |

**Resultado.** `page`, `pageSize`, `hasMore` e `entities[]` (resumos das entidades). As correspondências exatas de nome surgem primeiro, seguindo-se a ordenação por tipo (aplicação,
funcionalidade, serviço, módulo, endpoint, classes … tabelas, colunas … documentos) e nome. A ausência de correspondências resulta numa lista vazia, não num erro.

## get_entity_relationships {#get_entity_relationships}

> As definições de uma entidade e as suas relações diretas de entrada/saída com grau de certeza (verified, documented, inferred, unknown) e
> localizações das evidências (âmbito, branch, commit, alterações sem commit). Apenas verificadas e documentadas, a menos que includeInferred ou
> minimumCertainty=inferred esteja definido.

| Argumento | Tipo | Predefinição | Regras |
|---|---|---|---|
| `entity` | string | **obrigatório** | Chave ou nome; consulte [Chaves de entidade](#entity-keys). |
| `projectIds` | string[] | todos os projetos com acesso de leitura | |
| `includeInferred` | booleano | `false` | Com este argumento, as referências não resolvidas também são listadas. |
| `limit` | inteiro | `50` | Relações por direção, limitado a 1–500. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Consulte acima. |

**Resultado.** `entity` (resumo), `definitions[]`, `outgoing[]`, `incoming[]` (relações), `children[]` (entidades contidas, como as
colunas de uma tabela), `truncated` (mais relações do que `limit`) e `notes[]`.

## trace_dependencies {#trace_dependencies}

> Percurso de dependências a vários níveis a partir de uma entidade: a jusante (aquilo de que depende), a montante (aquilo que depende dela) ou ambos. Limitado,
> determinístico, com deteção de ciclos e notas sobre a completude. As arestas sustentadas apenas por alterações locais sem commit são assinaladas como
> uncommittedOnly.

| Argumento | Tipo | Predefinição | Regras |
|---|---|---|---|
| `entity` | string | **obrigatório** | Chave ou nome. |
| `direction` | string | `downstream` | `downstream` (também `outgoing`), `upstream` (também `incoming`, `reverse`) ou `both`. |
| `depth` | inteiro | `3` | Limitado a 1–8. |
| `relationKinds` | string[] | todos | Por exemplo, `calls`, `reads`, `writes`, `foreign_key`, `references`, `depends_on`. |
| `includeInferred` | booleano | `false` | |
| `includeUnresolved` | booleano | `false` | Adiciona referências não resolvidas como nós. |
| `maxNodes` | inteiro | `100` | Limitado a 1–1000. |
| `projectIds`, `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Consulte acima. |

**Resultado.** `root` (nó), `direction`, `depth` (conforme aplicada), `nodes[]`, `edges[]`, `cycles[]` (listas de chaves), `unresolvedEdges[]`
(no máximo 100), `completeness` e `includedCertainty`. `trace_dependencies` em `module:<name>` segue `depends_on` entre subprojetos.

## analyze_impact {#analyze_impact}

> Que aplicações, serviços, classes, endpoints, tabelas, triggers, procedimentos, funcionalidades e documentos podem ser afetados pela alteração de uma
> entidade. Agrupados por tipo, com caminhos de dependência, o grau de certeza da ligação mais fraca, evidências e uma avaliação explícita da completude. Relações
> inferidas apenas a pedido; os elementos alcançados apenas através de alterações locais sem commit são assinalados como pathUncommitted.

| Argumento | Tipo | Predefinição | Regras |
|---|---|---|---|
| `entity` | string | **obrigatório** | Chave ou nome, por exemplo `table:dbo.orders` ou `Orders`. |
| `projectIds` | string[] | todos os projetos com acesso de leitura | |
| `depth` | inteiro | `3` | Limitado a 1–8. |
| `includeInferred` | booleano | `false` | |
| `maxNodes` | inteiro | `100` | Entidades afetadas, limitado a 1–1000. |
| `includeDiagram` | booleano | `false` | Devolve também um diagrama Mermaid em `mermaid`. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Consulte acima. |

Uma alteração a uma entidade também altera as suas partes: a análise começa pela entidade **e** pelas partes que contém (as colunas de uma tabela, os
membros de uma classe), listadas em `includedParts`.

**Resultado.** `target` (nó), `includedParts[]`, `affectedProjects[]`, `groups[]` (`kind`, `count`, `items[]`), `unresolvedEdges[]`,
`cycles[]`, `completeness`, `includedCertainty`, `mermaid` (a pedido) e o `disclaimer` <span class="ci-msg">Derived from indexed,
source-backed evidence only. Absence of a result does not prove absence of a dependency.</span> Cada elemento: `entity` (nó), `distance`,
`pathCertainty` (o grau de certeza mais fraco ao longo do caminho), `pathUncommitted`, `explanation` (a cadeia de dependências por palavras) e `path[]`
(arestas).

## get_impact_diagram {#get_impact_diagram}

> Fluxograma Mermaid do grafo de relações de uma entidade (linha contínua = verificada/documentada, linha pontilhada = inferida/não resolvida).

| Argumento | Tipo | Predefinição | Regras |
|---|---|---|---|
| `entity` | string | **obrigatório** | Chave ou nome. |
| `direction` | string | `upstream` | `upstream`, `downstream` ou `both` (tenha em atenção a predefinição diferente). |
| `depth` | inteiro | `3` | Limitado a 1–8. |
| `includeInferred` | booleano | `false` | |
| `projectIds`, `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Consulte acima. |

**Resultado.** Texto-fonte Mermaid (não JSON), por exemplo:

```text
flowchart LR
    n0[("table: Orders")]
    n1(["feature: Order Management"])
    n4[["procedure: usp_CloseOrder"]]
    n1 -->|"reads"| n0
    n4 -->|"writes"| n0
    classDef root fill:#1f6feb,color:#fff,stroke:#0b3d91;
```

## get_project_structure {#get_project_structure}

> A estrutura de um projeto: os seus subprojetos (os projetos de uma solução .NET, pacotes de áreas de trabalho npm/pnpm/yarn, pacotes
> Dart/Flutter, módulos Go, crates Cargo, módulos Maven/Gradle, pacotes Python) com tipo (web, worker, consola, ambiente de trabalho, aplicação, biblioteca,
> teste), framework de destino, caminho e contagens de ficheiros; dependências entre projetos (dependsOn/usedBy); pontos de entrada; projetos de teste;
> soluções e áreas de trabalho com os seus membros e pastas de solução; uma árvore de pastas compacta com ficheiros indexados por tipo; e as pastas de
> origem configuradas no ContextIndex. […] Os factos provêm dos manifestos de compilação indexados (.sln/.slnx, .csproj, package.json,
> pubspec.yaml, go.mod/go.work, Cargo.toml, pom.xml, settings.gradle, pyproject.toml) e são verificados. Limitado e eficiente no uso de tokens;
> adicione includePackages para obter os pacotes externos com as respetivas versões.

| Argumento | Tipo | Predefinição | Regras |
|---|---|---|---|
| `projectId` | string | todos os projetos com acesso de leitura (no máximo 10) | ID ou nome. |
| `depth` | inteiro | `2` | Profundidade da árvore de pastas, 0–4; `0` omite-a. |
| `includePackages` | booleano | `false` | Lista os pacotes externos de cada subprojeto com as respetivas versões (caso contrário, apenas as contagens). |
| `maxNodes` | inteiro | `200` | Subprojetos e nós de pastas por projeto, 1–1000. |

**Resultado.** `projects[]` e `notes[]` (por exemplo <span class="ci-msg">Only the first 10 of 12 readable projects are described; pass
projectId for another one.</span>). Por projeto: `projectId`, `projectName`, `subProjectCount`, `solutions[]` (`key`, `name`, `kind`:
`solution` ou `workspace`, `ecosystem`, `manifest`, `members` – membros da solução como `folder/name`), `subProjects[]`, `dependencies[]`
(`from`, `to`, `external`), `entryPoints[]` (`name`, `type`, `certainty`: verificado a partir do manifesto ou inferido a partir de uma função `main` ou
classe `Program`, `location`), `testProjects[]`, `folderTree[]` (`path`, `depth`, `files`, `kinds`, `subProject`), `sourceFolders[]`
(`name`, `kind`, `enabled`, `gitMode`, `gitRef`, `path` – apenas gestores, `lastIndexedAt`), `indexedFiles`, `truncated`, `notes[]`.

Cada subprojeto: `key`, `name`, `ecosystem`, `type` (`web`, `worker`, `console`, `desktop`, `app`, `apphost`, `library`, `test`),
`frameworks`, `sdk`, `outputType`, `assemblyName`, `language`, `version`, `description`, `path`, `manifest`, `manifestLine`,
`certainty`, `files`, `filesByKind`, `dependsOn[]`, `usedBy[]`, `packageCount` e, com `includePackages`, `packages[]` (`name`,
`version`, `scope`).

:::tip[Perguntas sobre a estrutura]

«X tem subprojetos?», «que projetos fazem parte da solução?», «quais são os módulos?», «o que depende de Y?» e «como está X
organizado?» são perguntas a que `get_project_structure` responde. `get_project_information` lista as **pastas de origem configuradas no
ContextIndex**, que não são os subprojetos do projeto. `get_architecture_map` mostra os mesmos subprojetos como nós `module` num
grafo, juntamente com serviços, controladores e acesso a dados.

:::

## get_project_information {#get_project_information}

> Sem projectId: lista os projetos acessíveis com estatísticas. Com projectId: pastas de origem, branch/commit Git, ligações a outros
> projetos, estatísticas de documentos/entidades/relações, modelo de embedding e um breve resumo subProjects (nomes e tipos dos
> subprojetos encontrados nos manifestos de compilação). As pastas de origem configuradas não são os subprojetos do projeto: para obter subprojetos,
> soluções, módulos, dependências entre eles e a estrutura de pastas, chame get_project_structure.

| Argumento | Tipo | Predefinição | Regras |
|---|---|---|---|
| `projectId` | string | – | Sem este argumento: uma lista de todos os projetos com acesso de leitura. |

**Resultado.** Uma lista de projetos, ou um projeto, com: `id`, `name`, `enabled`, `indexingMode`, `folders[]` (`id`, `name`, `kind`,
`enabled`, `path` – apenas gestores, `gitMode`, `gitRef`, `scope`, `lastIndexedAt`, `lastIndexedBranch`, `lastIndexedCommit`),
`linkedProjects[]`, `documents`, `chunks`, `entities`, `relations`, `unresolvedRelations`, `embeddedChunks`, `documentsByKind`,
`entitiesByKind`, `relationsByCertainty`, `lastIndexedAt`, `lastRunStatus` e `storage`. Com `projectId`, também `embeddingModel` e
`subProjects` (`count`, `items[]` com `name`, `type`, `ecosystem` e uma `hint` para chamar `get_project_structure`).

## get_indexing_status {#get_indexing_status}

> Estado da indexação: tarefas em execução com progresso, últimas execuções (bem-sucedidas), embeddings pendentes, relações não resolvidas e problemas recentes.

| Argumento | Tipo | Predefinição | Regras |
|---|---|---|---|
| `projectId` | string | todos os projetos com acesso de leitura | |

**Resultado.** `projects[]` com `projectId`, `running`, `lastRun`, `lastSuccessfulRun`, `queuedRuns`, `documents`, `chunks`,
`embeddedChunks`, `unresolvedRelations` e `recentProblems[]` (`id`, `runId`, `stage`, `component`, `severity`, `message`, `attempts`,
`createdAt`), e `recentRuns[]` (as últimas 10). Uma execução: `id`, `projectId`, `status`, `trigger`, `fullRebuild`, `queuedAt`, `startedAt`,
`finishedAt`, `durationSeconds`, `filesDiscovered`, `filesAdded`, `filesChanged`, `filesUnchanged`, `filesDeleted`, `filesRenamed`,
`filesFailed`, `filesSkipped`, `chunksEmbedded`, `embeddingsPending`, `entitiesExtracted`, `relationsExtracted`, `summary`, `requestedBy`
e `timings` (durações das etapas em milissegundos, bytes lidos, tempo e percentagem de CPU, pico do conjunto de trabalho, ficheiros e embeddings por segundo).

## get_architecture_map {#get_architecture_map}

> Mapa da arquitetura de um ou mais projetos sob a forma de grafo: aplicações, módulos (pastas de nível superior e os subprojetos dos manifestos de
> compilação), serviços, workers, controladores de API com os respetivos endpoints, pontos de entrada, acesso a dados, objetos de base de dados e funcionalidades, com
> a comunicação entre eles (relações agregadas com contagens e evidências). As funções são assinaladas como verified (tipo base da framework
> resolvido), documented ou inferred (convenção de nomes); crossBoundary assinala a comunicação entre módulos ou projetos. Limitado; os módulos
> grandes são recolhidos (passe os respetivos IDs em expand). Para obter uma lista compacta de subprojetos, das suas dependências, pontos de entrada e testes, utilize
> get_project_structure.

| Argumento | Tipo | Predefinição | Regras |
|---|---|---|---|
| `projectIds` | string[] | todos os projetos com acesso de leitura | |
| `expand` | string[] | – | IDs dos nós de módulos ou grupos a abrir, provenientes de um resultado anterior (por exemplo `m:shop/backend`). |
| `maxNodes` | inteiro | `150` | Limitado a 1–1000. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Consulte acima. |

**Resultado.** Um [grafo do explorador](#shared-objects) com `view: "architecture"`. Os nós dos módulos incluem `role`, `roleCertainty`
(`verified`, `documented` ou `inferred`) e `properties.boundary` (`folder` para pastas de nível superior).

## get_file_dependencies {#get_file_dependencies}

> Dependências de um ficheiro ao nível dos ficheiros: os ficheiros de que depende (importações, referências, chamadas, herança, mapeamentos, ligações de documentação),
> os objetos de base de dados que lê ou nos quais escreve, e os ficheiros e projetos ligados que dependem dele. Cada aresta agrega relações entre entidades
> com uma contagem e a sua evidência mais forte (caminho, linhas, grau de certeza).

| Argumento | Tipo | Predefinição | Regras |
|---|---|---|---|
| `projectId` | string | **obrigatório** | |
| `path` | string | **obrigatório** | `source/path`, um caminho ou uma chave de documento. |
| `direction` | string | `both` | `both`, `outgoing` (também `downstream`) ou `incoming` (também `upstream`). Caso contrário: <span class="ci-msg">direction tem de ser both, outgoing ou incoming.</span> |
| `maxNodes` | inteiro | `150` | Limitado a 1–1000. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Consulte acima. |

**Resultado.** Um [grafo do explorador](#shared-objects) com `view: "files"` e `focusId` (o nó do ficheiro, por exemplo
`f:shop/backend/Orders.cs`). As pastas de origem aparecem como nós de grupo.

## get_cross_project_map {#get_cross_project_map}

> Mapa entre projetos: os projetos com acesso de leitura (cada um na sua própria base de dados), as ligações configuradas entre os projetos e as relações que o
> componente de ligação resolveu de um projeto para outro, agregadas por par de projetos e tipo. Com focusProjectId, as relações entre projetos
> desse projeto são listadas entidade a entidade. As entidades de projetos diferentes nunca são fundidas; as resoluções apenas pelo nome e as correspondências
> de contratos de endpoints são inferidas.

| Argumento | Tipo | Predefinição | Regras |
|---|---|---|---|
| `projectIds` | string[] | todos os projetos com acesso de leitura | |
| `focusProjectId` | string | – | Lista as relações deste projeto com outros projetos, entidade a entidade. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Consulte acima. |

**Resultado.** Um [grafo do explorador](#shared-objects) com `view: "cross-project"`; os nós dos projetos incluem `storage`, `status` e `counts`
(`documents`, `entities`, `relations`). Com apenas um projeto com acesso de leitura, uma nota indica <span class="ci-msg">Only one project is readable
or selected: there are no cross-project relations to show.</span>

## Erros {#errors}

Os argumentos inválidos e o conhecimento em falta são devolvidos como **resultados de ferramentas com `isError: true`**, e não como erros de protocolo. O texto é
`An error occurred invoking '<tool>': <message>`, por exemplo
<span class="ci-msg">An error occurred invoking 'search_knowledge': Mode must be hybrid, keyword or semantic.</span>

| Mensagem | Causa |
|---|---|
| <span class="ci-msg">Nenhuma entidade indexada corresponde a '…'.</span> | Nenhuma entidade com esta chave ou nome (nos projetos com acesso de leitura, após a aplicação dos filtros). |
| <span class="ci-msg">'…' matches N entities. Use one of the keys. Candidates: …</span> | Nome ambíguo; consulte [Chaves de entidade](#entity-keys). |
| <span class="ci-msg">An entity key or name of 1-512 characters is required.</span> | `entity` vazio ou demasiado longo. |
| <span class="ci-msg">Project '…' was not found or you do not have access to it.</span> | Projeto desconhecido, desativado ou sem acesso de leitura. |
| <span class="ci-msg">The query must contain 1-1000 characters.</span> | `query` vazio ou demasiado longo. |
| <span class="ci-msg">Mode must be hybrid, keyword or semantic.</span> | `mode` inválido. |
| <span class="ci-msg">Pagination is limited to the first 1000 results; refine the query.</span> | `page` demasiado avançado. |
| <span class="ci-msg">direction must be downstream, upstream or both.</span> | `direction` inválido (`trace_dependencies`, `get_impact_diagram`). |
| <span class="ci-msg">direction tem de ser both, outgoing ou incoming.</span> | `direction` inválido (`get_file_dependencies`). |
| <span class="ci-msg">minimumCertainty tem de ser verified, documented ou inferred.</span> | `minimumCertainty` inválido. |
| <span class="ci-msg">Specify a documentId, or a projectId together with a path (source/relative/path.md).</span> | `get_document` sem um documento. |
| <span class="ci-msg">O documento não foi encontrado ou não tem acesso ao mesmo.</span> | Documento desconhecido ou sem acesso de leitura. |
| <span class="ci-msg">Authentication is required.</span> | A conta de quem efetuou a chamada tornou-se inutilizável (por exemplo, bloqueada) enquanto a credencial continuava a ser aceite. |
| <span class="ci-msg">The request could not be completed. The error has been logged.</span> | Um erro inesperado do servidor; os detalhes constam apenas do registo do servidor. |

**Como os erros são registados e contabilizados.** Estes erros são causados pelo pedido (um projeto, documento ou entidade desconhecidos, falta de acesso,
argumentos inválidos ou em falta). O servidor regista-os numa única linha de **Informação** sem rastreio da pilha, pelo que um cliente que pede um
documento que não existe não enche a página [Registos](../administration/logs), a exportação de registos, os alertas ou os contadores de erros com
erros. A [Análise de MCP](../user-guide/mcp-analytics) contabiliza-os como chamadas falhadas com o estado que a HTTP API utiliza para o mesmo erro
(400, 401, 403, 404 ou 409). Apenas os erros inesperados do servidor são registados ao nível **Erro** com o rastreio da pilha; são contabilizados com o estado 500, e o
cliente recebe a mensagem genérica <span class="ci-msg">The request could not be completed. The error has been logged.</span>

Uma chamada cancelada (o cliente envia `notifications/cancelled` ou fecha a ligação) interrompe o trabalho no servidor e é registada como
cancelada na análise.

## Alterações face ao protótipo {#changes-from-the-prototype}

Os agentes ou prompts escritos para o servidor stdio do protótipo, escrito manualmente (antes da versão 1), utilizam outros nomes:

| Protótipo | Atual |
|---|---|
| `trace_relations` (`entityId`; relações candidatas diretas e documentadas) | `get_entity_relationships` (relações diretas com grau de certeza e evidências) ou `trace_dependencies` (a vários níveis) |
| `get_index_statistics` | `get_project_information` (estatísticas) e `get_indexing_status` (execuções, embeddings pendentes, problemas) |
| `allProjects=true` em `search_knowledge` | Omita `projectIds`: a pesquisa abrange todos os projetos com acesso de leitura |
| `projectId` em `search_knowledge` / `find_entities`, projetos relacionados adicionados automaticamente | `projectIds` (array); projetos ligados apenas com `includeLinkedProjects=true` |
| `includeCandidates` em `analyze_impact` / `get_impact_diagram` | `includeInferred` |
| `entityId` (`<project>:table:<name>`) | `entity`: uma chave (`table:sales.orders`) ou um nome; restrinja os projetos com `projectIds` |
| `limit` | `pageSize` + `page` (pesquisa, `find_entities`), `maxNodes` (ferramentas de grafo), `limit` (`get_entity_relationships`) |
| `get_document` com `id` / `full` | `documentId` ou `projectId` + `path`, com `startLine` / `endLine` / `maxLines` |
| Erros como `{ "error": … }` com `isError: false` | Erros como resultados de ferramentas com `isError: true` |

## Páginas relacionadas {#related-pages}

- [MCP](./index.md) e [Ligar um agente de programação](./connect-a-client.md).
- [MCP remoto através de HTTP](./remote-mcp.md): autenticação, limites e erros HTTP.
- [Conceitos](../getting-started/concepts.md): projetos, origens, entidades e relações.
- [HTTP API](../http-api/index.md): o mesmo conhecimento através de REST.

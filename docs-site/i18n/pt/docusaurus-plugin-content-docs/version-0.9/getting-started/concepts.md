---
title: "Conceitos e glossário"
description: "Projetos, pastas de origem, execuções de indexação, fragmentos, embeddings, entidades, relações e a sua certeza, bases de dados de gestão e de conhecimento, modos Local e Central, MCP: o significado de cada termo no ContextIndex."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Esta página explica os termos usados em todo o ContextIndex e nesta documentação. Leia a primeira secção uma vez; use o
[glossário](#glossary) para consultar um termo mais tarde.

## Visão de conjunto {#the-big-picture}

```text
Project "orders"
├── Source folder "api"     (code, Git working tree)     ─┐
├── Source folder "docs"    (documentation)               ├─ indexing run ─► knowledge database of "orders"
└── Source folder "db"      (code: SQL)                  ─┘                  ├── documents and chunks
                                                                            ├── embeddings (vectors)
Project link: "orders" depends on "billing"                                 └── entities and relationships

Management database: users, roles, permissions, projects, folders, settings, indexing runs, audit
```

1. Um **projeto** agrupa as origens que pertencem ao mesmo conjunto, por exemplo, uma aplicação com o seu código, os seus scripts de base de dados e a sua
   documentação.
2. Cada projeto tem uma ou mais **pastas de origem**: pastas no servidor ou repositórios Git. São acedidas apenas para leitura.
3. Uma **execução de indexação** lê as pastas, divide cada ficheiro em **fragmentos**, calcula um **embedding** para cada fragmento e extrai
   **entidades** (classes, tabelas, endpoints, …) e as **relações** entre elas.
4. Tudo isto é armazenado na **base de dados de conhecimento** do próprio projeto. Os utilizadores, as definições e a lista de projetos ficam na
   **base de dados de gestão**.
5. A **pesquisa**, o **grafo de conhecimento**, a **análise de impacto**, o **Chat de IA** e as **ferramentas MCP** leem as bases de dados de conhecimento dos
   projetos que tem permissão para ler.

## Projetos e origens {#projects-and-sources}

**Projeto.** A unidade de indexação, permissões e pesquisa. Tem um identificador (letras minúsculas, algarismos, `-` e `_`; não pode ser alterado
posteriormente), um nome, uma descrição, um agendamento de indexação, um perfil de embedding e uma base de dados de conhecimento. O acesso dos utilizadores é concedido por
projeto.

**Pasta de origem.** Uma pasta que pertence a um projeto, introduzida como um **caminho absoluto tal como é visto pelo servidor** (num servidor de equipa, um
caminho no servidor, não no seu computador). Cada pasta tem um **nome de pasta** (um identificador curto usado nos caminhos, por exemplo, `docs`), um
**tipo** e as suas próprias regras para ficheiros:

| Tipo | O que é indexado por predefinição |
|---|---|
| <span class="ci-ui" data-key="Documentation">Documentação</span> | Ficheiros Markdown, de texto, HTML, Mermaid e SVG, e scripts SQL |
| <span class="ci-ui" data-key="Code">Código</span> | Código-fonte e ficheiros de configuração das linguagens suportadas, bem como ficheiros Markdown e de texto, e nomes de ficheiro conhecidos, como `Dockerfile` ou `Makefile` |
| <span class="ci-ui" data-key="KindMixed">Misto</span> | Ambos |

Os tipos de ficheiro podem ser alterados por pasta (<span class="ci-ui" data-key="IncludeExtensions">Incluir extensões</span>, <span class="ci-ui" data-key="ExcludePatterns">Padrões de exclusão</span>,
<span class="ci-ui" data-key="MaxFileSizeKb">Tamanho máximo do ficheiro (KB)</span>, <span class="ci-ui" data-key="RespectGitIgnore">Respeitar .gitignore</span>) e globalmente em
Administração → Definições. Os ficheiros com segredos (`.env`, chaves, certificados, ficheiros de credenciais) nunca são indexados. Por predefinição, são indexados
ficheiros até 256 MB (os projetos e as pastas podem aumentar o limite até 4 GB); os ficheiros acima de 16 MB são lidos como fluxo, consulte [Ficheiros grandes](../user-guide/large-files.md).

**Modo Git.** A forma como é lida uma pasta que é um repositório Git:

| Modo | Significado |
|---|---|
| <span class="ci-ui" data-key="GitModeAuto">Automático</span> | Árvore de trabalho através do Git quando a pasta é um repositório. |
| <span class="ci-ui" data-key="GitModeWorkingTree">Árvore de trabalho</span> | Inclui alterações locais sem commit (assinaladas como tal). |
| <span class="ci-ui" data-key="GitModeRef">Branch / tag / commit</span> | Conteúdo com commit de uma referência; a árvore de trabalho nunca é alterada. |
| <span class="ci-ui" data-key="GitModeRemoteMirror">Espelho remoto</span> | Espelho privado sem árvore de trabalho de um repositório remoto no diretório de dados. |
| <span class="ci-ui" data-key="GitModeNone">Apenas sistema de ficheiros</span> | Enumeração simples de ficheiros, mesmo dentro de um repositório. |

**Âmbito** (<span class="ci-ui" data-key="ScopeLocal">local</span> ou <span class="ci-ui" data-key="ScopeApproved">aprovado</span>): o conteúdo aprovado é o conhecimento central e revisto,
por exemplo, a branch principal de um repositório. As pesquisas e as ferramentas MCP podem ser limitadas ao conteúdo aprovado.

**Ligação entre projetos.** Uma dependência documentada entre dois projetos (<span class="ci-ui" data-key="LinkDependsOn">Depende de</span>, <span class="ci-ui" data-key="LinkRelated">Relacionado</span>,
<span class="ci-ui" data-key="LinkSharesDatabase">Partilha a base de dados</span>). As ligações permitem pesquisar entre projetos e resolver referências entre aplicações, por
exemplo, um cliente que chama um backend.

**Subprojeto.** Um projeto encontrado num manifesto de compilação dentro de uma pasta de origem: um projeto .NET de uma solução, um pacote de um workspace npm, um
módulo Go, um módulo Maven, entre outros. Os subprojetos são reconhecidos pela indexação; não são configurados. Uma pasta de origem não é um
subprojeto.

## Indexação {#indexing}

**Execução de indexação.** Uma passagem pelas pastas de um projeto. Encontra ficheiros novos, alterados, com nome alterado e eliminados, lê e analisa os
alterados, estabelece as relações e calcula os embeddings em falta. O seu estado é <span class="ci-ui" data-key="JobQueued">Em fila</span>,
<span class="ci-ui" data-key="DeletionRunning">Em curso</span>, <span class="ci-ui" data-key="RunStatus_Succeeded">Concluída com êxito</span>, <span class="ci-ui" data-key="RunStatus_CompletedWithErrors">Concluída com erros</span> (o conteúdo pode ser pesquisado,
mas houve falhas em alguns ficheiros ou pastas), <span class="ci-ui" data-key="AccelerationState_failed">Falhou</span>, <span class="ci-ui" data-key="CloudDownloadStatus_cancelled">Cancelada</span> ou
<span class="ci-ui" data-key="ChatStatusInterrupted">Interrompida</span> (a aplicação parou durante a execução).

**Indexação incremental.** Apenas os ficheiros cujo conteúdo foi alterado são lidos e analisados novamente (hashes do conteúdo, identificadores de blobs Git, deteção de alterações de
nome). A <span class="ci-ui" data-key="FullRebuild">Reconstrução completa</span> volta a ler e a analisar cada ficheiro e a calcular os seus embeddings.

**Modo de indexação** (agendamento):

| Modo | Quando começa uma execução |
|---|---|
| <span class="ci-ui" data-key="IndexingModeManual">Manual</span> | Apenas quando iniciada por um utilizador ou pela API. |
| <span class="ci-ui" data-key="IndexingModeInterval">Intervalo</span> | Indexa novamente os ficheiros alterados de forma periódica (por predefinição, de 30 em 30 minutos). |
| <span class="ci-ui" data-key="IndexingModeWatch">Monitorizar</span> | Monitoriza as pastas e indexa novamente pouco depois de ocorrerem alterações. |
| <span class="ci-ui" data-key="EmbeddingChoiceDefaultProfile">Predefinição do sistema</span> | Usa a predefinição das definições de administração. |

As execuções também começam quando a aplicação arranca (<span class="ci-ui" data-key="IndexOnStartup">Indexar no arranque</span>), quando a configuração de um projeto é guardada
e após a transferência de um modelo de embedding.

**Diagnóstico.** Uma mensagem de uma execução de indexação sobre um ficheiro, uma pasta ou uma fase, com um nível de gravidade (informação, aviso, erro). Apresentada em
Monitorização → Tarefas de indexação.

**Analisador.** A parte que compreende um tipo de ficheiro: Roslyn para C#, um analisador sintático de T-SQL e DDL para SQL, um analisador sintático de Dart, analisadores sintáticos de Markdown,
Mermaid e diagramas HTML/SVG, um analisador estrutural para mais de 25 outras linguagens e um analisador que reconhece caminhos de chaves para ficheiros de
configuração. Os plugins podem adicionar analisadores.

## Documentos, fragmentos e embeddings {#documents-chunks-and-embeddings}

**Documento.** Um ficheiro indexado numa pasta (e, no caso de referências Git, numa branch).

**Fragmento.** Uma secção de um documento que é pesquisada e citada individualmente: uma secção Markdown, uma declaração de classe ou método, um
caminho de chave de um ficheiro de configuração. Cada fragmento mantém os seus números de linha, pelo que cada resultado pode ser citado como `file:line`.

**Embedding.** Um vetor de números (por exemplo, 384) que descreve o significado de um fragmento. Dois textos com significado semelhante têm
vetores semelhantes, que são a base da pesquisa semântica. Os embeddings são calculados localmente por um **modelo de embedding**.

**Modelo de embedding.** Uma pequena rede neuronal que transforma texto em vetores. A predefinição é **multilingual-e5-small** (cerca de 135 MB,
rápido na CPU); os modelos maiores do catálogo oferecem melhor qualidade. Os modelos são transferidos em IA → Modelos e embeddings.

**Perfil de embedding.** O modelo (ou servidor local de embeddings) que um projeto usa. Os vetores de modelos diferentes nunca são misturados:
ao alterar o modelo de um projeto, os embeddings do projeto são recalculados na execução de indexação seguinte. Nunca se calcula duas vezes o embedding de um texto que não tenha sido alterado.

**Embeddings pendentes.** Fragmentos que estão indexados mas ainda não têm vetor (o modelo está em falta ou o cálculo dos embeddings ainda está em curso). A pesquisa por
palavras-chave encontra-os; a pesquisa semântica não os encontra enquanto os seus embeddings não forem calculados.

**Modos de pesquisa.**

| Modo | Como encontra resultados |
|---|---|
| Palavras-chave | Palavras e identificadores no texto (ordenação BM25). Encontra nomes exatos. |
| Semântico | Vetores próximos do vetor da sua pergunta. Encontra texto com o mesmo significado, expresso por outras palavras ou noutra língua. |
| Híbrido (predefinição) | Ambos, combinados numa única ordenação (fusão por posição recíproca). |

## Entidades, relações e evidências {#entities-relationships-and-evidence}

**Entidade.** Algo que os analisadores reconheceram: uma aplicação, um serviço, uma funcionalidade, uma classe, um método, um endpoint, uma tabela, uma
coluna, uma chave, um índice, um trigger, um procedimento, um ficheiro. As entidades têm uma chave, como `table:sales.orders`.

**Relação.** Uma ligação dirigida entre duas entidades: uma chamada, uma herança, uma importação, uma referência, uma chave estrangeira, um
trigger numa tabela, uma ligação na documentação. Cada relação contém as suas **evidências** (o ficheiro e as linhas em que foi encontrada) e uma
**certeza**:

| Certeza | Significado | Apresentada por predefinição |
|---|---|---|
| **verificada** | Comprovada por um analisador sintático ou compilador a partir de um artefacto de origem (uma restrição DDL, um símbolo C# resolvido). | sim |
| **documentada** | Declarada explicitamente na documentação (tabelas estruturadas, diagramas, metadados iniciais, ligações). | sim |
| **inferida** | Deduzida por heurísticas (correspondências de nomes, menções no texto): apenas uma relação *possível*. | não, apenas quando solicitada |
| **desconhecida** | Não foi possível determinar o destino ou a natureza (referência não resolvida ou ambígua). | como referências não resolvidas |

**Grafo de conhecimento.** Todas as entidades e relações dos projetos que tem permissão para ler, abrangendo vários projetos através das ligações entre projetos.

**Análise de impacto.** Segue as relações a partir de uma entidade, a jusante ou a montante, para mostrar o que pode ser afetado pela sua alteração,
agrupado por tipo, com os caminhos, os ciclos e uma nota sobre a completude.

## Bases de dados e armazenamento {#databases-and-storage}

**Base de dados de gestão.** Uma por instalação. Contém utilizadores, funções, permissões, chaves de API, clientes OAuth, definições, os projetos e
as suas pastas, execuções de indexação, notificações, monitorização e o registo de auditoria. SQLite (`contextindex.db` no diretório de dados) ou uma
base de dados PostgreSQL. É escolhida na [configuração inicial](./first-run-setup).

**Base de dados de conhecimento** (base de dados do projeto). Uma por projeto. Contém os documentos, fragmentos, vetores, entidades e
relações do projeto. Ficheiros SQLite no diretório de dados (`projects/<project-id>-<hash>.db`) ou bases de dados PostgreSQL no servidor configurado
(`ci_<project-id>_<hash>`). Cada projeto pode usar um fornecedor diferente; a pesquisa funciona entre todos.

**Base de dados partilhada.** Um modo de compatibilidade: o conhecimento do projeto fica em tabelas partilhadas da base de dados de gestão em vez de numa
base de dados própria. Os projetos criados antes de existirem bases de dados por projeto usam este modo.

**Ligação de base de dados.** O único servidor PostgreSQL guardado (Administração → Ligações de base de dados) que cria e abre as
bases de dados PostgreSQL dos projetos. Tem um **utilizador de aprovisionamento** (precisa de `CREATEDB`; é proprietário das bases de dados dos projetos e do respetivo esquema) e um
**utilizador de execução** opcional (sem `CREATEDB`; lê e escreve).

**pgvector.** A extensão do PostgreSQL que armazena vetores e os pesquisa com um índice HNSW. Obrigatória no PostgreSQL.

**Diretório de dados.** A pasta com tudo o que o ContextIndex armazena localmente: as bases de dados SQLite, `database.json` (que base de dados de gestão
é usada), o **conjunto de chaves** (`keys/`, as chaves que encriptam palavras-passe, cookies e chaves OAuth), modelos, espelhos Git, plugins e
cópias de segurança. Consulte [O diretório de dados](../administration/data-directory).

## Implementação {#deployment}

**Modo Local** (a predefinição). Uma instalação pessoal: o anfitrião web escuta apenas em `127.0.0.1:5184`, aceita apenas os nomes de anfitrião
`localhost`, `127.0.0.1` e `[::1]`, e qualquer pasta local pode ser indexada.

**Modo Central.** Um servidor de equipa: HTTPS por trás de um proxy inverso (cookies seguros, HSTS, cabeçalhos reencaminhados de proxies de confiança); apenas
as pastas sob as raízes de origem configuradas (`ContextIndex:AllowedSourceRoots`) podem ser indexadas. Consulte [Modos de implementação](../administration/deployment-modes).

**Token de configuração.** Um código de utilização única apresentado na consola e no registo do servidor enquanto não existir nenhum utilizador, válido durante 30 minutos. Todas as
configurações iniciais precisam dele, mesmo na própria máquina, para que apenas alguém com acesso ao servidor possa criar o primeiro administrador.

**Anfitrião web e CLI.** O anfitrião web (`ContextIndex.Web`) executa a interface, a API, o endpoint MCP remoto e a indexação em
segundo plano. A CLI (`contextindex`) executa as mesmas funções num terminal e o servidor MCP local. Ambos usam o mesmo diretório de dados; um
ficheiro de bloqueio por projeto garante que apenas um deles indexa um projeto de cada vez.

## Utilizadores e acesso {#users-and-access}

**Funções.**

| Função | Significado |
|---|---|
| <span class="ci-ui" data-key="RoleAdministrator">Administrador</span> | Acesso completo, incluindo utilizadores, definições e todos os projetos. |
| <span class="ci-ui" data-key="RoleMaintainer">Responsável de manutenção</span> | Gere projetos com uma concessão de permissão para Gerir; lê os projetos aos quais lhe foi concedido acesso. |
| <span class="ci-ui" data-key="RoleReader">Leitor</span> | Lê os projetos aos quais lhe foi concedido acesso e nunca gere nenhum: a função limita todas as concessões, incluindo as concessões de permissão para Gerir aos seus grupos do fornecedor de identidade. |

**Permissão de projeto** (concessão). Acesso de leitura ou de gestão a um projeto (ou `*` para todos os projetos) para um utilizador, uma função ou um grupo do
fornecedor de identidade.

**Chave de API.** Uma chave (`cix_…`) para a HTTP API e o MCP remoto, pertencente a um utilizador e limitada aos projetos desse utilizador. Só de leitura, salvo se tiver sido escolhido acesso de escrita ou de administração para a HTTP API. Revogável.

**Início de sessão único (OIDC).** Início de sessão com o fornecedor de identidade da empresa através de OpenID Connect, a par das contas locais.

## IA {#ai}

**MCP (Model Context Protocol).** A interface normalizada que os agentes de programação usam para chamar ferramentas. O ContextIndex oferece ferramentas integradas apenas de leitura (consulte a [referência das ferramentas](../mcp/tools.md)),
localmente através de **stdio** (`contextindex mcp`, iniciado pelo agente) e remotamente através de **Streamable HTTP** em `/mcp` (chave de API ou OAuth).

**Chat de IA.** Opcional, ativado por predefinição; precisa de um modelo transferido. Um modelo de linguagem local responde a perguntas sobre os seus projetos a partir das evidências que a
pesquisa encontra, com citações validadas.

**Modelo de chat.** Um ficheiro de modelo de linguagem no formato GGUF, transferido do catálogo com curadoria (Qwen3, Gemma 3, Phi-4-mini, IBM
Granite) e executado pelo **llama.cpp** dentro do ContextIndex, na CPU ou numa GPU através de **Vulkan**.

**Fixação.** Atribuição de um modelo de chat a um dispositivo (uma GPU ou apenas a CPU) em vez da colocação automática.

## Glossário {#glossary}

| Termo | Definição breve | Secção |
|---|---|---|
| Analisador | Compreende um tipo de ficheiro e extrai fragmentos e entidades | [Indexação](#indexing) |
| Chave de API | Chave `cix_…` para a API e o MCP remoto, só de leitura por predefinição | [Utilizadores e acesso](#users-and-access) |
| Aprovado (âmbito) | Conteúdo revisto e central de uma pasta | [Projetos e origens](#projects-and-sources) |
| Modo Central | Modo de servidor de equipa por trás de HTTPS | [Implementação](#deployment) |
| Certeza | verificada, documentada, inferida, desconhecida | [Entidades, relações e evidências](#entities-relationships-and-evidence) |
| Fragmento | Secção de um documento que pode ser pesquisada e citada | [Documentos, fragmentos e embeddings](#documents-chunks-and-embeddings) |
| Diretório de dados | Pasta local com bases de dados, chaves e modelos | [Bases de dados e armazenamento](#databases-and-storage) |
| Diagnóstico | Mensagem de uma execução de indexação | [Indexação](#indexing) |
| Documento | Um ficheiro indexado | [Documentos, fragmentos e embeddings](#documents-chunks-and-embeddings) |
| Embedding | Vetor que descreve o significado de um fragmento | [Documentos, fragmentos e embeddings](#documents-chunks-and-embeddings) |
| Perfil de embedding | O modelo de que provêm os vetores de um projeto | [Documentos, fragmentos e embeddings](#documents-chunks-and-embeddings) |
| Entidade | Elemento reconhecido: classe, tabela, endpoint, … | [Entidades, relações e evidências](#entities-relationships-and-evidence) |
| Evidências | Ficheiro e linhas em que uma relação foi encontrada | [Entidades, relações e evidências](#entities-relationships-and-evidence) |
| Modo Git | A forma como é lida uma pasta de repositório | [Projetos e origens](#projects-and-sources) |
| Pesquisa híbrida | Pesquisa por palavras-chave e pesquisa semântica combinadas | [Documentos, fragmentos e embeddings](#documents-chunks-and-embeddings) |
| Análise de impacto | O que uma alteração pode afetar | [Entidades, relações e evidências](#entities-relationships-and-evidence) |
| Execução de indexação | Uma passagem pelas pastas de um projeto | [Indexação](#indexing) |
| Conjunto de chaves | Chaves em `keys/` que encriptam segredos e cookies | [Bases de dados e armazenamento](#databases-and-storage) |
| Base de dados de conhecimento | Base de dados própria de um projeto | [Bases de dados e armazenamento](#databases-and-storage) |
| Modo Local | Modo pessoal, apenas na interface de loopback | [Implementação](#deployment) |
| Base de dados de gestão | Utilizadores, definições, projetos, execuções | [Bases de dados e armazenamento](#databases-and-storage) |
| MCP | Interface de ferramentas para agentes de programação | [IA](#ai) |
| pgvector | Extensão do PostgreSQL para vetores | [Bases de dados e armazenamento](#databases-and-storage) |
| Projeto | Unidade de indexação, permissões e pesquisa | [Projetos e origens](#projects-and-sources) |
| Ligação entre projetos | Dependência documentada entre projetos | [Projetos e origens](#projects-and-sources) |
| Utilizador de aprovisionamento | Função PostgreSQL com CREATEDB que é proprietária das bases de dados dos projetos | [Bases de dados e armazenamento](#databases-and-storage) |
| Relação | Ligação dirigida entre duas entidades | [Entidades, relações e evidências](#entities-relationships-and-evidence) |
| Utilizador de execução | Função PostgreSQL opcional sem CREATEDB para leituras e escritas | [Bases de dados e armazenamento](#databases-and-storage) |
| Token de configuração | Código de utilização única que a configuração inicial pede sempre | [Implementação](#deployment) |
| Pasta de origem | Uma pasta ou um repositório de um projeto | [Projetos e origens](#projects-and-sources) |
| Subprojeto | Um projeto encontrado num manifesto de compilação | [Projetos e origens](#projects-and-sources) |

## Páginas relacionadas {#related-pages}

- [O que é o ContextIndex?](./what-is-contextindex)
- [Como funciona a indexação](./how-indexing-works)
- [Projetos](../user-guide/projects) e [Pesquisar](../user-guide/search)
- [Modos de implementação](../administration/deployment-modes)
- [O diretório de dados](../administration/data-directory)

---
title: "SQLite (base de dados predefinida)"
description: "A base de dados integrada: onde estão os ficheiros, quanto crescem, como são feitas as cópias de segurança enquanto o ContextIndex está em execução e quando mover um projeto ou toda a instalação para PostgreSQL."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

SQLite é a base de dados predefinida do ContextIndex. Está integrada: nada para instalar, nada para configurar, sem palavra-passe. Todas as instalações
começam com SQLite, a menos que escolha PostgreSQL na [configuração inicial](../getting-started/first-run-setup).

## Os ficheiros {#the-files}

Todos os ficheiros SQLite estão no [diretório de dados](../administration/data-directory):

| Ficheiro | Conteúdo |
|---|---|
| `contextindex.db` | A **base de dados de gestão**: utilizadores, funções, permissões, chaves de API, definições, projetos e pastas, execuções de indexação, notificações, monitorização, registo de auditoria |
| `contextindex.db-wal`, `contextindex.db-shm` | O registo de escrita antecipada do SQLite e o respetivo índice. Fazem parte da base de dados: nunca os elimine enquanto o ContextIndex estiver em execução. |
| `projects/<project-id>-<hash>.db` | Uma **base de dados de conhecimento por projeto**: documentos, fragmentos, vetores, entidades e relações (cada uma com os seus próprios `-wal` e `-shm`) |
| `projects/backups/` | Uma cópia de uma base de dados de projeto antes da atualização do respetivo esquema |
| `backups/` | Cópias de segurança criadas por `contextindex backup` e antes de cada atualização da base de dados de gestão |
| `contextindex.db.schema.lock` | Existe enquanto um processo atualiza o esquema |

A pasta das bases de dados dos projetos pode ser movida com `ContextIndex:Storage:SqliteDirectory` (variável de ambiente
`ContextIndex__Storage__SqliteDirectory`), por exemplo, para uma unidade mais rápida ou de maior capacidade.

## Como é utilizado o SQLite {#how-sqlite-is-used}

| Funcionalidade | Em SQLite |
|---|---|
| Pesquisa por palavras-chave | Índice de texto integral FTS5 (BM25), com reconhecimento de identificadores |
| Pesquisa semântica | Pesquisa exata em todos os vetores do projeto, em memória, com instruções SIMD |
| Concorrência | Modo WAL: vários leitores, um escritor por ficheiro. Os diferentes projetos são indexados em paralelo porque cada um tem o seu próprio ficheiro. |
| Vetores em memória | Carregados na primeira pesquisa semântica de um projeto ou pelo pré-carregamento no arranque (`ContextIndex:Search:WarmUp`), como int8 (cerca de um quarto do seu tamanho em float: ≈ 90 MB para 117 000 vetores de 768 dimensões). Libertados após 15 minutos sem pesquisas semânticas (`ContextIndex:Storage:VectorCacheIdleMinutes`) ou após um minuto sob pressão de memória. |

A primeira pesquisa semântica após um arranque carrega o modelo de embedding e os vetores do projeto: alguns segundos para um projeto grande; a
página de pesquisa aparece de imediato e indica que a pesquisa está em curso. O anfitrião web prepara ambos em segundo plano logo após o arranque,
quando a máquina tem memória livre suficiente (`ContextIndex:Search:WarmUp`, predefinição `Auto`; `Keyword` mantém-nos fora da memória até à
primeira pesquisa semântica, `Off` desativa o pré-carregamento; consulte a [referência de configuração](../administration/configuration-reference#search)). A primeira pesquisa semântica após uma execução de indexação reconstrói uma cache de
filtros (cerca de 0,1 s num índice grande).

## Quanto cresce {#how-large-it-grows}

O tamanho depende das origens e do modelo de embedding (mais dimensões, mais bytes por fragmento). Valores medidos:

| Projeto | Documentos | Fragmentos | Vetores | Base de dados |
|---|---|---|---|---|
| dotnet/efcore | 5 530 | 72 340 | 384 dimensões (multilingual-e5-small) | 853 MB |
| Um repositório grande com conteúdo misto | 16 000 | 117 000 | 768 dimensões (EmbeddingGemma) | 1,4 GB |

Preveja espaço livre para, pelo menos, mais uma cópia das bases de dados: a atualização de uma base de dados SQLite só é executada após uma cópia de segurança verificada e
é recusada quando o disco está demasiado cheio (a mensagem indica quanto espaço é necessário).

## Quando optar por PostgreSQL {#when-to-use-postgresql-instead}

SQLite é a escolha adequada para uma máquina e para projetos pequenos e médios. O ContextIndex recomenda PostgreSQL com pgvector quando um
projeto ultrapassa **50 000 fragmentos** ou um ficheiro de base de dados de **1 GB**:

- a página do projeto apresenta <span class="ci-ui" data-key="LargeSqliteHintTitle">Projeto grande em SQLite</span>: <span class="ci-ui">Este projeto tem … fragmentos numa base de dados
  SQLite de …. Para projetos desta dimensão recomenda-se PostgreSQL com pgvector: os vetores ficam na base de dados com um índice HNSW
  em vez de serem carregados na memória para a pesquisa semântica.</span>
- os administradores recebem uma notificação, <span class="ci-ui">O projeto … é grande para SQLite</span>.

Os limites são `ContextIndex:Storage:LargeSqliteProjectChunks` (predefinição `50000`) e `LargeSqliteProjectSizeMb` (predefinição `1024`; `0`
desativa a recomendação).

Outros motivos para optar por PostgreSQL: um servidor de equipa com muitos utilizadores em simultâneo, vários anfitriões web, cópias de segurança centrais de um servidor de base de dados.
O débito em SQLite é limitado pela CPU: o cálculo exato das pontuações dos vetores percorre todos os vetores do modelo (≈ 5 ms por consulta para 72 000
vetores), e o FTS5 classifica todos os fragmentos que correspondem a um termo comum. Valores medidos no índice efcore: cerca de 446 pedidos por segundo com
20 utilizadores em simultâneo (percentil 95 de 103 ms).

### Mover um projeto {#move-one-project}

Na página do projeto, o painel <span class="ci-ui" data-key="KnowledgeDatabase">Base de dados de conhecimento</span> tem a opção <span class="ci-ui" data-key="ChangeDatabase">Mudar base de dados</span>:
<span class="ci-ui" data-key="ChangeDatabaseHint">Move o conhecimento do projeto para uma nova base de dados. A base de dados atual continua em utilização até a nova ser
validada e é mantida depois disso.</span> Dois métodos:

| Método | O que faz |
|---|---|
| <span class="ci-ui" data-key="MethodCopy">Migrar os dados existentes</span> | Copia documentos, fragmentos, factos, relações, o estado do analisador e vetores; os identificadores são mantidos na nova base de dados. |
| <span class="ci-ui" data-key="MethodReindex">Reindexar a partir das origens</span> | Reconstrói tudo a partir das pastas de origem. O conhecimento que as origens atuais não conseguem reproduzir não é transferido. |

É necessário guardar primeiro um servidor PostgreSQL em Administração → Ligações de base de dados ([PostgreSQL com pgvector](./postgresql)).

### Mover a base de dados de gestão {#move-the-management-database}

A base de dados de gestão é escolhida uma vez, na configuração inicial. Pode ser alterada mais tarde em Administração → Base de dados, mas isto
**não é uma migração**: o ContextIndex passa então a arrancar com uma base de dados de gestão **vazia** (os utilizadores, as definições e os projetos não são copiados),
e todos os projetos têm de ser adicionados e indexados novamente. Decida desde o início.

## Cópias de segurança enquanto o ContextIndex está em execução {#backups-while-contextindex-runs}

Não copie ficheiros `.db` enquanto o ContextIndex estiver em execução: sem o ficheiro WAL, a cópia pode ficar incompleta ou danificada. Utilize a funcionalidade integrada de cópia de segurança,
que cria uma cópia consistente de uma base de dados em execução (`VACUUM INTO`) e a verifica:

```bash
contextindex backup
```

Copia a base de dados de gestão, todas as bases de dados de projetos em SQLite, o conjunto de chaves e `database.json`. Consulte
[Cópia de segurança e restauro](./backup-and-restore).

## Problemas {#problems}

| Mensagem ou sintoma | Causa | Solução |
|---|---|---|
| `SQLite Error 13: 'database or disk is full'` num diagnóstico de indexação | A unidade do diretório de dados está cheia. | Liberte espaço ou mova as bases de dados dos projetos (`Storage:SqliteDirectory`). Remova cópias de segurança antigas em `backups/` e `projects/backups/` (nunca são eliminadas automaticamente). |
| `SQLite Error 5: 'database is locked'` | Outro programa mantém o ficheiro aberto, por exemplo, uma ferramenta de cópia de segurança, um antivírus ou um cliente de sincronização (OneDrive, Dropbox) no diretório de dados. | Exclua o diretório de dados dos clientes de sincronização e das análises em tempo real; não abra os ficheiros com outras ferramentas enquanto o ContextIndex estiver em execução. |
| Pesquisas lentas numa unidade de rede | O SQLite em sistemas de ficheiros de rede é lento e o seu bloqueio não é fiável. | Mantenha o diretório de dados numa unidade local. |
| A primeira pesquisa semântica demora segundos | O modelo e os vetores são carregados a pedido. | É o comportamento esperado uma vez por arranque (e após o período de inatividade). Para projetos muito grandes, utilize PostgreSQL. |

## Páginas relacionadas {#related-pages}

- [PostgreSQL com pgvector](./postgresql)
- [Cópia de segurança e restauro](./backup-and-restore)
- [O diretório de dados](../administration/data-directory)
- [Base de dados](../administration/database) e [Ligações de base de dados](../administration/database-connections)

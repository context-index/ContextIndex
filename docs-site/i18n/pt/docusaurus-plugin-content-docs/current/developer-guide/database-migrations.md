---
title: "Migrações da base de dados"
description: "Os dois esquemas (gestão e conhecimento), migrações do EF Core para SQLite e PostgreSQL, o histórico de migrações registado, os passos de atualização do esquema de conhecimento, quem aplica as migrações e as regras para alterar um esquema."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

O ContextIndex tem **dois esquemas**, e ambos existem para **dois fornecedores** (SQLite e PostgreSQL). Esta página destina-se aos colaboradores que alteram
um deles. A forma como os operadores aplicam uma atualização está descrita em [Atualização](../installation/upgrading.md) e em [`contextindex migrate`](../cli/migrate.md).

| Esquema | Localização | Controlo de versões | Código |
|---|---|---|---|
| **Esquema de gestão** | A base de dados de gestão (utilizadores, projetos, execuções, definições, OAuth, auditoria, …) | Migrações do EF Core, um conjunto por fornecedor | `src/ContextIndex.Infrastructure/Persistence` (`ContextIndexDbContext`), `src/ContextIndex.Infrastructure.Sqlite/Migrations`, `src/ContextIndex.Infrastructure.PostgreSql/Migrations` |
| **Esquema de conhecimento** | Cada base de dados de projeto e as tabelas `kn_*` partilhadas da base de dados de gestão | `kn_meta.schema_version` e passos de atualização | `SqliteKnowledgeSchema`, `PostgresKnowledgeSchema`, os respetivos `…KnowledgeSchemaManager`, `KnowledgeSchemaVersion` (`src/ContextIndex.Infrastructure/Storage/ProjectStorageProvisioner.cs`) |

A versão atual do esquema de conhecimento é a 5. Esta versão acrescenta às relações um identificador opcional do projeto de destino em ambos os fornecedores. As relações existentes mantêm as suas regras de resolução. O passo da versão 1 para a 2 acrescenta ao PostgreSQL o índice de palavras-chave com a
tokenização e o BM25 do armazenamento SQLite (`kn_chunks.search_vector`); as bases de dados SQLite apenas registam a nova versão, sem cópia
de segurança, porque nada mais muda. O passo da versão 2 para a 3 acrescenta, em ambos os fornecedores, dois índices de cobertura para as
estatísticas dos projetos; um passo que apenas acrescenta índices declara `RequiresBackup: false`, pelo que o SQLite não faz cópia de
segurança e o PostgreSQL não precisa de uma cópia de segurança confirmada para ele. O passo da versão 3 para a 4 acrescenta índices para
pesquisas em projetos grandes: o índice classificado de nomes de entidades em ambos os fornecedores, o índice de hashes de fragmentos do
SQLite para pesquisas semânticas filtradas e, onde a extensão `pg_trgm` pode ser criada, o índice de trigramas de nomes de entidades do
PostgreSQL (sem ela, o passo é concluído na mesma). O mecanismo é também exercitado por testes com um passo de teste
(`KnowledgeSchemaUpgradeTests`).

## Quem aplica as migrações {#who-applies-migrations}

O `SchemaMigrator` (`src/ContextIndex.Infrastructure/Persistence/SchemaMigrator.cs`) é responsável pelo esquema de gestão. Existem exatamente dois responsáveis
pela alteração de um esquema:

| Processo | Base de dados nova e vazia | Esquema antigo | Esquema de uma versão **mais recente** |
|---|---|---|---|
| Anfitrião web (`AutomaticUpgrade=Safe`, a predefinição) | criada | SQLite: atualizado após uma cópia de segurança verificada; PostgreSQL: recusado com instruções | recusado |
| Anfitrião web (`AutomaticUpgrade=Always`) | criada | atualizado (PostgreSQL sem uma cópia de segurança do ContextIndex, com registo desse facto) | recusado |
| Anfitrião web (`AutomaticUpgrade=Never`) | recusada | recusado | recusado |
| `contextindex migrate` | criada | SQLite: após uma cópia de segurança verificada (`--skip-backup` dispensa-a); PostgreSQL: requer `--confirm-backup` | recusado |
| Outros comandos da CLI | criada | recusado («execute `contextindex migrate`») | recusado |
| `contextindex mcp` (stdio) | recusada | recusado | recusado |

Como decorre uma atualização:

1. É lido o estado do esquema: migrações aplicadas, pendentes e **desconhecidas**. As migrações desconhecidas (escritas por um ContextIndex mais recente) interrompem
   todos os processos com uma mensagem que indica como proceder; nunca se tenta regressar a uma versão anterior.
2. É adquirido um bloqueio entre processos: no SQLite, um ficheiro de bloqueio exclusivo `<database file>.schema.lock`; no PostgreSQL, um bloqueio consultivo de sessão.
   Os outros processos aguardam (`LockTimeoutSeconds`, predefinição 120) e depois encontram o esquema atualizado. O sistema operativo ou o servidor
   liberta o bloqueio quando um processo termina inesperadamente.
3. SQLite: é escrita uma cópia consistente com `VACUUM INTO`, juntamente com `keys/` e `database.json`, em
   `<backups>/<timestamp>-pre-upgrade-<version>/` (primeiro como `.partial`, com mudança de nome após verificação com `PRAGMA integrity_check` e uma
   comparação do histórico de migrações). **Sem uma cópia de segurança verificada, a atualização não é executada.**
4. É removido qualquer bloqueio de migração do EF Core deixado por uma migração terminada à força (`__EFMigrationsLock`); esta operação é segura porque o passo 2 comprova que
   não está a decorrer nenhuma outra migração.
5. São aplicadas as migrações do EF Core, cada uma na sua própria transação, e o resultado é verificado.

As bases de dados de conhecimento seguem as mesmas regras quando são abertas: um `kn_meta.schema_version` mais recente ou inválido torna apenas esse projeto
indisponível (as pesquisas incluem-no em `failedProjects`; a base de dados nunca é modificada). Uma versão antiga só é atualizada pelo anfitrião web ou por
`contextindex migrate`: os ficheiros SQLite após uma cópia verificada com `VACUUM INTO` em `<data>/projects/backups/`, as bases de dados PostgreSQL apenas após
`--confirm-backup` (ou `AutomaticUpgrade=Always`). Cada atualização do conhecimento decorre numa única transação sob um bloqueio, pelo que uma atualização interrompida
deixa a versão anterior intacta.

As chaves de configuração (`ContextIndex:Database:Migrations:AutomaticUpgrade`, `BackupDirectory`, `LockTimeoutSeconds`) estão listadas na
[referência de configuração](../administration/configuration-reference.mdx).

## Adicionar uma migração ao esquema de gestão {#adding-a-migration}

Cada alteração ao modelo do EF Core requer uma migração para **ambos** os fornecedores. Cada projeto de fornecedor contém a sua própria fábrica de tempo de conceção
(`SqliteDesignTimeFactory`, `PostgreSqlDesignTimeFactory`), pelo que o projeto do fornecedor também é o projeto de arranque, e não é necessária uma base de dados
para criar uma migração.

1. Restaure as ferramentas locais uma vez: `dotnet tool restore` (instala o `dotnet-ef` 11.0.0 a partir de `dotnet-tools.json`).
2. Altere o modelo (`ContextIndexDbContext` e a respetiva configuração de entidades em `ContextIndex.Infrastructure`).
3. Adicione a migração com **o mesmo nome** aos dois fornecedores:

   ```bash
   dotnet ef migrations add <Name> --project src/ContextIndex.Infrastructure.Sqlite
   dotnet ef migrations add <Name> --project src/ContextIndex.Infrastructure.PostgreSql
   ```

   Os ficheiros são colocados na pasta `Migrations` do projeto do fornecedor (migração, ficheiro de conceção e instantâneo atualizado do modelo). Os identificadores diferem
   alguns segundos entre os fornecedores (por exemplo, `20261122170304_UsageBuckets` e `20261122170337_UsageBuckets`); isso é
   esperado.
4. **Adicione o cabeçalho de licença aos ficheiros gerados.** O `dotnet ef` escreve a migração, o respetivo ficheiro designer e o instantâneo do modelo sem ele, e a verificação de licença (`LicenceHeaderTests` e CI) falha caso contrário. Execute o script de cabeçalhos a partir da raiz do repositório; adiciona o cabeçalho aos ficheiros novos e atualiza o intervalo de anos do instantâneo modificado:

   ```bash
   pwsh scripts/licence-headers.ps1
   # or: python3 tools/release/licence_headers.py
   ```

5. Verifique se ambos os instantâneos correspondem ao modelo:

   ```bash
   dotnet ef migrations has-pending-model-changes --project src/ContextIndex.Infrastructure.Sqlite
   dotnet ef migrations has-pending-model-changes --project src/ContextIndex.Infrastructure.PostgreSql
   ```

   `dotnet ef migrations list --no-connect --project <provider project>` lista as migrações de um fornecedor sem uma base de dados.
6. **Registe o histórico de migrações** (secção seguinte) e inclua o ficheiro `migration-history.json` no commit juntamente com as migrações.
7. Execute os testes de atualização (abaixo), também no PostgreSQL (`CONTEXTINDEX_TEST_POSTGRES`, consulte [Testes](./testing.md#postgresql-tests)).

### O histórico de migrações registado {#the-recorded-migration-history}

As bases de dados existentes foram criadas exatamente com o SQL das migrações publicadas, pelo que esse SQL nunca deve mudar. O `MigrationHistoryTests`
(`tests/ContextIndex.IntegrationTests/Upgrades`) gera o script SQL de cada migração dos dois fornecedores, calcula o respetivo hash (SHA-256,
com os fins de linha normalizados) e compara-o com `tests/ContextIndex.IntegrationTests/TestData/migration-history.json` (chaves como
`sqlite/20261118075619_InitialCreate` e `postgresql/20261118085251_InitialCreate`).

Uma nova migração faz o teste falhar até ser registada:

```bash
# PowerShell: $env:CONTEXTINDEX_RECORD_MIGRATION_HISTORY = "1"
CONTEXTINDEX_RECORD_MIGRATION_HISTORY=1 dotnet test --project tests/ContextIndex.IntegrationTests -- --filter-class "*MigrationHistoryTests"
```

Com a variável definida, o teste escreve os hashes de todas as migrações no ficheiro de origem
`tests/ContextIndex.IntegrationTests/TestData/migration-history.json` e é assinalado como ignorado com
<span class="ci-msg">Recorded N migration hashes in …</span>. Execute-o novamente sem a variável: tem de passar. Reveja as diferenças do
ficheiro JSON: só podem aparecer as novas entradas.

As mensagens do teste e o seu significado:

| Mensagem | Causa | Solução |
|---|---|---|
| <span class="ci-msg">New migrations must be recorded (run the test once with CONTEXTINDEX_RECORD_MIGRATION_HISTORY=1 and commit TestData/migration-history.json): …</span> | Uma migração ainda não tem um hash registado. | Registe-o como indicado acima e inclua o ficheiro no commit. |
| <span class="ci-msg">The SQL of the released migration … changed. Released migrations must never change; add a new migration instead (an EF Core update that changes SQL generation needs a review, then re-record with CONTEXTINDEX_RECORD_MIGRATION_HISTORY=1).</span> | Uma migração publicada foi editada, ou uma atualização do EF Core gera SQL diferente. | Reverta a edição e adicione uma nova migração. Após uma atualização do EF Core, reveja a diferença no SQL antes de voltar a registar. |
| <span class="ci-msg">The released migration … no longer exists. Released migrations must never be removed.</span> | Uma migração publicada foi eliminada ou o seu nome foi alterado. | Restaure-a. |

Os próprios registos internos do EF Core não fazem parte da comparação: o script que cria `__EFMigrationsHistory` e a versão do EF Core escrita
na linha do histórico são normalizados para a forma com que as entradas foram registadas (EF Core 10.0.15), pelo que uma atualização do EF Core mantém as
entradas válidas, enquanto qualquer alteração ao SQL da própria migração continua a fazer o teste falhar. (O Npgsql 11 protege a instrução da tabela de histórico com um bloco `DO`;
as bases de dados existentes já têm a tabela.)

A mesma classe de teste verifica se o DDL fixado da versão 1 do conhecimento (`SqliteKnowledgeSchema.V1`, `PostgresKnowledgeSchema.V1`,
`PostgresKnowledgeSchema.DropV1`) é idêntico, byte a byte, ao texto publicado, se as migrações `KnowledgeSchemaV1` contêm a mesma
cópia fixada e se ambos os fornecedores concordam quanto a `KnowledgeSchemaVersion.Current` e ao número de passos.

## Alterar o esquema de conhecimento {#changing-the-knowledge-schema}

O esquema de conhecimento é SQL simples específico de cada fornecedor, não um modelo do EF Core:

1. Nunca altere `SqliteKnowledgeSchema.V1` nem `PostgresKnowledgeSchema.V1` (fixados e testados por hash).
2. Adicione um `KnowledgeSchemaStep(FromVersion, Sql)` a `SqliteKnowledgeSchema.Steps` **e** a `PostgresKnowledgeSchema.Steps` (o passo no
   índice *i* atualiza a versão *i*+1 para *i*+2).
3. Aumente `KnowledgeSchemaVersion.Current`.

Os passos decorrem numa única transação por base de dados, após a cópia de segurança verificada descrita acima. As tabelas de conhecimento partilhadas da base de dados de
gestão são atualizadas pelos mesmos passos. Teste a atualização com `KnowledgeSchemaUpgradeTests` (já exercita o mecanismo com um
passo de teste: recusa de versões mais recentes e inválidas, os responsáveis, a cópia de segurança, a concorrência e a atomicidade).

## A política para alterações de esquema {#policy}

- **Nunca edite, mude o nome, reordene ou elimine uma migração publicada.** Adicione uma nova.
- **As migrações não podem referenciar código que possa mudar mais tarde.** Copie o SQL para a migração, como faz `KnowledgeSchemaV1` com a sua
  constante `FrozenV1`; não invoque as classes do esquema atual nem o modelo atual do EF a partir de uma migração.
- **Prefira alterações aditivas e retrocompatíveis** (novas tabelas, colunas que aceitam valores nulos), para que continuem a ser possíveis uma atualização gradual (instâncias antigas e novas na mesma
  base de dados por um breve período) e uma reversão rápida através de uma cópia de segurança. Uma versão cuja migração não seja retrocompatível indica-o nas
  notas de versão ([CHANGELOG](https://github.com/context-index/ContextIndex/blob/main/CHANGELOG.md)).
- **As migrações de dados têm de ser idempotentes** e não podem depender do modelo atual do EF.
- **Ambos os fornecedores, sempre.** Uma alteração para apenas um fornecedor é um erro; os testes do PostgreSQL são executados em CI.
- **Regras de versões.** São permitidas novas migrações numa versão MINOR; uma versão PATCH só pode conter uma migração quando esta corrige problemas de dados ou
  de esquema ([Contribuições e versões](./contributing.md#versioning)).
- **Sem regressos a versões anteriores.** Todos os anfitriões recusam uma base de dados com migrações ou uma versão do esquema de conhecimento que desconheçam. Reverter significa
  restaurar a cópia de segurança efetuada antes da atualização ([Atualização](../installation/upgrading.md)).

## Testar atualizações {#testing-upgrades}

| Classe de teste | O que comprova |
|---|---|
| `MigrationHistoryTests` | O SQL das migrações publicadas e o DDL fixado do conhecimento nunca mudam; as novas migrações são registadas. |
| `ManagementSchemaUpgradeTests` | Uma base de dados SQLite preenchida é atualizada a partir de **todas** as migrações anteriores; atualizar duas vezes não altera nada; os responsáveis pela política (anfitrião web, `migrate`, outros comandos, MCP por stdio); `AutomaticUpgrade=Never`; recusa de uma base de dados mais recente; processos concorrentes aplicam as migrações exatamente uma vez; um bloqueio mantido faz os outros esperar e desistir; uma atualização interrompida recupera; não há atualização sem ser possível escrever a cópia de segurança; uma cópia de segurança restaura a base de dados, o conjunto de chaves e `database.json` e deteta adulterações. |
| `PostgresManagementUpgradeTests` | As regras de atualização no PostgreSQL (requer `CONTEXTINDEX_TEST_POSTGRES`). |
| `KnowledgeSchemaUpgradeTests` | As versões do esquema de conhecimento das bases de dados dos projetos e das tabelas partilhadas (com um passo de teste). |

Quando uma nova tabela deve manter dados ao longo das atualizações, amplie `UpgradeTestHost.PopulateAsync`
(`tests/ContextIndex.IntegrationTests/Upgrades/UpgradeTestHost.cs`): os testes de atualização passam então a preenchê-la em cada migração anterior e a verificá-la
depois.

## Páginas relacionadas {#related-pages}

- [`contextindex migrate`](../cli/migrate.md) e [`contextindex backup`](../cli/backup.md)
- [Atualização](../installation/upgrading.md)
- [Arquitetura: armazenamento](./architecture.md#storage)
- [Testes](./testing.md)

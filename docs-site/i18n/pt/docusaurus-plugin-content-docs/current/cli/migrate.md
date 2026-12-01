---
title: "contextindex migrate"
description: "Consultar e aplicar migrações do esquema da base de dados de gestão e das bases de dados de projetos: estado, cópia de segurança anterior à atualização, --confirm-backup para PostgreSQL e todas as mensagens."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

`contextindex migrate` é o comando explícito de atualização do administrador. Atualiza a **base de dados de gestão** e todas as
**bases de dados de projetos** ativas para o esquema desta versão do ContextIndex. `contextindex migrate status` apenas apresenta informações e não altera nada.

```text
contextindex migrate status
contextindex migrate [--confirm-backup] [--skip-backup]
```

| Opção | Efeito |
|---|---|
| `status` (ou `--status`) | Apresenta o estado do esquema; não altera nada. |
| `--confirm-backup` | PostgreSQL: confirma que foram feitas cópias de segurança da base de dados de gestão e de todas as bases de dados de projetos PostgreSQL (`pg_dump -Fc`). Obrigatório para atualizar uma base de dados PostgreSQL existente. |
| `--skip-backup` | SQLite: atualiza a base de dados de gestão **sem** a cópia de segurança verificada anterior à atualização. Não recomendado. |

## Quem altera o esquema {#who-changes-the-schema}

Apenas dois processos alteram um esquema: a **aplicação web** (de acordo com `ContextIndex:Database:Migrations:AutomaticUpgrade`) e
**`contextindex migrate`**.

| Processo | Base de dados nova e vazia | Base de dados existente, esquema mais antigo | Base de dados de uma versão mais recente |
|---|---|---|---|
| Aplicação web, `AutomaticUpgrade=Safe` (predefinição) | criada | SQLite: atualizada após uma cópia de segurança verificada. PostgreSQL: recusada com instruções | recusada |
| Aplicação web, `AutomaticUpgrade=Always` | criada | atualizada; PostgreSQL sem cópia de segurança feita pelo ContextIndex (assinalado nos registos) | recusada |
| Aplicação web, `AutomaticUpgrade=Never` | recusada | recusada | recusada |
| `contextindex migrate` | criada | SQLite: atualizada após uma cópia de segurança verificada (`--skip-backup` para a dispensar). PostgreSQL: exige `--confirm-backup` | recusada |
| Outros comandos da CLI | criada | recusada: execute `contextindex migrate` | recusada |
| `contextindex mcp` | recusada | recusada | recusada |

Utilize `migrate` quando a aplicação web não puder atualizar por si própria: PostgreSQL com a predefinição `Safe`, instalações com
`AutomaticUpgrade=Never` e implementações centrais em que a migração é executada uma vez, como um passo próprio, antes de os novos anfitriões web arrancarem.

## migrate status {#migrate-status}

```text
ContextIndex 0.9.0
Management database (Sqlite): up to date
  applied migrations: 20, latest known: 20261122170304_UsageBuckets
Project databases: 1 active, knowledge schema version of this build: 2
```

| Linha | Significado |
|---|---|
| `Management database (<provider>): …` | `up to date`, `upgrade required`, `new (not initialized)` ou `NEWER than this version`. |
| `applied migrations: n, latest known: <id>` | Quantas migrações tem a base de dados e qual a migração mais recente que esta versão conhece. |
| `pending: …` | Migrações que esta versão aplicaria. |
| `unknown (from a newer version): …` | Migrações que uma versão mais recente do ContextIndex aplicou. Esta versão recusa a base de dados. |
| `Project databases: n active, knowledge schema version of this build: v` | Apresentada quando a base de dados de gestão está atualizada. Por baixo, são apresentadas todas as bases de dados de projetos cuja versão registada do esquema de conhecimento é diferente: `<project> (<provider>): recorded schema version <v>`. |

Código de saída: `0`, ou **`2`** quando a base de dados é de uma versão mais recente, para que um script de implementação possa parar antes de iniciar uma versão antiga
com uma base de dados nova.

## migrate {#migrate}

O que faz uma execução:

1. **Verifica** o esquema: migrações aplicadas, pendentes e desconhecidas. As migrações desconhecidas interrompem a execução: nunca se tenta regressar a uma versão anterior.
2. Obtém o **bloqueio do esquema**: no SQLite, um ficheiro de bloqueio exclusivo `<database file>.schema.lock`; no PostgreSQL, um bloqueio consultivo de sessão. Se outro
   processo estiver a alterar o esquema em simultâneo, aguarda que termine, até ao limite de `ContextIndex:Database:Migrations:LockTimeoutSeconds`
   (predefinição `120`); depois disso, o esquema está geralmente atualizado e não resta nada a fazer.
3. **SQLite: faz uma cópia de segurança verificada** da base de dados de gestão, de `keys/` e de `database.json` em
   `<backups>/<timestamp>-pre-upgrade-<version>/`, exceto se for utilizado `--skip-backup`. Sem uma cópia de segurança verificada, a atualização não é executada (também
   quando o disco está demasiado cheio; a mensagem indica quanto espaço é necessário). **PostgreSQL** exige, em vez disso, `--confirm-backup`.
4. Remove um **bloqueio de migração do EF Core obsoleto** deixado por uma atualização interrompida (é seguro, porque o passo 2 comprova que nenhuma outra
   migração está em execução).
5. **Aplica as migrações**, cada uma na sua própria transação, e verifica o resultado.
6. **Bases de dados de projetos**: verifica todas as bases de dados de projetos ativas e atualiza as que têm um esquema de conhecimento mais antigo (ficheiros SQLite
   após uma cópia verificada em `<data>/projects/backups/`, bases de dados PostgreSQL apenas com `--confirm-backup`). Cada atualização é executada numa única
   transação sob um bloqueio.

Saída:

```text
Verified backup: /srv/contextindex/backups/20261122T211956Z-pre-upgrade-0.9.0
Applied 2 migration(s): 20261122005153_SearchQualityDays, 20261122170304_UsageBuckets
All project databases are at knowledge schema version 4.
```

ou, quando não há nada pendente, <span class="ci-msg">The management database is up to date.</span> Os avisos são enviados para stderr como
`warning: …`, por exemplo <span class="ci-msg">warning: The pre-upgrade backup was skipped (--skip-backup).</span>,
<span class="ci-msg">warning: ContextIndex did not back up the PostgreSQL database before upgrading it (backup confirmed by the
operator).</span> e <span class="ci-msg">warning: Removed a stale EF Core migration lock left behind by an interrupted
upgrade.</span>

Códigos de saída: `0` quando tudo está atualizado; `1` quando não foi possível verificar ou atualizar uma base de dados de projeto; `2` quando a base de dados de gestão
foi recusada ou não pôde ser atualizada.

## Mensagens {#messages}

| Mensagem | Causa | Solução |
|---|---|---|
| <span class="ci-msg">error: Pending migrations: &lt;list&gt;. ContextIndex cannot back up PostgreSQL databases. Back up the management database and the project databases (pg_dump -Fc), then repeat with --confirm-backup.</span> | Atualização de PostgreSQL sem `--confirm-backup`. | Faça uma cópia de segurança de todas as bases de dados e, em seguida, execute `contextindex migrate --confirm-backup`. |
| <span class="ci-msg">error: The management database was upgraded by a newer ContextIndex version: it contains migrations this version (&lt;version&gt;) does not know (&lt;list&gt;). Downgrading is not supported. Install the newer version again, or restore the backup made before the upgrade (see docs/UPGRADING.md, 'Rollback').</span> | Uma versão mais antiga é executada com uma base de dados já migrada. | Utilize a versão mais recente ou restaure a cópia de segurança anterior à atualização ([Cópia de segurança e restauro](../installation/backup-and-restore.md)). |
| <span class="ci-msg">error: The configured database contains tables but no ContextIndex migration history. Use an empty database or the database of a ContextIndex installation.</span> | A ligação aponta para a base de dados de outra aplicação. | Verifique `ContextIndex__Database__ConnectionString`. |
| <span class="ci-msg">error: Not enough free disk space for the backup in &lt;dir&gt;: &lt;n&gt; MB needed, &lt;m&gt; MB available. Free space or set ContextIndex:Database:Migrations:BackupDirectory.</span> | Não há espaço suficiente para a cópia de segurança SQLite. | Liberte espaço ou configure `ContextIndex__Database__Migrations__BackupDirectory` para apontar para outro disco. |
| <span class="ci-msg">error: project '&lt;id&gt;' (&lt;provider&gt;): &lt;reason&gt;</span> e <span class="ci-msg">&lt;n&gt; project database(s) could not be checked or upgraded; the projects stay unavailable until this is fixed.</span> | Uma base de dados de projeto está inacessível, é de uma versão mais recente, está danificada ou utiliza PostgreSQL sem `--confirm-backup`. | Corrija a causa (ligação, confirmação da cópia de segurança) e execute `migrate` novamente. Os outros projetos funcionam. |

## Procedimentos típicos {#typical-procedures}

**SQLite, instalação direta.** A aplicação web atualiza por si própria ao arrancar. Para o fazer antecipadamente, pare a aplicação web e, em seguida:

```bash
contextindex migrate status
contextindex migrate
```

**PostgreSQL.** Pare todos os processos do ContextIndex, faça cópias de segurança da base de dados de gestão e de cada base de dados de projeto e, em seguida, execute
o comando migrate da nova versão:

```bash
pg_dump -Fc -f contextindex.dump contextindex
pg_dump -Fc -f ci_orders_3f2a9c1b07.dump ci_orders_3f2a9c1b07      # every project database
contextindex backup --management-only                               # keys/ and database.json
contextindex migrate --confirm-backup
```

**Docker com PostgreSQL** (a CLI da imagem, com a nova imagem):

```bash
docker compose -f compose.release.yaml -f compose.release.postgres.yaml run --rm --entrypoint contextindex contextindex migrate --confirm-backup
```

**Implementações centrais**: execute `contextindex migrate --confirm-backup` uma vez, como um passo separado (um Job do Kubernetes, um passo de implementação
com a nova imagem), e defina `ContextIndex__Database__Migrations__AutomaticUpgrade=Never` nos anfitriões web, para que nenhuma instância
altere o esquema durante uma atualização gradual.

Os procedimentos completos, o regresso a uma versão anterior e as regras para atualizações interrompidas encontram-se em [Atualização](../installation/upgrading.md).

:::warning[Regressar a uma versão anterior não reverte as migrações]

Uma versão mais antiga recusa uma base de dados já migrada. Regressar a uma versão anterior implica restaurar a cópia de segurança feita antes da atualização e, em seguida, iniciar a versão
antiga.

:::

## Páginas relacionadas {#related-pages}

- [Atualização](../installation/upgrading.md) e [Cópia de segurança e restauro](../installation/backup-and-restore.md).
- [contextindex backup](./backup.md).
- [Migrações da base de dados](../developer-guide/database-migrations.md): adicionar uma migração (para colaboradores).
- [Referência da CLI](./index.md#schema-rules): as regras de esquema dos outros comandos.

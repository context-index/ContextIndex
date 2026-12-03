---
title: "contextindex backup"
description: "Cópias de segurança em linha verificadas das bases de dados SQLite, do conjunto de chaves e de database.json, o manifesto e a verificação de uma cópia de segurança com backup verify."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

`contextindex backup` cria uma **cópia verificada e consistente** do que o ContextIndex precisa para recuperar uma instalação: a base de dados
de gestão SQLite, as bases de dados SQLite dos projetos, o conjunto de chaves do Data Protection e `database.json`. `contextindex backup verify`
verifica posteriormente uma cópia de segurança deste tipo.

```text
contextindex backup [--output <dir>] [--management-only]
contextindex backup verify <backup-directory>
```

| Opção | Predefinição | Efeito |
|---|---|---|
| `--output <dir>` | `ContextIndex:Database:Migrations:BackupDirectory`, caso contrário `<data>/backups` | A pasta onde é criada a pasta da cópia de segurança. |
| `--management-only` | desativado | Exclui as bases de dados SQLite dos projetos (`<data>/projects/*.db`). A base de dados de gestão, `keys/` e `database.json` continuam a ser copiados. |

A aplicação web pode continuar em execução: as bases de dados são copiadas em linha com `VACUUM INTO` do SQLite, que grava um instantâneo consistente.

## O que contém uma cópia de segurança {#what-is-in-a-backup}

Uma pasta `<timestamp>-manual` (por exemplo, `20261122T211956Z-manual`; uma segunda cópia de segurança no mesmo segundo recebe o sufixo `-2`) com:

| Caminho | Conteúdo |
|---|---|
| `management/contextindex.db` | A base de dados de gestão SQLite (utilizadores, permissões, projetos, definições, auditoria, …). Não se aplica a PostgreSQL. |
| `projects/*.db` | As bases de dados SQLite dos projetos (excluídas com `--management-only`). |
| `keys/` | O conjunto de chaves do Data Protection. Desencripta `database.json`, palavras-passe dos conectores e chaves de assinatura OAuth. |
| `database.json` | A seleção de base de dados guardada, se existir. |
| `manifest.json` | Versão do formato, data e hora, versão do produto, motivo (`manual`), fornecedor, indicação de que a base de dados de gestão está incluída, migrações aplicadas e cada ficheiro com o respetivo SHA-256 e tamanho. Também as notas. |

Não estão incluídos: modelos, plugins, espelhos Git e relatórios (que podem ser transferidos novamente ou reproduzidos), os registos (`<data>/logs`) e **bases de dados PostgreSQL**.

Como é criada: a cópia de segurança é gravada em `<name>.partial`, com acesso restrito ao utilizador atual, e só muda de nome depois de todas as cópias terem sido
verificadas (`PRAGMA integrity_check` e confirmação de que o histórico de migrações da cópia é igual ao da base de dados). Assim, uma cópia de segurança interrompida
nunca é confundida com uma cópia completa. Antes de começar, é verificado o espaço livre.

Saída:

```text
Backup created and verified: /srv/contextindex/backups/20261122T211956Z-manual
  3 file(s); management database included: yes; SQLite project databases: 1
The backup contains the Data Protection key ring (secrets): store it as securely as the data directory.
```

Seguem-se as notas do manifesto em linhas `note: …`:

| Nota | Quando |
|---|---|
| <span class="ci-msg">note: The PostgreSQL management database and PostgreSQL project databases are NOT included. Back them up with pg_dump.</span> | A base de dados de gestão é PostgreSQL. |
| <span class="ci-msg">note: No key ring (keys/) existed.</span> | Ainda não existia uma pasta `keys/`. |

:::danger[Uma cópia de segurança é tão sensível como o diretório de dados]

O conjunto de chaves desencripta os segredos guardados. Mantenha as cópias de segurança tão protegidas como o próprio diretório de dados e sempre junto das cópias
das bases de dados: uma base de dados sem a pasta `keys/` correspondente não consegue desencriptar `database.json`, palavras-passe dos conectores ou chaves OAuth. As cópias de segurança
nunca são eliminadas automaticamente; remova as antigas manualmente (`<data>/backups`, `<data>/projects/backups`).

:::

### Com PostgreSQL {#with-postgresql}

O ContextIndex não consegue criar cópias de segurança do próprio PostgreSQL. Utilize `pg_dump` (ou as cópias de segurança e a recuperação para um ponto no tempo da sua plataforma) para a
base de dados de gestão e para cada base de dados de projeto, e execute `contextindex backup --management-only` para `keys/` e `database.json`:

```bash
pg_dump -Fc -f contextindex.dump contextindex
contextindex backup --management-only
```

## backup verify {#backup-verify}

Verifica uma cópia de segurança com base no respetivo manifesto: todos os ficheiros estão presentes e têm o SHA-256 registado, cada cópia SQLite passa na verificação
de integridade e a cópia da base de dados de gestão tem o histórico de migrações registado no manifesto. Funciona com a versão que criou a cópia de
segurança e com versões mais recentes, pelo que pode verificar uma cópia de segurança antes de a restaurar.

```text
Backup verified: 3 file(s), created 2026-11-22 21:19:56Z by ContextIndex 0.9.0 (manual).
```

| Mensagem | Código de saída | Causa |
|---|---|---|
| <span class="ci-msg">error: Usage: contextindex backup verify &lt;backup-directory&gt;</span> | `2` | Não foi indicada nenhuma pasta. |
| <span class="ci-msg">error: &lt;dir&gt; is not a ContextIndex backup (no manifest.json).</span> | `2` | Pasta incorreta (indique a própria pasta da cópia de segurança, não `backups/`) ou uma pasta `.partial` incompleta. |
| <span class="ci-msg">error: The backup manifest is empty.</span> | `2` | Manifesto danificado. |
| <span class="ci-msg">error: The backup is incomplete: &lt;file&gt; is missing.</span> | `2` | Um ficheiro foi eliminado. |
| <span class="ci-msg">error: &lt;file&gt; was modified after the backup was made.</span> | `2` | O hash é diferente. |
| <span class="ci-msg">error: The management database copy does not match the migration history recorded in the manifest.</span> | `2` | A cópia da base de dados foi substituída ou danificada. |

## Erros de cópia de segurança {#backup-errors}

| Mensagem | Solução |
|---|---|
| <span class="ci-msg">error: Not enough free disk space for the backup in &lt;dir&gt;: &lt;n&gt; MB needed, &lt;m&gt; MB available. Free space or set ContextIndex:Database:Migrations:BackupDirectory.</span> | Liberte espaço ou utilize `--output` noutro disco. |
| <span class="ci-msg">error: The backup copy does not contain the same migration history as the database.</span> | Não foi possível verificar a cópia; nada foi guardado. Execute novamente; verifique o disco. |

## Exemplos {#examples}

```bash
contextindex backup
contextindex backup --output /mnt/backup/contextindex
contextindex backup verify /mnt/backup/contextindex/20261122T211956Z-manual
```

PowerShell:

```powershell
contextindex backup --output E:\Backups\ContextIndex
contextindex backup verify E:\Backups\ContextIndex\20261122T211956Z-manual
```

Docker (a cópia de segurança é guardada no volume de dados):

```bash
docker compose -f compose.release.yaml exec contextindex contextindex backup
```

O restauro consiste numa cópia de ficheiros com todos os processos parados; os passos encontram-se em [Cópia de segurança e restauro](../installation/backup-and-restore.md).

## Páginas relacionadas {#related-pages}

- [Cópia de segurança e restauro](../installation/backup-and-restore.md) e [Atualização](../installation/upgrading.md).
- [contextindex migrate](./migrate.md): a cópia de segurança automática antes da atualização.
- [O diretório de dados](../administration/data-directory.md).

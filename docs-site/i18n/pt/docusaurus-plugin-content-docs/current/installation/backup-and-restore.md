---
title: "Cópia de segurança e restauro"
description: "O que incluir nas cópias de segurança, contextindex backup e backup verify, dumps de PostgreSQL, volumes Docker, cópias de segurança agendadas e restauro na mesma máquina ou noutra."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

O conhecimento do ContextIndex pode sempre ser reconstruído a partir das origens através de uma nova indexação. O que não pode ser reconstruído são os **utilizadores, permissões,
chaves de API, definições, definições de projetos, registo de auditoria** e as **chaves** que encriptam as palavras-passe. Faça cópias de segurança destes elementos.

## O que incluir nas cópias de segurança {#what-to-back-up}

| Parte | Localização | Em `contextindex backup` |
|---|---|---|
| Base de dados de gestão (utilizadores, permissões, projetos, definições, auditoria, …) | SQLite `<data>/contextindex.db`, ou uma base de dados PostgreSQL | SQLite: **sim**. PostgreSQL: **não**, utilize `pg_dump` |
| Bases de dados de conhecimento dos projetos | SQLite `<data>/projects/*.db`, ou bases de dados PostgreSQL `ci_<project>_<hash>` | SQLite: **sim**. PostgreSQL: **não** |
| Conjunto de chaves | `<data>/keys/` | **sim**. Desencripta `database.json`, as palavras-passe guardadas das bases de dados, as chaves de assinatura OAuth e os cookies de início de sessão. |
| Seleção da base de dados | `<data>/database.json` (cadeia de ligação encriptada) | **sim** |
| Modelos de embedding e de chat | `<data>/models`, `<data>/chat-models` | não: podem ser transferidos novamente |
| Anexos do chat | `<data>/chat-attachments` | não: copie você mesmo a pasta se tiver de os conservar |
| Plugins, espelhos Git, relatórios | `<data>/plugins`, `git-mirrors`, `reports` | não: são reproduzíveis |
| Dados dos plugins (relógio da licença e outros valores dos plugins; existe uma segunda cópia na base de dados de gestão) | `<data>/plugin-data` | não |
| Registos ([arquivo de registos](../administration/observability#local-log-store)) | `<data>/logs`, ou a pasta escolhida em Observabilidade | não: copie-os você mesmo se tiver de os conservar |
| O certificado PFX do conjunto de chaves, se tiver configurado um (Linux, macOS) | Onde quer que `ContextIndex:DataProtection:CertificatePath` aponte | não: guarde-o com as cópias de segurança |
| A sua configuração (variáveis de ambiente, `appsettings.json`, `.env`) | Fora do diretório de dados | não |

:::danger[Guarde o conjunto de chaves com as bases de dados]

Uma cópia de segurança sem a pasta `keys/` correspondente não permite desencriptar `database.json`, as palavras-passe guardadas das bases de dados nem as chaves OAuth. Uma cópia de segurança
**com** o conjunto de chaves é tão sensível como o próprio diretório de dados: guarde-a encriptada e com acesso restrito. As cópias de segurança nunca
fazem parte dos pacotes de diagnóstico.

:::

## `contextindex backup` {#contextindex-backup}

```bash
contextindex backup [--output <folder>] [--management-only]
```

Cria uma **cópia online consistente**: o anfitrião web pode continuar em execução. As bases de dados SQLite são copiadas com `VACUUM INTO` (uma cópia limpa de uma
base de dados em utilização), o conjunto de chaves e `database.json` são copiados, e cada ficheiro é registado com o seu SHA-256 e tamanho em `manifest.json`,
juntamente com a versão do produto, as migrações aplicadas e notas como *As bases de dados PostgreSQL NÃO estão incluídas*. A cópia de segurança é
escrita como `<name>.partial` e só é renomeada depois de ser verificada.

```text
$ contextindex backup
Backup created and verified: /home/me/.local/share/contextindex/backups/20261122T081500Z-manual
  14 file(s); management database included: yes; SQLite project databases: 6
The backup contains the Data Protection key ring (secrets): store it as securely as the data directory.
```

| Opção | Efeito |
|---|---|
| `--output <folder>` | Onde é criada a pasta da cópia de segurança. Predefinição: `<data>/backups` (ou `ContextIndex:Database:Migrations:BackupDirectory`). |
| `--management-only` | Apenas a base de dados de gestão, o conjunto de chaves e `database.json`, sem bases de dados de projetos. Com PostgreSQL: o conjunto de chaves e `database.json`, com a nota de que os dados PostgreSQL não estão incluídos. |

Uma pasta de cópia de segurança tem este aspeto:

```text
20261122T081500Z-manual/
├── management/contextindex.db
├── projects/<project-id>-<hash>.db   (one per SQLite project database)
├── keys/
├── database.json                      (if present)
└── manifest.json
```

As cópias de segurança anteriores a uma atualização são criadas automaticamente e têm o nome `<timestamp>-pre-upgrade-<version>`. As cópias de segurança **nunca são eliminadas
automaticamente**: remova manualmente as antigas em `<data>/backups` e `<data>/projects/backups`.

Execute a CLI com o **mesmo diretório de dados e a mesma conta** que o anfitrião web (consulte [Linux](./linux#3-install-as-a-server-systemd-system-service)
e [Windows](./windows#run-as-a-windows-service)); caso contrário, cria uma cópia de segurança de outro diretório de dados, possivelmente vazio.

### Verificar uma cópia de segurança {#verify-a-backup}

```bash
contextindex backup verify <backup-folder>
# Backup verified: 14 file(s), created 2026-11-22 08:15:00Z by ContextIndex <version> (manual).
```

Verifica cada hash, a integridade dos ficheiros SQLite e o histórico de migrações registado. Verifique as cópias depois de as mover para
outro local de armazenamento.

### Cópias de segurança agendadas {#scheduled-backups}

**Linux (cron, como utilizador do serviço):**

```bash
# /etc/cron.d/contextindex-backup: every night at 02:30
30 2 * * * contextindex env ContextIndex__DataDirectory=/var/lib/contextindex /opt/contextindex/current/cli/contextindex backup --output /srv/backups/contextindex
```

**Windows (Agendador de Tarefas, como utilizador que executa o ContextIndex):**

```powershell
$cli = "$env:LOCALAPPDATA\Programs\ContextIndex\contextindex-<version>-win-x64\cli\contextindex.exe"
$action  = New-ScheduledTaskAction -Execute $cli -Argument 'backup --output C:\Backups\ContextIndex'
$trigger = New-ScheduledTaskTrigger -Daily -At 2:30am
Register-ScheduledTask -TaskName 'ContextIndex backup' -Action $action -Trigger $trigger
```

Elimine as pastas de cópias de segurança antigas de acordo com a sua política de retenção habitual e copie-as para outra máquina ou suporte.

## PostgreSQL {#postgresql}

O ContextIndex não cria cópias de segurança das bases de dados PostgreSQL. Faça uma cópia de segurança da base de dados de gestão **e de cada base de dados de projeto** com `pg_dump`, ou
utilize as cópias de segurança ou a recuperação para um ponto no tempo da sua plataforma:

```bash
# the databases of this installation
psql -U contextindex -d postgres -Atc "select datname from pg_database where datname = 'contextindex' or datname like 'ci_%'"
# one dump per database (custom format)
for db in $(psql -U contextindex -d postgres -Atc "select datname from pg_database where datname = 'contextindex' or datname like 'ci_%'"); do
  pg_dump -U contextindex -Fc -f "$db.dump" "$db"
done
# and the key ring and database.json of the data directory
contextindex backup --management-only
```

Os nomes das bases de dados dos projetos também estão listados em Administração → Ligações de base de dados → Bases de dados de projetos.

## Docker {#docker}

**SQLite** (`compose.release.yaml`): a cópia de segurança é escrita no volume de dados; copie-a para fora do volume:

```bash
docker compose -f compose.release.yaml exec contextindex contextindex backup
docker compose -f compose.release.yaml cp contextindex:/data/backups ./contextindex-backups
```

**Sobreposição PostgreSQL:** crie dumps das bases de dados a partir do contentor `postgres` (o superutilizador é `postgres` nos volumes criados com os
ficheiros atuais, `contextindex` nos mais antigos) e faça uma cópia de segurança do conjunto de chaves do volume de dados:

```bash
F="-f compose.release.yaml -f compose.release.postgres.yaml"
docker compose $F exec -T postgres pg_dump -U postgres -Fc contextindex > contextindex.dump    # and every ci_* database
docker compose $F exec contextindex contextindex backup --management-only
docker compose $F cp contextindex:/data/backups ./contextindex-backups
```

**Volumes completos** (por exemplo, antes de uma alteração arriscada), com os contentores parados:

```bash
docker compose -f compose.release.yaml stop
docker run --rm -v <project>_contextindex-data:/data -v "$PWD":/backup alpine tar -czf /backup/contextindex-data.tgz -C /data .
docker compose -f compose.release.yaml start
```

`docker volume ls` mostra os nomes exatos dos volumes (o Compose acrescenta-lhes como prefixo o nome do projeto, normalmente o nome da pasta).

## Restaurar {#restore}

### Na mesma máquina (SQLite) {#on-the-same-machine-sqlite}

1. Pare todos os processos do ContextIndex (anfitrião web, CLI, servidores MCP dos seus agentes de programação).
2. Verifique a cópia de segurança: `contextindex backup verify <backup-folder>`.
3. Copie os ficheiros de volta e remova os ficheiros WAL antigos:

   ```bash
   cp <backup-folder>/management/contextindex.db <data>/contextindex.db
   rm -f <data>/contextindex.db-wal <data>/contextindex.db-shm
   cp <backup-folder>/projects/*.db <data>/projects/          # remove their -wal and -shm files in <data>/projects as well
   cp -r <backup-folder>/keys/. <data>/keys/
   cp <backup-folder>/database.json <data>/                    # if present
   ```

4. Inicie a **mesma versão** que criou a cópia de segurança (ou uma mais recente; uma versão mais antiga recusa uma base de dados mais recente).

As alterações efetuadas após a cópia de segurança perdem-se. Os projetos que tenham sido alterados desde então são atualizados na execução de indexação seguinte.

### PostgreSQL {#postgresql-restore}

Pare todos os processos e, em seguida, restaure cada dump, por exemplo:

```bash
pg_restore -U contextindex --clean --if-exists -d contextindex contextindex.dump
pg_restore -U contextindex --clean --if-exists -d ci_orders_3f2a9c1b07 ci_orders_3f2a9c1b07.dump
```

Se uma base de dados já não existir, crie-a primeiro, tendo como proprietário o utilizador de aprovisionamento:
`createdb -U contextindex ci_orders_3f2a9c1b07` (o pgvector provém de `template1`). Restaure `keys/` e `database.json` a partir da
cópia de segurança `--management-only`, se necessário, e depois inicie o ContextIndex.

### Noutra máquina {#restore-on-another-machine}

1. Instale a mesma versão do ContextIndex (ou uma mais recente).
2. Restaure o diretório de dados conforme descrito acima, para o diretório de dados da nova máquina (ou defina `ContextIndex__DataDirectory` para a pasta
   restaurada).
3. Restaure a sua configuração (variáveis de ambiente, `.env`) e, no Linux e no macOS, o certificado PFX do conjunto de chaves.
4. Verifique as **pastas de origem**: os respetivos caminhos são guardados tal como estavam na máquina antiga. Se as origens estiverem agora noutro local, altere os
   caminhos das pastas nos projetos (apenas administradores) e depois faça a indexação.

:::warning[Windows: o conjunto de chaves pertence à conta]

No Windows, o conjunto de chaves é protegido com DPAPI para a conta de utilizador que executa o ContextIndex. Noutra máquina ou com outra
conta, não pode ser desencriptado: todos têm de iniciar sessão novamente, e as palavras-passe guardadas das bases de dados e um `database.json` encriptado (uma
base de dados de gestão PostgreSQL escolhida na configuração inicial) não podem ser lidos. Nesse caso, introduza novamente a ligação PostgreSQL (ou defina-a através da
configuração) e volte a guardar a palavra-passe em Ligações de base de dados. No Linux e no macOS, utilize um certificado PFX
(`ContextIndex:DataProtection:CertificatePath`) para tornar o conjunto de chaves portátil e encriptado.

:::

## Testar as suas cópias de segurança {#test-your-backups}

De vez em quando, restaure uma cópia de segurança numa máquina de teste (ou num diretório de dados temporário com `--data`) e inicie sessão. Uma cópia de segurança que
nunca foi restaurada é uma esperança, não uma cópia de segurança.

```bash
contextindex info --data /tmp/ci-restore-test     # after copying a backup into /tmp/ci-restore-test
```

## Páginas relacionadas {#related-pages}

- [Atualização](./upgrading)
- [contextindex backup](../cli/backup)
- [O diretório de dados](../administration/data-directory)
- [Desinstalar](./uninstall)

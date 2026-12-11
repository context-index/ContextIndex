---
title: "PostgreSQL com pgvector"
description: "Use um servidor PostgreSQL para a base de dados de gestão e as bases de dados de projetos: requisitos do servidor, a função de aprovisionamento com CREATEDB, a função de execução opcional, pgvector em template1, TLS, o orçamento de ligações e como ligar o ContextIndex."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

O ContextIndex pode manter os seus dados num servidor PostgreSQL em vez de ficheiros SQLite. Esta é a configuração recomendada para servidores de equipa, para muitos
utilizadores em simultâneo e para projetos de grande dimensão: os vetores permanecem na base de dados com um índice HNSW (pgvector), em vez de serem carregados
para a memória. A pesquisa por palavras-chave encontra e ordena os resultados exatamente como no SQLite ([Pesquisa por palavras-chave no
PostgreSQL](../administration/database#keyword-search-on-postgresql)), pelo que um projeto apresenta os mesmos resultados em ambos.

O PostgreSQL é utilizado em dois locais independentes:

| O quê | Onde se escolhe | Notas |
|---|---|---|
| **Base de dados de gestão** (utilizadores, definições, projetos, execuções) | Na [configuração inicial](../getting-started/first-run-setup#postgresql), através da configuração ou, mais tarde, em Administração → Base de dados | Uma base de dados, `contextindex` por predefinição. Alterá-la mais tarde implica começar com uma base de dados vazia. |
| **Bases de dados de projetos** (uma por projeto) | O servidor guardado em **Administração → Ligações de base de dados**; por projeto, no assistente de projetos ou com *Mudar base de dados* | Cada projeto recebe a sua própria base de dados `ci_<project-id>_<hash>` nesse servidor. |

Pode combiná-las: uma base de dados de gestão SQLite com bases de dados de projetos PostgreSQL, ou o inverso. A configuração inicial
também guarda o servidor indicado em Ligações de base de dados, para que os novos projetos o possam utilizar de imediato.

## Requisitos do servidor {#server-requirements}

| Requisito | Motivo | Verificado por |
|---|---|---|
| PostgreSQL **13 ou posterior** | Funcionalidades exigidas pelo esquema | <span class="ci-ui" data-key="CheckServerVersion">Versão do PostgreSQL</span> |
| A extensão **pgvector** instalada no servidor | Vetores e respetivo índice HNSW | <span class="ci-ui" data-key="CheckPgvectorAvailable">pgvector disponível</span> |
| pgvector ativado em `template1` (ou um superutilizador, ou pgvector marcado como fidedigno) | Uma nova base de dados de projeto tem de conseguir ativar pgvector; pgvector não é uma extensão fidedigna | <span class="ci-ui" data-key="CheckPgvectorInstallable">pgvector em novas bases de dados</span> |
| Uma função com **CREATEDB** (o utilizador de aprovisionamento) | Cada projeto recebe a sua própria base de dados, criada por esta função e da qual esta é proprietária | <span class="ci-ui" data-key="CheckCreateDatabase">Privilégio de criação de bases de dados</span> |
| Ligações suficientes (`max_connections`) | Cada processo do ContextIndex mantém pools de ligações | A secção *Ligações* de Ligações de base de dados |

A instalação de pgvector em Windows, Debian/Ubuntu, Red Hat, macOS, Docker e serviços de nuvem geridos é descrita passo a passo em
[O pgvector não está disponível](../troubleshooting/pgvector-not-available#install-pgvector).

## 1. Instalar o PostgreSQL e pgvector {#1-install-postgresql-and-pgvector}

| Plataforma | PostgreSQL | pgvector |
|---|---|---|
| Debian, Ubuntu | `sudo apt install postgresql-17` a partir do [repositório APT do PostgreSQL](https://wiki.postgresql.org/wiki/Apt) | `sudo apt install postgresql-17-pgvector` |
| Red Hat, Rocky, Alma, Fedora | o [repositório Yum do PostgreSQL](https://www.postgresql.org/download/linux/redhat/) | `sudo dnf install pgvector_17` |
| Windows | o instalador EDB | compile-o com as ferramentas C++ do Visual Studio ([passos](../troubleshooting/pgvector-not-available#windows-edb-installer)) |
| macOS | Homebrew ou Postgres.app | `brew install pgvector`; o Postgres.app inclui-o |
| Docker | a imagem `pgvector/pgvector:pg17` (ou outra versão principal) | incluído; a sobreposição Compose do ContextIndex prepara tudo ([Docker](./docker#postgresql-composereleasepostgresyaml)) |
| Serviço de nuvem gerido | o PostgreSQL 13+ do fornecedor | ative a extensão `vector` nas definições do fornecedor |

Substitua `17` pela sua versão principal. Qualquer versão a partir da 13 funciona; utilize uma versão atual.

## 2. Criar as funções {#2-create-the-roles}

Ligue-se como superutilizador (por exemplo, `sudo -u postgres psql`) e execute:

```sql
-- The provisioning user: creates and owns the project databases and their schema. Not a superuser.
CREATE ROLE contextindex LOGIN CREATEDB PASSWORD 'choose-a-long-password';

-- Optional, recommended: the runtime user for all reads and writes. No CREATEDB.
CREATE ROLE contextindex_runtime LOGIN PASSWORD 'choose-another-long-password';

-- pgvector for every database created from now on (new databases are copies of template1).
\c template1
CREATE EXTENSION IF NOT EXISTS vector;
```

| Função | Privilégios | Utilizada para |
|---|---|---|
| Utilizador de aprovisionamento (`contextindex`) | `LOGIN CREATEDB` | Criar bases de dados de projetos, ser proprietário das mesmas e migrar o respetivo esquema (esquema de conhecimento, índice HNSW por modelo de embedding). Quando o PostgreSQL é utilizado como base de dados de gestão, também é proprietário dessa base de dados. |
| Utilizador de execução (`contextindex_runtime`, opcional) | Apenas `LOGIN` | Todas as leituras e escritas nas bases de dados de projetos. Para cada nova base de dados de projeto, o ContextIndex concede-lhe `CONNECT` (revogado de `PUBLIC`), `SELECT, INSERT, UPDATE, DELETE` nas tabelas e `USAGE, SELECT` nas sequências, também como privilégios predefinidos. Sem DDL. |

Sem um utilizador de execução, o utilizador de aprovisionamento faz tudo. Um superutilizador também funciona como utilizador de aprovisionamento, mas, nesse caso, a verificação apresenta
<span class="ci-ui">'postgres' é um superutilizador (uma função apenas com CREATEDB é suficiente e mais segura).</span> O ContextIndex nunca concede
`CREATEDB` nem direitos de superutilizador a ninguém.

## 3. Permitir a ligação {#3-allow-the-connection}

Quando o ContextIndex é executado numa máquina diferente da do PostgreSQL:

```ini title="postgresql.conf"
listen_addresses = '*'          # or the server's address
ssl = on                        # with ssl_cert_file and ssl_key_file
```

```text title="pg_hba.conf"
# TYPE   DATABASE  USER                               ADDRESS          METHOD
hostssl  all       contextindex,contextindex_runtime  10.0.0.20/32     scram-sha-256
```

É necessário `all` porque cada projeto cria uma nova base de dados (`ci_…`), e as verificações também se ligam à base de dados de manutenção
`postgres` e a `template1`. Recarregue o PostgreSQL de seguida (`SELECT pg_reload_conf();`).

## 4. TLS {#4-tls}

| Modo | Significado |
|---|---|
| <span class="ci-ui" data-key="TlsRequire">Exigir</span> | Encriptado. Com validação de certificados <span class="ci-ui" data-key="ValidateFull">Autoridade de certificação e nome do anfitrião</span> (a predefinição), <span class="ci-ui" data-key="ValidateCa">Autoridade de certificação</span> ou <span class="ci-ui" data-key="ValidateNone">Nenhuma (apenas encriptar)</span>. |
| <span class="ci-ui" data-key="TlsPrefer">Preferir (TLS quando disponível)</span> | Encriptado quando o servidor disponibiliza TLS; o certificado não é validado. |
| <span class="ci-ui" data-key="TlsDisable">Desativar (sem encriptação)</span> | Sem TLS. Apenas na mesma máquina ou dentro de uma rede Docker. |

Para um certificado de servidor emitido pela sua própria autoridade de certificação, coloque o certificado de raiz (`.crt`, `.pem` ou `.cer`) na
pasta `certificates` do [diretório de dados](../administration/data-directory) e selecione-o como <span class="ci-ui" data-key="RootCertificate">Certificado de raiz</span>.
Caso contrário, é utilizado o arquivo de certificados fidedignos do sistema operativo. A configuração inicial disponibiliza os três modos com validação completa
através do arquivo de certificados fidedignos do sistema operativo; pode escolher um certificado de raiz mais tarde em Ligações de base de dados.

## 5. Ligar o ContextIndex {#5-connect-contextindex}

### Na configuração inicial {#in-the-first-run-setup}

Escolha <span class="ci-ui" data-key="SetupUsePostgres">Usar PostgreSQL em alternativa</span>, introduza o anfitrião, a porta, o utilizador de aprovisionamento, a respetiva palavra-passe, o nome da base de dados
de gestão e o modo TLS, e selecione <span class="ci-ui" data-key="SetupUsePostgresSubmit">Testar e usar PostgreSQL</span>. Todos os campos e verificações são explicados em
[Configuração inicial](../getting-started/first-run-setup#postgresql).

### Através da configuração {#by-configuration}

Para implementações automatizadas ou em contentores, defina a base de dados de gestão no ambiente:

```bash
ContextIndex__Database__Provider=PostgreSql
ContextIndex__Database__ConnectionString="Host=db.example.org;Port=5432;Database=contextindex;Username=contextindex;Password=<password>;SSL Mode=VerifyFull;Maximum Pool Size=20"
```

A cadeia de ligação utiliza o formato Npgsql. Se a base de dados não existir, é criada pelas migrações no primeiro arranque.
A configuração passa então a prevalecer sobre a página de configuração inicial e sobre Administração → Base de dados. Mantenha a palavra-passe em variáveis de ambiente ou num
cofre de segredos, não num ficheiro no repositório. A CLI lê as mesmas variáveis de ambiente.

### Bases de dados de projetos: Ligações de base de dados {#project-databases-database-connections}

Em **Administração → Ligações de base de dados**, a única ligação PostgreSQL da instalação tem estes campos:

| Campo | Predefinição | Significado |
|---|---|---|
| <span class="ci-ui" data-key="HostOrIp">Nome do anfitrião ou endereço IP</span> | – | O servidor |
| <span class="ci-ui" data-key="Port">Porta</span> | 5432 | 1 a 65535 |
| <span class="ci-ui" data-key="ProvisioningUser">Utilizador de aprovisionamento</span> | – | <span class="ci-ui" data-key="ProvisioningUserHint">Requer CREATEDB; é proprietário das bases de dados de projetos e do respetivo esquema.</span> |
| <span class="ci-ui" data-key="Password">Palavra-passe</span> | – | <span class="ci-ui" data-key="PasswordRequiredHint">Armazenada encriptada; nunca volta a ser mostrada.</span> Vazio ao editar: a palavra-passe guardada é mantida. |
| <span class="ci-ui" data-key="RuntimeUser">Utilizador de execução (recomendado)</span> | vazio | <span class="ci-ui" data-key="RuntimeUserHint">Uma função restrita sem CREATEDB para todas as leituras e escritas; vazio = o utilizador de aprovisionamento.</span> |
| <span class="ci-ui" data-key="RuntimePassword">Palavra-passe de execução</span> | – | Ativado quando é introduzido um utilizador de execução |
| <span class="ci-ui" data-key="TlsMode">Modo SSL/TLS</span> | Exigir | <span class="ci-ui" data-key="TlsModeHint">Exija TLS para servidores acedidos através de uma rede.</span> |
| <span class="ci-ui" data-key="CertificateValidation">Validação de certificados</span> | Autoridade de certificação e nome do anfitrião | Apenas com Exigir |
| <span class="ci-ui" data-key="RootCertificate">Certificado de raiz</span> | Arquivo de certificados fidedignos do sistema operativo | Ficheiros da pasta `certificates` |
| <span class="ci-ui" data-key="ConnectionTimeout">Tempo limite da ligação</span> | 15 s | 1 a 300 s |
| <span class="ci-ui" data-key="MaintenanceDatabase">Base de dados de manutenção</span> | `postgres` | <span class="ci-ui" data-key="MaintenanceDatabaseHint">Utilizada para verificações ao nível do servidor e CREATE DATABASE (normalmente postgres).</span> |

<span class="ci-ui" data-key="TestConnection">Testar ligação</span> executa onze verificações e não altera nada no servidor. <span class="ci-ui" data-key="AllowProvisioningProbe">Autorizar um teste de aprovisionamento</span>
cria adicionalmente uma base de dados temporária `ci_probe_…`, ativa pgvector, utiliza uma tabela (como utilizador de execução)
e volta a removê-la. <span class="ci-ui" data-key="SaveChanges">Guardar alterações</span> (na barra de gravação que aparece após uma alteração) testa primeiro e recusa guardar um utilizador de aprovisionamento sem CREATEDB.
Todas as verificações e mensagens com a respetiva solução: [As verificações da ligação PostgreSQL falham](../troubleshooting/postgresql-connection). A própria
página: [Ligações de base de dados](../administration/database-connections).

Depois, escolha PostgreSQL como predefinição para novos projetos na secção *Novos projetos* da mesma página, ou por projeto no assistente
de projetos (<span class="ci-ui" data-key="KnowledgeDatabase">Base de dados de conhecimento</span>).

## O orçamento de ligações {#the-connection-budget}

Cada processo do ContextIndex (o anfitrião web, cada comando da CLI e cada servidor MCP local) tem os seus próprios pools de ligações:

| Pool | Tamanho predefinido |
|---|---|
| Base de dados de gestão | **Maximum Pool Size de 100** predefinido do Npgsql, salvo se a cadeia de ligação definir outro |
| Bases de dados de projetos | `PostgresMaxOpenDatabases` (14) × (`PostgresMaxPoolSizePerDatabase` (5) + 1 para o proprietário do esquema quando existe um utilizador de execução) = **84** por processo (70 sem um utilizador de execução) |

O PostgreSQL aceita 100 ligações por predefinição (`max_connections`), 3 das quais reservadas a superutilizadores. Vários processos podem exceder
este limite; nesse caso, as novas ligações falham com `sorry, too many clients already`. Ligações de base de dados apresenta o pior caso da sua configuração na
secção *Ligações* (<span class="ci-ui" data-key="DbConnBudgetExceeded">O servidor pode ficar sem ligações</span>), indicando o que alterar:

- defina `Maximum Pool Size=20` (ou semelhante) na cadeia de ligação da base de dados de gestão;
- reduza `ContextIndex:Storage:PostgresMaxPoolSizePerDatabase` ou `ContextIndex:Storage:PostgresMaxOpenDatabases`;
- aumente `max_connections` no servidor (a sobreposição Docker Compose define 200), ou coloque um gestor de pools como o PgBouncer à frente do servidor;
- execute menos processos do ContextIndex ligados ao servidor ao mesmo tempo.

## Atualizações e cópias de segurança {#upgrades-and-backups}

- O ContextIndex **não faz cópias de segurança das bases de dados PostgreSQL**. Faça cópias de segurança com `pg_dump` (ou com as cópias de segurança ou a recuperação para um ponto no tempo
  da sua plataforma): da base de dados de gestão e de cada base de dados de projeto (`ci_…`).
- Por predefinição, o anfitrião web **recusa** atualizar o esquema de uma base de dados PostgreSQL. Faça uma cópia de segurança e, em seguida, execute
  `contextindex migrate --confirm-backup` com a nova versão. Consulte [Atualização](./upgrading#postgresql-direct-installation-or-server).
- A **versão 2 do esquema de conhecimento** (pesquisa por palavras-chave que encontra e ordena os resultados exatamente como o SQLite) também exige esta atualização confirmada:
  `contextindex migrate --confirm-backup`. Este passo apenas adiciona duas colunas; os fragmentos existentes são preenchidos em segundo plano, e
  a pesquisa funciona durante todo o processo. Consulte [Pesquisa por palavras-chave no PostgreSQL](../administration/database#keyword-search-on-postgresql).
- O conjunto de chaves no diretório de dados desencripta as palavras-passe guardadas: faça uma cópia de segurança do mesmo juntamente com os dumps. Consulte
  [Cópia de segurança e restauro](./backup-and-restore#postgresql).

## Páginas relacionadas {#related-pages}

- [O pgvector não está disponível](../troubleshooting/pgvector-not-available)
- [As verificações da ligação PostgreSQL falham](../troubleshooting/postgresql-connection)
- [Docker e Docker Compose](./docker)
- [Ligações de base de dados](../administration/database-connections) e [Base de dados](../administration/database)

---
title: "Atualização"
description: "Atualize o ContextIndex para uma nova versão: a partir da aplicação ou manualmente, a política de migrações, as cópias de segurança, o procedimento para cada tipo de instalação, a transferência de funções do PostgreSQL no Docker, a reversão, as atualizações interrompidas e todas as mensagens de recusa."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Uma atualização substitui o **programa** e mantém os **dados**. A nova versão atualiza o esquema das bases de dados quando necessário,
mas nunca sem uma cópia de segurança: as bases de dados SQLite são copiadas e verificadas automaticamente; as bases de dados PostgreSQL têm de ser copiadas por si
primeiro. Nunca se tenta regressar a uma versão anterior: uma versão mais antiga recusa uma base de dados que uma versão mais recente tenha atualizado.

## Antes de cada atualização {#before-every-upgrade}

1. **Leia as notas de versão** (`CHANGELOG.md` no arquivo, ou **Notas de versão** na navegação da interface) para conhecer os passos manuais.
2. **Veja o que vai mudar:** com a CLI da **nova** versão,

   ```bash
   contextindex migrate status
   ```

   ```text
   ContextIndex <version>
   Management database (Sqlite): upgrade required
     applied migrations: <n>, latest known: <migration>
     pending: <migration>, <migration>
   ```

   O estado é um de `up to date`, `upgrade required`, `new (not initialized)` ou `NEWER than this version` (neste caso, o código de saída é
   2: a base de dados pertence a uma versão mais recente). Quando a base de dados de gestão está atualizada, o comando também apresenta as bases de dados
   de projetos com uma versão antiga do esquema de conhecimento.
3. **Faça uma cópia de segurança**: `contextindex backup` para SQLite; `pg_dump` para PostgreSQL. Consulte [Cópia de segurança e restauro](./backup-and-restore).

## A política de migrações {#the-migration-policy}

Apenas dois processos alteram um esquema: o **anfitrião web** ao iniciar e `contextindex migrate`. Todos os outros comandos e o servidor MCP
local recusam trabalhar com uma base de dados com um esquema antigo.

| Processo | Base de dados nova e vazia | Base de dados existente, esquema mais antigo | Base de dados de uma versão mais recente |
|---|---|---|---|
| Anfitrião web, `AutomaticUpgrade=Safe` (predefinição) | criada | SQLite: atualizada após uma cópia de segurança verificada. PostgreSQL: **recusada** com instruções | recusada |
| Anfitrião web, `AutomaticUpgrade=Always` | criada | atualizada; PostgreSQL sem cópia de segurança pelo ContextIndex (responsabilidade sua, registada) | recusada |
| Anfitrião web, `AutomaticUpgrade=Never` | recusada (execute `migrate`) | recusada (execute `migrate`) | recusada |
| `contextindex migrate` | criada | SQLite: atualizada após uma cópia de segurança verificada (`--skip-backup` para dispensar a cópia). PostgreSQL: requer `--confirm-backup` | recusada |
| Outros comandos da CLI (`index`, `search`, `projects`, `setup-admin`, `models`, `info`, …) | criada | **recusada** | recusada |
| Servidor MCP local (`contextindex mcp`) | **recusada** | **recusada** | recusada |

A chave é `ContextIndex:Database:Migrations:AutomaticUpgrade` (variável de ambiente
`ContextIndex__Database__Migrations__AutomaticUpgrade`). Mais duas chaves da mesma secção: `BackupDirectory` (predefinição:
`<data>/backups`) e `LockTimeoutSeconds` (predefinição: `120`, o tempo que um processo espera enquanto outro altera o esquema).

**Como decorre uma atualização:**

1. É lido o estado do esquema. As migrações desconhecidas desta versão (escritas por uma versão mais recente) impedem a execução de qualquer processo.
2. É adquirido um bloqueio (SQLite: um ficheiro de bloqueio `<database>.schema.lock`; PostgreSQL: um bloqueio consultivo). Os outros processos aguardam.
3. SQLite: é gravada uma cópia consistente da base de dados, do conjunto de chaves e de `database.json` em
   `<backups>/<timestamp>-pre-upgrade-<version>/`, primeiro como `.partial`, sendo depois renomeada após a verificação (verificação de integridade e histórico
   de migrações). **Sem uma cópia de segurança verificada, a atualização não é executada**, incluindo quando não há espaço suficiente no disco; o erro indica quanto espaço
   é necessário.
4. É removido qualquer bloqueio de migração deixado por uma atualização anterior cujo processo tenha sido terminado à força.
5. As migrações são aplicadas, cada uma na sua própria transação, e o resultado é verificado.

As **bases de dados de projetos** seguem as mesmas regras quando são abertas: um esquema de conhecimento mais antigo só é atualizado pelo anfitrião web ou por
`contextindex migrate` (ficheiros SQLite após uma cópia para `<data>/projects/backups/`, bases de dados PostgreSQL apenas com `--confirm-backup` ou
`AutomaticUpgrade=Always`), cada uma numa única transação. Uma base de dados de projeto de uma versão mais recente torna indisponível apenas esse projeto; nunca
é modificada.

### Versão 5 do esquema de conhecimento: relações com projetos ligados {#knowledge-schema-version-5}

A versão 5 do esquema de conhecimento é a atual. Acrescenta a coluna `target_project_id` às relações de cada base de dados de projeto (e das
tabelas de conhecimento partilhadas da base de dados de gestão): os analisadores podem indicar o projeto ligado para o qual uma relação aponta
(API de plugins 1.7, [analisadores](../developer-guide/analyzers#dropped-relations)). A coluna fica vazia nas relações existentes, que não mudam.

As bases de dados de projeto SQLite são atualizadas sem cópia de segurança e as PostgreSQL sem `--confirm-backup`. A base de dados de gestão
recebe uma migração (`KnowledgeSchemaV5`) que segue as [regras habituais](#the-migration-policy).

### Versão 4 do esquema de conhecimento: pesquisas mais rápidas em projetos grandes {#knowledge-schema-version-4}

A versão 4 do esquema de conhecimento acrescenta a cada base de dados de projeto (e às tabelas de conhecimento partilhadas da
base de dados de gestão) os índices de que os projetos grandes precisam para pesquisas rápidas:

- `ix_kn_entities_name_rank` (SQLite e PostgreSQL): as pesquisas de entidades por nome (`find_entities`, a pesquisa de entidades da API,
  da CLI e do chat) fazem a correspondência e a classificação dos candidatos no índice e leem apenas as entidades que devolvem. Num projeto
  com 900 000 entidades, uma pesquisa deixa de ler todas as entidades.
- `ix_kn_chunks_document_hash` (SQLite): uma pesquisa semântica ou híbrida com filtros de documentos (tipos, prefixo de caminho, ramo)
  encontra os fragmentos que passam os filtros sem ler o respetivo texto.
- `ix_kn_entities_name_trgm` (PostgreSQL, onde a extensão `pg_trgm` pode ser criada; é um dos módulos contrib padrão do PostgreSQL): as
  pesquisas de subcadeias em nomes de entidades utilizam um índice de trigramas. Sem a extensão, ou sem permissão para a criar, o passo é
  concluído na mesma e as pesquisas por nome percorrem os nomes como antes.

O passo **apenas acrescenta índices** e não altera dados: as bases de dados SQLite são atualizadas sem cópia de segurança e as bases de
dados de projetos PostgreSQL sem `--confirm-backup` (também com a predefinição `AutomaticUpgrade=Safe`). Os índices são criados uma única
vez, quando a nova versão abre uma base de dados de projeto: segundos em projetos pequenos, cerca de um minuto num projeto com
500 000 fragmentos. Até uma base de dados ser atualizada (o servidor MCP stdio nunca atualiza), as pesquisas funcionam como antes, apenas
mais lentamente.

### Versão 3 do esquema de conhecimento: estatísticas de projetos mais rápidas {#knowledge-schema-version-3}

A versão 3 do esquema de conhecimento acrescenta dois índices a cada base de dados de projeto (e às tabelas de conhecimento
partilhadas da base de dados de gestão), e as estatísticas dos projetos (documentos por tipo com o respetivo tamanho, relações por grau de
certeza) passam a ser lidas destes índices em vez das linhas das tabelas: num projeto com um milhão de relações, a página *Indexação*, a
Vista geral e as listas de projetos deixam de esperar dezenas de segundos por estas contagens.

- O passo **apenas acrescenta índices** e não altera dados: as bases de dados SQLite são atualizadas sem cópia de segurança e as bases de
  dados de projetos PostgreSQL sem `--confirm-backup` (também com a predefinição `AutomaticUpgrade=Safe`).
- Os índices são criados uma única vez, quando a nova versão abre uma base de dados de projeto: segundos em projetos pequenos, cerca de meio
  minuto num projeto com um milhão de relações. Entretanto, as pesquisas e as estatísticas desse projeto aguardam.

### Versão 2 do esquema de conhecimento: pesquisa por palavras-chave no PostgreSQL {#knowledge-schema-version-2}

A versão 2 do esquema de conhecimento altera apenas as bases de dados de projetos **PostgreSQL** (e as tabelas de conhecimento partilhadas de uma
base de dados de gestão PostgreSQL): a pesquisa por palavras-chave passa a dividir o texto em tokens e a ordenar os resultados exatamente como no SQLite (tokens do FTS5 e BM25); consulte
[Pesquisa por palavras-chave no PostgreSQL](../administration/database#keyword-search-on-postgresql).

- O **PostgreSQL** requer a atualização confirmada habitual: faça uma cópia de segurança e, em seguida, execute `contextindex migrate --confirm-backup` (ou
  `AutomaticUpgrade=Always`), conforme descrito [abaixo](#postgresql-direct-installation-or-server). Até lá, o anfitrião web recusa as bases de dados
  mais antigas e a versão anterior continua a funcionar.
- Este passo apenas **adiciona duas colunas**, pelo que é rápido e não mantém um bloqueio prolongado. Depois, o servidor preenche os fragmentos existentes em
  segundo plano, 1 000 por transação, e constrói o novo índice em simultâneo. A pesquisa funciona durante todo o processo: a pesquisa por palavras-chave continua a utilizar a
  coluna anterior até o preenchimento estar concluído. Se o preenchimento for interrompido, é retomado com os fragmentos ainda vazios.
- As bases de dados **SQLite** registam a versão 2 sem qualquer alteração e sem uma cópia de segurança.
- Não é necessária nenhuma extensão além de pgvector.

### Alterações aos analisadores: Tree-sitter {#tree-sitter-re-analysis}

Uma atualização com uma nova versão de um analisador volta a analisar os ficheiros desse analisador na execução seguinte de um projeto (a versão do analisador
faz parte da impressão digital de cada documento); não é necessário fazer nada manualmente, e as chaves das entidades mantêm-se, pelo que as ligações, as pesquisas guardadas e os clientes MCP
continuam a funcionar.

- **Tree-sitter (primeira versão):** os ficheiros TypeScript, JavaScript, Python, Java e Go são analisados com árvores sintáticas, e as suas chamadas são
  adicionadas ao grafo ([Analisadores: Tree-sitter](../developer-guide/analyzers#tree-sitter)). A execução seguinte analisa estes ficheiros mais uma vez
  e constrói o grafo de chamadas de cada pasta de origem; as funções locais que eram incorretamente apresentadas ao nível do ficheiro desaparecem. Nenhum outro ficheiro
  é analisado novamente.
- **Tree-sitter para todas as linguagens** (analisadores `tree-sitter` e `tree-sitter-calls` 1.1.0, analisador estrutural `code` 1.1.0): Rust,
  PHP, Ruby, C, C++, Scala, scripts de shell e os scripts dos componentes Vue e Svelte também são analisados com árvores sintáticas, e
  Haskell (`.hs`) e Julia (`.jl`) são novas linguagens. A execução seguinte de um projeto analisa cada ficheiro de código mais uma vez, incluindo os das
  linguagens cuja análise continua a ser estrutural (Kotlin, Swift, PowerShell, Lua, ...: correções de genéricos aninhados e anotações); os ficheiros de configuração,
  a documentação, C#, SQL e Dart mantêm a sua impressão digital. As declarações encontradas apenas devido a erros nos padrões de linha (dentro de
  cadeias de caracteres, funções locais) desaparecem, e os métodos que os padrões não detetavam passam a aparecer. A revisão 5 das predefinições adiciona `.hs` e `.jl` às extensões de
  código guardadas uma única vez (uma lista guardada por um administrador com esta versão não volta a ser alterada), pelo que a execução seguinte de uma pasta de código também
  indexa os seus ficheiros Haskell e Julia. Os arquivos das versões aumentam cerca de 4 a 5 MB por plataforma devido às nove novas gramáticas.
- **Para manter a análise anterior**, defina `CONTEXTINDEX_TREE_SITTER=0` para o anfitrião web e para a CLI (a execução seguinte volta então a analisar estes
  ficheiros uma vez mais, de forma estrutural). *Administração → Plugins → Linguagens suportadas* apresenta o nível aplicável
  ([Plugins](../administration/plugins#supported-languages)).

## A partir da aplicação {#from-the-application}

Uma instalação direta (um arquivo de versão extraído, como serviço do Windows, serviço systemd, daemon ou agente launchd, ou numa consola) pode
instalar ela própria uma versão mais recente: **Administração → Atualizações**, <span class="ci-ui" data-key="UpdInstButton">Instalar atualização</span> e depois
<span class="ci-ui" data-key="UpdInstRestart">Reiniciar e instalar</span> (ou `contextindex updates install <version>` e `contextindex updates install-restart`).
Segue as mesmas regras do procedimento manual abaixo, de forma automatizada:

| Passo manual | Instalação a partir da aplicação |
|---|---|
| Verificar a transferência | SHA-256 face a `SHA256SUMS.txt` e ao resumo criptográfico do GitHub e, em seguida, um arranque de teste dos dois novos programas nesta máquina. |
| Instalar junto à versão antiga, nunca por cima dela | Extraída para `<folder>.update-<version>` junto à instalação (estrutura de ligação de Linux/macOS: `contextindex-<version>-<rid>` e a ligação `current`). |
| Fazer uma cópia de segurança | A nova versão faz uma cópia de segurança do SQLite (verificada) antes de o atualizar; o PostgreSQL precisa do seu `pg_dump` e da confirmação <span class="ci-ui" data-key="UpdInstConfirmBackup">Fiz uma cópia de segurança de todas as bases de dados PostgreSQL (pg_dump)</span>. |
| Parar, apontar o serviço para a nova pasta, iniciar | Um único reinício: as pastas são trocadas enquanto nenhum processo do ContextIndex está em execução (Windows: um auxiliar PowerShell depois de o processo terminar); o gestor de serviços (código de saída 75) ou o ContextIndex arranca a nova versão. |
| Manter a pasta antiga como caminho de regresso | Mantida como `<folder>.previous-<version>`; **reversão automática** quando a nova versão não arranca, incluindo a base de dados SQLite que atualizou. |

O que é necessário, e o que nunca faz por si próprio: a conta do servidor tem de conseguir criar e mudar o nome de pastas junto à
instalação, e o gestor de serviços tem de reiniciar o processo. A unidade systemd endurecida predefinida mantém `/opt` só de leitura e um serviço do
Windows em `C:\Program Files` não pode escrever aí, pelo que a página explica o que falta e mostra os comandos que um administrador pode
executar, ou os comandos manuais abaixo. O ContextIndex nunca altera permissões nem serviços por si próprio. Detalhes, todos os estados e mensagens:
[Atualizações: Instalar uma atualização](../administration/updates#installing-an-update).

Os contentores nunca são atualizados a partir da aplicação: consulte [Docker](#docker) abaixo.

## Pacotes de instalação (MSI, pkg, deb, rpm) {#installer-packages}

Os ficheiros do programa de uma instalação feita com um pacote de instalação pertencem ao gestor de pacotes. O atualizador da aplicação
não os substitui: **Administração → Atualizações** mostra o comando em vez disso ([Atualizações](../administration/updates)).

**1. Cópia de segurança.** O pacote nunca altera o diretório de dados do serviço, mas uma cópia de segurança é o seu caminho de volta
([Cópia de segurança e restauro](./backup-and-restore)).

**2. Transfira** o pacote da nova versão e verifique-o ([Verificar uma transferência](./verify-download)).

**3. Instale-o** com o mesmo comando da primeira instalação:

```powershell
# Windows (elevated PowerShell)
msiexec /i contextindex-0.9.0-beta.4-win-x64.msi
```

```bash
# macOS
sudo installer -pkg contextindex-0.9.0-beta.4-osx-arm64.pkg -target /
# Debian, Ubuntu
sudo apt install ./contextindex-0.9.0-beta.4-linux-x64.deb
# Fedora, RHEL and compatible
sudo dnf install ./contextindex-0.9.0-beta.4-linux-x64.rpm
```

O instalador substitui o programa e volta a iniciar o serviço (um serviço que tenha parado continua parado no Debian, no Ubuntu e em sistemas RPM). Na
versão do pacote dos sistemas Debian e RPM, uma pré-versão como `0.9.0-beta.4` escreve-se `0.9.0~beta.4`; o pacote do Windows converte-a em `0.9.201`.

**4. Verifique.** O novo anfitrião web atualiza as bases de dados ao arrancar ([a política de migração](#the-migration-policy)); `contextindex migrate status`
mostra antes o estado.

Um pacote mais antigo é uma reversão de versão: o MSI recusa-o, e uma versão mais antiga recusa uma base de dados que uma versão mais recente atualizou
(restaure primeiro a cópia de segurança, veja [Reversão](#rollback)).

## Instalação direta com SQLite {#direct-installation-with-sqlite}

Esta é a instalação local predefinida (Windows, Linux, macOS).

1. **Pare** o ContextIndex: o anfitrião web e qualquer comando `contextindex` ou servidor MCP que utilize o mesmo diretório de dados (feche a sessão do seu
   agente de programação).
2. **Faça uma cópia de segurança** (recomendado; o anfitrião web também faz a sua própria cópia de segurança antes da atualização): `contextindex backup`.
3. **Instale a nova versão ao lado da antiga**: extraia o arquivo para uma nova pasta. Nunca o extraia sobre a instalação
   em execução.
4. **Aponte tudo para a nova pasta**: a tarefa agendada, o serviço Windows (`sc.exe config ContextIndex binPath= …`, consulte
   [Executar como serviço](../administration/running-as-a-service.md#windows-service)), a ligação `current` da unidade systemd ou o agente de lançamento; a entrada em `PATH` ou a ligação simbólica da
   CLI; o comando na configuração do seu cliente MCP. Se utilizar a CLI como uma [ferramenta .NET](../cli/index.md#net-tool), atualize-a para a
   mesma versão a partir dos pacotes da nova versão (transferidos para uma pasta própria):
   `dotnet tool update -g ContextIndex.Cli --version <new version> --source <folder>`. A ferramenta e o anfitrião web têm de ter a mesma versão:
   uma CLI mais antiga ou mais recente recusa a base de dados.
5. **Inicie o novo anfitrião web.** Este faz uma cópia de segurança, verifica e atualiza as bases de dados, e regista essas operações:

   ```text
   info: ContextIndex.Infrastructure.Persistence.SchemaMigrator[0]
         Verified pre-upgrade backup: <data>/backups/<yyyyMMddTHHmmssZ>-pre-upgrade-<version>
   info: ContextIndex.Infrastructure.Persistence.SchemaMigrator[0]
         Applying <n> database migration(s): <migration>, …
   ```

   Ou execute primeiro `contextindex migrate` com a nova CLI e, em seguida, inicie o anfitrião.
6. Mantenha a pasta antiga até ter a certeza; permite-lhe regressar à versão anterior (consulte [Reversão](#rollback)).

No Linux, com a organização da [instalação de servidor](./linux#3-install-as-a-server-systemd-system-service):

```bash
sudo tar -xzf contextindex-<new>-linux-x64.tar.gz -C /opt/contextindex
sudo systemctl stop contextindex
sudo -u contextindex /opt/contextindex/current/cli/contextindex --data /var/lib/contextindex backup
sudo ln -sfn /opt/contextindex/contextindex-<new>-linux-x64 /opt/contextindex/current
sudo systemctl start contextindex
sudo journalctl -u contextindex -f
```

## PostgreSQL: instalação direta ou servidor {#postgresql-direct-installation-or-server}

O ContextIndex não consegue fazer cópias de segurança do PostgreSQL. Por isso, o anfitrião web **não** atualiza uma base de dados PostgreSQL por predefinição; recusa iniciar
e indica o que fazer, enquanto a versão anterior continua a funcionar com a base de dados inalterada.

1. **Pare todos os processos do ContextIndex** que utilizem a base de dados.
2. **Faça uma cópia de segurança** da base de dados de gestão e de cada base de dados de projeto. Os respetivos nomes são apresentados em Administração → Ligações de base de dados
   → Bases de dados de projetos, ou:

   ```bash
   psql -U contextindex -d postgres -Atc "select datname from pg_database where datname like 'ci_%'"
   pg_dump -U contextindex -Fc -f contextindex.dump contextindex
   pg_dump -U contextindex -Fc -f ci_orders_3f2a9c1b07.dump ci_orders_3f2a9c1b07     # once per project database
   ```

   Faça também uma cópia de segurança do conjunto de chaves e de `database.json`: `contextindex backup --management-only` copia ambos e assinala que os dados do PostgreSQL
   não estão incluídos.
3. **Atualize** com a CLI da nova versão:

   ```bash
   contextindex migrate --confirm-backup
   ```

4. **Inicie** o novo anfitrião web.

Nas bases de dados geridas com recuperação para um ponto no tempo, pode definir `ContextIndex__Database__Migrations__AutomaticUpgrade=Always` em vez de executar o passo 3.

### Várias instâncias ou orquestradores {#several-instances-or-orchestrators}

- Execute a migração **uma vez**, como um passo separado antes da implementação dos novos anfitriões web (por exemplo, uma tarefa Kubernetes ou um passo de implementação
  com a nova imagem a executar `contextindex migrate --confirm-backup`), e defina `AutomaticUpgrade=Never` nos anfitriões web.
- Durante uma atualização gradual, as instâncias antigas e novas partilham brevemente a base de dados. Uma versão cuja migração não seja compatível com versões anteriores indica-o
  nas respetivas notas de versão; nesse caso, pare todas as instâncias antigas antes de migrar.
- **Reverter uma imagem não reverte a base de dados.** Restaure a cópia de segurança e, em seguida, inicie a versão antiga.

## Docker {#docker}

A imagem é a versão: atualize obtendo a nova etiqueta (`pull`) e recriando o contentor (os volumes são mantidos). O ContextIndex nunca altera
os ficheiros dentro de um contentor: perder-se-iam quando o contentor fosse recriado, e a imagem antiga voltaria a ser executada sem que se notasse. A página
**Atualizações** mostra estes comandos para a sua versão com um botão de cópia. Nunca recrie o contentor com uma etiqueta **mais antiga** após uma
atualização: a versão mais antiga recusa a base de dados atualizada; restaure primeiro a cópia de segurança feita antes da atualização ([Reversão](#rollback)).

### SQLite (`compose.release.yaml`) {#sqlite-composereleaseyaml}

```bash
docker compose -f compose.release.yaml exec contextindex contextindex backup   # optional manual backup into the data volume
# set CONTEXTINDEX_VERSION in .env to the new version (an explicit version, never "latest")
docker compose -f compose.release.yaml pull
docker compose -f compose.release.yaml up -d                                   # recreates the container; the volumes are kept
docker compose -f compose.release.yaml logs contextindex                       # shows the backup and the applied migrations
```

### PostgreSQL (`compose.release.yaml` + `compose.release.postgres.yaml`) {#postgresql-composereleaseyaml--composereleasepostgresyaml}

```bash
F="-f compose.release.yaml -f compose.release.postgres.yaml"
docker compose $F stop contextindex
# back up every database (the superuser is postgres on volumes created with the current files, contextindex on older ones)
docker compose $F exec -T postgres psql -U postgres -d postgres -Atc "select datname from pg_database where datname = 'contextindex' or datname like 'ci_%'"
docker compose $F exec -T postgres pg_dump -U postgres -Fc contextindex > contextindex-pre-upgrade.dump   # repeat for every ci_* database
# set CONTEXTINDEX_VERSION in .env to the new version
docker compose $F pull
docker compose $F run --rm --entrypoint contextindex contextindex migrate --confirm-backup
docker compose $F up -d
```

Guarde os dumps fora dos volumes Docker.

### Docker sem Compose {#docker-run}

Um contentor iniciado com `docker run` ([Início rápido](./docker#quick-start)) é recriado com a nova etiqueta e as **mesmas** opções de antes (portas, volumes, ambiente); só a etiqueta muda:

```bash
docker pull ghcr.io/context-index/contextindex:<version>
docker exec contextindex contextindex backup                # optional manual backup into the data volume
docker stop contextindex && docker rm contextindex          # the volumes are kept
# start it again with the SAME options as before (ports, volumes, environment), only the tag changes
docker run -d --name contextindex --restart unless-stopped -p 127.0.0.1:5184:8080 \
  -v contextindex-data:/data -v contextindex-models:/data/models --read-only --tmpfs /tmp \
  ghcr.io/context-index/contextindex:<version>
docker logs -f contextindex                                 # shows the backup and the applied migrations
```

### PostgreSQL no Docker: mudar para uma função de aplicação dedicada {#postgresql-in-docker-switch-to-a-dedicated-application-role}

As sobreposições atuais do Compose criam uma **função de aplicação dedicada** quando um volume PostgreSQL é inicializado (consulte
[Docker](./docker#what-the-init-script-creates)): o ContextIndex liga-se como `contextindex` com `CREATEDB`, mas sem direitos de superutilizador,
e o superutilizador `postgres` tem a sua própria palavra-passe (`CONTEXTINDEX_DB_SUPERUSER_PASSWORD`).

Os volumes criados **antes** desta alteração continuam a funcionar, mas neles o ContextIndex continua a ligar-se como o superutilizador `contextindex` (o
superutilizador de inicialização da imagem; o PostgreSQL não lhe pode retirar o direito de superutilizador, e os scripts de inicialização nunca são executados num volume existente). A
verificação <span class="ci-ui" data-key="CheckCreateDatabase">Privilégio de criação de bases de dados</span> da ligação guardada apresenta então
<span class="ci-ui">'contextindex' é um superutilizador (uma função apenas com CREATEDB é suficiente e mais segura).</span> Para mudar um volume destes para uma
função de aplicação separada, por exemplo `contextindex_app`:

```bash
F="-f compose.release.yaml -f compose.release.postgres.yaml"     # from source: F="-f compose.yaml -f compose.postgres.yaml"
docker compose $F stop contextindex
# 1. Back up every database first (pg_dump as above, with -U contextindex).
# 2. The application role (a new, different password) and pgvector in template1, as the existing superuser:
docker compose $F exec -T -e APP_PASSWORD='<new application password>' postgres psql -U contextindex -d postgres -v ON_ERROR_STOP=1 <<'SQL'
\getenv app_password APP_PASSWORD
CREATE ROLE contextindex_app LOGIN CREATEDB NOSUPERUSER NOCREATEROLE NOREPLICATION NOBYPASSRLS PASSWORD :'app_password';
\connect template1
CREATE EXTENSION IF NOT EXISTS vector;
SQL
# 3. Hand the management database and every project database (ci_*) to it, with everything ContextIndex created in them.
#    With a runtime role in the saved PostgreSQL connection add: -v runtime_user=<runtime role>
for db in $(docker compose $F exec -T postgres psql -U contextindex -d postgres -Atc "SELECT datname FROM pg_database WHERE datname = 'contextindex' OR datname LIKE 'ci\_%'"); do
  docker compose $F exec -T postgres psql -U contextindex -d "$db" -v ON_ERROR_STOP=1 -v new_owner=contextindex_app < docker/postgres/transfer-ownership.sql
done
```

Em seguida:

1. Defina em `.env`: `CONTEXTINDEX_DB_USER=contextindex_app`, `CONTEXTINDEX_DB_PASSWORD=<new application password>` e
   `CONTEXTINDEX_DB_SUPERUSER_PASSWORD=<the previous CONTEXTINDEX_DB_PASSWORD>` (o superutilizador `contextindex` mantém a sua palavra-passe; a
   variável só é lida quando um volume é inicializado).
2. Inicie novamente: `docker compose $F up -d`.
3. Edite a ligação PostgreSQL guardada (**Administração → Ligações de base de dados**): <span class="ci-ui" data-key="ProvisioningUser">Utilizador de aprovisionamento</span>
   `contextindex_app` com a nova palavra-passe e, em seguida, <span class="ci-ui" data-key="RetestConnection">Testar novamente a ligação guardada</span>. Todas as verificações são bem-sucedidas, e a
   nota sobre o superutilizador desaparece.
4. Opcionalmente, altere a palavra-passe do superutilizador (`ALTER ROLE contextindex PASSWORD '…'`), uma vez que o ContextIndex a conhecia até agora.

`docker/postgres/transfer-ownership.sql` transfere a base de dados, as suas tabelas, vistas, sequências, funções, tipos e esquemas (excluindo os
objetos de extensões como pgvector) e pode ser executado novamente em segurança.

## Reversão {#rollback}

Uma reversão restaura o estado anterior à atualização; as alterações efetuadas após a atualização perdem-se. A versão antiga recusa uma base de dados
atualizada (<span class="ci-msg">The management database was upgraded by a newer ContextIndex version: …</span>), pelo que é necessário restaurar primeiro a cópia de
segurança.

**SQLite (direto ou Docker):** pare todos os processos e, em seguida, restaure a partir da pasta da cópia de segurança
(`<data>/backups/<timestamp>-pre-upgrade-<version>`):

```bash
contextindex backup verify <backup-folder>          # hashes and SQLite integrity; works with the new or the old version
cp <backup-folder>/management/contextindex.db <data>/contextindex.db
rm -f <data>/contextindex.db-wal <data>/contextindex.db-shm
cp -r <backup-folder>/keys/. <data>/keys/            # only if the key ring changed or was lost
cp <backup-folder>/database.json <data>/             # if present
# project databases from a manual backup: cp <backup-folder>/projects/*.db <data>/projects/ (and remove their -wal/-shm files)
```

As bases de dados de projetos atualizadas posteriormente têm as suas próprias cópias em `<data>/projects/backups/<name>.v<version>.<timestamp>.db`. Em seguida, inicie a
versão antiga (Docker: volte a definir `CONTEXTINDEX_VERSION` para a versão anterior e execute `docker compose up -d`).

**PostgreSQL:** pare todos os processos, restaure os dumps (`pg_restore --clean --if-exists -d contextindex contextindex.dump`, de igual modo para
cada base de dados de projeto), restaure `keys/` e `database.json` se necessário e, em seguida, inicie a versão antiga.

## Atualizações interrompidas {#interrupted-upgrades}

| Interrupção | Estado | O que fazer |
|---|---|---|
| Durante a cópia de segurança | Uma pasta `<name>.partial` na pasta das cópias de segurança; a base de dados está inalterada | Inicie novamente; elimine a pasta `.partial`. |
| Após a cópia de segurança, durante a migração | Cada migração é uma transação: a base de dados está na última migração concluída | Inicie novamente; o bloqueio de migração obsoleto é removido automaticamente e é feita uma nova cópia de segurança. |
| Durante a atualização de uma base de dados de projeto | A transação foi revertida: a versão anterior está intacta | Inicie novamente. |
| O processo foi terminado à força enquanto detinha o bloqueio do esquema | O sistema operativo ou o servidor liberta o bloqueio | Inicie novamente. |

## Mensagens {#messages}

| Mensagem | Quem a apresenta | Solução |
|---|---|---|
| <span class="ci-msg">The PostgreSQL management database needs an upgrade to this ContextIndex version (…; pending migrations: …). ContextIndex cannot back up PostgreSQL itself: back up the database (pg_dump -Fc), then run 'contextindex migrate --confirm-backup' (Docker: docker compose run --rm --entrypoint contextindex contextindex migrate --confirm-backup), or set ContextIndex:Database:Migrations:AutomaticUpgrade=Always if backups are guaranteed otherwise. The previous version keeps working with the unchanged database.</span> | Anfitrião web ao iniciar | [Procedimento para PostgreSQL](#postgresql-direct-installation-or-server) |
| <span class="ci-msg">Pending migrations: …. ContextIndex cannot back up PostgreSQL databases. Back up the management database and the project databases (pg_dump -Fc), then repeat with --confirm-backup.</span> | `contextindex migrate` | Faça uma cópia de segurança e, em seguida, adicione `--confirm-backup`. |
| <span class="ci-msg">The database schema is older than this ContextIndex version (…; pending migrations: …). Ordinary commands never upgrade an existing database: run 'contextindex migrate' (or start the web host) first.</span> | Outros comandos da CLI | Execute `contextindex migrate` ou inicie o anfitrião web uma vez. |
| <span class="ci-msg">The database schema is older than this ContextIndex version (…; pending migrations: …). The stdio MCP server never upgrades databases: start the web host or run 'contextindex migrate'.</span> | Servidor MCP local | Normalmente: o agente continua a iniciar a **nova** CLI enquanto o anfitrião web da versão antiga está em execução, ou vice-versa. Inicie o novo anfitrião web uma vez. |
| <span class="ci-msg">ContextIndex is not initialized in this data directory/database. Start the web host once or run 'contextindex migrate'; the stdio MCP server never creates or changes a database.</span> | Servidor MCP local | O servidor MCP utiliza um diretório de dados diferente do anfitrião web (defina `ContextIndex__DataDirectory` na configuração MCP), ou o ContextIndex nunca foi iniciado. |
| <span class="ci-msg">The database schema needs an upgrade (pending migrations: …), and automatic migrations are disabled (ContextIndex:Database:Migrations:AutomaticUpgrade=Never). Run 'contextindex migrate' first.</span> | Anfitrião web com `AutomaticUpgrade=Never` | Execute `contextindex migrate`. |
| <span class="ci-msg">The management database was upgraded by a newer ContextIndex version: it contains migrations this version (…) does not know (…). Downgrading is not supported. Install the newer version again, or restore the backup made before the upgrade (see docs/UPGRADING.md, 'Rollback').</span> | Todos os processos de uma versão mais antiga | Utilize a versão mais recente ou [reverta](#rollback). |
| <span class="ci-msg">The configured database contains tables but no ContextIndex migration history. Use an empty database or the database of a ContextIndex installation.</span> | Todos os processos | A ligação aponta para uma base de dados de outra aplicação. Utilize uma base de dados vazia. |
| `error: project '…' (…): …` e `… project database(s) could not be checked or upgraded; the projects stay unavailable until this is fixed.` | `contextindex migrate` | Falha nas bases de dados dos projetos indicados (inacessíveis, mais recentes, inválidas): consulte a mensagem de cada uma. |

## Notas de versão da alteração do ambiente de execução {#release-notes-of-the-runtime-change}

O ContextIndex é executado em **.NET 11** (anteriormente era executado em .NET 10). Os arquivos das versões incluem o ambiente de execução, pelo que nada muda na sua
máquina. A imagem de contentor passou do Ubuntu 24.04 para o Ubuntu 26.04 (`mcr.microsoft.com/dotnet/aspnet:11.0`) e continua a ser executada com o UID
1654 na porta 8080 com `/data`; os volumes e os ficheiros `.env` não precisam de alterações. As compilações a partir do código-fonte requerem o SDK do .NET 11.

## Páginas relacionadas {#related-pages}

- [Cópia de segurança e restauro](./backup-and-restore)
- [contextindex migrate](../cli/migrate) e [contextindex backup](../cli/backup)
- [Atualizações](../administration/updates): a verificação de atualizações na interface

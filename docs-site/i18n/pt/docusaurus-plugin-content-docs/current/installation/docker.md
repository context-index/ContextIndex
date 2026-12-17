---
title: "Docker e Docker Compose"
description: "Execute o ContextIndex num contentor: a imagem, os ficheiros Compose para SQLite e PostgreSQL com pgvector, todas as variáveis .env, a função dedicada do PostgreSQL, portas, volumes, origens, modelos, cópias de segurança e problemas."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

A imagem do contentor executa o anfitrião web (interface, API, MCP remoto, indexação em segundo plano) e contém a CLI. O repositório tem quatro
ficheiros Compose:

| Ficheiro | Utilização |
|---|---|
| `compose.release.yaml` | Uma imagem **publicada** com uma versão explícita, SQLite e segurança reforçada (sistema de ficheiros raiz só de leitura, sem capacidades). Para utilização diária. |
| `compose.release.postgres.yaml` | Sobreposição para `compose.release.yaml`: PostgreSQL com pgvector, com uma função dedicada à aplicação. |
| `compose.yaml` | A imagem **compilada a partir do código-fonte** (`docker/Dockerfile`), SQLite. Para desenvolvimento e testes. |
| `compose.postgres.yaml` | Sobreposição para `compose.yaml`: PostgreSQL com pgvector. |

As sobreposições do PostgreSQL montam o script de inicialização `docker/postgres/initdb/10-contextindex.sh` do repositório: mantenha a pasta `docker/`
junto dos ficheiros Compose.
O arquivo `contextindex-<version>-docker.zip` da versão contém estes ficheiros no local certo, juntamente com os
[ficheiros de arranque](#start-file); um clone do repositório na tag da versão também serve.

## A forma mais simples: um ficheiro de arranque (PostgreSQL) {#start-file}

Precisa do Docker: Docker Desktop no Windows e no macOS, ou Docker Engine com o plugin Compose 2.17 ou mais recente no Linux.
Transfira `contextindex-<version>-docker.zip` da versão, extraia-o e execute o ficheiro de arranque na pasta extraída.

Windows (PowerShell):

```powershell
powershell -ExecutionPolicy Bypass -File .\start-contextindex.ps1
```

Linux e macOS:

```bash
sh start-contextindex.sh
```

O ficheiro de arranque:

1. escreve `.env` com a versão da transferência e palavras-passe aleatórias da base de dados, legível apenas pelo seu utilizador; nunca as mostra;
2. transfere as imagens e inicia o ContextIndex com PostgreSQL (`compose.release.yaml` com `compose.release.postgres.yaml`);
3. aguarda até o ContextIndex responder, abre **http://127.0.0.1:5184** e mostra os comandos para o
   [token de configuração](../getting-started/first-run-setup#the-setup-token) e para parar.

Pode executá-lo novamente em qualquer altura: mantém o `.env` e os seus dados. As palavras-passe do `.env` abrem a sua base de
dados: sem esse ficheiro, o ficheiro de arranque para em vez de criar novas. Se a porta 5184 estiver ocupada, defina
`CONTEXTINDEX_PORT` no `.env` e execute-o novamente. Para atualizar, copie o `.env` para a pasta da nova transferência e siga
[Atualização](./upgrading#docker).

O PostgreSQL guarda a base de dados de gestão do ContextIndex e, numa instalação feita com o ficheiro de arranque, as bases
de dados dos seus projetos: cada projeto novo recebe a sua própria base de dados, sem mais nenhum passo. No primeiro arranque, o
servidor incluído é guardado em **Administração → Ligações de base de dados** (a função `contextindex` cria as bases de dados;
`contextindex_runtime`, que não pode criar nenhuma, lê-as e escreve nelas) e passa a ser a predefinição dos projetos novos. Altere-a
aí quando quiser: um arranque posterior não substitui a sua escolha e os projetos existentes ficam onde estão. Uma pasta cujo `.env`
tenha sido escrito por si não é alterada; consulte
[Bases de dados de projetos no PostgreSQL](#project-databases-on-postgresql).

## Início rápido {#quick-start}

Para experimentar o ContextIndex, basta um único `docker run`. Transfira a imagem da versão atual (`linux/amd64` e `linux/arm64`):

```bash
docker pull ghcr.io/context-index/contextindex:0.9.0-beta.4
```

Inicie-a com um volume com nome para os dados e uma das suas pastas, só de leitura, em `/sources`:

```bash
docker run -d --name contextindex --restart unless-stopped \
  -p 127.0.0.1:5184:8080 \
  -v contextindex-data:/data \
  -v /home/me/src/shop:/sources/shop:ro \
  ghcr.io/context-index/contextindex:0.9.0-beta.4
```

No PowerShell, termine as linhas com um acento grave (`` ` ``) em vez de `\` e indique a pasta do anfitrião como `C:\src\shop`.

Leia no registo o token de configuração de utilização única, abra **http://127.0.0.1:5184** e introduza-o na configuração inicial:

```bash
docker logs contextindex     # ContextIndex has no users yet. First-run setup token: XXXXX-XXXXX-XXXXX-XXXXX (valid until …)
```

O token é válido durante 30 minutos; `docker exec contextindex contextindex setup-token --new` emite um novo (consulte [O token de configuração](../getting-started/first-run-setup#the-setup-token)). No ContextIndex, registe a pasta pelo seu caminho no contentor (`/sources/shop`). `docker ps` mostra o contentor como `healthy` assim que este responde.

Para a utilização diária, use [`compose.release.yaml`](#sqlite-composereleaseyaml): fixa a versão em `.env`, guarda os modelos num volume próprio e reforça a segurança do contentor (sistema de ficheiros raiz só de leitura, sem capacidades). O Compose cria os seus próprios volumes e, por isso, começa uma instalação nova; remova primeiro o contentor do início rápido (`docker rm -f contextindex`), pois ambos usam a porta 5184.

## A imagem {#the-image}

| Propriedade | Valor |
|---|---|
| Nome | `ghcr.io/context-index/contextindex`, tags `X.Y.Z` (e `X.Y` e `latest` para a versão estável mais recente; os ficheiros Compose nunca usam `latest`), `X.Y.Z-beta.N` para uma pré-versão, por exemplo `0.9.0-beta.4` |
| Plataformas | `linux/amd64`, `linux/arm64` |
| Base | `mcr.microsoft.com/dotnet/aspnet:11.0` (Ubuntu 26.04), fixada por digest |
| Utilizador | o utilizador sem privilégios de root `app` (UID 1654) |
| Porta | `8080` no contentor (`ASPNETCORE_URLS=http://+:8080`) |
| Dados | o volume `/data` (`ContextIndex__DataDirectory=/data`) |
| Modo | `ContextIndex__DeploymentMode=Local` |
| Pacotes | `git`, `curl` (verificação de estado), `libgomp1` (chat de IA local), `libvulkan1` e `mesa-vulkan-drivers` (Vulkan para GPUs) |
| Verificação de estado | `curl -fsS http://localhost:8080/api/v1/health` a cada 30 s (os ficheiros Compose verificam `/health`) |
| CLI | `contextindex` (`/usr/local/bin/contextindex`), com o mesmo diretório de dados |

Por predefinição, os embeddings e o chat local usam a CPU no contentor. Para uma GPU física AMD ou Intel, selecione o perfil `gpu-vulkan`. Para NVIDIA, use `gpu-nvidia` com o NVIDIA Container Toolkit e um controlador ICD Vulkan.

Por predefinição, o NVIDIA Container Toolkit usa `compute,utility`. Assim, o `nvidia-smi` pode detetar a GPU mesmo que faltem o controlador Vulkan da NVIDIA e o respetivo manifesto (ICD). A conversa local e os embeddings com WebGPU precisam desse controlador. Ao criar o contentor, acrescenta `--gpus all -e NVIDIA_DRIVER_CAPABILITIES=compute,utility,graphics` a `docker run`. No Kaggle ou num cluster Kubernetes que imponha estas capacidades, usa o pacote de aceleração NVIDIA (CUDA) quando estiver disponível.

Verifique uma imagem publicada antes de a utilizar (opcional):

```bash
gh attestation verify oci://ghcr.io/context-index/contextindex:<version> --repo context-index/ContextIndex
cosign verify ghcr.io/context-index/contextindex@sha256:<digest> \
  --certificate-identity-regexp '^https://github.com/context-index/ContextIndex/' \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
```

## SQLite: `compose.release.yaml` {#sqlite-composereleaseyaml}

### 1. O ficheiro `.env` {#1-the-env-file}

Crie o ficheiro `.env` junto dos ficheiros Compose. Nunca o inclua num commit.

```bash title=".env"
CONTEXTINDEX_IMAGE=ghcr.io/context-index/contextindex
CONTEXTINDEX_VERSION=<version>
# CONTEXTINDEX_PORT=5184
```

### 2. Monte as suas origens {#2-mount-your-sources}

Edite os `volumes` do serviço `contextindex` e monte todas as pastas que pretende indexar **só de leitura** em `/sources`:

```yaml
    volumes:
      - contextindex-data:/data
      - contextindex-models:/data/models
      - /home/me/src/shop:/sources/shop:ro
      - /home/me/docs:/sources/docs:ro
```

No ContextIndex, registe depois os **caminhos do contentor** (`/sources/shop`), em vez dos caminhos do anfitrião.

### 3. Inicie {#3-start}

```bash
docker compose -f compose.release.yaml up -d
docker compose -f compose.release.yaml logs contextindex        # the one-time setup token
```

Abra **http://127.0.0.1:5184**. Os pedidos chegam ao contentor através do mapeamento de portas do Docker, pelo que nunca são considerados locais: a
configuração inicial pede o token de configuração, como acontece em todas as configurações iniciais. Copie-o do painel emoldurado ou da linha de registo
`ContextIndex has no users yet. First-run setup token: XXXXX-XXXXX-XXXXX-XXXXX (valid until …)`. É válido durante 30 minutos; para obter um novo
token: <span class="ci-ui" data-key="SetupTokenRequest">Pedir um novo token</span> na página de configuração, ou
`docker compose -f compose.release.yaml exec contextindex contextindex setup-token --new` (o token anterior deixa de funcionar). Consulte
[O token de configuração](../getting-started/first-run-setup#the-setup-token).

Em alternativa, crie o administrador no contentor, sem o navegador:

```bash
docker compose -f compose.release.yaml exec contextindex contextindex setup-admin admin
```

### 4. Transfira o modelo de embedding {#4-download-the-embedding-model}

Na interface (IA → Modelos e embeddings), ou:

```bash
docker compose -f compose.release.yaml exec contextindex contextindex models download
```

Os modelos são guardados num volume próprio, `contextindex-models`, pelo que são preservados quando o volume de dados é reposto e nas atualizações.

### O que o ficheiro de versão define {#what-the-release-file-sets}

| Definição | Valor | Motivo |
|---|---|---|
| `ports` | `127.0.0.1:${CONTEXTINDEX_PORT:-5184}:8080` | Publicado apenas na interface de loopback do anfitrião. |
| `volumes` | `contextindex-data:/data`, `contextindex-models:/data/models` | Os dados e os modelos são preservados. |
| `read_only: true`, `tmpfs: /tmp` | | O sistema de ficheiros raiz é só de leitura; as escritas são feitas em `/data` e `/tmp`. |
| `security_opt: no-new-privileges:true`, `cap_drop: ALL` | | Sem elevação de privilégios nem capacidades do Linux. |
| `restart: unless-stopped`, `stop_grace_period: 30s` | | Reinicia após uma falha ou um reinício do sistema; 30 s para terminar corretamente. |
| Verificação de estado | `/health`, intervalo de 30 s, período de arranque de 60 s | |

:::danger[Portas: nunca publique em todas as interfaces por acidente]

Dentro do contentor, o servidor escuta em todas as interfaces do contentor (necessário para a publicação de portas). O que o **anfitrião**
expõe é determinado pelo mapeamento de portas: `docker run -p 8080:8080 …` publica o ContextIndex em **todas** as interfaces do anfitrião, e
as regras da própria firewall do Docker contornam as firewalls do anfitrião, como `ufw`. Associe sempre à interface de loopback (`-p 127.0.0.1:5184:8080`), como fazem os ficheiros
Compose, e coloque um proxy inverso com HTTPS à frente para utilização em equipa.

:::

## PostgreSQL: `compose.release.postgres.yaml` {#postgresql-composereleasepostgresyaml}

A sobreposição adiciona um serviço `postgres` (a imagem oficial `pgvector/pgvector`, versão `0.8.7-pg17`, fixada por digest) e configura
a base de dados de gestão do ContextIndex para o utilizar.

### O ficheiro `.env` {#the-env-file}

```bash title=".env"
CONTEXTINDEX_IMAGE=ghcr.io/context-index/contextindex
CONTEXTINDEX_VERSION=<version>
CONTEXTINDEX_DB_PASSWORD=<random password of the application role>
CONTEXTINDEX_DB_SUPERUSER_PASSWORD=<a different random password of the superuser postgres>
```

Gere as palavras-passe, por exemplo com `openssl rand -hex 24`. Ambas são obrigatórias: o Compose recusa-se a arrancar sem elas
(`Set CONTEXTINDEX_DB_PASSWORD in .env`, `Set CONTEXTINDEX_DB_SUPERUSER_PASSWORD in .env`).

| Variável | Predefinição | Significado |
|---|---|---|
| `CONTEXTINDEX_IMAGE` | – (obrigatória) | Nome da imagem, por exemplo `ghcr.io/context-index/contextindex` |
| `CONTEXTINDEX_VERSION` | – (obrigatória) | Uma versão explícita, nunca `latest` |
| `CONTEXTINDEX_PORT` | `5184` | A porta na interface de loopback do anfitrião |
| `CONTEXTINDEX_DB_PASSWORD` | – (obrigatória) | Palavra-passe da **função da aplicação** com a qual o ContextIndex estabelece ligação |
| `CONTEXTINDEX_DB_SUPERUSER_PASSWORD` | – (obrigatória) | Palavra-passe do superutilizador `postgres`, apenas para administração (`psql`, `pg_dump`); o ContextIndex nunca a utiliza |
| `CONTEXTINDEX_DB_USER` | `contextindex` | Nome da função da aplicação |
| `CONTEXTINDEX_DB_RUNTIME_USER`, `CONTEXTINDEX_DB_RUNTIME_PASSWORD` | `contextindex_runtime`, sem palavra-passe (o [ficheiro de arranque](#start-file) gera uma) | Uma função de execução opcional sem CREATEDB, criada quando a palavra-passe está definida (ver abaixo) |
| `CONTEXTINDEX_PROJECTS_ON_POSTGRES` | `false` (o [ficheiro de arranque](#start-file) escreve `true`) | `true`: no primeiro arranque, o servidor incluído passa a ser a base de dados predefinida dos projetos novos |

### Inicie {#start}

```bash
F="-f compose.release.yaml -f compose.release.postgres.yaml"
docker compose $F up -d
docker compose $F logs contextindex          # the setup token
```

O ContextIndex aguarda até que o PostgreSQL esteja operacional. A configuração inicial apresenta o passo da base de dados só de leitura:
<span class="ci-msg">A base de dados é definida pela configuração (appsettings ou variáveis de ambiente): PostgreSQL + pgvector.</span>
(consulte [Configuração inicial](../getting-started/first-run-setup#when-the-database-is-set-by-configuration)).

### O que o script de inicialização cria {#what-the-init-script-creates}

O script `docker/postgres/initdb/10-contextindex.sh` é executado **uma vez**, como superutilizador, quando o PostgreSQL inicializa um volume **vazio**:

1. a função da aplicação `contextindex` (ou `CONTEXTINDEX_DB_USER`): `LOGIN CREATEDB`, **sem** privilégios de superutilizador, sem `CREATEROLE`, sem
   replicação, sem `BYPASSRLS`, com `CONTEXTINDEX_DB_PASSWORD`;
2. pgvector em `template1`, para que todas as bases de dados de projetos criadas posteriormente o incluam;
3. a base de dados de gestão `contextindex`, pertencente à função da aplicação, com pgvector;
4. com `CONTEXTINDEX_DB_RUNTIME_PASSWORD`: uma função de execução (`contextindex_runtime` ou `CONTEXTINDEX_DB_RUNTIME_USER`), apenas com `LOGIN`.

O script recusa-se a executar quando a função da aplicação é igual ao superutilizador, quando ambas as palavras-passe são iguais ou quando um nome não é composto
por `a-z`, `0-9` e `_` (no máximo 63 caracteres, sem começar por um algarismo). As palavras-passe também podem ser fornecidas como ficheiros
(`CONTEXTINDEX_DB_PASSWORD_FILE`, segredos do Docker). Alterar as variáveis posteriormente não altera nada: o script nunca volta a ser executado num
volume existente.

:::info[Volumes criados antes da função dedicada]

Os volumes criados com ficheiros Compose anteriores não têm uma função da aplicação: nesses volumes, o ContextIndex estabelece ligação como superutilizador `contextindex`.
Continuam a funcionar. Para os passar para uma função da aplicação separada, siga
[Atualização → PostgreSQL no Docker: mudar para uma função de aplicação dedicada](./upgrading#postgresql-in-docker-switch-to-a-dedicated-application-role).

:::

### Bases de dados de projetos no PostgreSQL {#project-databases-on-postgresql}

Numa instalação nova feita com o [ficheiro de arranque](#start-file), isto já está feito.

A sobreposição define apenas a base de dados de **gestão**. Os novos projetos recebem bases de dados SQLite em `/data` até guardar o servidor PostgreSQL
em **Administração → Ligações de base de dados**:

| Campo | Valor |
|---|---|
| <span class="ci-ui" data-key="HostOrIp">Nome do anfitrião ou endereço IP</span> | `postgres` (o nome do serviço na rede Compose) |
| <span class="ci-ui" data-key="Port">Porta</span> | `5432` |
| <span class="ci-ui" data-key="ProvisioningUser">Utilizador de aprovisionamento</span> | `contextindex` (a função da aplicação) |
| <span class="ci-ui" data-key="Password">Palavra-passe</span> | `CONTEXTINDEX_DB_PASSWORD` |
| <span class="ci-ui" data-key="RuntimeUser">Utilizador de execução (recomendado)</span> | `contextindex_runtime` se o criou; caso contrário, vazio |
| <span class="ci-ui" data-key="TlsMode">Modo SSL/TLS</span> | <span class="ci-ui" data-key="TlsDisable">Desativar (sem encriptação)</span>: o tráfego permanece dentro da rede Compose |
| <span class="ci-ui" data-key="MaintenanceDatabase">Base de dados de manutenção</span> | `postgres` |

Selecione <span class="ci-ui" data-key="ObsTestConnection">Testar ligação</span>: todas as verificações devem apresentar <span class="ci-ui" data-key="CheckVerified">Verificado</span> (TLS apresenta
<span class="ci-ui" data-key="CheckUnknown">Desconhecido – não testado</span> com TLS desativado). Depois, escolha PostgreSQL como predefinição para novos projetos na mesma
página. Consulte [PostgreSQL com pgvector](./postgresql) e [As verificações da ligação PostgreSQL falham](../troubleshooting/postgresql-connection).

A porta do PostgreSQL não é publicada no anfitrião. Administre o servidor através do contentor:

```bash
docker compose $F exec postgres psql -U postgres -d contextindex
```

## A partir do código-fonte: `compose.yaml` {#from-source-composeyaml}

```bash
docker compose up --build -d                                              # SQLite
docker compose -f compose.yaml -f compose.postgres.yaml up --build -d     # PostgreSQL (the same .env variables for the database)
docker compose logs contextindex                                          # the setup token
```

O ficheiro `compose.yaml` compila `docker/Dockerfile` para a imagem `contextindex:local` e publica-a em `127.0.0.1:5184`. Não tem
opções de reforço de segurança nem um volume separado para modelos; utilize-o para desenvolvimento e testes.

## Origens e Git {#sources-and-git}

- Monte as origens **só de leitura** (`:ro`) e registe os caminhos do contentor (`/sources/...`).
- O Git recusa repositórios cujos ficheiros pertencem a um utilizador diferente do utilizador do contentor (UID 1654), «dubious ownership». Nesse caso, uma
  pasta da árvore de trabalho é lida como ficheiros simples (sem branches, commits ou indicadores de alterações sem commit). Execute o contentor com o
  UID do proprietário (`user: "1000:1000"` no serviço) ou, **apenas para repositórios fidedignos**, adicione
  `CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES: "true"` ao `environment` do serviço. A imagem não o define.
- O modo Monitorizar precisa de eventos do sistema de ficheiros do anfitrião. No Docker Desktop (Windows, macOS), os bind mounts podem não os fornecer de forma fiável; utilize
  aí o modo *Intervalo*.

## Configuração {#configuration}

As chaves de configuração são variáveis de ambiente do serviço `contextindex`, com `__` como separador:

```yaml
    environment:
      ContextIndex__DeploymentMode: Local
      ContextIndex__Chat__Allowed: "false"          # example: remove the AI chat
```

A CLI no contentor (`docker compose exec contextindex contextindex …`) tem acesso às mesmas variáveis. Para nomes de anfitrião diferentes de
`localhost` e `127.0.0.1` no modo Local, defina `AllowedHosts`. Um servidor de equipa é executado no modo Central atrás de um proxy inverso: consulte
[Modos de implementação](../administration/deployment-modes).

### Catálogo de plugins {#plugin-catalog}

Na imagem oficial (`DOTNET_RUNNING_IN_CONTAINER=true`) o endereço do catálogo de plugins assinado vem apenas da configuração: defina `ContextIndex__Plugins__Catalog__Url` (https). Aí os administradores não podem definir nem alterar o endereço na interface, na API ou na CLI (`409`, código de problema `plugin-catalog-locked`); ativar ou desativar o catálogo continua permitido, a menos que `ContextIndex__Plugins__Catalog__Enabled` também o defina. Os endereços http locais para desenvolvimento nunca são aceites no contentor. Consulte [Plugins](../administration/plugins#plugin-catalog-by-configuration).

```yaml
    environment:
      ContextIndex__Plugins__Catalog__Url: https://plugins.example.org/index.json
      ContextIndex__Plugins__Catalog__Enabled: "true"
```

## Atualizações de versão, cópias de segurança e atualizações {#upgrades-backups-and-updates}

- **Atualização de versão:** defina `CONTEXTINDEX_VERSION` para a nova versão, `pull`, `up -d`. No arranque, é criada uma cópia de segurança do SQLite e este é atualizado;
  o PostgreSQL precisa primeiro de um `pg_dump` e de `contextindex migrate --confirm-backup`. Consulte [Atualização](./upgrading#docker).
- **Cópia de segurança:** `docker compose -f compose.release.yaml exec contextindex contextindex backup` grava uma cópia de segurança verificada em
  `/data/backups`; copie-a para fora do contentor com `docker compose -f compose.release.yaml cp contextindex:/data/backups ./backups`. Consulte
  [Cópia de segurança e restauro](./backup-and-restore#docker).
- **Administração → Atualizações** apresenta novas versões, mas não as pode transferir num contentor (deteta o contentor); a atualização é
  sempre feita por si com os comandos acima. O ContextIndex não tem acesso ao socket do Docker.

## Resolução de problemas {#troubleshooting}

| Sintoma | Causa | Solução |
|---|---|---|
| `Set CONTEXTINDEX_IMAGE in .env (e.g. ghcr.io/<owner>/contextindex)` ou `Set CONTEXTINDEX_VERSION in .env to an explicit release version` | A variável está em falta em `.env`. | Adicione-a; o ficheiro tem de estar junto dos ficheiros Compose (ou utilize `--env-file`). |
| <span class="ci-msg" data-key="SetupTokenInvalid">O token de configuração é inválido.</span> | O token foi substituído por outro mais recente ou foi introduzido incorretamente. | Copie o token mais recente do registo ou emita um: `docker compose $F exec contextindex contextindex setup-token --new`. |
| <span class="ci-msg" data-key="SetupTokenExpired">O token de configuração expirou. Peça um novo e introduza-o.</span> | O token tem mais de 30 minutos. | <span class="ci-ui" data-key="SetupTokenRequest">Pedir um novo token</span> na página de configuração e copie-o do registo. |
| O teste de ligação da configuração falha com `localhost` ou `127.0.0.1` como anfitrião | Dentro do contentor, `localhost` é o próprio contentor do ContextIndex, não o PostgreSQL. | PostgreSQL no mesmo projeto do Compose: introduza o nome do respetivo serviço, `postgres`. PostgreSQL na máquina anfitriã: introduza `host.docker.internal`; no Linux, adicione também `extra_hosts: ["host.docker.internal:host-gateway"]` ao serviço `contextindex` (`docker run`: `--add-host=host.docker.internal:host-gateway`). ContextIndex instalado diretamente na máquina (msi, pkg, deb, rpm, arquivo): `localhost` está correto. Consulte [Configuração inicial → Que anfitrião?](../getting-started/first-run-setup#which-host-docker-and-localhost). |
| `contextindex init: CONTEXTINDEX_DB_PASSWORD must differ from the superuser password` no registo de `postgres` | As duas palavras-passe são iguais. | Escolha duas palavras-passe diferentes, remova o volume (`docker volume rm <project>_contextindex-postgres`, apenas se for novo e estiver vazio) e inicie novamente. |
| O ContextIndex aguarda por `postgres` indefinidamente | O script de inicialização falhou, pelo que a verificação de estado nunca é bem-sucedida. | `docker compose $F logs postgres`; corrija as variáveis; uma inicialização falhada deixa um volume incompleto, remova-o. |
| Alterar `CONTEXTINDEX_DB_PASSWORD` impede o acesso do ContextIndex | A palavra-passe da função foi definida uma única vez na inicialização. | Altere-a também no PostgreSQL: `ALTER ROLE contextindex PASSWORD '…'` (como `postgres`), depois reinicie. |
| Uma pasta montada não é indexada | Não está montada, o caminho do contentor está incorreto ou não há permissão de leitura para o UID 1654. | Verifique os `volumes`, registe `/sources/...` e verifique as permissões. |
| Faltam informações do Git num repositório | Verificação de propriedade do Git. | Consulte [Origens e Git](#sources-and-git). |
| *400 Bad Request* | Acedeu através de outro nome de anfitrião no modo Local. | Utilize `http://127.0.0.1:5184` ou defina `AllowedHosts`. |

Mais: [Resolução de problemas](../troubleshooting/).

## Páginas relacionadas {#related-pages}

- [Configuração inicial](../getting-started/first-run-setup)
- [PostgreSQL com pgvector](./postgresql)
- [Atualização](./upgrading), [Cópia de segurança e restauro](./backup-and-restore), [Desinstalar](./uninstall)

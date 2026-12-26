---
title: "Referência da CLI"
description: "O comando contextindex: de onde vem, como encontra o diretório de dados e a base de dados, as suas opções, a saída e os códigos de saída."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

`contextindex` é a ferramenta de linha de comandos do ContextIndex. Tudo o que um administrador ou um utilizador pode fazer na interface web também pode ser feito
com ela: projetos e respetivas pastas, execuções de indexação, pesquisa e as vistas de conhecimento, utilizadores, permissões e chaves de API, modelos de embedding e
de chat com o respetivo hardware, monitorização, registos, o registo de auditoria, definições, notificações, atualizações e plugins. Executa também o servidor
MCP local para agentes de programação, cria o primeiro administrador, recupera contas, migra as bases de dados e cria cópias de segurança verificadas.

Funciona em dois modos:

- **Modo local** (a predefinição): no próprio processo, **diretamente sobre o diretório de dados e a base de dados**. Não precisa de servidor, de chave de API nem
  de início de sessão: quem a puder executar com acesso ao diretório de dados atua como administrador local. Uma aplicação web que esteja em execução ao mesmo tempo
  sobre o mesmo diretório de dados vê as alterações (consulta [Executar em paralelo com a aplicação web](#running-next-to-the-web-app)).
- **Modo remoto**: com `--server <url>` (ou `CONTEXTINDEX_SERVER`), o comando chama a HTTP API de um servidor em execução com uma chave de API
  ([Modo remoto](./remote-mode.md)). Os comandos que alteram o que um servidor em execução mantém em memória (dispositivos, modelos carregados, execuções de indexação,
  registos, a política de início de sessão, canais de notificação, monitorização) só funcionam desta forma.

Todos os comandos estão listados, com as respetivas opções, modo, endpoint e entradas de auditoria, na [referência de comandos](./reference.mdx), gerada a partir
da própria ferramenta.

## Comandos {#commands}

Os comandos têm a forma `contextindex <noun> <verb> [arguments] [options]`. Os grupos (todos os comandos: [referência de comandos](./reference.mdx)):

| Grupo | O que abrange | Modo | Página |
|---|---|---|---|
| `mcp` | O servidor MCP local, só de leitura, em stdin/stdout para agentes de programação | local | [contextindex mcp](./mcp.md) |
| `index`, `indexing status`, `runs …` | Indexa projetos (neste processo, ou coloca execuções em fila no servidor); estado das execuções com progresso em direto, registo, diagnóstico, cancelamento, nova tentativa | ambos / remoto | [contextindex index](./index-command.md) |
| `search`, `documents …`, `entities …`, `tables show`, `graph …`, `reports …` | Pesquisa e as vistas de conhecimento | ambos / remoto | [contextindex search](./search.md) |
| `projects …` | Cria, mostra, atualiza, ativa, desativa e remove projetos; pastas, regras de ficheiros, ligações, Git, estrutura, modelo de embedding, base de dados | ambos / remoto | [contextindex projects](./projects.md) |
| `api-keys …` | Cria (utilizador, âmbitos, expiração), lista e revoga chaves de API | ambos | [Modo remoto](./remote-mode.md#api-keys) |
| `users …`, `permissions …`, `sign-in …`, `oauth-clients …` | Utilizadores, permissões de projeto, a política de início de sessão, clientes OAuth; `setup-admin`, `reset-password`, `unlock`, `reset-sign-in-methods` | ambos / remoto | [Utilizadores](./users.md) |
| `account …`, `alerts …` | As tuas próprias notificações, idioma e utilização; o sino de notificações | remoto | [referência de comandos](./reference.mdx#account) |
| `models …`, `embedding …` | Modelos de embedding (catálogo e Hugging Face), perfis, hardware (dispositivos, fixação, descarregamento por inatividade, carregar e descarregar), DirectML | ambos / remoto | [contextindex models](./models.md) |
| `chat …` | Conversas e os modelos de chat (transferência, carregamento, ejeção, dispositivos, definições, segredos) | remoto | [referência de comandos](./reference.mdx#chat) |
| `monitoring …`, `logs …`, `observability …`, `audit …` | Monitorização, o armazenamento de registos, a exportação de telemetria, o registo de auditoria | remoto (audit: ambos) | [referência de comandos](./reference.mdx#monitoring) |
| `settings …`, `notifications …`, `updates …`, `usage-statistics …`, `database …`, `connectors …`, `storage …`, `source-policy …`, `support` | Administração | ambos / remoto | [referência de comandos](./reference.mdx#settings) |
| `plugins …` | Pacotes de plugins, aprovações, licenças, chaves de editores | ambos / remoto | [contextindex plugins](./plugins.md) |
| `token-analytics …`, `diagnostics`, `extensions …`, `top-bar …`, `ui-contributions …`, `cloud …` | Análise de tokens, diagnóstico, pontos de extensão e aceleração, a barra superior, páginas e ações de plugins, ContextIndex Cloud | ver a referência | [referência de comandos](./reference.mdx#token-analytics) |
| `setup-token`, `migrate`, `backup`, `info`, `version`, `service …` | Configuração inicial, migrações do esquema, cópias de segurança, detalhes da instalação, o serviço | local | [contextindex migrate](./migrate.md), [backup](./backup.md), [info](./info.md), [service](./service.md) |
| `help`, `--help`, `-h` | Apresenta o texto de utilização | – | [abaixo](#usage-text) |

## Onde obter a CLI {#where-to-get-it}

| Instalação | A CLI | Executar como |
|---|---|---|
| Pacote da versão (Windows, Linux, macOS) | A pasta `cli/` do pacote, ao lado de `web/`. Autónomo: não é necessário instalar o .NET. | `cli/contextindex` (Windows: `cli\contextindex.exe`) |
| Ferramenta .NET (`win-x64`, `win-arm64`, `linux-x64`, `linux-arm64`, `osx-arm64`) | Os pacotes `ContextIndex.Cli*.nupkg` da versão, instalados com `dotnet tool install` ([abaixo](#net-tool)). Dependente da framework: precisa do SDK do .NET 11. | `contextindex` (no `PATH` após uma instalação global) |
| Imagem Docker | Incluída em `/app/cli`, com um wrapper `contextindex` no `PATH` do contentor | `docker compose exec contextindex contextindex <command>` |
| A partir do código-fonte | O projeto `src/ContextIndex.Cli` (nome do assembly `contextindex`) | `dotnet run --project src/ContextIndex.Cli -- <command>` |
| Compilação própria | `dotnet publish src/ContextIndex.Cli -c Release -o <dir>` (dependente da framework: precisa do runtime do ASP.NET Core 11) | `<dir>/contextindex` |

### Como ferramenta .NET {#net-tool}

Nas máquinas onde o SDK do .NET 11 está instalado (máquinas de desenvolvimento), a CLI pode ser instalada como ferramenta .NET, com o comando `contextindex`. É o
mesmo programa que se encontra em `cli/` nos pacotes, mas dependente da framework: é executado nos runtimes do .NET 11 e do ASP.NET Core 11 incluídos no SDK, e
`dotnet tool update` substitui-o.

Cada versão inclui seis pacotes: `ContextIndex.Cli.<version>.nupkg` (o pacote que se indica ao instalar) e um pacote por
plataforma, `ContextIndex.Cli.<rid>.<version>.nupkg` para `win-x64`, `win-arm64`, `linux-x64`, `linux-arm64` e `osx-arm64`, apenas com as
bibliotecas nativas dessa plataforma (ONNX Runtime, SQLite). `dotnet tool install` escolhe o adequado, pelo que deves transferir os seis (ou, pelo menos, o
primeiro e o da tua plataforma) para uma única pasta e verificá-los (`sha256sum -c SHA256SUMS.txt --ignore-missing` e a assinatura de `SHA256SUMS.txt`,
[Verificar uma transferência](../installation/verify-download.md#net-tool)).

| Tarefa | Comando |
|---|---|
| Instalar | `dotnet tool install -g ContextIndex.Cli --version 0.9.0-beta.1 --source <folder>` (as versões de pré-lançamento precisam do valor exato de `--version`) |
| Atualizar | `dotnet tool update -g ContextIndex.Cli --version 0.9.0-beta.2 --source <folder of the new release>` |
| Verificar | `contextindex --version` |
| Desinstalar | `dotnet tool uninstall -g ContextIndex.Cli` |

Usa **`--source <folder>`**: instala apenas a partir dos pacotes transferidos, funciona offline e não pode obter um pacote com o mesmo
nome de outro feed. `--add-source <folder>` também funciona, mas consulta igualmente os feeds configurados, como nuget.org; os pacotes
não são publicados nesses feeds. `--tool-path <dir>` em vez de `-g` instala numa pasta à tua escolha.

A ferramenta usa o mesmo diretório de dados que o anfitrião web e a CLI dos pacotes (`--data`, `ContextIndex__DataDirectory` ou a predefinição
da plataforma). Mantém a ferramenta e o anfitrião web na **mesma versão**: os comandos normais e o servidor MCP em stdio nunca atualizam um
esquema de base de dados existente e recusam um esquema mais recente ([Regras do esquema](#schema-rules), [Atualização](../installation/upgrading.md)). Outras
plataformas (por exemplo, `osx-x64` ou Alpine/musl) não têm pacote de ferramenta; usa os pacotes da versão ou compila a partir do código-fonte.

:::tip[Adiciona ao PATH]

Os agentes de programação iniciam `contextindex mcp` por si próprios. Fornece-lhes o caminho completo do executável ou adiciona a pasta `cli` da
instalação ao `PATH`, para que o comando simples `contextindex` funcione em qualquer shell. [Instalar a CLI](./install.md) mostra como fazê-lo
no Windows, Linux, macOS e em Docker, e o que fazer quando o comando *não é reconhecido*.

:::

Na imagem Docker, o wrapper executa `dotnet /app/cli/contextindex.dll` com o ambiente do contentor. O diretório de dados aí
é `/data` (`ContextIndex__DataDirectory=/data`), pelo que um comando no contentor trabalha sobre os mesmos dados que a aplicação web:

```bash
docker compose exec contextindex contextindex info
docker compose exec contextindex contextindex models download
```

## Utilização {#usage}

```text
contextindex <command> [arguments] [options]
```

### Argumentos e opções {#arguments-and-options}

- Um comando tem de uma a três palavras (`index`, `projects add`, `embedding hardware pin`); prevalece o comando mais longo que corresponde às primeiras
  palavras. Cada palavra seguinte que não começa por `--` é um argumento posicional (por exemplo, os identificadores de projeto de `index` ou as
  palavras de uma consulta `search`).
- `--name value` e `--name=value` definem uma opção. Cada comando sabe quais das suas opções são **sinalizadores** (sem valor), pelo que um sinalizador nunca
  consome a palavra seguinte. `--flag=value` é um erro (<span class="ci-msg">error: The option '--json' takes no value.</span>).
- Uma opção indicada duas vezes mantém o seu **último** valor, exceto as opções marcadas como *repetíveis* na referência (por exemplo, `--folder`).
- **As opções desconhecidas são erros.** Cada comando aceita apenas as suas próprias opções e as opções globais. Qualquer outra opção, bem como uma opção
  sem o respetivo valor, interrompe o comando antes de este fazer seja o que for, com a ajuda do comando e o código de saída `2`:
  <span class="ci-msg">error: Unknown option '--projct' for 'search'. Its options: --project, --mode, --limit, ….</span>,
  <span class="ci-msg">error: Unknown option '--full': 'mcp' has no options.</span> ou
  <span class="ci-msg">error: The option '--project' needs a value.</span>
- `contextindex <command> --help` apresenta a utilização, o modo, o endpoint, as entradas de auditoria e as opções do comando (código de saída `0`);
  `contextindex <noun>` por si só executa `<noun> list` quando existe (`projects`, `models`, `plugins`); caso contrário, lista os comandos desse substantivo.
- As opções podem aparecer em qualquer posição depois do comando; `--data`, `--server` e `--api-key-file` também antes dele.
- Os comandos destrutivos perguntam antes de agir, como as caixas de diálogo de confirmação da interface web. Sem um terminal (scripts, entrada
  redirecionada) precisam de `--yes`; as confirmações escritas da interface (um id de projeto, `DELETE`, `CHANGE ALL`, um id de plugin) são escritas no pedido interativo
  ou indicadas com `--yes`.

:::warning[Coloca os caminhos e as consultas entre aspas]

Coloca entre aspas os valores que contenham espaços, pontos e vírgulas ou caracteres da shell, por exemplo `--folder "docs=C:\My docs;kind=documentation"`. Em
PowerShell e bash, um `;` sem aspas termina o comando.

:::

### Opções globais {#global-option}

| Opção | Efeito |
|---|---|
| `--data <dir>` | Modo local: o diretório de dados para esta chamada. Tem precedência sobre `ContextIndex__DataDirectory` e `CONTEXTINDEX_DATA`. |
| `--server <url>` | Modo remoto: o endereço do servidor (predefinição `CONTEXTINDEX_SERVER`). Não em conjunto com `--data`. |
| `--api-key-file <file>` | Modo remoto: um ficheiro com a chave de API (predefinição `CONTEXTINDEX_API_KEY`). A chave nunca é uma opção na linha de comandos. |
| `--json` | Apresenta o resultado em JSON (no modo remoto, o JSON da API). Todos os comandos de leitura a têm. |
| `--yes` | Confirma uma ação destrutiva sem perguntar (scripts). |
| `--help` | Mostra a ajuda do comando. |

### Texto de utilização {#usage-text}

`contextindex help`, `contextindex --help` e `contextindex -h` apresentam o texto de utilização e terminam com o código de saída `0`; `contextindex`
sem um comando também o apresenta, mas termina com o código de saída `1`. O texto lista todos os comandos com o respetivo modo (`L` local, `R` remoto, `LR` ambos)
e resumo, gerados a partir das mesmas definições que a [referência de comandos](./reference.mdx). Um comando desconhecido apresenta
<span class="ci-msg">error: Unknown command '&lt;command&gt;'.</span> seguido do texto de utilização, com o código de saída `2`.

```text
ContextIndex command-line tool

Usage: contextindex <command> [arguments] [options]

Commands (contextindex <command> --help shows the options of a command; L = local, R = remote mode):

  mcp                                          L   Run the local read-only MCP server on stdio (for coding agents).

  index [project ...]                          LR  Index projects: in this process (local), or queue runs on the server (remote; --wait follows them).

  search <query>                               LR  Search the index (hybrid, keyword or semantic).
  …
```

## Configuração {#configuration}

A CLI lê a sua configuração apenas a partir de **variáveis de ambiente** e de `--data`. **Não** lê `appsettings.json` (nem
o seu nem o da aplicação web) e não aceita substituições `--Section:Key=value`. As definições que um administrador colocou no
`appsettings.json` da aplicação web têm de ser repetidas como variáveis de ambiente para a CLI; caso contrário, a CLI usa as suas predefinições.

As variáveis de ambiente usam a forma habitual do .NET: `ContextIndex__Database__Provider` corresponde à chave `ContextIndex:Database:Provider`. Qualquer
chave da [referência de configuração](../administration/configuration-reference.mdx) pode ser definida desta forma. As mais relevantes para
a CLI:

| Variável | Utilização |
|---|---|
| `ContextIndex__DataDirectory` | O diretório de dados (`--data` tem precedência). As `%VARIABLES%` que contém são expandidas. |
| `CONTEXTINDEX_DATA` | O diretório de dados quando nem `--data` nem `ContextIndex__DataDirectory` estão definidos. |
| `ContextIndex__Database__Provider` | `Sqlite` ou `PostgreSql`. Defini-lo (ou definir uma cadeia de ligação) faz com que a base de dados seja considerada «definida pela configuração». |
| `ContextIndex__Database__ConnectionString` | A base de dados de gestão. Obrigatória para `PostgreSql`; sem esta variável, a CLI para com <span class="ci-msg">A connection string is required for PostgreSQL (ContextIndex__Database__ConnectionString).</span> |
| `ContextIndex__Database__Migrations__BackupDirectory` | O destino das cópias de segurança de `backup` e das cópias de segurança anteriores à atualização de `migrate` (predefinição `<data>/backups`). |
| `ContextIndex__Database__Migrations__LockTimeoutSeconds` | O tempo que `migrate` espera por outro processo que esteja a alterar o esquema (predefinição `120`). |
| `ContextIndex__DataProtection__CertificatePath`, `ContextIndex__DataProtection__CertificatePassword` | O certificado PFX que encripta o conjunto de chaves em repouso. Tem de ser o mesmo que o da aplicação web. |
| `ContextIndex__Plugins__Enabled` | Carregamento de plugins, ativado por predefinição; `plugins install` é recusado enquanto o valor for `false`. |
| `ContextIndex__AllowedSourceRoots__0`, `__1`, … | As raízes de origem permitidas face às quais `projects add` verifica as pastas. |
| `ContextIndex__Models__DownloadBaseUrl` | Um espelho para `models download`. |
| `CONTEXTINDEX_ADMIN_PASSWORD` | A palavra-passe para `setup-admin` e `reset-password`, sem pedido interativo. |
| `CONTEXTINDEX_USER_PASSWORD` | A palavra-passe de `users create`, sem pedido interativo. |
| `CONTEXTINDEX_SECRET` | O valor de `sign-in secret-set`, `chat secrets set` e `notifications set --smtp-password`, sem pedido interativo. |
| `CONTEXTINDEX_DB_CONNECTION_STRING` | A cadeia de ligação de `database test` e `database select` com `--connection-string`. |
| `CONTEXTINDEX_DB_PASSWORD`, `CONTEXTINDEX_DB_RUNTIME_PASSWORD` | As palavras-passe de `connectors save`, para que não fiquem no ficheiro do conector. |
| `CONTEXTINDEX_SERVER`, `CONTEXTINDEX_API_KEY` | Modo remoto: o servidor e a chave de API ([Modo remoto](./remote-mode.md)). |
| `Logging__LogLevel__ContextIndex` | Mais saída de registo, por exemplo `Information` ou `Debug` (predefinição: apenas avisos e erros). |

### O diretório de dados {#the-data-directory}

Escolhido por esta ordem:

1. `--data <dir>`;
2. `ContextIndex__DataDirectory`;
3. `CONTEXTINDEX_DATA`;
4. a predefinição da plataforma: Windows `%LOCALAPPDATA%\ContextIndex`, macOS `~/Library/Application Support/ContextIndex`, Linux
   `$XDG_DATA_HOME/contextindex` ou, na sua ausência, `~/.local/share/contextindex`.

A predefinição depende do **utilizador** que executa o comando. Quando a aplicação web é executada como serviço sob outra conta ou com um diretório de dados
definido na sua configuração, indica à CLI o mesmo diretório com `--data` ou `ContextIndex__DataDirectory`. Consulta
[O diretório de dados](../administration/data-directory.md) para saber o que a pasta contém.

Cada comando local escreve na saída de erro padrão o diretório que usa (`Local mode, data directory: …`). A CLI procura também um serviço do
ContextIndex neste computador (serviço do Windows, unidade systemd ou daemon launchd). Quando o serviço usa outro diretório:

- um comando que altera dados, sem `--data`, `ContextIndex__DataDirectory` nem `CONTEXTINDEX_DATA`, **não é executado** (código de saída `2`);
- um comando que apenas lê, e qualquer comando com um diretório escolhido por ti, é executado com um `warning:` a indicar que o serviço não vê
  esse diretório.

A predefinição não passa para o diretório do serviço, porque o respetivo conjunto de chaves e as permissões dos ficheiros pertencem à conta do
serviço. Para chegar à instalação em execução, usa o [modo remoto](./remote-mode.md).

### A base de dados {#the-database}

A CLI usa a mesma base de dados que a aplicação web, escolhida por esta ordem:

1. **Configuração**: `ContextIndex__Database__Provider` e/ou `ContextIndex__Database__ConnectionString` estão definidos;
2. **`database.json`** no diretório de dados: a seleção guardada pela configuração inicial ou em *Administração → Base de dados*. A sua
   cadeia de ligação é encriptada com o conjunto de chaves em `<data>/keys`;
3. **Predefinição**: SQLite em `<data>/contextindex.db`.

`contextindex info` mostra qual das três se aplica (`databaseSource`: `configuration`, `database.json` ou `default`).

:::warning[Mesma conta, mesmas chaves]

A CLI desencripta `database.json` com o conjunto de chaves da instalação. No Windows, as chaves são protegidas com DPAPI para a **conta
de utilizador** que as criou (a menos que esteja configurado um certificado): executa a CLI com a conta do serviço da aplicação web; caso contrário,
não é possível ler o conjunto de chaves. No Linux e no macOS, configura o mesmo `ContextIndex__DataProtection__CertificatePath` que para a aplicação
Web.

:::

### Regras do esquema {#schema-rules}

A maioria dos comandos pode **criar** uma base de dados nova e vazia, mas nunca **atualizar** uma existente. Se a base de dados tiver sido escrita por uma
versão mais antiga, param com <span class="ci-msg">The database schema is older than this ContextIndex version (&lt;version&gt;; pending
migrations: &lt;list&gt;). Ordinary commands never upgrade an existing database: run 'contextindex migrate' (or start the web host)
first.</span> Uma base de dados de uma versão **mais recente** é recusada por todos os comandos. Apenas `migrate` (e a aplicação web) atualiza;
`migrate status` e `backup` funcionam com bases de dados antigas, novas e ainda não inicializadas. `mcp` nunca cria nem altera uma base de dados. Detalhes
em [contextindex migrate](./migrate.md).

## Saída {#output}

- Os resultados são enviados para a **saída padrão**: texto simples (tabelas e linhas `name: value`), ou JSON com `--json` (todos os comandos de leitura; no modo
  remoto, o JSON da API). `info` apresenta sempre JSON.
- Os **avisos** (linhas que começam por `warning: `), os **erros** (`error: `), as notas (`note: `), o progresso, os pedidos interativos e todos os registos são enviados para
  a **saída de erro padrão**. Ao redirecionar a saída padrão, são por isso capturados apenas os resultados; `api-keys create` apresenta aí apenas o segredo.
- Nível de registo: avisos e erros por predefinição. Mais detalhe: `Logging__LogLevel__ContextIndex=Information`.
- Os textos estão em inglês; a CLI não usa os idiomas da interface.

## Códigos de saída {#exit-codes}

| Código | Significado |
|---|---|
| `0` | Sucesso. Também: `help`, `--help`, `-h`; uma pesquisa sem resultados; `index` quando todos os projetos terminaram como *Succeeded* ou *CompletedWithErrors*. |
| `1` | Nenhum comando indicado (é apresentado o texto de utilização). `index`: pelo menos um projeto falhou, foi cancelado ou estava a ser indexado por outro processo. `runs show --watch`: a execução não foi bem-sucedida. `models verify`: falta um ficheiro ou a sua soma de verificação está incorreta. `models delete`: o modelo não está instalado. `migrate`: não foi possível verificar ou atualizar uma base de dados de projeto. Uma confirmação foi respondida com não. |
| `2` | Não foi possível executar o comando; uma linha `error: …` explica o motivo (comando desconhecido, opção desconhecida ou opção sem o respetivo valor, argumento em falta, erro de validação, não encontrado, conflito, migração recusada, cópia de segurança falhada, outro erro de base de dados, falta de `--yes` sem um terminal, …). `migrate status`: a base de dados é de uma versão mais recente. |
| `3` | **Não foi possível contactar um servidor** ou este não respondeu a tempo: o servidor de base de dados PostgreSQL, o anfitrião de transferência de modelos ou, no modo remoto, o servidor do ContextIndex (também as suas respostas `5xx` e `429`). Uma linha `error:` indica o que não foi possível contactar e o que verificar, por exemplo <span class="ci-msg">error: Cannot reach the database server: …. Check that the server is running and reachable and the connection settings (ContextIndex__Database__ConnectionString, or database.json in the data directory), then try again.</span> Tentar novamente mais tarde pode ajudar. |
| `4` | Modo remoto: o servidor recusou a chave de API (`401`: chave desconhecida, expirada ou revogada, proprietário desativado) ou a sua permissão (`403`: por exemplo, uma chave sem o âmbito `write` ou `admin`). |
| `service status` | `3`: instalado mas sem estar em execução; `4`: não instalado (consulta [contextindex service](./service.md#exit-codes)). |

Os scripts podem contar com `0` para sucesso, tentar novamente com `3`, verificar a chave com `4` e ler a saída para qualquer outro código.

## Executar em paralelo com a aplicação web {#running-next-to-the-web-app}

- A **indexação** adquire o mesmo bloqueio por projeto que a aplicação web (um ficheiro em `<data>/locks`), pelo que um projeto nunca é indexado por dois
  processos em simultâneo. `contextindex index` ignora um projeto que a aplicação web esteja a indexar e informa desse facto; `contextindex index --server …`
  coloca, em vez disso, a execução em fila no servidor.
- As alterações a **projetos e definições** feitas no modo local são **sinalizadas** a uma aplicação web sobre o mesmo diretório de dados: a CLI escreve um pequeno ficheiro
  em `<data>/signals`, a aplicação web lê-o em dois segundos e reage como se a alteração tivesse sido feita na sua interface (atualiza os observadores de
  pastas, coloca em fila uma execução por alteração de configuração, cancela as execuções de um projeto removido, recarrega as definições do sistema). Os utilizadores,
  as permissões e as chaves de API são lidos da base de dados em cada pedido (as permissões ficam em cache durante cerca de 20 segundos).
- As alterações a **modelos e plugins** feitas pela CLI são vistas pela aplicação web em execução: um modelo transferido é usado na sua próxima execução de indexação, um
  pacote de plugin instalado aparece em *Administração → Plugins* sem reiniciar.
- O que um servidor em execução mantém **em memória** (dispositivos dos modelos carregados, o runtime do chat, a indexação em curso, o armazenamento de registos, a política
  de início de sessão, os canais de notificação, a monitorização) não pode ser alterado a partir de outro processo: esses comandos são apenas remotos e indicam-no
  sem `--server`.
- As **alterações do esquema** são serializadas por um bloqueio (SQLite: `<database file>.schema.lock`; PostgreSQL: um bloqueio consultivo).
- Com **PostgreSQL**, cada processo da CLI tem os seus próprios pools de ligações. Reserva capacidade para eles no `max_connections` do servidor.
- Todas as alterações no modo local são escritas no registo de auditoria com o ator `cli:<operating-system user>` no canal `cli`; no modo remoto,
  o ator é o proprietário da chave de API, no canal `api`.

## Páginas relacionadas {#related-pages}

- [Executar o ContextIndex a partir do Visual Studio](developer-guide/visual-studio#contextindexcli-and-the-mcp-stdio-server): executar a CLI
  a partir da solução.
- [Ligar um agente de programação](../mcp/connect-a-client.md): configurações de clientes para `contextindex mcp`.
- [Referência de configuração](../administration/configuration-reference.mdx).
- [Atualização](../installation/upgrading.md) e [Cópia de segurança e restauro](../installation/backup-and-restore.md).

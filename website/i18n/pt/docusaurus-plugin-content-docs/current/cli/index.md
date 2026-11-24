---
title: "Referência da CLI"
description: "O comando contextindex: de onde vem, como encontra o diretório de dados e a base de dados, as suas opções, a saída e os códigos de saída."
---

`contextindex` é a ferramenta de linha de comandos do ContextIndex. Executa o servidor MCP local para agentes de programação, indexa e pesquisa
projetos, cria o primeiro administrador, recupera contas, gere modelos de embedding e plugins, migra as bases de dados e
cria cópias de segurança verificadas.

A CLI funciona **no próprio processo, diretamente sobre o diretório de dados e a base de dados**. Não comunica com uma aplicação Web em execução através de HTTP e
não precisa de chave de API nem de início de sessão: quem a puder executar com acesso ao diretório de dados atua como administrador local. Uma aplicação Web que esteja em execução
ao mesmo tempo sobre o mesmo diretório de dados vê as alterações (projetos, modelos, plugins), e as duas nunca indexam o mesmo projeto
em simultâneo (consulte [Executar em paralelo com a aplicação Web](#running-next-to-the-web-app)).

## Comandos {#commands}

| Comando | O que faz | Página |
|---|---|---|
| `mcp` | O servidor MCP local, só de leitura, em stdin/stdout para agentes de programação | [contextindex mcp](./mcp.md) |
| `index [project ...] [--full]` | Indexa projetos neste processo | [contextindex index](./index-command.md) |
| `search <query> [--project id] [--mode …] [--limit n]` | Pesquisa no índice | [contextindex search](./search.md) |
| `projects list`, `projects add`, `projects remove` | Lista, cria e remove projetos | [contextindex projects](./projects.md) |
| `setup-admin`, `reset-password`, `unlock` | Cria o primeiro administrador, repõe uma palavra-passe, remove um bloqueio | [Utilizadores](./users.md) |
| `models list`, `download`, `verify`, `delete` | Gere os modelos de embedding locais | [contextindex models](./models.md) |
| `plugins list`, `install`, `uninstall` | Gere pacotes de plugins | [contextindex plugins](./plugins.md) |
| `migrate [status]` | Mostra ou aplica migrações do esquema | [contextindex migrate](./migrate.md) |
| `backup`, `backup verify` | Cria e verifica cópias de segurança verificadas | [contextindex backup](./backup.md) |
| `info`, `version`, `--version` | Detalhes da instalação e a versão | [info e version](./info.md) |
| `service install`, `uninstall`, `status` | Executa o anfitrião Web como serviço do Windows ou serviço systemd | [contextindex service](./service.md) |
| `help`, `--help`, `-h` | Apresenta o texto de utilização | [abaixo](#usage-text) |

## Onde obter a CLI {#where-to-get-it}

| Instalação | A CLI | Executar como |
|---|---|---|
| Pacote da versão (Windows, Linux, macOS) | A pasta `cli/` do pacote, ao lado de `web/`. Autónomo: não é necessário instalar o .NET. | `cli/contextindex` (Windows: `cli\contextindex.exe`) |
| Ferramenta .NET (`win-x64`, `linux-x64`, `linux-arm64`, `osx-arm64`) | Os pacotes `ContextIndex.Cli*.nupkg` da versão, instalados com `dotnet tool install` ([abaixo](#net-tool)). Dependente da framework: precisa do SDK do .NET 11. | `contextindex` (no `PATH` após uma instalação global) |
| Imagem Docker | Incluída em `/app/cli`, com um wrapper `contextindex` no `PATH` do contentor | `docker compose exec contextindex contextindex <command>` |
| A partir do código-fonte | O projeto `src/ContextIndex.Cli` (nome do assembly `contextindex`) | `dotnet run --project src/ContextIndex.Cli -- <command>` |
| Compilação própria | `dotnet publish src/ContextIndex.Cli -c Release -o <dir>` (dependente da framework: precisa do runtime do ASP.NET Core 11) | `<dir>/contextindex` |

### Como ferramenta .NET {#net-tool}

Nas máquinas onde o SDK do .NET 11 está instalado (máquinas de desenvolvimento), a CLI pode ser instalada como ferramenta .NET, com o comando `contextindex`. É o
mesmo programa que se encontra em `cli/` nos pacotes, mas dependente da framework: é executado nos runtimes do .NET 11 e do ASP.NET Core 11 incluídos no SDK, e
`dotnet tool update` substitui-o.

Cada versão inclui cinco pacotes: `ContextIndex.Cli.<version>.nupkg` (o pacote que se indica ao instalar) e um pacote por
plataforma, `ContextIndex.Cli.<rid>.<version>.nupkg` para `win-x64`, `linux-x64`, `linux-arm64` e `osx-arm64`, apenas com as
bibliotecas nativas dessa plataforma (ONNX Runtime, SQLite). `dotnet tool install` escolhe o adequado, pelo que deve transferir os cinco (ou, pelo menos, o
primeiro e o da sua plataforma) para uma única pasta e verificá-los (`sha256sum -c SHA256SUMS.txt --ignore-missing` e a assinatura de `SHA256SUMS.txt`,
[Verificar uma transferência](../installation/verify-download.md#net-tool)).

| Tarefa | Comando |
|---|---|
| Instalar | `dotnet tool install -g ContextIndex.Cli --version 0.9.0-beta.1 --source <folder>` (as versões preliminares precisam do valor exato de `--version`) |
| Atualizar | `dotnet tool update -g ContextIndex.Cli --version 0.9.0-beta.2 --source <folder of the new release>` |
| Verificar | `contextindex --version` |
| Desinstalar | `dotnet tool uninstall -g ContextIndex.Cli` |

Use **`--source <folder>`**: instala apenas a partir dos pacotes transferidos, funciona offline e não pode obter um pacote com o mesmo
nome de outro feed. `--add-source <folder>` também funciona, mas consulta igualmente os feeds configurados, como nuget.org; os pacotes
não são publicados nesses feeds. `--tool-path <dir>` em vez de `-g` instala numa pasta à sua escolha.

A ferramenta usa o mesmo diretório de dados que o anfitrião Web e a CLI dos pacotes (`--data`, `ContextIndex__DataDirectory` ou a predefinição
da plataforma). Mantenha a ferramenta e o anfitrião Web na **mesma versão**: os comandos normais e o servidor MCP em stdio nunca atualizam um
esquema de base de dados existente e recusam um esquema mais recente ([Regras do esquema](#schema-rules), [Atualização](../installation/upgrading.md)). Outras
plataformas (por exemplo, `win-arm64` ou Alpine/musl) não têm pacote de ferramenta; use os pacotes da versão ou compile a partir do código-fonte.

:::tip[Adicione ao PATH]

Os agentes de programação iniciam `contextindex mcp` por si próprios. Forneça-lhes o caminho completo do executável ou adicione a pasta `cli` da
instalação ao `PATH`, para que o comando simples `contextindex` funcione em qualquer shell.

:::

Na imagem Docker, o wrapper executa `dotnet /app/cli/contextindex.dll` com o ambiente do contentor. O diretório de dados aí
é `/data` (`ContextIndex__DataDirectory=/data`), pelo que um comando no contentor trabalha sobre os mesmos dados que a aplicação Web:

```bash
docker compose exec contextindex contextindex info
docker compose exec contextindex contextindex models download
```

## Utilização {#usage}

```text
contextindex <command> [arguments] [--data <data-directory>]
```

### Argumentos e opções {#arguments-and-options}

O analisador é deliberadamente simples e não tem dependências:

- A **primeira** palavra que não começa por `--` é o comando; cada palavra seguinte nessas condições é um argumento posicional (por exemplo, os
  identificadores de projeto de `index` ou as palavras de uma consulta `search`).
- `--name value` e `--name=value` definem uma opção. Uma opção só é um **sinalizador** (sem valor) quando é uma de `--full`, `--help`,
  `--accept-license`, `--version`, `--status`, `--confirm-backup`, `--skip-backup`, `--management-only`, `--allow-unverified`,
  `--json` e `--no-start`. Todas as outras opções usam a palavra seguinte como valor, a menos que essa palavra comece por `--`.
- Uma opção indicada duas vezes mantém o seu **último** valor. A opção `--folder` de `projects add` é a exceção: pode ser repetida.
- **As opções desconhecidas são erros.** Cada comando aceita apenas as suas próprias opções (além de `--data` e `--help`). Qualquer outra opção, bem como uma
  opção sem o respetivo valor (`--project` no fim, `--data` sem um diretório), interrompe o comando antes de este fazer seja o que for, com
  o texto de utilização e o código de saída `2`:
  <span class="ci-msg">error: Unknown option '--projct' for 'search'. Its options: --project, --mode, --limit.</span>,
  <span class="ci-msg">error: Unknown option '--full': 'mcp' has no options.</span> ou
  <span class="ci-msg">error: The option '--project' needs a value.</span> As versões anteriores ignoravam as opções desconhecidas, pelo que
  `contextindex index --project shop` indexava todos os projetos.
- `--help` (ou `-h`) após um comando também apresenta o texto de utilização, com o código de saída `0`.
- As opções podem aparecer em qualquer posição, antes ou depois do comando e dos seus argumentos.

| Comando | As suas opções |
|---|---|
| `mcp`, `reset-password`, `unlock`, `version` | nenhuma |
| `index` | `--full` |
| `search` | `--project`, `--mode`, `--limit` |
| `projects` | `--name`, `--schedule`, `--folder` |
| `setup-admin` | `--display-name`, `--email` |
| `models` | `--accept-license` |
| `plugins` | `--allow-unverified` |
| `migrate` | `--status`, `--confirm-backup`, `--skip-backup` |
| `backup` | `--output`, `--management-only` |
| `info` | `--json` |
| `service` | `--web`, `--name`, `--account`, `--user`, `--no-start` |

:::warning[Coloque os caminhos e as consultas entre aspas]

Coloque entre aspas os valores que contenham espaços, pontos e vírgulas ou caracteres da shell, por exemplo `--folder "docs=C:\My docs;kind=documentation"`. Em
PowerShell e bash, um `;` sem aspas termina o comando.

:::

### Opção global {#global-option}

| Opção | Efeito |
|---|---|
| `--data <dir>` | O diretório de dados para esta chamada. Tem precedência sobre `ContextIndex__DataDirectory` e `CONTEXTINDEX_DATA`. |

### Texto de utilização {#usage-text}

`contextindex help`, `contextindex --help` e `contextindex -h` apresentam o texto de utilização abaixo e terminam com o código de saída `0`.
`contextindex` sem um comando também o apresenta, mas termina com o código de saída `1`. Um comando desconhecido apresenta
<span class="ci-msg">error: Unknown command '&lt;command&gt;'.</span> seguido do texto de utilização, com o código de saída `2`.

```text
ContextIndex command-line tool

Usage: contextindex <command> [arguments] [--data <data-directory>]

Commands:
  mcp                                   Run the local read-only MCP server on stdio (for coding agents).
  index [project ...] [--full]          Index projects in-process (all enabled projects by default).
  search <query> [--project id] [--mode hybrid|keyword|semantic] [--limit n]
  projects list
  projects add <id> [--name N] [--schedule Manual|Interval|Watch|Inherit]
               --folder name=path[;kind=documentation|code|mixed][;ref=branch][;remote=url][;scope=local|approved][;git=mode]
                                        Repeat --folder for more folders. After name=path the parts may come in any
                                        order: ref= indexes a branch, tag or commit; remote= (with ref=) a mirror of a
                                        remote repository (path empty: name=); git= sets the Git mode explicitly
                                        (Auto|WorkingTree|Ref|RemoteMirror|None).
  projects remove <id>                  Remove a project and its index data (source files are never touched).
  setup-admin [user] [--display-name N] [--email E]   Create the first administrator (password via prompt
                                        or CONTEXTINDEX_ADMIN_PASSWORD).
  reset-password <user>                 Reset a user's password (also unlocks the account).
  unlock <user>                         Clear a sign-in lockout.
  models list|download|verify|delete [model] [--accept-license]
                                        Manage local embedding models (default: multilingual-e5-small). Models with
                                        license terms (EmbeddingGemma: Gemma Terms of Use) need --accept-license.
  plugins list                          List plugin packages with status and publisher verification.
  plugins install <package.cipkg> [--allow-unverified]
                                        Install or update a plugin package (validated and signature-checked like an
                                        upload in the UI; a running server picks it up without a restart). It runs
                                        only after an administrator approved it (Administration > Plugins).
  plugins uninstall <plugin-id>         Revoke, deactivate and remove an installed plugin package.
  migrate [status] [--confirm-backup] [--skip-backup]
                                        Show or apply pending schema migrations of the management database and the
                                        project databases (SQLite: verified backup first; PostgreSQL: back up with
                                        pg_dump, then confirm with --confirm-backup). See docs/UPGRADING.md.
  backup [--output dir] [--management-only]
                                        Verified backup of the SQLite databases, the key ring and database.json.
  backup verify <dir>                   Check a backup against its manifest (hashes, SQLite integrity).
  info [--json]                         Show version, build, runtime, data directory, database and model status as
                                        JSON (the only format; --json may be given explicitly).
  service install|uninstall|status      Run the web host as a Windows service or systemd service ('contextindex service'
                                        shows the options). See docs/DEPLOYMENT.md, "Running as a service".
  version | --version                   Show the version (--version prints only the version number).

Configuration: --data or ContextIndex__DataDirectory; database: ContextIndex__Database__Provider (Sqlite|PostgreSql)
and ContextIndex__Database__ConnectionString.

Exit codes: 0 success; 1 see the command (e.g. a project failed to index); 2 the command could not run (an "error:" line
says why); 3 a server could not be reached or did not answer in time (database server, model download host).
```

## Configuração {#configuration}

A CLI lê a sua configuração apenas a partir de **variáveis de ambiente** e de `--data`. **Não** lê `appsettings.json` (nem
o seu nem o da aplicação Web) e não aceita substituições `--Section:Key=value`. As definições que um administrador colocou no
`appsettings.json` da aplicação Web têm de ser repetidas como variáveis de ambiente para a CLI; caso contrário, a CLI usa as suas predefinições.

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
| `ContextIndex__DataProtection__CertificatePath`, `ContextIndex__DataProtection__CertificatePassword` | O certificado PFX que cifra o conjunto de chaves em repouso. Tem de ser o mesmo que o da aplicação Web. |
| `ContextIndex__Plugins__Enabled` | Tem de ser `true` para `plugins install`. |
| `ContextIndex__AllowedSourceRoots__0`, `__1`, … | As raízes de origem permitidas face às quais `projects add` verifica as pastas. |
| `ContextIndex__Models__DownloadBaseUrl` | Um espelho para `models download`. |
| `CONTEXTINDEX_ADMIN_PASSWORD` | A palavra-passe para `setup-admin` e `reset-password`, sem pedido interativo. |
| `Logging__LogLevel__ContextIndex` | Mais saída de registo, por exemplo `Information` ou `Debug` (predefinição: apenas avisos e erros). |

### O diretório de dados {#the-data-directory}

Escolhido por esta ordem:

1. `--data <dir>`;
2. `ContextIndex__DataDirectory`;
3. `CONTEXTINDEX_DATA`;
4. a predefinição da plataforma: Windows `%LOCALAPPDATA%\ContextIndex`, macOS `~/Library/Application Support/ContextIndex`, Linux
   `$XDG_DATA_HOME/contextindex` ou, na sua ausência, `~/.local/share/contextindex`.

A predefinição depende do **utilizador** que executa o comando. Quando a aplicação Web é executada como serviço sob outra conta ou com um diretório de dados
definido na sua configuração, indique à CLI o mesmo diretório com `--data` ou `ContextIndex__DataDirectory`. Consulte
[O diretório de dados](../administration/data-directory.md) para saber o que a pasta contém.

### A base de dados {#the-database}

A CLI usa a mesma base de dados que a aplicação Web, escolhida por esta ordem:

1. **Configuração**: `ContextIndex__Database__Provider` e/ou `ContextIndex__Database__ConnectionString` estão definidos;
2. **`database.json`** no diretório de dados: a seleção guardada pela configuração da primeira execução ou em *Administração → Base de dados*. A sua
   cadeia de ligação é cifrada com o conjunto de chaves em `<data>/keys`;
3. **Predefinição**: SQLite em `<data>/contextindex.db`.

`contextindex info` mostra qual das três se aplica (`databaseSource`: `configuration`, `database.json` ou `default`).

:::warning[Mesma conta, mesmas chaves]

A CLI decifra `database.json` com o conjunto de chaves da instalação. No Windows, as chaves são protegidas com DPAPI para a **conta
de utilizador** que as criou (a menos que esteja configurado um certificado): execute a CLI com a conta do serviço da aplicação Web; caso contrário,
não é possível ler o conjunto de chaves. No Linux e no macOS, configure o mesmo `ContextIndex__DataProtection__CertificatePath` que para a aplicação
Web.

:::

### Regras do esquema {#schema-rules}

A maioria dos comandos pode **criar** uma base de dados nova e vazia, mas nunca **atualizar** uma existente. Se a base de dados tiver sido escrita por uma
versão mais antiga, param com <span class="ci-msg">The database schema is older than this ContextIndex version (&lt;version&gt;; pending
migrations: &lt;list&gt;). Ordinary commands never upgrade an existing database: run 'contextindex migrate' (or start the web host)
first.</span> Uma base de dados de uma versão **mais recente** é recusada por todos os comandos. Apenas `migrate` (e a aplicação Web) atualiza;
`migrate status` e `backup` funcionam com bases de dados antigas, novas e ainda não inicializadas. `mcp` nunca cria nem altera uma base de dados. Detalhes
em [contextindex migrate](./migrate.md).

## Saída {#output}

- Os resultados são enviados para a **saída padrão**: texto simples, um item por linha, e JSON para `info`.
- Os **avisos** (linhas que começam por `warning: `), os **erros** (`error: `), o progresso (`models download`), os pedidos interativos e todos os registos são enviados para
  a **saída de erro padrão**. Ao redirecionar a saída padrão, são por isso capturados apenas os resultados.
- Nível de registo: avisos e erros por predefinição. Mais detalhe: `Logging__LogLevel__ContextIndex=Information`.
- Os textos estão em inglês; a CLI não usa os idiomas da interface.

## Códigos de saída {#exit-codes}

| Código | Significado |
|---|---|
| `0` | Sucesso. Também: `help`, `--help`, `-h`; uma pesquisa sem resultados; `index` quando todos os projetos terminaram como *Succeeded* ou *CompletedWithErrors*. |
| `1` | Nenhum comando indicado (é apresentado o texto de utilização). `index`: pelo menos um projeto falhou, foi cancelado ou estava a ser indexado por outro processo. `models verify`: falta um ficheiro ou a sua soma de verificação está incorreta. `models delete`: o modelo não está instalado. `migrate`: não foi possível verificar ou atualizar uma base de dados de projeto. |
| `2` | Não foi possível executar o comando; uma linha `error: …` explica o motivo (comando desconhecido, opção desconhecida ou opção sem o respetivo valor, argumento em falta, erro de validação, utilizador ou modelo desconhecido, migração recusada, cópia de segurança falhada, outro erro de base de dados, um estado de erro HTTP de um anfitrião de transferências, …). `migrate status`: a base de dados é de uma versão mais recente. |
| `3` | **Não foi possível contactar um servidor** ou este não respondeu a tempo: o servidor de base de dados PostgreSQL ou o anfitrião de transferência de modelos. Uma linha `error:` indica o que não foi possível contactar e o que verificar, por exemplo <span class="ci-msg">error: Cannot reach the database server: …. Check that the server is running and reachable and the connection settings (ContextIndex__Database__ConnectionString, or database.json in the data directory), then try again.</span> ou <span class="ci-msg">error: Network error: …. Check the network connection and the proxy settings (HTTPS_PROXY), then try again.</span> Tentar novamente mais tarde pode ajudar. |
| `service status` | `3`: instalado mas sem estar em execução; `4`: não instalado (consulte [contextindex service](./service.md#exit-codes)). |

Os erros de rede já não terminam numa exceção não tratada com um rastreio da pilha. Os scripts podem contar com `0` para sucesso, tentar novamente com `3` e ler
a saída para qualquer outro código.

## Executar em paralelo com a aplicação Web {#running-next-to-the-web-app}

- A **indexação** adquire o mesmo bloqueio por projeto que a aplicação Web (um ficheiro em `<data>/locks`), pelo que um projeto nunca é indexado por dois
  processos em simultâneo. `contextindex index` ignora um projeto que a aplicação Web esteja a indexar e informa desse facto.
- As alterações a **projetos, modelos e plugins** feitas pela CLI são vistas pela aplicação Web em execução: um modelo transferido é usado na sua próxima
  execução de indexação, um pacote de plugin instalado aparece em *Administração → Plugins* sem reiniciar.
- As **alterações do esquema** são serializadas por um bloqueio (SQLite: `<database file>.schema.lock`; PostgreSQL: um bloqueio consultivo).
- Com **PostgreSQL**, cada processo da CLI tem os seus próprios conjuntos de ligações. Reserve capacidade para eles no `max_connections` do servidor.
- As alterações de contas (`unlock`, `reset-password`), as aceitações de licenças de modelos e as alterações a pacotes de plugins são escritas no registo de auditoria
  com o ator `cli`.

## Páginas relacionadas {#related-pages}

- [Executar o ContextIndex a partir do Visual Studio](developer-guide/visual-studio#contextindexcli-and-the-mcp-stdio-server): executar a CLI
  a partir da solução.
- [Ligar um agente de programação](../mcp/connect-a-client.md): configurações de clientes para `contextindex mcp`.
- [Referência de configuração](../administration/configuration-reference.mdx).
- [Atualização](../installation/upgrading.md) e [Cópia de segurança e restauro](../installation/backup-and-restore.md).

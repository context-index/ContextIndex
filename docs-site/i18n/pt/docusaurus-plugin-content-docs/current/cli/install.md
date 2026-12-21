---
title: "Instalar a CLI"
description: "Adiciona o comando contextindex ao PATH no Windows, Linux e macOS, executa-o no contentor Docker, instala-o a partir do código-fonte como ferramenta .NET e resolve os erros \"not recognized\" e \"command not found\"."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Todas as instalações do ContextIndex incluem a ferramenta de linha de comandos `contextindex`, mas um terminal só encontra o comando simples quando
a respetiva pasta está no **`PATH`**. Os arquivos da versão não alteram o `PATH`: enquanto não adicionares a CLI, `contextindex --help` falha com uma
destas mensagens:

- Windows PowerShell: <span class="ci-msg">The term 'contextindex' is not recognized as the name of a cmdlet, function, script file, or operable program.</span>
- Linha de Comandos do Windows: <span class="ci-msg">'contextindex' is not recognized as an internal or external command, operable program or batch file.</span>
- Linux e macOS: <span class="ci-msg">contextindex: command not found</span> (bash) ou <span class="ci-msg">zsh: command not found: contextindex</span>

O `PATH` também é importante para os agentes de programação: as configurações MCP de **Integrações e MCP** e desta documentação iniciam
`contextindex mcp`, pelo que o próprio processo do agente tem de encontrar `contextindex` (ou receber o respetivo caminho completo).

## Onde está a CLI {#where-the-cli-is}

| Instalação | A CLI | No `PATH`? |
|---|---|---|
| Arquivo da versão para Windows (`contextindex-<version>-win-x64.zip`) | `cli\contextindex.exe`, ao lado de `web\` | Não: [adiciona a pasta](#windows) |
| Arquivo da versão para Linux (`contextindex-<version>-linux-x64.tar.gz`, `linux-arm64`) | `cli/contextindex`, ao lado de `web/` | Não: [cria uma ligação simbólica](#linux) |
| Arquivo da versão para macOS (`contextindex-<version>-osx-arm64.tar.gz`) | `cli/contextindex`, ao lado de `web/` | Não: [cria uma ligação simbólica](#macos) |
| Imagem Docker | `/usr/local/bin/contextindex` dentro do contentor | Dentro do contentor: sim ([Docker](#docker)) |
| Ferramenta .NET (`dotnet tool install -g`) | `~/.dotnet/tools` (Windows `%USERPROFILE%\.dotnet\tools`) | Sim, quando o SDK do .NET adicionou essa pasta ao `PATH` ([Ferramenta .NET](#net-tool)) |
| Cópia local do código-fonte | O projeto `src/ContextIndex.Cli` | Não: [instala-a como ferramenta .NET](#from-source) ou usa `dotnet run` |

A pasta `cli` de um arquivo é **autónoma**: inclui o seu próprio runtime do .NET, pelo que não é necessário instalar o .NET. Não se trata de um
ficheiro único: o runtime, os controladores de base de dados e as bibliotecas nativas (ONNX Runtime, SQLite) encontram-se ao lado do executável. Adiciona
a **pasta** ao `PATH` ou cria uma ligação para o executável; não copies apenas o executável para outro local.

Após qualquer alteração ao `PATH`, abre um **novo** terminal. Os terminais, editores e agentes de programação que já estavam em execução mantêm o
`PATH` antigo até serem reiniciados. Em seguida, verifica:

```bash
contextindex --version   # the version, for example 0.9.0
contextindex --help      # the usage text with every command
contextindex info        # the version, the data directory and the database as JSON
```

## Windows {#windows}

A [instalação no Windows](../installation/windows.md) extrai o arquivo para
`%LOCALAPPDATA%\Programs\ContextIndex\contextindex-<version>-win-x64`; a CLI está na respetiva pasta `cli`. Adiciona essa pasta ao `PATH` do teu
**utilizador** (não são necessários direitos de administrador).

**Nas definições:**

1. Abre *Iniciar*, escreve *variáveis de ambiente* e escolhe **Editar as variáveis de ambiente da sua conta**. (A mesma caixa de diálogo:
   *Definições → Sistema → Acerca de → Definições avançadas do sistema → Variáveis de Ambiente…*, que pode pedir direitos de administrador.)
2. Em *Variáveis de utilizador*, seleciona **Path** e escolhe **Editar…** (se ainda não existir `Path`: **Novo…** com o nome `Path`).
3. Escolhe **Novo**, cola o caminho completo da pasta `cli`, por exemplo
   `C:\Users\<you>\AppData\Local\Programs\ContextIndex\contextindex-<version>-win-x64\cli`, e confirma todas as caixas de diálogo com **OK**.
4. Abre um novo terminal e executa `contextindex --help`.

**No PowerShell** (a mesma alteração, sem caixa de diálogo; uma entrada já existente para a mesma pasta não é adicionada duas vezes):

```powershell
$cli = "$env:LOCALAPPDATA\Programs\ContextIndex\contextindex-<version>-win-x64\cli"
$path = [Environment]::GetEnvironmentVariable('Path', 'User')
$entries = @("$path".Split(';') | Where-Object { $_ -and $_ -ne $cli }) + $cli
[Environment]::SetEnvironmentVariable('Path', ($entries -join ';'), 'User')
$env:Path += ";$cli"   # this terminal too; every new terminal reads the user PATH
contextindex --help
```

`Get-Command contextindex` (PowerShell) ou `where.exe contextindex` (Linha de Comandos) mostra o ficheiro que é executado. Notas:

- **Atualizações:** o nome da pasta contém a versão. Após uma [atualização](../installation/upgrading.md), altera a entrada para a nova
  pasta; caso contrário, continua a ser executada a CLI antiga (`contextindex --version` indica-o).
- **Ficheiros bloqueados:** remove a marca de transferência do arquivo **antes** de o extraíres (`Unblock-File .\contextindex-<version>-win-x64.zip`);
  caso contrário, o SmartScreen pode bloquear também `contextindex.exe` ([SmartScreen](../installation/windows.md#smartscreen)).
- **winget, Scoop, Chocolatey:** o ContextIndex não tem pacote nestes gestores. Usa o arquivo da versão ou, onde o SDK do .NET 11 estiver instalado,
  a [ferramenta .NET](#net-tool).
- **Serviço do Windows:** o serviço não precisa do `PATH` (inicia `web\ContextIndex.Web.exe` pelo seu caminho completo). O diretório de dados do
  serviço é `C:\ProgramData\ContextIndex`, e não o do teu utilizador: para trabalhar sobre ele, executa a CLI num terminal com privilégios elevados com
  `contextindex --data C:\ProgramData\ContextIndex info` ([contextindex service](./service.md)).

## Linux {#linux}

Para a tua própria conta (a [instalação no Linux](../installation/linux.md) extrai para `~/.local/opt`), cria uma ligação simbólica para o
executável em `~/.local/bin`:

```bash
mkdir -p ~/.local/bin
ln -sf ~/.local/opt/contextindex-<version>-linux-x64/cli/contextindex ~/.local/bin/contextindex
contextindex --help
```

A maioria das distribuições adiciona `~/.local/bin` ao `PATH` no início de sessão quando a pasta existe (o Debian e o Ubuntu através de `~/.profile`).
Se `contextindex` continuar a não ser encontrado, adiciona-a manualmente e recarrega o ficheiro (zsh: `~/.zprofile`):

```bash
echo 'export PATH="$HOME/.local/bin:$PATH"' >> ~/.profile
. ~/.profile
```

Para todas as contas, e para um servidor instalado como [serviço systemd](../installation/linux.md#3-install-as-a-server-systemd-system-service),
cria a ligação em `/usr/local/bin`. Com a ligação `current` dessa estrutura, o comando acompanha todas as atualizações:

```bash
sudo ln -sf /opt/contextindex/current/cli/contextindex /usr/local/bin/contextindex
sudo -u contextindex contextindex --data /var/lib/contextindex info
```

Notas:

- **Torna-o executável:** o arquivo preserva o bit de execução. Se o ficheiro o tiver perdido (por exemplo, depois de ser copiado através do Windows),
  a shell responde <span class="ci-msg">Permission denied</span>: `chmod +x <folder>/cli/contextindex`.
- **Cria uma ligação, não copies** o executável: este carrega o runtime e as bibliotecas a partir da sua própria pasta.
- **O utilizador do serviço:** o serviço systemd é executado como o utilizador `contextindex`, com o diretório de dados `/var/lib/contextindex`. A unidade
  inicia o anfitrião web pelo seu caminho completo e não precisa do `PATH`. A CLI lê apenas variáveis de ambiente e `--data`: executa-a como
  utilizador do serviço com `--data /var/lib/contextindex`, como acima ([Executa a CLI como utilizador do serviço](../installation/linux.md#3-install-as-a-server-systemd-system-service)).
- `ls -l "$(command -v contextindex)"` mostra para onde aponta a ligação; após uma atualização sem a ligação `current`, cria a ligação para a nova pasta.

## macOS {#macos}

O arquivo para macOS destina-se a **Apple Silicon** (`osx-arm64`, M1 e posteriores; `uname -m` apresenta `arm64`). Não existe arquivo nem pacote de
ferramenta .NET para Macs Intel: o ONNX Runtime não tem nenhuma compilação para Macs Intel posterior à 1.23.2, pelo que o servidor e a respetiva CLI não
são compilados para estes. Um Mac Intel pode usar o [agente cliente](../installation/client-agent.md) com um servidor noutro computador
([Requisitos do sistema](../getting-started/system-requirements.md#windows-arm64-and-intel-macs)).

1. **Remove a quarentena.** Os navegadores marcam os ficheiros transferidos e o Gatekeeper recusa-se então a executar a CLI e as respetivas bibliotecas
   nativas (os binários têm uma assinatura ad hoc, mas não são notarizados). Depois de [verificar a transferência](../installation/verify-download.md),
   remove a marca de toda a pasta:

   ```bash
   xattr -dr com.apple.quarantine ~/Applications/ContextIndex/contextindex-<version>-osx-arm64
   ```

   Os arquivos transferidos com `curl` ou `gh release download` não têm esta marca ([Gatekeeper e quarentena](../installation/macos.md#gatekeeper-and-quarantine)).
2. **Cria uma ligação para o executável** numa pasta que esteja no `PATH`:

   ```bash
   mkdir -p ~/.local/bin
   ln -sf ~/Applications/ContextIndex/contextindex-<version>-osx-arm64/cli/contextindex ~/.local/bin/contextindex
   ```

3. **Adiciona `~/.local/bin` ao `PATH`** se ainda não estiver lá (o zsh é a shell predefinida do macOS), abre um novo terminal e verifica:

   ```bash
   echo 'export PATH="$HOME/.local/bin:$PATH"' >> ~/.zprofile
   contextindex --help
   ```

   Para todas as contas, cria antes a ligação em `/usr/local/bin` (`sudo mkdir -p /usr/local/bin` e, em seguida, `sudo ln -sf … /usr/local/bin/contextindex`);
   esta pasta está no `PATH` de todos os terminais.

As aplicações iniciadas a partir da Dock ou do Finder (Claude Desktop, editores) não leem `~/.zprofile`. Se uma dessas aplicações não encontrar
`contextindex`, indica o caminho completo do executável na respetiva configuração MCP.

## Docker {#docker}

A imagem do contentor tem a CLI no seu `PATH`: `/usr/local/bin/contextindex` executa `dotnet /app/cli/contextindex.dll` com o ambiente do
contentor, pelo que usa o mesmo diretório de dados (`/data`) e a mesma base de dados que a aplicação web. Executa-a dentro do contentor, não no
anfitrião:

```bash
# in the folder of the Compose file (service name contextindex)
docker compose exec contextindex contextindex --help
docker compose exec contextindex contextindex info

# any container (docker ps shows its name)
docker exec -it <container> contextindex info
```

Com `compose.release.yaml`, acrescenta `-f compose.release.yaml` a seguir a `docker compose`. Para o servidor MCP em stdio de um agente de programação
no anfitrião, desativa o terminal com `-T` (`docker compose exec -T contextindex contextindex mcp`) ou liga o agente remotamente
([ContextIndex em Docker](../mcp/connect-a-client.md#docker)). Para ter um comando curto no anfitrião, define um alias:

```bash
alias contextindex='docker compose -f /path/to/compose.yaml exec contextindex contextindex'
```

## Como ferramenta .NET {#net-tool}

Onde o SDK do .NET 11 estiver instalado, a CLI pode ser instalada como ferramenta .NET a partir dos pacotes `ContextIndex.Cli*.nupkg` da versão
([Referência da CLI: Como ferramenta .NET](./index.md#net-tool)):

```bash
dotnet tool install -g ContextIndex.Cli --version <version> --source <folder with the packages>
```

As ferramentas globais ficam em `~/.dotnet/tools` (Windows `%USERPROFILE%\.dotnet\tools`). O instalador do SDK do .NET para Windows adiciona essa
pasta ao `PATH`; no Linux e no macOS, `dotnet tool install -g` indica como adicioná-la quando falta. Adiciona-a, se necessário
(`export PATH="$PATH:$HOME/.dotnet/tools"` em `~/.profile` ou `~/.zprofile`), e abre um novo terminal.

## Programadores: compilar a partir do código-fonte {#from-source}

Numa cópia local do código-fonte, `dotnet run --project src/ContextIndex.Cli -- <command>` executa a CLI sem a instalar. Para ter o comando simples
`contextindex` (e para os agentes de programação, que desistem quando `dotnet run` compila primeiro), cria o pacote do projeto e instala-o como
ferramenta .NET global. Uma compilação a partir do código-fonte tem a versão de desenvolvimento `<next version>-dev` (por exemplo, `0.9.0-dev`;
`contextindex --version` acrescenta o commit: `0.9.0-dev+<commit>`).

**Windows:**

```powershell
dotnet pack src/ContextIndex.Cli -c Release -o artifacts/cli-tool
dotnet tool install -g ContextIndex.Cli.win-x64 --source artifacts/cli-tool --version 0.9.0-dev
contextindex --help
```

No Windows, a compilação usa a variante DirectML do ONNX Runtime (embeddings na GPU), que só existe para Windows. Por isso, `dotnet pack` escreve
apenas `ContextIndex.Cli.win-x64.<version>.nupkg` e comunica erros para as outras plataformas (`win-arm64`, `linux-x64`, `linux-arm64`, `osx-arm64`); ainda
assim, o pacote pode ser usado. Instala-o pelo seu próprio nome, `ContextIndex.Cli.win-x64`. Com `-p:ContextIndexDirectML=false`, o pack escreve
os seis pacotes (com a variante para CPU do ONNX Runtime) e `dotnet tool install -g ContextIndex.Cli …` funciona como com uma versão publicada.

**Linux e macOS:**

```bash
dotnet pack src/ContextIndex.Cli -c Release -o artifacts/cli-tool
dotnet tool install -g ContextIndex.Cli --source artifacts/cli-tool --version 0.9.0-dev
contextindex --help
```

Aqui, a compilação usa a variante para CPU do ONNX Runtime e o pack escreve o pacote principal `ContextIndex.Cli.<version>.nupkg` e um pacote
por plataforma; `dotnet tool install` escolhe o deste computador.

**Após recompilar:** `dotnet tool update` só instala uma versão diferente; com a mesma versão `-dev`, responde
<span class="ci-msg">Tool 'contextindex.cli.win-x64' (version '0.9.0-dev') is already installed.</span> Desinstala e instala novamente:

```bash
dotnet tool uninstall -g ContextIndex.Cli.win-x64     # Linux and macOS: ContextIndex.Cli
dotnet tool install -g ContextIndex.Cli.win-x64 --source artifacts/cli-tool --version 0.9.0-dev
```

Quando a versão muda (uma nova versão publicada ou um novo prefixo de versão), `dotnet tool update -g <package> --source <folder> --version <version>`
substitui a ferramenta. Só um pacote pode fornecer o comando: instalar `ContextIndex.Cli` enquanto `ContextIndex.Cli.win-x64` estiver
instalado falha com <span class="ci-msg">Command 'contextindex' conflicts with an existing command from another tool.</span>
`dotnet tool list -g` mostra o que está instalado. Mantém a ferramenta na mesma versão do anfitrião web com que a utilizas
([Regras do esquema](./index.md#schema-rules)).

## Resolução de problemas {#troubleshooting}

| Problema | Causa | Solução |
|---|---|---|
| <span class="ci-msg">'contextindex' is not recognized …</span> ou <span class="ci-msg">command not found</span> | A CLI não está no `PATH`, ou o terminal foi aberto antes da alteração. | Adiciona-a ([Windows](#windows), [Linux](#linux), [macOS](#macos)) e abre um novo terminal. Ou chama-a pelo caminho completo. |
| O terminal encontra-a, mas o agente de programação não (*command not found*, *ENOENT*, *failed to start*) | O agente (ou a aplicação em que é executado) foi iniciado antes da alteração ou, sendo uma aplicação de ambiente de trabalho, não lê o perfil da shell. | Reinicia o agente. Caso contrário, indica o caminho completo de `contextindex(.exe)` na respetiva configuração MCP ([Ligar um agente de programação](../mcp/connect-a-client.md)). |
| É executada uma versão antiga | Uma entrada ou ligação antiga no `PATH`, ou duas instalações (arquivo e ferramenta .NET): prevalece a primeira no `PATH`. | `contextindex --version`; `Get-Command contextindex -All` (PowerShell), `where.exe contextindex` ou `type -a contextindex` mostram todas as correspondências. Remove a antiga. |
| <span class="ci-msg">Permission denied</span> (Linux, macOS) | Falta o bit de execução. | `chmod +x <folder>/cli/contextindex` |
| O macOS recusa-se a abri-la, ou as respetivas bibliotecas não carregam | A marca de quarentena da transferência. | `xattr -dr com.apple.quarantine <folder>` ([macOS](#macos)) |
| A CLI vê projetos diferentes dos da aplicação web, ou nenhum projeto | Usa outro diretório de dados ou outra base de dados. | `contextindex info` mostra `dataDirectory` e `database`; consulta [Que pasta de dados](#data-directory). |

### Que pasta de dados a CLI usa {#data-directory}

A CLI trabalha sobre o **mesmo diretório de dados** que o servidor, escolhido pela mesma ordem: `--data <dir>`, depois
`ContextIndex__DataDirectory`, depois `CONTEXTINDEX_DATA` e, por fim, a predefinição da plataforma (Windows `%LOCALAPPDATA%\ContextIndex`, macOS
`~/Library/Application Support/ContextIndex`, Linux `~/.local/share/contextindex`). Lê apenas variáveis de ambiente e `--data`, e não
`appsettings.json`. Um servidor com outro diretório de dados (um serviço, uma pasta configurada, PostgreSQL) precisa dos mesmos valores para a CLI:
`--data` ou as variáveis ([O diretório de dados](./index.md#the-data-directory), [Configuração](./index.md#configuration)).

### Modo local ou remoto {#local-or-remote}

Sem outras opções, a CLI é executada em **modo local**, diretamente sobre o diretório de dados deste computador. Para trabalhar com um servidor
noutro computador (ou com o que um servidor em execução mantém em memória), usa o **modo remoto**: `--server <url>` (ou `CONTEXTINDEX_SERVER`)
e uma chave de API em `CONTEXTINDEX_API_KEY` ou num ficheiro indicado com `--api-key-file`:

```bash
export CONTEXTINDEX_API_KEY=cix_…        # PowerShell: $env:CONTEXTINDEX_API_KEY = 'cix_…'
contextindex --server https://contextindex.example.com projects list
```

Detalhes: [Modo remoto e chaves de API](./remote-mode.md).

### Agentes de programação {#coding-agents}

As configurações MCP apresentadas em **Integrações e MCP**, e as de [Ligar um agente de programação](../mcp/connect-a-client.md), iniciam
`contextindex mcp`: através do caminho completo da CLI encontrada junto do servidor ou como o comando simples `contextindex`. O comando simples só
funciona quando a CLI está no `PATH` do processo do **agente**. Depois de a adicionares, reinicia o agente (e o editor ou a aplicação em que é
executado). Consulta [contextindex mcp](./mcp.md).

## Páginas relacionadas {#related-pages}

- [Referência da CLI](./index.md) e a [referência de comandos](./reference.mdx)
- [Instalar no Windows](../installation/windows.md), [Linux](../installation/linux.md), [macOS](../installation/macos.md), [Docker](../installation/docker.md)
- [Ligar um agente de programação](../mcp/connect-a-client.md)
- [Desinstalar](../installation/uninstall.md): remover a entrada do `PATH` ou a ligação

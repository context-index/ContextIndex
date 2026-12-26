---
title: Executar como serviço
description: "Executa o anfitrião web do ContextIndex como um serviço do Windows, um serviço systemd ou um daemon launchd: o comportamento do anfitrião sob um gestor de serviços, o diretório de dados de um serviço, a unidade systemd com o seu reforço de segurança e acesso à GPU, as atualizações e a utilização da CLI com um serviço."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

O anfitrião web é executado nativamente como um **serviço do Windows**, como um **serviço systemd** e como um **daemon launchd** (macOS). O anfitrião deteta
os serviços do Windows e o systemd; quando é iniciado a partir de uma consola, em Docker, pelo launchd ou por testes, mantém o seu comportamento de consola, que é também
o que o launchd precisa (abaixo).

| Plataforma | Registar com | Exemplo no pacote da versão |
|---|---|---|
| Windows | [`contextindex service install`](../cli/service.md) num terminal com privilégios elevados | – |
| Linux (systemd) | [`contextindex service install`](../cli/service.md) como root, ou a unidade de exemplo manualmente | `contrib/systemd/contextindex.service` |
| macOS (launchd) | [`contextindex service install`](../cli/service.md) como root (`sudo`), ou o exemplo manualmente | `contrib/launchd/local.contextindex.plist` |
| Docker | o contentor é o serviço: [Docker](../installation/docker.md) | – |

## Sob um gestor de serviços {#under-a-service-manager}

- **Serviço do Windows** (nome do serviço `ContextIndex`): o anfitrião comunica o arranque e a paragem ao Gestor de Controlo de Serviços. A sua raiz de conteúdo
  é a pasta de `ContextIndex.Web.exe` (o respetivo `appsettings.json` e os ficheiros estáticos), e não o diretório de trabalho do serviço,
  `C:\Windows\System32`. Os avisos e erros também são enviados para o Registo de Eventos (*Registos do Windows → Aplicação*, origem `ContextIndex`, registada por
  `service install`), incluindo o token de configuração de utilização única de uma nova instalação ([abaixo](#the-setup-token-of-a-new-service)).
- **systemd** (`Type=notify`): o anfitrião comunica que está pronto assim que começa a servir pedidos, pelo que `systemctl start` e `systemctl enable --now`
  aguardam por esse momento, e comunica `STOPPING` quando encerra. O seu registo é enviado para o journal com as prioridades corretas
  (`journalctl -u contextindex -p warning` mostra apenas avisos e erros).
- **launchd**: o anfitrião mantém o seu ciclo de vida de consola. O launchd para-o com `SIGTERM` (de forma controlada, dentro de `ExitTimeOut`, 45 segundos), a sua
  saída é enviada para o ficheiro de registo da lista de propriedades e o reinício pedido pela configuração inicial acontece dentro do processo.
- **A paragem** (`sc.exe stop`, `systemctl stop`, `launchctl bootout`, um encerramento do sistema) é controlada: as execuções de indexação em curso terminam como *Interrompidas* e as execuções
  em fila permanecem em fila até ao próximo arranque, dentro do tempo limite de encerramento de 30 segundos do anfitrião (`TimeoutStopSec=45` na unidade deixa margem para
  isso). Quando o Windows encerra, pode terminar um serviço mais cedo; as execuções que ainda estavam em curso são marcadas como *Interrompidas* no arranque seguinte.
- **Um reinício pedido pela configuração inicial** (depois de escolher a base de dados) termina o processo com o código de saída `75`, e o gestor
  de serviços volta a iniciá-lo: no Windows, através das ações de recuperação com *ações de falha em falhas sem encerramento inesperado*
  (`sc.exe failureflag ContextIndex 1`); em systemd, através de `Restart=on-failure`. `service install` e a unidade de exemplo definem ambos. Um
  serviço configurado sem estas definições permanece parado após esse passo: volta a iniciá-lo.

## O token de configuração de um novo serviço {#the-setup-token-of-a-new-service}

Uma nova instalação pede um **token de configuração** de utilização única na sua página de configuração, mesmo num navegador na mesma máquina
([Configuração inicial](../getting-started/first-run-setup#the-setup-token)). Um serviço não tem uma consola que possas consultar, por isso lê o token
no respetivo registo:

| Gestor de serviços | Onde encontrar o token |
|---|---|
| Serviço do Windows | Visualizador de Eventos → *Registos do Windows → Aplicação*, origem `ContextIndex` (um aviso: `ContextIndex has no users yet. First-run setup token: …`) |
| systemd | `journalctl -u contextindex` |
| launchd | `sudo tail -f /Library/Logs/ContextIndex/contextindex.log` (o ficheiro que a lista de propriedades indica em `StandardOutPath`) |
| Docker | `docker logs <container>` ou `docker compose logs contextindex` |

O token é válido durante 30 minutos. Para obter um novo, seleciona <span class="ci-ui" data-key="SetupTokenRequest">Pedir um novo token</span> na página de configuração (o token aparece
no registo), ou emite um no servidor **como a conta do serviço**, com o diretório de dados do serviço, para que seja emitido para a
instalação correta:

```bash
sudo -u contextindex /opt/contextindex/current/cli/contextindex setup-token --new --data /var/lib/contextindex   # Linux
sudo -u _contextindex /opt/contextindex/current/cli/contextindex setup-token --new --data "/Library/Application Support/ContextIndex"   # macOS
docker compose exec contextindex contextindex setup-token --new                                                  # Docker
```

No Windows, executa `contextindex setup-token --new` com `ContextIndex__DataDirectory` definido como o diretório de dados do serviço, numa
conta com permissão para o ler. Ou cria o administrador sem o navegador: `contextindex setup-admin <user>` (apresenta os
códigos de recuperação do administrador uma única vez). Detalhes: [Recuperação da palavra-passe → O token de configuração](./password-recovery#the-setup-token).

## Diretório de dados de um serviço {#data-directory-of-a-service}

Sem configuração, o [diretório de dados](./data-directory.md) é uma pasta da **conta** sob a qual o processo é executado:
`%LOCALAPPDATA%\ContextIndex` (Windows), `~/.local/share/contextindex` (Linux) ou `~/Library/Application Support/ContextIndex` (macOS).
Um serviço é executado sob outra conta (Windows: *LocalService*; Linux: o utilizador do sistema `contextindex`; macOS: o utilizador do sistema
`_contextindex`), pelo que a sua predefinição seria uma pasta
diferente (`C:\Windows\ServiceProfiles\LocalService\AppData\Local\ContextIndex`, o diretório pessoal do utilizador do sistema) com uma **instalação nova e
vazia**: sem os projetos, utilizadores e definições que criaste interativamente. Por isso:

- `service install`, o exemplo systemd e o exemplo launchd definem sempre o diretório de dados explicitamente (`ContextIndex__DataDirectory`):
  `%ProgramData%\ContextIndex` no Windows, `/var/lib/contextindex` no Linux, `/Library/Application Support/ContextIndex` no macOS
  (`--data <dir>` permite escolher outro).
- `service install` indica se esse diretório já contém uma instalação e, quando não contém mas o diretório de dados predefinido da tua conta
  contém, indica que o serviço **não** utilizará a tua instalação.
- Um serviço executado sem um diretório de dados configurado regista um aviso em cada arranque (Registo de Eventos ou journal). O aviso identifica o diretório
  utilizado e indica se aí foi criada uma instalação nova e vazia.

### Instalação existente {#existing-installation}

Para continuar a disponibilizar a instalação que criaste interativamente, executa o serviço sob a tua própria conta com o teu diretório de dados,
ou move a instalação para o diretório de dados do serviço.

**A tua própria conta:**

- **Windows:** `contextindex service install --data "$env:LOCALAPPDATA\ContextIndex" --no-start` (PowerShell, com privilégios elevados), depois define a tua
  conta no separador *Iniciar sessão* do serviço em `services.msc` (isto também concede o direito *Iniciar sessão como um serviço*) e inicia-o. Não
  o inicies antes: o conjunto de chaves dessa pasta só pode ser lido pela tua conta.
- **Linux:** `sudo contextindex service install --user <you> --data /home/<you>/.local/share/contextindex --web …`. A unidade mantém essa
  pasta com permissão de escrita apesar de `ProtectHome=read-only`.
- **macOS:** `sudo contextindex service install --user <you> --data "/Users/<you>/Library/Application Support/ContextIndex" --web …`;
  o daemon é então executado sob a tua conta, mesmo sem sessão iniciada. Ou utiliza um agente launchd, que é executado sob a tua conta enquanto tens sessão iniciada
  ([abaixo](#launch-agent)).

**Mover a instalação:** para o anfitrião interativo e copia todo o diretório de dados para o diretório de dados do serviço. Linux:

```bash
sudo cp -a ~/.local/share/contextindex/. /var/lib/contextindex/ && sudo chown -R contextindex: /var/lib/contextindex
```

macOS:

```bash
sudo cp -a ~/Library/Application\ Support/ContextIndex/. "/Library/Application Support/ContextIndex/" && sudo chown -R _contextindex:_contextindex "/Library/Application Support/ContextIndex"
```

No Windows, o conjunto de chaves (`keys\`) é encriptado com DPAPI para a conta que o criou, pelo que, depois de o copiar para outra conta, os utilizadores
têm de iniciar sessão novamente e as palavras-passe guardadas dos conectores de base de dados têm de ser introduzidas novamente. Com um certificado Data Protection
(`ContextIndex__DataProtection__CertificatePath`), o conjunto de chaves pode ser movido com a pasta em qualquer plataforma.

### A CLI com um serviço {#the-cli-next-to-a-service}

Os comandos da CLI para uma instalação de serviço precisam do respetivo diretório de dados: `contextindex --data <service data directory> …`. No Linux e no macOS,
executa-os como o utilizador do serviço, para que os novos ficheiros lhe pertençam:

```bash
sudo -u contextindex /opt/contextindex/current/cli/contextindex --data /var/lib/contextindex info                                # Linux
sudo -u _contextindex /opt/contextindex/current/cli/contextindex --data "/Library/Application Support/ContextIndex" info      # macOS
```

No Windows, o conjunto de chaves pertence à conta do serviço; utiliza a interface web para tudo o que envolva segredos guardados. Consulta
[Referência da CLI](../cli/index.md#the-data-directory).

## Serviço do Windows {#windows-service}

Num terminal com **privilégios elevados** (*Executar como administrador*; sem eles, o comando para e indica o motivo), com o pacote da versão extraído para uma
pasta acessível a toda a máquina (a conta do serviço não consegue ler pastas dentro dos perfis de utilizador):

```powershell
& "C:\Program Files\ContextIndex\contextindex-1.2.3-win-x64\cli\contextindex.exe" service install
contextindex service status       # state, start type, account, executable, data directory, Event Log source (exit code 0 = running)
contextindex service uninstall    # stops it (gracefully) and removes it; the data directory is kept
```

`service install` utiliza `web\ContextIndex.Web.exe` junto da pasta `cli\` (`--web <path>` para outro caminho) e:

1. cria o diretório de dados (`--data`, predefinição `C:\ProgramData\ContextIndex`) com acesso apenas para SYSTEM, Administradores e a
   conta do serviço (um diretório existente mantém as suas permissões e é adicionada a conta do serviço);
2. regista o serviço com `sc.exe create`: arranque *Automático (Início Atrasado)*, conta `NT AUTHORITY\LocalService` (`--account
   NetworkService` ou `LocalSystem`; uma conta de utilizador pode ser definida posteriormente em `services.msc`, no separador *Iniciar sessão*) e ações de recuperação: reiniciar após
   5 s, 30 s e depois a cada 60 s (`sc.exe failure ContextIndex reset= 86400 actions= restart/5000/restart/30000/restart/60000`,
   `sc.exe failureflag ContextIndex 1`);
3. define o ambiente do serviço `ContextIndex__DataDirectory=<data directory>` (o valor de registo `Environment` do serviço);
4. regista a origem do Registo de Eventos `ContextIndex` e inicia o serviço.

As restantes definições são colocadas no mesmo valor `Environment` (um `NAME=value` por linha, por exemplo `ASPNETCORE_URLS=http://127.0.0.1:5200`) ou
em `web\appsettings.json`.

- **Partilhas de rede.** *LocalService* acede à rede anonimamente; as pastas de origem numa partilha de rede precisam de `--account NetworkService`
  (a conta do computador) ou de uma conta de utilizador.
- **As pastas de origem locais** que não possam ser lidas por todos os utilizadores precisam de conceder acesso de leitura à conta do serviço:
  `icacls C:\repos /grant "NT AUTHORITY\LocalService:(OI)(CI)RX"`.
- **Atualização:** extrai a nova versão para a sua própria pasta e depois executa

  ```powershell
  sc.exe stop ContextIndex
  sc.exe config ContextIndex binPath= "\"C:\Program Files\ContextIndex\contextindex-1.2.4-win-x64\web\ContextIndex.Web.exe\""
  sc.exe start ContextIndex
  ```

## Linux (systemd) {#linux-systemd}

Extrai cada versão para a sua própria pasta e faz com que `/opt/contextindex/current` aponte para a versão em utilização. Depois, como root:

```bash
sudo ln -sfn /opt/contextindex/contextindex-1.2.3-linux-x64 /opt/contextindex/current
sudo /opt/contextindex/current/cli/contextindex service install --web /opt/contextindex/current/web/ContextIndex.Web
contextindex service status                 # or: systemctl status contextindex
journalctl -u contextindex -f               # the log, with the one-time setup token of a new installation
sudo -u contextindex /opt/contextindex/current/cli/contextindex setup-token --new --data /var/lib/contextindex   # a new setup token
sudo /opt/contextindex/current/cli/contextindex service uninstall
```

`service install` cria o utilizador do sistema `contextindex` quando este não existe (`--user` para outro; `useradd --system`, sem shell de
início de sessão), adiciona-o ao grupo `render` (acesso à GPU, vê abaixo; `video` em sistemas sem `render`), cria o diretório de dados
(`--data`, predefinição `/var/lib/contextindex`, modo `0700`), escreve `/etc/systemd/system/contextindex.service` a partir da unidade de exemplo com
os caminhos desta instalação e executa `systemctl daemon-reload` e `systemctl enable --now contextindex.service`. Sem root, escreve
a unidade na pasta atual e apresenta estes comandos para execução com `sudo`. Passa `--web` com a ligação `current`, como acima: sem esta opção, a
unidade aponta para a pasta da versão a partir da qual a CLI é executada.

**Atualização:** extrai a nova versão, altera a ligação e executa `sudo systemctl restart contextindex`.

### A unidade {#the-unit}

`contrib/systemd/contextindex.service` também pode ser instalada manualmente; os seus comentários listam os comandos. As suas principais definições:

| Definição | Motivo |
|---|---|
| `Type=notify` | O anfitrião comunica que está pronto e que está a encerrar. |
| `User=contextindex`, `Group=contextindex` | Um utilizador do sistema dedicado, sem shell de início de sessão. |
| `WorkingDirectory=/opt/contextindex/current/web`, `ExecStart=/opt/contextindex/current/web/ContextIndex.Web` | O anfitrião web da versão em utilização. |
| `Environment=ContextIndex__DataDirectory=/var/lib/contextindex` | Sempre explícito (vê [acima](#data-directory-of-a-service)). |
| `StateDirectory=contextindex`, `StateDirectoryMode=0700` | O systemd cria o diretório de dados para o utilizador do serviço. |
| `CacheDirectory=contextindex`, `Environment=XDG_CACHE_HOME=/var/cache/contextindex` | Caches de bibliotecas nativas, por exemplo a cache de shaders Vulkan do Chat de IA. |
| `Restart=on-failure`, `RestartSec=5` | Reinicia após um encerramento inesperado e após o reinício pedido pela configuração inicial. |
| `TimeoutStopSec=45` | Margem para o encerramento controlado de 30 segundos. |

**Reforço de segurança:** `NoNewPrivileges`, `ProtectSystem=strict` com `ReadWritePaths=` definido para o diretório de dados, `ProtectHome=read-only`,
`PrivateTmp`, `UMask=0077`, sem capacidades (`CapabilityBoundingSet=`), `ProtectKernelTunables`, `ProtectKernelModules`,
`ProtectKernelLogs`, `ProtectControlGroups`, `ProtectHostname`, `RestrictNamespaces`, `RestrictRealtime`, `RestrictSUIDSGID`,
`LockPersonality` e `RestrictAddressFamilies=AF_UNIX AF_INET AF_INET6 AF_NETLINK`. `systemd-analyze security contextindex` atribui-lhe a classificação
3.8, *OK*.

As restantes definições são colocadas em linhas `Environment=`; os segredos, como uma cadeia de ligação PostgreSQL, devem ser colocados num `EnvironmentFile=` que
apenas root possa ler (a unidade tem um `EnvironmentFile=-/etc/contextindex/contextindex.env` comentado). Após uma alteração:
`sudo systemctl daemon-reload && sudo systemctl restart contextindex`.

- **As pastas de origem** têm de poder ser lidas pelo utilizador do serviço: `/srv/...` com permissões adequadas, ou concede-lhe acesso
  (`setfacl -R -m u:contextindex:rX /srv/repos`). Os diretórios pessoais permanecem apenas de leitura para esse utilizador e são frequentemente privados (modo `0750`).
- **Porta e modo:** `Environment=ASPNETCORE_URLS=http://127.0.0.1:5200`, `Environment=ContextIndex__DeploymentMode=Central`, … (consulta
  [Modos de implementação](./deployment-modes.mdx)).
- **PostgreSQL na mesma máquina:** adiciona `After=postgresql.service` à secção `[Unit]`.

### Acesso à GPU {#gpu-access}

O Chat de IA executa modelos locais numa GPU através de Vulkan ([A GPU não é utilizada](../troubleshooting/gpu-not-used.mdx)). A unidade
deliberadamente **não** utiliza `PrivateDevices=`, `ProtectClock=` (as versões mais antigas do systemd implementam esta opção com uma lista de dispositivos permitidos) ou
`DevicePolicy=`, que ocultariam `/dev/dri` e `/dev/nvidia*`, nem `MemoryDenyWriteExecute=` (o compilador JIT do .NET precisa que esta opção esteja desativada).

- O utilizador do serviço precisa de pertencer ao grupo proprietário dos nós de renderização: normalmente `render`; em sistemas mais antigos, `video` (`ls -l /dev/dri`;
  `sudo usermod -aG render contextindex`, ou `SupplementaryGroups=render` na unidade se o grupo existir). `service install` faz isto.
- O controlador proprietário da NVIDIA utiliza `/dev/nvidia*`, que normalmente é acessível a todos os utilizadores.
- Se ainda assim restringir os dispositivos (`DevicePolicy=closed`), permite explicitamente a GPU:

  ```ini
  DeviceAllow=char-drm rw
  DeviceAllow=/dev/nvidiactl rw
  DeviceAllow=/dev/nvidia0 rw
  DeviceAllow=/dev/nvidia-uvm rw
  ```

## macOS (launchd) {#macos-launchd}

Extrai cada versão para a sua própria pasta e faz com que `/opt/contextindex/current` aponte para a versão em utilização. Depois:

```bash
sudo ln -sfn /opt/contextindex/contextindex-1.2.3-osx-arm64 /opt/contextindex/current
sudo /opt/contextindex/current/cli/contextindex service install --web /opt/contextindex/current/web/ContextIndex.Web
contextindex service status                                   # or: launchctl print system/local.contextindex
sudo tail -f /Library/Logs/ContextIndex/contextindex.log      # the log, with the one-time setup token of a new installation
sudo /opt/contextindex/current/cli/contextindex service uninstall
```

`service install` precisa de root (sem ele, o comando para e indica o motivo). Cria o utilizador do sistema oculto `_contextindex` com `dscl` quando este não
existe (`--user` para outro; um grupo com o mesmo nome, sem shell de início de sessão, sem palavra-passe), cria o diretório de dados (`--data`,
predefinição `/Library/Application Support/ContextIndex`, modo `0700`) e o ficheiro de registo `/Library/Logs/ContextIndex/contextindex.log`
(legível apenas pelo utilizador do serviço, numa pasta que pertence a root), escreve `/Library/LaunchDaemons/local.contextindex.plist` a partir do
exemplo com os caminhos desta instalação e executa `launchctl enable` e `launchctl bootstrap system …`. O daemon inicia com o computador,
sem sessão iniciada. Passa `--web` com a ligação `current`, como acima: sem esta opção, a lista de propriedades aponta para a pasta da versão a partir da qual a CLI
é executada.

**Atualização:** extrai a nova versão, altera a ligação e executa `sudo launchctl kickstart -k system/local.contextindex`.

### A lista de propriedades {#the-property-list}

`contrib/launchd/local.contextindex.plist` também pode ser instalada manualmente; os seus comentários listam os comandos (o utilizador tem de existir). As suas principais
chaves:

| Chave | Motivo |
|---|---|
| `Label` `local.contextindex` | O nome do daemon para `launchctl` (`--name` altera-o para `local.<name>`). |
| `ProgramArguments`, `WorkingDirectory` | O anfitrião web da versão em utilização (`/opt/contextindex/current/web`). |
| `UserName`, `GroupName` `_contextindex` | Um utilizador do sistema oculto, sem shell de início de sessão. |
| `EnvironmentVariables`: `ContextIndex__DataDirectory` | Sempre explícito (vê [acima](#data-directory-of-a-service)). |
| `EnvironmentVariables`: `PATH` | O `PATH` próprio do launchd não inclui as pastas do Homebrew; este encontra o Git instalado com o Homebrew. |
| `Umask` `63` (`0077`) | Os novos ficheiros só podem ser lidos pelo utilizador do serviço. |
| `RunAtLoad`, `KeepAlive` com `SuccessfulExit` `false` | Inicia com o computador e reinicia após um encerramento inesperado ou uma saída com código diferente de zero (também o código de saída `75` após uma atualização na aplicação), mas não após uma paragem normal. |
| `ExitTimeOut` `45` | Margem para o encerramento controlado de 30 segundos. |
| `StandardOutPath`, `StandardErrorPath` | O ficheiro de registo. |

As restantes definições são colocadas em `EnvironmentVariables` (por exemplo `ASPNETCORE_URLS`). Após uma alteração:
`sudo launchctl bootout system/local.contextindex` e depois `sudo launchctl bootstrap system /Library/LaunchDaemons/local.contextindex.plist`.

- **As pastas de origem** têm de poder ser lidas pelo utilizador do serviço (por exemplo `sudo chmod -R +a "_contextindex allow read,list,search,readattr,file_inherit,directory_inherit" /path/to/repos`).
  O macOS também protege a Secretária, os Documentos, as Descargas, o iCloud Drive e os volumes externos: um daemon não os consegue ler sem *Acesso total ao
  disco* para `ContextIndex.Web` (*Definições do Sistema → Privacidade e segurança*). Mantém os repositórios que o daemon indexa noutro local, por
  exemplo em `/Users/Shared` ou `/opt`.
- **GPU:** o Chat de IA utiliza Metal em Apple Silicon; não é necessário pertencer a nenhum grupo.

### Agente launchd {#launch-agent}

Para executar o ContextIndex sob o **teu** utilizador enquanto tens sessão iniciada (o teu diretório de dados, os teus repositórios, sem um utilizador separado), escreve antes
um agente launchd: [Arrancar ao iniciar sessão (launchd)](../installation/macos.md#4-start-at-login-launchd). `contextindex service` gere apenas o
daemon.

## Em vez de um serviço: o ícone de notificação (Windows) {#tray-icon}

Um serviço do Windows não pode mostrar um ícone: é executado numa sessão sem ambiente de trabalho. Num computador em que alguém trabalha, [`contextindex tray`](../cli/reference.mdx#tray) é a alternativa: o anfitrião web é executado como um processo normal do utilizador com sessão iniciada, arranca no início de sessão e é parado e iniciado a partir do seu ícone na área de notificação ([como configurar](../installation/windows.md#5-start-automatically-at-sign-in)). Só funciona enquanto tens a sessão iniciada e usa o teu próprio diretório de dados. Para um servidor sem sessão de ambiente de trabalho, instala o serviço.

## Páginas relacionadas {#related-pages}

- [contextindex service](../cli/service.md): o comando, as suas opções, a saída e os códigos de saída.
- [O diretório de dados](./data-directory.md) e [Modos de implementação](./deployment-modes.mdx).
- Instalação em [Windows](../installation/windows.md), [Linux](../installation/linux.md) e [macOS](../installation/macos.md).
- [Atualização](../installation/upgrading.md).

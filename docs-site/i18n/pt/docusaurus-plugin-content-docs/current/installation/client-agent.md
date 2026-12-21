---
title: "Agente cliente"
description: "Instala o agente cliente no Windows, no macOS ou no Linux, liga-o com um código de registo de utilização única, adiciona pastas, mantém-nas sincronizadas e resolve os problemas habituais."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

O **agente cliente** (`contextindex-agent`) é executado no computador de um colaborador e sincroniza as pastas escolhidas com
**projetos pessoais** num servidor ContextIndex. Só o proprietário pode pesquisar um projeto pessoal; os administradores veem contagens e
armazenamento, nunca nomes, caminhos ou conteúdo. Esta página instala o agente, liga-o e adiciona pastas. O que o painel mostra é
descrito em [Agente cliente](../user-guide/client-agent), e cada comando em [Referência do agente cliente](../cli/agent).

Antes de começar:

- O servidor é executado no modo **Central** e um administrador **ligou o agente cliente** e permite-te utilizá-lo
  ([Agentes cliente](../administration/client-agents)). Está desligado por predefinição. Quando está ligado, <span class="ci-ui" data-key="NavClientAgent">Agente cliente</span> aparece na
  barra lateral do painel (endereço `/account/agent`).
- O servidor está acessível por **HTTPS** a partir do teu computador. O HTTP simples só é aceite para um servidor no mesmo computador
  (endereço de loopback), para testes.

## Transferência {#download}

Cada versão do ContextIndex no [GitHub](https://github.com/context-index/ContextIndex/releases) tem um arquivo do agente por
plataforma. A página do painel tem ligações para os arquivos da versão do teu servidor e oferece primeiro o habitual para o teu sistema operativo
(`win-x64`, `osx-arm64`, `linux-x64`); no Windows em ARM ou num Mac Intel, escolhe o teu na lista. O agente tem todas as funcionalidades nas
seis plataformas. Num Mac Intel, o agente é a única parte do ContextIndex: o servidor é executado noutro computador
([Requisitos do sistema](../getting-started/system-requirements#windows-arm64-and-intel-macs)).

| Plataforma | Arquivo |
|---|---|
| Windows (x64) | `contextindex-agent-<version>-win-x64.zip` |
| Windows em ARM (ARM64) | `contextindex-agent-<version>-win-arm64.zip` |
| macOS (Apple Silicon) | `contextindex-agent-<version>-osx-arm64.tar.gz` |
| macOS (Intel) | `contextindex-agent-<version>-osx-x64.tar.gz` |
| Linux (x64) | `contextindex-agent-<version>-linux-x64.tar.gz` |
| Linux (ARM64) | `contextindex-agent-<version>-linux-arm64.tar.gz` |
| Instalador do Windows (x64) | `contextindex-agent-<version>-win-x64.msi` |
| Instalador do Windows (ARM64) | `contextindex-agent-<version>-win-arm64.msi` |

Para o macOS e o Linux existem também pacotes de instalação (`.pkg`, `.deb`, `.rpm`) que configuram o agente para todos os utilizadores
do computador, o executam em segundo plano e adotam uma configuração do computador definida pela equipa de TI ou por um MDM:
[Pacotes do agente cliente para macOS e Linux](./client-agent-macos-linux).

Cada arquivo contém um executável autónomo (`contextindex-agent`, no Windows `contextindex-agent.exe`; não requer instalação do
.NET), um `README.md` curto, os ficheiros de licença e `VERSION`. O `SHA256SUMS.txt` da versão enumera a soma de verificação de cada
arquivo; verifica-a antes de executares o agente ([Verificar uma transferência](./verify-download)):

```bash
sha256sum -c SHA256SUMS.txt --ignore-missing        # Linux; macOS: shasum -a 256 -c SHA256SUMS.txt --ignore-missing
```

```powershell
Get-FileHash .\contextindex-agent-<version>-win-x64.zip -Algorithm SHA256   # compare com a respetiva linha em SHA256SUMS.txt
```

### A partir do teu servidor {#download-from-server}

Quando o teu administrador guardou o agente no servidor, a página do painel oferece os respetivos instaladores (`.msi`, `.pkg`, `.deb`,
`.rpm`) e arquivos a partir do servidor, com o mesmo `SHA256SUMS.txt`. Ao lado, **Ficheiro de definições para o instalador** transfere
`contextindex-agent.json` com o endereço do servidor (e, se o pedires, um código de registo de utilização única); coloca-o junto ao
instalador antes de o executar.

## Instalação {#install}

O agente é executado para o utilizador do sistema operativo com sessão iniciada; não requer direitos de administrador.

**Windows, com o instalador**: executa `contextindex-agent-<version>-win-x64.msi` (ARM64: `contextindex-agent-<version>-win-arm64.msi`). Instala o agente para ti (sem direitos de
administrador) em `%LOCALAPPDATA%\Programs\ContextIndex Agent`, adiciona-o ao teu `PATH` e inicia-o em segundo plano em cada início
de sessão ([Executar em segundo plano](#background)). O pacote não tem assinatura de código: se o SmartScreen pedir confirmação,
verifica a soma de verificação e, em seguida, seleciona **Mais informações → Executar mesmo assim**. Administradores que o instalam
em muitos computadores: [Implementar o agente cliente](./client-agent-rollout).

**Windows, a partir do arquivo** (PowerShell):

```powershell
Unblock-File .\contextindex-agent-<version>-win-x64.zip
Expand-Archive .\contextindex-agent-<version>-win-x64.zip "$env:LOCALAPPDATA\Programs"
$dir = "$env:LOCALAPPDATA\Programs\contextindex-agent-<version>-win-x64"
[Environment]::SetEnvironmentVariable("Path", [Environment]::GetEnvironmentVariable("Path", "User") + ";$dir", "User")
```

Abre depois um novo terminal. `Unblock-File` remove a marca «transferido da Internet», pelo que o
[SmartScreen](./verify-download#windows-smartscreen) não pede confirmação no primeiro início.

**macOS** (num Mac Intel, `osx-x64` em vez de `osx-arm64`):

```bash
tar -xzf contextindex-agent-<version>-osx-arm64.tar.gz
mkdir -p ~/.local/bin && cp contextindex-agent-<version>-osx-arm64/contextindex-agent ~/.local/bin/
xattr -d com.apple.quarantine ~/.local/bin/contextindex-agent 2>/dev/null || true
```

O executável tem uma assinatura ad hoc, mas não é notarizado; o comando `xattr` remove a marca de quarentena que uma transferência
pelo navegador define ([macOS Gatekeeper](./verify-download#macos-gatekeeper)). Adiciona `~/.local/bin` ao teu `PATH`, se ainda não
estiver incluído.

**Linux**:

```bash
tar -xzf contextindex-agent-<version>-linux-x64.tar.gz
install -D -m 0755 contextindex-agent-<version>-linux-x64/contextindex-agent ~/.local/bin/contextindex-agent
```

Verifica a instalação com `contextindex-agent --version`.

### Como ferramenta .NET {#net-tool}

Nas máquinas onde o SDK do .NET 11 está instalado (máquinas de desenvolvimento), o agente também pode ser instalado como ferramenta .NET, tal como a
[CLI](../cli/index.md#net-tool). Cada versão inclui `ContextIndex.Agent.<version>.nupkg` (o pacote que se indica) e um pacote por
plataforma, `ContextIndex.Agent.<rid>.<version>.nupkg` para `win-x64`, `win-arm64`, `linux-x64`, `linux-arm64`, `osx-x64` e `osx-arm64`.
Transfere o primeiro e o da tua plataforma para uma única pasta, verifica-os com o `SHA256SUMS.txt` e, em seguida:

```bash
dotnet tool install -g ContextIndex.Agent --source ./downloads --version <version>
contextindex-agent --version
```

É o mesmo programa que se encontra nos arquivos, mas dependente da framework: é executado no runtime do .NET 11 incluído no SDK, e
`dotnet tool update -g ContextIndex.Agent --source ./downloads --version <newer version>` atualiza-o. O registo, as pastas e as
definições são os mesmos que com o arquivo.

## Ligar o computador {#enroll}

1. No painel, abre <span class="ci-ui" data-key="NavClientAgent">Agente cliente</span> e seleciona <span class="ci-ui" data-key="AgentCreateCode">Criar c&#243;digo de registo</span>. O código é apresentado
   apenas uma vez, funciona uma única vez e expira após alguns minutos (15 por predefinição).
2. Executa o comando que a página apresenta, com o endereço do teu servidor:

   ```bash
   contextindex-agent enroll https://contextindex.example.org --code XXXX-XXXX-XXXX
   ```

   `--name` define o nome do dispositivo apresentado no painel (predefinição: o nome do computador). Sem `--code`, o agente pede o
   código, para que este não fique no histórico da shell.

O agente guarda o seu **token do dispositivo** no armazenamento protegido do teu utilizador do sistema operativo (DPAPI no Windows; no
macOS e no Linux, um ficheiro que só o utilizador pode ler) e nunca guarda o código. Recebes uma notificação no painel quando um
dispositivo é ligado à tua conta; os teus dispositivos são listados em <span class="ci-ui" data-key="AgentDevicesTitle">Os meus dispositivos</span>, onde lhes podes mudar o nome ou revogá-los.

### Ligar no navegador {#enroll-browser}

Sem código, o agente liga-se através do teu navegador:

```bash
contextindex-agent enroll https://contextindex.example.org
```

Apresenta um código curto e abre a página do painel **Aprovar um computador**; inicia sessão, verifica o código e aprova. O agente
recebe então o seu token de dispositivo e continua. `--browser` pede isto explicitamente (por exemplo, num script com a entrada
redirecionada), `--no-open` apenas imprime o endereço e o código (para uma shell remota).

## Adicionar pastas {#add-folders}

```bash
contextindex-agent add ~/src/my-app                      # um novo projeto pessoal com o nome da pasta
contextindex-agent add ~/notes --project "Team notes"    # um novo projeto pessoal com este nome
contextindex-agent add ~/src/api --project u-abcd2345ef  # outra pasta de um dos seus projetos pessoais
```

Só chegam ao servidor o nome da pasta, um identificador aleatório e o remoto Git sem credenciais, nunca o caminho local. O servidor
decide que ficheiros são indexados (`.gitignore`, as suas exclusões, extensões e limite de tamanho) e envia estas regras ao agente,
pelo que os ficheiros que o servidor não indexaria nunca são carregados.

## Sincronização {#sync}

```bash
contextindex-agent sync     # carrega uma vez as alterações de todas as pastas e termina
contextindex-agent run      # continua em execução: vigia as pastas, sincroniza alguns segundos depois de as alterações estabilizarem; pare com Ctrl+C
```

A primeira sincronização carrega todos os ficheiros selecionados; as sincronizações seguintes enviam apenas o que foi alterado,
renomeado ou eliminado. O conteúdo que o servidor já tem nunca é carregado duas vezes, e um carregamento interrompido é retomado. Após
uma sincronização, o servidor indexa a pasta na sua faixa própria para projetos pessoais (por predefinição, cerca de um minuto após a
última sincronização); depois disso, encontra-la na pesquisa, no chat de IA e através do MCP.

**Sincronização com reconhecimento do Git.** Quando uma pasta é uma cópia de trabalho Git de um repositório que também é um projeto da
empresa no servidor (indexado a partir da cópia desse repositório que o servidor tem) e podes ler esse projeto, o agente indica os commits
em que a tua cópia de trabalho se baseia, e o servidor obtém da sua própria cópia todos os ficheiros que não alteraste, em vez de os pedir.
Só é carregado o que difere (as tuas alterações, ficheiros novos), o que poupa a maior parte do primeiro carregamento de um repositório
grande. Para isso, apenas os identificadores dos commits saem do teu computador. Nada é obtido de um projeto que não podes ler, nem para um
ficheiro que esse projeto não indexa.

`contextindex-agent status` apresenta o servidor, a tua conta, o dispositivo, cada pasta com as alterações pendentes, os ficheiros
ignorados e o estado do índice, bem como o teu armazenamento. `contextindex-agent pause` e `resume` param e retomam a sincronização de
uma pasta.

**Sem ligação** (sem rede, com a VPN desligada, com o servidor em baixo ou ocupado), `run` continua a vigiar as tuas pastas: regista no
teu computador os ficheiros alterados (apenas caminhos e hashes, nunca conteúdo), e `status` apresenta-os como alterações em fila, com o
momento desde o qual o servidor não responde. Uma pasta neste estado está *em espera*, não em erro. Quando a rede muda (por exemplo,
quando a VPN liga), o agente tenta novamente de imediato; caso contrário, volta a tentar após pausas cada vez mais longas, até 15
minutos. Antes de voltar a carregar o que quer que seja, obtém as regras atuais do servidor, para que as exclusões ou uma análise de
segredos mais rigorosa definidas entretanto se apliquem também às alterações em fila.

O que o agente nunca carrega, comunicando-o em alternativa:

- **Ficheiros que parecem conter segredos** (chaves, tokens, palavras-passe em ficheiros de configuração). Retira o segredo da pasta ou
  exclua o ficheiro; nada dele sai do computador.
- **Marcadores de posição da nuvem** (no Windows, ficheiros do OneDrive e do Dropbox que só existem online), para que uma sincronização
  não os transfiras.
- **Ficheiros bloqueados** (abertos em modo exclusivo noutro programa); são recolhidos na sincronização seguinte.
- **Ficheiros acima do limite de tamanho** e ficheiros com nomes que o servidor não consegue guardar (por exemplo, dois nomes que só
  diferem na normalização Unicode).

## Executar em segundo plano {#background}

`run` só continua a funcionar enquanto o respetivo terminal estiver aberto. Para sincronizar sem um terminal, deixa o agente
iniciar em segundo plano em cada início de sessão do teu utilizador do sistema operativo:

```bash
contextindex-agent autostart install --start   # configura o arranque em segundo plano e inicia já o agente
contextindex-agent autostart status            # instalado? em execução? que executável?
contextindex-agent autostart uninstall         # para o agente e remove o arranque em segundo plano
```

| | Arranque em segundo plano |
|---|---|
| Windows | uma tarefa agendada `ContextIndex Agent (<your user SID>)` no início de sessão, sem janela (o instalador do Windows cria-a) |
| macOS | um LaunchAgent `~/Library/LaunchAgents/local.contextindex.agent.plist` |
| Linux | uma unidade de utilizador do systemd `~/.config/systemd/user/contextindex-agent.service` |

O agente em segundo plano executa `contextindex-agent run --background`: escreve apenas no seu ficheiro de registo, é executado com
prioridade baixa e nunca termina por si próprio. Enquanto o computador não estiver ligado, aguarda o registo; depois de o servidor
recusar o dispositivo, aguarda um novo registo. Só é executado um agente por utilizador do sistema operativo, pelo que um `run` num
terminal termina de imediato enquanto o agente em segundo plano estiver em execução. Instala o arranque em segundo plano a partir da
localização final do executável: é esse o ficheiro que é iniciado. No Linux, a unidade de utilizador é executada enquanto tiveres sessão
iniciada; `loginctl enable-linger` mantém-na em execução sem uma sessão.

Os administradores podem configurá-lo para todos os utilizadores do computador com `--all-users` (linha de comandos com privilégios
elevados ou `sudo`): uma tarefa agendada para o grupo Utilizadores, um LaunchAgent em `/Library/LaunchAgents`, uma unidade em
`/etc/systemd/user`. O agente inicia no próximo início de sessão de cada utilizador, como esse utilizador.

## Ícone na área de notificação {#tray-icon}

Num ambiente de trabalho, o agente em segundo plano mostra um ícone na área de notificação do Windows, na barra de menus do macOS ou num
painel do Linux. O seu menu mostra o servidor, a conta, o número de pastas sincronizadas, as alterações em espera e a última
sincronização, e oferece **Ligar este computador…** (a [aprovação no navegador](#enroll-browser), quando há um endereço de servidor
configurado), **Pausar a sincronização**, **Retomar a sincronização**, **Abrir o painel** e **Ocultar este ícone** (até ao próximo início
de sessão). Os textos seguem o idioma de apresentação do computador.

```bash
contextindex-agent tray   # mostra o ícone agora
```

- `run --background` inicia o ícone quando há ambiente de trabalho. Os servidores e as sessões SSH funcionam como antes, sem ícone.
- Para o desligar, define a variável de ambiente `CONTEXTINDEX_AGENT_TRAY` como `0`.
- O ícone é um processo próprio: lê e escreve o estado do agente como os comandos, e uma falha do ambiente de trabalho nunca interrompe
  a sincronização.

## Configurar as tuas ferramentas de IA {#ai-tools}

O agente pode adicionar o servidor MCP do ContextIndex da tua empresa às ferramentas de IA do teu computador, para que pesquisem no
conhecimento do servidor com a tua conta. Não altera nada até executares `tools setup`:

```bash
contextindex-agent tools list                    # as ferramentas encontradas e se têm a entrada
contextindex-agent tools setup all --dry-run     # apresenta os ficheiros que mudariam, não escreve nada
contextindex-agent tools setup all               # todas as ferramentas encontradas; ou uma: claude, vscode, cursor
contextindex-agent tools remove all              # remove novamente a entrada
```

| Ferramenta | Ficheiro |
|---|---|
| Claude Code | `~/.claude.json` (com `CLAUDE_CONFIG_DIR` definida: `.claude.json` nessa pasta) |
| VS Code (perfil predefinido) | Windows `%APPDATA%\Code\User\mcp.json`, macOS `~/Library/Application Support/Code/User/mcp.json`, Linux `~/.config/Code/User/mcp.json` |
| Cursor | `~/.cursor/mcp.json` |

Só é adicionada, alterada ou removida a entrada chamada `contextindex`; os outros servidores e definições mantêm-se e o ficheiro
anterior é guardado ao lado como `<file>.contextindex-backup-<time>`. Um ficheiro que não seja JSON simples (incluindo
comentários) fica intacto; nesse caso adiciona o servidor à mão ([Ligar um agente de programação](../mcp/connect-a-client)). Um servidor chamado
`contextindex` que aponta para outro sítio fica como está, a menos que adiciones `--replace`.

As ferramentas não recebem o token de dispositivo do agente, que só serve para sincronizar. Iniciam sessão por si próprias. Sem
`--auth` o agente pergunta ao servidor: OAuth quando as aplicações se podem registar sozinhas (ou com `--client-id`); caso
contrário, uma chave de API.

- **OAuth** (`--auth oauth`): a entrada contém apenas o endereço. A ferramenta abre o navegador quando se liga pela primeira vez (no
  Claude Code: `/mcp`) e o utilizador permite o acesso de leitura. O servidor tem de permitir que as aplicações se registem sozinhas
  (`ContextIndex:RemoteMcp:AllowDynamicClientRegistration`), ou um administrador regista um cliente e indica o respetivo ID com `--client-id`.
- **Chave de API** (`--auth api-key`): não é escrita nenhuma chave no ficheiro. Cria uma chave com o acesso <span class="ci-ui" data-key="ApiKeyAccessRead">Só leitura</span> em
  <span class="ci-ui" data-key="NavDevelopers">Programadores</span> → <span class="ci-ui" data-key="NavApiAccess">Acesso à API</span>. O VS Code pede-a uma vez e guarda-a no seu armazenamento de segredos. O Claude Code e o
  Cursor leem-na da variável de ambiente `CONTEXTINDEX_API_KEY` do teu utilizador: define-a e reinicia a ferramenta.

Os administradores que registam um só cliente para as três ferramentas em [<span class="ci-ui" data-key="OAuthClients">Clientes OAuth</span>](../administration/oauth-clients)
introduzem estes URI de redirecionamento: `http://localhost/callback`, `http://127.0.0.1/`,
`https://vscode.dev/redirect` e `http://localhost:8787/callback`.

O `logout` não toca nestes ficheiros; usa `tools remove`.

## Remover uma pasta ou o computador {#remove}

```bash
contextindex-agent remove ~/src/my-app                        # para a sincronização; a cópia no servidor é mantida e continua pesquisável
contextindex-agent remove ~/src/my-app --delete-server-copy   # elimina também a cópia no servidor e o respetivo projeto pessoal
contextindex-agent logout                                     # revoga este dispositivo e elimina o token e o estado local
```

`logout` para primeiro um agente em execução; o arranque em segundo plano mantém-se e aguarda um novo registo.

Revogar o dispositivo no painel tem o mesmo efeito no servidor que `logout`: o agente para no pedido seguinte.

## Definições, proxies e certificados {#settings}

`contextindex-agent configure` apresenta as definições efetivas e a origem de cada uma. O agente utiliza o proxy do sistema (no Windows
as definições WinHTTP e PAC; noutros sistemas, `HTTPS_PROXY` e `NO_PROXY`) com as credenciais do utilizador com sessão iniciada. Para
um proxy que inspeciona TLS, ou um servidor com um certificado de uma autoridade de certificação privada, adiciona esse certificado de
raiz:

```bash
contextindex-agent configure --proxy http://proxy.example.org:8080
contextindex-agent configure --extra-root-certificate /path/to/company-root-ca.pem
```

As definições vêm, da mais prioritária para a menos prioritária, de: a política do Windows da tua organização (Política de Grupo ou
Intune) e uma configuração do computador bloqueada, as opções da linha de comandos, as variáveis de ambiente `CONTEXTINDEX_AGENT_*`,
a tua configuração do utilizador, a configuração do computador e os valores do instalador do Windows. Onde estão os ficheiros:

| | Windows | macOS | Linux |
|---|---|---|---|
| Configuração do computador | `%ProgramData%\ContextIndex Agent\agent.json` | `/Library/Application Support/ContextIndex Agent/agent.json` | `/etc/contextindex-agent/agent.json` |
| Configuração do utilizador | `%APPDATA%\ContextIndex Agent\agent.json` | `~/Library/Application Support/ContextIndex Agent/agent.json` | `~/.config/contextindex-agent/agent.json` |
| Estado e token do dispositivo | `%LOCALAPPDATA%\ContextIndex Agent` | `~/Library/Application Support/ContextIndex Agent` | `~/.local/state/contextindex-agent` |
| Registos | `%LOCALAPPDATA%\ContextIndex Agent\logs` | `~/Library/Logs/ContextIndex Agent` | `~/.local/state/contextindex-agent/logs` |

O estado contém caminhos, tamanhos, datas e hashes dos ficheiros sincronizados, nunca o seu conteúdo.

## Atualização e desinstalação {#update}

Para atualizar, instala o pacote mais recente do instalador do Windows ou substitui o executável pelo de um arquivo mais recente (se
o agente em segundo plano estiver em execução, executa antes `contextindex-agent autostart uninstall` e depois
`autostart install --start`); o registo e as pastas mantêm-se. Quando o servidor exige um agente mais recente, o agente indica-o e
para de sincronizar até ser atualizado.

Para desinstalar o pacote do instalador do Windows, remove **ContextIndex Agent** em **Definições → Aplicações**: esta ação remove o
arranque em segundo plano, termina a sessão deste dispositivo e remove o programa. Caso contrário, executa
`contextindex-agent autostart uninstall` e `contextindex-agent logout` e, em seguida, elimina o executável e as pastas da tabela acima.

## Resolução de problemas {#troubleshooting}

Cada comando termina com um código de saída: `0` concluído, `1` concluído com um resultado negativo (por exemplo, não foi possível
sincronizar completamente uma pasta), `2` utilização incorreta ou recusado, `3` não foi possível contactar o servidor, `4` o servidor
recusou o dispositivo.

| Mensagem ou sintoma | O que fazer |
|---|---|
| *O agente só se liga por HTTPS* | Utiliza o endereço `https://` do servidor. O HTTP simples só funciona para um servidor no mesmo computador. |
| *O código de registo é inválido, expirou ou já foi utilizado* | Cria um novo código no painel; um código funciona uma única vez e apenas para a tua conta. |
| *já tem 5 dispositivos ligados* | Revoga em <span class="ci-ui" data-key="AgentDevicesTitle">Os meus dispositivos</span> um dispositivo que já não utilizas e volta a registar-te. |
| *O agente cliente está desligado* ou código de saída `4` de imediato | O administrador desligou o agente cliente ou não permite a tua conta. Contacta o teu administrador. |
| Código de saída `4` mais tarde, em `run` ou `sync` | O dispositivo foi revogado (no painel, por um administrador ou porque foi detetado um token copiado) ou a tua conta foi desativada. Volta a registar-te com um novo código. |
| Código de saída `3`, *não foi possível contactar* | Verifica o endereço, a rede e as definições de proxy (acima). `run` mantém as tuas alterações e volta a tentar automaticamente. |
| Erros de TLS ou de certificado | Um proxy inspeciona TLS ou o servidor utiliza uma autoridade de certificação privada: adiciona o respetivo certificado de raiz com `configure --extra-root-certificate`. |
| *quota excedida* em `status` | O teu armazenamento no servidor está cheio. Remove as pastas de que já não precisas com `--delete-server-copy` ou pede uma quota maior. |
| Um ficheiro não é encontrado na pesquisa | Executa `contextindex-agent status`: lista os ficheiros ignorados com o motivo (segredo, marcador de posição, bloqueado, demasiado grande, excluído) e o estado da última execução de indexação. |
| macOS: *a Apple não conseguiu verificar «contextindex-agent»* | Remove a marca de quarentena (consulta [Instalação](#install)). As pastas em Documentos, Secretária ou Transferências podem exigir a tua autorização para o terminal em **Definições do Sistema → Privacidade e segurança**. |
| *O agente já está em execução para este utilizador do sistema operativo* | O agente em segundo plano (ou um `run` noutro terminal) está em execução; `contextindex-agent autostart status` mostra-o. Para-o com `autostart uninstall` antes de executares `run` num terminal. |
| O agente em segundo plano não sincroniza | `contextindex-agent autostart status` mostra se está instalado e em execução; o respetivo ficheiro de registo (abaixo) indica o motivo da espera (não ligado, dispositivo recusado, servidor inacessível). |
| Linux: `autostart install` falha com *Failed to connect to bus* | Não existe uma sessão de utilizador do systemd (por exemplo, por SSH sem uma sessão iniciada): inicia sessão no ambiente de trabalho ou executa `loginctl enable-linger` e tenta novamente. |
| Linux: `run` só deteta alterações de poucos em poucos minutos | Foi atingido o limite de vigilância de ficheiros (`fs.inotify.max_user_watches`) e o agente recorre a novas análises; aumenta o limite ou executa `sync` após as alterações. |

O agente escreve um ficheiro de registo por dia (`agent-YYYYMMDD.log`, mantido durante 7 dias, na pasta indicada na tabela acima). Nunca
contém conteúdo de ficheiros nem o token do dispositivo.

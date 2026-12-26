---
title: "Instalar no Windows"
description: "Instala o ContextIndex a partir do arquivo da versão no Windows x64: transferir, verificar, iniciar, adicionar a CLI ao PATH, iniciar no início de sessão, executar como serviço, firewall, configuração e controladores da GPU."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Esta página descreve a instalação a partir do arquivo da versão no **Windows 10 ou 11 (x64 ou ARM64)** para uso pessoal. Para um servidor de equipa, lê-a em conjunto com
[Modos de implementação](../administration/deployment-modes).

## Requisitos {#requirements}

- Windows x64 ou Windows em ARM (ARM64). No Windows em ARM, usa os ficheiros `win-arm64` em vez de `win-x64` (arquivo e MSI); todos os
  passos são iguais. Aí, o chat de IA local é executado na CPU ([Windows ARM64 e Macs Intel](../getting-started/system-requirements#windows-arm64-and-intel-macs)).
- Não é necessário instalar o .NET: o arquivo contém o runtime.
- Opcional: [Git for Windows](https://git-scm.com/download/win) no `PATH`, para indexação com suporte para Git (branches, commits, alterações sem
  commit, referências Git, espelhos remotos).
- Opcional: um controlador de GPU atualizado para aceleração por GPU do Chat de IA local (consulta [Controladores da GPU](#gpu-drivers)).

## Pacote de instalação (recomendado para um serviço) {#installer-package}

O **MSI** instala o ContextIndex para todo o computador e executa-o como serviço do Windows. É a escolha certa para um PC que disponibiliza o
ContextIndex em permanência. Os passos 1 a 5 abaixo descrevem o arquivo, que continua a ser a escolha para uso com a tua própria conta.

1. Transfere `contextindex-0.9.0-beta.4-win-x64.msi` e `SHA256SUMS.txt` da página GitHub Releases do projeto e compara a
   soma de verificação com a respetiva linha em `SHA256SUMS.txt` ([Verificar uma transferência](./verify-download)):

   ```powershell
   (Get-FileHash .\contextindex-0.9.0-beta.4-win-x64.msi -Algorithm SHA256).Hash.ToLower()
   ```

2. Instala-o num PowerShell **com privilégios elevados** (ou faz duplo clique no ficheiro e confirma o pedido de administrador):

   ```powershell
   msiexec /i contextindex-0.9.0-beta.4-win-x64.msi
   ```

   O pacote não está assinado com Authenticode, pelo que o SmartScreen pode mostrar um aviso ao abri-lo ([SmartScreen](#smartscreen)).
3. Abre um terminal **novo** (o `PATH` mudou) e verifica o serviço:

   ```powershell
   contextindex service status
   ```

4. Abre **http://127.0.0.1:5184** e conclui a [configuração inicial](../getting-started/first-run-setup). Esta pede um token de configuração de utilização única,
   que o serviço escreve no registo de eventos (vê abaixo).

| O quê | Onde |
|---|---|
| O programa | `C:\Program Files\ContextIndex` (o conteúdo do arquivo) |
| A CLI | A pasta `cli` é adicionada ao `PATH` do sistema: `contextindex` funciona em cada terminal novo |
| O serviço | `ContextIndex`, arranque *Automático (arranque atrasado)*, conta *LocalService*; é iniciado no fim da instalação |
| O diretório de dados | `C:\ProgramData\ContextIndex`, e não o teu `%LOCALAPPDATA%\ContextIndex` |
| O registo e o token de configuração | Visualizador de Eventos → *Registos do Windows → Aplicação*, origem `ContextIndex` (o token aparece num aviso: `ContextIndex has no users yet. First-run setup token: …`) |

O serviço comporta-se como descrito em [Executar como serviço do Windows](#run-as-a-windows-service): o seu próprio diretório de dados, pastas de origem
que a sua conta tem de conseguir ler e o chat de IA no CPU. O instalador recusa-se a continuar se já existir um serviço `ContextIndex` que
não instalou: remove-o primeiro com `contextindex service uninstall`
num terminal com privilégios elevados. O diretório de dados é mantido.

**Atualização:** executa o MSI da nova versão; remove a versão antiga com o respetivo serviço, instala os novos ficheiros e volta a iniciar o
serviço. O instalador recusa uma versão mais antiga. [Atualização](./upgrading#installer-packages) descreve os passos, e o atualizador
da aplicação mostra apenas o comando ([Atualizações](../administration/updates)).

**Remoção:** *Definições → Aplicações → Aplicações instaladas → ContextIndex → Desinstalar*, ou num terminal com privilégios elevados:

```powershell
msiexec /x contextindex-0.9.0-beta.4-win-x64.msi
```

Isto remove o programa, o serviço e a entrada no `PATH`. O diretório de dados `C:\ProgramData\ContextIndex` é mantido; apaga-o
tu mesmo se já não precisares dele ([Desinstalação](./uninstall)).

**Depois de uma instalação interativa**, uma janela mostra o token de configuração e o endereço da página de configuração, cada um com um botão de cópia. Se o serviço não tiver escrito o token ao fim de 20 segundos, a janela indica onde procurar. Uma instalação silenciosa (`/qn`, `/passive`) não mostra nenhuma janela.

**Um ícone de notificação em vez de um serviço** (para um computador em que trabalhas): acrescenta `CONTEXTINDEX_MODE=tray`. Não é registado nenhum serviço; o instalador executa [`contextindex tray install`](#5-start-automatically-at-sign-in) para o utilizador que instala, com o respetivo diretório de dados. As atualizações mantêm a escolha. A desinstalação só remove a tarefa de início de sessão do utilizador que desinstala; os outros utilizadores executam antes `contextindex tray uninstall`.

```powershell
msiexec /i contextindex-0.9.0-beta.4-win-x64.msi CONTEXTINDEX_MODE=tray
```

## 1. Transferir e verificar {#1-download-and-verify}

Transfere `contextindex-<version>-win-x64.zip` e `SHA256SUMS.txt` da página GitHub Releases do projeto. Compara a soma de verificação no
PowerShell:

```powershell
$expected = (Select-String -Path .\SHA256SUMS.txt -Pattern 'win-x64.zip').Line.Split(' ')[0]
$actual   = (Get-FileHash .\contextindex-<version>-win-x64.zip -Algorithm SHA256).Hash.ToLower()
$expected -eq $actual   # True
```

Recomendado: verifica a assinatura de `SHA256SUMS.txt` com cosign e, opcionalmente, a proveniência da compilação com a CLI do GitHub
(`gh attestation verify .\contextindex-<version>-win-x64.zip --repo context-index/ContextIndex`); ambos os comandos estão em
[Verificar uma transferência](./verify-download#signature).

## 2. Extrair {#2-extract}

Extrai o arquivo para uma pasta própria, por exemplo em `%LOCALAPPDATA%\Programs`:

```powershell
$target = "$env:LOCALAPPDATA\Programs\ContextIndex"
New-Item -ItemType Directory -Force $target | Out-Null
Expand-Archive .\contextindex-<version>-win-x64.zip -DestinationPath $target
# result: %LOCALAPPDATA%\Programs\ContextIndex\contextindex-<version>-win-x64\web and \cli
```

Mantém uma pasta por versão: uma [atualização](./upgrading) extrai a nova versão para uma pasta ao lado da antiga, sem nunca substituir os ficheiros em execução.
Não são necessários direitos de administrador ao instalar no teu próprio perfil.

## 3. Iniciar {#3-start}

Inicia o anfitrião web:

```powershell
& "$env:LOCALAPPDATA\Programs\ContextIndex\contextindex-<version>-win-x64\web\ContextIndex.Web.exe"
```

ou faz duplo clique em `web\ContextIndex.Web.exe` no Explorador. Uma janela de consola apresenta o registo:

```text
info: ContextIndex.Startup[0]
      ContextIndex data directory: C:\Users\<you>\AppData\Local\ContextIndex; database: Sqlite (default); deployment mode: Local
info: Microsoft.Hosting.Lifetime[14]
      Now listening on: http://127.0.0.1:5184
```

Abre **http://127.0.0.1:5184** e conclui a [configuração inicial](../getting-started/first-run-setup). Fechar a janela de consola (ou
premir <kbd>Ctrl</kbd>+<kbd>C</kbd>) termina o ContextIndex; as execuções de indexação em curso são marcadas como <span class="ci-ui" data-key="ChatStatusInterrupted">Interrompida</span> e o
arranque seguinte continua de forma incremental.

### SmartScreen {#smartscreen}

Os binários do Windows não têm assinatura Authenticode. Ao iniciar `ContextIndex.Web.exe` pela primeira vez a partir de um arquivo transferido,
o Microsoft Defender SmartScreen pode apresentar *O Windows protegeu o seu PC*. Verifica primeiro a transferência com `SHA256SUMS.txt` e, em seguida, escolhe
*Mais informações* → *Executar mesmo assim*. Em alternativa, remove a marca de transferência do arquivo antes de o extrair:
`Unblock-File .\contextindex-<version>-win-x64.zip`. O Controlo Inteligente de Aplicações e os restantes detalhes:
[Verificar uma transferência](./verify-download#windows-smartscreen).

## 4. Adicionar a CLI ao PATH {#4-put-the-cli-on-the-path}

A ferramenta de linha de comandos é `cli\contextindex.exe`. Adiciona a pasta ao `PATH` do teu utilizador para que `contextindex` funcione em qualquer terminal e
os agentes de programação possam iniciar `contextindex mcp`:

```powershell
$cli = "$env:LOCALAPPDATA\Programs\ContextIndex\contextindex-<version>-win-x64\cli"
[Environment]::SetEnvironmentVariable('Path', [Environment]::GetEnvironmentVariable('Path', 'User') + ";$cli", 'User')
# open a new terminal, then:
contextindex info
```

`contextindex info` apresenta a versão, o diretório de dados, a base de dados e os modelos instalados em JSON. Após uma atualização, altera
a entrada do `PATH` para a nova pasta (ou utiliza o caminho absoluto na tua configuração de MCP). Como fazê-lo na caixa de diálogo das definições
em vez do PowerShell, e o que fazer quando `contextindex` *não é reconhecido*: [Instalar a CLI](../cli/install.md#windows).

## 5. Iniciar automaticamente no início de sessão {#5-start-automatically-at-sign-in}

`contextindex tray install` inicia o ContextIndex em cada início de sessão, com um ícone na área de notificação. Não requer direitos de administrador ([a CLI no PATH](#4-put-the-cli-on-the-path)):

```powershell
contextindex tray install --start
```

O anfitrião web é executado com a tua conta sem janela de consola: o diretório de dados, o porta-chaves e a GPU são os mesmos que quando o inicias à mão. O menu do ícone mostra o estado e a saúde do servidor e oferece:

- **Parar o servidor** / **Iniciar o servidor**
- **Abrir o painel**
- **Mostrar o token de configuração** (instalação nova; a janela também se abre uma vez sozinha)
- **Ocultar este ícone**: o servidor continua em execução; `contextindex tray` volta a mostrar o ícone

`contextindex tray status` mostra se está em execução e se arranca no início de sessão, `contextindex tray uninstall` para o servidor e remove a tarefa. Depois de extraíres uma versão nova, executa `tray uninstall` com a antiga e `tray install` com a nova.

## Executar como serviço do Windows {#run-as-a-windows-service}

O anfitrião web é executado nativamente como serviço do Windows: comunica o seu estado ao Gestor de Controlo de Serviços, utiliza a pasta de
`ContextIndex.Web.exe` como raiz de conteúdo e também escreve avisos e erros no Registo de Eventos. Extrai o arquivo para uma
pasta acessível a todo o computador (por exemplo, `C:\Program Files\ContextIndex`) e, em seguida, num PowerShell **com privilégios elevados**:

```powershell
& "C:\Program Files\ContextIndex\contextindex-<version>-win-x64\cli\contextindex.exe" service install
contextindex service status
```

[`contextindex service install`](../cli/service.md) regista o serviço `ContextIndex` (arranque *Automático (Início Atrasado)*, conta
*LocalService*, reinício após falhas), atribui-lhe o diretório de dados `C:\ProgramData\ContextIndex`, regista a origem do Registo de Eventos e
inicia-o. Detalhes, opções e atualizações: [Executar como serviço](../administration/running-as-a-service.md#windows-service).

| Ponto | Motivo |
|---|---|
| O serviço tem o seu **próprio diretório de dados** | O diretório de dados predefinido pertence à conta que executa o processo. O serviço utiliza `C:\ProgramData\ContextIndex`, não o teu `%LOCALAPPDATA%\ContextIndex`: o primeiro arranque é uma nova instalação com a sua própria configuração inicial. Para disponibilizar a tua instalação existente, consulta [Instalação existente](../administration/running-as-a-service.md#existing-installation). |
| Mantém sempre a mesma conta | No Windows, o conjunto de chaves é protegido com DPAPI para a conta que executa o ContextIndex. Outra conta não o consegue desencriptar: os utilizadores têm de iniciar sessão novamente, e não é possível ler as palavras-passe das bases de dados guardadas nem a ligação PostgreSQL da base de dados de gestão. |
| Executa a CLI com o diretório de dados do serviço | `contextindex --data C:\ProgramData\ContextIndex …`. Os comandos que precisam de segredos guardados necessitam do conjunto de chaves da conta do serviço; utiliza a interface web para esses comandos. |
| As pastas de origem têm de poder ser lidas pela conta do serviço | *LocalService* não consegue ler o teu perfil de utilizador e lê partilhas de rede de forma anónima. Concede acesso de leitura (`icacls C:\repos /grant "NT AUTHORITY\LocalService:(OI)(CI)RX"`) ou utiliza `--account NetworkService`. |
| Conta com o Chat de IA na CPU | Os serviços são executados sem uma sessão de ambiente de trabalho; muitas vezes, o carregador Vulkan do controlador da GPU não pode ser utilizado nesse contexto (*The Vulkan driver could not be initialized*). |
| Registos | Avisos e erros (incluindo o token de configuração de utilização única) no Visualizador de Eventos: *Registos do Windows → Aplicação*, origem `ContextIndex`. |

Para uma instalação pessoal, a [tarefa agendada](#5-start-automatically-at-sign-in) é mais simples e mantém o teu diretório de dados e a
GPU.

## Firewall e rede {#firewall-and-network}

No modo Local, o ContextIndex escuta apenas em `127.0.0.1:5184`. Nada está acessível a partir de outros computadores, e o Windows não solicita uma
regra de firewall.

**Outra porta.** Inicia-o com `--urls`:

```powershell
.\ContextIndex.Web.exe --urls http://127.0.0.1:5185
```

ou define a variável de ambiente `ASPNETCORE_URLS`. Se a porta estiver ocupada, o arranque falha com um erro *address already in use* do
servidor web; escolhe outra porta.

**Acesso a partir de outros computadores.** Isto transforma uma instalação pessoal num servidor. Prefere uma configuração de equipa adequada (modo Central por trás de um
proxy inverso com HTTPS, consulta [Modos de implementação](../administration/deployment-modes)). Se, ainda assim, pretenderes experimentar numa rede de
confiança:

1. Escuta em todas as interfaces: `--urls http://0.0.0.0:5184`.
2. Permite o nome de anfitrião que os outros utilizam: no modo Local, apenas são aceites `localhost`, `127.0.0.1` e `[::1]`; qualquer outro nome de anfitrião recebe
   *400 Bad Request*. Define `AllowedHosts`, por exemplo `$env:AllowedHosts = 'localhost;127.0.0.1;mypc.lan'`.
3. Permite a porta na firewall (como administrador):
   `New-NetFirewallRule -DisplayName 'ContextIndex' -Direction Inbound -Protocol TCP -LocalPort 5184 -Action Allow -Profile Private`.
4. A configuração inicial necessita do token de configuração da consola ou do registo (a partir de qualquer computador); uma tentativa de início de sessão a partir de outro computador conta
   para o bloqueio (5 palavras-passe erradas bloqueiam a conta durante 15 minutos).

## Configuração {#configuration}

As definições que não estão na interface web são chaves de configuração (consulta a
[referência de configuração](../administration/configuration-reference)). No Windows, define-as como **variáveis de ambiente do utilizador**, com
`__` como separador:

```powershell
[Environment]::SetEnvironmentVariable('ContextIndex__DataDirectory', 'C:\ContextIndex\data', 'User')
```

As variáveis de ambiente mantêm-se após as atualizações e são lidas pelo anfitrião web **e** pela CLI. `web\appsettings.json` também funciona para o anfitrião
web, mas é substituído a cada nova versão, e a CLI não o lê.

## Controladores da GPU {#gpu-drivers}

O Chat de IA local utiliza uma GPU através de **Vulkan**, que todos os controladores de GPU atuais instalam (`C:\Windows\System32\vulkan-1.dll`). Instala
o controlador atual do fabricante da tua GPU (NVIDIA, AMD ou Intel); não é necessário CUDA nem outro SDK. A página **IA → Modelos de IA locais** mostra
se a GPU é utilizada e, caso não seja, porquê. As sessões de Ambiente de Trabalho Remoto e as contas sem acesso à GPU recorrem à CPU. Consulta
[A GPU não é utilizada](../troubleshooting/gpu-not-used).

O arquivo da versão também permite gerar embeddings numa GPU através de **DirectML**, em qualquer GPU DirectX 12, com o DirectML do Windows (Windows 11). No
Windows 10, o DirectML do sistema é demasiado antigo: **IA → Modelos e embeddings → Hardware** disponibiliza o redistribuível DirectML da Microsoft (cerca de
193 MB transferidos uma única vez de nuget.org ou do teu espelho, cerca de 18 MB mantidos no diretório de dados; HTTPS de saída para `api.nuget.org`, ou define
`ContextIndex__Embeddings__DirectMlFeed` como `off`). Consulta [DirectML no Windows 10](../user-guide/models-and-embeddings#directml-on-windows-10).
Qualquer falha da GPU leva à utilização da CPU.

## Ficheiros e pastas {#files-and-folders}

| Caminho | Conteúdo |
|---|---|
| `%LOCALAPPDATA%\Programs\ContextIndex\contextindex-<version>-win-x64\` | O programa (onde o extraiu) |
| `%LOCALAPPDATA%\ContextIndex\` | O [diretório de dados](../administration/data-directory): bases de dados, conjunto de chaves, modelos, cópias de segurança |

O ContextIndex não escreve entradas no registo nem qualquer conteúdo em `Program Files`. Consulta [Desinstalar](./uninstall).

## Resolução de problemas {#troubleshooting}

| Sintoma | Causa | Solução |
|---|---|---|
| A janela de consola fecha-se imediatamente | Um erro de arranque; a mensagem desaparece com a janela. | Inicia o programa a partir de uma janela do PowerShell para ler o erro. |
| *address already in use* | Outro programa (ou uma segunda instância do ContextIndex) utiliza a porta 5184. | Para o outro processo ou utiliza `--urls` com outra porta. |
| O navegador apresenta *400 Bad Request* | A página foi aberta com um nome de anfitrião diferente de `localhost` ou `127.0.0.1` no modo Local. | Utiliza `http://127.0.0.1:5184` ou define `AllowedHosts`. |
| `contextindex` não é reconhecido | A pasta `cli` não está no `PATH`, ou o terminal foi aberto antes da alteração. | Adiciona-a (passo 4) e abre um novo terminal. |
| Após mudar para outra conta, todos têm de iniciar sessão novamente e as palavras-passe PostgreSQL guardadas deixam de funcionar | O conjunto de chaves está associado à conta do Windows (DPAPI). | Mantém a conta ou introduz novamente as palavras-passe. Consulta [Cópia de segurança e restauro](./backup-and-restore#restore-on-another-machine). |

Mais: [Resolução de problemas](../troubleshooting/).

## Páginas relacionadas {#related-pages}

- [Início rápido](../getting-started/quick-start)
- [Atualização](./upgrading), [Cópia de segurança e restauro](./backup-and-restore), [Desinstalar](./uninstall)
- [O diretório de dados](../administration/data-directory)

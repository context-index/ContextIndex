---
title: "Instalar no macOS"
description: "Instale o ContextIndex a partir do arquivo da versão num Mac com Apple Silicon: transferência, verificação, Gatekeeper e quarentena, arranque ao iniciar sessão com launchd e diretório de dados."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Esta página descreve a instalação a partir do arquivo da versão num **Mac com Apple Silicon** (M1 ou posterior; `uname -m` apresenta `arm64`). Não existe
servidor para **Macs Intel** (`uname -m` apresenta `x86_64`): o ONNX Runtime não tem nenhuma compilação para Macs Intel posterior à 1.23.2. Um Mac Intel pode
usar o [agente cliente](./client-agent) com um servidor noutro computador
([Requisitos do sistema](../getting-started/system-requirements#windows-arm64-and-intel-macs)).

## Requisitos {#requirements}

- macOS em Apple Silicon (`osx-arm64`).
- Não é necessário instalar o .NET: o arquivo contém o runtime.
- Opcional: Git para indexação com suporte para Git. O macOS propõe a instalação das Command Line Tools na primeira execução de `git`
  (`xcode-select --install`), ou pode utilizar o Homebrew (`brew install git`).

O Chat de IA local é executado na CPU no macOS (a CPU do Apple Silicon é rápida; o ContextIndex só transfere processamento para as GPU através de Vulkan, não de Metal). Consulte
[Requisitos do sistema](../getting-started/system-requirements#gpu-optional). Os modelos de embedding podem utilizar CoreML em Apple Silicon
(*Apple GPU / Neural Engine*) quando um administrador o seleciona em
[Modelos e embeddings → Hardware](../user-guide/models-and-embeddings#hardware); esta opção ainda não foi verificada em hardware real e, em caso de
falha, a execução passa para a CPU.

## Pacote de instalação {#installer-package}

O **pkg** instala o ContextIndex para todos os utilizadores e executa-o como daemon do launchd que arranca com o computador. É a escolha certa
para um Mac que disponibiliza o ContextIndex em permanência. Os passos 1 a 4 abaixo descrevem o arquivo, que continua a ser a escolha para uso com a sua
própria conta.

1. Transfira `contextindex-0.9.0-beta.3-osx-arm64.pkg` e `SHA256SUMS.txt` da página GitHub Releases do projeto e verifique o ficheiro
   ([Verificar uma transferência](./verify-download)):

   ```bash
   grep '  contextindex-0.9.0-beta.3-osx-arm64.pkg$' SHA256SUMS.txt | shasum -a 256 -c
   ```

2. Instale-o no Terminal (ou abra o ficheiro no Finder e siga o instalador):

   ```bash
   sudo installer -pkg contextindex-0.9.0-beta.3-osx-arm64.pkg -target /
   ```

3. Abra **http://127.0.0.1:5184** e conclua a [configuração inicial](../getting-started/first-run-setup). Esta pede um token de configuração de utilização única,
   que o serviço escreve no seu ficheiro de registo:

   ```bash
   sudo tail -f /Library/Logs/ContextIndex/contextindex.log
   ```

**Gatekeeper.** O pacote **ainda não está assinado** com um Developer ID (nem notarizado). Quando foi transferido por um navegador, o macOS bloqueia-o
ao abri-lo no Finder com uma mensagem como *Não foi possível abrir «contextindex-… .pkg»*. Depois de verificar a transferência com
`SHA256SUMS.txt`, permita-o em *Definições do Sistema → Privacidade e segurança → Abrir mesmo assim*, ou remova primeiro a marca de quarentena:

```bash
xattr -d com.apple.quarantine contextindex-0.9.0-beta.3-osx-arm64.pkg
```

Os ficheiros transferidos com `curl` ou `gh release download` não têm marca de quarentena. Mais informações: [Verificar uma transferência](./verify-download#macos-gatekeeper).

| O quê | Onde |
|---|---|
| O programa | `/usr/local/contextindex` (o conteúdo do arquivo) |
| A CLI | A ligação `/usr/local/bin/contextindex` |
| O serviço | O daemon do launchd `local.contextindex` (`/Library/LaunchDaemons/local.contextindex.plist`), executado por um utilizador de sistema oculto; iniciado no fim da instalação e em cada arranque |
| O diretório de dados | `/Library/Application Support/ContextIndex`, e não o seu `~/Library/Application Support/ContextIndex` |
| O registo e o token de configuração | `/Library/Logs/ContextIndex/contextindex.log` |
| O recibo do pacote | `ch.contextindex.contextindex` (`pkgutil --pkg-info ch.contextindex.contextindex`) |

Os detalhes do daemon estão em [Executar como serviço](../administration/running-as-a-service.md#macos-launchd).

**Atualização:** instale o pkg da nova versão. O passo preinstall remove primeiro a versão antiga com o respetivo serviço, para que nenhum ficheiro antigo
fique ao lado dos novos; o diretório de dados nunca é tocado. [Atualização](./upgrading#installer-packages) descreve os passos.

**Remoção:** os pacotes do macOS não têm desinstalador, por isso o pacote inclui um:

```bash
sudo /usr/local/contextindex/uninstall.sh
```

Remove o serviço, `/usr/local/contextindex`, a ligação e o recibo do pacote. O diretório de dados é mantido.

## 1. Transferir e verificar {#1-download-and-verify}

Transfira `contextindex-<version>-osx-arm64.tar.gz` e `SHA256SUMS.txt` da página GitHub Releases do projeto e, em seguida:

```bash
grep '  contextindex-<version>-osx-arm64.tar.gz$' SHA256SUMS.txt | shasum -a 256 -c
# contextindex-<version>-osx-arm64.tar.gz: OK
```

Recomendado: verifique a assinatura de `SHA256SUMS.txt` com cosign ([Verificar uma transferência](./verify-download#signature)).

## 2. Extrair {#2-extract}

```bash
mkdir -p ~/Applications/ContextIndex
tar -xzf contextindex-<version>-osx-arm64.tar.gz -C ~/Applications/ContextIndex
```

### Gatekeeper e quarentena {#gatekeeper-and-quarantine}

Os binários têm uma assinatura ad hoc, mas **não são notarizados**. Os ficheiros transferidos através de um navegador têm o atributo de quarentena e o Gatekeeper
recusa-se a executá-los (*"ContextIndex.Web" cannot be opened because the developer cannot be verified*, ou as bibliotecas nativas não
carregam). Depois de verificar a transferência com `SHA256SUMS.txt`, remova o atributo de toda a pasta:

```bash
xattr -dr com.apple.quarantine ~/Applications/ContextIndex/contextindex-<version>-osx-arm64
```

Remova-o da pasta, não apenas do executável: as bibliotecas nativas (ONNX runtime, llama.cpp) também são carregadas a partir dessa pasta.
Os arquivos transferidos com `curl` ou `gh release download` não têm o atributo de quarentena.

## 3. Iniciar {#3-start}

```bash
~/Applications/ContextIndex/contextindex-<version>-osx-arm64/web/ContextIndex.Web
```

```text
info: ContextIndex.Startup[0]
      ContextIndex data directory: /Users/<you>/Library/Application Support/ContextIndex; database: Sqlite (default); deployment mode: Local
info: Microsoft.Hosting.Lifetime[14]
      Now listening on: http://127.0.0.1:5184
```

Abra **http://127.0.0.1:5184** e conclua a [configuração inicial](../getting-started/first-run-setup). <kbd>Ctrl</kbd>+<kbd>C</kbd>
no terminal termina o ContextIndex.

Adicione a CLI ao seu `PATH` para o terminal e os seus agentes de programação:

```bash
mkdir -p ~/.local/bin
ln -sf ~/Applications/ContextIndex/contextindex-<version>-osx-arm64/cli/contextindex ~/.local/bin/contextindex
# add ~/.local/bin to PATH in ~/.zshrc if it is not there: export PATH="$HOME/.local/bin:$PATH"
contextindex info
```

Mais informações, também sobre as aplicações iniciadas a partir da Dock e sobre *command not found*: [Instalar a CLI](../cli/install.md#macos).

## 4. Arrancar ao iniciar sessão (launchd) {#4-start-at-login-launchd}

O ContextIndex não tem um ícone na barra de menus nem um elemento de início de sessão próprio. Um agente de lançamento inicia-o quando inicia sessão e reinicia-o se parar.
(O exemplo do arquivo, `contrib/launchd/local.contextindex.plist`, é um daemon ao nível do sistema, descrito em
[Executar como serviço](../administration/running-as-a-service.md#macos-launchd).) Para a pasta utilizada nesta página, escreva o agente da
seguinte forma:

```xml title="~/Library/LaunchAgents/org.contextindex.web.plist"
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>Label</key><string>org.contextindex.web</string>
  <key>ProgramArguments</key>
  <array>
    <string>/Users/YOU/Applications/ContextIndex/contextindex-VERSION-osx-arm64/web/ContextIndex.Web</string>
  </array>
  <key>WorkingDirectory</key><string>/Users/YOU/Applications/ContextIndex/contextindex-VERSION-osx-arm64/web</string>
  <key>RunAtLoad</key><true/>
  <key>KeepAlive</key><dict><key>SuccessfulExit</key><false/></dict>
  <key>StandardOutPath</key><string>/Users/YOU/Library/Logs/ContextIndex.log</string>
  <key>StandardErrorPath</key><string>/Users/YOU/Library/Logs/ContextIndex.log</string>
</dict>
</plist>
```

Substitua `YOU` e `VERSION` e, em seguida:

```bash
launchctl bootstrap gui/$(id -u) ~/Library/LaunchAgents/org.contextindex.web.plist
launchctl kickstart -k gui/$(id -u)/org.contextindex.web     # restart
launchctl bootout gui/$(id -u)/org.contextindex.web          # stop and unload
tail -f ~/Library/Logs/ContextIndex.log                       # the log
```

O agente é executado com a sua conta, pelo que utiliza o seu diretório de dados e pode ler os seus repositórios. O launchd para-o com `SIGTERM` e o anfitrião
encerra de forma controlada (as execuções de indexação em curso terminam com o estado *Interrompida*); adicione `<key>ExitTimeOut</key><integer>45</integer>` para lhe conceder os
30 segundos completos. Para iniciar o ContextIndex com o computador, sem sessão iniciada e como um utilizador do sistema separado, instale-o antes como um
daemon launchd: `sudo contextindex service install` ([Executar como serviço](../administration/running-as-a-service.md#macos-launchd)).

O launchd inicia os programas com um `PATH` mínimo. Se o Git tiver sido instalado com o Homebrew, adicione uma entrada `EnvironmentVariables` com
`PATH` = `/opt/homebrew/bin:/usr/bin:/bin` ao plist; caso contrário, a indexação com suporte para Git passa a tratar os repositórios como pastas simples. As chaves de configuração são colocadas
no mesmo dicionário `EnvironmentVariables`, por exemplo, `ContextIndex__DataDirectory`.

## Pastas e permissões {#folders-and-permissions}

| Caminho | Conteúdo |
|---|---|
| `~/Applications/ContextIndex/contextindex-<version>-osx-arm64/` | O programa |
| `~/Library/Application Support/ContextIndex/` | O [diretório de dados](../administration/data-directory) |

O macOS protege algumas pastas (Secretária, Documentos, Descargas, iCloud Drive, volumes externos). Quando o ContextIndex indexa origens nessas localizações,
o macOS pode pedir autorização de acesso para o terminal (ou, no caso de um agente de lançamento, para o ContextIndex) na primeira vez; sem acesso, a pasta não pode ser lida
e a execução de indexação assinala essa situação. Os repositórios noutra pasta, como `~/src`, não são afetados.

No macOS, o conjunto de chaves no diretório de dados é armazenado sem encriptação, a menos que esteja configurado um certificado
(`ContextIndex__DataProtection__CertificatePath`); o ContextIndex restringe o acesso ao diretório de dados ao seu utilizador (`0700`).

## Resolução de problemas {#troubleshooting}

| Sintoma | Causa | Solução |
|---|---|---|
| *cannot be opened because the developer cannot be verified*, ou *library load disallowed by system policy* | Atributo de quarentena | `xattr -dr com.apple.quarantine <folder>` ([acima](#gatekeeper-and-quarantine)) |
| *address already in use* | A porta 5184 está ocupada. | Pare o outro processo ou inicie com `--urls http://127.0.0.1:5185`. |
| Uma pasta em Documentos ou na Secretária não é indexada | Proteção de privacidade do macOS | Permita o acesso em Definições do Sistema → Privacidade e segurança → Ficheiros e pastas (ou Acesso total ao disco), ou mova as origens. |
| O Chat de IA local é mais lento do que num PC com uma GPU | Sem aceleração por GPU no macOS | É o comportamento esperado; escolha um modelo mais pequeno. |

Mais informações: [Resolução de problemas](../troubleshooting/).

## Páginas relacionadas {#related-pages}

- [Início rápido](../getting-started/quick-start)
- [Atualização](./upgrading), [Cópia de segurança e restauro](./backup-and-restore), [Desinstalar](./uninstall)

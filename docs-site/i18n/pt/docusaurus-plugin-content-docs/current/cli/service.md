---
title: "contextindex service"
description: "Registar o anfitrião web como serviço do Windows, serviço systemd ou daemon launchd, removê-lo e mostrar o seu estado: opções, o que faz cada passo, a saída, as notas sobre o diretório de dados e os códigos de saída."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

`contextindex service` regista o **anfitrião web** de um arquivo de uma versão como serviço do sistema operativo, remove-o e mostra o seu
estado. Funciona com **serviços do Windows**, **systemd** (Linux) e **launchd** (macOS).

```text
contextindex service install [--web <path>] [--data <dir>] [--name <name>] [--account LocalService|NetworkService|LocalSystem]
                             [--user <user>] [--no-start]
contextindex service uninstall [--name <name>]
contextindex service status [--name <name>]
```

Ao contrário dos outros comandos, `service` não abre nenhuma base de dados nem precisa de um diretório de dados próprio. Executa as ferramentas do sistema operativo
(`sc.exe`, o registo, `useradd`, `systemctl`, `dscl`, `launchctl`). O que o serviço faz quando está em execução e as regras do diretório de dados que determinam os
valores predefinidos estão descritos em [Executar como serviço](../administration/running-as-a-service.md).

## Opções {#options}

| Opção | Efeito | Predefinição |
|---|---|---|
| `--web <path>` | O executável do anfitrião web que o serviço inicia. | `web/ContextIndex.Web[.exe]` junto à pasta `cli/` do arquivo da versão a que esta CLI pertence |
| `--data <dir>` | O diretório de dados do serviço, definido explicitamente no ambiente do serviço (`ContextIndex__DataDirectory`). | Windows `%ProgramData%\ContextIndex` (`C:\ProgramData\ContextIndex`); Linux `/var/lib/contextindex`; macOS `/Library/Application Support/ContextIndex` |
| `--name <name>` | O nome do serviço. A unidade systemd usa esse nome em minúsculas; a etiqueta launchd é `local.` seguido desse nome em minúsculas. | `ContextIndex` (unidade `contextindex.service`, etiqueta `local.contextindex`) |
| `--account <account>` | Windows: a conta do serviço, `LocalService`, `NetworkService` ou `LocalSystem`. | `LocalService` |
| `--user <user>` | Linux e macOS: o utilizador de sistema dedicado (criado se não existir). | Linux `contextindex`; macOS `_contextindex` |
| `--no-start` | Registar (e ativar) o serviço sem o iniciar, por exemplo, para alterar primeiro a sua conta. | o serviço é iniciado |

`--data` é a opção global de todos os comandos; em `service install`, indica o diretório de dados **do serviço**, e não aquele sobre o qual esta
invocação da CLI opera. Qualquer outra opção é um erro (consulte [Argumentos e opções](./index.md#arguments-and-options)). `contextindex service`
sem `install`, `uninstall` ou `status` apresenta as instruções de utilização acima e termina com o código de saída `2`.

## Windows {#windows}

Execute-o num terminal **com privilégios elevados** (*Executar como administrador*). Sem direitos de administrador, `install` e `uninstall` param com
<span class="ci-msg">error: Installing a Windows service requires administrator rights. Run this command in an elevated terminal (Run as
administrator).</span> (ou <span class="ci-msg">Removing a Windows service …</span>). Extraia o arquivo da versão para uma pasta acessível a todo o sistema,
como `C:\Program Files\ContextIndex`: normalmente, a conta do serviço não consegue ler pastas dentro de um perfil de utilizador, e o comando
avisa quando o anfitrião web se encontra em `C:\Users\`.

```powershell
& "C:\Program Files\ContextIndex\contextindex-1.2.3-win-x64\cli\contextindex.exe" service install
contextindex service status
contextindex service uninstall
```

### install {#windows-install}

1. **O diretório de dados** (`--data`, predefinição `C:\ProgramData\ContextIndex`) é criado com acesso apenas para SYSTEM, Administradores e a
   conta do serviço. Um diretório existente mantém as suas permissões, e é adicionado acesso para a conta do serviço. Um diretório de dados dentro de um perfil de
   utilizador não é alterado: o comando indica que o serviço tem de ser executado como esse utilizador (`services.msc`, separador *Iniciar sessão*) antes de ser iniciado.
2. **O serviço** é registado com `sc.exe create`: tipo de arranque *Automático (Início Atrasado)*, a conta `NT AUTHORITY\LocalService`
   (ou a indicada em `--account`) e **ações de recuperação**: reiniciar após 5 segundos, 30 segundos e depois a cada 60 segundos, com reposição da contagem
   de falhas após um dia, também para um código de saída de erro (`sc.exe failure … reset= 86400 actions= restart/5000/restart/30000/restart/60000`
   e `sc.exe failureflag … 1`).
3. **O ambiente** do serviço recebe `ContextIndex__DataDirectory=<data directory>` (o valor de registo `Environment` do
   serviço).
4. **A origem do Registo de Eventos** `ContextIndex` (registo *Aplicação*) é registada, para que os avisos e erros apareçam no Visualizador de Eventos.
5. **O serviço é iniciado**, exceto se for indicado `--no-start`.

```text
Installed the Windows service 'ContextIndex': C:\Program Files\ContextIndex\contextindex-1.2.3-win-x64\web\ContextIndex.Web.exe
  account NT AUTHORITY\LocalService, start automatic (delayed), restarts after failures, data directory C:\ProgramData\ContextIndex
  logs: Event Viewer > Windows Logs > Application, source ContextIndex (warnings and errors)
Started. Open http://127.0.0.1:5184 (default address) to complete the first-run setup of a new installation.
```

Se já existir um serviço com o mesmo nome: <span class="ci-msg">error: A service named 'ContextIndex' already exists. Remove it first:
contextindex service uninstall</span>. Um serviço que tenha sido registado mas não tenha iniciado apresenta
<span class="ci-msg">error: the service was installed but did not start: …</span> e a recomendação de verificar o registo *Aplicação* (origens
`ContextIndex` e `.NET Runtime`) e de o iniciar com `sc.exe start ContextIndex`.

### uninstall {#windows-uninstall}

Para o serviço (de forma controlada: as execuções de indexação em curso terminam com o estado *Interrompida*), elimina-o com `sc.exe delete` e remove a origem do Registo de Eventos
quando nenhum outro serviço ContextIndex a utiliza. Os eventos já registados permanecem no registo *Aplicação*, e **o diretório de dados é
mantido**: <span class="ci-msg">The data directory C:\ProgramData\ContextIndex was kept; delete it yourself if it is no longer needed.</span>

### status {#windows-status}

```text
Service 'ContextIndex': Running
  start:          automatic (delayed)
  account:        NT AUTHORITY\LocalService
  executable:     "C:\Program Files\ContextIndex\contextindex-1.2.3-win-x64\web\ContextIndex.Web.exe"
  data directory: C:\ProgramData\ContextIndex
  Event Log:      source ContextIndex (Application)
```

`status` não precisa de privilégios elevados. Um serviço registado sem a variável mostra `data directory: not configured (the service account's
default)`.

## Linux (systemd) {#linux}

Como **root**, o comando instala e inicia o serviço. Sem root, escreve o ficheiro da unidade na pasta atual e apresenta os
comandos a executar com `sudo`:

```text
Wrote /home/ada/contextindex.service. Installing a systemd service needs root; run:
  sudo useradd --system --user-group --home-dir /var/lib/contextindex --no-create-home --shell /usr/sbin/nologin contextindex
  sudo usermod --append --groups render contextindex
  sudo install -d -m 0700 -o contextindex -g contextindex /var/lib/contextindex
  sudo install -m 0644 /home/ada/contextindex.service /etc/systemd/system/contextindex.service
  sudo systemctl daemon-reload
  sudo systemctl enable --now contextindex.service
Then: systemctl status contextindex.service; journalctl -u contextindex.service -f (the log shows the one-time setup token of a new installation).
```

Indique em `--web` um caminho estável, por exemplo, a ligação `current` da [estrutura recomendada](../administration/running-as-a-service.md#linux-systemd):
sem esta opção, a unidade aponta para a pasta com o número da versão a partir da qual a CLI é executada, e uma atualização exigiria uma nova unidade.

```bash
sudo /opt/contextindex/current/cli/contextindex service install --web /opt/contextindex/current/web/ContextIndex.Web
contextindex service status
sudo /opt/contextindex/current/cli/contextindex service uninstall
```

### install {#linux-install}

1. **O utilizador do serviço** `contextindex` (ou o indicado em `--user`) é criado se não existir: um utilizador de sistema com o seu próprio grupo, sem shell de início de sessão
   e com o diretório de dados como diretório pessoal (`useradd --system`).
2. **Acesso à GPU:** o utilizador é adicionado ao grupo `render` (nos sistemas onde este não existe: `video`), que é proprietário dos nós de renderização da GPU que o
   backend Vulkan do Chat de IA utiliza.
3. **O diretório de dados** (`--data`, predefinição `/var/lib/contextindex`) é criado com o modo `0700` para o utilizador do serviço. As pastas acima
   de um diretório de dados situado dentro do diretório pessoal de um utilizador existente são criadas para esse utilizador.
4. **A unidade** `/etc/systemd/system/contextindex.service` é escrita a partir da unidade de exemplo do arquivo da versão
   (`contrib/systemd/contextindex.service`), com o anfitrião web, o utilizador, o grupo e o diretório de dados desta instalação. Para um diretório de dados
   diferente de `/var/lib/contextindex`, `ReadWritePaths=` da unidade indica esse diretório, para que continue a permitir escrita apesar de `ProtectHome=read-only`.
5. `systemctl daemon-reload` e `systemctl enable --now contextindex.service` (com `--no-start`: apenas `enable`). Cada comando é
   apresentado com um `+` inicial.

```text
Installed and started contextindex.service as user 'contextindex' with the data directory /var/lib/contextindex.
Log: journalctl -u contextindex.service -f. Open http://127.0.0.1:5184 (default address) to complete the first-run setup of a new installation.
```

O comando para quando systemd não está em execução (<span class="ci-msg">error: systemd is not running on this machine. Run the web host
directly or under your init system (docs/DEPLOYMENT.md).</span>), quando a unidade já existe (<span class="ci-msg">error:
/etc/systemd/system/contextindex.service already exists. Remove the service first: contextindex service uninstall</span>) e quando um
passo de `systemctl` falha (indica o passo e o respetivo código de saída e sugere `systemctl status` e `journalctl -xeu`). Avisa quando o
anfitrião web se encontra em `/home` ou `/root`, onde o utilizador do serviço poderá não conseguir lê-lo.

### uninstall {#linux-uninstall}

Como root: `systemctl disable --now contextindex.service`, `rm -f /etc/systemd/system/contextindex.service` e
`systemctl daemon-reload`. **O utilizador do serviço e o diretório de
dados são mantidos** (remova-os com `userdel` e `rm -r` quando já não precisar deles). Sem root, apresenta os comandos para
`sudo`.

### status {#linux-status}

```text
Service contextindex.service: active (running)
  enabled:        enabled
  unit file:      /etc/systemd/system/contextindex.service
  user:           contextindex
  main process:   48213 (last exit status 0, restarts 0)
  data directory: /var/lib/contextindex
  log:            journalctl -u contextindex.service
```

`status` não precisa de root.

## macOS (launchd) {#macos}

O comando precisa de **root**: execute-o com `sudo`. Sem root, `install` e `uninstall` param com
<span class="ci-msg">error: Installing a launchd daemon needs root. Run: sudo contextindex service install (with the same options).</span>
(ou <span class="ci-msg">Removing a launchd daemon needs root. …</span>) e não escrevem nada. Extraia o arquivo da versão em
`/opt/contextindex` e indique em `--web` a ligação `current` da [estrutura recomendada](../administration/running-as-a-service.md#macos-launchd):
o utilizador do serviço não consegue ler pastas dentro da sua pasta pessoal, e o comando avisa quando o anfitrião web se encontra em `/Users`.

```bash
sudo /opt/contextindex/current/cli/contextindex service install --web /opt/contextindex/current/web/ContextIndex.Web
contextindex service status
sudo /opt/contextindex/current/cli/contextindex service uninstall
```

### install {#macos-install}

1. **O utilizador do serviço** `_contextindex` (ou o indicado em `--user`) é criado com `dscl` se não existir: um utilizador de sistema oculto com um grupo
   com o mesmo nome e o mesmo id (o id livre mais alto abaixo de 500), sem shell de início de sessão (`/usr/bin/false`), sem palavra-passe e com o diretório de dados
   como diretório pessoal.
2. **O diretório de dados** (`--data`, predefinição `/Library/Application Support/ContextIndex`) é criado com o modo `0700` para o utilizador do
   serviço. As pastas acima de um diretório de dados situado dentro do diretório pessoal de um utilizador existente são criadas para esse utilizador.
3. **O ficheiro de registo** `/Library/Logs/ContextIndex/contextindex.log` é criado apenas para o utilizador do serviço (modo `0600`) numa pasta que
   pertence a root. Recebe a saída de consola do anfitrião, incluindo o token de configuração de utilização única de uma nova instalação.
4. **O daemon** `/Library/LaunchDaemons/local.contextindex.plist` é escrito a partir do exemplo do arquivo da versão
   (`contrib/launchd/local.contextindex.plist`), com o anfitrião web, o utilizador, o grupo, o diretório de dados e o ficheiro de registo desta instalação.
5. `launchctl enable system/local.contextindex` e `launchctl bootstrap system /Library/LaunchDaemons/local.contextindex.plist`, que
   o inicia (com `--no-start`: apenas `enable`; o daemon inicia então no próximo arranque do sistema). Cada comando é apresentado com um `+` inicial.

```text
Installed and started the launchd daemon local.contextindex as user '_contextindex' with the data directory /Library/Application Support/ContextIndex.
Log: sudo tail -f /Library/Logs/ContextIndex/contextindex.log. Open http://127.0.0.1:5184 (default address) to complete the first-run setup of a new installation.
```

O comando para quando a lista de propriedades já existe (<span class="ci-msg">error: /Library/LaunchDaemons/local.contextindex.plist
already exists. Remove the service first: contextindex service uninstall</span>) e quando um passo falha (indica o passo e o respetivo código
de saída e sugere `launchctl print system/local.contextindex` e o ficheiro de registo).

### uninstall {#macos-uninstall}

`launchctl bootout system/local.contextindex` (para o daemon de forma controlada e aguarda que termine) e
`rm -f /Library/LaunchDaemons/local.contextindex.plist`. **O utilizador do serviço, o diretório de dados e o registo são mantidos** (remova-os com
`dscl . -delete /Users/_contextindex`, `dscl . -delete /Groups/_contextindex` e `rm -r` quando já não precisar deles).

### status {#macos-status}

```text
Service local.contextindex: running
  property list:  /Library/LaunchDaemons/local.contextindex.plist
  user:           _contextindex
  executable:     /opt/contextindex/current/web/ContextIndex.Web
  main process:   48213 (last exit code (never exited))
  data directory: /Library/Application Support/ContextIndex
  log:            /Library/Logs/ContextIndex/contextindex.log
```

`status` não precisa de root. Um daemon instalado mas não carregado (após `--no-start`) mostra `not loaded`.

## Que instalação é disponibilizada pelo serviço {#which-installation}

O serviço nunca utiliza o diretório de dados da **sua** conta de utilizador. `install` indica o que o serviço encontrará no seu diretório de dados:

- <span class="ci-msg">The data directory … already contains a ContextIndex installation; the service serves it.</span> No Windows,
  acrescenta que o conjunto de chaves dessa pasta está encriptado com DPAPI para a conta que o criou: se essa conta não for a conta do serviço,
  os utilizadores têm de iniciar sessão novamente e as palavras-passe guardadas dos conectores de base de dados têm de ser introduzidas novamente.
- <span class="ci-msg">The service uses the data directory …. It contains no installation yet: the first start creates a new one with
  its own first-run setup.</span> Quando a sua própria conta tem uma instalação no respetivo diretório de dados predefinido, a linha seguinte indica-o:
  <span class="ci-msg">Your user account's installation in … is NOT used by the service.</span>

Para disponibilizar a instalação que criou interativamente, execute o serviço com a sua própria conta e o seu diretório de dados, ou mova a
instalação: [Instalação existente](../administration/running-as-a-service.md#existing-installation).

## Códigos de saída {#exit-codes}

| Código | `install`, `uninstall` | `status` |
|---|---|---|
| `0` | Concluído (também: nada a remover) | O serviço está em execução (systemd: `active`; launchd: `running`) |
| `2` | Uma linha `error:` indica o motivo: sem direitos de administrador ou sem root (macOS), o serviço existe, o anfitrião web não foi encontrado, systemd não está em execução, um passo falhou | Não foi possível ler o estado |
| `3` | – | Instalado, mas não está em execução |
| `4` | – | Não instalado |

Os códigos de `status` seguem `systemctl status` e a convenção LSB, pelo que os scripts podem testá-los diretamente.

## Páginas relacionadas {#related-pages}

- [Executar como serviço](../administration/running-as-a-service.md): a integração com o gestor de serviços, as regras do diretório de dados, a
  unidade systemd e o seu reforço de segurança, o acesso à GPU e o daemon launchd.
- [O diretório de dados](../administration/data-directory.md).
- Instalação no [Windows](../installation/windows.md), [Linux](../installation/linux.md) e [macOS](../installation/macos.md).
- [Referência da CLI](./index.md).

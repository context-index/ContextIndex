---
title: "Pacotes do agente cliente para macOS e Linux"
description: "Instale o agente cliente com o pacote para macOS ou com os pacotes Debian e RPM, execute-o em segundo plano para todos os utilizadores e distribua-o com um MDM (Jamf Pro, Intune) ou uma ferramenta de gestão de frotas (Ansible)."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Além dos arquivos descritos em [Agente cliente](./client-agent), cada versão tem pacotes de instalação do agente cliente para macOS e
Linux. Instalam o agente para todos os utilizadores do computador, iniciam-no em segundo plano na sessão de cada utilizador e leem uma
**configuração do computador** que a equipa de TI define uma única vez para todos os utilizadores. Cada utilizador continua a ligar o
computador à sua própria conta; nada do que um pacote instala consegue ler as pastas de outro utilizador.

| Plataforma | Pacote | Instala |
|---|---|---|
| macOS (Apple Silicon; Intel: `osx-x64`) | `contextindex-agent-<version>-osx-arm64.pkg`, `…-osx-x64.pkg` | `/usr/local/contextindex-agent/`, o comando `/usr/local/bin/contextindex-agent`, o LaunchAgent `/Library/LaunchAgents/local.contextindex.agent.plist` |
| Debian, Ubuntu (x64, ARM64) | `contextindex-agent-<version>-linux-x64.deb`, `…-linux-arm64.deb` | `/usr/bin/contextindex-agent`, a unidade de utilizador do systemd `contextindex-agent.service`, `/etc/contextindex-agent/agent.json` |
| Fedora, RHEL, AlmaLinux, Rocky Linux (x64, ARM64) | `contextindex-agent-<version>-linux-x64.rpm`, `…-linux-arm64.rpm` | o mesmo que o pacote Debian |

Verifique primeiro a transferência com o `SHA256SUMS.txt` da versão ([Verificar uma transferência](./verify-download)). A instalação
dos pacotes requer direitos de administrador; o próprio agente é sempre executado como o utilizador com sessão iniciada, nunca como root.

## macOS {#macos}

Num Mac Intel, use `contextindex-agent-<version>-osx-x64.pkg`; tudo o resto é igual.

```bash
sudo installer -pkg contextindex-agent-<version>-osx-arm64.pkg -target /
contextindex-agent --version
```

O pacote não está assinado com um Apple Developer ID e o executável tem uma assinatura ad hoc. `sudo installer`, um MDM e as
transferências com `curl` instalam-no sem qualquer pergunta. Um pacote transferido com um navegador e aberto no Finder é bloqueado pelo
Gatekeeper da primeira vez: abra-o com o botão direito do rato > **Abrir**, ou remova antes a marca de quarentena com
`xattr -d com.apple.quarantine contextindex-agent-<version>-osx-arm64.pkg` ([macOS Gatekeeper](./verify-download#macos-gatekeeper)).

Após a instalação, o agente é executado na sessão de cada utilizador (inicia-se ao iniciar sessão e, de imediato, para os utilizadores
com sessão iniciada durante a instalação). Enquanto um utilizador não ligar o computador, o agente aguarda o registo. Cada utilizador
executa depois uma única vez:

```bash
contextindex-agent enroll https://contextindex.example.org     # pede o código de registo do painel
contextindex-agent add ~/src/my-app
```

**Ficheiro de definições junto do pacote.** Quando um ficheiro chamado `contextindex-agent.json` se encontra na mesma pasta que o
pacote, a instalação adota as suas definições na configuração do computador. Utiliza o formato de `agent.json` (consulte
[Definições](#settings)); um `enrollmentCode` opcional liga o computador para o utilizador com sessão iniciada no ecrã durante a
instalação e nunca é escrito num ficheiro. Um código funciona uma única vez e apenas para a conta para a qual foi criado, por isso
utilize-o para um único computador, nunca num ficheiro que distribui a várias pessoas:

```json
{ "server": "https://contextindex.example.org", "enrollmentCode": "XXXX-XXXX-XXXX" }
```

**Desinstalação.** Execute primeiro `contextindex-agent logout` como cada utilizador, se o dispositivo também tiver de desaparecer do
servidor (ou revogue-o mais tarde no painel), e depois:

```bash
sudo /usr/local/contextindex-agent/uninstall.sh                                  # mantém a configuração do computador
sudo /usr/local/contextindex-agent/uninstall.sh --remove-machine-configuration   # elimina-a também
```

O script de desinstalação nunca elimina os dados de um utilizador: o registo, o estado e os registos de atividade permanecem na pasta
pessoal de cada utilizador (os caminhos estão em [Agente cliente](./client-agent#settings)).

## Debian e Ubuntu {#debian}

```bash
sudo apt install ./contextindex-agent-<version>-linux-x64.deb
contextindex-agent --version
```

## Fedora, RHEL e distribuições compatíveis {#rpm}

```bash
sudo dnf install ./contextindex-agent-<version>-linux-x64.rpm
contextindex-agent --version
```

### O que fazem os pacotes Linux {#linux-background}

- A unidade de utilizador do systemd `contextindex-agent.service` (em `/usr/lib/systemd/user`) é **ativada para todos os
  utilizadores** na primeira instalação (`systemctl --global enable`). Inicia-se no próximo início de sessão de cada utilizador e, de
  imediato, para os utilizadores com sessão iniciada durante a instalação. É executada com os direitos do utilizador e escreve o seu
  registo no journal e em `~/.local/state/contextindex-agent/logs`.
- Para impedir que o agente se inicie para todos, execute `sudo systemctl --global disable contextindex-agent.service`; as
  atualizações mantêm essa decisão. Um único utilizador desliga-o com `systemctl --user disable --now contextindex-agent.service`.
- O agente só sincroniza também quando um utilizador não tem sessão iniciada se o lingering estiver ativado
  (`sudo loginctl enable-linger <user>`).
- `/etc/contextindex-agent/agent.json` é um ficheiro de configuração do pacote: as atualizações nunca substituem as suas alterações.
- As atualizações reiniciam os agentes em execução com o novo executável. Remover o pacote (`apt remove`, `dnf remove`) para-os e
  remove o executável e a unidade; `apt purge` elimina também `/etc/contextindex-agent`. Nenhum passo do pacote toca nos dados de um
  utilizador.

## O ícone no Linux e no macOS {#tray-icon}

Os pacotes adicionam a entrada de arranque automático XDG `/etc/xdg/autostart/contextindex-agent-tray.desktop`, pelo que o
[ícone](./client-agent#tray-icon) aparece no próximo início de sessão no ambiente de trabalho; `autostart install` escreve a mesma entrada
para o executável instalado. Um utilizador desliga-o com um ficheiro com esse nome em `~/.config/autostart/` que contenha
`Hidden=true`. O ícone precisa do GTK 3 e de `libayatana-appindicator3` (ou `libappindicator3`); o GNOME só o mostra com uma extensão
AppIndicator. Sem eles, e em servidores, o agente funciona como antes e `contextindex-agent tray` explica porque não há ícone. No macOS,
o arranque em segundo plano do agente mostra o ícone na barra de menus.

## Definições para todos os utilizadores {#settings}

A configuração do computador contém as definições que a equipa de TI decide para todos os utilizadores; o formato é o de `agent.json`:

```json
{
  "server": "https://contextindex.example.org",
  "proxy": "http://proxy.example.org:8080",
  "tls": { "extraRootCertificate": "/etc/ssl/certs/company-root-ca.pem" },
  "extraExcludePatterns": ["*.log", "tmp/"],
  "locked": true
}
```

| Definição | Significado |
|---|---|
| `server` | O endereço do servidor que `enroll` utiliza quando o utilizador não indica nenhum. |
| `deviceName` | O nome do dispositivo apresentado no painel (predefinição: o nome do computador). |
| `proxy` | Um proxy explícito em vez do proxy do sistema. |
| `tls.extraRootCertificate` | Um certificado de raiz considerado fidedigno além dos do sistema (um proxy que inspeciona TLS, uma autoridade de certificação privada). |
| `extraExcludePatterns` | Padrões excluídos além das regras do servidor (o agente só pode ser mais restritivo do que o servidor). |
| `debounceSeconds`, `rescanMinutes`, `heartbeatMinutes` | Temporização da sincronização em segundo plano. |
| `locked` | `true`: estas definições prevalecem sobre as definições próprias dos utilizadores, o ambiente e as opções da linha de comandos. |

O ficheiro é `/Library/Application Support/ContextIndex Agent/agent.json` no macOS e `/etc/contextindex-agent/agent.json` no Linux.
Todos os utilizadores o podem ler, pelo que não pode conter segredos (nem códigos de registo, nem palavras-passe de proxy). Escreva-o
com a sua ferramenta de implementação, ou com `sudo contextindex-agent configure --scope machine --server https://contextindex.example.org`.
`contextindex-agent configure` mostra a cada utilizador que valor prevalece e de onde vem.

## Distribuir com um MDM (macOS) {#mdm}

1. **Pacote.** Carregue `contextindex-agent-<version>-osx-arm64.pkg` no seu MDM como pacote de instalação: no Jamf Pro como pacote
   numa política, no Microsoft Intune como aplicação macOS (PKG), no Kandji ou no Mosyle como aplicação personalizada. As instalações
   por MDM não são bloqueadas pelo Gatekeeper.
2. **Definições.** Implemente um perfil de configuração para o domínio de preferências `com.contextindex.agent`. O repositório tem um
   exemplo:
   [`contrib/mdm/com.contextindex.agent.mobileconfig`](https://github.com/context-index/ContextIndex/blob/main/contrib/mdm/com.contextindex.agent.mobileconfig)
   (defina o endereço do seu servidor e novos valores de `PayloadUUID` com `uuidgen`). No Jamf Pro pode, em alternativa, carregar
   apenas as definições em **Application & Custom Settings**; no Intune, como **Preference file** para o domínio
   `com.contextindex.agent`. As chaves são as da tabela acima. As definições de um perfil são impostas: prevalecem sobre todas as
   outras origens, tal como uma configuração do computador bloqueada.
3. **Registo.** Cada utilizador liga o computador uma única vez com `contextindex-agent enroll` e um código do painel
   (<span class="ci-ui" data-key="NavClientAgent">Agente cliente</span>); o endereço do servidor vem do perfil. Um código de registo
   pertence a um único utilizador e funciona uma única vez, por isso nunca o coloque num perfil nem num ficheiro de definições partilhado.

**Permissões de privacidade.** As pastas em Secretária, Documentos e Transferências estão protegidas pelo macOS: o agente pode precisar
da autorização do utilizador e, como tem uma assinatura ad hoc, um perfil de privacidade (PPPC) não o pode autorizar antecipadamente, e
o macOS pode voltar a pedir após uma atualização. Recomende que as pastas sincronizadas fiquem noutro local, por exemplo em `~/src` ou
`~/Projects`.

## Distribuir com uma ferramenta de gestão de frotas (Linux) {#fleet}

Instale o pacote a partir do seu próprio repositório ou partilha de ficheiros, escreva a configuração do computador e deixe o registo a
cargo de cada utilizador. Um exemplo com Ansible:

```yaml
- name: Agente cliente do ContextIndex
  hosts: workstations
  become: true
  tasks:
    - name: Pacote (Debian e Ubuntu; para o RPM, utilize ansible.builtin.dnf)
      ansible.builtin.apt:
        deb: "https://files.example.org/contextindex/contextindex-agent-{{ version }}-linux-x64.deb"
    - name: Configuração do computador para todos os utilizadores
      ansible.builtin.copy:
        dest: /etc/contextindex-agent/agent.json
        mode: "0644"
        content: |
          { "server": "https://contextindex.example.org", "locked": true }
```

O Puppet, o Salt ou o Chef fazem o mesmo: o recurso do pacote e, depois, o ficheiro `/etc/contextindex-agent/agent.json`. As imagens
criadas sem um systemd em execução também ficam com a unidade ativada; esta inicia-se no primeiro início de sessão.

## Resolução de problemas {#troubleshooting}

| Sintoma | O que fazer |
|---|---|
| macOS: *não é possível abrir «contextindex-agent-….pkg»* | Abra o pacote com o botão direito do rato > **Abrir**, ou remova a marca de quarentena com `xattr` (consulte [macOS](#macos)). |
| macOS: o ficheiro de definições não foi adotado | Tem de se chamar exatamente `contextindex-agent.json` e estar junto do pacote. O registo do instalador indica o motivo: `grep contextindex-agent /var/log/install.log`. |
| O agente não é executado em segundo plano | macOS: `launchctl print gui/$(id -u)/local.contextindex.agent`. Linux: `systemctl --user status contextindex-agent.service` e `systemctl --global is-enabled contextindex-agent.service`. |
| Uma definição não tem efeito | `contextindex-agent configure` mostra cada valor com a sua origem: uma configuração do computador bloqueada ou um perfil MDM prevalece sobre as definições próprias do utilizador. |
| O dispositivo continua listado após a desinstalação | Remover o pacote mantém o registo no servidor. Revogue o dispositivo no painel, ou execute `contextindex-agent logout` antes de desinstalar. |

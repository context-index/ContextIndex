---
title: "Instalar no Linux"
description: "Instale o ContextIndex a partir do arquivo da versão no Linux x64 ou ARM64: pacotes, transferência e verificação, um serviço systemd com um utilizador próprio, um proxy inverso, controladores de GPU e o diretório de dados."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Esta página descreve a instalação do arquivo da versão no **Linux x64 ou ARM64**: primeiro para uso pessoal e depois como **serviço systemd** num servidor.
Os comandos usam os nomes dos pacotes do Debian e do Ubuntu; outras distribuições têm os mesmos pacotes com nomes semelhantes.

## Requisitos {#requirements}

| Pacote | Necessário para | Instalação |
|---|---|---|
| ICU | .NET (sempre) | Presente em quase todas as distribuições (`libicu*`) |
| `libgomp1` | O Chat de IA local (runtime OpenMP do llama.cpp) | `sudo apt install libgomp1` |
| `git` | Indexação com suporte para Git (opcional, recomendado) | `sudo apt install git` |
| `libvulkan1` e um controlador de GPU | Aceleração do Chat de IA local com GPU, **apenas x64** (opcional) | `sudo apt install libvulkan1 mesa-vulkan-drivers` (AMD, Intel) ou o controlador NVIDIA |

Os arquivos da versão são compilados para distribuições baseadas em glibc. O Alpine e outras distribuições baseadas em musl não são suportados pelos
arquivos da versão (use a [imagem Docker](./docker) nesses casos). Em ARM64, o Chat de IA local é executado apenas na CPU.

```bash
sudo apt update
sudo apt install libgomp1 git
```

## Pacote de instalação (recomendado para um serviço) {#installer-package}

Os pacotes **deb** (Debian, Ubuntu) e **rpm** (Fedora, RHEL e distribuições compatíveis) instalam o ContextIndex como serviço systemd num só passo.
São a escolha certa para uma máquina que disponibiliza o ContextIndex em permanência. Os passos 1 a 3 abaixo descrevem o arquivo.

| Pacote | Distribuições | Arquiteturas |
|---|---|---|
| `contextindex-0.9.0-beta.3-linux-x64.deb`, `contextindex-0.9.0-beta.3-linux-arm64.deb` | Debian 12 e Ubuntu (testadas) e compatíveis | x86-64, ARM64 |
| `contextindex-0.9.0-beta.3-linux-x64.rpm`, `contextindex-0.9.0-beta.3-linux-arm64.rpm` | Fedora e AlmaLinux 9 (testadas), RHEL 9 e compatíveis | x86-64, ARM64 |

Os pacotes precisam de systemd e declaram as suas bibliotecas como dependências (o gestor de pacotes instala-as); as bibliotecas da GPU são apenas
recomendadas. **Limite:** em `linux-arm64`, o chat de IA local precisa de glibc 2.38 (as bibliotecas do llama.cpp); com uma glibc mais antiga, como a do
Debian 12 ou do RHEL 9 e derivados, só os modelos de chat locais não carregam e tudo o resto funciona.

1. Transfira o pacote da sua distribuição e arquitetura e `SHA256SUMS.txt` da página GitHub Releases do projeto e verifique
   o ficheiro ([Verificar uma transferência](./verify-download)):

   ```bash
   sha256sum -c SHA256SUMS.txt --ignore-missing
   ```

2. Instale-o com o gestor de pacotes. Debian e Ubuntu:

   ```bash
   sudo apt install ./contextindex-0.9.0-beta.3-linux-x64.deb      # linux-arm64.deb on ARM64
   ```

   Fedora, RHEL e distribuições compatíveis:

   ```bash
   sudo dnf install ./contextindex-0.9.0-beta.3-linux-x64.rpm      # linux-arm64.rpm on ARM64
   ```

3. Verifique o serviço e leia no journal o token de configuração de utilização única de uma instalação nova:

   ```bash
   contextindex service status
   sudo journalctl -u contextindex -f
   ```

4. Abra **http://127.0.0.1:5184** e conclua a [configuração inicial](../getting-started/first-run-setup).

| O quê | Onde |
|---|---|
| O programa | `/opt/contextindex` (o conteúdo do arquivo) |
| A CLI | `/usr/bin/contextindex` |
| O serviço | `contextindex.service`, executado pelo utilizador de sistema `contextindex`, criado e iniciado por `contextindex service install`; arranca com o sistema |
| O diretório de dados | `/var/lib/contextindex` (modo `0700`), e não `~/.local/share/contextindex` |
| O registo e o token de configuração | `journalctl -u contextindex` |

Sem o systemd em execução (por exemplo, ao construir uma imagem de contentor), o pacote instala apenas os ficheiros e indica como iniciar o
anfitrião web ou executar mais tarde `sudo contextindex service install`. A unidade, o seu reforço de segurança e o acesso à GPU são os mesmos que em
[Instalar como servidor](#3-install-as-a-server-systemd-system-service) e em
[Executar como serviço](../administration/running-as-a-service.md#linux-systemd).

**Atualização:** instale o pacote da nova versão com o mesmo comando; os ficheiros são substituídos e o serviço reinicia (um serviço
que tenha parado ou desativado continua assim no Debian e no Ubuntu). [Atualização](./upgrading#installer-packages) descreve os passos.

**Remoção:**

```bash
sudo apt remove contextindex      # Debian, Ubuntu
sudo dnf remove contextindex      # Fedora, RHEL and compatible
```

Isto para e remove o serviço e o programa. O utilizador de sistema `contextindex` e o diretório de dados `/var/lib/contextindex` são
sempre mantidos, também com `apt purge`: apague-os você mesmo se já não precisar deles ([Desinstalação](./uninstall)).

## 1. Transferir e verificar {#1-download-and-verify}

Transfira `contextindex-<version>-linux-x64.tar.gz` (ou `linux-arm64`) e `SHA256SUMS.txt` da página de versões do projeto no GitHub e, em seguida:

```bash
sha256sum -c SHA256SUMS.txt --ignore-missing
# contextindex-<version>-linux-x64.tar.gz: OK
gh attestation verify contextindex-<version>-linux-x64.tar.gz --repo context-index/ContextIndex   # optional: build provenance
```

Recomendado: verifique a assinatura de `SHA256SUMS.txt` com o cosign ([Verificar uma transferência](./verify-download#signature)).

## 2. Instalar para uso pessoal {#2-install-for-your-own-use}

```bash
mkdir -p ~/.local/opt
tar -xzf contextindex-<version>-linux-x64.tar.gz -C ~/.local/opt
~/.local/opt/contextindex-<version>-linux-x64/web/ContextIndex.Web
```

O registo mostra o diretório de dados e o endereço:

```text
info: ContextIndex.Startup[0]
      ContextIndex data directory: /home/<you>/.local/share/contextindex; database: Sqlite (default); deployment mode: Local
info: Microsoft.Hosting.Lifetime[14]
      Now listening on: http://127.0.0.1:5184
```

Abra **http://127.0.0.1:5184** e conclua a [configuração inicial](../getting-started/first-run-setup). <kbd>Ctrl</kbd>+<kbd>C</kbd>
termina o ContextIndex.

Coloque a CLI no seu `PATH`, para os agentes de programação e o terminal:

```bash
ln -sf ~/.local/opt/contextindex-<version>-linux-x64/cli/contextindex ~/.local/bin/contextindex
contextindex info
```

`~/.local/bin` fora do `PATH`, uma ligação para todas as contas, *command not found*: [Instalar a CLI](../cli/install.md#linux).

### Arranque ao iniciar sessão (serviço de utilizador systemd) {#start-at-sign-in-systemd-user-service}

```ini title="~/.config/systemd/user/contextindex.service"
[Unit]
Description=ContextIndex (personal)

[Service]
ExecStart=%h/.local/opt/contextindex-<version>-linux-x64/web/ContextIndex.Web
WorkingDirectory=%h/.local/opt/contextindex-<version>-linux-x64/web
Restart=on-failure
TimeoutStopSec=30

[Install]
WantedBy=default.target
```

```bash
systemctl --user daemon-reload
systemctl --user enable --now contextindex
journalctl --user -u contextindex -f        # the log
```

O serviço de utilizador é executado com a sua conta e o seu diretório de dados (`~/.local/share/contextindex`) e para quando termina a sessão, a menos
que a permanência após o fim da sessão esteja ativada (`loginctl enable-linger $USER`).

## 3. Instalar como servidor (serviço de sistema systemd) {#3-install-as-a-server-systemd-system-service}

O anfitrião web integra-se com o systemd (`Type=notify`: comunica quando está pronto e quando encerra, e escreve registos no journal com prioridades).
[`contextindex service install`](../cli/service.md) configura o serviço a partir da unidade de exemplo com segurança reforçada incluída no arquivo da versão
(`contrib/systemd/contextindex.service`). Esta organização mantém o programa, os dados e a configuração separados:

| Caminho | Conteúdo |
|---|---|
| `/opt/contextindex/contextindex-<version>-linux-x64/` | O programa, uma pasta por versão |
| `/opt/contextindex/current` | Uma ligação simbólica para a versão em uso |
| `/var/lib/contextindex/` | O diretório de dados, pertencente ao utilizador do serviço (modo `0700`) |
| `/etc/systemd/system/contextindex.service` | A unidade |
| `/etc/contextindex/contextindex.env` | Opcional: definições com segredos (variáveis de ambiente), que apenas root pode ler |

```bash
# the program
sudo mkdir -p /opt/contextindex
sudo tar -xzf contextindex-<version>-linux-x64.tar.gz -C /opt/contextindex
sudo ln -sfn /opt/contextindex/contextindex-<version>-linux-x64 /opt/contextindex/current

# the service: user, GPU group, data directory, unit, enable and start
sudo /opt/contextindex/current/cli/contextindex service install --web /opt/contextindex/current/web/ContextIndex.Web
contextindex service status
sudo journalctl -u contextindex -f
```

`service install` cria o utilizador de sistema `contextindex` (sem shell de início de sessão), adiciona-o ao grupo `render` para acesso à GPU, cria
`/var/lib/contextindex`, escreve a unidade com estes caminhos e executa `systemctl enable --now`. Sem `sudo`, escreve a unidade na
pasta atual e apresenta os comandos a executar. A unidade define explicitamente o diretório de dados
(`Environment=ContextIndex__DataDirectory=/var/lib/contextindex`), reinicia o anfitrião após uma falha e reforça a sua segurança
(`ProtectSystem=strict`, `ProtectHome=read-only`, sem capabilities, …) sem ocultar a GPU. Tudo sobre a unidade, o reforço da sua segurança,
o acesso à GPU e as atualizações: [Executar como serviço](../administration/running-as-a-service.md#linux-systemd).

:::warning[O serviço tem o seu próprio diretório de dados]

O serviço usa `/var/lib/contextindex`, em vez do `~/.local/share/contextindex` da sua conta: o primeiro arranque é uma **nova
instalação** com a sua própria configuração inicial. Para disponibilizar uma instalação que já criou, consulte
[Instalação existente](../administration/running-as-a-service.md#existing-installation).

:::

As definições adicionais são colocadas na unidade como linhas `Environment=` (`sudo systemctl edit contextindex`), e os segredos num ficheiro de ambiente
que apenas root pode ler:

```bash
sudo install -d -m 0700 /etc/contextindex
sudo install -m 0600 /dev/null /etc/contextindex/contextindex.env
sudoedit /etc/contextindex/contextindex.env      # NAME=value lines, for example the PostgreSQL connection string
sudo systemctl edit contextindex                 # add: [Service] EnvironmentFile=/etc/contextindex/contextindex.env
sudo systemctl restart contextindex
```

O serviço escuta em `127.0.0.1:5184`; a partir de outro computador, use um túnel SSH (`ssh -L 5184:127.0.0.1:5184 server`) e
`http://127.0.0.1:5184` no seu navegador. O token de configuração para a configuração inicial encontra-se no journal
(`sudo journalctl -u contextindex | grep 'setup token'`); para gerar um novo:
`sudo -u contextindex /opt/contextindex/current/cli/contextindex setup-token --new --data /var/lib/contextindex`. Em alternativa,
crie o administrador sem navegador:

```bash
sudo -u contextindex env CONTEXTINDEX_ADMIN_PASSWORD='<password>' \
  /opt/contextindex/current/cli/contextindex --data /var/lib/contextindex setup-admin admin
```

:::warning[Execute a CLI como utilizador do serviço]

A CLI tem de usar o mesmo diretório de dados, a mesma base de dados e o mesmo conjunto de chaves que o serviço. Lê **apenas variáveis
de ambiente** (e `--data`), sem ler `appsettings.json` nem a unidade. Execute-a como utilizador do serviço com o diretório de dados do serviço (e
as variáveis de `contextindex.env`, caso use esse ficheiro), por exemplo
`sudo -u contextindex /opt/contextindex/current/cli/contextindex --data /var/lib/contextindex info`.

:::

### Proteger o conjunto de chaves {#protect-the-key-ring}

No Linux, o conjunto de chaves em `<data>/keys` (que encripta as palavras-passe de base de dados guardadas, a ligação PostgreSQL de `database.json`, as chaves
OAuth e os cookies de início de sessão) é armazenado **sem encriptação**, a menos que forneça um certificado ao ContextIndex. O ContextIndex define as permissões do
diretório de dados e de `keys/` como `0700`. Num servidor, adicione um certificado PFX:

```bash
ContextIndex__DataProtection__CertificatePath=/etc/contextindex/dataprotection.pfx
ContextIndex__DataProtection__CertificatePassword=<password>
```

Guarde o certificado com as suas cópias de segurança: sem ele, não é possível ler um conjunto de chaves restaurado.

### Um servidor de equipa: modo Central atrás de um proxy inverso {#a-team-server-central-mode-behind-a-reverse-proxy}

Para uma equipa, o ContextIndex é executado em **modo Central** atrás de um proxy inverso que termina as ligações HTTPS. Adicione a `contextindex.env` (ou como
linhas `Environment=` da unidade):

```bash
ContextIndex__DeploymentMode=Central
ContextIndex__PublicBaseUrl=https://contextindex.example.org
ContextIndex__AllowedSourceRoots__0=/srv/sources
ContextIndex__TrustedProxies__0=127.0.0.1
ContextIndex__AllowInsecureHttp=true          # only because the proxy talks plain HTTP to ContextIndex on the same machine
AllowedHosts=contextindex.example.org
ASPNETCORE_URLS=http://127.0.0.1:5184
```

- O **modo Central** indexa apenas pastas sob `AllowedSourceRoots` e recusa todos os caminhos locais até serem configuradas as raízes. Coloque os
  repositórios nessas pastas, com permissão de leitura para o utilizador `contextindex`.
- O **proxy** tem de encaminhar ligações WebSocket (a interface web mantém uma ligação ativa). Um exemplo com nginx:

```nginx
server {
    listen 443 ssl;
    server_name contextindex.example.org;
    # ssl_certificate ... ; ssl_certificate_key ... ;

    location / {
        proxy_pass http://127.0.0.1:5184;
        proxy_http_version 1.1;
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto $scheme;
        proxy_set_header Upgrade $http_upgrade;
        proxy_set_header Connection "upgrade";
        proxy_read_timeout 300s;
    }
}
```

Em seguida, escolha PostgreSQL ([PostgreSQL com pgvector](./postgresql)), configure o início de sessão único e as permissões dos projetos. Os detalhes do
modo Central encontram-se em [Modos de implementação](../administration/deployment-modes) e [Reforço da segurança](../administration/security-hardening).

## Repositórios Git de outros utilizadores {#git-repositories-of-other-users}

O Git recusa-se a trabalhar num repositório que pertença a outro utilizador do sistema operativo (*dubious ownership*). Quando o utilizador do serviço indexa
repositórios que não lhe pertencem, a indexação com suporte para Git não funciona nesses repositórios: uma pasta da árvore de trabalho é então lida como ficheiros simples (sem branch,
sem commit, sem indicadores de alterações sem commit), e uma pasta com o modo Git <span class="ci-ui" data-key="GitModeRef">Branch / tag / commit</span> falha. Faça com que
o utilizador do serviço seja o proprietário dos repositórios (ou os clone) ou, **apenas para repositórios fidedignos**, defina
`CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES=true` para o serviço (a verificação de propriedade do Git fica então desativada para o ContextIndex).

## Aceleração com GPU {#gpu-acceleration}

Por predefinição, o NVIDIA Container Toolkit usa `compute,utility`. Assim, o `nvidia-smi` pode detetar a GPU mesmo que faltem o controlador Vulkan da NVIDIA e o respetivo manifesto (ICD). A conversa local e os embeddings com WebGPU precisam desse controlador. Ao criar o contentor, acrescenta `--gpus all -e NVIDIA_DRIVER_CAPABILITIES=compute,utility,graphics` a `docker run`. No Kaggle ou num cluster Kubernetes que imponha estas capacidades, usa o pacote de aceleração NVIDIA (CUDA) quando estiver disponível.

No **Linux x64**, o Chat de IA local pode usar GPU NVIDIA, AMD e Intel através de Vulkan:

```bash
sudo apt install libvulkan1 mesa-vulkan-drivers vulkan-tools   # AMD and Intel (Mesa)
# NVIDIA: install the proprietary driver of your distribution (it includes its Vulkan driver), plus libvulkan1
vulkaninfo --summary                                            # lists the devices Vulkan sees
```

É necessária uma GPU compatível com Vulkan 1.2 ou posterior; os renderizadores por software, como o llvmpipe, não são usados. Um serviço de sistema precisa de acesso aos
nós de dispositivo da GPU: o utilizador do serviço tem de pertencer ao grupo proprietário desses nós, normalmente `render` (em sistemas mais antigos: `video`); `service install` adiciona-o.
A unidade não usa as definições que ocultariam a GPU (`PrivateDevices=`, `ProtectClock=`, `DevicePolicy=`); consulte
[Acesso à GPU](../administration/running-as-a-service.md#gpu-access). Em ARM64, o
chat é executado na CPU. Consulte [A GPU não é utilizada](../troubleshooting/gpu-not-used).

## Ficheiros e pastas {#files-and-folders}

| Caminho | Conteúdo |
|---|---|
| Onde extraiu o arquivo da versão | O programa |
| `~/.local/share/contextindex` (ou `$XDG_DATA_HOME/contextindex`, ou `ContextIndex__DataDirectory`) | O [diretório de dados](../administration/data-directory) |
| O journal (`journalctl`) ou o seu terminal | O registo: o ContextIndex escreve-o apenas na consola |

## Resolução de problemas {#troubleshooting}

| Sintoma | Causa | Solução |
|---|---|---|
| `Couldn't find a valid ICU package installed on the system.` | Falta o ICU. | Instale o pacote ICU da sua distribuição (`libicu*`). |
| O Chat de IA não consegue carregar um modelo: *the native llama.cpp runtime could not be loaded on this platform* | Falta `libgomp1`. | `sudo apt install libgomp1`, reinicie o ContextIndex. |
| *address already in use* | A porta 5184 está ocupada. | Pare o outro processo ou defina `ASPNETCORE_URLS=http://127.0.0.1:<port>`. |
| O utilizador do serviço não consegue ler uma pasta de origem | Permissões dos ficheiros. | Conceda ao utilizador `contextindex` acesso de leitura (e de execução nas pastas) ou adicione-o ao grupo proprietário. |
| O modo Monitorizar não reage a alterações em repositórios grandes | Foram atingidos os limites de inotify do kernel. A página do projeto mostra um aviso, os administradores recebem a notificação `indexing.watch_failed` e a mensagem indica `fs.inotify.max_user_watches` e `fs.inotify.max_user_instances`. | Aumente os dois limites (`sysctl`, consulte [O modo Monitorizar parou](../troubleshooting/indexing-problems#watch-failed)) ou use o modo *Intervalo*. |
| O serviço arranca com uma instalação vazia | Usa o seu próprio diretório de dados, `/var/lib/contextindex`, em vez do da sua conta. | Consulte [Instalação existente](../administration/running-as-a-service.md#existing-installation). |
| Todos têm de iniciar sessão novamente após um restauro ou uma mudança de localização | O conjunto de chaves está em falta ou foi substituído. | Restaure `keys/` juntamente com as bases de dados (e o certificado, caso use um). |

Mais: [Resolução de problemas](../troubleshooting/).

## Páginas relacionadas {#related-pages}

- [Docker e Docker Compose](./docker)
- [Atualização](./upgrading), [Cópia de segurança e restauro](./backup-and-restore), [Desinstalar](./uninstall)
- [Modos de implementação](../administration/deployment-modes)

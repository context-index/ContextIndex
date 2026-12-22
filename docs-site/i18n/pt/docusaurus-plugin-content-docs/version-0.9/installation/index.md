---
title: "Instalação"
description: "Escolha como instalar o ContextIndex: arquivo da versão por plataforma, Docker, SQLite ou PostgreSQL; o que é instalado e onde."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

O ContextIndex é instalado com um pacote de instalação nativo (Windows, macOS, Debian, Ubuntu, Fedora, RHEL), extraindo um arquivo ou
iniciando um contentor. O arquivo não precisa de instalador, de entrada no registo nem de alterações em todo o sistema: o programa é uma pasta e
tudo o que guarda está no seu **diretório de dados**.

## Escolher a instalação {#choose-your-installation}

| Situação | Instalação | Base de dados | Modo |
|---|---|---|---|
| O seu próprio PC Windows | [Windows](./installation/windows) | [SQLite](./installation/sqlite) | Local |
| A sua própria estação de trabalho Linux | [Linux](./installation/linux) | SQLite | Local |
| Um Mac com Apple Silicon | [macOS](./installation/macos) | SQLite | Local |
| Um teste rápido, ou se utiliza habitualmente contentores | [Docker](./installation/docker) | SQLite | Local |
| Um servidor para uma equipa | [Linux](./installation/linux) com um serviço systemd, ou [Docker](./installation/docker) com a sobreposição do PostgreSQL | [PostgreSQL com pgvector](./installation/postgresql) | [Central](./administration/deployment-modes) |

Todas as instalações têm as mesmas funcionalidades. A aceleração por GPU do Chat de IA local está disponível apenas nos arquivos das versões para
Windows x64 e Linux x64 (consulte [Requisitos do sistema](./getting-started/system-requirements#gpu-optional)); no Windows ARM64, é executado
na CPU. Os Macs Intel recebem apenas o [agente cliente](./installation/client-agent), não o servidor
([Windows ARM64 e Macs Intel](./getting-started/system-requirements#windows-arm64-and-intel-macs)).

## O que é instalado e onde {#what-is-installed-where}

| Componente | Localização | Substituído numa atualização |
|---|---|---|
| O programa: `web/` (anfitrião web) e `cli/` (ferramenta de linha de comandos e servidor MCP local) | A pasta para onde extrai o arquivo, ou a imagem do contentor | sim: uma nova pasta por versão |
| Os dados: bases de dados, conjunto de chaves, modelos, espelhos Git, plugins, cópias de segurança | O [diretório de dados](./administration/data-directory) | não: permanece e é atualizado no mesmo local |
| Bases de dados PostgreSQL (apenas com PostgreSQL) | O seu servidor PostgreSQL | não: atualizadas com `contextindex migrate --confirm-backup` |

O diretório de dados predefinido:

| Plataforma | Diretório de dados |
|---|---|
| Windows | `%LOCALAPPDATA%\ContextIndex` |
| macOS | `~/Library/Application Support/ContextIndex` |
| Linux | `$XDG_DATA_HOME/contextindex`, caso contrário `~/.local/share/contextindex` |
| Docker | `/data` no contentor (o volume `contextindex-data`) |

A predefinição depende da **conta de utilizador** que executa o ContextIndex. Para utilizar outra pasta, defina a variável de ambiente
`ContextIndex__DataDirectory` (ou `CONTEXTINDEX_DATA`) para o anfitrião web **e** para a CLI e o servidor MCP, ou passe `--data <folder>`
à CLI.

## Pacotes de instalação {#installer-packages}

Para **uma máquina que executa o ContextIndex em permanência**, o pacote de instalação é o caminho mais simples: instala o programa, coloca
o comando `contextindex` no `PATH` e regista e inicia o serviço (`contextindex service install`). Cada versão inclui estes
pacotes ao lado dos arquivos:

| Ficheiro | Para | Instala em |
|---|---|---|
| `contextindex-<version>-win-x64.msi`, `contextindex-<version>-win-arm64.msi` | Windows x64, Windows ARM64 | `C:\Program Files\ContextIndex` |
| `contextindex-<version>-osx-arm64.pkg` | macOS com Apple Silicon | `/usr/local/contextindex` |
| `contextindex-<version>-linux-x64.deb`, `contextindex-<version>-linux-arm64.deb` | Debian e Ubuntu | `/opt/contextindex` |
| `contextindex-<version>-linux-x64.rpm`, `contextindex-<version>-linux-arm64.rpm` | Fedora, RHEL e distribuições compatíveis | `/opt/contextindex` |

Todos os pacotes constam de `SHA256SUMS.txt` ([Verificar uma transferência](./installation/verify-download)). Os comandos e o que cada pacote faz
estão nas páginas de cada plataforma: [Windows](./installation/windows#installer-package), [macOS](./installation/macos#installer-package),
[Linux](./installation/linux#installer-package). O serviço tem o seu **próprio diretório de dados**, e não o da sua conta de utilizador, e
a remoção de um pacote nunca o apaga. Para uso pessoal com a sua própria conta, em que o ContextIndex mantém o seu diretório de dados (e, no
Windows, a GPU), o arquivo continua a ser a melhor escolha. As instalações por pacote são atualizadas com o gestor de pacotes ou com um
instalador mais recente ([Atualização](./installation/upgrading#installer-packages)); o atualizador da aplicação não as substitui.

## O arquivo da versão {#the-release-archive}

Cada versão inclui estes ficheiros:

| Ficheiro | Conteúdo |
|---|---|
| `contextindex-<version>-win-x64.zip` | Windows x64 |
| `contextindex-<version>-win-arm64.zip` | Windows ARM64 |
| `contextindex-<version>-linux-x64.tar.gz` | Linux x64 (glibc) |
| `contextindex-<version>-linux-arm64.tar.gz` | Linux ARM64 |
| `contextindex-<version>-osx-arm64.tar.gz` | macOS em Apple Silicon |
| `contextindex-<version>-docker.zip` | Os [ficheiros de arranque](./installation/docker#start-file) e os ficheiros Compose para Docker com PostgreSQL |
| `SHA256SUMS.txt` | A soma de verificação SHA-256 de cada ficheiro da versão |
| `SHA256SUMS.txt.sigstore.json` | A assinatura Sigstore sem chave de `SHA256SUMS.txt` |
| `*.spdx.json` | Listas de materiais de software (SPDX 2.3) |
| `ContextIndex.Cli.<version>.nupkg`, `ContextIndex.Cli.<rid>.<version>.nupkg` | A CLI como ferramenta .NET: um pacote de encaminhamento e um pacote por plataforma (`win-x64`, `win-arm64`, `linux-x64`, `linux-arm64`, `osx-arm64`). Opcional, para máquinas com o SDK do .NET 11; consulte [Referência da CLI](../cli/index.md#net-tool) |

Um arquivo contém uma pasta:

```text
contextindex-<version>-<platform>/
├── web/                    the web host: ContextIndex.Web(.exe), appsettings.json, the native libraries
├── cli/                    the CLI and local MCP server: contextindex(.exe)
├── LICENSE.md
├── THIRD-PARTY-NOTICES.md
├── README.md
├── CHANGELOG.md
└── VERSION
```

Os arquivos são **autónomos** (incluem o runtime do .NET 11; não é necessário instalar mais nada) e **não são de ficheiro único**: as
bibliotecas nativas e os plugins são carregados a partir da pasta, por isso mantenha todo o conteúdo da pasta junto.

### Verificar a transferência {#verify-the-download}

```bash
sha256sum -c SHA256SUMS.txt --ignore-missing
```

O ficheiro `SHA256SUMS.txt` é assinado sem chave com Sigstore pelo pipeline de publicação, e cada ficheiro tem uma atestação de proveniência da compilação.
[Verificar uma transferência](./installation/verify-download) contém os comandos para Windows, macOS e Linux, a verificação da assinatura com cosign, a
ferramenta .NET e a imagem Docker:

```bash
gh attestation verify contextindex-<version>-linux-x64.tar.gz --repo context-index/ContextIndex
```

:::note[Assinatura de código]

Os binários para macOS têm uma assinatura ad hoc e não são notarizados: o macOS bloqueia-os até que remova o atributo de quarentena (consulte
[macOS](./installation/macos#gatekeeper-and-quarantine)). Os binários para Windows não têm assinatura Authenticode: o Windows SmartScreen pode apresentar um aviso quando os
iniciar pela primeira vez (consulte [Windows](./installation/windows#smartscreen)). Ambos os avisos são explicados em
[Verificar uma transferência](./installation/verify-download#windows-smartscreen).

:::

## Os passos de qualquer instalação {#the-steps-of-every-installation}

1. Instale o programa (extraia o arquivo ou obtenha a imagem).
2. Inicie o anfitrião web e abra `http://127.0.0.1:5184`.
3. Conclua a [configuração inicial](./getting-started/first-run-setup): escolha a base de dados e crie o administrador.
4. Opcional: transfira o modelo de embedding (IA → Modelos e embeddings) para a pesquisa semântica.
5. Adicione projetos, indexe-os e ligue os seus agentes de programação ([Início rápido](./getting-started/quick-start)).
6. Para utilização permanente: execute o ContextIndex [como serviço](./administration/running-as-a-service) (`contextindex service install` no
   Windows e no Linux) ou no início de sessão, e planeie [cópias de segurança](./installation/backup-and-restore).

## Páginas desta secção {#pages-of-this-section}

- [Windows](./installation/windows), [Linux](./installation/linux), [macOS](./installation/macos): o arquivo da versão, o arranque, a execução em segundo plano, a firewall,
  os controladores da GPU.
- [Docker e Docker Compose](./installation/docker): a imagem, os ficheiros Compose, as variáveis `.env`, a sobreposição do PostgreSQL.
- [Verificar uma transferência](./installation/verify-download): somas de verificação, a assinatura sem chave, a proveniência da compilação, SmartScreen e Gatekeeper.
- [SQLite](./installation/sqlite) e [PostgreSQL com pgvector](./installation/postgresql): as bases de dados.
- [Atualização](./installation/upgrading), [Cópia de segurança e restauro](./installation/backup-and-restore), [Desinstalar](./installation/uninstall).

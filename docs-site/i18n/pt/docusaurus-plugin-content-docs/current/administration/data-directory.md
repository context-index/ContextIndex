---
title: O diretório de dados
description: Onde o ContextIndex guarda as bases de dados, os modelos, as chaves, os plugins e os registos, o que é cada ficheiro e pasta, como mover o diretório, as suas permissões e de que elementos fazer cópia de segurança.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

O **diretório de dados** contém tudo o que o ContextIndex guarda no disco: a base de dados de gestão (com SQLite), as bases de dados dos projetos,
os modelos transferidos, o conjunto de chaves que encripta os segredos armazenados, os plugins, os espelhos Git e as cópias de segurança. A pasta do programa contém apenas o
programa; podes substituí-la numa atualização sem tocar nos teus dados.

Os administradores podem ver o caminho em [Diagnóstico](./diagnostics) e em [Base de dados](./database).

## Onde se encontra {#where-it-is}

O ContextIndex utiliza a primeira destas opções que estiver definida:

1. a chave de configuração `ContextIndex:DataDirectory` (variável de ambiente `ContextIndex__DataDirectory`; a CLI também aceita
   `--data <folder>`);
2. a variável de ambiente `CONTEXTINDEX_DATA`;
3. a predefinição do sistema operativo:

| Sistema | Predefinição |
|---|---|
| Windows | `%LOCALAPPDATA%\ContextIndex` (por exemplo, `C:\Users\<you>\AppData\Local\ContextIndex`) |
| macOS | `~/Library/Application Support/ContextIndex` |
| Linux | `$XDG_DATA_HOME/contextindex`, ou `~/.local/share/contextindex` quando `XDG_DATA_HOME` não está definida |
| Imagem Docker | `/data` (`ContextIndex__DataDirectory=/data`, um volume) |

As variáveis de ambiente num caminho configurado são expandidas (`%ProgramData%\ContextIndex`). A pasta é criada se não existir.

:::warning[Um serviço tem o seu próprio diretório de dados]

A predefinição é uma pasta da **conta** que executa o processo. Um serviço Windows (*LocalService*) ou um serviço systemd (o utilizador
`contextindex`) é executado com uma conta diferente da tua, pelo que, sem configuração, iniciaria uma instalação nova e vazia na
pasta dessa conta. Por isso, `contextindex service install` e os exemplos definem explicitamente o diretório de dados:
`%ProgramData%\ContextIndex` no Windows, `/var/lib/contextindex` no Linux. Um serviço sem um diretório de dados configurado regista um aviso
em cada arranque. Para executar como serviço a instalação que criaste interativamente, consulta
[Executar como serviço](./running-as-a-service.md#data-directory-of-a-service).

:::

:::warning[Um único diretório de dados para o servidor web, a CLI e o servidor MCP]

A ferramenta de linha de comandos e um servidor MCP iniciado por um cliente de IA (`contextindex mcp`) leem apenas variáveis de ambiente, não
`appsettings.json`. Quando moveres o diretório de dados, define `ContextIndex__DataDirectory` ou `CONTEXTINDEX_DATA` como variável de ambiente
do utilizador ou da conta de serviço, para que todos utilizem os mesmos dados. Uma CLI com outro diretório de dados veria uma
instalação vazia.

:::

## O que contém {#what-is-in-it}

| Ficheiro ou pasta | Conteúdo |
|---|---|
| `contextindex.db` (com `-wal` e `-shm`) | A base de dados de gestão SQLite: utilizadores, projetos, definições, execuções de indexação, registo de auditoria, dados de monitorização, conversas. Não é utilizada quando a base de dados de gestão é PostgreSQL. |
| `contextindex.db.schema.lock` | Mantido bloqueado enquanto um processo verifica ou atualiza o esquema, para que dois processos nunca o atualizem em simultâneo. |
| `database.json` | A base de dados escolhida na configuração inicial ou em [Base de dados](./database) (a ligação PostgreSQL encriptada com o conjunto de chaves). A configuração (`ContextIndex:Database:*`) sobrepõe-se a este ficheiro. |
| `setup-connector.json` | Apenas entre a configuração inicial e o reinício: a ligação PostgreSQL para as bases de dados dos projetos, encriptada, à espera de ser guardada. |
| `projects/` | Uma base de dados SQLite por projeto (`ContextIndex:Storage:SqliteDirectory` altera a sua localização). Os projetos em PostgreSQL têm a sua base de dados no servidor. |
| `models/` | Os modelos de embedding, uma pasta por modelo (`model.onnx`, `tokenizer.json`, …). |
| `chat-models/` | Os modelos de chat locais (ficheiros GGUF), os resultados do autoteste da GPU (`.gpu-selftest.json`) e os kernels CUDA compilados uma única vez com o pacote de aceleração NVIDIA (`.cuda-cache/`); `ContextIndex:Chat:ModelsDirectory` altera a sua localização. |
| `chat-attachments/` | Imagens e ficheiros anexados a perguntas do chat, uma pasta por conversa, eliminada com a conversa; `ContextIndex:Chat:AttachmentsDirectory` altera a sua localização. |
| `keys/` | O conjunto de chaves do Data Protection e as chaves de assinatura e encriptação OAuth geradas. **Secreto.** |
| `certificates/` | Certificados de raiz que as ligações de base de dados podem referenciar pelo nome do ficheiro ([Ligações de base de dados](./database-connections), TLS). |
| `plugins/` | Plugins instalados (`ContextIndex:Plugins:Directory` altera a sua localização); `plugin-native/` contém as suas bibliotecas nativas. |
| `plugin-data/` | Valores protegidos de plugins (por exemplo, o relógio de licenças), uma pasta por plugin. |
| `git-mirrors/` | Clones de repositórios Git remotos que os projetos leem. |
| `locks/` | Um ficheiro de bloqueio por projeto enquanto está a ser indexado, para que dois processos nunca indexem o mesmo projeto em simultâneo. O sistema operativo liberta o bloqueio quando um processo termina. |
| `backups/` | Cópias de segurança verificadas (`contextindex backup` e antes de cada atualização do esquema SQLite). **Contêm o conjunto de chaves.** `ContextIndex:Database:Migrations:BackupDirectory` altera a sua localização. |
| `updates/` | Transferências verificadas da verificação de atualizações (`ContextIndex:Updates:DownloadDirectory`). |
| `logs/` | O [armazenamento de registos](./logs#the-log-store-on-disk): o registo da aplicação em `contextindex-yyyyMMdd-NNN.jsonl` (ficheiros mais antigos comprimidos para `.jsonl.gz`) e o registo de segurança em `logs/security/`. Conservados indefinidamente, salvo se forem definidos limites; podes escolher outra pasta ou uma partilha em [Observabilidade](./observability#local-log-store). |
| `setup-token.json` | Apenas até existir o primeiro administrador: o hash e a validade do token de configuração de utilização única da [configuração inicial](../getting-started/first-run-setup) (nunca o próprio token; apenas o proprietário o pode ler). Eliminado quando a configuração estiver concluída. |
| `contextindex.running` | Existe enquanto o servidor web está em execução. Se ainda estiver presente no arranque seguinte, significa que a execução anterior não terminou corretamente (falha, corte de energia, processo terminado à força), e os administradores são notificados. |

## O conjunto de chaves {#the-key-ring}

Os segredos armazenados (as palavras-passe PostgreSQL de `database.json` e de Ligações de base de dados, os segredos dos canais de notificação, os segredos dos
plugins, as chaves OAuth) são encriptados com ASP.NET Core Data Protection. As respetivas chaves encontram-se em `keys/`:

- **Windows**: as próprias chaves são encriptadas com DPAPI para a conta que executa o ContextIndex. Apenas essa conta Windows as pode
  ler, pelo que deves executar a CLI (`contextindex backup`, `migrate`, `index`) com a mesma conta que o serviço.
- **Linux e macOS**: sem um certificado, as chaves são armazenadas sem encriptação, protegidas pelas permissões da pasta. Configura um certificado PFX
  com `ContextIndex:DataProtection:CertificatePath` e `…:CertificatePassword` para as encriptar.
- **Com um certificado** (qualquer sistema): as chaves são encriptadas com esse certificado; guarde o certificado e a respetiva palavra-passe fora do diretório
  de dados.

Sem o conjunto de chaves, os segredos encriptados não podem ser lidos: numa base de dados restaurada, seria necessário voltar a introduzir todas as palavras-passe PostgreSQL e todos os
segredos dos canais. Faz uma cópia de segurança de `keys/` juntamente com as bases de dados e nunca o copies para um local que outras pessoas possam ler.

## Permissões {#permissions}

Nos sistemas que não sejam Windows, o ContextIndex torna o diretório de dados e `keys/` acessíveis apenas ao respetivo proprietário (modo `0700`) quando os cria ou
abre; uma pasta que não pertence à conta do processo (um volume montado) mantém as permissões que o operador lhe atribuiu. No Windows, a pasta
predefinida herda as permissões de `%LOCALAPPDATA%` (apenas o utilizador); uma conta de serviço precisa de um diretório de dados com controlo total para
essa conta. `contextindex service install` cria `%ProgramData%\ContextIndex` com acesso apenas para SYSTEM, Administradores e a
conta de serviço.

As pastas de origem dos projetos nunca podem estar dentro do diretório de dados: uma pasta nessas condições é recusada.

## Mover o diretório de dados {#moving-the-data-directory}

1. Para o ContextIndex (o servidor web e qualquer servidor MCP iniciado por um cliente de IA).
2. Faz uma cópia de segurança: `contextindex backup` (ou copia a pasta enquanto tudo estiver parado).
3. Move a pasta inteira, incluindo `keys/`, para o novo local.
4. Define `ContextIndex__DataDirectory` (ou `CONTEXTINDEX_DATA`) com o novo caminho para a conta que executa o ContextIndex e para os utilizadores
   que executam a CLI.
5. Inicia o ContextIndex e verifica o caminho em [Diagnóstico](./diagnostics).

No Windows, o conjunto de chaves protegido por DPAPI só pode ser lido pela mesma conta Windows: move-o mantendo essa conta ou configura primeiro um
certificado.

## Cópias de segurança {#backups}

`contextindex backup` grava uma cópia consistente e verificada da base de dados de gestão SQLite, opcionalmente das bases de dados SQLite dos projetos
(sem `--management-only`), do conjunto de chaves e de `database.json` em `backups/` (ou `--output <dir>`); `contextindex backup verify
<dir>` volta a verificar uma cópia. Uma cópia de segurança é gravada como `<name>.partial` e só muda de nome após a verificação, para que uma cópia interrompida nunca seja
confundida com uma cópia completa. As bases de dados PostgreSQL nunca são copiadas pelo ContextIndex (o ficheiro `manifest.json` da cópia de segurança indica-o): faz cópias de segurança
com `pg_dump` ou com as cópias de segurança do teu serviço de base de dados. Os modelos e os espelhos Git não precisam de cópia de segurança: são novamente transferidos e clonados.
Os ficheiros de registo (`logs/`, ou a pasta definida em [Observabilidade](./observability#local-log-store)) não fazem parte de `contextindex backup`:
inclui essa pasta nas tuas cópias de segurança de ficheiros quando for necessário conservar os registos, por exemplo, o registo de segurança.
Consulta [Cópia de segurança e restauro](../installation/backup-and-restore).

## Espaço em disco {#disk-space}

Os elementos que ocupam mais espaço são as bases de dados dos projetos (o índice e os vetores crescem com as origens indexadas), `chat-models/` (de 0,5 GB a dezenas de GB por
modelo) e `models/` (cerca de 0,1 a 2,3 GB por modelo de embedding). `logs/` cresce com o volume de registos e nunca é reduzido por predefinição:
acompanha-o em [Observabilidade](./observability#the-status-cards), que também avisa quando o volume onde se encontra tem pouco espaço disponível. [Definições de monitorização](./monitoring) estima o crescimento dos
dados de monitorização e auditoria, e um alerta avisa quando o volume do diretório de dados fica sem espaço livre.

## Páginas relacionadas {#related-pages}

- [Referência de configuração](./configuration-reference): todas as chaves que alteram a localização de uma parte do diretório de dados.
- [Executar como serviço](./running-as-a-service.md): o diretório de dados de um serviço Windows ou systemd.
- [Reforço da segurança](./security-hardening).
- [Cópia de segurança e restauro](../installation/backup-and-restore).

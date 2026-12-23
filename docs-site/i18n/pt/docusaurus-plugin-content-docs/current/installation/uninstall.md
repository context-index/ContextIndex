---
title: "Desinstalar"
description: "Remover o ContextIndex: pará-lo, remover o programa e decidir o que acontece ao diretório de dados, aos modelos, às cópias de segurança, às bases de dados PostgreSQL e aos volumes Docker."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

A desinstalação do ContextIndex tem duas partes independentes: remover o **programa** (uma pasta ou um contentor) e, se pretenderes, remover os
**dados** (o diretório de dados, as bases de dados PostgreSQL, os volumes Docker). O programa pode ser removido a qualquer momento sem perder dados: uma
instalação posterior com o mesmo diretório de dados retoma o funcionamento a partir do ponto em que parou. **As tuas pastas de origem nunca são alteradas**: o ContextIndex
apenas as leu.

:::tip[Faz primeiro uma cópia de segurança se ponderares voltar a utilizar o ContextIndex]

`contextindex backup` guarda os utilizadores, as definições, os projetos e o conjunto de chaves. Consulta [Cópia de segurança e restauro](./backup-and-restore).

:::

## 1. Parar o ContextIndex {#1-stop-contextindex}

| Instalação | Parar e remover o arranque automático |
|---|---|
| Iniciado manualmente | Fecha a janela da consola ou prime <kbd>Ctrl</kbd>+<kbd>C</kbd>. |
| Tarefa agendada do Windows | `Stop-ScheduledTask ContextIndex; Unregister-ScheduledTask ContextIndex -Confirm:$false` (e `'ContextIndex backup'` se a tiveres criado) |
| Serviço do Windows | `contextindex service uninstall` num terminal com privilégios de administrador (para e remove o serviço; o diretório de dados `C:\ProgramData\ContextIndex` é mantido). Um serviço configurado com um wrapper: remove-o com as ferramentas do wrapper. |
| Serviço de utilizador do Linux | `systemctl --user disable --now contextindex; rm ~/.config/systemd/user/contextindex.service` |
| Serviço de sistema do Linux | `sudo contextindex service uninstall`, ou manualmente `sudo systemctl disable --now contextindex; sudo rm /etc/systemd/system/contextindex.service; sudo systemctl daemon-reload`. O utilizador do serviço `contextindex` e `/var/lib/contextindex` permanecem: `sudo userdel contextindex`, e elimina o diretório de dados conforme indicado abaixo. |
| Agente de lançamento do macOS | `launchctl bootout gui/$(id -u)/org.contextindex.web; rm ~/Library/LaunchAgents/org.contextindex.web.plist` |
| Daemon launchd do macOS | `sudo contextindex service uninstall`, ou manualmente `sudo launchctl bootout system/local.contextindex; sudo rm /Library/LaunchDaemons/local.contextindex.plist`. O utilizador do serviço `_contextindex`, `/Library/Application Support/ContextIndex` e `/Library/Logs/ContextIndex` permanecem: `sudo dscl . -delete /Users/_contextindex; sudo dscl . -delete /Groups/_contextindex`, e elimina o diretório de dados conforme indicado abaixo. |
| Docker | `docker compose -f compose.release.yaml down` (adiciona a sobreposição PostgreSQL se a utilizares) |

Remove também o ContextIndex da configuração MCP dos teus agentes de programação (para o Claude Code: `claude mcp remove contextindex`), caso contrário
tentarão iniciar `contextindex mcp`.

## 2. Remover o programa {#2-remove-the-program}

Elimina a pasta para a qual extraíste o arquivo (todas as versões):

| Plataforma | Pasta habitual |
|---|---|
| Windows | `%LOCALAPPDATA%\Programs\ContextIndex\` |
| Linux | `~/.local/opt/contextindex-<version>-<platform>/`, ou `/opt/contextindex/` num servidor |
| macOS | `~/Applications/ContextIndex/` |

Em seguida, remove o que adicionaste para o programa: a entrada no `PATH` da pasta `cli` (Windows: *Editar as variáveis de ambiente da sua conta*), a
ligação simbólica `~/.local/bin/contextindex`, as variáveis de ambiente `ContextIndex__*`, `/etc/contextindex/` e o utilizador do serviço
(`sudo userdel contextindex`) num servidor.

O ContextIndex não escreve entradas no registo, não instala controladores nem adiciona serviços de sistema por si só. Docker: remove a imagem com
`docker image rm ghcr.io/context-index/contextindex:<version>`.

## 3. Remover os dados (opcional) {#3-remove-the-data-optional}

:::danger[Esta ação não pode ser anulada]

A remoção do diretório de dados elimina todos os utilizadores, chaves de API, definições, projetos, índices, modelos transferidos e as **cópias de segurança** aí
armazenadas, bem como o conjunto de chaves que as desencripta. As cópias de segurança armazenadas noutro local não podem ser desencriptadas sem uma cópia desse conjunto de chaves.

:::

### O diretório de dados {#the-data-directory}

| Plataforma | Diretório de dados predefinido |
|---|---|
| Windows | `%LOCALAPPDATA%\ContextIndex` |
| macOS | `~/Library/Application Support/ContextIndex` |
| Linux | `$XDG_DATA_HOME/contextindex` ou `~/.local/share/contextindex` (`/var/lib/contextindex` na estrutura de diretórios do servidor) |
| Noutro local | O local para o qual `ContextIndex__DataDirectory` ou `CONTEXTINDEX_DATA` apontava |

`contextindex info` apresenta o diretório de dados antes de remover o programa. O que contém:

| Pasta ou ficheiro | Conteúdo | Tamanho |
|---|---|---|
| `contextindex.db` (+ `-wal`, `-shm`) | Base de dados de gestão (SQLite) | pequeno a médio |
| `projects/` | Bases de dados SQLite dos projetos e respetivas cópias anteriores à atualização | a maior parte: até vários GB por projeto de grande dimensão |
| `models/`, `chat-models/` | Modelos de embedding (135 MB a 2,4 GB cada) e modelos de chat (0,5 a 4,7 GB cada) | grande |
| `backups/` | Cópias de segurança de `contextindex backup` e anteriores às atualizações | cada uma é uma cópia das bases de dados |
| `keys/`, `database.json` | Conjunto de chaves e seleção da base de dados | muito pequeno |
| `logs/` | O [arquivo de registos](../administration/observability#local-log-store): registo da aplicação e de segurança | cresce se não forem definidos limites |
| `git-mirrors/`, `plugins/`, `plugin-data/`, `plugin-native/`, `reports/`, `updates/`, `certificates/`, `locks/` | Espelhos de repositórios remotos, plugins, relatórios, arquivos de atualizações transferidos, certificados, ficheiros de bloqueio | variável |

Algumas localizações podem ser configuradas fora do diretório de dados; verifica na tua configuração os valores de `ContextIndex:Chat:ModelsDirectory`,
`ContextIndex:Storage:SqliteDirectory`, `ContextIndex:Database:Migrations:BackupDirectory`, `ContextIndex:Updates:DownloadDirectory` e
`ContextIndex:Plugins:Directory`.

```powershell
# Windows
Remove-Item -Recurse -Force "$env:LOCALAPPDATA\ContextIndex"
```

```bash
# Linux (personal installation) / macOS
rm -rf ~/.local/share/contextindex
rm -rf ~/Library/Application\ Support/ContextIndex
```

**Apenas os modelos:** para libertar espaço e manter tudo o resto, elimina os modelos em IA → Modelos e embeddings e IA → Modelos de IA locais
(ou `contextindex models delete <model>`); podem ser transferidos novamente.

### Bases de dados PostgreSQL {#postgresql-databases}

Com PostgreSQL, os dados encontram-se no servidor, não no diretório de dados. Lista as bases de dados desta instalação:

```sql
SELECT datname FROM pg_database WHERE datname = 'contextindex' OR datname LIKE 'ci\_%';
```

`contextindex` é o nome predefinido da base de dados de gestão (o teu pode ser diferente); `ci_<project>_<hash>` são as bases de dados dos projetos,
incluindo as bases de dados de projetos eliminados, que o ContextIndex mantém até que um administrador as remova. Elimina-as como superutilizador ou
como proprietário das mesmas, e elimina as funções se mais ninguém as utilizar:

```sql
DROP DATABASE "ci_orders_3f2a9c1b07";     -- once per project database
DROP DATABASE contextindex;
DROP ROLE contextindex_runtime;           -- if you created a runtime role
DROP ROLE contextindex;
```

Verifica primeiro se as bases de dados `ci_` pertencem a esta instalação: várias instalações podem partilhar um servidor.

### Volumes Docker {#docker-volumes}

```bash
docker compose -f compose.release.yaml down --volumes                                         # SQLite: data and models
docker compose -f compose.release.yaml -f compose.release.postgres.yaml down --volumes        # also the PostgreSQL volume
```

`--volumes` remove os volumes com nome do projeto Compose (`contextindex-data`, `contextindex-models`, `contextindex-postgres`).
Sem esta opção, `down` mantém-nos e um `up` posterior continua com os mesmos dados.

## Outros vestígios {#other-traces}

| O quê | Onde | Remover |
|---|---|---|
| Os cookies e as definições guardadas no navegador para `127.0.0.1:5184` | O teu navegador | Elimina os dados do site no navegador, se pretenderes. |
| Configuração do cliente MCP | `.mcp.json`, `.vscode/mcp.json`, `.cursor/mcp.json`, `claude_desktop_config.json`, definições do Claude Code | Remove a entrada `contextindex`. |
| Chaves de API e tokens OAuth fornecidos a agentes noutras máquinas | A configuração desses agentes | Remove-os; com o servidor removido, deixam de funcionar de qualquer forma. |
| Registos | `<data>/logs/` (removido com o diretório de dados, a menos que se tenha escolhido outra pasta), a consola, o journal do systemd, `~/Library/Logs/ContextIndex.log` (se o tiveres configurado), o registo do Docker | Elimina o ficheiro de registo se tiveres criado um. |

## Páginas relacionadas {#related-pages}

- [Cópia de segurança e restauro](./backup-and-restore)
- [O diretório de dados](../administration/data-directory)

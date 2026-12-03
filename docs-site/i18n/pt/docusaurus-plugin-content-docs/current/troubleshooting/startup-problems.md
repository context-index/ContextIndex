---
title: "O ContextIndex não inicia"
description: "O anfitrião web termina ao iniciar ou não é possível aceder à página: portas, nomes de anfitrião, atualizações da base de dados, erros de configuração, o diretório de dados e bibliotecas de sistema em falta."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Quando o ContextIndex não inicia, o motivo encontra-se no **registo** do anfitrião web: a janela da consola (inicie-o a partir de um terminal para que esta
não feche), o journal do systemd (`journalctl -u contextindex`), o ficheiro de registo do agente de lançamento ou `docker compose logs contextindex`.
Um ContextIndex em execução guarda também o seu registo em `<data>/logs` ([arquivo local de registos](../administration/observability#local-log-store)), mas um arranque que falha
cedo pode não deixar aí nada, por isso veja primeiro as saídas indicadas acima.

## As primeiras linhas de um arranque normal {#the-first-lines-of-a-healthy-start}

```text
info: ContextIndex.Startup[0]
      ContextIndex data directory: <folder>; database: Sqlite (default); deployment mode: Local
info: Microsoft.Hosting.Lifetime[14]
      Now listening on: http://127.0.0.1:5184
info: Microsoft.Hosting.Lifetime[0]
      Application started. Press Ctrl+C to shut down.
```

Verifique o diretório de dados e a base de dados na primeira linha: muitos relatos de «dados perdidos» devem-se a um processo que é executado com outra conta ou
outro `ContextIndex__DataDirectory` e que, por isso, vê outra instalação (vazia). `database:` indica o fornecedor e de onde provém a
escolha: `default`, `database.json` (escolhido na configuração inicial) ou `configuration`.

## Mensagens ao iniciar {#messages-at-start}

| Mensagem no registo | Causa | Solução |
|---|---|---|
| *Failed to bind to address http://127.0.0.1:5184: address already in use.* | Outro programa ou uma segunda instância do ContextIndex utiliza a porta. | Pare-o ou inicie com `--urls http://127.0.0.1:<port>` (ou `ASPNETCORE_URLS`). |
| `The PostgreSQL management database needs an upgrade to this ContextIndex version (…)` | Uma nova versão numa base de dados PostgreSQL: o anfitrião web não atualiza o PostgreSQL sem uma cópia de segurança. | [Crie uma cópia de segurança e efetue a migração](../installation/upgrading#postgresql-direct-installation-or-server). |
| `The management database was upgraded by a newer ContextIndex version: …` | Foi iniciada uma versão mais antiga numa base de dados mais recente. | Inicie a versão mais recente ou [reverta para a versão anterior](../installation/upgrading#rollback). |
| `The database schema needs an upgrade (…), and automatic migrations are disabled (ContextIndex:Database:Migrations:AutomaticUpgrade=Never). Run 'contextindex migrate' first.` | `AutomaticUpgrade=Never`. | `contextindex migrate`. |
| `The configured database contains tables but no ContextIndex migration history. …` | A cadeia de ligação aponta para a base de dados de outra aplicação. | Utilize uma base de dados vazia. |
| Um erro de atualização que indica o espaço em falta | Uma atualização do SQLite requer uma cópia de segurança verificada e o disco não tem espaço suficiente. | Liberte espaço na unidade do diretório de dados (ou da pasta de cópias de segurança) e volte a iniciar. |
| `ContextIndex:Oidc requires Authority and ClientId when enabled.` | O início de sessão único está ativado, mas a configuração está incompleta. | Complete `ContextIndex:Oidc` ou desative-o. |
| `ContextIndex:TrustedProxies: '…' is not an IP address.` / `ContextIndex:TrustedNetworks: '…' is not a CIDR network (e.g. 10.0.0.0/8).` | Uma entrada de proxy inválida. | Corrija-a. |
| `Couldn't find a valid ICU package installed on the system.` | Linux sem ICU. | Instale o pacote ICU da distribuição. |
| *Central mode is serving plain HTTP on a non-loopback address. Use HTTPS or a TLS-terminating reverse proxy (and set ContextIndex:AllowInsecureHttp=true only behind such a proxy).* (crítico, o arranque continua) | O modo Central está à escuta num endereço de rede através de HTTP. | Coloque um proxy inverso TLS à frente; o início de sessão não funciona através de HTTP simples no modo Central. |
| Um aviso de que o emissor OAuth seria obtido a partir do cabeçalho de anfitrião do pedido (modo Central) | Não está definido `PublicBaseUrl` nem um valor explícito de `AllowedHosts`. O início de sessão remoto no MCP (OAuth) responde então com *503*. | Defina `ContextIndex:PublicBaseUrl` (ou `AllowedHosts`) e reinicie. |

Os erros de permissões no diretório de dados (*Access to the path … is denied*) significam que a conta que executa o ContextIndex não consegue escrever
no respetivo diretório de dados: corrija o proprietário e as permissões ou aponte `ContextIndex__DataDirectory` para uma pasta que pertença à conta.

## Está em execução, mas a página não abre {#it-runs-but-the-page-does-not-open}

| Sintoma | Causa | Solução |
|---|---|---|
| *This site can't be reached* a partir de outro computador | O modo Local está à escuta apenas em `127.0.0.1`. | Utilize a própria máquina, um túnel SSH (`ssh -L 5184:127.0.0.1:5184 server`) ou configure um servidor ([Modos de implementação](../administration/deployment-modes)). |
| *400 Bad Request* | O modo Local aceita apenas `localhost`, `127.0.0.1` e `[::1]` como nomes de anfitrião. | Utilize `http://127.0.0.1:5184` ou defina `AllowedHosts`. |
| Docker: não é possível aceder à página | A porta é publicada em `127.0.0.1` do **anfitrião**; por conceção, não é acessível a partir de outro computador. Ou o contentor ainda não está em bom estado. | `docker compose ps` (estado de funcionamento), `docker compose logs contextindex`. |
| A página carrega, mas não responde às interações quando está atrás de um proxy | O proxy não encaminha ligações WebSocket. | Configure as atualizações de ligação para WebSocket (cabeçalhos `Upgrade` e `Connection`). Consulte [Linux](../installation/linux#a-team-server-central-mode-behind-a-reverse-proxy). |
| Todas as páginas apresentam a configuração inicial | Não existe nenhum utilizador **neste** diretório de dados e na base de dados correspondente. | Verifique a primeira linha do registo; consulte [Problemas de início de sessão → A configuração inicial](./sign-in-problems#the-first-run-setup). |

`/health` responde sem início de sessão e é o endereço adequado para a monitorização e as verificações do estado dos contentores.

## Páginas relacionadas {#related-pages}

- [Atualização](../installation/upgrading)
- [Instalar no Windows](../installation/windows), [Linux](../installation/linux), [macOS](../installation/macos), [Docker](../installation/docker)
- [O diretório de dados](../administration/data-directory)

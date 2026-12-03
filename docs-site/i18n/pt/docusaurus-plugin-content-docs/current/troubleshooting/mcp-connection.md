---
title: "O agente de programação não consegue utilizar o ContextIndex"
description: "O servidor MCP não inicia, o agente não vê ferramentas nem projetos, vê dados antigos ou o MCP remoto é recusado: causas e soluções para stdio e HTTP."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Os agentes de programação acedem ao ContextIndex de duas formas: iniciam eles próprios o **servidor MCP local** (`contextindex mcp`, stdio) ou
ligam-se ao **endpoint MCP remoto** de um anfitrião web em execução (`http(s)://<host>/mcp`). Consulte [Ligar um cliente](../mcp/connect-a-client)
para efetuar a configuração.

## Local (stdio) {#local-stdio}

| Sintoma ou mensagem | Causa | Solução |
|---|---|---|
| O agente indica que o servidor não conseguiu iniciar, *command not found* ou *ENOENT* | O comando não está no `PATH` do processo do agente. Os arquivos das versões incluem a CLI em `cli/`, junto de `web/`; nesse caso, os excertos de **Integrações e MCP** mostram apenas `contextindex`. | Utilize o **caminho absoluto** de `cli/contextindex` (`cli\contextindex.exe` no Windows) na configuração. |
| Codex CLI: o servidor não inicia a tempo (um tempo limite de arranque no registo do Codex ou na lista `/mcp`), embora o comando funcione quando executado manualmente | O Codex espera 10 segundos pelo arranque de um servidor stdio. O primeiro arranque da CLI numa máquina lenta, com um disco ainda sem dados em cache ou através de `dotnet run` a partir de um checkout do código-fonte pode demorar mais. | Adicione `startup_timeout_sec = 30` à tabela `[mcp_servers.contextindex]` em `~/.codex/config.toml`; para um checkout do código-fonte, compile ou publique a CLI uma vez antes de a utilizar. |
| `contextindex` é a ferramenta .NET e recusa a base de dados (esquema mais antigo ou mais recente) | A ferramenta foi atualizada ou instalada numa versão diferente da do anfitrião web. | `dotnet tool update -g ContextIndex.Cli --version <web host version> --source <folder>` ([Ferramenta .NET](../cli/index.md#net-tool)). |
| macOS: o servidor é terminado no arranque | Atributo de quarentena dos ficheiros transferidos. | `xattr -dr com.apple.quarantine <folder>` ([macOS](../installation/macos#gatekeeper-and-quarantine)). |
| <span class="ci-msg">ContextIndex is not initialized in this data directory/database. Start the web host once or run 'contextindex migrate'; the stdio MCP server never creates or changes a database.</span> | O servidor MCP consulta um diretório de dados onde o ContextIndex nunca foi executado, normalmente porque o anfitrião web utiliza outro (outra conta, um serviço, `ContextIndex__DataDirectory`). | Indique o diretório de dados do anfitrião web: `--env ContextIndex__DataDirectory=<folder>` (Claude Code) ou `"env": { "ContextIndex__DataDirectory": "<folder>" }`. |
| <span class="ci-msg">The database schema is older than this ContextIndex version (…). The stdio MCP server never upgrades databases: start the web host or run 'contextindex migrate'.</span> | O agente inicia uma CLI mais recente do que o anfitrião web que foi executado pela última vez. | Inicie o novo anfitrião web uma vez (este atualiza o esquema) ou configure o agente para utilizar a CLI da mesma versão. |
| <span class="ci-msg">The management database was upgraded by a newer ContextIndex version: …</span> | O agente inicia uma CLI mais antiga. | Configure-o para utilizar a pasta `cli` da nova versão. |
| As ferramentas funcionam, mas não são apresentados projetos | Outro diretório de dados (ver acima) ou a base de dados está definida apenas na configuração do anfitrião web (`appsettings.json`), que a CLI não lê. | Defina também a base de dados através de variáveis de ambiente (`ContextIndex__Database__Provider`, `ContextIndex__Database__ConnectionString`) na configuração MCP. |
| Os resultados estão desatualizados | O servidor MCP apenas lê; não efetua indexação. | Mantenha o anfitrião web em execução (efetua a indexação de acordo com o respetivo agendamento) ou execute `contextindex index`. |
| A pesquisa semântica não devolve resultados, mas a pesquisa por palavras-chave funciona | Não está instalado nenhum modelo de embedding ou os embeddings do projeto estão pendentes. | Transfira o modelo (IA → Modelos e embeddings) e deixe o projeto ser indexado. |

Teste o comando manualmente, no mesmo ambiente do agente:

```bash
/path/to/cli/contextindex info          # shows the data directory, the database and the projects
```

## Remoto (HTTP) {#remote-http}

| Resposta | Causa | Solução |
|---|---|---|
| `401` com `WWW-Authenticate: Bearer resource_metadata="…"` | Sem credenciais. Os clientes com suporte para OAuth iniciam aqui o início de sessão. | Envie uma chave de API (`Authorization: Bearer cix_…`) ou deixe o cliente iniciar sessão através de OAuth. |
| `401` *Authentication is required: …* | A chave de API está incorreta, expirou, foi revogada ou o respetivo proprietário está desativado. | Crie uma nova chave em **Programadores → Acesso à API**. |
| `invalid_token`: *The access token is invalid, expired or revoked.* | O token OAuth expirou ou foi revogado (a palavra-passe, a função ou a conta foi alterada). | Inicie sessão novamente no cliente. |
| `400` *HTTPS is required.* | OAuth através de HTTP simples a partir de outro computador. | Utilize HTTPS. |
| `503` *The OAuth authorization server is unavailable: in central mode its issuer and resource must not be taken from the request's Host header. …* | Modo Central sem `PublicBaseUrl` ou `AllowedHosts` explícitos. | Defina `ContextIndex:PublicBaseUrl`. |
| `/mcp` não responde como um endpoint MCP (devolve uma página ou *not found*) | O MCP remoto está desativado (`ContextIndex:RemoteMcp:Enabled=false`). | Ative-o ou utilize o servidor local. |
| <span class="ci-msg">The tool '…' changes data: the API key or token needs the scope 'mcp:write'.</span> | Uma ferramenta MCP de um plugin que altera dados foi chamada sem esse âmbito; os âmbitos `write` e `admin` não contam em `/mcp`. | Crie uma chave de API com <span class="ci-ui" data-key="ApiKeyMcpWrite">As ferramentas MCP dos plugins podem alterar dados (mcp:write)</span>, ou inicie novamente sessão através de OAuth e dê o consentimento. |
| `429` *Too many requests. Wait before retrying.* | O limite por chave (240 pedidos por minuto por predefinição). | Reduza a frequência dos pedidos ou aumente `ContextIndex:RateLimiting:ApiRequestsPerMinute`. |
| A ligação falha antes de receber qualquer resposta | O endereço está incorreto, o servidor está no modo Local noutra máquina ou um proxy bloqueia a ligação. | Verifique o URL num navegador: `https://<host>/health`. |

Mais informações sobre chaves, tokens e início de sessão: [Problemas de início de sessão](./sign-in-problems#api-keys-and-mcp-clients-are-refused).

## Páginas relacionadas {#related-pages}

- [Ligar um cliente](../mcp/connect-a-client), [MCP remoto](../mcp/remote-mcp)
- [Início rápido → Ligar o seu agente de programação](../getting-started/quick-start#7-connect-your-coding-agent-mcp)

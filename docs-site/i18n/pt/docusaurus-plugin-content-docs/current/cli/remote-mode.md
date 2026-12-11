---
title: "Modo remoto e chaves de API"
description: "Executar o contextindex sobre a HTTP API de um servidor em execução com uma chave de API: --server, CONTEXTINDEX_API_KEY, âmbitos das chaves, emissão de chaves no servidor e que comandos precisam de um servidor em execução."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

No **modo remoto**, um comando chama a HTTP API de um servidor ContextIndex em execução em vez de trabalhar diretamente sobre o diretório de dados. Use-o
a partir de outra máquina, em pipelines de CI e scripts, e para tudo o que um servidor em execução mantém em memória: os dispositivos dos modelos
carregados, o runtime do chat, as execuções de indexação, o armazenamento de registos, a política de início de sessão, os canais de notificação e a monitorização.

```bash
export CONTEXTINDEX_SERVER=https://contextindex.example.org
export CONTEXTINDEX_API_KEY=cix_...            # or: --api-key-file ~/.config/contextindex/key
contextindex projects list
contextindex embedding hardware pin multilingual-e5-small gpu:nvidia-0
contextindex runs show 3f2c... --watch
```

## Escolher o modo {#choosing-the-mode}

| O que indica | Modo |
|---|---|
| Nada | **Local**: o diretório de dados (`--data`, `ContextIndex__DataDirectory` ou a predefinição) e a respetiva base de dados. |
| `--server <url>` ou `CONTEXTINDEX_SERVER` | **Remoto** para todos os comandos que têm um modo remoto. Os comandos apenas locais (`migrate`, `backup`, `setup-admin`, `setup-token`, `service`, `mcp`, `info`, `version`, `support`) ignoram `CONTEXTINDEX_SERVER` e recusam `--server`. |

`--server` e `--data` excluem-se mutuamente. Um comando apenas remoto sem servidor para com
<span class="ci-msg">error: '&lt;command&gt;' changes or reads the live state of a running server: pass --server &lt;url&gt; (or set
CONTEXTINDEX_SERVER) and an API key (CONTEXTINDEX_API_KEY or --api-key-file &lt;file&gt;).</span> A referência mostra o modo de cada
comando: [referência de comandos](./reference.mdx).

## A chave de API {#the-api-key}

A chave vem de **`CONTEXTINDEX_API_KEY`** ou de um ficheiro indicado com **`--api-key-file <file>`** (o ficheiro contém apenas a chave). Não existe,
deliberadamente, nenhuma opção com a própria chave: ficaria no histórico da shell e na lista de processos. Mantenha o ficheiro legível apenas
por si (`chmod 600`). A CLI envia-a como `Authorization: Bearer cix_…`; os pedidos com uma chave não precisam do cabeçalho CSRF.

A chave decide o que os comandos remotos podem fazer, nunca mais do que o seu proprietário pode fazer na interface web:

| Âmbito | Comandos remotos |
|---|---|
| `read` (todas as chaves) | `search`, `documents …`, `entities …`, `tables show`, `graph …`, `projects stats`, `projects structure`, `indexing status` |
| `write` | Além disso, as ações não administrativas do proprietário: `projects show/update/enable/disable/folders/links/git`, `index`, `runs …`, `chat …`, `account …`, `alerts …`, `reports …`, `monitoring project/quality/usage` |
| `admin` | Além disso, a administração: `users …`, `permissions …`, `sign-in …`, `settings …`, `models …`, `embedding …`, `chat models …`, `monitoring …`, `logs …`, `audit …`, `notifications …`, `updates …`, `plugins …`, `projects add/remove`, `api-keys create` para outros utilizadores. Apenas chaves de administradores. |

Os âmbitos são explicados em [Autenticação](../http-api/authentication.md#key-scopes). Uma chave recusada termina o comando com o código de saída `4`:
<span class="ci-msg">error: Forbidden (403): … An API key needs the write scope for management and the admin scope for administration
(contextindex api-keys create --scope ...).</span>

## Emitir chaves {#api-keys}

| Onde | Como |
|---|---|
| Interface web | *Acesso à API* (o menu da sua conta): nome, projetos, expiração e **Acesso**: só leitura, leitura e escrita, ou administração. |
| No servidor (modo local) | `contextindex api-keys create --name ci --user alice --scope write --expires-in-days 90`. O modo local pode emitir uma chave para qualquer utilizador existente, tal como `reset-password` pode repor qualquer palavra-passe: quem pode executar a CLI sobre o diretório de dados já é de confiança para tudo. Por isso, o modo local exige as três opções: `--user`, `--scope` e `--expires-in-days` (ou `--no-expiry`). |
| Remoto | `contextindex api-keys create --name ci --scope write` cria uma chave para o próprio proprietário da chave; com o âmbito `admin`, também para outros utilizadores (`--user`), nunca com mais âmbitos do que a chave que faz a chamada. |

O segredo é apresentado **uma vez**, sozinho na saída padrão (o resto vai para a saída de erro padrão), para que possa ser capturado:

```bash
contextindex api-keys create --name ci --user alice --scope write --expires-in-days 90 > ci.key
chmod 600 ci.key
contextindex projects list --server https://contextindex.example.org --api-key-file ci.key
```

`api-keys list` mostra id, prefixo, proprietário, âmbitos, projetos, expiração e última utilização; `api-keys revoke <id or prefix>` revoga uma chave de imediato.
Todas as criações e revogações de chaves ficam no registo de auditoria (`apikey.created` com os âmbitos, o proprietário e a expiração; `apikey.revoked`).

## Quem é o ator {#actor}

| Modo | Ator da auditoria | Canal |
|---|---|---|
| Local | `cli:<operating-system user>` | `cli` |
| Remoto | O proprietário da chave de API (com o id da chave) | `api` |

Todos os comandos que alteram o estado escrevem a mesma entrada de auditoria que a mesma ação na interface web; a referência lista-as por comando.

## Erros e códigos de saída {#errors}

As respostas de problema do servidor tornam-se uma linha `error:` com a mensagem do servidor e os campos de um erro de validação, por exemplo
<span class="ci-msg">error: Validation failed. name: A name of 1-100 characters is required. (400)</span>. Códigos de saída: `2` para pedidos
recusados (`400`, `404`, `409`), `3` quando o servidor não pode ser contactado ou responde `5xx` ou `429`, `4` para `401` e `403`
([todos os códigos de saída](./index.md#exit-codes)).

## Páginas relacionadas {#related-pages}

- [Referência da CLI](./index.md) e a [referência de comandos](./reference.mdx).
- [Autenticação](../http-api/authentication.md): sessões, chaves de API, âmbitos e quem pode chamar cada endpoint.
- `docs/CLI-API-PARITY.md` no código-fonte: todas as ações da interface web com o respetivo endpoint e comando.

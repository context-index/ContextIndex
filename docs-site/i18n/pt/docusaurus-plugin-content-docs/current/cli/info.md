---
title: "contextindex info e version"
description: "O que contextindex info apresenta sobre uma instalação e as duas formas do comando version."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

## info {#info}

`contextindex info` apresenta os dados da instalação que esta chamada da CLI vê, em JSON na saída padrão. É o primeiro comando a executar
quando a CLI, o servidor MCP e a aplicação web parecem divergir: mostra o diretório de dados e a base de dados que a CLI
utiliza efetivamente.

```text
contextindex info [--json] [--data <data-directory>]
```

JSON é o único formato; pode indicar `--json` para o especificar explicitamente (os scripts que o passam continuam a funcionar). Todos os nomes de propriedades estão em
camelCase.

```json
{
  "version": "0.9.0-dev+4be403cf29bb",
  "channel": "dev",
  "commit": "4be403cf29bb1f767a1f6c7edcdb452a9f5295aa",
  "buildTime": "2026-11-22T20:41:12Z",
  "buildTimeApproximate": true,
  "runtime": ".NET 11.0.0",
  "runtimeIdentifier": "linux-x64",
  "pluginApi": 1,
  "dataDirectory": "/home/ada/.local/share/contextindex",
  "database": "Sqlite",
  "databaseSource": "default",
  "connection": "Data Source=/home/ada/.local/share/contextindex/contextindex.db;Foreign Keys=True",
  "projects": 1,
  "models": [
    { "id": "multilingual-e5-small", "displayName": "multilingual-e5-small (int8, 384 dimensions)", "installed": true },
    { "id": "multilingual-e5-small-fp16", "displayName": "multilingual-e5-small (fp16, 384 dimensions, GPU)", "installed": false }
  ]
}
```

(A lista `models` está abreviada aqui; contém uma entrada por modelo do catálogo.)

| Campo | Significado |
|---|---|
| `version` | A versão do produto, escrita tal como é (o `+` de uma versão de desenvolvimento já não é representado pela sequência de escape `\u002B`). |
| `channel` | `stable`, `prerelease` ou `dev` (uma compilação de desenvolvimento). |
| `commit` | O commit de Git a partir do qual a compilação foi criada. |
| `buildTime` | Quando a compilação foi criada (UTC, ISO 8601). |
| `buildTimeApproximate` | `true` quando a compilação não registou uma data e hora e `buildTime` corresponde à data e hora do ficheiro do assembly (compilações de desenvolvimento); nesse caso, `contextindex version` apresenta `(file time)`. |
| `runtime` | O runtime do .NET, por exemplo `.NET 11.0.0`. |
| `runtimeIdentifier` | O identificador de runtime da compilação: `win-x64`, `linux-x64`, `linux-arm64`, `osx-arm64`, … |
| `pluginApi` | A versão da API de plugins usada para verificar a compatibilidade dos plugins. |
| `dataDirectory` | O diretório de dados em utilização (consulte [o diretório de dados](./index.md#the-data-directory)). |
| `database` | `Sqlite` ou `PostgreSql`. |
| `databaseSource` | A origem da escolha: `configuration` (variáveis de ambiente), `database.json` (guardado pela configuração inicial ou por *Administração → Base de dados*) ou `default` (SQLite no diretório de dados). |
| `connection` | A cadeia de ligação à base de dados de gestão, com a palavra-passe **ocultada**. |
| `projects` | Número de projetos. |
| `models` | Todos os modelos de embedding do catálogo, com o respetivo `id`, `displayName` e a indicação de estarem ou não `installed` neste diretório de dados. |

Os campos de `buildTime` a `pluginApi` contêm os dados que `contextindex version` apresenta, pelo que basta `info` para descrever uma instalação num relatório de
erro. As versões anteriores não os incluíam, escreviam `"Id"` ao lado de `"installed"` e representavam o `+` da versão por uma sequência de escape.

`info` precisa de uma base de dados que possa abrir: se o esquema estiver desatualizado, para com a [mensagem sobre o esquema](./index.md#schema-rules); nesse caso, utilize
`contextindex migrate status`.

:::tip[Compare com a aplicação web]

Execute `info` no mesmo ambiente do processo que está a verificar, por exemplo com as variáveis da
configuração do cliente MCP, ou dentro do contentor (`docker compose exec contextindex contextindex info`). Se `dataDirectory` ou `connection`
diferirem dos valores em *Administração → Base de dados* na aplicação web, a CLI ou o servidor MCP está a trabalhar com outros dados.

:::

## version {#version}

```text
contextindex version
contextindex --version
```

`contextindex version` apresenta três linhas:

```text
ContextIndex 0.9.0-dev+4be403cf29bb (dev, commit 4be403cf29bb, built 2026-11-22T20:41:12Z (file time))
Runtime: .NET 11.0.0 (win-x64)
Plugin API: 1
```

- Linha 1: versão, canal, commit abreviado e data e hora da compilação. `(file time)` significa que a data e hora da compilação corresponde à do ficheiro do assembly,
  porque a compilação não registou uma (compilações de desenvolvimento).
- `Runtime`: o runtime do .NET e o identificador de runtime da compilação.
- `Plugin API`: a versão da API de plugins usada para verificar a compatibilidade dos plugins.

`contextindex --version` (sem comando) apresenta **apenas o número da versão**, para utilização em scripts:

```text
0.9.0-dev+4be403cf29bb
```

Nenhuma das formas precisa de um diretório de dados ou de uma base de dados; ambas terminam com o código de saída `0`. A versão é a mesma em todas as partes de uma instalação:
a aplicação web, a HTTP API, ambos os transportes MCP e a CLI comunicam o mesmo valor.

## Páginas relacionadas {#related-pages}

- [Referência da CLI](./index.md): configuração, diretório de dados e base de dados.
- [contextindex migrate](./migrate.md): o estado do esquema.
- [Atualizações](../administration/updates.mdx): novas versões.

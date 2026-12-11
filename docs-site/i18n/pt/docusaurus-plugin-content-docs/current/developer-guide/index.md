---
title: "Guia do programador"
description: "Compilar, executar, testar e expandir o ContextIndex: por onde começar como novo programador, as páginas deste guia e para onde foram as antigas notas para programadores em docs/."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

O guia do programador destina-se a quem compila, altera, testa ou publica versões do ContextIndex. Os utilizadores e
administradores encontram os seus temas no [guia do utilizador](../user-guide/index.md) e em [Administração](../administration/index.md); as secções de referência
([CLI](../cli/index.md), [MCP](../mcp/index.md), [HTTP API](../http-api/index.md)) servem ambos.

## Por onde começar {#where-to-start}

1. **[Executar a partir do Visual Studio](developer-guide/visual-studio)**: de um clone novo ao ContextIndex em execução, os projetos que podem ser iniciados, as portas, o
   diretório de dados, Debug e Release.
2. **[Arquitetura](./architecture.md)**: os projetos e as suas dependências, o encaminhamento do armazenamento, o pipeline de indexação, o ambiente de execução do chat,
   MCP, a API e o anfitrião de plugins.
3. **[Testes](./testing.md)**: os quatro conjuntos de testes, as variáveis de ativação explícita e a política para testes instáveis.
4. **[Contribuições e versões](./contributing.md)**: a licença e o acordo de contribuição, o fluxo de trabalho, o versionamento e o pipeline de
   Release.

## As páginas deste guia {#pages}

| Página | Leia-a quando … |
|---|---|
| [Executar a partir do Visual Studio](developer-guide/visual-studio) | configurar a solução, iniciar a aplicação web, o Aspire AppHost, a CLI ou o fornecedor de identidade de teste. |
| [Arquitetura](./architecture.md) | precisar do mapa do código: módulos, anfitriões, serviços em segundo plano, armazenamento, pipeline, pesquisa e grafo, chat, MCP, plugins, notificações. |
| [Analisadores e linguagens](./analyzers.md) | trabalhar num analisador ou precisar de saber o que o ContextIndex extrai de uma linguagem. |
| [Testes](./testing.md) | executar, escrever ou depurar testes, ou configurar PostgreSQL, modelos ou a GPU para os conjuntos de testes opcionais. |
| [Migrações da base de dados](./database-migrations.md) | alterar o esquema de gestão (EF Core, ambos os fornecedores) ou o esquema de conhecimento. |
| [Protocolo de sincronização do agente cliente](./client-agent-protocol.md) | trabalhar no agente cliente ou no seu lado do servidor: sessões, manifestos, pacotes, envios retomáveis, transferência, quotas, limpeza. |
| [Localização](./localization.md) | adicionar ou alterar um texto da interface, uma língua ou o comportamento da direita para a esquerda. |
| [Sistema de design](./design-system.md) | criar ou alterar componentes da interface: tokens, componentes, temas, a Política de Segurança de Conteúdo. |
| [Documentação e capturas de ecrã](./documentation.md) | escrever páginas deste site ou voltar a gerar as suas capturas de ecrã e as imagens do README. |
| [Contribuições e versões](./contributing.md) | abrir um pull request, assinar o acordo de contribuição ou preparar uma versão beta ou estável. |

## Para onde foram as antigas notas em `docs/` {#former-notes}

As notas em Markdown que antes estavam em `docs/` na raiz do repositório foram movidas para este site. Os ficheiros que o código, os scripts, os testes ou
os textos do produto ainda mencionam são mantidos como referências de uma linha; os restantes foram removidos.

| Antigo ficheiro | Agora |
|---|---|
| `ARCHITECTURE.md`, `GRAPH.md` (funcionamento interno) | [Arquitetura](./architecture.md) |
| `ANALYZERS.md` | [Analisadores e linguagens](./analyzers.md) |
| `LOCALIZATION.md` | [Localização](./localization.md) |
| `design-system.md` | [Sistema de design](./design-system.md) |
| `RELEASING.md`, `VERSIONING.md` | [Contribuições e versões](./contributing.md) |
| «Adicionar uma alteração ao esquema» de `UPGRADING.md`, as partes de `DATABASE.md` sobre migrações | [Migrações da base de dados](./database-migrations.md) |
| Cobertura dos testes de segurança de `SECURITY.md` | [Testes](./testing.md#security-regression-tests) |
| «Para programadores» de `NOTIFICATIONS.md` | [Arquitetura: notificações para programadores](./architecture.md#notifications-for-developers) |
| `MCP.md` | [MCP](../mcp/index.md), [Referência das ferramentas](../mcp/tools.md), [MCP remoto](../mcp/remote-mcp.md), [`contextindex mcp`](../cli/mcp.md) |
| `API.md` | [HTTP API](../http-api/index.md) e a referência em `/api/docs` de uma instância |
| `UPGRADING.md`, `DEPLOYMENT.md` | [Instalação](../installation/index.md) e [Atualização](../installation/upgrading.md); os comandos em [`migrate`](../cli/migrate.md) e [`backup`](../cli/backup.md) |
| `CONFIGURATION.md`, `DATABASE.md`, `SECURITY.md`, `OBSERVABILITY.md`, `NOTIFICATIONS.md`, `UPDATES.md`, as partes de `PLUGINS.md` destinadas a administradores | [Administração](../administration/index.md) |
| `CHAT.md`, `EMBEDDINGS.md`, a interface de utilizador de `GRAPH.md` | [Guia do utilizador](../user-guide/index.md): [Chat de IA](../user-guide/ai-chat.mdx), [Modelos de IA locais](user-guide/local-ai-models), [Modelos e embeddings](../user-guide/models-and-embeddings.mdx), [Explorador de arquitetura e grafos](../user-guide/graph-explorer.mdx) |

`docs/brand` (logótipos) e `docs/images/showcase` (as imagens do README) permanecem onde estão.

## Páginas relacionadas {#related-pages}

- [Primeiros passos](../getting-started/index.md)
- [Referência da CLI](../cli/index.md)
- [Resolução de problemas](../troubleshooting/index.md)

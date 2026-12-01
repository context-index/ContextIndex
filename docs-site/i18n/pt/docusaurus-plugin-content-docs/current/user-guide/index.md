---
title: "Guia do utilizador"
description: "Todos os ecrãs do ContextIndex, componente a componente."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

O guia do utilizador explica todos os ecrãs do ContextIndex, uma página por ecrã, pela ordem da navegação. Cada página mostra o ecrã real
com marcas numeradas e explica cada parte, os respetivos estados e mensagens, e o aspeto da mesma ação na API HTTP e na CLI.

## Quem vê o quê {#roles}

O que vê depende da sua função. Os **leitores** pesquisam, exploram e conversam no chat nos projetos que podem ler; os **responsáveis de
manutenção** também adicionam e alteram projetos e iniciam a indexação; os **administradores** veem tudo, incluindo os painéis, os modelos, os
plugins e as [páginas de administração](../administration/index.md). Uma página ou secção que uma função não pode abrir não aparece na navegação.

## As páginas {#the-pages}

| Página | Para que serve |
|---|---|
| [A interface](./interface.mdx) | A barra lateral, a barra superior, a pesquisa global (Ctrl K), as notificações, o idioma, o tema e o menu do utilizador. |
| [Início de sessão e segurança da conta](./signing-in.mdx) | A página de início de sessão, palavras-passe esquecidas, códigos de recuperação, verificação em dois passos, ligações de início de sessão e o seu perfil. |
| [Vista geral](./overview.mdx) | O painel depois de iniciar sessão. |
| [Projetos](./projects.mdx) | A lista de projetos, o assistente Adicionar um projeto e a página do projeto. |
| [Ficheiros grandes](./large-files.md) | Ficheiros de centenas de megabytes: limites, leitura como fluxo, JSON Pointer e ficheiros ignorados. |
| [Anexos](./attachments.md) | Ficheiros PDF, Word, PowerPoint e Excel e imagens: pesquisa, pré-visualizações e ligações de transferência. |
| [Pesquisar](./search.mdx) | A página de pesquisa: modos, filtros, resultados e citações. |
| [Explorador de conhecimento](./knowledge-explorer.mdx) | Entidades com as respetivas relações, definições e utilizações. |
| [Análise de impacto](./impact-analysis.mdx) | O que deixa de funcionar se uma tabela, classe ou funcionalidade mudar. |
| [Explorador de arquitetura e grafos](./graph-explorer.mdx) | O mapa de arquitetura, o grafo de ficheiros, o grafo de conhecimento e o mapa entre projetos. |
| [Chat de IA](./ai-chat.mdx) | Perguntas sobre os seus projetos ou sobre qualquer outro assunto, respondidas por um modelo local com citações. |
| [Apoiar o ContextIndex](./support.mdx) | As formas de apoiar o projeto. |
| [Notas de versão](./release-notes.mdx) | As novidades, versão a versão. |
| [Tarefas de indexação](./indexing-jobs.mdx) | Tarefas em curso, a fila, o histórico de execuções e o registo de uma execução. |
| [Relatórios](./reports.mdx) | Estatísticas de conhecimento, indexação e utilização, e o relatório em HTML e PDF. |
| [Integrações e MCP](./integrations.mdx) | Ligar agentes de programação (MCP local e remoto). |
| [Documentação da API](./api-docs.mdx) | A referência interativa da API HTTP. |
| [Acesso à API](./api-access.mdx) | Chaves de API pessoais. |
| [A minha utilização](./my-usage.mdx) | A sua própria utilização do chat e as suas chamadas MCP. |
| [As minhas notificações](./my-notifications.mdx) | Que eventos chegam até si e em que canal. |
| [Modelos de IA locais](./local-ai-models.mdx) | Carregar, acompanhar e ajustar os modelos de chat locais; cancelar um carregamento. |
| [Modelos e embeddings](./models-and-embeddings.mdx) | Os modelos de embedding da pesquisa semântica, o respetivo hardware e a utilização em direto. |
| [Desempenho dos modelos](./model-performance.mdx) | Cobertura, débito e latência de cada perfil de embedding. |

### Monitorização {#monitoring}

| Página | Para que serve |
|---|---|
| [Painel de operações](./operations-dashboard.mdx) | Projetos, estado dos índices, atividade, recursos, estado dos serviços e alertas da instalação. |
| [Monitor do sistema](./system-monitor.mdx) | CPU, memória, discos, rede, GPUs, NPUs e temperaturas do computador. |
| [Análise de MCP](./mcp-analytics.mdx) | As chamadas de ferramentas MCP dos agentes de programação. |
| [Análise do chat de IA](./chat-analytics.mdx) | Como todos utilizam o chat de IA. |
| [Análise da API](./api-analytics.mdx) | Todos os pedidos à API HTTP, ao endpoint MCP e ao servidor OAuth. |
| [Qualidade da pesquisa](./search-quality.mdx) | Até que ponto as pesquisas encontram o que os utilizadores procuram. |

---
title: "Resolução de problemas"
description: "Encontre a solução por mensagem, por ecrã ou por sintoma e reúna as informações necessárias antes de pedir ajuda."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Cada mensagem apresentada pelo ContextIndex tem uma causa e uma solução nesta documentação. Pesquise o texto exato da mensagem na
caixa de pesquisa no topo da página ou comece pelo sintoma abaixo.

## Por sintoma {#by-symptom}

| Sintoma | Página |
|---|---|
| O ContextIndex encerra ao iniciar, não é possível aceder à página, *400 Bad Request*, uma atualização é recusada | [O ContextIndex não inicia](./troubleshooting/startup-problems) |
| Palavra-passe incorreta, uma conta bloqueada, *O início de sessão externo falhou*, sessão terminada, o token de configuração | [Problemas de início de sessão](./troubleshooting/sign-in-problems) |
| Um teste de ligação ao PostgreSQL falha (conectividade, autenticação, TLS, CREATEDB, função de execução) | [As verificações da ligação PostgreSQL falham](./troubleshooting/postgresql-connection) |
| A verificação *pgvector disponível* ou *pgvector em novas bases de dados* falha | [O pgvector não está disponível](./troubleshooting/pgvector-not-available) |
| Uma execução de indexação falha, termina com erros, permanece na fila, faltam ficheiros ou pastas | [Problemas de indexação](./troubleshooting/indexing-problems) |
| O chat de IA local é executado na CPU apesar de existir uma GPU | [A GPU não é utilizada](./troubleshooting/gpu-not-used) |
| Um agente de programação não consegue iniciar o ContextIndex ou aceder-lhe, não vê projetos, recebe 401 | [O agente de programação não consegue utilizar o ContextIndex](./troubleshooting/mcp-connection) |

## Por ecrã {#by-screen}

| Ecrã | Onde são explicados os problemas |
|---|---|
| Configuração inicial | [Configuração inicial → Mensagens e soluções](./getting-started/first-run-setup#messages-and-solutions) |
| Iniciar sessão | [Problemas de início de sessão](./troubleshooting/sign-in-problems#the-messages) |
| Monitorização → Tarefas de indexação | [Problemas de indexação](./troubleshooting/indexing-problems) |
| IA → Modelos de IA locais | [Modelos de IA locais](./user-guide/local-ai-models), [A GPU não é utilizada](./troubleshooting/gpu-not-used) |
| Administração → Ligações de base de dados | [As verificações da ligação PostgreSQL falham](./troubleshooting/postgresql-connection) |
| Administração → Base de dados | [As verificações da ligação PostgreSQL falham → Administração → Base de dados](./troubleshooting/postgresql-connection#administration--database-the-management-database) |
| Administração → Diagnóstico → Política de pastas de origem | [Problemas de indexação → A política de origens](./troubleshooting/indexing-problems#the-source-policy) |

## Reunir informações antes de pedir ajuda {#collect-information-before-asking-for-help}

1. **A mensagem exata**, copiada como texto (não apenas uma captura de ecrã), e onde apareceu.
2. **A versão**: `contextindex version` (versão, ambiente de execução, plataforma).
3. **A instalação**: arquivo da versão, Docker ou uma compilação a partir do código-fonte; a plataforma; modo Local ou Central; SQLite ou PostgreSQL.
4. **O registo** referente ao período em que ocorreu o problema: a consola, `journalctl -u contextindex` ou `docker compose logs contextindex`.
5. **`contextindex info`**: versão, diretório de dados, base de dados e modelos em JSON (a cadeia de ligação é ocultada).
6. Para a indexação: o diagnóstico da execução (Monitorização → Tarefas de indexação, selecione a execução). Para a GPU: o motivo e o pormenor técnico
   do painel da GPU.

Os administradores também podem transferir um pacote de diagnóstico em **Administração → Diagnóstico** (consulte
[Diagnóstico](./administration/diagnostics)).

:::danger[Nunca partilhe segredos]

Antes de publicar um registo, uma configuração ou uma mensagem, remova palavras-passe, cadeias de ligação com palavras-passe, chaves de API (`cix_…`), tokens,
o token de configuração e nomes de anfitriões privados. As cópias de segurança e a pasta `keys` contêm segredos: nunca as anexe.

:::

## Páginas relacionadas {#related-pages}

- [Instalação](./installation)
- [Administração e configuração](./administration)

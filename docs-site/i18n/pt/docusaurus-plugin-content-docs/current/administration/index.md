---
title: Administração e configuração
description: Quem administra o ContextIndex, o que se define na aplicação e na configuração, e todas as páginas de administração.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Esta secção destina-se a quem gere o ContextIndex: num portátil, é o próprio utilizador; num servidor de equipa, são os administradores.

## Quem pode administrar {#who-may-administer}

Apenas os utilizadores com a função **Administrador** veem as páginas desta secção e as páginas administrativas do guia do utilizador (os
painéis, os modelos, os plugins, os clientes OAuth). O primeiro administrador é criado na
[configuração inicial](./getting-started/first-run-setup); os administradores adicionais são definidos em [Utilizadores e acesso](./administration/users-and-access) ou através de
um grupo do fornecedor de identidade ([Início de sessão único](./administration/single-sign-on)). As páginas de administração exigem uma sessão iniciada no navegador. Através da
API HTTP só pode administrar uma chave de API com o âmbito `admin` cujo proprietário seja administrador ([âmbitos das chaves](./http-api/authentication#key-scopes));
as outras chaves de API e os tokens OAuth nunca podem.

## Na aplicação ou na configuração? {#application-or-configuration}

| | Definido na aplicação | Definido na configuração |
|---|---|---|
| Onde | Nas páginas desta secção, com os dados guardados na base de dados de gestão | `appsettings.json`, variáveis de ambiente `ContextIndex__…`, linha de comandos |
| Quem | Os administradores, enquanto o ContextIndex está em execução; as alterações são auditadas | O operador, antes de o servidor iniciar |
| O quê | Predefinições de indexação e pesquisa, retenção, utilizadores e permissões, canais de notificação, limiares de monitorização, ligações de base de dados, aprovações de plugins, verificação de atualizações, opção de estatísticas de utilização, Chat de IA | Modo de implementação, diretório de dados, base de dados, endereço público, proxies, início de sessão único, o que pode ser transferido ou exposto, limites de pedidos |
| Referência | A página de cada ecrã | [Referência de configuração](./administration/configuration-reference) |

Quando ambas existem, a configuração define a política e a aplicação permite escolher dentro desses limites: `ContextIndex:Chat:Allowed=false` desativa
a opção do chat, `ContextIndex:Updates:Allowed=false` desativa a verificação de atualizações e um `ContextIndex:Database:Provider` configurado desativa a
escolha da base de dados na página [Base de dados](./administration/database).

## As páginas {#the-pages}

{/* ContextIndex Cloud (administration/contextindex-cloud) is not listed here on purpose; see docs-site/sidebars.ts. */}

| Página | Para que serve |
|---|---|
| [Modos Local e Central](./administration/deployment-modes) | Uma máquina ou um servidor de equipa. |
| [Executar como serviço](./administration/running-as-a-service) | Iniciar o ContextIndex com o computador (serviço do Windows, systemd, launchd). |
| [Utilizadores e acesso](./administration/users-and-access) | Contas, funções e permissões de projetos. |
| [Métodos de início de sessão](./administration/sign-in-methods) | Segundos fatores, chaves de acesso, ligações de início de sessão e SMS, e quem os tem de utilizar. |
| [Recuperação da palavra-passe](./administration/password-recovery) | Códigos de recuperação, ligações de reposição por e-mail e reposições por um administrador. |
| [Início de sessão único](./administration/single-sign-on) | Início de sessão com o fornecedor de identidade da empresa (OpenID Connect). |
| [Clientes OAuth](./administration/oauth-clients) | Clientes MCP que iniciam sessão com OAuth. |
| [Segurança e auditoria](./administration/security-and-audit) | O registo de auditoria. |
| [Diagnóstico](./administration/diagnostics) | Estado de funcionamento, configuração e pacote de diagnóstico. |
| [Definições de monitorização](./administration/monitoring) | Recolha, retenção, limiares de alerta e orçamentos da monitorização. |
| [Observabilidade](./administration/observability) | Métricas, rastreios e registos para OpenTelemetry e Prometheus. |
| [Registos](./administration/logs) | O registo do servidor: filtros, entradas, exportação e eliminação. |
| [Notificações](./administration/notifications) | Canais de e-mail, Telegram e webhook e os eventos que transmitem. |
| [Base de dados](./administration/database) | A base de dados de gestão. |
| [Ligações de base de dados](./administration/database-connections) | O servidor PostgreSQL para as bases de dados dos projetos. |
| [Pesquisa vetorial](./administration/vector-search) | A pesquisa vetorial integrada e como escolher o motor por projeto. |
| [Definições](./administration/settings) | Predefinições de indexação, pesquisa, tipos de ficheiro, anexos, grafos e retenção. |
| [Desempenho da indexação](./administration/indexing-performance) | Workers, lotes e o escalonador de embedding das execuções de indexação. |
| [Limites de recursos](./administration/resource-limits) | Quanto do processador, das GPUs e das NPUs o ContextIndex pode utilizar. |
| [Plugins](./administration/plugins) | Plugins, editores e pacotes aprovados, pontos de extensão e aceleração por GPU. |
| [Secção Plugins](./plugins) | Os plugins do ContextIndex, uma página cada um: pacotes de aceleração e Dark Mode. |
| [Atualizações](./administration/updates) | A verificação opcional de atualizações. |
| [Estatísticas de utilização anónimas](./administration/usage-statistics) | O que é enviado, a pré-visualização e a opção de ativação. |
| [Referência de configuração](./administration/configuration-reference) | Todas as chaves de configuração. |
| [O diretório de dados](./administration/data-directory) | Onde se encontram os dados, o conjunto de chaves e as cópias de segurança. |
| [Reforço da segurança](./administration/security-hardening) | A lista de verificação para um servidor de equipa. |

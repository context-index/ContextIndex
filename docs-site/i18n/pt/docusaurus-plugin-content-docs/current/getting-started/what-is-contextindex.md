---
title: "O que é o ContextIndex?"
description: "Um motor de conhecimento que dá prioridade ao funcionamento offline, indexa o teu código e documentação e responde aos teus agentes de programação com evidências sustentadas nas fontes."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

import ThemedImage from '@theme/ThemedImage';
import useBaseUrl from '@docusaurus/useBaseUrl';

O ContextIndex é um **motor de conhecimento e contexto para projetos de software**. Lê o teu código-fonte, documentação e configuração
a partir de pastas e repositórios Git, constrói um índice pesquisável e um grafo de conhecimento a partir desses conteúdos e responde a perguntas sobre eles:
na interface web, através de uma HTTP API, na linha de comandos e através do **Model Context Protocol (MCP)**, a interface que os agentes
de programação, como o Claude Code, o VS Code ou o Cursor, utilizam para chamar ferramentas.

Em vez de ler milhares de ficheiros, um agente pode perguntar *«Que aplicações, serviços, tabelas e triggers poderão ser afetados se eu
alterar a tabela Orders?»* e obter uma resposta agrupada com caminhos de dependência, um grau de certeza para cada relação e o ficheiro e
a linha exatos de onde provém.

Tudo é executado na tua própria máquina ou no teu próprio servidor. Não é necessário qualquer serviço na nuvem nem qualquer conta. A rede só é utilizada quando
transfere um modelo, utiliza a pesquisa web opcional do Chat de IA ou envia as estatísticas de utilização anónimas, e para a verificação de atualizações
(ativada por predefinição, um pedido por dia ao GitHub sem dados da instalação; os administradores podem desativá-la).

## O que faz {#what-it-does}

| Área | O que obtém | Mais |
|---|---|---|
| **Indexação** | Qualquer número de pastas e repositórios Git só de leitura por projeto: documentação (Markdown, texto, HTML e diagramas SVG, Mermaid), código (C#, SQL e Dart/Flutter com analisadores semânticos; TypeScript, JavaScript, Python, Java, Kotlin, Go, Rust, PHP, Ruby, Swift, C/C++, shell, PowerShell e outras linguagens com um analisador estrutural) e configuração (YAML, JSON, TOML, INI, Dockerfiles, Makefiles, manifestos de compilação). Incremental: apenas os ficheiros alterados são lidos novamente. | [Projetos](../user-guide/projects), [Tarefas de indexação](../user-guide/indexing-jobs) |
| **Pesquisar** | Pesquisa híbrida: pesquisa por palavras-chave (BM25) e pesquisa semântica sobre embeddings locais, combinadas numa única ordenação por relevância, com filtros por projeto, tipo, branch e caminho, e excertos com números de linha. | [Pesquisar](../user-guide/search) |
| **Grafo de conhecimento** | Aplicações, serviços, classes, métodos, endpoints, tabelas, colunas, chaves, triggers, procedimentos e as respetivas relações, cada uma com um grau de certeza: *verificada*, *documentada*, *inferida* ou *desconhecida*. | [Explorador de conhecimento](../user-guide/knowledge-explorer), [Explorador de arquitetura e grafos](../user-guide/graph-explorer) |
| **Análise de impacto** | O que poderá ser afetado pela alteração de uma entidade, a montante e a jusante, também entre projetos, com caminhos, ciclos e um diagrama Mermaid. | [Análise de impacto](../user-guide/impact-analysis) |
| **Chat de IA** (opcional, ativado por predefinição; precisa de um modelo transferido) | Respostas de um modelo de linguagem local (llama.cpp, na CPU ou numa GPU através de Vulkan), fundamentadas nas evidências indexadas, com citações validadas. | [Chat de IA](../user-guide/ai-chat), [Modelos de IA locais](../user-guide/local-ai-models) |
| **Servidor MCP** | Ferramentas só de leitura para agentes de programação: pesquisa, documentos, tabelas, entidades, relações, dependências, impacto, arquitetura, estrutura do projeto, estado da indexação, utilização de tokens e dados de plugins, com citações numeradas e clicáveis. Localmente através de stdio, remotamente através de HTTP com uma chave de API ou OAuth. | [MCP](../mcp/), [Ligar um cliente](../mcp/connect-a-client) |
| **HTTP API e CLI** | Uma API REST com controlo de versões e documentação interativa em `/api/docs`, e a ferramenta de linha de comandos `contextindex` para indexação, pesquisa, utilizadores, modelos, cópias de segurança e migrações. | [HTTP API](../http-api/), [Referência da CLI](../cli/) |
| **Servidor de equipa** | Modo Central protegido por HTTPS, PostgreSQL com pgvector, início de sessão empresarial (OpenID Connect), funções e permissões de projeto, chaves de API, um registo de auditoria, monitorização e notificações. | [Modos de implementação](../administration/deployment-modes) |

A interface web está disponível em nove idiomas (inglês, alemão, francês, espanhol, italiano, português, turco, grego e árabe)
com um tema claro; o tema escuro é o plugin [Dark Mode](../plugins/dark-mode.mdx), gratuito no catálogo de plugins.

## O que não faz {#what-it-does-not-do}

- **Nunca altera as tuas origens.** As pastas e os repositórios são apenas lidos. O ContextIndex escreve apenas nas suas próprias bases de dados e no seu
  [diretório de dados](../administration/data-directory).
- **Não faz suposições sem o indicar.** Uma relação encontrada por um analisador ou compilador é *verificada*; uma relação declarada na documentação é
  *documentada*; uma suposição baseada em nomes é *inferida* e só é apresentada quando a solicitas. As referências que não podem ser resolvidas são
  assinaladas como não resolvidas.
- **Não indexa segredos.** Os ficheiros `.env`, as chaves privadas, os certificados, os ficheiros de credenciais e outros ficheiros semelhantes nunca são indexados,
  independentemente das definições da pasta.
- **Não precisa da nuvem.** Os modelos de embedding e os modelos de chat são executados localmente. Cada ligação de saída é iniciada por ti ou pode
  ser desativada: transferências de modelos, procura de atualizações (ativada por predefinição; os administradores desativam-na em **Administração → Atualizações**), pesquisa web do Chat de IA e
  estatísticas de utilização anónimas (uma opção da configuração inicial, posteriormente em **Administração → Estatísticas de utilização**).

## Como as partes se articulam {#how-the-parts-fit-together}

<ThemedImage
  alt="Como funciona o ContextIndex: o teu código, a documentação e os esquemas de bases de dados são analisados, convertidos em embeddings e indexados num grafo de conhecimento no teu computador; o utilizador e os agentes de programação com IA (através do MCP e da HTTP API) obtêm respostas com as fontes citadas ao ficheiro e à linha."
  sources={{
    light: useBaseUrl('/img/diagrams/how-it-works-light.svg'),
    dark: useBaseUrl('/img/diagrams/how-it-works-dark.svg'),
  }}
/>

O ContextIndex é constituído por dois programas:

- **O anfitrião web** (`ContextIndex.Web`): a interface web, a HTTP API, o endpoint MCP remoto (`/mcp`) e a indexação em segundo
  plano. Por predefinição, escuta em `http://127.0.0.1:5184`, acessível apenas a partir da mesma máquina.
- **A ferramenta de linha de comandos** (`contextindex`): indexação, pesquisa e administração num terminal, e o **servidor MCP local**
  (`contextindex mcp`) que um agente de programação inicia por si próprio através de stdio.

Ambos utilizam o mesmo diretório de dados e as mesmas bases de dados. Os termos utilizados nesta documentação são explicados em
[Conceitos e glossário](./concepts).

## A quem se destina {#who-it-is-for}

| Perfil | Configuração típica |
|---|---|
| Um programador na tua própria máquina | O arquivo da versão, SQLite, modo Local. O teu agente de programação inicia `contextindex mcp`. |
| Uma equipa | Um servidor central em modo Central protegido por HTTPS, PostgreSQL com pgvector, início de sessão empresarial, MCP remoto com chaves de API. |
| Quem está a avaliar | O arquivo da versão ou Docker Compose com SQLite e um ou dois dos teus repositórios. |

## Próximos passos {#next-steps}

- [Requisitos do sistema](./system-requirements): o que a tua máquina precisa de ter.
- [Início rápido](./quick-start): da transferência à primeira pesquisa e ao primeiro agente de programação ligado.
- [Instalação](../installation/): cada plataforma em detalhe.

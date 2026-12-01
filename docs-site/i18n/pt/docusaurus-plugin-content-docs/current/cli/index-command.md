---
title: "contextindex index"
description: "Indexar projetos a partir da linha de comandos: execuções incrementais e completas, o bloqueio partilhado com a aplicação web, a linha de resumo e os códigos de saída."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

`contextindex index` indexa projetos **neste processo**, com o mesmo pipeline de indexação da aplicação web: lê as pastas de
origem, analisa os ficheiros alterados, estabelece as ligações do grafo de conhecimento e gera embeddings para o novo texto quando
o modelo de embedding está instalado. Destina-se a scripts, tarefas de CI, servidores sem interface gráfica e primeiras execuções
de grande dimensão fora da aplicação web.

```text
contextindex index [project ...] [--full] [--data <data-directory>]
```

| Argumento / opção | Predefinição | Efeito |
|---|---|---|
| `project ...` | todos os projetos **ativados** | IDs dos projetos a indexar, um após o outro, pela ordem indicada. Um projeto indicado explicitamente é indexado mesmo que esteja desativado. |
| `--full` | desativada (incremental) | Uma reconstrução completa: todos os ficheiros são analisados novamente, e não apenas os alterados. |

## O que faz uma execução {#what-a-run-does}

Para cada projeto:

1. Adquire o **bloqueio de indexação** do projeto (um ficheiro em `<data>/locks`). Se outro processo detiver o bloqueio, por exemplo a
   aplicação web, o projeto é ignorado com <span class="ci-msg">&lt;project&gt;: the project is being indexed by another process (e.g. the
   ContextIndex web host); try again later.</span>
2. Regista uma execução de indexação com o acionador **CLI** e o requerente `cli`. A execução aparece na aplicação web no histórico
   de indexação do projeto, como qualquer outra execução.
3. Apresenta `Indexing <project>...`, executa o pipeline e apresenta a **linha de resumo**:

   ```text
   shop: Succeeded — 4 added, 0 changed, 0 renamed, 0 deleted, 0 unchanged, 0 failed; 6 unresolved relations; 0 chunks embedded, 17 pending
   ```

   O estado é `Succeeded`, `CompletedWithErrors`, `Failed` ou `Cancelled`; segue-se o resumo da execução ou o respetivo erro.

As execuções **incrementais** (a predefinição) utilizam hashes de conteúdo e IDs de blobs do Git: os ficheiros sem alterações são
ignorados, os ficheiros com nome alterado e os eliminados são reconhecidos, e nunca são gerados novamente embeddings para texto
inalterado. Assim, uma segunda execução sem alterações indica apenas ficheiros `unchanged`. Utilize `--full` após alterar definições
relacionadas com os analisadores ou quando pretender uma reconstrução de raiz de um projeto.

**Embeddings:** a execução gera embeddings para os novos fragmentos com o modelo de embedding do projeto quando esse modelo está
instalado no diretório de dados. Caso contrário, os fragmentos ficam pendentes (`… chunks embedded, N pending`) e a pesquisa por
palavras-chave já funciona; instale o modelo com [`contextindex models download`](./models.md) e indexe novamente.

O agendamento de um projeto (*Manual*, *Intervalo*, *Monitorizar*) não tem influência aqui: a CLI indexa quando é invocada.

## Cancelamento {#cancelling}

**Ctrl+C** cancela o projeto atual de forma controlada: a execução é registada como `Cancelled` e a execução seguinte prossegue de
forma incremental. Os restantes projetos da mesma invocação continuam a ser iniciados; prima Ctrl+C novamente para cada um ou
pare o processo.

## Códigos de saída {#exit-codes}

| Código | Quando |
|---|---|
| `0` | Todos os projetos terminaram com `Succeeded` ou `CompletedWithErrors` (os problemas por ficheiro são registados como diagnósticos da execução). |
| `1` | Pelo menos um projeto terminou com `Failed` ou `Cancelled`, ou foi ignorado porque outro processo o estava a indexar. Os outros projetos foram executados na mesma. |
| `2` | <span class="ci-msg">error: No projects to index. Create one with 'contextindex projects add'.</span>: nenhum projeto está ativado e não foi indicado nenhum ID. Também se aplica a qualquer [erro geral](./index.md#exit-codes), por exemplo um esquema desatualizado. |

## Mensagens {#messages}

| Saída | Causa | Solução |
|---|---|---|
| <span class="ci-msg">&lt;project&gt;: the project is being indexed by another process (e.g. the ContextIndex web host); try again later.</span> | A aplicação web (ou uma segunda CLI) está a indexar este projeto neste momento. | Aguarde e execute novamente ou acompanhe a execução na aplicação web. |
| <span class="ci-msg">nope: Failed — Project 'nope' no longer exists.</span> (com uma entrada de registo `fail:`) | O ID do projeto está incorreto. | `contextindex projects list` apresenta os IDs. |
| <span class="ci-msg">Failed — Skipped: the project mixes worktrees or branches of one Git repository, which this server blocks.</span> | As pastas do projeto combinam worktrees ou branches de um mesmo repositório, o que a política do servidor proíbe. | Altere as pastas na aplicação web (*Projetos → Editar*). |
| Um diagnóstico <span class="ci-msg">The project has no enabled source folders.</span> na execução | Todas as pastas do projeto estão desativadas. | Ative uma pasta na aplicação web. |

Os detalhes de uma execução (diagnósticos por ficheiro, tempos) encontram-se na aplicação web, no projeto e em [Tarefas de indexação](../user-guide/indexing-jobs.mdx).
Para execuções lentas ou com falhas, consulte [Problemas de indexação](../troubleshooting/indexing-problems.md).

## Exemplos {#examples}

```bash
contextindex index                      # all enabled projects, incremental
contextindex index shop billing         # two projects
contextindex index shop --full          # full rebuild of one project
```

Uma tarefa noturna que falha quando a indexação falha (bash):

```bash
contextindex index --data /srv/contextindex || echo "indexing failed" >&2
```

PowerShell:

```powershell
contextindex index --data C:\ContextIndex
if ($LASTEXITCODE -ne 0) { Write-Error "indexing failed" }
```

:::tip[Primeiras execuções de grande dimensão]

A primeira execução de um repositório grande é limitada pela capacidade da CPU. Executá-la com a CLI mantém a aplicação web
responsiva e fornece um registo simples; adicione `Logging__LogLevel__ContextIndex=Information` para ver o tempo de cada fase.
Prefira uma compilação Release a uma sessão de depuração.

:::

## Páginas relacionadas {#related-pages}

- [contextindex projects](./projects.md): criar os projetos a indexar.
- [contextindex models](./models.md): o modelo de embedding para pesquisa semântica.
- [Tarefas de indexação](../user-guide/indexing-jobs.mdx) e [Projetos](../user-guide/projects.mdx) no guia do utilizador.
- [Referência da CLI](./index.md): configuração, diretório de dados, códigos de saída.

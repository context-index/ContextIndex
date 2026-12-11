---
title: Fontes com ligações nos assistentes de programação
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

import Screenshot from '@site/src/components/Screenshot';

No Claude Code ou no Codex CLI, peça fontes numeradas e abra a ligação ao ficheiro e à linha na resposta do terminal. No Cursor ou no VS Code Copilot, abra a ligação na conversa. O terminal ou o editor determina como abrir o ficheiro e se a linha é selecionada. Um cliente que apresente recursos MCP também permite abrir diretamente a passagem indexada.

Se o cliente partilhar as pastas de trabalho, o ContextIndex associa a fonte a uma cópia local. Na ausência de metadados do repositório, um nome de pasta único pode bastar. Sem correspondência, a ligação ao painel abre as linhas indexadas. Para obter essa ligação com stdio, configure `ContextIndex:PublicBaseUrl`.

No perfil, selecione o ficheiro local, o painel de controlo ou ambos (predefinição). O HTTP usa a opção guardada. O stdio disponibiliza ambos os destinos. A instrução `cite_sources` pede ligações Markdown numeradas.

<Screenshot name="profile/citation-links" alt="Ligações às fontes nos assistentes de programação" />

Com stdio, `changedSinceIndexing` indica que o commit e as linhas citadas mudaram. Com `deletedLocally`, a ligação local é omitida. O HTTP indica `unverified` porque a cópia se encontra no computador do cliente.

[Ligar o cliente](./connect-a-client.md)

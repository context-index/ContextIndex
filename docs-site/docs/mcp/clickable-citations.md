---
title: Clickable citations in coding assistants
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

import Screenshot from '@site/src/components/Screenshot';

In Claude Code or Codex CLI, ask for numbered sources and follow the file-and-line link in the terminal answer. In Cursor or VS Code Copilot, follow the link in the chat answer. The terminal or editor decides how to open file links and whether to honor the line fragment. A client that displays MCP resources can also open the indexed passage directly.

When a client offers workspace roots, ContextIndex matches the source to a checkout. A unique folder name can identify the checkout when repository metadata is unavailable. Without a match, follow the dashboard link to the indexed lines. For stdio, configure `ContextIndex:PublicBaseUrl` to include dashboard links.

On your profile, choose the local file, dashboard, or both (default). HTTP uses your saved choice. Stdio offers both. The `cite_sources` prompt asks for numbered Markdown links.

<Screenshot name="profile/citation-links" alt="Citation links in coding assistants" />

With stdio, `changedSinceIndexing` means the checkout moved to another commit and the cited lines differ. `deletedLocally` removes the local link. HTTP reports `unverified` because the checkout is on the client machine.

[Connect your client](./connect-a-client.md)

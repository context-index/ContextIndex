// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.ComponentModel;
using ModelContextProtocol.Server;

namespace ContextIndex.Mcp;

internal sealed class CitationPrompts
{
    internal const string Instructions = "Cite numbered sources in evidence order. Use the supplied clickable file:line Markdown links, preferring the local file when available, then the indexed dashboard.";

    [McpServerPrompt(Name = "cite_sources")]
    [Description("Answer with numbered, clickable sources.")]
    public static string CiteSources() => Instructions;
}

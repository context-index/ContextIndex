// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Web.Components.UI;

namespace ContextIndex.Web.Components.Pages;

public partial class ReportsPage
{
    private string projectSearch = "";
    private string operationSearch = "";
    internal static readonly PageTab[] ReportTabs =
    [
        new("search", "Search", "report-period", "searches"),
        new("indexing", "Indexing", "per-project"),
        new("knowledge", "ReportTabKnowledge"),
        new("api-mcp", "ReportTabApiMcp"),
    ];
}
